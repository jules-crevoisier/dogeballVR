using System;
using Godot;

namespace LancerVR;

/// <summary>
/// Une main gantée qui suit une manette (ou une main simulée pour les tests et les captures).
/// Serrer (grip ou gâchette) : prendre une balle sous la main, attirer la balle visée au loin, ou attraper une balle qui arrive.
/// Desserrer : lancer, avec la vitesse réelle de la balle dans la main (<see cref="ThrowEstimator"/>).
/// </summary>
public partial class VrHand : Node3D
{
    public bool Left;
    /// <summary>Manette suivie. Nulle : main simulée, pilotée par <see cref="SimGrip"/> et la position du parent.</summary>
    public XRController3D? Controller;
    public float SimGrip, SimTrigger;
    /// <summary>Main simulée : pouce posé (sur le stick ou les boutons) et index posé sur la gâchette.</summary>
    public bool SimThumbTouch = true, SimTriggerTouch = true;
    public bool SimAx, SimBy;

    public event Action<VrHand, Ball, Vector3>? Thrown;
    public event Action<VrHand, Ball, bool>? Caught; // vrai = balle en vol (attrape), faux = ramassée
    public event Action<VrHand>? AxPressed;
    public event Action<VrHand>? ByPressed;

    public Ball? Held => held;
    public bool Closed => closed;
    public Vector3 HoldPosition => holdPoint.GlobalPosition;
    /// <summary>Bout de l'index (pour appuyer sur les boutons du tableau).</summary>
    public Vector3 IndexTip => skeleton != null && indexTip >= 0
        ? skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(indexTip).Origin
        : GlobalTransform * new Vector3(Left ? 0.02f : -0.02f, -0.03f, -0.05f);
    /// <summary>Bout du pouce (tests).</summary>
    public Vector3 ThumbTip => skeleton != null && thumbTip >= 0
        ? skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(thumbTip).Origin : GlobalPosition;
    int thumbTip = -1;
    /// <summary>Direction pointée par la manette (pose « aim »).</summary>
    public Vector3 AimForward => -GlobalBasis.Z;

    // Point de tenue : centre de la balle devant la paume, dans le repère de la pose « aim ».
    // La paume du gant est vers +X (main gauche) vers x = -0,01 dans ce repère : la balle la touche à peine.
    static Vector3 HoldOffsetLeft => new(-0.008f + Tuning.BallRadius + 0.008f, -0.065f, 0.085f);
    // Le modèle de main de Godot XR Tools est placé ainsi sous la pose « aim » (scènes du kit).
    static readonly Vector3 ModelOffsetLeft = new(-0.03f, -0.05f, 0.15f);

    readonly ThrowEstimator estimator = new();
    Node3D holdPoint = null!;
    Skeleton3D? skeleton;
    int indexTip = -1;
    AnimationTree? tree;
    MeshInstance3D beam = null!;
    StandardMaterial3D beamMaterial = null!;

    Ball? held, pulling, aimed;
    bool closed, ax, by;
    double closedAt = -10;
    Ball? nearMissBall;
    double nearMissAt = -10;
    int nearMissResets;
    float gripShown, triggerShown, thumbShown, holdShown;
    /// <summary>Pose des doigts sur la balle tenue : « hold » ou « cup » (poses du kit).</summary>
    public static string HoldPose = "cup";
    /// <summary>Part de la pose « cup » dans la tenue : le reste est la main mi-fermée, doigts plus ouverts autour d'un ballon de 18 cm.</summary>
    public static float HoldBlend = 0.65f; // « cup » enveloppe mieux un ballon de 18 cm que « hold » (captures comparées)

