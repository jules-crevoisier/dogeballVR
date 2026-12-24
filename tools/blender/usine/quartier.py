"""Carte « Le Quartier » pour le jeu : terrain de basket de quartier au coucher du soleil, plan exact de maps/quartier.json
(= maps/halle10.json). Direction validée en image : concept_playground.py ; ce script en fait le modèle du Quest.

- Toute la lumière (soleil couchant, ciel rose-orangé, rebonds, vitrines et lampadaires allumés) est cuite par Cycles
  dans deux textures : terrain proche (fine) et fond de ville. Deux maillages, deux matières : deux appels de dessin.
- Seules les faces qu'on peut voir depuis le terrain ou la caméra TV sont gardées (dessous, dos des immeubles, sol
  caché sous la peinture) : la texture sert aux couverts et aux façades.
- Le ciel peint du coucher de soleil (dégradé, halo du soleil, silhouettes de la ville au loin) est rendu en panorama
  pour le ciel de Godot.
- Les paniers et les lampadaires sont derrière les places de la caméra TV (x = ±9,81 m, voir TvCamera.cs).

Le jeu affiche ces textures sans calcul de lumière. Les collisions viennent du JSON (Arena.Build), pas de ce modèle.

    /tmp/blender/blender -b -P tools/blender/usine/quartier.py            (TEX=4096 FOND=2048 SPP=24 par défaut)
Écrit assets/models/quartier/{quartier.glb, ciel.jpg}.
"""
import bpy, bmesh, sys, os, json, math, random, tempfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from concept_sechoir import ROOT, PAL, srgb, mat, G, box, cyl, sphere, tube, texte, scene
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'zone_test'))

OUT = os.environ.get('OUT', os.path.join(ROOT, 'assets', 'models', 'quartier'))
TEX = int(os.environ.get('TEX', '4096'))
FOND = int(os.environ.get('FOND', '2048'))
SPP = int(os.environ.get('SPP', '24'))
R = random.Random(22)
POSE = random.Random(9)           # tirages des poses du public, à part : le reste de la carte ne bouge pas


def terne(c, k=0.3, v_=1.0):
    """Couleur désaturée de k vers sa luminance (puis assombrie par v_) : les accessoires d'équipe ne camouflent plus
    les joueurs."""
    h = PAL.get(c, c).lstrip('#')
    r, g, b = (int(h[i:i + 2], 16) for i in (0, 2, 4))
    y = 0.3 * r + 0.59 * g + 0.11 * b
    return '#%02x%02x%02x' % tuple(round((v + (y - v) * k) * v_) for v in (r, g, b))
# Zone « proche » (repère de jeu) : ce qui est dedans va dans le maillage terrain (texture fine).
PROCHE_X, PROCHE_Z, PROCHE_H = 11.6, 7.8, 6.0
SOLEIL_INCLINAISON = 75.0                 # degrés depuis la verticale : 15° au-dessus de l'horizon (74 jusqu'à la v34)
FLAQUE_W = float(os.environ.get('FLAQUE_W', '220'))   # lampes chaudes devant les vitrines (0 = aucune)
# Grillage autour du terrain.
FX, FZ = 10.8, 5.6
# Direction vers le soleil (repère Blender), la même que la lampe soleil ; Godot : Quartier.SunDirection = -celle-ci.
SOLEIL = Vector((-0.903, -0.329, 0.276)).normalized()

PAL.update(dict(court='#5c8f82', abord='#575a68', ligne='#f4f1ea', orange='#f2612d', bleu='#2e86de',
                beton='#dcc4b4', beton_f='#a39b8f', benne='#557f62', benne_f='#44684f', poteau='#2b3036',
                enduit='#e7c9a4', enduit2='#d9a987', brique2='#b8644a', ocre='#d89a4e', creme='#f1e3c8',
                vitrine='#ffd59a', fenetre='#ffd9a0', fenetre_off='#4c5566', corniche='#efe2cf', metro='#e3e7ec',
                vert='#4f8f45', vert_f='#3c7335', vert_c='#77ad4e', fleur='#ff6f91', jaune='#f4c430', rose='#ff5fa2',
                violet='#7b4fd6', menthe='#4fd6b0', noir='#1d2126', alu='#b9c0c8', bois='#b9834f'))


# ---------------------------------------------------------------- outils

def texte_sol(t, c, taille, col):
    """Texte peint à plat sur le sol (lu depuis le sud) ; c = (x, y, z) de jeu."""
    o = texte(t, c, taille, col, face='sud')
    o.data.extrude = 0.002
    o.rotation_euler = (0, 0, 0)
    return o


def anneau(c, r_ext, r_int, h, m, seg=64, a0=0.0, a1=2 * math.pi):
    """Arc de cercle à plat (ligne courbe, anneau) : c = (x, y, z) de jeu, angles autour de l'axe vertical."""
    bm = bmesh.new()
    n = max(4, int(seg * (a1 - a0) / (2 * math.pi)))
    vs = []
    for i in range(n + 1):
        a = a0 + (a1 - a0) * i / n
        for r in (r_ext, r_int):
            vs.append(bm.verts.new((math.cos(a) * r, -math.sin(a) * r, 0)))
    for i in range(n):
        f = bm.faces.new((vs[2 * i], vs[2 * i + 2], vs[2 * i + 3], vs[2 * i + 1]))
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    me = bpy.data.meshes.new('arc')
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new('arc', me)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(m)
    o.location = G(c[0], c[1] + h, c[2])
    return o


def disque(c, r, m, seg=48):
    bm = bmesh.new()
    bmesh.ops.create_circle(bm, cap_ends=True, segments=seg, radius=r)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    me = bpy.data.meshes.new('disque')
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new('disque', me)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(m)
    o.location = G(*c)
    return o


def touffe(c, r, couleurs, n=7):
    """Buisson irrégulier : plusieurs boules aplaties de tailles et de verts différents."""
    for i in range(n):
        a = R.uniform(0, 2 * math.pi)
        d = R.uniform(0, r * 0.6)
        rr = r * R.uniform(0.45, 0.75)
        sphere((c[0] + math.cos(a) * d, c[1] + R.uniform(0, r * 0.35), c[2] + math.sin(a) * d * 0.7), rr,
               mat(R.choice(couleurs), 0.9), scale=(1.1, R.uniform(0.7, 0.95), 1.0))


# ---------------------------------------------------------------- sol et terrain

def sol():
    asph = bpy.data.materials.new('asphalte')
    asph.use_nodes = True
    nt = asph.node_tree
    b = nt.nodes['Principled BSDF']
    b.inputs['Roughness'].default_value = 0.9
    nz = nt.nodes.new('ShaderNodeTexNoise')
    nz.inputs['Scale'].default_value = 25
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].color = srgb('#7b6f7c')
    ramp.color_ramp.elements[1].color = srgb('#8c808c')
    nt.links.new(nz.outputs['Fac'], ramp.inputs['Fac'])
    nt.links.new(ramp.outputs['Color'], b.inputs['Base Color'])
    # abords proches : un cadre autour de l'aire peinte (rien sous la peinture)
    W, D = 2 * PROCHE_X, 2 * PROCHE_Z
    cw, cd = 17.0, 9.6
    for (cx, cz, sx, sz) in ((0, -(D + cd) / 4, W, (D - cd) / 2), (0, (D + cd) / 4, W, (D - cd) / 2),
                             (-(W + cw) / 4, 0, (W - cw) / 2, cd), ((W + cw) / 4, 0, (W - cw) / 2, cd)):
        box((cx, -0.01, cz), (sx, 0.02, sz), asph)
    # fond : la rue jusqu'au pied des immeubles et vers l'horizon, pas au-delà
    for (cx, cz, sx, sz) in ((0, -(PROCHE_Z + 12.2) / 2, 64, 12.2 - PROCHE_Z), (0, (PROCHE_Z + 12.6) / 2, 64, 12.6 - PROCHE_Z),
                             (-(PROCHE_X + 35) / 2, 0, 35 - PROCHE_X, D), ((PROCHE_X + 32) / 2, 0, 32 - PROCHE_X, D)):
        box((cx, -0.01, cz), (sx, 0.02, sz), asph)
    for sz in (-1, 1):
        box((0, 0.07, sz * 11.4 + sz * 0.6), (64, 0.14, 1.6), mat('beton', 0.9))
    # aire peinte : abords bleu-gris, terrain vert, raquettes aux couleurs d'équipe, lignes larges
    # abords en cadre (pas de grande face cachée sous le terrain, elle cuirait noire pour rien)
    for (cx, cz, sx, sz) in ((0, -(cd + 8) / 4, cw, (cd - 8) / 2), (0, (cd + 8) / 4, cw, (cd - 8) / 2),
                             (-(cw + 15) / 4, 0, (cw - 15) / 2, 8), ((cw + 15) / 4, 0, (cw - 15) / 2, 8)):
        box((cx, 0.004, cz), (sx, 0.008, sz), mat('abord', 0.8))
    box((0, 0.01, 0), (15, 0.008, 8), mat('court', 0.75))
    for s, col in ((-1, 'orange'), (1, 'bleu')):
        # raquettes plus sombres que les robots : ardoise côté bleu, terre cuite assombrie côté orange (revue v29)
        zc = '#7a5a50' if col == 'orange' else '#2e4a66'      # brique éteinte, peu rouge : l'orange franc reste aux robots
        box((s * 6.15, 0.016, 0), (2.7, 0.008, 4.9), mat(zc, 0.75))
        anneau((s * 4.8, 0, 0), 1.8, 0.0, 0.0165, mat(zc, 0.75), seg=48,
               a0=(-math.pi / 2 if s < 0 else math.pi / 2), a1=(math.pi / 2 if s < 0 else 3 * math.pi / 2))
    w = mat('ligne', 0.6)
    L = 0.1
    for (c, sz) in (((0, 0.022, -4), (15 + L, 0.004, L)), ((0, 0.022, 4), (15 + L, 0.004, L)),
                    ((-7.5, 0.022, 0), (L, 0.004, 8)), ((7.5, 0.022, 0), (L, 0.004, 8)), ((0, 0.022, 0), (L, 0.004, 8))):
        box(c, sz, w)
    for s in (-1, 1):
        box((s * 6.15, 0.022, -2.45), (2.7, 0.004, L), w)
        box((s * 6.15, 0.022, 2.45), (2.7, 0.004, L), w)
        box((s * 4.8, 0.022, 0), (L, 0.004, 4.9), w)
        a0, a1 = (-math.pi / 2, math.pi / 2) if s < 0 else (math.pi / 2, 3 * math.pi / 2)
        anneau((s * 4.8, 0, 0), 1.85, 1.75, 0.023, w, seg=48, a0=a0, a1=a1)
        anneau((s * 7.5, 0, 0), 5.05, 4.95, 0.023, w, seg=96, a0=a0 + 0.62, a1=a1 - 0.62)
    # rond central et logo
    anneau((0, 0, 0), 1.85, 1.75, 0.023, w)
    anneau((0, 0, 0), 1.75, 0.0, 0.021, mat('#1f5f50', 0.75))
    logo_doge()


def logo_doge():
    """Logo du centre : la tête de Doge, la mascotte de la fresque, en grands aplats nets (haut de la tête au nord)."""
    def rond(u, v, r, c, h):
        anneau((u, 0, -v), r, 0.0, h, mat(c, 0.75), seg=40)
    for su in (-1, 1):                         # oreilles en pointe : coin vers le haut, bord arrondi vers le bas
        anneau((su * 0.78, 0, -1.42), 0.78, 0.0, 0.0235, mat('ocre', 0.75), seg=24,
               a0=math.pi / 2 - su * 0.15 - 0.42, a1=math.pi / 2 - su * 0.15 + 0.42)
    rond(0, 0, 1.12, 'ligne', 0.0238)
    rond(0, 0, 1.05, 'ocre', 0.024)
    rond(0, -0.34, 0.62, 'creme', 0.026)
    for su in (-1, 1):
        rond(su * 0.42, 0.36, 0.23, 'blanc', 0.026)
        rond(su * 0.42 + 0.04, 0.39, 0.1, 'noir', 0.028)
    rond(0, -0.05, 0.19, 'noir', 0.028)
    rond(0, -0.52, 0.22, 'noir', 0.028)
    rond(0, -0.68, 0.12, 'fleur', 0.0295)


# ---------------------------------------------------------------- couverts (volumes = blocs du JSON)

CANS = ['#e8412c', '#f4c430', '#2e86de', '#3fae5a', '#f2612d', '#ff5fa2', '#7b4fd6']


