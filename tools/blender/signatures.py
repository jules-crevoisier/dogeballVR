"""Props signature de chaque carte, posés hors de l'aire de jeu (sans collision) : ce qui donne son identité au quartier.

    chantier  (Fosse croisée) : grue à tour profilée, échafaudages à bâches drapées, bétonnière sculptée, cônes
    coucher   (Tour 4v4)      : gratte-ciel art déco à flèche & dôme, enseigne « ZÉNITH » galbée, nuages sculptés
    nuit      (Néon Court)    : étals à auvents drapés ondulés, chaînettes continues curve_tube + ampoules en goutte
    brume     (La Fosse)      : piles de conteneurs, portique de quai, bittes lathe & cordages, phare, mouettes courbes

Axes comme map_toit (X longueur, Y largeur, Z haut).
"""
import math
import random

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

import kc
import kc_sculpt
from kc import block, dome, kmat, tube

QUEST = False


def _cone(r, h, loc, kind, name, verts=12):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r, radius2=r * 0.12, depth=h, location=(loc[0], loc[1], loc[2] + h / 2))
    o = bpy.context.active_object
    o.name = o.data.name = name
    o.data.materials.append(kmat(kind))
    for p in o.data.polygons:
        p.use_smooth = True
    return o


def _beam(a, b, r, kind, name, verts=6):
    a, b = Vector(a), Vector(b)
    d = b - a
    if d.length < 1e-5:
        return None
    o = tube(r, d.length, tuple((a + b) / 2), kind, name, verts)
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = d.to_track_quat("Z", "Y")
    return o


def _lattice(x, y, z0, z1, w, kind, name, step=2.8):
    h = w / 2
    for i, (dx, dy) in enumerate(((-h, -h), (h, -h), (h, h), (-h, h))):
        _beam((x + dx, y + dy, z0), (x + dx, y + dy, z1), 0.09, kind, f"{name}Montant{i}")
    z, k = z0, 0
    while z + step <= z1 + 0.01:
        zt = min(z + step, z1)
        for i, ((ax, ay), (bx, by)) in enumerate((((-h, -h), (h, -h)), ((h, -h), (h, h)), ((h, h), (-h, h)), ((-h, h), (-h, -h)))):
            _beam((x + ax, y + ay, z), (x + bx, y + by, zt), 0.045, kind, f"{name}X{k}_{i}")
        z += step
        k += 1


def _text(body, loc, size, kind, name, rot=(math.pi / 2, 0, 0)):
    bpy.ops.object.text_add(location=loc, rotation=rot)
    t = bpy.context.active_object
    t.data.body, t.data.size, t.data.extrude, t.data.align_x = body, size, 0.03 if size < 1 else 0.06, "CENTER"
    t.data.resolution_u = 1
    bpy.ops.object.convert(target="MESH")
    t = bpy.context.active_object
    t.name = name
    t.data.materials.clear()
    t.data.materials.append(kmat(kind))
    return t


