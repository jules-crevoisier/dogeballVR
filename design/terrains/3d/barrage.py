"""Le Barrage — terrain de sport et centrale du canyon.
blender --background --factory-startup --python barrage.py -- <dossier sortie>
Dimensions en mètres. X suit le terrain. Z monte. Chaque groupe est fusionné par matériau.
"""
import bpy, math, sys, os, random, json
from pathlib import Path
from math import sin, cos, pi, tau
from mathutils import Vector as V, Matrix as M
from contextlib import contextmanager
args = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
dst=Path(args[0]) if args else Path(__file__).parent
dst.mkdir(exist_ok=True,parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
bpy.context.preferences.filepaths.save_version=0
random.seed(928)
rng=random.uniform
Palette={}
def tint(name,hexcolor,k=0,metal=0.1,rough=.63):
    def channel(j):
        c=int(hexcolor[j:j+2],16)/255
        return c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4
    rgba=tuple(channel(j) for j in (0,2,4))+(1,)
    m=bpy.data.materials.new(name)
    m.diffuse_color=rgba;m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=rgba
    p.inputs['Metallic'].default_value=metal
    p.inputs['Roughness'].default_value=rough
    if k:
        p.inputs['Emission Color'].default_value=rgba
        p.inputs['Emission Strength'].default_value=k
    Palette[name]=m
    return name

black=tint('Ombre','111e2c'); ink=tint('Ardoise','223445',0,.28)
rubber=tint('Gomme','32455a');steel=tint('Acier','567589',0,.35)
edge=tint('Galva','99b4be',0,.36)
white=tint('Émail','ffe8bb');paper=tint('Peinture','fffbec',.12)
floor=tint('Piste','405c6a'); lane=tint('Couloir','4d6b77')
gold=tint('Ambre','ffb336');copper=tint('Ocre','c05a29');yellow=tint('Joie','fff47b',.85)
warm=tint('Balise','ffffdf',1.55)
teams=[
    (tint('Mandarine','ff5e20'),tint('Brique','a53327'),tint('Boost mandarine','ff792e',1.15)),
    (tint('Lagon','00bfc4'),tint('Pétrole','006b82'),tint('Boost lagon','46fff2',1.0))]
ice=tint('Signal','9cfdff',.85)
wall=tint('Ciment','c59b7e'); slash=tint('Mur à l’ombre','8e6158'); sunwall=tint('Mur en lumière','f5cb91')
water=tint('Lagune','157c8c',.16,0,.4)
water2=tint('Lac','209dab',.15,0,.42)
water3=tint('Écume','7de0ce',.22,0)
water4=tint('Vague','d7fff1',.32,0)
stone=[tint('Roche '+str(j),hexcolor,0,0,.9) for j,hexcolor in enumerate(['813f40','a74737','bf4f36','d7633d','ef8b52','ffb875','af5144','cf725a'])]
batches={}
zone='Parquet'
T=M.Identity(4)
@contextmanager
def local(x=0,y=0,z=0,a=0,tilt=0):
    global T
    before=T
    T=T@M.Translation((x,y,z))@M.Rotation(a,4,'Z')@M.Rotation(tilt,4,'X')
    yield
    T=before

def mesh(m,v,f):
    verts,faces=batches.setdefault((zone,m),([],[]))
    n=len(verts)
    verts.extend(tuple(T@V(q)) for q in v)
    faces.extend(tuple(n+i for i in p) for p in f)

def extrude(m,pts,z,h):
    n=len(pts)
    if sum(p[0]*q[1]-p[1]*q[0] for p,q in zip(pts,pts[1:]+pts[:1]))<0:
        pts=pts[::-1]
    v=[(x,y,t) for t in (z-h/2,z+h/2) for x,y in pts]
    f=[tuple(reversed(range(n))),tuple(range(n,2*n))]
    f.extend((i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n))
    mesh(m,v,f)
def box(m,x,y,z,w,d,h,b=.0):
    u,v=x-w/2,x+w/2
    l,r=y-d/2,y+d/2
    b=min(w*.475,d*.475,b)
    p=[(u,l),(v,l),(v,r),(u,r)] if not b else [(u+b,l),(v-b,l),(v,l+b),(v,r-b),(v-b,r),(u+b,r),(u,r-b),(u,l+b)]
    extrude(m,p,z,h)

def disc(m,x,y,z,rad,h,n=20):
    extrude(m,[(x+rad*cos(tau*i/n),y+rad*sin(tau*i/n)) for i in range(n)],z,h)
def arc(m,x,y,z,r,w,h,n=32,start=0,end=tau):
    v=[];f=[]
    for i in range(n+1):
        a=start+(end-start)*i/n
        for d,dz in ((r-w,-1),(r,-1),(r,1),(r-w,1)):
            v.append((x+d*cos(a),y+d*sin(a),z+dz*h*.5))
        if i<n:
            j=4*i
            for k in range(4):
                t=(k+1)%4
                f.append((j+k,j+4+k,j+4+t,j+t))
    if end-start<tau-.0001:f.extend([(3,2,1,0),(4*n,4*n+1,4*n+2,4*n+3)])
    mesh(m,v,f)
def pipe(m,p,q,r,n=8):
    a=V(p);b=V(q);w=(b-a).normalized()
    u=w.orthogonal().normalized();v=w.cross(u)
    pts=[c+r*(cos(i*tau/n)*u+sin(i*tau/n)*v) for c in (a,b) for i in range(n)]
    mesh(m,pts,[tuple(reversed(range(n))),tuple(range(n,2*n))]+[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)])
