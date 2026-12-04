"""Stades esport sculptés AAA Streamline Moderne (Knockout City × Overwatch × EVA).

Génère dans `assets/models/` :
- solaris_dome.glb       (PC <= 46 000 tris)  & solaris_dome_quest.glb       (Quest <= 28 000 tris)
- helios_concourse.glb   (PC <= 46 000 tris)  & helios_concourse_quest.glb   (Quest <= 28 000 tris)
- tuto_arena.glb         (PC <= 46 000 tris)  & tuto_arena_quest.glb         (Quest <= 28 000 tris)

Règles critiques :
- Zone de jeu libre intacte (aucun obstacle au sol ni sous Z = 10 m au-dessus du court) :
  EsportStadiumBuilder.cs dessine déjà le tapis de jeu, lignes et tremplins.
- Matériaux nommés reconnus par KcShaders (beton_clair, beton, beton_zone, asphalte, metal_bleu,
  metal_sombre, brique, fenetres, bois, feuillage, peinture_blanche, neon_orange, neon_bleu, neon_cyan)
  + verre_dome / verre_stade (Alpha <= 0.18, préservés tels quels par KcShaders).

Usage :
    /home/antigravity/.local/blender/blender-4.2.5-linux-x64/blender --background --python tools/blender/stadiums_kc.py -- assets/models
"""
import math
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))

import bpy  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Euler, Matrix, Vector  # noqa: E402

import kc  # noqa: E402
import kc_sculpt  # noqa: E402
import lib  # noqa: E402
import quest  # noqa: E402

TAU = math.pi * 2.0


def _new_obj(bm, mat, name: str, smooth: bool = True):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    if mat:
        ob.data.materials.append(mat)
    for p in ob.data.polygons:
        p.use_smooth = smooth
    return ob


def _box(size, loc, kind_or_mat, name: str, bevel: float = 0.0, rot=(0, 0, 0), smooth: bool = False):
    mat = kc.kmat(kind_or_mat) if isinstance(kind_or_mat, str) else kind_or_mat
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0:
        edges = [e for e in bm.edges if e.is_manifold]
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, profile=0.6, affect="EDGES", clamp_overlap=True)
    m = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    return _new_obj(bm, mat, name, smooth=smooth or bevel > 0)


def _sweep_ring_loop(pts_2d, z0: float, z1: float, width: float, mat, name: str, closed: bool = True, smooth: bool = True):
    """Extrude une section rectangulaire [width x (z1-z0)] le long d'une boucle 2D [(x,y), ...]."""
    n = len(pts_2d)
    hw = width * 0.5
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
        in_p = Vector((px, py)) - nrm * hw
        out_p = Vector((px, py)) + nrm * hw
        ring = [
            bm.verts.new((in_p.x, in_p.y, z0)),
            bm.verts.new((out_p.x, out_p.y, z0)),
            bm.verts.new((out_p.x, out_p.y, z1)),
            bm.verts.new((in_p.x, in_p.y, z1)),
        ]
        rings.append(ring)
    limit = n if closed else n - 1
    for i in range(limit):
        ra = rings[i]
        rb = rings[(i + 1) % n]
        for j in range(4):
            k = (j + 1) % 4
            bm.faces.new((ra[j], ra[k], rb[k], rb[j]))
    if not closed:
        bm.faces.new(rings[0][::-1])
        bm.faces.new(rings[-1])
    return _new_obj(bm, mat, name, smooth=smooth)


def _rounded_rect_pts(hx: float, hy: float, r: float, arc_segs: int = 4):
    """Points 2D ordonnés CCW d'un rectangle aux coins arrondis."""
    r = min(r, hx * 0.48, hy * 0.48)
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


def _rounded_floor_frame(hx_in: float, hy_in: float, hx_out: float, hy_out: float, z_top: float, thick: float, mat, name: str):
    """Cadre d'esplanade entourant le court sans jamais pénétrer à l'intérieur ni z-fighter."""
    objs = []
    cz = z_top - thick * 0.5
    objs.append(_box((2 * hx_out, hy_out - hy_in, thick), (0.0,  (hy_out + hy_in) * 0.5, cz), mat, f"{name}_N"))
    objs.append(_box((2 * hx_out, hy_out - hy_in, thick), (0.0, -(hy_out + hy_in) * 0.5, cz), mat, f"{name}_S"))
    objs.append(_box((hx_out - hx_in, 2 * hy_in, thick), ( (hx_out + hx_in) * 0.5, 0.0, cz), mat, f"{name}_E"))
    objs.append(_box((hx_out - hx_in, 2 * hy_in, thick), (-(hx_out + hx_in) * 0.5, 0.0, cz), mat, f"{name}_O"))
    return objs


def _stadium_curve_pts(rx: float, ry: float, segs: int = 40, power: float = 2.6):
    """Boucle super-ellipse fluide pour amphithéâtre Streamline Moderne."""
    pts = []
    for i in range(segs):
        a = TAU * i / segs
        ca, sa = math.cos(a), math.sin(a)
        x = math.copysign(abs(ca) ** (2.0 / power), ca) * rx
        y = math.copysign(abs(sa) ** (2.0 / power), sa) * ry
        pts.append((x, y))
    return pts


def _build_curved_vault_glass(arc_xs_zs, ys, mat, name: str):
    """Panneaux vitrés courbes entre les nervures de voûte."""
    bm = bmesh.new()
    rings = []
    for y in ys:
        rings.append([bm.verts.new((x, y, z)) for (x, z) in arc_xs_zs])
    for ra, rb in zip(rings[:-1], rings[1:]):
        for i in range(len(ra) - 1):
            bm.faces.new((ra[i], ra[i + 1], rb[i + 1], rb[i]))
    return _new_obj(bm, mat, name, smooth=True)


