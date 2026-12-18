// Sol de la salle : béton gris bleu, terrain de dodgeball tracé (lignes lumineuses fines), quadrillage discret.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec3 base_color : source_color = vec3(0.13, 0.145, 0.17);
uniform vec3 line_color : source_color = vec3(0.35, 0.92, 1.0);
uniform vec3 mid_color : source_color = vec3(1.0, 0.62, 0.25);
uniform vec2 court_min = vec2(-3.5, -9.0);
uniform vec2 court_max = vec2(3.5, 2.0);
uniform float mid_z = -3.0;

varying vec3 wpos;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float line(float d, float w) {
	float fw = fwidth(d) * 1.5;
	return 1.0 - smoothstep(w - fw, w + fw, abs(d));
}

void fragment() {
	vec2 p = wpos.xz;
	// Quadrillage d'un mètre, très léger : il aide à juger les distances.
	vec2 g = abs(fract(p) - 0.5);
	float grid = line(0.5 - max(g.x, g.y), 0.006) * 0.12;
	// Variation douce du béton.
	float n = sin(p.x * 1.7 + sin(p.y * 1.3)) * sin(p.y * 2.1 + p.x * 0.4);
	vec3 col = base_color * (0.94 + 0.06 * n);
	// Limites du terrain et ligne du milieu.
	float inside = step(court_min.x, p.x) * step(p.x, court_max.x) * step(court_min.y, p.y) * step(p.y, court_max.y);
	float border = max(max(line(p.x - court_min.x, 0.025), line(p.x - court_max.x, 0.025)) * step(court_min.y, p.y) * step(p.y, court_max.y),
	                   max(line(p.y - court_min.y, 0.025), line(p.y - court_max.y, 0.025)) * step(court_min.x, p.x) * step(p.x, court_max.x));
	float mid = line(p.y - mid_z, 0.03) * step(court_min.x, p.x) * step(p.x, court_max.x);
	col = mix(col, col * 1.12, inside * 0.5);
	col = mix(col, vec3(0.42), grid);
	col = mix(col, line_color, border * 0.9);
	col = mix(col, mid_color, mid * 0.9);
	ALBEDO = col;
	ROUGHNESS = 0.55 - 0.15 * inside;
	SPECULAR = 0.4;
	EMISSION = line_color * border * 0.6 + mid_color * mid * 0.6;
}
