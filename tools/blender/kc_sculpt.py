"""Outils partagés de sculpture organique et de cuisson PBR Cycles (Albedo, Normal, ORM, Émission) pour Blender 4.2 -> Godot 4.3."""
import math
import os
import random
import tempfile

import bmesh
import bpy
import numpy as np
from mathutils import Vector, noise


def ensure_cycles(samples: int = 16):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = samples
    sc.cycles.use_denoising = False
    sc.cycles.max_bounces = 2
    sc.cycles.diffuse_bounces = 1
    sc.cycles.glossy_bounces = 1
    sc.render.threads_mode = "FIXED"
    sc.render.threads = 2
    if sc.world is None:
        w = bpy.data.worlds.new("BakeWorld")
        sc.world = w
    return sc


def hex_lin(h: str, alpha: float = 1.0):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)]
    lin = [(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4) for x in c]
    return (lin[0], lin[1], lin[2], alpha)


def make_painterly_mat(
    name: str,
    color_a: str | tuple,
    color_b: str | tuple | None = None,
    rough_a: float = 0.72,
    rough_b: float | None = None,
    metallic: float = 0.0,
    noise_scale: float = 8.0,
    bump_strength: float = 0.22,
    bump_scale: float = 18.0,
    ao_darkening: float = 0.28,
    emission_color: str | tuple | None = None,
    emission_strength: float = 0.0,
):
    """Crée un matériau procédural riche (variation chaud/froid, rugosité modulée, micro-relief organique) pour cuisson Cycles."""
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    ca = hex_lin(color_a) if isinstance(color_a, str) else (*color_a[:3], 1.0)
    cb = (hex_lin(color_b) if isinstance(color_b, str) else (*color_b[:3], 1.0)) if color_b else (
        max(0.0, ca[0] * 0.76), max(0.0, ca[1] * 0.74), min(1.0, ca[2] * 0.80 + 0.02), 1.0
    )
    rb = rough_b if rough_b is not None else min(0.96, rough_a + 0.14)

    tc = nt.nodes.new("ShaderNodeTexCoord")
    ns1 = nt.nodes.new("ShaderNodeTexNoise")
    ns1.inputs["Scale"].default_value = noise_scale
    ns1.inputs["Detail"].default_value = 6.0
    ns1.inputs["Roughness"].default_value = 0.65
    nt.links.new(tc.outputs["Object"], ns1.inputs["Vector"])

    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = "RGBA"
    mix_col.inputs["A"].default_value = ca
    mix_col.inputs["B"].default_value = cb
    nt.links.new(ns1.outputs["Fac"], mix_col.inputs["Factor"])
    nt.links.new(mix_col.outputs["Result"], bsdf.inputs["Base Color"])

    mr_r = nt.nodes.new("ShaderNodeMapRange")
    mr_r.inputs["To Min"].default_value = rough_a
    mr_r.inputs["To Max"].default_value = rb
    nt.links.new(ns1.outputs["Fac"], mr_r.inputs["Value"])
    nt.links.new(mr_r.outputs["Result"], bsdf.inputs["Roughness"])
    bsdf.inputs["Metallic"].default_value = metallic

    if bump_strength > 0:
        ns2 = nt.nodes.new("ShaderNodeTexNoise")
        ns2.inputs["Scale"].default_value = bump_scale
        ns2.inputs["Detail"].default_value = 5.0
        ns2.inputs["Roughness"].default_value = 0.7
        nt.links.new(tc.outputs["Object"], ns2.inputs["Vector"])
        bmp = nt.nodes.new("ShaderNodeBump")
        bmp.inputs["Strength"].default_value = bump_strength
        bmp.inputs["Distance"].default_value = 0.015
        nt.links.new(ns2.outputs["Fac"], bmp.inputs["Height"])
        nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])

    if emission_color and emission_strength > 0:
        ec = hex_lin(emission_color) if isinstance(emission_color, str) else (*emission_color[:3], 1.0)
        bsdf.inputs["Emission Color"].default_value = ec
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    m.diffuse_color = ca
    return m


