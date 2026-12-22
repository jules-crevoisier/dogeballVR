"""Crée des copies Cycles autonomes des trois arènes avec leurs matières patinées.

Blender 4.3 et module bpy. Lancer blender --background --python blender_mats.py
ou python blender_mats.py avec le module bpy. Aucun .blend d'origine n'est écrit.
Options après -- : --base <dossier Patine> --preview <dossier de vérification>.
"""
from pathlib import Path
import math, json, re, sys, argparse
import bpy
from mathutils import Vector

args=argparse.ArgumentParser()
args.add_argument('--base', type=Path, default=Path.home()/'Documents/Dogeball-Studio/Court/Arenes3D/Patine')
args.add_argument('--preview', type=Path)
args.add_argument('--only', choices=['corniche','minuit','barrage'])
args.add_argument('--samples', type=int, default=6)
opt=args.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else sys.argv[1:] if bpy.app.background and not sys.argv[0].lower().endswith('blender.exe') else [])
base=opt.base
dst=base/'Blender'
dst.mkdir(exist_ok=True,parents=True)
assert dst.resolve() != (base/'modeles').resolve()

# Classer comme la visionneuse, avec un contrôle si la syntaxe JS évolue.
js=Path(__file__).with_name('classement.js').read_text(encoding='utf-8-sig')
def classement(court):
    block=js.split(court+': palette({')[1].split('}),')[0]
    table={}
    for category,body in re.findall(r"(\w+)\s*:\s*\[([^\]]*)\]",block):
        for name in re.findall("'([^']*)'",body):
            table[name]=category
    if court=='barrage':
        assert 'Roche ' in block
        table.update({'Roche '+str(j):'rock' for j in range(8)})
    assert 'ground' in table.values() and len(table)>28
    return table

# nom, image, répétitions par mètre, couleur, distance du relief, rugosité
supports={
    'ground':('Piste','enrobe',.48,1.10,.0021,.81),
    'plaster':('Chaux','beton',.47,1.19,.0043,.91),
    'metal':('Acier émaillé','laque',.71,.86,.0012,.59),
    'glass':('Vitrage','laque',.51,.19,.00018,.29),
    'rock':('Grès','pierre',.24,1.31,.026,.92),
    'plant':('Feuillage','beton',.54,.48,.00054,.87)
}

def assign(socket,val):
    if isinstance(val,bpy.types.NodeSocket):
        socket.id_data.links.new(val,socket)
    elif socket.type=='RGBA' and isinstance(val,(float,int)):
        socket.default_value=(val,val,val,1)
    else:
        socket.default_value=val

