#!/usr/bin/env python3
"""Génération AAA style Knockout City x peinture à la main des 4 héros jouables riggés :
- Riko (avatar_orange_rig,  base UAL2_Standard.glb)
- Bo   (avatar_orange2_rig, base UAL2_Standard.glb)
- Nova (avatar_bleu_rig,    base Mannequin_F.glb)
- Kai  (avatar_bleu2_rig,   base UAL2_Standard.glb)

Chaque héros réutilise strictement le squelette UE de mannequin.py (ROT_Z = pi, SCALE = 0.95,
semelles posées à Z = 0.0), transfère les poids (DATA_TRANSFER POLYINTERP_NEAREST + lissage),
supprime le maillage mannequin gris source, cuit Albedo (JPEG) + Tangent Normal + ORM via
kc_sculpt.bake_pbr_rigged, et exporte PC (<= 13 500 tris, 1024 px) + Quest (<= 7 500 tris, 512 px).

Usage :
  blender --background --python-exit-code 1 --python tools/blender/heroes_kc.py [-- --only riko,bo,nova,kai] [--pc-only]
"""
import json
import math
import os
import re
import struct
import sys
import tempfile
import zlib

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Quaternion, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import kc_sculpt as KS  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
SRC_DIR = os.path.join(HERE, "sources", "quaternius")
OUT_DIR = os.path.join(ROOT, "assets", "models")
TEX_DIR = os.path.join(ROOT, "assets", "textures")

UAL1 = os.path.join(SRC_DIR, "UAL1_Standard.glb")
UAL2 = os.path.join(SRC_DIR, "UAL2_Standard.glb")
FEMALE = os.path.join(SRC_DIR, "Mannequin_F.glb")

SCALE = 0.95
PC_BUDGET = 13500
QUEST_BUDGET = 7500

REQUIRED_ANIMS = (
    "Repos", "Course", "Armer", "Lancer", "Passe", "Attrape",
    "Ramasser", "Esquive", "Saut", "Touche", "KO", "Celebration", "Victoire", "Defaite",
)


def _tx(name: str) -> str:
    return os.path.join(TEX_DIR, name)


# ----------------------------------------------------------------- Matériaux picturaux AAA (Arcane / KC)
def make_skin_mat(name: str, base_hex: str, blush_hex: str = "#DF7565", head_center=(0.0, 0.005, 1.705)):
    """Shader de peau peint à la main : variations chaud/froid, blush joues/nez, creux AO."""
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    c_base = KS.hex_lin(base_hex)
    c_warm = (min(1.0, c_base[0] * 1.10 + 0.02), min(1.0, c_base[1] * 1.05 + 0.01), c_base[2] * 0.94, 1.0)
    c_shad = (c_base[0] * 0.72, c_base[1] * 0.62, min(1.0, c_base[2] * 0.70 + 0.025), 1.0)
    c_blush = KS.hex_lin(blush_hex)

    tc = nt.nodes.new("ShaderNodeTexCoord")
    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 8.0
    ns.inputs["Detail"].default_value = 4.0
    ns.inputs["Roughness"].default_value = 0.55
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    mix1 = nt.nodes.new("ShaderNodeMix")
    mix1.data_type = "RGBA"
    mix1.inputs["A"].default_value = c_base
    mix1.inputs["B"].default_value = c_warm
    nt.links.new(ns.outputs["Fac"], mix1.inputs["Factor"])

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 8
    ao.only_local = True
    ao.inputs["Distance"].default_value = 0.09

    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = "RGBA"
    mix_ao.inputs["A"].default_value = c_shad
    nt.links.new(ao.outputs["AO"], mix_ao.inputs["Factor"])
    nt.links.new(mix1.outputs["Result"], mix_ao.inputs["B"])

    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])
    abs_x = nt.nodes.new("ShaderNodeMath")
    abs_x.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["X"], abs_x.inputs[0])

    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(abs_x.outputs["Value"], comb.inputs["X"])
    nt.links.new(sep.outputs["Y"], comb.inputs["Y"])
    nt.links.new(sep.outputs["Z"], comb.inputs["Z"])

    dist_cheek = nt.nodes.new("ShaderNodeVectorMath")
    dist_cheek.operation = "DISTANCE"
    dist_cheek.inputs[1].default_value = (0.056, head_center[1] + 0.082, head_center[2] - 0.026)
    nt.links.new(comb.outputs["Vector"], dist_cheek.inputs[0])

    mr_blush = nt.nodes.new("ShaderNodeMapRange")
    mr_blush.inputs["From Min"].default_value = 0.008
    mr_blush.inputs["From Max"].default_value = 0.052
    mr_blush.inputs["To Min"].default_value = 0.34
    mr_blush.inputs["To Max"].default_value = 0.0
    nt.links.new(dist_cheek.outputs["Value"], mr_blush.inputs["Value"])

    mix_blush = nt.nodes.new("ShaderNodeMix")
    mix_blush.data_type = "RGBA"
    mix_blush.inputs["B"].default_value = c_blush
    nt.links.new(mr_blush.outputs["Result"], mix_blush.inputs["Factor"])
    nt.links.new(mix_ao.outputs["Result"], mix_blush.inputs["A"])
    nt.links.new(mix_blush.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Roughness"].default_value = 0.56
    bsdf.inputs["Metallic"].default_value = 0.0
    return m


def make_cloth_mat(name: str, hex_col: str, rough: float = 0.72, metallic: float = 0.0, scale: float = 3.2, ribbed: bool = False):
    """Tissu streetwear pictural à variation doux + normal tissé propre (compression PNG optimale)."""
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = KS.make_image_mat(
        name,
        _tx("fabric_kc_alb.png"),
        nrm_path=_tx("fabric_kc_nrm.png"),
        rough=rough,
        metallic=metallic,
        scale=scale,
        tint=hex_col,
    )
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.bl_idname == "ShaderNodeBsdfPrincipled")
    tc = next(n for n in nt.nodes if n.bl_idname == "ShaderNodeTexCoord")
    # Normal map discret pour garder une carte normale lisible façon peinture à la main et légère en PNG
    for n in nt.nodes:
        if n.bl_idname == "ShaderNodeNormalMap":
            n.inputs["Strength"].default_value = 0.22
    if ribbed:
        wv = nt.nodes.new("ShaderNodeTexWave")
        wv.wave_type = "BANDS"
        wv.bands_direction = "X"
        wv.inputs["Scale"].default_value = 28.0
        wv.inputs["Distortion"].default_value = 0.3
        nt.links.new(tc.outputs["Object"], wv.inputs["Vector"])
        bmp = nt.nodes.new("ShaderNodeBump")
        bmp.inputs["Strength"].default_value = 0.18
        bmp.inputs["Distance"].default_value = 0.005
        nt.links.new(wv.outputs["Fac"], bmp.inputs["Height"])
        if bsdf.inputs["Normal"].links:
            old_nrm = bsdf.inputs["Normal"].links[0].from_node
            nt.links.new(old_nrm.outputs["Normal"], bmp.inputs["Normal"])
        nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_rubber_mat(name: str, hex_col: str, rough: float = 0.48, scale: float = 3.6):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = KS.make_image_mat(
        name,
        _tx("rubber_kc_alb.png"),
        nrm_path=_tx("rubber_kc_nrm.png"),
        rough=rough,
        metallic=0.04,
        scale=scale,
        tint=hex_col,
    )
    for n in m.node_tree.nodes:
        if n.bl_idname == "ShaderNodeNormalMap":
            n.inputs["Strength"].default_value = 0.26
    return m


def make_hair_mat(name: str, root_hex: str, tip_hex: str):
    return KS.make_painterly_mat(
        name, root_hex, tip_hex, rough_a=0.60, rough_b=0.72, metallic=0.0, noise_scale=12.0, bump_strength=0.12, bump_scale=20.0
    )


def make_iris_mat(name: str, outer_hex: str, inner_hex: str):
    return KS.make_painterly_mat(name, outer_hex, inner_hex, rough_a=0.16, rough_b=0.20, noise_scale=18.0, bump_strength=0.0)


def build_zipper_along_stations(stations, mat, name="Zip", width=0.008, depth=0.0045, z_min=0.96, z_max=1.47):
    """Fermeture éclair moulée le long du profil frontal du buste + petite tirette métallique au col."""
    pts = [(0.0, cy + ry + 0.0015, z) for z, cy, _rx, ry in stations if z_min <= z <= z_max]
    rads = [(width, depth)] * len(pts)
    strip = tube_along(pts, rads, seg=8, mat=mat, name=name)
    top_x, top_y, top_z = pts[-1]
    pull = make_bevel_box((0.011, 0.007, 0.024), (top_x, top_y + 0.004, top_z - 0.012), mat, f"{name}_Pull", bevel=0.002)
    return [strip, pull]


# ----------------------------------------------------------------- Primitives de sculpture BMesh propres
def loft_rings(rings, name="Loft", mat=None, cap_start=True, cap_end=True, smooth=True):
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


def tube_along(pts, radii, seg=10, mat=None, name="Tube", cap_start=True, cap_end=True, end_dome=False):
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

    ref = Vector((0.0, 1.0, 0.0)) if abs(tangents[0].y) < 0.85 else Vector((1.0, 0.0, 0.0))
    normals = [tangents[0].cross(ref).normalized()]
    binormals = [tangents[0].cross(normals[0]).normalized()]
    for i in range(1, len(pvecs)):
        q = tangents[i - 1].rotation_difference(tangents[i])
        ni = (q @ normals[-1]).normalized()
        bi = tangents[i].cross(ni).normalized()
        normals.append(ni)
        binormals.append(bi)

    rings = []
    for c, r, n, b in zip(pvecs, radii, normals, binormals):
        rx, ry = r if isinstance(r, (tuple, list)) else (r, r)
        ring = []
        for k in range(seg):
            a = 2.0 * math.pi * k / seg
            p = c + n * (math.cos(a) * rx) + b * (math.sin(a) * ry)
            ring.append((p.x, p.y, p.z))
        rings.append(ring)

    if end_dome:
        c_end, t_end, n_end, b_end = pvecs[-1], tangents[-1], normals[-1], binormals[-1]
        rl = radii[-1]
        rx0, ry0 = rl if isinstance(rl, (tuple, list)) else (rl, rl)
        for frac_r, frac_z in ((0.76, 0.45), (0.38, 0.85)):
            rings.append([
                tuple(c_end + t_end * (rx0 * frac_z) + n_end * (math.cos(a) * rx0 * frac_r) + b_end * (math.sin(a) * ry0 * frac_r))
                for a in (2.0 * math.pi * k / seg for k in range(seg))
            ])
    return loft_rings(rings, name=name, mat=mat, cap_start=cap_start, cap_end=cap_end)


def hair_strand(points, radii, mat, name="HairLock", bevel_res=2, res_u=5):
    """Mèche de cheveux Bézier/NURBS sculptée via kc_sculpt.curve_tube."""
    return KS.curve_tube(
        points,
        radius=max(radii),
        radii=radii,
        bevel_res=bevel_res,
        res_u=res_u,
        mat=mat,
        name=name,
        close=False,
    )


