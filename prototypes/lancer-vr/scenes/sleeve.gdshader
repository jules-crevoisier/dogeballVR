// Manchette de la combinaison (prototype Lancer VR) : courte et opaque au poignet, intérieur plus sombre.
// UV.y du CylinderMesh : 0 en haut (côté avant-bras), 1 en bas (côté main).
shader_type spatial;
render_mode cull_disabled;

uniform vec3 couleur : source_color = vec3(0.075, 0.08, 0.09);
uniform vec3 lisere : source_color = vec3(0.25, 0.9, 1.0);

void fragment() {
	// Vu par l'ouverture, l'intérieur reste sombre (pas un couvercle éclairé).
	ALBEDO = FRONT_FACING ? couleur : couleur * 0.4;
	METALLIC = 0.35;
	ROUGHNESS = 0.45;
	// Fin liseré lumineux près du bord, comme les bandes des combinaisons EVA.
	float l = smoothstep(0.06, 0.0, abs(UV.y - 0.12));
	EMISSION = FRONT_FACING ? lisere * l * 1.2 : vec3(0.0);
}
