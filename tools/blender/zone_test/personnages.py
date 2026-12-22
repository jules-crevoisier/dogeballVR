# -*- coding: utf-8 -*-
"""Les deux voisins du terrain d'essai : papy et gamin.

Gabarit commun (style « jeu stylisé commercial », vers Fortnite / Knockout City) :
  - grosse tête (≈ 1/3 de la hauteur du gamin, ≈ 1/4 de celle du papy), mains et chaussures ×1,4 ;
  - membres effilés : épais à l'épaule et à la cuisse, fins au poignet et à la cheville, avec
    un avant-bras et un mollet marqués ;
  - corps continu (squelette de sommets + Skin + Subdivision, puis Decimate) ;
  - vêtements = COQUES séparées un peu plus grandes que le corps, ouvertes aux manches, au col
    et aux ourlets, bordées d'un bourrelet roulé (côte) : la limite peau / tissu est une vraie
    marche géométrique, les couleurs restent franches dans l'atlas cuit ;
    la partie du corps cachée sous les coques est supprimée (triangles économisés) ;
  - visage intégré : yeux enfoncés avec iris, pupille, reflet et paupière supérieure couleur
    peau ; sourcils épais ; bouche creuse cerclée de lèvres en relief.

Chaque fonction construit son personnage debout à l'origine, face à -Y (Z en haut), et
renvoie la liste des objets maillés créés, tous marqués piece(o, 'papy' | 'gamin').
Les aides de matière viennent de zone_test (import paresseux, dans les fonctions).
"""
import bpy, bmesh, math
from mathutils import Vector, Matrix, Euler, kdtree

BUDGET_TRIS = 5500          # par personnage, après décimation (plafond 4k)
# morceaux jamais redécimés par budget() : corps, coques et bourrelets (déjà allégés à la
# construction ; les redécimer dentelle les ourlets et facette les manches)
PROTEGES = ('_corps', '_gilet', '_pantalon', '_maillot', '_short', '_cote', '_col', '_bord', '_chaussette', '_levres')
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


def _decimer(o, cible):
    _modif(o, 'TRIANGULATE')
    _figer(o)
    if tris(o) > cible:
        _modif(o, 'DECIMATE', ratio=cible / tris(o), use_collapse_triangulate=True)
        _figer(o)
    return o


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
    """Ellipsoïde ; si n est donné, son axe -Y local est aligné sur la normale n (posé sur une surface).
    rot : rotation locale après l'alignement (rot[1] = roulis autour de la normale)."""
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


# ---------------------------------------------------------------- bourrelets (ourlets, col, lèvres)

def _reechant(pts, nos, k):
    """Rééchantillonne une boucle fermée en k points réguliers, puis la lisse un peu."""
    N = len(pts)
    L = [0.0]
    for i in range(N):
        L.append(L[-1] + (pts[(i + 1) % N] - pts[i]).length)
    tot, j, P_, N_ = L[-1], 0, [], []
    for s in range(k):
        t = tot * s / k
        while j < N - 1 and L[j + 1] < t:
            j += 1
        f = (t - L[j]) / max(1e-9, L[j + 1] - L[j])
        P_.append(pts[j].lerp(pts[(j + 1) % N], f))
        n = nos[j].lerp(nos[(j + 1) % N], f)
        N_.append(n.normalized() if n.length > 1e-6 else nos[j].copy())
    # lissage fort (les bords tranchés après décimation sont dentelés), puis remise à l'échelle
    # autour du centre pour ne pas rétrécir la boucle
    ctr = sum(P_, Vector()) / k
    r0 = sum((p - ctr).length for p in P_) / k
    for _ in range(6):
        P_ = [(P_[i - 1] + P_[i] * 2 + P_[(i + 1) % k]) / 4 for i in range(k)]
        N_ = [(N_[i - 1] + N_[i] * 2 + N_[(i + 1) % k]).normalized() for i in range(k)]
    r1 = sum((p - ctr).length for p in P_) / k
    P_ = [ctr + (p - ctr) * (r0 / max(1e-6, r1)) for p in P_]
    return P_, N_


def ourlet(nom, boucle, r, m, P, pas=0.05, v=4, sortie=0.35, kmin=8, kmax=18):
    """Bourrelet roulé (tore irrégulier) le long d'une boucle fermée [(point, normale sortante)]."""
    pts = [p for p, n in boucle]
    nos = [n for p, n in boucle]
    lg = sum((pts[(i + 1) % len(pts)] - pts[i]).length for i in range(len(pts)))
    k = max(kmin, min(kmax, int(lg / pas)))
    P_, N_ = _reechant(pts, nos, k)
    vs, fs = [], []
    for i in range(k):
        t = (P_[(i + 1) % k] - P_[i - 1]).normalized()
        b = t.cross(N_[i]).normalized()
        n2 = b.cross(t).normalized()
        c = P_[i] + n2 * r * sortie
        for j in range(v):
            a = 2 * math.pi * j / v
            vs.append(c + (n2 * math.cos(a) + b * math.sin(a)) * r)
    for i in range(k):
        for j in range(v):
            i2, j2 = (i + 1) % k, (j + 1) % v
            fs.append((i * v + j, i * v + j2, i2 * v + j2, i2 * v + j))
    me = bpy.data.meshes.new(nom)
    me.from_pydata(vs, [], fs)
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    _lisse(me)
    return _lier(nom, me, [m], P)