def make_emblem_mat(name: str, base_hex: str, layers: list[tuple[str, float, str]], rough: float = 0.68):
    """Matériau brodé multi-couches (cercle / losange) sur un seul disque via l'attribut EmblemCoord -> zéro AO noirci et zéro Z-fighting."""
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = rough
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "EmblemCoord"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(attr.outputs["Color"], sep.inputs["Color"])

    def _signed(sock):
        ma = nt.nodes.new("ShaderNodeMath")
        ma.operation = "MULTIPLY_ADD"
        ma.inputs[1].default_value = 2.0
        ma.inputs[2].default_value = -1.0
        nt.links.new(sock, ma.inputs[0])
        return ma.outputs[0]

    dx = _signed(sep.outputs["Red"])
    dz = _signed(sep.outputs["Green"])

    # Distance circulaire sqrt(dx^2 + dz^2)
    mulx = nt.nodes.new("ShaderNodeMath"); mulx.operation = "MULTIPLY"
    nt.links.new(dx, mulx.inputs[0]); nt.links.new(dx, mulx.inputs[1])
    mulz = nt.nodes.new("ShaderNodeMath"); mulz.operation = "MULTIPLY"
    nt.links.new(dz, mulz.inputs[0]); nt.links.new(dz, mulz.inputs[1])
    add_sq = nt.nodes.new("ShaderNodeMath"); add_sq.operation = "ADD"
    nt.links.new(mulx.outputs[0], add_sq.inputs[0]); nt.links.new(mulz.outputs[0], add_sq.inputs[1])
    r_circ = nt.nodes.new("ShaderNodeMath"); r_circ.operation = "SQRT"
    nt.links.new(add_sq.outputs[0], r_circ.inputs[0])

    # Distance losange |dx| + |dz|
    absx = nt.nodes.new("ShaderNodeMath"); absx.operation = "ABSOLUTE"
    nt.links.new(dx, absx.inputs[0])
    absz = nt.nodes.new("ShaderNodeMath"); absz.operation = "ABSOLUTE"
    nt.links.new(dz, absz.inputs[0])
    r_diam = nt.nodes.new("ShaderNodeMath"); r_diam.operation = "ADD"
    nt.links.new(absx.outputs[0], r_diam.inputs[0]); nt.links.new(absz.outputs[0], r_diam.inputs[1])

    cur_socket = None
    cur_const = KS.hex_lin(base_hex)
    for shape, thresh, hex_col in layers:
        lt = nt.nodes.new("ShaderNodeMath")
        lt.operation = "LESS_THAN"
        lt.inputs[1].default_value = thresh
        nt.links.new((r_diam if shape == "diamond" else r_circ).outputs[0], lt.inputs[0])
        mix = nt.nodes.new("ShaderNodeMix")
        mix.data_type = "RGBA"
        nt.links.new(lt.outputs[0], mix.inputs["Factor"])
        if cur_socket is not None:
            nt.links.new(cur_socket, mix.inputs["A"])
        else:
            mix.inputs["A"].default_value = cur_const
        mix.inputs["B"].default_value = KS.hex_lin(hex_col)
        cur_socket = mix.outputs["Result"]

    if cur_socket is not None:
        nt.links.new(cur_socket, bsdf.inputs["Base Color"])
    else:
        bsdf.inputs["Base Color"].default_value = cur_const

    # Grain brodé léger pour homogénéiser la normale avec le reste de la veste
    nrm_path = _tx("fabric_kc_nrm.png")
    if os.path.exists(nrm_path):
        tc = nt.nodes.new("ShaderNodeTexCoord")
        tn = nt.nodes.new("ShaderNodeTexImage")
        img = bpy.data.images.load(nrm_path, check_existing=True)
        img.colorspace_settings.name = "Non-Color"
        tn.image = img
        tn.projection = "BOX"
        tn.projection_blend = 0.25
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (4.0, 4.0, 4.0)
        nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])
        nt.links.new(mp.outputs["Vector"], tn.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.16
        nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def project_patch_on_surface(target_obj, points_xy_or_xz, ray_dir: Vector, offset: float = 0.006, radius: float = 0.085,
                             diamond: bool = False, seg: int = 16, mat=None, name="Patch"):
    """Projette un écusson/patch unique par ray_cast sur une veste avec attribut UV EmblemCoord et rebord rentré."""
    bpy.context.view_layer.update()
    cx, cz = points_xy_or_xz
    bm = bmesh.new()
    rings_spec = [0.001, radius * 0.35, radius * 0.70, radius]
    verts_rings = []
    vert_coords = {}
    ray_dir_n = ray_dir.normalized()
    ray_start_back = -ray_dir_n * 0.6

    for r_idx, rr in enumerate(rings_spec):
        if r_idx == 0:
            origin = Vector((cx, 0.0, cz)) + ray_start_back
            hit, loc, norm, _ = target_obj.ray_cast(origin, ray_dir_n)
            p = (loc + norm.normalized() * offset) if hit else Vector((cx, -0.17, cz))
            v = bm.verts.new(p)
            verts_rings.append([v])
            vert_coords[v] = (0.5, 0.5)
        else:
            ring = []
            n_seg = 4 if diamond else seg
            for k in range(n_seg):
                ang = (math.pi * 0.5 * k) if diamond else (2.0 * math.pi * k / n_seg)
                ux = math.cos(ang) * (rr / radius)
                uz = math.sin(ang) * (rr / radius)
                px = cx + math.cos(ang) * rr
                pz = cz + math.sin(ang) * rr
                origin = Vector((px, 0.0, pz)) + ray_start_back
                hit, loc, norm, _ = target_obj.ray_cast(origin, ray_dir_n)
                if not hit:
                    hit, loc, norm, _ = target_obj.ray_cast(Vector((cx, 0.0, cz)) + ray_start_back, ray_dir_n)
                    p = (loc + norm.normalized() * offset + Vector((px - cx, 0.0, pz - cz))) if hit else Vector((px, -0.17, pz))
                else:
                    p = loc + norm.normalized() * offset
                v = bm.verts.new(p)
                ring.append(v)
                vert_coords[v] = (0.5 + 0.5 * ux, 0.5 + 0.5 * uz)
            verts_rings.append(ring)

    n_seg = len(verts_rings[1])
    c_v = verts_rings[0][0]
    for k in range(n_seg):
        j = (k + 1) % n_seg
        bm.faces.new((c_v, verts_rings[1][j], verts_rings[1][k]))
        for r_i in range(1, len(verts_rings) - 1):
            bm.faces.new((verts_rings[r_i][k], verts_rings[r_i][j], verts_rings[r_i + 1][j], verts_rings[r_i + 1][k]))

    # Rebord biseauté rentré DANS le vêtement (+ ray_dir_n) pour ancrage sans fissure ni ombre noire
    outer_ring = verts_rings[-1]
    back_ring = []
    for v in outer_ring:
        bv = bm.verts.new(v.co + ray_dir_n * (offset + 0.005))
        back_ring.append(bv)
        vert_coords[bv] = vert_coords[v]
    for k in range(n_seg):
        j = (k + 1) % n_seg
        bm.faces.new((outer_ring[k], outer_ring[j], back_ring[j], back_ring[k]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.verts.index_update()
    idx_to_uv = {v.index: vert_coords[v] for v in bm.verts if v in vert_coords}
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()

    attr = me.color_attributes.new(name="EmblemCoord", type="FLOAT_COLOR", domain="CORNER")
    for poly in me.polygons:
        for li in poly.loop_indices:
            u_c, v_c = idx_to_uv.get(me.loops[li].vertex_index, (0.5, 0.5))
            attr.data[li].color = (u_c, v_c, 0.0, 1.0)

    obj = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(obj)
    if mat:
        obj.data.materials.append(mat)
    for p in me.polygons:
        p.use_smooth = not diamond
    return obj


def assign_vg_rigid(obj, bone_name: str):
    vg = obj.vertex_groups.get(bone_name) or obj.vertex_groups.new(name=bone_name)
    vg.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
    return obj


def make_bevel_box(size, loc, mat, name, bevel=0.008, seg=1, rot=(0.0, 0.0, 0.0)):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
    o = bpy.context.active_object
    o.scale = size
    o.rotation_euler = rot
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    if bevel > 0:
        bv = o.modifiers.new("Bev", "BEVEL")
        bv.width = bevel
        bv.segments = seg
        bpy.ops.object.modifier_apply(modifier="Bev")
    for p in o.data.polygons:
        p.use_smooth = True
    if mat:
        o.data.materials.append(mat)
    o.name = name
    return o


def make_ellipsoid(rad, loc, mat, name, seg=14, ring=10, scale=(1.0, 1.0, 1.0), rot=(0.0, 0.0, 0.0)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=ring, radius=rad, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    o.rotation_euler = rot
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    for p in o.data.polygons:
        p.use_smooth = True
    if mat:
        o.data.materials.append(mat)
    o.name = name
    return o


# ----------------------------------------------------------------- Tête & Visage Expressif Stylisé (Arcane / KC)
def build_stylized_head_and_face(
    center=(0.0, 0.005, 1.705),
    head_r=(0.112, 0.128, 0.142),
    skin_hex="#D89464",
    blush_hex="#DE6D5C",
    iris_outer="#B84B10",
    iris_inner="#F59B23",
    brow_hex="#1E1512",
    lip_hex="#7A3634",
    jaw_taper=0.22,
    cheek_boost=0.06,
    mood="confident",
):
    """Sculpte un crâne stylisé expressif (proportions Knockout City) + oreilles + nez + yeux + sourcils + sourire."""
    skin_mat = make_skin_mat(f"Skin_{skin_hex}", skin_hex, blush_hex, head_center=center)
    eye_w = KS.make_painterly_mat("EyeWhite", "#F7F5F0", "#E2DFDA", rough_a=0.14, rough_b=0.20, bump_strength=0.0)
    iris_m = make_iris_mat(f"Iris_{iris_outer}", iris_outer, iris_inner)
    pupil_m = KS.make_painterly_mat("PupilInk", "#11131E", "#1B1E2E", rough_a=0.10, rough_b=0.14, bump_strength=0.0)
    spec_m = KS.make_painterly_mat("EyeSpec", "#FFFFFF", "#F8FBFF", rough_a=0.06, rough_b=0.10, bump_strength=0.0)
    brow_m = make_hair_mat(f"Brow_{brow_hex}", brow_hex, brow_hex)
    lip_m = KS.make_painterly_mat(f"Lip_{lip_hex}", lip_hex, "#582224", rough_a=0.38, rough_b=0.46, bump_strength=0.04)

    cx, cy, cz = center
    rx, ry, rz = head_r

    def head_pos(dx, dy, dz):
        d = Vector((dx, dy, dz)).normalized()
        x, y, z = d.x, d.y, d.z
        sx = 1.0 - jaw_taper * (max(0.0, -z) ** 1.35)
        sx *= 1.0 + cheek_boost * math.exp(-((z + 0.05) ** 2 + (y - 0.55) ** 2) * 10.0)
        sy = 1.0 + (0.07 if y < 0 else 0.0) * min(1.0, -y * 2.0)
        if y > 0.45:
            sy *= 1.0 - 0.07 * (y - 0.45)
        if z < -0.50 and y > 0.20:
            sy *= 1.0 + 0.14 * (y - 0.20) * (-z - 0.50) * 2.4
        brow_ridge = 0.045 * math.exp(-((z - 0.22) ** 2) * 55.0) * max(0.0, y - 0.55) * 2.4
        return Vector((cx + x * rx * sx, cy + y * ry * sy * (1.0 + brow_ridge), cz + z * rz))

    def face_pt(nx, nz, out=0.0):
        ny = math.sqrt(max(0.01, 1.0 - nx * nx - nz * nz))
        p = head_pos(nx, ny, nz)
        n = Vector((nx / rx, ny / ry, nz / rz)).normalized()
        return p + n * out

    bpy.ops.mesh.primitive_uv_sphere_add(segments=22, ring_count=14, radius=1.0)
    skull = bpy.context.active_object
    for v in skull.data.vertices:
        v.co = head_pos(v.co.x, v.co.y, v.co.z)
    for p in skull.data.polygons:
        p.use_smooth = True
    skull.data.materials.append(skin_mat)
    skull.name = "H_Skull"
    parts = [skull]

    neck_rings = [
        [(cx + math.cos(a) * 0.058, cy - 0.012 + math.sin(a) * 0.058, cz - rz - 0.09) for a in (2 * math.pi * i / 12 for i in range(12))],
        [(cx + math.cos(a) * 0.052, cy - 0.005 + math.sin(a) * 0.052, cz - rz + 0.01) for a in (2 * math.pi * i / 12 for i in range(12))],
        [(cx + math.cos(a) * 0.054, cy + 0.002 + math.sin(a) * 0.054, cz - rz + 0.06) for a in (2 * math.pi * i / 12 for i in range(12))],
    ]
    parts.append(loft_rings(neck_rings, name="H_Neck", mat=skin_mat))

    for s in (-1, 1):
        ear = make_ellipsoid(
            0.028, (cx + s * (rx * 0.96), cy - 0.010, cz - 0.008),
            skin_mat, f"H_Ear_{s}", seg=10, ring=6, scale=(0.42, 0.72, 1.15), rot=(0.0, 0.0, math.radians(-s * 12)),
        )
        parts.append(ear)

    n_top = face_pt(0.0, 0.04, 0.002)
    n_tip = face_pt(0.0, -0.17, 0.017)
    n_bot = face_pt(0.0, -0.22, 0.001)
    parts.append(tube_along([n_top, n_tip, n_bot], [(0.010, 0.009), (0.015, 0.014), (0.012, 0.009)], seg=8, mat=skin_mat, name="H_Nose"))

    for s in (-1, 1):
        ex = s * 0.39
        ec = face_pt(ex, 0.04, -0.010)
        parts.append(make_ellipsoid(0.028, ec, eye_w, f"H_Eye_{s}", seg=12, ring=8, scale=(1.08, 0.48, 0.88), rot=(0.0, 0.0, math.radians(-s * 8))))
        ic = ec + Vector((0.0, 0.0105, -0.001))
        parts.append(make_ellipsoid(0.0185, ic, iris_m, f"H_Iris_{s}", seg=10, ring=8, scale=(0.98, 0.42, 1.04), rot=(0.0, 0.0, math.radians(-s * 8))))
        pc = ec + Vector((0.0, 0.0155, -0.001))
        parts.append(make_ellipsoid(0.0096, pc, pupil_m, f"H_Pupil_{s}", seg=8, ring=6, scale=(0.98, 0.38, 1.02)))
        hc = ec + Vector((s * 0.004, 0.0178, 0.007))
        parts.append(make_ellipsoid(0.0054, hc, spec_m, f"H_Spec_{s}", seg=8, ring=6, scale=(1.0, 0.45, 1.0)))

        lid_pts = [face_pt(ex - s * 0.14, 0.05, 0.002), face_pt(ex, 0.13, 0.007), face_pt(ex + s * 0.15, 0.08, 0.003)]
        parts.append(hair_strand(lid_pts, [0.0045, 0.0068, 0.0045], brow_m, name=f"H_Eyelid_{s}", bevel_res=1, res_u=4))

        tilt = 0.05 if mood == "serious" else (0.03 if mood == "confident" else -0.02)
        b_pts = [face_pt(ex - s * 0.15, 0.22 - tilt, 0.005), face_pt(ex + s * 0.02, 0.27, 0.007), face_pt(ex + s * 0.19, 0.24 + tilt * 0.5, 0.005)]
        parts.append(hair_strand(b_pts, [0.0082, 0.0095, 0.0050], brow_m, name=f"H_Brow_{s}", bevel_res=2, res_u=4))

    if mood in ("grin", "confident"):
        m_pts = [face_pt(-0.21, -0.37, 0.002), face_pt(-0.08, -0.43, 0.004), face_pt(+0.08, -0.43, 0.004), face_pt(+0.21, -0.35, 0.002)]
        parts.append(hair_strand(m_pts, [0.0038, 0.0085, 0.0085, 0.0038], lip_m, name="H_Mouth", bevel_res=2, res_u=5))
        if mood == "grin":
            t_pts = [face_pt(-0.11, -0.405, 0.0072), face_pt(0.0, -0.425, 0.0082), face_pt(+0.11, -0.400, 0.0072)]
            parts.append(hair_strand(t_pts, [0.0032, 0.0046, 0.0032], eye_w, name="H_Teeth", bevel_res=2, res_u=4))
    else:
        m_pts = [face_pt(-0.18, -0.41, 0.002), face_pt(0.0, -0.42, 0.004), face_pt(+0.20, -0.38, 0.002)]
        parts.append(hair_strand(m_pts, [0.0045, 0.0065, 0.0045], lip_m, name="H_Mouth", bevel_res=2, res_u=4))

    for o in parts:
        if o.name != "H_Neck":
            o["rigid_bone"] = "Head"
    return parts


# ----------------------------------------------------------------- Chaussures, Gants, Pantalons, Manches
def build_sneaker_pair(
    foot_centers_x=(-0.095, 0.095),
    ankle_y=-0.028,
    toe_y=0.205,
    heel_y=-0.102,
    sole_h=0.048,
    top_z=0.195,
    width_scale=1.0,
    upper_hex="#F2F0EC",
    accent_hex="#FF6A1A",
    sole_hex="#F4F2EE",
    dark_hex="#232736",
):
    m_up = make_cloth_mat(f"SneakerUp_{upper_hex}", upper_hex, rough=0.46, scale=3.8)
    m_acc = make_cloth_mat(f"SneakerAcc_{accent_hex}", accent_hex, rough=0.44, scale=4.0)
    m_sole = make_rubber_mat(f"SneakerSole_{sole_hex}", sole_hex, rough=0.58, scale=3.6)
    m_dark = make_rubber_mat(f"SneakerDark_{dark_hex}", dark_hex, rough=0.52, scale=4.0)

    parts = []
    mid_y = (toe_y + heel_y) * 0.5
    foot_len = toe_y - heel_y
    w_base = 0.064 * width_scale

    for fx in foot_centers_x:
        side = "L" if fx < 0 else "R"
        sole_rings = []
        for z, rx_f, ry_f in ((0.000, 0.94, 0.96), (0.015, 1.04, 1.02), (0.034, 1.03, 1.01), (sole_h, 0.96, 0.97)):
            ring = []
            for k in range(14):
                a = 2.0 * math.pi * k / 14
                ca, sa = math.cos(a), math.sin(a)
                w_local = w_base * (1.08 if sa > 0 else 0.92) * rx_f
                y_local = mid_y + sa * (foot_len * 0.5) * ry_f
                ring.append((fx + ca * w_local, y_local, z))
            sole_rings.append(ring)
        parts.append(loft_rings(sole_rings, name=f"Shoe_Sole_{side}", mat=m_sole))
        parts.append(make_bevel_box((w_base * 2.10, foot_len * 0.56, 0.016), (fx, heel_y + foot_len * 0.34, 0.025), m_acc, f"Shoe_Midsole_{side}", bevel=0.006))

        up_rings = []
        for z, rx_m, y_front, y_back in (
            (sole_h - 0.005, 0.95, toe_y - 0.006, heel_y + 0.006),
            (sole_h + 0.036, 0.94, toe_y - 0.020, heel_y + 0.008),
            (sole_h + 0.076, 0.88, ankle_y + 0.110, heel_y + 0.014),
            (top_z - 0.028, 0.84, ankle_y + 0.062, ankle_y - 0.065),
            (top_z, 0.86, ankle_y + 0.056, ankle_y - 0.062),
        ):
            cy_loc = (y_front + y_back) * 0.5
            ry_loc = (y_front - y_back) * 0.5
            up_rings.append([(fx + math.cos(a) * w_base * rx_m, cy_loc + math.sin(a) * ry_loc, z) for a in (2.0 * math.pi * k / 12 for k in range(12))])
        parts.append(loft_rings(up_rings, name=f"Shoe_Upper_{side}", mat=m_up))
        parts.append(make_ellipsoid(w_base * 0.95, (fx, heel_y + 0.042, sole_h + 0.048), m_acc, f"Shoe_Heel_{side}", seg=10, ring=6, scale=(1.0, 0.85, 1.15)))

        collar_pts = [(fx + math.cos(a) * w_base * 0.90, ankle_y - 0.004 + math.sin(a) * 0.062, top_z + 0.004) for a in (2.0 * math.pi * k / 12 for k in range(12))]
        collar_pts.append(collar_pts[0])
        parts.append(tube_along(collar_pts, [0.016] * len(collar_pts), seg=6, mat=m_acc, name=f"Shoe_Collar_{side}", cap_start=False, cap_end=False))
        parts.append(make_bevel_box((w_base * 1.05, 0.022, 0.075), (fx, ankle_y + 0.058, top_z - 0.005), m_dark, f"Shoe_Tongue_{side}", bevel=0.007, rot=(math.radians(-22), 0.0, 0.0)))
        for k in range(3):
            parts.append(make_bevel_box((w_base * 1.18, 0.014, 0.010), (fx, ankle_y + 0.070 + k * 0.028, top_z - 0.042 - k * 0.020), m_sole, f"Shoe_Lace_{side}_{k}", bevel=0.004, rot=(math.radians(-26), 0.0, 0.0)))

        for o in parts[-9:]:
            o["side_lock"] = side
            o["zone_hint"] = "foot"
    return parts


def build_rig_gloves(
    wrist_x_abs: float,
    hand_y: float,
    hand_z: float,
    scale_g: float = 1.06,
    leather_hex="#F2F0EC",
    armor_hex="#FF6A1A",
    cuff_hex="#232736",
):
    """Gros gants dodgeball stylisés Knockout City alignés sur hand_l (-X) et hand_r (+X)."""
    m_leath = make_cloth_mat(f"GlvLeath_{leather_hex}", leather_hex, rough=0.44, scale=4.0)
    m_arm = make_rubber_mat(f"GlvArm_{armor_hex}", armor_hex, rough=0.42, scale=4.0)
    m_cuff = make_cloth_mat(f"GlvCuff_{cuff_hex}", cuff_hex, rough=0.72, scale=4.5, ribbed=True)
    m_grip = make_rubber_mat(f"GlvGrip_{cuff_hex}", "#1B2030", rough=0.58, scale=4.8)

    parts = []
    for s in (-1, 1):
        side = "L" if s < 0 else "R"
        wx = s * wrist_x_abs
        cuff_rings = []
        for dx, rx_c, rz_c in ((-0.046 * scale_g, 0.049, 0.043), (-0.015 * scale_g, 0.054, 0.047), (+0.015 * scale_g, 0.047, 0.041)):
            cuff_rings.append([(wx + s * dx, hand_y + math.cos(a) * rx_c * scale_g, hand_z + math.sin(a) * rz_c * scale_g) for a in (2.0 * math.pi * k / 12 for k in range(12))])
        cuff = loft_rings(cuff_rings, name=f"Glove_Cuff_{side}", mat=m_cuff)
        cuff["side_lock"] = side
        cuff["zone_hint"] = "wrist"
        parts.append(cuff)

        palm_rings = []
        for dx, ry_p, rz_p in ((0.010, 0.046, 0.037), (0.055, 0.058, 0.041), (0.105, 0.060, 0.037), (0.145, 0.052, 0.027)):
            palm_rings.append([(wx + s * dx * scale_g, hand_y + math.cos(a) * ry_p * scale_g, hand_z + math.sin(a) * rz_p * scale_g) for a in (2.0 * math.pi * k / 12 for k in range(12))])
        palm = loft_rings(palm_rings, name=f"Glove_Palm_{side}", mat=m_leath)
        palm["side_lock"] = side
        palm["zone_hint"] = "hand"
        parts.append(palm)

        knuckle = make_bevel_box((0.062 * scale_g, 0.098 * scale_g, 0.016 * scale_g), (wx + s * 0.092 * scale_g, hand_y, hand_z + 0.020 * scale_g), m_arm, f"Glove_Knuckle_{side}", bevel=0.006)
        knuckle["side_lock"] = side
        knuckle["zone_hint"] = "hand"
        parts.append(knuckle)

        pad = make_bevel_box((0.058 * scale_g, 0.080 * scale_g, 0.014 * scale_g), (wx + s * 0.084 * scale_g, hand_y, hand_z - 0.020 * scale_g), m_grip, f"Glove_Grip_{side}", bevel=0.004)
        pad["side_lock"] = side
        pad["zone_hint"] = "hand"
        parts.append(pad)

        for fi, y_off in enumerate((-0.035, -0.012, +0.012, +0.035)):
            flen = (0.066 - abs(fi - 1.5) * 0.008) * scale_g
            f_pts = [
                (wx + s * 0.138 * scale_g, hand_y + y_off * scale_g, hand_z),
                (wx + s * (0.138 + flen * 0.55) * scale_g, hand_y + y_off * scale_g, hand_z - 0.010 * scale_g),
                (wx + s * (0.138 + flen) * scale_g, hand_y + y_off * scale_g, hand_z - 0.028 * scale_g),
            ]
            f_obj = tube_along(f_pts, [0.0155 * scale_g, 0.014 * scale_g, 0.0115 * scale_g], seg=8, mat=m_leath, name=f"Glove_F_{side}_{fi}", end_dome=True)
            f_obj["side_lock"] = side
            f_obj["zone_hint"] = "hand"
            parts.append(f_obj)

        th_pts = [
            (wx + s * 0.045 * scale_g, hand_y + 0.040 * scale_g, hand_z - 0.008 * scale_g),
            (wx + s * 0.086 * scale_g, hand_y + 0.074 * scale_g, hand_z - 0.018 * scale_g),
            (wx + s * 0.124 * scale_g, hand_y + 0.088 * scale_g, hand_z - 0.032 * scale_g),
        ]
        th = tube_along(th_pts, [0.019 * scale_g, 0.016 * scale_g, 0.0125 * scale_g], seg=8, mat=m_leath, name=f"Glove_Th_{side}", end_dome=True)
        th["side_lock"] = side
        th["zone_hint"] = "hand"
        parts.append(th)

    return parts


def build_pants_pair(
    hip_x=0.095,
    ankle_x=0.090,
    waist_z=0.98,
    crotch_z=0.79,
    ankle_z=0.17,
    thigh_rx=0.088,
    thigh_ry=0.098,
    calf_rx=0.072,
    calf_ry=0.080,
    hip_rx=0.170,
    hip_ry=0.126,
    pant_mat=None,
    stripe_mat=None,
    side_stripe=False,
    folds_depth=0.005,
    seed=1,
):
    parts = []
    pelvis_rings = []
    for z, cy, rx, ry in (
        (crotch_z - 0.02, -0.005, hip_rx * 0.96, hip_ry * 0.94),
        (crotch_z + 0.06, -0.005, hip_rx * 1.02, hip_ry * 1.02),
        (waist_z - 0.04, 0.002, hip_rx * 0.96, hip_ry * 0.96),
        (waist_z + 0.02, 0.008, hip_rx * 0.90, hip_ry * 0.92),
    ):
        pelvis_rings.append([(math.cos(a) * rx, cy + math.sin(a) * ry, z) for a in (2 * math.pi * k / 16 for k in range(16))])
    parts.append(loft_rings(pelvis_rings, name="Pants_Pelvis", mat=pant_mat))

    for s in (-1, 1):
        side = "L" if s < 0 else "R"
        pts = [
            (s * hip_x, -0.002, crotch_z + 0.06),
            (s * hip_x, 0.006, 0.72),
            (s * (hip_x + ankle_x) * 0.5, 0.002, 0.53),
            (s * ankle_x, -0.036, 0.34),
            (s * ankle_x, -0.026, ankle_z),
        ]
        radii = [
            (thigh_rx * 1.05, thigh_ry * 1.05),
            (thigh_rx, thigh_ry),
            (thigh_rx * 0.85, thigh_ry * 0.88),
            (calf_rx, calf_ry),
            (calf_rx * 0.78, calf_ry * 0.82),
        ]
        leg = tube_along(pts, radii, seg=12, mat=pant_mat, name=f"Pants_Leg_{side}")
        if folds_depth > 0:
            KS.sculpt_folds(leg, count=6, depth=folds_depth, twist=0.22, seed=seed + (0 if s < 0 else 5))
        leg["side_lock"] = side
        parts.append(leg)

        if side_stripe and stripe_mat:
            st_pts = [(p[0] + s * (r[0] * 0.96), p[1], p[2]) for p, r in zip(pts[1:], radii[1:])]
            st = tube_along(st_pts, [(0.008, 0.014)] * len(st_pts), seg=6, mat=stripe_mat, name=f"Pants_Stripe_{side}", end_dome=True)
            st["side_lock"] = side
            parts.append(st)
    return parts


def build_jacket_sleeves(
    shoulder_x=0.185,
    elbow_x=0.465,
    wrist_x=0.715,
    arm_y=-0.066,
    arm_z=1.441,
    r_sh=0.078,
    r_el=0.068,
    r_wr=0.055,
    sleeve_mat=None,
    cuff_mat=None,
    upper_mat=None,
    folds_depth=0.004,
    seed=2,
):
    """Manches raglan continues partant doucement de l'épaule (zéro marche pointue sur les épaules)."""
    parts = []
    for s in (-1, 1):
        side = "L" if s < 0 else "R"
        # Départ niché dans le haut du torse sous la pente d'épaule (zéro bosse au-dessus du yoke)
        pts = [
            (s * (shoulder_x - 0.060), arm_y + 0.016, arm_z - 0.026),
            (s * (shoulder_x + 0.018), arm_y + 0.006, arm_z - 0.010),
            (s * ((shoulder_x + elbow_x) * 0.5), arm_y, arm_z - 0.005),
            (s * elbow_x, arm_y - 0.005, arm_z - 0.005),
            (s * ((elbow_x + wrist_x) * 0.5), arm_y - 0.002, arm_z - 0.006),
            (s * wrist_x, arm_y + 0.002, arm_z - 0.005),
        ]
        radii = [
            (r_sh * 0.72, r_sh * 0.84),
            (r_sh * 0.88, r_sh * 0.94),
            (r_sh * 0.90, r_sh * 0.90),
            (r_el, r_el * 0.95),
            (r_el * 0.94, r_el * 0.90),
            (r_wr, r_wr * 0.92),
        ]
        sl = tube_along(pts, radii, seg=12, mat=sleeve_mat, name=f"Sleeve_{side}")
        if upper_mat and upper_mat is not sleeve_mat:
            sl.data.materials.append(upper_mat)
            x_cut = (shoulder_x + elbow_x) * 0.5 - 0.015
            for p in sl.data.polygons:
                if abs(p.center.x) < x_cut:
                    p.material_index = 1
        if folds_depth > 0:
            KS.sculpt_folds(sl, count=5, depth=folds_depth, twist=0.2, seed=seed + (0 if s < 0 else 7))
        sl["side_lock"] = side
        parts.append(sl)

        if cuff_mat:
            cuff = tube_along(
                [(s * (wrist_x - 0.036), arm_y + 0.002, arm_z - 0.005), (s * (wrist_x + 0.015), arm_y + 0.002, arm_z - 0.005)],
                [(r_wr * 1.04, r_wr * 0.96), (r_wr * 0.92, r_wr * 0.86)],
                seg=12, mat=cuff_mat, name=f"Sleeve_Cuff_{side}",
            )
            cuff["side_lock"] = side
            cuff["zone_hint"] = "wrist"
            parts.append(cuff)
    return parts


# ----------------------------------------------------------------- HÉROS 1 : RIKO (orange, UAL2)
def build_riko_meshes():
    """Riko : bomber streetwear orange vif #FF6A1A & ivoire #F2F0EC, cargo charbon #232736, sneakers, bandeau + mèches."""
    m_orange = make_cloth_mat("Riko_Orange", "#FF6A1A", rough=0.46, scale=3.2)
    m_ivory = make_cloth_mat("Riko_Ivory", "#F2F0EC", rough=0.48, scale=3.4)
    m_rib = make_cloth_mat("Riko_Rib", "#202434", rough=0.78, scale=4.5, ribbed=True)
    m_rib_stripe = make_cloth_mat("Riko_RibStripe", "#F2F0EC", rough=0.72, scale=4.5, ribbed=True)
    m_cargo = make_cloth_mat("Riko_Cargo", "#232736", rough=0.80, scale=3.8)
    m_strap = make_rubber_mat("Riko_Strap", "#151824", rough=0.52, scale=4.0)
    m_metal = KS.make_painterly_mat("Riko_Metal", "#CFD6E4", "#8D96AA", rough_a=0.24, rough_b=0.35, metallic=0.88)
    m_hair = make_hair_mat("Riko_Hair", "#1D1410", "#4A2D1F")

    parts = []
    # Bomber matelassé + épaulettes ivoire continues
    bomber_stations = [
        (0.955, 0.005, 0.168, 0.132),
        (1.010, 0.004, 0.192, 0.150),
        (1.065, 0.000, 0.178, 0.142),
        (1.125, -0.002, 0.205, 0.162),
        (1.185, -0.006, 0.194, 0.154),
        (1.255, -0.010, 0.222, 0.172),
        (1.325, -0.012, 0.212, 0.162),
        (1.375, -0.014, 0.216, 0.156),
    ]
    bomber = loft_rings([[(math.cos(a) * rx, cy + math.sin(a) * ry, z) for a in (2 * math.pi * k / 18 for k in range(18))] for z, cy, rx, ry in bomber_stations], name="Riko_Bomber", mat=m_orange)
    KS.sculpt_folds(bomber, count=8, depth=0.004, twist=0.14, seed=11)
    parts.append(bomber)

    yoke_rings = [
        [(math.cos(a) * rx, cy + math.sin(a) * ry, z) for a in (2 * math.pi * k / 16 for k in range(16))]
        for z, cy, rx, ry in (
            (1.348, -0.012, 0.224, 0.166),
            (1.410, -0.014, 0.216, 0.156),
            (1.462, -0.012, 0.158, 0.118),
            (1.490, -0.008, 0.076, 0.072),
        )
    ]
    parts.append(loft_rings(yoke_rings, name="Riko_Yoke", mat=m_ivory))

    riko_collar = loft_rings([
        [(math.cos(a) * 0.078, -0.008 + math.sin(a) * 0.074, 1.472) for a in (2 * math.pi * k / 14 for k in range(14))],
        [(math.cos(a) * 0.082, -0.008 + math.sin(a) * 0.078, 1.498) for a in (2 * math.pi * k / 14 for k in range(14))],
        [(math.cos(a) * 0.072, -0.006 + math.sin(a) * 0.068, 1.526) for a in (2 * math.pi * k / 14 for k in range(14))],
    ], name="Riko_Collar", mat=m_rib)
    riko_collar["zone_hint"] = "collar"
    parts.append(riko_collar)

    parts.append(loft_rings([
        [(math.cos(a) * 0.172, 0.006 + math.sin(a) * 0.136, 0.928) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.178, 0.006 + math.sin(a) * 0.140, 0.952) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.174, 0.005 + math.sin(a) * 0.136, 0.974) for a in (2 * math.pi * k / 16 for k in range(16))],
    ], name="Riko_Hem", mat=m_rib))
    parts.append(loft_rings([
        [(math.cos(a) * 0.179, 0.006 + math.sin(a) * 0.141, 0.946) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.179, 0.006 + math.sin(a) * 0.141, 0.955) for a in (2 * math.pi * k / 16 for k in range(16))],
    ], name="Riko_HemStripe", mat=m_rib_stripe))

    parts.extend(build_zipper_along_stations(
        bomber_stations + [(1.410, -0.014, 0.216, 0.156), (1.456, -0.012, 0.158, 0.118)],
        m_metal, "Riko_Zip",
    ))
    # Blason dorsal et badge poitrine sur disques uniques à shader brodé (0 Z-fighting, 0 auto-occlusion Cycles)
    m_back_riko = make_emblem_mat("Riko_BackEmblem", "#1B2030", [
        ("circle", 0.83, "#F2F4F8"),
        ("diamond", 0.62, "#F45D18"),
        ("diamond", 0.26, "#F2F4F8"),
    ])
    m_chest_riko = make_emblem_mat("Riko_ChestEmblem", "#F2F4F8", [
        ("diamond", 0.58, "#F45D18"),
    ])
    b_patch = project_patch_on_surface(bomber, (0.0, 1.23), Vector((0.0, 1.0, 0.0)), offset=0.006, radius=0.102, seg=24, mat=m_back_riko, name="Riko_BackPatch")
    c_badge = project_patch_on_surface(bomber, (-0.09, 1.29), Vector((0.0, -1.0, 0.0)), offset=0.006, radius=0.034, seg=16, mat=m_chest_riko, name="Riko_ChestBadge")
    for p_obj in (b_patch, c_badge):
        p_obj["weight_source"] = bomber
        parts.append(p_obj)

    parts.extend(build_jacket_sleeves(
        shoulder_x=0.192, elbow_x=0.465, wrist_x=0.715, arm_y=-0.066, arm_z=1.441,
        r_sh=0.080, r_el=0.070, r_wr=0.056, sleeve_mat=m_orange, cuff_mat=m_rib, upper_mat=m_ivory, folds_depth=0.004, seed=12,
    ))

    parts.extend(build_pants_pair(
        hip_x=0.095, ankle_x=0.090, waist_z=0.96, crotch_z=0.78, ankle_z=0.17,
        thigh_rx=0.088, thigh_ry=0.098, calf_rx=0.070, calf_ry=0.078,
        hip_rx=0.170, hip_ry=0.124, pant_mat=m_cargo, folds_depth=0.005, seed=15,
    ))
    for s in (-1, 1):
        side = "L" if s < 0 else "R"
        thigh_strap = loft_rings([
            [(s * 0.095 + math.cos(a) * 0.086, 0.004 + math.sin(a) * 0.095, 0.598) for a in (2 * math.pi * k / 14 for k in range(14))],
            [(s * 0.095 + math.cos(a) * 0.088, 0.004 + math.sin(a) * 0.097, 0.620) for a in (2 * math.pi * k / 14 for k in range(14))],
        ], name=f"Riko_ThighStrap_{side}", mat=m_strap)
        for o in (
            make_bevel_box((0.038, 0.108, 0.128), (s * 0.176, 0.010, 0.69), m_cargo, f"Riko_CargoPkt_{side}", bevel=0.010),
            make_bevel_box((0.042, 0.112, 0.032), (s * 0.178, 0.010, 0.74), m_strap, f"Riko_CargoFlap_{side}", bevel=0.006),
            thigh_strap,
            make_bevel_box((0.016, 0.030, 0.028), (s * 0.180, 0.020, 0.61), m_metal, f"Riko_StrapBkl_{side}", bevel=0.003),
        ):
            o["side_lock"] = side
            parts.append(o)

    parts.extend(build_sneaker_pair(
        foot_centers_x=(-0.092, 0.092), ankle_y=-0.030, toe_y=0.208, heel_y=-0.100,
        upper_hex="#F2F0EC", accent_hex="#FF6A1A", sole_hex="#F6F5F1", dark_hex="#232736",
    ))
    parts.extend(build_rig_gloves(
        wrist_x_abs=0.735, hand_y=-0.062, hand_z=1.436, scale_g=1.08,
        leather_hex="#F2F0EC", armor_hex="#FF6A1A", cuff_hex="#232736",
    ))

    hc = (0.0, 0.005, 1.705)
    parts.extend(build_stylized_head_and_face(
        center=hc, head_r=(0.110, 0.126, 0.140),
        skin_hex="#D89464", blush_hex="#DF6F5D",
        iris_outer="#BA4E0F", iris_inner="#F79B22",
        brow_hex="#1E1410", lip_hex="#763532", mood="grin",
    ))

    riko_cap = make_ellipsoid(1.0, (0.0, hc[1] - 0.018, hc[2] + 0.056), m_hair, "Riko_HairCap", seg=16, ring=10, scale=(0.108, 0.116, 0.090), rot=(math.radians(-14), 0.0, 0.0))
    riko_cap["rigid_bone"] = "Head"
    parts.append(riko_cap)

    hb_pts = [(math.cos(a) * 0.121, hc[1] + 0.003 + math.sin(a) * 0.139, hc[2] + 0.066 + math.sin(a) * -0.012) for a in (2 * math.pi * k / 18 for k in range(19))]
    hb = tube_along(hb_pts, [(0.014, 0.018)] * len(hb_pts), seg=6, mat=m_orange, name="Riko_Headband", cap_start=False, cap_end=False)
    hb["rigid_bone"] = "Head"
    parts.append(hb)

    locks_spec = [
        ([(0.0, -0.06, 1.80), (0.0, 0.02, 1.875), (0.0, 0.11, 1.89), (0.0, 0.18, 1.86)], [0.044, 0.052, 0.036, 0.011]),
        ([(-0.045, -0.06, 1.79), (-0.055, 0.02, 1.865), (-0.072, 0.11, 1.875), (-0.082, 0.17, 1.835)], [0.038, 0.045, 0.030, 0.010]),
        ([(0.045, -0.06, 1.79), (0.055, 0.02, 1.865), (0.072, 0.11, 1.875), (0.082, 0.17, 1.835)], [0.038, 0.045, 0.030, 0.010]),
        ([(-0.078, -0.03, 1.77), (-0.105, 0.03, 1.83), (-0.120, 0.10, 1.825)], [0.028, 0.030, 0.009]),
        ([(0.078, -0.03, 1.77), (0.105, 0.03, 1.83), (0.120, 0.10, 1.825)], [0.028, 0.030, 0.009]),
        ([(0.0, -0.07, 1.77), (0.0, -0.125, 1.73), (0.0, -0.135, 1.65)], [0.052, 0.054, 0.018]),
        ([(-0.065, -0.06, 1.76), (-0.105, -0.10, 1.71), (-0.115, -0.11, 1.64)], [0.036, 0.038, 0.014]),
        ([(0.065, -0.06, 1.76), (0.105, -0.10, 1.71), (0.115, -0.11, 1.64)], [0.036, 0.038, 0.014]),
        ([(-0.032, 0.05, 1.82), (-0.055, 0.12, 1.835), (-0.045, 0.18, 1.805)], [0.024, 0.026, 0.008]),
        ([(0.032, 0.05, 1.82), (0.055, 0.12, 1.835), (0.045, 0.18, 1.805)], [0.024, 0.026, 0.008]),
    ]
    for li, (pts, rads) in enumerate(locks_spec):
        st = hair_strand(pts, rads, m_hair, name=f"Riko_Hair_{li}", bevel_res=2, res_u=5)
        st["rigid_bone"] = "Head"
        parts.append(st)
    return parts


# ----------------------------------------------------------------- HÉROS 2 : BO (orange2, UAL2 costaud +7%)
def build_bo_meshes():
    """Bo : silhouette +7% plus trapue/costaude, hoodie oversize #E8561A + crème à capuche drappée & poche kangourou,
    jogger large bleu nuit avec genouillères, grosses sneakers rétro, peau brune chaude, casquette rétro inclinée."""
    m_coral = make_cloth_mat("Bo_Coral", "#E8561A", rough=0.78, scale=3.2)
    m_cream = make_cloth_mat("Bo_Cream", "#F1EAD8", rough=0.76, scale=3.4)
    m_rib = make_cloth_mat("Bo_Rib", "#1D243B", rough=0.82, scale=4.5, ribbed=True)
    m_pants = make_cloth_mat("Bo_Jogger", "#1D253D", rough=0.82, scale=3.6)
    m_pad = make_rubber_mat("Bo_KneePad", "#161B2C", rough=0.46, scale=4.0)
    m_metal = KS.make_painterly_mat("Bo_Metal", "#E8BA42", "#B58420", rough_a=0.25, rough_b=0.38, metallic=0.88)
    m_hair = make_hair_mat("Bo_Hair", "#18110D", "#2E2018")

    parts = []
    # Hoodie oversize trapu (+7-8% largeur torse/épaules/taille)
    hoodie_stations = [
        (0.925, 0.008, 0.186, 0.146),
        (0.985, 0.006, 0.208, 0.164),
        (1.065, 0.002, 0.218, 0.172),
        (1.155, -0.004, 0.224, 0.176),
        (1.255, -0.010, 0.236, 0.182),
        (1.345, -0.012, 0.232, 0.174),
        (1.415, -0.012, 0.214, 0.156),
        (1.465, -0.010, 0.158, 0.118),
    ]
    hoodie = loft_rings([[(math.cos(a) * rx, cy + math.sin(a) * ry, z) for a in (2 * math.pi * k / 18 for k in range(18))] for z, cy, rx, ry in hoodie_stations], name="Bo_Hoodie", mat=m_coral)
    KS.sculpt_folds(hoodie, count=7, depth=0.004, twist=0.18, seed=21)
    parts.append(hoodie)

    bo_collar = loft_rings([
        [(math.cos(a) * 0.094, -0.008 + math.sin(a) * 0.088, 1.452) for a in (2 * math.pi * k / 14 for k in range(14))],
        [(math.cos(a) * 0.090, -0.008 + math.sin(a) * 0.084, 1.478) for a in (2 * math.pi * k / 14 for k in range(14))],
        [(math.cos(a) * 0.076, -0.006 + math.sin(a) * 0.072, 1.498) for a in (2 * math.pi * k / 14 for k in range(14))],
    ], name="Bo_HoodieCollar", mat=m_coral)
    bo_collar["zone_hint"] = "collar"
    parts.append(bo_collar)

    # Empiècement crème poitrine/haut dos + ourlet côtelé
    band_rings = [
        [(math.cos(a) * 0.246, -0.010 + math.sin(a) * 0.191, 1.236) for a in (2 * math.pi * k / 18 for k in range(18))],
        [(math.cos(a) * 0.244, -0.012 + math.sin(a) * 0.186, 1.324) for a in (2 * math.pi * k / 18 for k in range(18))],
    ]
    parts.append(loft_rings(band_rings, name="Bo_ChestStripe", mat=m_cream))
    parts.append(loft_rings([
        [(math.cos(a) * 0.182, 0.008 + math.sin(a) * 0.144, 0.905) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.190, 0.008 + math.sin(a) * 0.150, 0.938) for a in (2 * math.pi * k / 16 for k in range(16))],
    ], name="Bo_Hem", mat=m_rib))

    # Poche kangourou 3D devant + cordons crème
    pouch = loft_rings([
        [(math.cos(a) * 0.120, 0.155 + math.sin(a) * 0.032, 0.960) for a in (2 * math.pi * k / 12 for k in range(12))],
        [(math.cos(a) * 0.135, 0.165 + math.sin(a) * 0.036, 1.035) for a in (2 * math.pi * k / 12 for k in range(12))],
        [(math.cos(a) * 0.105, 0.168 + math.sin(a) * 0.030, 1.088) for a in (2 * math.pi * k / 12 for k in range(12))],
    ], name="Bo_KangarooPouch", mat=m_cream)
    KS.sculpt_folds(pouch, count=4, depth=0.003, twist=0.1, seed=22)
    parts.append(pouch)

    for s in (-1, 1):
        cord = tube_along(
            [(s * 0.044, 0.125, 1.44), (s * 0.048, 0.174, 1.35), (s * 0.044, 0.180, 1.24)],
            [0.009, 0.008, 0.007], seg=6, mat=m_cream, name=f"Bo_Cord_{s}", end_dome=True,
        )
        parts.append(cord)
        aglet = make_bevel_box((0.012, 0.012, 0.022), (s * 0.044, 0.180, 1.225), m_metal, f"Bo_Aglet_{s}", bevel=0.003)
        parts.append(aglet)

    # Capuche drappée dans le dos (volume sculpté souple avec plis sur haut du dos/nuque)
    hood_pts = [(-0.155, -0.095, 1.445), (-0.085, -0.185, 1.485), (0.0, -0.215, 1.475), (0.085, -0.185, 1.485), (0.155, -0.095, 1.445)]
    hood_back = tube_along(hood_pts, [(0.055, 0.048), (0.082, 0.068), (0.092, 0.075), (0.082, 0.068), (0.055, 0.048)], seg=12, mat=m_coral, name="Bo_DrapedHood", end_dome=True)
    KS.sculpt_folds(hood_back, count=6, depth=0.006, twist=0.2, seed=23)
    parts.append(hood_back)

    # Manches larges crème + poignets bleu nuit
    parts.extend(build_jacket_sleeves(
        shoulder_x=0.195, elbow_x=0.465, wrist_x=0.715, arm_y=-0.066, arm_z=1.441,
        r_sh=0.092, r_el=0.080, r_wr=0.062, sleeve_mat=m_cream, cuff_mat=m_rib, folds_depth=0.006, seed=24,
    ))

    # Jogger large bleu nuit (+8% cuisses) avec bande crème et genouillères 3D
    parts.extend(build_pants_pair(
        hip_x=0.098, ankle_x=0.090, waist_z=0.94, crotch_z=0.77, ankle_z=0.17,
        thigh_rx=0.096, thigh_ry=0.106, calf_rx=0.078, calf_ry=0.084,
        hip_rx=0.184, hip_ry=0.136, pant_mat=m_pants, stripe_mat=m_cream, side_stripe=True, folds_depth=0.006, seed=25,
    ))
    for s in (-1, 1):
        side = "L" if s < 0 else "R"
        kp = make_ellipsoid(0.072, (s * 0.095, 0.076, 0.53), m_pad, f"Bo_KneePad_{side}", seg=12, ring=8, scale=(1.05, 0.52, 1.18))
        kp["side_lock"] = side
        parts.append(kp)
        kstrap = loft_rings([
            [(s * 0.094 + math.cos(a) * 0.085, 0.002 + math.sin(a) * 0.096, 0.518) for a in (2 * math.pi * k / 14 for k in range(14))],
            [(s * 0.094 + math.cos(a) * 0.085, 0.002 + math.sin(a) * 0.096, 0.542) for a in (2 * math.pi * k / 14 for k in range(14))],
        ], name=f"Bo_KneeStrap_{side}", mat=m_rib)
        kstrap["side_lock"] = side
        parts.append(kstrap)

    # Grosses sneakers rétro + gros gants
    parts.extend(build_sneaker_pair(
        foot_centers_x=(-0.092, 0.092), ankle_y=-0.030, toe_y=0.214, heel_y=-0.104,
        sole_h=0.052, width_scale=1.10, upper_hex="#F1EAD8", accent_hex="#E8561A", sole_hex="#F6F2E8", dark_hex="#1D253D",
    ))
    parts.extend(build_rig_gloves(
        wrist_x_abs=0.735, hand_y=-0.062, hand_z=1.436, scale_g=1.12,
        leather_hex="#F1EAD8", armor_hex="#E8561A", cuff_hex="#1D253D",
    ))

    # Visage costaud expressif + peau brune chaude + cheveux courts + casquette rétro inclinée
    hc = (0.0, 0.005, 1.705)
    parts.extend(build_stylized_head_and_face(
        center=hc, head_r=(0.114, 0.128, 0.140),
        skin_hex="#7D4A31", blush_hex="#9E4B3B",
        iris_outer="#361E10", iris_inner="#9C5624",
        brow_hex="#150E0A", lip_hex="#542824", jaw_taper=0.14, cheek_boost=0.08, mood="serious",
    ))

    # Cheveux courts sous l'arrière/tempes de la casquette (zéro trou sur la nuque)
    back_hair = make_ellipsoid(1.0, (0.0, -0.020, 1.720), m_hair, "Bo_BackHair", seg=14, ring=8, scale=(0.114, 0.120, 0.092))
    back_hair["rigid_bone"] = "Head"
    parts.append(back_hair)
    for s in (-1, 1):
        c_pts = [(s * 0.096, 0.02, 1.735), (s * 0.115, 0.04, 1.715), (s * 0.105, 0.05, 1.685)]
        st = hair_strand(c_pts, [0.022, 0.024, 0.014], m_hair, name=f"Bo_SideHair_{s}", bevel_res=2, res_u=4)
        st["rigid_bone"] = "Head"
        parts.append(st)

    # Casquette rétro inclinée (calotte + visière + patch frontal + bouton pivotés solidairement)
    cap_pivot = Vector((0.0, 0.004, 1.752))
    cap_tilt = Euler((math.radians(10), math.radians(6), math.radians(-8)), "XYZ")

    bpy.ops.mesh.primitive_uv_sphere_add(segments=20, ring_count=12, radius=1.0, location=(0.0, 0.0, 0.0))
    cap = bpy.context.active_object
    bm = bmesh.new()
    bm.from_mesh(cap.data)
    for v in bm.verts:
        v.co.x *= 0.122
        v.co.y *= 0.138
        v.co.z *= 0.108
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.005], context="VERTS")
    for v in bm.verts:
        v.co = cap_pivot + (cap_tilt.to_matrix() @ v.co)
    bm.to_mesh(cap.data)
    bm.free()
    cap.data.materials.append(m_coral)
    for p in cap.data.polygons:
        p.use_smooth = True
    cap.name = "Bo_CapCrown"
    cap["rigid_bone"] = "Head"
    parts.append(cap)

    brim_loc = cap_pivot + (cap_tilt.to_matrix() @ Vector((0.0, 0.135, 0.004)))
    brim = make_bevel_box((0.180, 0.115, 0.014), tuple(brim_loc), m_rib, "Bo_CapBrim", bevel=0.006, rot=tuple(cap_tilt))
    brim["rigid_bone"] = "Head"
    parts.append(brim)

    btn_loc = cap_pivot + (cap_tilt.to_matrix() @ Vector((0.0, 0.0, 0.108)))
    btn = make_ellipsoid(0.015, tuple(btn_loc), m_cream, "Bo_CapBtn", seg=10, ring=6)
    btn["rigid_bone"] = "Head"
    parts.append(btn)

    front_patch = project_patch_on_surface(
        cap, (0.01, 1.795), (cap_tilt.to_matrix() @ Vector((0.0, -1.0, 0.0))).normalized(),
        offset=0.006, radius=0.025, seg=14, mat=m_cream, name="Bo_CapPatch",
    )
    front_patch["rigid_bone"] = "Head"
    parts.append(front_patch)
    return parts


