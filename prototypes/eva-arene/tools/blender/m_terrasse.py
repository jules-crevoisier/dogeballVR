"""Terrasse de café, tuyau à joueur, bouche à balle, tuyaux décoratifs."""
from common import *


def _planches_pont(b, y, rows, cols_a, cols_b, seg_edge=0.4):
    """Plancher à y (dessus exact). rows = liste (zc, x0, x1, bord). Planches de 0,19 m + joints sombres."""
    for (zc, x0, x1, bord) in rows:
        L = x1 - x0
        if bord:      # rangée de bord : marquage « danger » alterné lime / sombre (lisible en VR)
            n = max(1, int(round(L / seg_edge)))
            sl = L / n
            for i in range(n):
                c = C('lime') if i % 2 == 0 else C('noir')
                b.box((x0 + (i + 0.5) * sl, y - 0.04, zc), (sl - 0.01, 0.08, 0.19), c, jitter=0.02)
        else:
            c = cols_a if int(round(zc * 10)) % 2 == 0 else cols_b
            b.box(((x0 + x1) / 2, y - 0.04, zc), (L - 0.01, 0.08, 0.19), c, bevel=0.006, jitter=0.05)


def terrasse():
    """2,8 x 1,4, h 1,2. Niche ouverte 0,6x0,6 en x in [-1,4 ; -0,8], z in [0,1 ; 0,7] (local, rotY=0)."""
    b = Builder('terrasse', mats=('Decor_Peint', 'Verre_Garde_Corps'), seed=31, ao=10, ao_dist=0.5)
    H = 1.2
    bois, noir = C('bois'), C('noir')
    # --- corps en L (deux blocs) ; la niche est le coin x<-0,8 / z>0,1
    blocs = [(-0.8, 1.4, -0.7, 0.7), (-1.4, -0.8, -0.7, 0.1)]
    for (x0, x1, z0, z1) in blocs:
        cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
        b.box((cx, 0.56, cz), (x1 - x0 - 0.04, 1.12, z1 - z0 - 0.04), C('turquoise'), bevel=0.01)
        b.box((cx, 0.09, cz), (x1 - x0, 0.18, z1 - z0), C('pierre'), bevel=0.012)
    # pilastres en bois + frise de petits panneaux (façade de café)
    for (x, z0, z1, face) in ((-1.4 + 0.03, -0.7 + 0.045, 0.1, 'w'), (1.4 - 0.03, -0.7 + 0.045, 0.7 - 0.045, 'e')):
        n = int(round((z1 - z0) / 0.35))
        for i in range(n + 1):
            z = z0 + i * (z1 - z0) / n
            b.box((x, 0.65, z), (0.06, 0.95, 0.09), bois, bevel=0.01)
    for (z, x0, x1) in ((-0.7 + 0.03, -1.4 + 0.045, 1.4 - 0.045), (0.7 - 0.03, -0.8 + 0.045, 1.4 - 0.045)):
        n = int(round((x1 - x0) / 0.4))
        for i in range(n + 1):
            x = x0 + i * (x1 - x0) / n
            b.box((x, 0.65, z), (0.09, 0.95, 0.06), bois, bevel=0.01)
        # panneaux foncés (frise) entre les pilastres
        for i in range(n):
            xc = x0 + (i + 0.5) * (x1 - x0) / n
            b.box((xc, 0.92, z), ((x1 - x0) / n - 0.11, 0.30, 0.05), C('creme'), bevel=0.008)
            b.box((xc, 0.45, z), ((x1 - x0) / n - 0.11, 0.30, 0.05), C('violet'), bevel=0.008)
    # parois intérieures de la niche : mêmes pilastres (x=-0,8 face sud ; z=0,1 face ouest)
    for z in (-0.3, 0.07):
        b.box((-0.8, 0.65, z), (0.06, 0.95, 0.09), bois, bevel=0.01)
    for x in (-1.1, -0.83):
        b.box((x, 0.65, 0.1), (0.09, 0.95, 0.06), bois, bevel=0.01)
    # corniche sous le plancher (dessus à 1,2)
    for (x0, x1, z0, z1) in blocs:
        b.box(((x0 + x1) / 2, 1.115, (z0 + z1) / 2), (x1 - x0, 0.05, z1 - z0), bois, bevel=0.01)
    # --- plancher : rangées de planches le long de X
    rows = [(-0.6, -1.4, 1.4, True), (-0.4, -1.4, 1.4, False), (-0.2, -1.4, 1.4, False), (0.0, -1.4, 1.4, False),
            (0.2, -0.8, 1.4, False), (0.4, -0.8, 1.4, False), (0.6, -0.8, 1.4, True)]
    _planches_pont(b, H, rows, C('planche'), C('planche2'))
    # bandes de bord sur les petits côtés (x=1,4 ; x=-1,4 / -0,8) : joints sombres
    # --- garde-corps translucides sur tout le pourtour du dessus (le couvercle du tuyau est au niveau du plancher)
    rh, pw = 0.90, 0.045
    hx, hz = 1.4 - 0.03, 0.7 - 0.03
    posts = []
    for x in (-hx, -hx / 3, hx / 3, hx):
        posts.append((x, -hz)); posts.append((x, hz))
    posts += [(-hx, 0.0), (hx, 0.0)]
    for (x, z) in posts:
        b.box((x, H + rh / 2, z), (pw, rh, pw), C('bois'), bevel=0.008)
        b.box((x, H + rh + 0.015, z), (pw + 0.01, 0.03, pw + 0.01), C('laiton'))
    for z in (-hz, hz):                                # lisses hautes + panneaux le long de X
        b.box((0, H + rh, z), (2 * hx, 0.04, 0.04), C('bois2'), bevel=0.008)
        b.box((0, H + 0.12, z), (2 * hx, 0.025, 0.025), C('jaune'))
        for i in range(1, 16):                         # barreaux fins colorés (plus de verre)
            b.box((-hx + i * 2 * hx / 16, H + 0.45, z), (0.016, 0.78, 0.016), C('jaune'))
    for x in (-hx, hx):                                # petits côtés
        b.box((x, H + rh, 0), (0.04, 0.04, 2 * hz), C('bois2'), bevel=0.008)
        b.box((x, H + 0.12, 0), (0.025, 0.025, 2 * hz), C('jaune'))
        for i in range(1, 8):
            b.box((x, H + 0.45, -hz + i * 2 * hz / 8), (0.016, 0.78, 0.016), C('jaune'))
    return [b.finish()]


