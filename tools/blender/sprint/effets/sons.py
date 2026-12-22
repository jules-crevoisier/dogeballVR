"""Création hors ligne des sons originaux de Core. Python 3, numpy, scipy.
La fréquence de jeu est de 48 kHz. Toutes les prises sont en mono pour le
placement spatial. Le montage de démonstration stéréo est reconstruit en fin.
"""
from pathlib import Path
import math
import sys
import wave
import numpy as np
from scipy import signal

RATE = 48000
BANK = Path(__file__).parent / "sons"
BANK.mkdir(exist_ok=True)
rng = np.random.default_rng(814733)
samples = {}


def write(file, array):
    with wave.open(str(file), "wb") as w:
        w.setparams((1 if array.ndim == 1 else array.shape[-1], 2, RATE, 0, "NONE", ""))
        w.writeframes((np.clip(array, -.999, .999) * 32767).astype("<i2").tobytes())


def time(dur):
    return np.arange(round(dur * RATE)) / RATE


def env(t, rise=.003, decay=.12):
    return (1-np.exp(-t/rise)) * np.exp(-t/decay)


def fade(x):
    return .5 - .5*np.cos(math.pi*np.clip(x, 0, 1))


def band(t, low, high):
    raw = rng.standard_normal(t.size)
    sos = signal.butter(3, (low, high), btype="bandpass", fs=RATE, output="sos")
    out = signal.sosfilt(sos, raw)
    return out / (out.std() + 1e-8)


def osc(hz, phase=0):
    return np.sin(2*math.pi/RATE*np.cumsum(hz)+phase)


def stretch(t, hz, amount, decay):
    return osc(hz + amount*np.exp(-t/decay))


def chime(t, hz, length, shift=0.):
    x = np.maximum(0, t-shift)
    return sum(w*np.sin(2*math.pi*x*(hz*r) + .21*np.sin(19*x)) *
               env(x, .0016, length/mult) for r, mult, w in
               [(1, 1, .6), (1.51, 2.4, .45), (2.76, 4.2, .14), (3.94, 6, .08)])


def put(name, data, gain):
    t = np.arange(data.size) / RATE
    # Une courte réflexion métallique, un seul espace acoustique.
    dry = data.copy()
    for seconds, volume in [(0.019,.136), (.023,-.082), (.034,.081), (.057,.053), (.085,.046), (.147,.024)]:
        n = round(seconds*RATE)
        data[n:] += volume*dry[:-n]
    ir = band(t, 326, 6870)*env(np.maximum(0,t-.021), .021, .097)
    ir = ir / (np.linalg.norm(ir) + 1e-7)
    data += .154*signal.fftconvolve(dry, ir)[:len(dry)]
    data *= fade(t/.0008) * fade((t[-1]-t)/.042)
    data = np.tanh(data / (np.percentile(np.abs(data),99.92)+1e-7)*.93)
    data = data * gain / (abs(data).max()+1e-6)
    samples[name] = data
    write(BANK / (name+".wav"), data)


for i, transpose in enumerate([1., 1.047, .971]):
    # Les frottements du caoutchouc se séparent en deux résonances à mesure
    # que la vitesse angulaire augmente. Le verrou se joue indépendamment.
    t = time(1.09)
    p = fade(t/.99)
    flutter = .82+.18*np.sin(t*18 + t*t*32+i)
    f = (82+85*p)*transpose
    harmonic = osc(f) + .43*osc(f*2.013) + .22*osc(f*3.007)
    air = .49*band(t,183,438)+.15*band(t,794,1430)+.05*band(t,1418,4612)
    air += .185*osc(f*5.746,2.1)*p
    tone = (.28+.69*p)*fade(t/.22)*fade((1.02-t)/.097)
    arrest = (.53*stretch(t,92,153,.033)+.159*band(t,750,2500))*env(t,.005,.051)
    put("charge%d" % i,(.34*harmonic+air*flutter)*tone+arrest,.39)

    t = time(.412)
    locked = (.28*band(t,2560,7941)+stretch(t,133,250,.03))*env(t,.0013,.034)
    locked += .28*chime(t,658*transpose,.072)+.14*chime(t,990*transpose,.092,.032)
    put("verrou%d" % i,locked,.41)

    t = time(.44)
    snap = (.26*band(t,1500,5911)+.44*band(t,790,1563))*env(t,.002,.025)
    body = 1.06*stretch(t,79.,186*transpose,.025)*env(t,.002,.073)
    rise = (.57*band(t,122,390) + .09*band(t,2400,8200))*env(t,.016,.063)
    put("depart%d" % i,snap+body+rise,.71)

    t = time(.918)
    p = fade(t/.86)
    wind = band(t,133,421)*.5+.26*band(t,380,930)
    wind += .18*band(t,850,1540)+.085*band(t,1650,4930)
    wind += .24*osc((309+138*np.sin(4.5*t)-134*p)*transpose)
    wind += .139*osc((975-610*p)*transpose)
    rise = (.27+.73*np.sin(np.pi*p)**2)*(.86+.14*np.sin(t*31+i))
    put("vol%d" % i,wind*rise*fade(t/.26)*fade((.92-t)/.29),.39)

    t = time(.665)
    # Trois échelles de temps pour le claquement, le rebond de membrane
    # et le petit tintement qui indique que la possession est acquise.
    contact = (.48*band(t,2100,8260)+.63*band(t,610,2240))*env(t,.0009,.019)
    rebound = (.62*band(t,136,531)+.09*band(t,1311,5800))*env(t,.005,.049)
    drum = 1.39*stretch(t,81*transpose,162,.019)*env(t,.0016,.074)
    drum += .59*stretch(t,178*transpose,99,.012)*env(t,.011,.085)
    crystal = .21*chime(t,602*transpose,.109,.024)+.15*chime(t,904*transpose,.106,.045)
    crystal += .059*band(t,5320,9930)*env(t,.032,.107)
    put("prise%d" % i,contact+rebound+drum+crystal,.91)


