using System.Collections;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>Tests du lot VR (suite « vr »), sans casque : rig simulé, vrais tirs de jules rejoués, hystérésis, vibrations.</summary>
static class VrTestData
{
    public static readonly (string, string)[] RealThrows =
    {
        ("11:02", "-448:0.42;1.57;0.04 -432:0.41;1.61;0.04 -417:0.39;1.64;0.05 -401:0.36;1.68;0.05 -386:0.32;1.72;0.05 -370:0.27;1.76;0.04 -355:0.21;1.79;0.04 -340:0.16;1.81;0.04 -324:0.04;1.84;0.06 -309:-0.03;1.84;0.08 -293:-0.09;1.82;0.13 -278:-0.14;1.78;0.16 -262:-0.16;1.73;0.20 -247:-0.17;1.69;0.23 -231:-0.16;1.64;0.27 -216:-0.15;1.56;0.33 -201:-0.10;1.53;0.34 -185:-0.05;1.50;0.34 -170:0.01;1.49;0.32 -154:0.06;1.50;0.30 -139:0.10;1.54;0.26 -123:0.13;1.59;0.21 -108:0.14;1.66;0.16 -93:0.15;1.75;0.10 -77:0.16;1.85;0.02 -62:0.15;2.01;-0.16 -46:0.11;2.10;-0.35 -31:0.06;2.12;-0.54 -15:0.00;2.07;-0.73 0:-0.06;1.98;-0.91"),
        ("11:05", "-466:0.49;1.51;0.12 -449:0.46;1.54;0.14 -433:0.44;1.58;0.14 -416:0.42;1.62;0.14 -400:0.40;1.67;0.14 -384:0.36;1.71;0.13 -367:0.31;1.74;0.12 -352:0.25;1.77;0.12 -336:0.19;1.80;0.13 -320:0.09;1.84;0.15 -303:0.03;1.84;0.17 -287:-0.03;1.82;0.20 -271:-0.14;1.77;0.26 -255:-0.16;1.72;0.30 -239:-0.17;1.67;0.34 -222:-0.16;1.61;0.39 -206:-0.13;1.57;0.42 -192:-0.09;1.53;0.44 -176:-0.04;1.50;0.45 -160:0.06;1.47;0.47 -144:0.14;1.50;0.44 -128:0.18;1.56;0.38 -112:0.20;1.66;0.31 -96:0.21;1.77;0.23 -80:0.21;1.89;0.13 -63:0.18;2.07;-0.09 -48:0.12;2.15;-0.31 -32:0.04;2.14;-0.53 -16:-0.04;2.06;-0.74 0:-0.10;1.89;-0.91"),
        ("11:52", "-481:0.35;1.65;-0.01 -463:0.31;1.68;-0.01 -444:0.28;1.71;-0.02 -426:0.23;1.74;-0.01 -407:0.16;1.80;-0.00 -389:0.11;1.81;0.01 -372:0.06;1.82;0.03 -355:0.01;1.82;0.05 -339:-0.04;1.80;0.09 -322:-0.08;1.78;0.12 -306:-0.13;1.74;0.19 -290:-0.13;1.70;0.22 -274:-0.12;1.65;0.25 -258:-0.09;1.61;0.27 -241:-0.04;1.58;0.28 -225:-0.00;1.56;0.28 -209:0.07;1.54;0.26 -192:0.12;1.57;0.22 -176:0.16;1.62;0.16 -159:0.18;1.68;0.09 -143:0.18;1.78;-0.00 -127:0.17;1.89;-0.13 -112:0.14;2.03;-0.38 -97:0.08;2.07;-0.60 -81:0.01;2.04;-0.79 -65:-0.08;1.90;-0.98 -49:-0.14;1.69;-1.12 -32:-0.12;1.47;-1.14 -16:-0.17;1.37;-1.09 0:-0.17;1.28;-1.00"),
        ("12:02", "-489:0.31;1.69;-0.01 -468:0.26;1.73;-0.01 -448:0.17;1.79;0.00 -431:0.11;1.81;0.02 -413:0.05;1.82;0.03 -392:-0.05;1.83;0.06 -375:-0.09;1.81;0.08 -357:-0.13;1.79;0.11 -340:-0.16;1.75;0.14 -323:-0.20;1.69;0.20 -307:-0.19;1.66;0.22 -291:-0.17;1.63;0.24 -275:-0.15;1.60;0.25 -260:-0.12;1.58;0.26 -245:-0.08;1.57;0.25 -230:-0.04;1.56;0.25 -215:-0.00;1.56;0.23 -201:0.03;1.58;0.20 -185:0.06;1.61;0.16 -170:0.09;1.66;0.12 -155:0.13;1.74;0.04 -139:0.13;1.85;-0.05 -124:0.12;2.02;-0.24 -108:0.08;2.12;-0.42 -92:-0.00;2.15;-0.64 -75:-0.08;2.08;-0.85 -56:-0.18;1.92;-1.08 -38:-0.20;1.67;-1.18 -19:-0.17;1.56;-1.11 0:-0.21;1.41;-1.05"),
        ("10:54", "-481:0.29;1.71;0.01 -465:0.25;1.75;0.01 -449:0.20;1.78;0.02 -433:0.14;1.80;0.03 -417:0.08;1.82;0.05 -400:-0.03;1.84;0.10 -383:-0.09;1.82;0.15 -366:-0.13;1.79;0.19 -350:-0.15;1.75;0.24 -333:-0.16;1.71;0.28 -317:-0.18;1.63;0.36 -300:-0.14;1.58;0.38 -283:-0.11;1.53;0.40 -266:-0.06;1.50;0.40 -249:0.01;1.44;0.40 -233:0.06;1.44;0.37 -216:0.10;1.47;0.33 -199:0.12;1.52;0.28 -183:0.13;1.59;0.23 -166:0.12;1.69;0.17 -149:0.12;1.83;0.05 -133:0.10;1.94;-0.07 -116:0.04;2.00;-0.24 -99:-0.02;2.03;-0.42 -83:-0.08;1.98;-0.64 -66:-0.12;1.89;-0.80 -49:-0.17;1.73;-0.92 -33:-0.18;1.52;-0.97 -16:-0.11;1.34;-0.91 0:-0.14;1.24;-0.86"),
        ("12:13", "-491:0.14;1.23;-0.37 -475:0.15;1.27;-0.35 -458:0.15;1.28;-0.34 -441:0.16;1.30;-0.33 -425:0.16;1.31;-0.31 -408:0.17;1.33;-0.29 -391:0.18;1.34;-0.27 -375:0.18;1.35;-0.26 -358:0.19;1.35;-0.25 -341:0.20;1.36;-0.23 -324:0.20;1.37;-0.22 -308:0.21;1.37;-0.21 -291:0.21;1.37;-0.20 -274:0.21;1.37;-0.19 -257:0.21;1.37;-0.19 -240:0.21;1.36;-0.18 -223:0.21;1.36;-0.18 -206:0.21;1.35;-0.18 -189:0.21;1.34;-0.19 -172:0.20;1.33;-0.20 -155:0.20;1.33;-0.21 -138:0.20;1.32;-0.22 -121:0.19;1.32;-0.25 -104:0.17;1.33;-0.30 -86:0.12;1.35;-0.38 -69:0.04;1.33;-0.56 -52:-0.01;1.18;-0.73 -35:-0.02;0.93;-0.78 -18:0.02;0.72;-0.60 0:0.08;0.69;-0.36"),
    };

