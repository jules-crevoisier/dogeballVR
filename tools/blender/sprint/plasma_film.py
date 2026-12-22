"""Rendu d'une boucle du mécanisme, sans modifier la coque ni le .blend."""
import sys
import os
from pathlib import Path
import bpy
out=Path(os.environ.get("SPRINT",Path.home()/"Documents"/"Dogeball-Studio"))/"Balle"
bpy.ops.wm.open_mainfile(filepath=str(out/"Plasma.blend"),use_scripts=False)
sc=bpy.context.scene
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type='OPTIX'
    dev=prefs.get_devices_for_type('OPTIX')
    for d in dev:
        d.use=d.type=='OPTIX'
    if any(d.use for d in dev):
        sc.cycles.device='GPU'
except (RuntimeError,TypeError):
    pass
sc.render.use_persistent_data=True
sc.render.resolution_percentage=100
sc.frame_set(1)
if '--image' in sys.argv:
    sc.render.resolution_x=sc.render.resolution_y=1440
    sc.cycles.samples=32
    sc.render.filepath=str(out/'Plasma.png')
    bpy.ops.render.render(write_still=True)
if '--film' in sys.argv:
    sc.cycles.samples=7
    sc.render.resolution_x=sc.render.resolution_y=768
    sc.frame_start=1
    sc.frame_end=90
    sc.render.fps=30
    sc.render.image_settings.file_format='FFMPEG'
    sc.render.ffmpeg.format='MPEG4'
    sc.render.ffmpeg.codec='H264'
    sc.render.ffmpeg.constant_rate_factor='HIGH'
    sc.render.ffmpeg.ffmpeg_preset='GOOD'
    sc.render.filepath=str(out/'Plasma-rotation.mp4')
    bpy.ops.render.render(animation=True)
