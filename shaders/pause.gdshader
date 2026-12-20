shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled, depth_test_disabled, depth_draw_never;
uniform vec3 accent:source_color;
void fragment(){
    vec2 p=UV*vec2(1.58,1.);
    float d=min(p.x+1.-p.y,1.58-p.x+p.y);
    if(d<.094) discard;
    ALBEDO=mix(vec3(.002,.006,.014),vec3(.016,.039,.061),UV.x*.65+UV.y*.35);
    if(p.y<.006 || p.y>.994 || d<.098)ALBEDO=accent;
    ALPHA=.974;
}
