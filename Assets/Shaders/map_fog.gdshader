shader_type canvas_item;

#include "res://Assets/Shaders/eye_light.gdshaderinc"
// Ce qu'on n'a jamais vu, sur la carte du héros : une brume d'encre qui dérive lentement. Elle suit la
// carte quand on la déplace (offset et zoom viennent de la feuille).

uniform vec2 offset = vec2(0.0);
uniform float zoom = 10.0;
uniform vec2 size = vec2(1000.0);
uniform vec4 deep : source_color = vec4(0.10, 0.14, 0.24, 1.0);
uniform vec4 pale : source_color = vec4(0.42, 0.48, 0.60, 1.0);

float hash(vec2 p) {
	// Sans sinus : sa précision varie d'une carte graphique à l'autre et laisse des carrés visibles.
	vec3 q = fract(vec3(mod(p, 512.0).xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 5; i++) {
		v += a * noise(p);
		p = p * 2.03 + vec2(17.0, 9.0);
		a *= 0.5;
	}
	return v;
}

void fragment() {
	vec2 at = ((UV - 0.5) * size / zoom - offset) * 0.10;
	vec2 drift = vec2(TIME * 0.02, -TIME * 0.013);
	float curl = fbm(at + drift);
	float cloud = fbm(at * 1.4 + vec2(curl * 2.2) - drift);
	// Des lignes de niveau dans la brume : elles se lisent comme un trait de plume.
	float ink = smoothstep(0.055, 0.0, abs(fract(cloud * 7.0) - 0.5)) * 0.20;
	COLOR = vec4(shown(mix(eye(deep.rgb), eye(pale.rgb), smoothstep(0.25, 0.85, cloud)) + ink * 0.5), 1.0);
}
