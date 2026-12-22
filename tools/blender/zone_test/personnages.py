# -*- coding: utf-8 -*-
"""Les deux voisins du terrain d'essai : papy et gamin.

Gabarit commun (style « jeu stylisé commercial ») :
  - tête ≈ 1/4 de la hauteur, grandes mains, grosses chaussures posées à plat sur z = 0 ;
  - un seul corps continu : squelette de sommets + modificateur Skin + Subdivision, puis Decimate ;
  - vêtements = emplacements de matière sur ce même maillage (coupes franches aux manches,
    ourlets légèrement surépaissis) : pas de trou au cou, aux hanches ni aux épaules ;
  - visage lisible à 10 m : gros yeux avec reflet, sourcils épais, bouche ouverte.

Chaque fonction construit son personnage debout à l'origine, face à -Y (Z en haut), et
renvoie la liste des objets maillés créés, tous marqués piece(o, 'papy' | 'gamin').
Les aides de matière viennent de zone_test (import paresseux, dans les fonctions).
"""
import bpy, bmesh, math
from mathutils import Vector, Matrix, Euler

BUDGET_TRIS = 3900          # par personnage, après décimation
DEJAVU = '/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf'


# ================================================================ outils de maillage

def _lier(nom, me, mats, P):
    from zone_test import piece
    o = bpy.data.objects.new(nom, me)
    bpy.context.scene.collection.objects.link(o)
    for m in mats:
        o.data.materials.append(m)
    return piece(o, P)


def _lisse(me):
    for p in me.polygons:
        p.use_smooth = True


def _modif(o, typ, **kw):
    md = o.modifiers.new(typ.lower(), typ)
    for k, v in kw.items():
        setattr(md, k, v)
    return md


def _figer(o):
    """Applique modificateurs et transformation dans le maillage (sans opérateur)."""
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.clear()
    old = o.data
    o.data = me
    me.transform(o.matrix_basis)
    o.matrix_basis = Matrix()
    if old.users == 0:
        bpy.data.meshes.remove(old)
    _lisse(me)
    return o


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def _r2(r):
    return r if isinstance(r, tuple) else (r, r)


def squelette(nom, noeuds, aretes, mats, P, niv=2, lissage=0.5):
    """Surface lisse autour d'un squelette : noeuds = [(co, rayon | (rx, ry))], aretes = paires d'indices.
    Le premier nœud est la racine."""
    me = bpy.data.meshes.new(nom)
    me.from_pydata([Vector(c) for c, r in noeuds], aretes, [])
    o = _lier(nom, me, mats, P)
    sk = _modif(o, 'SKIN')
    sk.use_smooth_shade = True
    sk.branch_smoothing = lissage
    for i, (c, r) in enumerate(noeuds):
        d = me.skin_vertices[0].data[i]
        d.radius = _r2(r)
        d.use_root = (i == 0)
    if niv:
        _modif(o, 'SUBSURF', levels=niv, render_levels=niv)
    return _figer(o)


def tube(nom, pts, rayons, m, P, niv=2):
    """Chaîne simple (sourcil, moustache, canne, mèche...)."""
    if not isinstance(rayons, (list, tuple)):
        rayons = [rayons] * len(pts)
    return squelette(nom, list(zip(pts, rayons)), [(i, i + 1) for i in range(len(pts) - 1)], [m], P, niv)


def ovo(nom, c, r, m, P, n=None, rot=None, u=12, v=8):
    """Ellipsoïde ; si n est donné, son axe -Y local est aligné sur la normale n (posé sur une surface)."""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    for vt in bm.verts:
        vt.co = Vector((vt.co.x * r[0], vt.co.y * r[1], vt.co.z * r[2]))
    T = Matrix.Translation(Vector(c))
    if n is not None:
        T = T @ Vector((0, -1, 0)).rotation_difference(Vector(n)).to_matrix().to_4x4()
    if rot is not None:
        T = T @ Euler(rot).to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=T, verts=bm.verts)
    me = bpy.data.meshes.new(nom)
    bm.to_mesh(me)
    bm.free()
    _lisse(me)
    return _lier(nom, me, [m], P)


def surf(o, x, z, dos=False):
    """Point et normale de la surface avant (ou arrière) d'un objet à (x, z), en coordonnées objet."""
    bpy.context.view_layer.update()
    s = 1 if dos else -1
    ok, loc, nor, i = o.ray_cast(Vector((x, 3.0 * s, z)), Vector((0, -s, 0)))
    if not ok:
        return None, None
    return loc, nor


