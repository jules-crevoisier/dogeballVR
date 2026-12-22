"""Macro loop for the animated Kinetic.blend. Render with Blender 4.3."""
from pathlib import Path
from math import radians
import bpy
import sys
import os
from mathutils import Vector

OUT=Path(os.environ.get("CORE_OUTPUT", Path.home() / "Documents" / "Dogeball-Studio" / "Balle"))
bpy.ops.wm.open_mainfile(filepath=str(OUT/"Kinetic.blend"))
scene=bpy.context.scene
root=bpy.data.objects["Kinetic"]
camera=scene.camera
scene.render.use_persistent_data=True
scene.render.resolution_x=scene.render.resolution_y=720
scene.cycles.samples=10
scene.cycles.use_adaptive_sampling=False
if scene.cycles.device=='GPU':
    prefs=bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type='OPTIX'
    devices=prefs.get_devices_for_type('OPTIX')
    for d in devices:d.use=(d.type=='OPTIX')
    if not any(d.use for d in devices):
        scene.cycles.device='CPU'
        scene.cycles.denoiser='OPENIMAGEDENOISE'

# Preserve the lighting reflectors; a dark floor lets the blue core stand out.
mat=bpy.data.materials['Studio'].node_tree.nodes['Principled BSDF']
mat.inputs['Base Color'].default_value=(.022,.028,.034,1)
mat.inputs['Roughness'].default_value=.56

bpy.data.lights['Dos'].energy=5.1
bpy.data.lights['Cyclo'].energy=2.8
scene.world.node_tree.nodes["Background"].inputs[1].default_value=.235
for frame, yaw, pitch, focal, aim in [
        (1,0,0,158,-.013),
        (16,8,0,159,-.013),
        (49,45,-4.5,179,-.001),
        (72,51,-5.7,359,0),
        (101,55,-5.1,383,.001),
        (134,48,-3.3,207,-.003),
        (169,14,-.5,158,-.013),
        (181,0,0,158,-.013)]:
    root.rotation_euler=(radians(pitch),0,radians(-yaw))
    root.keyframe_insert(data_path="rotation_euler",frame=frame)
    camera.rotation_euler=(Vector((0,0,aim))-camera.location).to_track_quat('-Z','Y').to_euler()
    camera.keyframe_insert(data_path="rotation_euler",frame=frame)
    camera.data.lens=focal
    camera.data.keyframe_insert(data_path='lens',frame=frame)

if '--preview' in sys.argv:
    for frame in (1,48,90,109):
        scene.frame_set(frame)
        scene.render.filepath=str(OUT/f"Kinetic-charge-{frame:03d}.png")
        bpy.ops.render.render(write_still=True)
else:
    scene.render.image_settings.file_format='FFMPEG'
    scene.render.ffmpeg.format='MPEG4'
    scene.render.ffmpeg.codec='H264'
    scene.render.ffmpeg.constant_rate_factor='HIGH'
    scene.render.ffmpeg.ffmpeg_preset='GOOD'
    scene.render.filepath=str(OUT/'Kinetic-rotation.mp4')
    bpy.ops.render.render(animation=True)

