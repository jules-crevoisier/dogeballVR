using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Text;
using Godot;
using DogeballVR.Gameplay;
using DogeballVR.Maps;

namespace DogeballVR.Sandbox;

/// <summary>
/// Bac à sable des contrôles VR (<c>--bac-a-sable</c>, APK « Dogeball Bac à sable ») : sans hôte, sans bots ni manches, le joueur
/// essaie un geste à la fois, choisi dans un menu visé au laser (<see cref="SandboxMenu"/>), et lit sur un tableau à sa droite ce que
/// le jeu a mesuré et décidé. Tout passe par le vrai code du jeu (HandThrower, Ball, Assist, KcRules, LiftController, Feedback) :
/// les seuils affichés sont ceux du match. Règles de balle et de lift : celles de La Fosse (carte VR à lift), recharge du lift
/// raccourcie à 3 s pour enchaîner les essais.
/// Le joueur reste au centre (rond au sol) ; le jeu est recalé sur sa tête au lancement et à chaque recentrage du casque.
/// </summary>
public partial class VrSandbox : Node3D
{
    public enum Exercise { Ramasser, Lancer, Effet, Cloche, Attraper, Parade, Palier, Lift, Coeurs, Vibrations }

    /// <summary>Identifiant du joueur (équipe 0, zone 0).</summary>
    public const int PlayerId = 0;
    /// <summary>Recharge du lift dans le bac à sable (s) : 18 s sur La Fosse, trop long pour enchaîner des essais.</summary>
    public const float LiftCooldown = 3f;
    /// <summary>Durée du KO dans l'exercice des cœurs (s), avant que les cœurs reviennent.</summary>
    public const double KoSeconds = 3.0;
    static readonly float[] PitchSpeeds = { 7f, 10f, 14f, 18f };

    public bool XrActive { get; init; }

    // Joueur
    public XROrigin3D Origin { get; private set; } = null!;
    public XRCamera3D Head { get; private set; } = null!;
    public HandThrower Left { get; private set; } = null!;
    public HandThrower Right { get; private set; } = null!;
    /// <summary>Paumes (gants sur la pose « grip ») : c'est là que la balle se prend.</summary>
    public Node3D LeftPalm { get; private set; } = null!;
    public Node3D RightPalm { get; private set; } = null!;
    public Hurtbox Player { get; private set; } = null!;

    // Décor et exercices
    public SandboxMenu Menu { get; private set; } = null!;
    public SandboxPitcher Pitcher { get; private set; } = null!;
    public SandboxTarget Target { get; private set; } = null!;
    public SandboxTarget FloorTarget { get; private set; } = null!;
    public LiftController? Lift { get; private set; }
    public Exercise Current { get; private set; } = Exercise.Lancer;
    /// <summary>Cœurs du joueur (exercice des cœurs).</summary>
    public int Lives { get; private set; } = 2;
    /// <summary>Texte du tableau des mesures (essais sans casque).</summary>
    public string Readout { get; private set; } = "";
    /// <summary>Journal des derniers événements, le plus récent en premier.</summary>
    public IReadOnlyList<string> Log => log;
    /// <summary>Balle posée sur le socle 0 (gauche) ou 1 (droite), ou null.</summary>
    public Ball? Docked(int slot) => docked[slot];
    /// <summary>Position du socle dans le repère du joueur (XROrigin3D).</summary>
    public Vector3 Home(int slot) => homes[slot];
    /// <summary>Plateau qui porte le joueur (monte avec le lift).</summary>
    public Node3D Deck => deck;
    public ThrowReading? LastThrow => lastThrow;
    public int TargetHits => targetHits;
    public int Catches => catches;
    public int Perfects => perfects;
    public int Misses => misses;
    public int Parries => parries;
    /// <summary>Vibrations demandées (essais sans casque : la manette n'existe pas, on compte les demandes).</summary>
    public int HapticRequests { get; private set; }

    Node3D deck = null!, pillar = null!, wall = null!, padMark = null!;
    MapData rules = null!;
    Label3D titleLabel = null!, tipLabel = null!, liveLabel = null!, logLabel = null!;
    const float BoardTop = 0.5f, BoardBottom = -0.5f;
    Action<float> fade = _ => { };
    readonly List<string> log = new();
    readonly Vector3[] homes = { new(-0.38f, 0.95f, -0.42f), new(0.38f, 0.95f, -0.42f) };   // socles, repère du plateau
    readonly Ball?[] docked = new Ball?[2 + FloorSpots.Length];
    /// <summary>Balles posées au sol (exercice Ramasser), repère du monde : une à portée de main, deux à viser.</summary>
    static readonly Vector3[] FloorSpots = { new(0.45f, 0.11f, -0.55f), new(-0.35f, 0.11f, -3.4f), new(1.0f, 0.11f, -3.6f) };
    /// <summary>Aide à la prise de l'essai maison (HandThrower.HomeAssist) : gâchette = grip, ramassage des balles lentes, balle tirée à distance.</summary>
    public bool EasyGrab { get => HandThrower.HomeAssist; set => HandThrower.HomeAssist = value; }
    bool hints = true;
    Xr.ControllerHints leftHint = null!, rightHint = null!;
    /// <summary>Prise facile par exercice : la prise du match (grip seul, au bon moment) là où on s'entraîne à attraper.</summary>
    readonly Dictionary<Exercise, bool> easyBy = new();
    /// <summary>Exercices réussis (objectif atteint), gardés d'un exercice à l'autre : coche dans le menu.</summary>
    readonly HashSet<Exercise> done = new();
    Label3D verdictLabel = null!;
    double verdictUntil;
    Ball? lobBall;
    readonly bool[] pullSeen = new bool[2];
    int pulls;
    int curveHits, floorHits, hostileCatches, chargedHits, highThrows, kos, patternsPlayed;
    readonly Dictionary<Ball, Flight> flights = new();
    readonly Dictionary<Ball, Pass> passes = new();
    double clock, koUntil = -1, nextReadout;
    int speedIndex = 1, vibrationHand = -1, aimIndex;
    int throwsCount, targetHits, catches, perfects, misses, parries, hits;
    ThrowReading? lastThrow;
    string lastTargetResult = "";
    float lastFlightAngle;
    readonly HandMotion[] motion = { new(), new() };

    sealed class Flight { public double Since; public bool Pedestal; public int Slot; }

    /// <summary>Balle du lanceur suivie pour expliquer une attrape manquée : main la plus proche, instant du passage, grip.</summary>
    sealed class Pass
    {
        public float MinDistance = float.PositiveInfinity;
        public double At;
        public int Hand = -1;
        public bool Done;
    }

    /// <summary>Vitesse de la main et rotation du poignet sur 4 images (même fenêtre que HandThrower).</summary>
    sealed class HandMotion
    {
        readonly Vector3[] pos = new Vector3[4];
        readonly float[] yaw = new float[4];
        readonly double[] time = new double[4];
        int count;
        public float Speed, Spin;
        public void Push(Vector3 p, float y, double t)
        {
            for (int i = 3; i > 0; i--) { pos[i] = pos[i - 1]; yaw[i] = yaw[i - 1]; time[i] = time[i - 1]; }
            pos[0] = p; yaw[0] = y; time[0] = t;
            count = Math.Min(count + 1, 4);
            if (count < 2) return;
            double dt = time[0] - time[count - 1];
            if (dt <= 1e-4) return;
            Speed = (pos[0] - pos[count - 1]).Length() / (float)dt;
            Spin = Mathf.AngleDifference(yaw[count - 1], yaw[0]) / (float)dt;
        }
    }

