"""Anatomical lasts, stitched footwear and articulated gloves for Blender 4.3.
All profile and fitting measurements in this module are in millimetres.
X points to the outside of the right shoe, Y to the toe, Z up.
"""
from math import sin, cos, pi, tau, sqrt, exp
from mathutils import Vector
import numpy as np


def curve(points):
    """Shape-preserving cubic Hermite interpolation for pattern pieces."""
    p=np.asarray(points,float)
    x,y=p[:,0],p[:,1:]
    slopes=np.diff(y,axis=0)/np.diff(x)[:,None]
    a,b=slopes[:-1],slopes[1:]
    d=np.zeros_like(y)
    d[0],d[-1]=slopes[0],slopes[-1]
    d[1:-1]=np.divide(2*a*b,a+b,out=np.zeros_like(a),where=a*b>0)
    def sample(t):
        j=max(0,min(len(x)-2,int(np.searchsorted(x,t))-1))
        l=x[j+1]-x[j]
        v=min(1.,max(0.,(t-x[j])/l))
        return y[j]+(y[j+1]-y[j])*(v*v*(3-2*v))+l*v*(1-v)*(d[j]*(1-v)-d[j+1]*v)
    return sample


# longitudinal section, half width, lateral offset, outsole bottom, welt, top of upper.
last=curve([(-85,2,1,13,44,106),(-84,12,1,11,45,111),(-78,27,1,6,44,123),
    (-68,38,1,2,42,134),(-49,45,1,.6,40,130),(-28,47,1,.6,37,123),
    (0,46,2,3,33,119),(23,43,4,10,30,121),(45,42,5,12,28,114),
    (68,47,6,5,25,98),(89,53.5,6,1,23,85),(118,59.5,6,.5,21,76),
    (142,60,4,1,21,70),(163,56,1,3,23,65),(178,50,-2,6,25,59),
    (193,39,-6,11.8,29.,55),(202,24.5,-8,15.75,31.4,49.),(205,13.7,-9,16.75,32,44.),
    (206,2.1,-9,17.1,32.6,40.5)])
# Additional points along curves on the desktop mesh, restrained at distance.
def steps(values,k):
    return [a+(b-a)*t/k for a,b in zip(values,values[1:]) for t in range(k)]+[values[-1]]


