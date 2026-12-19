# Génère les planches SVG du concept VR EVA (plan, coupe, remappage, défense)
import os; os.chdir(os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','..','design','gdd','img','eva-vr'))
S=56  # px par mètre
INK="#15141a"; PAP="#f3ecdd"; OR="#f2612d"; BL="#2e86de"; LI="#d2f53c"; MUT="#b5afa3"
FONT="font-family:'Barlow','Arial Narrow',Arial,sans-serif"
def T(x,y,s,size=14,w=700,fill=INK,anchor="start",extra=""):
    return f'<text x="{x}" y="{y}" font-size="{size}" font-weight="{w}" fill="{fill}" text-anchor="{anchor}" style="{FONT}" {extra}>{s}</text>'
def head(w,h,title,sub):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">'
            f'<rect width="{w}" height="{h}" fill="{PAP}"/>'
            f'<rect x="0" y="0" width="{w}" height="64" fill="{INK}"/>'
            + T(28,42,title,26,800,PAP) + T(w-28,40,sub,14,600,LI,"end"))
# ---------- PLAN ----------
W,H=15,8; ox,oy=80,120
def X(x): return ox+(x+W/2)*S
def Z(z): return oy+(z+H/2)*S
def rect(x0,z0,x1,z1,fill,stroke=INK,sw=2,extra=""):
    return f'<rect x="{X(x0)}" y="{Z(z0)}" width="{(x1-x0)*S}" height="{(z1-z0)*S}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}" {extra}/>'
p=head(1040,840,"PLAN — « Les Pans de Bois » (carte = 1 quart du terrain EVA)","vue de dessus · 1 case = 1 m")
p+=f'<defs><pattern id="hatch" width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><rect width="8" height="8" fill="#8a5a3c"/><line x1="0" y1="0" x2="0" y2="8" stroke="#6b432b" stroke-width="3"/></pattern>'
p+=f'<pattern id="dots" width="10" height="10" patternUnits="userSpaceOnUse"><rect width="10" height="10" fill="#e6dcc7"/><circle cx="5" cy="5" r="1.4" fill="#cdbf9f"/></pattern></defs>'
p+=rect(-7.5,-4,7.5,4,"url(#dots)",INK,3)
for i in range(1,15): p+=f'<line x1="{X(-7.5+i)}" y1="{Z(-4)}" x2="{X(-7.5+i)}" y2="{Z(4)}" stroke="#cdbf9f" stroke-width="1"/>'
for j in range(1,8): p+=f'<line x1="{X(-7.5)}" y1="{Z(-4+j)}" x2="{X(7.5)}" y2="{Z(-4+j)}" stroke="#cdbf9f" stroke-width="1"/>'
p+=rect(-7,-3.5,7,3.5,"none","#e8333a",S*1.0,'opacity="0.10"')+rect(-6.5,-3,6.5,3,"none","#e8333a",2,'stroke-dasharray="3 5" opacity="0.7"')+rect(-7,-3.5,7,3.5,"none",INK,1.5,'stroke-dasharray="6 6"')
# zones d'apparition
p+=rect(-7,-3.5,-5.6,3.5,OR,"none",0,'opacity="0.22"')+rect(5.6,-3.5,7,3.5,BL,"none",0,'opacity="0.22"')
# pans de bois hauts (2,2 m)
for (a,b,c,d) in [(-5.4,-1.1,-5.05,1.1),(5.05,-1.1,5.4,1.1),(-1.6,-0.2,-1.25,1.6),(1.25,-1.6,1.6,0.2)]:
    p+=rect(a,b,c,d,"url(#hatch)",INK,2)
# étals bas (1 m)
for (a,b,c,d) in [(-3.4,0.9,-2.0,1.4),(2.0,-1.4,3.4,-0.9),(0.0,2.4,1.6,2.8),(-1.6,-2.8,0.0,-2.4)]:
    p+=rect(a,b,c,d,"#f6c26b",INK,2)
