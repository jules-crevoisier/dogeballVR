using System;
using Godot;

namespace EvaArene;

/// <summary>
/// Main gantée d'une manette (lot VR). Port du modèle de lâcher du prototype Lancer (validé au casque) : la balle est tenue par le
/// gameplay (<see cref="Player.HeldBall"/>), cette main lit la poignée/gâchette, note le mouvement du point de tenue à chaque pas,
/// détecte le lâcher (ouverture des doigts ou chute de pression en plein geste) et émet <see cref="Released"/> avec la vitesse et
/// l'effet du geste, en repère carte (l'origine XR est déjà posée sur la carte). Le pilote transmet à <c>Player.Release</c>.
/// </summary>
public partial class VrHand : Node3D
{
    public HandSide Side;
    public bool Left => Side == HandSide.Left;
    /// <summary>La manette suivie (null en test).</summary>
    public XRController3D? Controller;
    internal XRController3D? PalmReference, GripReference;
    internal string PoseSource { get; private set; } = "aim";

    /// <summary>Le XROrigin3D parent (repère des vitesses brutes de la pose).</summary>
    public XROrigin3D? Origin;
    /// <summary>Vrai en test ou sans casque : entrées simulées (SimGrip/SimTrigger), vitesses déduites des positions.</summary>
    public bool Simulated;
    public bool SimTracked = true;
    public float SimGrip, SimTrigger;
    /// <summary>Fixé par le pilote : le gameplay tient une balle dans cette main.</summary>
    public bool Holding;
    /// <summary>Regard du joueur en repère carte (fixé par le pilote).</summary>
    public Vector3 Gaze = Vector3.Forward;
    /// <summary>Lâcher détecté : main, vitesse de départ (m/s, repère carte), rotation donnée au ballon (rad/s).</summary>
    public event Action<HandSide, Vector3, Vector3>? Released;

    /// <summary>Seule la gâchette haute sous l’index commande la prise et le lâcher.</summary>
    public bool Closed { get; private set; }
    public float GripValue { get; private set; }
    public float TriggerValue { get; private set; }
    public bool Tracked { get; private set; } = true;
    /// <summary>Gant grisé (mains inactives).</summary>
    public bool Greyed { get; private set; }
    public Vector3 HandVelocity { get; private set; }
    public float LastPeakHandSpeed { get; private set; }
    public Vector3 LastSpin { get; private set; }
    public float LastSensorPeak { get; private set; }
    public float LastTrackPeak { get; private set; }
    public bool LastUsedTrack { get; private set; }

    const int MotionSize = 48;
    const float TrackPeakMax = 45f;
    /// <summary>Point de tenue : centre de la balle devant la paume, dans le repère de la pose « aim » (géométrie du gant, pas un réglage).</summary>
    static readonly Vector3 HoldOffsetLeft = new(0.09f, -0.065f, 0.085f);
    static readonly Vector3 ModelOffsetLeft = new(-0.03f, -0.05f, 0.15f);
    static readonly StringName ActGrip = "grip", ActTrigger = "trigger";
    static readonly StringName ParamGrip = "parameters/Grip/blend_amount", ParamTrigger = "parameters/Trigger/blend_amount";
    static readonly StringName ParamThumb = "parameters/Thumb/blend_amount", ParamHold = "parameters/Hold/blend_amount";

    readonly double[] motionT = new double[MotionSize];
    readonly Vector3[] motionV = new Vector3[MotionSize], motionW = new Vector3[MotionSize], motionP = new Vector3[MotionSize];
    readonly double[] trackT = new double[MotionSize];
    readonly Vector3[] trackV = new Vector3[MotionSize], trackW = new Vector3[MotionSize], trackP = new Vector3[MotionSize];
    readonly Basis[] motionB = new Basis[MotionSize];
    readonly float[] motionHold = new float[MotionSize];
    readonly double[] squeezeT = new double[24];
    readonly float[] squeezeV = new float[24];
    int motionN, motionHead, squeezeN, squeezeHead;
    Vector3 lastHp, lastPlaneNormal;
    Basis lastHb = Basis.Identity;
    double lastHpAt = -10, regainedAt = -10, lostAt = -10;
    bool trackingLost;
    float rearmTrigger, currentHold;

    Node3D? model;
    FirstPersonGlove? worn;
    internal void FitSleeve(AvatarBody body)
    {
        if(worn==null || !Tracked) return;
        worn.Fit(body);
    }

    // L'attache au contrôleur est constante. Seuls les doigts se ferment.
    internal static Vector3 ContactOffset(bool left) => left ? HoldOffsetLeft : Mirror(HoldOffsetLeft);
    AnimationTree? tree;
    MeshInstance3D? sleeve;
    StandardMaterial3D gloveMat = null!;
    ShaderMaterial? sleeveMat;
    float nearGlow;
    float holdShown, gripShown, triggerShown;

    /// <summary>Centre de la balle tenue, repère carte.</summary>
    public Vector3 HoldPoint => GlobalTransform * ContactOffset(Left);
    static Vector3 Mirror(Vector3 v) => new(-v.X, v.Y, v.Z);

