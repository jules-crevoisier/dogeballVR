"""Les Tribunes. Deux loges de signalisation réaménagées en postes de tir.
Blender 4.3. Les dalles, paliers et rambardes reprennent le plan de collision.
Repère de la Halle : la coordonnée Blender Y est l'opposé du Z de Godot."""
import json, sys, math
from pathlib import Path
from math import sin, cos, pi, tau

sys.path.insert(0,str(Path(__file__).parent))
import studio as h
import gare as g
from studio import box, line, band, cyl, lathe, local, rot
from gare import block, beam, slab

data=json.loads((h.ROOT/'maps/tribune.json').read_text(encoding="utf-8"))
ink='101c2c'; iron='334554'; steel='5a6c76'; silver='a9b5b5'
rubber='141827'; rubber2='23324a'; gilt='db9a45'; brass='9e6535'
cream='f5e1b8'; white='ffefd7!'; honey='ffab25!'
slate='374955'; blue='1e4294'
teams=[('ce3816','87290c','ff6339!'),('205fc7','152d6c','58c2ff!')]

def face_disc(x,y,z,r,d,col,n=12):
    with local((x,y,z),rot(pi*.5,'X')):cyl((0,0,0),r,d,col,n)

def dial(x,y,z,r,side):
    """Écusson à double jonc, cadran en émail et flèches en laiton émaillé."""
    face_disc(x,y,z,r,.05,ink,24)
    face_disc(x,y+.031,z,r*.92,.038,brass,24)
    face_disc(x,y+.054,z,r*.814,.027,rubber,24)
    with local((x,y+.071,z),rot(pi*.5,'X')):
        band((0,0,0),r*.749,.013,.012,honey,24)
        for i in range(12):
            with local((0,0,0),tau*i/12):block(0,r*.86,.0,.013,.029,.014,cream)
    for k in (-1,1):
        for j in (0,1):
            beam((x+k*r*.35,y+.089,z+r*(j*.39-.42)*side),
                 (x,y+.089,z+r*(j*.39-.129)*side),.034,honey,.034)

def sign(x,y,z,w,c,ct):
    """Caisson suspendu, coins sertis et entretoises, lettrage posé dans le moteur."""
    box((x,y,z),(w,.122,.341),iron,.031,.022)
    box((x,y+.051,z),(w-.054,.041,.294),gilt,.014)
    block(x,y+.074,z,w-.091,.016,.255,ink)
    for u in (-1,1):block(x+(w/2-.117)*u,y+.087,z,.044,.008,.155,ct)
    for u in (-1,1):
        for v in (-1,1):face_disc(x+(w/2-.048)*u,y+.084,z+v*.129,.012,.014,silver,7)
    block(x,y+.081,z-.164,w-.08,.018,.021,c)

