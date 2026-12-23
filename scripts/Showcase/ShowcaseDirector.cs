using System.Collections.Generic;
using System.Linq;
using Godot;

namespace EvaArene;

/// <summary>
/// Chef d'orchestre de la vitrine : menu de départ, atelier de sept gestes, match Vitrine (1 humain + 3 bots, format express, difficulté
/// adaptative), match Spectacle (4 bots) et caméra TV. Implémente <c>Lots.SetupShowcaseImpl</c> : il lance lui-même
/// <c>Main.Match.StartMatch()</c> (startsMatch = vrai).
/// Flux : Mode Tuto (défaut au casque) → menu (attente du choix) → atelier → retour au menu.
/// </summary>
public partial class ShowcaseDirector : Node
{
    public static ShowcaseDirector? Instance { get; private set; }

    public Main Game = null!;
    public MenuScreen? Menu { get; private set; }
    public TutorialRunner? Tuto { get; private set; }
    public TvCamera? Tv { get; private set; }
    /// <summary>Mode réellement en cours (le menu peut en choisir un autre que Main.Mode).</summary>
    public GameMode Running { get; private set; } = GameMode.Test;
    public bool Adaptive { get; private set; }
    /// <summary>Compétence courante des bots adverses (vitrine adaptative).</summary>
    public float EnemySkill { get; private set; }
    bool anchored;
    bool menuOpen;
    int frame;

    public override void _EnterTree() => Instance = this;
    public override void _ExitTree() { if (Instance == this) Instance = null; GameEvents.MatchEnded -= OnMatchEnded; }

    /// <summary>Point d'entrée de <c>Lots.SetupShowcaseImpl</c>.</summary>
    public static void Setup(Main m, ref bool startsMatch)
    {
        var d = new ShowcaseDirector { Name = "Showcase", Game = m };
        m.AddChild(d);
        d.Tv = new TvCamera { Name = "CameraTV" };
        m.AddChild(d.Tv);
        if (HeadsetCam.Wanted) m.AddChild(new HeadsetCam { Name = "CameraCasque" });
        GameEvents.MatchEnded += d.OnMatchEnded;
        startsMatch = true;      // c'est nous qui lançons le match (ou le tuto)
        if (RoomHost.Wanted)
        {
            m.AddChild(new RoomHost { Name = "Serveur", Game = m });
            return;
        }
        if (RoomClient.Pending is { } seat)
        {
            RoomClient.Pending = null;
            d.Running = GameMode.Vitrine;
            m.AddChild(new RoomClient { Name = "Salle", Game = m, Wire = seat.wire });
            return;
        }
        switch (Main.Mode)
        {
            case GameMode.Spectacle: d.BeginSpectacle(); break;
            case GameMode.Vitrine: d.BeginVitrine(); break;
            default:
                if (Main.Flags.Contains("no-menu")) d.BeginTuto(); else d.OpenMenu();
                break;
        }
    }

    // ------------------------------------------------------------------ réglages
    /// <summary>Écrase le format de match par le format express de la vitrine (3 manches, 2 gagnantes, 2 min, objets dès la manche 2).</summary>
    public static void ApplyExpressFormat()
    {
        var v = Tuning.C.Vitrine; var m = Tuning.C.Match;
        m.Rounds = v.Rounds; m.RoundsToWin = v.RoundsToWin; m.KoToWinRound = v.KoToWinRound;
        m.RoundSeconds = v.RoundSeconds; m.ItemsFromRound = v.ItemsFromRound;
        m.PauseSeconds = v.PauseSeconds;
    }

    IEnumerable<BotDriver> Bots() => Game.Players.Select(p => p.Driver as BotDriver).Where(b => b != null).Cast<BotDriver>();

