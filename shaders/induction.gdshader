shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
uniform int family;
uniform vec3 tone : source_color;
instance uniform vec4 motion_state : instance_index(0);
varying float eye;
void vertex() {
    float t=motion_state.x;
    float a=family==2 ? t*.78 : (family==0 ? .43*t : 0.);
    float c=cos(a),s=sin(a);
    mat2 rot=mat2(vec2(c,s),vec2(-s,c));
    VERTEX.xz=rot*VERTEX.xz;
    NORMAL.xz=rot*NORMAL.xz;
    VERTEX*=.91+.095*motion_state.y+.045*motion_state.z;
    eye=length((MODELVIEW_MATRIX*vec4(VERTEX,1.)).xyz);
}
void fragment(){
    float k=motion_state.y;
    bool filament=UV.y>3.;
    float row=mod(UV.y,4.);
    float signum=abs(row-1.)<.1 ? -1. : 1.;
    float phase=fract(UV.x-motion_state.x*.157*signum+row*.337);
    float ray=clamp(abs(dot(NORMAL,VIEW)),0.,1.);
    float shine=ray*ray*ray*ray;
    float line=shine*shine;
    line*=line;
    float live=.24+.76*smoothstep(.05,.94,phase);
    float blade=smoothstep(.52,.98,phase)*(1.-smoothstep(.945,1.,phase));
    if (family==1) {
        float slice=fract(phase*6.);
        live=(.54+blade)*smoothstep(.02,.09,slice)*(1.-smoothstep(.76,.83,slice));
        blade=1.-smoothstep(.03,.068,abs(slice-.74));
    } else if (family==2) {
        live=(.52+.48*cos(phase*12.566))*sin(UV.x*PI);
        blade=.53*live;
    }
    vec3 tip=family==1 ? vec3(1.,.57,.14) : vec3(1.,.91,.73);
    if (filament) {
        ALBEDO=mix(tone,tip,.27+blade*.43);
        ALPHA=(.11+.51*ray)*live*k;
    } else {
        ALBEDO=mix(tone*1.54,tip*1.42,line*(.23+blade*.77));
        ALPHA=clamp((.21*ray+line)*live*k*.8,0.,.88);
    }
    ALPHA*=smoothstep(.14,.31,eye);
}
