"""Minuit Express. Couche à exécuter dans le contexte de minuit.py après
l'appel à city() et avant convoys={}. Aucune modification du plan de jeu.
Dimensions en mètres. Les supports de la station sont construits en xy.
"""

def habiter_quai():
    r=random.Random(3107)
    rouille=paint('Oxydation','85442f',.03,.08,.92)
    ocre=paint('Laque usée','d1a459',.09,.04,.75)
    fonte=paint('Fonte','303241',.04,.47,.54)
    galvanise=paint('Acier grisé','839095',.07,.54,.41)
    enduit=paint('Béton de quai','757485',.08,.04,.94)
    bois=paint('Frêne huilé','af6541',.12,.01,.76)
    papier=paint('Papier journal','d8cfb3',.13,0,.91)
    def vis(x,y,z,a,col=galvanise):
        face(col,*[(x+a*cos(tau*i/6),y+a*sin(tau*i/6),z) for i in range(6)])
        face(fonte,(x-a*.6,y-.09*a,z+.001),(x+a*.6,y-.09*a,z+.001),
             (x+a*.6,y+.09*a,z+.001),(x-a*.6,y+.09*a,z+.001))

    # Néoprène, cadres d'accès rainurés, fentes et verrous quart de tour.
    def regard(x,y,yaw,grille=False):
        with local((x,y,0),yaw):
            a=.962 if grille else .78
            b=.31 if grille else .56
            patch(0,0,.003,a,b,rubber)
            patch(0,0,.005,a-.022,b-.022,galvanise if grille else trim)
            patch(0,0,.007,a-.04,b-.04,fonte)
            if grille:
                patch(0,0,.009,a-.117,b-.089,rubber)
                for k in range(-10,11):
                    patch(k*.039,0,.010,.018,b-.075,steel)
                    patch(k*.039-.008,0,.011,.003,b-.081,galvanise)
                patch(0,0,.012,a-.109,.012,fonte)
            else:
                patch(0,0,.009,a-.076,b-.076,dim)
                for i in range(4):
                    for j in range(7):
                        with local((-.252+.082*j,-.133+i*.089,.011),(.72 if (i+j)%2 else -.72)):
                            patch(0,.003,0,.056,.013,fonte)
                            patch(0,0,.001,.052,.007,slate)
                for s in (-1,1):
                    patch(s*.313,0,.011,.048,.128,asph)
                    patch(s*.313,0,.012,.014,.089,galvanise)
            for sx in (-1,1):
                for sy in (-1,1):
                    vis(sx*(a*.5-.043),sy*(b*.5-.041),.014,.016)

    # La peinture a disparu par plaques au contact du passage. Les bosses
    # podotactiles sont des têtes facetées en relief posées sur des bandes.
    def rive():
        for j in range(12):
            x=-6.93+j*.481
            patch(x,3.575,.004,.473,.204,fonte)
            patch(x,3.575,.006,.465,.194,enduit if j not in (2,9) else slate)
            for k in range(5):
                for s in (-1,1):
                    u=x-.183+k*.091+s*.012
                    v=3.575+s*.043
                    z=.013
                    put(galvanise,
                        [(u-.023,v,.006),(u,v-.023,.006),(u+.023,v,.006),(u,v+.023,.006),(u,v,z)],
                        [(0,1,4),(1,2,4),(2,3,4),(3,0,4)])
            # Ligne flanquée d'un liseré sombre, griffée en bordure de quai.
            patch(x,3.403,.004,.479,.092,fonte)
            patch(x,3.403,.006,.477,.074,ocre if j not in (1,8) else yellow)
            for i in range(4):
                u=x+r.uniform(-.17,.17)
                v=3.403+r.choice([-.036,.036])
                tint=r.choice([fonte,enduit,dim])
                face(tint,(u-.046,v,.008),(u+.047,v,.008),
                     (u+.005,3.403+r.uniform(-.025,.025),.008))
        for x,y in [(-5.84,2.88),(-1.9,3.01),(-6.34,-3.39)]:
            if x==-5.84: continue  # Le téléporteur occupe ce tronçon.
            regard(x,y,0,True)
        regard(-2.16,-1.305,.005)
        regard(-5.17,-2.36,pi/2)
    for yaw in (0,pi):
        with local(yaw=yaw): rive()

    # Corrosion localisée. Les bavures commencent sur des axes de fixation,
    # les éclats de peinture se concentrent en bas des arêtes exposées.
    def pied(x,y,w,d):
        with local((x,y,0)):
            for j in range(4):
                with local(yaw=j*pi*.5):
                    a,b=(w*.5,d*.5) if j%2==0 else (d*.5,w*.5)
                    sill=-b-.0145
                    panel(0,sill,.29,a*2-.113,.052,fonte)
                    panel(0,sill-.003,.318,a*2-.113,.008,galvanise)
                    for s in (-1,1):
                        u=s*(a-.107)
                        z=r.uniform(.65,.94)
                        # Coulure amincie et deux éclats autour du rivet.
                        h=z-r.uniform(.33,.63)
                        face(rouille,(u-.018,sill,z),(u-.006,sill,h+.074),
                             (u+.003,sill,h),(u+.01,sill,z-.08),(u+.023,sill,z+.01))
                        for v in (u+.021,u-.025):
                            face(rouille,(v-.006,sill-.001,z),(v,sill-.001,z-r.uniform(.05,.2)),
                                 (v+.008,sill-.001,z+.003))
                        with local((u,sill-.002,z),pitch=pi/2):
                            face(fonte,*[(.029*cos(k*tau/8),.029*sin(k*tau/8),0) for k in range(8)])
                            vis(0,0,.003,.018)
                        for n in range(3):
                            x0=s*(a-.068-r.uniform(.0,.038))
                            z0=r.uniform(.34,.61)
                            face(r.choice([galvanise,fonte,rouille]),
                                 (x0-.006,sill,z0),(x0+.01,sill,z0+.014),
                                 (x0+.01,sill,z0+r.uniform(.02,.105)))
                        # Laitance et fissure de la dalle au droit des flasques.
                        u=s*(a-.072)
                        v=-b-.078
                        face(fonte,(u-.05,v,.004),(u-.028,v-.042,.004),
                             (u+.026,v-.062,.004),(u+.033,v,.004))
                        with local((s*.106,v,.15),pitch=pi/2):
                            vis(0,0,.003,.028)
                    # Platine acier maintenue sur le haut de la colonne.
                    panel(0,-b-.002,2.646,a*2-.163,.058,fonte)
                    for s in (-1,1):
                        with local((s*.115,-b-.005,2.647),pitch=pi/2):
                            vis(0,0,0,.015)
    for s in (-1,1):
        for x0 in (-4.56,-1.31): pied(x0*s,-3.386*s,.54,.56)
        pied(-.63*s,2.184*s,.509,.55)

    # Chemin de câbles en sous-face, rattrapage de pente à chaque extrémité.
    for j in range(4):
        x=-.205+.135*j
        c=[fonte,rubber,rouille,fonte][j]
        strip((x,-3.294,2.87),(x,3.294,2.87),.061,c)
        for s in (-1,1):
            strip((x,3.294*s,2.87),(x,3.6*s,2.987),.06,c)
    for j in range(-3,4):
        slab(0,j*1.028,2.822,.587,.041,.039,galvanise)
        for s in (-1,1):
            slab(s*.279,j*1.028,2.904,.029,.041,.153,steel)
    # Une boîte de dérivation décentrée et son collier à code couleur.
    slab(0,1.42,2.858,.544,.388,.202,fonte,.045)
    slab(0,1.42,2.75,.496,.358,.023,steel,.033)
    slab(.117,1.42,2.731,.107,.186,.018,ocre)
    for y in (-1.84,1.05):
        for i in range(4):
            slab(-.205+.135*i,y,2.87,.071,.071,.07,ocre if i<2 else galvanise)

    # Quai de maintenance au-delà du muret, hors zone jouable. Voie 12 :
    # le flanc de la rame arrive à y=5,17. Le quai s'arrête à y=5,03.
    slab(0,4.59,-.34,14.68,.862,.59,asph,.03)
    for i in range(-7,8):
        x=i*.966
        slab(x,4.619,-.033,.953,.809,.073,enduit if i%4 else slate)
        patch(x,4.922,.007,.94,.068,ocre)
        for s in (-1,1): vis(x+s*.36,4.861,.011,.018)
    # Banc du terminus. Lames à veines, pieds coudés, traverses et accoudoirs.
    with local((-2.54,4.60,.005)):
        for s in (-1,1):
            x=.847*s
            slab(x,0,.038,.215,.528,.068,fonte,.044)
            for v in (-.188,.188): vis(x,v,.074,.031)
            strip((x,0,.054),(x,.048,.377),.098,steel)
            strip((x,-.229,.395),(x,.242,.395),.067,fonte)
            strip((x,.181,.35),(x,.277,.898),.067,fonte)
            strip((x,-.17,.436),(x,-.17,.634),.033,galvanise)
            strip((x,-.17,.636),(x,.22,.636),.041,fonte)
            strip((x,-.116,.656),(x,.15,.656),.052,bois,.023)
        slab(0,0,.315,1.805,.092,.073,fonte)
        def latte(n):
            slab(0,0,0,2.281,.086,.051,bois if n!=3 else brass,.012,.006)
            for k in range(5):
                u=r.uniform(-.85,.85)
                v=r.uniform(-.034,.034)
                a=r.uniform(.024,.218)
                face(rouille if k%2 else ocre,(u-a,v,.026),(u+a,v+.001,.026),
                     (u+.042,v+r.uniform(.002,.005),.026))
            for s in (-1,1):
                vis(s*.842,0,.027,.014)
        for j in range(5):
            with local((0,-.196+.097*j,.453)): latte(j)
        for j in range(4):
            with local((0,.169+.018*j,.565+.097*j),pitch=pi*.446): latte(j)
        # Journal oublié, pages entrouvertes, manchette et colonnes imprimées.
        with local((-.42,-.017,.486),yaw=-.22):
            slab(0,0,.007,.428,.30,.012,plaster)
            for s in (-1,1):
                with local((s*.103,0,.023),roll=s*.078):
                    slab(0,0,.0,.204,.295,.009,papier)
                    patch(0,.105,.006,.169,.028,rubber)
                    patch(0,.080,.006,.169,.006,rouille)
                    for row in range(12):
                        for c in (-1,1):
                            if s==1 and c==1 and row<7: continue
                            patch(.044*c,.063-row*.016,.007,r.uniform(.055,.078),.005,fonte)
            with local((.103,0,.023),roll=.078):
                patch(.044,.014,.007,.078,.115,slate)
                patch(.049,.01,.008,.032,.063,galvanise)
        # Gobelet en carton rayé avec couvercle à emporter.
        with local((.313,-.05,.482)):
            n=14
            put(bois,[(rad*cos(j*tau/n),rad*sin(j*tau/n),z)
                       for z,rad in ((0,.034),(.123,.047)) for j in range(n)],
                     [(j,(j+1)%n,n+(j+1)%n,n+j) for j in range(n)])
            can(0,0,.071,.045,.044,papier,n)
            can(0,0,.125,.05,.011,fonte,n)
            can(0,0,.135,.043,.012,rubber,n)
            patch(0,-.023,.142,.017,.007,galvanise)
        # Liserés anguleux sur la rambarde qui retient les sièges au quai.
        for x in (-1.21,1.21): slab(x,.31,.513,.05,.053,1.019,fonte)
        for z in (.183,.991): slab(0,.31,z,2.49,.051,.041,galvanise)

habiter_quai()

