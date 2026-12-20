"""Tour, monte-charge, passerelle, lanceur central, plot d'équipe."""
from common import *


def _side_box(b, side, u, y, off, su, sy, sn, col, **kw):
    """Pavé posé sur une face de la tour. side : 'N','S','E','W' ; u : abscisse le long de la face ;
    off : distance du centre à l'axe de la face (normale sortante) ; su/sn : tailles le long/en travers."""
    if side == 'N':
        return b.box((u, y, -off), (su, sy, sn), col, **kw)
    if side == 'S':
        return b.box((u, y, off), (su, sy, sn), col, **kw)
    if side == 'E':
        return b.box((off, y, u), (sn, sy, su), col, **kw)
    return b.box((-off, y, u), (sn, sy, su), col, **kw)


def _side_diag(b, side, u0, y0, u1, y1, off, w, th, col, **kw):
    def pt(u, y):
        return {'N': (u, y, -off), 'S': (u, y, off), 'E': (off, y, u), 'W': (-off, y, u)}[side]
    # box_between : section (w selon X Blender, th selon Y Blender) ; tourner selon la face
    b.box_between(pt(u0, y0), pt(u1, y1), th if side in ('E', 'W') else w, w if side in ('E', 'W') else th, col, **kw)


def _barreaux(b, p0, p1, y, h, along_x, col=None):
    """Barreaux fins colorés (remplacent le verre) : lisse basse + barreaux verticaux tous les ~0,17 m."""
    col = col or C('jaune')
    (x0, z0), (x1, z1) = p0, p1
    L = math.hypot(x1 - x0, z1 - z0)
    n = max(2, int(round(L / 0.17)))
    for i in range(1, n):
        t = i / n
        b.box((x0 + (x1 - x0) * t, y + 0.42, z0 + (z1 - z0) * t), (0.016, 0.78, 0.016), col)
    mx, mz = (x0 + x1) / 2, (z0 + z1) / 2
    b.box((mx, y + 0.12, mz), (L, 0.025, 0.025) if along_x else (0.025, 0.025, L), col)


def _garde_corps(b, p0, p1, y, h=0.9):
    """Garde-corps entre deux points (x,z) : poteaux, lisse, panneau translucide (matériau 1)."""
    x0, z0 = p0
    x1, z1 = p1
    L = math.hypot(x1 - x0, z1 - z0)
    n = max(1, int(round(L / 0.62)))
    for i in range(n + 1):
        t = i / n
        x, z = x0 + (x1 - x0) * t, z0 + (z1 - z0) * t
        b.box((x, y + h / 2, z), (0.05, h, 0.05), C('bois'), bevel=0.008)
        b.box((x, y + h + 0.015, z), (0.06, 0.03, 0.06), C('laiton'))
    mx, mz = (x0 + x1) / 2, (z0 + z1) / 2
    if abs(x1 - x0) >= abs(z1 - z0):
        b.box((mx, y + h, mz), (L, 0.04, 0.04), C('bois2'), bevel=0.008)
        _barreaux(b, (x0, z0), (x1, z1), y, h, True)
    else:
        b.box((mx, y + h, mz), (0.04, 0.04, L), C('bois2'), bevel=0.008)
        _barreaux(b, (x0, z0), (x1, z1), y, h, False)


