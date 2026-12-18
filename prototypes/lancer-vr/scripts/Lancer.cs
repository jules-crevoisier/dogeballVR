using System.Collections.Generic;
using System.Linq;
using Godot;

namespace LancerVR;

/// <summary>
/// Scène du prototype : salle vide, deux mains gantées, trois ballons, un partenaire de passes, trois cibles,
/// un tableau d'aide, un tableau des mesures et un tableau de réglages.
/// Arguments (après « -- ») : --lancer-test (test automatique, sans casque), --lancer-shots=DOSSIER (captures, sans casque).
/// </summary>
public partial class Lancer : Node3D
{
    public static Lancer? Instance { get; private set; }
    /// <summary>Horloge du prototype (somme des images) : identique en jeu et en test à images fixes.</summary>
    public static double Now { get; private set; }

    public static StandardMaterial3D GloveMaterial = null!, CuffMaterial = null!, BandMaterial = null!;
    /// <summary>Manchette de la combinaison (scenes/sleeve.gdshader).</summary>
    public static ShaderMaterial SleeveMaterial = null!;
    public static StandardMaterial3D ArmorMaterial = null!;
    public static StandardMaterial3D SuitMaterial = null!, VisorMaterial = null!, ShadowMaterial = null!;

    public bool XrActive { get; private set; }
    public VrHand LeftHand { get; private set; } = null!;
    public VrHand RightHand { get; private set; } = null!;
    public Partner Partner { get; private set; } = null!;
    public readonly List<Target> Targets = new();
    public readonly List<Ball> Balls = new();
    public Camera3D Eye { get; private set; } = null!;
    /// <summary>Supports des mains simulées (sans casque) : le test les déplace.</summary>
    public Node3D SimLeft = null!, SimRight = null!;
    /// <summary>But de handball au fond de la salle.</summary>
    public Goal Goal = null!;

    XROrigin3D origin = null!;
    public XROrigin3D Origin => origin;
    XRCamera3D xrCamera = null!;
    TuningPanel panel = null!;
    Label3D stats = null!;
    OpenXRInterface? openXr;
    double recenterAt = -1;
    int recenterTries;
    VrHand[]? hands;
    double statsAt = -1;
    readonly Vector3[] spawn =
    {
        new(0.42f, 1.0f, -0.55f),   // sur le socle, à droite devant
        new(-0.45f, 0f, -0.75f),    // au sol, à gauche
        new(0.15f, 0f, -1.6f),      // au sol, un peu loin (pour attirer à distance)
    };

    // Mesures affichées
    float lastSpeed, bestSpeed;
    string lastThrowNote = "-", lastShot = "";
    ShotTrace trace = null!;
    /// <summary>Nom court de la méthode de calcul du tir (tableaux).</summary>
    public static string ThrowMethodName => Tuning.Method switch { 1 => "pic (positions)", 2 => "casque au lâcher", 3 => "capteurs au pic", _ => "régression" };
    int throws, passes, catches, catchTries, targetHits;
    string lastPass = "";
    public int Passes => passes;
    public int Catches => catches;

    public override void _EnterTree() => Instance = this;

    public override void _Ready()
    {
        Tuning.Load();
        var args = OS.GetCmdlineUserArgs();
        bool testing = args.Any(a => a.StartsWith("--lancer-"));
        if (!testing) Tuning.LoadUser(); // les tests partent toujours des mêmes réglages
        InitXr(); // d'abord : une exception plus loin ne doit pas laisser le casque sur un écran noir
        BuildMaterials();
        Room.Build(this, XrActive);
        BuildPlayer();
        BuildProps();
        trace = new ShotTrace { Name = "TraceDuTir" };
        AddChild(trace);
        BuildBoards();

        string? shots = args.FirstOrDefault(a => a.StartsWith("--lancer-shots="))?.Substring("--lancer-shots=".Length);
        if (args.Contains("--lancer-test") || shots != null)
            AddChild(new SelfTest { ShotsDir = shots, RunChecks = args.Contains("--lancer-test") });
    }

