// Fond vivant des fenêtres : hexagones discrets qui dérivent, lueur au bas du cadre, reflet qui
// passe de temps en temps et quelques braises. Posé sur le fond uni du thème, jamais sous 100 %
// d'opacité : le texte reste lisible.
shader_type canvas_item;

uniform vec2 size_px = vec2(800.0, 600.0);
uniform vec4 accent : source_color = vec4(0.247, 0.663, 1.0, 1.0);
uniform vec4 ember : source_color = vec4(1.0, 0.62, 0.30, 1.0);

float hash(float n) {
	return fract(sin(n) * 43758.5453);
}

float hex_edge(vec2 p) {
	const vec2 s = vec2(1.0, 1.7320508);
	vec4 c = floor(vec4(p, p - vec2(0.5, 1.0)) / s.xyxy) + 0.5;
	vec4 l = vec4(p - c.xy * s, p - (c.zw + 0.5) * s);
	vec2 q = abs(dot(l.xy, l.xy) < dot(l.zw, l.zw) ? l.xy : l.zw);
	return 0.5 - max(dot(q, normalize(s)), q.x);
}

void fragment() {
	vec2 px = UV * size_px;
	float line = smoothstep(0.045, 0.0, hex_edge(px / 74.0 + vec2(TIME * 0.02, TIME * 0.035)));
	float low = smoothstep(0.35, 1.0, UV.y);
	float glow = line * 0.09 * (0.25 + low);
	glow += 0.10 * pow(UV.y, 6.0);
	// Reflet oblique : un passage toutes les neuf secondes environ.
	float sweep = fract(TIME / 9.0) * 2.4 - 0.7;
	glow += 0.05 * smoothstep(0.10, 0.0, abs(UV.x + UV.y * 0.25 - sweep));
	vec3 col = accent.rgb * glow;
	float alpha = glow;
	for (int i = 0; i < 12; i++) {
		float fi = float(i) + 1.0;
		float t = fract(TIME * (0.025 + 0.03 * hash(fi * 3.1)) + hash(fi * 7.7));
		vec2 at = vec2((hash(fi * 13.3) + 0.02 * sin(TIME * 0.7 + fi)) * size_px.x, (1.0 - t) * size_px.y);
		float spark = smoothstep(2.6, 0.0, length(px - at)) * sin(t * 3.14159) * 0.55;
		col += (hash(fi) > 0.5 ? ember.rgb : accent.rgb) * spark;
		alpha += spark;
	}
	COLOR = vec4(col / max(alpha, 0.001), clamp(alpha, 0.0, 1.0));
}
