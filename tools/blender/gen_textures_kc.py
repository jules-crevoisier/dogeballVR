#!/usr/bin/env python3
"""Génère les textures urbaines picturales Knockout City (albedo, normal, ORM) dans assets/textures/.

Toutes les textures sont mathématiquement raccordables (périodiques en tore) et traitées par
coups de brosse picturaux et warping de domaine organique pour éviter tout aspect plastique ou
bruit mathématique brut.
"""
import os
import numpy as np
from PIL import Image, ImageFilter

OUT_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "assets", "textures"))


def periodic_noise(shape: tuple[int, int], grid_res: int, seed: int) -> np.ndarray:
    """Bruit de valeur périodique bilinéaire/bicubique lisse sur [0..1]."""
    rng = np.random.default_rng(seed)
    h, w = shape
    grid = rng.random((grid_res, grid_res), dtype=np.float32)
    y = np.linspace(0, grid_res, h, endpoint=False)
    x = np.linspace(0, grid_res, w, endpoint=False)
    iy0 = np.floor(y).astype(np.int32) % grid_res
    ix0 = np.floor(x).astype(np.int32) % grid_res
    iy1 = (iy0 + 1) % grid_res
    ix1 = (ix0 + 1) % grid_res
    fy = (y - np.floor(y))[:, None]
    fx = (x - np.floor(x))[None, :]
    sy = fy * fy * (3.0 - 2.0 * fy)
    sx = fx * fx * (3.0 - 2.0 * fx)
    c00 = grid[iy0[:, None], ix0[None, :]]
    c10 = grid[iy0[:, None], ix1[None, :]]
    c01 = grid[iy1[:, None], ix0[None, :]]
    c11 = grid[iy1[:, None], ix1[None, :]]
    return (c00 * (1 - sx) + c10 * sx) * (1 - sy) + (c01 * (1 - sx) + c11 * sx) * sy


def periodic_fbm(size: int, octaves=(4, 8, 16, 32, 64), weights=(0.38, 0.28, 0.18, 0.10, 0.06), seed: int = 1) -> np.ndarray:
    acc = np.zeros((size, size), dtype=np.float32)
    wsum = 0.0
    for i, (g, w) in enumerate(zip(octaves, weights)):
        if g < size:
            acc += periodic_noise((size, size), g, seed + i * 37) * w
            wsum += w
    return acc / max(wsum, 1e-6)


def warp(arr: np.ndarray, dx: np.ndarray, dy: np.ndarray) -> np.ndarray:
    """Déformation périodique d'une carte 2D ou RGB par champ (dx, dy) en pixels."""
    h, w = arr.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    sx = (xx + dx) % w
    sy = (yy + dy) % h
    x0 = np.floor(sx).astype(np.int32) % w
    y0 = np.floor(sy).astype(np.int32) % h
    x1 = (x0 + 1) % w
    y1 = (y0 + 1) % h
    fx = sx - np.floor(sx)
    fy = sy - np.floor(sy)
    if arr.ndim == 3:
        fx = fx[:, :, None]
        fy = fy[:, :, None]
    return (arr[y0, x0] * (1 - fx) + arr[y0, x1] * fx) * (1 - fy) + (arr[y1, x0] * (1 - fx) + arr[y1, x1] * fx) * fy


