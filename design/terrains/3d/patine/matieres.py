"""Matières périodiques de la visite, synthétisées en valeurs linéaires.

Python 3 + numpy et Pillow. Lancer python matieres.py [répertoire].
Importer sans conversion de couleur et répéter sur les deux axes.
Les motifs de pierre font quatre mètres de côté, les autres deux.
"""
import math
import os
from pathlib import Path
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

N = 1024
Y, X = np.indices((N, N), dtype='f')
OUT = Path(sys.argv[1]) if len(sys.argv)>1 else (
    Path(os.getenv("LOCALAPPDATA", ".")) / "DogeVRTools/Halle18/Concepts3D/patine/matiere")
TAU = 2*math.pi


def standard(a):
    return (a-a.mean())/max(a.std(), .00001)


def cloud(interval, vertical=None):
    """Bruit bicubique périodique, pas en pixels indépendants en X et Y."""
    nx = max(3,round(N/interval))
    ny = max(3,round(N/(vertical or interval)))
    a = rng.standard_normal((ny, nx), dtype='f')
    if nx==N and ny==N:
        return a
    # Une bordure fantôme de 3 échantillons de tous côtés maintient la
    # continuité de la dérivée, y compris au raccord des 4 angles.
    src = Image.fromarray(np.pad(a,3,'wrap'))
    # Déphaser les octaves pour éviter de superposer les inflexions sur la jointure.
    left=2.6+(nx*.61803398875)%1
    top=2.6+(ny*.41421356)%1
    img = src.resize((N,N), Image.Resampling.BICUBIC, box=(left,top,nx+left,ny+top))
    return standard(np.array(img))


def sample(a,x,y):
    # Coordonnées en pixels, interpolation torique.
    x0=np.floor(x).astype('i')
    y0=np.floor(y).astype('i')
    dx=x-x0.astype('f')
    dy=y-y0.astype('f')
    x0 &= N-1
    y0 &= N-1
    x1=(x0+1)&(N-1)
    y1=(y0+1)&(N-1)
    return (a[y0,x0]*(1-dx)+a[y0,x1]*dx)*(1-dy)+(a[y1,x0]*(1-dx)+a[y1,x1]*dx)*dy


def smooth(a, lo, hi):
    u = np.clip((a-lo)/(hi-lo),0.,1.)
    return u*u*(3-2*u)


def rim(a):
    return np.roll(a,1,1)*.47 + np.roll(a,1,0)*.53-a


class Drawing:
    def __init__(self):
        self.mask=Image.new("L",(N,N))
        self.pen=ImageDraw.Draw(self.mask)

    def put(self,pts,opacity,width=0):
        xs,ys=zip(*pts)
        x0,y0=min(xs)-width,min(ys)-width
        x1,y1=max(xs)+width,max(ys)+width
        for ix in range(math.floor(x0/N),math.floor(x1/N)+1):
            for iy in range(math.floor(y0/N),math.floor(y1/N)+1):
                shifted=[(round(x-ix*N),round(y-iy*N)) for x,y in pts]
                ink=round(255*min(1,max(0,opacity)))
                if width:
                    self.pen.line(shifted,ink,width=width,joint="curve")
                else:
                    self.pen.polygon(shifted,ink)

    def array(self,blur=0):
        if not blur:
            return np.array(self.mask,dtype='f')/255
        pad=math.ceil(blur*4+1)
        img=Image.fromarray(np.pad(np.array(self.mask),pad,'wrap'))
        return np.array(img.filter(ImageFilter.GaussianBlur(blur)),dtype='f')[pad:-pad,pad:-pad]/255


def chips(count,minsize,maxsize):
    """Débris dissymétriques de tailles très variables."""
    drawing=Drawing()
    for _ in range(count):
        x,y=rng.uniform(0,N,2)
        r=minsize+(maxsize-minsize)*rng.random()**3
        axis=rng.uniform(0,TAU)
        scale=rng.uniform(.36,1.)
        n=rng.integers(5,10)
        poly=[]
        for i in range(n):
            angle=TAU*(i+rng.uniform(-.24,.24))/n
            radius=r*rng.uniform(.59,1.21)
            u=math.cos(angle)*radius
            v=math.sin(angle)*radius*scale
            poly.append((x+u*math.cos(axis)-v*math.sin(axis),y+u*math.sin(axis)+v*math.cos(axis)))
        drawing.put(poly,rng.uniform(.36,1))
    return drawing.array(.45)


def hairlines(n,length,roughness,branches=0):
    d=Drawing()
    def line(x,y,a,total,power,split):
        pts=[(x,y)]
        angle=a
        for i in range(total):
            angle+=rng.normal(0,roughness)+(a-angle)*.18
            stride=rng.uniform(2,7)
            x+=stride*math.cos(angle)
            y+=stride*math.sin(angle)
            pts.append((x,y))
            if split and rng.random()<.047:
                line(x,y,angle+rng.choice([-1,1])*rng.uniform(.5,1.45),int(total*rng.uniform(.17,.5)),power*.71,False)
        d.put(pts,power,1)
    for _ in range(n):
        line(*rng.uniform(0,N,2),rng.uniform(0,TAU),round(length*rng.uniform(.27,1)),rng.uniform(.4,1),branches)
    return d.array(.43)


