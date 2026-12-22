// Une patine liée au support, avec des marques qui bougent avec leur objet.
import * as T from 'three';
import {surface} from './classement.js';
import {ruissellement} from './eau.js';
const V=T.Vector3;
const vertex=`
attribute vec3 bord;
attribute float _patina;
varying vec3 support, facette, bordM;
varying float ambiance;
`;
const declarations=`
varying vec3 support, facette, bordM;
varying float ambiance;
uniform sampler2D grain, tache, zones, vitre;
uniform mat4 reflet;
uniform float styleSurface, variante, etage, effet;
float fnoise(vec2 p){return texture2D(tache,p).r;}
vec3 relief(vec3 pos,vec3 norm,float height){
    vec3 dp1=dFdx(pos),dp2=dFdy(pos);
    vec3 r1=cross(dp2,norm),r2=cross(norm,dp1);
    float det=dot(dp1,r1);
    return normalize(max(abs(det),.00000000001)*norm-sign(det)*(dFdx(height)*r1+dFdy(height)*r2));
}
`;
const finition=`
float fOcclusion=1., fWet=0., fDeck=0., fFine=0., fDot=0.;
if(effet>0.5){
 vec3 p=support, n=abs(facette);
 // Projection métrique sur l'axe dominant de chaque panneau.
 vec2 q=n.y>max(n.x,n.z)?p.xz:vec2(n.x>n.z?p.z:p.x,p.y);
 bool metal=styleSurface<.5;
 bool stone=styleSurface>2.5&&styleSurface<3.5;
 bool stucco=styleSurface>1.5&&styleSurface<2.5;
 bool asphalt=styleSurface>.5&&styleSurface<1.5;
 bool clearpane=styleSurface>3.5&&styleSurface<4.5;
 bool leaves=styleSurface>4.5;
 bool night=variante>0.5&&variante<1.5;
 bool canyon=variante>1.5;
 bool paving=n.y>.88&&abs(p.x)<7.58&&abs(p.z)<4.03&&(abs(p.y)<.044||abs(p.y-etage)<.045);
 bool base=p.y<.044;
 float atFeet=1.-smoothstep(.0,.32,min(abs(p.y),abs(p.y-etage)));
 float dist=length(vViewPosition);
 float nearSurface=1.-smoothstep(8.,22.,dist);
 vec4 mapdata=texture2D(zones,p.xz/vec2(16.,9.)+.5);
 float ambient=base?mapdata.r:mapdata.g;
 float scale=stone?.24:stucco?.47:metal?.71:.48;
 vec2 uv=scale*q;
 float f=texture2D(grain,uv).r-.5;
 float m=texture2D(grain,vec2(-uv.y,uv.x)*.33+vec2(.31,.28)).r-.5;
 float stains=fnoise(q*vec2(.147,.115)+vec2(.13,.21))-.5;
 float runs=fnoise(q*vec2(.453,.064)+vec2(.72,.02))-.5;
 float discol=clamp(.65*stains+.56*runs+.36*m,-.44,.44);
 float mineral=clamp(.85*f+.52*m+.45*stains,-.41,.4);
 float d=min(bordM.x,min(bordM.y,bordM.z));
 float chips=1.-smoothstep(.001,.005+nearSurface*.021+max(0.,stains)*.05,d);
 float rubbed=chips*smoothstep(-.02,.15,-f+stains*.44-m*.35);
 float largeChip=smoothstep(.19,.35,-f*.56-m*.42+stains*.68);
 float ox=clamp(2.2*(max(0.,-runs*.72-discol*.32+.08)*atFeet+.16*largeChip+rubbed*.13),0.,1.);
 vec3 col=diffuseColor.rgb;
 float lum=dot(col,vec3(.21,.72,.07));
 col=mix(col,vec3(lum),night?.094:canyon?.17:.11);
 float h=0.;
 fOcclusion=mix(.37,1.,smoothstep(.21,.98,ambiance));
 if(paving){
    fDeck=base?1.:0.;
    fOcclusion=clamp(1.0-(1.-ambient)*1.48,.21,1.);
    float marks=mapdata.a-.5;
    float grit=clamp(f*.86+m*.43+stains*.25,-.41,.38);
    float dust=clamp((.9-ambient)*.96+max(0.,stains*.65)+.08+.07*runs,0.,.56);
    col*=max(.15,1.+grit*1.11+marks*1.16);
    col=mix(col,night?vec3(.18,.18,.21):canyon?vec3(.58,.305,.149):vec3(.63,.49,.35),dust*(night?.17:canyon?.35:.20));
    if(!night&&!canyon&&asphalt&&base){
      // Carreaux d'argile émaillée et cabochons, uniquement sous les arcades.
      vec2 uvp=p.xz-vec2(3.26,2.14)*sign(p.x);
      if(max(abs(uvp.x),abs(uvp.y))<1.66){
       vec2 grid=uvp/.415+.0035*f;
       vec2 seam=abs(fract(grid)-.5);
       vec2 corner=vec2(.5)-seam;
       float id=fract(52.982*fract(dot(floor(grid),vec2(.06711056,.00583715))));
       float aa=clamp(.65*fwidth(grid.x)+.6*fwidth(grid.y),.002,.08);
       float joint=1.-smoothstep(.004,.012+aa,min(corner.x,corner.y));
       float diamond=1.-smoothstep(.102,.11+aa,corner.x+corner.y);
       col*=.80+.42*id;
       col=mix(col,vec3(.016,.039,.049),joint*.83);
       col=mix(col,vec3(.42,.30,.15)*(.78+f),diamond*.80);
       h+=.00095*(diamond-joint);
       roughnessFactor=.68+stains*.34;
      }
    }
    if(canyon&&asphalt){
     // Les plaques antidérapantes bordent la voie de maintenance du barrage.
     vec2 cell=abs(fract((p.xz+vec2(.012,-.003))/vec2(1.48,.96))-.5);
     float welt=1.-smoothstep(.001,.006+fwidth(p.x),.5-max(cell.x,cell.y));
     float rivet=1.-smoothstep(.012,.021+fwidth(p.z),length((cell-vec2(.471,.453))*vec2(1.48,.96)));
     col*=1.-welt*.44-.52*rivet;
     if(abs(p.z)>(base?2.89:.74)||abs(p.x)>(base?5.83:2.48)){
       vec2 grid=mat2(.707,.707,-.707,.707)*p.xz;
       vec2 diamond=abs(fract(grid/vec2(.064,.066))-.5);
       float ridges=(1.-smoothstep(.071,.113,.36*diamond.x+diamond.y))*(1.-smoothstep(.009,.049,fwidth(grid.x)+fwidth(grid.y)));
       col*=.83+.55*ridges;
       h+=ridges*.0019;
       metalnessFactor=.29;
     }
    }
    if(!asphalt){
     // La peinture disparaît sur les éclats et sous les pas répétés.
     float loss=clamp(smoothstep(.124,.252,-f*.93-stains*.60-m*.44)+.5*max(0.,-marks)+chips*.19,0.,1.);
     col=mix(col,night?vec3(.05,.07,.124):vec3(.078,.149,.185),loss*.87);
    }
    h=(f*.0021+m*.0011+marks*.00066);
    metalnessFactor=.018;
    roughnessFactor=clamp(.81+.22*grit-.27*marks,.61,.98);
    if(night){
      float wet=mapdata.b+.17*f+.18*m-.14*abs(marks);
      fWet=smoothstep(.32,.68,wet)*fDeck;
      col*=1.-.41*fWet;
      roughnessFactor=mix(.70,.245,fWet);
      h*=1.-fWet*.77;
      fFine=clamp(.48*f+.67*m+.73*stains,-.5,.5);
    }
 }else if(metal){
    // Apprêt froid sous l'émail, métal nu aux chocs, dépôt brun au raccord inférieur.
    col*=max(.24,1.+.8*mineral+.38*discol);
    float damage=clamp(rubbed*.76+largeChip*.59,0.,.84);
    vec3 undercoat=mix(vec3(.20,.213,.212),vec3(.406,.374,.298),smoothstep(.16,.68,lum));
    col=mix(col,undercoat,damage);
    if(canyon&&abs(abs(p.x)-1.69)<.64&&abs(abs(p.z)-1.16)<.33&&n.x>.9&&p.y>.77&&p.y<2.1){
      // Bande de mise en garde à la hauteur du regard sur la joue de chaque montant.
      vec2 side=vec2(p.z-sign(p.z)*1.16,p.y-1.61);
      float warn=(1.-smoothstep(.138,.146,max(abs(side.x),abs(side.y))))*(1.-smoothstep(.10,.30,-f-.38*m));
      float ink=smoothstep(.22,.26,fract((side.x+.85*side.y)*10.));
      vec3 enamel=mix(vec3(.79,.43,.06),vec3(.036,.043,.039),ink);
      col=mix(col,enamel*(1.+mineral),warn*.86);
      float pin=1.-smoothstep(.008,.015,length(abs(side)-vec2(.117)));
      col=mix(col,vec3(.31,.28,.22),pin);
    }
    col=mix(col,vec3(.16,.055,.022),ox*(canyon?.63:night?.38:.31));
    col*=1.-.24*atFeet*(.86-runs);
    metalnessFactor=clamp(.16+metalnessFactor*.42+damage*.47,.11,.73);
    roughnessFactor=clamp(.61+.23*m+.37*stains+.17*ox-.19*damage,.32,.94);
    h=.00076*f-.0011*largeChip-.00035*rubbed;
 }else if(stucco||stone){
    float rockCuts=texture2D(grain,uv*vec2(.56,1.52)).r-.5;
    float salt=smoothstep(.03,.44,atFeet*.32-runs*.45+.49*stains+.13*m);
    col*=max(.28,1.+mineral*(stone?1.15:1.04)+.35*discol+(stone?.88:.2)*rockCuts);
    col=mix(col,col*vec3(.58,.49,.34),salt*.65);
    col*=1.-.21*atFeet;
    col=mix(col,vec3(.41,.305,.186),rubbed*.53);
    h=stone?.028*(f+.67*rockCuts):.0043*f;
    roughnessFactor=.92;
    metalnessFactor=0.;
 }else if(clearpane){
    col*=1.+.47*runs;
    roughnessFactor=clamp(.31+.51*discol,.17,.69);
    h=.00016*f;
 }else if(leaves){
    col*=.9+.44*stains+mineral*.52;
    roughnessFactor=.87;
 }
 totalEmissiveRadiance*=paving?.05:clearpane?.74:.22;
 diffuseColor.rgb=max(vec3(.001),col);
 normal=relief(-vViewPosition,normal,h*(.58+.42*nearSurface));
 fDot=clamp(dot(normal,normalize(vViewPosition)),0.,1.);
}
`;
const after=`
if(effet>.5){
   outgoingLight*=vec3(fOcclusion)*mix(vec3(.92,.983,1.08),vec3(1.),fOcclusion);
   if(variante>.5&&variante<1.5&&fDeck>.5){
     vec4 coord=reflet*vec4(support,1.);
     vec2 st=coord.xy/coord.w*.5+.5;
     float fres=pow(max(0.,1.-fDot),2.);
     vec2 offset=vec2(fFine*.011,fFine*.027)*(1.-fWet*.55);
     vec3 pool=textureLod(vitre,clamp(st+offset,.001,.999),mix(3.9,1.68,fWet)).rgb;
     float shine=clamp(.023+fres*.20+fWet*(.16+.30*fres),.0,.62)*fOcclusion;
     outgoingLight=mix(outgoingLight,pool,shine);
   }
}
`;
// Les deux triangles d'un même panneau se partagent la diagonale. Seuls les bords réels s'écaillent.
function contours(mesh){
 const g=mesh.geometry,idx=g.index?.array;
 if(!idx||!g.getAttribute('_patina'))return false;
 const edge=new Map(),length=g.attributes.position.count;
 const pos=g.attributes.position;
 const out=g.toNonIndexed(),dis=new Float32Array(idx.length*3);
 dis.fill(40);
 const a=new V(),b=new V(),p=new V(),x=new V();
 for(let i=0;i<idx.length;i+=3){
    for(let j=0;j<3;j++){
       const first=idx[i+(j+1)%3],last=idx[i+(j+2)%3];
       const id=Math.min(first,last)*length+Math.max(first,last);
       const old=edge.get(id);
       if(old!==undefined){
          const line=old[0]*3+old[1];
          dis[line]=dis[line+3]=dis[line+6]=40;continue;
       }
       edge.set(id,[i,j]);
       p.fromBufferAttribute(pos,idx[i+j]);a.fromBufferAttribute(pos,first);b.fromBufferAttribute(pos,last).sub(a);
       const alt=x.crossVectors(b,p.sub(a)).length()/Math.max(.000001,b.length());
       const line=i*3+j;dis[line]=0;dis[line+3]=0;dis[line+6]=0;
       dis[line+3*j]=alt;
    }
 }
 out.setAttribute('bord',new T.BufferAttribute(dis,3));
 mesh.geometry=out;g.dispose();
 return true;
}
async function mats(sources){
 const loader=new T.TextureLoader();
 const pairs=await Promise.all(Object.entries(sources).map(async([name,src])=>{
  const tex=await loader.loadAsync(src);
  tex.colorSpace=T.NoColorSpace;tex.flipY=false;
  if(['beton','enrobe','laque','pierre'].includes(name))tex.wrapS=tex.wrapT=T.RepeatWrapping;
  tex.anisotropy=4;return [name,tex];
 }));
 return Object.fromEntries(pairs);
}
function wetAsphalt(){
 const m=new T.Matrix4(),rt=new T.WebGLRenderTarget(768,432,{type:T.UnsignedByteType,minFilter:T.LinearMipmapLinearFilter,generateMipmaps:true});
 const eye=new T.PerspectiveCamera(),look=new V();
 const uniforms={reflet:{value:m},vitre:{value:null}};
 const cut=new T.Plane(),clip=new T.Vector4(),q=new T.Vector4();
 function draw(renderer,camera,scene){
  if(camera.position.y<.09)return;
  camera.updateMatrixWorld(true);
  eye.copy(camera);eye.position.y=-camera.position.y;
  camera.getWorldDirection(look);look.y=-look.y;eye.up.set(0,-1,0);eye.lookAt(eye.position.clone().add(look));eye.updateMatrixWorld(true);
  cut.normal.set(0,1,0);cut.constant=-.06;cut.applyMatrix4(eye.matrixWorldInverse);
  clip.set(cut.normal.x,cut.normal.y,cut.normal.z,cut.constant);
  const el=eye.projectionMatrix.elements;
  q.set((Math.sign(clip.x)+el[8])/el[0],(Math.sign(clip.y)+el[9])/el[5],-1,(1+el[10])/el[14]);
  clip.multiplyScalar(2/clip.dot(q));
  el[2]=clip.x;el[6]=clip.y;el[10]=clip.z+1;el[14]=clip.w;
  m.multiplyMatrices(eye.projectionMatrix,eye.matrixWorldInverse);
  uniforms.vitre.value=null;
  const old=renderer.getRenderTarget(),auto=renderer.shadowMap.autoUpdate;
  renderer.shadowMap.autoUpdate=false;
  renderer.setRenderTarget(rt);renderer.render(scene,eye);
  renderer.setRenderTarget(old);renderer.shadowMap.autoUpdate=auto;
  uniforms.vitre.value=rt.texture;
 }
 return {draw,uniforms};
}
function relight(scene,key){
 const night=key==='minuit',dam=key==='barrage';
 const sun=scene.children.find(n=>n.isDirectionalLight);
 const fill=scene.children.find(n=>n.isHemisphereLight);
 const rim=scene.children.filter(n=>n.isDirectionalLight)[1];
 const atmosphere=scene.fog;
 const defaults=[sun,fill,rim].map(light=>[light.intensity,light.color.clone(),light.position.clone()]);
 const env=scene.environmentIntensity;
 const haze=atmosphere.color.clone(),air=atmosphere.density;
 const lights=new T.Group();
 scene.add(lights);
 if(dam){
  for(const x of [-1.6,1.6]){
    const lamp=new T.PointLight(0xffe6c6,2.65,3.6);lamp.position.set(x,1.995,.585*Math.sign(x));lights.add(lamp);
  }
 }
 if(night){
  // Rangées d'éclairage basse tension de la passerelle, et deux enseignes de quai.
  for(const [x,y,z,c,p,dist] of [[-.04,2.32,-.02,0xffddb5,8,4.6],[-3.40,2.55,2.5,0xffbb78,6,4.7],[3.4,2.55,-2.5,0x9beaff,6,4.7],[-2.81,3.54,-4.05,0xffcf9a,19,6],[1.81,2.9,4.54,0xda788e,9,5]]){
   const lamp=new T.PointLight(c,p,dist,2);lamp.position.set(x,y,z);lights.add(lamp);
  }
 }
 const intensites=lights.children.map(lamp=>lamp.intensity);
 return on=>{
  lights.children.forEach((lamp,i)=>lamp.intensity=on?intensites[i]:0);
  if(on){
   sun.position.copy(night?new V(-6,13,-8):dam?new V(-8,8,6):new V(-10,11,8)).normalize().multiplyScalar(36);
   sun.color.set(night?0xbbd8ff:dam?0xffd0a1:0xffe6c6);sun.intensity=night?1.37:dam?3.23:3.47;
   fill.intensity=night?1.12:dam?1.15:1.10;fill.color.set(night?0x92b2ea:0xb6d5f6);
   rim.intensity=night?.45:.31;rim.color.set(night?0xcc6291:0xdaecff);
   scene.environmentIntensity=night?.168:.18;
   atmosphere.color.set(night?0x38354f:dam?0xf9d1ac:0xc2e0eb);
   atmosphere.density=night?.019:dam?.0185:.016;
  }else{
    [sun,fill,rim].forEach((light,i)=>{const [power,c,pos]=defaults[i];light.intensity=power;light.color.copy(c);light.position.copy(pos)});
    scene.environmentIntensity=env;atmosphere.color.copy(haze);atmosphere.density=air;
  }
 };
}
export function atelier(data){
 if(!data.matiere)return null;
 const images=mats(data.matiere);
 const effect={value:1};
 function bind(field,key,scene,textures){
  const wet=key==='minuit'?wetAsphalt():null;
  const setLight=relight(scene,key);
  const fall=key==='barrage'?ruissellement(field,textures.beton,effect):null;
  const variation={corniche:0,minuit:1,barrage:2}[key];
  const mats={metal:[0,'laque'],ground:[1,'enrobe'],plaster:[2,'beton'],rock:[3,'pierre'],glass:[4,'laque'],plant:[5,'beton']};
  const materials=new Set();
  field.traverse(mesh=>{
    if(!mesh.isMesh)return;
    const type=surface(key,mesh);
    if(!mats[type]||!contours(mesh))return;
    if(materials.has(mesh.material))return;
    materials.add(mesh.material);
    const [style,layer]=mats[type];
    const uniforms={
      grain:{value:textures[layer]},tache:{value:textures.beton},zones:{value:textures[key]},styleSurface:{value:style},
      variante:{value:variation},etage:{value:data.courts[key].levels[1]},effet:effect,
      ...(wet?wet.uniforms:{vitre:{value:null},reflet:{value:new T.Matrix4()}})
    };
    mesh.material.customProgramCacheKey=()=>'patine-3.1';
    mesh.material.onBeforeCompile=shader=>{
     Object.assign(shader.uniforms,uniforms);
     shader.vertexShader=vertex+shader.vertexShader.replace('#include <begin_vertex>',
      '#include <begin_vertex>\nsupport=position;facette=normal;bordM=bord;ambiance=_patina;');
     shader.fragmentShader=declarations+shader.fragmentShader
      .replace('#include <normal_fragment_maps>','#include <normal_fragment_maps>\n'+finition)
      .replace('#include <opaque_fragment>',after+'\n#include <opaque_fragment>');
    };
  });
  let active;
  return function prepare(renderer,camera,time){
    if(fall)fall(time);
    if(effect.value!==active){setLight(effect.value>0);active=effect.value}
    if(wet&&active)wet.draw(renderer,camera,scene);
  };
 }
 return {images,bind,toggle(on){effect.value=on?1:0},get enabled(){return !!effect.value}};
}
