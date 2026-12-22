using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Déroulé du match VR EVA (GDD § 2) : 5 manches de 2 min, 3 KO par manche, coup d'envoi balle en main,
/// balle 3 au lanceur à 15 s, plots, réservation, anti-attente, balle spéciale à 1:00, caisses, fantômes, régénération.
/// CONTRAT partagé (lot « match ») : l'état public ci-dessous est lu par le HUD, les bots et la caméra TV.
/// </summary>
public partial class MatchDirector : Node
{
    public static MatchDirector? Current { get; private set; }

    public MatchPhase Phase { get; protected set; } = MatchPhase.Boot;
    /// <summary>Session libre de la salle, sans manches. Sur un casque distant, la régie fixe ce choix.</summary>
    public bool Practice { get; internal set; } = Main.Flags.Contains("entrainement") || Main.Flags.Contains("binome");
    bool binome = Main.Flags.Contains("binome");
    public bool Binome { get => Practice && binome; internal set => binome = value; }
    public int Round { get; protected set; }
    /// <summary>Temps écoulé dans la manche (s).</summary>
    public float RoundTime { get; protected set; }
    public float RoundTimeLeft => Practice ? 0f : Mathf.Max(0f, Tuning.C.Match.RoundSeconds - RoundTime);
    public readonly int[] RoundsWon = new int[2];
    public readonly int[] RoundKo = new int[2];
    public readonly int[] RoundCatches = new int[2];
    public bool ItemsUnlocked => !Practice && Round >= Tuning.C.Match.ItemsFromRound;
    public IReadOnlyList<Player> Players => players;
    protected readonly List<Player> players = new();
    protected Arena? arena;

    public override void _EnterTree() => Current = this;
    public override void _ExitTree() { if (Current == this) Current = null; }

    public void Setup(Arena a, IEnumerable<Player> ps) { arena = a; players.Clear(); players.AddRange(ps); OnSetup(); }
    public void StartMatch() => OnStartMatch();

    /// <summary>Nombre de balles normales appartenant à l'équipe (tenues ou en vol par elle).</summary>
    public int BallsOf(Team t)
    {
        int n = 0;
        foreach (var b in Ball.All) if (b.Kind == BallKind.Normal && b.OwnerTeam == t) n++;
        return n;
    }

    public override void _PhysicsProcess(double delta) => OnPhysics(delta);

    partial void OnSetup();
    partial void OnStartMatch();
    partial void OnPhysics(double delta);
}
