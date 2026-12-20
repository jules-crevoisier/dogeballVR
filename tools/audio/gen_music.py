"""Boucle musicale « synthé rétro années 80 » : 124 bpm, 16 mesures, la mineur, bouclable.
Usage : python3 tools/audio/gen_music.py"""
import numpy as np
from sfx_lib import *

BPM = 124
TEMPS = 60.0 / BPM
MESURE = 4 * TEMPS
MESURES = 16
QUEUE = 1.5  # secondes de résonance repliées sur le début pour boucler sans clic

def hz(m):
    return 440.0 * 2 ** ((m - 69) / 12)

# Grille d'accords (une mesure chacun) : Am F C G, puis variation sur les mesures 9-12 et 13-16.
ACCORDS = {
    "Am": (45, (57, 60, 64)), "F": (41, (53, 57, 60)), "C": (48, (55, 60, 64)), "G": (43, (55, 59, 62)),
    "Em": (40, (55, 59, 64)), "Dm": (38, (53, 57, 62)),
}
GRILLE = ["Am", "F", "C", "G"] * 2 + ["Am", "F", "G", "Em"] + ["Am", "Dm", "G", "G"]


def note_scie(m, d, coupure, vol=1.0, a=0.005, s=0.7, r=0.08):
    f = hz(m)
    x = scie(f, d + r, 18) + scie(f * 1.006, d + r, 18) * 0.8
    n = len(x)
    e = np.ones(n)
    na = int(a * SR)
    e[:na] = np.linspace(0, 1, na)
    nr = int(r * SR)
    e[-nr:] = np.linspace(s, 0, nr)
    e[na:-nr] = np.linspace(1, s, n - na - nr)
    x = passe_bas(x, coupure) * e
    return x * vol


def kick():
    n = int(0.3 * SR)
    return balayage(160, 45, 0.3) * env_ad(n, .001, .13) * 1.2


def caisse_claire():
    n = int(0.3 * SR)
    return (passe_bande(bruit(0.3, 5), 1200, 7000) * env_ad(n, .001, .09) * 0.8 + balayage(220, 150, .3) * env_ad(n, .001, .06) * .5)


def charley(ouvert=False):
    d = 0.25 if ouvert else 0.05
    n = int(d * SR)
    return passe_haut(bruit(d, 9 if ouvert else 8), 7000) * env_ad(n, .0005, d * .4) * 0.35


def rendre():
    total = MESURES * MESURE + QUEUE
    buf = np.zeros(int(total * SR))
    for m in range(MESURES):
        t0 = m * MESURE
        acc = GRILLE[m]
        basse, tierce = ACCORDS[acc]
        intensite = 0 if m < 2 else (1 if m < 8 else 2)
        # batterie
        for b in range(4):
            if m >= 1 or b == 0:
                place(buf, kick(), t0 + b * TEMPS, 0.9)
            if b in (1, 3) and m >= 2:
                place(buf, caisse_claire(), t0 + b * TEMPS, 0.7)
            if m >= 2:
                place(buf, charley(), t0 + b * TEMPS, 0.6)
                place(buf, charley(True), t0 + (b + .5) * TEMPS, 0.5)
        # basse en croches
        for k in range(8):
            mid = basse + (12 if k % 4 == 3 else 0)
            place(buf, note_scie(mid, TEMPS * .45, 900, 0.5, s=.4), t0 + k * TEMPS / 2, 1.0)
        # nappe
        if m >= 4:
            for p in tierce:
                place(buf, note_scie(p, MESURE * .98, 1800, 0.12, a=.15, s=.9, r=.2), t0, 1.0)
        # arpège rapide en doubles-croches (dès la mesure 5)
        if m >= 4:
            ordre = [tierce[0] + 12, tierce[1] + 12, tierce[2] + 12, tierce[1] + 12]
            for k in range(16):
                place(buf, note_scie(ordre[k % 4], TEMPS * .22, 3200, 0.14, s=.2, r=.05), t0 + k * TEMPS / 4, 1.0)
        # mélodie (dès la mesure 9) : cellule de 2 mesures
        if m >= 8:
            gam = {"Am": (69, 72, 76, 72), "F": (72, 69, 65, 69), "C": (76, 72, 67, 72), "G": (74, 71, 67, 71),
                   "Em": (71, 67, 64, 67), "Dm": (74, 69, 65, 69)}[acc]
            rythme = [0, 1.5, 2, 3]
            for note, pos in zip(gam, rythme):
                place(buf, note_scie(note, TEMPS * 1.2 if pos in (0, 2) else TEMPS * .8, 2800, 0.34, a=.01, s=.6, r=.15), t0 + pos * TEMPS, 1.0)
    # écho (delay à croche pointée) pour l'ampleur
    ret = int(TEMPS * 0.75 * SR)
    eff = buf.copy()
    eff[ret:] += buf[:-ret] * 0.28
    eff[2 * ret:] += buf[:-2 * ret] * 0.12
    n = int(MESURES * MESURE * SR)
    out = eff[:n].copy()
    queue = eff[n:]
    out[:len(queue)] += queue
    return out


if __name__ == "__main__":
    x = rendre()
    x = passe_haut(x, 35)
    ecrire("musique_arene", sature_doux(x / np.max(np.abs(x)), 1.1), 0.5)
    print("musique ok", len(x) / SR, "s")
