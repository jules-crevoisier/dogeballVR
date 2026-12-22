"""Studio de contrôle des mains. Lancer avec Python Blender et bpy."""
from pathlib import Path
import sys
import bpy
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
from paumes import creer, pose

out = Path.home() / 'Documents/Dogeball-Studio/Mains'
out.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
rigdata = bpy.data.armatures.new('Paumes')
rig = bpy.data.objects.new('Paumes',rigdata)
sc.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig
rig.select_set(True)
bones = {}
def add_bone(name,start,end,parent):
    bones[name]=(start,end,parent)
def bind(obj,name):
    obj.parent=rig
    g=obj.vertex_groups.new(name=name)
    g.add(list(range(len(obj.data.vertices))),1.0,'REPLACE')
    mod=obj.modifiers.new('Articulations','ARMATURE')
    mod.object=rig

frames={}
for s in (1,-1):
    pt=Vector((.09*s,0,.097))
    axe=Vector((0,0,-1))
    avant=Vector((-.975*s,-.22,0)).normalized()
    if s==-1:
        avant=Vector((-.72,-.70,0)).normalized()
    if '--balle' in sys.argv:
        dorsal=Vector((s*-.78,-.56,-.30)).normalized()
        axe=Vector((s*-.28,.12,.87))
        axe=(axe-dorsal*axe.dot(dorsal)).normalized()
        avant=s*axe.cross(dorsal)
        pt=dorsal*.14-axe*.077-avant*.001
    frames['Hand.'+('L' if s==1 else 'R')]=avant
    add_bone('Hand.'+('L' if s==1 else 'R'),pt,pt+axe*.091,None)
    creer(s,pt,axe,avant,add_bone,bind,'--leger' not in sys.argv)
bpy.ops.object.mode_set(mode='EDIT')
for name,(a,b,par) in bones.items():
    eb=rigdata.edit_bones.new(name)
    eb.head,eb.tail=a,b
    if par:
        eb.parent=rigdata.edit_bones[par]
    else:
        eb.align_roll(frames[name])
bpy.ops.object.mode_set(mode='OBJECT')
print(len(bones),sum(len(ob.data.loop_triangles) for ob in sc.objects if ob.type=='MESH')//2,'triangles / main')
if '--index' in sys.argv:
    pose(rig,1,grip=.96)
    pose(rig,-1,index=.89)
elif '--balle' not in sys.argv and '--save' in sys.argv:
    # Séquence de diagnostic manipulable dans Blender. Aucun clip en jeu.
    markers = [(1,'Au repos',0,0,0),(24,'Index',1,0,0),
               (48,'Poignée',0,1,0),(72,'Poing',1,1,0),
               (96,'Repos',0,0,0),(120,'Prise 120 mm',0,0,1),
               (144,'Relâchement',0,0,0)]
    sc.frame_start=1
    sc.frame_end=144
    sc.render.fps=24
    for frame,legend,index,grip,hold in markers:
        sc.timeline_markers.new(legend,frame=frame)
        for side in (-1,1):
            pose(rig,side,index=index,grip=grip,tenue=hold)
        for pb in rig.pose.bones:
            if pb.name.startswith('Hand.'):
                continue
            if pb.rotation_quaternion.w<0:
                pb.rotation_quaternion.negate()
            pb.keyframe_insert(data_path='rotation_quaternion',frame=frame,group=pb.name)
    rig.animation_data.action.name='Contrôle des 30 articulations'
    sc.frame_set(1)
if '--balle' in sys.argv:
    pose(rig,1,tenue=1)
    pose(rig,-1,tenue=1)
    bpy.context.view_layer.update()
    deps=bpy.context.evaluated_depsgraph_get()
    for hand in ('.L','.R'):
        contacts={}
        for ob in sc.objects:
            if ob.type!='MESH': continue
            name=ob.vertex_groups[0].name
            if not name.endswith(hand): continue
            surf=ob.evaluated_get(deps).data
            contacts[name]=round(min(v.co.length for v in surf.vertices)*1e3-120,2)
        print(contacts)
    source=out.parent/'Balle'/'Core.blend'
    with bpy.data.libraries.load(str(source),link=False) as (available,sel):
        sel.objects=['Core']
    balle=sel.objects[0]
    sc.collection.objects.link(balle)
    balle.rotation_euler=(.1,.0,-.52)


def orient(obj, target=(0,0,0)):
    obj.rotation_euler=(Vector(target)-obj.location).to_track_quat('-Z','Y').to_euler()
def lumiere(pt,width,pow,col):
    ob=bpy.data.lights.new('Softbox','AREA')
    ob.energy=pow
    ob.shape='DISK'
    ob.color=col
    ob.size=width
    obj=bpy.data.objects.new(ob.name,ob)
    sc.collection.objects.link(obj)
    obj.location=pt
    orient(obj)
lumiere((-.35,-.28,.25),.38,4.,(1,.919,.828))
lumiere((.26,-.32,.08),.22,.7,(.78,.9,1))
lumiere((.1,.22,.21),.26,6.,(.92,.97,1))
lumiere((.0,-.07,-.32),.30,.3,(.97,.98,1))
cam=bpy.data.cameras.new('Studio')
obj=bpy.data.objects.new('Studio',cam)
sc.collection.objects.link(obj)
obj.location=(0,-1,.15) if '--balle' in sys.argv else (0,-1,.035)
orient(obj)
cam.type='ORTHO'
cam.ortho_scale=.45 if '--balle' in sys.argv else .375
cam.clip_start=.01
sc.camera=obj
sc.world=bpy.data.worlds.new('Studio blanc')
sc.world.color=(.33,.38,.43)
sc.render.engine='CYCLES'
sc.cycles.samples=6 if '--vite' in sys.argv else 24
sc.cycles.max_bounces=4
sc.cycles.use_denoising=True
sc.render.threads_mode='FIXED'
sc.render.threads=5
sc.render.resolution_x=1440
sc.render.resolution_y=1000
sc.render.resolution_percentage=60 if '--vite' in sys.argv else 100
sc.view_settings.view_transform='AgX'
sc.view_settings.look='AgX - Medium High Contrast'
bp='Index' if '--index' in sys.argv else 'Prise' if '--balle' in sys.argv else 'Paumes'
if '--leger' in sys.argv:
    bp+='-LOD'
sc.render.filepath=str(out/(bp+'.png'))
if '--save' in sys.argv:
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == 'VIEW_3D':
                space=area.spaces.active
                space.clip_start=.001
                space.region_3d.view_distance=.43
                space.region_3d.view_perspective='CAMERA'
                space.overlay.show_overlays=False
                space.shading.color_type='MATERIAL'
                space.shading.show_cavity=True
    sc.render.filepath='//'+bp+'.png'
    bpy.ops.wm.save_as_mainfile(filepath=str(out/(bp+'.blend')))
    sc.render.filepath=str(out/(bp+'.png'))
if '--sans-rendu' not in sys.argv:
    bpy.ops.render.render(write_still=True)
