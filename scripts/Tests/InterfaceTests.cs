using System.Collections;
using System.Linq;
using Godot;

namespace EvaArene;

public sealed class MenuLayersTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "menu_pages_exclusives";
    public IEnumerable Run(TestContext t)
    {
        var menu = new MenuScreen();
        t.Root.AddChild(menu);
        yield return null;
        bool Active(string id) => menu.Buttons[id].IsVisibleInTree() && menu.Buttons[id].CollisionLayer == VrPointer.PressLayer;
        bool Hidden(string id) => !menu.Buttons[id].IsVisibleInTree() && menu.Buttons[id].CollisionLayer == 0;
        t.Check(Active("match") && Active("options") && Hidden("salon"), "seul l'accueil capte le rayon");
        menu.Buttons["options"].Press();
        t.Check(Hidden("match") && Hidden("options") && Active("salon") && Active("retour"), "les réglages remplacent l'accueil");
        if (menu.Salon) menu.Buttons["salon"].Press();
        t.Check(menu.Buttons["turn"].Visible && !menu.Buttons["turn"].Enabled, "lancer imposé en arène");
        menu.Buttons["salon"].Press();
        t.Check(Active("turn"), "lancer sélectionnable chez soi");
        menu.Buttons["retour"].Press();
        t.Check(Active("match") && Hidden("turn") && Hidden("retour"), "retour sans cible invisible");
    }
}

public sealed class CompactPossessionTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "prise_deux_mains_et_transfert";
    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        p.IsHuman = p.Compact = true;
        var right = p.Hands[0];
        right.Origin += Vector3.Back * .2f;
        p.SetPose(p.Head, p.Hands[0], right, GameClock.Dt);
        var b = Ball.Spawn(t.Root, p.Hands[0].Origin);
        p.SetButtons(true, false, false, false);
        yield return .1f;
        double since = b.HeldSince;
        p.SetButtons(true, true, true, true);
        yield return .11f;
        t.Check(p.HeldBall == b && p.HeldHand == HandSide.Left, "la seconde pression ne déplace pas la balle");
        p.SetButtons(true, false, true, false);
        yield return .05f;
        t.Check(p.HeldHand == HandSide.Left, "rien ne tombe à la réouverture de la main libre");
        p.SetButtons(false, true, false, true);
        t.Check(p.TryHandOff(HandSide.Right) && p.HeldHand == HandSide.Right && b.HeldSince == since, "transfert au relâchement du porteur");
        int throws = 0;
        GameEvents.BallThrown += (ball, by, target, tier, pass, counter) => throws++;
        p.SetButtons(false, false, false, false);
        p.Release(HandSide.Right, Vector3.Zero, Vector3.Zero);
        t.Check(b.State == BallState.Loose && throws == 0, "une ouverture au repos ne crée pas de tir");
    }
}

public sealed class CompactGuardTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "catch_avant_ramassage";
    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        p.IsHuman = p.Compact = true;
        var q = t.AddPlayer(Team.Bleu, Vector3.Right * 4);
        p.SetButtons(true, false, false, false);
        yield return .58f;
        t.Check(!p.GuardOpen && p.HandsActive, "aucun blocage après une prise à vide en Test 2 m");
        p.SetButtons(false, false, false, false);
        yield return .05f;
        var other = Ball.Spawn(t.Root, p.Hands[1].Origin);
        var b = Ball.Spawn(t.Root, p.Torso + Vector3.Right * 3);
        b.LastThrower = q;
        b.State = BallState.Flying;
        b.Target = p;
        b.Velocity = Vector3.Left * 8;
        b.ThrownAt = GameClock.Now;
        b.ThrowOrigin = b.GlobalPosition;
        b.BeginFlight(8, false, HandSide.Right);
        p.SetButtons(false, true, false, false);
        yield return .05f;
        t.Check(p.GuardOpen && p.HeldBall == null && other.IsFree, "la balle au sol ne détourne pas le catch");
        b.Tier = 2;
        var at = p.Hands[1].Origin + Vector3.Up * .48f;
        var hit = p.EvaluateDefense(b, at, at + Vector3.Right * .01f, GameClock.Now);
        t.Check(hit.Kind == DefenseHit.Catch && hit.Hand == HandSide.Right, "prise à une main en petit espace");
        b.Kind = BallKind.Bomb;
        t.Check(p.EvaluateDefense(b, at, at + Vector3.Right * .01f, GameClock.Now).Kind != DefenseHit.Catch, "bombe toujours à deux mains");
    }
}

