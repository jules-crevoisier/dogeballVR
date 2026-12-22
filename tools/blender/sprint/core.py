"""Standard Core. Blender 4.3, metres. Build the playable mesh and the studio scene.

Run with bpy 4.3 (or blender -b --python core.py). Use --draft for quick renders or --mobile --skip-render for the Quest LOD.
Use --angles to render a three-view sheet instead of the standalone product shot.
With Blender's command line place these options after a standalone --.
All panels are made from the same spherical die profile. No texture atlas, no
external images, no subdivision or modifiers needed at runtime.
"""
import math
import os
import sys
from pathlib import Path
import bpy
import numpy as np
from mathutils import Vector
from math import cos, sin, pi, radians


OUT = Path(os.environ.get("CORE_OUTPUT", Path.home() / "Documents" / "Dogeball-Studio" / "Balle"))
OUT.mkdir(parents=True, exist_ok=True)
DRAFT = "--draft" in sys.argv
R = .120
YAW = radians(33.0)
MOBILE = "--mobile" in sys.argv
STEM = "Core-Quest" if MOBILE else "Core"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
scene = bpy.context.scene
scene.unit_settings.system = "METRIC"
scene.unit_settings.length_unit = "MILLIMETERS"


def tread():
    """Analytic rubber tool normal. The square tile contains 12 x 7 pairs of hexagons."""
    w, h = 512, 512
    y, x = np.mgrid[:h, :w].astype(np.float32)
    u = (x + .5) * 12 / w
    v = (y + .5) * 7 / h
    def cell(phase):
        a = abs((u + phase) % 1 - .5)
        b = abs((v + phase) % 1 - .5) * math.sqrt(3)
        return np.maximum(a, a * .5 + b * .8660254)
    d = 2 * np.minimum(cell(0), cell(.5))
    # Shallow convex pad on top of a narrow, rounded channel.
    ridge = np.clip((d - .735) / .265, 0, 1)
    z = (.15 * d**2 + ridge**2 * (3 - 2*ridge)) * .96
    z += np.random.default_rng(42).standard_normal(z.shape) * .026
    n = np.ones((h, w, 4), dtype=np.float32)
    for i in [0, 1]:
        n[:, :, i] = (np.roll(z, -1, 1-i) - np.roll(z, 1, 1-i)) * .5
    n[:, :, :3] /= np.linalg.norm(n[:, :, :3], axis=2, keepdims=True)
    n[:, :, :3] = n[:, :, :3] * .5 + .5
    tile = bpy.data.images.new("Nid d'abeille", width=w, height=h, alpha=False)
    tile.colorspace_settings.name = 'Non-Color'
    tile.pixels.foreach_set(n.ravel())
    tile.update()
    tile.file_format = "PNG"
    tile.pack()
    return tile, (.997 - .081 * d**3 - .074 * ridge**2)


GRAIN, CAVITY = tread()


def cavity_map(rgb, name):
    """Sprayed elastomer. Pigment collects at the bottom of the stamped cells."""
    h, w = CAVITY.shape
    tile = bpy.data.images.new(name+" / Creux", width=w, height=h, alpha=False)
    col = np.ones((h,w,4),dtype=np.float32)
    col[:,:,:3] = np.asarray(rgb) * CAVITY[:,:,None]
    col[:,:,:3] = np.where(col[:,:,:3] < .0031308, col[:,:,:3] * 12.92, 1.055 * col[:,:,:3]**(1/2.4) - .055)
    tile.pixels.foreach_set(col.ravel())
    tile.update()
    tile.file_format = "PNG"
    tile.pack()
    return tile


