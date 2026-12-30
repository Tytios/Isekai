// Ciel du monde : dégradé de l'heure, astre, étoiles, et nuages à facettes comme le reste du décor.
// Deux familles de nuages : des bancs posés sur l'horizon (ce que la caméra montre le plus), et une nappe au-dessus.
// La lumière que le ciel donne au monde (AT_CUBEMAP_PASS) reste le simple dégradé : les nuages ne la changent pas.
shader_type sky;

uniform vec3 top_color : source_color = vec3(0.15, 0.37, 0.70);
uniform vec3 horizon_color : source_color = vec3(0.58, 0.72, 0.84);
uniform vec3 ground_color : source_color = vec3(0.4, 0.3, 0.25);
uniform vec3 cloud_light : source_color = vec3(1.0);
uniform vec3 cloud_shade : source_color = vec3(0.5, 0.58, 0.7);
// Couverture : 0 ciel vide, 0,35 beau temps, 1 bouché.
uniform float cover : hint_range(0.0, 1.0) = 0.35;
uniform float star_light : hint_range(0.0, 1.0) = 0.0;
// 0 : l'astre est le soleil, 1 : la lune.
uniform float moon : hint_range(0.0, 1.0) = 0.0;
// Glissement des nuages, en tours complets ; donné par le jeu (TIME ferait recalculer la lumière à chaque image).
uniform float drift = 0.0;
// 0 : pas de nuages (finesse légère : les bancs d'horizon seulement).
uniform int cloud_layers : hint_range(0, 2) = 2;

const float COLUMNS = 190.0;

float hash(vec3 p) {
	uvec3 q = uvec3(ivec3(p) + ivec3(4096)) * uvec3(1597334673u, 3812015801u, 2798796415u);
	uint n = (q.x ^ q.y ^ q.z) * 1597334673u;
	n ^= n >> 15u;
	return float(n & 65535u) / 65535.0;
}

float noise(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	vec4 low = vec4(hash(i), hash(i + vec3(1, 0, 0)), hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)));
	vec4 high = vec4(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)));
	vec4 z = mix(low, high, f.z);
	return mix(mix(z.x, z.y, f.x), mix(z.z, z.w, f.x), f.y);
}

float puffs(vec3 p) {
	return noise(p) * 0.56 + noise(p * 2.3 + 11.0) * 0.29 + noise(p * 5.1 + 23.0) * 0.15;
}

// Épaisseur d'un banc d'horizon au sommet (colonne, rangée) du quadrillage.
float bank(vec2 corner) {
	float angle = (corner.x + corner.y * 0.5) / COLUMNS * TAU;
	float height = corner.y / COLUMNS * TAU * 0.866;
	vec3 p = vec3(cos(angle) * 3.4, height * 9.0, sin(angle) * 3.4);
	// Le bas est plat et le haut bourgeonne ; plus on monte, plus il faut de matière.
	float level = mix(0.50, 0.86, smoothstep(0.02, 0.55, height)) + smoothstep(0.05, -0.01, height) * 0.06;
	return puffs(p) - level + (cover - 0.35) * 0.55;
}

float sheet(vec2 corner) {
	vec2 at = vec2(corner.x + corner.y * 0.5, corner.y * 0.866) * 0.16;
	return puffs(vec3(at, 7.0)) - 0.60 + (cover - 0.35) * 0.55;
}

// Rend (présence, éclairage de la facette). Trois sommets par triangle, et une seule pente par triangle : une vraie facette.
vec2 facet(vec2 at, bool low, vec2 sunward) {
	vec2 q = vec2(at.x - at.y * 0.5, at.y);
	vec2 cell = floor(q);
	vec2 f = q - cell;
	bool upper = f.x + f.y > 1.0;
	vec2 a = cell + (upper ? vec2(1.0) : vec2(0.0));
	vec2 b = cell + (upper ? vec2(0.0, 1.0) : vec2(1.0, 0.0));
	vec2 c = cell + (upper ? vec2(1.0, 0.0) : vec2(0.0, 1.0));
	vec3 d = low ? vec3(bank(a), bank(b), bank(c)) : vec3(sheet(a), sheet(b), sheet(c));
	vec3 w = upper ? vec3(f.x + f.y - 1.0, 1.0 - f.x, 1.0 - f.y) : vec3(1.0 - f.x - f.y, f.x, f.y);
	vec2 slope = upper ? vec2(d.x - d.y, d.x - d.z) : vec2(d.y - d.x, d.z - d.x);
	slope.y -= slope.x * 0.5;
	float thick = dot(d, w);
	float lit = dot(normalize(vec3(-slope * 13.0, 0.7)), normalize(vec3(sunward, 0.35)));
	// Le cœur d'un nuage épais retient la lumière.
	// Bord net à toute distance : l'épaisseur rapportée à la pente donne la distance au bord, en mailles.
	float inside = thick / max(length(slope), 0.02);
	return vec2(smoothstep(0.0, 0.05, inside), clamp(lit * 0.72 + 0.42 - min(max(d.x, max(d.y, d.z)), 0.3) * 0.7, 0.0, 1.0));
}

