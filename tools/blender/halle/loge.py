"""Petite loge de presse. Le repère du casque est au centre du tapis, face à la piste."""
import sys
from pathlib import Path
from math import pi, tau

sys.path.insert(0,str(Path(__file__).parent))
import studio as h
from studio import box, line, band, cyl, lathe, local, rot

ink='101e2b'; iron='263847'; blind='0d1722'; brass='d79a45'; edge='f9d496'
oak='97603a'; copper='a46025'; cream='ead5a3'; lamp='ffd889!'

def build():
    h.reset()
    # Plancher marqueté en chêne et tapis bleu de la table des officiels.
    box((0,-.20,-.111),(5.14,2.96,.204),ink,.19,.021)
    for k in range(-13,14):
        box((k*.185,-.20,-.029),(.183,2.89,.054),
            ['835432','895838','623723','9b6845','744c36'][(k*7)%5])
    for s in (-1,1):
        for x,w,c in [(2.43,.017,brass),(2.39,.008,edge),(1.72,.026,brass),(1.67,.008,edge)]:
            box((x*s,-.2,0),(w,2.86,.006),c)
        for y in (-1.52,1.153):
            box((s*1.22,y,.002),(2.43,.017,.007),brass)
    box((0,0,.003),(2.39,1.951,.014),'172d40',.18)
    for r,w,c in [(.865,.025,iron),(.842,.013,brass),(.787,.009,brass),(.51,.012,iron)]:
        band((0,0,.0106),r,w,.003,c,64)
    for j in range(24):
        with local(r=j*tau/24):
            box((.728,0,.012),(.087 if j%3==0 else .046,.011,.002),brass)
    # Balustrade basse près de l'axe du stade. Voir la ligne de touche
    # au-dessous de soi sans avoir à se pencher au-delà du garde-corps.
    for s in (-1,1):
        x=s*2.445
        for z,w,c in [(.108,.083,iron),(.81,.057,brass),(.853,.089,oak)]:
            box((x,-.21,z),(w,2.71,w*.6),c,.008)
        for i in range(-4,5):
            box((x,i*.286-.17,.456),(.022,.032,.784),iron)
    for z,depth,ht,c in [(.109,.112,.166,iron),(.185,.116,.018,brass),
                        (.539,.048,.021,brass),(.641,.101,.063,ink),
                        (.682,.132,.026,brass),(.711,.141,.04,oak)]:
        box((0,1.142,z),(4.948,depth,ht),c,.01,.004)
    for i in range(-10,11):
        x=i*.244
        if not i%5:
            lathe((x,1.142,0),[(0,.069),(.18,.069),(.22,.047),(.57,.043),(.594,.058),(.682,.058)],iron,10)
            for z in (.183,.589):cyl((x,1.142,z),.063,.017,brass,10)
        else:
            box((x,1.142,.403),(.019,.033,.441),iron)
        if i<10:
            for d in (-1,1):
                line((x,1.142,.363),(x+.122,1.142,.363+d*.157),.012,brass)
                line((x+.122,1.142,.363+d*.157),(x+.244,1.142,.363),.012,iron)
    # Plaque en laiton émaillé pour la commande de retour. La lettre est posée par Godot.
    with local((0,.975,.782),rot(.51,'X')):
        box((0,0,-.023),(.86,.194,.053),brass,.037,.006)
        box((0,0,.004),(.838,.178,.007),ink,.031)
        for s in (-1,1):
            cyl((s*.378,0,.013),.014,.008,edge,10)
            box((s*.378,0,.017),(.016,.004,.002),copper)
    for s in (-1,1):
        # Une lampe de pupitre de chaque couleur et deux patères.
        x=s*1.85
        lathe((x,1.118,.725),[(0,.105),(.028,.102),(.041,.062),(.13,.04),(.159,.033)],iron,12)
        for z,r,c in [(.76,.089,brass),(.842,.049,edge),(.876,.071,brass),(.991,.074,brass)]:
            cyl((x,1.118,z),r,.019,c,12)
        cyl((x,1.118,.936),.056,.104,'ff8c35!' if s<0 else '55bfff!',12)
        for j in range(5):
            with local((x,1.118,.933),j*tau/5):
                box((.06,0,0),(.008,.015,.11),iron)
        lathe((x,1.118,1),[(0,.093),(.024,.068),(.051,.034),(.06,.018)],ink,12)
    for z,w,c in [(.24,.087,ink),(.68,.056,brass),(.724,.083,oak)]:
        box((0,-1.55,z),(4.95,w,w),c,.013)
    box((0,-1.55,.335),(4.91,.039,.65),iron)
    h.localmesh('Loge de presse',True)
    h.save('loge')

if __name__=='__main__':build()
