// Rendu « PBR stylisé » Knockout City × peinture à la main : éclairage physique Burley + Schlick GGX,
// support complet des cartes cuites (Albedo, Normal tangent, ORM = AO/Roughness/Metallic, Émission)
// pour les modèles Blender glTF, projection triplanaire sans couture sur l'architecture urbaine,
// micro-relief au pinceau et liseré sculptural chaud/froid. Compatible Mobile & Compatibility.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx, cull_back;

#include "res://assets/shaders/kc_common.gdshaderinc"

uniform float roughness_base = 0.65;
uniform float metallic_base = 0.0;
uniform float rim_amount = 0.28;
uniform vec4 rim_tint_color : source_color = vec4(1.0, 0.88, 0.72, 1.0);
uniform float normal_strength = 1.0;
uniform float brush_strength = 0.22;
uniform float shadow_cavity = 0.18;
uniform bool is_character = false;

uniform bool use_normal_tex = false;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform bool use_orm_tex = false;
uniform bool has_ao_in_orm = true;
uniform bool has_metal_in_orm = true;
uniform sampler2D orm_tex : filter_linear_mipmap, repeat_enable;
uniform bool use_emission_tex = false;
uniform sampler2D emission_tex : source_color, filter_linear_mipmap, repeat_enable;

uniform bool use_triplanar = false;
uniform sampler2D tri_alb : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D tri_nrm : hint_normal, filter_linear_mipmap, repeat_enable;
uniform bool use_tri_orm = false;
uniform sampler2D tri_orm : filter_linear_mipmap, repeat_enable;
uniform float tri_scale = 0.35;
uniform vec3 tri_tint = vec3(1.0);

uniform bool use_brush_nrm = false;
uniform sampler2D brush_nrm_tex : hint_normal, filter_linear_mipmap, repeat_enable;

vec3 sample_tri_rgb(sampler2D tex, vec3 p, vec3 w, float s) {
    return texture(tex, p.zy * s).rgb * w.x
         + texture(tex, p.xz * s).rgb * w.y
         + texture(tex, p.xy * s).rgb * w.z;
}

vec3 sample_tri_world_perturb(sampler2D tex, vec3 p, vec3 w, float s, float strength) {
    vec2 nx_raw = texture(tex, p.zy * s).rg * 2.0 - 1.0;
    vec2 ny_raw = texture(tex, p.xz * s).rg * 2.0 - 1.0;
    vec2 nz_raw = texture(tex, p.xy * s).rg * 2.0 - 1.0;
    vec3 px = vec3(0.0, -nx_raw.y, nx_raw.x);
    vec3 py = vec3(ny_raw.x, 0.0, ny_raw.y);
    vec3 pz = vec3(nz_raw.x, -nz_raw.y, 0.0);
    return (px * w.x + py * w.y + pz * w.z) * strength;
}

