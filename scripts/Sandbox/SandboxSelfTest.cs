using System;
using System.Threading.Tasks;
using Godot;
using DogeballVR.Gameplay;

namespace DogeballVR.Sandbox;

/// <summary>
/// Essai sans casque du bac à sable (<c>--bac-a-sable-test</c>, CI) : les mains et la tête sont posées à la main, les boutons passent
/// par le même chemin que la manette (<see cref="HandThrower.SimButton"/>), et chaque exercice est joué une fois par le vrai code :
/// menu au laser, lancer sur la cible, effet, cloche par-dessus le mur, attrape parfaite puis attrape trop tôt, parade, passe alliée
/// au palier 1, lift accroupi puis lancer d'en haut, cœurs jusqu'au KO et retour, vibrations. Quitte avec 0 si tout passe.
/// Avec <c>--bac-a-sable-shots=DOSSIER</c> (rendu à l'écran, pas en headless) : captures du point de vue du joueur.
/// </summary>
public partial class SandboxSelfTest : Node
{
    public VrSandbox Sandbox { get; init; } = null!;

    bool ok = true;
    int fails;
    readonly string? shots = Tools.DevFlags.Value("--bac-a-sable-shots=");
    float headY = 1.65f, yaw;
    Vector3 leftAt = new(-0.3f, 0.95f, -0.15f), rightAt = new(0.3f, 0.95f, -0.15f);
    float rightYaw;
    Vector3? rightLook;

    void Check(string name, bool pass, string detail)
    {
        GD.Print($"[BacASableTest] {(pass ? "OK  " : "FAIL")} {name} : {detail}");
        if (!pass) { ok = false; fails++; }
    }

    public override void _Ready() => Run();

    /// <summary>Une exception dans un pas de l'essai fait échouer la CI tout de suite au lieu de laisser le jeu ouvert.</summary>
    async void Run()
    {
        try { await Steps(); }
        catch (Exception e)
        {
            GD.PrintErr($"[BacASableTest] Exception : {e}");
            GD.Print("[BacASableTest] À REVOIR (exception)");
            GetTree().Quit(1);
        }
    }

    /// <summary>Pose la tête et les mains (repère du joueur) avant chaque pas de physique ; les gants suivent les mains.</summary>
    public override void _PhysicsProcess(double delta) => Pose();

    void Pose()
    {
        var s = Sandbox;
        s.Head.Position = new Vector3(0, headY, 0);
        s.Head.Rotation = new Vector3(Mathf.DegToRad(-8f), yaw, 0);
        s.Left.Position = leftAt;
        s.Right.Position = rightAt;
        s.Right.Rotation = new Vector3(0, rightYaw, 0);
        if (rightLook is Vector3 look) s.Right.LookAt(look, Vector3.Up);
        s.LeftPalm.Position = leftAt;
        s.RightPalm.Position = rightAt;
    }

