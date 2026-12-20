using System;
using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Boîte à outils de la présentation (lot Fx) : matériaux additifs, shaders d'anneau et de liseré, textures générées en code,
/// polices et petits maillages. Tout est construit à la demande puis gardé en cache : aucun fichier image à importer.
/// Règles de couleur : la couleur est réservée aux équipes (orange/bleu) ; les interdits sont gris hachurés, jamais rouges.
/// </summary>
public static class FxKit
{
    /// <summary>Accent de l'affiche (lime #d2f53c, GDD § DA) : annonces neutres, jamais une couleur d'équipe.</summary>
    public static readonly Color Lime = new Color("d2f53c");
    public static readonly Color Ink = new Color(0.04f, 0.04f, 0.06f);
    public static readonly Color ForbiddenGrey = new Color(0.62f, 0.64f, 0.68f);
    public static readonly Color Neutral = new Color(0.92f, 0.94f, 1f);

    /// <summary>Facteur d'intensité des flashs : atténué quand l'opérateur active ReduceFlashes (eva.cfg).</summary>
    public static float Flash => Tuning.C.Feel.ReduceFlashes ? 0.3f : 1f;

    /// <summary>Couleur d'une équipe, ou blanc neutre si aucune.</summary>
    public static Color TeamColor(Team? t) => t.HasValue ? TeamColors.Of(t.Value) : Neutral;

    static Font? font;
    static bool fontTried;

    /// <summary>Police d'affiche (Anton, SIL OFL) ; null = police par défaut du moteur.</summary>
    public static Font? PosterFont
    {
        get
        {
            if (!fontTried)
            {
                fontTried = true;
                if (ResourceLoader.Exists("res://assets/fonts/Anton-Regular.ttf"))
                    font = ResourceLoader.Load<Font>("res://assets/fonts/Anton-Regular.ttf");
            }
            return font;
        }
    }

    /// <summary>Texte 3D à la police d'affiche, contour sombre épais (lisible de 15 m).</summary>
    public static Label3D MakeLabel(string text, Color color, int fontSize = 96, float pixelSize = 0.004f, int outline = 24)
    {
        var l = new Label3D
        {
            Text = text, Modulate = color, FontSize = fontSize, PixelSize = pixelSize, OutlineSize = outline,
            OutlineModulate = new Color(0.03f, 0.03f, 0.05f, 1f), Shaded = false, DoubleSided = true,
            AlphaCut = Label3D.AlphaCutMode.Disabled, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        };
        var f = PosterFont;
        if (f != null) l.Font = f;
        return l;
    }

    // ---------- Matériaux ----------

    /// <summary>Matériau sans éclairage, additif, couleurs de sommet prises en compte (traînées, étincelles, halos).</summary>
    public static StandardMaterial3D Additive(Color c, Texture2D? tex = null, bool billboard = false)
    {
        var m = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add, AlbedoColor = c, VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableReceiveShadows = true,
        };
        if (tex != null) m.AlbedoTexture = tex;
        if (billboard) m.BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles;
        return m;
    }

    /// <summary>Matériau opaque ou translucide sans éclairage (corps, panneaux de la montre).</summary>
    public static StandardMaterial3D Flat(Color c, bool alpha = false, bool noDepth = false)
    {
        var m = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = c, DisableReceiveShadows = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true,
        };
        if (alpha) m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        if (noDepth) m.NoDepthTest = true;
        return m;
    }

    static Shader? ringShader, rimShader;

    const string RingCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform vec4 color : source_color = vec4(1.0);
