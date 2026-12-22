"""Bruitages des Tribunes, synthétisés hors ligne sans enregistrements.

python tools/audio/gen_tribunes.py
"""
import numpy as np
from scipy import signal
from sfx_lib import (SR, temps, rng, passe_bas, passe_haut, passe_bande, place,
                     reverbe, fondu, boucle, ecrire)

ROOT = 220.0  # La


def env(t, rise, decay):
    return -np.expm1(-t / rise) * np.exp(-t / decay)


def tone(f):
    return np.sin((2 * np.pi / SR) * np.cumsum(f))


def noise(t, lo, hi, seed):
    a = passe_bande(rng(seed).standard_normal(len(t)), lo, hi)
    return a / (np.std(a) + 1e-8)


def thud(t, start, end, fall, body):
    """Membrane dont la tension se détend après compression."""
    f = end + (start - end) * np.exp(-t / fall)
    return env(t, .0008, body) * (tone(f) + .27 * tone(1.953 * f))


def snap(t, seed):
    q = noise(t, 840, 6200, seed) * env(t, .00035, .005)
    q += .82 * noise(t, 300, 2350, seed + 1) * env(t, .002, .018)
    return q


def partials(t, note, ratios, duration, rise=.002):
    return sum(a * np.sin(2 * np.pi * note * r * t) * env(t, rise, duration / np.sqrt(r))
               for r, a in ratios)


def glass(t, midi, duration=.10):
    pitch = ROOT * 2 ** (midi / 12)
    return partials(t, pitch, [(1., 1.), (2.002, .39), (2.98, .15), (4.11, .13)], duration)


def save(name, y, peak=.74, room=.066):
    # Garder l'attaque sèche et la masse entre 100 et 250 Hz audibles sur Quest.
    y = passe_bas(passe_haut(np.tanh(.98*y), 64), 13200)
    y = reverbe(y, .33, melange=room, hf=3600)
    ecrire(name, fondu(y, .0006, .022), peak)


def gloves():
    t = temps(.46)
    # Prise amortie en deux temps. Les doigts se referment après la paume.
    palm = thud(t, 357, 118, .012, .047) + .49 * snap(t, 881)
    place(palm, snap(t, 647), .027, .27)
    place(palm, thud(t, 360, 178, .011, .034), .035, .46)
    palm += .087 * noise(t, 626, 1810, 575) * env(t, .002, .061)
    save('h10_gants', palm)
    received = .83*palm
    place(received, glass(t, 7), .035, .28)
    place(received, glass(t, 12), .109, .19)
    save('h10_retour', received)
    perfect = palm.copy()
    place(perfect, glass(t, 12, .078), .024, .38)
    place(perfect, glass(t, 19, .112), .081, .255)
    perfect += .088*noise(t, 3880, 7350, 18)*env(t, .042, .081)
    save('h10_contre', perfect, .77, .098)
    save('ramasse', .53*palm + .39*thud(t, 290, 172, .009, .032), .51)

    # La parade ricoche, sans le second claquement du gant.
    metal = partials(t, 521, [(1, .53), (1.486, .29), (2.94, .36), (5.72, .12)], .08)
    shear = tone(882 + 1560*np.exp(-t/.031)) * env(t, .003, .037)
    parry = .64*snap(t, 190) + .66*thud(t, 489, 171, .007, .038)
    save('h10_parade', parry + .32*shear + metal, .76, .12)

    # Le défenseur reçoit le choc physique. Le tireur reçoit une coche courte.
    hit = thud(t, 262, 87, .016, .075) + .55*snap(t, 201)
    hit += .46*noise(t, 184, 625, 78)*env(t, .002, .064)
    place(hit, snap(t, 19), .039, .175)
    save('h10_contact', hit, .76)
    marker = .72*snap(t, 664) + .53*glass(t, 19, .020)
    place(marker, glass(t, 24, .047), .025, .32)
    save('h10_touche', marker[:int(.19*SR)], .67, .028)
    save('contre', .36*marker + glass(t, 7, .126) + .3*glass(t, 19), .55)
    save('ko', .76*hit + .39*glass(t, 0, .20) + .21*glass(t, 7, .22), .62)
    for wall, suffix in enumerate(['sol', 'mousse']):
        f = 153 - wall * 43
        x = .94*thud(t, 333, f, .008, .053-wall*.014)
        x += .35 * snap(t, 23 + wall)
        x += .3 * partials(t, 1.81*f, [(1,.77), (1.604,.43), (3.071,.35)], .047)
        save('h10_' + suffix, passe_bas(x, 6600 - wall*4850), .64)


