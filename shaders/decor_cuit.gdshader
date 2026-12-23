// Décor cuit du Quartier (texture non éclairée) dont le public bouge un peu.
// UV2.x : hauteur relative dans la silhouette (0 aux pieds, 1 en haut) ;
// UV2.y : 0 hors du public, sinon sorte (partie entière : 0 se balance, 1 sautille) + phase.
// Quelques opérations par sommet ; par pixel, une texture et un mélange de couleur.
shader_type spatial;
render_mode unshaded, cull_back, shadows_disabled;

uniform sampler2D cuite : source_color, filter_linear_mipmap_anisotropic;
uniform float balancement = 0.09;   // m au sommet de la tête
uniform float saut = 0.05;          // m au calme
uniform float cadence = 1.8;        // rad/s
uniform float liesse = 0.0;         // 0 calme -> 1 juste après un K.O.
uniform float liesse_gain = 3.6;    // le saut monte à saut × liesse_gain au plus fort de la liesse
uniform float etirement = 0.1;      // écrasement-étirement des sauts (part de la hauteur)
uniform float public_sombre = 0.75; // le public passe derrière les joueurs : plus sombre…
uniform float public_gris = 0.2;    // …moins saturé…
uniform vec3 public_teinte : source_color = vec3(0.416, 0.333, 0.471); // …et tiré vers le violet du crépuscule
uniform float public_teinte_part = 0.06;
uniform float recul_gris = 0.0;     // façades et fond : désaturés…
uniform float recul_part = 0.0;     // …et tirés vers le mauve : le jeu passe devant le décor
uniform vec3 recul_teinte : source_color = vec3(0.478, 0.4, 0.565);
uniform float recul_contraste = 0.0; // façades et fond : écarts de luminosité resserrés vers un gris mauve moyen

varying float est_public;

void vertex() {
	est_public = step(0.001, UV2.y);
	if (UV2.y > 0.0) {
		float sorte = floor(UV2.y);
		float phase = fract(UV2.y) * 6.2831853;
		float w = UV2.x;
		float t = TIME * cadence * (0.8 + 0.4 * fract(phase * 3.7)) + phase;
		// les épaules se balancent, les pieds restent posés
		VERTEX.x += sin(t) * balancement * (1.0 + 0.6 * liesse) * w * w;
		// ceux qui sautillent, et tout le monde pendant la liesse : saut, étiré en l'air, écrasé à la réception
		float hop = max(sorte, liesse);
		float s = sin(t * 2.0);
		float h = saut * (1.0 + liesse * (liesse_gain - 1.0)) * hop;
		VERTEX.y += max(0.0, s) * h;
		VERTEX.y += w * s * etirement * hop * 1.2 * (0.5 + liesse);
	}
}

void fragment() {
	vec3 c = texture(cuite, UV).rgb;
	if (est_public > 0.5) {
		float l = dot(c, vec3(0.299, 0.587, 0.114));
		c = mix(c, vec3(l), public_gris);
		c = min(c, vec3(0.9));                     // pas de blanc pur dans le public
		c = mix(c, public_teinte, public_teinte_part) * public_sombre;
	} else if (recul_part + recul_gris + recul_contraste > 0.0) {
		float l = dot(c, vec3(0.299, 0.587, 0.114));
		c = mix(mix(c, vec3(l), recul_gris), recul_teinte * (0.6 + l), recul_part);
		c = mix(c, recul_teinte * 0.95, recul_contraste);
	}
	ALBEDO = c;
}
