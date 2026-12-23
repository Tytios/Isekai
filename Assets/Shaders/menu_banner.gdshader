// Bandeau illustré d'une fenêtre : l'image devient un lavis d'encre brune sur la feuille, aux bords
// irréguliers, qui s'efface sous le titre. L'image d'origine n'est jamais modifiée : cadrage et
// teinte se font ici, à l'affichage.
shader_type canvas_item;

#include "res://Assets/Shaders/paper_look.gdshaderinc"

uniform vec2 size_px = vec2(800.0, 130.0);
uniform vec2 image_px = vec2(1216.0, 832.0);
// Hauteur de l'image à montrer (0 : haut, 1 : bas).
uniform float focus = 0.5;

void fragment() {
	float shown = (size_px.y / size_px.x) * (image_px.x / image_px.y);
	vec2 span = vec2(1.0, shown) / 1.06;
	vec2 origin = vec2(0.5 - span.x * 0.5, clamp(focus - span.y * 0.5, 0.0, 1.0 - span.y));
	vec3 art = texture(TEXTURE, origin + UV * span).rgb;
	float light = pow(dot(art, vec3(0.42, 0.42, 0.16)), 0.62);
	// Trois valeurs d'encre, comme un lavis : les détails restent, le noir plein disparaît.
	float wash = 1.0 - smoothstep(0.05, 0.62, light);
	vec2 px = UV * size_px;
	float brush = cloud(px * 0.035);
	float side = min(px.x, size_px.x - px.x);
	float fade = smoothstep(26.0, 64.0, side + (brush - 0.5) * 60.0) * smoothstep(8.0, 34.0, px.y + (brush - 0.5) * 34.0);
	fade *= 1.0 - smoothstep(0.42, 0.80, UV.y + (brush - 0.5) * 0.35);
	vec3 ink = mix(vec3(0.33, 0.17, 0.08), vec3(0.13, 0.07, 0.04), wash);
	COLOR = vec4(ink, fade * wash * (0.62 + 0.25 * brush));
}
