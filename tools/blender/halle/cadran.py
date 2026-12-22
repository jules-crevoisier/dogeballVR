"""Marquage moulé du ballon Flèche 10. Les trois fuseaux ont le même patron.
RGB du deuxième atlas = relief, seuil d'allumage, vernis. Aucune police externe.
"""
import numpy as np
from math import pi, tau


def atlas(size=1024):
    # Coordonnées en pixels de patron, origine en haut à gauche.
    y,x=(np.indices((size,size),dtype=np.float32)+.5)*(1024/size)
    albedo=np.empty((size,size,3),np.float32)
    relief=np.zeros((size,size,3),np.float32)
    noir='101e30'; navy='0a1321'; petrol='16334a'; orge='ffad06'
    orange='ff5011'; blanc='fff3ce'; bleu='00cdfb'
    def color(h):return tuple(int(h[i:i+2],16)/255 for i in [0,2,4])
    def put(mask,c,h=.42,l=0.,v=.12):
        if isinstance(c,str):albedo[mask]=color(c)
        else:albedo[mask]=c[mask]
        for j,k in enumerate([h,l,v]):
            relief[:,:,j][mask]=k if np.isscalar(k) else k[mask]
    def poly(a,b,vertices):
        # Even-odd fill. x grows right, y grows downward on the die.
        mask=np.zeros(x.shape,bool)
        x0,y0=vertices[-1]
        for x1,y1 in vertices:
            if abs(y1-y0)>1e-8:
                mask^=((b>=min(y0,y1))&(b<max(y0,y1))&(a<x0+(x1-x0)*(b-y0)/(y1-y0)))
            x0,y0=x1,y1
        return mask
    def mark(a,b,c,accent):
        # Ligature 10 : aile de chemin de fer, barre de l'aiguille et cadran oblong.
        a=a+.136*b
        put(poly(a,b,[(-83,-37),(-31,-37),(-11,-57),(1,-57),(1,55),(-25,55),(-25,-15),
                      (-68,-15)]),c,.655,0,.37)
        put(poly(a,b,[(-64,-8),(-32,-8),(-32,9),(-52,9)]),accent,.66,0,.38)
        put(poly(a,b,[(-47,16),(-32,16),(-32,37)]),c,.66,0,.38)
        dx=a-37
        d=np.hypot(dx,np.maximum(0,np.abs(b)-27))
        put((d<=30)&(d>=8),c,.655,0,.37)
    a=(x-12)/1000
    b=(y-10)/590
    put(x>-1,navy)
    panel=(y<610)
    # Large taper: cream leading edge, orange underprint, ink in the recessed grooves.
    var=.10+.102*np.cos(2*pi*(a-.23))+.028*np.cos(4*pi*a)
    toe=.195+.52*a+.204*np.sin(2.4*a+.41)
    grad=np.clip(.76-.29*np.cos(tau*a+.94)+.148*np.sin(2*pi*b),0,1)
    gold=np.stack([np.ones_like(x),.622+.216*grad,.008+.118*grad],axis=2)
    put(panel,gold,.52,0,.23)
    put(panel&(b<.255+.049*np.sin(2*pi*a)),orange,.493,0,.25)
    put(panel&(b<.183+.06*np.sin(1.7*pi*a)),navy,.49,0,.37)
    put(panel&(b<.154+.045*np.sin(1.9*pi*a)),petrol,.506,0,.49)
    q=b-(.185+.647*a-.16*np.sin(2*pi*(a-.14)))
    # Pinstripe ending in a pair of rocket tails.
    edge=.958-.228*np.sin(a*pi)**2
    put(panel&(b>edge-.025),orange,.52,0,.22)
    put(panel&(b>edge),noir,.47,0,.49)
    put(panel&(b>edge+.044),blanc,.565,0,.33)
    put(panel&(b>edge+.119+.096*a),noir,.489,0,.41)
    put(panel&(b>edge+.226-.038*a),orge,.54,0,.21)
    # Inlaid chevron following the grain. Slanted print ticks count down to the centre.
    center=.405+.145*(a-.46)+.085*np.sin(pi*(a-.15))
    d=b-center
    for i in range(3):
        h=.087-.018*i
        t=a-.094*i+.114*d
        put((d>-.06-i*.065)&(d<-.012-i*.065)&(t>.007)&(t<.219-i*.037),blanc if i==0 else noir,.59,0,.19)
    put(poly(a,b,[(.974,.31),(.712,.544),(.58,.588),(.785,.531),(.963,.447)]),blanc,.615,0,.29)
    put(poly(a,b,[(.988,.312),(.768,.47),(.558,.538),(.734,.529),(.966,.396)]),noir,.60,0,.34)
    # Counter-rotating scale, inlaid in the dark rib. Eight fired segments.
    u=(a-.095)/.81
    z=b-(.098+.05*np.sin(1.95*pi*a))
    frame=(u>=0)&(u<=1)
    put(frame&(abs(z)<.042),navy,.282,0,.26)
    bar=frame&(abs(z)<.021)&(np.mod(u*9+.091+z*2.7,1)>.201)
    put(bar,'ffcf54',.65,.13+.10*np.minimum(8,np.floor(u*9+.091+z*2.7)),.6)
    for sign in (-1,1):
        put(frame&(abs(z-.032*sign)<.00181),'997449',.6,0,.62)
    # Embossed factory marks. Arrive in the wide area of the fuseau.
    mark((a-.482)*835,(b-.443)*729,noir,orange)
    u=a+.042*b
    put((u>.408)&(u<.597)&(b>.543)&(b<.551),noir,.536)
    put((u>.41)&(u<.594)&(b>.563)&(b<.578)&(np.mod((u-.41)*92,1)>.55),noir,.56)
    # Short blind dimples on the leading/trailing edge of the mould.
    for sign in (-1,1):
        j=sign*(b-.5)
        zone=panel&(abs(j-.466)<.0057)&(np.mod(a*48,1)>.46)
        put(zone,'b45416' if sign==1 else 'a7afad',.26,0,.05)
    # Endcap. The two poles share the same printing matrix.
    x0=x-251; y0=y-818
    r=np.hypot(x0,y0)
    angle=np.mod(np.arctan2(y0,x0)+pi*.5,tau)/tau
    put((y>=610)&(x<490),navy,.21,0,.24)
    put(r<187,'d79e53',.51,0,.82)
    put(r<181,noir,.39,0,.66)
    put(r<173,navy,.32,0,.42)
    # Indexable twelve-position bearing and printed 10 in an enamel disc.
    sector=np.mod(12*angle+.422,1)
    put((r<166)&(r>135)&(sector<.844),'40556a',.51,0,.5)
    put((r<163)&(r>138)&(sector>.064)&(sector<.78),orge,.58,
        .11+.071*np.mod(np.floor(12*angle+.422),12),.81)
    put(r<129,blanc,.55,0,.5)
    put(r<124,orange,.54,0,.32)
    put(r<118,blanc,.56,0,.35)
    put((r<109)&(r>94)&(np.mod(60*angle+.188,1)<.27),noir,.48)
    put((r<111)&(r>88)&(np.mod(4*angle+.03,1)<.06),orange,.48)
    put((r<85)&(r>82),noir,.51)
    mark((x0-6)/.958,y0/.958,noir,orange)
    # Dimpled grip. Packed as a heightfield for the studio product render as well.
    gx=(x-12)/9;gy=y/8.2
    gx+=.5*((gy.astype(int)%2)==1)
    dist=np.hypot(np.mod(gx,1)-.5,np.mod(gy,1)-.5)
    h=np.minimum(1,np.maximum(.0,1-dist*2.3))
    rng=np.random.default_rng(375)
    relief[:,:,0]+=rng.normal(0,.021,(size,size)).astype('f')+.16*h*panel
    albedo*=1+(rng.normal(0,.024,(size,size,1)).astype('f')+.046*h[:,:,None]*panel[:,:,None])
    return np.clip(albedo,0,1),np.clip(relief,0,1)