def mark(m,p,q,w,h=.012):
    a,b=V(p),V(q)
    c=(a+b)*.5
    with local(*c, math.atan2(b.y-a.y,b.x-a.x)):
        box(m,0,0,0,(b-a).length,w,h)
def bolt(m,x,y,z,s):
    p=[(-.54,-.055),(.018,-.055),(-.18,-.71),(.56,.143),(.027,.143),(.23,.72)]
    extrude(m,[(x+u*s,y+v*s) for u,v in p],z,.009)
def chevron(m,x,y,z,s,a=0):
    with local(x,y,z,a):
        p=[(-.55,-.33),(0,.03),(.55,-.33),(.55,-.055),(0,.33),(-.55,-.055)]
        extrude(m,[(u*s,v*s) for u,v in p],0,.011)
def digit(k,m,x,y,z,s):
    for i in {'0':'012345','1':'12','2':'01643','3':'01623','4':'5612','5':'05623','6':'056234','7':'012','8':'0123456','9':'012356'}[k]:
        dx,dy,iW,iH=[(0,1,1.14,.28),(.49,.5,.28,.8),(.49,-.5,.28,.8),(0,-1,1.14,.28),(-.49,-.5,.28,.8),(-.49,.5,.28,.8),(0,0,1.14,.26)][int(i)]
        box(m,x+dx*s,y+dy*s,z,iW*s,iH*s,.013,.04*s)
def caution(x,y,z,w,n,mat=gold):
    for i in range(n):
        xx=x+(i-(n-1)*.5)*w/n
        mark(mat,(xx-.034,y-.077,z),(xx+.034,y+.077,z),.083)
def rail(x,y,z,l,a=0,shade=gold):
    with local(x,y,z,a):
        box(ink,0,0,.08,l,.13,.16,.03)
        for k in range(3):
            box(shade if k==1 else steel,(k-1)*(l/2-.055),0,.41,.067,.088,.77,.017)
        box(shade,0,0,.805,l,.09,.078,.025)
        box(edge,0,0,.48,l,.045,.045)
def portal(x,y,z,team,up):
    base,dark,neon=teams[team]
    with local(x,y,z):
        disc(black,0,0,.012,.756,.023,36)
        disc(steel,0,0,.026,.713,.029,36)
        disc(dark,0,0,.042,.67,.018,32)
        arc(neon,0,0,.058,.657,.07,.017)
        disc(ink,0,0,.058,.53,.013,28)
        arc(base,0,0,.067,.488,.018,.012)
        for j in range(6):
            with local(a=j*pi/3):
                box(white,0,.72,.035,.115,.056,.021)
        with local(a=pi/2):
            for d in (-1,1): chevron(warm if up else neon,0,d*.102,.079,.40,0 if up else pi)
        for j in range(8):
            with local(a=j*pi/4+.2):
                k=.106+.066*(j%3);box(neon,0,.622,k/2+.065,.018,.018,k)
        if up:
            for j in [-1,1]:
                box(ink,.61,.49*j,.164,.17,.24,.31,.05)
                box(neon,.61,.49*j,.323,.147,.21,.03,.05)
                with local(.61,.49*j,.164,pi/2,pi/2):
                    chevron(white,0,0,.092,.146)

