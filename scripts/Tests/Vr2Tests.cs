using System.Collections;
using Godot;

namespace EvaArene;

/// <summary>Zone cliquable factice pour tester le pointeur.</summary>
public partial class FakePressable : Area3D, IVrPressable
{
    public int Presses, HoverOn, HoverOff;
    public void Hover(bool on) { if (on) HoverOn++; else HoverOff++; }
    public void Press() => Presses++;
}

public sealed class Vr2PcDriverMove : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "pc_vitesse_et_bornes";
    public IEnumerable Run(TestContext t)
    {
        var d = new PcDriver { Manual = true };
        t.Root.AddChild(d);
        var p = t.AddPlayer(Team.Orange, new Vector3(6.9f, 0, 0), d);
        d.Yaw = -Mathf.Pi / 2f; // regard +X
        d.MoveInput = new Vector2(0, 1);
        yield return 0.5f;
        t.Check(p.HeadPos.X <= 7.001f, "borné à X = 7");
        t.Near(p.HeadPos.Y, 1.7f, 0.01f, "tête à 1,7 m");
        t.Check(t.Root.GetChildCount() > 0 && d.Camera != null, "caméra créée");
        d.Yaw = 0; d.MoveInput = new Vector2(0, 1); // vers −Z
        p.Teleport(new Vector3(0, 1.7f, 0));
        yield return null;
        var a = p.HeadPos;
        yield return 1.0f;
        float speed = new Vector2(p.HeadPos.X - a.X, p.HeadPos.Z - a.Z).Length();
        t.Check(speed <= 1.62f, $"vitesse ≤ 1,6 m/s ({speed:0.00})");
        yield return 4f;
        t.Check(p.HeadPos.Z >= -3.501f, "borné à Z = −3,5");
    }
}

public sealed class Vr2PcDriverThrow : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "pc_arme_et_lance";
    public IEnumerable Run(TestContext t)
    {
        var d = new PcDriver { Manual = true };
        t.Root.AddChild(d);
        var p = t.AddPlayer(Team.Orange, new Vector3(-3, 0, 0), d);
        d.Yaw = -Mathf.Pi / 2f;
        yield return null;
        d.AimHeld = true;
        yield return 0.2f;
        var gaze = -p.Head.Basis.Z;
        float behind = (p.HandPos(HandSide.Right) - p.HeadPos).Dot(gaze);
        t.Check(behind < -0.05f, $"main droite derrière la tête ({behind:0.00})");
        t.Check(p.Modifier[1], "gâchette droite signalée");
        d.AimHeld = false;
        yield return 0.3f;
        float front = (p.HandPos(HandSide.Right) - p.HeadPos).Dot(gaze);
        t.Check(front > 0.1f, "geste avant terminé, main devant");
        d.GripHeld = true;
        yield return 0.1f;
        t.Check(p.Grab[1], "grip = clic droit");
    }
}

public sealed class PcLeftThrow : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "pc_lance_apres_reception_gauche";
    public IEnumerable Run(TestContext t)
    {
        var driver = new PcDriver { Manual = true, Yaw = -Mathf.Pi / 2f };
        t.Root.AddChild(driver);
        var p = t.AddPlayer(Team.Orange, new Vector3(-3,0,0), driver);
        yield return null;
        var ball = Ball.Spawn(t.Root,p.HandPos(HandSide.Left));
        p.GiveBall(ball,HandSide.Left);
        driver.AimHeld=true;
        yield return .22f;
        t.Check(p.Modifier[0] && !p.Modifier[1], "charge dans la main de réception");
        driver.AimHeld=false;
        yield return .23f;
        t.Check(p.HeldBall==null && ball.LastThrower==p && ball.Velocity.X>0,"la balle part vers la cible");
    }
}

