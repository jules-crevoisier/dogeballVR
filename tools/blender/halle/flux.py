"""Flèche 10 • Ballon de la Halle. Trois fuseaux tournants, bagues et fonds émaillés."""
import bpy, math, sys, os
import numpy as np
from math import sin,cos,pi,tau
from mathutils import Vector
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
from cadran import atlas
root=Path(__file__).resolve().parents[3]
src=Path(os.environ.get("HALLE_SOURCE",root/".scratch"/"Duo"))
src.mkdir(parents=True,exist_ok=True)
dest=root/"assets/models/halle"
out=Path(os.environ.get("H10OUT",src))
out.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
S=1024
cap_angle=.409
r0=.09
def profile(t,a):
    j=min(t,1-t)
    k=min(a,1-a)
    near=min(j*2.35,k*2.094)
    seam=max(0,1-near/.052)
    channel=max(0,1-abs(a-.202)/.026)
    depth=1.65*seam**1.67+.78*channel**1.33
    return (r0-depth*.001, max(seam,channel*.72))

def generate(high):
    points=[];uv=[];occlusion=[];faces=[]
    def point(p,x,y,groove=0):
        points.append(p)
        uv.append((x/1024,1.-y/1024))
        occlusion.append(groove)
    def face(*indices):
        a,b,c=(Vector(points[i]) for i in indices[:3])
        if (b-a).cross(c-a).dot(a)<0:indices=indices[::-1]
        faces.append(indices)
    def sample(k,t,b):
        theta=cap_angle+(pi-2*cap_angle)*t
        phi=(k+b)*tau/3+1.195*cos(theta)+.198*sin(2*theta)
        r,shadow=profile(t,b)
        point((r*sin(theta)*cos(phi),r*cos(theta),r*sin(theta)*sin(phi)),12+t*1000,10+b*590,shadow)
    # The edge loops around each channel are part of the actual surface.
    ends=[.0,.0036,.008,.015,.029] if high else [0,.0062,.019]
    lng=[j/64 for j in range(3,62)] if high else [j/19 for j in range(1,19)]
    lat=[j/48 for j in range(2,47) if abs(j/48-.202)>.034] if high else [.082,.14,.29,.37,.45,.53,.61,.69,.77,.85,.93]
    vals=ends+lat+([.172,.191,.197,.202,.207,.216,.233] if high else [.178,.202,.228])+[1-y for y in ends]
    lat=sorted(vals);lng=sorted(ends+lng+[1-y for y in ends])
    for n in range(3):
        for i,t in enumerate(lng):
            for j,b in enumerate(lat):
                sample(n,t,b)
                a=len(points)-1
                if i*j:face(a-len(lat)-1,a-len(lat),a,a-1)
    # Both hubs seated in a recessed groove. UV projection is planar so the
    # monogram reads from both sides of the physical ball.
    inc=72 if high else 36
    for pole in (-1,1):
        p0=len(points)
        point((0,pole*r0,0),251,818)
        rings=[(.083,0),(.145,0),(.237,.02),(.26,.26),(.269,1.14),
               (.286,1.04),(.297,.43),(.346,.43),(.362,1.13),(.377,.5),(.387,.366),(.397,.68),(cap_angle,1.65)]
        if not high:rings=[rings[j] for j in [1,3,4,6,7,8,10,12]]
        for j,(angle,depth) in enumerate(rings):
            r=r0-.001*depth
            for i in range(inc):
                t=i*tau/inc
                q=sin(angle)/sin(cap_angle)
                point((r*sin(angle)*cos(t),pole*r*cos(angle),r*sin(angle)*sin(t)),
                      251-pole*195*q*cos(t),818-195*q*sin(t),min(1,depth*.53))
            for i in range(inc):
                a=p0+1+j*inc+i
                b=p0+1+j*inc+(i+1)%inc
                if j:face(a-inc,b-inc,b,a)
                else:face(p0,b,a)
    me=bpy.data.meshes.new("Moule")
    me.from_pydata(points,[],faces);me.update()
    obj=bpy.data.objects.new("Fleche_10",me)
    bpy.context.collection.objects.link(obj)
    attr=me.color_attributes.new(name="Joint",type="BYTE_COLOR",domain="POINT")
    me.color_attributes.active_color=attr
    for i,f in enumerate(occlusion):attr.data[i].color=(f,f,f,1)
    tex=me.uv_layers.new(name="Moule")
    for poly in me.polygons:
        poly.use_smooth=True
        for j in poly.loop_indices:tex.data[j].uv=uv[me.loops[j].vertex_index]
    print(obj.name,'Studio' if high else 'Match',sum(len(p.vertices)-2 for p in me.polygons),'triangles')
    return obj

match=generate(False)
bpy.ops.export_scene.gltf(filepath=str(dest/"flux-match.glb"),export_format='GLB',export_animations=False,
    export_materials='NONE',export_vertex_color='ACTIVE',export_all_vertex_colors=True,export_texcoords=True,
    export_tangents=False,export_yup=True)
bpy.data.objects.remove(match,do_unlink=True)
obj=generate(True)
mat=bpy.data.materials.new("Flèche 10 • gomme et émail")
mat.use_nodes=True
obj.data.materials.append(mat)
nodes=mat.node_tree.nodes
link=mat.node_tree.links.new
p=nodes.get("Principled BSDF")
p.inputs["Roughness"].default_value=.48
p.inputs["Specular IOR Level"].default_value=.48
for i,data in enumerate(atlas(S)):
    label="fleche" if not i else "empreinte"
    img=bpy.data.images.new(label,S,S,alpha=False)
    img.colorspace_settings.name="Non-Color"
    tex=np.ones((S,S,4),dtype='f')
    tex[:,:,:3]=data[::-1]
    img.pixels.foreach_set(tex.ravel())
    img.filepath_raw=str(dest/(label+'.png'))
    img.file_format="PNG";img.save()
    im=bpy.data.images.load(img.filepath_raw,check_existing=False)
    im.colorspace_settings.name='Non-Color' if i else 'sRGB'
    im.pack()
    pic=nodes.new("ShaderNodeTexImage");pic.image=im
    pic.location=(-900,i*-320+120)
    if not i:
        link(pic.outputs['Color'],p.inputs['Base Color'])
    else:
        separate=nodes.new("ShaderNodeSeparateColor")
        separate.location=(-580,-250)
        link(pic.outputs['Color'],separate.inputs[0])
        bump=nodes.new("ShaderNodeBump")
        bump.location=(-300,-260)
        bump.inputs["Strength"].default_value=.48
        bump.inputs["Distance"].default_value=.00069
        link(separate.outputs[0],bump.inputs["Height"]);link(bump.outputs["Normal"],p.inputs["Normal"])
        link(separate.outputs[2],p.inputs["Coat Weight"])
        p.inputs["Coat Roughness"].default_value=.275
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(out/"Fleche-10.blend"),compress=True)
bpy.ops.export_scene.gltf(filepath=str(out/"Fleche-10.glb"),export_format="GLB",
    export_animations=False,export_materials="EXPORT",export_vertex_color="NONE",export_tangents=True,export_texcoords=True)
