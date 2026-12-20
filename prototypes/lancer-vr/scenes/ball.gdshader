// Ballon : caoutchouc rouge orangé, coutures sombres (trois grands cercles), halo quand une main peut le prendre.
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec3 base_color : source_color = vec3(0.86, 0.16, 0.07);
uniform vec3 band_color : source_color = vec3(1.0, 0.72, 0.12);
uniform vec3 seam_color : source_color = vec3(0.10, 0.06, 0.05);
uniform vec3 glow_color : source_color = vec3(0.35, 0.95, 1.0);
uniform float highlight : hint_range(0.0, 1.0) = 0.0;

varying vec3 obj_n;

void vertex() {
	obj_n = normalize(VERTEX);
}

void fragment() {
	vec3 n = normalize(obj_n);
	// Coutures : trois grands cercles perpendiculaires.
	float s = min(min(abs(n.x), abs(n.y)), abs(n.z));
	float seam = 1.0 - smoothstep(0.018, 0.032, s);
	// Bande claire autour de l'équateur, entre deux coutures (repère visuel de la rotation).
	float band = smoothstep(0.36, 0.39, abs(n.y)) * (1.0 - smoothstep(0.50, 0.53, abs(n.y)));
	vec3 col = mix(base_color, band_color, band * 0.85);
	col = mix(col, seam_color, seam);
	ALBEDO = col;
	ROUGHNESS = mix(0.42, 0.8, seam);
	SPECULAR = 0.45;
	float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.5);
	EMISSION = glow_color * highlight * (0.25 + 1.6 * fres);
}
