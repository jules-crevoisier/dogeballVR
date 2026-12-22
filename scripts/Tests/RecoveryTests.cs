using System.Collections;
using System.IO;
using Godot;

namespace EvaArene;

public sealed class StunPosePacketTest : IAreneTest
{
    public string Suite => "relance";
    public string Name => "poignets_quest_et_impacts_de_bot_sur_joueur_protege";
    public IEnumerable Run(TestContext t)
    {
        const float dt = 1f/72;
        var defender = t.AddPlayer(Team.Orange, Vector3.Zero);
        var shooter = t.AddPlayer(Team.Bleu, new(3, 0, 0));
        defender.IsHuman = true;
        defender.ApplyStun(1.7f);
        defender.Invulnerable = true;
        var shot = Ball.Spawn(t.Root, shooter.Torso);
        int parries = 0, hits = 0, catches = 0, counters = 0;
        GameEvents.Parried += (who, b) => parries++;
        GameEvents.Hit += (who, by, b, where) => hits++;
        GameEvents.Caught += (who, by, b, perfect, pass) => catches++;
        GameEvents.CounterHit += (by, victim) => counters++;
        void ThrowAt(Vector3 point)
        {
            shot.State = BallState.Flying;
            shot.LastThrower = shooter;
            shot.Target = defender;
            shot.Tier = 3;
            shot.IsCounter = true;
            shot.ThrownAt = GameClock.Now;
            shot.ThrowOrigin = shooter.Torso;
            shot.GlobalPosition = point + Vector3.Right * .21f;
            shot.Velocity = Vector3.Left * 19;
            shot.BeginFlight(19, false, HandSide.Right);
            shot._PhysicsProcess(dt);
        }
        foreach (int side in new[] { 0, 1 })
        {
            var pose = RoomHost.PoseFrame.Capture(defender);
            var step = Vector3.Right * .04f;
            pose = side == 0 ? pose with { Left = pose.Left.Translated(step) }
                             : pose with { Right = pose.Right.Translated(step) };
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            pose.Write(writer, true);
            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            var frame = RoomHost.PoseFrame.Read(reader);
            defender.SetPose(frame.Head, frame.Left, frame.Right, dt);
            defender.HandTracked[0] = frame.Tracked(0);
            defender.HandTracked[1] = frame.Tracked(1);
            t.Check(frame.Tracked(side) && defender.HandVelocity[side].X > 2.5f,
                "mouvement du poignet transmis même sans bouton actif " + side);
            ThrowAt(defender.Hands[side].Origin);
            t.Check(shot.State == BallState.Loose && shot.Velocity.X > 0 && parries == side + 1,
                "le tir de bot est dévié par la main transmise " + side);
        }
        defender.SetPose(defender.Head, defender.Hands[0], defender.Hands[1], dt);
        ThrowAt(defender.Torso);
        defender.Position = PositionState.TrackingLost;
        ThrowAt(defender.Torso);
        defender.Position = PositionState.InPlay;
        t.Check(hits == 0 && catches == 0 && counters == 0 && parries == 2 && defender.Hearts == 2,
            "aucune blessure à travers la protection, aucune prise");
        defender.Invulnerable = false;
        ThrowAt(defender.Torso);
        t.Check(hits == 1 && counters == 1 && defender.Hearts == 1, "le même tir touche après la protection");
        yield break;
    }
}

