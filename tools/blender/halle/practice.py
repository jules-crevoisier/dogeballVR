"""Pistes d'échauffement de la Halle. Les murs collision restent dans PracticeCourt.cs.
Blender Z haut, médaillons et coussins en relief dans l'épaisseur des parois."""
import sys
from pathlib import Path
from math import cos,sin,pi,tau
sys.path.insert(0,str(Path(__file__).parent))
from studio import box,line,local,cyl,band,lathe,reset,rot,localmesh,save

ink='142637'
stripe='dbcfaa'
blue='26475f'
hide='773d28'
iron='3d5059'
shadow='0d1822'
brass='ad7342'
gold='e59835'
lamp='ffe49b!'
brick='b95530'
lanes=(-5.9,-1.98,1.98,5.9)

def rail(width,segments):
    # Le rembourrage habille la ceinture. La rive orientée vers le terrain est à Y = 0.
    box((0,.198,.72),(width,.21,1.44),shadow)
    box((0,.076,.087),(width,.117,.148),iron)
    box((0,.107,1.405),(width,.189,.107),ink,.04)
    box((0,.112,1.455),(width,.139,.026),brass,.012)
    box((0,.155,1.046),(width,.205,.117),stripe)
    w=width/segments
    for i in range(segments):
        with local(((i-.5*(segments-1))*w,0,0)):
            c=blue if i%2 else '2b5061'
            box((0,.097,.563),(w-.012,.193,.854),c,.047,.036)
            box((0,.107,1.193),(w-.012,.213,.312),c,.042,.032)
            for s in (-1,1):
                box((s*(w*.5-.087),-.003,.551),(.011,.009,.685),ink)
            for h in (.206,.921,1.287):box((0,-.002,h),(w-.151,.009,.012),ink)

def target(x):
    # Rond de cuir en retrait, liserés en toile, repères en laiton et bloc numéroté.
    with local((x,.122,1.648),rot(pi/2,'X')):
        box((0,.074,-.171),(3.81,3.54,.092),ink)
        for i in range(-9,10):
            box((i*.193,.11,-.101),(.183,3.36,.091),('6d3e2d','8d563a','754631','855036')[(i+2)%4],.011)
        box((0,1.658,-.01),(3.812,.142,.094),shadow,.016)
        box((0,1.694,.043),(3.81,.023,.011),brass)
        for s in (-1,1):
            box((s*1.72,.108,-.02),(.116,3.31,.216),iron)
            box((s*1.72,.121,.092),(.07,3.238,.023),ink)
            for y in (.22,.64,1.31,1.426):
                cyl((s*1.72,y,.112),.022,.032,brass,8)
        lathe((0,0,0),[(-.052,1.285),(.028,1.313),(.081,1.248)],shadow,40)
        cyl((0,0,.088),1.179,.033,hide,48)
        for r,w,h,c in [(1.26,.051,.097,brass),(1.188,.013,.112,stripe),(.997,.064,.112,'dcb990'),(.67,.023,.112,'e19b52'),(.431,.21,.115,ink)]:
            band((0,0,h),r,w,.012,c,48)
        cyl((0,0,.114),.319,.043,brick,32)
        for i in range(24):
            with local(r=tau*i/24):
                box((1.106,0,.111),((.116 if i%3==0 else .058),.018,.011),stripe)
        # Oreilles cousues et attaches sous le linteau commun.
        for s in (-1,1):
            with local((s*1.381,.901,.043)):
                box((0,0,0),(.302,.881,.106),hide,.046,.017)
                for j in (-1,1):cyl((0,.316*j,.072),.036,.022,brass,10)
    # Poteaux et projecteur avec volets métalliques.
    for s in (-1,1):
        box((s*1.49+x,.108,3.64),(.053,.081,.692),iron)
        line((s*1.49+x,.108,3.693),(s*.594+x,-.087,3.464),.034,iron)
    box((x,-.068,3.485),(1.38,.359,.127),iron,.052,.022)
    box((x,-.161,3.446),(1.266,.201,.066),lamp,.007)
    box((x,-.251,3.483),(1.374,.041,.091),ink)

def run():
    reset()
    # Le vernis, les lignes de jeu et les lames du plancher sont calculés dans le shader.
    box((0,0,-.062),(15.46,8.52,.124),ink)
    for r in (0,pi):
        with local(r=r):
            with local((0,3.792,0)):
                for x in lanes:target(x)
                for x in (-7.45,-3.94,0,3.94,7.45):
                    box((x,.073,1.934),(.191,.18,3.9),ink,.029)
                    for h in (.2,1.469,3.31,3.92):box((x,.073,h),(.215,.204,.059),brass,.036)
                box((0,.096,3.938),(15.061,.188,.139),iron)
                box((0,.036,3.922),(15.062,.081,.041),brass)
                for i in range(46):box(((i-22.5)*.331,.066,3.666),(.014,.028,.402),iron)
            with local((7.37,0,0),-pi/2):
                rail(7.628,8)
                for i in range(9):box(((i-4)*.917,.172,1.822),(.033,.043,.776),iron)
                for h in (1.683,1.84,2.079,2.236):box((0,.167,h),(7.562,.03,.021),iron)
                box((0,.167,2.279),(7.562,.083,.073),hide,.022)
                for j in range(7):
                    box(((j-3)*1.087,.644,.254),(.842,.697,.493),brick if j%2 else 'c48746',.047)
                    box(((j-3)*1.087,.644,.529),(.851,.71,.097),ink,.036)
            # Poutres de retenue des filets en dehors du volume des joueurs.
            for x in (-7.469,-3.94,0,3.94,7.469):
                line((x,3.869,3.842),(x,2.873,5.06),.078,iron)
                line((x,3.874,3.94),(x,3.874,5.12),.094,ink)
                box((x,3.874,4.004),(.147,.14,.118),brass)
    for x in (-7.469,-3.94,0,3.94,7.469):
        box((x,0,5.11),(.091,7.886,.112),iron)
    localmesh('Pistes et cuirs',True)
    save('atelier')

if __name__=='__main__':run()