def release():
    t = temps(.58)
    for i, key in enumerate(['tir0','tir1','tir2','passe']):
        force = [0., .5, 1., .09][i]
        peak = .038 + force * .042
        jet = np.exp(-((t - peak) / (.07 + force * .06))**2) * (1-np.exp(-t/.014))
        air = noise(t, 336, 1600, 385 + i)
        air += .34*noise(t, 1810, 6000, 491 + i)
        air *= jet * (.52 + .16*np.sin(t * (65 + 37*force)))
        # L'attaque du gant précède le déplacement d'air. À pleine charge,
        # une résonance supplémentaire donne du corps sans rajouter du gain.
        pitch = 92 + (266 + force * 182) * np.exp(-t/.068)
        engine = (.37*tone(pitch) + .17*tone(pitch*1.623)) * env(t,.016,.124)
        shot = thud(t, 398, 127 - force*50, .011, .037+force*.043) + .36*snap(t, 287+i)
        shot += .64*air + engine
        if key == 'passe':
            shot = .62*shot + .27*glass(t, 12, .067)
            place(shot, glass(t, 7, .09), .062, .223)
        save('h10_' + key, shot, .69 + force*.087)

    curve = np.exp(-((t - .15)/.102)**2)
    y = (.22*tone(355 + 467*curve) + .44*noise(t, 1128, 4600, 710)) * curve
    save('h10_effet', y, .49)
    lob = .21*tone(290 + 355*(1-np.exp(-t/.13))) * env(t, .073, .174)
    lob += .16*noise(t, 411, 1840, 551)*env(t, .089, .152)
    place(lob, glass(t, 19, .081), .147, .091)
    save('h10_lob', lob, .49)
    for i, note in enumerate((0, 7, 12), 1):
        x = glass(t, note, .061+i*.016) + .35*snap(t, 350+i)
        x += .29*tone(185 + note*17 + 65*np.exp(-t/.041))*env(t, .009, .055)
        if i==3:
            place(x, glass(t,19,.082), .066, .42)
        save('h10_charge'+str(i), x, .42 + i*.027)
    a=temps(2.35)
    air=noise(a,440,2310,729) + .43*noise(a,970,3710,720)
    air*=.75+.098*np.sin(47*a)+.071*np.sin(83*a)
    air+=.13*tone(419+11*np.sin(10*a))
    ecrire('sifflement_vol',boucle(air),.43)


def basket():
    t=temps(.78)
    # Filet tiré puis relâché : trois bandes mobiles de fibres et chocs de mailles.
    web=noise(t, 342, 1106, 455)*env(t,.014,.089)
    web+=.78*noise(t, 1000, 3200, 756)*env(t,.045,.086)
    web+=.43*noise(t, 3220, 8350, 335)*env(t,.072,.15)
    rnd=rng(411)
    for i in range(24):
        place(web,snap(temps(.044),114+i),rnd.uniform(.008,.165),rnd.uniform(.056,.215))
    web += .25*thud(t,316,130,.025,.077)
    save('h10_filet',web,.74,.092)
    # La signature du panier ne recouvre pas le claquement du filet.
    y=np.zeros_like(t)
    for i, (note, gain) in enumerate([(7,.79),(12,.83),(19,.52)]):
        place(y,glass(t,note,.116+i*.021),.074*i,gain)
    save('h10_panier',y,.52,.155)


def stand(side, kind):
    """Petits groupes de voix, souffles et claquements de mains décorrélés."""
    seed={'loop': 260,'cri': 70,'ooh': 180}[kind]+side
    rnd=rng(seed)
    bed=kind=='loop'
    d=12.8 if bed else 2.45
    t=temps(d)
    y=.34*noise(t,217,1340,seed)+.12*noise(t,1390,4920,seed+20)
    # Chaque « voix » suit une courbe d'intonation et deux résonances vocales.
    for i in range(int(d*(27 if bed else 46))):
        u=temps(rnd.uniform(.33,1.43))
        high=rnd.random()<.35
        f=rnd.uniform(130,236)*(1.42 if high else 1)*(1 if bed else 1.29)
        accent=.055 if bed else .32
        h=f*(1+accent*np.sin(4.2*u)+.033*np.sin(rnd.uniform(21,51)*u))
        src=signal.sawtooth(2*np.pi*np.cumsum(h)/SR,.22)
        a,b=((438,949) if kind=='ooh' else (721,1380))
        a*=rnd.uniform(.83,1.17)
        b*=rnd.uniform(.83,1.17)
        vocal=passe_bande(src,a-137,a+137)+.76*passe_bande(src,b-214,b+214)
        place(y,vocal*np.hanning(len(u)),rnd.uniform(0,d),rnd.uniform(.43,1.02))
    for i in range(int(d*(9 if bed else 109))):
        place(y,snap(temps(.044),800+i),rnd.uniform(0,d),rnd.uniform(.23,.61))
    if bed:
        y*=1+.105*np.sin(t*1.89)+.079*np.sin(t*.86)
    else:
        y*=env(t,.20,.71)*(1-np.exp(-t/.074))
    y=reverbe(y,1.04,melange=.29,hf=3200)
    return boucle(y,1.2) if bed else fondu(y,.067,.44)


def crowd():
    for key in ('loop','cri','ooh'):
        left, right=(stand(i,key) for i in range(2))
        # Un centre commun évite le trou dans l'image au casque.
        sides=np.stack([left,right],axis=1)
        sides+=.56*np.mean(sides,axis=1,keepdims=True)
        ecrire('foule_'+key,sides,.51 if key=='loop' else .61)


if __name__=='__main__':
    gloves()
    release()
    basket()
    crowd()
