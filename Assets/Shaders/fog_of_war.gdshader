// Brouillard de guerre (notes de conception §5) : voile appliqué en « material_overlay » sur les
// modèles qui gardent leurs matériaux d'origine (cartes de combat, ruines, bâtiments).
// Le sol et le décor du monde l'intègrent directement (world_ground, world_prop).
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

uniform float explored_alpha : hint_range(0.0, 1.0) = 0.55;

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float seen = fog_seen(world_position);
	// 0 → opaque, 0,5 → voile d'exploration, 1 → transparent.
	float alpha = seen < 0.5
		? mix(1.0, explored_alpha, seen * 2.0)
		: mix(explored_alpha, 0.0, (seen - 0.5) * 2.0);
	ALBEDO = mist_color * mix(1.0, 0.55, clamp(seen * 2.0, 0.0, 1.0));
	ALPHA = alpha;
}
