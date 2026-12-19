using Godot;

namespace LancerVR;

/// <summary>Traînée de la balle quand elle file (ruban tourné vers la caméra, qui s'efface).</summary>
public partial class BallTrail : MeshInstance3D
{
    const int Points = 14;
    readonly Vector3[] pos = new Vector3[Points];
    readonly float[] age = new float[Points];
    int count;
    float strength;
    readonly ImmediateMesh im = new();
    int warm = 3; // 3 premières images : un ruban invisible, pour compiler le matériau avant le premier lancer

    public override void _Ready()
    {
        Mesh = im;
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            NoDepthTest = false,
        };
    }

    public void Clear() { count = 0; im.ClearSurfaces(); }

    public void Feed(Vector3 p, float speed, float delta)
    {
        GlobalTransform = Transform3D.Identity;
        strength = Mathf.MoveToward(strength, Mathf.Clamp((speed - 5f) / 8f, 0f, 1f), delta * 4f);
        for (int i = 0; i < count; i++) age[i] += delta;
        if (strength > 0.01f)
        {
            for (int i = Mathf.Min(count, Points - 1); i > 0; i--) { pos[i] = pos[i - 1]; age[i] = age[i - 1]; }
            pos[0] = p; age[0] = 0f;
            count = Mathf.Min(count + 1, Points);
        }
        while (count > 0 && age[count - 1] > 0.18f) count--;
        Rebuild();
    }

    void Rebuild()
    {
        im.ClearSurfaces();
        var cam = GetViewport()?.GetCamera3D();
        if (warm > 0 && cam != null)
        {
            warm--;
            var p = cam.GlobalPosition - cam.GlobalBasis.Z * 0.5f;
            im.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
            foreach (var o in new[] { Vector3.Zero, Vector3.Right, Vector3.Up, Vector3.One })
            {
                im.SurfaceSetColor(new Color(0, 0, 0, 0));
                im.SurfaceAddVertex(p + o * 0.001f);
            }
            im.SurfaceEnd();
            return;
        }
        if (count < 2 || cam == null) return;
        var eye = cam.GlobalPosition;
        im.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < count; i++)
        {
            var dir = i < count - 1 ? pos[i] - pos[i + 1] : pos[i - 1] - pos[i];
            var side = dir.Cross(eye - pos[i]).Normalized();
            float k = 1f - (float)i / (count - 1);
            float w = Tuning.BallRadius * 0.85f * k;
            var c = new Color(1f, 0.62f, 0.3f, 0.55f * k * strength);
            im.SurfaceSetColor(c);
            im.SurfaceAddVertex(pos[i] + side * w);
            im.SurfaceSetColor(c);
            im.SurfaceAddVertex(pos[i] - side * w);
        }
        im.SurfaceEnd();
    }
}
