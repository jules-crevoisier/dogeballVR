"""Minuit Express — maquette originale pour deux ou quatre joueurs.

Blender 4.3, origine au centre du terrain, Z vers le haut, XY en mètres.
Lancement : blender --background --factory-startup --python minuit.py
Le fichier glTF ne contient que les surfaces, repères et décors.
"""
import bpy
import json
from pathlib import Path
from math import sin,cos,pi,tau,sqrt,exp,radians
import random
from mathutils import Matrix, Vector
from contextlib import contextmanager

OUT=Path.home()/'Documents/Dogeball-Studio/Court/Arenes3D/modeles'
OUT.mkdir(exist_ok=True,parents=True)
random.seed(725)
bpy.ops.wm.read_factory_settings(use_empty=True)
S=bpy.context.scene
S.unit_settings.system='METRIC'
S.unit_settings.length_unit='METERS'
B={}
UNIT=None
PALETTE={}
X=Matrix.Identity(4)
@contextmanager
def local(at=(0,0,0),yaw=0,pitch=0,roll=0):
    global X
    old=X
    X=old@Matrix.Translation(at)@Matrix.Rotation(yaw,4,'Z')@Matrix.Rotation(pitch,4,'X')@Matrix.Rotation(roll,4,'Y')
    try: yield
    finally: X=old
def paint(name,hex,glow=0,metal=0,rough=.63):
    PALETTE[name]=(tuple((int(hex[i:i+2],16)/255)**2.2 for i in [0,2,4]),glow,metal,rough)
    return name

black=paint('Obsidienne','101329',.06,.08)
asph=paint('Asphalte','192343',.12)
dark=paint('Émail nuit','242a53',.095,.12,.43)
dim=paint('Bleu pétrole','313963',.12,.08)
slate=paint('Indigo clair','465581',.14,.085)
trim=paint('Acier bleu','5a76a4',.09,.22)
pearl=paint('Coque','b0d1e6',.08,.12)
pearl2=paint('Coque bleue','739cbe',.1,.14)
pale=paint('Porcelaine','d9e8f4',.13)
rubber=paint('Bandage','090f24',.07)
rich=paint('Prune','713d68',.08)
sea=paint('Acier lagon','176881',.13)
ice=paint('Néon glace','bff5ff',1.25)
yellow=paint('Laiton','e99746',.12,.03)
gold=paint('Néon miel','ffca61',1.37)
white=paint('Néon ivoire','fff9e6',1.5)
mint=paint('Néon menthe','37ffdf',1.45)
lime=paint('Néon ambre','ff8528',1.2)
rose=paint('Néon groseille','ff307e',1.42)
violet=paint('Néon violet','a073ff',1.16)
blue=paint('Néon azur','36c9ff',1.23)
sunset=paint('Vermillon','f16940',.18)
turq=paint('Lagune','0fc1c2',.21)
pink=paint('Framboise','de3867',.18)
steel=paint('Rails','586d9a',.1,.28,.32)
glass=paint('Verre fumé','162346',.12,.18,.26)
floor=paint('Grès bleu','ffffff',.12,.02,.46)
window=paint('Reflet menthe','328386',.37)
brass=paint('Reflet ambre','a96c5a',.28)
aqua=paint('Veilleuse bleue','5186c8',.59)
plum=paint('Veilleuse mauve','9c73e6',.52)
plaster=paint('Béton mauve','53597d',.1,.08)
def put(c,vs,fs,tints=None):
    v,f,t=B.setdefault((UNIT,c),([],[],[]))
    n=len(v)
    v.extend(tuple(X@Vector(p)) for p in vs)
    f.extend(tuple(n+i for i in q) for q in fs)
    if tints:t.extend(tints)
def face(c,*points):
    put(c,points,[tuple(range(len(points)))])
def slab(x,y,z,w,d,h,c,r=0,b=0):
    # Contour à pans coupés avec léger chanfrein supérieur.
    w*=.5;d*=.5;r=min(w*.94,d*.94,r);b=min(b,h*.45,w*.35,d*.35)
    def ring(a,t):
        i=w-a;j=d-a;k=max(.0001,r-.58*a)
        q=[(-i,-j),(i,-j),(i,j),(-i,j)] if not r else [
          (-i+k,-j),(i-k,-j),(i,-j+k),(i,j-k),(i-k,j),(-i+k,j),(-i,j-k),(-i,-j+k)]
        return [(x+u,y+v,z+t) for u,v in q]
    coords=ring(0,-h/2)
    n=len(coords)
    coords+=ring(0,h/2-b)
    if b:coords+=ring(b,h/2)
    sides=[]
    for j in range(0,n*(2 if b else 1),n):
        for i in range(n):
            k=(i+1)%n
            sides.append((j+i,j+k,j+n+k,j+n+i))
    a=len(coords)-n
    put(c,coords,sides+[tuple(reversed(range(n))),tuple(range(a,a+n))])
def strip(a,b,w,c,h=None):
    a=Vector(a);b=Vector(b);u=b-a
    if u.length<.0001:return
    up=Vector((0,0,1)) if abs(u.normalized().z)<.98 else Vector((0,1,0))
    left=u.cross(up).normalized()
    other=u.normalized().cross(left)
    left*=w*.5;other*=(h or w)*.5
    put(c,[p+left*s+other*t for p in (a,b) for s,t in ((-1,-1),(1,-1),(1,1),(-1,1))],
        [(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)])
