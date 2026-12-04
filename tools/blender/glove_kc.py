#!/usr/bin/env python3
"""Gant VR sculpté organiquement style Knockout City x peinture à la main -> assets/models/main.glb.

Convention repère (identique à l'ancien main.glb pour Avatar.MakeGlove / Main.cs / GripGlove) :
- Doigts vers +Z dans Blender (deviennent -Z vers l'avant dans Godot après export_yup + RotX(-90°))
- Manchette vers -Z (-0.140 .. -0.055)
- Paume vers +Y (orientée vers l'intérieur/bas), dos de la main et phalanges vers -Y
- Pouce opposable côté +X
- Budget : <= 2 200 tris, cuisson PBR Cycles 512 px (Albedo JPEG + Tangent Normal + ORM).
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import kc_sculpt as KS  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_GLB = os.path.join(ROOT, "assets", "models", "main.glb")
TEX_DIR = os.path.join(ROOT, "assets", "textures")


def _tx(name: str) -> str:
    return os.path.join(TEX_DIR, name)


def make_glove_materials():
    """Matériaux PBR riches utilisant les textures picturales du studio (tissu/caoutchouc/métal)."""
    leather = KS.make_image_mat(
        "GloveLeather",
        _tx("fabric_kc_alb.png"),
        nrm_path=_tx("fabric_kc_nrm.png"),
        rough=0.45,
        metallic=0.02,
        scale=3.4,
        tint="#F4F1EA",
    )
    bsdf = next(n for n in leather.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.44

    leather_panel = KS.make_image_mat(
        "GloveLeatherPanel",
        _tx("fabric_kc_alb.png"),
        nrm_path=_tx("fabric_kc_nrm.png"),
        rough=0.52,
        metallic=0.02,
        scale=4.0,
        tint="#D8DCE6",
    )
    bsdf_p = next(n for n in leather_panel.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf_p.inputs["Roughness"].default_value = 0.50

    trim_white = KS.make_painterly_mat(
        "GloveTrimWhite", "#FAFBFD", "#E6EAF3", rough_a=0.35, rough_b=0.45, noise_scale=14.0, bump_strength=0.08
    )
    neoprene = KS.make_image_mat(
        "GloveNeoprene",
        _tx("fabric_kc_alb.png"),
        nrm_path=_tx("fabric_kc_nrm.png"),
        rough=0.72,
        metallic=0.0,
        scale=4.8,
        tint="#20263B",
    )
    rubber_dark = KS.make_image_mat(
        "GloveRubberDark",
        _tx("rubber_kc_alb.png"),
        nrm_path=_tx("rubber_kc_nrm.png"),
        orm_path=_tx("rubber_kc_orm.png"),
        rough=0.50,
        metallic=0.04,
        scale=4.2,
        tint="#1B2030",
    )
    rubber_accent = KS.make_image_mat(
        "GloveRubberAccent",
        _tx("rubber_kc_alb.png"),
        nrm_path=_tx("rubber_kc_nrm.png"),
        orm_path=_tx("rubber_kc_orm.png"),
        rough=0.42,
        metallic=0.05,
        scale=4.5,
        tint="#344162",
    )
    palm_grip = KS.make_image_mat(
        "GlovePalmGrip",
        _tx("rubber_kc_alb.png"),
        nrm_path=_tx("rubber_kc_nrm.png"),
        orm_path=_tx("rubber_kc_orm.png"),
        rough=0.62,
        metallic=0.02,
        scale=5.8,
        tint="#272D42",
    )
    metal = KS.make_painterly_mat(
        "GloveMetal", "#C6CEDE", "#8A95AC", rough_a=0.22, rough_b=0.36, metallic=0.88, noise_scale=18.0, bump_strength=0.10
    )
    return {
        "leather": leather,
        "panel": leather_panel,
        "trim": trim_white,
        "neoprene": neoprene,
        "rubber": rubber_dark,
        "accent": rubber_accent,
        "grip": palm_grip,
        "metal": metal,
    }


def _loft_rings(rings, name="Loft", mat=None, cap_start=True, cap_end=True, smooth=True):
    """Construit un maillage organique propre à partir d'une suite d'anneaux [(x,y,z), ...]."""
    bm = bmesh.new()
    bm_rings = [[bm.verts.new(p) for p in ring] for ring in rings]
    seg = len(bm_rings[0])
    for r0, r1 in zip(bm_rings, bm_rings[1:]):
        for i in range(seg):
            j = (i + 1) % seg
            bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
    if cap_start:
        c0 = sum((v.co for v in bm_rings[0]), Vector()) / seg
        vc0 = bm.verts.new(c0)
        for i in range(seg):
            j = (i + 1) % seg
            bm.faces.new((bm_rings[0][j], bm_rings[0][i], vc0))
    if cap_end:
        c1 = sum((v.co for v in bm_rings[-1]), Vector()) / seg
        vc1 = bm.verts.new(c1)
        for i in range(seg):
            j = (i + 1) % seg
            bm.faces.new((bm_rings[-1][i], bm_rings[-1][j], vc1))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(obj)
    if mat:
        obj.data.materials.append(mat)
    for p in me.polygons:
        p.use_smooth = smooth
    return obj


def _rounded_tube(pts, radii, seg=10, mat=None, name="Tube", end_dome=True):
    """Tube organique à bouts arrondis (zéro capuchon plat) le long d'une polyligne 3D."""
    # Tangentes lissées + repère parallèle (Bishop frame) pour éviter tout vrillage
    pvecs = [Vector(p) for p in pts]
    tangents = []
    for i in range(len(pvecs)):
        if i == 0:
            t = (pvecs[1] - pvecs[0]).normalized()
        elif i == len(pvecs) - 1:
            t = (pvecs[-1] - pvecs[-2]).normalized()
        else:
            t = (pvecs[i + 1] - pvecs[i - 1]).normalized()
        tangents.append(t)

    ref = Vector((1.0, 0.0, 0.0)) if abs(tangents[0].x) < 0.85 else Vector((0.0, 1.0, 0.0))
    normals = []
    binormals = []
    n0 = tangents[0].cross(ref).normalized()
    b0 = tangents[0].cross(n0).normalized()
    normals.append(n0)
    binormals.append(b0)
    for i in range(1, len(pvecs)):
        q = tangents[i - 1].rotation_difference(tangents[i])
        ni = (q @ normals[-1]).normalized()
        bi = tangents[i].cross(ni).normalized()
        normals.append(ni)
        binormals.append(bi)

    rings = []
    for i, (c, r, n, b) in enumerate(zip(pvecs, radii, normals, binormals)):
        rx, ry = r if isinstance(r, (tuple, list)) else (r, r * 0.94)
        ring = []
        for k in range(seg):
            a = 2.0 * math.pi * k / seg
            p = c + n * (math.cos(a) * rx) + b * (math.sin(a) * ry)
            ring.append((p.x, p.y, p.z))
        rings.append(ring)

    # Dôme sphérique organique au bout du doigt
    if end_dome:
        c_end = pvecs[-1]
        t_end = tangents[-1]
        n_end, b_end = normals[-1], binormals[-1]
        r_last = radii[-1]
        rx0, ry0 = r_last if isinstance(r_last, (tuple, list)) else (r_last, r_last * 0.94)
        for frac_r, frac_z in ((0.82, 0.42), (0.48, 0.80)):
            ring = []
            for k in range(seg):
                a = 2.0 * math.pi * k / seg
                p = c_end + t_end * (rx0 * frac_z) + n_end * (math.cos(a) * rx0 * frac_r) + b_end * (math.sin(a) * ry0 * frac_r)
                ring.append((p.x, p.y, p.z))
            rings.append(ring)
        # Sommet du dôme fermé proprement par cap_end=True à la pointe
        tip = c_end + t_end * (rx0 * 0.96)
        # Décale légèrement le dernier anneau ou utilise tip dans _loft_rings
        bm = bmesh.new()
        bm_rings = [[bm.verts.new(p) for p in ring] for ring in rings]
        for r0, r1 in zip(bm_rings, bm_rings[1:]):
            for k in range(seg):
                j = (k + 1) % seg
                bm.faces.new((r0[k], r0[j], r1[j], r1[k]))
        # Ferme base
        c0 = sum((v.co for v in bm_rings[0]), Vector()) / seg
        vc0 = bm.verts.new(c0)
        for k in range(seg):
            bm.faces.new((bm_rings[0][(k + 1) % seg], bm_rings[0][k], vc0))
        # Ferme pointe en cône lisse
        vtip = bm.verts.new(tip)
        for k in range(seg):
            bm.faces.new((bm_rings[-1][k], bm_rings[-1][(k + 1) % seg], vtip))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        obj = bpy.data.objects.new(name, me)
        bpy.context.collection.objects.link(obj)
        if mat:
            obj.data.materials.append(mat)
        for p in me.polygons:
            p.use_smooth = True
        return obj

    return _loft_rings(rings, name=name, mat=mat)