# ----------------------------------------------------------------- HÉROS 3 : NOVA (bleu, Mannequin_F)
def build_nova_meshes():
    """Nova : base Mannequin_F (épaules plus fines, main à +-0.6455), coupe-vent/varsity cintré #35A8FF & blanc nacré
    à col relevé, empiècements d'épaule et losange blanc au dos, legging sombre + genouillères + sacoche ceinture,
    baskets profilées blanc/cyan, queue de cheval dynamique curve_tube + lunettes visière sport sur le front."""
    m_blue = make_cloth_mat("Nova_Blue", "#35A8FF", rough=0.44, scale=3.2)
    m_pearl = make_cloth_mat("Nova_Pearl", "#F3F5FA", rough=0.42, scale=3.4)
    m_rib = make_cloth_mat("Nova_Rib", "#1A233A", rough=0.74, scale=4.5, ribbed=True)
    m_leg = make_cloth_mat("Nova_Legging", "#1C2235", rough=0.68, scale=4.0)
    m_cyan = make_cloth_mat("Nova_Cyan", "#6FE0FF", rough=0.38, scale=4.2)
    m_pad = make_rubber_mat("Nova_Pad", "#222A42", rough=0.46, scale=4.0)
    m_bag = make_rubber_mat("Nova_Bag", "#171D2E", rough=0.52, scale=4.5)
    m_visor = KS.make_painterly_mat("Nova_Visor", "#14223B", "#2F80C8", rough_a=0.10, rough_b=0.16, metallic=0.25)
    m_metal = KS.make_painterly_mat("Nova_Metal", "#DCE3F0", "#95A2BA", rough_a=0.22, rough_b=0.34, metallic=0.88)
    m_hair = make_hair_mat("Nova_Hair", "#344163", "#D8E0F5")

    parts = []
    # Coupe-vent varsity cintré (silhouette Mannequin_F : chest y=+0.025, waist cintrée, hanches galbées)
    jacket_stations = [
        (0.955, 0.010, 0.162, 0.122),
        (1.030, 0.014, 0.146, 0.114),
        (1.115, 0.018, 0.144, 0.114),
        (1.205, 0.022, 0.162, 0.130),
        (1.295, 0.024, 0.172, 0.138),
        (1.375, 0.018, 0.160, 0.124),
    ]
    jacket = loft_rings([[(math.cos(a) * rx, cy + math.sin(a) * ry, z) for a in (2 * math.pi * k / 18 for k in range(18))] for z, cy, rx, ry in jacket_stations], name="Nova_Varsity", mat=m_blue)
    KS.sculpt_folds(jacket, count=7, depth=0.003, twist=0.12, seed=31)
    parts.append(jacket)

    # Empiècements d'épaule blanc nacré + col relevé stylé
    yoke = loft_rings([
        [(math.cos(a) * 0.176, 0.018 + math.sin(a) * 0.140, 1.346) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.166, 0.016 + math.sin(a) * 0.126, 1.425) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.125, 0.012 + math.sin(a) * 0.098, 1.468) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.072, 0.008 + math.sin(a) * 0.068, 1.490) for a in (2 * math.pi * k / 16 for k in range(16))],
    ], name="Nova_ShoulderYoke", mat=m_pearl)
    parts.append(yoke)

    # Col relevé sport bleu électrique bordé blanc
    nova_collar = loft_rings([
        [(math.cos(a) * 0.076, 0.008 + math.sin(a) * 0.072, 1.472) for a in (2 * math.pi * k / 14 for k in range(14))],
        [(math.cos(a) * 0.088, 0.005 + math.sin(a) * 0.084, 1.525) for a in (2 * math.pi * k / 14 for k in range(14))],
        [(math.cos(a) * 0.092, 0.002 + math.sin(a) * 0.088, 1.562) for a in (2 * math.pi * k / 14 for k in range(14))],
    ], name="Nova_HighCollar", mat=m_blue)
    nova_collar["zone_hint"] = "collar"
    parts.append(nova_collar)

    parts.append(loft_rings([
        [(math.cos(a) * 0.166, 0.010 + math.sin(a) * 0.126, 0.935) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.165, 0.010 + math.sin(a) * 0.125, 0.968) for a in (2 * math.pi * k / 16 for k in range(16))],
    ], name="Nova_Hem", mat=m_rib))

    parts.extend(build_zipper_along_stations(
        jacket_stations + [(1.425, 0.016, 0.166, 0.126), (1.464, 0.012, 0.125, 0.098)],
        m_metal, "Nova_Zip",
    ))
    # Losange dorsal unique à shader brodé nacré + bordure bleu vif + cœur cyan (0 Z-fighting)
    m_back_nova = make_emblem_mat("Nova_BackEmblem", "#EEF3FA", [
        ("diamond", 0.78, "#1E8BFF"),
        ("diamond", 0.52, "#37E8FF"),
    ])
    nd1 = project_patch_on_surface(jacket, (0.0, 1.24), Vector((0.0, 1.0, 0.0)), offset=0.006, radius=0.094, diamond=True, mat=m_back_nova, name="Nova_BackDiamond")
    nd1["weight_source"] = jacket
    parts.append(nd1)

    # Manches varsity alignées sur Mannequin_F (clavicle -> upperarm -0.1515 -> elbow -0.3729 -> wrist -0.6455)
    parts.extend(build_jacket_sleeves(
        shoulder_x=0.155, elbow_x=0.373, wrist_x=0.625, arm_y=-0.064, arm_z=1.443,
        r_sh=0.068, r_el=0.058, r_wr=0.048, sleeve_mat=m_blue, cuff_mat=m_rib, upper_mat=m_pearl, folds_depth=0.003, seed=32,
    ))

    # Legging athlétique sombre avec bandes cyan + genouillères + sacoche ceinture
    parts.extend(build_pants_pair(
        hip_x=0.096, ankle_x=0.088, waist_z=0.95, crotch_z=0.79, ankle_z=0.16,
        thigh_rx=0.082, thigh_ry=0.090, calf_rx=0.060, calf_ry=0.066,
        hip_rx=0.178, hip_ry=0.120, pant_mat=m_leg, stripe_mat=m_cyan, side_stripe=True, folds_depth=0.002, seed=33,
    ))
    for s in (-1, 1):
        side = "L" if s < 0 else "R"
        kp = make_ellipsoid(0.060, (s * 0.092, 0.058, 0.53), m_pad, f"Nova_KneePad_{side}", seg=12, ring=8, scale=(1.0, 0.50, 1.16))
        kp["side_lock"] = side
        parts.append(kp)

    # Sacoche ceinture sur le côté avant droit de la taille
    belt_pts = [(math.cos(a) * 0.172, 0.008 + math.sin(a) * 0.128, 0.945) for a in (2 * math.pi * k / 18 for k in range(19))]
    parts.append(tube_along(belt_pts, [(0.011, 0.015)] * len(belt_pts), seg=6, mat=m_bag, name="Nova_BeltStrap", cap_start=False, cap_end=False))
    parts.append(make_bevel_box((0.145, 0.055, 0.072), (0.075, 0.132, 0.935), m_bag, "Nova_BeltBag", bevel=0.012, rot=(0.0, 0.0, math.radians(-22))))
    parts.append(make_bevel_box((0.050, 0.022, 0.026), (0.082, 0.158, 0.942), m_cyan, "Nova_BagTrim", bevel=0.004, rot=(0.0, 0.0, math.radians(-22))))

    # Baskets profilées blanc/cyan + gros gants alignés sur hand_l/r (-+0.6455)
    parts.extend(build_sneaker_pair(
        foot_centers_x=(-0.090, 0.090), ankle_y=-0.032, toe_y=0.190, heel_y=-0.098,
        sole_h=0.042, top_z=0.180, width_scale=0.94, upper_hex="#F3F5FA", accent_hex="#35A8FF", sole_hex="#F6F8FC", dark_hex="#1C2235",
    ))
    parts.extend(build_rig_gloves(
        wrist_x_abs=0.645, hand_y=-0.062, hand_z=1.436, scale_g=0.98,
        leather_hex="#F3F5FA", armor_hex="#35A8FF", cuff_hex="#1C2235",
    ))

    # Tête féminine expressive + lunettes visière sport sur le front + queue de cheval curve_tube
    hc = (0.0, 0.018, 1.698)
    parts.extend(build_stylized_head_and_face(
        center=hc, head_r=(0.098, 0.115, 0.130),
        skin_hex="#EEBC9A", blush_hex="#EA7A72",
        iris_outer="#1563C2", iris_inner="#66D6FF",
        brow_hex="#2B3759", lip_hex="#B54C56", jaw_taper=0.28, cheek_boost=0.07, mood="confident",
    ))

    # Lunettes visière sport sur le front + sangle
    v_strap = [(math.cos(a) * 0.104, hc[1] + 0.004 + math.sin(a) * 0.118, hc[2] + 0.065) for a in (2 * math.pi * k / 18 for k in range(19))]
    vs_obj = tube_along(v_strap, [(0.010, 0.014)] * len(v_strap), seg=6, mat=m_cyan, name="Nova_VisorStrap", cap_start=False, cap_end=False)
    vs_obj["rigid_bone"] = "Head"
    parts.append(vs_obj)

    v_lens = make_bevel_box((0.175, 0.048, 0.046), (0.0, hc[1] + 0.108, hc[2] + 0.068), m_visor, "Nova_VisorLens", bevel=0.014, rot=(math.radians(-16), 0.0, 0.0))
    v_lens["rigid_bone"] = "Head"
    parts.append(v_lens)

    # Calotte de cheveux lisses + frange latérale + queue de cheval dynamique (mèches curve_tube)
    cap_hair = make_ellipsoid(1.0, (0.0, hc[1] - 0.012, hc[2] + 0.020), m_hair, "Nova_HairCap", seg=16, ring=10, scale=(0.103, 0.118, 0.125))
    cap_hair["rigid_bone"] = "Head"
    parts.append(cap_hair)

    # Mèches frontales + longue queue de cheval jaillissant haut à l'arrière (loin du col)
    nova_locks = [
        # Frange balayée
        ([(-0.02, 0.06, 1.80), (-0.07, 0.10, 1.77), (-0.10, 0.08, 1.69)], [0.026, 0.028, 0.010]),
        ([(0.02, 0.06, 1.80), (0.08, 0.10, 1.77), (0.10, 0.07, 1.69)], [0.026, 0.028, 0.010]),
        # Queue de cheval dynamique (6 mèches torsadées arc-en-vol)
        ([(0.0, -0.095, 1.76), (0.0, -0.185, 1.80), (0.0, -0.265, 1.72), (0.0, -0.310, 1.60)], [0.040, 0.048, 0.036, 0.012]),
        ([(-0.02, -0.095, 1.75), (-0.060, -0.180, 1.78), (-0.085, -0.255, 1.70), (-0.080, -0.295, 1.59)], [0.032, 0.038, 0.028, 0.010]),
        ([(0.02, -0.095, 1.75), (0.060, -0.180, 1.78), (0.085, -0.255, 1.70), (0.080, -0.295, 1.59)], [0.032, 0.038, 0.028, 0.010]),
        ([(0.0, -0.095, 1.74), (-0.038, -0.175, 1.74), (-0.055, -0.235, 1.66), (-0.048, -0.265, 1.57)], [0.028, 0.032, 0.024, 0.008]),
        ([(0.0, -0.095, 1.74), (0.038, -0.175, 1.74), (0.055, -0.235, 1.66), (0.048, -0.265, 1.57)], [0.028, 0.032, 0.024, 0.008]),
        ([(0.0, -0.090, 1.77), (0.0, -0.175, 1.84), (0.0, -0.260, 1.80), (0.0, -0.315, 1.69)], [0.026, 0.030, 0.022, 0.008]),
    ]
    for li, (pts, rads) in enumerate(nova_locks):
        st = hair_strand(pts, rads, m_hair, name=f"Nova_Hair_{li}", bevel_res=2, res_u=5)
        st["rigid_bone"] = "Head"
        parts.append(st)
    # Élastique cyan à la base de la queue de cheval
    tie = make_ellipsoid(0.036, (0.0, -0.105, 1.758), m_cyan, "Nova_HairTie", seg=10, ring=6, scale=(1.0, 0.65, 1.0), rot=(math.radians(25), 0.0, 0.0))
    tie["rigid_bone"] = "Head"
    parts.append(tie)
    return parts