def crane(nom, m, P, rx, ry, rz, machoire=0.15, joues=0.0, menton=0.06, u=22, v=14):
    """Tête sculptée autour de l'origine : crâne plus large derrière, visage un peu plat,
    mâchoire qui se resserre, menton, joues."""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    for vt in bm.verts:
        x, y, z = vt.co
        if z < 0:
            k = 1 - machoire * (-z) ** 1.5
            x *= k
            y *= 1 - machoire * 0.4 * (-z) ** 1.5
            if y < 0:
                y -= menton * max(0.0, -z - 0.5) * 2
        if y < 0 and -0.75 < z < 0.1:
            b = joues * max(0.0, 1 - abs(z + 0.3) * 3)
            x *= 1 + b
            y *= 1 + 0.3 * b
        if y < 0:
            y *= 0.9                                  # visage aplati : les yeux s'y posent bien
        elif z > -0.3:
            y *= 1.06                                 # arrière du crâne
        vt.co = Vector((x * rx, y * ry, z * rz))
    me = bpy.data.meshes.new(nom)
    bm.to_mesh(me)
    bm.free()
    _lisse(me)
    return _lier(nom, me, [m], P)


def oeil(P, tete, x, z, l, h, mats, regard=(0.0, 0.0)):
    """Blanc de l'œil + pupille + reflet, posés sur le visage."""
    blanc, pup, reflet = mats
    c, n = surf(tete, x, z)
    O = [ovo(f'{P}_oeil', c - n * 0.004, (l, 0.022, h), blanc, P, n=n, u=12, v=7)]
    rp = min(l, h) * 0.58
    cp = c + n * 0.014 + Vector((regard[0] * l * 0.3, 0, regard[1] * h * 0.3))
    O.append(ovo(f'{P}_pupille', cp, (rp, 0.008, rp * 1.08), pup, P, n=n, u=8, v=5))
    O.append(ovo(f'{P}_reflet', cp + n * 0.006 + Vector((rp * 0.35, 0, rp * 0.4)), (rp * 0.3, 0.004, rp * 0.3),
                 reflet, P, n=n, u=5, v=3))
    return O


def bouche(P, tete, z, l, h, mats, x=0.0):
    """Bouche grande ouverte : creux sombre, rangée de dents en haut, langue en bas."""
    fond, dents, langue = mats
    c, n = surf(tete, x, z)
    haut = Vector((0, 0, 1))
    O = [ovo(f'{P}_bouche', c - n * 0.006, (l, 0.016, h), fond, P, n=n, u=12, v=7)]
    O.append(ovo(f'{P}_dents', c + haut * h * 0.62 + n * 0.001, (l * 0.72, 0.011, h * 0.24), dents, P, n=n, u=8, v=5))
    O.append(ovo(f'{P}_langue', c - haut * h * 0.45 + n * 0.002, (l * 0.62, 0.012, h * 0.4), langue, P, n=n, u=8, v=5))
    return O


def sur_visage(tete, pts, decal):
    """Projette des points (x, z) sur le visage, décalés de `decal` le long de la normale."""
    R = []
    for x, z in pts:
        c, n = surf(tete, x, z)
        R.append(c + n * decal if c is not None else Vector((x, -0.15, z)))
    return R


def chaussure(nom, cheville, longueur, rayon, sz, m_dessus, m_semelle, P, angle=0.0, h_semelle=0.03):
    """Chaussure ronde posée à plat : chaîne talon -> bout, aplatie, coupée au sol ; semelle débordante."""
    x, y, _ = cheville
    pts = [(0, 0.05, rayon * 0.95), (0, -longueur * 0.35, rayon), (0, -longueur + 0.06 + rayon * 0.4, rayon * 1.02)]
    rs = [rayon * 0.88, rayon, rayon * 1.08]
    T = Matrix.Translation(Vector((x, y, 0))) @ Matrix.Rotation(angle, 4, 'Z')
    O = []
    for nom_i, m, mode in ((nom, m_dessus, 'dessus'), (nom + '_semelle', m_semelle, 'semelle')):
        o = tube(nom_i, pts, [r * (1.07 if mode == 'semelle' else 1.0) for r in rs], m, P, niv=2)
        me = o.data
        for vt in me.vertices:
            co = vt.co.copy()
            co.z = max(0.0, co.z * sz)
            if mode == 'semelle':
                co.z = min(co.z, h_semelle)
            else:
                co.z = max(co.z, h_semelle * 0.6)
            vt.co = T @ co
        _modif(o, 'TRIANGULATE')
        _figer(o)
        _modif(o, 'DECIMATE', ratio=min(1.0, 180 / max(1, tris(o))), use_collapse_triangulate=True)
        _figer(o)
        O.append(o)
    return O


