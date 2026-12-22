"""Écluse et Forges. Blender 4.3, exécuter depuis la racine du dépôt.
blender --background --python-exit-code 1 --python tools/blender/halle/ateliers.py
Les positions de jeu viennent directement du JSON. X,Y,Z Blender = X,-Z,Y Godot.
Toute la menuiserie extérieure reste au-delà du pare-chocs physique.
"""
import json, random, sys, os, bpy, numpy as np
from pathlib import Path
from math import cos, sin, pi, tau
sys.path.insert(0,str(Path(__file__).parent))
import studio as h
import gare as g
from studio import box, line, band, cyl, lathe, local, rot, add
from gare import block, arch, beam

ink='142432'; steel='46566a'; nickel='98a2a3'; brass='c88c48'; gold='eebd69'
oak='a15c34'; bronze='814628'; enamel='f3e5bf'; soot='201d26'; iron='393645'
hot='ff7124!'; flame='ffb955!'; mist='a4fcdf!'; river='1d857d'; pine='194b52'
teams=[('e3451e','9a2c15','ff8252!'),('2666cf','1c377b','63c8ff!')]

def ring(x,y,z,r,w,col,n=20):
    with local((x,y,z),rot(-pi/2,'X')):
        band((0,0,0),r,w,w*.6,col,n)

def disc(x,y,z,r,col,n=18):
    with local((x,y,z),rot(-pi/2,'X')):
        cyl((0,0,0),r,.013,col,n)

def rail(width,idx,wet):
    # La lèvre intérieure s'aligne sur les collisions à 3,84 et 7,34 m.
    c,trim,led=teams[idx]
    box((0,0,.49),(width,.155,.98),ink,.027,.018)
    box((0,.014,.54),(width-.042,.13,.785),pine if wet else iron,.023,.019)
    block(0,.075,.68,width-.07,.006,.325,c)
    block(0,.08,.742,width-.085,.004,.046,led)
    block(0,.078,.181,width-.065,.005,.046,brass if wet else steel)
    box((0,0,.942),(width,.159,.116),enamel if wet else c,.025,.02)

def dial(r):
    # Cadran émaillé, jonc de laiton, aiguille et rivet axial.
    disc(0,-.038,0,r,ink,20)
    disc(0,-.030,0,r*.86,enamel,20)
    ring(0,-.022,0,r*.99,.021,brass)
    for i in range(-3,4):
        t=i*.62
        beam((r*.61*sin(t),-.02,r*.61*cos(t)),(r*.79*sin(t),-.02,r*.79*cos(t)),.013,bronze)
    beam((-.024,-.013,-.024),(r*.44,-.013,r*.49),.021,'bc3016')
    disc(0,-.009,0,.024,ink,9)