# ----------------------------------------------------------------- HÉROS 4 : KAI (bleu2, UAL2)
def build_kai_meshes():
    """Kai : doudoune sans manches matelassée bleu-cobalt #2896F0 sur maillot raglan crème à manches retroussées,
    pantalon track sombre à bandes cyan latérales, hautes baskets blanc/cyan, casque audio rétro autour du cou,
    coiffure bouclée/locks organiques, gros gants."""
    m_cobalt = make_cloth_mat("Kai_Cobalt", "#2896F0", rough=0.42, scale=3.2)
    m_cream = make_cloth_mat("Kai_Cream", "#EFECE3", rough=0.76, scale=3.6)
    m_cyan = make_cloth_mat("Kai_Cyan", "#52D0FF", rough=0.40, scale=4.0)
    m_pants = make_cloth_mat("Kai_Track", "#1B2134", rough=0.74, scale=3.8)
    m_skin = make_skin_mat("Kai_Skin", "#C88E65", "#C96350", head_center=(0.0, 0.005, 1.705))
    m_pad = make_rubber_mat("Kai_HeadphonePad", "#1D2233", rough=0.44, scale=4.5)
    m_metal = KS.make_painterly_mat("Kai_Metal", "#D4DCEB", "#8D98B0", rough_a=0.22, rough_b=0.34, metallic=0.88)
    m_hair = make_hair_mat("Kai_Hair", "#201712", "#4F3323")

    parts = []
    # Maillot raglan dessous (buste crème base qui sort sous la doudoune + col)
    tee = loft_rings([
        [(math.cos(a) * 0.168, 0.006 + math.sin(a) * 0.130, 0.925) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.168, 0.004 + math.sin(a) * 0.130, 1.010) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.168, -0.010 + math.sin(a) * 0.128, 1.340) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.156, -0.012 + math.sin(a) * 0.116, 1.408) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.132, -0.010 + math.sin(a) * 0.100, 1.460) for a in (2 * math.pi * k / 16 for k in range(16))],
        [(math.cos(a) * 0.072, -0.008 + math.sin(a) * 0.068, 1.490) for a in (2 * math.pi * k / 16 for k in range(16))],
    ], name="Kai_RaglanBase", mat=m_cream)
    parts.append(tee)

    # Doudoune sans manches matelassée (4 boudins bien marqués + col montant bleu-cobalt)
    puffer_stations = [
        (0.985, 0.004, 0.182, 0.142),
        (1.035, 0.002, 0.212, 0.168),
        (1.085, 0.000, 0.188, 0.150),
        (1.135, -0.004, 0.218, 0.174),
        (1.185, -0.006, 0.194, 0.156),
        (1.240, -0.010, 0.226, 0.178),
        (1.295, -0.012, 0.200, 0.158),
        (1.350, -0.014, 0.222, 0.170),
        (1.405, -0.014, 0.200, 0.156),
        (1.455, -0.012, 0.160, 0.124),
    ]
    puffer = loft_rings([[(math.cos(a) * rx, cy + math.sin(a) * ry, z) for a in (2 * math.pi * k / 18 for k in range(18))] for z, cy, rx, ry in puffer_stations], name="Kai_PufferVest", mat=m_cobalt)
    parts.append(puffer)
    # Col doudoune + zip frontal
    kai_collar = loft_rings([
        [(math.cos(a) * 0.088, -0.008 + math.sin(a) * 0.084, 1.455) for a in (2 * math.pi * k / 14 for k in range(14))],
        [(math.cos(a) * 0.098, -0.008 + math.sin(a) * 0.094, 1.508) for a in (2 * math.pi * k / 14 for k in range(14))],
        [(math.cos(a) * 0.090, -0.006 + math.sin(a) * 0.086, 1.536) for a in (2 * math.pi * k / 14 for k in range(14))],
    ], name="Kai_VestCollar", mat=m_cobalt)
    kai_collar["zone_hint"] = "collar"
    parts.append(kai_collar)
    parts.extend(build_zipper_along_stations(puffer_stations, m_cyan, "Kai_VestZip", z_max=1.415))

    # Manches raglan crème/cobalt retroussées + avant-bras peau bronze vers gants
    for s in (-1, 1):
        side = "L" if s < 0 else "R"
        # Haut manche cobalt raglan -> coude crème -> revers retroussé
        sl_up = tube_along(
            [(s * 0.135, -0.048, 1.416), (s * 0.215, -0.060, 1.430), (s * 0.340, -0.066, 1.436)],
            [(0.056, 0.066), (0.070, 0.072), (0.066, 0.065)], seg=12, mat=m_cobalt, name=f"Kai_SleeveUp_{side}",
        )
        sl_mid = tube_along(
            [(s * 0.330, -0.066, 1.438), (s * 0.465, -0.070, 1.436), (s * 0.575, -0.067, 1.435)],
            [(0.069, 0.066), (0.062, 0.060), (0.060, 0.058)], seg=12, mat=m_cream, name=f"Kai_SleeveMid_{side}",
        )
        KS.sculpt_folds(sl_mid, count=5, depth=0.004, twist=0.2, seed=41 + (0 if s < 0 else 5))
        # Revers retroussé épais
        roll_cuff = tube_along(
            [(s * 0.558, -0.067, 1.435), (s * 0.592, -0.067, 1.435)],
            [(0.066, 0.064), (0.068, 0.066)], seg=12, mat=m_cream, name=f"Kai_RolledCuff_{side}",
        )
        # Avant-bras nu (entre manche retroussée et manchette de gant)
        forearm_skin = tube_along(
            [(s * 0.565, -0.067, 1.435), (s * 0.650, -0.065, 1.435), (s * 0.720, -0.063, 1.435)],
            [(0.048, 0.046), (0.045, 0.043), (0.039, 0.037)], seg=10, mat=m_skin, name=f"Kai_ForearmSkin_{side}",
        )
        for o in (sl_up, sl_mid, roll_cuff, forearm_skin):
            o["side_lock"] = side
            parts.append(o)

    # Pantalon track sombre à bandes cyan latérales + hautes baskets blanc/cyan + gros gants
    parts.extend(build_pants_pair(
        hip_x=0.095, ankle_x=0.090, waist_z=0.95, crotch_z=0.78, ankle_z=0.17,
        thigh_rx=0.084, thigh_ry=0.094, calf_rx=0.066, calf_ry=0.074,
        hip_rx=0.168, hip_ry=0.122, pant_mat=m_pants, stripe_mat=m_cyan, side_stripe=True, folds_depth=0.004, seed=43,
    ))
    parts.extend(build_sneaker_pair(
        foot_centers_x=(-0.092, 0.092), ankle_y=-0.030, toe_y=0.206, heel_y=-0.100,
        upper_hex="#F4F6FA", accent_hex="#2896F0", sole_hex="#F7F8FC", dark_hex="#1B2134",
    ))
    parts.extend(build_rig_gloves(
        wrist_x_abs=0.735, hand_y=-0.062, hand_z=1.436, scale_g=1.06,
        leather_hex="#F4F6FA", armor_hex="#2896F0", cuff_hex="#1B2134",
    ))

    # Casque audio rétro autour du cou (arceau derrière la nuque + écouteurs sur clavicules)
    hp_pts = [(-0.115, 0.078, 1.445), (-0.128, 0.005, 1.472), (0.0, -0.118, 1.488), (0.128, 0.005, 1.472), (0.115, 0.078, 1.445)]
    hp_arc = tube_along(hp_pts, [0.015] * len(hp_pts), seg=8, mat=m_metal, name="Kai_HeadphoneArc", end_dome=True)
    hp_arc["rigid_bone"] = "spine_03"
    parts.append(hp_arc)
    for s in (-1, 1):
        cup = make_ellipsoid(0.048, (s * 0.115, 0.092, 1.430), m_pad, f"Kai_HeadphoneCup_{s}", seg=12, ring=8, scale=(0.68, 0.92, 1.08), rot=(math.radians(15), 0.0, math.radians(-s * 20)))
        cup["rigid_bone"] = "spine_03"
        ring = make_ellipsoid(0.034, (s * 0.126, 0.096, 1.430), m_cyan, f"Kai_HeadphoneRing_{s}", seg=10, ring=6, scale=(0.35, 0.88, 0.96), rot=(math.radians(15), 0.0, math.radians(-s * 20)))
        ring["rigid_bone"] = "spine_03"
        parts.extend([cup, ring])

    # Tête + sourire + coiffure bouclée/locks organiques curve_tube
    hc = (0.0, 0.005, 1.705)
    parts.extend(build_stylized_head_and_face(
        center=hc, head_r=(0.108, 0.124, 0.138),
        skin_hex="#C88E65", blush_hex="#C96350",
        iris_outer="#1D4A8A", iris_inner="#5BC0F8",
        brow_hex="#1E140E", lip_hex="#6E332E", mood="grin",
    ))

    kai_cap = make_ellipsoid(1.0, (0.0, hc[1] - 0.018, hc[2] + 0.058), m_hair, "Kai_HairCap", seg=16, ring=10, scale=(0.105, 0.112, 0.086), rot=(math.radians(-16), 0.0, 0.0))
    kai_cap["rigid_bone"] = "Head"
    parts.append(kai_cap)

    # Locks/boucles organiques dynamiques en couronne abondante
    kai_locks = [
        # Couronne frontale et dessus de crâne
        ([(0.0, 0.02, 1.832), (0.0, 0.095, 1.868), (0.01, 0.152, 1.832)], [0.028, 0.032, 0.013]),
        ([(-0.045, 0.01, 1.825), (-0.068, 0.085, 1.858), (-0.080, 0.135, 1.805)], [0.026, 0.030, 0.013]),
        ([(0.045, 0.01, 1.825), (0.068, 0.085, 1.858), (0.080, 0.135, 1.805)], [0.026, 0.030, 0.013]),
        ([(-0.075, -0.02, 1.78), (-0.115, 0.03, 1.80), (-0.125, 0.07, 1.73)], [0.026, 0.028, 0.013]),
        ([(0.075, -0.02, 1.78), (0.115, 0.03, 1.80), (0.125, 0.07, 1.73)], [0.026, 0.028, 0.013]),
        # Arrière et sommets bouclés
        ([(0.0, -0.04, 1.83), (0.0, -0.10, 1.86), (0.0, -0.15, 1.79)], [0.030, 0.034, 0.015]),
        ([(-0.05, -0.04, 1.82), (-0.09, -0.09, 1.84), (-0.11, -0.13, 1.76)], [0.028, 0.032, 0.014]),
        ([(0.05, -0.04, 1.82), (0.09, -0.09, 1.84), (0.11, -0.13, 1.76)], [0.028, 0.032, 0.014]),
        ([(-0.08, -0.05, 1.76), (-0.125, -0.07, 1.73), (-0.13, -0.09, 1.66)], [0.026, 0.028, 0.013]),
        ([(0.08, -0.05, 1.76), (0.125, -0.07, 1.73), (0.13, -0.09, 1.66)], [0.026, 0.028, 0.013]),
        ([(-0.04, -0.08, 1.75), (-0.06, -0.135, 1.71), (-0.065, -0.145, 1.64)], [0.028, 0.030, 0.014]),
        ([(0.04, -0.08, 1.75), (0.06, -0.135, 1.71), (0.065, -0.145, 1.64)], [0.028, 0.030, 0.014]),
        ([(0.0, -0.085, 1.75), (0.0, -0.145, 1.71), (0.0, -0.150, 1.64)], [0.030, 0.032, 0.015]),
        ([(-0.02, 0.03, 1.84), (-0.03, -0.01, 1.89), (-0.02, -0.06, 1.87)], [0.028, 0.032, 0.018]),
        ([(0.02, 0.03, 1.84), (0.03, -0.01, 1.89), (0.02, -0.06, 1.87)], [0.028, 0.032, 0.018]),
    ]
    for li, (pts, rads) in enumerate(kai_locks):
        st = hair_strand(pts, rads, m_hair, name=f"Kai_Lock_{li}", bevel_res=2, res_u=5)
        st["rigid_bone"] = "Head"
        parts.append(st)
    return parts