def _skyline_ring(count: int, r_min: float, r_max: float, seed: int, quest_mode: bool,
                  h_range=(38.0, 65.0), y_bias: float = 1.0, x_bias: float = 1.2):
    """Couronne de gratte-ciels rétro-modernes à 360° (zéro vide infini)."""
    rnd = random.Random(seed)
    mats = ["beton_clair", "beton", "brique", "fenetres"]
    neons = ["neon_cyan", "neon_orange", "neon_bleu", "neon_rose"]
    objs = []
    for i in range(count):
        a = TAU * i / count + rnd.uniform(-0.08, 0.08)
        dist = rnd.uniform(r_min, r_max)
        x = math.cos(a) * dist * x_bias
        y = math.sin(a) * dist * y_bias
        w = rnd.uniform(9.5, 16.5)
        d = rnd.uniform(9.5, 16.5)
        h = rnd.uniform(*h_range)
        z_bot = -18.0
        z_top = z_bot + h
        yaw = math.atan2(-y, -x) + math.pi * 0.5
        kind = mats[i % len(mats)]
        objs.append(_box((w, d, h), (x, y, z_bot + h * 0.5), kind, f"SkyTower{i}", bevel=0.0 if quest_mode else 0.14, rot=(0, 0, yaw)))

        # Retrait Art Déco / Streamline en sommet
        if not quest_mode or i % 2 == 0:
            sw, sd, sh = w * 0.66, d * 0.66, rnd.uniform(4.5, 9.0)
            objs.append(_box((sw, sd, sh), (x, y, z_top + sh * 0.5), "beton_clair" if kind != "beton_clair" else "fenetres", f"SkyCrown{i}", rot=(0, 0, yaw)))
            top_z = z_top + sh
            # Couronne coupole rétro ou antenne lumineuse
            if i % 3 == 0:
                d_obj = kc_sculpt.lathe([(sw * 0.36, 0.0), (sw * 0.34, 1.4), (sw * 0.20, 2.8), (0.0, 3.6)], segments=12 if not quest_mode else 8, mat=kc.kmat("metal_bleu"), name=f"SkyDome{i}", loc=(x, y, top_z))
                objs.append(d_obj)
            elif i % 3 == 1:
                objs.append(_box((0.35, 0.35, 7.5), (x, y, top_z + 3.75), "metal_sombre", f"SkySpire{i}"))
                objs.append(_box((0.75, 0.75, 0.75), (x, y, top_z + 7.6), neons[i % len(neons)], f"SkyBeacon{i}"))
        if not quest_mode and i % 2 == 1:
            nk = neons[(i + 1) % len(neons)]
            fx = x - math.sin(yaw) * (d * 0.5 + 0.15)
            fy = y + math.cos(yaw) * (d * 0.5 + 0.15)
            objs.append(_box((w * 0.85, 0.25, 0.35), (fx, fy, z_top - 2.2), nk, f"SkyNeon{i}", rot=(0, 0, yaw)))
    return objs


def _planter_with_foliage(loc, size_xy, seed: int, quest_mode: bool, name: str):
    """Bac paysager Streamline avec feuillage multi-lobes (zéro boule uniforme)."""
    x, y, z = loc
    sx, sy = size_xy
    objs = []
    objs.append(_box((sx, sy, 0.62), (x, y, z + 0.31), "beton_clair", f"{name}_Bac", bevel=0.04 if not quest_mode else 0.0))
    objs.append(_box((sx + 0.08, sy + 0.08, 0.10), (x, y, z + 0.64), "bois", f"{name}_Rebord"))
    lobes = 5 if quest_mode else 9
    f1 = kc_sculpt.foliage_cluster(center=(x - sx * 0.22, y, z + 0.92), radius=min(sx, sy) * 0.42, lobes=lobes, seed=seed, mat=kc.kmat("feuillage"), name=f"{name}_BushA")
    if quest_mode:
        kc_sculpt.decimate_ratio(f1, 140)
    else:
        kc_sculpt.decimate_ratio(f1, 240)
    objs.append(f1)
    if sx > 2.4:
        f2 = kc_sculpt.foliage_cluster(center=(x + sx * 0.24, y, z + 0.88), radius=min(sx, sy) * 0.38, lobes=lobes, seed=seed + 19, mat=kc.kmat("feuillage"), name=f"{name}_BushB")
        kc_sculpt.decimate_ratio(f2, 130 if quest_mode else 220)
        objs.append(f2)
    return objs


