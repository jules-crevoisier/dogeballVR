"""Génère les textures partagées : grain.png (détail tuilable multiplié sur les couleurs de sommets)
et ciel.png (panorama équirectangulaire, fin d'après-midi). Lancer : blender -b -P gen_textures.py"""
import bpy, numpy as np, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import OUT_TEX, GRAIN_PATH


def tileable_noise(n, cutoff_lo, cutoff_hi, rng):
    """Bruit tuilable passe-bande (filtrage FFT)."""
    w = rng.standard_normal((n, n))
    f = np.fft.fft2(w)
    fx = np.fft.fftfreq(n)[:, None]
    fy = np.fft.fftfreq(n)[None, :]
    r = np.sqrt(fx ** 2 + fy ** 2) * n
    mask = np.exp(-((r / cutoff_hi) ** 2)) * (1 - np.exp(-((r / max(cutoff_lo, 0.01)) ** 2)))
    out = np.real(np.fft.ifft2(f * mask))
    return out / (out.std() + 1e-9)


def save(name, arr, path, alpha=False):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=alpha)
    px = np.ones((h, w, 4), dtype=np.float32)
    px[..., :arr.shape[2]] = arr
    img.pixels.foreach_set(px.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()


def grain():
    n = 256
    rng = np.random.default_rng(7)
    big = tileable_noise(n, 1, 6, rng)       # marbrures larges
    mid = tileable_noise(n, 6, 40, rng)      # grain moyen
    fine = tileable_noise(n, 40, 200, rng)   # poussière
    # fibres légèrement verticales (bois / enduit brossé)
    fib = tileable_noise(n, 8, 120, rng)
    fib = (fib + np.roll(fib, 3, 0) + np.roll(fib, -3, 0)) / 3
    v = 0.86 + 0.045 * big + 0.04 * mid + 0.03 * fine + 0.02 * fib
    # quelques éraflures sombres
    sc = tileable_noise(n, 30, 90, rng)
    v -= 0.07 * np.clip(sc - 1.8, 0, 2)
    v = np.clip(v, 0.55, 1.0)
    v = np.round(v * 48) / 48   # quantifié : PNG plus léger
    rgb = np.stack([v, v * 0.995, v * 0.985], axis=-1)
    save('grain', rgb.astype(np.float32), GRAIN_PATH)


def sky():
    w, h = 2048, 1024
    ys = (np.arange(h)[:, None] + 0.5) / h          # 0 haut -> 1 bas
    xs = (np.arange(w)[None, :] + 0.5) / w
    elev = (0.5 - ys) * np.pi                        # +pi/2 zénith
    az = (xs - 0.5) * 2 * np.pi
    zen = np.array([0.20, 0.34, 0.66])
    mid = np.array([0.95, 0.60, 0.50])
    hor = np.array([1.0, 0.76, 0.46])
    t = np.clip(np.sin(elev), 0, 1)[..., None]
    base = hor * (1 - t ** 0.55) + zen * (t ** 0.55)
    base = base * (1 - 0.35 * np.exp(-((elev - 0.25) / 0.25) ** 2))[..., None] + mid * (0.35 * np.exp(-((elev - 0.25) / 0.25) ** 2))[..., None]
    # soleil bas, à l'ouest-sud
    sa = -2.2
    d = np.arccos(np.clip(np.sin(elev) * np.sin(0.18) + np.cos(elev) * np.cos(0.18) * np.cos(az - sa), -1, 1))
    base = base + np.array([1.0, 0.72, 0.40]) * (0.9 * np.exp(-(d / 0.07) ** 2) + 0.35 * np.exp(-(d / 0.5) ** 2))[..., None]
    # nuages étirés
    rng = np.random.default_rng(3)
    cl = tileable_noise(1024, 2, 10, rng)[:h, :]
    cl = np.concatenate([cl, cl], axis=1)[:, :w]
    cm = np.clip((cl - 0.4) * 0.7, 0, 1) * np.clip(np.sin(elev) * 3 + 0.4, 0, 1)
    cm = cm[..., None]
    lit = np.array([1.0, 0.82, 0.68]) * (0.8 + 0.2 * np.exp(-((d / 1.2) ** 2)))[..., None]
    base = base * (1 - 0.7 * cm) + lit * 0.7 * cm
    # sous l'horizon : brume chaude
    base = np.where((elev < 0)[..., None], hor * 0.55, base)
    save('ciel', np.clip(base, 0, 1).astype(np.float32), os.path.join(OUT_TEX, 'ciel.png'))


if __name__ == '__main__':
    os.makedirs(OUT_TEX, exist_ok=True)
    grain()
    sky()
    print('textures ok')
