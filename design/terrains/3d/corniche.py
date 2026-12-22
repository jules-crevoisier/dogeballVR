"""La Corniche • terrain de démonstration Dogeball VR.
Blender 4.3 --background --factory-startup --python corniche.py [-- <dossier>]
La scène est métrique, XY sur le terrain, Z dans la verticale.
"""
from pathlib import Path
import math,sys,random,json
from math import sin,cos,tau,pi,sqrt
import bpy
from mathutils import Vector as V, Matrix as M
from contextlib import contextmanager
out=Path(sys.argv[sys.argv.index('--')+1]) if '--' in sys.argv and len(sys.argv)>sys.argv.index('--')+1 else Path.home()/'Documents/Dogeball-Studio/Court/Arenes3D/modeles'
out.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
sc.name='La Corniche • Régates du Soleil'
sc.render.engine='CYCLES'
sc.unit_settings.system='METRIC'
r=random.Random(92173)
# Pigments de chaux, émaux peints, bois et laiton.
milk='FFF5D6'; white='FFFFF9'; sand='F3C28B'; stone='D89B72'; wood='AB573D'
tide='23BCB4'; navy='173A56'; ink='0F2338'; ice='7FD8CF'; teal='167C88'; blue='2465B1'
cobalt='224976'; night='233F60'; brass='F3AC42'; yellow='FFCE48'; mango='FF9428'; coral='EC5543'; orange='FE6E2F'
olive='648D44'; leaf='3A8853'; lime='A8C444'; forest='215D49'; lilac='BC456E'; pink='F07588'
tile='C76344'; fire='AC4131'; rope='EABA85'; shade='294760'; walkway='2D7493'; skyline='94BBD2'
litA='FFF399!';litB='89FFF4!';beamLight='FFF5D0!'
groups={};C=M.Identity(4)
@contextmanager
def local(p=(0,0,0),a=0,axis='Z'):
    global C
    old=C
    C=old@M.Translation(p)@(a if isinstance(a,M) else M.Rotation(a,4,axis))
    try:yield
    finally:C=old
def mesh(points,faces,col):
    P,F=groups.setdefault(col,([],[]));o=len(P)
    P.extend(tuple(C@V(v)) for v in points)
    F.extend(tuple(k+o for k in f) for f in faces)
def face(p,col):
    mesh(p,[range(len(p))],col)
def loft(rows,c,caps=True):
    n=len(rows[0]);f=[]
    for i in range(len(rows)-1):
        for j in range(n):
            k=(j+1)%n
            f.append((i*n+j,i*n+k,(i+1)*n+k,(i+1)*n+j))
    if caps:f += [tuple(reversed(range(n))),tuple(range((len(rows)-1)*n,len(rows)*n))]
    mesh([p for row in rows for p in row],f,c)
def box(x,y,z,w,d,h,c,b=0):
    X=w/2;Y=d/2;Z=h/2
    if b:
        b=min(b,X*.85,Y*.85,Z*.95)
        def row(z0,q):
            a=X-q;bb=Y-q
            return [(x+u,y+v,z+z0) for u,v in ((-a+b,-bb),(a-b,-bb),(a,-bb+b),(a,bb-b),(a-b,bb),(-a+b,bb),(-a,bb-b),(-a,-bb+b))]
        loft([row(-Z,0),row(Z-b,0),row(Z,b*.54)],c)
    else:
        loft([[(x+u,y+v,z+z0) for u,v in ((-X,-Y),(X,-Y),(X,Y),(-X,Y))] for z0 in [-Z,Z]],c)
def disk(x,y,z,R,c,n=32):
    face([(x+R*cos(tau*i/n),y+R*sin(tau*i/n),z) for i in range(n)],c)
def lathe(x,y,path,c,n=20):
    loft([[(x+rad*cos(tau*i/n),y+rad*sin(tau*i/n),z) for i in range(n)] for z,rad in path],c)
def cyl(x,y,z,rad,h,c,n=24,r2=None):
    lathe(x,y,[(z-h/2,rad),(z+h/2,rad if r2 is None else r2)],c,n)
def band(x,y,z,R,w,c,n=36,a=0,b=tau):
    pp=[]
    for i in range(n+1):
        q=a+(b-a)*i/n
        pp.extend([(x+j*cos(q),y+j*sin(q),z) for j in (R-w*.5,R+w*.5)])
    mesh(pp,[(i,i+1,i+3,i+2) for i in range(0,n*2,2)],c)
def rod(p,q,rad,c,n=6,square=False):
    a=V(p);b=V(q);v=b-a
    if v.length<1e-5:return
    with local((a+b)*.5,v.to_track_quat('Z','Y').to_matrix().to_4x4()):
        if square:box(0,0,0,rad*2,rad*2,v.length,c)
        else:cyl(0,0,0,rad,v.length,c,n)
