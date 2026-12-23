// Aspect d'une vieille feuille : bords mangés, plis, jaunissement, taches. Partagé par les papiers du
// tableau (3D) et ceux du carnet (interface). « uv » : (0,0) en haut à gauche, (1,1) en bas à droite.

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise21(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x), mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), f.x), f.y);
}

float cloud(vec2 p) {
	return noise21(p) * 0.55 + noise21(p * 2.1 + 7.3) * 0.3 + noise21(p * 4.7 + 1.9) * 0.15;
}

// Distance au bord de ce qui reste de la feuille (négatif : il n'y a plus de papier).
// piece : 0 feuille entière, 1 feuille arrachée (il manque le haut, autour de la punaise), 2 le bout resté au mur.
float sheet_edge(vec2 uv, vec2 size, float seed, float wear, int piece, vec2 pin, float scrap) {
	vec2 p = uv * size;
	vec2 d = min(p, size - p);
	float ragged = (cloud(p * 38.0 + seed * 17.0) - 0.38) * mix(0.004, 0.022, wear);
	float edge = min(d.x, d.y) - max(ragged, 0.0) - 0.0015;
	// Un coin qui manque, une fois sur deux.
	vec2 corner = vec2(hash21(vec2(seed, 3.1)) < 0.5 ? 0.0 : size.x, size.y);
	float bite = hash21(vec2(seed, 5.7)) * 0.075 * wear;
	edge = min(edge, (abs(p.x - corner.x) + abs(p.y - corner.y)) * 0.707 - bite - (noise21(p * 90.0 + seed) - 0.5) * 0.012);
	if (piece > 0) {
		// Déchirure : un bout irrégulier autour de la punaise, plus large vers le haut.
		vec2 q = p - pin * size;
		float angle = atan(q.y, q.x);
		float reach = scrap * (0.72 + 0.55 * noise21(vec2(angle * 1.7 + seed * 3.0, seed)) + 0.22 * noise21(p * 160.0 + seed));
		float tear = length(q * vec2(0.8, 1.15)) - reach;
		edge = min(edge, piece == 1 ? tear : -tear);
	}
	return edge;
}

// Hauteur du papier : plis en quatre, froissures.
float sheet_height(vec2 uv, vec2 size, float seed, float wear) {
	vec2 p = uv * size;
	float fold_x = abs(uv.x - 0.5 - (hash21(vec2(seed, 1.0)) - 0.5) * 0.12 + (uv.y - 0.5) * 0.02);
	float fold_y = abs(uv.y - 0.5 - (hash21(vec2(seed, 2.0)) - 0.5) * 0.14 - (uv.x - 0.5) * 0.03);
	float folds = -exp(-fold_y * size.y * 260.0) - 0.8 * exp(-fold_x * size.x * 260.0);
	// Arêtes de froissure : là où deux nuages se croisent.
	float a = abs(cloud(p * 9.0 + seed * 5.0) - 0.5);
	float b = abs(cloud(p * 14.0 - seed * 9.0) - 0.48);
	float creases = -exp(-a * 42.0) * 0.6 - exp(-b * 46.0) * 0.45;
	return folds * 0.8 + creases * wear + cloud(p * 26.0 + seed) * 0.35;
}

vec3 sheet_color(vec3 base, vec2 uv, vec2 size, float edge, float seed, float wear, float height, float fold_dirt) {
	vec2 p = uv * size;
	float patches = cloud(p * 7.0 + seed * 11.0);
	vec3 color = base * mix(1.06, 0.80, smoothstep(0.35, 0.75, patches) * (0.35 + 0.65 * wear));
	// Fibres et poussière.
	color *= 0.96 + 0.07 * noise21(p * vec2(300.0, 900.0));
	color *= mix(1.0, 0.86, fold_dirt * clamp(-height, 0.0, 1.0));
	// Bords brunis par les doigts, puis liseré de fibres claires à l'endroit de la déchirure.
	float brown = exp(-max(edge, 0.0) * mix(90.0, 42.0, wear));
	color = mix(color, color * vec3(0.70, 0.54, 0.36), brown * 0.75);
	float fibre = smoothstep(0.0034, 0.0006, edge) * (0.5 + 0.5 * noise21(p * 420.0));
	return mix(color, vec3(0.95, 0.90, 0.80), fibre * 0.7);
}

// Taches : rond de chope, éclaboussures de boue, et du sang sur les papiers revenus d'une quête ratée.
vec3 stain(vec3 color, vec2 uv, vec2 size, float seed, float dirt, float blood) {
	vec2 p = uv * size;
	if (hash21(vec2(seed, 9.0)) < 0.45 + dirt * 0.4) {
		vec2 c = vec2(hash21(vec2(seed, 11.0)), 0.35 + 0.6 * hash21(vec2(seed, 12.0))) * size;
		float r = 0.044 + 0.010 * hash21(vec2(seed, 13.0));
		float d = length(p - c) + (cloud(p * 40.0 + seed) - 0.5) * 0.007;
		float ring = exp(-pow((d - r) / 0.0035, 2.0)) * (0.35 + 0.65 * smoothstep(0.25, 0.7, cloud(p * 16.0 + seed * 2.0)));
		color *= mix(vec3(1.0), vec3(0.62, 0.42, 0.26), ring * 0.75 + smoothstep(r, r - 0.012, d) * 0.12);
	}
	if (dirt > 0.0) {
		float mud = smoothstep(0.60, 0.72, cloud(p * 13.0 + seed * 23.0) + 0.20 * dirt * smoothstep(0.3, 1.0, uv.y));
		color = mix(color, color * vec3(0.46, 0.36, 0.26), mud * dirt * 0.8);
	}
	if (blood > 0.0) {
		vec2 c = vec2(0.18 + 0.64 * hash21(vec2(seed, 21.0)), 0.62 + 0.3 * hash21(vec2(seed, 22.0))) * size;
		float wet = 0.0;
		// Une grosse tache, et ce qui a giclé autour.
		for (int i = 0; i < 9; i++) {
			float k = float(i);
			float angle = hash21(vec2(seed + k, 31.0)) * 6.283;
			float away = i == 0 ? 0.0 : 0.045 + 0.10 * hash21(vec2(seed + k, 32.0));
			float r = (i == 0 ? 0.050 : 0.005 + 0.012 * hash21(vec2(seed + k, 33.0))) * (0.6 + 0.4 * blood);
			vec2 at = c + vec2(cos(angle), sin(angle)) * away;
			float d = length((p - at) * vec2(1.0, 0.85)) + (cloud(p * 55.0 + seed + k) - 0.5) * r * 0.9;
			wet = max(wet, smoothstep(r, r * 0.82, d) * (0.72 + 0.28 * smoothstep(r * 0.35, r * 0.95, d)));
		}
		// Une coulure.
		float run = smoothstep(0.006, 0.003, abs(p.x - c.x - 0.012 + (noise21(p.yy * 60.0 + seed) - 0.5) * 0.004)) * step(c.y, p.y) * smoothstep(c.y + 0.11, c.y + 0.085, p.y);
		wet = max(wet, run * 0.9);
		color = mix(color, color * vec3(0.36, 0.075, 0.055) + vec3(0.030, 0.002, 0.0), wet * 0.90 * step(0.01, blood));
	}
	return color;
}
