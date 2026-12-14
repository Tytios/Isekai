// Brouillard de guerre (notes de conception §5) : appliqué en « material_overlay » sur le
// terrain et le décor. Une seule texture pour toute la zone (plus tard : une par chunk), un pixel
// par case, lue ici : aucun objet par case.
//
// Valeur du pixel (canal rouge) : 0 = jamais vue, 0,5 = déjà explorée, 1 = visible.
// Le filtrage linéaire de la texture, échantillonnée en coordonnées axiales, adoucit les bords
// du brouillard sans calcul supplémentaire.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;

uniform sampler2D fog_map : filter_linear, repeat_disable;
// Passage du monde au repère de la grille (si la grille est déplacée ou tournée).
uniform mat4 world_to_grid;
// Distance du centre d'une case à un sommet (HexLayout.CircumRadius).
uniform float hex_radius = 1.1547;
// La case (q, r) est au pixel (q + map_offset, r + map_offset) d'une texture de map_size pixels.
uniform vec2 map_offset = vec2(12.0);
uniform float map_size = 25.0;
uniform vec3 unexplored_color : source_color = vec3(0.016, 0.024, 0.055);
uniform vec3 explored_color : source_color = vec3(0.04, 0.07, 0.15);
uniform float explored_alpha : hint_range(0.0, 1.0) = 0.55;

varying vec3 grid_pos;

void vertex() {
	grid_pos = (world_to_grid * MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// Inverse des formules « pointe en haut » de HexLayout.HexToWorld.
	float q = (sqrt(3.0) / 3.0 * grid_pos.x - 1.0 / 3.0 * grid_pos.z) / hex_radius;
	float r = (2.0 / 3.0 * grid_pos.z) / hex_radius;
	vec2 uv = (vec2(q, r) + map_offset + 0.5) / map_size;
	float seen = texture(fog_map, uv).r;

	// 0 → opaque, 0,5 → voile d'exploration, 1 → transparent.
	float alpha = seen < 0.5
		? mix(1.0, explored_alpha, seen * 2.0)
		: mix(explored_alpha, 0.0, (seen - 0.5) * 2.0);
	ALBEDO = mix(unexplored_color, explored_color, clamp(seen * 2.0, 0.0, 1.0));
	ALPHA = alpha;
}
