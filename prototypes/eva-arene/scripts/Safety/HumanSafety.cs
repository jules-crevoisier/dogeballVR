using Godot;

namespace EvaArene;

/// <summary>
/// Sécurité propre à l'humain au casque (GDD § 1) : alerte de bord graduée (1,0 m douce / 0,5 m forte, mesurée depuis le bord du quart réel
/// = bord de la carte), événement <see cref="GameEvents.BoundaryWarning"/>, grille de bord en fondu (style chaperon, hachures),
/// flèche de sortie au sol quand il est hors jeu, et marque + flèche « face à ce mur » du recalage.
/// Les vibrations et le clic grave sont joués par le lot VR / audio à partir de l'événement.
/// </summary>
public partial class HumanSafety : Node3D
{
    public Player Human = null!;
    /// <summary>Niveau d'alerte courant : 0 rien, 1 douce, 2 forte.</summary>
    public int WarningLevel { get; private set; }

    /// <summary>Niveau d'alerte pour une distance au bord : 0 / 1 (douce) / 2 (forte), avec l'hystérésis depuis le niveau courant.</summary>
    public static int Level(float distToEdge, int current = 0)
    {
        float soft = Tuning.C.Safety.WarnSoft, hard = Tuning.C.Safety.WarnHard, hy = Tuning.C.Map.WarnHysteresis;
        // on monte aux seuils, on ne redescend qu'avec la marge d'hystérésis
        float hardOut = current >= 2 ? hard + hy : hard;
        float softOut = current >= 1 ? soft + hy : soft;
        if (distToEdge <= hardOut) return 2;
        if (distToEdge <= softOut) return 1;
        return 0;
    }

    Node3D? grid; MeshInstance3D? exitArrow, markDisc, faceArrow; Label3D? faceLabel;
    readonly MeshInstance3D?[] walls = new MeshInstance3D?[4];
    ShaderMaterial?[] wallMats = new ShaderMaterial?[4];
    static Shader? gridShader;

