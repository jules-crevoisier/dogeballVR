"""Galerie des équipes • boiseries, ferronnerie et quais tournants de la Halle."""
from math import cos,sin,pi,tau,sqrt
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
import studio as h


def make():
    box,line,lathe,band,cyl=h.box,h.line,h.lathe,h.band,h.cyl
    local=h.local
    jet='0a121d'; forge='152839'; steel='314854'; glass='506775'
    walnut='4b291e'; wood='8b5533'; oak='ae7c48'; gold='dba45e'; nickel='fde5af'
    lantern='ffca76!'; flame='ff7535!'; frost='65b3ff!'
    # Intarsia of short oak boards, articulated into three runs.
    box((0,0,-.074),(12.,9.2,.142),jet)
    for k in range(-23,24):
        x=k*.201
        for j in range(4):
            y=(j-1.6)*2.34+(k%3-1)*.551
            box((x,y,-.021),(.198,2.335,.039),['65412e','573628','734933','794d34','865134'][(j*31+k*53)%5])
    for r,w,mat in [(1.26,.072,forge),(1.252,.015,gold),(1.215,.008,nickel),(1.038,.017,oak),(.89,.008,gold)]:
        band((0,0,.002),r,w,.002,mat,80)
    for i in range(60):
        with local(r=i*tau/60):
            h.deck(1.126,0,.113 if i%5==0 else .071,.023 if i%5==0 else .008,gold,.004)
    # Back and side walls with a frieze, wrought bars, opaque lower wainscot.
    for side in (-1,1):
        for xi in range(5):
            with local((side*(2.5+.91*xi),3.98,0),0):
                box((0,0,1.9),(.92,.12,4),forge)
                for k in (-1,1):
                    box((k*.436,-.134,2.03),(.056,.169,4.1),steel)
                for i in range(4):
                    box((0,-.082,.625+i*.812),(.785,.056,.733),glass if i>0 else walnut)
                box((0,-.141,1.027),(.878,.10,.079),gold)
        box((side*4.68,0,1.66),(.35,9.1,4.76),forge)
        for k in range(-4,5):
            box((side*4.48,k*1.,1.414),(.119,.901,3.52),steel,.074,.035)
            box((side*4.39,k*1.,1.55),(.072,.813,2.85),walnut)
            box((side*4.32,k*1.,1.57),(.076,.659,2.648),wood)
            box((side*4.31,k*1.,3.042),(.21,.869,.036),gold)
        # Riveted columns, arched corbels, plinth.
        for x,y in [(1.65,3.865),(3.77,.928),(3.873,-1.62)]:
            with local((x*side,y,0)):
                lathe((0,0,0),[(0,.218),(.202,.218),(.222,.198),(.553,.18),(.636,.126),(3.45,.111),(3.65,.197),(3.72,.23)],forge,12)
                for t,r in [(.219,.207),(.576,.184),(.702,.145),(3.405,.148),(3.59,.188),(3.648,.199)]:cyl((0,0,t),r,.034,gold,12)
                for i in range(8):
                    with local(r=i*pi/4):box((.124,0,2.044),(.021,.04,2.615),steel)
                with local((0,0,2.977),h.rot(pi/2,'X')):
                    for s in (-1,1):
                        a=pi*.5 if s>0 else 0
                        band((-s*.824,0,0),.828,.033,.075,gold,12,a,a+pi*.5)
    box((0,-4.24,2.1),(10,.26,4.67),forge)
    for j in range(-8,9):
        x=j*.53
        box((x,-4.07,1.59),(.497,.126,2.76),steel,.033)
        box((x,-3.984,1.639),(.421,.098,2.408),walnut)
        for z in (.87,1.816,2.454):box((x,-3.911,z),(.405,.092,.03),gold)
    # Gallery facing the playing hall.
    for s in [-1,1]:
        box((s*1.989,3.983,3.563),(.771,.429,.227),jet)
    for z,b,t in [(.073,.139,forge),(.152,.028,gold),(.824,.048,steel),(.914,.095,walnut),(.967,.018,gold)]:
        box((0,3.78,z),(8.2,.115,b),t,.01)
    for j in range(-15,16):
        with local((j*.26,3.78,0)):
            box((0,0,.459),(.025,.037,.77),forge)
            box((0,0,.576),(.054,.058,.143),gold)
            for k in (-1,1):
                line((k*.13,0,.384),(0,0,.777),.016,steel)
                line((k*.13,0,.384),(0,0,.182),.016,steel)
    # Steel trusses follow the curvature of an elliptical shed roof.
    for i in range(-8,9):
        x=i*.538
        z=4.577-.052*x*x
        box((x,0,z),(.056,8.05,.085),forge)
        if abs(i)<8:
            with local((x+.264,0,4.58-.052*(x+.264)**2),h.rot(.104*(x+.264),'Y')):
                box((0,0,.042),(.549,8.5,.026),'496577')
    for j in range(-2,3):
        y=j*1.795
        for i in range(-8,8):
            x0,x1=i*.538,(i+1)*.538
            for z,m in [(4.516,forge),(4.235,steel)]:
                line((x0,y,z-.052*x0*x0),(x1,y,z-.052*x1*x1),.072,m,.092)
            for a,b in [(4.495,4.253),(4.253,4.495)]:
                line((x0,y,a-.052*x0*x0),(x1,y,b-.052*x1*x1),.024,gold)
    # A row of paired incandescent lamps casts a warm wash over the deck.
    for i in range(-3,4):
        x=i*1.118;z=4.189-.052*x*x
        with local((x,1.744,z)):
            cyl((0,0,-.205),.018,.422,forge)
            lathe((0,0,-.45),[(0,.146),(.068,.131),(.14,.08),(.153,.043)],gold,16)
            cyl((0,0,-.48),.126,.047,lantern,16)
    for s in (-1,1):
        red=s<0
        accent='eb5225' if red else '1468be'
        pin='ed925e' if red else '74b9d1'
        shade='722218' if red else '103567'
        dark='381e20' if red else '0e213b'
        # Painted ironwork. The inner side opens towards the station clock.
        with local((s*2.24,2.31,0),-s*.769):
            # fluted turntable, brake teeth and solid ivory step line.
            lathe((0,0,0),[(0,.838),(.052,.842),(.079,.833),(.15,.768),(.398,.719),(.452,.754),(.504,.757),(.528,.732)],jet,64)
            for z,r,w,b,c in [(.064,.837,.056,.044,steel),(.085,.834,.053,.015,gold),
                    (.135,.785,.059,.046,forge),(.163,.782,.035,.01,accent),(.315,.75,.029,.212,steel),
                    (.435,.775,.074,.052,forge),(.47,.778,.065,.028,gold),(.49,.773,.026,.012,nickel),
                    (.531,.719,.067,.006,oak),(.536,.628,.016,.005,accent)]:
                band((0,0,z),r,w,b,c,60)
            for j in range(32):
                with local(r=tau*j/32):
                    box((.744,0,.279),(.032,.119,.201),forge,.012)
                    box((.758,0,.271),(.018,.087,.174),jet)
                    box((.753,0,.32),(.03,.033,.024),gold)
                    h.deck(.594,0,.044,.008,nickel,.537)
            cyl((0,0,.529),.602,.015,'283346',56)
            # Framed silk standard with a scalloped edge and a radiating sun motif.
            for k in (-1,1):
                x=k*.913
                box((x,.724,1.781),(.141,.26,3.566),forge,.022,.021)
                for xp in [x-.052,x+.052]:
                    box((xp,.575,1.632),(.019,.032,2.953),gold)
                for z in [.183, .346, .568, 2.98,3.093,3.216]:
                    box((x,.665,z),(.216,.318,.053),steel,.018,.012)
                    box((x,.492,z),(.063,.033,.036),nickel)
                line((x,.552,.697),(x,.552,2.835),.028,lantern)
            box((0,.761,1.864),(1.798,.089,3.164),dark)
            box((0,.704,1.797),(1.654,.039,2.931),shade)
            box((0,.677,1.848),(1.493,.03,2.893),accent)
            # Twin stripes and gold foil inlaid at the edge.
            for k in (-1,1):
                for x,w,c in [(.756,.045,jet),(.801,.012,gold),(.702,.013,pin),(.662,.024,nickel)]:
                    box((x*k,.637,1.847),(w,.033,2.841),c)
                for j in range(4):
                    z=.731+j*.151
                    line((k*.509,.634,z+.278),(k*.107,.634,z),.048,pin,.016)
            with local((0,.585,2.123),h.rot(pi/2,'X')):
                cyl((0,0,.011),.61,.024,shade,48)
                band((0,0,.031),.611,.009,.012,nickel,48)
                band((0,0,.027),.566,.018,.016,pin,48)
                for i in range(36):
                    with local(r=tau*i/36):
                        box((.484,0,.042),(.131 if i%3==0 else .066,.008,.01),gold)
                # Cast arch over the cornice.
                band((0,0,.061),1.004,.088,.128,forge,40,0,pi)
                band((0,0,.135),.984,.015,.029,gold,40,0,pi)
            box((0,.656,3.192),(2.14,.531,.199),jet,.078,.024)
            for z,m in [(3.233,gold),(3.14,steel),(3.095,gold)]:
                box((0,.656,z),(2.20,.546,.027),m,.097)
            for i in range(12):
                box((i*.143-.788,.416,3.057),(.102,.132,.029),lantern,.017)
            box((0,.723,.649),(1.764,.173,.06),gold)
            for k in (-1,1):
                box((k*.857,.343,2.723),(.123,.27,.12),forge)
                with local((k*.834,.201,2.693),h.rot(k*.35,'Y')):
                    cyl((0,0,-.093),.086,.16,jet,12)
                    cyl((0,0,-.147),.091,.033,gold,12)
                    cyl((0,0,-.179),.074,.039,lantern,12)


if __name__=="__main__":
    h.reset()
    make()
    h.localmesh('Coursive',True)
    h.save('balcon')
