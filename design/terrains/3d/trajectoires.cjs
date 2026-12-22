// Échantillonne la distance à la géométrie le long d'un tir, sans exclure les éléments de décor.
const path=require('node:path'),fs=require('node:fs'),url=require('node:url'),T=require('three'),V=T.Vector3;
const out=process.env.ARENA_OUT||process.argv[2];
async function run(){
 const {GLTFLoader}=await import(url.pathToFileURL(require.resolve('three/addons/loaders/GLTFLoader.js')).href);
 for(const id of ['corniche','minuit','barrage']){
  const base=path.join(out,'modeles',id);
  const bytes=fs.readFileSync(base+'.glb'),cfg=JSON.parse(fs.readFileSync(base+'.json','utf8'));
  const field=(await new GLTFLoader().parseAsync(Uint8Array.from(bytes).buffer,'')).scene;
  field.updateMatrixWorld(true);
  const triangles=[],box=new T.Box3(new V(-8,.1,-4),new V(8,7,4));
  field.traverse(n=>{
    if(!n.isMesh)return;
    const attr=n.geometry.attributes.position, idx=n.geometry.index,pts=[];
    for(let i=0;i<attr.count;i++)pts.push(new V().fromBufferAttribute(attr,i).applyMatrix4(n.matrixWorld));
    const point=i=>pts[idx?idx.getX(i):i];
    for(let i=0;i<(idx?idx.count:attr.count);i+=3){
      const tri=new T.Triangle(point(i),point(i+1),point(i+2)),b=new T.Box3().setFromPoints([tri.a,tri.b,tri.c]);
      if(!box.intersectsBox(b))continue;
      triangles.push({tri,b,name:n.name});
    }
  });
  const point=new V();
  function test(curve,samples=420){
   let best=.4,closest,obs={};
   for(let j=0;j<=samples;j++){
    const p=curve.getPointAt(j/samples);
    for(const {tri,b,name} of triangles){
      if(p.x<b.min.x-.4||p.x>b.max.x+.4||p.z<b.min.z-.4||p.z>b.max.z+.4||p.y<b.min.y-.4||p.y>b.max.y+.4)continue;
      let d=tri.closestPointToPoint(p,point).distanceTo(p);
      if(d<best){best=d;closest=[name,p.toArray().map(f=>f.toFixed(2)),(j/samples).toFixed(2)]}
      if(d<.165)obs[name]=1;
    }
   }
   return {marge_m:(closest?'':'>=')+(best-.145).toFixed(3),closest,obs};
  }
  for(const [type,pts] of Object.entries({tir:cfg.shot,...require('./lignes.cjs')(id,cfg)}))console.log(id,type,test(new T.CatmullRomCurve3(pts.map(([x,y,z])=>new V(x,z,-y)))));
 }
}
run().catch(e=>{console.error(e.message);process.exitCode=1})