// Une étoile au plus par maille d'une grille invisible ; une bande du ciel en porte bien plus que le reste.
vec3 star_field(vec3 eye) {
	vec3 cell = floor(eye * 60.0);
	float band = 1.0 - smoothstep(0.0, 0.34, abs(dot(eye, vec3(0.48, 0.60, 0.64))));
	float kind = hash(cell);
	if (kind > mix(0.035, 0.20, band)) {
		return vec3(0.0);
	}
	float light = hash(cell + 31.0);
	vec3 spot = cell + 0.25 + 0.5 * vec3(hash(cell + 5.0), hash(cell + 9.0), hash(cell + 17.0));
	float away = length(cross(eye, normalize(spot)));
	light *= light * light;
	vec3 tone = mix(vec3(0.70, 0.82, 1.0), vec3(1.0, 0.86, 0.70), hash(cell + 47.0));
	return tone * (0.30 + 1.3 * light) * (1.0 - smoothstep(0.0006, 0.0013 + 0.0013 * light, away));
}

// Ciel couvert : la lumière vient de partout, les facettes ne se distinguent presque plus.
float soften(float lit) {
	return mix(lit, 0.38, smoothstep(0.4, 1.0, cover) * 0.72);
}

// Part de gris dans la lumière que le ciel donne au sol : un ciel de carte postale ferait des ombres d'encre bleue.
uniform float neutral = 0.0;

void sky() {
	float up = EYEDIR.y;
	float climb = 1.0 - acos(clamp(up, -1.0, 1.0)) / (PI * 0.5);
	vec3 color = up >= 0.0
		? mix(horizon_color, top_color, clamp(1.0 - pow(1.0 - climb, 4.0), 0.0, 1.0))
		: mix(horizon_color, ground_color, clamp(1.0 - pow(1.0 + climb, 30.0), 0.0, 1.0));

	if (!AT_CUBEMAP_PASS && up > -0.02) {
		vec3 sun = LIGHT0_ENABLED ? LIGHT0_DIRECTION : vec3(0.0, 1.0, 0.0);
		float facing = dot(EYEDIR, sun);
		// Halo : large et doux autour du soleil, serré autour de la lune.
		vec3 halo = LIGHT0_COLOR * (1.0 - cover) * mix(0.30, 0.10, moon);
		color += halo * pow(max(facing, 0.0), mix(10.0, 60.0, moon));

		if (star_light > 0.0) {
			color += star_field(EYEDIR) * star_light;
		}

		if (LIGHT0_ENABLED && facing > 0.9) {
			// Disque à dix pans.
			vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), sun));
			vec2 disc = vec2(dot(EYEDIR, right), dot(EYEDIR, cross(sun, right))) / mix(0.042, 0.050, moon);
			float angle = atan(disc.y, disc.x);
			float side = TAU / 10.0;
			float edge = length(disc) * cos(mod(angle, side) - side * 0.5);
			float shape = 1.0 - smoothstep(0.96, 1.0, edge);
			// La lune a ses grands plans, un peu plus sombres les uns que les autres.
			float plane = 0.72 + 0.28 * hash(vec3(floor(angle / side), step(0.52, edge), 3.0));
			vec3 body = mix(LIGHT0_COLOR * 3.0, vec3(0.80, 0.88, 1.0) * plane, moon);
			color = mix(color, body, shape * (1.0 - cover * 0.7));
		}

		if (cloud_layers > 0) {
			float around = atan(EYEDIR.x, EYEDIR.z) / TAU;
			vec3 flat_eye = normalize(vec3(EYEDIR.x, 0.001, EYEDIR.z));
			vec2 sunward = vec2(dot(sun, vec3(flat_eye.z, 0.0, -flat_eye.x)), sun.y);
			vec3 shade = mix(cloud_shade, horizon_color, 0.25);

			if (cloud_layers > 1 && up > 0.12) {
				vec2 plane = EYEDIR.xz / (up + 0.22) * 9.0 + vec2(drift * 260.0, drift * 90.0);
				vec2 c = facet(vec2(plane.x, plane.y / 0.866), false, sun.xz);
				color = mix(color, mix(shade, cloud_light, soften(c.y)), c.x * smoothstep(0.12, 0.34, up) * 0.85);
			}
			if (up < 0.62) {
				vec2 at = vec2(fract(around + drift) * COLUMNS, asin(clamp(up, 0.0, 1.0)) / TAU * COLUMNS / 0.866);
				vec2 c = facet(at, true, sunward);
				// Au ras de la terre, l'air les avale.
				float air = smoothstep(-0.01, 0.11, up);
				color = mix(color, mix(horizon_color, mix(shade, cloud_light, soften(c.y)), 0.25 + 0.75 * air), c.x * (0.35 + 0.65 * air));
			}
		}
	}

	COLOR = color;
	if (AT_CUBEMAP_PASS) {
		COLOR = mix(COLOR, vec3(1.04, 1.0, 0.94) * dot(COLOR, vec3(0.3, 0.55, 0.15)), neutral);
	}
}