public sealed class CompactQuickThrowTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "petit_lancer_sans_armement";
    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        var q = t.AddPlayer(Team.Bleu, Vector3.Right * 5);
        p.IsHuman = p.Compact = true;
        var b = Ball.Spawn(t.Root, p.Hands[1].Origin);
        p.GiveBall(b, HandSide.Right);
        p.Release(HandSide.Right, p.Gaze * 1.35f, Vector3.Zero);
        t.Check(b.State == BallState.Flying && b.Target == q && b.Velocity.Length() > 5, "petit geste en direction de la cible");
        yield break;
    }
}

public sealed class AutoTraceTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "trace_auto_reprise_rotation";
    public IEnumerable Run(TestContext t)
    {
        var rig = VrTestData.NewRig(t);
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        var recorder = new PlayTrace { Rig = rig, Human = p, AutoStart = true };
        t.Root.AddChild(recorder);
        var first = recorder.TracePath;
        t.Check(recorder.Recording, "démarrage sans appui sur B");
        yield return .12f;
        recorder.Notification((int)Node.NotificationApplicationFocusOut);
        t.Check(!recorder.Recording && FileAccess.GetFileAsString(first).Contains(",pose,"), "fichier écrit et fermé à la perte de focus");
        recorder.Notification((int)Node.NotificationApplicationFocusIn);
        var second = recorder.TracePath;
        t.Check(recorder.Recording && second != first, "reprise vers un nouveau fichier");
        yield return .12f;
        recorder.SegmentMs = 0;
        yield return null;
        recorder.SegmentMs = 300000;
        var third = recorder.TracePath;
        t.Check(recorder.Recording && third != second, "rotation sans intervention");
        recorder.Stop();
        foreach (var path in new[] { first, second, third }) DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        var names = Enumerable.Range(1, 13).Select(i => $"trace-auto-20261220-1830{i:00}-000.csv");
        var old = PlayTrace.Expired(names.Reverse().Append("trace-20261220-183000-000.csv").ToArray());
        t.Check(old.Length == 1 && old[0] == names.First(), "seul le plus ancien segment automatique est retiré");
    }
}

public sealed class TouchSequenceTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "prise_mixte_et_lacher_precoce";
    public IEnumerable Run(TestContext t)
    {
        bool oldSalon = Main.Salon, oldGesture = ShowcaseSettings.Physical;
        Main.Salon = ShowcaseSettings.Physical = true;
        try
        {
            var rig = VrTestData.NewRig(t);
            var p = t.AddPlayer(Team.Orange, Vector3.Zero, new VrDriver(rig));
            p.IsHuman = true;
            rig.Camera.Position = Vector3.Up * 1.65f;
            rig.Controllers[0].Position = new(-.18f, 1.4f, -.3f);
            rig.Controllers[1].Position = new(.18f, 1.4f, -.3f);
            yield return .08f;
            var ball = Ball.Spawn(t.Root, p.Hands[0].Origin);
            rig.Hands[0].SimGrip = 1;
            yield return .04f;
            rig.Hands[0].SimTrigger = 1;
            yield return .05f;
            rig.Hands[1].SimGrip = .7f;
            yield return .1f;
            rig.Hands[1].SimGrip = .2f;
            yield return .05f;
            t.Check(p.HeldBall == ball && p.HeldHand == HandSide.Left, "la poignée libre ne vole ni ne lâche la balle");
            rig.Hands[0].SimGrip = 0;
            yield return .15f;
            // Ouverture avant le pic de vitesse, petit geste vers l'avant au dernier instant.
            rig.Hands[0].SimTrigger = .8f;
            rig.Controllers[0].Position += Vector3.Forward * .012f;
            yield return null;
            rig.Hands[0].SimTrigger = .1f;
            rig.Controllers[0].Position += Vector3.Forward * .032f;
            yield return null;
            t.Check(ball.State == BallState.Flying && ball.Velocity.Dot(p.Gaze) > 1, "le mouvement à l'ouverture a produit un vrai tir");
        }
        finally
        {
            Main.Salon = oldSalon;
            ShowcaseSettings.Physical = oldGesture;
        }
    }
}