def group(scene_key,kind,height,images):
    label,texture,scale,amount,depth,rough=supports[kind]
    t=bpy.data.node_groups.new('Matière • '+label,'ShaderNodeTree')
    for d,name,typ in [('INPUT','Pigment','Color'),('INPUT','Métal de base','Float'),('OUTPUT','Teinte','Color'),
                       ('OUTPUT','Rugosité','Float'),('OUTPUT','Métal','Float'),('OUTPUT','Normale','Vector')]:
        t.interface.new_socket(name=name,in_out=d,socket_type='NodeSocket'+typ)
    def node(typ,label):
        n=t.nodes.new(typ if typ.startswith('Node') else 'ShaderNode'+typ)
        n.label=label
        return n
    def mathop(op,*vals,hint=''):
        n=node('Math',hint)
        n.operation=op
        for i,v in enumerate(vals):
            assign(n.inputs[i],v)
        return n.outputs[0]
    def remap(v,a,b,c,d,hint):
        n=node('MapRange',hint)
        n.clamp=True
        for i,x in enumerate((v,a,b,c,d)):
            assign(n.inputs[i],x)
        return n.outputs[0]
    def tint(mode,f,a,b,hint):
        n=node('MixRGB',hint)
        n.blend_type=mode
        for i,v in enumerate((f,a,b)):
            assign(n.inputs[i],v)
        return n.outputs[0]
    def vec(op,a,b):
        n=node('VectorMath','')
        n.operation=op
        assign(n.inputs[0],a)
        assign(n.inputs[1],b)
        return n.outputs[0]
    def ao(s,inside=False):
        n=node('AmbientOcclusion','Arêtes' if inside else 'Jointures')
        n.samples=4
        n.inside=inside
        n.inputs['Distance'].default_value=s
        return n.outputs['AO']
    def image(name,coords,box=True):
        if name not in images:
            f=base/'matiere'/(name+('.jpg' if box else '.png'))
            img=bpy.data.images.load(str(f))
            img.colorspace_settings.name='Non-Color'
            if not box: img.alpha_mode='CHANNEL_PACKED'
            img.pack()
            images[name]=img
        n=node('TexImage',name)
        n.image=images[name]
        n.extension='REPEAT' if box else 'EXTEND'
        n.projection='BOX' if box else 'FLAT'
        n.projection_blend=.16
        assign(n.inputs[0],coords)
        return n
    source=node('NodeGroupInput','Couleur du modèle')
    out=node('NodeGroupOutput','Paramètres Cycles')
    basecolor,baseMetal=source.outputs[:2]
    pos=node('TexCoord','Ancrage local').outputs['Object']
    pt=node('NewGeometry','Position dans la salle').outputs['Position']
    fine=image(texture,vec('MULTIPLY',pos,(scale,scale,scale))).outputs[0]
    streak=vec('MULTIPLY',pos,(.329,.355,.079) if kind!='ground' else (.147,.115,.115))
    streak=image('beton',vec('ADD',streak,(.27,.13,.45))).outputs[0]
    heightmap=fine
    coloration=mathop('MULTIPLY',remap(fine,0.,1.,1-.5*amount,1+.5*amount,'Nuances'),remap(streak,0.,1.,.71,1.29,'Coulures'))
    neutral=node('HueSaturation','Saturation des pigments')
    neutral.inputs['Saturation'].default_value={'corniche':.92,'minuit':.945,'barrage':.84}[scene_key]
    assign(neutral.inputs['Color'],basecolor)
    color=tint('MULTIPLY',1.,neutral.outputs[0],coloration,'Relief de surface')
    metal=baseMetal
    rou=remap(fine,.2,.77,max(.18,rough-.08),min(.99,rough+.08),'Granulation')
    if kind=='ground':
        atlas=vec('ADD',vec('MULTIPLY',pt,(1/16,1/9,0)),(.5,.5,0))
        data=image(scene_key,atlas,False)
        marks=remap(data.outputs['Alpha'],0.,1.,.37,1.63,'Semelles et frottements')
        color=tint('MULTIPLY',.93,color,marks,'Trafic')
        metal=.016
        if scene_key=='minuit':
            channels=node('SeparateColor','Eau stagnante')
            assign(channels.inputs[0],data.outputs[0])
            z=node('SeparateXYZ','Hauteur')
            assign(z.inputs[0],pt)
            mask=mathop('MULTIPLY',mathop('LESS_THAN',z.outputs[2],.044),
                        remap(channels.outputs[2],.29,.70,0.,1.,'Flaques'))
            rou=remap(mask,0.,1.,.71,.205,'Sol mouillé')
            color=tint('MULTIPLY',mask,color,.63,'Absorption')
            heightmap=mathop('MULTIPLY',fine,remap(mask,0.,1.,1.,.23,'Film humide'))
    if kind in ('metal','plaster','rock'):
        z=node('SeparateXYZ','Niveau')
        assign(z.inputs[0],pt)
        low=mathop('MINIMUM',mathop('ABSOLUTE',z.outputs[2]),
                   mathop('ABSOLUTE',mathop('SUBTRACT',z.outputs[2],height)))
        low=remap(low,.00,.32,1.,0.,'Dépôt proche des appuis')
        soiling=mathop('MULTIPLY',low,remap(streak,.24,.71,.83,.03,'Poussière'))
        if kind=='metal':
            # L'occlusion inversée localise les chocs sur les arêtes exposées.
            edge=remap(ao(.031,True),.44,1.,1.,0.,'Chants')
            pore=remap(fine,.16,.53,1.,0.,'Éclats')
            wear=mathop('MULTIPLY',pore,mathop('MULTIPLY_ADD',edge,.68,.12))
            color=tint('MIX',wear,color,(.25,.25,.23,1),'Métal apparent')
            metal=mathop('ADD',mathop('MULTIPLY_ADD',baseMetal,.42,.16),mathop('MULTIPLY',wear,.48))
            color=tint('MIX',mathop('MULTIPLY',soiling,.35),color,(.16,.058,.022,1),'Oxydation')
            rou=mathop('SUBTRACT',rou,mathop('MULTIPLY',wear,.27))
            heightmap=mathop('SUBTRACT',fine,mathop('MULTIPLY',wear,.64))
        else:
            metal=0.
            color=tint('MULTIPLY',soiling,color,(.70,.57,.45,1),'Traces de ruissellement')
    occlusion=remap(ao(.47),.13,1.,.41,1.,'Ombres de contact')
    color=tint('MULTIPLY',1.,color,occlusion,'Assise')
    bump=node('Bump','Microrelief réel')
    bump.inputs['Strength'].default_value=.67
    bump.inputs['Distance'].default_value=depth
    assign(bump.inputs['Height'],heightmap)
    for i,v in enumerate((color,rou,metal,bump.outputs['Normal'])):
        assign(out.inputs[i],v)
    # Disposition par branche, en conservant la lecture des nœuds source.
    levels={}
    def rank(n,d):
        if levels.get(n,-1)>=d:return
        levels[n]=d
        for socket in n.inputs:
            if socket.links:rank(socket.links[0].from_node,d+1)
    rank(out,0)
    y={}
    for n,d in levels.items():
        n.width=225 if n.type=='TEX_IMAGE' else 178
        n.location=(-285*d,y.get(d,0))
        y[d]=n.location.y-(420 if n.type=='TEX_IMAGE' else 345)
    for n in list(t.nodes):
        if n not in levels:t.nodes.remove(n)
    return t


