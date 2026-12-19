"""Sol pavé, foule (instanciable), décor de fond « Place de Troyes »."""
from common import *


# ----------------------------------------------------------------------------------------------
def sol():
    """Place pavée 15 x 8 m + 1 m de débord = 17 x 10 m, origine au centre, dessus des pavés à y = -0,012
    (marchable à 0 ; le léger creux évite le z-fighting avec les socles posés dessus)."""
    b = Builder('sol', mats=('Decor_Peint',), seed=201, ao=0, tex_ground_dark=False, uv_scale=1.4)
    rnd = random.Random(5)
    grey = [C(h) for h in ('#e6d2a8', '#d9c093', '#efdcb4', '#cdb386', '#e2cc9f', '#d4bb8c')]
    orange = [C(h) for h in ('#f58a3c', '#ee7a2c', '#ff9c52')]
    bleu = [C(h) for h in ('#5aa0e6', '#4a90d8', '#74b2ee')]
    joint = C('#9a8460')
    X0, X1, Z0, Z1 = -8.5, 8.5, -5.0, 5.0
    top, low = -0.012, -0.040
    b.box((0, low - 0.01, 0), (X1 - X0, 0.02, Z1 - Z0), joint, jitter=0)            # fond des joints
    zcuts = [-5.0, -4.0] + [-4.0 + 8.0 * i / 11 for i in range(1, 11)] + [4.0, 5.0]
    zcuts = sorted(set(round(z, 4) for z in zcuts))
    forced = [-7.0, -5.6, 5.6, 7.0]
    for ri in range(len(zcuts) - 1):
        za, zb = zcuts[ri], zcuts[ri + 1]
        x = X0 - (rnd.random() * 0.5 if ri % 2 else 0.0)
        cuts = [X0]
        while True:
            x += rnd.uniform(0.62, 1.0)
            for f in forced:
                if cuts[-1] < f < x:
                    x = f
                    break
            if x >= X1 - 0.3:
                break
            cuts.append(x)
        cuts.append(X1)
        for ci in range(len(cuts) - 1):
            xa, xb = cuts[ci], cuts[ci + 1]
            if xb - xa < 0.15:
                continue
            cx = (xa + xb) / 2
            if -7.0 <= cx <= -5.6 and -4.0 <= za and zb <= 4.0:
                col = rnd.choice(orange)
            elif 5.6 <= cx <= 7.0 and -4.0 <= za and zb <= 4.0:
                col = rnd.choice(bleu)
            else:
                col = rnd.choice(grey)
            ins = 0.022
            ha = top + rnd.uniform(-0.003, 0.0)
            A = [(xa + 0.004, low, za + 0.004), (xb - 0.004, low, za + 0.004), (xb - 0.004, low, zb - 0.004), (xa + 0.004, low, zb - 0.004)]
            T = [(xa + ins, ha, za + ins), (xb - ins, ha, za + ins), (xb - ins, ha, zb - ins), (xa + ins, ha, zb - ins)]
            b.poly(T, col, up=True, jitter=0.0)
            dark = mulc(col, 0.85)
            for i in range(4):
                j = (i + 1) % 4
                b.poly([A[i], A[j], T[j], T[i]], dark, jitter=0.0, double=False, up=None) if False else \
                    b.poly([A[j], A[i], T[i], T[j]], dark, jitter=0.0)
    # marques de départ (anneaux) aux positions du JSON
    for (mx, mz, col) in ((-5.9, -2.2, 'orange'), (-5.9, 2.2, 'orange'), (5.9, 2.2, 'bleu_eq'), (5.9, -2.2, 'bleu_eq')):
        b.ring((mx, top + 0.0012, mz), 0.20, 0.30, 0.002, C(col), seg=24, jitter=0)
        b.ring((mx, top + 0.0012, mz), 0.0, 0.07, 0.002, C(col), seg=12, jitter=0)
    # cercle central autour du lanceur
    b.ring((0, top + 0.0012, 0), 0.95, 1.05, 0.002, C('lime'), seg=40, jitter=0)
    return [b.finish()]


