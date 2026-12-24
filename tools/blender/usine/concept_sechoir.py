"""Rendu de DIRECTION (pas un modèle de jeu) : la Halle 10 en « Séchoir » d'une bonneterie troyenne.

Disposition exacte de maps/halle10.json (6 couverts, terrain 15 x 8 m), habillage proposé :
tours = grands séchoirs (drap + chaussette géante aux couleurs de l'équipe), rails = chariots de linge pleins
de chaussettes, ailes = ballots de chaussettes ficelés, plots = bobines. Halle en brique, toit en dents de scie vitré.

    /tmp/blender/blender -b -P tools/blender/usine/concept_sechoir.py -- <vue> <sortie.png>   (vues : yeux, haut34, tour)
Variables : SPP (échantillons Cycles, 32 par défaut), RES (largeur, 1600).
"""
import bpy, bmesh, sys, os, json, math, random
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..', '..'))
R = random.Random(10)

# --- palette courte (sRGB) : brique, crème, acier vert machine, bois ; équipes ; une touche de jaune canard
PAL = dict(brique='#a9573f', brique_f='#8a4533', joint='#cdb79a', creme='#efe4cc', creme_f='#dccfb2',
           acier='#6a9187', acier_f='#557a71', fonte='#2e3436', bois='#b98a5a', bois_f='#8f6440',
           toile='#ddd2b8', vitre='#dfeaf0', orange='#f2612d', bleu='#2e86de', marine='#2c3a5e', gris='#9a9894',
           rouge='#b4403a', blanc='#f6f2ea', canard='#ffd23a')


def srgb(h):
    h = h.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c) + (1.0,)


MATS = {}


def mat(name, rough=0.8, metal=0.0, emit=0.0, sheen=0.0):
    key = (name, rough, metal, emit)
    if key in MATS:
        return MATS[key]
    m = bpy.data.materials.new(name + str(len(MATS)))
    m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = srgb(PAL.get(name, name))
    b.inputs['Roughness'].default_value = rough
    b.inputs['Metallic'].default_value = metal
    if sheen:
        b.inputs['Sheen Weight'].default_value = sheen
    if emit:
        b.inputs['Emission Color'].default_value = srgb(PAL.get(name, name))
        b.inputs['Emission Strength'].default_value = emit
    MATS[key] = m
    return m


def G(x, y, z):
    """Repère de jeu (x est, y haut, z sud) -> Blender."""
    return (x, -z, y)


def obj_from_bm(bm, m, name='o', smooth=False):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(m)
    return o


def box(c, s, m, rot=0.0, bevel=0.0, seg=2):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * s[0], v.co.y * s[2], v.co.z * s[1]))
    if bevel:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(bevel, min(s) * 0.4), segments=seg, profile=0.5, affect='EDGES')
    o = obj_from_bm(bm, m)
    o.location = G(*c)
    o.rotation_euler = (0, 0, rot)
    return o


def cyl(c, r, h, m, axis='y', seg=24, r2=None, smooth=True):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=h)
    o = obj_from_bm(bm, m, smooth=smooth)
    o.location = G(*c)
    if axis == 'x':
        o.rotation_euler = (0, math.pi / 2, 0)
    elif axis == 'z':
        o.rotation_euler = (math.pi / 2, 0, 0)
    return o


def sphere(c, r, m, scale=(1, 1, 1), rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=r)
    o = obj_from_bm(bm, m, smooth=True)
    o.location = G(*c)
    o.scale = (scale[0], scale[2], scale[1])
    o.rotation_euler = rot
    return o


def tube(pts, r, m, seg=10):
    """Tube lisse le long d'une polyligne de jeu (chaussette, drap qui pend, fils)."""
    cu = bpy.data.curves.new('t', 'CURVE')
    cu.dimensions = '3D'
    cu.bevel_depth = r
    cu.bevel_resolution = 3
    sp = cu.splines.new('POLY')
    sp.points.add(len(pts) - 1)
    for i, p in enumerate(pts):
        sp.points[i].co = (*G(*p), 1)
    o = bpy.data.objects.new('t', cu)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(m)
    return o


