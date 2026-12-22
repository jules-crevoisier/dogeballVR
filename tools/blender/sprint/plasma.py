"""Plasma Speed • Blender 4.3 / Python bpy.
Le modèle s'exprime en mètres. Le mécanisme interne est inséré sous une peau
de 120 mm de rayon. Aucune texture externe. L'export est en repère Y-up.
"""
import math
import numpy as np
from math import sin, cos, pi, tau, radians
import sys
import os
from pathlib import Path
import bpy
from mathutils import Vector

OUT=Path(os.environ.get("SPRINT",Path.home()/"Documents"/"Dogeball-Studio"))/"Balle"
OUT.mkdir(exist_ok=True,parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
bpy.context.preferences.filepaths.save_version=0
sc.unit_settings.system='METRIC'
sc.unit_settings.length_unit='MILLIMETERS'
draft='--vite' in sys.argv
body=bpy.data.collections.new('Plasma Speed')
sc.collection.children.link(body)
root=bpy.data.objects.new('Plasma',None)
root.empty_display_size=.02
body.objects.link(root)


def mat(name, rgb, rough=.25, metallic=.2, emit=0., tint=None, clear=.1):
    m=bpy.data.materials.new(name+' / Plasma')
    m.use_nodes=True
    m.diffuse_color=(*rgb,1)
    m.roughness=rough
    m.metallic=metallic
    sh=m.node_tree.nodes.get('Principled BSDF')
    sh.inputs['Base Color'].default_value=m.diffuse_color
    sh.inputs['Roughness'].default_value=rough
    sh.inputs['Metallic'].default_value=metallic
    sh.inputs['Coat Weight'].default_value=clear
    sh.inputs['Coat Roughness'].default_value=.15
    if emit:
        sh.inputs['Emission Color'].default_value=(*(tint or rgb),1)
        sh.inputs['Emission Strength'].default_value=emit
    return m


iv=mat('Céramique',(.866,.888,.895),.265,.215,clear=.25)
edge=mat('Chant',(.49,.60,.69),.235,.41)
night=mat('Obsidienne',(.021,.027,.039),.30,.64)
gun=mat('Titane',(.15,.23,.30),.22,.81)
base=mat('Jour',(.006,.137,.185),.195,.60,.28,(.006,.39,.61),.38)
turq=mat('Onde',(.005,.35,.455),.19,.52,.76,(.0,.62,.9),.48)
cyan=mat('Cyan',(.0,.63,.89),.21,.29,3.8,(.0,.82,1.),.3)
hot=mat('Arc',(.18,.88,1.),.22,.1,5.2,(.11,1.,1.))
blade=mat('Ailette',(.12,.29,.32),.25,.47,1.56,(.05,.86,1.))


def plasma_lens():
    # Carte autonome de l'émission dans la cavité mobile. Le filament possède
    # une bordure bleue, un cœur chaud et un point d'intensité décentré.
    w,h=128,64
    yy,xx=np.mgrid[:h,:w].astype(np.float32)
    u,t=(xx+.5)/w,2*(yy+.5)/h-1
    amp=np.sin(u*pi)**1.4
    glow=np.exp(-3.3*t*t)*amp
    line=np.exp(-54*t*t)*amp
    spot=np.exp(-30*((u-.64)**2+(.42*t)**2))
    arr=np.ones((h,w,4),dtype=np.float32)
    arr[:,:,0]=.08*line+.12*spot
    arr[:,:,1]=.029+.22*glow+.46*line+.47*spot
    arr[:,:,2]=.048+.34*glow+.57*line+.48*spot
    img=bpy.data.images.new('Polarisation',width=w,height=h,alpha=False)
    img.pixels.foreach_set((np.minimum(1,arr)**(1/2.2)).ravel())
    img.update()
    img.file_format='PNG'
    img.pack()
    m=mat('Flux',(.005,.165,.22),.185,.49,3.8,clear=.35)
    sh=m.node_tree.nodes.get('Principled BSDF')
    tex=m.node_tree.nodes.new('ShaderNodeTexImage')
    tex.location=(-360,80)
    tex.image=img
    tex.extension='EXTEND'
    m.node_tree.links.new(tex.outputs['Color'],sh.inputs['Emission Color'])
    return m


flux=plasma_lens()


canal=mat('Aube',(.008,.051,.081),.23,.56,.14,(.0,.38,.61))


def v(phi,lat,r):
    return Vector((sin(phi)*cos(lat),-cos(phi)*cos(lat),sin(lat)))*(.001*r)


def mix(a,b,t):
    return a+(b-a)*t


def ramp(a,b,t):
    u=min(1.,max(0.,(t-a)/(b-a)))
    return u*u*(3-2*u)


class Mesh:
    def __init__(self,name):
        self.name=name
        self.uv={}
        self.v,self.f,self.mat,self.smooth=[],[],[],[]
    def vertex(self,co):
        self.v.append(co)
        return len(self.v)-1
    def face(self,ids,m,smooth=True):
        self.f.append(tuple(ids))
        self.mat.append(m)
        self.smooth.append(smooth)
    def grid(self,rings,m,close=False):
        for j,(aa,bb) in enumerate(zip(rings,rings[1:])):
            for i in range(len(aa) if close else len(aa)-1):
                k=(i+1)%len(aa)
                self.face([aa[i],aa[k],bb[k],bb[i]],m[j] if isinstance(m,list) else m)
    def lathe(self,rows,m,n=72):
        rings=[[self.vertex(v(tau*i/n,lat,r)) for i in range(n)] for lat,r in rows]
        self.grid(rings,m,True)
    def build(self):
        me=bpy.data.meshes.new(self.name)
        me.from_pydata(self.v,[],self.f)
        palette=list(dict.fromkeys(self.mat))
        for m in palette:
            me.materials.append(m)
        for p,m,smooth in zip(me.polygons,self.mat,self.smooth):
            p.material_index=palette.index(m)
            p.use_smooth=smooth
        if self.uv:
            uv=me.uv_layers.new(name='Filament')
            for k,loop in enumerate(me.loops):
                uv.data[k].uv=self.uv.get(loop.vertex_index,(0.,0.))
        me.update()
        ob=bpy.data.objects.new(self.name,me)
        body.objects.link(ob)
        ob.parent=root
        print(self.name, sum(len(p.vertices)-2 for p in me.polygons),'triangles')
        return ob


def seam(phi,side):
    return side*.303 + .039*sin(phi*2+side*.4) + .039*sin(phi-.18+side*.66)


def panelcoord(k,side,u,t):
    # Le décrochement des lignes de joint suit les deux torsions de l'aile.
    if not side:
        bend=.155*ramp(.1,.27,t)-.102*ramp(.34,.69,t)+.152*ramp(.78,.93,t)
        width=.005+.046*ramp(.02,.23,t)*(1-ramp(.85,.99,t))
        phi=.17+tau*(k+u)/4 + bend + width*(1-2*u)
        low=seam(phi,-1)+.094+.022*sin(3*phi+.2)
        high=seam(phi,1)-.087-.026*cos(3*phi+.2)
    else:
        f=t if side==1 else 1-t
        bend=-.24*ramp(.12,.73,f)+.07*ramp(.71,1.,f)
        width=.005+.012*ramp(.24,.55,f)*(1-ramp(.65,.97,f))
        phi=.49+tau*(k+u)/4+side*bend+width*(1-2*u)
        edge=seam(phi,side)+side*(.097+.02*sin(3*phi+.2))
        crown=side*(.938+.045*sin(2*phi+side*.8))
        low,high=(edge,crown) if side==1 else (crown,edge)
    return phi,mix(low,high,t)


def panel(obj,k,side):
    # Construire le contour dans le repère courbe puis arrondir ses quatre
    # arêtes. Les parois sont fermées sur la doublure intérieure en retrait.
    nu,nt=21,16
    u0=.013
    t0=.036
    us=[0,.29*u0]+[mix(u0,1-u0,i/nu) for i in range(nu+1)]+[1-.29*u0,1]
    ts=[0,.29*t0]+[mix(t0,1-t0,j/nt) for j in range(nt+1)]+[1-.29*t0,1]
    grid=[]
    for t in ts:
        row=[]
        for u in us:
            d=max(0,1-min(u/u0,(1-u)/u0,t/t0,(1-t)/t0))
            row.append(obj.vertex(v(*panelcoord(k,side,u,t),119.94-1.82*(1-math.sqrt(max(0,1-d*d))))))
        grid.append(row)
    obj.grid(grid,iv)
    border=grid[0]+[row[-1] for row in grid[1:-1]]+grid[-1][::-1]+[row[0] for row in grid[1:-1][::-1]]
    under=[obj.vertex(obj.v[i].normalized()*.1144) for i in border]
    obj.grid([under,border],edge,True)
    # Repères optiques le long des arêtes du capot, sans texture.
    for j in range(2):
        u1,u2=(.08,.46) if j==0 else (.55,.92)
        t=.117 if j==0 else .87
        width=.015 if side else .020
        line=[]
        for s in (-1,1):
            row=[]
            for l in range(11):
                a=l/10
                u=mix(u1,u2,a)
                d=t+.060*ramp(.6,.9,a)*(1 if j==0 else -1)
                d+=s*width*max(.04,sin(pi*a)**.65)
                row.append(obj.vertex(v(*panelcoord(k,side,u,d),120.)))
            line.append(row)
        for l in range(10):
            obj.face((line[0][l],line[0][l+1],line[1][l+1],line[1][l]),turq if 2<=l<=6 else edge)


def shell():
    mesh=Mesh('Coque')
    for side in (-1,0,1):
        for k in range(4):
            panel(mesh,k,side)
    for side in (-1,1):
        rows=[(.868,114.2),(.942,115.9),(.96,117.9),(1.016,118.4),
              (1.115,118.4),(1.137,118.1),(1.153,115.7),(1.173,116.3),
              (1.192,118.8),(1.212,119.9),(1.38,119.9),(1.5,119.9)]
        cols=[night,night,gun,night,night,gun,turq,cyan,iv,iv,iv]
        if side==-1:
            rows,cols=[(-a,b) for a,b in rows][::-1],cols[::-1]
        mesh.lathe(rows,cols,56)
        top=mesh.vertex(Vector((0,0,side*.1199)))
        ring=[mesh.vertex(v(tau*i/56,1.5*side,119.9)) for i in range(56)]
        for i in range(56):
            a,b=ring[i],ring[(i+1)%56]
            mesh.face((a,b,top) if side==1 else (b,a,top),iv)
        for k in range(3):
            phi=.63+k*tau/3
            f=[mesh.vertex(v(phi+d,t*side,118.51)) for d,t in
               ((-.017,1.016),(.017,1.016),(.02,1.117),(-.02,1.117))]
            mesh.face(f if side==1 else f[::-1],edge)
    return mesh.build()


def arc(mesh,r,phi,span,lat,width,m,n=16,slope=.0):
    rings=[]
    for side in (-1,-.5,0,.5,1) if m==flux else (-1,1):
        row=[]
        for i in range(n+1):
            f=i/n
            half=width*(.34+.66*sin(pi*f)**.56)
            row.append(mesh.vertex(v(phi+span*f,lat+side*half+f*slope,r)))
            if m==flux:
                mesh.uv[row[-1]]=(f,(side+1)*.5)
        rings.append(row)
    mesh.grid(rings,m)


def turbine(parent,side):
    # Ailettes coulissantes. Descendre le plateau radial sous la chemise
    # du noyau permet de voir le filament se dérouler à pleine vitesse.
    obj=Mesh('Turbine' if side==1 else 'TurbineSecondaire')
    count=52
    for k in range(count):
        phi=tau*k/count
        rings=[]
        for j in range(5):
            f=j/4
            lat=side*.311+mix(-.172,.172,f)
            offset=.048*sin(pi*f)+.076*(f-.5)
            contour=[(-.024,110.65),(-.018,113.1),(-.010,114.03),
                     (.010,114.03),(.018,113.10),(.024,110.65)]
            rings.append([obj.vertex(v(phi+offset+x,lat,r)) for x,r in contour])
        for a,b in zip(rings,rings[1:]):
            for i in range(6):
                m=[gun,edge,blade,edge,gun,night][i]
                n=(i+1)%6
                obj.face((a[i],a[n],b[n],b[i]),m)
    obj.lathe([(side*.311+delta,111.22) for delta in (-.18,-.09,0,.09,.18)],canal,80)
    ob=obj.build()
    ob.parent=parent
    return ob


def engine():
    mesh=Mesh('Noyau')
    mesh.lathe([(-1.1+2.2*j/22,106.4) for j in range(23)],base,72)
    for side in (-1,1):
        for k in range(4):
            phi=.08+tau*k/4+.73*side
            arc(mesh,107.52,phi,1.27,.223*side,.087,flux,18,.108*side)
    mesh.lathe([(-.138,107.06),(-.041,107.2),(.029,107.31),(.136,107.06)],[turq,cyan,turq])
    core=mesh.build()
    layers=[]
    for side in (1,-1):
        obj=Mesh('Rotor' if side==1 else 'RotorSecondaire')
        for k in range(4):
            phi=tau*k/4+side*.42
            arc(obj,109.54,phi,1.14,side*.26,.088,flux,20,side*.072)
            for i in range(3):
                arc(obj,109.66,phi+1.18+i*.068,.027,.298*side,.013,
                    turq if i else cyan,4,.038*side)
        layers.append(obj.build())
    return core,*layers


case=shell()
core,upper,lower=engine()
blade_a=turbine(upper,1)
blade_b=turbine(lower,-1)
if '--garder-glb' not in sys.argv:
    bpy.ops.export_scene.gltf(filepath=str(OUT/'Plasma.glb'),export_format='GLB',export_animations=False,
                          export_yup=True,export_skins=False,export_materials='EXPORT')
root.rotation_euler=(radians(-28),radians(-35),0)
# Les couronnes dentées sont démultipliées, en dessous de la fréquence
# d'aliasing des 52 ailettes pour une lecture du mouvement à 30 images/s.
for carrier,velocity in ((upper,210),(lower,-150),(core,-300),
                         (blade_a,-150),(blade_b,60)):
    for frame in (1,181):
        carrier.rotation_euler.z=radians(velocity)*(frame-1)/30
        carrier.keyframe_insert('rotation_euler',index=2,frame=frame,group='Énergie')
    for fc in carrier.animation_data.action.fcurves:
        for k in fc.keyframe_points:
            k.interpolation='LINEAR'
for ob in (blade_a,blade_b):
    for frame,scale in [(1,1.),(24,1.),(38,.92),(66,.92),(82,1.),(91,1.),(114,1.),
                        (128,.92),(156,.92),(172,1.),(181,1.)]:
        ob.scale=(scale,scale,scale)
        ob.keyframe_insert('scale',frame=frame,group='Rétraction')
sc.render.fps=30
sc.frame_start=1
sc.frame_end=180
sc.frame_set(1)
# Cyclorama et réflecteurs de studio
studio=bpy.data.collections.new('Studio')
sc.collection.children.link(studio)
def place(name,data,coord,target=(0,0,0)):
    obj=bpy.data.objects.new(name,data)
    studio.objects.link(obj)
    obj.location=coord
    obj.rotation_euler=(Vector(target)-obj.location).to_track_quat('-Z','Y').to_euler()
    return obj


def light(name,coord,power,w,h,rgb):
    lamp=bpy.data.lights.new(name,'AREA')
    lamp.shape='RECTANGLE'
    lamp.size=w
    lamp.size_y=h
    lamp.energy=power
    lamp.color=rgb
    return place(name,lamp,coord)


floor=bpy.data.meshes.new('Cyclorama')
section=[(-3,-.153)]+[(.41+.34*sin(i*pi/40),-.153+.34*(1-cos(i*pi/40))) for i in range(21)]+[(.75,2.)]
floor.from_pydata([(x,y,z) for y,z in section for x in (-3,3)],[],
                  [(i,i+1,i+3,i+2) for i in range(0,(len(section)-1)*2,2)])
for f in floor.polygons:
    f.use_smooth=True
floor.materials.append(mat('Craie',(.51,.58,.67),.83,0.,clear=0))
studio.objects.link(bpy.data.objects.new('Fond',floor))
cam=bpy.data.cameras.new('Studio')
cam.lens=158
cam.clip_start=.01
sc.camera=place('Studio',cam,(0,-1.45,.135),(0,0,-.013))
sc.world=bpy.data.worlds.new('Studio')
sc.world.color=(.21,.241,.28)
light('Blanc',(-.34,-.29,.49),4.,.42,.38,(1,.971,.929))
light('Reflet',(.38,-.16,.22),1.,.1,.42,(.89,.94,1))
light('Découpe',(.15,.16,.41),3.3,.25,.35,(.97,.98,1))
light('Cyclo',(0,.29,.26),5.,.66,.52,(.88,.94,1)).rotation_euler=Vector((.0,.48,-.10)).to_track_quat('-Z','Y').to_euler()
sc.render.engine='CYCLES'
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
sc.cycles.samples=8 if draft else 24
sc.cycles.max_bounces=4
sc.cycles.use_denoising=True
if sc.cycles.device=='GPU':
    sc.cycles.denoiser='OPTIX'
sc.render.threads_mode='FIXED'
sc.render.threads=4
sc.render.resolution_x=sc.render.resolution_y=720 if draft else 1440
sc.render.resolution_percentage=100
sc.view_settings.view_transform='AgX'
sc.view_settings.look='AgX - Medium High Contrast'
sc.render.filepath=str(OUT/'Plasma.png')
sc.use_nodes=True
nodes=sc.node_tree.nodes
nodes.clear()
src=nodes.new('CompositorNodeRLayers')
glow=nodes.new('CompositorNodeGlare')
glow.glare_type='FOG_GLOW'
glow.quality='HIGH'
glow.threshold=1.5
glow.size=6
glow.mix=-.57
end=nodes.new('CompositorNodeComposite')
src.location=(-300,0)
end.location=(310,0)
sc.node_tree.links.new(src.outputs['Image'],glow.inputs['Image'])
sc.node_tree.links.new(glow.outputs['Image'],end.inputs['Image'])
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            space=area.spaces.active
            space.clip_start=.001
            space.region_3d.view_distance=.43
            space.region_3d.view_perspective='CAMERA'
            space.overlay.show_overlays=False
            space.shading.color_type='MATERIAL'
            space.shading.show_cavity=True
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'Plasma.blend'))
if '--sans-rendu' not in sys.argv:
    bpy.ops.render.render(write_still=True)
