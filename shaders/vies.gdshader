shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled;
uniform bool glass=false;
uniform bool full=false;
uniform float ratio=1.;
uniform vec3 accent:source_color;
uniform vec3 paper:source_color=vec3(.957,.961,.969);
uniform vec3 mist:source_color=vec3(.886,.91,.941);
uniform vec3 slate:source_color=vec3(.165,.18,.208);
void fragment(){
    vec2 p=UV-.5;
    float aa=max(.001,fwidth(p.y)*.65);
    if(glass){
        vec2 q=abs(p*vec2(ratio,1.))-vec2(ratio*.5-.315,.185);
        float d=length(max(q,vec2(0.)))+min(max(q.x,q.y),0.)-.215;
        float edge=1.-smoothstep(-aa,aa,d-.036);
        float pane=1.-smoothstep(-aa,aa,d);
        float shadow=1.-smoothstep(-aa,aa,d-.065);
        vec3 surface=mix(paper,mist,UV.y);
        float glint=1.-smoothstep(.0,.44,abs(p.x+p.y*.23+.28));
        ALBEDO=mix(mix(slate,vec3(1.),edge),surface,pane);
        ALPHA=mix(mix(.26*shadow,.89,edge),.74+.12*glint,pane);
    }else{
        // Les deux lobes circulaires sont tangents aux diagonales du cœur.
        vec2 q=vec2(abs(p.x),.388-p.y);
        float d;
        if(q.x+q.y>.728){
            d=length(q-vec2(.182,.546))-.25739;
        }else{
            float notch=length(q-vec2(0.,.728));
            float tip=length(q-.5*max(q.x+q.y,0.));
            d=min(notch,tip)*sign(q.x-q.y);
        }
        float icon=1.-smoothstep(-aa,aa,d+.015);
        float inner=1.-smoothstep(-aa,aa,d+.071);
        vec3 pigment=mix(accent,vec3(1.),.13*(1.-UV.y));
        ALBEDO=full?mix(mix(slate,accent,.32),pigment,icon):slate;
        ALPHA=full?1.-smoothstep(-aa,aa,d-.016):.62*icon*(1.-inner);
    }
}
