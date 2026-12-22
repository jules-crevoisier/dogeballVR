"""Cycles product views. Run after duo.py and flux.py.
H10VIEW = chaussure-r, chaussure-s, fleche, prise, duo, relais, sillage, details.
Set H10SPIN=72 for a draggable sequence or H10PROOF=1 for a contact print.
"""
from pathlib import Path
import bpy,math,os
from mathutils import Vector,Matrix,Euler
out=Path(os.environ.get("H10OUT",Path(__file__).resolve().parents[3]/".scratch"/"Duo"))
what=os.environ.get('H10VIEW','duo')
count=int(os.environ.get('H10SPIN',0))
proof=int(os.environ.get('H10PROOF',0))
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
sc.render.engine="CYCLES"
sc.cycles.samples=9 if count or proof else 38
sc.render.use_persistent_data=True
sc.cycles.max_bounces=4
sc.cycles.use_denoising=True
sc.render.threads_mode='FIXED'
sc.render.threads=8
sc.render.resolution_x=1152 if count or proof else 2304
sc.render.resolution_y=sc.render.resolution_x*9//16
sc.render.resolution_percentage=100
cp=bpy.context.preferences.addons['cycles'].preferences
try:
    cp.compute_device_type='OPTIX'
    cp.get_devices()
    for dev in cp.devices:dev.use=(dev.type=='OPTIX')
    if any(d.use for d in cp.devices):
        sc.cycles.device='GPU'
        if count or proof:sc.cycles.denoiser='OPTIX'
except Exception:pass
sc.world=bpy.data.worlds.new("Cyclorama")
sc.world.color=(.026,.03,.046)
def aim(o,pt):o.rotation_euler=(Vector(pt)-o.location).to_track_quat('-Z','Y').to_euler()
def lamp(name,loc,energy,color,size,pt=(0,0,1.14),height=None):
    bpy.ops.object.light_add(type='AREA',location=loc)
    o=bpy.context.object
    o.name=name
    o.data.energy=energy
    o.data.color=color
    o.data.shape='DISK' if not height else 'RECTANGLE'
    o.data.size=size
    if height:o.data.size_y=height
    aim(o,pt)
def mat(name,c,rough=.44,met=.2):
    m=bpy.data.materials.new(name)
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=(*c,1)
    p.inputs['Roughness'].default_value=rough
    p.inputs['Metallic'].default_value=met
    return m
def cylinder(name,r,h,x,z,m):
    bpy.ops.mesh.primitive_cylinder_add(vertices=96,radius=r,depth=h,location=(x,0,z))
    o=bpy.context.object;o.name=name;o.data.materials.append(m)
    mod=o.modifiers.new('Biseau','BEVEL');mod.width=.004;mod.segments=3
import bmesh
def part(name,prefix=None):
    with bpy.data.libraries.load(str(out/(name+'.blend'))) as (src,dest):
        dest.objects=list(src.objects)
    for o in dest.objects:bpy.context.collection.objects.link(o)
    rig=next(o for o in dest.objects if o.type=='ARMATURE')
    o=next(o for o in dest.objects if o.type=='MESH')
    if prefix is None:return rig
    allowed=[g.index for g in o.vertex_groups if g.name.endswith('_r') and any(g.name.startswith(p) for p in prefix)]
    dels=[v.index for v in o.data.vertices if all(k.group not in allowed for k in v.groups)]
    b=bmesh.new();b.from_mesh(o.data);b.verts.ensure_lookup_table()
    bmesh.ops.delete(b,geom=[b.verts[j] for j in dels],context='VERTS')
    b.to_mesh(o.data);b.free();o.data.update()
    return rig
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.0003))
ground=bpy.context.object
ground.data.materials.append(mat('Sol',(.018,.024,.034),.43,.16))
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,-4,4),rotation=(math.pi/2,0,0))
bpy.context.object.data.materials.append(mat('Mur',(.016,.022,.032),.9,0))
lamp('Clé',(2.4,2.7,3.8),259,(1,.91,.8),2.3)
lamp('Remplissage',(-2,3,2.3),80,(.78,.89,1),2.4)
lamp('Rim G',(1.8,-1.7,2.5),270,(1,.7,.42),.8,height=2.4)
lamp('Rim D',(-1.6,-1.4,2.2),310,(.4,.74,1),1.1,height=2.1)
lamp('Zénith',(0,-.5,4.4),225,(.89,.94,1),2)
lamp('Fond',(0,-1.7,1.1),61,(.62,.76,1),2.1,(0,-4,1))
lamp('Visière',(0,3.2,2.4),36,(.84,.93,1),.3,height=2.1)
bpy.ops.object.camera_add(location=(0,7,1.58))
cam=sc.camera=bpy.context.object
cam.data.type='ORTHO';cam.data.ortho_scale=2.61;aim(cam,(0,0,.91))


