"""Coupe paramétrique et drapé statique PBD (mètres). Aucun solveur en jeu."""
import numpy as np
from math import pi, tau, sin, cos, exp

def relax(pattern,hold,radius,centre,slits,stretch):
    # Liaisons longitudinales, trame, biais, flexion à deux mailles.
    # Les bords coïncidents sont cousus sauf aux emmanchures / fentes.
    h,w,_=pattern.shape
    ids=np.arange(h*w).reshape(h,w)
    edges=[]
    for dy,dx,k,extra in [(1,0,1.,stretch), (0,1,1.,stretch*.64), (1,1,.65,stretch*.38),
                            (1,-1,.65,stretch*.38),(2,0,.24,0.),(0,2,.19,0.)]:
        b=np.roll(ids,(-dy,-dx),axis=(0,1))
        ok=ids//w<h-dy
        for j,open_edge in slits.items():
            for i in range(abs(dx)):
                cut=(ids%w==(j-i if dx>0 else j+1+i)%w)
                ok&=~(cut&(open_edge|np.roll(open_edge,-dy))[:,None])
        edges.append((ids[ok],b[ok],np.full(ok.sum(),k),np.full(ok.sum(),extra)))
    a,b,K,e=[np.concatenate(col) for col in zip(*edges)]
    ref=pattern.reshape(-1,3)
    def norm(x):return np.sqrt(np.einsum('ij,ij->i',x,x))
    rest=norm(ref[a]-ref[b])*(1+e)
    pin=hold.reshape(-1,1)
    count=np.bincount(np.r_[a,b],weights=np.r_[K,K],minlength=len(ref))[:,None]
    x=ref.copy()
    old=x.copy()
    center=centre.reshape(-1,2)
    extent=radius.reshape(-1,2)
    for frame in range(32):
        velocity=(x-old)*.81
        old=x.copy()
        x+=velocity
        x[:,2]-=.000145
        for j in range(3):
            d=x[b]-x[a]
            adj=d*(K*(1-rest/np.maximum(norm(d),1.e-8)))[:,None]
            for i in range(3):
                x[:,i]+=(np.bincount(a,adj[:,i],len(x))-np.bincount(b,adj[:,i],len(x)))/count[:,0]
            x+=(ref-x)*(.006+.994*pin)
            r=x[:,:2]-center
            x[:,:2]=center+r/np.clip(norm(r/extent),.001,1)[:,None]
    return x.reshape(pattern.shape)

def jersey(light,blue):
    # Deux lés, chaque demi-tour contient une lisière à droite et à gauche.
    h,n=(21,22) if light else (38,44)
    w=2*(n+1)
    shape=np.zeros((h,w,3));radius=np.zeros((h,w,2))
    hold=np.zeros((h,w))
    uv=np.zeros((h,w,2))
    slit=np.zeros(h,bool)
    rows=np.array([[0,.172,.137],[.14,.161,.119],[.32,.154,.118],[.48,.174,.125],
            [.64,.19,.132],[.77,.198,.127],[.86,.193,.109],[.92,.183,.092],[.963,.128,.081],[1,.074,.071]])
    for i in range(h):
        v=i/(h-1)
        span=.598*max(0.,1-((v-.68)/.257)**2)**.56
        slit[i]=span>0
        width,depth=[np.interp(v,rows[:,0],rows[:,k]) for k in (1,2)]
        if blue:width*=.968
        for j in range(w):
            side,f=divmod(j,n+1)
            t=side*pi+(f/n-.5)*(pi-2*span)
            a=abs(sin(t))
            vfold=.009*sin(8*t+2*v)+.005*sin(14*t-4*v+.4)
            fold=vfold*(1-v)**1.43+.003*sin(5*t+6*v)*sin(v*pi)
            fold+=.010*sin(28*v-4*t+.64)*a**4*exp(-((v-.35)*4)**2)
            hem=(.009*sin(3*t+.57)+.007*cos(t*5-1.6)+.009*a**6)*(1-v)**4
            z=1.1+.372*v+hem+.016*a*v**6-.031*max(0,cos(t))**4*v**8-.011*max(0,-cos(t))**4*v**8
            shape[i,j]=((width+fold)*sin(t),(depth+fold)*cos(t),z)
            radius[i,j]=(width-.014,depth-.012)
            hold[i,j]=1 if i>=h-2 else .57 if f in (0,n) and span else .008
            uv[i,j]=(t/tau+.25,v)
    x=relax(shape,hold,radius,np.zeros_like(radius),{n:slit,w-1:slit},.018)
    for j in [n,w-1]:
        k=(j+1)%w
        x[~slit,j]=x[~slit,k]=(x[~slit,j]+x[~slit,k])*.5
    return x,uv,n,slit

