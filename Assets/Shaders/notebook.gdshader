// Fond des fenêtres et des cartes : un parchemin éveillé. La feuille est usée et déchirée comme une vraie,
// mais couleur de nuit, et une lueur court le long de sa déchirure. Les papiers écrits par des gens
// (« awake » = faux) restent couleur de parchemin. Dessiné dans un rectangle plus grand que la fenêtre
// (« bleed ») pour que la couverture, l'ombre et la lueur débordent.
shader_type canvas_item;

#include "res://Assets/Shaders/eye_light.gdshaderinc"

#include "res://Assets/Shaders/paper_look.gdshaderinc"

uniform vec2 size_px = vec2(800.0, 600.0);
uniform float bleed = 40.0;
// 0 : feuille sur sa couverture de cuir ; 1 et 2 : feuille seule.
uniform int look = 0;
uniform float seed = 1.0;
// Pixels par « mètre » de papier : l'usure garde la même échelle que sur le tableau de quêtes.
uniform float sheet_scale = 2600.0;
uniform float sheet_wear = 0.55;
uniform float dirt = 0.0;
uniform float blood = 0.0;
// Texte déjà écrit (papiers de quête).
uniform sampler2D ink : filter_linear_mipmap, repeat_disable, hint_default_transparent;
uniform bool has_ink = false;
uniform bool awake = true;
// Couleur de la lueur, et sa force (cartes : elle monte au survol).
uniform vec4 accent : source_color = vec4(0.247, 0.663, 1.0, 1.0);
uniform float power = 1.0;

