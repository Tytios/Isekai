// Bords rouges de l'écran quand le héros est blessé ; le centre reste toujours dégagé.
shader_type canvas_item;

uniform float strength = 0.0;

void fragment() {
	vec2 from_center = abs(UV - 0.5) * 2.0;
	float edge = pow(from_center.x, 4.0) + pow(from_center.y, 4.0);
	COLOR = vec4(0.75, 0.04, 0.09, clamp(smoothstep(0.35, 1.7, edge) * strength, 0.0, 0.85));
}
