using System;
using System.Threading.Tasks;
using Godot;

namespace LancerVR;

/// <summary>
/// Test automatique sans casque (--lancer-test) : mains simulées qui ramassent, lancent, font une passe, attrapent le renvoi,
/// attirent une balle au loin et touchent une cible. Captures (--lancer-shots=DOSSIER) : quelques vues pour la revue.
/// Lancer avec --fixed-fps 72 pour un résultat identique à chaque fois.
/// </summary>
public partial class SelfTest : Node
{
    public string? ShotsDir;
    public bool RunChecks;
    int failures, checks;
    Lancer L = null!;

    public override async void _Ready()
    {
        L = Lancer.Instance!;
        try
        {
            await Frames(10);
            if (RunChecks) await Checks();
            if (ShotsDir != null) await Shots(ShotsDir);
        }
        catch (Exception e)
        {
            GD.PrintErr("[LancerTest] Exception : ", e);
            failures++;
        }
        if (RunChecks) GD.Print(failures == 0 ? $"[LancerTest] TOUT OK ({checks} contrôles)" : $"[LancerTest] ÉCHEC : {failures} sur {checks}");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    void Check(bool ok, string what)
    {
        checks++;
        if (!ok) failures++;
        GD.Print(ok ? "  ok  " : "  ÉCHEC  ", what);
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async Task Seconds(float s) => await Frames(Mathf.CeilToInt(s * 72f));

    /// <summary>Place la main pour que son point de tenue soit en <paramref name="p"/>.</summary>
    static void PutHoldAt(VrHand hand, Node3D support, Vector3 p) => support.GlobalPosition += p - hand.HoldPosition;

    async Task<bool> WaitFor(Func<bool> cond, float seconds)
    {
        int n = Mathf.CeilToInt(seconds * 72f);
        for (int i = 0; i < n; i++)
        {
            if (cond()) return true;
            await Frames(1);
        }
        return cond();
    }

    /// <summary>Lance la balle tenue par <paramref name="hand"/> pour qu'elle parte à <paramref name="ballVelocity"/> :
    /// la main accélère puis garde cette vitesse (divisée par la puissance) pendant 0,12 s, et s'ouvre.</summary>
    static bool DebugPost = false;

    /// <summary>Tirs de jules au casque (18/12, version 21ca96b) : « ms avant l'ouverture de la main : x;y;z » du point de tenue.</summary>
    static readonly (string, string)[] RealThrows =
    {
        ("11:02", "-448:0.42;1.57;0.04 -432:0.41;1.61;0.04 -417:0.39;1.64;0.05 -401:0.36;1.68;0.05 -386:0.32;1.72;0.05 -370:0.27;1.76;0.04 -355:0.21;1.79;0.04 -340:0.16;1.81;0.04 -324:0.04;1.84;0.06 -309:-0.03;1.84;0.08 -293:-0.09;1.82;0.13 -278:-0.14;1.78;0.16 -262:-0.16;1.73;0.20 -247:-0.17;1.69;0.23 -231:-0.16;1.64;0.27 -216:-0.15;1.56;0.33 -201:-0.10;1.53;0.34 -185:-0.05;1.50;0.34 -170:0.01;1.49;0.32 -154:0.06;1.50;0.30 -139:0.10;1.54;0.26 -123:0.13;1.59;0.21 -108:0.14;1.66;0.16 -93:0.15;1.75;0.10 -77:0.16;1.85;0.02 -62:0.15;2.01;-0.16 -46:0.11;2.10;-0.35 -31:0.06;2.12;-0.54 -15:0.00;2.07;-0.73 0:-0.06;1.98;-0.91"),
        ("11:05", "-466:0.49;1.51;0.12 -449:0.46;1.54;0.14 -433:0.44;1.58;0.14 -416:0.42;1.62;0.14 -400:0.40;1.67;0.14 -384:0.36;1.71;0.13 -367:0.31;1.74;0.12 -352:0.25;1.77;0.12 -336:0.19;1.80;0.13 -320:0.09;1.84;0.15 -303:0.03;1.84;0.17 -287:-0.03;1.82;0.20 -271:-0.14;1.77;0.26 -255:-0.16;1.72;0.30 -239:-0.17;1.67;0.34 -222:-0.16;1.61;0.39 -206:-0.13;1.57;0.42 -192:-0.09;1.53;0.44 -176:-0.04;1.50;0.45 -160:0.06;1.47;0.47 -144:0.14;1.50;0.44 -128:0.18;1.56;0.38 -112:0.20;1.66;0.31 -96:0.21;1.77;0.23 -80:0.21;1.89;0.13 -63:0.18;2.07;-0.09 -48:0.12;2.15;-0.31 -32:0.04;2.14;-0.53 -16:-0.04;2.06;-0.74 0:-0.10;1.89;-0.91"),
        ("11:52", "-481:0.35;1.65;-0.01 -463:0.31;1.68;-0.01 -444:0.28;1.71;-0.02 -426:0.23;1.74;-0.01 -407:0.16;1.80;-0.00 -389:0.11;1.81;0.01 -372:0.06;1.82;0.03 -355:0.01;1.82;0.05 -339:-0.04;1.80;0.09 -322:-0.08;1.78;0.12 -306:-0.13;1.74;0.19 -290:-0.13;1.70;0.22 -274:-0.12;1.65;0.25 -258:-0.09;1.61;0.27 -241:-0.04;1.58;0.28 -225:-0.00;1.56;0.28 -209:0.07;1.54;0.26 -192:0.12;1.57;0.22 -176:0.16;1.62;0.16 -159:0.18;1.68;0.09 -143:0.18;1.78;-0.00 -127:0.17;1.89;-0.13 -112:0.14;2.03;-0.38 -97:0.08;2.07;-0.60 -81:0.01;2.04;-0.79 -65:-0.08;1.90;-0.98 -49:-0.14;1.69;-1.12 -32:-0.12;1.47;-1.14 -16:-0.17;1.37;-1.09 0:-0.17;1.28;-1.00"),
        ("12:02", "-489:0.31;1.69;-0.01 -468:0.26;1.73;-0.01 -448:0.17;1.79;0.00 -431:0.11;1.81;0.02 -413:0.05;1.82;0.03 -392:-0.05;1.83;0.06 -375:-0.09;1.81;0.08 -357:-0.13;1.79;0.11 -340:-0.16;1.75;0.14 -323:-0.20;1.69;0.20 -307:-0.19;1.66;0.22 -291:-0.17;1.63;0.24 -275:-0.15;1.60;0.25 -260:-0.12;1.58;0.26 -245:-0.08;1.57;0.25 -230:-0.04;1.56;0.25 -215:-0.00;1.56;0.23 -201:0.03;1.58;0.20 -185:0.06;1.61;0.16 -170:0.09;1.66;0.12 -155:0.13;1.74;0.04 -139:0.13;1.85;-0.05 -124:0.12;2.02;-0.24 -108:0.08;2.12;-0.42 -92:-0.00;2.15;-0.64 -75:-0.08;2.08;-0.85 -56:-0.18;1.92;-1.08 -38:-0.20;1.67;-1.18 -19:-0.17;1.56;-1.11 0:-0.21;1.41;-1.05"),
        ("10:54", "-481:0.29;1.71;0.01 -465:0.25;1.75;0.01 -449:0.20;1.78;0.02 -433:0.14;1.80;0.03 -417:0.08;1.82;0.05 -400:-0.03;1.84;0.10 -383:-0.09;1.82;0.15 -366:-0.13;1.79;0.19 -350:-0.15;1.75;0.24 -333:-0.16;1.71;0.28 -317:-0.18;1.63;0.36 -300:-0.14;1.58;0.38 -283:-0.11;1.53;0.40 -266:-0.06;1.50;0.40 -249:0.01;1.44;0.40 -233:0.06;1.44;0.37 -216:0.10;1.47;0.33 -199:0.12;1.52;0.28 -183:0.13;1.59;0.23 -166:0.12;1.69;0.17 -149:0.12;1.83;0.05 -133:0.10;1.94;-0.07 -116:0.04;2.00;-0.24 -99:-0.02;2.03;-0.42 -83:-0.08;1.98;-0.64 -66:-0.12;1.89;-0.80 -49:-0.17;1.73;-0.92 -33:-0.18;1.52;-0.97 -16:-0.11;1.34;-0.91 0:-0.14;1.24;-0.86"),
        ("12:13", "-491:0.14;1.23;-0.37 -475:0.15;1.27;-0.35 -458:0.15;1.28;-0.34 -441:0.16;1.30;-0.33 -425:0.16;1.31;-0.31 -408:0.17;1.33;-0.29 -391:0.18;1.34;-0.27 -375:0.18;1.35;-0.26 -358:0.19;1.35;-0.25 -341:0.20;1.36;-0.23 -324:0.20;1.37;-0.22 -308:0.21;1.37;-0.21 -291:0.21;1.37;-0.20 -274:0.21;1.37;-0.19 -257:0.21;1.37;-0.19 -240:0.21;1.36;-0.18 -223:0.21;1.36;-0.18 -206:0.21;1.35;-0.18 -189:0.21;1.34;-0.19 -172:0.20;1.33;-0.20 -155:0.20;1.33;-0.21 -138:0.20;1.32;-0.22 -121:0.19;1.32;-0.25 -104:0.17;1.33;-0.30 -86:0.12;1.35;-0.38 -69:0.04;1.33;-0.56 -52:-0.01;1.18;-0.73 -35:-0.02;0.93;-0.78 -18:0.02;0.72;-0.60 0:0.08;0.69;-0.36"),
    };

    async Task Throw(VrHand hand, Node3D support, Vector3 ballVelocity)
    {
        var handV = ballVelocity;
        for (int i = 0; i < 12; i++)
        {
            float k = Mathf.Min(1f, (i + 1) / 4f);
            support.GlobalPosition += handV * k / 72f;
            await Frames(1);
        }
        // La main continue sa course pendant que les doigts s'ouvrent (comme au vrai geste).
        hand.SimGrip = 0f;
        support.GlobalPosition += handV / 72f;
        await Frames(1);
        support.GlobalPosition += handV / 72f;
        await Frames(1);
    }

    async Task Checks()
    {
        GD.Print("[LancerTest] Début");
        // Gain du poignet et des doigts : 80/47 par défaut ; les contrôles de la main ci-dessous le mettent à 1 pour comparer
        // la balle au geste simulé.
        Check(Mathf.Abs(Tuning.FlickGain - 80f / 47f) < 0.01f, $"gain poignet et doigts : main à 47 km/h → ballon à {47f * Tuning.FlickGain:0} km/h");
        Tuning.StrongShotKmh = Tuning.StrongHandKmh;
        Estimator();
        PureMath();

        var right = L.RightHand;
        var left = L.LeftHand;

        // Doigts animés : la gâchette ferme l'index.
        var tipOpen = right.ToLocal(right.IndexTip);
        right.SimTrigger = 1f;
        await Seconds(0.3f);
        var tipClosed = right.ToLocal(right.IndexTip);
        right.SimTrigger = 0f;
        Check(tipOpen.DistanceTo(tipClosed) > 0.03f, $"gâchette : l'index se plie ({tipOpen.DistanceTo(tipClosed) * 100:0.0} cm)");
        right.SimThumbTouch = false;
        await Seconds(0.3f);
        var thumbUp = right.ToLocal(right.ThumbTip);
        right.SimThumbTouch = true;
        await Seconds(0.3f);
        var thumbDown = right.ToLocal(right.ThumbTip);
        Check(thumbUp.DistanceTo(thumbDown) > 0.015f, $"capteur tactile : le pouce se pose ({thumbUp.DistanceTo(thumbDown) * 100:0.0} cm)");
        // Poing serré, pouce levé (« pouce en l'air ») : le pouce reste tendu.
        right.SimGrip = 0.5f; // sous le seuil de prise : rien n'est pris
        right.SimThumbTouch = false;
        await Seconds(0.3f);
        var fistUp = right.ToLocal(right.ThumbTip);
        right.SimThumbTouch = true;
        await Seconds(0.3f);
        var fistDown = right.ToLocal(right.ThumbTip);
        right.SimGrip = 0f;
        Check(fistUp.DistanceTo(fistDown) > 0.02f, $"poing serré, pouce levé : le pouce reste tendu ({fistUp.DistanceTo(fistDown) * 100:0.0} cm)");
        await Seconds(0.2f);
        await Seconds(0.3f);

        // 1. Ramasser au sol.
        var floorBall = L.Balls[1];
        PutHoldAt(right, L.SimRight, floorBall.GlobalPosition + new Vector3(0.03f, 0.02f, 0f));
        await Frames(3);
        right.SimGrip = 1f;
        await Frames(3);
        Check(right.Held == floorBall, "ramasser une balle au sol (grip)");

        // 2. Passe au partenaire : la main remonte, attend, puis lance vers lui.
        L.SimRight.GlobalPosition = new Vector3(0.3f, 1.35f, -0.1f);
        await Seconds(0.3f);
        var aim = AimFromPeak(right.HoldPosition, L.Partner.ChestPoint, 10f);
        Check(aim != null, "trajectoire vers le partenaire calculable");
        int passesBefore = PassCount();
        await Throw(right, L.SimRight, aim ?? new Vector3(0, 2, -10));
        Check(right.Held == null && floorBall.Mode == Ball.State.Free, "la balle quitte la main à l'ouverture");
        float measured = floorBall.LinearVelocity.Length();
        Check(Mathf.Abs(measured - 10f) < 0.4f, $"vitesse de lâcher fidèle au geste ({measured:0.0} m/s pour 10)");
        // Physique pure : une main qui ne tourne pas ne donne aucun effet (rien d'ajouté).
        Check(right.LastSpin.Length() < 0.5f, $"main sans rotation : ballon sans effet ({right.LastSpin.Length():0.0} rad/s)");
        bool received = await WaitFor(() => floorBall.Mode == Ball.State.Partner, 2.5f);
        Check(received, "le partenaire attrape la passe");

        // 3. Le partenaire renvoie : main ouverte devant la poitrine, on serre quand la balle arrive.
        PutHoldAt(right, L.SimRight, L.PlayerChest);
        await Frames(2);
        bool near = await WaitFor(() => floorBall.Mode == Ball.State.Free && floorBall.LastThrower == Ball.By.Partner
            && floorBall.GlobalPosition.DistanceTo(right.HoldPosition) < 0.55f, 4f);
        Check(near, "le partenaire renvoie la balle vers la poitrine");
        right.SimGrip = 1f;
        bool caught = await WaitFor(() => right.Held == floorBall, 0.6f);
        Check(caught, "attraper le renvoi en serrant au bon moment");

        // Lâcher sans élan : la balle tombe (pas de lancer).
        await Seconds(0.3f);
        right.SimGrip = 0f;
        await Frames(2);
        Check(floorBall.LinearVelocity.Length() < 1.2f && floorBall.LastThrower != Ball.By.Player, "lâcher sans geste : la balle tombe, pas de lancer");

        // 4. Attirer une balle au loin avec la main gauche.
        var far = L.Balls[2];
        L.SimLeft.GlobalPosition = new Vector3(-0.6f, 1.2f, -0.3f); // loin de la balle lâchée juste avant
        L.SimLeft.LookAt(far.GlobalPosition, Vector3.Up);
        await Frames(3);
        left.SimGrip = 1f;
        bool pulled = await WaitFor(() => left.Held == far, 1.2f);
        if (!pulled) GD.Print($"    (après : mode {far.Mode}, tenue par {far.Holder?.Name}, main gauche tient {left.Held?.Name}, fermée {left.Closed})");
        Check(pulled, "attirer une balle visée au loin (rayon)");

        // 5. Toucher une cible de la main gauche.
        L.SimLeft.GlobalPosition = new Vector3(-0.1f, 1.4f, -0.2f);
        L.SimLeft.Rotation = Vector3.Zero;
        await Seconds(0.3f);
        var target = L.Targets[1];
        int hitsBefore = target.Hits;
        // Visée depuis le point où la main sera au pic du geste (Throw la fait avancer d'environ 10,5 images à pleine vitesse) :
        // la balle part de là, au pic, pas de la main au repos.
        var aim0 = Ballistic(left.HoldPosition, target.GlobalPosition, 13f) ?? Vector3.Zero;
        var toTarget = Ballistic(left.HoldPosition + aim0 * (10.5f / 72f), target.GlobalPosition, 13f);
        Check(toTarget != null, "trajectoire vers la cible calculable");
        await Throw(left, L.SimLeft, toTarget ?? new Vector3(5, 2, -8));
        var shot = left.Held == null ? L.Balls[2] : left.Held;
        bool hit = await WaitFor(() => target.Hits > hitsBefore, 2.5f);
        if (!hit) GD.Print($"    (raté : balle en {shot.GlobalPosition}, cible en {target.GlobalPosition})");
        Check(hit, "toucher une cible");

        // 6. Main à main : la droite prend la balle tenue par la gauche.
        var pedestal = L.Balls[0];
        PutHoldAt(left, L.SimLeft, pedestal.GlobalPosition);
        await Frames(2);
        left.SimGrip = 1f;
        await Frames(3);
        Check(left.Held == pedestal, "prendre la balle du socle");
        PutHoldAt(right, L.SimRight, pedestal.GlobalPosition + new Vector3(0.04f, 0, 0));
        await Frames(2);
        right.SimGrip = 1f; // tout de suite après la prise : l'autre main ne l'arrache pas (deux mains qui serrent ensemble)
        await Frames(3);
        Check(left.Held == pedestal && right.Held == null, "pas de vol de balle juste après la prise");
        right.SimGrip = 0f;
        await Frames(24); // 0,3 s plus tard, c'est voulu : on se passe la balle
        PutHoldAt(right, L.SimRight, pedestal.GlobalPosition + new Vector3(0.04f, 0, 0));
        right.SimGrip = 1f;
        await Frames(3);
        Check(right.Held == pedestal && left.Held == null, "passer la balle d'une main à l'autre");

        // 6b. Lâcher par chute de pression : pas pendant l'armé (balle vers l'arrière), oui en plein geste vers l'avant.
        await Frames(24);
        var back = L.HeadForward * -3f / 72f;
        for (int i = 0; i < 10; i++)
        {
            L.SimRight.GlobalPosition += back;
            if (i == 6) right.SimGrip = 0.7f;
            await Frames(1);
        }
        Check(right.Held == pedestal, "main qui se détend pendant l'armé : la balle reste");
        right.SimGrip = 1f;
        await Frames(20);
        var fwdStep = L.HeadForward * 6f / 72f;
        for (int i = 0; i < 8; i++) { L.SimRight.GlobalPosition += fwdStep; await Frames(1); }
        right.SimGrip = 0.6f;
        for (int i = 0; i < 2; i++) { L.SimRight.GlobalPosition += fwdStep; await Frames(1); }
        Check(right.Held == null && pedestal.LinearVelocity.Dot(L.HeadForward) > 3f,
            $"pression qui chute de 40 % en plein geste : la balle part ({pedestal.LinearVelocity.Dot(L.HeadForward):0.0} m/s)");
        right.SimGrip = 0f; left.SimGrip = 0f;
        await Frames(3);

        // 7. A/X : toutes les balles reviennent.
        right.SimAx = true;
        await Frames(2);
        right.SimAx = false;
        await Frames(2);
        var eye = L.Eye.GlobalPosition;
        Check(L.Balls[1].GlobalPosition.DistanceTo(new Vector3(eye.X - 0.45f, Tuning.BallRadius, eye.Z - 0.75f)) < 0.05f
            && L.Balls[0].GlobalPosition.DistanceTo(new Vector3(0.42f, 1.0f, -0.55f)) < 0.05f, "A/X : les balles reviennent devant le joueur (et sur le socle)");

        // 8. Index resté sur la gâchette après un lâcher à la poignée : on reprend quand même à la poignée.
        var b1 = L.Balls[1];
        var b2 = L.Balls[2];
        PutHoldAt(right, L.SimRight, b1.GlobalPosition + new Vector3(0.02f, 0.02f, 0f));
        await Frames(2);
        right.SimTrigger = 1f; right.SimGrip = 1f;
        await Frames(3);
        bool got1 = right.Held == b1;
        right.SimGrip = 0f; // la gâchette reste enfoncée
        await Frames(3);
        bool dropped1 = right.Held == null;
        PutHoldAt(right, L.SimRight, b2.GlobalPosition + new Vector3(0.02f, 0.02f, 0f));
        await Frames(3);
        right.SimGrip = 1f; // moins de 0,15 s après le lâcher : la prise attend la fin du délai
        await Frames(10);
        Check(got1 && dropped1 && right.Held == b2, "index resté sur la gâchette : la poignée lâche puis reprend");
        right.SimGrip = 0f; right.SimTrigger = 0f;
        await Frames(20);

        // 9. Balle qui arrive sur la main ouverte : elle rebondit dessus, et serrer juste après la rattrape.
        PutHoldAt(right, L.SimRight, L.PlayerChest);
        await Frames(3);
        var hp9 = right.HoldPosition;
        var start = hp9 + L.HeadForward * 3f + Vector3.Up * 0.2f;
        b1.Reset(start);
        await Frames(1);
        var v9 = Ballistic(start, hp9, 8f) ?? (hp9 - start).Normalized() * 8f;
        b1.Launch(v9, Vector3.Zero, Ball.By.Partner, Lancer.Now);
        bool bounced = await WaitFor(() => b1.Mode == Ball.State.Free && b1.LinearVelocity.Dot(L.HeadForward) > 0.5f
            && b1.GlobalPosition.DistanceTo(hp9) < 1f, 1.5f);
        Check(bounced, "balle sur la main ouverte : elle rebondit au lieu de traverser le gant");
        await Frames(4); // environ 55 ms plus tard
        right.SimGrip = 1f;
        await Frames(3);
        Check(right.Held == b1, "serrer juste après le rebond : attrape tardive");
        right.SimGrip = 0f;
        await Frames(3);

        // 10. Physique du ballon de hand : rebond (règlement IHF : lâché de 2 m, il remonte de 90 à 110 cm, bas du ballon).
        var drop = L.Balls[2];
        var spot = new Vector3(-1.5f, 2f + Tuning.BallRadius, -2.5f);
        drop.Reset(spot);
        await Frames(1);
        drop.Launch(Vector3.Zero, Vector3.Zero, Ball.By.Nobody, Lancer.Now);
        bool fell = await WaitFor(() => drop.LinearVelocity.Y > 0.5f, 1.5f); // il a touché le sol et remonte
        float apex = 0f;
        for (int i = 0; i < 72 && drop.LinearVelocity.Y > -0.05f; i++) { apex = Mathf.Max(apex, drop.GlobalPosition.Y - Tuning.BallRadius); await Frames(1); }
        Check(fell && apex > 0.9f && apex < 1.1f, $"rebond d'un ballon de hand lâché de 2 m : {apex * 100:0} cm (90 à 110)");

        // 11. Effet : lancé à 15 m/s avec une rotation autour de la verticale, il tourne (Magnus) ; sans rotation, tout droit.
        float Curve(Vector3 spin)
        {
            var b = L.Balls[2];
            b.Reset(new Vector3(0f, 2.2f, 1.5f));
            b.Launch(new Vector3(0, 3f, -15f), spin, Ball.By.Nobody, Lancer.Now);
            return 0f;
        }
        Curve(new Vector3(0, 40f, 0));
        await Frames(29); // 0,4 s
        float bent = L.Balls[2].GlobalPosition.X;
        Curve(Vector3.Zero);
        await Frames(29);
        float straight = L.Balls[2].GlobalPosition.X;
        Check(Mathf.Abs(bent) > 0.08f && Mathf.Abs(straight) < 0.01f, $"effet : la balle tourne de {bent * 100:0} cm en 6 m (sans effet : {straight * 100:0} cm)");
        // Et l'air la freine : à 25 m/s, elle perd de la vitesse (traînée d'un ballon de 450 g).
        var fast = L.Balls[2];
        fast.Reset(new Vector3(0f, 2.2f, 1.5f));
        fast.Launch(new Vector3(0, 0, -25f), Vector3.Zero, Ball.By.Nobody, Lancer.Now);
        await Frames(14); // environ 0,2 s
        float horiz = new Vector2(fast.LinearVelocity.X, fast.LinearVelocity.Z).Length();
        Check(horiz < 24.5f && horiz > 23.5f, $"traînée de l'air : 25 m/s → {horiz:0.0} m/s en 0,2 s (ballon à panneaux, Cd 0,25 à cette vitesse)");

        // 12. Tir à 38 m/s dans le mur du fond puis dans le sol : la balle ne traverse pas (pas de détection continue).
        var bullet = L.Balls[2];
        bullet.Reset(new Vector3(0.5f, 1.5f, -9f));
        await Frames(1);
        bullet.Launch(new Vector3(0f, -4f, -38f), Vector3.Zero, Ball.By.Nobody, Lancer.Now);
        await Seconds(1f);
        var bp = bullet.GlobalPosition;
        bool inside = bp.Z > Room.Back && bp.Z < Room.Front && bp.Y > 0f && Mathf.Abs(bp.X) < Room.HalfWidth;
        Check(inside, $"tir à 38 m/s dans le mur : la balle reste dans la salle ({bp.X:0.0}; {bp.Y:0.0}; {bp.Z:0.0})");

        // 13. But de handball : un tir vers la lucarne gauche entre, et la zone est bien nommée.
        string scored = "";
        void OnScored(Ball b, Vector3 at, string text) => scored = text;
        L.Goal.Scored += OnScored;
        var shooter = L.Balls[2];
        var shotFrom = new Vector3(-0.5f, 1.8f, -2f);
        var corner = L.Goal.ToGlobal(new Vector3(-1.2f, 1.75f, 0f));
        shooter.Reset(shotFrom);
        await Frames(1);
        var shotV = Ballistic(shotFrom, corner, 22f) ?? new Vector3(0, 0, -22f);
        int goalsBefore = L.Goal.Goals;
        shooter.Launch(shotV, Vector3.Zero, Ball.By.Player, Lancer.Now);
        await WaitFor(() => L.Goal.Goals > goalsBefore, 1.5f);
        L.Goal.Scored -= OnScored;
        Check(L.Goal.Goals > goalsBefore && scored.Contains("lucarne gauche"), $"tir dans la lucarne gauche du but : « {scored} »");
        // Tir à côté : pas de but.
        shooter.Reset(shotFrom);
        await Frames(1);
        goalsBefore = L.Goal.Goals;
        shooter.Launch(Ballistic(shotFrom, L.Goal.ToGlobal(new Vector3(2.2f, 1f, 0f)), 22f) ?? Vector3.Zero, Vector3.Zero, Ball.By.Player, Lancer.Now);
        await Seconds(0.8f);
        Check(L.Goal.Goals == goalsBefore, "tir à côté du poteau : pas de but");

        // 14. Tirs à 90 km/h sur les objets fins : ils rebondissent au lieu de passer au travers.
        async Task<Vector3> ShootAt(Vector3 from, Vector3 at, float speed, float wait)
        {
            shooter.Reset(from);
            await Frames(1);
            shooter.Launch((at - from).Normalized() * speed, Vector3.Zero, Ball.By.Nobody, Lancer.Now);
            for (int f = 0; f < 18; f++) { await Frames(1); if (DebugPost) GD.Print($"      f{f} {shooter.GlobalPosition} v {shooter.LinearVelocity} sleep {shooter.Sleeping} freeze {shooter.Freeze} mode {shooter.Mode}"); }
            await Seconds(Mathf.Max(0f, wait - 0.25f));
            return shooter.LinearVelocity;
        }
        var postAt = L.Goal.ToGlobal(new Vector3(-Goal.Width / 2f - Goal.Post / 2f, 1f, -Goal.Post / 2f));
        var postFrom = postAt + L.Goal.GlobalBasis.Z * 3f;
        var afterPost = await ShootAt(postFrom, postAt, 25f, 0.25f);
        if (afterPost.Dot(L.Goal.GlobalBasis.Z) <= 3f) GD.Print($"    (poteau : balle {shooter.Mode}, tenue par {shooter.Holder?.Name}, en {shooter.GlobalPosition}, poteau {postAt}, mains {L.RightHand.HoldPosition} {L.LeftHand.HoldPosition})");
        Check(afterPost.Dot(L.Goal.GlobalBasis.Z) > 3f, $"tir à 90 km/h sur le poteau : il revient ({afterPost.Dot(L.Goal.GlobalBasis.Z):0.0} m/s vers le tireur)");
        var tgt = L.Targets[0];
        var tgtFace = tgt.GlobalBasis.Z; // la face regarde vers +Z local
        var afterTarget = await ShootAt(tgt.GlobalPosition + tgtFace * 3f, tgt.GlobalPosition, 25f, 0.25f);
        Check(afterTarget.Dot(tgtFace) > 3f, $"tir à 90 km/h sur une cible : elle n'est pas traversée ({afterTarget.Dot(tgtFace):0.0} m/s en retour)");
        var mouth = L.Goal.ToGlobal(new Vector3(0.3f, 1f, 0f));
        shooter.Reset(mouth + L.Goal.GlobalBasis.Z * 4f);
        await Frames(1);
        shooter.Launch(-L.Goal.GlobalBasis.Z * 28f, Vector3.Zero, Ball.By.Nobody, Lancer.Now);
        await Seconds(1.5f);
        var inNet = L.Goal.ToLocal(shooter.GlobalPosition);
        Check(inNet.Z < 0f && inNet.Z > -Goal.Depth - 0.05f && Mathf.Abs(inNet.X) < Goal.Width / 2f,
            $"tir à 100 km/h dans le but : le filet le garde ({-inNet.Z * 100:0} cm derrière la ligne)");

        // 15. Roucoulette : le poignet tourne autour de l'axe du tir pendant le geste ; le ballon part avec cette vrille.
        L.ResetBalls();
        await Frames(3);
        var twistHand = L.RightHand;
        L.SimRight.GlobalPosition = L.Balls[0].GlobalPosition + new Vector3(0f, 0.06f, 0.04f);
        L.SimRight.Rotation = Vector3.Zero;
        twistHand.SimGrip = 1f;
        await WaitFor(() => twistHand.Held != null, 1f);
        var twisted = twistHand.Held;
        L.SimRight.GlobalPosition = new Vector3(0.3f, 1.4f, -0.1f);
        await Seconds(0.3f);
        var twistV = new Vector3(-2f, 1f, -9f);
        const float twistRate = 25f; // rad/s, environ 4 tours par seconde
        for (int i = 0; i < 12; i++)
        {
            float k = Mathf.Min(1f, (i + 1) / 4f);
            L.SimRight.GlobalPosition += twistV * k / 72f;
            L.SimRight.GlobalBasis = new Basis(twistV.Normalized(), twistRate * k / 72f) * L.SimRight.GlobalBasis;
            await Frames(1);
        }
        twistHand.SimGrip = 0f;
        await Frames(2);
        float twistGot = twisted != null ? twisted.AngularVelocity.Dot(twistV.Normalized()) : 0f;
        Check(twistHand.LastTwistRevs > 3f && twistGot > twistRate * 0.75f,
            $"roucoulette : le ballon part avec la vrille du poignet ({twistGot:0} rad/s pour {twistRate:0}, {twistHand.LastTwistRevs:0.0} tr/s affichés)");
        L.SimRight.GlobalPosition = new Vector3(0.24f, 1.18f, -0.38f);
        L.SimRight.RotationDegrees = new Vector3(-25f, -8f, 0f);

        // 16. Tir à rebond avec vrille : au rebond, le frottement du sol dévie le ballon sur le côté (pas sans vrille).
        async Task<float> BounceSide(float twist)
        {
            var bb = L.Balls[2];
            bb.Reset(new Vector3(0.5f, 1.2f, -2f));
            await Frames(1);
            var vb = new Vector3(0f, -6f, -10f);
            bb.Launch(vb, vb.Normalized() * twist, Ball.By.Nobody, Lancer.Now);
            await Seconds(0.45f);
            return bb.LinearVelocity.X;
        }
        float sideTwist = await BounceSide(30f), sideNone = await BounceSide(0f);
        Check(Mathf.Abs(sideTwist) > 0.5f && Mathf.Abs(sideNone) < 0.1f,
            $"rebond avec vrille : le ballon part de côté ({sideTwist:0.0} m/s ; sans vrille {sideNone:0.0} m/s)");
        L.ResetBalls();
        await Frames(2);

        GD.Print($"[LancerTest] passes {PassCount() - passesBefore}, cible {target.Hits - hitsBefore}");
    }

    int PassCount() => L.Passes;

    /// <summary>Trajectoire tendue à cette vitesse, air compris (sans effet).</summary>
    static Vector3? Ballistic(Vector3 from, Vector3 to, float speed) => BallFlight.SolveSpeed(from, to, speed, Vector3.Zero);

    /// <summary>Visée d'un lancer simulé par <see cref="Throw"/> : la balle part du point où la main est au pic (≈ 10,5 images plus loin).</summary>
    static Vector3? AimFromPeak(Vector3 hand, Vector3 to, float speed)
    {
        var a0 = Ballistic(hand, to, speed);
        return a0 == null ? null : Ballistic(hand + a0.Value * (10.5f / 72f), to, speed);
    }

    /// <summary>Calculs purs : vitesses de la manette ramenées dans la salle, rotation par orientations, zones du but.</summary>
    void PureMath()
    {
        // Origine tournée de 90° et recentrage tourné de 90° : une vitesse brute vers -Z doit sortir vers +Z dans la salle.
        var origin = new Basis(Vector3.Up, Mathf.Pi / 2f);
        var reference = new Basis(Vector3.Up, Mathf.Pi / 2f);
        var v = VrHand.PointVelocity(new Vector3(0, 0, -2f), Vector3.Zero, origin, reference, Vector3.Zero, Vector3.Zero, 1f, out _);
        Check(v.DistanceTo(new Vector3(0, 0, 2f)) < 1e-3f, $"vitesse des capteurs tournée comme la pose ({v.X:0.0}; {v.Y:0.0}; {v.Z:0.0})");
        // Rotation de la main de 10 rad/s autour de la verticale, balle à 10 cm devant la manette : 1 m/s de côté en plus.
        var lever = VrHand.PointVelocity(Vector3.Zero, new Vector3(0, 10f, 0), Basis.Identity, Basis.Identity, new Vector3(0, 0, -0.1f), Vector3.Zero, 1f, out var w);
        Check(lever.DistanceTo(new Vector3(-1f, 0, 0)) < 1e-3f && w.DistanceTo(new Vector3(0, 10f, 0)) < 1e-3f, "bras de levier : la rotation de la main entraîne la balle");
        var av = VrHand.AngularVelocity(Basis.Identity, new Basis(Vector3.Right, 0.1f), 0.01f);
        Check(av.DistanceTo(new Vector3(10f, 0, 0)) < 0.05f, $"rotation déduite des orientations ({av.X:0.0} rad/s pour 10)");
        // Rotation de la main transmise au ballon : vrille et effet hors du plan gardés, rotation du bras dans le plan non.
        var spin = VrHand.ThrowSpin(new Vector3(0, 0, -15f), new Vector3(5f, 3f, -20f), Vector3.Zero);
        Check(spin.DistanceTo(new Vector3(0f, 3f, -20f)) < 1e-3f, $"effet donné par la main : vrille et latéral gardés ({spin.X:0}; {spin.Y:0}; {spin.Z:0})");
        // Bras rigide de 70 cm qui fouette à 20 m/s par-dessus, à 3/4 et à la hanche : la rotation du bras ne donne
        // aucun effet au ballon, quel que soit le plan du geste ; et la direction au pic suit la tangente de l'arc.
        foreach (var (name, tilt, last) in new[] { ("par-dessus", 90f, 3), ("à 3/4", 45f, 3), ("à la hanche", 0f, 3), ("par-dessus, lâché au pic", 90f, 0), ("à la hanche, lâché 125 ms après", 0f, 9), ("à 3/4, lâché 180 ms après", 45f, 13) })
        {
            // Plan du geste : contient l'avant (-Z) et l'axe « haut » tourné autour de -Z de (90 - tilt)°.
            var upAxis = new Basis(Vector3.Forward, Mathf.DegToRad(90f - tilt)) * Vector3.Up;
            var normal = Vector3.Forward.Cross(upAxis).Normalized();
            const float armR = 0.7f, speed = 20f;
            float omega = speed / armR;
            var tt = new double[48]; var vv = new Vector3[48]; var ww = new Vector3[48];
            int head = 0, cnt = 0; double now = 0;
            // Accélération angulaire jusqu'au pic à l'angle 0 (balle au sommet, vitesse vers l'avant), puis freinage.
            for (int f = -14; f <= last; f++)
            {
                // Armé jusqu'à ~180° derrière, accompagnement qui tourne d'au plus ~90° (bras qui finit vers le bas).
                float ang = f <= 0 ? -Mathf.Pi * (1f - Mathf.Exp(f / 5f)) : Mathf.Pi / 2f * (1f - Mathf.Exp(-f / 4f));
                float sp = speed * (1f - Mathf.Abs(f) * 0.03f);       // pic à f = 0
                var tangent = (Vector3.Forward * Mathf.Cos(ang) - upAxis * Mathf.Sin(ang)).Normalized();
                tt[head] = (f + 14) / 72.0; vv[head] = tangent * sp; ww[head] = normal * (sp / armR) * -1f;
                head = (head + 1) % 48; cnt++; now = tt[(head + 47) % 48];
            }
            VrHand.FindPeak(tt, vv, head, cnt, now, Tuning.ReleaseLookbackMs, out var pv, out var pw, out var pn, ww);
            var given = VrHand.ThrowSpin(pv, pw, pn);
            float angErr = Mathf.RadToDeg(pv.AngleTo(Vector3.Forward));
            Check(given.Length() / Mathf.Tau < 0.5f && angErr < 3f,
                $"bras {name} : pas d'effet parasite ({given.Length() / Mathf.Tau:0.0} tr/s), direction au pic à {angErr:0.0}°");
        }
        // Centrale qui sature (bloquée à 11 m/s pendant un fouetté à 22 m/s) : le pic lu sur les positions suivies est
        // gardé ; sans saturation, la centrale reste la référence.
        {
            var ts = new double[48]; var vs = new Vector3[48]; var tp = new double[48]; var vp = new Vector3[48];
            int head = 0, cnt = 0; double now = 0;
            for (int f = 0; f <= 14; f++)
            {
                double tf = f / 72.0;
                float real = f <= 10 ? 22f * f / 10f : 22f * (1f - (f - 10) / 8f);
                ts[head] = tf; vs[head] = Vector3.Forward * Mathf.Min(real, 11f);
                tp[head] = tf; vp[head] = Vector3.Forward * real;
                head = (head + 1) % 48; cnt++; now = tf;
            }
            VrHand.FindPeak(ts, vs, head, cnt, now, Tuning.ReleaseLookbackMs, out var sv, out _, out _);
            VrHand.FindPeak(tp, vp, head, cnt, now, Tuning.ReleaseLookbackMs, out var pv2, out _, out _);
            bool pick = VrHand.TrackIsBetter(sv, pv2);
            var fwd = Vector3.Forward;
            bool guards = !VrHand.TrackIsBetter(fwd * 20f, fwd * 21f)          // pas de saturation
                && !VrHand.TrackIsBetter(fwd * 10f, fwd * 60f)                    // vitesse impossible
                && !VrHand.TrackIsBetter(fwd * 3f, fwd * 5f)                      // passe douce : centrale loin de sa limite
                && !VrHand.TrackIsBetter(fwd * 11f, Vector3.Up * 20f);            // directions qui ne concordent pas
            Check(pick && Mathf.Abs(pv2.Length() - 22f) < 1f && guards,
                $"centrale saturée à {sv.Length() * 3.6f:0} km/h : pic des positions gardé ({pv2.Length() * 3.6f:0} km/h)");
        }
        // Rejeu des vrais tirs de jules (18/12, positions de la manette relevées au casque, au cm près) : avec l'ancien
        // calcul la balle partait à 20-35 km/h, ou à -35°/-45° vers le sol. Le lâcher choisi doit donner la vitesse de la
        // main (plus de 40 km/h) et une direction de tir (entre -30° et +25°), regard droit devant.
        foreach (var (when, samples) in RealThrows)
        {
            var parts = samples.Split(' ');
            var rt = new double[48]; var rp = new Vector3[48];
            int head = 0, cnt = 0;
            foreach (var part in parts)
            {
                var tp = part.Split(':');
                var xyz = tp[1].Split(';');
                rt[head] = double.Parse(tp[0], System.Globalization.CultureInfo.InvariantCulture) / 1000.0;
                rp[head] = new Vector3(float.Parse(xyz[0], System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(xyz[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(xyz[2], System.Globalization.CultureInfo.InvariantCulture));
                head = (head + 1) % 48; cnt++;
            }
            int k = VrHand.ReleaseIndex(rt, rp, head, cnt, 0.0, Tuning.ReleaseLookbackMs, Vector3.Forward);
            var rv = k >= 0 ? VrHand.CentralVelocity(rt, rp, head, cnt, k) : Vector3.Zero;
            float elev = Mathf.RadToDeg(Mathf.Atan2(rv.Y, new Vector2(rv.X, rv.Z).Length()));
            Check(rv.Length() * 3.6f > 40f && elev > -30f && elev < 25f,
                $"vrai tir de jules à {when} : {rv.Length() * 3.6f:0} km/h, {elev:+0;-0}°, lâché {-rt[k] * 1000.0:0} ms avant l'ouverture");
        }
        // Tir à la hanche vers la gauche, regard droit devant : la main balaie de droite à gauche à hauteur constante ;
        // la balle part du côté où va la main au moment où les doigts s'ouvrent, pas droit devant.
        {
            var st = new double[48]; var sp = new Vector3[48];
            int head = 0, cnt = 0;
            var pos = new Vector3(0.4f, 1.1f, 0f);
            for (int f = -20; f <= 0; f++)
            {
                // Main à 13 m/s dont la direction tourne de 40° à droite à 40° à gauche (balayage devant soi).
                float ang = Mathf.DegToRad(-40f + (f + 20) * 4f);
                pos += new Vector3(-Mathf.Sin(ang), 0f, -Mathf.Cos(ang)) * 13f / 72f;
                st[head] = f / 72.0;
                sp[head] = pos;
                head = (head + 1) % 48; cnt++;
            }
            int opening = (head - 4 + 48) % 48; // doigts ouverts 40 ms avant le lâcher détecté
            int k = VrHand.ReleaseIndex(st, sp, head, cnt, 0.0, 300f, Vector3.Forward, opening);
            var sv = VrHand.CentralVelocity(st, sp, head, cnt, k);
            float side = Mathf.RadToDeg(Mathf.Atan2(-sv.X, -sv.Z));
            Check(k == opening && side > 20f, $"tir à la hanche vers la gauche : la balle part à {side:0}° à gauche (main à l'ouverture)");
        }
        var lift = BallFlight.AirForce(new Vector3(0, 0, -15f), new Vector3(10f, 0, 0));
        Check(lift.Y > 0f, $"sens de l'effet Magnus : rétro → portance ({lift.Y:0.00} N)");
        // Pic du fouetté avec une main qui freine avant le lâcher détecté (accélération 150 ms jusqu'à 22 m/s, puis
        // freinage de 120 ms) : la vitesse retenue reste celle du pic, quel que soit le retard du lâcher.
        foreach (int lateMs in new[] { 0, 60, 90, 120 })
        {
            var tt = new double[48];
            var vv = new Vector3[48];
            int head = 0, cnt = 0;
            double peakT = 0.150, now = 0;
            for (int f = 0; f <= 72; f++)
            {
                double tf = f / 72.0;
                if (tf > peakT + lateMs / 1000.0 + 1e-6) break;
                float sp = tf <= peakT ? 22f * (float)(tf / peakT) : Mathf.Max(0f, 22f * (1f - (float)((tf - peakT) / 0.12)));
                tt[head] = tf; vv[head] = new Vector3(0.2f, 0.1f, -1f).Normalized() * sp;
                head = (head + 1) % 48; cnt = Mathf.Min(cnt + 1, 48); now = tf;
            }
            VrHand.FindPeak(tt, vv, head, cnt, now, 130f, out var pv, out _, out _);
            Check(pv.Length() > 20f && pv.Z < 0f, $"pic retrouvé avec un lâcher détecté {lateMs} ms après : {pv.Length() * 3.6f:0} km/h (pic 79)");
        }
        Check(Goal.Zone(new Vector3(-1.2f, 1.8f, 0)) == "lucarne gauche" && Goal.Zone(new Vector3(1.2f, 0.2f, 0)) == "à ras de terre à droite",
            "zones du but : lucarne, ras de terre, gauche et droite vus du tireur");
    }

    void Estimator()
    {
        var e = new ThrowEstimator();
        double t = 0;
        for (int i = 0; i < 20; i++) { e.Add(t, new Vector3(10f * (float)t, 0, 0)); t += 1.0 / 72.0; }
        var r = e.Regression(100f);
        Check(Mathf.Abs(r.X - 10f) < 0.05f && Mathf.Abs(r.Y) < 0.01f, $"régression : vitesse constante retrouvée ({r.X:0.00})");

        // Main qui freine avant l'ouverture : la régression donne une vitesse récente plausible (sert au sens du lâcher).
        e.Clear(); t = 0; float x = 0;
        for (int i = 0; i < 17; i++)
        {
            float v = i < 14 ? 12f : 12f - (i - 13) * 2.5f; // trois images de freinage avant l'ouverture
            x += v / 72f; t += 1.0 / 72.0;
            e.Add(t, new Vector3(0, 0, -x));
        }
        var reg = e.Regression(100f);
        Check(reg.Length() > 6f && reg.Length() < 12f, $"régression : vitesse plausible pendant le freinage ({reg.Length():0.0} m/s)");

    }

    async Task Shots(string dir)
    {
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var right = L.RightHand;
        var left = L.LeftHand;
        foreach (var b in L.Balls) b.Reset(b.GlobalPosition);
        L.ResetBalls();
        await Frames(5);

        // 1. Vue du joueur : main droite qui tient la balle du socle, main gauche ouverte, salle et partenaire.
        PutHoldAt(right, L.SimRight, L.Balls[0].GlobalPosition);
        // Poses naturelles : manette tenue un peu relevée, avant-bras plus bas que la main (comme au casque).
        L.SimRight.RotationDegrees = new Vector3(15f, -15f, -25f);
        PutHoldAt(right, L.SimRight, L.Balls[0].GlobalPosition);
        right.SimGrip = 1f;
        L.SimLeft.GlobalPosition = new Vector3(-0.26f, 1.2f, -0.36f);
        L.SimLeft.RotationDegrees = new Vector3(12f, 15f, 30f);
        await Frames(4);
        PutHoldAt(right, L.SimRight, new Vector3(0.2f, 1.28f, -0.42f));
        await Seconds(0.5f);
        L.Eye.GlobalPosition = new Vector3(0, 1.62f, 0.05f);
        L.Eye.RotationDegrees = new Vector3(-12f, 0, 0);
        await Save(dir, "01-vue-joueur.png");

        // 2. Gros plan des mains (gauche à moitié fermée par la gâchette).
        left.SimTrigger = 1f;
        left.SimGrip = 0.4f;
        await Seconds(0.4f);
        L.Eye.GlobalPosition = new Vector3(0.05f, 1.45f, 0.12f);
        L.Eye.LookAt(new Vector3(0, 1.22f, -0.4f), Vector3.Up);
        await Save(dir, "02-mains.png");
        // 2b-2d. Main droite qui tient la balle, en gros plan : d'au-dessus, du côté du dos de la main, d'en dessous.
        var hp = right.HoldPosition;
        foreach (var (name, off) in new[]
        {
            ("02b-tenue-dessus.png", new Vector3(0.02f, 0.26f, 0.22f)),
            ("02c-tenue-dos.png", right.GlobalBasis.X.Normalized() * 0.3f + right.GlobalBasis.Z.Normalized() * 0.08f + Vector3.Up * 0.06f),
            ("02d-tenue-dessous.png", new Vector3(0.05f, -0.28f, -0.12f)),
        })
        {
            L.Eye.GlobalPosition = hp + off;
            L.Eye.LookAt(hp + new Vector3(0.04f, 0, 0), Vector3.Up);
            await Save(dir, name);
        }
        left.SimTrigger = 0f; left.SimGrip = 0f;

        // 3. Rayon d'attraction vers une balle au sol.
        L.SimLeft.GlobalPosition = new Vector3(-0.25f, 1.2f, -0.3f);
        L.SimLeft.LookAt(L.Balls[2].GlobalPosition, Vector3.Up);
        await Frames(6);
        L.Eye.GlobalPosition = new Vector3(-0.1f, 1.65f, 0.3f);
        L.Eye.LookAt(new Vector3(0, 0.6f, -1.4f), Vector3.Up);
        await Save(dir, "03-rayon.png");

        // 4. Passe : la balle part vers le partenaire, vue de côté.
        L.SimRight.GlobalPosition = new Vector3(0.3f, 1.35f, -0.1f);
        L.SimRight.Rotation = Vector3.Zero;
        await Seconds(0.3f);
        var aim = AimFromPeak(right.HoldPosition, L.Partner.ChestPoint, 10f) ?? new Vector3(0, 2, -10);
        await Throw(right, L.SimRight, aim);
        await Seconds(0.22f);
        L.Eye.GlobalPosition = new Vector3(3.8f, 1.7f, -2.2f);
        L.Eye.LookAt(new Vector3(0, 1.3f, -3.2f), Vector3.Up);
        await Save(dir, "04-passe.png");

        // 5. Le partenaire renvoie.
        await WaitFor(() => L.Balls[0].Mode == Ball.State.Free && L.Balls[0].LastThrower == Ball.By.Partner, 3f);
        await Seconds(0.25f);
        L.Eye.GlobalPosition = new Vector3(0, 1.62f, 0.05f);
        L.Eye.RotationDegrees = new Vector3(-6f, 0, 0);
        await Save(dir, "05-renvoi.png");

        // 6. Tableau d'aide.
        await Seconds(1.5f);
        L.Eye.GlobalPosition = new Vector3(0, 1.62f, 0.05f);
        L.Eye.LookAt(new Vector3(-1.2f, 1.45f, -1.35f), Vector3.Up);
        await Save(dir, "07-aide.png");

        // 9. Tir de la main droite dans la lucarne gauche du but, vu du côté du but.
        var right9 = L.RightHand;
        L.ResetBalls();
        await Frames(3);
        L.SimRight.GlobalPosition = L.Balls[0].GlobalPosition + new Vector3(0f, 0.06f, 0.04f);
        right9.SimGrip = 1f;
        await WaitFor(() => right9.Held != null, 1f);
        L.SimRight.GlobalPosition = new Vector3(0.3f, 1.6f, -0.1f);
        await Seconds(0.3f);
        var lucarne = L.Goal.ToGlobal(new Vector3(-1.1f, 1.7f, 0f));
        var g0 = Ballistic(right9.HoldPosition, lucarne, 22f) ?? new Vector3(-6f, 1f, -21f);
        var g1 = Ballistic(right9.HoldPosition + g0 * (10.5f / 72f), lucarne, 22f) ?? g0;
        await Throw(right9, L.SimRight, g1);
        await Seconds(0.5f);
        L.SimRight.GlobalPosition = new Vector3(0.24f, 1.18f, -0.38f);
        L.Eye.GlobalPosition = new Vector3(0.6f, 1.7f, -6.2f);
        L.Eye.LookAt(new Vector3(-2.4f, 1.0f, -11f), Vector3.Up);
        await Save(dir, "09-but.png");

        L.Eye.GlobalPosition = new Vector3(0, 1.62f, 0.05f);
        L.Eye.LookAt(new Vector3(1.2f, 1.45f, -1.35f), Vector3.Up);
        await Save(dir, "08-mesures.png");
    }

    async Task Save(string dir, string name)
    {
        await Frames(3);
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(dir.PathJoin(name));
        GD.Print("[LancerShots] ", name);
    }
}
