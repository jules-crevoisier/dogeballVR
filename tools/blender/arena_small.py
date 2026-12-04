"""Pièces d'arène petites AAA Knockout City × peinture à la main (cuisson Cycles PBR 512px).

Génère :
- assets/models/plot_distributeur.glb : piédestal distributeur rétro-futuriste sculpté
  (hauteur totale 1.0 m centrée en Z [-0.5 .. +0.5], rayon max 0.32 m, <= 1 800 tris).
- assets/models/tremplin.glb : pad de saut pneumatique rétro-60s normalisé
  (rayon 1.0 m, hauteur 0.11 m posé à Z=0, 8 ailettes radiales, grille perforée,
   anneau lumineux cyan intégré avec bake_emission=True, <= 1 400 tris).

Usage :
    blender --background --python tools/blender/arena_small.py -- assets/models
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
TEX_DIR = os.path.join(ROOT, "assets", "textures")

import bpy  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Euler, Matrix, Vector  # noqa: E402

import kc_sculpt  # noqa: E402
import lib  # noqa: E402

TAU = math.pi * 2.0


def _tex(name: str):
    p = os.path.join(TEX_DIR, name)
    return p if os.path.exists(p) else None


def _smooth(ob):
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def _lathe_var(profile_rz, segments=24, r_mod=None, mat=None, name="Lathe", loc=(0, 0, 0)):
    """Révolution [(r, z), ...] avec modulation radiale optionnelle r_mod(angle, r, z) -> rayon."""
    bm = bmesh.new()
    rings = []
    for r, z in profile_rz:
        if r <= 1e-4:
            rings.append([bm.verts.new((0.0, 0.0, z))])
        else:
            ring = []
            for k in range(segments):
                a = TAU * k / segments
                rr = r_mod(a, r, z) if r_mod else r
                ring.append(bm.verts.new((rr * math.cos(a), rr * math.sin(a), z)))
            rings.append(ring)
    for a, b in zip(rings, rings[1:]):
        if len(a) == 1 and len(b) > 1:
            for k in range(segments):
                bm.faces.new((a[0], b[k], b[(k + 1) % segments]))
        elif len(a) > 1 and len(b) == 1:
            for k in range(segments):
                bm.faces.new((a[k], b[0], a[(k + 1) % segments]))
        elif len(a) > 1 and len(b) > 1:
            for k in range(segments):
                bm.faces.new((a[k], a[(k + 1) % segments], b[(k + 1) % segments], b[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    ob.location = loc
    bpy.context.collection.objects.link(ob)
    if mat:
        ob.data.materials.append(mat)
    return _smooth(ob)


def _bolt_hex(loc, r=0.014, h=0.012, rot=(0, 0, 0), mat=None, name="Bolt"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=True, segments=6, radius1=r, radius2=r * 0.72, depth=h)
    bmesh.ops.translate(bm, vec=(0, 0, h * 0.5), verts=bm.verts)
    m = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    if mat:
        ob.data.materials.append(mat)
    return _smooth(ob)


def _mat_fluted_column():
    name = "plot_col_vents"
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    # Évents verticaux périodiques en Z (lamelles d'aération peintes et en relief)
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.wave_type = "BANDS"
    wv.bands_direction = "Z"
    wv.wave_profile = "SAW"
    wv.inputs["Scale"].default_value = 11.0
    wv.inputs["Distortion"].default_value = 0.0
    nt.links.new(tc.outputs["Object"], wv.inputs["Vector"])

    # Masque de zone d'évents (z dans [-0.20, +0.20])
    az = nt.nodes.new("ShaderNodeMath")
    az.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["Z"], az.inputs[0])
    vent_z = nt.nodes.new("ShaderNodeMapRange")
    vent_z.inputs["From Min"].default_value = 0.22
    vent_z.inputs["From Max"].default_value = 0.16
    nt.links.new(az.outputs["Value"], vent_z.inputs["Value"])

    vent_slot = nt.nodes.new("ShaderNodeMapRange")
    vent_slot.inputs["From Min"].default_value = 0.35
    vent_slot.inputs["From Max"].default_value = 0.55
    nt.links.new(wv.outputs["Fac"], vent_slot.inputs["Value"])

    vent_mask = nt.nodes.new("ShaderNodeMath")
    vent_mask.operation = "MULTIPLY"
    nt.links.new(vent_z.outputs["Result"], vent_mask.inputs[0])
    nt.links.new(vent_slot.outputs["Result"], vent_mask.inputs[1])

    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 10.0
    ns.inputs["Detail"].default_value = 5.0
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    body_col = nt.nodes.new("ShaderNodeMix")
    body_col.data_type = "RGBA"
    body_col.inputs["A"].default_value = kc_sculpt.hex_lin("#2B3D58")
    body_col.inputs["B"].default_value = kc_sculpt.hex_lin("#3D5374")
    nt.links.new(ns.outputs["Fac"], body_col.inputs["Factor"])

    final_col = nt.nodes.new("ShaderNodeMix")
    final_col.data_type = "RGBA"
    final_col.inputs["B"].default_value = kc_sculpt.hex_lin("#141926")
    nt.links.new(vent_mask.outputs["Value"], final_col.inputs["Factor"])
    nt.links.new(body_col.outputs["Result"], final_col.inputs["A"])
    nt.links.new(final_col.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Roughness"].default_value = 0.48
    bsdf.inputs["Metallic"].default_value = 0.26

    bmp = nt.nodes.new("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = 0.42
    bmp.inputs["Distance"].default_value = 0.008
    nt.links.new(vent_mask.outputs["Value"], bmp.inputs["Height"])
    nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def build_plot_distributeur(out_glb: str):
    """Piédestal distributeur rétro-futuriste : Z exact [-0.5 .. +0.5], rayon max 0.32 m, <= 1 800 tris."""
    lib.reset()
    objs = []

    mat_rubber = kc_sculpt.make_image_mat(
        "plot_rubber",
        _tex("rubber_kc_alb.png"),
        _tex("rubber_kc_nrm.png"),
        rough=0.62,
        scale=1.8,
        tint="#2E3342",
    ) if _tex("rubber_kc_alb.png") else kc_sculpt.make_painterly_mat("plot_rubber", "#2E3342", "#1E222E", rough_a=0.62)

    mat_steel = kc_sculpt.make_painterly_mat(
        "plot_steel", "#C0CADB", "#8590A6", rough_a=0.28, rough_b=0.40, metallic=0.40, noise_scale=16.0, bump_strength=0.14
    )
    mat_cup = kc_sculpt.make_painterly_mat(
        "plot_cup", "#415472", "#2C3A52", rough_a=0.38, rough_b=0.52, metallic=0.28, noise_scale=12.0, bump_strength=0.15
    )
    mat_dish = kc_sculpt.make_painterly_mat(
        "plot_dish", "#262B38", "#343B4D", rough_a=0.55, rough_b=0.68, metallic=0.05, noise_scale=16.0, bump_strength=0.22
    )
    mat_accent = kc_sculpt.make_painterly_mat(
        "plot_accent", "#52D2E8", "#2B9AB4", rough_a=0.32, metallic=0.15, noise_scale=12.0, bump_strength=0.08
    )

    # 1. Socle caoutchouc biseauté (z = -0.500 .. -0.335, max r = 0.315 <= 0.32)
    base_prof = [
        (0.0, -0.500),
        (0.296, -0.500),
        (0.315, -0.482),
        (0.315, -0.422),
        (0.284, -0.386),
        (0.268, -0.352),
        (0.236, -0.335),
        (0.0, -0.335),
    ]
    objs.append(_lathe_var(base_prof, segments=20, mat=mat_rubber, name="Socle"))

    for k in range(6):
        a = TAU * k / 6.0
        objs.append(_bolt_hex(
            (math.cos(a) * 0.280, math.sin(a) * 0.280, -0.382),
            r=0.015,
            h=0.010,
            rot=(0.45 * math.sin(a), -0.45 * math.cos(a), 0.0),
            mat=mat_steel,
            name=f"BoulonSocle{k}",
        ))

    # 2. Colonne cannelée à évents (8 cannelures marquées)
    def flute(a, r, z):
        amp = 0.015 * max(0.0, min(1.0, 1.0 - (abs(z) - 0.16) / 0.14))
        return r + amp * math.cos(8.0 * a)

    col_prof = [
        (0.215, -0.338),
        (0.195, -0.260),
        (0.175, -0.140),
        (0.162, 0.000),
        (0.175, 0.140),
        (0.195, 0.260),
        (0.212, 0.335),
    ]
    objs.append(_lathe_var(col_prof, segments=24, r_mod=flute, mat=_mat_fluted_column(), name="Colonne"))

    # 3. Colliers en acier brossé (bas, ceinture centrale, haut)
    collars = [
        (-0.335, 0.232, 0.042),
        (0.000, 0.194, 0.044),
        (0.318, 0.228, 0.044),
    ]
    for idx, (cz, cr, ch) in enumerate(collars):
        cprof = [
            (cr - 0.025, cz - ch * 0.5),
            (cr, cz - ch * 0.35),
            (cr + 0.008, cz),
            (cr, cz + ch * 0.35),
            (cr - 0.025, cz + ch * 0.5),
        ]
        objs.append(_lathe_var(cprof, segments=20, mat=mat_steel, name=f"Collier{idx}"))

    # 4. Coupelle d'accueil évasée en haut (sommet exact à +0.500, r_max = 0.312 <= 0.32)
    cup_outer = [
        (0.195, 0.335),
        (0.242, 0.375),
        (0.292, 0.430),
        (0.312, 0.470),
        (0.308, 0.494),
        (0.286, 0.500),
        (0.262, 0.498),
    ]
    objs.append(_lathe_var(cup_outer, segments=24, mat=mat_cup, name="CoupelleExt"))

    # Liseré rétro cyan sur le haut de la coupelle
    rim_prof = [
        (0.288, 0.440),
        (0.308, 0.456),
        (0.314, 0.468),
        (0.305, 0.478),
        (0.286, 0.460),
    ]
    objs.append(_lathe_var(rim_prof, segments=24, mat=mat_accent, name="Lisere"))

    # Intérieur concave caoutchouté de la coupelle
    dish_prof = [
        (0.264, 0.498),
        (0.225, 0.482),
        (0.155, 0.462),
        (0.080, 0.450),
        (0.000, 0.446),
    ]
    objs.append(_lathe_var(dish_prof, segments=20, mat=mat_dish, name="CoupelleInt"))

    out_path = os.path.join(out_glb, "plot_distributeur.glb")
    target, tris = kc_sculpt.bake_pbr_object(
        objs,
        out_path,
        tex_size=512,
        samples=16,
        unwrap=True,
        ao_dist=0.30,
        bake_emission=False,
        name="PlotDistributeur",
        jpeg_albedo=True,
    )
    zs = [v.co.z for v in target.data.vertices]
    rs = [math.hypot(v.co.x, v.co.y) for v in target.data.vertices]
    print(f"[PlotDistributeur] Z=[{min(zs):.4f}, {max(zs):.4f}] max_r={max(rs):.4f} tris={tris}")
    return tris


def _mat_perforated_grille():
    name = "tremplin_grille_mat"
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.feature = "F1"
    vor.inputs["Scale"].default_value = 18.0
    vor.inputs["Randomness"].default_value = 0.08
    nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])

    # Trous circulaires nets sur grille d'acier brossé
    hole = nt.nodes.new("ShaderNodeMapRange")
    hole.inputs["From Min"].default_value = 0.22
    hole.inputs["From Max"].default_value = 0.29
    nt.links.new(vor.outputs["Distance"], hole.inputs["Value"])

    col_mix = nt.nodes.new("ShaderNodeMix")
    col_mix.data_type = "RGBA"
    col_mix.inputs["A"].default_value = kc_sculpt.hex_lin("#131722")
    col_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#737F99")
    nt.links.new(hole.outputs["Result"], col_mix.inputs["Factor"])
    nt.links.new(col_mix.outputs["Result"], bsdf.inputs["Base Color"])

    mr_r = nt.nodes.new("ShaderNodeMapRange")
    mr_r.inputs["To Min"].default_value = 0.85
    mr_r.inputs["To Max"].default_value = 0.34
    nt.links.new(hole.outputs["Result"], mr_r.inputs["Value"])
    nt.links.new(mr_r.outputs["Result"], bsdf.inputs["Roughness"])

    mr_m = nt.nodes.new("ShaderNodeMapRange")
    mr_m.inputs["To Min"].default_value = 0.05
    mr_m.inputs["To Max"].default_value = 0.38
    nt.links.new(hole.outputs["Result"], mr_m.inputs["Value"])
    nt.links.new(mr_m.outputs["Result"], bsdf.inputs["Metallic"])

    bmp = nt.nodes.new("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = 0.65
    bmp.inputs["Distance"].default_value = 0.008
    nt.links.new(hole.outputs["Result"], bmp.inputs["Height"])
    nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def _radial_fin(angle: float, r0=0.675, r1=0.995, z_bot=0.015, z_top=0.110, w=0.044, mat=None):
    """Ailette radiale chanfreinée entre r0 et r1."""
    bm = bmesh.new()
    hw = w * 0.5
    ht = w * 0.32
    pts_bot = [(r0, -hw, z_bot), (r1, -hw * 0.85, z_bot), (r1, hw * 0.85, z_bot), (r0, hw, z_bot)]
    pts_top = [(r0 + 0.02, -ht, z_top), (r1 - 0.055, -ht * 0.82, z_top - 0.016), (r1 - 0.055, ht * 0.82, z_top - 0.016), (r0 + 0.02, ht, z_top)]
    vb = [bm.verts.new(p) for p in pts_bot]
    vt = [bm.verts.new(p) for p in pts_top]
    for i in range(4):
        j = (i + 1) % 4
        bm.faces.new((vb[i], vb[j], vt[j], vt[i]))
    bm.faces.new(vt)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.transform(bm, matrix=Matrix.Rotation(angle, 4, "Z"), verts=bm.verts)
    me = bpy.data.meshes.new("Ailette")
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("Ailette", me)
    bpy.context.collection.objects.link(ob)
    if mat:
        ob.data.materials.append(mat)
    return _smooth(ob)


def build_tremplin(out_glb: str):
    """Pad de saut pneumatique rétro-60s : rayon 1.0 m, hauteur 0.11 m posé à Z=0, <= 1 400 tris, bake_emission=True."""
    lib.reset()
    objs = []

    mat_skirt = kc_sculpt.make_image_mat(
        "tremplin_rubber",
        _tex("rubber_kc_alb.png"),
        _tex("rubber_kc_nrm.png"),
        rough=0.64,
        scale=1.6,
        tint="#252A36",
    ) if _tex("rubber_kc_alb.png") else kc_sculpt.make_painterly_mat("tremplin_rubber", "#252A36", "#181B24", rough_a=0.64)

    mat_crown = kc_sculpt.make_painterly_mat(
        "tremplin_crown", "#525D76", "#394256", rough_a=0.38, rough_b=0.50, metallic=0.36, noise_scale=8.0, bump_strength=0.16
    )
    mat_fin = kc_sculpt.make_painterly_mat(
        "tremplin_fin", "#8E9BB5", "#606B82", rough_a=0.32, rough_b=0.44, metallic=0.38, noise_scale=12.0, bump_strength=0.14
    )
    mat_glow_cyan = kc_sculpt.make_painterly_mat(
        "tremplin_cyan_glow",
        "#48ECFF",
        "#22B6D6",
        rough_a=0.20,
        rough_b=0.30,
        metallic=0.0,
        noise_scale=10.0,
        bump_strength=0.06,
        emission_color="#4EEFFF",
        emission_strength=1.45,
    )
    mat_cavity = kc_sculpt.make_painterly_mat(
        "tremplin_cavity", "#141822", "#1B202E", rough_a=0.88, metallic=0.0, bump_strength=0.10
    )

    # 1. Jupe caoutchouc au sol (Z = 0.000 .. 0.036, R_max = 1.000)
    skirt_prof = [
        (0.0, 0.000),
        (1.000, 0.000),
        (0.996, 0.022),
        (0.968, 0.036),
        (0.0, 0.036),
    ]
    objs.append(_lathe_var(skirt_prof, segments=32, mat=mat_skirt, name="Jupe"))

    # 2. Couronne chanfreinée métallique (Z = 0.030 .. 0.094)
    crown_prof = [
        (0.968, 0.030),
        (0.935, 0.068),
        (0.875, 0.094),
        (0.688, 0.094),
        (0.672, 0.078),
        (0.550, 0.078),
    ]
    objs.append(_lathe_var(crown_prof, segments=32, mat=mat_crown, name="Couronne"))

    # 3. Anneau lumineux cyan doux intégré dans la gorge (Z = 0.080 .. 0.095)
    ring_prof = [
        (0.672, 0.080),
        (0.664, 0.095),
        (0.562, 0.095),
        (0.552, 0.080),
    ]
    objs.append(_lathe_var(ring_prof, segments=32, mat=mat_glow_cyan, name="AnneauCyan"))

    # 4. Chambre pneumatique sombre sous la grille (Z = 0.055)
    cav_prof = [
        (0.0, 0.055),
        (0.554, 0.055),
        (0.554, 0.082),
    ]
    objs.append(_lathe_var(cav_prof, segments=24, mat=mat_cavity, name="Chambre"))

    # 5. Grille centrale perforée légèrement bombée jusqu'à Z = 0.110
    grille_prof = [
        (0.556, 0.082),
        (0.542, 0.098),
        (0.420, 0.105),
        (0.220, 0.109),
        (0.000, 0.110),
    ]
    objs.append(_lathe_var(grille_prof, segments=24, mat=_mat_perforated_grille(), name="Grille"))

    # Moyeu central sculpté + 4 traverses de grille
    hub_prof = [
        (0.115, 0.102),
        (0.096, 0.110),
        (0.000, 0.110),
    ]
    objs.append(_lathe_var(hub_prof, segments=12, mat=mat_fin, name="Moyeu"))

    # 6. 8 ailettes radiales chanfreinées (sommet à Z = 0.110)
    for k in range(8):
        objs.append(_radial_fin(TAU * k / 8.0, mat=mat_fin))

    out_path = os.path.join(out_glb, "tremplin.glb")
    target, tris = kc_sculpt.bake_pbr_object(
        objs,
        out_path,
        tex_size=512,
        samples=16,
        unwrap=True,
        ao_dist=0.25,
        bake_emission=True,
        name="Tremplin",
        jpeg_albedo=True,
    )
    zs = [v.co.z for v in target.data.vertices]
    rs = [math.hypot(v.co.x, v.co.y) for v in target.data.vertices]
    print(f"[Tremplin] Z=[{min(zs):.4f}, {max(zs):.4f}] max_r={max(rs):.4f} tris={tris}")
    return tris


def main(out_dir: str, targets=None):
    os.makedirs(out_dir, exist_ok=True)
    builders = {
        "plot_distributeur": build_plot_distributeur,
        "tremplin": build_tremplin,
    }
    for nm in targets or list(builders):
        builders[nm](out_dir)


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    out = argv[0] if argv else os.path.join(ROOT, "assets", "models")
    main(out, argv[1:] or None)
