"""Zone « vedette » du Quartier modélisée à la main en code : façade de boulangerie, distributeur de soda d'équipe,
deux voisins qui regardent le match. Test de méthode avant d'étendre à toute la carte.

- Formes : bmesh (inset, extrusion), modificateurs Bevel / Solidify / Boolean / Decimate appliqués, balayages de
  sections (membres, croissant, rampes), surfaces paramétriques (store plissé, rideaux), lettrage extrudé biseauté.
- Matières : nœuds procéduraux Cycles (enduit écaillé, pierre, bois peint écaillé, tuiles, toile rayée, crasse en pied
  de mur, occlusion et liseré clair peint sur les arêtes) cuits en trois passes (couleur, lumière, émission) puis
  recomposés en numpy dans UN atlas, UNE matière.
- Lumière : celle de la carte (quartier.lumiere / quartier.monde, soleil SOLEIL), cuite : le jeu affiche sans éclairage.

    /tmp/blender/blender -b -P tools/blender/zone_test/zone_test.py [-- rapide]
Variables : TEX (taille de l'atlas, 2048), SPP (échantillons de cuisson de la lumière, 32), RES (largeur des rendus,
1920), EQUIPE (orange | bleu). Écrit out/zone_test.glb, out/zone_test_atlas.png et les rendus out/*.png.
"""
import bpy, bmesh, sys, os, math, random, subprocess
import numpy as np
from mathutils import Vector, Matrix, Euler

ICI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(ICI, '..', 'usine'))
sys.path.insert(0, ICI)
import quartier                                   # n'exécute rien (main gardé)
from concept_sechoir import srgb, scene as scene_vide
from quartier import PAL, SOLEIL, lumiere

OUT = os.path.join(ICI, 'out')
TEX = int(os.environ.get('TEX', '2048'))
SPP = int(os.environ.get('SPP', '32'))
RES = int(os.environ.get('RES', '1920'))
EQUIPE = os.environ.get('EQUIPE', 'orange')
RAPIDE = 'rapide' in sys.argv
R = random.Random(7)
DEJAVU = '/usr/share/fonts/truetype/dejavu/'

# Variante de commerce : la carte (usine/quartier.py) construit plusieurs façades de ce modèle en changeant VAR.
VAR = dict(nom='BOULANGERIE', suffixe='', enduit=('#ecc493', '#e2b07f'), devanture='#1f5a57',
           toile=('#c33b35', '#f4e7cf'), pain=('#c4741e', '#f6c260'), geant=True,
           embleme='baguette', lumiere=0.0)

# Pièces de la zone : chaque objet appartient à une pièce (exportée séparément, même atlas).
PIECES = {}
POIDS_TEXELS = dict(facade=1.0, sol=1.0, distributeur=1.9, papy=3.0, gamin=3.0)


def piece(o, nom):
    o['piece'] = nom
    return o


# ================================================================ nœuds de matière

class N:
    """Petit constructeur de graphes de nœuds (Cycles)."""

    def __init__(s, m):
        s.t = m.node_tree
        s._pos = s._gen = s._geo = s._obj = None

    def n(s, typ, ins=None, **props):
        node = s.t.nodes.new(typ)
        for k, v in props.items():
            setattr(node, k, v)
        for k, v in (ins or {}).items():
            s.set(node.inputs[k], v)
        return node

    def set(s, sock, v):
        if isinstance(v, bpy.types.NodeSocket):
            s.t.links.new(v, sock)
        elif isinstance(v, str):
            sock.default_value = srgb(PAL.get(v, v))
        else:
            sock.default_value = v

    def geo(s):
        if s._geo is None:
            s._geo = s.n('ShaderNodeNewGeometry')
        return s._geo

    def pos(s):
        return s.geo().outputs['Position']

    def tc(s, k):
        if k == 'Generated':                  # coordonnées « générées » figées par objet avant la jonction des pièces
            return s.n('ShaderNodeAttribute', attribute_name='gen', attribute_type='GEOMETRY').outputs['Vector']
        if s._gen is None:
            s._gen = s.n('ShaderNodeTexCoord')
        return s._gen.outputs[k]

    def xyz(s, v):
        return s.n('ShaderNodeSeparateXYZ', {'Vector': v}).outputs

    def vec(s, op, a, b):
        node = s.n('ShaderNodeVectorMath', operation=op)
        s.set(node.inputs[0], a)
        s.set(node.inputs[1], b)
        return node.outputs['Value' if op in ('DOT_PRODUCT', 'LENGTH', 'DISTANCE') else 'Vector']

    def m(s, op, a, b=0.0, c=None, clamp=False):
        node = s.n('ShaderNodeMath', operation=op, use_clamp=clamp)
        s.set(node.inputs[0], a)
        s.set(node.inputs[1], b)
        if c is not None:
            s.set(node.inputs[2], c)
        return node.outputs[0]

    def mix(s, f, a, b, mode='MIX'):
        node = s.n('ShaderNodeMixRGB', blend_type=mode)
        node.use_clamp = False
        s.set(node.inputs['Fac'], f)
        s.set(node.inputs['Color1'], a)
        s.set(node.inputs['Color2'], b)
        return node.outputs['Color']

    def bruit(s, v, scale, detail=3.0, rough=0.55, dist=0.0):
        return s.n('ShaderNodeTexNoise', {'Vector': v, 'Scale': scale, 'Detail': detail, 'Roughness': rough,
                                          'Distortion': dist}).outputs['Fac']

    def etire(s, v, sc):
        return s.vec('MULTIPLY', v, sc)

    def lisse(s, x, a, b, c0=0.0, c1=1.0):
        return s.n('ShaderNodeMapRange', {'Value': x, 'From Min': a, 'From Max': b, 'To Min': c0, 'To Max': c1},
                   interpolation_type='SMOOTHSTEP', clamp=True).outputs['Result']

    def brique(s, v, c1, c2, mortier, scale, larg=0.5, haut=0.25, mort=0.02, biais=0.0):
        node = s.n('ShaderNodeTexBrick', {'Vector': v, 'Color1': c1, 'Color2': c2, 'Mortar': mortier,
                                         'Scale': scale, 'Mortar Size': mort, 'Brick Width': larg, 'Row Height': haut,
                                         'Bias': biais, 'Mortar Smooth': 0.2})
        return node.outputs['Color'], node.outputs['Fac']

    def ao(s, dist=0.3):
        return s.n('ShaderNodeAmbientOcclusion', {'Distance': dist}, samples=8).outputs['AO']

    def arete(s, r=0.012):
        """1 sur les arêtes vives (normale biseautée ≠ normale de la face), 0 ailleurs."""
        b = s.n('ShaderNodeBevel', {'Radius': r}, samples=8)
        d = s.vec('DOT_PRODUCT', b.outputs['Normal'], s.geo().outputs['Normal'])
        return s.lisse(s.m('SUBTRACT', 1.0, d), 0.015, 0.12)


MATS = {}


def M(nom, coul, var=0.035, vs=2.5, ao=0.45, bord=0.22, eclat=None, sale=0.0, grad=0.0, emit=0.0, ecol=None,
      motif=None, coords='pos'):
    """Matière procédurale cuite ensuite dans l'atlas.
    coul : teinte de base ; var/vs : variation de teinte (amplitude, échelle) ; ao : crasse dans les creux ;
    bord : liseré clair peint sur les arêtes ; eclat : couleur révélée par les éclats sur les arêtes ;
    sale : crasse en pied de mur (hauteur en m) ; grad : dégradé clair vers le haut de l'objet (coordonnées générées) ;
    emit/ecol : émission ; motif(nb, v) -> couleur : motif particulier (briques, rayures...)."""
    cle = (nom, str(coul), var, ao, bord, eclat, sale, grad, emit, str(ecol))
    if cle in MATS:
        return MATS[cle]
    mt = bpy.data.materials.new(nom)
    mt.use_nodes = True
    nb = N(mt)
    bsdf = mt.node_tree.nodes['Principled BSDF']
    v = nb.pos() if coords == 'pos' else nb.tc('Object')
    c = motif(nb, v) if motif else nb.n('ShaderNodeRGB').outputs[0]
    if not motif:
        c.node.outputs[0].default_value = srgb(PAL.get(coul, coul))
    if var:
        f = nb.bruit(v, vs, 4.0, 0.6)
        c = nb.mix(nb.m('MULTIPLY', nb.m('SUBTRACT', f, 0.5), var * 2.0), c, (1, 1, 1, 1), 'LINEAR_LIGHT')
    if grad:
        gz = nb.xyz(nb.tc('Generated'))['Z']
        c = nb.mix(nb.m('MULTIPLY', gz, grad), c, (1, 0.93, 0.82, 1), 'SOFT_LIGHT')
    if eclat:
        e = nb.m('MULTIPLY', nb.arete(0.02), nb.lisse(nb.bruit(v, 3.5, 2.0), 0.5, 0.56))
        c = nb.mix(e, c, eclat)
    if bord:
        c = nb.mix(nb.m('MULTIPLY', nb.arete(), bord), c, (1, 0.96, 0.88, 1), 'SCREEN')
    if sale:
        z = nb.xyz(nb.pos())['Z']
        d = nb.m('MULTIPLY', nb.lisse(z, sale, 0.0), nb.lisse(nb.bruit(v, 4.0, 4.0), 0.25, 0.7))
        c = nb.mix(nb.m('MULTIPLY', d, 0.55), c, '#4a3b2e', 'MULTIPLY')
    if ao:
        c = nb.mix(nb.m('MULTIPLY', nb.m('SUBTRACT', 1.0, nb.ao()), ao), c, '#3a2a30', 'MULTIPLY')
    nb.set(bsdf.inputs['Base Color'], c)
    bsdf.inputs['Roughness'].default_value = 1.0
    if emit:
        nb.set(bsdf.inputs['Emission Color'], ecol if ecol is not None else coul)
        bsdf.inputs['Emission Strength'].default_value = emit
    MATS[cle] = mt
    return mt


# ---- motifs

def m_enduit(nb, v):
    """Enduit chaud des étages, pierre en bossage au rez-de-chaussée, éclats d'enduit qui montrent la brique,
    coulures sous les appuis."""
    z = nb.xyz(v)['Z']
    t = nb.bruit(v, 0.6, 3.0)
    base = nb.mix(nb.lisse(t, 0.35, 0.65), *VAR['enduit'])
    grain = nb.bruit(v, 60.0, 2.0)
    base = nb.mix(nb.m('MULTIPLY', nb.m('SUBTRACT', grain, 0.5), 0.12), base, (1, 1, 1, 1), 'LINEAR_LIGHT')
    bc, bf = nb.brique(nb.etire(v, (1, 1, 1)), '#b8644a', '#9c4c38', '#d8b89a', 4.0, 0.25, 0.075, 0.012)
    # éclats : taches de bruit, plus nombreuses en bas et près des angles du bâtiment
    xs = nb.xyz(v)['X']
    coin = nb.lisse(nb.m('ABSOLUTE', xs), 3.2, 4.0)
    bas = nb.lisse(z, 5.0, 3.9)
    zone = nb.m('MAXIMUM', nb.m('MULTIPLY', coin, 0.9), nb.m('MULTIPLY', bas, 0.0))
    seuil = nb.m('SUBTRACT', 0.74, nb.m('MULTIPLY', zone, 0.12))
    ec = nb.bruit(v, 1.6, 6.0, 0.62)
    chip = nb.m('GREATER_THAN', ec, seuil)
    liseret = nb.m('SUBTRACT', nb.m('GREATER_THAN', ec, nb.m('SUBTRACT', seuil, 0.025)), chip)
    c = nb.mix(chip, base, bc)
    c = nb.mix(nb.m('MULTIPLY', liseret, 0.8), c, '#fbe6c4')
    # coulures verticales
    st = nb.bruit(nb.etire(v, (14.0, 14.0, 0.5)), 1.0, 2.0)
    c = nb.mix(nb.m('MULTIPLY', nb.lisse(st, 0.5, 0.75), 0.22), c, '#8a6a50', 'MULTIPLY')
    # rez-de-chaussée : pierre de taille en bossage, joints creux
    pc, pf = nb.brique(v, '#d9c6a5', '#cbb590', '#7d6b58', 1.0, 0.0, 0.32, 0.03 * 0 + 0.012, 0.0)
    pc = nb.mix(nb.m('MULTIPLY', nb.m('SUBTRACT', grain, 0.5), 0.18), pc, (1, 1, 1, 1), 'LINEAR_LIGHT')
    return nb.mix(nb.m('LESS_THAN', z, 3.78), c, pc)


def m_rayures(c1, c2, larg=0.3):
    def f(nb, v):
        x = nb.xyz(v)['X']
        s = nb.m('GREATER_THAN', nb.m('FRACT', nb.m('DIVIDE', x, larg)), 0.5)
        c = nb.mix(s, c1, c2)
        tr = nb.bruit(nb.etire(v, (40, 40, 3)), 1.0, 2.0)
        return nb.mix(nb.m('MULTIPLY', nb.lisse(tr, 0.45, 0.8), 0.25), c, '#806050', 'MULTIPLY')
    return f


def m_tuiles(nb, v):
    """Tuiles plates en écailles : chaque rang (le maillage est en gradins) porte des arrondis peints."""
    x, y, z = nb.xyz(v)
    lon = nb.m('DIVIDE', z, 0.24)
    rang = nb.m('FLOOR', lon)
    u = nb.m('ADD', nb.m('DIVIDE', x, 0.26), nb.m('MULTIPLY', rang, 0.5))
    fu = nb.m('SUBTRACT', nb.m('FRACT', u), 0.5)
    fv = nb.m('FRACT', lon)
    # bord arrondi : distance au bas de l'écaille
    arc = nb.m('SUBTRACT', fv, nb.m('MULTIPLY', nb.m('MULTIPLY', fu, fu), 1.6))
    trait = nb.m('LESS_THAN', arc, 0.07)
    cell = nb.n('ShaderNodeTexWhiteNoise', {'Vector': nb.n('ShaderNodeCombineXYZ',
                                            {'X': nb.m('FLOOR', u), 'Y': rang}).outputs[0]}, noise_dimensions='3D')
    cv = cell.outputs['Value']
    c = nb.n('ShaderNodeValToRGB', {'Fac': cv})
    cr = c.color_ramp
    cr.elements[0].color, cr.elements[1].color = srgb('#b9573a'), srgb('#d98a55')
    cr.elements.new(0.5).color = srgb('#c96f45')
    col = nb.mix(nb.m('MULTIPLY', trait, 0.55), c.outputs['Color'], '#5a2c22', 'MULTIPLY')
    mousse = nb.m('MULTIPLY', nb.lisse(nb.bruit(v, 3.0, 4.0), 0.58, 0.72), nb.lisse(fv, 0.5, 0.0))
    return nb.mix(nb.m('MULTIPLY', mousse, 0.7), col, '#7d8a3c')


def m_brique(nb, v):
    c, f = nb.brique(v, '#b05a42', '#8e4232', '#cbb59a', 5.0, 0.25, 0.08, 0.015)
    suie = nb.lisse(nb.xyz(v)['Z'], 12.4, 13.4)
    return nb.mix(nb.m('MULTIPLY', suie, 0.7), c, '#2b2420', 'MULTIPLY')


def m_bois_peint(coul, sous='#c9a77a'):
    def f(nb, v):
        g = nb.n('ShaderNodeTexWave', {'Vector': nb.etire(v, (1, 1, 0.08)), 'Scale': 6.0, 'Distortion': 6.0,
                                       'Detail': 3.0}, wave_type='BANDS', bands_direction='X').outputs['Fac']
        c = nb.mix(nb.m('MULTIPLY', g, 0.12), coul, '#000000', 'MULTIPLY')
        return c                     # plus d'écaillage : à 10 m, il se lisait comme des taches de cuisson
    return f


def m_bois(clair='#c79058', fonce='#8a5a32', echelle=5.0, axe='X'):
    def f(nb, v):
        g = nb.n('ShaderNodeTexWave', {'Vector': v, 'Scale': echelle, 'Distortion': 8.0, 'Detail': 4.0},
                 wave_type='RINGS' if axe == 'R' else 'BANDS', bands_direction=axe if axe != 'R' else 'X').outputs['Fac']
        return nb.mix(g, clair, fonce)
    return f


def m_pave(nb, v):
    c, f = nb.brique(nb.etire(v, (1, 1, 1)), '#8f8a86', '#a39d96', '#5d5857', 3.2, 0.0, 0.5, 0.02)
    return c


def m_verre(haut='#f6c79a', bas='#3d4a63', reflet=True):
    def f(nb, v):
        g = nb.tc('Generated')
        x, y, z = nb.xyz(g)
        c = nb.mix(nb.lisse(z, 0.05, 1.0), bas, haut)
        if reflet:
            d = nb.m('ADD', x, nb.m('MULTIPLY', z, 0.8))
            bande = nb.m('MULTIPLY', nb.lisse(nb.m('ABSOLUTE', nb.m('SUBTRACT', d, 0.9)), 0.12, 0.04), 0.45)
            c = nb.mix(bande, c, (1, 1, 1, 1), 'SCREEN')
        return c
    return f


def m_carreaux(nb, v):
    c, f = nb.brique(nb.etire(v, (1, 1, 1)), '#f4ead6', '#efe0c4', '#b9a789', 6.0, 0.0, 0.5, 0.01)
    return c


