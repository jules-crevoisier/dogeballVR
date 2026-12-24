using System.Collections.Generic;
using Godot;

namespace EvaArene;

/// <summary>
/// Carte « Le Quartier » : terrain de basket de quartier au coucher du soleil, même plan de jeu que Halle 10
/// (maps/quartier.json). Le modèle (tools/blender/usine/quartier.py) porte toute sa lumière cuite dans deux textures :
/// le jeu l'affiche sans calcul d'éclairage, en trois appels de dessin (terrain, fond de ville, grillage).
/// Les collisions viennent du JSON, comme pour les autres cartes.
/// </summary>
public static class Quartier
{
    /// <summary>Nom de la carte dans maps/quartier.json (sert à la reconnaître partout).</summary>
    public const string MapName = "Le Quartier";
    const string Folder = "res://assets/models/quartier/";

    /// <summary>Vrai si l'arène courante est Le Quartier.</summary>
    public static bool Active => Arena.Current?.Layout.Name == MapName;

    /// <summary>Direction de la lumière du soleil couchant (repère de jeu), la même que dans le rendu Blender.</summary>
    public static readonly Vector3 SunDirection = new Vector3(0.908f, -0.259f, -0.330f).Normalized();

    /// <summary>Pose le décor cuit, les tables de service et les distributeurs qui crachent des canettes.</summary>
    public static void Build(Arena arena)
    {
        var model = GD.Load<PackedScene>(Folder + "quartier.glb").Instantiate<Node3D>();
        model.Name = "Quartier";
        arena.AddChild(model);
        RespawnTable.AddGuards(model, arena.Layout);
        foreach (MeshInstance3D m in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            if (m.Name == "ProtectionsService") continue;
            for (int i = 0; i < m.Mesh.GetSurfaceCount(); i++)
            {
                var src = m.Mesh.SurfaceGetMaterial(i) as BaseMaterial3D;
                bool fence = m.Name == "Grillage";
                bool crowd = m.Mesh is ArrayMesh am && (am.SurfaceGetFormat(i) & Mesh.ArrayFormat.FormatTexUV2) != 0;
                // le terrain (avec le public) reste franc ; façades et fond reculent un peu derrière le jeu
                m.SetSurfaceOverrideMaterial(i, !fence && src?.AlbedoTexture != null
                    ? Crowd.Material(src.AlbedoTexture, crowd ? 0f : Tuning.C.Feel.DecorDesat, crowd ? 0f : Tuning.C.Feel.DecorMauve,
                                     crowd ? 0f : Tuning.C.Feel.DecorFlatten)
                    : Baked(src, fence));
            }
        }
        arena.AddChild(new SodaMachines { Name = "Distributeurs" });
        arena.AddChild(new Crowd { Name = "Public" });
    }

    /// <summary>Matière non éclairée qui affiche la texture cuite (ou le voile gris translucide du grillage).</summary>
    static StandardMaterial3D Baked(BaseMaterial3D? src, bool fence)
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
        if (fence)
        {
            mat.AlbedoColor = new Color(0.32f, 0.3f, 0.3f, 0.18f);
            mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        else if (src?.AlbedoTexture != null) mat.AlbedoTexture = src.AlbedoTexture;
        else mat.AlbedoColor = src?.AlbedoColor ?? Colors.Gray;
        return mat;
    }

    /// <summary>Ciel panoramique du coucher de soleil (rendu par le même script Blender).</summary>
    public static Material Sky()
    {
        var tex = GD.Load<Texture2D>(Folder + "ciel.jpg");
        return new PanoramaSkyMaterial { Panorama = tex };
    }
}

/// <summary>
/// Gag que le joueur provoque : une balle qui frappe un distributeur de soda (les tours) le fait cracher une canette
/// par la trappe du côté touché. Tant qu'il y en a moins de Can.MaxAlive, c'est une vraie canette à ramasser et à
/// lancer (BallKind.Can, voir Ball.Can.cs) ; sinon une canette décorative qui roule puis disparaît, sans collision
/// (toutes les décoratives en un seul appel de dessin, MultiMesh).
/// </summary>
public partial class SodaMachines : Node3D
{
    sealed class Can
    {
        public Vector3 Pos, Vel, Spin, Axis = Vector3.Right;
        public Basis Rot = Basis.Identity;
        public float Roll;
        public Color Color;
        public double Born;
        public float Floor;
        public bool Landed;
    }

