// Case mise en évidence : un liseré franc et un voile léger, pour ne jamais masquer le terrain.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

uniform float apothem = 1.0;
uniform vec4 tint : source_color = vec4(1.0);

varying vec2 plane;

void vertex() {
	plane = VERTEX.xz;
}

void fragment() {
	// Distance au bord d'un hexagone « pointe en haut » (0 au centre, 1 sur les côtés).
	vec2 p = abs(plane) / apothem;
	float d = max(p.x, p.x * 0.5 + p.y * 0.8660254);
	float edge = smoothstep(0.80, 0.86, d);
	vec4 color = COLOR * tint;
	ALBEDO = color.rgb;
	ALPHA = color.a * mix(0.16 + 0.20 * d * d, 1.0, edge);
}