def ring(x,y,z,r,w,c,n=48,start=0,end=tau,h=0):
    vs=[];fs=[]
    for j in range(n+1):
        a=start+j*(end-start)/n
        for radius in (r-w*.5,r+w*.5):
            vs.append((x+radius*cos(a),y+radius*sin(a),z))
        if h:
            for radius in (r-w*.5,r+w*.5):
                vs.append((x+radius*cos(a),y+radius*sin(a),z-h))
        if j:
            i=(j-1)*(4 if h else 2)
            if h:
                fs.extend([(i,i+1,i+5,i+4),(i+1,i+3,i+7,i+5),(i,i+4,i+6,i+2),(i+2,i+6,i+7,i+3)])
            else:fs.append((i,i+1,i+3,i+2))
    put(c,vs,fs)
def can(x,y,z,r,h,c,n=24):
    vs=[(x+r*cos(tau*j/n),y+r*sin(tau*j/n),z+k*h*.5) for k in (-1,1) for j in range(n)]
    fs=[(j,(j+1)%n,(j+1)%n+n,j+n) for j in range(n)]
    put(c,vs,fs+[tuple(reversed(range(n))),tuple(range(n,n*2))])
def patch(x,y,z,w,d,c):
    face(c,(x-w/2,y-d/2,z),(x+w/2,y-d/2,z),(x+w/2,y+d/2,z),(x-w/2,y+d/2,z))
def panel(x,y,z,w,h,c):
    face(c,(x-w/2,y,z-h/2),(x+w/2,y,z-h/2),(x+w/2,y,z+h/2),(x-w/2,y,z+h/2))
def octagon(x,y,z,w,d,h,c,r=.05):
    with local((x,y,z),pitch=pi/2):
        slab(0,0,0,w,h,d,c,r)
fontpath=Path(__file__).resolve().parents[3]/'assets/fonts/Anton-Regular.ttf'
font=bpy.data.fonts.load(str(fontpath)) if fontpath.exists() else bpy.data.fonts[0]
texts={}
def letters(text,xyz,height,col,turn=0,flat=False,wide=1):
    if text not in texts:
        t=bpy.data.curves.new('Typographie','FONT')
        t.body=text;t.font=font;t.align_x='CENTER';t.align_y='CENTER'
        t.resolution_u=3;t.space_character=1.09
        obj=bpy.data.objects.new('Temp',t)
        S.collection.objects.link(obj)
        bpy.context.view_layer.update()
        mesh=obj.to_mesh()
        if not mesh:raise RuntimeError('police')
        vs=[v.co.copy() for v in mesh.vertices]
        y0=min(v.y for v in vs);y1=max(v.y for v in vs)
        texts[text]=([(v.x/(y1-y0),(v.y-(y1+y0)/2)/(y1-y0)) for v in vs],
          [tuple(f.vertices) for f in mesh.polygons])
        obj.to_mesh_clear()
        bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.curves.remove(t)
    v,fs=texts[text]
    with local(xyz,turn,0 if flat else pi/2):
        put(col,[(x*wide*height,y*height,0) for x,y in v],fs)
def chevron(x,y,z,anglerad,w,c):
    with local((x,y,z),anglerad):
        for s in (-1,1):
            face(c,(-w*.1,0,.001),(w*.125,0,.001),(-w*.15,w*s*.5,.001),(-w*.375,w*s*.5,.001))
def star(x,y,z,r,c):
    for i in range(4):
        a=i*pi/2
        q=[(x+rr*cos(a+angle),y,z+rr*sin(a+angle)) for rr,angle in [(r,0),(r*.34,pi*.25),(r,pi*.5)]]
        face(c,(x,y,z),*q)
def joist(a,b,s,c): strip(a,b,s,c,s*1.12)
Z=3.30
def grid(x,y,z,w,d,pitch,deck=False):
    # Un dégradé local par dalle simule les enseignes et les lumières de bord.
    nx=round(w/pitch);ny=round(d/pitch)
    dx=w/nx;dy=d/ny
    for i in range(nx):
        for j in range(ny):
            cx=x+(i-.5*nx+.5)*dx;cy=y+(j-.5*ny+.5)*dy
            vs=[(cx+sx*(dx*.5-.005),cy+sy*(dy*.5-.005),z) for sx,sy in ((-1,-1),(1,-1),(1,1),(-1,1))]
            vals=[]
            shade=random.uniform(.955,1.05)
            for u,v,zz in vs:
                r=abs(u)
                if deck:
                    rgb=[66+8*cos(v),88+9*cos(u),126+9*cos(v)]
                else:
                    rgb=[48,66,103]
                    shadeunder=.23*exp(-((u/.98)**2))
                    if 1<r<4.8 and u*v>2:shadeunder+=.24*exp(-((abs(v)-2.75)/1.44)**2)
                    rgb=[a*(1-shadeunder) for a in rgb]
                for pos,col in [((-6.,0),(72,12,8)),((6.,0),(-12,63,59)),((-5.45,2.55),(68,22,10)),((5.45,-2.55),(-14,62,69)),((0,4),(34,0,22))]:
                    b=exp(-(((u-pos[0])/(1.22 if pos[1] else 1.65))**2+((v-pos[1])/(1.18 if pos[1] else 3.8))**2))
                    rgb=[val+t*b for val,t in zip(rgb,col)]
                vals.append(tuple((a*shade/255.)**2.2 for a in rgb)+(1.,))
            put(floor,vs,[(0,1,2,3)],vals)
