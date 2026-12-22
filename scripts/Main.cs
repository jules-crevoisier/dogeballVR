using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>
/// Point d'entrée : lit les arguments, charge réglages et carte, crée les 4 joueurs, branche les lots via <see cref="Lots"/>.
/// Arguments (après « -- » sur PC ; intégrés à l'APK sur Quest, Godot 4.3 Android ne lit pas ceux de l'intent) :
///   --mode=vitrine|spectacle|tuto   (défaut : tuto puis vitrine au casque, spectacle sans casque)
///   --salon                          mode salon à la poignée et téléportation sur cible
///   --pc                             sans casque (clavier-souris / caméra libre)
///   --arene-test[=suite]             tests automatiques sans casque, puis quitte
///   --cam=casque|tv                  vue : caméra première personne simulée du joueur 0 (bot) ou caméra TV (défaut en Spectacle)
///   --seed=N                         graine des tirages (objets, bots)
/// </summary>
public partial class Main : Node3D
{
    public static Main? Instance { get; private set; }
    public static GameMode Mode = GameMode.Tuto;
    public static bool Salon;
    public static bool VrActive;
    // Le casque peut regarder les quatre bots sans emprunter le corps du joueur 0.
    internal static bool BalconyViewer => Mode==GameMode.Spectacle && (VrActive || OfflineRig)
        && !RoomHost.Wanted && !HeadsetCam.Wanted;
    static bool? salonOverride;
    static CourtId? court;
    internal static CourtId SelectedCourt
    {
        get=>court ?? (Flags.Contains("quartier") ? CourtId.Quartier : Flags.Contains("forges") ? CourtId.Forges : Flags.Contains("ecluse") ? CourtId.Ecluse :
             Flags.Contains("tribune") || OS.HasFeature("regie") && !Flags.Contains("halle") ? CourtId.Tribunes : CourtId.Halle);
        set=>court=value;
    }
    static GameMode? launchOnce;
    internal static bool HeadsetView => VrActive || VrRig.Current is { Simulated:true } && SimulatedHeadset;
    internal static bool Restarting => launchOnce != null;
    // Le rejeu d'une trace est réservé au moteur de développement et à une
    // partie locale. Les exports utilisent les véritables contrôleurs OpenXR.
    internal static bool OfflineRig => OS.HasFeature("editor") && Flags.Contains("pose-test")
        && Flags.Contains("pc") && !Flags.Contains("host") && !Args.ContainsKey("join");
    internal static bool SimulatedHeadset => OfflineRig || (Flags.Contains("room-test") &&
        Args.TryGetValue("join",out var address) && address=="127.0.0.1");
    bool reloading;
    internal void HostFromLobby()
    {
        if (VrActive || reloading) return;
        Flags.Add("host");
        Flags.Add("lan");
        SwitchCourt(GameMode.Spectacle);
    }
    internal void BackToLobby()
    {
        Flags.Remove("host");
        Flags.Remove("lan");
        Args.Remove("join");
        PlayArea.Reset();
        SwitchCourt(GameMode.Tuto);
    }
    // Le choix est fait dans le lobby. Changer de plan reconstruit aussi la
    // physique et les routes des bots, sans dédoubler le terrain dans le casque.
    internal void SwitchCourt(GameMode mode)
    {
        if (reloading) return;
        reloading=true; launchOnce=mode; salonOverride=Salon;
        Callable.From(() => {
            Haptics.Unbind();
            GameEvents.ClearAll();
            GetTree().ReloadCurrentScene();
        }).CallDeferred();
    }
    public static int Seed = 1;
    public static readonly HashSet<string> Flags = new();
    public static readonly Dictionary<string, string> Args = new();

    public Arena? Arena { get; private set; }
    public string CourtName=>Arena?.Layout.Name ?? "";
    public MatchDirector? Match { get; private set; }
    public readonly List<Player> Players = new();
    public Player? Human { get; private set; }

