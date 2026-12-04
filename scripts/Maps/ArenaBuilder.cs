using System.Collections.Generic;
using Godot;
using DogeballVR.Visual;

namespace DogeballVR.Maps;

/// <summary>
/// Construit l'arène en greybox à partir d'une <see cref="MapData"/> : sol à grille, zones teintées par équipe,
/// mur de limite autour de la zone locale, murs et plafond invisibles, puis les props du level design.
/// Les couleurs viennent de <see cref="Palette"/> (provisoire). Aucune géométrie n'est codée en dur dans les scènes.
/// </summary>
public static class ArenaBuilder
{
    const float LimitWallHeight = 3f;

    /// <summary>L'arène construite et, par zone, le plateau qui monte avec le lift (zone, couverts, distributeur, pad).</summary>
    public record Result(Node3D Root, Dictionary<int, Node3D> Platforms);

    public static Result Build(MapData map, int localZoneId, bool pcProfile = true)
    {
        var root = new Node3D { Name = "Arena" };
        var platforms = new Dictionary<int, Node3D>();
        foreach (var z in map.Zones)
        {
            var platform = new Node3D { Name = $"Platform{z.Id}" };
            root.AddChild(platform);
            platforms[z.Id] = platform;
        }
        Node3D ParentOf(int zone) => platforms.TryGetValue(zone, out var p) ? p : root;

        bool customStadium = EsportStadiumBuilder.Handles(map.Decor);
        var decor = map.Decor == null || customStadium ? null : ModelLibrary.Instance(map.Decor);
        bool kc = decor != null || customStadium;
        if (kc) AddKcEnvironment(root, pcProfile, map.Ambiance); else AddEnvironment(root);
        AddFloor(root, map);
        if (customStadium)
        {
            EsportStadiumBuilder.Build(root, map);
            HideFloorMeshes(root);
        }
        else if (kc)
        {
            root.AddChild(decor!);
            var city = ModelLibrary.Instance(map.Decor + "_ville") ?? ModelLibrary.Instance("toit_ville");   // variantes du toit (autres cartes) : skyline commune
            if (city != null) root.AddChild(city);
            HideFloorMeshes(root);   // le toit du décor remplace la grille ; les collisions restent
        }
        AddZones(map, platforms, kc, pcProfile);
        var local = map.Zones.Find(z => z.Id == localZoneId);
        if (local != null) AddLimitWall(ParentOf(local.Id), map, local);
        AddBounds(root, map);
        if (map.IsRing) { AddRingExtras(root, map, kc); if (pcProfile) AddPcExtras(root, map, kc); }
        foreach (var prop in map.Props) AddProp(root, prop);
        foreach (var o in map.Obstacles) AddObstacle(ParentOf(o.Zone), o, kc);
        foreach (var def in map.BallSpawns) AddPedestal(ParentOf(def.Zone), def);
        return new Result(root, platforms);
    }

    /// <summary>Ciel, soleil et brume d'une ambiance : contraste pictural chaud/froid propre à chaque carte (jouabilité inchangée).</summary>
    record Mood(string Top, string Horizon, string Ground, string Sun, float SunEnergy, Vector3 SunRot, string Fill, float FillEnergy,
                string Fog, float FogDensity, float Ambient, float Glow, float Saturation, float Exposure);

    static readonly Dictionary<string, Mood> Moods = new()
    {
        // Solaris Dome / Croix Néon : ciel cobalt limpide, soleil doré net, ombre débouchée bleu-lavande
        ["jour"] = new("3575DC", "FFD7B2", "7B7FA8", "FFF0D4", 1.58f, new Vector3(-42, -38, 0), "86AEFF", 0.34f, "DCD8E4", 0.0068f, 0.42f, 0.50f, 1.12f, 0.94f),
        // Helios Concourse / Fosse croisée : fin d'après-midi ambrée, lumière rasante dramatique et ombres violet-ardoise
        ["chantier"] = new("3E6BC4", "FFB86B", "7E6A8E", "FFC575", 1.68f, new Vector3(-28, -68, 0), "8AA6F0", 0.36f, "ECC4A4", 0.0085f, 0.44f, 0.55f, 1.18f, 0.95f),
        // Tour 4v4 : crépuscule cuivre & magenta avec rim froid violet
        ["coucher"] = new("242F7D", "FF7852", "6F5076", "FF8B58", 1.50f, new Vector3(-14, 148, 0), "8292FA", 0.42f, "F48674", 0.0095f, 0.48f, 0.65f, 1.24f, 0.98f),
        // Néon Court, marché de nuit : indigo profond, clair de lune argenté + guirlandes chaudes
        ["nuit"] = new("070B26", "282D66", "1B1D3B", "9DB4FF", 0.55f, new Vector3(-52, 32, 0), "566ED8", 0.28f, "1E2452", 0.0098f, 0.62f, 0.92f, 1.22f, 1.06f),
        // La Fosse : matin portuaire brumeux, lumière nacrée contrastée
        ["brume"] = new("6A8FC2", "DCE4EC", "6D7B8E", "FFF0DA", 1.32f, new Vector3(-26, -135, 0), "94B6E0", 0.34f, "C7D3DF", 0.0105f, 0.50f, 0.40f, 1.02f, 0.96f),
    };

