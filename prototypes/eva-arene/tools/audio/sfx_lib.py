"""Outils de synthèse partagés (numpy/scipy) : tous les sons du lot Fx sont générés, rien n'est échantillonné ailleurs."""
import os
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 44100
SORTIE = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "assets", "audio"))


def rng(graine):
    return np.random.default_rng(graine)


def temps(d):
    return np.arange(int(d * SR)) / SR


def bruit(d, graine=1):
    return rng(graine).standard_normal(int(d * SR))


def passe_bas(x, fc, ordre=2):
    return signal.sosfilt(signal.butter(ordre, min(fc, SR * 0.45), "low", fs=SR, output="sos"), x)


def passe_haut(x, fc, ordre=2):
    return signal.sosfilt(signal.butter(ordre, fc, "high", fs=SR, output="sos"), x)


def passe_bande(x, f1, f2, ordre=2):
    return signal.sosfilt(signal.butter(ordre, [f1, min(f2, SR * 0.45)], "band", fs=SR, output="sos"), x)


def filtre_variable(x, fcs, type_="low", ordre=2, bloc=256):
    """Filtre dont la coupure suit le tableau fcs (un point par échantillon), par blocs, état conservé."""
    out = np.zeros_like(x)
    zi = None
    for i in range(0, len(x), bloc):
        fc = float(np.clip(fcs[min(i, len(fcs) - 1)], 40, SR * 0.45))
        sos = signal.butter(ordre, fc, type_, fs=SR, output="sos")
        if zi is None:
            zi = np.zeros((sos.shape[0], 2))
        out[i:i + bloc], zi = signal.sosfilt(sos, x[i:i + bloc], zi=zi)
    return out


def env_ad(n, attaque, decroit, courbe=3.0):
    """Enveloppe attaque linéaire puis décroissance exponentielle (n échantillons)."""
    t = np.arange(n) / SR
    a = np.clip(t / max(attaque, 1e-4), 0, 1)
    d = np.exp(-courbe * np.clip(t - attaque, 0, None) / max(decroit, 1e-4))
    return a * d


def env_cloche(n, pic=0.4):
    x = np.linspace(0, 1, n)
    return np.sin(np.pi * x ** (np.log(0.5) / np.log(pic))) ** 2


def sinus(f, d, phase=0.0):
    return np.sin(2 * np.pi * f * temps(d) + phase)


def balayage(f0, f1, d, expo=True):
    """Sinus dont la fréquence glisse de f0 à f1."""
    t = temps(d)
    if expo:
        f = f0 * (f1 / f0) ** (t / d)
    else:
        f = f0 + (f1 - f0) * t / d
    return np.sin(2 * np.pi * np.cumsum(f) / SR)


def scie(f, d, harmoniques=24):
    t = temps(d)
    k = int(min(harmoniques, (SR * 0.45) / max(f, 1)))
    x = np.zeros_like(t)
    for h in range(1, max(k, 1) + 1):
        x += np.sin(2 * np.pi * f * h * t) / h
    return x * (2 / np.pi)


def carre(f, d, harmoniques=24):
    t = temps(d)
    k = int(min(harmoniques, (SR * 0.45) / max(f, 1)))
    x = np.zeros_like(t)
    for h in range(1, max(k, 1) + 1, 2):
        x += np.sin(2 * np.pi * f * h * t) / h
    return x * (4 / np.pi) * 0.5


def cloche(f, d, inharm=(1, 2.76, 5.4, 8.93), amps=(1, .6, .35, .2), decr=1.0):
    t = temps(d)
    x = np.zeros_like(t)
    for r, a in zip(inharm, amps):
        x += a * np.sin(2 * np.pi * f * r * t) * np.exp(-t * (4 + 3 * r) / (d * decr))
    return x


def place(dest, x, t0, gain=1.0):
    i = int(t0 * SR)
    if i >= len(dest):
        return
    j = min(len(dest), i + len(x))
    dest[i:j] += x[:j - i] * gain


def sature_doux(x, g=1.0):
    return np.tanh(x * g)


def reverbe(x, duree=1.2, densite=1.0, graine=7, melange=0.25, hf=4000):
    """Réverbération de stade par réponse impulsionnelle bruitée et décroissante."""
    n = int(duree * SR)
    r = rng(graine).standard_normal(n) * np.exp(-6 * np.arange(n) / n)
    r = passe_bas(r, hf)
    r[0] = 0
    r /= np.sqrt(np.sum(r ** 2)) + 1e-9
    y = signal.fftconvolve(x, r)[:len(x) + n // 2]
    sec = np.pad(x, (0, len(y) - len(x)))
    return sec * (1 - melange) + y * melange * 2.0


def fondu(x, entree=0.003, sortie=0.01):
    x = x.copy()
    a, b = int(entree * SR), int(sortie * SR)
    if a > 0:
        x[:a] *= np.linspace(0, 1, a)
    if b > 0:
        x[-b:] *= np.linspace(1, 0, b)
    return x


def boucle(x, recouvrement=0.25):
    """Rend x bouclable : la queue est fondue sur la tête (recouvrement en secondes)."""
    n = int(recouvrement * SR)
    queue, tete = x[-n:], x[:n]
    w = np.linspace(0, 1, n)
    mix = tete * w + queue * (1 - w)
    return np.concatenate([mix, x[n:-n]])


def ecrire(nom, x, pic=0.7, dossier=None):
    """Normalise au pic donné (jamais de saturation), écrit un wav 16 bits 44,1 kHz mono."""
    dossier = dossier or SORTIE
    os.makedirs(dossier, exist_ok=True)
    x = np.nan_to_num(x)
    m = np.max(np.abs(x)) + 1e-9
    y = np.clip(x / m * pic, -0.99, 0.99)
    wavfile.write(os.path.join(dossier, nom + ".wav"), SR, (y * 32767).astype(np.int16))
