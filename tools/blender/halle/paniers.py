"""Panier de la Halle, repère à l'axe du cercle. Blender 4.3, mètres, face -Y."""
import sys
from pathlib import Path
from math import cos, sin, tau, pi

sys.path.insert(0, str(Path(__file__).parent))
import studio as h
from studio import box, line, band, cyl, local, rot

ink, steel, brass, ivory = '122338', '607c85', 'cd8840', 'fff3d4'
led, fire, rubber = 'ffd37c!', 'ff5719', '102032'

def mesh(name, ao=True):
    h.localmesh(name, ao)
    for data in (h.verts,h.faces,h.cols,h.weights):
        data.clear()

def plate(x,y,z,w,d,height,colour,chamfer=.0):
    with local((x,y,z),rot(pi*.5, 'X')):
        box((0,0,0),(w,height,d),colour,chamfer,min(chamfer,.008))

def panel():
    # Tôle émaillée à angles coupés, réglettes lumineuses et compteur central.
    plate(0,.655,.40,2.1,.10,1.26,ink,.12)
    plate(0,.60,.40,2.044,.026,1.201,brass,.10)
    plate(0,.584,.40,1.997,.013,1.149,'344b57',.09)
    plate(0,.573,.40,1.93,.014,1.083,'162939',.065)
    plate(0,.56,.27,.87,.014,.61,ivory,.046)
    plate(0,.55,.27,.79,.011,.526,'23414c',.025)
    plate(0,.562,.744,1.32,.031,.277,steel,.046)
    plate(0,.537,.744,1.28,.032,.24,ink,.028)
    for side in (-1,1):
        plate(side*.86,.548,.374,.043,.039,.693,led,.01)
        plate(side*.77,.552,.374,.025,.02,.69,steel)
        for i in range(4):
            line((side*.526,.543,.03+.119*i),(side*.698,.543,.09+.119*i),
                 .026,brass if i<3 else led,.021)
        for z in (-.072,.858):
            with local((side*.864,.541,z),rot(pi*.5,'X')):
                cyl((0,0,0),.035,.059,steel,10)
                cyl((0,0,.033),.019,.012,ink,6)
        # Contreforts en retrait du terrain, jusque sur la balustrade.
        x=side*.525
        line((x,.714,.91),(x,.714,-2.066),.111,ink)
        line((x,.647,-.204),(x,.647,-1.968),.064,steel)
        line((x,.604,-.317),(x,.604,-.912),.02,brass)
        box((x,.717,-2.02),(.22,.224,.117),ink,.024,.021)
        box((x,.706,-1.924),(.143,.148,.061),brass,.014)
        line((x,.754,-.568),(side*.162,.754,.419),.068,steel)
        line((side*.097,.513,-.153),(side*.097,.382,-.014),.04,brass)
    plate(0,.518,-.046,.34,.052,.281,ink,.052)
    box((0,.445,-.022),(.258,.144,.082),fire,.043,.015)
    # Cercle tubulaire de 80 cm, protégé par des manchons au départ du filet.
    profile=[]
    for i in range(49):
        a=i*tau/48
        profile.append([((.4+.023*cos(j*tau/8))*cos(a),(.4+.023*cos(j*tau/8))*sin(a),
                         .023*sin(j*tau/8)) for j in range(8)])
    h.loft(profile,fire,False)
    band((0,0,.014),.417,.035,.015,led)
    for i in range(12):
        with local(r=i*tau/12):
            box((.392,0,-.026),(.03,.036,.043),brass)
    mesh('Panneau')

def net():
    rows=[(.391,-.035),(.34,-.149),(.274,-.269),(.227,-.393),(.22,-.523)]
    def cord(i,k):
        r,z=rows[k]
        a=(i+(k%2)*.5)*tau/12
        return (r*cos(a),r*sin(a),z)
    for k in range(len(rows)-1):
        for i in range(12):
            for dx in (0,-1 if k%2==0 else 1):
                line(cord(i,k),cord(i+dx,k+1),.012,ivory)
    band((0,0,-.523),.226,.012,.014,ivory,24)
    mesh('Filet',False)

if __name__=='__main__':
    h.reset()
    panel()
    net()
    h.save('panier')

