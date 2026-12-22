"""Génère les sons des gags (trophées canards, onomatopées, taches) dans assets/audio/.
Usage : python3 tools/audio/gen_gags.py   (déterministe : graines fixes).

gag_pouet    : couinement de canard en caoutchouc (trophée gagné)
gag_bonk     : « bonk » de dessin animé (touche)
gag_boing    : ressort qui vibre (canards qui s'envolent)
gag_ploc     : tache de peinture qui claque sur un mur
gag_trombone : trombone triste « wah wah wah waaah » (perte de la pile de canards)
"""
import numpy as np
from sfx_lib import *


def pouet():
    """Air qui passe dans un sifflet de canard : deux formants nasillards, hauteur qui monte puis retombe."""
    d = 0.32
    n = int(d * SR)
    t = np.arange(n) / SR
    k = np.linspace(0, 1, n)
    f = 1150 + 650 * np.sin(np.pi * k ** 0.7) - 250 * k
    ph = 2 * np.pi * np.cumsum(f) / SR
    # onde riche (anche) : carré adouci + bruit d'air
    x = np.tanh(3.0 * np.sin(ph)) + 0.25 * np.sin(2 * ph) + 0.15 * passe_bande(bruit(d, 31), 2000, 6000)
    x = passe_bande(x, 700, 5200)
    x *= 1 + 0.18 * np.sin(2 * np.pi * 28 * t)            # trémolo de la pression
    x *= env_ad(n, 0.015, 0.26, 2.0)
    ecrire("gag_pouet", fondu(x), 0.7)


def bonk():
    """Bloc de bois creux + chute de hauteur : le coup de casserole des cartoons."""
    d = 0.45
    n = int(d * SR)
    corps = balayage(520, 180, d) * env_ad(n, 0.001, 0.22, 4.0)
    bloc = cloche(780, 0.18, inharm=(1, 2.31, 3.9), amps=(1, .5, .25), decr=3.0)
    clic = passe_haut(bruit(0.02, 5), 2500) * env_ad(int(0.02 * SR), 0.0005, 0.01)
    x = corps * 0.9
    place(x, bloc, 0, 0.8)
    place(x, clic, 0, 0.6)
    ecrire("gag_bonk", sature_doux(x, 1.6), 0.8)


def boing():
    """Ressort : hauteur qui oscille autour d'une glissade descendante, amortie."""
    d = 0.7
    n = int(d * SR)
    t = np.arange(n) / SR
    base = 330 * np.exp(-1.3 * t) + 110
    vib = 1 + 0.35 * np.sin(2 * np.pi * 14 * t) * np.exp(-3.0 * t)
    ph = 2 * np.pi * np.cumsum(base * vib) / SR
    x = np.sin(ph) + 0.35 * np.sin(3 * ph) + 0.12 * np.sin(5 * ph)
    x *= env_ad(n, 0.004, 0.6, 2.2)
    ecrire("gag_boing", fondu(x), 0.65)


def ploc():
    """Peinture mouillée qui s'écrase : bruit étouffé + petite goutte aiguë."""
    d = 0.3
    n = int(d * SR)
    splat = passe_bas(bruit(d, 17), 1400) * env_ad(n, 0.002, 0.09, 3.0)
    goutte = balayage(900, 1700, 0.07) * env_ad(int(0.07 * SR), 0.002, 0.05)
    x = splat * 1.0
    place(x, goutte, 0.05, 0.35)
    ecrire("gag_ploc", sature_doux(x, 1.3), 0.6)


def trombone():
    """Trombone triste : 3 notes qui descendent par demi-tons, puis une longue note avec vibrato."""
    notes = [(293.7, 0.28), (277.2, 0.28), (261.6, 0.28), (246.9, 0.95)]
    out = []
    for i, (f, d) in enumerate(notes):
        n = int(d * SR)
        t = np.arange(n) / SR
        vib = 1 + (0.012 * np.sin(2 * np.pi * 5.5 * t) * np.clip((t - 0.15) * 3, 0, 1) if i == 3 else np.zeros(n))
        ph = 2 * np.pi * np.cumsum(f * vib) / SR
        # cuivre : harmoniques fortes, filtre qui s'ouvre à l'attaque (« wah »)
        x = sum(np.sin(k * ph) / k ** 0.8 for k in range(1, 12))
        fc = 400 + 1600 * env_ad(n, 0.06, d * 0.9, 1.5)
        x = filtre_variable(x, fc, "low", 2)
        x *= env_ad(n, 0.03, d * 0.95, 1.2)
        out.append(x)
    x = np.concatenate(out)
    ecrire("gag_trombone", fondu(reverbe(x, 0.8, melange=0.15)), 0.6)


if __name__ == "__main__":
    pouet()
    bonk()
    boing()
    ploc()
    trombone()
    print("sons des gags écrits")
