"""Musique originale du stade. Aucun sample, fichier MIDI ou instrument externe.
Nécessite numpy et FFmpeg (libvorbis). Les queues réverbérées se replient sur le premier temps.
"""
from pathlib import Path
from functools import lru_cache
import argparse
import subprocess
import numpy as np

OUT = Path(__file__).resolve().parents[2] / "assets/audio/musique"
SR = 32000
TAU = np.pi * 2
sin, exp = np.sin, np.exp
# Les quatre arrangements ont des rythmiques et des mélodies différentes.
# On garde les notes communes fa#, mi et do# pour les transitions entre scènes.
TRACKS = [("verriere", 96, 32), ("rebond", 120, 48), ("prise", 128, 48), ("decisive", 160, 32)]
# Basse, puis renversement du clavier.
CHORDS = {
    'F': (30, (57, 61, 64, 68)), 'A': (33, (56, 59, 61, 64)),
    'D': (38, (54, 57, 61, 64)), 'E': (40, (56, 59, 62, 66)),
    'B': (35, (57, 61, 62, 66)), 'C': (37, (52, 56, 59, 64)),
    'G': (32, (54, 59, 61, 64)), 'S': (37, (53, 59, 61, 68))
}
PROG = ["DACEBFGE" "DACFBFES" "BAECDFGE" "DACEBFES",
        "FBEDFBEC" "FADFBCES" "DFEGBAEC" "FBEDFBEC" "DAECBFES" "FADFBGES",
        "FDFEBCDE" "FAEDBCDS" "DDEEFFGE" "FDFEBCDE" "FBEDBCES" "FAEDBCDS",
        "FFDEBFCS" "FFDEBFCS" "DABECFES" "FFDEBCDS"]

def time(seconds):
    return np.arange(round(seconds * SR)) / SR

def noise(t, low, high, seed):
    rng = np.random.default_rng(seed)
    f = np.fft.rfftfreq(len(t), 1 / SR)
    band = (1 - exp(-(f / low)**4)) * exp(-(f / high)**4)
    signal = np.fft.irfft(np.fft.rfft(rng.normal(size=len(t))) * band, n=len(t))
    return signal / (signal.std() + 1e-8)

def env(t, attack, hold, release):
    return (1-exp(-t/attack)) * exp(-np.maximum(0, t-hold)/release)

@lru_cache(maxsize=400)
def voice(kind, note=0, length=0, color=0):
    freq = 440 * 2**((note-69)/12)
    if kind == "kick":
        t=time(.48)
        pitch = (48+color*1.5)*t + 1.65*(1-exp(-t*66)) + .21*(1-exp(-t*710))
        y=np.tanh(1.75*sin(TAU*pitch))*exp(-t*10.2)
        y+=.18*noise(t,1600,6400,68)*exp(-t*510)
    elif kind=="rim":
        t=time(.28)
        y=(sin(TAU*505*t)+.64*sin(TAU*845*t)+.35*sin(TAU*1174*t))*exp(-t*69)
        y+=.28*noise(t,800,5400,342+color)*exp(-t*38)
    elif kind=="clap":
        t=time(.42)
        y=.34*sin(TAU*(182*t+.48*(1-exp(-t*82))))*exp(-t*22)
        n=noise(t,760,8100,45+color)
        for k in (0,.011,.021,.033):
            y+=.24*n*exp(-np.maximum(t-k,0)*(95 if k<.03 else 18))*(t>=k)
        y+=.15*noise(t,250,1650,88)*exp(-t*24)
    elif kind=="hat":
        t=time(.39)
        y=noise(t,5700,13300,115+color)*(exp(-t*155)+.43*exp(-t*(16 if length else 52)))*.41
    elif kind=="slide":
        t=time(2.6)
        y=noise(t,900,7400,241)*np.sin(np.pi*t/2.6)**3
        y*=.27+.11*sin(TAU*(2*t+t*t))
    elif kind=="low":
        t=time(length+.24)
        phase=TAU*(freq*t+.05*(1-exp(-t*75)))
        y=sin(phase+.6*exp(-t*10)*sin(phase))
        y+=.43*sin(phase*2.002)+.22*sin(phase*3)*exp(-t*5)+.09*sin(phase*5)*exp(-t*10)
        y=np.tanh(1.2*y)*env(t,.005,length,.036)
    elif kind=="reed":
        # Staccato de cuivre synthétique. Le filtre se referme sur chaque note.
        t=time(length+.4)
        p=TAU*(freq*t-.095*(1-exp(-t*69)))
        y=np.zeros_like(t)
        for i in range(1,11):
            wave=sin(p*i)+.6*sin(.994*p*i+.37)+.58*sin(1.005*p*i-.41)
            y+=wave*exp(-i*t*1.1)/(i**.94)
        y=np.tanh(y*.82)*env(t,.013,length,.063)
    elif kind=="motor":
        t=time(length+.18)
        p=TAU*freq*t
        # Oscillateurs désaccordés. On entend la basse même sur les haut-parleurs du casque.
        y=sum((sin(i*p*.988)+sin(i*p*1.012))*(.4+.6*exp(-t*i*1.21))/i for i in range(1,13))
        y=np.tanh(1.35*y)*env(t,.004,length,.027)
    elif kind=="keys":
        t=time(length+.9)
        p=TAU*freq*t
        y=sin(p+(1.45+.23*color)*sin(2.001*p)*exp(-t*8))
        y+=.32*sin(p*1.003+.6)+.2*sin(3.006*p)*exp(-t*4)
        y*=env(t,.004,length,.16)*(.28+.72*exp(-t*3))
    elif kind=="pad":
        t=time(length+2)
        p=TAU*freq*t
        y=sin(p+.31*sin(.5*p+.5))+sin(p*1.004-.7)*.67+.26*sin(2.001*p+.2)
        y*=env(t,.18,length,.34)*(.86+.14*sin(TAU*1.1*t))
    elif kind=="lead":
        t=time(length+.62)
        p=TAU*(freq*t+.045*exp(-t*35)+.022*sin(TAU*5*t)*(1-exp(-t*5)))
        y=sin(p+.53*sin(p*2)*exp(-t*6))+.45*sin(p*1.006)+.20*sin(p*2.001)
        y+=.13*sin(3*p)*exp(-t*5)
        y*=env(t,.009,length,.096)*(.34+.66*exp(-t*5))
    else:
        raise ValueError(kind)
    y[-160:]*=np.linspace(1,0,160)
    return y.astype('float32')