# ----------------------------------------------------------------- Animations UE améliorées (13+1)
def _fcurve_lists(act):
    if hasattr(act, "layers") and act.layers:
        for layer in act.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    yield bag.fcurves
    elif hasattr(act, "fcurves"):
        yield act.fcurves


def _rigify_to_ue(name: str):
    fixed = {
        "DEF-hips": "pelvis", "DEF-spine.001": "spine_01", "DEF-spine.002": "spine_02",
        "DEF-spine.003": "spine_03", "DEF-neck": "neck_01", "DEF-head": "Head", "root": "root",
    }
    if name in fixed:
        return fixed[name]
    m = re.match(r"DEF-(shoulder|upper_arm|forearm|hand|thigh|shin|foot|toe)\.([LR])$", name)
    if m:
        part = {
            "shoulder": "clavicle", "upper_arm": "upperarm", "forearm": "lowerarm", "hand": "hand",
            "thigh": "thigh", "shin": "calf", "foot": "foot", "toe": "ball",
        }[m.group(1)]
        return f"{part}_{m.group(2).lower()}"
    m = re.match(r"DEF-(?:f_)?(index|middle|pinky|ring|thumb)\.0(\d)\.([LR])$", name)
    if m:
        return f"{m.group(1)}_0{m.group(2)}_{m.group(3).lower()}"
    return None


