using Godot;

namespace EvaArene;

/// <summary>
/// Tenue d'équipe d'un avatar (lot look4) : casque, bandes de maillot et numéro, attachés aux os du mannequin
/// (BoneAttachment3D). Tout est procédural (primitives, &lt; 1 000 triangles par avatar, pas de texture, pas d'ombre).
/// Orange = casque lisse arrondi à visière sombre ; Bleu = bonnet à crête + bandeau clair (silhouette distincte en niveaux de gris).
/// Les pièces suivent la couche de rendu du corps (le casque du joueur local n'est pas vu par sa propre caméra).
/// </summary>
public static class AvatarGear
{
    /// <summary>Opacité maximale du contour de silhouette vu à travers les décors.</summary>
    public const float SilhouetteAlpha = 0.85f;

    static Shader? silhouetteShader;

    /// <summary>
    /// Silhouette d'équipe (second passage, sans test de profondeur) : contour seulement (fresnel), centre transparent.
    /// Un joueur visible reste opaque avec un liseré ; un joueur caché derrière un décor se lit comme un contour coloré
    /// (la version pleine à 25 % rendait tous les avatars translucides, « fantômes », même à découvert).
    /// </summary>
    public static Material SilhouetteMaterial(Color team)
    {
        silhouetteShader ??= new Shader { Code = @"
shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_back, blend_mix;
uniform vec4 team_color : source_color = vec4(1.0);
uniform float max_alpha = 0.85;
void fragment() {
    float f = 1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
    ALBEDO = team_color.rgb;
    ALPHA = smoothstep(0.45, 0.85, f) * max_alpha;
}" };
        var m = new ShaderMaterial { Shader = silhouetteShader, RenderPriority = 10 };
        m.SetShaderParameter("team_color", team);
        m.SetShaderParameter("max_alpha", SilhouetteAlpha);
        return m;
    }

    static StandardMaterial3D Lit(Color c, float emit) => new StandardMaterial3D
    {
        AlbedoColor = c, Roughness = 0.45f, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = emit,
        RimEnabled = true, Rim = 0.3f, RimTint = 0.5f,
    };

    static MeshInstance3D Piece(Node3D parent, Mesh m, Material mat, Vector3 pos, Vector3 scale, uint layers, Vector3? euler = null)
    {
        var mi = new MeshInstance3D { Mesh = m, MaterialOverride = mat, Position = pos, Scale = scale, Layers = layers,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        if (euler.HasValue) mi.Rotation = euler.Value;
        parent.AddChild(mi);
        return mi;
    }

    /// <summary>Construit la tenue sous <paramref name="skel"/> ; renvoie le nœud racine (à masquer pour un fantôme), ou null si os absents.</summary>
    /// <param name="unit">Mètres → unités du squelette (1 / échelle globale du squelette).</param>
    public static Node3D? Build(Skeleton3D skel, Team team, int slot, uint layers, float unit)
    {
        int head = skel.FindBone("Head"), chest = skel.FindBone("spine_03");
        if (head < 0 || chest < 0) return null;
        var root = new Node3D { Name = "Tenue" };
        skel.AddChild(root);
        var tc = AvatarBody.TeamColor(team);
        var white = new Color(0.96f, 0.96f, 0.92f);
        var dark = new Color(0.05f, 0.06f, 0.1f);

        // --- Tête : repère « mètres, avant = -Z, haut = +Y », compensé de l'orientation de repos de l'os ---
        var ba = new BoneAttachment3D { Name = "Tete", BoneName = "Head" };
        skel.AddChild(ba); ba.Owner = null;
        var g = new Node3D { Basis = skel.GetBoneGlobalRest(head).Basis.Orthonormalized().Inverse().Scaled(Vector3.One * unit) };
        ba.AddChild(g);
        var shell = Lit(tc, 0.5f);
        if (team == Team.Orange)
        {
            Piece(g, new SphereMesh { Radius = 0.125f, Height = 0.25f, RadialSegments = 20, Rings = 10 }, shell, new Vector3(0, 0.095f, 0.005f), new Vector3(1f, 0.95f, 1.08f), layers);
            Piece(g, new CapsuleMesh { Radius = 0.04f, Height = 0.22f, RadialSegments = 12, Rings = 4 }, Lit(dark, 0f), new Vector3(0, 0.085f, -0.095f), new Vector3(1f, 1f, 0.8f), layers, new Vector3(0, 0, Mathf.Pi / 2));
            Piece(g, new BoxMesh { Size = new Vector3(0.2f, 0.012f, 0.06f) }, shell, new Vector3(0, 0.135f, -0.115f), Vector3.One, layers, new Vector3(0.25f, 0, 0));
        }
        else
        {
            Piece(g, new SphereMesh { Radius = 0.12f, Height = 0.18f, RadialSegments = 20, Rings = 8 }, shell, new Vector3(0, 0.12f, 0.005f), new Vector3(1f, 1f, 1.05f), layers);
            Piece(g, new BoxMesh { Size = new Vector3(0.03f, 0.075f, 0.25f) }, Lit(white, 0.6f), new Vector3(0, 0.215f, 0.0f), Vector3.One, layers);
            Piece(g, new CylinderMesh { TopRadius = 0.127f, BottomRadius = 0.127f, Height = 0.035f, RadialSegments = 20, Rings = 1, CapTop = false, CapBottom = false }, Lit(white, 0.6f), new Vector3(0, 0.1f, 0.005f), new Vector3(1f, 1f, 1.06f), layers);
        }

        // --- Buste : deux bandes claires + numéro devant et dans le dos ---
        var bc = new BoneAttachment3D { Name = "Buste", BoneName = "spine_03" };
        skel.AddChild(bc);
        var c = new Node3D { Basis = skel.GetBoneGlobalRest(chest).Basis.Orthonormalized().Inverse().Scaled(Vector3.One * unit) };
        bc.AddChild(c);
        var band = Lit(white, 0.5f);
        foreach (float y in new[] { 0.02f, 0.085f })
            Piece(c, new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.17f, Height = 0.028f, RadialSegments = 18, Rings = 1, CapTop = false, CapBottom = false }, band, new Vector3(0, y, 0), new Vector3(1f, 1f, 0.72f), layers);
        string num = (slot + 1).ToString();
        foreach (float side in new[] { -1f, 1f })
        {
            var lab = new Label3D { Text = num, FontSize = 96, PixelSize = 0.0016f, Modulate = Colors.White, OutlineModulate = dark, OutlineSize = 14,
                Shaded = false, DoubleSided = false, Position = new Vector3(0, -0.07f, side * 0.126f), Layers = layers,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            if (side > 0) lab.RotationDegrees = new Vector3(0, 180, 0);
            c.AddChild(lab);
        }
        return root;
    }
}