public sealed class Vr2Pointer : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "pointeur_presse";
    public IEnumerable Run(TestContext t)
    {
        var btn = new FakePressable { CollisionLayer = VrPointer.PressLayer, CollisionMask = 0, Position = new Vector3(0, 1.5f, -3) };
        btn.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1, 1, 0.2f) } });
        t.Root.AddChild(btn);
        var origin = new Node3D { Position = new Vector3(0, 1.5f, 0) };
        t.Root.AddChild(origin);
        bool trig = false;
        var ptr = new VrPointer();
        t.Root.AddChild(ptr);
        ptr.Init(origin, () => trig);
        yield return null; yield return null; yield return null;
        t.Check(btn.HoverOn == 1, $"survol (Hover(true) x{btn.HoverOn})");
        t.Check(btn.Presses == 0, "pas de clic sans gâchette");
        trig = true;
        yield return null; yield return null; yield return null;
        t.Check(btn.Presses == 1, $"un seul Press sur front montant ({btn.Presses})");
        trig = false;
        origin.Rotation = new Vector3(0, Mathf.Pi / 2f, 0);
        yield return null; yield return null; yield return null;
        t.Check(btn.HoverOff == 1, "Hover(false) quand le rayon quitte");
    }
}

public sealed class Vr2SalonBounds : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "salon_borne_et_lisse";
    public IEnumerable Run(TestContext t)
    {
        PlayArea.LocalToMap = PlayArea.Default(new Vector3(6.5f, 0, 0));
        var s = new SalonMove();
        var head = new Vector3(6.5f, 1.7f, 0);
        var gaze = Vector3.Right;
        s.Step(1 / 72.0, new Vector2(0, 1), 0, head, gaze);
        float v1 = s.Velocity.Length();
        t.Check(v1 > 0 && v1 < 1.8f * 0.5f, $"vitesse lissée : démarrage progressif ({v1:0.00})");
        for (int i = 0; i < 72 * 3; i++)
        {
            s.Step(1 / 72.0, new Vector2(0, 1), 0, head, gaze);
            head = new Vector3(PlayArea.LocalToMap.Origin.X, 1.7f, PlayArea.LocalToMap.Origin.Z);
            t.Check(s.Velocity.Length() <= 1.8001f, "vitesse ≤ 1,8 m/s");
        }
        t.Check(head.X <= 7.0001f, $"salon borné à X = 7 ({head.X:0.00})");
        t.Check(s.Vignette > 0.2f, "vignette de confort active en mouvement");
        yield return null;
    }
}

public sealed class Vr2SalonSnap : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "salon_cran_30";
    public IEnumerable Run(TestContext t)
    {
        PlayArea.LocalToMap = PlayArea.Default(new Vector3(-2f, 0, 1f));
        var headLocal = new Vector3(0.2f, 1.7f, -0.3f);
        var before = PlayArea.ToMap(headLocal);
        var yawBefore = PlayArea.LocalToMap.Basis.GetEuler().Y;
        var s = new SalonMove();
        s.Step(1 / 72.0, Vector2.Zero, 1f, before, Vector3.Right);
        var after = PlayArea.ToMap(headLocal);
        t.Check(before.DistanceTo(after) < 0.001f, "la tête garde le même point carte");
        float dy = Mathf.Abs(Mathf.Wrap(PlayArea.LocalToMap.Basis.GetEuler().Y - yawBefore, -Mathf.Pi, Mathf.Pi));
        t.Near(Mathf.RadToDeg(dy), 30f, 0.1f, "cran de 30°");
        s.Step(1 / 72.0, Vector2.Zero, 1f, after, Vector3.Right); // joystick maintenu : pas de second cran
        float dy2 = Mathf.Abs(Mathf.Wrap(PlayArea.LocalToMap.Basis.GetEuler().Y - yawBefore, -Mathf.Pi, Mathf.Pi));
        t.Near(Mathf.RadToDeg(dy2), 30f, 0.1f, "un seul cran tant que le joystick reste poussé");
        t.Check(s.Vignette > 0.3f, "vignette pulsée au cran");
        yield return null;
        PlayArea.LocalToMap = PlayArea.Default();
    }
}

