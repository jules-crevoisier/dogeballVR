// Manche de la combinaison (prototype Lancer VR) : opaque au poignet, effacée vers l'avant-bras.
// UV.y du CylinderMesh : 0 en haut (avant-bras), 1 en bas (poignet).
shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_always;

uniform vec3 couleur : source_color = vec3(0.075, 0.08, 0.09);
uniform vec3 lisere : source_color = vec3(0.25, 0.9, 1.0);

void fragment() {
	float v = UV.y;
	// L'intérieur de la manche (vu par l'ouverture) reste sombre : on devine le bras, pas un couvercle éclairé.
	ALBEDO = FRONT_FACING ? couleur : couleur * 0.5;
	METALLIC = 0.35;
	ROUGHNESS = 0.5;
	// Fin liseré lumineux, comme les bandes des combinaisons EVA.
	float l = smoothstep(0.025, 0.0, abs(v - 0.72));
	EMISSION = FRONT_FACING ? lisere * l * 1.4 : vec3(0.0);
	ALPHA = smoothstep(0.0, 0.55, v);
}