def distributeur(b, team):
    """Tour : distributeur de canettes, faces vitrées des deux côtés longs (±x), grand SODA lumineux."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    col = terne('orange' if team == 'Orange' else 'bleu', 0.45, 0.85)   # orange et bleu purs réservés aux robots
    # caisse crème, couleur d'équipe en bandeau seulement : le joueur de la même équipe ne s'y fond plus
    box((cx, h / 2, cz), (w, h, d), mat('#ece3cf', 0.35), bevel=0.05)
    box((cx, 0.15, cz), (w + 0.02, 0.26, d + 0.02), mat(col, 0.35), bevel=0.02)        # socle
    box((cx, h - 0.03, cz), (w + 0.02, 0.1, d + 0.02), mat(col, 0.35), bevel=0.02)       # corniche
    box((cx, h + 0.02, cz), (w - 0.06, 0.04, d - 0.06), mat('jaune' if team == 'Orange' else 'menthe', 0.6))
    for sx, face in ((-1, 'ouest'), (1, 'est')):
        fx = cx + sx * (w / 2 + 0.006)
        box((fx, 1.9, cz), (0.02, 0.34, d - 0.12), mat('blanc', 0.4, emit=0.9))
        texte('SODA', (fx + sx * 0.02, 1.9, cz), 0.27, col, face=face)
        vz, vw = cz - 0.17, 0.82
        box((fx, 1.22, vz), (0.02, 0.92, vw), mat('#dff3ff', 0.2, emit=0.9))
        for row in range(3):
            y = 0.84 + row * 0.29
            box((fx + sx * 0.02, y, vz), (0.03, 0.015, vw - 0.04), mat('alu', 0.4, 0.6))
            for k in range(4):
                c = CANS[(row * 2 + k + (0 if team == 'Orange' else 3)) % len(CANS)]
                cyl((fx + sx * 0.04, y + 0.1, vz - vw / 2 + 0.13 + k * 0.19), 0.052, 0.18, mat(c, 0.35, 0.4), seg=12)
                cyl((fx + sx * 0.04, y + 0.2, vz - vw / 2 + 0.13 + k * 0.19), 0.04, 0.02, mat('alu', 0.3, 0.8), seg=12)
        bz = cz + 0.47
        box((fx, 1.22, bz), (0.03, 0.92, 0.26), mat('noir', 0.5))
        for i in range(5):
            box((fx + sx * 0.02, 1.52 - i * 0.12, bz), (0.02, 0.07, 0.12), mat(CANS[i], 0.3, emit=1.2))
        box((fx + sx * 0.02, 0.86, bz), (0.02, 0.08, 0.05), mat('alu', 0.3, 0.8))
        # trappe de livraison (d'où sortent les canettes du gag)
        box((fx, 0.42, cz - 0.1), (0.05, 0.2, 0.74), mat('noir', 0.5))
        box((fx + sx * 0.03, 0.47, cz - 0.1), (0.02, 0.08, 0.66), mat('#3a3f46', 0.5))
        texte('POUSSER', (fx + sx * 0.06, 0.36, cz - 0.1), 0.05, 'alu', face=face)
    for sz in (-1, 1):                         # flancs : la canette mascotte qui sourit
        fz = cz + sz * (d / 2 + 0.004)
        box((cx, 1.15, fz), (w * 0.62, 1.25, 0.008), mat('rouge', 0.5))
        box((cx, 1.15, fz + sz * 0.004), (w * 0.62, 0.22, 0.008), mat('blanc', 0.5))
        box((cx, 1.82, fz), (w * 0.5, 0.08, 0.008), mat('alu', 0.4, 0.6))
        for ex in (-0.1, 0.1):
            cyl((cx + ex, 1.45, fz + sz * 0.006), 0.065, 0.008, mat('blanc', 0.5), axis='z', seg=14)
            cyl((cx + ex + 0.015, 1.46, fz + sz * 0.01), 0.03, 0.008, mat('noir', 0.5), axis='z', seg=10)
        for i, (dx, dy, r) in enumerate(((-0.09, 1.33, 25), (0.0, 1.3, 0), (0.09, 1.33, -25))):   # sourire
            o = box((cx + dx, dy, fz + sz * 0.008), (0.1, 0.03, 0.008), mat('noir', 0.5))
            o.rotation_euler = (0, math.radians(r), 0)
        texte('POP!', (cx, 0.8, fz + sz * 0.012), 0.12, 'jaune', face='sud' if sz > 0 else 'nord')


def jardiniere(b):
    """Rail : banc-jardinière en béton, assises en lattes de bois, bac planté (buissons irréguliers, fleurs)."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    box((cx, 0.31, cz), (w, 0.62, d), mat('beton', 0.9), bevel=0.05)
    for s_ in (-1, 1):                         # bandes peintes et petit graffiti
        for i, c in enumerate(('jaune', 'fleur', 'menthe')):
            box((cx - w / 2 + 0.25 + i * 0.22, 0.3, cz + s_ * (d / 2 + 0.003)), (0.14, 0.5, 0.005), mat(c, 0.8))
        cyl((cx + w / 4, 0.32, cz + s_ * (d / 2 + 0.004)), 0.15, 0.005, mat('violet', 0.8), axis='z', seg=10)
    box((cx, 0.635, cz), (w - 0.14, 0.03, d - 0.14), mat('#5a4535', 0.95))
    for s in (-1, 1):
        for i in range(2):
            box((cx, 0.47, cz + s * (d / 2 + 0.035 + i * 0.07)), (w - 0.12, 0.035, 0.06), mat('bois', 0.7))
    long_x = w >= d
    def le_long(t, y):
        return (cx + t * (w / 2 - 0.3), y, cz) if long_x else (cx, y, cz + t * (d / 2 - 0.3))
    touffe(le_long(-0.55, 0.72), 0.36, ['vert', 'vert_f', 'vert_c'], n=6)
    touffe(le_long(0.15, 0.7), 0.2, ['vert_c', 'vert'], n=4)
    g = le_long(0.35, 0.64)
    nain(g[0], g[1], g[2] + 0.12)
    t = le_long(0.7, 0.0)
    cyl((t[0], 0.85, t[2]), 0.035, 0.45, mat('#6b4a32', 0.9), seg=6)
    touffe((t[0], 1.08, t[2]), 0.24, ['vert_f', 'vert'], n=5)
    for i in range(9):
        sphere((cx + R.uniform(-w / 2 + 0.15, w / 2 - 0.15), 0.86 + R.uniform(0, 0.06), cz + R.uniform(-0.15, 0.15)),
               0.035, mat(R.choice(['fleur', 'jaune', 'blanc']), 0.6))


def nain(x, y, z):
    """Nain de jardin planté dans la jardinière (le genre de détail qu'on remarque en passant)."""
    cyl((x, y + 0.1, z), 0.07, 0.2, mat('bleu', 0.7), seg=10)
    sphere((x, y + 0.25, z), 0.06, mat('#f1c7a0', 0.8))
    cyl((x, y + 0.23, z), 0.065, 0.08, mat('blanc', 0.8), r2=0.03, seg=10)
    cyl((x, y + 0.36, z), 0.065, 0.16, mat('rouge', 0.7), r2=0.0, seg=10)


def benne(b):
    """Aile : conteneur à couvercle entrouvert, nervures, poignées, roulettes, autocollant et tag."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    box((cx, 0.12 + (h - 0.27) / 2, cz), (w - 0.06, h - 0.27, d - 0.06), mat('benne', 0.55, 0.15), bevel=0.04)
    for sx in (-1, 1):
        for k in range(4):
            box((cx + sx * (w / 2 - 0.02), 0.6, cz - d / 2 + 0.2 + k * (d - 0.4) / 3), (0.03, 0.8, 0.05), mat('benne_f', 0.6, 0.15))
        cyl((cx + sx * (w / 2 + 0.02), h - 0.32, cz), 0.018, d * 0.6, mat('alu', 0.4, 0.7), axis='z', seg=8)
    for i, sz in enumerate((-1, 1)):
        o = box((cx, h - 0.09, cz + sz * d / 4), (w + 0.02, 0.08, d / 2 - 0.01), mat('benne_f', 0.6, 0.15), bevel=0.035)
        o.rotation_euler = (math.radians(-3 * sz if i == 0 else 40), 0, 0)
        if i:                                  # couvercle entrouvert
            o.location.z += 0.12
    for sx in (-1, 1):
        for sz in (-1, 1):
            cyl((cx + sx * (w / 2 - 0.14), 0.11, cz + sz * (d / 2 - 0.16)), 0.11, 0.07, mat('noir', 0.6), axis='z', seg=12)
            cyl((cx + sx * (w / 2 - 0.14), 0.11, cz + sz * (d / 2 - 0.12)), 0.05, 0.02, mat('jaune', 0.6), axis='z', seg=10)
    for i, c in enumerate(('blanc', 'jaune')):                                                               # autocollants
        o = box((cx - w / 2 - 0.004, 0.55 + 0.2 * i, cz - d / 2 + 0.35 + i * 0.4), (0.008, 0.2, 0.28), mat(c, 0.6))
        o.rotation_euler = (math.radians(8 - 16 * i), 0, 0)
    box((cx + w / 2 + 0.001, 0.75, cz - 0.25), (0.01, 0.2, 0.32), mat('jaune', 0.5))
    texte('TRI', (cx + w / 2 + 0.012, 0.75, cz - 0.25), 0.11, 'noir', face='est')
    texte('YO!', (cx - w / 2 - 0.012, 0.62, cz + 0.15), 0.2, 'rose', face='ouest')


def porte_balles(x, z, team):
    """Plot : présentoir à ballons sur pied, aux couleurs de l'équipe."""
    col = 'orange' if team == 'Orange' else 'bleu'
    cyl((x, 0.04, z), 0.38, 0.08, mat('noir', 0.6, 0.3))
    cyl((x, 0.55, z), 0.05, 1.0, mat(col, 0.4))
    cyl((x, 1.05, z), 0.24, 0.05, mat(col, 0.4))
    cyl((x, 1.08, z), 0.18, 0.02, mat('noir', 0.5))


# ---------------------------------------------------------------- abords du terrain

def grillage():
    """Clôture ouverte : poteaux et trois lisses, sans voile (pas de transparence à remplir sur le Quest)."""
    pt = mat('#8fbdb8', 0.5, 0.3)

    def cote(a, b_, n):
        for i in range(n + 1):
            t = i / n
            cyl((a[0] + (b_[0] - a[0]) * t, 1.5, a[1] + (b_[1] - a[1]) * t), 0.07, 3.0, pt, seg=8)
        tube([(a[0], 0.4, a[1]), (b_[0], 0.4, b_[1])], 0.045, pt, seg=6)
        tube([(a[0], 2.95, a[1]), (b_[0], 2.95, b_[1])], 0.065, mat('jaune', 0.6), seg=8)
    cote((-FX, -FZ), (FX, -FZ), 3)
    cote((-FX, FZ), (-1.2, FZ), 2)       # portillon ouvert au milieu du côté sud
    cote((1.2, FZ), (FX, FZ), 2)
    cote((-FX, -FZ), (-FX, FZ), 2)
    cote((FX, -FZ), (FX, FZ), 2)


def paniers():
    """Un panier derrière chaque camp, planche juste derrière la place de la caméra TV (x = ±9,81)."""
    for sx in (-1, 1):
        col = 'orange' if sx < 0 else 'bleu'
        cyl((sx * 11.3, 1.8, 0), 0.08, 3.6, mat('poteau', 0.5, 0.4), seg=10)
        box((sx * 10.85, 3.35, 0), (0.9, 0.08, 0.08), mat('poteau', 0.5, 0.4))
        box((sx * 10.4, 3.3, 0), (0.06, 1.4, 2.4), mat('blanc', 0.4))
        for dz in (-1.12, 1.12):
            box((sx * 10.36, 3.3, dz), (0.03, 1.4, 0.12), mat(col, 0.5))
        for dy in (-0.64, 0.64):
            box((sx * 10.36, 3.3 + dy, 0), (0.03, 0.12, 2.4), mat(col, 0.5))
        box((sx * 10.36, 3.1, 0), (0.03, 0.5, 0.7), mat(col, 0.5))
        for r in (0.32, 0.3):
            anneau((sx * 10.05, 0, 0), r, r - 0.05, 2.95 + (0.32 - r), mat('orange', 0.4, 0.4))
        cyl((sx * 10.05, 2.72, 0), 0.29, 0.45, mat('blanc', 0.9), r2=0.2, seg=12)


