using Godot;

namespace EvaArene;

/// <summary>
/// Présentation d'une balle (nœud enfant de la <see cref="Ball"/>, ajouté sur GameEvents.BallSpawned). Lit seulement l'état public de la balle :
/// traînée par palier et vitesse, 0/1/2 anneaux tournants, flamme au palier 3, sifflement de plus en plus aigu, liseré à la couleur
/// de l'équipe du porteur/lanceur, cadenas gris hachuré + halo du réservataire, clignotement anti-attente, mèche et bip de la bombe.
/// Le palier se lit par la FORME et le son, jamais par la couleur (réservée aux équipes).
/// </summary>
public partial class BallFx : Node3D
{
    public Ball Ball = null!;

    // Parties visibles
    public Node3D Visual = null!;
    public TrailRibbon Trail = null!;
    public MeshInstance3D? Body;
    public MeshInstance3D Rim = null!;
    public readonly MeshInstance3D[] Rings = new MeshInstance3D[2];
    public CpuParticles3D Flame = null!;
    public CpuParticles3D Sparks = null!;
    public MeshInstance3D Halo = null!;
    public Sprite3D Padlock = null!;
    AudioStreamPlayer3D whistle = null!, beep = null!, fuseLoop = null!;
    StandardMaterial3D? bodyMat;
    ShaderMaterial rimMat = null!;
    StandardMaterial3D haloMat = null!;
    StandardMaterial3D[] ringMat = new StandardMaterial3D[2];

    double frozenUntil;
    float ringAngle;
    double nextBeep;
    bool bodyMine;

    /// <summary>Palier effectif montré : celui de la balle, ou la charge en cours si elle est armée en main.</summary>
    public int Tier { get; private set; }
    public bool IsFrozen => GameClock.Now < frozenUntil;

    /// <summary>Retrouve la présentation d'une balle (ou null).</summary>
    public static BallFx? Of(Ball b) => b.GetNodeOrNull<BallFx>("BallFx");

    /// <summary>Ajoute la présentation à une balle fraîchement créée.</summary>
    public static BallFx Attach(Ball b)
    {
        var existing = Of(b);
        if (existing != null) return existing;
        var fx = new BallFx { Name = "BallFx", Ball = b };
        b.AddChild(fx);
        return fx;
    }

    /// <summary>Arrêt sur image de la balle et de sa traînée seulement (jamais de la caméra ni du temps de jeu).</summary>
    public void Freeze(float seconds)
    {
        frozenUntil = GameClock.Now + seconds;
        Trail.Freeze(true);
    }

