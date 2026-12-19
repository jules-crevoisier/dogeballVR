"""Pans de bois (murs à colombages) et étals de marché."""
from common import *


def _mur(L, haut_col, bas_col, name, seed):
    """Mur à colombages troyens 0,35 (X) x L (Z) x 2,2 (Y), les deux faces travaillées."""
    b = Builder(name, seed=seed, ao=10, ao_dist=0.5)
    T, H = 0.35, 2.2
    bois, bois2 = C('bois'), C('bois2')
    y0, y1 = 0.30, 2.02                      # zone d'enduit entre soubassement et sablière
    # soubassement en pierre (pierres appareillées : 2 assises décalées)
    b.box((0, 0.10, 0), (T, 0.20, L), C('pierre'), bevel=0.012)
    b.box((0, 0.25, 0), (T - 0.02, 0.10, L - 0.02), C('pierre_chaude'), bevel=0.012)
    # enduit : deux niveaux, légèrement en retrait (±0,10) -> les poutres ressortent
    bays = 2
    post_z = [-L / 2 + 0.08 + i * (L - 0.16) / bays for i in range(bays + 1)]
    ymid = 1.15
    for i in range(bays):
        z0, z1 = post_z[i], post_z[i + 1]
        zc, zl = (z0 + z1) / 2, z1 - z0
        b.box((0, (y0 + ymid) / 2, zc), (0.20, ymid - y0, zl), bas_col)
        b.box((0, (ymid + y1) / 2, zc), (0.20, y1 - ymid, zl), haut_col)
        # croix de Saint-André dans chaque travée (passent d'une face à l'autre)
        for (a, c) in (((0, y0 + 0.04, z0 + 0.05), (0, y1 - 0.04, z1 - 0.05)),
                       ((0, y0 + 0.04, z1 - 0.05), (0, y1 - 0.04, z0 + 0.05))):
            b.box_between(a, c, 0.30, 0.095, bois2, bevel=0.012)
    # poteaux (ressortent de 0,16 de chaque côté de l'enduit)
    for z in post_z:
        b.box((0, (y0 + y1) / 2, z), (0.33, y1 - y0, 0.16), bois, bevel=0.015)
    # lisses : sablière, traverse médiane, sous-bassement
    b.box((0, y1 + 0.07, 0), (0.34, 0.14, L), bois, bevel=0.016)
    b.box((0, ymid, 0), (0.30, 0.11, L - 0.02), bois, bevel=0.014)
    b.box((0, y0 + 0.02, 0), (0.30, 0.07, L - 0.02), bois, bevel=0.012)
    # chaperon de tuiles (dos d'âne) ; reste dans l'emprise
    b.box((0, 2.185 - 0.04, 0), (0.35, 0.06, L), C('tuile2'), bevel=0.012)
    b.box((0, 2.185, 0), (0.25, 0.03, L - 0.02), C('tuile'), bevel=0.01)
    ob = b.finish()
    return [ob]


def pan_long():
    return _mur(2.2, C('ocre'), C('ocre2'), 'pan_de_bois_long', 11)


def pan_court():
    return _mur(1.8, C('rouge'), C('rouge2'), 'pan_de_bois_court', 12)


def _auvent(b, W, D, y_eave, y_ridge, cols):
    """Auvent rayé (2 pans en toit plat) dans l'emprise W x D, rayures le long de X."""
    n = int(round(W / 0.2))
    sw = W / n
    for i in range(n):
        x0, x1 = -W / 2 + i * sw, -W / 2 + (i + 1) * sw
        c = cols[i % 2]
        for s in (-1, 1):                  # deux pans (avant/arrière)
            zo = s * D / 2
            pts = [(x0, y_eave, zo), (x1, y_eave, zo), (x1, y_ridge, 0), (x0, y_ridge, 0)]
            lo = [(p[0], p[1] - 0.03, p[2] * (0.98 if p[2] else 1)) for p in pts]
            top = [(x0, y_eave + 0.0, zo), (x1, y_eave + 0.0, zo), (x1, y_ridge, 0), (x0, y_ridge, 0)]
            low = [(x0, y_eave - 0.025, zo), (x1, y_eave - 0.025, zo), (x1, y_ridge - 0.025, 0), (x0, y_ridge - 0.025, 0)]
            # ordre : bas (0..3) puis haut (4..7) ; faces du solide gauches/droites sans importance (recalc)
            b.solid([low[0], low[1], low[2], low[3], top[0], top[1], top[2], top[3]], c, jitter=0.02)
        # volant festonné (petits blocs) sur les deux côtés longs
        for s in (-1, 1):
            b.box(((x0 + x1) / 2, y_eave - 0.075, s * (D / 2 - 0.012)), (sw * 0.92, 0.08, 0.025), cols[(i + 1) % 2],
                  jitter=0.02)


