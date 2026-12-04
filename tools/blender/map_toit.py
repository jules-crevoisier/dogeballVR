"""Carte « Toit » : arène sur le toit d'un immeuble + skyline lointaine, DA Knockout City × Streamline Moderne
(briques chaudes, corniches continues arrondies, tuyaux et chaînettes curve_tube, château d'eau sculpté, verrière, bacs végétaux).

Deux ensembles :  build_toit()  décor proche (jouable)  ·  build_ville()  skyline lointaine (sans collision).
Axes : X = longueur (équipe orange à -X, bleue à +X), Y = largeur, Z = haut. Sol de jeu en Z = 0.
"""
import json
import math
import os
import random

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

import kc
import kc_sculpt
import lib
from kc import NEON, arch_cap, block, dome, kmat, tube

HX, HY = 18.0, 15.0   # demi-dimensions de l'aire de jeu (arenaBounds de croix_neon.json ; Blender Y = -Z Godot)
PIT = None            # fosse (demi-largeurs en X et en Y Blender), ou None
HUB = True            # moyeu central (anneau au sol) : cartes en anneau seulement

AMBIANCE = "jour"     # props signature du quartier (signatures.py) ; jour = Croix Néon (tuyaux et enseigne FIZZ)

# Variantes du toit pour les autres cartes : (demi-largeur X, demi-largeur Y, fosse (sx, sz) ou None, moyeu, ambiance)
VARIANTS = {
    "toit": (18.0, 15.0, None, True, "jour"),             # croix_neon : plein jour
    "toit_fosse": (18.0, 15.0, (9, 9), True, "chantier"),   # fosse_croisee : chantier, fin d'après-midi
    "toit_tour": (19.0, 15.0, (16, 10), True, "coucher"),   # tour_4v4 : gratte-ciel au coucher du soleil
    "toit_court": (16.0, 10.0, None, False, "nuit"),      # neon_court : marché de nuit
    "toit_long": (16.0, 10.5, (32, 3), False, "brume"),    # la_fosse : port, matin brumeux
}


def configure(name):
    """Règle les dimensions globales sur une variante de VARIANTS."""
    global HX, HY, PIT, HUB, AMBIANCE
    HX, HY, pit, HUB, AMBIANCE = VARIANTS[name]
    PIT = None if pit is None else (pit[0] / 2, pit[1] / 2)


def in_pit(x, y, margin=0.4):
    return PIT is not None and abs(x) < PIT[0] + margin and abs(y) < PIT[1] + margin


def _is_quest():
    import city_kit
    return bool(getattr(city_kit, "QUEST", False))


def _rounded_rect_pts(hx: float, hy: float, r: float, arc_segs: int = 4):
    r = min(r, hx * 0.45, hy * 0.45)
    corners = [
        ( hx - r,  hy - r, 0.0),
        (-hx + r,  hy - r, math.pi * 0.5),
        (-hx + r, -hy + r, math.pi),
        ( hx - r, -hy + r, math.pi * 1.5),
    ]
    pts = []
    for cx, cy, a0 in corners:
        for s in range(arc_segs + 1):
            a = a0 + (math.pi * 0.5) * (s / arc_segs)
            pts.append((cx + math.cos(a) * r, cy + math.sin(a) * r))
    return pts


def _sweep_profile_loop(pts_2d, profile_wr_z, mat, name: str, closed: bool = True, smooth: bool = True):
    """Balaie un profil 2D [(w_offset, z), ...] le long d'une boucle XY continue (coudes d'angle doux)."""
    n = len(pts_2d)
    bm = bmesh.new()
    rings = []
    for i, (px, py) in enumerate(pts_2d):
        p_prev = Vector(pts_2d[(i - 1) % n])
        p_next = Vector(pts_2d[(i + 1) % n])
        if not closed:
            if i == 0:
                p_prev = Vector((px, py))
            if i == n - 1:
                p_next = Vector((px, py))
        t = (p_next - p_prev)
        if t.length < 1e-5:
            t = Vector((1.0, 0.0))
        t.normalize()
        nrm = Vector((t.y, -t.x))
        ring = []
        for w_off, pz in profile_wr_z:
            pt = Vector((px, py)) + nrm * w_off
            ring.append(bm.verts.new((pt.x, pt.y, pz)))
        rings.append(ring)
    m = len(profile_wr_z)
    limit = n if closed else n - 1
    for i in range(limit):
        ra = rings[i]
        rb = rings[(i + 1) % n]
        for j in range(m):
            k = (j + 1) % m
            bm.faces.new((ra[j], ra[k], rb[k], rb[j]))
    if not closed:
        bm.faces.new(rings[0][::-1])
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    for p in ob.data.polygons:
        p.use_smooth = smooth
    return ob


