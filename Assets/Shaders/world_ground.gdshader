// Sol continu du monde : couleurs par sommet (herbe, terre, roche, berge), facettes nettes.
shader_type spatial;
render_mode cull_back, diffuse_burley;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 albedo = COLOR.rgb;
	// Grandes taches douces : évite l'aplat vert, sans effet de damier.
	albedo *= 0.84 + 0.32 * fog_noise(world_position.xz * 0.11);
	season_apply((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y, world_position.xz, albedo);
	vec3 emission = vec3(0.0);
	fog_apply(fog_seen(world_position), albedo, emission);
	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = mix(0.95, 0.45, wetness);
	SPECULAR = mix(0.2, 0.4, wetness);
}