    // Noms mis en cache : pas d'allocation à chaque image (le ramasse-miettes fait des à-coups au casque).
    static readonly StringName ActGrip = "grip", ActTrigger = "trigger", ActAx = "ax_button", ActBy = "by_button";
    static readonly StringName ActStickTouch = "primary_touch", ActAxTouch = "ax_touch", ActByTouch = "by_touch", ActTriggerTouch = "trigger_touch";
    static readonly StringName ParamGrip = "parameters/Grip/blend_amount", ParamTrigger = "parameters/Trigger/blend_amount";
    static readonly StringName ParamThumb = "parameters/Thumb/blend_amount", ParamHold = "parameters/Hold/blend_amount";
    static readonly StringName ActThumbRest = "secondary_touch"; // repose-pouce (liaison thumbrest/touch de l'action map)
    bool byTrigger; // prise faite à la gâchette (poignée non serrée)
    // Pression de la commande de prise sur les 250 dernières ms (lâcher par chute de pression).
    readonly double[] squeezeT = new double[32];
    readonly float[] squeezeV = new float[32];
    int squeezeN, squeezeHead;
    bool trackingLost;
    /// <summary>Instant de la prise de la balle tenue (l'autre main ne la reprend qu'après 0,3 s).</summary>
    public double HeldSince { get; private set; }
    // La balle prise glisse jusqu'au point de tenue en 60 ms au lieu de s'y téléporter.
    Vector3 snapOffset;
    double snapAt = -10;
    const double SnapSeconds = 0.1;
    StandardMaterial3D bandMat = null!, stripeMat = null!;
    float bandGlow = 1f;
    int beamWarm = 3;
    // Mouvement de la main à chaque image (point de tenue) : vitesse et rotation, des capteurs de la manette au casque,
    // des positions sinon. Sert au tir (pic du geste), à l'effet donné au ballon et au rebond sur la main.
    const int MotionSize = 48;
    readonly double[] motionT = new double[MotionSize];
    readonly Vector3[] motionV = new Vector3[MotionSize], motionW = new Vector3[MotionSize], motionP = new Vector3[MotionSize];
    int motionN, motionHead;
    // Même mouvement relu sur les positions et orientations suivies (écart sur 2 images, daté au milieu) : la centrale
    // inertielle de la manette sature pendant un vrai fouetté (16 g, alors que la main en encaisse 30 à 60 au pic),
    // sa vitesse reste alors bloquée vers 10-12 m/s ; les positions, recalées par les caméras, ne saturent pas.
    readonly double[] trackT = new double[MotionSize];
    readonly Vector3[] trackV = new Vector3[MotionSize], trackW = new Vector3[MotionSize], trackP = new Vector3[MotionSize];
    readonly Basis[] motionB = new Basis[MotionSize];
    readonly float[] motionHold = new float[MotionSize]; // pression de la poignée qui tient la balle, à chaque image
    float currentHold;
    readonly float[] trackRaw = new float[MotionSize]; // vitesse des positions avant le tri des sauts (journal)
    readonly byte[] motionConf = new byte[MotionSize]; // confiance du suivi : 0 aucune, 1 faible (centrale seule), 2 haute
    Vector3 lastHp;
    Basis lastHb = Basis.Identity;
    double lastHpAt = -10;
    /// <summary>Vitesse actuelle du point de tenue (m/s).</summary>
    public Vector3 HandVelocity { get; private set; }
    /// <summary>Dernier tir : vitesse de la main au pic du geste (m/s) et rotation donnée au ballon (rad/s).</summary>
    public float LastPeakHandSpeed { get; private set; }
    public Vector3 LastSpin { get; private set; }
    /// <summary>Dernier tir : temps entre le pic du geste et le lâcher détecté (ms).</summary>
    public float LastPeakDelayMs { get; private set; }
    /// <summary>Dernier tir : vrille (autour de la direction du tir) et effet latéral (tours par seconde).</summary>
    public float LastTwistRevs { get; private set; }
    public float LastCurveRevs { get; private set; }
    bool pendingGrab;
    /// <summary>Attrape tardive : la balle a frôlé la main dans les <see cref="Tuning.CatchAfterMs"/> précédentes et n'est
    /// pas encore trop loin (au-delà de 60 cm, on la laisse : la ramener se verrait) ; elle revient alors dans la main en glissant.</summary>
    const float LateCatchReach = 0.6f;
    static readonly Color BandCyan = new(0.25f, 0.9f, 1f), BandMiss = new(1f, 0.25f, 0.15f);
    Node3D? plate;
    Transform3D plateOffset;
    int plateBone = -1;
    // Réarmement séparé pour la poignée et la gâchette : après un lâcher, chaque commande doit remonter de 0,15 depuis son
    // minimum pour refermer la main. Un index resté enfoncé sur la gâchette n'empêche donc pas de reprendre à la poignée.
    float rearmGrip, rearmTrigger;
    float closedMin; // pression la plus basse depuis la fermeture (resserrer relance la fenêtre d'attrape)
    double regainedAt = -10, missAt = -10, lostAt = -10;
    Ball? deflected;
    double deflectedAt = -10;
    double cannotGrabUntil;

    public override void _Ready()
    {
        holdPoint = new Node3D { Name = "PointDeTenue", Position = Mirror(HoldOffsetLeft) };
        AddChild(holdPoint);
        BuildModel();
        BuildBeam();
    }

    Vector3 Mirror(Vector3 v) => Left ? v : new Vector3(-v.X, v.Y, v.Z);

    void BuildModel()
    {
        string side = Left ? "l" : "r";
        string dir = Left ? "left" : "right";
        var scene = GD.Load<PackedScene>($"res://assets/hands/model/hand_{side}.gltf");
        var model = scene.Instantiate<Node3D>();
        model.Name = "Gant";
        model.Position = Mirror(ModelOffsetLeft);
        AddChild(model);

        var mat = Lancer.GloveMaterial;
        foreach (var mesh in model.FindChildren("*", "MeshInstance3D", true, false))
            ((MeshInstance3D)mesh).MaterialOverride = mat;
        skeleton = model.FindChildren("*", "Skeleton3D", true, false) is { Count: > 0 } s ? (Skeleton3D)s[0] : null;
        indexTip = skeleton?.FindBone(Left ? "Index_Tip_L" : "Index_Tip_R") ?? -1;
        thumbTip = skeleton?.FindBone(Left ? "Thumb_Tip_L" : "Thumb_Tip_R") ?? -1;

        // Combinaison façon EVA : manchette courte opaque au poignet (comme les gants de Half-Life: Alyx), bande lumineuse,
        // plaque sur le dos de la main avec un filet lumineux. Les bandes brillent plus fort quand la main est prête à attraper.
        // Le poignet du gant est une ellipse d'environ 5 × 7 cm centrée en (0,003 ; -0,0025) à z = 0,02 (repère du modèle).
        bandMat = (StandardMaterial3D)Lancer.BandMaterial.Duplicate();
        stripeMat = (StandardMaterial3D)Lancer.BandMaterial.Duplicate();
        var wrist = new Vector3(0.003f, -0.0025f, 0f);
        var sleeve = new MeshInstance3D
        {
            Name = "Manche",
            Mesh = new CylinderMesh { TopRadius = 1.1f, BottomRadius = 1f, Height = 1f, RadialSegments = 28, Rings = 1, CapTop = false, CapBottom = false },
            MaterialOverride = Lancer.SleeveMaterial,
            Position = Mirror(ModelOffsetLeft + wrist + new Vector3(0f, 0f, 0.04f)),
            Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f),
            Scale = new Vector3(0.029f, 0.055f, 0.04f), // x, longueur, y (après rotation)
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(sleeve);
        // Fond de la manchette côté avant-bras, un peu en retrait du bord : on n'y voit pas l'intérieur du gant.
        AddChild(new MeshInstance3D
        {
            Name = "FondDeManchette",
            Mesh = new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 28, Rings = 1 },
            MaterialOverride = Lancer.CuffMaterial,
            Position = Mirror(ModelOffsetLeft + wrist + new Vector3(0f, 0f, 0.046f)),
            Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f),
            Scale = new Vector3(0.029f * 1.06f, 0.002f, 0.04f * 1.06f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        var band = new MeshInstance3D
        {
            Name = "Bande",
            Mesh = new TorusMesh { InnerRadius = 0.93f, OuterRadius = 1.07f, Rings = 32, RingSegments = 6 },
            MaterialOverride = bandMat,
            Position = Mirror(ModelOffsetLeft + wrist + new Vector3(0f, 0f, 0.024f)),
            Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f),
            Scale = new Vector3(0.0305f, 0.05f, 0.0415f),
        };
        AddChild(band);
        if (skeleton != null) BuildBackPlate(skeleton);

        // Animation des doigts : poses « Grip » (fermée) et « Grip 5 » (ouverte) du kit, mélangées par le grip et la gâchette.
        var player = new AnimationPlayer { Name = "AnimationPlayer" };
        var lib = new AnimationLibrary();
        lib.AddAnimation("Grip", GD.Load<Animation>($"res://assets/hands/anims/{dir}/grip.res"));
        lib.AddAnimation("Grip 5", GD.Load<Animation>($"res://assets/hands/anims/{dir}/grip-5.res"));
        lib.AddAnimation("Tenue", GD.Load<Animation>($"res://assets/hands/anims/{dir}/{HoldPose}.res"));
        player.AddAnimationLibrary("", lib);
        model.AddChild(player);
        tree = new AnimationTree
        {
            Name = "AnimationTree",
            TreeRoot = HandBlendTree(Left ? "L" : "R"),
        };
        AddChild(tree);
        tree.AnimPlayer = tree.GetPathTo(player);
        tree.Active = true;
    }

