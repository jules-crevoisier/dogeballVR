shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled;
uniform float age=0.;
uniform bool knockout=false;
uniform float strength=1.;
uniform vec3 chalk:source_color=vec3(.98,.995,1.);
uniform vec3 amber:source_color=vec3(1.,.668,.228);
uniform vec3 graphite:source_color=vec3(.072,.103,.145);

void fragment(){
    vec2 p=abs(UV-.5);
    // Quatre éclats obliques. Le centre reste ouvert sur la balle.
    float along=(p.x+p.y)*.707107;
    float across=abs(p.x-p.y)*.707107;
    float speed=1.-smoothstep(0.,.26,age);
    float r=along-.072*speed-.04*smoothstep(.55,1.,age);
    float blade=max(abs(r-.213)-.093,across-(.017+.055*(r-.11)));
    if(knockout) blade=min(blade,max(abs(r-.390)-.043,across-.025));
    float aa=max(fwidth(r)*.53,.002);
    float border=1.-smoothstep(.013-aa,.013+aa,blade);
    float core=1.-smoothstep(-aa,aa,blade);
    ALBEDO=mix(graphite,knockout?amber:chalk,core);
    ALPHA=border*(1.-smoothstep(.48,1.,age))*strength;
}