def trunks(light,blue,s):
    h,n=(14,26) if light else (25,50)
    pattern=np.zeros((h,n+1,3))
    radius=np.zeros((h,n+1,2))
    center=np.zeros_like(radius)
    hold=np.zeros((h,n+1))
    uv=np.zeros((h,n+1,2))
    slit=np.zeros(h,bool)
    length=.196 if blue else .273
    for i in range(h):
        v=i/(h-1)
        split=.562*max(0,1-v/.494)**1.23
        slit[i]=split>0
        for j in range(n+1):
            t=s*pi/2+split+(tau-2*split)*j/n
            a=sin(t)*s
            crease=.006*sin(7*t+3*v+.7*s)+.0037*cos(12*t-3*v)
            yoke=exp(-((v-.83)*5.5)**2)
            fold=crease*(1-v**3)+.008*yoke*sin(14*t-5*v)+.004*sin(18*v+3*t)*sin(pi*v)
            r=.111-.009*v-.027*v**3
            depth=.131-.031*v*v
            dx=-s*(.004+.008*v+.024*v**4)
            dy=.004-.008*v
            z=.061-length*(1-v)+(.009*sin(t-.5)+.004*sin(6*t+1))*(1-v)**3
            z+=.032*max(0,-a)**4*(1-v)**2
            pattern[i,j]=(dx+(r+fold)*sin(t),dy+(depth+fold)*cos(t),z)
            radius[i,j]=r-.017,depth-.016
            center[i,j]=dx,dy
            hold[i,j]=1. if i==h-1 else .018
            uv[i,j]=(j/n,v)
    x=relax(pattern,hold,radius,center,{n:slit},.045)
    x[~slit,0]=x[~slit,n]=(x[~slit,0]+x[~slit,n])*.5
    # Drapé des deux demi-ceintures sur une même ellipse, partie commune à l'entrejambe.
    # Les bords intérieurs ont exactement les mêmes coordonnées pour les deux jambes.
    for i in range(h):
        v=i/(h-1)
        z=.061-length*(1-v)
        u=np.clip((z+.14)/.123,0.,1.)
        f=u*u*(3-2*u)
        if f<=0:continue
        for j in range(n+1):
            t=j/n
            k=min(t,1-t)
            a=min(1.,k/.394)*pi/2
            q=-s if t<=.5 else s
            ripple=(.003*sin(24*a+s+q)+.0018*sin(41*a+8*v))*(1-abs(sin(a))**12)*max(0.,1-(v-.72)*4)
            r=np.interp(z,[-.14,-.066,-.01,.026,.061],[.186,.196,.181,.17,.148])
            d=np.interp(z,[-.14,-.066,-.01,.026,.061],[.101,.113,.124,.119,.104])
            dx=s*((r+ripple)*cos(a)-.106)
            dy=q*(d+ripple)*sin(a)
            if k>.394:
                dy*=max(0,(.5-k)/.106)
            x[i,j,:2]=x[i,j,:2]*(1-f)+np.array([dx,dy])*f
            x[i,j,2]=x[i,j,2]*(1-f)+f*(z+.028*max(0.,(k-.394)/.106)*(1-v))
    return x,uv,n,slit

def motifs():
    """Atlas linéaire : encre Relais, encre Sillage, tricot ajouré."""
    y,x=np.mgrid[0:512,0:1024]
    u=x/1024;v=y/512
    def inside(d):return np.clip(.5-465*d,0.,1.)
    def glyph(a,b,g):
        def octagon(x,y,w,h,r=.094):
            X=abs(x)-w;Y=abs(y)-h
            return np.maximum(np.maximum(X,Y),X+Y+r)
        if g=='1':
            return np.minimum(octagon(a+.034,b,.091,.5,.005),
                np.maximum(octagon(a-.096,b-.382,.11,.118,.008),a*.87-b+.166))
        out=octagon(a,b,.302,.50)
        hole=octagon(a,b,.13,.338,.035) if g=='0' else octagon(a,abs(b)-.211,.125,.129,.028)
        return np.maximum(out,-hole)
    def jersey(digits):
        m=np.zeros_like(u)
        for side in [0,1]:
            a=(u-.25-side*.5)*tau
            if side==0:
                centre=.82-1.61*v+.185*np.sin(v*tau+.12)
                width=.294-.135*v
                x0,y0=.424,.691
                size=.147
            else:
                centre=-.26-.84*v-.29*np.sin(pi*v)
                width=.269-.113*v
                x0,y0=.08,.646
                size=.217
            band=inside(np.maximum(abs(a-centre)-width,v-1.03))
            m=np.maximum(m,band)
            for i,g in enumerate(digits):
                d=glyph((a-x0)/(size*2.08)+(i-.5)*.732,(v-y0)/size,g)
                m=np.maximum(m,inside(d*.154))
        return m
    # Trou oblong, décalé à chaque rang de mailles.
    dx=((x+3*(y//6%2))%6-2.5)/6
    dy=(y%6-2.5)/6
    thread=np.clip((np.sqrt(dx*dx+dy*dy*.77)-.113)*5,.15,1.)
    thread*=.89+.08*np.cos((dx-dy)*pi*2)+.03*np.cos((dx+dy)*pi*4)
    seams=inside(np.minimum(abs(v-.032),abs(v-.043))-.0017)
    thread*=1-.37*seams
    return np.stack((jersey('10'),jersey('08'),thread),axis=-1)
