"""Atelier de la Halle 10. Baies ouvertes de 15 x 8 m. Blender 4.3."""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
from studio import (reset, box, deck, band, line, cyl, local, localmesh, save, rot, pi,
                    ink, carbon, black, ice, blue, warm, lime, white, alloy, ash, glow, fire)

reset()
# Un seul maillage pour les quatre pistes et les parois, ombrage précalculé.
box((0,0,-.08),(15.4,8.4,.15),ink)
box((0,0,5.6),(16,9,.2),black)
for side in [-1,1]:
    box((7.57*side,0,2.7),(.2,8.4,5.6),carbon)
    box((0,4.07*side,2.7),(15.3,.2,5.6),ink)
    for h in [.18,1.05,3.54,4.94]:
        box((7.43*side,0,h),(.12,8,.12),alloy)
        box((7.355*side,0,h+.016),(.035,8,.032),blue if h<2 else warm)
    for i in range(-4,5):
        box((7.37*side,i,2.3),(.22,.15,4.6),ink,.04)
        line((7.32*side,i,4.16),(6.1*side,i,5.42),.2,alloy)
    for x in [-5.9,-1.98,1.98,5.9]:
        # Cible encastrée, segments de mesure et nervures de protection.
        with local((x,side*3.94,1.36),rot(pi/2*side,'X')):
            box((0,.85,0),(3.86,5.2,.12),carbon,.08)
            cyl((0,0,.074),1.29,.032,black,48)
            for radius,width,c in [(1.26,.092,alloy),(1.13,.027,blue),(.95,.018,ice),(.64,.048,carbon),(.31,.035,blue),(.15,.128,ice)]:
                band((0,0,.109),radius,width,.032,c,48)
            for k in range(12):
                with local(r=k*pi/6):
                    box((1.19,0,.14),(.12,.038,.06),glow if k%3==0 else ash)
            for s in [-1,1]:
                box((s*1.443,.92,.075),(.158,4.31,.125),ink,.03)
                box((s*1.442,.35,.15),(.028,2.77,.018),blue)
            box((0,2.07,.075),(2.7,.92,.075),black,.06)
            box((0,2.558,.12),(2.12,.032,.03),warm)
            for i in range(-8,9):
                box((i*.149,3.18,.065),(.064,.55,.084),alloy,.01)
for y in [-3.6,-1.8,0,1.8,3.6]:
    box((0,y,5.15),(15,.24,.28),carbon)
    for x in [-5.9,-1.98,1.98,5.9]:
        box((x,y,4.987),(2.83,.21,.084),glow,.03)
for i,x in enumerate([-5.9,-1.98,1.98,5.9]):
    for j in range(8):
        box((x,3.5-j,-.036),(3.83,.984,.072),'203247' if j%2==0 else '24364c',.04)
    for s in [-1,1]:
        deck(x+s*1.38,0,.041,7.88,ash)
        deck(x+s*1.312,0,.015,7.88,ice)
        for t in range(16):
            deck(x+s*1.22,3.75-t*.5,.135 if t%2 else .081,.025,glow if t%4==0 else alloy)
        for y in [-2.2,1.8]:
            band((x,y,.007),.77,.033,.01,blue if y<0 else lime,48)
            band((x,y,.009),.89,.009,.01,white,48)
        for j in range(3):
            deck(x+.124*s,.68-j*.43,.298,.08,white,.009,-s*.55)
localmesh("Atelier",True)
save("atelier")