    void SetSkills(bool vitrine)
    {
        var human = Game.Human;
        foreach (var b in Bots())
        {
            if (!vitrine)
            {
                b.SkillOverride = RoomHost.Wanted ? Tuning.C.Vitrine.StartSkill : Tuning.C.Vitrine.SpectacleSkill;
                b.PassBias = RoomHost.Wanted ? .45f : 1f;
                continue;
            }
            bool mate = human != null && b.P.Team == human.Team;
            b.SkillOverride = mate ? Tuning.C.Vitrine.MateSkill : Tuning.C.Vitrine.StartSkill;
            b.PassBias = mate ? 1.5f : 0.4f;      // le coéquipier de l'humain fait des passes
        }
        EnemySkill = Tuning.C.Vitrine.StartSkill;
    }

    // ------------------------------------------------------------------ modes
    public void BeginVitrine()
    {
        CloseMenu();
        if (Main.Salon && VrRig.Current is { } rig && Game.Human is { } human)
        {
            var local = rig.HeadLocal;
            PlayArea.Calibrate(local.Origin, -local.Basis.Z, Calibration.MarkOf(human), Vector3.Right);
            rig.BeginPlay();
            human.Teleport(rig.Camera.GlobalPosition);
        }
        if (Game.Arena?.Station == true && Game.Human is { Driver: PcDriver { Manual: false } pc } localPlayer)
        {
            // Le plan de la halle se joue sur X. Revenant de l'atelier sur Z,
            // le joueur doit de nouveau voir le camp opposé.
            pc.FaceCentre(localPlayer);
        }
        Running = GameMode.Vitrine;
        ApplyExpressFormat();
        SetSkills(true);
        Adaptive = Game.Human != null;
        Game.Match?.StartMatch();
    }

    public void BeginSpectacle()
    {
        CloseMenu();
        Running = GameMode.Spectacle;
        if (!RoomHost.Wanted && !Main.HeadsetView && !HeadsetCam.Wanted && Tv != null)
        {
            // Le choix du menu peut différer du mode passé au lancement du processus.
            Tv.Camera.MakeCurrent();
            if (!Tv.HasNode("BandeauScore")) Tv.AddChild(new TvScoreOverlay { Name = "BandeauScore" });
        }
        // Le joueur choisi « Spectacle » depuis le menu : son corps est confié à un bot (4 bots sur la carte).
        foreach (var p in Game.Players)
            if (!RoomHost.Wanted && p.IsHuman && p.Driver is not BotDriver) { p.IsHuman = false; p.Driver = new BotDriver(p); }
        ApplyExpressFormat();
        SetSkills(false);
        Adaptive = false;
        Game.Match?.StartMatch();
    }

    public void BeginTuto() => OpenLesson(false);
    internal void OpenLesson(bool curve)
    {
        if (Tuto!=null) return;
        CloseMenu();
        Game.Match?.BeginTraining();
        if (Main.Salon && VrRig.Current is { } rig && Game.Human is { } human)
        {
            var local = rig.HeadLocal;
            PlayArea.Calibrate(local.Origin, -local.Basis.Z, Calibration.MarkOf(human), Vector3.Back);
            rig.BeginPlay();
            human.Teleport(rig.Camera.GlobalPosition);
        }
        Running = GameMode.Tuto;
        Adaptive = false;
        Tuto = new TutorialRunner { Name = "Tuto", CurveOnly = curve };
        Tuto.Finished += () => { Tuto?.QueueFree(); Tuto = null; OpenMenu(); };
        AddChild(Tuto);
    }

    /// <summary>Lance le mode choisi dans le menu.</summary>
    public void Start(GameMode mode)
    {
        // Même sans changement de terrain, la loge a son propre repère XR.
        // On ferme le pilote et sa trace de joueur avant le match des quatre bots.
        if (mode==GameMode.Spectacle && Main.HeadsetView)
        {
            Game.SwitchCourt(mode);
            return;
        }
        if (mode!=GameMode.Tuto && Game.Arena is { Station:true } court &&
            Courts.From(court)!=Main.SelectedCourt)
        {
            Game.SwitchCourt(mode);
            return;
        }
        switch (mode)
        {
            case GameMode.Spectacle: BeginSpectacle(); break;
            case GameMode.Vitrine: BeginVitrine(); break;
            default: BeginTuto(); break;
        }
    }