public sealed class StunParryRecoveryTest : IAreneTest
{
    public string Suite => "relance";
    public string Name => "deux_paumes_en_stun_et_protection_non_cumulative";
    public IEnumerable Run(TestContext t)
    {
        var s = MT.Make(t);
        yield return 3.2f;
        var defender = s.P[1];
        defender.IsHuman = true;
        var shooter = s.P[2];
        var bot = s.P[3];
        var ball = Ball.Spawn(t.Root, defender.Torso);
        int hits = 0, parries = 0;
        GameEvents.Hit += (p, by, b, at) => hits++;
        GameEvents.Parried += (p, b) => parries++;
        defender.ApplyStun(2.3f);
        defender.TakeHit(ball, shooter, defender.Torso);
        bot.TakeHit(ball, defender, bot.Torso);
        t.Check(!defender.HandsActive && defender.CanParry && defender.Invulnerable && bot.Invulnerable,
            "protection immédiate pour l'humain et le bot, seule la parade reste possible en stun");
        foreach (int h in new[] { 0, 1 })
        {
            var hand = defender.Hands[h].Origin;
            ball.GlobalPosition = hand + Vector3.Right * .19f;
            ball.State = BallState.Flying;
            ball.LastThrower = shooter;
            ball.Target = defender;
            ball.Tier = 3;
            ball.Velocity = Vector3.Left * 19f;
            defender.HandVelocity[h] = Vector3.Right * 2f;
            DefenseHit Contact() => defender.EvaluateDefense(ball, ball.GlobalPosition, hand, GameClock.Now);
            defender.HandTracked[h] = false;
            t.Check(Contact().Kind == DefenseHit.None, "pas de parade sans suivi " + h);
            defender.HandTracked[h] = true;
            defender.RunningCut = true;
            t.Check(Contact().Kind == DefenseHit.None, "sécurité de déplacement maintenue " + h);
            defender.RunningCut = false;
            var hit = Contact();
            t.Check(hit.Kind == DefenseHit.Parry && (int)hit.Hand == h, "parade de la bonne paume " + h);
            defender.ApplyParry(ball, hit.Hand);
            t.Check(ball.State == BallState.Loose && defender.HeldBall == null && defender.StunLeft > 0,
                "balle déviée sans capture ni fin du stun");
            defender.HandVelocity[h] = Vector3.Zero;
        }
        ball.PlaceOnPad(defender.HandPos(HandSide.Right));
        defender.SetButtons(true, true, true, true);
        yield return .06f;
        t.Check(!defender.GuardOpen && defender.HeldBall == null && parries == 2,
            "aucune fenêtre d'attrape ni ramassage pendant le stun");
        defender.GiveBall(ball, HandSide.Right);
        defender.Release(HandSide.Right, Vector3.Right * 15, Vector3.Zero);
        t.Check(defender.HeldBall == ball && !defender.PassToMate(), "tir et passe bloqués");
        defender.SetButtons(false, false, false, false);
        yield return 1.48f;
        defender.TakeHit(ball, shooter, defender.Torso);
        bot.TakeHit(ball, defender, bot.Torso);
        t.Check(defender.Hearts == 1 && bot.Hearts == 1 && hits == 2, "à 1,54 s aucun double dégât");
        yield return .24f;
        t.Check(!defender.Invulnerable && !bot.Invulnerable, "le second impact n'a pas prolongé le délai");
        defender.TakeHit(ball, shooter, defender.Torso);
        t.Check(defender.IsGhost && hits == 3, "la touche suivante compte de nouveau");
    }
}

public sealed class BotTargetSharingTest : IAreneTest
{
    public string Suite => "relance";
    public string Name => "bots_se_partagent_les_cibles";
    public IEnumerable Run(TestContext t)
    {
        BotDriver.ResetNav();
        TribuneFixture.Court(t);
        var bot = t.AddPlayer(Team.Orange, new(-2, 0, 0));
        var mate = t.AddPlayer(Team.Orange, new(-2, 0, -.5f), slot: 1);
        var a = t.AddPlayer(Team.Bleu, new(2, 0, .35f));
        var b = t.AddPlayer(Team.Bleu, new(2, 0, -.35f), slot: 1);
        var driver = new BotDriver(bot);
        bot.Driver = driver;
        var target = driver.PickTarget();
        if (!t.Check(target != null, "première cible disponible")) yield break;
        var other = target == a ? b : a;
        var shot = Ball.Spawn(t.Root, Vector3.Up);
        shot.State = BallState.Flying;
        shot.LastThrower = mate;
        shot.Target = target;
        t.Check(driver.PickTarget() == other, "le partenaire tire déjà sur cet adversaire");
        shot.Target = null;
        target!.ApplyStun(1.7f);
        t.Check(driver.PickTarget() == other, "laisser le contre au partenaire");
        other.Invulnerable = true;
        t.Check(driver.PickTarget() == null, "patienter si les deux adversaires sont indisponibles");
        bot.CounterTarget = target;
        bot.CounterUntil = GameClock.Now + 1;
        t.Check(driver.PickTarget() == target, "le joueur ayant réalisé le catch garde son contre");
        BotDriver.ResetNav();
    }
}