public sealed class SalonCadenceTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "salon_marche_et_rotation";
    public IEnumerable Run(TestContext t)
    {
        const float dt = 1f/72;
        var walk = new StepWalk();
        float pace = 0;
        for (int i=0; i<144; i++)
            pace += walk.Sample(dt, 1.65f + .004f*Mathf.Sin(i), true);
        t.Check(pace == 0, "pas de dérive au repos");
        for (int i=0; i<144; i++)
            pace = walk.Sample(dt, 1.65f + .022f*Mathf.Sin(Mathf.Tau*i/36), true);
        t.Check(pace > .5f && pace < .85f, "marche à deux pas par seconde");
        t.Check(walk.Sample(dt, 1.65f, false) == 0, "relâcher X arrête la marche");
        for (int i=0; i<144; i++)
            t.Check(walk.Sample(dt, 1.65f - .4f*Mathf.Sin(Mathf.Pi*i/144), true) == 0, "flexion isolée");
        var saved = PlayArea.LocalToMap;
        PlayArea.LocalToMap = Transform3D.Identity;
        var head = new Vector3(.3f,1.7f,.5f);
        var move = new SalonMove();
        for (int i=0; i<72; i++) move.Step(dt,Vector2.Zero,1,head,Vector3.Forward,90);
        t.Near(PlayArea.ToMap(head).DistanceTo(head),0,.001f,"pivot sur la tête");
        t.Near((PlayArea.LocalToMap.Basis*Vector3.Forward).X,1,.001f,"quart de tour à droite");
        PlayArea.LocalToMap = saved;
        yield return null;
    }
}

public sealed class SalonArcadeTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "salon_poignee_charge_verrou_et_perte_suivi";
    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange, Vector3.Zero);
        var target = t.AddPlayer(Team.Bleu, Vector3.Right * 6);
        p.Arcade = true;
        var b = Ball.Spawn(t.Root, p.HandPos(HandSide.Right));
        p.GiveBall(b, HandSide.Right);
        var input = new ArcadeTrigger();
        input.Update(p, false, false, true);
        input.Update(p, true, false, true);
        yield return null;
        t.Check(!p.Armed, "la validation du menu ne tire pas");
        input.Update(p, true, false, false);
        input.Update(p, true, false, true);
        yield return .12f;
        t.Check(p.Armed && p.LockTarget == target, "verrou sans geste");
        p.HandTracked[1] = false;
        input.Update(p, true, false, false);
        yield return null;
        t.Check(p.HeldBall == b, "pas de tir à la perte de suivi");
        p.HandTracked[1] = true;
        input.Update(p, true, false, false);
        input.Update(p,true,true,false);
        yield return .07f;
        t.Check(!p.Armed && p.HeldBall==b,"la main libre ne tire pas");
        input.Update(p,true,false,false);
        input.Update(p,true,false,true);
        yield return Tuning.C.Throw.TierEvery + .1f;
        t.Check(p.ChargeTier > 0, "charge sans mouvement");
        input.Update(p, true, false, false);
        t.Check(p.HeldBall == null && b.Target == target && b.Tier > 0, "tir guidé au relâchement");
    }
}

public sealed class SalonLandingTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "salon_destination_securisee";
    public IEnumerable Run(TestContext t)
    {
        var arena = t.BuildArena();
        var head = new Vector3(-6,1.65f,0);
        bool CanGo(float x, float z) => VrGlue.Landing(arena, head, head, (new Vector3(x,0,z)-head).Normalized(), out _);
        t.Check(CanGo(-6,2), "couloir libre");
        t.Check(!CanGo(-7.3f,0), "marge extérieure");
        t.Check(!CanGo(-4.9f,0), "pas de traversée du panneau");
        t.Check(!VrGlue.Landing(arena,head,head,Vector3.Up,out _), "jamais en visant en hauteur");
        yield return null;
    }
}

