"""Génère les bruitages et l'ambiance de foule de « Les Pans de Bois » dans assets/audio/.
Usage : python3 tools/audio/gen_sfx.py   (déterministe : graines fixes)."""
import numpy as np
from sfx_lib import *


def whoosh(d, grave, aigu, graine):
    n = int(d * SR)
    b = bruit(d, graine)
    t = np.linspace(0, 1, n)
    fc = grave + (aigu - grave) * np.sin(np.pi * t) ** 1.5
    x = filtre_variable(b, fc, "low", 2) * env_cloche(n, 0.45)
    return passe_haut(x, 150)


def lancer(nom, d, grave, aigu, graine, gain=1.0):
    ecrire(nom, whoosh(d, grave, aigu, graine) * gain, 0.6)


def sifflement():
    d = 1.0
    t = temps(d)
    x = np.sin(2 * np.pi * 1200 * t) + 0.35 * np.sin(2 * np.pi * 2400 * t)
    x *= 0.8 + 0.2 * np.sin(2 * np.pi * 6 * t)
    s = passe_bande(bruit(d, 11), 1500, 3500) * 0.25
    ecrire("sifflement_vol", boucle(x * 0.5 + s, 0.1), 0.35)


def impact_joueur():
    d = 0.5
    th = balayage(120, 42, d) * env_ad(int(d * SR), 0.002, 0.18)
    claque = passe_haut(bruit(0.06, 3), 900) * env_ad(int(.06 * SR), 0.001, 0.025)
    x = th * 1.0
    place(x, claque, 0, 0.9)
    place(x, passe_bande(bruit(0.15, 4), 200, 700) * env_ad(int(.15 * SR), .001, .06), 0, 0.6)
    ecrire("impact_joueur", sature_doux(x, 1.4), 0.75)


def rebond():
    d = 0.25
    x = balayage(260, 110, d) * env_ad(int(d * SR), 0.001, 0.07)
    place(x, passe_haut(bruit(0.03, 5), 1500) * env_ad(int(.03 * SR), 0.0005, 0.01), 0, 0.5)
    ecrire("rebond", x, 0.5)


def attrape():
    d = 0.3
    claque = passe_bande(bruit(d, 6), 900, 3500) * env_ad(int(d * SR), 0.001, 0.035)
    corps = balayage(210, 130, d) * env_ad(int(d * SR), 0.001, 0.07)
    ecrire("attrape", claque * 0.9 + corps * 0.7, 0.65)


def parfaite():
    d = 1.4
    x = np.zeros(int(d * SR))
    claque = passe_bande(bruit(0.2, 6), 1200, 5000) * env_ad(int(.2 * SR), 0.0005, 0.03)
    place(x, claque, 0, 1.0)
    place(x, balayage(260, 140, 0.2) * env_ad(int(.2 * SR), .001, .06), 0, 0.7)
    place(x, cloche(1318, 1.2, (1, 2, 3.01), (1, .4, .2)), 0.04, 0.5)
    place(x, cloche(1976, 1.1, (1, 2, 3.01), (1, .4, .2)), 0.11, 0.4)
    ecrire("parfaite", x, 0.7)


def verrou():
    x = np.zeros(int(0.2 * SR))
    place(x, sinus(1900, 0.03) * env_ad(int(.03 * SR), .0005, .012), 0, 1)
    place(x, sinus(2600, 0.05) * env_ad(int(.05 * SR), .0005, .02), 0.045, 0.8)
    ecrire("verrou", x, 0.4)


def verrou_bloque():
    d = 0.22
    x = carre(150, d, 10) * env_ad(int(d * SR), .002, .09) * (0.6 + 0.4 * np.sign(np.sin(2 * np.pi * 28 * temps(d))))
    ecrire("verrou_bloque", passe_bas(x, 1200), 0.35)