def compose(index, ffmpeg):
    title, bpm, bars = TRACKS[index]
    pulse = 60 / bpm
    size = round(bars*4*pulse*SR)
    rng = np.random.default_rng(20260+index)
    drums, instruments, air = [np.zeros((size,2),dtype='float32') for _ in range(3)]
    def place(bus, beat, y, gain, pan=0):
        at=round(beat*pulse*SR)%size
        n=min(len(y),size-at)
        for side, sign in ((0,-1),(1,1)):
            a=gain*np.sqrt(1+pan*sign)
            bus[at:at+n,side]+=a*y[:n]
            if n<len(y):
                bus[:len(y)-n,side]+=a*y[n:]
    def note(kind, pos, num, dur, gain, pan=0, wet=.2):
        y=voice(kind,num,round(dur*pulse,4),index)
        place(instruments,pos,y,gain,pan)
        if wet:
            place(air,pos,y,gain*wet,pan)
    def drum(kind,pos,gain,pan=0,opened=False):
        y=voice(kind,0,int(opened),int(rng.integers(0,4)))
        place(drums,pos,y,gain,pan)
        if kind in ("rim","clap"): place(air,pos,y,gain*.21,pan)
    def groove(sixteenth):
        return sixteenth/4+(.04 if sixteenth%2==1 and index<2 else 0)+rng.uniform(-.009,.009)
    assert bars==len(PROG[index])
    for bar,symbol in enumerate(PROG[index]):
        root,chord=CHORDS[symbol]
        b=4*bar
        block,j=divmod(bar,8)
        drop = block==2 or (index==0 and block==0)
        pickup = j==7 or (j==3 and block%2)
        # Disposition variable du kit, avec ouvertures de charleston, ghost notes et breaks.
        kick=[(0,7,10) if j%2==0 else (0,6,11),
              (0,6,10) if j%2==0 else (0,3,9,14),
              (0,4,8,12), (0,10) if j%2==0 else (0,7,10,15)][index]
        if drop: kick=(0,10) if j>3 else ()
        if pickup and j==7: kick=kick[:2]
        for k in kick:
            drum("kick",b+k/4,.72 if k==0 else .60)
        if not drop or j>=4:
            for k in (4,12):
                drum("rim" if index==0 else "clap",b+k/4+.012,.29 if index==0 else .46)
                if index: drum("rim",b+k/4,.125,-.15)
            for k in range(16):
                if k%4==2:
                    drum("hat",b+groove(k),rng.uniform(.100,.148),.24,k==14 or index==2)
                elif index and k%2 and rng.uniform()<(.68 if index==3 else .34):
                    drum("hat",b+groove(k),rng.uniform(.032,.071),-.33)
            if pickup and index:
                for k,amp in ((11,.093),(14,.186),(15,.212)):
                    drum("clap",b+groove(k),amp,-.2)
        if j==7:
            drum("slide",b+4-1.42/pulse,.15 if index else .075,-.12)
        # Basse syncopée. De petites ruptures libèrent la place du motif suivant.
        pattern = [[(0,5,0),(7,3,0),(12,2,12)], [(0,3,0),(5,2,12),(7,3,0),(11,2,0),(14,1,7)],
                   [(2,2,0),(6,2,0),(10,1,12),(11,1,0),(14,2,0)],
                   [(0,5,0),(6,3,0),(10,3,12),(13,2,7)]][index]
        if drop: pattern=[(0,11,0)]
        for k,d,n in pattern:
            if k>=11 and pickup: continue
            note('low',b+k/4,root+n,d*.21,.245 if n else .34,0,0)
            if index==3 and not drop:
                note("motor",b+k/4,root+n+12,d*.20,.149,0,.085)
        # Des accords suspendus alternent avec les contretemps du clavier électrique.
        if drop or (index==0 or block in (1,3,5)):
            for h,p in enumerate(chord):
                note("pad",b+.012*h,p,3.54,.044 if not drop else .061,(-.7,.58,.29,-.32)[h],.39)
        chops=[(0,1.64),(2.75,.65)] if index==0 else [(0,.46),(1.75,.37),(3.5,.23)]
        if (bar+index)%2: chops=[(.5,.76),(2.5,.45)]
        if drop: chops=[(0,2.4)]
        for step,dur in chops:
            for k,p in enumerate(chord):
                sound="reed" if index>=2 and not drop else "keys"
                note(sound,b+step+.008*k,p,dur,.092 if index==0 else .069,(-.45,.32,-.2,.53)[k],.38)
        if index>=2 and not drop and j in (0,2,4,5,7):
            accents = ((0,1,1.18),(6,2,.56),(9,3,.48),(12,1,.72)) if index==2 else (
                (0,0,.53),(3,1,.4),(6,2,1.08),(12,3,.73))
            for k,h,dur in accents:
                if pickup and k>7: break
                note("reed",b+groove(k),chord[h]+(12 if j in (4,5) else 0),dur,.133,-.04,.45)
        # Motifs en réponse, avec des silences de plusieurs mesures à la fois.
        lines=[[(2,2,.63),(5,3,.44),(10,1,.76)],[(0,1,.26),(3,2,.55),(7,1,.34),(10,0,.68),(14,1,.18)],
               [(2,0,.28),(4,1,.28),(6,2,.48),(12,3,.58)],[(0,3,.44),(3,2,.33),(6,1,.69),(11,2,.42)]]
        if j in (0,1,4,6) and ((block%2 and index<2) or drop):
            for k,h,dur in lines[(index+(j>=4))%4]:
                n=chord[h]+(12 if h<3 else 0)
                if j%2: n=chord[3-h]+(12 if h>2 else 0)
                note("lead",b+groove(k),n,dur,.097 if index!=0 else .073,.16 if j%2 else -.15,.58)
        if block in (1,3,5) and j in (2,3,5,7):
            for k,h in enumerate((0,2,1,3,1,2,0,1)):
                if pickup and k>4: break
                note("keys",b+k*.5,chord[h]+12,.124,.049+.008*(k%2),.48 if k%2 else -.48,.62)
    # Écho croisé calé au tempo et réflexions courtes. Somme circulaire, aucune queue tronquée.
    for beat,gain in ((.75,.48),(1.5,.245),(2.25,.126),(3,.065)):
        instruments+=np.roll(air[:,::-1] if beat in (.75,2.25) else air,round(beat*pulse*SR),axis=0)*gain
    for k in range(24):
        delay=.023+.72*((k+rng.uniform())/24)**1.43
        instruments+=np.roll(air[:,::-1] if k%2 else air,round(delay*SR),axis=0)*(.15*exp(-3.3*delay)*(-1)**k)
    for beat in range(4*bars):
        first=round(beat*pulse*SR)
        count=round(pulse*SR*.78)
        # Compression légère par la grosse caisse, moins de grave dans les pics d'attaque.
        if np.max(drums[first:first+128,0])>.35:
            instruments[first:first+count]*=(1-.48*exp(-np.arange(count)/(SR*.071)))[:,None]
    mix=drums+instruments
    mix-=mix.mean(axis=0)
    mix=np.tanh(mix*(.199/np.sqrt((mix*mix).mean())))*.9
    path = OUT/(title+'.ogg')
    subprocess.run([ffmpeg,'-y','-loglevel','error','-f','f32le','-ar',str(SR),'-ac','2','-i','-',
        '-c:a','libvorbis','-q:a','5','-metadata','title='+title,'-metadata','artist=Dogeball',str(path)],
        input=mix.astype('<f4').tobytes(),check=True)
    print(f"{title} · {bpm} BPM · {size/SR:.2f} s · {20*np.log10(np.sqrt(np.mean(mix**2))):.2f} dB RMS",flush=True)

if __name__=="__main__":
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--ffmpeg',default="ffmpeg")
    args=cli.parse_args()
    OUT.mkdir(parents=True,exist_ok=True)
    for i in range(len(TRACKS)):
        compose(i,args.ffmpeg)