uniform float fill = 1.0;
uniform float r_in = 0.78;
uniform float r_out = 1.0;
uniform float dashes = 0.0;
uniform float cross_amt = 0.0;
uniform float hatch = 0.0;
uniform bool billboard = true;
uniform bool no_depth = false;
void vertex() {
	if (billboard) {
		MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
		MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0), vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
	}
}
void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float a = fract(atan(p.x, -p.y) / 6.2831853 + 1.0);
	float ring = smoothstep(r_in - 0.02, r_in + 0.02, r) * (1.0 - smoothstep(r_out - 0.03, r_out, r));
	float m = ring * step(a, fill);
	if (dashes > 0.5) m *= step(fract(a * dashes), 0.62);
	if (cross_amt > 0.5) {
		float d = abs(abs(p.x) - abs(p.y)) * 0.7071;
		m = max(m, (1.0 - smoothstep(0.05, 0.085, d)) * (1.0 - smoothstep(r_out - 0.05, r_out, r)));
	}
	if (hatch > 0.5) {
		float disc = (1.0 - smoothstep(r_out - 0.03, r_out, r)) * smoothstep(0.0, 0.05, r);
		float st = step(0.5, fract((p.x + p.y) * 6.0));
		m = max(m, disc * st * 0.28);
	}
	ALBEDO = color.rgb;
	ALPHA = color.a * m;
}
";

    const string RimCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled;