# terrasses (1,2 m) + tuyaux
p+=rect(0.6,-3.0,3.4,-1.6,"#c98b5a",INK,2)+rect(-3.4,1.6,-0.6,3.0,"#c98b5a",INK,2)
for (x,z) in [(0.9,-1.9),(-0.9,1.9)]:
    p+=f'<circle cx="{X(x)}" cy="{Z(z)}" r="15" fill="{PAP}" stroke="{INK}" stroke-width="4"/><circle cx="{X(x)}" cy="{Z(z)}" r="6" fill="{INK}"/>'
for (x,z) in [(3.1,-2.3),(-3.1,2.3)]:
    p+=f'<rect x="{X(x)-9}" y="{Z(z)-9}" width="18" height="18" rx="4" fill="{INK}" stroke="{LI}" stroke-width="3"/>'
p+=f'<path d="M {X(3.1)} {Z(-2.3)} C {X(5)} {Z(0)} {X(-5)} {Z(0)} {X(-3.1)} {Z(2.3)}" fill="none" stroke="{LI}" stroke-width="2" stroke-dasharray="2 6" opacity="0.9"/>'
# tours (2,4 m) + monte-charges
p+=rect(-4.6,-2.9,-2.4,-0.7,INK,INK,2)+rect(2.4,0.7,4.6,2.9,INK,INK,2)
p+=rect(-4.6,-0.7,-3.4,0.5,LI,INK,2)+rect(3.4,-0.5,4.6,0.7,LI,INK,2)
# passerelle à 2,4 m
import math
x1,z1,x2,z2=-2.4,-0.7,2.4,0.7
L=math.hypot(x2-x1,z2-z1); nx,nz=-(z2-z1)/L*0.5,(x2-x1)/L*0.5
pts=[(x1+nx,z1+nz),(x2+nx,z2+nz),(x2-nx,z2-nz),(x1-nx,z1-nz)]
p+='<polygon points="'+" ".join(f"{X(a)},{Z(b)}" for a,b in pts)+f'" fill="{INK}" opacity="0.55" stroke="{INK}" stroke-width="2" stroke-dasharray="10 5"/>'
# plots de balle
def plot(x,z,lbl,col="#5fe0c8"):
    s=f'<polygon points="'+" ".join(f"{X(x)+22*math.cos(math.pi/3*k)},{Z(z)+22*math.sin(math.pi/3*k)}" for k in range(6))+f'" fill="{PAP}" stroke="{INK}" stroke-width="2.5"/>'
    s+=f'<circle cx="{X(x)}" cy="{Z(z)}" r="9" fill="#ffffff" stroke="{INK}" stroke-width="2.5"/>'
    return s+T(X(x),Z(z)+40,lbl,12,800,INK,"middle")
p+=f'<circle cx="{X(0)}" cy="{Z(0)}" r="20" fill="{INK}" stroke="{LI}" stroke-width="4"/>'+T(X(0),Z(0)+42,"LANCEUR CENTRAL",12,800,INK,"middle")+plot(-4.2,2.5,"PLOT ORANGE")+plot(4.2,-2.5,"PLOT BLEU")
# caisses surprise sur les tours
for (x,z) in [(-3.5,-1.8),(3.5,1.8)]:
    p+=f'<rect x="{X(x)-14}" y="{Z(z)-14}" width="28" height="28" fill="{LI}" stroke="{PAP}" stroke-width="3" transform="rotate(45 {X(x)} {Z(z)})"/>'+T(X(x),Z(z)+6,"?",18,900,INK,"middle")
# joueurs au départ
for (x,z,c,n) in [(-5.9,-2.2,OR,"A1"),(-5.9,2.2,OR,"A2"),(5.9,2.2,BL,"B1"),(5.9,-2.2,BL,"B2")]:
    p+=f'<circle cx="{X(x)}" cy="{Z(z)}" r="15" fill="{c}" stroke="{INK}" stroke-width="3"/>'+T(X(x),Z(z)+5,n,12,800,PAP,"middle")
    if n.endswith("1"): p+=f'<circle cx="{X(x)+16}" cy="{Z(z)-14}" r="8" fill="#fff" stroke="{INK}" stroke-width="2.5"/>'
