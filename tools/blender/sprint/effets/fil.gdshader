shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_add, fog_disabled, shadows_disabled;

// Le maillage arrive déjà avec ses sections fermées en volume. Ce shader
// colore sa surface et son halo. Aucune orientation de sommet vers la caméra.
uniform vec3 whitepoint = vec3(.22,.136,.092);
varying float energy;
varying float near_fade;

void vertex() {
    vec3 point = (MODELVIEW_MATRIX * vec4(VERTEX, 1.)).xyz;
    energy = UV2.y;
    near_fade = smoothstep(.075,.35,-point.z);
}

void fragment() {
    float z = abs(dot(normalize(NORMAL), VIEW));
    float z2 = z*z;
    vec3 tint = COLOR.rgb;
    float mode = COLOR.a;
    vec3 result;
    if (mode > .35 && mode < .6) {
        result = tint*z2*z2*z2*z2*.48;
    } else if (mode > .15 && mode < .35) {
        float wisp = .59+.41*cos(UV.x*38.+z*8.);
        result = tint*(.095+.094*wisp)*z2*z2;
    } else if (mode > .8 && mode < .96) {
        result = tint*.36*z2*z2;
    } else if (UV.y<.5) {
        result = (tint*.51+whitepoint)*(.64+.46*z2);
    } else {
        result = tint*.22*(.026+.974*z2*z2*z2);
    }
    ALBEDO = result*energy;
    ALPHA = near_fade;
}