# ----------------------------------------------------------------------------------------------
def _spectateur(b, x, z, h, skin, shirt, pants, hair, pose, hat=None, scarf=None):
    """Spectateur bas poly (~90 triangles) : jambes, buste, tête, bras (selon la pose). Origine aux pieds."""
    for sx in (-1, 1):
        b.box((x + sx * 0.075, h * 0.26, z), (0.13, h * 0.52, 0.16), pants, jitter=0.03)
    b.cyl((x, h * 0.52 + h * 0.15, z), 0.16 * h / 1.7 + 0.04, h * 0.32, shirt, seg=6, r2=0.13 * h / 1.7 + 0.04, smooth=False)
    b.sphere((x, h * 0.88, z), 0.105, skin, u=6, v=4)
    if hat == 'cap':
        b.cyl((x, h * 0.88 + 0.075, z), 0.108, 0.06, hat_col(shirt), seg=6)
        b.box((x, h * 0.88 + 0.045, z + 0.1), (0.15, 0.02, 0.09), hat_col(shirt))
    elif hair is not None:
        b.sphere((x, h * 0.88 + 0.03, z - 0.02), 0.108, hair, u=6, v=3, scale=(1, 0.75, 1))
    if scarf is not None:
        b.cyl((x, h * 0.73, z), 0.115, 0.06, scarf, seg=6)
    sy = h * 0.70
    for sx in (-1, 1):
        if pose == 'up':
            b.box_between((x + sx * 0.17, sy, z), (x + sx * 0.28, sy + 0.38, z + 0.02), 0.075, 0.075, shirt)
            b.sphere((x + sx * 0.285, sy + 0.42, z + 0.02), 0.045, skin, u=5, v=3)
        elif pose == 'fist' and sx == 1:
            b.box_between((x + 0.17, sy, z), (x + 0.26, sy + 0.30, z + 0.08), 0.075, 0.075, shirt)
            b.sphere((x + 0.265, sy + 0.34, z + 0.09), 0.045, skin, u=5, v=3)
        else:
            b.box_between((x + sx * 0.17, sy, z), (x + sx * 0.19, sy - 0.40, z + 0.02), 0.07, 0.07, shirt)


def hat_col(c):
    return mulc(c, 0.7)


def foule():
    """3 spectateurs bas poly en un seul mesh à couleurs de sommets (instanciation / MultiMesh) :
    1) bras en l'air, maillot orange ; 2) casquette, maillot bleu ; 3) poing levé, sweat lime. Origine aux pieds, au centre."""
    b = Builder('foule', mats=('Decor_Peint',), seed=301, ao=6, ao_dist=0.35)
    _spectateur(b, -0.62, 0.0, 1.72, C('#f2c7a5'), C('orange'), C('#2a3a5c'), C('#3a2a20'), 'up', scarf=C('creme'))
    _spectateur(b, 0.0, 0.0, 1.62, C('#c98e63'), C('bleu_eq'), C('#3b3b44'), None, 'down', hat='cap', scarf=C('jaune'))
    _spectateur(b, 0.62, 0.0, 1.78, C('#8a5a3c'), C('lime'), C('#4a2a2a'), C('#14121a'), 'fist', scarf=C('rose'))
    return [b.finish()]


# ----------------------------------------------------------------------------------------------
class Frame:
    """Repère local d'une façade : +Z local = face vers la place, k quarts de tour (rot90: (x,z)->(z,-x))."""

    def __init__(self, b, cx, cz, k):
        self.b, self.cx, self.cz, self.k = b, cx, cz, k

    def P(self, p):
        x, z = p[0], p[2]
        for _ in range(self.k):
            x, z = z, -x
        return (self.cx + x, p[1], self.cz + z)

    def sz(self, s):
        return s if self.k % 2 == 0 else (s[2], s[1], s[0])

    def box(self, c, s, col, **kw):
        return self.b.box(self.P(c), self.sz(s), col, **kw)

    def line(self, p0, p1, w, col, **kw):
        return self.b.box_between(self.P(p0), self.P(p1), w, w, col, **kw)

    def solid(self, pts, col, **kw):
        return self.b.solid([self.P(p) for p in pts], col, **kw)

    def poly(self, pts, col, **kw):
        return self.b.poly([self.P(p) for p in pts], col, double=True, **kw)