def hazard_frame(z=0.011):
    """Bande jaune et noire qui borde l'aire de jeu (quatre bandes)."""
    w = 0.7
    block((2 * HX + 2 * w, w, 0.02), (0, HY - w / 2, z), "danger", "BandeN", 0.0)
    block((2 * HX + 2 * w, w, 0.02), (0, -HY + w / 2, z), "danger", "BandeS", 0.0)
    if PIT is not None and PIT[0] >= HX - 0.01:
        L = HY - PIT[1]
        for sx in (-1, 1):
            for sy in (-1, 1):
                block((w, L, 0.02), (sx * (HX - w / 2), sy * (PIT[1] + L / 2), z), "danger", f"Bande{sx}{sy}", 0.0)
        return
    block((w, 2 * HY, 0.02), (HX - w / 2, 0, z), "danger", "BandeE", 0.0)
    block((w, 2 * HY, 0.02), (-HX + w / 2, 0, z), "danger", "BandeO", 0.0)


def street_markings():
    """Marquage routier continu, anneau autour du moyeu, passages piétons, plaques d'égout et grilles."""
    z = 0.012
    for ax in (0, 1):
        half = HX if ax == 0 else HY
        n = int((half - 6.0) / 3.6)
        for sgn in (-1, 1):
            for i in range(n):
                d = sgn * (6.6 + i * 3.6)
                size = (2.0, 0.14, 0.02) if ax == 0 else (0.14, 2.0, 0.02)
                loc = (d, 0, z) if ax == 0 else (0, d, z)
                if not in_pit(loc[0], loc[1], 1.2):
                    block(size, loc, "danger_ligne", f"Tiret{ax}{sgn}{i}", 0.0)
    if HUB and (PIT is None or max(PIT) < 4.4):
        segs = 32 if _is_quest() else 44
        for r, kind, w in ((5.6, "danger_ligne", 0.22), (5.1, "peinture_blanche", 0.1)):
            tube(r + w, 0.016, (0, 0, z - 0.004), kind, f"AnneauExt{r}", segs)
            if PIT is None:
                tube(r - w, 0.02, (0, 0, z - 0.002), "asphalte", f"AnneauInt{r}", segs)
    for sgn in (-1, 1):
        for ax in (0, 1):
            for j in range(-3, 4):
                if ax == 0:
                    if not in_pit(sgn * (HX - 3.2), j * 0.9):
                        block((2.6, 0.45, 0.02), (sgn * (HX - 3.2), j * 0.9, z), "peinture_blanche", f"Zebre{ax}{sgn}{j}", 0.0)
                else:
                    block((0.45, 2.6, 0.02), (j * 0.9, sgn * (HY - 3.2), z), "peinture_blanche", f"Zebre{ax}{sgn}{j}", 0.0)
    for i, (x, y) in enumerate([(-12, 6), (12, -6), (-6, -11), (6, 11), (13, 9), (-13, -9)]):
        x, y = x * HX / 18, y * HY / 15
        if in_pit(x, y, 1.0):
            continue
        tube(0.62, 0.022, (x, y, z), "metal_sombre", f"Egout{i}", 16)
        tube(0.45, 0.026, (x, y, z), "capuchon", f"EgoutCentre{i}", 16)
    for i, (x, y) in enumerate([(-3, 12.5), (3, -12.5), (-14.5, 0.0), (14.5, 0.0)]):
        x, y = x * HX / 18, y * HY / 15
        if in_pit(x, y, 1.0):
            continue
        block((1.6, 0.7, 0.02), (x, y, z), "metal_sombre", f"Grille{i}", 0.0)
        for s in range(5):
            block((0.08, 0.6, 0.026), (x - 0.6 + s * 0.3, y, z), "capuchon", f"GrilleBarre{i}{s}", 0.0)


def roof():
    W, D = 2 * HX + 14, 2 * HY + 12
    if PIT is None:
        block((W, D, 1.2), (0, 0, -0.6), "asphalte", "Dalle", 0.08)
    else:
        pit_shaft(W, D)
    hazard_frame()
    street_markings()