    public override void _Ready()
    {
        gloveMat = new StandardMaterial3D { AlbedoColor = new Color(0.93f, 0.94f, 0.97f), Roughness = 0.55f, Metallic = 0.05f };
        BuildModel();
    }

    void BuildModel()
    {
        if (Arena.Current?.Station == true || Main.VrActive)
        {
            var glove = new FirstPersonGlove(this, Left, Team.Orange);
            worn = glove;
            model = glove.Model;
            model.Name = "Gant";
            glove.Mount(new Transform3D(Basis.Identity,ContactOffset(Left)));
            return;
        }
        var scene = GD.Load<PackedScene>($"res://assets/hands/model/hand_{(Left ? "l" : "r")}.gltf");
        if (scene == null) return;
        model = scene.Instantiate<Node3D>();
        model.Name = "Gant";
        model.Position = Left ? ModelOffsetLeft : Mirror(ModelOffsetLeft);
        AddChild(model);
        foreach (var mesh in model.FindChildren("*", "MeshInstance3D", true, false))
            ((MeshInstance3D)mesh).MaterialOverride = gloveMat;
        sleeveMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/hands/sleeve.gdshader") };
        if (sleeveMat.Shader != null)
        {
            sleeve = new MeshInstance3D
            {
                Name = "Manche",
                Mesh = new CylinderMesh { TopRadius = 1.1f, BottomRadius = 1f, Height = 1f, RadialSegments = 28, Rings = 1, CapTop = false, CapBottom = false },
                MaterialOverride = sleeveMat,
                Position = model.Position + new Vector3(Left ? 0.003f : -0.003f, -0.0025f, 0.04f),
                Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f),
                Scale = new Vector3(0.029f, 0.055f, 0.04f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(sleeve);
        }
        string dir = Left ? "left" : "right";
        var anim = new AnimationPlayer { Name = "AnimationPlayer" };
        var lib = new AnimationLibrary();
        var g = GD.Load<Animation>($"res://assets/hands/anims/{dir}/grip.res");
        var g5 = GD.Load<Animation>($"res://assets/hands/anims/{dir}/grip-5.res");
        var cup = GD.Load<Animation>($"res://assets/hands/anims/{dir}/cup.res");
        if (g == null || g5 == null || cup == null) { anim.QueueFree(); return; }
        lib.AddAnimation("Grip", g);
        lib.AddAnimation("Grip 5", g5);
        lib.AddAnimation("Tenue", cup);
        anim.AddAnimationLibrary("", lib);
        model.AddChild(anim);
        tree = new AnimationTree { Name = "AnimationTree", TreeRoot = HandBlendTree(Left ? "L" : "R") };
        AddChild(tree);
        tree.AnimPlayer = tree.GetPathTo(anim);
        tree.Active = true;
    }

    /// <summary>Couleur d'équipe du liseré de manchette.</summary>
    public void SetTeamColor(Color c)
    {
        sleeveMat?.SetShaderParameter("lisere", c);
        worn?.SetTeam(c.R > c.B ? Team.Orange : Team.Bleu);
    }

    /// <summary>Contour lumineux pendant <paramref name="seconds"/> (main à moins de 0,15 m d'un décor).</summary>
    public void GlowNear(float seconds) => nearGlow = Mathf.Max(nearGlow, seconds);

    /// <summary>Gants grisés si les mains sont inactives.</summary>
    public void SetGreyed(bool grey)
    {
        Greyed = grey;
        worn?.SetGreyed(grey);
        if (gloveMat != null) gloveMat.AlbedoColor = grey ? new Color(0.33f, 0.34f, 0.36f) : new Color(0.93f, 0.94f, 0.97f);
        if (sleeveMat != null) sleeveMat.SetShaderParameter("couleur", grey ? new Color(0.2f, 0.2f, 0.22f) : new Color(0.075f, 0.08f, 0.09f));
    }

    // Le centre du capteur et le point de contact de la balle ne sont pas
    // confondus. La position des doigts reste indépendante des boutons.
    internal static Transform3D FromPalm(Transform3D palm, int sign)
    {
        // La surface de la paume est à 55 mm du pli du poignet sur le gant.
        var contact=new Vector3(-sign*Tuning.C.Throw.BallRadius,0,Tuning.C.Throw.HoldForward-.022f);
        return new(palm.Basis,palm*contact);
    }

    internal static Transform3D PalmFromGrip(Transform3D grip, Transform3D aim, int sign)
    {
        // Certains runtimes ne donnent que la prise. Son axe X définit le
        // plan de la paume. Le rayon projeté dans ce plan donne l'index.
        var x=grip.Basis.X.Normalized();
        var z=aim.Basis.Z.Slide(x);
        if (z.LengthSquared()<.12f) z=-grip.Basis.Y;
        z=z.Normalized();
        var frame=new Basis(x,z.Cross(x).Normalized(),z);
        return new Transform3D(frame,grip.Origin+x*(sign*.019f));
    }

    void LocatePalm()
    {
        if (Controller==null || worn==null || Simulated) return;
        var aim=Controller.Transform;
        int sign=Left?-1:1;
        string source;
        Transform3D palm;
        if (PalmReference?.GetHasTrackingData()==true)
        {
            palm=PalmReference.Transform;
            source="palm";
        }
        else if (GripReference?.GetHasTrackingData()==true)
        {
            palm=PalmFromGrip(GripReference.Transform,aim,sign);
            source="grip";
        }
        else return; // conserver le dernier montage rigide en cas de perte brève
        if (!palm.IsFinite() || palm.Origin.DistanceSquaredTo(aim.Origin)>.095f ||
            Mathf.Abs(palm.Basis.Determinant()-1)>.02f) return;
        var contact=FromPalm(palm,sign);
        Transform=aim.AffineInverse()*contact.TranslatedLocal(-ContactOffset(Left));
        if (source!=PoseSource)
        {
            PoseSource=source;
            ResetMotion();
            GD.Print("[Gant] ",Side," ",source);
        }
    }

    /// <summary>Un pas de jeu : lit les entrées, tient la machine fermée/ouverte, note le mouvement, détecte le lâcher.</summary>
    public void Tick(double now, float dt)
    {
        ReadInput(out float grip, out float trigger);
        GripValue = grip; TriggerValue = trigger;
        bool tracked = Simulated ? SimTracked : Controller == null || Controller.GetHasTrackingData();
        if (!tracked) { if (!trackingLost) lostAt = now; trackingLost = true; }
        else if (trackingLost) { trackingLost = false; regainedAt = now; }
        Tracked = tracked;
        if (tracked) LocatePalm();
        if (model != null) model.Visible = tracked || Holding;

        var c = Tuning.C.Vr;
        bool was = Closed;
        rearmTrigger = Mathf.Min(rearmTrigger, trigger);
        bool indexCloses = trigger >= Mathf.Max(c.GrabOn, rearmTrigger + 0.15f);
        currentHold=trigger;
        if (!Closed && indexCloses)
        {
            Closed = true;
            squeezeN = 0;
        }
        else if (Closed)
        {
            float hold=trigger;
            squeezeT[squeezeHead] = now; squeezeV[squeezeHead] = hold;
            squeezeHead = (squeezeHead + 1) % squeezeT.Length; squeezeN = Mathf.Min(squeezeN + 1, squeezeT.Length);
            if (hold <= c.GrabOff || ReleaseByDrop(now, hold))
            {
                Closed = false; rearmTrigger = trigger;
            }
        }

        if (tracked) RecordMotion(now);
        if (was && !Closed && Holding) OnOpen(now);
        UpdateVisual(dt, grip, trigger);
    }

    void ReadInput(out float grip, out float trigger)
    {
        if (Simulated || Controller == null) { grip = SimGrip; trigger = SimTrigger; return; }
        grip = Controller.GetFloat(ActGrip);
        trigger = Controller.GetFloat(ActTrigger);
    }

    void UpdateVisual(float dt, float grip, float trigger)
    {
        if (nearGlow > 0f) nearGlow -= dt;
        gloveMat.EmissionEnabled = nearGlow > 0f;
        if (nearGlow > 0f) { gloveMat.Emission = new Color(0.25f, 0.9f, 1f); gloveMat.EmissionEnergyMultiplier = 1.4f; }
        float k = Mathf.Min(1f, dt * 20f);
        gripShown = Mathf.Lerp(gripShown, grip, k);
        triggerShown = Mathf.Lerp(triggerShown, trigger, k);
        if (worn != null)
        {
            holdShown = Holding ? 1f : Mathf.MoveToward(holdShown, 0f, dt*10.5f);
            worn.Curl(holdShown,gripShown,triggerShown,Mathf.Clamp(nearGlow*9f,0f,1f));
            return;
        }
        if (tree == null) return;
        holdShown = Mathf.Lerp(holdShown, Holding ? Tuning.C.Vr.HoldClosure : 0f, k);
        tree.Set(ParamGrip, gripShown);
        tree.Set(ParamTrigger, triggerShown);
        tree.Set(ParamThumb, 0f);
        tree.Set(ParamHold, holdShown);
    }

    /// <summary>Lâcher en plein geste : la pression chute de ReleaseDrop depuis son maximum des 250 dernières ms.</summary>
    bool ReleaseByDrop(double now, float hold)
    {
        var c = Tuning.C.Vr;
        if (!Holding || c.ReleaseDrop <= 0f || squeezeN < 3) return false;
        float max = 0f, before = hold;
        double beforeT = now;
        for (int n = 0; n < squeezeN; n++)
        {
            int i = (squeezeHead - 1 - n + squeezeT.Length) % squeezeT.Length;
            double age = now - squeezeT[i];
            if (age > 0.25) break;
            max = Mathf.Max(max, squeezeV[i]);
            if (age <= 0.05) { before = squeezeV[i]; beforeT = squeezeT[i]; }
        }
        // Une détente partielle en armant ne doit pas éjecter la balle.
        // Ne pas anticiper si la gâchette est encore enfoncée à plus de 50 %.
        float releaseLimit=Mathf.Min(.5f,c.GrabOn);
        if (hold>releaseLimit || hold >= max*(1f-c.ReleaseDrop)) return false;
        double span = now - beforeT;
        if (span <= 1e-4 || (hold - before) / span > -3.0) return false;
        var v = Vector3.Zero;
        int cnt = Mathf.Min(3, motionN);
        for (int k = 0; k < cnt; k++) v += motionV[(motionHead - 1 - k + MotionSize) % MotionSize];
        if (cnt > 0) v /= cnt;
        if (v.Length() < 1.5f) return false;
        var flat = new Vector3(Gaze.X, 0, Gaze.Z);
        return v.Dot(flat)>.25f;
    }

    void OnOpen(double now)
    {
        var c = Tuning.C.Vr;
        Vector3 hand, spinHand;
        double peakAt = now;
        Vector3 peakPos = HoldPoint;
        float window = trackingLost ? c.ReleaseLookbackMs + (float)(now - lostAt) * 1000f : c.ReleaseLookbackMs;
        if (trackingLost) hand = PeakMotion(now, window, out spinHand, out peakAt, out peakPos);
        else hand = ReleaseMotion(now, out spinHand, out peakAt, out peakPos);
        // Suivi perdu depuis plus de 100 ms, ou pic vers l'arrière (armé) : la balle tombe de la main.
        if (trackingLost && (now - lostAt > 0.1 || hand.Dot(Gaze) <= 0f)) { hand = Vector3.Zero; spinHand = Vector3.Zero; lastPlaneNormal = Vector3.Zero; }
        LastPeakHandSpeed = hand.Length();
        // Poignet et doigts que la manette ne mesure pas : gain calé sur les tirs réels (StrongShotKmh / StrongHandKmh).
        float gain = c.StrongHandKmh > 1f ? c.StrongShotKmh / c.StrongHandKmh : 1f;
        if (!trackingLost) hand *= gain;
        var v = hand.Length() > c.MaxThrowSpeed ? hand.Normalized() * c.MaxThrowSpeed : hand;
        bool isThrow = v.Length() >= c.MinThrowSpeed;
        var spin = isThrow ? ThrowSpin(v, spinHand, lastPlaneNormal) : Vector3.Zero;
        LastSpin = spin;
        Released?.Invoke(Side, isThrow ? v : Vector3.Zero, spin);
    }

    /// <summary>Note le mouvement du point de tenue à cette image (capteurs de la manette si possible, positions sinon).</summary>
    public void ResetMotion()
    {
        motionN = motionHead = squeezeN = squeezeHead = 0;
        lastHpAt = -10;
        lastPlaneNormal = Vector3.Zero;
    }

    void RecordMotion(double now)
    {
        var hp = HoldPoint;
        var hb = GlobalBasis.Orthonormalized();
        Vector3 v, w = Vector3.Zero;
        if (RuntimeMotion(hp, out var rw) is Vector3 rv) { v = rv; w = rw; }
        else
        {
            double dt = now - lastHpAt;
            bool ok = dt > 1e-4 && dt < 0.1;
            v = ok ? (hp - lastHp) / (float)dt : Vector3.Zero;
            w = ok ? AngularVelocity(lastHb, hb, (float)dt) : Vector3.Zero;
        }
        lastHp = hp; lastHb = hb; lastHpAt = now;
        HandVelocity = v;
        motionT[motionHead] = now; motionV[motionHead] = v; motionW[motionHead] = w;
        motionP[motionHead] = hp; motionB[motionHead] = hb; motionHold[motionHead] = currentHold;
        if (motionN >= 2)
        {
            int two = (motionHead - 2 + MotionSize) % MotionSize, one = (motionHead - 1 + MotionSize) % MotionSize;
            double span = now - motionT[two];
            bool ok = span > 1e-4 && span < 0.08 && now - regainedAt > 0.05;
            trackT[motionHead] = (now + motionT[two]) * 0.5;
            var tv = ok ? (hp - motionP[two]) / (float)span : Vector3.Zero;
            double d1 = motionT[one] - motionT[two], d2 = now - motionT[one];
            if (ok && d1 > 1e-4 && d2 > 1e-4)
            {
                float s1 = (motionP[one] - motionP[two]).Length() / (float)d1, s2 = (hp - motionP[one]).Length() / (float)d2;
                if (Mathf.Max(s1, s2) > 8f && Mathf.Max(s1, s2) > 2.5f * Mathf.Min(s1, s2)) tv = Vector3.Zero;
            }
            if (tv.Length() > TrackPeakMax) tv = Vector3.Zero;
            trackV[motionHead] = tv;
            trackW[motionHead] = ok ? AngularVelocity(motionB[two], hb, (float)span) : Vector3.Zero;
            trackP[motionHead] = (hp + motionP[two]) * 0.5f;
        }
        else { trackT[motionHead] = now; trackV[motionHead] = trackW[motionHead] = Vector3.Zero; trackP[motionHead] = hp; }
        motionHead = (motionHead + 1) % MotionSize;
        motionN = Mathf.Min(motionN + 1, MotionSize);
    }

    /// <summary>Vitesse (au point donné) et rotation de la manette selon le casque ; null sans manette suivie ou en simulation.</summary>
    Vector3? RuntimeMotion(Vector3 point, out Vector3 spin)
    {
        spin = Vector3.Zero;
        if (Simulated || Controller == null) return null;
        var pose = Controller.GetPose();
        if (pose == null || !pose.HasTrackingData) return null;
        var originBasis = Origin?.GlobalBasis ?? Basis.Identity;
        return PointVelocity(pose.LinearVelocity, pose.AngularVelocity, originBasis, XRServer.GetReferenceFrame().Basis,
            point, Controller.GlobalPosition, (float)XRServer.WorldScale, out spin);
    }

    /// <summary>Pic du fouetté : centrale inertielle, ou positions suivies si la centrale a saturé.</summary>
    Vector3 PeakMotion(double now, float windowMs, out Vector3 spin, out double at, out Vector3 pos)
    {
        int idx = FindPeak(motionT, motionV, motionHead, motionN, now, windowMs, out var v, out spin, out lastPlaneNormal, motionW);
        int tIdx = FindPeak(trackT, trackV, motionHead, Mathf.Max(0, motionN - 2), now, windowMs + 15f, out var tv, out var tspin, out var tplane, trackW);
        LastSensorPeak = idx < 0 ? 0f : v.Length();
        LastTrackPeak = tIdx < 0 ? 0f : tv.Length();
        LastUsedTrack = idx >= 0 && tIdx >= 0 && TrackIsBetter(v, tv);
        if (LastUsedTrack) { spin = tspin; lastPlaneNormal = tplane; at = trackT[tIdx]; pos = trackP[tIdx]; return tv; }
        if (idx < 0) { at = now; pos = HoldPoint; return Vector3.Zero; }
        at = motionT[idx]; pos = motionP[idx];
        return v;
    }

    /// <summary>Mouvement de la main au lâcher, lu sur les positions : plateau de vitesse (≥ 85 % du pic), instant le plus proche du regard.</summary>
    Vector3 ReleaseMotion(double now, out Vector3 spin, out double at, out Vector3 pos)
    {
        PeakMotion(now, Tuning.C.Vr.ReleaseLookbackMs, out _, out _, out _);
        LastUsedTrack = true;
        int opening = OpeningIndex(motionT, motionHold, motionHead, motionN, now);
        int k = ReleaseIndex(motionT, motionP, motionHead, motionN, now, 300f, Gaze, opening);
        bool none = k < 0;
        if (none) k = (motionHead - 1 + MotionSize) % MotionSize;
        var v = none ? Vector3.Zero : CentralVelocity(motionT, motionP, motionHead, motionN, k);
        // Une ouverture précoce peut précéder le pic. Récupérer la fin du geste
        // seulement si elle est suivie, dirigée vers l'avant et plus nette.
        if (v.Length() < 1.25f && motionN >= 3 && now - regainedAt > .08)
        {
            int end = (motionHead - 1 + MotionSize) % MotionSize;
            var tail = CentralVelocity(motionT, motionP, motionHead, motionN, end);
            if (tail.Dot(Gaze) > .48f && tail.Length() < 8f && tail.Length() > v.Length())
            {
                v = tail;
                k = end;
            }
        }
        spin = motionW[k]; at = motionT[k]; pos = motionP[k];
        lastPlaneNormal = PlaneNormal(motionP, motionHead, motionN, k);
        return v;
    }

    // ---- Estimateurs purs (copiés du prototype Lancer, validés sur les tirs réels de jules) ----

    /// <summary>
    /// Instant du lâcher dans le tampon. Candidates : les images des <paramref name="windowMs"/> dernières ms dont la vitesse
    /// (positions) atteint 85 % du pic, vers l'avant du regard, et pas après le début de l'ouverture des doigts
    /// (<paramref name="opening"/>, −1 si inconnu). Parmi elles, celles dont la hauteur de tir est à moins de 15° de celle
    /// du regard (on tire vers ce qu'on regarde en hauteur ; par-dessus la tête, la direction tourne de +35° à −45° en
    /// 100 ms) ; et parmi celles-là la plus proche de l'ouverture : c'est la fin du geste qui donne le côté (tir à la
    /// hanche vers la gauche ou la droite). Sans candidate dans la bande, la hauteur la plus proche. −1 si rien.
    /// </summary>
    public static int ReleaseIndex(double[] t, Vector3[] p, int head, int count, double now, float windowMs, Vector3 gaze, int opening = -1)
    {
        int size = t.Length;
        int n = 0;
        while (n < count && (now - t[(head - 1 - n + size) % size]) * 1000.0 <= windowMs) n++;
        float max = 0f;
        for (int k = 0; k < n; k++) max = Mathf.Max(max, CentralVelocity(t, p, head, count, (head - 1 - k + size) % size).Length());
        if (max < 1e-3f) return -1;
        var flatGaze = new Vector3(gaze.X, 0, gaze.Z);
        float gazeElev = Mathf.RadToDeg(Mathf.Atan2(gaze.Y, flatGaze.Length()));
        double limit = opening >= 0 ? t[opening] : double.MaxValue;
        int bestBand = -1, bestAny = -1;
        float bestErr = float.MaxValue;
        for (int k = 0; k < n; k++) // du plus récent au plus ancien
        {
            int i = (head - 1 - k + size) % size;
            if (t[i] > limit + 1e-6) continue;
            var v = CentralVelocity(t, p, head, count, i);
            float sp = v.Length();
            if (sp < 0.85f * max) continue;
            if (flatGaze.LengthSquared() > 1e-4f && v.Dot(flatGaze) <= 0f) continue; // jamais vers l'arrière (armé)
            float elev = Mathf.RadToDeg(Mathf.Atan2(v.Y, new Vector2(v.X, v.Z).Length()));
            float err = Mathf.Abs(elev - gazeElev);
            if (err <= 15f && bestBand < 0) bestBand = i; // la plus récente de la bande
            if (err < bestErr - 1f) { bestErr = err; bestAny = i; } // à 1° près, la plus récente
        }
        return bestBand >= 0 ? bestBand : bestAny;
    }

    /// <summary>
    /// Image où la pression de la gâchette a commencé à chuter avant le lâcher : la dernière image (dans les 250 ms) où elle
    /// était encore à moins de 0,05 de son maximum. −1 si rien.
    /// </summary>
    public static int OpeningIndex(double[] t, float[] hold, int head, int count, double now)
    {
        int size = t.Length;
        float max = 0f;
        int n = 0;
        while (n < count && now - t[(head - 1 - n + size) % size] <= 0.25) { max = Mathf.Max(max, hold[(head - 1 - n + size) % size]); n++; }
        if (n == 0) return -1;
        for (int k = 0; k < n; k++)
        {
            int i = (head - 1 - k + size) % size;
            if (hold[i] >= max - 0.05f) return i;
        }
        return -1;
    }

    /// <summary>Vitesse à l'image <paramref name="k"/> par les positions voisines (centrée si une image plus récente existe).</summary>
    public static Vector3 CentralVelocity(double[] t, Vector3[] p, int head, int count, int k)
    {
        int size = t.Length;
        int newest = (head - 1 + size) % size;
        int ageK = (newest - k + size) % size;
        bool hasNewer = ageK >= 1, hasOlder = ageK + 1 < count;
        // Dernière image (pas de voisine plus récente) : écart sur deux images en arrière, une seule est trop bruitée
        // (jusqu'à +14 km/h relevés au casque).
        int a = hasOlder ? (k - (hasNewer || ageK + 2 >= count ? 1 : 2) + size) % size : k, b = hasNewer ? (k + 1) % size : k;
        double dt = t[b] - t[a];
        return dt > 1e-4 && dt < 0.15 ? (p[b] - p[a]) / (float)dt : Vector3.Zero; // creux à 20 i/s : 50 ms par image
    }

    /// <summary>Normale du plan du geste autour de l'image k, par les positions (nulle si le geste est droit).</summary>
    public static Vector3 PlaneNormal(Vector3[] p, int head, int count, int k)
    {
        int size = p.Length;
        int newest = (head - 1 + size) % size;
        int ageK = (newest - k + size) % size;
        if (ageK + 2 >= count) return Vector3.Zero;
        int a = (k - 2 + size) % size, m = (k - 1 + size) % size, b = ageK >= 1 ? (k + 1) % size : k;
        var d1 = p[k] - p[a];
        var d2 = p[b] - p[m];
        if (b == k) d2 = p[k] - p[m];
        var n = d1.Cross(d2);
        float scale = d1.LengthSquared() * d2.LengthSquared();
        return scale > 1e-12f && n.LengthSquared() > 1e-4f * scale ? n.Normalized() : Vector3.Zero;
    }


    /// <summary>La centrale a saturé si le suivi des positions voit un pic nettement plus rapide (et plausible).</summary>
    /// La centrale doit être près de sa limite (9 m/s et plus) et les deux pics aller dans le même sens (moins de 25°) :
    /// sinon un petit saut de suivi sur une passe douce, ou l'armé qui recule, ferait partir la balle n'importe où.
    public static bool TrackIsBetter(Vector3 sensorPeak, Vector3 trackPeak) =>
        trackPeak.Length() <= TrackPeakMax && sensorPeak.Length() >= 9f && trackPeak.Length() > 1.15f * sensorPeak.Length()
        && sensorPeak.AngleTo(trackPeak) < Mathf.DegToRad(25f);

    /// <summary>Au-delà (45 m/s, plus vite que le record du monde de tir au hand), un pic des positions est un saut de suivi, pas un geste.</summary>

    /// <summary>
    /// Pic du fouetté dans un tampon circulaire (dernier échantillon en head − 1) : l'échantillon le plus rapide de la
    /// fenêtre parmi ceux qui vont dans le sens du geste final (l'armé qui recule ne compte pas ; à égalité, le plus
    /// récent). Avec ses deux voisins, l'instant du pic est affiné entre les images (parabole sur la vitesse) et la
    /// direction prise à cet instant ; sans voisin plus récent (lâcher au pic), on garde l'échantillon tel quel, pour ne
    /// pas tirer la direction vers le passé. <paramref name="planeNormal"/> = normale du plan du geste au pic (nulle si
    /// le geste est droit). Renvoie l'indice du pic dans le tampon, ou −1.
    /// </summary>
    public static int FindPeak(double[] t, Vector3[] v, int head, int count, double now, float windowMs,
        out Vector3 velocity, out Vector3 spin, out Vector3 planeNormal, Vector3[]? w = null)
    {
        int size = t.Length;
        velocity = spin = planeNormal = Vector3.Zero;
        int n = 0;
        while (n < count && (now - t[(head - 1 - n + size) % size]) * 1000.0 <= windowMs) n++;
        if (n == 0) return -1;
        var dir = Vector3.Zero;
        for (int k = 0; k < Mathf.Min(3, n); k++) dir += v[(head - 1 - k + size) % size];
        int best = -1, bestAge = -1;
        for (int k = 0; k < n; k++)
        {
            int i = (head - 1 - k + size) % size;
            if (dir.LengthSquared() > 1e-6f && v[i].Dot(dir) <= 0f) continue;
            if (best < 0 || v[i].LengthSquared() > v[best].LengthSquared()) { best = i; bestAge = k; }
        }
        if (best < 0) return -1;
        velocity = v[best];
        if (w != null) spin = w[best];
        // Voisins pris dans tout le tampon, même hors fenêtre : un pic au bord de la fenêtre garde son plan du geste.
        bool hasNewer = bestAge >= 1, hasOlder = bestAge + 1 < count;
        int newer = (best + 1) % size, older = (best - 1 + size) % size;
        if (hasNewer && hasOlder)
        {
            // Sommet de la parabole passant par |v| aux trois images : décalage δ ∈ [−½ ; ½] image.
            float a = v[older].Length(), b = v[best].Length(), c = v[newer].Length();
            float den = a - 2f * b + c;
            float d = Mathf.Abs(den) > 1e-6f ? Mathf.Clamp(0.5f * (a - c) / den, -0.5f, 0.5f) : 0f;
            var side = d >= 0f ? v[newer] : v[older];
            var dirAt = v[best].Lerp(side, Mathf.Abs(d));
            float peak = b - 0.25f * (a - c) * d;
            velocity = dirAt.LengthSquared() > 1e-8f ? dirAt.Normalized() * Mathf.Max(b, peak) : v[best];
            if (w != null) spin = w[best].Lerp(d >= 0f ? w[newer] : w[older], Mathf.Abs(d));
            planeNormal = v[older].Cross(v[newer]);
        }
        else if (hasOlder)
        {
            int older2 = (best - 2 + size) % size;
            planeNormal = bestAge + 2 < count ? v[older2].Cross(v[best]) : v[older].Cross(v[best]);
        }
        // Normale valable seulement si le geste tourne vraiment (sinon direction mal définie).
        float scale = v[best].LengthSquared();
        planeNormal = planeNormal.LengthSquared() > 1e-4f * scale * scale ? planeNormal.Normalized() : Vector3.Zero;
        return best;
    }

    /// <summary>
    /// Vitesse d'un point de la main dans la salle, à partir des vitesses brutes de la pose OpenXR (Godot 4.3 ne les
    /// tourne pas comme la pose : repère de l'origine × repère de référence du recentrage, échelle du monde), plus
    /// l'entraînement par la rotation (ω × bras de levier). <paramref name="spin"/> = rotation dans la salle (rad/s).
    /// </summary>
    public static Vector3 PointVelocity(Vector3 rawLinear, Vector3 rawAngular, Basis originBasis, Basis referenceBasis,
        Vector3 point, Vector3 controllerPos, float worldScale, out Vector3 spin)
    {
        var basis = originBasis * referenceBasis;
        spin = basis * rawAngular;
        return basis * rawLinear * worldScale + spin.Cross(point - controllerPos);
    }

    /// <summary>Rotation (rad/s, axe × vitesse angulaire) qui fait passer de l'orientation <paramref name="from"/> à <paramref name="to"/> en dt.</summary>
    public static Vector3 AngularVelocity(Basis from, Basis to, float dt)
    {
        var q = (to * from.Inverse()).Orthonormalized().GetRotationQuaternion().Normalized();
        if (q.W < 0f) q = -q; // le plus court chemin
        float angle = 2f * Mathf.Acos(Mathf.Clamp(q.W, -1f, 1f));
        var axis = new Vector3(q.X, q.Y, q.Z);
        if (angle < 1e-5f || axis.LengthSquared() < 1e-12f) return Vector3.Zero;
        return axis.Normalized() * (angle / dt);
    }

    /// <summary>
    /// Rotation donnée au ballon par la main, sans constante inventée. Le ballon tenu tourne avec la main, sauf autour de
    /// la normale du plan du geste (<paramref name="planeNormal"/> ; à défaut, l'axe latéral horizontal du tir) : dans ce
    /// plan il roule sur les doigts en partant, et la rotation du bras qui fouette (par-dessus, à 3/4 ou à la hanche) ne lui
    /// est pas transmise. Restent la vrille (autour de la direction du tir : roucoulette, tir avec effet au rebond) et
    /// l'effet hors du plan du geste (la balle courbe en l'air).
    /// </summary>
    public static Vector3 ThrowSpin(Vector3 velocity, Vector3 handSpin, Vector3 planeNormal)
    {
        var dir = velocity.Normalized();
        var axis = planeNormal;
        // La normale du plan doit être perpendiculaire au tir ; sinon (geste mal défini) on prend l'horizontale.
        if (axis.LengthSquared() > 1e-6f) axis = (axis - dir * axis.Dot(dir));
        if (axis.LengthSquared() < 0.25f) axis = dir.Cross(Vector3.Up);
        var spin = handSpin;
        if (axis.LengthSquared() > 1e-4f)
        {
            axis = axis.Normalized();
            spin -= axis * spin.Dot(axis);
        }
        return spin.Length() > 60f ? spin.Normalized() * 60f : spin;
    }

    /// <summary>Vrille (autour de la direction du tir) et effet latéral (le reste), en tours par seconde.</summary>
    public static void SplitSpin(Vector3 velocity, Vector3 spin, out float twistRevs, out float curveRevs)
    {
        var dir = velocity.LengthSquared() > 1e-6f ? velocity.Normalized() : Vector3.Forward;
        float tw = spin.Dot(dir);
        twistRevs = tw / Mathf.Tau; // signé : + = sens des aiguilles d'une montre vu du tireur
        curveRevs = (spin - dir * tw).Length() / Mathf.Tau;
    }

    static AnimationNodeBlendTree HandBlendTree(string s)
    {
        var bt = new AnimationNodeBlendTree();
        var open = new AnimationNodeAnimation { Animation = "Grip 5" };
        var closed1 = new AnimationNodeAnimation { Animation = "Grip" };
        var closed2 = new AnimationNodeAnimation { Animation = "Grip" };
        var trigger = new AnimationNodeBlend2 { FilterEnabled = true };
        foreach (var b in new[] { "Index_Distal", "Index_Intermediate", "Index_Metacarpal", "Index_Proximal" })
            trigger.SetFilterPath($"Armature/Skeleton3D:{b}_{s}", true);
        var grip = new AnimationNodeBlend2 { FilterEnabled = true };
        foreach (var f in new[] { "Little", "Middle", "Ring" })
            foreach (var p in new[] { "Distal", "Intermediate", "Metacarpal", "Proximal" })
                grip.SetFilterPath($"Armature/Skeleton3D:{f}_{p}_{s}", true);
        // Le pouce n'est pas dans le filtre du grip : il a sa propre commande (capteurs tactiles), pour le pouce levé.
        bt.AddNode("OpenHand", open, new Vector2(-600, 100));
        bt.AddNode("ClosedHand1", closed1, new Vector2(-600, 300));
        bt.AddNode("ClosedHand2", closed2, new Vector2(-360, 300));
        bt.AddNode("Trigger", trigger, new Vector2(-360, 20));
        bt.AddNode("Grip", grip, new Vector2(0, 20));
        // Pouce : piloté seul par les capteurs tactiles des manettes Touch (stick, boutons, repose-pouce).
        var thumb = new AnimationNodeBlend2 { FilterEnabled = true };
        foreach (var p in new[] { "Distal", "Metacarpal", "Proximal" })
            thumb.SetFilterPath($"Armature/Skeleton3D:Thumb_{p}_{s}", true);
        bt.AddNode("OpenHand2", new AnimationNodeAnimation { Animation = "Grip" }, new Vector2(0, 300));
        bt.AddNode("Thumb", thumb, new Vector2(240, 20));
        bt.ConnectNode("Trigger", 0, "OpenHand");
        bt.ConnectNode("Trigger", 1, "ClosedHand1");
        bt.ConnectNode("Grip", 0, "Trigger");
        bt.ConnectNode("Grip", 1, "ClosedHand2");
        bt.ConnectNode("Thumb", 0, "Grip");
        bt.ConnectNode("Thumb", 1, "OpenHand2");
        // Balle en main : pose de tenue du kit (doigts écartés autour d'un objet rond).
        bt.AddNode("HoldPose", new AnimationNodeAnimation { Animation = "Tenue" }, new Vector2(240, 300));
        bt.AddNode("Hold", new AnimationNodeBlend2(), new Vector2(480, 20));
        bt.ConnectNode("Hold", 0, "Thumb");
        bt.ConnectNode("Hold", 1, "HoldPose");
        bt.ConnectNode("output", 0, "Hold");
        return bt;
    }

}