def _rename_bones_in_action(act, mapping):
    for fcs in _fcurve_lists(act):
        for fc in list(fcs):
            m = re.match(r'pose\.bones\["([^"]+)"\](.*)', fc.data_path)
            if not m:
                continue
            dst = mapping(m.group(1))
            if dst is None:
                fcs.remove(fc)
            else:
                fc.data_path = f'pose.bones["{dst}"]{m.group(2)}'


def _find_action(prefix: str):
    for candidate in (prefix, f"{prefix}_Rig", f"{prefix}_Armature"):
        if candidate in bpy.data.actions:
            return bpy.data.actions[candidate]
    raise KeyError(f"Action introuvable pour préfixe {prefix}")


def _set_pose_bone_world_rot(arm, bone_name: str, world_euler_deg, additive=True):
    pb = arm.pose.bones[bone_name]
    pb.rotation_mode = "QUATERNION"
    bpy.context.view_layer.update()
    w = Euler(tuple(math.radians(a) for a in world_euler_deg), "XYZ").to_quaternion()
    b = (pb.matrix if additive else pb.bone.matrix_local).to_quaternion()
    delta_local = b.inverted() @ w @ b
    pb.rotation_quaternion = (pb.rotation_quaternion @ delta_local) if additive else delta_local


def _aim_bone_chain_to_world_dir(arm, bone_name: str, target_dir: Vector):
    """Aligne l'axe longitudinal de l'os (head -> tail) sur target_dir (espace armature), sans ambiguïté Euler."""
    pb = arm.pose.bones[bone_name]
    pb.rotation_mode = "QUATERNION"
    bpy.context.view_layer.update()
    cur_dir = (pb.tail - pb.head).normalized()
    want_dir = Vector(target_dir).normalized()
    q_world = cur_dir.rotation_difference(want_dir)
    cur_q = pb.matrix.to_quaternion()
    pb.rotation_quaternion = pb.rotation_quaternion @ (cur_q.inverted() @ q_world @ cur_q)


def _pose_arm_vectors(arm, side_tag: str, upper_dir: tuple, fore_dir: tuple, hand_twist_deg: float = 0.0):
    """Oriente exactement le bras (upperarm + lowerarm + hand) en vecteurs 3D dans l'espace personnage (+Y avant, +Z haut)."""
    _aim_bone_chain_to_world_dir(arm, f"upperarm_{side_tag}", Vector(upper_dir))
    _aim_bone_chain_to_world_dir(arm, f"lowerarm_{side_tag}", Vector(fore_dir))
    if abs(hand_twist_deg) > 1e-3:
        _set_pose_bone_world_rot(arm, f"hand_{side_tag}", (0.0, hand_twist_deg, 0.0), additive=True)


def _pose_reset(arm):
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = Quaternion()
        pb.location = (0.0, 0.0, 0.0)


def _author_action(arm, name: str, key_builders, length: int, loop: bool = True):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    arm.animation_data_create()
    arm.animation_data.action = act

    frames = sorted(key_builders.keys())
    used_bones = set()
    for f in frames:
        _pose_reset(arm)
        used_bones.update(key_builders[f](arm))

    for f in frames:
        _pose_reset(arm)
        key_builders[f](arm)
        bpy.context.view_layer.update()
        for bn in used_bones:
            pb = arm.pose.bones[bn]
            pb.keyframe_insert("rotation_quaternion", frame=f)
            if bn == "pelvis":
                pb.keyframe_insert("location", frame=f)

    if loop and frames[0] != length:
        _pose_reset(arm)
        key_builders[frames[0]](arm)
        bpy.context.view_layer.update()
        for bn in used_bones:
            pb = arm.pose.bones[bn]
            pb.keyframe_insert("rotation_quaternion", frame=length)
            if bn == "pelvis":
                pb.keyframe_insert("location", frame=length)

    for fcs in _fcurve_lists(act):
        for fc in fcs:
            for kp in fc.keyframe_points:
                kp.interpolation = "BEZIER"
                kp.handle_left_type = "AUTO_CLAMPED"
                kp.handle_right_type = "AUTO_CLAMPED"

    arm.animation_data.action = None
    _pose_reset(arm)
    return act