def numero(nom, txt, taille, m, P, corps, cx, cz, dos=False, ep=0.006):
    """Numéro de maillot plaqué sur le torse (épouse la courbure)."""
    cu = bpy.data.curves.new(nom, 'FONT')
    cu.body = txt
    cu.align_x = 'CENTER'
    cu.align_y = 'CENTER'
    cu.size = taille
    cu.extrude = ep
    cu.resolution_u = 3
    try:
        cu.font = bpy.data.fonts.load(DEJAVU, check_existing=True)
    except Exception:
        pass
    tmp = bpy.data.objects.new(nom + '_tmp', cu)
    bpy.context.scene.collection.objects.link(tmp)
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(tmp.evaluated_get(dg))
    bpy.data.objects.remove(tmp)
    bpy.data.curves.remove(cu)
    s = -1 if dos else 1
    for vt in me.vertices:
        X, Z = cx + vt.co.x * s, cz + vt.co.y
        c, n = surf(corps, X, Z, dos)
        prof = vt.co.z + ep + 0.003
        if c is None:
            vt.co = Vector((X, 0, Z))
        else:
            vt.co = Vector((X, c.y - prof if not dos else c.y + prof, Z))
    _lisse(me)
    return _lier(nom, me, [m], P)


# ================================================================ corps continu habillé

class Corps:
    """Squelette nommé ; chaque arête porte l'étiquette du vêtement qui la couvre."""

    def __init__(s):
        s.noms, s.pos, s.r, s.ar, s.tags = [], [], [], [], []

    def n(s, nom, co, r):
        s.noms.append(nom)
        s.pos.append(Vector(co))
        s.r.append(_r2(r))

    def chaine(s, tag, *noms):
        for a, b in zip(noms, noms[1:]):
            s.ar.append((s.noms.index(a), s.noms.index(b)))
            s.tags.append(tag)

    def construire(s, nom, P, mats, ordre, retouche=None, coupes=(), epaisseur=0.012, peau='peau', cible=1900):
        """mats/ordre : matières et étiquettes dans le même ordre (emplacements de matière).
        coupes : plans (co, normale, filtre(c)) qui tranchent le maillage pour des ourlets nets.
        Le corps est décimé AVANT d'être tranché et habillé : les ourlets restent droits."""
        o = squelette(nom, list(zip(s.pos, s.r)), s.ar, mats, P, niv=2, lissage=0.6)
        _modif(o, 'TRIANGULATE')
        _figer(o)
        if tris(o) > cible:
            _modif(o, 'DECIMATE', ratio=cible / tris(o), use_collapse_triangulate=True)
            _figer(o)
        # coupes automatiques aux nœuds où le vêtement change (poignets, manches, chaussettes...)
        auto = []
        for i in range(len(s.noms)):
            inc = [(k, a, b) for k, (a, b) in enumerate(s.ar) if i in (a, b)]
            if len(inc) != 2 or s.tags[inc[0][0]] == s.tags[inc[1][0]]:
                continue
            (k0, a0, b0), (k1, a1, b1) = inc
            avant = b0 if a0 != i else a0                       # voisin côté arête k0... (voisin = l'autre bout)
            avant = a0 if b0 == i else b0
            apres = a1 if b1 == i else b1
            d = (s.pos[apres] - s.pos[avant]).normalized()
            co, rr = s.pos[i].copy(), max(s.r[i]) * 2.0
            auto.append((co, d, (lambda c, co=co, rr=rr: (c - co).length < rr), s.tags[k0], s.tags[k1]))
        bm = bmesh.new()
        bm.from_mesh(o.data)
        for co, no, filtre in list(coupes) + [(a[0], a[1], a[2]) for a in auto]:
            fs = [f for f in bm.faces if filtre(f.calc_center_median())]
            if not fs:
                continue
            es = list({e for f in fs for e in f.edges})
            vs = list({v for f in fs for v in f.verts})
            bmesh.ops.bisect_plane(bm, geom=vs + es + fs, plane_co=co, plane_no=no)
        bm.to_mesh(o.data)
        bm.free()
        segs = [(s.pos[i], s.pos[j], sum(s.r[i]) / 2, sum(s.r[j]) / 2, t) for (i, j), t in zip(s.ar, s.tags)]
        idx = {t: k for k, t in enumerate(ordre)}
        me = o.data
        for p in me.polygons:
            c = p.center
            best = None
            for a, b, ra, rb, t in segs:
                ab = b - a
                u = max(0.0, min(1.0, (c - a).dot(ab) / ab.length_squared))
                d = (c - (a + ab * u)).length - (ra + (rb - ra) * u)
                if best is None or d < best[0]:
                    best = (d, t)
            t = best[1]
            for co, no, filtre, t0, t1 in auto:                 # côté du plan de coupe = vêtement
                if t in (t0, t1) and filtre(c):
                    t = t1 if (c - co).dot(no) > 0 else t0
                    break
            t = retouche(t, c) if retouche else t
            p.material_index = idx[t]
        # vêtements un peu surépaissis : marche franche à l'ourlet, lisible de loin
        if epaisseur:
            bm = bmesh.new()
            bm.from_mesh(me)
            bm.normal_update()
            ip = idx.get(peau, -1)
            dep = []
            for v in bm.verts:
                fs = v.link_faces
                k = sum(1 for f in fs if f.material_index != ip) / max(1, len(fs))
                dep.append(v.normal * epaisseur * k)
            for v, d in zip(bm.verts, dep):
                v.co += d
            bm.to_mesh(me)
            bm.free()
        _lisse(me)
        return o