def tour():
    """2,2 x 2,2, h 2,4, dessus marchable à 2,4. Brique en bas, colombages en haut, plateforme + garde-corps."""
    b = Builder('tour', mats=('Decor_Peint', 'Verre_Garde_Corps'), seed=71, ao=8, ao_dist=0.5)
    bois, bois2 = C('bois'), C('bois2')
    H0 = 0.85            # haut du soubassement de brique
    # soubassement : assises de brique alternées (rainures entre assises)
    nco = 8
    ch = H0 / nco
    b.box((0, H0 / 2, 0), (2.17, H0, 2.17), C('noir'))            # joints sombres entre assises
    for i in range(nco):
        col = C('brique') if i % 3 else C('brique2')
        b.box((0, (i + 0.5) * ch, 0), (2.2, ch - 0.014, 2.2), col, jitter=0.07, bevel=0.004)
    b.box((0, H0 + 0.03, 0), (2.2, 0.06, 2.2), C('pierre'), bevel=0.01)
    y0, y1 = H0 + 0.06, 2.26
    ymid = 1.55
    # noyau d'enduit (retrait de 0,06 par rapport au nu des poteaux)
    b.box((0, (y0 + ymid) / 2, 0), (2.08, ymid - y0, 2.08), C('creme'))
    b.box((0, (ymid + y1) / 2, 0), (2.08, y1 - ymid, 2.08), C('sauge'))
    for side in 'NSEW':
        off = 1.05
        us = (-0.55, 0.55)
        for u in (-1.02, 0.0, 1.02):                       # poteaux
            _side_box(b, side, u, (y0 + y1) / 2, off, 0.16, y1 - y0, 0.10, bois, bevel=0.012)
        _side_box(b, side, 0, ymid, off, 2.2, 0.11, 0.09, bois, bevel=0.012)        # traverse
        _side_box(b, side, 0, y0 + 0.04, off, 2.2, 0.08, 0.09, bois, bevel=0.012)
        _side_box(b, side, 0, y1 - 0.04, off, 2.2, 0.08, 0.09, bois, bevel=0.012)
        for uc in us:                                       # croix de Saint-André par travée et par niveau
            for (ya, yb) in ((y0 + 0.06, ymid - 0.06), (ymid + 0.06, y1 - 0.06)):
                _side_diag(b, side, uc - 0.40, ya, uc + 0.40, yb, off, 0.09, 0.06, bois2)
                _side_diag(b, side, uc - 0.40, yb, uc + 0.40, ya, off, 0.09, 0.05, bois2)
    # étage : corniche + plateforme (dessus exact 2,40)
    b.box((0, 2.30, 0), (2.2, 0.08, 2.2), C('bois'), bevel=0.014)
    deck_cols = (C('planche'), C('planche2'))
    for i in range(11):                                    # planches le long de X
        z = -1.0 + i * 0.2
        edge = i in (0, 10)
        c = (C('lime') if False else deck_cols[i % 2])
        b.box((0, 2.36, z), (2.18, 0.08, 0.19), c, bevel=0.006, jitter=0.05)
    # bande de bord « danger » sur le pourtour (face haute au niveau 2,40, sans chevauchement)
    # emplacement de la caisse au centre : plot octogonal lime/sombre
    b.cyl((0, 2.402, 0), 0.34, 0.004, C('noir'), seg=8, caps=True)
    b.cyl((0, 2.405, 0), 0.27, 0.004, C('lime'), seg=8, caps=True)
    b.cyl((0, 2.408, 0), 0.20, 0.004, C('noir'), seg=8, caps=True)
    for sx in (-1, 1):
        for sz in (-1, 1):
            b.box((sx * 0.38, 2.41, sz * 0.38), (0.10, 0.012, 0.10), C('lime'))
    # garde-corps : ouverts côté monte-charge (S, x < 0,1) et côté passerelle (coin +X +Z)
    e = 1.06
    _garde_corps(b, (-e, -e), (e, -e), 2.40)
    _garde_corps(b, (-e, -e), (-e, e), 2.40)
    _garde_corps(b, (e, -e), (e, 0.15), 2.40)
    # montants de porte au droit du monte-charge (jaunes)
    for x in (-e, 0.12):
        b.box((x, 2.40 + 0.45, e), (0.07, 0.9, 0.07), C('jaune'), bevel=0.01)
    ob = b.finish()
    return [ob]