def pit_shaft(W, D, depth=7.0):
    px, py = PIT
    if px >= HX - 0.01:
        px = W / 2
    block((W, D / 2 - py, 1.2), (0, (D / 2 + py) / 2, -0.6), "asphalte", "DalleN", 0.06)
    block((W, D / 2 - py, 1.2), (0, -(D / 2 + py) / 2, -0.6), "asphalte", "DalleS", 0.06)
    if px < W / 2:
        block((W / 2 - px, 2 * py, 1.2), ((W / 2 + px) / 2, 0, -0.6), "asphalte", "DalleE", 0.06)
        block((W / 2 - px, 2 * py, 1.2), (-(W / 2 + px) / 2, 0, -0.6), "asphalte", "DalleO", 0.06)
    t = 0.5
    for sy in (-1, 1):
        block((2 * px + 2 * t, t, depth), (0, sy * (py + t / 2), -depth / 2), "brique", f"PuitsL{sy}", 0.04)
        block((2 * px, 0.08, 0.14), (0, sy * (py - 0.04), -0.5), "neon_orange", f"PuitsNeonL{sy}", 0.0)
        for k in range(int(2 * px / 2.4)):
            block((1.0, 0.04, 0.5), (-px + 1.2 + k * 2.4, sy * (py - 0.02), -1.1), "danger", f"PuitsBande{sy}_{k}", 0.0)
    for sx in (-1, 1):
        block((t, 2 * py, depth), (sx * (px + t / 2), 0, -depth / 2), "brique", f"PuitsP{sx}", 0.04)
        block((0.08, 2 * py, 0.14), (sx * (px - 0.04), 0, -0.5), "neon_orange", f"PuitsNeonP{sx}", 0.0)
    block((2 * px, 2 * py, 0.3), (0, 0, -depth), "metal_sombre", "PuitsFond", 0.0)
    for k in range(-2, 3):
        block((2 * px, 0.25, 0.25), (0, k * py * 0.35, -depth + 0.3), "tuyau", f"PuitsTuyau{k}", 0.05)


def parapets():
    """Parapets Streamline Moderne à corniches arrondies continues (coudes d'angle doux, zéro bout coupé net)."""
    h = 1.10
    q = _is_quest()
    loop_pts = _rounded_rect_pts(HX + 1.50, HY + 1.50, r=1.15, arc_segs=2 if q else 4)

    # 1. Mur de parapet continu en brique
    wall_prof = [(-0.34, 0.0), (0.34, 0.0), (0.34, h), (-0.34, h)]
    _sweep_profile_loop(loop_pts, wall_prof, kmat("brique"), "ParapetContinu", closed=True, smooth=False)

    # 2. Corniche arrondie continue (arch_cap continu avec coudes doux aux 4 angles)
    cap_prof = [
        (-0.39, h - 0.04), (0.39, h - 0.04),
        (0.41, h + 0.08), (0.32, h + 0.23), (0.14, h + 0.32),
        (-0.14, h + 0.32), (-0.32, h + 0.23), (-0.41, h + 0.08),
    ]
    _sweep_profile_loop(loop_pts, cap_prof, kmat("capuchon"), "CornicheContinue", closed=True, smooth=True)

    # 3. Liserés néon continus sur la face intérieure
    for sy in (-1, 1):
        kc_sculpt.curve_tube([(-HX + 0.4, sy * (HY + 1.12), 0.76), (0.0, sy * (HY + 1.12), 0.76), (HX - 0.4, sy * (HY + 1.12), 0.76)],
                             radius=0.055, bevel_res=1, res_u=3, mat=kmat("neon_cyan"), name=f"NeonL{sy}")
    kc_sculpt.curve_tube([(-HX - 1.12, -HY + 0.4, 0.76), (-HX - 1.12, 0.0, 0.76), (-HX - 1.12, HY - 0.4, 0.76)],
                         radius=0.055, bevel_res=1, res_u=3, mat=kmat("neon_orange"), name="NeonO")
    kc_sculpt.curve_tube([(HX + 1.12, -HY + 0.4, 0.76), (HX + 1.12, 0.0, 0.76), (HX + 1.12, HY - 0.4, 0.76)],
                         radius=0.055, bevel_res=1, res_u=3, mat=kmat("neon_cyan"), name="NeonB")

    # 4. Piliers sculptés à coiffes tournées (lathe) le long des longs côtés
    pil_cap_prof = [(0.44, 0.0), (0.46, 0.14), (0.36, 0.32), (0.16, 0.44), (0.0, 0.48)]
    for sy in (-1, 1):
        for i in range(-4, 5):
            if q and i % 2 != 0:
                continue
            px, py = i * 4.2, sy * (HY + 1.50)
            block((0.88, 0.92, h + 0.25), (px, py, (h + 0.25) / 2), "brique_jaune", f"Pilier{sy}_{i}", 0.06)
            kc_sculpt.lathe(pil_cap_prof, segments=10 if q else 12, mat=kmat("capuchon"), name=f"PilierCap{sy}_{i}", smooth=True, loc=(px, py, h + 0.24))


