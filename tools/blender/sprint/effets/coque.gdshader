shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, fog_disabled, shadows_disabled;
uniform vec3 tint = vec3(1.,.095,.049);
uniform float charge;
uniform float impact;
uniform float clock;
void fragment() {
    float rim = 1.-abs(dot(NORMAL, VIEW));
    float glow = rim*rim;
    float corrugation = sin(NORMAL.x*15.+NORMAL.y*11.+clock*8.)*.3 + cos(NORMAL.y*18.-clock*4.)*.4;
    float resonance = rim + .15*corrugation;
    float arc = exp2(-abs(resonance-.56)*54.);
    float lip = smoothstep(.78,.97,rim);
    ALBEDO = tint*charge*(glow*.38 + lip*.41) +
        vec3(.29,.25,.37)*impact*(.021 + glow*.27 + lip*.65 + arc*.59);
    ALPHA = smoothstep(.075,.32,-VERTEX.z);
}