def cercle(co, ax, R, n=16):
    """Boucle circulaire [(point, normale radiale)] autour de l'axe ax."""
    ax = Vector(ax).normalized()
    u = ax.orthogonal().normalized()
    w = ax.cross(u).normalized()
    B = []
    for i in range(n):
        a = 2 * math.pi * i / n
        d = u * math.cos(a) + w * math.sin(a)
        B.append((Vector(co) + d * R, d))
    return B


def bords(o):
    """Boucles de bord ouvertes d'un maillage : [[(co, normale)], ...]."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.normal_update()
    adj = {}
    for e in bm.edges:
        if len(e.link_faces) == 1:
            a, b = e.verts
            adj.setdefault(a.index, []).append(b.index)
            adj.setdefault(b.index, []).append(a.index)
    co = {v.index: (v.co.copy(), v.normal.copy()) for v in bm.verts}
    bm.free()
    vus, boucles = set(), []
    for s in adj:
        if s in vus:
            continue
        L, cur = [s], s
        vus.add(s)
        while True:
            nx = [n for n in adj[cur] if n not in vus]
            if not nx:
                break
            cur = nx[0]
            vus.add(cur)
            L.append(cur)
        if len(L) >= 6:
            boucles.append([co[i] for i in L])
    return boucles


# ---------------------------------------------------------------- visage

def oeil(P, tete, x, z, l, h, mats, m_peau, regard=(0.0, 0.0), paupiere=0.25, roulis=0.0):
    """Œil enfoncé dans l'orbite : blanc, iris, pupille, reflet, paupière supérieure couleur peau.
    paupiere : part (0..1) du haut de l'œil couverte ; roulis : inclinaison de la paupière (colère)."""
    blanc, iris, pup, reflet = mats
    c, n = surf(tete, x, z)
    haut = Vector((0, 0, 1))
    O = [ovo(f'{P}_oeil', c - n * 0.012, (l, 0.032, h), blanc, P, n=n, u=12, v=7)]
    ri = min(l, h) * 0.66
    ci = c + n * 0.012 + Vector((regard[0] * l * 0.3, 0, regard[1] * h * 0.3))
    O.append(ovo(f'{P}_iris', ci, (ri, 0.008, ri * 1.06), iris, P, n=n, u=10, v=5))
    O.append(ovo(f'{P}_pupille', ci + n * 0.004, (ri * 0.52, 0.007, ri * 0.55), pup, P, n=n, u=8, v=4))
    O.append(ovo(f'{P}_reflet', ci + n * 0.009 + Vector((ri * 0.32, 0, ri * 0.38)), (ri * 0.26, 0.004, ri * 0.26),
                 reflet, P, n=n, u=6, v=3))
    if paupiere is None:
        return O
    O.append(ovo(f'{P}_paupiere', c - n * 0.014 + haut * h * (1.6 - 2 * paupiere), (l * 1.18, 0.04, h * 0.62),
                 m_peau, P, n=n, rot=(0, roulis, 0), u=10, v=6))
    return O


def bouche(P, tete, z, l, h, mats, m_levre, r_levre, x=0.0):
    """Bouche grande ouverte et creuse : fond sombre enfoncé, dents en haut, langue en bas,
    cerclée d'un bourrelet de lèvres qui lui donne de la profondeur."""
    fond, dents, langue = mats
    c, n = surf(tete, x, z)
    haut = Vector((0, 0, 1))
    O = [ovo(f'{P}_bouche', c - n * 0.02, (l, 0.028, h), fond, P, n=n, u=10, v=6)]
    O.append(ovo(f'{P}_dents', c - n * 0.004 + haut * h * 0.5, (l * 0.62, 0.014, h * 0.2), dents, P, n=n, u=8, v=5))
    O.append(ovo(f'{P}_langue', c - n * 0.006 - haut * h * 0.42, (l * 0.55, 0.014, h * 0.34), langue, P, n=n,
                 u=8, v=5))
    B = []
    for i in range(18):
        a = 2 * math.pi * i / 18
        p, nn = surf(tete, x + math.cos(a) * l * 0.74, z + math.sin(a) * h * 0.74)
        if p is not None:
            B.append((p, nn))
    O.append(ourlet(f'{P}_levres', B, r_levre, m_levre, P, pas=0.012, v=4, sortie=0.2, kmin=12, kmax=14))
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
        _decimer(o, 150)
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
    cu.resolution_u = 2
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