# ================================================================== 1. SOLARIS DOME
def build_solaris_dome(quest_mode: bool = False):
    """Solaris Dome : zone libre [-20, 20] x [-15, 15], arche Bézier monumentale, oculus rayonnant, gradins courbes, skyline 360°."""
    lib.reset()
    hw, hd = 20.0, 15.0
    objs = []
    verre_stade = kc.glass_mat("verre_stade", color="#9ED6FF", alpha=0.16, roughness=0.06, metallic=0.12)
    verre_dome = kc.glass_mat("verre_dome", color="#B8E4FF", alpha=0.14, roughness=0.05, metallic=0.10)

    # 1. Esplanade périphérique (court libre à Z=0) + soubassement continu sous Z=-0.14
    objs.append(_box((76.0, 66.0, 0.45), (0.0, 0.0, -0.37), "beton", "SolarisFondation"))
    objs.extend(_rounded_floor_frame(hw + 0.65, hd + 0.65, 36.5, 31.5, -0.02, 0.22, "beton", "SolarisEsplanade"))
    objs.extend(_rounded_floor_frame(hw + 0.65, hd + 0.65, hw + 2.35, hd + 2.35, -0.01, 0.04, "beton_clair", "SolarisBordure"))

    # 2. Muret périphérique arrondi aux coins + balustrade vitrée bleutée (strictement hors [-20,20]x[-15,15])
    arc_s = 3 if quest_mode else 5
    wall_loop = _rounded_rect_pts(hw + 1.35, hd + 1.35, r=2.0, arc_segs=arc_s)
    objs.append(_sweep_ring_loop(wall_loop, 0.0, 1.12, 0.52, kc.kmat("beton_clair"), "SolarisMuret", closed=True))
    objs.append(_sweep_ring_loop(wall_loop, 1.10, 1.22, 0.58, kc.kmat("metal_sombre"), "SolarisMuretCap", closed=True))
    objs.append(_sweep_ring_loop(wall_loop, 1.22, 2.52, 0.08, verre_stade, "SolarisBalustradeVerre", closed=True))
    objs.append(_sweep_ring_loop(wall_loop, 2.52, 2.62, 0.14, kc.kmat("peinture_blanche"), "SolarisMainCourante", closed=True))

    # Liserés lumineux d'équipe (Ouest -X orange, Est +X bleu) sur les murets latéraux
    objs.append(_box((0.12, 2 * hd - 2.0, 0.12), (-hw - 1.06, 0.0, 0.96), "neon_orange", "SolarisNeonMuretO"))
    objs.append(_box((0.12, 2 * hd - 2.0, 0.12), ( hw + 1.06, 0.0, 0.96), "neon_bleu",   "SolarisNeonMuretE"))

    # Potelets métalliques le long de la balustrade
    post_step = 3 if quest_mode else 2
    for idx in range(0, len(wall_loop), post_step):
        px, py = wall_loop[idx]
        objs.append(_box((0.12, 0.12, 1.38), (px, py, 1.90), "metal_sombre", f"SolarisPotelet{idx}"))

    # 3. Gradins en amphithéâtre courbes & étagés + promenade haute (concentriques hors court)
    bowl_arc_s = 4 if quest_mode else 7
    tiers = 4 if quest_mode else 5
    for r_idx in range(tiers):
        rx = hw + 3.4 + r_idx * 1.85
        ry = hd + 3.4 + r_idx * 1.85
        z0 = r_idx * 0.85
        z1 = z0 + 0.85
        pts = _rounded_rect_pts(rx, ry, r=4.2 + r_idx * 1.2, arc_segs=bowl_arc_s)
        mat_tier = kc.kmat("beton_zone" if r_idx % 2 == 0 else "beton_clair")
        objs.append(_sweep_ring_loop(pts, max(0.0, z0 - 0.15), z1, 1.92, mat_tier, f"SolarisGradin{r_idx}", closed=True))
        if not quest_mode:
            objs.append(_sweep_ring_loop(pts, z1 - 0.06, z1 + 0.04, 1.96, kc.kmat("peinture_blanche"), f"SolarisNezGradin{r_idx}", closed=True))

    # Promenade haute & garde-corps sommital
    prom_rx, prom_ry = hw + 3.4 + tiers * 1.85 + 0.9, hd + 3.4 + tiers * 1.85 + 0.9
    prom_r = 4.2 + tiers * 1.2 + 0.6
    prom_z = tiers * 0.85
    prom_pts = _rounded_rect_pts(prom_rx, prom_ry, r=prom_r, arc_segs=bowl_arc_s)
    objs.append(_sweep_ring_loop(prom_pts, prom_z - 0.4, prom_z, 3.6, kc.kmat("beton_clair"), "SolarisPromenade", closed=True))
    rim_pts = _rounded_rect_pts(prom_rx + 1.5, prom_ry + 1.5, r=prom_r + 1.0, arc_segs=bowl_arc_s)
    objs.append(_sweep_ring_loop(rim_pts, prom_z, prom_z + 1.05, 0.45, kc.kmat("beton"), "SolarisParapetHaut", closed=True))
    objs.append(_sweep_ring_loop(rim_pts, prom_z + 1.05, prom_z + 2.15, 0.08, verre_stade, "SolarisVerreHaut", closed=True))
    objs.append(_sweep_ring_loop(rim_pts, prom_z + 2.15, prom_z + 2.26, 0.14, kc.kmat("metal_sombre"), "SolarisRailHaut", closed=True))

    # Escaliers radiaux d'accès aux gradins (hors zone de jeu)
    for ang_deg in (35, 145, 215, 325):
        a = math.radians(ang_deg)
        ca, sa = math.cos(a), math.sin(a)
        for st in range(tiers * 2):
            dist_f = 26.8 + st * 0.92
            sx_p, sy_p = ca * dist_f * 1.08, sa * dist_f * 0.88
            objs.append(_box((1.1, 2.2, 0.42), (sx_p, sy_p, 0.21 + st * 0.42), "beton", f"SolarisEscalier{ang_deg}_{st}", rot=(0, 0, a)))

    # 4. Contreforts sculptés Orange (-X) & Bleu (+X) + Arche Bézier monumentale (curve_tube)
    for sgn, neon_k in ((-1, "neon_orange"), (1, "neon_bleu")):
        bx = sgn * 23.2
        objs.append(_box((2.6, 3.8, 7.2), (bx, 0.0, 3.6), "beton_clair", f"SolarisContrefort{sgn}", bevel=0.14 if not quest_mode else 0.0))
        objs.append(_box((3.0, 4.2, 1.4), (bx, 0.0, 0.7), "metal_sombre", f"SolarisContrefortBase{sgn}", bevel=0.08 if not quest_mode else 0.0))
        objs.append(_box((1.2, 4.4, 5.8), (bx - sgn * 0.6, 0.0, 3.6), "metal_bleu", f"SolarisContrefortAile{sgn}"))
        objs.append(_box((0.18, 0.48, 5.6), (bx - sgn * 1.32, 0.0, 3.6), neon_k, f"SolarisContrefortNeon{sgn}"))
        for oy in (-1.3, 1.3):
            objs.append(_box((0.14, 0.22, 5.0), (bx - sgn * 1.32, oy, 3.4), neon_k, f"SolarisContrefortFlanc{sgn}_{oy:.1f}"))

    # Arche porteuse principale en courbes Bézier profilées (Z >= 10.5 m partout au-dessus du court [-20,20])
    arch_res_u = 6 if quest_mode else 10
    arch_bev = 2 if quest_mode else 4
    arch_pts = []
    n_arch = 19
    for i in range(n_arch):
        t = -1.0 + 2.0 * i / (n_arch - 1)
        ax = t * 23.2
        az = 6.4 + 11.2 * (1.0 - t * t) ** 0.46
        arch_pts.append((ax, 0.0, az))
    objs.append(kc_sculpt.curve_tube(arch_pts, radius=0.58, bevel_res=arch_bev, res_u=arch_res_u, mat=kc.kmat("peinture_blanche"), name="SolarisArchePrincipale"))

    # Membrures secondaires parallèles + sous-corde acier sombre
    for sy in (-1.35, 1.35):
        flank_pts = [(p[0], sy, p[2] - 0.30) for p in arch_pts]
        objs.append(kc_sculpt.curve_tube(flank_pts, radius=0.28, bevel_res=max(1, arch_bev - 1), res_u=arch_res_u, mat=kc.kmat("metal_bleu"), name=f"SolarisArcheFlanc{sy:.1f}"))
    under_pts = [(p[0], 0.0, p[2] - 1.05) for p in arch_pts[1:-1]]
    objs.append(kc_sculpt.curve_tube(under_pts, radius=0.22, bevel_res=max(1, arch_bev - 1), res_u=arch_res_u, mat=kc.kmat("metal_sombre"), name="SolarisArcheSousCorde"))
    if not quest_mode:
        for p in arch_pts[2:-2:2]:
            objs.append(_box((0.20, 2.75, 0.20), (p[0], 0.0, p[2] - 0.30), "metal_sombre", f"SolarisEntretoise{p[0]:.1f}"))

    # 5. Oculus ovale sommital vitré à nervures rayonnantes gracieuses
    n_oc = 20 if quest_mode else 32
    oc_rx, oc_ry, oc_z = 11.4, 8.4, 15.8
    oc_pts = [(math.cos(TAU * k / n_oc) * oc_rx, math.sin(TAU * k / n_oc) * oc_ry, oc_z) for k in range(n_oc)]
    objs.append(kc_sculpt.curve_tube(oc_pts, radius=0.40, bevel_res=max(1, arch_bev - 1), res_u=4, mat=kc.kmat("peinture_blanche"), name="SolarisOculusAnneau", close=True))
    oc_in_pts = [(math.cos(TAU * k / n_oc) * (oc_rx - 1.1), math.sin(TAU * k / n_oc) * (oc_ry - 0.8), oc_z - 0.22) for k in range(n_oc)]
    objs.append(kc_sculpt.curve_tube(oc_in_pts, radius=0.20, bevel_res=1, res_u=3, mat=kc.kmat("metal_sombre"), name="SolarisOculusInterne", close=True))

    # Nervures rayonnantes courbes descendant vers le pourtour haut (Z >= 10.6 m au-dessus du court)
    n_ribs = 8 if quest_mode else 12
    for k in range(n_ribs):
        a = TAU * k / n_ribs + math.pi / n_ribs
        ca, sa = math.cos(a), math.sin(a)
        r_pts = []
        for s in range(6):
            u = s / 5.0
            rx_s = (oc_rx - 0.2) + (prom_rx + 1.0 - oc_rx) * u
            ry_s = (oc_ry - 0.2) + (prom_ry + 1.0 - oc_ry) * u
            rz_s = oc_z - (oc_z - (prom_z + 1.4)) * (u ** 2.15)
            r_pts.append((ca * rx_s, sa * ry_s, rz_s))
        objs.append(kc_sculpt.curve_tube(r_pts, radius=0.22, bevel_res=1, res_u=4, mat=kc.kmat("peinture_blanche" if k % 2 == 0 else "metal_bleu"), name=f"SolarisNervure{k}"))

    # Vitrage translucide de la verrière annulaire (autour de l'oculus ouvert)
    bm_g = bmesh.new()
    glass_segs = 18 if quest_mode else 28
    ring_in = [bm_g.verts.new((math.cos(TAU * k / glass_segs) * oc_rx, math.sin(TAU * k / glass_segs) * oc_ry, oc_z + 0.08)) for k in range(glass_segs)]
    ring_mid = [bm_g.verts.new((math.cos(TAU * k / glass_segs) * (oc_rx + 8.0), math.sin(TAU * k / glass_segs) * (oc_ry + 7.2), 14.2)) for k in range(glass_segs)]
    ring_out = [bm_g.verts.new((math.cos(TAU * k / glass_segs) * (prom_rx + 0.8), math.sin(TAU * k / glass_segs) * (prom_ry + 0.8), prom_z + 2.4)) for k in range(glass_segs)]
    for ra, rb in ((ring_in, ring_mid), (ring_mid, ring_out)):
        for k in range(glass_segs):
            kn = (k + 1) % glass_segs
            bm_g.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
    objs.append(_new_obj(bm_g, verre_dome, "SolarisDomeVerre", smooth=True))

    # 6. Deux écrans géants de stade rétro-futuristes détaillés (Nord & Sud) + 4 portiques projecteurs
    for sy in (-1, 1):
        ey = sy * 22.6
        ez = 8.8
        tilt = sy * 0.24
        ct, st = math.cos(tilt), math.sin(tilt)
        def _scr_pos(lx: float, dy: float, dz: float):
            return (lx, ey + dy * ct - dz * st, ez + dy * st + dz * ct)
        objs.append(_box((11.0, 0.82, 4.35), _scr_pos(0.0, 0.0, 0.0), "metal_sombre", f"SolarisEcranCadre{sy}", bevel=0.12 if not quest_mode else 0.0, rot=(tilt, 0, 0)))
        objs.append(_box((11.6, 0.52, 0.42), _scr_pos(0.0, -sy * 0.10, 2.28), "peinture_blanche", f"SolarisEcranVisiere{sy}", rot=(tilt, 0, 0)))
        objs.append(_box((10.0, 0.24, 3.25), _scr_pos(0.0, -sy * 0.36, 0.0), "asphalte", f"SolarisEcranDalle{sy}", rot=(tilt, 0, 0)))
        for sx_a in (-5.65, 5.65):
            objs.append(_box((0.55, 0.96, 3.65), _scr_pos(sx_a, -sy * 0.05, 0.0), "metal_bleu", f"SolarisEcranAile{sy}_{sx_a:.0f}", rot=(tilt, 0, 0)))
        # Modules scores Orange (-3.1) & Bleu (+3.1) : cadres néon + barres de jauge LED segmentées
        for pod_x, pod_neon, tag in ((-3.1, "neon_orange", "O"), (3.1, "neon_bleu", "B")):
            objs.append(_box((2.95, 0.12, 0.13), _scr_pos(pod_x, -sy * 0.45,  1.05), pod_neon, f"SolarisEcran{tag}T{sy}", rot=(tilt, 0, 0)))
            objs.append(_box((2.95, 0.12, 0.13), _scr_pos(pod_x, -sy * 0.45, -1.05), pod_neon, f"SolarisEcran{tag}B{sy}", rot=(tilt, 0, 0)))
            objs.append(_box((0.14, 0.12, 2.20), _scr_pos(pod_x - 1.41, -sy * 0.45, 0.0), pod_neon, f"SolarisEcran{tag}L{sy}", rot=(tilt, 0, 0)))
            objs.append(_box((0.14, 0.12, 2.20), _scr_pos(pod_x + 1.41, -sy * 0.45, 0.0), pod_neon, f"SolarisEcran{tag}R{sy}", rot=(tilt, 0, 0)))
            objs.append(_box((0.85, 0.12, 0.95), _scr_pos(pod_x, -sy * 0.46, 0.16), pod_neon, f"SolarisEcran{tag}Num{sy}", rot=(tilt, 0, 0)))
            for seg in range(4):
                objs.append(_box((0.46, 0.12, 0.16), _scr_pos(pod_x - 0.87 + seg * 0.58, -sy * 0.46, -0.66), pod_neon if seg < 3 else "peinture_blanche", f"SolarisEcran{tag}Seg{sy}_{seg}", rot=(tilt, 0, 0)))
        # Module chrono central (x = 0) : cadre cyan + repères de temps lumineux
        objs.append(_box((1.95, 0.12, 0.12), _scr_pos(0.0, -sy * 0.45,  0.88), "neon_cyan", f"SolarisEcranCT{sy}", rot=(tilt, 0, 0)))
        objs.append(_box((1.95, 0.12, 0.12), _scr_pos(0.0, -sy * 0.45, -0.88), "neon_cyan", f"SolarisEcranCB{sy}", rot=(tilt, 0, 0)))
        for tick_x in (-0.58, -0.24, 0.24, 0.58):
            objs.append(_box((0.20, 0.12, 0.74), _scr_pos(tick_x, -sy * 0.46, 0.14), "peinture_blanche", f"SolarisEcranClk{sy}_{tick_x:.2f}", rot=(tilt, 0, 0)))
        for dot_z in (-0.02, 0.30):
            objs.append(_box((0.12, 0.12, 0.12), _scr_pos(0.0, -sy * 0.46, dot_z), "neon_cyan", f"SolarisEcranDot{sy}_{dot_z:.2f}", rot=(tilt, 0, 0)))
        objs.append(_box((1.40, 0.12, 0.14), _scr_pos(0.0, -sy * 0.46, -0.52), "neon_cyan", f"SolarisEcranBar{sy}", rot=(tilt, 0, 0)))
        for sx in (-3.8, 3.8):
            objs.append(_box((0.45, 0.45, 4.8), (sx, ey + sy * 1.4, ez - 2.2), "metal_sombre", f"SolarisEcranMat{sy}_{sx}"))

    for sx in (-1, 1):
        for sy in (-1, 1):
            px, py = sx * 25.0, sy * 19.2
            yaw = math.atan2(-py, -px)
            objs.append(_box((0.55, 0.55, 6.2), (px, py, prom_z + 2.8), "metal_sombre", f"SolarisProjMat{sx}{sy}"))
            objs.append(_box((0.65, 3.6, 1.15), (px - sx * 0.4, py - sy * 0.4, prom_z + 5.9), "peinture_blanche", f"SolarisProjRampe{sx}{sy}", rot=(0, 0, yaw + math.pi * 0.5)))
            objs.append(_box((0.20, 3.2, 0.75), (px - sx * 0.6, py - sy * 0.6, prom_z + 5.75), "neon_cyan", f"SolarisProjFeux{sx}{sy}", rot=(0, 0, yaw + math.pi * 0.5)))

    # 7. Bacs végétalisés sur la promenade haute (foliage_cluster)
    plant_locs = [(-14.0, prom_ry - 0.5, prom_z), (14.0, prom_ry - 0.5, prom_z), (-14.0, -prom_ry + 0.5, prom_z), (14.0, -prom_ry + 0.5, prom_z)]
    if not quest_mode:
        plant_locs += [(-28.0, -9.5, prom_z), (28.0, 9.5, prom_z), (-28.0, 9.5, prom_z), (28.0, -9.5, prom_z)]
    for idx, loc in enumerate(plant_locs):
        sz = (3.4, 1.35) if abs(loc[0]) < 20.0 else (1.35, 3.2)
        objs.extend(_planter_with_foliage(loc, sz, seed=101 + idx * 13, quest_mode=quest_mode, name=f"SolarisBac{idx}"))

    # 8. Couronne de gratte-ciels rétro-modernes à 360° (38–65 m)
    objs.extend(_skyline_ring(14 if quest_mode else 20, r_min=45.0, r_max=72.0, seed=42, quest_mode=quest_mode))

    if quest_mode:
        kc.prepare_gltf_materials()
        quest.merge_by_material(sectors=8, near=22.0)
        objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
        out_path = os.path.join(ROOT, "assets", "models", "solaris_dome_quest.glb")
        budget = 28000
    else:
        kc.prepare_gltf_materials()
        out_path = os.path.join(ROOT, "assets", "models", "solaris_dome.glb")
        budget = 46000
    tris = lib.export(out_path, objs)
    sz_kb = os.path.getsize(out_path) // 1024
    print(f"[Stadium] {os.path.basename(out_path)}: {tris} tris, {sz_kb} Ko (budget <= {budget})")
    assert tris <= budget, f"{out_path} exceeds budget: {tris} > {budget}"
    return tris


