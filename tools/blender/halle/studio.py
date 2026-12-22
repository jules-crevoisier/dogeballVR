"""Halle 10 · Blender 4.3. All dimensions in metres. Blender Z up, Godot -Z north."""
from pathlib import Path
from math import sin, cos, pi, tau, sqrt
from contextlib import contextmanager
import bpy, bmesh, json, os
from mathutils import Vector as V, Matrix as M
from mathutils.bvhtree import BVHTree

ROOT=Path(__file__).resolve().parents[3]
DEST=ROOT/'assets/models/halle'
SOURCE=Path(os.environ.get('HALLE_SOURCE',str(ROOT/'.scratch/Halle10')))
SOURCE.mkdir(parents=True,exist_ok=True)
layout=json.loads((ROOT/'maps/halle10.json').read_text())
ink='101928'; carbon='223042'; alloy='526478'; ash='8094a1'; white='dae4df'
rust='a14432'; fire='ff5220'; ice='0096fa'; brass='ffb544'; black='090f1a'
glow='c1feff!'; warm='ffdd95!'; red='ff4817!'; blue='13caff!'; lime='dfff5b!'
def team(s):return fire if s<0 else ice
def led(s):return red if s<0 else blue
def rot(a,axis='Z'):return M.Rotation(a,4,axis)
def tr(p):return M.Translation(p)
def reset():
    global xf,verts,faces,cols,weights,bone
    bpy.ops.wm.read_factory_settings(use_empty=True)
    xf=M.Identity(4)
    verts=[]; faces=[]; cols=[]; weights=[]; bone=None
@contextmanager
def local(p=(0,0,0),r=None):
    global xf
    old=xf
    xf=xf@tr(p)
    if r is not None:xf=xf@(rot(r) if isinstance(r,(int,float)) else r)
    try:yield
    finally:xf=old
def add(points,polys,c):
    o=len(verts)
    verts.extend([xf@V(p) for p in points])
    weights.extend([bone]*len(points))
    cols.extend([c]*len(points))
    faces.extend([tuple(o+j for j in f) for f in polys])
def loft(rows,c,caps=True):
    n=len(rows[0]); end=n*(len(rows)-1)
    f=[]
    for i in range(0,end,n):
        for j in range(n):
            k=(j+1)%n
            f.append((i+j,i+k,i+k+n,i+j+n))
    if caps:f.extend([tuple(reversed(range(n))),tuple(range(end,end+n))])
    add([v for row in rows for v in row],f,c)
def box(p,d,c,b=0,edge=0):
    x,y,z=[a*.5 for a in d]
    b=min(b,x*.96,y*.96)
    def row(h,e):
        w=x-e; t=y-e
        k=max(.001,b-e*.5)
        pts=[(-w+k,-t),(w-k,-t),(w,-t+k),(w,t-k),(w-k,t),(-w+k,t),(-w,t-k),(-w,-t+k)] if b else [(-w,-t),(w,-t),(w,t),(-w,t)]
        return [(p[0]+u,p[1]+v,p[2]+h) for u,v in pts]
    e=min(edge,z*.94,x*.4,y*.4)
    loft([row(-z,e),row(e-z,0),row(z-e,0),row(z,e)] if e else [row(-z,0),row(z,0)],c)
def line(a,b,w,c,h=None):
    v=V(b)-V(a)
    with local((V(a)+V(b))*.5,v.to_track_quat('Z','Y').to_matrix().to_4x4()):
        box((0,0,0),(w,h or w,v.length),c)
def lathe(p,profile,c,n=24):
    with local(p):
        loft([[(cos(i*tau/n)*r,sin(i*tau/n)*r,z) for i in range(n)] for z,r in profile],c)
def cyl(p,r,h,c,n=24):
    lathe(p,[(-h/2,r),(h/2,r)],c,n)
def band(p,r,w,h,c,n=48,start=0,end=tau):
    rings=[]
    for i in range(n+1):
        a=start+(end-start)*i/n
        rings.append([(p[0]+cos(a)*s,p[1]+sin(a)*s,p[2]+z) for s,z in ((r-w,-h/2),(r-w,h/2),(r,h/2),(r,-h/2))])
    loft(rings,c,abs(end-start)<tau-.001)
def deck(x,y,w,d,c,z=.005,a=0):
    with local((x,y,z),a):
        add([(-w/2,-d/2,0),(w/2,-d/2,0),(w/2,d/2,0),(-w/2,d/2,0)],[(0,1,2,3)],c)
def localmesh(name,ao=False):
    me=bpy.data.meshes.new(name)
    me.from_pydata(verts,[],faces)
    me.update()
    obj=bpy.data.objects.new(name,me)
    bpy.context.collection.objects.link(obj)
    bm=bmesh.new(); bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(me); bm.free(); me.update()
    attr=me.color_attributes.new(name='Surface',type='BYTE_COLOR',domain='POINT')
    me.color_attributes.active_color=attr
    me.color_attributes.render_color_index=0
    if ao:
        tree=BVHTree.FromPolygons(verts,faces)
        samples=[V((sin(i*2.4)*sqrt(1-(i/12)**2),cos(i*2.4)*sqrt(1-(i/12)**2),i/12)) for i in range(1,13)]
    for i,c in enumerate(cols):
        n=me.vertices[i].normal
        shade=1.
        if ao and not c.endswith('!') and n.length>.1:
            basis=n.to_track_quat('Z','Y')
            shade=.97
            for v in samples:
                t=tree.ray_cast(verts[i]+n*.012,basis@v,1.35)[3]
                if t is not None:shade-=.043*(1-t/1.35)
        attr.data[i].color_srgb=tuple(int(c[j:j+2],16)/255*shade for j in (0,2,4))+(0.04 if c.endswith('!') else 1.,)
    print(name,len(verts),'vertices',sum(len(f)-2 for f in faces),'triangles')
    return obj
