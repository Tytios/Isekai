// Nappes de brume au-dessus des terres inconnues : elles avalent peu à peu les arbres de la lisière.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

uniform float density = 0.6;

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float seen = fog_seen(world_position);
	vec2 drift = world_position.xz * 0.07 + vec2(TIME * 0.035, TIME * 0.02) + world_position.y;
	float cloud = fog_noise(drift) * 0.6 + fog_noise(drift * 2.7 + 11.0) * 0.4;
	float unknown = 1.0 - smoothstep(0.08, 0.62, seen + (cloud - 0.5) * 0.35);
	ALBEDO = mist_color * (0.85 + 0.5 * cloud);
	ALPHA = unknown * density * smoothstep(0.1, 0.6, cloud + 0.25);
}