def monte_charge():
    """1,2 x 1,2, cage jusqu'à ~3 m ; nœud `Plateforme` séparé (origine = dessus, au sol) ; feux FeuHaut/FeuBas."""
    b = Builder('monte_charge', mats=('Decor_Peint', 'Neon_Blanc'), seed=81, ao=8, ao_dist=0.5)
    jaune, noir = C('jaune'), C('noir')
    h = 0.56
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * h, sz * h
            b.box((x, 1.5, z), (0.07, 3.0, 0.07), C('orange'), bevel=0.008)
            for k in range(5):                            # bandes de danger à la base
                b.box((x, 0.04 + k * 0.1, z), (0.075, 0.05, 0.075), jaune if k % 2 else noir)
    # cadre haut + poutrelles
    for s in (-1, 1):
        b.box((0, 3.0, s * h), (1.2, 0.09, 0.08), C('metal_f'), bevel=0.01)
        b.box((s * h, 3.0, 0), (0.08, 0.09, 1.2), C('metal_f'), bevel=0.01)
    b.box((0, 3.04, 0), (1.16, 0.04, 0.1), C('metal'), bevel=0.008)
    # moteur + poulie
    b.box((0, 3.25, 0), (0.62, 0.40, 0.42), C('bleu2'), bevel=0.03)
    b.cyl((0, 3.28, 0.0), 0.16, 0.5, C('metal'), seg=12, axis='x', bevel=0.01)
    b.box((0, 3.48, 0), (0.5, 0.04, 0.3), C('jaune'), bevel=0.01)
    # treillis côté ouest (-X) : traverses + croix
    for y in (0.55, 1.45, 2.35):
        b.box((-h, y, 0), (0.05, 0.05, 1.14), C('metal'), bevel=0.006)
    for (ya, yb) in ((0.05, 0.55), (0.55, 1.45), (1.45, 2.35), (2.35, 2.95)):
        b.box_between((-h, ya, -h), (-h, yb, h), 0.04, 0.04, C('metal_f'))
        b.box_between((-h, ya, h), (-h, yb, -h), 0.04, 0.04, C('metal_f'))
    # garde-corps au sud et à l'est (barres)
    for y in (0.9, 1.4):
        b.box((0, y, h), (1.14, 0.04, 0.04), jaune, bevel=0.006)
        b.box((h, y, 0), (0.04, 0.04, 1.14), jaune, bevel=0.006)
    # fosse (décalcomanie au sol : dessous de la plateforme, bandes de danger)
    n = 12
    for i in range(n):
        x = -0.52 + (i + 0.5) * (1.04 / n)
        b.poly([(x - 0.043, -0.004, -0.52), (x - 0.043, -0.004, 0.52), (x + 0.043, -0.004, 0.52), (x + 0.043, -0.004, -0.52)][::-1],
               noir if i % 2 else jaune, up=True)
    # boîtier de signalisation (2 feux) sur le montant sud-est
    b.box((0.47, 2.0, 0.53), (0.11, 0.46, 0.10), C('noir'), bevel=0.012)
    ob = b.finish()
    objs = [ob]
    for nom, y in (('FeuHaut', 2.14), ('FeuBas', 1.86)):
        f = Builder(nom, mats=('Neon_Blanc',), seed=82, ao=0)
        f.sphere((0.47, y, 0.585), 0.042, (1, 1, 1, 1), u=8, v=6, scale=(1, 1, 0.5), mat='Neon_Blanc')
        objs.append(f.finish(bake=True))
    # plateforme mobile : dessus à y=0 (origine), épaisseur vers le bas
    p = Builder('Plateforme', mats=('Decor_Peint',), seed=83, ao=6, ao_dist=0.3)
    p.box((0, -0.07, 0), (1.06, 0.10, 1.06), C('metal_f'), bevel=0.012)
    p.box((0, -0.011, 0), (0.86, 0.022, 0.86), C('metal'), bevel=0.004)
    for i in range(10):                                     # bandes de danger sur le pourtour du dessus
        t = -0.5 + (i + 0.5) * 0.1
        c = jaune if i % 2 else noir
        p.box((t, -0.011, 0.495 - 0.0), (0.098, 0.022, 0.07), c, jitter=0.02) if False else None
    for i in range(5):
        t = -0.43 + (i + 0.5) * (0.86 / 5)
        c = jaune if i % 2 else noir
        for s in (-1, 1):
            p.box((t, -0.011, s * 0.485), (0.86 / 5 - 0.004, 0.022, 0.07), c, jitter=0.02)
            p.box((s * 0.485, -0.011, t), (0.07, 0.022, 0.86 / 5 - 0.004), c, jitter=0.02)
    objs.append(p.finish(bake=True))
    return objs