def budget(objs, maxi=BUDGET_TRIS):
    """Décime les gros morceaux jusqu'au budget de triangles du personnage."""
    for o in objs:                                     # tout en triangles pour un compte exact
        _modif(o, 'TRIANGULATE')
        _figer(o)
    tot = sum(tris(o) for o in objs)
    if tot <= maxi:
        return tot
    gros = [o for o in objs if tris(o) > 150 and not o.name.endswith('_corps')]
    sg = sum(tris(o) for o in gros)
    ratio = max(0.2, 1 - (tot - maxi) / sg)
    for o in gros:
        _modif(o, 'DECIMATE', ratio=ratio, use_collapse_triangulate=True)
        _figer(o)
    return sum(tris(o) for o in objs)


def _poser_tete(objs, centre, inclinaison, tourne=0.0):
    T = Matrix.Translation(Vector(centre)) @ Matrix.Rotation(tourne, 4, 'Z') @ Matrix.Rotation(inclinaison, 4, 'X')
    for o in objs:
        o.data.transform(T)
        o.data.update()


def _mats_visage(M):
    return dict(
        oeil=(M('oeil', '#fbfaf6', var=0.0, ao=0.3, bord=0.0), M('pupille', '#2a2420', var=0.0, ao=0.0, bord=0.0),
              M('reflet_oeil', '#ffffff', var=0.0, ao=0.0, bord=0.0)),
        bouche=(M('bouche', '#4a1618', var=0.0, ao=0.2, bord=0.0), M('dents', '#fbf8f0', var=0.0, ao=0.2, bord=0.0),
                M('langue', '#d0565a', var=0.0, ao=0.3, bord=0.0)))


# ================================================================ papy

