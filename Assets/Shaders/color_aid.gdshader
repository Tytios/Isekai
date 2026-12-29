shader_type canvas_item;
render_mode unshaded;

// Aide aux daltoniens : ce que l'œil ne distingue pas (l'écart entre l'image et ce qu'il en perçoit) est
// reporté sur des teintes qu'il voit. Méthode courante (« daltonisation », Fidaner et al. 2005).
uniform sampler2D screen : hint_screen_texture, filter_nearest, repeat_disable;
// 1 : rouge (protan), 2 : vert (deutan), 3 : bleu (tritan).
uniform int aid = 0;
// Sortie HDR : l'image arrive en lumière « linéaire », ce calcul attend celle de l'œil.
uniform bool hdr = false;

const mat3 TO_LMS = mat3(vec3(17.8824, 3.45565, 0.0299566), vec3(43.5161, 27.1554, 0.184309), vec3(4.11935, 3.86714, 1.46709));
const mat3 TO_RGB = mat3(vec3(0.0809444479, -0.0102485335, -0.000365296938), vec3(-0.130504409, 0.0540193266, -0.00412161469), vec3(0.116721066, -0.113614708, 0.693511405));

vec3 seen(vec3 color) {
	vec3 lms = TO_LMS * color;
	if (aid == 1) {
		lms.x = 2.02344 * lms.y - 2.52581 * lms.z;
	} else if (aid == 2) {
		lms.y = 0.494207 * lms.x + 1.24827 * lms.z;
	} else {
		lms.z = -0.395913 * lms.x + 0.801109 * lms.y;
	}
	return TO_RGB * lms;
}

void fragment() {
	vec3 light = texture(screen, SCREEN_UV).rgb;
	vec3 color = hdr ? pow(clamp(light, 0.0, 1.0), vec3(1.0 / 2.2)) : light;
	vec3 lost = color - seen(color);
	vec3 shifted = aid == 3
		? vec3(lost.r + 0.7 * lost.b, lost.g + 0.7 * lost.b, 0.0)
		: vec3(0.0, 0.7 * lost.r + lost.g, 0.7 * lost.r + lost.b);
	color = clamp(color + shifted, 0.0, 1.0);
	COLOR = vec4(hdr ? pow(color, vec3(2.2)) + max(light - 1.0, 0.0) : color, 1.0);
}