# ================================================================ corps continu + coques de vêtements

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

    def p(s, nom):
        return s.pos[s.noms.index(nom)]

    def construire(s, nom, P, mats, ordre, retouche=None, cible=1000):
        """Corps nu étiqueté (emplacements de matière dans l'ordre `ordre`). Les étiquettes servent
        à savoir quelles faces les coques cachent (supprimées ensuite par vider())."""
        o = squelette(nom, list(zip(s.pos, s.r)), s.ar, mats, P, niv=2, lissage=0.6)
        _decimer(o, cible)
        # coupes nettes aux nœuds où l'étiquette change (chaussette, col...)
        auto = []
        for i in range(len(s.noms)):
            inc = [(k, a, b) for k, (a, b) in enumerate(s.ar) if i in (a, b)]
            if len(inc) != 2 or s.tags[inc[0][0]] == s.tags[inc[1][0]]:
                continue
            (k0, a0, b0), (k1, a1, b1) = inc
            avant = a0 if b0 == i else b0
            apres = a1 if b1 == i else b1
            d = (s.pos[apres] - s.pos[avant]).normalized()
            co, rr = s.pos[i].copy(), max(s.r[i]) * 2.0
            auto.append((co, d, (lambda c, co=co, rr=rr: (c - co).length < rr), s.tags[k0], s.tags[k1]))
        bm = bmesh.new()
        bm.from_mesh(o.data)
        for co, no, filtre, _, _ in auto:
            fs = [f for f in bm.faces if filtre(f.calc_center_median())]
            if fs:
                es = list({e for f in fs for e in f.edges})
                vs = list({v for f in fs for v in f.verts})
                bmesh.ops.bisect_plane(bm, geom=vs + es + fs, plane_co=co, plane_no=no)
        bm.to_mesh(o.data)
        bm.free()
        segs = [(s.pos[i], s.pos[j], sum(s.r[i]) / 2, sum(s.r[j]) / 2, t) for (i, j), t in zip(s.ar, s.tags)]
        idx = {t: k for k, t in enumerate(ordre)}
        for p in o.data.polygons:
            c = p.center
            best = None
            for a, b, ra, rb, t in segs:
                ab = b - a
                u = max(0.0, min(1.0, (c - a).dot(ab) / ab.length_squared))
                d = (c - (a + ab * u)).length - (ra + (rb - ra) * u)
                if best is None or d < best[0]:
                    best = (d, t)
            t = best[1]
            for co, no, filtre, t0, t1 in auto:
                if t in (t0, t1) and filtre(c):
                    t = t1 if (c - co).dot(no) > 0 else t0
                    break
            t = retouche(t, c) if retouche else t
            p.material_index = idx[t]
        _lisse(o.data)
        return o

    def coque(s, nom, P, m, chaines, rayon, coupes=(), retire=None, cible=650):
        """Vêtement : coque lisse autour d'une partie du squelette, ouverte par des coupes.
        rayon(nom_noeud, (rx, ry)) -> rayon de la coque ;
        coupes : (noeud_a, noeud_b, decal) = coupe perpendiculaire au membre a->b, côté b retiré,
                 ou (co, normale, filtre[, retirer]) = plan explicite, côté normale retiré dans le
                 filtre (retirer=False : simple tranche, pour un bord net découpé par `retire`) ;
        retire(c) : faces supplémentaires à retirer (encolure en V...)."""
        noms = []
        for ch in chaines:
            for n_ in ch:
                if n_ not in noms:
                    noms.append(n_)
        R = {n_: _r2(rayon(n_, s.r[s.noms.index(n_)])) for n_ in noms}
        # une chaîne Skin par morceau (torse, manches...) puis fusion : le nœud de branchement
        # d'une coque (épaules alignées) fait planter le Skin de Blender 4.2 ; les manches
        # entrent dans le torse comme des manches montées.
        vs, fs = [], []
        for ch in chaines:
            t = squelette(nom + '_tmp', [(s.p(n_), R[n_]) for n_ in ch], [(i, i + 1) for i in range(len(ch) - 1)],
                          [], P, niv=2)
            k = len(vs)
            vs += [v.co.copy() for v in t.data.vertices]
            fs += [tuple(i + k for i in p_.vertices) for p_ in t.data.polygons]
            me_t = t.data
            bpy.data.objects.remove(t)
            bpy.data.meshes.remove(me_t)
        me = bpy.data.meshes.new(nom)
        me.from_pydata(vs, [], fs)
        o = _lier(nom, me, [m], P)
        _decimer(o, cible)
        plans = []
        for cp in coupes:
            if isinstance(cp[0], str):
                a, b, d = cp
                no = (s.p(b) - s.p(a)).normalized()
                co = s.p(a) + no * d
                rr = max(max(R[a]), max(R[b])) * 1.7

                def filtre(c, co=co, no=no, rr=rr):
                    v = c - co
                    ax = v.dot(no)
                    return ax > -rr and (v - no * ax).length < rr
                plans.append((co, no, filtre, True))
            else:
                plans.append((Vector(cp[0]), Vector(cp[1]).normalized(), cp[2], cp[3] if len(cp) > 3 else True))
        bm = bmesh.new()
        bm.from_mesh(o.data)
        for co, no, filtre, _ in plans:
            fs = [f for f in bm.faces if filtre(f.calc_center_median())]
            if fs:
                es = list({e for f in fs for e in f.edges})
                vs = list({v for f in fs for v in f.verts})
                bmesh.ops.bisect_plane(bm, geom=vs + es + fs, plane_co=co, plane_no=no)
        mort = []
        for f in bm.faces:
            c = f.calc_center_median()
            if any(sup and fl(c) and (c - co).dot(no) > 0 for co, no, fl, sup in plans) or (retire and retire(c)):
                mort.append(f)
        bmesh.ops.delete(bm, geom=mort, context='FACES')
        bm.to_mesh(o.data)
        bm.free()
        _lisse(o.data)
        return o


def vider(corps, mats_caches, coques, seuil=0.05):
    """Supprime du corps les faces cachées sous les coques (loin de leurs bords ouverts)."""
    pts = [p for c in coques for b in bords(c) for p, n in b]
    kd = kdtree.KDTree(max(1, len(pts)))
    for i, p in enumerate(pts):
        kd.insert(p, i)
    kd.balance()
    bm = bmesh.new()
    bm.from_mesh(corps.data)
    mort = [f for f in bm.faces if f.material_index in mats_caches
            and (not pts or kd.find(f.calc_center_median())[2] > seuil)]
    bmesh.ops.delete(bm, geom=mort, context='FACES')
    bm.to_mesh(corps.data)
    bm.free()
    _lisse(corps.data)


