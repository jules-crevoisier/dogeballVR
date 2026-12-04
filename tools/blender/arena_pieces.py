"""Obstacles neutres & pièces mécaniques du Moyeu (DA Knockout City × Streamline Moderne).

Génère dans `assets/models/` :
- abri_muret.glb    (3.20 × 0.40 × 1.25 m en Blender, centré (0,0,0), matériaux KcShaders + bevels pondérés)
- abri_pilier.glb   (1.00 × 1.00 × 2.40 m en Blender, centré (0,0,0), matériaux KcShaders + bevels pondérés)
- abri_ecran.glb    (4.60 × 0.80 × 3.00 m en Blender, centré (0,0,0), matériaux KcShaders + curve_tube + verre_ecran α=0.25)
- moyeu_pylone.glb  (1.60 × 1.60 × 3.40 m en Blender, centré (0,0,0), cuisson PBR Cycles neutre 512 px)
- moyeu_rotor.glb   (8.00 × 0.28 × 2.40 m en Blender, tambour r=0.58 m, cuisson PBR Cycles neutre 512 px chevrons blanc/anthracite)
- moyeu_lanceur.glb (centré autour de (0, 0, -0.2) en Blender, coupole lathe + buse évasée + anneau cyan 1.4, cuisson PBR 512 px)

Contraintes critiques :
- 100 % NEUTRE (aucune couleur d'équipe orange/bleu ni jaune pur).
- Chaque obstacle est strictement inscrit dans sa boîte de collision Godot (tolérance <= 3 cm) et <= 2 500 tris.

Usage :
    /home/antigravity/.local/blender/blender-4.2.5-linux-x64/blender --background --python tools/blender/arena_pieces.py -- assets/models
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

import kc  # noqa: E402
import kc_sculpt  # noqa: E402
import lib  # noqa: E402

TAU = math.pi * 2.0


def _tex(name: str):
    p = os.path.join(TEX_DIR, name)
    return p if os.path.exists(p) else None


def _smooth_and_wn(obj, angle_deg: float = 60.0):
    me = obj.data
    for p in me.polygons:
        p.use_smooth = True
    try:
        me.set_sharp_from_angle(angle=math.radians(angle_deg))
    except Exception:
        pass
    bpy.context.view_layer.objects.active = obj
    w = obj.modifiers.new("wn", "WEIGHTED_NORMAL")
    w.keep_sharp = True
    w.weight = 50
    with bpy.context.temp_override(object=obj, active_object=obj):
        bpy.ops.object.modifier_apply(modifier=w.name)
    return obj


def _bevel_and_wn(obj, width: float = 0.018, segs: int = 2, angle_deg: float = 34.0):
    if width > 0:
        bpy.context.view_layer.objects.active = obj
        m = obj.modifiers.new("bev", "BEVEL")
        m.width = width
        m.segments = segs
        m.profile = 0.6
        m.limit_method = "ANGLE"
        m.angle_limit = math.radians(angle_deg)
        m.use_clamp_overlap = True
        with bpy.context.temp_override(object=obj, active_object=obj):
            bpy.ops.object.modifier_apply(modifier=m.name)
    return _smooth_and_wn(obj, 62.0)


def _new_obj(bm, mat, name: str):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    if mat:
        ob.data.materials.append(mat)
    return ob


def _kbox(size, loc, kind_or_mat, name, bevel=0.016, segs=2, rot=(0, 0, 0)):
    mat = kc.kmat(kind_or_mat) if isinstance(kind_or_mat, str) else kind_or_mat
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    ob = _new_obj(bm, mat, name)
    ob.location = loc
    ob.rotation_euler = rot
    if bevel > 0:
        _bevel_and_wn(ob, bevel, segs)
    else:
        _smooth_and_wn(ob)
    return ob


def _extrude_xz_profile(poly_xz, depth_y: float, mat, name: str, loc=(0, 0, 0), bevel: float = 0.014, segs: int = 2):
    """Extrude un profil 2D [(x, z), ...] symétrique en Y [-depth_y/2, +depth_y/2]."""
    bm = bmesh.new()
    vs = [bm.verts.new((x, -depth_y * 0.5, z)) for (x, z) in poly_xz]
    f = bm.faces.new(vs)
    ext = bmesh.ops.extrude_face_region(bm, geom=[f])
    nv = [g for g in ext["geom"] if isinstance(g, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, vec=(0.0, depth_y, 0.0), verts=nv)
    ob = _new_obj(bm, mat, name)
    ob.location = loc
    if bevel > 0:
        _bevel_and_wn(ob, bevel, segs)
    else:
        _smooth_and_wn(ob)
    return ob


def _chamfered_prism_z(rx: float, ry: float, z0: float, z1: float, ch_top: float, ch_bot: float, mat, name: str, loc=(0, 0, 0), bevel: float = 0.012):
    """Prisme octogonal symétrique X/Y avec chanfreins aux 4 coins et évasement possible bas/haut."""
    def oct_ring(hx, hy, ch, z):
        ch = min(ch, hx * 0.48, hy * 0.48)
        pts = [
            (-hx + ch, -hy, z), (hx - ch, -hy, z),
            (hx, -hy + ch, z), (hx, hy - ch, z),
            (hx - ch, hy, z), (-hx + ch, hy, z),
            (-hx, hy - ch, z), (-hx, -hy + ch, z),
        ]
        return pts

    rx0, ry0 = (rx[0], ry[0]) if isinstance(rx, tuple) else (rx, ry)
    rx1, ry1 = (rx[1], ry[1]) if isinstance(rx, tuple) else (rx, ry)
    bm = bmesh.new()
    r_bot = [bm.verts.new(p) for p in oct_ring(rx0, ry0, ch_bot, z0)]
    r_top = [bm.verts.new(p) for p in oct_ring(rx1, ry1, ch_top, z1)]
    for i in range(8):
        j = (i + 1) % 8
        bm.faces.new((r_bot[i], r_bot[j], r_top[j], r_top[i]))
    bm.faces.new(r_bot[::-1])
    bm.faces.new(r_top)
    ob = _new_obj(bm, mat, name)
    ob.location = loc
    if bevel > 0:
        _bevel_and_wn(ob, bevel, segs=1)
    else:
        _smooth_and_wn(ob)
    return ob


def _lathe_var(profile_rz, segments=24, r_mod=None, mat=None, name="Lathe", loc=(0, 0, 0), smooth=True):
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
    ob = _new_obj(bm, mat, name)
    ob.location = loc
    if smooth:
        for p in ob.data.polygons:
            p.use_smooth = True
    else:
        _smooth_and_wn(ob, 55.0)
    return ob


def _bolt_hex(loc, r=0.016, h=0.012, rot=(0, 0, 0), mat=None, name="Bolt"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=True, segments=6, radius1=r, radius2=r * 0.72, depth=h)
    bmesh.ops.translate(bm, vec=(0, 0, h * 0.5), verts=bm.verts)
    m = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    ob = _new_obj(bm, mat, name)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def _check_bounds_and_export(objs, out_path: str, limit_half_xyz, center=(0.0, 0.0, 0.0), max_tris: int = 2500, simplify_kc: bool = True):
    if simplify_kc:
        kc.prepare_gltf_materials()
    bpy.context.view_layer.update()
    cx, cy, cz = center
    hx, hy, hz = limit_half_xyz
    mn = [1e9, 1e9, 1e9]
    mx = [-1e9, -1e9, -1e9]
    for o in objs:
        if o.type != "MESH":
            continue
        mw = o.matrix_world
        for v in o.data.vertices:
            w = mw @ v.co
            mn[0] = min(mn[0], w.x); mx[0] = max(mx[0], w.x)
            mn[1] = min(mn[1], w.y); mx[1] = max(mx[1], w.y)
            mn[2] = min(mn[2], w.z); mx[2] = max(mx[2], w.z)
    # Vérification stricte de l'enveloppe (tolérance numérique 0.001 m)
    eps = 0.001
    assert mn[0] >= cx - hx - eps and mx[0] <= cx + hx + eps, f"{out_path} X out of bounds: [{mn[0]:.4f}, {mx[0]:.4f}] vs ±{hx}"
    assert mn[1] >= cy - hy - eps and mx[1] <= cy + hy + eps, f"{out_path} Y out of bounds: [{mn[1]:.4f}, {mx[1]:.4f}] vs ±{hy}"
    assert mn[2] >= cz - hz - eps and mx[2] <= cz + hz + eps, f"{out_path} Z out of bounds: [{mn[2]:.4f}, {mx[2]:.4f}] vs {cz}±{hz}"

    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    tris = lib.export(out_path, objs)
    assert tris <= max_tris, f"{out_path} exceeds tri budget: {tris} > {max_tris}"
    sz_kb = os.path.getsize(out_path) // 1024
    print(f"[ArenaPiece] {os.path.basename(out_path)}: {tris} tris, {sz_kb} Ko | X=[{mn[0]:.3f},{mx[0]:.3f}] Y=[{mn[1]:.3f},{mx[1]:.3f}] Z=[{mn[2]:.3f},{mx[2]:.3f}]")
    return tris


def _rounded_xz_profile(hx: float, z0: float, z1: float, r_top: float, segs: int = 4):
    """Profil X-Z Streamline Moderne avec épaules supérieures arrondies."""
    pts = [(-hx, z0), (hx, z0)]
    # Épaule droite (de z1 - r_top jusqu'à z1)
    cx_r, cz_r = hx - r_top, z1 - r_top
    for i in range(segs + 1):
        a = (math.pi * 0.5) * (i / segs)
        pts.append((cx_r + math.cos(a) * r_top, cz_r + math.sin(a) * r_top))
    # Épaule gauche
    cx_l, cz_l = -hx + r_top, z1 - r_top
    for i in range(segs + 1):
        a = math.pi * 0.5 + (math.pi * 0.5) * (i / segs)
        pts.append((cx_l + math.cos(a) * r_top, cz_l + math.sin(a) * r_top))
    return pts


# ------------------------------------------------------------------ 1. abri_muret.glb
def build_abri_muret(out_dir: str):
    """Godot (3.2, 1.25, 0.40) -> Blender (3.20, 0.40, 1.25) centré en (0,0,0), 100% neutre."""
    lib.reset()
    objs = []

    # 1. Semelle caoutchouc biseautée (z = -0.624 .. -0.464)
    objs.append(_chamfered_prism_z((1.592, 1.545), (0.196, 0.178), -0.624, -0.464, 0.08, 0.09, kc.kmat("caoutchouc"), "MuretSemelle", bevel=0.015))

    # 2. Corps architectural béton clair à épaules arrondies (z = -0.480 .. +0.490)
    prof = _rounded_xz_profile(1.525, -0.480, 0.490, r_top=0.22, segs=4)
    objs.append(_extrude_xz_profile(prof, 0.325, kc.kmat("beton_clair"), "MuretCorps", bevel=0.016, segs=2))

    # 3. Nervures architecturales horizontales en béton sculpté (avant & arrière)
    for rz in (-0.20, 0.04, 0.28):
        objs.append(_kbox((2.46, 0.352, 0.065), (0.0, 0.0, rz), "beton", f"MuretNervure{rz:.2f}", bevel=0.012, segs=1))

    # 4. Renforts latéraux & sabots d'extrémité en acier sombre
    for sx in (-1, 1):
        objs.append(_chamfered_prism_z((0.115, 0.095), (0.194, 0.184), -0.500, 0.310, 0.04, 0.04, kc.kmat("metal_sombre"), f"MuretSabot{sx}", loc=(sx * 1.465, 0.0, 0.0), bevel=0.012))
    for rx in (-0.68, 0.68):
        objs.append(_kbox((0.125, 0.386, 1.00), (rx, 0.0, 0.015), "metal_sombre", f"MuretBride{rx:.2f}", bevel=0.014, segs=1))
        for sy in (-1, 1):
            for bz in (-0.34, 0.36):
                objs.append(_kbox((0.045, 0.024, 0.045), (rx, sy * 0.186, bz), "beton_clair", f"MuretBoulon{rx:.1f}_{sy}_{bz:.1f}", bevel=0.006, segs=1))

    # 5. Chapeau architectural béton + liseré blanc discret en sommet (z <= 0.620)
    objs.append(_kbox((2.64, 0.305, 0.095), (0.0, 0.0, 0.515), "beton", "MuretChapeau", bevel=0.014, segs=2))
    objs.append(_kbox((2.42, 0.220, 0.056), (0.0, 0.0, 0.588), "peinture_blanche", "MuretLisere", bevel=0.010, segs=1))

    return _check_bounds_and_export(objs, os.path.join(out_dir, "abri_muret.glb"), (1.60, 0.20, 0.625), max_tris=2500)


# ------------------------------------------------------------------ 2. abri_pilier.glb
def build_abri_pilier(out_dir: str):
    """Godot (1.0, 2.4, 1.0) -> Blender (1.00, 1.00, 2.40) centré en (0,0,0), 100% neutre."""
    lib.reset()
    objs = []

    # 1. Socle ancré caoutchouc + acier sombre octogonal
    objs.append(_chamfered_prism_z((0.495, 0.478), (0.495, 0.478), -1.198, -1.035, 0.14, 0.14, kc.kmat("caoutchouc"), "PilierSemelle", bevel=0.012))
    objs.append(_chamfered_prism_z((0.476, 0.425), (0.476, 0.425), -1.045, -0.845, 0.13, 0.14, kc.kmat("metal_sombre"), "PilierSocleAcier", bevel=0.014))

    # 4 contreforts d'angle diagonaux ancrés dans le socle
    for a_deg in (45, 135, 225, 315):
        a = math.radians(a_deg)
        objs.append(_kbox((0.14, 0.10, 0.36), (math.cos(a) * 0.37, math.sin(a) * 0.37, -0.85), "metal_sombre", f"PilierContrefort{a_deg}", bevel=0.010, segs=1, rot=(0.0, 0.0, a)))

    # 2. Fût cannelé à nervures (coeur béton + pilastres d'angle béton_clair)
    objs.append(_chamfered_prism_z(0.375, 0.375, -0.860, 0.900, 0.10, 0.10, kc.kmat("beton"), "PilierCoeur", bevel=0.008))
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(_kbox((0.19, 0.19, 1.76), (sx * 0.305, sy * 0.305, 0.02), "beton_clair", f"PilierPilastre{sx}{sy}", bevel=0.016, segs=2))
    # Cannelures verticales médianes sur les 4 faces (biseau adouci et contraste béton sombre pour éviter tout miroitement d'arête)
    for ang_deg in (0, 90, 180, 270):
        a = math.radians(ang_deg)
        ca, sa = math.cos(a), math.sin(a)
        for off in (-0.115, 0.0, 0.115):
            px = ca * 0.378 - sa * off
            py = sa * 0.378 + ca * off
            objs.append(_kbox((0.044, 0.068, 1.62), (px, py, 0.02), "beton", f"PilierCannelure{ang_deg}_{off:.2f}", bevel=0.010, segs=1, rot=(0.0, 0.0, a)))

    # 3. Ceinture métallique médiane
    objs.append(_chamfered_prism_z(0.455, 0.455, -0.145, 0.145, 0.14, 0.14, kc.kmat("metal_sombre"), "PilierCeinture", bevel=0.014))
    objs.append(_chamfered_prism_z(0.470, 0.470, -0.045, 0.045, 0.14, 0.14, kc.kmat("beton_clair"), "PilierCeintureAnneau", bevel=0.008))

    # 4. Chapiteau & bandeau blanc sommital
    objs.append(_chamfered_prism_z((0.415, 0.472), (0.415, 0.472), 0.875, 1.020, 0.14, 0.13, kc.kmat("metal_sombre"), "PilierChapiteauBas", bevel=0.012))
    objs.append(_chamfered_prism_z(0.486, 0.486, 1.010, 1.110, 0.15, 0.15, kc.kmat("beton"), "PilierChapiteau", bevel=0.012))
    objs.append(_chamfered_prism_z(0.468, 0.468, 1.102, 1.174, 0.15, 0.15, kc.kmat("peinture_blanche"), "PilierBandeauBlanc", bevel=0.008))
    objs.append(_chamfered_prism_z((0.435, 0.375), (0.435, 0.375), 1.168, 1.198, 0.14, 0.14, kc.kmat("metal_sombre"), "PilierChapeau", bevel=0.006))

    return _check_bounds_and_export(objs, os.path.join(out_dir, "abri_pilier.glb"), (0.50, 0.50, 1.20), max_tris=2500)


# ------------------------------------------------------------------ 3. abri_ecran.glb
def build_abri_ecran(out_dir: str):
    """Godot (4.6, 3.0, 0.8) -> Blender (4.60, 0.80, 3.00) centré en (0,0,0), 100% neutre + verre_ecran α=0.25."""
    lib.reset()
    objs = []

    # 1. Socle caoutchouc & embase acier sombre
    objs.append(_chamfered_prism_z((2.285, 2.240), (0.394, 0.370), -1.498, -1.345, 0.14, 0.16, kc.kmat("caoutchouc"), "EcranSemelle", bevel=0.015))
    objs.append(_chamfered_prism_z((2.230, 2.160), (0.370, 0.340), -1.355, -1.175, 0.14, 0.14, kc.kmat("metal_sombre"), "EcranSocle", bevel=0.016))

    # 2. Corps architectural autour de la meurtrière (z = -1.19 .. +1.36, ouverture vitrée X in [-1.36, +1.36], Z in [+0.48, +1.02])
    # Partie basse pleine
    objs.append(_kbox((4.22, 0.61, 1.70), (0.0, 0.0, -0.35), "beton_clair", "EcranBas", bevel=0.018, segs=1))
    # Montants latéraux à épaules arrondies (gauche & droite de la meurtrière)
    for sx in (-1, 1):
        prof_pier = [
            (sx * 1.34, 0.44),
            (sx * 2.11, 0.44),
            (sx * 2.11, 0.92),
            (sx * 2.02, 1.15),
            (sx * 1.84, 1.30),
            (sx * 1.62, 1.38),
            (sx * 1.34, 1.38),
        ]
        if sx < 0:
            prof_pier = prof_pier[::-1]
        objs.append(_extrude_xz_profile(prof_pier, 0.61, kc.kmat("beton_clair"), f"EcranEpaule{sx}", bevel=0.016, segs=1))
    # Linteau supérieur entre les deux épaules
    objs.append(_kbox((2.76, 0.61, 0.37), (0.0, 0.0, 1.195), "beton_clair", "EcranLinteau", bevel=0.016, segs=1))

    # Panneaux acoustiques biseautés en retrait/relief sur la façade basse
    for bx in (-1.28, 0.0, 1.28):
        objs.append(_kbox((1.06, 0.655, 1.16), (bx, 0.0, -0.40), "beton", f"EcranPanneau{bx:.1f}", bevel=0.016, segs=1))
        for gz in (-0.72, -0.40, -0.08):
            objs.append(_kbox((0.92, 0.676, 0.055), (bx, 0.0, gz), "beton_clair", f"EcranPli{bx:.1f}_{gz:.1f}", bevel=0.0, segs=1))

    # 3. Meurtrière vitrée translucide teintée (verre_ecran alpha = 0.25) + cadre et meneaux
    verre = kc.glass_mat("verre_ecran", color="#7AC2EC", alpha=0.25, roughness=0.07, metallic=0.10)
    objs.append(_kbox((2.70, 0.08, 0.56), (0.0, 0.0, 0.75), verre, "EcranVitre", bevel=0.0))
    objs.append(_kbox((2.78, 0.64, 0.075), (0.0, 0.0, 0.475), "metal_sombre", "EcranAppuiVitre", bevel=0.012, segs=1))
    objs.append(_kbox((2.78, 0.64, 0.075), (0.0, 0.0, 1.025), "metal_sombre", "EcranLinteauVitre", bevel=0.012, segs=1))
    for mx in (-0.46, 0.46):
        objs.append(_kbox((0.11, 0.65, 0.58), (mx, 0.0, 0.75), "metal_sombre", f"EcranMeneau{mx:.1f}", bevel=0.010, segs=1))

    # 4. Ossature acier sombre courbée (curve_tube) enveloppant l'écran
    arch_pts = [
        (-2.19, 0.0, -1.24),
        (-2.19, 0.0, 0.75),
        (-2.12, 0.0, 1.15),
        (-1.82, 0.0, 1.39),
        (-1.25, 0.0, 1.43),
        (0.0,   0.0, 1.43),
        (1.25,  0.0, 1.43),
        (1.82,  0.0, 1.39),
        (2.12,  0.0, 1.15),
        (2.19,  0.0, 0.75),
        (2.19,  0.0, -1.24),
    ]
    tube_main = kc_sculpt.curve_tube(arch_pts, radius=0.068, bevel_res=2, res_u=3, mat=kc.kmat("metal_sombre"), name="EcranArceau")
    objs.append(tube_main)

    # Twin arceaux fins avant/arrière encadrant les ailettes
    for sy in (-1, 1):
        side_pts = [
            (-1.90, sy * 0.33, -1.24),
            (-1.90, sy * 0.33, 0.85),
            (-1.62, sy * 0.33, 1.24),
            (-1.15, sy * 0.33, 1.34),
            (0.0,   sy * 0.33, 1.34),
            (1.15,  sy * 0.33, 1.34),
            (1.62,  sy * 0.33, 1.24),
            (1.90,  sy * 0.33, 0.85),
            (1.90,  sy * 0.33, -1.24),
        ]
        objs.append(kc_sculpt.curve_tube(side_pts, radius=0.036, bevel_res=1, res_u=3, mat=kc.kmat("metal_sombre"), name=f"EcranNervure{sy}"))

    # 5. Ailettes architecturales + liseré blanc sommital
    for fx in (-1.92, -0.64, 0.64, 1.92):
        objs.append(_kbox((0.085, 0.74, 2.38), (fx, 0.0, -0.01), "metal_bleu" if abs(fx) > 1.0 else "metal_sombre", f"EcranAilette{fx:.1f}", bevel=0.012, segs=1))
    objs.append(_kbox((2.82, 0.24, 0.055), (0.0, 0.0, 1.465), "peinture_blanche", "EcranCreteBlanche", bevel=0.010, segs=1))

    return _check_bounds_and_export(objs, os.path.join(out_dir, "abri_ecran.glb"), (2.30, 0.40, 1.50), max_tris=2500)


# ------------------------------------------------------------------ Matériaux Cycles pour pièces du Moyeu (512 px PBR neutre)
def _mat_pylone_vents():
    name = "pylone_metal_vents"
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

    # Fentes de ventilation horizontales sur la tête [1.22 .. 1.54]
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.wave_type = "BANDS"
    wv.bands_direction = "Z"
    wv.wave_profile = "SAW"
    wv.inputs["Scale"].default_value = 9.0
    nt.links.new(tc.outputs["Object"], wv.inputs["Vector"])

    lo = nt.nodes.new("ShaderNodeMapRange")
    lo.inputs["From Min"].default_value = 1.20
    lo.inputs["From Max"].default_value = 1.24
    nt.links.new(sep.outputs["Z"], lo.inputs["Value"])

    hi = nt.nodes.new("ShaderNodeMapRange")
    hi.inputs["From Min"].default_value = 1.56
    hi.inputs["From Max"].default_value = 1.52
    nt.links.new(sep.outputs["Z"], hi.inputs["Value"])

    z_band = nt.nodes.new("ShaderNodeMath")
    z_band.operation = "MULTIPLY"
    nt.links.new(lo.outputs["Result"], z_band.inputs[0])
    nt.links.new(hi.outputs["Result"], z_band.inputs[1])

    slot = nt.nodes.new("ShaderNodeMapRange")
    slot.inputs["From Min"].default_value = 0.42
    slot.inputs["From Max"].default_value = 0.56
    nt.links.new(wv.outputs["Fac"], slot.inputs["Value"])

    vent_mask = nt.nodes.new("ShaderNodeMath")
    vent_mask.operation = "MULTIPLY"
    nt.links.new(z_band.outputs["Value"], vent_mask.inputs[0])
    nt.links.new(slot.outputs["Result"], vent_mask.inputs[1])

    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 8.0
    ns.inputs["Detail"].default_value = 5.0
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    col_base = nt.nodes.new("ShaderNodeMix")
    col_base.data_type = "RGBA"
    col_base.inputs["A"].default_value = kc_sculpt.hex_lin("#263144")
    col_base.inputs["B"].default_value = kc_sculpt.hex_lin("#37455E")
    nt.links.new(ns.outputs["Fac"], col_base.inputs["Factor"])

    col_fin = nt.nodes.new("ShaderNodeMix")
    col_fin.data_type = "RGBA"
    col_fin.inputs["B"].default_value = kc_sculpt.hex_lin("#111622")
    nt.links.new(vent_mask.outputs["Value"], col_fin.inputs["Factor"])
    nt.links.new(col_base.outputs["Result"], col_fin.inputs["A"])
    nt.links.new(col_fin.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Roughness"].default_value = 0.40
    bsdf.inputs["Metallic"].default_value = 0.42

    bmp = nt.nodes.new("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = 0.50
    bmp.inputs["Distance"].default_value = 0.012
    nt.links.new(vent_mask.outputs["Value"], bmp.inputs["Height"])
    nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def _mat_rotor_chevron_blade():
    """Matériau 100% neutre des pales : metal_bleu satiné + zone extérieure à chevrons blanc/anthracite nets."""
    name = "rotor_blade_chevron"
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

    ax = nt.nodes.new("ShaderNodeMath")
    ax.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["X"], ax.inputs[0])

    az = nt.nodes.new("ShaderNodeMath")
    az.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["Z"], az.inputs[0])

    # Chevrons symétriques : |X| - 0.55 * |Z|
    mul_z = nt.nodes.new("ShaderNodeMath")
    mul_z.operation = "MULTIPLY"
    mul_z.inputs[1].default_value = 0.55
    nt.links.new(az.outputs["Value"], mul_z.inputs[0])

    chev_coord = nt.nodes.new("ShaderNodeMath")
    chev_coord.operation = "SUBTRACT"
    nt.links.new(ax.outputs["Value"], chev_coord.inputs[0])
    nt.links.new(mul_z.outputs["Value"], chev_coord.inputs[1])

    chev_scale = nt.nodes.new("ShaderNodeMath")
    chev_scale.operation = "MULTIPLY"
    chev_scale.inputs[1].default_value = 1.65  # ~60 cm par paire de chevrons
    nt.links.new(chev_coord.outputs["Value"], chev_scale.inputs[0])

    chev_frac = nt.nodes.new("ShaderNodeMath")
    chev_frac.operation = "FRACT"
    nt.links.new(chev_scale.outputs["Value"], chev_frac.inputs[0])

    chev_bw = nt.nodes.new("ShaderNodeMapRange")
    chev_bw.inputs["From Min"].default_value = 0.48
    chev_bw.inputs["From Max"].default_value = 0.52
    nt.links.new(chev_frac.outputs["Value"], chev_bw.inputs["Value"])

    # Zone chevrons : |X| in [2.35 .. 3.78], pointe blanche au bout |X| > 3.78
    zone_in = nt.nodes.new("ShaderNodeMapRange")
    zone_in.inputs["From Min"].default_value = 2.33
    zone_in.inputs["From Max"].default_value = 2.37
    nt.links.new(ax.outputs["Value"], zone_in.inputs["Value"])

    tip_mask = nt.nodes.new("ShaderNodeMapRange")
    tip_mask.inputs["From Min"].default_value = 3.76
    tip_mask.inputs["From Max"].default_value = 3.80
    nt.links.new(ax.outputs["Value"], tip_mask.inputs["Value"])

    # Liseré horizontal haut/bas blanc net |Z| > 0.94
    rim_mask = nt.nodes.new("ShaderNodeMapRange")
    rim_mask.inputs["From Min"].default_value = 0.92
    rim_mask.inputs["From Max"].default_value = 0.96
    nt.links.new(az.outputs["Value"], rim_mask.inputs["Value"])

    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 6.0
    ns.inputs["Detail"].default_value = 4.0
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    body_col = nt.nodes.new("ShaderNodeMix")
    body_col.data_type = "RGBA"
    body_col.inputs["A"].default_value = kc_sculpt.hex_lin("#2A516E")
    body_col.inputs["B"].default_value = kc_sculpt.hex_lin("#3D6E92")
    nt.links.new(ns.outputs["Fac"], body_col.inputs["Factor"])

    chev_col = nt.nodes.new("ShaderNodeMix")
    chev_col.data_type = "RGBA"
    chev_col.inputs["A"].default_value = kc_sculpt.hex_lin("#1A202E")  # anthracite
    chev_col.inputs["B"].default_value = kc_sculpt.hex_lin("#EDF1F7")  # blanc pur neutre
    nt.links.new(chev_bw.outputs["Result"], chev_col.inputs["Factor"])

    mix1 = nt.nodes.new("ShaderNodeMix")
    mix1.data_type = "RGBA"
    nt.links.new(zone_in.outputs["Result"], mix1.inputs["Factor"])
    nt.links.new(body_col.outputs["Result"], mix1.inputs["A"])
    nt.links.new(chev_col.outputs["Result"], mix1.inputs["B"])

    mix2 = nt.nodes.new("ShaderNodeMix")
    mix2.data_type = "RGBA"
    mix2.inputs["B"].default_value = kc_sculpt.hex_lin("#E8EDF5")
    nt.links.new(tip_mask.outputs["Result"], mix2.inputs["Factor"])
    nt.links.new(mix1.outputs["Result"], mix2.inputs["A"])

    mix3 = nt.nodes.new("ShaderNodeMix")
    mix3.data_type = "RGBA"
    mix3.inputs["B"].default_value = kc_sculpt.hex_lin("#DCE3EE")
    nt.links.new(rim_mask.outputs["Result"], mix3.inputs["Factor"])
    nt.links.new(mix2.outputs["Result"], mix3.inputs["A"])
    nt.links.new(mix3.outputs["Result"], bsdf.inputs["Base Color"])

    mr_r = nt.nodes.new("ShaderNodeMapRange")
    mr_r.inputs["To Min"].default_value = 0.28
    mr_r.inputs["To Max"].default_value = 0.42
    nt.links.new(zone_in.outputs["Result"], mr_r.inputs["Value"])
    nt.links.new(mr_r.outputs["Result"], bsdf.inputs["Roughness"])

    mr_m = nt.nodes.new("ShaderNodeMapRange")
    mr_m.inputs["To Min"].default_value = 0.46
    mr_m.inputs["To Max"].default_value = 0.12
    nt.links.new(zone_in.outputs["Result"], mr_m.inputs["Value"])
    nt.links.new(mr_m.outputs["Result"], bsdf.inputs["Metallic"])

    bmp = nt.nodes.new("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = 0.12
    bmp.inputs["Distance"].default_value = 0.008
    nt.links.new(ns.outputs["Fac"], bmp.inputs["Height"])
    nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


# ------------------------------------------------------------------ 4. moyeu_pylone.glb
def build_moyeu_pylone(out_dir: str):
    """Godot (1.6, 3.4, 1.6) -> Blender (1.60, 1.60, 3.40) centré (0,0,0), cuisson PBR Cycles neutre 512 px."""
    lib.reset()
    objs = []

    mat_rubber = kc_sculpt.make_image_mat(
        "pylone_rubber", _tex("rubber_kc_alb.png"), _tex("rubber_kc_nrm.png"), rough=0.64, scale=1.5, tint="#2D3240"
    ) if _tex("rubber_kc_alb.png") else kc_sculpt.make_painterly_mat("pylone_rubber", "#2D3240", "#1E222E", rough_a=0.64)
    mat_steel = kc_sculpt.make_painterly_mat("pylone_steel", "#B8C3D6", "#7E899E", rough_a=0.28, rough_b=0.40, metallic=0.50, noise_scale=12.0, bump_strength=0.14)
    mat_blue = kc_sculpt.make_painterly_mat("pylone_metal_bleu", "#3A6E8C", "#274F68", rough_a=0.34, rough_b=0.46, metallic=0.42, noise_scale=9.0, bump_strength=0.16)
    mat_dark = kc_sculpt.make_painterly_mat("pylone_dark", "#252B3B", "#1A1F2B", rough_a=0.42, rough_b=0.56, metallic=0.35, noise_scale=10.0, bump_strength=0.14)
    mat_vent = _mat_pylone_vents()

    # 1. Pied chanfreiné caoutchouc + acier
    objs.append(_chamfered_prism_z((0.790, 0.770), (0.790, 0.770), -1.698, -1.520, 0.24, 0.25, mat_rubber, "PylonePatins", bevel=0.015))
    base_prof = [
        (0.0, -1.698), (0.76, -1.698), (0.785, -1.630), (0.785, -1.460),
        (0.735, -1.360), (0.695, -1.250), (0.630, -1.210), (0.0, -1.210),
    ]
    objs.append(_lathe_var(base_prof, segments=24, mat=mat_steel, name="PylonePiedAcier"))

    for k in range(8):
        a = TAU * k / 8.0
        objs.append(_bolt_hex((math.cos(a) * 0.72, math.sin(a) * 0.72, -1.45), r=0.032, h=0.022, rot=(0.45 * math.sin(a), -0.45 * math.cos(a), 0.0), mat=mat_steel, name=f"PyloneBoulon{k}"))

    # 2. Carrosserie cannelée metal_bleu (z = -1.23 .. +1.18)
    def flute(a, r, z):
        fade = max(0.0, min(1.0, 1.0 - max(0.0, abs(z) - 0.85) / 0.30))
        return r + 0.022 * fade * math.cos(8.0 * a)

    body_prof = [
        (0.625, -1.230), (0.665, -0.950), (0.680, -0.450),
        (0.640, 0.000), (0.680, 0.450), (0.670, 0.950), (0.640, 1.180),
    ]
    objs.append(_lathe_var(body_prof, segments=24, r_mod=flute, mat=mat_blue, name="PyloneCorps"))

    # 4 nervures verticales blindées
    for k in range(4):
        a = TAU * k / 4.0 + math.pi / 4.0
        objs.append(_kbox((0.12, 0.16, 2.34), (math.cos(a) * 0.67, math.sin(a) * 0.67, -0.02), mat_dark, f"PyloneNervure{k}", bevel=0.015, segs=1, rot=(0.0, 0.0, a)))

    # 3. Anneaux amortisseurs caoutchouc à mi-hauteur (z = -0.34 .. +0.34)
    for bz in (-0.24, 0.24):
        ring_prof = [
            (0.62, bz - 0.13), (0.76, bz - 0.09), (0.790, bz),
            (0.76, bz + 0.09), (0.62, bz + 0.13),
        ]
        objs.append(_lathe_var(ring_prof, segments=24, mat=mat_rubber, name=f"PyloneAmortisseur{bz:.2f}"))
    collar_prof = [(0.61, -0.11), (0.75, -0.09), (0.765, 0.0), (0.75, 0.09), (0.61, 0.11)]
    objs.append(_lathe_var(collar_prof, segments=24, mat=mat_steel, name="PyloneCollierMilieu"))

    # 4. Carter mécanique ventilé en tête (z = +1.14 .. +1.698)
    head_prof = [
        (0.62, 1.140), (0.76, 1.200), (0.775, 1.380), (0.750, 1.560),
        (0.660, 1.655), (0.545, 1.698), (0.0, 1.698),
    ]
    objs.append(_lathe_var(head_prof, segments=24, mat=mat_vent, name="PyloneCarter"))
    cap_collar = [(0.60, 1.135), (0.775, 1.165), (0.785, 1.200), (0.765, 1.230), (0.60, 1.210)]
    objs.append(_lathe_var(cap_collar, segments=24, mat=mat_steel, name="PyloneCollierHaut"))

    target, tris = kc_sculpt.bake_pbr_object(
        objs, os.path.join(out_dir, "moyeu_pylone.glb"),
        tex_size=512, samples=16, unwrap=True, ao_dist=0.45,
        bake_emission=False, name="MoyeuPylone", jpeg_albedo=True,
    )
    assert tris <= 2500, f"moyeu_pylone tris={tris} > 2500"
    return tris


# ------------------------------------------------------------------ 5. moyeu_rotor.glb
def build_moyeu_rotor(out_dir: str):
    """Godot (8.0, 2.4, 0.28) -> Blender (8.00, 0.28, 2.40), tambour r=0.58 m, cuisson PBR Cycles neutre 512 px."""
    lib.reset()
    objs = []

    mat_steel = kc_sculpt.make_painterly_mat("rotor_steel", "#BAC5D6", "#7E8B9F", rough_a=0.28, rough_b=0.40, metallic=0.52, noise_scale=12.0, bump_strength=0.14)
    mat_dark = kc_sculpt.make_painterly_mat("rotor_dark", "#212736", "#161A26", rough_a=0.44, rough_b=0.58, metallic=0.36, noise_scale=10.0, bump_strength=0.14)
    mat_rubber = kc_sculpt.make_painterly_mat("rotor_rubber", "#2B303D", "#1E222D", rough_a=0.64, rough_b=0.76, metallic=0.05, noise_scale=12.0, bump_strength=0.20)
    mat_blade = _mat_rotor_chevron_blade()

    # 1. Tambour central mécanisé r = 0.58 m (z = -1.19 .. +1.19)
    drum_prof = [
        (0.0, -1.190), (0.520, -1.190), (0.560, -1.150),
        (0.560, -1.000), (0.510, -0.960), (0.510, -0.220),
        (0.545, -0.180), (0.545, 0.180), (0.510, 0.220),
        (0.510, 0.960), (0.560, 1.000), (0.560, 1.150),
        (0.520, 1.190), (0.0, 1.190),
    ]
    objs.append(_lathe_var(drum_prof, segments=24, mat=mat_dark, name="RotorTambour"))

    # Colliers de roulement mécanisés (haut, milieu, bas, r max = 0.58)
    for cz, ch in ((-1.07, 0.14), (0.0, 0.20), (1.07, 0.14)):
        cprof = [
            (0.49, cz - ch * 0.5), (0.572, cz - ch * 0.36),
            (0.580, cz), (0.572, cz + ch * 0.36), (0.49, cz + ch * 0.5),
        ]
        objs.append(_lathe_var(cprof, segments=24, mat=mat_steel, name=f"RotorRoulement{cz:.1f}"))
    for cz in (-1.15, 1.15):
        for k in range(8):
            a = TAU * k / 8.0
            objs.append(_bolt_hex((math.cos(a) * 0.44, math.sin(a) * 0.44, cz + (0.03 if cz > 0 else -0.04)), r=0.022, h=0.015, mat=mat_steel, name=f"RotorBoulon{cz:.1f}_{k}"))

    # 2. Deux pales aérodynamiques effilées aux extrémités biseautées (X = ±0.50 .. ±3.98, Y <= ±0.136, Z <= ±1.17)
    def make_blade(sgn: int):
        # Stations X le long de la pale -> (x, half_y_mid, half_y_edge, half_z)
        stations = [
            (0.50, 0.136, 0.065, 1.16),
            (0.95, 0.136, 0.060, 1.16),
            (2.20, 0.128, 0.052, 1.14),
            (3.25, 0.114, 0.042, 1.07),
            (3.82, 0.092, 0.032, 0.96),
            (3.98, 0.048, 0.016, 0.84),
        ]
        bm = bmesh.new()
        rings = []
        for x0, hy_m, hy_e, hz in stations:
            x = sgn * x0
            # Section hexagonale aérodynamique (bords haut/bas chanfreinés)
            pts = [
                (x,  0.0,  hz),
                (x, -hy_e, hz * 0.88),
                (x, -hy_m, 0.0),
                (x, -hy_e, -hz * 0.88),
                (x,  0.0, -hz),
                (x,  hy_e, -hz * 0.88),
                (x,  hy_m, 0.0),
                (x,  hy_e, hz * 0.88),
            ]
            rings.append([bm.verts.new(p) for p in pts])
        m = len(rings[0])
        for ra, rb in zip(rings[:-1], rings[1:]):
            for j in range(m):
                k = (j + 1) % m
                bm.faces.new((ra[j], ra[k], rb[k], rb[j]) if sgn > 0 else (ra[j], rb[j], rb[k], ra[k]))
        bm.faces.new(rings[0][::-1] if sgn > 0 else rings[0])
        bm.faces.new(rings[-1] if sgn > 0 else rings[-1][::-1])
        ob = _new_obj(bm, mat_blade, f"RotorPale{sgn}")
        _smooth_and_wn(ob, 58.0)
        return ob

    for sgn in (-1, 1):
        objs.append(make_blade(sgn))
        # Collier d'attache satiné reliant la pale au tambour
        objs.append(_kbox((0.52, 0.274, 2.28), (sgn * 0.74, 0.0, 0.0), mat_steel, f"RotorAttache{sgn}", bevel=0.018, segs=1))
        objs.append(_kbox((0.18, 0.278, 0.44), (sgn * 0.88, 0.0, 0.0), mat_rubber, f"RotorTampon{sgn}", bevel=0.014, segs=1))

    target, tris = kc_sculpt.bake_pbr_object(
        objs, os.path.join(out_dir, "moyeu_rotor.glb"),
        tex_size=512, samples=16, unwrap=True, ao_dist=0.35,
        bake_emission=False, name="MoyeuRotor", jpeg_albedo=True,
    )
    assert tris <= 2500, f"moyeu_rotor tris={tris} > 2500"
    return tris


# ------------------------------------------------------------------ 6. moyeu_lanceur.glb
def build_moyeu_lanceur(out_dir: str):
    """Centré autour de (0, 0, -0.2) en Blender : coupole mécanique lathe + buse évasée + anneau cyan 1.4."""
    lib.reset()
    objs = []

    mat_chrome = kc_sculpt.make_painterly_mat("lanceur_chrome", "#C9D4E6", "#8896AD", rough_a=0.22, rough_b=0.34, metallic=0.72, noise_scale=14.0, bump_strength=0.10)
    mat_steel = kc_sculpt.make_painterly_mat("lanceur_steel", "#35465E", "#222E40", rough_a=0.36, rough_b=0.48, metallic=0.45, noise_scale=10.0, bump_strength=0.14)
    mat_throat = kc_sculpt.make_painterly_mat("lanceur_throat", "#141824", "#1D2434", rough_a=0.72, rough_b=0.84, metallic=0.15, noise_scale=12.0, bump_strength=0.16)
    mat_cyan = kc_sculpt.make_painterly_mat(
        "neon_cyan_lanceur", "#4CEEFF", "#22BAD8", rough_a=0.18, rough_b=0.28, metallic=0.0,
        noise_scale=10.0, bump_strength=0.04, emission_color="#54F2FF", emission_strength=1.40,
    )

    # 1. Embase mécanique raccordant au sommet du pylône (Z = -0.60 .. -0.38)
    base_prof = [
        (0.0, -0.600), (0.435, -0.600), (0.465, -0.560), (0.465, -0.470),
        (0.515, -0.420), (0.515, -0.375), (0.440, -0.360),
    ]
    objs.append(_lathe_var(base_prof, segments=24, mat=mat_steel, name="LanceurEmbase"))
    for k in range(8):
        a = TAU * k / 8.0
        objs.append(_bolt_hex((math.cos(a) * 0.48, math.sin(a) * 0.48, -0.42), r=0.020, h=0.015, mat=mat_chrome, name=f"LanceurBoulon{k}"))

    # 2. Coupole mécanique chromée par révolution + buse évasée (Z = -0.375 .. +0.080)
    cupola_prof = [
        (0.450, -0.375), (0.525, -0.310), (0.535, -0.220),
        (0.505, -0.145), (0.465, -0.105), (0.495, -0.020),
        (0.520,  0.035), (0.495,  0.075), (0.420,  0.080),
        (0.365,  0.060),
    ]
    objs.append(_lathe_var(cupola_prof, segments=28, mat=mat_chrome, name="LanceurCoupole"))

    # Intérieur évasé sombre de la buse d'éjection (bien distinct d'une sphère/balle)
    throat_prof = [
        (0.368,  0.060), (0.315,  0.025), (0.245, -0.055),
        (0.175, -0.155), (0.145, -0.225), (0.000, -0.235),
    ]
    objs.append(_lathe_var(throat_prof, segments=24, mat=mat_throat, name="LanceurGorge"))

    # 4 ailettes latérales pneumatiques profilées pour casser toute ressemblance avec une balle
    for k in range(4):
        a = TAU * k / 4.0 + math.pi / 4.0
        objs.append(_kbox((0.12, 0.08, 0.34), (math.cos(a) * 0.50, math.sin(a) * 0.50, -0.24), mat_steel, f"LanceurAilette{k}", bevel=0.014, segs=1, rot=(0.0, 0.0, a)))

    # 3. Anneau lumineux cyan doux (émission 1.4) logé dans la gorge supérieure
    ring_prof = [
        (0.468, -0.095), (0.512, -0.075), (0.522, -0.030),
        (0.512,  0.005), (0.465, -0.015),
    ]
    objs.append(_lathe_var(ring_prof, segments=28, mat=mat_cyan, name="LanceurAnneauCyan"))

    # Fin liseré cyan interne sur la lèvre de buse
    lip_prof = [
        (0.395, 0.074), (0.424, 0.082), (0.428, 0.064), (0.382, 0.056),
    ]
    objs.append(_lathe_var(lip_prof, segments=28, mat=mat_cyan, name="LanceurLevreCyan"))

    target, tris = kc_sculpt.bake_pbr_object(
        objs, os.path.join(out_dir, "moyeu_lanceur.glb"),
        tex_size=512, samples=16, unwrap=True, ao_dist=0.30,
        bake_emission=True, name="MoyeuLanceur", jpeg_albedo=True,
    )
    # Ajustement exact de l'EmissionStrength exportée à 1.40
    for mat in target.data.materials:
        if mat and mat.use_nodes:
            bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
            if bsdf:
                bsdf.inputs["Emission Strength"].default_value = 1.40
    # Re-export propre avec EmissionStrength = 1.40
    bpy.ops.object.select_all(action="DESELECT")
    target.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=os.path.join(out_dir, "moyeu_lanceur.glb"),
        export_format="GLB", use_selection=True, export_apply=True, export_yup=True,
        export_materials="EXPORT", export_image_format="AUTO", export_cameras=False, export_lights=False,
    )
    zs = [v.co.z for v in target.data.vertices]
    print(f"[MoyeuLanceur] Z=[{min(zs):.3f}, {max(zs):.3f}] tris={tris}")
    assert tris <= 2500, f"moyeu_lanceur tris={tris} > 2500"
    return tris


def main(out_dir: str, targets=None):
    os.makedirs(out_dir, exist_ok=True)
    builders = {
        "abri_muret": build_abri_muret,
        "abri_pilier": build_abri_pilier,
        "abri_ecran": build_abri_ecran,
        "moyeu_pylone": build_moyeu_pylone,
        "moyeu_rotor": build_moyeu_rotor,
        "moyeu_lanceur": build_moyeu_lanceur,
    }
    for nm in targets or list(builders):
        builders[nm](out_dir)


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    out = argv[0] if argv else os.path.join(ROOT, "assets", "models")
    main(out, argv[1:] or None)