def tuyau_joueur():
    """Tube vertical 0,6 x 0,6, sol -> 1,2 m ; couvercle au niveau de la terrasse."""
    b = Builder('tuyau_joueur', mats=('Decor_Brillant', 'Neon_Lime'), seed=41, ao=8, ao_dist=0.4)
    R = 0.292
    viol, viol2 = C('violet'), C('violet2')
    b.cyl((0, 0.55, 0), R - 0.012, 1.0, viol, seg=20, smooth=True, mat=0)
    # collier de pied (pierre sombre) + bride haute
    b.cyl((0, 0.07, 0), 0.30, 0.14, C('metal_f'), seg=20, bevel=0.012)
    b.cyl((0, 1.14, 0), 0.30, 0.12, C('metal_f'), seg=20, bevel=0.012)
    # couvercle (dessus exactement à 1,20) : disque sombre brillant
    b.cyl((0, 1.195, 0), 0.27, 0.01, C('noir'), seg=20, mat=0)
    b.disc((0, 1.2, 0), 0.27, C('violet2'), seg=20, mat=0)
    # bagues lumineuses (3) autour du tube + anneau sur le couvercle + anneau au sol (bouche)
    for y in (0.34, 0.62, 0.90):
        b.ring((0, y, 0), 0.286, 0.3, 0.05, C('lime'), seg=24, mat=1)
    b.ring((0, 1.2, 0), 0.19, 0.235, 0.004, C('lime'), seg=24, mat=1)
    b.ring((0, 0.012, 0), 0.20, 0.28, 0.004, C('lime'), seg=24, mat=1)
    # chevrons (montée) sur le couvercle
    for k in (-0.05, 0.05):
        b.poly([(-0.09, 1.2, k + 0.04), (0.0, 1.2, k - 0.03), (0.09, 1.2, k + 0.04), (0.0, 1.2, k + 0.0)], C('lime'), mat=1, up=True)
    # nervures verticales (rétro-futur)
    for i in range(4):
        a = i * math.pi / 2 + math.pi / 4
        b.box((math.cos(a) * 0.285, 0.62, math.sin(a) * 0.285), (0.03, 0.78, 0.03), C('metal'), bevel=0.006,
              rot=Builder.ry(math.degrees(-a)))
    return [b.finish()]