def tower(x, y, w, d, h, name, facing=1, sign=None):
    """Cage d'escalier Streamline en briques à corniches continues arrondies, auvent courbe et tourelle de toit."""
    q = _is_quest()
    block((w, d, h), (x, y, h / 2), "brique", name, 0.10)
    # Corniches et bandeaux continus autour de la tour
    t_pts = _rounded_rect_pts(w * 0.5 + 0.06, d * 0.5 + 0.06, r=0.28, arc_segs=2)
    t_pts = [(px + x, py + y) for (px, py) in t_pts]
    for k in (0.30, 0.62):
        _sweep_profile_loop(t_pts, [(-0.08, h * k - 0.16), (0.12, h * k - 0.16), (0.12, h * k + 0.16), (-0.08, h * k + 0.16)],
                            kmat("brique_jaune"), f"{name}_bande{k}", closed=True, smooth=True)
    top_pts = _rounded_rect_pts(w * 0.5 + 0.16, d * 0.5 + 0.16, r=0.32, arc_segs=2)
    top_pts = [(px + x, py + y) for (px, py) in top_pts]
    _sweep_profile_loop(top_pts, [(-0.14, h - 0.05), (0.18, h - 0.05), (0.16, h + 0.20), (0.0, h + 0.34), (-0.14, h + 0.20)],
                        kmat("capuchon"), f"{name}_toit_loop", closed=True, smooth=True)

    # Tourelle d'extraction d'air ronde en toiture
    kc_sculpt.lathe([(0.55, 0.0), (0.55, 0.45), (0.68, 0.62), (0.45, 0.85), (0.0, 0.92)], segments=10, mat=kmat("metal_sombre"), name=f"{name}_vent", loc=(x, y, h + 0.2))

    fy = y - facing * (d / 2 + 0.02)
    block((1.15, 0.08, 2.05), (x, fy, 1.02), "metal_sombre", f"{name}_porte", 0.03)
    # Auvent cintré au-dessus de la porte
    kc_sculpt.curve_tube([(x - 0.85, fy, 2.15), (x - 0.75, fy - facing * 0.55, 2.38), (x, fy - facing * 0.68, 2.48),
                          (x + 0.75, fy - facing * 0.55, 2.38), (x + 0.85, fy, 2.15)],
                         radius=0.07, bevel_res=1, res_u=3, mat=kmat("metal_bleu"), name=f"{name}_auvent")
    block((1.05, 0.08, 0.92), (x - w * 0.24, fy, h * 0.62 + 0.92), "neon_jaune", f"{name}_fen", 0.03)
    block((w * 0.80, 0.10, 0.52), (x, fy, h * 0.88), "metal_bleu", f"{name}_enseigne", 0.06)
    kc_sculpt.curve_tube([(x - w * 0.35, fy - facing * 0.07, h * 0.88), (x, fy - facing * 0.09, h * 0.88 + 0.05), (x + w * 0.35, fy - facing * 0.07, h * 0.88)],
                         radius=0.045, bevel_res=1, res_u=3, mat=kmat("neon_cyan"), name=f"{name}_neon")


def towers():
    tower(-HX - 4.5, -HY - 1.0, 4.2, 3.6, 6.2, "TourO1", 1)
    tower(HX + 4.5, -HY - 1.0, 4.2, 3.6, 5.4, "TourB1", 1)
    tower(-HX - 4.5, HY + 1.0, 4.2, 3.6, 5.0, "TourO2", -1)
    tower(HX + 4.5, HY + 1.0, 4.2, 3.6, 6.6, "TourB2", -1)


def crates():
    rnd = random.Random(7)
    spots = [(-8, HY + 3.6, 1), (-6.8, HY + 4.1, 1), (-7.6, HY + 3.9, 2), (9, -HY - 3.6, 1), (10.3, -HY - 4.1, 1), (9.5, -HY - 3.8, 2), (-12, -HY - 3.7, 1), (14, HY + 3.7, 1)]
    for i, (x, y, lv) in enumerate(spots):
        s = 1.25
        block((s, s, s), (x, y, s / 2 + (lv - 1) * s), "bois", f"Caisse{i}", 0.05, rot=(0, 0, rnd.uniform(-0.25, 0.25)))
        block((s + 0.06, s + 0.06, 0.1), (x, y, (lv - 1) * s + 0.05), "metal_sombre", f"CaisseBas{i}", 0.0)
    block((6.0, 2.4, 2.5), (-1.5, -HY - 4.7, 1.25), "metal_bleu", "Conteneur", 0.07)
    block((6.05, 0.06, 0.3), (-1.5, -HY - 3.48, 2.0), "danger", "ConteneurBande", 0.0)