def wall(x,y,z,w,h,c):
    face([(x-w/2,y,z-h/2),(x+w/2,y,z-h/2),(x+w/2,y,z+h/2),(x-w/2,y,z+h/2)],c)
def plate(x,y,z,w,h,c):
    face([(x-w/2,y-h/2,z),(x+w/2,y-h/2,z),(x+w/2,y+h/2,z),(x-w/2,y+h/2,z)],c)
def line(p,q,z,w,c):
    a,b=V(p),V(q)
    v=b-a; t=V((-v.y,v.x)).normalized()*w/2
    face([(u.x,u.y,z) for u in (a-t,b-t,b+t,a+t)],c)
def chevrons(x,y,z,R,c):
    for j in [-.105,.105]:
        line((x-.22*R,y+j-.06*R),(x,y+j+.095*R),z,.072*R,c)
        line((x,y+j+.095*R),(x+.22*R,y+j-.06*R),z,.072*R,c)
def ringrail(x,y,z,R,n,c):
    for i in range(n):
        a,b=i*tau/n,(i+1)*tau/n
        rod((x+R*cos(a),y+R*sin(a),z),(x+R*cos(b),y+R*sin(b),z),.03,c,5)
def rail(x,y,z,length,a=0,h=.94,c=navy,bars=6):
    with local((x,y,z),a):
        for j in range(bars+1):
            box(-length*.5+j*length/bars,0,h*.5,.052,.054,h,c)
        box(0,0,h,length+.06,.087,.07,c)
        for j in [.18,.52]:box(0,0,j*h,length,.036,.03,c)
def sails(x,y,z,s,c):
    # Marque de la régate, déclinée sur les portillons et le sol
    with local((x,y,z)):
        for t in [[(-.55,-.26),(.03,.72),(-.07,-.22)],[(.09,.43),(.51,-.22),(.02,-.22)],[(-.63,-.32),(.62,-.32),(.39,-.49),(-.38,-.49)]]:
            face([(u*s,v*s,0) for u,v in reversed(t)],c)
def sun(x,y,z,rd,c):
    disk(x,y,z,rd*.63,c,24)
    for i in range(12):
        t=tau*i/12
        line((x+rd*.73*cos(t),y+rd*.73*sin(t)),(x+rd*cos(t),y+rd*sin(t)),z,rd*.088,c)
def palm(x,y,z,h,w=1):
    with local((x,y,z),r.random()*tau):
        shift=.37*w
        def tk(i):return (shift*sin(i*pi/2),0,h*i)
        for i in range(7):
            rod(tk(i/7),tk((i+1)/7),w*(.145-.05*i/7),wood if i%2 else stone,8)
        with local(tk(1)):
            for k in range(11):
                a=k*2.399
                with local(a=a):
                    S=(.85+.28*r.random())*w
                    t=k/11
                    L=S*(1.15+t*.61); H=(1-t)*1.6*S; down=S*(.49+t*.42)
                    p=[];q=[]
                    for index in range(7):
                        f=index/6
                        x=f*L;z=H*f+S*1.35*f*(1-f)-down*f*f
                        ww=.20*S*max(.003,sin(f*pi))**.65
                        p.extend([(x,-ww,z-ww*.51),(x,0,z),(x,ww,z-ww*.51)])
                        if index>0:
                            a=(index-1)*3
                            q.extend([(a,a+3,a+4,a+1),(a+1,a+4,a+5,a+2)])
                    mesh(p,q,[lime,leaf,olive,forest][k%4])
def bush(x,y,z,S,flowers=False):
    for j in range(10):
        with local((x,y,z),j*2.4):
            h=S*r.uniform(.54,1.25)
            k=S*(1-j*.07)
            t=S*.17
            mesh([(0,0,0),(k*.58,t,h*.61),(k,0,h),(k*.58,-t,h*.61),(k*.75,0,h*.55)],
                 [(0,1,4),(1,2,4),(2,3,4),(3,0,4)],[leaf,lime,forest,olive][j%4])
            if flowers and j%2==0:cyl(k,0,h,t*.8,t,r.choice([lilac,pink,coral]),5,t*.55)
def pot(x,y,z,S,flowers=False):
    cyl(x,y,z+.23*S,.205*S,.46*S,fire,10,.31*S)
    cyl(x,y,z+.43*S,.345*S,.105*S,tile,10)
    cyl(x,y,z+.494*S,.275*S,.028*S,wood,10)
    bush(x,y,z+.49*S,S*.67,flowers)
