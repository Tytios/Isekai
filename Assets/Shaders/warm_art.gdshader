// Illustrations, portraits et icônes : le bleu nuit de leur fond devient brun, leurs lueurs cyan
// deviennent ocre. Le bleu est réservé à la magie : une carte de magie garde ses couleurs
// (« keep » = 1). Les fichiers d'image restent intacts.
shader_type canvas_item;

uniform float keep : hint_range(0.0, 1.0) = 0.0;
// Icônes : un objet franchement bleu (pierre de lune) le reste ; seul le fond sombre change.
uniform bool only_dark = false;

void fragment() {
	vec3 c = COLOR.rgb;
	float light = max(c.r, max(c.g, c.b));
	float blue = clamp((c.b - c.r) / max(light, 0.02), 0.0, 1.0);
	float amount = smoothstep(0.10, 0.42, blue) * (1.0 - keep);
	if (only_dark) {
		amount *= smoothstep(0.62, 0.40, light);
	}
	vec3 warm = mix(vec3(0.62, 0.40, 0.25), vec3(1.0, 0.80, 0.46), smoothstep(0.15, 0.85, light)) * light;
	COLOR.rgb = mix(c, warm, amount);
}