def portal(x,y,z,color,team,index):
    # Disque encastré et rivets, accents orientés vers l'intérieur.
    can(x,y,z+.023,.843,.051,black,44)
    can(x,y,z+.049,.774,.016,steel,48)
    can(x,y,z+.059,.716,.011,dark,48)
    can(x,y,z+.067,.575,.012,team,48)
    can(x,y,z+.074,.475,.011,black,40)
    ring(x,y,z+.079,.659,.084,color,48,h=.018)
    ring(x,y,z+.083,.457,.021,white,48)
    for k in range(10):
        a=k*tau/10
        with local((x,y,z),a):
            patch(.781,0,.058,.081,.099,ice if not k%5 else color)
    for a in (0,pi):
        ring(x,y,z+.112,.844,.027,color,12,a+.52,a+2.56,.075)
    letters(index,(x,y,z+.086),.344,white,flat=True)
    for k in (-1,1):
        chevron(x+k*.32,y,z+.085,pi if k>0 else 0,.24,color)

def screen(x,y,z,w,d,h,lamp,team,high=False):
    with local((x,y,z)):
        slab(0,0,.026,w+.1,d+.1,.12,black,.18)
        slab(0,0,.094,w+.027,d+.027,.09,steel,.14,.012)
        slab(0,0,h*.5,w,d,h,dim if high else slate,.135,.04)
        slab(0,0,h-.065,w+.01,d+.01,.115,black,.12,.02)
        slab(0,0,h-.003,w-.08,d-.08,.075,team,.085,.012)
        for t in (0,pi):
            with local(yaw=t):
                octagon(0,-d*.5,h*.51,w-.25,.048,h*.67,dark)
                panel(0,-d*.5-.026,h*.5,w-.32,h*.67-.08,black)
                panel(0,-d*.5-.031,h*.5,w-.36,h*.67-.112,team)
                strip((-.5*w+.195,-.5*d-.039,h-.185),(.5*w-.195,-.5*d-.039,h-.185),.028,lamp)
                if high:
                    letters('M',(0,-d*.5-.045,h*.53),.53,white)
                    for i in range(3):panel(0,-d*.5-.035,.5+i*.047,w-.48,.02,black)
                else:
                    for i in range(-2,3):
                        sx=i*.19
                        strip((sx-.09,-.5*d-.045,.37),(sx+.07,-.5*d-.045,.62),.068,white)
                slab(w*.5,-.05,h*.5,.02,d*.42,h*.79,black)
                slab(w*.5+.013,-.05,h*.5,.01,.067,h*.64,lamp)

