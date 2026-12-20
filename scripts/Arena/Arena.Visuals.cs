using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Visuels de la carte (lot « arène »). Pour chaque élément du JSON : le modèle Blender res://assets/models/arena/&lt;model&gt;.glb s'il existe
/// (instancié au centre du bloc, rotY appliqué), sinon des blocs de secours propres, fondus dans UN seul maillage à couleurs de sommets
/// (palette DA : bois brun, enduit crème, auvents rayés, tours ocre, métal, sol pavé gris chaud). Le jeu reste jouable et lisible sans les glb.
/// </summary>
public partial class Arena
{
    // Palette DA (sRGB).
    static readonly Color Plaster = new("e6dcc3"), Timber = new("6e5846"), TimberLight = new("8c725a"), Ocher = new("c9ab80"), OcherDark = new("a58a64");
    static readonly Color Deck = new("cbb28c"), Metal = new("8d9298"), MetalDark = new("62686f"), Hazard = new("b8ab8a"), Teal = new("19b6a0");
    static readonly Color AwningRed = new("b87764"), AwningCream = new("ebe1ca"), StoneBase = new("a89f92");

    /// <summary>Éléments pour lesquels aucun glb n'a été trouvé (blocs de secours utilisés) : id → modèle cherché.</summary>
    public readonly Dictionary<string, string> FallbackModels = new();
    /// <summary>Éléments instanciés depuis un glb.</summary>
    public readonly List<string> LoadedModels = new();
    readonly Dictionary<string, Node3D> liftPlatforms = new();
    readonly Dictionary<string, Node3D> liftRoots = new();
    readonly Dictionary<string, Node3D> liftLocks = new();

    /// <summary>Nœud « Plateforme » (animé) d'un monte-charge, null avant la construction.</summary>
    public Node3D? LiftPlatform(string liftId) => liftPlatforms.TryGetValue(liftId, out var n) ? n : null;
    /// <summary>Cadenas gris hachuré d'un monte-charge (visible quand il est verrouillé).</summary>
    public Node3D? LiftLock(string liftId) => liftLocks.TryGetValue(liftId, out var n) ? n : null;

    static Shader? hatchShader, cobbleShader, lockShader;

