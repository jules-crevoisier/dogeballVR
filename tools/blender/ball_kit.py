"""Balles de jeu AAA Knockout City × peinture à la main (coques sculptées cuites PBR 512px + Rainure lumineuse).

Compatibilité stricte Ball.cs :
- JAMAIS d'objet nommé « Balle » (Ball.cs le supprime via GetNodeOrNull("Balle")?.QueueFree()).
- Coque principale nommée « Coque », rayon exact 0,15 m (diamètre 0,30 m).
- Objet séparé nommé « Rainure » (matériau neon_balle) teinté dynamiquement par Ball.cs.
- Objet séparé nommé « Etincelle » sur balle_bombe (matériau neon_etincelle).
- Budget <= 2 500 triangles par balle.

Usage :
    blender --background --python tools/blender/ball_kit.py -- assets/models
    blender --background --python tools/blender/ball_kit.py -- assets/models bombe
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
from mathutils import Euler, Matrix, Vector, noise  # noqa: E402

import kc_sculpt  # noqa: E402
import lib  # noqa: E402
from props_kit import TAU, displace, lathe, mix, sphere, sstep, sweep  # noqa: E402

R = 0.15


def _tex(name: str):
    p = os.path.join(TEX_DIR, name)
    return p if os.path.exists(p) else None


def seam(n=160, r=R):
    """Couture de balle de tennis : courbe fermée sur la sphère, deux panneaux égaux de part et d'autre."""
    a, b = 0.75, 0.25
    pts = []
    for i in range(n):
        t = TAU * i / n
        p = Vector((
            a * math.cos(t) + b * math.cos(3 * t),
            a * math.sin(t) - b * math.sin(3 * t),
            2.0 * math.sqrt(a * b) * math.sin(2 * t),
        ))
        pts.append(p.normalized() * r)
    return pts


SEAM_HI = seam(320, R)


def seam_info(p):
    """(distance à la couture le long de la surface, côté +1/-1, paramètre t) pour un point p."""
    d = p.normalized() * R
    best, bi = 1e9, 0
    for i, s in enumerate(SEAM_HI):
        dd = (s - d).length_squared
        if dd < best:
            best, bi = dd, i
    s = SEAM_HI[bi]
    t = SEAM_HI[(bi + 1) % len(SEAM_HI)] - SEAM_HI[bi - 1]
    side = 1.0 if s.normalized().cross(t).dot(d - s) > 0 else -1.0
    return math.sqrt(best), side, bi / len(SEAM_HI)