def save(name):
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/(name+'.blend')),compress=True)
    bpy.ops.export_scene.gltf(filepath=str(DEST/(name+'.glb')),export_format='GLB',export_animations=False,
        export_vertex_color='ACTIVE',export_all_vertex_colors=True,export_materials='NONE',export_normals=True,
        export_tangents=False,export_texcoords=False,export_yup=True,export_skins=True)

def bumper(w,d,h,s,tall):
    # Floating composite shell on an armoured plinth, nested panel reveals.
    col=team(s); power=led(s)
    def layer(z0,z1,offset,c,e=0):
        box((0,0,(z0+z1)/2),(w-offset,d-offset,z1-z0),c,.136,e)
    layer(.0,.13,0,ink,.028)
    layer(.13,.185,.07,power)
    layer(.185,.24,.055,black)
    layer(.24,h-.21,.018,alloy,.045)
    layer(h-.21,h-.14,.03,ink)
    layer(h-.14,h-.113,.04,glow)
    layer(h-.113,h,.0,col,.03)
    layer(h,h+.009,.135,carbon)
    if tall:
        layer(1.43,1.76,.006,col,.03)
        layer(1.49,1.55,0,black)
    for i in range(4):
        width,depth=(d,w) if i%2 else (w,d)
        width-=.31
        with local((0,0,0),i*pi/2):
            with local((0,-depth/2+.011,0)):
                box((0,-.006,h/2), (width,.023,h-.57),carbon)
                box((0,-.019,h/2),(width-.045,.01,h-.64),ink)
                if width>.5:
                    for k in range(3):
                        line((-.15+.11*k,-.039,h/2-.079),(-.052+.11*k,-.039,h/2+.079),.054,col,.014)
                for side in (-1,1):
                    box((side*(width/2-.029),-.03,h/2),(.026,.02,h-.62),alloy)
                    box((side*(width/2-.059),-.03,h-.338),(.043,.02,.034),warm)
                if tall:
                    for k in range(5):box((0,-.03,.47+k*.068),(width*.7,.02,.026),alloy)
                    box((0,-.03,1.64),(width*.75,.018,.036),power)
    for k in [-1,1]:
        box((0,k*(d/2-.126),h+.012),(w-.39,.028,.012),ash)
    for k in range(4):
        deck(0,-.114+k*.076,.21,.038,black,h+.018)
def pad(s):
    lathe((0,0,0),[(0,.38),(.09,.38),(.14,.28),(.21,.26),(.28,.2),(.73,.2),(.89,.3),(.94,.3)],ink,12)
    cyl((0,0,.62),.212,.4,team(s),12)
    cyl((0,0,.88),.306,.04,led(s),12)
    band((0,0,.975),.264,.064,.043,glow,24)
    for k in range(4):
        with local(r=k*pi/2):box((.207,0,.52),(.1,.14,.56),alloy,.026,.027)
    band((0,0,.012),.50,.033,.01,team(s))
def court():
    # Paired truncated lanes with a clear 1.34 m central channel.
    box((0,0,-.43),(15.6,8.6,.82),ink,.26,.09)
    for i in range(-5,5):
        for j in range(-4,4):
            box((.75+1.5*i,.5+j,-.042),(1.494,.993,.084),'384956' if (i+j)%3 else '354553',.04)
    for b in layout['blocks']:
        a,t=b['min'],b['max']
        x,y=(t[0]+a[0])*.5,-(t[1]+a[1])*.5
        w,d=t[0]-a[0],t[1]-a[1]
        with local((x,y,0)):
            box((0,0,.005),(w+.26,d+.26,.004),ash,.22)
            box((0,0,.009),(w+.214,d+.214,.004),ink,.21)
            bumper(w,d,b['height'],1 if x>0 else -1,b['kind']=='tour')
    for p in layout['pads']:
        x,y=p['pos']
        with local((x,-y,0)):pad(1 if x>0 else -1)
    for s in (-1,1):
        col=team(s); power=led(s)
        with local(r=0 if s==1 else pi):
            # Goal pocket with clipped corners, timing ticks and chevrons.
            deck(6.34,0,1.25,6.94,col,.005)
            deck(6.34,0,1.13,6.87,carbon,.007)
            deck(5.58,0,.042,6.98,white)
            deck(7,0,.06,7,white)
            for i in range(26):
                deck(6.8,(i-12.5)*.255,.14,.044,col,.012)
                deck(7.18,(i-12.5)*.274,.18,.082,brass,.012,.45)
            for j in (-1,1):
                band((5.9,j*2.2,.015),.58,.08,.008,col)
                band((5.9,j*2.2,.015),.44,.023,.008,white)
                for k in range(3):
                    deck(5.29-.235*k,j*.245,.085,.568,white,.008,-j*.47)
                deck(3.47,3.49*j,7,.044,white)
                deck(3.5,3.36*j,6.94,.053,col)
            for i in range(14):deck(.001,1.4+i*.138,.095 if i%3==0 else .045,.035,ash,.008)
            deck(0,2.38,.025,2.12,white,.009)
            for i in range(12):deck(3.95,(i-5.5)*.56,.017,.24,ash,.007)
            # segmented rebound bands
            for j in range(2):
                count=8 if j==0 else 4
                length=14.75 if j==0 else 8
                with local(r=j*pi/2):
                    y=3.92 if j==0 else 7.42
                    box((0,y,.49),(length,.16,.98),ink)
                    box((0,y,.967),(length,.192,.066),alloy)
                    for k in range(count):
                        x=(k+.5-count/2)*length/count
                        lamp=power if j else led(s if x>0 else -s)
                        with local((x,y-.08,0)):
                            w=length/count-.055
                            box((0,-.013,.51),(w,.035,.68),carbon,.012,.012)
                            box((0,-.036,.89),(w-.07,.02,.025),lamp)
                            box((0,-.018,.12),(w-.18,.018,.05),alloy)
                            for q in range(4):
                                line((-.16+q*.087,-.044,.43),(-.06+q*.087,-.044,.59),.04,ash)
                            if j==0:
                                for q in (-1,1):
                                    box((q*(w/2-.112),-.032,.52),(.07,.012,.55),black)
                    for k in range(count*3):
                        deck((k+.5-count*1.5)*length/(count*3),y-.251,.22,.038,brass,.012)
    cyl((0,0,.008),1.27,.011,carbon,64)
    for r,w,c in [(1.31,.026,white),(1.23,.09,ink),(1.08,.015,ash),(.735,.038,alloy),(.49,.12,ink),(.40,.017,glow)]:
        band((0,0,.02),r,w,.006,c,64)
    for k in range(12):
        band((0,0,.026),1.208,.037,.005,led(1 if cos((k+.5)*tau/12)>0 else -1),6,k*tau/12+.018,(k+1)*tau/12-.018)
        with local(r=k*tau/12):
            deck(.87,0,.16 if k%3==0 else .07,.027,ash,.024)
    cyl((0,0,.018),.345,.012,black)
    for i in range(3):deck(.125*(i-1),0,.072,.296,lime,.027,-.37)

