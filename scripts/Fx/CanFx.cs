using Godot;

namespace EvaArene;

/// <summary>
/// Retours de la canette à lancer (Ball.Can.cs) : clapotis et vibration à chaque secousse, « pschitt » de mousse sur la
/// cible (mot de BD, jet de mousse de la couleur de la canette, vibration des deux mains de la cible et de la main du
/// lanceur), gros geyser pour une canette secouée. La foule du Quartier applaudit l'équipe du lanceur.
/// </summary>
public partial class CanFx : Node3D
{
    readonly RandomNumberGenerator rng = new() { Seed = 4242 };

    /// <summary>Jets de mousse déclenchés (tests).</summary>
    public int Bursts { get; private set; }
    public int Shakes { get; private set; }

    static int spawnHints, holdHints;

    public override void _EnterTree()
    {
        Ball.CanBurst += OnBurst;
        Ball.CanShaken += OnShaken;
        GameEvents.BallSpawned += OnSpawned;
        GameEvents.BallPicked += OnPicked;
    }

    public override void _ExitTree()
    {
        Ball.CanBurst -= OnBurst;
        Ball.CanShaken -= OnShaken;
        GameEvents.BallSpawned -= OnSpawned;
        GameEvents.BallPicked -= OnPicked;
    }

    // Découverte : les premières fois, un conseil au casque quand une canette sort, puis quand on la tient.
    void OnSpawned(Ball b)
    {
        if (b.Kind != BallKind.Can || spawnHints >= Tuning.C.Can.HintTimes) return;
        spawnHints++;
        MatchOverlay.Message(Tuning.C.Can.HintSpawn, ArenaUi.Gold, Tuning.C.Can.HintSeconds);
    }

    void OnPicked(Ball b, Player p)
    {
        if (b.Kind != BallKind.Can || !p.IsHuman || holdHints >= Tuning.C.Can.HintTimes) return;
        holdHints++;
        MatchOverlay.Message(Tuning.C.Can.HintHold, ArenaUi.Gold, Tuning.C.Can.HintSeconds);
    }

    void OnShaken(Ball can, float level)
    {
        Shakes++;
        string[] v = { "gag_secoue", "gag_secoue_2", "gag_secoue_3" };
        AudioDirector.Current?.Play3D(v[rng.RandiRange(0, 2)], can.GlobalPosition, -6f + 4f * level, 0.9f + 0.3f * level, 0.05f);
        // au passage à « prête », la double vibration pleine de Ball.AddShake reste seule
        if (can.Holder is { IsHuman: true } && !can.Shaken)
            Haptics.Sink?.Invoke((int)can.HolderHand, 0.25f + 0.45f * level, 0.04f);
        if (can.Shaken)
            AudioDirector.Current?.Play3D("gag_pschitt_2", can.GlobalPosition, -14f, 1.6f, 0.2f);   // petit sifflement : elle est prête
    }

    void OnBurst(Ball can, Player? victim, Vector3 at, bool shaken, int stunned)
    {
        Bursts++;
        var C = Tuning.C.Can;
        // explosion en main : la mousse part de la main, et personne n'est fêté
        bool inHand = victim != null && can.Holder == victim;
        var thrower = inHand ? null : can.LastThrower;
        var where = victim != null && !victim.IsGhost && !inHand ? victim.HeadPos + Vector3.Up * 0.12f : at;
        // la victime au casque voit la mousse lui arriver dessus, juste devant les yeux
        if (victim != null && !inHand && Gags.IsViewer(victim)) where = victim.HeadPos + victim.Gaze.Normalized() * 0.35f;
        AudioDirector.Current?.Play3D(shaken ? "gag_geyser" : (rng.Randf() < 0.5f ? "gag_pschitt" : "gag_pschitt_2"), where,
            shaken ? 0f : -3f, rng.RandfRange(0.95f, 1.06f), 0.05f);
        Foam(where, can.CanColor, shaken);
        if (victim != null && victim.IsHuman) Haptics.Sink?.Invoke(-1, shaken ? 1f : 0.7f, shaken ? 0.45f : 0.25f);
        if (thrower != null && thrower.IsHuman && thrower != victim) Haptics.Sink?.Invoke(-1, 0.4f, 0.08f);
        // pas de mot collé au casque de la victime ; la foule du Quartier fête l'équipe du lanceur
        if (victim == null || !Gags.IsViewer(victim)) Word(where, shaken ? C.ShakenWord : C.Word, can.CanColor);
        if (thrower != null && stunned > 0 && GetTree()?.Root.FindChild("Public", true, false) is Crowd crowd) crowd.Exult(thrower.Team);
    }

    /// <summary>Jet de mousse : gouttes blanches et de la couleur de la canette, qui montent puis retombent.</summary>
    void Foam(Vector3 at, Color tint, bool big)
    {
        var p = new CpuParticles3D
        {
            Emitting = false, OneShot = true, Amount = big ? 90 : 40, Lifetime = big ? 1.1f : 0.8f, Explosiveness = 0.85f,
            Direction = Vector3.Up, Spread = big ? 40f : 28f, InitialVelocityMin = big ? 3.5f : 2.2f, InitialVelocityMax = big ? 6f : 3.6f,
            Gravity = new Vector3(0, -9.8f, 0), ScaleAmountMin = 0.6f, ScaleAmountMax = 1.4f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = big ? 0.25f : 0.08f,
            Mesh = new SphereMesh { Radius = 0.025f, Height = 0.05f, RadialSegments = 6, Rings = 3 },
            ColorRamp = new Gradient { Colors = new[] { Colors.White, tint.Lightened(0.35f), new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 0.5f, 1f } },
        };
        p.MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        var n = new FxNode { Duration = 1.6f };
        AddChild(n);
        n.GlobalPosition = at;
        n.AddChild(p);
        p.Emitting = true;
    }

    void Word(Vector3 at, string text, Color tint)
    {
        var col = tint.Lightened(0.3f);
        var l = FxKit.MakeLabel(text, col, 128, Tuning.C.Gags.HitWordPixel * 1.2f, 32);
        l.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        l.NoDepthTest = !Main.VrActive;
        l.RenderPriority = 10;
        var n = new FxNode { Duration = 1f };
        AddChild(n);
        var start = at + Vector3.Up * 0.35f;
        n.GlobalPosition = start;
        n.AddChild(l);
        float tilt = rng.RandfRange(-0.3f, 0.3f);
        n.Tick = (nd, k) =>
        {
            float s = k < 0.12f ? Mathf.Lerp(0.2f, 1.35f, k / 0.12f) : k < 0.25f ? Mathf.Lerp(1.35f, 1f, (k - 0.12f) / 0.13f) : 1f;
            nd.GlobalPosition = start + Vector3.Up * (0.4f * k);
            l.Scale = Vector3.One * s;
            l.RotationDegrees = new Vector3(0, 0, Mathf.RadToDeg(tilt));
            float a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
            l.Modulate = new Color(col.R, col.G, col.B, a);
            l.OutlineModulate = new Color(0.03f, 0.03f, 0.05f, a);
        };
    }
}
