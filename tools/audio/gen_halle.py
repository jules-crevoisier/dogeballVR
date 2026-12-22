"""Banque originale. Simulation modale du caoutchouc, frottement, cuivre et premières réflexions."""
from pathlib import Path
import numpy as np
import wave, sys
root=Path(__file__).resolve().parents[2]/'assets/audio'
rate=44100
rng=np.random.default_rng(108)
t=np.arange(int(rate*.84))/rate
def breath(lo,hi):
    f=np.fft.rfftfreq(len(t),1/rate)
    x=np.fft.irfft(np.fft.rfft(rng.normal(size=len(t)))*(1-np.exp(-(f/lo)**4))*np.exp(-(f/hi)**2),n=len(t))
    return x/np.std(x)
def env(decay,start=0,rise=.0008):
    u=np.maximum(t-start,0)
    return (1-np.exp(-u/rise))*np.exp(-u/decay)
def tone(hz,drop=0,tau=.018):
    return np.sin(2*np.pi*(hz*t+drop*tau*(1-np.exp(-t/tau))))
def slap(f,body=.049):
    x=tone(f,f*1.04,.009)*env(body)
    for k,g in [(1.57,.49),(2.14,.28),(3.39,.16),(4.36,.063)]:
        x+=tone(f*k,57*k,.009)*env(body/k**.56)*g
    return x+.72*breath(540,3720)*env(.006)+.23*breath(1700,8800)*env(.003)
def move(delay,length,low,high):
    v=np.clip((t-delay)/length,0,1)
    return (breath(140,low)*(1-v)+breath(450,high)*v)*np.sin(np.pi*v)**2
def bell(f):
    return (tone(f)+.38*tone(f*2.013)+.11*tone(f*3.79))
def delay(x,s):
    j=int(s*rate)
    return np.pad(x,(j,0))[:len(t)]
def export(name,x,dur=.55,level=.76,room=.065):
    for lag,gain in [(.023,1),(.043,.64),(.057,.48),(.087,.38),(.154,.22)]:
        x=x+delay(x,lag)*gain*room
    x=x[:int(dur*rate)]
    x=np.tanh(x*1.5/np.max(np.abs(x)))
    x[-412:]*=np.linspace(1,0,412)
    x=x/np.max(abs(x))*level
    samples[name]=x
    with wave.open(str(root/('h10_'+name+'.wav')),'wb') as w:
        w.setparams((1,2,rate,0,'NONE',''))
        w.writeframes((x*32766).astype('<i2').tobytes())
samples={}
for i in range(3):
    body=slap(149-i*22,.042+.008*i)
    air=move(.003,.149+.033*i,420,2100+i*550)*.44
    pitch=(tone(119,480+180*i,.047)+.34*tone(223,940,.059))*env(.08,.013,.024)
    export('tir'+str(i),body*.91+air+pitch*(.21+i*.23)+(.08*i)*breath(600,1500)*env(.075,.067,.005),.52,.72+.039*i)
export('passe',.66*slap(207,.036)+move(.006,.185,470,2200)*.33+tone(659,-318,.069)*env(.066,.01,.025)*.52,.39)
export('gants',slap(122,.034)+.66*delay(slap(157,.018),.019)+.22*breath(890,5100)*env(.047,.006,.003),.32,.81)
export('retour',slap(178,.021)+bell(659)*.46*env(.071,.006)+bell(987)*.3*env(.073,.064),.51,.76)
export('parade',.85*slap(213)+(.2*bell(932)+.29*bell(1396)+.19*bell(2340))*env(.084)+.4*move(.002,.119,3190,800),.63,.8,.09)
export('contre',slap(168,.033)+.37*bell(880)*env(.103,.015)+.25*bell(1318)*env(.13,.075)+.32*bell(1760)*env(.136,.117),.74)
export('sol',slap(183,.09)+.31*tone(386,108)*env(.073)+.08*breath(430,1200)*env(.087),.562,.7)
export('mousse',.91*slap(109,.045)+.21*breath(104,1350)*env(.047,.011),.392,.73)
export('contact',slap(89,.082)+.68*delay(slap(174,.034),.013)+.35*breath(410,3200)*env(.051),.525,.84)
for i,f in enumerate((440,659,880)):
    export('charge'+str(i+1),.29*slap(251,.02)+bell(f)*env(.061,.009,.006)+.23*tone(f*1.5)*env(.145,.022,.005),.433,.54)
export('vise',.63*bell(783.99)*env(.016)+.35*breath(840,3960)*env(.005),.139,.34,0.)
export('valide',.41*slap(222,.021)+bell(587)*env(.042)+.55*bell(880)*env(.06,.046),.35,.49)
if len(sys.argv)>1:
    demo=np.zeros(rate*7)
    for d,key in [(0,'vise'),(.18,'valide'),(.78,'charge1'),(1.09,'charge2'),(1.37,'tir2'),(1.89,'gants'),(2.46,'passe'),(2.92,'retour'),(3.55,'tir1'),(4.01,'parade'),(4.51,'mousse'),(4.89,'sol'),(5.235,'sol'),(5.86,'tir2'),(6.23,'contre')]:
        k=int(rate*d)
        demo[k:k+len(samples[key])]+=samples[key]
    with wave.open(sys.argv[1],'wb') as w:
        w.setparams((1,2,rate,0,'NONE',''))
        w.writeframes((np.clip(demo,-1.,1.)*31000).astype('<i2').tobytes())