def _project_palm(palm_obj, x: float, z: float, offset: float) -> Vector:
    """Projette exactement un point (x, z) sur la face paume (+Y) de palm_obj + décalage normal."""
    hit, loc, norm, _ = palm_obj.ray_cast(Vector((x, 0.4, z)), Vector((0.0, -1.0, 0.0)))
    if not hit:
        return Vector((x, 0.048 + offset, z))
    return loc + norm.normalized() * offset


def _build_palm(mats):
    """Paume anatomique galbée : creux côté +Y, dos bombé côté -Y, bourrelet thénar côté +X."""
    stations = [
        # (z, rx, ry_back, ry_palm, x_shift, y_cup_center)
        (-0.068, 0.072, 0.044, 0.044, 0.002, 0.002),
        (-0.042, 0.082, 0.052, 0.050, 0.004, 0.004),
        (-0.010, 0.100, 0.060, 0.056, 0.008, 0.006),
        (+0.025, 0.112, 0.062, 0.054, 0.006, 0.010),
        (+0.058, 0.114, 0.056, 0.046, 0.002, 0.014),
        (+0.084, 0.104, 0.042, 0.036, 0.000, 0.018),
    ]
    seg = 16
    rings = []
    for z, rx, ry_b, ry_p, xs, yc in stations:
        ring = []
        for i in range(seg):
            a = 2.0 * math.pi * i / seg
            ca, sa = math.cos(a), math.sin(a)
            x = ca * rx + xs
            if sa >= 0:
                cup = -0.009 * math.exp(-((ca - 0.05) ** 2) * 4.5) * max(0.0, (z + 0.02) / 0.10)
                thenar = 0.011 * math.exp(-((ca - 0.65) ** 2) * 5.0) * math.exp(-((z + 0.005) ** 2) / 0.0022)
                y = sa * ry_p + yc + cup + thenar
            else:
                ridge = -0.006 * (1.0 - ca * ca) * max(0.0, (z + 0.01) / 0.09)
                y = sa * ry_b + yc + ridge
            z_off = 0.005 * math.cos(a * 2) * (1.0 if z > 0.04 else 0.0)
            ring.append((x, y, z + z_off))
        rings.append(ring)
    return _loft_rings(rings, name="Glove_Palm", mat=mats["leather"])


