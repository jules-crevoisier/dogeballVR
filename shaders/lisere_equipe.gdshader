// Deuxième passe des coques de robot : liseré émissif aux couleurs d'équipe sur le contour (fresnel).
// Additif, non éclairé, sans écriture de profondeur : le robot se détache du décor même dans l'ombre.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled, fog_disabled;

uniform vec3 couleur : source_color = vec3(1.0, 0.5, 0.1);
uniform float force = 0.6;
uniform float puissance = 3.0;

void fragment() {
	float f = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), puissance);
	ALBEDO = couleur * f * force;
}