# ================================================================== 2. HELIOS CONCOURSE
def build_helios_concourse(quest_mode: bool = False):
    """Helios Concourse : zone libre [-21, 21] x [-15, 15], grand hall aérogare doré, galeries cintrées, passerelles et voûte parabolique."""
    lib.reset()
    hw, hd = 21.0, 15.0
    objs = []
    verre_stade = kc.glass_mat("verre_stade", color="#A8DCFF", alpha=0.16, roughness=0.06, metallic=0.12)
    verre_dome = kc.glass_mat("verre_dome", color="#FFE5B8", alpha=0.14, roughness=0.06, metallic=0.10)

    # 1. Esplanade & soubassement continu
    objs.append(_box((76.0, 66.0, 0.45), (0.0, 0.0, -0.37), "beton", "HeliosFondation"))
    objs.extend(_rounded_floor_frame(hw + 0.65, hd + 0.65, 34.0, 29.0, -0.02, 0.22, "beton", "HeliosEsplanade"))
    objs.extend(_rounded_floor_frame(hw + 0.65, hd + 0.65, hw + 2.2, hd + 2.2, -0.01, 0.04, "beton_clair", "HeliosBordure"))

    # 2. Murets périphériques chanfreinés vitrés (strictement hors court)
    wall_pts = _rounded_rect_pts(hw + 1.15, hd + 1.15, r=1.6, arc_segs=2 if quest_mode else 3)
    objs.append(_sweep_ring_loop(wall_pts, 0.0, 1.05, 0.48, kc.kmat("beton_clair"), "HeliosMuret", closed=True))
    objs.append(_sweep_ring_loop(wall_pts, 1.05, 1.18, 0.56, kc.kmat("metal_sombre"), "HeliosMuretCap", closed=True))
    objs.append(_sweep_ring_loop(wall_pts, 1.18, 2.38, 0.08, verre_stade, "HeliosMuretVerre", closed=True))
    objs.append(_sweep_ring_loop(wall_pts, 2.38, 2.48, 0.14, kc.kmat("peinture_blanche"), "HeliosMuretRail", closed=True))

    # 3. Gradins élégants Nord & Sud
    tiers = 3 if quest_mode else 4
    for sy in (-1, 1):
        for r_idx in range(tiers):
            gy = sy * (hd + 2.6 + r_idx * 1.55)
            gz = 0.40 + r_idx * 0.72
            objs.append(_box((2 * hw + 5.0, 1.48, 0.72), (0.0, gy, gz), "beton_zone" if r_idx % 2 == 0 else "beton_clair", f"HeliosGradin{sy}_{r_idx}"))
            if not quest_mode:
                objs.append(_box((2 * hw + 5.2, 0.14, 0.08), (0.0, gy - sy * 0.72, gz + 0.36), "peinture_blanche", f"HeliosNez{sy}_{r_idx}"))
        back_y = sy * (hd + 9.2)
        objs.append(_box((2 * hw + 10.0, 0.55, 3.6), (0.0, back_y, 1.8), "beton", f"HeliosMurNS{sy}"))
        objs.append(_box((2 * hw + 10.0, 0.10, 7.6), (0.0, back_y, 7.4), verre_stade, f"HeliosVerriereNS{sy}"))
        for mx in range(-22, 23, 8 if quest_mode else 6):
            objs.append(_box((0.32, 0.40, 8.0), (mx, back_y, 7.4), "metal_sombre", f"HeliosMeneauNS{sy}_{mx}"))

    # 4. Galeries supérieures cintrées vitrées à l'Ouest (liseré orange) et à l'Est (liseré bleu)
    for sgn, neon_k in ((-1, "neon_orange"), (1, "neon_bleu")):
        gx = sgn * (hw + 4.4)
        objs.append(_box((4.4, 2 * hd + 12.0, 0.55), (gx, 0.0, 4.35), "beton_clair", f"HeliosGalerieSol{sgn}", bevel=0.08 if not quest_mode else 0.0))
        objs.append(_box((5.0, 2 * hd + 13.0, 0.70), (gx, 0.0, 8.85), "beton_clair", f"HeliosGalerieToit{sgn}", bevel=0.08 if not quest_mode else 0.0))
        objs.append(_box((4.6, 2 * hd + 12.0, 4.2), (gx + sgn * 2.1, 0.0, 6.6), "beton", f"HeliosGalerieFond{sgn}"))
        objs.append(_box((0.10, 2 * hd + 10.0, 3.8), (gx - sgn * 1.95, 0.0, 6.55), verre_stade, f"HeliosGalerieVerre{sgn}"))
        objs.append(_box((0.14, 2 * hd + 10.0, 0.16), (gx - sgn * 2.18, 0.0, 4.55), neon_k, f"HeliosGalerieNeonBas{sgn}"))
        objs.append(_box((0.14, 2 * hd + 10.0, 0.16), (gx - sgn * 2.48, 0.0, 8.65), neon_k, f"HeliosGalerieNeonHaut{sgn}"))

        arch_ys = (-18, -9, 0, 9, 18) if quest_mode else (-20, -13.3, -6.6, 0, 6.6, 13.3, 20)
        for ay in arch_ys:
            p_port = [
                (gx - sgn * 2.0, ay, 0.0),
                (gx - sgn * 2.0, ay, 3.0),
                (gx - sgn * 0.4, ay, 4.25),
                (gx + sgn * 1.8, ay, 4.25),
                (gx + sgn * 2.0, ay, 0.0),
            ]
            objs.append(kc_sculpt.curve_tube(p_port, radius=0.34, bevel_res=1 if quest_mode else 2, res_u=4 if quest_mode else 6, mat=kc.kmat("peinture_blanche"), name=f"HeliosPortique{sgn}_{ay}"))
            objs.append(_box((0.30, 0.36, 4.2), (gx - sgn * 1.95, ay, 6.55), "metal_sombre", f"HeliosMeneauGal{sgn}_{ay}"))

    # 5. Passerelles suspendues au-delà du terrain (Nord & Sud)
    for sy in (-1, 1):
        py = sy * (hd + 3.8)
        objs.append(_box((2 * hw + 5.2, 2.2, 0.42), (0.0, py, 7.25), "beton_clair", f"HeliosPasserelle{sy}"))
        objs.append(_box((2 * hw + 5.2, 0.08, 1.05), (0.0, py - sy * 1.04, 7.98), verre_stade, f"HeliosPasserelleVerre{sy}"))
        objs.append(_box((2 * hw + 5.2, 0.14, 0.10), (0.0, py - sy * 1.04, 8.52), "peinture_blanche", f"HeliosPasserelleRail{sy}"))
        for rx in (-15.0, -5.0, 5.0, 15.0):
            objs.append(_box((0.12, 0.12, 4.6), (rx, py, 9.6), "metal_sombre", f"HeliosTirant{sy}_{rx}"))

    # 6. Grande voûte verrière à nervures paraboliques douces (Z = 11..14 m)
    rib_ys = (-18.0, -9.0, 0.0, 9.0, 18.0) if quest_mode else (-20.0, -13.3, -6.6, 0.0, 6.6, 13.3, 20.0)
    arc_xs_zs = []
    n_seg = 13 if quest_mode else 19
    for i in range(n_seg):
        t = -1.0 + 2.0 * i / (n_seg - 1)
        ax = t * (hw + 5.8)
        az = 9.2 + 5.0 * (1.0 - t * t) ** 0.78
        arc_xs_zs.append((ax, az))

    for idx, ry in enumerate(rib_ys):
        pts = [(ax, ry, az) for (ax, az) in arc_xs_zs]
        objs.append(kc_sculpt.curve_tube(pts, radius=0.38, bevel_res=1 if quest_mode else 2, res_u=4 if quest_mode else 6, mat=kc.kmat("peinture_blanche"), name=f"HeliosVouteNervure{idx}"))
        if not quest_mode:
            inner_pts = [(ax, ry, az - 0.60) for (ax, az) in arc_xs_zs[2:-2]]
            objs.append(kc_sculpt.curve_tube(inner_pts, radius=0.16, bevel_res=1, res_u=5, mat=kc.kmat("metal_bleu"), name=f"HeliosVouteSous{idx}"))

    purlin_ts = (-0.65, 0.0, 0.65) if quest_mode else (-0.75, -0.38, 0.0, 0.38, 0.75)
    for pt in purlin_ts:
        px = pt * (hw + 5.8)
        pz = 9.2 + 5.0 * (1.0 - pt * pt) ** 0.78 - 0.15
        objs.append(_box((0.26, 2 * hd + 12.0, 0.30), (px, 0.0, pz), "metal_sombre", f"HeliosPanne{pt:.2f}"))

    objs.append(_build_curved_vault_glass([(x, z + 0.18) for (x, z) in arc_xs_zs], [rib_ys[0] - 2.0, 0.0, rib_ys[-1] + 2.0], verre_dome, "HeliosVoileVerre"))

    # 7. Bacs végétalisés sur les angles promenade & horizon urbain visible à travers les verrières N/S
    for idx, (px, py) in enumerate(((-23.0, 17.5), (23.0, 17.5), (-23.0, -17.5), (23.0, -17.5))):
        objs.extend(_planter_with_foliage((px, py, 0.0), (2.6, 1.3), seed=211 + idx * 17, quest_mode=quest_mode, name=f"HeliosBac{idx}"))

    objs.extend(_skyline_ring(12 if quest_mode else 18, r_min=42.0, r_max=68.0, seed=77, quest_mode=quest_mode, h_range=(36.0, 62.0), y_bias=1.15, x_bias=1.05))

    if quest_mode:
        kc.prepare_gltf_materials()
        quest.merge_by_material(sectors=8, near=22.0)
        objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
        out_path = os.path.join(ROOT, "assets", "models", "helios_concourse_quest.glb")
        budget = 28000
    else:
        kc.prepare_gltf_materials()
        out_path = os.path.join(ROOT, "assets", "models", "helios_concourse.glb")
        budget = 46000
    tris = lib.export(out_path, objs)
    sz_kb = os.path.getsize(out_path) // 1024
    print(f"[Stadium] {os.path.basename(out_path)}: {tris} tris, {sz_kb} Ko (budget <= {budget})")
    assert tris <= budget, f"{out_path} exceeds budget: {tris} > {budget}"
    return tris