def station():
    slab(0,0,-.52,15.46,8.48,.63,black,.38,.07)
    slab(0,0,-.235,15.32,8.34,.105,violet,.33)
    slab(0,0,-.099,15.25,8.27,.173,dim,.31)
    slab(0,0,-.018,15.09,8.09,.025,black,.18)
    grid(0,0,0,15,8,.50)
    for k in range(-6,7,3):
        slab(k,0,-1.18,1.08,7.88,1.09,dark,.2,.08)
        for s in (-1,1):
            slab(k,s*2.7,-8.32,.8,1.29,14.72,dim,.12)
            slab(k,s*2.7,-2.14,1.05,1.64,.68,black,.12,.04)
            strip((k,s*3.35,-1.32),(k,s*2.74,-3.93),.27,steel)
    ring(0,0,.013,1.25,.057,pearl,48)
    ring(0,0,.015,1.08,.017,slate,48)
    ring(0,0,.013,.59,.056,pearl,36)
    letters('12',(0,0,.013),.57,pearl,flat=True)
    for i in range(-7,8):
        if abs(i)>2: patch(0,i*.505,.009,.038,.29,pearl)
    for i,(lamp,team,halo) in enumerate(((lime,sunset,brass),(mint,turq,window))):
        with local(yaw=i*pi):
            # Une ligne de service, deux bandes demi-zone et deux quais.
            for j in range(7):
                x=-6.93+j*1.043
                for s in (-1,1):
                    patch(x,s*3.83,.009,1.005,.082,team)
                    patch(x,s*3.949,.01,.81,.032,lamp)
            for s in (-1,1):
                patch(-3.89,s*2.04,.011,4.7,.044,halo)
                patch(-2.39,s*2.11,.012,1.72,.026,lamp)
                patch(-4.65,s*.55,.008,2.1,.053,team)
                for k in range(4):patch(-3.54+k*.21,s*.55,.008,.14,.052,team)
            patch(-6.99,0,.009,.049,7.49,team)
            patch(-5.71,0,.009,.035,3.54,team)
            ring(-5.71,0,.013,1.33,.047,team,32,-pi*.5,pi*.5)
            ring(-5.71,0,.018,1.56,.016,pearl,32,-pi*.5,pi*.5)
            for y in (-2.45,0,2.45):
                slab(-7.59,y,.31,.31,2.39,.65,dark,.078,.025)
                slab(-7.58,y,.615,.31,2.38,.078,team,.058,.021)
                slab(-7.414,y,.48,.034,1.95,.053,lamp)
                slab(-7.716,y,.406,.049,1.94,.044,lamp)
                for sign in (-1,1):
                    slab(-7.56,y+sign*1.11,.69,.36,.15,.15,steel,.031)
            for y in (-3.82,3.82):
                slab(-7.49,y,.5,.38,.36,1.11,dim,.04,.025)
                slab(-7.49,y,.96,.39,.39,.087,lamp,.054)
            # Petit muret lisse côté extérieur, jamais au milieu d'un passage.
            for j in range(6):
                x=-6.35+j*2.54
                slab(x,-4.105,.084,2.47,.202,.229,asph,.035)
                slab(x,-4.085,.211,2.42,.09,.037,trim,.02)
                if abs(x)>1:
                    slab(x,-4.111,.22,1.92,.025,.026,lamp if x<0 else violet)
            letters('01' if not i else '02',(-6.45,0,.021),.78,pearl,-pi/2,True)
            portal(-5.45,2.55,0,lamp,team,'01' if not i else '02')
            # Bornes : les deux obstruent le tir du quai, jamais l'axe du bas.
            screen(-2.95,1.15,.016,1.31,.78,1.12,lamp,team)
            screen(-4.17,-1.03,.016,.95,.69,1.92,lamp,team,True)
            for j in range(3):
                chevron(-2.4+j*.27,-.28,.014,0,.39,lamp)
            # Accès visuel depuis chaque départ jusqu'à la dalle du téléporteur.
            for j in range(3):
                chevron(-5.47,.88+j*.25,.015,pi/2,.435,lamp)
            # Quais supérieurs décalés.
            upper(-2.94,-2.74,4.08,2.10,team,lamp)
            portal(-4.0,-2.75,Z,lamp,team,'01' if not i else '02')
            railing((-4.88,-3.722,Z),(-1.07,-3.722,Z),lamp,.78)
            railing((-4.88,-3.684,Z),(-4.88,-1.78,Z),lamp,.78)
            railing((-4.47,-1.74,Z),(-3.15,-1.74,Z),lamp,.85)
            ledge(-2.225,-1.801,1.38,team,lamp)
            # Soutien de l'encorbellement laissant un tunnel libre sous le quai.
            for ax,ay in [(-4.56,-3.386),(-1.31,-3.386)]:
                column(ax,ay,.54,.56,team,lamp)
                joist((ax,ay,1.78),(ax,ay+1.29,Z-.25),.167,steel)
            for j in range(2):
                chevron(-2.85+j*.346,-2.77,Z+.014,0,.57,lamp)
            for k in range(9): patch(-1.225,-3.52+k*.183,Z+.015,.32,.073,yellow)
            # Ombres et garde-corps du pont.
            pillar=-.63
            column(pillar,2.184,.509,.55,team,lamp)
            joist((pillar,2.184,2.12),(pillar,1.14,3.03),.108,trim)
            joist((pillar,2.184,2.12),(pillar,3.39,3.03),.108,trim)
            railing((-.812,2.44,Z),(-.812,3.69,Z),lamp,.78)
            ledge(-.804,.3,1.4,team,lamp,yaw=pi/2)
            railing((-.812,-1.604,Z),(-.812,-.964,Z),lamp,.73)
            railing((-.78,-3.68,Z),(.74,-3.68,Z),lamp,.718)
            # Lignes de bas de pont, visible depuis le couloir.
            slab(-.892,.58,Z-.152,.041,3.83,.039,ice)
            octagon(-.935,.0,Z-.169,.205,.046,.16,lamp,.014)
            for q in range(3):
                patch(0,-1.4-q*.487,Z+.007,.058,.343,pearl)
            ring(0,0,Z+.014,.68,.069,lamp,24,pi/2,1.5*pi)
    upper(0,0,1.8,7.58,pink,violet)
    for s in (-1,1):
        for j in range(-2,3):
            slab(s*.69,j*1.46,2.949,.167,1.337,.081,dim,.041)
            slab(s*.69,j*1.46,2.886,.086,1.216,.026,ice,.027)
        for j in range(6):
            slab(s*(1.344+j*.601),s*2.825,2.941,.108,1.31,.069,dim)
            slab(s*(1.344+j*.601),s*2.825,2.895,.049,1.207,.034,plum)
        for y in (-3.81,3.81):
            for j in range(29):
                patch(s*(.154+j*.241),y*.974,.012,.09,.067,yellow)
    letters('M',(0,0,Z+.019),.61,white,flat=True)
    for y in (-3.36,3.36):patch(0,y,Z+.016,1.4,.039,pale)
def column(x,y,w,d,c,lit):
    slab(x,y,.131,w+.15,d+.15,.25,black,.06)
    slab(x,y,1.59,w,d,2.92,dim,.10)
    slab(x,y,.652,w+.024,d+.024,.93,c,.07)
    slab(x,y,1.186,w+.041,d+.041,.06,lit,.07)
    slab(x,y,2.87,w+.10,d+.10,.317,black,.075)
    for s in (-1,1):
        slab(x+s*(w*.5+.009),y,2.01,.021,.12,1.087,asph)
        slab(x+s*(w*.5+.013),y,2.107,.023,.039,.873,lit)
def upper(x,y,w,d,c,lit):
    slab(x,y,Z-.281,w-.026,d-.026,.117,black,.041)
    slab(x,y,Z-.164,w,d,.19,c,.037)
    slab(x,y,Z-.091,w+.013,d+.013,.055,lit,.028)
    slab(x,y,Z-.036,w,d,.06,black,.031)
    grid(x,y,Z,w-.018,d-.018,.445,True)
    for s in (-1,1):
        patch(x,y+s*(d*.5-.14),Z+.007,w-.113,.087,c)
        patch(x+s*(w*.5-.13),y,Z+.007,.08,d-.135,c)
    for q in range(int(w/.75)):
        patch(x-w/2+.38+q*.75,y-d*.5+.201,Z+.014,.47,.029,pale)
