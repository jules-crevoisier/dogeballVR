"""Intercepteur, variante de portée 545 mm entre épaule et poignet.
Exécuter avec le Python de Blender 4.3 et bpy. Le générateur ne modifie ni
robot.py ni les sorties de l'Intercepteur original.
"""
import os
import sys
import json
import struct
from pathlib import Path
import bpy
from mathutils import Vector

HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
STUDIO=Path.home()/'Documents/Dogeball-Studio'
OUT=STUDIO/'Court'
os.environ['SPRINT']=str(OUT)
sys.argv.append('vr')
import robot

assert robot.out.resolve()==(OUT/'Robot').resolve()
build_arm=robot.arm


def compact(s,ext):
    nb,np=len(robot.bones),len(robot.parts)
    build_arm(s,ext)
    upper,fore=robot.bones[nb:nb+2]
    a,b,c=upper[1],upper[2],fore[2]
    u,v=b-a,c-b
    de=u.normalized()*(.290-u.length)
    dw=v.normalized()*(.255-v.length)
    # Les rotules restent circulaires. Réduire uniquement la portée des
    # carénages entre les colliers métalliques du coude et du poignet.
    def delta(name,p):
        if name==upper[0]:
            return de*max(0.,min(1.,((p-a).dot(u.normalized())-.109)/.136))
        if name==fore[0]:
            return de+dw*max(0.,min(1.,((p-b).dot(v.normalized())-.077)/.151))
        return de+dw
    for ob,name in robot.parts[np:]:
        assert ob.matrix_world==robot.I
        for vert in ob.data.vertices:
            vert.co+=delta(name,vert.co)
        ob.data.update()
    for i in range(nb,len(robot.bones)):
        name,p,q,parent=robot.bones[i]
        robot.bones[i]=(name,p+delta(name,p),q+delta(name,q),parent)
    bones={name:(p,q) for name,p,q,_ in robot.bones[nb:]}
    for part,size in [('UpperArm',.290),('Forearm',.255),('Hand',.091)]:
        p,q=bones[part+ext]
        assert abs((q-p).length-size)<1.e-6
    assert (bones['Forearm'+ext][0]-bones['UpperArm'+ext][1]).length<1.e-6
    assert (bones['Hand'+ext][0]-bones['Forearm'+ext][1]).length<1.e-6


def verify():
    dest=robot.out/'Intercepteur.glb'
    with dest.open('rb') as f:
        _,_,_,ns,_=struct.unpack('<4sIII4s',f.read(20))
        doc=json.loads(f.read(ns))
    assert len(doc['skins'][0]['joints'])==47
    nodes={n['name']:n for n in doc['nodes']}
    for suffix in ('_l','_r'):
        upper=Vector(nodes['lowerarm'+suffix]['translation']).length
        lower=Vector(nodes['hand'+suffix]['translation']).length
        print(suffix,upper,lower,upper+lower)
        assert abs(upper-.29)+abs(lower-.255)<1.e-5
    print(dest)


if __name__=='__main__':
    robot.arm=compact
    robot.start()
    verify()
