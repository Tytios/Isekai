// Fond animé du menu principal (voir Docs/charte-graphique.md).
// Dégradé nuit, grille hexagonale discrète qui dérive, cases qui s'allument de temps en temps,
// halos bleu et violet, et quelques particules de « mana » qui montent. Tout est calculé dans
// le shader : aucun nœud ni texture, coût négligeable.
shader_type canvas_item;

#include "res://Assets/Shaders/eye_light.gdshaderinc"

uniform vec4 color_top : source_color = vec4(0.035, 0.055, 0.11, 1.0);
uniform vec4 color_bottom : source_color = vec4(0.01, 0.015, 0.035, 1.0);
uniform vec4 accent : source_color = vec4(0.247, 0.663, 1.0, 1.0);
uniform vec4 accent_rare : source_color = vec4(0.541, 0.361, 1.0, 1.0);
uniform float hex_scale = 14.0;
uniform int particle_count = 28;

// Repère hexagonal : renvoie (position locale dans la case, identifiant de la case).
// Technique classique : on teste les deux grilles rectangulaires décalées qui composent
// un pavage hexagonal et on garde le centre le plus proche.
vec4 hex_coords(vec2 p) {
	const vec2 s = vec2(1.0, 1.7320508);
	vec4 centers = floor(vec4(p, p - vec2(0.5, 1.0)) / s.xyxy) + 0.5;
	vec4 local = vec4(p - centers.xy * s, p - (centers.zw + 0.5) * s);
	return dot(local.xy, local.xy) < dot(local.zw, local.zw)
		? vec4(local.xy, centers.xy)
		: vec4(local.zw, centers.zw + 0.5);
}

// Distance « hexagonale » au centre de la case (0,5 = bord).
float hex_distance(vec2 p) {
	p = abs(p);
	return max(dot(p, normalize(vec2(1.0, 1.7320508))), p.x);
}

float hash(float n) {
	return fract(sin(n) * 43758.5453);
}

void fragment() {
	float aspect = SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
	vec2 p = (UV - 0.5) * vec2(aspect, 1.0);

	vec3 col = mix(eye(color_top.rgb), eye(color_bottom.rgb), UV.y);

	// Grille hexagonale, plus visible vers le bas de l'écran.
	vec4 h = hex_coords(p * hex_scale + vec2(0.0, TIME * 0.12));
	float edge = 0.5 - hex_distance(h.xy);
	float line = smoothstep(0.035, 0.0, edge);
	float grid_fade = mix(0.25, 1.0, UV.y);
	col += eye(accent.rgb) * line * 0.07 * grid_fade;

	// Quelques cases qui s'allument lentement, au hasard.
	float cell_seed = hash(dot(h.zw, vec2(12.9898, 78.233)));
	float pulse = smoothstep(0.92, 1.0, sin(TIME * 0.5 + cell_seed * 60.0) * 0.5 + 0.5);
	col += eye(accent.rgb) * pulse * 0.06 * smoothstep(0.5, 0.1, hex_distance(h.xy)) * grid_fade;

	// Halos : bleu derrière le titre, violet discret en bas.
	col += eye(accent.rgb) * 0.12 * exp(-dot(p - vec2(0.0, -0.18), p - vec2(0.0, -0.18)) * 4.0);
	vec2 low = p - vec2(0.0, 0.62);
	col += eye(accent_rare.rgb) * 0.07 * exp(-dot(low, low) * 3.0);

	// Particules qui montent.
	for (int i = 0; i < particle_count; i++) {
		float fi = float(i) + 1.0;
		float speed = 0.02 + hash(fi * 12.7) * 0.05;
		float x = (hash(fi * 91.3) - 0.5) * aspect;
		x += sin(TIME * 0.4 + fi) * 0.01;
		float y = 0.5 - fract(TIME * speed + hash(fi * 7.1));
		float d = length(p - vec2(x, y));
		float radius = 0.002 + hash(fi * 3.3) * 0.003;
		float flicker = 0.6 + 0.4 * sin(TIME * 3.0 + fi * 5.0);
		vec3 tint = mix(eye(accent.rgb), eye(accent_rare.rgb), step(0.82, hash(fi * 5.1)));
		col += tint * (smoothstep(radius, 0.0, d) * 0.9 + radius * 0.012 / (d + 0.002)) * flicker;
	}

	// Vignette.
	col *= 1.0 - 0.6 * dot(p * 0.85, p * 0.85);

	COLOR = vec4(shown(col), 1.0);
}
