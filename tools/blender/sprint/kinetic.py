"""Kinetic Heavy / Blender 4.3. Dimensions of machined profiles are in mm.

Run with bpy or blender -b --python kinetic.py -- --draft. Local Z in the
exported model points towards the front aperture. All parts stay rigid.
"""
import bpy
import math
import os
import sys
import numpy as np
from pathlib import Path
from math import cos,sin,pi,tau,sqrt,radians,atan2
from mathutils import Vector

OUT = Path(os.environ.get("CORE_OUTPUT", Path.home() / "Documents" / "Dogeball-Studio" / "Balle"))
OUT.mkdir(exist_ok=True,parents=True)
DRAFT = '--draft' in sys.argv
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
sc = bpy.context.scene
sc.unit_settings.system='METRIC'
sc.unit_settings.length_unit='MILLIMETERS'
sc.render.fps=30
sc.frame_start=1
sc.frame_end=180
sc.render.engine='CYCLES'
if '--cpu' not in sys.argv:
    try:
        prefs=bpy.context.preferences.addons['cycles'].preferences
        prefs.compute_device_type='OPTIX'
        devices=prefs.get_devices_for_type('OPTIX')
        for d in devices:d.use=(d.type=='OPTIX')
        if any(d.use for d in devices):
            sc.cycles.device='GPU'
            sc.cycles.denoiser='OPTIX'
    except Exception as exc:
        print("GPU unavailable, using CPU:",exc)
sc.cycles.samples=10 if DRAFT else 28
sc.cycles.max_bounces=5
sc.cycles.sample_clamp_indirect=1.75
sc.cycles.sample_clamp_direct=18.
sc.cycles.use_adaptive_sampling=False
sc.cycles.use_denoising=True
sc.render.threads_mode='FIXED'
sc.render.threads=4
sc.render.resolution_x=sc.render.resolution_y=720 if DRAFT else 1280
sc.render.resolution_percentage=100
sc.render.image_settings.file_format='PNG'
sc.view_settings.view_transform="AgX"
sc.view_settings.look="AgX - Medium High Contrast"
sc.world=bpy.data.worlds.new("Cyclorama")
sc.world.use_nodes=True
world=sc.world.node_tree.nodes["Background"]
world.inputs[0].default_value=(.85,.89,1,1)
world.inputs[1].default_value=.31
ball=bpy.data.collections.new("02 / KINETIC HEAVY")
sc.collection.children.link(ball)
root=bpy.data.objects.new("Kinetic",None)
ball.objects.link(root)
root.empty_display_size=.002

def brush():
    size=512
    a=np.random.default_rng(82).standard_normal((size,size)).astype(np.float32)
    b=a*.15
    for i in [1,2,4,8,16]:
        a=(a+np.roll(a,i,1))*.5
    b+=a*3.0
    normal=np.ones((size,size,4),dtype=np.float32)
    normal[:,:,0]=.5+b*.026
    normal[:,:,1]=.5+(b-np.roll(b,1,0))*.084
    img=bpy.data.images.new("Brossage",width=size,height=size,alpha=False)
    img.colorspace_settings.name="Non-Color"
    img.pixels.foreach_set(np.clip(normal.ravel(),0,1))
    img.update()
    img.file_format="PNG"
    img.pack()
    return img
GRAIN=brush()

def mat(name,rgb,m,r,b=0.,light=0.,alpha=1.):
    res=bpy.data.materials.new(name)
    res.use_nodes=True
    res.use_backface_culling=True
    res.diffuse_color=(*rgb,alpha)
    sh=res.node_tree.nodes['Principled BSDF']
    sh.inputs["Base Color"].default_value=(*rgb,1)
    sh.inputs["Roughness"].default_value=r
    sh.inputs["Metallic"].default_value=m
    if b:
        normal=res.node_tree.nodes.new('ShaderNodeNormalMap')
        normal.location=(-300,0)
        normal.inputs["Strength"].default_value=b
        image=res.node_tree.nodes.new('ShaderNodeTexImage')
        image.location=(-650,0)
        image.image=GRAIN
        res.node_tree.links.new(image.outputs['Color'],normal.inputs['Color'])
        res.node_tree.links.new(normal.outputs['Normal'],sh.inputs['Normal'])
    if light:
        sh.inputs["Emission Color"].default_value=(*rgb,1)
        sh.inputs["Emission Strength"].default_value=light
    if alpha<1.:
        sh.inputs["Alpha"].default_value=alpha
        res.surface_render_method="BLENDED"
    return res