def _spherical_tube(pts, r, n=6, name="tube"):
    """Tube fermé sans torsion le long d'une courbe tracée sur une sphère centrée à l'origine."""
    pts = [Vector(p) for p in pts]
    m = len(pts)
    bm = bmesh.new()
    rings = []
    for i in range(m):
        p = pts[i]
        tan = (pts[(i + 1) % m] - pts[i - 1]).normalized()
        rad = p.normalized()
        bn = tan.cross(rad).normalized()
        rad = bn.cross(tan).normalized()
        ring = [bm.verts.new(p + (rad * math.cos(TAU * j / n) + bn * math.sin(TAU * j / n)) * r) for j in range(n)]
        rings.append(ring)
    for i in range(m):
        ra, rb = rings[i], rings[(i + 1) % m]
        for j in range(n):
            k = (j + 1) % n
            bm.faces.new((ra[j], ra[k], rb[k], rb[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def groove_tube(r=R + 0.001, w=0.0054, n=60, sides=5, pts=None):
    pts = pts if pts is not None else seam(n, r)
    ob = _spherical_tube(pts, w, n=sides, name="Rainure")
    ob.data.name = "Rainure"
    ob.data.materials.append(lib.mat("neon_balle", "#FFFFFF", emissive=2.5))
    return ob


def _shade_smooth(ob):
    for p in ob.data.polygons:
        p.use_smooth = True


def _build_normale_shell():
    """Coque caoutchouc/cuir sportif jaune-vert (#D6FF2E / #B5E018) avec rainure creusée et panneaux galbés."""
    ob = sphere(R, sub=4, name="Coque")
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.verts.ensure_lookup_table()
    # Densifie uniquement les arêtes proches de la couture pour sculpter un sillon net <= 1 800 tris
    seam_edges = []
    for e in bm.edges:
        mid = (e.verts[0].co + e.verts[1].co) * 0.5
        if seam_info(mid)[0] < 0.014:
            seam_edges.append(e)
    if seam_edges:
        bmesh.ops.subdivide_edges(bm, edges=seam_edges, cuts=1, use_grid_fill=True)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.normal_update()

    mask_layer = bm.loops.layers.float_color.new("Mask")
    for v in bm.verts:
        n = v.co.normalized()
        dist, side, st = seam_info(n * R)
        # Profil sculpté : creux net sous Rainure (-5.2 mm), petit bourrelet caoutchouc (+0.8 mm), panneau bombé à R
        if dist < 0.011:
            u = dist / 0.011
            dr = -0.0052 * (1.0 - u * u) ** 1.4
        elif dist < 0.0165:
            u = (dist - 0.011) / 0.0055
            dr = 0.0008 * math.sin(u * math.pi)
        else:
            dr = 0.0002 * noise.noise(n * 38.0)
        v.co = n * (R + dr)

    for f in bm.faces:
        for lp in f.loops:
            n = lp.vert.co.normalized()
            dist, side, st = seam_info(n * R)
            panel = 1.0 if side > 0 else 0.0
            lip = max(0.0, min(1.0, 1.0 - (dist - 0.006) / 0.006)) if dist < 0.012 else 0.0
            stitch = 0.0
            if 0.010 <= dist <= 0.0165:
                stitch = max(0.0, math.sin(st * TAU * 46.0)) ** 3 * (1.0 - abs(dist - 0.0132) / 0.0033)
            lp[mask_layer] = (panel, lip, max(0.0, stitch), 1.0)

    bm.normal_update()
    bm.to_mesh(ob.data)
    bm.free()
    _shade_smooth(ob)
    ob.data.materials.append(_mat_normale_ball())
    return ob


def _mat_normale_ball():
    name = "ball_normale_mat"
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
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (2.6, 2.6, 2.6)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])

    # Attribut de masque sculpté (R=panneau A/B, G=lèvre sombre couture, B=piqûres)
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "Mask"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(attr.outputs["Color"], sep.inputs["Color"])

    # Couleurs exclusives jaune-vert sportif #D6FF2E / #B5E018 + modulation caoutchouc
    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 14.0
    ns.inputs["Detail"].default_value = 6.0
    ns.inputs["Roughness"].default_value = 0.65
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    panel_mix = nt.nodes.new("ShaderNodeMix")
    panel_mix.data_type = "RGBA"
    panel_mix.inputs["A"].default_value = kc_sculpt.hex_lin("#B5E018")
    panel_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#D6FF2E")
    nt.links.new(sep.outputs["Red"], panel_mix.inputs["Factor"])

    # Micro-grain caoutchouc via texture rubber_kc (léger pour garder le jaune-vert #D6FF2E éclatant)
    alb_p = _tex("rubber_kc_alb.png")
    nrm_p = _tex("rubber_kc_nrm.png")
    orm_p = _tex("rubber_kc_orm.png")
    if alb_p:
        ta = nt.nodes.new("ShaderNodeTexImage")
        ia = bpy.data.images.load(alb_p, check_existing=True)
        ia.colorspace_settings.name = "sRGB"
        ta.image = ia
        ta.projection = "BOX"
        ta.projection_blend = 0.35
        nt.links.new(mp.outputs["Vector"], ta.inputs["Vector"])

        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type = "RGBA"
        mul.blend_type = "MULTIPLY"
        mul.inputs["Factor"].default_value = 0.14
        nt.links.new(panel_mix.outputs["Result"], mul.inputs["A"])
        nt.links.new(ta.outputs["Color"], mul.inputs["B"])
        base_col = mul.outputs["Result"]
    else:
        base_col = panel_mix.outputs["Result"]

    # Lèvre sombre caoutchouc sous la couture lumineuse + piqûres
    lip_mix = nt.nodes.new("ShaderNodeMix")
    lip_mix.data_type = "RGBA"
    lip_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#4B5E16")
    nt.links.new(sep.outputs["Green"], lip_mix.inputs["Factor"])
    nt.links.new(base_col, lip_mix.inputs["A"])

    stitch_mix = nt.nodes.new("ShaderNodeMix")
    stitch_mix.data_type = "RGBA"
    stitch_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#6F8C18")
    nt.links.new(sep.outputs["Blue"], stitch_mix.inputs["Factor"])
    nt.links.new(lip_mix.outputs["Result"], stitch_mix.inputs["A"])
    nt.links.new(stitch_mix.outputs["Result"], bsdf.inputs["Base Color"])

    # Roughness : caoutchouc grip satiné sur panneaux (0.38..0.52), plus mat dans le creux (0.72)
    mr_r = nt.nodes.new("ShaderNodeMapRange")
    mr_r.inputs["To Min"].default_value = 0.38
    mr_r.inputs["To Max"].default_value = 0.54
    nt.links.new(ns.outputs["Fac"], mr_r.inputs["Value"])
    r_mix = nt.nodes.new("ShaderNodeMix")
    r_mix.data_type = "FLOAT"
    r_mix.inputs["B"].default_value = 0.74
    nt.links.new(sep.outputs["Green"], r_mix.inputs["Factor"])
    nt.links.new(mr_r.outputs["Result"], r_mix.inputs["A"])
    nt.links.new(r_mix.outputs["Result"], bsdf.inputs["Roughness"])

    # Normal / micro-grain caoutchouc + relief des piqûres
    bump_stitch = nt.nodes.new("ShaderNodeBump")
    bump_stitch.inputs["Strength"].default_value = 0.35
    bump_stitch.inputs["Distance"].default_value = 0.004
    nt.links.new(sep.outputs["Blue"], bump_stitch.inputs["Height"])

    if nrm_p:
        tn = nt.nodes.new("ShaderNodeTexImage")
        im_n = bpy.data.images.load(nrm_p, check_existing=True)
        im_n.colorspace_settings.name = "Non-Color"
        tn.image = im_n
        tn.projection = "BOX"
        tn.projection_blend = 0.35
        nt.links.new(mp.outputs["Vector"], tn.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.65
        nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bump_stitch.inputs["Normal"])
    nt.links.new(bump_stitch.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def _mat_bombe_iron():
    name = "bombe_iron_mat"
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
    vor.feature = "SMOOTH_F1"
    vor.inputs["Scale"].default_value = 26.0
    vor.inputs["Smoothness"].default_value = 0.65
    nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])

    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 12.0
    ns.inputs["Detail"].default_value = 6.0
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    mix_c = nt.nodes.new("ShaderNodeMix")
    mix_c.data_type = "RGBA"
    mix_c.inputs["A"].default_value = kc_sculpt.hex_lin("#272B38")
    mix_c.inputs["B"].default_value = kc_sculpt.hex_lin("#3F4457")
    nt.links.new(vor.outputs["Distance"], mix_c.inputs["Factor"])
    nt.links.new(mix_c.outputs["Result"], bsdf.inputs["Base Color"])

    mr = nt.nodes.new("ShaderNodeMapRange")
    mr.inputs["To Min"].default_value = 0.44
    mr.inputs["To Max"].default_value = 0.68
    nt.links.new(ns.outputs["Fac"], mr.inputs["Value"])
    nt.links.new(mr.outputs["Result"], bsdf.inputs["Roughness"])
    bsdf.inputs["Metallic"].default_value = 0.36

    bmp = nt.nodes.new("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = 0.45
    bmp.inputs["Distance"].default_value = 0.004
    nt.links.new(vor.outputs["Distance"], bmp.inputs["Height"])
    nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def _mat_bombe_hazard():
    name = "bombe_hazard_mat"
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
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.wave_type = "BANDS"
    wv.bands_direction = "DIAGONAL"
    wv.wave_profile = "SAW"
    wv.inputs["Scale"].default_value = 18.0
    wv.inputs["Distortion"].default_value = 0.3
    nt.links.new(tc.outputs["Object"], wv.inputs["Vector"])

    cr = nt.nodes.new("ShaderNodeValToRGB")
    cr.color_ramp.interpolation = "CONSTANT"
    cr.color_ramp.elements[0].color = kc_sculpt.hex_lin("#1D1F2A")
    e1 = cr.color_ramp.elements.new(0.48)
    e1.color = kc_sculpt.hex_lin("#F0BD2C")
    nt.links.new(wv.outputs["Fac"], cr.inputs["Fac"])
    nt.links.new(cr.outputs["Color"], bsdf.inputs["Base Color"])

    bsdf.inputs["Roughness"].default_value = 0.44
    bsdf.inputs["Metallic"].default_value = 0.25
    return m


def _mat_bombe_wick():
    name = "bombe_wick_mat"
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

    mr = nt.nodes.new("ShaderNodeMapRange")
    mr.inputs["From Min"].default_value = 0.175
    mr.inputs["From Max"].default_value = 0.255
    nt.links.new(sep.outputs["Z"], mr.inputs["Value"])

    mix_c = nt.nodes.new("ShaderNodeMix")
    mix_c.data_type = "RGBA"
    mix_c.inputs["A"].default_value = kc_sculpt.hex_lin("#CEBA8E")
    mix_c.inputs["B"].default_value = kc_sculpt.hex_lin("#2A1F18")
    nt.links.new(mr.outputs["Result"], mix_c.inputs["Factor"])
    nt.links.new(mix_c.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.92

    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.inputs["Scale"].default_value = 45.0
    wv.inputs["Distortion"].default_value = 1.6
    nt.links.new(tc.outputs["Object"], wv.inputs["Vector"])
    bmp = nt.nodes.new("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = 0.42
    bmp.inputs["Distance"].default_value = 0.004
    nt.links.new(wv.outputs["Fac"], bmp.inputs["Height"])
    nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def _low_rivet(loc, r=0.0065, h=0.005, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=True, segments=5, radius1=r, radius2=r * 0.45, depth=h)
    bm.faces.ensure_lookup_table()
    # Supprime la face inférieure cachée
    bot_faces = [f for f in bm.faces if f.normal.z < -0.5]
    if bot_faces:
        bmesh.ops.delete(bm, geom=bot_faces, context="FACES")
    bmesh.ops.translate(bm, vec=(0, 0, h * 0.35), verts=bm.verts)
    m = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    me = bpy.data.meshes.new("Rivet")
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("Rivet", me)
    bpy.context.collection.objects.link(ob)
    _shade_smooth(ob)
    return ob


def _build_bombe():
    """Bombe fonte martelée anthracite rétro-60s, bande équatoriale rivétée, collerette bronze, mèche tressée courbe, Etincelle & Rainure."""
    objs = []
    # Sphère fonte martelée en UV-sphere propre (24x12 = 528 tris) avec sillon équatorial sous Rainure
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=12, radius=R)
    for v in bm.verts:
        n = v.co.normalized()
        eq = abs(v.co.z)
        dr = -0.0045 * max(0.0, 1.0 - eq / 0.015) if eq < 0.015 else 0.0009 * noise.noise(n * 18.0)
        v.co = n * (R + dr)
    me = bpy.data.meshes.new("Coque")
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    core = bpy.data.objects.new("Coque", me)
    bpy.context.collection.objects.link(core)
    _shade_smooth(core)
    core.data.materials.append(_mat_bombe_iron())
    objs.append(core)

    # Bande équatoriale rivétée (deux colliers chanfreinés encadrant l'anneau Rainure)
    for sgn in (-1, 1):
        prof = [
            (R - 0.002, sgn * 0.010),
            (R + 0.006, sgn * 0.012),
            (R + 0.006, sgn * 0.025),
            (R - 0.002, sgn * 0.028),
        ]
        if sgn < 0:
            prof = list(reversed(prof))
        band = lathe(prof, n=24, closed=True, name=f"Bande{sgn}")
        _shade_smooth(band)
        band.data.materials.append(_mat_bombe_hazard())
        objs.append(band)

    rivet_mat = kc_sculpt.make_painterly_mat("bombe_rivet", "#A8B2C6", "#747E94", rough_a=0.34, metallic=0.40, noise_scale=18.0, bump_strength=0.12)
    for k in range(8):
        a = TAU * k / 8.0
        for sgn in (-1, 1):
            z = sgn * 0.0185
            r_pos = R + 0.005
            pos = (math.cos(a) * r_pos, math.sin(a) * r_pos, z)
            rv = _low_rivet(pos, r=0.006, h=0.0045, rot=(0, math.pi * 0.5, a))
            rv.data.materials.append(rivet_mat)
            objs.append(rv)

    # Collerette bronze / laiton usé au sommet
    top = R - 0.006
    bronze_mat = kc_sculpt.make_painterly_mat("bombe_bronze", "#D29846", "#875922", rough_a=0.32, rough_b=0.52, metallic=0.42, noise_scale=16.0, bump_strength=0.18)
    cap_prof = [
        (0.0, top + 0.036),
        (0.022, top + 0.036),
        (0.032, top + 0.028),
        (0.044, top + 0.024),
        (0.052, top + 0.014),
        (0.056, top - 0.008),
        (0.0, top - 0.008),
    ]
    cap = lathe(cap_prof, n=18, name="Collerette")
    _shade_smooth(cap)
    cap.data.materials.append(bronze_mat)
    objs.append(cap)

    for k in range(6):
        a = TAU * k / 6.0
        rv = _low_rivet((math.cos(a) * 0.043, math.sin(a) * 0.043, top + 0.021), r=0.005, h=0.004, rot=(0.25 * math.sin(a), -0.25 * math.cos(a), 0))
        rv.data.materials.append(bronze_mat)
        objs.append(rv)

    # Mèche tressée courbe organique via kc_sculpt.curve_tube
    wick_pts = [
        (0.0, 0.0, top + 0.032),
        (0.004, 0.004, top + 0.054),
        (-0.006, 0.014, top + 0.078),
        (0.008, 0.024, top + 0.100),
        (0.020, 0.028, top + 0.114),
    ]
    wick = kc_sculpt.curve_tube(
        wick_pts,
        radius=0.0082,
        radii=[0.0095, 0.0086, 0.0080, 0.0074, 0.0068],
        bevel_res=1,
        res_u=4,
        mat=_mat_bombe_wick(),
        name="Meche",
    )
    objs.append(wick)

    # Anneau Rainure équatorial séparé
    eq_pts = [(math.cos(TAU * i / 44) * (R + 0.002), math.sin(TAU * i / 44) * (R + 0.002), 0.0) for i in range(44)]
    rainure = groove_tube(pts=eq_pts, w=0.0068, sides=5)

    # Étincelle étoilée 3D séparée au bout de la mèche (12 pointes valence-5 sur icosphère sub=2 -> 80 tris)
    bm_sp = bmesh.new()
    bmesh.ops.create_icosphere(bm_sp, subdivisions=2, radius=0.0115)
    for v in bm_sp.verts:
        k = 2.05 if len(v.link_edges) == 5 else 0.50
        v.co *= k
        v.co.z *= 1.18
    bmesh.ops.translate(bm_sp, vec=Vector(wick_pts[-1]), verts=bm_sp.verts)
    bmesh.ops.recalc_face_normals(bm_sp, faces=bm_sp.faces)
    me_sp = bpy.data.meshes.new("Etincelle")
    bm_sp.normal_update()
    bm_sp.to_mesh(me_sp)
    bm_sp.free()
    spark = bpy.data.objects.new("Etincelle", me_sp)
    bpy.context.collection.objects.link(spark)
    spark.data.materials.append(lib.mat("neon_etincelle", "#FFB23A", emissive=3.2))

    return objs, [rainure, spark]


def _hex_pad_obj(normal: Vector, radius: float = 0.026, height: float = 0.006):
    """Pavé amortisseur hexagonal sculpté sans face inférieure, posé sur la sphère selon `normal`."""
    bm = bmesh.new()
    r_base = radius
    r_top = radius * 0.74
    z_bot = -0.003
    z_top = height
    bot = [bm.verts.new((math.cos(TAU * i / 6) * r_base, math.sin(TAU * i / 6) * r_base, z_bot)) for i in range(6)]
    top = [bm.verts.new((math.cos(TAU * i / 6) * r_top, math.sin(TAU * i / 6) * r_top, z_top)) for i in range(6)]
    for i in range(6):
        j = (i + 1) % 6
        bm.faces.new((bot[i], bot[j], top[j], top[i]))
    top_face = bm.faces.new(top)
    bmesh.ops.triangulate(bm, faces=[top_face])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    q = normal.normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()
    m = Matrix.Translation(normal.normalized() * (R - 0.0055)) @ q
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    me = bpy.data.meshes.new("HexPad")
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("HexPad", me)
    bpy.context.collection.objects.link(ob)
    _shade_smooth(ob)
    return ob


def _build_rebond():
    """Balle cinétique améthyste/argent avec nervures caoutchouc saillantes et pavés hexagonaux sculptés."""
    objs = []
    # Coque interne améthyste profond (sub=4 = 1280 tris décimée doucement à 960 tris pour laisser le budget aux pavés)
    core = sphere(R - 0.005, sub=4, name="Coque")
    displace(core, lambda co: co.normalized() * (R - 0.005 + 0.0002 * noise.noise(co * 40)))
    kc_sculpt.decimate_ratio(core, 700)
    _shade_smooth(core)
    core_mat = kc_sculpt.make_image_mat(
        "rebond_core",
        _tex("rubber_kc_alb.png"),
        _tex("rubber_kc_nrm.png"),
        rough=0.64,
        scale=2.5,
        tint="#381E78",
    ) if _tex("rubber_kc_alb.png") else kc_sculpt.make_painterly_mat("rebond_core", "#381E78", "#22104F", rough_a=0.64)
    core.data.materials.append(core_mat)
    objs.append(core)

    # Nervure caoutchouc/argent saillante sans torsion qui encadre exactement la couture
    rib = _spherical_tube(seam(60, R - 0.003), 0.0112, n=6, name="Nervure")
    rib_mat = kc_sculpt.make_painterly_mat("rebond_rib", "#C6D0E4", "#8D98B2", rough_a=0.30, rough_b=0.45, metallic=0.38, noise_scale=16.0, bump_strength=0.14)
    rib.data.materials.append(rib_mat)
    objs.append(rib)

    # Pavés amortisseurs hexagonaux améthyste répartis en treillis de Fibonacci (hors couture)
    pad_mat = kc_sculpt.make_image_mat(
        "rebond_pad",
        _tex("rubber_kc_alb.png"),
        _tex("rubber_kc_nrm.png"),
        rough=0.36,
        scale=3.0,
        tint="#A474FF",
    ) if _tex("rubber_kc_alb.png") else kc_sculpt.make_painterly_mat("rebond_pad", "#9E6EFF", "#6F44D6", rough_a=0.36)
    golden = math.pi * (3.0 - math.sqrt(5.0))
    n_samples = 42
    pads_added = 0
    for i in range(n_samples):
        y = 1.0 - (i / float(n_samples - 1)) * 2.0
        rad = math.sqrt(max(0.0, 1.0 - y * y))
        theta = golden * i
        nrm = Vector((math.cos(theta) * rad, y, math.sin(theta) * rad)).normalized()
        if seam_info(nrm * R)[0] < 0.032:
            continue
        pad = _hex_pad_obj(nrm, radius=0.025, height=0.0055)
        pad.data.materials.append(pad_mat)
        objs.append(pad)
        pads_added += 1
        if pads_added >= 24:
            break

    rainure = groove_tube(r=R + 0.0034, w=0.0052, n=60, sides=5)
    return objs, [rainure]


def _build_ball_raw(kind: str):
    if kind == "normale":
        return [_build_normale_shell()], [groove_tube(r=R - 0.0005, w=0.0052, n=56, sides=5)]
    if kind == "bombe":
        return _build_bombe()
    if kind == "rebond":
        return _build_rebond()
    raise KeyError(f"Type de balle inconnu: {kind}")


BALLS = {"normale": lambda: _build_ball_raw("normale"), "bombe": lambda: _build_ball_raw("bombe"), "rebond": lambda: _build_ball_raw("rebond")}


def parts(kind: str):
    """Pièces cuites en mémoire d'une balle (compatibilité capsules.py / gen_assets.py) : Coque + Rainure (+ Etincelle)."""
    objs, extras = _build_ball_raw(kind)
    target = objs[0] if len(objs) == 1 else kc_sculpt._join_meshes(objs, name="Coque", apply_xf=True)
    target.name = target.data.name = "Coque"
    bpy.ops.object.select_all(action="DESELECT")
    target.select_set(True)
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.012, correct_aspect=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    kc_sculpt._run_all_bakes(target, tex_size=512, samples=10, ao_dist=0.08, bake_emission=False, name=f"balle_{kind}", jpeg_albedo=True)
    return [target] + list(extras)


def build(kind: str, out_dir: str):
    lib.reset()
    objs, extras = _build_ball_raw(kind)
    out_path = os.path.join(out_dir, f"balle_{kind}.glb")
    target, tri_count = kc_sculpt.bake_pbr_object(
        objs,
        out_path,
        tex_size=512,
        samples=10,
        unwrap=True,
        ao_dist=0.08,
        bake_emission=False,
        extra_objs_export=extras,
        name="Coque",
        jpeg_albedo=True,
    )
    # Assure le nom exact « Coque » même quand len(objs) == 1
    if target.name != "Coque":
        target.name = target.data.name = "Coque"
        bpy.ops.object.select_all(action="DESELECT")
        for o in [target] + list(extras):
            o.select_set(True)
        bpy.ops.export_scene.gltf(
            filepath=out_path,
            export_format="GLB",
            use_selection=True,
            export_apply=True,
            export_yup=True,
            export_materials="EXPORT",
            export_image_format="AUTO",
            export_cameras=False,
            export_lights=False,
        )
    return tri_count


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    out = argv[0] if argv else os.path.join(ROOT, "assets", "models")
    kinds = argv[1:] or list(BALLS)
    for k in kinds:
        t = build(k, out)
        print(f"balle_{k:10s} {t:6d} triangles")
