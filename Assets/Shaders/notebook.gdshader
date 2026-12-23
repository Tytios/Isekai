// Fond des fenêtres : une feuille du carnet posée sur sa couverture de cuir, un simple panneau de cuir
// cousu, ou un billet volant. Dessiné dans un rectangle plus grand que la fenêtre (« bleed ») pour que la
// couverture et l'ombre débordent.
shader_type canvas_item;

#include "res://Assets/Shaders/paper_look.gdshaderinc"

uniform vec2 size_px = vec2(800.0, 600.0);
uniform float bleed = 40.0;
// 0 : feuille sur sa couverture, 1 : cuir seul, 2 : billet.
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

float box(vec2 p, vec2 half_size, float r) {
	vec2 q = abs(p) - half_size + r;
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

vec3 leather(vec2 px, float inside, vec2 size) {
	float grain = noise21(px * 0.23) * 0.5 + noise21(px * 0.55 + 9.0) * 0.5;
	float wear = cloud(px * 0.011 + seed * 3.0);
	vec3 c = mix(vec3(0.095, 0.058, 0.037), vec3(0.165, 0.103, 0.064), wear) * (0.86 + 0.26 * grain);
	// Les bords s'usent et s'éclaircissent.
	c += vec3(0.16, 0.095, 0.05) * exp(-inside * 0.35) * (0.35 + 0.65 * noise21(px * 0.09));
	// Une couture tout autour.
	float seam = abs(inside - 8.0);
	float run = abs(size.x * 0.5 - abs(px.x - size.x * 0.5)) < 9.5 ? px.y : px.x;
	float stitch = smoothstep(1.4, 0.5, seam) * smoothstep(0.30, 0.24, abs(fract(run / 13.0) - 0.5) * 0.8);
	c *= 1.0 - 0.35 * smoothstep(3.0, 0.0, seam);
	return mix(c, vec3(0.62, 0.47, 0.28), stitch * 0.85);
}

void fragment() {
	vec2 full = size_px + 2.0 * bleed;
	vec2 px = UV * full - bleed;
	vec2 middle = size_px * 0.5;
	float grow = look == 0 ? 15.0 : 0.0;
	float cover = look == 2 ? 1000.0 : box(px - middle, middle + grow, 9.0);
	vec4 result = vec4(0.0);
	// Ombre portée.
	float away = box(px - middle - vec2(0.0, 7.0), middle + grow - 4.0, 14.0);
	result = vec4(0.02, 0.01, 0.005, 0.55 * smoothstep(bleed - grow - 8.0, -10.0, away));
	if (look != 2) {
		vec2 size = size_px + 2.0 * grow;
		vec3 skin = leather(px + grow, -cover, size);
		float on = smoothstep(0.7, -0.7, cover);
		result = mix(result, vec4(skin, 1.0), on * (look == 1 ? 0.95 : 1.0));
	}
	if (look != 1) {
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
		paper = stain(paper, uv, size, seed, dirt, blood);
		// L'encre reste lisible sous les taches : ici on lit, on ne contemple pas.
		if (has_ink) {
			vec4 written = texture(ink, uv);
			paper = mix(paper, written.rgb, written.a * 0.92);
		}
		// La feuille creuse un peu vers la reliure.
		paper *= 1.0 - 0.22 * exp(-px.x / 26.0) * (look == 0 ? 1.0 : 0.0);
		result = mix(result, vec4(result.rgb * 0.6, max(result.a, 0.4)), smoothstep(-0.004, 0.0, edge) * (look == 0 ? 0.6 : 0.0));
		result = mix(result, vec4(paper, 1.0), smoothstep(0.0, 1.6 / sheet_scale, edge));
	}
	COLOR = result;
}
