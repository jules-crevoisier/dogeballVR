shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
uniform float length_m;
uniform float travel;
uniform bool stop;
uniform vec3 teal:source_color=vec3(.231,.698,.722);
uniform vec3 amber:source_color=vec3(.902,.604,.271);
uniform vec3 pearl:source_color=vec3(.957,.961,.969);
uniform vec3 slate:source_color=vec3(.165,.18,.208);
void fragment(){
    float x=UV.x;
    float y=abs(UV.y);
    float meters=x*length_m;
    float aa=max(fwidth(y)*.63,.012);
    float dash=abs(fract(meters*1.65-travel*1.2+y*.18)-.5);
    float marks=1.-smoothstep(.075,.097,dash);
    float tip=stop?smoothstep(.72,.93,x):0.;
    float width=.143+.43*marks+.12*tip;
    float center=1.-smoothstep(width-aa,width+aa,y);
    float rim=1.-smoothstep(width+.133-aa,width+.133+aa,y);
    float shadow=1.-smoothstep(width+.286-aa,width+.286+aa,y);
    vec3 hue=mix(teal,amber,tip);
    ALBEDO=mix(mix(slate,pearl,rim),hue,center);
    float cut=stop?1.:1.-smoothstep(.88,1.,x);
    ALPHA=max(.39*shadow,rim*(.72+.26*marks))*smoothstep(.025,.19,meters)*cut;
}