def railing(a,b,c,h):
    a=Vector(a);b=Vector(b);d=(a-b).length
    n=max(1,round(d/.88))
    for j in range(n+1):
        p=a.lerp(b,j/n)
        slab(*tuple(p+Vector((0,0,h*.5))),.066,.066,h,asph)
    for k,w,mat in ((.22,.034,trim),(h-.197,.021,trim),(h-.03,.077,black),(h+.015,.035,c)):
        t=Vector((0,0,k))
        strip(a+t,b+t,w,mat,w*.68)
def ledge(x,y,w,c,lit,yaw=0):
    with local((x,y,Z),yaw):
        slab(0,0,.42,w,.226,.84,black,.056)
        slab(0,0,.423,w-.053,.256,.66,slate,.052)
        slab(0,0,.427,w-.158,.266,.568,c,.045)
        slab(0,0,.836,w+.03,.242,.043,lit,.056)
        for k in range(5):slab(-.4+.2*k,0,.345,.115,.282,.028,pale)

def railrun(z,y):
    with local((0,y,z)):
        slab(0,0,-.347,66,2.52,.40,dark)
        slab(0,0,-.534,66,2.61,.059,trim)
        for k in (-1,1):
            slab(0,k*.73,-.083,66,.128,.17,steel)
            slab(0,k*1.225,-.113,66,.085,.185,black)
            slab(0,k*1.265,-.265,66,.041,.046,violet if k>0 else rose)
            for x1 in range(-28,30,8):
                slab(x1,k*.74,-5.796,.598,.64,10.71,asph)
                joist((x1,k*.74,-2.14),(x1+2.17,k*.74,-.45),.176,dim)
                joist((x1,k*.74,-2.14),(x1-2.17,k*.74,-.45),.176,dim)
        for x1 in range(-44,45):
            slab(x1*.69,0,-.115,.137,2.34,.062,asph)
def car(n,c,lamp):
    # Section de voiture, vitrages en échiquier et bogies.
    w=6.8
    for px in (-2.06,2.06):
        slab(px,0,.263,1.574,1.91,.411,rubber,.113)
        for x in (px-.47,px+.47):
            with local((x,0,.226),pitch=pi/2):
                can(0,0,0,.227,1.99,steel,12)
                can(0,0,0,.126,2.093,black,10)
    slab(0,0,1.382,w,2.251,2.192,pearl,.127,.17)
    slab(0,0,.438,w+.027,2.289,.281,c,.12,.034)
    slab(0,0,1.745,w+.015,2.285,1.008,glass,.114,.021)
    slab(0,0,2.455,w-.115,2.211,.175,asph,.12,.046)
    slab(0,0,2.543,w-.456,1.723,.173,slate,.094,.048)
    for k in (-1,1):
        for m in (-1.84*k,):
            slab(m,0,2.668,1.32,1.09,.216,trim,.075,.037)
            slab(m,0,2.763,1.056,.822,.056,black,.048)
            for j in range(7):
                slab(m-.403+.134*j,0,2.798,.046,.74,.03,dim)
        with local(yaw=(0 if k>0 else pi)):
            y=-1.145
            panel(0,y,.72,w-.29,.094,c)
            panel(0,y-.003,.835,w-.29,.028,lamp)
            panel(0,y-.007,2.331,w-.31,.045,lamp)
            for door in (-2.22,2.22):
                octagon(door,y-.008,1.376,1.41,.039,1.843,black,.097)
                for d in (-1,1):
                    q=door+d*.334
                    octagon(q,y-.031,1.365,.638,.049,1.78,c,.068)
                    octagon(q,y-.062,1.687,.495,.026,.813,glass,.064)
                    octagon(q,y-.084,1.701,.429,.016,.716,brass if d==1 else window,.039)
                    panel(q,y-.096,1.978,.338,.073,white)
                    panel(q,y-.097,1.719,.414,.038,asph)
                    panel(door+.054*d,y-.089,1.127,.033,.171,ice)
                panel(door,y-.073,.653,1.292,.035,white)
                octagon(door,y-.077,2.32,1.11,.046,.081,lamp)
            for q in (-.99,0,.99):
                octagon(q,y-.017,1.728,.903,.043,.735,black,.105)
                lit=random.choice([window,window,brass,aqua])
                octagon(q,y-.043,1.728,.825,.034,.661,lit,.084)
                panel(q,y-.063,1.959,.719,.117,white if lit==brass else ice)
                panel(q,y-.066,1.449,.677,.058,dim)
                panel(q,y-.069,1.826,.787,.038,dark)
                strip((q+.033,y-.072,1.543),(q+.22,y-.072,1.906),.038,pearl)
            letters('LINE 12',(-.81,y-.049,1.039),.153,dim)
            for j in range(3):panel(.943+j*.146,y-.016,1.042,.105,.112,c)
            strip((-3.384,-.97,2.532),(3.384,-.97,2.532),.051,ice)
    if n==0:
        # Pare-brise incliné et capot en biseau.
        xx=-w*.5
        with local((xx,0,0)):
            pts=[(-1.6,.48),(-.13,.37),(.26,.41),(.31,2.38),(-.42,2.46),(-1.44,1.4),(-1.78,.79)]
            body=[(x,y,z) for y in (-1.061,1.061) for x,z in pts]
            faces=[tuple(range(7)),tuple(reversed(range(7,14)))]
            faces+=[(k,(k+1)%7,7+(k+1)%7,7+k) for k in range(7)]
            put(pearl,body,faces)
            for side in (-1,1):
                y=1.071*side
                face(glass,(-1.432,y,1.42),(-.49,y,2.405),(.02,y,2.374),(.02,y,1.247),(-1.15,y,1.247))
                face(c,(-1.678,y,.719),(-1.53,y,1.102),(-.92,y,.79),(.03,y,.79),(.03,y,.62),(-1.29,y,.62))
                strip((-1.678,side*.92,.955),(-1.499,side*.92,1.216),.062,white)
                strip((-1.737,side*.52,.964),(-1.736,side*.961,.964),.069,ice)
            face(glass,(-1.501,-.96,1.38),(-1.501,.96,1.38),(-.48,.96,2.462),(-.48,-.96,2.462))
            strip((-1.53,0,1.373),(-.53,0,2.462),.067,slate)
            strip((-1.531,-.98,1.353),(-1.531,.98,1.353),.058,lamp)
            strip((-1.805,-.91,.759),(-1.805,.91,.759),.132,black)
            strip((-.611,-.88,2.399),(-.611,.88,2.399),.069,white)
    else:
        slab(-3.55,0,1.318,.35,1.995,1.922,rubber,.041)
        for j in (-3.63,-3.515):slab(j,0,1.34,.052,2.009,1.987,slate,.021)
