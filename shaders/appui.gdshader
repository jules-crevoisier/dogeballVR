shader_type spatial;
render_mode unshaded, cull_back, depth_draw_never, fog_disabled;
uniform bool sole=false;
uniform float lift=0.;
void fragment(){
    vec2 d=(UV-.5)*2.;
    ALBEDO=vec3(.001,.002,.006);
    if(sole){
        vec2 q=vec2(d.x,max(0.,abs(d.y)-.414)*1.76);
        float occlusion=1.-smoothstep(.056,.675+lift*.1,dot(q,q));
        ALPHA=(.796-.716*lift)*occlusion;
    }else{
        ALPHA=.533*(1.-smoothstep(.0,.97,dot(d,d)));
    }
}