# ------------------------------------------------------------------ couverts (disposition halle10.json)

def chaussette(x, y0, z, haut, larg, col_corps, col_rayure, face=1):
    """Chaussette géante qui pend par le revers contre une face x = cste (y0 = haut du revers), pied vers +z.
    Tube aplati (épaisseur 35 %) : silhouette en L, talon et pointe arrondis, revers crème, rayures."""
    r = larg / 2
    yb = y0 - haut + r
    mc = mat('creme', 0.95, sheen=0.6)
    # jambe découpée en bandes : revers, corps, rayure, corps, rayure, corps
    bands = [('creme', 0.16), (col_corps, 0.2), (col_rayure, 0.08), (col_corps, 0.12), (col_rayure, 0.08), (col_corps, 0.36)]
    y = y0
    L = y0 - yb
    objs = []
    for col, frac in bands:
        h = L * frac
        objs.append(tube([(x, y, z), (x, y - h - 0.01, z)], r, mat(col, 0.95, sheen=0.6)))
        y -= h
    # talon (crème), pied (corps), pointe (crème)
    objs.append(tube([(x, yb + 0.02, z), (x, yb - 0.02, z + 0.06), (x, yb - 0.03, z + r * 0.9)], r, mc))
    objs.append(tube([(x, yb - 0.03, z + r * 0.85), (x, yb - 0.03, z + r * 2.2)], r * 0.92, mat(col_corps, 0.95, sheen=0.6)))
    objs.append(tube([(x, yb - 0.03, z + r * 2.15), (x, yb - 0.03, z + r * 2.75)], r * 0.86, mc))
    for o in objs:
        o.data.bevel_resolution = 4
        o.data.use_fill_caps = True
        # aplatie contre la face : on écrase l'épaisseur selon x
        o.data.offset = 0
        bpy.context.view_layer.update()
    # écrasement : appliquer une échelle autour de x (pivot sur la face)
    for o in objs:
        o.scale = (0.35, 1, 1)
        o.location = (x - x * 0.35, 0, 0)
    return objs


