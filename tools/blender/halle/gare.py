"""Halle de Troyes. Reconstruction des surfaces de jeu et de la structure ferroviaire."""
import sys, os, math, random, bpy, bmesh, numpy as np
from pathlib import Path
from math import sin,cos,tau,pi,sqrt
sys.path.insert(0,str(Path(__file__).parent))
import studio as h
from studio import V, M, box, line, band, cyl, lathe, local, rot, add, loft, layout
rng=random.Random(831)
iron='283643'; steel='465562'; brass='ad7954'; gilt='daa665'; rock='b08765'
shadow='171f2a'; slate='354050'; navy='152336'; clay='ba5338'; wood='5e3830'
lamp='ffca78!'; milk='f2dcba'; team=['e24a22','215bbc']
def beam(a,b,w,c,d=None):
    v=V(b)-V(a)
    with local((V(a)+V(b))*.5,v.to_track_quat('Z','Y').to_matrix().to_4x4()):
        x=w*.5;y=(d or w)*.5;z=v.length*.5
        loft([[(-x,-y,t),(x,-y,t),(x,y,t),(-x,y,t)] for t in [-z,z]],c)
def block(x,y,z,w,d,a,c):beam((x,y,z-a/2),(x,y,z+a/2),w,c,d)
def slab(path,y,t,c):
    loft([[(x,y+l,z) for x,z in path] for l in (-t/2,t/2)],c)
def arch(x,y,z,w,r,th,d,c,seg=22,a=0,b=pi):
    rows=[]
    for i in range(seg+1):
        t=a+(b-a)*i/seg
        rows.append([(x+(w+v)*cos(t),y+u,z+(r+v)*sin(t)) for u,v in ((-d*.5,-th*.5),(d*.5,-th*.5),(d*.5,th*.5),(-d*.5,th*.5))])
    loft(rows,c)
def window(x,y,z,w,r,base,c):
    # La baie en plein cintre contient une imposte en éventail.
    slab([(x-w,base),(x+w,base)]+[(x+w*cos(i*pi/18),z+r*sin(i*pi/18)) for i in range(19)],y,.08,c)
    block(x,y-.07,z,w*2,.13,.084,iron)
    for i in range(7):
        a=i*pi/6
        beam((x,y-.08,z),(x+w*cos(a),y-.08,z+r*sin(a)),.044,iron)
    arch(x,y-.09,z,w*.5,r*.5,.057,.12,iron,14)
    for i in [-1,0,1]:block(x+i*w*.5,y-.1,(z+base)/2,.057,.17,z-base,iron)
    for t in (.26,.73):block(x,y-.09,base+(z-base)*t,w*2,.14,.046,iron)
    for s in (-1,1):
        block(x+s*w,y-.14,(z+base)/2,.14,.22,z-base,rock)
        block(x+s*w,y-.16,z,.25,.24,.14,gilt)
    arch(x,y-.14,z,w,r,.17,.22,rock)
    arch(x,y-.24,z,w+.14,r+.14,.056,.12,gilt)
    block(x,y-.22,z+r,.22,.21,.31,milk)
def clock(y,z):
    with local((0,y,z),rot(pi/2,'X')):
        for p,r,d,c in [(0,1.22,.31,iron),(.16,1.15,.12,brass),(.235,1.088,.1,shadow),(.29,.98,.06,'f5ac68!')]:
            cyl((0,0,p),r,d,c,56)
        for r,w,c in [(1.2,.027,gilt),(1.05,.03,gilt),(.97,.03,iron),(.88,.012,wood),(.67,.01,wood)]:
            band((0,0,.325),r,w,.02,c,60)
        for i in range(60):
            with local(r=-tau*i/60):
                block(0,.914,.347,.024 if i%5 else .049,.048 if i%5 else .115,.02,wood)
                if i%5:continue
                j=i//5
                t=['XII','I','II','III','IV','V','VI','VII','VIII','IX','X','XI'][j]
                for index,char in enumerate(t):
                    x=(index-(len(t)-1)/2)*.094
                    if char=='I':block(x,.768,.352,.024,.154,.018,shadow)
                    else:
                        for k in (-1,1):beam((x+k*.041,.838,.352),(x+(-k*.041 if char=='X' else 0),.691,.352),.019,shadow)
        for a,l in ((-.98,.66),(.87,.86)):
            with local(r=-a):
                beam((0,-.17,.399),(0,l,.399),.05,shadow)
                block(0,l*.72,.405,.079,.17,.044,iron)
        cyl((0,0,.416),.088,.04,brass,16)