# ================================================================== 3. TUTO ARENA
def build_tuto_arena(quest_mode: bool = False):
    """Tuto Arena : zone libre [-15, 15] x [-11, 11], centre d'entraînement lumineux clair sous verrière courbée."""
    lib.reset()
    hw, hd = 15.0, 11.0
    objs = []
    verre_stade = kc.glass_mat("verre_stade", color="#A6DCFF", alpha=0.16, roughness=0.06, metallic=0.12)
    verre_dome = kc.glass_mat("verre_dome", color="#CBEBFF", alpha=0.14, roughness=0.05, metallic=0.10)

    # 1. Esplanade & soubassement
    objs.append(_box((48.0, 40.0, 0.45), (0.0, 0.0, -0.37), "beton", "TutoFondation"))
    objs.extend(_rounded_floor_frame(hw + 0.60, hd + 0.60, 22.0, 17.5, -0.02, 0.22, "beton_clair", "TutoEsplanade"))

    # 2. Murs périphériques vitrés propres + panneaux d'atelier (strictement hors court)
    wall_pts = _rounded_rect_pts(hw + 1.05, hd + 1.05, r=1.5, arc_segs=2 if quest_mode else 3)
    objs.append(_sweep_ring_loop(wall_pts, 0.0, 1.20, 0.50, kc.kmat("beton_clair"), "TutoMuret", closed=True))
    objs.append(_sweep_ring_loop(wall_pts, 1.20, 1.32, 0.56, kc.kmat("metal_sombre"), "TutoMuretCap", closed=True))
    objs.append(_sweep_ring_loop(wall_pts, 1.32, 7.00, 0.08, verre_stade, "TutoVerre", closed=True))
    objs.append(_sweep_ring_loop(wall_pts, 7.00, 7.28, 0.35, kc.kmat("peinture_blanche"), "TutoLinteau", closed=True))

    # Poteaux & panneaux d'atelier rétro sur le pourtour extérieur
    for sx, nk in ((-1, "neon_orange"), (1, "neon_bleu")):
        objs.append(_box((0.14, 16.0, 0.14), (sx * (hw + 0.78), 0.0, 1.05), nk, f"TutoNeonSide{sx}"))
        for py in (-7.0, 0.0, 7.0):
            objs.append(_box((0.45, 3.6, 2.5), (sx * (hw + 1.45), py, 1.85), "metal_bleu", f"TutoPanneauAtelier{sx}_{py:.0f}"))
            objs.append(_box((0.12, 2.8, 0.16), (sx * (hw + 1.20), py, 2.6), "neon_cyan", f"TutoPanneauBarre{sx}_{py:.0f}"))

    for sy in (-1, 1):
        for px in (-10.0, -3.5, 3.5, 10.0):
            objs.append(_box((0.36, 0.36, 7.25), (px, sy * (hd + 1.08), 3.62), "metal_sombre", f"TutoPoteauNS{sy}_{px:.1f}"))

    # 3. Arches légères & verrière courbée (Z >= 10.0 m partout au-dessus du court)
    rib_ys = (-11.5, -5.75, 0.0, 5.75, 11.5)
    arc_pts = []
    n_seg = 11 if quest_mode else 15
    for i in range(n_seg):
        t = -1.0 + 2.0 * i / (n_seg - 1)
        ax = t * (hw + 1.4)
        az = 7.2 + 5.8 * (1.0 - t * t) ** 0.30
        arc_pts.append((ax, az))

    for idx, ry in enumerate(rib_ys):
        pts = [(ax, ry, az) for (ax, az) in arc_pts]
        objs.append(kc_sculpt.curve_tube(pts, radius=0.26, bevel_res=1 if quest_mode else 2, res_u=4 if quest_mode else 5, mat=kc.kmat("peinture_blanche"), name=f"TutoArche{idx}"))
    for pt in (-0.60, 0.0, 0.60):
        px = pt * (hw + 1.4)
        pz = 7.2 + 5.8 * (1.0 - pt * pt) ** 0.30 - 0.12
        objs.append(_box((0.20, 2 * hd + 2.0, 0.24), (px, 0.0, pz), "metal_bleu", f"TutoPanne{pt:.2f}"))
    objs.append(_box((1.2, 16.0, 0.10), (0.0, 0.0, 12.60), "neon_cyan", "TutoEclairageCentre"))
    objs.append(_build_curved_vault_glass([(x, z + 0.14) for (x, z) in arc_pts], [-12.0, 0.0, 12.0], verre_dome, "TutoVerriere"))

    # Bacs verts & bâtiments voisins clairs visibles à travers les baies vitrées
    for idx, (px, py) in enumerate(((-18.2, -7.5), (-18.2, 7.5), (18.2, -7.5), (18.2, 7.5))):
        objs.extend(_planter_with_foliage((px, py, 0.0), (1.3, 2.8), seed=307 + idx * 11, quest_mode=quest_mode, name=f"TutoBac{idx}"))
    objs.extend(_skyline_ring(8 if quest_mode else 12, r_min=32.0, r_max=54.0, seed=91, quest_mode=quest_mode, h_range=(28.0, 48.0)))

    if quest_mode:
        kc.prepare_gltf_materials()
        quest.merge_by_material(sectors=8, near=16.0)
        objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
        out_path = os.path.join(ROOT, "assets", "models", "tuto_arena_quest.glb")
        budget = 28000
    else:
        kc.prepare_gltf_materials()
        out_path = os.path.join(ROOT, "assets", "models", "tuto_arena.glb")
        budget = 46000
    tris = lib.export(out_path, objs)
    sz_kb = os.path.getsize(out_path) // 1024
    print(f"[Stadium] {os.path.basename(out_path)}: {tris} tris, {sz_kb} Ko (budget <= {budget})")
    assert tris <= budget, f"{out_path} exceeds budget: {tris} > {budget}"
    return tris


def main(targets=None):
    builders = {
        "solaris_dome": lambda: build_solaris_dome(False),
        "solaris_dome_quest": lambda: build_solaris_dome(True),
        "helios_concourse": lambda: build_helios_concourse(False),
        "helios_concourse_quest": lambda: build_helios_concourse(True),
        "tuto_arena": lambda: build_tuto_arena(False),
        "tuto_arena_quest": lambda: build_tuto_arena(True),
    }
    for nm in targets or list(builders):
        builders[nm]()


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    # Si un chemin de dossier est passé en 1er arg, on l'accepte et on filtre le reste
    if argv and (os.path.isdir(argv[0]) or argv[0] == "assets/models"):
        argv = argv[1:]
    main(argv or None)
