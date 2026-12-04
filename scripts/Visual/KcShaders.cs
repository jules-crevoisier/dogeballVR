using System.Collections.Generic;
using Godot;

namespace DogeballVR.Visual;

/// <summary>
/// Gestionnaire des shaders Knockout City : PBR pictural (<c>kc_pbr.gdshader</c>) avec cartes cuites (Albedo, Normal,
/// ORM, Émission), projection triplanaire sans couture de l'architecture et micro-coups de pinceau ; repli toon/gouache
/// via <c>--look=toon|gouache</c>.
/// </summary>
public static class KcShaders
{
    public enum LookKind { Pbr, Toon, Gouache }
    public static LookKind Look { get; set; } = LookKind.Pbr;

    static Shader? toon, pbr, outline;
    static readonly Dictionary<string, Texture2D?> texCache = new();
    static readonly Dictionary<(ulong, bool, LookKind, bool), ShaderMaterial> converted = new();

    /// <summary>Lâche toutes les ressources en cache à la sortie pour éviter les fuites Godot.</summary>
    public static void ClearCache()
    {
        toon = pbr = outline = null;
        texCache.Clear();
        converted.Clear();
    }

    public static void ParseLook()
    {
        foreach (var a in Tools.DevFlags.Args)
            if (a.StartsWith("--look="))
                Look = a["--look=".Length..] switch { "toon" => LookKind.Toon, "gouache" => LookKind.Gouache, _ => LookKind.Pbr };
    }

    static Texture2D? Tex(string file)
    {
        if (texCache.TryGetValue(file, out var cached)) return cached;
        var path = $"res://assets/textures/{file}";
        var t = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        texCache[file] = t;
        return t;
    }

    static readonly Dictionary<string, (string c1, string c2, int pattern, float scale)> Kinds = new()
    {
        ["brique"] = ("#B5533C", "#8E3F30", 1, 0.5f),
        ["brique_jaune"] = ("#D9A441", "#B58530", 1, 0.5f),
        ["beton"] = ("#6A7290", "#545C78", 2, 1f),
        ["beton_clair"] = ("#C2C8DA", "#A8B0C4", 2, 1f),
        ["beton_zone"] = ("#747D9C", "#5E6684", 7, 1f),
        ["asphalte"] = ("#4A4E63", "#3E4256", 7, 1f),
        ["bois"] = ("#B07A45", "#8A5A30", 3, 1f),
        ["metal_bleu"] = ("#3E7B9C", "#2B5B78", 6, 1f),
        ["metal_sombre"] = ("#343C4F", "#262D3D", 6, 1f),
        ["danger"] = ("#F2C230", "#2A2C38", 4, 1f),
        ["fenetres"] = ("#232A4D", "#F6C56A", 5, 1f),
        ["herbe"] = ("#4E8F4A", "#3F7A3E", 2, 1f),
        ["feuillage"] = ("#4E8F4A", "#3F7A3E", 2, 1f),
        ["caoutchouc"] = ("#5A6072", "#444A5B", 0, 1f),
        ["tissu"] = ("#A8B0C2", "#8890A4", 0, 1f),
    };

    static (string baseName, float scale, Color tint, float rough, float metal, float nrmStr)? UrbanTexOf(int pattern, string? matName, Color tintOverride)
    {
        string key = (matName ?? "").ToLowerInvariant();
        if (key.Contains("feuillage") || key.Contains("herbe") || key.Contains("foliage"))
            return ("foliage_kc", 0.70f, Colors.White, 0.70f, 0f, 1.15f);
        if (key.Contains("caoutchouc") || key.Contains("rubber") || key.Contains("pneu"))
            return ("rubber_kc", 0.85f, tintOverride, 0.52f, 0.04f, 1.0f);
        if (key.Contains("tissu") || key.Contains("auvent") || key.Contains("bache") || key.Contains("fabric"))
            return ("fabric_kc", 0.90f, tintOverride, 0.80f, 0f, 0.95f);
        return pattern switch
        {
            1 => ("brick_kc", 0.36f, tintOverride, 0.84f, 0f, 1.25f),
            2 => ("concrete_kc", 0.24f, tintOverride, 0.82f, 0f, 1.0f),
            3 => ("wood_kc", 0.45f, tintOverride, 0.70f, 0f, 1.1f),
            6 => ("metal_kc", 0.38f, tintOverride, 0.36f, 0.42f, 1.05f),
            7 => ("asphalt_kc", 0.16f, tintOverride, 0.78f, 0f, 1.1f),
            _ => null,
        };
    }