public sealed class PracticeCourtTest : IAreneTest
{
    public string Suite => "arene";
    public string Name => "atelier_sans_obstacles_du_match";
    public IEnumerable Run(TestContext t)
    {
        var a = new Arena();
        t.Root.AddChild(a);
        a.Build(MapLayout.Load("res://maps/halle10.json"));
        var start = new Vector3(-5, 1.6f, 1.4f);
        var end = new Vector3(0, 1.6f, 1.4f);
        yield return null;
        t.Check(!a.LineOfSight(start, end), "tour en place");
        a.UsePracticeCourt(true);
        var court = new PracticeCourt();
        t.Root.AddChild(court);
        yield return null;
        t.Check(a.LineOfSight(start, end), "aucune tour invisible");
        t.Check(!a.LineOfSight(start, start + Vector3.Back * 4), "paroi de l’atelier active");
        court.QueueFree();
        a.UsePracticeCourt(false);
        yield return null;
        t.Check(!a.LineOfSight(start, end) && a.Visible, "obstacles et décor rétablis");
    }
}

public sealed class RoomPoseTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "salle_pose_et_adresses";
    public IEnumerable Run(TestContext t)
    {
        var pose = new Transform3D(new Basis(Vector3.Up, .81f), new Vector3(-3.1f, 1.6f, 2.4f));
        using var buffer = new System.IO.MemoryStream();
        using var writer = new System.IO.BinaryWriter(buffer);
        RoomWire.Pose(writer, pose);
        RoomWire.Vector(writer, new Vector3(float.NaN, 0, 0));
        buffer.Position = 0;
        using var reader = new System.IO.BinaryReader(buffer);
        t.Check(RoomWire.Pose(reader).IsEqualApprox(pose), "la pose survit à la transmission");
        bool rejected = false;
        try { RoomWire.Vector(reader); }
        catch (System.IO.InvalidDataException) { rejected = true; }
        t.Check(rejected, "une position non finie est refusée");
        t.Check(RoomWire.Private(System.Net.IPAddress.Loopback) && RoomWire.Private(System.Net.IPAddress.Parse("192.168.3.2")) &&
            !RoomWire.Private(System.Net.IPAddress.Parse("203.0.113.1")), "boucle locale et adresses privées seulement");
        yield break;
    }
}

public sealed class HomeChargeTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "charge_automatique_et_tir_proche";
    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        var q = t.AddPlayer(Team.Bleu, new(1.7f,0,0));
        p.Compact = p.IsHuman = true;
        var b = CT.Hold(t,p);
        yield return .28f;
        t.Check(p.Armed && p.LockTarget == q && p.Charge01 is > 0 and < .5f, "premier palier en cours main basse");
        yield return .33f;
        t.Check(p.ChargeTier == 1, "première vibration");
        yield return 2.45f;
        t.Check(p.ChargeTier == 2 && p.Charge01 == 1f, "pleine puissance stable");
        p.Release(HandSide.Right, p.Gaze*2.15f,Vector3.Zero);
        t.Check(b.Target == q && b.Velocity.Length() > 13f, "pas de ralenti sur un verrou proche");
        yield return .04f;
        t.Check(b.Velocity.Length() > 12f, "pas de freinage à la deuxième image");
        yield return .20f;
        t.Check(q.Hearts == 1, "touche cohérente au corps à corps");
        t.Check(ThrowMath.HomeSpeed(22,3) <= Tuning.C.Throw.VMax, "plafond de vitesse conservé");
    }
}

