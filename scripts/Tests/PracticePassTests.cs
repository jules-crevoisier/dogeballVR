using Godot;
using System.Collections;

namespace EvaArene;

static class PracticePassFixture
{
    internal static (Player a, Player b, Ball ball) Start(TestContext t)
    {
        var (match, seats) = PracticeFixture.Room(t, 2);
        match.Binome = true;
        match.StartMatch();
        var a = seats[0];
        var b = seats[2];
        a.Teleport(new(-3, 1.7f, 0));
        b.Teleport(new(3, 1.7f, 0));
        foreach (var player in new[] { a, b })
            player.SetPose(player.Head, player.Hands[0], player.Hands[1], CT.Dt);
        return (a, b, a.HeldBall!);
    }
}

public sealed class PracticePassTest : IAreneTest
{
    public string Suite => "match";
    public string Name => "binome_passe_aller_retour_et_tir_adverse";

    public IEnumerable Run(TestContext t)
    {
        var (a, b, ball) = PracticePassFixture.Start(t);
        yield return Tuning.C.Match.RespawnInvuln + .1f;
        var log = new CT.Log();
        a.CounterTarget = b;
        a.CounterUntil = GameClock.Now + 1;
        b.HandTracked[0] = false;
        if (!t.Check(a.PassToMate() && ball.IsPass && ball.Target == b && !ball.IsCounter &&
            ball.ThreatVictim == null && a.LockTarget == null, "A remplace le contre par une passe sans menace")) yield break;
        b.SetButtons(false, true, false, false);
        yield return .74f;
        t.Check(b.HeldBall == ball && b.HeldHand == HandSide.Right && b.RelayReady,
            "réception sur la seule main suivie malgré un index serré tôt");
        b.SetButtons(false, false, false, false);
        b.HandTracked[0] = true;
        if (!t.Check(b.PassToMate() && ball.Target == a && ball.IsPass, "retour de la même balle")) yield break;
        yield return .74f;
        t.Check(a.HeldBall == ball && log.Caught == 2 && log.LastCaughtPass && log.Hits == 0 &&
            log.CounterReady == 0 && log.Stunned == null && log.Disarmed == 0 && log.Parried == 0,
            "deux passes, aucun dégât, contre, étourdissement ni désarmement");
        a.Release(a.HeldHand, (b.Torso - ball.GlobalPosition).Normalized() * 12f, Vector3.Zero);
        t.Check(!ball.IsPass && ball.Target == b, "le vrai lâcher reste un tir contre le même joueur");
        yield return .8f;
        t.Check(log.Hits == 1 && log.HitVictim == b, "le tir au geste touche normalement");
    }
}

public sealed class PracticePassSafetyTest : IAreneTest
{
    public string Suite => "match";
    public string Name => "binome_passe_refusee_ou_interrompue";

    public IEnumerable Run(TestContext t)
    {
        var (a, b, ball) = PracticePassFixture.Start(t);
        yield return .08f;
        var log = new CT.Log();
        b.IsHuman = false;
        t.Check(!a.PassToMate(), "aucune passe à un bot ni à un siège vide");
        b.IsHuman = true;
        b.HandTracked[0] = b.HandTracked[1] = false;
        t.Check(!a.PassToMate(), "deux mains sans suivi");
        b.HandTracked[0] = b.HandTracked[1] = true;
        b.ApplyStun(.12f);
        t.Check(!a.PassToMate() && a.HeldBall == ball && log.Thrown == 0,
            "une passe refusée vers un joueur étourdi reste en main");
        yield return .2f;
        if (!t.Check(a.PassToMate(), "passe possible après récupération")) yield break;
        yield return .09f;
        b.HandTracked[0] = b.HandTracked[1] = false;
        yield return .06f;
        t.Check(ball.State == BallState.Loose && !ball.IsPass && ball.Target == null &&
            log.Caught == 0 && log.Hits == 0, "une perte de suivi fait tomber la passe sans dégâts");
        b.HandTracked[0] = b.HandTracked[1] = true;
        a.GiveBall(ball, HandSide.Left);
        if (!t.Check(a.PassToMate(), "passe de la main gauche")) yield break;
        // Obstacle ajouté après le départ, sur la trajectoire physique.
        CT.Panel(t, new(0, 1.5f, 0), new(.3f, 3f, 2f));
        yield return .36f;
        t.Check(ball.State == BallState.Loose && !ball.IsPass && ball.GlobalPosition.X < 0 &&
            log.Hits == 0 && log.Caught == 0, "le rebond reste inoffensif");
    }
}