def pennants(a,b,N,sag=.43):
    a,b=V(a),V(b);v=b-a
    def pos(t):return a+t*v-V((0,0,sag*4*t*(1-t)))
    for k in range(N):
        rod(pos(k/N),pos((k+1)/N),.012,navy,4)
        l,m,h=pos((k+.16)/N),pos((k+.5)/N),pos((k+.84)/N)
        q=m+V((.042,.085,-.33))
        mesh([l,m,h,q],[(0,1,3),(1,2,3)],[coral,white,yellow,tide,white,blue][k%6])
def canopy(x,y,z,w,clr):
    # Auvent en toile rayée, festons en demi-lune.
    with local((x,y,z)):
        n=11
        for i in range(n):
            t=w/n;u=-w/2+t*i;v=u+t
            cc=milk if i%2 else clr
            face([(u,-.6,-.18),(v,-.6,-.18),(v,0,0),(u,0,0)],cc)
            face([(u,-.6,-.18)]+[(u+t*j*.25,-.6,-.26-.088*sin(pi*j/4)) for j in range(5)]+[(v,-.6,-.18)],cc)
        for s in [-1,1]:
            rod((s*w*.49,-.55,-.18),(s*w*.49,0,-.55),.024,wood)
# --- Terrain ---
top=2.95
def portal(x,y,z,a,up,team):
    energy=litA if team==orange else litB
    with local((x,y,z),a):
        cyl(0,0,.011,.712,.032,navy,40)
        for rr,wd,cc in [(.655,.054,team),(.592,.024,white),(.423,.023,energy)]:
            band(0,0,.031,rr,wd,cc,48)
        for i in range(3):
            q=tau*i/3
            band(0,0,.034,.534,.055,energy,12,q,q+1.68)
        with local(a=0 if up else pi):chevrons(0,0,.038,1,energy)
        for sign in (-1,1):
            with local((sign*.65,0,0)):
                box(0,0,.088,.12,.43,.178,night,.027)
                box(0,0,.2,.11,.29,.135,team,.012)
                box(0,0,.26,.085,.234,.045,energy)
def ground():
    box(0,0,-.41,15.55,8.52,.68,navy,.065)
    box(0,0,-.148,15.48,8.48,.21,milk,.063)
    box(0,0,-.032,15.27,8.24,.064,walkway,.018)
    # Piste en asphalte bleu et sous-couche de points de repère peints.
    for i in range(-7,8):plate(i,0,.001,.012,8.16,'296D89')
    for j in range(-4,5):plate(0,j,.0013,15.2,.012,'296D89')
    for s in [-1,1]:
        plate(0,s*3.86,.003,14.95,.063,milk)
        plate(0,s*3.65,.003,14.45,.024,ice)
        plate(s*7.42,0,.003,.065,7.705,milk)
        plate(s*7.23,0,.003,.024,7.31,ice)
        for i in range(-15,16):
            plate(i*.455,s*3.54,.003,.035,.092 if i%5 else .187,ice)
    plate(0,0,.003,.054,7.72,milk)
    for c,R,w in [(milk,1.52,.042),(ice,1.39,.018),(brass,1.09,.049)]:
        band(0,0,.004,R,w,c,80)
    disk(0,0,.006,1.05,navy,72);sails(0,0,.009,1.024,milk)
    sun(.409,.41,.009,.191,yellow)
    for i in range(16):
        t=i*tau/16
        line((1.22*cos(t),1.22*sin(t)),(1.34*cos(t),1.34*sin(t)),.006,.032,ice)
    for k,c in enumerate([orange,tide]):
        with local(a=pi*k):
            dark=fire if not k else teal
            plate(-6.48,0,.002,1.83,7.32,'335C74' if not k else '216F80')
            plate(-7.02,0,.005,.23,7.29,c)
            plate(-5.4,0,.005,.064,7.31,c)
            for x in [-5.98,-6.32,-6.66]:
                for j in [-1,1]:line((x,0),(x-.173,j*.35),.006,.061,milk)
            for j in range(6):
                a=-pi/2+j*pi/6
                band(-5.68,0,.006,2.25,.04,milk,7,a+.06,a+pi/6)
            # Muret et porte arrière d'arrivée.
            box(-7.63,0,.277,.33,8.34,.625,ink,.052)
            for y in [-3.1,-1.7,1.7,3.1]:
                box(-7.594,y,.295,.324,1.32,.527,c,.037)
                box(-7.58,y,.59,.32,1.3,.065,milk)
            box(-7.454,0,.289,.067,1.91,.488,dark)
            for j in range(5):box(-7.41,(j-2)*.214,.33,.06,.114,.174,litA if not k else litB)
            for y in [-1,1]:
                box(-7.67,y*4.05,.385,.43,.44,.82,milk,.043)
                rail(-5.79,y*4.081,.04,3.03,h=.78)
                box(-1.14,y*4.084,.093,1.94,.173,.188,c)
            box(0,-4.12,-.29,15.1,.146,.2,brass)
            rail(-2.01,-4.06,.08,4.11,h=.64)
            # Banc bas de ricochet avec bords caoutchouc et empattement.
            with local((-3.05,-1.63,0),-.18):
                box(0,0,.019,1.96,.81,.04,cobalt)
                box(0,0,.085,1.78,.626,.165,ink,.057)
                box(0,0,.565,1.72,.60,.883,dark,.058)
                box(0,0,.604,1.77,.615,.69,c,.032)
                box(0,0,1.001,1.84,.654,.122,milk,.029)
                for side in [-1,1]:
                    box(.77*side,0,.536,.122,.658,.83,navy,.018)
                    for q in range(3):
                        box((q-1)*.19,side*.312,.614,.11,.012,.075,milk)
            # Borne haute, cachette latérale et support de l'éclairage.
            with local((-.7,-2.62,0),-.14):
                box(0,0,.017,.89,1.09,.035,navy)
                box(0,0,.19,.749,.92,.35,navy,.042)
                box(0,0,1,.69,.86,1.59,milk,.052)
                box(0,0,1.42,.697,.867,.418,c,.019)
                box(0,0,1.862,.74,.92,.19,navy,.041)
                for v in [-1,1]:
                    box(.352*v,0,1.416,.029,.423,.103,litA if not k else litB)
                    for j in range(3):box(.347*v,0,.482+j*.093,.02,.4,.037,ink)
            # Marquage de l'entrée du tunnel.
            for j in [-1,1]:
                for y in [1.32,2.93]:
                    line((-5.1,y),(-4.82,y+j*.08),.006,.045,milk)
            # Disque bas à l'entrée de l'arcade.
            portal(-5.98,2.16,0,-pi/2,True,c)
            portico(c,dark)

