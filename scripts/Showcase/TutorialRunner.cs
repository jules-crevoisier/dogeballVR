using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Tuto de 30 s en 6 étapes courtes, texte en grand dans le monde, chacune validée par l'action et passable :
/// ① ramasse la balle sur le plot ② regarde le mannequin cible et arme le bras (le cercle s'allume) ③ garde le bras en arrière (anneaux)
/// ④ lance → touche ⑤ un bot te lance une balle : ferme la main au dernier moment (indicateur de timing)
/// ⑥ « Tu l'as attrapée : renvoie-la, CONTRE ! » puis « Place au match ! ». Le mannequin est un vrai bot adverse immobile.
/// Une étape qu'on ne réussit pas se passe d'elle-même (StepMaxSeconds) : le patron ne reste jamais coincé.
/// </summary>
public partial class TutorialRunner : Node3D
{
    public event Action? Finished;

    /// <summary>Intitulés des étapes (le texte affiché, voix annonceur : clé « tuto_N »).</summary>
    public static readonly string[] Steps =
    {
        "Ramasse la balle sur le plot",
        "Regarde le mannequin et arme le bras\n(main en arrière, au-dessus de la taille)",
        "Garde le bras en arrière :\nles anneaux montent",
        "Lance vers le mannequin !",
        "Un bot te lance une balle :\nferme la main au dernier moment",
        "Tu l'as attrapée !\nRenvoie-la : CONTRE !",
    };

    static readonly string[] SalonSteps =
    {
        "Serre la poignée près de la balle",
        "Regarde la cible et tiens une gâchette",
        "Garde la gâchette enfoncée pour charger",
        "Relâche la gâchette pour lancer",
        "Serre la poignée juste avant l’impact",
        "Contre ! Appuie et relâche la gâchette",
    };

    public int Step { get; private set; } = -1;
    public bool Done { get; private set; }
    Main game = null!;
    Player? human, dummy;
    Label3D? text, sub, indicator;
    VrButton3D? skip;
    MeshInstance3D? plot, ringBall, ringTarget;
    Ball? ball;
    double stepT0, armedSince = -1, doneAt = -1, thrownAt = -1;
    bool hitDummy, humanHit, humanCaught, counterDone;
    int tries;
    float anchorYaw; double offAxisSince = -1;

    public override void _Ready()
    {
        game = Main.Instance!;
        human = game.Human;
        foreach (var p in game.Players) if (p.Team != human?.Team) { dummy = p; break; }
        if (human == null || dummy == null) { Finish(); return; }

        var mark = game.Arena!.StartMark(human.Team, human.Slot);
        var toDummy = new Vector3(0, 0, Tuning.C.Tuto.TargetDistance * (mark.Z < 0 ? 1f : -1f));
        // Mannequin : un adversaire immobile, en face (même bande de départ : aucun décor entre les deux).
        dummy.Teleport(mark + toDummy + new Vector3(0, dummy.StandingHeight, 0));
        // Plot d'entraînement devant le joueur (est pour l'orange, ouest pour le bleu).
        float dir = human.Team == Team.Orange ? 1f : -1f;
        var plotPos = mark + new Vector3(0.85f * dir, 0, 0);
        plot = new MeshInstance3D { Name = "PlotTuto", Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.2f, Height = 1.0f, RadialSegments = 12 }, Position = plotPos + new Vector3(0, 0.5f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("3b2a1c") } };
        AddChild(plot);
        ringBall = MakeRing(new Color("ffd24a"), 0.22f);
        ringTarget = MakeRing(TeamColors.Of(human.Team), 0.42f);
        AddChild(ringBall); AddChild(ringTarget);

        text = new Label3D { FontSize = 110, PixelSize = 0.0016f, OutlineSize = 18, Modulate = Colors.White, OutlineModulate = new Color("120a04"), LineSpacing = 6f };
        sub = new Label3D { FontSize = 56, PixelSize = 0.0014f, OutlineSize = 10, Modulate = new Color("ffd24a"), OutlineModulate = Colors.Black };
        indicator = new Label3D { FontSize = 140, PixelSize = 0.0018f, OutlineSize = 22, Modulate = Colors.White, OutlineModulate = Colors.Black, Visible = false };
        AddChild(text); AddChild(sub); AddChild(indicator);
        skip = new VrButton3D { Id = "passer", Text = "Passer ▸", Size = new Vector2(0.4f, 0.13f), Tint = new Color("5a6b7a"), Pressed = () => Advance(true) };
        AddChild(skip);

