using System.Text;
using Godot;

namespace EvaArene;

/// <summary>
/// Compteur d'action d'un match (lancers, verrous, attrapes, contres, touches, KO, manches, passes, montées de monte-charge).
/// S'abonne à <see cref="GameEvents"/>, imprime « [Stats] … » toutes les <see cref="PrintEvery"/> s de jeu et à la fin du match.
/// Activé par <c>--stats</c> (voir Lots.Bots.cs) ; réutilisé tel quel par le test d'intégration « spectacle ».
/// </summary>
public partial class MatchStats : Node
{
    public double PrintEvery = 30.0;
    public bool Print = true;
    public int Throws, Locks, Catches, Perfects, Counters, Hits, Kos, Rounds, Passes, ChargeUps, Specials;
    public int ThrowsLocked;
    double startedAt, nextPrint, lastThrowAt = -1, maxGap;

    /// <summary>Plus long silence entre deux lancers (s).</summary>
    public double MaxThrowGap => maxGap;

    public override void _EnterTree()
    {
        startedAt = GameClock.Now; nextPrint = startedAt + PrintEvery;
        GameEvents.BallThrown += OnThrown;
        GameEvents.LockChanged += OnLock;
        GameEvents.Caught += OnCaught;
        GameEvents.CounterHit += OnCounter;
        GameEvents.Hit += OnHit;
        GameEvents.KnockedOut += OnKo;
        GameEvents.RoundEnded += OnRoundEnded;
        GameEvents.MatchEnded += OnMatchEnded;
        GameEvents.ChargeTier += OnTier;
    }

    public override void _ExitTree()
    {
        GameEvents.BallThrown -= OnThrown;
        GameEvents.LockChanged -= OnLock;
        GameEvents.Caught -= OnCaught;
        GameEvents.CounterHit -= OnCounter;
        GameEvents.Hit -= OnHit;
        GameEvents.KnockedOut -= OnKo;
        GameEvents.RoundEnded -= OnRoundEnded;
        GameEvents.MatchEnded -= OnMatchEnded;
        GameEvents.ChargeTier -= OnTier;
    }

    void OnThrown(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        Throws++; if (pass) Passes++; if (target != null) ThrowsLocked++;
        double now = GameClock.Now;
        if (lastThrowAt >= 0) maxGap = Mathf.Max((float)maxGap, (float)(now - lastThrowAt));
        lastThrowAt = now;
    }
    void OnLock(Player p, Player? t) { if (t != null) Locks++; }
    void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass) { Catches++; if (perfect) Perfects++; }
    void OnCounter(Player by, Player victim) => Counters++;
    void OnHit(Player v, Player? by, Ball b, Vector3 at) => Hits++;
    void OnKo(Player v, Player? by) => Kos++;
    // La pause entre manches n'est pas un « trou » de jeu : on repart de zéro à la manche suivante.
    void OnRoundEnded(int n, Team? w) { Rounds++; lastThrowAt = -1; }
    void OnTier(Player p, int tier) { if (tier > 0) ChargeUps++; }
    void OnMatchEnded(Team w) => Report("fin de match");

    public override void _PhysicsProcess(double delta)
    {
        if (Print && PrintEvery > 0 && GameClock.Now >= nextPrint) { nextPrint += PrintEvery; Report(null); }
    }

    /// <summary>Résumé sur une ligne.</summary>
    public string Summary()
    {
        double t = GameClock.Now - startedAt;
        var sb = new StringBuilder();
        sb.Append($"[Stats] t={t:0}s lancers={Throws} (verrouillés {ThrowsLocked}, passes {Passes}) verrous={Locks} attrapes={Catches} (parfaites {Perfects}) ");
        sb.Append($"contres={Counters} touches={Hits} KO={Kos} manches={Rounds} paliers={ChargeUps} écart max={maxGap:0.0}s");
        var m = MatchDirector.Current;
        if (m != null) sb.Append($" phase={m.Phase} manche={m.Round} scores={m.RoundsWon[0]}-{m.RoundsWon[1]}");
        return sb.ToString();
    }

    void Report(string? why) { if (Print) GD.Print(why == null ? Summary() : Summary() + " (" + why + ")"); }
}
