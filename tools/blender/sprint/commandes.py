"""Ajouter des contrôles Blender à Intercepteur.blend, sans toucher à l'export VR.

Depuis le dossier du script, avec le Python disposant de bpy 4.3 :
    python commandes.py
$SPRINT peut désigner la racine du dossier de rendus Dogeball-Studio.
"""
import math
import os
from pathlib import Path
import sys
import bpy
from mathutils import Vector, Matrix

sys.path.insert(0,str(Path(__file__).resolve().parent))
import paumes

BASE = Path(os.environ.get('SPRINT',Path.home()/'Documents/Dogeball-Studio'))/'Robot'
SOURCE, DEST = BASE/'Intercepteur.blend', BASE/'Pilote.blend'
I = Matrix.Identity(3)
X, Y, Z = Vector((1,0,0)), Vector((0,1,0)), Vector((0,0,1))
LEFT, RIGHT, GOLD = (.01,.65,.76,1), (1,.23,.03,1), (.98,.59,.08,1)
GUIDE = """PILOTE  /  MANIPULATION DU MANNEQUIN

Mode Objet. Sélectionner une commande puis utiliser G pour déplacer,
R pour tourner. X, Y ou Z verrouille la manipulation sur un axe.

Anneau au poignet     G et R pilotent la main. Le coude suit.
Losange côté coude    G règle la direction du pli.
Cible devant la tête  G déplace le point de regard.
Ellipse à la taille   G et R pilotent le bassin. Les pieds restent en appui.
Anneau à la cheville  G et R pilotent le pied.
Losange côté genou    G règle la direction du pli.

Gauche anatomique .L, droite anatomique .R.
Les os conservent leurs longueurs. Une cible hors de portée tend le membre.

Doigts
Sélectionner Poignet.L ou Poignet.R. Propriétés de l'objet >
Propriétés personnalisées. Valeurs continues de 0 à 1.
Index   pression de la gâchette haute
Grip    pression de la poignée latérale
Tenue   contact avec un ballon de rayon 120 mm

Réinitialisation
Alt G efface le déplacement. Alt R efface la rotation.
Pour toute la pose, A puis Alt G puis Alt R et remettre les valeurs
des doigts à zéro. Le fichier ne contient aucune animation imposée.

Le squelette et les objets de studio sont masqués dans la vue de travail.
Ils restent dans la scène. Les guides sont exclus des rendus.
"""


def update():
    bpy.context.view_layer.update()


def line_art(kind):
    pts, edges = [], []
    def line(*points):
        i=len(pts)
        pts.extend(points)
        edges.extend([(j,j+1) for j in range(i,len(pts)-1)])
    def ring(u,v,c=Vector(),n=40):
        i=len(pts)
        line(*(c + math.cos(math.tau*j/n)*u + math.sin(math.tau*j/n)*v for j in range(n)))
        edges.append((len(pts)-1,i))
    if kind=='Poignet':
        ring(.066*X,.066*Z)
        ring(.063*X,.063*Z)
        line(-.016*X+.064*Z,.085*Z,.016*X+.064*Z)
        for side in (-1,1):
            d=side*.056*X
            line(d,d+.095*Y,d*.72+.118*Y)
    elif kind=='Cheville':
        ring(.105*X,.135*Y,-.038*Y)
        line(-.026*X-.17*Y,-.205*Y,.026*X-.17*Y)
    elif kind=='Point de regard':
        ring(.066*X,.066*Z)
        ring(.021*X,.021*Z)
        for d in (X,-X,Z,-Z):
            line(.033*d,.085*d)
    elif kind=='Centre du bassin':
        ring(.236*X,.158*Y)
        ring(.236*X,.158*Y,.013*Z)
        for d in (.236*X,-.236*X,.158*Y,-.158*Y):
            line(d,d+.013*Z)
    else:
        for i in (-1,1):
            for j in (-1,1):
                line(i*.052*X,j*.052*Y)
                line(i*.052*X,j*.052*Z)
                line(i*.052*Y,j*.052*Z)
    return pts, edges


def control(collection, kind, suffix, at, orient=I, local=False):
    key=kind+suffix
    pts,edges=line_art(kind)
    if not local:
        pts=[orient.inverted() @ v for v in pts]
    me=bpy.data.meshes.new(key)
    me.from_pydata(pts,edges,[])
    obj=bpy.data.objects.new(key,me)
    collection.objects.link(obj)
    obj.delta_location=at
    obj.delta_rotation_euler=orient.to_euler()
    obj.hide_render=True
    obj.display_type='WIRE'
    obj.show_in_front=True
    obj.color=LEFT if suffix=='.L' else RIGHT if suffix=='.R' else GOLD
    obj.lock_scale=(True,True,True)
    if kind in ('Coude','Genou','Point de regard'):
        obj.lock_rotation=(True,True,True)
    return obj