def body_panel(length,c,trim,led,with_door=False):
    """Façade dans le plan XZ, tournée vers l'intérieur du terrain (+Y)."""
    L=length*.5
    block(0,0,1.108,length,.048,2.184,ink)
    for u in (-1,1):
        x=u*(L-.11)
        box((x,.021,1.131),(.174,.132,2.25),iron,.022,.018)
        block(x,.093,1.1,.09,.024,2.042,steel)
        for z in (.275,1.08,1.84,2.05):face_disc(x,.109,z,.018,.022,brass,7)
        for z in (.132,2.11):
            box((x,.051,z),(.20,.15,.13),rubber2,.022,.012)
        block(x,.14,1.393,.014,.016,1.27,brass)
    block(0,.026,.162,length-.28,.12,.28,rubber2)
    block(0,.103,.223,length-.211,.031,.063,steel)
    block(0,.072,.296,length-.284,.104,.04,brass)
    # Quatre panneaux avec rainures et joints de compression.
    w=(length-.4)*.25
    for i in range(4):
        x=(i-1.5)*w
        box((x,.036,.805),(w-.013,.113,.967),trim,.044,.037)
        box((x,.083,.792),(w-.043,.06,.862),c,.022,.021)
        block(x,.118,1.144,w-.036,.01,.061,cream)
        for j in range(4):block(x,.118,.434+j*.052,w*.63,.009,.024,trim)
    block(0,.073,1.341,length-.37,.084,.093,rubber)
    block(0,.114,1.329,length-.52,.03,.021,brass)
    block(0,.019,1.732,length-.43,.092,.668,rubber2)
    if with_door:
        for i in range(8):
            z=1.428+.078*i
            block(0,.061,z,length-.51,.063,.071,steel if i%2 else slate)
        dial(0,.132,1.71,.264,1)
    else:
        for i in range(6):
            ww=(length-.485)/6
            x=(i-2.5)*ww
            block(x,.083,1.756,ww-.025,.041,.548,'172c38' if i%2 else '2b4452')
            block(x,.11,1.992,ww-.061,.028,.031,'f4bb66!')
            block(x,.114,1.805,ww-.01,.022,.018,gilt)
            block(x,.114,1.661,ww-.01,.02,.017,steel)
        block(0,.116,1.438,length-.52,.037,.03,brass)
        # Croisillons rivetés du châssis.
        for u in (-1,1):
            beam((u*(L-.243),.151,1.401),(u*.29,.151,2.055),.056,iron)
        dial(0,.128,1.738,.223,1)
    block(0,.041,2.164,length,.146,.175,trim)
    block(0,.13,2.126,length,.037,.064,c)
    block(0,.129,2.212,length-.05,.017,.024,led)

def portal(cx,cy,z,up):
    """Socle en fonte à secteurs de porcelaine, repère fixe sous l'effet de transport."""
    with local((cx,cy,z)):
        lathe((0,0,0),[(.006,.682),(.039,.671),(.057,.617),(.062,.515)],ink,36)
        cyl((0,0,.063),.509,.015,rubber2,36)
        band((0,0,.049),.65,.029,.023,brass,36)
        band((0,0,.065),.53,.031,.018,honey,36)
        for j in range(8):
            a=tau*j/8
            band((0,0,.061),.615,.059,.011,steel if j%2 else gilt,4,a+.028,a+.728)
            with local((0,0,.0),a):
                cyl((0,.584,.068),.012,.013,ink,7)
                block(0,.47,.074,.023,.052,.006,cream)
        for i in (-1,1):
            for j in range(2):
                beam((i*.225,(-.244+.185*j)*up,.08),(0,(-.076+.185*j)*up,.08),.067,honey,.017)

def railing(length,depth,height,c,trim,led,low):
    w=length*.5
    with local((0,0,height-.051)):
        box((0,0,0),(length,depth,.102),rubber2,.043,.018)
        block(0,0,.048,length-.075,depth*.73,.024,c)
    block(0,0,.083,length,depth,.166,ink)
    block(0,0,.142,length+.004,depth+.005,.026,brass)
    nb=max(2,int(length/.715)+1)
    for i in range(nb):
        x=(i/(nb-1)-.5)*(length-.083)
        box((x,0,height*.481),(.071,depth*.88,height*.893),steel,.009,.009)
        for k in (-1,1):
            face_disc(x,depth*k*.44,.214,.018,.012,gilt,7)
    if low:
        box((0,0,.498),(length-.113,depth-.024,height-.255),trim,.041,.016)
        for k in (-1,1):
            y=(depth/2-.022)*k
            box((0,y,.503),(length-.165,.053,height-.316),c,.014,.024)
            for i in (0,1):block(0,y+.031*k,.567+i*.054,length-.186,.013,.028,cream)
        block(0,0,.247,length-.117,depth,.027,led)
    else:
        for i in range(3):block(0,0,.292+i*.203,length-.063,.038,.045,iron if i!=2 else gilt)
        # Garde-corps arrière ajouré, avec supports diagonaux.
        for j in range(nb-1):
            x0=(j/(nb-1)-.5)*(length-.083)
            x1=((j+1)/(nb-1)-.5)*(length-.083)
            for k in (-1,1):
                beam((x0,0,.523-.326*k),(x1,0,.523+.326*k),.023,steel)

