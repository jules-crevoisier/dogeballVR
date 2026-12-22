"""Gants VR. Depuis le Python Blender 4.3 : python paumes_quest.py.
Une main skinnée de 16 os et deux carters rigides indépendants par côté.
Les axes des carters sont ceux des os, +Y le long du membre après export.
"""
from pathlib import Path
import math
import sys
import bpy
from mathutils import Vector
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
import court
from court import robot as r

OUTPUT=HERE.parents[2]/'assets'/'studio'


def join(objs,name):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objs:
        ob.select_set(True)
    r.sc.view_layers[0].objects.active=objs[0]
    bpy.ops.object.join()
    target=bpy.context.object
    target.name=name
    return target


def hand(s,side):
    r.bones.clear()
    r.parts.clear()
    court.compact(s,'.'+side)
    _,wrist,_,_=r.bones[2]
    all_parts=r.parts[:]
    pairs=[]
    for (name,a,b,_),label in zip(r.bones[:2],('Bras','AvantBras')):
        direction=(b-a).normalized()
        lateral=direction.cross(-r.Y).normalized()
        top=lateral.cross(direction).normalized()
        objs=[ob for ob,k in all_parts if k==name]
        ob=join(objs,label)
        for vert in ob.data.vertices:
            p=vert.co-a
            vert.co=Vector((p.dot(lateral),-p.dot(top),p.dot(direction)))
        ob.data.update()
        pairs.append(ob)
    parts=[(ob,n) for ob,n in all_parts if not n.startswith(('UpperArm','Forearm'))]
    r.parts[:]=parts
    for ob,n in parts:
        for vert in ob.data.vertices:
            vert.co-=wrist
        ob.data.update()
    r.bones[:]=[(k,a-wrist,b-wrist,None if k.startswith('Hand') else parent)
                for k,a,b,parent in r.bones[2:]]
    rig=r.rigging()
    glove=join([ob for ob,n in parts],'Main')
    for b in rig.data.bones:
        b.name=r.nameVR(b.name)
    bpy.context.view_layer.update()
    assert len(rig.data.bones)==16
    for ob in [*pairs,rig,glove]:
        ob.select_set(True)
    print('Triangles',sum(len(ob.data.loop_triangles) for ob in [*pairs,glove]))
    bpy.ops.export_scene.gltf(filepath=str(OUTPUT/('Paume-'+side+'.glb')),export_format='GLB',use_selection=True,
                              export_yup=True,export_animations=False,export_all_influences=False,export_skins=True,
                              export_cameras=False,export_lights=False,export_apply=True)
    for ob in [*pairs,glove,rig]:
        bpy.data.objects.remove(ob,do_unlink=True)


if __name__=='__main__':
    OUTPUT.mkdir(exist_ok=True)
    hand(1,'L')
    hand(-1,'R')