    void BuildVisuals()
    {
        var root = new Node3D { Name = "Visuels" };
        AddChild(root);
        var mb = new MeshBuilder();

        BuildGround(root);

        foreach (var b in Layout.Blocks)
            if (!TryModel(root, b.Id, b.Model, b)) { if (b.Kind == "stall") StallFallback(mb, b); else WoodPanelFallback(mb, b); }

        foreach (var t in Layout.Terraces)
        {
            if (!TryModel(root, t.Id, t.Model, t)) TerraceFallback(mb, t);
            // Tuyau à joueur et bouche à balle : leurs propres modèles, sinon marques de secours (le tuyau est une niche de la terrasse).
            if (!TryModel(root, t.Pipe.Id, t.Pipe.Model, t.Pipe)) PipeFallback(mb, t);
            if (!string.IsNullOrEmpty(t.BallMouth.Id))
            {
                var mouthBox = new MapLayout.BoxT { Id = t.BallMouth.Id, Model = t.BallMouth.Model, Min = new[] { t.BallMouth.Pos[0], t.BallMouth.Pos[1] }, Max = new[] { t.BallMouth.Pos[0], t.BallMouth.Pos[1] }, RotY = t.RotY };
                if (!TryModel(root, t.BallMouth.Id, t.BallMouth.Model, mouthBox, MouthYaw(t.BallMouth.Pos))) MouthFallback(mb, t);
            }
        }

        foreach (var t in Layout.Towers)
            if (!TryModel(root, t.Id, t.Model, t)) TowerFallback(mb, t);

        foreach (var l in Layout.Lifts) BuildLift(root, mb, l);

        // Passerelle
        {
            var c = Catwalk;
            var cb = new MapLayout.BoxT { Id = Layout.Catwalk.Id, Model = Layout.Catwalk.Model, Min = new[] { c.Center.X, c.Center.Z }, Max = new[] { c.Center.X, c.Center.Z } };
            if (!TryModel(root, cb.Id, cb.Model, cb, Mathf.RadToDeg(c.Angle))) CatwalkFallback(root, mb);
        }

        // Lanceur central
        {
            var lb = new MapLayout.BoxT { Id = Layout.Launcher.Id, Model = Layout.Launcher.Model, Min = (float[])Layout.Launcher.Pos.Clone(), Max = (float[])Layout.Launcher.Pos.Clone() };
            if (!TryModel(root, lb.Id, lb.Model, lb)) LauncherFallback(mb);
        }

        // Plots d'équipe
        foreach (var p in Layout.Pads)
        {
            var pb = new MapLayout.BoxT { Id = "plot_" + p.Team, Model = p.Model, Min = (float[])p.Pos.Clone(), Max = (float[])p.Pos.Clone() };
            if (!TryModel(root, pb.Id, pb.Model, pb)) PadFallback(mb, p);
        }

        // Faux AO : peinture de sol sombre sous les blocs (pas d'ombres temps réel sur Quest), deux couches pour un bord adouci.
        foreach (var b in Layout.Blocks) ContactShadow(mb, b.Min, b.Max);
        foreach (var t in Layout.Terraces) ContactShadow(mb, t.Min, t.Max);
        foreach (var t in Layout.Towers) ContactShadow(mb, t.Min, t.Max);

        StartMarks(mb);

        var mesh = mb.Build();
        if (mesh != null)
        {
            root.AddChild(new MeshInstance3D { Name = "BlocsDeSecours", Mesh = mesh, MaterialOverride = FallbackMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }

        BoundaryBand(root);
        BuildBackdrop(root);
        AddOptionalModel(root, "sol", "SolBlender");
        AddOptionalModel(root, "tuyaux_deco", "TuyauxDeco");
    }

    static readonly Color AoSoft = new("a29a8c"), AoHard = new("867d6f");

    /// <summary>Ombre de contact peinte au sol autour d'une emprise (deux couches : large et claire, serrée et sombre).</summary>
    static void ContactShadow(MeshBuilder mb, float[] min, float[] max)
    {
        mb.BoxMinMax(new Vector3(min[0] - 0.3f, 0f, min[1] - 0.3f), new Vector3(max[0] + 0.3f, 0.004f, max[1] + 0.3f), AoSoft);
        mb.BoxMinMax(new Vector3(min[0] - 0.12f, 0f, min[1] - 0.12f), new Vector3(max[0] + 0.12f, 0.006f, max[1] + 0.12f), AoHard);
    }

    // Décor neutre : les glb livrés sont saturés ; on les désature à l'instanciation (seuls joueurs, balles et objets restent saturés).
    // Quest : éclairage simple par sommet, sans tramage de proximité ni discard.
    const string MobileDecor = @"
shader_type spatial;
render_mode unshaded;
uniform sampler2D tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 col : source_color = vec4(1.0);
uniform vec3 uv_scale = vec3(1.0);
uniform vec3 uv_off = vec3(0.0);
uniform bool use_vc = false;
varying vec3 tint;
void vertex() {
    vec3 n = normalize(MODEL_NORMAL_MATRIX * NORMAL);
    float light = 0.52 + 0.55 * max(0.0, dot(n, vec3(-0.49, 0.78, 0.39)));
    tint = col.rgb * light;
    if (use_vc) tint *= COLOR.rgb;
    UV = UV * uv_scale.xy + uv_off.xy;
}
void fragment() { ALBEDO = texture(tex, UV).rgb * tint; }";
    static Shader? calmShader;
    static readonly Dictionary<Material, ShaderMaterial> calmCache = new();

    /// <summary>Remplace les matériaux opaques non émissifs d'un sous-arbre par une version désaturée, avec dégradé vertical (fond plus sombre) et jaune vif viré au gris métal.</summary>
    public static void CalmDecor(Node n)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
            {
                var src = mi.GetSurfaceOverrideMaterial(i) ?? mi.Mesh.SurfaceGetMaterial(i);
                if (src is not StandardMaterial3D std || std.EmissionEnabled || std.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) continue;
                if (!calmCache.TryGetValue(std, out var cm))
                {
                    calmShader ??= new Shader { Code = Main.VrActive ? MobileDecor : @"
shader_type spatial;
uniform sampler2D tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 col : source_color = vec4(1.0);
uniform vec3 uv_scale = vec3(1.0, 1.0, 1.0);
uniform vec3 uv_off = vec3(0.0);
uniform bool use_vc = false;
uniform float rough = 0.9;
uniform float sat = 0.78;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    // Décor à bout de nez (< 0,55 m de la caméra) : fondu tramé, pour qu'un poteau collé au casque ne bouche pas toute la vue.
    float near_k = smoothstep(0.25, 0.55, length(VERTEX));
    if (near_k < 1.0 && fract(sin(dot(floor(FRAGCOORD.xy), vec2(12.9898, 78.233))) * 43758.5453) > near_k) discard;
    vec3 a = texture(tex, UV * uv_scale.xy + uv_off.xy).rgb * col.rgb;
    if (use_vc) a *= COLOR.rgb;
    float l = dot(a, vec3(0.299, 0.587, 0.114));
    float mn = min(a.r, a.g);
    float yellow = smoothstep(0.35, 0.6, mn) * (1.0 - smoothstep(0.1, 0.4, a.b / max(mn, 0.001)));
    a = mix(vec3(l), a, sat);
    a = mix(a, vec3(0.5, 0.52, 0.54) * (0.6 + l), yellow);
    a = mix(a, vec3(0.66, 0.62, 0.56), 0.0);   // contraste doux : noirs du décor à peine relevés (0,32 délavait toute l'image)
    a *= mix(0.78, 1.04, smoothstep(0.0, 2.2, wp.y));
    ALBEDO = a;
    ROUGHNESS = rough;
}" };
                    cm = new ShaderMaterial { Shader = calmShader };
                    cm.SetShaderParameter("col", std.AlbedoColor);
                    if (std.AlbedoTexture != null) cm.SetShaderParameter("tex", std.AlbedoTexture);
                    cm.SetShaderParameter("uv_scale", std.Uv1Scale);
                    cm.SetShaderParameter("uv_off", std.Uv1Offset);
                    cm.SetShaderParameter("use_vc", std.VertexColorUseAsAlbedo);
                    if (!Main.VrActive) cm.SetShaderParameter("rough", Mathf.Max(std.Roughness, 0.8f));
                    calmCache[std] = cm;
                }
                mi.SetSurfaceOverrideMaterial(i, cm);
            }
        foreach (var c in n.GetChildren()) CalmDecor(c);
    }

    static StandardMaterial3D FallbackMaterial()
    {
        var m = MeshBuilder.VertexColorMaterial();
        m.VertexColorIsSrgb = true;
        return m;
    }

    /// <summary>Orientation de la bouche : vers le centre de la carte (la sortie « regarde » la place).</summary>
    float MouthYaw(float[] pos)
    {
        var d = new Vector3(-pos[0], 0, -pos[1]);
        return Mathf.RadToDeg(Mathf.Atan2(-d.X, -d.Z));
    }

    /// <summary>Instancie le glb du modèle s'il existe. Retourne faux (et note le secours) sinon.</summary>
    bool TryModel(Node3D parent, string id, string model, MapLayout.BoxT box, float? rotYDeg = null)
    {
        if (string.IsNullOrEmpty(model)) { FallbackModels[id] = ""; return false; }
        string path = $"res://assets/models/arena/{model}.glb";
        if (!ResourceLoader.Exists(path)) { FallbackModels[id] = model; return false; }
        var scene = GD.Load<PackedScene>(path);
        var node = scene?.Instantiate<Node3D>();
        if (node == null) { FallbackModels[id] = model; return false; }
        node.Name = id;
        node.Position = box.Center(0f);
        node.RotationDegrees = new Vector3(0, rotYDeg ?? box.RotY, 0);
        CalmDecor(node);
        parent.AddChild(node);
        LoadedModels.Add(id);
        return true;
    }

    // ------------------------------------------------------------------ sol

    void BuildGround(Node3D root)
    {
        cobbleShader ??= new Shader { Code = @"
shader_type spatial;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 c = wp.xz * 3.5;
    float shift = 0.5 * step(1.0, mod(floor(c.y), 2.0));
    vec2 r = vec2(c.x + shift, c.y);
    vec2 f = fract(r);
    float edge = clamp(step(f.x, 0.07) + step(f.y, 0.09), 0.0, 1.0);
    float h = fract(sin(dot(floor(r), vec2(12.9898, 78.233))) * 43758.5453);
    vec3 base = mix(vec3(0.62, 0.58, 0.52), vec3(0.76, 0.72, 0.65), h);
    ALBEDO = mix(base, vec3(0.42, 0.39, 0.35), edge);
    ROUGHNESS = 0.95;
}" };
        root.AddChild(new MeshInstance3D
        {
            Name = "SolPave",
            Mesh = new PlaneMesh { Size = new Vector2(Layout.Size[0], Layout.Size[1]) },
            MaterialOverride = new ShaderMaterial { Shader = cobbleShader },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        // Au-delà de la carte : terre battue sombre.
        root.AddChild(new MeshInstance3D
        {
            Name = "SolExterieur",
            Mesh = new PlaneMesh { Size = new Vector2(90, 70) },
            Position = new Vector3(0, -0.02f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("968c7e"), Roughness = 1f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>Bande hachurée sobre (gris clair / blanc) au sol sur le pourtour (alerte de bord) : forte (0,5 m) puis douce (jusqu'à 1,0 m du bord).</summary>
    void BoundaryBand(Node3D root)
    {
        hatchShader ??= new Shader { Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    float s = step(0.5, fract((wp.x + wp.z) * 2.4));
    ALBEDO = mix(COLOR.rgb, COLOR.rgb * 0.68, s);
}" };
        var mb = new MeshBuilder();
        float hx = Layout.HalfX, hz = Layout.HalfZ, y = 0.012f;
        float hard = Tuning.C.Safety.WarnHard, soft = Tuning.C.Safety.WarnSoft;
        var cHard = new Color("e9e6df"); var cSoft = new Color("c9c6c0");
        void Ring(float d0, float d1, Color c)
        {
            // quatre trapèzes d'un cadre rectangulaire entre les distances d0 et d1 du bord
            float ox = hx - d0, oz = hz - d0, ix = hx - d1, iz = hz - d1;
            mb.FlatQuad(new Vector3(-ox, y, -oz), new Vector3(ox, y, -oz), new Vector3(ix, y, -iz), new Vector3(-ix, y, -iz), c);
            mb.FlatQuad(new Vector3(ox, y, -oz), new Vector3(ox, y, oz), new Vector3(ix, y, iz), new Vector3(ix, y, -iz), c);
            mb.FlatQuad(new Vector3(ox, y, oz), new Vector3(-ox, y, oz), new Vector3(-ix, y, iz), new Vector3(ix, y, iz), c);
            mb.FlatQuad(new Vector3(-ox, y, oz), new Vector3(-ox, y, -oz), new Vector3(-ix, y, -iz), new Vector3(-ix, y, iz), c);
        }
        Ring(0f, hard, cHard);
        Ring(hard, soft, cSoft);
        var mesh = mb.Build();
        if (mesh != null)
            root.AddChild(new MeshInstance3D { Name = "BandeDeBord", Mesh = mesh, MaterialOverride = new ShaderMaterial { Shader = hatchShader }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    void StartMarks(MeshBuilder mb)
    {
        // Bandes de départ (teinte d'équipe très douce) et marques de départ au sol.
        foreach (var s in Layout.Starts)
        {
            var team = MapLayout.ParseTeam(s.Team);
            var tc = TeamColors.Of(team);
            var bandCol = new Color("8d857a").Lerp(tc, 0.35f);
            mb.BoxMinMax(new Vector3(s.Band[0], 0.0f, -Layout.HalfZ + Tuning.C.Safety.WarnSoft), new Vector3(s.Band[1], 0.008f, Layout.HalfZ - Tuning.C.Safety.WarnSoft), bandCol);
            foreach (var m in s.Marks)
            {
                var c = new Vector3(m[0], 0, m[1]);
                mb.Ring(c, 0.0f, 0.42f, 0.02f, new Color("e8dcc0"));
                mb.Ring(c, 0.27f, 0.36f, 0.025f, tc);
                mb.Ring(c, 0.0f, 0.12f, 0.03f, tc);
            }
        }
        // Plots : repère au sol (même cercle que les marques)
    }

    // ------------------------------------------------------------------ éléments de secours

    /// <summary>Axe long (vrai = X) et épaisseur d'un bloc.</summary>
    static void Axes(MapLayout.BoxT b, out bool alongX, out float length, out float thick)
    {
        float sx = b.Max[0] - b.Min[0], sz = b.Max[1] - b.Min[1];
        alongX = sx >= sz; length = Mathf.Max(sx, sz); thick = Mathf.Min(sx, sz);
    }

    void WoodPanelFallback(MeshBuilder mb, MapLayout.BlockT b)
    {
        Axes(b, out bool ax, out float len, out float th);
        var c = b.Center(0f);
        float h = b.Height;
        Vector3 Size(float along, float up, float depth) => ax ? new Vector3(along, up, depth) : new Vector3(depth, up, along);
        Vector3 At(float along, float up, float side) => c + (ax ? new Vector3(along, up, side) : new Vector3(side, up, along));
        // Enduit crème (légèrement plus fin que le bloc) et sablière basse en pierre.
        mb.Box(At(0, h * 0.5f, 0), Size(len, h, th * 0.7f), Plaster);
        mb.Box(At(0, 0.12f, 0), Size(len + 0.02f, 0.24f, th), StoneBase);
        float d = th * 0.7f + 0.05f;       // épaisseur des poutres : elles dépassent de l'enduit
        int cells = Mathf.Max(2, Mathf.RoundToInt(len / 0.55f));
        float cw = len / cells;
        foreach (int side in new[] { -1, 1 })
        {
            float sOff = side * (th * 0.35f + 0.005f);
            // sablières, linteau et traverse
            foreach (float y in new[] { 0.3f, h * 0.55f, h - 0.07f })
                mb.Box(At(0, y, sOff), Size(len, 0.13f, 0.06f), Timber);
            // poteaux
            for (int i = 0; i <= cells; i++)
                mb.Box(At(-len * 0.5f + i * cw, h * 0.5f, sOff), Size(0.1f, h, 0.07f), Timber);
            // écharpes en croix de Saint-André dans la rangée haute, une cellule sur deux
            float cellH = h - 0.07f - h * 0.55f - 0.13f;
            for (int i = 0; i < cells; i += 2)
            {
                float ang = Mathf.Atan2(cellH, cw);
                float diagLen = Mathf.Sqrt(cw * cw + cellH * cellH);
                float mid = h * 0.55f + 0.065f + cellH * 0.5f;
                var basis = new Basis(ax ? Vector3.Back : Vector3.Right, ax ? ang : -ang);
                mb.Box(new Transform3D(basis, At(-len * 0.5f + (i + 0.5f) * cw, mid, sOff)), Size(diagLen, 0.09f, 0.06f), TimberLight);
            }
        }
        // chaperon de tuile
        mb.Box(At(0, h + 0.04f, 0), Size(len + 0.08f, 0.08f, th + 0.1f), new Color("b07761"));
        _ = d;
    }

    void StallFallback(MeshBuilder mb, MapLayout.BlockT b)
    {
        Axes(b, out bool ax, out float len, out float th);
        var c = b.Center(0f);
        float h = b.Height;
        Vector3 Size(float along, float up, float depth) => ax ? new Vector3(along, up, depth) : new Vector3(depth, up, along);
        Vector3 At(float along, float up, float side) => c + (ax ? new Vector3(along, up, side) : new Vector3(side, up, along));
        float band = 0.26f;
        mb.Box(At(0, (h - band) * 0.5f, 0), Size(len, h - band, th), TimberLight);
        // planches du comptoir
        for (int i = 1; i < 4; i++) mb.Box(At(0, (h - band) * i / 4f, 0), Size(len + 0.01f, 0.025f, th + 0.01f), Timber);
        // auvent rayé : bandes rouge et crème, dessus rayé au niveau du dessus du bloc (1,2 m)
        int stripes = Mathf.Max(4, Mathf.RoundToInt(len / 0.2f));
        float sw = len / stripes;
        for (int i = 0; i < stripes; i++)
            mb.Box(At(-len * 0.5f + (i + 0.5f) * sw, h - band * 0.5f, 0), Size(sw, band, th + 0.1f), i % 2 == 0 ? AwningRed : AwningCream);
        // petites caisses de fruits sur le comptoir (lisibilité : « c'est un étal »)
        mb.Box(At(-len * 0.25f, h + 0.07f, 0), Size(0.3f, 0.14f, 0.26f), new Color("c9a06a"));
        mb.Box(At(len * 0.2f, h + 0.07f, 0), Size(0.26f, 0.14f, 0.26f), new Color("9aa57a"));
    }

    void TerraceFallback(MeshBuilder mb, MapLayout.TerraceT t)
    {
        NichePieces(t, 0f, out var pieces);
        float h = t.Height;
        foreach (var pc in pieces)
        {
            mb.BoxMinMax(new Vector3(pc.Min.X, 0, pc.Min.Y), new Vector3(pc.Max.X, h - 0.1f, pc.Max.Y), Plaster);
            mb.BoxMinMax(new Vector3(pc.Min.X - 0.01f, 0, pc.Min.Y - 0.01f), new Vector3(pc.Max.X + 0.01f, 0.2f, pc.Max.Y + 0.01f), StoneBase);
        }
        // Dessus : lattes de bois sur toute l'emprise (le couvercle du tuyau en fait partie), cadre brun.
        mb.BoxMinMax(new Vector3(t.Min[0], h - 0.1f, t.Min[1]), new Vector3(t.Max[0], h, t.Max[1]), Deck);
        float x0 = t.Min[0], x1 = t.Max[0], z0 = t.Min[1], z1 = t.Max[1];
        mb.BoxMinMax(new Vector3(x0 - 0.02f, h - 0.12f, z0 - 0.02f), new Vector3(x1 + 0.02f, h - 0.06f, z0 + 0.06f), Timber);
        mb.BoxMinMax(new Vector3(x0 - 0.02f, h - 0.12f, z1 - 0.06f), new Vector3(x1 + 0.02f, h - 0.06f, z1 + 0.02f), Timber);
        mb.BoxMinMax(new Vector3(x0 - 0.02f, h - 0.12f, z0 - 0.02f), new Vector3(x0 + 0.06f, h - 0.06f, z1 + 0.02f), Timber);
        mb.BoxMinMax(new Vector3(x1 - 0.06f, h - 0.12f, z0 - 0.02f), new Vector3(x1 + 0.02f, h - 0.06f, z1 + 0.02f), Timber);
        // Poteaux et colombage sur la face qui regarde le centre de la carte
        float zFace = (z0 + z1 > 0) ? z0 : z1;       // face côté centre
        for (float x = x0 + 0.15f; x < x1; x += 0.7f)
            mb.BoxMinMax(new Vector3(x - 0.05f, 0.2f, zFace - 0.02f), new Vector3(x + 0.05f, h - 0.1f, zFace + 0.02f), Timber);
        _ = hh(t);
    }

    static float hh(MapLayout.TerraceT t) => t.Height;

    void PipeFallback(MeshBuilder mb, MapLayout.TerraceT t)
    {
        var p = t.Pipe;
        if (p.Max[0] <= p.Min[0]) return;
        var c = p.Center(0f);
        // Au sol, dans la niche : plaque sarcelle à chevrons ; sur le couvercle : même marque.
        foreach (float y in new[] { 0.015f, t.Height + 0.012f })
        {
            mb.BoxMinMax(new Vector3(p.Min[0] + 0.03f, y - 0.012f, p.Min[1] + 0.03f), new Vector3(p.Max[0] - 0.03f, y + 0.0f, p.Max[1] - 0.03f), Teal);
            mb.Ring(c, 0.0f, 0.2f, y + 0.004f, new Color("0b6f63"));
            mb.Ring(c, 0.0f, 0.12f, y + 0.008f, Teal);
        }
        // Montants de la niche : bague sarcelle contre le mur du fond.
        mb.BoxMinMax(new Vector3(p.Min[0], 0, p.Min[1] - 0.0f), new Vector3(p.Min[0] + 0.04f, t.Height - 0.1f, p.Max[1]), Teal);
    }

    void MouthFallback(MeshBuilder mb, MapLayout.TerraceT t)
    {
        var m = t.BallMouth;
        float yaw = Mathf.DegToRad(MouthYaw(m.Pos));
        var c = new Vector3(m.Pos[0], Tuning.C.Map.MouthHeight, m.Pos[1]);
        // Poteau de la terrasse à la bouche, cadre carré sarcelle (4 barres) et fond sombre.
        mb.Box(new Vector3(c.X, (t.Height + c.Y) * 0.5f - 0.2f, c.Z), new Vector3(0.14f, c.Y - t.Height - 0.4f, 0.14f), MetalDark);
        var xf = new Transform3D(new Basis(Vector3.Up, yaw), c);
        float s = 0.62f, th = 0.1f;
        mb.Box(xf * new Transform3D(Basis.Identity, new Vector3(0, s * 0.5f, 0)), new Vector3(s, th, th), Teal);
        mb.Box(xf * new Transform3D(Basis.Identity, new Vector3(0, -s * 0.5f, 0)), new Vector3(s, th, th), Teal);
        mb.Box(xf * new Transform3D(Basis.Identity, new Vector3(s * 0.5f, 0, 0)), new Vector3(th, s, th), Teal);
        mb.Box(xf * new Transform3D(Basis.Identity, new Vector3(-s * 0.5f, 0, 0)), new Vector3(th, s, th), Teal);
        mb.Box(xf * new Transform3D(Basis.Identity, new Vector3(0, 0, 0.12f)), new Vector3(s - th, s - th, 0.04f), new Color("0a2e2a"));
    }

    void TowerFallback(MeshBuilder mb, MapLayout.TowerT t)
    {
        float h = t.Height;
        mb.BoxMinMax(new Vector3(t.Min[0], 0, t.Min[1]), new Vector3(t.Max[0], h - 0.1f, t.Max[1]), Ocher);
        mb.BoxMinMax(new Vector3(t.Min[0] - 0.02f, 0, t.Min[1] - 0.02f), new Vector3(t.Max[0] + 0.02f, 0.25f, t.Max[1] + 0.02f), StoneBase);
        // dessus : plancher sombre
        mb.BoxMinMax(new Vector3(t.Min[0], h - 0.1f, t.Min[1]), new Vector3(t.Max[0], h, t.Max[1]), OcherDark);
        // colombage : poteaux d'angle, trois ceintures
        float p = 0.12f;
        foreach (float x in new[] { t.Min[0] + p * 0.5f - 0.01f, t.Max[0] - p * 0.5f + 0.01f })
            foreach (float z in new[] { t.Min[1] + p * 0.5f - 0.01f, t.Max[1] - p * 0.5f + 0.01f })
                mb.BoxMinMax(new Vector3(x - p * 0.5f - 0.015f, 0, z - p * 0.5f - 0.015f), new Vector3(x + p * 0.5f + 0.015f, h, z + p * 0.5f + 0.015f), Timber);
        foreach (float y in new[] { 0.5f, 1.2f, 1.9f })
            mb.BoxMinMax(new Vector3(t.Min[0] - 0.02f, y - 0.06f, t.Min[1] - 0.02f), new Vector3(t.Max[0] + 0.02f, y + 0.06f, t.Max[1] + 0.02f), Timber);
        // repère de la caisse en haut
        var cr = new Vector3(t.Crate[0], h, t.Crate[1]);
        mb.Ring(cr, 0.0f, 0.4f, h + 0.012f, new Color("d2f53c"));
        mb.Ring(cr, 0.0f, 0.3f, h + 0.016f, OcherDark);
        // garde-corps visuels (montants), les rambardes translucides sont dans CatwalkFallback / BuildRails
    }

    void BuildLift(Node3D root, MeshBuilder mb, MapLayout.LiftT l)
    {
        var node = new Node3D { Name = l.Id, Position = l.Center(0f), RotationDegrees = new Vector3(0, l.RotY, 0) };
        bool loaded = false;
        string path = $"res://assets/models/arena/{l.Model}.glb";
        if (!string.IsNullOrEmpty(l.Model) && ResourceLoader.Exists(path))
        {
            var inst = GD.Load<PackedScene>(path)?.Instantiate<Node3D>();
            if (inst != null) { CalmDecor(inst); node.AddChild(inst); loaded = true; LoadedModels.Add(l.Id); }
        }
        root.AddChild(node);
        liftRoots[l.Id] = node;
        Node3D? platform = loaded ? node.FindChild("Plateforme", true, false) as Node3D : null;
        if (!loaded)
        {
            FallbackModels[l.Id] = l.Model;
            // Cage : 4 poteaux et cadre haut (translucide non, métal) ; plaque de sol hachurée jaune et noir.
            float sx = l.Max[0] - l.Min[0], sz = l.Max[1] - l.Min[1];
            float h = l.Top + 1f;
            var c = l.Center(0f);
            foreach (int ix in new[] { -1, 1 })
                foreach (int iz in new[] { -1, 1 })
                    mb.Box(c + new Vector3(ix * (sx * 0.5f - 0.05f), h * 0.5f, iz * (sz * 0.5f - 0.05f)), new Vector3(0.1f, h, 0.1f), Metal);
            mb.Box(c + new Vector3(0, h - 0.03f, 0), new Vector3(sx, 0.06f, 0.06f), MetalDark);
            mb.Box(c + new Vector3(0, h - 0.03f, sz * 0.5f - 0.05f), new Vector3(sx, 0.06f, 0.06f), MetalDark);
            mb.Box(c + new Vector3(0, h - 0.03f, -sz * 0.5f + 0.05f), new Vector3(sx, 0.06f, 0.06f), MetalDark);
            mb.Box(c + new Vector3(sx * 0.5f - 0.05f, h - 0.03f, 0), new Vector3(0.06f, 0.06f, sz), MetalDark);
            mb.Box(c + new Vector3(-sx * 0.5f + 0.05f, h - 0.03f, 0), new Vector3(0.06f, 0.06f, sz), MetalDark);
            // Plateforme mobile : nœud « Plateforme » comme dans le glb.
            var pb = new MeshBuilder();
            pb.Box(new Vector3(0, -0.05f, 0), new Vector3(sx - 0.14f, 0.1f, sz - 0.14f), Metal);
            int n = 8; float stripe = (sx - 0.14f) / n;
            for (int i = 0; i < n; i += 2)
                pb.Box(new Vector3(-(sx - 0.14f) * 0.5f + (i + 0.5f) * stripe, 0.003f, 0), new Vector3(stripe, 0.01f, sz - 0.14f), Hazard);
            platform = new MeshInstance3D { Name = "Plateforme", Mesh = pb.Build(), MaterialOverride = FallbackMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            node.AddChild(platform);
        }
        if (platform != null)
        {
            liftPlatforms[l.Id] = platform;
            // Dessus du plateau : sol virtuel qui monte avec lui (couche Floor).
            var sb = new StaticBody3D { Name = "SolPlateforme", CollisionLayer = Layers.Floor, CollisionMask = 0 };
            sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(l.Max[0] - l.Min[0], 0.1f, l.Max[1] - l.Min[1]) }, Position = new Vector3(0, -0.05f, 0) });
            platform.AddChild(sb);
        }
        // Cadenas gris hachuré (verrouillé).
        lockShader ??= new Shader { Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;
void vertex() {
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
}
void fragment() {
    float yu = 1.0 - UV.y;
    float body = step(0.2, UV.x) * step(UV.x, 0.8) * step(0.05, yu) * step(yu, 0.5);
    float d = length(vec2(UV.x - 0.5, yu - 0.5));
    float ring = step(0.17, d) * step(d, 0.27) * step(0.5, yu);
    float hatch = step(0.5, fract((UV.x + UV.y) * 9.0));
    vec3 grey = mix(vec3(0.30), vec3(0.62), hatch);
    ALBEDO = grey;
    ALPHA = clamp(body + ring, 0.0, 1.0) * 0.92;
}" };
        var lockNode = new MeshInstance3D { Name = "Cadenas", Mesh = new QuadMesh { Size = new Vector2(0.6f, 0.6f) }, MaterialOverride = new ShaderMaterial { Shader = lockShader }, Position = new Vector3(0, 1.5f, 0), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(lockNode);
        lockNode.GlobalPosition = l.Center(1.5f);
        liftLocks[l.Id] = lockNode;
    }

    void CatwalkFallback(Node3D root, MeshBuilder mb)
    {
        var c = Catwalk;
        float th = 0.1f;
        var xf = new Transform3D(new Basis(Vector3.Up, c.Angle), new Vector3(c.Center.X, c.Height - th * 0.5f, c.Center.Z));
        mb.Box(xf, new Vector3(c.Length, th, c.Width), Metal);
        // bandes jaunes de rive et poutre dessous
        foreach (int side in new[] { -1, 1 })
            mb.Box(xf * new Transform3D(Basis.Identity, new Vector3(0, th * 0.5f + 0.003f, side * (c.Width * 0.5f - 0.05f))), new Vector3(c.Length, 0.006f, 0.08f), Hazard);
        mb.Box(xf * new Transform3D(Basis.Identity, new Vector3(0, -th * 0.5f - 0.1f, 0)), new Vector3(c.Length, 0.2f, 0.12f), MetalDark);
        // lattes transversales
        int n = Mathf.RoundToInt(c.Length / 0.5f);
        for (int i = 0; i <= n; i++)
            mb.Box(xf * new Transform3D(Basis.Identity, new Vector3(-c.Length * 0.5f + i * c.Length / n, -th * 0.5f - 0.04f, 0)), new Vector3(0.05f, 0.08f, c.Width), MetalDark);
        // Garde-corps translucides : lisse haute + montants, un maillage à part (matériau transparent).
        var rb = new MeshBuilder();
        var rail = new Color(0.4f, 0.9f, 1f, 0.32f);
        float rh = Tuning.C.Map.RailHeight;
        foreach (int side in new[] { -1, 1 })
        {
            var off = new Vector3(0, c.Height + rh, side * c.Width * 0.5f);
            rb.Box(new Transform3D(new Basis(Vector3.Up, c.Angle), c.Center) * new Transform3D(Basis.Identity, off), new Vector3(c.Length, 0.05f, 0.05f), rail);
            for (int i = 0; i <= n; i += 2)
                rb.Box(new Transform3D(new Basis(Vector3.Up, c.Angle), c.Center) * new Transform3D(Basis.Identity, new Vector3(-c.Length * 0.5f + i * c.Length / n, c.Height + rh * 0.5f, side * c.Width * 0.5f)), new Vector3(0.04f, rh, 0.04f), rail);
            // panneau translucide entre lisse et sol
            rb.Box(new Transform3D(new Basis(Vector3.Up, c.Angle), c.Center) * new Transform3D(Basis.Identity, new Vector3(0, c.Height + rh * 0.5f, side * c.Width * 0.5f)), new Vector3(c.Length, rh, 0.01f), new Color(0.4f, 0.9f, 1f, 0.12f));
        }
        foreach (var tw in Layout.Towers)
        {
            bool orange = MapLayout.ParseTeam(tw.Team) == Team.Orange;
            float y = tw.Height + rh * 0.5f;
            if (orange)
            {
                rb.BoxMinMax(new Vector3(tw.Min[0], tw.Height, tw.Min[1]), new Vector3(tw.Max[0], tw.Height + rh, tw.Min[1] + 0.03f), new Color(0.4f, 0.9f, 1f, 0.2f));
                rb.BoxMinMax(new Vector3(tw.Min[0], tw.Height, tw.Min[1]), new Vector3(tw.Min[0] + 0.03f, tw.Height + rh, tw.Max[1]), new Color(0.4f, 0.9f, 1f, 0.2f));
            }
            else
            {
                rb.BoxMinMax(new Vector3(tw.Min[0], tw.Height, tw.Max[1] - 0.03f), new Vector3(tw.Max[0], tw.Height + rh, tw.Max[1]), new Color(0.4f, 0.9f, 1f, 0.2f));
                rb.BoxMinMax(new Vector3(tw.Max[0] - 0.03f, tw.Height, tw.Min[1]), new Vector3(tw.Max[0], tw.Height + rh, tw.Max[1]), new Color(0.4f, 0.9f, 1f, 0.2f));
            }
            _ = y;
        }
        var mesh = rb.Build();
        if (mesh != null)
        {
            var mat = MeshBuilder.VertexColorMaterial(0.4f);
            mat.VertexColorIsSrgb = true; mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha; mat.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            root.AddChild(new MeshInstance3D { Name = "GardeCorps", Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    void LauncherFallback(MeshBuilder mb)
    {
        var p = new Vector3(Layout.Launcher.Pos[0], 0, Layout.Launcher.Pos[1]);
        float h = Layout.Launcher.Height;
        mb.Cylinder(p, Tuning.C.Map.LauncherRadius, 0f, h * 0.7f, MetalDark, Metal, 20);
        mb.Cylinder(p, Tuning.C.Map.LauncherRadius * 0.7f, h * 0.7f, h * 0.3f, Metal, new Color("0a0f12"), 20);
        mb.Ring(p, Tuning.C.Map.LauncherRadius * 0.9f, Tuning.C.Map.LauncherRadius * 1.0f, 0.02f, Hazard);
        mb.Ring(p, Tuning.C.Map.LauncherRadius * 0.72f, Tuning.C.Map.LauncherRadius * 0.8f, h * 0.7f + 0.01f, TeamColors.Of(Team.Orange));
    }

    void PadFallback(MeshBuilder mb, MapLayout.PadT p)
    {
        var tc = TeamColors.Of(MapLayout.ParseTeam(p.Team));
        var c = new Vector3(p.Pos[0], 0, p.Pos[1]);
        float top = p.Height - 0.1f;
        mb.Cylinder(c, 0.26f, 0f, top, StoneBase, tc, 18);
        mb.Ring(c, 0.0f, 0.16f, top + 0.004f, new Color("e8dcc0"));
        mb.Ring(c, 0.34f, 0.46f, 0.02f, tc);
    }

    // ------------------------------------------------------------------ décor de fond

    /// <summary>Ajoute un glb décoratif facultatif (sol.glb, tuyaux_deco.glb) s'il existe ; sans effet sinon.</summary>
    void AddOptionalModel(Node3D root, string model, string nodeName)
    {
        string path = $"res://assets/models/arena/{model}.glb";
        if (!ResourceLoader.Exists(path)) return;
        var inst = GD.Load<PackedScene>(path)?.Instantiate<Node3D>();
        if (inst == null) return;
        inst.Name = nodeName;
        CalmDecor(inst);
        root.AddChild(inst);
        LoadedModels.Add(model);
    }

    void BuildBackdrop(Node3D root)
    {
        string model = Layout.Backdrop.Model;
        string path = $"res://assets/models/arena/{model}.glb";
        if (!string.IsNullOrEmpty(model) && ResourceLoader.Exists(path))
        {
            var inst = GD.Load<PackedScene>(path)?.Instantiate<Node3D>();
            if (inst != null) { inst.Name = "DecorDeFond"; CalmDecor(inst); root.AddChild(inst); LoadedModels.Add("backdrop"); return; }
        }
        FallbackModels["backdrop"] = model;
        // Secours : une ceinture de façades à pans de bois, hors du terrain (≥ 2 m au-delà du bord de la carte).
        var mb = new MeshBuilder();
        var rng = new RandomNumberGenerator { Seed = 7 };
        Color[] walls = { new("e4d8b8"), new("dcc2b3"), new("bccbd0"), new("d8c797"), new("c6d0b6"), new("d1bac2") };
        Color[] roofs = { new("b07761"), new("98705c"), new("807485"), new("a57a62") };
        float hx = Layout.HalfX + 3.5f, hz = Layout.HalfZ + 3.5f;
        void House(Vector3 c, float w, float d, float h, bool ridgeAlongX)
        {
            var wall = walls[rng.RandiRange(0, walls.Length - 1)];
            mb.Box(c + new Vector3(0, h * 0.5f, 0), new Vector3(w, h, d), wall);
            // étages en encorbellement : poutres horizontales sur la face visible (côté carte)
            bool faceX = ridgeAlongX == false;
            for (float y = 1.4f; y < h; y += 1.6f)
                mb.Box(c + new Vector3(0, y, 0), new Vector3(w + 0.1f, 0.14f, d + 0.1f), Timber);
            for (float u = -0.5f * (ridgeAlongX ? w : d) + 0.25f; u < 0.5f * (ridgeAlongX ? w : d); u += 0.9f)
                mb.Box(c + (ridgeAlongX ? new Vector3(u, h * 0.5f, 0) : new Vector3(0, h * 0.5f, u)), ridgeAlongX ? new Vector3(0.12f, h, d + 0.1f) : new Vector3(w + 0.1f, h, 0.12f), Timber);
            mb.Gable(c + new Vector3(0, h, 0), ridgeAlongX ? w + 0.3f : d + 0.3f, ridgeAlongX ? d + 0.3f : w + 0.3f, 1.6f + rng.Randf(), ridgeAlongX, roofs[rng.RandiRange(0, roofs.Length - 1)], wall);
            _ = faceX;
        }
        // nord et sud : rangées le long de X ; est et ouest : le long de Z
        for (float x = -hx - 1f; x <= hx + 1f; x += 3.4f)
        {
            House(new Vector3(x, 0, -hz - 1.5f), 3.2f, 3f, 5f + rng.Randf() * 3f, true);
            House(new Vector3(x, 0, hz + 1.5f), 3.2f, 3f, 5f + rng.Randf() * 3f, true);
        }
        for (float z = -hz + 2f; z <= hz - 2f; z += 3.4f)
        {
            House(new Vector3(-hx - 1.5f, 0, z), 3f, 3.2f, 5f + rng.Randf() * 3f, false);
            House(new Vector3(hx + 1.5f, 0, z), 3f, 3.2f, 5f + rng.Randf() * 3f, false);
        }
        var mesh = mb.Build();
        if (mesh != null) root.AddChild(new MeshInstance3D { Name = "DecorDeFondSecours", Mesh = mesh, MaterialOverride = FallbackMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}