# Éléments de jeu lus dans maps/croix_neon.json (pour preview=True).
_MAP = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "maps", "croix_neon.json"), encoding="utf-8"))
COVERS = [(o["x"], o["z"], o["sx"], o["sy"], o["sz"]) for o in _MAP["obstacles"] if o["id"].startswith("abri_")]
PILLARS = [(o["x"], o["z"]) for o in _MAP["obstacles"] if o["id"].startswith("pilier_")]
ZONES = [(z["x"], z["z"], "orange_equipe" if z["team"] == 0 else "bleu_equipe") for z in _MAP["zones"]]
DISPENSERS = [(b["x"], b["z"]) for b in _MAP["ballSpawns"] if b.get("kind") == "dispenser"]


def gameplay_preview():
    for x, z, w, h, d in [(c[0], c[1], c[2], c[3], c[4]) for c in COVERS]:
        i = len(bpy.data.objects)
        block((w, d, h), (x, -z, h / 2), "beton_clair", f"Abri{i}", 0.08)
        block((w + 0.02, d + 0.02, 0.1), (x, -z, h + 0.04), "capuchon", f"AbriHaut{i}", 0.02)
    for x, z in PILLARS:
        block((0.8, 0.8, 2.2), (x, -z, 1.1), "metal_bleu", f"Pilier{x}{z}", 0.05)
        block((0.9, 0.9, 0.12), (x, -z, 2.25), "neon_cyan", f"PilierNeon{x}{z}", 0.0)
    for i, (x, z) in enumerate(DISPENSERS):
        tube(0.3, 1.0, (x, -z, 0.5), "metal_sombre", f"Distrib{i}", 12)
        tube(0.65, 0.05, (x, -z, 0.025), "metal_bleu", f"DistribPlot{i}", 6)
        tube(0.5, 0.012, (x, -z, 1.01), "neon_cyan", f"DistribAnneau{i}", 6)
    block((1.6, 1.6, 3.4), (0, 0, 1.7), "metal_bleu", "Pylone", 0.06)
    block((1.9, 1.9, 0.2), (0, 0, 3.45), "neon_cyan", "PyloneAnneau", 0.0)
    tube(0.33, 0.4, (0, 0, 4.0), "neon_jaune", "Lanceur", 14)