def copy_rot(pb, ctrl):
    con=pb.constraints.new('COPY_ROTATION')
    con.name='Orientation absolue'
    con.target=ctrl
    con.owner_space=con.target_space='WORLD'


def flex(rig,s,ctl):
    # Fonctions simples Blender, sans script à autoriser lors de l'ouverture.
    suffix='.L' if s==1 else '.R'
    for k,desc in (('Index','Gâchette haute'),('Grip','Poignée latérale'),
                   ('Tenue','Enroulement autour du ballon de 120 mm de rayon')):
        ctl[k]=0.0
        ctl.id_properties_ui(k).update(min=0.,max=1.,soft_min=0.,soft_max=1.,
                                      default=0.,description=desc)
    fingers=[d+'.%02d'%j+suffix for d in paumes.DIGITS for j in (1,2,3)]
    def sample(index,grip,hold):
        paumes.pose(rig,s,index=index,grip=grip,tenue=hold)
        result={}
        for name in fingers:
            q=rig.pose.bones[name].rotation_quaternion.normalized()
            if q.w<0:
                q.negate()
            result[name]=q
        return result
    closed=sample(1,1,0)
    held=sample(0,0,1)
    sample(0,0,0)
    for name in fingers:
        pb=rig.pose.bones[name]
        squeeze='i' if name.startswith('Index') else '(.4*i+.6*g)' if name.startswith('Thumb') else 'g'
        q=closed[name]
        angle=math.atan2(Vector(q[1:]).length,q.w)
        axis=Vector(q[1:]).normalized()
        for k in range(4):
            curve=pb.driver_add('rotation_quaternion',k)
            drv=curve.driver
            drv.type='SCRIPTED'
            for var,prop in (('i','Index'),('g','Grip'),('h','Tenue')):
                if var not in squeeze and var!='h':
                    continue
                v=drv.variables.new()
                v.name=var
                v.type='SINGLE_PROP'
                v.targets[0].id=ctl
                v.targets[0].data_path='["'+prop+'"]'
            free=f'cos({angle:.9f}*{squeeze})' if k==0 else f'{axis[k-1]:.9f}*sin({angle:.9f}*{squeeze})'
            drv.expression=f'(1-h)*{free}+h*({held[name][k]:.9f})'
            assert drv.is_simple_expression
    return closed,held


def limb(rig,collection,s,arm):
    suffix='.L' if s==1 else '.R'
    chain,end,gizmo,bend = ('Forearm','Hand','Poignet','Coude') if arm else ('Shin','Foot','Cheville','Genou')
    pb=rig.pose.bones[chain+suffix]
    extremity=rig.pose.bones[end+suffix]
    a,b,c=pb.parent.head.copy(),pb.head.copy(),pb.tail.copy()
    axis=(c-a).normalized()
    pole=(b-a-axis.dot(b-a)*axis).normalized()
    guide=b+pole*(.36 if arm else .42)
    # La projection du coude de repos détermine le plan de flexion et son
    # décalage autour de l'axe du bras. Les deux côtés conservent leur roll.
    px=(c-a).cross(guide-a).cross(b-a).normalized()
    x=pb.parent.x_axis
    angle=-math.atan2(pb.parent.y_axis.dot(x.cross(px)),x.dot(px))
    target=control(collection,gizmo,suffix,c,extremity.matrix.to_3x3().normalized(),local=arm)
    helper=control(collection,bend,suffix,guide)
    ik=pb.constraints.new('IK')
    ik.name='Flexion à deux segments'
    ik.target=target
    ik.pole_target=helper
    ik.pole_angle=angle
    ik.chain_count=2
    ik.use_tail=True
    ik.use_stretch=False
    ik.iterations=192
    copy_rot(extremity,target)
    return target,helper


def build(rig):
    ctrl=bpy.data.collections.new('01 · Commandes')
    bpy.context.scene.collection.children.link(ctrl)
    controls={}
    tests={}
    for s in (-1,1):
        for arm in (True,False):
            ctl,pole=limb(rig,ctrl,s,arm)
            controls[ctl.name]=ctl
            controls[pole.name]=pole
            if arm:
                tests[s]=flex(rig,s,ctl)
    head=rig.pose.bones['Head']
    gaze=control(ctrl,'Point de regard','',head.head+head.z_axis*1.72)
    tr=head.constraints.new('DAMPED_TRACK')
    tr.name='Direction du regard'
    tr.target=gaze
    tr.track_axis='TRACK_Z'
    pelvis=rig.pose.bones['pelvis']
    hip=control(ctrl,'Centre du bassin','',pelvis.head,pelvis.matrix.to_3x3().normalized())
    loc=pelvis.constraints.new('COPY_LOCATION')
    loc.target=hip
    copy_rot(pelvis,hip)
    controls[gaze.name]=gaze
    controls[hip.name]=hip
    update()
    return controls,tests


