shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
uniform float charge=1.;
uniform float clock=0.;
uniform bool soft=false;
varying float facing;
void vertex(){
    // Bande souple sur les épaules, coupée en quatre rubans. Une seule surface.
    float a=atan(VERTEX.x,VERTEX.z);
    VERTEX.y+=.037*sin(a*2.+clock*3.)+.026*cos(a+clock*2.);
    facing=dot(normalize((MODELVIEW_NORMAL_MATRIX*NORMAL)),normalize(-(MODELVIEW_MATRIX*vec4(VERTEX,1.)).xyz));
}
float ribbon(float y,float mid,float wide,float aa){
    return 1.-smoothstep(wide,wide+aa,abs(y-mid));
}
void fragment(){
    vec2 p=UV;
    float x=fract(p.x*3.+clock*.43);
    float y=(p.y-.5)+.2*(x-.5);
    float aa=clamp(fwidth(p.y)*.65,.008,.072);
    float start=smoothstep(.04,.065,x);
    float broken=1.-smoothstep(.65,.86,x+.28*y);
    float metal=ribbon(y,.01,.063,aa)*start*broken;
    float line=ribbon(y,.143,.012,aa)*step(.2,x)*step(x,.94);
    float stitch=ribbon(y,-.161,.046,aa)*smoothstep(.35,.68,fract(x*17.+y*4.))*start*broken;
    float drain=step(1.-charge,x);
    float arc=sin(p.x*157.08+clock*7.)*.067+sin(p.x*94.248-clock*5.)*.069;
    float spark=ribbon(y,arc-.047,.012,aa)*smoothstep(.27,.58,x)*(1.-smoothstep(.8,1.,x));
    float tooth=step(.16,x)*step(x,.238)*ribbon(y,.01,.13,aa);
    vec3 coal=vec3(.052,.026,.008);
    vec3 copper=vec3(1.,.352,.011);
    vec3 glow=vec3(1.37,1.04,.36);
    vec3 base=mix(coal,copper,.21+.79*drain);
    ALBEDO=mix(base,glow,max(max(spark*.91,tooth),.84*line));
    ALPHA=max(max(metal,line),max(max(stitch*drain,spark),tooth))*smoothstep(.0,.13,charge)*
          mix(.36,.98,smoothstep(-.04,.13,facing))*(soft?.67:1.);
}