def hard_cover(x,y,z,team,h=1.1,w=1.28,d=.68,a=0):
    base,dark,neon=teams[team]
    with local(x,y,z,a):
        box(black,0,0,.011,w+.20,d+.18,.018,.135)
        box(ink,0,0,h*.5,w,d,h,.113)
        box(steel,0,0,.13,w+.043,d+.045,.10,.138)
        box(dark,0,0,h*.55,w+.023,d+.026,h*.53,.118)
        box(base,0,0,h*.56,w+.051,d+.044,h*.39,.115)
        box(white,0,0,h-.107,w+.058,d+.05,.107,.116)
        box(rubber,0,0,h-.025,w+.081,d+.073,.096,.112)
        box(steel,0,0,h+.029,w-.12,d-.14,.035,.049)
        for i in (-1,1):
            box(neon,0,i*(d*.5+.028),h*.37,w-.32,.024,.029)
            for j in (-1,1):
                box(ink,j*(w*.5-.19),i*(d*.5+.038),h*.55,.08,.041,.65*h,.016)
            with local(0,i*(d*.5+.031),h*.58,pi*(i+1)/2,pi/2):
                bolt(white,0,0,.003,.22)


# Piste articulée. Les paliers centraux sont réels et dégagent la croix au sol.
box(black,0,0,-.685,15.5,8.52,1.08,.46)
box(steel,0,0,-.355,15.66,8.61,.12,.43)
box(ink,0,0,-.142,15.66,8.60,.27,.39)
box(floor,0,0,-.072,15,8,.144,.17)
for s in [-1,1]:
    team=(s+1)//2
    base,dark,neon=teams[team]
    with local(a=pi if s<0 else 0):
        box(lane,3.8,0,.002,6.98,7.36,.009,.68)
        pts=[(5.45,-3.65),(6.9,-3.65),(7.22,-3.33),(7.22,3.33),(6.9,3.65),(5.45,3.65),(5.45,1.28),(6.38,.35),(6.38,-.35),(5.45,-1.28)]
        extrude(dark,pts,.009,.009)
        for z in [-1,1]:
            box(white,3.47,3.61*z,.016,6.93,.047,.009)
            box(base,3.45,z*3.48,.014,6.82,.129,.009)
            box(dark,3.91,z*3.12,.011,4.52,.46,.008,.18)
            for i in range(3):chevron(white,3.89+i*.31,z*3.12,.021,.235,pi/2)
            for i in range(8):
                box(edge,1.57+i*.49,z*2.75,.012,.03,.13,.01)
            mark(white,(6.93,z*3.61,.016),(7.15,z*3.39,.016),.05)
            box(white,5.47,z*2.45,.017,.05,2.32,.009)
            mark(white,(5.47,z*1.29,.016),(6.35,z*.39,.016),.05)
            arc(base,4.32,z*1.08,.021,1.38,.038,.007,18,-1.26,1.28)
        box(white,7.15,0,.015,.05,6.8,.009)
        box(white,6.35,0,.015,.05,.79,.009)
        with local(6.76,0,.025,pi/2):
            bolt(paper,0,0,0,.56)
        for j in range(12):
            y=(j-5.5)*.622
            box(ink,7.563,y,.164,.25,.58,.35,.056)
            box(base,7.57,y,.352,.22,.59,.056,.055)
            box(white,7.425,y,.181,.036,.47,.10)
        for j in [-1,1]:
            rail(7.668,j*2.07,.38,3.04,pi/2,base)
            for k in range(6):
                x=(k+.5)*1.21
                box(ink,x,4.085*j,.083,1.166,.218,.173,.046)
                box(base if k%2==0 else rubber,x,4.085*j,.18,1.167,.227,.072,.036)
                box(neon,x,4.205*j,.102,.592,.023,.04)
                box(dark,x,4.268*j,-.74,1.11,.24,.68,.09)
                box(steel,x,4.385*j,-.8,.975,.06,.36)
            rail(5.76,j*4.17,.23,2.79,0,base)
        for h in range(6):
            pos=(h+.5)*1.22
            box(ink,7.758,pos-3.66,-.91,.37,1.17,1.35,.13)
            box(dark,7.941,pos-3.66,-.73,.11,1.04,.49)
        for j in range(2):
            pipe(steel,(5.61+1.23*j,-2.36,-7.2),(5.61+1.23*j,-2.36,-1),.47)
        for zz,rad in [(-1.54,.21),(-2.01,.17)]:
            pipe(steel if zz<-1.8 else dark,(7.01,4.21,zz),(-.12,4.21,zz),rad,12)
            for i in range(5):pipe(black,(i*1.47,4.21,zz),(i*1.47+.112,4.21,zz),rad+.04,12)
        # Orbitale d'accès au sol. La sortie est en retrait du nez de la passerelle.
        portal(4.53,1.30,0,team,True)
        hard_cover(3.71,-1.62,0,team,1.09,1.57,.72,-.25)
        hard_cover(5.11,-.44,0,team,1.57,.84,.57,.30)
        for j in [-1,1]:
            disc(dark,6.1,j*2.1,.023,.48,.015)
            arc(white,6.1,j*2.1,.036,.456,.034,.017)
            chevron(paper,6.1,j*2.1,.042,.41,pi/2)
        box(steel,3.245,.02,.017,.04,1.53,.014)
        # Abri porteur de la turbine centrale.
        for j in [-1,1]:
            xx=1.69
            yy=j*1.16
            xsize=.63 if j==1 else 1.15
            with local(xx,yy):
                box(rubber,0,0,.015,xsize+.49,.94,.024,.15)
                box(black,0,0,.132,xsize+.18,.602,.29,.098)
                box(steel,0,0,1.375,xsize,.437,2.42,.09)
                box(dark,0,0,1.28,xsize+.039,.461,1.87,.09)
                box(base,0,0,1.42,xsize+.046,.482,1.56,.072)
                box(white,0,0,2.213,xsize+.073,.498,.13,.05)
                box(ink,0,0,2.375,xsize+.18,.61,.254,.07)
                for side in (-1,1):
                    box(ink,side*xsize*.32,0,1.324,.063,.527,1.91,.018)
                    box(neon,side*xsize*.32,0,1.955,.026,.55,.50,.009)
                with local(0,j*.252,1.47,pi*(1+j)/2,pi/2):
                    digit(str(team+1),paper,0,0,0,.253)
        for j in [-1,1]:
            mark(white,(.24,j*.934,.019),(2.21,j*.934,.019),.044)
        arc(white,0,0,.016,1.393,.031,.011,16,pi/2,pi*1.5)
        for j in range(12):box(white,.0,j*.287+.19,.013,.043,.192,.011)