def shoe(g,s,blue,lod):
    # lod 0 = editable closeup, 1 = desktop, 2 = mobile
    close=lod==0
    mobile=lod==2
    fine=(3,2,1)[lod]
    def mm(x,y,z):
        return Vector((s*x*.001,y*.001,(z-103)*.001))
    def cap(pieces,material):
        g.loft(pieces,material,True)
    def strip(rows,material,direction=(0,0,1)):
        start=len(g.verts)
        g.loft(rows,material,False,False)
        for i in range(start,len(g.verts)):g.orient[i]=Vector(direction)
    def stitch(path,width,material):
        g.wire(path,width*.001,material,6 if not close else 8)
    def post(a,b,r,material):
        g.tube(a,b,r*.001,material,10 if not close else 14)
    def pattern(points):
        if mobile:return points
        sample=curve(points)
        return [(y,*sample(y)) for y in steps([p[0] for p in points],fine+1)]
    def sole_edge(y,t,edge,extra=0):
        w,c,low,top,_=last(y)
        arch=exp(-((y-39)/42)**2)
        return mm(c+edge*(w-(1.4*t if t<1 else 1.4)+extra),y,
                  low+(top-low)*t+(1-t)*arch*(2.5-edge*3.1))
    sole=steps([-85,-82,-75,-64,-45,-20,4,36,60,88,117,147,170,188,198,204,206],fine)
    def deck(ys,profile,material):
        rings=[]
        for y in ys:
            ring=[]
            for e in (-1,1):
                for v,offset in (profile if e==1 else profile[::-1]):
                    ring.append(sole_edge(y,v,e,offset))
            rings.append(ring)
        cap(rings,material)

    # Split gum tread wraps the toe. Sillage has a working negative space in the heel.
    heelMat='Tread' if blue else 'Gum'
    deck(sole,[(0.,-3),(.06,-.2),(.224,.1)],heelMat)
    deck(sole,[(.48 if blue else .19,0),(.72,.33),(.92,-.43),(1.,-2.1)],'Foam')
    if blue:
        for seg in [[-85,-78,-65,-52],[16,23,34,41,57,79,112,150,170,188,198,204,206]]:
            deck(steps(seg,fine),[(.212,-.35),(.55,.35)],'Foam')
        # A bowed return on the sole joins its upper rail around a dark recessed bridge.
        bridge=[]
        for y in [-54,-40,-20,-6,16]:
            w,c,l,u,_=last(y)
            bridge.append([mm(c+v*(w-13),y,l+(u-l)*t) for v,t in [(-1,.21),(1,.21),(1,.555),(-1,.555)]])
        cap(bridge,'Tread')
        for e in (-1,1):
            stitch([sole_edge(y,t,e,.1) for y,t in [(-57,.54),(-48,.51),(-34,.469),(-16,.46),(4,.507),(16,.56)]],1.45,'Foam')
    else:
        for e in (-1,1):
            stitch([sole_edge(y,.505,e,.065) for y in sole[2:-4]],.82,'Umber')
    # Reinforced rounded toe, folded over the lip and tied into the sidewall.
    for e in (-1,1):
        crown=pattern([(166,.12,.221),(176,.12,.424),(193,.16,.643),(201,.167,.736),
                       (204,.17,.768),(206,.156,.777)])
        strip([[sole_edge(y,t,e,1.08) for t in (a,b)] for y,a,b in crown],heelMat,(s*e,1,-.15))
    cap([[mm(c+u*(w+1.12),y,l+(v-l)*h) for u,h in [(-1.,.092),(-1.,.736),(1.,.736),(1.,.092)]]
        for y in [204.8,205.9,206.14] for w,c,l,v,_ in [last(y)]],heelMat)
    # Herringbone under the heel and forefoot. The flex gap is left open under the arch.
    def tread(y,a,depth=0):
        w,c,l,top,_=last(y)
        return mm(c+a*(w-6.25),y,l+exp(-((y-39)/42)**2)*(2.5-a*3.1)-depth)
    if not mobile:
        groove=[-68,-54,-40,-26,-12,2,68,82,96,110,124,138,152,166,180,193]
        if close:groove=[-69,-57,-45,-33,-21,-9,3,65,77,89,101,113,125,137,149,161,173,185,194]
        for i,y in enumerate(groove):
            lift=1.48 if close else .82
            for sign in (-1,1):
                shape=[]
                for t in ([.094,.316,.704,.955] if close else [.086,.483,.978]):
                    d=y+(-5 if i%2 else 5)*t
                    shape.append([tread(d+offset,t*sign,h) for offset,h in [(-3.,.05),(-2.31,lift),(2.31,lift),(3.,.05)]])
                cap(shape,'Umber' if not blue else 'Rubber')
        if close:
            for y in (-40,124):
                # Twin pivot pads under heel and ball of foot. The bands flex separately.
                for radius in (5,10,15):
                    arc=[]
                    for i in range(48):
                        t=tau*i/48
                        yy=y+radius*cos(t)
                        w=last(yy)[0]-6.25
                        arc.append(tread(yy,radius*sin(t)/w,1.77))
                    g.wire(arc,.00153,'Foam' if radius==5 else heelMat,7,True)
        for y in [-50,-19,107,139,172]:
            cap([[tread(y+t,u+v,d) for v,d in [(-.041,-.25),(-.038,1.),(.038,1.),(.041,-.25)]]
                 for t,u in [(-7,.0),(-1,.11),(7,.0)]],'Skin')
    # Rebated flex grooves in the rubber at toe-off. No detached box lugs.
    if not mobile:
        for e in (-1,1):
            for y in (-58,-46,-34,-22,82,96,110,124,138,152,166,180):
                stitch([sole_edge(y,.027,e,-.16),sole_edge(y+1.6,.131,e,.36),
                        sole_edge(y+3.,.294,e,.16)],.855,'Umber' if not blue else 'Ink')

    # Cross sections wrap from the featherline over the instep. A cut in the
    # upper follows the rear collar so the player's ankle enters the shoe.
    profile=curve([(0,.939),(.115,.99),(.236,.985),(.49,.895),(.69,.774),(.842,.623),(.933,.433),(.98,.235),(1.,0)])
    def side(y,v,e,offset=0):
        w,c,l,top,roof=last(y)
        undercut=(1.2+max(0,-e)*5.45)*exp(-((y-36)/34)**2)
        trim=1.62+undercut+abs(v-.32)*1.5
        width=max(.95,w-trim)*profile(v)[0]
        if blue:
            roof-=9.5*exp(-((y+16)/53)**2)
        return mm(c+e*(width+offset),y,top-1.6+v*(roof-top+1.6))
    def dorsal(y,t,h=0):
        # t=0 is the tongue centre, t=1 is the outermost edge of the vamp.
        w,c,l,top,roof=last(y)
        v=1-abs(t)**2*.413
        a=side(y,v,-1 if t<0 else 1)
        return a+Vector((0,0,h*.001))
    def opening(y):
        return .72+.28*min(1.,max(0,abs(y+13)/54)**3.6)
    upper_y=steps([-82,-78,-67,-52,-31,-10,10,29,44,59,80,113,142,164,183,196,202,205,206],fine)
    def make_upper(y):
        q=opening(y)
        vals=[0,.18,.47,.77,.94,1] if mobile else [0,.12,.27,.47,.62,.78,.9,.967,1]
        outer=[side(y,v*q,-1) for v in vals]
        inner=[side(y,v*q,1) for v in vals[::-1]]
        # Drop the insole below the foam rim, allowing the ankle into a real cavity.
        depth=.035*min(1.,(1.-q)*8)
        return outer+[p+Vector((0,0,-depth)) for p in (outer[-1],inner[0])]+inner
    # Close the centre seam with a *single* vertex where both halves meet.
    # A degenerate strip there makes the LOD simplifier create invalid normals.
    vertices=[];rings=[];polys=[]
    for y in upper_y:
        ring=[]
        row=make_upper(y)
        for i,p in enumerate(row):
            if i>0 and (row[i-1]-p).length_squared<1e-14:
                ring.append(ring[-1])
            else:
                ring.append(len(vertices))
                vertices.append(p)
        if rings:
            prev=rings[-1]
            for i in range(len(ring)):
                face=tuple(dict.fromkeys([prev[i-1],prev[i],ring[i],ring[i-1]]))
                if len(face)>2:polys.append(face)
        rings.append(ring)
    polys.append(tuple(dict.fromkeys(reversed(rings[0]))))
    polys.append(tuple(dict.fromkeys(rings[-1])))
    g.mesh(vertices,polys,'Sneaker')
    # Collar padding and knitted ankle bootie. Tubular sections follow a slanted ellipse.
    def oval(y,r,b,z,delta):
        n=(40,24,14)[lod]
        return [mm(r*sin(tau*i/n),y+b*cos(tau*i/n),z+delta*cos(tau*i/n)+3.6*cos(2*tau*i/n)) for i in range(n)]
    roll=-5 if blue else 0
    g.loft([oval(-12,39,51,86,-1),oval(-12,43,52,105+roll,-3),oval(-12,40,49,121+roll,-3),
            oval(-12,34,43,124+roll,-3),oval(-12,30,38,119+roll,-2),
            oval(-12,29,36,92,0),oval(-12,28,34,76,0)],'Tread',False)
    cap([oval(-12,30,42,62,0),oval(-12,31,43,71,0)],'Knit')
    if not mobile:
        seam=oval(-12,36,45,124.4+roll,-3)
        g.wire(seam,.00072,'Sky' if blue else 'Umber',6,True)
    # Overlay follows the quarters, turning into an external heel counter.
    for e in (-1,1):
        for points,mat in [
          ([(-82,.02,.71),(-75,.02,.77),(-61,.02,.713),(-41,.02,.61),(-18,.02,.398),
            (8,.02,.217),(29,.02,.14),(58,.02,.19),(81,.02,.366),(111,.035,.23),(121,.032,.113)],'Skin'),
          ([(-80,.006,.56),(-64,.014,.39),(-42,.015,.279),(-20,.02,.176),(8,.022,.09)],'Fox'),
          ([(113,.02,.204),(146,.02,.222),(173,.02,.374),(191,.029,.615),(203,.011,.905)],'Skin')]:
            rows=[]
            points=pattern(points)
            for y,a,b in points:
                rows.append([side(y,v,e,2.36 if mat=='Fox' else 1.21) for v in (a,(a+b)*.5,b)])
            strip(rows,mat,(s*e,0,.3))
            if not mobile:
                stitch([side(y,b-.026,e,2.84 if mat=='Fox' else 1.71) for y,a,b in points],.56,'Umber' if mat=='Fox' else 'Lace')
        # The long raised quarter seam is a continuation of the number's sweep.
        if not blue:
            path=[(-45,.49,.59),(-17,.289,.398),(7,.19,.319),(27,.259,.435),
                  (52,.45,.675),(74,.604,.79),(89,.71,.793)]
        else:
            path=[(-47,.42,.49),(-25,.463,.551),(1,.47,.596),(22,.423,.56),(38,.337,.465),
                  (56,.22,.316),(74,.178,.24),(99,.197,.235)]
        path=pattern(path)
        strip([[side(y,v,e,3.11) for v in (a,(a+b)/2,b)] for y,a,b in path],'Foam',(s*e,0,.38))
        if not mobile:
            stitch([side(y,a,e,3.45) for y,a,b in path],.84,'Foam')
            stitch([side(y,b,e,3.58) for y,a,b in path],.8,'Piping')
            if blue:
                stitch([side(y,b+.05,e,2.12) for y,a,b in path],1.29,'Sky')
        # Reinforcement containing the actual eyelets.
        ey=[(23,.53,.74),(42,.62,.862),(69,.657,.877),(94,.654,.882),(117,.604,.90),(125,.54,.81)]
        ey=pattern(ey)
        strip([[side(y,a,e,1.15),side(y,(a+b)/2,e,1.57),side(y,b,e,1.5)] for y,a,b in ey],'Fox',(s*e,0,.6))
    # Tongue with a folded badge, then crossed flat laces.
    def tongue(y,t):
        # Ease the cut edge back into the vamp, including the end under the laces.
        turn=max(0.,min(1.,(abs(t)-.51)/.18))
        fold=max(0.,min(1.,(y-117.)/15.))
        return dorsal(y,t,(3.7+9*exp(-((y-24)/28)**2))*(1.-turn*.62)*(1.-fold*.93))
    ts=[-.684,-.49,0,.49,.684] if mobile else [-.684,-.51,-.244,0,.244,.51,.684]
    strip([[tongue(y,k) for k in ts] for y in steps([12,22,32,46,62,85,110,132],fine)],'Fox')
    strip([[tongue(y,k)+Vector((0,0,.0016)) for k in [-.27,0,.27]] for y in [19,28,39]],'Ink')
    for y in [24,31]:
        strip([[tongue(v,k)+Vector((0,0,.0024)) for k in [-.184,.18]] for v in [y,y+3.1]],'Bone')
    for i,y in enumerate([45,62,79,96,113]):
        for e in (-1,1):
            a=side(y,.805,e,3.0)
            if not mobile:
                axis=Vector((s*e*.68,0,.734))
                g.disc(a,axis,.0058,.0018,'Brass' if not blue else 'Steel',14)
                g.disc(a+axis*.0013,axis,.00395,.001,'Tread',12)
            else:
                edge=Vector((s*e*.727,0,-.685))*.0068
                centre=a+Vector((s*e*.00061,0,.00081))
                ring=[centre+edge*sin(j*tau/8)+Vector((0,.0068*cos(j*tau/8),0)) for j in range(8)]
                off=len(g.verts)
                g.mesh(ring,[tuple(range(8))],'Brass' if not blue else 'Steel')
                for j in range(off,off+8):g.orient[j]=Vector((s*e,0,.9))
            if i==4 and e==-1:continue
            end=y+17 if i<4 else y
            pts=[]
            for t in np.linspace(0,1,(11,8,6)[lod]):
                yp=y*(1-t)+end*t
                pt=tongue(yp,e*(1-2*t)*.697)
                pt.z+=.00165+.00194*sin(pi*t)+(.00335 if e==-1 else 0)
                if t==0:pt=a
                if t==1:pt=side(end,.805,-e,3.)
                pts.append(pt)
            g.wire(pts,.00338 if mobile else .00296,'Lace',6 if mobile else 8)
    # Front bumper, toe seam, and pull-loop attached to the counter.
    def toe(y,t,offset):
        return dorsal(y,t,offset-.86*max(0.,min(1.,(y-198)/5)))
    strip([[toe(y+abs(t)**1.62*(v-y),t,1.56) for t in np.linspace(-1,1,11 if mobile else 31)] for y,v in pattern([(186,161),(194,173),(200,187),(203,198)])],'Skin')
    if not mobile:
        stitch([toe(188-abs(t)**1.62*25,t,2.04) for t in np.linspace(-.97,.97,29)],.58,'Lace')
        for j in range(2 if not blue else 1):
            x=-1 if j==0 else 1
            ribbon=[]
            for y in steps([179,185,193,201],fine):
                ribbon.append([toe(y,t+.019*(y-182)*.25,2.22) for t in [x*.185-.059,x*.185+.059]])
            strip(ribbon,'Foam' if not blue else 'Sky')
    # Bend a woven tape with a constant section measured across the local tangent.
    if mobile:
        # Keep the stripes visible when the thin piping is removed for the headset.
        for x in ([-1] if blue else [-1,1]):
            strip([[toe(y,t,2.52) for t in (x*.153-.071,x*.153+.071)] for y in (178,187,198)],'Sky' if blue else 'Foam')
    path=[(-75,84),(-85,102),(-89,126),(-88,134),(-85,139),(-80,141),(-76,139),(-73,133),(-69,115)]
    loop=[]
    for i,(y,z) in enumerate(path):
        tangent=Vector(path[min(len(path)-1,i+1)])-Vector(path[max(0,i-1)])
        ny,nz=tangent.normalized().yx
        loop.append([mm(x,y+q*ny,z-q*nz) for x,q in [(-9,1.48),(-9,-1.48),(9,-1.48),(9,1.48)]])
    cap(loop,'Tread')
    if not mobile:
        for j in [0,1,2]:
            strip([[mm(x,-85-(z-102)/6-1.74,z) for x in [-7,7]] for z in [111+j*6,114+j*6]],'Lace',(0,-1,0))
    if close:
        # Contrasting thread, cut into equal stitch lengths along each panel.
        for e in (-1,1):
            for y in np.arange(-71,190,4.7):
                post(sole_edge(y,.794,e,.65),sole_edge(y+2.67,.794,e,.65),.37,'Piping')
            for i in range(7):
                for j in range(2):
                    y=23+i*9
                    g.disc(side(y,.149+.083*j,e,1.44), (s*e,0,.1),.00107,.00125,'Ink',8)


