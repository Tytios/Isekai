// Liège du tableau : grains clairs et sombres, plus usé et plus clair au milieu, là où tout le monde pique.
shader_type spatial;
render_mode specular_disabled;

#include "res://Assets/Shaders/paper_look.gdshaderinc"

uniform vec2 size = vec2(4.1, 2.5);

void fragment() {
	vec2 p = UV * size;
	vec2 cell = floor(p * 150.0 + 1.6 * vec2(cloud(p * 40.0), cloud(p * 40.0 + 9.0)));
	float grain = hash21(cell);
	vec3 color = mix(vec3(0.195, 0.098, 0.042), vec3(0.300, 0.170, 0.080), cloud(p * 3.0));
	color *= 0.92 + 0.16 * grain;
	color *= grain > 0.955 ? 0.66 : 1.0;
	// Mille trous de punaise.
	float hole = hash21(floor(p * 60.0) + 5.0);
	vec2 q = fract(p * 60.0) - 0.5;
	color *= hole > 0.90 && length(q) < 0.16 ? 0.25 : 1.0;
	vec2 d = min(UV, 1.0 - UV) * size;
	color *= 0.62 + 0.38 * smoothstep(0.0, 0.35, min(d.x, d.y));
	ALBEDO = color;
	ROUGHNESS = 1.0;
}