bpy.context.preferences.filepaths.save_version=0
def compose(pos,target,size):
    cam.location=pos;aim(cam,target);cam.data.ortho_scale=size

def render(n):
    sc.render.filepath=str(out/(n+'.png'))
    bpy.ops.render.render(write_still=True)

def save(n):
    if proof or count:return
    bpy.ops.wm.save_as_mainfile(filepath=str(out/(n+'.blend')),compress=True)

def run(n,stage):
    if count:
        folder=out.parent/'Rotation'/what
        folder.mkdir(parents=True,exist_ok=True)
        sc.render.image_settings.file_format='JPEG'
        sc.render.image_settings.quality=93
        for i in range(count):
            if i<int(os.environ.get("H10FIRST","0")):continue
            stage(i*math.tau/count)
            sc.render.filepath=str(folder/f'{i:02}.jpg')
            bpy.ops.render.render(write_still=True)
    else:
        stage(0)
        save(n)
        render(n)

def make_ball():
    with bpy.data.libraries.load(str(out/'Fleche-10.blend')) as (src,dest):
        dest.objects=list(src.objects)
    for o in dest.objects:bpy.context.collection.objects.link(o)
    return next(o for o in dest.objects if o.type=='MESH')

def place(o,x,y,angle):
    o.rotation_euler.z=angle
    o.location=Vector((x,y,0))-o.rotation_euler.to_matrix()@Vector((.106,.054,0))

if what in ('chaussure-r','chaussure-s'):
    name='Relais' if what.endswith('-r') else 'Sillage'
    a=part(name,['foot_r'])
    compose((.16,2.,.84),(0,0,.065),.407)
    run('Paire-'+name,lambda theta:place(a,0,0,1.15+theta))

if what=='details':
    a=part("Relais",["foot_r"]);b=part("Sillage",["foot_r"])
    place(a,.124,.080,1.08);place(b,-.124,-.086,1.15)
    compose((1.,3.,1.54),(0,0,.063),.618)
    save('Chaussures')
    render('Empeigne')
    for item,y in ((a,.083),(b,-.083)):
        item.rotation_euler=Euler((0,math.pi,math.pi/2))
        item.location=Vector((0,y,.145))-item.rotation_euler.to_matrix()@Vector((.106,.054,0))
    compose((0,.63,2.),(0,0,.12),.583)
    render('Crampons')

if what=='fleche':
    ball=make_ball()
    ball.location=(0,0,.09)
    def angle(t):ball.rotation_euler=Euler((.41,.102,t-.377))
    compose((0,1.4,.639),(0,0,.09),.376)
    run('Ballon',angle)
    if not count:
        for i,pos in enumerate([(-.171,-.046,.09),(.0,.104,.09),(.18,-.032,.09)]):
            b=ball if i==0 else ball.copy()
            if i:bpy.context.collection.objects.link(b)
            b.location=pos
            b.rotation_euler=Euler([(.141,.314,1.608),(.41,.102,-.377),(.52,1.093,.893)][i])
        compose((0,1.4,.639),(.004,.038,.084),.595)
        render("Trio")

def pose(rig,bone,x,y,z):
    p=rig.pose.bones[bone];b=p.bone.matrix_local.to_3x3()
    p.rotation_mode='QUATERNION'
    p.rotation_quaternion=(b.inverted()@Euler((x,y,z)).to_matrix()@b).to_quaternion()

