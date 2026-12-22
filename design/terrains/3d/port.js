import * as T from 'three';

// Coordonnées Y haut du GLB. Les trois profondeurs et les éclats peints
// dans Blender gardent leur teinte sous le reflet animé.
const sea = new Set(['128DAF','14AAC0','23C6C9']);
const foam = ['1DA9B3','44CCCC','63DFCF','C6FFF6','4BCFD4'];
const hull = new Set(['FFF5D6','173A56','FFFFF9','EC5543','2465B1','FFCE48','167C88','AB573D']);
const {sin,cos,abs,hypot}=Math;

function shimmer(mesh,clock){
  const mat=mesh.material.clone();
  mat.roughness=.54;
  mesh.material=mat;
  mesh.castShadow=false;
  mat.onBeforeCompile=shader=>{
    shader.uniforms.harbourTime=clock;
    shader.vertexShader='varying vec3 harbourP;\n'+shader.vertexShader.replace(
      '#include <begin_vertex>', '#include <begin_vertex>\nharbourP=position;');
    shader.fragmentShader='varying vec3 harbourP; uniform float harbourTime;\n'+
      shader.fragmentShader.replace('#include <color_fragment>',String.raw`
        #include <color_fragment>
        vec2 st = harbourP.xz;
        float t = harbourTime;
        vec3 eye = normalize(cameraPosition - harbourP);
        float ripple = sin(st.x*1.6 + st.y*3.1 - t*1.5)
                     + sin(st.y*5.7 - st.x*.82 + t*1.06);
        float swell = sin(st.y*1.72 + st.x*.65 - t*.87 + .36*ripple);
        float crest = sin(st.y*10.8 + .93*ripple + cos(st.x*2.7 + t*.51) + t*1.8);
        float sparkle = smoothstep(.83,1.,crest) * smoothstep(.51,1.35,ripple);
        float fresnel = pow(1.-clamp(eye.y,0.,1.),3.);
        float fade = 1.-smoothstep(42.,66.,length(st));
        diffuseColor.rgb *= 1. + (.055*swell + .027*ripple)*fade;
        diffuseColor.rgb = mix(diffuseColor.rgb,vec3(.39,.77,.94),.48*fresnel);
        diffuseColor.rgb += fade * vec3(.86,1.,.98) * (sparkle*.41 + .042*smoothstep(.82,1.,swell));
      `);
  };
}

// Une passerelle mémoire par matériau, en conservant les lots fusionnés de Blender.
function changes(buffer){
  let lo=buffer.count,hi=0;
  buffer.setUsage(T.DynamicDrawUsage);
  return {
    add(i){lo=Math.min(lo,i);hi=Math.max(hi,i+1)},
    flush(){
      if(hi<=lo)return;
      buffer.clearUpdateRanges();
      buffer.addUpdateRange(lo*3,(hi-lo)*3);
      buffer.needsUpdate=true;
    }
  };
}

// Les voiliers les plus visibles au nord et au sud du môle.
// Centre, demi-longueur et cap repris de la graine fixe de corniche.py.
function sailboats(){
  return [[-4.24,-16.452,4.232,-1.486],[1.64,-20.177,4.108,-1.295],
          [-4.24,23.74,4.309,-1.568],[1.64,17.483,4.259,.514]].map(
    ([x,z,size,a],id)=>{
      const section=[],c=cos(a),s=sin(a);
      return {
        add(buf,i){
          const dx=buf.getX(i)-x,dz=buf.getZ(i)-z,h=buf.getY(i)+8.6;
          if(h<-.14*size||h>2.39*size)return false;
          const across=dx*c-dz*s,along=-dx*s-dz*c;
          if(abs(across)>.382*size||abs(along)>1.08*size)return false;
          if(along>.44*size&&abs(across)>.18*size)return false;
          section.push({buf,i,across,along,h});return true;
        },
        tick(t){
          const phase=t*(1.23+.065*id)+id*2.17;
          const roll=.036*sin(phase)+.014*cos(phase*1.7);
          const v=sin(roll),w=cos(roll);
          const waterline=-8.6+.082*sin(phase+.87);
          for(const {buf,i,across,along,h} of section){
            const r=across*w-h*v;
            buf.setXYZ(i,x+r*c-along*s,waterline+across*v+h*w,z-r*s-along*c);
          }
        }
      };
    });
}

// Les silhouettes de gulls() sont déjà dans le GLB. Chaque oiseau comprend
// deux ailes à sept sommets, avec dédoublement des normales aux plis.
function gulls(buf,dirty){
  const birds=[],indices=[];
  for(let i=0;i<buf.count;i++)if(abs(buf.getZ(i))>23 && buf.getY(i)>2)indices.push(i);
  if(indices.length%14)return birds;
  for(let j=0;j<indices.length;j+=14){
    const first=indices[j],side=Math.sign(buf.getZ(first));
    const dx=buf.getX(first+1)-buf.getX(first),dz=buf.getZ(first+1)-buf.getZ(first);
    const norm=hypot(dx,dz);
    if(abs(norm-.348)>.01)continue;
    const c=-dz/norm,s=dx/norm;
    const x=buf.getX(first)+dx*.135/norm,z=buf.getZ(first)+dz*.135/norm;
    const y=buf.getY(first),points=[];
    for(const i of indices.slice(j,j+14)){
      const u=buf.getX(i)-x,v=buf.getZ(i)-z;
      points.push([i,c*u+s*v,-s*u+c*v]);
      dirty.add(i);
    }
    const phase=j*2.39996/14,rate=.225+.038*sin(phase),a=8.7+2.1*cos(phase),b=4.2+sin(phase);
    birds.push(t=>{
      const q=t*rate+phase;
      const X=-1+a*cos(q)+x*.19,Z=side*(28+abs(z)*.12+b*sin(q));
      const dX=-a*sin(q),dZ=side*b*cos(q),speed=hypot(dX,dZ);
      const cosine=-dZ/speed,sine=dX/speed;
      const lift=.51*sin(.71*t+phase);
      const flap=.43*sin(8.7*t+phase)*Math.max(0,cos(.93*t+phase))+.08;
      for(const [i,u,v] of points){
        const span=abs(u),h=span>.65?flap:.152*span*2.31;
        buf.setXYZ(i,X+cosine*u-sine*v,y+lift+h-.185*u*side,Z+sine*u+cosine*v);
      }
    });
  }
  return birds;
}

export function port(field){
  const clock={value:0},waves=[],boats=sailboats(),updates=[],birds=[];
  field.traverse(mesh=>{
    if(!mesh.isMesh)return;
    const name=mesh.material?.name;
    if(sea.has(name))shimmer(mesh,clock);
    if(foam.includes(name)){
      mesh.castShadow=false;
      waves.push([mesh,foam.indexOf(name)]);
    }
    if(!hull.has(name))return;
    const buf=mesh.geometry.attributes.position,dirty=changes(buf);
    if(name==='FFFFF9')birds.push(...gulls(buf,dirty));
    for(let i=0;i<buf.count;i++){
      if(abs(buf.getZ(i))<11||abs(buf.getX(i))>9)continue;
      for(const boat of boats)if(boat.add(buf,i)){dirty.add(i);break}
    }
    updates.push(dirty);
  });
  return ms=>{
    const t=clock.value=ms*.001;
    for(const [obj,k] of waves){
      obj.position.x=.35*sin(t*.71+k*1.33);
      obj.position.z=.19*cos(t*.62+k*.9);
    }
    for(const boat of boats)boat.tick(t);
    for(const bird of birds)bird(t);
    for(const dirty of updates)dirty.flush();
  };
}
