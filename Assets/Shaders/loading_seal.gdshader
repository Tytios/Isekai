// Sceau d'éveil de l'écran de chargement : des hexagones de lumière qui se tracent à mesure que le monde
// se prépare, des poussières de mana aspirées vers le centre. Le tracé DIT la progression, il ne tourne pas à vide.
shader_type canvas_item;
render_mode blend_add;

#include "res://Assets/Shaders/eye_light.gdshaderinc"

uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float clock = 0.0;
uniform vec4 awakening : source_color = vec4(0.247, 0.663, 1.0, 1.0);
uniform vec4 frost : source_color = vec4(0.81, 0.94, 1.0, 1.0);

float hash(float n) {
	return fract(sin(n * 12.9898) * 43758.5453);
}

float noise(float x) {
	float i = floor(x);
	return mix(hash(i), hash(i + 1.0), smoothstep(0.0, 1.0, fract(x)));
}

float hexagon(vec2 p) {
	p = abs(p);
	return max(dot(p, vec2(0.8660254, 0.5)), p.y);
}

vec2 spin(vec2 p, float a) {
	return mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a))) * p;
}

// Trait de lumière : un cœur net, un halo large, tremblé comme de l'encre.
float stroke(float d, float width) {
	d = abs(d);
	return smoothstep(width, width * 0.35, d) + 0.0035 / (d + 0.012) * 0.55;
}

// Tour parcouru depuis le haut, 0 à 1.
float turn(vec2 p) {
	return fract(atan(p.x, -p.y) / TAU + 1.0);
}

vec3 ring(vec2 p, float radius, float width, float part) {
	float wobble = (noise(atan(p.y, p.x) * 9.0 + radius * 40.0) - 0.5) * 0.006;
	float at = turn(p);
	float drawn = smoothstep(part + 0.002, part - 0.004, at);
	float line = stroke(hexagon(p) - radius + wobble, width);
	// Le tracé à venir affleure à peine ; la pointe de la plume brûle.
	float tip = part > 0.001 && part < 0.999 ? exp(-abs(at - part) * 60.0) * line : 0.0;
	return eye(awakening.rgb) * line * mix(0.10, 0.95, drawn) + eye(frost.rgb) * tip * 1.6;
}

void fragment() {
	vec2 p = (UV - 0.5) * 2.0;
	float r = length(p);
	vec3 light = vec3(0.0);
	light += ring(spin(p, 0.0), 0.72, 0.010, clamp(progress * 1.6, 0.0, 1.0));
	light += ring(spin(p, TAU / 12.0), 0.58, 0.007, clamp(progress * 1.6 - 0.25, 0.0, 1.0));
	light += ring(spin(p, clock * 0.10), 0.36, 0.008, clamp(progress * 1.8 - 0.65, 0.0, 1.0));
	light += ring(spin(p, -clock * 0.16), 0.24, 0.006, clamp(progress * 2.0 - 1.0, 0.0, 1.0));

	// Six cristaux aux sommets : ils s'allument l'un après l'autre.
	for (int i = 0; i < 6; i++) {
		float a = (float(i) + 0.5) * TAU / 6.0;
		vec2 at = vec2(sin(a), -cos(a)) * 0.80;
		float lit = smoothstep(float(i) / 6.0, float(i) / 6.0 + 0.10, progress);
		vec2 q = spin(p - at, -a);
		float gem = abs(q.x) * 1.7 + abs(q.y);
		light += mix(eye(awakening.rgb) * 0.18, eye(frost.rgb), lit) * smoothstep(0.052, 0.040, gem) * (0.55 + 0.45 * step(q.x, 0.0));
		light += eye(awakening.rgb) * lit * 0.010 / (gem + 0.03) * (0.8 + 0.2 * sin(clock * 3.0 + float(i)));
	}

	// Signes gravés entre les deux grands hexagones : de petites barres, jamais une écriture réelle.
	float n = 36.0;
	float slot = floor(turn(p) * n);
	float local = abs(fract(turn(p) * n) - 0.5);
	float tall = 0.012 + 0.030 * hash(slot + 3.0);
	float mark = smoothstep(0.10, 0.05, local) * smoothstep(tall, tall - 0.008, abs(r - 0.525));
	light += eye(awakening.rgb) * mark * mix(0.10, 0.85, smoothstep(slot / n, slot / n + 0.05, progress));

	// Poussières aspirées en spirale.
	for (int i = 0; i < 26; i++) {
		float k = float(i) + 1.0;
		float life = fract(clock * (0.10 + 0.12 * hash(k)) + hash(k * 3.1));
		float far = mix(1.0, 0.04, life * life);
		float a = hash(k * 7.7) * TAU + life * 2.6;
		float d = length(p - vec2(cos(a), sin(a)) * far);
		light += mix(eye(awakening.rgb), eye(frost.rgb), hash(k * 5.3)) * (0.0016 / (d + 0.004)) * sin(life * PI) * (0.35 + progress);
	}

	// Le cœur respire, et grossit avec le monde.
	light += eye(awakening.rgb) * exp(-r * r * mix(90.0, 14.0, progress)) * (0.35 + 0.5 * progress) * (0.9 + 0.1 * sin(clock * 2.2));
	light *= smoothstep(1.0, 0.86, r);
	COLOR = vec4(shown(light), 1.0);
}