def sky(scene,court):
    # La couleur du ciel vu par l'objectif est indépendante de la lumière diffuse.
    world=scene.world
    radiance=tuple(world.color)+(1.,)
    is_node=world.use_nodes
    world.use_nodes=True
    t=world.node_tree
    def add(typ,x,y):
        n=t.nodes.new('ShaderNode'+typ)
        n.location=(x,y)
        return n
    bg=next(n for n in t.nodes if n.type=='BACKGROUND')
    bg.location=(500,0)
    next(n for n in t.nodes if n.type=='OUTPUT_WORLD').location=(740,0)
    if is_node:
        c=bg.inputs[0].default_value
        radiance=tuple(v*bg.inputs[1].default_value for v in c[:3])+(1.,)
    bg.inputs[1].default_value=1.
    low,high={
        'corniche':((.63,.78,.96,1.),(.038,.257,.73,1.)),
        'minuit':((.043,.005,.083,1.),(.003,.005,.061,1.)),
        'barrage':((.81,.59,.42,1.),(.028,.216,.52,1.))
    }[court]
    coord=add('TexCoord',-1000,-140)
    sep=add('SeparateXYZ',-805,-140)
    assign(sep.inputs[0],coord.outputs['Generated'])
    angle=add('Math',-605,-140)
    angle.operation='ABSOLUTE'
    assign(angle.inputs[0],sep.outputs[2])
    ramp=add('ValToRGB',-390,-140)
    ramp.color_ramp.elements[0].color=low
    ramp.color_ramp.elements[1].color=high
    ramp.color_ramp.elements[1].position=.52
    ramp.color_ramp.interpolation='EASE'
    assign(ramp.inputs[0],angle.outputs[0])
    path=add('LightPath',-100,295)
    mix=add('MixRGB',202,0)
    assign(mix.inputs[0],path.outputs[0])
    assign(mix.inputs[1],radiance)
    assign(mix.inputs[2],ramp.outputs[0])
    assign(bg.inputs[0],mix.outputs[0])