    static readonly Dictionary<Exercise, (string Title, string Tip)> Texts = new()
    {
        [Exercise.Ramasser] = ("Ramasser", "Une balle à portée : ferme la main dessus (grip ou gâchette), sans viser le bon moment. Une balle plus loin : vise-la avec la manette, un rayon vert la relie à ta main, appuie et elle vient dans ta main."),
        [Exercise.Lancer] = ("Lancer", "Prends une balle sur un socle en fermant le grip, lance vers la cible et lâche le grip au bout du geste. La balle revient seule sur son socle."),
        [Exercise.Effet] = ("Effet", "Lance en tournant le poignet d'un coup sec, comme un frisbee : la balle part d'un côté puis revient. Contourne le pilier pour toucher la cible."),
        [Exercise.Cloche] = ("Cloche", "Lance vers le haut, bras qui monte franchement (plus de 32°) : la balle passe le mur et retombe dans l'anneau au sol."),
        [Exercise.Attraper] = ("Attraper", "Le lanceur prévient : anneau jaune puis rouge, deux bips. Main ouverte vers la balle, ferme le grip juste avant qu'elle arrive : moins de 0,35 s avant, moins de 0,15 s pour une attrape parfaite."),
        [Exercise.Parade] = ("Parade", "Mains vides et ouvertes. Lève une main devant le visage, bras à moitié tendu : une balle non chargée qui la touche est déviée. Une parade par main toutes les 1,5 s."),
        [Exercise.Palier] = ("Palier", "Attrape la passe de ton allié (balle orange) : elle passe au palier 1. Une attrape parfaite d'un tir adverse ajoute aussi un palier. Lance ensuite sur la cible."),
        [Exercise.Lift] = ("Lift", "Reste sur le rond au sol et accroupis-toi 1 s : tu montes de 1,6 m pour 6 s. Une balle lancée d'en haut gagne un palier."),
        [Exercise.Coeurs] = ("Cœurs", "Tes cœurs sont au dos de ta main gauche : tourne-la vers toi. Laisse le lanceur te toucher : un cœur de moins par touche, KO à zéro, retour des cœurs 3 s plus tard."),
        [Exercise.Vibrations] = ("Vibrations", "Choisis une vibration du jeu à droite pour la sentir dans les manettes. Si rien ne vibre, regarde la force réglée en bas du tableau."),
    };

    public override void _Ready()
    {
        Name = "BacASable";
        rules = MapData.Load("res://maps/la_fosse.json");
        KcRules.Configure(rules.Rules, true);
        Assist.Configure(rules.BallRules);
        Assist.VrRules = true;   // lancers planifiés comme au casque, même dans l'essai sans casque
        // Gravité et vol de la balle de la carte, comme MatchController.ConfigureMap (le bac à sable ne passe pas par lui).
        Ball.GravityFactor = rules.BallRules.BallGravityFactor;
        Ball.MaxFlightSeconds = rules.BallRules.MaxFlightSeconds;
        // Retour de jules au casque (18/12) : la balle se prend facilement, comme dans l'essai maison ; sauf là où l'on s'entraîne
        // à attraper un tir au bon moment (Attraper, Parade, Palier), où la prise est celle du match. Réglable dans chaque exercice.
        foreach (Exercise e in Enum.GetValues(typeof(Exercise))) easyBy[e] = e is not (Exercise.Attraper or Exercise.Parade or Exercise.Palier);
        BuildWorld();
        BuildPlayer();
        BuildBoard();
        BuildMenu();
        AddFeedback();
        Ball.Released += OnReleased;
        Player.Hit += OnHit;
        Select(Exercise.Ramasser);
        GD.Print($"[BacASable] Prêt ({(XrActive ? "casque" : "sans casque")}) : {Texts.Count} exercices, règles de {rules.Name}");
    }

    public override void _ExitTree()
    {
        Ball.Released -= OnReleased;
        HandThrower.HomeAssist = false;
    }

    // ------------------------------------------------------------------ construction