rubber=mat('Gomme',(.014,.017,.021),.09,.53,.26)
black=mat('Carbone',(.008,.010,.013),.42,.37)
steel=mat('Acier',(.248,.249,.255),.84,.323,.5)
grey=mat('Titane',(.082,.097,.115),.78,.31,.16)
blue=mat('Cobalt',(.026,.066,.152),.72,.304,.35)
cyan=mat('Cyan',(.010,.585,.84),.43,.23,light=.49)
core=mat('Noyau',(.008,.66,1),.23,.21,light=2.2)
core.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value=(.001,.006,.012,1)
glass=mat('Fume',(.024,.068,.084),.36,.18,alpha=.38)
white=mat('Studio',(.65,.68,.73),0,.68)

def vtx(x,y,z):
    return Vector((x,-z,y))*.001

def point(r,t,z):
    return vtx(r*cos(t),r*sin(t),z)

class Part:
    def __init__(self,name,origin=None):
        self.name=name
        self.origin=origin if origin is not None else Vector((0,0,0))
        self.verts=[]
        self.faces=[]
        self.slots=[]
        self.times=[]

    def row(self,verts):
        start=len(self.verts)
        self.verts.extend(verts)
        return list(range(start,len(self.verts)))

    def link(self,a,b,m,flip=False,cycle=True):
        for j in range(len(a) if cycle else len(a)-1):
            k=(j+1)%len(a)
            ids=(a[j],a[k],b[k],b[j])
            self.faces.append(ids[::-1] if flip else ids)
            self.slots.append(m[j] if isinstance(m,list) else m)

    def cut(self,theta,profile,s=1,m=None,cycle=True):
        last=None
        for r,z,*coat in profile:
            row=self.row([point(r,t,s*z) for t in theta])
            if last:
                self.link(last,row,coat[0] if coat else m,s<0,cycle)
            last=row

    def lathe(self,profile,s=1,m=None,n=60):
        self.cut([tau*i/n for i in range(n)],profile,s,m)

    def finish(self):
        me=bpy.data.meshes.new(self.name)
        me.from_pydata([v-self.origin for v in self.verts],[],self.faces)
        me.update()
        for m in dict.fromkeys(self.slots):
            me.materials.append(m)
        ids={m:k for k,m in enumerate(me.materials)}
        uv=me.uv_layers.new(name="Outil")
        for f,m in zip(me.polygons,self.slots):
            f.use_smooth=True
            f.material_index=ids[m]
            base_angle=None
            for i in f.loop_indices:
                p=self.verts[me.loops[i].vertex_index]
                angle=atan2(p.z,p.x)
                if base_angle is None:base_angle=angle
                angle=base_angle+(angle-base_angle+pi)%tau-pi
                uv.data[i].uv=(angle/tau*8,atan2(-p.y,math.hypot(p.x,p.z))*3.8)
        o=bpy.data.objects.new(self.name,me)
        ball.objects.link(o)
        o.parent=root
        o.location=self.origin
        return o

def belt():
    tire=Part("Roulement")
    n=72
    # Tool recess across the running surface. Intermediate radii follow the
    # sphere even on the short bridge between two adjacent grooves.
    angles=[]
    depths=[]
    for j in range(n):
        for t,h in [(-.258,0),(-.195,.065),(-.137,.98),(.137,.98),(.195,.065),(.258,0)]:
            angles.append((j+t)*tau/n)
            depths.append(h)
    prev=None
    for z,bias,depth in [(-17,1.9,0),(-16.4,.04,0),(-13.,0,0),(-12.2,0,1),(0,0,1),(12.2,0,1),(13.,0,0),(16.4,.04,0),(17,1.9,0)]:
        row=tire.row([point(sqrt(120**2-z*z)-bias-1.75*h*depth,t,z) for t,h in zip(angles,depths)])
        if prev:tire.link(prev,row,rubber)
        prev=row
    return tire.finish()

def smoothstep(t):
    t=max(0.,min(1.,t))
    return t*t*(3.-2.*t)