    // ------------------------------------------------------------------ menu
    public void OpenMenu()
    {
        if (Menu != null) return;
        if (Game.Arena != null) Game.Arena.Visible = false;
        foreach (var player in Game.Players) player.Visible = false;
        Menu = new MenuScreen { Name = "Menu" };
        AddChild(Menu);
        Menu.ModeChosen += Start;
        Menu.CurveLesson += () => OpenLesson(true);
        Menu.SalonToggled += v =>
        {
            if (Main.Salon != v) { PlayArea.Reset(); anchored = false; }
            Main.Salon = v;
        };
        Menu.LeftHandedToggled += v => ShowcaseSettings.LeftHanded = v;
        menuOpen = true; anchored = false; Menu.Visible = false;
        Running = GameMode.Test;
    }

    void CloseMenu()
    {
        if (!Main.Salon && VrRig.Current is { } rig) rig.BeginPlay();
        if (Game.Arena != null) Game.Arena.Visible = true;
        foreach (var player in Game.Players) player.Visible = true;
        menuOpen = false;
        if (Menu != null) { Menu.QueueFree(); Menu = null; }
    }

    void OnMatchEnded(Team winner)
    {
        // Après la fin du match : le menu revient, pour qu'une deuxième personne essaie.
        if (RoomClient.Current!=null) return;
        if (Running is GameMode.Vitrine or GameMode.Tuto) GetTree().CreateTimer(Tuning.C.Vitrine.EndScreenSeconds).Timeout += () => { if (IsInsideTree() && Game.Match?.Phase==MatchPhase.MatchEnd) OpenMenu(); };
    }

    // ------------------------------------------------------------------ boucle
    public override void _PhysicsProcess(double delta)
    {
        frame++;
        if (Running == GameMode.Spectacle && !RoomHost.Wanted && !Main.VrActive && Input.IsKeyPressed(Key.L))
        {
            Game.BackToLobby();
            return;
        }
        var human = Game.Human;
        if (menuOpen && !anchored && Menu != null && human != null && human.HeadPos.Y > .3f && (!Main.VrActive || VrRig.Current != null && VrRig.Current.HeadLocal.Origin.Y > .3f))
        {
            var f = -human.Head.Basis.Z; float yaw = Mathf.Atan2(-f.X, -f.Z);
            Menu.Place(human.Head.Origin, yaw, human.Head.Origin.Y);
            Menu.Visible = anchored = true;
        }
        if (Adaptive && Game.Match != null && human != null && Game.Match.Phase is MatchPhase.Playing or MatchPhase.Overtime or MatchPhase.RoundEnd)
        {
            int lead = AdaptiveDifficulty.Lead(Game.Match, TeamColors.Other(human.Team));
            EnemySkill = AdaptiveDifficulty.Step(EnemySkill, AdaptiveDifficulty.TargetSkill(lead), (float)delta);
            foreach (var b in Bots()) if (b.P.Team != human.Team) b.SkillOverride = EnemySkill;
        }
        if (frame % 30 == 0) HideHumanBody();
    }

    /// <summary>Le corps de l'humain n'est pas dessiné par sa propre caméra (couche de rendu 20), mais l'est par la caméra TV.</summary>
    void HideHumanBody()
    {
        var cam = GetViewport().GetCamera3D();
        if (cam == null || cam == Tv?.Camera) return;
        Scoreboard.HideFrom(cam);                   // le joueur a son bandeau de score : pas de second tableau
        if (Game.Human == null) return;
        AvatarBody.HideOwnBodyFrom(cam);
    }
}