    /// <summary>Canettes à la fois, durée de vie (s), délai entre deux canettes d'un même distributeur (s), vitesse minimale de la balle (m/s).</summary>
    const int MaxCans = 8;
    const float Life = 5f, Cooldown = 0.5f, MinSpeed = 4f;

    readonly List<Can> cans = new();
    readonly Dictionary<string, double> lastShot = new();
    readonly RandomNumberGenerator rng = new() { Seed = 1977 };
    MultiMeshInstance3D view = null!;

    /// <summary>Canettes crachées depuis le début (tests).</summary>
    public int CansSpat { get; private set; }
    /// <summary>Canettes à lancer (vraies balles) crachées depuis le début (tests).</summary>
    public int RealCansSpat { get; private set; }
    /// <summary>Canettes encore à l'écran.</summary>
    public int CansAlive => cans.Count;

    public override void _EnterTree() => GameEvents.BallBounced += OnBounced;
    public override void _ExitTree() => GameEvents.BallBounced -= OnBounced;

    public override void _Ready()
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = CanMesh(), InstanceCount = MaxCans, VisibleInstanceCount = 0,
        };
        var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.35f, Metallic = 0.5f };
        view = new MultiMeshInstance3D { Name = "Canettes", Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(view);
    }

    /// <summary>Canette de 33 cl (6,6 × 12 cm), corps couleur + couvercle alu, un seul maillage.</summary>
    static ArrayMesh CanMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int seg = 12;
        const float r = 0.033f, h = 0.06f;
        var corps = Colors.White;                      // teinté par la couleur de l'instance
        var alu = new Color(0.55f, 0.55f, 0.58f);      // couvercles plus sombres (teintés aussi, restent lisibles)
        for (int i = 0; i < seg; i++)
        {
            float a0 = Mathf.Tau * i / seg, a1 = Mathf.Tau * (i + 1) / seg;
            var p0 = new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r);
            var p1 = new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
            var n0 = p0.Normalized(); var n1 = p1.Normalized();
            void V(Vector3 p, Vector3 n, Color c) { st.SetColor(c); st.SetNormal(n); st.AddVertex(p); }
            V(p0 + Vector3.Down * h, n0, corps); V(p1 + Vector3.Up * h, n1, corps); V(p1 + Vector3.Down * h, n1, corps);
            V(p0 + Vector3.Down * h, n0, corps); V(p0 + Vector3.Up * h, n0, corps); V(p1 + Vector3.Up * h, n1, corps);
            V(Vector3.Up * h, Vector3.Up, alu); V(p0 + Vector3.Up * h, Vector3.Up, alu); V(p1 + Vector3.Up * h, Vector3.Up, alu);
            V(Vector3.Down * h, Vector3.Down, alu); V(p1 + Vector3.Down * h, Vector3.Down, alu); V(p0 + Vector3.Down * h, Vector3.Down, alu);
        }
        return st.Commit();
    }

    void OnBounced(Ball ball, Vector3 at, Vector3 normal, float speed)
    {
        if (speed < MinSpeed || Arena.Current == null || ball.Kind == BallKind.Can) return;
        foreach (var s in Arena.Current.Solids)
        {
            if (!s.Id.StartsWith("tour")) continue;
            const float m = 0.1f;
            if (at.X < s.Min.X - m || at.X > s.Max.X + m || at.Z < s.Min.Y - m || at.Z > s.Max.Y + m || at.Y > s.Height + m) continue;
            double now = GameClock.Now;
            if (lastShot.TryGetValue(s.Id, out var t) && now - t < Cooldown) return;
            lastShot[s.Id] = now;
            Spit(s, at, ball.LastThrower);
            return;
        }
    }

    /// <summary>Une canette sort de la trappe basse du côté touché, file vers le terrain et roule.</summary>
    void Spit(Arena.Solid s, Vector3 at, Player? shooter = null)
    {
        float cx = (s.Min.X + s.Max.X) * 0.5f, cz = (s.Min.Y + s.Max.Y) * 0.5f;
        float side = at.X >= cx ? 1f : -1f;   // les trappes sont sur les deux grandes faces (±X)
        var slot = new Vector3(side > 0 ? s.Max.X + 0.06f : s.Min.X - 0.06f, 0.42f, cz - 0.1f);
        var vel = new Vector3(side * rng.RandfRange(2.2f, 3.2f), rng.RandfRange(0.8f, 1.6f), rng.RandfRange(-0.8f, 0.8f));
        // D'abord une vraie canette à ramasser et lancer (Ball.Can.cs) ; au-delà de Can.MaxAlive, une canette décorative.
        var real = MatchDirector.Current?.SpawnCan(slot + Vector3.Right * side * 0.12f, vel * 0.8f, shooter);
        if (real != null)
        {
            CansSpat++;
            RealCansSpat++;
            AudioDirector.Current?.Play3D("gag_canette", slot, -2f, rng.RandfRange(0.94f, 1.08f), 0.1f);
            return;
        }
        // En match, pas de canette décorative quand le plafond est atteint : elle ressemblerait à une vraie qu'on ne peut pas prendre.
        if (MatchDirector.Current is { Phase: MatchPhase.Playing or MatchPhase.Overtime } && Tuning.C.Can.Enabled)
        {
            AudioDirector.Current?.Play3D("gag_canette", slot, -14f, 0.7f, 0.1f);   // la machine est vide : « clonk »
            return;
        }
        if (cans.Count >= MaxCans) cans.RemoveAt(0);
        cans.Add(new Can
        {
            Pos = slot,
            Vel = vel,
            Spin = new Vector3(rng.RandfRange(-12f, 12f), rng.RandfRange(-4f, 4f), rng.RandfRange(-12f, 12f)),
            Born = GameClock.Now, Floor = 0.033f, Color = Palette[rng.RandiRange(0, Palette.Length - 1)],
        });
        CansSpat++;
        AudioDirector.Current?.Play3D("gag_canette", slot, -4f, rng.RandfRange(0.94f, 1.08f), 0.1f);
    }

    static readonly Color[] Palette = { new("e8412c"), new("f4c430"), new("2e86de"), new("3fae5a"), new("f2612d") };

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        double now = GameClock.Now;
        cans.RemoveAll(c => now - c.Born > Life);
        var mm = view.Multimesh;
        mm.VisibleInstanceCount = cans.Count;
        for (int i = 0; i < cans.Count; i++)
        {
            var c = cans[i];
            c.Vel.Y -= 9.8f * dt;
            c.Pos += c.Vel * dt;
            if (c.Pos.Y < c.Floor && c.Vel.Y < 0f)
            {
                c.Pos.Y = c.Floor;
                c.Vel = new Vector3(c.Vel.X * 0.7f, -c.Vel.Y * 0.3f, c.Vel.Z * 0.7f);
                if (!c.Landed)
                {
                    c.Landed = true;
                    // couchée, axe en travers de sa course : elle roule
                    var flat = new Vector3(c.Vel.X, 0f, c.Vel.Z);
                    c.Axis = flat.LengthSquared() > 1e-4f ? flat.Normalized().Cross(Vector3.Up) : Vector3.Right;
                    AudioDirector.Current?.Play3D("gag_canette", c.Pos, -10f, rng.RandfRange(1.2f, 1.4f), 0.05f);
                }
            }
            Basis basis;
            if (c.Landed)
            {
                c.Vel = new Vector3(c.Vel.X * (1f - 0.8f * dt), c.Vel.Y, c.Vel.Z * (1f - 0.8f * dt));
                c.Roll += new Vector3(c.Vel.X, 0f, c.Vel.Z).Length() / 0.033f * dt;
                basis = new Basis(c.Axis, c.Roll) * new Basis(new Quaternion(Vector3.Up, c.Axis));
            }
            else
            {
                var w = c.Spin * dt;
                if (w.LengthSquared() > 1e-8f) c.Rot = (new Basis(w.Normalized(), w.Length()) * c.Rot).Orthonormalized();
                basis = c.Rot;
            }
            mm.SetInstanceColor(i, c.Color);
            float fade = (float)Mathf.Clamp((Life - (now - c.Born)) / 0.4, 0.01, 1.0);
            mm.SetInstanceTransform(i, new Transform3D(basis.Scaled(Vector3.One * fade), c.Pos));
        }
    }
}

