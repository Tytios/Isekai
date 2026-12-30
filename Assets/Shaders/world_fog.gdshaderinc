// Brouillard de guerre du monde, partagé par le sol, le décor, l'eau et la brume (§5).
// Une texture, un pixel par dalle (canal rouge : 0 = jamais vue, 0,5 = explorée, 1 = visible).
// On l'échantillonne plusieurs fois, à des positions brouillées par un bruit : la lisière devient
// une nappe irrégulière, on ne devine plus les dalles.
uniform sampler2D fog_map : filter_linear, repeat_disable;
uniform mat4 world_to_grid;
uniform float hex_radius = 1.1547;
uniform vec2 map_offset = vec2(12.0);
uniform float map_size = 25.0;
// Couleur de la brume (suit l'heure du jour) et des terres déjà explorées.
uniform vec3 mist_color : source_color = vec3(0.05, 0.07, 0.11);
// 0 : lecture exacte (carte de combat) ; 1 : lisière floue et irrégulière (monde).
uniform float softness = 0.0;

// Saison et temps : neige posée (0 à 1), sol mouillé, et teinte que prennent les verts (alpha : à quel point).
uniform float snow_cover = 0.0;
uniform float wetness = 0.0;
uniform vec4 season_tint = vec4(1.0, 1.0, 1.0, 0.0);

// Hachage entier : la recette habituelle « fract(sin(…)) » donne, d'un bord à l'autre d'une même
// maille, des arrondis différents selon la carte graphique — d'où de grands rectangles visibles au sol.
float fog_hash(vec2 p) {
	uvec2 q = uvec2(ivec2(round(p)) + ivec2(32768)) * uvec2(1597334673u, 3812015801u);
	uint n = (q.x ^ q.y) * 1597334673u;
	n ^= n >> 15u;
	return float(n & 65535u) / 65535.0;
}

float fog_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(fog_hash(i), fog_hash(i + vec2(1.0, 0.0)), f.x),
		mix(fog_hash(i + vec2(0.0, 1.0)), fog_hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

// Habille une surface selon la saison. « up » : à quel point elle regarde le ciel. « spot » : pour varier d'un endroit à l'autre.
void season_apply(float up, vec2 spot, inout vec3 albedo) {
	float light = max(albedo.g, max(albedo.r, albedo.b));
	float green = clamp((albedo.g - max(albedo.r, albedo.b)) / max(light, 0.001) * 5.0, 0.0, 1.0);
	float share = season_tint.a * (0.65 + 0.35 * fog_noise(spot * 0.5));
	albedo = mix(albedo, season_tint.rgb * light, green * share);
	albedo *= 1.0 - 0.28 * wetness;
	float patches = fog_noise(spot * 0.45) * 0.6 + fog_noise(spot * 1.9) * 0.4;
	float snow = smoothstep(0.35, 0.75, up) * smoothstep(1.0 - snow_cover * 1.25, 1.15 - snow_cover * 1.1, patches + 0.12);
	albedo = mix(albedo, vec3(0.35, 0.42, 0.55), snow * step(0.01, snow_cover));
}

float fog_read(vec2 xz) {
	// Inverse des formules « pointe en haut » de HexLayout.HexToWorld.
	float q = (sqrt(3.0) / 3.0 * xz.x - 1.0 / 3.0 * xz.y) / hex_radius;
	float r = (2.0 / 3.0 * xz.y) / hex_radius;
	return texture(fog_map, (vec2(q, r) + map_offset + 0.5) / map_size).r;
}

float fog_seen(vec3 world_position) {
	vec2 xz = (world_to_grid * vec4(world_position, 1.0)).xz;
	if (softness <= 0.0) {
		return fog_read(xz);
	}
	xz += (vec2(fog_noise(xz * 0.21), fog_noise(xz * 0.21 + 37.0)) - 0.5) * 7.0 * softness;
	float d = hex_radius * 0.55 * softness;
	return fog_read(xz) * 0.36 + 0.16 * (fog_read(xz + vec2(d, 0.0)) + fog_read(xz - vec2(d, 0.0))
		+ fog_read(xz + vec2(0.0, d)) + fog_read(xz - vec2(0.0, d)));
}

// Assombrit une surface éclairée : (couleur de base, lumière ajoutée).
void fog_apply(float seen, inout vec3 albedo, inout vec3 emission) {
	float known = smoothstep(0.04, 0.42, seen);
	float sight = smoothstep(0.52, 0.92, seen);
	// Exploré mais hors de vue : désaturé et sombre, comme un souvenir.
	vec3 memory = vec3(dot(albedo, vec3(0.3, 0.55, 0.15))) * vec3(0.42, 0.48, 0.60);
	// Un peu de sa couleur reste : en plein jour, un gris franc dessinait une ligne claire en travers du pré.
	memory = mix(memory, albedo * 0.62, 0.55);
	albedo = mix(memory, albedo, sight) * known;
	emission = mix(mist_color, emission * sight, known) + mist_color * 0.10 * known * (1.0 - sight);
}