def check(rig,controls,rest,tests):
    def rest_error():
        err=max(max((pb.head-rest[pb.name][0]).length,(pb.tail-rest[pb.name][1]).length)
                for pb in rig.pose.bones)
        print('Rest error mm',err*1000)
        assert err<.00001
    def goal_error():
        for suffix in ('.L','.R'):
            for ctrl,name in (('Poignet','Hand'),('Cheville','Foot')):
                ob=controls[ctrl+suffix]
                pb=rig.pose.bones[name+suffix]
                actual=rig.matrix_world @ pb.matrix
                error=(actual.translation-ob.matrix_world.translation).length
                rot=max((actual.to_3x3().col[i]-ob.matrix_world.to_3x3().col[i]).length for i in range(3))
                print(name+suffix,'mm',round(error*1000,6),'orientation',round(rot,7))
                assert error<.0001 and rot<.0001
    rest_error()
    goal_error()
    for s in (1,-1):
        suffix='.L' if s==1 else '.R'
        wrist=controls['Poignet'+suffix]
        wrist.location=(-.135*s,-.30,.40)
        wrist.rotation_euler=(.3,-.25*s,.23*s)
        foot=controls['Cheville'+suffix]
        foot.location=(.05*s,-.155,.10)
        foot.rotation_euler=(.04,.02,-.1*s)
        controls['Coude'+suffix].location=(s*.15,0,-.15)
        controls['Genou'+suffix].location=(s*.08,0,0)
    controls['Centre du bassin'].location=(0,0,-.06)
    controls['Point de regard'].location=(.31,.1,.18)
    update()
    goal_error()
    head=rig.pose.bones['Head']
    assert head.z_axis.dot((controls['Point de regard'].matrix_world.translation-head.head).normalized())>.9999
    for hold in (0.,1.):
        for side in ('.L','.R'):
            wrist=controls['Poignet'+side]
            wrist['Index']=wrist['Grip']=1.
            wrist['Tenue']=hold
            wrist.update_tag()
        update()
        for s in (1,-1):
            for name,q in tests[s][int(hold)].items():
                other=rig.pose.bones[name].rotation_quaternion.normalized()
                assert abs(other.dot(q))>.99999,(name,other,q)
    for ob in controls.values():
        ob.location=(0,0,0)
        ob.rotation_euler=(0,0,0)
        if 'Index' in ob:
            ob['Index']=ob['Grip']=ob['Tenue']=0.
            ob.update_tag()
    update()
    rest_error()


def layout(rig,controls):
    sc=bpy.context.scene
    bpy.ops.object.select_all(action='DESELECT')
    for ob in sc.objects:
        if ob.name in controls:
            continue
        ob.hide_select=True
        if ob.type in ('CAMERA','LIGHT','ARMATURE') or ob.name=='Plateau':
            ob.hide_set(True)
    selected=controls['Poignet.L']
    selected.select_set(True)
    bpy.context.view_layer.objects.active=selected
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=='VIEW_3D':
                space=area.spaces.active
                space.clip_start=.005
                space.clip_end=200
                space.shading.type='SOLID'
                space.shading.color_type='MATERIAL'
                space.shading.show_cavity=True
                space.shading.cavity_type='WORLD'
                space.overlay.show_overlays=True
                space.overlay.show_relationship_lines=False
                space.overlay.show_cursor=False
                space.region_3d.view_location=(0,0,.92)
                space.region_3d.view_distance=3.10
                space.region_3d.view_perspective='ORTHO'
                space.region_3d.view_rotation=Vector((.217,-1,.084)).to_track_quat('Z','Y')
            elif area.type=='PROPERTIES':
                area.spaces.active.context='OBJECT'
    text=bpy.data.texts.new('Guide · Pilote')
    text.write(GUIDE)
    update()


def main():
    if SOURCE.resolve()==DEST.resolve() or (DEST.exists() and SOURCE.samefile(DEST)):
        raise ValueError('Séparer les fichiers de travail et la source')
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE),use_scripts=False)
    rig=bpy.data.objects['Pilote']
    update()
    rest={b.name:(b.head.copy(),b.tail.copy()) for b in rig.pose.bones}
    controls,tests=build(rig)
    check(rig,controls,rest,tests)
    layout(rig,controls)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(DEST))
    bpy.ops.wm.open_mainfile(filepath=str(DEST),use_scripts=False)
    rig=bpy.data.objects['Pilote']
    controls={n:bpy.data.objects[n] for n in controls}
    check(rig,controls,rest,tests)
    print('Pilote OK',len(controls),'controls',len(rig.animation_data.drivers),'drivers')


if __name__=='__main__':
    main()
