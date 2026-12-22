"""Scène de travail Blender des trois ensembles et des deux athlètes."""
import os,sys,bpy,math
from pathlib import Path
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).parent))
import studio as h
base=h.SOURCE
models=Path(os.environ.get("H10OUT",Path(__file__).resolve().parents[3]/".scratch"/"Duo"))
h.reset()
bpy.context.preferences.filepaths.save_version=0
def append(path,part):
    with bpy.data.libraries.load(str(path)) as (src,dst):
        dst.objects=src.objects[:]
    c=bpy.data.collections.new(part)
    bpy.context.scene.collection.children.link(c)
    for ob in dst.objects:
        if ob is not None:c.objects.link(ob)
    return c
m=bpy.data.materials.new('Fonderie et peinture')
m.use_nodes=True
p=m.node_tree.nodes.get('Principled BSDF')
p.inputs['Roughness'].default_value=.44
attr=m.node_tree.nodes.new('ShaderNodeVertexColor');attr.layer_name="Surface"
attr.location=(-435,180)
m.node_tree.links.new(attr.outputs["Color"],p.inputs['Base Color'])
for asset in ['piste','verriere','service']:
    group=append(base/(asset+'.blend'),asset.title())
    if asset=='service':
        stand=group
        group.hide_render=True
        group.hide_viewport=True
    for item in group.objects:
        if asset=='service':item.location=(0,-1.13,1.52)
        if item.type=='MESH':
            item.data.materials.clear()
            item.data.materials.append(m)
for side,athlete in [(-1,'Relais'),(1,'Sillage')]:
    group=append(models/(athlete+'.blend'),athlete)
    for ob in group.objects:
        if ob.type=='ARMATURE':
            ob.location=(side*1.35,-side*.12,0)
            ob.rotation_euler.z=math.pi+side*.62
group=append(models/'Fleche-10.blend','Ballon')
for item in group.objects:
    item.location=(0,0,1.22)
    if item.type=='MESH':
        display_ball=item.copy()
        display_ball.name='Flèche 10 • Présentoir'
        display_ball.location=(0,-1.13,1.532)
        display_ball.rotation_euler=(-.111,0,-.25)
        display_ball.scale=Vector((.204/.09,)*3)
        stand.objects.link(display_ball)
sc=bpy.context.scene
sc.render.engine="CYCLES"
sc.cycles.samples=24
sc.render.resolution_x=1920;sc.render.resolution_y=1080;sc.render.resolution_percentage=100
world=bpy.data.worlds.new("Crépuscule")
world.use_nodes=True
world.node_tree.nodes["Background"].inputs[0].default_value=(.24,.39,.66,1)
world.node_tree.nodes["Background"].inputs[1].default_value=.64
sc.world=world
def aim(obj,p):
    obj.rotation_euler=(Vector(p)-obj.location).to_track_quat('-Z','Y').to_euler()
for pos,col,pow,size in [((-8,2,4.7),(1.,.51,.18),1700,4.5),((6,3,7),(.31,.53,1.),1880,5),((0,-3,4),(1.,.84,.62),265,4)]:
    bpy.ops.object.light_add(type='AREA',location=pos)
    lamp=bpy.context.object
    lamp.data.energy=pow;lamp.data.color=col;lamp.data.size=size
    aim(lamp,(0,0,1))
bpy.ops.object.camera_add(location=(0,-2.62,.76))
cam=sc.camera=bpy.context.object
cam.data.lens=23.5
aim(cam,(0,0,1.053))
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            view=area.spaces.active
            view.shading.color_type='VERTEX'
            view.overlay.show_overlays=False
            view.region_3d.view_perspective='CAMERA'
bpy.ops.wm.save_as_mainfile(filepath=str(models/'Halle10.blend'),compress=True)