def mask(w,H,team,wet,feature):
    # Faces à la cote Y=0, aucun élément ne dépasse de la hitbox.
    c,trim,led=team
    a,b=w/2,H-.21
    span=b-.25
    block(0,-.067,.25+span*.5,w-.114,.053,span,ink if wet else soot)
    for sign in (-1,1):
        block(sign*(a-.087),-.041,.25+span*.5,.084,.072,span,brass if wet else steel)
        block(sign*(a-.086),-.005,b-.095,.043,.009,.121,led)
    if w<.53:return
    inner=w-.29
    if wet:
        segments=max(1,int(inner/.32))
        for i in range(segments):
            x=inner*((i+.5)/segments-.5)
            box((x,-.045,.25+span*.5),(inner/segments-.008,.048,span-.045),c,.012,.014)
            block(x,-.018,.315,inner/segments-.035,.008,.035,trim)
        block(0,-.016,b-.108,inner,.011,.046,enamel)
        if feature and w>.67:
            z=.25+span*.52
            if H>1.5:
                for k in (-1,1):
                    block(k*inner*.37,-.012,z,.042,.016,span*.67,trim)
                    block(k*inner*.37,-.002,z,.017,.004,span*.57,mist)
            with local((0,.0,z)):
                # Cuvette réalignée sur l'émail.
                r=min(.217,span*.315,inner*.32)
                with local((0,.012,0)):dial(r)
        elif w>.56:
            for i in range(3):block(0,-.01,.31+span*.22+i*.056,inner*.64,.007,.022,trim)
    else:
        # Tôles superposées, quatre coins échancrés, pare-étincelles.
        block(0,-.040,.25+span*.5,inner,.017,span-.046,trim)
        g.slab([(-inner*.5,.29),(-inner*.5,b-.158),(-inner*.5+.113,b-.044),
                (inner*.5,b-.044),(inner*.5,.415),(inner*.5-.132,.29)],-.027,.011,c)
        if feature and w>.65:
            z=.23+span*.51
            hslot=min(.374,span*.54)
            block(0,-.019,z,inner*.78,.014,hslot,ink)
            for i in range(4):
                block(0,-.008,z+(i-1.5)*hslot*.21,inner*.67,.008,hslot*.092,hot if i%2 else flame)
            for k in (-1,1):
                block(k*inner*.248,-.003,z,.036,.006,hslot,steel)
                if H>1.5:
                    beam((k*inner*.41,-.011,b-.09),(k*.09,-.011,z+hslot*.68),.044,enamel,.008)
        else:
            block(0,-.011,b-.141,inner*.98,.01,.062,enamel)
            for i in range(3):block(0,-.013,.355+.053*i,inner*.59,.01,.026,soot)
        for k in (-1,1):
            block(k*inner*.37,-.008,.365,.039,.008,.037,nickel)

def cover(o,wet):
    x0,z0=o['min']; x1,z1=o['max']
    w=x1-x0; d=z1-z0; H=o['height']
    team=teams[int(o['id'].endswith('_b'))]
    c,trim,led=team
    with local(((x1+x0)*.5,-(z1+z0)*.5,0)):
        box((0,0,H*.5),(w-.143,d-.143,H-.17),pine if wet else iron,.057,.024)
        box((0,0,.109),(w,d,.218),ink,.067,.027)
        box((0,0,.215),(w-.033,d-.033,.075),brass if wet else steel,.039)
        box((0,0,H-.166),(w-.024,d-.024,.108),trim,.052)
        box((0,0,H-.111),(w-.011,d-.011,.033),led,.049)
        box((0,0,H-.058),(w,d,.084),enamel if wet else steel,.059,.022)
        box((0,0,H-.012),(w-.152,d-.152,.024),river if wet else iron,.051,.005)
        for sign in (-1,1):
            with local((0,sign*d*.5,0),0 if sign>0 else pi):mask(w,H,team,wet,w>=d)
            with local((sign*w*.5,0,0),-sign*pi*.5):mask(d,H,team,wet,d>w)

def planter(length):
    box((0,0,.57),(length,.89,1.08),pine,.11,.08)
    block(0,0,1.097,length,.93,.107,brass)
    block(0,0,1.146,length-.157,.76,.045,bronze)
    # Feuillage à nervure centrale. Deux pentes par feuille, pas de transparence.
    palette=['276755','579755','98b449','225a47','4f9285','8bba73']
    for i in range(int(length*10)):
        x=rng.uniform(-.48,.48)*length
        with local((x,rng.uniform(-.18,.18),1.09),rng.random()*tau):
            w=rng.uniform(.077,.204); a=rng.uniform(.21,.56)
            H=rng.uniform(.41,1.48)
            p=[(0,0,0),(-w,.46*a,.66*H),(0,.39*a,.73*H),(w,.46*a,.66*H),
               (-.6*w,.84*a,.87*H),(0,.8*a,.95*H),(.6*w,.84*a,.87*H),(0,1.22*a,.91*H)]
            # Deux versants raccordés par un dos, visibles dans les deux sens.
            p.append((0,.51*a,.603*H))
            f=[(0,2,1),(0,3,2),(1,2,5,4),(2,3,6,5),(4,5,7),(5,6,7),
               (1,8,0),(0,8,3),(4,8,1),(4,7,8),(8,7,6),(3,8,6)]
            add(p,f,rng.choice(palette))