def gantry():
    # A railway shed with a curved clerestory, riveted lattice ribs and overhead service tracks.
    box((0,0,-2.16),(54,42,.35),ink)
    for s in (-1,1):
        col=team(s); power=led(s)
        with local(r=0 if s==1 else pi):
            box((0,6,-.58),(21.2,3.54,.58),carbon)
            for x in range(-10,11,2):
                box((x,5.88,-.263),(1.98,3.21,.055),alloy,.09)
                box((x,4.52,-.216),(1.72,.035,.01),warm)
            for h in (.18,.44,1):
                box((0,7.36,h),(20.8,.076,.057),brass)
            for x in range(-10,11):box((x,7.36,.33),(.055,.078,1.35),ink)
            for h in (-.35,2.1,5.15,5.47):
                box((0,10.48,h),(31,.71,.29),ink)
                box((0,10.11,h+.066),(30,.045,.086),ash)
            for k in range(-4,5):
                x=k*3.4
                # window bays and tall elevator shutters
                box((x,10.29,1.03),(3.3,.28,2.05),'31394b')
                for j in range(7):
                    box((x,10.13,.14+j*.26),(3.1,.066,.052),ink)
                box((x,10.27,3.61),(.088,.17,3.23),ink)
                box((x,10.37,7.1),(.12,.28,3.1),alloy)
                for j in range(4):
                    box((x-1.26+.84*j,10.42,3.57),(.043,.14,3.05),carbon)
                box((x,10.27,4.08),(3.35,.17,.057),carbon)
                box((x,10.05,2.04),(2.3,.09,.028),warm)
            for k in (-8.5,-5.1,-1.7,1.7,5.1,8.5):
                box((k,10.35,3.15),(.48,1.08,9.3),carbon,.1)
                box((k,9.75,2.07),(.26,.26,6.37),rust,.065)
                line((k,9.7,3.3),(k,7.35,6.73),.23,alloy)
                line((k,9.7,2.95),(k,7.35,6.38),.09,ink)
                box((k,9.59,1.83),(.061,.05,1.74),warm)
                for z in (0,2.9,5.2):
                    box((k,10.1,z),(.68,1.44,.15),ink,.09)
            # team entry docks
            box((11.62,0,3.1),(.68,20,10),carbon)
            box((10.15,0,-.55),(4.9,18,.59),alloy)
            for j in (-1,1):
                with local((10.78,j*5.96,2.36)):
                    box((0,0,0),(1.22,3.85,7.34),ink,.34)
                    box((-.54,0,0),(.62,3.08,6.84),alloy,.18)
                    box((-.92,0,.49),(.19,2.63,5.35),col,.07)
                    for k in range(6):
                        box((-1.03,0,-1.03+k*.15),(.044,2.32,.058),ink)
                    box((-.97,j*1.52,0),(.18,.09,6.67),power)
                    box((-.87,-j*1.68,0),(.18,.07,6.67),glow)
                    box((-.98,0,3.09),(.22,2.81,.16),white)
            # radial turbine with luminous sectors, recessed hub, blades and service struts
            with local((10.92,0,2.71),rot(pi/2,'Y')):
                cyl((0,0,.31),4.13,.6,black,64)
                band((0,0,0),4.06,.22,.85,alloy,72)
                band((0,0,-.43),3.93,.035,.04,power,80)
                band((0,0,-.05),3.59,.18,.57,ink,72)
                band((0,0,-.37),3.48,.065,.044,glow,72)
                for k in range(24):
                    a=tau*k/24
                    with local(r=a):
                        box((3.76,0,-.27),(.23,.097,.94),carbon)
                        line((1.09,-.22,.04),(3.38,.03,-.12),.137,alloy,.31)
                        box((3.67,0,-.61),(.16,.038,.15),warm)
                        band((0,0,-.53),3.25,.134,.24,col,4,0,.231)
                        if k%3!=0:band((0,0,-.677),3.24,.106,.017,power,4,.02,.224)
                cyl((0,0,-.14),1.81,.49,ink,48)
                band((0,0,-.428),1.76,.11,.08,col,48)
                band((0,0,-.49),1.538,.038,.08,power,48)
                cyl((0,0,-.51),1.38,.152,carbon,48)
            for y in (-7.82,-4.55,4.55,7.82):
                line((9.3,y,-.4),(9.3,y,6.3),.15,ink)
                line((9.28,y,6.1),(8.33,y,7.81),.17,alloy)
                box((9.22,y,3.6),(.042,.065,4.1),power)
            for h in (6.71,7.05):
                box((10.47,0,h),(.64,20,.172),ink)
            for y in (-5.85,5.85):
                box((10, y,6.85),(.3,4,.33),white)
                box((9.78,y,6.85),(.13,3.8,.206),glow)
            # off-axis high tension feeds
            for y in (5.1,6.15,8.2):
                box((0,y,6.86),(24,.166,.22),carbon)
                box((0,y,6.72),(24,.12,.045),warm if y==6.15 else ash)
            for x in (-7.05,0,7.05):
                with local((x,5.36,5.96)):
                    box((0,0,0),(3.76,.57,.27),ink,.12)
                    for j in (-1,1):
                        box((j*1.43,0,.43),(.05,.074,1.04),ink)
                        box((j*.89,0,-.138),(1.72,.46,.046),glow)
            # warm atmosphere behind the trusses
            for k in range(17):
                x=k*2.7-21
                h=4+(k*17%11)*.72
                box((x,19+(k%4),h/2-1),(2.67,3.5,h+2),'3a5164')
                box((x+.4,19+(k%4),h+.2),(1.58,2,.61),alloy)
                if k%3==0:
                    cyl((x,19,h+1.6),.2,3.4,ink,8)
                    cyl((x,19,h+3.33),.2,.1,red,8)
                for j in range(4):
                    box((x,17.21+k%4,h-.6-.67*j),(1.96,.07,.092),warm if (j+k)%3 else alloy)
    # double lattice vault
    for k in range(-3,4):
        x=k*3.4
        def arc(j,r):return (x,r*sin(j*pi/24),2.18+.82*r*cos(j*pi/24))
        for j in range(-9,9):
            for r in (9.93,10.84):line(arc(j,r),arc(j+1,r),.17,carbon,.32)
            line(arc(j,9.93),arc(j+.5,10.84),.094,ash)
            line(arc(j+.5,10.84),arc(j+1,9.93),.094,ash)
            if j%3!=0:line(arc(j,9.8),arc(j+1,9.8),.044,warm)
        for j in (-1,1):
            box((x,j*9.23,3.17),(.33,.56,6.86),ink,.082)
            box((x,j*8.94,3.57),(.069,.034,3.8),warm)
    for j in range(-10,11):
        y=10.82*sin(j*pi/24); z=2.18+8.87*cos(j*pi/24)
        box((0,y,z),(25,.1,.152),carbon)
        if abs(j) in (4,5,8,9):
            with local((0,y,z),rot(-j*pi/24,'X')):
                box((0,0,0),(26,1.49,.085),ink)
    # Double-sided signage and feeder rails
    box((0,-8.56,3.7),(6.9,.34,1.56),ink,.1,.047)
    box((0,-8.35,3.07),(6.5,.052,.04),warm)
    for s in (-1,1):
        box((s*2.88,-8.52,5.62),(.092,.12,2.45),carbon)
        box((s*3.4,-8.33,3.7),(.07,.1,1.32),led(s))
        for j in range(3):
            with local((0,s*(7.95+j*.26),1.6+j*.27),rot(pi/2,'Y')):
                cyl((0,0,0),.121,20,brass if j==0 else carbon,10)
                for k in range(-4,5):cyl((0,0,k*2.29),.149,.14,ink,10)
    # Suspended scoreboard cassette
    box((0,7.26,4),(4.82,.38,2.58),carbon,.15,.08)
    box((0,7.051,4),(4.56,.062,2.31),black,.025)
    box((0,7.045,2.793),(3.58,.084,.034),lime)
    for s in (-1,1):
        box((s*1.79,7.3,6.55),(.12,.19,2.86),black)
        box((s*2.45,7.13,4),(.092,.18,2.04),led(s))