    void InitXr()
    {
        var xr = XRServer.FindInterface("OpenXR");
        if (xr != null && xr.IsInitialized())
        {
            XrActive = true;
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            GetViewport().UseXR = true;
            // MSAA 4x seulement au casque (quasi gratuit sur le GPU du Quest) : le rendu logiciel des captures plante avec.
            GetViewport().Msaa3D = Viewport.Msaa.Msaa4X;
            openXr = xr as OpenXRInterface;
            if (openXr != null)
            {
                openXr.SessionBegun += OnSessionBegun;
                openXr.PoseRecentered += () => recenterAt = Now + 0.05;
            }
            GD.Print("[Lancer] OpenXR actif");
        }
        else GD.Print("[Lancer] Pas de casque : vue de bureau (mains simulées)");
    }

    void OnSessionBegun()
    {
        if (openXr != null)
        {
            float rate = openXr.DisplayRefreshRate;
            if (rate > 30f) Engine.PhysicsTicksPerSecond = Mathf.RoundToInt(rate);
            GD.Print($"[Lancer] Session OpenXR : {rate:0} Hz");
        }
        recenterAt = Now + 0.6; // le temps que la tête soit suivie
    }

    static void BuildMaterials()
    {
        GloveMaterial = new StandardMaterial3D
        {
            AlbedoTexture = GD.Load<Texture2D>("res://assets/hands/textures/gant_albedo.png"),
            AlbedoColor = new Color(0.33f, 0.35f, 0.39f),
            NormalEnabled = true,
            NormalTexture = GD.Load<Texture2D>("res://assets/hands/textures/glove_normal.png"),
            NormalScale = 0.6f,
            Roughness = 0.62f,
            AOEnabled = true,
            AOTexture = GD.Load<Texture2D>("res://assets/hands/textures/glove_occlusionRoughnessMetallic.png"),
            AOTextureChannel = BaseMaterial3D.TextureChannel.Red,
            RimEnabled = true,
            Rim = 0.35f,
            RimTint = 0.6f,
        };
        CuffMaterial = new StandardMaterial3D
        {
            // Bout de manchette côté avant-bras : mat et sombre, on y lit la fin du bras, pas un tube vide.
            AlbedoColor = new Color(0.045f, 0.048f, 0.055f), Roughness = 0.85f,
        };
        BandMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.25f, 0.9f, 1f), EmissionEnabled = true, Emission = new Color(0.25f, 0.9f, 1f), EmissionEnergyMultiplier = 2.2f,
        };
        ArmorMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.3f, 0.32f, 0.35f), Metallic = 0.3f, Roughness = 0.45f, RimEnabled = true, Rim = 0.35f, RimTint = 0.5f,
        };
        SleeveMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://scenes/sleeve.gdshader") };
        SuitMaterial = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.21f, 0.24f), Roughness = 0.55f, RimEnabled = true, Rim = 0.3f };
        VisorMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.02f, 0.03f, 0.04f), Roughness = 0.1f, Metallic = 0.6f,
            EmissionEnabled = true, Emission = new Color(0.25f, 0.9f, 1f), EmissionEnergyMultiplier = 0.25f,
        };
        ShadowMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0, 0, 0, 0.18f),
        };
    }

    void BuildPlayer()
    {
        origin = new XROrigin3D { Name = "XROrigin3D" };
        AddChild(origin);
        xrCamera = new XRCamera3D { Name = "XRCamera3D", Position = new Vector3(0, 1.65f, 0), Near = 0.03f, Far = 60f };
        origin.AddChild(xrCamera);

        if (XrActive)
        {
            var cl = new XRController3D { Name = "ManetteGauche", Tracker = "left_hand", Pose = "default" };
            var cr = new XRController3D { Name = "ManetteDroite", Tracker = "right_hand", Pose = "default" };
            origin.AddChild(cl);
            origin.AddChild(cr);
            LeftHand = new VrHand { Name = "MainGauche", Left = true, Controller = cl };
            RightHand = new VrHand { Name = "MainDroite", Left = false, Controller = cr };
            cl.AddChild(LeftHand);
            cr.AddChild(RightHand);
            Eye = xrCamera;
        }
        else
        {
            // Sans casque : caméra de bureau et mains posées devant, pilotées par le test ou les captures.
            Eye = new Camera3D { Name = "CameraBureau", Position = new Vector3(0, 1.62f, 0.05f), Fov = 75f, Near = 0.03f, Far = 60f };
            AddChild(Eye);
            Eye.RotationDegrees = new Vector3(-14f, 0, 0);
            Eye.Current = true;
            SimLeft = new Node3D { Name = "SupportGauche", Position = new Vector3(-0.24f, 1.18f, -0.38f), RotationDegrees = new Vector3(-25f, 8f, 0f) };
            SimRight = new Node3D { Name = "SupportDroit", Position = new Vector3(0.24f, 1.18f, -0.38f), RotationDegrees = new Vector3(-25f, -8f, 0f) };
            AddChild(SimLeft);
            AddChild(SimRight);
            LeftHand = new VrHand { Name = "MainGauche", Left = true };
            RightHand = new VrHand { Name = "MainDroite", Left = false };
            SimLeft.AddChild(LeftHand);
            SimRight.AddChild(RightHand);
        }

        foreach (var h in new[] { LeftHand, RightHand })
        {
            h.Thrown += OnThrown;
            h.Caught += OnCaught;
            h.AxPressed += _ => ResetBalls();
            h.ByPressed += _ => { if (Partner.RequestPass(Now)) lastPass = "Passe demandée"; };
        }
    }

    void BuildProps()
    {
        // Socle du premier ballon, à hauteur de main.
        var stand = new StaticBody3D { Name = "Socle", Position = new Vector3(spawn[0].X, 0, spawn[0].Z) };
        var standMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.15f, 0.17f), Metallic = 0.4f, Roughness = 0.4f };
        float top = spawn[0].Y - Tuning.BallRadius;
        stand.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.08f, Height = top }, Position = new Vector3(0, top / 2f, 0) });
        stand.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.09f, Height = top }, MaterialOverride = standMat, Position = new Vector3(0, top / 2f, 0) });
        stand.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.05f, OuterRadius = 0.065f }, MaterialOverride = BandMaterial, Position = new Vector3(0, top, 0) });
        AddChild(stand);

        for (int i = 0; i < spawn.Length; i++)
        {
            var b = Ball.Create(SpawnPoint(i));
            AddChild(b);
            Balls.Add(b);
        }

        Partner = new Partner { Name = "Partenaire", Position = new Vector3(0, 0, -Tuning.PartnerDistance) };
        AddChild(Partner);
        Partner.PassReceived += _ => passes++;
        Partner.PassSent += (_, kind) => { lastPass = $"Passe {kind} : attrape-la !"; catchTries++; };

        foreach (var (pos, r) in new[]
        {
            (new Vector3(-3.4f, 1.5f, -6.5f), 0.55f),
            (new Vector3(3.4f, 1.1f, -5.0f), 0.5f),
        })
        {
            var facing = (new Vector3(0, 1.3f, 0) - pos).Normalized();
            var t = Target.Create(pos, facing, r);
            AddChild(t);
            Targets.Add(t);
            t.Struck += (_, _, off) => { targetHits++; lastThrowNote = off < 0.08f ? "en plein centre !" : $"{off * 100:0} cm du centre"; };
            // Pied de la cible
            AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.05f, Height = pos.Y },
                MaterialOverride = standMat, Position = new Vector3(pos.X, pos.Y / 2f, pos.Z - facing.Z * 0.05f),
            });
        }
    }

    Vector3 SpawnPoint(int i) => spawn[i].Y > 0.01f ? spawn[i] : new Vector3(spawn[i].X, Tuning.BallRadius, spawn[i].Z);

    void BuildBoards()
    {
        // Tableau d'aide, devant à gauche.
        var help = Board(new Vector3(-1.2f, 1.45f, -1.35f), 1.05f, 0.62f);
        help.AddChild(Label(
            "COMMENT JOUER\n\n" +
            "Prendre : serre la poignée (ou la gâchette)\n" +
            "    près d'une balle, même au sol.\n" +
            "Attirer : vise une balle au loin (rayon bleu)\n" +
            "    et serre : elle vient dans ta main.\n" +
            "Lancer : geste du bras, ouvre la main.\n" +
            "Attraper : serre quand la balle arrive.\n" +
            "Passe : lance vers le partenaire, il renvoie.\n\n" +
            "A / X : les balles reviennent devant toi\n" +
            "B / Y : le partenaire t'envoie une passe",
            new Vector3(-0.49f, 0.28f, 0.012f), 30, HorizontalAlignment.Left, VerticalAlignment.Top));
        help.LookAt(new Vector3(0, 1.45f, 0), Vector3.Up, true);

        // Tableau des mesures, devant à droite.
        // But de handball au fond, à gauche du partenaire (ligne à 11 m, filet contre le mur du fond).
        Goal = Goal.Create(new Vector3(-2.2f, 0f, -11f));
        AddChild(Goal);
        Goal.Scored += (b, at, text) => { lastThrowNote = ""; trace.MarkGoal(b, at, b.LinearVelocity.Normalized(), text); };

        var board = Board(new Vector3(1.2f, 1.45f, -1.35f), 0.82f, 0.72f);
        stats = Label("", new Vector3(-0.38f, 0.33f, 0.012f), 30, HorizontalAlignment.Left, VerticalAlignment.Top);
        board.AddChild(stats);
        board.LookAt(new Vector3(0, 1.45f, 0), Vector3.Up, true);

        // Réglages à portée de main droite.
        panel = new TuningPanel { Name = "Reglages", Position = new Vector3(0.75f, 1.18f, -0.15f) };
        AddChild(panel);
        panel.Changed += text => { lastPass = "Réglé : " + text; Tuning.SaveUser(); };
        panel.LookAt(new Vector3(0, 1.3f, -0.1f), Vector3.Up, true);
        panel.RotateObjectLocal(Vector3.Right, Mathf.DegToRad(-20f));
        var foot = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.06f, Height = 0.95f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.15f, 0.17f), Metallic = 0.4f, Roughness = 0.4f },
            Position = new Vector3(0.75f, 0.475f, -0.12f),
        };
        AddChild(foot);
    }

    Node3D Board(Vector3 pos, float w, float h)
    {
        var node = new Node3D { Position = pos };
        AddChild(node);
        node.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(w, h, 0.02f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.1f, 0.11f, 0.13f), Roughness = 0.6f },
        });
        node.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(w, 0.012f, 0.024f) },
            MaterialOverride = BandMaterial, Position = new Vector3(0, h / 2f, 0),
        });
        return node;
    }

    static Label3D Label(string text, Vector3 pos, int size, HorizontalAlignment h, VerticalAlignment v) => new()
    {
        Text = text, Position = pos, FontSize = size, PixelSize = 0.001f, Modulate = new Color(0.94f, 0.96f, 1f),
        HorizontalAlignment = h, VerticalAlignment = v, OutlineSize = 0, Shaded = false, DoubleSided = false,
    };

    public override void _Process(double delta)
    {
        Now += delta;
        if (recenterAt > 0 && Now >= recenterAt)
        {
            // Pas de recentrage tant que la tête n'est pas suivie (il prendrait une pose fausse) : on réessaie, 5 s au plus.
            // (Godot 4.3 : GetTrackingStatus() d'OpenXR n'est jamais renseigné, on lit la pose de la tête.)
            var head = XRServer.GetTracker("head") as XRPositionalTracker;
            var conf = head?.GetPose("default")?.TrackingConfidence ?? XRPose.TrackingConfidenceEnum.None;
            if (XrActive && conf == XRPose.TrackingConfidenceEnum.None && recenterTries++ < 25)
            {
                recenterAt = Now + 0.2;
                return;
            }
            recenterAt = -1;
            recenterTries = 0;
            XRServer.CenterOnHmd(XRServer.RotationMode.ResetButKeepTilt, true);
            GD.Print("[Lancer] Recentré sur le casque");
        }
        panel.Poke(hands ??= new[] { LeftHand, RightHand }, Now);
        foreach (var b in Balls)
            if (b.Mode == Ball.State.Free && (b.GlobalPosition.Y < -2f || b.GlobalPosition.Length() > 40f)) b.Reset(SpawnPoint(Balls.IndexOf(b)));
        UpdateStats();
    }

    void UpdateStats()
    {
        if (Now - statsAt < 0.15) return; // 7 fois par seconde suffit
        statsAt = Now;
        stats.Text =
            "MESURES\n\n" +
            $"Dernier lancer : {lastSpeed * 3.6f:0} km/h\n" +
            $"Record : {bestSpeed * 3.6f:0} km/h\n" +
            $"{lastShot}\n" +
            $"{trace.Impact}{(lastThrowNote.Length > 1 ? " · " + lastThrowNote : "")}\n\n" +
            $"Lancers : {throws}    Buts : {Goal.Goals}    Cibles : {targetHits}\n" +
            $"Passes réussies : {passes}\n" +
            $"Attrapées : {catches} sur {catchTries}\n" +
            lastPass + "\n\n" +
            // Réglages actifs (ceux du tableau sont gardés d'une session à l'autre : on les voit toujours ici).
            $"×{Tuning.Multiplier:0.0} · {ThrowMethodName} · " +
            $"lâcher {(Tuning.ReleaseDrop > 0f ? $"{Tuning.ReleaseDrop * 100:0} %" : "ouvert")} · aide {Tuning.AimAssist * 100:0} %";
    }

    void OnThrown(VrHand hand, Ball ball, Vector3 v)
    {
        throws++;
        lastSpeed = v.Length();
        bestSpeed = Mathf.Max(bestSpeed, lastSpeed);
        lastThrowNote = "-";
        // Angle au-dessus de l'horizontale, écart à gauche/droite du regard, effet en tours par seconde.
        float angle = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(v.Y / Mathf.Max(lastSpeed, 0.01f), -1f, 1f)));
        var flat = new Vector3(v.X, 0, v.Z);
        float side = flat.LengthSquared() > 1e-4f ? Mathf.RadToDeg(HeadForward.SignedAngleTo(flat.Normalized(), Vector3.Down)) : 0f;

        lastShot = $"Angle {angle:+0;-0}°, {(Mathf.Abs(side) < 1f ? "droit devant" : side > 0 ? $"{side:0}° à droite" : $"{-side:0}° à gauche")}\n" +
            $"Effet : rétro {hand.LastBackspinRevs:0.0}, côté {hand.LastSideSpinRevs:0.0} tr/s\n" +
            $"Main au pic {hand.LastPeakHandSpeed * 3.6f:0} km/h, lâcher {hand.LastPeakDelayMs:0} ms après";
        trace.Start(ball, Now);
    }

    void OnCaught(VrHand hand, Ball ball, bool inFlight)
    {
        if (inFlight && ball.LastThrower == Ball.By.Partner)
        {
            catches++;
            lastPass = "Attrapée !";
        }
    }

    /// <summary>Les trois balles reviennent à leur place, devant le joueur.</summary>
    public void ResetBalls()
    {
        // Une balle tenue reste dans la main : A/X ne la fait pas disparaître.
        for (int i = 0; i < Balls.Count; i++)
            if (Balls[i].Mode != Ball.State.Held) Balls[i].Reset(i == 0 ? SpawnPoint(0) : PlayerFloorPoint(SpawnPoint(i)));
        lastPass = "Balles revenues";
    }

    /// <summary>Balles au sol : replacées devant le joueur là où il se tient et dans la direction où il regarde
    /// (la balle du socle reste sur le socle).</summary>
    Vector3 PlayerFloorPoint(Vector3 p)
    {
        var head = Eye.GlobalPosition;
        var fwd = -Eye.GlobalBasis.Z; fwd.Y = 0;
        if (fwd.LengthSquared() < 1e-4f) return p;
        float yaw = Mathf.Atan2(-fwd.X, -fwd.Z);
        var q = p.Rotated(Vector3.Up, yaw);
        var spot = new Vector3(head.X + q.X, p.Y, head.Z + q.Z);
        // Jamais dans un mur.
        spot.X = Mathf.Clamp(spot.X, -Room.HalfWidth + 0.3f, Room.HalfWidth - 0.3f);
        spot.Z = Mathf.Clamp(spot.Z, Room.Back + 0.3f, Room.Front - 0.3f);
        return spot;
    }

    public Vector3 PlayerChest
    {
        get
        {
            var head = Eye.GlobalPosition;
            var fwd = -Eye.GlobalBasis.Z; fwd.Y = 0;
            fwd = fwd.LengthSquared() > 1e-4f ? fwd.Normalized() : Vector3.Forward;
            return head + Vector3.Down * 0.38f + fwd * 0.22f;
        }
    }

    /// <summary>Direction du regard à plat (pour savoir si la balle part vers l'avant).</summary>
    public Vector3 HeadForward
    {
        get
        {
            var f = -Eye.GlobalBasis.Z; f.Y = 0;
            return f.LengthSquared() > 1e-4f ? f.Normalized() : Vector3.Forward;
        }
    }

    public Vector3 PlayerRight
    {
        get
        {
            var r = Eye.GlobalBasis.X; r.Y = 0;
            return r.LengthSquared() > 1e-4f ? r.Normalized() : Vector3.Right;
        }
    }

    /// <summary>
    /// Aide à la visée : si une cible ou le partenaire est à moins de <see cref="Tuning.AimAssistDegrees"/> de l'axe du lancer,
    /// la vitesse est tirée vers la trajectoire qui l'atteint à la même vitesse, en proportion de <see cref="Tuning.AimAssist"/>.
    /// </summary>
    public Vector3 AssistAim(Vector3 from, Vector3 v)
    {
        float speed = v.Length();
        if (speed < 3f) return v;
        var flatV = new Vector3(v.X, 0, v.Z);
        if (flatV.LengthSquared() < 1e-4f) return v;
        Vector3? best = null;
        float bestAngle = Tuning.AimAssistDegrees;
        var points = Targets.Select(t => t.GlobalPosition).Append(Partner.ChestPoint).Append(Goal.ToGlobal(new Vector3(0, Goal.Height / 2f, 0)));
        foreach (var p in points)
        {
            var to = new Vector3(p.X - from.X, 0, p.Z - from.Z);
            float a = Mathf.RadToDeg(flatV.AngleTo(to));
            if (a >= bestAngle) continue;
            var ideal = Ballistic(from, p, speed);
            if (ideal == null) continue;
            bestAngle = a;
            best = ideal;
        }
        return best == null ? v : v.Lerp(best.Value, Tuning.AimAssist).Normalized() * speed;
    }

    /// <summary>Trajectoire tendue à cette vitesse, air compris (sans effet).</summary>
    static Vector3? Ballistic(Vector3 from, Vector3 to, float speed) => BallFlight.SolveThrow(from, to, speed);

    public void PlayAt(AudioStream stream, Vector3 pos, float db)
    {
        var p = new AudioStreamPlayer3D { Stream = stream, VolumeDb = db, Position = pos, UnitSize = 3f };
        AddChild(p);
        p.Finished += p.QueueFree;
        p.Play();
    }
}