# The palm is modelled in the hand bone's coordinate system (mm).
# Positive X towards the back of the hand, positive Z towards the thumb.
digits = [
    ('index', (-4,89,32), (41,25,20),10.7,(.048,.295,.574),.074),
    ('middle',(-3,95,10.6),(45,27,20),11.1,(.11,.405,.706),.006),
    ('ring',  (-4,91,-11.2),(41,24,19),10.6,(.155,.548,.836),-.064),
    ('pinky', (-7,82,-31.6),(34,21,17),9.35,(.221,.628,1.08),-.14),
    ('thumb', (-10,24,21),(43,31,24),13.1,(.37,.664,.798),0)
]

def to_hand(s,v):
    x,y,z=v
    return Vector((s*x*.001,z*.001,-y*.001))


def chains():
    for name,p,lengths,r,angles,spread in digits:
        joints=[Vector(p)]
        for idx,(l,a) in enumerate(zip(lengths,angles)):
            d=Vector((-sin(a),cos(a),spread))
            if name=='thumb':
                d=Vector((-sin(a),cos(a),[1.36,.453,-.044][idx]))
            joints.append(joints[-1]+d.normalized()*l)
        yield name,joints,r


def hand_bones(joint,s,k,pos):
    for name,joints,_ in chains():
        parent='hand_'+k
        for i in range(3):
            key=name+'_'+str(i+1)+'_'+k
            joint(key,Vector(pos)+to_hand(s,joints[i]),Vector(pos)+to_hand(s,joints[i+1]),parent)
            parent=key