float box(vec2 p, vec2 half_size, float r) {
	vec2 q = abs(p) - half_size + r;
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

vec3 leather(vec2 px, float inside, vec2 size) {
	float grain = noise21(px * 0.23) * 0.5 + noise21(px * 0.55 + 9.0) * 0.5;
	float wear = cloud(px * 0.011 + seed * 3.0);
	vec3 c = mix(vec3(0.026, 0.036, 0.066), vec3(0.055, 0.078, 0.135), wear) * (0.86 + 0.26 * grain);
	// Les bords s'usent et s'éclaircissent.
	c += vec3(0.05, 0.085, 0.15) * exp(-inside * 0.35) * (0.35 + 0.65 * noise21(px * 0.09));
	// Une couture tout autour.
	float seam = abs(inside - 8.0);
	float run = abs(size.x * 0.5 - abs(px.x - size.x * 0.5)) < 9.5 ? px.y : px.x;
	float stitch = smoothstep(1.4, 0.5, seam) * smoothstep(0.30, 0.24, abs(fract(run / 13.0) - 0.5) * 0.8);
	c *= 1.0 - 0.35 * smoothstep(3.0, 0.0, seam);
	return mix(c, vec3(0.27, 0.44, 0.66), stitch * 0.8);
}

// Où l'on est sur le tour de la feuille, en pixels depuis le coin haut gauche.
float around(vec2 px, vec2 size) {
	float side = min(min(px.x, size.x - px.x), min(px.y, size.y - px.y));
	vec2 at = clamp(px, vec2(0.0), size);
	if (side == px.y) {
		return at.x;
	}
	if (side == size.x - px.x) {
		return size.x + at.y;
	}
	if (side == size.y - px.y) {
		return size.x + size.y + (size.x - at.x);
	}
	return 2.0 * size.x + size.y + (size.y - at.y);
}

// Filigrane : la grille hexagonale du monde.
float watermark(vec2 p) {
	const vec2 s = vec2(1.0, 1.7320508);
	vec4 centers = floor(vec4(p, p - vec2(0.5, 1.0)) / s.xyxy) + 0.5;
	vec4 local = vec4(p - centers.xy * s, p - (centers.zw + 0.5) * s);
	vec2 h = abs(dot(local.xy, local.xy) < dot(local.zw, local.zw) ? local.xy : local.zw);
	return smoothstep(0.035, 0.0, 0.5 - max(dot(h, s * 0.5), h.x));
}

void fragment() {
	vec2 full = size_px + 2.0 * bleed;
	vec2 px = UV * full - bleed;
	vec2 middle = size_px * 0.5;
	float grow = look == 0 ? 15.0 : 0.0;
	float cover = look != 0 ? 1000.0 : box(px - middle, middle + grow, 9.0);
	vec4 result = vec4(0.0);
	// Ombre portée.
	float away = box(px - middle - vec2(0.0, 7.0), middle + grow - 4.0, 14.0);
	result = vec4(0.02, 0.01, 0.005, 0.55 * smoothstep(bleed - grow - 8.0, -10.0, away));
	if (look == 0) {
		vec2 size = size_px + 2.0 * grow;
		vec3 skin = leather(px + grow, -cover, size);
		float on = smoothstep(0.7, -0.7, cover);
		result = mix(result, vec4(skin, 1.0), on);
	}
	{
		vec2 size = size_px / sheet_scale;
		vec2 uv = px / size_px;
		float wear = sheet_wear;
		// La feuille garde ses coins : un coin arraché emporterait un bouton ou un mot.
		float cut = seed;
		for (int i = 0; i < 12 && hash21(vec2(cut, 5.7)) > 0.28; i++) {
			cut += 1.0;
		}
		float edge = sheet_edge(uv, size, cut, wear, 0, vec2(0.5, 0.0), 0.0);
		float height = sheet_height(uv, size, seed, wear * 0.6);
		vec3 paper = sheet_color(vec3(0.80, 0.70, 0.52), uv, size, edge, seed, wear, height, 0.35);
		// Relief léger des plis, éclairé d'en haut à gauche.
		paper *= 1.0 + clamp((dFdx(height) + dFdy(height)) * 0.22, -0.10, 0.10);
		if (awake) {
			// Le parchemin garde ses nuages, ses plis et ses fibres ; seule sa couleur change.
			vec2 m = uv * size;
			float worn = dot(paper, vec3(0.333)) / 0.67;
			// Vieille peau : nuages larges, taches fines, veines de froissure qui accrochent la lumière.
			float clouds = cloud(m * 5.0 + seed * 13.0) * 0.62 + cloud(m * 23.0 + seed * 4.0) * 0.38;
			float tone = smoothstep(0.30, 0.72, clouds) * 0.80 + smoothstep(0.55, 1.10, worn) * 0.20;
			paper = mix(vec3(0.020, 0.031, 0.064), vec3(0.150, 0.205, 0.315), tone * tone);
			paper *= 0.90 + 0.20 * noise21(m * vec2(260.0, 800.0));
			float crease = clamp(-height, 0.0, 1.0);
			paper *= 1.0 - 0.50 * crease;
			// Les plis en quatre : un trait sombre, une arête usée et claire juste à côté.
			float fold = height - sheet_height(uv + vec2(1.6, 1.6) / size_px, size, seed, wear * 0.6);
			paper += vec3(0.10, 0.14, 0.21) * clamp(fold * 1.4, 0.0, 0.6);
			paper *= 1.0 + clamp((dFdx(height) + dFdy(height)) * 1.1, -0.28, 0.55);
			// La tranche déchirée montre ses fibres claires.
			paper += vec3(0.16, 0.24, 0.36) * smoothstep(0.0048, 0.0008, edge) * (0.4 + 0.6 * noise21(m * 420.0));
		} else {
			paper = stain(paper, uv, size, seed, dirt, blood);
		}
		// L'encre reste lisible sous les taches : ici on lit, on ne contemple pas.
		if (has_ink) {
			vec4 written = texture(ink, uv);
			paper = mix(paper, written.rgb, written.a * 0.92);
		}
		// La feuille creuse un peu vers la reliure.
		paper *= 1.0 - 0.22 * exp(-px.x / 26.0) * (look == 0 ? 1.0 : 0.0);
		result = mix(result, vec4(result.rgb * 0.6, max(result.a, 0.4)), smoothstep(-0.004, 0.0, edge) * (look == 0 ? 0.6 : 0.0));
		result = mix(result, vec4(paper, 1.0), smoothstep(0.0, 1.6 / sheet_scale, edge));
		if (awake) {
			float depth = edge * sheet_scale;
			float total = 2.0 * (size_px.x + size_px.y);
			// Deux lueurs se poursuivent autour de la feuille : tête vive, longue traîne.
			float run = fract(2.0 * around(px, size_px) / total - TIME * 300.0 / total + seed * 0.37);
			float comet = pow(run, 7.0) * smoothstep(1.0, 0.985, run);
			float breath = 0.40 + 0.08 * sin(TIME * 1.3 + seed);
			float line = exp(-abs(depth - 1.0) / 1.5);
			float halo = depth > 0.0 ? exp(-depth / 13.0) : exp(depth / 8.0);
			float light = power * (line * (breath + 1.5 * comet) + halo * (0.20 * breath + 0.42 * comet));
			// La grille affleure là où la lueur passe, et à peine ailleurs.
			float inside = smoothstep(0.0, 6.0, depth);
			light += power * inside * watermark(px / 58.0 + seed) * (0.035 + 0.30 * comet * exp(-depth / 70.0));
			vec3 shine = mix(eye(accent.rgb), vec3(0.88, 0.96, 1.0), clamp(line * comet * 0.9, 0.0, 0.85));
			float gain = clamp(light, 0.0, 1.0);
			result.rgb = mix(result.rgb, shine, gain * (1.0 - result.a)) + shine * light * result.a;
			result.a = max(result.a, gain);
		}
	}
	COLOR = vec4(shown(result.rgb), result.a);
}
