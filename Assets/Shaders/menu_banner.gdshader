// Bandeau illustré d'une fenêtre : l'image respire lentement (léger zoom), se fond dans la fenêtre
// par le bas et s'assombrit sous le titre. L'image d'origine n'est jamais modifiée : le cadrage se
// fait ici.
shader_type canvas_item;

uniform vec2 size_px = vec2(800.0, 130.0);
uniform vec2 image_px = vec2(1216.0, 832.0);
// Hauteur de l'image à montrer (0 : haut, 1 : bas).
uniform float focus = 0.5;

void fragment() {
	float zoom = 1.06 + 0.05 * sin(TIME * 0.22);
	float shown = (size_px.y / size_px.x) * (image_px.x / image_px.y);
	vec2 span = vec2(1.0, shown) / zoom;
	vec2 origin = vec2(0.5 - span.x * 0.5 + 0.012 * sin(TIME * 0.13), clamp(focus - span.y * 0.5, 0.0, 1.0 - span.y));
	vec3 art = texture(TEXTURE, origin + UV * span).rgb;
	art *= mix(1.0, 0.45, smoothstep(0.35, 0.95, UV.y));
	float alpha = smoothstep(1.0, 0.72, UV.y);
	COLOR = vec4(art * 1.12, alpha);
}