def pigment(name, rgb, rough, grain=0., light=0.):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = True
    m.diffuse_color = (*rgb, 1)
    sh = m.node_tree.nodes.get('Principled BSDF')
    sh.inputs['Base Color'].default_value = (*rgb, 1)
    sh.inputs['Roughness'].default_value = rough
    if grain:
        base = m.node_tree.nodes.new('ShaderNodeTexImage')
        base.location = (-350, 370)
        base.image = cavity_map(rgb,name)
        m.node_tree.links.new(base.outputs['Color'], sh.inputs['Base Color'])
        normal = m.node_tree.nodes.new('ShaderNodeNormalMap')
        normal.location = (-350, 20)
        normal.inputs['Strength'].default_value = grain
        i = m.node_tree.nodes.new('ShaderNodeTexImage')
        i.location = (-700, 20)
        i.image = GRAIN
        m.node_tree.links.new(i.outputs['Color'], normal.inputs['Color'])
        m.node_tree.links.new(normal.outputs['Normal'], sh.inputs['Normal'])
    if light:
        sh.inputs['Emission Color'].default_value = (*rgb, 1)
        sh.inputs['Emission Strength'].default_value = light
    return m


MATS = [pigment('Charbon', (.016, .017, .020), .47, 1.14),
        pigment('Corail', (.64, .057, .044), .47, 1.03),
        pigment('Lumiere', (1., .147, .052), .30, light=1.09)]


class Panel:
    def __init__(self, name):
        self.name = name
        self.v, self.u, self.f, self.m = [], [], [], []

    def point(self, theta, lat, r, uv):
        lon = theta + YAW
        self.v.append(Vector((sin(lon) * cos(lat), -cos(lon) * cos(lat), sin(lat))) * (r*R))
        self.u.append((uv[0] * 1.76, uv[1] * 1.76))
        return len(self.v) - 1

    def face(self, ids, mat):
        x, y, z = [self.v[i] for i in ids[:3]]
        if (y-x).cross(z-x).dot(x) < 0:
            ids = ids[::-1]
        self.f.append(ids)
        self.m.append(mat)

    def strip(self, top, bottom, mat):
        for a,b,c,d in zip(top,top[1:],bottom[1:],bottom):
            self.face([a,b,c,d], mat)

    def build(self):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.v, [], self.f)
        me.update()
        for mat in sorted(set(self.m)):
            me.materials.append(MATS[mat])
        ids = sorted(set(self.m))
        uv = me.uv_layers.new(name="Grain")
        for f, m in zip(me.polygons, self.m):
            f.use_smooth = True
            f.material_index = ids.index(m)
            for loop in f.loop_indices:
                uv.data[loop].uv = self.u[me.loops[loop].vertex_index]
        ob = bpy.data.objects.new(self.name, me)
        ball.objects.link(ob)
        return ob


def carcass():
    p = Panel("01 / Gomme")
    # Two bladder halves welded at the equator. The small latitudinal step
    # creates the visible seam in the charcoal Y between the outer pads.
    lats = [(.0,.981),(.007,.988),(.017,.990)]
    rings, steps = (9,48) if MOBILE else (13,60)
    lats += [(i*pi/(2*rings),.990) for i in range(1,rings)]
    prev = None
    for lat,r in [(-a,b) for a,b in lats[1:][::-1]] + lats:
        row = []
        for j in range(steps+1):
            t = j*2*pi/steps
            seam = abs((t+pi/3) % (2*pi/3) - pi/3) > .63
            row.append(p.point(t,lat,r if seam else .990,(t*11/(1.76*2*pi), lat)))
        if prev is None:
            pole = p.point(0,-pi/2,.990,(0,0))
            for a,b in zip(row,row[1:]):
                p.face([a,b,pole],0)
        else:
            p.strip(prev,row,0)
        prev = row
    pole = p.point(0,pi/2,.990,(0,0))
    for a,b in zip(row,row[1:]):
        p.face([a,b,pole],0)
    return p.build()


# Radians on the mould. Mirroring the quadrant in both directions produces
# an unbroken offset loop with a flattened handle cut through the centre.
SHOULDER = [(0,.888),(.13,.874),(.25,.843),(.37,.790),(.47,.725),
            (.55,.652),(.612,.580),(.653,.55),(.706,.532),(.733,.505),
            (.802,.290),(.832,.247),(.84,.206),(.84,.085),(.84,0)]
WINDOW = [(0,.260),(.067,.259),(.131,.255),(.189,.248),(.245,.235),
          (.303,.222),(.343,.212),(.377,.201),(.401,.183),(.413,.157),
          (.416,.127),(.416,.095),(.416,.064),(.416,.032),(.416,0)]