def papy():
    """Grand et sec, casquette plate, moustache en guidon, gilet, canne ; il pointe le terrain et crie."""
    from zone_test import M, tissu, peau, piece
    P = 'papy'
    pe = peau('peau_papy', '#e0a184')
    nez_m = peau('nez_papy', '#d98272')
    gilet = tissu('gilet_papy', '#4f7058', bord=0.16)
    chemise = tissu('chemise_papy', '#ece6d8')
    pantalon = tissu('pantalon_papy', '#4a4540', bord=0.1)
    cuir = M('cuir_papy', '#5a3522', var=0.05, ao=0.5, bord=0.35)
    semelle = M('semelle_papy', '#2a2220', var=0.02, ao=0.3, bord=0.2)
    poils = M('poils_papy', '#dcd8d0', var=0.08, vs=40.0, ao=0.6, bord=0.2)
    tweed = tissu('tweed_papy', '#7a6450', bord=0.2)
    bois = M('canne', '#6b4226', var=0.06, vs=8.0, ao=0.4, bord=0.3)
    bouton = M('bouton_papy', '#d8c79a', var=0.0, ao=0.3, bord=0.3)
    V = _mats_visage(M)

    C = Corps()
    C.n('bassin', (0, 0.01, 0.84), (0.15, 0.11))
    C.n('ventre', (0, -0.02, 0.99), (0.155, 0.125))
    C.n('poitrine', (0, -0.04, 1.14), (0.165, 0.12))
    C.n('haut', (0, -0.05, 1.25), (0.12, 0.09))
    C.n('cou', (0, -0.07, 1.31), 0.052)
    C.n('cou_h', (0, -0.09, 1.41), 0.048)
    # bras droit (-x) tendu vers le terrain, index pointé
    C.n('epaule_d', (-0.2, -0.04, 1.235), 0.066)
    C.n('coude_d', (-0.33, -0.2, 1.3), 0.054)
    C.n('poignet_d', (-0.41, -0.44, 1.37), 0.043)
    C.n('paume_d', (-0.43, -0.515, 1.385), 0.06)
    C.n('index_m', (-0.45, -0.59, 1.4), 0.025)
    C.n('index', (-0.465, -0.665, 1.41), 0.021)
    C.n('pouce_d', (-0.395, -0.56, 1.43), 0.023)
    # bras gauche appuyé sur la canne
    C.n('epaule_g', (0.2, -0.04, 1.235), 0.066)
    C.n('coude_g', (0.29, -0.07, 1.02), 0.054)
    C.n('poignet_g', (0.33, -0.19, 0.9), 0.043)
    C.n('poing_g', (0.34, -0.245, 0.88), 0.062)
    # jambes : la droite avancée, genoux marqués
    for s, nom, gy, cy in ((-1, 'd', -0.07, -0.06), (1, 'g', 0.0, 0.035)):
        C.n('hanche_' + nom, (s * 0.09, 0, 0.8), 0.082)
        C.n('cuisse_' + nom, (s * 0.1, gy * 0.5, 0.63), 0.076)
        C.n('genou_' + nom, (s * 0.105, gy, 0.45), 0.066)
        C.n('mollet_' + nom, (s * 0.11, cy + 0.015, 0.3), 0.06)
        C.n('cheville_' + nom, (s * 0.115, cy, 0.085), 0.047)
    C.chaine('gilet', 'bassin', 'ventre', 'poitrine', 'haut')
    C.chaine('chemise', 'haut', 'cou')
    C.chaine('peau', 'cou', 'cou_h')
    for c in 'dg':
        C.chaine('gilet', 'haut', 'epaule_' + c, 'coude_' + c, 'poignet_' + c)
        C.chaine('pantalon', 'bassin', 'hanche_' + c, 'cuisse_' + c, 'genou_' + c, 'mollet_' + c, 'cheville_' + c)
    C.chaine('peau', 'poignet_d', 'paume_d', 'index_m', 'index')
    C.chaine('peau', 'paume_d', 'pouce_d')
    C.chaine('peau', 'poignet_g', 'poing_g')

    def retouche(t, c):
        if t == 'gilet' and c.z < 0.86 and abs(c.x) < 0.2:
            return 'pantalon'                                   # le gilet s'arrête aux hanches
        if t == 'gilet' and c.y < -0.08 and 1.1 < c.z < 1.3 and abs(c.x) < (c.z - 1.1) * 0.3 + 0.008:
            return 'chemise'                                    # encolure en V : chemise visible
        return t

    torse = lambda c: abs(c.x) < 0.22 and 0.75 < c.z < 0.95
    vee = lambda c: c.y < -0.06 and 1.0 < c.z < 1.33 and abs(c.x) < 0.16
    coupes = [(Vector((0, 0, 0.86)), Vector((0, 0, 1)), torse),
              (Vector((0.008, 0, 1.1)), Vector((1, 0, -0.3)), vee),
              (Vector((-0.008, 0, 1.1)), Vector((1, 0, 0.3)), vee)]
    corps = C.construire('papy_corps', P, [pe, gilet, chemise, pantalon],
                         ['peau', 'gilet', 'chemise', 'pantalon'], retouche, coupes, cible=1150)
    O = [corps]
    # boutons du gilet sous le V
    for z in (0.92, 0.99, 1.06):
        c, n = surf(corps, 0.0, z)
        if c is not None:
            O.append(ovo('papy_bouton', c + n * 0.004, (0.013, 0.006, 0.013), bouton, P, n=n, u=6, v=4))
    # chaussures de ville, pointes un peu ouvertes
    O += chaussure('papy_chaussure_d', C.pos[C.noms.index('cheville_d')], 0.29, 0.062, 0.78, cuir, semelle, P, 0.12)
    O += chaussure('papy_chaussure_g', C.pos[C.noms.index('cheville_g')], 0.29, 0.062, 0.78, cuir, semelle, P, -0.15)
    # canne à bec
    O.append(tube('papy_canne', [(0.375, -0.31, 0.0), (0.36, -0.28, 0.45), (0.345, -0.25, 0.86), (0.345, -0.22, 0.95),
                                 (0.345, -0.15, 0.975), (0.345, -0.105, 0.93), (0.345, -0.11, 0.88)],
                  [0.018, 0.017, 0.017, 0.017, 0.017, 0.017, 0.015], bois, P, niv=1))

    # ---- tête (construite autour de l'origine, puis posée et levée : il crie)
    rx, ry, rz = 0.15, 0.155, 0.2
    tete = crane('papy_tete', pe, P, rx, ry, rz, machoire=0.22, joues=0.05, menton=0.09)
    H = [tete]
    for s in (-1, 1):
        H += oeil(P, tete, s * 0.056, 0.03, 0.031, 0.035, V['oeil'], regard=(-0.4, 0.2))
        # sourcils broussailleux froncés (bout intérieur plus bas)
        H.append(tube('papy_sourcil', sur_visage(tete, [(s * 0.022, 0.07), (s * 0.06, 0.088), (s * 0.1, 0.095)], 0.006),
                      [0.017, 0.021, 0.014], poils, P, niv=1))
        H.append(ovo('papy_oreille', (s * rx * 0.97, 0.02, 0.0), (0.022, 0.04, 0.06), pe, P, u=10, v=6,
                     rot=(0, 0, -s * 0.3)))
        # touffes blanches sous la casquette
        H.append(ovo('papy_tempe', (s * rx * 0.9, 0.06, 0.06), (0.04, 0.07, 0.06), poils, P, u=10, v=6))
    H.append(ovo('papy_nuque', (0, ry * 0.85, 0.02), (0.11, 0.05, 0.07), poils, P, u=10, v=6))
    c, n = surf(tete, 0, -0.02)
    H.append(ovo('papy_nez', c + n * 0.022 + Vector((0, 0, -0.01)), (0.034, 0.04, 0.05), nez_m, P, n=n, u=12, v=8))
    # moustache en guidon : relevée aux bouts
    pts = [(-0.125, -0.03), (-0.1, -0.08), (-0.05, -0.075), (0.0, -0.066), (0.05, -0.075), (0.1, -0.08), (0.125, -0.03)]
    mo = sur_visage(tete, pts, 0.012)
    mo[0].y -= 0.02
    mo[-1].y -= 0.02
    H.append(tube('papy_moustache', mo, [0.011, 0.019, 0.024, 0.024, 0.024, 0.019, 0.011], poils, P, niv=1))
    H += bouche(P, tete, -0.128, 0.046, 0.045, V['bouche'])
    # casquette plate : calotte bombée avalée vers l'avant + visière
    cal = ovo('papy_casquette', (0, -0.015, rz * 0.5), (rx * 1.12, ry * 1.16, rz * 0.42), tweed, P, u=18, v=10)
    for vt in cal.data.vertices:
        if vt.co.z < rz * 0.5:
            vt.co.z = rz * 0.5 - (rz * 0.5 - vt.co.z) * 0.55
        if vt.co.y < 0:
            vt.co.z -= 0.025 * (-vt.co.y / ry)                  # pente vers la visière
    H.append(cal)
    H.append(ovo('papy_visiere', (0, -ry * 0.98, rz * 0.43), (rx * 0.82, ry * 0.42, 0.014), tweed, P, u=14, v=6,
                 rot=(-0.22, 0, 0)))
    H.append(ovo('papy_bouton_casq', (0, -0.02, rz * 0.5 + rz * 0.42 * 0.98), (0.016, 0.016, 0.01), tweed, P, u=8, v=4))
    _poser_tete(H, (0, -0.115, 1.55), math.radians(-12), math.radians(-8))
    O += H
    n = budget(O)
    print(f'[personnages] papy : {n} triangles, {len(O)} objets')
    return O