    public override void _Ready()
    {
        BuildGrid();
        BuildCalibrationView();
        BuildExitArrow();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Human == null) return;
        var arena = Arena.Current;
        float d = arena != null ? arena.DistanceToEdge(Human.HeadPos) : 99f;
        int lvl = Main.Salon || Human.Position is PositionState.Ghost or PositionState.TrackingLost ? 0 : Level(d, WarningLevel);
        if (lvl != WarningLevel) { WarningLevel = lvl; GameEvents.RaiseBoundaryWarning(Human, lvl); }
        UpdateGrid(arena, Human.HeadPos);
        UpdateExitArrow(arena);
        UpdateCalibrationView();
    }

    // ------------------------------------------------------------------ grille de bord

    void BuildGrid()
    {
        gridShader ??= new Shader { Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
uniform float alpha = 0.0;
uniform vec4 tint : source_color = vec4(0.2, 0.9, 1.0, 1.0);
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    float lines = max(step(fract((wp.x + wp.z) * 2.0), 0.05), step(fract(wp.y * 2.0), 0.05));
    float hatch = step(0.5, fract((wp.x + wp.z + wp.y) * 3.0)) * 0.35;
    ALBEDO = tint.rgb;
    ALPHA = clamp(max(lines, hatch), 0.0, 1.0) * alpha;
}" };
        grid = new Node3D { Name = "GrilleDeBord" };
        AddChild(grid);
        var layout = Arena.Current?.Layout ?? new MapLayout();
        float hx = layout.HalfX, hz = layout.HalfZ, hgt = Tuning.C.Map.GridHeight;
        // 0 nord (z−), 1 sud (z+), 2 ouest (x−), 3 est (x+)
        var sizes = new[] { new Vector2(layout.Size[0], hgt), new Vector2(layout.Size[0], hgt), new Vector2(layout.Size[1], hgt), new Vector2(layout.Size[1], hgt) };
        var pos = new[] { new Vector3(0, 0, -hz), new Vector3(0, 0, hz), new Vector3(-hx, 0, 0), new Vector3(hx, 0, 0) };
        var rot = new[] { 0f, 0f, 90f, 90f };
        for (int i = 0; i < 4; i++)
        {
            wallMats[i] = new ShaderMaterial { Shader = gridShader };
            walls[i] = new MeshInstance3D { Name = "Mur" + i, Mesh = new QuadMesh { Size = sizes[i] }, MaterialOverride = wallMats[i], Position = pos[i], RotationDegrees = new Vector3(0, rot[i], 0), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            grid.AddChild(walls[i]);
        }
    }

    void UpdateGrid(Arena? arena, Vector3 head)
    {
        if (grid == null) return;
        var lay = arena?.Layout ?? new MapLayout();
        float soft = Tuning.C.Safety.WarnSoft, hard = Tuning.C.Safety.WarnHard, start = soft + Tuning.C.Map.GridFadeExtra;
        float[] dist = { head.Z - -lay.HalfZ, lay.HalfZ - head.Z, head.X - -lay.HalfX, lay.HalfX - head.X };
        for (int i = 0; i < 4; i++)
        {
            float a = Main.Salon ? 0f : Mathf.Clamp((start - dist[i]) / Mathf.Max(start - hard, 1e-3f), 0f, 1f);
            var w = walls[i]; if (w == null) continue;
            w.Visible = a > 0.01f;
            if (!w.Visible) continue;
            w.Position = new Vector3(w.Position.X, Human.FloorY + Tuning.C.Map.GridHeight * 0.5f, w.Position.Z);
            var m = wallMats[i]!;
            m.SetShaderParameter("alpha", a * 0.85f);
            m.SetShaderParameter("tint", dist[i] <= hard ? new Color(1f, 0.25f, 0.12f) : new Color(1f, 0.82f, 0.2f));
        }
    }

    // ------------------------------------------------------------------ flèche de sortie (hors jeu)

    void BuildExitArrow()
    {
        var mb = new MeshBuilder();
        var c = new Color("d2f53c");
        // flèche plate pointant vers −Z local (tournée ensuite par rotation Y)
        mb.FlatQuad(new Vector3(-0.07f, 0, 0.0f), new Vector3(0.07f, 0, 0.0f), new Vector3(0.07f, 0, -0.55f), new Vector3(-0.07f, 0, -0.55f), c);
        mb.FlatQuad(new Vector3(-0.22f, 0, -0.55f), new Vector3(0.22f, 0, -0.55f), new Vector3(0.0f, 0, -0.95f), new Vector3(0.0f, 0, -0.95f), c);
        exitArrow = new MeshInstance3D { Name = "FlecheDeSortie", Mesh = mb.Build(), MaterialOverride = UnshadedColor(), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(exitArrow);
    }

    static StandardMaterial3D UnshadedColor() => new()
    {
        VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true, RenderPriority = 5,
    };

    void UpdateExitArrow(Arena? arena)
    {
        if (exitArrow == null || arena == null) return;
        bool show = Human.Position == PositionState.OutOfPlay && !(arena.Vertical?.IsBlocked(Human) ?? false);
        Vector3 v = Vector3.Zero;
        if (show) v = arena.ExitVector(Human.HeadPos, Human.FloorY, Tuning.C.Safety.BodyColumnRadius);
        exitArrow.Visible = show && v.LengthSquared() > 1e-4f;
        if (!exitArrow.Visible) return;
        // la flèche part de la position du joueur au niveau du sol virtuel et pointe vers la sortie la plus courte
        exitArrow.GlobalPosition = new Vector3(Human.HeadPos.X, Human.FloorY + 0.03f, Human.HeadPos.Z);
        exitArrow.GlobalRotation = new Vector3(0, Mathf.Atan2(-v.X, -v.Z), 0);
    }

    // ------------------------------------------------------------------ recalage

    void BuildCalibrationView()
    {
        var disc = new MeshBuilder();
        disc.Ring(Vector3.Zero, 0.0f, 0.46f, 0.0f, new Color("d2f53c"));
        disc.Ring(Vector3.Zero, 0.0f, 0.38f, 0.004f, TeamColors.Of(Human.Team));
        markDisc = new MeshInstance3D { Name = "MarqueRecalage", Mesh = disc.Build(), MaterialOverride = UnshadedColor(), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(markDisc);
        var ar = new MeshBuilder();
        var c = new Color("d2f53c");
        ar.FlatQuad(new Vector3(0.0f, 0, -0.07f), new Vector3(0.9f, 0, -0.07f), new Vector3(0.9f, 0, 0.07f), new Vector3(0.0f, 0, 0.07f), c);
        ar.FlatQuad(new Vector3(0.9f, 0, -0.26f), new Vector3(1.35f, 0, 0.0f), new Vector3(0.9f, 0, 0.26f), new Vector3(0.9f, 0, 0.26f), c);
        faceArrow = new MeshInstance3D { Name = "FlecheFaceAuMur", Mesh = ar.Build(), MaterialOverride = UnshadedColor(), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(faceArrow);
        faceLabel = new Label3D { Name = "TexteFaceAuMur", Text = "FACE À CE MUR\n2 gâchettes : recalage", FontSize = 48, PixelSize = 0.004f, Modulate = new Color("d2f53c"), OutlineSize = 12, Visible = false, NoDepthTest = true };
        AddChild(faceLabel);
    }

    void UpdateCalibrationView()
    {
        if (markDisc == null || faceArrow == null || faceLabel == null) return;
        bool show = Calibration.Allowed;
        markDisc.Visible = faceArrow.Visible = faceLabel.Visible = show;
        if (!show) return;
        var mark = Calibration.MarkOf(Human);
        var face = Calibration.FacingMap;
        markDisc.GlobalPosition = new Vector3(mark.X, 0.04f, mark.Z);
        faceArrow.GlobalPosition = new Vector3(mark.X, 0.045f, mark.Z);
        faceArrow.GlobalRotation = new Vector3(0, Mathf.Atan2(-face.Z, face.X), 0);   // Basis(Up, θ) : +X → (cos θ, 0, −sin θ)
        faceLabel.GlobalPosition = mark + face * 1.0f + new Vector3(0, 0.9f, 0);
        faceLabel.LookAt(faceLabel.GlobalPosition - face + new Vector3(0, 0, 0), Vector3.Up);
        float prog = Calibration.Progress(Human);
        markDisc.Scale = Vector3.One * (1f + 0.25f * prog);
    }
}