# Horizontal inset, radius, material of strip leading here.
TRIM = [(0,.980,1),(.006,.991,1),(.013,.995,1),(.038,.997,2),(.054,1,1)]
if MOBILE:
    TRIM.pop(1)  # Keep both luminous rails, omit the hidden lip.


def offset(outline, i, d):
    a,b = outline[i]
    left = outline[i-1] if i else (-outline[1][0],outline[1][1])
    right = outline[i+1] if i+1<len(outline) else (outline[-2][0],-outline[-2][1])
    du = (right[0]-left[0])*cos(b)
    dv = right[1]-left[1]
    scale = d / math.hypot(du,dv)
    return a + dv*scale/cos(b), b - du*scale


def shell(index):
    p = Panel(f"02 / Prise {index+1}")
    theta = index*2*pi/3
    for x in [-1,1]:
        for y in [-1,1]:
            prev = None
            section = [(d,None,r,m) for d,r,m in TRIM]
            span = 4 if MOBILE else 6
            section += [(None,k/span,1,1) for k in range(1,span)]
            section += [(None,1.,1,1)]
            for k in range(len(TRIM)-2,-1,-1):
                section.append((-TRIM[k][0],1.,TRIM[k][1],TRIM[k+1][2]))
            for d,t,r,mat in section:
                row=[]
                for i in range(len(SHOULDER)):
                    if MOBILE and i in {2,5,12}:
                        continue
                    if t is None:
                        a,b = offset(SHOULDER,i,d)
                    elif d is None:
                        u,v = offset(SHOULDER,i,.054)
                        w,h = offset(WINDOW,i,-.054)
                        a,b = (u*(1-t)+w*t,v*(1-t)+h*t)
                    else:
                        a,b = offset(WINDOW,i,d)
                    a *= x
                    b *= y
                    rr = r
                    if i == 0:
                        row.append(p.point(theta,b,r-(.008 if r==1 else .0003),(0,b)))
                        a = x*.009/cos(b)
                    row.append(p.point(theta+a,b,rr,(a*cos(b*.75),b)))
                if prev:
                    p.strip(prev,row,mat)
                prev = row
    return p.build()


def cap(side):
    p = Panel("03 / Calotte " + ("N" if side==1 else "S"))
    prev=None
    n, rings = (60,5) if MOBILE else (72,7)
    for d, r, mat in TRIM + [(.054 + i/(rings+1),1,1) for i in range(1,rings+1)]:
        row=[]
        for j in range(n+1):
            t = j*2*pi/n
            q = abs((t+pi/3) % (2*pi/3) - pi/3)
            z = .575 + .515 * max(0,cos(q*1.72))**1.25
            b = z + min(d,.054) + (max(0,d-.054) * (pi/2 - z - .054))
            row.append(p.point(t,side*b,r,(cos(t)*(pi/2-b),sin(t)*(pi/2-b))))
        if prev:
            p.strip(prev,row,mat)
        prev=row
    pole=p.point(0,side*pi/2,1,(0,0))
    for a,b in zip(row,row[1:]):
        p.face([a,b,pole],1)
    return p.build()


ball = bpy.data.collections.new("CORE 01")
scene.collection.children.link(ball)
case = carcass()
for i in range(3):
    shell(i)
for side in [-1,1]:
    cap(side)
bpy.ops.object.select_all(action="SELECT")
bpy.context.view_layer.objects.active = case
bpy.ops.object.join()
case.name = case.data.name = "Core"
# Fuse matching quarter seams. UV splits remain where the tool wraps around.
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.remove_doubles(threshold=0.000001)
bpy.ops.object.mode_set(mode='OBJECT')
case.data.update()
assert not case.data.validate(), "Geometry needed repair"
assert all(f.normal.dot(f.center) > 0. for f in case.data.polygons), "Incorrect face winding"
assert abs(max(v.co.length for v in case.data.vertices) - R) < 1e-6
print("Triangles:", sum(len(poly.vertices)-2 for poly in case.data.polygons),flush=True)
bpy.ops.export_scene.gltf(
    filepath=str(OUT/(STEM+".glb")), export_format="GLB",
    export_animations=False, export_skins=False, export_yup=True,
    export_materials='EXPORT', export_tangents=True, export_texcoords=True)