def painterly_brush_pass(rgb: np.ndarray, n_strokes: int, len_range: tuple[int, int], width_range: tuple[int, int],
                         angle_map: np.ndarray | None, seed: int, alpha: float = 0.35) -> np.ndarray:
    """Applique des coups de pinceau doux en tore (sans couture) pour un vrai rendu peint à la main."""
    rng = np.random.default_rng(seed)
    h, w = rgb.shape[:2]
    out = rgb.copy()
    xs = rng.integers(0, w, size=n_strokes)
    ys = rng.integers(0, h, size=n_strokes)
    lens = rng.integers(len_range[0], len_range[1] + 1, size=n_strokes)
    wids = rng.integers(width_range[0], width_range[1] + 1, size=n_strokes)
    jitters = rng.normal(1.0, 0.045, size=(n_strokes, 3)).astype(np.float32)
    warm_cool = rng.uniform(-0.025, 0.025, size=n_strokes).astype(np.float32)

    for idx in range(n_strokes):
        cx, cy = int(xs[idx]), int(ys[idx])
        L, W = int(lens[idx]), int(wids[idx])
        ang = float(angle_map[cy, cx]) if angle_map is not None else float(rng.uniform(0, np.pi))
        col = out[cy, cx] * jitters[idx]
        col[0] += warm_cool[idx]
        col[2] -= warm_cool[idx]
        col = np.clip(col, 0.0, 1.0)
        ca, sa = np.cos(ang), np.sin(ang)
        # Demi-boîte englobante
        rad = L + W + 1
        dy_grid, dx_grid = np.mgrid[-rad:rad + 1, -rad:rad + 1]
        u = dx_grid * ca + dy_grid * sa
        v = -dx_grid * sa + dy_grid * ca
        dist = (u / max(L, 1)) ** 2 + (v / max(W, 1)) ** 2
        mask = np.clip(1.0 - dist, 0.0, 1.0) ** 1.4
        if not np.any(mask > 0.02):
            continue
        yy = (cy + dy_grid) % h
        xx = (cx + dx_grid) % w
        m = (mask * alpha)[:, :, None]
        out[yy, xx] = out[yy, xx] * (1.0 - m) + col[None, None, :] * m
    return out


def height_to_normal(height: np.ndarray, strength: float = 2.4) -> np.ndarray:
    def grad(hmap, step):
        gx = (np.roll(hmap, -step, axis=1) - np.roll(hmap, step, axis=1)) * 0.5 / step
        gy = (np.roll(hmap, -step, axis=0) - np.roll(hmap, step, axis=0)) * 0.5 / step
        return gx, gy

    gx1, gy1 = grad(height, 1)
    gx2, gy2 = grad(height, 3)
    gx4, gy4 = grad(height, 7)
    dx = (gx1 * 0.45 + gx2 * 0.35 + gx4 * 0.20) * strength
    dy = (gy1 * 0.45 + gy2 * 0.35 + gy4 * 0.20) * strength
    nx = -dx
    ny = dy
    nz = np.ones_like(nx)
    n = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-6
    rgb = np.stack([(nx / n) * 0.5 + 0.5, (ny / n) * 0.5 + 0.5, (nz / n) * 0.5 + 0.5], axis=-1)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def save_maps(name: str, alb: np.ndarray, height: np.ndarray, ao: np.ndarray, rough: np.ndarray, metal: np.ndarray | None = None, nrm_strength: float = 2.6):
    Image.fromarray(np.clip(alb * 255.0, 0, 255).astype(np.uint8)).save(os.path.join(OUT_DIR, f"{name}_alb.png"), optimize=True)
    nrm = height_to_normal(height, strength=nrm_strength)
    Image.fromarray(nrm).save(os.path.join(OUT_DIR, f"{name}_nrm.png"), optimize=True)
    if metal is None:
        metal = np.zeros_like(ao)
    orm = np.stack([np.clip(ao, 0.2, 1.0), np.clip(rough, 0.08, 0.98), np.clip(metal, 0.0, 1.0)], axis=-1)
    Image.fromarray(np.clip(orm * 255.0, 0, 255).astype(np.uint8)).save(os.path.join(OUT_DIR, f"{name}_orm.png"), optimize=True)
    luma = float(np.mean(0.2126 * alb[:, :, 0] + 0.7152 * alb[:, :, 1] + 0.0722 * alb[:, :, 2]))
    print(f"[OK] {name}: {alb.shape[0]}x{alb.shape[1]}, luma={luma:.3f}")