PLATRES = ['ocre', 'rouge', 'bleu', 'sauge', 'creme', 'rose', 'jaune', 'turquoise']


def maison(F, W, D, floors, plaster, roof, shutter, rnd, detail=True):
    """Maison à pans de bois (pignon sur rue), étages en encorbellement."""
    b = F.b
    bois, bois2 = C('bois'), C('bois2')
    y = 0.0
    zb = -D / 2
    ytop = 0.0
    for i, h in enumerate(floors):
        zf = D / 2 + 0.28 * i
        zc = (zb + zf) / 2
        pl = C(plaster)
        if i == 0:
            F.box((0, h / 2, zc), (W, h, zf - zb), C('pierre_chaude') if rnd.random() < 0.5 else C(plaster), jitter=0.04)
            F.box((0, 0.45, zf - 0.02), (W + 0.02, 0.9, 0.06), C('pierre'), jitter=0.04)
        else:
            F.box((0, y + h / 2, zc), (W - 0.04, h, zf - zb - 0.04), pl, jitter=0.03)
        zt = zf + 0.01
        # lisses + poteaux + croix de Saint-André
        F.box((0, y + 0.07, zt), (W + 0.04, 0.16, 0.14), bois, jitter=0.02)
        F.box((0, y + h - 0.07, zt), (W + 0.04, 0.16, 0.14), bois, jitter=0.02)
        for px in (-W / 2 + 0.09, 0.0, W / 2 - 0.09):
            F.box((px, y + h / 2, zt), (0.16, h - 0.2, 0.12), bois, jitter=0.02)
        if detail and i > 0:
            for (xa, xb) in ((-W / 2 + 0.17, -0.08), (0.08, W / 2 - 0.17)):
                F.line((xa, y + 0.16, zt + 0.01), (xb, y + h - 0.16, zt + 0.01), 0.09, bois2)
                F.line((xa, y + h - 0.16, zt + 0.01), (xb, y + 0.16, zt + 0.01), 0.09, bois2) if rnd.random() < 0.5 else None
        # ouvertures
        if i == 0:
            F.box((0, 1.05, zt + 0.0), (0.95, 2.0, 0.1), C('#7a4528'), jitter=0.03)          # porte
            F.box((0, 1.05, zt + 0.05), (0.75, 1.8, 0.05), C('#2f8f7a'), jitter=0.03)
            for sx in (-1, 1):
                F.box((sx * W * 0.31, 1.35, zt - 0.0), (W * 0.24, 1.0, 0.08), C('#9fd0ee'), jitter=0.03)
        else:
            for sx in (-1, 1):
                wx = sx * W * 0.25
                lit = rnd.random() < 0.10
                F.box((wx, y + h * 0.52, zt + 0.0), (0.62, 0.9, 0.08), C('#ffcf7a') if lit else C('#9fd0ee'),
                      mat=1 if lit else 0, jitter=0.02)
                for s2 in (-1, 1):
                    F.box((wx + s2 * 0.42, y + h * 0.52, zt + 0.03), (0.22, 0.9, 0.05), C(shutter), jitter=0.04)
                F.box((wx, y + h * 0.52 - 0.5, zt + 0.07), (0.78, 0.1, 0.12), bois, jitter=0.02)
        y += h
        ytop = y
        zfl = zf
    # toit à deux pans, pignon sur rue
    rh = W * 0.58
    z0, z1 = zb - 0.25, zfl + 0.32
    for s in (-1, 1):
        xe = s * (W / 2 + 0.22)
        bot = [(xe, ytop - 0.1, z0), (0, ytop + rh, z0), (0, ytop + rh, z1), (xe, ytop - 0.1, z1)]
        top = [(p[0], p[1] + 0.13, p[2]) for p in bot]
        F.solid(bot + top, C(roof), jitter=0.05)
    F.box((0, ytop + rh + 0.1, (z0 + z1) / 2), (0.16, 0.1, z1 - z0), C('tuile2'), jitter=0.03)
    zg = zfl + 0.04
    F.b.poly([F.P(p) for p in ((-W / 2, ytop, zg), (W / 2, ytop, zg), (0, ytop + rh - 0.12, zg))], C(plaster))
    F.b.poly([F.P(p) for p in ((0, ytop + rh - 0.12, zb), (W / 2, ytop, zb), (-W / 2, ytop, zb))], C(plaster))
    if detail:
        F.line((-W / 2 + 0.1, ytop + 0.05, zg + 0.02), (0, ytop + rh - 0.2, zg + 0.02), 0.11, bois)
        F.line((W / 2 - 0.1, ytop + 0.05, zg + 0.02), (0, ytop + rh - 0.2, zg + 0.02), 0.11, bois)
        F.box((0, ytop + rh * 0.4, zg + 0.02), (0.14, rh * 0.7, 0.1), bois)
        F.box((0, ytop + 0.1, zg + 0.02), (W, 0.14, 0.1), bois)
        lit = rnd.random() < 0.4
        F.box((0, ytop + rh * 0.38, zg + 0.04), (0.4, 0.5, 0.06), C('#ffcf7a') if lit else C('#9fd0ee'), mat=1 if lit else 0)
    F.box((W * 0.2, ytop + rh * 0.9, zb + 0.6), (0.4, 1.0, 0.4), C('brique2'), jitter=0.05)       # cheminée


