"""Génère les sons des gags (trophées canards, onomatopées, taches) dans assets/audio/.
Usage : python3 tools/audio/gen_gags.py   (déterministe : graines fixes).

gag_pouet    : couinement de canard en caoutchouc (trophée gagné)
gag_bonk     : « bonk » de dessin animé (touche)
gag_boing    : ressort qui vibre (canards qui s'envolent)
gag_ploc     : tache de peinture qui claque sur un mur
gag_trombone : trombone triste « wah wah wah waaah » (perte de la pile de canards)
gag_gonfle   : baudruche qui se gonfle en couinant (tête de la victime au K.O.)
gag_pfff     : baudruche qui se dégonfle en pétaradant (fin du gag)
gag_canette  : canette qui tombe d'un distributeur et rebondit sur l'asphalte (carte Le Quartier)
gag_pschitt  : canette qui gicle sur un joueur : « pschitt » de mousse qui pétille (canette lancée)
gag_geyser   : canette secouée qui explose : gros jet sifflant, gargouillis de mousse (canette secouée)
gag_secoue   : canette secouée dans la main : liquide qui clapote, une variante par secousse
Couinement, « bonk » et « ploc » existent en 3 variantes (suffixes _2 et _3) pour ne pas lasser.
"""
import numpy as np
from sfx_lib import *


def pouet(nom="gag_pouet", f0=1150, monte=650, d=0.32, graine=31):
    """Air qui passe dans un sifflet de canard : deux formants nasillards, hauteur qui monte puis retombe."""
    n = int(d * SR)
    t = np.arange(n) / SR
    k = np.linspace(0, 1, n)
    f = f0 + monte * np.sin(np.pi * k ** 0.7) - 250 * k
    ph = 2 * np.pi * np.cumsum(f) / SR
    # onde riche (anche) : carré adouci + bruit d'air
    x = np.tanh(3.0 * np.sin(ph)) + 0.25 * np.sin(2 * ph) + 0.15 * passe_bande(bruit(d, graine), 2000, 6000)
    x = passe_bande(x, 700, 5200)
    x *= 1 + 0.18 * np.sin(2 * np.pi * 28 * t)            # trémolo de la pression
    x *= env_ad(n, 0.015, 0.26, 2.0)
    ecrire(nom, fondu(x), 0.7)


def bonk(nom="gag_bonk", haut=520, bas=180, bois=780, graine=5):
    """Bloc de bois creux + chute de hauteur : le coup de casserole des cartoons."""
    d = 0.45
    n = int(d * SR)
    corps = balayage(haut, bas, d) * env_ad(n, 0.001, 0.22, 4.0)
    bloc = cloche(bois, 0.18, inharm=(1, 2.31, 3.9), amps=(1, .5, .25), decr=3.0)
    clic = passe_haut(bruit(0.02, graine), 2500) * env_ad(int(0.02 * SR), 0.0005, 0.01)
    x = corps * 0.9
    place(x, bloc, 0, 0.8)
    place(x, clic, 0, 0.6)
    ecrire(nom, sature_doux(x, 1.6), 0.8)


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


def ploc(nom="gag_ploc", graine=17, coupure=1400, g0=900, g1=1700):
    """Peinture mouillée qui s'écrase : bruit étouffé + petite goutte aiguë."""
    d = 0.3
    n = int(d * SR)
    splat = passe_bas(bruit(d, graine), coupure) * env_ad(n, 0.002, 0.09, 3.0)
    goutte = balayage(g0, g1, 0.07) * env_ad(int(0.07 * SR), 0.002, 0.05)
    x = splat * 1.0
    place(x, goutte, 0.05, 0.35)
    ecrire(nom, sature_doux(x, 1.3), 0.6)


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


def gonfle():
    """Baudruche qu'on gonfle : couinement de caoutchouc qui monte par à-coups, souffle derrière."""
    d = 0.42
    n = int(d * SR)
    t = np.arange(n) / SR
    k = np.linspace(0, 1, n)
    f = 380 + 900 * k ** 1.4 + 60 * np.sin(2 * np.pi * 9 * t)
    ph = 2 * np.pi * np.cumsum(f) / SR
    x = np.tanh(2.2 * np.sin(ph)) * (0.6 + 0.4 * (np.sin(2 * np.pi * 9 * t) > 0))
    x = passe_bande(x, 300, 4200) + 0.2 * passe_bande(bruit(d, 43), 800, 3000)
    x *= env_ad(n, 0.02, 0.36, 1.5)
    ecrire("gag_gonfle", fondu(x), 0.6)


def pfff():
    """Baudruche qui se vide : pétarade grave et irrégulière, hauteur qui tombe."""
    d = 0.75
    n = int(d * SR)
    t = np.arange(n) / SR
    k = np.linspace(0, 1, n)
    f = 260 * (1 - 0.55 * k) + 35 * np.sin(2 * np.pi * 7 * t)
    ph = 2 * np.pi * np.cumsum(f) / SR
    lent = passe_bas(bruit(d, 59), 30)
    lent = 0.5 + 0.5 * lent / (np.abs(lent).max() + 1e-9)
    x = np.sign(np.sin(ph)) * (0.55 + 0.45 * lent)
    x = passe_bande(x, 120, 2600) + 0.25 * passe_bande(bruit(d, 61), 1500, 5000) * (1 - k)
    x *= env_ad(n, 0.01, 0.68, 1.3)
    ecrire("gag_pfff", fondu(sature_doux(x, 1.4)), 0.6)


