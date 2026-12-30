// Petit décor du sol (herbe rase, fleurs, feuilles mortes, cailloux) : semé serré, visible seulement près du héros.
// La couleur vient de chaque exemplaire ; celle de l'herbe est la couleur du sol à son pied, pour s'y fondre.
// UV.y : hauteur dans la plante (0 au pied, 1 en haut). UV.x : 0 couleur de l'exemplaire, 1 tige verte, 2 caillou (rigide).
shader_type spatial;
render_mode cull_disabled, diffuse_burley;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

// Celui autour de qui l'on sème, et qui couche l'herbe en passant.
uniform vec3 hero = vec3(0.0, -1000.0, 0.0);
// Au-delà, plus rien ; la limite est mêlée, on ne voit pas de cercle.
uniform float reach = 42.0;
uniform float sway = 0.16;

varying vec3 world_position;
varying vec3 tone;
varying float upright;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float draw = fog_hash(origin.xz * 32.0);
	float away = distance(origin.xz, hero.xz);
	float size = clamp((reach * (0.55 + 0.45 * draw) - away) / 5.0, 0.0, 1.0);
	// Les fleurs passent l'hiver sous terre.
	size *= UV.x > 0.5 && UV.x < 1.5 ? 1.0 - smoothstep(0.05, 0.3, snow_cover) : 1.0;
	vec3 at = (MODEL_MATRIX * vec4(VERTEX * size, 1.0)).xyz;
	float height = max(at.y - origin.y, 0.0);
	if (UV.x < 1.5) {
		float gust = sin(TIME * 1.1 + origin.x * 0.21 + origin.z * 0.17) + 0.45 * sin(TIME * 2.7 + origin.x * 0.9);
		at.xz += vec2(0.8, 0.45) * gust * height * sway;
		// L'herbe se couche sous les pas, à l'opposé du marcheur.
		vec2 side = origin.xz - hero.xz;
		float press = (1.0 - smoothstep(0.25, 0.95, length(side))) * step(abs(origin.y - hero.y), 2.5);
		at.xz += normalize(side + vec2(0.001)) * height * press * 0.9;
		at.y -= height * press * 0.65;
	}
	world_position = at;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(at, 1.0)).xyz;
	upright = UV.x > 1.5 ? 0.0 : 1.0;
	if (upright > 0.5) {
		// Éclairé comme le sol : une herbe éclairée brin par brin scintille.
		NORMAL = normalize(inverse(mat3(MODEL_MATRIX)) * vec3(0.0, 1.0, 0.0));
	}
	tone = UV.x > 0.5 && UV.x < 1.5 ? vec3(0.075, 0.125, 0.04) : COLOR.rgb;
	tone *= UV.x > 1.5 ? 1.0 : mix(0.80, 2.0, UV.y) * (0.85 + 0.3 * draw);
}

void fragment() {
	vec3 albedo = tone;
	if (upright > 0.5 && !FRONT_FACING) {
		// Vu de dos, un brin garde la lumière du sol : sinon une touffe sur deux est noire.
		NORMAL = -NORMAL;
	}
	vec3 up = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz;
	season_apply(up.y * 0.62, world_position.xz, albedo);
	vec3 emission = vec3(0.0);
	fog_apply(fog_seen(world_position), albedo, emission);
	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = 1.0;
	SPECULAR = 0.15;
}