def lampadaires_et_guirlandes():
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * 11.0, sz * 6.4
            cyl((x, 2.7, z), 0.06, 5.4, mat('poteau', 0.5, 0.4), seg=8)
            box((x - sx * 0.25, 5.35, z), (0.55, 0.06, 0.08), mat('poteau', 0.5, 0.4))
            sphere((x - sx * 0.5, 5.25, z), 0.16, mat('fenetre', 0.3, emit=7.0))
    for sz in (-1,):
        pts = [(-FX + i * (2 * FX) / 24, 5.1 - 0.5 * math.sin(math.pi * i / 24), sz * FZ) for i in range(25)]
        tube(pts, 0.022, mat('#4a4450', 0.5))
        for i in range(1, 24, 2):
            c = ['fenetre', 'fleur', 'fenetre', 'menthe'][(i // 2) % 4]
            sphere((pts[i][0], pts[i][1] - 0.07, pts[i][2]), 0.05, mat(c, 0.3, emit=7.0))


def gradins():
    """Petits gradins alu côté nord, hors grillage, avec des affaires oubliées."""
    for k in range(3):
        box((-2.5, 0.35 + k * 0.4, -6.2 - k * 0.45), (6.0, 0.05, 0.4), mat('alu', 0.35, 0.7))
        box((-2.5, 0.17 + k * 0.4, -6.0 - k * 0.45), (6.0, 0.34, 0.03), mat('#8a929b', 0.5, 0.5))
    for i in range(5):
        cyl((-5.4 + i * 1.45, 0.6, -6.9), 0.03, 1.2, mat('poteau', 0.5, 0.5), seg=6)
    sphere((-4.1, 0.86, -6.65), 0.12, mat('orange', 0.6))
    cyl((-1.2, 0.48, -6.2), 0.035, 0.22, mat('menthe', 0.4), seg=10)
    box((0.3, 0.9, -6.65), (0.45, 0.22, 0.28), mat('violet', 0.8), bevel=0.04)


def arbres():
    for (x, z) in ((-13.0, -6.8), (13.4, 6.8), (-13.2, 7.2), (12.8, -7.4)):
        cyl((x, 0.25, z), 0.6, 0.5, mat('beton_f', 0.9), seg=16)
        cyl((x, 1.6, z), 0.12, 2.6, mat('#6b4a32', 0.9), seg=8)
        for (dx, dy, dz, r) in ((0, 3.0, 0, 1.0), (0.7, 3.7, 0.3, 0.8), (-0.6, 3.9, -0.2, 0.75), (0.1, 4.5, 0.1, 0.6)):
            touffe((x + dx, dy, z + dz), r, ['vert', 'vert_f'] if dy < 4 else ['vert_c', 'vert'], n=3)


# ---------------------------------------------------------------- ville (fond)

# 'BRASSERIE' remplace l'ancienne boulangerie peinte : les vraies boulangeries sont les façades modelées
ENSEIGNES = ['PIZZA', 'LAVERIE', 'TABAC', 'SNEAKERS', 'KEBAB', 'BRASSERIE', 'FLEURS', 'CAFÉ']
AUVENTS = [('#e8412c', '#f2a08f'), ('#2e86de', '#9cc6f0'), ('#3fae5a', '#a8dcb4'), ('#f4c430', '#f8e3a0'), ('#7b4fd6', '#c4b0f0')]


def immeuble(x0, wd, ht, base, sz, col, k, mur=False, trottoir=True, vedette=False):
    """Façade côté terrain : rez-de-chaussée commerçant (vitrine, auvent rayé, enseigne), fenêtres à appuis, corniche."""
    front = base - sz * 2.0
    face = 'nord' if sz > 0 else 'sud'
    cxb = x0 + wd / 2
    box((cxb, ht / 2, base), (wd - 0.15, ht, 4), mat(col, 0.9))
    box((cxb, 1.6, front - sz * 0.02), (wd - 0.4, 3.2, 0.05), mat('#5c5560', 0.8))
    # vitrine : lueur chaude douce (pas d'aplat blanc), montants, porte, et des formes d'étagères derrière la vitre
    vw = wd - 1.4
    box((cxb, 1.35, front - sz * 0.05), (vw, 2.1, 0.03), mat('#ffd27a', 0.3, emit=0.6) if vedette else mat('#ffcf8a', 0.3, emit=0.3))
    for i in range(int(vw / 1.3) + 1):
        box((cxb - vw / 2 + i * vw / max(int(vw / 1.3), 1), 1.35, front - sz * 0.08), (0.07, 2.1, 0.03), mat('#3a3436', 0.7))
    box((cxb + vw / 2 - 0.55, 1.2, front - sz * 0.075), (0.85, 1.8, 0.02), mat('#5b4a3e', 0.7))
    nom = ENSEIGNES[k % len(ENSEIGNES)]
    box((cxb, 0.15 if trottoir else 0.012, front - sz * 0.75), (vw, 0.005, 1.2), mat('#ffb36b', 0.9, emit=0.35))   # flaque de lumière
    vitrine_de(nom, cxb, front, sz, vw)
    c1, c2 = AUVENTS[k % len(AUVENTS)]
    nb = int((wd - 0.8) / 0.5)
    for i in range(nb):
        o = box((x0 + 0.65 + i * 0.5, 2.75, front - sz * 0.55), (0.5, 0.04, 1.1), mat(c1 if i % 2 else c2, 0.8))
        o.rotation_euler = (math.radians(18) * sz, 0, 0)
    box((cxb, 3.7, front - sz * 0.06), (min(wd - 1.0, 5.0), 0.6, 0.06), mat(c1, 0.6))
    if vedette:                            # ailleurs, pas de petit texte illisible : l'objet suffit
        texte(nom, (cxb, 3.7, front - sz * 0.1), 0.5, 'noir' if c1 == '#f4c430' else 'blanc', face=face)
    if vedette:
        grossir(lambda: objet_enseigne(nom, cxb + min(wd - 1.0, 5.0) / 2 + 0.9, front, sz), 2.3,
                (cxb + min(wd - 1.0, 5.0) / 2 + 0.9, 2.55, front))      # pivot choisi : l'objet finit vers 4,5 m, au-dessus de l'auvent
    else:
        objet_enseigne(nom, cxb + min(wd - 1.0, 5.0) / 2 + 0.5, front, sz)
    etages = 0 if mur else int((ht - 3.6) / 2.7)
    style = R.choice(['volets', 'baie', 'appuis'])
    volet = R.choice(['#2e86de', '#3fae5a', '#e8412c', '#f4c430', '#4f7f86'])
    cols = max(1, int((wd - 0.8) / 1.7))
    for fy in range(etages):
        y = 4.6 + fy * 2.7
        for fx in range(cols):
            x = x0 + 0.4 + (fx + 0.5) * (wd - 0.8) / cols
            lit = R.random() < 0.4
            fw = 1.35 if style == 'baie' else 0.85
            box((x, y, front - sz * 0.03), (fw, 1.3, 0.04), mat('fenetre' if lit else 'fenetre_off', 0.3, emit=1.8 if lit else 0))
            if style == 'volets':
                for sv in (-1, 1):
                    box((x + sv * 0.62, y, front - sz * 0.05), (0.38, 1.35, 0.03), mat(volet, 0.8))
            elif style == 'baie':
                box((x, y, front - sz * 0.06), (0.05, 1.3, 0.03), mat('blanc', 0.7))
            else:
                box((x, y - 0.72, front - sz * 0.08), (1.0, 0.08, 0.14), mat('corniche', 0.8))
            if R.random() < 0.18:
                box((x, y - 0.55, front - sz * 0.28), (1.0, 0.05, 0.5), mat('noir', 0.6))
                box((x, y - 0.35, front - sz * 0.52), (1.0, 0.4, 0.02), mat('corniche', 0.7))
                if R.random() < 0.6:
                    voisin((x + R.uniform(-0.2, 0.2), y - 0.53, front - sz * 0.3), sz)
            elif fy < 2 and R.random() < 0.12:
                linge(x, y + 0.5, front - sz * 0.12)
    box((cxb, ht - 0.25, front - sz * 0.12), (wd - 0.15, 0.3, 0.25), mat('corniche', 0.8))
    if False:                                           # escalier de secours retiré : vu d en bas, des plaques sombres flottantes
        ex = x0 + wd - 1.4
        for fy in range(etages):
            y = 4.6 + fy * 2.7 - 0.72
            box((ex, y, front - sz * 0.5), (1.9, 0.06, 0.9), mat('#4f7f86', 0.6))
            box((ex, y + 0.5, front - sz * 0.93), (1.9, 0.06, 0.06), mat('#4f7f86', 0.6))
            o = box((ex, y + 1.35, front - sz * 0.5), (2.2, 0.06, 0.35), mat('#4f7f86', 0.6))
            o.rotation_euler = (0, math.radians(38 if fy % 2 else -38), 0)
    toit = R.choice(['pignon', 'mansarde', 'plat', 'pignon'])
    if toit == 'pignon':
        # prisme en boîte tournée de 45° : ses pignons ont des normales justes (le cylindre à 4 côtés les cuisait en noir)
        o = box((cxb, ht, base), (wd - 0.15, 2.83, 2.83), mat(R.choice(['#c8664a', '#8592b8', '#b5654c']), 0.8))
        o.rotation_euler = (math.pi / 4, 0, 0)
    elif toit == 'mansarde':
        box((cxb, ht + 0.8, base), (wd - 0.35, 1.6, 3.3), mat('#8592b8', 0.7), bevel=0.5, seg=1)
        for i in range(max(1, int((wd - 1.0) / 2.2))):
            dx = x0 + 0.8 + (i + 0.5) * (wd - 1.6) / max(1, int((wd - 1.0) / 2.2))
            box((dx, ht + 0.9, front - sz * 0.5), (0.8, 0.9, 0.6), mat('corniche', 0.8))
            box((dx, ht + 0.85, front - sz * 0.19), (0.5, 0.6, 0.03), mat('fenetre' if R.random() < 0.5 else 'fenetre_off', 0.3,
                                                                    emit=1.5 if R.random() < 0.5 else 0))
    if toit == 'plat' and R.random() < 0.8:
        rx = x0 + R.uniform(1.2, wd - 1.2)
        cyl((rx, ht + 1.0, base), 0.8, 1.4, mat('bois', 0.8), seg=14)
        cyl((rx, ht + 1.85, base), 0.85, 0.3, mat('noir', 0.7), r2=0.1, seg=14)


# ---------------------------------------------------------------- façades modelées (méthode de la zone test)
# Les immeubles face au terrain reprennent la façade de tools/blender/zone_test (modelée en code, matières peintes),
# en quatre commerces. Ils sont cuits à part dans leur propre atlas (quartier_facades) : ce sont eux qu'on voit.

FACADES_TEX = int(os.environ.get('FACADES_TEX', '4096'))
FACADE_L = 8.3                                      # largeur d'une façade modelée (mur de 8 m + débords)
COMMERCES = [
    dict(nom='BOULANGERIE', suffixe='', enduit=('#ecc493', '#e2b07f'), devanture='#1f5a57',
         toile=('#c33b35', '#f4e7cf'), pain=('#c4741e', '#f6c260'), geant=True,
         embleme='baguette', lumiere=45.0, corps='#e9c08e'),
    dict(nom='FROMAGERIE', suffixe='_fro', enduit=('#f3e2b0', '#e8d197'), devanture='#2a4f8a',
         toile=('#2e6cc4', '#f4efe0'), pain=('#e8b830', '#fde38a'), geant=True,
         embleme='meule', lumiere=45.0, corps='#efdcaa'),
    dict(nom='PÂTISSERIE', suffixe='_pat', enduit=('#f4d6d2', '#ecc3bf'), devanture='#b8405e',
         toile=('#e0688a', '#fbeef0'), pain=('#c98a5a', '#f7d2a8'), geant=True,
         embleme='gateau', lumiere=45.0, corps='#f0cdc8'),
    dict(nom='ÉPICERIE', suffixe='_epi', enduit=('#cfe0d2', '#bcd2c2'), devanture='#7a2a33',
         toile=('#3f8f4a', '#eef3e4'), pain=('#d9732a', '#f2b24a'), geant=True,
         embleme='cagette', lumiere=45.0, corps='#c6dcca'),
]


NB_FACADES = [0]


def facade_zone(x0, base, sz, k):
    """Façade modelée de la zone test, posée face au terrain ; corps d'immeuble en boîte derrière."""
    import zone_test as Z
    c = COMMERCES[NB_FACADES[0] % len(COMMERCES)]
    NB_FACADES[0] += 1
    print(f"[quartier] façade modelée {c['nom']} x={x0:.1f} côté {sz}")
    Z.VAR.update({cle: v for cle, v in c.items() if cle in Z.VAR})
    avant = set(bpy.data.objects)
    Z.facade(avec_trottoir=False, avec_ardoise=(k % 2 == 0))
    neufs = [o for o in bpy.data.objects if o not in avant]
    bpy.context.view_layer.update()                # matrix_world à jour (pièces placées par location)
    front = base - sz * 2.0
    cx = x0 + FACADE_L / 2
    # repère zone : mur dans le plan y=0, face vers -y, sol à z=0 ; repère Blender de la carte : y = -z de jeu
    T = Matrix.Translation((cx + 0.4 * (1 if sz < 0 else -1), -front, 0.15))
    if sz > 0:                                     # côté sud : la façade regarde +y
        T = T @ Matrix.Rotation(math.pi, 4, 'Z')
    for o in neufs:
        o.matrix_world = T @ o.matrix_world
        o['facade_zone'] = True
        if o.type == 'MESH' and len(o.data.polygons) > 300:      # budget Quest : formes courbes allégées
            md = o.modifiers.new('allege', 'DECIMATE')
            md.ratio = 0.5
            dg = bpy.context.evaluated_depsgraph_get()
            me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
            o.modifiers.clear()
            o.data = me
    corps = box((cx, 5.2, base + sz * 0.25), (FACADE_L - 0.1, 10.4, 3.5), mat(c['corps'], 0.9))
    corps['facade_zone'] = True
    if FLAQUE_W > 0:                               # flaque de lumière chaude sur le trottoir, devant la vitrine
        lp = bpy.data.lights.new('flaque', 'AREA')
        lp.shape = 'RECTANGLE'
        lp.size, lp.size_y = FACADE_L * 0.7, 1.6
        lp.energy = FLAQUE_W
        lp.color = (1.0, 0.7, 0.4)
        lo = bpy.data.objects.new('flaque', lp)
        bpy.context.scene.collection.objects.link(lo)
        devant = front - (1.0 if front > 0 else -1.0) * 1.3
        lo.location = G(cx, 2.7, devant)           # lampe tournée vers le sol (axe -Z par défaut)


def fresque(x, y, front, sz, w, h):
    """Grande fresque figurative : Doge la mascotte esquive une canette géante, « ESQUIVE ! » en lettres épaisses."""
    face = 'nord' if sz > 0 else 'sud'
    z = front - sz * 0.04

    def plat(px, py, r, c, dz, seg=40, rot=0.0):
        o = cyl((px, py, z - sz * dz), r, 0.02, mat(c, 0.8), axis='z', seg=seg)
        o.rotation_euler = (math.pi / 2, rot, 0)
        return o
    box((x, y, z), (w, h, 0.03), mat('#2fb3a0', 0.9))                       # fond menthe uni
    for i in range(7):                                                      # rayons de soleil derrière la mascotte
        o = box((x - w * 0.18, y + 0.4, z - sz * 0.01), (0.45, h * 0.65, 0.02), mat('#5fd0bf', 0.9))
        o.rotation_euler = (0, math.radians(i * 26 - 78), 0)
    dx = x - w * 0.18
    # Doge : tête ronde inclinée (il esquive), oreilles, museau, yeux paniqués, langue
    plat(dx - 1.25, y + 2.0, 0.55, 'ocre', 0.03, seg=3, rot=-math.pi / 2 + 0.35)
    plat(dx + 0.95, y + 2.15, 0.55, 'ocre', 0.03, seg=3, rot=-math.pi / 2 - 0.35)
    plat(dx, y + 0.6, 1.75, 'ocre', 0.04)
    plat(dx + 0.15, y + 0.05, 1.0, 'creme', 0.05)
    plat(dx + 0.15, y + 0.55, 0.3, 'noir', 0.06)
    for ex in (-0.7, 0.85):
        plat(dx + ex, y + 1.25, 0.36, 'blanc', 0.06)
        plat(dx + ex + 0.12, y + 1.3, 0.13, 'noir', 0.07)
    plat(dx + 0.15, y - 0.25, 0.38, 'noir', 0.06)
    plat(dx + 0.25, y - 0.55, 0.22, 'fleur', 0.07)
    # la canette géante qui le frôle, traits de vitesse
    cx_ = x + w * 0.2
    o = box((cx_, y + 1.0, z - sz * 0.05), (1.1, 2.0, 0.02), mat('rouge', 0.7))
    o.rotation_euler = (0, math.radians(-25), 0)
    o = box((cx_, y + 1.0, z - sz * 0.06), (1.1, 0.35, 0.02), mat('blanc', 0.7))
    o.rotation_euler = (0, math.radians(-25), 0)
    for i in range(4):
        box((cx_ + 0.95 + i * 0.1, y + 0.3 + i * 0.45, z - sz * 0.05), (1.0 - i * 0.15, 0.1, 0.02), mat('blanc', 0.8))
    # titre sur bandeau uni, sous les dessins (rien ne le traverse)
    box((x, y - h / 2 + 0.75, z - sz * 0.04), (w - 0.4, 1.2, 0.02), mat('jaune', 0.8))
    texte('ESQUIVE !', (x, y - h / 2 + 0.75, z - sz * 0.07), 0.95, 'noir', face=face)


def vitrine_de(nom, cxb, front, sz, vw):
    """Intérieur de vitrine propre à chaque commerce : une grosse forme qui se lit de loin."""
    zf = front - sz * 0.08
    if nom == 'LAVERIE':
        for i in range(int((vw - 1.6) / 0.9)):
            px = cxb - vw / 2 + 0.6 + i * 0.9
            box((px, 0.95, zf), (0.8, 1.0, 0.03), mat('blanc', 0.5))
            o = cyl((px, 1.0, zf - sz * 0.03), 0.3, 0.03, mat('alu', 0.3, 0.8), axis='z', seg=20)
            cyl((px, 1.0, zf - sz * 0.05), 0.22, 0.03, mat('#5b7fa6', 0.3), axis='z', seg=20)
    elif nom == 'BOULANGERIE':
        box((cxb - 0.4, 0.9, zf), (vw - 2.2, 0.06, 0.25), mat('bois', 0.7))
        for i in range(int((vw - 2.4) / 0.5)):
            sphere((cxb - 0.4 - (vw - 2.4) / 2 + 0.25 + i * 0.5, 1.05, zf - sz * 0.05), 0.16, mat('#d9a25a', 0.8), scale=(1.4, 0.7, 0.8))
        for i in range(3):
            o = cyl((cxb - 1.6 + i * 0.5, 1.55, zf), 0.06, 0.9, mat('#c98b45', 0.8), seg=8)
            o.rotation_euler = (0, math.radians(12 - i * 12), 0)
    elif nom == 'FLEURS':
        for i in range(int((vw - 1.4) / 0.6)):
            px = cxb - vw / 2 + 0.5 + i * 0.6
            cyl((px, 0.25, front - sz * 0.45), 0.2, 0.4, mat('#b5643c', 0.8), r2=0.15, seg=10)
            touffe((px, 0.62, front - sz * 0.45), 0.2, ['vert', 'fleur', 'jaune', 'rose'], n=4)
    else:
        for j in range(2):
            box((cxb - 0.4, 0.8 + j * 0.6, zf), (vw - 2.2, 0.05, 0.02), mat('#7a5a3e', 0.7))
        c = {'PIZZA': 'rouge', 'TABAC': 'rouge', 'SNEAKERS': 'blanc', 'KEBAB': 'ocre', 'CAFÉ': 'bois', 'BRASSERIE': 'bois'}.get(nom, 'jaune')
        box((cxb - 0.4, 1.15, zf - sz * 0.01), (vw - 2.4, 0.6, 0.02), mat(c, 0.8))


def grossir(faire, f, pivot):
    """Construit avec faire() puis agrandit d'un facteur f autour du pivot (repère de jeu) : enseigne vedette."""
    from mathutils import Matrix
    avant = set(bpy.context.scene.objects)
    faire()
    bpy.context.view_layer.update()
    p = Vector(G(*pivot))
    m = Matrix.Translation(p) @ Matrix.Scale(f, 4) @ Matrix.Translation(-p)
    for o in set(bpy.context.scene.objects) - avant:
        o.matrix_world = m @ o.matrix_world


def tourner(faire, deg, pivot):
    """Construit avec faire() puis tourne de deg degrés autour de la verticale passant par le pivot (repère de jeu)."""
    from mathutils import Matrix
    avant = set(bpy.context.scene.objects)
    faire()
    bpy.context.view_layer.update()
    p = Vector(G(*pivot))
    m = Matrix.Translation(p) @ Matrix.Rotation(math.radians(deg), 4, 'Z') @ Matrix.Translation(-p)
    for o in set(bpy.context.scene.objects) - avant:
        o.matrix_world = m @ o.matrix_world


def pencher(faire, deg, pivot):
    """Construit avec faire() puis penche de deg degrés sur le côté, autour des pieds (repère de jeu) : public moins raide."""
    avant = set(bpy.context.scene.objects)
    faire()
    bpy.context.view_layer.update()
    p = Vector(G(*pivot))
    m = Matrix.Translation(p) @ Matrix.Rotation(math.radians(deg), 4, 'Y') @ Matrix.Translation(-p)
    for o in set(bpy.context.scene.objects) - avant:
        o.matrix_world = m @ o.matrix_world


REPERES = set()
NUM_PERS = 0


def repere(faire):
    """Construit un repère géant : ses objets gardent leurs couleurs franches (le reste du fond est adouci)."""
    avant = {o.name for o in bpy.context.scene.objects}
    faire()
    REPERES.update(o.name for o in bpy.context.scene.objects if o.name not in avant)


def adoucir(objs):
    """Fond derrière le grillage : couleurs désaturées d'environ un tiers et tirées vers le lavande du ciel, lumières des
    fenêtres baissées. Le terrain, les couverts et les repères gardent le plus fort contraste."""
    lav = srgb('#b3a9d0')
    copies = {}

    def terne(c, k):
        lum = 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]
        return tuple((x + (lum - x) * 0.3) * (1 - k) + l * k for x, l in zip(c[:3], lav[:3])) + (1.0,)
    for o in objs:
        if o.name in REPERES:
            continue
        for slot in o.material_slots:
            m = slot.material
            if m is None:
                continue
            if m.name not in copies:
                t = m.copy()
                b = t.node_tree.nodes['Principled BSDF']
                b.inputs['Base Color'].default_value = terne(b.inputs['Base Color'].default_value, 0.12)
                b.inputs['Emission Color'].default_value = terne(b.inputs['Emission Color'].default_value, 0.0)
                b.inputs['Emission Strength'].default_value *= 0.6
                copies[m.name] = t
            slot.material = copies[m.name]


def objet_enseigne(nom, x, front, sz):
    """Enseigne en volume accrochée à la façade, à côté du nom : on reconnaît le commerce sans lire."""
    z = front - sz * 0.45
    y = 3.4
    cyl((x, y + 0.55, front - sz * 0.22), 0.025, 0.45, mat('noir', 0.5), axis='z', seg=6)
    if nom == 'BOULANGERIE':
        cyl((x, y, z), 0.16, 1.5, mat('#d9a25a', 0.8), axis='x', seg=14)
        for i in range(3):
            o = box((x - 0.45 + i * 0.45, y + 0.13, z), (0.18, 0.03, 0.1), mat('creme', 0.8))
    elif nom == 'PIZZA':
        o = cyl((x, y, z), 0.6, 0.06, mat('jaune', 0.8), axis='z', seg=3)
        o.rotation_euler = (math.pi / 2, math.pi / 2, 0)
        box((x, y + 0.32, z), (1.05, 0.12, 0.08), mat('#c98b45', 0.8))
        for (px, py) in ((-0.15, 0.1), (0.18, 0.12), (0.0, -0.15)):
            cyl((x + px, y + py, z - sz * 0.04), 0.08, 0.02, mat('rouge', 0.7), axis='z', seg=10)
    elif nom in ('CAFÉ', 'BRASSERIE'):
        cyl((x, y, z), 0.28, 0.5, mat('blanc', 0.5), r2=0.22, seg=16)
        cyl((x, y + 0.24, z), 0.24, 0.02, mat('#6b4a32', 0.8), seg=16)
        cyl((x + 0.32, y, z), 0.11, 0.05, mat('blanc', 0.5), axis='z', seg=12)
    elif nom == 'SNEAKERS':
        box((x, y - 0.18, z), (0.9, 0.1, 0.36), mat('blanc', 0.5), bevel=0.04)
        box((x - 0.1, y, z), (0.7, 0.3, 0.32), mat('rouge', 0.6), bevel=0.08)
        sphere((x + 0.28, y - 0.06, z), 0.17, mat('rouge', 0.6), scale=(1.3, 0.8, 1.0))
    elif nom == 'KEBAB':
        cyl((x, y, z), 0.3, 0.9, mat('#a86a3a', 0.9), r2=0.12, seg=12)
        cyl((x, y, z), 0.02, 1.2, mat('alu', 0.3, 0.8), seg=6)
    elif nom == 'TABAC':
        o = box((x, y, z), (0.5, 0.5, 0.12), mat('rouge', 0.6))
        o.rotation_euler = (0, math.radians(45), 0)
    elif nom == 'LAVERIE':
        cyl((x, y, z), 0.32, 0.12, mat('blanc', 0.5), axis='z', seg=20)
        cyl((x, y, z - sz * 0.07), 0.2, 0.02, mat('bleu', 0.4), axis='z', seg=20)
    else:
        touffe((x, y, z), 0.3, ['fleur', 'rose', 'jaune'], n=5)


def voisin(c, sz):
    """Voisin accoudé au balcon : forme plate et opaque, bras posé sur la rambarde."""
    x, y, z = c
    col = R.choice(['rouge', 'bleu', 'jaune', 'menthe', 'violet', 'blanc'])
    box((x, y + 0.45, z), (0.4, 0.6, 0.22), mat(col, 0.8), bevel=0.06)
    sphere((x, y + 0.92, z), 0.15, mat(R.choice(['#f1c7a0', '#c98e62', '#8a5a3c']), 0.8))
    if R.random() < 0.5:
        o = box((x + 0.3, y + 0.8, z - sz * 0.05), (0.08, 0.45, 0.08), mat(col, 0.8))
        o.rotation_euler = (0, math.radians(-30), 0)


def linge(x, y, z):
    """Fil à linge sous la fenêtre : trois vêtements colorés."""
    tube([(x - 0.6, y, z - 0.0), (x + 0.6, y, z)], 0.02, mat('blanc', 0.5), seg=4)
    for i, c in enumerate(R.sample(['rouge', 'bleu', 'jaune', 'blanc', 'fleur'], 3)):
        box((x - 0.4 + i * 0.4, y - 0.22, z), (0.28, 0.4, 0.02), mat(c, 0.9))


def chat(x, y, z, col):
    """Chat assis qui regarde le match."""
    sphere((x, y + 0.14, z), 0.15, mat(col, 0.9), scale=(0.8, 1.1, 0.9))
    sphere((x, y + 0.36, z - 0.02), 0.1, mat(col, 0.9))
    for ex in (-0.05, 0.05):
        o = cyl((x + ex, y + 0.46, z - 0.02), 0.045, 0.02, mat(col, 0.9), axis='z', seg=3)
        o.rotation_euler = (math.pi / 2, -math.pi / 2, 0)
    tube([(x, y + 0.04, z + 0.12), (x + 0.12, y + 0.05, z + 0.2), (x + 0.2, y + 0.2, z + 0.18)], 0.025, mat(col, 0.9), seg=6)


def camionnette(x, z, sens):
    """Camionnette de livraison garée dans la rue (pizzas), pour que la rue ne soit pas vide."""
    box((x, 1.15, z), (4.6, 1.8, 1.9), mat('creme', 0.6), bevel=0.2, seg=3)
    box((x + sens * 1.9, 0.95, z), (0.9, 1.3, 1.85), mat('creme', 0.6), bevel=0.25, seg=3)
    box((x + sens * 2.05, 1.25, z), (0.5, 0.5, 1.7), mat('#3a4a5e', 0.2))
    box((x, 1.0, z), (4.62, 0.3, 1.92), mat('rouge', 0.6))
    for wx in (-1.5, 1.5):
        for wz in (-0.85, 0.85):
            cyl((x + wx, 0.35, z + wz), 0.35, 0.25, mat('noir', 0.7), axis='z', seg=14)
    texte('PIZZA EXPRESS', (x - 0.3, 1.6, z - 0.97), 0.3, 'rouge', face='sud')


def metro():
    """Métro aérien côté nord : piles, tablier à garde-corps, rame de trois voitures à nez arrondi."""
    z = -8.6
    for i in range(1, 9, 2):                # piles tous les 16 m, aucune en face du milieu du terrain
        x = -32 + i * 8
        box((x, 2.9, z), (0.7, 5.8, 0.7), mat('beton_f', 0.9))
        box((x, 5.95, z), (1.6, 0.3, 2.8), mat('beton', 0.9))
    box((0, 6.3, z), (64, 0.6, 2.8), mat('beton', 0.9))
    for sz in (-1, 1):
        box((0, 6.95, z + sz * 1.35), (64, 0.05, 0.05), mat('poteau', 0.5, 0.5))
        for i in range(33):
            cyl((-32 + i * 2, 6.78, z + sz * 1.35), 0.025, 0.35, mat('poteau', 0.5, 0.5), seg=6)
    for k in range(3):
        x = -9.6 + k * 4.5
        box((x, 7.75, z), (4.3, 1.9, 2.3), mat('#2e86de', 0.4, 0.3), bevel=0.3, seg=3)
        for j in range(3):
            boule((x - 1.2 + j * 1.2, 7.95, z + 1.12), 0.17, mat(R.choice(['#f1c7a0', '#c98e62', '#8a5a3c']), 0.8), u=8, v=5)
        box((x, 7.95, z + 1.16), (3.7, 0.55, 0.02), mat('fenetre', 0.3, emit=1.4))
        box((x, 7.3, z + 1.16), (4.1, 0.14, 0.02), mat('orange', 0.5))
        for bx in (-1.4, 1.4):
            box((x + bx, 6.75, z), (0.9, 0.3, 1.8), mat('noir', 0.7))
    sphere((-11.75, 7.75, z), 1.05, mat('#2e86de', 0.4, 0.3), scale=(0.55, 0.9, 1.1))
    box((-12.2, 8.0, z), (0.05, 0.5, 1.4), mat('noir', 0.3))


def ville():
    for sz, base in ((-1, -14.2), (1, 14.6)):
        x, k = -30.0, (0 if sz < 0 else 3)
        while x < 30:
            wd = R.uniform(6.5, 9.5)
            ht = R.uniform(11, 18)
            col = R.choice(['brique2', 'enduit', '#8fd3bd', 'ocre', 'creme', '#e0b040', '#eea3b5', '#9fb3c4'])
            if sz < 0 and k == 2:            # trouée sur le ciel : petit square, pas d'immeuble
                square(x + wd / 2, base, wd)
                x += wd
                k += 1
                continue
            if sz < 0 and k == 4:            # immeuble bas à toit-terrasse
                ht = 6.2
            if abs(x + FACADE_L / 2) < 23 and not (sz > 0 and k in (5, 7, 8)) and not (sz < 0 and k == 4):
                facade_zone(x, base, sz, k)                     # face au terrain : façade modelée
                x += FACADE_L
                k += 1
                continue
            immeuble(x, wd, ht, base, sz, col, k, mur=(sz > 0 and k == 5), vedette=(abs(x + wd / 2) < 13))
            if sz < 0 and k == 4:
                terrasse(x + wd / 2, ht, base, wd)
            if sz > 0 and k == 7:            # tour d'angle ronde
                tour_ronde(x + wd, ht, base, sz)
            if sz > 0 and k == 8:            # château d'eau peint
                repere(lambda: chateau_eau(x + wd / 2, ht, base))
            if R.random() < 0.7 and not (sz < 0 and k == 4):   # second plan de toits
                toits_loin(x + wd / 2, base + sz * 7.0, wd, ht + R.uniform(2, 7))
            if sz > 0 and k == 5:
                repere(lambda: fresque(x + wd / 2, 7.4, base - sz * 2.0, sz, wd - 1.2, 5.0))
            x += wd
            k += 1
    def panneau():
        box((12.0, 7.4, 12.5), (7.0, 2.9, 0.2), mat('blanc', 0.5, emit=0.25))
        texte('DOGEBALL', (12.0, 7.4, 12.38), 1.3, 'orange', face='nord')
    repere(panneau)
    repere(metro)
    # canette géante dans l'axe du terrain, sur la rue basse de l'ouest : vue en entier depuis le camp bleu
    box((-36.0, 2.6, 0.0), (4.4, 5.2, 6.0), mat('brique2', 0.9))
    repere(lambda: grossir(lambda: tourner(lambda: canette_geante(-36.0, 5.2, 0.0), 90, (-36.0, 5.2, 0.0)),
                           1.8, (-36.0, 5.2, 0.0)))
    repere(enseigne_geante)
    sol_patine()
    facades_est()
    facades_est(-1, 5.6, 7.4, 4)
    facades_est(-1, 8.5, 11.0, 6, recul=8.0)
    spectateurs()
    camionnette(-4.0, -9.6, 1)
    chat(-1.0, 1.17, -7.1, 'noir')
    chat(-4.6, 2.05, -9.6, '#f2a65a')


def square(x, base, wd):
    """Trouée entre deux immeubles : un petit square (arbre, muret, banc) qui ouvre le ciel."""
    z = base
    box((x, 0.3, z + 1.0), (wd - 0.4, 0.6, 0.3), mat('beton', 0.9))
    cyl((x - 1.2, 1.4, z), 0.12, 2.8, mat('#6b4a32', 0.9), seg=8)
    for (dx, dy, dz, r) in ((0, 3.0, 0, 1.3), (0.8, 3.8, 0.3, 1.0), (-0.7, 3.9, -0.2, 0.9)):
        touffe((x - 1.2 + dx, dy, z + dz), r, ['vert', 'vert_f', 'vert_c'], n=3)
    box((x + 1.4, 0.45, z + 0.4), (1.6, 0.06, 0.45), mat('bois', 0.8))
    box((x + 1.4, 0.75, z + 0.62), (1.6, 0.45, 0.05), mat('bois', 0.8))


def terrasse(x, ht, base, wd):
    """Toit-terrasse de l'immeuble bas : parasol, transats, linge, plantes."""
    box((x, ht + 0.5, base - 1.9), (wd - 0.2, 0.9, 0.08), mat('corniche', 0.8))
    cyl((x - 1.5, ht + 1.1, base), 0.03, 2.2, mat('alu', 0.4, 0.7), seg=6)
    cyl((x - 1.5, ht + 2.2, base), 1.3, 0.5, mat('rouge', 0.7), r2=0.05, seg=10)
    for i in range(2):
        o = box((x + 0.5 + i * 1.0, ht + 0.3, base), (0.5, 0.06, 1.3), mat('jaune', 0.7))
        o.rotation_euler = (math.radians(15), 0, 0)
    tube([(x - wd / 2 + 0.4, ht + 1.8, base - 1.0), (x + wd / 2 - 0.4, ht + 1.8, base - 1.0)], 0.02, mat('blanc', 0.5), seg=4)
    for i, c in enumerate(['bleu', 'jaune', 'fleur', 'blanc', 'menthe']):
        box((x - wd / 2 + 1.0 + i * (wd - 2) / 4, ht + 1.55, base - 1.0), (0.4, 0.5, 0.02), mat(c, 0.9))
    for i in range(3):
        touffe((x + wd / 2 - 0.8 - i * 0.7, ht + 0.4, base - 1.5), 0.3, ['vert', 'fleur'], n=3)


def tour_ronde(x, ht, base, sz):
    """Immeuble d'angle arrondi : tourelle ronde plus haute, toit conique."""
    z = base - sz * 1.0
    cyl((x, (ht + 3) / 2, z), 2.0, ht + 3, mat('creme', 0.9), seg=16)
    cyl((x, ht + 3 + 1.3, z), 2.2, 2.6, mat('#4a5568', 0.8), r2=0.1, seg=16)
    for fy in range(int((ht - 3) / 2.7)):
        for a in (-0.5, 0.0, 0.5):
            px, pz = x + math.sin(a) * 2.02, z - sz * math.cos(a) * 2.02
            box((px, 4.6 + fy * 2.7, pz), (0.7, 1.2, 0.05), mat('fenetre_off', 0.3), rot=a * sz)


def chateau_eau(x, ht, base):
    """Château d'eau en bois sur le toit, peint aux couleurs du quartier avec un gros « DOGE »."""
    for dx in (-1.2, 1.2):
        for dz in (-1.2, 1.2):
            cyl((x + dx, ht + 1.2, base + dz), 0.08, 2.4, mat('noir', 0.6), seg=6)
    cyl((x, ht + 4.0, base), 2.0, 3.2, mat('jaune', 0.8, emit=0.35), seg=18)
    cyl((x, ht + 6.2, base), 2.1, 1.3, mat('rouge', 0.7, emit=0.25), r2=0.1, seg=18)
    texte('DOGE', (x, ht + 4.0, base - 2.05), 0.9, 'marine', face='nord')


def enseigne_geante():
    """Enseigne géante sur les toits de l'est (face au terrain) : PIZZA et sa part, visible de tous les quarts."""
    x = 31.5
    for dz in (-3.0, 3.0):
        cyl((x + 1.0, 12.0, dz), 0.12, 8.0, mat('noir', 0.6), seg=8)
    box((x, 14.5, 0), (0.2, 3.0, 9.0), mat('rouge', 0.6))
    texte('PIZZA', (x - 0.12, 14.5, 1.2), 2.0, 'blanc', face='ouest')
    cyl((x - 0.4, 14.5, -3.0), 1.4, 0.6, mat('jaune', 0.7), axis='x', seg=3)      # part pointe en bas, en volume
    box((x - 0.4, 15.25, -3.0), (0.6, 0.35, 2.5), mat('ocre', 0.8), bevel=0.12)       # croûte
    for (dy, dz) in ((0.2, -2.9), (-0.4, -3.4), (-0.3, -2.5)):
        cyl((x - 0.72, 14.5 + dy, dz), 0.2, 0.05, mat('rouge', 0.6), axis='x', seg=10)


def sol_patine():
    """Usure : rustines sur le terrain, marelle et dessins à la craie sur le trottoir sud."""
    for (x, z, w, d) in ((-3.2, 2.6, 1.1, 0.7), (5.4, -3.0, 0.8, 0.9), (1.5, 1.4, 0.6, 0.5), (-6.4, -1.3, 0.9, 0.6)):
        box((x, 0.0135, z), (w, 0.002, d), mat('#478f7c', 0.85))
    craie = mat('#f4f1ea', 0.9)
    for i, (dx, dz) in enumerate(((0, 0), (0, 0.6), (-0.3, 1.2), (0.3, 1.2), (0, 1.8), (-0.3, 2.4), (0.3, 2.4))):
        x, z = -4.0 + dz, 7.6 + dx
        for (cx, cz, sx, sz_) in ((x - 0.28, z, 0.04, 0.56), (x + 0.28, z, 0.04, 0.56), (x, z - 0.28, 0.56, 0.04), (x, z + 0.28, 0.56, 0.04)):
            box((cx, 0.004, cz), (sx, 0.002, sz_), craie)
    for i in range(7):                       # passage piéton qui mène au portillon
        box((-2.1 + i * 0.7, 0.004, 9.7), (0.42, 0.002, 3.4), mat('ligne', 0.85))
    anneau((2.5, 0, 7.4), 0.5, 0.44, 0.004, craie, seg=24)
    anneau((2.5, 0, 7.4), 0.12, 0.0, 0.004, mat('jaune', 0.9), seg=12)


def canette_geante(x, ht, base):
    """Canette gonflable géante sur le toit d'en face, penchée, qui fait un clin d'œil à l'ours de la fresque."""
    from mathutils import Matrix
    avant = set(bpy.context.scene.objects)
    y0 = ht + 0.3
    box((x, ht + 0.15, base), (3.6, 0.3, 3.0), mat('beton', 0.7))
    cyl((x, y0 + 2.6, base), 1.4, 5.2, mat('rouge', 0.5, emit=0.45), seg=20)      # gonflable éclairé de l'intérieur
    cyl((x, y0 + 2.6, base), 1.42, 1.1, mat('blanc', 0.5, emit=0.45), seg=20)
    cyl((x, y0 + 5.25, base), 1.2, 0.12, mat('alu', 0.3, emit=0.3), seg=20)
    cyl((x, y0 + 0.02, base), 1.2, 0.08, mat('alu', 0.3, emit=0.3), seg=20)
    zf = base + 1.42
    for ex, ferme in ((-0.5, False), (0.5, True)):
        if ferme:
            box((x + ex, y0 + 3.9, zf), (0.55, 0.12, 0.05), mat('noir', 0.5))
        else:
            cyl((x + ex, y0 + 3.9, zf), 0.3, 0.05, mat('blanc', 0.5), axis='z', seg=16)
            cyl((x + ex + 0.05, y0 + 3.9, zf + 0.03), 0.14, 0.05, mat('noir', 0.5), axis='z', seg=12)
    for dx, r in ((-0.35, 20), (0.0, 0), (0.35, -20)):
        o = box((x + dx, y0 + 3.3 + abs(dx) * 0.4, zf), (0.4, 0.1, 0.05), mat('noir', 0.5))
        o.rotation_euler = (0, math.radians(r), 0)
    texte('POP!', (x, y0 + 2.6, zf + 0.04), 0.7, 'rouge', face='sud')
    for sx in (-1, 1):                      # haubans
        tube([(x + sx * 1.3, y0 + 4.5, base), (x + sx * 1.7, ht + 0.3, base + 1.0)], 0.02, mat('noir', 0.5), seg=4)
    bpy.context.view_layer.update()
    p = Vector(G(x, y0, base))
    m = Matrix.Translation(p) @ Matrix.Rotation(math.radians(-10), 4, 'Y') @ Matrix.Translation(-p)
    for o in set(bpy.context.scene.objects) - avant:
        o.matrix_world = m @ o.matrix_world


def toits_loin(x, z, wd, h):
    """Second plan de toits derrière la rue : volume simple, cheminées, antenne ou château d'eau (silhouette)."""
    col = R.choice(['#b87a6a', '#9a7a8a', '#c29a6a', '#8a8aa0'])
    box((x, h / 2, z), (wd * R.uniform(0.7, 1.0), h, 5.0), mat(col, 0.9))
    for i in range(R.randint(1, 3)):
        box((x + R.uniform(-wd / 3, wd / 3), h + 0.6, z + R.uniform(-1.5, 1.5)), (0.5, 1.2, 0.5), mat('brique2', 0.9))
    if R.random() < 0.35:
        cyl((x, h + 1.8, z), 1.0, 1.6, mat('bois', 0.8), seg=10)
        cyl((x, h + 2.85, z), 1.05, 0.5, mat('noir', 0.7), r2=0.1, seg=10)


def facades_est(sens=1, hmin=8.5, hmax=12.5, k=2, recul=0.0):
    """Ferme l'horizon à l'est (sens 1, dos au soleil couchant : immeubles que le soleil dore) ou à l'ouest (sens -1 :
    rue basse en contre-jour, assez loin pour que son ombre n'atteigne pas le terrain). Construits comme une rue normale
    puis tournés d'un quart de tour autour de la verticale."""
    from mathutils import Matrix
    avant = set(bpy.context.scene.objects)
    x = -16.4
    while x < 16.4:
        wd = min(R.uniform(6.0, 8.5), 16.4 - x + 0.01)
        if wd < 3.0:
            break
        immeuble(x, wd, R.uniform(hmin, hmax), 14.6, 1,
                 R.choice(['ocre', 'creme', 'enduit', 'brique2', '#8fd3bd', '#e0b040', '#eea3b5']), k, trottoir=False)
        x += wd
        k += 1
    m = Matrix.Translation((18.4 + recul if sens > 0 else -21.4 - recul, 0, 0)) @ Matrix.Rotation(sens * math.pi / 2, 4, 'Z')
    bpy.context.view_layer.update()        # sans ça, matrix_world des objets neufs ne tient pas compte de leur position
    for o in set(bpy.context.scene.objects) - avant:
        o.matrix_world = m @ o.matrix_world


def spectateurs():
    """Public du quartier derrière le grillage et sur les gradins : silhouettes simples, une ou deux couleurs chacune.
    Chaque silhouette est marquée pour le balancement joué dans Godot (voir bouger())."""
    G_ = 1.35                                  # moins de monde, mais plus grand et plus lisible depuis le terrain
    groupes = [(-7.4, 6.9, 2), (3.6, 7.0, 2), (5.8, -7.0, 1)]
    for (gx, gz, n) in groupes:
        for i in range(n):
            c = (gx + i * 0.75 + R.uniform(-0.1, 0.1), 0.0, gz + R.uniform(-0.2, 0.2))
            a = POSE.uniform(-7, 7)
            bouger(lambda c=c, gz=gz, i=i, a=a: grossir(lambda: pencher(lambda: personne(c, gz > 0, pancarte=(i == 1)), a, c), G_, c),
                   c, 1.8 * G_, 1 if i == 1 else 0)
    for (f, x, z, h, sorte) in ((chien, -5.6, 6.6, 0.8, 0), (mamie, -1.4, 6.9, 1.7, 0), (porte_enfant, 0.8, -7.0, 2.7, 0),
                                (sur_chaise, 8.0, 6.9, 1.5, 0), (main_mousse, -4.6, 6.9, 2.6, 1), (megaphone, -8.6, -6.9, 1.8, 1)):
        bouger(lambda f=f, x=x, z=z: grossir(lambda: f(x, z), G_, (x, 0.0, z)), (x, 0.0, z), h * G_, sorte)
    for (x, k) in ((-4.6, 0), (-2.8, 1), (-0.8, 2)):
        c = (x, 0.37 + k * 0.4, -6.2 - k * 0.45)
        a = POSE.uniform(-6, 6)
        bouger(lambda c=c, a=a: grossir(lambda: pencher(lambda: personne(c, False, assis=True), a, c), 1.2, c), c, 1.4, 0)


BAL = random.Random(31)                        # phases du balancement, à part : poses et couleurs ne bougent pas


def bouger(faire, pied, haut, sorte):
    """Construit une silhouette du public et la marque pour Godot : hauteur des pieds et taille (repère de jeu),
    sorte (0 se balance, 1 sautille) et phase propre. marquer_public() en tire l'attribut « bal » des sommets."""
    avant = set(bpy.context.scene.objects)
    faire()
    phase = BAL.random()
    for o in set(bpy.context.scene.objects) - avant:
        o['bal'] = (pied[1], haut, float(sorte), phase)


def marquer_public():
    """Après application des transformations : attribut « bal » par sommet = (hauteur relative 0 aux pieds -> 1 en
    haut, sorte + phase). Les autres objets n'en ont pas : la jonction les remplit de zéros (rien ne bouge)."""
    import numpy as np
    n = 0
    for o in bpy.context.scene.objects:
        if o.type != 'MESH' or 'bal' not in o or not len(o.data.vertices):
            continue
        pied, haut, sorte, phase = o['bal']
        co = np.empty(len(o.data.vertices) * 3, dtype=np.float32)
        o.data.vertices.foreach_get('co', co)
        w = np.clip((co.reshape(-1, 3)[:, 2] - pied) / haut, 0.0, 1.0)
        v = np.empty((len(w), 2), dtype=np.float32)
        v[:, 0] = w
        v[:, 1] = sorte + 0.01 + phase * 0.98    # toujours > 0 : marque aussi les sommets des pieds
        a = o.data.attributes.get('bal') or o.data.attributes.new('bal', 'FLOAT2', 'POINT')
        a.data.foreach_set('vector', v.ravel())
        n += 1
    print(f'[quartier] public : {n} objets marqués pour le balancement')


def uv_balance(o):
    """Range l'attribut « bal » dans une 2e carte UV (UV2 de Godot), derrière la carte cuite qui reste la 1re."""
    import numpy as np
    me = o.data
    a = me.attributes.get('bal')
    if a is None:
        return
    garde = next(l.name for l in me.uv_layers if l.active_render)
    for nom in [l.name for l in me.uv_layers if l.name != garde]:
        me.uv_layers.remove(me.uv_layers[nom])
    v = np.empty(len(me.vertices) * 2, dtype=np.float32)
    a.data.foreach_get('vector', v)
    v = v.reshape(-1, 2)
    li = np.empty(len(me.loops), dtype=np.int32)
    me.loops.foreach_get('vertex_index', li)
    v[:, 1] = 1.0 - v[:, 1]                     # l'export glTF retourne V (v -> 1 - v) : Godot relit la valeur d'origine
    uv = me.uv_layers.new(name='Balance')
    uv.data.foreach_set('uv', v[li].ravel())
    me.uv_layers.active = me.uv_layers[garde]
    me.uv_layers[garde].active_render = True
    print(f'[quartier] {o.name} : UV2 de balancement ({int((v[:, 1] < 1).sum())} sommets du public)')


def boule(c, r, m, scale=(1, 1, 1), u=10, v=7):
    """Sphère légère (peu de faces) pour les personnages."""
    from concept_sechoir import obj_from_bm
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r)
    o = obj_from_bm(bm, m, smooth=True)
    o.location = G(*c)
    o.scale = (scale[0], scale[2], scale[1])
    return o