zone='Belvédère'
box(black,0,0,2.542,6.04,3.16,.272,.463)
box(steel,0,0,2.671,6.2,3.22,.119,.45)
box(white,0,0,2.717,6.25,3.24,.083,.46)
box(ink,0,0,2.788,6.27,3.26,.092,.464)
box(lane,0,0,2.815,6.18,3.18,.07,.456)
for j in (-1,1):
    for k in range(2):
        box(ink,1.63*j,(k-.5)*1.17,2.384,2.38,.174,.071,.04)
        box(warm,1.63*j,(k-.5)*1.17,2.342,2.24,.052,.026,.014)
    with local(a=pi if j<0 else 0):
        t=(j+1)//2
        base,dark,neon=teams[t]
        portal(2.084,0,2.85,t,False)
        arc(base,2.084,0,2.86,.94,.09,.009)
        box(white,2.988,0,2.862,.035,1.68,.016)
        rail(3.04,0,2.848,1.51,pi*.5,base)
        hard_cover(.744,-1.092,2.85,t,.748,1.34,.545)
        for i in (-1,1):
            box(base,1.22,i*1.517,2.86,2.48,.084,.013)
            box(white,1.24,i*1.414,2.862,2.47,.038,.011)
            box(neon,1.493,i*1.59,2.46,2.04,.074,.049)
            box(dark,1.29,i*1.637,2.789,2.57,.04,.071)
        caution(2.204,-1.201,2.87,.958,6,white)
        box(edge,1.275,0,2.86,.027,1.112,.01)
arc(white,0,0,2.862,.70,.034,.013);disc(ink,0,0,2.86,.58,.017)
bolt(gold,0,0,2.88,.635)
for j in (-1,1):
    for k in range(9):box(white,0,j*(.77+k*.082),2.869,.028,.041,.013)
    with local(0,1.65*j,2.524,pi*(1+j)/2,pi/2):
        box(ink,0,0,0,1.121,.335,.06,.067)
        bolt(gold,0,0,.046,.183)
        for d in (-1,1):box(white,.29*d,0,.033,.234,.051,.022)