def beton():
    binder=cloud(90)*5.2+cloud(35)*4.5+cloud(14)*4.3+cloud(5)*5.2+cloud(2)*6.8+cloud(1)*7.5
    grain=cloud(2.2)*.75+.43*cloud(1)+.33*cloud(6)
    grit=smooth(grain,1.25,1.98)
    holes=chips(7200,.32,4.6)*(1+.18*cloud(13))
    gravel=chips(3600,.43,3.8)*(.74+.22*cloud(4))
    flake=chips(285,2.1,10.4)*smooth(cloud(4)+.48*cloud(1),-1.42,.15)
    cracks=hairlines(28,38,.51,True)*smooth(cloud(2)+.55*cloud(11),-1.5,.4)
    layer=holes+flake
    return (binder + grit*20 + gravel*23 - layer*58 + rim(layer)*29
            - cracks*70 + rim(cracks)*24 - 17*smooth(-grain,1.52,2.1))


def scuffs(count,wide=False):
    """Traces de pivot par groupes de rainures à rayon partagé."""
    d=Drawing()
    for _ in range(count):
        x,y=rng.uniform(0,N,2)
        a=rng.uniform(0,TAU)
        bend=rng.uniform(-.93,.93) if not wide else rng.normal(0,.035)
        u,v=math.cos(a),math.sin(a)
        length=rng.uniform(34,148 if wide else 105)
        width=rng.uniform(6,23) if not wide else rng.uniform(12,33)
        force=rng.uniform(.51,.91)
        for _ in range(rng.integers(8,27)):
            gap=rng.uniform(-width/2,width/2)
            offset=rng.uniform(-.25,.25)
            phase=rng.uniform(.26,.65)
            pts=[]
            for j in range(18):
                t=offset+phase*(j-8)/9
                dx=t*length
                dy=gap+bend*length*t*t/2+rng.normal(0,.19)
                pts.append((x+dx*u-dy*v,y+dx*v+dy*u))
            d.put(pts,force*rng.uniform(.47,1),int(rng.choice([1,1,1,2,2,3])))
    return .69*d.array(.47)+.31*d.array(2.6)


def enrobe():
    grain=.91*cloud(1.48)+.58*cloud(1)
    pressed=cloud(2.7)*.33+grain
    pores=smooth(-pressed,.75,1.5)
    grit=chips(15500,.25,2.05)
    dust=cloud(18)*3.3+cloud(62)*4.2+cloud(122)*3
    wear=.59+.53*smooth(cloud(4)+cloud(1)*.45,-1,.38)
    sole=scuffs(41)
    chalk=scuffs(13,True)
    return (dust + cloud(1)*5.75 + grain*9 - pores*21 + rim(pores)*9 + grit*24
            + (chalk*46-sole*44)*wear)


def laque():
    backing=cloud(112)*5.2+cloud(34)*4.4+cloud(9)*2.8+cloud(2)*4.3
    brush=cloud(16,1.1)*4.3 + cloud(5,1.2)*3.4
    pits=chips(2900,.33,1.82)+.72*chips(365,.46,4.6)*smooth(cloud(2),-1.4,.32)
    nicks=hairlines(215,11,.064)
    scars=Drawing()
    for _ in range(18):
        x,y=rng.uniform(0,N,2)
        a=rng.uniform(0,TAU)
        u,v=math.cos(a),math.sin(a)
        length=rng.uniform(22,99)
        for _ in range(rng.integers(3,10)):
            shift=rng.normal(0,4)
            offset=rng.normal(0,length*.25)
            bend=rng.normal(0,.04)
            pts=[]
            L=length*rng.uniform(.25,1.15)
            for i in range(12):
                dx=offset+L*i/12
                dy=shift+dx*bend+rng.normal(0,.24)
                pts.append((x+u*dx-v*dy,y+v*dx+u*dy))
            scars.put(pts,rng.uniform(.48,1),int(rng.choice([1,1,1,2])))
    damage=(scars.array(.4)*1.1+.77*nicks)*(.74+.21*cloud(4)+.14*cloud(1))
    return (backing+brush+cloud(1)*4.5 - pits*51+rim(pits)*38
            - damage*61+rim(damage)*44)


def pierre():
    # Pendage des couches sous l'effet de la pression, délitage des joints.
    warp=(cloud(210,172)*16+cloud(104,67)*4+cloud(35,21)*1.36
          +cloud(13,8)*.70+cloud(5,4)*.43+cloud(1)*.17)
    y=Y+warp
    x=X+cloud(85)*17+cloud(22)*3
    sediment=sample(cloud(239,18),x,y)
    bands=sample(cloud(150,4.65),x,y)
    veins=sample(cloud(90,1.71),x,y)
    faces=sample(cloud(170,58),x,y)
    seams=sample(cloud(313,12),x,y)
    # Les joints creusés se perdent en lentilles entre les strates.
    gap=smooth(seams,1.58,2.06)
    splitting=sample(cloud(260,5),x,y)
    edge=smooth(splitting,1.77,2.19)*smooth(faces,-.73,.34)
    pockets=smooth(cloud(12)*.71+cloud(3)*.52+cloud(1)*.23,1.06,2.1)
    patina=cloud(28)*3.5+cloud(11)*3+cloud(4)*3.6+cloud(1.46)*4.2
    return (sediment*7.9+bands*5.7+veins*3.1+faces*9.8+patina
            -gap*38-edge*38+rim(gap+edge)*25-pockets*19
            -hairlines(22,49,.31,True)*36)


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True,parents=True)
    for name,seed,make in [
        ("beton",1073,beton),("enrobe",1221,enrobe),
        ("laque",8932,laque),("pierre",4201,pierre)]:
        rng=np.random.default_rng(seed)
        arr=np.clip(128+standard(make())*22,3,251).round().astype('uint8')
        dest=OUT/(name+'.jpg')
        Image.fromarray(arr).save(dest,quality=95,optimize=True)
        a=np.array(Image.open(dest),dtype='f')
        print(name, dest.stat().st_size, "moyenne", round(float(a.mean()),1),
              "écart-type", round(float(a.std()),1),flush=True)