    public override void _Ready()
    {
        Visual = new Node3D { Name = "Visuel", TopLevel = true };
        AddChild(Visual);
        float r = Ball.Radius;
        bool bomb = Ball.Kind == BallKind.Bomb;

        // Corps : seulement si le lot « cœur de jeu » n'en a pas déjà posé un.
        bool hasMesh = false;
        foreach (var c in Ball.GetChildren()) if (c is MeshInstance3D) hasMesh = true;
        if (!hasMesh)
        {
            bodyMat = FxKit.Flat(bomb ? new Color(0.12f, 0.12f, 0.14f) : new Color(1f, 0.97f, 0.88f));
            bodyMat.CullMode = BaseMaterial3D.CullModeEnum.Back;
            Body = new MeshInstance3D { Name = "FxCorps", Mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 20, Rings = 10 }, MaterialOverride = bodyMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            Visual.AddChild(Body);
            bodyMine = true;
        }

        rimMat = FxKit.Rim(Colors.White, 1.6f);
        Rim = new MeshInstance3D { Name = "Liseré", Mesh = new SphereMesh { Radius = r * 1.22f, Height = r * 2.44f, RadialSegments = 20, Rings = 10 }, MaterialOverride = rimMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        Visual.AddChild(Rim);

        for (int i = 0; i < 2; i++)
        {
            ringMat[i] = FxKit.Additive(Colors.White);
            Rings[i] = new MeshInstance3D
            {
                Name = "Anneau" + (i + 1), Mesh = new TorusMesh { InnerRadius = r * (2.0f + i * 0.45f), OuterRadius = r * (2.0f + i * 0.45f) + 0.012f, Rings = 28, RingSegments = 5 },
                MaterialOverride = ringMat[i], Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            Visual.AddChild(Rings[i]);
        }

        Flame = FxKit.Particles(18, 0.4f, new Color(1f, 0.95f, 0.8f, 0.9f), Colors.White, 0.22f, false, 0.2f, 0.7f, 40f, new Vector3(0, 2.2f, 0));
        Flame.Name = "Flamme";
        Visual.AddChild(Flame);
        Sparks = FxKit.Particles(14, 0.35f, new Color(1f, 0.9f, 0.5f, 1f), new Color(1f, 0.6f, 0.2f), 0.06f, false, 0.6f, 1.6f, 180f, new Vector3(0, -2f, 0));
        Sparks.Name = "Etincelles";
        Visual.AddChild(Sparks);

        haloMat = FxKit.Additive(Colors.White, FxKit.SoftDot());
        haloMat.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
        Halo = new MeshInstance3D { Name = "Halo", Mesh = new QuadMesh { Size = new Vector2(0.7f, 0.7f) }, MaterialOverride = haloMat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        Visual.AddChild(Halo);

        Padlock = new Sprite3D { Name = "Cadenas", Texture = FxKit.Padlock(), PixelSize = 0.0018f, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Shaded = false, Visible = false, Position = new Vector3(0, 0.22f, 0) };
        Visual.AddChild(Padlock);

        Trail = new TrailRibbon { Name = "Trainee" };
        AddChild(Trail);

        whistle = MakePlayer("Sifflement", "sifflement_vol", -9f, 20f);
        beep = MakePlayer("Bip", "bombe_bip", -2f, 25f);
        fuseLoop = MakePlayer("Meche", "meche", -14f, 12f);
        Visual.GlobalPosition = Ball.GlobalPosition;
    }

    AudioStreamPlayer3D MakePlayer(string name, string sound, float db, float maxDist)
    {
        var p = new AudioStreamPlayer3D { Name = name, Stream = AudioBank.Get(sound), VolumeDb = db, MaxDistance = maxDist, UnitSize = 4f, Bus = AudioDirector.BusSfx };
        Visual.AddChild(p);
        return p;
    }

    public override void _Process(double delta)
    {
        if (Ball == null || !GodotObject.IsInstanceValid(Ball)) return;
        double now = GameClock.Now;
        bool frozen = now < frozenUntil;
        if (!frozen && Trail.Frozen) Trail.Freeze(false);
        bool inPipe = Ball.State == BallState.InPipe;
        Visual.Visible = !inPipe;
        if (!frozen) Visual.GlobalPosition = Ball.GlobalPosition;

        // palier montré
        int tier = Ball.Tier;
        var holder = Ball.State == BallState.Held ? Ball.Holder : null;
        if (holder != null && holder.Armed) tier = Mathf.Max(tier, holder.ChargeTier);
        if (Ball.Kind == BallKind.Bomb) tier = Mathf.Min(tier, 0);
        Tier = Mathf.Clamp(tier, 0, 3);

        Team? team = Ball.OwnerTeam ?? Ball.LastThrower?.Team;
        bool owned = Ball.State is BallState.Held or BallState.Flying;
        Color col = FxKit.TeamColor(owned ? team : null);
        bool flying = Ball.State == BallState.Flying;
        if (flying && Ball.IsPass) col = new Color("39ffbf");
        else if (flying && Ball.Bend != 0) col = new Color("d976ff");
        float speed = flying ? Ball.Velocity.Length() : 0f;
        float flash = FxKit.Flash;

        // Liseré d'équipe + clignotement d'anti-attente (6 s en main)
        float rimStrength = owned ? 1.1f : 0.3f;
        bool blinking = holder != null && now - Ball.HeldSince >= Tuning.C.Match.HoldWarnAfter;
        float blinkOn = 0f;
        if (blinking)
        {
            float hz = Tuning.C.Feel.ReduceFlashes ? 2f : 6f;
            blinkOn = Mathf.Sin((float)now * hz * Mathf.Tau) > 0f ? 1f : 0f;
            rimStrength += blinkOn * 1.6f * (Tuning.C.Feel.ReduceFlashes ? 0.5f : 1f);
        }
        rimMat.SetShaderParameter("color", col);
        rimMat.SetShaderParameter("strength", rimStrength);
        if (bodyMine && bodyMat != null)
        {
            Color baseC = Ball.Kind == BallKind.Bomb ? new Color(0.12f, 0.12f, 0.14f) : new Color(1f, 0.97f, 0.88f);
            bodyMat.AlbedoColor = blinkOn > 0f ? baseC.Lerp(FxKit.Lime, 0.7f * (Tuning.C.Feel.ReduceFlashes ? 0.5f : 1f)) : baseC;
        }

        // Anneaux : 0/1/2 selon le palier (forme), qui tournent
        int rings = Mathf.Min(Tier, 2);
        ringAngle += frozen ? 0f : (float)delta * Mathf.Tau * 2.2f;
        for (int i = 0; i < 2; i++)
        {
            Rings[i].Visible = i < rings;
            if (i >= rings) continue;
            ringMat[i].AlbedoColor = new Color(col.R, col.G, col.B, 0.95f);
            var tilt = Basis.FromEuler(new Vector3(i == 0 ? 1.15f : -0.5f, 0, i == 0 ? 0f : 1.0f));
            Rings[i].Basis = tilt * new Basis(Vector3.Up, ringAngle * (i == 0 ? 1f : -1.4f));
        }

        // Flamme au palier 3
        bool flame = Tier >= 3 && (flying || holder != null);
        if (Flame.Emitting != flame) Flame.Emitting = flame;
        if (flame)
        {
            Flame.ColorRamp = new Gradient { Colors = new[] { new Color(1f, 0.97f, 0.85f, 0.9f * Mathf.Max(flash, 0.5f)), new Color(col.R, col.G, col.B, 0.55f), new Color(col.R, col.G, col.B, 0f) }, Offsets = new[] { 0f, 0.35f, 1f } };
        }

        // Traînée : plus longue par palier et par vitesse
        Trail.Color = col;
        Trail.Heat = Tier >= 2 ? (Tier >= 3 ? 1f : 0.55f) : 0f;
        Trail.Width = 0.085f + 0.022f * Tier;
        float speedK = Mathf.Clamp(speed / 12f, 0.55f, 1.4f);
        Trail.Lifetime = (0.17f + 0.085f * Tier) * speedK;
        if (flying && speed > 3.5f) Trail.Push(Ball.GlobalPosition);

        // Sifflement de vol : plus aigu avec le palier et la vitesse
        if (flying && !frozen)
        {
            if (!whistle.Playing) whistle.Play();
            whistle.PitchScale = Mathf.Lerp(0.75f, 2.0f, Mathf.Clamp(Tier / 3f * 0.65f + speed / 17f * 0.35f, 0f, 1f));
            whistle.VolumeDb = Mathf.Lerp(-18f, -6f, Mathf.Clamp(speed / 14f, 0f, 1f));
        }
        else if (whistle.Playing) whistle.Stop();

        // Halo : réservée (couleur du réservataire) ou balle verrouillée qui arrive chez un humain
        bool reserved = Ball.IsFree && Ball.ReservedFor != null && now < Ball.ReservedUntil;
        bool incoming = flying && Ball.Target != null && Ball.Target.IsHuman;
        // Toute balle en vol porte un halo léger à la couleur du lanceur : on la suit dans un décor chargé (revue 4).
        bool airborne = flying && Ball.LastThrower != null;
        Halo.Visible = reserved || incoming || airborne;
        if (reserved)
        {
            var c = FxKit.TeamColor(Ball.ReservedFor!.Team);
            haloMat.AlbedoColor = new Color(c.R, c.G, c.B, 0.55f);
            Halo.Scale = Vector3.One * (1f + (Tuning.C.Feel.ReduceFlashes ? 0f : 0.1f * Mathf.Sin((float)now * 6f)));
        }
        else if (incoming)
        {
            var c = FxKit.TeamColor(Ball.LastThrower?.Team);
            haloMat.AlbedoColor = new Color(c.R, c.G, c.B, 0.35f * Mathf.Max(flash, 0.5f));
            Halo.Scale = Vector3.One * 1.4f;
        }
        else if (airborne)
        {
            var c = FxKit.TeamColor(Ball.LastThrower?.Team);
            haloMat.AlbedoColor = new Color(c.R, c.G, c.B, 0.4f);
            Halo.Scale = Vector3.One * 1.15f;
        }
        // cadenas : seulement pour ceux qui n'ont pas la réservation (le réservataire voit juste le halo)
        var human = Player.All.Find(p => p.IsHuman);
        Padlock.Visible = reserved && Ball.ReservedFor != human;

        // Bombe : mèche qui crépite et bip qui accélère
        bool lit = Ball.Kind == BallKind.Bomb && Ball.Fuse >= 0f;
        if (Sparks.Emitting != lit) Sparks.Emitting = lit;
        Sparks.Position = new Vector3(0, Ball.Radius, 0);
        if (lit)
        {
            if (!fuseLoop.Playing) fuseLoop.Play();
            float frac = Mathf.Clamp(Ball.Fuse / Mathf.Max(Tuning.C.Items.BombFuse, 0.1f), 0f, 1f);
            if (now >= nextBeep)
            {
                nextBeep = now + Mathf.Lerp(0.09f, 0.55f, frac);
                beep.PitchScale = 1f + (1f - frac) * 0.7f;
                beep.Play();
                rimMat.SetShaderParameter("strength", 2.5f * flash);
            }
        }
        else if (fuseLoop.Playing) fuseLoop.Stop();
    }
}
