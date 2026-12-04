#!/usr/bin/env python3
"""Rend une planche contact Cycles 4 vues (3/4 face, dos, profil, gros plan) avec numpy + Blender (sans PIL).

Usage:
  blender --background --python tools/blender/turntable.py -- assets/models/balle_normale.glb out.png
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector


def render_turntable(glb_path: str, out_png: str, res_w: int = 1280, res_h: int = 360):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb_path)

    for o in [o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("Icosphere")]:
        bpy.data.objects.remove(o, do_unlink=True)

    sc = bpy.context.scene
    arms = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    if arms:
        arm = arms[0]
        if arm.animation_data:
            arm.animation_data.action = None
            has_repos = any(t.name == "Repos" for t in arm.animation_data.nla_tracks)
            for t in arm.animation_data.nla_tracks:
                t.mute = (t.name != "Repos") if has_repos else False
        sc.frame_set(1)
        bpy.context.view_layer.update()

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        print(f"[Turntable] Aucun maillage dans {glb_path}")
        return

    deps = bpy.context.evaluated_depsgraph_get()
    mins = Vector((1e9, 1e9, 1e9))
    maxs = Vector((-1e9, -1e9, -1e9))
    for o in meshes:
        ev = o.evaluated_get(deps)
        me = ev.to_mesh()
        mw = ev.matrix_world
        for v in me.vertices:
            wc = mw @ v.co
            mins.x = min(mins.x, wc.x); mins.y = min(mins.y, wc.y); mins.z = min(mins.z, wc.z)
            maxs.x = max(maxs.x, wc.x); maxs.y = max(maxs.y, wc.y); maxs.z = max(maxs.z, wc.z)
        ev.to_mesh_clear()
    center = (mins + maxs) * 0.5
    diag = (maxs - mins).length
    dist = max(0.65, diag * 1.38)
    is_char = bool(arms) and (maxs.z - mins.z) > 1.3 * max(maxs.x - mins.x, maxs.y - mins.y)

    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 20
    sc.cycles.use_denoising = False
    sc.render.threads_mode = "FIXED"
    sc.render.threads = 2

    w = bpy.data.worlds.new("Studio")
    sc.world = w
    w.use_nodes = True
    bg = w.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.14, 0.16, 0.24, 1.0)
        bg.inputs["Strength"].default_value = 0.7

    def add_sun(name, rot_deg, energy, col):
        ld = bpy.data.lights.new(name, "SUN")
        ld.energy = energy
        ld.color = col
        ld.angle = math.radians(8.0)
        lo = bpy.data.objects.new(name, ld)
        lo.rotation_euler = tuple(math.radians(a) for a in rot_deg)
        sc.collection.objects.link(lo)

    add_sun("Key", (45, 10, -40), 3.4, (1.0, 0.92, 0.80))
    add_sun("Rim", (25, 0, 145), 1.8, (0.55, 0.78, 1.0))

    bpy.ops.mesh.primitive_plane_add(size=max(4.0, diag * 6), location=(center.x, center.y, mins.z - 0.003))
    fl = bpy.context.active_object
    fm = bpy.data.materials.new("Floor")
    fm.use_nodes = True
    fm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.10, 0.11, 0.16, 1.0)
    fm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.85
    fl.data.materials.append(fm)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 45.0
    cam = bpy.data.objects.new("Cam", cam_data)
    sc.collection.objects.link(cam)
    sc.camera = cam

    if is_char:
        face_tgt = center + Vector((0, 0, (maxs.z - mins.z) * 0.28))
        views = [
            (math.pi - 0.45, 0.14, 0.92, center),
            (0.45, 0.18, 0.95, center),
            (math.pi * 0.5, 0.12, 0.95, center),
            (math.pi + 0.32, 0.08, 0.38, face_tgt),
        ]
    else:
        views = [
            (0.55, 0.35, 1.0, center),
            (math.pi - 0.5, 0.32, 1.0, center),
            (math.pi * 0.5, 0.22, 1.0, center),
            (-0.35, 0.28, 0.62, center),
        ]
    cw, ch = res_w // 4, res_h
    sc.render.resolution_x = cw
    sc.render.resolution_y = ch
    sc.render.image_settings.file_format = "PNG"
    tmp_dir = os.path.dirname(os.path.abspath(out_png))
    os.makedirs(tmp_dir, exist_ok=True)

    strip_buf = np.zeros((ch, cw * 4, 4), dtype=np.float32)
    for idx, (az, el, zoom, tgt) in enumerate(views):
        d = dist * zoom
        pos = tgt + Vector((math.sin(az) * math.cos(el) * d, -math.cos(az) * math.cos(el) * d, math.sin(el) * d))
        cam.location = pos
        direction = (tgt - pos).normalized()
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        vp = out_png + f".v{idx}.png"
        sc.render.filepath = vp
        bpy.ops.render.render(write_still=True)
        img_v = bpy.data.images.load(vp)
        arr = np.array(img_v.pixels[:], dtype=np.float32).reshape(ch, cw, 4)
        strip_buf[:, idx * cw:(idx + 1) * cw, :] = arr
        bpy.data.images.remove(img_v)
        os.remove(vp)

    strip = bpy.data.images.new("StripOut", width=cw * 4, height=ch, alpha=False)
    strip.colorspace_settings.name = "sRGB"
    strip.pixels.foreach_set(strip_buf.ravel())
    strip.filepath_raw = out_png
    strip.file_format = "PNG"
    strip.save()
    print(f"[Turntable] Sauvegardé {out_png} ({cw * 4}x{ch})")


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if len(args) < 2:
        print("Usage: blender -b -P turntable.py -- <model.glb> <out.png>")
        sys.exit(1)
    render_turntable(args[0], args[1])
