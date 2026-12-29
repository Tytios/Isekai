// Illustration posée sur un parchemin éveillé : ses couleurs restent, ses bords se fondent dans la
// feuille comme une peinture au pinceau. Bandeaux des fenêtres et images des cartes. L'image d'origine
// n'est jamais modifiée : le cadrage se fait ici, à l'affichage.
shader_type canvas_item;

#include "res://Assets/Shaders/eye_light.gdshaderinc"

#include "res://Assets/Shaders/paper_look.gdshaderinc"

uniform vec2 size_px = vec2(800.0, 130.0);
uniform vec2 image_px = vec2(1216.0, 832.0);
// Hauteur de l'image à montrer (0 : haut, 1 : bas).
uniform float focus = 0.5;
// Largeur du fondu, en pixels.
uniform float soft = 64.0;
// Part de la hauteur où l'image commence à s'effacer vers le bas (1 : jamais).
uniform float foot = 0.42;
// Encre d'une version de carte (alpha : sa force) et image retournée.
uniform vec4 dye : source_color = vec4(1.0, 1.0, 1.0, 0.0);
uniform bool mirrored = false;

void fragment() {
	float tall = (size_px.y / size_px.x) * (image_px.x / image_px.y);
	vec2 span = vec2(1.0, min(tall, 1.0)) / 1.04;
	if (tall > 1.0) {
		span.x /= tall;
	}
	vec2 origin = vec2(0.5 - span.x * 0.5, clamp(focus - span.y * 0.5, 0.0, 1.0 - span.y));
	vec3 art = eye(texture(TEXTURE, origin + vec2(mirrored ? 1.0 - UV.x : UV.x, UV.y) * span).rgb);
	art = mix(art, dot(art, vec3(0.35, 0.5, 0.15)) * eye(dye.rgb) * 1.35, dye.a);
	vec2 px = UV * size_px;
	float brush = cloud(px * (2.3 / soft));
	float wobble = (brush - 0.5) * soft;
	float fade = smoothstep(soft * 0.35, soft, min(px.x, size_px.x - px.x) + wobble) * smoothstep(soft * 0.12, soft * 0.55, px.y + wobble * 0.55);
	fade *= foot >= 1.0 ? smoothstep(soft * 0.12, soft * 0.55, size_px.y - px.y + wobble * 0.55) : 1.0 - smoothstep(foot, foot + 0.42, UV.y + (brush - 0.5) * 0.3);
	COLOR = vec4(shown(art), fade * COLOR.a);
}