/// <summary>
/// Public cuit du Quartier : il se balance et sautille dans le shader du décor (UV2 posés par quartier.py),
/// et exulte quelques secondes à chaque K.O. Une seule matière partagée, un paramètre mis à jour par image.
/// </summary>
public partial class Crowd : Node
{
    static readonly List<ShaderMaterial> shared = new();
    float cheer;

    /// <summary>Liesse en cours, de 0 (calme) à 1 (juste après un K.O.) : tests.</summary>
    public float Cheer => cheer;

    /// <summary>Matière du décor cuit dont les sommets du public bougent (réglages Feel.Crowd*) ; desat et mauve font
    /// reculer façades et fond derrière le jeu (Feel.DecorDesat, DecorMauve, DecorFlatten).</summary>
    public static ShaderMaterial Material(Texture2D baked, float desat = 0f, float mauve = 0f, float flatten = 0f)
    {
        var f = Tuning.C.Feel;
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/decor_cuit.gdshader") };
        mat.SetShaderParameter("cuite", baked);
        mat.SetShaderParameter("balancement", f.CrowdSway);
        mat.SetShaderParameter("saut", f.CrowdHop);
        mat.SetShaderParameter("cadence", f.CrowdRate);
        mat.SetShaderParameter("liesse_gain", f.CrowdCheerBoost);
        mat.SetShaderParameter("public_sombre", f.CrowdDim);
        mat.SetShaderParameter("liesse", 0f);
        mat.SetShaderParameter("recul_gris", desat);
        mat.SetShaderParameter("recul_part", mauve);
        mat.SetShaderParameter("recul_contraste", flatten);
        shared.RemoveAll(x => !IsInstanceValid(x));
        shared.Add(mat);
        return mat;
    }