# Both athletes use the IK contract used by AvatarBody. No external rig or model.
jersey='00ff00'
def sculpt(p,rows,c,n=16,square=.79):
    def curve(t):return (1 if t>=0 else -1)*abs(t)**square
    with local(p):
        loft([[(curve(cos(i*tau/n))*w,curve(sin(i*tau/n))*d+(offset[0] if offset else 0),h)
            for i in range(n)] for h,w,d,*offset in rows],c)
def oval(p,w,d,h,c,n=12):
    sculpt(p,[(h*sin(j*pi/8),w*cos(j*pi/8),d*cos(j*pi/8)) for j in range(-3,4)],c,n,.94)
def athlete(variant):
    global bone
    reset()
    heavy=variant==0
    arm=bpy.data.armatures.new('H10')
    rig=bpy.data.objects.new('Athlete',arm)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.object.mode_set(mode='EDIT')
    def joint(name,a,b,parent=None):
        j=arm.edit_bones.new(name);j.head=a;j.tail=b
        if parent:j.parent=arm.edit_bones[parent]
    joint('root',(0,0,0),(0,0,.2))
    joint('pelvis',(0,0,.94),(0,0,1.43),'root')
    joint('chest',(0,0,1.11),(0,0,1.43),'pelvis')
    joint('neck_01',(0,0,1.43),(0,0,1.555),'chest')
    joint('Head',(0,0,1.555),(0,0,1.81),'neck_01')
    shoulder=.203 if heavy else .189
    for s,k in ((-1,'l'),(1,'r')):
        def limb(name,points,parent):joint(name+'_'+k,*points,parent)
        x=shoulder*s
        limb('upperarm',[(x,0,1.408),(x,0,1.099)],'chest')
        limb('lowerarm',[(x,0,1.099),(x,0,.805)],'upperarm_'+k)
        limb('hand',[(x,0,.805),(x,0,.647)],'lowerarm_'+k)
        x=.106*s
        limb('thigh',[(x,0,.933),(x,0,.513)],'pelvis')
        limb('calf',[(x,0,.513),(x,0,.103)],'thigh_'+k)
        limb('foot',[(x,0,.103),(x,.15,.103)],'calf_'+k)
    bpy.ops.object.mode_set(mode='OBJECT')
    bone='pelvis'
    # A lightweight spine gives the shoulders their own rotation.
    # The jersey follows the upper body, the waistband follows the pelvis.
    suit='182333'; rubber='0d141e'; salt='e3edf2'; titanium='667a8b'
    visor='ff00ff'
    bone='pelvis'
    sculpt((0,0,0),[(.848,.115,.076),(.903,.154,.107),(.97,.156,.118), (1.017,.143,.104),
        (1.08,.129,.094),(1.185,.147,.10)],suit,20,.89)
    sculpt((0,0,.982),[(0,.159,.118),(.037,.155,.112),(.045,.151,.108)],rubber)
    for s in (-1,1):
        for i in range(3):
            with local((s*.128,0,1.04+i*.031),rot(s*.07,'Y')):
                oval((0,0,0),.02,.067,.017,carbon)
    bone='chest'
    # Athletic silhouette with curved side panels, a raised collar, team yoke and compression underlayer.
    w=.193 if heavy else .176
    sculpt((0,0,0),[(1.063,.133,.097),(1.105,.141,.106),(1.202,w-.035,.115),
        (1.32,w,.131,.006),(1.385,w-.01,.102,.003),(1.428,w-.017,.088),
        (1.477,.086,.07),(1.49,.066,.059)],suit,24,.91)
    sculpt((0,0,0),[(1.174,w-.035,.115),(1.215,w-.023,.123),(1.31,w+.006,.139,.009),
        (1.368,w+.016,.138,.007),(1.409,w+.011,.112),(1.461,.14,.094),(1.48,.093,.078)],jersey,24,.83)
    # Rear shield and race number.
    box((0,-.132,1.315),(.184,.026,.188),rubber,.027,.009)
    box((0,-.151,1.401),(.112,.007,.008),jersey)
    for x,num in ((-.036,'0'),(.036,str(variant+1))):
        for j,(u,v,ww,hh) in enumerate([(0,.05,.058,.018),(.021,.025,.018,.052),(.021,-.025,.018,.052),(0,-.05,.058,.018),(-.021,-.025,.018,.052),(-.021,.025,.018,.052),(0,0,.058,.018)]):
            if j in {'0':[0,1,2,3,4,5],'1':[1,2],'2':[0,1,6,4,3]}[num]:
                box((x+u,-.148,1.314+v),(ww,.009,hh),salt)
    for s in (-1,1):
        for i in range(2):
            for j in range(6):
                def edge(k):
                    x=k/6
                    return (s*.133*x, .154+.007*i-.036*x*x, 1.278+i*.036+.062*x)
                line(edge(j),edge(j+1),.023,salt if i else rubber,.017)
        with local((s*(w-.027),.03,1.303),rot(s*.22,'Y')):
            oval((0,0,0),.037,.084,.162,suit)
        with local((s*.114,.108,1.413),rot(-s*.36,'Z')):
            box((0,0,0),(.04,.042,.084),rubber,.011,.007)
            box((0,.024,0),(.017,.006,.04),glow)
        line((s*.129,-.095,1.412),(s*.084,-.116,1.24),.029,rubber,.02)
    cyl((0,0,1.485),.082,.031,rubber,20)
    cyl((0,0,1.493),.084,.008,jersey,20)
    bone='neck_01'
    sculpt((0,0,1.49),[(-.052,.07,.07),(.012,.065,.063),(.088,.063,.071),(.118,.076,.083)],rubber)
    bone='Head'
    # An unbroken smoked face shield follows the jaw up to the temples.
    with local((0,.009,1.544)):
        shell=salt if not heavy else carbon
        sculpt((0,0,0),[(-.015,.043,.049,.043),(.0,.064,.074,.033),(.049,.084,.101,.012),
            (.103,.096,.114),(.166,.098,.116),(.205,.083,.101),(.225,.053,.066),(.236,.027,.039)],rubber,24,.92)
        sculpt((0,0,0),[(.058,.09,.089,-.018),(.124,.107,.116,-.008),(.17,.103,.119,-.006),
            (.207,.09,.104,-.008),(.238,.067,.082,-.008),(.253,.036,.048,-.006),(.256,.017,.024,-.004)],shell,24,.92)
        def glass(t,z,r=1.):
            a=abs(t)
            return (.111*r*sin(t),.141*r*cos(t)+.003,z+.021*a*a)
        def shield(rows,c):
            pts=[glass(-1.27+2.54*i/24,z,r) for z,r in rows for i in range(25)]
            polys=[]
            for j in range(len(rows)-1):
                for i in range(24):
                    k=j*25+i
                    polys.append((k,k+25,k+26,k+1))
            add(pts,polys,c)
        shield([(.041,.81),(.067,.982),(.114,1.04),(.157,1.01),(.17,.84)],rubber)
        shield([(.062,.982),(.081,1.026),(.117,1.058),(.152,1.031),(.161,.997)],visor)
        shield([(.155,1.035),(.165,1.017),(.182,.78)],jersey if heavy else salt)
        shield([(.077,1.033),(.082,1.036)],glow if not heavy else jersey)
        for s in (-1,1):
            with local((s*.097,-.013,.11),rot(pi/2,'Y')):
                cyl((0,0,0),.048,.025,rubber,16)
                cyl((0,0,s*.015),.039,.014,jersey,16)
                cyl((0,0,s*.023),.021,.006,titanium,12)
            line((s*.093,.014,.078),(s*.046,.106,.019),.023,shell)
            line((s*.08,-.064,.113),(s*.037,-.117,.107),.018,jersey)
        box((0,-.127,.114),(.067,.01,.017),glow,.004)
        if not heavy:
            for i in (-1,1):line((i*.017,-.068,.235),(i*.017,.051,.243),.012,jersey)
        else:
            for j in range(3):box((0,.113,.02+j*.01),(.047+j*.008,.009,.005),titanium)
    for s,k in ((-1,'l'),(1,'r')):
        x=shoulder*s
        bone='upperarm_'+k
        with local((x,0,1.408)):
            # Deltoid, triceps and tapered compression sleeve.
            sculpt((0,0,0),[(-.327,.047,.046),(-.27,.05,.059),(-.192,.064,.074,.005),
                (-.146,.065,.079,.005),(-.09,.062,.068),(-.025,.062,.069),(.024,.048,.057)],suit,16,.91)
            sculpt((0,0,0),[(-.121,.068,.079),(-.053,.079,.092),(-.014,.08,.092),
                (.027,.072,.077),(.056,.05,.063),(.069,.024,.038)],jersey,20,.94)
            cyl((0,0,-.124),.078,.016,salt if not heavy else rubber,16)
            for i in range(variant+1):
                with local((s*.078,i*.027-.014,-.028),rot(.24,'X')):
                    box((0,0,0),(.009,.013,.067),salt)
            cyl((0,0,-.221),.067,.023,jersey,16)
        bone='lowerarm_'+k
        with local((x,0,1.099)):
            oval((0,0,0),.052,.059,.058,rubber)
            sculpt((0,0,0),[(-.309,.037,.038),(-.24,.04,.044),(-.17,.048,.052),(-.094,.06,.065),
                (-.058,.059,.064),(-.016,.046,.048)],suit,16,.92)
            with local((s*.044,.006,-.149),rot(-s*.108,'Y')):
                sculpt((0,0,0),[(-.095,.012,.03),(-.062,.019,.049),(.054,.022,.061),
                    (.096,.015,.039)],salt if not heavy else jersey,12,.73)
                box((s*.022,0,.016),(.008,.015,.098),rubber,.003)
            cyl((0,0,-.253),.05,.058,rubber,16)
            cyl((0,0,-.232),.052,.01,jersey,16)
            cyl((0,0,-.259),.051,.006,glow,16)
        bone='hand_'+k
        with local((x,0,.805)):
            oval((0,0,-.043),.038,.052,.059,rubber)
            for f in range(4):
                with local((0,(f-1.5)*.021,-.077),rot(s*.32,'Y')):
                    oval((0,0,-.026),.019,.012,.039-abs(f-1)*.004,carbon,8)
                    oval((-s*.016,0,-.051),.017,.012,.022,rubber,8)
            oval((-s*.03,.039,-.057),.021,.022,.036,carbon,8)
            box((s*.034,0,-.045),(.012,.058,.048),jersey,.005)
        x=s*.106
        bone='thigh_'+k
        with local((x,0,.933)):
            sculpt((0,0,0),[(-.44,.053,.064),(-.37,.06,.067),(-.321,.066,.081,.006),
                (-.21,.084,.098,.011),(-.146,.094,.108),(-.08,.098,.116,-.01),(.02,.083,.106,-.014)],suit,18,.9)
            sculpt((0,0,0),[(-.164,.097,.112),(-.066,.099,.119,-.01),(.023,.084,.112,-.014)],carbon,16,.84)
            with local((s*.088,0,-.161),rot(s*.164,'Y')):
                sculpt((0,0,0),[(-.135,.011,.034),(-.087,.017,.059),(.101,.021,.081),(.127,.01,.054)],jersey,12,.72)
                box((s*.021,0,.021),(.009,.013,.11),salt,.003)
            cyl((0,.003,-.337),.075,.019,rubber,16)
        bone='calf_'+k
        with local((x,0,.513)):
            oval((0,0,0),.066,.073,.071,rubber,16)
            sculpt((0,0,0),[(-.427,.039,.043),(-.298,.043,.05,-.012),(-.217,.057,.073,-.019),
                (-.151,.065,.078,-.017),(-.104,.063,.072,-.009),(-.018,.056,.06)],suit,16,.92)
            sculpt((0,.055,-.01),[(-.08,.032,.018),(-.046,.058,.023),(.014,.064,.033),
                (.063,.048,.02)],carbon if not heavy else titanium,12,.7)
            box((0,.086,.004),(.064,.009,.011),jersey,.003)
            with local((0,.046,-.186),rot(-.053,'X')):
                sculpt((0,0,0),[(-.117,.025,.012),(-.073,.04,.019),(.09,.049,.02),(.12,.022,.017)],jersey,12,.77)
            for i in range(2):cyl((0,-.005,-.313-i*.018),.056,.009,salt,16)
        bone='foot_'+k
        with local((x,0,.103)):
            box((0,.046,-.09),(.126,.264,.023),rubber,.047,.008)
            sculpt((0,0,0),[(-.084,.063,.135,.046),(-.063,.065,.135,.046),(-.048,.062,.127,.046)],salt,16,.7)
            sculpt((0,0,0),[(-.054,.061,.126,.044),(-.025,.059,.124,.043),(.019,.059,.083,.0),
                (.06,.054,.064,-.007)],suit,16,.73)
            for i in range(3):box((0,.071+i*.019,.015-.013*i),(.084,.008,.009),jersey,.002)
            box((0,-.078,-.015),(.091,.018,.052),jersey,.008,.005)
            line((s*.061,-.036,-.006),(s*.058,.114,-.044),.015,jersey)
    obj=localmesh('Sprint' if variant else 'Impact')
    # Continuity around the visor and suit, hard breaks at armour seams.
    for poly in obj.data.polygons:poly.use_smooth=True
    obj.data.set_sharp_from_angle(angle=pi*.238)
    obj.parent=rig
    for b in sorted(set(weights)):
        g=obj.vertex_groups.new(name=b)
        g.add([j for j,name in enumerate(weights) if name==b],1,'REPLACE')
    mod=obj.modifiers.new('Sport','ARMATURE')
    mod.object=rig
    save('sprint' if variant else 'impact')