    /// <summary>
    /// Plaque de protection bombée sur le dos de la main (gants des combinaisons EVA), avec un filet lumineux.
    /// Placée d'après la pose de repos du squelette : entre le poignet et les jointures, décalée vers le dos de la main.
    /// </summary>
    void BuildBackPlate(Skeleton3D sk)
    {
        string s = Left ? "L" : "R";
        int wristB = sk.FindBone($"Wrist_{s}");
        int index = sk.FindBone($"Index_Proximal_{s}"), little = sk.FindBone($"Little_Proximal_{s}"), middle = sk.FindBone($"Middle_Proximal_{s}");
        if (wristB < 0 || index < 0 || little < 0 || middle < 0) return;
        // Tout dans le repère de cette main (VrHand) : le squelette peut être tourné ou mis à l'échelle sous l'Armature.
        var toHand = GlobalTransform.AffineInverse() * sk.GlobalTransform;
        Vector3 P(int b) => toHand * sk.GetBoneGlobalRest(b).Origin;
        var w = P(wristB); var m = P(middle); var i = P(index); var l = P(little);
        var along = (m - w).Normalized();
        var across = (l - i).Normalized();
        var back = along.Cross(across).Normalized();
        // Paume vers +X pour la main gauche (le point de tenue est de ce côté) : le dos est à l'opposé.
        if (back.X * (Left ? -1f : 1f) < 0f) back = -back;
        across = back.Cross(along).Normalized();
        var center = w.Lerp(m, 0.62f) + back * 0.009f;
        var basis = new Basis(across, back, -along); // X en travers, Y vers le dos, Z vers le poignet
        float width = (l - i).Length() + 0.012f;

        // La plaque suit l'os du poignet (les poses de tenue le tournent un peu) : décalage mesuré au repos.
        var wristRest = toHand * sk.GetBoneGlobalRest(wristB);
        plateOffset = wristRest.AffineInverse() * new Transform3D(basis, center);
        plateBone = wristB;
        plate = new Node3D { Name = "PlaqueDosDeMain", Transform = new Transform3D(basis, center) };
        var holder = plate;
        AddChild(holder);
        holder.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 8 },
            MaterialOverride = Lancer.ArmorMaterial,
            Scale = new Vector3(width / 2f - 0.008f, 0.0045f, 0.024f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        holder.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.0035f, 0.003f, 0.032f) },
            MaterialOverride = stripeMat,
            Position = new Vector3(0f, 0.0042f, 0f),
        });
    }

    /// <summary>Même arbre que hand_blend_tree.tres du kit : la gâchette ferme l'index, le grip ferme les autres doigts.</summary>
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

    void BuildBeam()
    {
        beamMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            AlbedoColor = new Color(0.35f, 0.95f, 1f, 0.35f),
        };
        beam = new MeshInstance3D
        {
            Name = "Rayon",
            Mesh = new CylinderMesh { TopRadius = 0.0025f, BottomRadius = 0.006f, Height = 1f, RadialSegments = 6, Rings = 1 },
            MaterialOverride = beamMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            TopLevel = true,
            Visible = false,
        };
        AddChild(beam);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        double now = Lancer.Now;
        ReadInput(out float grip, out float trigger, out bool axNow, out bool byNow, out bool thumbTouch, out bool triggerTouch);

        bool tracked = Controller == null || Controller.GetHasTrackingData();
        if (Controller != null)
        {
            // Suivi perdu (manette hors champ, derrière le dos) : la main reste figée, mais on lit toujours la poignée,
            // et la balle part avec la dernière vitesse connue si on la lâche à ce moment-là.
            if (!tracked) { if (!trackingLost) lostAt = now; trackingLost = true; }
            else if (trackingLost) { trackingLost = false; regainedAt = now; } // on garde les échantillons d'avant la coupure
            Visible = tracked || held != null;
        }

        if (axNow && !ax) AxPressed?.Invoke(this);
        if (byNow && !by) ByPressed?.Invoke(this);
        ax = axNow; by = byNow;

        // Prendre : poignée ou gâchette. Lâcher : on suit la commande qui a servi à prendre (la poignée en général) :
        // un index resté sur la gâchette ne retient pas la balle.
        float squeeze = Mathf.Max(grip, trigger);
        bool wasClosed = closed;
        rearmGrip = Mathf.Min(rearmGrip, grip);
        rearmTrigger = Mathf.Min(rearmTrigger, trigger);
        bool gripCloses = grip >= Mathf.Max(Tuning.GrabOn, rearmGrip + 0.15f);
        bool triggerCloses = trigger >= Mathf.Max(Tuning.GrabOn, rearmTrigger + 0.15f);
        if (!closed && (gripCloses || triggerCloses))
        {
            closed = true;
            byTrigger = !gripCloses;
            squeezeN = 0;
            closedMin = squeeze;
        }
        else if (closed)
        {
            // Poing serré en deux temps (gâchette d'abord, poignée ensuite) : c'est la poignée qui tient la balle.
            if (byTrigger && grip >= Tuning.GrabOn) { byTrigger = false; squeezeN = 0; }
            float hold = byTrigger ? trigger : grip;
            currentHold = hold;
            PushSqueeze(now, hold);
            // Main déjà fermée qui se resserre nettement : nouvelle tentative d'attrape (« je serre au moment où elle arrive »).
            closedMin = Mathf.Min(closedMin, squeeze);
            if (held == null && squeeze >= closedMin + 0.15f) { closedAt = now; closedMin = squeeze; }
            if (hold <= Tuning.GrabOff || ReleaseByDrop(now, hold))
            {
                closed = false;
                rearmGrip = grip;
                rearmTrigger = trigger;
            }
        }

        if (held != null && (!IsInstanceValid(held) || held.Holder != this)) held = null;
        if (pulling != null && (!IsInstanceValid(pulling) || pulling.Holder != this)) pulling = null;

        // Mouvement de cette image noté avant le lâcher : si le pic tombe sur l'image du lâcher, il compte.
        if (tracked) RecordMotion(now);

        if (closed && !wasClosed) OnClose(now);
        else if (closed && pendingGrab && now >= cannotGrabUntil) OnClose(now);
        if (!closed) pendingGrab = false;
        if (!closed && wasClosed) OnOpen(now);

        if (pulling != null)
        {
            if (pulling.StepPull(holdPoint.GlobalPosition, dt))
            {
                var b = pulling;
                pulling = null;
                if (closed) Take(b, now, inFlight: false);
                else b.Launch(Vector3.Zero, Vector3.Zero, Ball.By.Nobody, now);
            }
        }

        if (held != null)
        {
            float k = 1f - (float)Mathf.Clamp((now - snapAt) / SnapSeconds, 0.0, 1.0);
            held.GlobalPosition = holdPoint.GlobalPosition + snapOffset * (k * k);
            held.GlobalBasis = GlobalBasis;
            if (tracked) estimator.Add(now, holdPoint.GlobalPosition);
        }
        else if (pulling == null && tracked)
        {
            CheckCatch(now);
        }

        if (tracked) UpdateAim(now); else beam.Visible = false;
        UpdateBands(now, dt);
        UpdateFingers(grip, trigger, thumbTouch, triggerTouch, dt);
        if (plate != null && skeleton != null)
            plate.Transform = GlobalTransform.AffineInverse() * skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(plateBone) * plateOffset;
    }

    void ReadInput(out float grip, out float trigger, out bool axNow, out bool byNow, out bool thumbTouch, out bool triggerTouch)
    {
        if (Controller == null)
        {
            grip = SimGrip; trigger = SimTrigger; axNow = SimAx; byNow = SimBy;
            thumbTouch = SimThumbTouch; triggerTouch = SimTriggerTouch;
            return;
        }
        grip = Controller.GetFloat(ActGrip);
        trigger = Controller.GetFloat(ActTrigger);
        axNow = Controller.IsButtonPressed(ActAx);
        byNow = Controller.IsButtonPressed(ActBy);
        thumbTouch = Controller.IsButtonPressed(ActStickTouch) || Controller.IsButtonPressed(ActAxTouch)
            || Controller.IsButtonPressed(ActByTouch) || Controller.IsButtonPressed(ActThumbRest) || axNow || byNow;
        triggerTouch = Controller.IsButtonPressed(ActTriggerTouch) || trigger > 0.05f;
    }

    void PushSqueeze(double now, float v)
    {
        squeezeT[squeezeHead] = now;
        squeezeV[squeezeHead] = v;
        squeezeHead = (squeezeHead + 1) % squeezeT.Length;
        squeezeN = Mathf.Min(squeezeN + 1, squeezeT.Length);
    }

    /// <summary>
    /// Lâcher en plein geste : la pression chute de <see cref="Tuning.ReleaseDrop"/> depuis son maximum des 250 dernières ms,
    /// vite (plus de 3 unités par seconde sur 50 ms), pendant que la balle part vers l'avant à plus de 1,5 m/s.
    /// Une main qui se détend pendant l'armé (balle vers l'arrière) ou au repos ne lâche pas.
    /// </summary>
    bool ReleaseByDrop(double now, float hold)
    {
        if (held == null || Tuning.ReleaseDrop <= 0f || squeezeN < 3) return false;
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
        if (hold >= max * (1f - Tuning.ReleaseDrop)) return false;
        double span = now - beforeT;
        if (span <= 1e-4 || (hold - before) / span > -3.0) return false;
        var v = estimator.Regression(60f);
        if (v.Length() < 1.5f) return false;
        // Vers l'avant du regard, ou franchement rapide (passe de côté, sans regarder) : un armé ne va pas à 3 m/s.
        var fwd = Lancer.Instance?.HeadForward ?? Vector3.Forward;
        return v.Dot(fwd) > 0f || v.Length() > 3f;
    }

    /// <summary>Bande du poignet et filet du dos de la main : plus vifs quand la main fermée peut attraper, ou tient la balle.</summary>
    void UpdateBands(double now, float dt)
    {
        bool ready = closed && held == null && (now - closedAt) * 1000.0 <= Tuning.CatchBeforeMs;
        bool missed = now - missAt < 0.3;
        float target = missed ? 4f : ready ? 4.5f : held != null ? 3f : 1.4f;
        bandGlow = Mathf.MoveToward(bandGlow, target, dt * 30f);
        // Attrape ratée (balle repoussée par la main) : la bande vire au rouge un instant.
        var c = missed ? BandMiss : BandCyan;
        bandMat.Emission = c;
        bandMat.AlbedoColor = c;
        bandMat.EmissionEnergyMultiplier = bandGlow;
        stripeMat.EmissionEnergyMultiplier = bandGlow * 0.5f;
    }

    void OnClose(double now)
    {
        closedAt = now;
        // Fermée juste après un lâcher (0,15 s) : la prise est reportée à la fin de ce délai, pas perdue.
        pendingGrab = now < cannotGrabUntil;
        if (held != null || pulling != null || now < cannotGrabUntil || trackingLost) return;

        // 1. Balle qui vient de frôler la main ouverte : attrape tardive.
        if (nearMissBall != null && IsInstanceValid(nearMissBall) && nearMissBall.Mode == Ball.State.Free
            && (now - nearMissAt) * 1000.0 <= Tuning.CatchAfterMs
            && nearMissBall.GlobalPosition.DistanceTo(holdPoint.GlobalPosition) <= LateCatchReach
            && nearMissBall.Resets == nearMissResets) // pas une balle remise en place entre-temps (A/X)
        {
            Take(nearMissBall, now, inFlight: true);
            return;
        }

        // 2. Balle sous la main (libre, ou tenue par l'autre main : on se la passe).
        var near = Nearest(Tuning.NearRadius + Tuning.BallRadius);
        if (near != null)
        {
            bool inFlight = near.Mode == Ball.State.Free && near.LinearVelocity.Length() > 2.5f;
            if (near.Mode == Ball.State.Held) near.Holder?.Forget(near);
            Take(near, now, inFlight);
            return;
        }

        // 3. Balle visée au loin : elle vient dans la main (sauf si une balle arrive : on veut l'attraper, pas attirer).
        if (aimed != null && aimed.Mode == Ball.State.Free && !IncomingBall())
        {
            pulling = aimed;
            aimed.StartPull(this);
            Pulse(0.25f, 0.05f);
        }
    }

    void OnOpen(double now)
    {
        if (held == null) return;
        var ball = held;
        held = null;
        // Physique pure : la balle part avec la vitesse et la rotation de la main au pic du geste (capteurs de la manette,
        // ou positions et orientations sans capteurs), sans multiplicateur, sans aide, sans réglage.
        Vector3 hand, spinHand;
        double peakAt = now;
        Vector3 peakPos = ball.GlobalPosition;
        // Suivi perdu au lâcher : le pic est cherché dans les images d'avant la coupure (jusqu'à 400 ms en arrière) ;
        // avant, la balle partait à vitesse nulle et tombait.
        // Seulement si la coupure date de moins de 100 ms et que ce pic va vers l'avant : sinon il daterait de l'armé
        // (main derrière la tête) et la balle partirait en arrière ; on garde alors la vitesse donnée par le casque.
        float window = trackingLost ? Tuning.ReleaseLookbackMs + (float)(now - lostAt) * 1000f : Tuning.ReleaseLookbackMs;
        if (trackingLost) hand = PeakMotion(now, window, out spinHand, out peakAt, out peakPos);
        else hand = ReleaseMotion(now, out spinHand, out peakAt, out peakPos);
        if (trackingLost && (now - lostAt > 0.1 || hand.Dot(Lancer.Instance?.HeadForward ?? Vector3.Forward) <= 0f))
        {
            hand = RuntimeMotion(ball.GlobalPosition, out spinHand) ?? Vector3.Zero;
            peakAt = now; peakPos = ball.GlobalPosition; lastPlaneNormal = Vector3.Zero;
            GD.Print($"[Tir] {Name} suivi perdu depuis {(now - lostAt) * 1000.0:0} ms : vitesse du casque {hand.Length() * 3.6f:0} km/h");
        }
        var plane = lastPlaneNormal;
        LastPeakHandSpeed = hand.Length();
        LastPeakDelayMs = (float)((now - peakAt) * 1000.0);
        // Poignet et doigts (non mesurés par la manette) : gain calé sur le tir réel de jules, voir Tuning.FlickGain.
        if (!trackingLost) hand *= Tuning.FlickGain;
        var v = hand.Length() > Tuning.MaxThrowSpeed ? hand.Normalized() * Tuning.MaxThrowSpeed : hand; // garde-fou (144 km/h)
        bool isThrow = v.Length() >= Tuning.MinThrowSpeed;
        var spin = isThrow ? ThrowSpin(v, spinHand, plane) : Vector3.Zero;
        LastSpin = spin;
        SplitSpin(v, spin, out float twist, out float curve);
        LastTwistRevs = twist;
        LastCurveRevs = curve;
        ball.Launch(v, spin, isThrow ? Ball.By.Player : Ball.By.Nobody, now);
        if (isThrow) LogThrow(now, v, spinHand, spin);
        if (isThrow)
        {
            // La balle est partie au pic du geste, pas au lâcher détecté (jusqu'à 130 ms plus tard, main déjà freinée) :
            // on la recale là où elle serait, en douceur sur 3 images pour ne pas la voir sauter.
            if (now > peakAt + 0.001)
            {
                float dt = (float)(now - peakAt);
                var shift = BallFlight.Simulate(peakPos, v, spin, dt) - ball.GlobalPosition;
                if (shift.Length() > 3f) shift = shift.Normalized() * 3f; // le recalage est balayé : il s'arrête devant un obstacle
                ball.Nudge(shift, 3);
            }
            ball.ThrowOrigin = peakPos; // point de départ réel (mesures, trace)
        }
        estimator.Clear();
        cannotGrabUntil = now + 0.15;
        if (isThrow)
        {
            Pulse(Mathf.Clamp(v.Length() / 18f, 0.15f, 0.7f), 0.06f);
            Thrown?.Invoke(this, ball, v);
        }
    }

    /// <summary>Note le mouvement du point de tenue à cette image (capteurs de la manette si possible).</summary>
    void RecordMotion(double now)
    {
        var hp = holdPoint.GlobalPosition;
        var hb = holdPoint.GlobalBasis.Orthonormalized();
        Vector3 v, w = Vector3.Zero;
        if (RuntimeMotion(hp, out var rw) is Vector3 rv) { v = rv; w = rw; }
        else
        {
            // Sans capteurs (test, ou pas de vitesse donnée) : différences de positions et d'orientations.
            double dt = now - lastHpAt;
            bool ok = dt > 1e-4 && dt < 0.1;
            v = ok ? (hp - lastHp) / (float)dt : Vector3.Zero;
            w = ok ? AngularVelocity(lastHb, hb, (float)dt) : Vector3.Zero;
        }
        lastHp = hp;
        lastHb = hb;
        lastHpAt = now;
        HandVelocity = v;
        motionT[motionHead] = now;
        motionV[motionHead] = v;
        motionW[motionHead] = w;
        motionP[motionHead] = hp;
        motionB[motionHead] = hb;
        motionHold[motionHead] = currentHold;
        motionConf[motionHead] = (byte)(Controller?.GetPose()?.TrackingConfidence ?? XRPose.TrackingConfidenceEnum.High);
        // Vitesse des positions entre l'image d'il y a deux images et celle-ci, datée au milieu.
        if (motionN >= 2)
        {
            int two = (motionHead - 2 + MotionSize) % MotionSize;
            double span = now - motionT[two];
            bool ok = span > 1e-4 && span < 0.08 && now - regainedAt > 0.05; // pas le saut de position au retour du suivi
            trackT[motionHead] = (now + motionT[two]) * 0.5;
            var tv = ok ? (hp - motionP[two]) / (float)span : Vector3.Zero;
            trackRaw[motionHead] = tv.Length();
            // Saut de recalage par les caméras (les deux demi-écarts très différents à grande vitesse) ou vitesse
            // impossible : cet échantillon est écarté, pas toute la mesure.
            int one = (motionHead - 1 + MotionSize) % MotionSize;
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
        else { trackT[motionHead] = now; trackV[motionHead] = trackW[motionHead] = Vector3.Zero; trackP[motionHead] = hp; trackRaw[motionHead] = 0f; }
        motionHead = (motionHead + 1) % MotionSize;
        motionN = Mathf.Min(motionN + 1, MotionSize);
    }

    Vector3 lastPlaneNormal;

    /// <summary>Dernier tir : pic lu sur la centrale inertielle et pic lu sur les positions suivies (m/s), et la source gardée.</summary>
    public float LastSensorPeak { get; private set; }
    public float LastTrackPeak { get; private set; }
    public bool LastUsedTrack { get; private set; }

    /// <summary>
    /// Le pic du fouetté parmi les mouvements notés dans les <paramref name="windowMs"/> dernières ms (voir <see cref="FindPeak"/>),
    /// lu deux fois : vitesse de la centrale inertielle, et vitesse des positions suivies. La centrale est plus fine tant
    /// qu'elle ne sature pas ; si les positions montrent un pic nettement plus rapide (+15 %), c'est qu'elle a saturé, et
    /// on garde le mouvement des positions (vitesse, direction, rotation, point de départ).
    /// </summary>
    Vector3 PeakMotion(double now, float windowMs, out Vector3 spin, out double at, out Vector3 pos)
    {
        int idx = FindPeak(motionT, motionV, motionHead, motionN, now, windowMs, out var v, out spin, out lastPlaneNormal, motionW);
        int tIdx = FindPeak(trackT, trackV, motionHead, Mathf.Max(0, motionN - 2), now, windowMs + 15f, out var tv, out var tspin, out var tplane, trackW);
        LastSensorPeak = idx < 0 ? 0f : v.Length();
        LastTrackPeak = tIdx < 0 ? 0f : tv.Length();
        LastUsedTrack = idx >= 0 && tIdx >= 0 && TrackIsBetter(v, tv);
        if (LastUsedTrack)
        {
            spin = tspin; lastPlaneNormal = tplane; at = trackT[tIdx]; pos = trackP[tIdx];
            return tv;
        }
        if (idx < 0) { at = now; pos = holdPoint.GlobalPosition; return Vector3.Zero; }
        at = motionT[idx];
        pos = motionP[idx];
        return v;
    }

    /// <summary>
    /// Mouvement de la main au lâcher, lu sur les positions suivies. Mesuré sur les 39 tirs de jules (18/12) : la vitesse
    /// de la centrale inertielle était deux fois trop basse pendant le fouetté (6-8 m/s quand la main parcourait
    /// 13-15 m/s) ; le pic de vitesse forme un plateau de 50 à 120 ms où la direction de la main tourne de +35° à -45°
    /// (le bras passe par-dessus la tête) ; et la poignée s'ouvrait souvent 50 à 100 ms trop tard, bras déjà en bas.
    /// La manette ne sait pas quand les doigts lâchent le ballon : on prend, dans ce plateau (vitesse ≥ 85 % du pic),
    /// l'instant où la main va le plus vers où l'on regarde. Vitesse et direction restent celles de la main à cet instant.
    /// </summary>
    Vector3 ReleaseMotion(double now, out Vector3 spin, out double at, out Vector3 pos)
    {
        // Mesures pour le tableau et le journal : pics de la centrale et des positions dans les 200 ms.
        PeakMotion(now, Tuning.ReleaseLookbackMs, out _, out _, out _);
        LastUsedTrack = true;
        var gaze = Lancer.Instance?.Gaze ?? Vector3.Forward;
        int opening = OpeningIndex(motionT, motionHold, motionHead, motionN, now);
        int k = ReleaseIndex(motionT, motionP, motionHead, motionN, now, 300f, gaze, opening); // ouverture détectée jusqu'à 150 ms en retard
        bool none = k < 0; // rien vers l'avant (main ouverte pendant l'armé, ou au repos) : la balle tombe de la main
        if (none) k = (motionHead - 1 + MotionSize) % MotionSize;
        var v = none ? Vector3.Zero : CentralVelocity(motionT, motionP, motionHead, motionN, k);
        spin = motionW[k];
        at = motionT[k];
        pos = motionP[k];
        lastPlaneNormal = PlaneNormal(motionP, motionHead, motionN, k);
        return v;
    }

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
    /// Image où la pression de la poignée a commencé à chuter avant le lâcher : la dernière image (dans les 250 ms) où elle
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

    /// <summary>
    /// Journal du tir (adb logcat -s godot) : ce que la manette a mesuré, pour corriger la physique d'après les vrais
    /// gestes. Puis les 30 dernières images : temps (ms avant le lâcher), vitesse centrale, vitesse des positions, hauteur.
    /// </summary>
    void LogThrow(double now, Vector3 v, Vector3 spinHand, Vector3 spin)
    {
        var flat = new Vector3(v.X, 0, v.Z).Length();
        float elev = Mathf.RadToDeg(Mathf.Atan2(v.Y, flat));
        var sb = new System.Text.StringBuilder();
        sb.Append($"[Tir] {Name} depart {v.Length() * 3.6f:0} km/h elev {elev:0} deg | centrale {LastSensorPeak * 3.6f:0} km/h, positions {LastTrackPeak * 3.6f:0} km/h, source {(LastUsedTrack ? "positions" : "centrale")}");
        sb.Append($" | retard {LastPeakDelayMs:0} ms | rot main {spinHand.Length():0.0} rad/s, ballon {spin.Length():0.0} rad/s (vrille {LastTwistRevs:0.0}, lat {LastCurveRevs:0.0} tr/s) | suivi {(trackingLost ? "perdu" : "ok")}");
        GD.Print(sb.ToString());
        sb.Clear();
        // Par image : ms avant le lâcher : vitesse centrale / vitesse des positions (x = écartée) / confiance / position.
        sb.Append("[Tir] images");
        int n = Mathf.Min(30, motionN);
        for (int k = n - 1; k >= 0; k--)
        {
            // logcat coupe les lignes trop longues (la fin du tir manquait) : 6 images par ligne.
            if (k != n - 1 && (n - 1 - k) % 6 == 0) { GD.Print(sb.ToString()); sb.Clear(); sb.Append("[Tir] images"); }
            int i = (motionHead - 1 - k + MotionSize) % MotionSize;
            var p = motionP[i];
            sb.Append($" {(motionT[i] - now) * 1000.0:0}:g{motionHold[i]:0.00}:{motionV[i].Length():0.0}/{trackRaw[i]:0.0}{(trackV[i] == Vector3.Zero && trackRaw[i] > 0f ? "x" : "")}/c{motionConf[i]}/{p.X:0.00},{p.Y:0.00},{p.Z:0.00}");
        }
        GD.Print(sb.ToString());
    }

    /// <summary>La centrale a saturé si le suivi des positions voit un pic nettement plus rapide (et plausible).</summary>
    /// La centrale doit être près de sa limite (9 m/s et plus) et les deux pics aller dans le même sens (moins de 25°) :
    /// sinon un petit saut de suivi sur une passe douce, ou l'armé qui recule, ferait partir la balle n'importe où.
    public static bool TrackIsBetter(Vector3 sensorPeak, Vector3 trackPeak) =>
        trackPeak.Length() <= TrackPeakMax && sensorPeak.Length() >= 9f && trackPeak.Length() > 1.15f * sensorPeak.Length()
        && sensorPeak.AngleTo(trackPeak) < Mathf.DegToRad(25f);

    /// <summary>Au-delà (45 m/s, plus vite que le record du monde de tir au hand), un pic des positions est un saut de suivi, pas un geste.</summary>
    const float TrackPeakMax = 45f;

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

    Vector3 LatestSpin() => motionN > 0 ? motionW[(motionHead - 1 + MotionSize) % MotionSize] : Vector3.Zero;

    /// <summary>Vitesse (au point donné) et rotation de la manette selon le casque ; nulle sans manette suivie.</summary>
    Vector3? RuntimeMotion(Vector3 point, out Vector3 spin)
    {
        spin = Vector3.Zero;
        var pose = Controller?.GetPose();
        if (pose == null || !pose.HasTrackingData) return null;
        var originBasis = Lancer.Instance?.Origin?.GlobalBasis ?? Basis.Identity;
        return PointVelocity(pose.LinearVelocity, pose.AngularVelocity, originBasis, XRServer.GetReferenceFrame().Basis,
            point, Controller!.GlobalPosition, (float)XRServer.WorldScale, out spin);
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

    /// <summary>Attrape d'une balle en vol : la main doit s'être fermée peu avant le contact (ou juste après, voir OnClose).</summary>
    void CheckCatch(double now)
    {
        var hp = holdPoint.GlobalPosition;
        foreach (var b in Ball.All)
        {
            if (b.Mode != Ball.State.Free || b.LinearVelocity.Length() < 1.5f) continue;
            float d = SegmentDistance(b.PreviousPosition, b.GlobalPosition, hp);
            if (d > Tuning.CatchRadius) continue;
            if (closed && (now - closedAt) * 1000.0 <= Tuning.CatchBeforeMs && now >= cannotGrabUntil)
            {
                Take(b, now, inFlight: true);
                return;
            }
            // Frôlement (pour l'attrape tardive), sauf la balle qu'on vient soi-même de lancer.
            if (!closed && now >= cannotGrabUntil) { nearMissBall = b; nearMissAt = now; nearMissResets = b.Resets; }
            if (d <= Tuning.BallRadius + PalmRadius && now >= cannotGrabUntil) Deflect(b, hp, now);
        }
    }

    const float PalmRadius = 0.045f;

    /// <summary>
    /// La balle touche la main sans être attrapée : elle rebondit dessus (au lieu de traverser le gant), la manette vibre
    /// et la bande du poignet vire au rouge. On peut encore la saisir juste après (attrape tardive).
    /// </summary>
    void Deflect(Ball b, Vector3 hp, double now)
    {
        if (b == deflected && now - deflectedAt < 0.25) return;
        // Choc dans le repère de la main : une main qui va vers la balle la renvoie plus fort (on peut la taper).
        var hv = HandVelocity;
        var rel = b.LinearVelocity - hv;
        var n = b.GlobalPosition - hp;
        if (n.LengthSquared() < 1e-6f) n = -rel;
        n = n.Normalized();
        float vn = rel.Dot(n);
        if (vn < 0f) rel -= (1f + Tuning.HandBounce) * vn * n; // main molle : rebond amorti
        b.GlobalPosition = hp + n * (Tuning.BallRadius + PalmRadius + 0.005f);
        b.LinearVelocity = rel * 0.9f + hv;
        deflected = b;
        deflectedAt = now;
        missAt = now;
        b.Play(Sfx.Bounce, -6f);
        Pulse(0.3f, 0.03f);
    }

    void Take(Ball ball, double now, bool inFlight)
    {
        held = ball;
        HeldSince = now;
        snapOffset = ball.GlobalPosition - holdPoint.GlobalPosition;
        if (snapOffset.Length() > LateCatchReach) snapOffset = snapOffset.Normalized() * LateCatchReach;
        snapAt = now;
        ball.TakeBy(this);
        estimator.Clear();
        estimator.Add(now, holdPoint.GlobalPosition);
        nearMissBall = null;
        if (inFlight) { ball.Play(Sfx.Catch, -2f); Pulse(0.75f, 0.09f); }
        else { ball.Play(Sfx.Grab, -8f); Pulse(0.35f, 0.04f); }
        Caught?.Invoke(this, ball, inFlight);
    }

    /// <summary>La balle a été prise par l'autre main ou remise en place.</summary>
    public void Forget(Ball ball)
    {
        if (held == ball) held = null;
        if (pulling == ball) pulling = null;
    }

    /// <summary>Une balle libre arrive vers la main (plus de 2 m/s, à moins de 4 m, en approche).</summary>
    bool IncomingBall()
    {
        var hp = holdPoint.GlobalPosition;
        foreach (var b in Ball.All)
        {
            if (b.Mode != Ball.State.Free) continue;
            var v = b.LinearVelocity;
            var to = hp - b.GlobalPosition;
            if (v.Length() > 2f && to.Length() < 4f && v.Dot(to) > 0f) return true;
        }
        return false;
    }

    Ball? Nearest(float radius)
    {
        Ball? best = null;
        float bestD = radius;
        var hp = holdPoint.GlobalPosition;
        foreach (var b in Ball.All)
        {
            if (b.Mode == Ball.State.Partner || b.Mode == Ball.State.Pulled) continue;
            if (b.Mode == Ball.State.Held && (b.Holder == this || b.Holder == null || Lancer.Now - b.Holder.HeldSince < 0.3)) continue;
            float d = b.GlobalPosition.DistanceTo(hp);
            if (d < bestD) { bestD = d; best = b; }
        }
        return best;
    }

    /// <summary>Balle proche (halo) ou visée au loin (halo et rayon), quand la main est libre.</summary>
    void UpdateAim(double now)
    {
        aimed = null;
        beam.Visible = false;
        if (beamWarm > 0)
        {
            // Rayon minuscule les premières images : son matériau est compilé avant la première visée.
            beamWarm--;
            beam.GlobalTransform = new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.001f), GlobalPosition);
            beam.Visible = true;
            return;
        }
        // Main déjà fermée : serrer n'attirerait rien, donc pas de rayon (il faut rouvrir puis serrer).
        if (held != null || pulling != null || !Visible || closed || IncomingBall()) return;

        var near = Nearest(Tuning.NearRadius + Tuning.BallRadius);
        if (near != null) { near.Highlight(1f); return; }

        var origin = GlobalPosition;
        var fwd = AimForward;
        float bestAngle = float.MaxValue;
        foreach (var b in Ball.All)
        {
            if (b.Mode != Ball.State.Free || b.LinearVelocity.Length() > Tuning.PullMaxBallSpeed) continue;
            var to = b.GlobalPosition - origin;
            float dist = to.Length();
            if (dist < 0.35f || dist > Tuning.PullRange) continue;
            float angle = Mathf.RadToDeg(fwd.AngleTo(to));
            // Cône plus large de près : une balle à 1 m n'oblige pas à viser au degré près.
            float cone = Mathf.Max(Tuning.PullConeDegrees, Mathf.RadToDeg(Mathf.Atan2(0.22f, dist)));
            if (angle > cone || angle >= bestAngle) continue;
            bestAngle = angle;
            aimed = b;
        }
        if (aimed == null) return;
        aimed.Highlight(0.8f);
        var from = holdPoint.GlobalPosition; // le rayon part de la paume, pas de devant le gant
        var target = aimed.GlobalPosition;
        float len = from.DistanceTo(target) - Tuning.BallRadius;
        if (len < 0.1f) return;
        var mid = from + (target - from).Normalized() * (len * 0.5f);
        var up = (target - from).Normalized();
        var basis = BasisFromY(up);
        beam.GlobalTransform = new Transform3D(basis.Scaled(new Vector3(1f, len, 1f)), mid);
        beam.Visible = true;
    }

    static Basis BasisFromY(Vector3 y)
    {
        var x = Mathf.Abs(y.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : y.Cross(Vector3.Up).Normalized();
        var z = x.Cross(y).Normalized();
        return new Basis(x, y, z);
    }

    /// <summary>
    /// Doigts : le grip (analogique) ferme majeur, annulaire et auriculaire ; la gâchette ferme l'index (posé dessus sans
    /// appuyer : légèrement plié, levé : l'index pointe) ; le pouce se lève quand il ne touche rien. Balle en main : la main
    /// se referme autour du ballon quelle que soit la pression.
    /// </summary>
    void UpdateFingers(float grip, float trigger, bool thumbTouch, bool triggerTouch, float dt)
    {
        if (tree == null) return;
        bool holding = held != null || pulling != null;
        float g = holding ? Tuning.HoldClosure : grip;
        float t = holding ? Tuning.HoldClosure : Mathf.Max(trigger, triggerTouch ? 0.22f : 0f);
        // Pouce levé (ne touche rien) : tendu, même poing serré. Posé : à moitié plié, et fermé quand on serre.
        float thumb = holding ? 0f : thumbTouch ? Mathf.Lerp(0.5f, 1f, grip) : 0f;
        gripShown = Mathf.MoveToward(gripShown, g, dt * 12f);
        triggerShown = Mathf.MoveToward(triggerShown, t, dt * 12f);
        thumbShown = Mathf.MoveToward(thumbShown, thumb, dt * 8f);
        tree.Set(ParamGrip, gripShown);
        tree.Set(ParamTrigger, triggerShown);
        tree.Set(ParamThumb, thumbShown);
        holdShown = Mathf.MoveToward(holdShown, holding ? HoldBlend : 0f, dt * 12f);
        tree.Set(ParamHold, holdShown);
    }

    public void Pulse(float amplitude, float seconds)
    {
        Controller?.TriggerHapticPulse("haptic", 0.0, amplitude, seconds, 0.0);
    }

    public static float SegmentDistance(Vector3 a, Vector3 b, Vector3 p)
    {
        var ab = b - a;
        float len2 = ab.LengthSquared();
        if (len2 < 1e-8f) return a.DistanceTo(p);
        float t = Mathf.Clamp((p - a).Dot(ab) / len2, 0f, 1f);
        return (a + ab * t).DistanceTo(p);
    }
}
