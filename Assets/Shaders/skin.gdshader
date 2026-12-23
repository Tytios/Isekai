// Peau des mains : la suie de la forge s'y dépose par plaques, plus noire au bout des doigts.
shader_type spatial;
render_mode diffuse_burley;

uniform vec3 albedo : source_color = vec3(0.7, 0.5, 0.4);
uniform float soot : hint_range(0.0, 1.0) = 0.0;
varying vec3 spot;

#include "res://Assets/Shaders/paper_look.gdshaderinc"

void vertex() {
	spot = VERTEX;
}

void fragment() {
	float patches = cloud(spot.xy * 60.0 + spot.z * 35.0);
	float dirty = smoothstep(0.72 - 0.42 * soot, 0.86 - 0.30 * soot, patches + 0.9 * spot.y) * soot;
	ALBEDO = mix(albedo, vec3(0.018, 0.016, 0.017), dirty * 0.88);
	ROUGHNESS = 0.82;
	// La lumière passe un peu à travers la peau.
	BACKLIGHT = vec3(0.12, 0.035, 0.02);
}