def _ligne_maisons(b, pts_axe, k, rnd, floors_choices, couleurs_start=0, skip_detail_prob=0.0):
    """Aligne des maisons le long d'un axe : pts_axe = liste de centres (cx, cz) avec largeur."""
    pass


def place_troyes():
    """Décor de fond hors terrain : façades à pans de bois, tribunes + foule, guirlandes, tableau des scores,
    cathédrale au loin. Trois nœuds : `Decor`, `Guirlandes` (peut être masqué), `TableauScore` (cadre 4 x 2 m vide)
    + `Cathedrale`. Ciel : textures/ciel.png (panorama)."""
    rnd = random.Random(401)
    b = Builder('Decor', mats=('Decor_Peint', 'Neon_Ambre'), seed=401, ao=4, ao_dist=1.4)
    cnt = [0]

    def nxt():
        cnt[0] += 1
        return PLATRES[cnt[0] % len(PLATRES)]
    # --- rangées de façades -----------------------------------------------------------------
    def rangee(axis, fixed, lo, hi, k, base_h):
        pos = lo
        while pos < hi - 2.5:
            W = rnd.choice((3.4, 3.8, 4.2, 4.6))
            if pos + W > hi + 0.8:
                W = hi - pos
            D = rnd.choice((4.6, 5.2))
            nf = rnd.choice((1, 2, 2))
            fl = [2.9] + [2.5 if i == 0 else 2.2 for i in range(nf)]
            fl = [2.7] + [2.3] * nf
            col = nxt()
            roof = 'tuile' if rnd.random() < 0.65 else 'ardoise'
            shut = rnd.choice(['rouge', 'bleu2', 'vert', 'creme', 'turquoise'])
            c = pos + W / 2
            # le plan de façade au sol est à `fixed` ; la maison s'enfonce de D/2 derrière
            if k == 0:      # rangée nord, face au sud (+z) : fixed = z de façade (négatif)
                F = Frame(b, c, fixed - D / 2, 0)
            elif k == 2:    # rangée sud, face au nord (-z)
                F = Frame(b, -c, fixed + D / 2, 2)
            elif k == 1:    # rangée ouest, face à l'est (+x)
                F = Frame(b, fixed - D / 2, -c, 1)
            else:           # rangée est, face à l'ouest (-x)
                F = Frame(b, fixed + D / 2, c, 3)
            maison(F, W, D, fl, col, roof, shut, rnd)
            pos += W + 0.05

    rangee('x', -12.2, -17.5, 17.5, 0, 0)       # nord : fronts à z = -8,9 (+ encorbellement)
    rangee('x', 12.6, -17.5, 17.5, 2, 0)       # sud : derrière les tribunes
    rangee('z', -13.0, -12.5, 16.0, 1, 0)       # ouest
    rangee('z', 13.0, -16.0, 12.5, 3, 0)        # est
    # --- tribunes sud (z de 6,4 à 11,8) ------------------------------------------------------
    n = 4
    step_d, step_h = 0.9, 0.4
    z0 = 6.4
    for i in range(n):
        b.box((0, (i + 1) * step_h / 2, z0 + step_d * (i + 0.5)), (18.4, (i + 1) * step_h, step_d), C('pierre_chaude') if i % 2 else C('creme'),
              bevel=0.015, jitter=0.04)
        # banc/marche colorée (orange côté ouest, bleu côté est, lime au centre)
        for (xa, xb, col) in ((-9.2, -3.1, 'orange'), (-3.1, 3.1, 'jaune'), (3.1, 9.2, 'bleu_eq')):
            b.box(((xa + xb) / 2, (i + 1) * step_h + 0.03, z0 + step_d * (i + 0.5) - 0.12), (xb - xa - 0.1, 0.06, 0.32), C(col), bevel=0.008, jitter=0.04)
    for sx in (-1, 1):
        b.box((sx * 9.3, 1.9, z0 + 2.7), (0.2, 3.8, 5.4), C('bois'), bevel=0.02)
    b.box((0, 1.0, z0 - 0.05), (18.4, 1.0, 0.12), C('creme'), bevel=0.012)       # garde-corps bas
    for i in range(8):                                                           # bannières d'équipes
        x = -8.4 + i * 2.4
        col = 'orange' if x < 0 else 'bleu_eq'
        b.box((x, 1.4, z0 - 0.15), (0.9, 0.9, 0.04), C(col), jitter=0.02)
        b.cyl((x, 1.0, z0 - 0.18), 0.06, 0.04, C('lime'), seg=6, axis='z')
    # --- foule statique des tribunes ---------------------------------------------------------
    skins = ['#f2c7a5', '#e0a982', '#c98e63', '#a56d48', '#8a5a3c', '#6b4330']
    shirts_o = ['orange', '#f58a52', 'jaune', 'creme', 'rose']
    shirts_b = ['bleu_eq', '#5fa8f0', 'cyan', 'creme', 'lime']
    hairs = ['#2a1a12', '#14121a', '#c9a24a', '#7a3a1a', '#d8d4cc']
    for i in range(n):
        yb = (i + 1) * step_h
        zz = z0 + step_d * (i + 0.5)
        x = -8.8
        while x < 8.8:
            if rnd.random() < 0.9:
                sh = shirts_o if x < 0 else shirts_b
                skin, shirt, hair = C(rnd.choice(skins)), C(rnd.choice(sh)), C(rnd.choice(hairs))
                up = rnd.random() < 0.10
                b.box((x, yb + 0.30, zz), (0.36, 0.5, 0.26), shirt, jitter=0.1)
                b.sphere((x, yb + 0.72, zz), 0.115, skin, u=6, v=4)
                b.sphere((x, yb + 0.76, zz - 0.02), 0.12, hair, u=6, v=3, scale=(1, 0.7, 1))
                if up:
                    for s2 in (-1, 1):
                        b.box_between((x + s2 * 0.2, yb + 0.5, zz), (x + s2 * 0.3, yb + 0.95, zz), 0.07, 0.07, shirt)
            x += rnd.uniform(0.55, 0.72)
    # --- tableau des scores (supports) -------------------------------------------------------
    for sx in (-1, 1):
        x = sx * 2.45
        b.box((x, 1.55, -7.45), (0.22, 3.1, 0.22), C('noir'), bevel=0.02)
        b.box_between((x, 0.3, -7.2), (x * 0.92, 3.0, -7.0), 0.1, 0.1, C('metal_f'))
        b.box((x, 0.12, -7.3), (0.6, 0.24, 0.6), C('pierre2'), bevel=0.02)
    # --- lampadaires de bordure --------------------------------------------------------------
    for (lx, lz) in ((-9.8, -4.5), (-9.8, 0.0), (-9.8, 4.5), (9.8, -4.5), (9.8, 0.0), (9.8, 4.5)):
        b.cyl((lx, 1.6, lz), 0.05, 3.2, C('noir'), seg=6)
        b.box((lx, 0.12, lz), (0.3, 0.24, 0.3), C('metal_f'), bevel=0.02)
        b.box_between((lx, 3.15, lz), (lx * 0.94, 3.3, lz), 0.05, 0.05, C('noir'))
        b.sphere((lx * 0.94, 3.14, lz), 0.17, C('#ffd58a'), u=8, v=5, mat=1)
    # --- sol du décor autour de la place (anneau sous le niveau des joints) -------------------
    ring = [((-30, -30), (30, -5.0)), ((-30, 5.0), (30, 30)), ((-30, -5.0), (-8.5, 5.0)), ((8.5, -5.0), (30, 5.0))]
    for (a, c) in ring:
        b.poly([(a[0], -0.06, a[1]), (a[0], -0.06, c[1]), (c[0], -0.06, c[1]), (c[0], -0.06, a[1])], C('#d8c49a'), up=True)
    # pavage hors terrain : grands dallages colorés
    for i in range(10):
        xa = -8.5 - 0.0
    deco = b.finish()
    # --- guirlandes (fanions + ampoules) -----------------------------------------------------
    g = Builder('Guirlandes', mats=('Decor_Peint', 'Neon_Ambre'), seed=402, ao=0)
    fcols = [C('orange'), C('bleu_eq'), C('lime'), C('rose'), C('jaune'), C('cyan')]

    def corde(A, B, sag, pitch=0.55):
        L = math.dist(A, B)
        N = max(4, int(L / 0.9))
        pts = []
        for i in range(N + 1):
            t = i / N
            p = [A[j] + (B[j] - A[j]) * t for j in range(3)]
            p[1] -= sag * 4 * t * (1 - t)
            pts.append(tuple(p))
        for a, c in zip(pts[:-1], pts[1:]):
            g.box_between(a, c, 0.025, 0.025, C('noir'), jitter=0)
        nflag = max(2, int(L / pitch))
        d = Vector(B) - Vector(A)
        d.normalize()
        for i in range(nflag):
            t = (i + 0.5) / nflag
            p = [A[j] + (B[j] - A[j]) * t for j in range(3)]
            p[1] -= sag * 4 * t * (1 - t)
            c = fcols[i % len(fcols)]
            g.poly([(p[0] - d.x * 0.14, p[1], p[2] - d.z * 0.14), (p[0] + d.x * 0.14, p[1], p[2] + d.z * 0.14), (p[0], p[1] - 0.36, p[2])],
                   c, double=True, jitter=0.03)
        for i in range(max(2, int(L / 1.6))):
            t = (i + 0.5) / max(2, int(L / 1.6))
            p = [A[j] + (B[j] - A[j]) * t for j in range(3)]
            p[1] -= sag * 4 * t * (1 - t)
            g.sphere((p[0], p[1] - 0.06, p[2]), 0.045, C('#ffd58a'), u=5, v=3, mat=1)
    # sur le pourtour (autour du terrain) puis en travers de la place
    corde((-10.0, 6.6, -6.8), (10.0, 6.6, -6.8), 0.9)
    corde((-10.0, 6.6, 6.3), (10.0, 6.6, 6.3), 0.9)
    corde((-10.0, 6.8, -6.8), (-10.0, 6.8, 6.3), 0.8)
    corde((10.0, 6.8, -6.8), (10.0, 6.8, 6.3), 0.8)
    for z in (-3.0, 0.0, 3.0):                                      # au-dessus de la place (visuel pur)
        corde((-10.0, 7.4, z), (10.0, 7.4, z), 1.4, 0.7)
    gar = g.finish()
    # --- tableau des scores : cadre noir vide 4 x 2 m, centre (0 ; 4 ; -7) ---------------------------
    t = Builder('TableauScore', mats=('Decor_Peint', 'Neon_Ambre'), seed=403, ao=0, tex_ground_dark=False)
    fw, fh, bd, dp = 4.0, 2.0, 0.22, 0.30
    t.box((0, fh / 2 + bd / 2, 0), (fw + 2 * bd, bd, dp), C('noir'), bevel=0.03)
    t.box((0, -fh / 2 - bd / 2, 0), (fw + 2 * bd, bd, dp), C('noir'), bevel=0.03)
    for sx in (-1, 1):
        t.box((sx * (fw / 2 + bd / 2), 0, 0), (bd, fh, dp), C('noir'), bevel=0.03)
    # filet lime intérieur et ampoules chenillard sur le cadre
    for (cx, cy, sx_, sy_) in ((0, fh / 2 - 0.02, fw, 0.04), (0, -fh / 2 + 0.02, fw, 0.04)):
        t.box((cx, cy, dp / 2 - 0.02), (sx_, sy_, 0.03), C('lime'), jitter=0)
    for sx in (-1, 1):
        t.box((sx * (fw / 2 - 0.02), 0, dp / 2 - 0.02), (0.04, fh, 0.03), C('lime'), jitter=0)
    nb = 26
    for i in range(nb):
        x = -fw / 2 - bd / 2 + i * (fw + bd) / (nb - 1)
        for sy in (-1, 1):
            t.sphere((x, sy * (fh / 2 + bd / 2), dp / 2 + 0.02), 0.04, C('#ffd58a'), u=5, v=3, mat=1)
    for i in range(1, 12):
        y = -fh / 2 - bd / 2 + i * (fh + bd) / 12
        for sx in (-1, 1):
            t.sphere((sx * (fw / 2 + bd / 2), y, dp / 2 + 0.02), 0.04, C('#ffd58a'), u=5, v=3, mat=1)
    tab = t.finish(location=(0.0, 4.0, -7.0))
    # --- cathédrale Saint-Pierre-et-Saint-Paul (silhouette lointaine, exagérée en hauteur) -------
    cb = Builder('Cathedrale', mats=('Decor_Peint', 'Neon_Ambre'), seed=404, ao=0, tex_ground_dark=False)
    objs = [deco, gar, tab, cathedrale(cb)]
    return objs


