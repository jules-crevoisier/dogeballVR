import {trains} from './trains.js';
import {atelier} from './patine/finition.js';
import {cascades} from './cascades.js';
import {port} from './port.js';
import * as T from 'three';
import {OrbitControls} from 'three/addons/controls/OrbitControls.js';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {RoomEnvironment} from 'three/addons/environments/RoomEnvironment.js';
import {clone} from 'three/addons/utils/SkeletonUtils.js';
const V=T.Vector3, UP=new V(0,1,0), C=T.Color;
export const xyz=([x,y,z])=>new V(x,z,-y);
const GL=new GLTFLoader();
async function model(b64){
 const s=atob(b64),a=new Uint8Array(s.length);
 for(let i=0;i<s.length;i++)a[i]=s.charCodeAt(i);
 return (await GL.parseAsync(a.buffer,'')).scene;
}
function soft(color,size,alpha,add){
 const canvas=document.createElement('canvas');canvas.width=canvas.height=128;
 let g=canvas.getContext('2d'),fill=g.createRadialGradient(64,64,0,64,64,64);
 fill.addColorStop(0,'#fff');fill.addColorStop(.28,'#ffffff8a');fill.addColorStop(1,'#ffffff00');
 g.fillStyle=fill;g.fillRect(0,0,128,128);
 const opts={map:new T.CanvasTexture(canvas),color,transparent:true,opacity:alpha,depthWrite:false};
 let m;
 if(add)m=new T.Sprite(new T.SpriteMaterial({...opts,blending:T.AdditiveBlending}));
 else{m=new T.Mesh(new T.PlaneGeometry(1,1),new T.MeshBasicMaterial(opts));m.rotation.x=-Math.PI/2}
 m.scale.setScalar(size);return m;
}
function shadow(obj){
 obj.traverse(n=>{if(n.isMesh){
 n.receiveShadow=true;
 n.castShadow=!n.material?.transparent;
 }});
}
function pose(bone,x,y,z){
 if(!bone)return;
 const local=new V(x,y,z).normalize().applyQuaternion(bone.parent.getWorldQuaternion(new T.Quaternion()).invert());
 const rot=new T.Quaternion().setFromUnitVectors(UP.clone().applyQuaternion(bone.quaternion),local);
 bone.quaternion.premultiply(rot);
}
function actor(robot,point,other,level,blue){
 let rig=clone(robot),group=new T.Group();
 shadow(rig);
 if(blue)rig.traverse(n=>{
   if(n.isMesh&&n.material.name.startsWith('03')){
    n.material=n.material.clone();n.material.color.set(0x04c4e3);
    n.material.emissive.set(0x064555);
   }
 });
 const bone=name=>rig.getObjectByName(name);
 for(const side of ['l','r']){
   const s=side==='l'?1:-1;
   pose(bone('upperarm_'+side),s*.36,blue?-.67:-.44,blue?.74:1);
   pose(bone('lowerarm_'+side),-s*.68,blue?.77:side==='l'?.24:.80,1);
   pose(bone('hand_'+side),-s*.6,.54,1);
   pose(bone('thigh_'+side),s*.12,-1,side==='l'?.46:.03);
   pose(bone('calf_'+side),s*.05,-1,side==='l'?-.04:-.53);
 }
 rig.updateMatrixWorld(true);
 let foot=new T.Box3().setFromObject(rig,true).min.y;
 rig.position.y=-foot+.015;
 const floor=soft(0x0b1021,1.08,.7,false);floor.position.y=.019;
 group.add(floor,rig);
 const dir=other.clone().sub(point);dir.y=0;dir.normalize();
 group.position.copy(point).addScaledVector(dir,-.48);group.position.y=level;
 group.rotation.y=Math.atan2(dir.x,dir.z);
 return {group,rig,upper:bone('chest'),neck:bone('neck_01')};
}
function projectile(ball,arc){
 const body=clone(ball);
 const bb=new T.Box3().setFromObject(body),s=.29/bb.getSize(new V()).x;
 body.scale.multiplyScalar(s);body.position.sub(bb.getCenter(new V()).multiplyScalar(s));
 const core=new T.Group(),root=new T.Group();
 core.add(body);root.add(core);
 body.traverse(n=>{if(n.isMesh){
   n.castShadow=true;n.material=n.material.clone();
   if(n.material.name==='Lumiere'){n.material.emissive.set(0xff783d);n.material.emissiveIntensity=2.2}
   if(n.material.name==='Corail'){n.material.emissive.set(0xbd2111);n.material.emissiveIntensity=.33}
 }});
 const halo=soft(0xff5420,.87,.7,true);root.add(halo);
 const torch=new T.PointLight(0xff4816,.68,1.38);root.add(torch);
 let group=new T.Group();group.add(root);
 let lines=[],pieces=128;
 for(const [w,color,alpha] of [[.092,0xff653b,.46],[.032,0xffe6a3,.98],[.135,0xff6123,.16]]){
   const tube=new T.TubeGeometry(arc,pieces,w,8,false);
   const v=tube.attributes.position,arr=[];
   for(let i=0;i<v.count;i++){
    const u=Math.floor(i/9)/pieces;
    arr.push(1,1,1,1);
   }
   tube.setAttribute('color',new T.Float32BufferAttribute(arr,4));
   const mat=new T.MeshBasicMaterial({color,transparent:true,opacity:alpha,vertexColors:true,depthWrite:false,blending:w===.032?T.AdditiveBlending:T.NormalBlending});
   const line=new T.Mesh(tube,mat);lines.push(line);group.add(line);
 }
 const charge=new T.Group();root.add(charge);
 for(let i=0;i<3;i++){
  const path=[];
  for(let k=0;k<28;k++){
    const a=3.77*k/27;
    path.push(new V(Math.cos(a)*.194,Math.sin(a)*.194,.01*Math.sin(a*3)));
  }
  const geo=new T.TubeGeometry(new T.CatmullRomCurve3(path),32,.0032,5,false);
  const trail=new T.Mesh(geo,new T.MeshBasicMaterial({color:i===2?0xffaf65:0xff693f,transparent:true,opacity:.85,depthWrite:false,blending:T.AdditiveBlending}));
  trail.rotation.set(.4+i*1.14,.36+i*.51,i*1.96);charge.add(trail);
 }
 const pop=new T.Group();group.add(pop);
 for(let i=0;i<2;i++){
  const g=new T.Mesh(new T.TorusGeometry(.24,.012,6,40),new T.MeshBasicMaterial({color:i?0xffba70:0xfff8d4,transparent:true,depthWrite:false}));
  g.rotation.y=i?.6:0;pop.add(g);
 }
 let at=-999,reverse=false;
 function hit(u,time,col){
   pop.position.copy(arc.getPointAt(u));pop.lookAt(arc.getPointAt(u===0?.1:.9));at=time;
   pop.children[1].material.color.set(col);
 }
 function tick(u,run,rev,time){
   root.position.copy(arc.getPointAt(u));
   charge.visible=!run;charge.rotation.set(.43*time*.003,.75*Math.sin(time*.002),time*.004);
   core.rotation.set(.4,time*.002,time*(run?.011:.0008));
   root.scale.setScalar(1+Math.max(0,1-(time-at)/220)*.28);
   halo.material.opacity=run?.9:.34+.11*Math.sin(time*.004);
   torch.intensity=run?1.2:.26;
   if(reverse!==rev){reverse=rev;halo.material.color.set(rev?0x24cdff:0xff6225);torch.color.copy(halo.material.color)}
   const age=(time-at)/380;
   pop.visible=age<1;
   if(age<1){pop.scale.setScalar(.68+2.55*(1-(1-age)**2));pop.children.forEach(n=>n.material.opacity=1-age)}
   const n=Math.round(u*pieces),width=run?30:0,start=rev?n:Math.max(0,n-width),end=rev?Math.min(pieces,n+width):n;
   lines.forEach((line,i)=>{
    line.visible=run;
    if(!run)return;
    if(i!==1)line.material.color.copy(halo.material.color);
    const colors=line.geometry.attributes.color;
    for(let k=start*9;k<(end+1)*9;k++)colors.setW(k,Math.max(0,1-Math.abs(Math.floor(k/9)-n)/width)**1.4);
    colors.needsUpdate=true;
    line.geometry.setDrawRange(start*48,(end-start)*48);
   });
 }
 tick(0,false,false,0);
 return {group,tick,hit,hideClose(camera){
   const show=root.position.distanceTo(camera.position)>.35;
   core.visible=halo.visible=show;
   if(!show){charge.visible=false;torch.intensity=0}
 }};
}
function daylight(scene,key){
 const night=key==='minuit',dam=key==='barrage';
 const horizon=night?0x523368:dam?0xffddaa:0xe9f9ff;
 const top=night?0x071137:dam?0x2178b6:0x147ecc;
 const sky=new T.Mesh(new T.SphereGeometry(160,48,30),new T.ShaderMaterial({
  uniforms:{top:{value:new C(top)},horizon:{value:new C(horizon)},dark:{value:night?1:0}},
  vertexShader:'varying vec3 dir; void main(){dir=position;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}',
  fragmentShader:'varying vec3 dir; uniform vec3 top,horizon;uniform float dark; void main(){vec3 p=normalize(dir);float h=pow(max(0.,p.y),0.50);vec3 col=mix(horizon,top,smoothstep(0.,0.88,h)); float d=distance(p,normalize(vec3(-0.74,0.36,-1.))); if(dark>0.){col+=vec3(.85,.89,1.)*(0.16*exp(-d*6.)+1.-smoothstep(.068,.070,d));} gl_FragColor=vec4(col,1.);\n#include <tonemapping_fragment>\n#include <colorspace_fragment>\n}',
  side:T.BackSide,depthWrite:false,fog:false}));
 sky.renderOrder=-10;scene.add(sky);
 scene.fog=new T.FogExp2(night?0x37295c:dam?0xffcfab:0xb7e3ff,night?.012:dam?.013:.011);
 if(night){
   let a=[];
   for(let i=1;i<1100;i++)a.push(new V(Math.sin(i*248.34),.1+Math.abs(Math.cos(i*13.4)),Math.sin(i*87.13)).normalize().multiplyScalar(118));
   scene.add(new T.Points(new T.BufferGeometry().setFromPoints(a),new T.PointsMaterial({color:0xc2dcff,size:.14,fog:false})));
 }
 const sun=new T.DirectionalLight(night?0xa9bfff:dam?0xffdebd:0xffedd7,night?1.6:dam?3.1:2.9);
 sun.position.copy(xyz(night?[-9,6,16]:dam?[-6,-4,12]:[-8,-11,19])).normalize().multiplyScalar(36);
 sun.castShadow=true;sun.shadow.mapSize.set(2048,2048);
 Object.assign(sun.shadow.camera,{near:1,far:78,left:-14,right:14,top:14,bottom:-14});
 sun.shadow.camera.updateProjectionMatrix();sun.shadow.normalBias=.015;sun.shadow.bias=-.00015;
 scene.add(sun,new T.HemisphereLight(night?0xacb9ff:0xe1f2ff,night?0x855283:0xffc48d,night?1.26:1.55));
 const bounce=new T.DirectionalLight(night?0xde54e5:0xb4e3ff,night?.84:.68);bounce.position.set(6,5,-12);scene.add(bounce);
 scene.environmentIntensity=night?.21:.35;
}
export function engine(stage,data){
 const renderer=new T.WebGLRenderer({antialias:true,powerPreference:'high-performance',alpha:false});
 stage.appendChild(renderer.domElement);
 renderer.outputColorSpace=T.SRGBColorSpace;
 renderer.shadowMap.enabled=true;renderer.shadowMap.type=T.PCFSoftShadowMap;
 renderer.toneMapping=T.NeutralToneMapping;
 renderer.setPixelRatio(Math.min(window.devicePixelRatio,1.6));
 const pm=new T.PMREMGenerator(renderer),room=new RoomEnvironment();
 const env=pm.fromScene(room,.035).texture;room.dispose();pm.dispose();
 const camera=new T.PerspectiveCamera(54,16/9,.045,240);
 const controls=new OrbitControls(camera,renderer.domElement);controls.enablePan=false;
 controls.maxPolarAngle=Math.PI*.494;controls.minDistance=5.8;controls.maxDistance=40;
 const base=Promise.all([model(data.robot),model(data.ball)]);
 const patine=atelier(data);
 let world,baseFov=45,eyeMode=false,direction=new T.Spherical(),drag=null;
 const cache=new Map();
 function fit(){
  camera.fov=Math.min(110,2*T.MathUtils.radToDeg(Math.atan(Math.tan(T.MathUtils.degToRad(baseFov/2))*Math.max(1,(eyeMode?1.10:1.60)/camera.aspect))));
  camera.updateProjectionMatrix();
 }
 new ResizeObserver(()=>{
  const w=Math.max(2,stage.clientWidth),h=Math.max(2,stage.clientHeight);
  camera.aspect=w/h;fit();renderer.setSize(w,h,false);
 }).observe(stage);
 function look(){
  camera.lookAt(camera.position.clone().add(new V().setFromSpherical(direction)));
 }
 const canvas=renderer.domElement;
 canvas.addEventListener('pointerdown',e=>{
   if(!eyeMode)return;drag=[e.pointerId,e.clientX,e.clientY];canvas.setPointerCapture(e.pointerId);
 });
 canvas.addEventListener('pointermove',e=>{
   if(!eyeMode||!drag||e.pointerId!==drag[0])return;
   direction.theta+=(e.clientX-drag[1])*.004;
   direction.phi=T.MathUtils.clamp(direction.phi-(e.clientY-drag[2])*.004,.23,Math.PI-.17);
   drag=[drag[0],e.clientX,e.clientY];look();
 });
 canvas.addEventListener('lostpointercapture',()=>drag=null);
 canvas.addEventListener('wheel',e=>{
   if(eyeMode){baseFov=T.MathUtils.clamp(baseFov+e.deltaY*.06,32,90);fit();e.preventDefault()}
 },{passive:false});
 function view(info,player){
   drag=null;eyeMode=player;controls.enabled=!eyeMode;
   baseFov=info.fov;camera.position.copy(xyz(info.eye));
   controls.target.copy(xyz(info.target));
   if(player){direction.setFromVector3(controls.target.clone().sub(camera.position).normalize());look()}
   else controls.update();
   fit();camera.updateMatrixWorld();
 }
 async function build(key){
   const def=data.courts[key];
   const [field,[robot,ball]]=await Promise.all([model(def.model),base]);delete def.model;
   const scene=new T.Scene();scene.environment=env;
   shadow(field);scene.add(field);daylight(scene,key);
   const pts=def.shot.map(xyz),arc=new T.CatmullRomCurve3(pts),terminal=pts.at(-1),start=pts[0];
   const players=[start,terminal].map((p,i)=>{
     let level=def.levels.reduce((a,b)=>Math.abs(a+1.4-p.y)<Math.abs(b+1.4-p.y)?a:b);
     const player=actor(robot,p,i?start:terminal,level,i===1);scene.add(player.group);return player;
   });
   const arcs=[arc,...Object.values(def.options).map(path=>new T.CatmullRomCurve3(path.map(xyz)))];
   const shots=arcs.map(a=>projectile(ball,a));
   for(const s of shots){s.group.visible=false;scene.add(s.group)}
   const shot=shots[0];shot.group.visible=true;
   const pads=[];
   for(const port of def.portals){
     for(const pos of [port.a,port.b]){
       const p=xyz(pos),color=p.x>0?0x47f3ff:0xff943f;
       const ring=new T.Mesh(new T.TorusGeometry(.57,.014,6,64),new T.MeshBasicMaterial({color,transparent:true,depthWrite:false}));
       ring.rotation.x=Math.PI/2;ring.position.copy(p);ring.userData.y=p.y+.05;
       pads.push(ring);scene.add(ring);
       if(key==='minuit'){const lamp=new T.PointLight(color,2.1,2.5);lamp.position.copy(p);lamp.position.y+=.58;scene.add(lamp)}
     }
   }
   const prepare=patine?.bind(field,key,scene,await patine?.images);
   const update=({minuit:trains,corniche:port,barrage:cascades})[key](field);
   return {scene,players,shot,pads,field,arc,key,shots,arcs,update,prepare};
 }
 function render(t,u,run,rev){
   if(!world)return;
   const {players,scene,pads,shot}=world;
   world.update(Math.max(0,t-world.startAt));
   pads.forEach((p,i)=>{const a=((t/1450+i*.25)%1);p.material.opacity=.8*(1-a);p.position.y=p.userData.y+.43*a;p.scale.setScalar(1-.1*a)});
   players.forEach(({group,upper,neck},i)=>{
    const d=Math.hypot(group.position.x-camera.position.x,group.position.z-camera.position.z);group.visible=d>.81||Math.abs(group.position.y+1.6-camera.position.y)>.97;
    const k=run?Math.max(0,1-Math.abs(u-i)*3)**2:0;
    if(upper)upper.rotation.x=.018*Math.sin(t*.003+i)-.12*k;
    if(neck)neck.rotation.y=.035*Math.cos(t*.002+i);
   });
   shot.tick(u,run,rev,t);
   shot.hideClose(camera);
   world.prepare?.(renderer,camera,t);renderer.render(scene,camera);
 }
 return {
    load(key){if(!cache.has(key))cache.set(key,build(key));return cache.get(key)},
    use(w){world=w;world.startAt=performance.now();renderer.toneMappingExposure=w.key==='minuit'?1.09:1},
    path(i){world.shot.group.visible=false;world.shot=world.shots[i];world.shot.group.visible=true;world.arc=world.arcs[i]},
    hit(u,t,col){world.shot.hit(u,t,col)},view,render,camera,patine,
    get world(){return world},get player(){return eyeMode}
 };
}
