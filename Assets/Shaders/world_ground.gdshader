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
	// Chemin (UV : écart au milieu en demi-largeurs, usure) : bords francs et rongés, deux ornières, un peu d'herbe au milieu.
	if (UV.y > 0.01) {
		float ragged = (fog_noise(world_position.xz * 1.9) - 0.5) * 0.5 + (fog_noise(world_position.xz * 0.6) - 0.5) * 0.3;
		float side = abs(UV.x) + ragged * 0.6;
		float strength = smoothstep(0.05, 0.75, UV.y);
		float lane = (1.0 - smoothstep(0.78, 0.92, side)) * strength;
		albedo = mix(albedo, vec3(0.235, 0.186, 0.118) * (0.88 + 0.24 * fog_noise(world_position.xz * 2.7)), lane * 0.8);
		float rut = 1.0 - smoothstep(0.07, 0.17, abs(abs(UV.x) + ragged * 0.16 - 0.46));
		albedo *= 1.0 - 0.30 * rut * lane;
		albedo = mix(albedo, albedo * vec3(0.78, 0.95, 0.62), (1.0 - smoothstep(0.04, 0.2, side)) * lane * 0.7);
	}
	season_apply((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y, world_position.xz, albedo);
	vec3 emission = vec3(0.0);
	fog_apply(fog_seen(world_position), albedo, emission);
	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = mix(0.95, 0.45, wetness);
	SPECULAR = mix(0.2, 0.4, wetness);
}