    public static VrRig NewRig(TestContext t)
    {
        var rig = new VrRig { Simulated = true };
        t.Root.AddChild(rig);
        return rig;
    }
}

public sealed class VrRealThrowsTest : IAreneTest
{
    public string Suite => "vr";
    public string Name => "vrais_tirs_rejoues";
    public IEnumerable Run(TestContext t)
    {
        foreach (var (when, samples) in VrTestData.RealThrows)
        {
            var rt = new double[48]; var rp = new Vector3[48];
            int head = 0, cnt = 0;
            foreach (var part in samples.Split(' '))
            {
                var tp = part.Split(':');
                var xyz = tp[1].Split(';');
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                rt[head] = double.Parse(tp[0], ci) / 1000.0;
                rp[head] = new Vector3(float.Parse(xyz[0], ci), float.Parse(xyz[1], ci), float.Parse(xyz[2], ci));
                head = (head + 1) % 48; cnt++;
            }
            int k = VrHand.ReleaseIndex(rt, rp, head, cnt, 0.0, Tuning.C.Vr.ReleaseLookbackMs, Vector3.Forward);
            var rv = k >= 0 ? VrHand.CentralVelocity(rt, rp, head, cnt, k) : Vector3.Zero;
            float elev = Mathf.RadToDeg(Mathf.Atan2(rv.Y, new Vector2(rv.X, rv.Z).Length()));
            t.Check(rv.Length() * 3.6f > 40f && elev > -30f && elev < 25f, $"vrai tir de {when} : {rv.Length() * 3.6f:0} km/h, {elev:0} deg");
        }
        yield break;
    }
}

