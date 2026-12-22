"""Blender → Godot 4.3. Poses des doigts calculées sur le rig réellement exporté.

python paumes_vr.py robot.blend --glb robot.glb --out Paumes.json
ou, dans le script d'export Blender, avant de quitter :
    paumes_vr.exporter(rig, json_path, rayon=.12, glb=glb_path)

Dans le JSON, poses.<nom> contient les rotations LOCALES absolues (X, Y, Z, W)
attendues par Skeleton3D.set_bone_pose_rotation. Les axes locaux des articulations
ne subissent pas la permutation Blender Z-up → glTF Y-up des coordonnées monde.
Les deltas sont postmultipliés au repos, jamais aux poses de la trame précédente.
"""
from pathlib import Path
import argparse
import json
import struct
import sys
import bpy
from mathutils import Quaternion, Vector
import paumes

POSES = {
    'repos': (0,0,0),
    'index': (1,0,0),
    'grip': (0,1,0),
    'poing': (1,1,0),
    'tenue': (0,0,1),
}


def _nom(raw):
    return raw.lower().replace('.', '_')


def _q(q):
    return [round(f,8) for f in (q.x, q.y, q.z, q.w)]


def _match_glb(path, rest):
    with open(path,'rb') as f:
        magic,version,length,size,kind=struct.unpack('<4sIII4s', f.read(20))
        if (magic,version,kind)!=(b'glTF',2,b'JSON'):
            raise ValueError('Fichier GLB 2.0 attendu')
        nodes=json.loads(f.read(size).decode('utf8'))['nodes']
    by_name={_nom(node.get('name','')):node for node in nodes}
    worst=0
    for name,q in rest.items():
        node=by_name[name]
        if 'matrix' in node:
            raise ValueError('Rotation glTF attendue au format TRS sur '+name)
        other=node.get('rotation',[0,0,0,1])
        delta=min(sum((a-s*b)**2 for a,b in zip(q,other))**.5 for s in (-1,1))
        worst=max(delta,worst)
        if delta>.00005:
            raise ValueError('Rotation locale de repos incompatible sur '+name)
    print('GLB : %d articulations vérifiées, écart quaternion maximal %.8g' % (len(rest),worst))


def exporter(armature, sortie, rayon=.12, glb=None):
    if armature.mode!='OBJECT':
        raise ValueError('Passer en mode objet avant de calculer les poses')
    poses, deltas, hands={}, {}, {}
    controlled = {}
    for s, suffix in ((1,'.L'),(-1,'.R')):
        hand=armature.data.bones[paumes._key(armature,'Hand'+suffix)]
        frame=paumes._frame_from_rig(armature,s,suffix)
        axes=hand.matrix_local.to_3x3().inverted() @ frame
        hands[_nom(hand.name)] = {
            'fingers':list(axes.col[1]),
            'thumb':list(axes.col[2]),
            'palm':list(-axes.col[0]),
            'ball_center_m':list(axes @ Vector((-rayon-.020,.077,.001))),
        }
        for d in paumes.DIGITS:
            for j in (1,2,3):
                raw=paumes._key(armature,'%s.%02d%s' % (d,j,suffix))
                controlled[_nom(raw)]=armature.pose.bones[raw]
    original=[(pb,pb.rotation_mode,pb.matrix_basis.copy()) for pb in controlled.values()]
    try:
        for name,(index,grip,hold) in POSES.items():
            for s in (-1,1):
                paumes.pose(armature,s,index=index,grip=grip,tenue=hold,rayon=rayon)
            poses[name]={}
            deltas[name]={}
            for key, pb in controlled.items():
                bone=pb.bone
                rest=(bone.parent.matrix_local.inverted() @ bone.matrix_local).to_quaternion()
                delta=pb.rotation_quaternion.normalized()
                if delta.w<0:
                    delta.negate()
                poses[name][key]=_q((rest @ delta).normalized())
                deltas[name][key]=_q(delta)
    finally:
        for pb, mode, mat in original:
            pb.rotation_mode=mode
            pb.matrix_basis=mat
        bpy.context.view_layer.update()
    if glb is not None:
        _match_glb(glb, poses['repos'])
    data={'version':1,'quaternion':'xyzw','space':'parent_local','radius_m':rayon,
          'hands':hands, 'poses':poses, 'deltas':deltas}
    path=Path(sortie)
    path.parent.mkdir(exist_ok=True,parents=True)
    path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
    return data


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('blend', type=Path)
    parser.add_argument('--glb', type=Path)
    parser.add_argument('--out',type=Path)
    parser.add_argument('--rayon',type=float,default=.12)
    opts=parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else sys.argv[1:])
    bpy.ops.wm.open_mainfile(filepath=str(opts.blend.resolve()),use_scripts=False)
    rig=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE' and
             ('Hand.L' in o.data.bones or 'hand_l' in o.data.bones))
    out=opts.out or opts.blend.with_name('Paumes.json')
    exporter(rig,out,opts.rayon,opts.glb)
    print('5 poses x 30 articulations :', out)


if __name__=='__main__':
    main()