def make_image_mat(name: str, alb_path: str, nrm_path: str | None = None, orm_path: str | None = None,
                   rough: float = 0.72, metallic: float = 0.0, scale: float = 1.0, tint: str | None = None):
    """Matériau basé sur une texture picturale d'assets/textures/ en projection triplanaire (Box)."""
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
    mp.inputs["Scale"].default_value = (scale, scale, scale)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])

    tex_a = nt.nodes.new("ShaderNodeTexImage")
    img_a = bpy.data.images.load(alb_path, check_existing=True)
    img_a.colorspace_settings.name = "sRGB"
    tex_a.image = img_a
    tex_a.projection = "BOX"
    tex_a.projection_blend = 0.25
    nt.links.new(mp.outputs["Vector"], tex_a.inputs["Vector"])

    if tint:
        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type = "RGBA"
        mul.blend_type = "MULTIPLY"
        mul.inputs["Factor"].default_value = 1.0
        mul.inputs["B"].default_value = hex_lin(tint)
        nt.links.new(tex_a.outputs["Color"], mul.inputs["A"])
        nt.links.new(mul.outputs["Result"], bsdf.inputs["Base Color"])
    else:
        nt.links.new(tex_a.outputs["Color"], bsdf.inputs["Base Color"])

    if nrm_path and os.path.exists(nrm_path):
        tex_n = nt.nodes.new("ShaderNodeTexImage")
        img_n = bpy.data.images.load(nrm_path, check_existing=True)
        img_n.colorspace_settings.name = "Non-Color"
        tex_n.image = img_n
        tex_n.projection = "BOX"
        tex_n.projection_blend = 0.25
        nt.links.new(mp.outputs["Vector"], tex_n.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.85
        nt.links.new(tex_n.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])

    if orm_path and os.path.exists(orm_path):
        tex_o = nt.nodes.new("ShaderNodeTexImage")
        img_o = bpy.data.images.load(orm_path, check_existing=True)
        img_o.colorspace_settings.name = "Non-Color"
        tex_o.image = img_o
        tex_o.projection = "BOX"
        tex_o.projection_blend = 0.25
        nt.links.new(mp.outputs["Vector"], tex_o.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(tex_o.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metallic
    return m


# ----------------------------------------------------------------- Sculpture organique BMesh / Courbes
def subdiv_displace(obj, sub: int = 1, strength: float = 0.015, scale: float = 3.5, seed: int = 1, axis_mask=(1.0, 1.0, 1.0)):
    """Subdivise doucement et applique une déformation organique sans couture le long des normales."""
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    if sub > 0:
        ss = obj.modifiers.new("Sub", "SUBSURF")
        ss.levels = sub
        ss.render_levels = sub
        bpy.ops.object.modifier_apply(modifier="Sub")
    me = obj.data
    offset = Vector((seed * 17.3, seed * 31.7, seed * 47.1))
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    for v in bm.verts:
        n = v.normal
        h = noise.noise(v.co * scale + offset)
        delta = Vector((n.x * axis_mask[0], n.y * axis_mask[1], n.z * axis_mask[2])) * (h * strength)
        v.co += delta
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    return obj


def sculpt_folds(obj, count: int = 7, depth: float = 0.014, twist: float = 0.4, seed: int = 0):
    """Ajoute des plis organiques (tissus, cuir, coussins) autour de l'axe Z local."""
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    zs = [v.co.z for v in bm.verts]
    zmin, zmax = min(zs), max(zs)
    span = max(zmax - zmin, 1e-4)
    rng = Vector((seed * 7.1, seed * 13.3, 0.0))
    for v in bm.verts:
        ang = math.atan2(v.co.y, v.co.x)
        nz = (v.co.z - zmin) / span
        env = math.sin(nz * math.pi)
        wobble = noise.noise(v.co * 4.5 + rng) * 1.4
        fold = math.sin(ang * count + nz * twist * 6.0 + wobble)
        fold2 = math.sin(ang * (count * 2 + 1) - nz * 4.0 + wobble * 1.5) * 0.4
        d = (fold + fold2) * depth * env
        r_dir = Vector((v.co.x, v.co.y, 0.0))
        if r_dir.length > 1e-5:
            r_dir.normalize()
            v.co += r_dir * d
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    return obj


def curve_tube(points, radius: float = 0.04, radii=None, bevel_res: int = 5, res_u: int = 10,
               mat=None, name: str = "Tube", close: bool = False, tilt=None):
    """Crée un tube Bézier organique lissé et le convertit en maillage propre."""
    cu = bpy.data.curves.new(name + "_c", "CURVE")
    cu.dimensions = "3D"
    cu.resolution_u = res_u
    cu.bevel_depth = radius
    cu.bevel_resolution = bevel_res
    cu.use_fill_caps = True
    sp = cu.splines.new("NURBS")
    n = len(points)
    sp.points.add(n - 1)
    for i, p in enumerate(points):
        sp.points[i].co = (p[0], p[1], p[2], 1.0)
        if radii is not None:
            sp.points[i].radius = radii[i] / max(radius, 1e-5)
        if tilt is not None:
            sp.points[i].tilt = tilt[i]
    sp.use_endpoint_u = not close
    sp.use_cyclic_u = close
    sp.order_u = min(4, n)
    obj = bpy.data.objects.new(name, cu)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.ops.object.convert(target="MESH")
    obj = bpy.context.active_object
    if mat:
        obj.data.materials.append(mat)
    for p in obj.data.polygons:
        p.use_smooth = True
    return obj


def lathe(profile_rz, segments: int = 24, mat=None, name: str = "Lathe", smooth: bool = True, loc=(0, 0, 0)):
    """Révolution d'un profil [(r, z), ...] autour de Z pour vases, dômes, pylônes, réservoirs."""
    bm = bmesh.new()
    rings = []
    for r, z in profile_rz:
        if r <= 1e-4:
            v = bm.verts.new((0, 0, z))
            rings.append([v])
        else:
            ring = [bm.verts.new((r * math.cos(2 * math.pi * k / segments), r * math.sin(2 * math.pi * k / segments), z)) for k in range(segments)]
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
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    obj.location = loc
    bpy.context.collection.objects.link(obj)
    if mat:
        obj.data.materials.append(mat)
    for p in me.polygons:
        p.use_smooth = smooth
    return obj


def foliage_cluster(center=(0, 0, 0), radius: float = 0.4, lobes: int = 12, seed: int = 5, mat=None, name="Foliage"):
    """Sculpte un buisson / feuillage organique multi-lobes (zéro boule uniforme)."""
    rnd = random.Random(seed)
    parts = []
    for i in range(lobes):
        a = rnd.uniform(0, 2 * math.pi)
        el = rnd.uniform(-0.25, 0.85)
        dist = radius * (0.15 if i == 0 else rnd.uniform(0.32, 0.72))
        lr = radius * (0.72 if i == 0 else rnd.uniform(0.36, 0.62))
        cx = center[0] + math.cos(a) * math.cos(el) * dist
        cy = center[1] + math.sin(a) * math.cos(el) * dist
        cz = center[2] + math.sin(el) * dist * 0.8
        bpy.ops.mesh.primitive_ico_sphere_add(radius=lr, subdivisions=2, location=(cx, cy, cz))
        o = bpy.context.active_object
        o.scale = (rnd.uniform(0.85, 1.25), rnd.uniform(0.85, 1.25), rnd.uniform(0.68, 1.05))
        bpy.ops.object.transform_apply(scale=True)
        subdiv_displace(o, sub=0, strength=lr * 0.22, scale=4.5, seed=seed + i * 7)
        parts.append(o)
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    res = bpy.context.active_object
    res.name = name
    if mat:
        res.data.materials.clear()
        res.data.materials.append(mat)
    for p in res.data.polygons:
        p.use_smooth = True
    return res


def decimate_ratio(obj, target_tris: int):
    dg = bpy.context.evaluated_depsgraph_get()
    cur = sum(len(p.vertices) - 2 for p in obj.evaluated_get(dg).to_mesh().polygons)
    if cur <= target_tris or target_tris <= 0:
        return obj
    bpy.context.view_layer.objects.active = obj
    m = obj.modifiers.new("Dec", "DECIMATE")
    m.ratio = max(0.12, min(0.98, target_tris / max(cur, 1)))
    m.use_collapse_triangulate = False
    bpy.ops.object.modifier_apply(modifier="Dec")
    return obj


# ----------------------------------------------------------------- Cuisson Cycles -> PBR glTF (Blender 4.2 compatible)
def _gltf_occlusion_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, "ShaderNodeTree")
    ng.interface.new_socket(name="Occlusion", in_out="INPUT", socket_type="NodeSocketFloat")
    return ng


def _join_meshes(objs, name="BakedMesh", apply_xf=True):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = name
    if apply_xf:
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return obj


def _compress_to_packed_jpeg(img, quality: int = 90):
    """Enregistre l'image en JPEG temporaire puis la recharge/empaquette pour garder les normales en PNG et albedos légers."""
    fd, tmp_jpg = tempfile.mkstemp(suffix=".jpg")
    os.close(fd)
    sc = bpy.context.scene
    old_fmt = sc.render.image_settings.file_format
    old_q = sc.render.image_settings.quality
    try:
        sc.render.image_settings.file_format = "JPEG"
        sc.render.image_settings.quality = quality
        img.save_render(tmp_jpg, scene=sc) if False else None
        img.filepath_raw = tmp_jpg
        img.file_format = "JPEG"
        img.save()
        reloaded = bpy.data.images.load(tmp_jpg)
        reloaded.colorspace_settings.name = img.colorspace_settings.name
        reloaded.name = img.name + "_jpg"
        reloaded.pack()
        return reloaded
    finally:
        sc.render.image_settings.file_format = old_fmt
        sc.render.image_settings.quality = old_q
        if os.path.exists(tmp_jpg):
            os.remove(tmp_jpg)


def _pack_orm(ao_img, rough_img, metal_img, name: str):
    w, h = ao_img.size
    a = np.array(ao_img.pixels[:], dtype=np.float32).reshape(h, w, 4)[:, :, 0]
    r = np.array(rough_img.pixels[:], dtype=np.float32).reshape(h, w, 4)[:, :, 0]
    if metal_img is not None:
        m = np.array(metal_img.pixels[:], dtype=np.float32).reshape(h, w, 4)[:, :, 0]
    else:
        m = np.zeros((h, w), dtype=np.float32)
    orm = np.ones((h, w, 4), dtype=np.float32)
    orm[:, :, 0] = np.clip(a, 0.15, 1.0)
    orm[:, :, 1] = np.clip(r, 0.08, 0.98)
    orm[:, :, 2] = np.clip(m, 0.0, 1.0)
    img = bpy.data.images.new(name + "_orm", width=w, height=h, alpha=False)
    img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(orm.ravel())
    img.file_format = "PNG"
    img.pack()
    return img


def _run_all_bakes(target, tex_size: int, samples: int, ao_dist: float, bake_emission: bool, name: str, jpeg_albedo: bool):
    ensure_cycles(samples)
    sc = bpy.context.scene
    sc.render.bake.margin = max(4, tex_size // 128)
    sc.render.bake.use_clear = True

    def new_img(suffix, cs="Non-Color"):
        im = bpy.data.images.new(f"{name}_{suffix}", width=tex_size, height=tex_size, alpha=False)
        im.colorspace_settings.name = cs
        return im

    alb_img = new_img("alb", "sRGB")
    nrm_img = new_img("nrm", "Non-Color")
    ao_img = new_img("ao", "Non-Color")
    rgh_img = new_img("rgh", "Non-Color")
    met_img = new_img("met", "Non-Color")
    emi_img = new_img("emi", "sRGB") if bake_emission else None

    bake_nodes = []
    for mat in target.data.materials:
        if mat and mat.use_nodes:
            node = mat.node_tree.nodes.new("ShaderNodeTexImage")
            node.select = True
            mat.node_tree.nodes.active = node
            bake_nodes.append((mat.node_tree, node))

    def run_bake(bake_type, img, pass_filter=None):
        for nt, nd in bake_nodes:
            nd.image = img
            nd.select = True
            nt.nodes.active = nd
        bpy.ops.object.select_all(action="DESELECT")
        target.select_set(True)
        bpy.context.view_layer.objects.active = target
        kwargs = {"type": bake_type, "use_clear": True}
        if pass_filter:
            kwargs["pass_filter"] = pass_filter
        bpy.ops.object.bake(**kwargs)

    run_bake("DIFFUSE", alb_img, {"COLOR"})
    run_bake("NORMAL", nrm_img)
    run_bake("ROUGHNESS", rgh_img)

    if bake_emission and emi_img:
        run_bake("EMIT", emi_img)

    # Sauvegarde connexions d'origine puis cuit Metallic et AO via EMIT (100% fiable Blender 4.2)
    saved_links = []
    temp_nodes = []
    for mat in target.data.materials:
        if not mat or not mat.use_nodes:
            continue
        nt = mat.node_tree
        out = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if not out or not bsdf:
            continue
        old_in = out.inputs[0].links[0].from_socket if out.inputs[0].links else None
        saved_links.append((nt, out, bsdf, old_in))

    # Metallic -> EMIT
    for nt, out, bsdf, _ in saved_links:
        m_sock = bsdf.inputs["Metallic"]
        em = nt.nodes.new("ShaderNodeEmission")
        temp_nodes.append((nt, em))
        if m_sock.links:
            nt.links.new(m_sock.links[0].from_socket, em.inputs["Color"])
        else:
            v = float(m_sock.default_value)
            em.inputs["Color"].default_value = (v, v, v, 1.0)
        nt.links.new(em.outputs["Emission"], out.inputs[0])
    run_bake("EMIT", met_img)

    # AO via ShaderNodeAmbientOcclusion -> EMIT (compatible Blender 4.2, sans light_settings supprimé)
    for nt, out, bsdf, _ in saved_links:
        ao_nd = nt.nodes.new("ShaderNodeAmbientOcclusion")
        ao_nd.samples = 12
        ao_nd.only_local = True
        ao_nd.inputs["Distance"].default_value = ao_dist
        em_ao = nt.nodes.new("ShaderNodeEmission")
        temp_nodes.extend([(nt, ao_nd), (nt, em_ao)])
        nt.links.new(ao_nd.outputs["AO"], em_ao.inputs["Color"])
        nt.links.new(em_ao.outputs["Emission"], out.inputs[0])
    run_bake("EMIT", ao_img)

    for nt, out, _, old_in in saved_links:
        if old_in:
            nt.links.new(old_in, out.inputs[0])

    orm_img = _pack_orm(ao_img, rgh_img, met_img, name)
    nrm_img.file_format = "PNG"
    nrm_img.pack()
    if jpeg_albedo:
        alb_final = _compress_to_packed_jpeg(alb_img, quality=90)
    else:
        alb_img.file_format = "PNG"
        alb_img.pack()
        alb_final = alb_img
    if emi_img:
        emi_img.file_format = "PNG"
        emi_img.pack()

    baked_mat = bpy.data.materials.new(f"{name}_pbr")
    baked_mat.use_nodes = True
    nt = baked_mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    def img_node(img, x, y):
        nd = nt.nodes.new("ShaderNodeTexImage")
        nd.image = img
        nd.location = (x, y)
        return nd

    ta = img_node(alb_final, -400, 300)
    nt.links.new(ta.outputs["Color"], bsdf.inputs["Base Color"])

    to = img_node(orm_img, -400, 0)
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    sep.location = (-160, 0)
    nt.links.new(to.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    grp = nt.nodes.new("ShaderNodeGroup")
    grp.node_tree = _gltf_occlusion_group()
    grp.location = (100, -180)
    nt.links.new(sep.outputs["Red"], grp.inputs["Occlusion"])

    tn = img_node(nrm_img, -400, -300)
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nm.location = (-160, -300)
    nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])

    if bake_emission and emi_img:
        te = img_node(emi_img, -400, -560)
        nt.links.new(te.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = 1.6

    target.data.materials.clear()
    target.data.materials.append(baked_mat)


def bake_pbr_object(
    objs,
    out_glb_path: str,
    tex_size: int = 1024,
    samples: int = 16,
    unwrap: bool = True,
    ao_dist: float = 0.45,
    bake_emission: bool = False,
    extra_objs_export=(),
    name: str = "Asset",
    jpeg_albedo: bool = True,
):
    """Cuit une liste d'objets statiques en Albedo + Tangent Normal + ORM (+ Émission optionnelle) et exporte en .glb."""
    target = objs[0] if len(objs) == 1 else _join_meshes(objs, name=name, apply_xf=True)
    if unwrap:
        bpy.ops.object.select_all(action="DESELECT")
        target.select_set(True)
        bpy.context.view_layer.objects.active = target
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.012, correct_aspect=True)
        bpy.ops.object.mode_set(mode="OBJECT")

    _run_all_bakes(target, tex_size, samples, ao_dist, bake_emission, name, jpeg_albedo)

    export_objs = [target] + list(extra_objs_export)
    bpy.ops.object.select_all(action="DESELECT")
    for o in export_objs:
        o.select_set(True)
    os.makedirs(os.path.dirname(os.path.abspath(out_glb_path)), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=out_glb_path,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
        export_cameras=False,
        export_lights=False,
    )
    dg = bpy.context.evaluated_depsgraph_get()
    tri_count = sum(len(p.vertices) - 2 for o in export_objs if o.type == "MESH" for p in o.evaluated_get(dg).to_mesh().polygons)
    sz_kb = os.path.getsize(out_glb_path) // 1024
    print(f"[BakeGLB] {os.path.basename(out_glb_path)}: {tri_count} tris, {sz_kb} Ko ({tex_size}px)")
    return target, tri_count


def bake_pbr_rigged(
    mesh_obj,
    armature_obj,
    out_glb_path: str,
    tex_size: int = 1024,
    samples: int = 16,
    unwrap: bool = True,
    ao_dist: float = 0.35,
    bake_emission: bool = False,
    name: str = "Hero",
    jpeg_albedo: bool = True,
):
    """
    Cuit les cartes PBR d'un personnage riggé SANS appliquer le modificateur Armature et SANS perdre les pistes NLA.
    """
    # Force la pose de repos le temps du bake pour des AO/normales propres
    old_pose = armature_obj.data.pose_position
    armature_obj.data.pose_position = "REST"
    bpy.context.view_layer.update()
    try:
        if unwrap:
            bpy.ops.object.select_all(action="DESELECT")
            mesh_obj.select_set(True)
            bpy.context.view_layer.objects.active = mesh_obj
            bpy.ops.object.mode_set(mode="EDIT")
            bpy.ops.mesh.select_all(action="SELECT")
            bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.010, correct_aspect=True)
            bpy.ops.object.mode_set(mode="OBJECT")
        _run_all_bakes(mesh_obj, tex_size, samples, ao_dist, bake_emission, name, jpeg_albedo)
    finally:
        armature_obj.data.pose_position = old_pose
        bpy.context.view_layer.update()

    bpy.ops.object.select_all(action="DESELECT")
    armature_obj.select_set(True)
    mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = armature_obj
    os.makedirs(os.path.dirname(os.path.abspath(out_glb_path)), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=out_glb_path,
        export_format="GLB",
        use_selection=True,
        export_apply=False,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
        export_animations=True,
        export_animation_mode="NLA_TRACKS",
        export_nla_strips=True,
        export_cameras=False,
        export_lights=False,
    )
    dg = bpy.context.evaluated_depsgraph_get()
    tri_count = sum(len(p.vertices) - 2 for p in mesh_obj.evaluated_get(dg).to_mesh().polygons)
    sz_kb = os.path.getsize(out_glb_path) // 1024
    print(f"[BakeHero] {os.path.basename(out_glb_path)}: {tri_count} tris, {sz_kb} Ko ({tex_size}px)")
    return mesh_obj, tri_count