def wheel():
    # Roue à aubes en bois cerclée de fonte, dans la travée axiale.
    with local((0,0,3.18),rot(-pi/2,'X')):
        for side in (-1,1):
            for r,w,c in [(2.883,.118,brass),(2.725,.21,pine),(2.496,.056,mist),(.815,.116,brass)]:
                band((0,0,.331*side),r,w,.103,c,40)
        for j in range(24):
            with local(r=j*tau/24):
                block(0,2.788,0,.13,.826,.482,oak)
                if j%2==0:
                    block(0,1.53,.0,.125,.628,2.322,brass)
                    block(0,1.535,.327,.057,.042,2.224,gold)
                    cyl((0,2.64,.405),.061,.026,enamel,8)
        cyl((0,0,0),.64,.71,pine,24)
        cyl((0,0,.382),.472,.13,brass,24)
        band((0,0,.474),.369,.045,.059,mist,24)
        cyl((0,0,.51),.174,.19,ink,8)
    for side in (-1,1):
        x=side*3.874
        # Déversoirs en cuivre et filets d'eau.
        block(x,-.29,1.964,1.29,.49,3.9,river)
        for j in range(8):
            block(x+(j-3.5)*.148,.003,1.94,.127,.123,3.59,
                ['68cdc8','488e97','54bcb2','87d7cc'][j%4])
        block(x,0,3.923,1.436,.597,.383,pine)
        block(x,.234,3.842,1.448,.278,.119,brass)
        block(x,.241,3.715,1.305,.118,.082,mist)
        arch(x,0,4.2,.65,.82,.086,.18,brass,12)
        for k in (-1,1):cyl((x+k*.724,.014,2.082),.098,4.123,gold,9)

def forge(x,y,s):
    # Cuve de fonte cerclée et vanne de coulée encaissée.
    with local((x,y,0)):
        lathe((0,0,0),[(.05,1.057),(1.6,1.17),(2.96,1.04),(3.68,.64),(5.8,.64),(6.13,.77)],iron,16)
        for z,r,c in [(.79,1.17,steel),(1.332,1.2,bronze),(2.38,1.18,steel),(2.9,1.14,bronze),
                      (3.15,1.01,brass),(3.66,.745,steel),(4.439,.742,oak),(5.61,.707,steel),(6.,.81,brass)]:
            cyl((0,0,z),r,.145,c,16)
        for i in range(10):
            with local(r=i*tau/10):
                block(0,1.077,1.976,.105,.132,1.76,bronze)
                block(0,.672,4.951,.152,.091,.754,hot)
        disc(0,1.178,1.984,.657,ink,20)
        ring(0,1.205,1.984,.608,.072,bronze)
        disc(0,1.22,1.984,.517,hot,20)
        disc(0,1.24,1.984,.37,flame,16)
        for j in (-1,0,1):block(j*.246,1.26,1.984,.049,.048,.951,soot)
        for i in (-1,1):
            cyl((i*1.237,.742,1.842),.145,3.63,oak,10)
            for hgt in [1.32,2.51,3.6]:cyl((i*1.237,.742,hgt),.184,.152,brass,10)
        beam((0,0,4.424),(s*1.906,0,4.424),.416,steel)
        beam((s*1.88,0,4.424),(s*1.88,1.23,4.424),.397,steel)
        block(s*1.88,1.236,2.502,.36,.396,4.081,iron)