def paliers():
    freqs = {1: (660, 880), 2: (660, 880, 1100), 3: (660, 880, 1100, 1480)}
    for p, fs in freqs.items():
        d = 0.15 + 0.09 * len(fs) + 0.5
        x = np.zeros(int(d * SR))
        for i, f in enumerate(fs):
            place(x, cloche(f, 0.5, (1, 2, 3), (1, .35, .12)), i * 0.075, 0.8)
        if p == 3:
            place(x, passe_haut(bruit(0.6, 9), 5000) * env_ad(int(.6 * SR), .05, .3), 0.2, 0.15)
        ecrire(f"palier_{p}", x, 0.5)


def surchauffe():
    d = 0.7
    n = int(d * SR)
    h = filtre_variable(bruit(d, 12), np.linspace(6000, 800, n), "low") * env_ad(n, .01, .45)
    g = scie(1, d)  # placeholder neutre
    desc = balayage(520, 90, d) * env_ad(n, .005, .4) * 0.7
    ecrire("surchauffe", h * 0.6 + desc, 0.55)


def desarme():
    d = 0.45
    n = int(d * SR)
    x = carre(80, d, 12) * (0.7 + 0.3 * np.sign(np.sin(2 * np.pi * 22 * temps(d)))) * env_ad(n, .003, .22)
    ecrire("desarme", passe_bas(x, 900) + balayage(180, 70, d) * env_ad(n, .003, .2) * .5, 0.6)


def etourdi():
    d = 1.3
    n = int(d * SR)
    t = temps(d)
    vib = 1 + 0.06 * np.sin(2 * np.pi * 7 * t) * np.exp(-t * 1.5)
    x = np.sin(2 * np.pi * np.cumsum(230 * vib) / SR) * env_ad(n, .002, .8) + cloche(230, d, (1, 2.4, 4.1), (.4, .25, .1))
    ecrire("etourdi", x, 0.6)


def foule_voix(d, graine, montee, grave=True):
    """Rugissement de foule : bruit passé par des formants « a/o », enveloppe qui monte."""
    n = int(d * SR)
    b = bruit(d, graine)
    x = np.zeros(n)
    for f1, f2, g in ((650, 850, 1.0), (1100, 1500, 0.7), (2400, 3000, 0.3)):
        mod = 1 + 0.15 * passe_bas(bruit(d, graine + int(f1)), 6)
        x += passe_bande(b, f1, f2, 2) * mod * g
    t = np.linspace(0, 1, n)
    e = np.clip(t / montee, 0, 1) ** 1.5 * np.exp(-3.0 * np.clip(t - montee, 0, None) / (1 - montee + 0.2))
    return x * e


def contre():
    d = 2.0
    x = foule_voix(d, 21, 0.2)
    boom = balayage(150, 50, 0.5) * env_ad(int(.5 * SR), .002, .25)
    place(x, boom * np.max(np.abs(x)) * 1.2, 0, 1)
    place(x, passe_haut(bruit(.15, 8), 2500) * env_ad(int(.15 * SR), .001, .05) * np.max(np.abs(x)) * 0.6, 0, 1)
    ecrire("contre", reverbe(x, 1.0, melange=0.2), 0.8)


def foule_cri():
    ecrire("foule_cri", foule_voix(1.8, 31, 0.3), 0.6)


def foule_ooh():
    d = 1.3
    n = int(d * SR)
    b = bruit(d, 41)
    x = passe_bande(b, 350, 650) * 1.0 + passe_bande(b, 800, 1100) * 0.4
    ecrire("foule_ooh", x * env_cloche(n, 0.35), 0.5)


def ko():
    d = 1.0
    n = int(d * SR)
    x = balayage(900, 90, d) * env_ad(n, .002, .25) * 0.6
    place(x, balayage(100, 38, 0.6) * env_ad(int(.6 * SR), .002, .3), 0, 1.0)
    place(x, passe_haut(bruit(.2, 17), 800) * env_ad(int(.2 * SR), .001, .06), 0, 0.8)
    ecrire("ko", sature_doux(x, 1.2), 0.75)