    /// <summary>Ciel dégradé, brume, soleil et lumière de débouchage ciel-sol. Glow uniquement sur PC.</summary>
    internal static void AddKcEnvironment(Node3D root, bool pcProfile, string? ambiance = null)
    {
        var m = Moods.TryGetValue(ambiance ?? "jour", out var mood) ? mood : Moods["jour"];
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(m.Top), SkyHorizonColor = new Color(m.Horizon), SkyCurve = 0.22f,
            GroundHorizonColor = new Color(m.Ground), GroundBottomColor = new Color("3A3856"),
            SunAngleMax = 18f, SunCurve = 0.08f,
        };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightSkyContribution = 0.85f,
            AmbientLightEnergy = m.Ambient,
            TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapExposure = m.Exposure, TonemapWhite = 6.5f,
            FogEnabled = true, FogLightColor = new Color(m.Fog), FogDensity = m.FogDensity, FogAerialPerspective = 0.60f, FogSkyAffect = 0.28f,
            GlowEnabled = pcProfile, GlowIntensity = m.Glow, GlowBloom = 0.04f, GlowHdrThreshold = 1.25f,
            AdjustmentEnabled = true, AdjustmentSaturation = m.Saturation, AdjustmentContrast = 1.10f,
        };
        root.AddChild(new WorldEnvironment { Environment = env });
        root.AddChild(new DirectionalLight3D
        {
            Name = "SunKey",
            RotationDegrees = m.SunRot, LightEnergy = m.SunEnergy, LightColor = new Color(m.Sun),
            ShadowEnabled = pcProfile, ShadowBias = 0.035f, ShadowNormalBias = 1.1f, ShadowBlur = 1.5f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits, DirectionalShadowMaxDistance = 52f,
        });
        // Débouchage ciel froid à l'opposé du soleil : sculpte les ombres et empêche tout aplatissement sombre
        root.AddChild(new DirectionalLight3D
        {
            Name = "SkyFill",
            RotationDegrees = new Vector3(-32f, m.SunRot.Y + 155f, 0f),
            LightEnergy = m.FillEnergy, LightColor = new Color(m.Fill), ShadowEnabled = false,
        });
        if (pcProfile) AddAirMotes(root, m.Sun);
        if (ambiance == "nuit" && pcProfile)   // marché de nuit : lumière chaude des guirlandes sur le terrain
            foreach (var p in new[] { new Vector3(-9, 7.5f, -5), new Vector3(9, 7.5f, -5), new Vector3(-9, 7.5f, 5), new Vector3(9, 7.5f, 5), new Vector3(0, 7.5f, 0) })
                root.AddChild(new OmniLight3D { Position = p, LightColor = new Color("FFC46A"), LightEnergy = 1.55f, OmniRange = 14f, OmniAttenuation = 0.75f });
    }

    static void AddAirMotes(Node3D root, string sunHex)
    {
        var grad = new GradientTexture2D
        {
            Width = 32,
            Height = 32,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
            Gradient = new Gradient
            {
                Colors = new[] { new Color(1f, 1f, 1f, 0.65f), new Color(1f, 1f, 1f, 0f) },
                Offsets = new[] { 0f, 1f },
            },
        };
        var motes = new CpuParticles3D
        {
            Name = "AirMotes",
            Amount = 44,
            Lifetime = 5.0f,
            Preprocess = 2.0f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(16f, 4.5f, 12f),
            Position = new Vector3(0, 4.5f, 0),
            Direction = new Vector3(0.4f, 0.15f, 0.2f),
            Spread = 35f,
            Gravity = new Vector3(0f, 0.03f, 0f),
            InitialVelocityMin = 0.15f,
            InitialVelocityMax = 0.42f,
            ScaleAmountMin = 0.4f,
            ScaleAmountMax = 1.0f,
            Color = new Color(sunHex, 0.35f),
            Mesh = new QuadMesh { Size = new Vector2(0.06f, 0.06f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                BillboardKeepScale = true,
                AlbedoTexture = grad,
                VertexColorUseAsAlbedo = true,
                NoDepthTest = false,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        root.AddChild(motes);
    }

    static void HideFloorMeshes(Node3D root)
    {
        foreach (var n in root.GetChildren())
            if (n is StaticBody3D body && body.Name.ToString().StartsWith("Floor"))
                foreach (var c in body.GetChildren())
                    if (c is MeshInstance3D m) m.Visible = false;
    }

    static void AddEnvironment(Node3D root)
    {
        // Arène sombre et calme (DA v3), ambiance indigo, aucun post-traitement (pas de glow, pas de SSAO) pour tenir sur Quest.
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Palette.Night,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.62f, 0.68f, 0.85f),
            AmbientLightEnergy = 0.8f,
        };
        root.AddChild(new WorldEnvironment { Environment = env });
        root.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-60, 30, 0), LightEnergy = 0.45f, ShadowEnabled = false });
    }

    /// <summary>Sol. Une fosse (obstacle « pit ») coupe le sol en deux dalles épaisses : les balles qui y tombent sont perdues.</summary>
    static void AddFloor(Node3D root, MapData map)
    {
        var b = map.Bounds;
        float x0 = b.MinX - 3f, x1 = b.MaxX + 3f, z0 = b.MinZ - 3f, z1 = b.MaxZ + 3f;
        var pit = map.Obstacles.Find(o => o.Kind == "pit");
        if (pit == null) { AddSlab(root, x0, x1, z0, z1, 0.2f); return; }
        if (map.PitRect is { } hole)
        {
            // Fosse carrée au centre (ring-out) : quatre dalles autour du trou, rebord clair de 0,3 m.
            float px0 = hole.X - hole.Sx / 2f, px1 = hole.X + hole.Sx / 2f, pz0 = hole.Z - hole.Sz / 2f, pz1 = hole.Z + hole.Sz / 2f;
            AddSlab(root, x0, x1, z0, pz0, 4.2f);
            AddSlab(root, x0, x1, pz1, z1, 4.2f);
            AddSlab(root, x0, px0, pz0, pz1, 4.2f);
            AddSlab(root, px1, x1, pz0, pz1, 4.2f);
            AddRim(root, px0, px1, pz0, pz1);
            return;
        }
        AddSlab(root, x0, x1, z0, pit.Z - pit.Sz / 2f, 4.2f);
        AddSlab(root, x0, x1, pit.Z + pit.Sz / 2f, z1, 4.2f);
    }

    /// <summary>Rebord de la fosse : bande claire de 0,3 m de large (visuelle, sans collision : le joueur peut s'y engager et tomber).</summary>
    static void AddRim(Node3D root, float x0, float x1, float z0, float z1)
    {
        const float w = 0.3f;
        void Strip(float cx, float cz, float sx, float sz) => root.AddChild(new MeshInstance3D
        {
            Name = "Rebord",
            Mesh = new BoxMesh { Size = new Vector3(sx, 0.04f, sz) },
            Position = new Vector3(cx, 0.02f, cz),
            MaterialOverride = Materials.Glow(Palette.Lines, 0.8f),
        });
        Strip((x0 + x1) / 2f, z0 + w / 2f, x1 - x0, w);
        Strip((x0 + x1) / 2f, z1 - w / 2f, x1 - x0, w);
        Strip(x0 + w / 2f, (z0 + z1) / 2f, w, z1 - z0 - 2 * w);
        Strip(x1 - w / 2f, (z0 + z1) / 2f, w, z1 - z0 - 2 * w);
    }

    /// <summary>
    /// Terrasses et tremplins du profil PC. Terrasse : bloc plein à parapet (les balles ne le traversent pas) ; tremplin : disque lumineux au sol.
    /// Décor continu (kc) : la terrasse prend l'habillage des abris (béton, socle, chapeau, bande de danger, liseré néon) et ses murets
    /// sont en béton clair coiffés d'un néon à la couleur de l'équipe ; la greybox (grille indigo, murets en aplat) tranchait sur le toit.
    /// </summary>
    static void AddPcExtras(Node3D root, MapData map, bool kc = false)
    {
        if (map.Pc == null) return;
        foreach (var t in map.Pc.Terraces)
        {
            var zone = map.Zones.Find(z => z.Id == t.Zone);
            var color = Palette.Team(zone?.Team ?? 0);
            var body = new StaticBody3D { Name = t.Id, Position = new Vector3(t.X, t.Sy / 2f, t.Z) };
            var blockSize = new Vector3(t.Sx, t.Sy, t.Sz);
            Material blockLook = kc ? KcShaders.Urban("beton") : Materials.Grid(Palette.Indigo, color.Darkened(0.35f));
            body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = blockSize }, MaterialOverride = blockLook });
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = blockSize } });
            if (kc)
            {
                AddObstacleTrim(body, blockSize, false);
                var pilMat = KcShaders.Urban("metal_sombre");
                var cornicheMat = KcShaders.Urban("beton_clair");
                foreach (float sx in new[] { -1f, 1f })
                    foreach (float sz in new[] { -1f, 1f })
                        body.AddChild(new MeshInstance3D
                        {
                            Mesh = new BoxMesh { Size = new Vector3(0.24f, t.Sy + 0.04f, 0.24f) },
                            Position = new Vector3(sx * (t.Sx * 0.5f - 0.06f), 0f, sz * (t.Sz * 0.5f - 0.06f)),
                            MaterialOverride = pilMat,
                        });
                body.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(t.Sx + 0.14f, 0.12f, t.Sz + 0.14f) },
                    Position = new Vector3(0f, t.Sy * 0.5f - 0.06f, 0f),
                    MaterialOverride = cornicheMat,
                });
            }
            root.AddChild(body);
            // Parapet : quatre murets fins sur le bord de la terrasse.
            const float th = 0.12f;
            void Wall(float cx, float cz, float sx, float sz)
            {
                var size = new Vector3(sx, t.ParapetHeight, sz);
                var w = new StaticBody3D { Name = $"{t.Id}_parapet", Position = new Vector3(cx, t.Sy + t.ParapetHeight / 2f, cz) };
                Material look = kc ? KcShaders.Urban("beton_clair") : Materials.Flat(color.Darkened(0.2f));
                w.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = look });
                if (kc)   // chapeau métallique + néon fin d'équipe sur le muret
                {
                    w.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(sx + 0.04f, 0.06f, sz + 0.04f) },
                        Position = new Vector3(0, t.ParapetHeight / 2f + 0.02f, 0),
                        MaterialOverride = KcShaders.Urban("metal_sombre"),
                    });
                    w.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(sx + 0.02f, 0.035f, sz + 0.02f) },
                        Position = new Vector3(0, t.ParapetHeight / 2f + 0.06f, 0),
                        MaterialOverride = KcShaders.Toon(color, color, 0, 1f, 1.45f),
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    });
                }
                w.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
                root.AddChild(w);
            }
            Wall(t.X, t.Z - t.Sz / 2f + th / 2f, t.Sx, th);
            Wall(t.X, t.Z + t.Sz / 2f - th / 2f, t.Sx, th);
            Wall(t.X - t.Sx / 2f + th / 2f, t.Z, th, t.Sz - 2 * th);
            Wall(t.X + t.Sx / 2f - th / 2f, t.Z, th, t.Sz - 2 * th);
        }
        foreach (var p in map.Pc.JumpPads)
        {
            var zone = map.Zones.Find(z => z.Id == p.Zone);
            if (kc && ModelLibrary.Instance("tremplin") is Node3D padModel)
            {
                padModel.Name = p.Id;
                padModel.Position = new Vector3(p.X, 0.02f, p.Z);
                padModel.Scale = Vector3.One * p.Radius;
                root.AddChild(padModel);
            }
            else
            {
                root.AddChild(new MeshInstance3D
                {
                    Name = p.Id,
                    Mesh = new CylinderMesh { TopRadius = p.Radius, BottomRadius = p.Radius, Height = 0.05f },
                    Position = new Vector3(p.X, 0.03f, p.Z),
                    MaterialOverride = Materials.Glow(Palette.Team(zone?.Team ?? 0), 1.2f),
                });
            }
        }
    }

    static void AddSlab(Node3D root, float x0, float x1, float z0, float z1, float thickness)
    {
        var size = new Vector3(x1 - x0, thickness, z1 - z0);
        var center = new Vector3((x0 + x1) / 2f, -thickness / 2f, (z0 + z1) / 2f);
        var floor = new StaticBody3D { Name = "Floor" };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = center });
        floor.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            Position = center,
            MaterialOverride = Materials.Grid(Palette.Floor, Palette.Lines.Darkened(0.55f)),
        });
        root.AddChild(floor);
    }

    /// <param name="kc">Décor continu (DA Knockout City) : pas de dalles, contours ni textes de zone peints au sol ; les zones physiques ne sont marquées que par les limites en jeu.</param>
    static void AddZones(MapData map, Dictionary<int, Node3D> platforms, bool kc = false, bool pcProfile = true)
    {
        bool liftActive = !(map.IsRing && pcProfile);
        foreach (var zone in map.Zones)
        {
            var root = platforms[zone.Id];
            var color = Palette.Team(zone.Team);
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(zone.FacingDegrees));
            if (kc)
            {
                if (zone.Lift != null && liftActive) AddLift(root, map, zone, kc, pcProfile);
                continue;
            }
            // Dalle teintée un peu au-dessus du sol (sans collision : le sol sert de support).
            root.AddChild(new MeshInstance3D
            {
                Name = $"Zone{zone.Id}",
                Mesh = new BoxMesh { Size = new Vector3(map.ZoneWidth - 0.1f, 0.02f, map.ZoneDepth - 0.1f) },
                Basis = basis,
                Position = zone.Center + new Vector3(0, 0.01f, 0),
                MaterialOverride = Materials.Grid(zone.Team == 0 ? Palette.FloorTeamA : Palette.FloorTeamB, color.Darkened(0.4f)),
            });
            // Contour de zone au sol, en couleur d'équipe.
            AddEdge(root, zone, basis, color, map.ZoneWidth, 0.06f, new Vector3(0, 0, -map.ZoneDepth * 0.5f));
            AddEdge(root, zone, basis, color, map.ZoneWidth, 0.06f, new Vector3(0, 0, map.ZoneDepth * 0.5f));
            AddEdge(root, zone, basis, color, 0.06f, map.ZoneDepth, new Vector3(-map.ZoneWidth * 0.5f, 0, 0));
            AddEdge(root, zone, basis, color, 0.06f, map.ZoneDepth, new Vector3(map.ZoneWidth * 0.5f, 0, 0));
            if (zone.Lift != null && liftActive) AddLift(root, map, zone, kc, pcProfile);
            // Nom d'équipe peint au sol : lisible sous les pieds du joueur VR. Le joueur PC le voit de loin, rasant et illisible :
            // DesktopPlayer cache le groupe « zone_label ».
            var label = new Label3D
            {
                Text = $"ÉQUIPE {zone.Team + 1}",
                Position = zone.Center + new Vector3(0, 0.03f, 0),
                RotationDegrees = new Vector3(-90, zone.FacingDegrees, 0),
                FontSize = 96,
                PixelSize = 0.006f,
                Modulate = color,
            };
            label.AddToGroup("zone_label");
            root.AddChild(label);
        }
    }

    /// <summary>Plateau qui monte avec le lift : dalle sous la zone (visible et solide seulement quand elle est haute) et pad rond.</summary>
    /// <param name="pcProfile">Faux en VR : le garde-corps devient une ligne au sol (voir plus bas).</param>
    static void AddLift(Node3D platform, MapData map, ZoneDef zone, bool kc = false, bool pcProfile = true)
    {
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(zone.FacingDegrees));
        var teamCol = Palette.Team(zone.Team);
        var size = new Vector3(map.ZoneWidth, 0.3f, map.ZoneDepth);
        var slab = new StaticBody3D { Name = "Plateau", Position = zone.Center + new Vector3(0, -0.17f, 0), Basis = basis };
        slab.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = kc ? KcShaders.Urban("metal_sombre") : Materials.Flat(Palette.Indigo) });
        slab.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        platform.AddChild(slab);
        // Garde-corps du bord avant (côté adverse) : 0,9 m, il retient les balles et sert d'appui visuel en hauteur.
        // Sécurité VR : il est posé exactement sur la limite de la zone physique et rien ne le porte dans la salle ;
        // un joueur en casque qui s'y appuierait tomberait au-delà de sa zone. En VR on ne montre ni barre ni surface
        // d'appui : une ligne au sol et un voile lumineux très transparent. La collision reste la même sur toutes les
        // machines (l'hôte simule les balles, qu'il soit PC ou VR) : elle retient les balles et couvre le joueur en haut.
        float rail = map.LiftRules.RailingHeight;
        if (rail > 0f)
        {
            var railSize = new Vector3(map.ZoneWidth, rail, 0.06f);
            var railing = new StaticBody3D { Name = "GardeCorps", Basis = basis, Position = zone.Center + basis * new Vector3(0, rail * 0.5f, -map.ZoneDepth * 0.5f), Visible = false, CollisionLayer = 0u };
            if (pcProfile)
            {
                if (kc)
                {
                    var steel = KcShaders.Urban("metal_sombre");
                    railing.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(map.ZoneWidth, 0.14f, 0.09f) }, Position = new Vector3(0, -rail * 0.5f + 0.07f, 0), MaterialOverride = steel });
                    railing.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(map.ZoneWidth, 0.07f, 0.09f) }, Position = new Vector3(0, rail * 0.5f - 0.035f, 0), MaterialOverride = steel });
                    railing.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(map.ZoneWidth, 0.03f, 0.10f) }, Position = new Vector3(0, rail * 0.5f + 0.01f, 0), MaterialOverride = KcShaders.Toon(teamCol, teamCol, 0, 1f, 1.3f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                    int posts = Mathf.Max(2, Mathf.RoundToInt(map.ZoneWidth / 2.5f) + 1);
                    for (int i = 0; i < posts; i++)
                    {
                        float px = Mathf.Lerp(-map.ZoneWidth * 0.5f + 0.08f, map.ZoneWidth * 0.5f - 0.08f, i / (float)(posts - 1));
                        railing.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.08f, rail, 0.08f) }, Position = new Vector3(px, 0f, 0f), MaterialOverride = steel });
                    }
                    var glass = new StandardMaterial3D
                    {
                        AlbedoColor = new Color(teamCol, 0.22f),
                        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                        Roughness = 0.12f,
                        Metallic = 0.15f,
                        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    };
                    railing.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(map.ZoneWidth - 0.12f, rail - 0.22f) }, MaterialOverride = glass, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                }
                else
                {
                    railing.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = railSize }, MaterialOverride = Materials.Glow(teamCol, 0.6f) });
                }
            }
            else
            {
                railing.AddChild(new MeshInstance3D { Name = "LigneDeBord", Mesh = new BoxMesh { Size = new Vector3(map.ZoneWidth, 0.02f, 0.1f) }, Position = new Vector3(0, -rail * 0.5f + 0.01f, 0), MaterialOverride = Materials.Glow(teamCol, 0.6f) });
                railing.AddChild(new MeshInstance3D { Name = "Voile", Mesh = new QuadMesh { Size = new Vector2(map.ZoneWidth, rail) }, MaterialOverride = Materials.Additive(new Color(teamCol, 0.12f)) });
            }
            railing.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = railSize } });
            platform.AddChild(railing);
        }
        float padR = zone.Lift!.Pad.Radius;
        if (kc)
        {
            var pad = new Node3D { Name = "LiftPad", Position = new Vector3(zone.Lift.Pad.X, 0.03f, zone.Lift.Pad.Z) };
            pad.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = padR, BottomRadius = padR + 0.04f, Height = 0.04f }, MaterialOverride = KcShaders.Urban("caoutchouc") });
            pad.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = padR * 0.80f, BottomRadius = padR * 0.82f, Height = 0.05f }, Position = new Vector3(0, 0.008f, 0), MaterialOverride = KcShaders.Urban("metal_sombre") });
            pad.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = padR * 0.78f, OuterRadius = padR * 0.90f, Rings = 24, RingSegments = 12 }, Position = new Vector3(0, 0.032f, 0), MaterialOverride = Materials.Glow(teamCol, 0.9f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            platform.AddChild(pad);
        }
        else
        {
            platform.AddChild(new MeshInstance3D
            {
                Name = "LiftPad",
                Mesh = new CylinderMesh { TopRadius = padR, BottomRadius = padR, Height = 0.03f },
                Position = new Vector3(zone.Lift.Pad.X, 0.03f, zone.Lift.Pad.Z),
                MaterialOverride = Materials.Glow(Palette.UiGrey, 1.2f),
            });
        }
    }

    static void AddEdge(Node3D root, ZoneDef zone, Basis basis, Color color, float sx, float sz, Vector3 offset)
    {
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(sx, 0.03f, sz) },
            Basis = basis,
            Position = zone.Center + basis * offset + new Vector3(0, 0.02f, 0),
            MaterialOverride = Materials.Glow(color),
        });
    }

    /// <summary>
    /// Mur de lumière magenta sur le pourtour de la zone du joueur : invisible de loin, il apparaît à l'approche
    /// du bord (le fondu par distance est dans le shader, qui lit la position de la caméra).
    /// </summary>
    static void AddLimitWall(Node3D root, MapData map, ZoneDef zone)
    {
        var material = Materials.LimitWall(Palette.Danger);
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(zone.FacingDegrees));
        float hw = map.ZoneWidth * 0.5f, hd = map.ZoneDepth * 0.5f;
        void Wall(float sx, float sz, Vector3 offset)
        {
            var wall = new MeshInstance3D
            {
                Name = "LimitWall",
                Mesh = new BoxMesh { Size = new Vector3(sx, LimitWallHeight, sz) },
                Basis = basis,
                Position = zone.Center + basis * offset + new Vector3(0, LimitWallHeight * 0.5f, 0),
                MaterialOverride = material,
            };
            wall.AddToGroup("limit_wall");   // Godot renomme les doublons : le joueur PC retrouve les 4 murs par ce groupe
            root.AddChild(wall);
        }
        Wall(map.ZoneWidth, 0.02f, new Vector3(0, 0, -hd));
        Wall(map.ZoneWidth, 0.02f, new Vector3(0, 0, hd));
        Wall(0.02f, map.ZoneDepth, new Vector3(-hw, 0, 0));
        Wall(0.02f, map.ZoneDepth, new Vector3(hw, 0, 0));
    }

    /// <summary>Maps en moulinet : joints entre plaques (sol continu), pylône central plein et lanceur lumineux au sommet.</summary>
    static void AddRingExtras(Node3D root, MapData map, bool kc = false)
    {
        if (map.Pc != null && !kc)
            foreach (var j in map.Pc.Joints)
                root.AddChild(new MeshInstance3D
                {
                    Name = j.Id,
                    Mesh = new BoxMesh { Size = new Vector3(j.Sx, 0.02f, j.Sz) },
                    Position = new Vector3(j.X, 0.012f, j.Z),
                    MaterialOverride = Materials.Grid(Palette.Indigo, Palette.Lines.Darkened(0.5f)),
                });
        if (map.Hub == null) return;
        var h = map.Hub;
        if (h.Rotor != null) root.AddChild(Rotor.Create(h, kc));
        // Le pylône est l'obstacle « pylone » du JSON (déjà construit avec les couverts) : ici seulement le lanceur.
        var launcher = new Node3D { Name = "Lanceur", Position = new Vector3(h.X, h.Launcher.Y, h.Z) };
        if (kc && ModelLibrary.Instance("moyeu_lanceur") is Node3D lm)
        {
            launcher.AddChild(lm);
        }
        else
        {
            launcher.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.42f, Height = 0.42f, IsHemisphere = true, RadialSegments = 24, Rings = 8 },
                Position = new Vector3(0, -0.2f, 0),
                Scale = new Vector3(1f, 0.55f, 1f),
                MaterialOverride = Materials.Glow(new Color("dff6ff"), 0.25f),
            });
            launcher.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.44f, OuterRadius = 0.5f, Rings = 32, RingSegments = 8 },
                Position = new Vector3(0, -0.2f, 0),
                MaterialOverride = Materials.Glow(new Color("7fe8ff"), 0.6f),
            });
        }
        root.AddChild(launcher);
    }

    /// <summary>Murs et plafond invisibles. Mur « rebound » : la balle rebondit fort dessus (jeu en ricochets).</summary>
    static void AddBounds(Node3D root, MapData map)
    {
        var b = map.Bounds;
        float w = b.MaxX - b.MinX, d = b.MaxZ - b.MinZ, cx = (b.MaxX + b.MinX) / 2, cz = (b.MaxZ + b.MinZ) / 2;
        float ch = b.CeilingHeight;
        var mat = b.WallKind == "rebound" ? new PhysicsMaterial { Bounce = 0.8f, Friction = 0.2f } : null;
        AddWall(root, new Vector3(0.4f, ch, d + 1), new Vector3(b.MinX - 0.2f, ch / 2, cz), mat);
        AddWall(root, new Vector3(0.4f, ch, d + 1), new Vector3(b.MaxX + 0.2f, ch / 2, cz), mat);
        AddWall(root, new Vector3(w + 1, ch, 0.4f), new Vector3(cx, ch / 2, b.MinZ - 0.2f), mat);
        AddWall(root, new Vector3(w + 1, ch, 0.4f), new Vector3(cx, ch / 2, b.MaxZ + 0.2f), mat);
        AddWall(root, new Vector3(w + 1, 0.4f, d + 1), new Vector3(cx, ch + 0.2f, cz), mat);
    }

    /// <summary>Groupe des murs d'enceinte invisibles (côtés de l'arène) : la caméra d'épaule des cartes en zones les traverse.</summary>
    public const string EnclosureGroup = "arena_enclosure";

    static void AddWall(Node3D root, Vector3 size, Vector3 position, PhysicsMaterial? material = null)
    {
        var wall = new StaticBody3D { Position = position, PhysicsMaterialOverride = material };
        wall.AddToGroup(EnclosureGroup);
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        root.AddChild(wall);
    }

    /// <summary>
    /// Obstacles du level design : couverts sculptés, plots de rebond, sol de fosse. Collisions exactes conservées.
    /// </summary>
    static void AddObstacle(Node3D root, ObstacleDef o, bool kc = false)
    {
        var size = new Vector3(o.Sx, o.Sy, o.Sz);
        var color = o.Kind switch { "bumper" => new Color("b7bcc8"), "pit" => new Color("14161b"), _ => new Color("7d838f") };
        var body = new StaticBody3D
        {
            Name = o.Id,
            Position = new Vector3(o.X, o.Y + o.Sy / 2f, o.Z),
            RotationDegrees = new Vector3(0, o.RotY, 0),
            PhysicsMaterialOverride = o.Kind == "bumper" ? new PhysicsMaterial { Bounce = 0.95f, Friction = 0.1f } : null,
        };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });

        bool placedModel = false;
        if (kc && o.Kind is not ("pit" or "hubfloor"))
        {
            float longSide = Mathf.Max(o.Sx, o.Sz), shortSide = Mathf.Min(o.Sx, o.Sz);
            bool swapped = o.Sz > o.Sx;
            string modelName = o.Kind == "bumper"
                ? "moyeu_pylone"
                : o.Sy <= 1.55f && longSide >= 1.8f
                    ? "abri_muret"
                    : o.Sy >= 1.8f && longSide >= 2.8f ? "abri_ecran" : "abri_pilier";
            if (ModelLibrary.Instance(modelName) is Node3D m)
            {
                m.Scale = modelName switch
                {
                    "moyeu_pylone" => new Vector3(o.Sx / 1.6f, o.Sy / 3.4f, o.Sz / 1.6f),
                    "abri_muret" => new Vector3(longSide / 3.2f, o.Sy / 1.25f, shortSide / 0.40f),
                    "abri_ecran" => new Vector3(longSide / 4.6f, o.Sy / 3.0f, shortSide / 0.8f),
                    _ => new Vector3(o.Sx, o.Sy / 2.4f, o.Sz),
                };
                if (swapped && modelName is "abri_muret" or "abri_ecran") m.RotationDegrees = new Vector3(0, 90f, 0);
                body.AddChild(m);
                placedModel = true;
            }
        }

        if (!placedModel)
        {
            Material look = kc
                ? (o.Kind == "bumper" ? KcShaders.Urban("metal_bleu", new Color("3F8FB5")) : KcShaders.Urban("beton"))
                : Materials.Flat(color);
            if (kc && look is ShaderMaterial sm && o.Kind != "pit") sm.NextPass = KcShaders.Outline(0.03f);
            body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = look, Visible = !(kc && o.Kind == "hubfloor") });
            int seed = 0;
            foreach (char ch in o.Id ?? "") seed += ch;
            if (kc && (o.Kind == "bumper" || o.Kind == "cover" || o.Kind == null)) AddObstacleTrim(body, size, o.Kind == "bumper", o.Kind == "bumper" || seed % 3 == 0);
        }
        root.AddChild(body);
    }

    /// <summary>Détails d'abri façon barrière de chantier texturée (repli si .glb absent).</summary>
    static void AddObstacleTrim(Node3D body, Vector3 size, bool pylon, bool stripes = true)
    {
        void Piece(Vector3 sz, float y, ShaderMaterial m, bool outline = true)
        {
            if (outline) m.NextPass = KcShaders.Outline(0.02f);
            body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = sz }, Position = new Vector3(0, y - size.Y / 2f, 0), MaterialOverride = m });
        }
        const float pad = 0.06f;
        var wide = new Vector3(size.X + pad, 0, size.Z + pad);
        Piece(new Vector3(wide.X, 0.16f, wide.Z), 0.08f, KcShaders.Urban("metal_sombre"));
        Piece(new Vector3(wide.X, 0.1f, wide.Z), size.Y - 0.05f, KcShaders.Urban("beton_clair"));
        float band = pylon ? 1.0f : Mathf.Min(0.7f, size.Y * 0.55f);
        var bandMat = stripes ? KcShaders.Toon(new Color("E8EDF6"), new Color("1E2538"), 4, 1f) : KcShaders.Urban("metal_sombre");
        Piece(new Vector3(size.X + 0.02f, 0.18f, size.Z + 0.02f), band, bandMat, false);
        var glow = KcShaders.Toon(new Color("E8EDF6"), new Color("E8EDF6"), 0, 1f, 1.1f);
        Piece(new Vector3(size.X + 0.02f, 0.035f, size.Z + 0.02f), size.Y - 0.13f, glow, false);
        if (pylon) Piece(new Vector3(size.X + 0.02f, 0.035f, size.Z + 0.02f), 2.3f, KcShaders.Toon(new Color("E8EDF6"), new Color("E8EDF6"), 0, 1f, 1.1f), false);
    }

    /// <summary>Piédestal d'un distributeur de balles : modèle sculpté sinon cylindre PBR texturé dont le sommet atteint la hauteur voulue.</summary>
    static void AddPedestal(Node3D root, BallSpawnDef def)
    {
        if (def.Kind != "dispenser") return;
        var body = new StaticBody3D { Name = def.Id, Position = new Vector3(def.X, def.Y / 2f, def.Z) };
        if (ModelLibrary.Instance("plot_distributeur") is Node3D pedModel)
        {
            pedModel.Scale = new Vector3(1f, def.Y, 1f);
            body.AddChild(pedModel);
        }
        else
        {
            body.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.32f, Height = def.Y },
                MaterialOverride = KcShaders.Urban("metal_sombre"),
            });
        }
        body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.3f, Height = def.Y } });
        body.AddChild(new PickupBeacon { TopY = def.Y, Position = new Vector3(0, -def.Y / 2f, 0) });   // plot hexagonal, faisceau et anneau de recharge
        root.AddChild(body);
    }

    /// <summary>Prop de level design. Couleur avec alpha (« #rrggbbaa ») : voile de lumière additif, traversable si Solid est faux.</summary>
    static void AddProp(Node3D root, PropDef prop)
    {
        if (prop.Model != null)
        {
            var model = ModelLibrary.Instance("props/" + prop.Model);
            if (model == null) return;
            var holder = new StaticBody3D { Name = prop.Model, Position = new Vector3(prop.X, prop.Y, prop.Z), RotationDegrees = new Vector3(0, prop.RotY, 0), Scale = Vector3.One * prop.Scale };
            holder.AddChild(model);
            if (prop.Solid && Bounds(model, Transform3D.Identity) is Aabb box)
                holder.AddChild(new CollisionShape3D { Position = box.GetCenter(), Shape = new BoxShape3D { Size = box.Size } });
            root.AddChild(holder);
            return;
        }
        var size = new Vector3(prop.SizeX, prop.SizeY, prop.SizeZ);
        var color = Color.FromString(prop.Color, new Color(0.54f, 0.56f, 0.6f));
        var body = new StaticBody3D { Name = "Prop", Position = new Vector3(prop.X, prop.Y, prop.Z) };
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = color.A < 1f ? Materials.Additive(color) : Materials.Flat(color),
        });
        if (prop.Solid) body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        root.AddChild(body);
    }

    /// <summary>Boîte englobante des maillages d'un modèle, dans le repère du modèle.</summary>
    static Aabb? Bounds(Node node, Transform3D xf)
    {
        Aabb? box = null;
        if (node is Node3D n3 && node.GetParent() != null) xf *= n3.Transform;
        if (node is MeshInstance3D mi && mi.Mesh != null) box = xf * mi.Mesh.GetAabb();
        foreach (var child in node.GetChildren())
            if (Bounds(child, xf) is Aabb b) box = box is Aabb a ? a.Merge(b) : b;
        return box;
    }
}