def _build_palm_grip_pad(mats, palm_obj):
    """Plaque de grip ergonomique moulée par ray_cast sur le creux de la paume (+Y) avec barrettes."""
    bpy.context.view_layer.update()
    parts = []
    xs = [-0.062, -0.031, 0.0, 0.031, 0.062]
    zs = [-0.024, 0.002, 0.030, 0.055]
    bm = bmesh.new()
    top_grid = []
    bot_grid = []
    for zi, z in enumerate(zs):
        row_t, row_b = [], []
        for xi, x in enumerate(xs):
            edge = (xi in (0, len(xs) - 1)) or (zi in (0, len(zs) - 1))
            # Arrondi des coins du patch
            corner = (xi in (0, len(xs) - 1)) and (zi in (0, len(zs) - 1))
            lift = 0.0035 if corner else (0.0055 if edge else 0.0105)
            row_t.append(bm.verts.new(_project_palm(palm_obj, x, z, lift)))
            row_b.append(bm.verts.new(_project_palm(palm_obj, x, z, -0.004)))
        top_grid.append(row_t)
        bot_grid.append(row_b)

    for zi in range(len(zs) - 1):
        for xi in range(len(xs) - 1):
            bm.faces.new((top_grid[zi][xi], top_grid[zi][xi + 1], top_grid[zi + 1][xi + 1], top_grid[zi + 1][xi]))
            bm.faces.new((bot_grid[zi][xi], bot_grid[zi + 1][xi], bot_grid[zi + 1][xi + 1], bot_grid[zi][xi + 1]))
    for xi in range(len(xs) - 1):
        bm.faces.new((bot_grid[0][xi], bot_grid[0][xi + 1], top_grid[0][xi + 1], top_grid[0][xi]))
        bm.faces.new((top_grid[-1][xi], top_grid[-1][xi + 1], bot_grid[-1][xi + 1], bot_grid[-1][xi]))
    for zi in range(len(zs) - 1):
        bm.faces.new((top_grid[zi][0], top_grid[zi + 1][0], bot_grid[zi + 1][0], bot_grid[zi][0]))
        bm.faces.new((bot_grid[zi][-1], bot_grid[zi + 1][-1], top_grid[zi + 1][-1], top_grid[zi][-1]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Glove_PalmPad")
    bm.to_mesh(me)
    bm.free()
    pad = bpy.data.objects.new("Glove_PalmPad", me)
    bpy.context.collection.objects.link(pad)
    pad.data.materials.append(mats["grip"])
    for p in me.polygons:
        p.use_smooth = True
    parts.append(pad)

    # 3 nervures souples incurvées qui restent fièrement posées sur la plaque
    for k, z_bar in enumerate((-0.006, 0.017, 0.040)):
        w = 0.046 - abs(k - 1) * 0.007
        pts = [
            _project_palm(palm_obj, -w, z_bar, 0.010),
            _project_palm(palm_obj, 0.0, z_bar, 0.013),
            _project_palm(palm_obj, +w, z_bar, 0.010),
        ]
        bar = _rounded_tube(pts, [0.0040, 0.0052, 0.0040], seg=6, mat=mats["rubber"], name=f"Glove_GripBar_{k}", end_dome=True)
        parts.append(bar)
    return parts


def _build_fingers(mats):
    """4 doigts articulés à bout sphérique fléchis vers la paume + capuchons caoutchouc profilés."""
    parts = []
    # (x_base, y_base, z_base, length, radius, splay_deg, curl_deg)
    specs = [
        (-0.088, 0.012, 0.060, 0.106, 0.0225, -7.5, 36.0),   # Auriculaire
        (-0.032, 0.016, 0.076, 0.126, 0.0255, -2.5, 31.0),   # Annulaire
        (+0.028, 0.018, 0.080, 0.134, 0.0265, +1.5, 28.0),   # Majeur
        (+0.086, 0.015, 0.070, 0.120, 0.0250, +6.5, 31.0),   # Index
    ]
    for idx, (xb, yb, zb, length, rad, splay_deg, curl_deg) in enumerate(specs):
        splay = math.radians(splay_deg)
        curl = math.radians(curl_deg)
        t_vals = [0.0, 0.34, 0.68, 1.0]
        pts = []
        for t in t_vals:
            ang = curl * (t ** 1.35)
            dx = math.sin(splay) * length * t
            dy = math.sin(ang) * length * t * 0.85
            dz = math.cos(ang) * length * t
            pts.append((xb + dx, yb + dy, zb + dz))
        radii = [rad * 1.08, rad * 0.96, rad * 0.88, rad * 0.78]
        f_obj = _rounded_tube(pts, radii, seg=10, mat=mats["leather"], name=f"Glove_Finger_{idx}", end_dome=True)
        parts.append(f_obj)

        # Renfort caoutchouc moulé sur le dos de la 1re phalange (-Y) : arceau galbé
        p0 = Vector(pts[0])
        p1 = Vector(pts[1])
        p_a = p0.lerp(p1, 0.22) + Vector((0.0, -rad * 0.62, 0.0))
        p_b = p0.lerp(p1, 0.85) + Vector((0.0, -rad * 0.62, 0.0))
        kpad = _rounded_tube(
            [p_a, p_b],
            [(rad * 0.85, rad * 0.45), (rad * 0.78, rad * 0.42)],
            seg=8,
            mat=mats["accent"],
            name=f"Glove_FingerPad_{idx}",
            end_dome=True,
        )
        parts.append(kpad)
    return parts


def _build_thumb(mats):
    """Pouce opposable côté +X à bout rond, fléchi vers l'avant (+Z) et la paume (+Y)."""
    pts = [
        (0.082, 0.016, -0.010),
        (0.118, 0.030, 0.036),
        (0.140, 0.048, 0.084),
        (0.142, 0.066, 0.128),
    ]
    radii = [0.035, 0.031, 0.027, 0.023]
    thumb = _rounded_tube(pts, radii, seg=10, mat=mats["leather"], name="Glove_Thumb", end_dome=True)

    # Renfort caoutchouc dorsal épousant l'axe du pouce
    p_a = Vector(pts[1]) + Vector((0.016, -0.016, 0.0))
    p_b = Vector(pts[2]) + Vector((0.014, -0.014, 0.0))
    tpad = _rounded_tube(
        [p_a, p_b],
        [(0.018, 0.012), (0.016, 0.011)],
        seg=8,
        mat=mats["rubber"],
        name="Glove_ThumbPad",
        end_dome=True,
    )
    return [thumb, tpad]


def _build_knuckle_armor(mats):
    """Bouclier caoutchouc sculpté sur le dos de la main (-Y) + sangle de poignet + boucle métal."""
    stations = [
        (-0.008, 0.082, 0.013, -0.048),
        (+0.022, 0.102, 0.018, -0.046),
        (+0.054, 0.106, 0.019, -0.036),
        (+0.074, 0.092, 0.014, -0.022),
    ]
    seg = 12
    rings = []
    for z, rx, thick, y_base in stations:
        ring = []
        for i in range(seg):
            a = 2.0 * math.pi * i / seg
            ca, sa = math.cos(a), math.sin(a)
            x = ca * rx + 0.002
            knuckle_bumps = 0.006 * (0.5 + 0.5 * math.cos(ca * math.pi * 4.0)) if sa < 0 else 0.0
            curve_back = 0.016 * (ca * ca)
            y = y_base + sa * thick + curve_back - knuckle_bumps
            ring.append((x, y, z))
        rings.append(ring)
    armor = _loft_rings(rings, name="Glove_KnuckleArmor", mat=mats["rubber"])

    # Empiècement cuir argenté léger sous le bouclier pour casser le blanc uniforme
    panel = _loft_rings(
        [
            [(math.cos(a) * 0.078 + 0.002, -0.042 + math.sin(a) * 0.010 + 0.014 * math.cos(a) ** 2, -0.040)
             for a in (2.0 * math.pi * i / 12 for i in range(12))],
            [(math.cos(a) * 0.092 + 0.002, -0.044 + math.sin(a) * 0.012 + 0.014 * math.cos(a) ** 2, -0.008)
             for a in (2.0 * math.pi * i / 12 for i in range(12))],
        ],
        name="Glove_BackPanel",
        mat=mats["panel"],
    )

    # Sangle dorsale courbée proprement autour du poignet (-Y)
    s_pts = [
        (-0.076, -0.022, -0.048),
        (-0.042, -0.048, -0.048),
        (0.000, -0.056, -0.048),
        (+0.044, -0.048, -0.048),
        (+0.078, -0.020, -0.048),
    ]
    strap = _rounded_tube(
        s_pts,
        [(0.011, 0.007)] * len(s_pts),
        seg=8,
        mat=mats["accent"],
        name="Glove_WristStrap",
        end_dome=True,
    )

    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(-0.052, -0.049, -0.048))
    buckle = bpy.context.active_object
    buckle.scale = (0.024, 0.016, 0.028)
    buckle.rotation_euler = (0.0, 0.0, math.radians(-26))
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bv = buckle.modifiers.new("Bev", "BEVEL")
    bv.width = 0.004
    bv.segments = 1
    bpy.ops.object.modifier_apply(modifier="Bev")
    for p in buckle.data.polygons:
        p.use_smooth = True
    buckle.data.materials.append(mats["metal"])
    buckle.name = "Glove_Buckle"
    return [armor, panel, strap, buckle]


def _build_neoprene_cuff(mats):
    """Manchette néoprène côtelée avec liseré blanc contrasté (z = -0.140 .. -0.056)."""
    profile = [
        (-0.140, 0.088, 0.064),
        (-0.132, 0.094, 0.068),
        (-0.123, 0.084, 0.060),
        (-0.114, 0.092, 0.066),
        (-0.105, 0.082, 0.058),
        (-0.096, 0.090, 0.064),
        (-0.087, 0.080, 0.056),
        (-0.076, 0.088, 0.062),
        (-0.064, 0.084, 0.058),
        (-0.056, 0.078, 0.052),
    ]
    seg = 16
    rings = []
    for z, rx, ry in profile:
        rings.append([(math.cos(a) * rx + 0.002, math.sin(a) * ry + 0.004, z)
                      for a in (2.0 * math.pi * i / seg for i in range(seg))])
    cuff = _loft_rings(rings, name="Glove_Cuff", mat=mats["neoprene"])

    trim_profile = [
        (-0.142, 0.089, 0.065),
        (-0.136, 0.097, 0.071),
        (-0.129, 0.095, 0.069),
    ]
    trim_rings = []
    for z, rx, ry in trim_profile:
        trim_rings.append([(math.cos(a) * rx + 0.002, math.sin(a) * ry + 0.004, z)
                           for a in (2.0 * math.pi * i / seg for i in range(seg))])
    trim = _loft_rings(trim_rings, name="Glove_CuffTrim", mat=mats["trim"])
    return [cuff, trim]


def build_glove(out_path: str = OUT_GLB, tex_size: int = 512):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mats = make_glove_materials()

    palm = _build_palm(mats)
    parts = [palm]
    parts.extend(_build_palm_grip_pad(mats, palm))
    parts.extend(_build_fingers(mats))
    parts.extend(_build_thumb(mats))
    parts.extend(_build_knuckle_armor(mats))
    parts.extend(_build_neoprene_cuff(mats))

    bpy.ops.object.select_all(action="DESELECT")
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    glove = bpy.context.active_object
    glove.name = "Gant"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for p in glove.data.polygons:
        p.use_smooth = True

    cur_tris = sum(len(p.vertices) - 2 for p in glove.data.polygons)
    print(f"[GloveKC] Tris avant décimation : {cur_tris}")
    if cur_tris > 2180:
        KS.decimate_ratio(glove, 2050)
        cur_tris = sum(len(p.vertices) - 2 for p in glove.data.polygons)
        print(f"[GloveKC] Tris après décimation : {cur_tris}")

    _, final_tris = KS.bake_pbr_object(
        [glove],
        out_glb_path=out_path,
        tex_size=tex_size,
        samples=24,
        unwrap=True,
        ao_dist=0.14,
        bake_emission=False,
        name="GloveKC",
        jpeg_albedo=True,
    )
    assert final_tris <= 2200, f"Budget tris dépassé pour main.glb : {final_tris} > 2200"
    print(f"[GloveKC] Exporté {out_path} ({final_tris} tris)")
    return final_tris


if __name__ == "__main__":
    build_glove()
