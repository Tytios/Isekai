// Barre de chargement : une bande de parchemin de nuit aux bouts déchirés, où coule une encre de lumière.
shader_type canvas_item;

uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float clock = 0.0;
uniform vec2 size = vec2(640.0, 40.0);
uniform vec4 awakening : source_color = vec4(0.247, 0.663, 1.0, 1.0);
uniform vec4 frost : source_color = vec4(0.81, 0.94, 1.0, 1.0);
uniform vec4 night_low : source_color = vec4(0.02, 0.031, 0.063, 1.0);
uniform vec4 night_high : source_color = vec4(0.149, 0.204, 0.31, 1.0);

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = smoothstep(0.0, 1.0, fract(p));
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0)), f.x), f.y);
}

float fbm(vec2 p) {
	return noise(p) * 0.55 + noise(p * 2.1 + 7.0) * 0.3 + noise(p * 4.3 + 19.0) * 0.15;
}

void fragment() {
	vec2 px = UV * size;
	// Marge laissée à la lueur, bords rongés.
	float margin = 14.0;
	float rough = (fbm(px * 0.10) - 0.5) * 7.0 + (noise(px * 0.45) - 0.5) * 2.0;
	vec2 from_edge = min(px, size - px) - margin;
	float inside = min(from_edge.x, from_edge.y) + rough;
	float paper = smoothstep(-0.7, 0.7, inside);

	vec3 sheet = mix(night_low.rgb, night_high.rgb, fbm(px * 0.035) * 0.75);
	float span = size.x - margin * 2.0;
	float at = (px.x - margin) / span;
	// Le front de l'encre n'est pas droit : il s'étale dans les fibres.
	float front = progress + (fbm(vec2(px.y * 0.16, clock * 0.9)) - 0.5) * 0.022 * step(0.001, progress);
	float full = smoothstep(front + 0.003, front - 0.003, at);

	float flow = fbm(vec2(px.x * 0.030 - clock * 1.7, px.y * 0.11 + sin(clock * 0.7) * 0.4));
	float vein = smoothstep(0.12, 0.0, abs(flow - 0.5));
	vec3 ink = awakening.rgb * (0.34 + 0.55 * flow) + frost.rgb * vein * 0.55;
	float head = exp(-abs(at - front) * span / 11.0) * step(0.001, progress);
	vec3 col = mix(sheet, ink, full * 0.92) + frost.rgb * head * (at < front ? 1.0 : 0.45);

	// Liseré de lumière le long de la déchirure, plus vif là où l'encre est passée.
	float rim = exp(-abs(inside) / 1.6);
	col += awakening.rgb * rim * mix(0.35, 1.0, full);
	float halo = exp(min(inside, 0.0) / 5.0) * (1.0 - paper) * mix(0.10, 0.55, full + head * 0.5);

	// Étincelles qui s'échappent de la pointe.
	float sparks = 0.0;
	for (int i = 0; i < 12; i++) {
		float k = float(i);
		float life = fract(clock * (0.7 + 0.5 * hash(vec2(k, 1.0))) + hash(vec2(k, 2.0)));
		vec2 where = vec2(margin + front * span - life * (18.0 + 40.0 * hash(vec2(k, 3.0))), size.y * 0.5 + (hash(vec2(k, 4.0)) - 0.5) * size.y * (0.4 + 0.9 * life));
		sparks += (1.0 - life) * smoothstep(1.7, 0.2, length(px - where));
	}
	sparks *= step(0.001, progress) * step(progress, 0.999);
	col += frost.rgb * sparks;
	float alpha = clamp(paper + halo + sparks, 0.0, 1.0);
	COLOR = vec4(mix(awakening.rgb, col, max(paper, sparks)), alpha);
}