# cotes
p+=f'<line x1="{X(-7.5)}" y1="{Z(4)+22}" x2="{X(7.5)}" y2="{Z(4)+22}" stroke="{INK}" stroke-width="2"/>'+T(X(0),Z(4)+40,"15 m (largeur d'un quart, à mesurer à Troyes)",13,700,INK,"middle")
p+=f'<line x1="{X(-7.5)-22}" y1="{Z(-4)}" x2="{X(-7.5)-22}" y2="{Z(4)}" stroke="{INK}" stroke-width="2"/>'+T(X(-7.5)-30,Z(0),"8 m",13,700,INK,"middle",f'transform="rotate(-90 {X(-7.5)-30} {Z(0)})"')
# légende
lx,ly=80,630
items=[("rect",OR,"Départ équipe orange"),("rect",BL,"Départ équipe bleue"),("hatch","url(#hatch)","Pan de bois, 2,2 m (cache debout)"),("rect","#f6c26b","Étal, 1,2 m (cache accroupi)"),
       ("rect",INK,"Tour, 2,4 m (cache + perchoir)"),("rect",LI,"Monte-charge (s'accroupir 0,8 s)"),("pass",INK,"Passerelle à 2,4 m (au-dessus du centre)"),("hex","","Plot d'équipe (balle réservée 2 s)"),("box",LI,"Caisse surprise (objet)"),("dash","","Limite jouable (alerte forte)"),("alert","","Alerte douce (1 m du bord réel)"),("rect","#c98b5a","Terrasse, 1,2 m (niveau 1)"),("tube","","Tuyau à joueur (monte d'un niveau)"),("bpipe","","Bouche à balle (reliées)"),("canon","","Lanceur central (balle 3, spéciale)")]