def bombe():
    bip = sinus(1500, 0.07) * env_ad(int(.07 * SR), .001, .035)
    ecrire("bombe_bip", bip + 0.3 * sinus(3000, 0.07) * env_ad(int(.07 * SR), .001, .03), 0.5)
    d = 2.2
    n = int(d * SR)
    t = np.linspace(0, 1, n)
    b = filtre_variable(bruit(d, 51), 6000 * (1 - t) ** 2 + 100, "low", 2) * env_ad(n, .004, 1.1)
    sub = balayage(90, 28, 1.5) * env_ad(int(1.5 * SR), .002, .9)
    x = b * 1.0
    place(x, sub * np.max(np.abs(b)) * 1.3, 0, 1)
    place(x, passe_haut(bruit(.12, 52), 2000) * env_ad(int(.12 * SR), .0005, .04) * np.max(np.abs(b)), 0, 1)
    ecrire("bombe_explosion", reverbe(sature_doux(x / np.max(np.abs(x)), 1.5), 1.3, melange=.25), 0.85)
    d = 1.0
    n = int(d * SR)
    r = rng(53)
    cr = np.zeros(n)
    for i in r.integers(0, n - 300, 70):
        cr[i:i + 200] += r.standard_normal(200) * np.exp(-np.arange(200) / 25) * r.uniform(.2, 1)
    cr = passe_haut(cr, 1800) + passe_bande(bruit(d, 54), 3000, 8000) * 0.05
    ecrire("meche", boucle(cr, 0.05), 0.4)


def bouclier():
    d = 2.6
    x = np.zeros(int(d * SR))
    for r, a in zip((1, 1.47, 2.09, 2.57, 3.20, 4.11), (1, .8, .6, .5, .35, .25)):
        t = temps(d)
        x += a * np.sin(2 * np.pi * 196 * r * t + 1.2 * np.sin(2 * np.pi * 3 * t)) * np.exp(-t * (1.1 + .45 * r))
    place(x, passe_haut(bruit(.1, 61), 1500) * env_ad(int(.1 * SR), .0005, .03), 0, 1.5)
    ecrire("bouclier", reverbe(x, 1.0, melange=.2), 0.7)
    d = 0.6
    n = int(d * SR)
    e = np.zeros(n)
    r = rng(62)
    for i in range(14):
        place(e, sinus(r.uniform(2500, 6500), 0.12) * env_ad(int(.12 * SR), .0005, .05), r.uniform(0, .3), r.uniform(.3, 1))
    ecrire("bouclier_eclat", e, 0.5)


def monte_charge():
    d = 1.5
    t = temps(d)
    x = scie(50, d, 14) * (0.75 + 0.25 * np.sin(2 * np.pi * 4 * t)) + 0.5 * scie(100, d, 8) * (0.6 + 0.4 * np.sin(2 * np.pi * 6 * t))
    x = passe_bas(x, 700) + 0.08 * passe_bande(bruit(d, 71), 200, 900)
    ecrire("monte_charge", boucle(x, 0.1), 0.45)


def tuyau():
    d = 0.8
    n = int(d * SR)
    t = np.linspace(0, 1, n)
    x = filtre_variable(bruit(d, 81), 250 + 2800 * t ** 2, "low", 2) * (0.3 + t) * env_ad(n, .01, 0.9, 1.0)
    pop = balayage(500, 120, .15) * env_ad(int(.15 * SR), .001, .05)
    out = x * 1.0
    place(out, pop * np.max(np.abs(x)) * 1.3, d - 0.2, 1)
    ecrire("tuyau", out[:n], 0.6)