    static void BindPbrSurface(ShaderMaterial m, int pattern, float scale, Color color, string? matName = null,
        float rough = 0.65f, float metal = 0f, bool isCharacter = false, bool customTint = false)
    {
        if (Look != LookKind.Pbr) return;
        m.SetShaderParameter("roughness_base", rough);
        m.SetShaderParameter("metallic_base", metal);
        m.SetShaderParameter("is_character", isCharacter);
        if (Tex("brush_detail_nrm.png") is Texture2D brush)
        {
            m.SetShaderParameter("use_brush_nrm", true);
            m.SetShaderParameter("brush_nrm_tex", brush);
            m.SetShaderParameter("brush_strength", isCharacter ? 0.14f : 0.22f);
        }
        if (pattern is >= 1 and <= 7 && pattern != 4 && pattern != 5 || (matName != null && (matName.Contains("feuillage") || matName.Contains("herbe") || matName.Contains("caoutchouc") || matName.Contains("tissu"))))
        {
            Color tCol;
            if (customTint)
            {
                float boost = pattern switch { 7 => 3.2f, 2 => 1.85f, 6 => 1.95f, _ => 1.80f };
                tCol = new Color(Mathf.Min(color.R * boost, 1.8f), Mathf.Min(color.G * boost, 1.8f), Mathf.Min(color.B * boost, 1.8f));
            }
            else if (matName == "brique_jaune") tCol = new Color("F0BE58");
            else if (matName == "beton_clair") tCol = new Color(1.58f, 1.56f, 1.52f);
            else if (matName == "beton") tCol = new Color(1.26f, 1.24f, 1.28f);
            else if (matName == "beton_zone") tCol = new Color(1.22f, 1.24f, 1.32f);
            else if (matName == "asphalte") tCol = new Color(1.05f, 1.08f, 1.15f);
            else if (matName == "metal_bleu") tCol = new Color("B8D8EE");
            else if (matName == "metal_sombre") tCol = new Color(0.75f, 0.80f, 0.92f);
            else if (matName is "brique" or "bois" or "herbe" or "feuillage") tCol = Colors.White;
            else tCol = new Color(Mathf.Min(color.R * 1.65f, 1.45f), Mathf.Min(color.G * 1.65f, 1.45f), Mathf.Min(color.B * 1.65f, 1.45f));

            if (UrbanTexOf(pattern, matName, tCol) is { } spec && Tex($"{spec.baseName}_alb.png") is Texture2D alb && Tex($"{spec.baseName}_nrm.png") is Texture2D nrm)
            {
                m.SetShaderParameter("use_triplanar", true);
                m.SetShaderParameter("tri_alb", alb);
                m.SetShaderParameter("tri_nrm", nrm);
                if (Tex($"{spec.baseName}_orm.png") is Texture2D orm)
                {
                    m.SetShaderParameter("use_tri_orm", true);
                    m.SetShaderParameter("tri_orm", orm);
                }
                m.SetShaderParameter("tri_scale", spec.scale);
                m.SetShaderParameter("tri_tint", new Vector3(spec.tint.R, spec.tint.G, spec.tint.B));
                m.SetShaderParameter("normal_strength", spec.nrmStr);
                m.SetShaderParameter("roughness_base", spec.rough);
                m.SetShaderParameter("metallic_base", spec.metal);
            }
        }
    }

    public static ShaderMaterial Toon(Color color, Color? alt = null, int pattern = 0, float scale = 1f, float emission = 0f)
    {
        Shader shader;
        if (Look == LookKind.Pbr) shader = pbr ??= GD.Load<Shader>("res://assets/shaders/kc_pbr.gdshader");
        else shader = toon ??= GD.Load<Shader>("res://assets/shaders/kc_toon.gdshader");
        var m = new ShaderMaterial { Shader = shader };
        if (Look == LookKind.Gouache)
        {
            m.SetShaderParameter("bands", 6f);
            m.SetShaderParameter("softness", 0.45f);
            m.SetShaderParameter("shadow_tint", new Color(0.72f, 0.66f, 0.8f));
            m.SetShaderParameter("rim_strength", 0.2f);
        }
        m.SetShaderParameter("base_color", color);
        m.SetShaderParameter("alt_color", alt ?? color);
        m.SetShaderParameter("pattern", pattern);
        m.SetShaderParameter("pattern_scale", scale);
        m.SetShaderParameter("emission_energy", emission);
        BindPbrSurface(m, pattern, scale, color);
        return m;
    }

    /// <summary>Crée un matériau PBR urbain à partir d'un nom connu (« beton_clair », « metal_bleu », « asphalte »…).</summary>
    public static ShaderMaterial Urban(string kindName, Color? tint = null, float scale = 1f, float emission = 0f)
    {
        (string c1, string c2, int pattern, float scale) k = Kinds.TryGetValue(kindName, out var found) ? found : ("#8C93AB", "#757D97", 2, 1f);
        Color c1 = tint ?? new Color(k.c1);
        Color c2 = tint?.Darkened(0.18f) ?? new Color(k.c2);
        var m = Toon(c1, c2, k.pattern, scale * k.scale, emission);
        if (Look == LookKind.Pbr) BindPbrSurface(m, k.pattern, scale * k.scale, c1, kindName, customTint: tint.HasValue);
        return m;
    }