zone='Centrale'
def turbine(x,y,z,r,team):
    global zone
    body,dark,neon=teams[team]
    with local(x,y,z,0,pi/2):
        disc(ink,0,0,.0,r*1.12,.53,36)
        disc(black,0,0,.32,r*.95,.152,36)
        arc(steel,0,0,.32,r*1.086,.16*r,.4,36)
        arc(white,0,0,.515,r*1.045,.074*r,.098,36)
        arc(neon,0,0,.48,r*.902,.033*r,.073,36)
        for k in range(12):
            with local(a=k*tau/12):
                p=[(-.09,.22),(.094,.22),(.238,.68),(.18,.843),(-.009,.855),(-.128,.54)]
                zone="Rotor"+str(team)
                extrude(steel,[(xx*r,yy*r)for xx,yy in p],.468,.095)
                mark(edge,(-.072*r,.28*r,.532),(-.01*r,.819*r,.532),.051*r)
                zone="Centrale"
                disc(ink,0,r*.999,.579,.043*r,.064,6)
        disc(ink,0,0,.54,r*.351,.16,18)
        disc(body,0,0,.65,r*.27,.131,18)
        disc(black,0,0,.74,r*.184,.09,18)
        bolt(gold,0,0,.798,.21*r)
        for j in range(4):arc(body,0,0,.591,r*1.121,.072*r,.15,9,j*pi/2+.088,(j+1)*pi/2-.095)

def falls(x,y,z,w):
    global zone
    # L'eau suit la couronne bombée de la vanne puis tombe dans le lac.
    def stream(x,w,mat,s,e,dx=.0):
        points=[]
        intervals=[
            (.32,.066),(.0,.0),(-.42,-.104),(-.811,-.426),(-1.058,-1.13),(-1.225,-2.1),
            (-1.456,(z+6)*-.76),(-1.56,-z-6.46)]
        for y1, dz in intervals[s:e]:
            points.extend([(x+t*w*.5,y+y1-dx,z+dz) for t in [-1,1]])
        # Le plan pointe vers -Y.
        mesh(mat,points,[(i,i+2,i+3,i+1) for i in range(0,len(points)-2,2)])
    stream(x,w,water2,0,None)
    for k in range(29):
        dx=(k-14)*w/30
        col=random.choice([water3,water,water3,water4])
        stream(x+dx,rng(.015,.044)*w,col,random.choice([0,2,4,0]),random.choice([5,6,8,8]),.044+rng(0,.01))
    for k in range(14):
        px=x+rng(-.53,.53)*w
        disc(random.choice([water3,water4]),px,y-1.6+rng(-.51,.51),-6.27+rng(0,.36),rng(.28,.92),rng(.2,.8),8)
    zone='Jets'
    for k in range(28):
        xx=x+rng(-.49,.49)*w
        dz=rng(-4.9,z-2.)
        yy=y-1.28-.315*(z-dz)/(z+5)-rng(.0,.22)
        box(water4,xx,yy,dz,rng(.025,.066),.024,rng(.12,.95))

    zone='Centrale'

box(slash,0,14.4,-1.33,34.3,3.98,12.82)
for n in range(-4,5):
    x=n*3.59
    box(wall,x,12.08,-1.14,3.49,.97,12.35,.14)
    box(steel,x,11.44,4.76,3.55,.56,.47,.12)
    box(sunwall,x,11.39,5.08,3.61,.71,.212)
box(ink,0,11.65,5.304,32.2,1.08,.24)
for k in range(-8,9):rail(k*1.96,11.22,5.384,1.921)
for k in [-12.66,-3.9,3.9,12.66]:
    box(ink,k,11.15,-1.215,4.1,.94,11.699,.14)
    box(steel,k,10.48,4.435,4.11,.63,.604)
    falls(k,10.34,4.661,3.88)
    for f in (-1,1):
        xl=k+2.118*f
        box(sunwall,xl,10.683,-.7,.67,1.601,12.22,.11)
        box(slash,xl,9.878,-.81,.582,.22,10.31,.048)
        box(wall,xl,9.73,-.84,.388,.16,10.102,.024)
        box(ink,xl,9.78,4.585,.631,.269,.902,.045)
        box(yellow,xl,9.58,4.591,.178,.15,.658,.04)
        box(copper,xl,10.514,5.344,.964,2.01,.36,.065)
box(wall,0,10.72,-.216,3.21,2.14,13.43,.31)
box(ink,0,9.678,2.076,2.736,.35,7.011,.123)
box(steel,0,9.5,2.13,2.431,.124,6.65,.184)
with local(0,9.418,3.543,0,pi/2):
    box(ink,0,0,0,2.188,3.337,.257,.16)
    digit('0',white,-.486,.474,.145,.602)
    digit('7',white,.486,.474,.145,.602)
    bolt(yellow,0,-.872,.152,.885)
    for i in [-1,1]:
        box(gold,.801*i,-.731,.156,.072,.919,.024)
