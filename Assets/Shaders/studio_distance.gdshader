// Studio de photo (outil de développement) : chaque point est peint selon sa distance, pour tracer ensuite les contours.
shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;

uniform float middle;
uniform float size;

void fragment() {
	ALBEDO = vec3((middle + VERTEX.z) / size + 0.5);
}
