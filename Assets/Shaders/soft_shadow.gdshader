// Ombre douce sous un papier : il n'est pas collé au liège.
shader_type spatial;
render_mode unshaded, depth_draw_never, shadows_disabled;

uniform float strength = 0.55;

void fragment() {
	vec2 d = min(UV, 1.0 - UV) * 6.0;
	ALBEDO = vec3(0.02, 0.012, 0.006);
	ALPHA = clamp(d.x, 0.0, 1.0) * clamp(d.y, 0.0, 1.0) * strength;
}