def arc(x,z,u,v,width,y,dep,c,n=22):
    for j in range(n):
        def row(t):
            return [(x+cos(t)*(u+k),y+d,z+sin(t)*(v+k)) for k,d in [(0,0),(width,0),(width,dep),(0,dep)]]
        loft([row(pi*j/n),row(pi*(j+1)/n)],c,False)
def portico(c,dark):
    # Quatre vraies arches ouvertes, et une galerie supérieure dégagée.
    with local((-3.26,2.14,0)):
        plate(0,0,.004,3.32,3.32,'245573')
        for s in [-1,1]:
            for t in [-1,1]:
                with local((s*1.435,t*1.435,0)):
                    box(0,0,1.32,.45,.45,2.64,milk,.025)
                    box(0,0,.16,.53,.53,.32,dark,.026)
                    box(0,0,.383,.498,.498,.137,c)
                    box(0,0,1.899,.51,.51,.087,sand)
                    box(0,0,1.965,.558,.558,.064,milk)
        for k in range(4):
            with local(a=k*pi/2):
                # Archivolte et claveaux définis dans le plan XZ.
                for j in range(18):
                    def row(t):
                        x=1.21*cos(t);z=1.97+.61*sin(t)
                        return [(x,-1.66,z),(x,-1.21,z),(x,-1.21,2.68),(x,-1.66,2.68)]
                    loft([row(pi*j/18),row(pi*(j+1)/18)],milk,False)
                arc(0,1.97,1.21,.61,.094,-1.673,.014,c,20)
                box(0,-1.699,2.634,.157,.081,.166,brass,.012)
                box(0,-1.67,2.715,3.36,.147,.088,dark)
                box(0,-1.66,2.814,3.42,.21,.115,c)
                for j in range(15):
                    box((j-7)*.2133,-1.779,2.818,.146,.028,.05,sand if j%2 else milk)
                for side in [-1,1]:
                    # Plaques émaillées rayonnantes sur le haut des piliers.
                    with local((1.21*side,-1.678,2.403),pi/2,'X'):
                        disk(0,0,.001,.18,dark,12)
                        sun(0,0,.011,.139,milk)
                    box(side*1.435,-1.67,1.077,.091,.022,.821,sand)
        box(0,0,2.77,3.365,3.365,.29,sand)
        box(0,0,2.905,3.54,3.54,.09,milk,.024)
        box(0,0,2.953,3.36,3.36,.022,dark)
        for j in range(7):
            for i in range(7):
                plate((i-3)*.48,(j-3)*.48,2.966,.467,.467,c if (i+j)%3 else (tile if c==orange else teal))
        for n in range(4):
            with local(a=n*pi/2):
                plate(0,-1.524,2.971,3.10,.047,milk)
                for i in range(-4,5):plate(i*.25,-1.435,2.972,.122,.023,milk)
        portal(-.38,.29,2.97,-pi/2,False,c)
        # Angles de garde à hauteur variable, espace libre pour la passe.
        rail(0,1.684,2.96,3.36,h=.78)
        rail(-1.68,.37,2.96,2.53,pi/2,h=.69)
        for x,y,a,w,h in [(.65,-1.589,0,1.692,.8),(1.603,1,pi/2,1.18,.52),(-1.238,-1.596,0,.68,.46)]:
            with local((x,y,2.97),a):
                box(0,0,h*.5,w,.23,h,milk,.022)
                box(0,0,h,w+.09,.277,.062,brass,.014)
                box(0,-.116,h*.57,w*.9,.02,.128,dark)
                for j in range(5):box(0.152*w*(j-2),-.133,h*.57,.035,.02,.069,white)
        pot(-1.395,1.39,2.968,.68,True)
        # Luminaires jumeaux sous l'auvent.
        for x in [-1,1]:
            box(x,0,2.584,.14,1.763,.109,navy)
            box(x,0,2.532,.09,1.71,.031,beamLight)
        # Balisage de sol de la venelle.
        for y in [-.902,.902]:
            plate(0,y,.008,3.383,.046,milk)
            for x in range(-3,4):plate(x*.485,y*.89,.009,.21,.045,brass)