def facade():
    # Mur en brique, portail à trois baies et fronton.
    block(0,13.7,2.52,23.5,.51,5.75,'714535')
    for s in (-1,1):
        block(s*7.5,13.35,2.52,7.99,.26,5.53,'80523e')
        for f in [4.51,6.45,8.39,10.33]:
            window(s*f,13.16,3.08,.72,1.04,.21,'544c47')
        for f in [3.53,7.44,11.31]:
            block(s*f,12.98,2.73,.34,.45,5.46,rock)
            for z in [.26,3.1,4.76,5.04,5.29]:
                block(s*f,12.88,z,.54,.51,.107,gilt)
        for z in [4.48,4.92,5.1,5.37]:
            block(s*7.5,13.01,z,7.82,.38,.102,rock)
        for j in range(5):block(s*(4.08+j*1.52),12.8,5.155,.73,.11,.056,lamp)
    slab([(-3.53,0),(3.53,0),(3.53,5.56),(1.56,6.49),(-1.56,6.49),(-3.53,5.56)],12.94,.39,'a47854')
    for j in [-1,0,1]:
        window(2.16*j,12.67,2.15,.895,.871,.03,'34373b')
        for s in [-1,1]:
            x=2.16*j+s*.68
            block(x,12.41,1.16,.037,.04,1.86,brass)
            block(x,12.34,2.23,.09,.13,.22,lamp)
    for z,c in [(3.19,gilt),(3.34,rock),(3.41,brass),(5.23,gilt),(5.38,rock)]:
        block(0,12.52,z,7.36,.42,.108,c)
    # L'imposte vitrée se poursuit derrière le numéro de voie.
    window(0,12.38,4.21,1.28,1.19,3.39,'a56738')
    for j in range(-4,5):block(j*.266,12.235,4.05,.029,.063,1.218,iron)
    for k in (-1,1):
        for j in range(7 if k==1 else 0,13 if k==1 else 7):
            t=(j+.5)*pi/13
            with local((1.45*cos(t),12.26,4.22+1.29*sin(t)),rot(-t,'Y')):
                block(0,0,0,.22,.21,.239,rock if j%2 else gilt)
        for j in range(3):
            block(k*3.43,12.29,5.51+j*.125,.53-j*.07,.57-j*.068,.123,rock)
        with local((k*3.43,12.28,5.95)):
            lathe((0,0,0),[(-.13,.14),(.08,.106),(.12,.17),(.217,.193),(.317,.139),(.383,.064),(.47,.042)],rock,12)
        for j in range(4):
            block(k*(2.15+j*.31),12.24,5.28,.071,.39,.2,brass)
    for s in (-1,1):
        for x in (1.39,3.32):
            block(s*x,12.38,4.34,.138,.42,2,brass)
            block(s*x,12.29,4.34,.047,.31,1.84,milk)
        block(s*2.35,12.4,4.34,1.77,.16,1.65,'77503e')
        block(s*2.35,12.29,4.38,1.59,.18,.5,rock)
        for z in [4.06,4.69]:block(s*2.35,12.17,z,1.68,.22,.064,milk)
        for x in [1.73,2.35,2.97]:
            block(s*x,12.15,3.64,.083,.086,.129,lamp)
        beam((0,12.51,7.05),(s*3.94,12.51,5.33),.17,rock)
        beam((0,12.31,7.09),(s*3.94,12.31,5.36),.065,gilt)
    for s in (-1,1):
        arch(0,12.33,6.37,1.37,1.35,.17,.37,rock,32,0 if s==1 else pi/2,pi/2 if s==1 else pi)
        for j in range(3):
            arch(s*(1.64+.26*j),12.38,6.08-.105*j,.28-.047*j,.28-.047*j,.063,.17,gilt,15,0,tau)
    for i in range(-2,3):
        block(i*.177,12.32,7.77,.102,.22,.43-.103*abs(i),gilt)
    clock(12.32,6.49)
    for i in range(27):
        t=(i+1)*pi/28
        beam((1.48*cos(t),13.56,5.53+1.23*sin(t)),(11.62*cos(t),13.56,5.53+6.46*sin(t)),.071,steel)
    for w in [3.52,5.89,8.44,11.63]:arch(0,13.5,5.48,w,.556*w,.115,.24,iron,44)
    for x in range(-11,12):
        hgt=6.47*sqrt(max(0,1.-(x/11.73)**2))
        block(x,13.7,5.42+hgt*.5,.041,.09,hgt,iron)