public sealed class HomeAimTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "choix_cible_et_passe_prioritaire";
    public IEnumerable Run(TestContext t)
    {
        var (p,d) = CT.Mk(t,Team.Orange,new(0,1.65f,0),Vector3.Right);
        p.IsHuman = p.Compact = true;
        var first = t.AddPlayer(Team.Bleu,new(5,0,0));
        var second = t.AddPlayer(Team.Bleu,new(5,0,1.55f),null,1);
        var mate = t.AddPlayer(Team.Orange,new(-2,0,2),null,1);
        var b = CT.Hold(t,p);
        yield return .2f;
        t.Check(p.LockTarget == first,"première cible");
        d.LookAtPoint(second.HeadPos);
        yield return .03f;
        t.Check(p.LockTarget == first,"ne saute pas sur une oscillation");
        yield return .16f;
        t.Check(p.LockTarget == second,"le regard tranche entre deux adversaires proches");
        t.Check(p.PassToMate() && b.IsPass && b.Target == mate,"la passe l'emporte sur le verrou");
    }
}

public sealed class HomeMarkTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "salon_sans_marque_physique";
    public IEnumerable Run(TestContext t)
    {
        var arena = new Arena();
        t.Root.AddChild(arena);
        arena.Build(MapLayout.Load("res://maps/halle10.json"));
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        var m = new MatchDirector();
        t.Root.AddChild(m);
        m.Setup(arena,new[]{p});
        p.IsHuman = p.Arcade = true;
        t.Check(m.OnMark(p), "salon à la gâchette");
        p.Arcade = false;
        t.Check(!m.OnMark(p), "marque physique exigée en arène");
        p.Compact = true;
        t.Check(m.OnMark(p), "petit espace au geste");
        yield break;
    }
}

public sealed class HomeMotionTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "ouverture_avant_acceleration";
    public IEnumerable Run(TestContext t)
    {
        var f = Vector3.Forward;
        Vector3 Late(float displacement,float speed) =>
            VrDriver.FollowThrough(Vector3.Zero,f*displacement, f*speed,f);
        t.Check(Late(.038f,1.4f).Length()>2, "accélération après ouverture");
        t.Check(Late(.004f,.2f) == Vector3.Zero, "ouverture immobile");
        t.Check(Late(.5f,2f)==Vector3.Zero && Late(-.04f,-1.7f)==Vector3.Zero, "saut de poste et retour du bras exclus");
        t.Check(VrDriver.FollowThrough(f*3,f*.05f,f*4,f) == f*3, "un tir valide reste immédiat");
        var ip = System.Net.IPAddress.Parse("192.168.10.37");
        var list = new RoomList();
        var id = System.Guid.NewGuid();
        t.Check(list.Single == null, "pas de connexion sans réponse");
        list.Add(id,"10.0.0.4");
        list.Add(id,ip.ToString());
        t.Check(list.Count == 1 && list.Single == ip.ToString(), "un PC, deux interfaces, connexion directe");
        list.Add(System.Guid.NewGuid(),"192.168.10.44");
        t.Check(list.Count == 2 && list.Single == null, "deux PC demandent un choix");
        t.Check(!RoomWire.Private(System.Net.IPAddress.Parse("203.0.113.1")), "pas de salle Internet");
        var mask = System.Net.IPAddress.Parse("255.255.254.0");
        t.Check(RoomDiscovery.Broadcast(ip,mask).ToString()=="192.168.11.255","diffusion sur un réseau /23");
        yield break;
    }
}