def ourlets(nom, coque, r, m, P, garde=lambda c: True, **kw):
    """Un bourrelet sur chaque bord ouvert de la coque (garde(centre) filtre les bords cachés)."""
    O = []
    for b in bords(coque):
        ctr = sum((p for p, n in b), Vector()) / len(b)
        if garde(ctr):
            O.append(ourlet(nom, b, r, m, P, **kw))
    return O


def budget(objs, maxi=BUDGET_TRIS):
    """Décime les gros morceaux jusqu'au budget de triangles du personnage."""
    for o in objs:                                     # tout en triangles pour un compte exact
        _modif(o, 'TRIANGULATE')
        _figer(o)
    tot = sum(tris(o) for o in objs)
    if tot <= maxi:
        return tot
    for _ in range(4):                                 # la décimation n'atteint pas le ratio exact
        tot = sum(tris(o) for o in objs)
        gros = [o for o in objs if tris(o) > 60 and not any(k in o.name for k in PROTEGES)]
        sg = sum(tris(o) for o in gros)
        if tot <= maxi or not sg:
            break
        ratio = max(0.55, 1 - (tot - maxi) / sg * 1.05)
        for o in gros:
            _modif(o, 'DECIMATE', ratio=ratio, use_collapse_triangulate=True)
            _figer(o)
    for o in objs:                                     # ombrage lisse : plus de facettes à la cuisson
        _lisse(o.data)
        _modif(o, 'WEIGHTED_NORMAL', weight=50, keep_sharp=False)
        _figer(o)
    return sum(tris(o) for o in objs)


def _poser_tete(objs, centre, inclinaison, tourne=0.0, echelle=1.15):
    """Pose la tête ; échelle 1,15 : têtes plus grosses, lisibles à 10 m (le bas s'enfonce un peu dans le cou)."""
    T = (Matrix.Translation(Vector(centre) + Vector((0, 0, 0.012))) @ Matrix.Rotation(tourne, 4, 'Z')
         @ Matrix.Rotation(inclinaison, 4, 'X') @ Matrix.Scale(echelle, 4))
    for o in objs:
        o.data.transform(T)
        o.data.update()


def _mats_visage(M, iris):
    return dict(
        oeil=(M('oeil', '#fbfaf6', var=0.0, ao=0.3, bord=0.0), M('iris_' + iris, iris, var=0.0, ao=0.0, bord=0.0),
              M('pupille', '#141010', var=0.0, ao=0.0, bord=0.0), M('reflet_oeil', '#ffffff', var=0.0, ao=0.0, bord=0.0)),
        bouche=(M('bouche', '#3a1012', var=0.0, ao=0.2, bord=0.0), M('dents', '#fbf8f0', var=0.0, ao=0.2, bord=0.0),
                M('langue', '#d0565a', var=0.0, ao=0.3, bord=0.0)))


# ================================================================ papy