def portal(y):
    # Ferme cintrée en treillis, goussets et contreventements.
    for r in (0,-.62):
        arch(0,y,5.5,11.62+r,6.45+r,.169,.27,iron,40)
        arch(0,y-.14,5.5,11.62+r,6.45+r,.042,.034,brass,40)
    for i in range(56):
        def pt(j):
            t=pi*j/56;r=0 if j%2==0 else -.62
            return ((11.62+r)*cos(t),y,5.5+(6.45+r)*sin(t))
        beam(pt(i),pt(i+1),.072,steel,.108)
    for s in (-1,1):
        x=s*11.31
        block(x,y,2.79,.44,.47,5.88,iron)
        for z in [.32,.55,2.65,4.84,5.04,5.3]:
            block(x,y,z,.67,.67,.135,steel if z in (.55,5.04) else brass)
        for m in (-1,1):block(x-s*.237,y+.18*m,2.68,.081,.075,4.23,brass)
        beam((x,y,3.58),(s*8.46,y,9.17),.16,iron)
        beam((x,y,4.38),(s*9.39,y,8.47),.071,brass)
        arch(s*10.54,y,6.58,.41,.41,.07,.155,iron,14,0,tau)
        block(s*10.87,y,3.96,.21,.31,.52,lamp)
        for z in [3.66,4.26]:block(s*10.87,y,z,.32,.4,.098,iron)
        if abs(y)<10:
            with local((s*7.65,y,8.91),rot(s*.58,'Y')):
                block(0,0,0,2.18,.39,.2,iron)
                for i in range(5):block(-.78+i*.395,0,-.109,.32,.29,.035,'b6e0ff!')