def sechoir(b, team):
    """Tour : grand séchoir en acier, drap crème plissé + chaussette géante d'équipe épinglée devant chaque face."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    ac, acf = mat('acier', 0.45, 0.6), mat('acier_f', 0.5, 0.5)
    for sx in (-1, 1):
        for sz in (-1, 1):
            box((cx + sx * (w / 2 - 0.04), h / 2, cz + sz * (d / 2 - 0.04)), (0.07, h, 0.07), ac)
    for yy in (h - 0.04, 0.12):
        box((cx, yy, cz), (w, 0.07, d), acf)
    # drap plissé en bloc (occlusion totale entre 0,25 et h-0,1)
    dr = mat('creme', 0.95, sheen=0.8)
    nfold = 7
    for i in range(nfold):
        zz = cz - d / 2 + 0.08 + (i + 0.5) * (d - 0.16) / nfold
        box((cx + (0.03 if i % 2 else -0.03), (h + 0.2) / 2, zz), (w - 0.16, h - 0.28, (d - 0.16) / nfold + 0.01), dr, bevel=0.03)
    # pinces à linge en bois sur la barre haute
    for i in range(5):
        zz = cz - d / 2 + 0.15 + i * (d - 0.3) / 4
        for sx in (-1, 1):
            box((cx + sx * (w / 2 - 0.1), h - 0.02, zz), (0.03, 0.12, 0.025), mat('bois', 0.7))
    # chaussette géante d'équipe sur les deux grandes faces
    col = 'orange' if team == 'Orange' else 'bleu'
    for sx in (-1, 1):
        chaussette(cx + sx * (w / 2 + 0.1), h - 0.06, cz - 0.42, h - 0.35, 0.5, col, 'creme', face=sx)


def chariot(b):
    """Rail : chariot de linge en toile, cadre acier, roulettes, débordant de chaussettes."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    toile, ac = mat('toile', 0.95, sheen=0.4), mat('acier', 0.45, 0.6)
    box((cx, 0.12 + (h - 0.35) / 2, cz), (w - 0.06, h - 0.35, d - 0.06), toile, bevel=0.05)
    for yy in (h - 0.22, 0.14):
        box((cx, yy, cz), (w, 0.04, d), ac)
    for sx in (-1, 1):
        for sz in (-1, 1):
            box((cx + sx * (w / 2 - 0.02), (h - 0.2) / 2 + 0.1, cz + sz * (d / 2 - 0.02)), (0.035, h - 0.25, 0.035), ac)
            cyl((cx + sx * (w / 2 - 0.1), 0.06, cz + sz * (d / 2 - 0.1)), 0.06, 0.04, mat('fonte', 0.6), axis='z')
    # tas de chaussettes : petites chaussettes en tubes courbes, couleurs du linge (jamais orange/bleu équipe)
    cols = ['creme', 'marine', 'rouge', 'gris', 'acier', 'blanc']
    for i in range(30):
        px = cx + R.uniform(-w / 2 + 0.12, w / 2 - 0.12)
        pz = cz + R.uniform(-d / 2 + 0.1, d / 2 - 0.1)
        py = h - 0.2 + R.uniform(0.0, 0.16) * (1 - abs(px - cx) / w)
        a = R.uniform(0, math.tau)
        L = 0.22
        p0 = (px, py, pz)
        p1 = (px + math.cos(a) * L, py + 0.04, pz + math.sin(a) * L)
        p2 = (p1[0] + math.cos(a + 1.4) * 0.1, py + 0.02, p1[2] + math.sin(a + 1.4) * 0.1)
        tube([p0, p1, p2], 0.045, mat(R.choice(cols), 0.95, sheen=0.6))
    # une chaussette qui pend par-dessus le bord
    tube([(cx + 0.2, h - 0.15, cz + d / 2 - 0.02), (cx + 0.22, h - 0.05, cz + d / 2 + 0.05), (cx + 0.24, h - 0.45, cz + d / 2 + 0.06),
          (cx + 0.36, h - 0.52, cz + d / 2 + 0.06)], 0.05, mat('rouge', 0.95, sheen=0.6))


def ballots(b):
    """Aile : pile de ballots de chaussettes emballés en toile, ficelés."""
    (x0, z0), (x1, z1), h = b['min'], b['max'], b['height']
    cx, cz, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    toile, ficelle = mat('toile', 0.95, sheen=0.3), mat('bois_f', 0.9)
    n = 3
    hh = h / n
    for i in range(n):
        dx = R.uniform(-0.015, 0.015)
        box((cx + dx, hh * (i + 0.5), cz), (w - 0.02, hh - 0.02, d - 0.02), toile, rot=R.uniform(-0.02, 0.02), bevel=0.14, seg=5)
        for sz in (-0.25, 0.25):
            box((cx + dx, hh * (i + 0.5), cz + sz * d), (w + 0.01, hh + 0.005, 0.025), ficelle)
    # étiquette « 12 DOUZ. » au pochoir sur le ballot du bas
    box((cx, hh * 0.5, cz + d / 2 + 0.01), (0.3, 0.18, 0.005), mat('creme', 0.9))


def bobine(x, z, team):
    """Plot de balle : grosse bobine de fil sur socle."""
    col = 'orange' if team == 'Orange' else 'bleu'
    cyl((x, 0.05, z), 0.42, 0.1, mat('fonte', 0.6))
    cyl((x, 0.55, z), 0.22, 0.9, mat('bois', 0.6))
    cyl((x, 0.55, z), 0.36, 0.7, mat(col, 0.95, sheen=0.7), seg=32)
    for yy in (0.13, 0.97):
        cyl((x, yy, z), 0.4, 0.06, mat('bois_f', 0.6))


# ------------------------------------------------------------------ halle