def balcony():
    # Exhibition deck. Player stands at the origin and looks north over the hall.
    for j in range(32):
        with local(r=j*tau/32):
            a=pi/32
            def tile(r,R,h,c):
                row=[(x*cos(a),k*x*sin(a)*.989,h) for k,x in [(-1,r),(-1,R),(1,R),(1,r)]]
                add(row,[(0,1,2,3)],c)
            tile(.8,2.4,.001,carbon)
            tile(2.42,4.14,.001,alloy)
            if j not in (6,7,8,9,10):
                box((4.28,0,1.8),(.36,.835,4.86),ink,.046)
                box((4.083,0,1.66),(.07,.77,3.54),carbon,.025,.014)
                box((4.029,0,1.69),(.062,.66,3.06),black,.02)
                for k in (0,1,2,3):box((3.987,0,2.22+k*.073),(.041,.47,.029),alloy)
                box((4,0,.24),(.08,.69,.067),glow)
                box((4,0,3.46),(.08,.8,.034),warm)
                if j%2==0:
                    box((4.012,-.384,1.86),(.28,.11,3.88),alloy,.041)
                    box((3.86,-.384,1.86),(.022,.032,2.15),glow)
            else:
                for h in (.28,.44,.89):box((4.08,0,h),(.084,.81,.053),alloy)
                box((4.08,-.396,.43),(.069,.068,.92),carbon)
            box((3.88,0,3.74),(.833,.738,.24),carbon,.08,.04)
            box((3.83,0,3.603),(.53,.19,.04),glow)
            deck(2.24,0,.23,.062,brass,.012)
    cyl((0,0,-.12),4.3,.235,ink,64)
    cyl((0,0,4.38),4.51,.22,black,64)
    cyl((0,0,.002),.79,.018,carbon,64)
    for r,w,c in [(.77,.023,glow),(.63,.014,alloy),(2.41,.054,ink),(3.89,.058,glow)]:
        band((0,0,.011),r,w,.009,c,64)
    for i,r in enumerate([1.,1.16,2.31,2.62,3.46,4.1]):
        band((0,0,4.08),r,.086,.34,alloy if i%2 else ink,64)
        band((0,0,3.9),r,.04,.05,warm if i%2 else glow,64)
    for s in (-1,1):
        col=team(s); power=led(s)
        with local((2.29*s,2.19,0),-s*pi*.246):
            lathe((0,0,0),[(0,.81),(.08,.81),(.147,.75),(.211,.68),(.42,.68),(.456,.76),(.51,.76)],black,48)
            cyl((0,0,.289),.688,.16,col,48)
            for z,r in [(.076,.815),(.431,.735),(.516,.703)]:band((0,0,z),r,.028,.024,power,48)
            band((0,0,.518),.573,.018,.02,glow)
            cyl((0,0,.519),.41,.01,ink)
            for k in range(12):
                with local(r=k*pi/6):deck(.49,0,.061,.023,ash,.528)
            for k in (-1,1):
                line((k*.85,.35,.3),(k*.85,.35,3.16),.132,carbon)
                line((k*.849,.274,.51),(k*.849,.274,2.92),.032,power)
            with local((0,.445,1.53),rot(pi/2,'X')):
                cyl((0,0,0),1.209,.09,black,48)
                band((0,0,.06),1.172,.123,.14,col)
                band((0,0,.16),1.071,.026,.13,power)
                band((0,0,.081),.976,.021,.06,alloy)
                for k in range(32):
                    with local(r=k*pi/16):box((.888,0,.091),(.1 if k%4==0 else .03,.013,.024),white)
            box((0,0,3.14),(1.86,.52,.18),ink,.076,.032)
            box((0,0,3.037),(1.39,.33,.041),glow)
