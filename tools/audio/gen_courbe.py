"""Effet de tranche, relais coupé et retour des gants. Sources entièrement synthétiques."""
from sfx_lib import (SR, np, bruit, ecrire, env_ad, env_cloche, filtre_variable,
                     cloche, fondu, passe_bande, place, reverbe, sature_doux, temps)


def osc(frequency):
    return np.sin(np.cumsum(frequency) * (2*np.pi/SR))


def tranche():
    d=.51
    t=temps(d)
    f=np.exp(-((t-.155)/.14)**2)
    air=filtre_variable(passe_bande(bruit(d, 185),930,8800),1540+5300*f)
    air*=.87+.13*np.sin(t*(157-66*t))
    wobble=5*np.sin(t*35)+2.5*np.sin(41*t)
    key=osc(1090-510*t+305*f+wobble)+.39*osc(1563+290*f+wobble)
    y=(.066*key+1.16*air+.048*osc(310+145*f-170*t))*env_cloche(len(t),.27)
    ecrire("h10_effet",fondu(reverbe(y,.37,melange=.12,hf=3500)),.59)


def contact(tone, seed):
    t=temps(.12)
    edge=passe_bande(bruit(.12,seed),1270,8600)
    return ((.21*edge+osc(tone+1300*np.exp(-t*156))*.54)*env_ad(len(t),.0008,.026)
            +osc(2.42*tone+13*np.exp(-t*100))*.13*env_ad(len(t),.002,.073))


def relais():
    d=.62
    t=temps(d)
    f=92+430*np.exp(-10*t)+8*np.sin(69*t)
    gate=.52+.48*np.cos(36*t+13*np.sin(11*t))
    dry=osc(f)+.38*osc(f*2.013)+.13*osc(f*5.037)
    damp=.38*passe_bande(bruit(d,99),850,4100)*gate
    y=(dry*(.36+.14*gate)+damp)*env_ad(len(t),.008,.41)
    place(y,contact(416,100),0,.87)
    place(y,contact(295,101),.135,.65)
    place(y,contact(272,102),.203,.35)
    ecrire("h10_coupure",fondu(reverbe(sature_doux(y),.4,melange=.21)),.76)
    t=temps(.21)
    click=osc(711+282*(t>.064))*.29*env_ad(len(t),.012,.21)
    place(click,contact(707,104),.0,.62)
    place(click,contact(1006,105),.064,.64)
    ecrire("h10_reprise",fondu(reverbe(click,.213,melange=.16)),.44)


def quai():
    # Deux notes d'une cloche de quai, sens inversé à la descente.
    # Les attaques restent sèches pour marquer l'instant du changement d'étage.
    for name, pair in [('montee',(554.37,830.61)),('descente',(830.61,554.37))]:
        t=temps(.72)
        airflow=passe_bande(bruit(.72,282),650,5900)
        sweep=filtre_variable(airflow,900+3800*np.exp(-((t-.10)/.06)**2))
        y=.148*sweep*env_ad(len(t),.056,.29)
        body=osc(68+92*np.exp(-t*29))*env_ad(len(t),.002,.155)
        y+=.3*body
        for i,n in enumerate(pair):
            note=cloche(n,.52,inharm=(1,2.01,2.747,5.25),amps=(1,.24,.31,.095),decr=1.64)
            place(y,note,.035+i*.134,.27+.13*i)
            place(y,contact(416+127*i,48+i),.026+.134*i,.21)
        ecrire("h10_"+name,fondu(reverbe(y,.37,melange=.21,hf=3200)),.54)


def acquisition():
    # Attache courte en deux crans, sans glissando aigu à chaque changement de cible.
    t=temps(.171)
    y=.32*contact(416,177)
    base=np.zeros_like(t)
    place(base,y,.001)
    place(base,contact(622,187),.039,.26)
    base+=.135*osc(788+15*np.exp(-t*60))*env_ad(len(t),.002,.097)
    ecrire("h10_cible",fondu(reverbe(base,.114,melange=.106)),.44)


if __name__=="__main__":
    quai()
    acquisition()
    tranche()
    relais()
