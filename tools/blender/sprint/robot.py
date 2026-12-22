"""Intercepteur 01 | Blender 4.3 | metres, Z vertical, regard -Y."""
import sys, os, math
from math import *
from pathlib import Path
import bpy, bmesh
from mathutils import Vector as V, Matrix as M
here=Path(__file__).resolve().parent
sys.path.insert(0,str(here))
out=Path(os.environ.get("SPRINT",Path.home()/"Documents"/"Dogeball-Studio"))/"Robot"
out.mkdir(exist_ok=True,parents=True)
args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else sys.argv[1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
lite='vr' in args
sc.render.engine="CYCLES"
sc.cycles.samples=10
sc.cycles.max_bounces=4
sc.cycles.use_denoising=True
sc.render.threads_mode='FIXED'
sc.render.threads=5
prefs=bpy.context.preferences.addons['cycles'].preferences
try:
    prefs.compute_device_type='OPTIX'
    dev=prefs.get_devices_for_type('OPTIX')
    for d in dev:d.use=(d.type=='OPTIX')
    if 'cpu' not in args and any(d.use for d in dev):sc.cycles.device='GPU'
except Exception as exc:print(exc)
sc.world=bpy.data.worlds.new("Atelier")
sc.world.use_nodes=True
sc.world.node_tree.nodes["Background"].inputs[0].default_value=(.51,.59,.69,1)
sc.world.node_tree.nodes["Background"].inputs[1].default_value=.48
sc.view_settings.view_transform="AgX"
sc.view_settings.look="AgX - Medium High Contrast"
def color(h):
    a=tuple(int(h[i:i+2],16)/255 for i in [0,2,4])
    return tuple(((v+.055)/1.055)**2.4 if v>.04045 else v/12.92 for v in a)+(1,)
def mat(name,h,r=.35,m=.18,c=.0):
    a=bpy.data.materials.new(name)
    a.use_nodes=True
    p=a.node_tree.nodes['Principled BSDF']
    p.inputs['Base Color'].default_value=a.diffuse_color=color(h)
    p.inputs['Metallic'].default_value=m
    p.inputs['Roughness'].default_value=r
    p.inputs['Coat Weight'].default_value=c
    p.inputs['Coat Roughness'].default_value=.17
    return a
iv=mat('01 / Porcelaine','E7E6DE',.36,.32,.11)
fog=mat('02 / Aluminium satiné','BBC3CA',.34,.42)
orange=mat('03 / Mandarine','FF7624',.30,.26,.27)
steel=mat('04 / Titane','606A76',.26,.72)
rub=mat('05 / Silicone','141820',.5,.04)
carbon=mat('06 / Céramique','2D343F',.38,.36)
glass=mat('07 / Visière fumée','080E14',.15,.62,.65)
black=mat('08 / Lentille','07090C',.21,.38,.32)
bg=mat('Fond','CFD4D8',.73,0)
C=sc.collection
Z=V((0,0,1))
Y=V((0,1,0))
X=V((1,0,0))
I=M.Identity(4)
T=I
parts=[]
bones=[]
bone=None
def joint(n,a,b,p=None):bones.append((n,V(a),V(b),p))
def bind(ob,n):
    parts.append((ob,n))
def at(n=None, matrix=I):
    global T,bone
    T,bone=matrix,n
def tr(p):return M.Translation(p)
def rot(a,v='Z'):return M.Rotation(a,4,v)
def mesh(name,verts,faces,ma,bv=0,smooth=True):
    geo=bpy.data.meshes.new(name)
    geo.from_pydata([T@V(p) for p in verts],[],faces)
    geo.materials.append(ma)
    bm=bmesh.new();bm.from_mesh(geo)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(geo);bm.free()
    for f in geo.polygons:f.use_smooth=smooth and len(f.vertices)<5
    ob=bpy.data.objects.new(name,geo)
    C.objects.link(ob)
    if bv and not lite:
        bevel=ob.modifiers.new('Rayon','BEVEL');bevel.width=bv;bevel.segments=3
        bevel.limit_method='ANGLE';bevel.angle_limit=.52;bevel.harden_normals=True;bevel.use_clamp_overlap=True
        norm=ob.modifiers.new('Reflets','WEIGHTED_NORMAL');norm.keep_sharp=True
    if bone:bind(ob,bone)
    return ob
def sp(a,e):return copysign(abs(a)**e,a)
def loft(name,rows,ma,bv=0):
    n=len(rows[0]);l=len(rows)
    faces=[(i*n+j,i*n+(j+1)%n,(i+1)*n+(j+1)%n,(i+1)*n+j) for i in range(l-1) for j in range(n)]
    faces += [list(reversed(range(n))),list(range(n*(l-1),n*l))]
    return mesh(name,[p for row in rows for p in row],faces,ma,bv)
def sample(row,t,e=.91,offset=0):
    z,w,d,*p=row
    y=p[0] if p else 0
    return V(((w+offset)*sp(sin(t),e),y-(d+offset)*sp(cos(t),e),z))
def skin(name,levels,ma,e=.91,bv=.001,n=36):
    if lite:n=16
    return loft(name,[[sample(r,tau*i/n,e) for i in range(n)] for r in levels],ma,bv)
def panel(name,levels,angles,ma,e=.91,f=.005,bv=.0016,s=1,n=14):
    if lite:n=max(2,int(n*.53))
    rows=[]
    for r,(a,b) in zip(levels,angles,strict=True):
        ts=[radians(s*(a+(b-a)*j/n)) for j in range(n+1)]
        rows.append([sample(r,t,e,f) for t in ts]+[sample(r,t,e,f-.009) for t in reversed(ts)])
    return loft(name,rows,ma,bv)
def ell(p,d,ma,name='Rotule',n=24,m=14):
    if lite:n,m=12,8
    return loft(name,[[V(p)+V((d[0]*cos(a)*cos(b),d[1]*sin(a)*cos(b),d[2]*sin(b))) for a in [tau*i/n for i in range(n)]] for b in [(j/m-.5)*3.11 for j in range(m+1)]],ma)
def disc(p,axis,r,h,ma,bv=.0012,n=28,name="Moyeu"):
    if lite:n=min(n,12)
    w=V(axis).normalized()
    u=w.orthogonal().normalized()
    v=w.cross(u)
    return loft(name,[[V(p)+w*k+r*(u*cos(tau*i/n)+v*sin(tau*i/n)) for i in range(n)] for k in (-h/2,h/2)],ma,bv)
def hub(p,s,r):
    for k,j,d,ma in [(-.08,1,.20,rub),(.045,.89,.14,steel),(.122,.755,.035,orange),(.15,.69,.08,carbon),(.194,.5,.04,steel)]:
        disc(V(p)+X*s*k*r,X,r*j,r*d,ma,.0007)
def mixline(knots,u):
    n=len(knots)-1
    u=min(n-.000001,max(0.,u*n))
    i=int(u)
    return V(knots[i]).lerp(V(knots[i+1]),u-i)
def pave(nm,fun,ma,nu,nv,bv=.001,thick=.004):
    # Collect both sides of a curved wall, plus its four return edges.
    if lite:nu=max(2,nu//2);nv=max(2,nv//2)
    a=nu+1;N=a*(nv+1)
    vs=[fun(i/nu,j/nv,k) for k in (0,-thick) for j in range(nv+1) for i in range(nu+1)]
    fs=[(i,i+1,i+1+a,i+a) for o in (0,N) for y in range(nv) for i in range(o+a*y,o+a*y+nu)]
    path=list(range(nu))+list(range(nu,N-1,a))+list(range(N-1,N-1-nu,-1))+list(range(N-1-nu,0,-a))
    for p,q in zip(path,path[1:]+path[:1]):fs.append((p,q,q+N,p+N))
    return mesh(nm,vs,fs,ma,bv)
def bar(nm,p,q,width,depth,ma,axis=X,bv=.0009):
    u=V(axis).normalized();d=(V(q)-V(p)).normalized()
    v=d.cross(u).normalized()
    u=v.cross(d)
    return loft(nm,[[V(pt)+u*w*depth/2+v*h*width/2 for w,h in ((-1,-1),(-1,1),(1,1),(1,-1))] for pt in (p,q)],ma,bv)
def neck():
    at('neck_01')
    ell((0,-.004,1.553),(.051,.051,.056),rub)
    for j in range(5):
        h=1.469+j*.024
        d=.069-.002*j
        skin('Anneau cervical',[(h,d,d*.97,.006-j*.002),(h+.007,d+.003,d,.005-j*.002),(h+.022,d,d,.003-j*.002),(h+.023,d-.003,d-.003,.002-j*.002)],carbon if j!=2 else steel,.85,.0008,24)
        disc((0,.003-j*.002,h+.024),Z,d-.002,.004,rub,.0006)
    for s in (-1,1):
        p=(s*.048,-.054,1.478);q=(s*.061,.004,1.618)
        bar('Tendon',p,q,.023,.012,rub,bv=.002)
        bar('Tendeur',(s*.052,-.049,1.482),(s*.066,.002,1.612),.018,.011,steel,bv=.0014)
        screw((s*.0698,-.012,1.583),X*s)
def head():
    at('Head',tr((0,-.002,1.547)))
    # Hauteur, demi-largeur, profondeur avant et arrière en mm.
    rr=[(0,21,111,-75),(6,34,121,-48),(18,48,125,-20),(32,64,130,15),(49,77,136,51),(71,88,142,85),(99,95,147,102),(128,97,146,108),(151,96,142,109),(174,92,134,103),(190,86,125,94),(206,77,114,82),(221,64,97,67),(232,48,76,51),(239,31,56,31),(242,17,40,13),(243,5,28,-1)]
    def at_z(z):
        z=max(0,min(242.9999,z))
        j=next(i for i in range(len(rr)-1) if rr[i+1][0]>=z)
        a,b,c,d=[V(rr[max(0,min(len(rr)-1,j+k))]) for k in [-1,0,1,2]]
        t=(z-b.x)/(c.x-b.x)
        return b+(c-b)*(3-2*t)*t*t+(c-a)*((c.x-b.x)/(c.x-a.x))*t*(1-t)**2-(d-b)*((c.x-b.x)/(d.x-b.x))*t*t*(1-t)
    def surf(angle,z,depth):
        _,w,f,r=at_z(z)
        t=radians(angle);e=.892
        off=depth*1000
        return V(((w+off)*sp(sin(t),e),.5*(r-f)-(.5*(f+r)+off)*sp(cos(t),e),z))*.001
    loft('Matrice optique',[[surf(360*j/(24 if lite else 48),z,-.004) for j in range(24 if lite else 48)] for z,*_ in rr],rub)
    # arcades et visière partagent la même courbe en haut de l'optique
    def brow(t):
        t=abs(t)
        return 168+13*min(1,max(0,(t-12)/8))-max(0,t-37)*.42
    def edge(t):
        return mixline([(11,18),(22,15),(33,29),(48,67),(64,96),(63,124),(62,147),(60,brow(60))],t)
    def optic(u,v,k):
        a,b=edge(v)
        lng=(u*2-1)*a
        z=b+max(0,1-v*6)*max(0,min(1,(20-abs(lng))/6))*3.3+(brow(lng)-brow(a))*max(0,1-2.0*(1-v))
        return surf(lng,z,.001+k)
    pave('Optique monobloc',optic,glass,48,28,.0012)
    def wall(name,s,low,high,ma,h=.005,n=18,m=8,bv=.001):
        def fn(u,v,k):
            a=mixline(low,u);b=mixline(high,u)
            x,z=a.lerp(b,v)
            return surf(s*x,z,h+k)
        return pave(name,fn,ma,n,m,bv,.005)
    for s in (-1,1):
        b1=[(0,174),(11,174),(20,186),(30,186),(38,186)]
        b2=[(0,201),(10,201),(20,208),(30,211),(40,212)]
        wall('Fronton inférieur',s,b1,b2,iv,.006,16,6)
        wall('Fronton',s,[(u,v+1) for u,v in b2],[(0,242.2),(10,242.2),(18,242.2),(27,242.2),(34,242.2)],iv,.006)
        wall('Joue',s,[(26,18),(45,28),(64,45),(69,62),(80,88),(91,104)],[(36,30),(52,66),(67,95),(68,100),(78,110),(92,125)],iv,.0065,16,7)
        wall('Ouïe',s,[(53,32),(69,49),(77,73),(84,91)],[(53,41),(69,51),(73,76),(83,96)],steel,.007,10,3,.0005)
        wall('Menton',s,[(0,0),(12,0),(22,2),(39,7),(61,15),(84,33),(96,78),(91,107)],[(0,23),(11,23),(20,13),(38,22),(66,44),(74,53),(84,86),(87,109)],iv,.0075,28,5,.0016)
        wall('Couronne',s,[(65,98),(80,103),(98,106),(115,110),(124,142)],[(62,169),(75,168),(95,169),(107,167),(123,165)],iv,.004,18,11)
        wall('Tempe',s,[(38,184),(60,171),(72,170),(92,171),(113,171),(137,161),(163,148),(180,144)],[(42,199),(59,194),(79,193),(99,194),(119,190),(139,177),(160,162),(180,158)],iv,.005,25,7)
        wall('Filet mandarine',s,[(39,185),(49,198),(61,196),(80,195.5),(99,195),(119,191),(139,178),(160,163),(180,159)],[(41,202),(60,212),(81,217),(97,218),(115,215),(134,206),(148,193),(165,179),(180,173)],orange,.006,30,7,.0008)
        wall('Voile supérieur',s,[(41,203),(45,205),(60,213.5),(81,218.5),(97,219.5),(115,216.5),(134,207.5),(148,194.5),(165,180.5),(180,174.5)],[(33,242.2),(41,242.2),(60,242.2),(77,242.2),(95,242.2),(113,242.2),(130,242.2),(145,242.2),(165,242.2),(180,242.2)],iv,.005,31,12)
        wall('Aileron',s,[(112,132),(130,131),(153,129),(178,126),(180,126)],[(116,170),(137,159),(154,152),(178,143),(180,142)],iv,.007)
        wall('Nuque',s,[(97,55),(117,58),(138,68),(150,74),(180,80)],[(103,117),(125,115),(141,110),(153,121),(180,123)],iv,.006)
        for o,r,dep,matl in [(.092,.061,.014,iv),(.099,.051,.011,rub),(.103,.048,.009,steel),(.108,.041,.004,rub),(.109,.039,.005,steel),(.112,.034,.003,steel),(.113,.029,.003,carbon),(.115,.025,.002,carbon)]:
            disc((s*o,.011,.126),X,r,dep,matl,.0008,48,'Récepteur')
        if not lite:
            for j in range(4):
                t=pi/4+j*pi/2
                screw((s*.108,.011+.044*cos(t),.126+.044*sin(t)),X*s)
            for j in range(3):
                t=pi/2+j*tau/3
                p=V((s*.116,.011,.126))
                v=V((0,cos(t),sin(t)))
                bar('Index',p+v*.020,p+v*.025,.0012,.0008,rub,bv=.0002)
    ell((0,-.013,.240),(.031,.035,.0037),iv)
def chest():
    at('chest')
    rows=[(1.181,.119,.084,.005),(1.2,.138,.093,.003),(1.239,.156,.105,0),(1.28,.177,.116,-.001),(1.317,.181,.122,-.004),(1.372,.174,.118,-.003),(1.411,.161,.102,0),(1.455,.151,.093,0),(1.503,.084,.079,0)]
    e=.8
    skin('Cage',rows,carbon,e,.002)
    panel('Gorge',rows[6:],[(-6,6),(-16,16),(-40,40)],steel,e,.008,.001)
    for s in [-1,1]:
        panel('Flanc',rows[:5],[(42,121),(33,141),(23,145),(0,128),(0,104)],fog,e,.006,.002,s)
        panel('Nervure',rows[1:5],[(55,58),(51,55),(45,49),(39,43)],orange,e,.007,.0008,s,3)
        panel('Pectoral',rows[3:],[(11,46),(.57,61),(.59,65),(1,61),(8,52),(23,38)],iv,e,.014,.0038,s,20)
        panel('Scapula',rows[2:],[(134,152),(118,167),(113,172),(116,173),(116,172),(127,162),(132,148)],iv,e,.011,.002,s)
        panel('Trapèze',rows[6:],[(61,120),(51,126),(38,133)],orange,e,.013,.002,s)
        panel('Clavicule',rows[6:],[(71,115),(65,118),(62,114)],iv,e,.018,.0025,s)
        screw(sample(rows[7],radians(s*58),e,.014),(.63*s,-.55,.65))
    panel('Colonne',rows[3:],[(176,184),(173,187),(171,189),(169,191),(160,200),(143,217)],iv,e,.013,.002)
    disc((0,0,1.499),Z,.086,.016,carbon,.003)
    disc((0,0,1.506),Z,.077,.009,steel,.002)
    disc((0,0,1.511),Z,.071,.006,rub,.001)
    at('pelvis')
    skin('Gaine',[(.92,.109,.082),(1.01,.108,.078),(1.097,.111,.081),(1.18,.124,.088),(1.248,.123,.091)],rub,.83)
    for i in range(4):
        z=1.006+i*.059;w=.105+i*.006;d=.080+i*.004
        q=[(z,w,d),(z+.012,w+.002,d+.003),(z+.048,w+.005,d+.005),(z+.058,w+.004,d+.005)]
        panel('Sternum',q,[(-24,24),(-34,34),(-50,50),(-53,53)],carbon,.8,.008,.002)
        panel('Vertèbre',q,[(153,207),(145,215),(134,226),(132,228)],carbon,.85,.009,.002)
        panel('Insert',q[-2:],[(-8,8),(-11,11)],steel,.8,.009,.001,n=6)
        panel('Articulation',q,[(174,186),(172,188),(170,190),(173,187)],steel,.85,.012,.001,n=6)
        for s in [-1,1]:
            panel('Soufflet',q,[(53,57),(54,58),(60,64),(61,65)],orange,.82,.006,.0006,s,3)
    q=[(.852,.045,.055),(.876,.071,.08),(.926,.099,.098),(.971,.133,.096),(1.00,.143,.089),(1.055,.128,.077)]
    skin('Bassin',q,carbon,.86,.002)
    panel('Plastron',q[:-1],[(-36,36),(-42,42),(-42,42),(-47,47),(-41,41)],iv,.86,.008,.003)
    panel('Lombaire',q[1:-1],[(144,216),(125,235),(110,250),(112,248)],iv,.86,.010,.002)
    for s in [-1,1]:
        panel('Crête iliaque',q[3:],[(30,149),(23,153),(61,120)],iv,.86,.011,.003,s)
        panel('Repère hanche',q[3:],[(35,38),(43,46),(76,78)],orange,.86,.012,.0007,s,4)
def finition():
    for m,bruit,metal in [(iv,1550,.14),(orange,1880,.20),(steel,2750,.76),(rub,1800,.13),(carbon,2050,.37),(fog,1700,.45),(glass,0,.68)]:
        nodes=m.node_tree.nodes
        connect=m.node_tree.links.new
        top=nodes.get("Principled BSDF")
        top.inputs["Metallic"].default_value=metal
        base=top.inputs['Base Color'].default_value[:]
        # Le vernis et le grain restent à l'échelle des pièces usinées.
        if bruit:
            tc=nodes.new("ShaderNodeTexCoord");tc.location=(-970,-120)
            tex=nodes.new("ShaderNodeTexNoise");tex.location=(-760,-120)
            connect(tc.outputs['Object'],tex.inputs['Vector'])
            tex.inputs["Scale"].default_value=bruit
            tex.inputs["Detail"].default_value=2.
            bump=nodes.new("ShaderNodeBump");bump.location=(-225,-415)
            bump.inputs["Strength"].default_value=.21 if m in [iv,fog,orange] else .34
            bump.inputs["Distance"].default_value=.000094
            connect(tex.outputs["Fac"],bump.inputs["Height"])
            connect(bump.outputs["Normal"],top.inputs["Normal"])
            filt=nodes.new("ShaderNodeMapRange");filt.location=(-418,-117)
            a=top.inputs['Roughness'].default_value
            filt.inputs[3].default_value=a-.09
            filt.inputs[4].default_value=a+.095
            connect(tex.outputs["Fac"],filt.inputs[0]);connect(filt.outputs[0],top.inputs["Roughness"])
        oc=nodes.new('ShaderNodeAmbientOcclusion');oc.location=(-440,280)
        oc.inputs['Distance'].default_value=.030
        oc.inputs['Color'].default_value=base;oc.samples=5
        connect(oc.outputs[0],top.inputs['Base Color'])
def desk():
    at()
    sol=mesh('Plateau',[(-200,-200,-.0001),(-200,200,-.0001),(200,200,-.0001),(200,-200,-.0001)],[(0,1,2,3)],bg)
    sol.visible_diffuse=False;sol.visible_glossy=False
    p=bg.node_tree.nodes['Principled BSDF']
    p.inputs['Emission Color'].default_value=(.74,.79,.84,1)
    p.inputs['Emission Strength'].default_value=1.17
    ao=bg.node_tree.nodes.new('ShaderNodeAmbientOcclusion')
    ao.inputs['Distance'].default_value=.23
    ao.inputs['Color'].default_value=(.74,.79,.84,1)
    ao.samples=8
    bg.node_tree.links.new(ao.outputs[0],p.inputs['Emission Color'])
    def soft(name,p,watts,w,h,c):
        l=bpy.data.lights.new(name,'AREA');l.energy=watts;l.color=c;l.shape='RECTANGLE';l.size=w;l.size_y=h
        o=bpy.data.objects.new(name,l);C.objects.link(o);o.location=p;o.rotation_euler=(V((0,0,1.3))-V(p)).to_track_quat('-Z','Y').to_euler()
    soft('Soie',(-1.85,-2.8,3.85),194,1.55,2.35,(1,.91,.79))
    soft('Découpe',(1.4,1.6,2.5),141,.45,2.3,(.91,.96,1))
    soft('Carton',(2.4,-1.7,2.6),69,.55,2.35,(.86,.94,1))
    soft('Filet',(-1,1,2),36,.22,1.8,(1,.98,.91))
    a=bpy.data.cameras.new("Portrait")
    cam=bpy.data.objects.new("Portrait",a);C.objects.link(cam);sc.camera=cam
    return cam
def shot(tag,w,h,span,z,angle,pitch=6,x=0):
    p=V((x,-.062 if 'pied' in tag else -.11 if 'garde' in tag else 0,z));u=radians(angle);v=radians(pitch)
    cam=sc.camera
    cam.data.type="ORTHO";cam.data.ortho_scale=span
    cam.location=p+4*V((sin(u)*cos(v),-cos(u)*cos(v),sin(v)))
    cam.rotation_euler=(p-cam.location).to_track_quat('-Z','Y').to_euler()
    sc.render.resolution_x=w;sc.render.resolution_y=h
    if 'proof' in args:sc.render.resolution_percentage=73
    sc.render.filepath=str(out/(tag+'.png'))
    bpy.ops.render.render(write_still=True)
    print(tag)
from paumes import creer,pose
def pivot(p,axis,r,paint=steel):
    u=V(axis).normalized()
    for k,j,d,ma in [(-.09,1,.25,rub),(.045,.87,.115,paint),(.106,.76,.020,rub),(.123,.705,.054,steel),(.153,.45,.014,carbon)]:
        disc(V(p)+u*k*r,u,r*j,r*d,ma,.0005,24)
def screw(p,a):
    disc(p,a,.0036,.0015,steel,.0003,12)
    disc(V(p)+V(a).normalized()*.00088,a,.00185,.0004,rub,0,6)
def axle(r,h):
    disc((0,0,0),X,r,h,rub,.003,32)
    for s in (-1,1):
        disc(X*(s*h*.24),X,r+.002,.005,steel,.0009)
    for i in range(-4,5):
        a=i*.243
        disc((0,-r*cos(a),r*sin(a)),X,.0021,h*.35,carbon,.00065,8)
def local(o,d):
    return tr(o)@(-Z).rotation_difference(V(d).normalized()).to_matrix().to_4x4()
def arm(s,ext):
    a=V((.207*s,0,1.406))
    b=a+V((.115*s,.008,-.287))
    c=b+V((.084*s,-.056,-.259))
    f=(c-b).normalized()
    joint('UpperArm'+ext,a,b,'chest')
    joint('Forearm'+ext,b,c,'UpperArm'+ext)
    joint('Hand'+ext,c,c+.091*f,'Forearm'+ext)
    at('UpperArm'+ext,local(a,b-a))
    ell((-s*.049,0,0),(.050,.069,.069),carbon)
    disc((-s*.036,0,0),X,.067,.032,rub,.006)
    ell((0,0,0),(.072,.081,.078),rub)
    disc((-s*.009,0,0),X,.076,.008,steel,.001)
    pivot((-.009*s,-.080,0),-Y,.028,fog)
    pivot((-.009*s,.080,0),Y,.026)
    q=[(-.081,.072,.062),(-.063,.077,.077),(-.029,.082,.084),(.002,.083,.086),(.022,.082,.085),(.038,.077,.081),(.059,.069,.07),(.073,.055,.057),(.084,.035,.038),(.089,.015,.017)]
    panel('Acromion',q,[(71,115),(43,137),(28,152),(21,159),(12,168),(-6,186),(-15,195),(-20,200),(-21,201),(-21,201)],iv,.94,.006,.003,s,24)
    for p,d in [((s*.054,-.0705,-.029),(.55*s,-1,0)),((.015*s,-.0837,.046),(.22*s,-1,.4))]:
        screw(p,d)
    disc((0,0,-.17),Z,.037,.264,carbon,.002)
    disc((0,0,-.26),Z,.042,.021,steel,.0015)
    disc((0,0,-.263),Z,.043,.006,rub,.0009)
    disc((0,0,-.09),Z,.044,.035,steel)
    q=[(-.275,.041,.045),(-.258,.044,.049),(-.209,.049,.056),(-.154,.053,.061),(-.113,.053,.058),(-.092,.047,.052),(-.084,.043,.046)]
    skin('Biceps intérieur',q,rub,.85)
    panel('Triceps',q,[(60,112),(44,136),(32,163),(29,171),(28,174),(36,168),(42,156)],iv,.83,.005,.002,s,16)
    panel('Biceps',q,[(-174,15),(-176,40),(-176,30),(-181,27),(-179,26),(-189,34),(-190,39)],iv,.84,.005,.002,s,18)
    panel('Repère',q[1:-1],[(83,92),(81,97),(77,101),(78,99),(81,97)],orange,.82,.0065,.0009,s,5)
    at('Forearm'+ext,local(b,f))
    axle(.041,.077)
    hub(X*s*.041,s,.036)
    pivot(-X*s*.040,-X*s,.033)
    disc(-Z*.166,Z,.024,.241,rub,.002)
    q=[(-.255,.03,.032),(-.232,.034,.036),(-.176,.038,.041),(-.133,.043,.051),(-.093,.052,.059),(-.066,.054,.058),(-.043,.05,.053),(-.025,.046,.048)]
    skin('Radius',q,fog,.81)
    panel('Cubitus',q,[(18,103),(16,116),(13,129),(3,144),(-2,153),(-3,151),(5,141),(38,117)],iv,.84,.004,.002,s,16)
    panel('Brassard',q,[(106,374),(119,372),(132,370),(147,360),(156,355),(154,353),(144,356),(131,312)],iv,.84,.004,.002,s,24)
    panel('Évidement',q[1:4],[(21,27),(18,31),(15,21)],steel,.84,.006,.0007,s,4)
    for z in [-.25,-.267]:
        disc(Z*z,Z,.032,.011,steel if z<-.26 else rub,.0016)
    screw((.02*s,-.051,-.071),(.3*s,-1,0))
    at()
    creer(s,c,f,-Y,joint,bind,detail=not lite)
def leg(s,ext):
    a=V((s*.100,0,.931));b=V((s*.154,-.018,.521));c=V((s*.184,.006,.107))
    joint('Thigh'+ext,a,b,'pelvis')
    joint('Shin'+ext,b,c,'Thigh'+ext)
    joint('Foot'+ext,c,c+V((.022*s,-.156,-.051)),'Shin'+ext)
    at('Thigh'+ext,local(a,b-a))
    ell((0,0,-.002),(.071,.081,.073),rub)
    hub((s*.069,0,-.012),s,.044)
    disc((0,0,-.059),Z,.068,.035,carbon,.003)
    q=[(-.369,.053,.059),(-.352,.058,.065),(-.32,.061,.071),(-.27,.064,.078),(-.195,.072,.092),(-.132,.076,.095),(-.097,.074,.09),(-.069,.071,.08),(-.041,.068,.071),(-.024,.059,.069)]
    skin('Fémur',q,carbon,.88)
    panel('Revers',q[:3],[(-37,26),(-36,32),(-19,22)],steel,.87,.014,.001,s,9)
    panel('Quadriceps',q,[(-32,21),(-39,56),(-64,67),(-76,61),(-74,58),(-65,58),(-56,60),(-32,60),(20,58),(43,55)],iv,.87,.007,.0028,s,18)
    panel('Fente',q,[(34,105),(60,126),(70,166),(64,184),(61,190),(61,194),(63,196),(63,191),(61,157),(59,130)],iv,.87,.007,.0028,s,17)
    panel('Adducteur',q[1:8],[(132,267),(170,284),(187,280),(193,283),(197,292),(199,298),(197,308)],fog,.87,.006,.002,s)
    panel('Liseré',q[6:], [(-54,-33),(-30,-9),(21,43),(44,54)],orange,.87,.009,.001,s,7)
    disc(-Z*.36,Z,.045,.112,steel)
    at('Shin'+ext,local(b,c-b))
    axle(.059,.105)
    hub(X*s*.053,s,.049)
    pivot(-X*s*.054,-X*s,.046)
    q=[(-.064,.037,.038,-.014),(-.054,.042,.044,-.018),(-.009,.044,.052,-.026),(.020,.043,.049,-.025),(.044,.038,.045,-.021),(.054,.034,.041,-.015)]
    panel('Attelle',q,[(-43,43),(-58,58),(-73,73),(-73,73),(-61,61),(-48,48)],carbon,.63,.009,.002)
    panel('Rotule',q,[(-15,15),(-32,32),(-44,44),(-42,42),(-34,34),(-16,16)],orange,.72,.013,.003)
    disc((0,0,-.238),Z,.034,.34,rub)
    q=[(-.383,.038,.042,.001),(-.35,.04,.05,-.001),(-.287,.043,.053,.001),(-.223,.049,.061,.005),(-.155,.059,.077,.013),(-.121,.064,.082,.015),(-.085,.059,.075,.016),(-.058,.053,.067,.012)]
    skin('Gastrocnémien',q,carbon,.85)
    panel('Protège tibia',q,[(-62,58),(-76,76),(-74,81),(-71,85),(-69,100),(-72,110),(-69,106),(-53,73)],iv,.82,.005,.002,s,21)
    panel('Mollet latéral',q,[(73,129),(79,131),(84,145),(88,153),(103,161),(113,164),(109,158),(76,135)],fog,.83,.004,.002,s)
    panel('Mollet dorsal',q,[(138,227),(134,250),(148,274),(156,285),(164,287),(167,285),(161,287),(145,293)],iv,.83,.004,.002,s)
    panel('Guide',q[4:],[(39,46),(35,46),(31,47),(30,43)],steel,.82,.0065,.0006,s,4)
    panel('Guêtre',q[:3],[(53,125),(57,122),(75,96)],carbon,.83,.007,.002,s,9)
    disc((0,0,-.394),Z,.037,.06,rub,.003)
    disc((0,0,-.389),Z,.04,.015,steel,.002)
    at('Foot'+ext,tr((c.x,c.y,0))@rot(.125*s))
    boot(s)
def boot(s):
    # Une section à chaque changement d'appui et de flexion, en mm de profil.
    profile=[(-207,7,30,39,48),(-204,23,24,34,52),(-195,40,16,30,56),(-179,52,10,26,60),(-157,57,4,22,62),(-138,59,1,20,64),(-119,60,0,20,68),(-100,59,0,20,76),(-81,56,0,22,89),(-68,54,1,24,101),(-54,50,9,27,109),(-40,48,13,30,110),(-26,47,14,32,104),(-15,46,8,31,96),(-7,46,2,27,88),(11,50,0,25,81),(31,51,0,27,84),(48,49,1,30,93),(60,46,3,33,96),(68,41,6,36,86),(74,30,11,40,73),(78,11,19,45,56)]
    def at_sole(y):
        a,b=next(((a,b) for a,b in zip(profile,profile[1:]) if b[0]>=y),(profile[-2],profile[-1]))
        f=(y-a[0])/(b[0]-a[0])
        return [mix+(end-mix)*f for mix,end in zip(a,b)][1:]
    def skinsole(name,y1,y2,mat,shape,sw=0,e=.66,bevel=.001):
        m=16 if lite else 32
        sec=[]
        for y in [y1]+[p[0] for p in profile if y1<p[0]<y2]+[y2]:
            w,sole,mid,top=at_sole(y)
            l,h=shape(sole,mid,top)
            sec.append([V(((w+sw)*sp(sin(a*tau/m),e),y,(l+h)/2+(h-l)/2*sp(cos(a*tau/m),e)))*.001 for a in range(m)])
        loft(name,sec,mat,bevel)
    skinsole('Mousse graphite',-207,78,carbon,lambda a,b,c:(a+3,b+1),1.2,.60)
    skinsole('Jonc',-206,77,rub,lambda a,b,c:(b-3,b+3),1.7,.67)
    skinsole('Plastron souple',-201,76,rub,lambda a,b,c:(b-3,c-1),-4,.92)
    for start,end in [(-205,-147),(-145,-69),(-68,-34),(-33,-9),(-8,37),(39,77)]:
        skinsole('Patin',start,end,rub,lambda a,b,c:(a,a+6),1,.54,.0007)
    if not lite:
        for i in [*range(-188,-148,7),*range(-140,-76,5),*range(1,63,7)]:
            w,h,_,_=at_sole(i)
            bar('Crampon',V((0,i,h+3))*.001,V((0,i,h+8))*.001,.0035,(w+2)*.002,carbon,bv=.0006)
    def footpiece(title,ma,path,off,sz=.001,angle=0,steps=10):
        # Bord d'attaque orienté par rapport à la surface de chaussant.
        def piece(u,v,d):
            left=angle*u
            t=radians(-90+180*u)
            l,r=mixline(path,abs(2*u-1))
            y=(1-v)*l+v*r+left
            w,low,mid,h=at_sole(y)
            vert=sp(max(0,cos(t)), .55)
            return V(((w+off+d*1000)*sp(sin(t),.64),y,mid+(h-mid+off+1000*d)*vert))*.001
        pave(title,piece,ma,24,steps,sz,.005)
    footpiece('Pointe',iv,[(-207,-138),(-207,-137),(-207,-135),(-207,-132),(-207,-135),(-207,-141)],1.9,.0015)
    footpiece('Flexion',steel,[(-136,-133),(-135,-132),(-133,-130),(-130,-127),(-133,-130),(-139,-136)],1.2,.0007,0,2)
    footpiece('Avant-pied',iv,[(-128,-49),(-127,-51),(-125,-53),(-122,-60),(-125,-70),(-132,-78)],1.4,.0014,0,18)
    footpiece('Quartier',iv,[(-47,-16),(-49,-14),(-51,-11),(-58,-3),(-68,-6),(-75,-18)],1,.001,0,10)
    footpiece('Contrefort',iv,[(-12,63),(-10,65),(-8,69),(0,72),(-3,74),(-15,76)],1.1,.0017,0,18)
    ell((0,-.045,.109),(.031,.021,.025),rub)
    bar('Languette',(0,-.117,.070),(0,-.057,.122),.010,.041,carbon,bv=.0035)
    bar('Cible',(0,-.072,.115),(0,-.064,.122),.007,.034,orange,bv=.0025)
    for j in range(3):
        bar('Serrage',(0,-.107+.012*j,.082+.010*j),(0,-.103+.012*j,.085+.010*j),.006,.038,steel,bv=.0016)
    ell((0,.001,.108),(.052,.055,.05),rub)
    disc((0,.002,.107),X,.034,.103,steel,.002)
    for k in (-1,1):
        p=V((k*.055,-.075,.02));q=V((k*.050,.002,.107))
        bar('Hauban',p,q,.023,.013,carbon,bv=.003)
        bar('Renfort',(k*.062,-.069,.026),(k*.058,-.017,.084),.014,.003,rub,bv=.001)
        disc((k*.051,.002,.107),X,.026,.015,rub,.002)
        disc((k*.056,.002,.107),X,.023,.012,orange,.002)
        pivot((k*.062,.002,.107),X*k,.017)
        def heel(u,v,d):
            lo=mixline([(-13,29),(6,23),(24,25),(50,27),(68,35)],u)
            hi=mixline([(3,43),(24,57),(41,64),(55,66),(70,53)],u)
            y,z=lo.lerp(hi,v)
            w,_,_,_=at_sole(y)
            return V((k*(w+4.4+d*1000-2*v*v),y,z))*.001
        pave('Protection latérale',heel,iv,14,6,.001,.007)
def rigging():
    ar=bpy.data.armatures.new('Intercepteur')
    obj=bpy.data.objects.new('Pilote',ar)
    C.objects.link(obj)
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for n,a,b,p in bones:
        j=ar.edit_bones.new(n);j.head=a;j.tail=b
        if n.startswith(('Hand','UpperArm','Forearm','Thigh','Shin')):j.align_roll(-Y)
        if p:j.parent=ar.edit_bones[p]
    bpy.ops.object.mode_set(mode='OBJECT')
    ar.display_type='STICK'
    for ob,n in parts:
        w=ob.vertex_groups.new(name=n)
        w.add(range(len(ob.data.vertices)),1,'REPLACE')
        ob.parent=obj
        mo=ob.modifiers.new('VR','ARMATURE')
        mo.object=obj
    return obj
def nameVR(n):
    if '.' not in n:return n
    side=n[-1].lower()
    base=n[:-2]
    base=dict(UpperArm="upperarm",Forearm="lowerarm",Hand="hand",Thigh="thigh",Shin="calf",Foot="foot").get(base,base.lower().replace('.','_'))
    return base+'_'+side
def export(rig):
    bpy.ops.object.select_all(action='DESELECT')
    for ob,n in parts:
        ob.select_set(True)
    bpy.context.view_layer.objects.active=parts[0][0]
    bpy.ops.object.join()
    ob=bpy.context.object
    ob.name='Carénage'
    print('VR',sum(len(p.vertices)-2 for p in ob.data.polygons),'triangles',len(ob.vertex_groups),'groups')
    rig.select_set(True)
    for b in rig.data.bones:b.name=nameVR(b.name)
    bpy.context.view_layer.update()
    bpy.ops.export_scene.gltf(filepath=str(out/'Intercepteur.glb'),export_format='GLB',use_selection=True,export_yup=True,export_animations=False,export_all_influences=False,export_skins=True,export_cameras=False,export_lights=False,export_apply=True)
    import paumes_vr
    paumes_vr.exporter(rig,out/'Paumes.json', rayon=.12, glb=out/'Intercepteur.glb')
def prise(rig):
    # Pose d'étude symétrique. La sphère et ses cibles de contact restent
    # dans le repère du studio, et les coudes suivent les deux segments.
    centre=V((.016,-.436,1.303))
    ph=rig.pose.bones['Head']
    ph.matrix=tr(ph.head)@rot(-.11,'Z')@rot(.125,'X')@ph.bone.matrix_local.to_3x3().to_4x4()
    for s,k in ((1,'.L'),(-1,'.R')):
        palm=V((-s*.84,-.38,.42)).normalized()
        axis=V((s*-.16,-.70,.57))
        axis=(axis-palm*palm.dot(axis)).normalized()
        thumb=s*palm.cross(axis)
        wrist=centre-.14*palm-.077*axis-.001*thumb
        aa,bb,cc=[rig.pose.bones[n+k] for n in ('UpperArm','Forearm','Hand')]
        origin=aa.head.copy()
        p=(wrist-origin).normalized()
        l=(wrist-origin).length
        x=(l*l+aa.length**2-bb.length**2)/(2*l)
        y=sqrt(max(0,aa.length**2-x*x))
        side=V((.72*s,.08,-1.))
        elbow=origin+x*p+y*(side-p*side.dot(p)).normalized()
        d1=(elbow-origin).normalized();d2=(wrist-elbow).normalized()
        normal=d2.cross(d1).normalized()
        if normal.x<0:normal=-normal
        for b,o,dr in ((aa,origin,d1),(bb,elbow,d2)):
            frame=M((normal,dr,normal.cross(dr))).transposed()
            if b==aa:
                base=b.bone.matrix_local.to_3x3()
                frame=(base@Y).rotation_difference(dr).to_matrix()@base
            b.matrix=tr(o)@frame.to_4x4()
            bpy.context.view_layer.update()
        cc.matrix=tr(wrist)@M((s*palm,axis,thumb)).transposed().to_4x4()
        bpy.context.view_layer.update()
        print('Poignet',k,(cc.head-wrist).length)
        pose(rig,s,tenue=1)
    source=out.parent/'Balle'/'Core.blend'
    with bpy.data.libraries.load(str(source),link=False) as (available,sel):
        sel.objects=['Core']
    balle=sel.objects[0];C.objects.link(balle)
    balle.location=centre;balle.rotation_euler=(.1,.09,-.87)
    bpy.context.view_layer.update()
def start():
    joint('root',(0,0,0),(0,0,.2))
    joint('pelvis',(0,0,.93),(0,0,1.116),'root')
    joint('chest',(0,0,1.116),(0,0,1.445),'pelvis')
    joint('neck_01',(0,0,1.445),(0,0,1.549),'chest')
    joint('Head',(0,0,1.549),(0,0,1.79),'neck_01')
    chest();neck();head()
    for s,x in [(1,'.L'),(-1,'.R')]:
        arm(s,x);leg(s,x)
    rig=rigging()
    if lite:
        export(rig)
        return
    desk();finition()
    tag=args[0] if args else '02'
    sc.render.resolution_percentage=100
    sc.render.film_transparent=False
    cam=sc.camera
    cam.data.type='ORTHO';cam.data.ortho_scale=2.04
    cam.location=(1,-5,1.24);cam.rotation_euler=(V((0,0,.92))-cam.location).to_track_quat('-Z','Y').to_euler()
    sc.render.resolution_x=960;sc.render.resolution_y=1440
    for spc in bpy.data.screens:
        for area in spc.areas:
            if area.type=='VIEW_3D':
                view=area.spaces.active
                view.region_3d.view_perspective='CAMERA';view.overlay.show_overlays=False
                view.shading.color_type='MATERIAL';view.shading.show_cavity=True
    sc.cycles.samples=16
    bpy.context.preferences.filepaths.save_version=0
    if 'proof' in args:sc.cycles.samples=4
    elif 'full' in args:sc.cycles.samples=26
    if 'proof' not in args and 'garde' not in args and 'boot' not in args and 'head' not in args:bpy.ops.wm.save_as_mainfile(filepath=str(out/'Intercepteur.blend'))
    for s in (-1,1):pose(rig,s,.09,.16)
    if 'garde' in args:
        prise(rig)
        shot(tag+'-garde',1272,1216,1.02,1.357,-31,10)
        if 'full' in args:
            bpy.ops.wm.save_as_mainfile(filepath=str(out/'Reception.blend'))
        return
    if 'boot' in args:
        for ob in sc.objects:
            if ob.parent==rig and ob.type=='MESH' and ob.vertex_groups and ob.vertex_groups[0].name.endswith('.R'):ob.hide_render=True
        shot(tag+'-pied',980,660,.375,.105,92,5,.172)
        for ob in sc.objects:ob.hide_render=False
        shot(tag+'-appuis',990,680,.705,.154,23,13)
        if 'head' not in args:return
    if 'head' in args:
        shot(tag+'-face',830,800,.412,1.645,33,5)
        shot(tag+'-tempe',830,800,.415,1.645,90,3)
        return
    if 'full' in args:
        shot(tag,1134,1640,1.975,.91,22,5)
        shot(tag+'-face',980,1512,1.99,.91,0,2)
        shot(tag+'-dos',980,1512,1.99,.91,178,3)
        shot(tag+'-profil',980,1512,1.99,.91,90,3)
        return
    shot(tag,660,1020,1.99,.91,4,3)
    if 'more' in args:
        shot(tag+'-dos',660,1020,1.99,.91,156,5)
        shot(tag+'-profil',660,1020,1.99,.91,90,3)
        shot(tag+'-buste',920,920,.90,1.392,27,6)
if __name__=='__main__':start()
