using Godot;

namespace DogeballVR.Visual;

/// <summary>Onde de choc multicouche de la balle bombe : flash doré, bulle d'onde, étincelles radiaires et fumée stylisée (0,5 s).</summary>
public partial class Explosion : MeshInstance3D
{
    const float Life = 0.45f;
    static GradientTexture2D? glowTex;
    public static void ClearCache() => glowTex = null;

    double age;
    StandardMaterial3D material = null!;
    float radius;

    public static void Spawn(Node parent, Vector3 position, float radius)
    {
        if (DisplayServer.GetName() == "headless") return;
        var e = new Explosion { radius = radius, Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 12 } };
        e.material = Materials.Additive(new Color(1f, 0.72f, 0.18f, 0.52f));
        e.MaterialOverride = e.material;
        parent.AddChild(e);
        e.GlobalPosition = position;
        e.Scale = Vector3.One * 0.25f;
        GroundRing.Spawn(parent, new Vector3(position.X, 0.06f, position.Z), radius);

        // Cœur incandescent rapide
        glowTex ??= new GradientTexture2D
        {
            Gradient = new Gradient { Offsets = new[] { 0f, 0.4f, 1f }, Colors = new[] { new Color(1, 0.98f, 0.85f, 1f), new Color(1f, 0.65f, 0.12f, 0.7f), new Color(1f, 0.35f, 0.05f, 0f) } },
            Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 64, Height = 64,
        };
        var flashMat = new StandardMaterial3D
        {
            AlbedoTexture = glowTex, AlbedoColor = new Color(1f, 0.92f, 0.65f, 0.95f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            BillboardKeepScale = true, NoDepthTest = true,
        };
        var flash = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * radius * 1.4f }, MaterialOverride = flashMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        parent.AddChild(flash);
        flash.GlobalPosition = position;
        flash.Scale = Vector3.One * 0.4f;
        var tw = flash.CreateTween().SetParallel();
        tw.TweenProperty(flash, "scale", Vector3.One * 1.5f, 0.16).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
        tw.TweenProperty(flashMat, "albedo_color:a", 0.0, 0.22).SetEase(Tween.EaseType.In);
        tw.Chain().TweenCallback(Callable.From(flash.QueueFree));

        // Bouffées de fumée chaude -> violette sombre
        var smokeGrad = new Gradient { Offsets = new[] { 0f, 0.3f, 1f }, Colors = new[] { new Color(1f, 0.72f, 0.25f, 0.8f), new Color(0.55f, 0.32f, 0.42f, 0.65f), new Color(0.22f, 0.20f, 0.35f, 0f) } };
        var smokeCurve = new Curve();
        smokeCurve.AddPoint(new Vector2(0, 0.4f));
        smokeCurve.AddPoint(new Vector2(0.35f, 1f));
        smokeCurve.AddPoint(new Vector2(1, 0f));
        var smoke = new CpuParticles3D
        {
            Amount = 16, Lifetime = 0.75, OneShot = true, Explosiveness = 0.95f, Emitting = true,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.35f,
            Direction = Vector3.Up, Spread = 120f, InitialVelocityMin = 1.6f, InitialVelocityMax = radius * 1.5f,
            DampingMin = 3.2f, DampingMax = 5f, Gravity = new Vector3(0, 1.8f, 0),
            ScaleAmountMin = 0.7f, ScaleAmountMax = 1.3f, ScaleAmountCurve = smokeCurve, ColorRamp = smokeGrad,
            Mesh = new QuadMesh { Size = Vector2.One * 0.65f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = glowTex, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(smoke);
        smoke.GlobalPosition = position;
        smoke.Restart();
        smoke.GetTree().CreateTimer(1.0).Timeout += smoke.QueueFree;
    }

    public override void _Process(double delta)
    {
        age += delta;
        float t = Mathf.Clamp((float)(age / Life), 0f, 1f);
        Scale = Vector3.One * Mathf.Lerp(0.25f, radius, 1f - (1f - t) * (1f - t));
        material.AlbedoColor = new Color(1f, 0.72f, 0.18f, 0.52f * (1f - t));
        if (t >= 1f) QueueFree();
    }
}

/// <summary>Anneau au sol de la zone d'effet de la bombe : reste 1,2 s à son rayon exact (BombRadius) pour montrer qui était dans le souffle.</summary>
public partial class GroundRing : MeshInstance3D
{
    const float Life = 1.2f;
    double age;
    StandardMaterial3D material = null!;

    public static void Spawn(Node parent, Vector3 position, float radius)
    {
        var r = new GroundRing { Mesh = new TorusMesh { InnerRadius = radius - 0.08f, OuterRadius = radius, Rings = 48, RingSegments = 4 }, Scale = new Vector3(1, 0.05f, 1) };
        r.material = Materials.Additive(new Color(1f, 0.75f, 0.15f, 0.72f));
        r.MaterialOverride = r.material;
        parent.AddChild(r);
        r.GlobalPosition = position;
    }

    public override void _Process(double delta)
    {
        age += delta;
        material.AlbedoColor = new Color(1f, 0.75f, 0.15f, 0.72f * Mathf.Clamp(1f - (float)(age / Life), 0f, 1f));
        if (age >= Life) QueueFree();
    }
}
