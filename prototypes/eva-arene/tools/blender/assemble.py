"""Assemble la carte « Les Pans de Bois » depuis maps/pans_de_bois.json avec les .glb réels et rend des vues de contrôle.

    blender -b -P assemble.py -- <vue> [sortie.png]
vues : haut34 (3/4 en hauteur), yeux (1,7 m depuis la marque orange (-5,9 ; -2,2) vers l'est), nord, sud, plan
"""
import bpy, sys, os, math, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import ROOT, PREVIEW_DIR, OUT_ARENA, OUT_PROPS
from preview import charger, setup_scene, camera, rendre
from mathutils import Vector

CACHE = {}


def poser(nom, x, z, rot_deg=0.0, y=0.0):
    """Instancie le modèle `nom` en (x, z) de jeu, rotation Y de jeu en degrés (sens Godot)."""
    if nom not in CACHE:
        objs = charger(nom)
        CACHE[nom] = [(o, o.matrix_basis.copy()) for o in objs]
        for o in objs:
            o.hide_render = True
    root = bpy.data.objects.new('r_' + nom, None)
    bpy.context.scene.collection.objects.link(root)
    root.location = (x, -z, y)
    root.rotation_euler = (0, 0, math.radians(rot_deg))
    for (o, mb) in CACHE[nom]:
        if o.type == 'MESH':
            c = bpy.data.objects.new(o.name, o.data)
            bpy.context.scene.collection.objects.link(c)
            c.parent = root
            c.matrix_basis = mb
    return root


def carte():
    d = json.load(open(os.path.join(ROOT, 'maps', 'pans_de_bois.json'), encoding='utf-8'))
    c = lambda e: ((e['min'][0] + e['max'][0]) / 2, (e['min'][1] + e['max'][1]) / 2)
    poser('sol', 0, 0)
    poser('place_troyes', 0, 0)
    poser('tuyaux_deco', 0, 0)
    for e in d['blocks']:
        poser(e['model'], *c(e), e.get('rotY', 0))
    for e in d['terraces']:
        poser(e['model'], *c(e), e.get('rotY', 0))
        p = e['pipe']
        poser(p['model'], *c(p), e.get('rotY', 0))
        poser(e['ballMouth']['model'], e['ballMouth']['pos'][0], e['ballMouth']['pos'][1], e.get('rotY', 0), 1.2)
    for e in d['towers']:
        poser(e['model'], *c(e), e.get('rotY', 0))
        poser('caisse', e['crate'][0], e['crate'][1], 0, 2.4)
    for e in d['lifts']:
        poser(e['model'], *c(e), e.get('rotY', 0))
    cw = d['catwalk']
    ax, az = cw['from']
    bx, bz = cw['to']
    ang = math.degrees(math.atan2(bz - az, bx - ax))
    poser('passerelle', (ax + bx) / 2, (az + bz) / 2, -ang)
    poser('lanceur', *d['launcher']['pos'])
    poser('balle', d['launcher']['pos'][0], d['launcher']['pos'][1], 0, 1.1)
    for e in d['pads']:
        poser('plot', *e['pos'])
        poser('balle', e['pos'][0], e['pos'][1], 0, 1.1)
    # quelques spectateurs de démonstration au pied de la tribune sud
    for i in range(6):
        poser('foule', -6 + i * 2.4, 5.4 + (i % 2) * 0.3, 180)


def main():
    a = sys.argv[sys.argv.index('--') + 1:]
    vue = a[0]
    sortie = a[1] if len(a) > 1 else 'carte_%s.png' % vue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    setup_scene(samples=int(os.environ.get('SPP', '24')), sol=False)
    sc = bpy.context.scene
    # ciel : panorama réel
    w = sc.world
    nt = w.node_tree
    env = nt.nodes.new('ShaderNodeTexEnvironment')
    env.image = bpy.data.images.load(os.path.join(ROOT, 'assets', 'textures', 'ciel.png'))
    nt.links.new(env.outputs['Color'], nt.nodes['Background'].inputs['Color'])
    nt.nodes['Background'].inputs[1].default_value = 1.9
    for o in sc.objects:
        if o.type == 'LIGHT':
            o.data.energy = 3.4
            o.rotation_euler = Vector((-0.59 * 0.87, 0.81 * 0.87, -0.5)).to_track_quat('-Z', 'Y').to_euler()
    # soleil d'appoint chaud venant du côté opposé (rebond d'enduits clairs) : évite les faces à l'ombre bleutée
    s2 = bpy.data.lights.new('appoint', 'SUN')
    s2.energy = 1.6
    s2.color = (1.0, 0.93, 0.8)
    o2 = bpy.data.objects.new('appoint', s2)
    sc.collection.objects.link(o2)
    o2.rotation_euler = Vector((0.7, -0.4, -0.55)).to_track_quat('-Z', 'Y').to_euler()
    carte()
    if vue == 'haut34':
        camera((-9.3, -11.0, 15.0), (0.5, 1.2, 0.0), lens=20)
        cam = bpy.context.scene.camera
        cam.location = Vector((-9.0, -10.4, 14.5))
        cam.rotation_euler = (Vector((0.6, 1.2, 0.0)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    elif vue == 'yeux':
        camera((-5.9, 2.2, 1.7), (4.0, 1.9, 1.5), lens=16)
    elif vue == 'nord':
        camera((0.0, 0.0, 1.7), (0.0, -10.0, 2.2), lens=16)
    elif vue == 'sud':
        camera((-1.0, 0.0, 1.7), (-1.0, 10.0, 2.0), lens=16)
    elif vue == 'est':
        camera((5.9, -2.2, 1.7), (-6.0, -2.0, 2.0), lens=16)
    elif vue == 'plan':
        camera((0.0, 0.0, 26.0), (0.0, 0.0, 0.0), lens=24)
        bpy.context.scene.camera.rotation_euler = (0, 0, 0)
    rendre(os.path.join(PREVIEW_DIR, sortie))


main()