def glove(g,s,k,lod,blue,first_person=False):
    mobile=lod==2
    close=lod==0
    thumb='Sky' if blue else 'Gum'
    def pt(x,y,z):
        return to_hand(s,(x,y,z))
    def path(line,r,m):
        g.wire([to_hand(s,v) for v in line],r*.001,m,7 if close else 6)
    def plate(rows,m,d=(1,0,0)):
        start=len(g.verts)
        g.loft([[to_hand(s,v) for v in row] for row in rows],m,False,False)
        for i in range(start,len(g.verts)):g.orient[i]=to_hand(s,d).normalized()
    def pad(p,w,h,d,m):
        g.ob(to_hand(s,p),(.001*w,.001*d,.001*h),m,16 if close else 11)
    def knits(values,m,n):
        def loop(y,w,h,cx,cz):
            return [pt(cx+w*g.sp(cos(tau*j/n),.79),y,cz+h*g.sp(sin(tau*j/n),.79)) for j in range(n)]
        g.loft([loop(*v) for v in values],m)
    g.bone('hand_'+k)
    # Eccentric shell, rounded heel and a raised pad on the thenar eminence.
    knits([(-12,23,26,0,0),(3,24,30,0,0),(21,22.64,34.8,-1,-1),
           (46,18.3,40.5,-1,-2),(69,16.3,44,0,0),(82,14.4,42.4,-1.7,.45),
           (88,13.2,32,-2.61,8),(94,10,19,-2.8,11)],'Glove',(32,19,10)[lod])
    if not mobile:
        pad((-13,39,20),13.5,26,19,'Palm')
        pad((-14,45,-22),9.4,23.5,13,'Palm')
        for q in range(4):
            z=-30+q*19.7
            y=[69,75,79,75][q]
            pad((-14.4,y,z),4.8,11.3,9,'Palm')
            if close:
                for r in [-5,-1,3]:
                    path([(-18,y+r,z-5),(-19.4,y+r+2,z),(-17.7,y+r+4,z+5)],.53,'Ink')
        for a in range(6):
            y=26+a*5.2
            path([(-25.5,y,17),(-26.1,y,22),(-24.4,y,29)],.65,'Rubber')
        for e in (-1,1):
            path([(3,7,30*e),(2,30,e*38-1),(2,61,e*43),(3,78,e*41)],1.35,'Skin')
    # Cuff, elastic binding and closure.
    knits([(-16,27,30,0,0),(-13,29,32,0,0),(-2,28,33,0,0),
           (9,25,33,0,0),(11,24,32,0,0)],'Fox' if first_person else 'Knit',(30,19,8)[lod])
    if not mobile:
        knits([(4,26.8,34.2,0,0),(5,27.2,34.6,0,0),(8,26.3,34.7,0,0),(9,25.9,34.,0,0)],'Skin',20)
        knits([(-14,29.3,32.4,0,0),(-11,29.5,32.4,0,0)],'Bone',20)
        if first_person:
            # Continuous sleeve, wrist to shoulder. The inner fold of the elbow
            # has extra rows for bending at 292 mm. Length and orientation come
            # from the same elbow solved for the spectator's full-body avatar.
            sleeve=[
                (-565,63,59,0,0),(-526,72,65,0,0),(-485,67,61,0,0),
                (-449,64,61,0,0),(-441,64,61,0,0),(-438,62,59,0,0),
                (-404,59,58,0,0),(-372,54,54,0,0),(-352,52,53,0,0),
                (-335,50,53,0,0),(-326,52,54,0,0),(-318,49,50,0,0),
                (-311,48,53,0,0),(-301,49,52,0,0),(-292,46,49,0,0),
                (-285,46,51,0,0),(-276,46,50,0,0),(-268,49,51,0,0),
                (-258,48,49,0,0),(-249,48,50,0,0),(-233,49,51,0,0),
                (-208,49,50,0,0),(-191,48,49,0,0),(-169,46,46,0,0),
                (-151,43,45,0,0),(-136,42,43,0,0),(-120,41,42,0,0),
                (-105,38,39,0,0),(-81,34.4,36,0,0),(-65,31,33,0,0),
                (-49,31,31,0,0),(-24,25,27,0,0),(-14,26,30,0,0)]
            knits(sleeve,'Knit',20)
            knits([(-468,66.1,62,0,0),(-450,64.9,62,0,0),(-444,65,62,0,0),(-441,65,62,0,0)],'Skin',20)
            knits([(-443,65.6,62.5,0,0),(-440,65.5,62.4,0,0)],'Bone',20)
            knits([(-247,49.4,51,0,0),(-242,49.7,51.5,0,0),(-240,50.7,52,0,0)],'Skin',20)
            knits([(-238,50,52.1,0,0),(-235,49.7,51.8,0,0)],'Piping',20)
            knits([(-133,42.4,43.3,0,0),(-129,42.9,43.7,0,0),(-124,41.7,43,0,0)],'Skin',22)
            knits([(-121,41.4,42.3,0,0),(-118,41.2,42,0,0)],'Bone',22)
            knits([(-87,36.4,37.66,0,0),(-84,36.4,37.6,0,0)],'Ink',20)
            knits([(-57,31.9,33.2,0,0),(-49,32,32,0,0)],'Skin',24)
            knits([(-61,31.9,33.3,0,0),(-59,31.95,33.35,0,0)],'Piping',24)

    # Interrupted dorsal shell: a pair of crescent seams leans across the hand.
    back=curve([(7,25,26),(21,23.5,29),(43,19.5,35),(65,17.4,39),(75,15.9,38),(85,12.4,27),(89,10.6,20)])
    def shield(y,t,z=0):
        w,d=back(y)
        return (w*(1.-abs(t)**2.1*.39)+1.55+z,y,d*t+2.2*sin(y*.054))
    cuts=[(10,-.5,.51),(17,-.87,.71),(33,-.91,.928),(55,-.89,.946),(65,-.88,.912),
          (75,-.81,.86),(81,-.56,.638),(84,-.14,.381)]
    ts=4 if mobile else 8
    plate([[shield(y,t) for t in np.linspace(a,b,ts+1)] for y,a,b in cuts],'Skin')
    if not mobile:
        for i in (1,2):
            path([shield(row[0],row[i],.28) for row in cuts],1.61,'Ink')
            path([shield(row[0],row[i]*.93,.7) for row in cuts],.68,'Piping')
    # Asymmetric open V. Cut edges, shaped to follow the glove instead of an applied decal.
    for i,sc in enumerate([0,8.35]):
        if mobile and i==1:continue
        vs=[-.732,-.52,-.092,.17,.4,.635,.804]
        plate([[shield(34+sc+17.5*abs(t+.09)+t*5+u,t,1.1) for t in vs] for u in [-2.56,2.56]],
              'Foam' if not i else 'Sky' if blue else 'Fox')
    if not mobile:
        for j in range(4):
            z=[31.2,10.6,-11.1,-31][j]
            y=[81,85,81,73][j]
            x=[10,13,12,10][j]
            pad((x,y,z),6.5,10,9,'Ink')
            pad((x+2.36,y+1,z),6.25,8.48,7.57,'Bone')
        if close:
            for j in range(11):
                y=15+2*j
                for t in [-.732,.616]:
                    path([shield(y,t,1.),shield(y+1.27,t,.91)],.365,'Foam')
        # small woven tab
        plate([[shield(y,t,1.33) for t in [-.53,-.3,0,.24,.46]] for y in [14,19,29]],'Ink')
        for t in [-.225,-.065,.095]:
            plate([[shield(y,a,2.1) for a in [t,t+.064]] for y in [17.6,25]],'Lace')

    # Each link carries the sleeve of the joint below. Curved backs, inset
    # rubber pads, pin seams and a rounded, non-metallic terminal.
    for name,joints,r in chains():
        for i in range(3):
            g.bone(name+'_'+str(i+1)+'_'+k)
            a,b=joints[i:i+2]
            t=(b-a).normalized()
            u=Vector((.85,0,1.13) if name=='thumb' else (1,0,0))
            v=t.cross(u).normalized()
            u=v.cross(t).normalized()
            radius=r*(1.,.945,.862)[i]
            length=(a-b).length
            def sweep(d,h,ang):
                return a+d*t+radius*h*(u*g.sp(cos(ang),.827)+v*g.sp(sin(ang),.827)*.93)
            n=10 if first_person else (18,11,6)[lod]
            if mobile:
                prof=[(-radius*.41,.857),(length*.44,1.),(length+1,.852)]
                if i==2:prof=[(-radius*.4,.895),(length*.574,.968),(length,.53)]
            else:
                prof=[(-radius*.651,.51),(-radius*.44,.853),(0,.979),(length*.42,1.),(length*.708,.96)]
                if i==2:prof.extend([(length*.823,.87),(length*.952,.556),(length,.254)])
                else:prof.extend([(length,.89),(length+radius*.375,.688),(length+radius*.588,.388)])
            g.loft([[to_hand(s,sweep(d,h,j*tau/n)) for j in range(n)] for d,h in prof],'Glove')
            if mobile:
                if i!=2:
                    plate([[sweep(d,1.1,ang) for ang in (-.87,0,.87)] for d in (1,length*.716)],
                          'Bone' if i==0 else 'Skin',u)
                continue
            if i<2 or name=='thumb' or name=='index':
                plate([[sweep(length*f,h,angle) for angle in np.linspace(-ang,ang,8)]
                       for f,h,ang in [(.04,1.012,.66),(.107,1.094,.954),(.255,1.122,1.02),(.643,1.121,.948),
                                        (.758,1.062,.759),(.793,.961,.565)]],
                       'Bone' if i==0 else 'Skin' if i==1 else 'Rubber',u)
            if i==2 or close:
                plate([[sweep(length*f,h,pi+angle) for angle in np.linspace(-ang,ang,7)]
                       for f,h,ang in [(.12,1.015,.643),(.211,1.067,.884),(.618,1.071,.91),(.77,.991,.67),(.85,.9,.51)]],'Palm',-u)
            if i==2:continue
            for d,material in [(length*.91,'Ink'),(length*.999,'Fox')]:
                # These sub-millimetre seams are read as silhouettes in the headset.
                ribs=10 if first_person else 16
                path([sweep(d,.951,j*tau/ribs) for j in range(ribs+1)],.944,material)
            if close:
                for q in [-1,1]:
                    pin=to_hand(s,a+v*(q*radius*.932)+t*(length*.237))
                    g.disc(pin,to_hand(s,v*q).normalized(),radius*.000291,.00114,'Steel',14)
                    g.disc(pin+to_hand(s,v*q*.62),to_hand(s,v*q).normalized(),radius*.00015,.00082,'Gun',12)
                for j in range(3):
                    path([sweep(length*.74+1.29*j,.976,pi+ang) for ang in np.linspace(-.75,.75,9)],.52,'Rubber')