public sealed class HeldBallControls : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "service_index_uniquement_deux_cotes";
    public IEnumerable Run(TestContext t)
    {
        bool old = Main.Salon, physical = ShowcaseSettings.Physical;
        Main.Salon = ShowcaseSettings.Physical = true;
        try
        {
            var rig = VrTestData.NewRig(t);
            var driver = new VrDriver(rig);
            var p = t.AddPlayer(Team.Orange,Vector3.Zero,driver);
            p.IsHuman = true;
            rig.Camera.Position = new(0,1.66f,0);
            rig.Controllers[0].Position = new(-.25f,1.32f,-.2f);
            rig.Controllers[1].Position = new(.25f,1.32f,-.2f);
            int count = 0;
            GameEvents.BallThrown += (b,who,target,tier,pass,counter) => { if (who == p) count++; };
            yield return .05f;
            var q = t.AddPlayer(Team.Bleu,p.HeadPos + p.Gaze*6f - Vector3.Up*1.66f);
            var first = CT.Hold(t,p);
            yield return .15f;
            t.Check(p.LockTarget == q && !p.Grab[1], "service en main ouverte et visée disponible");
            rig.Hands[1].SimGrip = 1;
            yield return .05f;
            t.Check(first.State==BallState.Held && count==0 && !p.Grab[1],"le majeur ne tire pas au service");
            rig.Hands[1].SimTrigger=1;
            yield return .12f;
            rig.Hands[1].SimTrigger=0;
            yield return .04f;
            t.Check(first.State==BallState.Flying && first.Target==q && count==1,"index droit même avec la poignée serrée");
            rig.Hands[1].SimGrip = 0;
            yield return .05f;
            t.Check(count == 1, "pas de deuxième tir au relâchement");
            var second = CT.Hold(t,p,HandSide.Left);
            yield return .14f;
            rig.Hands[1].SimGrip = 1;
            yield return .04f;
            t.Check(p.HeldBall == second, "la poignée libre ne tire pas");
            rig.Hands[0].SimGrip = 1;
            yield return .04f;
            t.Check(p.HeldBall==second && count==1 && !p.Grab[0],"deux poignées, balle en main");
            rig.Hands[0].SimTrigger=1;
            yield return .12f;
            rig.Hands[0].SimTrigger=0;
            yield return .04f;
            t.Check(p.HeldBall==null && count==2,"index gauche");
        }
        finally { Main.Salon = old; ShowcaseSettings.Physical = physical; }
    }
}

public sealed class IndependentHandsTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "main_libre_maintenue_et_reprise";
    public IEnumerable Run(TestContext t)
    {
        bool old = Main.Salon, physical = ShowcaseSettings.Physical;
        Main.Salon = ShowcaseSettings.Physical = true;
        try
        {
            var rig = VrTestData.NewRig(t);
            var driver = new VrDriver(rig);
            var p = t.AddPlayer(Team.Orange,Vector3.Zero,driver);
            p.IsHuman = true;
            rig.Camera.Position = new(0,1.65f,0);
            rig.Controllers[0].Position = new(-.3f,1.28f,-.3f);
            rig.Controllers[1].Position = new(.3f,1.28f,-.3f);
            rig.Hands[0].SimGrip = 1;
            rig.Hands[1].SimGrip = 1;
            rig.Hands[1].SimTrigger = 1;
            yield return .04f;
            var target = t.AddPlayer(Team.Bleu,p.HeadPos+p.Gaze*6f-Vector3.Up*1.65f);
            var b = CT.Hold(t,p);
            driver.Resume();
            yield return .22f;
            t.Check(p.HeldBall == b && p.Grab[1], "aucun tir spontané après une reprise doigts fermés");
            rig.Hands[1].SimGrip = 0;
            yield return .06f;
            t.Check(p.HeldBall == b && p.Grab[1], "ouvrir le majeur en gardant l'index conserve la balle");
            rig.Hands[1].SimTrigger = 0;
            yield return .06f;
            t.Check(b.State == BallState.Flying && b.Target == target, "l'ouverture avec verrou suffit même si l'autre main reste serrée");
            rig.Hands[1].SimTrigger = 1;
            rig.Hands[1].SimGrip = 1;
            var next = CT.Hold(t,p);
            yield return .24f;
            t.Check(p.HeldBall == next && p.Grab[1], "prise à deux doigts sans relâcher immédiatement");
            rig.Hands[1].SimGrip = 0;
            yield return .04f;
            rig.Hands[1].SimGrip = 1;
            yield return .04f;
            t.Check(p.HeldBall==next,"la poignée ne lance pas non plus après un catch");
            rig.Hands[1].SimTrigger=0;
            yield return .05f;
            t.Check(next.State==BallState.Flying,"la gâchette haute commande le renvoi");
        }
        finally { Main.Salon = old; ShowcaseSettings.Physical = physical; }
    }
}

