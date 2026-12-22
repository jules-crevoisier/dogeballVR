using System.Collections;
using System.Linq;
using Godot;

namespace EvaArene;

static class PracticeFixture
{
    internal static (MatchDirector match, Player[] seats) Room(TestContext t, int humans, bool bots = false)
    {
        BotDriver.ResetNav();
        var court = TribuneFixture.Court(t, "tribune");
        var seats = new Player[4];
        for (int i = 0; i < seats.Length; i++)
        {
            var team = i < 2 ? Team.Orange : Team.Bleu;
            var p = seats[i] = t.AddPlayer(team, court.StartMark(team, i % 2), slot: i % 2);
            p.Id = i;
            p.IsHuman = (i % 2 * 2 + i / 2) < humans; // ordre réel des places 0, 2, 1, 3
            p.Compact = p.IsHuman;
            if (bots && !p.IsHuman) p.Driver = new BotDriver(p) { SkillOverride = .8f };
        }
        bool added = Main.Flags.Add("entrainement");
        MatchDirector match;
        try { match = new MatchDirector(); }
        finally { if (added) Main.Flags.Remove("entrainement"); }
        t.Root.AddChild(match);
        match.Setup(court, seats);
        match.StartMatch();
        return (match, seats);
    }
}

public sealed class PracticePairTest : IAreneTest
{
    public string Suite => "match";
    public string Name => "binome_un_ballon_absence_reconnexion_et_match";

    public IEnumerable Run(TestContext t)
    {
        var (match,p) = PracticeFixture.Room(t, 1, true);
        match.Binome = true;
        match.StartMatch();
        yield return 2f;
        t.Check(match.MaxBallsNow == 1 && match.NormalBallCount() == 1 && p[0].HeldBall != null &&
            p.Skip(1).All(q => !q.Visible && q.Driver == null && !q.Touchable && !q.HandsActive &&
            match.IsAbsent(q) && q.IsGhost), "un casque peut jouer seul sans aucun bot actif");
        p[2].IsHuman = p[2].Compact = true;
        yield return .12f;
        t.Check(p[2].Visible && p[2].HandsActive && !match.IsAbsent(p[2]) && p[2].HeldBall==null &&
            match.NormalBallCount()==1,"le second casque entre les mains libres");
        p[0].IsHuman = false;
        yield return Tuning.C.Practice.SupplyDelay + 2.5f;
        t.Check(p[0].Driver==null && !p[0].Visible && p[0].HeldBall==null && match.IsAbsent(p[0]) &&
            match.NormalBallCount()==1 && Ball.All.Any(b => b.IsFree && b.GlobalPosition.DistanceTo(p[2].Torso)<1f),
            "le départ du porteur rend le ballon au seul joueur restant");
        p[0].IsHuman = true;
        yield return .15f;
        t.Check(p[0].Visible && p[0].HandsActive && !match.IsAbsent(p[0]) && match.NormalBallCount()==1,
            "retour du premier sans dupliquer la balle");
        match.Practice = false;
        match.StartMatch();
        yield return .15f;
        t.Check(!match.Binome && match.AbsentPlayers.Count==0 && p.All(q => q.Visible && !q.IsGhost) &&
            p[1].Driver is BotDriver && p[3].Driver is BotDriver && p[2].IsHuman && p[0].IsHuman,
            "seul le passage au match réactive les bots");
    }
}

public sealed class PracticeContinuousTest : IAreneTest
{
    public string Suite => "match";
    public string Name => "entrainement_sans_limite_de_points_ni_chrono";

    public IEnumerable Run(TestContext t)
    {
        Tuning.C.Match.RoundSeconds = 1;
        Tuning.C.Match.ItemsFromRound = 1;
        int ends = 0, starts = 0;
        GameEvents.RoundStarted += _ => starts++;
        GameEvents.RoundEnded += (_, _) => ends++;
        GameEvents.MatchEnded += _ => ends++;
        var (match, p) = PracticeFixture.Room(t, 4);
        t.Check(match.Practice && match.Phase == MatchPhase.Playing && match.RoundTimeLeft == 0 &&
            match.AbsentPlayers.Count == 0 && !match.ItemsUnlocked, "démarrage direct sur les quatre casques");
        t.Check(p[0].HeldBall != null && p[2].HeldBall != null && match.NormalBallCount() == 2,
            "service aux deux camps, deux partenaires libres");
        var anchor = p[3].HeadPos;
        for (int i = 0; i < 4; i++)
        {
            MT.Ko(p[3], p[0]);
            yield return 1f;
            t.Check(p[3].IsGhost, "temps de remise en jeu");
            yield return .35f;
            t.Check(!p[3].IsGhost && p[3].Hearts == Tuning.C.Match.Hearts &&
                p[3].Invulnerable && p[3].HeadPos == anchor, "retour protégé sur place");
            yield return 2.1f;
            t.Check(!p[3].Invulnerable, "fin de la protection");
        }
        t.Check(match.RoundKo[0] == 4 && match.RoundsWon.Sum() == 0 && starts + ends == 0 &&
            match.Phase == MatchPhase.Playing && match.RoundTime > Tuning.C.Match.RoundSeconds,
            "quatre KO comptés sans manche, pause ni fin de partie");
        t.Check(p[0].HeldBall != null && match.NormalBallCount() == 3, "ballon conservé au-delà de huit secondes");
        p[0].Hearts--;
        yield return 5.2f;
        t.Check(p[0].Hearts == Tuning.C.Match.Hearts, "récupération du cœur sans attendre une manche");
    }
}