for z in [0,-.251,-.502,-.753,-1.004]:
    box(black,0,9.28,z+.998,2.07,.2,.205,.05)
box(steel,0,10.6,6.574,3.67,2.46,.36,.17)
box(ink,0,10.66,6.98,3.319,2.08,.79,.162)
for k in range(5):box(ice,(k-2)*.572,9.55,7.015,.519,.111,.434)
box(copper,0,10.59,7.515,3.772,2.622,.348,.18)
for sign in [-1,1]:
    team=(sign+1)//2
    x=sign*8.224
    box(wall,x,10.431,-.627,3.821,2.381,12.2,.271)
    box(steel,x,9.313,-.321,3.657,.766,11.26,.11)
    box(ink,x,8.904,-.421,3.39,.327,10.83,.08)
    box(sunwall,x,10.431,5.59,4.33,3.22,.45,.078)
    turbine(x,8.89,2.26,1.944,team)
    for pp in [-1,1]:
        j=x+.899*pp
        pipe(rubber,(j,8.672,-6.15),(j,8.672,.71),.698,14)
        for k in range(5):disc(copper,j,8.672,-k*1.26,.765,.243,16)
    box(ink,x,10,6.162,3.07,1.72,.918,.12)
    box(white,x,10,6.659,3.54,2.02,.244,.09)
    for k in range(4):box(yellow,x+(k-1.5)*.65,9.085,6.22,.58,.162,.443)
    for side in (-1,1):
        # Conduites latérales, sous le bord jouable.
        xx=side*1.12+sign*10.8
        pipe(copper,(xx,10.38,-1.86),(xx,-7.2,-1.86),.85,18)
        for i in range(8):
            pipe(ink,(xx,8-i*2,-1.86),(xx,7.8-i*2,-1.86),.934,16)
        pipe(steel,(xx,10.38,-1.02),(xx,-7.2,-1.02),.135)
        # Échappement à double coude et puits de reprise.
        elbow=[]
        for k in range(13):
            ang=k*pi/24
            for i in range(18):
                beta=i*tau/18
                R=1.42+.85*cos(beta)
                elbow.append((xx+.85*sin(beta),-7.2-R*sin(ang),-3.28+R*cos(ang)))
        mesh(copper,elbow,[(j+i,j+18+i,j+18+(i+1)%18,j+(i+1)%18)
                           for i in range(18) for j in range(0,12*18,18)])
        pipe(ink,(xx,-7.20,-1.86),(xx,-7.42,-1.884),.951,16)
        pipe(copper,(xx,-8.62,-3.18),(xx,-8.62,-7.29),.85,16)
        for k in range(3):disc(steel if k==1 else ink,xx,-8.62,-3.35-1.31*k,.97,.261,16)
    for k in range(3):
        y=5.94-5.31*k
        box(steel,sign*10.8,y,-2.841,4.52,.62,.432,.06)
        box(slash,sign*10.8,y,-5.37,2.44,1.08,4.782,.185)