def scenery(wet):
    pockets=[]
    for sign in (-1,1):
        begin=len(h.verts)
        with local((sign*8.554,0,0),sign*pi*.5):
            if wet:
                wheel()
                for k in (-1,1):
                    with local((k*2.47,.461,.012)):planter(2.94)
            else:
                for k in (-1,1):forge(k*1.828,-.54,k)
                # Chemin de roulement et poutre treillis du pont de coulée.
                block(0,.24,5.641,10.48,.54,.426,bronze)
                block(0,.51,5.731,10.48,.031,.053,flame)
                for x in range(-9,10):
                    beam((x*.55,.56,5.536),((x+.22)*.55,.56,5.795),.093,ink)
        pockets.append((begin,len(h.verts),.115))
        begin=len(h.verts)
        with local((0,-sign*5.26,0),0 if sign==1 else pi):
            if wet:
                block(0,0,.4,16.3,1.34,.63,river)
                for x in (-6,-2,2,6):
                    with local((x,.212,0)):planter(3.92)
                    arch(x,-.1,2.426,1.896,1.56,.105,.15,brass,18)
                    arch(x,-.12,2.426,1.776,1.44,.038,.108,mist,18)
                    block(x,.11,3.319,.024,.024,1.21,brass)
                    cyl((x,.12,2.672),.19,.137,gold,10)
                    cyl((x,.12,2.438),.121,.374,mist,10)
                for i in range(-2,3):
                    cyl((i*4,0,1.762),.129,3.245,pine,10)
                    for z in [1.71,2.41,3.303]:cyl((i*4,0,z),.195,.191,gold,10)
            else:
                for i in range(-2,3):
                    x=i*3.59
                    block(x,0,1.534,.364,.42,3.02,iron)
                    block(x,.218,1.941,.147,.072,1.61,brass)
                    if i==2:continue
                    for y,z,r,c in [(-.08,1.63,.304,bronze),(-.15,2.215,.145,steel),(-.06,.984,.191,oak)]:
                        with local((x+1.79,y,z),rot(pi*.5,'Y')):
                            cyl((0,0,0),r,3.58,c,10)
                            for k in (-1,1):cyl((0,0,k*1.375),r+.065,.163,iron,10)
                    block(x+1.79,.315,1.551,3.54,.063,.078,hot)
                    for k in (-1,1):beam((x+1.79,.38,1.134),(x+1.79+k*1.764,.38,2.704),.093,steel)
                for x in (-6.36,6.36):forge(x,-1.25,1 if x<0 else -1)
        pockets.append((begin,len(h.verts),.203))
    return pockets

def pitch(data,wet,name):
    h.reset()
    block(0,0,-.116,15,8,.232,ink)
    for s in (-1,1):
        idx=int(s>0)
        for k in (-1,1):
            for i in range(6):
                with local((s*(i+.5)*1.25,k*3.92,0),pi if k>0 else 0):
                    rail(1.243,idx,wet)
        for i in range(6):
            with local((s*7.42,(i-2.5)*1.28,0),s*pi*.5):rail(1.272,idx,wet)
    for p in data['pads']:
        x,y=p['pos']
        with local((x,-y,0)):
            lathe((0,0,0),[(0,.33),(.075,.33),(.135,.273),(.19,.178),(.723,.13),(.887,.292),(.963,.276)],ink,14)
            cyl((0,0,.5),.179,.6,teams[int(x>0)][0],14)
            band((0,0,.958),.293,.04,.031,mist if wet else flame,24)
            band((0,0,.89),.309,.031,.071,brass,24)
    for o in data['blocks']:cover(o,wet)
    pockets=scenery(wet)
    mesh=h.localmesh(data['name'],ao=True).data
    # Un seul lot de rendu. L'alpha code aussi le côté démontable pour
    # la régie placée hors du terrain, sans ajouter de matériaux.
    colors=mesh.color_attributes.active_color.data
    for start,end,code in pockets:
        for i in range(start,end):
            colors[i].color_srgb[3]=code if h.cols[i].endswith('!') else 1-code
    h.save(name)