# Les deux variantes possèdent une signature indépendante.
for i, transpose in enumerate([1.,1.029,.976]):
    t=time(1.09)
    p=fade(t/.972)
    window=.75*fade(t/.192)*fade((1.02-t)/.119)
    tooth=(t*4.22 + t*t*6.37)%1.
    teeth=np.exp(-tooth*17)*(.41*band(t,1810,3728)+.39*band(t,411,800))
    shaft=(osc((61.+44.*p)*transpose)+.29*osc((132.+86.*p)*transpose))
    put("kcharge%d"%i,(shaft*.53+teeth+.16*band(t,115,213))*window,.48)
    tone=.24*osc((212.+127.*p)*transpose)+.15*osc((319.+191.*p)*transpose)
    arc=.15*band(t,3450,5600)*(.62+.37*np.sin(t*82+i))+.15*band(t,490,1282)
    put("pcharge%d"%i,(tone+arc)*window,.365)
    t=time(.437)
    latch=.66*stretch(t,98,307,.018)*env(t,.0015,.067)+.21*band(t,1350,6351)*env(t,.001,.031)
    put("kverrou%d"%i,latch+.72*chime(t,384*transpose,.088,.058),.57)
    put("pverrou%d"%i,.31*chime(t,1050*transpose,.086)+.28*chime(t,1394*transpose,.087,.048)+.18*band(t,3000,4610)*env(t,.001,.042),.38)
    t=time(.512)
    hammer=.71*stretch(t,61,195,.044)*env(t,.002,.147)
    hammer+=.47*band(t,130,482)*env(t,.002,.066)+.25*band(t,1671,3991)*env(t,.001,.02)
    put("kdepart%d"%i,hammer,.849)
    snap=.47*stretch(t,205,1017,.031)*env(t,.001,.041)+.42*band(t,839,2110)*env(t,.001,.043)
    snap+=.78*stretch(t,94,188,.018)*env(t,.002,.057)
    put("pdepart%d"%i,snap,.639)
    t=time(.918)
    p=fade(t/.87)
    amp=fade(t/.24)*fade((.92-t)/.31)
    whoosh=band(t,91,254)*.45+.16*band(t,387,719)+.48*osc(153-64*p)
    put("kvol%d"%i,whoosh*amp*(.67+.27*np.sin(t*41)),.435)
    arc=band(t,831,1841)*.26+.126*band(t,2240,4160)+.38*osc((451.-209*p)*transpose)
    put("pvol%d"%i,arc*amp*(.76+.18*np.sin(t*22)),.361)
    t=time(.702)
    plate=.71*band(t,185,541)*env(t,.002,.053)+.73*band(t,1610,2450)*env(t,.001,.027)
    plate+=1.38*stretch(t,64*transpose,116,.022)*env(t,.0016,.132)
    plate+=.56*chime(t,346*transpose,.157,.052)+.32*chime(t,223*transpose,.117,.091)
    put("kprise%d"%i,plate,.954)
    short=.71*stretch(t,116*transpose,182,.017)*env(t,.001,.067)
    short+=.32*band(t,1990,4840)*env(t,.0009,.025)+.28*band(t,271,985)*env(t,.001,.046)
    short+=.26*chime(t,838*transpose,.109,.019)+.25*chime(t,1296*transpose,.088,.058)
    put("pprise%d"%i,short,.787)


def mix(file,prefix="",durations=(.87,.42)):
    stereo = np.zeros((round(5.2*RATE),2))
    def add(key, origin, pace, pan):
        source = samples[prefix+key+str(i)]
        pos = np.arange(0,len(source)-1,pace)
        sig = np.interp(pos,np.arange(len(source)),source)
        if isinstance(pan,tuple):
            pan = np.linspace(pan[0],pan[1],sig.size)
        data = np.column_stack((sig*np.sqrt(.5-.5*pan),sig*np.sqrt(.5+.5*pan)))
        left = round(origin*RATE)
        n = min(len(sig),len(stereo)-left)
        stereo[left:left+n] += data[:n]
    for i, (start,throw,duration,pan) in enumerate([(.2,1.4,durations[0],-.48),(2.85,3.82,durations[1],.48)]):
        lock = throw-.238
        add("charge", start, .985/(lock-start), pan)
        add("verrou", lock, 1., pan)
        add("depart", throw, 1., pan)
        add("vol", throw, .87/duration, (pan,-pan))
        add("prise", throw+duration, 1., -pan)
    write(file,stereo)
    print("Master %.1f dBFS" % (20*math.log10(np.max(np.abs(stereo)))))


if len(sys.argv)>1:
    root=Path(sys.argv[1])
    mix(root)
    mix(root.with_name("Kinetic.wav"),"k",(.95,.61))
    mix(root.with_name("Plasma.wav"),"p",(.587,.314))