def gen_asphalt(size: int = 1024):
    """Asphalte urbain de toit Knockout City : ardoise-chaud profond, grain peint, micro-fissures, variation de brillance."""
    f1 = periodic_fbm(size, (4, 8, 16, 32, 64), (0.4, 0.28, 0.16, 0.10, 0.06), seed=101)
    f2 = periodic_fbm(size, (6, 12, 24, 48, 96), (0.3, 0.25, 0.2, 0.15, 0.10), seed=202)
    grain = periodic_fbm(size, (32, 64, 128, 256), (0.3, 0.3, 0.25, 0.15), seed=303)
    # Fissures sinueuses organiques (crêtes de bruit déformé)
    wx = (f1 - 0.5) * 45.0
    wy = (f2 - 0.5) * 45.0
    crack_src = warp(periodic_fbm(size, (4, 8, 16), (0.5, 0.3, 0.2), seed=404), wx, wy)
    crack = np.clip(1.0 - np.abs(crack_src - 0.5) * 34.0, 0.0, 1.0) ** 2.2
    crack *= np.clip((f1 - 0.38) * 3.5, 0.0, 1.0)  # pas partout

    # Couleur base : ardoise-violet chaud sombre (luminance <= 0.18 pour contraste balle >= 5)
    c_dark = np.array([0.13, 0.14, 0.20], dtype=np.float32)
    c_mid = np.array([0.21, 0.22, 0.28], dtype=np.float32)
    c_warm = np.array([0.25, 0.22, 0.23], dtype=np.float32)  # poussière urbaine chaude
    t = np.clip((f1 - 0.2) / 0.6, 0.0, 1.0)[:, :, None]
    alb = c_dark * (1 - t) + c_mid * t
    warm_mask = np.clip((f2 - 0.48) * 2.2, 0.0, 1.0)[:, :, None]
    alb = alb * (1 - warm_mask * 0.5) + c_warm * (warm_mask * 0.5)
    alb *= (0.90 + 0.22 * grain)[:, :, None]
    alb *= (1.0 - 0.42 * crack)[:, :, None]

    # Coups de pinceau doux pour casser l'uniformité
    ang = f2 * np.pi * 2.0
    alb = painterly_brush_pass(alb, 2800, (10, 26), (3, 7), ang, seed=11, alpha=0.25)

    height = np.clip(0.55 + (grain - 0.5) * 0.35 + (f2 - 0.5) * 0.18 - crack * 0.48, 0.0, 1.0)
    ao = np.clip(1.0 - crack * 0.55 - (1.0 - grain) * 0.14, 0.35, 1.0)
    # Plaques d'asphalte lissées (bitume) plus satinées (0.48), zones poussiéreuses mates (0.90)
    tar_smooth = np.clip((0.46 - f1) * 3.0, 0.0, 1.0)
    rough = np.clip(0.84 - tar_smooth * 0.32 + warm_mask[:, :, 0] * 0.08 + crack * 0.10, 0.46, 0.94)
    save_maps("asphalt_kc", alb, height, ao, rough, nrm_strength=2.2)


def gen_brick(size: int = 1024):
    """Briques chaudes rétro-50s Knockout City peintes à la main : terre cuite, ocres, mortier profond."""
    rows, cols = 12, 6
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    f_warp1 = periodic_fbm(size, (4, 8, 16, 32), (0.45, 0.3, 0.15, 0.1), seed=501)
    f_warp2 = periodic_fbm(size, (4, 8, 16, 32), (0.45, 0.3, 0.15, 0.1), seed=502)
    # Warping organique pour que les briques ne soient jamais géométriquement rigides
    u = (xx / size) * cols + (f_warp1 - 0.5) * 0.14
    v = (yy / size) * rows + (f_warp2 - 0.5) * 0.12
    row_id = np.floor(v).astype(np.int32)
    u = u + 0.5 * (row_id % 2)
    col_id = np.floor(u).astype(np.int32)
    fu = u - col_id
    fv = v - row_id

    # ID périodique par brique
    rng = np.random.default_rng(600)
    tile_tone = rng.random((rows + 2, cols + 2), dtype=np.float32)
    tile_hue = rng.random((rows + 2, cols + 2), dtype=np.float32)
    rid = row_id % rows
    cid = col_id % cols
    tone = tile_tone[rid, cid]
    hue = tile_hue[rid, cid]

    # Distance au bord de la brique + ébréchures organiques
    edge_u = np.minimum(fu, 1.0 - fu)
    edge_v = np.minimum(fv, 1.0 - fv) * (cols / rows)
    chip = (periodic_fbm(size, (16, 32, 64), (0.5, 0.3, 0.2), seed=503) - 0.5) * 0.045
    edge = np.minimum(edge_u, edge_v) + chip
    brick_mask = np.clip((edge - 0.035) / 0.045, 0.0, 1.0)
    bevel = np.clip((edge - 0.035) / 0.14, 0.0, 1.0)

    # Palette terre cuite chaude Knockout City
    c_terracotta = np.array([0.66, 0.27, 0.17], dtype=np.float32)
    c_ochre = np.array([0.74, 0.41, 0.21], dtype=np.float32)
    c_deep = np.array([0.46, 0.18, 0.14], dtype=np.float32)
    c_mortar = np.array([0.24, 0.21, 0.22], dtype=np.float32)

    b_col = c_terracotta[None, None, :] * (1 - hue[:, :, None]) + c_ochre[None, None, :] * hue[:, :, None]
    b_col = b_col * (1 - 0.35 * tone[:, :, None]) + c_deep[None, None, :] * (0.35 * tone[:, :, None])
    surf_detail = periodic_fbm(size, (8, 16, 32, 64), (0.35, 0.3, 0.2, 0.15), seed=504)
    b_col *= (0.84 + 0.32 * surf_detail)[:, :, None]
    # Arêtes légèrement éclaircies/usées
    b_col += np.clip(1.0 - bevel, 0, 1)[:, :, None] * brick_mask[:, :, None] * 0.05

    alb = c_mortar[None, None, :] * (1 - brick_mask[:, :, None]) + b_col * brick_mask[:, :, None]
    # Coulures verticales de pluie sous corniches
    drip = periodic_fbm(size, (8, 32), (0.6, 0.4), seed=505)
    alb *= (0.88 + 0.16 * drip)[:, :, None]
    # Coups de pinceau horizontaux sur les briques
    ang = (f_warp1 - 0.5) * 0.35
    alb = painterly_brush_pass(alb, 3200, (12, 30), (3, 7), ang, seed=22, alpha=0.30)

    height = np.clip(0.12 + brick_mask * (0.55 + 0.22 * bevel + 0.12 * surf_detail), 0.0, 1.0)
    ao = np.clip(0.38 + 0.62 * brick_mask * (0.65 + 0.35 * bevel), 0.32, 1.0)
    rough = np.clip(0.92 - brick_mask * (0.12 + 0.08 * surf_detail), 0.70, 0.96)
    save_maps("brick_kc", alb, height, ao, rough, nrm_strength=3.2)