def _apply_athletic_guard(arm, breath: float = 0.0):
    """Repos : vraie garde athlétique dodgeball (genoux ~12°, poids décalé, gants devant les hanches, pieds posés à Z=0)."""
    pb_pel = arm.pose.bones["pelvis"]
    drop_z = -0.008 - breath * 0.006
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, 0.0, drop_z))

    _set_pose_bone_world_rot(arm, "pelvis", (-4.0, 0.0, -5.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (-3.0, 0.0, 2.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (-3.0, 0.0, 2.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (-2.0, 0.0, 1.0), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (4.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (5.0 + breath * 1.5, 0.0, 0.0), additive=False)

    k_hip = 12.0 + breath * 1.5
    k_knee = -23.0 - breath * 3.0
    k_foot = 11.0 + breath * 1.5
    _set_pose_bone_world_rot(arm, "thigh_l", (k_hip + 2.0, +7.0, 4.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_l", (k_knee - 2.0, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_l", (k_foot, -7.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "thigh_r", (k_hip - 2.0, -7.0, -5.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_r", (k_knee + 2.0, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_r", (k_foot, +7.0, 0.0), additive=True)

    # Garde athlétique ouverte : épaules souples, gants devant les hanches sans aspect robotique
    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, 2.0, -6.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.40, 0.06, -0.91), (0.08, 0.88, -0.22 - 0.05 * breath))

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, -2.0, 6.0), additive=False)
    _pose_arm_vectors(arm, "r", (0.40, 0.06, -0.91), (-0.08, 0.88, -0.22 - 0.05 * breath))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _apply_two_hand_catch(arm, reach: float = 0.0, absorb: float = 0.0):
    """Attrape : prise athlétique à DEUX mains devant le buste (coudes ouverts, mains rapprochées ~26 cm prêtes à serrer la balle)."""
    pb_pel = arm.pose.bones["pelvis"]
    drop_z = -0.040 - absorb * 0.040
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, -0.025 * absorb, drop_z))

    _set_pose_bone_world_rot(arm, "pelvis", (-5.0 + absorb * 4.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (-4.0 + absorb * 5.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (-3.0 + absorb * 4.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (-2.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (4.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (5.0 - absorb * 4.0, 0.0, 0.0), additive=False)

    k_hip = 20.0 + absorb * 10.0
    k_knee = -38.0 - absorb * 18.0
    k_foot = 18.0 + absorb * 8.0
    for s_tag, sign in (("l", -1.0), ("r", 1.0)):
        _set_pose_bone_world_rot(arm, f"thigh_{s_tag}", (k_hip, sign * 4.0, -sign * 4.0), additive=False)
        _set_pose_bone_world_rot(arm, f"calf_{s_tag}", (k_knee, 0.0, 0.0), additive=True)
        _set_pose_bone_world_rot(arm, f"foot_{s_tag}", (k_foot, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, 4.0, -14.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.52, 0.56 + 0.14 * reach, -0.64), (0.62, 0.72 + 0.12 * reach, 0.30))

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, -4.0, 14.0), additive=False)
    _pose_arm_vectors(arm, "r", (0.52, 0.56 + 0.14 * reach, -0.64), (-0.62, 0.72 + 0.12 * reach, 0.30))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _apply_celebration_pose(arm, up: float = 0.0, sway: float = 0.0):
    """Célébration : bras levés en V et sautillés joyeux (zéro pose en T)."""
    pb_pel = arm.pose.bones["pelvis"]
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, 0.0, -0.015 + 0.06 * up))

    _set_pose_bone_world_rot(arm, "pelvis", (-3.0, 4.0 * sway, 7.0 * sway), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (4.0, -3.0 * sway, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (5.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (4.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (4.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (9.0 + 4.0 * up, 0.0, -7.0 * sway), additive=False)

    k_hip = 14.0 - 9.0 * up
    k_knee = -26.0 + 16.0 * up
    k_foot = 12.0 - 7.0 * up
    for s_tag, sign in (("l", -1.0), ("r", 1.0)):
        _set_pose_bone_world_rot(arm, f"thigh_{s_tag}", (k_hip, sign * 4.0, -sign * 4.0), additive=False)
        _set_pose_bone_world_rot(arm, f"calf_{s_tag}", (k_knee, 0.0, 0.0), additive=True)
        _set_pose_bone_world_rot(arm, f"foot_{s_tag}", (k_foot, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, -10.0, -6.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.72, 0.24, 0.65 + 0.14 * up), (-0.12, 0.22, 0.96))

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, 10.0, 6.0), additive=False)
    _pose_arm_vectors(arm, "r", (0.72, 0.24, 0.65 + 0.14 * up), (0.12, 0.22, 0.96))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _apply_victory_pose(arm, breath: float = 0.0):
    """Victoire podium : poing droit levé fier vers l'avant-haut, main gauche posée sur la hanche."""
    pb_pel = arm.pose.bones["pelvis"]
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, 0.0, -0.010 - 0.006 * breath))

    _set_pose_bone_world_rot(arm, "pelvis", (2.0, -2.0, -7.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (4.0 + 2.0 * breath, 0.0, 4.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (5.0 + 2.0 * breath, 0.0, 4.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (4.0, 0.0, 4.0), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (2.0, 0.0, -4.0), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (7.0 + 2.0 * breath, 0.0, -6.0), additive=False)

    _set_pose_bone_world_rot(arm, "thigh_l", (8.0, -5.0, 5.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_l", (-14.0, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_l", (6.0, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "thigh_r", (6.0, 5.0, -5.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_r", (-12.0, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_r", (6.0, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, 12.0, 0.0), additive=False)
    _pose_arm_vectors(arm, "r", (0.64, 0.24, 0.72 + 0.06 * breath), (0.08, 0.24, 0.96))

    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, 0.0, 0.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.64, -0.02, -0.76), (0.68, 0.42, -0.60))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _apply_windup_coil(arm, coil: float = 1.0, tension: float = 0.0):
    """Armé / Lancer : buste vrillé, bras droit armé haut derrière l'épaule droite, bras gauche pointé devant en garde."""
    pb_pel = arm.pose.bones["pelvis"]
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, -0.02 * coil, -0.020 - 0.008 * tension))

    _set_pose_bone_world_rot(arm, "pelvis", (-4.0, 0.0, -10.0 * coil), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (-2.0, 0.0, -8.0 * coil), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (2.0, 0.0, -10.0 * coil), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (4.0, 0.0, -10.0 * coil), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (2.0, 0.0, 14.0 * coil), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (2.0, 0.0, 18.0 * coil), additive=False)

    _set_pose_bone_world_rot(arm, "thigh_l", (18.0 * coil + 12.0 * (1 - coil), -4.0, 6.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_l", (-28.0, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_l", (10.0, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "thigh_r", (8.0, 4.0, -8.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_r", (-22.0, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_r", (12.0, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, 0.0, -8.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.36, 0.54, -0.76), (0.08, 0.92, 0.36))

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, 8.0, -10.0), additive=False)
    _pose_arm_vectors(arm, "r", (0.68, -0.62 - 0.06 * tension, 0.36), (-0.12, -0.25, 0.96))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _apply_pass_coil(arm, k: float = 1.0):
    """Passe : élan de passe poitrine compact à hauteur du buste (z ~ 1.15)."""
    pb_pel = arm.pose.bones["pelvis"]
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, 0.0, -0.020))

    _set_pose_bone_world_rot(arm, "pelvis", (-5.0, 0.0, -4.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (-5.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (-4.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (-2.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (4.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (7.0, 0.0, 0.0), additive=False)

    for s_tag, sign in (("l", -1.0), ("r", 1.0)):
        _set_pose_bone_world_rot(arm, f"thigh_{s_tag}", (16.0, sign * 4.0, -sign * 4.0), additive=False)
        _set_pose_bone_world_rot(arm, f"calf_{s_tag}", (-30.0, 0.0, 0.0), additive=True)
        _set_pose_bone_world_rot(arm, f"foot_{s_tag}", (14.0, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, 2.0, -10.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.55, 0.44, -0.70), (0.58, 0.72 + 0.14 * k, 0.36))

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, -2.0, 10.0), additive=False)
    _pose_arm_vectors(arm, "r", (0.55, 0.44, -0.70), (-0.58, 0.72 + 0.14 * k, 0.36))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _apply_hit_recoil(arm, k: float = 1.0):
    """Touche : choc net sans jamais lever les bras en T."""
    pb_pel = arm.pose.bones["pelvis"]
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, -0.05 * k, -0.025 * k))

    _set_pose_bone_world_rot(arm, "pelvis", (9.0 * k, 0.0, 8.0 * k), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (13.0 * k, 0.0, 5.0 * k), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (11.0 * k, 0.0, 4.0 * k), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (8.0 * k, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (9.0 * k, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (16.0 * k, 0.0, -6.0 * k), additive=False)

    _set_pose_bone_world_rot(arm, "thigh_l", (16.0, -3.0, 4.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_l", (-30.0, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_l", (14.0, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "thigh_r", (6.0, 3.0, -4.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_r", (-20.0, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_r", (12.0, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, 6.0, -4.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.42, 0.14, -0.90), (0.18, 0.88, 0.44))

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, -6.0, 4.0), additive=False)
    _pose_arm_vectors(arm, "r", (0.42, 0.14, -0.90), (-0.18, 0.88, 0.44))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _apply_pickup_crouch(arm, k: float = 1.0):
    """Ramasser : flexion souple et main droite plongeant vers l'avant-sol pour ramasser la balle."""
    pb_pel = arm.pose.bones["pelvis"]
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, 0.0, -0.015 - 0.28 * k))

    _set_pose_bone_world_rot(arm, "pelvis", (-14.0 * k, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (-18.0 * k, 0.0, -5.0 * k), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (-16.0 * k, 0.0, -5.0 * k), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (-12.0 * k, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (16.0 * k, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (24.0 * k, 0.0, 0.0), additive=False)

    _set_pose_bone_world_rot(arm, "thigh_l", (12.0 + 50.0 * k, -4.0, 5.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_l", (-23.0 - 76.0 * k, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_l", (11.0 + 26.0 * k, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "thigh_r", (10.0 + 38.0 * k, 4.0, -5.0), additive=False)
    _set_pose_bone_world_rot(arm, "calf_r", (-21.0 - 62.0 * k, 0.0, 0.0), additive=True)
    _set_pose_bone_world_rot(arm, "foot_r", (11.0 + 24.0 * k, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, 4.0, 0.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.36, -0.32 * k + 0.08 * (1 - k), -0.88), (0.08, 0.90 * (1 - k) - 0.30 * k, 0.05 * (1 - k) - 0.90 * k))

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, -8.0 * k, 12.0 * k), additive=False)
    _pose_arm_vectors(arm, "r", (0.14, 0.56 * k + 0.08 * (1 - k), -0.82), (-0.10, 0.44 * k + 0.90 * (1 - k), -0.88 * k + 0.06 * (1 - k)))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _apply_defeat_pose(arm, breath: float = 0.0):
    pb_pel = arm.pose.bones["pelvis"]
    p_rot = pb_pel.bone.matrix_local.to_quaternion()
    pb_pel.location = p_rot.inverted() @ Vector((0.0, 0.0, -0.012 - 0.006 * breath))

    _set_pose_bone_world_rot(arm, "pelvis", (-3.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_01", (-7.0 - 2.0 * breath, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_02", (-7.0 - 2.0 * breath, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "spine_03", (-5.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "neck_01", (-9.0, 0.0, 0.0), additive=False)
    _set_pose_bone_world_rot(arm, "Head", (-12.0 - 2.0 * breath, 0.0, 3.0 * (breath - 0.5)), additive=False)

    for s_tag, sign in (("l", -1.0), ("r", 1.0)):
        _set_pose_bone_world_rot(arm, f"thigh_{s_tag}", (8.0, sign * 2.0, -sign * 2.0), additive=False)
        _set_pose_bone_world_rot(arm, f"calf_{s_tag}", (-16.0, 0.0, 0.0), additive=True)
        _set_pose_bone_world_rot(arm, f"foot_{s_tag}", (8.0, 0.0, 0.0), additive=True)

    _set_pose_bone_world_rot(arm, "clavicle_l", (0.0, 8.0, -4.0), additive=False)
    _pose_arm_vectors(arm, "l", (-0.28, 0.05, -0.96), (0.06, 0.35, -0.93))

    _set_pose_bone_world_rot(arm, "clavicle_r", (0.0, -8.0, 4.0), additive=False)
    _pose_arm_vectors(arm, "r", (0.28, 0.05, -0.96), (-0.06, 0.35, -0.93))

    return [
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
    ]


def _copy_trimmed_exact(src_act, f0: float, f1: float, new_name: str, ensure_loop: bool = False, step: int = 2):
    """Copie et sous-échantillonne proprement une action Quaternius (compact en glTF + fluide)."""
    act = src_act.copy()
    act.name = new_name
    span = max(1.0, f1 - f0)
    n_samples = max(4, int(round(span / step)))
    keep_prefixes = ("root", "pelvis", "spine_", "neck_", "Head", "clavicle_", "upperarm_", "lowerarm_", "hand_", "thigh_", "calf_", "foot_", "ball_")
    for fcs in _fcurve_lists(act):
        for fc in list(fcs):
            m = re.match(r'pose\.bones\["([^"]+)"\]', fc.data_path)
            bname = m.group(1) if m else ""
            if m and not bname.startswith(keep_prefixes):
                fcs.remove(fc)
                continue
            if fc.data_path.endswith(".scale"):
                fcs.remove(fc)
                continue
            if fc.data_path.endswith(".location") and bname not in ("root", "pelvis"):
                fcs.remove(fc)
                continue
            vals = [(i * step, fc.evaluate(f0 + span * (i / n_samples))) for i in range(n_samples + 1)]
            if ensure_loop:
                vals[-1] = (n_samples * step, vals[0][1])
            fc.keyframe_points.clear()
            for fr, val in vals:
                fc.keyframe_points.insert(fr, val)
    return act


def build_all_hero_animations(arm):
    """Construit et attache les 14 pistes NLA exactes sur l'armature UE déjà tournée (ROT_Z=pi)."""
    before_objs = set(bpy.data.objects)
    before_acts = set(bpy.data.actions)
    bpy.ops.import_scene.gltf(filepath=UAL1)
    for o in [o for o in bpy.data.objects if o not in before_objs]:
        bpy.data.objects.remove(o, do_unlink=True)
    ual1_acts = [a for a in bpy.data.actions if a not in before_acts]
    for a in ual1_acts:
        _rename_bones_in_action(a, _rigify_to_ue)

    game = {}
    src_course = _find_action("Jog_Fwd_Loop")
    game["Course"] = _copy_trimmed_exact(src_course, 0.0, src_course.frame_range[1], "Course", ensure_loop=True, step=2)

    src_roll = _find_action("Roll")
    game["Esquive"] = _copy_trimmed_exact(src_roll, 0.0, src_roll.frame_range[1], "Esquive", ensure_loop=False, step=2)

    src_jump = _find_action("Jump_Start")
    game["Saut"] = _copy_trimmed_exact(src_jump, 0.0, src_jump.frame_range[1], "Saut", ensure_loop=False, step=2)

    src_ko = _find_action("Death01")
    game["KO"] = _copy_trimmed_exact(src_ko, 0.0, src_ko.frame_range[1], "KO", ensure_loop=False, step=3)

    for a in ual1_acts:
        if a.name not in game:
            bpy.data.actions.remove(a)

    game["Repos"] = _author_action(arm, "Repos", {
        0: lambda a: _apply_athletic_guard(a, breath=0.0),
        30: lambda a: _apply_athletic_guard(a, breath=1.0),
    }, length=60, loop=True)

    game["Attrape"] = _author_action(arm, "Attrape", {
        0: lambda a: _apply_two_hand_catch(a, reach=1.0, absorb=0.0),
        5: lambda a: _apply_two_hand_catch(a, reach=0.0, absorb=1.0),
        12: lambda a: _apply_two_hand_catch(a, reach=0.0, absorb=0.65),
        22: lambda a: _apply_two_hand_catch(a, reach=0.0, absorb=0.35),
    }, length=22, loop=False)

    game["Armer"] = _author_action(arm, "Armer", {
        0: lambda a: _apply_windup_coil(a, coil=1.0, tension=0.0),
        8: lambda a: _apply_windup_coil(a, coil=1.0, tension=1.0),
    }, length=16, loop=True)

    game["Lancer"] = _author_action(arm, "Lancer", {
        0: lambda a: _apply_athletic_guard(a, breath=0.0),
        4: lambda a: _apply_windup_coil(a, coil=0.65, tension=0.0),
        8: lambda a: _apply_windup_coil(a, coil=1.0, tension=0.6),
    }, length=8, loop=False)

    game["Passe"] = _author_action(arm, "Passe", {
        0: lambda a: _apply_athletic_guard(a, breath=0.0),
        4: lambda a: _apply_pass_coil(a, k=0.6),
        8: lambda a: _apply_pass_coil(a, k=1.0),
    }, length=8, loop=False)

    game["Ramasser"] = _author_action(arm, "Ramasser", {
        0: lambda a: _apply_pickup_crouch(a, k=0.0),
        9: lambda a: _apply_pickup_crouch(a, k=1.0),
        20: lambda a: _apply_pickup_crouch(a, k=0.0),
    }, length=20, loop=False)

    game["Touche"] = _author_action(arm, "Touche", {
        0: lambda a: _apply_athletic_guard(a, breath=0.0),
        4: lambda a: _apply_hit_recoil(a, k=1.0),
        14: lambda a: _apply_athletic_guard(a, breath=0.0),
    }, length=14, loop=False)

    game["Celebration"] = _author_action(arm, "Celebration", {
        0: lambda a: _apply_celebration_pose(a, up=0.0, sway=-1.0),
        7: lambda a: _apply_celebration_pose(a, up=1.0, sway=0.0),
        14: lambda a: _apply_celebration_pose(a, up=0.0, sway=1.0),
        21: lambda a: _apply_celebration_pose(a, up=1.0, sway=0.0),
    }, length=28, loop=True)

    game["Victoire"] = _author_action(arm, "Victoire", {
        0: lambda a: _apply_victory_pose(a, breath=0.0),
        24: lambda a: _apply_victory_pose(a, breath=1.0),
    }, length=48, loop=True)

    game["Defaite"] = _author_action(arm, "Defaite", {
        0: lambda a: _apply_defeat_pose(a, breath=0.0),
        30: lambda a: _apply_defeat_pose(a, breath=1.0),
    }, length=60, loop=True)

    arm.animation_data_create()
    arm.animation_data.action = None
    for t in list(arm.animation_data.nla_tracks):
        arm.animation_data.nla_tracks.remove(t)

    # Ajoute Repos en premier (piste 0) pour que l'aperçu glTF par défaut soit Repos
    for name in REQUIRED_ANIMS:
        act = game[name]
        act.use_fake_user = True
        tr = arm.animation_data.nla_tracks.new()
        tr.name = name
        st = tr.strips.new(name, 0, act)
        if hasattr(st, "action_slot") and getattr(act, "slots", None):
            st.action_slot = act.slots[0]

    for a in list(bpy.data.actions):
        if a.name not in game:
            bpy.data.actions.remove(a)
    return game


# ----------------------------------------------------------------- Skinning & Transfert de Poids propre
def _assign_analytical_foot_weights(obj, side_lo: str):
    """Poids 100 % garantis non-nuls sur chaque sommet des chaussures (foot + ball souple vers les orteils)."""
    obj.vertex_groups.clear()
    vg_foot = obj.vertex_groups.new(name=f"foot_{side_lo}")
    vg_ball = obj.vertex_groups.new(name=f"ball_{side_lo}")
    for i, v in enumerate(obj.data.vertices):
        # Transition douce autour de ball_l/r (y ~ 0.05..0.14) près du sol (z < 0.11)
        if v.co.z < 0.11 and v.co.y > 0.04:
            t = max(0.0, min(1.0, (v.co.y - 0.04) / 0.10))
        else:
            t = 0.0
        if 1.0 - t > 1e-4:
            vg_foot.add([i], 1.0 - t, "REPLACE")
        if t > 1e-4:
            vg_ball.add([i], t, "REPLACE")


def _assign_analytical_wrist_weights(obj, side_lo: str, arm):
    """Poids 100 % garantis non-nuls sur manchette (transition douce lowerarm -> hand)."""
    obj.vertex_groups.clear()
    vg_lo = obj.vertex_groups.new(name=f"lowerarm_{side_lo}")
    vg_ha = obj.vertex_groups.new(name=f"hand_{side_lo}")
    hand_x = abs(arm.data.bones[f"hand_{side_lo}"].head_local.x)
    for i, v in enumerate(obj.data.vertices):
        t = max(0.0, min(1.0, (abs(v.co.x) - (hand_x - 0.045)) / 0.045))
        if 1.0 - t > 1e-4:
            vg_lo.add([i], 1.0 - t, "REPLACE")
        if t > 1e-4:
            vg_ha.add([i], t, "REPLACE")


def _filter_vertex_groups_for_part(obj, arm):
    side_lock = obj.get("side_lock")
    zone_hint = obj.get("zone_hint")

    if zone_hint == "hand":
        obj.vertex_groups.clear()
        vg_h = obj.vertex_groups.new(name=f"hand_{side_lock.lower()}")
        vg_h.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
        return
    if zone_hint == "wrist":
        _assign_analytical_wrist_weights(obj, side_lock.lower(), arm)
        return
    if zone_hint == "foot":
        _assign_analytical_foot_weights(obj, side_lock.lower())
        return
    if zone_hint == "collar":
        obj.vertex_groups.clear()
        vg_sp = obj.vertex_groups.new(name="spine_03")
        vg_nk = obj.vertex_groups.new(name="neck_01")
        for i, v in enumerate(obj.data.vertices):
            t = max(0.0, min(1.0, (v.co.z - 1.475) / 0.075)) * 0.65
            if 1.0 - t > 1e-4:
                vg_sp.add([i], 1.0 - t, "REPLACE")
            if t > 1e-4:
                vg_nk.add([i], t, "REPLACE")
        return

    if side_lock in ("L", "R"):
        opp = "_r" if side_lock == "L" else "_l"
        for vg in list(obj.vertex_groups):
            if vg.name.endswith(opp):
                obj.vertex_groups.remove(vg)
        # Filet de sécurité : aucun sommet ne doit rester à poids total 0
        s_lo = side_lock.lower()
        fallback = "pelvis"
        for i, v in enumerate(obj.data.vertices):
            tot = sum(g.weight for g in v.groups)
            if tot < 1e-4:
                fb = f"calf_{s_lo}" if v.co.z < 0.50 else (f"thigh_{s_lo}" if v.co.z < 0.92 else f"upperarm_{s_lo}")
                vg_fb = obj.vertex_groups.get(fb) or obj.vertex_groups.new(name=fb)
                vg_fb.add([i], 1.0, "REPLACE")


def transfer_weights_and_join(parts, mannequin_mesh, arm):
    bone_names = {b.name for b in arm.data.bones}
    bpy.context.view_layer.update()

    # Passe 1 : pièces principales (transfert depuis mannequin_mesh)
    deferred = []
    for o in parts:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

        if o.get("weight_source") is not None:
            deferred.append(o)
            continue

        rigid_bone = o.get("rigid_bone")
        if rigid_bone and rigid_bone in bone_names:
            assign_vg_rigid(o, rigid_bone)
            continue

        zone_hint = o.get("zone_hint")
        if zone_hint in ("hand", "wrist", "foot", "collar"):
            _filter_vertex_groups_for_part(o, arm)
            continue

        for bn in bone_names:
            if bn not in o.vertex_groups:
                o.vertex_groups.new(name=bn)
        dt = o.modifiers.new("TransferWeights", "DATA_TRANSFER")
        dt.object = mannequin_mesh
        dt.use_vert_data = True
        dt.data_types_verts = {"VGROUP_WEIGHTS"}
        dt.vert_mapping = "POLYINTERP_NEAREST"
        dt.layers_vgroup_select_src = "ALL"
        dt.layers_vgroup_select_dst = "NAME"
        bpy.ops.object.datalayout_transfer(modifier=dt.name)
        bpy.ops.object.modifier_apply(modifier=dt.name)
        _filter_vertex_groups_for_part(o, arm)

        bpy.ops.object.mode_set(mode="WEIGHT_PAINT")
        try:
            bpy.ops.object.vertex_group_smooth(group_select_mode="ALL", factor=0.35, repeat=2)
        except Exception:
            pass
        bpy.ops.object.mode_set(mode="OBJECT")

    # Passe 2 : écussons/patchs projetés qui copient les poids du vêtement porteur exact
    for o in deferred:
        src = o["weight_source"]
        for bn in bone_names:
            if bn not in o.vertex_groups:
                o.vertex_groups.new(name=bn)
        dt = o.modifiers.new("TransferPatch", "DATA_TRANSFER")
        dt.object = src
        dt.use_vert_data = True
        dt.data_types_verts = {"VGROUP_WEIGHTS"}
        dt.vert_mapping = "POLYINTERP_NEAREST"
        dt.layers_vgroup_select_src = "ALL"
        dt.layers_vgroup_select_dst = "NAME"
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.datalayout_transfer(modifier=dt.name)
        bpy.ops.object.modifier_apply(modifier=dt.name)

    bpy.ops.object.select_all(action="DESELECT")
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    hero_mesh = bpy.context.active_object
    hero_mesh.name = "HeroMesh"
    hero_mesh.data.name = "HeroMesh"

    bpy.ops.object.select_all(action="DESELECT")
    hero_mesh.select_set(True)
    bpy.context.view_layer.objects.active = hero_mesh
    bpy.ops.object.mode_set(mode="WEIGHT_PAINT")
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)
    bpy.ops.object.mode_set(mode="OBJECT")

    for o in list(bpy.data.objects):
        if o is mannequin_mesh or o.name.startswith("Icosphere"):
            bpy.data.objects.remove(o, do_unlink=True)

    hero_mesh.parent = arm
    hero_mesh.matrix_parent_inverse = arm.matrix_world.inverted()
    arm_mod = hero_mesh.modifiers.new("Armature", "ARMATURE")
    arm_mod.object = arm
    arm_mod.use_vertex_groups = True
    return hero_mesh


def _snap_mesh_bottom_to_zero(parts):
    zmin = min((o.matrix_world @ v.co).z for o in parts for v in o.data.vertices)
    if abs(zmin) > 1e-4:
        for o in parts:
            o.location.z -= zmin
    print(f"[HeroKC] Semelles recalées de {zmin:+.5f} -> Z=0.0000")


# ----------------------------------------------------------------- Export PC + Quest des 4 héros
HERO_SPECS = {
    "riko": ("avatar_orange_rig", UAL2, build_riko_meshes),
    "bo":   ("avatar_orange2_rig", UAL2, build_bo_meshes),
    "nova": ("avatar_bleu_rig", FEMALE, build_nova_meshes),
    "kai":  ("avatar_bleu2_rig", UAL2, build_kai_meshes),
}


def build_hero(key: str, do_quest: bool = True):
    out_stem, src_path, builder_fn = HERO_SPECS[key]
    bpy.ops.wm.read_factory_settings(use_empty=True)

    bpy.ops.import_scene.gltf(filepath=src_path)
    for o in [o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("Icosphere")]:
        bpy.data.objects.remove(o, do_unlink=True)

    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    mannequin_mesh = next(o for o in bpy.data.objects if o.type == "MESH")
    arm.name = "Mannequin"

    if arm.animation_data:
        arm.animation_data.action = None
        for t in list(arm.animation_data.nla_tracks):
            arm.animation_data.nla_tracks.remove(t)
    for a in list(bpy.data.actions):
        bpy.data.actions.remove(a)

    arm.rotation_mode = "XYZ"
    arm.rotation_euler = (0.0, 0.0, math.pi)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    bpy.context.view_layer.update()

    arm.data.pose_position = "REST"
    bpy.context.view_layer.update()

    parts = builder_fn()
    _snap_mesh_bottom_to_zero(parts)

    hero_mesh = transfer_weights_and_join(parts, mannequin_mesh, arm)

    arm.data.pose_position = "POSE"
    build_all_hero_animations(arm)

    arm.scale = (SCALE, SCALE, SCALE)
    bpy.context.view_layer.update()

    pc_tris = sum(len(p.vertices) - 2 for p in hero_mesh.data.polygons)
    print(f"[HeroKC:{key}] Tris PC avant bake : {pc_tris}")
    if pc_tris > PC_BUDGET:
        dec = hero_mesh.modifiers.new("DecPC", "DECIMATE")
        dec.ratio = max(0.3, (PC_BUDGET - 200) / pc_tris)
        dec.use_collapse_triangulate = True
        with bpy.context.temp_override(object=hero_mesh, active_object=hero_mesh):
            bpy.ops.object.modifier_move_to_index(modifier=dec.name, index=0)
            bpy.ops.object.modifier_apply(modifier=dec.name)
        pc_tris = sum(len(p.vertices) - 2 for p in hero_mesh.data.polygons)
        print(f"[HeroKC:{key}] Tris PC après ajustement budget : {pc_tris}")

    quest_mesh = None
    if do_quest:
        quest_mesh = hero_mesh.copy()
        quest_mesh.data = hero_mesh.data.copy()
        quest_mesh.name = "HeroMeshQuest"
        bpy.context.collection.objects.link(quest_mesh)
        quest_mesh.parent = arm
        quest_mesh.matrix_parent_inverse = arm.matrix_world.inverted()
        quest_mesh.hide_render = True
        quest_mesh.hide_viewport = True

    pc_glb = os.path.join(OUT_DIR, f"{out_stem}.glb")
    _, out_pc_tris = KS.bake_pbr_rigged(
        hero_mesh,
        arm,
        pc_glb,
        tex_size=1024,
        samples=16,
        unwrap=True,
        ao_dist=0.30,
        bake_emission=False,
        name=f"Hero_{key}_PC",
        jpeg_albedo=True,
    )
    assert out_pc_tris <= PC_BUDGET, f"{out_stem}: {out_pc_tris} > {PC_BUDGET}"
    _repack_glb_orm_png(pc_glb)

    if do_quest and quest_mesh is not None:
        bpy.data.objects.remove(hero_mesh, do_unlink=True)
        quest_mesh.hide_render = False
        quest_mesh.hide_viewport = False
        q_cur = sum(len(p.vertices) - 2 for p in quest_mesh.data.polygons)
        if q_cur > QUEST_BUDGET:
            dec_q = quest_mesh.modifiers.new("DecQuest", "DECIMATE")
            dec_q.ratio = max(0.25, (QUEST_BUDGET - 250) / q_cur)
            dec_q.use_collapse_triangulate = True
            with bpy.context.temp_override(object=quest_mesh, active_object=quest_mesh):
                bpy.ops.object.modifier_move_to_index(modifier=dec_q.name, index=0)
                bpy.ops.object.modifier_apply(modifier=dec_q.name)
            # Re-normalise proprement à <= 4 os après décimation
            bpy.ops.object.select_all(action="DESELECT")
            quest_mesh.select_set(True)
            bpy.context.view_layer.objects.active = quest_mesh
            bpy.ops.object.mode_set(mode="WEIGHT_PAINT")
            bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
            bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)
            bpy.ops.object.mode_set(mode="OBJECT")

        q_glb = os.path.join(OUT_DIR, f"{out_stem}_quest.glb")
        _, out_q_tris = KS.bake_pbr_rigged(
            quest_mesh,
            arm,
            q_glb,
            tex_size=512,
            samples=16,
            unwrap=True,
            ao_dist=0.30,
            bake_emission=False,
            name=f"Hero_{key}_Quest",
            jpeg_albedo=True,
        )
        assert out_q_tris <= QUEST_BUDGET, f"{out_stem}_quest: {out_q_tris} > {QUEST_BUDGET}"
        _repack_glb_orm_png(q_glb)


def _repack_glb_orm_png(glb_path: str):
    """Lisse le grain Monte-Carlo de l'AO (canal R de l'ORM) et compresse le PNG ORM en zlib niv. 9."""
    raw = open(glb_path, "rb").read()
    if raw[:4] != b"glTF":
        return
    jlen = struct.unpack("<I", raw[12:16])[0]
    g = json.loads(raw[20:20 + jlen].decode("utf-8"))
    bvs = g.get("bufferViews", [])
    bin_off = 20 + jlen + 8
    bin_bytes = raw[bin_off:]

    replacements = {}
    for im in g.get("images", []):
        if "orm" not in im.get("name", "") or im.get("mimeType") != "image/png":
            continue
        bv_idx = im.get("bufferView")
        if bv_idx is None:
            continue
        bv = bvs[bv_idx]
        off = bv.get("byteOffset", 0)
        png_bytes = bin_bytes[off:off + bv["byteLength"]]
        fd, tmp_png = tempfile.mkstemp(suffix=".png")
        os.close(fd)
        try:
            with open(tmp_png, "wb") as f:
                f.write(png_bytes)
            im_b = bpy.data.images.load(tmp_png, check_existing=False)
            w, h = im_b.size[0], im_b.size[1]
            arr = np.array(im_b.pixels[:], dtype=np.float32).reshape(h, w, 4)[:, :, :3]
            bpy.data.images.remove(im_b)
        finally:
            if os.path.exists(tmp_png):
                os.remove(tmp_png)

        rgb = np.clip(arr[::-1] * 255.0 + 0.5, 0.0, 255.0).astype(np.uint8)
        r = rgb[:, :, 0].astype(np.int16)
        pad = np.pad(r, 1, mode="edge")
        blur = (pad[:-2, 1:-1] + pad[2:, 1:-1] + pad[1:-1, :-2] + pad[1:-1, 2:] + 4 * r) // 8
        rgb[:, :, 0] = np.where(np.abs(blur - r) < 22, blur, r).astype(np.uint8)
        for ch in (0, 1):
            c = rgb[:, :, ch].astype(np.uint16)
            rgb[:, :, ch] = np.where(c >= 252, 255, (c + 2) & 0xFC).astype(np.uint8)

        sub = np.empty((h, 1 + w * 3), dtype=np.uint8)
        sub[:, 0] = 1
        flat = rgb.reshape(h, w * 3)
        sub[:, 1:4] = flat[:, :3]
        sub[:, 4:] = (flat[:, 3:].astype(np.int16) - flat[:, :-3].astype(np.int16)) & 0xFF
        idat = zlib.compress(sub.tobytes(), 9)

        def _chunk(tag: bytes, payload: bytes) -> bytes:
            return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload) & 0xFFFFFFFF)

        ihdr = struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)
        new_png = b"\x89PNG\r\n\x1a\n" + _chunk(b"IHDR", ihdr) + _chunk(b"IDAT", idat) + _chunk(b"IEND", b"")
        if len(new_png) < len(png_bytes):
            replacements[bv_idx] = new_png
            print(f"[HeroKC] ORM PNG optimisé ({im.get('name')}): {len(png_bytes) // 1024} Ko -> {len(new_png) // 1024} Ko")

    if not replacements:
        return

    new_bin = bytearray()
    for idx in sorted(range(len(bvs)), key=lambda i: bvs[i].get("byteOffset", 0)):
        bv = bvs[idx]
        old_off = bv.get("byteOffset", 0)
        chunk = replacements[idx] if idx in replacements else bin_bytes[old_off:old_off + bv["byteLength"]]
        while len(new_bin) % 4:
            new_bin.append(0)
        bv["byteOffset"] = len(new_bin)
        bv["byteLength"] = len(chunk)
        new_bin.extend(chunk)
    while len(new_bin) % 4:
        new_bin.append(0)

    g["buffers"][0]["byteLength"] = len(new_bin)
    new_json = json.dumps(g, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
    while len(new_json) % 4:
        new_json += b" "

    total_len = 12 + 8 + len(new_json) + 8 + len(new_bin)
    with open(glb_path, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, total_len))
        f.write(struct.pack("<I", len(new_json)) + b"JSON" + new_json)
        f.write(struct.pack("<I", len(new_bin)) + b"BIN\x00" + new_bin)
    print(f"[HeroKC] {os.path.basename(glb_path)} final: {total_len // 1024} Ko")


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = list(HERO_SPECS.keys())
    do_q = True
    i = 0
    while i < len(argv):
        if argv[i] == "--only" and i + 1 < len(argv):
            only = [x.strip() for x in argv[i + 1].split(",") if x.strip()]
            i += 2
        elif argv[i] == "--pc-only":
            do_q = False
            i += 1
        else:
            i += 1
    for k in only:
        build_hero(k, do_quest=do_q)
