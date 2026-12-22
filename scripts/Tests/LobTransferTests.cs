using System.Collections;
using System.IO;
using Godot;

namespace EvaArene;

public sealed class LobTransferLocalTest : IAreneTest
{
    public string Suite => "relance";
    public string Name => "deux_index_lob_avec_elan_transfert_au_repos";

    public IEnumerable Run(TestContext t)
    {
        bool salon = Main.Salon, physical = ShowcaseSettings.Physical;
        Main.Salon = ShowcaseSettings.Physical = true;
        try
        {
            var rig = VrTestData.NewRig(t);
            var p = t.AddPlayer(Team.Orange, Vector3.Zero, new VrDriver(rig));
            p.IsHuman = true;
            rig.Camera.Position = new(0, 1.58f, 0);
            int throws = 0;
            GameEvents.BallThrown += (b, by, to, tier, pass, counter) => throws++;
            foreach (int side in new[] { 0, 1 })
            foreach (bool moving in new[] { false, true })
            {
                for (int h = 0; h < 2; h++)
                {
                    rig.Hands[h].SimTrigger = rig.Hands[h].SimGrip = 0;
                    rig.Controllers[h].Position = new(h == 0 ? -.07f : .07f, 1.30f, -.21f);
                }
                yield return .12f;
                var b = CT.Hold(t, p, (HandSide)side);
                double since = b.HeldSince;
                int before = throws;
                foreach (var hand in rig.Hands) hand.SimTrigger = hand.SimGrip = 1;
                yield return .25f;
                t.Check(p.Turn.IsLob && (int)p.HeldHand == side &&
                    p.Hands[0].Origin.DistanceTo(p.Hands[1].Origin) < .32f, "deux index, deux paumes proches");
                if (moving)
                    for (int i = 0; i < 6; i++)
                    {
                        foreach (var controller in rig.Controllers)
                            controller.Position += new Vector3(0, .018f, -.047f);
                        yield return null;
                    }
                rig.Hands[side].SimTrigger = 0;
                yield return .04f;
                if (moving)
                    t.Check(throws == before + 1 && p.HeldBall == null && b.State == BallState.Flying &&
                        b.IsLob && b.Velocity.Y > 0, "le lob part malgré l'autre index serré, main " + side);
                else
                    t.Check(throws == before && p.HeldBall == b && (int)p.HeldHand == 1-side &&
                        b.HeldSince == since, "transfert à l'arrêt avant l'aide 2 m, main " + side);
                b.Despawn();
                yield return null;
            }
        }
        finally { Main.Salon = salon; ShowcaseSettings.Physical = physical; }
    }
}

public sealed class LobTransferHostTest : IAreneTest
{
    public string Suite => "relance";
    public string Name => "arbitrage_hote_lob_transfert_courbe_et_passe";

    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        p.IsHuman = p.Compact = true;
        var mate = t.AddPlayer(Team.Orange, new(3, 0, 1), slot: 1);
        var ball = CT.Hold(t, p);
        foreach (int h in new[] { 0, 1 })
        {
            var hand = (HandSide)h;
            var other = (HandSide)(1-h);
            var palm = p.Torso + Vector3.Right * .26f;
            p.SetPose(p.Head, new(p.Head.Basis, palm), new(p.Head.Basis, palm + Vector3.Back * .24f), 1.0/72);
            void Prepare(bool lob)
            {
                p.GiveBall(ball, hand);
                p.SetButtons(true, true, lob, true);
                var outgoing = new RoomHost.GripFrames();
                outgoing.Add(RoomHost.PoseFrame.Capture(p), 1);
                p.SetButtons(h != 0, h != 1, false, true);
                using var packet = new MemoryStream();
                using var writer = new BinaryWriter(packet);
                outgoing.Write(writer, RoomHost.PoseFrame.Capture(p), 1.06, true);
                packet.Position = 0;
                var received = new RoomHost.GripFrames();
                using var reader = new BinaryReader(packet);
                var frame = received.Read(reader, true);
                p.SetPose(frame.Head, frame.Left, frame.Right, 1.0/72);
                p.SetButtons((frame.Buttons & 1) != 0, (frame.Buttons & 2) != 0,
                    (frame.Buttons & 4) != 0, (frame.Buttons & 8) != 0);
                received.Apply(p, true, 1.06);
            }

            Prepare(true);
            double since = ball.HeldSince;
            t.Check(RoomHost.ResolveRelease(p, hand, Vector3.Zero, Vector3.Zero, TurnShot.Lob) &&
                p.HeldHand == other && p.HeldBall == ball && ball.HeldSince == since, "transfert hôte " + hand);
            foreach (float speed in new[] { Tuning.C.Vr.MinThrowSpeed, 2.4f, 5f, 8f })
            {
                Prepare(true);
                t.Check(RoomHost.ResolveRelease(p, hand, Vector3.Right * speed, Vector3.Zero, TurnShot.Lob) &&
                    p.HeldBall == null && ball.IsLob && ball.Velocity.Y > 0, $"lob hôte {hand} / {speed} m/s");
            }
            Prepare(false);
            t.Check(!RoomHost.ResolveRelease(p, hand, Vector3.Right * 8, Vector3.Zero, TurnShot.Lob) &&
                p.HeldBall == ball && p.HeldHand == hand, "refus d'un lob sans les deux poignées");
            Prepare(false);
            t.Check(RoomHost.ResolveRelease(p, hand, Vector3.Right * 8, Vector3.Zero, TurnShot.Side) &&
                ball.Bend > 0 && !ball.IsLob && p.HeldBall == null, "courbe maintenue " + hand);
            Prepare(true);
            t.Check(p.PassToMate() && ball.IsPass && ball.Target == mate && !ball.IsLob, "passe prioritaire " + hand);
        }
        yield break;
    }
}

public sealed class GuardReplicaTest : IAreneTest
{
    public string Suite => "relance";
    public string Name => "la_garde_repliquee_est_lisible_par_le_casque";
    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        var prior = RoomClient.Current;
        var replica = new RoomClient();
        try
        {
            RoomClient.Current = replica;
            p.HandsState = HandsState.Guard;
            t.Check(p.GuardOpen, "la fenêtre annoncée par la régie est ouverte");
            p.HandsState = HandsState.Free;
            t.Check(!p.GuardOpen, "la fenêtre est refermée");
        }
        finally { RoomClient.Current = prior; replica.Free(); }
        yield break;
    }
}