def texte(t, c, taille, col, face='est'):
    cu = bpy.data.curves.new('txt', 'FONT')
    cu.body = t
    cu.size = taille
    cu.align_x = 'CENTER'
    cu.align_y = 'CENTER'
    cu.extrude = 0.01
    o = bpy.data.objects.new('txt', cu)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(mat(col, 0.7))
    o.location = G(*c)
    # texte debout, lisible depuis l'intérieur : pignon ouest -> regarde vers +x (est)
    o.rotation_euler = (math.pi / 2, 0, {'est': math.pi / 2, 'ouest': -math.pi / 2, 'nord': math.pi, 'sud': 0.0}[face])
    return o


def halle():
    W, D = 23.0, 17.0            # intérieur, ±11,5 en x, ±8,5 en z
    He, Hr = 6.0, 8.2            # égout, faîtage
    # sol : parquet d'atelier en lames + terrain peint
    fl = bpy.data.materials.new('parquet')
    fl.use_nodes = True
    nt = fl.node_tree
    bsdf = nt.nodes['Principled BSDF']
    bsdf.inputs['Roughness'].default_value = 0.55
    br = nt.nodes.new('ShaderNodeTexBrick')
    br.inputs['Color1'].default_value = srgb('#b98a5a')
    br.inputs['Color2'].default_value = srgb('#a77a4c')
    br.inputs['Mortar'].default_value = srgb('#6d4a2d')
    br.inputs['Scale'].default_value = 1.0
    br.inputs['Mortar Size'].default_value = 0.004
    br.inputs['Brick Width'].default_value = 2.4
    br.inputs['Row Height'].default_value = 0.16
    br.offset = 0.37
    co = nt.nodes.new('ShaderNodeTexCoord')
    nt.links.new(co.outputs['Object'], br.inputs['Vector'])
    nt.links.new(br.outputs['Color'], bsdf.inputs['Base Color'])
    bpy.ops.mesh.primitive_plane_add(size=1)
    p = bpy.context.object
    p.scale = (W, D, 1)
    bpy.ops.object.transform_apply(scale=True)
    p.data.materials.append(fl)
    # lignes du terrain : bord 15 x 8, médiane, zones de départ teintées
    ligne = mat('blanc', 0.6)
    for (c, s) in (((0, 0.003, -4), (15, 0.004, 0.07)), ((0, 0.003, 4), (15, 0.004, 0.07)),
                   ((-7.5, 0.003, 0), (0.07, 0.004, 8)), ((7.5, 0.003, 0), (0.07, 0.004, 8)), ((0, 0.003, 0), (0.07, 0.004, 8))):
        box(c, s, ligne)
    box((-6.3, 0.002, 0), (2.4, 0.003, 7.9), mat('#e9a27f', 0.6))
    box((6.3, 0.002, 0), (2.4, 0.003, 7.9), mat('#8fb6e3', 0.6))
    cyl((0, 0.003, 0), 1.0, 0.004, ligne, seg=48)
    cyl((0, 0.004, 0), 0.93, 0.005, mat('#b98a5a', 0.55), seg=48)

    brique, joint = mat('brique', 0.9), mat('joint', 0.9)
    vitre = mat('vitre', 0.1, emit=2.2)
    ac, fonte = mat('acier', 0.45, 0.6), mat('fonte', 0.6, 0.3)
    # murs longs (nord / sud) avec grandes fenêtres cintrées en acier
    for sz in (-1, 1):
        z = sz * D / 2
        box((0, He / 2, z + sz * 0.2), (W + 0.8, He, 0.4), brique)
        box((0, 0.5, z - sz * 0.02), (W, 1.0, 0.06), mat('brique_f', 0.9))            # soubassement plus sombre
        box((0, He - 0.3, z - sz * 0.02), (W, 0.18, 0.06), joint)                     # bandeau
        for i in range(6):
            x = -W / 2 + 2.0 + i * (W - 4.0) / 5
            box((x, 3.2, z - sz * 0.01), (2.0, 3.2, 0.06), vitre)
            for k in range(1, 4):
                box((x - 1.0 + k * 0.5, 3.2, z - sz * 0.05), (0.05, 3.2, 0.05), fonte)
            for k in range(1, 5):
                box((x, 1.6 + k * 0.64, z - sz * 0.05), (2.0, 0.04, 0.05), fonte)
            box((x, 4.85, z - sz * 0.03), (2.3, 0.14, 0.08), joint)
            # pilastres entre les fenêtres
            box((x + (W - 4.0) / 10, He / 2, z - sz * 0.1), (0.45, He, 0.25), mat('brique_f', 0.9))
    # pignons (est / ouest)
    for sx in (-1, 1):
        x = sx * W / 2
        box((x + sx * 0.2, He / 2 + 1.1, 0), (0.4, He + 2.2, D + 0.8), brique)
        box((x - sx * 0.02, 0.5, 0), (0.06, 1.0, D), mat('brique_f', 0.9))
    # enseigne peinte sur le pignon ouest (derrière l'orange) et horloge d'atelier sur le pignon est
    box((-W / 2 + 0.03, 4.6, 0), (0.04, 1.1, 8.0), mat('creme', 0.9))
    box((-W / 2 + 0.05, 4.6, 0), (0.04, 0.9, 7.8), mat('marine', 0.9))
    cyl((W / 2 - 0.02, 4.6, 0), 0.92, 0.06, fonte, axis='x', seg=48)
    cyl((W / 2 - 0.08, 4.6, 0), 0.82, 0.06, mat('creme', 0.6), axis='x', seg=48)
    box((W / 2 - 0.13, 4.85, 0), (0.03, 0.5, 0.05), fonte)
    box((W / 2 - 0.13, 4.6, 0.18), (0.03, 0.05, 0.38), fonte)
    # toit en dents de scie : 4 travées le long de z, faces vitrées tournées au nord
    n = 4
    tw = D / n
    for i in range(n):
        z0 = -D / 2 + i * tw
        z1 = z0 + tw
        # versant opaque (lambris bois clair dessous) de z0 haut -> z1 bas
        L = math.hypot(tw, Hr - He)
        ang = math.atan2(Hr - He, tw)
        o = box((0, (He + Hr) / 2, (z0 + z1) / 2), (W, 0.12, L), mat('bois', 0.8))
        o.rotation_euler = (-ang, 0, 0)
        # verrière verticale côté z0
        box((0, (He + Hr) / 2, z0 + 0.02), (W, Hr - He, 0.05), vitre)
        for k in range(12):
            box((-W / 2 + (k + 0.5) * W / 12, (He + Hr) / 2, z0 + 0.05), (0.06, Hr - He, 0.06), fonte)
        # ferme métallique (poutre treillis) sous chaque faîtage
        box((0, He - 0.1, z0), (W, 0.18, 0.12), ac)
        for k in range(16):
            xx = -W / 2 + (k + 0.5) * W / 16
            o = box((xx, He + 0.6, z0 + 0.05), (0.06, 1.5, 0.06), ac)
            o.rotation_euler = (0, 0.6 if k % 2 else -0.6, 0)
    # machines à tricoter circulaires alignées le long des murs (hors terrain) — fond lisible et sans bruit
    for sz in (-1, 1):
        for i in range(7):
            x = -9.0 + i * 3.0
            z = sz * 6.6
            cyl((x, 0.45, z), 0.55, 0.9, mat('acier', 0.55, 0.1))
            cyl((x, 1.25, z), 0.42, 0.7, mat('acier_f', 0.55, 0.1))
            for k in range(8):
                a = k * math.tau / 8
                cyl((x + math.cos(a) * 0.5, 1.85, z + math.sin(a) * 0.5), 0.07, 0.26, mat(['creme', 'rouge', 'marine', 'gris'][k % 4], 0.9, sheen=0.5), r2=0.03)
            cyl((x, 2.1, z), 0.62, 0.04, mat('acier_f', 0.55, 0.1))
    # convoyeur aérien de linge le long du hall nord-sud : chaussettes par paires sur des crochets
    for sz in (-1, 1):
        z = sz * 5.2
        box((0, 4.2, z), (W - 2, 0.08, 0.08), fonte)
        for i in range(18):
            x = -10.0 + i * 1.18
            tube([(x, 4.15, z), (x, 3.55, z), (x + 0.18, 3.45, z)], 0.07, mat(['creme', 'rouge', 'marine', 'gris', 'blanc'][i % 5], 0.95, sheen=0.6))
    # panneau « JOURS SANS ACCIDENT » au-dessus du pignon est
    box((W / 2 - 0.05, 3.3, -2.6), (0.05, 0.7, 1.6), mat('creme', 0.8))
    box((W / 2 - 0.08, 3.25, -2.6), (0.03, 0.4, 0.5), mat('rouge', 0.8))
    texte('BONNETERIE  MAILLE & FILS  ·  ATELIER 10', (-W / 2 + 0.09, 4.48, 0), 0.42, 'creme', face='est')
    texte('JOURS SANS ACCIDENT', (W / 2 - 0.09, 3.48, -2.6), 0.13, 'marine', face='ouest')
    texte('0', (W / 2 - 0.1, 3.12, -2.6), 0.36, 'blanc', face='ouest')
    # lumières
    sun = bpy.data.lights.new('soleil', 'SUN')
    sun.energy = 4.2
    sun.color = (1.0, 0.86, 0.68)
    sun.angle = math.radians(2.5)
    so = bpy.data.objects.new('soleil', sun)
    bpy.context.scene.collection.objects.link(so)
    so.rotation_euler = (math.radians(38), math.radians(-28), math.radians(18))