def m_grad(bas, haut, axe='Z'):
    def f(nb, v):
        return nb.mix(nb.xyz(nb.tc('Generated'))[axe], bas, haut)
    return f


def m_pain(cuit='#c97a2a', dore='#e8b05a'):
    def f(nb, v):
        g = nb.tc('Generated')
        z = nb.xyz(g)['Z']
        n = nb.bruit(v, 25.0, 3.0)
        c = nb.mix(nb.lisse(z, 0.2, 0.9), dore, cuit)
        return nb.mix(nb.m('MULTIPLY', nb.lisse(n, 0.4, 0.7), 0.35), c, '#f3d9a4')
    return f


def m_canettes(nb, v):
    x, y, z = nb.xyz(nb.tc('Object'))
    bande = nb.m('MULTIPLY', nb.m('GREATER_THAN', z, -0.025), nb.m('LESS_THAN', z, 0.02))
    w = nb.n('ShaderNodeTexWhiteNoise', {'Vector': nb.n('ShaderNodeCombineXYZ', {}).outputs[0]})
    return bande


def m_carrosserie(coul, accent):
    """Tôle peinte de l'équipe : bandeau ondulé crème sur les flancs, plus clair en haut, rayures et coups."""
    def f(nb, v):
        x, y, z = nb.xyz(v)
        onde = nb.m('ADD', 1.05, nb.m('MULTIPLY', nb.m('SINE', nb.m('MULTIPLY', y, 5.0)), 0.12))
        dz = nb.m('ABSOLUTE', nb.m('SUBTRACT', z, onde))
        flanc = nb.lisse(nb.m('ABSOLUTE', nb.vec('DOT_PRODUCT', nb.geo().outputs['Normal'], (1, 0, 0))), 0.7, 0.9)
        b1 = nb.m('MULTIPLY', nb.m('LESS_THAN', dz, 0.16), flanc)
        b2 = nb.m('MULTIPLY', nb.m('LESS_THAN', dz, 0.11), flanc)
        c = nb.mix(nb.lisse(z, 0.2, 2.1), coul, nb.mix(0.25, coul, '#fff3dc'))
        c = nb.mix(b1, c, '#fff1d6')
        c = nb.mix(b2, c, accent)
        ray = nb.bruit(nb.etire(v, (2.0, 60.0, 60.0)), 3.0, 1.0)
        c = nb.mix(nb.m('MULTIPLY', nb.lisse(ray, 0.7, 0.73), 0.18), c, '#e8e0d8')
        return c
    return f


# ================================================================ géométrie

def lier(o):
    bpy.context.scene.collection.objects.link(o)
    return o


def obj(nom, bm, m, lisse=False, p='facade'):
    me = bpy.data.meshes.new(nom)
    bm.to_mesh(me)
    bm.free()
    if lisse:
        for f in me.polygons:
            f.use_smooth = True
    o = lier(bpy.data.objects.new(nom, me))
    if m is not None:
        o.data.materials.append(m)
    return piece(o, p)


def modif(o, typ, **kw):
    md = o.modifiers.new(typ.lower(), typ)
    for k, v in kw.items():
        setattr(md, k, v)
    return md


def figer(o):
    """Applique les modificateurs (sans opérateur) et les transformations."""
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.clear()
    old = o.data
    o.data = me
    me.transform(o.matrix_basis)
    o.matrix_basis = Matrix()
    if old.users == 0:
        bpy.data.meshes.remove(old)
    return o


def biseau(o, w=0.012, seg=1, angle=35):
    modif(o, 'BEVEL', width=w, segments=seg, limit_method='ANGLE', angle_limit=math.radians(angle))
    return o


def boite(nom, x0, x1, y0, y1, z0, z1, m, bev=0.0, seg=1, p='facade'):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector(((x0 + x1) / 2 + v.co.x * (x1 - x0), (y0 + y1) / 2 + v.co.y * (y1 - y0),
                       (z0 + z1) / 2 + v.co.z * (z1 - z0)))
    o = obj(nom, bm, m, p=p)
    if bev:
        modif(o, 'BEVEL', width=bev, segments=seg, limit_method='ANGLE', angle_limit=math.radians(30))
    return o


def cylindre(nom, c, r, h, m, seg=12, r2=None, axe='z', p='facade', lisse=True, bouts=True):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=bouts, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=h)
    o = obj(nom, bm, m, lisse=lisse, p=p)
    o.location = c
    if axe == 'x':
        o.rotation_euler = (0, math.pi / 2, 0)
    elif axe == 'y':
        o.rotation_euler = (math.pi / 2, 0, 0)
    return o


def boule(nom, c, r, m, sc=(1, 1, 1), u=10, v=7, p='facade', rot=(0, 0, 0), bosses=0.0, graine=0):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r)
    if bosses:
        rr = random.Random(graine)
        ph = [rr.uniform(0, 6.28) for _ in range(6)]
        for vt in bm.verts:
            d = vt.co.normalized()
            k = 1 + bosses * (math.sin(d.x * 5 + ph[0]) * math.sin(d.y * 4 + ph[1]) * math.sin(d.z * 5 + ph[2])
                              + 0.5 * math.sin(d.x * 11 + ph[3]) * math.sin(d.z * 9 + ph[4]))
            vt.co *= k
    for vt in bm.verts:
        vt.co = Vector((vt.co.x * sc[0], vt.co.y * sc[1], vt.co.z * sc[2]))
    o = obj(nom, bm, m, lisse=True, p=p)
    o.location = c
    o.rotation_euler = rot
    return o


def catmull(pts, n):
    """Rééchantillonne une polyligne de contrôle en courbe lisse (Catmull-Rom) de n points."""
    P = [Vector(p) for p in pts]
    P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    out = []
    segs = len(pts) - 1
    for i in range(n):
        t = i / (n - 1) * segs
        k = min(int(t), segs - 1)
        u = t - k
        p0, p1, p2, p3 = P[k], P[k + 1], P[k + 2], P[k + 3]
        out.append(0.5 * ((2 * p1) + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u
                          + (-p0 + 3 * p1 - 3 * p2 + p3) * u ** 3))
    return out


def interp(vals, t):
    """Interpolation linéaire d'une liste de valeurs (scalaires ou tuples) en t ∈ [0, 1]."""
    s = t * (len(vals) - 1)
    k = min(int(s), len(vals) - 2)
    u = s - k
    a, b = vals[k], vals[k + 1]
    if isinstance(a, tuple):
        return tuple(a[i] + (b[i] - a[i]) * u for i in range(len(a)))
    return a + (b - a) * u


def balayage(nom, ctrl, rayons, m, seg=8, n=None, p='facade', ref=None, plis=None, bouts=True, lisse=True,
             fermer=False):
    """Tube de section elliptique balayée le long d'une courbe lisse (repère transporté parallèlement).
    rayons : liste (r ou (rx, ry)) interpolée le long de la courbe ; plis(t, angle) -> facteur de rayon (plis du
    tissu, bourrelets) ; ref : direction de rx au départ."""
    n = n or max(4, len(ctrl) * 3)
    pts = catmull(ctrl, n) if len(ctrl) > 2 else [Vector(ctrl[0]).lerp(Vector(ctrl[1]), i / (n - 1)) for i in range(n)]
    T = []
    for i in range(n):
        a, b = pts[max(i - 1, 0)], pts[min(i + 1, n - 1)]
        T.append((b - a).normalized())
    r0 = Vector(ref) if ref else (Vector((0, 0, 1)) if abs(T[0].z) < 0.9 else Vector((1, 0, 0)))
    Nn = (r0 - T[0] * r0.dot(T[0])).normalized()
    bm = bmesh.new()
    anneaux = []
    for i in range(n):
        if i:
            Nn = (T[i - 1].rotation_difference(T[i]) @ Nn).normalized()
        B = T[i].cross(Nn)
        t = i / (n - 1)
        r = interp(rayons, t) if isinstance(rayons, list) else rayons
        rx, ry = r if isinstance(r, tuple) else (r, r)
        anneau = []
        for k in range(seg):
            a = 2 * math.pi * k / seg
            f = plis(t, a) if plis else 1.0
            anneau.append(bm.verts.new(pts[i] + (Nn * math.cos(a) * rx + B * math.sin(a) * ry) * f))
        anneaux.append(anneau)
    for i in range(n - 1):
        for k in range(seg):
            a, b = anneaux[i][k], anneaux[i][(k + 1) % seg]
            c, d = anneaux[i + 1][(k + 1) % seg], anneaux[i + 1][k]
            bm.faces.new((a, b, c, d))
    if bouts:
        for an, sens in ((anneaux[0], -1), (anneaux[-1], 1)):
            c = sum((v.co for v in an), Vector()) / len(an)
            if (an[0].co - c).length < 0.004:
                continue
            ctr = bm.verts.new(c + (T[0] * -1 if sens < 0 else T[-1]) * (an[0].co - c).length * 0.35)
            for k in range(seg):
                a, b = an[k], an[(k + 1) % seg]
                bm.faces.new((b, a, ctr) if sens < 0 else (a, b, ctr))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return obj(nom, bm, m, lisse=lisse, p=p)


def surface(nom, nu, nv, f, m, p='facade', lisse=True):
    """Surface paramétrique f(u, v) -> (x, y, z), u, v ∈ [0, 1]."""
    bm = bmesh.new()
    V = [[bm.verts.new(f(i / nu, j / nv)) for j in range(nv + 1)] for i in range(nu + 1)]
    for i in range(nu):
        for j in range(nv):
            bm.faces.new((V[i][j], V[i + 1][j], V[i + 1][j + 1], V[i][j + 1]))
    return obj(nom, bm, m, lisse=lisse, p=p)


def moulure(nom, prof, x0, x1, m, p='facade', bouts=True):
    """Moulure : profil (y, z) extrudé le long de x, bouts fermés."""
    bm = bmesh.new()
    a = [bm.verts.new((x0, y, z)) for y, z in prof]
    b = [bm.verts.new((x1, y, z)) for y, z in prof]
    for i in range(len(prof) - 1):
        bm.faces.new((a[i], b[i], b[i + 1], a[i + 1]))
    if bouts:
        bm.faces.new(list(reversed(a)))
        bm.faces.new(b)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return obj(nom, bm, m, p=p)