    public override void _Ready()
    {
        Instance = this;
        if (!Restarting)
        {
            ParseArgs();
            if (OS.HasFeature("regie"))
            {
                // Dans le binaire de salle, le PC ne peut jamais prendre de siège.
                Flags.Add("pc");
                Flags.Add("host");
                Args.Remove("join");
                Args.Remove("cam");
                if (!Flags.Contains("room-test")) Flags.Add("lan");
                Engine.MaxFps=72;
                DisplayServer.WindowSetTitle("Dogeball VR   •   Régie");
            }
        }
        Tuning.Load();
        if (Flags.Contains("dump-tuning")) { GD.Print(Tuning.DefaultsJson()); GetTree().Quit(); return; }
        if (Args.ContainsKey("arene-test") || Flags.Contains("arene-test"))
        {
            Mode = GameMode.Test;
            AddChild(new TestRunner { Suite = Args.TryGetValue("arene-test", out var s) ? s : "" });
            return;
        }

        bool vr = false;
        if (!Flags.Contains("pc")) Lots.SetupXr(this, ref vr);
        VrActive = vr;
        if (vr && OS.HasFeature("android"))
            AddChild(new QuestFrameBudget { Name="RenduQuest" });
        else if (OS.HasFeature("editor") && Flags.Contains("mobile-preview"))
            GetViewport().MeshLodThreshold=QuestFrameBudget.Standard;
        // Couper la sortie de Dogeball uniquement sur le PC. Le casque
        // garde son mix indépendant et la régie capte le son avant le fader.
        if (!vr && OS.GetName()=="Windows" && !Flags.Contains("son-pc"))
        {
            int master=AudioServer.GetBusIndex("Master");
            if (master>=0)
            {
                AudioServer.SetBusMute(master,true);
                GD.Print("[Régie] Sortie PC muette : ",AudioServer.IsBusMute(master));
            }
        }
        if (!Args.ContainsKey("mode")) Mode = VrActive ? GameMode.Tuto : GameMode.Spectacle;

        if (launchOnce is GameMode selected)
        {
            Mode=selected; launchOnce=null;
            Salon=salonOverride ?? Salon;
        }
        if (RoomHost.Wanted) Mode = GameMode.Spectacle;
        if (OfflineRig) ShowcaseSettings.Physical=true;
        if (RoomClient.Pending is { } seat)
        {
            Mode = GameMode.Vitrine;
            // Le terrain appartient à la salle, l'espace et la main au casque.
            Salon=seat.compact;
            ShowcaseSettings.Physical=true;
        }
        StartGame();
    }

    /// <summary>Construit carte, joueurs, match et présentation, puis lance le match (ou le tuto).</summary>
    public void StartGame()
    {
        Arena = new Arena { Name = "Arena" };
        AddChild(Arena);
        CourtId chosen=RoomClient.Pending?.court ?? SelectedCourt;
        Arena.Build(Flags.Contains("classic") ? MapLayout.Load() : MapLayout.Load(Flags.Contains("rooftop")
            ? "res://maps/toits.json" : Courts.Path(chosen)));
        Lots.SetupEnvironment(this);

        string[] names = { "Toi", "Léa", "Max", "Inès" };
        for (int i = 0; i < 4; i++)
        {
            var team = i < 2 ? Team.Orange : Team.Bleu;
            var p = new Player { Name = $"Joueur{i}", Id = i, Team = team, Slot = i % 2, DisplayName = names[i] };
            p.IsHuman = i == (RoomClient.Pending?.seat ?? 0) && (Mode != GameMode.Spectacle || HeadsetCam.Wanted);   // --cam=casque : le joueur 0 reste un bot mais l'interface VR (verrou, anneaux, montre) est affichée pour lui
            AddChild(p);
            var mark = Arena.StartMark(team, p.Slot);
            p.Teleport(mark + new Vector3(0, p.StandingHeight, 0));
            Players.Add(p);
        }
        Human = Mode == GameMode.Spectacle ? null : Players.FirstOrDefault(p => p.IsHuman);

        foreach (var p in Players)
        {
            IPlayerDriver? d = null;
            if (p.IsHuman && Mode != GameMode.Spectacle) Lots.CreateHumanDriver(this, p, ref d);
            else Lots.CreateBotDriver(this, p, ref d);
            p.Driver = d;
            Lots.CreateAvatar(this, p);
        }
        if (Human != null) Lots.SetupSafety(this, Human);
        else if (BalconyViewer) VrSpectator.Create(this);

        Match = new MatchDirector { Name = "Match" };
        AddChild(Match);
        Match.Setup(Arena, Players);

        Lots.SetupPresentation(this);
        bool showcaseStartsMatch = false;
        Lots.SetupShowcase(this, ref showcaseStartsMatch);
        if (Human != null || BalconyViewer) AddChild(new MatchOverlay { Name = "Pause", Viewer = Human });
        if (!showcaseStartsMatch) Match.StartMatch();
    }