def skirt():
    # Grande jetée maçonnée reposant sur des piles, avec boudins de protection.
    box(0,0,-4.88,14.7,7.53,8.48,'BC795A')
    for s in range(4):
        with local(a=s*pi/2):
            width,depth=(15.25,8.176) if s%2==0 else (8.176,15.25)
            y=-depth*.5
            box(0,y,-.747,width,.18,.27,sand)
            box(0,y,-.975,width,.16,.152,tile)
            box(0,y+.045,-1.424,width,.13,.772,milk)
            count=6 if s%2==0 else 3
            length=width/count
            for i in range(count):
                x=(i-(count-1)*.5)*length
                box(x-length*.5,y+.094,-5.17,.476,.587,8.25,stone)
                box(x-length*.5,y,-1.444,.521,.26,.81,milk)
                box(x-length*.5,y-.018,-1.824,.657,.316,.236,sand)
                arc(x,-2.962,length*.459,1.247,.167,y-.075,.26,sand,12)
                for j in range(12):
                    t=(j+.5)*pi/12
                    xx=x+length*.459*cos(t)
                    zz=-2.962+1.247*sin(t)
                    box(xx,y+.082,(zz-1.377)*.5,.319,.189,-zz-1.377,stone)
                box(x,y+.32,-5.632,2.32,.08,5.083,'795E60')
sea=-8.6
def boat(x,y,z,sz=1,angle=0,col=blue,sail=True):
    with local((x,y,z),angle):
        R=sz
        plan=[(-.25,-1),(.25,-1),(.369,-.37),(.293,.4),(.16,.76),(0,1.07),(-.16,.76),(-.293,.4),(-.369,-.37)]
        loft([[(u*R*s,(v*R)*s,h*R) for u,v in plan] for h,s in [(-.127,.705),(.105,.95),(.19,1)]],milk)
        loft([[(u*R*s,v*R*s,h*R) for u,v in plan] for h,s in [(.065,.95),(.123,.982)]],col)
        box(0,0,R*.233,.46*R,.73*R,.175*R,white)
        box(0,-.19*R,R*.298,.467*R,.33*R,.082*R,navy)
        if sail:
            rod((0,.09*R,0),(0,.09*R,2.368*R),.021*R,wood,6)
            a=(0,.06*R,2.29*R); b=(0,.06*R,.341*R);d=(0,-.944*R,.52*R)
            mesh([a,b,d,(.162*R,-.29*R,1.06*R)],[(0,1,3),(1,2,3),(2,0,3)],milk)
            face([(0,.136*R,2.086*R),(0,.96*R,.353*R),(0,.136*R,.58*R)],col)
            face([(-.01*R,.09*R,2.354*R),(-.01*R,.09*R,2.185*R),(-.01*R,-.433*R,2.273*R)],coral)
        for s in (-1,1):
            line((0,1.11*R),(.53*s*R,-.14*R),.025,.028*R,ice)
            line((.53*s*R,-.14*R),(.732*s*R,-1.26*R),.025,.032*R,ice)
def umbrella(x,y,z,R,col):
    with local((x,y,z)):
        cyl(0,0,1.13,.052,2.32,wood,8)
        cyl(0,0,.798,.397,.088,milk,12)
        cyl(0,0,.076,.24,.122,navy,8)
        for i in range(12):
            a=i*tau/12;b=(i+1)*tau/12
            clr=col if i%2 else milk
            def column(a):
                return [(cos(a)*s*R,sin(a)*s*R,h) for s,h in ((.02,2.412),(.643,2.28),(1,2.027),(1,1.88))]
            mesh(column(a)+column(b),[(0,1,5,4),(1,2,6,5),(2,3,7,6)],clr)
        cyl(0,0,2.418,.06,.153,brass,8)