def _etal(W, D, name, seed, kind):
    b = Builder(name, seed=seed, ao=10, ao_dist=0.45)
    bois, bois2 = C('bois'), C('bois2')
    # noyau sombre (les rainures entre planches)
    b.box((0, 0.5, 0), (W - 0.02, 1.0, D - 0.02), C('noir'))
    n = int(round(W / 0.2))
    pw = W / n
    cols = [C('turquoise'), C('creme')] if kind == 'fruits' else [C('bleu'), C('creme')]
    for i in range(n):
        x = -W / 2 + (i + 0.5) * pw
        b.box((x, 0.5, 0), (pw - 0.012, 0.98, D - 0.004), cols[i % 2], bevel=0.008, jitter=0.03)
    # plateau (dessus à 1,20 exactement) avec rebord
    b.box((0, 1.10, 0), (W, 0.20, D), C('planche'), bevel=0.02)
    # plinthe
    b.box((0, 0.05, 0), (W, 0.10, D), C('bois'), bevel=0.012)
    # montants d'angle de l'auvent
    ye, yr = 2.02, 2.38
    for sx in (-1, 1):
        for sz in (-1, 1):
            b.box((sx * (W / 2 - 0.035), (1.2 + ye) / 2, sz * (D / 2 - 0.035)), (0.05, ye - 1.2, 0.05), bois, bevel=0.01)
    stripes = [C('rouge'), C('creme')] if kind == 'fruits' else [C('bleu'), C('jaune')]
    _auvent(b, W, D, ye, yr, stripes)
    # barre support
    b.box((0, ye - 0.12, 0), (W - 0.02, 0.025, 0.025), bois)
    if kind == 'fruits':
        fr = [C('orange'), C('lime'), C('rouge'), C('jaune')]
        ncr = 3
        cw = (W - 0.08) / ncr
        for k in range(ncr):
            cx = -W / 2 + 0.04 + (k + 0.5) * cw
            b.box((cx, 1.2 - 0.02, 0), (cw - 0.04, 0.05, D - 0.1), C('planche2'), bevel=0.01, jitter=0.03)
            col = fr[k % 4]
            for ix in range(3):
                for iz in range(2):
                    fx = cx + (ix - 1) * (cw - 0.12) / 2.6
                    fz = (iz - 0.5) * 0.17
                    b.sphere((fx, 1.215, fz), 0.052, col if (ix + iz) % 3 else fr[(k + 1) % 4], u=6, v=4, jitter=0.1)
        # cageots et cageots empilés devant
    else:
        # fromages (meules) et andouillettes (clin d'œil à Troyes)
        for k, x in enumerate((-0.55, -0.15)):
            for lv in range(2):
                b.cyl((x, 1.2 + 0.025 + lv * 0.055, 0), 0.14 - lv * 0.01, 0.05, C('jaune'), seg=12, smooth=False, bevel=0.006)
            b.cyl((x, 1.2 + 0.03, 0), 0.141, 0.035, C('ocre2'), seg=12)
        # part de fromage entamée
        b.box((0.28, 1.235, 0.0), (0.2, 0.07, 0.17), C('jaune'), bevel=0.01)
        b.box((0.28, 1.235, -0.06), (0.2, 0.071, 0.04), C('creme'), bevel=0.005)
        b.box((0.62, 1.24, 0.0), (0.18, 0.08, 0.2), C('rose'), bevel=0.01)    # jambon/pâté
        # andouillettes suspendues à la barre
        for i in range(9):
            x = -W / 2 + 0.12 + i * (W - 0.24) / 8
            L = 0.20 + 0.04 * (i % 3)
            b.cyl((x, ye - 0.12 - 0.012 - L / 2, 0.0), 0.022, L, C('brique2') if i % 2 else C('bois_clair'), seg=6, smooth=True)
            b.sphere((x, ye - 0.14 - L, 0.0), 0.024, C('bois2'), u=6, v=4)
            b.box((x, ye - 0.136, 0.0), (0.012, 0.02, 0.012), C('creme'))
    ob = b.finish()
    return [ob]


def etal():
    return _etal(1.4, 0.5, 'etal', 21, 'fruits')


def etal_long():
    return _etal(1.6, 0.4, 'etal_long', 22, 'fromages')