def personne(c, sud, assis=False, pancarte=False):
    """Habitant du quartier, style dessin animé : grosse tête, visage tourné vers le terrain, coiffure, mains.
    Bras levés et bouche ouverte quand il encourage."""
    x, y, z = c
    col = R.choice(['#e8d9a8', '#9fcfbf', '#e8b6c4', '#f4f1ea', '#e6b48e', '#a9c8e0', '#c98a84', '#8fa6c8'])
    bas = R.choice(['#5b6b8a', '#8a9bc0', 'marine', '#c9b28a'])
    peau = R.choice(['#f1c7a0', '#c98e62', '#8a5a3c', '#e0ac7e'])
    # le public reste en retrait des joueurs : teintes un peu ternies et assombries
    col, bas, peau = terne(col, 0.2, 0.85), terne(bas, 0.2, 0.85), terne(peau, 0.15, 0.88)
    global NUM_PERS
    NUM_PERS += 1
    gabarit = ['grand', 'rond', 'moyen', 'enfant', 'rond', 'grand', 'moyen'][NUM_PERS % 7]
    t = {'grand': 1.25, 'enfant': 0.72}.get(gabarit, R.uniform(0.92, 1.05))
    lb = 0.66 if gabarit == 'rond' else (0.34 if gabarit == 'grand' else 0.46)
    maillot = R.random() < 0.45               # maillot d'une équipe, numéro blanc
    if maillot:
        col = terne(R.choice(['orange', 'bleu']), 0.4, 0.85)
    f = -1 if sud else 1                       # côté du terrain
    if not assis:
        for dx in (-0.09, 0.09):
            box((x + dx, y + 0.27 * t, z), (0.14, 0.54 * t, 0.16), mat(bas, 0.8), bevel=0.05)
            box((x + dx, y + 0.04, z + f * 0.04), (0.16, 0.08, 0.24), mat('blanc', 0.7), bevel=0.03)
        y += 0.52 * t
    else:
        box((x, y + 0.08, z + f * 0.18), (0.34, 0.14, 0.4), mat(bas, 0.8), bevel=0.05)
    box((x, y + 0.27 * t, z), (lb * t, 0.56 * t, 0.3 + (0.1 if gabarit == 'rond' else 0)), mat(col, 0.8), bevel=0.13, seg=2)
    if maillot:
        box((x, y + 0.3 * t, z + f * 0.152), (0.16, 0.2, 0.01), mat('blanc', 0.7))
    elif R.random() < 0.5:                     # motif sur le t-shirt
        box((x, y + 0.3 * t, z + f * 0.152), (0.2, 0.12, 0.01), mat(R.choice(['blanc', 'jaune', 'noir']), 0.7))
    hy = y + 0.72 * t                          # tête posée sur le buste (le biseau raccourcit la boîte)
    boule((x, hy, z), 0.27 * t, mat(peau, 0.8))
    zf = z + f * 0.25 * t
    tirage = R.random()
    # pose : deux bras levés, un bras qui salue, mains sur les hanches, bras le long du corps
    pose = 'deux' if tirage < 0.3 else ('un' if tirage < 0.55 else ('hanches' if tirage < 0.78 else 'bas'))
    cote = POSE.choice((-1, 1))                # bras levé pour « un »
    acclame = pose in ('deux', 'un')
    rieur = R.random() < 0.35                  # yeux plissés de rire au lieu des yeux ronds
    for ex in (-0.09, 0.09):
        if rieur:
            o = box((x + ex * t, hy + 0.05 * t, zf), (0.08 * t, 0.022, 0.012), mat('noir', 0.5))
            o.rotation_euler = (0, math.radians(-25 if ex < 0 else 25), 0)
        else:
            cyl((x + ex * t, hy + 0.04 * t, zf), 0.065 * t, 0.012, mat('blanc', 0.5), axis='z', seg=10)
            cyl((x + ex * t + 0.01, hy + 0.04 * t, zf + f * 0.009), 0.032 * t, 0.012, mat('noir', 0.5), axis='z', seg=8)
        cyl((x + ex * 1.6 * t, hy - 0.06 * t, zf - f * 0.02), 0.035 * t, 0.012, mat('#f08a8a', 0.8), axis='z', seg=8)
    if acclame:
        cyl((x, hy - 0.1 * t, zf - f * 0.01), 0.07 * t, 0.012, mat('#5a2230', 0.7), axis='z', seg=10)
    else:
        box((x, hy - 0.1 * t, zf - f * 0.01), (0.12 * t, 0.025, 0.012), mat('#5a2230', 0.7))
    coiffe = R.choice(['casquette', 'chignon', 'afro', 'pics', 'bonnet', 'rien'])
    ch = mat(R.choice(['noir', '#6b4a32', '#d9a25a', '#b4403a', '#d8d8d8']), 0.9)
    if coiffe == 'casquette':
        cc = mat(R.choice(['rouge', 'bleu', 'jaune', 'noir']), 0.7)
        boule((x, hy + 0.08 * t, z), 0.275 * t, cc, scale=(1, 0.75, 1))
        box((x, hy + 0.12 * t, z + f * 0.3 * t), (0.3 * t, 0.03, 0.2 * t), cc)
    elif coiffe == 'chignon':
        boule((x, hy + 0.06 * t, z - f * 0.04), 0.27 * t, ch, scale=(1.02, 0.8, 0.95))
        boule((x, hy + 0.3 * t, z - f * 0.05), 0.11 * t, ch, u=8, v=5)
    elif coiffe == 'afro':
        boule((x, hy + 0.1 * t, z - f * 0.06), 0.34 * t, ch, u=8, v=6)
    elif coiffe == 'pics':
        for dx in (-0.12, 0.0, 0.12):
            cyl((x + dx * t, hy + 0.27 * t, z), 0.08 * t, 0.2 * t, ch, r2=0.0, seg=6)
    elif coiffe == 'bonnet':
        cyl((x, hy + 0.22 * t, z), 0.27 * t, 0.3 * t, mat(R.choice(['rouge', 'menthe', 'jaune']), 0.8), r2=0.08, seg=10)
        boule((x, hy + 0.4 * t, z), 0.07 * t, mat('blanc', 0.8), u=6, v=4)
    for dx in (-1, 1):                         # bras et mains
        leve = pose == 'deux' or (pose == 'un' and dx == cote)
        if leve:
            ouv = 18 if pose == 'deux' else 32     # le bras qui salue part plus de côté
            o = box((x + dx * (0.3 + 0.002 * (ouv - 18)) * t, y + 0.72 * t, z), (0.1, 0.46 * t, 0.1), mat(col, 0.8), bevel=0.04)
            o.rotation_euler = (0, math.radians(dx * ouv), 0)
            boule((x + dx * (0.37 + 0.006 * (ouv - 18)) * t, y + 0.98 * t, z), 0.075 * t, mat(peau, 0.8), u=6, v=4)
        elif pose == 'hanches':                # coude en dehors, poing sur la hanche
            o = box((x + dx * 0.33 * t, y + 0.36 * t, z), (0.1, 0.24 * t, 0.1), mat(col, 0.8), bevel=0.04)
            o.rotation_euler = (0, math.radians(-dx * 35), 0)
            o = box((x + dx * 0.33 * t, y + 0.17 * t, z), (0.1, 0.22 * t, 0.1), mat(col, 0.8), bevel=0.04)
            o.rotation_euler = (0, math.radians(dx * 40), 0)
            boule((x + dx * (lb * 0.5 + 0.02) * t, y + 0.08 * t, z), 0.075 * t, mat(peau, 0.8), u=6, v=4)
        else:
            box((x + dx * 0.27 * t, y + 0.24 * t, z), (0.1, 0.42 * t, 0.1), mat(col, 0.8), bevel=0.04)
            boule((x + dx * 0.27 * t, y + 0.0, z), 0.075 * t, mat(peau, 0.8), u=6, v=4)
    if pancarte:                               # pancarte d'encouragement au-dessus de la tête
        zc = z + f * 0.05
        cyl((x + 0.3, y + 1.25 * t, zc), 0.02, 0.9, mat('bois', 0.8), seg=6)
        box((x + 0.3, y + 1.75 * t, zc), (0.8, 0.45, 0.03), mat(R.choice(['jaune', 'blanc', 'menthe']), 0.7))
        texte(R.choice(['GO !', 'ALLEZ !', 'OUAF !']), (x + 0.3, y + 1.75 * t, zc + f * 0.03), 0.2,
              'noir', face='sud' if f > 0 else 'nord')


