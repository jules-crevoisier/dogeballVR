"""Verrière pour deux yeux. Conserver les volumes et l'occlusion précalculée,
retirer les faces extérieures invisibles, séparer les travées pour le culling."""
from collections import defaultdict
from pathlib import Path
import sys
import bpy
sys.path.insert(0,str(Path(__file__).parent))
import studio as h
import gare as g

def group(x,y,z):
    if abs(x)<2.65 and -8.97<y<-7.4 and z>3.32:
        return 'SupportChrono'
    if z<-.05:
        return 'Parvis'
    if abs(y)>11.55 and abs(x)<11.46:
        return 'Portail' + ('Nord' if y>0 else 'Sud')
    if z>5.28 and abs(x)<11.79:
        return 'Nef' + ('Avant' if y>4 else 'Arriere' if y<-4 else 'Centre')
    side='Est' if x>0 else 'Ouest'
    return side+('Nord' if y>4 else 'Sud' if y<-4 else 'Centre')

def visible(face):
    # Volume de tous les points de vue accessibles au casque. Le public peut
    # s'avancer d'un mètre dans la loge, de même que les joueurs sur le balcon.
    n=face.normal
    x,y,z=face.center
    return ((8.5 if n.x>=0 else -8.5)-x)*n.x + ((6.2 if n.y>=0 else -11.54)-y)*n.y + ((6.92 if n.z>=0 else -.10)-z)*n.z >= -.005

def build():
    g.station(export=False,portable=True)
    obj=h.localmesh('Structure',ao=True)
    base=obj.data
    cols=base.color_attributes['Surface']
    faces=defaultdict(list)
    for f in base.polygons:
        if f.area>1e-8 and visible(f):
            faces[group(*f.center)].append(tuple(f.vertices))
    assert len(faces['SupportChrono'])>40
    total=0
    for name,batch in sorted(faces.items()):
        ids=dict.fromkeys(v for face in batch for v in face)
        index={v:i for i,v in enumerate(ids)}
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata([base.vertices[v].co for v in ids],[],[tuple(index[i] for i in face) for face in batch])
        mesh.update()
        attr=mesh.color_attributes.new(name='Surface',type='BYTE_COLOR',domain='POINT')
        mesh.color_attributes.active_color=attr
        mesh.color_attributes.render_color_index=0
        for v,i in index.items():attr.data[i].color=cols.data[v].color
        part=bpy.data.objects.new(name,mesh)
        bpy.context.collection.objects.link(part)
        total+=sum(len(f)-2 for f in batch)
    bpy.data.objects.remove(obj,do_unlink=True)
    bpy.data.meshes.remove(base)
    print('Version Quest',len(faces),'groupes',total,'triangles')
    h.save('verriere-vr')

if __name__=='__main__':build()
