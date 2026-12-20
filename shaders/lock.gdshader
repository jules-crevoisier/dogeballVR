shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled;
uniform vec3 accent : source_color;
uniform float progress;
uniform bool blocked;

void fragment() {
    vec2 p = UV - 0.5;
    float r = length(p);
    float aa = max(fwidth(r),.001);
    float a = fract(atan(p.y,p.x)/6.2831853+.25);
    float band = abs(r-.414);
    float gap = min(abs(p.x),abs(p.y));
    float arc = max(band-.019,.095-gap);
    float tick = max(abs(r-.352)-.046,gap-.011);
    float charge = max(abs(r-.465)-.009,(a-progress)*.5);
    float cross_mark = max(abs(abs(p.x)-abs(p.y))-.019,r-.15);
    float dist = min(min(arc,tick),charge);
    if(blocked) dist = min(dist,cross_mark);
    ALBEDO = mix(accent,vec3(.007,.017,.041),smoothstep(-aa,aa,dist));
    ALPHA = 1.-smoothstep(.007-aa,.007+aa,dist);
}