def ball():
    reset()
    # Six recessed luminous seams and polar rubber grips.
    profile=[(.086*sin(k*pi/24),.086*cos(k*pi/24)) for k in range(-11,12)]
    lathe((0,0,0),profile,'172036',32)
    for k in range(6):
        with local(r=k*pi/3):
            rows=[]
            for j in range(-7,8):
                t=j*pi/18
                rows.append([(.09*cos(t)*cos(a),.09*cos(t)*sin(a),.09*sin(t)) for a in [l*.098 for l in range(-5,6)]])
            for j in range(14):
                add(rows[j]+rows[j+1],[(i,i+1,i+12,i+11) for i in range(10)],white if k%2 else 'e6fb36')
    for s in (-1,1):
        cyl((0,0,.084*s),.033,.01,black)
        cyl((0,0,.09*s),.021,.003,lime)
        band((0,0,.081*s),.037,.003,.004,glow,32)
    localmesh('Flux')
    save('flux')

def floor_map():
    """RGB data map: soft occlusion, moving highlights' roughness and panel wear."""
    import numpy as np
    w,h=1024,512
    z,x=np.mgrid[0:h,0:w].astype(np.float32)
    x=(x+.5)/w*15-7.5
    z=4-(z+.5)/h*8
    rng=np.random.default_rng(42)
    def noise(px,py):
        u=(x+7.5)*px/15
        v=(z+4)*py/8
        j=u.astype(int); k=v.astype(int)
        a=rng.random((py+1,px+1))
        s=u-j;t=v-k
        return (a[k,j]*(1-s)+a[k,j+1]*s)*(1-t)+(a[k+1,j]*(1-s)+a[k+1,j+1]*s)*t
    def ao(dx,dz):
        return 1-np.exp(-np.hypot(np.maximum(0,dx),np.maximum(0,dz))*4.3)*.84
    d=np.ones_like(z)
    for block in layout['blocks']:
        a,b=block['min'],block['max']
        dx=x-(a[0]+b[0])/2;dz=z-(a[1]+b[1])/2
        w2=(b[0]-a[0])/2;h2=(b[1]-a[1])/2
        d*=ao(abs(dx)-w2,abs(dz)-h2)
        shift=block['height']*.51
        for f in np.linspace(.07,1,7):
            d*=.92+.08*ao(abs(dx-shift*f)-w2,abs(dz-shift*f*.47)-h2)
    for pad_def in layout['pads']:
        a,b=pad_def['pos']
        d*=ao(np.hypot(x-a,z-b)-.38,0)
    grit=noise(1024,512)
    smudge=noise(12,9)*.35+noise(62,23)*.3+noise(160,94)*.14+grit*.21
    edge=np.minimum(abs((x+.75)%1.5-.75),abs((z+.5)%1-.5))
    wear=np.clip((.026-edge)*39,0,1)*(.35+.65*grit)
    a=np.stack([d,smudge,wear,np.ones_like(d)],axis=2).astype(np.float32)
    image=bpy.data.images.new("Dalles",width=w,height=h,alpha=False)
    image.colorspace_settings.name='Non-Color'
    image.pixels.foreach_set(a.ravel())
    image.filepath_raw=str(DEST/'dalles.png')
    image.file_format='PNG'
    image.save()