public sealed class PracticeSupplyTest : IAreneTest
{
    public string Suite => "match";
    public string Name => "entrainement_relais_en_cours_et_retour_du_ballon";

    public IEnumerable Run(TestContext t)
    {
        var (match, p) = PracticeFixture.Room(t, 1);
        yield return .3f;
        var original = p[2].HeldBall;
        p[2].Hearts = 1;
        p[2].ApplyStun(1.7f);
        p[2].IsHuman = p[2].Compact = true;
        p[1].IsHuman = p[1].Compact = true;
        p[1].Teleport(new(-2f, 1.65f, 0));
        yield return .1f;
        t.Check(original != null && p[2].HeldBall == original && original.Holder == p[2] &&
            p[2].HandsActive && p[2].Invulnerable && p[2].Hearts == Tuning.C.Match.Hearts,
            "reprise de la place du bot sans hériter de son stun, ni dupliquer le ballon");
        yield return 1.25f;
        var feed = Ball.All.FirstOrDefault(b => b.ReservedFor == p[1]);
        if (!t.Check(feed != null && match.NormalBallCount() == 3, "troisième balle pour le casque en attente")) yield break;
        yield return 3f;
        t.Check(feed!.IsFree && feed.GlobalPosition.DistanceTo(p[1].Torso) < .7f,
            "à portée sans forcer une prise");
        p[1].GiveBall(feed, HandSide.Left);
        p[1].DropBall();
        feed.GlobalPosition = new(0, .13f, 0);
        feed.Velocity = Vector3.Zero;
        yield return 1.2f;
        t.Check(feed.State == BallState.Floating && feed.ReservedFor == p[1] && match.NormalBallCount() == 3,
            "le même ballon revient après une seconde au sol");
        feed.Despawn();
        yield return 1.7f;
        t.Check(match.NormalBallCount() == 3 && !Ball.All.Contains(feed), "remplacement unique du ballon supprimé");
    }
}

public sealed class PracticeToMatchTest : IAreneTest
{
    public string Suite => "match";
    public string Name => "entrainement_vers_match_sans_reconnexion";

    public IEnumerable Run(TestContext t)
    {
        var (match, p) = PracticeFixture.Room(t, 2, true);
        var mate = (BotDriver)p[1].Driver!;
        t.Check(mate.Skill == Tuning.C.Practice.BotSkill, "difficulté plafonnée");
        match.RememberPracticeShot(p[0]);
        t.Check(!match.PracticeShotReady(p[0]) && match.PracticeShotReady(p[2]), "répit ciblé partagé par les bots");
        p[0].ApplyStun(1.7f);
        MT.Ko(p[2], p[0]);
        match.Practice = false;
        match.StartMatch();
        t.Check(match.Phase == MatchPhase.WaitingMarks && match.RoundKo.Sum() == 0 && match.RoundTime == 0 &&
            match.RoundTimeLeft == Tuning.C.Match.RoundSeconds && match.NormalBallCount() == 0, "match propre");
        t.Check(p[0].HandsActive && !p[2].IsGhost && !p[0].Invulnerable && p[2].IsHuman &&
            p[1].Driver == mate && mate.Skill == .8f, "mêmes places, règles et difficulté rétablies");
        yield return 3.4f;
        t.Check(match.Phase == MatchPhase.Playing && match.NormalBallCount() == 2, "coup d'envoi standard");
        for (int i = 0; i < Tuning.C.Match.KoToWinRound; i++)
        {
            MT.Ko(p[2], p[0]);
            yield return .08f;
            if (i + 1 < Tuning.C.Match.KoToWinRound) yield return Tuning.C.Match.GhostMaxTime + .12f;
        }
        t.Check(match.Phase == MatchPhase.RoundEnd && match.RoundsWon[0] == 1, "les manches comptent à nouveau");
    }
}
