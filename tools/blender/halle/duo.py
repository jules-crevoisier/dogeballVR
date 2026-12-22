"""Halle 10 • Relais & Sillage. Blender 4.3 / Python + NumPy. Unités en mètres, avant sur +Y."""
from pathlib import Path
import bpy,bmesh,numpy as np,os,math,sys
sys.path.insert(0,str(Path(__file__).parent))
import textile, equipement, types
def ctx():return types.SimpleNamespace(**globals())
logos=textile.motifs()
from mathutils import Vector as V, Matrix as M
from math import sin,cos,pi,tau,sqrt,copysign
from contextlib import contextmanager
ROOT=Path(__file__).resolve().parents[3]
OUT=Path(os.environ.get("H10OUT",ROOT/".scratch"/"Duo"))
OUT.mkdir(exist_ok=True,parents=True)
def R(a,axis='Z'):return M.Rotation(a,4,axis)
@contextmanager
def local(p=(0,0,0),r=None):
    global xf
    prev=xf
    xf=xf@M.Translation(p)
    if r is not None:xf=xf@(R(r) if isinstance(r,(int,float)) else r)
    try:yield
    finally:xf=prev
def bone(x):
    global group
    group=x
def sp(x,n):return copysign(abs(x)**n,x)
def mesh(points,fs,m):
    start=len(verts)
    verts.extend([xf@V(p) for p in points])
    groups.extend([group]*len(points))
    faces.extend(tuple(start+i for i in f) for f in fs)
    colors.extend([m]*len(fs))
def loft(rows,m,caps=True,wrap=True):
    n=len(rows[0]);f=[]
    for i in range(len(rows)-1):
        for j in range(n if wrap else n-1):
            a=i*n+j;b=i*n+(j+1)%n;f.append((a,b,b+n,a+n))
    if caps:f.extend([tuple(reversed(range(n))),tuple(range((len(rows)-1)*n,len(rows)*n))])
    mesh([p for row in rows for p in row],f,m)
def skin(rows,m,n=20,e=.88,fabric=0):
    # z, largeur, profondeur, décalage y, décalage x
    if light:n=max(6,int(n*.67))
    def point(row,t):
        z,w,h,y,x=(*row,0,0)[:5]
        q=fabric*(.45*sin(5*t+z*28)+.15*sin(11*t+z*37)+.33*sin(7*t-z*20))
        return x+(w+q)*sp(sin(t),e),y+(h+q)*sp(cos(t),e),z+fabric*(sin(t*3+z*20)+.35*sin(t*7-z*12))
    loft([[point(row,j*tau/n) for j in range(n)] for row in rows],m)
def box(p,d,m,b=.002,k=.001):
    if light or k==0:
        w,h,t=[i*.5 for i in d]
        loft([[(p[0]+x,p[1]+y,p[2]+z) for x,y in [(-w,-h),(w,-h),(w,h),(-w,h)]] for z in (-t,t)],m)
        return
    w,h,t=[i/2 for i in d];e=min(k,w*.33,h*.33,t*.64);b=min(b,w*.82,h*.82)
    def row(z,l):
        a=w-l;c=h-l;r=max(.00001,b-l*.45)
        return [(p[0]+x,p[1]+y,p[2]+z) for x,y in [(-a+r,-c),(a-r,-c),(a,-c+r),(a,c-r),(a-r,c),(-a+r,c),(-a,c-r),(-a,-c+r)]]
    loft([row(-t,0),row(t,0)] if e<=.0003 else [row(-t,e),row(e-t,0),row(t-e,0),row(t,e)],m)
def tube(p,q,r,m,n=8,r2=None):
    d=V(q)-V(p)
    if d.length<.00001:return
    with local(p,d.to_track_quat('Z','Y').to_matrix().to_4x4()):
        skin([(0,r,r),(d.length,r2 or r,r2 or r)],m,n,1.)
def wire(pts,r,m,n=6,loop=False):
    if light:n=max(4,n-2)
    vs=[V(a) for a in pts];rows=[];b=None
    for i,v in enumerate(vs):
        f=(vs[(i+1)%len(vs) if loop else min(len(vs)-1,i+1)]-vs[i-1 if loop or i else 0]).normalized()
        a=f.cross(b if b is not None else (V((0,0,1)) if abs(f.z)<.92 else V((0,1,0)))).normalized();b=a.cross(f).normalized()
        rows.append([v+r*(a*sin(j*tau/n)+b*cos(j*tau/n)) for j in range(n)])
    loft(rows+[rows[0]] if loop else rows,m,not loop)
def disc(p,axis,r,h,m,n=16):
    with local(p,V(axis).normalized().to_track_quat('Z','Y').to_matrix().to_4x4()):
        if light:
            skin([(-h/2,r,r),(h/2,r,r)],m,n,1.);return
        d=min(r*.13,h*.23)
        skin([(-h/2,r-d,r-d),(-h/2+d,r,r),(h/2-d,r,r),(h/2,r-d,r-d)],m,n,1.)