def shell_band(p,s,low,high,m,count,start,span,offset=0):
    # Recessed oblong slots milled into the spherical band.
    half=.0505
    angles=[]
    for i in range(count):
        c=offset+i*tau/count
        angles.extend([c+a*half for a in [-1.12,-1,-.81,-.59,.59,.81,1,1.12]])
        angles.extend([c+1.12*half+(tau/count-2.24*half)*j/8 for j in range(1,8)])
    prev=None
    last_h=0.
    for z,h in [(low,0),(start,0),(start+.7,.15),(start+1.6,1),(start+span-1.6,1),(start+span-.7,.15),(start+span,0),(start+span+1,0),((start+span+high)*.5,0),(high,0)]:
        r=sqrt(119.4**2-z**2)
        row=[]
        materials=[]
        for j,t in enumerate(angles):
            k=j%15
            depth=[0,.05,.92,1,1,.92,.05,0][k] if k<8 else 0
            if k<8:
                center=offset+tau*(j//15)/count
                taper=.98-.22*smoothstep((z-start)/span)
                t=center+(t-center)*taper
            row.append(point(r-depth*h*2.85,t,s*z))
            materials.append((black if k in [1,2,4,5] else rubber) if (h+last_h>.2 and k in [1,2,3,4,5]) else m)
        cur=p.row(row)
        if prev:p.link(prev,cur,materials,s<0)
        prev=cur
        last_h=h

def bolt(p,s,t):
    # Counterbored hex socket set normal to the front retainer.
    axis=point(.471,t,s*.882).normalized()
    x=point(1,t+pi/2,0).normalized()
    y=axis.cross(x).normalized()
    centre=point(56.3,t,s*104.8)
    prev=None
    for r,z,m,hexagon in [(3.9,-1.7,black,False),(3.9,.45,black,False),(3.39,.49,black,False),(2.81,.85,grey,False),(1.72,.87,steel,True),(1.50,.65,black,True),(.01,.65,black,True)]:
        points=[]
        for i in range(12):
            u=tau*i/12
            a=r*.866 if hexagon and i%2 else r
            points.append(centre+.001*(axis*z+(cos(u)*x+sin(u)*y)*a))
        row=p.row(points)
        if prev:p.link(prev,row,m)
        prev=row

def casing(p,s):
    p.lathe([(114,15),(117,16,black),(118,17.4,black),(118,18.1,grey),(117.2,19.5,grey),(116.4,24,grey),(115.5,24.6,steel),(113.8,24.7,black),(113.8,25.9,black),(116,26.2,blue),(116.3,26.9,cyan),(115.2,31.9,cyan),(114.7,32.4,blue),(113.9,32.6,black),(113.7,33.6,black),(114.4,34.2,steel)],s)
    shell_band(p,s,34,75,steel,6,36,20,pi/6)
    p.lathe([(92.6,74.9),(92.,75.5,steel),(90.8,75.2,black),(90.8,76,black),(91.42,76.4,blue)],s)
    shell_band(p,s,76.3,100,blue,8,77.4,6.7,0)
    p.lathe([(65.3,99.9),(64.3,100.45,blue),(62.7,99.8,black),(62.7,101,black),(62.3,101.45,steel),(57.1,104.7,steel),(51.2,107.5,steel),(49.6,107.8,steel),(48.5,107.55,grey),(47.9,106.4,grey),(47.4,106.3,black),(46.5,107.7,black),(45.5,108.6,grey),(44.4,108.6,grey),(43.6,108,black),(42.5,108,black),(41.7,109.5,grey),(39.7,110.6,grey),(38.4,110.6,grey),(35.2,107.4,black),(34.5,104,black),(34.5,96,black),(34,95,grey),(.06,95,black)],s)
    for i in range(6):
        bolt(p,s,tau*i/6+pi/6)

def lock(s,suffix):
    p=Part("Verrou"+suffix)
    p.lathe([(38.8,110),(38.7,110.7,black),(37.9,111,grey),(34.6,111,grey),(33.85,110.5,grey),(33.5,108,black),(33.4,105,black)],s)
    for j in range(4):
        t=tau*j/4
        p.cut([t+.075+(pi/2-.15)*k/18 for k in range(19)],[(37.6,110.85),(37.4,111.46,cyan),(35.15,111.46,cyan),(34.9,110.85,cyan)],s,cycle=False)
    for i in range(54):
        t=tau*i/54
        p.cut([t-.025,t+.025],[(40.75,109.95),(40.65,111.04,grey),(38.4,111.04,steel),(38.11,110.05,grey)],s,cycle=False)
    return p.finish()

def lens(s,suffix):
    p=Part("Lentille"+suffix)
    p.lathe([(33.78,109.4),(33.44,110.95),(30.75,112.76),(25,114.3),(19,115.5),(11,116.36),(.01,116.6)],s,glass,56)
    return p.finish()

def shutter(s,suffix,index):
    a=tau*index/10
    pivot=point(33.,s*a,s*103)
    p=Part("Iris"+suffix+"_%02d"%(index+1),pivot)
    prev=None
    for phase,h,m in [(.0,.0,black),(.038,.075,grey),(.111,.115,black),(.4,.26,grey),(1,.42,grey)]:
        row=[]
        for i in range(8):
            f=i/7
            t=a+.88*(1-f)-.67*phase
            r=4.4+33.75*f
            row.append(point(r,s*t,s*(103-h-.25*f)))
        ids=p.row(row)
        if prev:p.link(prev,ids,m,True,False)
        prev=ids
    return p.finish()

def rotor(s,suffix):
    p=Part("Rotor"+suffix)
    p.lathe([(33,95.3),(32.5,96.9,grey),(31,97,blue),(28.7,97,blue),(27.5,96.8,black),(13.1,96.8,black),(12.46,97.8,grey),(10,97.8,grey),(9.7,98.2,core),(8.2,98.2,core),(7.7,97.7,grey),(6.7,98.55,blue),(5.5,98.8,steel),(5.2,98.8,core),(.01,99.25,core)],s,n=48)
    for i in range(12):
        t=tau*i/12
        prev=None
        for d,z,m in [(.0,96.7,grey),(.038,99,blue),(.105,99.3,core),(.224,99.3,blue),(.317,97.2,blue)]:
            row=p.row([point(r,s*(t+d+(r-14)*.017),s*z) for r in [13.5,17,22,27.]])
            if prev:p.link(prev,row,m,False,False)
            prev=row
    # Retaining gear around the luminous core.
    for i in range(32):
        t=tau*i/32
        p.cut([t-.045,t+.045],[(12.6,97.5),(12.51,98.4,grey),(10.51,98.4,steel),(10.44,97.6,grey)],s,cycle=False)
    return p.finish()

def animate(o,s,keys):
    for frame,angle in keys:
        o.rotation_euler[1]=-s*angle
        o.keyframe_insert(data_path="rotation_euler",index=1,frame=frame)
    for line in o.animation_data.action.fcurves:
        for key in line.keyframe_points:
            key.interpolation="BEZIER"
            key.handle_left_type=key.handle_right_type="AUTO_CLAMPED"

animate(belt(),1,[(1,0),(46,.56),(111,5.58),(181,tau)])
body=Part("Carcasse")
for s in (1,-1):
    casing(body,s)
    suffix="" if s==1 else "Dos"
    animate(lock(s,suffix),s,[(1,0),(38,.42),(81,-.92),(123,-.67),(181,0)])
    animate(rotor(s,suffix),s,[(1,0),(42,-2.14),(111,-6*tau+1.57),(181,-6*tau)])
    animate(lens(s,suffix),s,[(1,0),(75,.75),(181,0)])
    for i in range(10):
        animate(shutter(s,suffix,i),s,[(1,0),(22,0),(56,-.70),(111,-.70),(147,0),(181,0)])
body.lathe([(sqrt(113.8**2-z**2),z) for z in range(-96,97,16)],m=black,n=36)
body.finish()
sc.frame_set(1)
bpy.ops.object.select_all(action="SELECT")
bpy.context.view_layer.objects.active=root
print("Tris",sum(len(f.vertices)-2 for o in ball.objects if o.type=="MESH" for f in o.data.polygons))
bpy.ops.export_scene.gltf(filepath=str(OUT/"Kinetic.glb"),export_format='GLB',use_selection=True,
    export_animations=False,export_texcoords=True,export_tangents=True,export_yup=True)


def optics():
    # Keep glTF's directly readable alpha material in the game export. For
    # Cycles take advantage of the convex optical surface for refraction.
    mat=bpy.data.materials["Fume"]
    tree=mat.node_tree
    out=tree.nodes["Material Output"]
    # A single transmission closure keeps the subpixel iris edges clean.
    glass=tree.nodes.new("ShaderNodeBsdfRefraction")
    glass.inputs['Color'].default_value=(.56,.74,.795,1)
    glass.inputs['Roughness'].default_value=.0
    glass.inputs['IOR'].default_value=1.182
    glass.location=(-165,365)
    path=tree.nodes.new("ShaderNodeLightPath")
    path.location=(-580,650)
    shadow=tree.nodes.new("ShaderNodeBsdfTransparent")
    shadow.location=(-165,625)
    shadow.inputs['Color'].default_value=(.58,.76,.82,1)
    mix=tree.nodes.new("ShaderNodeMixShader")
    mix.location=(140,495)
    out.location=(440,444)
    tree.links.new(path.outputs["Is Shadow Ray"],mix.inputs[0])
    tree.links.new(glass.outputs[0],mix.inputs[1])
    tree.links.new(shadow.outputs[0],mix.inputs[2])
    tree.links.new(mix.outputs[0],out.inputs['Surface'])
optics()

def charge(mat,keys):
    lamp=mat.node_tree.nodes['Principled BSDF'].inputs['Emission Strength']
    for frame,watts in keys:
        lamp.default_value=watts
        lamp.keyframe_insert(data_path="default_value",frame=frame)
charge(core,[(1,.008),(25,.008),(45,2.1),(63,4.7),(88,7.4),(108,16.),(119,4.9),(140,.17),(158,.008),(181,.008)])
charge(cyan,[(1,.47),(36,.54),(82,2.14),(109,3.),(145,.56),(181,.47)])
sc.frame_set(1)
sc.use_nodes=True
nodes=sc.node_tree.nodes
nodes.clear()
rl=nodes.new("CompositorNodeRLayers")
glow=nodes.new("CompositorNodeGlare")
glow.glare_type='FOG_GLOW'
glow.quality='HIGH'
glow.threshold=1.8
glow.size=7
glow.mix=-.19
result=nodes.new("CompositorNodeComposite")
rl.location=(-330,0)
result.location=(250,0)
sc.node_tree.links.new(rl.outputs['Image'],glow.inputs[0])
sc.node_tree.links.new(glow.outputs[0],result.inputs['Image'])

studio=bpy.data.collections.new("Studio")
sc.collection.children.link(studio)
def place(name,data,position,target=(0,0,0)):
    o=bpy.data.objects.new(name,data)
    studio.objects.link(o)
    o.location=position
    o.rotation_euler=(Vector(target)-Vector(position)).to_track_quat('-Z','Y').to_euler()
    return o
def light(name,position,power,x,y,rgb,target=(0,0,0)):
    l=bpy.data.lights.new(name,"AREA")
    l.shape='RECTANGLE'
    l.size=x
    l.size_y=y
    l.color=rgb
    l.energy=power
    return place(name,l,position,target)

c=bpy.data.cameras.new("Portrait")
a=radians(50)
sc.camera=place("Portrait",c,(-1.45*sin(a),-1.45*cos(a),.135),(0,0,-.013))
c.lens=158
c.clip_start=.01
light("Fenêtre",(-.35,.055,.51),5.4,.34,.45,(1,.924,.86))
light("Carton",(-.20,-.44,.25),.91,.24,.42,(.68,.82,1))
light("Dos",(.42,.03,.35),3.7,.15,.39,(.85,.91,1))
light("Filet",(.30,-.31,.1),.55,.064,.30,(.77,.88,1))
light("Cyclo",(.15,.16,.29),4.5,.6,.5,(.88,.94,1),(.5,.4,.054))
floor=bpy.data.meshes.new("Fond")
profile=[(-3.,-.137)]+[(.41+.34*sin(t*pi/48),.203-.34*cos(t*pi/48)) for t in range(25)]+[(.75,3.)]
floor.from_pydata([(x*cos(a)+y*sin(a),-x*sin(a)+y*cos(a),z) for y,z in profile for x in (-3.,3.)],[],[(i,i+1,i+3,i+2) for i in range(0,(len(profile)-1)*2,2)])
for face in floor.polygons:face.use_smooth=True
floor.materials.append(white)
studio.objects.link(bpy.data.objects.new("Fond",floor))
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=="VIEW_3D":
            space=area.spaces.active
            space.clip_start=.001
            space.region_3d.view_distance=.42
            space.region_3d.view_perspective="CAMERA"
            space.overlay.show_overlays=False
            space.shading.color_type="MATERIAL"
            space.shading.show_cavity=True
sc.render.filepath=str(OUT/"Kinetic.png")
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/"Kinetic.blend"))
if '--skip-render' not in sys.argv:
    bpy.ops.render.render(write_still=True)

