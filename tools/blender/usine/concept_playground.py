"""Rendu de DIRECTION « grand public » (pas un modèle de jeu) : la Halle 10 en terrain de rue au coucher du soleil.

Disposition exacte de maps/halle10.json. Les tailles des couverts collent à des objets de ville que tout le monde
reconnaît : tours (0,86 x 1,34 x 2,13 m) = distributeurs de boissons, rails (1,58 x 0,66 x 0,93) = bancs-jardinières
en béton, ailes (0,72 x 1,22 x 1,14) = bennes. Autour : grillage, panneaux de basket, immeubles, métro aérien.

    /tmp/blender/blender -b -P tools/blender/usine/concept_playground.py -- <vue> <sortie.png>   (vues : yeux, tour, haut34)
"""
import bpy, sys, os, json, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from concept_sechoir import PAL, srgb, mat, G, box, cyl, sphere, tube, texte, camera, ROOT
from mathutils import Vector

R = random.Random(22)
PAL.update(dict(asphalte='#3d4149', asphalte_c='#4a4f58', beton='#b9b3a8', beton_f='#9c968c', benne='#2f6b5a',
                benne_f='#24544a', grillage='#8d939c', poteau='#5c626b', brique2='#b5654a', enduit='#e3d2b5',
                enduit2='#c9b8a0', fenetre='#ffd9a0', fenetre_off='#46505e', ciel_h='#f7b27a', metro='#d8dde3',
                vert='#5d8c4a', vert_f='#476e39', panneau='#f4f1ea', jaune='#f4c430'))


def sol():
    bpy.ops.mesh.primitive_plane_add(size=1)
    p = bpy.context.object
    p.scale = (80, 80, 1)
    bpy.ops.object.transform_apply(scale=True)
    m = bpy.data.materials.new('asphalte')
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    b.inputs['Roughness'].default_value = 0.85
    nz = nt.nodes.new('ShaderNodeTexNoise')
    nz.inputs['Scale'].default_value = 40
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].color = srgb('#363a41')
    ramp.color_ramp.elements[1].color = srgb('#4b5059')
    nt.links.new(nz.outputs['Fac'], ramp.inputs['Fac'])
    nt.links.new(ramp.outputs['Color'], b.inputs['Base Color'])
    p.data.materials.append(m)
    # terrain peint : fond bleu-gris, zones d'équipe, lignes blanches, rond central
    box((0, 0.004, 0), (15, 0.004, 8), mat('#56708a', 0.7))
    box((-6.3, 0.006, 0), (2.4, 0.004, 7.9), mat('#c9653f', 0.7))
    box((6.3, 0.006, 0), (2.4, 0.004, 7.9), mat('#3f78b8', 0.7))
    w = mat('blanc', 0.6)
    for (c, s) in (((0, 0.008, -4), (15, 0.004, 0.08)), ((0, 0.008, 4), (15, 0.004, 0.08)),
                   ((-7.5, 0.008, 0), (0.08, 0.004, 8)), ((7.5, 0.008, 0), (0.08, 0.004, 8)), ((0, 0.008, 0), (0.08, 0.004, 8))):
        box(c, s, w)
    cyl((0, 0.008, 0), 1.2, 0.004, w, seg=48)
    cyl((0, 0.009, 0), 1.12, 0.005, mat('#56708a', 0.7), seg=48)
    # trottoir autour
    for sz in (-1, 1):
        box((0, 0.07, sz * 7.6), (40, 0.14, 2.0), mat('beton', 0.9))


def distributeur(b, team):
    """Tour : distributeur de boissons, face lumineuse à la couleur de l'équipe, des deux côtés longs."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    col = 'orange' if team == 'Orange' else 'bleu'
    box((cx, h / 2, cz), (w, h, d), mat(col, 0.35), bevel=0.04)
    for sx in (-1, 1):
        fx = cx + sx * (w / 2 + 0.005)
        # vitrine éclairée (canettes en rangées) + bandeau du nom + monnayeur
        box((fx, 1.25, cz - 0.15), (0.02, 1.25, 0.8), mat('panneau', 0.3, emit=1.4))
        for row in range(5):
            for k in range(5):
                cyl((fx + sx * 0.01, 0.78 + row * 0.23, cz - 0.47 + k * 0.16), 0.045, 0.02,
                    mat(['rouge', 'jaune', col, 'vert', 'blanc'][(row + k) % 5], 0.4), axis='x', seg=12)
        box((fx, 1.98, cz), (0.03, 0.18, d - 0.1), mat('blanc', 0.4, emit=0.6))
        box((fx, 1.25, cz + 0.45), (0.03, 0.5, 0.22), mat('fonte', 0.4, 0.5))
        box((fx, 0.42, cz - 0.1), (0.04, 0.16, 0.7), mat('fonte', 0.4, 0.5))
    texte('SODA', (cx - w / 2 - 0.03, 1.98, cz), 0.13, col, face='ouest')
    texte('SODA', (cx + w / 2 + 0.03, 1.98, cz), 0.13, col, face='est')


def jardiniere(b):
    """Rail : banc-jardinière en béton (assise côté terrain, arbuste et herbes dans le bac)."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    box((cx, 0.3, cz), (w, 0.6, d), mat('beton', 0.9), bevel=0.04)
    box((cx, 0.62, cz), (w - 0.12, 0.05, d - 0.12), mat('#5a4535', 0.95))
    for i in range(3):
        sphere((cx - w / 2 + 0.3 + i * (w - 0.6) / 2, 0.75 + R.uniform(0, 0.08), cz), 0.24, mat('vert' if i % 2 else 'vert_f', 0.9), scale=(1.2, 0.9, 1))
    # assise en bois sur la face sud
    box((cx, 0.47, cz + d / 2 + 0.01), (w - 0.1, 0.05, 0.03), mat('bois', 0.7))


