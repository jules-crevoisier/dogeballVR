using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Un joueur (humain au casque ou bot), en repère CARTE (le remap des quarts est déjà fait par le pilote).
/// CONTRAT partagé entre lots : les champs/méthodes publics ci-dessous sont stables ; le lot « cœur de jeu »
/// remplit la logique (armer, verrou F2, charge, attrape/parade, étourdi, contre, touches, cœurs).
/// Les autres lots lisent l'état et ne l'écrivent que par les méthodes prévues.
/// </summary>
public partial class Player : Node3D
{
    public static readonly List<Player> All = new();

    // --- Identité ---
    public int Id;
    public Team Team;
    public string DisplayName = "";
    public bool IsHuman;
    // Les sièges sont affectés orange, bleu, orange, bleu.
    internal int SeatNumber => Slot*2+(Team==Team.Orange ? 1:2);
    internal bool LeftServe;
    /// <summary>Index dans l'équipe (0 = A1/B1, 1 = A2/B2) : marque de départ et coup d'envoi.</summary>
    public int Slot;
    public IPlayerDriver? Driver;

    // --- Pose (repère carte, écrite par le pilote via SetPose) ---
    public Transform3D Head { get; private set; } = new(Basis.Identity, new Vector3(0, 1.7f, 0));
    public readonly Transform3D[] Hands = { Transform3D.Identity, Transform3D.Identity };
    public readonly Vector3[] HandVelocity = new Vector3[2];
    public readonly bool[] HandTracked = { true, true };
    public Vector3 HeadVelocity { get; private set; }
    /// <summary>Taille debout mesurée (calibrage), pour le seuil d'accroupi (72 %).</summary>
    public float StandingHeight = 1.7f;
    internal readonly float[] GripPressure = new float[2], IndexPressure = new float[2];

    // --- Boutons (écrits par le pilote via SetButtons) ---
    // Actions logiques, identiques dans toute la simulation et sur le réseau.
    // Quest : Grab = gâchette haute (index), Modifier = poignée latérale (majeur).
    public readonly bool[] Grab = new bool[2];
    public readonly bool[] Modifier = new bool[2];

    // --- Verticalité (écrite par l'arène : monte-charges, tuyaux, terrasses) ---
    /// <summary>Niveau virtuel 0 (sol), 1 (terrasse 1,2 m), 2 (tour/passerelle 2,4 m).</summary>
    public int Level;
    /// <summary>Hauteur du sol virtuel sous le joueur (m). Head.Origin.Y l'inclut déjà.</summary>
    public float FloorY;
    internal float ReplicaRespawn;
    /// <summary>Id de la tour où le joueur est monté par le monte-charge (caisse prenable seulement par lui), null sinon.</summary>
    public string? ArrivedViaLift;

    // --- États (GDD § States, deux couches) ---
    public new PositionState Position = PositionState.InPlay;
    public HandsState HandsState = HandsState.Free;
    public bool Invulnerable;
    /// <summary>Mains coupées parce que le joueur court (&gt; 2 m/s, lot arène/sécurité) : « On marche ! ».</summary>
    public bool RunningCut;
    public int Hearts = 2;

    // --- Balle et lancer ---
    public Ball? HeldBall;
    public HandSide HeldHand;
    public bool Armed;
    public int ChargeTier;
    internal readonly TurnShot Turn = new();
    public Player? LockTarget;
    public bool LockBlocked;
    /// <summary>Contre en cours : cible étourdie que le prochain lancer frappe à 19 m/s (null = aucune).</summary>
    public Player? CounterTarget;

    // --- Objets ---
    public ItemKind WatchItem = ItemKind.None;   // sur la montre, pas encore sorti
    public ItemKind ActiveItem = ItemKind.None;  // sorti (bombe en main, bouclier au bras)

    // --- Lecture pour la montre / le HUD ---
    /// <summary>0..1 : remplissage de l'anneau de recharge d'attrape (1 = prêt).</summary>
    public float CatchReady01 = 1f;