def bouche_balle():
    """Bouche de tuyau à balle (~0,5 m), origine au pied, ouverture vers le haut."""
    b = Builder('bouche_balle', mats=('Decor_Brillant', 'Neon_Cyan'), seed=51, ao=10, ao_dist=0.4)
    viol = C('violet')
    b.cyl((0, 0.03, 0), 0.25, 0.06, C('metal_f'), seg=16, bevel=0.01)             # platine
    b.cyl((0, 0.20, 0), 0.17, 0.30, viol, seg=16, smooth=True)                     # fût
    b.cyl((0, 0.42, 0), 0.17, 0.14, viol, seg=16, r2=0.25, smooth=True)            # évasement
    b.ring((0, 0.50, 0), 0.215, 0.265, 0.04, C('metal'), seg=16)                   # lèvre
    b.ring((0, 0.53, 0), 0.18, 0.245, 0.008, C('cyan'), seg=16, mat=1)              # liseré lumineux
    b.disc((0, 0.46, 0), 0.20, C('noir'), seg=16)                                  # gueule sombre
    b.disc((0, 0.30, 0), 0.0001 + 0.15, C('noir'), seg=16)
    for y in (0.14, 0.28):
        b.ring((0, y, 0), 0.168, 0.185, 0.03, C('laiton'), seg=16)
    # coude/tuyau qui part dans la terrasse (côté +X)
    b.box((0.22, 0.10, 0), (0.18, 0.20, 0.2), C('metal_f'), bevel=0.012)
    for z in (-1, 1):
        b.box((0.0, 0.10, z * 0.2), (0.12, 0.2, 0.04), C('metal'), bevel=0.01)
    return [b.finish()]


def tuyaux_deco():
    """Gros tuyaux le long des bordures de la place (ils « passent sous la place » et ressortent dans le décor).
    Origine au centre de la place ; hors terrain (|z| = 5,7 m : hors de la zone jouable 15 x 8 m et de son débord)."""
    b = Builder('tuyaux_deco', mats=('Decor_Brillant', 'Neon_Cyan'), seed=61, ao=0)
    for sz in (-1, 1):
        z = sz * 5.7
        r = 0.24
        xs = (-8.2, 8.2)
        b.cyl_between((xs[0], r * 0.75, z), (xs[1], r * 0.75, z), r, C('violet'), seg=14)
        # brides + bagues lumineuses tous les ~2 m
        for i in range(9):
            x = -7.6 + i * 1.9
            b.cyl((x, r * 0.75, z), r + 0.03, 0.12, C('metal_f'), seg=14, axis='x', bevel=0.01)
            if i % 2 == 0:
                b.ring((x + 0.5, r * 0.75, z), r + 0.005, r + 0.03, 0.05, C('cyan'), seg=14, axis='x', mat=1)
        # coude qui plonge dans le sol (sous la place)
        for sx in (-1, 1):
            xe = sx * 8.2
            b.sphere((xe, r * 0.75, z), r + 0.02, C('metal_f'), u=12, v=8)
            b.cyl((xe, -0.2, z), r, 0.9, C('violet2'), seg=14, smooth=True)
        # supports
        for x in (-5.5, -1.0, 3.5, 7.0):
            b.box((x, 0.08, z), (0.18, 0.16, 0.5), C('metal'), bevel=0.01)
    return [b.finish()]