for k,(kind,c,lbl) in enumerate(items):
    cx=lx+(k%3)*310; cy=ly+(k//3)*30
    if kind=="hex": p+=f'<circle cx="{cx+11}" cy="{cy}" r="10" fill="{PAP}" stroke="{INK}" stroke-width="2.5"/>'
    elif kind=="box": p+=f'<rect x="{cx+3}" y="{cy-8}" width="16" height="16" fill="{LI}" stroke="{INK}" stroke-width="2" transform="rotate(45 {cx+11} {cy})"/>'
    elif kind=="tube": p+=f'<circle cx="{cx+11}" cy="{cy}" r="10" fill="{PAP}" stroke="{INK}" stroke-width="3"/><circle cx="{cx+11}" cy="{cy}" r="4" fill="{INK}"/>'
    elif kind=="bpipe": p+=f'<rect x="{cx+3}" y="{cy-8}" width="16" height="16" rx="3" fill="{INK}" stroke="{LI}" stroke-width="3"/>'
    elif kind=="canon": p+=f'<circle cx="{cx+11}" cy="{cy}" r="10" fill="{INK}" stroke="{LI}" stroke-width="3"/>'
    elif kind=="alert": p+=f'<rect x="{cx}" y="{cy-9}" width="22" height="18" fill="#e8333a" opacity="0.25" stroke="{INK}"/>'
    elif kind=="dash": p+=f'<line x1="{cx}" y1="{cy}" x2="{cx+22}" y2="{cy}" stroke="{INK}" stroke-width="2" stroke-dasharray="5 4"/>'
    elif kind=="pass": p+=f'<rect x="{cx}" y="{cy-6}" width="22" height="12" fill="{INK}" opacity="0.55" stroke="{INK}" stroke-dasharray="5 3"/>'
    else: p+=f'<rect x="{cx}" y="{cy-9}" width="22" height="18" fill="{c}" stroke="{INK}" stroke-width="2" {"opacity=\'0.5\'" if c in (OR,BL) else ""}/>'
    p+=T(cx+30,cy+5,lbl,13,700)
p+=T(80,108,"Symétrie : rotation de 180° autour du centre. Les 4 joueurs sont TOUS sur cette carte, chacun dans son propre quart réel.",14,600,INK)
p+=T(80,822,"Coup d'envoi : une balle dans la main de A1 et B1 (rond blanc), pas de ruée · balle 3 lancée à 15 s · spéciale à 1:00 · caisses sur les tours.",14,600,INK)
open("plan.svg","w").write(p+"</svg>")
# ---------- COUPE ----------
c=head(1040,470,"COUPE — la verticalité sur un sol réel tout plat","vue de côté le long de la passerelle")
gx,gy,sc=70,380,52
def CX(x): return gx+(x+9)*sc
def CY(h): return gy-h*sc
c+=f'<line x1="{CX(-9)}" y1="{CY(0)}" x2="{CX(9)}" y2="{CY(0)}" stroke="{INK}" stroke-width="4"/>'
for h in [1,2,3]:
    c+=f'<line x1="{CX(-9)}" y1="{CY(h)}" x2="{CX(9)}" y2="{CY(h)}" stroke="#cdbf9f" stroke-dasharray="4 6"/>'+T(CX(-9)-8,CY(h)+5,f"{h} m",12,700,MUT,"end")
def crect(x0,x1,h0,h1,fill,extra=""):
    return f'<rect x="{CX(x0)}" y="{CY(h1)}" width="{(x1-x0)*sc}" height="{(h1-h0)*sc}" fill="{fill}" stroke="{INK}" stroke-width="2" {extra}/>'
c+=crect(-4.7,-2.5,0,2.4,INK)+crect(2.5,4.7,0,2.4,INK)   # tours
c+=crect(-2.5,2.5,2.3,2.4,INK,'opacity="0.55"')  # passerelle 5 m
c+=f'<line x1="{CX(-2.5)}" y1="{CY(3.3)}" x2="{CX(2.5)}" y2="{CY(3.3)}" stroke="{LI}" stroke-width="3" opacity="0.9"/>'+T(CX(-2.6),CY(3.3)+5,"garde-corps translucides",12,800,INK,"end")
c+=crect(-5.9,-4.7,0,0.15,LI)+T(CX(-5.3),CY(0)+22,"monte-charge",12,800,INK,"middle")
c+=crect(-2.2,-1.2,0,1.2,"#f6c26b")+crect(1.2,2.2,0,1.2,"#f6c26b")+crect(-7.0,-6.7,0,2.2,"url(#h2)")
c+='<defs><pattern id="h2" width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><rect width="8" height="8" fill="#8a5a3c"/><line x1="0" y1="0" x2="0" y2="8" stroke="#6b432b" stroke-width="3"/></pattern></defs>'
def person(x,base,col,crouch=False,lbl=""):
    h=1.15 if crouch else 1.75
    s=f'<line x1="{CX(x)}" y1="{CY(base)}" x2="{CX(x)}" y2="{CY(base+h-0.25)}" stroke="{col}" stroke-width="12" stroke-linecap="round"/>'
    s+=f'<circle cx="{CX(x)}" cy="{CY(base+h-0.12)}" r="11" fill="{col}" stroke="{INK}" stroke-width="2"/>'
    return s+(T(CX(x),CY(base+h)-14,lbl,12,800,INK,"middle") if lbl else "")
c+=person(-1.0,2.4,OR,lbl="perché : +1 palier au 1er tir")+person(2.45,0,BL,True)+T(CX(2.45),CY(0)+40,"accroupi derrière l'étal",12,800,INK,"middle")+person(-7.6,0,OR)+T(CX(-7.6),CY(0)+22,"debout derrière le pan",12,800,INK,"middle")
c+=person(3.8,2.4,BL)
# trajectoire en cloche
c+=f'<path d="M {CX(-0.8)} {CY(3.4)} Q {CX(0.8)} {CY(5.2)} {CX(2.4)} {CY(1.3)}" fill="none" stroke="{OR}" stroke-width="4" stroke-dasharray="10 6"/>'
c+=f'<circle cx="{CX(2.4)}" cy="{CY(1.3)}" r="8" fill="{PAP}" stroke="{OR}" stroke-width="3"/>'
c+=T(CX(1.0),CY(4.0)-6,"cloche par-dessus l'étal",13,800,OR,"middle")
c+=T(70,98,"Sol réel plat. Monter = se mettre sur le monte-charge et s'accroupir 0,8 s : elle monte en 1,5 s (vitesse constante, vignette).",14,600,INK)
c+=T(70,120,"En haut on marche sur la tour et la passerelle. Redescendre : monte-charge, ou fondu au noir 0,3 + 0,3 s (8 s maxi en haut).",14,600,INK)
c+=T(70,448,"Hauteurs : étal 1,2 m · pan de bois 2,2 m · tour et passerelle 2,4 m · un seul joueur sur chaque tour.",14,700,INK)
open("coupe.svg","w").write(c+"</svg>")
# ---------- REMAP ----------
r=head(1040,520,"4 QUARTS RÉELS → 1 SEULE CARTE","chaque casque dans son quart, le jeu les superpose")
qx,qy,qs=50,120,13.5
def q(i,j):
    x=qx+i*(15+1.5)*qs; y=qy+j*(8+1.5)*qs
    return x,y
r+=T(qx,108,"Salle réelle (2 × 2 quarts de 15 × 8 m, bandes neutres)",14,800)
pl=[(0,0,OR,"A1",(1.5,2.2)),(1,0,BL,"B1",(13.5,5.8)),(0,1,OR,"A2",(1.5,5.8)),(1,1,BL,"B2",(13.5,2.2))]
for (i,j,col,n,(px,pz)) in pl:
    x,y=q(i,j)
    r+=f'<rect x="{x}" y="{y}" width="{15*qs}" height="{8*qs}" fill="#e6dcc7" stroke="{INK}" stroke-width="2.5"/>'
    r+=T(x+8,y+18,f"quart {1+i+2*j}",12,800,MUT)
    r+=f'<circle cx="{x+px*qs}" cy="{y+pz*qs}" r="11" fill="{col}" stroke="{INK}" stroke-width="2"/>'+T(x+px*qs,y+pz*qs+4,n,10,800,PAP,"middle")
r+=f'<path d="M 520 250 L 590 250" stroke="{INK}" stroke-width="6" marker-end="url(#ar)"/><defs><marker id="ar" markerWidth="10" markerHeight="10" refX="5" refY="5" orient="auto"><path d="M0,0 L10,5 L0,10 z" fill="{INK}"/></marker></defs>'
mx,my,ms=620,140,26
r+=T(mx,108,"Dans le jeu : les 4 joueurs sur la même carte",14,800)
r+=f'<rect x="{mx}" y="{my}" width="{15*ms}" height="{8*ms}" fill="#e6dcc7" stroke="{INK}" stroke-width="3"/>'
for (i,j,col,n,(px,pz)) in pl:
    r+=f'<circle cx="{mx+px*ms}" cy="{my+pz*ms}" r="15" fill="{col}" stroke="{INK}" stroke-width="2.5"/>'+T(mx+px*ms,my+pz*ms+5,n,12,800,PAP,"middle")
r+=f'<path d="M {mx+5*ms} {my+3*ms} Q {mx+7.5*ms} {my+1.2*ms} {mx+10*ms} {my+5*ms}" stroke="{OR}" stroke-width="3" fill="none" stroke-dasharray="7 5"/>'
r+=f'<circle cx="{mx+7.5*ms}" cy="{my+4*ms}" r="9" fill="#fff" stroke="{INK}" stroke-width="2.5"/>'
r+=T(mx+7.5*ms,my+4*ms+28,"balle",11,800,INK,"middle")
r+=T(50,400,"position dans le jeu = position du casque dans SON quart (même repère pour les 4 quarts)",15,800,INK)
r+=T(50,424,"p_jeu = p_salle − coin du quart + coin de la carte   →   les joueurs se croisent dans le jeu, jamais dans la salle.",15,600,INK)
r+=T(50,456,"Avatars : on se traverse (fantômes), translucides à moins de 0,6 m. Murs virtuels : traversables, mais « hors jeu » à l'intérieur.",14,600,INK)
r+=T(50,480,"Recalage du repère de chaque casque sur le coin de son quart (déjà dans le jeu : 2 gâchettes 2 s, entre les manches).",14,600,INK)
open("remap.svg","w").write(r+"</svg>")
# ---------- DEFENSE ----------
d=head(1040,500,"DÉFENSE — une parade à recharge","plus la balle est forte, plus il faut de touches")
cards=[("1 MAIN","palier 0-1 · seule à donner la parfaite","grip au bon moment","fenêtre 0,45 s · parfaite 0,20 s",1,0),
       ("2 MAINS","balle chargée (palier 2+), balle géante","2 grips, mains à moins de 40 cm","fenêtre 0,45 s · parfaite 0,20 s",2,0),
       ("2 MAINS + 2 GÂCHETTES","balle bombe","2 grips (0,45 s), puis 2 gâchettes 0,5 s","= désamorcée, repart avec 3 s",2,2)]
for k,(t,b,how,win,hands,trig) in enumerate(cards):
    x=40+k*330; y=96
    d+=f'<rect x="{x+6}" y="{y+6}" width="300" height="250" fill="{INK}"/><rect x="{x}" y="{y}" width="300" height="250" fill="#fffaf0" stroke="{INK}" stroke-width="3"/>'
    d+=T(x+18,y+38,t,24 if len(t)<12 else 19,900,INK)+T(x+18,y+64,b,14,700,OR)
    for h in range(hands):
        hx=x+110+h*80 if hands==2 else x+150
        d+=f'<rect x="{hx-26}" y="{y+90}" width="52" height="74" rx="22" fill="{MUT}" stroke="{INK}" stroke-width="2.5"/>'
        d+=f'<rect x="{hx-14}" y="{y+120}" width="28" height="18" rx="5" fill="{LI}" stroke="{INK}" stroke-width="2"/>'+T(hx,y+134,"G",12,900,INK,"middle")
        if trig: d+=f'<rect x="{hx-12}" y="{y+96}" width="24" height="16" rx="5" fill="{OR}" stroke="{INK}" stroke-width="2"/>'+T(hx,y+109,"T",11,900,PAP,"middle")
    d+=T(x+18,y+200,how,15,800,INK)+T(x+18,y+226,win,13,600,INK)
d+=f'<rect x="40" y="380" width="960" height="92" fill="{INK}"/>'
d+=T(60,410,"ATTRAPE RÉUSSIE → le lanceur est étourdi 1,2 s (parfaite : 1,7 s) : mains grises, étoiles, ni attrape ni parade.",14,700,PAP)
d+=T(60,434,"CONTRE : pendant 1,5 s, ton renvoi est verrouillé sur lui et part 20 % plus vite (19 m/s). Bandeau « CONTRE ! » dans le monde, son de foule.",14,700,LI)
d+=T(60,458,"Trop tôt → DÉSARMÉ 0,6 s après la fenêtre : plus d'attrape, la balle touche. Balle en main = pas d'attrape. Paume ou bouclier = déviée.",14,700,PAP)
open("defense.svg","w").write(d+"</svg>")
# ---------- LANCER ----------
l=head(1040,430,"LANCER — armer, verrouiller, charger, lâcher","comme Knockout City, avec le bras")
steps=[("1  ARMER","le bras part en arrière","main derrière les épaules"),("2  VERROUILLER","on regarde l'adversaire","cône de 20°, en vue, moins de 15 m"),("3  CHARGER","on garde le bras armé","+1 palier / 0,5 s, palier 2 en 1 s"),("4  LÂCHER","le geste part vers lui","guidée, puis libre 0,3 s")]
for k,(t,a,b) in enumerate(steps):
    x=40+k*245; y=100
    l+=f'<rect x="{x+5}" y="{y+5}" width="225" height="200" fill="{INK}"/><rect x="{x}" y="{y}" width="225" height="200" fill="#fffaf0" stroke="{INK}" stroke-width="3"/>'
    l+=T(x+14,y+34,t,19,900,INK)+T(x+14,y+160,a,14,800,OR)+T(x+14,y+184,b,12,700,INK)
    cx,cy=x+112,y+95
    if k==0:
        l+=f'<circle cx="{cx-30}" cy="{cy-30}" r="14" fill="{MUT}" stroke="{INK}" stroke-width="2"/><line x1="{cx-30}" y1="{cy-16}" x2="{cx-30}" y2="{cy+40}" stroke="{MUT}" stroke-width="12" stroke-linecap="round"/><line x1="{cx-30}" y1="{cy-5}" x2="{cx-70}" y2="{cy-25}" stroke="{MUT}" stroke-width="9" stroke-linecap="round"/><circle cx="{cx-74}" cy="{cy-28}" r="10" fill="#fff" stroke="{INK}" stroke-width="2.5"/>'
        l+=f'<path d="M {cx-60} {cy+10} q 25 30 60 0" fill="none" stroke="{OR}" stroke-width="3" marker-end="url(#ar2)"/><defs><marker id="ar2" markerWidth="8" markerHeight="8" refX="4" refY="4" orient="auto"><path d="M0,0 L8,4 L0,8 z" fill="{OR}"/></marker></defs>'
    if k==1:
        l+=f'<path d="M {cx-80} {cy} L {cx+50} {cy-35} L {cx+50} {cy+35} Z" fill="{LI}" opacity="0.35"/><circle cx="{cx-80}" cy="{cy}" r="10" fill="{MUT}" stroke="{INK}" stroke-width="2"/>'
        l+=f'<circle cx="{cx+40}" cy="{cy}" r="13" fill="{BL}" stroke="{INK}" stroke-width="2"/><circle cx="{cx+40}" cy="{cy}" r="22" fill="none" stroke="{OR}" stroke-width="3"/>'
    if k==2:
        for i,c in enumerate(["#ffffff",OR,LI]):
            l+=f'<circle cx="{cx-55+i*55}" cy="{cy}" r="{12+i*5}" fill="{c}" stroke="{INK}" stroke-width="2.5"/>'+T(cx-55+i*55,cy+42,f"palier {i}",11,800,INK,"middle")
    if k==3:
        l+=f'<path d="M {cx-80} {cy+20} Q {cx-10} {cy-40} {cx+45} {cy}" fill="none" stroke="{OR}" stroke-width="4" stroke-dasharray="8 5"/><circle cx="{cx+50}" cy="{cy+2}" r="13" fill="{BL}" stroke="{INK}" stroke-width="2"/>'
l+=T(40,350,"Un décor entre la main et la cible coupe le verrou (cercle gris « bloqué ») ; en vol, la balle ne contourne rien : se cacher marche.",14,700,INK)
l+=T(40,376,"Plus le palier est haut, plus la balle part vite (13 → 17 m/s) ; au-delà du palier 1, il faut 2 mains pour l'attraper.",14,700,INK)
l+=T(40,402,"Regarder un coéquipier en armant = passe guidée (+1 palier, plafond 1). Armer sans lâcher = feinte.",14,700,INK)
open("lancer.svg","w").write(l+"</svg>")
# ---------- FRISE DU CONTRE ----------
f=head(1040,400,"FRISE D'UN CONTRE À 8 m","temps en secondes depuis l'attrape")
fx,fy,fs=80,250,480
def FX(t): return fx+t*fs
for t in [0,0.5,1.0,1.5]:
    f+=f'<line x1="{FX(t)}" y1="{fy-120}" x2="{FX(t)}" y2="{fy+40}" stroke="#cdbf9f" stroke-dasharray="4 5"/>'+T(FX(t),fy+62,f"{t:.1f} s".replace(".",","),13,800,INK,"middle")
def bar(t0,t1,y,col,lbl,tc=INK):
    return f'<rect x="{FX(t0)}" y="{y}" width="{(t1-t0)*fs}" height="30" fill="{col}" stroke="{INK}" stroke-width="2"/>'+T(FX(t0)+8,y+21,lbl,13,800,tc)
f+=T(fx-10,fy-92+20,"lanceur",13,800,INK,"end")+bar(0,1.2,fy-92,MUT,"étourdi (attrape normale) 1,2 s")
f+=bar(0,1.7,fy-56,"#8f8a80","étourdi (attrape parfaite) 1,7 s",PAP)
f+=T(fx-10,fy+0+20,"attrapeur",13,800,INK,"end")+bar(0,0.5,fy,LI,"armer + lâcher ≈ 0,5 s")+bar(0.5,0.92,fy,OR,"vol 8 m ≈ 0,42 s",PAP)
f+=f'<circle cx="{FX(0.92)}" cy="{fy+15}" r="12" fill="#fff" stroke="{INK}" stroke-width="3"/>'
f+=T(80,fy-130,"impact à 0,92 s : normale = 0,3 s de marge · parfaite = 0,8 s de marge → « CONTRE ! »",14,800,INK)
f+=T(80,360,"Fenêtre de contre 1,5 s : renvoi verrouillé sur le lanceur, 20 % plus vite, jusqu'à 19 m/s.",15,700,INK)
open("contre.svg","w").write(f+"</svg>")
