// Étalonnage final (sous l'interface) : ombres froides et lumières chaudes, contraste en S, détails
// raffermis, vignette et grain léger. C'est ce qui donne le ton « aventure sombre ».
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear;
// 0,5 = neutre.
uniform vec3 shadow_tint = vec3(0.45, 0.49, 0.56);
uniform vec3 highlight_tint = vec3(0.55, 0.52, 0.46);
uniform float contrast = 0.32;
uniform float saturation = 0.92;
uniform float vignette = 0.42;
uniform float grain = 0.022;
uniform float sharpness = 0.22;
// Réglage du joueur : 1 = tel quel, plus haut = les ombres s'ouvrent (le noir et le blanc ne bougent pas).
// L'image d'origine ouvre déjà un peu les ombres (OPEN), choisi en images sur les sous-bois, la nuit et les donjons.
const float OPEN = 1.2;
uniform float brightness = 1.0;

// Sortie HDR : l'image arrive en lumière « linéaire » et peut dépasser le blanc. L'étalonnage travaille sur la part
// ordinaire, comme toujours ; ce qui dépasse est remis tel quel par-dessus.
uniform bool hdr = false;

vec3 to_eye(vec3 c) {
	return mix(1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, c * 12.92, vec3(lessThan(c, vec3(0.0031308))));
}

vec3 to_light(vec3 c) {
	return mix(pow((max(c, vec3(0.0)) + 0.055) / 1.055, vec3(2.4)), c / 12.92, vec3(lessThan(c, vec3(0.04045))));
}

vec3 read(vec2 at) {
	vec3 c = texture(screen, at).rgb;
	return hdr ? to_eye(clamp(c, 0.0, 1.0)) : c;
}

float luma(vec3 c) {
	return dot(c, vec3(0.2126, 0.7152, 0.0722));
}

void fragment() {
	vec2 px = SCREEN_PIXEL_SIZE;
	vec3 color = read(SCREEN_UV);
	vec3 around = 0.25 * (read(SCREEN_UV + vec2(px.x, 0.0)) + read(SCREEN_UV - vec2(px.x, 0.0))
		+ read(SCREEN_UV + vec2(0.0, px.y)) + read(SCREEN_UV - vec2(0.0, px.y)));
	color = max(color + clamp((color - around) * sharpness, -0.05, 0.05), 0.0);

	float light = luma(color);
	// Virage partiel : la teinte ne touche presque pas les tons moyens (la peau reste naturelle).
	color += (shadow_tint - 0.5) * 0.42 * (1.0 - smoothstep(0.0, 0.5, light)) * smoothstep(0.0, 0.12, light);
	color += (highlight_tint - 0.5) * 0.55 * smoothstep(0.35, 0.95, light);
	color = mix(vec3(luma(color)), color, saturation);
	color = clamp(color, 0.0, 1.0);
	color = mix(color, color * color * (3.0 - 2.0 * color), contrast);

	vec2 from_center = (SCREEN_UV - 0.5) * vec2(1.0, 0.85);
	color *= 1.0 - vignette * smoothstep(0.18, 0.85, dot(from_center, from_center) * 2.2);
	color = pow(max(color, 0.0), vec3(1.0 / (brightness * OPEN)));
	float noise = fract(sin(dot(floor(FRAGCOORD.xy) + fract(TIME) * 97.0, vec2(12.9898, 78.233))) * 43758.5453) - 0.5;
	color += noise * grain * (1.0 - 0.6 * light);
	if (hdr) {
		color = to_light(color) + max(texture(screen, SCREEN_UV).rgb - 1.0, 0.0);
	}
	COLOR = vec4(color, 1.0);
}