def trains():
    global UNIT
    railrun(-.204,6.42)
    railrun(-1.62,-7.11)
    railrun(2.84,13.43)
    UNIT='Minuit_Corail'
    for j in range(4):
        with local((-1.72+7.13*j,6.415,-.194)):
            car(j,pink,rose)
    UNIT='Minuit_Lagon'
    for j in range(2):
        with local((-3.31-7.13*j,-7.11,-1.62),yaw=pi): car(j,sea,mint)
    UNIT=None
    # Entrées de tunnel. Les convois disparaissent dans la ville au-delà des arches.
    for y,z in ((6.42,-.204),(-7.11,-1.62)):
        for end in (-1,1):
            with local((end*16.84,y,z),yaw=0 if end==1 else pi):
                for side in (-1,1):
                    slab(18.14,side*1.78,1.58,36.26,.66,3.8,asph)
                    slab(0,side*1.769,1.58,.216,.79,3.88,steel,.025)
                    slab(-.112,side*1.491,1.75,.066,.094,3.683,plum)
                    for n in range(5):slab(-.118,side*1.801,.378+n*.22,.032,.372,.088,yellow)
                slab(18.04,0,3.71,36.26,4.27,.414,dark)
                slab(-.084,0,3.68,.199,4.27,.315,steel)
                slab(-.195,0,3.566,.074,3.075,.082,plum)
                slab(1.913,0,1.677,.022,2.994,3.654,rubber)
    # Poteaux tubulaires avec fils et contreventements des caténaires.
    for y,z in ((6.42,-.22),(-7.11,-1.63)):
        for x in range(-26,30,10):
            if y<0 and -16<x<8:continue
            slab(x,y+1.409,z+2.12,.15,.167,4.991,slate)
            strip((x,y+1.41,z+4.496),(x,y-1.11,z+4.496),.103,steel)
            strip((x,y+1.41,z+3.72),(x,y+.05,z+4.449),.103,steel)
            slab(x,y+1.409,z+4.706,.104,.104,.191,rose)
            for j in (-.639,.639):
                slab(x,y+j,z+4.353,.15,.15,.312,asph)
                slab(x,y+j,z+4.231,.154,.156,.036,pearl)
        for y1 in (-.639,.639):strip((-30,y+y1,z+4.19),(30,y+y1,z+4.19),.025,black)
def clock():
    with local((4.38,8.96,6.054)):
        # Cadran émaillé et ses deux couronnes de lumière.
        for u in (-1.15,1.15):
            slab(u,.27,-5.31,.298,.36,9.038,dark,.048)
            slab(u,.055,-4.267,.067,.028,5.67,rose)
            joist((u,.2,-4.2),(-u,.2,-2.22),.136,trim)
        with local(pitch=pi/2):
            can(0,0,0,2.179,.61,black,64)
            ring(0,0,.327,2.087,.08,rose,64,h=.36)
            can(0,0,.327,2.005,.081,slate,64)
            can(0,0,.387,1.962,.085,asph,64)
            ring(0,0,.455,1.856,.047,pearl2,64)
            ring(0,0,.485,1.383,.026,violet,64)
            for i in range(60):
                with local(yaw=i*tau/60):
                    fat=i%5==0
                    patch(1.63 if fat else 1.736,0,.449,.33 if fat else .103,.073 if fat else .033,white if fat else trim)
            letters('12',(0,1.086,.468),.278,ice,flat=True)
            letters('6',(0,-1.086,.468),.278,ice,flat=True)
            for n,g in ((3,1),(9,-1)):letters(str(n),(g*1.121,0,.468),.291,ice,flat=True)
            strip((0,-.129,.508),(-.309,1.39,.508),.081,white)
            strip((.04,-.09,.537),(-.885,.693,.537),.142,white)
            strip((-.183,.11,.569),(1.323,-.825,.569),.032,rose)
            can(0,0,.604,.112,.14,rose,24)
            can(0,0,.689,.048,.045,white,16)