def gen_concrete(size: int = 1024):
    """Béton architectural patiné rétro-moderne : nuances chaud/froid, joints légers, coups de pinceau."""
    f1 = periodic_fbm(size, (4, 8, 16, 32, 64), (0.42, 0.26, 0.16, 0.10, 0.06), seed=701)
    f2 = periodic_fbm(size, (8, 24, 64, 128), (0.35, 0.3, 0.2, 0.15), seed=702)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    # Grands joints de panneaux de béton architectural (2x2 dalles)
    gx = np.minimum((xx / size * 2) % 1.0, 1.0 - (xx / size * 2) % 1.0)
    gy = np.minimum((yy / size * 2) % 1.0, 1.0 - (yy / size * 2) % 1.0)
    joint = np.clip(1.0 - np.minimum(gx, gy) / 0.015, 0.0, 1.0) ** 1.6

    c_cool = np.array([0.42, 0.45, 0.54], dtype=np.float32)
    c_warm = np.array([0.56, 0.54, 0.56], dtype=np.float32)
    t = np.clip((f1 - 0.25) / 0.5, 0.0, 1.0)[:, :, None]
    alb = c_cool * (1 - t) + c_warm * t
    alb *= (0.88 + 0.22 * f2)[:, :, None]
    alb *= (1.0 - 0.28 * joint)[:, :, None]
    alb = painterly_brush_pass(alb, 2600, (12, 32), (4, 9), f1 * np.pi, seed=33, alpha=0.28)

    height = np.clip(0.60 + (f2 - 0.5) * 0.26 + (f1 - 0.5) * 0.15 - joint * 0.45, 0.0, 1.0)
    ao = np.clip(1.0 - joint * 0.45 - (1.0 - f2) * 0.12, 0.40, 1.0)
    rough = np.clip(0.86 - f1 * 0.12 + joint * 0.08, 0.72, 0.95)
    save_maps("concrete_kc", alb, height, ao, rough, nrm_strength=2.2)