def ring(p,axis,r,th,m,n=20):
    with local(p,V(axis).normalized().to_track_quat('Z','Y').to_matrix().to_4x4()):
        wire([(r*cos(i*tau/n),r*sin(i*tau/n),0) for i in range(n)],th,m,6,True)
def ob(p,sz,m,n=12):
    x,y,z=sz
    if light and n<16:
        with local(p):skin([(z*sin(j*pi/6),x*cos(j*pi/6),y*cos(j*pi/6)) for j in range(-2,3)],m,n,1.)
        return
    with local(p):skin([(z*sin(j*pi/8),x*cos(j*pi/8),y*cos(j*pi/8)) for j in range(-3,4)],m,n,1.)
def panel(path,y,d,m,b=.002):
    # Capot chanfreiné, courbé selon une fonction de la surface (x,z).
    cx=sum(x for x,z in path)/len(path);cz=sum(z for x,z in path)/len(path)
    w=max(x for x,z in path)-min(x for x,z in path)
    h=max(z for x,z in path)-min(z for x,z in path)
    def layer(inset,t):
        out=[]
        for x,z in path:
            a=x+(cx-x)*inset*2/w;c=z+(cz-z)*inset*2/h
            out.append((a,(y(a,c) if callable(y) else y)+t,c))
        return out
    e=min(b,abs(d)*.39,w*.12,h*.12)
    loft([layer(e,0),layer(0,e),layer(0,d-e),layer(e,d)] if e>.00015 else [layer(0,0),layer(0,d)],m)
def screw(p,axis=(0,1,0),r=.004):
    disc(p,axis,r,.0027,'Steel',8);disc(V(p)+V(axis)*.0015,axis,r*.52,.001,'Coal',6)
def strap(p,q,width,depth,m):
    v=V(q)-V(p)
    with local((V(p)+V(q))*.5,v.to_track_quat('Z','Y').to_matrix().to_4x4()):box((0,0,0),(width,depth,v.length),m,.001,0)
def rigging():
    ar=bpy.data.armatures.new('H10_47');rig=bpy.data.objects.new(name,ar)
    bpy.context.collection.objects.link(rig);bpy.context.view_layer.objects.active=rig
    bpy.ops.object.mode_set(mode='EDIT')
    def joint(name,a,b,parent=None):
        j=ar.edit_bones.new(name);j.head=a;j.tail=b
        if parent:j.parent=ar.edit_bones[parent]
    joint('root',(0,0,0),(0,0,.2))
    joint('pelvis',(0,0,.94),(0,0,1.43),'root')
    joint('chest',(0,0,1.11),(0,0,1.43),'pelvis')
    joint('neck_01',(0,0,1.43),(0,0,1.555),'chest')
    joint('Head',(0,0,1.555),(0,0,1.81),'neck_01')
    for s,k in sides:
        x=shoulder*s
        joint('upperarm_'+k,(x,0,1.408),(x,0,1.099),'chest')
        joint('lowerarm_'+k,(x,0,1.099),(x,0,.805),'upperarm_'+k)
        joint('hand_'+k,(x,0,.805),(x,0,.647),'lowerarm_'+k)
        equipement.hand_bones(joint,s,k,(x,0,.805))
        x=.106*s
        joint('thigh_'+k,(x,0,.933),(x,0,.513),'pelvis')
        joint('calf_'+k,(x,0,.513),(x,0,.103),'thigh_'+k)
        joint('foot_'+k,(x,0,.103),(x,.15,.103),'calf_'+k)
    bpy.ops.object.mode_set(mode='OBJECT')
    return rig
sides=[(-1,'l'),(1,'r')]

def polar(r,t,y):return (r*sin(t),y,r*cos(t))
def hoop(axispath,levels,m):
    rows=[[axispath(r,i,y) for i in range(N)] for r,y in levels]
    loft(rows+[rows[0]],m,False)
