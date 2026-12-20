uniform vec3 accent : source_color;
uniform float ratio = 2.5;
uniform float mode = 0.0;
uniform float active = 0.0;

float box_distance(vec2 p, vec2 size, float corner) {
    vec2 d = abs(p) - size + vec2(corner);
    return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0) - corner;
}

void fragment() {
    // Une unité = la hauteur locale, indépendamment du format et de la distance.
    vec2 p = (UV - vec2(.5)) * vec2(ratio, 1.);
    vec3 navy = vec3(.003, .009, .023);
    bool button = mode == 1. || mode == 2.;
    float shear = button ? .145 : 0.;
    p.x += shear * p.y;
    float radius = mode == 3. ? .49 : (button ? .125 : .065);
    float d = box_distance(p, vec2(.5 * ratio - shear * .5, .5), radius);
    float aa = max(fwidth(d), .001);
    float opacity = 1. - smoothstep(-aa, .0, d);
    vec3 color = navy + vec3(.008, .016, .03) * (1.-UV.y);
    if (mode == 5.) {
        // Voile dégradé local, transparent en périphérie.
        opacity = (1. - smoothstep(.17, .50, length(UV - .5))) * .93;
        color = navy;
    } else if (mode == 4.) {
        color = accent;
    } else if (mode == 0.) {
        opacity *= .995;
        color += vec3(.006, .012, .023) * UV.x;
        color = mix(color, vec3(.08,.14,.21), smoothstep(-.004 - aa,-.004, d));
    } else {
        bool bright = mode == 2. || active > .5;
        vec3 hue = active > .5 ? vec3(1.) : accent;
        float rim = smoothstep(-.015 - aa, -.015, d);
        color += vec3(.006, .012, .024) * UV.x;
        vec3 fill = hue * (.86 + .14 * (1. - UV.y));
        if (button) {
            float edge = smoothstep(.86, .98, UV.y);
            float stripe = step(.58, fract(p.x * 6.)) * smoothstep(.62, .99, UV.x);
            fill *= 1. - .32 * edge - .085 * stripe;
            color += accent * (.024 * stripe + .055 * (1.-UV.y) * (1.-UV.y));
        }
        color = bright ? mix(fill, hue, rim) : mix(color, mix(accent, vec3(.3),.69), rim * .77);
    }
    ALBEDO = color;
    ALPHA = opacity;
}