    async Task Frames(int n, Action? each = null)
    {
        for (int i = 0; i < n; i++)
        {
            each?.Invoke();
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    async Task Until(double seconds, Func<bool> done, Action? each = null)
    {
        int n = (int)(seconds * Engine.PhysicsTicksPerSecond);
        for (int i = 0; i < n && !done(); i++)
        {
            each?.Invoke();
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    async Task Shot(string name, float lookYaw)
    {
        if (string.IsNullOrEmpty(shots) || DisplayServer.GetName() == "headless") return;
        float was = yaw;
        yaw = Mathf.DegToRad(lookYaw);
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        DirAccess.MakeDirRecursiveAbsolute(shots);
        GetViewport().GetTexture().GetImage().SavePng($"{shots}/{name}.png");
        GD.Print($"[BacASableTest] Capture {shots}/{name}.png");
        yaw = was;
    }

    /// <summary>Vise un bouton du menu avec la main droite et appuie (même calcul de rayon qu'au casque).</summary>
    bool Click(string text)
    {
        var menu = Sandbox.Menu;
        if (menu.CenterOf(text) is not Vector3 c) { Check($"Bouton « {text} »", false, "introuvable"); return false; }
        var from = Sandbox.Right.GlobalPosition;
        return menu.ClickRay(from, (c - from).Normalized());
    }

    bool Pick(VrSandbox.Exercise e) => Click($"{(int)e + 1}. ");

    /// <summary>Prend la balle du socle avec la main droite (grip fermé, main sur la balle).</summary>
    async Task<bool> Grab(int slot = 1)
    {
        await Until(3, () => Sandbox.Docked(slot) != null);
        if (Sandbox.Docked(slot) == null) return false;
        rightAt = Sandbox.Home(slot) + new Vector3(0, 0, 0.04f);
        await Frames(3);
        Sandbox.Right.SimButton("grip_click", true);
        await Until(1, () => Sandbox.Right.HeldBall != null);
        return Sandbox.Right.HeldBall != null;
    }

    /// <summary>Geste de lancer : la main droite file à vitesse constante (et tourne le poignet à <paramref name="spin"/> rad/s), lâcher au bout.</summary>
    async Task Throw(Vector3 handVelocity, float spin = 0f)
    {
        // Position calée sur l'horloge murale, celle que lit HandThrower : la vitesse mesurée est exactement celle du geste.
        var start = rightAt;
        double t0 = Time.GetTicksMsec() / 1000.0;
        // Au moins 6 pas et 0,1 s d'horloge : en rendu logiciel, plusieurs pas de physique peuvent tomber dans la même milliseconde.
        void Move() { float t = (float)(Time.GetTicksMsec() / 1000.0 - t0); rightAt = start + handVelocity * t; rightYaw = spin * t; }
        await Frames(6, Move);
        for (int i = 0; i < 60 && Time.GetTicksMsec() / 1000.0 - t0 < 0.1; i++) { Move(); await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
        Move();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Sandbox.Right.SimButton("grip_click", false);
        await Frames(2);
        rightYaw = 0f;
        rightAt = new Vector3(0.3f, 0.95f, -0.15f);
    }

    async Task Steps()
    {
        var s = Sandbox;
        await Frames(20);
        await Shot("01-depart-menu", 30f);

        // 1. Menu au laser : chaque exercice se choisit en visant son bouton ; un rayon vers le ciel ne vise rien.
        bool menuOk = true;
        foreach (VrSandbox.Exercise e in Enum.GetValues(typeof(VrSandbox.Exercise)))
        {
            Pick(e);
            await Frames(1);
            menuOk &= s.Current == e;
        }
        Check("Menu : 10 exercices au laser", menuOk, $"dernier choisi : {s.Current}");
        Check("Menu : rayon hors du panneau", s.Menu.TextAt(s.Right.GlobalPosition, Vector3.Up) == null, "un rayon vers le ciel ne vise aucun bouton");

        // 1b. Ramasser (retour de jules au casque) : balle à portée prise main fermée, balle lointaine visée puis tirée jusqu'à la main.
        Pick(VrSandbox.Exercise.Ramasser);
        await Frames(10);
        Check("Ramasser : prise facile active", s.EasyGrab, "gâchette = grip, balle lente prise main fermée, balle visée tirée à la main");
        rightAt = new Vector3(0.45f, 0.16f, -0.5f);
        await Frames(5);
        s.Right.SimButton("trigger_click", true);
        await Until(1, () => s.Right.HeldBall != null);
        Check("Ramasser : balle au sol prise à la gâchette", s.Right.HeldBall != null, Line(s, "Prise") ?? "rien en main");
        s.Right.SimButton("trigger_click", false);
        await Frames(5);
        // Prise facile (#43) : lâcher sans geste garde la balle ; un vrai geste la lance.
        Check("Ramasser : lâché sans geste, balle gardée", s.Right.HeldBall != null, s.Right.HeldBall != null ? "toujours en main" : "tombée");
        rightAt = new Vector3(0.3f, 1.0f, -0.3f);
        await Frames(3);
        s.Right.SimButton("grip_click", true);
        await Throw(new Vector3(0, 0.5f, -3f));
        Check("Ramasser : un geste la lance", s.Right.HeldBall == null, s.Right.HeldBall == null ? "lancée" : "encore en main");
        rightAt = new Vector3(0.3f, 1.2f, -0.3f);
        await Frames(30);
        rightLook = new Vector3(-0.35f, 0.11f, -3.4f);
        await Until(1, () => s.Right.Aimed != null);
        await Frames(3);
        var hint = s.Right.GetNodeOrNull<Xr.ControllerHints>("Aide");
        string hintText = hint?.Text() ?? "";
        Check("Ramasser : balle visée, aide sur la manette", s.Right.Aimed != null && hintText.Contains("Balle visée"), hint != null ? $"« {hintText.Replace("\n", " ")} »" : "pas d'aide");
        await Shot("01b-ramasser-rayon", 0f);
        s.Right.SimButton("grip_click", true);
        await Until(1.5, () => s.Right.HeldBall != null);
        Check("Ramasser : balle lointaine tirée jusqu'à la main", s.Right.HeldBall != null, s.Right.HeldBall != null ? $"en main, {Line(s, "Prise")}" : "pas venue");
        rightLook = null;
        s.Right.SimButton("grip_click", false);
        await Frames(20);
        // La main vise encore une balle au sol quand on passe à un exercice en prise du match : plus de balle visée ni d'aide « Balle visée ».
        Pick(VrSandbox.Exercise.Ramasser);
        await Frames(5);
        rightLook = new Vector3(1.0f, 0.11f, -3.6f);
        await Until(1, () => s.Right.Aimed != null);
        bool aimedBefore = s.Right.Aimed != null;
        Pick(VrSandbox.Exercise.Attraper);
        await Frames(5);
        string after = s.Right.GetNodeOrNull<Xr.ControllerHints>("Aide")?.Text() ?? "";
        Check("Changement vers la prise du match : rayon vert éteint", aimedBefore && s.Right.Aimed == null && !after.Contains("Balle visée"), $"visée avant {aimedBefore}, après {s.Right.Aimed != null}, aide « {after.Replace("\n", " ")} »");
        rightLook = null;
        await Frames(5);

        // 2. Lancer sur la cible, puis retour de la balle sur son socle.
        Pick(VrSandbox.Exercise.Lancer);
        await Frames(5);
        // Gâchette en visant le menu, main juste au-dessus du socle : elle choisit, elle ne prend pas la balle.
        await Until(3, () => s.Docked(1) != null);
        rightAt = s.Home(1) + new Vector3(0, 0.15f, 0);
        rightLook = s.Menu.CenterOf("Rappeler");
        await Frames(4);
        bool hovering = s.Menu.Hovering(s.Right);
        s.Right.SimButton("trigger_click", true);
        await Frames(5);
        Check("Menu : gâchette sur le menu sans prendre la balle du socle", hovering && s.Right.HeldBall == null, $"menu visé {hovering}, balle en main {s.Right.HeldBall != null}");
        s.Right.SimButton("trigger_click", false);
        rightLook = null;
        rightAt = new Vector3(0.3f, 0.95f, -0.15f);
        await Frames(5);
        bool held = await Grab();
        Check("Lancer : prise sur le socle", held, held ? "balle en main droite" : "pas de balle en main");
        var from = s.RightPalm.GlobalPosition;
        var aim = SandboxPitcher.Solve(from, s.Target.GlobalPosition, 10f, 0) / Assist.SpeedMultiplier;
        int hitsBefore = s.TargetHits;
        await Throw(aim);
        await Frames(10);
        await Until(2.5, () => s.TargetHits > hitsBefore);
        Check("Lancer : cible touchée", s.TargetHits > hitsBefore, s.LastThrow is ThrowReading r1 ? $"main {r1.HandVelocity.Length():0.0} m/s, balle {r1.Velocity.Length():0.0} m/s, {Line(s, "Cible")}" : "aucun lancer mesuré");
        Check("Lancer : tableau des mesures", s.Readout.Contains("Dernier lancer") && s.Readout.Contains("TENDU"), FirstLines(s.Readout));
        await Frames(8);   // tableau rafraîchi toutes les 0,1 s
        Check("Lancer : verdict en grand devant le joueur", s.VerdictText.Contains("Cible touchée"), $"« {s.VerdictText} »");
        Check("Lancer : objectif suivi", s.Readout.Contains("(1/3)"), FirstLines(s.Readout));
        await Shot("02-lancer-tableau", -35f);
        await Until(6, () => s.Docked(1) != null);
        Check("Lancer : la balle revient sur son socle", s.Docked(1) != null, s.Docked(1) != null ? "socle droit garni" : "socle droit vide après 6 s");
        // Changer d'exercice balle en main : la main se vide et le socle reçoit une balle neuve.
        await Grab();
        bool hadBall = s.Right.HeldBall != null;
        rightAt = new Vector3(0.05f, 1.45f, -0.2f);   // main levée vers le menu, loin des socles, grip toujours fermé
        await Frames(3);
        Pick(VrSandbox.Exercise.Effet);
        await Frames(5);
        s.Right.SimButton("grip_click", false);
        await Frames(3);
        Check("Changement d'exercice balle en main : main vidée, socles garnis", hadBall && s.Right.HeldBall == null && s.Docked(0) != null && s.Docked(1) != null,
            $"balle avant {hadBall}, en main après {s.Right.HeldBall != null}, socles {s.Docked(0) != null}/{s.Docked(1) != null}");

        // 3. Effet : un tir tendu bute sur le pilier (témoin), le poignet qui tourne d'un coup sec le contourne.
        await Shot("03-effet", 0f);
        await Grab();
        from = s.RightPalm.GlobalPosition;
        aim = SandboxPitcher.Solve(from, s.Target.GlobalPosition, 10f, 0) / Assist.SpeedMultiplier;
        hitsBefore = s.TargetHits;
        await Throw(aim);
        await Until(2.0, () => s.TargetHits > hitsBefore);
        Check("Effet : témoin tendu arrêté par le pilier", s.TargetHits == hitsBefore && s.LastThrow is { Curve: false }, s.TargetHits == hitsBefore ? "cible non touchée" : "le tir tendu passe : le pilier ne cache pas la cible");
        await Until(6, () => s.Docked(1) != null);
        await Grab();
        from = s.RightPalm.GlobalPosition;
        hitsBefore = s.TargetHits;
        // L'effet part à droite puis tourne fort à gauche : avec la gravité de La Fosse (×0,3), à 10 m/s la balle finit ~1,5 m à gauche du point visé à 7 m.
        // Comme un joueur, on vise à droite du pilier (11°) et la courbe ramène la balle sur la cible.
        await Throw(aim.Rotated(Vector3.Up, Mathf.DegToRad(-11f)), 4f);
        float crossX = float.NaN;
        await Frames(10, () => { });   // tableau rafraîchi toutes les 0,1 s
        var r2 = s.LastThrow;
        await Until(1.5, () => !float.IsNaN(crossX), () =>
        {
            foreach (var n in GetTree().GetNodesInGroup("balls"))
                if (n is Ball b && !b.IsHeld && b.OwnerPlayerId == VrSandbox.PlayerId)
                {
                    if (b.LinearVelocity.Length() > 3f && b.GlobalPosition.Z < s.Target.GlobalPosition.Z + 0.3f) crossX = b.GlobalPosition.X;
                }
        });
        GD.Print($"[BacASableTest] Effet : passage devant la cible à x = {crossX:0.00} m (cible en x = {s.Target.GlobalPosition.X:0.00}, rayon {SandboxTarget.Radius:0.0} m)");
        Check("Effet : geste reconnu", r2 is { Curve: true }, r2 is ThrowReading t2 ? $"poignet {t2.HandSpin:0.0} rad/s, effet {t2.Curve}" : "aucun lancer");
        Check("Effet : tableau", s.Readout.Contains("EFFET"), FirstLines(s.Readout));
        await Until(2.5, () => s.TargetHits > hitsBefore);
        Check("Effet : la balle contourne le pilier", s.TargetHits > hitsBefore, Line(s, "Cible") ?? "cible manquée");

        // 4. Cloche par-dessus le mur, dans l'anneau au sol.
        Pick(VrSandbox.Exercise.Cloche);
        await Frames(5);
        await Grab();
        from = s.RightPalm.GlobalPosition;
        var ring = s.FloorTarget.GlobalPosition;
        var flatDir = new Vector3(ring.X - from.X, 0, ring.Z - from.Z).Normalized();
        hitsBefore = s.TargetHits;
        await Throw(flatDir * 2.2f + Vector3.Up * 5f);
        await Until(3.5, () => s.TargetHits > hitsBefore);
        Check("Cloche : geste reconnu", s.LastThrow is { Mode: Ball.ModeLob }, s.LastThrow is ThrowReading t3 ? $"mode {t3.Mode}, balle {t3.Velocity.Length():0.0} m/s" : "aucun lancer");
        Check("Cloche : par-dessus le mur, dans l'anneau", s.TargetHits > hitsBefore, Line(s, "Cible") ?? "pas de touche");
        await Shot("04-cloche", 0f);

        // 5. Attraper : grip fermé 0,1 s avant l'arrivée (parfaite), puis 0,6 s avant (trop tôt).
        Pick(VrSandbox.Exercise.Attraper);
        await Frames(5);
        Check("Attraper : prise du match par défaut", !s.EasyGrab, s.EasyGrab ? "prise facile encore active" : "grip seul, au bon moment");
        for (int k = 0; k < 4 && !s.Menu.CenterOf("Viser : main droite").HasValue; k++) { Click("Viser"); await Frames(1); }
        s.Pitcher.Auto = false;
        rightAt = new Vector3(0.3f, 1.3f, -0.45f);
        await Frames(10);
        int caughtBefore = s.Catches;
        await Pitch(s, 0.10);
        Check("Attraper : prise", s.Catches > caughtBefore, Line(s, "grip fermé") ?? Line(s, "Manquée") ?? "rien");
        Check("Attraper : attrape parfaite", s.Perfects > 0, Line(s, "ATTRAPE PARFAITE") ?? "pas parfaite");
        await Shot("05-attraper", -35f);
        s.Right.SimButton("grip_click", false);
        await Frames(40);
        int missesBefore = s.Misses;
        await Pitch(s, 0.6);
        await Until(1.5, () => s.Misses > missesBefore);
        Check("Attraper : grip trop tôt expliqué", s.Misses > missesBefore && (Line(s, "Manquée") ?? "").Contains("trop tôt"), Line(s, "Manquée") ?? "pas de compte rendu");
        Check("Attraper : raté affiché en grand", s.VerdictText.Contains("trop tôt"), $"« {s.VerdictText} »");
        s.Right.SimButton("grip_click", false);
        await Frames(60);

        // 6. Parade : main gauche ouverte devant le visage, tir de palier 0 au visage.
        Pick(VrSandbox.Exercise.Parade);
        await Frames(5);
        s.Pitcher.Auto = false;
        rightAt = new Vector3(0.35f, 0.85f, -0.1f);
        leftAt = new Vector3(-0.05f, headY - 0.18f, -0.4f);
        await Frames(10);
        Check("Parade : garde affichée", s.Readout.Contains("EN GARDE"), FirstLines(s.Readout));
        s.Pitcher.Fire();
        await Until(2, () => s.Parries > 0);
        Check("Parade : balle déviée", s.Parries > 0, Line(s, "Parade") ?? "pas de parade");
        leftAt = new Vector3(-0.3f, 0.95f, -0.15f);

        // 7. Palier : passe alliée attrapée au palier 1, puis lancée.
        Pick(VrSandbox.Exercise.Palier);
        await Frames(5);
        rightAt = new Vector3(0.3f, 1.3f, -0.45f);
        await Frames(10);
        Click("Passe alliée");
        await Frames((int)(SandboxPitcher.WarnSeconds * Engine.PhysicsTicksPerSecond) - 2);
        await CatchIncoming(s, 0.10);
        var heldBall = s.Right.HeldBall;
        Check("Palier : passe alliée au palier 1", heldBall is { Charge: 1 }, heldBall != null ? $"palier {heldBall.Charge}" : "pas de balle");
        await Shot("06-palier", -35f);
        if (heldBall != null)
        {
            from = s.RightPalm.GlobalPosition;
            await Throw(SandboxPitcher.Solve(from, s.Target.GlobalPosition, 10f, 0) / Assist.SpeedMultiplier);
            Check("Palier : lancer chargé mesuré", s.LastThrow is ThrowReading { Charge: 1 } t7 && t7.Velocity.Length() > 1.5f,
                s.LastThrow is ThrowReading t7b ? $"palier {t7b.Charge}, balle {t7b.Velocity.Length():0.0} m/s" : "aucun lancer");
        }

        // 8. Lift : debout 1 s (taille mesurée), accroupi 1,3 s, monte ; lancer d'en haut +1 palier ; « Redescendre ».
        Pick(VrSandbox.Exercise.Lift);
        await Frames(5);
        headY = 1.65f;
        await Frames(70);
        headY = 1.0f;
        await Until(3, () => s.Lift is { IsHigh: true } && s.Deck.Position.Y > 1f);
        Check("Lift : accroupi 1 s sur le rond, le plateau monte", s.Deck.Position.Y > 1f, $"plateau à {s.Deck.Position.Y:0.0} m, {Line(s, "Lift") ?? ""}");
        headY = 1.65f;
        await Frames(10);
        await Shot("07-lift-en-haut", -35f);
        await Grab();
        await Throw(new Vector3(0, 0.5f, -6f));
        Check("Lift : lancer d'en haut, +1 palier", Line(s, "Lancée d'en haut") != null, Line(s, "Lancée d'en haut") ?? "pas de palier gagné");
        Click("Redescendre");
        await Frames(5);
        Check("Lift : redescendre", s.Deck.Position.Y < 0.1f, $"plateau à {s.Deck.Position.Y:0.0} m");

        // 9. Cœurs : deux touches à la poitrine, KO, cœurs rendus 3 s plus tard.
        Pick(VrSandbox.Exercise.Coeurs);
        await Frames(5);
        s.Pitcher.Auto = false;
        rightAt = new Vector3(0.35f, 0.8f, 0.1f);
        leftAt = new Vector3(-0.35f, 0.8f, 0.1f);
        await Frames(10);
        s.Pitcher.Fire();
        await Until(2, () => s.Lives < 2);
        await Frames(30);
        s.Pitcher.Fire();
        await Until(2, () => s.Lives == 0);
        Check("Cœurs : deux touches, KO", s.Lives == 0 && s.Player.Eliminated, $"cœurs {s.Lives}, KO {s.Player.Eliminated}");
        // Les cœurs du gant se mettent à jour à l'image affichée suivante (_Process), pas au pas de physique.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var hearts = s.LeftPalm.GetNodeOrNull<Label3D>("Glove/Coeurs");
        Check("Cœurs : affichés sur la main gauche", hearts != null && hearts.Text == "♡♡", hearts != null ? $"« {hearts.Text} »" : "pas de cœurs sur le gant");
        await Until(VrSandbox.KoSeconds + 0.5, () => s.Lives == 2);
        Check("Cœurs : rendus après le KO", s.Lives == 2 && !s.Player.Eliminated, $"cœurs {s.Lives}");
        leftAt = new Vector3(-0.3f, 0.95f, -0.15f);
        rightAt = new Vector3(0.3f, 0.95f, -0.15f);

        // 10. Vibrations : chaque motif du menu part vers les deux manettes.
        Pick(VrSandbox.Exercise.Vibrations);
        await Frames(5);
        int before = s.HapticRequests;
        int patterns = 0;
        foreach (var name in new[] { "Prise", "Prise d'un tir adverse", "Lancer", "Touché", "KO", "Alerte de tir", "Attrape ratée", "Bord de zone" })
        {
            if (Click(name)) patterns++;
            await Frames(2);
        }
        await Frames(150);
        Check("Vibrations : 8 motifs", patterns == 8 && s.HapticRequests - before >= 2 * 8, $"{patterns} motifs, {s.HapticRequests - before} impulsions");
        Check("Vibrations : force réglée lisible", s.Readout.Contains("Force réglée"), FirstLines(s.Readout));
        await Shot("08-vibrations", 30f);

        GD.Print(ok ? "[BacASableTest] TOUT OK" : $"[BacASableTest] À REVOIR ({fails} échec(s))");
        GetTree().Quit(ok ? 0 : 1);
    }

    /// <summary>Tir du lanceur vers la main droite ; grip fermé <paramref name="lead"/> s avant l'arrivée prévue.</summary>
    async Task Pitch(VrSandbox s, double lead)
    {
        s.Pitcher.Fire();
        await CatchIncoming(s, lead);
    }

    async Task CatchIncoming(VrSandbox s, double lead)
    {
        bool pressed = false;
        await Until(2.5, () => s.Right.HeldBall != null, () =>
        {
            if (pressed) return;
            foreach (var n in GetTree().GetNodesInGroup("balls"))
            {
                if (n is not Ball b || b.IsHeld || b.OwnerTeam < 0 || b.LinearVelocity.Length() < 2f) continue;
                float d = b.GlobalPosition.DistanceTo(s.RightPalm.GlobalPosition);
                if (d < b.LinearVelocity.Length() * lead) { s.Right.SimButton("grip_click", true); pressed = true; return; }
            }
        });
    }

    static string? Line(VrSandbox s, string start)
    {
        foreach (var l in s.Log) if (l.Contains(start)) return l;
        return null;
    }

    static string FirstLines(string text) => text.Replace("\n", " | ");
}
