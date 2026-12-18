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
    Label3D speedLabel = null!;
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
        // Vitesse du tir en grand à côté de l'anneau : on la lit en regardant où la balle arrive.
        speedLabel = new Label3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 96, PixelSize = 0.0025f, OutlineSize = 18,
            Modulate = new Color(1f, 0.85f, 0.45f), OutlineModulate = new Color(0.05f, 0.05f, 0.08f),
            NoDepthTest = true, TopLevel = true, Visible = false,
        };
        AddChild(speedLabel);
        Ball.Contact += OnContact;
    }

    public override void _ExitTree() => Ball.Contact -= OnContact;

    /// <summary>Nouveau tir : on efface l'ancienne trace et on suit cette balle.</summary>
    public void Start(Ball b, double now)
    {
        ball = shot = b;
        origin = lastDot = b.ThrowOrigin;
        startedAt = now;
        count = 0;
        bounces = 0;
        post = "";
        mm.VisibleInstanceCount = 0;
        ring.Visible = false;
        speedLabel.Visible = false;
        Impact = "Impact : balle en l'air…";
    }

    Ball? shot; // dernier tir (gardé après la fin de la trace : un but après rebond compte encore)
    int bounces;
    string post = "";

    public override void _PhysicsProcess(double delta)
    {
        if (ball == null) return;
        if (!IsInstanceValid(ball) || Lancer.Now - startedAt > 3.0) { ball = null; return; }
        if (ball.Mode != Ball.State.Free)
        {
            // Attrapée en vol (partenaire, ou l'autre main) : c'est l'arrivée du tir.
            var c = ball.GlobalPosition;
            Impact = $"{(ball.Mode == Ball.State.Partner ? "Captée par le partenaire" : "Rattrapée")} à {Flat(c):0.0} m, hauteur {c.Y:0.00} m{After()}";
            ball = null;
            return;
        }
        var p = ball.GlobalPosition;
        while (count < MaxDots && lastDot.DistanceTo(p) >= Spacing)
        {
            lastDot = lastDot.MoveToward(p, Spacing);
            // Points plus gros au loin : lisibles à 10 m au casque.
            float scale = 1f + lastDot.DistanceTo(origin) / 4f;
            mm.SetInstanceTransform(count++, new Transform3D(Basis.Identity.Scaled(Vector3.One * scale), lastDot));
        }
        mm.VisibleInstanceCount = count;
    }

    string After() => (bounces > 0 ? " après rebond" : "") + (post.Length > 0 ? $" ({post} touché)" : "");

    void OnContact(Ball b, Node other)
    {
        if (b != ball) return;
        // Point de contact : celui du balayage si la balle arrivait vite (après le pas, elle est déjà repartie),
        // sinon le bord de la balle avant ce pas, dans le sens du mouvement.
        bool swept = Lancer.Now - b.SweepImpactAt < 0.05;
        var v = (swept ? b.SweepImpact - lastDot : b.GlobalPosition - b.PreviousPosition).Normalized();
        var at = swept ? b.SweepImpact : b.PreviousPosition + v * Tuning.BallRadius;
        // Sol reconnu à la normale de la surface (un rebond rasant touche le sol loin sous le bord avant de la balle).
        bool floor = swept ? b.SweepNormal.Y > 0.7f : at.Y < 0.05f;
        if (other is Goal g)
        {
            // Poteau ou barre : le tir peut encore rentrer, on continue de le suivre.
            post = g.ToLocal(at).Y >= Goal.Height - 0.02f ? "barre" : "poteau";
            Mark(at, v);
            Impact = $"Sur le {post} à {Flat(at):0.0} m, hauteur {at.Y:0.00} m";
            return;
        }
        if (other is StaticBody3D && other is not Target && floor && bounces == 0)
        {
            // Premier rebond au sol (tir à rebond) : on note et on continue.
            bounces++;
            Impact = $"Rebond au sol à {Flat(at):0.0} m";
            return;
        }
        Mark(at, v);
        string what = other is Target ? "cible" : other is StaticBody3D ? (floor ? "sol" : "mur") : "obstacle";
        Impact = $"Impact ({what}) à {Flat(at):0.0} m, hauteur {at.Y:0.00} m{After()}";
        ball = null;
    }

    float Flat(Vector3 at) => new Vector3(at.X - origin.X, 0, at.Z - origin.Z).Length();

    /// <summary>Le tir est entré dans le but : anneau dans le plan du but et texte de la zone.</summary>
    public void MarkGoal(Ball b, Vector3 at, Vector3 dir, string text)
    {
        if (b != shot) return;
        Mark(at, dir);
        Impact = text + After();
        ball = null;
    }

    /// <summary>Anneau tourné face à la trajectoire <paramref name="v"/>, posé en <paramref name="at"/>.</summary>
    void Mark(Vector3 at, Vector3 v)
    {
        var y = v.LengthSquared() > 1e-6f ? -v : Vector3.Up;
        var x = Mathf.Abs(y.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : y.Cross(Vector3.Up).Normalized();
        var z = x.Cross(y).Normalized();
        ring.GlobalTransform = new Transform3D(new Basis(x, y, z), at);
        ring.Visible = true;
        if (shot != null)
        {
            speedLabel.Text = $"départ {shot.ThrowSpeed * 3.6f:0} km/h";
            speedLabel.GlobalPosition = at + Vector3.Up * 0.32f;
            speedLabel.Visible = true;
        }
    }
}