def terrace():
    # Bistro sur la terrasse plus basse des gradins, vues libres au-dessus du garde-corps.
    for s in [-1,1]:
        with local((0,s*7.29,-3.15),0 if s==1 else pi):
            box(0,0,-2.76,21.44,5.99,5.43,stone)
            box(0,0,-.09,21.77,6.2,.18,sand)
            for k in range(-5,6):
                plate(1.942*k,0,.001,.049,6.095,milk)
            rail(0,3.02,0,21.44,h=.92,bars=20)
            for j in range(-3,4):
                x=j*2.9
                umbrella(x,.231*sin(j+2),0,1.13,[tide,coral,yellow][j%3])
                for s in (-1,1):
                    box(x+s*.642,-.23,.363,.41,.388,.701,tile)
                    box(x+s*.642,-.23,.72,.441,.442,.07,milk)
                pot(x+1.4,1.85,0,1.045,True)
            for x in [-9.7,9.7]:
                palm(x,1.44,0,4.52,1.31)
                bush(x,.63,0,1.1)
            for j in [-1,1]:
                rod((j*9.56,2,0),(j*9.56,2,3.764),.046,navy)
                pennants((0,2,3.43),(j*9.56,2,3.764),16,.645)
            rod((0,2,0),(0,2,3.52),.052,navy)
def phare():
    with local((9.5,15,sea)):
        for i in range(22):
            a=i*2.3999;R=r.uniform(3.75,5.328)
            cyl(R*cos(a),R*sin(a),.925,r.uniform(.812,1.836),r.uniform(1.96,4.201),r.choice([stone,wood,tile,'B2755C']),6,.782)
        cyl(0,0,1.94,4.44,3.911,stone,22,4)
        cyl(0,0,3.942,4.09,.324,olive,24)
        for j in range(9):bush(3.772*cos(.75*j),3.774*sin(.751*j),4,.89,j%2==1)
        # Phare rayé de la régate et sa coursive.
        z=4.07
        cyl(0,0,z+.365,1.87,.724,wood,24)
        for k in range(5):
            cyl(0,0,z+1.824+2.25*k,1.643-.131*k,2.25,coral if k%2 else milk,28,1.512-.131*k)
            with local(a=.42*k-.64):
                box(0,-1.611+k*.131,z+1.816+2.25*k,.388,.132,.866,navy)
                box(0,-1.651+k*.131,z+1.816+2.25*k,.054,.14,.863,brass)
        lathe(0,0,[(z+11.92,.98),(z+12.562,1.61),(z+12.744,1.61)],coral,28)
        cyl(0,0,z+12.804,1.75,.141,ink,28)
        ringrail(0,0,z+13.602,1.65,20,navy)
        for j in range(20):
            a=tau*j/20
            cyl(1.65*cos(a),1.65*sin(a),z+13.207,.034,.795,navy,5)
        cyl(0,0,z+13.91,.934,2.127,navy)
        cyl(0,0,z+14.076,.959,1.243,litA,14)
        for j in range(14):
            a=tau*j/14
            cyl(.956*cos(a),.956*sin(a),z+14.085,.067,1.45,ink,6)
        lathe(0,0,[(z+14.914,1.181),(z+15.014,1.18),(z+15.435,.891),(z+15.795,.183)],coral,24)
        cyl(0,0,z+16.06,.062,.61,brass,6)
        for j in range(2):
            with local((2.44,-.7,4.08),.37):
                if not j:
                    box(0,0,1.23,2.413,3.112,2.461,milk)
                    box(0,-1.582,1.062,.689,.19,2.123,blue)
                v=1-2*j
                with local((v*.732,0,2.748),v*.48,'Y'):
                    box(0,0,0,1.682,3.41,.148,fire)