def touch(rig,sign):
    # Reproduce GlovePose.Wrap() in the same hand-local coordinates.
    k='r' if sign==1 else 'l'
    palm=rig.pose.bones['hand_'+k]
    inv=palm.bone.matrix_local.inverted()
    centre=Vector((-sign*.110,.077,.001))
    for j,(finger,w) in enumerate(zip(['index','middle','ring','pinky','thumb'],[.0107,.0111,.0106,.00935,.0131])):
        parent=Matrix.Identity(3)
        thumb=j==4
        for link in range(3):
            bone=rig.pose.bones[finger+'_'+str(link+1)+'_'+k]
            length=bone.bone.length
            rest=inv@bone.bone.matrix_local
            neutral=rest.to_3x3()
            if link==0:p=rest.translation
            d=p-centre
            step=(.04+.007*link-p.y) if thumb else (j-1.4)*length*.092
            axial=(d.y if thumb else d.z)+step
            radius=.09+w*(.77 if link==2 else .985)
            y=d.z if thumb else d.y
            x=sign*d.x
            a=math.hypot(x,y)
            b=math.sqrt(max(.0001,radius**2-axial**2))
            c=(a*a+b*b-length*length+step*step)/(2*a*b)
            angle=math.atan2(y,x)+math.acos(min(1,max(-1,c)))
            x=sign*b*math.cos(angle)
            y=b*math.sin(angle)
            ray=(centre+Vector((x,axial,y) if thumb else (x,y,axial))-p).normalized()
            rot=neutral.col[1].rotation_difference(ray).to_matrix()@neutral
            local=bone.parent.bone.matrix_local.inverted()@bone.bone.matrix_local
            bone.rotation_mode='QUATERNION'
            bone.rotation_quaternion=(local.to_3x3().inverted()@parent.inverted()@rot).to_quaternion()
            parent=rot
            p+=ray*length
    bpy.context.view_layer.update()
    return palm.matrix@centre

if what in ('prise','paume'):
    glove=part("Relais",["hand_r","index_","middle_","ring_","pinky_","thumb_"])
    front=Matrix.Rotation(.09,3,'X')@Matrix.Rotation(math.pi/2,3,'Y')
    reverse=glove.data.bones['hand_r'].matrix_local.inverted()
    if what=='prise':
        anchor=touch(glove,1)
        ball=make_ball()
        ball.location=(0,0,.167)
        def rotate(t):
            r=Matrix.Rotation(t+.86,3,'Z')
            m=r@front@reverse.to_3x3()
            glove.matrix_world=Matrix.Translation(ball.location-m@anchor)@m.to_4x4()
            ball.rotation_euler=Euler((.41,.102,t-.377))
        compose((0,2.,.66),(0,0,.145),.491)
        run('Prise',rotate)
    else:
        def rotate(t):
            m=Matrix.Rotation(t+1.,3,'Z')@Matrix.Rotation(-.4,3,'X')@Matrix.Rotation(1.37,3,'Y')
            glove.matrix_world=Matrix.Translation(Vector((0,0,.122))-m@Vector((0,.085,0)))@m.to_4x4()@reverse
        compose((0,2.,1.21),(0,0,.132),.436)
        run('Paume',rotate)

if what in ('duo','relais','sillage'):
    both=what=='duo'
    riders=[]
    for i,name in enumerate(('Relais','Sillage')):
        if not both and name.lower()!=what:continue
        rig=part(name)
        s=1 if i==0 else -1
        x=.50*s if both else 0
        rig.location.x=x
        pose(rig,'Head',.005,0,-s*.19)
        for side,k in [(-1,'l'),(1,'r')]:
            pose(rig,'thigh_'+k,.032*side,-.125*side,-.084*side)
            pose(rig,'foot_'+k,-.032*side,.125*side,-.035*side)
            if s==side:
                pose(rig,'upperarm_'+k,.004,-side*.312,-side*.11)
                pose(rig,'lowerarm_'+k,1.53 if i==0 else 1.86,side*.08,-side*.08)
                pose(rig,'hand_'+k,.03,side*.02,-side*1.40)
            else:
                pose(rig,'upperarm_'+k,-.174,-side*.292,side*.09)
                pose(rig,'lowerarm_'+k,.33,side*.012,0)
        anchor=touch(rig,s)
        rig.location.z=.103-rig.pose.bones['foot_r'].head.z
        ball=make_ball()
        ball.parent=rig
        ball.location=anchor
        ball.rotation_euler=Euler((.41,.102,-s*.75))
        riders.append((rig,s))
        cylinder(name+' base',.449,.039,x,-.036,mat('Socle',(.041,.049,.063)))
        cylinder(name+' liseré',.448,.006,x,-.014,mat('Camp',(.015,.39,.87) if i else (1,.26,.01)))
        cylinder(name+' support',.45,.013,x,-.004,mat('Plaque',(.1,.113,.13)))
    ground.location.z=-.056
    def rotate(t):
        for rig,s in riders:rig.rotation_euler.z=t+s*(.54 if both else .37)
    sc.render.resolution_y=(sc.render.resolution_x*4//5 if both else sc.render.resolution_x)
    compose((0,7,1.47),(0,0,.906),2.735 if both else 2.084)
    run("Studio" if both else 'Pose-'+what.capitalize(),rotate)