def advert():
    with local((-2.022,9.04,5.731)):
        # Grandes lettres sur caisson rétroéclairé. Le cadran est le second repère.
        octagon(0,0,0,7.344,.348,2.341,black,.277)
        octagon(0,-.192,0,7.175,.07,2.187,violet,.219)
        octagon(0,-.244,0,7.046,.05,2.076,dark,.202)
        for x in (-2.767,2.767):
            slab(x,0,-4.076,.267,.317,6.654,steel)
            slab(x,-.171,-4.076,.044,.036,6.603,plum)
        letters('MINUIT',(0,-.302,.18),1.061,ice,wide=1.55)
        letters('E X P R E S S',(0,-.305,-.643),.304,rose,wide=1.378)
        for j in (-1,1):
            star(2.937*j,-.312,.206,.28,gold)
            panel(2.24*j,-.302,-.663,1.483,.052,rose)
        for z in (-1.528,1.531):slab(0,0,z,7.384,.204,.123,steel)
        for k in range(16):
            slab(-3.45+k*.46,0,1.329,.046,.055,.407,dark)
            slab(-3.45+k*.46,0,-1.329,.046,.055,.407,dark)
    for k in range(3):strip((-19,9.42,4.457+k*.275),(18,9.42,4.457+k*.275),.049,black)


def city():
    # Deux ceintures de gratte-ciel à étages détachés de la ville basse.
    haze=paint('Brume azur','313e70',.4)
    night=paint('Brume nuit','171932',.22)
    dew=paint('Brume mauve','44396b',.4)
    lilac=paint('Baies lilas','7866a7',.36)
    lagoon=paint('Baies lagon','447ba1',.39)
    for distance,count in [(21,26),(33,35)]:
        for i in range(count):
            angle=tau*(i+.1)/count
            x,y=-sin(angle)*distance,cos(angle)*distance
            if distance==21 and y<-8 and x<-2:continue
            if distance==21 and abs(y-13.43)<3.3:continue
            h=random.uniform(4.5,19)+(9 if distance>30 else 0)
            w=random.uniform(3.2,4.7);d=random.uniform(2.6,4.2)
            col=random.choice((asph,black,dark,night)) if distance<30 else random.choice((dim,haze,dew))
            glass2=random.choice((lagoon,lilac,aqua,brass,window))
            light=random.choice((mint,rose,violet,blue))
            with local((x,y,0),angle):
                slab(0,0,(h-22)*.5,w,d,h+22,col,.17)
                slab(0,0,h+.421,w*.755,d*.76,.842,col)
                if i%2:
                    slab(0,0,h+.009,w+.03,d+.03,.143,glass2)
                    slab(0,0,h+.788,w*.78,d*.795,.119,glass2)
                    slab(.4,0,h+1.828,.125,.129,2.095,black)
                    slab(.4,0,h+2.896,.149,.147,.179,rose)
                else:
                    for side in (-1,1):
                        panel(side*(w*.5-.24),-d*.5-.014,h-5,.049,10,light)
                for side in [0,1,-1]:
                    ww,dd=(w,d) if not side else (d,w)
                    with local(yaw=side*pi/2):
                        for m in range(0,round((h+9)/.89)):
                            if random.random()>.66:continue
                            for q in range(-2,3):
                                if random.random()>.44:continue
                                panel(q*ww*.158,-dd*.5-.022,h-.6-m*.89,ww*.108,.233,glass2)
                        for m in range(3):
                            panel(0,-dd*.5-.017,h-2.6-m*5.79,ww-.31,.119,slate if i%4 else glass2)
    slab(0,0,-18.48,112,112,1,night)
    for j in range(80):
        a=random.uniform(-15,15);b=random.uniform(-15,15);c=random.uniform(-14,-7)
        slab(a,b,c,2,2,6,random.choice([asph,dark,night]))
        slab(a,b,c+3,2.01,2.01,.087,random.choice((lagoon,lilac)))
    for k in (-1,1):
        for j in (-1,1):
            with local((k*9.24,2.9*j,-.615),-pi/2*k):
                slab(0,0,-2.36,.74,.72,10,asph,.12)
                octagon(0,0,2.8,1.044,.346,1.916,black,.19)
                for m,led in enumerate((rose,dim,mint)):
                    with local((0,-.183,2.29+.51*m),pitch=pi/2):
                        can(0,0,0,.222,.133,slate)
                        can(0,0,.079,.157,.082,led)
                for h in range(3):panel(0,-.368,.89+h*.245,.733,.119,gold)
                slab(0,0,.889,.762,.74,1.12,steel,.02)
                if j==1:
                    slab(0,0,4,.232,.098,.779,asph)
                    octagon(0,0,4.695,3.83,.166,1.088,dim,.095)
                    letters('M  0'+('2' if k==1 else '1'),(0,-.118,4.695),.595,ice,wide=1.38)
    # Horaires de lignes et affiches rétroéclairées, orientés vers les quais.
    tab=paint('Enseigne indigo','3a3278',.36)
    cerise=paint('Enseigne carmin','99325c',.41)
    jade=paint('Enseigne jade','1b5363',.49)
    for x,y,z,a,c,flair,text in [
            (-13.77,3.8,5.86,1.42,jade,mint,'NOVA'),
            (14.84,-2.16,6.53,-1.69,cerise,rose,'JET'),
            (11.72,10.05,9.95,-.57,tab,violet,'NOVA'),
            (-12.4,11.02,6.87,.45,cerise,rose,'JET'),
            (7.94,-14.5,4.1,-2.61,jade,mint,'NOVA'),
            (-16.45,-6.69,4.62,2.1,tab,violet,'JET')]:
        with local((x,y,z),yaw=a):
            for d in (-1,1):
                slab(1.919*d,0,-8.544,.249,.353,16.18,dim)
                slab(d*1.919,-.195,-4.58,.098,.039,4.5,c)
            octagon(0,0,0,5.41,.7,3.73,asph,.21)
            octagon(0,-.368,0,5.27,.064,3.62,c,.17)
            panel(0,-.419,-1.29,5.11,.449,night)
            panel(0,-.419,1.657,4.9,.062,flair)
            panel(0,-.422,-1.013,5.09,.043,flair)
            panel(-1.348,-.53,.21,.036,2.33,flair)
            for d in range(10):panel(.211+d*.244,-.436,-1.288,.097,.247,flair)
            for d in range(4):panel(-2.23+d*.576,-.436,-1.288,.475,.084,plum)
            star(-1.899,-.447,.315,.511,flair)
            letters(text,(.361,-.484,.315),.875,ice,wide=1.09)
            for k in range(3):panel(.052,-.427,1.15-k*.8,4.711,.048,dim)
    for d in (-1,1):
        for j in range(3):
            with local((0,d*(9.6+j*.93),-8.1),yaw=pi if d==1 else 0):
                slab(0,0,0,28,.62,.083,dim)
                for k in range(17):
                    q=random.uniform(-13,13)
                    slab(q,0,.167,.41,.186,.29,night)
                    slab(q+.218,0,.212,.059,.128,.057,rose)
                    slab(q-.218,0,.212,.051,.157,.055,ice)
