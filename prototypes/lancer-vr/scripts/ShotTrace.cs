using Godot;

namespace LancerVR;

/// <summary>
/// Trace du dernier tir du joueur : pointillé de la trajectoire réelle (un point tous les 20 cm) et anneau au point
/// d'impact, gardés jusqu'au tir suivant. Donne aussi la distance et la hauteur de l'impact pour le tableau des mesures.
/// </summary>
public partial class ShotTrace : Node3D
{
    const int MaxDots = 120;
    const float Spacing = 0.2f;
    MultiMeshInstance3D dots = null!;
    MultiMesh mm = null!;
    MeshInstance3D ring = null!;
    Ball? ball;
    Vector3 origin, lastDot;
    double startedAt;
    int count;

    /// <summary>Texte de l'impact du dernier tir (vide tant qu'il n'a rien touché).</summary>
    public string Impact { get; private set; } = "";

    public override void _Ready()
    {
        var dotMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0.75f, 0.35f),
        };
        mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new SphereMesh { Radius = 0.012f, Height = 0.024f, RadialSegments = 8, Rings = 4, Material = dotMat },
            InstanceCount = MaxDots,
            VisibleInstanceCount = 0,
        };
        dots = new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
        AddChild(dots);
        ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.11f, OuterRadius = 0.15f, Rings = 32, RingSegments = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1f, 0.6f, 0.2f),
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            TopLevel = true,
            Visible = false,
        };
        AddChild(ring);
        Ball.Contact += OnContact;
    }

    public override void _ExitTree() => Ball.Contact -= OnContact;

    /// <summary>Nouveau tir : on efface l'ancienne trace et on suit cette balle.</summary>
    public void Start(Ball b, double now)
    {
        ball = b;
        origin = lastDot = b.GlobalPosition;
        startedAt = now;
        count = 0;
        mm.VisibleInstanceCount = 0;
        ring.Visible = false;
        Impact = "Impact : balle en l'air…";
    }

    public override void _PhysicsProcess(double delta)
    {
        if (ball == null) return;
        if (!IsInstanceValid(ball) || ball.Mode != Ball.State.Free || Lancer.Now - startedAt > 3.0) { ball = null; return; }
        var p = ball.GlobalPosition;
        while (count < MaxDots && lastDot.DistanceTo(p) >= Spacing)
        {
            lastDot = lastDot.MoveToward(p, Spacing);
            mm.SetInstanceTransform(count++, new Transform3D(Basis.Identity, lastDot));
        }
        mm.VisibleInstanceCount = count;
    }

    void OnContact(Ball b, Node other)
    {
        if (b != ball) return;
        var p = b.GlobalPosition;
        var v = b.PreviousPosition.DirectionTo(p);
        // Anneau tourné face à la trajectoire, posé sur la surface touchée (au bord de la balle).
        var at = p + v * Tuning.BallRadius;
        var y = v.LengthSquared() > 1e-6f ? -v : Vector3.Up;
        var x = Mathf.Abs(y.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : y.Cross(Vector3.Up).Normalized();
        var z = x.Cross(y).Normalized();
        ring.GlobalTransform = new Transform3D(new Basis(x, y, z), at);
        ring.Visible = true;
        var flat = new Vector3(at.X - origin.X, 0, at.Z - origin.Z).Length();
        string what = other is Target ? "cible" : other is StaticBody3D ? (at.Y < 0.05f ? "sol" : "mur") : "obstacle";
        Impact = $"Impact ({what}) à {flat:0.0} m, hauteur {at.Y:0.00} m";
        ball = null;
    }
}