public sealed class VrHeadMapTest : IAreneTest
{
    public string Suite => "vr";
    public string Name => "tete_locale_vers_carte_et_sol";
    public IEnumerable Run(TestContext t)
    {
        var rig = VrTestData.NewRig(t);
        var p = t.AddPlayer(Team.Orange, new Vector3(0, 0, 0), new VrDriver(rig));
        p.FloorY = 2.4f;
        rig.Camera.Position = new Vector3(0.5f, 1.6f, -1f);
        yield return null; yield return null;
        var expect = VrRig.ToMap(new Transform3D(Basis.Identity, new Vector3(0.5f, 1.6f, -1f)), 2.4f).Origin;
        t.Near(p.HeadPos.X, expect.X, 0.01f, "tête X carte");
        t.Near(p.HeadPos.Y, expect.Y, 0.01f, "tête Y carte (sol + hauteur)");
        t.Near(p.HeadPos.Z, expect.Z, 0.01f, "tête Z carte");
        t.Check(p.HeadPos.Y > 2.4f + 1.5f, "la tête est au-dessus de FloorY");
        t.Check(VrRig.Current == rig, "VrRig.Current");
        t.Check(rig.WristAnchor.GetParent()==rig.Hands[0] && rig.Controllers[0].IsAncestorOf(rig.WristAnchor),
            "la montre suit la paume gauche indépendamment de la visée");
        t.Check(VrDriver.RightAim == rig.Controllers[1], "RightAim = manette droite");
    }
}

public sealed class VrGreyedGlovesTest : IAreneTest
{
    public string Suite => "vr";
    public string Name => "gants_gris_si_mains_inactives";
    public IEnumerable Run(TestContext t)
    {
        var rig = VrTestData.NewRig(t);
        var p = t.AddPlayer(Team.Orange, Vector3.Zero, new VrDriver(rig));
        p.Position = PositionState.InPlay;
        yield return null; yield return null;
        t.Check(p.HandsActive && !rig.Hands[0].Greyed && !rig.Hands[1].Greyed, "mains actives : gants normaux");
        p.Position = PositionState.Ghost;
        yield return null; yield return null;
        t.Check(!p.HandsActive && rig.Hands[0].Greyed && rig.Hands[1].Greyed, "fantôme : gants grisés");
        rig.Hands[1].SimTrigger = 1f;
        yield return null; yield return null;
        t.Check(!p.Grab[1], "mains inactives : aucune prise transmise");
    }
}

public sealed class VrHysteresisTest : IAreneTest
{
    public string Suite => "vr";
    public string Name => "index_hysteresis";
    public IEnumerable Run(TestContext t)
    {
        var rig = VrTestData.NewRig(t);
        var h = rig.Hands[0];
        double now = 0;
        void Step(float g) { h.SimTrigger = g; h.Tick(now, 1f / 72f); now += 1.0 / 72; }
        Step(0.5f); t.Check(!h.Closed, "0,5 < GrabOn : ouverte");
        Step(0.7f); t.Check(h.Closed, "0,7 : fermée");
        Step(0.4f); t.Check(h.Closed, "0,4 > GrabOff : reste fermée");
        Step(0.2f); t.Check(!h.Closed, "0,2 : ouverte");
        Step(0.5f); t.Check(!h.Closed, "réarmement : 0,5 ne referme pas");
        yield break;
    }
}