def canette():
    """Canette alu : clac métallique creux, deux petits rebonds, roulement qui grésille."""
    d = 0.7
    n = int(d * SR)
    x = np.zeros(n)
    for t0, a, f in ((0.0, 1.0, 2350), (0.16, 0.55, 2600), (0.27, 0.3, 2800)):
        c = cloche(f, 0.12, inharm=(1, 1.47, 2.09, 2.71), amps=(1, .7, .5, .3), decr=6.0)
        place(x, c, t0, a)
        place(x, passe_haut(bruit(0.015, int(f)), 3000) * env_ad(int(0.015 * SR), 0.0005, 0.01), t0, 0.5 * a)
    k = np.arange(n) / SR
    roul = passe_bande(bruit(d, 71), 1800, 6000) * np.clip((k - 0.3) * 4, 0, 1) * np.exp(-3.2 * np.clip(k - 0.3, 0, None))
    roul *= 0.6 + 0.4 * np.sin(2 * np.pi * 23 * k)
    x += 0.18 * roul
    ecrire("gag_canette", fondu(x), 0.6)


def pschitt(nom="gag_pschitt", d=0.55, f1=2500, f2=9000, graine=81, bulles=26):
    """Jet de gaz : souffle aigu qui s'ouvre d'un coup, puis pétillement de bulles qui s'éteint."""
    n = int(d * SR)
    k = np.arange(n) / SR
    jet = passe_bande(bruit(d, graine), f1, f2) * env_ad(n, 0.004, d * 0.85, 2.2)
    x = jet
    r = rng(graine + 1)
    for _ in range(bulles):
        t0 = r.uniform(0.05, d * 0.9)
        f = r.uniform(1800, 4200)
        c = sinus(f, 0.012) * env_ad(int(0.012 * SR), 0.0005, 0.011)
        place(x, c, t0, r.uniform(0.15, 0.4) * (1 - t0 / d))
    ecrire(nom, fondu(sature_doux(x, 1.2)), 0.65)


def geyser():
    """Canette secouée qui explose : claquement, long jet sifflant, gargouillis grave de mousse."""
    d = 1.3
    n = int(d * SR)
    k = np.arange(n) / SR
    x = np.zeros(n)
    place(x, passe_bande(bruit(0.03, 91), 300, 5000) * env_ad(int(0.03 * SR), 0.0005, 0.028), 0.0, 1.0)
    jet = passe_bande(bruit(d, 92), 1500, 10000) * env_ad(n, 0.01, d * 0.9, 1.6)
    jet *= 0.75 + 0.25 * np.sin(2 * np.pi * 11 * k)
    glou = passe_bande(bruit(d, 93), 150, 900) * env_ad(n, 0.08, d * 0.85, 2.0)
    glou *= 0.5 + 0.5 * np.sign(np.sin(2 * np.pi * (9 + 5 * k) * k))
    x += 0.9 * jet + 0.5 * glou
    ecrire("gag_geyser", fondu(sature_doux(x, 1.3)), 0.7)


def secoue(nom="gag_secoue", graine=101, f=420):
    """Une secousse : liquide qui claque contre l'alu, court et mat."""
    d = 0.16
    n = int(d * SR)
    x = passe_bande(bruit(d, graine), f, f * 6) * env_ad(n, 0.003, 0.13, 2.5)
    c = cloche(f * 5.5, 0.08, inharm=(1, 1.47, 2.09), amps=(1, .5, .3), decr=9.0)
    place(x, c, 0.0, 0.25)
    ecrire(nom, fondu(x), 0.5)


if __name__ == "__main__":
    pouet()
    pouet("gag_pouet_2", f0=1350, monte=500, d=0.26, graine=32)
    pouet("gag_pouet_3", f0=980, monte=820, d=0.38, graine=33)
    bonk()
    bonk("gag_bonk_2", haut=620, bas=240, bois=930, graine=6)
    bonk("gag_bonk_3", haut=430, bas=140, bois=660, graine=7)
    boing()
    ploc()
    ploc("gag_ploc_2", graine=18, coupure=1100, g0=800, g1=1400)
    ploc("gag_ploc_3", graine=19, coupure=1800, g0=1100, g1=2100)
    trombone()
    gonfle()
    pfff()
    canette()
    pschitt()
    pschitt("gag_pschitt_2", d=0.48, f1=2900, f2=9500, graine=84, bulles=20)
    geyser()
    secoue()
    secoue("gag_secoue_2", graine=102, f=360)
    secoue("gag_secoue_3", graine=103, f=500)
    print("sons des gags écrits")