def village():
    # Promenade du quai, fenêtres à persiennes, tuiles rouges et cafés.
    for sign in (-1,1):
        with local((14.67*sign,0,-2.61),-pi/2*sign):
            box(0,.66,-3.38,34,11.114,6.486,stone)
            box(0,.66,-.156,34.3,11.42,.311,sand)
            box(0,-4.87,-.056,34,.48,.21,milk)
            rail(0,-4.79,0,33.91,h=.94,bars=39)
            for x in [-12.7,-6.8,-1.7,3.8,11.39]:
                palm(x,-4.14,0,r.uniform(4.5,6.56),1.35)
                pot(x+1.23,-4,0,1.66,True)
            for j in range(7):
                x=(j-3)*4.84
                paint=[milk,'E98D6A','F7C35C',milk,'FCC17B',milk,'ED935D'][j]
                clr=[tide,navy,teal,blue,coral,tide,teal][j]
                with local((x,r.uniform(-.26,.42),0)):
                    floors=r.choice([2,3,3,4])
                    h=floors*2.85
                    box(0,2.1,h*.5,4.77,4.2,h,paint)
                    box(0,-.05,.26,4.78,.15,.52,stone)
                    box(0,2.07,h,4.86,4.53,.21,milk)
                    for s in (-1,1):
                        with local((s*1.229,2,h+.464),s*.32,'Y'):
                            box(0,0,0,2.608,4.689,.16,tile)
                            for k in range(10):box(0,(k-4.5)*.451,.087,2.628,.063,.071,fire)
                    box(1.37,2.63,h+.782,.62,.56,1.39,milk)
                    box(1.37,2.63,h+1.52,.802,.715,.15,fire)
                    for floor in range(floors):
                        z=1.293+2.85*floor
                        for q in (-1,1):
                            u=1.135*q
                            wall(u,-.142,z,1.276,2.127,milk)
                            wall(u,-.154,z,.986,1.902,navy)
                            wall(u,-.163,z-.4,.859,.928,clr)
                            box(u,-.149,z-1.026,1.388,.406,.127,milk)
                            wall(u,-.174,z,.054,1.907,milk)
                            wall(u,-.176,z,.98,.054,milk)
                            for s in (-1,1):
                                box(u+s*.827,-.143,z,.38,.068,1.991,clr)
                                for k in range(5):wall(u+s*.827,-.185,z-.72+k*.338,.316,.072,night)
                        if floor==0:canopy(0,-.13,z+1.281,4.21,clr)
                        elif not (floor+j)%2:
                            box(0,-.44,z-1.074,4.238,1,.173,milk)
                            rail(0,-.89,z-.99,4.143,h=.766,bars=14)
                            pot(1.72,-.574,z-.98,.86,True)
                    umbrella(1,-2.63,0,1.07,clr)
            for j in range(3):
                x=-11+9*j
                pennants((x,0,4.33),(x+8.99,0,4.33),18,.97)
        for k in range(19):
            x=sign*r.uniform(21,46); y=-41+k*4.77
            h=r.uniform(12,21)
            box(x,y,sea+h*.5,8,7.23,h,r.choice([milk,sand,stone,'E98D6A']))
            box(x,y,sea+h,8.35,7.49,.47,tile)
            box(x+1.6,y-.74,sea+h+.46,2.24,2.32,1.53,milk)
            box(x+1.6,y-.74,sea+h+1.28,2.41,2.5,.22,fire)
            for axis in (0,1,2,3):
                with local((x,y,sea+h),axis*pi/2):
                    d=3.615 if axis%2==0 else 4
                    for j in range(4):
                        for k in (-1,0,1):
                            wall(k*2.223,-d-.03,-2.36-j*2.81,1.02,1.56,shade)
                            wall(k*2.223,-d-.06,-3.15-j*2.81,1.35,.18,milk)
                            wall(k*2.223,-d-.09,-2.33-j*2.81,.074,1.58,sand)
def gulls():
    # Silhouettes des mouettes en vol au-dessus des voiliers.
    for sign in (-1,1):
        for i in range(13):
            x=r.uniform(-18,10)
            y=sign*r.uniform(24,41)
            z=4.2+sin(x*.63)*1.74+r.random()*4.23
            with local((x,y,z),r.uniform(-.75,.75)):
                for side in (-1,1):
                    H=.29*sin(i*1.67)
                    mesh([(0,-.135,0),(0,.213,0),(.38*side,.093,.162),(.45*side,-.125,.162),(.931*side,-.074,H)],
                         [(0,1,2,3),(3,2,4)],white)
def water():
    plate(0,0,sea,340,340,'128DAF')
    disk(0,0,sea+.008,49,'14AAC0',48)
    disk(0,0,sea+.017,27,'23C6C9',52)
    for j in range(710):
        x=r.uniform(-43,43);y=r.uniform(-42,42)
        if abs(x)<10 and abs(y)<10:continue
        L=r.uniform(.31,2.96)
        line((x,y),(x+L,y+.1*L),sea+.032+r.random()*.04,r.uniform(.026,.149),r.choice(['44CCCC','63DFCF','1DA9B3','C6FFF6','4BCFD4']))
    for s in (-1,1):
        for j in range(6):
            boat(-16+5.88*j,s*r.uniform(16,24)+(6 if j>3 and s>0 else 0),sea,r.uniform(2.6,4.54),r.uniform(-1.6,1.37),[coral,blue,yellow,teal][j%4])
        for j in range(16):
            x=r.uniform(-57,57);y=s*r.uniform(52,88)
            R=r.uniform(5,16);h=r.uniform(9.33,23)
            cyl(x,y,sea+h*.5-2,R,h,r.choice(['69A8C6','71BCD5','90D1DF']),r.randint(5,8),R*.36)