def cathedrale(cb):
    ox, oz = 8.0, -72.0                 # centre de la nef ; façade ouest vers -x
    pier = C('#a99aa6')                 # pierre éclairée par le couchant, voilée de brume
    brume = C('#8d86a3')
    toit = C('#5c6a8a')

    def bx(c, s, col, **k):
        cb.box((ox + c[0], c[1], oz + c[2]), s, col, **k)
    # nef : volume + toit en croupe + arcs-boutants
    bx((12, 14, 0), (56, 28, 15), pier)
    bx((12, 29, 0), (56, 1.2, 4), toit)
    for s in (-1, 1):
        pts = [(ox - 16, 28, oz), (ox + 40, 28, oz)]
        top = [(ox - 16, 28, oz + s * 4), (ox + 40, 28, oz + s * 4)]
        cb.solid([(ox - 16, 28, oz + s * 0.5), (ox + 40, 28, oz + s * 0.5), (ox + 40, 28, oz + s * 7.5), (ox - 16, 28, oz + s * 7.5),
                  (ox - 16, 33, oz), (ox + 40, 33, oz), (ox + 40, 33, oz), (ox - 16, 33, oz)], toit) if False else None
        for i in range(10):
            x = -12 + i * 6.2
            bx((x, 6.0, s * 10.5), (1.6, 12.0, 1.6), brume)                # culées
            cb.box_between((ox + x, 24, oz + s * 7.6), (ox + x, 11, oz + s * 10.5), 1.0, 1.0, pier)   # arcs-boutants
            bx((x, 26, s * 10.5), (0.8, 4.0, 0.8), pier)                    # pinacles
    # toit à deux versants de la nef
    for s in (-1, 1):
        cb.solid([(ox - 16, 28, oz + s * 7.6), (ox + 40, 28, oz + s * 7.6), (ox + 40, 41, oz), (ox - 16, 41, oz),
                  (ox - 16, 28.6, oz + s * 7.6), (ox + 40, 28.6, oz + s * 7.6), (ox + 40, 41.6, oz), (ox - 16, 41.6, oz)], toit, jitter=0.02)
    # transept + flèche
    bx((12, 17, 0), (12, 34, 34), pier)
    cb.solid([(ox + 6, 34, oz - 17), (ox + 18, 34, oz - 17), (ox + 18, 34, oz + 17), (ox + 6, 34, oz + 17),
              (ox + 11, 52, oz - 0.5), (ox + 13, 52, oz - 0.5), (ox + 13, 52, oz + 0.5), (ox + 11, 52, oz + 0.5)], toit) if False else None
    bx((12, 46, 0), (3, 24, 3), pier)
    cb.solid([(ox + 10.4, 58, oz - 1.6), (ox + 13.6, 58, oz - 1.6), (ox + 13.6, 58, oz + 1.6), (ox + 10.4, 58, oz + 1.6),
              (ox + 11.7, 72, oz - 0.3), (ox + 12.3, 72, oz - 0.3), (ox + 12.3, 72, oz + 0.3), (ox + 11.7, 72, oz + 0.3)], toit)
    # façade ouest : deux tours inégales (nord inachevée... ici : la haute tour Saint-Pierre à gauche)
    bx((-17, 22, 0), (6, 44, 18), pier)                              # corps de façade
    bx((-17, 28, -6.8), (7, 56, 7), pier)                           # tour haute
    bx((-17, 60, -6.8), (7.6, 2, 7.6), brume)
    bx((-17, 63.5, -6.8), (5, 5, 5), pier)
    cb.solid([(ox - 19.5, 66, oz - 9.3), (ox - 14.5, 66, oz - 9.3), (ox - 14.5, 66, oz - 4.3), (ox - 19.5, 66, oz - 4.3),
              (ox - 17.3, 80, oz - 7.1), (ox - 16.7, 80, oz - 7.1), (ox - 16.7, 80, oz - 6.5), (ox - 17.3, 80, oz - 6.5)], toit)
    bx((-17, 21, 6.4), (7, 42, 7), pier)                            # tour courte (inachevée)
    bx((-17, 43, 6.4), (8, 3, 8), brume)
    # portails/rose : creux sombres + fenêtres éclairées
    bx((-20.2, 10, 0), (0.6, 12, 8), C('#4b4560'))
    bx((-20.3, 30, 0), (0.6, 8, 8), C('#ffcf7a'), mat=1)
    for s in (-1, 1):
        for h in (36, 46, 54):
            bx((-20.4, h, s * 6.6), (0.6, 5, 1.6), C('#ffcf7a'), mat=1) if h < 48 else None
    for i in range(6):
        bx((i * 8 - 4, 18, 7.6), (1.6, 10, 0.5), C('#ffcf7a'), mat=1)
    return cb.finish()
