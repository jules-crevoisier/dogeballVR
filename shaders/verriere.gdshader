shader_type sky;
// Verrière, couchant au sud-ouest. Couleurs linéaires.
float hash(vec2 p){
    vec3 f=fract(p.xyx*vec3(.1031,.103,.0973));
    f+=dot(f,f.yzx+33.33);
    return fract((f.x+f.y)*f.z);
}
float value_noise(vec2 p){
    vec2 i=floor(p);
    vec2 f=fract(p);
    f=f*f*(3.-2.*f);
    return mix(mix(hash(i),hash(i+vec2(1.,0.)),f.x),mix(hash(i+vec2(0.,1.)),hash(i+vec2(1.)),f.x),f.y);
}
void sky(){
    vec3 d=EYEDIR;
    float height=max(.0,d.y);
    vec3 sun=normalize(vec3(-.871,.417,-.26));
    float l=max(dot(d,sun),0.);
    float w=smoothstep(.03,1.,l);
    vec3 top=mix(vec3(.006,.026,.097),vec3(.026,.049,.153),w);
    vec3 low=mix(vec3(.179,.341,.64),vec3(.92,.398,.201),w);
    vec3 sky=mix(low,top,smoothstep(.01,.63,height));
    vec2 pos=vec2(4.5,11.)*d.xz/(max(d.y,.02)+.15);
    float cover=value_noise(pos)*.58+value_noise(pos*2.97)*.26+value_noise(pos*6.86)*.16;
    float clouds=smoothstep(.43,.76,cover)*(1.-smoothstep(.48,.98,height));
    sky+=mix(vec3(.021,.071,.18),vec3(.68,.283,.168),w*w)*clouds;
    sky+=vec3(.91,.42,.163)*(pow(l,13.)*.65+pow(l,93.)*.88+pow(l,438.)*.92);
    sky+=vec3(1.,.88,.59)*smoothstep(.99915,.99955,l);
    COLOR=sky;
}