def compte():
    ecrire("compte_tick", (sinus(880, 0.18) + .3 * sinus(1760, .18)) * env_ad(int(.18 * SR), .002, .08), 0.5)
    d = 0.8
    x = np.zeros(int(d * SR))
    for f, a in ((1320, 1), (1760, .8), (2640, .4)):
        place(x, sinus(f, 0.7) * env_ad(int(.7 * SR), .003, .25), 0, a)
    ecrire("compte_go", x, 0.6)


def fin_manche():
    d = 2.2
    n = int(d * SR)
    x = (scie(220, d, 14) + scie(277.2, d, 14) * .8 + scie(330, d, 14) * .6)
    e = env_ad(n, .03, 1.3, 2.2)
    x = filtre_variable(x, np.linspace(3500, 900, n), "low") * e
    x2 = x[int(1.0 * SR):] * 0
    ecrire("fin_manche", reverbe(x, 1.2, melange=.25), 0.6)


def menace():
    x = np.zeros(int(0.7 * SR))
    for i in range(2):
        s = balayage(420, 980, 0.22) * env_ad(int(.22 * SR), .005, .2, 1.5)
        place(x, s + 0.3 * balayage(840, 1960, .22) * env_ad(int(.22 * SR), .005, .15), i * 0.27)
    ecrire("menace", x, 0.5)


def divers():
    d = 0.18
    ecrire("ramasse", balayage(300, 700, d) * env_ad(int(d * SR), .002, .06) * .5 + passe_haut(bruit(d, 91), 1500) * env_ad(int(d * SR), .001, .02) * .3, 0.5)
    ecrire("alerte_attente", sinus(1100, 0.1) * env_ad(int(.1 * SR), .002, .04), 0.4)
    x = np.zeros(int(1.0 * SR))
    for i, f in enumerate((784, 988, 1175, 1568)):
        place(x, cloche(f, .6, (1, 2, 3), (1, .3, .1)), i * .06)
    ecrire("objet_recu", x, 0.5)
    ecrire("banniere", whoosh(0.5, 300, 4000, 92) * .8 + 0, 0.5)
    x = np.zeros(int(1.0 * SR))
    place(x, whoosh(0.4, 500, 5000, 93), 0, 1)
    place(x, cloche(1047, .6, (1, 2, 3), (1, .3, .1)), .25, 0.6)
    ecrire("coup_special", x, 0.6)


def ambiance_foule():
    """Murmure de tribune de 12 s, bouclable : bruit rose filtré, légères vagues d'applaudissements."""
    d = 12.0
    n = int(d * SR)
    b = bruit(d, 101)
    x = passe_bande(b, 250, 900) * 1.0 + passe_bande(b, 900, 2200) * 0.5
    lent = passe_bas(bruit(d, 102), 0.7)
    lent = (lent - lent.min()) / (lent.max() - lent.min() + 1e-9)
    x *= 0.55 + 0.45 * lent
    # applaudissements diffus : impulsions denses filtrées
    r = rng(103)
    cl = np.zeros(n)
    for i in r.integers(0, n - 400, 2600):
        cl[i:i + 250] += r.standard_normal(250) * np.exp(-np.arange(250) / 30) * r.uniform(.2, 1)
    x += passe_bande(cl, 1500, 6000) * 0.05
    ecrire("foule_loop", boucle(x, 0.8), 0.45)


if __name__ == "__main__":
    lancer("lancer_faible", 0.35, 300, 1800, 1, 0.8)
    lancer("lancer_moyen", 0.42, 400, 3000, 2)
    lancer("lancer_fort", 0.5, 500, 5000, 3, 1.2)
    sifflement(); impact_joueur(); rebond(); attrape(); parfaite(); verrou(); verrou_bloque(); paliers()
    surchauffe(); desarme(); etourdi(); contre(); foule_cri(); foule_ooh(); ko(); bombe(); bouclier()
    monte_charge(); tuyau(); compte(); fin_manche(); menace(); divers(); ambiance_foule()
    print("sfx ok")
