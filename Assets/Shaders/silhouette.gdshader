// Silhouette d'un personnage caché : une seconde passe, dessinée seulement là où un obstacle passe
// devant lui. On compare à la profondeur de l'image plutôt que d'inverser le test de profondeur :
// ses propres bras et les brins d'herbe à ses pieds ne la déclenchent pas.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;

uniform vec3 tint : source_color = vec3(0.5, 0.82, 1.0);
uniform float strength = 0.5;
// Ce qui le cache de plus près ne compte pas : ses bras, ou l'encolure de sa monture.
uniform float slack = 0.7;
uniform sampler2D depth_map : hint_depth_texture, filter_nearest, repeat_disable;

void fragment() {
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_map, SCREEN_UV).r, 1.0);
	float gap = -VERTEX.z + behind.z / behind.w;
	// Liseré plus vif sur les contours, pour lire la pose.
	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 1.5);
	ALBEDO = tint * (0.45 + 0.9 * rim);
	ALPHA = smoothstep(slack, slack + 0.6, gap) * strength * (0.7 + 0.5 * rim);
}
