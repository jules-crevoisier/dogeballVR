"""Occlusion de proximité et masques du sol. GLB métriques Y-haut, matrices identité."""
import json,struct,os,sys,math,time
from pathlib import Path
import numpy as np
from scipy import ndimage as ndi
from embreex.rtcore_scene import EmbreeScene
from embreex.mesh_construction import TriangleMesh
from PIL import Image,ImageDraw
root=Path(os.environ['ARENA_OUT'])
tex=root/'matiere'
tex.mkdir(exist_ok=True,parents=True)
def process(key):
    t0=time.time()
    path=root/'modeles'/(key+'.glb')
    raw=path.read_bytes()
    l=struct.unpack_from('<I',raw,12)[0]
    doc=json.loads(raw[20:20+l]);buf=bytearray(raw[28+l:])
    assert not any(set(n).intersection(['matrix','translation','rotation','scale']) for n in doc['nodes'])
    def attr(i):
        a=doc['accessors'][i];v=doc['bufferViews'][a['bufferView']]
        n={'VEC3':3,'SCALAR':1}[a['type']]
        assert 'byteStride' not in v
        dtype={5126:'<f4',5125:'<u4',5123:'<u2'}[a['componentType']]
        return np.frombuffer(buf,dtype,count=a['count']*n,offset=v.get('byteOffset',0)+a.get('byteOffset',0)).reshape((-1,n)).copy()
    geom=[];big=[]
    for mesh in doc['meshes']:
        for p in mesh['primitives']:
            a=p['attributes']
            v=attr(a['POSITION']);nor=attr(a['NORMAL'])
            idx=attr(p['indices']).reshape((-1,3))
            geom.append((a,v,nor))
            tri=v[idx];lo=tri.min(axis=1);hi=tri.max(axis=1)
            use=((lo[:,0]<19)&(hi[:,0]>-19)&(lo[:,1]<13)&(hi[:,1]>-6)&(lo[:,2]<16)&(hi[:,2]>-16))
            big.append(tri[use])
    scene=EmbreeScene()
    accel=TriangleMesh(scene,np.ascontiguousarray(np.concatenate(big),dtype=np.float32))
    def distance(ray,d):
        return scene.run(np.ascontiguousarray(ray,dtype=np.float32),np.ascontiguousarray(d,dtype=np.float32),query='DISTANCE')
    # Positions des dalles dans le référentiel d'export. Le masque se prolonge au-delà des bords.
    W=896;H=512
    Z,X=np.mgrid[0:H,0:W].astype('f')
    X=(X+.5)*16/W-8;Z=(Z+.5)*9/H-4.5
    def trace(y,top=False):
        origin=np.column_stack([X.ravel(),np.full(X.size,y+.042,'f'),Z.ravel()])
        count=48
        if top:
            choose=np.where((abs(origin[:,0])<5.6)&(abs(origin[:,2])<4))[0]
        else:choose=np.arange(len(origin))
        pts=origin[choose]
        oc=np.zeros(len(pts),'f')
        for k in range(count):
            angle=k*2.39996323
            r=math.sqrt((k+.37)/count)
            di=np.tile(np.array([[r*math.cos(angle),math.sqrt(1-r*r),r*math.sin(angle)]],'f'),(len(pts),1))
            d=distance(pts,di)
            oc+=.73*np.exp(-d/1.53)+.27*np.exp(-d/.26)
        res=np.ones(X.size,'f')
        res[choose]=1-oc/count
        return ndi.gaussian_filter(res.reshape((H,W)),.94)
    ground=trace(0);top=trace({'barrage':2.85,'corniche':2.97,'minuit':3.3}[key],True)
    # Poussière, craie et frottements de chaussures concentrés dans les zones de jeu.
    rng=np.random.default_rng({'corniche':159,'minuit':844,'barrage':361}[key])
    def cloud(s):
        a=ndi.gaussian_filter(rng.standard_normal(ground.shape).astype('f'),s)
        return (a-a.mean())/a.std()
    wet=cloud(46)*.51+cloud(22)*.39+cloud(6)*.28+cloud(2.2)*.16+cloud(.62)*.055
    wet+=np.clip(np.abs(Z)-2.4,0,1)*.36
    paint=Image.new('L',(W*2,H*2),128)
    pen=ImageDraw.Draw(paint)
    for i in range(198):
        x=rng.uniform(-7,7);z=rng.uniform(-3.54,3.54);a=rng.uniform(0,math.tau)
        dark=rng.random()<.67
        for j in range(rng.integers(1,6)):
            ang=a+rng.normal()*.14
            ox=x+rng.normal()*.17;oz=z+rng.normal()*.14
            width=rng.uniform(.012,.065)
            length=rng.uniform(.09,.54)
            c=rng.uniform(-.48,.48)
            def pos(h,w):
                u=h*length;v=w*width+c*h*h*.23
                return ((ox+u*math.cos(ang)-v*math.sin(ang)+8)*W/8,(oz+u*math.sin(ang)+v*math.cos(ang)+4.5)*H/4.5)
            shade=int(rng.uniform(28,98) if dark else rng.uniform(151,209))
            for w in range(8):
                if rng.random()>.8:continue
                k=w/8
                pen.line([pos(h,k) for h in np.linspace(rng.uniform(0,.35),rng.uniform(.6,1),10)],shade,1)
    scuffs=np.array(paint.resize((W,H),Image.Resampling.LANCZOS)).astype('f')
    mask=np.stack((ground*255,top*255,128+wet*58,scuffs),axis=-1)
    # Ordre PNG des lignes, pas de retournement Y au chargement.
    Image.fromarray(np.uint8(np.clip(mask,0,255))).save(tex/(key+'.png'))
    print(key,'sol',round(time.time()-t0,2),'s',flush=True)
    # Visibilité hémisphérique des sommets. Les modèles contiennent des faces double côté.
    xyz=np.concatenate([v for a,v,n in geom]);normal=np.concatenate([n for a,v,n in geom])
    visible=(abs(xyz[:,0])<19)&(abs(xyz[:,2])<16)&(xyz[:,1]>-6)&(xyz[:,1]<13)
    x=xyz[visible];n=normal[visible]
    up=np.zeros_like(n);up[:,1]=1;up[abs(n[:,1])>.9]=[0,0,1]
    u=np.cross(n,up);u/=np.maximum(np.linalg.norm(u,axis=1)[:,None],1e-5);v=np.cross(u,n)
    values=np.full(len(x),1.,'f')
    for sgn in (1,-1):
        dim=np.zeros(len(x),'f')
        ori=x+.016*sgn*n
        for k in range(28):
            r=math.sqrt((k+.51)/28)
            a=k*2.39996323
            direction=n*(sgn*math.sqrt(1-r*r))+u*(r*math.cos(a))+v*(r*math.sin(a))
            d=distance(ori,direction)
            dim+=np.exp(-d/.80)*.8+np.exp(-d/.13)*.2
        values=np.minimum(values,dim/28)
    ao=np.ones(len(xyz),'f')
    ao[visible]=np.maximum(.3,1.-values*1.52)
    # Accessible à Three et via l'attribut personnalisé glTF.
    if '_patina' not in geom[0][0]:
        i=0
        for a,v,n in geom:
            size=len(v)
            while len(buf)%4:buf.append(0)
            a['_patina']=len(doc['accessors'])
            doc['accessors'].append(dict(bufferView=len(doc['bufferViews']),componentType=5121,count=size,normalized=True,type='SCALAR'))
            doc['bufferViews'].append(dict(buffer=0,byteOffset=len(buf),byteLength=size,target=34962))
            buf.extend((ao[i:i+size]*255).astype('uint8').tobytes());i+=size
        while len(buf)%4:buf.append(0)
        doc['buffers'][0]['byteLength']=len(buf)
        js=json.dumps(doc,ensure_ascii=False,separators=(',',':')).encode('utf-8')
        js+=b' '*(-len(js)%4)
        path.write_bytes(struct.pack('<4sIIII',b'glTF',2,28+len(buf)+len(js),len(js),0x4E4F534A)+js+struct.pack('<II',len(buf),0x004E4942)+buf)
    print(key,'sommets',len(xyz),'durée',round(time.time()-t0,2),flush=True)
for k in (sys.argv[1:] or ['minuit','corniche','barrage']):process(k)