def main_mousse(x, z):
    """Supporter avec une main géante en mousse « N°1 »."""
    personne((x, 0.0, z), True)
    o = box((x + 0.3, 1.75, z - 0.12), (0.1, 0.5, 0.1), mat('orange', 0.8))
    o.rotation_euler = (0, math.radians(-15), 0)
    box((x + 0.38, 2.15, z - 0.14), (0.34, 0.36, 0.12), mat('jaune', 0.7), bevel=0.05)
    box((x + 0.42, 2.52, z - 0.14), (0.1, 0.42, 0.1), mat('jaune', 0.7), bevel=0.04)
    texte('N°1', (x + 0.38, 2.12, z - 0.21), 0.12, 'noir', face='nord')


def glaciere(x, z):
    """Deux copains assis sur une glacière, une canette à la main."""
    box((x, 0.2, z), (0.7, 0.4, 0.42), mat('bleu', 0.6), bevel=0.04)
    box((x, 0.42, z), (0.72, 0.06, 0.44), mat('blanc', 0.6))
    for dx in (-0.2, 0.2):
        personne((x + dx, 0.45, z), True, assis=True)
    cyl((x + 0.42, 0.98, z - 0.12), 0.035, 0.12, mat('rouge', 0.4, 0.4), seg=8)


def megaphone(x, z):
    """Le chauffeur de salle du quartier, au mégaphone."""
    personne((x, 0.0, z), False)
    o = cyl((x + 0.25, 1.62, z + 0.25), 0.06, 0.45, mat('blanc', 0.5), r2=0.17, axis='z', seg=12)
    cyl((x + 0.25, 1.62, z + 0.48), 0.12, 0.02, mat('rouge', 0.5), axis='z', seg=12)