def equipment():
    reset()
    box((0,0,.2),(.384,.384,.37),ink,.054,.03)
    for z in (.054,.346):
        box((0,0,z),(.409,.409,.081),brass,.054,.014)
        box((0,0,.2+(z-.2)*.61),(.396,.396,.013),warm,.056)
    for j in range(4):
        with local(r=j*pi/2):
            box((0,-.196,.2),(.193,.016,.147),carbon,.008)
            box((0,-.207,.2),(.117,.012,.031),lime)
            box((0,-.207,.2),(.031,.012,.117),lime)
            box((.124,-.183,.2),(.039,.042,.262),alloy,.013)
            box((-.124,-.183,.2),(.039,.042,.262),alloy,.013)
    localmesh('Module')
    save('module')
    reset()
    # Open radial guard avoids masking the ball.
    with local(r=rot(pi/2,'X')):
        cyl((0,0,0),.068,.054,carbon,12)
        band((0,0,0),.29,.018,.024,ink,12)
        band((0,0,0),.279,.011,.029,blue,12)
        band((0,0,0),.085,.016,.047,glow,12)
        for k in range(6):
            with local(r=k*pi/3):
                box((.172,0,0),(.21,.02,.018),alloy)
                box((.27,0,0),(.043,.061,.041),white,.008,.004)
                band((0,0,0),.22,.006,.013,blue,5,.11,.93)
    localmesh('Garde')
    save('garde')
    reset()
    lathe((0,0,0),[(.089*sin(k*pi/16),.089*cos(k*pi/16)) for k in range(-7,8)],black,24)
    for j in range(3):
        with local(r=rot(pi/2,'Y')@rot(j*pi/3,'X')):
            band((0,0,0),.091,.007,.009,red,32)
    for s in (-1,1):
        cyl((0,0,s*.082),.042,.016,carbon,12)
        cyl((0,0,s*.091),.028,.006,red,12)
    localmesh('Surcharge')
    save('surcharge')

if __name__=='__main__':
    equipment()
    floor_map()
    # Sources des premiers prototypes, à reconstruire uniquement sur demande.
    # Les modèles présentés sur la coursive viennent de duo.py, galerie.py et flux.py.
    if os.environ.get('H10_LEGACY')=='1':
        for i in (0,1):athlete(i)
        ball()
