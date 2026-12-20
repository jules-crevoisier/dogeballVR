"""Accessoires : balle, bombe, bouclier, caisse surprise."""
from common import *


def balle():
    """Ballon de dodgeball Ø0,18 : panneaux crème, coutures, bande équatoriale émissive blanche (nœud mat 1 : teinte d'équipe)."""
    b = Builder('balle', mats=('Balle_Cuir', 'Neon_Blanc'), seed=121, ao=0, ground_dark=False) if False else \
        Builder('balle', mats=('Balle_Cuir', 'Neon_Blanc'), seed=121, ao=0, tex_ground_dark=False)
    U, V = 30, 16
    cream, cream2, seam = C('#f4ecd8'), C('#e9dcc0'), C('#6d5c49')

    def colfn(f):
        c = f.calc_center_median()
        a = (math.atan2(c.y, c.x) % (2 * math.pi)) / (2 * math.pi) * U
        seg = int(a)
        if seg % 5 == 0:
            return seam
        return cream if (seg // 5) % 2 == 0 else cream2

    def matfn(f):
        c = f.calc_center_median()
        return 1 if abs(c.z) < 0.02 else 0
    b.sphere((0, 0, 0), 0.09, cream, u=U, v=V, smooth=True, colfn=colfn, matfn=matfn, jitter=0)
    # le sphère est centrée à l'origine : on ajoute une pose « posée » ? non : origine = centre de la balle
    return [b.finish()]


def bombe():
    """Bombe rétro Ø0,18 : corps noir brillant, culot laiton, mèche et étincelle émissives ambre."""
    b = Builder('bombe', mats=('Decor_Brillant', 'Neon_Ambre'), seed=131, ao=0, tex_ground_dark=False)
    r = 0.088
    noir = C('#1f1c28')

    def matfn(f):
        c = f.calc_center_median()
        return 1 if abs(c.z) < 0.011 else 0
    b.sphere((0, 0, 0), r, noir, u=20, v=14, smooth=True, matfn=matfn, jitter=0)
    b.cyl((0, r - 0.002, 0), 0.034, 0.03, C('laiton'), seg=10, bevel=0.003)       # culot de mèche
    b.ring((0, r + 0.016, 0), 0.0, 0.026, 0.012, C('laiton'), seg=10)
    # rivets de laiton
    for i in range(6):
        a = i * math.pi / 3
        b.sphere((math.cos(a) * 0.0855, math.sin(a) * 0.0855 * 0 + 0.0, math.sin(a) * 0.0855), 0.0075, C('laiton'), u=5, v=3)
    # mèche : 4 segments en zigzag, puis étincelle
    p = [(0, r + 0.02, 0), (0.012, r + 0.050, 0.004), (-0.008, r + 0.078, 0.0), (0.012, r + 0.105, -0.004)]
    for a, c in zip(p[:-1], p[1:]):
        b.cyl_between(a, c, 0.0055, C('creme'), seg=5)
    # étincelle (étoile émissive)
    sx, sy, sz = p[-1]
    b.sphere((sx, sy + 0.01, sz), 0.016, C('jaune'), u=6, v=4, mat=1)
    for k in range(4):
        a = k * math.pi / 2 + 0.4
        b.box_between((sx, sy + 0.01, sz), (sx + math.cos(a) * 0.034, sy + 0.01 + math.sin(a) * 0.034, sz), 0.006, 0.006, C('jaune'), mat=1)
    return [b.finish()]


def bouclier():
    """Bouclier d'énergie ~0,5 m, translucide, origine au centre, face vers +Z."""
    b = Builder('bouclier', mats=('Verre_Bouclier', 'Neon_Cyan'), seed=141, ao=0)
    R = 0.25
    b.disc((0, 0, 0), R - 0.012, C('cyan'), seg=24, axis='z', mat=0, double=True)
    b.ring((0, 0, 0), R - 0.03, R, 0.014, C('cyan'), seg=24, axis='z', mat=1)
    b.ring((0, 0, 0), 0.0, 0.03, 0.02, C('cyan'), seg=12, axis='z', mat=1)
    b.ring((0, 0, 0), 0.115, 0.125, 0.008, C('cyan'), seg=6, axis='z', mat=1)           # hexagone central
    for i in range(6):                                                                  # nid d'abeilles
        a = i * math.pi / 3 + math.pi / 6
        d = 0.185
        b.ring((math.cos(a) * d, math.sin(a) * d, 0), 0.052, 0.062, 0.006, C('cyan'), seg=6, axis='z', mat=1)
    return [b.finish()]


def _pt_face(side, u, v, d):
    """Point sur une face latérale de la caisse (côté 0..3), u droite, v haut, d distance à l'axe."""
    k = side
    x, z = u, d
    for _ in range(k):                     # rotation de 90° autour de Y de jeu
        x, z = -z, x
    return (x, v, z)


def caisse():
    """Caisse surprise 0,5 m façon KC : coque indigo, coins lime, « ? » lumineux sur les 4 faces."""
    b = Builder('caisse', mats=('Decor_Peint', 'Neon_Lime'), seed=151, ao=8, ao_dist=0.25, tex_ground_dark=False)
    S = 0.5
    ind, ind2 = C('#3a2d7d'), C('#2a2060')
    cy = S / 2
    b.box((0, cy, 0), (S, S, S), ind, bevel=0.03, seg=2)
    for side in range(4):                  # panneaux en creux/relief sur chaque face
        for (u, v, du, dv) in ((0, cy, 0.34, 0.34),):
            c = _pt_face(side, u, v, S / 2 + 0.003)
            b.box(c, (du, dv, 0.012) if side % 2 == 0 else (0.012, dv, du), ind2, bevel=0.006)
    b.box((0, S - 0.004, 0), (0.34, 0.012, 0.34), ind2, bevel=0.006)
    for sx in (-1, 1):                     # coins métal + lime
        for sy in (0, 1):
            for sz in (-1, 1):
                b.box((sx * 0.22, 0.035 + sy * 0.43, sz * 0.22), (0.07, 0.07, 0.07), C('lime') if sy else C('metal_f'), bevel=0.012)
    for sy in (0.012, S - 0.012):
        b.box((0, sy, 0), (S + 0.004, 0.024, S + 0.004), C('metal_f'), bevel=0.008) if False else None
    # « ? » lumineux sur les 4 faces
    arc = []
    for i in range(7):
        a = math.radians(165 - i * 40)
        arc.append((0.062 * math.cos(a), 0.095 + 0.062 * math.sin(a)))
    seg = arc + [(0.02, 0.06), (0.0, 0.02), (0.0, 0.0)]
    for side in range(4):
        for (p, q) in zip(seg[:-1], seg[1:]):
            P = _pt_face(side, p[0], cy - 0.06 + p[1], S / 2 + 0.004)
            Q = _pt_face(side, q[0], cy - 0.06 + q[1], S / 2 + 0.004)
            b.box_between(P, Q, 0.022, 0.022, C('lime'), mat=1, jitter=0)
        D = _pt_face(side, 0.0, cy - 0.06 - 0.06, S / 2 + 0.004)
        b.box(D, (0.034, 0.034, 0.016) if side % 2 == 0 else (0.016, 0.034, 0.034), C('lime'), mat=1, jitter=0)
    return [b.finish()]