def gamin_caisse(x, z):
    """Un gamin debout sur une caisse pour voir par-dessus les grands."""
    box((x, 0.25, z), (0.5, 0.5, 0.45), mat('bois', 0.8), bevel=0.02)
    for i in range(3):
        box((x, 0.1 + i * 0.16, z + 0.226), (0.5, 0.05, 0.01), mat('#8a5a3c', 0.8))
    personne((x, 0.5, z), False)


def mamie(x, z):
    """Mamie au cabas, chignon gris, qui s'est arrêtée pour regarder."""
    box((x, 0.45, z), (0.42, 0.9, 0.3), mat('violet', 0.8), bevel=0.08)
    box((x, 1.05, z), (0.36, 0.35, 0.24), mat('violet', 0.8), bevel=0.06)
    sphere((x, 1.4, z), 0.17, mat('#f1c7a0', 0.8))
    sphere((x + 0.02, 1.58, z + 0.05), 0.1, mat('#d8d8d8', 0.8))
    box((x + 0.3, 0.55, z), (0.25, 0.3, 0.18), mat('rouge', 0.8), bevel=0.04)
    tube([(x + 0.22, 0.7, z), (x + 0.3, 0.88, z), (x + 0.38, 0.7, z)], 0.015, mat('noir', 0.6), seg=4)


