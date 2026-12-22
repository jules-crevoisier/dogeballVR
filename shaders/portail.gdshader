shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
uniform bool down=false;
uniform bool soft=false;
uniform float charge=0.;
uniform float clock=0.;
uniform float pulse=0.;
uniform bool busy=false;
varying float facing;
varying float dist;
void vertex(){
    vec3 pos=(MODELVIEW_MATRIX*vec4(VERTEX,1.)).xyz;
    facing=dot(normalize(MODELVIEW_NORMAL_MATRIX*NORMAL),normalize(-pos));
    dist=length(pos);
}
float stroke(float v,float w,float aa){return 1.-smoothstep(w,w+aa,abs(v));}
void fragment(){
    float x=UV.x;
    float y=1.-UV.y;
    float t=soft?0.:clock*(down?-1.:1.);
    float edge=max(.008,fwidth(y));
    float position=(down?1.-y:y);
    float bands=fract(3.*position-.67*t);
    float q=abs(fract(x*9.)-.5);
    float angle=position+.098*q;
    float mark=stroke(fract(4.*angle-.72*t)-.5,.039,.037)*(1.-smoothstep(.17,.25,q));
    float thread=stroke(q-.458,.009,.014);
    float open=1.-smoothstep(.056,.25+charge*.59+pulse*.77,y);
    float bloom=exp(-19.*y);
    float line=stroke(y,.013,edge)+.68*stroke(y-.061,.004,edge);
    float front=stroke(y-abs(charge)*.76,.013,edge);
    vec3 amber=vec3(1.,.452,.026);
    vec3 ink=busy?vec3(1.,.062,.019):amber;
    float dashes=step(.51,fract(26.*x+.25))*stroke(y-.039,.014,edge);
    float sparks=step(.86,fract(x*43.+.18))*stroke(bands-.65,.072,.054);
    float mask=clamp(bloom*.56+line+.92*dashes+mark+.215*thread+.27*sparks+.72*front,0.,1.);
    float pass=1.-smoothstep(.017,.19,abs(position-(1.-pulse)));
    float enter=mix(.22,.96,smoothstep(-.01,.31,facing));
    ALBEDO=mix(ink,vec3(1.13,.913,.581),clamp(dashes+front+mark*.56+pass,0.,1.));
    ALPHA=enter*(soft?.59:1.)*clamp(mask*open+pass*.68*pulse,0.,1.)*smoothstep(.62,1.42,dist);
}