station()
trains()
clock()
advert()
city()


convoys={}
materials={}
for (group,c),(verts,faces,tints) in B.items():
    rgb,glow,metal,rough=PALETTE[c]
    mesh=bpy.data.meshes.new(c)
    mesh.from_pydata(verts,[],faces)
    mesh.update()
    obj=bpy.data.objects.new(c,mesh)
    S.collection.objects.link(obj)
    if group:
        if group not in convoys:
            parent=bpy.data.objects.new(group,None)
            S.collection.objects.link(parent)
            convoys[group]=parent
        obj.parent=convoys[group]
        obj.name=group+'_'+c
    if c in materials:
        mesh.materials.append(materials[c])
        continue
    mat=bpy.data.materials.new(name=c)
    materials[c]=mat
    mat.use_nodes=True
    mat.diffuse_color=(*rgb,1)
    mat.use_backface_culling=False
    nt=mat.node_tree
    sh=nt.nodes.get('Principled BSDF')
    sh.inputs['Base Color'].default_value=(*rgb,1)
    sh.inputs['Emission Color'].default_value=(*rgb,1)
    sh.inputs['Emission Strength'].default_value=glow if not tints else 0
    sh.inputs['Roughness'].default_value=rough
    sh.inputs['Metallic'].default_value=metal
    if tints:
        attr=mesh.color_attributes.new(name="teinte",type='FLOAT_COLOR',domain='POINT')
        for q,t in zip(attr.data,tints):q.color=t
        node=nt.nodes.new("ShaderNodeVertexColor")
        node.layer_name='teinte'
        nt.links.new(node.outputs['Color'],sh.inputs['Base Color'])
    mesh.materials.append(mat)
S.world=bpy.data.worlds.new("Nuit")
S.world.color=(.11,.137,.258)
bpy.ops.object.camera_add(location=(-11,-15,13))
cam=bpy.context.object
cam.rotation_euler=(Vector((0,0,2.38))-cam.location).to_track_quat('-Z','Y').to_euler()
S.camera=cam
cam.data.lens=26.38
S.render.resolution_x=1440
S.render.resolution_y=810
bpy.ops.object.light_add(type='SUN',location=(-3,-5,9))
sun=bpy.context.object
sun.rotation_euler=Vector((3,5,-9)).to_track_quat('-Z','Y').to_euler()
sun.data.energy=2.92
sun.data.angle=.11
sun.data.color=(.82,.9,1.)
bpy.ops.export_scene.gltf(filepath=str(OUT/'minuit.glb'), export_format='GLB', export_yup=True,export_animations=False, export_cameras=False, export_lights=False,export_texcoords=False,export_normals=True,export_materials='EXPORT')
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'minuit.blend'),compress=True)
data=dict(views=[
    dict(label="Vue générale",eye=[-11,-15,13],target=[0,0,2.38],fov=42),
    dict(label="Au ras du quai",eye=[-5.85,.21,1.65],target=[1,.51,1.8],fov=74),
    dict(label="Sous le pont",eye=[-1.6,.01,1.65],target=[5.7,-.26,1.66],fov=75),
    dict(label="Sur la traverse",eye=[-3.90,-2.62,4.96],target=[1,1.6,3.84],fov=68),
    dict(label="Dernier départ",eye=[-3.05,-5.51,5.63],target=[0,6.6,3.81],fov=58),
],portals=[
    dict(label="Quai orange",a=[-5.45,2.55,.08],b=[-4,-2.75,3.38]),
    dict(label="Quai cyan",a=[5.45,-2.55,.08],b=[4,2.75,3.38])],
    shot=[[-5.9,.45,1.6],[-4,1.2,1.9],[-2.7,1.53,2.14],[-1.52,1.44,2.26],[-.50,1.225,2.34],[1,.62,2.22],[3,-.18,1.93],[5.55,-1.6,1.3]],
    levels=[0,Z])
(OUT/'minuit.json').write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')