void fragment() {
    vec3 n_w = normalize(wnorm);
    vec3 tw = pow(abs(n_w), vec3(4.0));
    tw /= max(tw.x + tw.y + tw.z, 1e-5);

    vec3 col;
    float ao = 1.0;
    float rough = roughness_base;
    float metal = metallic_base;
    float lit_window = 0.0;

    if (pattern == 9) {
        // Modèle glTF mappé en UV avec textures peintes/cuites
        col = texture(albedo_tex, UV).rgb * base_color.rgb;
        if (use_orm_tex) {
            vec3 orm = texture(orm_tex, UV).rgb;
            if (has_ao_in_orm) ao = clamp(orm.r, 0.15, 1.0);
            rough = clamp(orm.g, 0.08, 0.98);
            if (has_metal_in_orm) metal = clamp(orm.b, 0.0, 1.0);
        }
        if (use_normal_tex) {
            NORMAL_MAP = texture(normal_tex, UV).rgb;
            NORMAL_MAP_DEPTH = normal_strength;
        } else if (use_brush_nrm) {
            NORMAL_MAP = texture(brush_nrm_tex, UV * 3.5).rgb;
            NORMAL_MAP_DEPTH = brush_strength;
        }
    } else if (use_triplanar) {
        // Architecture et sols urbains en projection triplanaire sans couture
        float sc = tri_scale * pattern_scale;
        vec3 talb = sample_tri_rgb(tri_alb, wpos, tw, sc);
        // Lavis macro organique pour casser toute répétition de dalle sur les grands toits
        float macro = 0.90 + 0.20 * vnoise(wpos.xz * 0.11 + wpos.xy * 0.04);
        col = talb * tri_tint * macro;
        if (use_tri_orm) {
            vec3 torm = sample_tri_rgb(tri_orm, wpos, tw, sc);
            ao = clamp(torm.r, 0.20, 1.0);
            rough = clamp(torm.g, 0.10, 0.98);
            metal = clamp(torm.b, 0.0, 1.0);
        }
        vec3 pert = sample_tri_world_perturb(tri_nrm, wpos, tw, sc, normal_strength * 0.55);
        if (use_brush_nrm) pert += sample_tri_world_perturb(brush_nrm_tex, wpos, tw, 0.85, brush_strength * 0.45);
        vec3 perturbed_w = normalize(n_w + pert);
        NORMAL = normalize((VIEW_MATRIX * vec4(perturbed_w, 0.0)).xyz);
    } else if (pattern == 8) {
        // Peinture aux couleurs de sommet glTF (a = rugosité par matière)
        col = vcol.rgb * base_color.rgb;
        rough = clamp(vcol.a, 0.18, 0.95);
        if (use_brush_nrm) {
            vec3 pert = sample_tri_world_perturb(brush_nrm_tex, wpos, tw, 1.4, brush_strength * 0.42);
            NORMAL = normalize((VIEW_MATRIX * vec4(normalize(n_w + pert), 0.0)).xyz);
        }
    } else {
        col = surface(wpos, n_w);
        rough = pattern == 6 ? 0.36 : (pattern == 1 || pattern == 2 || pattern == 7 ? 0.84 : roughness_base);
        metal = pattern == 6 ? 0.38 : metallic_base;
        if (pattern == 5) {
            // Façades vitrées urbaines rétro-moderne : vitres réfléchissantes, certaines éclairées chaudement
            vec2 w = vec2(face_uv(wpos, n_w).x * pattern_scale / 3.0, face_uv(wpos, n_w).y * pattern_scale / 3.6);
            vec2 id = floor(w);
            vec2 f = fract(w);
            float frame = step(0.16, f.x) * step(f.x, 0.84) * step(0.18, f.y) * step(f.y, 0.82);
            float warm_lit = frame * step(0.62, hash(id));
            vec3 glass_dark = col * 0.42 + vec3(0.05, 0.08, 0.14);
            col = mix(col * 0.85, mix(glass_dark, alt_color.rgb, warm_lit * 0.85), frame);
            lit_window = warm_lit * 0.58;
            rough = mix(0.78, 0.12, frame);
            metal = mix(0.05, 0.25, frame);
        } else if (use_brush_nrm) {
            vec3 pert = sample_tri_world_perturb(brush_nrm_tex, wpos, tw, 0.9, brush_strength * 0.45);
            NORMAL = normalize((VIEW_MATRIX * vec4(normalize(n_w + pert), 0.0)).xyz);
        }
    }

    // Creux colorés façon peinture (jamais noirs) + AO physique
    col *= mix(vec3(0.72, 0.67, 0.86), vec3(1.0), mix(1.0, ao, shadow_cavity));
    ALBEDO = col;
    AO = ao;
    AO_LIGHT_AFFECT = 0.78;
    ROUGHNESS = rough;
    METALLIC = metal;
    SPECULAR = is_character ? 0.42 : mix(0.26, 0.52, metal);
    RIM = is_character ? 0.55 : rim_amount * 0.35;
    RIM_TINT = is_character ? 0.35 : 0.45;

    // Liseré sculptural sur les silhouetes supérieures (lisibilité immédiate des persos à 30 m)
    float fresnel = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), is_character ? 2.6 : 4.2);
    float sky_facing = clamp(n_w.y * 0.45 + 0.55, 0.22, 1.0);
    vec3 rim_glow = mix(col, rim_tint_color.rgb, 0.62) * fresnel * sky_facing * (is_character ? 0.22 : 0.012);

    vec3 em = col * (emission_energy + lit_window) + rim_glow;
    if (use_emission_tex) em += texture(emission_tex, UV).rgb * max(emission_energy, 1.0);
    EMISSION = em;
}
