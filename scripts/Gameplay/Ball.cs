using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Une balle (normale ou bombe), en repère carte. CONTRAT partagé : champs et méthodes publics stables.
/// Le lot « cœur de jeu » remplit le vol (F3/F4, test balayé ShapeCast contre les décors), les touches et les attrapes
/// dans Ball.Flight.cs (hooks partiels). Le lot « match » la fait apparaître (plots, lanceur) et la réserve.
/// La présentation (traînée, anneaux de palier, flamme) est ajoutée par le lot Fx via GameEvents.BallSpawned.
/// </summary>
public partial class Ball : Node3D
{
    public static readonly List<Ball> All = new();

    public BallKind Kind = BallKind.Normal;
    /// <summary>Modèle purement visuel, attribué une seule fois par la salle.</summary>
    public byte StudioIndex { get; private set; }
    public BallState State = BallState.Loose;
    public Vector3 Velocity;
    public Vector3 Spin;

    /// <summary>Joueur qui la tient (State == Held).</summary>
    public Player? Holder;
    public HandSide HolderHand;
    /// <summary>Dernier lanceur (compte des balles d'une équipe : une balle tenue ou en vol appartient à son dernier porteur).</summary>
    public Player? LastThrower;
    public double ThrownAt = -10;
    public Vector3 ThrowOrigin;

    /// <summary>Palier 0..3 (anneaux 0/1/2, flamme au 3).</summary>
    public int Tier;
    public bool IsPass;
    public bool IsCounter;
    /// <summary>Cible verrouillée en vol (null = physique pure).</summary>
    public Player? Target;

    // Réservation (GDD § 2) : 2 s pour le joueur le plus proche de l'équipe destinataire.
    public Player? ReservedFor;
    public double ReservedUntil;

    /// <summary>Instant (Time) depuis lequel elle est tenue par Holder (règle des 6 s / 8 s).</summary>
    public double HeldSince;

    // Bombe : minuterie restante (ne court que dans une main).
    public float Fuse = -1f;

    public float Radius => Tuning.C.Throw.BallRadius;
    public bool IsFree => State is BallState.OnPad or BallState.Floating or BallState.Loose;
    public bool IsReservedAgainst(Player p) => ReservedFor != null && ReservedFor != p && Now < ReservedUntil;
    /// <summary>Équipe propriétaire (tenue ou en vol = équipe du porteur/lanceur ; libre = aucune).</summary>
    public Team? OwnerTeam => State == BallState.Held ? Holder?.Team : State == BallState.Flying ? LastThrower?.Team : null;

    public static double Now => GameClock.Now;

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    /// <summary>Crée une balle sous <paramref name="parent"/> à la position donnée (repère carte) et annonce BallSpawned.</summary>
    public static Ball Spawn(Node parent, Vector3 position, BallKind kind = BallKind.Normal, int studioIndex = -1)
    {
        var b = new Ball { Name = kind == BallKind.Bomb ? "Bombe" : kind == BallKind.Can ? "Canette" : "Balle", Kind = kind, CanBorn = GameClock.Now };
        if (kind == BallKind.Normal)
        {
            if (studioIndex<0)
            {
                // Chaque match ou atelier possède sa propre rotation. Si une
                // balle part au recyclage, préférer le modèle absent du terrain.
                int occupied=0;
                foreach (var other in All)
                    if (other.Kind==BallKind.Normal && !other.IsQueuedForDeletion() && other.GetParent()==parent)
                        occupied|=1<<other.StudioIndex;
                studioIndex=parent.GetMeta("prochain_ballon",0).AsInt32();
                for(int i=0;i<2 && (occupied&(1<<studioIndex))!=0 && occupied!=7;i++)
                    studioIndex=(studioIndex+1)%3;
                parent.SetMeta("prochain_ballon",(studioIndex+1)%3);
            }
            if (studioIndex>2) throw new System.ArgumentOutOfRangeException(nameof(studioIndex));
            b.StudioIndex=(byte)studioIndex;
        }
        if (kind == BallKind.Can) b.CanColor = CanPalette[canSerial++ % CanPalette.Length];
        parent.AddChild(b);
        b.GlobalPosition = position;
        b.OnSpawned();
        GameEvents.RaiseBallSpawned(b);
        return b;
    }

    /// <summary>Pose la balle immobile sur un plot (OnPad).</summary>
    public void PlaceOnPad(Vector3 position)
    {
        State = BallState.OnPad; Velocity = Vector3.Zero; Holder = null; Target = null; Tier = 0; IsPass = false; IsCounter = false;
        GlobalPosition = position;
    }

    /// <summary>Réserve la balle <paramref name="seconds"/> s pour <paramref name="p"/>.</summary>
    public void Reserve(Player p, float seconds)
    {
        ReservedFor = p; ReservedUntil = Now + seconds;
        GameEvents.RaiseBallReserved(this, p);
    }

    /// <summary>Tir en cloche du lanceur central vers <paramref name="to"/> (sommet <paramref name="apex"/> m au-dessus du départ).</summary>
    public void LaunchArc(Vector3 from, Vector3 to, float apex) => OnLaunchArc(from, to, apex);

    /// <summary>Retire la balle du jeu.</summary>
    public void Despawn()
    {
        if (Holder != null && Holder.HeldBall == this) Holder.HeldBall = null;
        GameEvents.RaiseBallDespawned(this);
        QueueFree();
    }

    public override void _PhysicsProcess(double delta) => OnPhysics(delta);

    partial void OnSpawned();
    partial void OnLaunchArc(Vector3 from, Vector3 to, float apex);
    partial void OnPhysics(double delta);
}
