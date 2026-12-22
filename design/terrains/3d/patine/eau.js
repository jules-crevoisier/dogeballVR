// Variation des filets d'eau et de l'écume sur les quatre vannes.
const courant=`
if (activeWater>.5) {
 vec3 p=rivage;
 bool fall=p.y>-6.34 && p.z< -8.13;
 vec2 coord=fall?vec2(p.x*.61,(p.y+secondes*4.3)*.035):p.xz*vec2(.093,.17)+vec2(.02,.012)*secondes;
 float large=texture2D(sourceEau,coord).r-.5;
 float vague=texture2D(sourceEau,coord*vec2(.42,.79)+vec2(.12*large,.19*large)+vec2(0.,.061)*secondes).r-.5;
 float blanc=clamp(.19+vague*1.11+.77*large,0.,1.);
 if(fall){
    float air=1.-smoothstep(-6.43,.2,p.y);
    float ecume=smoothstep(.04,.44,blanc+air*.29);
    vec3 surface=mix(vec3(.015,.39,.45),vec3(.62,.95,.94),clamp(.17+ecume*.62+large+.36*air,0.,1.));
    diffuseColor.rgb=mix(diffuseColor.rgb,surface,.78);
    totalEmissiveRadiance*=.55+.45*blanc;
 } else {
    vec3 regard=normalize(cameraPosition-p);
    float horizon=pow(1.-clamp(regard.y,0.,1.),3.);
    vec3 lit=vec3(.023,.16,.206)*(1.+large*.42+vague*.28);
    float reflets=smoothstep(.49,.85,blanc);
    diffuseColor.rgb=mix(diffuseColor.rgb,lit,.60)+horizon*vec3(.17,.21,.23)+.14*reflets;
 }
}
`;
export function ruissellement(field,texture,actif){
 const time={value:0},done=new Set();
 field.traverse(mesh=>{
  if(!mesh.isMesh||!['Lagune','Lac','Écume','Vague'].includes(mesh.material.name)||done.has(mesh.material))return;
  done.add(mesh.material);
  mesh.material.customProgramCacheKey=()=>'eau-vanne';
  mesh.material.onBeforeCompile=shader=>{
   Object.assign(shader.uniforms,{sourceEau:{value:texture},secondes:time,activeWater:actif});
   shader.vertexShader='varying vec3 rivage;\n'+shader.vertexShader.replace('#include <begin_vertex>','#include <begin_vertex>\nrivage=position;');
   shader.fragmentShader='varying vec3 rivage;uniform float secondes,activeWater;uniform sampler2D sourceEau;\n'+shader.fragmentShader.replace('#include <color_fragment>','#include <color_fragment>\n'+courant);
  };
 });
 return ms=>{time.value=ms*.001};
}