def station(export=True,portable=False):
    h.reset()
    block(0,0,-.155,39,39,.2,'533929')
    for s in (-1,1):
        with local(r=0 if s==1 else pi):facade()
    for j in range(-3,4):portal(j*4.38)
    for i in range(1,42):
        t=pi*i/42
        block(11.69*cos(t),0,5.5+6.52*sin(t),.082 if i%3 else .144,26.99,.117,iron)
    for i in range(-9,10):
        if i%3:arch(0,i*1.46,5.5,11.68,6.51,.045,.047,steel,38)
    for s in [-1,1]:
        for z in [.34,1.59,2.73,4.13,5.42]:
            block(s*11.54,0,z,.21,26.9,.13,iron)
            block(s*11.41,0,z+.039,.048,26.9,.035,brass)
        for i in range(-18,19):
            if i%6:block(s*11.53,i*.73,2.84,.086,.062,5.28,iron)
        for i in range(-3,3):
            y=(i+.5)*4.38
            with local((s*11.42,y,0),s*-pi/2):
                arch(0,0,3.76,2.06,1.54,.086,.16,iron)
                for j in [1,2,3,4,5]:
                    beam((0,0,3.76),(2.07*cos(j*pi/6),0,3.76+1.54*sin(j*pi/6)),.047,steel)
        for j in range(-5,6):
            # Façades de rue à plusieurs profondeurs, vues en contre-jour.
            with local((s*(17+rng.random()*4),j*3.96,0),s*pi/2):
                ht=rng.uniform(2.55,5.2)
                block(0,0,ht*.5-1.1,3.97,3.26,ht+2.2,rng.choice(['623931','655056','886a55','4d3e40']))
                slab([(-2,ht),(2,ht),(1.6,ht+1.35),(-1.6,ht+1.35)],0,3.51,'35384a')
                block(1.35,0,ht+1.3,.32,.46,1.49,'553741')
                for i in [-1,0,1]:
                    block(i*1.18,1.79,ht+.46,.7,.15,.78,wood)
                    block(i*1.18,1.89,ht+.46,.47,.1,.56,'936b46')
                    for z in [ht-1,ht-2.66]:
                        block(i*1.18,1.67,z,.64,.08,1.02,iron)
                        block(i*1.18,1.73,z,.49,.035,.86,rng.choice(['d59a50','36313c','936b46']))
                block(0,1.72,ht,4,.21,.115,rock)
                for px in (-1.68,1.68):
                    block(px,1.69,ht*.48,.18,.13,ht,rock)
                for z in [ht-1,ht-2.66]:
                    block(0,1.77,z-.52,3.98,.17,.118,rock)
                    for i in [-1,0,1]:
                        block(i*1.18,1.77,z,.036,.035,.97,wood)
                        block(i*1.18,1.77,z+.15,.59,.035,.038,wood)
        # Garde-corps en fonte et assises à l'extérieur de l'aire physique.
        block(s*10.83,0,.91,.11,26.35,.098,brass)
        for i in range(-46,47):
            block(s*10.83,i*.282,.42,.029,.045,.93,iron)
        for i in range(-3,3):
            y=(i+.5)*4.38
            for j in [0,1,2]:
                block(s*(9.05+j*.51),y,.127+j*.175,.52,3.74,.34+j*.35,iron)
                block(s*(9.05+j*.51),y,.32+j*.351,.545,3.76,.054,wood)
                block(s*(8.784+j*.51),y,.318+j*.351,.022,3.59,.023,gilt)
    # Charpente du chronomètre. Le panneau Godot se pose en façade à y=-7.65.
    for s in (-1,1):
        block(s*2.235,-7.77,4.65,.105,.32,2.38,brass)
        block(s*2.251,-7.61,4.65,.035,.063,2.36,milk)
        block(0,-7.77,4.65+s*1.155,4.58,.343,.095,iron)
        block(0,-7.59,4.65+s*1.169,4.58,.05,.024,gilt)
        for k in [-1,1]:
            beam((s*1.902,-7.748,5.82),(s*(2.266+k*.096),-8.75,11.67),.038,steel)
            block(s*1.91,-7.73,5.879,.14,.164,.195,iron)
    block(0,-7.79,4.65,4.43,.234,2.26,navy)
    # Bancs moulés, auvents de tribune et portiques rivetés.
    for s in [-1,1]:
        for j in range(-3,3):
            y=(j+.5)*4.38
            for k in range(3):
                for i in range(-3,4):
                    with local((s*(9.05+.51*k),y+i*.501,.321+k*.351)):
                        c=team[int(s>0)] if (abs(i+k+j)%4==0) else ('354958' if k%2 else '476175')
                        box((0,0,.039),(.38,.424,.062),c,.0 if portable else .061,.0 if portable else .014)
                        with local((s*.193,0,.203),rot(.145*s,'Y')):
                            box((0,0,0),(.051,.417,.33),c,.0 if portable else .024,.0 if portable else .016)
                            block(-s*.026,0,.114,.009,.126,.024,milk)
            # Pavois de toile découpé en pointe, suspendu à la poutre.
            if j in [-3,-1,0,2]:
                with local((s*10.15,y,6.99),s*pi/2):
                    block(0,0,.29,1.49,.062,.083,brass)
                    for k in [-1,1]:
                        beam((k*.626,0,.299),(k*.626,0,1.61),.023,steel)
                    path=[(-.65,.26),(.65,.26),(.65,-1.45),(0,-1.97),(-.65,-1.45)]
                    slab(path,0,.024,team[int(s>0)])
                    for k in [-1,1]:
                        block(k*.585,.018,-.576,.032,.016,1.65,milk)
                        for i in range(3):
                            beam((0,.027,-1.58+i*.225),(k*.514,.027,-1.17+i*.225),.066,milk,.021)
                    with local((0,.03,-.335),rot(-pi/2,'X')):
                        band((0,0,0),.308,.061,.03,milk,24)
                        for k in [-1,1]:block(k*.073,0,.012,.05,.27,.028,milk)
        # Treillis secondaire au-dessus des vitrages, liens obliques et médaillons.
        for j in range(-3,4):
            y=j*4.38
            for i in [-1,1]:
                beam((s*11.14,y,4.21),(s*10.97,y+1.68*i,5.436),.071,brass)
                for k in range(4):
                    block(s*11.027,y+.174*i,4.48+.134*k,.069,.076,.064,gilt)
            for k in range(5):
                block(s*10.854,y-.164+k*.082,3.98,.039,.018,.49,brass)
    for x in (-7.15,7.15):
        for i in range(-2,3):
            y=i*4.38
            with local((x,y,9.23),rot(x*.057,'Y')):
                for k in [-1,1]:
                    block(k*1.18,0,.053,.069,.439,.322,brass)
                    beam((k*1.11,0,.071),(k*1.11,0,1.37),.038,iron)
    if export:
        h.localmesh('Verrière',ao=True)
        h.save('verriere')
