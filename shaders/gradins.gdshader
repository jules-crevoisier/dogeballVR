shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;

// x : temps depuis le point, y : tribune qui le marque, z : ampleur de la ola.
uniform vec3 wave = vec3(3.0,0.0,0.0);
varying vec3 paint;
varying vec2 visor;

void vertex() {
    vec4 fan = INSTANCE_CUSTOM;
    vec3 seat = MODEL_MATRIX[3].xyz;
    float phase = fan.g*6.283;
    float move = sin(TIME*2.7 + phase + seat.z*.44);
    float t = wave.x - (seat.z+13.)*.018 - fan.g*.17;
    float strength = wave.z * mix(1.,.23,abs(wave.y-fan.a));
    float jump = smoothstep(0.,.24,t)*(1.-smoothstep(.41,1.71,t))*strength;
    float weight = smoothstep(.0,.28,VERTEX.y);
    float paw = abs(UV.y)>0.5 && UV.y<1.5 ? 1.0 : 0.0;
    float hat = step(1.5,UV.y)*(1.-step(2.5,UV.y));
    visor = vec2(hat*VERTEX.z, VERTEX.y);
    // Chaque mitaine pivote près du flanc. La base du gant suit la manche.
    float wrist = smoothstep(-.02,.15,VERTEX.z)*paw;
    float sway = .018*move + .016*sin(TIME*1.6+fan.r*6.);
    VERTEX.x += sway*weight;
    VERTEX.y += (.014*move+(.117 + .034*sin(t*16.))*jump) * weight;
    VERTEX.y += wrist * (.027*move + .032*fan.b + jump*(.184+.039*sin(t*16.+UV.y)));
    VERTEX.x += UV.y*wrist*jump*.066;
    VERTEX.z -= wrist*jump*.062;
    if (UV.x<-.5) {
        float blink=1.-smoothstep(.0,.02,abs(fract(TIME*.19+fan.r)-.5));
        VERTEX.y -= (visor.y-.367)*(.92*blink+.28*jump);
    }
    vec3 team = mix(vec3(1.,.135,.018),vec3(.034,.256,.96),fan.a);
    vec3 cloth = mix(team,vec3(.052,.073,.12),step(.74,fan.r));
    cloth = mix(cloth,vec3(.97,.82,.67),1.-step(.16,fan.r));
    vec3 base = COLOR.rgb * mix(vec3(1.),cloth,clamp(UV.x,0.,1.));
    float rise = smoothstep(.0,.61,VERTEX.y);
    vec3 light = mix(vec3(.32,.33,.41),vec3(.87,.86,.96),rise);
    light += vec3(.32,.1,.036)*(1.-fan.a)*rise;
    vec3 c = base*light*(.66+.48*fan.b+jump*.41);
    if (UV.x<-.5) c = vec3(.65,1.04,1.08) + jump*team;
    float air = .52*smoothstep(3.,22.,distance(CAMERA_POSITION_WORLD,seat));
    vec3 haze = mix(vec3(.35,.15,.07),vec3(.04,.081,.17),fan.a);
    paint = mix(c,haze,air);
    if (UV.y>2.5) visor.x=-.5;
}

void fragment() {
    vec3 out_color=paint;
    if (visor.x>.086) {
        float frame = 1.-smoothstep(.095,.111,visor.x);
        out_color = mix(out_color,vec3(.67,.64,.56),frame*.54);
        float glint=smoothstep(.35,.47,visor.y);
        out_color += vec3(.022,.048,.095)*glint;
    }
    if (visor.x<-.4) {
        float trim = 1.-smoothstep(.009,.013,abs(visor.y-.146));
        out_color = mix(out_color,vec3(.79,.71,.63),trim*.71);
        out_color *= 1.-.56*smoothstep(.173,.186,visor.y);
    }
    ALBEDO=out_color;
}