def passerelle():
    """5,0 (X) x 1,0 (Z), tablier à 2,40 ; suspendue par deux arcs (poutres vers le haut), sans pilier au sol."""
    b = Builder('passerelle', mats=('Decor_Peint', 'Verre_Garde_Corps'), seed=91, ao=8, ao_dist=0.5)
    zc = 0.45
    # tablier : plaque centrale + bandes de bord danger (dessus à 2,40)
    b.box((0, 2.34, 0), (5.0, 0.12, 0.70), C('metal_f'), bevel=0.01)
    b.box((0, 2.30, 0), (5.0, 0.04, 0.9), C('noir'), bevel=0.0)
    n = 16
    for i in range(n):
        x = -2.5 + (i + 0.5) * 5.0 / n
        c = C('lime') if i % 2 == 0 else C('noir')
        for s in (-1, 1):
            b.box((x, 2.34, s * 0.43), (5.0 / n - 0.01, 0.12, 0.12), c, jitter=0.02)
    # arcs porteurs de chaque côté
    def arc(x):
        return 3.25 + 1.15 * (1 - (x / 2.5) ** 2)
    pts = [(-2.45 + i * 0.49, arc(-2.45 + i * 0.49)) for i in range(11)]
    for s in (-1, 1):
        z = s * zc
        for (xa, ya), (xb, yb) in zip(pts[:-1], pts[1:]):
            b.box_between((xa, ya, z), (xb, yb, z), 0.10, 0.10, C('bleu2'), bevel=0.012)
        for (x, y) in pts[1:-1]:                           # suspentes (câbles)
            b.cyl_between((x, 2.4, z), (x, y, z), 0.014, C('metal'), seg=5)
        # montants d'extrémité + poteaux de garde-corps + lisse
        for x in (-2.45, 2.45):
            b.box_between((x, 2.4, z), (x, arc(x), z), 0.10, 0.10, C('bleu2'), bevel=0.01)
        for i in range(11):
            x = -2.45 + i * 0.49
            b.box((x, 2.4 + 0.45, z), (0.04, 0.9, 0.04), C('jaune'), bevel=0.006)
        b.box((0, 3.30, z), (4.9, 0.04, 0.04), C('jaune'), bevel=0.006)
        for i in range(1, 29):                             # barreaux fins (plus de verre)
            b.box((-2.45 + i * 4.9 / 29, 2.4 + 0.42, z), (0.014, 0.78, 0.014), C('jaune'))
        b.box((0, 2.52, z), (4.9, 0.025, 0.025), C('jaune'))
    # entretoises hautes entre les deux arcs
    for i in (2, 4, 6, 8):
        x = -2.45 + i * 0.49
        b.box((x, arc(x), 0), (0.07, 0.07, 2 * zc), C('bleu2'), bevel=0.008)
    # ventre porteur (poutre cintrée sous le tablier, reste > 2,0 m du sol)
    def ven(x):
        return 2.28 - 0.20 * (1 - (x / 2.5) ** 2)
    vp = [(-2.45 + i * 0.49, ven(-2.45 + i * 0.49)) for i in range(11)]
    for (xa, ya), (xb, yb) in zip(vp[:-1], vp[1:]):
        b.box_between((xa, ya, 0), (xb, yb, 0), 0.16, 0.10, C('metal_f'), bevel=0.012)
    for i in range(1, 10):
        x = -2.45 + i * 0.49
        b.box_between((x, ven(x), 0), (x, 2.28, 0), 0.05, 0.12, C('metal'))
    # lampadaires néon sur les montants centraux (rétro)
    for s in (-1, 1):
        b.sphere((0, 3.33, s * zc), 0.06, C('creme'), u=8, v=5)
    return [b.finish()]