# Treuils, signaux et guirlandes extérieures.
zone='Treuils'
def signal(x,y,z,h,team):
    body,dark,neon=teams[team]
    disc(black,x,y,z+.356,.442,.73,8)
    disc(ink,x,y,(-7+z)/2,.546,z+7,10)
    disc(steel,x,y,z+h*.5,.135,h,10)
    for j in range(6):disc(body,x,y,z+h*j/6,.165,.25,10)
    z+=h
    box(black,x,y,z,1.434,.491,1.026,.105)
    box(body,x,y,z+.553,1.515,.615,.101,.07)
    for j in range(6):
        with local(x+.442*(j%3-1),y-.26,z+.218*(2*(j//3)-1),0,pi/2):
            disc(steel,0,0,0,.194,.13,10);disc(warm,0,0,.083,.15,.092,10)
    disc(steel,x,y,z+.875,.031,.61,6)
    box(gold,x+.329,y,z+1.031,.662,.027,.311)
for s in [-1,1]:
    signal(s*11.31,5.4,-3.98,10.87,(s+1)//2)
    signal(s*10.6,-6.8,-4.97,7.38,(s+1)//2)

def garland(p,q,sag,N,flags):
    p,q=V(p),V(q)
    def loc(t):
        return p.lerp(q,t)+V((0,0,-sag*4*t*(1-t)))
    for i in range(N):
        a,b=loc(i/N),loc((i+1)/N)
        pipe(black,a,b,.023,5)
        if flags:
            c=a.lerp(b,.592)+V((.129,-.115,-rng(.313,.631)))
            mesh(random.choice([gold,white,teams[0][0],teams[1][0]]),[a.lerp(b,.154),a.lerp(b,.846),c],[(0,1,2),(2,1,0)])
            disc(warm,*a,.047,.124,6)
for s in [-1,1]:
    garland((s*11.32,5.4,6.51),(s*10.61,-6.77,2.405),1.12,23,True)
    garland((s*11.32,5.4,6.73),(s*10.61,-6.77,2.625),.95,17,False)
    garland((s*11.32,5.4,6.98),(0,10.31,7.56),1.14,25,True)

def crane(x,y,z,a):
    with local(x,y,z,a):
        for j in [-1,1]:
            for k in [-1,1]:
                pipe(copper,(j*.492,k*.492,0),(j*.374,k*.374,4.731),.091)
        for j in range(6):
            zz=j*.77
            box(copper,0,0,zz,.925,.925,.091)
            for k in [-1,1]:pipe(gold,(-.391,k*.45,zz),(.391,k*.45,zz+.77),.036,5)
        box(ink,0,0,4.883,1.306,1.355,.623,.081)
        box(edge,.69,0,5.274,1.238,1.173,.983,.151)
        box(ink,.778,0,5.375,1.034,1.202,.531,.063)
        for k in [-1,1]:
            pipe(ink,(0,k*.375,5.1),(0,k*.375,7.02),.084)
            pipe(rubber,(0,k*.375,7.02),(6.37,k*.375,6.438),.037)
            pipe(rubber,(0,k*.375,7.02),(-2.51,k*.375,6.438),.051)
            for j in range(11):
                x1=-2.468+j*.865
                pipe(gold,(x1,k*.42,5.832),(x1+.868,k*.42,6.498),.055,6)
                pipe(copper,(x1,k*.42,6.498),(x1+.868,k*.42,5.832),.055,6)
        box(gold,2.243,0,5.817,9.74,.972,.139)
        box(gold,2.243,0,6.481,9.74,.972,.139)
        box(rubber,-2.114,0,5.401,1.063,1.334,1.102,.063)
        for i in range(2):pipe(black,(5.014+i*.76,0,5.77),(5.014+i*.76,0,1.535),.032,5)
        box(ink,5.43,0,1.33,2.29,1.12,1.117,.106)
        box(teams[0][0],5.43,0,1.347,2.314,1.178,.886,.098)
        for i in range(9):box(copper,4.49+i*.228,0,1.387,.046,1.216,.681)
crane(14.8,11,5.365,-2.771)


zone='Canyon'
box(water,0,0,-6.745,126,126,.55)
for i in range(510):
    x=rng(-29,29); y=rng(-28,18)
    L=rng(.3,4)
    d=L*rng(.019,.22)
    box(random.choice([water2,water2,water2,water3]),x,y,-6.45+rng(0,.044),L,d,.012,d*.4)
def mesa(x,y,h,rx,ry,far=False):
    n=random.randrange(7,11)
    az=[tau*(j+rng(-.27,.27))/n for j in range(n)]
    r=[rng(.8,1.14) for j in az]
    points=[]
    for i,(z,radius,color) in enumerate([(-7.,1.26,0),(-2.,1.,0),(.14,.96,1),(.4,.96,2),(.47,.905,4),(.77,.88,2),(.90,.832,3),(.928,.86,2),(.975,.85,4),(1,.78,5)]):
        if 0<z<=1:z=-2+(h+2)*z
        ring=[]
        for j,t in enumerate(az):
            rr=r[j]*radius*rng(.952,1.059)
            ring.append((x+rx*rr*cos(t),y+ry*rr*sin(t),z+(h+6)*rng(-.014,.014)))
        if points:
            mesh(stone[(7 if color>=4 else 6) if far else color],points+ring,
                 [(j,(j+1)%n,n+(j+1)%n,n+j) for j in range(n)])
        points=ring
    mesh(stone[7 if far else 5],points,[tuple(range(n))])

for i in range(41):
    a=tau*i/41
    dist=rng(34,41)
    h=rng(9,24)
    mesa(dist*cos(a),dist*sin(a),h,rng(3.,7.8),rng(3.,8.),True)
for i in range(28):
    a=tau*i/28
    dist=rng(21,27)
    x=dist*cos(a);y=dist*sin(a)
    h=rng(2.,11.) if i%4 else rng(12.,17.)
    mesa(x,y,h,5.75,4.52)
    if i%4==0:
        pipe(ink,(x,y,h-.75),(x,y,h+4.41),.12)
        for k in range(2):
            box(ink,x,y,h+3.41+k*.55,3.8,.14,.12)
        disc(teams[0][2],x,y,h+4.56,.141,.184,8)
    for k in range(3):
        m=rng(.69,.85)
        if abs(x*m)>14 or y*m<-9:
            mesa(x*m+rng(-.72,.72),y*m+rng(-.72,.72),rng(-.6,.72*h),rng(.85,2.52),rng(.95,2.267))

contract={
   "views":[{"label":"Vue générale","eye":[-11,-15,13],"target":[0,0,1.024],"fov":42},
            {"label":"Quai orange","eye":[-6.12,-2.14,1.65],"target":[1,.18,1.95],"fov":65},
            {"label":"Sous la turbine","eye":[-1.26,-.26,1.65],"target":[5.8,0,1.27],"fov":73},
            {"label":"Belvédère","eye":[-2.084,0,4.50],"target":[3.9,1.46,2.22],"fov":67},
            {"label":"Les vannes","eye":[4.64,-3.61,1.65],"target":[6.49,8.52,3.41],"fov":69},
            {"label":"Le grand lob","eye":[0,-13,4.82],"target":[0,0,2.36],"fov":46}],
   "portals":[{"label":"Accès orange","a":[-4.53,-1.30,0],"b":[-2.084,0,2.85]},
              {"label":"Accès turquoise","a":[4.53,1.30,0],"b":[2.084,0,2.85]}],
   "levels":[0,2.85],
   "shot":[[-6.1,-2.1,1.62],[-4.2,-1.38,4.13],[-2.1,-.7,5.51],[0,0,6.12],[2.1,.7,5.51],[4.2,1.38,4.13],[6.1,2.1,1.42]]
}
(dst/'barrage.json').write_text(json.dumps(contract,ensure_ascii=False,indent=2),encoding='utf-8')
tris=0
for (chunk,key),(vertices,faces) in batches.items():
    label=chunk+' / '+key
    data=bpy.data.meshes.new(label)
    data.from_pydata(vertices,[],faces)
    data.materials.append(Palette[key]);data.update()
    ob=bpy.data.objects.new(label,data)
    sc.collection.objects.link(ob)
    tris+=sum(len(f)-2 for f in faces)
print('BARRAGE',len(batches),'meshes',tris,'triangles')
bpy.ops.export_scene.gltf(filepath=str(dst/'barrage.glb'), export_format='GLB', export_yup=True,export_animations=False, export_texcoords=False,export_cameras=False,export_lights=False)
sc.world=bpy.data.worlds.new('Ciel')
sc.world.color=(.55,.65,.82)
bpy.ops.object.light_add(type='SUN',location=(-6,-4,12))
sun=bpy.context.object
sun.rotation_euler=V((6,4,-12)).to_track_quat('-Z','Y').to_euler()
sun.data.energy=2.55
sun.data.angle=.045
sun.data.color=(1,.821,.608)
cams=[]
for v in contract["views"]:
    cam=bpy.data.cameras.new(v['label'])
    cam.lens=36/(2*math.tan(v['fov']*pi/360)*16/9)
    ob=bpy.data.objects.new(cam.name,cam)
    sc.collection.objects.link(ob)
    ob.location=v['eye']
    ob.rotation_euler=(V(v['target'])-V(v['eye'])).to_track_quat('-Z','Y').to_euler()
    cams.append(ob)
sc.camera=cams[0]
sc.render.engine='CYCLES'
sc.cycles.samples=16;sc.cycles.use_denoising=True
sc.render.resolution_x=1920;sc.render.resolution_y=1080;sc.render.resolution_percentage=100
sc.view_settings.view_transform='Standard'
bpy.ops.wm.save_as_mainfile(filepath=str(dst/'barrage.blend'),compress=True)
if len(args)>1:
    sc.cycles.samples=3;sc.cycles.use_denoising=True
    sc.cycles.max_bounces=2;sc.render.resolution_percentage=50
    for i in [0,4]:
        sc.camera=cams[i]
        sc.render.filepath=str(Path(args[1])/f'hero{i}.png')
        bpy.ops.render.render(write_still=True)