uniform vec4 color : source_color = vec4(1.0);
uniform float power = 2.2;
uniform float strength = 1.0;
void fragment() {
	float f = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), power);
	ALBEDO = color.rgb * f * strength;
	ALPHA = 1.0;
}
";

    /// <summary>Anneau/disque en billboard (cercle de verrou, anneau de recharge, hachures de l'interdit). Un matériau par appel.</summary>
    public static ShaderMaterial Ring(Color c, float fill = 1f, float rIn = 0.78f, float dashes = 0f, bool cross = false, bool hatch = false, bool billboard = true)
    {
        ringShader ??= new Shader { Code = RingCode };
        var m = new ShaderMaterial { Shader = ringShader, RenderPriority = 10 };
        m.SetShaderParameter("color", c);
        m.SetShaderParameter("fill", fill);
        m.SetShaderParameter("r_in", rIn);
        m.SetShaderParameter("dashes", dashes);
        m.SetShaderParameter("cross_amt", cross ? 1f : 0f);
        m.SetShaderParameter("hatch", hatch ? 1f : 0f);
        m.SetShaderParameter("billboard", billboard);
        return m;
    }

    /// <summary>Liseré (fresnel) additif autour d'une sphère : couleur d'équipe de la balle.</summary>
    public static ShaderMaterial Rim(Color c, float strength = 1f)
    {
        rimShader ??= new Shader { Code = RimCode };
        var m = new ShaderMaterial { Shader = rimShader, RenderPriority = 5 };
        m.SetShaderParameter("color", c);
        m.SetShaderParameter("strength", strength);
        return m;
    }

    // ---------- Textures ----------

    static readonly Dictionary<string, Texture2D> texCache = new();

    /// <summary>Disque flou (étincelles, halos).</summary>
    public static Texture2D SoftDot()
    {
        if (texCache.TryGetValue("dot", out var t)) return t;
        var g = new Gradient { Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 0.45f, 1f } };
        var gt = new GradientTexture2D { Gradient = g, Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f) };
        texCache["dot"] = gt;
        return gt;
    }

    /// <summary>Cadenas gris hachuré (balle réservée pour un autre joueur) : corps, anse, hachures en diagonale.</summary>
    public static Texture2D Padlock()
    {
        if (texCache.TryGetValue("lock", out var t)) return t;
        const int n = 96;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        img.Fill(new Color(0, 0, 0, 0));
        var body = new Rect2I(18, 44, 60, 44);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                bool inBody = body.HasPoint(new Vector2I(x, y));
                bool edge = inBody && (x < body.Position.X + 4 || x >= body.End.X - 4 || y < body.Position.Y + 4 || y >= body.End.Y - 4);
                float dx = x - 48f, dy = y - 44f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                bool shackle = y <= 46 && r >= 19 && r <= 28 && y < 46;
                if (inBody)
                {
                    bool stripe = ((x + y) / 7) % 2 == 0;
                    var c = edge ? new Color(0.9f, 0.92f, 0.95f, 1f) : stripe ? new Color(0.62f, 0.64f, 0.68f, 0.95f) : new Color(0.28f, 0.29f, 0.33f, 0.95f);
                    img.SetPixel(x, y, c);
                }
                else if (shackle) img.SetPixel(x, y, new Color(0.9f, 0.92f, 0.95f, 1f));
            }
        var tex = ImageTexture.CreateFromImage(img);
        texCache["lock"] = tex;
        return tex;
    }

    /// <summary>Éclaboussures de peinture (blanc sur alpha) : 4 variantes, teintées par Decal.Modulate.</summary>
    public static Texture2D Splash(int variant)
    {
        string key = "splash" + (variant & 3);
        if (texCache.TryGetValue(key, out var t)) return t;
        const int n = 128;
        var rnd = new RandomNumberGenerator { Seed = (ulong)(1000 + (variant & 3) * 77) };
        var field = new float[n * n];
        void Blob(float cx, float cy, float rad, float amp)
        {
            int x0 = Mathf.Max(0, (int)(cx - rad * 2)), x1 = Mathf.Min(n - 1, (int)(cx + rad * 2));
            int y0 = Mathf.Max(0, (int)(cy - rad * 2)), y1 = Mathf.Min(n - 1, (int)(cy + rad * 2));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float d2 = ((x - cx) * (x - cx) + (y - cy) * (y - cy)) / (rad * rad);
                    field[y * n + x] += amp * Mathf.Exp(-d2 * 1.6f);
                }
        }
        Blob(64, 64, 20, 1.6f);
        int arms = 9 + (variant & 3) * 2;
        for (int i = 0; i < arms; i++)
        {
            float a = rnd.Randf() * Mathf.Tau, len = 24 + rnd.Randf() * 30;
            for (float s = 10; s < len; s += 3)
                Blob(64 + Mathf.Cos(a) * s, 64 + Mathf.Sin(a) * s, 6.5f * (1f - s / (len + 10)) + 1.5f, 1.3f);
            Blob(64 + Mathf.Cos(a) * (len + 5), 64 + Mathf.Sin(a) * (len + 5), 3.5f + rnd.Randf() * 2f, 1.4f);
        }
        for (int i = 0; i < 16; i++)
        {
            float a = rnd.Randf() * Mathf.Tau, d = 30 + rnd.Randf() * 28;
            Blob(64 + Mathf.Cos(a) * d, 64 + Mathf.Sin(a) * d, 1.5f + rnd.Randf() * 2f, 1.5f);
        }
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float v = field[y * n + x];
                float a = Mathf.SmoothStep(0.55f, 0.75f, v);
                float edge = Mathf.SmoothStep(0.55f, 1.2f, v);
                float tone = 0.78f + 0.22f * edge;
                img.SetPixel(x, y, new Color(tone, tone, tone, a));
            }
        img.GenerateMipmaps();
        var tex = ImageTexture.CreateFromImage(img);
        texCache[key] = tex;
        return tex;
    }

    // ---------- Maillages ----------

    static readonly Dictionary<string, Mesh> meshCache = new();

    /// <summary>Étoile plate à 5 branches (étourdi), dans le plan XY, rayon 1.</summary>
    public static Mesh Star()
    {
        if (meshCache.TryGetValue("star", out var m)) return m;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int pts = 5;
        for (int i = 0; i < pts * 2; i++)
        {
            float a0 = i * Mathf.Pi / pts + Mathf.Pi / 2, a1 = (i + 1) * Mathf.Pi / pts + Mathf.Pi / 2;
            float r0 = i % 2 == 0 ? 1f : 0.42f, r1 = i % 2 == 0 ? 0.42f : 1f;
            st.SetNormal(Vector3.Back); st.AddVertex(Vector3.Zero);
            st.SetNormal(Vector3.Back); st.AddVertex(new Vector3(Mathf.Cos(a0) * r0, Mathf.Sin(a0) * r0, 0));
            st.SetNormal(Vector3.Back); st.AddVertex(new Vector3(Mathf.Cos(a1) * r1, Mathf.Sin(a1) * r1, 0));
        }
        var mesh = st.Commit();
        meshCache["star"] = mesh;
        return mesh;
    }

    /// <summary>Cœur plat dans le plan XY, largeur ~2 (courbe paramétrique classique).</summary>
    public static Mesh Heart()
    {
        if (meshCache.TryGetValue("heart", out var m)) return m;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int seg = 28;
        Vector3 P(int i)
        {
            float t = i * Mathf.Tau / seg;
            float x = 16f * Mathf.Pow(Mathf.Sin(t), 3);
            float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2 * t) - 2f * Mathf.Cos(3 * t) - Mathf.Cos(4 * t);
            return new Vector3(x / 16f, (y + 2.5f) / 16f, 0);
        }
        for (int i = 0; i < seg; i++)
        {
            st.SetNormal(Vector3.Back); st.AddVertex(new Vector3(0, 0.1f, 0));
            st.SetNormal(Vector3.Back); st.AddVertex(P(i));
            st.SetNormal(Vector3.Back); st.AddVertex(P(i + 1));
        }
        var mesh = st.Commit();
        meshCache["heart"] = mesh;
        return mesh;
    }

    /// <summary>Chevron « > » épais pointant vers +X (alerte de menace), dans le plan XY.</summary>
    public static Mesh Chevron()
    {
        if (meshCache.TryGetValue("chev", out var m)) return m;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3[] v = { new(-0.6f, 1f, 0), new(0.1f, 0f, 0), new(-0.6f, -1f, 0), new(-0.15f, -1f, 0), new(0.55f, 0f, 0), new(-0.15f, 1f, 0) };
        // deux triangles : pointe + deux quadrilatères
        void T(Vector3 a, Vector3 b, Vector3 c) { st.SetNormal(Vector3.Back); st.AddVertex(a); st.SetNormal(Vector3.Back); st.AddVertex(b); st.SetNormal(Vector3.Back); st.AddVertex(c); }
        T(v[0], v[1], v[4]); T(v[0], v[4], v[5]);
        T(v[1], v[2], v[3]); T(v[1], v[3], v[4]);
        var mesh = st.Commit();
        meshCache["chev"] = mesh;
        return mesh;
    }

    /// <summary>Polygone de bouclier (silhouette de la montre).</summary>
    public static Mesh ShieldShape()
    {
        if (meshCache.TryGetValue("shield", out var m)) return m;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3[] pts = { new(-0.8f, 0.9f, 0), new(0.8f, 0.9f, 0), new(0.85f, 0.1f, 0), new(0, -1f, 0), new(-0.85f, 0.1f, 0) };
        for (int i = 1; i < pts.Length - 1; i++)
        {
            st.SetNormal(Vector3.Back); st.AddVertex(pts[0]);
            st.SetNormal(Vector3.Back); st.AddVertex(pts[i]);
            st.SetNormal(Vector3.Back); st.AddVertex(pts[i + 1]);
        }
        var mesh = st.Commit();
        meshCache["shield"] = mesh;
        return mesh;
    }

    /// <summary>Jeu de particules CPU léger prêt à l'emploi (quad additif en billboard).</summary>
    public static CpuParticles3D Particles(int amount, float lifetime, Color from, Color to, float size, bool oneShot, float speedMin, float speedMax, float spread = 180f, Vector3? gravity = null)
    {
        var grad = new Gradient { Colors = new[] { from, new Color(to.R, to.G, to.B, 0f) }, Offsets = new[] { 0f, 1f } };
        var quad = new QuadMesh { Size = new Vector2(size, size) };
        quad.Material = Additive(Colors.White, SoftDot(), true);
        var p = new CpuParticles3D
        {
            Amount = amount, Lifetime = lifetime, OneShot = oneShot, Explosiveness = oneShot ? 0.95f : 0f, Mesh = quad,
            Direction = Vector3.Up, Spread = spread, InitialVelocityMin = speedMin, InitialVelocityMax = speedMax,
            Gravity = gravity ?? Vector3.Zero, ColorRamp = grad, ScaleAmountMin = 0.6f, ScaleAmountMax = 1.2f,
            Emitting = false, LocalCoords = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        return p;
    }

    /// <summary>Vrai si le nœud (3D) est dans l'arbre et visible : aide aux tests.</summary>
    public static bool Alive(Node? n) => n != null && GodotObject.IsInstanceValid(n) && !n.IsQueuedForDeletion();
}