def gen_metal(size: int = 512):
    """Tôle & acier peint industriel rétro-60s : panneaux nervurés, rivets, rayures d'usure et pinceau."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    f1 = periodic_fbm(size, (4, 8, 16, 32), (0.45, 0.28, 0.17, 0.10), seed=801)
    f2 = periodic_fbm(size, (8, 16, 48, 96), (0.35, 0.30, 0.20, 0.15), seed=802)
    # Brossage anisotrope étiré horizontalement (bruit multi-échelle étiré, pas de flou plat)
    aniso_base = periodic_fbm(size, (4, 16, 64), (0.3, 0.4, 0.3), seed=803)
    streak = warp(aniso_base, (f2 - 0.5) * 32.0, (f1 - 0.5) * 2.5)
    streak = 0.5 * streak + 0.5 * np.roll(streak, 11, axis=1)

    # Panneaux industriels (2x2) avec chanfrein organique et rivets dans les coins
    px = (xx / size * 2.0) % 1.0
    py = (yy / size * 2.0) % 1.0
    edge = np.minimum(np.minimum(px, 1.0 - px), np.minimum(py, 1.0 - py))
    seam = np.clip(1.0 - edge / 0.028, 0.0, 1.0) ** 1.6
    bevel = np.clip((edge - 0.028) / 0.06, 0.0, 1.0)
    # Rivets proches des bords
    rx = np.minimum(np.abs(px - 0.09), np.abs(px - 0.91))
    ry = np.minimum(np.abs(py - 0.09), np.abs(py - 0.91))
    rivet = np.clip(1.0 - np.sqrt(rx * rx + ry * ry) / 0.024, 0.0, 1.0) ** 1.5

    wear = np.clip((1.0 - bevel) * 0.65 + (f1 - 0.55) * 2.2 + rivet * 0.4, 0.0, 1.0)
    scratches = np.clip(1.0 - np.abs(warp(f2, f1 * 24.0, f2 * 6.0) - 0.5) * 28.0, 0.0, 1.0) ** 2.0
    wear = np.clip(wear + scratches * 0.45, 0.0, 1.0)

    c_paint = np.array([0.24, 0.35, 0.47], dtype=np.float32)
    c_steel = np.array([0.52, 0.56, 0.63], dtype=np.float32)
    alb = c_paint[None, None, :] * (1 - wear[:, :, None] * 0.72) + c_steel[None, None, :] * (wear[:, :, None] * 0.72)
    alb *= (0.85 + 0.28 * streak)[:, :, None]
    alb *= (1.0 - 0.48 * seam)[:, :, None]
    alb += rivet[:, :, None] * 0.14
    alb = painterly_brush_pass(alb, 1100, (12, 26), (2, 5), (f2 - 0.5) * 0.25, seed=44, alpha=0.25)

    height = np.clip(0.55 + (streak - 0.5) * 0.16 + bevel * 0.15 - seam * 0.5 + rivet * 0.32 - scratches * 0.12, 0.0, 1.0)
    ao = np.clip(1.0 - seam * 0.58 - (1.0 - bevel) * 0.12 + rivet * 0.05, 0.38, 1.0)
    rough = np.clip(0.46 - wear * 0.22 - rivet * 0.12 + (1.0 - streak) * 0.10 + seam * 0.16, 0.18, 0.68)
    metal = np.clip(0.32 + wear * 0.52 + rivet * 0.4, 0.25, 0.92)
    save_maps("metal_kc", alb, height, ao, rough, metal, nrm_strength=2.4)


def gen_wood(size: int = 512):
    """Planches de bois chaud urbain (caisses, bancs) : fibres organiques étirées au pinceau (zéro onde sinusoïdale)."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    f1 = periodic_fbm(size, (4, 8, 16), (0.5, 0.3, 0.2), seed=901)
    f_fine = periodic_fbm(size, (8, 24, 64, 128), (0.3, 0.3, 0.25, 0.15), seed=902)
    planks = 5
    v = (yy / size) * planks + (f1 - 0.5) * 0.045
    pid = np.floor(v).astype(np.int32) % planks
    fv = v - np.floor(v)
    gap = np.clip(1.0 - np.minimum(fv, 1.0 - fv) / 0.042, 0.0, 1.0) ** 1.5
    # Joints transversaux décalés par planche
    u_shift = (pid * 0.37) % 1.0
    fu = ((xx / size) + u_shift) % 1.0
    cross_gap = np.clip(1.0 - np.minimum(fu, 1.0 - fu) / 0.015, 0.0, 1.0) ** 1.5
    gap = np.maximum(gap, cross_gap * 0.85)

    rng = np.random.default_rng(903)
    ptones = rng.uniform(0.80, 1.18, size=planks).astype(np.float32)[pid]
    pwarm = rng.uniform(-0.04, 0.04, size=planks).astype(np.float32)[pid]

    # Fibres étirées organiquement : bruit haute fréquence très compressé verticalement + warp doux
    fiber_src = periodic_fbm(size, (8, 16, 32, 64), (0.35, 0.3, 0.2, 0.15), seed=904)
    stretched = np.zeros_like(fiber_src)
    for shift in range(-18, 19, 3):
        stretched += np.roll(fiber_src, shift, axis=1)
    stretched /= 13.0
    # Cernes irréguliers sur champ distordu (warped modulus, pas sin linéaire)
    ring_field = warp(f1, (f_fine - 0.5) * 28.0, (f1 - 0.5) * 20.0 + (pid * 19.0))
    rings = np.abs(((ring_field * 7.5 + stretched * 2.2) % 1.0) * 2.0 - 1.0) ** 0.75

    c_dark = np.array([0.28, 0.16, 0.09], dtype=np.float32)
    c_mid = np.array([0.48, 0.29, 0.16], dtype=np.float32)
    c_light = np.array([0.66, 0.44, 0.25], dtype=np.float32)
    t = np.clip(rings * 0.62 + stretched * 0.38, 0.0, 1.0)
    alb = np.where(t[:, :, None] < 0.5,
                   c_dark * (1 - t[:, :, None] * 2) + c_mid * (t[:, :, None] * 2),
                   c_mid * (1 - (t[:, :, None] - 0.5) * 2) + c_light * ((t[:, :, None] - 0.5) * 2))
    alb *= ptones[:, :, None]
    alb[:, :, 0] += pwarm
    alb[:, :, 2] -= pwarm * 0.5
    alb *= (1.0 - 0.62 * gap)[:, :, None]
    alb = painterly_brush_pass(alb, 1400, (14, 34), (2, 4), (f1 - 0.5) * 0.18, seed=55, alpha=0.28)

    height = np.clip(0.55 + rings * 0.16 + (stretched - 0.5) * 0.14 - gap * 0.55, 0.0, 1.0)
    ao = np.clip(1.0 - gap * 0.68 - (1.0 - rings) * 0.08, 0.28, 1.0)
    rough = np.clip(0.76 - rings * 0.14 + gap * 0.18, 0.54, 0.94)
    save_maps("wood_kc", np.clip(alb, 0, 1), height, ao, rough, nrm_strength=2.6)