def vinyl(x,y,w,d,hgt,c):
    box((x,y,hgt*.5),(w,d,hgt),navy,.112,.045)
    box((x,y,.11),(w+.008,d+.008,.19),steel,.093,.027)
    box((x,y,.22),(w+.015,d+.015,.035),shadow,.097,.012)
    # Trois renflements de l'enveloppe, coins arrondis et bords comprimés.
    shell=[]
    for f,bevel in [(0,.072),(.055,.014),(.14,.004),(.44,0),(.77,.002),(.935,.009),(1,.067)]:
        row=[]
        for i,(u,v) in enumerate([(1,1),(-1,1),(-1,-1),(1,-1)]):
            for j in range(4):
                a=(i+j/3)*pi*.5
                q=.14-bevel
                row.append((x+u*(w*.5-.134)+q*cos(a),y+v*(d*.5-.134)+q*sin(a),.2385+f*(hgt-.272)))
        shell.append(row)
    loft(shell,c)
    for z in [.318,hgt-.087]:
        box((x,y,z),(w+.019,d+.019,.009),navy,.139)
    # Bourrelet du passepoil et coutures verticales.
    for sign in (-1,1):
        for t in (-1,1):
            block(x+sign*(w*.5-.155),y+t*(d*.5+.007),hgt*.5+.121,.018,.012,hgt-.368,navy)
            if d>.72:block(x+sign*(w*.5+.007),y+t*(d*.5-.16),hgt*.5+.121,.012,.017,hgt-.368,navy)
    if hgt>1.3:
        for i,col in enumerate((navy,milk,navy)):
            box((x,y,1.66+.079*i),(w+.025,d+.025,.072),col,.092)
def pitch(layout=layout,furnish=None,name='piste'):
    h.reset()
    block(0,0,-.116,15.46,8.48,.232,'284260')
    for s in (-1,1):
        col=team[int(s>0)]
        for t in [-1,1]:
            for j in range(6):
                x=s*(.625+j*1.25)
                vinyl(x,t*4.226,1.235,.448,1.036,col if j!=3 else navy)
            for j in range(3):vinyl(s*7.731,t*(.674+j*1.34),.456,1.32,1.036,col)
        for t in [-1,1]:vinyl(s*7.711,t*4.236,.484,.452,1.04,navy)
    for b in layout['blocks']:
        a,t=b['min'],b['max']
        x,y=(t[0]+a[0])*.5,-(t[1]+a[1])*.5
        w,d=t[0]-a[0],t[1]-a[1]
        height=b['height']
        col=team[int(x>0)]
        vinyl(x,y,w-.022,d-.022,height,col)
        box((x,y,height-.019),(w-.01,d-.01,.065),navy,.122,.016)
        if height<1.6:
            for j in range(2):
                box((x,y,.485+.08*j),(w+.005,d+.005,.05),milk,.092)
    for p in layout['pads']:
        x,y=p['pos']
        with local((x,-y,0)):
            lathe((0,0,0),[(0,.33),(.075,.33),(.135,.273),(.19,.178),(.723,.13),(.887,.292),(.963,.276)],navy,14)
            cyl((0,0,.5),.179,.6,team[int(x>0)],14)
            band((0,0,.958),.293,.04,.031,lamp,24)
            band((0,0,.89),.309,.031,.071,brass,24)
    if furnish:furnish()
    h.localmesh('Piste',ao=True)
    h.save(name)