def clutter():
    """Château d'eau bombé sculpté sur terrasse d'angle, verrière de toit, climatiseurs à gaines courbes, lampadaires col de cygne et bacs végétaux."""
    q = _is_quest()
    # 1. Château d'eau bombé sur pilotis posé sur une terrasse d'annexe en brique/asphalte (0 élément flottant)
    x, y = HX + 10.2, -HY - 7.4
    block((7.8, 7.8, 1.2), (x - 0.8, y + 0.7, -0.6), "asphalte", "AnnexeTerrasseEau", 0.06)
    block((8.0, 8.0, 0.28), (x - 0.8, y + 0.7, -1.06), "brique", "AnnexeTerrasseBord", 0.04)
    for dx in (-1.2, 1.2):
        for dy in (-1.2, 1.2):
            block((0.24, 0.24, 3.0), (x + dx, y + dy, 1.5), "metal_sombre", f"PilotisR{dx}{dy}", 0.02)
    tank_prof = [(1.75, 0.0), (1.96, 0.7), (2.02, 1.4), (1.96, 2.1), (1.78, 2.8)]
    kc_sculpt.lathe(tank_prof, segments=14 if q else 20, mat=kmat("bois"), name="Reservoir", smooth=True, loc=(x, y, 3.0))
    for hz in (3.5, 4.4, 5.3):
        tube(2.04, 0.09, (x, y, hz), "metal_sombre", f"ReservoirCercle{hz:.1f}", 16)
    kc_sculpt.lathe([(2.10, 5.8), (1.45, 6.25), (0.45, 6.65), (0.0, 7.10)], segments=14 if q else 20, mat=kmat("capuchon"), name="ReservoirToit", smooth=True, loc=(x, y, 0.0))
    kc_sculpt.curve_tube([(x - 0.5, y + 0.5, 3.0), (x - 0.5, y + 0.5, 1.1), (x - 1.4, y + 1.1, 0.45), (x - 2.6, y + 1.4, 0.0)],
                         radius=0.14, bevel_res=1, res_u=4, mat=kmat("metal_sombre"), name="ReservoirConduite")

    # 2. Verrière vitrée architecturale sur le décroché ouest de la dalle (en sécurité hors caméra d'épaule)
    vx, vy = -HX - 4.6, 0.0
    block((3.4, 6.4, 0.55), (vx, vy, 0.27), "beton_clair", "VerriereSocle", 0.05)
    verre = kc.glass_mat("verre_stade", color="#9CD8FF", alpha=0.18, roughness=0.06, metallic=0.12)
    bm_v = bmesh.new()
    segs_v = 7 if q else 10
    r_v = 1.50
    rings = []
    for yy in (vy - 2.9, vy + 2.9):
        ring = []
        for s in range(segs_v + 1):
            a = math.pi * (s / segs_v)
            ring.append(bm_v.verts.new((vx + math.cos(a) * r_v, yy, 0.55 + math.sin(a) * 1.10)))
        rings.append(ring)
    for s in range(segs_v):
        bm_v.faces.new((rings[0][s], rings[0][s + 1], rings[1][s + 1], rings[1][s]))
    bmesh.ops.recalc_face_normals(bm_v, faces=bm_v.faces)
    me_v = bpy.data.meshes.new("VerriereToit")
    bm_v.to_mesh(me_v); bm_v.free()
    ov = bpy.data.objects.new("VerriereToit", me_v)
    bpy.context.collection.objects.link(ov)
    ov.data.materials.append(verre)
    for p in ov.data.polygons:
        p.use_smooth = True
    for ry in (vy - 2.9, vy, vy + 2.9):
        arc_pts = [(vx + math.cos(math.pi * s / 6) * (r_v + 0.04), ry, 0.55 + math.sin(math.pi * s / 6) * 1.14) for s in range(7)]
        kc_sculpt.curve_tube(arc_pts, radius=0.06, bevel_res=1, res_u=3, mat=kmat("metal_sombre"), name=f"VerriereArceau{ry:.1f}")

    # 3. Bacs avec feuillages multi-lobes sur le pourtour extérieur (hors champ caméra d'épaule !)
    planter_spots = [(-HX - 4.4, -HY - 4.2), (HX + 4.4, -HY - 4.2), (-HX - 4.4, HY + 4.2), (HX + 4.4, HY + 4.2)]
    for idx, (px, py) in enumerate(planter_spots):
        block((2.6, 1.35, 0.62), (px, py, 0.31), "beton_clair", f"BacToit{idx}", 0.05)
        block((2.7, 1.45, 0.10), (px, py, 0.65), "bois", f"BacRebord{idx}", 0.02)
        f1 = kc_sculpt.foliage_cluster(center=(px - 0.55, py, 0.92), radius=0.56, lobes=5 if q else 9, seed=55 + idx * 11, mat=kmat("feuillage"), name=f"BacFeuillageA{idx}")
        kc_sculpt.decimate_ratio(f1, 130 if q else 220)
        f2 = kc_sculpt.foliage_cluster(center=(px + 0.55, py, 0.88), radius=0.50, lobes=5 if q else 8, seed=77 + idx * 11, mat=kmat("feuillage"), name=f"BacFeuillageB{idx}")
        kc_sculpt.decimate_ratio(f2, 120 if q else 200)

    # 4. Climatiseurs profilés & gaines coudées curve_tube ancrés sur le bord de dalle est/ouest
    for i, (cx, cy) in enumerate([(-HX - 4.6, -6.5), (-HX - 4.6, 6.5), (HX + 4.6, 3.0), (HX + 4.6, -4.5)]):
        block((2.0, 1.5, 1.3), (cx, cy, 0.65), "metal_bleu", f"Clim{i}", 0.09)
        kc_sculpt.lathe([(0.56, 0.0), (0.58, 0.12), (0.44, 0.22), (0.0, 0.22)], segments=12, mat=kmat("metal_sombre"), name=f"ClimVentilo{i}", loc=(cx, cy, 1.30))
        sgn = -1 if cx < 0 else 1
        kc_sculpt.curve_tube([(cx + sgn * 0.8, cy, 0.88), (cx + sgn * 1.45, cy, 0.88), (cx + sgn * 1.55, cy, 0.0)],
                             radius=0.19, bevel_res=1, res_u=4, mat=kmat("metal_sombre"), name=f"ClimGaine{i}")

    # 5. Lampadaires col de cygne Streamline hors champ caméra
    for i, (px, py) in enumerate([(-HX - 3.0, -6), (-HX - 3.0, 6), (HX + 3.0, -6), (HX + 3.0, 6), (0, -HY - 3.2), (0, HY + 3.2)]):
        in_x = -0.75 if px > 3 else (0.75 if px < -3 else 0.0)
        in_y = -0.75 if py > 3 else (0.75 if py < -3 else 0.0)
        pole_pts = [(px, py, 0.0), (px, py, 4.3), (px + in_x * 0.5, py + in_y * 0.5, 5.25), (px + in_x, py + in_y, 5.15)]
        kc_sculpt.curve_tube(pole_pts, radius=0.08, bevel_res=1, res_u=4, mat=kmat("metal_sombre"), name=f"Poteau{i}")
        lx, ly, lz = px + in_x, py + in_y, 5.05
        kc_sculpt.lathe([(0.0, 0.22), (0.28, 0.16), (0.42, 0.0), (0.0, 0.0)], segments=10, mat=kmat("capuchon"), name=f"Lampe{i}", loc=(lx, ly, lz))
        dome(0.22, (lx, ly, lz - 0.04), "neon_jaune", f"Ampoule{i}", scale=(1.0, 1.0, 0.55))


