using Godot;

namespace EvaArene;

/// <summary>Annonces visuelles du match : compte à rebours 3-2-1-GO, bannières de manche, victoire, prolongation, balle spéciale.</summary>
public partial class RoundHud : Node
{
    public override void _EnterTree()
    {
        GameEvents.CountdownTick += OnTick;
        GameEvents.RoundStarted += OnRoundStarted;
        GameEvents.RoundEnded += OnRoundEnded;
        GameEvents.MatchEnded += OnMatchEnded;
        GameEvents.PhaseChanged += OnPhase;
        GameEvents.Announce += OnAnnounce;
    }

    public override void _ExitTree()
    {
        GameEvents.CountdownTick -= OnTick;
        GameEvents.RoundStarted -= OnRoundStarted;
        GameEvents.RoundEnded -= OnRoundEnded;
        GameEvents.MatchEnded -= OnMatchEnded;
        GameEvents.PhaseChanged -= OnPhase;
        GameEvents.Announce -= OnAnnounce;
    }

    static FxDirector? Fx => FxDirector.Current;

    void OnTick(int n)
    {
        if (n > 0) Fx?.Banner(n.ToString(), ArenaUi.Gold, 0.9f, 1.8f, false);
        else Fx?.Banner("GO !", ArenaUi.Gold, 1.1f, 2f, false);
    }

    void OnRoundStarted(int n) => Fx?.Banner($"MANCHE {n}", FxKit.Neutral, 1.8f, 0.8f, true, 1.2f);

    void OnRoundEnded(int n, Team? winner)
    {
        if (winner == null) Fx?.Banner("ÉGALITÉ", FxKit.Neutral, 2f, 1f);
        else Fx?.Banner($"{TeamColors.Name(winner.Value)} MARQUE !", TeamColors.Of(winner.Value), 2.2f, 1.1f);
    }

    void OnMatchEnded(Team winner) => Fx?.Banner($"VICTOIRE {TeamColors.Name(winner)} !", TeamColors.Of(winner), 4f, 1.4f);

    void OnPhase(MatchPhase ph) { if (ph == MatchPhase.Overtime) Fx?.Banner("PROLONGATION", ArenaUi.Gold, 2f, 1f); }

    void OnAnnounce(string key)
    {
        if (key == "balle_speciale") Fx?.Banner("BALLE SPÉCIALE !", ArenaUi.Gold, 1.8f, 1f);
        else if (key == "objets_debloques") Fx?.Banner("OBJETS DÉBLOQUÉS", ArenaUi.Gold, 1.8f, 0.9f, true, 1.2f);
    }
}