def bake(tree,layout=layout,filename='lumiere.png'):
    # Ombres portées calculées sur le maillage de la verrière et du mobilier réel.
    from mathutils.bvhtree import BVHTree
    props=BVHTree.FromPolygons(h.verts,h.faces)
    w,hgt=1024,512
    z,x=np.mgrid[-4:4:hgt*1j,-7.5:7.5:w*1j]
    sun=V((-.86,.26,.409)).normalized()
    def shadow_point(i,j):
        pt=V((i,-j,.032))
        return 0 if props.ray_cast(pt,sun,18)[0] or tree.ray_cast(pt,sun,17)[0] else 1
    shade=np.array([shadow_point(i,j) for i,j in zip(x.ravel(),z.ravel())],float).reshape(hgt,w)
    for i in [1,2,2,1]:
        shade=(shade*4+sum(np.roll(shade,s*k,axis=a) for k in [i] for a in range(2) for s in (-1,1)))/8
    distance=np.minimum(7.5-abs(x),4-abs(z))
    for b in layout['blocks']:
        a,t=b['min'],b['max']
        distance=np.minimum(distance,np.hypot(np.maximum(0,np.maximum(a[0]-x,x-t[0])),np.maximum(0,np.maximum(a[1]-z,z-t[1]))))
    for p in layout['pads']:
        a,b=p['pos']
        distance=np.minimum(distance,np.maximum(0,np.hypot(x-a,z-b)-.322))
    ao=1.-.49*np.exp(-distance*4.4)-.4*np.exp(-distance*28)
    rr=np.random.default_rng(77)
    def noise(k):
        n=rr.standard_normal((k,k))
        X=(x+7.5)/15*(k-1.0001);Z=(z+4)/8*(k-1.0001)
        a=X.astype(int);b=Z.astype(int);u=X-a;v=Z-b
        return (n[b,a]*(1-u)+n[b,a+1]*u)*(1-v)+(n[b+1,a]*(1-u)+n[b+1,a+1]*u)*v
    scuff=.5+.088*noise(22)+.078*noise(62)+.067*noise(177)+.04*noise(351)+rr.standard_normal(x.shape)*.044
    for _ in range(108):
        a,b=rr.uniform(-7,7),rr.uniform(-4,4);r=rr.uniform(.08,.51)
        i,j=int((a+7.5)/15*w),int((b+4)/8*hgt)
        sl=np.s_[max(j-42,0):j+42,max(i-42,0):i+42]
        dx=x[sl]-a;dy=z[sl]-b
        scuff[sl]+=np.exp(-abs(np.hypot(dx,dy)-r)*97)*np.maximum(0,dx/r-.67)*.56
    im=bpy.data.images.new('Eclairage',width=w,height=hgt,alpha=False)
    im.colorspace_settings.name='Non-Color'
    im.pixels.foreach_set(np.clip(np.stack([ao,scuff,shade,np.ones_like(x)],axis=-1),0,1).astype('float32')[::-1].ravel())
    im.filepath_raw=str(h.DEST/filename);im.file_format='PNG';im.save()
if __name__=='__main__':
    station()
    tree=h.BVHTree.FromPolygons(h.verts,h.faces)
    pitch()
    bake(tree)