    public override void _EnterTree() => GameEvents.KnockedOut += OnKnockedOut;
    public override void _ExitTree() => GameEvents.KnockedOut -= OnKnockedOut;

    void OnKnockedOut(Player victim, Player? by) => Exult(by?.Team ?? (victim.Team == Team.Orange ? Team.Bleu : Team.Orange));

    /// <summary>Groupes de spectateurs (repère de jeu, au-dessus des têtes) d'où partent les confettis.</summary>
    static readonly Vector3[] Stands = { new(-7.1f, 2.6f, 6.9f), new(3.9f, 2.6f, 7.0f), new(-2.8f, 2.2f, -6.6f), new(5.8f, 2.6f, -7.0f) };

    readonly List<CpuParticles3D> bursts = new();

    /// <summary>Confettis lancés au dernier K.O. (tests).</summary>
    public int ConfettiBursts { get; private set; }

    /// <summary>Lance la liesse du public (appelé à chaque K.O.), confettis à la couleur de l'équipe qui marque.</summary>
    public void Exult(Team scorer = Team.Orange)
    {
        cheer = 1f;
        int n = Tuning.C.Feel.CrowdConfetti;
        if (n <= 0) return;
        if (bursts.Count == 0)
            foreach (var p in Stands)
            {
                var b = new CpuParticles3D
                {
                    Emitting = false, OneShot = true, Amount = n, Lifetime = 1.8f, Explosiveness = 0.85f,
                    Position = p, Direction = Vector3.Up, Spread = 35f, InitialVelocityMin = 3.5f, InitialVelocityMax = 5.5f,
                    Gravity = new Vector3(0, -4f, 0), DampingMin = 1.5f, DampingMax = 2.5f,
                    AngularVelocityMin = -360f, AngularVelocityMax = 360f, LocalCoords = false,
                    Mesh = new QuadMesh { Size = new Vector2(0.11f, 0.07f) },
                    MaterialOverride = new StandardMaterial3D
                    {
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
                        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    },
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                AddChild(b);
                bursts.Add(b);
            }
        var team = AvatarBody.TeamColor(scorer);
        var ramp = new Gradient();
        ramp.SetColor(0, team);
        ramp.SetColor(1, team.Lerp(Colors.White, 0.55f));
        foreach (var b in bursts)
        {
            b.ColorInitialRamp = ramp;
            b.Restart();
        }
        ConfettiBursts = bursts.Count;
    }

    public override void _Process(double delta)
    {
        if (cheer <= 0f) return;
        float t = Mathf.Max(Tuning.C.Feel.CrowdCheerTime, 0.1f);
        cheer = Mathf.Max(0f, cheer - (float)delta / t);
        float k = cheer * cheer * (3f - 2f * cheer);
        foreach (var mat in shared) if (IsInstanceValid(mat)) mat.SetShaderParameter("liesse", k);
    }
}