def benne(b):
    """Aile : benne à couvercle bombé, autocollants, roulettes."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    box((cx, 0.1 + (h - 0.25) / 2, cz), (w - 0.04, h - 0.25, d - 0.04), mat('benne', 0.55, 0.2), bevel=0.03)
    o = box((cx, h - 0.1, cz), (w, 0.1, d), mat('benne_f', 0.6, 0.2), bevel=0.04)
    o.rotation_euler = (0, math.radians(4), 0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            cyl((cx + sx * (w / 2 - 0.1), 0.06, cz + sz * (d / 2 - 0.1)), 0.06, 0.05, mat('fonte', 0.6), axis='z')
    box((cx + w / 2 - 0.01, 0.6, cz), (0.01, 0.2, 0.3), mat('jaune', 0.5))


def porte_balles(x, z, team):
    """Plot : présentoir à ballons sur pied, aux couleurs de l'équipe."""
    col = 'orange' if team == 'Orange' else 'bleu'
    cyl((x, 0.04, z), 0.38, 0.08, mat('fonte', 0.6, 0.3))
    cyl((x, 0.55, z), 0.05, 1.0, mat(col, 0.4))
    cyl((x, 1.05, z), 0.22, 0.05, mat(col, 0.4))


def decor():
    # grillage haut autour du terrain (hors zone de jeu + marge)
    pt = mat('poteau', 0.5, 0.5)
    gr = bpy.data.materials.new('grillage')
    gr.use_nodes = True
    bs = gr.node_tree.nodes['Principled BSDF']
    bs.inputs['Base Color'].default_value = srgb('#8d939c')
    bs.inputs['Metallic'].default_value = 0.6
    bs.inputs['Alpha'].default_value = 0.16
    gr.blend_method = 'BLEND'
    for sz in (-1, 1):
        z = sz * 5.4
        for i in range(13):
            x = -9.0 + i * 1.5
            cyl((x, 1.6, z), 0.035, 3.2, pt, seg=8)
        box((0, 1.6, z), (18, 3.0, 0.01), gr)
    for sx in (-1, 1):
        x = sx * 9.0
        for i in range(8):
            cyl((x, 1.6, -5.4 + i * 1.54), 0.035, 3.2, pt, seg=8)
        box((x, 1.6, 0), (0.01, 3.0, 10.8), gr)
        # panneau de basket derrière chaque camp
        cyl((x + sx * 0.4, 1.7, 0), 0.07, 3.4, mat('fonte', 0.5, 0.4), seg=10)
        box((x - sx * 0.3, 3.2, 0), (0.05, 1.05, 1.8), mat('blanc', 0.4))
        box((x - sx * 0.33, 3.05, 0), (0.02, 0.45, 0.6), mat('orange' if sx < 0 else 'bleu', 0.5))
        cyl((x - sx * 0.6, 2.95, 0), 0.23, 0.03, mat('orange', 0.4, 0.4), seg=24)
    # immeubles : trois façades simples, fenêtres allumées au hasard
    for sz, base in ((-1, -12.0), (1, 12.5)):
        x = -26.0
        while x < 26:
            wd = R.uniform(6, 10)
            ht = R.uniform(10, 18)
            col = R.choice(['brique2', 'enduit', 'enduit2', '#9fb3c4'])
            box((x + wd / 2, ht / 2, base), (wd - 0.2, ht, 4), mat(col, 0.9))
            for fy in range(1, int(ht / 2.6)):
                for fx in range(int(wd / 1.6)):
                    lit = R.random() < 0.35
                    box((x + 0.8 + fx * 1.6, fy * 2.6, base - sz * 2.02), (0.8, 1.2, 0.04),
                        mat('fenetre' if lit else 'fenetre_off', 0.3, emit=1.6 if lit else 0))
            x += wd
    # métro aérien côté nord, piles et tablier, une rame qui passe
    for i in range(6):
        x = -20 + i * 8
        box((x, 3.0, -8.4), (0.8, 6.0, 0.8), mat('beton_f', 0.9))
    box((0, 6.3, -8.4), (60, 0.7, 2.6), mat('beton', 0.9))
    for k in range(3):
        box((-6 + k * 4.4, 7.6, -8.4), (4.2, 1.9, 2.3), mat('metro', 0.4, 0.3), bevel=0.15)
        box((-6 + k * 4.4, 7.8, -7.23), (3.6, 0.6, 0.02), mat('fenetre', 0.3, emit=1.2))
        box((-6 + k * 4.4, 7.1, -7.24), (4.0, 0.12, 0.02), mat('orange', 0.5))
    # lampadaires et guirlande d'ampoules au-dessus du terrain
    for sx in (-1, 1):
        for sz in (-1, 1):
            cyl((sx * 9.6, 2.6, sz * 6.0), 0.06, 5.2, mat('fonte', 0.5, 0.4), seg=8)
            sphere((sx * 9.6, 5.25, sz * 6.0), 0.22, mat('fenetre', 0.3, emit=6.0))
    for sz in (-1, 1):
        pts = [(-9.0 + i * 0.9, 4.6 - 0.6 * math.sin(math.pi * i / 20), sz * 5.4) for i in range(21)]
        tube(pts, 0.008, mat('fonte', 0.5))
        for i in range(1, 20, 2):
            sphere((pts[i][0], pts[i][1] - 0.08, pts[i][2]), 0.05, mat('fenetre', 0.3, emit=8.0))
    # panneau d'affichage géant sur l'immeuble sud
    box((4.0, 9.0, 10.4), (8.0, 3.4, 0.2), mat('panneau', 0.5))
    texte('DOGEBALL', (4.0, 9.3, 10.28), 1.3, 'orange', face='nord')
    texte('TOURNOI DE QUARTIER', (4.0, 8.0, 10.28), 0.45, 'marine', face='nord')