    void BuildWorld()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial { SkyTopColor = new Color("2b4f86"), SkyHorizonColor = new Color("9cc3e6"), GroundBottomColor = new Color("1b2540"), GroundHorizonColor = new Color("6d7f99") } },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky, AmbientLightEnergy = 0.8f,
        };
        AddChild(new WorldEnvironment { Name = "Ambiance", Environment = env });
        AddChild(new DirectionalLight3D { Name = "Soleil", RotationDegrees = new Vector3(-55, 30, 0), LightEnergy = 1.1f, ShadowEnabled = !XrActive });

        var floor = new StaticBody3D { Name = "Sol" };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(40, 0.2f, 40) }, Position = new Vector3(0, -0.1f, 0) });
        floor.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(40, 40) }, MaterialOverride = Visual.Materials.Grid(Visual.Palette.Floor, new Color("5c6684")) });
        AddChild(floor);

        // Plateau du joueur : monte avec le lift, porte les socles et le rond où rester.
        deck = new Node3D { Name = "Plateau" };
        AddChild(deck);
        var slab = new MeshInstance3D { Name = "Dalle", Mesh = new CylinderMesh { TopRadius = 0.9f, BottomRadius = 0.9f, Height = 0.04f, RadialSegments = 40 }, MaterialOverride = Visual.Materials.Flat(new Color("2b3658")), Position = new Vector3(0, 0.02f, 0) };
        deck.AddChild(slab);
        padMark = new MeshInstance3D { Name = "Rond", Mesh = new TorusMesh { InnerRadius = 0.56f, OuterRadius = 0.6f, Rings = 48, RingSegments = 4 }, MaterialOverride = Unshaded(Visual.Palette.Beacon), Position = new Vector3(0, 0.045f, 0), Scale = new Vector3(1, 0.2f, 1) };
        deck.AddChild(padMark);
        foreach (var h in homes)
        {
            deck.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.07f, Height = h.Y - 0.12f }, MaterialOverride = Visual.Materials.Flat(new Color("1b2540")), Position = new Vector3(h.X, (h.Y - 0.12f) / 2, h.Z) });
            deck.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.09f, OuterRadius = 0.11f }, MaterialOverride = Unshaded(Visual.Palette.Beacon), Position = new Vector3(h.X, h.Y - 0.13f, h.Z) });
        }

        Target = new SandboxTarget { Name = "Cible", PlayerId = PlayerId, Position = new Vector3(0, 1.3f, -7f) };
        AddChild(Target);
        Target.Hit += (ball, offset) => OnTargetHit(ball, offset, false);
        FloorTarget = new SandboxTarget { Name = "CibleAuSol", PlayerId = PlayerId, OnFloor = true, Position = new Vector3(0, 0.01f, -6.5f) };
        AddChild(FloorTarget);
        FloorTarget.Hit += (ball, offset) => OnTargetHit(ball, offset, true);

        pillar = Solid("Pilier", new CylinderShape3D { Radius = 0.25f, Height = 3f }, new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.25f, Height = 3f }, new Vector3(0, 1.5f, -2.5f));
        // Mur de 1,2 m : la cloche doit passer au-dessus.
        wall = Solid("Mur", new BoxShape3D { Size = new Vector3(4f, 1.2f, 0.2f) }, new BoxMesh { Size = new Vector3(4f, 1.2f, 0.2f) }, new Vector3(0, 0.6f, -3.2f));
        // Mur translucide : on voit l'anneau derrière (sinon le mur le cache jusqu'à 7 m).
        wall.GetChild<MeshInstance3D>(1).MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.29f, 0.42f, 0.45f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        // Balise au-dessus de l'anneau : on vise ce point haut, la balle retombe dedans (décor seul, sans collision).
        FloorTarget.AddChild(new MeshInstance3D { Name = "Balise", Mesh = new CylinderMesh { TopRadius = 0.015f, BottomRadius = 0.015f, Height = 2.4f, RadialSegments = 6 }, MaterialOverride = Unshaded(new Color("ffd23f")), Position = new Vector3(0, 1.2f, 0) });
        FloorTarget.AddChild(new MeshInstance3D { Name = "Sommet", Mesh = new TorusMesh { InnerRadius = 0.16f, OuterRadius = 0.22f, Rings = 24, RingSegments = 6 }, MaterialOverride = Unshaded(new Color("ffd23f")), Position = new Vector3(0, 2.4f, 0), RotationDegrees = new Vector3(90, 0, 0) });

        Pitcher = new SandboxPitcher { Name = "Lanceur", Position = new Vector3(0, 1.3f, -7f) };
        AddChild(Pitcher);
        Pitcher.Pitched += OnPitched;
    }

    Node3D Solid(string name, Shape3D shape, Mesh mesh, Vector3 at)
    {
        var body = new StaticBody3D { Name = name, Position = at };
        body.AddChild(new CollisionShape3D { Shape = shape });
        body.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = Visual.Materials.Flat(new Color("3d4a6b")) });
        AddChild(body);
        return body;
    }

    /// <summary>Aide propre au bac à sable au-dessus d'une manette (menu visé, consigne de l'exercice) ; null : aide générique.</summary>
    string? SandboxHint(HandThrower hand)
    {
        if (Menu != null && Menu.Hovering(hand)) return "Gâchette (index) : choisir";
        if (hand.HeldBall != null) return Current == Exercise.Effet ? "Lance en tournant le poignet\nd'un coup sec (frisbee)" : Current == Exercise.Cloche ? "Lance vers le haut,\nbras qui monte franchement" : null;
        return Current switch
        {
            Exercise.Ramasser when EasyGrab => "Grip ou gâchette : prendre\nBalle au loin : vise-la (rayon vert)",
            Exercise.Attraper or Exercise.Palier => "Main ouverte vers la balle,\ngrip juste avant le contact",
            Exercise.Parade => "Main ouverte devant le visage :\nparer",
            Exercise.Lift => "Accroupis-toi 1 s\nsur le rond",
            Exercise.Coeurs => "Cœurs au dos de la main gauche",
            Exercise.Vibrations => "Vise le menu : gâchette pour vibrer",
            _ => null,
        };
    }

    static StandardMaterial3D Unshaded(Color c) => new() { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };

    void BuildPlayer()
    {
        Origin = new XROrigin3D { Name = "XROrigin3D" };
        Head = new XRCamera3D { Name = "XRCamera3D", Position = new Vector3(0, 1.6f, 0) };
        Player = new Hurtbox { Name = "Joueur", PlayerId = PlayerId, Team = 0, Head = Head };
        Left = new HandThrower { Name = "LeftHand", Tracker = "left_hand", Hurtbox = Player, Position = new Vector3(-0.25f, 1.2f, -0.35f) };
        Right = new HandThrower { Name = "RightHand", Tracker = "right_hand", Hurtbox = Player, Position = new Vector3(0.25f, 1.2f, -0.35f) };
        Origin.AddChild(Head);
        // Gants sur la pose « grip » (paume), comme en match (Main.BuildLocalPlayer).
        foreach (var tracker in new[] { "left_hand", "right_hand" })
        {
            bool isLeft = tracker == "left_hand";
            var grip = new Xr.GripGlove { Name = isLeft ? "LeftGlove" : "RightGlove", Tracker = tracker, Position = isLeft ? Left.Position : Right.Position };
            var glove = Visual.Avatar.Glove();
            glove.Name = "Glove";
            if (isLeft) glove.Scale = new Vector3(-1, 1, 1);
            glove.RotationDegrees = new Vector3(Main.GlovePitchDegrees, 0, isLeft ? Main.GloveRollDegrees : -Main.GloveRollDegrees);
            grip.AddChild(glove);
            Origin.AddChild(grip);
            if (isLeft) { Left.PalmNode = grip; LeftPalm = grip; } else { Right.PalmNode = grip; RightPalm = grip; }
        }
        Origin.AddChild(Left);
        Origin.AddChild(Right);
        // Aides sur les manettes (retour de jules au casque : on ne comprend pas quels boutons font quoi), comme dans l'essai maison.
        (leftHint, rightHint) = Xr.ControllerHints.Attach(Left, Right, 0, SandboxHint);
        Origin.AddChild(Player);
        if (XrActive) Origin.AddChild(new Xr.HomeTestRecenter { Name = "Recentrage" });
        deck.AddChild(Origin);
        Head.Current = true;

        Left.Thrown += OnThrown;
        Right.Thrown += OnThrown;
        Left.Caught += OnCaught;
        Right.Caught += OnCaught;
        Left.Parried += () => OnParried(0);
        Right.Parried += () => OnParried(1);
        Right.MissLocked += () => Note($"Attrape ratée : main bloquée {KcRules.Def.VrMissedCatchLockSeconds.ToString("0.##", Fr)} s");
        Left.GripRefused += () => Note("Grip refusé : main encore bloquée après une attrape ratée");
        Right.GripRefused += () => Note("Grip refusé : main encore bloquée après une attrape ratée");

        // Cœurs au dos de la main gauche, comme en match (Main.AddKnockoutFeedback).
        if (LeftPalm.GetNodeOrNull<Node3D>("Glove") is { } leftGlove)
        {
            var hearts = Visual.HeartsDisplay.Create(() => Lives, 2, Visual.Palette.Team(0), 0.0007f, false);
            hearts.Name = "Coeurs";
            hearts.Position = new Vector3(0, 0.14f, 0.04f);
            hearts.RotationDegrees = new Vector3(-90, 0, 0);
            if (leftGlove.Scale.X < 0f) hearts.Scale = new Vector3(-1, 1, 1);
            leftGlove.AddChild(hearts);
        }

        // Fondu du lift : voile noir devant les yeux (Main.MakeFade).
        var veil = new MeshInstance3D
        {
            Name = "Voile", Mesh = new QuadMesh { Size = new Vector2(4, 4) }, Position = new Vector3(0, 0, -0.25f), Visible = false,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0, 0, 0, 0), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = true, RenderPriority = 100 },
        };
        Head.AddChild(veil);
        fade = a => { veil.Visible = a > 0.001f; ((StandardMaterial3D)veil.MaterialOverride!).AlbedoColor = new Color(0, 0, 0, a); };
    }

    void BuildBoard()
    {
        // Tableau des mesures à droite, tourné vers le joueur.
        // À 30° à droite (et le menu à 30° à gauche) : lisible d'un petit tour de tête, hors de l'axe de la cible et du lanceur.
        var board = new Node3D { Name = "Tableau", Position = new Vector3(0.75f, 1.35f, -1.25f) };
        deck.AddChild(board);
        board.Rotation = new Vector3(0, Mathf.Atan2(-board.Position.X, -board.Position.Z), 0);   // face (+Z) tournée vers le joueur
        board.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(1.0f, BoardTop - BoardBottom + 0.02f) }, MaterialOverride = Unshaded(new Color("141821")) });
        titleLabel = BoardText(48, new Color("ff6414"));
        tipLabel = BoardText(34, new Color("c9d2e3"));
        liveLabel = BoardText(36, Colors.White);
        logLabel = BoardText(32, new Color("dfe6f2"));
        foreach (var l in new[] { titleLabel, tipLabel, liveLabel, logLabel }) board.AddChild(l);

        // Verdict en grand, face au joueur, un peu au-dessus du regard : le résultat du dernier geste se lit sans tourner la tête.
        verdictLabel = new Label3D
        {
            Name = "Verdict", FontSize = 64, PixelSize = 0.0017f, Font = UI.UiKit.Font, Modulate = Colors.White, OutlineSize = 12,
            OutlineModulate = new Color("141821"), Width = 760, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Position = new Vector3(0, 2.0f, -1.9f), Visible = false, Billboard = BaseMaterial3D.BillboardModeEnum.FixedY,
        };
        deck.AddChild(verdictLabel);
    }

    const int BoardWidthPx = 860;
    const float BoardPixel = 0.0011f;

    static Label3D BoardText(int size, Color color) => new()
    {
        FontSize = size, PixelSize = BoardPixel, Position = new Vector3(-0.47f, 0, 0.003f), Modulate = color, OutlineSize = 0, Font = UI.UiKit.Font,
        AutowrapMode = TextServer.AutowrapMode.WordSmart, Width = BoardWidthPx, HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
    };

    /// <summary>Hauteur (m) d'un texte du tableau une fois coupé à la largeur du tableau.</summary>
    static float TextHeight(Label3D l)
    {
        if (l.Text.Length == 0) return 0f;
        var font = l.Font ?? ThemeDB.FallbackFont;
        return font.GetMultilineStringSize(l.Text, HorizontalAlignment.Left, BoardWidthPx, l.FontSize).Y * BoardPixel;
    }

    /// <summary>Empile titre, consigne, mesures et journal sans chevauchement ; le journal perd ses lignes les plus anciennes s'il déborde.</summary>
    void LayoutBoard(List<string> logLines)
    {
        float y = BoardTop;
        foreach (var l in new[] { titleLabel, tipLabel, liveLabel })
        {
            l.Position = new Vector3(l.Position.X, y, l.Position.Z);
            y -= TextHeight(l) + 0.025f;
        }
        logLabel.Position = new Vector3(logLabel.Position.X, y, logLabel.Position.Z);
        while (logLines.Count > 0)
        {
            logLabel.Text = string.Join("\n", logLines);
            if (y - TextHeight(logLabel) >= BoardBottom) break;
            logLines.RemoveAt(logLines.Count - 1);
        }
        if (logLines.Count == 0) logLabel.Text = "";
    }

    void BuildMenu()
    {
        Menu = new SandboxMenu { Name = "Menu", Position = new Vector3(-0.75f, 1.3f, -1.25f) };
        Menu.Rotation = new Vector3(0, Mathf.Atan2(-Menu.Position.X, -Menu.Position.Z), 0);   // face (+Z) tournée vers le joueur
        Menu.Pointers.Add(Left);
        Menu.Pointers.Add(Right);
        // Gâchette sur le menu : elle choisit, elle ne prend pas la balle du socle juste sous la main.
        Left.TriggerGrabBlocked = () => Menu.Hovering(Left);
        Right.TriggerGrabBlocked = () => Menu.Hovering(Right);
        deck.AddChild(Menu);
        var items = new List<SandboxMenu.Item>();
        foreach (Exercise e in Enum.GetValues(typeof(Exercise)))
        {
            var ex = e;
            items.Add(new SandboxMenu.Item(() => $"{(int)ex + 1}. {Texts[ex].Title}{(done.Contains(ex) ? "  OK" : "")}", () => Select(ex), () => Current == ex));
        }
        Menu.SetExercises(items);
    }

    void AddFeedback()
    {
        var hands = new[] { Left, Right };
        Action<int, float, float> haptic = (hand, a, d) => { foreach (var h in hands) if (hand < 0 || (hand == 0) == (h == Left)) Buzz(h, a, d); };
        AddChild(new Visual.Feedback { Name = "Feedback", Local = Player, Lives = id => id == PlayerId ? Lives : 0, MaxLives = 2, GrayWhenKo = false, Haptic = haptic });
        AddChild(new Visual.ThreatIndicator { Name = "Alerte", Local = Player, Haptic = (a, d) => { foreach (var h in hands) Buzz(h, a, d); } });
        if (XrActive) Visual.VrVignette.Attach(Head);
    }

    // ------------------------------------------------------------------ exercices

    /// <summary>Passe à un exercice : décor, lanceur, socles et boutons d'action.</summary>
    public void Select(Exercise e)
    {
        Current = e;
        EasyGrab = easyBy[e];
        Pitcher.Cancel();
        bool throwing = e is Exercise.Lancer or Exercise.Effet or Exercise.Cloche or Exercise.Lift or Exercise.Palier;
        bool pitching = e is Exercise.Attraper or Exercise.Parade or Exercise.Palier or Exercise.Coeurs;
        Target.Visible = e is Exercise.Lancer or Exercise.Effet or Exercise.Lift or Exercise.Palier;
        Target.Position = e == Exercise.Palier ? new Vector3(1.2f, 1.3f, -7f) : new Vector3(0, 1.3f, -7f);
        FloorTarget.Visible = e == Exercise.Cloche;
        Show(pillar, e == Exercise.Effet);
        Show(wall, e == Exercise.Cloche);
        Pitcher.Visible = pitching;
        Pitcher.Pass = e == Exercise.Palier;
        Pitcher.Charge = 0;
        Pitcher.Auto = e != Exercise.Palier;
        Pitcher.Speed = e == Exercise.Palier ? 8f : PitchSpeeds[speedIndex];
        Pitcher.Position = e == Exercise.Palier ? new Vector3(-1.2f, 1.3f, -6.5f) : new Vector3(0, 1.3f, -7f);
        Pitcher.LookAt(new Vector3(0, 1.3f, 0), Vector3.Up);
        Pitcher.Rotate(Vector3.Up, Mathf.Pi);   // le canon (+Z du lanceur) face au joueur
        aimIndex = e == Exercise.Parade ? 3 : e == Exercise.Coeurs ? 0 : aimIndex == 3 ? 0 : aimIndex;
        Pitcher.AimPoint = AimPoint;
        Player.Eliminated = false;
        Lives = 2;
        koUntil = -1;
        if (Lift != null && e != Exercise.Lift) DropLift();
        if (e == Exercise.Lift && Lift == null) MakeLift();
        padMark.Visible = true;
        // Socles : une balle par main dans les exercices de lancer ; mains vides pour attraper et parer. Les balles en vol reviennent tout de suite,
        // une balle tenue disparaît (sa place en reçoit une neuve) : on commence chaque exercice mains vides.
        foreach (var h in new[] { Left, Right })
            if (h.HeldBall is Ball held) { flights.Remove(held); passes.Remove(held); for (int i = 0; i < docked.Length; i++) if (docked[i] == held) docked[i] = null; held.QueueFree(); }
        ClearFlights();
        for (int i = 0; i < docked.Length; i++)
        {
            bool want = i < 2 ? throwing && e != Exercise.Palier : e == Exercise.Ramasser;
            if (want && docked[i] == null && !HasFlyingPedestal(i)) Dock(i, null);
            if (!want && docked[i] is Ball b) { docked[i] = null; b.QueueFree(); }
        }
        titleLabel.Text = $"{(int)e + 1}. {Texts[e].Title.ToUpperInvariant()}";
        tipLabel.Text = Texts[e].Tip;
        Menu.SetActions(Texts[e].Title, Actions(e));
        ResetCounts();   // compteurs propres à l'exercice
        lastThrow = null;
        lastTargetResult = "";
        log.Clear();
        Note($"Exercice : {Texts[e].Title}");
        nextReadout = 0;
    }

    static void Show(Node3D n, bool on)
    {
        n.Visible = on;
        if (n is CollisionObject3D c) { c.CollisionLayer = on ? 1u : 0u; c.CollisionMask = on ? 1u : 0u; }
    }

    static readonly string[] AimNames = { "poitrine", "main droite", "main gauche", "visage" };

    /// <summary>Point visé par le lanceur : poitrine, une main ou le visage (parade).</summary>
    Vector3 AimPoint() => aimIndex switch
    {
        1 => RightPalm.GlobalPosition,
        2 => LeftPalm.GlobalPosition,
        3 => Head.GlobalPosition + new Vector3(0, -0.12f, 0),
        _ => Head.GlobalPosition + new Vector3(0, -0.4f, 0),
    };

    List<SandboxMenu.Item> Actions(Exercise e)
    {
        var list = new List<SandboxMenu.Item>();
        SandboxMenu.Item Speed() => new(() => $"Vitesse : {Pitcher.Speed:0} m/s", () => { speedIndex = (speedIndex + 1) % PitchSpeeds.Length; Pitcher.Speed = PitchSpeeds[speedIndex]; });
        SandboxMenu.Item Auto() => new(() => Pitcher.Auto ? "Tirs : toutes les 3,5 s" : "Tirs : à la demande", () => Pitcher.Auto = !Pitcher.Auto);
        SandboxMenu.Item Now() => new(() => "Lancer maintenant", Pitcher.FireSoon);
        SandboxMenu.Item Recall() => new(() => "Rappeler les balles", RecallBalls);
        SandboxMenu.Item Reset() => new(() => "Remettre à zéro", ResetCounters);
        SandboxMenu.Item Hints() => new(() => hints ? "Aides des manettes : oui" : "Aides des manettes : non", () => { hints = !hints; leftHint.Visible = rightHint.Visible = hints; });
        SandboxMenu.Item Grab() => new(() => EasyGrab ? "Prise : facile" : "Prise : du match", () =>
        {
            EasyGrab = easyBy[Current] = !EasyGrab;
            Note(EasyGrab ? "Prise facile : gâchette = grip, balle lente prise main fermée, balle visée tirée à la main" : "Prise du match : grip seul, au bon moment");
        });
        switch (e)
        {
            case Exercise.Ramasser:
                list.Add(Grab());
                list.Add(Hints());
                list.Add(Recall());
                list.Add(Reset());
                break;
            case Exercise.Lancer:
            case Exercise.Effet:
            case Exercise.Cloche:
                list.Add(Recall());
                list.Add(Grab());
                list.Add(Reset());
                break;
            case Exercise.Attraper:
                list.Add(Speed());
                list.Add(new(() => $"Viser : {AimNames[aimIndex]}", () => aimIndex = (aimIndex + 1) % 3));
                list.Add(Auto());
                list.Add(Now());
                list.Add(Grab());
                list.Add(Hints());
                list.Add(Reset());
                break;
            case Exercise.Parade:
                list.Add(Speed());
                list.Add(Auto());
                list.Add(Now());
                list.Add(Grab());
                list.Add(Hints());
                list.Add(Reset());
                break;
            case Exercise.Palier:
                list.Add(new(() => "Passe alliée", () => { Pitcher.Pass = true; Pitcher.Speed = 8f; Pitcher.FireSoon(); }));
                list.Add(new(() => "Tir adverse palier 0", () => { Pitcher.Pass = false; Pitcher.Charge = 0; Pitcher.Speed = PitchSpeeds[speedIndex]; Pitcher.FireSoon(); }));
                list.Add(new(() => "Tir adverse palier 1", () => { Pitcher.Pass = false; Pitcher.Charge = 1; Pitcher.Speed = PitchSpeeds[speedIndex]; Pitcher.FireSoon(); }));
                list.Add(new(() => $"Vitesse des tirs : {PitchSpeeds[speedIndex]:0} m/s", () => speedIndex = (speedIndex + 1) % PitchSpeeds.Length));
                list.Add(Recall());
                list.Add(Hints());
                list.Add(Grab());
                break;
            case Exercise.Lift:
                list.Add(new(() => "Redescendre", () => { DropLift(); MakeLift(); }));
                list.Add(Recall());
                break;
            case Exercise.Coeurs:
                list.Add(Auto());
                list.Add(Now());
                list.Add(new(() => "Rendre les cœurs", () => { Lives = 2; Player.Eliminated = false; koUntil = -1; }));
                break;
            case Exercise.Vibrations:
                list.Add(new(() => vibrationHand switch { 0 => "Main : gauche", 1 => "Main : droite", _ => "Main : les deux" }, () => vibrationHand = vibrationHand == 1 ? -1 : vibrationHand + 1));
                foreach (var (name, play) in Patterns()) { var p = play; var n = name; list.Add(new(() => n, () => { patternsPlayed++; Note($"Vibration : {n}"); p(); })); }
                break;
        }
        return list;
    }

    /// <summary>Les vibrations du match, aux mêmes forces et durées (Feedback, ThreatIndicator, HandThrower, Main.WarnEdgeVr).</summary>
    List<(string, Action)> Patterns()
    {
        void Hands(float a, float d, bool safety = false)
        {
            foreach (var h in new[] { Left, Right }) if (vibrationHand < 0 || (vibrationHand == 0) == (h == Left)) Buzz(h, a, d, safety);
        }
        void Later(double s, Action a) => GetTree().CreateTimer(s).Timeout += a;
        return new List<(string, Action)>
        {
            ("Prise", () => Hands(0.45f, 0.05f)),
            ("Prise d'un tir adverse", () => { Hands(1f, 0.09f); Later(0.12, () => Hands(0.55f, 0.05f)); }),
            ("Lancer", () => Hands(0.35f, 0.05f)),
            ("Touché", () => Hands(1f, 0.14f)),
            ("KO", () => Hands(1f, 0.35f)),
            ("Alerte de tir", () => { for (int i = 0; i < 6; i++) { float a = Mathf.Lerp(0.25f, 1f, i / 5f); Later(i * 0.1, () => Hands(a, 0.08f)); } }),
            ("Attrape ratée", () => Hands(0.45f, 0.12f)),
            ("Bord de zone", () => { for (int i = 0; i < 4; i++) { float a = Mathf.Lerp(0.25f, 0.6f, i / 3f); Later(i * Mathf.Lerp(0.6f, 0.3f, i / 3f), () => Hands(a, 0.25f, true)); } }),
        };
    }

    void Buzz(HandThrower hand, float amplitude, float seconds, bool safety = false)
    {
        if (amplitude > 0f) HapticRequests++;
        hand.Pulse(amplitude, seconds, safety);
    }

    void ResetCounts()
    {
        throwsCount = targetHits = catches = perfects = misses = parries = hits = 0;
        curveHits = floorHits = hostileCatches = chargedHits = highThrows = kos = patternsPlayed = pulls = 0;
    }

    void ResetCounters()
    {
        ResetCounts();
        lastThrow = null;
        lastTargetResult = "";
        log.Clear();
        Note("Compteurs remis à zéro");
    }

    // ------------------------------------------------------------------ balles

    bool HasFlyingPedestal(int slot)
    {
        foreach (var (b, f) in flights) if (f.Pedestal && f.Slot == slot && IsInstanceValid(b)) return true;
        return false;
    }

    /// <summary>Pose une balle neutre sur le socle <paramref name="slot"/> (neuve si <paramref name="ball"/> est null).</summary>
    void Dock(int slot, Ball? ball)
    {
        if (ball == null)
        {
            ball = Ball.Create();
            ball.Name = $"BalleSocle{slot}";
            GetTree().CurrentScene.AddChild(ball);
        }
        if (ball.OwnerTeam >= 0) ball.Spent();
        ball.LinearVelocity = Vector3.Zero;
        ball.AngularVelocity = Vector3.Zero;
        bool floor = slot >= 2;
        // Socle : la balle flotte, immobile ; au sol : vraie balle posée, qui roule si on la bouscule.
        ball.FreezeMode = RigidBody3D.FreezeModeEnum.Kinematic;
        ball.Freeze = !floor;
        ball.GlobalPosition = SpotPosition(slot);
        docked[slot] = ball;
        flights.Remove(ball);
    }

    /// <summary>Place d'une balle : socle (repère du plateau, suit le lift) ou sol.</summary>
    Vector3 SpotPosition(int slot) => slot < 2 ? deck.ToGlobal(homes[slot]) : FloorSpots[slot - 2];

    void RecallBalls()
    {
        ClearFlights();
        Note("Balles rappelées");
    }

    /// <summary>Balles libres : celles des socles y retournent, celles du lanceur disparaissent (une balle tenue reste en main).</summary>
    void ClearFlights()
    {
        foreach (var b in new List<Ball>(flights.Keys))
        {
            if (!IsInstanceValid(b) || b.IsHeld) continue;
            var f = flights[b];
            if (f.Pedestal) Dock(f.Slot, b); else { flights.Remove(b); passes.Remove(b); b.QueueFree(); }
        }
    }

    void OnPitched(Ball ball)
    {
        flights[ball] = new Flight { Since = clock, Pedestal = false };
        if (!ball.IsPass && Current == Exercise.Attraper) passes[ball] = new Pass();
        // Pas plus de 4 balles du lanceur en jeu : la plus ancienne libre disparaît.
        int count = 0;
        Ball? oldest = null;
        double oldestAt = double.MaxValue;
        foreach (var (b, f) in flights)
        {
            if (f.Pedestal || !IsInstanceValid(b)) continue;
            count++;
            if (!b.IsHeld && f.Since < oldestAt) { oldest = b; oldestAt = f.Since; }
        }
        if (count > 4 && oldest != null) { flights.Remove(oldest); passes.Remove(oldest); oldest.QueueFree(); }
    }

    void OnReleased(Ball ball)
    {
        if (ball.OwnerPlayerId != PlayerId) return;
        if (Current == Exercise.Cloche && ball.ThrowMode == Ball.ModeLob) lobBall = ball;
        // Lift : une balle lancée d'en haut gagne un palier, comme en match (MatchController.OnBallReleased).
        if (Lift != null && Lift.IsHigh && ball.LinearVelocity.Length() > 1.5f)
        {
            int to = KcRules.ChargeAfterLift(ball.Charge);
            if (to > ball.Charge) { while (ball.Charge < to) ball.AddCharge(); highThrows++; Note($"Lancée d'en haut : palier {ball.Charge}"); }
        }
        var flat = new Vector2(ball.LinearVelocity.X, ball.LinearVelocity.Z).Length();
        lastFlightAngle = Mathf.RadToDeg(Mathf.Atan2(ball.LinearVelocity.Y, flat));
        for (int i = 0; i < docked.Length; i++)
            if (docked[i] == ball) { docked[i] = null; flights[ball] = new Flight { Since = clock, Pedestal = true, Slot = i }; return; }
        if (flights.TryGetValue(ball, out var f)) f.Since = clock;
        else flights[ball] = new Flight { Since = clock, Pedestal = false };
    }

    /// <summary>Balles qui reviennent : au socle si elles en viennent, sinon retirées, dès qu'elles s'arrêtent, tombent ou volent trop longtemps.</summary>
    void UpdateBalls()
    {
        for (int i = 0; i < docked.Length; i++)
        {
            if (docked[i] is not Ball b) continue;
            if (!IsInstanceValid(b)) { docked[i] = null; continue; }
            if (b.IsHeld || HandThrower.HomeAssist && b.Freeze && i >= 2) { docked[i] = null; flights[b] = new Flight { Since = clock, Pedestal = true, Slot = i }; continue; }
            if (i < 2 && !(Left.Pulling || Right.Pulling)) b.GlobalPosition = deck.ToGlobal(homes[i]);   // suit le plateau du lift
        }
        foreach (var b in new List<Ball>(flights.Keys))
        {
            var f = flights[b];
            if (!IsInstanceValid(b)) { flights.Remove(b); passes.Remove(b); continue; }
            if (b.IsHeld) { f.Since = clock; continue; }
            // Une balle de socle qui ralentit loin du joueur rentre tout de suite : pas de rayon vert vers une balle qui traîne au pied de la cible.
            bool parked = f.Pedestal && clock - f.Since > 0.3 && b.LinearVelocity.Length() < 1.5f && b.GlobalPosition.DistanceTo(Head.GlobalPosition) > 2.5f;
            bool done = parked || b.RestTime > 0.8 || b.GlobalPosition.Y < -2f || clock - f.Since > 6.0 || b.GlobalPosition.Length() > 30f;
            if (!done) continue;
            if (f.Pedestal) Dock(f.Slot, b);
            else { flights.Remove(b); passes.Remove(b); b.QueueFree(); }
        }
    }

    // ------------------------------------------------------------------ événements du jeu

    void OnThrown(ThrowReading r)
    {
        throwsCount++;
        lastThrow = r;
        lastTargetResult = "en vol…";
        float speed = r.Velocity.Length();
        if (speed < 1.5f) { lastTargetResult = "balle lâchée sans élan"; Note("Balle lâchée sans élan (geste < 1,1 m/s)"); Verdict("Lâchée sans élan : lance plus fort", Bad); return; }
        Note($"Lancer {HandName(r.Hand)} : main {F(r.HandVelocity.Length())} m/s, balle {F(speed)} m/s, {GestureName(r)}");
        Verdict($"{Cap(GestureName(r))} · {F(speed)} m/s", Colors.White);
    }

    void OnTargetHit(Ball ball, float offset, bool floor)
    {
        targetHits++;
        if (floor && ball.ThrowMode == Ball.ModeLob) floorHits++;   // l'objectif de Cloche ne compte qu'une vraie cloche
        if (lastThrow is ThrowReading t && t.Curve) curveHits++;
        if (ball.Charge > 0) chargedHits++;
        lastTargetResult = $"touchée à {offset * 100f:0} cm du centre";
        Verdict($"Cible touchée ! ({offset * 100f:0} cm du centre)", Good);
        Note($"Cible {(floor ? "au sol " : "")}touchée à {offset * 100f:0} cm du centre");
    }

    void OnCaught(CatchReading r)
    {
        catches++;
        if (r.Perfect) perfects++;
        if (r.Hostile) hostileCatches++;
        foreach (var (b, p) in passes) if (IsInstanceValid(b) && b.IsHeld) p.Done = true;
        string what = r.Hostile ? (r.Perfect ? "ATTRAPE PARFAITE" : "attrape") : "prise";
        string lead = r.Hostile || Current == Exercise.Palier ? $", grip fermé {r.GripLead * 1000:0} ms avant (fenêtre {r.Window * 1000:0} ms, parfaite ≤ {Assist.PerfectWindowSeconds * 1000:0} ms)" : "";
        Note($"{Cap(what)} {HandName(r.Hand)}{lead}, palier {r.Charge}");
        bool pulled = pullSeen[r.Hand];
        pullSeen[r.Hand] = false;
        if (pulled) pulls++;
        // Une prise sur socle dans les exercices de lancer n'efface pas le résultat du lancer précédent.
        bool quiet = !r.Hostile && r.Charge == 0 && Current is Exercise.Lancer or Exercise.Effet or Exercise.Cloche or Exercise.Lift;
        if (!quiet) Verdict(r.Hostile ? (r.Perfect ? $"ATTRAPE PARFAITE ! palier {r.Charge}" : $"Attrapée ({r.GripLead * 1000:0} ms avant)") : r.Charge > 0 ? $"Prise : palier {r.Charge}" : pulled ? "Prise au rayon !" : "Prise !", Good);
    }

    void OnParried(int hand)
    {
        parries++;
        Note($"Parade {HandName(hand)} : balle déviée");
        Verdict("Parée !", Good);
    }

    void OnHit(int playerId, int shooterId, int charge, float distance)
    {
        hits++;
        if (Current == Exercise.Coeurs)
        {
            Lives = Math.Max(0, Lives - KcRules.Damage(charge));
            if (Lives == 0) { Player.Eliminated = true; kos++; koUntil = clock + KoSeconds; Note("KO ! Les cœurs reviennent dans 3 s"); Verdict("KO ! Cœurs rendus dans 3 s", Bad); }
            else { Note($"Touché : {Lives} cœur{(Lives > 1 ? "s" : "")}"); Verdict($"Touché : {Lives} cœur{(Lives > 1 ? "s" : "")}", Bad); }
            return;   // Feedback vibre et voile l'écran d'après les cœurs perdus
        }
        foreach (var h in new[] { Left, Right }) Buzz(h, 1f, 0.14f);
        Note("Touché (balle pas attrapée)");
        Verdict("Touché !", Bad);
    }

    /// <summary>Attrape manquée : main la plus proche au passage de la balle et moment du grip, pour comprendre ce qui a raté.</summary>
    void WatchPasses()
    {
        foreach (var (b, p) in passes)
        {
            if (p.Done || !IsInstanceValid(b)) continue;
            if (b.IsHeld) { p.Done = true; continue; }
            var palms = new[] { LeftPalm.GlobalPosition, RightPalm.GlobalPosition };
            for (int i = 0; i < 2; i++)
            {
                float d = palms[i].DistanceTo(b.GlobalPosition);
                if (d < p.MinDistance) { p.MinDistance = d; p.At = Now; p.Hand = i; }
            }
            if (p.Hand < 0 || Now - p.At < 0.35) continue;   // on attend aussi un grip un peu tardif
            p.Done = true;
            misses++;
            var hand = p.Hand == 0 ? Left : Right;
            // Dernier appui, même refusé par le blocage d'une attrape ratée : c'est ce que le joueur a fait.
            double press = hand.LastGripAttemptTime;
            bool refused = press > hand.LastGripPressTime + 1e-6;
            string grip, why;
            if (press > p.At && press - p.At < 0.6) { grip = $"grip fermé {(press - p.At) * 1000:0} ms après le passage (trop tard)"; why = "grip trop tard"; }
            else if (press <= p.At && p.At - press < 2.0)
            {
                bool early = p.At - press > GripWindow;
                grip = early ? $"grip fermé {(p.At - press) * 1000:0} ms avant (trop tôt : fenêtre {GripWindow * 1000:0} ms)" : $"grip fermé {(p.At - press) * 1000:0} ms avant (à temps)";
                why = early ? $"grip trop tôt ({(p.At - press) * 1000:0} ms)" : "";
            }
            else { grip = "grip pas fermé"; why = "grip pas fermé"; }
            if (refused) { grip += ", refusé : main bloquée par une attrape ratée"; why = "main encore bloquée"; }
            string reach = p.MinDistance <= Assist.CatchRadius ? "à portée" : p.MinDistance <= Assist.MagnetRadius ? "dans l'aimant" : "trop loin";
            if (reach == "trop loin") why = $"main trop loin ({p.MinDistance * 100f:0} cm)";
            Note($"Manquée : {HandName(p.Hand)} à {p.MinDistance * 100f:0} cm ({reach}, prise ≤ {Assist.CatchRadius * 100f:0} cm, aimant ≤ {Assist.MagnetRadius * 100f:0} cm), {grip}");
            Verdict(why.Length > 0 ? $"Manquée : {why}" : "Manquée", Bad);
        }
    }

    /// <summary>Cloche ratée : où la balle est retombée par rapport à l'anneau (trop court, trop long, à côté).</summary>
    void WatchLob()
    {
        if (lobBall == null) return;
        if (!IsInstanceValid(lobBall) || lobBall.IsHeld || Current != Exercise.Cloche) { lobBall = null; return; }
        var p = lobBall.GlobalPosition;
        if (p.Y > 0.35f || lobBall.LinearVelocity.Y > 0f) return;
        lobBall = null;
        var ring = FloorTarget.GlobalPosition;
        var flat = new Vector2(p.X - ring.X, p.Z - ring.Z);
        if (flat.Length() <= FloorTarget.Size + 0.1f) return;   // dans l'anneau : la cible annonce la touche
        var head = Head.GlobalPosition;
        var toRing = new Vector2(ring.X - head.X, ring.Z - head.Z).Normalized();
        float along = flat.Dot(toRing);
        float side = flat.Dot(new Vector2(-toRing.Y, toRing.X));
        string where = Mathf.Abs(along) >= Mathf.Abs(side) ? $"{F(Mathf.Abs(along))} m trop {(along < 0 ? "court" : "long")}" : $"{F(Mathf.Abs(side))} m à {(side > 0 ? "droite" : "gauche")}";
        Note($"Cloche tombée {where} de l'anneau");
        Verdict($"Cloche : {where}", Bad);
    }

    // ------------------------------------------------------------------ lift

    void MakeLift()
    {
        var def = new LiftDef { Pad = new LiftPadDef { X = 0, Z = 0, Radius = 0.6f }, LevelElevations = new List<float> { 0f, 1.6f }, FadeSeconds = 0.4f, MaxHighSeconds = 6f, CooldownSeconds = LiftCooldown };
        if (rules.Zones.Find(z => z.Lift != null)?.Lift is { } fosse) { def.FadeSeconds = fosse.FadeSeconds; def.MaxHighSeconds = fosse.MaxHighSeconds; def.LevelElevations = new List<float>(fosse.LevelElevations); }
        Lift = new LiftController
        {
            Name = "Lift", Lift = def, Rules = rules.LiftRules,
            HeadPosition = () => Head.GlobalPosition - new Vector3(0, deck.Position.Y, 0),
            HeadHeight = () => Head.Position.Y,
            Locked = () => rules.LiftRules.LockWhenHoldingChargedBall && (Left.HeldBall ?? Right.HeldBall) is { Charge: >= 2 },
            Eliminated = () => Player.Eliminated,
            Apply = e => { deck.Position = new Vector3(0, e, 0); Player.Elevation = e; Note(e > 0 ? $"Lift : en haut ({F(e)} m)" : "Lift : en bas"); },
            Fade = a => fade(a),
        };
        AddChild(Lift);
    }

    void DropLift()
    {
        if (Lift == null) return;
        Lift.QueueFree();
        Lift = null;
        deck.Position = Vector3.Zero;
        Player.Elevation = 0f;
        fade(0f);
    }

    // ------------------------------------------------------------------ boucle

    static double Now => Time.GetTicksMsec() / 1000.0;

    public override void _PhysicsProcess(double delta)
    {
        clock += delta;
        motion[0].Push(Left.GlobalPosition, Left.GlobalRotation.Y, clock);
        motion[1].Push(Right.GlobalPosition, Right.GlobalRotation.Y, clock);
        if (koUntil > 0 && clock >= koUntil) { koUntil = -1; Lives = 2; Player.Eliminated = false; Note("Cœurs rendus"); }
        if (Left.Pulling) pullSeen[0] = true;
        if (Right.Pulling) pullSeen[1] = true;
        WatchLob();
        UpdateBalls();
        WatchPasses();
        if (clock >= nextReadout)
        {
            nextReadout = clock + 0.1;
            CheckGoal();
            Readout = BuildReadout();
            liveLabel.Text = KeepUnits(Readout);
            LayoutBoard(log.GetRange(0, Math.Min(log.Count, 3)).ConvertAll(KeepUnits));
        }
        if (verdictLabel.Visible)
        {
            double left = verdictUntil - clock;
            if (left <= 0) verdictLabel.Visible = false;
            else verdictLabel.Transparency = left < 0.5 ? 1f - (float)(left / 0.5) : 0f;
        }
    }

    /// <summary>Objectif de chaque exercice : (texte, réussites, à atteindre).</summary>
    (string What, int Have, int Need) Goal(Exercise e) => e switch
    {
        Exercise.Ramasser => ("prendre 3 balles, dont une au rayon vert", Math.Min(catches, pulls > 0 ? 3 : 2), 3),
        Exercise.Lancer => ("toucher 3 fois la cible", targetHits, 3),
        Exercise.Effet => ("toucher 2 fois la cible avec effet", curveHits, 2),
        Exercise.Cloche => ("2 cloches dans l'anneau", floorHits, 2),
        Exercise.Attraper => ("attraper 3 tirs", hostileCatches, 3),
        Exercise.Parade => ("parer 3 tirs", parries, 3),
        Exercise.Palier => ("toucher la cible avec une balle chargée", chargedHits, 1),
        Exercise.Lift => ("lancer une fois d'en haut", highThrows, 1),
        Exercise.Coeurs => ("aller jusqu'au KO", kos, 1),
        _ => ("essayer 3 vibrations", patternsPlayed, 3),
    };

    void CheckGoal()
    {
        var (_, have, need) = Goal(Current);
        if (have < need || done.Contains(Current)) return;
        done.Add(Current);
        // Exercice suivant : le premier pas encore réussi après celui-ci.
        Exercise? next = null;
        for (int k = 1; k < Texts.Count && next == null; k++) { var e = (Exercise)(((int)Current + k) % Texts.Count); if (!done.Contains(e)) next = e; }
        string text = next is Exercise n ? $"Réussi ! Suivant : {(int)n + 1}. {Texts[n].Title}" : "Réussi ! Tous les exercices sont faits";
        Note(text);
        Verdict(text, Gold);
    }

    /// <summary>Fenêtre de grip accordée pour un tir de palier 0 : doublée en prise facile (HandThrower, essai maison).</summary>
    float GripWindow => Assist.GripWindowSeconds * (EasyGrab ? 2f : 1f);

    static readonly Color Good = new("5be37d"), Bad = new("ff5a5a"), Gold = new("ffd23f");

    /// <summary>Résultat du dernier geste, en grand devant le joueur pendant 3,5 s.</summary>
    void Verdict(string text, Color color)
    {
        verdictLabel.Text = KeepUnits(text);
        verdictLabel.Modulate = color;
        verdictLabel.Transparency = 0f;
        verdictLabel.Visible = true;
        verdictUntil = clock + 3.5;
    }

    /// <summary>Le texte affiché en grand (essais sans casque).</summary>
    public string VerdictText => verdictLabel.Visible ? verdictLabel.Text : "";

    string BuildReadout()
    {
        var sb = new StringBuilder();
        var (what, have, need) = Goal(Current);
        sb.AppendLine(done.Contains(Current) ? $"Objectif atteint : {what} (OK)" : $"Objectif : {what} ({Math.Min(have, need)}/{need})");
        if (Current is Exercise.Ramasser or Exercise.Attraper or Exercise.Parade or Exercise.Palier)
            sb.AppendLine(EasyGrab ? "Prise facile : grip ou gâchette" : $"Prise du match : grip {Assist.GripWindowSeconds * 1000:0} ms avant le contact");
        switch (Current)
        {
            case Exercise.Ramasser:
                sb.AppendLine($"Main gauche : {PickLine(Left)}");
                sb.AppendLine($"Main droite : {PickLine(Right)}");
                sb.Append($"Balles prises {catches}");
                break;
            case Exercise.Lancer:
            case Exercise.Effet:
            case Exercise.Cloche:
                ThrowLines(sb);
                sb.Append($"Lancers {throwsCount} · cible touchée {targetHits}");
                break;
            case Exercise.Attraper:
                sb.AppendLine($"Lanceur : {Pitcher.Speed:0} m/s vers {AimNames[aimIndex]}");
                sb.AppendLine($"Fenêtre du grip : {GripWindow * 1000:0} ms{(EasyGrab ? " (doublée : prise facile)" : "")} · parfaite ≤ {Assist.PerfectWindowSeconds * 1000:0} ms");
                sb.AppendLine($"Prise ≤ {Assist.CatchRadius * 100:0} cm de la paume, aimant ≤ {Assist.MagnetRadius * 100:0} cm");
                sb.AppendLine(GripLine());
                sb.Append($"Attrapées {catches} (parfaites {perfects}) · manquées {misses}");
                break;
            case Exercise.Parade:
                sb.AppendLine(ParryLine(Left, LeftPalm, 0));
                sb.AppendLine(ParryLine(Right, RightPalm, 1));
                sb.AppendLine($"Garde : main entre {HandThrower.ParryBelowHead * 100:0} cm sous les yeux et {HandThrower.ParryAboveHead * 100:0} cm au-dessus, à {HandThrower.ParryMinReach * 100:0}-{HandThrower.ParryMaxReach * 100:0} cm de la tête");
                sb.Append($"Parades {parries} · touché {hits}");
                break;
            case Exercise.Palier:
                var held = Left.HeldBall ?? Right.HeldBall;
                sb.AppendLine(held != null ? $"Balle en main : palier {held.Charge}" : "Mains vides : attrape la passe");
                sb.AppendLine("Passe alliée attrapée : palier 1 · attrape parfaite d'un tir : +1");
                ThrowLines(sb);
                sb.Append($"Attrapées {catches} (parfaites {perfects}) · cible touchée {targetHits}");
                break;
            case Exercise.Lift:
                if (Lift != null)
                {
                    float headH = Head.Position.Y;
                    float threshold = LiftController.CrouchThreshold(Lift.StandingHeight);
                    var hp = Head.GlobalPosition;
                    bool onPad = new Vector2(hp.X, hp.Z).Length() < 0.6f;
                    sb.AppendLine($"Tête {F(headH)} m · debout retenu {F(Lift.StandingHeight)} m · seuil accroupi {F(threshold)} m");
                    sb.AppendLine($"Sur le rond : {(onPad ? "oui" : "NON")} · accroupi {Bar(Lift.CrouchProgress)} {F(Lift.CrouchProgress * rules.LiftRules.HoldCrouchSeconds)} / {F(rules.LiftRules.HoldCrouchSeconds)} s");
                    sb.AppendLine($"État : {Lift.Phase}{(Lift.HighLeft > 0 ? $", encore {Lift.HighLeft:0} s" : "")}{(Lift.CooldownLeft > 0 ? $", recharge {F(Lift.CooldownLeft)} s" : "")}");
                }
                ThrowLines(sb);
                break;
            case Exercise.Coeurs:
                sb.AppendLine($"Cœurs : {new string('♥', Lives)}{new string('♡', 2 - Lives)}{(Player.Eliminated ? $" · KO, retour dans {F(Math.Max(0, koUntil - clock))} s" : "")}");
                sb.AppendLine("Regarde le dos de ta main gauche : les mêmes cœurs y sont affichés.");
                sb.Append($"Touché {hits} fois");
                break;
            case Exercise.Vibrations:
                sb.AppendLine($"Force réglée : opérateur EVA {UI.EvaSettings.Haptics * 100:0} % × joueur {UI.GameSettings.Haptics * 100:0} %");
                sb.AppendLine($"Le bord de zone vibre toujours à {UI.EvaSettings.SafetyFloor * 100:0} % au moins (sécurité).");
                sb.Append($"Vibrations demandées : {HapticRequests}");
                if (UI.EvaSettings.Haptics * UI.GameSettings.Haptics <= 0f) sb.Append("\nForce réglée à 0 : rien ne vibre, sauf le bord de zone.");
                break;
        }
        return sb.ToString();
    }

    void ThrowLines(StringBuilder sb)
    {
        var hold = Right.HeldBall != null ? 1 : Left.HeldBall != null ? 0 : -1;
        if (hold >= 0) sb.AppendLine($"En main ({HandName(hold)}) : {F(motion[hold].Speed)} m/s · poignet {F(motion[hold].Spin)} rad/s");
        if (lastThrow is not ThrowReading r) { sb.AppendLine("Pas encore de lancer."); return; }
        var v = r.Velocity;
        sb.AppendLine($"Dernier lancer ({HandName(r.Hand)}) : main {F(r.HandVelocity.Length())} m/s, poignet {F(r.HandSpin)} rad/s");
        sb.AppendLine($"Balle : {F(v.Length())} m/s (×{F(Assist.SpeedMultiplier)}), départ {lastFlightAngle:+0;-0}°");
        if (Current == Exercise.Effet || r.Curve)
            sb.AppendLine($"Poignet {F(Mathf.Abs(r.HandSpin))} rad/s (seuil {F(HandThrower.CurveMinSpin)}) : {(r.Curve ? $"EFFET, courbe vers la {(r.Spin > 0 ? "droite" : "gauche")}" : "pas d'effet")}");
        if (Current == Exercise.Cloche || r.Mode == Ball.ModeLob)
        {
            var raw = r.HandVelocity * Assist.SpeedMultiplier;
            float rawFlat = new Vector2(raw.X, raw.Z).Length();
            float rawSlope = Mathf.RadToDeg(Mathf.Atan2(raw.Y, rawFlat));
            sb.AppendLine($"Pente {rawSlope:0}° (seuil {Mathf.RadToDeg(Mathf.Atan(HandThrower.LobSlope)):0}°), montée {F(raw.Y)} m/s (seuil {F(HandThrower.LobMinRise)}) : {(r.Mode == Ball.ModeLob ? "CLOCHE" : "pas de cloche")}");
        }
        sb.AppendLine($"Geste : {GestureName(r).ToUpperInvariant()}{(r.Charge > 0 ? $" · palier {r.Charge}" : "")} · {lastTargetResult}");
    }

    string PickLine(HandThrower h)
    {
        if (h.HeldBall != null) return "tient une balle";
        if (h.Pulling) return "la balle arrive";
        if (h.Aimed != null) return $"vise une balle à {F(h.GlobalPosition.DistanceTo(h.Aimed.GlobalPosition))} m (rayon vert)";
        float nearest = float.PositiveInfinity;
        foreach (var n in GetTree().GetNodesInGroup("balls")) if (n is Ball b && !b.IsHeld) nearest = Mathf.Min(nearest, b.GlobalPosition.DistanceTo((h == Left ? LeftPalm : RightPalm).GlobalPosition));
        return float.IsPositiveInfinity(nearest) ? "aucune balle" : nearest <= Assist.CatchRadius ? $"balle à portée ({nearest * 100:0} cm) : ferme la main" : $"balle la plus proche à {F(nearest)} m";
    }

    string GripLine()
    {
        string One(HandThrower h, int i)
        {
            if (h.HeldBall != null) return $"{HandName(i)} : tient une balle (lâche-la)";
            if (Player.CatchLock.Locked(Now)) return $"{HandName(i)} : bloquée (attrape ratée)";
            return $"{HandName(i)} : {(h.GripDown ? "fermée" : "ouverte")}";
        }
        return $"{One(Left, 0)} · {One(Right, 1)}";
    }

    string ParryLine(HandThrower h, Node3D palm, int i)
    {
        var head = Head.GlobalPosition;
        var p = palm.GlobalPosition;
        string state = h.HeldBall != null ? "tient une balle" : h.GripDown ? "fermée (ouvre-la)" : h.ParryReady ? "EN GARDE" : HandThrower.ParryStance(head, p) ? "en garde (attends 1,5 s)" : "hors garde";
        return $"{Cap(HandName(i))} : {(head.Y - p.Y) * 100:0} cm sous les yeux, {head.DistanceTo(p) * 100:0} cm de la tête : {state}";
    }

    static string GestureName(ThrowReading r) => r.Mode == Ball.ModeLob ? "cloche" : r.Curve ? $"effet vers la {(r.Spin > 0 ? "droite" : "gauche")}" : "tendu";

    static string HandName(int hand) => hand == 0 ? "main gauche" : "main droite";
    static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    // Virgule décimale sans dépendre des données de culture (ICU) du runtime Android.
    static readonly NumberFormatInfo Fr = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = " " };
    static readonly Regex UnitGap = new(@"(\d) (m/s|rad/s|ms|cm|m|s|%)(?=[\s,.)·]|$)", RegexOptions.Compiled);
    /// <summary>Espace insécable entre un nombre et son unité : « 0,0 rad/s » ne se coupe plus en fin de ligne.</summary>
    static string KeepUnits(string text) => UnitGap.Replace(text, "$1\u00A0$2");
    static string F(float v) => v.ToString("0.0", Fr);
    static string F(double v) => v.ToString("0.0", Fr);
    static string Bar(float t)
    {
        int n = Mathf.Clamp(Mathf.RoundToInt(t * 8f), 0, 8);
        return "[" + new string('#', n) + new string('·', 8 - n) + "]";
    }

    void Note(string text)
    {
        log.Insert(0, text);
        if (log.Count > 12) log.RemoveAt(log.Count - 1);
        GD.Print($"[BacASable] {text}");
    }
}