    // --- Raccourcis ---
    public Vector3 HeadPos => Head.Origin;
    /// <summary>Centre du torse = tête − 0,35 m (GDD F2).</summary>
    public Vector3 Torso => Head.Origin - new Vector3(0, 0.35f, 0);
    /// <summary>Regard (avant du casque), horizontal ou non.</summary>
    public Vector3 Gaze => -Head.Basis.Z;
    public Transform3D HandPose(HandSide h) => Hands[(int)h];
    public Vector3 HandPos(HandSide h) => HandPose(h).Origin;
    public bool IsCrouched => Head.Origin.Y - FloorY < StandingHeight * Tuning.C.Vertical.CrouchRatio;
    public bool IsGhost => Position == PositionState.Ghost;
    /// <summary>Une parade reste possible pendant l'étourdissement, y compris juste après une touche.</summary>
    internal bool CanParry => Position is PositionState.InPlay or PositionState.Terrace or PositionState.Perched
                              && HandsState != HandsState.Disarmed && !RunningCut
                              && MatchDirector.Current?.IsAbsent(this) != true;
    /// <summary>Peut prendre, attraper, passer ou lancer une balle.</summary>
    public bool HandsActive => CanParry && HandsState != HandsState.Stunned;
    /// <summary>Peut être touché (les états hors jeu/zone restent touchables).</summary>
    public bool Touchable => !Invulnerable && Position is not (PositionState.Ghost or PositionState.TrackingLost);

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    /// <summary>Pose du casque et des mains (repère carte). Les vitesses sont dérivées ici.</summary>
    public void SetPose(Transform3D head, Transform3D left, Transform3D right, double delta)
    {
        float dt = (float)Mathf.Max(delta, 1e-4);
        HeadVelocity = (head.Origin - Head.Origin) / dt;
        HandVelocity[0] = (left.Origin - Hands[0].Origin) / dt;
        HandVelocity[1] = (right.Origin - Hands[1].Origin) / dt;
        Head = head; Hands[0] = left; Hands[1] = right;
    }

    public void SetButtons(bool grabL, bool grabR, bool modifierL, bool modifierR)
    {
        Grab[0] = grabL; Grab[1] = grabR; Modifier[0] = modifierL; Modifier[1] = modifierR;
    }

    /// <summary>
    /// Lâcher de la balle tenue dans <paramref name="hand"/> avec la vitesse et l'effet du geste (modèle du prototype Lancer).
    /// Le joueur applique verrou (F2), charge/paliers (F3), passe, contre. Sans balle : ignoré.
    /// </summary>
    public void Release(HandSide hand, Vector3 velocity, Vector3 spin)
    {
        if (RoomClient.Current is { } room && this == room.Game.Human)
            room.Release(hand, velocity, spin, Turn.Amount);
        else OnRelease(hand, velocity, spin);
    }

    /// <summary>Implémenté par le lot « cœur de jeu » dans Player.Combat.cs.</summary>
    partial void OnRelease(HandSide hand, Vector3 velocity, Vector3 spin);
    /// <summary>Logique de règles par pas de physique (lot « cœur de jeu », Player.Combat.cs).</summary>
    partial void OnTick(double delta);

    /// <summary>Téléporte le joueur (tests, bots, réapparition) : la pose est décalée en bloc.</summary>
    public void Teleport(Vector3 headPos)
    {
        var d = headPos - Head.Origin;
        Head = new Transform3D(Head.Basis, headPos);
        Hands[0] = new Transform3D(Hands[0].Basis, Hands[0].Origin + d);
        Hands[1] = new Transform3D(Hands[1].Basis, Hands[1].Origin + d);
    }

    public override void _PhysicsProcess(double delta)
    {
        Driver?.Drive(this, delta);
        GlobalPosition = new Vector3(Head.Origin.X, FloorY, Head.Origin.Z);
        if (RoomClient.Current == null) OnTick(delta);
    }
}