    /// <summary>Contour d'encre : seulement avec le rendu toon (null sinon, ce qui laisse NextPass vide).</summary>
    public static ShaderMaterial? Outline(float width = 0.02f)
    {
        if (Look != LookKind.Toon) return null;
        outline ??= GD.Load<Shader>("res://assets/shaders/kc_outline.gdshader");
        var m = new ShaderMaterial { Shader = outline };
        m.SetShaderParameter("width", width);
        return m;
    }

    /// <summary>Remplace les matériaux d'un modèle glTF importé tout en conservant Albedo/Normal/ORM/Emission.</summary>
    public static void Apply(Node root, bool withOutline, bool isCharacter = false)
    {
        if (root is MeshInstance3D mi && mi.Mesh != null)
        {
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var src = mi.Mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                if (src == null) continue;
                string name = src.ResourceName ?? "";
                string low = name.ToLowerInvariant();
                // Verre / matériaux translucides : on préserve l'alpha PBR natif
                if (src.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || src.AlbedoColor.A < 0.98f || low.Contains("verre") || low.Contains("glass"))
                    continue;

                var key = (src.GetInstanceId(), withOutline, Look, isCharacter);
                if (converted.TryGetValue(key, out var done) && GodotObject.IsInstanceValid(done)) { mi.SetSurfaceOverrideMaterial(s, done); continue; }

                var color = src.AlbedoColor;
                ShaderMaterial m;
                // Supprime le suffixe Blender (.001) lors du lookup par nom
                int dot = low.IndexOf('.');
                string cleanName = dot > 0 ? low[..dot] : low;

                if (low.StartsWith("neon_") || (src.EmissionEnabled && src.EmissionEnergyMultiplier > 1.3f && src.AlbedoTexture == null && src.EmissionTexture == null))
                {
                    m = Toon(src.EmissionEnabled ? src.Emission : color, null, 0, 1f, withOutline ? 0.9f : Mathf.Max(src.EmissionEnergyMultiplier, 1.8f));
                }
                else if (src.AlbedoTexture != null)
                {
                    float em = src.EmissionEnabled ? src.EmissionEnergyMultiplier * (src.EmissionTexture != null ? 1.0f : 0.8f) : 0f;
                    m = Toon(color, null, 9, 1f, em);
                    m.SetShaderParameter("albedo_tex", src.AlbedoTexture);
                    if (Look == LookKind.Pbr)
                    {
                        m.SetShaderParameter("is_character", isCharacter);
                        if (src.NormalEnabled && src.NormalTexture != null)
                        {
                            m.SetShaderParameter("use_normal_tex", true);
                            m.SetShaderParameter("normal_tex", src.NormalTexture);
                            m.SetShaderParameter("normal_strength", Mathf.Clamp(src.NormalScale, 0.25f, 2.5f));
                        }
                        var ormTex = src.RoughnessTexture ?? src.MetallicTexture ?? src.AOTexture;
                        if (ormTex != null)
                        {
                            m.SetShaderParameter("use_orm_tex", true);
                            m.SetShaderParameter("orm_tex", ormTex);
                            m.SetShaderParameter("has_ao_in_orm", src.AOTexture != null);
                            m.SetShaderParameter("has_metal_in_orm", src.MetallicTexture != null || src.Metallic > 0.08f);
                        }
                        else
                        {
                            m.SetShaderParameter("roughness_base", src.Roughness);
                            m.SetShaderParameter("metallic_base", src.Metallic);
                        }
                        if (src.EmissionEnabled && src.EmissionTexture != null)
                        {
                            m.SetShaderParameter("use_emission_tex", true);
                            m.SetShaderParameter("emission_tex", src.EmissionTexture);
                        }
                    }
                }
                else if (cleanName == "peinture")
                {
                    m = Toon(Colors.White, null, 8);
                    if (Look == LookKind.Pbr) m.SetShaderParameter("is_character", isCharacter);
                }
                else if (Kinds.TryGetValue(cleanName, out var k))
                {
                    m = Toon(new Color(k.c1), new Color(k.c2), k.pattern, k.scale, 0f);
                    if (Look == LookKind.Pbr) BindPbrSurface(m, k.pattern, k.scale, new Color(k.c1), cleanName);
                }
                else
                {
                    m = Toon(color, null, 0, 1f, src.EmissionEnabled ? src.EmissionEnergyMultiplier * 0.8f : 0f);
                    if (Look == LookKind.Pbr) BindPbrSurface(m, 0, 1f, color, cleanName, src.Roughness, src.Metallic, isCharacter);
                }

                if (withOutline && !low.StartsWith("neon_") && cleanName is not ("oeil" or "pupille" or "peau_nez" or "bouche"))
                    m.NextPass = Outline();
                converted[key] = m;
                mi.SetSurfaceOverrideMaterial(s, m);
            }
        }
        foreach (var child in root.GetChildren()) Apply(child, withOutline, isCharacter);
    }
}

