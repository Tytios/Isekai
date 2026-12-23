// Papier épinglé au tableau de quêtes. L'écriture vient d'une image préparée une fois (PaperPress).
shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_disabled;

#include "res://Assets/Shaders/paper_look.gdshaderinc"

uniform sampler2D ink : source_color, filter_linear_mipmap_anisotropic, repeat_disable, hint_default_transparent;
uniform vec3 base : source_color = vec3(0.86, 0.77, 0.60);
uniform vec2 size = vec2(0.32, 0.46);
uniform float seed = 0.0;
uniform float wear : hint_range(0.0, 1.0) = 0.5;
uniform float dirt : hint_range(0.0, 1.0) = 0.0;
uniform float blood : hint_range(0.0, 1.0) = 0.0;
uniform float dim : hint_range(0.0, 1.0) = 1.0;
uniform int piece = 0;
uniform vec2 pin = vec2(0.5, 0.045);
uniform float scrap = 0.035;
// Le papier pend quand on le tient par le bas : les bords restent en arrière.
uniform float limp = 0.0;

void vertex() {
	vec2 k = UV - vec2(0.8, 0.9);
	VERTEX.z -= limp * (dot(k, k) * 0.16 + 0.012 * sin(k.y * 9.0 + k.x * 4.0));
}

void fragment() {
	float edge = sheet_edge(UV, size, seed, wear, piece, pin, scrap);
	if (edge < 0.0) {
		discard;
	}
	float h = sheet_height(UV, size, seed, wear);
	float e = 0.0016;
	float hx = sheet_height(UV + vec2(e / size.x, 0.0), size, seed, wear) - h;
	float hy = sheet_height(UV + vec2(0.0, e / size.y), size, seed, wear) - h;
	vec3 color = sheet_color(base, UV, size, edge, seed, wear, h, 1.0);
	vec4 words = texture(ink, UV);
	// L'encre a mangé le papier par endroits : elle n'est pas d'un noir égal.
	float fade = 0.80 + 0.20 * cloud(UV * size * 30.0 + seed);
	if (FRONT_FACING) {
		color = mix(color, words.rgb, words.a * fade);
	}
	color = stain(color, UV, size, seed, dirt, blood);
	ALBEDO = color * dim;
	ROUGHNESS = 0.96;
	NORMAL = normalize(NORMAL + (VIEW_MATRIX * MODEL_MATRIX * vec4(-hx, hy, 0.0, 0.0)).xyz * 0.55 * (FRONT_FACING ? 1.0 : -1.0));
	BACKLIGHT = vec3(0.10, 0.08, 0.05);
}