def court_print(tree,data,wet,name):
    # Le vernis, les pigments, le relief et les filets sont mis en atlas.
    # Les ombres sont tracées sur le maillage complet, verrière comprise.
    tmp=name+'-bake.png'
    dst=h.DEST
    h.DEST=h.SOURCE
    g.bake(tree,data,tmp)
    h.DEST=dst
    image=bpy.data.images['Eclairage']
    width,height=image.size
    raw=np.empty(width*height*4,dtype=np.float32)
    image.pixels.foreach_get(raw)
    ao,grain,sun,_=raw.reshape(height,width,4)[::-1].transpose(2,0,1)
    z,x=np.mgrid[-4:4:height*1j,-7.5:7.5:width*1j]
    r=np.hypot(x,z)
    a=np.arctan2(z,x)
    X,Z=abs(x),abs(z)
    def stroke(v,w):return np.clip((w+.007-abs(v))/.014,0,1)
    def rgb(color):return np.array([int(color[j:j+2],16)/255 for j in (0,2,4)])**2.2
    def paint(color,alpha):
        nonlocal base
        tint=rgb(color) if isinstance(color,str) else color
        base=base+(tint-base)*np.asarray(alpha)[...,None]
    club=np.where((x>0)[...,None],rgb('276ad3'),rgb('e14f26'))
    edge=np.maximum(X-7.,Z-3.52)
    base=np.broadcast_to(rgb('28706b' if wet else '353946'),(height,width,3)).copy()
    if wet:
        wave=abs((x*.43+np.sin(2.45*z)*.137+.5)%1-.5)
        paint('36a598',.24*(wave<.25))
        paint('184754',.72*(r<2.32))
        paint('d4c896',stroke(r-2.26,.016)*.83)
        goal=np.hypot(X-6.94,z)
        paint(club,.76*stroke(goal-2.147,.177))
        for d in [1.908,2.377]:paint('e1eed0',stroke(goal-d,.021))
        caustic=np.maximum(0,np.cos(6*x+2*np.sin(4*z))*np.sin(3*z+2*np.cos(5*x)))**7
        paint('94ecdc',caustic*.196)
    else:
        paint('252738',.48*((np.floor(x*1.31)+np.floor(z*1.31))%2))
        paint('505262',.57*stroke((X*1.31+.5)%1-.5,.011))
        goal=np.maximum(X-5.01,0)
        paint(club,.43*(goal>0))
        hazard=((x+z*.51)% .357)<.17
        paint('e89235',stroke(X-4.988,.135)*hazard)
        paint('e2cfad',stroke(X-4.76,.019))
        paint('df6d2a',.6*stroke(Z-2.88,.048))
        paint('aa6333',.68*stroke(np.maximum(X,Z)-1.155,.044))
    paint(club,.92*(edge>0))
    paint('faf0ce',stroke(edge+.053,.027))
    paint('faf0ce',stroke(x,.028))
    paint('131f2e',r<.61)
    paint('dccf99',stroke(r-.594,.027))
    paint('eeddbd',stroke(r-.46,.047)*(np.cos(a*12)>.32))
    paint('4fcfc2' if wet else 'fa912c',stroke(r-.291,.032))
    for p in data['pads']:
        cx,cz=p['pos']
        radius=np.hypot(x-cx,z-cz)
        paint(club,stroke(radius-.591,.067))
        paint('f0d7a4',stroke(radius-.702,.023))
    direct=sun[...,None]
    if wet:
        shade=np.array([.56,.84,.91])+direct*np.array([1.13,.77,.41])
    else:
        shade=np.array([.66,.58,.68])+direct*np.array([1.41,.63,.286])
        base+=np.exp(-abs(3.48-Z)*1.54)[...,None]*np.array([.243,.053,.008])
    surface=base*(ao*(.71+.58*grain))[...,None]*shade
    atlas=np.concatenate((np.sqrt(surface/1.7),grain[...,None]),axis=-1)
    out=bpy.data.images.new('Piste',width=width,height=height,alpha=True)
    out.colorspace_settings.name='Non-Color'
    out.alpha_mode='CHANNEL_PACKED'
    out.pixels.foreach_set(np.clip(atlas[::-1],0,1).astype('float32').ravel())
    out.file_format='PNG'
    out.filepath_raw=str(dst/('lumiere-'+name+'.png'))
    out.save()