scene.render.engine='CYCLES'
scene.cycles.samples=6 if DRAFT else 24
scene.cycles.max_bounces=4
scene.cycles.use_denoising=True
scene.render.threads_mode='FIXED'
scene.render.threads=4
scene.render.resolution_x=scene.render.resolution_y=720 if DRAFT else 1440
scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.render.filepath=str(OUT/(STEM+("-draft" if DRAFT else "")+".png"))
scene.view_settings.view_transform="AgX"
scene.view_settings.look="AgX - Medium High Contrast"
world=bpy.data.worlds.new("Porcelaine")
world.use_nodes=True
world.node_tree.nodes.get("Background").inputs[0].default_value=(.84,.88,1,1)
world.node_tree.nodes.get("Background").inputs[1].default_value=.29
scene.world=world
set_ = bpy.data.collections.new("Studio")
scene.collection.children.link(set_)


def place(name,data,where,target):
    ob=bpy.data.objects.new(name,data)
    set_.objects.link(ob)
    ob.location=where
    ob.rotation_euler=(Vector(target)-Vector(where)).to_track_quat('-Z','Y').to_euler()
    return ob


def light(name,where,power,size,rgb):
    data=bpy.data.lights.new(name,"AREA")
    data.shape="DISK"
    data.energy=power
    data.size=size
    data.color=rgb
    return place(name,data,where,(0,0,0))


c=bpy.data.cameras.new("Portrait")
scene.camera=place("Portrait",c,(0,-1.45,.135),(0,0,-.013))
c.lens=158
c.clip_start=.01
light("Key",(-.38,-.35,.51),5.5,.4,(1,.9,.82))
light("Fill",(.30,-.20,.12),.66,.35,(.77,.84,1))
light("Rim",(.15,.16,.41),3.4,.25,(.93,.96,1))
floor=bpy.data.meshes.new("Fond")
section = [(-3.,-.137)] + [(.4+.35*sin(t*pi/48),.213-.35*cos(t*pi/48)) for t in range(25)] + [(.75,3.)]
floor.from_pydata([(x,y,z) for y,z in section for x in (-3.,3.)],[],[(i,i+1,i+3,i+2) for i in range(0,(len(section)-1)*2,2)])
for face in floor.polygons:
    face.use_smooth=True
light("Cyclo",(0,.27,.25),5.,.65,(.88,.94,1)).rotation_euler=Vector((.0,.48,-.10)).to_track_quat('-Z','Y').to_euler()
floor.materials.append(pigment("Plâtre",(.61,.65,.71),.68))
set_.objects.link(bpy.data.objects.new("Fond",floor))
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type == "VIEW_3D":
            space=area.spaces.active
            space.clip_start=.001
            space.region_3d.view_distance=.42
            space.region_3d.view_perspective="CAMERA"
            space.overlay.show_overlays=False
            space.shading.color_type="MATERIAL"
            space.shading.show_cavity=True
if not MOBILE or "--save" in sys.argv:
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/(STEM+".blend")))
if "--angles" in sys.argv:
    # Only the render has three instances. The authored asset retains its
    # centre, forward axis and one physical ball at the origin.
    scene.camera.data.type = "ORTHO"
    scene.camera.data.ortho_scale = .87
    case.rotation_euler.z = -YAW
    above = case.copy()
    ball.objects.link(above)
    above.location.x = -.285
    above.rotation_euler.x = radians(90)
    side = case.copy()
    ball.objects.link(side)
    side.location.x = .285
    side.rotation_euler.z = pi/3 - YAW
    scene.render.resolution_y = 480 if DRAFT else 720
    scene.render.resolution_x = scene.render.resolution_y * 3
    scene.render.filepath = str(OUT/(STEM+"-angles.png"))
if "--skip-render" not in sys.argv:
    bpy.ops.render.render(write_still=True)

