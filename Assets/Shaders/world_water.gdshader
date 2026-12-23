// Eau du monde : nappe sombre, vaguelettes en facettes, liseré d'écume près des berges.
shader_type spatial;
render_mode cull_back, diffuse_burley, shadows_disabled;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
uniform vec3 shallow : source_color = vec3(0.10, 0.27, 0.30);
uniform vec3 deep : source_color = vec3(0.02, 0.07, 0.12);

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	VERTEX.y += (sin(TIME * 0.9 + world_position.x * 0.7) + sin(TIME * 1.3 + world_position.z * 0.9 + world_position.x * 0.3)) * 0.05;
	world_position.y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

void fragment() {
	float raw = texture(depth_texture, SCREEN_UV).r;
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	float thickness = max(0.0, VERTEX.z - behind.z / behind.w);
	// Normale de la facette, pour des reflets francs.
	NORMAL = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
	vec3 albedo = mix(shallow, deep, clamp(thickness * 0.45, 0.0, 1.0));
	float foam = 1.0 - smoothstep(0.05, 0.35 + 0.15 * sin(TIME * 1.1 + world_position.x), thickness);
	albedo = mix(albedo, vec3(0.45, 0.52, 0.55), foam * 0.5);
	vec3 emission = vec3(0.0);
	float seen = fog_seen(world_position);
	fog_apply(seen, albedo, emission);
	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = mix(1.0, 0.12, smoothstep(0.5, 0.9, seen));
	SPECULAR = 0.5 * smoothstep(0.3, 0.9, seen);
	ALPHA = mix(1.0, clamp(0.45 + thickness * 0.5, 0.0, 0.96), smoothstep(0.1, 0.5, seen));
}