public sealed class CompactStationsTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "test_2m_sortie_et_retour";
    public IEnumerable Run(TestContext t)
    {
        var arena = t.BuildArena();
        var p = t.AddPlayer(Team.Orange,VrGlue.Stations[0]);
        p.IsHuman = true;
        p.Compact = true;
        int n = VrGlue.Stations.Length;
        var match = new MatchDirector();
        t.Root.AddChild(match);
        match.Setup(arena,new[]{p});
        for (int i=0; i<n; i++)
        {
            int j = VrGlue.NextStation(arena,i,1,1.7f);
            t.Check(j == (i+1)%n, $"poste après {i} accessible");
            t.Check(VrGlue.NextStation(arena,j,-1,1.7f)==i, "trajet inverse");
            p.Teleport(VrGlue.Stations[j]+Vector3.Up*1.7f);
            t.Check(match.OnMark(p), "aucune marche imposée au changement de manche");
            yield return null;
        }
        p.Compact = false;
        p.Teleport(VrGlue.Stations[1]+Vector3.Up*1.7f);
        t.Check(!match.OnMark(p),"la règle EVA reste active");
    }
}

public sealed class CompactThrowTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "test_2m_geste_court";
    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange,Vector3.Zero);
        var target = t.AddPlayer(Team.Bleu,Vector3.Right*5);
        var ball = Ball.Spawn(t.Root,p.HandPos(HandSide.Right));
        p.Compact = true;
        p.GiveBall(ball,HandSide.Right);
        var palm = p.Hands[1];
        palm.Origin = p.HeadPos + new Vector3(.04f,-.15f,.2f);
        p.SetPose(p.Head,p.Hands[0],palm,GameClock.Dt);
        yield return .12f;
        t.Check(p.Armed && p.LockTarget==target,"armement à hauteur d’épaule");
        p.Release(HandSide.Right,Vector3.Right*3,Vector3.Zero);
        t.Check(ball.Target==target && ball.State==BallState.Flying,"petit geste guidé");
    }
}

public sealed class TraceSmokeTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "trace_locale_sur_demande";
    public IEnumerable Run(TestContext t)
    {
        var rig = new VrRig { Simulated = true };
        t.Root.AddChild(rig);
        var p = t.AddPlayer(Team.Orange,Vector3.Zero);
        var trace = new PlayTrace { Rig = rig, Human = p };
        t.Root.AddChild(trace);
        t.Check(!trace.Recording && trace.TracePath == "", "aucune capture au démarrage");
        trace.Start();
        yield return .12f;
        trace.Stop();
        var rows = FileAccess.GetFileAsString(trace.TracePath).Trim().Split('\n');
        t.Check(rows.Length >= 3 && rows[1].Contains(",start,"), "début et échantillons enregistrés");
        foreach (var row in rows) t.Check(row.Split(',').Length==rows[0].Split(',').Length,"colonnes cohérentes");
        t.Check(!trace.Recording, "capture arrêtée");
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(trace.TracePath));
    }
}

public sealed class CatchHandTest : IAreneTest
{
    public string Suite => "vr2";
    public string Name => "attrape_main_qui_serre";
    public IEnumerable Run(TestContext t)
    {
        var p = t.AddPlayer(Team.Orange,Vector3.Zero);
        p.IsHuman = true;
        var left = p.Hands[0];
        left.Origin = p.HandPos(HandSide.Right) + Vector3.Back*.1f;
        p.SetPose(p.Head,left,p.Hands[1],GameClock.Dt);
        p.SetButtons(false,true,false,false);
        yield return .06f;
        var ball = Ball.Spawn(t.Root,left.Origin);
        var hit = p.EvaluateDefense(ball,left.Origin,left.Origin + Vector3.Up*.01f,GameClock.Now);
        t.Check(hit.Kind == DefenseHit.Catch && hit.Hand == HandSide.Right,"main droite fermée malgré la gauche plus proche");
    }
}