def booth(b,idx):
    # La seconde loge est obtenue par un demi-tour, pas par une symétrie des normales.
    c,trim,led=teams[idx]
    def rect(o):
        x0,z0=o['min']; x1,z1=o['max']
        if idx: x0,x1,z0,z1=-x1,-x0,-z1,-z0
        return (x0+x1)/2,-(z0+z1)/2,x1-x0,z1-z0
    x,y,w,d=rect(b)
    roof=b['height']; sx,sy=((-1 if idx else 1)*b['stop'][0],(1 if idx else -1)*b['stop'][1])
    blocks={item['kind']:item for item in data['blocks'] if item['id'].endswith(b['id'][-1])}
    bx,by,bw,bd=rect(blocks['tribune'])
    with local((0,0,0),pi if idx else 0):
        box((bx,by,1.14),(bw-.108,bd-.104,2.28),iron,.115,.033)
        for k in (-1,1):
            with local((bx,by+k*(bd*.5-.133),0),pi if k<0 else 0):
                body_panel(bw-.108,c,trim,led)
            with local((bx+k*(bw*.5-.135),by,0),-.5*pi*k):
                body_panel(bd-.179,c,trim,led,True)
        # Casquette et platelage en planches. Rainures réelles, liserés en laiton et
        # poignées de signalisation intégrés à la bordure du poste.
        box((x,y,roof-.099),(w,d,.124),iron,.062,.025)
        box((x,y,roof-.04),(w-.018,d-.018,.032),brass,.05,.011)
        for j in range(16):
            p=y+(j-7.5)*(d-.104)/16
            block(x,p,roof-.014,w-.094,(d-.104)/16-.005,.028,
                  ('5f493e','765449','5a4841','714e42','674737')[j%5])
            if j in (0,15):block(x,p,roof+.003,w-.141,.049,.008,cream)
        for k in (-1,1):
            block(x+k*(w*.5-.089),y,roof+.005,.054,d-.16,.015,gilt)
            block(x+k*(w*.5-.158),y,roof+.005,.015,d-.16,.014,cream)
            block(x,y+k*(d*.5-.025),roof-.117,w-.142,.081,.099,trim)
            block(x,y+k*(d*.5+.011),roof-.111,w-.21,.009,.024,gilt)
            for n in range(13):
                face_disc(x+(n-6)*.298,y+k*(d*.5+.022),roof-.105,.014,.018,cream,6)
        for kind in ('bastingage','retour','rambarde'):
            rail=blocks[kind]
            a,b0,l,t=rect(rail)
            with local((a,b0,roof),0 if l>t else pi*.5):
                railing(max(l,t),min(l,t),rail['height']-rail['bottom'],c,trim,led,kind!='rambarde')
        # Deux points homologues au sol, sans déplacement artificiel horizontal.
        portal(sx,sy,0,1)
        portal(sx,sy,roof,-1)
        # Caissons d'appel lisibles depuis le milieu et la ligne de départ.
        sign(sx,y+d*.5-.041,2.213,1.411,c,honey)
        with local((x-w*.5+.031,y,0),pi*.5):sign(0,0,2.215,1.44,c,honey)
        with local((sx,y-d*.5+.101,roof)):
            sign(0,0,.523,1.395,c,honey)
        for j in (-1,1):
            # Tableau lumineux sous la voûte, aucune colonne dans les voies.
            block(sx+j*.436,sy,2.275,.12,1.673,.034,ink)
            block(sx+j*.436,sy,2.252,.087,1.529,.01,white)
            block(sx+j*.697,sy,.015,.029,1.66,.018,cream)
        block(x-w*.5+.035,sy,2.282,.056,1.96,.032,honey)

def furnish():
    for idx,b in enumerate(data['balconies']):booth(b,idx)

def run():
    g.station(export=False)
    backdrop=h.BVHTree.FromPolygons(h.verts,h.faces)
    ordinary=[b for b in data['blocks'] if b['kind'] in ('banc','borne')]
    g.pitch({**data,'blocks':ordinary},furnish,'tribune')
    base=[b for b in data['blocks'] if b.get('bottom',0)==0]
    g.bake(backdrop,{**data,'blocks':base},'lumiere-tribune.png')

if __name__=='__main__':run()