def pipes():
    """Gros tuyaux orange continus en arche Streamline ancrés sur le bord nord du toit + caisson collecteur."""
    q = _is_quest()
    x0, x1 = -HX + 3.0, -HX + 13.5
    ymid = HY + 4.65
    block((2.6, 2.4, 1.3), (x1, ymid, 0.65), "metal_sombre", "TuyauCollecteur", 0.08)
    for p_idx, (dy, h_arc, rad) in enumerate(((-0.55, 8.6, 0.52), (0.55, 7.4, 0.38))):
        yy = ymid + dy
        pts = [
            (x0, yy, 0.0),
            (x0, yy, h_arc * 0.62),
            (x0 + 2.2, yy, h_arc),
            ((x0 + x1) * 0.5, yy, h_arc + 0.45),
            (x1 - 2.2, yy, h_arc),
            (x1, yy, h_arc * 0.62),
            (x1, yy, 1.25),
        ]
        kc_sculpt.curve_tube(pts, radius=rad, bevel_res=1 if q else 2, res_u=4 if q else 6, mat=kmat("tuyau"), name=f"TuyauContinu{p_idx}")
        tube(rad * 1.32, 0.28, (x0, yy, 0.14), "metal_sombre", f"TuyauBrideA{p_idx}", 12)
        tube(rad * 1.32, 0.28, (x1, yy, 1.34), "metal_sombre", f"TuyauBrideB{p_idx}", 12)
        for k in range(1, len(pts) - 1):
            d = (Vector(pts[k + 1]) - Vector(pts[k - 1])).normalized()
            c = tube(rad * 1.14, 0.26, pts[k], "peinture_blanche", f"Collier{p_idx}_{k}", 12)
            c.rotation_mode = "QUATERNION"
            c.rotation_quaternion = d.to_track_quat("Z", "Y")


def sign_fizz(x, y, z, face=-1):
    """Enseigne « FIZZ » Streamline Moderne sur portique acier ancré sur la dalle : caisson galbé, cadre néon curve_tube et médaillon."""
    z_bot = z - 1.60
    for sgn in (-1, 1):
        px = x + sgn * 2.5
        block((0.40, 0.40, z_bot + 0.2), (px, y, (z_bot + 0.2) * 0.5), "metal_sombre", f"FizzPylone{sgn}", 0.04)
        block((0.85, 0.85, 0.20), (px, y, 0.10), "beton", f"FizzPlatine{sgn}", 0.03)
    kc_sculpt.curve_tube([(x - 2.5, y, 1.6), (x + 2.5, y, 5.2)], radius=0.07, bevel_res=0, res_u=2, mat=kmat("metal_sombre"), name="FizzCroixA")
    kc_sculpt.curve_tube([(x + 2.5, y, 1.6), (x - 2.5, y, 5.2)], radius=0.07, bevel_res=0, res_u=2, mat=kmat("metal_sombre"), name="FizzCroixB")
    block((7.2, 0.52, 3.2), (x, y, z), "capuchon", "EnseigneFizz", 0.18)
    block((6.6, 0.22, 2.7), (x, y + face * 0.30, z), "metal_bleu", "EnseigneFace", 0.12)
    bord_pts = [
        (x - 3.35, y + face * 0.36, z - 1.35),
        (x + 3.35, y + face * 0.36, z - 1.35),
        (x + 3.35, y + face * 0.36, z + 1.35),
        (x - 3.35, y + face * 0.36, z + 1.35),
    ]
    kc_sculpt.curve_tube(bord_pts, radius=0.07, bevel_res=1, res_u=3, mat=kmat("neon_orange"), name="EnseigneCadreNeon", close=True)
    dome(1.0, (x - 2.2, y + face * 0.45, z), "neon_rose", "EnseigneBille")
    bpy.ops.object.text_add(location=(x + 0.8, y + face * 0.45, z - 0.35), rotation=(math.pi / 2, 0, math.pi if face > 0 else 0))
    t = bpy.context.active_object
    t.data.body, t.data.size, t.data.extrude, t.data.align_x = "FIZZ", 1.6, 0.05, "CENTER"
    t.data.resolution_u = 2
    bpy.ops.object.convert(target="MESH")
    t = bpy.context.active_object
    t.name = "EnseigneTexte"
    t.data.materials.clear()
    t.data.materials.append(kmat("neon_jaune"))


