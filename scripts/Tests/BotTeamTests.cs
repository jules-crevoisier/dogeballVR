using System.Collections;
using Godot;

namespace EvaArene;

public sealed class BotRecoveryWindowTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "contre_et_partenaire_respectent_le_reveil";
    public IEnumerable Run(TestContext t)
    {
        TribuneFixture.Court(t);
        var (p, catcher) = BotTestKit.AddBot(t, Team.Orange, new(-2.2f, 0, -.3f));
        var mate = t.AddPlayer(Team.Orange, new(-2.2f, 0, .3f), slot: 1);
        var ally = new BotDriver(mate) { PhaseOverride = MatchPhase.Playing, PassBias = 0 };
        mate.Driver = ally;
        catcher.PassBias = 0;
        var victim = t.AddPlayer(Team.Bleu, new(2.2f, 0, 0));
        victim.IsHuman = true;
        yield return 2.6f; // fin de la temporisation de coup d'envoi
        var first = Ball.Spawn(t.Root, p.Torso);
        first.LastThrower = victim;
        p.ApplyCatch(first, HandSide.Right, false);
        mate.GiveBall(Ball.Spawn(t.Root, mate.Torso), HandSide.Left);
        t.Check(catcher.PickTarget() == victim && ally.PickTarget() == null, "un seul contre réservé");
        double wake = victim.StunEndsAt;
        t.Check(catcher.EarliestShot(victim) > wake && ally.EarliestShot(victim) > wake,
            "les deux attaquants laissent le temps au joueur de réagir");
        double firstRelease = -1;
        GameEvents.BallThrown += (b, by, target, tier, pass, counter) =>
        {
            if (firstRelease < 0 && !pass) firstRelease = GameClock.Now;
        };
        yield return Tuning.C.Defense.StunNormal + .10f;
        t.Check(firstRelease < 0 && victim.HandsActive && !victim.Invulnerable,
            "aucune riposte précipitée, sans modifier les règles du joueur");
        yield return 3f;
        t.Check(firstRelease > wake, "les bots reprennent l'offensive");
    }
}

public sealed class BotSafeCounterTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "contre_possible_a_distance_apres_le_stun";
    public IEnumerable Run(TestContext t)
    {
        TribuneFixture.Court(t);
        var (p, bot) = BotTestKit.AddBot(t, Team.Orange, new(-6f, 0, 0));
        var opponent = t.AddPlayer(Team.Bleu, new(6f, 0, 0));
        opponent.IsHuman = true;
        yield return .12f;
        p.Driver = null; // attendre sur place la fin du délai de coup d'envoi
        yield return 2.6f;
        p.Driver = bot;
        var ball = Ball.Spawn(t.Root, p.Torso);
        ball.LastThrower = opponent;
        var chance = Tuning.C.Bots.CounterChance;
        try
        {
            Tuning.C.Bots.CounterChance = 1;
            double release = -1;
            GameEvents.BallThrown += (b, by, target, tier, pass, counter) =>
            {
                if (b == ball && by == p && target == opponent && counter) release = GameClock.Now;
            };
            p.ApplyCatch(ball, HandSide.Left, false);
            double last = p.CounterUntil, wake = opponent.StunEndsAt;
            yield return 1.65f;
            t.Check(release > wake && release <= last,
                $"contre réel entre le réveil et l'expiration de la fenêtre ({release - wake:0.000} s après réveil)");
        }
        finally { Tuning.C.Bots.CounterChance = chance; }
    }
}

public sealed class BotFeedTest : IAreneTest
{
    public string Suite => "bots";
    public string Name => "passe_au_joueur_libre_sans_detour_ni_rafale";
    public IEnumerable Run(TestContext t)
    {
        TribuneFixture.Court(t);
        var (p, bot) = BotTestKit.AddBot(t, Team.Orange, new(-2.2f, 0, 0));
        var mate = t.AddPlayer(Team.Orange, new(.3f, 0, 0), slot: 1);
        mate.IsHuman = true;
        var enemy = t.AddPlayer(Team.Bleu, new(2.2f, 0, 0));
        bot.PassBias = 1f / Tuning.C.Bots.PassChance + 1;
        var first = Ball.Spawn(t.Root, p.Torso);
        p.GiveBall(first, HandSide.Right);
        int passes = 0, shots = 0;
        GameEvents.BallThrown += (b, by, target, tier, pass, counter) =>
        {
            if (by != p) return;
            if (pass && target == mate && !counter) passes++;
            else if (!pass && target == enemy) shots++;
        };
        for (int i = 0; i < 72 * 5 && passes + shots == 0; i++) yield return null;
        t.Check(passes == 1 && shots == 0, "la passe vise le partenaire malgré l'adversaire aligné");
        if (passes == 0) yield break;
        yield return .9f;
        mate.DropBall();
        first.Despawn();
        p.GiveBall(Ball.Spawn(t.Root, p.Torso), HandSide.Left);
        yield return 2.4f;
        t.Check(passes == 1 && shots == 1, "une deuxième possession rapprochée donne un tir, pas une deuxième passe");
    }
}