def finish(court):
    bpy.ops.wm.open_mainfile(filepath=str(base/'modeles'/(court+'.blend')),load_ui=False)
    sc=bpy.context.scene
    bpy.context.preferences.filepaths.save_version=0
    metadata=json.loads((base/'modeles'/(court+'.json')).read_text(encoding='utf-8-sig'))
    lookup=classement(court)
    cache={}
    images={}
    count=0
    for m in bpy.data.materials:
        kind=lookup.get(m.name)
        if kind not in supports:continue
        if kind not in cache:cache[kind]=group(court,kind,metadata['levels'][1],images)
        tree=m.node_tree
        bs=next(n for n in tree.nodes if n.type=='BSDF_PRINCIPLED')
        g=tree.nodes.new('ShaderNodeGroup')
        g.node_tree=cache[kind]
        g.width=236
        g.location=(bs.location.x-325,bs.location.y)
        for i,channel in enumerate(('Base Color','Metallic')):
            socket=bs.inputs[channel]
            if socket.is_linked:
                src=socket.links[0].from_socket
                src.node.location=(g.location.x-270,g.location.y)
                assign(g.inputs[i],src)
            else:
                g.inputs[i].default_value=socket.default_value
        for i,channel in enumerate(('Base Color','Roughness','Metallic','Normal')):
            assign(bs.inputs[channel],g.outputs[i])
        if kind!='glass':bs.inputs['Emission Strength'].default_value*=.22
        count+=1
    assert count>20
    # Lumières du quai, cohérentes avec celles de la visite interactive.
    night=court=='minuit'
    if night:
        for i,(p,c,w) in enumerate([
            ((-.04,.02,2.32),(1,.67,.40),57),
            ((-3.40,-2.5,2.55),(1,.54,.24),42),
            ((3.4,2.5,2.55),(.39,.84,1),42),
            ((-2.81,4.05,3.54),(1,.68,.34),132),
            ((1.81,-4.54,2.9),(.82,.31,.38),64)]):
            light=bpy.data.lights.new('Quai '+str(i+1),'POINT')
            light.color=c
            light.energy=w
            light.shadow_soft_size=.36
            lamp=bpy.data.objects.new(light.name,light)
            sc.collection.objects.link(lamp)
            lamp.location=p
    sun=next(n for n in sc.objects if n.type=='LIGHT' and n.data.type=='SUN')
    p,color,energy={
        'corniche':((-10,-8,11),(1,.82,.62),3.49),
        'minuit':((-6,8,13),(.55,.74,1.),1.79),
        'barrage':((-8,-6,8),(1,.72,.47),3.23)
    }[court]
    sun.rotation_euler=(-Vector(p)).to_track_quat('-Z','Y').to_euler()
    sun.data.energy=energy
    sun.data.color=color
    sun.data.angle=.065
    if court=='corniche':
        sc.world.node_tree.nodes.get('Background').inputs[1].default_value=.62
    sky(sc,court)
    sc.render.filepath='//rendus/'+court+'-'
    sc.render.engine='CYCLES'
    sc.cycles.samples=48
    sc.cycles.use_denoising=True
    sc.cycles.max_bounces=4
    sc.cycles.diffuse_bounces=2
    sc.cycles.glossy_bounces=2
    sc.view_settings.view_transform='Khronos PBR Neutral'
    sc.render.resolution_x=1920
    sc.render.resolution_y=1080
    sc.render.resolution_percentage=100
    cam=sc.camera
    def setup(camera,v):
        camera.location=v['eye']
        camera.rotation_euler=(Vector(v['target'])-camera.location).to_track_quat('-Z','Y').to_euler()
        camera.data.sensor_fit='VERTICAL'
        camera.data.lens=camera.data.sensor_height/(2*math.tan(math.radians(v['fov']/2)))
        camera.data.clip_start=.035
    setup(cam,metadata['views'][0])
    for i,v in enumerate(metadata['views'][1:]):
        name='Vue • '+v['label']
        eye=bpy.data.objects.new(name,cam.data.copy())
        sc.collection.objects.link(eye)
        setup(eye,v)
        if i==0:sc.camera=eye
    fn=dst/(court+'.blend')
    bpy.ops.wm.save_as_mainfile(filepath=str(fn),compress=True)
    bpy.ops.wm.open_mainfile(filepath=str(fn),load_ui=False)
    assert len([m for m in bpy.data.materials if m.use_nodes and any(n.type=='GROUP' for n in m.node_tree.nodes)])==count
    for name in images:
        assert bpy.data.images.get(name+'.png' if name==court else name+'.jpg').packed_file
    if night:
        c=next(n for m in bpy.data.materials if m.name=='Grès bleu' for n in m.node_tree.nodes if n.type=='VERTEX_COLOR')
        assert c.outputs[0].links[0].to_node.type=='GROUP'
    print('OK',court,count,'matières',len(images),'images',fn.stat().st_size,flush=True)
    if opt.preview:
        opt.preview.mkdir(exist_ok=True,parents=True)
        sc=bpy.context.scene
        sc.cycles.samples=opt.samples
        sc.render.resolution_percentage=50
        sc.render.filepath=str(opt.preview/(court+'.jpg'))
        sc.render.image_settings.file_format='JPEG'
        sc.render.image_settings.quality=94
        bpy.ops.render.render(write_still=True)

for k in ('corniche','minuit','barrage'):
    if not opt.only or opt.only==k:finish(k)

