"""Immeubles détaillés de la ville autour de l'arène (DA rétro années 50-60 × Streamline Moderne : brique, béton crème,
corniches à gradins, dômes rétro, réservoirs bombés, enseignes néon galbées).

Six types sont cuits une fois, puis placés en copies liées (glTF : maillage partagé) sur les premiers anneaux de la
ville ; les anneaux lointains restent des silhouettes légères (map_toit.build_ville).

Repère d'un immeuble : origine au pied, centre ; façade principale vers -Y.
"""
import math
import random

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

import kc_sculpt
import lib
from props_kit import C, Prop, TAU, box, cyl, mix, sstep, text_mesh

FLOOR = 3.3
QUEST = False


def _lathe_piece(prof, n=12, loc=(0, 0, 0), name="Lathe"):
    bm = bmesh.new()
    rings = []
    for r, z in prof:
        if r <= 1e-4:
            rings.append([bm.verts.new((0.0, 0.0, z))])
        else:
            rings.append([bm.verts.new((r * math.cos(TAU * k / n), r * math.sin(TAU * k / n), z)) for k in range(n)])
    for a, b in zip(rings[:-1], rings[1:]):
        if len(a) == 1 and len(b) > 1:
            for k in range(n):
                bm.faces.new((a[0], b[k], b[(k + 1) % n]))
        elif len(a) > 1 and len(b) == 1:
            for k in range(n):
                bm.faces.new((a[k], b[0], a[(k + 1) % n]))
        elif len(a) > 1 and len(b) > 1:
            for k in range(n):
                bm.faces.new((a[k], a[(k + 1) % n], b[(k + 1) % n], b[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.transform(bm, matrix=Matrix.Translation(Vector(loc)), verts=bm.verts)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    return ob


def facade(P, rnd, w, floors, y, wall, trim, bay=3.4, depth=0.35, lit=None, rot=0.0, cx=0.0):
    """Façade rythmée en volume devant un vitrage continu (optimisée en polygones sans biseaux superflus)."""
    nb = max(2, int(w / bay))
    bw = w / nb
    H = floors * FLOOR
    ca, sa = math.cos(rot), math.sin(rot)

    def at(x, yy, z):
        return (cx + x * ca - yy * sa, x * sa + yy * ca, z)

    def add(size, loc, col, **kw):
        sx, sy, sz = size
        if abs(sa) > 0.5:
            sx, sy = sy, sx
        P.add(box((sx, sy, sz), at(*loc), bev=0.0, seg=1), col, **kw)

    z0 = FLOOR * 1.25
    gw, gh = w - 0.2, H - z0
    gx, gy, gz = at(0, y + depth, z0 + gh / 2)
    sx, sy = (gw, 0.1) if abs(sa) < 0.5 else (0.1, gw)
    P.add(box((sx, sy, gh), (gx, gy, gz), bev=0.0, seg=1),
          lambda p, n, f: mix(C("#121A30"), C("#2E4672"), 0.5 + 0.5 * math.sin(p.z * 0.37 + p.x * 0.21)),
          wear=0, grime=0, noise_amt=0.0, rough=0.22)

    if not QUEST and abs(sa) < 0.5:
        for i in range(nb):
            x = -w / 2 + (i + 0.5) * bw
            add((0.09, 0.12, gh), (x, y + depth - 0.08, z0 + gh / 2), trim, wear=0.2, grime=0)
    for i in range(nb + 1):
        x = -w / 2 + i * bw
        add((0.45, depth + 0.2, gh), (x, y + depth / 2, z0 + gh / 2), wall, wear=0.4)
    step_f = 2 if (QUEST or abs(sa) > 0.5) else 1
    for k in range(0, floors - 1, step_f):
        z = z0 + k * FLOOR
        add((w, depth + 0.1, 0.95), (0, y + depth / 2, z + 0.47), wall, wear=0.4)
        if not QUEST and abs(sa) < 0.5 and k % 2 == 0:
            add((w + 0.1, depth + 0.28, 0.12), (0, y + 0.02, z + 0.98), trim, wear=0.5)
    if lit is not None:
        for k in range(0, floors - 1, 2 if QUEST else 1):
            for i in range(nb):
                if rnd.random() < (0.12 if QUEST else 0.16):
                    x = -w / 2 + (i + 0.5) * bw
                    z = z0 + k * FLOOR + 0.95 + (FLOOR - 0.95) / 2
                    lx, ly, lz = at(x, y + depth - 0.08, z)
                    sxx, syy = (bw - 0.6, 0.04) if abs(sa) < 0.5 else (0.04, bw - 0.6)
                    lit.append(box((sxx, syy, FLOOR - 1.2), (lx, ly, lz), bev=0.0, seg=1))
    return nb


def storefront(P, rnd, w, y, wall, awning, rot=0.0, sign=None, cx=0.0):
    ca, sa = math.cos(rot), math.sin(rot)

    def at(x, yy, z):
        return (cx + x * ca - yy * sa, x * sa + yy * ca, z)

    def sz(sx, sy, s):
        return (sy, sx, s) if abs(sa) > 0.5 else (sx, sy, s)

    zt = FLOOR * 1.25
    P.add(box(sz(w, 0.5, 0.7), at(0, y + 0.1, zt - 0.35), bev=0.0, seg=1), "#2C2F3E", wear=0.5)
    P.add(box(sz(w - 1.2, 0.1, zt - 1.0), at(0, y + 0.5, (zt - 1.0) / 2 + 0.1), bev=0.0, seg=1),
          lambda p, n, f: mix(C("#F6C56A"), C("#7A5A3A"), sstep(0.2, zt - 1.0, p.z) * 0.7), wear=0, grime=0, noise_amt=0, rough=0.15)
    for x in (-w / 2 + 0.3, w / 2 - 0.3):
        P.add(box(sz(0.6, 0.6, zt), at(x, y + 0.2, zt / 2), bev=0.0, seg=1), wall, wear=0.5)
    n = 1 if QUEST else max(3, int(w / 1.8))
    a1, a2 = C(awning), C("#F2EFE6")
    for i in range(n):
        x = -w / 2 + 0.7 + (i + 0.5) * (w - 1.4) / n
        P.add(box(sz((w - 1.4) / n, 1.4, 0.08), at(x, y - 0.5, zt - 0.9), rot=(math.radians(-18), 0, rot), bev=0.0, seg=1),
              a1 if i % 2 == 0 else a2, wear=0.2, grime=0.3)
    if sign and not QUEST:
        t = text_mesh(sign, size=0.9, extrude=0.04, loc=at(0, y - 0.25, zt - 0.35), rot=(math.pi / 2, 0, rot), res=1, name="enseigne")
        P.light(t, kind=rnd.choice(["neon_rose", "neon_cyan", "neon_jaune", "neon_orange"]))


SIGNS = ["HOTEL", "JAZZ", "TAXI", "BAR", "OPEN", "ZIP"]
NEONS = ["neon_rose", "neon_cyan", "neon_jaune", "neon_orange", "neon_vert"]


def wall_sign(P, rnd, x, y, zc, text):
    """Enseigne verticale Streamline Moderne à caisson cintré & tube néon galbé."""
    n = len(text)
    h = n * 1.2 + 0.8
    P.add(box((1.7, 0.30, h), (x, y - 0.4, zc), bev=0.0, seg=1), "#1E2130", wear=0.4, grime=0)
    P.add(_lathe_piece([(0.85, 0.0), (0.85, 0.30), (0.55, 0.65), (0.0, 0.72)], n=8, loc=(x, y - 0.4, zc + h * 0.5), name="EnseigneDome"), "#2E354B", wear=0.5)
    kind = rnd.choice(NEONS)
    for i, ch in enumerate(text):
        t = text_mesh(ch, size=0.95, extrude=0.04, loc=(x, y - 0.6, zc + h / 2 - 0.85 - i * 1.2), rot=(math.pi / 2, 0, 0), res=1, name="lettre")
        P.light(t, kind=kind)
    arch_pts = [(x - 0.82, y - 0.57, zc - h * 0.46), (x - 0.82, y - 0.57, zc + h * 0.48), (x, y - 0.57, zc + h * 0.5 + 0.75), (x + 0.82, y - 0.57, zc + h * 0.48), (x + 0.82, y - 0.57, zc - h * 0.46)]
    arc = kc_sculpt.curve_tube(arch_pts, radius=0.055, bevel_res=0, res_u=2, name="EnseigneArc")
    P.light(arc, kind=kind)


def cornice(P, w, d, H, col, crown=False, roof_style="flat"):
    """Corniche à gradins + variétés organiques de toiture (dôme rétro, réservoir bombé, enseigne galbée)."""
    P.add(box((w + 0.5, d + 0.5, 0.35), (0, 0, H + 0.17), bev=0.0, seg=1), col, wear=0.6)
    P.add(box((w + 0.8, d + 0.8, 0.25), (0, 0, H + 0.47), bev=0.0, seg=1), col, wear=0.6)
    P.add(box((w + 0.2, d + 0.2, 0.9), (0, 0, H + 1.0), bev=0.0, seg=1), col, wear=0.5)
    if crown:
        for k, s in enumerate((0.7, 0.48)):
            P.add(box((w * s, d * s, 2.2), (0, 0, H + 1.4 + k * 2.2 + 1.1), bev=0.0, seg=1), col, wear=0.5)
        r_dom = min(w, d) * 0.22
        z_dom = H + 1.4 + 4.4
        dom = _lathe_piece([(r_dom, 0.0), (r_dom * 0.96, 1.0), (r_dom * 0.72, 2.2), (r_dom * 0.35, 3.0), (0.0, 3.3)], n=8 if QUEST else 12, loc=(0, 0, z_dom), name="CouronneDome")
        P.add(dom, "#4A6E8C", wear=0.45)
        P.add(cyl(0.10, 4.8, (0, 0, z_dom + 3.2), n=6), "#9AA2B6", wear=0.4)
    elif roof_style == "dome":
        r_dom = min(w, d) * 0.30
        P.add(cyl(r_dom * 1.08, 0.8, (0, 0, H + 1.45), n=10), col, wear=0.5)
        dom = _lathe_piece([(r_dom, 0.0), (r_dom * 0.94, 1.3), (r_dom * 0.62, 2.6), (0.0, 3.4)], n=8 if QUEST else 12, loc=(0, 0, H + 2.25), name="ToitDomeRetro")
        P.add(dom, "#2E758C", wear=0.4)


def water_tower(P, x, y, z):
    """Château d'eau bombé sur pilotis (tonneau convexe lathe + cerclages + cône)."""
    for k in range(4):
        a = TAU * k / 4 + TAU / 8
        P.add(cyl(0.10, 2.4, (x + math.cos(a) * 0.95, y + math.sin(a) * 0.95, z), n=6), "#3A3E52", wear=0.6, wear_col="#9A5A3A")
    P.add(cyl(1.38, 0.14, (x, y, z + 2.4), n=10), "#3A3E52", wear=0.6)

    def wood(p, n, f):
        a = math.atan2(p.y - y, p.x - x)
        return C("#9C6A40") * (0.9 + 0.1 * math.sin(a * 24))

    barrel_prof = [(1.22, 0.0), (1.36, 0.7), (1.40, 1.4), (1.36, 2.1), (1.24, 2.8)]
    P.add(_lathe_piece(barrel_prof, n=8 if QUEST else 12, loc=(x, y, z + 2.54), name="ReservoirBombe"), wood, wear=0.3, noise_amt=0.06)
    for hz in (0.6, 2.4):
        P.add(cyl(1.41, 0.08, (x, y, z + 2.54 + hz), n=10), "#3A3E52", wear=0.6)
    P.add(cyl(1.48, 1.0, (x, y, z + 5.34), n=10, r2=0.05), "#6A4A36", wear=0.4)


def bulged_tank(P, x, y, z):
    """Réservoir pressurisé horizontal bombé façon Streamline sur berceaux d'acier."""
    for dx in (-1.2, 1.2):
        P.add(box((0.35, 1.8, 0.9), (x + dx, y, z + 0.45), bev=0.0, seg=1), "#3A3E52", wear=0.5)
    tank_prof = [(0.0, -2.0), (0.68, -1.8), (0.92, -1.2), (0.96, 0.0), (0.92, 1.2), (0.68, 1.8), (0.0, 2.0)]
    ob = _lathe_piece(tank_prof, n=8 if QUEST else 10, loc=(0, 0, 0), name="ReservoirCapsule")
    ob.data.transform(Matrix.Translation(Vector((x, y, z + 1.4))) @ Matrix.Rotation(math.pi * 0.5, 4, "Y"))
    P.add(ob, "#C8D0DC", wear=0.45)


def roof_neon_marquee(P, rnd, w, d, H, sign_txt: str):
    """Enseigne néon galbée posée en toiture (arc Streamline + lettres lumineuses)."""
    if QUEST:
        return
    kind = rnd.choice(NEONS)
    arc_pts = [(-w * 0.34, -d * 0.25, H + 1.5), (-w * 0.34, -d * 0.25, H + 4.0), (0.0, -d * 0.25, H + 5.1), (w * 0.34, -d * 0.25, H + 4.0), (w * 0.34, -d * 0.25, H + 1.5)]
    P.add(kc_sculpt.curve_tube(arc_pts, radius=0.12, bevel_res=0, res_u=2, name="MarqueeArmature"), "#262B3D", wear=0.4)
    P.light(kc_sculpt.curve_tube([(p[0], p[1] - 0.14, p[2]) for p in arc_pts[1:-1]], radius=0.07, bevel_res=0, res_u=2, name="MarqueeNeon"), kind=kind)
    t = text_mesh(sign_txt, size=1.4, extrude=0.04, loc=(0.0, -d * 0.25 - 0.16, H + 3.0), rot=(math.pi / 2, 0, 0), res=1, name="MarqueeText")
    P.light(t, kind=kind)


def fire_escape(P, x0, y, floors, w=3.4, rot=0.0, cx=0.0):
    ca, sa = math.cos(rot), math.sin(rot)

    def at(x, yy, z):
        return (cx + x * ca - yy * sa, x * sa + yy * ca, z)

    def sz(sx, sy, s):
        return (sy, sx, s) if abs(sa) > 0.5 else (sx, sy, s)

    col = "#2D3142"
    for k in range(1, floors, 3):
        z = FLOOR * 1.25 + (k - 1) * FLOOR
        P.add(box(sz(w, 1.1, 0.08), at(x0, y - 0.55, z), bev=0.0, seg=1), col, wear=0.8, wear_col="#9A5A3A", grime=0)
        P.add(box(sz(w, 0.06, 0.06), at(x0, y - 1.1, z + 0.95), bev=0.0, seg=1), col, wear=0.8, grime=0)
        for i in (-1, 1):
            P.add(box(sz(0.05, 0.05, 0.95), at(x0 + i * w * 0.45, y - 1.1, z + 0.47), bev=0.0, seg=1), col, wear=0.5, grime=0)
        if k < floors - 2:
            dz = FLOOR * 3
            ang = math.atan2(dz, w * 0.8)
            P.add(box(sz(math.hypot(w * 0.8, dz), 0.7, 0.07), at(x0, y - 0.6, z + dz / 2), rot=(0, (-1 if (k // 3) % 2 else 1) * ang, rot), bev=0.0, seg=1),
                  col, wear=0.6, grime=0)


def rooftop_clutter(P, rnd, w, d, H):
    for _ in range(2):
        x, y = rnd.uniform(-w / 3, w / 3), rnd.uniform(-d / 3, d / 3)
        P.add(box((rnd.uniform(1.2, 2.2), rnd.uniform(1.0, 1.6), rnd.uniform(0.8, 1.3)), (x, y, H + 1.45 + 0.5), bev=0.0, seg=1), "#B9C0CE", wear=0.7)


STYLES = [
    # mur, garnitures, auvent, enseigne, étages, largeur, profondeur, couronne, toit_org, escalier
    ("#B5533C", "#E9DCC0", "#D9473A", "DINER", 9,  14, 12, False, "water_tower", True),
    ("#D9A441", "#F2EFE6", "#2B8C99", "RADIO", 12, 12, 12, True,  "dome",        False),
    ("#C2BCB4", "#5A6180", "#F4C431", "BOWL",  15, 16, 14, True,  "marquee",     True),
    ("#8E3F30", "#E9DCC0", "#3C78C8", "HOTEL", 11, 13, 11, False, "bulged_tank", False),
    ("#2B8C99", "#F2EFE6", "#FF6A1A", "SODA",  8,  11, 11, False, "dome",        True),
    ("#E9DCC0", "#B5533C", "#3F9A62", "CINE",  13, 15, 13, True,  "marquee",     False),
]


def building(i, seed=5):
    rnd = random.Random(seed + i * 17)
    wall_h, trim_h, awning, sign, floors, w, d, crown, roof_org, escape = STYLES[i]
    P = Prop(f"Bat{i}", ao_dist=1.2, ao_strength=0.6, rays=16 if QUEST else 20, grime_h=2.0)
    wall = C(wall_h)

    def wall_fn(p, n, f):
        return mix(wall * 0.8, wall, sstep(0.0, 8.0, p.z)) * (0.96 + 0.04 * math.sin(p.z * 7.0))

    H = floors * FLOOR
    lit = []
    P.add(box((w - 1.0, d - 1.0, H), (0, 0, H / 2), bev=0.0, seg=1), wall_fn, wear=0.3)
    facade(P, rnd, w, floors, -d / 2, wall_fn, trim_h, lit=lit)
    facade(P, rnd, d, floors, -w / 2, wall_fn, trim_h, lit=lit, rot=-math.pi / 2)
    facade(P, rnd, d, floors, -w / 2, wall_fn, trim_h, lit=lit, rot=math.pi / 2)
    storefront(P, rnd, w, -d / 2 - 0.05, wall_fn, awning, sign=sign)
    cornice(P, w, d, H, trim_h, crown, roof_style="dome" if roof_org == "dome" else "flat")
    zc = min(H - 7.0, 22.0)
    wall_sign(P, rnd, rnd.choice((-1, 1)) * (w / 2 - 1.6), -d / 2 - 0.35, zc, SIGNS[i % len(SIGNS)])
    if roof_org == "water_tower":
        water_tower(P, rnd.uniform(-w / 5, w / 5), rnd.uniform(0, d / 5), H + 1.45)
    elif roof_org == "bulged_tank":
        bulged_tank(P, 0.0, 0.0, H + 1.45)
    elif roof_org == "marquee":
        roof_neon_marquee(P, rnd, w, d, H, sign)
    if escape and not QUEST:
        fire_escape(P, 0, -w / 2 - 0.35, floors, w=min(4.0, d * 0.4), rot=-math.pi / 2)
    if not QUEST:
        rooftop_clutter(P, rnd, w, d, H)
    objs = P.bake()
    if lit:
        m = lib.mat("lumiere_fenetre", "#FFD9A0", emissive=1.2)
        for o in lit:
            o.data.materials.append(m)
        bpy.ops.object.select_all(action="DESELECT")
        for o in lit:
            o.select_set(True)
        bpy.context.view_layer.objects.active = lit[0]
        bpy.ops.object.join()
        lit[0].name = f"Bat{i}_fenetres"
        objs.append(lit[0])
    return objs, (w, d, H)


def place_ring(dist_scale=1.25, rings=((30, 12), (50, 14)), seed=3):
    """Cuit les six types puis les place en copies liées autour de l'arène, façade vers le centre."""
    types = [building(i) for i in range(len(STYLES))]
    rnd = random.Random(seed)
    for t in types:
        for o in t[0]:
            o.hide_render = True
    n = 0
    for dist, count in rings:
        for k in range(count):
            a = k / count * TAU + rnd.uniform(-0.06, 0.06)
            ti = rnd.randrange(len(types))
            objs, (w, d, H) = types[ti]
            dd = dist + rnd.uniform(0, 4) + d / 2
            x, y = math.cos(a) * dd * dist_scale, math.sin(a) * dd
            yaw = math.atan2(-y, -x) + math.pi / 2
            base = rnd.uniform(12, 20)
            for o in objs:
                c = o.copy()
                c.name = f"{o.name}_{n}"
                c.hide_render = False
                c.location = (x, y, -base)
                c.rotation_euler = (0, 0, yaw)
                bpy.context.collection.objects.link(c)
            n += 1
    for t in types:
        for o in t[0]:
            bpy.data.objects.remove(o, do_unlink=True)
    return n