def cadre(nom, x0, x1, z0, z1, l, y0, y1, m, p='facade', bev=0.0):
    """Anneau rectangulaire (encadrement) de largeur l, extrudé de y0 à y1."""
    bm = bmesh.new()
    ext = [(x0 - l, z0 - l), (x1 + l, z0 - l), (x1 + l, z1 + l), (x0 - l, z1 + l)]
    inn = [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]
    for y in (y0, y1):
        pass
    E0 = [bm.verts.new((x, y0, z)) for x, z in ext]
    I0 = [bm.verts.new((x, y0, z)) for x, z in inn]
    E1 = [bm.verts.new((x, y1, z)) for x, z in ext]
    I1 = [bm.verts.new((x, y1, z)) for x, z in inn]
    for k in range(4):
        j = (k + 1) % 4
        bm.faces.new((E0[k], E0[j], I0[j], I0[k]))
        bm.faces.new((E1[k], I1[k], I1[j], E1[j]))
        bm.faces.new((E0[k], E1[k], E1[j], E0[j]))
        bm.faces.new((I0[k], I0[j], I1[j], I1[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = obj(nom, bm, m, p=p)
    if bev:
        biseau(o, bev)
    return o


def texte3d(nom, t, c, taille, m, ext=0.02, bev=0.006, police='DejaVuSerif-Bold.ttf', p='facade', rot=(math.pi / 2, 0, 0),
            res=3, esp=1.0):
    cu = bpy.data.curves.new(nom, 'FONT')
    cu.body = t
    cu.font = bpy.data.fonts.load(DEJAVU + police, check_existing=True)
    cu.size = taille
    cu.align_x, cu.align_y = 'CENTER', 'CENTER'
    cu.extrude = ext
    cu.bevel_depth = bev
    cu.bevel_resolution = 0 if bev else 0
    cu.resolution_u = res
    cu.space_character = esp
    o = lier(bpy.data.objects.new(nom, cu))
    o.data.materials.append(m)
    o.location = c
    o.rotation_euler = rot
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    mo = lier(bpy.data.objects.new(nom, me))
    mo.matrix_world = o.matrix_world
    bpy.data.objects.remove(o)
    # le dos des lettres est collé au panneau : on le retire
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1), verts=bm.verts, edges=bm.edges)
    dos = [f for f in bm.faces if f.normal.z < -0.9]
    bmesh.ops.delete(bm, geom=dos, context='FACES')
    bm.to_mesh(me)
    bm.free()
    return piece(mo, p)


def feuillage(nom, c, r, m, sc=(1, 1, 1), p='facade', graine=0, sub=1):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    rr = random.Random(graine)
    for v in bm.verts:
        v.co *= rr.uniform(0.78, 1.18)
        v.co = Vector((v.co.x * sc[0], v.co.y * sc[1], v.co.z * sc[2]))
    o = obj(nom, bm, m, lisse=True, p=p)
    o.location = c
    return o


def nb_tris(objs):
    return sum(sum(len(f.vertices) - 2 for f in o.data.polygons) for o in objs)


# ================================================================ façade de la boulangerie
# Repère Blender de la zone : x est, y nord (dans le mur), z haut ; la façade regarde le sud (-y), sol du trottoir z = 0.

MUR_EP = 0.45
VITRINE = (-3.25, 0.62, 0.74, 2.86)
PORTE = (1.02, 2.38, 0.0, 2.86)
# fenêtres des étages : (x0, x1, z0, z1, réglages) — rythme volontairement cassé
FENETRES = [
    (-2.75, -1.55, 3.98, 6.30, dict(balcon=True, volets=('ouvert', 'ouvert'), rideau=0.5)),
    (0.25, 1.25, 4.55, 6.25, dict(volets=('ouvert', 'ouvert'), rideau=0.8, cle=True)),
    (2.62, 3.17, 4.85, 6.05, dict(volets=None, rideau=0.0, petite=True)),
    (-2.95, -1.95, 7.30, 9.00, dict(volets=('mi', 'ferme'), rideau=0.7)),      # rideau : plus de trou noir
    (-0.25, 0.75, 7.30, 9.00, dict(volets=('ouvert', 'baille'), rideau=0.6, allume=True, cle=True)),
    (2.05, 3.05, 7.45, 9.00, dict(volets=('ouvert', 'ouvert'), rideau=0.35, jardiniere=True)),
]


def mats_facade():
    return dict(
        enduit=M('enduit' + VAR['suffixe'], VAR['enduit'][0], var=0.0, ao=0.55, bord=0.18, sale=1.1, motif=m_enduit),
        pierre=M('pierre', '#efe0c6', var=0.09, vs=3.0, ao=0.5, bord=0.3, sale=0.9),
        devanture=M('devanture' + VAR['suffixe'], VAR['devanture'], var=0.0, ao=0.45, bord=0.32, sale=0.6,
                    motif=m_bois_peint(VAR['devanture'])),
        or_=M('or', '#f2c25c', var=0.05, ao=0.3, bord=0.6, grad=0.5),
        creme=M('creme_devanture', '#f1e4c6', var=0.04, ao=0.4, bord=0.25),
        volet=M('volet', '#5b8fb4', var=0.0, ao=0.5, bord=0.3, motif=m_bois_peint('#5b8fb4', '#cfc6b0')),
        volet2=M('volet2', '#6f9e8c', var=0.0, ao=0.5, bord=0.3, motif=m_bois_peint('#6f9e8c', '#cfc6b0')),
        menuiserie=M('menuiserie', '#f3eee4', var=0.03, ao=0.5, bord=0.2),
        verre=M('verre', '#3d4a63', var=0.0, ao=0.2, bord=0.0, motif=m_verre()),
        verre_chaud=M('verre_chaud', '#ffcf86', var=0.05, ao=0.0, bord=0.0, emit=2.2, ecol='#ffb45c',
                      motif=m_verre('#ffe3a8', '#ffb862', False)),
        rideau=M('rideau', '#f5efe2', var=0.04, ao=0.5, bord=0.0),
        fer=M('fer', '#26302e', var=0.04, ao=0.2, bord=0.55),
        zinc=M('zinc', '#8796a0', var=0.08, ao=0.45, bord=0.35, sale=0.5),
        tuile=M('tuile', '#c96f45', var=0.0, ao=0.55, bord=0.25, motif=m_tuiles),
        brique=M('brique', '#b05a42', var=0.05, ao=0.5, bord=0.2, motif=m_brique),
        terre=M('terre_cuite', '#c9693f', var=0.08, ao=0.5, bord=0.3),
        feuille=M('feuille', '#4f8f45', var=0.18, vs=8.0, ao=0.8, bord=0.0),
        feuille2=M('feuille2', '#6aa64a', var=0.18, vs=8.0, ao=0.8, bord=0.0),
        fleur=M('fleur', '#ff4f5e', var=0.1, ao=0.5, bord=0.0),
        fleur2=M('fleur2', '#ff8fb0', var=0.1, ao=0.5, bord=0.0),
        interieur=M('interieur', '#a8927a', var=0.0, ao=0.6, bord=0.0, motif=m_carreaux, emit=0.22 + 0.6 * bool(VAR['lumiere']),
                    ecol='#ffb870'),
        etagere=M('etagere', '#b9834f', var=0.0, ao=0.5, bord=0.3, motif=m_bois()),
        osier=M('osier', '#c08a4a', var=0.0, ao=0.6, bord=0.2, motif=m_bois('#d6a462', '#8f5a2a', 40.0, 'Z')),
        pain=M('pain' + VAR['suffixe'], VAR['pain'][0], var=0.0, ao=0.55, bord=0.45, motif=m_pain(*VAR['pain'])),
        pain_f=M('pain_fonce', '#9c5524', var=0.0, ao=0.55, bord=0.35, motif=m_pain('#8a4a1c', '#c47b34')),
        croissant=M('croissant', '#d98c32', var=0.0, ao=0.75, bord=0.45, motif=m_pain('#b8641e', '#f2b65a')),
        tarte=M('tarte', '#e04a4a', var=0.1, ao=0.4, bord=0.3),
        ardoise=M('ardoise', '#2a2f2e', var=0.06, ao=0.3, bord=0.1),
        craie=M('craie', '#f4f1ea', var=0.08, ao=0.0, bord=0.0),
        lampe=M('lanterne', '#ffd28a', var=0.0, ao=0.0, bord=0.0, emit=4.0, ecol='#ffc070'),
        plaque=M('plaque', '#2f5fa8', var=0.02, ao=0.3, bord=0.5),
        blanc=M('blanc_email', '#f6f2ea', var=0.02, ao=0.2, bord=0.0),
        laiton=M('laiton', '#d6a84a', var=0.05, ao=0.3, bord=0.6),
        sombre=M('sombre', '#3a2a24', var=0.05, ao=0.3, bord=0.1),
    )


def mur_perce(nom, x0, x1, z0, z1, trous, ep, m):
    """Mur plein percé de baies : grille découpée sur les bords des baies, cellules des baies retirées, puis
    Solidify (le rebord fait les tableaux de baie) et Bevel sur les arêtes vives ; le dos (jamais vu) est retiré."""
    xs = sorted({x0, x1} | {t[0] for t in trous} | {t[1] for t in trous})
    zs = sorted({z0, z1} | {t[2] for t in trous} | {t[3] for t in trous})
    bm = bmesh.new()
    V = {(i, j): bm.verts.new((x, 0.0, z)) for i, x in enumerate(xs) for j, z in enumerate(zs)}
    for i in range(len(xs) - 1):
        for j in range(len(zs) - 1):
            cx, cz = (xs[i] + xs[i + 1]) / 2, (zs[j] + zs[j + 1]) / 2
            if any(t[0] < cx < t[1] and t[2] < cz < t[3] for t in trous):
                continue
            bm.faces.new((V[i, j], V[i, j + 1], V[i + 1, j + 1], V[i + 1, j]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    o = obj(nom, bm, m)
    for f in o.data.polygons:
        pass
    modif(o, 'SOLIDIFY', thickness=ep, offset=1.0, use_rim=True, use_even_offset=True)
    biseau(o, 0.025, 2)
    figer(o)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    dos = [f for f in bm.faces if f.normal.y > 0.9 and f.calc_center_median().y > ep * 0.5]
    bmesh.ops.delete(bm, geom=dos, context='FACES')
    bm.to_mesh(o.data)
    bm.free()
    return o


def persienne(nom, xh, z0, z1, larg, sens, angle, m):
    """Volet persienné : cadre + lames inclinées (une seule surface en dents de scie), pivote sur sa charnière
    (xh, y = -0.045). sens = +1 : le volet fermé s'étend vers +x. angle : 0 fermé, pi ouvert à plat sur le mur."""
    pieces = []
    w = larg
    e = 0.035
    xa, xb = (0, w) if sens > 0 else (-w, 0)
    pieces.append(boite(nom + '_m1', xa, xa + 0.055, -e, 0, z0, z1, m))
    pieces.append(boite(nom + '_m2', xb - 0.055, xb, -e, 0, z0, z1, m))
    pieces.append(boite(nom + '_t1', xa, xb, -e, 0, z0, z0 + 0.07, m))
    pieces.append(boite(nom + '_t2', xa, xb, -e, 0, z1 - 0.07, z1, m))
    pieces.append(boite(nom + '_t3', xa, xb, -e, 0, (z0 + z1) / 2 - 0.03, (z0 + z1) / 2 + 0.03, m))
    prof = []
    z = z0 + 0.07
    pas = 0.075
    while z + pas <= z1 - 0.07 + 1e-4:
        prof += [(-e + 0.004, z), (-0.006, z + pas * 0.92), (-e + 0.004, z + pas * 0.92)]
        z += pas
    pieces.append(moulure(nom + '_lames', prof, xa + 0.05, xb - 0.05, m, bouts=False))
    for o in pieces:
        figer(o)
    o = joindre_objs(pieces, nom)
    ang = -angle if sens > 0 else angle
    rot = Matrix.Rotation(ang, 4, 'Z')
    o.data.transform(Matrix.Translation((xh, -0.045, 0)) @ rot)
    return o


def joindre_objs(objs, nom):
    """Joint des maillages (même matière ou non) sans opérateur."""
    bm = bmesh.new()
    mats = []
    for o in objs:
        me = o.data
        idx = {}
        for i, mt in enumerate(me.materials):
            if mt not in mats:
                mats.append(mt)
            idx[i] = mats.index(mt)
        for f in me.polygons:
            pass
        tmp = me.copy()
        tmp.transform(o.matrix_world)
        for f in tmp.polygons:
            f.material_index = idx.get(f.material_index, 0)
        bm.from_mesh(tmp)
        bpy.data.meshes.remove(tmp)
    p = objs[0].get('piece', 'facade')
    for o in objs:
        bpy.data.objects.remove(o)
    me = bpy.data.meshes.new(nom)
    bm.to_mesh(me)
    bm.free()
    for mt in mats:
        me.materials.append(mt)
    o = lier(bpy.data.objects.new(nom, me))
    return piece(o, p)


def fenetre(i, x0, x1, z0, z1, mt, balcon=False, volets=None, rideau=0.0, allume=False, cle=False, petite=False,
            jardiniere=False):
    w, h = x1 - x0, z1 - z0
    n = f'fen{i}'
    # encadrement en pierre légèrement saillant, appui mouluré, clé de voûte
    cadre(n + '_cadre', x0, x1, z0, z1, 0.12, -0.035, 0.0, mt['pierre'], bev=0.01)
    if not balcon:
        biseau(boite(n + '_appui', x0 - 0.16, x1 + 0.16, -0.11, 0.06, z0 - 0.09, z0 + 0.0, mt['pierre']), 0.015, 2)
        for sx in (x0 + 0.05, x1 - 0.13):
            moulure(n + '_cons', [(0.0, z0 - 0.09), (-0.08, z0 - 0.09), (-0.07, z0 - 0.14), (-0.035, z0 - 0.2),
                                  (0.0, z0 - 0.23)], sx, sx + 0.08, mt['pierre'])
    if cle:
        bm = bmesh.new()
        cx = (x0 + x1) / 2
        pts = [(cx - 0.09, z1 + 0.13), (cx + 0.09, z1 + 0.13), (cx + 0.07, z1 - 0.02), (cx - 0.07, z1 - 0.02)]
        a = [bm.verts.new((x, -0.07, z)) for x, z in pts]
        b = [bm.verts.new((x, 0.0, z)) for x, z in pts]
        bm.faces.new(a)
        for k in range(4):
            bm.faces.new((a[k], b[k], b[(k + 1) % 4], a[(k + 1) % 4]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        biseau(obj(n + '_cle', bm, mt['pierre']), 0.01)
    # menuiserie en retrait (tableau de 14 cm) : dormant, deux vantaux, petits bois
    yj = 0.14
    cadre(n + '_dormant', x0 + 0.06, x1 - 0.06, z0 + 0.06, z1 - 0.06, 0.06, yj - 0.03, yj + 0.02, mt['menuiserie'])
    if not petite:
        boite(n + '_meneau', (x0 + x1) / 2 - 0.035, (x0 + x1) / 2 + 0.035, yj - 0.04, yj + 0.02, z0 + 0.06, z1 - 0.06,
              mt['menuiserie'])
    nb_bois = 3 if h > 2.0 else 2
    for k in range(1, nb_bois + 1):
        zz = z0 + 0.06 + (h - 0.12) * k / (nb_bois + 1)
        boite(n + f'_pb{k}', x0 + 0.06, x1 - 0.06, yj - 0.025, yj + 0.0, zz - 0.016, zz + 0.016, mt['menuiserie'])
    if balcon:
        boite(n + '_soub', x0 + 0.06, x1 - 0.06, yj - 0.03, yj + 0.02, z0 + 0.06, z0 + 0.5, mt['menuiserie'])
    vt = boite(n + '_vitre', x0, x1, yj + 0.025, yj + 0.035, z0, z1, mt['verre_chaud'] if allume else mt['verre'])
    # rideau de voile froncé, tiré d'un côté (entre le vitrage et les petits bois)
    if rideau:
        cw = (w - 0.12) * rideau
        xa = x1 - 0.06 - cw
        za, zb = z0 + (0.5 if balcon else 0.08), z1 - 0.08

        def f(u, v, xa=xa, cw=cw, za=za, zb=zb):
            x = xa + cw * u
            z = za + (zb - za) * v
            # plis plus serrés vers le bas où le voile est retenu
            amp = 0.012 + 0.02 * (1 - v)
            return (x + 0.04 * (1 - v) * u * (1 - u), yj + 0.018 - amp * (0.5 + 0.5 * math.sin(u * cw * 70)), z)
        surface(n + '_rideau', 24, 4, f, mt['rideau'])
    # volets persiennés
    if volets:
        mv = mt['volet2'] if i % 2 else mt['volet']
        for (sens, xh), etat in zip(((1, x0 - 0.0), (-1, x1 + 0.0)), volets):
            ang = {'ouvert': math.pi * 0.985, 'ferme': 0.0, 'mi': math.pi * 0.5, 'baille': math.pi * 0.72}[etat]
            vz0, vz1 = z0 + 0.02, z1 - 0.02
            o = persienne(n + f'_volet{sens}', xh, vz0, vz1, w / 2, sens, ang, mv)
            if etat == 'baille':
                # volet décroché d'un gond : il pend de travers
                c = Vector((xh, -0.05, vz1))
                o.data.transform(Matrix.Translation(c) @ Matrix.Rotation(math.radians(4), 4, 'Y') @
                                 Matrix.Translation(-c))
    if jardiniere:
        biseau(boite(n + '_bac', x0 - 0.05, x1 + 0.05, -0.32, -0.1, z0 - 0.06, z0 + 0.2, mt['terre']), 0.02, 2)
        for k in range(5):
            xx = x0 + (k + 0.5) * w / 5
            feuillage(n + f'_ff{k}', (xx, -0.21, z0 + 0.25), 0.13, mt['feuille'] if k % 2 else mt['feuille2'],
                      sc=(1.2, 0.9, 0.9), graine=k + i * 10)
            for q in range(3):
                feuillage(n + f'_fl{k}{q}', (xx + R.uniform(-0.1, 0.1), -0.25 + R.uniform(-0.05, 0.05),
                                             z0 + 0.32 + R.uniform(0, 0.06)), 0.04, mt['fleur'], sub=0, graine=q)
    if balcon:
        balcon_fer(n, x0, x1, z0, mt)


def balcon_fer(n, x0, x1, z0, mt):
    xa, xb = x0 - 0.3, x1 + 0.3
    dalle = boite(n + '_dalle', xa, xb, -0.58, 0.0, z0 - 0.14, z0 + 0.0, mt['pierre'])
    biseau(dalle, 0.02, 2)
    moulure(n + '_dalle_m', [(0.0, z0 - 0.14), (-0.55, z0 - 0.14), (-0.5, z0 - 0.2), (0.0, z0 - 0.2)], xa + 0.05,
            xb - 0.05, mt['pierre'])
    for x in (xa + 0.1, (xa + xb) / 2 - 0.05, xb - 0.2):
        prof = [(0.0, z0 - 0.2), (-0.5, z0 - 0.2), (-0.48, z0 - 0.27), (-0.38, z0 - 0.3), (-0.26, z0 - 0.36),
                (-0.16, z0 - 0.48), (-0.1, z0 - 0.58), (-0.05, z0 - 0.66), (0.0, z0 - 0.68)]
        biseau(moulure(n + f'_console{x:.1f}', prof, x, x + 0.1, mt['pierre']), 0.01)
    # garde-corps en fer forgé
    zt, zb = z0 + 0.95, z0 + 0.1
    yf = -0.52
    for zz, r in ((zt, 0.024), (zb, 0.016)):
        balayage(n + f'_lisse{zz:.1f}', [(xa + 0.05, -0.02, zz), (xa + 0.05, yf + 0.06, zz), (xa + 0.11, yf, zz),
                                          (xb - 0.11, yf, zz), (xb - 0.05, yf + 0.06, zz), (xb - 0.05, -0.02, zz)],
                 r, mt['fer'], seg=6, n=24)
    nbar = 16
    for k in range(nbar + 1):
        x = xa + 0.1 + (xb - xa - 0.2) * k / nbar
        if abs(x - (xa + xb) / 2) < 0.22:
            continue
        cylindre(n + f'_bar{k}', (x, yf, (zt + zb) / 2), 0.011, zt - zb, mt['fer'], seg=5, bouts=False)
    for y in (-0.15, -0.33):
        for x in (xa + 0.05, xb - 0.05):
            cylindre(n + f'_bars{x:.1f}{y}', (x, y, (zt + zb) / 2), 0.011, zt - zb, mt['fer'], seg=5, bouts=False)
    # motif central : deux volutes en C dos à dos
    cx, cz = (xa + xb) / 2, (zt + zb) / 2
    for s in (-1, 1):
        pts = []
        for k in range(14):
            t = k / 13
            a = math.pi * 0.5 + s * t * math.pi * 1.6
            rr = 0.17 * (1 - 0.6 * t)
            pts.append((cx + s * 0.08 + rr * math.cos(a) * -s * -1, yf, cz + rr * math.sin(a)))
        balayage(n + f'_volute{s}', pts, [0.012, 0.009], mt['fer'], seg=5, n=20)
    cylindre(n + '_axe', (cx, yf, cz), 0.014, zt - zb, mt['fer'], seg=6, bouts=False)
    # plantes : deux pots de géraniums et un lierre qui retombe
    for k, x in enumerate((xa + 0.3, xb - 0.35)):
        cylindre(n + f'_pot{k}', (x, -0.3, z0 + 0.14), 0.12, 0.28, mt['terre'], seg=10, r2=0.15)
        cylindre(n + f'_potb{k}', (x, -0.3, z0 + 0.29), 0.165, 0.05, mt['terre'], seg=10)
        feuillage(n + f'_ger{k}', (x, -0.3, z0 + 0.45), 0.22, mt['feuille'], sc=(1.1, 1.0, 0.85), graine=k)
        for q in range(6):
            a = q * 1.05 + k
            feuillage(n + f'_gfl{k}{q}', (x + 0.16 * math.cos(a), -0.3 + 0.14 * math.sin(a), z0 + 0.58 + 0.05 * (q % 2)),
                      0.055, mt['fleur'] if k == 0 else mt['fleur2'], sub=0, graine=q)


def croissant(nom, c, taille, m, p='facade', rot=(0, 0, 0), seg=10, n=33, nb_rouleaux=7):
    """Croissant : croissant de lune balayé, section plus épaisse au centre, rouleaux de pâte marqués."""
    pts = []
    for k in range(9):
        t = k / 8
        a = math.radians(205 - 230 * t)
        pts.append((math.cos(a) * 0.5, 0.0, math.sin(a) * 0.42 - 0.12 * math.sin(math.pi * t)))

    def plis(t, a):
        return 0.86 + 0.14 * abs(math.sin(math.pi * nb_rouleaux * t)) ** 0.6

    rayons = [(0.03, 0.03), (0.1, 0.09), (0.19, 0.16), (0.24, 0.2), (0.19, 0.16), (0.1, 0.09), (0.03, 0.03)]
    o = balayage(nom, pts, rayons, m, seg=seg, n=n, p=p, ref=(0, 1, 0), plis=plis)
    o.data.transform(Matrix.Diagonal((taille, taille, taille, 1)))
    o.rotation_euler = rot
    o.location = c
    return o


def devanture(mt):
    vx0, vx1, vz0, vz1 = VITRINE
    px0, px1, pz0, pz1 = PORTE
    dv, cr = mt['devanture'], mt['creme']
    # pilastres avec panneau en relief, socle et chapiteau
    for k, (a, b) in enumerate(((-3.78, vx0), (vx1, px0), (px1, 2.98))):
        biseau(boite(f'pil{k}', a, b, -0.17, 0.0, 0.0, 2.9, dv), 0.012)
        biseau(boite(f'pil{k}_pan', a + 0.07, b - 0.07, -0.2, -0.17, 0.42, 2.55, dv), 0.01, 2)
        biseau(boite(f'pil{k}_soc', a - 0.02, b + 0.02, -0.21, 0.0, 0.0, 0.3, dv), 0.015)
        biseau(boite(f'pil{k}_cha', a - 0.03, b + 0.03, -0.23, 0.0, 2.64, 2.76, cr), 0.012)
    # soubassement de la vitrine à deux panneaux
    biseau(boite('soub', vx0, vx1, -0.12, 0.0, 0.0, vz0, dv), 0.01)
    for k in range(2):
        a = vx0 + 0.12 + k * (vx1 - vx0) / 2
        b = a + (vx1 - vx0) / 2 - 0.24
        biseau(boite(f'soub_pan{k}', a, b, -0.15, -0.12, 0.14, vz0 - 0.12, dv), 0.015, 2)
        cadre(f'soub_cad{k}', a, b, 0.14, vz0 - 0.12, 0.025, -0.15, -0.12, cr)
    biseau(boite('tablette', vx0 - 0.02, vx1 + 0.02, -0.24, 0.12, vz0 - 0.02, vz0 + 0.04, cr), 0.012, 2)
    # bandeau d'enseigne, corniche moulurée en haut, baguette en bas
    biseau(boite('bandeau', -3.82, 3.02, -0.2, 0.0, 2.9, 3.62, dv), 0.012)
    cadre('bandeau_cad', -3.7, 2.9, 2.98, 3.54, 0.03, -0.235, -0.2, mt['or_'])
    moulure('corniche_dev', [(0.0, 3.62), (-0.24, 3.62), (-0.27, 3.66), (-0.31, 3.68), (-0.33, 3.74), (-0.36, 3.77),
                             (-0.36, 3.84), (0.0, 3.84)], -3.92, 3.12, cr)
    moulure('baguette_dev', [(0.0, 2.84), (-0.23, 2.84), (-0.25, 2.87), (-0.23, 2.9), (0.0, 2.9)], -3.86, 3.06, cr)
    texte3d('enseigne', VAR['nom'], (-0.42, -0.2, 3.25), 0.46 * min(1.0, 11.0 / max(len(VAR['nom']), 1)) ** 0.3,
            M('or_enseigne', '#ffd98a', var=0.0, ao=0.0, bord=0.3, emit=0.9, ecol='#ffcf70'), ext=0.03, bev=0.008, esp=1.06)
    # vitrine : châssis, petits bois, imposte
    cadre('vit_cad', vx0, vx1, vz0 + 0.04, vz1, 0.04, -0.09, -0.02, cr)
    for x in (vx0 + (vx1 - vx0) / 3, vx0 + 2 * (vx1 - vx0) / 3):
        boite(f'vit_mon{x:.1f}', x - 0.035, x + 0.035, -0.09, -0.02, vz0 + 0.04, vz1, cr)
    boite('vit_imp', vx0, vx1, -0.09, -0.02, 2.4, 2.46, cr)
    # porte : cadre, vantail vitré, panneau bas, poignée, imposte
    cadre('porte_cad', px0 + 0.05, px1 - 0.05, 0.02, pz1 - 0.02, 0.05, -0.1, 0.02, cr)
    biseau(boite('porte_bas', px0 + 0.1, px1 - 0.1, 0.06, 0.12, 0.04, 1.05, dv), 0.01)
    biseau(boite('porte_pan', px0 + 0.2, px1 - 0.2, 0.04, 0.06, 0.16, 0.92, dv), 0.012, 2)
    for a, b, c, d in ((px0 + 0.1, px0 + 0.2, 1.05, 2.42), (px1 - 0.2, px1 - 0.1, 1.05, 2.42),
                       (px0 + 0.1, px1 - 0.1, 2.32, 2.42)):
        boite(f'porte_m{a:.2f}{c}', a, b, 0.06, 0.12, c, d, dv)
    boite('porte_vitre', px0 + 0.2, px1 - 0.2, 0.1, 0.11, 1.05, 2.32, mt['verre_chaud'])
    boite('porte_imp_t', px0 + 0.1, px1 - 0.1, 0.06, 0.12, 2.42, 2.5, cr)
    boite('porte_imp', px0 + 0.1, px1 - 0.1, 0.1, 0.11, 2.5, pz1 - 0.08, mt['verre_chaud'])
    texte3d('numero', '12', ((px0 + px1) / 2, 0.095, 2.66), 0.16, mt['or_'], ext=0.004, bev=0.0)
    balayage('poignee', [(px1 - 0.27, 0.02, 1.05), (px1 - 0.3, 0.0, 1.1), (px1 - 0.3, 0.0, 1.4), (px1 - 0.27, 0.02, 1.45)],
             0.014, mt['laiton'], seg=6, n=12)
    # panneau « OUVERT » accroché derrière la vitre de la porte
    biseau(boite('ouvert', px0 + 0.3, px1 - 0.3, 0.085, 0.095, 1.6, 1.84, mt['blanc']), 0.006)
    texte3d('ouvert_t', 'OUVERT', ((px0 + px1) / 2, 0.083, 1.72), 0.11, mt['devanture'], ext=0.003, bev=0.0,
            police='DejaVuSans-Bold.ttf')
    biseau(boite('seuil', px0 - 0.04, px1 + 0.04, -0.2, 0.1, -0.02, 0.06, mt['pierre']), 0.015, 2)
    # intérieur de la vitrine : niche éclairée, étagères, pains et viennoiseries
    yb = 1.05
    bm = bmesh.new()
    pts = [(vx0, 0.0), (vx0, yb), (vx1, yb), (vx1, 0.0)]
    for x0_, y0_, x1_, y1_ in ((vx0, 0.0, vx0, yb), (vx0, yb, vx1, yb), (vx1, yb, vx1, 0.0)):
        a, b = bm.verts.new((x0_, y0_, vz0)), bm.verts.new((x1_, y1_, vz0))
        c, d = bm.verts.new((x1_, y1_, vz1)), bm.verts.new((x0_, y0_, vz1))
        bm.faces.new((a, b, c, d))
    obj('niche', bm, mt['interieur'])
    boite('niche_sol', vx0, vx1, -0.02, yb, vz0 - 0.05, vz0 + 0.04, mt['etagere'])
    boite('niche_plafond', vx0, vx1, 0.0, yb, vz1 - 0.02, vz1 + 0.05, mt['interieur'])
    for k, z in enumerate((1.5, 2.05)):
        biseau(boite(f'etag{k}', vx0 + 0.1, vx1 - 0.1, yb - 0.38, yb, z - 0.04, z, mt['etagere']), 0.01)
    if VAR['embleme'] not in ('baguette', 'croissant'):
        produits(VAR['embleme'], mt, vx0, vx1, vz0, yb)
    else:
        for k, z in enumerate((1.5, 2.05)):
            for q, x in enumerate(np.linspace(vx0 + 0.35, vx1 - 0.35, 6)):
                if (k + q) % 3 == 2:
                    continue
                o = boule(f'boule{k}{q}', (x + R.uniform(-0.05, 0.05), yb - 0.2, z + 0.1), 0.2,
                          mt['pain'] if (k + q) % 2 else mt['pain_f'], sc=(1.0, 0.95, 0.55), u=10, v=6, bosses=0.05, graine=q)
        # paniers de baguettes debout, inclinées
        for k, x in enumerate((vx0 + 0.45, vx1 - 0.55)):
            cylindre(f'panier{k}', (x, 0.45, vz0 + 0.17), 0.2, 0.26, mt['osier'], seg=10, r2=0.24)
            for q in range(5):
                a = q * 1.26 + k
                dx, dy = 0.1 * math.cos(a), 0.08 * math.sin(a)
                base = Vector((x + dx * 0.6, 0.45 + dy * 0.6, vz0 + 0.1))
                tete = base + Vector((dx * 2.2, dy * 2.0, 0.75 + 0.05 * (q % 2)))
                balayage(f'baguette{k}{q}', [base, base.lerp(tete, 0.5) + Vector((0, 0, 0.01)), tete],
                         [0.02, 0.04, 0.042, 0.04, 0.015], mt['pain'], seg=6, n=8)
        # plateau de croissants et tartes au premier plan
        biseau(boite('plateau', vx0 + 1.0, vx0 + 2.4, 0.08, 0.6, vz0 + 0.04, vz0 + 0.07, mt['laiton']), 0.008)
        for q in range(5):
            croissant(f'pcroiss{q}', (vx0 + 1.15 + q * 0.27, 0.22 + 0.16 * (q % 2), vz0 + 0.1), 0.17, mt['croissant'],
                      rot=(math.pi / 2 - 0.25, 0, R.uniform(-0.6, 0.6)), seg=6, n=13, nb_rouleaux=5)
        for q in range(3):
            x = vx1 - 1.35 + q * 0.33
            cylindre(f'tarte{q}', (x, 0.35, vz0 + 0.1), 0.13, 0.05, mt['pain'], seg=12)
            cylindre(f'tarte_f{q}', (x, 0.35, vz0 + 0.13), 0.11, 0.015, mt['tarte'], seg=12)
    # enseigne vedette en volume sur la corniche de la devanture : une forme par commerce, lisible de loin
    if VAR['geant']:
        avant = set(bpy.data.objects)
        embleme(VAR['embleme'], mt)
        bpy.context.view_layer.update()
        pivot = Vector((-0.42, 0.25, 3.75))                # agrandi et avancé : lisible à 15 m, au-dessus du store
        m = Matrix.Translation(pivot) @ Matrix.Scale(1.6, 4) @ Matrix.Translation(-pivot)
        for o in set(bpy.data.objects) - avant:
            o.matrix_world = m @ o.matrix_world
    # vitrine allumée : lumière chaude qui sort sur le trottoir (cuite dans la carte)
    if VAR['lumiere']:
        lampe = bpy.data.lights.new('vitrine_lum' + VAR['suffixe'], 'AREA')
        lampe.energy, lampe.size, lampe.color = VAR['lumiere'], 2.6, (1.0, 0.68, 0.38)
        o = bpy.data.objects.new('vitrine_lum' + VAR['suffixe'], lampe)
        bpy.context.scene.collection.objects.link(o)
        o.location = ((vx0 + vx1) / 2, -0.35, vz1 - 0.3)
        o.rotation_euler = (math.radians(-55), 0, 0)      # vers la rue et vers le sol



def produits(nom, mt, vx0, vx1, vz0, yb):
    """Vitrine propre au commerce (hors boulangerie) : de grosses formes simples qui se lisent à travers la vitre."""
    if nom == 'meule':
        fro = M('fromage' + VAR['suffixe'], '#f4c53c', var=0.0, ao=0.5, bord=0.35)
        bleu = M('bleu_fro', '#e9e4cf', var=0.0, ao=0.5, bord=0.3)
        for k, z in enumerate((1.5, 2.05)):
            for q, x in enumerate(np.linspace(vx0 + 0.4, vx1 - 0.4, 5)):
                for e in range(1 + (q + k) % 2):                         # piles de 1 ou 2 meules
                    cylindre(f'pmeule{k}{q}{e}', (x, yb - 0.2, z + 0.07 + e * 0.13), 0.17, 0.12,
                             fro if (q + k) % 3 else bleu, seg=14)
        for q, x in enumerate((vx0 + 0.55, vx0 + 1.6, vx1 - 0.7)):        # grosses meules au premier plan
            cylindre(f'gmeule{q}', (x, 0.4, vz0 + 0.14), 0.32, 0.2, fro, seg=18)
            cylindre(f'gmeule_h{q}', (x + 0.05, 0.38, vz0 + 0.32), 0.22, 0.16, fro if q != 1 else bleu, seg=16)
    elif nom == 'gateau':
        rose = M('rose_gat', '#f07aa0', var=0.0, ao=0.5, bord=0.3)
        creme = M('creme_gat', '#fff1e6', var=0.0, ao=0.5, bord=0.3)
        choco = M('choco', '#6b3a22', var=0.0, ao=0.5, bord=0.3)
        cerise = M('cerise', '#d1182e', var=0.0, ao=0.3, bord=0.5)
        for k, z in enumerate((1.5, 2.05)):
            for q, x in enumerate(np.linspace(vx0 + 0.4, vx1 - 0.4, 6)):
                c = (rose, choco, creme)[(q + k) % 3]
                cylindre(f'pgat{k}{q}', (x, yb - 0.2, z + 0.08), 0.13, 0.14, c, seg=12)
                cylindre(f'pgat_n{k}{q}', (x, yb - 0.2, z + 0.16), 0.135, 0.03, creme if c is not creme else rose, seg=12)
                boule(f'pgat_c{k}{q}', (x, yb - 0.2, z + 0.21), 0.035, cerise, u=6, v=4)
        for q, x in enumerate((vx0 + 0.7, vx1 - 0.8)):                   # présentoirs à étages au premier plan
            cylindre(f'pied{q}', (x, 0.4, vz0 + 0.25), 0.03, 0.5, mt['laiton'], seg=8)
            for e, (zz, r) in enumerate(((0.06, 0.32), (0.3, 0.24), (0.52, 0.16))):
                cylindre(f'plat{q}{e}', (x, 0.4, vz0 + zz), r, 0.02, mt['laiton'], seg=14)
                for a in range(4 if e < 2 else 1):
                    ang = a * math.pi / 2 + 0.4
                    d = (r - 0.09) if e < 2 else 0.0
                    cylindre(f'ptgat{q}{e}{a}', (x + d * math.cos(ang), 0.4 + d * math.sin(ang), vz0 + zz + 0.06),
                             0.07, 0.09, (rose, choco, creme, rose)[a], seg=10)
        boule('macaron_tas', (vx0 + 1.75, 0.35, vz0 + 0.12), 0.25, rose, sc=(1.4, 1.0, 0.45), u=12, v=6)
    elif nom == 'cagette':
        bois = M('cagette', '#d9b07a', var=0.0, ao=0.6, bord=0.3)
        fruits = [M('orange_f', '#f28a1c', var=0.0, ao=0.5, bord=0.4), M('pomme_f', '#d62b2b', var=0.0, ao=0.5, bord=0.4),
                  M('poire_f', '#9cc63a', var=0.0, ao=0.5, bord=0.4)]
        for k, z in enumerate((1.5, 2.05)):
            for q, x in enumerate(np.linspace(vx0 + 0.35, vx1 - 0.35, 8)):
                for e in range(2):
                    boule(f'pfr{k}{q}{e}', (x, yb - 0.12 - e * 0.16, z + 0.09 + 0.02 * e), 0.085,
                          fruits[(q // 3 + k) % 3], u=7, v=5)
        for q, x in enumerate(np.linspace(vx0 + 0.5, vx1 - 0.5, 3)):      # étal de cagettes inclinées
            boite(f'etal{q}', x - 0.42, x + 0.42, 0.1, 0.7, vz0 + 0.02, vz0 + 0.14, bois)
            for r_ in range(2):
                for c_ in range(4):
                    boule(f'etf{q}{r_}{c_}', (x - 0.3 + c_ * 0.2, 0.25 + r_ * 0.25, vz0 + 0.24 + 0.08 * r_), 0.1,
                          fruits[q % 3], u=8, v=5)


def embleme(nom, mt, c=(-0.42, -0.42, 4.0)):
    """Objet géant de 1 à 2 m posé en saillie au-dessus du store : on reconnaît le commerce sans lire."""
    x, y, z = c
    for dx in (-0.45, 0.45):                               # deux consoles en fer qui le tiennent au mur
        boite(f'emb_console{dx > 0}', x + dx - 0.03, x + dx + 0.03, y, 0.0, z - 0.12, z - 0.06, mt['fer'])
    if nom == 'croissant':
        croissant('croissant_geant', (x, y, z + 0.35), 1.5, mt['croissant'], rot=(math.radians(8), 0, 0))
    elif nom == 'baguette':
        # baguette géante en biais, grignes claires
        a, b = Vector((x - 1.15, y, z + 0.05)), Vector((x + 1.15, y, z + 0.75))
        ctrl = [a, a.lerp(b, 0.5) + Vector((0, -0.06, 0.06)), b]
        balayage('baguette_geante', ctrl, [0.05, 0.15, 0.17, 0.17, 0.17, 0.15, 0.05], mt['croissant'], seg=10, n=22)
        for q in range(5):
            t = 0.2 + q * 0.15
            pq = a.lerp(b, t) + Vector((0, -0.17, 0.035))
            o = boule(f'grigne{q}', tuple(pq), 0.13, M('grigne', '#f6d796', var=0.0, ao=0.3, bord=0.2), sc=(1.0, 0.25, 0.35), u=8, v=5,
                      rot=(0, math.radians(-17 - 35), 0))
    elif nom == 'meule':
        # meule de fromage debout face à la rue, une part entamée, trous sombres
        fro = M('fromage' + VAR['suffixe'], '#f4c53c', var=0.0, ao=0.5, bord=0.35)
        croute = M('croute' + VAR['suffixe'], '#d99a24', var=0.0, ao=0.5, bord=0.3)
        trou = M('trou' + VAR['suffixe'], '#9c6a12', var=0.0, ao=0.8, bord=0.0)
        r, ep = 0.68, 0.36
        bm = bmesh.new()
        n, a0, a1 = 28, math.radians(-50), math.radians(250)
        ctr_av, ctr_ar = bm.verts.new((x, y, z + r)), bm.verts.new((x, y + ep, z + r))
        av = [bm.verts.new((x + r * math.cos(a0 + (a1 - a0) * i / n), y, z + r + r * math.sin(a0 + (a1 - a0) * i / n)))
              for i in range(n + 1)]
        ar = [bm.verts.new((v.co.x, y + ep, v.co.z)) for v in av]
        for i in range(n):
            bm.faces.new((ctr_av, av[i + 1], av[i]))
            bm.faces.new((ctr_ar, ar[i], ar[i + 1]))
            bm.faces.new((av[i], av[i + 1], ar[i + 1], ar[i]))
        bm.faces.new((ctr_av, av[0], ar[0], ctr_ar))
        bm.faces.new((ctr_av, ctr_ar, ar[n], av[n]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)     # sinon la face avant regarde le mur : cuite noire
        o = obj('meule_geante', bm, fro)
        o.data.materials.append(croute)
        for f in o.data.polygons:
            if len(f.vertices) == 4 and abs(f.normal.y) < 0.5 and f.area < 0.2:
                f.material_index = 1
        for q, (u, v, rr) in enumerate(((-0.3, 0.25, 0.09), (0.15, 0.4, 0.07), (0.32, -0.05, 0.1), (-0.1, -0.3, 0.06),
                                         (-0.38, -0.12, 0.05), (0.05, 0.05, 0.05))):
            boule(f'trou{q}', (x + u, y - 0.01, z + r + v), rr, trou, sc=(1, 0.15, 1), u=8, v=5)
    elif nom == 'gateau':
        # pièce montée à trois étages, nappage qui coule, cerise
        creme = M('creme_gat', '#fff1e6', var=0.0, ao=0.5, bord=0.3)
        rose = M('rose_gat', '#f07aa0', var=0.0, ao=0.5, bord=0.3)
        cerise = M('cerise', '#d1182e', var=0.0, ao=0.3, bord=0.5)
        zc = z
        for e, (r, h) in enumerate(((0.62, 0.36), (0.46, 0.32), (0.3, 0.28))):
            cylindre(f'etage{e}', (x, y - 0.1, zc + h / 2), r, h, rose if e % 2 == 0 else creme, seg=20)
            cylindre(f'nappe{e}', (x, y - 0.1, zc + h - 0.03), r + 0.035, 0.08, creme if e % 2 == 0 else rose, seg=20)
            for q in range(7):
                a = math.radians(200 + q * 20)
                boule(f'goutte{e}{q}', (x + (r + 0.03) * math.cos(a), y - 0.1 + (r + 0.03) * math.sin(a),
                                        zc + h - 0.1 - 0.04 * (q % 2)), 0.05, creme if e % 2 == 0 else rose,
                      sc=(1, 1, 1.8), u=6, v=4)
            zc += h
        boule('cerise_geante', (x, y - 0.1, zc + 0.12), 0.14, cerise, u=10, v=7)
        balayage('queue_cerise', [(x, y - 0.1, zc + 0.24), (x + 0.06, y - 0.1, zc + 0.36), (x + 0.14, y - 0.1, zc + 0.42)],
                 [0.015, 0.015], mt['fer'], seg=5, n=6)
    elif nom == 'cagette':
        # cagette de bois débordant de fruits
        bois = M('cagette', '#d9b07a', var=0.0, ao=0.6, bord=0.3)
        for k_, zz in enumerate((0.0, 0.2)):
            boite(f'cag_av{k_}', x - 0.75, x + 0.75, y - 0.32, y - 0.27, z + zz, z + zz + 0.14, bois)
            boite(f'cag_ar{k_}', x - 0.75, x + 0.75, y + 0.27, y + 0.32, z + zz, z + zz + 0.14, bois)
        for sx in (-1, 1):
            boite(f'cag_cote{sx}', x + sx * 0.75 - 0.03, x + sx * 0.75 + 0.03, y - 0.32, y + 0.32, z, z + 0.36, bois)
        boite('cag_fond', x - 0.75, x + 0.75, y - 0.3, y + 0.3, z, z + 0.04, bois)
        fruits = [M('orange_f', '#f28a1c', var=0.0, ao=0.5, bord=0.4), M('pomme_f', '#d62b2b', var=0.0, ao=0.5, bord=0.4),
                  M('poire_f', '#9cc63a', var=0.0, ao=0.5, bord=0.4)]
        q = 0
        for row, yy in enumerate((-0.14, 0.14)):
            for col in range(5):
                xx = x - 0.56 + col * 0.28 + 0.07 * row
                boule(f'fruit{q}', (xx, y + yy, z + 0.33 + 0.06 * ((col + row) % 2)), 0.15, fruits[(col + 2 * row) % 3],
                      u=9, v=6)
                q += 1
        boule('fruit_haut', (x - 0.1, y, z + 0.55), 0.16, fruits[0], u=9, v=6)
        boule('fruit_haut2', (x + 0.22, y - 0.05, z + 0.53), 0.15, fruits[1], u=9, v=6)


def store(mt):
    """Store banne à festons : toile tendue qui fléchit entre les bras, lambrequin festonné et plissé, rayures."""
    x0, x1 = VITRINE[0] - 0.08, VITRINE[1] + 0.08
    zh, zb, prof = 2.82, 2.36, 1.25
    nbras = 4
    toile = M('toile' + VAR['suffixe'], VAR['toile'][0], var=0.0, ao=0.45, bord=0.0, motif=m_rayures(*VAR['toile'], 0.25))

    def f(u, v):
        x = x0 + (x1 - x0) * u
        y = -0.24 - prof * v
        z = zh + (zb - zh) * v
        # fléchit entre les bras, ondule doucement (plis de toile)
        creux = abs(math.sin(math.pi * u * (nbras - 1)))
        z -= 0.05 * creux * math.sin(math.pi * v) + 0.01 * math.sin(u * 60) * v
        return (x, y, z)
    surface('store_toile', 72, 6, f, toile)

    def g(u, v):
        x = x0 + (x1 - x0) * u
        t = (x - x0) / 0.25
        feston = 0.08 * abs(math.sin(math.pi * t)) ** 0.7
        h = 0.26 + feston
        y = -0.24 - prof - 0.015 * math.sin(math.pi * 2 * t) - 0.008
        z = zb - 0.05 * abs(math.sin(math.pi * u * (nbras - 1))) * 0 - h * v
        return (x, y, z)
    surface('store_lambrequin', 144, 2, g, toile)
    biseau(balayage('store_barre', [(x0 - 0.04, -0.24 - prof, zb), (x1 + 0.04, -0.24 - prof, zb)], 0.025, mt['fer'],
                    seg=8, n=2), 0.005)
    for k in range(nbras):
        x = x0 + (x1 - x0) * k / (nbras - 1)
        balayage(f'store_bras{k}', [(x, -0.22, 2.45), (x, -0.24 - prof * 0.5, zb + 0.15), (x, -0.24 - prof, zb)],
                 0.016, mt['fer'], seg=6, n=10)
    balayage('store_coffre', [(x0 - 0.05, -0.16, zh + 0.02), (x1 + 0.05, -0.16, zh + 0.02)], 0.08, mt['devanture'],
             seg=10, n=2)


def corniche_toit(mt):
    p = mt['pierre']
    for z in (3.86, 6.86):
        moulure(f'bandeau{z}', [(0.0, z), (-0.07, z), (-0.09, z + 0.03), (-0.09, z + 0.1), (-0.12, z + 0.13),
                                (-0.12, z + 0.17), (0.0, z + 0.17)], -4.02, 4.02, p)
    zc = 9.62
    prof = [(0.0, zc), (-0.05, zc), (-0.07, zc + 0.04), (-0.07, zc + 0.12), (-0.1, zc + 0.15), (-0.16, zc + 0.2),
            (-0.22, zc + 0.27), (-0.28, zc + 0.36), (-0.36, zc + 0.42), (-0.4, zc + 0.46), (-0.4, zc + 0.56),
            (-0.43, zc + 0.58), (-0.43, zc + 0.64), (0.2, zc + 0.64)]
    moulure('corniche', prof, -4.15, 4.15, p)
    for k in range(48):
        x = -3.98 + k * 0.17
        boite(f'denticule{k}', x, x + 0.09, -0.12, -0.05, zc + 0.12, zc + 0.2, p)
    # toit à la Mansart : brisis raide en gradins de tuiles écailles, terrasson, souches
    z0, z1, y0 = zc + 0.64, 12.45, 0.12
    pente = math.radians(64)
    dz = 0.21
    nr = int((z1 - z0) / dz)
    tu = M('tuile_z', '#c96f45', var=0.0, ao=0.55, bord=0.25, motif=lambda nb, v: m_tuiles_z(nb, v, z0, dz))
    for r in range(nr):
        za, zb_ = z0 + r * dz, z0 + (r + 1) * dz
        ya, yb = y0 + (za - z0) / math.tan(pente), y0 + (zb_ - z0) / math.tan(pente)
        xs = np.linspace(-4.0, 4.0, 5)
        for s in range(4):
            j = R.uniform(-0.012, 0.012)
            bm = bmesh.new()
            ep = 0.03
            a = bm.verts.new((xs[s], ya - ep, za - 0.01 + j))
            b = bm.verts.new((xs[s + 1], ya - ep, za - 0.01 - j))
            c = bm.verts.new((xs[s + 1], yb, zb_ + 0.005))
            d = bm.verts.new((xs[s], yb, zb_ + 0.005))
            a2 = bm.verts.new((xs[s], ya + 0.01, za - 0.03 + j))
            b2 = bm.verts.new((xs[s + 1], ya + 0.01, za - 0.03 - j))
            bm.faces.new((a, b, c, d))
            bm.faces.new((a2, b2, b, a))
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            for fc in bm.faces:
                if fc.normal.y > 0.3:
                    fc.normal_flip()
            obj(f'tuiles{r}_{s}', bm, tu)
    yt = y0 + (z1 - z0) / math.tan(pente)
    # terrasson presque plat (vu de la caméra TV) et faîtage
    bm = bmesh.new()
    a, b = bm.verts.new((-4.0, yt, z1 + 0.005)), bm.verts.new((4.0, yt, z1 + 0.005))
    c, d = bm.verts.new((4.0, yt + 3.0, z1 + 0.6)), bm.verts.new((-4.0, yt + 3.0, z1 + 0.6))
    bm.faces.new((a, b, c, d))
    obj('terrasson', bm, tu)
    balayage('faitage', [(-4.02, yt + 0.02, z1 + 0.03), (4.02, yt + 0.02, z1 + 0.03)], (0.07, 0.05), mt['zinc'], seg=8,
             n=2)
    # pignons (murs mitoyens qui dépassent du toit)
    for sx in (-1, 1):
        bm = bmesh.new()
        x = 4.0 * sx
        pts = [(0.0, zc + 0.64), (yt + 3.0, zc + 0.64), (yt + 3.0, z1 + 0.75), (yt, z1 + 0.15), (y0 - 0.05, z0)]
        a = [bm.verts.new((x, y, z)) for y, z in pts]
        b = [bm.verts.new((x + 0.3 * sx, y, z)) for y, z in pts]
        bm.faces.new(a)
        bm.faces.new(list(reversed(b)))
        for k in range(len(pts)):
            bm.faces.new((a[k], a[(k + 1) % len(pts)], b[(k + 1) % len(pts)], b[k]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        biseau(obj(f'pignon{sx}', bm, mt['enduit']), 0.02)
        biseau(boite(f'chaperon{sx}', x - 0.04 + (0.15 if sx > 0 else -0.11) * 1, x + 0.04 + (0.19 if sx > 0 else -0.07),
                     -0.06, yt + 3.0, z0 - 0.04, z0 + 0.04, mt['pierre']), 0.01)
    # lucarne (fenêtre de toit) au centre-gauche
    lucarne(mt, -1.3, z0, y0, pente, tu)
    # cheminée en briques
    cx, cy = 2.6, yt + 0.9
    biseau(boite('chem', cx - 0.4, cx + 0.4, cy - 0.28, cy + 0.28, z1 - 0.2, 13.75, mt['brique']), 0.012)
    biseau(boite('chem_cap', cx - 0.46, cx + 0.46, cy - 0.34, cy + 0.34, 13.75, 13.85, mt['pierre']), 0.012, 2)
    for k, dx in enumerate((-0.18, 0.18)):
        cylindre(f'chem_pot{k}', (cx + dx, cy, 14.0 + 0.04 * k), 0.09, 0.3 + 0.08 * k, mt['terre'], seg=10, r2=0.07)
        cylindre(f'chem_potr{k}', (cx + dx, cy, 14.17 + 0.08 * k), 0.085, 0.04, mt['terre'], seg=10)
    # gouttière et descente d'eau pluviale (avec coude et colliers)
    balayage('gouttiere', [(-4.1, -0.36, zc + 0.69), (4.1, -0.36, zc + 0.69)], 0.075, mt['zinc'], seg=8, n=2)
    xd = 3.72
    pts = [(xd, -0.36, zc + 0.66), (xd, -0.36, zc + 0.3), (xd, -0.12, zc - 0.05), (xd, -0.1, zc - 0.4), (xd, -0.1, 0.5),
           (xd, -0.12, 0.2), (xd, -0.22, 0.06)]
    balayage('descente', pts, 0.05, mt['zinc'], seg=8, n=30)
    for z in (1.6, 3.4, 5.2, 7.0, 8.8):
        cylindre(f'collier{z}', (xd, -0.1, z), 0.062, 0.05, mt['zinc'], seg=8)
        boite(f'collier_p{z}', xd - 0.015, xd + 0.015, -0.06, 0.0, z - 0.02, z + 0.02, mt['zinc'])


def m_tuiles_z(nb, v, z0, dz):
    x, y, z = nb.xyz(v)
    v2 = nb.n('ShaderNodeCombineXYZ', {'X': x, 'Y': y, 'Z': nb.m('MULTIPLY', nb.m('SUBTRACT', z, z0), 0.24 / dz)}).outputs[0]
    return m_tuiles(nb, v2)


def lucarne(mt, cx, z0, y0, pente, tu):
    w, zb, zt = 1.1, z0 + 0.25, z0 + 1.75
    yb = y0 + (zb - z0) / math.tan(pente)
    y_av = yb - 0.1
    # joues et façade de la lucarne
    for sx in (-1, 1):
        x = cx + sx * w / 2
        bm = bmesh.new()
        pts = [(y_av, zb), (y_av, zt), (y0 + (zt + 0.5 - z0) / math.tan(pente) + 0.4, zt + 0.5),
               (y0 + (zb - z0) / math.tan(pente) + 0.1, zb)]
        a = [bm.verts.new((x, y, z)) for y, z in pts]
        b = [bm.verts.new((x + 0.12 * sx, y, z)) for y, z in pts]
        bm.faces.new(a)
        bm.faces.new(list(reversed(b)))
        for k in range(4):
            bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        biseau(obj(f'luc_joue{sx}', bm, mt['enduit']), 0.015)
    cadre('luc_cadre', cx - w / 2 + 0.12, cx + w / 2 - 0.12, zb + 0.05, zt - 0.05, 0.12, y_av - 0.05, y_av + 0.02,
          mt['pierre'], bev=0.01)
    cadre('luc_dorm', cx - w / 2 + 0.18, cx + w / 2 - 0.18, zb + 0.1, zt - 0.1, 0.05, y_av + 0.05, y_av + 0.1, mt['menuiserie'])
    boite('luc_meneau', cx - 0.03, cx + 0.03, y_av + 0.04, y_av + 0.1, zb + 0.1, zt - 0.1, mt['menuiserie'])
    boite('luc_pb', cx - w / 2 + 0.18, cx + w / 2 - 0.18, y_av + 0.06, y_av + 0.09, (zb + zt) / 2 - 0.015,
          (zb + zt) / 2 + 0.015, mt['menuiserie'])
    boite('luc_vitre', cx - w / 2 + 0.1, cx + w / 2 - 0.1, y_av + 0.1, y_av + 0.11, zb, zt, mt['verre'])
    # fronton triangulaire en pierre
    bm = bmesh.new()
    pts = [(cx - w / 2 - 0.1, zt + 0.08), (cx + w / 2 + 0.1, zt + 0.08), (cx, zt + 0.62)]
    a = [bm.verts.new((x, y_av - 0.08, z)) for x, z in pts]
    b = [bm.verts.new((x, y_av + 0.9, z)) for x, z in pts]
    bm.faces.new(a)
    for k in range(3):
        bm.faces.new((a[k], b[k], b[(k + 1) % 3], a[(k + 1) % 3]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    biseau(obj('luc_fronton', bm, mt['pierre']), 0.015, 2)
    biseau(boite('luc_appui', cx - w / 2 - 0.08, cx + w / 2 + 0.08, y_av - 0.1, y_av + 0.2, zb - 0.06, zb + 0.02,
                 mt['pierre']), 0.012)


def trottoir(mt):
    pave = M('pave', '#8f8a86', var=0.06, vs=1.5, ao=0.6, bord=0.15, motif=m_pave)
    bordure = M('bordure', '#c9c2b6', var=0.08, ao=0.5, bord=0.3)
    court = M('court', '#4f9e8a', var=0.06, vs=0.8, ao=0.6, bord=0.0)
    ligne = M('ligne', '#f4f1ea', var=0.05, ao=0.4, bord=0.0)
    orange = M('sol_orange', '#f2612d', var=0.06, vs=0.8, ao=0.6, bord=0.0)
    b = boite('trottoir', -6.5, 6.5, -2.4, 0.3, -0.2, 0.0, pave, p='sol')
    biseau(boite('bordure', -6.5, 6.5, -2.55, -2.3, -0.2, 0.005, bordure, p='sol'), 0.02, 2)
    boite('chaussee', -7.5, 7.5, -11.0, -2.5, -0.3, -0.14, court, p='sol')
    boite('sol_or', -7.5, 7.5, -11.0, -5.6, -0.3, -0.137, orange, p='sol')
    boite('ligne1', -7.5, 7.5, -3.15, -3.05, -0.3, -0.135, ligne, p='sol')
    boite('ligne2', -7.5, 7.5, -5.65, -5.55, -0.3, -0.134, ligne, p='sol')


def ardoise(mt):
    """Chevalet d'ardoise sur le trottoir, menu à la craie."""
    x, y = -3.05, -1.3

    def poser(o, s):
        figer(o)
        o.data.transform(Matrix.Translation((x, y + 0.2 * s, 0)) @ Matrix.Rotation(math.radians(12 * s), 4, 'X'))
    for s in (-1, 1):
        o = boite(f'ard_pan{s}', -0.3, 0.3, -0.02, 0.02, 0.0, 0.95, mt['etagere'])
        biseau(o, 0.008)
        poser(o, s)
    poser(boite('ard_noir', -0.25, 0.25, -0.035, -0.02, 0.14, 0.88, mt['ardoise']), -1)
    for k, (t, sz, z) in enumerate((('Croissant', 0.085, 0.78), ('1,10 €', 0.08, 0.67), ('Baguette', 0.085, 0.5),
                                    ('0,95 €', 0.08, 0.39))):
        o = texte3d(f'craie{k}', t, (0, -0.037, z), sz, mt['craie'], ext=0.0, bev=0.0,
                    police='DejaVuSerif.ttf' if k % 2 == 0 else 'DejaVuSans-Bold.ttf')
        poser(o, -1)


def accessoires(mt):
    # plaque de rue émaillée
    biseau(boite('plaque_rue', 3.05, 3.75, -0.03, 0.0, 3.15, 3.42, mt['plaque']), 0.012, 2)
    cadre('plaque_cad', 3.1, 3.7, 3.2, 3.37, 0.012, -0.034, -0.028, mt['blanc'])
    # lanterne murale au-dessus de la porte
    lx, lz = 3.35, 2.65
    balayage('lant_bras', [(lx, 0.0, lz + 0.35), (lx, -0.2, lz + 0.42), (lx, -0.34, lz + 0.36), (lx, -0.34, lz + 0.25)],
             0.014, mt['fer'], seg=6, n=12)
    cylindre('lant_toit', (lx, -0.34, lz + 0.2), 0.12, 0.1, mt['fer'], seg=8, r2=0.03)
    cylindre('lant_verre', (lx, -0.34, lz + 0.03), 0.075, 0.24, mt['lampe'], seg=8, r2=0.1)
    cylindre('lant_pied', (lx, -0.34, lz - 0.12), 0.06, 0.06, mt['fer'], seg=8, r2=0.075)


def facade(avec_trottoir=True, avec_ardoise=True):
    mt = mats_facade()
    trous = [VITRINE, PORTE] + [f[:4] for f in FENETRES]
    mur_perce('mur', -4.0, 4.0, 0.0, 9.62, trous, MUR_EP, mt['enduit'])
    for i, (x0, x1, z0, z1, kw) in enumerate(FENETRES):
        fenetre(i, x0, x1, z0, z1, mt, **kw)
    devanture(mt)
    store(mt)
    corniche_toit(mt)
    if avec_ardoise:
        ardoise(mt)
    accessoires(mt)
    if avec_trottoir:
        trottoir(mt)
    return mt


# ================================================================ distributeur de soda (couvert de jeu)
# Emprise du bloc « tour » de maps/quartier.json : 0,86 x 1,34 m au sol, 2,13 m de haut. Vitrée des deux côtés longs
# comme en jeu ; ici la largeur 1,34 m est le long de x local, la face avant regarde -y local.

EQUIPES = dict(orange=dict(corps='#ff5c14', accent='#ffd23a', fonce='#b8401c'),
               bleu=dict(corps='#2e86de', accent='#4fd6b0', fonce='#1c5a9e'))
CANETTES = ['#e8443a', '#f4c430', '#2e86de', '#3fae5a']


def m_canette(coul):
    def f(nb, v):
        x, y, z = nb.xyz(nb.tc('Generated'))
        c = nb.mix(nb.m('MULTIPLY', nb.m('GREATER_THAN', z, 0.38), nb.m('LESS_THAN', z, 0.55)), coul, '#fbf6ea')
        c = nb.mix(nb.m('GREATER_THAN', z, 0.9), c, '#c9d0d6')
        return nb.mix(nb.m('LESS_THAN', z, 0.06), c, '#aab2b9')
    return f


def distributeur(equipe='orange', W=1.34, D=0.86, H=2.13, deux_faces=True):
    """Distributeur arrondi : caisson booléen (vitrine creusée, baie de livraison, bosses), biseauté et adouci,
    canettes sur étagères, monnayeur, boutons, écran, caisson lumineux SODA, autocollants."""
    eq = EQUIPES[equipe]
    P = 'distributeur'
    corps = M('carrosserie_' + equipe, eq['corps'], var=0.03, vs=4.0, ao=0.55, bord=0.38, eclat='#9aa3ab', sale=0.45,
              motif=m_carrosserie(eq['corps'], eq['fonce']), coords='obj')
    accent = M('accent_' + equipe, eq['accent'], var=0.03, ao=0.5, bord=0.4, eclat='#9aa3ab')
    noir = M('plastique', '#2b2f36', var=0.05, ao=0.5, bord=0.35)
    chrome = M('chrome', '#c9d3db', var=0.08, vs=6.0, ao=0.45, bord=0.7, motif=m_grad('#7f8a94', '#eef3f7'))
    fond = M('fond_vitrine', '#f3e6c8', var=0.0, ao=0.6, bord=0.0, emit=1.1, ecol='#ffeccc',
             motif=m_grad('#e2c89c', '#fff6e0'))
    lum = M('caisson_soda', '#fff6e2', var=0.0, ao=0.0, bord=0.0, emit=3.0, ecol='#fff0d0')
    lcd = M('lcd', '#7dffcf', var=0.0, ao=0.0, bord=0.0, emit=2.5)
    reflet = M('reflet', '#ffffff', var=0.0, ao=0.0, bord=0.0, emit=0.6, ecol='#ffffff')
    fumé = M('fume', '#2a3038', var=0.04, ao=0.4, bord=0.45)
    objs = []

    def o_(o):
        o['piece'] = P
        objs.append(o)
        return o

    yf = -D / 2
    faces = (1, -1) if deux_faces else (1,)
    # caisson
    body = o_(boite('dist_corps', -W / 2, W / 2, -D / 2, D / 2, 0.07, H - 0.07, corps, p=P))
    coupes = []
    for s in faces:
        for (x0, x1, z0, z1, pr) in ((-0.6, 0.2, 0.66, 1.74, 0.3), (-0.5, 0.12, 0.2, 0.46, 0.15)):
            c = boite('coupe', x0, x1, -D / 2 - 0.1, -D / 2 + pr, z0, z1, None, p=P)
            if s < 0:
                c.data.transform(Matrix.Rotation(math.pi, 4, 'Z'))
            coupes.append(c)
    # deux bosses (sphères qui enfoncent la tôle d'un centimètre)
    for (c, r) in (((W / 2 + 0.5 - 0.012, 0.12, 0.85), 0.5), ((-0.3, -D / 2 - 0.35 + 0.009, 1.98 - 0.08), 0.35),
                   ((-W / 2 - 0.4 + 0.01, -0.2, 0.42), 0.4)):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=4, radius=r)
        sp = obj('bosse', bm, None, p=P)
        sp.location = c
        coupes.append(sp)
    for c in coupes:
        md = modif(body, 'BOOLEAN', operation='DIFFERENCE', object=c, solver='EXACT')
    biseau(body, 0.045, 3, 40)
    figer(body)
    for c in coupes:
        bpy.data.objects.remove(c)
    try:
        body.data.shade_smooth()
        body.data.set_sharp_from_angle(angle=math.radians(40))
    except Exception as e:
        print('lissage', e)
    # chapeau arrondi qui déborde, socle en retrait, pieds
    o_(biseau(boite('dist_chapeau', -W / 2 - 0.02, W / 2 + 0.02, -D / 2 - 0.02, D / 2 + 0.02, H - 0.09, H, accent, p=P),
              0.04, 3))
    o_(biseau(boite('dist_socle', -W / 2 + 0.03, W / 2 - 0.03, -D / 2 + 0.03, D / 2 - 0.03, 0.0, 0.08, noir, p=P),
              0.015))
    for sx in (-1, 1):
        for sy in (-1, 1):
            o_(cylindre('dist_pied', (sx * (W / 2 - 0.1), sy * (D / 2 - 0.1), 0.02), 0.04, 0.04, chrome, seg=8, p=P))
    canettes_faites = 0
    for s in faces:
        av = []
        # fond lumineux de la vitrine et étagères
        av.append(boite('dist_fond', -0.6, 0.2, yf + 0.29, yf + 0.3, 0.66, 1.74, fond, p=P))
        for k, z in enumerate((0.66, 0.92, 1.18, 1.44)):
            av.append(biseau(boite('dist_etag', -0.6, 0.2, yf + 0.02, yf + 0.3, z, z + 0.018, chrome, p=P), 0.004))
            av.append(boite('dist_prix', -0.6, 0.2, yf + 0.012, yf + 0.02, z - 0.02, z + 0.018, noir, p=P))
            for q in range(4):
                coul = CANETTES[(k * 3 + q * 2 + (0 if s > 0 else 1)) % len(CANETTES)]
                mc = M('canette' + coul, coul, var=0.0, ao=0.45, bord=0.5, motif=m_canette(coul))
                x = -0.5 + q * 0.2 + (0.02 if k % 2 else 0)
                av.append(cylindre('canette', (x, yf + 0.14, z + 0.018 + 0.095), 0.06, 0.19, mc, seg=12, p=P))
                av.append(cylindre('canette_col', (x, yf + 0.14, z + 0.018 + 0.198), 0.06, 0.016, chrome, seg=12,
                                   r2=0.045, p=P))            # col rétréci et dessus métal
                canettes_faites += 1
        av.append(cadre('dist_joint', -0.6, 0.2, 0.66, 1.74, 0.035, yf - 0.018, yf + 0.004, noir, p=P))
        # caisson lumineux SODA
        av.append(biseau(boite('dist_caisson', -0.64, 0.62, yf - 0.05, yf + 0.03, 1.8, 2.02, accent, p=P), 0.03, 3))
        av.append(biseau(boite('dist_caisson_l', -0.6, 0.58, yf - 0.06, yf - 0.04, 1.83, 1.99, lum, p=P), 0.008))
        av.append(texte3d('dist_soda', 'SODA', (-0.01, yf - 0.065, 1.905), 0.17, M('lettre_' + equipe, eq['fonce'],
                                                                                         var=0.0, ao=0.3, bord=0.5),
                          ext=0.012, bev=0.004, police='DejaVuSans-Bold.ttf', esp=1.15, p=P))
        # panneau de commande
        av.append(biseau(boite('dist_panneau', 0.27, 0.6, yf - 0.025, yf + 0.01, 0.7, 1.74, noir, p=P), 0.015, 2))
        av.append(biseau(boite('dist_lcd_c', 0.31, 0.56, yf - 0.035, yf - 0.02, 1.54, 1.67, chrome, p=P), 0.006))
        av.append(boite('dist_lcd', 0.33, 0.54, yf - 0.04, yf - 0.03, 1.56, 1.65, lcd, p=P))
        av.append(texte3d('dist_prix_t', '1,50', (0.435, yf - 0.041, 1.605), 0.055, noir, ext=0.0, bev=0.0,
                          police='DejaVuSansMono-Bold.ttf', p=P))
        for r in range(4):
            for c in range(2):
                coul = CANETTES[(r * 2 + c) % len(CANETTES)]
                mb = M('bouton' + coul, coul, var=0.0, ao=0.2, bord=0.5, emit=0.8)
                av.append(cylindre('dist_bouton', (0.375 + c * 0.13, yf - 0.035, 1.43 - r * 0.075), 0.026, 0.03, mb,
                                   seg=10, axe='y', p=P))
        av.append(biseau(boite('dist_fente_p', 0.37, 0.52, yf - 0.04, yf - 0.02, 1.0, 1.13, chrome, p=P), 0.012, 2))
        av.append(boite('dist_fente', 0.437, 0.453, yf - 0.045, yf - 0.035, 1.03, 1.1, noir, p=P))
        av.append(cylindre('dist_retour', (0.445, yf - 0.035, 0.94), 0.022, 0.03, chrome, seg=10, axe='y', p=P))
        av.append(biseau(boite('dist_billet', 0.35, 0.54, yf - 0.04, yf - 0.02, 0.76, 0.86, fumé, p=P), 0.008))
        av.append(boite('dist_led', 0.36, 0.53, yf - 0.045, yf - 0.035, 0.835, 0.845, lcd, p=P))
        # trappe de livraison (volet fumé incliné) et mention POUSSER
        bm = bmesh.new()
        vs = [bm.verts.new(p_) for p_ in ((-0.49, yf + 0.04, 0.22), (0.11, yf + 0.04, 0.22), (0.11, yf + 0.1, 0.45),
                                          (-0.49, yf + 0.1, 0.45))]
        bm.faces.new(vs)
        av.append(obj('dist_volet', bm, fumé, p=P))
        av.append(boite('dist_volet_b', -0.49, 0.11, yf + 0.02, yf + 0.11, 0.2, 0.225, chrome, p=P))
        for o in av:
            figer(o)
            if s < 0:
                o.data.transform(Matrix.Rotation(math.pi, 4, 'Z'))
            o_(o)
    # flanc : empreinte de patte (autocollant)
    pat = M('autocollant_blanc', '#fbf6ea', var=0.02, ao=0.2, bord=0.0)
    for (dy, dz, r) in ((0.0, 0.0, 0.07), (-0.08, 0.09, 0.03), (-0.03, 0.12, 0.03), (0.03, 0.12, 0.03), (0.08, 0.09, 0.03)):
        o_(cylindre('dist_patte', (W / 2 + 0.002, -0.05 + dy, 1.55 + dz), r, 0.004, pat, seg=12, axe='x', p=P))
    return objs, canettes_faites


# ================================================================ les voisins
# Membres balayés (sections elliptiques, plis et bourrelets de tissu), têtes sculptées par déformation d'une sphère,
# mains en moufle. Repère local : pieds à l'origine, le personnage regarde -y.

def m_rayures_z(c1, c2, z0, larg):
    def f(nb, v):
        z = nb.xyz(v)['Z']
        b = nb.m('MULTIPLY', nb.m('GREATER_THAN', z, z0), nb.m('LESS_THAN', nb.m('FRACT', nb.m('DIVIDE', nb.m(
            'SUBTRACT', z, z0), larg)), 0.5))
        b = nb.m('MULTIPLY', b, nb.m('LESS_THAN', z, z0 + larg * 4))
        return nb.mix(b, c1, c2)
    return f


def tissu(nom, coul, motif=None, bord=0.12):
    return M(nom, coul, var=0.07, vs=25.0, ao=0.7, bord=bord, motif=motif)


def peau(nom, coul):
    return M(nom, coul, var=0.04, vs=12.0, ao=0.55, bord=0.1)


def tete(nom, P, mat_peau, rayon, sc, joues=0.0, machoire=0.15, u=18, v=12):
    """Sphère sculptée : crâne plus large derrière, mâchoire qui se resserre, menton, joues."""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    for vt in bm.verts:
        x, y, z = vt.co
        if z < 0:
            k = 1 - machoire * (-z) ** 1.5
            x *= k
            y *= 1 - machoire * 0.4 * (-z) ** 1.5
            if y < 0:
                y -= 0.06 * max(0, -z - 0.5) * 2         # menton
        if y < 0 and -0.6 < z < 0.1:
            x *= 1 + joues * max(0, 1 - abs(z + 0.25) * 3)
            y *= 1 + joues * 0.3 * max(0, 1 - abs(z + 0.25) * 3)
        if y > 0 and z > -0.2:
            y *= 1.08
        vt.co = Vector((x * sc[0] * rayon, y * sc[1] * rayon, z * sc[2] * rayon))
    return obj(nom, bm, mat_peau, lisse=True, p=P)


def placer(objs, mat):
    for o in objs:
        figer(o)
        o.data.transform(mat)


def surface_y(o, x, z):
    """y de la face avant d'un objet (lancer de rayon depuis l'avant)."""
    ok, loc, n, i = o.ray_cast(Vector((x, -2.0, z)), Vector((0, 1, 0)))
    return loc.y if ok else None


def moufle(nom, P, m, poignet, dirv, cote, larg=0.045, long=0.1, pouce=True, index=False, ep=0.022, poing=False):
    """Main en moufle : paume aplatie, pouce séparé, index tendu en option (main qui pointe)."""
    d = Vector(dirv).normalized()
    c = Vector(cote).normalized()
    w = Vector(poignet)
    objs = []
    if poing:
        objs.append(boule(nom + '_poing', w + d * 0.055, 0.045, m, sc=(1.0, 1.0, 1.0), u=10, v=7, p=P))
    else:
        objs.append(balayage(nom + '_paume', [w - d * 0.01, w + d * long * 0.5, w + d * long],
                             [(larg * 0.7, ep), (larg, ep * 1.1), (larg * 0.95, ep), (larg * 0.5, ep * 0.8)], m, seg=8,
                             n=7, p=P, ref=c))
    if index:
        b = w + d * 0.07
        objs.append(balayage(nom + '_index', [b, b + d * 0.05, b + d * 0.09], [0.014, 0.013, 0.011], m, seg=6, n=5, p=P))
    if pouce:
        b = w + d * 0.03 + c * larg * 0.7
        haut = d.cross(c).normalized()
        objs.append(balayage(nom + '_pouce', [b, b + c * 0.025 + d * 0.025 + haut * 0.0, b + c * 0.03 + d * 0.055],
                             [0.017, 0.015, 0.011], m, seg=6, n=5, p=P))
    return objs


def papy():
    """Grand-père grand et sec : casquette plate, moustache en guidon, gilet, canne ; il pointe le terrain et crie."""
    P = 'papy'
    pe = peau('peau_papy', '#efbf9c')
    nez = peau('nez_papy', '#e99a80')
    pant = tissu('pantalon_papy', '#6b6455')
    gilet = tissu('gilet_papy', '#c98b2e', bord=0.18)
    chem = tissu('chemise_papy', '#a9c8e0')
    cuir = M('cuir', '#5a3424', var=0.06, ao=0.5, bord=0.45)
    tweed = tissu('tweed', '#7b6a58', motif=lambda nb, v: nb.mix(nb.lisse(nb.bruit(v, 180.0, 2.0), 0.4, 0.6),
                                                                 '#6f5f4e', '#9a8a72'))
    blanc = M('poils_blancs', '#f2efe8', var=0.06, vs=30.0, ao=0.6, bord=0.2)
    oeil = M('oeil', '#fbfaf6', var=0.0, ao=0.3, bord=0.0)
    pup = M('pupille', '#2a2420', var=0.0, ao=0.0, bord=0.0)
    bouche = M('bouche', '#4a1618', var=0.0, ao=0.2, bord=0.0)
    langue = M('langue', '#d0565a', var=0.0, ao=0.3, bord=0.0)
    bois = M('canne', '#7a4a28', var=0.05, ao=0.4, bord=0.4, motif=m_bois('#8a5530', '#5e3518', 30.0, 'Z'))
    O = []
    # jambes de pantalon : pli au genou, tire-bouchon sur la chaussure
    for sx, genou, cheville in ((1, (0.1, 0.0, 0.52), (0.1, 0.04, 0.1)), (-1, (-0.12, -0.08, 0.52), (-0.13, -0.05, 0.1))):
        def pl(t, a, sx=sx):
            f = 1 + 0.05 * math.sin(3 * a + sx) * (0.4 + t)
            if t > 0.78:
                f += 0.07 * math.sin(10 * t * 6.28 / 4 + a * 2)
            if 0.45 < t < 0.6:
                f += 0.05 * math.cos(a * 2)
            return f
        O.append(balayage(f'papy_jambe{sx}', [(0.09 * sx, 0.02, 0.98), (0.095 * sx, 0.0, 0.75), genou, cheville],
                          [0.1, 0.085, 0.072, 0.066, 0.062, 0.074], pant, seg=10, n=16, p=P, plis=pl))
        O.append(balayage(f'papy_chaussure{sx}', [(cheville[0], cheville[1] + 0.06, 0.06),
                                                  (cheville[0], cheville[1] - 0.04, 0.065),
                                                  (cheville[0] + 0.01 * sx, cheville[1] - 0.17, 0.045)],
                          [(0.045, 0.045), (0.055, 0.055), (0.052, 0.042), (0.03, 0.025)], cuir, seg=10, n=9, p=P,
                          ref=(1, 0, 0)))
    for o in O[-1:] + O[1:2]:
        pass
    for o in O:
        if 'chaussure' in o.name:
            for vt in o.data.vertices:
                vt.co.z = max(vt.co.z, 0.0)
    O.append(balayage('papy_bassin', [(0, 0.02, 0.86), (0, 0.02, 1.06)], [(0.15, 0.11), (0.15, 0.11)], pant, seg=12,
                      n=3, p=P, ref=(1, 0, 0)))
    # buste penché en avant, gilet boutonné, bas du gilet évasé
    dos = [(0, 0.02, 0.9), (0, 0.0, 1.1), (0, -0.03, 1.32), (0, -0.045, 1.47), (0, -0.05, 1.55)]

    def plg(t, a):
        return 1 + 0.025 * math.sin(6 * a + 10 * t) * (1 - t) + (0.04 if t < 0.08 else 0)
    torse = balayage('papy_torse', dos, [(0.165, 0.125), (0.155, 0.12), (0.17, 0.125), (0.185, 0.115), (0.1, 0.08)],
                     gilet, seg=14, n=14, p=P, ref=(1, 0, 0), plis=plg)
    O.append(torse)
    O.append(balayage('papy_cou', [(0, -0.04, 1.5), (0, -0.06, 1.66)], 0.048, pe, seg=10, n=3, p=P))
    for sx in (-1, 1):
        O.append(boule(f'papy_col{sx}', (0.035 * sx, -0.115, 1.555), 0.04, chem, sc=(0.9, 0.5, 0.75), u=8, v=6, p=P,
                       rot=(0.3, 0, 0.5 * sx)))
    bpy.context.view_layer.update()
    for k, z in enumerate((1.0, 1.12, 1.24, 1.36)):
        y = surface_y(torse, 0.0, z)
        if y is not None:
            O.append(cylindre(f'papy_bouton{k}', (0.0, y - 0.004, z), 0.012, 0.01, cuir, seg=8, axe='y', p=P))
    # bras droit (côté -x) tendu, il pointe le terrain ; bras gauche appuyé sur la canne
    epd, coud, poi = Vector((-0.17, -0.05, 1.46)), Vector((-0.31, -0.2, 1.44)), Vector((-0.42, -0.42, 1.5))
    epg, coug, pog = Vector((0.17, -0.04, 1.45)), Vector((0.25, -0.08, 1.19)), Vector((0.25, -0.21, 1.0))
    for nom, ep, co, po in (('d', epd, coud, poi), ('g', epg, coug, pog)):
        def plb(t, a):
            f = 1.0
            if 0.4 < t < 0.65:
                f += 0.07 * math.sin(a * 3 + t * 20)
            if t > 0.85:
                f += 0.08
            return f
        O.append(balayage(f'papy_bras{nom}', [ep + Vector((0, 0, -0.03)), ep, co, po], [0.068, 0.06, 0.052, 0.046, 0.052],
                          gilet, seg=10, n=14, p=P, plis=plb))
    dirp = (poi - coud).normalized()
    O += moufle('papy_main_d', P, pe, poi - dirp * 0.01, dirp, (0, 0, 1), index=True, poing=True)
    O += moufle('papy_main_g', P, pe, pog, (0, 0.0, -1), (0, -1, 0), poing=True)
    # canne à bec
    O.append(balayage('papy_canne', [(0.27, -0.34, 0.0), (0.255, -0.24, 0.9), (0.25, -0.22, 0.98), (0.25, -0.15, 1.02),
                                      (0.25, -0.09, 0.97)], 0.014, bois, seg=6, n=16, p=P))
    # tête, tournée vers ce qu'il pointe et un peu levée (il crie)
    H = []
    H.append(tete('papy_tete', P, pe, 0.105, (0.9, 1.0, 1.17), joues=0.05, machoire=0.25))
    H.append(boule('papy_nez', (0, -0.11, -0.005), 0.028, nez, sc=(0.95, 1.1, 1.25), u=10, v=7, p=P))
    H.append(boule('papy_nez_b', (0, -0.1, 0.03), 0.016, pe, sc=(1, 1.2, 1.6), u=8, v=6, p=P))
    for sx in (-1, 1):
        H.append(boule(f'papy_oeil{sx}', (0.038 * sx, -0.083, 0.03), 0.02, oeil, sc=(1.0, 0.55, 1.0), u=10, v=6, p=P))
        H.append(boule(f'papy_pup{sx}', (0.036 * sx, -0.094, 0.03), 0.009, pup, sc=(1, 0.5, 1.1), u=8, v=5, p=P))
        H.append(boule(f'papy_paup{sx}', (0.038 * sx, -0.086, 0.043), 0.022, pe, sc=(1.05, 0.62, 0.5), u=10, v=5, p=P))
        H.append(balayage(f'papy_sourcil{sx}', [(0.014 * sx, -0.098, 0.052), (0.045 * sx, -0.096, 0.07),
                                                (0.075 * sx, -0.08, 0.066)], [(0.009, 0.007), (0.015, 0.01), (0.007, 0.006)],
                          blanc, seg=6, n=6, p=P))
        H.append(boule(f'papy_oreille{sx}', (0.093 * sx, 0.0, 0.0), 0.03, pe, sc=(0.45, 0.75, 1.2), u=8, v=6, p=P))
        H.append(boule(f'papy_cheveux{sx}', (0.08 * sx, 0.04, 0.03), 0.04, blanc, sc=(0.6, 1.0, 0.8), u=8, v=6, p=P,
                       bosses=0.15, graine=3))
    H.append(boule('papy_cheveux_n', (0, 0.07, 0.02), 0.06, blanc, sc=(1.3, 0.6, 0.8), u=10, v=6, p=P, bosses=0.12))
    H.append(boule('papy_bouche', (0, -0.088, -0.062), 0.03, bouche, sc=(0.95, 0.6, 0.95), u=10, v=7, p=P))
    H.append(boule('papy_langue', (0, -0.1, -0.075), 0.016, langue, sc=(1.1, 0.7, 0.6), u=8, v=5, p=P))
    H.append(balayage('papy_moustache', [(-0.075, -0.085, -0.06), (-0.04, -0.112, -0.032), (0.0, -0.122, -0.03),
                                         (0.04, -0.112, -0.032), (0.075, -0.085, -0.06)],
                      [(0.006, 0.006), (0.022, 0.014), (0.024, 0.016), (0.022, 0.014), (0.006, 0.006)], blanc, seg=8,
                      n=13, p=P, plis=lambda t, a: 1 + 0.12 * math.sin(a * 5 + t * 30)))
    # casquette plate
    H.append(boule('papy_casquette', (0, -0.005, 0.072), 0.122, tweed, sc=(1.0, 1.1, 0.42), u=16, v=8, p=P,
                   rot=(math.radians(-8), 0, 0)))
    H.append(boule('papy_visiere', (0, -0.1, 0.06), 0.075, tweed, sc=(1.0, 0.75, 0.14), u=12, v=5, p=P,
                   rot=(math.radians(-14), 0, 0)))
    mh = Matrix.Translation((0, -0.08, 1.74)) @ Euler((math.radians(-10), 0, math.radians(-18))).to_matrix().to_4x4()
    placer(H, mh)
    return O + H


def gamin():
    """Gamin rond en maillot d'équipe : bras levés, doigt en mousse, bouche grande ouverte."""
    P = 'gamin'
    eq = EQUIPES[EQUIPE]
    pe = peau('peau_gamin', '#9a6142')
    maillot = tissu('maillot_violet', '#7b4fd6', bord=0.18)
    short = tissu('short', '#2c3a5e', bord=0.15)
    blanc = tissu('blanc_tissu', '#f6f2ea')
    chaus = tissu('chaussettes_' + EQUIPE, '#f6f2ea', motif=m_rayures_z('#f6f2ea', eq['corps'], 0.22, 0.03))
    basket = M('basket', '#f4f1ea', var=0.03, ao=0.5, bord=0.4)
    semelle = M('semelle_' + EQUIPE, eq['accent'], var=0.03, ao=0.4, bord=0.3)
    cheveux = M('cheveux_gamin', '#2a1c16', var=0.12, vs=40.0, ao=0.8, bord=0.25)
    mousse = M('mousse_' + EQUIPE, eq['accent'], var=0.05, vs=20, ao=0.5, bord=0.3)
    oeil = M('oeil', '#fbfaf6', var=0.0, ao=0.3, bord=0.0)
    pup = M('pupille', '#2a2420', var=0.0, ao=0.0, bord=0.0)
    bouche = M('bouche', '#4a1618', var=0.0, ao=0.2, bord=0.0)
    langue = M('langue', '#d0565a', var=0.0, ao=0.3, bord=0.0)
    dents = M('dents', '#fbf8f0', var=0.0, ao=0.2, bord=0.0)
    O = []
    for sx in (-1, 1):
        x = 0.12 * sx
        O.append(balayage(f'gam_semelle{sx}', [(x, 0.08, 0.03), (x, -0.06, 0.03), (x + 0.01 * sx, -0.17, 0.035)],
                          [(0.06, 0.035), (0.068, 0.035), (0.055, 0.03), (0.03, 0.025)], semelle, seg=10, n=8, p=P,
                          ref=(1, 0, 0)))
        O.append(balayage(f'gam_basket{sx}', [(x, 0.06, 0.09), (x, -0.04, 0.085), (x + 0.008 * sx, -0.15, 0.06)],
                          [(0.055, 0.06), (0.06, 0.06), (0.05, 0.04), (0.025, 0.02)], basket, seg=10, n=8, p=P,
                          ref=(1, 0, 0)))
        genou = (0.14 * sx, -0.06, 0.36)
        O.append(balayage(f'gam_chaussette{sx}', [(x, 0.03, 0.1), (0.13 * sx, 0.0, 0.25), (0.14 * sx, -0.04, 0.33)],
                          [0.052, 0.05, 0.05], chaus, seg=10, n=6, p=P))
        O.append(balayage(f'gam_genou{sx}', [(0.135 * sx, -0.02, 0.3), genou, (0.12 * sx, -0.02, 0.48)],
                          [0.052, 0.058, 0.07], pe, seg=10, n=6, p=P))

        def ps(t, a, sx=sx):
            return 1 + 0.06 * math.sin(4 * a + sx * 2 + t * 5) * t
        O.append(balayage(f'gam_short{sx}', [(0.09 * sx, 0.0, 0.66), (0.12 * sx, -0.02, 0.5), (0.135 * sx, -0.03, 0.4)],
                          [0.13, 0.115, 0.11], short, seg=12, n=7, p=P, plis=ps))
    O.append(balayage('gam_bassin', [(0, 0.0, 0.5), (0, 0.0, 0.66)], [(0.2, 0.15), (0.21, 0.16)], short, seg=14, n=3,
                      p=P, ref=(1, 0, 0)))

    def pm(t, a):
        return 1 + 0.03 * math.sin(5 * a + t * 12) * (1 - t)
    torse = balayage('gam_torse', [(0, 0.0, 0.55), (0, -0.01, 0.72), (0, 0.0, 0.88), (0, 0.01, 0.98)],
                     [(0.21, 0.17), (0.235, 0.2), (0.21, 0.17), (0.17, 0.13), (0.09, 0.08)], maillot, seg=14, n=12, p=P,
                     ref=(1, 0, 0), plis=pm)
    O.append(torse)
    bpy.context.view_layer.update()
    y = surface_y(torse, 0.0, 0.76)
    O.append(texte3d('gam_numero', '7', (0.0, (y or -0.2) - 0.006, 0.76), 0.2, blanc, ext=0.004, bev=0.0,
                     police='DejaVuSans-Bold.ttf', p=P))
    O.append(balayage('gam_cou', [(0, 0.0, 0.92), (0, -0.01, 1.04)], 0.06, pe, seg=10, n=3, p=P))
    # bras levés en V, poignets éponge
    for sx in (-1, 1):
        ep, co, po = Vector((0.17 * sx, 0.0, 0.9)), Vector((0.3 * sx, -0.03, 1.07)), Vector((0.36 * sx, -0.06, 1.28))
        O.append(balayage(f'gam_bras{sx}', [ep + Vector((-0.04 * sx, 0, -0.04)), ep, co, po], [0.07, 0.062, 0.05, 0.045,
                                                                                                0.042], pe, seg=10,
                          n=12, p=P))
        O.append(balayage(f'gam_manche{sx}', [ep + Vector((-0.05 * sx, 0, -0.03)), ep + Vector((0.03 * sx, 0, 0.03))],
                          [0.085, 0.08], maillot, seg=10, n=3, p=P))
        d = (po - co).normalized()
        O.append(balayage(f'gam_eponge{sx}', [po - d * 0.04, po], 0.05, M('eponge_' + EQUIPE, eq['accent'], var=0.1,
                                                                            vs=60, ao=0.4, bord=0.2), seg=10, n=2, p=P))
        if sx < 0:
            O += moufle('gam_main', P, pe, po, d, (sx, -0.2, 0), larg=0.04, long=0.09)
        else:
            # doigt en mousse géant
            b = po + d * 0.02
            O.append(balayage('gam_mousse', [b, b + d * 0.12], [(0.09, 0.05), (0.1, 0.055), (0.09, 0.05)], mousse, seg=10,
                              n=4, p=P, ref=(1, 0, 0)))
            O.append(balayage('gam_mousse_doigt', [b + d * 0.12, b + d * 0.3], [0.04, 0.038, 0.034], mousse, seg=10,
                              n=5, p=P))
            O.append(balayage('gam_mousse_pouce', [b + d * 0.08 + Vector((-0.08, 0, 0)), b + d * 0.12 + Vector((-0.1, -0.02, 0.0))],
                              0.03, mousse, seg=8, n=3, p=P))
    H = []
    H.append(tete('gam_tete', P, pe, 0.165, (1.0, 0.95, 0.97), joues=0.12, machoire=0.12))
    H.append(boule('gam_nez', (0, -0.16, -0.01), 0.026, pe, sc=(1.2, 0.9, 0.9), u=10, v=6, p=P))
    for sx in (-1, 1):
        H.append(boule(f'gam_oeil{sx}', (0.058 * sx, -0.135, 0.035), 0.032, oeil, sc=(1.0, 0.55, 1.25), u=12, v=7, p=P))
        H.append(boule(f'gam_pup{sx}', (0.055 * sx, -0.151, 0.033), 0.017, pup, sc=(1, 0.45, 1.15), u=10, v=6, p=P))
        H.append(boule(f'gam_reflet{sx}', (0.049 * sx, -0.158, 0.044), 0.005, oeil, u=6, v=4, p=P))
        H.append(balayage(f'gam_sourcil{sx}', [(0.025 * sx, -0.148, 0.09), (0.06 * sx, -0.143, 0.105),
                                               (0.09 * sx, -0.125, 0.098)], [(0.008, 0.006), (0.011, 0.007), (0.006, 0.005)],
                          cheveux, seg=6, n=6, p=P))
        H.append(boule(f'gam_oreille{sx}', (0.16 * sx, -0.01, 0.0), 0.04, pe, sc=(0.45, 0.75, 1.1), u=8, v=6, p=P))
    H.append(boule('gam_bouche', (0, -0.128, -0.068), 0.055, bouche, sc=(1.0, 0.45, 0.62), u=12, v=7, p=P))
    H.append(boule('gam_dents', (0, -0.142, -0.05), 0.04, dents, sc=(1.0, 0.4, 0.22), u=10, v=5, p=P))
    H.append(boule('gam_langue', (0, -0.145, -0.085), 0.028, langue, sc=(1.0, 0.55, 0.45), u=8, v=5, p=P))
    H.append(feuillage('gam_afro', (0, 0.025, 0.085), 0.175, cheveux, sc=(1.08, 1.02, 0.8), p=P, graine=5, sub=2))
    mh = Matrix.Translation((0, -0.02, 1.15)) @ Euler((math.radians(-12), 0, math.radians(8))).to_matrix().to_4x4()
    placer(H, mh)
    return O + H


# ================================================================ assemblage, cuisson, export, rendus

DIST_POS, DIST_ROT = (-2.05, -3.2, -0.14), 18
GAMIN_POS, GAMIN_ROT = (-0.75, -2.55, 0.0), 10     # détaché du distributeur
PAPY_POS, PAPY_ROT = (2.75, -1.9, 0.0), 15           # détaché de la porte
VOISINE_POS, VOISINE_ROT = (0.35, -1.25, 0.0), -15
CAMERAS = dict(
    joueur=((0.6, -7.0, 1.6), (0.0, 0.0, 2.6), 17.0, 'vue-joueur'),        # yeux à 1,6 m, à 7 m, champ du casque
    loin=((2.5, -15.0, 1.6), (0.0, 0.0, 3.2), 17.0, 'vue-15m'),
    tv=((3.2, -12.0, 4.5), (-0.6, 0.0, 4.6), 19.0, 'vue-tv'),
    gros_plan=((-1.0, -5.15, 1.3), (-1.55, -3.0, 1.05), 22.0, 'gros-plan'),
)


def poser(objs, pos, rot, ech=1.0):
    m = Matrix.Translation(pos) @ Matrix.Rotation(math.radians(rot), 4, 'Z') @ Matrix.Scale(ech, 4)
    for o in objs:
        figer(o)
        o.data.transform(m)


def lampe(nom, typ, loc, energie, coul, rot=(0, 0, 0), taille=None):
    l = bpy.data.lights.new(nom, typ)
    l.energy = energie
    l.color = coul
    if typ == 'AREA':
        l.shape = 'RECTANGLE'
        l.size, l.size_y = taille
    elif typ == 'POINT':
        l.shadow_soft_size = 0.05
    o = bpy.data.objects.new(nom, l)
    bpy.context.scene.collection.objects.link(o)
    o.location, o.rotation_euler = loc, rot
    return o


def construire():
    scene_vide(512, SPP)
    sc = bpy.context.scene
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.look = 'AgX - Base Contrast'
    facade()
    d, nc = distributeur(EQUIPE)
    poser(d, DIST_POS, DIST_ROT)
    # habitants faits en code (choix du 23/12) ; les essais CC0 restent dans habitants.py :
    # Kenney papy()/gamin()/voisine() (v9), Quaternius papy_q()/gamin_q()/voisine_q() (v10)
    import personnages
    poser(personnages.papy(), PAPY_POS, PAPY_ROT, 1.1)
    poser(personnages.gamin(), GAMIN_POS, GAMIN_ROT)
    for o in list(sc.objects):
        if o.type == 'MESH':
            figer(o)
    lumiere()
    so = bpy.data.objects['soleil']
    so.data.energy *= 1.3
    bpy.data.objects['ciel'].data.energy *= 0.45          # clé/remplissage vers 4:1 : ombres franches
    so.data.angle = math.radians(1.0)
    so.rotation_euler = (math.radians(70), 0, math.radians(-52))   # soleil à 52° de la façade, 20° de haut : modelé et ombres portées
    chaud = (1.0, 0.7, 0.42)
    lampe('vitrine', 'AREA', (-1.3, 0.5, 2.76), 260, chaud, taille=(3.6, 0.7))
    lampe('vitrine_debord', 'AREA', (-1.3, -0.35, 1.7), 120, chaud, rot=(-math.pi / 2, 0, 0), taille=(3.6, 1.8))
    lampe('boutique', 'AREA', ((PORTE[0] + PORTE[1]) / 2, 0.6, 2.2), 60, chaud, rot=(-math.pi / 2, 0, 0), taille=(1.0, 1.5))
    lampe('lanterne', 'POINT', (3.35, -0.34, 2.68), 30, (1.0, 0.75, 0.45))


def tris_par_piece():
    t = {}
    for o in bpy.context.scene.objects:
        if o.type == 'MESH':
            t[o.get('piece', '?')] = t.get(o.get('piece', '?'), 0) + nb_tris([o])
    return t


def nettoyer():
    """Retire les faces jamais vues : dessous posés au sol et faces tournées vers le mur (dos des volets ouverts...)."""
    n = 0
    for o in bpy.context.scene.objects:
        if o.type != 'MESH':
            continue
        bm = bmesh.new()
        bm.from_mesh(o.data)
        cach = []
        for f in bm.faces:
            c = f.calc_center_median()
            if f.normal.z < -0.95 and (abs(c.z) < 0.02 or abs(c.z + 0.14) < 0.02 or abs(c.z + 0.2) < 0.03 or c.z < -0.25):
                cach.append(f)
            elif o.get('piece') == 'facade' and f.normal.y > 0.95 and -0.06 < c.y < 0.005 and c.z > 0.1:
                cach.append(f)           # dos plaqué contre le mur
        if cach:
            bmesh.ops.delete(bm, geom=cach, context='FACES')
            n += len(cach)
            bm.to_mesh(o.data)
        bm.free()
    print(f'[zone] {n} faces cachées retirées')


def deplier():
    """UV de toutes les pièces dans un seul atlas, densité de texels pondérée par pièce (persos et distributeur plus
    fins que la façade)."""
    sc = bpy.context.scene
    mesh = [o for o in sc.objects if o.type == 'MESH']
    bpy.ops.object.select_all(action='DESELECT')
    for o in mesh:
        o.select_set(True)
        if not o.data.uv_layers:
            o.data.uv_layers.new(name='UV')
    bpy.context.view_layer.objects.active = mesh[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.0, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode='OBJECT')
    for o in mesh:
        w = POIDS_TEXELS.get(o.get('piece'), 1.0)
        uv = o.data.uv_layers.active.data
        a = np.zeros(len(uv) * 2, dtype=np.float32)
        uv.foreach_get('uv', a)
        uv.foreach_set('uv', a * w)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, rotate_method='ANY', scale=True, margin_method='FRACTION',
                            margin=4.0 / TEX, shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT')


def pixels(img):
    a = np.empty(img.size[0] * img.size[1] * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(img.size[1], img.size[0], 4)


def flou_masque(L, masque, sigma=1.2):
    """Flou gaussien qui ne mélange pas les pixels hors îlots (normalisé par le masque) : débruite la lumière cuite."""
    r = int(sigma * 3)
    k = np.exp(-np.arange(-r, r + 1) ** 2 / (2 * sigma * sigma)).astype(np.float32)
    k /= k.sum()

    def conv(a, ax):
        out = np.zeros_like(a)
        for i, w in enumerate(k):
            out += w * np.roll(a, i - r, axis=ax)
        return out
    m = masque[..., None]
    num = conv(conv(L * m, 0), 1)
    den = conv(conv(np.repeat(m, L.shape[2], axis=2), 0), 1)
    return np.where(den > 1e-4, num / np.maximum(den, 1e-4), L)


def cuire():
    sc = bpy.context.scene
    mesh = [o for o in sc.objects if o.type == 'MESH']
    mats = {m for o in mesh for m in o.data.materials if m}
    imgs = {k: bpy.data.images.new('cuisson_' + k, TEX, TEX, float_buffer=True, alpha=True) for k in ('alb', 'lum', 'emi', 'ao')}
    for img in imgs.values():
        img.generated_color = (0, 0, 0, 0)
    noeuds = []
    for m in mats:
        n = m.node_tree.nodes.new('ShaderNodeTexImage')
        m.node_tree.nodes.active = n
        noeuds.append(n)
    bpy.ops.object.select_all(action='DESELECT')
    for o in mesh:
        o.select_set(True)
    bpy.context.view_layer.objects.active = mesh[0]
    rb = sc.render.bake
    rb.margin = 2                  # cuisson pièce par pièce : une marge plus large déborde sur les îlots déjà cuits
    rb.use_clear = True
    sc.cycles.sample_clamp_indirect = 0.6   # pas de points clairs (lucioles) sur les boiseries sombres
    sc.cycles.sample_clamp_direct = 6.0
    rb.target = 'IMAGE_TEXTURES'
    import time
    for k, typ, passes, spp in (('alb', 'DIFFUSE', {'COLOR'}, 8), ('emi', 'EMIT', set(), 1),
                                ('lum', 'DIFFUSE', {'DIRECT', 'INDIRECT'}, SPP), ('ao', 'AO', set(), 16)):
        for n in noeuds:
            n.image = imgs[k]
        sc.cycles.samples = spp
        t0 = time.time()
        if passes:
            bpy.ops.object.bake(type=typ, pass_filter=passes)
        else:
            bpy.ops.object.bake(type=typ)
        print(f'[zone] cuisson {k} : {time.time() - t0:.0f} s')
    A, L, E, O = (pixels(imgs[k]) for k in ('alb', 'lum', 'emi', 'ao'))
    masque = (L[..., 3] > 0.5).astype(np.float32)
    Lf = flou_masque(L[..., :3], masque, 1.7)
    occl = 1.0 - flou_masque(O[..., :1], masque, 1.5)              # 0 à l'air libre, 1 au fond d'un creux
    froid = np.array([0.72, 0.78, 1.0], dtype=np.float32)
    Lf = Lf + 0.12 * froid                                          # plancher froid : ombres bleutées, pas brunes
    C = A[..., :3] * Lf * (1.0 - occl * (0.45 + 0.3 * (1.0 - froid))) + E[..., :3]
    out = np.concatenate([C, np.ones_like(C[..., :1])], axis=2)
    fin = bpy.data.images.new('zone_atlas', TEX, TEX, float_buffer=True)
    fin.pixels.foreach_set(out.ravel())
    chemin = os.path.join(OUT, 'zone_test_atlas.png')
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_depth = '8'
    sc.render.image_settings.color_mode = 'RGB'
    fin.save_render(chemin, scene=sc)
    for m in mats:
        for n in list(m.node_tree.nodes):
            if n.bl_idname == 'ShaderNodeTexImage':
                m.node_tree.nodes.remove(n)
    return chemin


def materiau_atlas(chemin):
    img = bpy.data.images.load(chemin)
    m = bpy.data.materials.new('zone_atlas')
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage')
    t.image = img
    nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = 1.0
    for o in bpy.context.scene.objects:
        if o.type == 'MESH':
            o.data.materials.clear()
            o.data.materials.append(m)
    return m, t


def figer_generees():
    """Écrit dans l'attribut « gen » les coordonnées générées de chaque objet (boîte englobante ramenée à 0..1) :
    une fois les pièces jointes, Blender les calculerait sur la pièce entière (bandes d'étiquette, dégradés faux)."""
    for o in bpy.context.scene.objects:
        if o.type != 'MESH' or not len(o.data.vertices):
            continue
        co = np.empty(len(o.data.vertices) * 3, dtype=np.float32)
        o.data.vertices.foreach_get('co', co)
        co = co.reshape(-1, 3)
        mn, mx = co.min(axis=0), co.max(axis=0)
        g = (co - mn) / np.maximum(mx - mn, 1e-6)
        a = o.data.attributes.get('gen') or o.data.attributes.new('gen', 'FLOAT_VECTOR', 'POINT')
        a.data.foreach_set('vector', g.ravel())


def joindre_pieces():
    figer_generees()
    sc = bpy.context.scene
    groupes = {}
    for o in sc.objects:
        if o.type == 'MESH':
            groupes.setdefault(o.get('piece', 'facade'), []).append(o)
    res = {}
    for nom, objs in groupes.items():
        bpy.ops.object.select_all(action='DESELECT')
        for o in objs:
            o.select_set(True)
        bpy.context.view_layer.objects.active = objs[0]
        if len(objs) > 1:
            bpy.ops.object.join()
        o = bpy.context.view_layer.objects.active
        o.name = o.data.name = {'facade': 'Boulangerie', 'sol': 'Sol', 'distributeur': 'Distributeur_' + EQUIPE,
                                'papy': 'Voisin_Papy', 'gamin': 'Voisin_Gamin'}.get(nom, nom)
        res[nom] = o
    return res


def exporter(pieces):
    bpy.ops.object.select_all(action='DESELECT')
    for o in pieces.values():
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, 'zone_test.glb'), use_selection=True, export_format='GLB',
                              export_image_format='JPEG', export_jpeg_quality=92, export_apply=True,
                              export_materials='EXPORT', export_yup=True)


def camera(loc, cible, lens):
    cam = bpy.data.cameras.new('cam')
    cam.lens = lens
    cam.clip_start = 0.05
    cam.clip_end = 200
    co = bpy.data.objects.new('cam', cam)
    bpy.context.scene.collection.objects.link(co)
    co.location = loc
    co.rotation_euler = (Vector(cible) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = co
    return co


def rendus(m, tex, res):
    """Rendu du résultat cuit : matière émissive seule (ce que montre le jeu), ciel rendu à part avec le look AgX."""
    sc = bpy.context.scene
    nt = m.node_tree
    em = nt.nodes.new('ShaderNodeEmission')
    nt.links.new(tex.outputs['Color'], em.inputs['Color'])
    nt.links.new(em.outputs['Emission'], nt.nodes['Material Output'].inputs['Surface'])
    for o in sc.objects:
        if o.type == 'LIGHT':
            o.hide_render = True
    sc.render.resolution_x, sc.render.resolution_y = res, res * 9 // 16
    sc.render.resolution_percentage = 100
    sc.cycles.max_bounces = 0
    sc.cycles.use_denoising = False
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sorties = []
    for nom, (loc, cible, lens, fichier) in CAMERAS.items():
        camera(loc, cible, lens)
        objs = [o for o in sc.objects if o.type == 'MESH']
        # passe 1 : le ciel seul (AgX comme le panorama du jeu)
        for o in objs:
            o.hide_render = True
        sc.render.film_transparent = False
        sc.view_settings.view_transform = 'AgX'
        sc.view_settings.look = 'AgX - Base Contrast'
        sc.cycles.samples = 2
        sc.render.filepath = os.path.join(OUT, f'_ciel_{nom}.png')
        bpy.ops.render.render(write_still=True)
        # passe 2 : la zone cuite, affichée telle quelle
        for o in objs:
            o.hide_render = False
        sc.render.film_transparent = True
        sc.view_settings.view_transform = 'Standard'
        sc.view_settings.look = 'None'
        sc.cycles.samples = 24
        sc.render.filepath = os.path.join(OUT, f'_zone_{nom}.png')
        bpy.ops.render.render(write_still=True)
        sorties.append((nom, fichier))
    return sorties


COMPOSER = r'''
import sys
from PIL import Image
out, dest, noms = sys.argv[1], sys.argv[2], sys.argv[3:]
for paire in noms:
    nom, fichier = paire.split(':')
    ciel = Image.open(f"{out}/_ciel_{nom}.png").convert("RGBA")
    zone = Image.open(f"{out}/_zone_{nom}.png").convert("RGBA")
    im = Image.alpha_composite(ciel, zone).convert("RGB")
    im.save(f"{out}/{fichier}.jpg", quality=92)
    if dest != "-":
        im.save(f"{dest}{fichier}.jpg", quality=92)
'''


def main():
    import time
    t0 = time.time()
    os.makedirs(OUT, exist_ok=True)
    construire()
    nettoyer()
    t = tris_par_piece()
    print('[zone] triangles :', t, 'total', sum(t.values()))
    pieces = joindre_pieces()           # avant la cuisson : 5 objets au lieu de ~380, la cuisson va bien plus vite
    deplier()
    chemin = cuire()
    m, tex = materiau_atlas(chemin)
    exporter(pieces)
    res = RES // 2 if RAPIDE else RES
    sorties = rendus(m, tex, res)
    dest = os.environ.get('DEST', '-')
    subprocess.run(['python3', '-c', COMPOSER, OUT, dest] + [f'{a}:{b}' for a, b in sorties], check=True)
    print('[zone] triangles :', t, 'total', sum(t.values()))
    print(f'[zone] fini en {time.time() - t0:.0f} s')


if __name__ == '__main__':
    main()