def gen_fabric(size: int = 512):
    """Tissu streetwear sergé/twill neutre (teintable) : armure diagonale organique + coups de pinceau."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    f1 = periodic_fbm(size, (4, 8, 16, 32), (0.4, 0.3, 0.2, 0.1), seed=1001)
    f_thread = periodic_fbm(size, (32, 64, 128), (0.45, 0.35, 0.2), seed=1002)
    # Armure sergé (twill diagonal) légèrement déformée par l'organsme du tissu
    du = (xx + yy) / size * 64.0 + (f1 - 0.5) * 2.2
    dv = (xx - yy) / size * 64.0 + (f_thread - 0.5) * 1.4
    twill = 0.5 + 0.35 * np.abs(((du % 1.0) * 2.0 - 1.0)) + 0.15 * np.abs(((dv % 1.0) * 2.0 - 1.0))
    base = 0.80 + (f1 - 0.5) * 0.16 + (twill - 0.5) * 0.10 + (f_thread - 0.5) * 0.06
    alb = np.stack([base * 1.01, base * 1.00, base * 0.97], axis=-1)
    alb = painterly_brush_pass(alb, 1400, (10, 22), (3, 7), f1 * np.pi, seed=66, alpha=0.24)
    height = np.clip(0.5 + (f1 - 0.5) * 0.25 + (twill - 0.5) * 0.30 + (f_thread - 0.5) * 0.15, 0.0, 1.0)
    Image.fromarray(np.clip(alb * 255.0, 0, 255).astype(np.uint8)).save(os.path.join(OUT_DIR, "fabric_kc_alb.png"), optimize=True)
    Image.fromarray(height_to_normal(height, strength=1.8)).save(os.path.join(OUT_DIR, "fabric_kc_nrm.png"), optimize=True)
    print(f"[OK] fabric_kc: {size}x{size}")


def gen_rubber(size: int = 512):
    """Caoutchouc / néoprène grainé (balles, semelles, protections) : micro-alvéoles et usure de prise."""
    f1 = periodic_fbm(size, (4, 8, 16), (0.45, 0.35, 0.20), seed=1101)
    f_grain = periodic_fbm(size, (32, 64, 128, 256), (0.25, 0.3, 0.25, 0.2), seed=1102)
    dimples = np.clip((f_grain - 0.42) * 3.5, 0.0, 1.0)
    base = 0.78 + (f1 - 0.5) * 0.16 + (dimples - 0.5) * 0.12
    alb = np.stack([base * 1.02, base * 1.00, base * 0.98], axis=-1)
    alb = painterly_brush_pass(alb, 900, (8, 16), (3, 6), f1 * np.pi, seed=77, alpha=0.20)
    height = np.clip(0.45 + dimples * 0.42 + (f1 - 0.5) * 0.12, 0.0, 1.0)
    ao = np.clip(0.76 + dimples * 0.24, 0.65, 1.0)
    rough = np.clip(0.54 - dimples * 0.14 + (1.0 - f1) * 0.10, 0.35, 0.72)
    save_maps("rubber_kc", alb, height, ao, rough, nrm_strength=2.2)


def gen_foliage(size: int = 512):
    """Feuillage stylisé peint main (jardinières, arbres urbains) : touches de feuilles vert sauge/émeraude/doré."""
    rng = np.random.default_rng(1201)
    f1 = periodic_fbm(size, (4, 8, 16, 32), (0.4, 0.3, 0.2, 0.1), seed=1202)
    alb = np.zeros((size, size, 3), dtype=np.float32)
    alb[:, :] = np.array([0.14, 0.26, 0.15], dtype=np.float32)
    height = np.full((size, size), 0.25, dtype=np.float32)
    ao = np.full((size, size), 0.42, dtype=np.float32)

    palette = [
        np.array([0.18, 0.35, 0.18], dtype=np.float32),
        np.array([0.25, 0.47, 0.22], dtype=np.float32),
        np.array([0.34, 0.56, 0.24], dtype=np.float32),
        np.array([0.44, 0.62, 0.27], dtype=np.float32),
    ]
    n_leaves = 1800
    for i in range(n_leaves):
        cx = int(rng.integers(0, size))
        cy = int(rng.integers(0, size))
        L = int(rng.integers(12, 26))
        W = int(rng.integers(6, 13))
        ang = float(f1[cy, cx] * np.pi * 2.0 + rng.normal(0, 0.45))
        rad = L + W + 1
        dy_grid, dx_grid = np.mgrid[-rad:rad + 1, -rad:rad + 1]
        u = dx_grid * np.cos(ang) + dy_grid * np.sin(ang)
        v = -dx_grid * np.sin(ang) + dy_grid * np.cos(ang)
        # Silhouette en amande pointue (feuille)
        taper = np.clip(1.0 - np.abs(u) / L, 0.05, 1.0)
        dist = (u / L) ** 2 + (v / (W * taper)) ** 2
        mask = np.clip(1.0 - dist, 0.0, 1.0) ** 0.8
        if not np.any(mask > 0.05):
            continue
        yy = (cy + dy_grid) % size
        xx = (cx + dx_grid) % size
        layer = i / n_leaves
        col = palette[min(3, int(layer * 3.9 + rng.uniform(-0.3, 0.3)))] * rng.uniform(0.88, 1.12)
        m = (mask * 0.85)[:, :, None]
        alb[yy, xx] = alb[yy, xx] * (1.0 - m) + np.clip(col, 0, 1)[None, None, :] * m
        h_leaf = (0.35 + 0.65 * layer) * mask
        height[yy, xx] = np.maximum(height[yy, xx], h_leaf)
        ao[yy, xx] = np.maximum(ao[yy, xx], 0.45 + 0.55 * layer * mask)

    rough = np.clip(0.76 - height * 0.16, 0.48, 0.85)
    save_maps("foliage_kc", np.clip(alb, 0, 1), height, ao, rough, nrm_strength=2.2)


if __name__ == "__main__":
    os.makedirs(OUT_DIR, exist_ok=True)
    gen_asphalt(1024)
    gen_brick(1024)
    gen_concrete(1024)
    gen_metal(512)
    gen_wood(512)
    gen_fabric(512)
    gen_rubber(512)
    gen_foliage(512)