def build_toit(preview=False):
    roof()
    parapets()
    towers()
    crates()
    clutter()
    if AMBIANCE == "jour":
        pipes()
        sign_fizz(4.5, HY + 4.7, 9.0)
    else:
        import signatures
        signatures.QUEST = _is_quest()
        signatures.SIGNATURES[AMBIANCE](HX, HY)
    if preview:
        gameplay_preview()


# --------------------------------------------------------------- ville lointaine
def build_ville(seed=3):
    rnd = random.Random(seed)
    kinds = ["fenetres", "fenetres", "fenetres", "brique", "brique_jaune", "beton"]
    neons = list(NEON)
    n = 0
    import city_kit
    near = ((30, 10),) if city_kit.QUEST else ((30, 10), (50, 10))
    city_kit.place_ring(rings=near)
    far = [(74, 16), (108, 16)] if not city_kit.QUEST else [(50, 14), (76, 14), (108, 10)]
    for ring, (dist, count) in enumerate(far, start=len(near)):
        for i in range(count):
            a = i / count * math.tau + rnd.uniform(-0.1, 0.1)
            d = dist + rnd.uniform(-3, 5)
            w, dp = rnd.uniform(9.5, 16.0), rnd.uniform(9.5, 16.0)
            h = rnd.uniform(22, 38) + ring * 16 + rnd.uniform(0, 14)
            top = rnd.uniform(6, 24) if ring == 0 else rnd.uniform(0, 30) + ring * 5
            x, y = math.cos(a) * d * 1.25, math.sin(a) * d
            k = kinds[rnd.randrange(len(kinds))]
            block((w, dp, h), (x, y, top - h / 2), k, f"Immeuble{n}", 0.0)
            if rnd.random() < 0.45:
                r_dom = min(w, dp) * 0.34
                kc_sculpt.lathe([(r_dom, 0.0), (r_dom * 0.9, 1.4), (r_dom * 0.4, 2.8), (0.0, 3.2)],
                                segments=10, mat=kmat("capuchon"), name=f"Couronne{n}", loc=(x, y, top))
            else:
                block((w + 0.6, dp + 0.6, 0.8), (x, y, top + 0.4), "capuchon", f"Toit{n}", 0.0)
            if rnd.random() < 0.55:
                block((w * 0.6, dp * 0.6, 4.0), (x, y, top + 2.6), k, f"Retrait{n}", 0.0)
            nk = neons[rnd.randrange(len(neons))]
            sgn = -1 if y > 0 else 1
            block((w + 0.2, 0.3, 0.3), (x, y + sgn * (dp / 2 + 0.12), top - 2.0), nk, f"Neon{n}", 0.0)
            if not city_kit.QUEST:
                block((0.3, 0.3, min(h * 0.6, 14)), (x + w / 2 + 0.12, y + sgn * (dp / 2 + 0.12), top - min(h * 0.3, 7)), nk, f"NeonV{n}", 0.0)
            n += 1
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        tube(0.14, 30, (math.cos(a) * 1.6 + 38, math.sin(a) * 1.6 + 34, 15), "metal_sombre", f"RadioPied{k}", 6)
    for h in range(3, 30, 4):
        block((3.6, 0.12, 0.12), (38, 35.6, h), "metal_sombre", f"RadioBarre{h}", 0.0)
        block((0.12, 3.6, 0.12), (39.6, 34, h + 2), "metal_sombre", f"RadioBarreB{h}", 0.0)
    dome(0.7, (38, 34, 31), "neon_rose", "RadioLampe")