def lanceur():
    """Canon central rétro sur socle (r ~ 0,4), bouche à 1,1 m."""
    b = Builder('lanceur', mats=('Decor_Metal', 'Neon_Rose'), seed=101, ao=8, ao_dist=0.5)
    b.cyl((0, 0.06, 0), 0.40, 0.12, C('metal_f'), seg=8, bevel=0.012)
    b.cyl((0, 0.17, 0), 0.34, 0.10, C('violet'), seg=8, bevel=0.012)
    b.cyl((0, 0.40, 0), 0.30, 0.36, C('violet2'), seg=8, r2=0.22, smooth=False, bevel=0.0)
    b.ring((0, 0.60, 0), 0.20, 0.27, 0.06, C('laiton'), seg=12)
    b.cyl((0, 0.80, 0), 0.16, 0.45, C('bleu2'), seg=14, smooth=True)       # fût du canon
    for y in (0.72, 0.9):
        b.ring((0, y, 0), 0.155, 0.19, 0.04, C('laiton'), seg=14)
    b.cyl((0, 1.03, 0), 0.17, 0.12, C('bleu2'), seg=14, r2=0.25, smooth=True)   # pavillon évasé
    b.ring((0, 1.085, 0), 0.215, 0.265, 0.03, C('laiton'), seg=14)
    b.disc((0, 1.06, 0), 0.19, C('noir'), seg=14)                            # gueule
    b.ring((0, 1.10, 0), 0.19, 0.215, 0.006, C('rose'), seg=14, mat=1)       # liseré néon
    b.ring((0, 0.215, 0), 0.31, 0.345, 0.012, C('rose'), seg=16, mat=1)       # anneau néon du socle
    # ailerons (haubans) rétro
    for i in range(4):
        a = i * math.pi / 2 + math.pi / 4
        p0 = (math.cos(a) * 0.30, 0.45, math.sin(a) * 0.30)
        p1 = (math.cos(a) * 0.17, 0.95, math.sin(a) * 0.17)
        b.box_between(p0, p1, 0.04, 0.09, C('laiton'), bevel=0.008, roll=-a)
    # rivets
    for i in range(8):
        a = i * math.pi / 4
        b.sphere((math.cos(a) * 0.335, 0.17, math.sin(a) * 0.335), 0.022, C('metal'), u=5, v=3)
    return [b.finish(), empty('Bouche', (0, 1.1, 0))]


def plot():
    """Socle d'équipe Ø0,6, balle posée à 1,1 m (centre) ; nœud `Anneau` émissif blanc (teinté par le code)."""
    b = Builder('plot', mats=('Decor_Metal',), seed=111, ao=8, ao_dist=0.4)
    b.cyl((0, 0.05, 0), 0.30, 0.10, C('metal_f'), seg=16, bevel=0.012)
    b.cyl((0, 0.13, 0), 0.25, 0.06, C('violet'), seg=16, bevel=0.008)
    b.cyl((0, 0.50, 0), 0.13, 0.75, C('violet2'), seg=14, r2=0.11, smooth=True)
    b.cyl((0, 0.91, 0), 0.11, 0.12, C('metal'), seg=14, r2=0.19, smooth=True)       # coupe
    b.ring((0, 0.985, 0), 0.155, 0.215, 0.05, C('metal'), seg=14)                       # lèvre
    b.ring((0, 0.965, 0), 0.0, 0.2, 0.01, C('noir'), seg=14) if False else None
    b.disc((0, 0.975, 0), 0.16, C('noir'), seg=14)
    for y in (0.3, 0.66):
        b.ring((0, y, 0), 0.115, 0.14, 0.03, C('laiton'), seg=14)
    a = Builder('Anneau', mats=('Neon_Blanc',), seed=112, ao=0)
    a.ring((0, 0.0105, 0), 0.215, 0.285, 0.004, (1, 1, 1, 1), seg=24, mat='Neon_Blanc')
    a.ring((0, 1.025, 0), 0.20, 0.225, 0.012, (1, 1, 1, 1), seg=14, mat='Neon_Blanc')
    a.ring((0, 0.48, 0), 0.128, 0.143, 0.05, (1, 1, 1, 1), seg=14, mat='Neon_Blanc')
    return [b.finish(), a.finish()]