def scene(res, spp):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = spp
    sc.cycles.use_denoising = True
    sc.cycles.max_bounces = 4
    sc.render.resolution_x, sc.render.resolution_y = res, int(res * 9 / 16)
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.look = 'AgX - Punchy'
    w = bpy.data.worlds.new('w')
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes['Background'].inputs[0].default_value = srgb('#cfdbe6')
    w.node_tree.nodes['Background'].inputs[1].default_value = 1.2


def camera(loc, look, lens):
    cam = bpy.data.cameras.new('cam')
    cam.lens = lens
    cam.clip_start = 0.05
    co = bpy.data.objects.new('cam', cam)
    bpy.context.scene.collection.objects.link(co)
    co.location = G(*loc)
    d = Vector(G(*look)) - Vector(G(*loc))
    co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = co


def main():
    a = sys.argv[sys.argv.index('--') + 1:]
    vue, out = a[0], a[1]
    scene(int(os.environ.get('RES', '1600')), int(os.environ.get('SPP', '32')))
    halle()
    d = json.load(open(os.path.join(ROOT, 'maps', 'halle10.json'), encoding='utf-8'))
    for b in d['blocks']:
        team = 'Orange' if b['id'].endswith('_o') else 'Bleu'
        {'tour': lambda: sechoir(b, team), 'rail': lambda: chariot(b), 'aile': lambda: ballots(b)}[b['kind']]()
    for p in d['pads']:
        bobine(p['pos'][0], p['pos'][1], p['team'])
    # un canard-trophée posé sur un ballot : le gag du match est déjà dans le décor
    sphere((-4.72, 1.2, -1.03), 0.07, mat('canard', 0.4), scale=(1, 0.8, 1.2))
    sphere((-4.72, 1.29, -1.08), 0.045, mat('canard', 0.4))
    if vue == 'yeux':
        camera((-6.4, 1.65, -2.4), (2.0, 1.25, 0.6), 18)
    elif vue == 'haut34':
        camera((-9.6, 5.4, 6.9), (0.6, 0.0, -0.6), 17)
    elif vue == 'tour':
        camera((5.9, 1.65, 2.6), (-2.0, 1.4, -0.3), 18)
    bpy.context.scene.render.filepath = out
    bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    main()