def inspection(name):
    """Source éditable. Le GLB de jeu garde son unique matériau par sommet."""
    scene=bpy.context.scene
    mesh=next(o.data for o in scene.objects if o.type=='MESH')
    pigment=bpy.data.materials.new('Émail et cuivre')
    pigment.use_nodes=True
    graph=pigment.node_tree
    attr=graph.nodes.new('ShaderNodeVertexColor')
    attr.layer_name='Surface'
    attr.location=(-540,255)
    graph.links.new(attr.outputs['Color'],graph.nodes.get('Principled BSDF').inputs['Base Color'])
    mesh.materials.append(pigment)
    floor=bpy.data.materials.new('Terrain · impression de jeu')
    floor.use_nodes=True
    graph=floor.node_tree
    texture=graph.nodes.new('ShaderNodeTexImage')
    texture.image=bpy.data.images.load(str(h.DEST/('lumiere-'+name+'.png')))
    texture.image.colorspace_settings.name='Non-Color'
    texture.image.alpha_mode='CHANNEL_PACKED'
    texture.image.pack()
    texture.location=(-990,244)
    decode=graph.nodes.new('ShaderNodeVectorMath')
    decode.operation='MULTIPLY'
    decode.location=(-573,244)
    for i in [0,1]:graph.links.new(texture.outputs['Color'],decode.inputs[i])
    graph.links.new(decode.outputs[0],graph.nodes.get('Principled BSDF').inputs['Base Color'])
    mesh.materials.append(floor)
    uv=mesh.uv_layers.new(name='Atlas')
    for f in mesh.polygons:
        if f.normal.z>.999 and abs(f.center.z)<.001 and f.area>100:
            f.material_index=1
            for idx in f.loop_indices:
                pt=mesh.vertices[mesh.loops[idx].vertex_index].co
                uv.data[idx].uv=(pt.x/15+.5,pt.y/8+.5)
    if not scene.world:scene.world=bpy.data.worlds.new('Jour')
    scene.world.color=(.5,.57,.67)
    sun=bpy.data.objects.new('Verrière',bpy.data.lights.new('Soleil','SUN'))
    scene.collection.objects.link(sun)
    sun.data.energy=3
    sun.rotation_euler=h.V((.86,-.26,-.409)).to_track_quat('-Z','Y').to_euler()
    camera=bpy.data.objects.new('Départ',bpy.data.cameras.new('Départ'))
    scene.collection.objects.link(camera)
    camera.location=(-6.34,2.36,1.66)
    camera.rotation_euler=(h.V((1.47,-.16,1.52))-camera.location).to_track_quat('-Z','Y').to_euler()
    camera.data.lens=25
    scene.camera=camera
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.shading.color_type='VERTEX'
            area.spaces.active.region_3d.view_distance=19
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(h.SOURCE/(name+'.blend')),compress=True)

if __name__=='__main__':
    g.station(export=False,portable=True)
    tree=h.BVHTree.FromPolygons(h.verts,h.faces)
    for key in ('ecluse','forges'):
        if os.environ.get('H10COURT',key)!=key:continue
        rng=random.Random(541)
        data=json.loads((h.ROOT/('maps/'+key+'.json')).read_text(encoding='utf-8-sig'))
        pitch(data,key=='ecluse',key)
        court_print(tree,data,key=='ecluse',key)
        inspection(key)

