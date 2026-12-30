// Brouillard de guerre (notes de conception §5) : voile appliqué en « material_overlay » sur les
// modèles qui gardent leurs matériaux d'origine (cartes de combat, ruines, bâtiments).
// Le sol et le décor du monde l'intègrent directement (world_ground, world_prop).
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

uniform float explored_alpha : hint_range(0.0, 1.0) = 0.55;

// Terrain de combat : au-delà de ce rayon (en cases), on ne joue plus, et tout se fond dans la nuit. 0 : pas de terrain.
uniform float play_radius = 0.0;
uniform float night_depth = 6.0;

// Grands repères : le voile s'arrête à cette hauteur, leur cime se voit de partout. 0 : il couvre tout.
uniform float clear_above = 0.0;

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
	if (play_radius > 0.0) {
		// Distance en cases, comme HexCoord.DistanceTo, mais continue.
		vec2 xz = (world_to_grid * vec4(world_position, 1.0)).xz;
		float q = (sqrt(3.0) / 3.0 * xz.x - 1.0 / 3.0 * xz.y) / hex_radius;
		float r = (2.0 / 3.0 * xz.y) / hex_radius;
		float beyond = max(max(abs(q), abs(r)), abs(q + r)) - play_radius;
		// La case elle-même (arrondi hexagonal) : la limite suit le bord des cases.
		vec3 cube = vec3(q, r, -q - r);
		vec3 near = round(cube);
		vec3 off = abs(near - cube);
		if (off.x > off.y && off.x > off.z) {
			near.x = -near.y - near.z;
		} else if (off.y > off.z) {
			near.y = -near.x - near.z;
		} else {
			near.z = -near.x - near.y;
		}
		float cell = max(max(abs(near.x), abs(near.y)), abs(near.z));
		float night = step(play_radius + 0.5, cell) * mix(0.80, 0.985, clamp((beyond - 0.5) / night_depth, 0.0, 1.0));
		ALBEDO = mix(ALBEDO, vec3(0.006, 0.010, 0.022), night);
		alpha = max(alpha, night);
	}
	if (clear_above > 0.0) {
		alpha *= 1.0 - smoothstep(clear_above * 0.35, clear_above, world_position.y);
	}
	ALPHA = alpha;
}
