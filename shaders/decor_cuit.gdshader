// Décor cuit du Quartier (texture non éclairée) dont le public bouge un peu.
// UV2.x : hauteur relative dans la silhouette (0 aux pieds, 1 en haut) ;
// UV2.y : 0 hors du public, sinon sorte (partie entière : 0 se balance, 1 sautille) + phase.
// Quelques opérations par sommet, aucune par pixel de plus qu'une matière non éclairée.
shader_type spatial;
render_mode unshaded, cull_back, shadows_disabled;

uniform sampler2D cuite : source_color, filter_linear_mipmap_anisotropic;
uniform float balancement = 0.07;   // m au sommet de la tête
uniform float saut = 0.06;          // m
uniform float cadence = 1.8;        // rad/s
uniform float liesse = 0.0;         // 0 calme -> 1 juste après un K.O.
uniform float liesse_gain = 2.5;

void vertex() {
	if (UV2.y > 0.0) {
		float sorte = floor(UV2.y);
		float phase = fract(UV2.y) * 6.2831853;
		float w = UV2.x;
		float gain = 1.0 + liesse * (liesse_gain - 1.0);
		float t = TIME * cadence * (0.8 + 0.4 * fract(phase * 3.7)) + phase;
		// les épaules se balancent, les pieds restent posés
		VERTEX.x += sin(t) * balancement * gain * w * w;
		// ceux qui sautillent, et tout le monde pendant la liesse
		float hop = max(sorte, liesse);
		VERTEX.y += max(0.0, sin(t * 2.0)) * saut * gain * hop;
	}
}

void fragment() {
	ALBEDO = texture(cuite, UV).rgb;
}