public sealed class CourtBallRecoveryTest : IAreneTest
{
    public string Suite => "relance";
    public string Name => "retour_de_la_meme_balle_en_2m_et_repli_au_plot";
    public IEnumerable Run(TestContext t)
    {
        var court = TribuneFixture.Court(t);
        var players = new Player[4];
        for (int i = 0; i < players.Length; i++)
        {
            var team = i < 2 ? Team.Orange : Team.Bleu;
            players[i] = t.AddPlayer(team, court.StartMark(team, i % 2), slot: i % 2);
        }
        var match = new MatchDirector();
        t.Root.AddChild(match);
        match.Setup(court, players);
        var p = players[0];
        p.IsHuman = p.Compact = true;
        match.StartMatch();
        yield return 3.2f;
        var ball = p.HeldBall!;
        p.Teleport(new(-1, 1.7f, 0));
        players[1].Teleport(new(1, 1.7f, .4f));
        p.DropBall();
        ball.GlobalPosition = new(1, .12f, 0);
        ball.Velocity = Vector3.Zero;
        yield return Tuning.C.Match.CourtReturnAfter - .16f;
        t.Check(ball.State == BallState.Loose, "fenêtre de ramassage libre au sol");
        ball.Velocity = Vector3.Up * 4.5f;
        yield return .24f;
        t.Check(ball.State == BallState.Floating && ball.ReservedFor == p, "le rebond ne réinitialise pas le délai");
        yield return .55f;
        t.Check(ball.GlobalPosition.DistanceTo(p.HandPos(HandSide.Right)) < .8f && p.HeldBall == null,
            "à portée d'index sans forcer une prise");
        p.SetButtons(false, true, false, false);
        yield return .08f;
        t.Check(p.HeldBall == ball && match.NormalBallCount() == 2, "ramassage de la même instance");
        p.SetButtons(false, false, false, false);
        p.DropBall();
        ball.GlobalPosition = new(-4.3f, .12f, 1.42f);
        ball.Velocity = Vector3.Zero;
        yield return Tuning.C.Match.CourtReturnAfter + .55f;
        t.Check(ball.State == BallState.Floating && ball.ReservedFor == p &&
            ball.GlobalPosition.DistanceTo(p.Torso)<.7f && court.LineOfSight(p.HeadPos,ball.GlobalPosition),
            "la tour bloque le retour, réapparition visible à portée du joueur");
        p.GiveBall(ball,HandSide.Left);
        t.Check(ball.ReservedFor==null,"réservation annulée dès la prise");
        p.DropBall();
        p.HandTracked[0]=p.HandTracked[1]=false;
        players[1].HandTracked[0]=players[1].HandTracked[1]=false;
        ball.GlobalPosition = new(-4.3f, .12f, 1.42f);
        ball.Velocity = Vector3.Zero;
        yield return Tuning.C.Match.CourtReturnAfter + .55f;
        t.Check(ball.State==BallState.OnPad, "aucun destinataire disponible, repli au plot");
        t.Check(match.NormalBallCount() == 2 && ball.Holder == null, "aucune duplication");
    }
}