def clock():
    global N
    bone('neck_01')
    skin([(1.423,.05,.055),(1.485,.044,.05),(1.52,.038,.041),(1.577,.05,.051)],'Knit',16)
    for s,k in sides:
        tube((s*.02,.042,1.45),(s*.034,.026,1.583),.006,'Bone')
    for j in range(7):
        disc((0,0,1.485+j*.011),(0,0,1),.048-j*.00036,.005,'Ink',12)
    bone('Head')
    with local((0,.027,1.651 if not blue else 1.655)):
        N=48 if not light else 32
        if blue:
            # Rounded, open triangular shell. One corner faces the ground.
            n=7 if not light else 5
            N=n*3
            def path(r,j,y):
                a=pi+tau*(j//n)/3
                t=a-pi/3+tau/3*(j%n)/(n-1)
                return (1.24*(.108*sin(a)+(r-.092)*sin(t)),y,.016+.108*cos(a)+(r-.092)*cos(t))
            inner=.096;outer=.125
        else:
            def path(r,j,y):return polar(r,tau*j/N,y)
            inner=.087;outer=.125
        hoop(path,[(inner,-.028),(inner+.004,-.043),(outer-.005,-.043),(outer,-.036),(outer,.03),(outer-.005,.037),(inner+.005,.037),(inner,.029)],'Bone')
        hoop(path,[(inner+.002,-.032),(inner-.003,-.029),(inner-.003,.026),(inner+.002,.03)],'Ink')
        for side in (-1,1):
            wire([path(outer-.005,t,.037*side) for t in range(N)],.00175,'Team' if blue else 'Brass',6,True)
        if not blue:
            for j in range(60):
                if light and j%5 in (1,3):continue
                with local(r=R(j*tau/60,'Y')):
                    box((0,.037,.113 if j%5 else .109),(.00155 if j%5 else .0031,.002,.009 if j%5 else .017),'Ink',.0002,0)
            for j in range(20):
                with local(r=R(j*tau/20,'Y')):
                    box((0,0,.082),(.018,.056,.008),'Gun',.001,0)
                    if j%2==0:
                        disc((0,0,.125),(0,0,1),.006,.004,'Brass',10)
                        if not light:screw((0,0,.127),(0,0,1),.0035)
            if not light:
                ring((0,-.015,0),(0,1,0),.125,.0013,'Brass',48)
        else:
            for s,k in sides:
                # The two swept rails recede behind the temples.
                with local((s*.124,-.026,.07),R(s*.25)):
                    for j in range(2):
                        with local((0,0,-.025*j),R(-.12-.1*j,'X')):
                            tube((0,.004,0),(0,-.153+j*.031,.009),.018,'Team',12,.007)
                            tube((0,-.153+j*.031,.009),(0,-.169+j*.031,.011),.007,'Team',10,.002)
                for j in range(8):
                    with local((s*(.035+j*.011),0,-.047+j*.015),R(s*.642,'Y')):
                        box((0,0,0),(.014,.057,.01),'Gun',.002,0)
            for a in [pi,pi/3,5*pi/3]:
                p=V((.141*sin(a),.038,.016+.114*cos(a)))
                disc(p,(0,1,0),.011,.005,'Brass',12)
                screw(p+V((0,.004,0)),r=.007)
        # One floating optical system.
        eye=.034 if blue else .028
        with local((0,.015,0 if not blue else .012)):
            ob((0,0,0),(eye,eye,eye),'Eye',24)
            disc((0,eye*.94,0),(0,1,0),.018,.005,'Iris' if blue else 'Brass',20)
            disc((0,eye*1.034,0),(0,1,0),.012,.003,'Optic',20)
            ob((-.004,eye*1.093,.005),(.0032,.0023,.0032),'White',9)
            if blue:
                with local(r=R(.13,'Y')):
                    skin([(.007,.033,.033),(.015,.031,.031),(.027,.022,.022),(.035,.008,.008)],'Team',20,.98)
                    disc((0,0,.008),(0,0,1),.033,.003,'Ink',24)
def cloth(points,uv,n,fabric):
    h,w,_=points.shape
    start=len(verts)
    fs=[]
    for i in range(h-1):
        for j in range(w-1):
            if w==2*(n+1) and j==n:continue
            k=i*w+j
            fs.append((k,k+w,k+w+1,k+1))
    mesh(points.reshape(-1,3),fs,fabric)
    for i,t in enumerate(uv.reshape(-1,2)):tailoring[start+i]=tuple(t)

def bind(a,b,m):
    # Biais rapporté sur le bord libre de la pièce.
    loft([a,b],m,False,False)

def vest():
    x,uv,n,slit=textile.jersey(light,blue)
    cloth(x,uv,n,'Jersey')
    lip=list(x[0,:n])+list(x[0,n+1:2*n+1])
    neck=list(x[-1,:n])+list(x[-1,n+1:2*n+1])
    wire(lip,.0033,'TeamFabric',6,True)
    wire(neck,.0069,'TeamFabric',7,True)
    wire([p*(.93,.93,1.)+(0,0,.001) for p in neck],.0032,'White' if blue else 'Ink',6,True)
    # Retour de matière pour que l'ourlet soit visible en contre-plongée.
    loft([lip,[p*(.94,.94,1)+(0,0,.006) for p in lip],[p*(.84,.85,1)+(0,0,.021) for p in lip]],'Lining',False)
    first,last=np.where(slit)[0][[0,-1]]
    for j in [n,2*n+1]:
        k=(j+1)%(2*n+2)
        loop=[*x[first-1:last+2,j],*x[last:first-1:-1,k]]
        wire(loop,.0058,'TeamFabric',7,True)
        wire([p*(.969,.966,1) for p in loop],.0038,'White' if blue else 'Piping',6,True)
        wire([p*(1.008,1.008,1) for p in x[:first,j]],.0019,'Lining',5)

def short_leg(s):
    x,uv,n,slit=textile.trunks(light,blue,s)
    cloth(x,uv,n,'Shorts')
    seam=np.where(slit)[0][-1]+1
    lip=list(x[0])
    wire(lip,.0026,'Shorts',6)
    underside=[p*(.975,.978,1.)+(0,0,.004) for p in lip]
    bind(lip,underside,'Lining')
    bind(underside,[p*(.96,.955,1.)+(0,0,.022) for p in lip],'Lining')
    for j,k in [(0,1),(n,n-1)]:
        a=x[:seam+1,j]
        b=a*.44+x[:seam+1,k]*.56
        if blue:b=a*.08+x[:seam+1,k]*.92
        a=a*(1.015,1.015,1)
        b=b*(1.016,1.016,1)
        bind(a,b,'TeamFabric' if blue else 'White')
        wire(a,.0027,'White',6)
    wire(x[seam:seam+3,0]*(1.009,1.009,1),.0018,'Lining',5)

def torso():
    bone('pelvis')
    skin([(.886,.066,.059),(.935,.114,.074),(.982,.122,.089),(1.071,.103,.08),(1.14,.11,.087),(1.212,.129,.094)],'Knit',22,.93)
    for s,k in sides:
        wire([(s*.11,.013,1.038),(s*.098,.029,1.079),(s*.089,.045,1.108),(s*.06,.07,1.133),(s*.012,.086,1.15)],.002,'Piping')
    skin([(.838,.059,.059),(.894,.127,.094),(.968,.125,.088),(1.004,.127,.089)],'Shorts',24,.94)
    skin([(.982,.163,.114),(.993,.162,.116),(1.001,.155,.112),(1.028,.138,.101),(1.033,.134,.097)],'Shorts',22,.87)
    skin([(1.019,.145,.105),(1.022,.144,.105)],'Lining',24,.87)
    bone('chest')
    skin([(1.074,.095,.073),(1.151,.117,.088),(1.264,.143,.098),(1.342,.152,.096),(1.408,.139,.069),(1.442,.081,.052),(1.479,.051,.041)],'Knit',24,.98)
    vest()

def spring(top,bottom,r,width,turns):
    tube(top,bottom,r*.58,'Gun',12)
    if light:
        def helix(i):
            a=i*tau/6
            return V(top).lerp(V(bottom),i/(turns*6))+V((r*sin(a),r*cos(a),0))
        wire([helix(i) for i in range(turns*6+1)],width,'Steel',6)
    else:
        def point(t):
            a=t*tau*turns
            return V(top).lerp(V(bottom),t)+V((r*sin(a),r*cos(a),0))
        wire([point(i/(turns*10)) for i in range(1+turns*10)],width,'Steel',7)
def arms():
    for s,k in sides:
        x=shoulder*s
        bone('upperarm_'+k)
        with local((x,0,1.408)):
            skin([(-.314,.038,.041),(-.28,.045,.045),(-.234,.049,.051),(-.173,.058,.068),(-.116,.052,.055),(-.083,.053,.058),(-.036,.07,.073),(.006,.07,.072),(.034,.051,.056),(.051,.028,.029)],'Knit',20,.98)
            # Coutures thermocollées des faisceaux de l'épaule et du biceps.
            for sign in (-1,1):
                wire([(s*.037,.047*sign,.03),(s*.058,.045*sign,-.018),
                      (s*.047,.039*sign,-.069),(s*.012,.056*sign,-.119),
                      (-s*.007,.068*sign,-.175),(-s*.012,.052*sign,-.229)],.0037,'Ink',6)
                wire([(s*.057,.034*sign,-.055),(s*.048,.02*sign,-.102),
                      (s*.054,.025*sign,-.156),(s*.037,.044*sign,-.207),
                      (s*.008,.05*sign,-.245)],.0025,'Gun',5)
            skin([(-.277,.05,.052),(-.265,.051,.053)],'Piping',14,.98)
            with local((s*.005,0,-.309)):
                disc((0,0,0),(s,0,0),.044,.092,'Gun',14)
                disc((s*.046,0,0),(s,0,0),.036,.012,'Team',16)
                disc((s*.054,0,0),(s,0,0),.021,.008,'Steel',12)
        bone('lowerarm_'+k)
        with local((x,0,1.099)):
            # Manchette creuse : arc externe et suspension visible.
            skin([(-.292,.028,.034,0,-s*.005),(-.222,.031,.033,0,-s*.015),(-.143,.029,.035,0,-s*.024),(-.087,.036,.042,0,-s*.022),(-.031,.04,.05),(.002,.035,.038)],'Knit',16,.98)
            disc((0,0,-.274),(0,0,1),.041,.033,'Team',14)
            disc((0,0,-.294),(0,0,1),.038,.009,'Brass',14)
            disc((0,0,-.302),(0,0,1),.034,.009,'Ink',14)
            for h in [-1,1]:
                with local(r=h*1.1):
                    box((0,.039,-.276),(.023,.007,.012),'Piping',.003)
                    screw((0,.043,-.276),r=.004)
            if not blue:
                # The outer edge bows away from the straight central strut.
                with local(r=-s*.51):
                    rows=[]
                    for j in range(15):
                        u=j/14
                        t=.014+.012*abs(u-.5)*2
                        b=.043+.014*abs(u-.5)*2
                        offset=.016+.104*(sin(pi*u)**.8)
                        rows.append([(s*(offset+t*sp(sin(i*tau/10),.69)),b*sp(cos(i*tau/10),.78),-.022-.253*u) for i in range(10)])
                    loft(rows,'Team')
                    spring((s*.039,0,-.05),(s*.039,0,-.25),.018,.0046,9)
                    for z in (-.032,-.263):
                        disc((s*.031,0,z),(0,1,0),.035,.105,'Team',16)
                        disc((s*.031,.054,z),(0,1,0),.02,.008,'Brass',12)
                        screw((s*.031,.059,z),r=.011)
                    for j in range(2):
                        wire([(s*(.035+.103*sin(pi*u)**.8),(.014 if j else -.014),-.022-.253*u) for u in [.12,.2,.3,.4,.5,.6,.7,.8,.88]],.0015,'White')
            else:
                with local((s*.04,.02,-.137),R(-s*1.035)):
                    # Three vanes turn about a mechanism whose axle is normal to the wrist.
                    def ovalring(a,b,r,offset,mat):
                        n=32 if not light else 20
                        wire([(a*sin(t*tau/n),offset,b*cos(t*tau/n)) for t in range(n)],r,mat,9,True)
                    ovalring(.069,.116,.014,.006,'Team')
                    ovalring(.06,.104,.005,.006,'Steel')
                    if not light:
                        for j in range(28):
                            t=tau*j/28
                            ob((.054*sin(t),.007,.098*cos(t)),(.007,.007,.007),'Brass' if j%4==0 else 'Steel',8)
                    for a in range(3):
                        t=tau*a/3
                        u=V((.059*sin(t),.013,.105*cos(t)))
                        tube((0,.024,0),u,.018,'Steel',10,.011)
                        tube((0,.024,0),u+V((.001,.009,0)),.005,'Bone',8,.004)
                    disc((0,.014,0),(0,1,0),.033,.049,'Gun')
                    disc((0,.042,0),(0,1,0),.023,.01,'Steel')
                    screw((0,.048,0),r=.012)
                    for z in [-.102,.1]:box((0,-.023,z),(.042,.056,.031),'Gun',.006)
        with local((x,0,.805)):
            equipement.glove(ctx(),s,k,lod,blue)

def legs():
    for s,k in sides:
        x=s*.106
        bone('thigh_'+k)
        with local((x,0,.933)):
            skin([(-.443,.042,.054),(-.416,.052,.061),(-.356,.054,.064),(-.277,.069,.084,.013),(-.189,.081,.094,.009),(-.117,.074,.082),(-.067,.061,.067,0,-s*.014),(-.029,.049,.052,0,-s*.018),(.007,.04,.043,0,-s*.021)],'Knit',20,.89)
            short_leg(s)
            for sign in (-1,1):
                wire([(s*.079,.032*sign+.009,-.189),(s*.06,.047*sign+.013,-.277),
                      (s*.034,.054*sign,-.356),(s*.009,.062*sign,-.416)],.0032,'Piping' if not blue or sign>0 else 'Shorts',5)


        bone('calf_'+k)
        with local((x,0,.513)):
            ob((0,0,0),(.053,.06,.053),'Knit',14)
            skin([(-.403,.03,.032),(-.329,.027,.032,-.012),(-.275,.032,.041,-.022),(-.205,.038,.051,-.025),(-.121,.044,.06,-.015),(-.06,.049,.058),(.016,.043,.053)],'Knit',16)
            # Coque enveloppante. La fente elliptique ne traverse que le flanc externe.
            shell=[]
            sections=(32,23,13)[lod]
            count=(20,16,12)[lod]
            for i in range(count+1):
                v=i/count
                rise=sin(pi*min(1,v*1.52))**1.15
                gap=.594*rise
                row=[]
                for j in range(sections+1):
                    t=s*pi*.463+gap+(tau-2*gap)*j/sections
                    w=.049+.023*rise-.023*v+.0067*v**5
                    d=.065+.029*rise-.033*v+.005*v**5
                    z=.019-.402*v-.066*max(0,cos(t))**2*(1-v)**6-.024*max(0,-cos(t))*(1-v)**4
                    row.append((w*sin(t),d*cos(t)-.017*rise,z))
                shell.append(row)
            loft(shell,'Bone',False,False)
            for j in [0,-1]:
                wire([p[j] for p in shell[1:int(count*.694)+1]],.0026,'Brass',5)
            wire(shell[0][:-1],.0023,'Piping',6,True)
            for k0 in [-1,1]:
                # Nervures latérales de la guêtre, vis noyées sur les deux lèvres.
                ix=2 if k0==1 else -3
                wire([V(row[ix])*1.007 for row in shell[:int(count*.875)]],.00155,'Piping',5)
                for j0 in (2,int(count*.57)):
                    origin=V(shell[j0][ix])
                    axis=V((origin.x,origin.y+.011,0)).normalized()
                    disc(origin,axis,.0045,.003,'Brass',10)
                    disc(origin+axis*.002,axis,.0025,.001,'Gun',8)
            spring((s*.047,-.004,-.027),(s*.039,-.013,-.225),.0137,.0049,9)
            disc((0,0,-.384),(0,0,1),.04,.02,'Steel',23)
            if lod!=2:
                disc((0,0,-.372),(0,0,1),.0402,.006,'Gun',24)
                disc((0,0,-.401),(0,0,1),.044,.003,'Bone',24)
            disc((0,0,-.397),(0,0,1),.043,.021,'Team',24)
        bone('foot_'+k)
        with local((x,0,.103)):
            equipement.shoe(ctx(),s,blue,lod)

def palette():
    team='174ed2' if blue else 'f64911'
    return {
        'Glove':('1a2030',.045,.56,1),'Palm':('393945',.053,.64,1),
        'Sneaker':('174abc' if blue else 'ed3a0f',.02,.76,1),
        'Skin':('1942c7' if blue else 'f5481a',.053,.42,2),
        'Fox':('122360' if blue else '931f0c',.06,.5,2),
        'Foam':('ffefd3',.01,.57,1),'Lace':('79dbff' if blue else 'fff0cd',.0,.62,1),
        'Tread':('151b25',.03,.51,1),'Sky':('6be3ff',.05,.44,1),'Umber':('754420',.04,.52,1),
        'Team':(team,.26,.25,2),'TeamFabric':(team,.02,.57,1),'Eye':('1163fa' if blue else 'ff6608',.22,.19,0),
        'Gun':('46464d',.56,.36,2),'Coal':('131519',.22,.59,0),'Ink':('181d2b',.18,.39,0),
        'Steel':('aaa298',.73,.31,2),'Brass':('ac8152',.69,.32,2),
        'Shorts':('182446' if blue else '193cb4',0,.76,1),'Knit':('17213a',.11,.7,1),
        'Piping':('bdad95',.12,.46,0),'Gum':('b8793b',.02,.52,0),'Rubber':('2b292a',.02,.61,1),
        'Bone':('f6e1ba',.24,.31,2),'White':('fff2da',0,.66,1),'Jersey':(team,0,.81,1),'Lining':('141429',0,.72,1),'Iris':('028fe5',.13,.14,0),'Optic':('060913',.37,.11,0)}
def linear(h):
    return tuple(((int(h[i:i+2],16)/255+.055)/1.055)**2.4 for i in [0,2,4])+(1,)
def materials():
    out={}
    rng=np.random.default_rng(42)
    n=512
    Y,X=np.mgrid[0:n,0:n]
    def noise(k):
        a=rng.standard_normal((k,k))
        x=X*k/n;y=Y*k/n
        i=x.astype(int);j=y.astype(int)
        u=x-i;v=y-j
        t=(i+1)%k;s=(j+1)%k
        return (a[j,i]*(1-u)+a[j,t]*u)*(1-v)+(a[s,i]*(1-u)+a[s,t]*u)*v
    stain=.68*noise(9)+.44*noise(25)+.38*noise(64)+.25*noise(127)
    weave=(np.sin(X*pi*.87)*np.cos(Y*pi*.74)+np.sin((X+Y)*pi*.63))*.52
    grain=rng.standard_normal((n,n))
    scuff=np.zeros_like(grain)
    for j in range(255):
        t=rng.random()*tau
        i=np.arange(int(rng.uniform(3,53)))
        scuff[(int(rng.random()*n)+(i*sin(t)).astype(int))%n,(int(rng.random()*n)+(i*cos(t)).astype(int))%n]=rng.random()*rng.random()
    textile=.96+.025*stain+.14*weave+.04*grain+.021*noise(227)-.23*((X%7<2)&(Y%7<2))
    metal=.97+.027*stain+.013*grain+.13*scuff+.012*noise(112)
    def tex(name,arr,colour=True):
        a=bpy.data.images.new(name,n,n,alpha=False)
        if not colour:a.colorspace_settings.name='Non-Color'
        f=np.ones((n,n,4),dtype=np.float32);f[:,:,:3]=np.clip(arr,0,1)
        a.pixels.foreach_set(f.ravel());a.update();a.pack()
        return a
    def normal(arr,weight):
        a=np.stack([(np.roll(arr,1,1)-arr)*weight,(np.roll(arr,1,0)-arr)*weight,np.ones_like(arr)],axis=-1)
        return a/np.linalg.norm(a,axis=-1)[:,:,None]*.5+.5
    nm={1:tex('Trame',normal(textile,.75),False),2:tex('Grain',normal(metal,.64),False)}
    colorspec=palette()
    for name in sorted(set(colors)):
        shade,met,rough,kind=colorspec[name];m=bpy.data.materials.new(name);m.use_nodes=True
        nt=m.node_tree;nd=nt.nodes;link=nt.links.new
        p=nd.get('Principled BSDF');m.diffuse_color=p.inputs['Base Color'].default_value=linear(shade)
        p.inputs['Roughness'].default_value=rough;p.inputs['Metallic'].default_value=met
        if name in ('Eye','Optic'):p.inputs['Coat Weight'].default_value=.58;p.inputs['Coat Roughness'].default_value=.12
        if name=='Eye':
            p.inputs['Emission Color'].default_value=linear(shade);p.inputs['Emission Strength'].default_value=.18
        if name=='Jersey':
            ink=logos[:,:,int(blue),None]
            a=np.array([int(shade[j:j+2],16)/255 for j in [0,2,4]])*(1-ink)+ink*np.array([1.,.945,.794])
            a*=logos[:,:,2:3]*.84+.16
            n=1024
            def atlas(title,rgb,raw=False):
                img=bpy.data.images.new(title,1024,512,alpha=False)
                if raw:img.colorspace_settings.name='Non-Color'
                rgba=np.ones((512,1024,4),dtype=np.float32)
                rgba[:,:,:3]=np.clip(rgb,0,1)
                img.pixels.foreach_set(rgba.ravel());img.update();img.pack()
                return img
            base=nd.new('ShaderNodeTexImage');base.image=atlas('Serigraphie',a)
            link(base.outputs['Color'],p.inputs['Base Color'])
            bump=nd.new('ShaderNodeTexImage');bump.image=atlas('Pique',normal(logos[:,:,2],.54),True)
            nmnode=nd.new('ShaderNodeNormalMap')
            link(bump.outputs['Color'],nmnode.inputs['Color']);link(nmnode.outputs['Normal'],p.inputs['Normal'])
            n=512
        elif kind:
            base=nd.new('ShaderNodeTexImage');base.location=(-530,320)
            col=np.array([int(shade[j:j+2],16)/255 for j in [0,2,4]])
            a=(textile if kind==1 else metal)[:,:,None]*col
            if name=='Knit':a*=.98+.34*np.cos(X[:,:,None]*.65+Y[:,:,None]*.13)
            if name=='TeamFabric':a*=1.-.49*((X%9<3)&(Y%9<3))[:,:,None]
            if kind==2:a+=scuff[:,:,None]*.16
            base.image=tex(name+'_base',a)
            link(base.outputs['Color'],p.inputs['Base Color'])
            bump=nd.new('ShaderNodeTexImage');bump.location=(-790,-90);bump.image=nm[kind]
            normalmap=nd.new('ShaderNodeNormalMap');normalmap.location=(-435,-90)
            link(bump.outputs['Color'],normalmap.inputs['Color']);link(normalmap.outputs['Normal'],p.inputs['Normal'])
        out[name]=m
    return out
def finish(rig,name):
    me=bpy.data.meshes.new(name)
    me.from_pydata(verts,[],faces);me.update()
    o=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(o)
    mats=materials() if not light else {k:bpy.data.materials.new(k) for k in sorted(set(colors))}
    for mat in mats.values():me.materials.append(mat)
    index={k:i for i,k in enumerate(mats)}
    for p,c in zip(me.polygons,colors):p.material_index=index[c];p.use_smooth=True
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    # Reorient the open garment panels after recalc, including split hems.
    for f in bm.faces:
        p=f.calc_center_median()
        mat=list(mats)[f.material_index]
        if f.verts[0].index in orient:
            if f.normal.dot(orient[f.verts[0].index])<0:f.normal_flip()
        elif mat in ('Jersey','Shorts','White','TeamFabric','Lining'):
            cx=copysign(.106,p.x) if .67<p.z<.99 and groups[f.verts[0].index].startswith('thigh') else 0
            if (f.normal.x*(p.x-cx)+f.normal.y*p.y)*(-1 if mat=='Lining' else 1)<-.000001:f.normal_flip()
    bmesh.ops.triangulate(bm,faces=[f for f in bm.faces if len(f.verts)>4])
    bm.to_mesh(me);bm.free();me.update()
    me.set_sharp_from_angle(angle=.84)
    # Un seul matériau côté casque. Le canal alpha indique le type de finition.
    if light:
        attr=me.color_attributes.new(name='Surface',type='BYTE_COLOR',domain='CORNER')
        me.color_attributes.active_color=attr
        me.color_attributes.render_color_index=0
        from mathutils.bvhtree import BVHTree
        tree=BVHTree.FromPolygons(verts,faces)
        def occlusion(v):
            normal=v.normal
            q=normal.to_track_quat('Z','Y')
            start=v.co+normal*.0017
            vis=1.
            for d in samples:
                t=tree.ray_cast(start,q@d,.152)[3]
                if t is not None:vis-=.095*(1-t/.152)**2
            return max(.32,vis)
        samples=[V((sqrt(1-((j+.5)/8))*cos(2.4*j),sqrt(1-((j+.5)/8))*sin(2.4*j),sqrt((j+.5)/8))) for j in range(8)]
        occ=[occlusion(v) for v in me.vertices]
        codes={'Jersey':.72 if blue else .79,'Knit':.9,'Shorts':.64,'TeamFabric':.58,'Rubber':.52,
               'Steel':.39,'Gun':.39,'Brass':.39,'Eye':.32,'Optic':.32,'Bone':.46,'Lining':.52,'White':.58,'Sneaker':.56,'Skin':.444,'Fox':.514,'Foam':.52,'Lace':.58,'Tread':.52,'Glove':.52,'Palm':.58}
        data=[(linear(palette()[k][0]),codes.get(k,1.),k in ('TeamFabric','Team','Eye','Jersey','Skin','Sneaker','Fox')) for k in mats]
        for poly in me.polygons:
            c,alpha,team=data[poly.material_index]
            for i in poly.loop_indices:
                a=occ[me.loops[i].vertex_index]*(.32 if list(mats)[poly.material_index]=='Fox' else 1.)
                attr.data[i].color=(0.,a,0.,alpha) if team else (c[0]*a,c[1]*a,c[2]*a,alpha)
        me.materials.clear()
    uv=me.uv_layers.new(name='Patron')
    for f in me.polygons:
        side=max(range(3),key=lambda i:abs(f.normal[i]))
        I,J=((1,2),(0,2),(0,1))[side]
        for j in f.loop_indices:
            idx=me.loops[j].vertex_index
            p=me.vertices[idx].co
            uv.data[j].uv=tailoring.get(idx,(p[I]*3.48,p[J]*3.48))
    o.parent=rig
    for b in sorted(set(groups)):
        g=o.vertex_groups.new(name=b);g.add([j for j,x in enumerate(groups) if x==b],1,'REPLACE')
    for j,b in enumerate(groups):
        if b.startswith('thigh') and verts[j].z>.802:
            a=min(1.,(verts[j].z-.802)/.116)
            a=a*a*(3-2*a)
            o.vertex_groups['pelvis'].add([j],a,'REPLACE')
            o.vertex_groups[b].add([j],1-a,'REPLACE')
    mod=o.modifiers.new('Armature','ARMATURE');mod.object=rig
    bpy.context.view_layer.objects.active=o;o.select_set(True)
    bpy.context.preferences.filepaths.save_version=0
    if light:
        if name.startswith('Gant-'):
            bpy.ops.wm.save_as_mainfile(filepath=str(OUT/(name+'.blend')),compress=True)
        bpy.ops.export_scene.gltf(filepath=str(ROOT/'assets/models/halle'/(name.lower()+('.glb' if name.startswith('Gant-') else '-pc.glb' if lod==1 else '-vr.glb'))),export_format='GLB',export_animations=False,export_skins=True,export_yup=True,export_materials='NONE',export_vertex_color='ACTIVE',export_all_vertex_colors=True,export_texcoords=True,export_tangents=False)
        print(name,lod,sum(len(f.vertices)-2 for f in me.polygons),'triangles')
        return
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/(name+'.blend')),compress=True)
    bpy.ops.export_scene.gltf(filepath=str(OUT/(name+'.glb')),export_format='GLB',export_animations=False,export_skins=True,export_yup=True,export_materials='EXPORT',export_tangents=True,export_texcoords=True)
    print(name,len(verts),sum(len(f.vertices)-2 for f in me.polygons),'triangles')