public sealed class VrReleaseDetectTest : IAreneTest
{
    public string Suite => "vr";
    public string Name => "lacher_detecte_vitesse_vers_l_avant";
    public IEnumerable Run(TestContext t)
    {
        var rig = VrTestData.NewRig(t);
        var h = rig.Hands[1];
        h.Holding = true; h.Gaze = Vector3.Forward;
        var got = new List<Vector3>();
        h.Released += (s, v, w) => got.Add(v);
        double now = 0; var pos = new Vector3(0.3f, 1.3f, 0.2f);
        void Step(float g, float speed)
        {
            pos += Vector3.Forward * speed / 72f;
            rig.Controllers[1].Position = pos;
            h.SimTrigger = g; h.Tick(now, 1f / 72f); now += 1.0 / 72;
        }
        for (int i = 0; i < 12; i++) Step(1f, 0f);
        for (int i = 0; i < 8; i++) Step(1f, 12f);
        t.Check(got.Count == 0, "pas de lâcher tant que la main est fermée");
        for (int i = 0; i < 3; i++) Step(0f, 12f);
        t.Check(got.Count == 1, "un lâcher détecté");
        if (got.Count == 1)
        {
            var v = got[0];
            float gain = Tuning.C.Vr.StrongShotKmh / Tuning.C.Vr.StrongHandKmh;
            t.Check(v.Z < 0f && v.Length() > 10f && v.Length() < 12f * gain * 1.2f, $"vitesse vers l'avant {v.Length():0.0} m/s (12 m/s x gain {gain:0.00})");
        }
        yield break;
    }
}

public sealed class VrCalibrationHookTest : IAreneTest
{
    public string Suite => "vr";
    public string Name => "calibration_deux_gachettes";
    public IEnumerable Run(TestContext t)
    {
        var rig = VrTestData.NewRig(t);
        bool both = false; Vector3 head = Vector3.Zero; int calls = 0;
        VrDriver.CalibrationHook = (pl, b, hd, gz) => { both = b; head = hd; calls++; };
        t.AddPlayer(Team.Orange, Vector3.Zero, new VrDriver(rig));
        rig.Camera.Position = new Vector3(1f, 1.7f, 2f);
        yield return null; yield return null;
        t.Check(calls > 0 && !both, "hook appelé, gâchettes relâchées");
        rig.Hands[0].SimTrigger = 1f; rig.Hands[1].SimTrigger = 1f;
        yield return null; yield return null;
        t.Check(both, "les deux gâchettes sont signalées");
        t.Near(head.X, 1f, 0.001f, "tête locale X"); t.Near(head.Z, 2f, 0.001f, "tête locale Z");
        VrDriver.CalibrationHook = null;
    }
}

public sealed class VrHapticsTest : IAreneTest
{
    public string Suite => "vr";
    public string Name => "vibrations_du_joueur_local";
    public IEnumerable Run(TestContext t)
    {
        var me = t.AddPlayer(Team.Orange, Vector3.Zero, null, 0);
        var other = t.AddPlayer(Team.Bleu, new Vector3(3, 0, 0), null, 1);
        var log = new List<(int hand, float amp, float sec)>();
        Haptics.Bind(me, null);
        Haptics.Sink = (h, a, s) => log.Add((h, a, s));
        GameEvents.RaiseOverheat(other);
        t.Check(log.Count == 0, "surchauffe d'un autre : rien");
        GameEvents.RaiseOverheat(me);
        t.Check(log.Count == 1 && log[0].amp > 0.5f, "surchauffe : vibration forte");
        GameEvents.RaiseDecorHandNear(me, 1);
        t.Check(log.Count == 2 && log[1].hand == 1, "décor près de la main droite : main droite");
        GameEvents.RaiseBoundaryWarning(me, 2);
        t.Check(log.Count == 3 && log[2].amp > log[1].amp, "bord fort > décor");
        GameEvents.RaiseBoundaryWarning(me, 0);
        t.Check(log.Count == 3, "niveau 0 : rien");
        Haptics.Unbind();
        GameEvents.RaiseOverheat(me);
        t.Check(log.Count == 3, "après Unbind : rien");
        Haptics.Sink = null;
        yield break;
    }
}