        GameEvents.Hit += OnHit;
        GameEvents.Caught += OnCaught;
        GameEvents.BallThrown += OnThrown;
        GameEvents.CounterHit += OnCounterHit;
        var f = -human.Head.Basis.Z; anchorYaw = Mathf.Atan2(-f.X, -f.Z);
        EnterStep(0);
    }

    public override void _ExitTree()
    {
        GameEvents.Hit -= OnHit; GameEvents.Caught -= OnCaught; GameEvents.BallThrown -= OnThrown; GameEvents.CounterHit -= OnCounterHit;
    }

    static MeshInstance3D MakeRing(Color c, float r)
    {
        var m = new StandardMaterial3D { AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = 1.6f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        return new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = r * 0.88f, OuterRadius = r, Rings = 24, RingSegments = 6 }, MaterialOverride = m, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    // ------------------------------------------------------------------ événements
    void OnHit(Player victim, Player? by, Ball b, Vector3 at)
    {
        if (victim == dummy && by == human) hitDummy = true;
        if (victim == human) humanHit = true;
    }
    void OnCaught(Player p, Player? from, Ball b, bool perfect, bool pass) { if (p == human) humanCaught = true; }
    void OnThrown(Ball b, Player by, Player? target, int tier, bool pass, bool counter)
    {
        if (by == human) { thrownAt = GameClock.Now; if (counter) counterDone = true; }
    }
    void OnCounterHit(Player by, Player victim) { if (by == human) counterDone = true; }

    // ------------------------------------------------------------------ étapes
    Vector3 BallSpot() => human == null ? Vector3.Zero : new Vector3(plot!.Position.X, 1.09f, plot.Position.Z);

    void EnsureBallOnPlot()
    {
        if (ball == null || !GodotObject.IsInstanceValid(ball)) ball = Ball.Spawn(game, BallSpot());
        if (ball.IsFree || ball.State == BallState.Loose) ball.PlaceOnPad(BallSpot());
    }

    void EnterStep(int s)
    {
        Step = s; stepT0 = GameClock.Now; doneAt = -1; armedSince = -1; thrownAt = -1;
        hitDummy = humanHit = humanCaught = counterDone = false;
        var drv = dummy?.Driver as BotDriver;
        if (drv != null) { drv.ForcedTarget = null; drv.PhaseOverride = null; }
        if (text != null) text.Text = $"{s + 1}/6   {(human?.Arcade == true ? SalonSteps[s] : Steps[s])}";
        GameEvents.RaiseAnnounce($"tuto_{s + 1}");
        switch (s)
        {
            case 0: case 1: case 2: case 3:
                if (s == 0 || (human!.HeldBall == null)) EnsureBallOnPlot();
                break;
            case 4:
                if (human!.Arcade && human.HeldBall != null) human.DropBall();
                // Le bot ramasse une balle posée près de lui, vise l'humain et lance (vrai bot, compétence basse).
                var b = Ball.Spawn(game, new Vector3(dummy!.Head.Origin.X + 0.45f * (human!.Team == Team.Orange ? 1f : -1f), 1.09f, dummy.Head.Origin.Z));
                b.PlaceOnPad(b.GlobalPosition);
                dummyBall = b;
                if (drv != null) { drv.ForcedTarget = human; drv.PhaseOverride = MatchPhase.Playing; drv.SkillOverride = 0.3f; }
                break;
            case 5:
                if (drv != null) { drv.PhaseOverride = null; drv.ForcedTarget = null; }
                break;
        }
    }
    Ball? dummyBall;

    /// <summary>Étape suivante (<paramref name="skipped"/> : bouton « Passer » ou délai dépassé).</summary>
    public void Advance(bool skipped = false)
    {
        if (Done) return;
        if (Step >= 5) { Finish(); return; }
        EnterStep(Step + 1);
    }

    void Finish()
    {
        if (Done) return;
        Done = true;
        GameEvents.RaiseAnnounce("tuto_fin");
        var drv = dummy?.Driver as BotDriver;
        if (drv != null) { drv.ForcedTarget = null; drv.PhaseOverride = null; drv.SkillOverride = null; }
        foreach (var b in new List<Ball>(Ball.All)) if (b.Kind == BallKind.Normal && b.GetParent() == game && b.State is BallState.OnPad or BallState.Loose or BallState.Floating) b.Despawn();
        Finished?.Invoke();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Done || human == null || text == null) return;
        double now = GameClock.Now;
        double dt = now - stepT0;
        PlacePanel(now);
        ringBall!.Visible = Step == 0 && ball != null && GodotObject.IsInstanceValid(ball) && ball.State is BallState.OnPad or BallState.Floating or BallState.Loose;
        if (ringBall.Visible) ringBall.GlobalPosition = ball!.GlobalPosition;
        ringBall.Scale = Vector3.One * (1f + 0.12f * Mathf.Sin((float)now * 6f));
        ringBall.RotationDegrees = new Vector3(90, 0, 0);
        ringTarget!.Visible = Step is 1 or 2 or 3 && dummy != null;
        if (ringTarget.Visible) { ringTarget.GlobalPosition = dummy!.Head.Origin + new Vector3(0, 0.55f, 0); ringTarget.RotationDegrees = new Vector3(90, 0, 0); }
        indicator!.Visible = false;
        sub!.Text = "";

        if (doneAt > 0) { if (now >= doneAt) { if (Step >= 5) Finish(); else Advance(); } return; }

        bool ok = false;
        switch (Step)
        {
            case 0: ok = human.HeldBall != null; break;
            case 1:
                ok = human.Armed && human.LockTarget == dummy;
                sub.Text = human.Arcade ? "Tourne la tête vers la cible" : human.Armed ? "Bien armé : regarde le mannequin" : "";
                break;
            case 2:
                if (human.Armed) { if (armedSince < 0) armedSince = now; } else armedSince = -1;
                ok = armedSince > 0 && now - armedSince >= Tuning.C.Tuto.ArmHold && human.ChargeTier >= 1;
                sub.Text = human.Armed ? $"Anneaux : {human.ChargeTier}/{Tuning.C.Throw.ChargeMaxTier}" : "";
                break;
            case 3:
                ok = hitDummy;
                if (!ok && thrownAt > 0 && now - thrownAt > 2.8)
                {
                    // raté : on repose la balle et on recommence (deux essais), puis on passe
                    thrownAt = -1;
                    if (++tries < 3) { text.Text = "Raté, pas grave : essaie encore"; EnsureBallOnPlot(); stepT0 = now; }
                    else ok = true;
                }
                break;
            case 4:
                ok = humanCaught;
                UpdateCatchIndicator();
                if (humanHit)
                {
                    humanHit = false;
                    if (++tries < 5) { text.Text = "Raté ! Ferme la main plus tard"; if (dummyBall != null && GodotObject.IsInstanceValid(dummyBall)) dummyBall.PlaceOnPad(new Vector3(dummy!.Head.Origin.X + 0.45f * (human.Team == Team.Orange ? 1f : -1f), 1.09f, dummy.Head.Origin.Z)); stepT0 = now; }
                    else ok = true;
                }
                break;
            case 5:
                ok = counterDone || dt > Tuning.C.Throw.CounterWindow + 1.5;
                break;
        }
        // Délai dépassé : l'étape se passe d'elle-même (jamais coincé).
        if (!ok && dt > Tuning.C.Tuto.StepMaxSeconds * 1.8) ok = true;
        if (ok)
        {
            text.Text = Step == 5 ? "Place au match !" : text.Text;
            sub.Text = Step == 5 ? "" : "Bien joué !";
            doneAt = now + Tuning.C.Tuto.StepDoneSeconds;
            if (Step == 5) GameEvents.RaiseAnnounce("tuto_fin");
        }
    }

    /// <summary>Indicateur de timing de l'étape 5 : « attends » puis « FERME ! » dans la fenêtre de 0,45 s, doré à moins de 0,2 s.</summary>
    void UpdateCatchIndicator()
    {
        foreach (var b in Ball.All)
        {
            if (b.State != BallState.Flying || b.LastThrower == null || b.LastThrower.Team == human!.Team) continue;
            float speed = Mathf.Max(0.5f, b.Velocity.Length());
            float eta = Mathf.Max(0f, ((human.Torso - b.GlobalPosition).Length() - 0.3f) / speed);
            indicator!.Visible = true;
            if (eta > Tuning.C.Defense.Window) { indicator.Text = "Attends…"; indicator.Modulate = new Color("9fb4c8"); }
            else if (eta > Tuning.C.Defense.Perfect) { indicator.Text = "FERME !"; indicator.Modulate = new Color("46e06b"); }
            else { indicator.Text = "MAINTENANT !"; indicator.Modulate = new Color("ffd24a"); }
            return;
        }
    }

    void PlacePanel(double now)
    {
        var head = human!.Head;
        var f = -head.Basis.Z; float yaw = Mathf.Atan2(-f.X, -f.Z);
        float diff = Mathf.Abs(Mathf.AngleDifference(anchorYaw, yaw));
        if (diff > Mathf.DegToRad(50f)) { if (offAxisSince < 0) offAxisSince = now; if (now - offAxisSince > 1.2) { anchorYaw = yaw; offAxisSince = -1; } }
        else offAxisSince = -1;
        if (now - stepT0 < 0.5 && Step == 0) anchorYaw = yaw;     // le suivi du casque se stabilise : on se cale sur le regard
        var fwd = new Basis(Vector3.Up, anchorYaw) * Vector3.Forward;
        float d = Tuning.C.Tuto.PanelDistance;
        var center = new Vector3(head.Origin.X, head.Origin.Y, head.Origin.Z);
        Place(text!, center + fwd * d + new Vector3(0, 0.30f, 0), center);
        Place(sub!, center + fwd * d + new Vector3(0, -0.02f, 0), center);
        Place(indicator!, center + fwd * d + new Vector3(0, -0.2f, 0), center);
        var right = new Basis(Vector3.Up, anchorYaw) * Vector3.Right;
        Place(skip!, center + fwd * (d - 0.15f) + right * 0.55f + new Vector3(0, -0.35f, 0), center);
    }

    static void Place(Node3D n, Vector3 pos, Vector3 look)
    {
        n.GlobalPosition = pos;
        var away = pos + (pos - new Vector3(look.X, pos.Y, look.Z));
        if ((away - pos).LengthSquared() > 1e-4f) n.LookAt(away, Vector3.Up);
    }
}
