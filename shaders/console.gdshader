shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
uniform vec3 ink : source_color=vec3(.01,.02,.05);
uniform vec3 accent : source_color=vec3(.62,.85,.05);
uniform float mode = 0.;
uniform float active=0.;
uniform float ratio=2.5;
void fragment(){
    vec2 p=vec2(UV.x*ratio,UV.y);
    float d=min(p.x+1.-p.y,ratio-p.x+p.y);
    float cut=.094;
    if(d<cut)discard;
    vec3 base=ink*(.77+.34*(1.-UV.y)+.24*UV.x);
    float edge=min(min(p.x,ratio-p.x),min(p.y,1.-p.y));
    vec3 c=base;
    if(mode<.5){
        c+=vec3(.018,.035,.05)*smoothstep(.24,.91,UV.x)*.5;
        if(edge<.002 || d<cut+.003)c=accent*.55;
        if(p.y<.008 && UV.x<.19)c=accent;
        if(p.y>.99 && UV.x>.81)c=accent;
    }else{
        float h=mode>1.5 ? 1.:active;
        c=mix(base,accent,h);
        if(edge<.009 || d<cut+.01)c=mix(accent*.28,accent,h);
        if(p.x<.026)c=accent;
        if(UV.x>.77 && fract((p.x+.35*p.y)*8.)>.62)c*=.932;
        if(active>.5 && mode>1.5)c=mix(c,vec3(1.),.36);
    }
    ALBEDO=c;
}
