"""Aperçus Cycles des .glb (relecture de l'export réel, donc axes vérifiés).

    blender -b -P preview.py -- <sortie.png> <vue> modele1[:x,z,rotY] modele2 ...
vue : 3q (3/4), face, haut.  Les modèles sont posés en ligne (espacement auto) sauf coordonnées explicites.
"""
import bpy, sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import OUT_ARENA, OUT_PROPS, PREVIEW_DIR
from mathutils import Vector


def charger(nom):
    for d in (OUT_ARENA, OUT_PROPS):
        p = os.path.join(d, nom + '.glb')
        if os.path.exists(p):
            before = set(bpy.data.objects)
            bpy.ops.import_scene.gltf(filepath=p)
            return [o for o in bpy.data.objects if o not in before]
    raise FileNotFoundError(nom)


def setup_scene(res=(1280, 720), samples=20, sol=True, fond=(0.55, 0.62, 0.78)):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    sc.cycles.max_bounces = 3
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new('w')
    sc.world = w
    w.use_nodes = True
    bg = w.node_tree.nodes['Background']
    bg.inputs[0].default_value = (*fond, 1)
    bg.inputs[1].default_value = 1.0
    sun = bpy.data.lights.new('sun', 'SUN')
    sun.energy = 3.2
    sun.color = (1.0, 0.9, 0.78)
    sun.angle = math.radians(6)
    so = bpy.data.objects.new('sun', sun)
    bpy.context.scene.collection.objects.link(so)
    so.rotation_euler = (math.radians(52), math.radians(8), math.radians(-35))
    if sol:
        bpy.ops.mesh.primitive_plane_add(size=80, location=(0, 0, -0.02))
        pl = bpy.context.object
        m = bpy.data.materials.new('sol')
        m.use_nodes = True
        m.node_tree.nodes['Principled BSDF'].inputs[0].default_value = (0.32, 0.30, 0.30, 1)
        pl.data.materials.append(m)


def camera(loc, cible, lens=35):
    cam = bpy.data.cameras.new('cam')
    cam.lens = lens
    cam.clip_start = 0.05
    cam.clip_end = 400
    co = bpy.data.objects.new('cam', cam)
    bpy.context.scene.collection.objects.link(co)
    co.location = loc
    d = Vector(cible) - Vector(loc)
    co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = co
    return co


def rendre(path):
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    a = sys.argv[sys.argv.index('--') + 1:]
    sortie, vue = a[0], a[1]
    modeles = a[2:]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    setup_scene(samples=int(os.environ.get('SPP', '20')))
    x = 0.0
    boxes = []
    for spec in modeles:
        nom, _, pos = spec.partition(':')
        objs = charger(nom)
        # emprise
        xs = [(o.matrix_world @ v.co) for o in objs if o.type == 'MESH' for v in o.data.vertices]
        w = max(p.x for p in xs) - min(p.x for p in xs)
        if pos:
            q = [float(t) for t in pos.split(',')]
            px, pz, ry = q[:3]
            py = q[3] if len(q) > 3 else 0.0
        else:
            px, pz, ry, py = x + w / 2, 0.0, 0.0, 0.0
            x += w + 0.6
        root = bpy.data.objects.new('r', None)
        bpy.context.scene.collection.objects.link(root)
        for o in objs:
            if o.parent is None:
                o.parent = root
        root.location = (px, -pz, py)
        root.rotation_euler = (0, 0, math.radians(ry))
        boxes.append((px, pz, w))
    cx = sum(b[0] for b in boxes) / len(boxes)
    span = max(max(b[0] + b[2] / 2 for b in boxes) - min(b[0] - b[2] / 2 for b in boxes), 1.2)
    cx = (max(b[0] + b[2] / 2 for b in boxes) + min(b[0] - b[2] / 2 for b in boxes)) / 2
    h = float(os.environ.get('HAUT', '1.0'))
    if vue == '3q':
        camera((cx + span * 0.35 - span * 0.5 + 0, -span * 0.95 - 1.6, h + span * 0.30 + 0.8), (cx, 0, h * 0.9), lens=32)
    elif vue == 'face':
        camera((cx, -span * 1.1 - 2.0, h + 0.3), (cx, 0, h * 0.9), lens=40)
    else:
        camera((cx, -span * 0.4, h + span * 0.9 + 2), (cx, 0, 0), lens=35)
    rendre(os.path.join(PREVIEW_DIR, sortie))


if "preview" in os.path.basename(sys.argv[sys.argv.index("-P") + 1] if "-P" in sys.argv else ""):
    main()