def lumiere():
    sc = bpy.context.scene
    w = sc.world
    nt = w.node_tree
    sky = nt.nodes.new('ShaderNodeTexSky')
    sky.sky_type = 'NISHITA'
    sky.sun_elevation = math.radians(2.5)
    sky.sun_rotation = math.radians(250)
    sky.altitude = 200
    nt.links.new(sky.outputs['Color'], nt.nodes['Background'].inputs['Color'])
    nt.nodes['Background'].inputs[1].default_value = 0.5
    sun = bpy.data.lights.new('soleil', 'SUN')
    sun.energy = 3.4
    sun.color = (1.0, 0.72, 0.48)
    sun.angle = math.radians(1.5)
    so = bpy.data.objects.new('soleil', sun)
    sc.collection.objects.link(so)
    so.rotation_euler = (math.radians(74), 0, math.radians(-70))
    fill = bpy.data.lights.new('ciel', 'SUN')
    fill.energy = 0.6
    fill.color = (0.62, 0.72, 1.0)
    fo = bpy.data.objects.new('ciel', fill)
    sc.collection.objects.link(fo)
    fo.rotation_euler = (math.radians(20), 0, math.radians(120))


def main():
    a = sys.argv[sys.argv.index('--') + 1:]
    vue, out = a[0], a[1]
    from concept_sechoir import scene
    scene(int(os.environ.get('RES', '1600')), int(os.environ.get('SPP', '32')))
    sol()
    decor()
    lumiere()
    d = json.load(open(os.path.join(ROOT, 'maps', 'halle10.json'), encoding='utf-8'))
    for b in d['blocks']:
        team = 'Orange' if b['id'].endswith('_o') else 'Bleu'
        {'tour': lambda: distributeur(b, team), 'rail': lambda: jardiniere(b), 'aile': lambda: benne(b)}[b['kind']]()
    for p in d['pads']:
        porte_balles(p['pos'][0], p['pos'][1], p['team'])
    if vue == 'yeux':
        camera((-6.4, 1.65, -2.4), (2.0, 1.4, 0.6), 18)
    elif vue == 'haut34':
        camera((-11.0, 6.5, 8.6), (0.6, 0.0, -0.6), 19)
    elif vue == 'tour':
        camera((5.9, 1.65, 2.6), (-2.0, 1.6, -0.3), 18)
    bpy.context.scene.render.filepath = out
    bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    main()