# ================================================================ gamin

def gamin():
    """Petit et rond, maillot violet n°7, les deux bras levés, doigt en mousse, bouche grande ouverte."""
    from zone_test import M, tissu, peau, piece
    try:
        from zone_test import EQUIPES, EQUIPE
        eq = EQUIPES[EQUIPE]
    except Exception:
        eq = dict(corps='#f2612d', accent='#ffd23a', fonce='#b8401c')
    P = 'gamin'
    pe = peau('peau_gamin', '#9a6142')
    joue = peau('joue_gamin', '#b56a52')
    maillot = tissu('maillot_violet', '#7b4fd6', bord=0.18)
    short = tissu('short', '#2c3a5e', bord=0.15)
    chaus = tissu('chaussette_gamin', '#f6f2ea')
    basket = M('basket', '#f4f1ea', var=0.03, ao=0.5, bord=0.4)
    sem = M('semelle_' + str(eq['accent']), eq['accent'], var=0.03, ao=0.4, bord=0.3)
    cheveux = M('cheveux_gamin', '#2a1c16', var=0.12, vs=40.0, ao=0.8, bord=0.25)
    mousse = M('mousse_' + str(eq['accent']), eq['accent'], var=0.05, vs=20, ao=0.5, bord=0.3)
    blanc = tissu('blanc_tissu', '#f6f2ea')
    V = _mats_visage(M)

    C = Corps()
    C.n('bassin', (0, 0, 0.47), (0.15, 0.12))
    C.n('ventre', (0, -0.015, 0.6), (0.19, 0.165))
    C.n('poitrine', (0, -0.005, 0.74), (0.18, 0.145))
    C.n('haut', (0, 0, 0.83), (0.13, 0.1))
    C.n('cou', (0, -0.005, 0.9), 0.058)
    C.n('cou_h', (0, -0.012, 0.97), 0.055)
    for s, c in ((-1, 'd'), (1, 'g')):
        C.n('epaule_' + c, (s * 0.19, 0, 0.82), 0.072)
        C.n('manche_' + c, (s * 0.24, -0.005, 0.9), 0.07)
        C.n('coude_' + c, (s * 0.3, -0.02, 1.0), 0.056)
        C.n('poignet_' + c, (s * 0.36, -0.04, 1.15), 0.046)
        C.n('hanche_' + c, (s * 0.095, 0, 0.44), 0.088)
        C.n('cuisse_' + c, (s * 0.11, -0.01, 0.34), 0.086)
        C.n('genou_' + c, (s * 0.12, -0.03, 0.23), 0.064)
        C.n('mollet_' + c, (s * 0.125, -0.005, 0.155), 0.058)
        C.n('cheville_' + c, (s * 0.13, 0.0, 0.075), 0.046)
    # main gauche ouverte, doigts écartés ; la droite tient le doigt en mousse
    C.n('paume_g', (0.385, -0.05, 1.225), 0.064)
    doigts = [(0.335, 1.32), (0.37, 1.345), (0.41, 1.34), (0.45, 1.31)]
    for i, (x, z) in enumerate(doigts):
        C.n(f'dm{i}', (0.385 + (x - 0.385) * 0.6, -0.055, 1.225 + (z - 1.225) * 0.6), 0.025)
        C.n(f'd{i}', (x, -0.055, z), 0.022)
    C.n('pouce_m', (0.45, -0.07, 1.205), 0.025)
    C.n('pouce', (0.48, -0.08, 1.24), 0.022)
    C.n('poing_d', (-0.37, -0.045, 1.2), 0.055)
    C.chaine('maillot', 'bassin', 'ventre', 'poitrine', 'haut')
    C.chaine('peau', 'haut', 'cou', 'cou_h')
    for c in 'dg':
        C.chaine('maillot', 'haut', 'epaule_' + c, 'manche_' + c)
        C.chaine('peau', 'manche_' + c, 'coude_' + c, 'poignet_' + c)
        C.chaine('short', 'bassin', 'hanche_' + c, 'cuisse_' + c)
        C.chaine('peau', 'cuisse_' + c, 'genou_' + c, 'mollet_' + c)
        C.chaine('chaussette', 'mollet_' + c, 'cheville_' + c)
    C.chaine('peau', 'poignet_g', 'paume_g')
    for i in range(4):
        C.chaine('peau', 'paume_g', f'dm{i}', f'd{i}')
    C.chaine('peau', 'paume_g', 'pouce_m', 'pouce')
    C.chaine('peau', 'poignet_d', 'poing_d')

    def retouche(t, c):
        if t == 'maillot' and c.z < 0.5:
            return 'short'                                      # le maillot tombe sur le short
        if t == 'peau' and 0.7 < c.z < 0.865 and abs(c.x) < 0.13:
            return 'maillot'                                    # encolure ronde, coupée net à z = 0.865
        if t == 'maillot' and c.z > 0.865 and abs(c.x) < 0.11:
            return 'peau'
        return t

    coupes = [(Vector((0, 0, 0.5)), Vector((0, 0, 1)), lambda c: abs(c.x) < 0.24 and 0.4 < c.z < 0.6),
              (Vector((0, 0, 0.865)), Vector((0, 0, 1)), lambda c: abs(c.x) < 0.13 and 0.8 < c.z < 0.93)]
    corps = C.construire('gamin_corps', P, [pe, maillot, short, chaus],
                         ['peau', 'maillot', 'short', 'chaussette'], retouche, coupes, cible=1050)
    O = [corps]
    O.append(numero('gamin_num7', '7', 0.2, blanc, P, corps, 0.0, 0.68))
    O.append(numero('gamin_num7_dos', '7', 0.24, blanc, P, corps, 0.0, 0.69, dos=True))
    O += chaussure('gamin_basket_d', C.pos[C.noms.index('cheville_d')], 0.25, 0.064, 0.85, basket, sem, P, 0.15,
                   h_semelle=0.035)
    O += chaussure('gamin_basket_g', C.pos[C.noms.index('cheville_g')], 0.25, 0.064, 0.85, basket, sem, P, -0.15,
                   h_semelle=0.035)
    # doigt en mousse géant (main droite)
    mo = squelette('gamin_mousse', [
        ((-0.365, -0.05, 1.27), 0.105),                                   # paume
        ((-0.36, -0.045, 1.12), 0.075),                                   # manchon autour du poignet
        ((-0.385, -0.05, 1.39), 0.05), ((-0.4, -0.05, 1.6), 0.052),       # index géant
        ((-0.275, -0.06, 1.3), 0.046), ((-0.25, -0.07, 1.37), 0.04),      # pouce
        ((-0.46, -0.07, 1.34), 0.06), ((-0.44, -0.08, 1.36), 0.055)],     # doigts repliés
        [(0, 1), (0, 2), (2, 3), (0, 4), (4, 5), (0, 6), (6, 7)], [mousse], P, niv=2)
    for vt in mo.data.vertices:                                           # main de mousse plate
        vt.co.y = -0.055 + (vt.co.y + 0.055) * 0.55
    O.append(mo)

    # ---- tête ronde, levée vers le ciel
    rx, ry, rz = 0.172, 0.162, 0.168
    tete = crane('gamin_tete', pe, P, rx, ry, rz, machoire=0.1, joues=0.12, menton=0.03)
    H = [tete]
    for s in (-1, 1):
        H += oeil(P, tete, s * 0.06, 0.012, 0.043, 0.05, V['oeil'], regard=(0.0, 0.35))
        H.append(tube('gamin_sourcil', sur_visage(tete, [(s * 0.028, 0.08), (s * 0.062, 0.096), (s * 0.098, 0.084)], 0.005),
                      [0.012, 0.014, 0.01], cheveux, P, niv=1))
        H.append(ovo('gamin_oreille', (s * rx * 0.97, 0.015, -0.005), (0.026, 0.035, 0.048), pe, P, u=10, v=6,
                     rot=(0, 0, -s * 0.3)))
        c, n = surf(tete, s * 0.1, -0.05)
        H.append(ovo('gamin_joue', c + n * 0.001, (0.03, 0.006, 0.022), joue, P, n=n, u=8, v=5))
    c, n = surf(tete, 0, -0.02)
    H.append(ovo('gamin_nez', c + n * 0.008, (0.026, 0.02, 0.022), pe, P, n=n, u=10, v=6))
    H += bouche(P, tete, -0.088, 0.062, 0.056, V['bouche'])
    # cheveux : coque un peu plus grande que le crâne, rentrée sous la ligne frontale
    ch = crane('gamin_cheveux', cheveux, P, rx * 1.07, ry * 1.08, rz * 1.08, machoire=0.1, joues=0.0, u=16, v=10)
    for vt in ch.data.vertices:
        xn, yn, zn = vt.co.x / rx, vt.co.y / ry, vt.co.z / rz
        lim = 0.58 * max(0.0, -yn) - 0.5 * max(0.0, yn) + 0.06 * abs(xn)
        if zn < lim:
            vt.co *= 0.86
    H.append(ch)
    for i, (x, y, z, dx, dz) in enumerate([(-0.06, -0.09, 0.15, -0.03, 0.06), (0.0, -0.1, 0.16, 0.0, 0.07),
                                            (0.06, -0.09, 0.15, 0.04, 0.06), (0.02, 0.0, 0.18, 0.01, 0.07)]):
        H.append(tube('gamin_meche', [(x, y, z), (x + dx, y - 0.03, z + dz)], [0.05, 0.012], cheveux, P, niv=1))
    _poser_tete(H, (0, -0.02, 1.085), math.radians(-10))
    O += H
    n = budget(O)
    print(f'[personnages] gamin : {n} triangles, {len(O)} objets')
    return O
