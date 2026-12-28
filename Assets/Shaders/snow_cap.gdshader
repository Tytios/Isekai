// Neige posée sur les constructions : une seconde couche, dessinée par-dessus le modèle, et seulement là où il regarde le ciel.
// Le sol, les arbres et les rochers ont déjà la leur (world_ground, world_prop).
shader_type spatial;
render_mode cull_back, diffuse_burley, depth_draw_opaque;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float up = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y;
	float patches = fog_noise(world_position.xz * 0.9) * 0.6 + fog_noise(world_position.xz * 3.1) * 0.4;
	float snow = smoothstep(0.40, 0.62, up) * smoothstep(1.0 - snow_cover * 1.2, 1.12 - snow_cover * 1.05, patches + 0.10);
	// Comme les murs, elle se dissout quand la caméra la frôle.
	float dither = fract(52.9829189 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711056, 0.00583715))));
	if (snow < 0.5 || fog_seen(world_position) < 0.6 || smoothstep(2.0, 6.0, length(VERTEX)) < dither) {
		discard;
	}
	ALBEDO = vec3(0.35, 0.42, 0.55);
	ROUGHNESS = 1.0;
	SPECULAR = 0.2;
}