for lod in (() if os.environ.get('H10GLOVES_ONLY')=='1' else (2,) if os.environ.get('H10MOBILE_ONLY')=='1' else (0,1,2)):
  light=lod>0
  for blue,name in enumerate(['Relais','Sillage']):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    orient={};tailoring={};verts=[];groups=[];colors=[];faces=[];xf=M.Identity(4)
    if not light and not blue:
        im=bpy.data.images.new('Patrons',1024,512,alpha=False)
        im.colorspace_settings.name='Non-Color'
        pixels=np.ones((512,1024,4),dtype=np.float32)
        pixels[:,:,:3]=logos
        im.pixels.foreach_set(pixels.ravel())
        im.filepath_raw=str(ROOT/'assets/models/halle/dossards.png')
        im.file_format='PNG';im.save()
    shoulder=.196 if not blue else .19
    rig=rigging();clock();torso();arms();legs()
    finish(rig,name)

# Close-range tracked hands use their own single-surface mesh. Only one
# wrist and its 15 articulated finger joints, no invisible copy of the body.
for s,k in sides:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    name='Gant-'+k
    lod=1;light=True;blue=False
    orient={};tailoring={};verts=[];groups=[];colors=[];faces=[];xf=M.Identity(4)
    ar=bpy.data.armatures.new('Main');rig=bpy.data.objects.new(name,ar)
    bpy.context.collection.objects.link(rig);bpy.context.view_layer.objects.active=rig
    bpy.ops.object.mode_set(mode='EDIT')
    def joint(n,a,b,parent=None):
        j=ar.edit_bones.new(n);j.head=a;j.tail=b
        if parent:j.parent=ar.edit_bones[parent]
    joint('hand_'+k,(0,0,0),(0,0,-.158))
    equipement.hand_bones(joint,s,k,(0,0,0))
    bpy.ops.object.mode_set(mode='OBJECT')
    equipement.glove(ctx(),s,k,1,blue,True)
    finish(rig,name)
