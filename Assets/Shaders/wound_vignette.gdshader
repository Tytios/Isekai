// Bords rouges de l'écran quand le héros est blessé ; le centre reste toujours dégagé.
shader_type canvas_item;

#include "res://Assets/Shaders/eye_light.gdshaderinc"

uniform float strength = 0.0;
// Accroupi : les bords s'éteignent en bleu nuit.
uniform float hush = 0.0;

void fragment() {
	vec2 from_center = abs(UV - 0.5) * 2.0;
	float edge = pow(from_center.x, 4.0) + pow(from_center.y, 4.0);
	float wound = clamp(smoothstep(0.35, 1.7, edge) * strength, 0.0, 0.85);
	float veil = smoothstep(0.05, 1.5, edge) * hush * 0.82;
	COLOR = vec4(shown(mix(vec3(0.012, 0.025, 0.075), vec3(0.75, 0.04, 0.09), wound / max(wound + veil, 0.001))), max(wound, veil));
}
