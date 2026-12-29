// Barre de chargement : une fine gorge aux bouts taillés en pointe, où monte une lumière lisse.
// Ni bruit ni étincelles : un dégradé, un filet, un reflet lent.
shader_type canvas_item;

#include "res://Assets/Shaders/eye_light.gdshaderinc"

uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float clock = 0.0;
uniform vec2 size = vec2(640.0, 40.0);
uniform vec4 awakening : source_color = vec4(0.247, 0.663, 1.0, 1.0);
uniform vec4 frost : source_color = vec4(0.81, 0.94, 1.0, 1.0);
uniform vec4 night : source_color = vec4(0.018, 0.030, 0.066, 1.0);
uniform vec4 deep : source_color = vec4(0.055, 0.20, 0.50, 1.0);

// Demi-hauteur de la gorge, et place laissée autour pour la lueur.
const float HALF = 7.0;
const float MARGIN = 20.0;

// Distance (en pixels, négative dedans) à un long hexagone couché.
float slot(vec2 p, float half_width, float half_height) {
	p = abs(p);
	float tip = dot(p - vec2(half_width, 0.0), normalize(vec2(1.0, 0.75)));
	return max(p.y - half_height, tip);
}

void fragment() {
	vec2 p = (UV - 0.5) * size;
	float reach = size.x * 0.5 - MARGIN;
	float soft = max(fwidth(p.y), 0.001);

	// Le filet, puis la gorge un peu en retrait.
	float outer = slot(p, reach, HALF);
	float border = 1.0 - smoothstep(0.0, soft, abs(outer) - 0.6);
	float body = 1.0 - smoothstep(-soft, 0.0, outer);
	float inner = slot(p, reach - 4.0, HALF - 3.0);
	float channel = 1.0 - smoothstep(-soft, 0.0, inner);

	// Le remplissage finit en biseau, comme les bouts de la gorge.
	float start = -reach + 4.0;
	float front = mix(start, reach - 4.0, progress);
	float ahead = p.x + abs(p.y) * 0.75 - front;
	float full = channel * (1.0 - smoothstep(-soft, soft, ahead)) * step(0.001, progress);

	float along = clamp((p.x - start) / max(front - start, 1.0), 0.0, 1.0);
	vec3 light = mix(eye(deep.rgb), eye(awakening.rgb), smoothstep(0.0, 0.85, along));
	light = mix(light, eye(frost.rgb), smoothstep(0.80, 1.0, along) * 0.75);
	// Un volume discret : plus clair en haut, plus sombre en bas.
	light *= 1.0 - 0.28 * smoothstep(-HALF, HALF, p.y);
	// Un reflet large et doux glisse de temps en temps.
	float sweep = (fract(clock * 0.28) * 1.6 - 0.3) * (front - start) + start;
	light += eye(frost.rgb) * 0.22 * exp(-pow((p.x - sweep) / 46.0, 2.0));

	vec3 col = mix(eye(night.rgb), light, full);
	col = mix(col, mix(eye(awakening.rgb) * 0.55, eye(frost.rgb), 0.25 * step(ahead, 0.0)), border);
	float alpha = max(body * 0.88, border * 0.85);

	// La lueur ne déborde que là où la lumière est passée, et un peu plus à sa pointe.
	float passed = 1.0 - smoothstep(-4.0, 10.0, ahead);
	float halo = exp(-max(outer, 0.0) / 6.0) * passed * 0.20 * step(0.001, progress);
	halo += exp(-length(vec2((p.x - front) * 0.8, p.y)) / 9.0) * 0.42 * smoothstep(0.0, 0.03, progress);
	halo *= 1.0 - smoothstep(size.y * 0.5 - 8.0, size.y * 0.5, abs(p.y));
	col = mix(eye(awakening.rgb), col, alpha) + eye(frost.rgb) * halo * 0.35 * alpha;
	COLOR = vec4(shown(col), max(alpha, halo * (1.0 - alpha)));
}