def porte_enfant(x, z):
    """Un père avec son enfant sur les épaules, l'enfant bras levés."""
    personne((x, 0.0, z), False)
    for dx in (-0.1, 0.1):
        box((x + dx, 1.85, z), (0.1, 0.3, 0.1), mat('#5b6b8a', 0.8))
    box((x, 2.15, z), (0.3, 0.35, 0.18), mat('jaune', 0.8), bevel=0.05)
    sphere((x, 2.47, z), 0.14, mat('#c98e62', 0.8))
    for dx in (-1, 1):
        o = box((x + dx * 0.2, 2.5, z), (0.07, 0.35, 0.07), mat('jaune', 0.8))
        o.rotation_euler = (0, math.radians(dx * 25), 0)


def sur_chaise(x, z):
    """Voisin sur sa chaise pliante, au bord du trottoir."""
    for dx in (-0.18, 0.18):
        for dz in (-0.18, 0.18):
            cyl((x + dx, 0.22, z + dz), 0.015, 0.45, mat('alu', 0.4, 0.7), seg=6)
    box((x, 0.46, z), (0.45, 0.04, 0.42), mat('bleu', 0.7))
    box((x, 0.75, z + 0.2), (0.45, 0.5, 0.03), mat('bleu', 0.7))
    personne((x, 0.48, z - 0.02), True, assis=True)


def chien(x, z):
    """Le chien du quartier, assis, qui suit la balle."""
    sphere((x, 0.25, z), 0.2, mat('ocre', 0.9), scale=(1.4, 1.0, 0.8))
    sphere((x - 0.25, 0.45, z - 0.05), 0.14, mat('ocre', 0.9))
    sphere((x - 0.37, 0.42, z - 0.08), 0.06, mat('creme', 0.9))
    for dz in (-0.07, 0.07):
        box((x - 0.22, 0.58, z - 0.05 + dz), (0.06, 0.12, 0.05), mat('#8a5a3c', 0.9))
    box((x + 0.05, 0.2, z - 0.05), (0.42, 0.22, 0.3), mat('creme', 0.9))
    tube([(x + 0.25, 0.3, z), (x + 0.38, 0.45, z + 0.04)], 0.03, mat('ocre', 0.9), seg=6)


def silhouettes():
    """Ville lointaine en ombres chinoises violettes, pour le panorama du ciel seulement."""
    objs = []
    m = bpy.data.materials.new('silhouette')
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.remove(nt.nodes['Principled BSDF'])
    em = nt.nodes.new('ShaderNodeEmission')
    em.inputs['Color'].default_value = srgb('#4b3b63')
    em.inputs['Strength'].default_value = 1.0
    nt.links.new(em.outputs['Emission'], nt.nodes['Material Output'].inputs['Surface'])
    rr = random.Random(5)
    a = 0.0
    while a < 2 * math.pi:
        da = rr.uniform(0.03, 0.09)
        d = rr.uniform(80, 120)
        h = rr.uniform(8, 32) if rr.random() < 0.85 else rr.uniform(40, 60)
        x, z = math.cos(a + da / 2) * d, math.sin(a + da / 2) * d
        objs.append(box((x, h / 2, z), (6, h, d * da), m, rot=-(a + da / 2)))
        a += da
    nu = bpy.data.materials.new('nuage')
    nu.use_nodes = True
    nn = nu.node_tree
    nn.nodes.remove(nn.nodes['Principled BSDF'])
    e2 = nn.nodes.new('ShaderNodeEmission')
    e2.inputs['Color'].default_value = srgb('#ffb3a0')
    e2.inputs['Strength'].default_value = 1.0
    nn.links.new(e2.outputs['Emission'], nn.nodes['Material Output'].inputs['Surface'])
    for i in range(14):                         # nuages roses étirés, plus nombreux côté soleil
        a = rr.uniform(-1.2, 1.2) + (math.pi if i % 3 else 0)
        d, hy = rr.uniform(150, 190), rr.uniform(45, 110)
        for j in range(3):
            objs.append(sphere((math.cos(a) * d + rr.uniform(-10, 10), hy + rr.uniform(-3, 3), math.sin(a) * d + j * 14),
                               rr.uniform(12, 18), nu, scale=(2.4, 0.28, 2.4)))
    return objs


# ---------------------------------------------------------------- lumière et ciel

def monde():
    """Ciel du coucher de soleil peint : dégradé violet → rose → orange, halo chaud autour du soleil, sol crépusculaire."""
    w = bpy.context.scene.world
    nt = w.node_tree
    bg = nt.nodes['Background']
    tc = nt.nodes.new('ShaderNodeTexCoord')
    sep = nt.nodes.new('ShaderNodeSeparateXYZ')
    nt.links.new(tc.outputs['Generated'], sep.inputs['Vector'])
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    cr = ramp.color_ramp
    pts = [(0.0, '#5b4660'), (0.47, '#8a5a6e'), (0.5, '#ffb06a'), (0.54, '#ff8f7a'), (0.62, '#c96a9a'), (0.78, '#6a5aa8'), (1.0, '#2f3a7a')]
    cr.elements[0].position, cr.elements[0].color = pts[0][0], srgb(pts[0][1])
    cr.elements[1].position, cr.elements[1].color = pts[-1][0], srgb(pts[-1][1])
    for p, c in pts[1:-1]:
        cr.elements.new(p).color = srgb(c)
    mp = nt.nodes.new('ShaderNodeMapRange')
    mp.inputs['From Min'].default_value, mp.inputs['From Max'].default_value = -1.0, 1.0
    nt.links.new(sep.outputs['Z'], mp.inputs['Value'])
    nt.links.new(mp.outputs['Result'], ramp.inputs['Fac'])
    dot = nt.nodes.new('ShaderNodeVectorMath')
    dot.operation = 'DOT_PRODUCT'
    nt.links.new(tc.outputs['Generated'], dot.inputs[0])
    dot.inputs[1].default_value = SOLEIL
    cl = nt.nodes.new('ShaderNodeMath')
    cl.operation = 'MAXIMUM'
    cl.inputs[1].default_value = 0.0
    nt.links.new(dot.outputs['Value'], cl.inputs[0])
    halo = nt.nodes.new('ShaderNodeMath')
    halo.operation = 'POWER'
    halo.inputs[1].default_value = 6.0
    nt.links.new(cl.outputs['Value'], halo.inputs[0])
    disc = nt.nodes.new('ShaderNodeMath')
    disc.operation = 'POWER'
    disc.inputs[1].default_value = 600.0
    nt.links.new(cl.outputs['Value'], disc.inputs[0])
    add = nt.nodes.new('ShaderNodeMath')
    add.operation = 'MULTIPLY_ADD'
    add.inputs[1].default_value = 0.9
    nt.links.new(halo.outputs['Value'], add.inputs[0])
    nt.links.new(disc.outputs['Value'], add.inputs[2])
    mix = nt.nodes.new('ShaderNodeMix')
    mix.data_type = 'RGBA'
    mix.blend_type = 'ADD'
    mix.clamp_result = False
    nt.links.new(add.outputs['Value'], mix.inputs['Factor'])
    nt.links.new(ramp.outputs['Color'], mix.inputs['A'])
    mix.inputs['B'].default_value = srgb('#ffd08a')
    nt.links.new(mix.outputs['Result'], bg.inputs['Color'])
    # le ciel se voit pleinement (panorama) mais n'éclaire qu'à moitié : la lumière vient du soleil doré, ombres bleutées
    lp = nt.nodes.new('ShaderNodeLightPath')
    fo = nt.nodes.new('ShaderNodeMath')
    fo.operation = 'MULTIPLY_ADD'
    fo.inputs[1].default_value = -0.05
    fo.inputs[2].default_value = 0.95
    nt.links.new(lp.outputs['Is Camera Ray'], fo.inputs[0])
    nt.links.new(fo.outputs['Value'], bg.inputs['Strength'])


def lumiere():
    sc = bpy.context.scene
    monde()
    sun = bpy.data.lights.new('soleil', 'SUN')
    # soleil rasant pêche rosé : longues ombres ; Quartier.SunDirection suit cette direction
    sun.energy = 10.9
    sun.color = srgb('#ffb88a')[:3]
    sun.angle = math.radians(1.5)
    so = bpy.data.objects.new('soleil', sun)
    sc.collection.objects.link(so)
    so.rotation_euler = (math.radians(SOLEIL_INCLINAISON), 0, math.radians(-70))
    # ciel du crépuscule : les ombres virent au violet au lieu du gris bleu
    fill = bpy.data.lights.new('ciel', 'SUN')
    fill.energy = 1.05
    fill.color = (0.66, 0.56, 0.92)
    fo = bpy.data.objects.new('ciel', fill)
    sc.collection.objects.link(fo)
    fo.rotation_euler = (math.radians(25), 0, math.radians(120))


# ---------------------------------------------------------------- assemblage, cuisson, export

def construire():
    scene(512, SPP)
    sc = bpy.context.scene
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.look = 'AgX - Base Contrast'
    sol()
    d = json.load(open(os.path.join(ROOT, 'maps', 'quartier.json'), encoding='utf-8'))
    for b in d['blocks']:
        team = 'Orange' if b['id'].endswith('_o') else 'Bleu'
        {'tour': lambda: distributeur(b, team), 'rail': lambda: jardiniere(b), 'aile': lambda: benne(b)}[b['kind']]()
    for p in d['pads']:
        porte_balles(p['pos'][0], p['pos'][1], p['team'])
    grillage()
    paniers()
    lampadaires_et_guirlandes()
    gradins()
    arbres()
    ville()
    lumiere()