def papy():
    """Grand et sec, casquette plate, moustache en guidon, gilet moutarde, canne ; il pointe le terrain et crie."""
    from zone_test import M, tissu, peau, piece
    P = 'papy'
    pe = peau('peau_papy', '#e0a184')
    nez_m = peau('nez_papy', '#d98272')
    levre = peau('levre_papy', '#b8675c')
    # gilet moutarde : se détache de la porte vert foncé ; pantalon gris clair, plus clair que la porte
    gilet = tissu('gilet_papy', '#d9a43a', bord=0.16)
    cote = tissu('cote_gilet_papy', '#b5821f', bord=0.1)
    chemise = tissu('chemise_papy', '#ece6d8')
    pantalon = tissu('pantalon_papy', '#9a958a', bord=0.1)
    cuir = M('cuir_papy', '#5a3522', var=0.05, ao=0.5, bord=0.35)
    semelle = M('semelle_papy', '#2a2220', var=0.02, ao=0.3, bord=0.2)
    poils = M('poils_papy', '#dcd8d0', var=0.08, vs=40.0, ao=0.6, bord=0.2)
    tweed = tissu('tweed_papy', '#7a6450', bord=0.2)
    bois = M('canne', '#6b4226', var=0.06, vs=8.0, ao=0.4, bord=0.3)
    bouton = M('bouton_papy', '#6b4a2a', var=0.0, ao=0.3, bord=0.3)
    V = _mats_visage(M, '#5a7a96')

    C = Corps()
    C.n('bassin', (0, 0.01, 0.84), (0.15, 0.11))
    C.n('ventre', (0, -0.02, 0.99), (0.155, 0.125))
    C.n('poitrine', (0, -0.04, 1.14), (0.165, 0.12))
    C.n('haut', (0, -0.05, 1.25), (0.12, 0.09))
    C.n('cou', (0, -0.07, 1.31), 0.05)
    C.n('cou_h', (0, -0.09, 1.42), 0.046)
    # bras droit (-x) tendu vers le terrain, index pointé ; biceps, coude fin, avant-bras, poignet fin
    C.n('epaule_d', (-0.2, -0.04, 1.235), 0.074)
    C.n('bras_d', (-0.265, -0.12, 1.265), 0.064)
    C.n('coude_d', (-0.33, -0.2, 1.3), 0.048)
    C.n('avbras_d', (-0.36, -0.28, 1.322), 0.052)
    C.n('poignet_d', (-0.41, -0.44, 1.37), 0.034)
    C.n('paume_d', (-0.44, -0.535, 1.39), 0.094)          # mains ×1,2 (retouche v11)
    C.n('repli_d', (-0.45, -0.585, 1.35), 0.05)                 # doigts repliés
    C.n('index_m', (-0.462, -0.64, 1.405), 0.032)
    C.n('index', (-0.48, -0.735, 1.42), 0.027)
    C.n('pouce_d', (-0.385, -0.585, 1.45), 0.03)
    # bras gauche appuyé sur la canne
    C.n('epaule_g', (0.2, -0.04, 1.235), 0.074)
    C.n('bras_g', (0.25, -0.055, 1.13), 0.064)
    C.n('coude_g', (0.29, -0.07, 1.02), 0.048)
    C.n('avbras_g', (0.305, -0.11, 0.975), 0.052)
    C.n('poignet_g', (0.33, -0.19, 0.905), 0.034)
    C.n('poing_g', (0.34, -0.25, 0.88), 0.08)
    # jambes : la droite avancée, cuisse épaisse, genou fin, mollet marqué, cheville fine
    for s, nom, gy, cy in ((-1, 'd', -0.07, -0.06), (1, 'g', 0.0, 0.035)):
        C.n('hanche_' + nom, (s * 0.09, 0, 0.8), 0.095)
        C.n('cuisse_' + nom, (s * 0.1, gy * 0.5, 0.63), 0.086)
        C.n('genou_' + nom, (s * 0.105, gy, 0.45), 0.06)
        C.n('mollet_' + nom, (s * 0.11, cy + 0.02, 0.3), 0.064)
        C.n('cheville_' + nom, (s * 0.115, cy, 0.085), 0.04)
    C.chaine('gilet', 'bassin', 'ventre', 'poitrine', 'haut')
    C.chaine('chemise', 'haut', 'cou')
    C.chaine('peau', 'cou', 'cou_h')
    for c in 'dg':
        C.chaine('gilet', 'haut', 'epaule_' + c, 'bras_' + c, 'coude_' + c, 'avbras_' + c, 'poignet_' + c)
        C.chaine('pantalon', 'bassin', 'hanche_' + c, 'cuisse_' + c, 'genou_' + c, 'mollet_' + c, 'cheville_' + c)
    C.chaine('peau', 'poignet_d', 'paume_d', 'index_m', 'index')
    C.chaine('peau', 'paume_d', 'pouce_d')
    C.chaine('peau', 'paume_d', 'repli_d')
    C.chaine('peau', 'poignet_g', 'poing_g')

    def retouche(t, c):
        if t == 'gilet' and c.z < 0.86 and abs(c.x) < 0.2:
            return 'pantalon'
        if t == 'gilet' and c.y < -0.04 and c.z > 1.06 and abs(c.x) < (c.z - 1.06) * 0.42 + 0.02:
            return 'chemise'                                    # sous l'encolure en V (plus large que le V)
        return t

    corps = C.construire('papy_corps', P, [pe, gilet, chemise, pantalon],
                         ['peau', 'gilet', 'chemise', 'pantalon'], retouche, cible=800)

    # ---- coques : gilet (V, manches longues, côtes) et pantalon droit
    vee = lambda c: c.y < -0.02 and 1.0 < c.z < 1.42 and abs(c.x) < 0.17
    cou = lambda c: c.z > 1.2 and math.hypot(c.x, c.y + 0.06) < 0.085
    tg = C.coque('papy_gilet', P, gilet,
                 [['bassin', 'ventre', 'poitrine', 'haut', 'cou']] +
                 [['poitrine', 'epaule_' + c, 'bras_' + c, 'coude_' + c, 'avbras_' + c, 'poignet_' + c,
                   'paume_d' if c == 'd' else 'poing_g'] for c in 'dg'],
                 lambda n_, r: (r[0] * 1.08 + 0.014, r[1] * 1.08 + 0.014),
                 coupes=[('poignet_d', 'paume_d', 0.0), ('poignet_g', 'poing_g', 0.0),
                         ((0, 0, 0.86), (0, 0, -1), lambda c: abs(c.x) < 0.26 and c.z < 0.95),
                         ((0, 0, 1.31), (0, 0, 1), cou),
                         ((0.008, 0, 1.09), (1, 0, -0.33), vee, False),
                         ((-0.008, 0, 1.09), (-1, 0, -0.33), vee, False)],
                 retire=lambda c: vee(c) and c.z > 1.09 and abs(c.x) < (c.z - 1.09) * 0.33 + 0.008,
                 cible=650)
    jambes = lambda n_, r: ((r[0] * 1.04 + 0.006, r[1] * 1.04 + 0.006) if n_ in ('bassin', 'ventre')
                            else (r[0] * 1.05 + 0.022, r[1] * 1.05 + 0.022))
    tp = C.coque('papy_pantalon', P, pantalon,
                 [['ventre', 'bassin', 'hanche_' + c, 'cuisse_' + c, 'genou_' + c, 'mollet_' + c, 'cheville_' + c]
                  for c in 'dg'], jambes,
                 coupes=[((0, 0, 0.93), (0, 0, 1), lambda c: abs(c.x) < 0.25 and c.z > 0.85)], cible=420)
    vider(corps, {1, 3}, [tg, tp])
    O = [corps, tg, tp]
    O += ourlets('papy_cote', tg, 0.015, cote, P)
    O.append(ourlet('papy_col', cercle(C.p('cou') + Vector((0, 0, 0.012)), C.p('cou_h') - C.p('haut'), 0.056),
                    0.017, chemise, P))
    for z in (0.93, 1.0, 1.07):                                  # boutons sous le V
        c, n = surf(tg, 0.0, z)
        if c is not None:
            O.append(ovo('papy_bouton', c + n * 0.004, (0.016, 0.007, 0.016), bouton, P, n=n, u=8, v=4))
    O += chaussure('papy_chaussure_d', C.p('cheville_d'), 0.43, 0.097, 0.74, cuir, semelle, P, 0.12)
    O += chaussure('papy_chaussure_g', C.p('cheville_g'), 0.43, 0.097, 0.74, cuir, semelle, P, -0.15)
    # canne à bec
    O.append(tube('papy_canne', [(0.375, -0.31, 0.0), (0.36, -0.28, 0.45), (0.345, -0.25, 0.86), (0.345, -0.22, 0.95),
                                 (0.345, -0.15, 0.975), (0.345, -0.105, 0.93), (0.345, -0.11, 0.88)],
                  [0.018, 0.017, 0.017, 0.017, 0.017, 0.017, 0.015], bois, P, niv=1))

    # ---- tête (≈ 1/4 de la hauteur), construite autour de l'origine puis posée et levée : il crie
    rx, ry, rz = 0.168, 0.17, 0.218
    tete = crane('papy_tete', pe, P, rx, ry, rz, machoire=0.22, joues=0.05, menton=0.09, u=20, v=13)
    H = [tete]
    for s in (-1, 1):
        H += oeil(P, tete, s * 0.066, 0.036, 0.05, 0.056, V['oeil'], pe, regard=(-0.4, 0.15),
                  paupiere=0.42, roulis=-s * 0.3)
        # sourcils broussailleux froncés (bout intérieur plus bas, bien épais)
        H.append(tube('papy_sourcil', sur_visage(tete, [(s * 0.02, 0.078), (s * 0.066, 0.104), (s * 0.118, 0.106)], 0.01),
                      [0.022, 0.029, 0.019], poils, P, niv=1))
        H.append(ovo('papy_oreille', (s * rx * 0.97, 0.02, 0.0), (0.024, 0.044, 0.066), pe, P, u=10, v=6,
                     rot=(0, 0, -s * 0.3)))
        H.append(ovo('papy_tempe', (s * rx * 0.9, 0.06, 0.06), (0.044, 0.075, 0.065), poils, P, u=10, v=6))
    H.append(ovo('papy_nuque', (0, ry * 0.85, 0.02), (0.12, 0.055, 0.075), poils, P, u=10, v=6))
    c, n = surf(tete, 0, -0.022)
    H.append(ovo('papy_nez', c + n * 0.024 + Vector((0, 0, -0.01)), (0.038, 0.044, 0.056), nez_m, P, n=n, u=12, v=8))
    # moustache en guidon : relevée aux bouts
    pts = [(-0.138, -0.035), (-0.11, -0.088), (-0.055, -0.083), (0.0, -0.073), (0.055, -0.083), (0.11, -0.088),
           (0.138, -0.035)]
    mo = sur_visage(tete, pts, 0.014)
    mo[0].y -= 0.02
    mo[-1].y -= 0.02
    H.append(tube('papy_moustache', mo, [0.012, 0.021, 0.026, 0.026, 0.026, 0.021, 0.012], poils, P, niv=1))
    H += bouche(P, tete, -0.142, 0.05, 0.05, V['bouche'], levre, 0.011)
    # casquette plate : calotte bombée avalée vers l'avant + visière
    cal = ovo('papy_casquette', (0, -0.015, rz * 0.5), (rx * 1.12, ry * 1.16, rz * 0.42), tweed, P, u=18, v=10)
    for vt in cal.data.vertices:
        if vt.co.z < rz * 0.5:
            vt.co.z = rz * 0.5 - (rz * 0.5 - vt.co.z) * 0.55
        if vt.co.y < 0:
            vt.co.z -= 0.025 * (-vt.co.y / ry)
    H.append(cal)
    H.append(ovo('papy_visiere', (0, -ry * 0.98, rz * 0.43), (rx * 0.82, ry * 0.42, 0.014), tweed, P, u=14, v=6,
                 rot=(-0.22, 0, 0)))
    H.append(ovo('papy_bouton_casq', (0, -0.02, rz * 0.5 + rz * 0.42 * 0.98), (0.016, 0.016, 0.01), tweed, P, u=8, v=4))
    _poser_tete(H, (0, -0.115, 1.585), math.radians(-12), math.radians(-8))
    O += H
    n = budget(O)
    print(f'[personnages] papy : {n} triangles, {len(O)} objets')
    print('  ', sorted(((tris(o), o.name) for o in O), reverse=True)[:12])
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
    joue = peau('joue_gamin', '#a8644e')
    levre = peau('levre_gamin', '#6e3528')
    maillot = tissu('maillot_violet', '#a37cf2', bord=0.18)
    bord_m = tissu('bord_maillot', '#4e2f9e', bord=0.1)
    short = tissu('short', '#3f5fa8', bord=0.15)
    chaus = tissu('chaussette_gamin', '#f6f2ea')
    basket = M('basket', '#f4f1ea', var=0.03, ao=0.5, bord=0.4)
    sem = M('semelle_' + str(eq['accent']), eq['accent'], var=0.03, ao=0.4, bord=0.3)
    cheveux = M('cheveux_gamin', '#2a1c16', var=0.12, vs=40.0, ao=0.8, bord=0.25)
    mousse = M('mousse_' + str(eq['accent']), eq['accent'], var=0.05, vs=20, ao=0.5, bord=0.3)
    blanc = tissu('blanc_tissu', '#f6f2ea')
    V = _mats_visage(M, '#4a2c1c')

    C = Corps()
    C.n('bassin', (0, 0, 0.47), (0.15, 0.12))
    C.n('ventre', (0, -0.015, 0.6), (0.185, 0.16))
    C.n('poitrine', (0, -0.005, 0.74), (0.18, 0.145))
    C.n('haut', (0, 0, 0.83), (0.13, 0.1))
    C.n('cou', (0, -0.005, 0.9), 0.056)
    C.n('cou_h', (0, -0.012, 0.98), 0.054)
    for s, c in ((-1, 'd'), (1, 'g')):
        C.n('epaule_' + c, (s * 0.19, 0, 0.82), 0.078)
        C.n('manche_' + c, (s * 0.245, -0.005, 0.9), 0.066)
        C.n('coude_' + c, (s * 0.3, -0.02, 1.0), 0.046)
        C.n('avbras_' + c, (s * 0.318, -0.026, 1.055), 0.05)
        C.n('poignet_' + c, (s * 0.36, -0.04, 1.17), 0.037)
        C.n('hanche_' + c, (s * 0.095, 0, 0.44), 0.095)
        C.n('cuisse_' + c, (s * 0.11, -0.01, 0.34), 0.088)
        C.n('genou_' + c, (s * 0.12, -0.03, 0.23), 0.056)
        C.n('mollet_' + c, (s * 0.125, 0.0, 0.165), 0.062)
        C.n('cheville_' + c, (s * 0.13, 0.0, 0.075), 0.04)
    # main gauche ouverte (×1,4), doigts écartés ; la droite tient le doigt en mousse
    C.n('paume_g', (0.39, -0.05, 1.25), 0.098)
    doigts = [(0.325, 1.375), (0.37, 1.405), (0.42, 1.4), (0.47, 1.36)]
    for i, (x, z) in enumerate(doigts):
        C.n(f'dm{i}', (0.39 + (x - 0.39) * 0.55, -0.055, 1.25 + (z - 1.25) * 0.55), 0.033)
        C.n(f'd{i}', (x, -0.055, z), 0.029)
    C.n('pouce_m', (0.465, -0.07, 1.225), 0.033)
    C.n('pouce', (0.505, -0.085, 1.27), 0.029)
    C.n('poing_d', (-0.375, -0.045, 1.22), 0.07)
    C.chaine('maillot', 'bassin', 'ventre', 'poitrine', 'haut')
    C.chaine('peau', 'haut', 'cou', 'cou_h')
    for c in 'dg':
        C.chaine('maillot', 'haut', 'epaule_' + c, 'manche_' + c)
        C.chaine('peau', 'manche_' + c, 'coude_' + c, 'avbras_' + c, 'poignet_' + c)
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
            return 'short'
        if t == 'peau' and 0.7 < c.z < 0.865 and abs(c.x) < 0.13:
            return 'maillot'
        if t == 'maillot' and c.z > 0.865 and abs(c.x) < 0.11:
            return 'peau'
        if t == 'maillot' and abs(c.x) > 0.2:          # bras sous la manche ample : peau, pas de violet qui dépasse
            return 'peau'
        return t

    corps = C.construire('gamin_corps', P, [pe, maillot, short, chaus],
                         ['peau', 'maillot', 'short', 'chaussette'], retouche, cible=800)

    # ---- coques : maillot ample à manches courtes, short large de basket
    def r_maillot(n_, r):
        k = 1.18 if n_ == 'bassin' else 1.1
        return (r[0] * k + 0.012, r[1] * k + 0.012)
    tm = C.coque('gamin_maillot', P, maillot,
                 [['bassin', 'ventre', 'poitrine', 'haut', 'cou']] +
                 [['poitrine', 'epaule_' + c, 'manche_' + c, 'coude_' + c] for c in 'dg'], r_maillot,
                 coupes=[('manche_d', 'coude_d', 0.0), ('manche_g', 'coude_g', 0.0),
                         ((0, 0, 0.46), (0, 0, -1), lambda c: abs(c.x) < 0.3 and c.z < 0.62),
                         ((0, 0, 0.87), (0, 0, 1), lambda c: c.z > 0.8 and math.hypot(c.x, c.y) < 0.13)],
                 cible=560)
    r_short = lambda n_, r: ((r[0] * 1.03 + 0.004, r[1] * 1.03 + 0.004) if n_ in ('bassin', 'ventre')
                             else (r[0] * 1.25 + 0.012, r[1] * 1.25 + 0.012))
    ts = C.coque('gamin_short', P, short,
                 [['ventre', 'bassin', 'hanche_' + c, 'cuisse_' + c, 'genou_' + c] for c in 'dg'], r_short,
                 coupes=[('cuisse_d', 'genou_d', 0.0), ('cuisse_g', 'genou_g', 0.0),
                         ((0, 0, 0.56), (0, 0, 1), lambda c: abs(c.x) < 0.25 and c.z > 0.5)], cible=340)
    vider(corps, {1, 2}, [tm, ts])
    _decimer(corps, 640)                                         # bras, jambes et mains nus seulement
    O = [corps, tm, ts]
    O += ourlets('gamin_bord', tm, 0.014, bord_m, P)
    O += ourlets('gamin_bord_short', ts, 0.012, blanc, P, garde=lambda c: c.z < 0.45)
    for c in 'dg':                                               # revers de chaussette
        O.append(ourlet('gamin_chaussette', cercle(C.p('mollet_' + c), C.p('mollet_' + c) - C.p('cheville_' + c),
                                                  0.058), 0.012, chaus, P, kmax=12))
    O.append(numero('gamin_num7', '7', 0.2, blanc, P, tm, 0.0, 0.68))
    O.append(numero('gamin_num7_dos', '7', 0.24, blanc, P, tm, 0.0, 0.69, dos=True))
    O += chaussure('gamin_basket_d', C.p('cheville_d'), 0.39, 0.102, 0.8, basket, sem, P, 0.15, h_semelle=0.04)
    O += chaussure('gamin_basket_g', C.p('cheville_g'), 0.39, 0.102, 0.8, basket, sem, P, -0.15, h_semelle=0.04)
    # doigt en mousse géant (main droite)
    dz = 0.02
    mo = squelette('gamin_mousse', [
        ((-0.365, -0.05, 1.27 + dz), 0.105),
        ((-0.36, -0.045, 1.12 + dz), 0.075),
        ((-0.385, -0.05, 1.39 + dz), 0.05), ((-0.4, -0.05, 1.6 + dz), 0.052),
        ((-0.275, -0.06, 1.3 + dz), 0.046), ((-0.25, -0.07, 1.37 + dz), 0.04),
        ((-0.46, -0.07, 1.34 + dz), 0.06), ((-0.44, -0.08, 1.36 + dz), 0.055)],
        [(0, 1), (0, 2), (2, 3), (0, 4), (4, 5), (0, 6), (6, 7)], [mousse], P, niv=2)
    for vt in mo.data.vertices:
        vt.co.y = -0.055 + (vt.co.y + 0.055) * 0.55
    O.append(_decimer(mo, 520))

    # ---- grosse tête ronde (≈ 1/3 de la hauteur), levée vers le ciel
    rx, ry, rz = 0.205, 0.19, 0.2
    k = rx / 0.172
    tete = crane('gamin_tete', pe, P, rx, ry, rz, machoire=0.12, joues=0.12, menton=0.03, u=20, v=13)
    H = [tete]
    for s in (-1, 1):
        H += oeil(P, tete, s * 0.076, 0.016, 0.054, 0.064, V['oeil'], pe, regard=(0.0, 0.35), paupiere=None)
        # sourcils épais, hauts et arqués : surprise joyeuse
        H.append(tube('gamin_sourcil', sur_visage(tete, [(s * 0.034, 0.108), (s * 0.08, 0.128), (s * 0.124, 0.112)],
                                                  0.008), [0.017, 0.021, 0.015], cheveux, P, niv=1))
        H.append(ovo('gamin_oreille', (s * rx * 0.97, 0.015, -0.005), (0.03, 0.04, 0.056), pe, P, u=10, v=6,
                     rot=(0, 0, -s * 0.3)))
        c, n = surf(tete, s * 0.122, -0.06)
        H.append(ovo('gamin_joue', c - n * 0.002, (0.03, 0.004, 0.022), joue, P, n=n, u=8, v=5))
    c, n = surf(tete, 0, -0.03)
    H.append(ovo('gamin_nez', c + n * 0.01, (0.03, 0.024, 0.026), pe, P, n=n, u=10, v=6))
    H += bouche(P, tete, -0.105, 0.072, 0.066, V['bouche'], levre, 0.012)
    # cheveux : coque un peu plus grande que le crâne, rentrée sous la ligne frontale (front dégagé)
    ch = crane('gamin_cheveux', cheveux, P, rx * 1.07, ry * 1.08, rz * 1.08, machoire=0.1, joues=0.0, u=14, v=9)
    for vt in ch.data.vertices:
        xn, yn, zn = vt.co.x / rx, vt.co.y / ry, vt.co.z / rz
        lim = 0.8 * max(0.0, -yn) - 0.5 * max(0.0, yn) + 0.06 * abs(xn)
        if zn < lim:
            vt.co *= 0.86
    H.append(ch)
    for i, (x, y, z, dx, dz_) in enumerate([(-0.06, -0.06, 0.15, -0.03, 0.06), (0.0, -0.07, 0.16, 0.0, 0.07),
                                             (0.06, -0.06, 0.15, 0.04, 0.06), (0.02, 0.02, 0.18, 0.01, 0.07)]):
        H.append(tube('gamin_meche', [(x * k, y * k, z * k), ((x + dx) * k, (y - 0.03) * k, (z + dz_) * k)],
                      [0.055, 0.013], cheveux, P, niv=1))
    _poser_tete(H, (0, -0.02, 1.14), math.radians(-10))
    O += H
    n = budget(O)
    print(f'[personnages] gamin : {n} triangles, {len(O)} objets')
    print('  ', sorted(((tris(o), o.name) for o in O), reverse=True)[:12])
    return O
