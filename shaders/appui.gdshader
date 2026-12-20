shader_type spatial;
render_mode unshaded, cull_back, depth_draw_never, fog_disabled;
void fragment(){
    vec2 d=(UV-.5)*2.;
    ALBEDO=vec3(.001,.002,.006);
    ALPHA=.67*(1.-smoothstep(.0,.97,dot(d,d)));
}