public sealed class GripCannotRelease : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "majeur_ne_declenche_pas_de_tir";
    public IEnumerable Run(TestContext t)
    {
        bool old = Main.Salon, physical = ShowcaseSettings.Physical;
        Main.Salon = ShowcaseSettings.Physical = true;
        try
        {
            var rig = VrTestData.NewRig(t);
            var p = t.AddPlayer(Team.Orange,Vector3.Zero,new VrDriver(rig));
            p.IsHuman = true;
            rig.Camera.Position = new(0,1.66f,0);
            rig.Controllers[0].Position = new(-.26f,1.32f,-.2f);
            rig.Controllers[1].Position = new(.26f,1.32f,-.2f);
            yield return .06f;
            var target = t.AddPlayer(Team.Bleu,p.HeadPos + p.Gaze*6f - Vector3.Up*1.66f);
            rig.Hands[1].SimGrip = 1;
            yield return .06f;
            var ball = CT.Hold(t,p);
            yield return .3f;
            t.Check(p.HeldBall == ball && p.LockTarget == target, "le majeur n'ouvre pas le tir à la prise");
            rig.Hands[1].SimGrip = 0;
            yield return .05f;
            t.Check(ball.State==BallState.Held && !p.Grab[1] && p.HeldBall==ball,"ouvrir le majeur seul garde la balle");
        }
        finally { Main.Salon = old; ShowcaseSettings.Physical = physical; }
    }
}

/// <summary>Le terrain se choisit à l'accueil sur cinq grandes vignettes (plus dans les réglages).</summary>
public sealed class MenuVignettesTerrain : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "menu_vignettes_terrain";
    public IEnumerable Run(TestContext t)
    {
        var before = Main.SelectedCourt;
        var menu = new MenuScreen();
        t.Root.AddChild(menu);
        yield return null;
        bool Active(string id) => menu.Buttons[id].IsVisibleInTree() && menu.Buttons[id].CollisionLayer == VrPointer.PressLayer;
        for (int i = 0; i < Courts.Count; i++) t.Check(Active("terrain_" + i), $"vignette {Courts.Titles[i]} absente de l'accueil");
        t.Check(!menu.Buttons.ContainsKey("carte"), "le choix du terrain a quitté les réglages");
        menu.Buttons["terrain_" + (int)CourtId.Quartier].Press();
        t.Check(Main.SelectedCourt == CourtId.Quartier, "la vignette choisit le terrain");
        menu.Buttons["terrain_" + (int)CourtId.Halle].Press();
        t.Check(Main.SelectedCourt == CourtId.Halle, "une autre vignette change le terrain");
        menu.Buttons["options"].Press();
        t.Check(!Active("terrain_0"), "pas de vignette sous les réglages");
        menu.Buttons["retour"].Press();
        t.Check(Active("terrain_0"), "vignettes de retour avec l'accueil");
        Main.SelectedCourt = before;
    }
}
