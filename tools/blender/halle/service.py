"""Retour de balle de la Halle. Repère centré sur le ballon, en mètres."""
import sys
from pathlib import Path
from math import sin,cos,pi,tau
sys.path.insert(0,str(Path(__file__).parent))
import studio as h
from studio import local,box,line,cyl,band,lathe,rot,loft
dark='111c26'
ocean='183442'
enamel='224655'
rubber='0c111b'
white='efe7cb'
trim='a3aa9f'
saffron='f2a528'
bulb='ffda75!'
copper='ae5d28'

def plate(w,d,z,c,rounding=.05,bevel=.004):
    x=w*.5
    y=d*.5
    corners=[(x-rounding,y-rounding),(-x+rounding,y-rounding),(-x+rounding,-y+rounding),(x-rounding,-y+rounding)]
    rings=[]
    for height,e in [(-.022,bevel),(-.012,0),(z-bevel,0),(z,bevel)]:
        row=[]
        for i,(u,v) in enumerate(corners):
            for j in range(7):
                a=(i+j/6)*pi/2
                row.append((u+(rounding-e)*cos(a),v+(rounding-e)*sin(a),height))
        rings.append(row)
    loft(rings,c)

def cradle():
    # Turned rubber cup, brass return spring, enamel bonnet.
    lathe((0,0,0),[(-.394,.129),(-.344,.188),(-.299,.204),(-.259,.187)],ocean,56)
    cyl((0,0,-.263),.196,.024,rubber,56)
    cyl((0,0,-.253),.195,.008,trim,56)
    cyl((0,0,-.241),.16,.031,dark,48)
    band((0,0,-.238),.169,.018,.009,bulb,48)
    lathe((0,0,0),[(-.231,.175),(-.215,.201),(-.204,.197)],saffron,64)
    band((0,0,-.206),.198,.055,.009,rubber,64)
    band((0,0,-.199),.187,.018,.009,white,64)
    cyl((0,0,-.207),.149,.013,dark,56)
    for i in range(24):
        with local(r=tau*i/24):
            box((.178,0,-.193),(.019,.004,.003),saffron if i%6==0 else rubber)
    # A shallow, enamelled strike plate in front of the spring.
    with local((0,-.219,-.355),rot(1.31,'X')):
        plate(.403,.128,.015,rubber,.025,.008)
        with local((0,0,.013)):plate(.391,.117,.014,saffron,.021,.006)
        for s in (-1,1):
            for j in range(3):
                box((s*(.146+.01*j),0,.028),(.004,.04-.006*j,.003),copper)
    cyl((0,.112,-.472),.13,.258,dark,48)
    band((0,.112,-.443),.135,.009,.012,trim,48)
    for i in range(32):
        with local((0,.112,0),r=tau*i/32):
            box((.13,0,-.508),(.008,.01,.101),enamel)
    band((0,.112,-.569),.133,.013,.028,rubber,48)

def rail():
    # One uninterrupted fascia; the end pieces follow the rolled corners.
    with local((0,-.121,-.612),rot(1.164,'X')):
        with local((0,0,-.076)):plate(1.701,.217,.048,dark,.061,.012)
        with local((0,0,-.035)):plate(1.68,.207,.026,white,.059,.006)
        with local((0,0,-.012)):plate(1.662,.185,.021,ocean,.057,.006)
        for s in (-1,1):
            box((s*.253,0,.011),(.003,.128,.003),trim)
            for x in (-.795,.795):
                cyl((x,.051*s,.013),.006,.005,trim,10)
                box((x,.051*s,.017),(.008,.002,.001),rubber)
            with local((s*.116,0,.012)):
                cyl((0,0,-.002),.079,.022,trim,32)
                cyl((0,0,.007),.073,.019,rubber,32)
                lathe((0,0,0),[(.006,.066),(.02,.066),(.026,.06)],enamel,40)
        box((0,0,.012),(.003,.092,.004),trim)

def legs():
    # Sculpted base and longitudinal ribs of the feeder, below the control surface.
    lathe((0,.131,0),[(-2.2,.154),(-.855,.155),(-.779,.204),(-.724,.213),(-.709,.194),(-.65,.184)],ocean,36)
    for z,r,w in [(-.751,.213,.019),(-.826,.187,.016),(-.865,.165,.053),(-1.005,.161,.014)]:
        band((0,.131,z),r,.019,w,saffron if z==-.826 else rubber,36)
    for s in (-1,1):
        line((s*.172,.146,-.826),(s*.52,.049,-.646),.052,dark,.04)
        for j in range(3):
            with local((0,.131,0),s*(.51+.26*j)):
                box((0,-.156,-1.31),(.012,.008,.826),enamel)

if __name__=="__main__":
    h.reset()
    cradle()
    rail()
    legs()
    h.localmesh('Service',True)
    h.save('service')