ground()
skirt()
phare()
terrace()
village()
water()
gulls()

def linear(code):
    return [((int(code[i:i+2],16)/255+.055)/1.055)**2.4 for i in [0,2,4]]+[1]
total=0
for code,(verts,faces) in groups.items():
    m=bpy.data.materials.new(code)
    m.use_nodes=True
    col=linear(code)
    m.diffuse_color=col
    m.use_backface_culling=False
    sh=m.node_tree.nodes.get('Principled BSDF')
    sh.inputs['Base Color'].default_value=col
    sh.inputs['Roughness'].default_value=.73
    if code.endswith('!'):
        sh.inputs['Emission Color'].default_value=col
        sh.inputs['Emission Strength'].default_value=1.3
    geo=bpy.data.meshes.new(code)
    geo.from_pydata(verts,[],faces)
    geo.update()
    geo.materials.append(m)
    obj=bpy.data.objects.new('Corniche·'+code,geo)
    sc.collection.objects.link(obj)
    total+=sum(len(f)-2 for f in faces)
print('BATCHES',len(groups),'TRIS',total)
def view(label,eye,target,fov):return dict(label=label,eye=eye,target=target,fov=fov)
views=[
    view('Vue générale',[-11,-15,13],[0,0,1],42),
    view('Départ orange',[-6.6,0,1.65],[1,.2,1.54],63),
    view('Sous les arcades',[-4.6,2.14,1.65],[4,2.14,1.48],66),
    view('Belvédère',[-3.6,2.42,4.62],[3,-1.12,1.72],60),
    view('Le phare',[-1.28,-2.14,1.65],[9.5,15,4.75],63),
    view('La jetée',[1.24,-16,6.75],[0,0,2.86],45),
]
portals=[dict(label='Quai nord' if s==1 else 'Quai sud',a=[-5.98*s,2.16*s,.031],b=[-3.64*s,2.43*s,3.001]) for s in (1,-1)]
shot=[[-6.1,-.9,1.5],[-4.86,-1.1,2.98],[-3.6,-1.3,4.11],[-2.35,-1.5,4.91],[-1.1,-1.7,5.39],[.15,-1.9,5.59],[1.40,-2.1,5.41],[2.65,-2.3,4.85],[3.46,-2.43,4.25]]
(out/'corniche.json').write_text(json.dumps(dict(views=views,portals=portals,shot=shot,levels=[0,2.97]),ensure_ascii=False,indent=2),encoding='utf-8')
cam=bpy.data.cameras.new('Régate')
obj=bpy.data.objects.new('Caméra',cam)
sc.collection.objects.link(obj)
sc.camera=obj
def switch(i):
    v=views[i]
    obj.location=v['eye']
    obj.rotation_euler=(V(v['target'])-V(v['eye'])).to_track_quat('-Z','Y').to_euler()
    cam.sensor_fit='VERTICAL'
    cam.lens=cam.sensor_height/(2*math.tan(math.radians(v['fov']/2)))
switch(0)
sc.world=bpy.data.worlds.new('Azur')
sc.world.use_nodes=True
bg=sc.world.node_tree.nodes['Background']
bg.inputs[0].default_value=(.51,.76,1,1)
bg.inputs[1].default_value=.981
lamp=bpy.data.lights.new('Midi','SUN')
lamp.energy=3.35
lamp.color=(1,.904,.78)
lamp.angle=.079
sunobj=bpy.data.objects.new('Soleil',lamp)
sc.collection.objects.link(sunobj)
sunobj.location=(-8,-11,19)
sunobj.rotation_euler=V((8,11,-19)).to_track_quat('-Z','Y').to_euler()
sc.cycles.samples=6
sc.cycles.use_denoising=True
sc.render.resolution_x=1920
sc.render.resolution_y=1080
sc.render.resolution_percentage=100
sc.view_settings.view_transform='Khronos PBR Neutral'
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(out/'corniche.blend'))
bpy.ops.export_scene.gltf(filepath=str(out/'corniche.glb'),export_format='GLB',export_lights=False,export_cameras=False,export_yup=True)
if '--preview' in sys.argv:
    import tempfile
    sc.render.resolution_percentage=50
    sc.cycles.samples=3
    for i in (0,1,2,3,4,5):
        switch(i)
        sc.render.filepath=str(Path(tempfile.gettempdir())/f'corniche-check-{i}.png')
        bpy.ops.render.render(write_still=True)