def _draped_cloth_grid(center, size_u: float, size_v: float, nu: int, nv: int, wave_amp: float, mat, name: str,
                       rot=(0, 0, 0), wave_dir: str = "u", droop: float = 0.0):
    """Panneau de tissu sculpté ondulé (auvents drapés ou bâches de chantier)."""
    bm = bmesh.new()
    verts = []
    for iu in range(nu + 1):
        u = iu / nu
        x = (u - 0.5) * size_u
        row = []
        for iv in range(nv + 1):
            v = iv / nv
            y = (v - 0.5) * size_v
            if wave_dir == "u":
                w = math.sin(u * math.pi * 6.0) * wave_amp * math.sin(v * math.pi * 0.85)
            else:
                w = (math.sin(u * math.pi * 3.5) * math.cos(v * math.pi * 2.5)) * wave_amp
            sag = -droop * math.sin(v * math.pi)
            row.append(bm.verts.new((x, y, w + sag)))
        verts.append(row)
    for iu in range(nu):
        for iv in range(nv):
            bm.faces.new((verts[iu][iv], verts[iu + 1][iv], verts[iu + 1][iv + 1], verts[iu][iv + 1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    m = Matrix.Translation(Vector(center)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def _teardrop_bulb(loc, scale: float, kind: str, name: str):
    """Ampoule soufflée en goutte (lathe) avec collet."""
    prof = [
        (0.0, 0.0),
        (0.048 * scale, -0.04 * scale),
        (0.105 * scale, -0.17 * scale),
        (0.072 * scale, -0.28 * scale),
        (0.0, -0.33 * scale),
    ]
    return kc_sculpt.lathe(prof, segments=6 if QUEST else 8, mat=kmat(kind), name=name, smooth=True, loc=loc)


def _seagull(loc, rot_z: float, span: float, bank: float, name: str):
    """Mouette stylisée en silhouette courbe aérodynamique (aile en M douce + fuselage fuselé)."""
    bm = bmesh.new()
    # Fuselage mince (tête -> queue)
    f_pts = [(0.0, 0.42 * span * 0.5, 0.02), (0.04, 0.0, 0.04), (-0.04, 0.0, 0.04), (0.0, -0.38 * span * 0.5, 0.0)]
    fv = [bm.verts.new(p) for p in f_pts]
    bm.faces.new((fv[0], fv[1], fv[3], fv[2]))
    # Deux ailes courbes effilées en M
    for sgn in (-1, 1):
        stations = [
            (0.02,  0.14,  0.00, 0.02),
            (0.28,  0.12,  0.18, 0.14),
            (0.58,  0.08,  0.24, 0.16),
            (0.86,  0.02,  0.12, 0.09),
            (1.00, -0.06, -0.02, 0.03),
        ]
        rings = []
        for u, y_off, z_off, chord in stations:
            x = sgn * u * span * 0.5
            pts = [
                (x, y_off + chord, z_off),
                (x, y_off, z_off + 0.025),
                (x, y_off - chord, z_off),
                (x, y_off, z_off - 0.015),
            ]
            rings.append([bm.verts.new(p) for p in pts])
        for ra, rb in zip(rings[:-1], rings[1:]):
            for j in range(4):
                k = (j + 1) % 4
                bm.faces.new((ra[j], ra[k], rb[k], rb[j]) if sgn > 0 else (ra[j], rb[j], rb[k], ra[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    m = Matrix.Translation(Vector(loc)) @ Euler((0.0, bank, rot_z), "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(kmat("peinture_blanche"))
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


# ------------------------------------------------------------------ chantier
def chantier(HX, HY):
    # Grue à tour affinée : mât treillis ancré sur la dalle nord-ouest, contre-flèche lestée, cabine vitrée, câble courbe
    gx, gy, top = -HX + 3.2, HY + 3.9, 28.0
    block((4.0, 3.8, 1.0), (gx, gy, 0.5), "beton", "GrueSocle", 0.08)
    _lattice(gx, gy, 1.0, top, 1.8, "danger_ligne", "GrueMat", step=3.2 if QUEST else 2.6)
    jib_dir = Vector((1.0, -0.75, 0.0)).normalized()
    tip = Vector((gx, gy, top + 1.0)) + jib_dir * 28.0
    back = Vector((gx, gy, top + 1.0)) - jib_dir * 9.5
    for dz, r in ((0.0, 0.16), (1.4, 0.10)):
        _beam((gx, gy, top + 1.0 + dz), tuple(tip + Vector((0, 0, dz * 0.3))), r, "danger_ligne", f"GrueFleche{dz}")
        _beam((gx, gy, top + 1.0 + dz), tuple(back + Vector((0, 0, dz * 0.3))), r, "danger_ligne", f"GrueContre{dz}")
    for k in range(10 if QUEST else 12):
        p = Vector((gx, gy, top + 1.0)) + jib_dir * (k * 2.2)
        if (p - Vector((gx, gy, top + 1.0))).length < 26.5:
            _beam(tuple(p), tuple(p + jib_dir * 2.2 + Vector((0, 0, 1.4 - k * 0.03))), 0.045, "danger_ligne", f"GrueTreillis{k}")
    _beam((gx, gy, top + 1.0), (gx, gy, top + 6.0), 0.14, "danger_ligne", "GruePoincon")
    _beam((gx, gy, top + 6.0), tuple(tip), 0.03, "metal_sombre", "GrueTirant")
    _beam((gx, gy, top + 6.0), tuple(back), 0.03, "metal_sombre", "GrueTirantB")
    block((2.8, 2.0, 2.2), tuple(back + Vector((0, 0, -1.3))), "beton", "GrueLest", 0.08)
    # Cabine Streamline vitrée
    block((1.9, 1.9, 1.9), (gx + 1.5, gy - 1.1, top - 0.6), "peinture_blanche", "GrueCabine", 0.14)
    import lib
    lib.box((1.5, 0.10, 1.0), (gx + 1.5, gy - 2.06, top - 0.35), kc.glass_mat("verre_stade", alpha=0.18), "GrueVitre", 0.0)
    dome(0.26, tuple(tip + Vector((0, 0, 0.32))), "neon_orange", "GrueFeu")

    # Chariot + câble courbe balancé + poutrelle d'acier profilée
    hook = Vector((gx, gy, top + 1.0)) + jib_dir * 19.0
    block((1.4, 1.2, 0.45), tuple(hook), "metal_sombre", "GrueChariot", 0.05)
    cable_pts = [
        tuple(hook + Vector((0.0, 0.0, -0.2))),
        tuple(hook + Vector((0.08, -0.05, -4.0))),
        tuple(hook + Vector((-0.05, 0.05, -8.5))),
        tuple(hook + Vector((0.0, 0.0, -11.5))),
    ]
    kc_sculpt.curve_tube(cable_pts, radius=0.032, bevel_res=1, res_u=4, mat=kmat("metal_sombre"), name="GrueCable")
    block((0.65, 0.65, 0.55), tuple(hook + Vector((0, 0, -11.6))), "metal_sombre", "GrueMoufle", 0.06)
    block((6.2, 0.52, 0.52), tuple(hook + Vector((0, 0, -12.2))), "tuyau", "GruePoutre", 0.06)

    # Échafaudage avec bâches drapées sculptées le long du côté sud, hors parapet
    y0 = -HY - 4.3
    for i in range(9):
        x = -HX + 4 + i * 3.6
        for dy in (0, 1.4):
            _beam((x, y0 - dy, 0), (x, y0 - dy, 9.0), 0.06, "metal_sombre", f"EchafPoteau{i}_{dy}")
        for z in (3.0, 6.0, 9.0):
            block((3.6, 1.6, 0.12), (x + 1.8, y0 - 0.7, z), "bois", f"EchafPlancher{i}_{z}", 0.0)
    for k in range(4):
        bx = -HX + 7.2 + k * 8.2
        mat_bache = kmat("tuyau" if k % 2 == 0 else "herbe")
        _draped_cloth_grid((bx, y0 - 1.52, 5.2), 7.0, 5.4, 8 if not QUEST else 5, 4 if not QUEST else 3,
                           0.16, mat_bache, f"Bache{k}", rot=(math.pi * 0.5, 0.0, 0.0), wave_dir="v", droop=0.08)

    rnd = random.Random(5)
    for i in range(8 if QUEST else 10):
        x, y = rnd.uniform(-HX, HX), (HY + 3.2) * (1 if i % 2 else -1)
        _cone(0.28, 0.75, (x, y, 0), "tuyau", f"Cone{i}", verts=10 if QUEST else 12)
        tube(0.30, 0.08, (x, y, 0.04), "metal_sombre", f"ConeBase{i}", 10)
    for i, x in enumerate((-10, -3, 6, 13)):
        block((2.2, 0.14, 0.36), (x, HY + 4.4, 0.9), "danger", f"Barriere{i}", 0.03)
        for dx in (-0.9, 0.9):
            block((0.12, 0.5, 0.9), (x + dx, HY + 4.4, 0.45), "peinture_blanche", f"BarrierePied{i}{dx}", 0.02)

    # Bétonnière sculptée avec tambour poire (lathe) posée sur la dalle nord
    mx, my = HX - 8.5, HY + 4.2
    block((4.2, 2.2, 2.2), (mx, my, 1.1), "brique_jaune", "BetonniereCaisse", 0.12)
    drum_prof = [(0.0, -1.3), (0.75, -1.2), (1.12, -0.4), (1.05, 0.5), (0.65, 1.2), (0.55, 1.4), (0.0, 1.4)]
    drum = kc_sculpt.lathe(drum_prof, segments=14 if not QUEST else 10, mat=kmat("tuyau"), name="BetonniereCuve", loc=(mx, my, 3.2))
    drum.rotation_euler = (0.0, math.pi / 2.6, 0.0)


# ------------------------------------------------------------------ coucher
def coucher(HX, HY):
    # Gratte-ciel art déco voisin à gradins arrondis & dôme
    x, y = HX + 22, HY + 20
    z = -30.0
    for k, (w, h) in enumerate(((18, 52), (14, 12), (10, 8), (6, 6))):
        block((w, w, h), (x, y, z + h / 2), "brique_jaune" if k % 2 == 0 else "beton_clair", f"DecoGradin{k}", 0.25 if not QUEST else 0.0)
        for sx in (-1, 1):
            block((0.25, w + 0.3, 0.25), (x + sx * w / 2, y, z + h), "neon_rose", f"DecoNeon{k}{sx}", 0.0)
        z += h
    kc_sculpt.lathe([(2.6, 0.0), (2.4, 3.0), (1.5, 7.0), (0.5, 12.0), (0.0, 14.5)], segments=14 if not QUEST else 10, mat=kmat("capuchon"), name="DecoFleche", loc=(x, y, z))
    dome(0.65, (x, y, z + 14.6), "neon_rose", "DecoFeu")

    # Panneau « ZÉNITH » avec cadre cintré curve_tube & ampoules en goutte
    py = HY + 6.5
    for i, px in enumerate((-8, 8)):
        _lattice(px, py, 0, 9, 0.8, "metal_sombre", f"PanneauPied{i}", step=3.0)
    block((20, 0.6, 5.2), (0, py, 11.4), "capuchon", "Panneau", 0.20)
    block((19.2, 0.12, 4.4), (0, py - 0.32, 11.4), "metal_bleu", "PanneauFond", 0.05)
    frame_pts = [(-9.8, py - 0.40, 9.0), (-9.8, py - 0.40, 13.8), (0.0, py - 0.40, 14.3), (9.8, py - 0.40, 13.8), (9.8, py - 0.40, 9.0)]
    kc_sculpt.curve_tube(frame_pts, radius=0.14, bevel_res=1, res_u=5, mat=kmat("neon_rose"), name="PanneauArcheNeon")
    _text("ZÉNITH", (0, py - 0.45, 10.3), 3.2, "neon_orange", "PanneauTexte", rot=(math.pi / 2, 0, math.pi))
    for i in range(7 if QUEST else 10):
        bx = -9.0 + i * (18.0 / (6 if QUEST else 9))
        _teardrop_bulb((bx, py - 0.50, 14.35), 1.3, "neon_jaune", f"PanneauAmpoule{i}")

    for i, (ax, ay) in enumerate(((-HX - 4.5, -HY - 1.0), (HX + 4.5, HY + 1.0))):
        _beam((ax, ay, 6.0), (ax, ay, 15.0), 0.08, "metal_sombre", f"Antenne{i}")
        dome(0.24, (ax, ay, 15.2), "neon_rose", f"AntenneFeu{i}")

    # Nuages rosés sculptés au coucher (ellipsoïdes organiques doux)
    for i in range(5):
        a = i / 5 * math.tau + 0.4
        cx, cy, cz = math.cos(a) * 135, math.sin(a) * 115, 36 + i * 5
        for j in range(2 if QUEST else 3):
            o = dome(8.0 + j * 2.5, (cx + (j - 1) * 11.0, cy, cz + (j % 2) * 2.0), "neon_rose", f"Nuage{i}_{j}", scale=(1.8, 0.85, 0.35))
            o.rotation_euler = (0, 0, a + math.pi * 0.5)


# ------------------------------------------------------------------ nuit
def nuit(HX, HY):
    rnd = random.Random(11)
    awn = ["orange_equipe", "bleu_equipe", "danger_ligne", "neon_vert", "peinture_blanche"]
    signs = ["RAMEN", "TACOS", "DISCS", "FRIES", "CAFÉ", "TOYS"]
    k = 0
    for sy in (-1, 1):
        for i in range(4 if QUEST else 6):
            x = -HX + 2.8 + i * (2 * HX - 5.6) / (3 if QUEST else 5)
            y = sy * (HY + 4.6)
            block((3.4, 1.6, 1.0), (x, y, 0.5), "bois", f"EtalComptoir{k}", 0.04)
            for dx in (-1.6, 1.6):
                for dy in (-0.75, 0.75):
                    _beam((x + dx, y + dy, 0), (x + dx, y + dy, 2.6), 0.05, "metal_sombre", f"EtalPoteau{k}{dx}{dy}")
            c1 = awn[k % len(awn)]
            _draped_cloth_grid((x, y - sy * 0.25, 2.78), 3.6, 2.25, 6 if QUEST else 8, 2 if QUEST else 3,
                               0.075, kmat(c1), f"AuventDrape{k}", rot=(sy * 0.28, 0.0, 0.0), wave_dir="u", droop=0.05)
            kc_sculpt.curve_tube([(x - 1.8, y - sy * 1.32, 2.45), (x, y - sy * 1.35, 2.49), (x + 1.8, y - sy * 1.32, 2.45)],
                                 radius=0.03, bevel_res=0, res_u=2, mat=kmat("peinture_blanche"), name=f"AuventTringle{k}")
            block((2.6, 0.12, 0.5), (x, y - sy * 0.82, 3.28), "capuchon", f"EtalEnseigne{k}", 0.04)
            _text(signs[k % len(signs)], (x, y - sy * 0.90, 3.10), 0.36, ["neon_rose", "neon_cyan", "neon_jaune", "neon_vert"][k % 4],
                  f"EtalTexte{k}", rot=(math.pi / 2, 0, 0 if sy > 0 else math.pi))
            for j in range(1 if QUEST else 2):
                _teardrop_bulb((x - 0.6 + j * 1.2, y - sy * 0.15, 2.48), 1.30, "neon_jaune", f"Lanterne{k}_{j}")
            for j in range(1 if QUEST else 2):
                block((0.5, 0.4, 0.3), (x - 0.8 + j * 1.2, y + sy * 0.3, 1.15), "bois", f"Cageot{k}_{j}", 0.02)
            k += 1

    # Guirlandes en vraies chaînettes continues curve_tube + ampoules soufflées en goutte
    poles = [(-HX - 1.8, -HY - 2.6), (HX + 1.8, -HY - 2.6), (HX + 1.8, HY + 2.6), (-HX - 1.8, HY + 2.6), (0, -HY - 2.6), (0, HY + 2.6)]
    for i, (px, py) in enumerate(poles):
        _beam((px, py, 0), (px, py, 9.5), 0.10, "metal_sombre", f"GuirlandeMat{i}")
    pairs = [(0, 2), (1, 3), (4, 5), (0, 5), (1, 5), (3, 4), (2, 4)]
    n = 0
    for pid, (a, b) in enumerate(pairs):
        pa, pb = Vector((*poles[a], 9.35)), Vector((*poles[b], 9.35))
        cable_steps = 7 if QUEST else 9
        cable_pts = []
        for s in range(cable_steps + 1):
            t = s / cable_steps
            p = pa.lerp(pb, t)
            p.z -= math.sin(t * math.pi) * 1.45
            cable_pts.append(tuple(p))
        kc_sculpt.curve_tube(cable_pts, radius=0.020, bevel_res=0, res_u=2 if QUEST else 3, mat=kmat("metal_sombre"), name=f"GuirlandeFil{pid}")

        bulb_count = 6 if QUEST else 9
        for s in range(1, bulb_count):
            t = s / bulb_count
            p = pa.lerp(pb, t)
            p.z -= math.sin(t * math.pi) * 1.45
            _teardrop_bulb(tuple(p), 1.05, "neon_jaune" if s % 3 else "neon_orange", f"Ampoule{n}")
            n += 1

    # Grande enseigne verticale « MARCHÉ » galbée
    block((2.2, 0.65, 12.2), (HX + 6.5, 0, 6.1), "capuchon", "MarcheEnseigne", 0.16)
    kc_sculpt.curve_tube([(HX + 6.15, -1.1, 0.3), (HX + 6.15, -1.1, 12.0), (HX + 6.15, 0.0, 12.4), (HX + 6.15, 1.1, 12.0), (HX + 6.15, 1.1, 0.3)],
                         radius=0.08, bevel_res=0, res_u=3, mat=kmat("neon_cyan"), name="MarcheCadre")
    for j, ch in enumerate("MARCHÉ"):
        _text(ch, (HX + 6.14, 0, 10.6 - j * 1.75), 1.4, "neon_rose", f"MarcheLettre{j}", rot=(math.pi / 2, 0, -math.pi / 2))


# ------------------------------------------------------------------ brume
def brume(HX, HY):
    rnd = random.Random(21)
    cols = ["orange_equipe", "metal_bleu", "brique", "herbe", "brique_jaune", "peinture_blanche"]

    def container(x, y, z, rotz, name):
        c = cols[rnd.randrange(len(cols))]
        block((6.0, 2.4, 2.6), (x, y, z + 1.3), c, name, 0.05, rot=(0, 0, rotz))
        if not QUEST:
            for r in range(6):
                dx = -2.25 + r * 0.90
                block((0.10, 2.46, 2.35), (x + dx * math.cos(rotz), y + dx * math.sin(rotz), z + 1.3), c, f"{name}N{r}", 0.0, rot=(0, 0, rotz))
    k = 0
    for sx in (-1, 1):
        for col in range(3):
            for lv in range(rnd.randint(1, 3)):
                container(sx * (HX + 7 + lv * 0.1), -7 + col * 7, lv * 2.6, math.pi / 2, f"Conteneur{k}")
                k += 1

    # Portique de quai raffiné au nord
    gy = HY + 9.0
    for i, gx in enumerate((-12.0, 12.0)):
        for dy in (-3.0, 3.0):
            _beam((gx, gy + dy, 0.0), (gx * 0.94, gy + dy * 0.82, 22.4), 0.40, "brique", f"PortiqueJambe{i}{dy}", verts=8)
        _beam((gx, gy - 2.6, 11.0), (gx, gy + 2.6, 11.0), 0.22, "brique", f"PortiqueTraverse{i}")
    block((34.0, 3.2, 2.2), (0.0, gy - 6.0, 23.0), "brique", "PortiquePoutre", 0.14)
    block((30.0, 1.3, 1.4), (0.0, gy + 3.0, 23.4), "brique", "PortiquePoutreArriere", 0.12)
    block((4.4, 3.8, 3.2), (-2.0, gy - 6.0, 20.6), "peinture_blanche", "PortiqueChariot", 0.14)
    for dx in (-1.2, 1.2):
        pts = [(-2 + dx, gy - 6, 19.0), (-2 + dx - 0.04, gy - 6.03, 14.5), (-2 + dx, gy - 6, 10.0)]
        kc_sculpt.curve_tube(pts, radius=0.045, bevel_res=1, res_u=4, mat=kmat("metal_sombre"), name=f"PortiqueCable{dx}")
    container(-2.0, gy - 6.0, 7.4, 0.0, "ConteneurSuspendu")

    # Bittes d'amarrage sculptées (lathe) + cordages courbes curve_tube
    bol_prof = [(0.0, 0.0), (0.42, 0.0), (0.40, 0.14), (0.26, 0.22), (0.26, 0.62), (0.36, 0.74), (0.32, 0.88), (0.0, 0.92)]
    for i in range(6):
        bx = -HX + 3.0 + i * (2 * HX - 6.0) / 5.0
        by = -HY - 3.4
        kc_sculpt.lathe(bol_prof, segments=10 if QUEST else 14, mat=kmat("metal_sombre"), name=f"Bitte{i}", smooth=True, loc=(bx, by, 0.0))
        if not QUEST and i < 5:
            nx = -HX + 3.0 + (i + 1) * (2 * HX - 6.0) / 5.0
            kc_sculpt.curve_tube([(bx, by, 0.35), ((bx + nx) * 0.5, by - 0.45, 0.08), (nx, by, 0.35)],
                                 radius=0.045, bevel_res=1, res_u=4, mat=kmat("bois"), name=f"Cordage{i}")

    # Phare rayé sculpté (lathe continu + galerie + verre_stade + coupole)
    lx, ly = -HX - 24.0, -HY - 30.0
    for j in range(6):
        r0, r1 = 2.4 - j * 0.15, 2.25 - j * 0.15
        kc_sculpt.lathe([(r0, 0.0), (r1, 3.0)], segments=14 if QUEST else 20,
                        mat=kmat("peinture_blanche" if j % 2 == 0 else "orange_equipe"), name=f"Phare{j}", smooth=True, loc=(lx, ly, j * 3.0))
    kc_sculpt.lathe([(1.55, 18.0), (1.95, 18.2), (1.95, 18.55), (1.45, 18.55)], segments=16, mat=kmat("capuchon"), name="PhareGalerie", loc=(lx, ly, 0.0))
    tube(1.45, 2.0, (lx, ly, 19.5), "neon_jaune", "PhareLanterne", 14)
    kc_sculpt.lathe([(1.58, 20.5), (1.58, 22.1)], segments=14, mat=kc.glass_mat("verre_stade", alpha=0.18), name="PhareVitre", loc=(lx, ly, 0.0))
    kc_sculpt.lathe([(1.92, 22.0), (1.55, 22.8), (0.65, 23.8), (0.12, 24.6), (0.0, 25.4)], segments=14, mat=kmat("capuchon"), name="PhareToit", loc=(lx, ly, 0.0))

    # Mouettes en silhouettes courbes élégantes
    for i in range(3 if QUEST else 4):
        mx, my, mz = rnd.uniform(-20, 20), HY + rnd.uniform(4, 14), rnd.uniform(14, 20)
        _seagull((mx, my, mz), rot_z=rnd.uniform(-0.8, 0.8), span=rnd.uniform(1.8, 2.3), bank=rnd.uniform(-0.25, 0.25), name=f"Mouette{i}")


SIGNATURES = {"chantier": chantier, "coucher": coucher, "nuit": nuit, "brume": brume}