    static void ParseArgs()
    {
        foreach (var raw in OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs()))
        {
            if (!raw.StartsWith("--")) continue;
            var a = raw[2..];
            int eq = a.IndexOf('=');
            if (eq > 0) Args[a[..eq]] = a[(eq + 1)..]; else Flags.Add(a);
        }
        if (Args.TryGetValue("mode", out var m))
            Mode = m switch { "spectacle" => GameMode.Spectacle, "vitrine" => GameMode.Vitrine, _ => GameMode.Tuto };
        Salon = Flags.Contains("salon");
        if (Flags.Contains("gaucher")) ShowcaseSettings.LeftHanded=true;
        if (Args.TryGetValue("seed", out var sd) && int.TryParse(sd, out var n)) Seed = n;
    }
}

/// <summary>
/// Points de branchement des lots : chaque lot implémente SES méthodes partielles dans son dossier (fichier Lots.&lt;Lot&gt;.cs).
/// Une méthode non implémentée est simplement ignorée : chaque lot compile et se teste sans les autres.
/// </summary>
public static partial class Lots
{
    /// <summary>Lot VR : démarre OpenXR (72 Hz, espace Stage). vr = vrai si un casque tourne.</summary>
    static partial void SetupXrImpl(Main m, ref bool vr);
    /// <summary>Lot VR : pilote du joueur humain (casque, ou clavier-souris si pas de casque).</summary>
    static partial void CreateHumanDriverImpl(Main m, Player p, ref IPlayerDriver? driver);
    /// <summary>Lot Bots : pilote d'un bot.</summary>
    static partial void CreateBotDriverImpl(Main m, Player p, ref IPlayerDriver? driver);
    /// <summary>Lot Bots : corps visible (mannequin Quaternius) qui suit tête et mains.</summary>
    static partial void CreateAvatarImpl(Main m, Player p);
    /// <summary>Lot Arène : ciel, lumière, décor de fond.</summary>
    static partial void SetupEnvironmentImpl(Main m);
    /// <summary>Lot Arène/Sécurité : remap du quart, alerte de bord, recalage, mode salon.</summary>
    static partial void SetupSafetyImpl(Main m, Player human);
    /// <summary>Lot Fx : effets, sons, annonceur, montre, tableau des scores.</summary>
    static partial void SetupPresentationImpl(Main m);
    /// <summary>Lot Bots/Vitrine : tuto 30 s, caméra TV, mode spectacle. startsMatch = vrai si ce lot lance le match lui-même.</summary>
    static partial void SetupShowcaseImpl(Main m, ref bool startsMatch);

    public static void SetupXr(Main m, ref bool vr) => SetupXrImpl(m, ref vr);
    public static void CreateHumanDriver(Main m, Player p, ref IPlayerDriver? d) => CreateHumanDriverImpl(m, p, ref d);
    public static void CreateBotDriver(Main m, Player p, ref IPlayerDriver? d) => CreateBotDriverImpl(m, p, ref d);
    public static void CreateAvatar(Main m, Player p) => CreateAvatarImpl(m, p);
    public static void SetupEnvironment(Main m) => SetupEnvironmentImpl(m);
    public static void SetupSafety(Main m, Player human) => SetupSafetyImpl(m, human);
    public static void SetupPresentation(Main m) => SetupPresentationImpl(m);
    public static void SetupShowcase(Main m, ref bool startsMatch) => SetupShowcaseImpl(m, ref startsMatch);
}