def en_maillages():
    """Courbes et textes en maillages, transformations appliquées, faces jamais vues supprimées."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in bpy.context.scene.objects:
        if o.type in ('CURVE', 'FONT'):
            o.select_set(True)
            bpy.context.view_layer.objects.active = o
    if bpy.context.selected_objects:
        bpy.ops.object.convert(target='MESH')
    bpy.ops.object.select_all(action='DESELECT')
    for o in bpy.context.scene.objects:
        if o.type == 'MESH':
            o.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for o in bpy.context.scene.objects:
        if o.type != 'MESH':
            continue
        bm = bmesh.new()
        bm.from_mesh(o.data)
        cachees = []
        for f in bm.faces:
            c = f.calc_center_median()
            if f.normal.z < -0.9 and max(v.co.z for v in f.verts) < 0.3:
                cachees.append(f)              # dessous posés au sol
            elif abs(c.y) > 12.5 and abs(f.normal.z) < 0.5 and c.y * f.normal.y > 0 and abs(f.normal.y) > 0.5:
                cachees.append(f)              # dos des immeubles
            elif abs(c.y) > 12.5 and f.normal.z > 0.9 and c.z > 9.0 and abs(f.normal.y) < 0.1 and o.name != 'Fond':
                cachees.append(f)              # toits des immeubles, au-dessus de toute caméra
            elif c.x > 30.5 and abs(f.normal.z) < 0.5 and f.normal.x > 0.5:
                cachees.append(f)              # dos des façades est
            elif c.x > 30.5 and f.normal.z > 0.9 and c.z > 7.0:
                cachees.append(f)              # toits des façades est
            elif c.x < -34.5 and abs(f.normal.z) < 0.5 and f.normal.x < -0.5:
                cachees.append(f)              # dos de la rue basse ouest
        if cachees:
            bmesh.ops.delete(bm, geom=cachees, context='FACES')
            bm.to_mesh(o.data)
        bm.free()


def masquees(objs):
    """Supprime les faces collées contre une autre surface (flancs d'immeubles mitoyens, dos des enseignes, faces
    internes) : un rayon tiré depuis la face vers l'extérieur touche quelque chose à moins de 25 cm. Le sol (peinture
    superposée) n'est pas concerné."""
    from mathutils.bvhtree import BVHTree
    dg = bpy.context.evaluated_depsgraph_get()
    arbres = [BVHTree.FromObject(o, dg) for o in objs]
    for o in objs:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bm.faces.ensure_lookup_table()
        cachees = []
        for f in bm.faces:
            c = f.calc_center_median()
            if c.z < 0.06 or f.calc_area() < 0.02:
                continue
            n = f.normal
            # la face n'est cachée que si une grille de points sur toute la face est couverte : centre et coins
            # seuls ne suffisaient pas (le flanc vitré des distributeurs disparaissait entre vitrine et panneau,
            # on voyait le terrain à travers la machine)
            pts = [c] + [c.lerp(v.co, t) for v in f.verts for t in (0.3, 0.6, 0.9)]
            vs = list(f.verts)
            for i, v in enumerate(vs):
                m = v.co.lerp(vs[(i + 1) % len(vs)].co, 0.5)
                pts += [c.lerp(m, t) for t in (0.3, 0.6, 0.9)]
                for k in (0.25, 0.75):
                    e = v.co.lerp(vs[(i + 1) % len(vs)].co, k)
                    pts += [c.lerp(e, t) for t in (0.45, 0.9)]
            if all(any(t.ray_cast(q + n * 0.003, n, 0.25)[0] is not None for t in arbres) for q in pts):
                cachees.append(f)
        if cachees:
            bmesh.ops.delete(bm, geom=cachees, context='FACES')
            bm.to_mesh(o.data)
        print(f'[quartier] {o.name} : {len(cachees)} faces masquées retirées')
        bm.free()


def proche(o):
    """Centre du maillage dans la zone proche (repère Blender : x = x de jeu, y = -z de jeu, z = haut)."""
    vs = o.data.vertices
    if not vs:
        return False
    c = sum((v.co for v in vs), Vector()) / len(vs)
    return abs(c.x) <= PROCHE_X and abs(c.y) <= PROCHE_Z and c.z <= PROCHE_H


def joindre(objs, nom):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = nom
    o.data.name = nom
    return o


def patiner(objs):
    """Casse l'aspect plastique avant cuisson : marbrure lente et grain fin sur la couleur, crasse dans les creux
    (occlusion), pied des murs plus sale. Tout finit dans la texture cuite : rien de plus à afficher sur le Quest.
    Les matières qui émettent (enseignes, fenêtres, néons) restent franches."""
    vues = set()
    for o in objs:
        for slot in o.material_slots:
            m = slot.material
            if m is None or m.name in vues or not m.use_nodes:
                continue
            vues.add(m.name)
            nt = m.node_tree
            b = nt.nodes.get('Principled BSDF')
            if b is None or b.inputs['Emission Strength'].default_value > 0 or b.inputs['Metallic'].default_value > 0.6:
                continue
            entree = b.inputs['Base Color']
            if entree.is_linked:
                src = entree.links[0].from_socket
            else:
                rgb = nt.nodes.new('ShaderNodeRGB')
                rgb.outputs[0].default_value = entree.default_value
                src = rgb.outputs[0]
            geo = nt.nodes.new('ShaderNodeNewGeometry')
            fac = []
            for (echelle, lo, hi) in ((0.6, 0.8, 1.08), (11.0, 0.94, 1.03)):
                nz = nt.nodes.new('ShaderNodeTexNoise')
                nz.inputs['Scale'].default_value = echelle
                nz.inputs['Detail'].default_value = 3.0
                nt.links.new(geo.outputs['Position'], nz.inputs['Vector'])
                mr = nt.nodes.new('ShaderNodeMapRange')
                mr.inputs['From Min'].default_value, mr.inputs['From Max'].default_value = 0.3, 0.7
                mr.inputs['To Min'].default_value, mr.inputs['To Max'].default_value = lo, hi
                nt.links.new(nz.outputs['Fac'], mr.inputs['Value'])
                fac.append(mr.outputs['Result'])
            ao = nt.nodes.new('ShaderNodeAmbientOcclusion')
            ao.samples = 6
            ao.inputs['Distance'].default_value = 0.35
            mr = nt.nodes.new('ShaderNodeMapRange')
            mr.inputs['To Min'].default_value = 0.72
            nt.links.new(ao.outputs['AO'], mr.inputs['Value'])
            fac.append(mr.outputs['Result'])
            # pied des murs : 45 premiers cm plus sales, seulement sur les faces verticales
            sep = nt.nodes.new('ShaderNodeSeparateXYZ')
            nt.links.new(geo.outputs['Position'], sep.inputs['Vector'])
            haut = nt.nodes.new('ShaderNodeMapRange')
            haut.inputs['From Max'].default_value = 0.45
            haut.inputs['To Min'].default_value = 0.84
            nt.links.new(sep.outputs['Z'], haut.inputs['Value'])
            sepn = nt.nodes.new('ShaderNodeSeparateXYZ')
            nt.links.new(geo.outputs['Normal'], sepn.inputs['Vector'])
            vert = nt.nodes.new('ShaderNodeMath')
            vert.operation = 'LESS_THAN'
            vert.inputs[1].default_value = 0.5
            nt.links.new(sepn.outputs['Z'], vert.inputs[0])
            mix = nt.nodes.new('ShaderNodeMix')
            mix.data_type = 'FLOAT'
            mix.inputs['A'].default_value = 1.0
            nt.links.new(vert.outputs[0], mix.inputs['Factor'])
            nt.links.new(haut.outputs['Result'], mix.inputs['B'])
            fac.append(mix.outputs['Result'])
            # volume des accessoires : chaque objet d'origine plus sombre en bas, plus clair en haut (attribut « gen »
            # figé avant jonction), sur ses faces verticales
            gen = nt.nodes.new('ShaderNodeAttribute')
            gen.attribute_name = 'gen'
            sepg = nt.nodes.new('ShaderNodeSeparateXYZ')
            nt.links.new(gen.outputs['Vector'], sepg.inputs['Vector'])
            deg = nt.nodes.new('ShaderNodeMapRange')
            deg.inputs['To Min'].default_value, deg.inputs['To Max'].default_value = 0.75, 1.1
            nt.links.new(sepg.outputs['Z'], deg.inputs['Value'])
            mixg = nt.nodes.new('ShaderNodeMix')
            mixg.data_type = 'FLOAT'
            mixg.inputs['A'].default_value = 1.0
            nt.links.new(vert.outputs[0], mixg.inputs['Factor'])
            nt.links.new(deg.outputs['Result'], mixg.inputs['B'])
            fac.append(mixg.outputs['Result'])
            out = src
            for f in fac:
                mul = nt.nodes.new('ShaderNodeVectorMath')
                mul.operation = 'MULTIPLY'
                nt.links.new(out, mul.inputs[0])
                nt.links.new(f, mul.inputs[1])
                out = mul.outputs['Vector']
            nt.links.new(out, entree)
    print(f'[quartier] patine : {len(vues)} matières vues')


def cuire(o, taille, nom):
    """UV automatiques, cuisson de la lumière diffuse + émission dans une image, puis une seule matière qui l'affiche."""
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=3.0 / taille, area_weight=0.0, scale_to_bounds=True)
    # empaquetage serré des îlots (le placement de smart_project laisse de grands trous)
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, margin_method='FRACTION', margin=2.5 / taille, shape_method='AABB')
    bpy.ops.object.mode_set(mode='OBJECT')
    img = bpy.data.images.new(nom, taille, taille, float_buffer=True)
    for slot in o.material_slots:
        nt = slot.material.node_tree
        n = nt.nodes.new('ShaderNodeTexImage')
        n.image = img
        nt.nodes.active = n
    sc = bpy.context.scene
    sc.cycles.samples = SPP
    sc.cycles.sample_clamp_indirect = 0.6           # pas de lucioles (méthode de la zone test)
    sc.cycles.sample_clamp_direct = 6.0
    rb = sc.render.bake
    rb.margin = 4
    rb.use_pass_direct = rb.use_pass_indirect = rb.use_pass_diffuse = rb.use_pass_transmission = rb.use_pass_emit = True
    rb.use_pass_glossy = False
    bpy.ops.object.bake(type='COMBINED')
    # Look AgX appliqué à l'enregistrement : la texture est déjà « à l'écran ».
    # Image intermédiaire hors du projet Godot : le glb embarque sa copie en JPEG.
    chemin = os.path.join(tempfile.gettempdir(), nom + '.png')
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_depth = '8'
    img.save_render(chemin, scene=sc)
    cuite = bpy.data.images.load(chemin)
    m = bpy.data.materials.new(nom)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage')
    t.image = cuite
    nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = 1.0
    o.data.materials.clear()
    o.data.materials.append(m)


def ciel():
    """Panorama équirectangulaire du ciel peint et des silhouettes lointaines, pour le PanoramaSkyMaterial de Godot."""
    sc = bpy.context.scene
    for o in list(sc.objects):
        o.hide_render = True
    for o in silhouettes():
        o.hide_render = False
    cam = bpy.data.cameras.new('pano')
    cam.type = 'PANO'
    cam.panorama_type = 'EQUIRECTANGULAR'
    co = bpy.data.objects.new('pano', cam)
    sc.collection.objects.link(co)
    co.location = (0, 0, 1.6)
    co.rotation_euler = (math.pi / 2, 0, -math.pi / 2)
    sc.camera = co
    sc.render.resolution_x, sc.render.resolution_y = 2048, 1024
    sc.render.resolution_percentage = 100
    sc.cycles.samples = 16
    sc.render.image_settings.file_format = 'JPEG'
    sc.render.image_settings.quality = 88
    sc.render.filepath = os.path.join(OUT, 'ciel.jpg')
    bpy.ops.render.render(write_still=True)


def main():
    os.makedirs(OUT, exist_ok=True)
    construire()
    import zone_test as Z
    Z.figer_generees()                              # coordonnées générées par objet, avant jonction
    en_maillages()
    marquer_public()                                # après application des transformations : sommets en repère monde
    sc = bpy.context.scene
    maillages = [o for o in sc.objects if o.type == 'MESH' and len(o.data.polygons)]
    modelees = [o for o in maillages if o.get('facade_zone')]
    pres = [o for o in maillages if proche(o) and o not in modelees]
    loin = [o for o in maillages if o not in pres and o not in modelees]
    adoucir(loin)
    terrain = joindre(pres, 'Terrain')
    fond = joindre(loin, 'Fond')
    facades = joindre(modelees, 'Facades')
    masquees([terrain, fond])                       # pas les façades : objets de vitrine à moins de 25 cm du verre
    for o in (terrain, fond, facades):
        print(f'[quartier] {o.name} : {len(o.data.polygons)} faces, '
              f'{sum(len(p.vertices) - 2 for p in o.data.polygons)} triangles')
    patiner([terrain, fond])                        # pas les façades modelées : elles ont déjà leur patine
    # le terrain cuit au soleil : les immeubles côté couchant (fond, façades) n'y portent pas d'ombre, sinon le soleil
    # rasant noie tout le terrain ; grillage, couverts et public y gardent leurs longues ombres
    for o in (fond, facades):
        o.visible_shadow = False
    cuire(terrain, TEX, 'quartier_terrain')
    for o in (fond, facades):
        o.visible_shadow = True
    uv_balance(terrain)
    cuire(fond, FOND, 'quartier_fond')
    cuire(facades, FACADES_TEX, 'quartier_facades')
    bpy.ops.object.select_all(action='DESELECT')
    for o in (terrain, fond, facades):
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, 'quartier.glb'), use_selection=True, export_format='GLB',
                              export_image_format='JPEG', export_jpeg_quality=90, export_apply=True,
                              export_materials='EXPORT', export_yup=True)
    ciel()
    print('[quartier] fini')


if __name__ == '__main__':
    main()
