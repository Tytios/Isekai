// Une case de BD : le dessin apparaît comme une encre qui boit le papier, puis reste cerné d'une déchirure
// dont le bord luit. Le fichier d'origine n'est jamais modifié : cadrage et marges se règlent ici.
shader_type canvas_item;

#include "res://Assets/Shaders/eye_light.gdshaderinc"

#include "res://Assets/Shaders/paper_look.gdshaderinc"

uniform vec2 size_px = vec2(800.0, 500.0);
uniform vec2 image_px = vec2(1216.0, 832.0);
uniform vec2 focus = vec2(0.5);
uniform float zoom = 1.0;
// 0 : rien, 1 : dessin entier.
uniform float reveal : hint_range(0.0, 1.0) = 1.0;
// 1 : case en cours de lecture, 0 : déjà lue.
uniform float light : hint_range(0.0, 1.0) = 1.0;
uniform vec3 accent : source_color = vec3(0.45, 0.5, 0.58);
uniform float seed = 1.0;
// Marge claire autour des dessins, à ne pas montrer (part de l'image).
const float MARGIN = 0.045;

// Teinte du nœud, prise avant que Godot y mêle la texture : la case s'éteint avec la page et au fondu de fin.
varying vec4 tint;

void vertex() {
	tint = COLOR;
}

void fragment() {
	vec2 px = UV * size_px;
	float ratio = (size_px.x / size_px.y) / (image_px.x / image_px.y);
	vec2 span = (ratio > 1.0 ? vec2(1.0, 1.0 / ratio) : vec2(ratio, 1.0)) * (1.0 - 2.0 * MARGIN) / zoom;
	vec2 origin = clamp(focus - span * 0.5, vec2(MARGIN), vec2(1.0 - MARGIN) - span);
	vec3 art = eye(texture(TEXTURE, origin + UV * span).rgb);

	// Déchirure du bord, puis liseré de fibres claires.
	vec2 d = min(px, size_px - px);
	float edge = min(d.x, d.y) - 9.0 - (cloud(px * 0.035 + seed * 9.0) - 0.5) * 9.0 - (noise21(px * 0.23 + seed) - 0.5) * 3.5;
	float sheet = smoothstep(-0.8, 0.8, edge);
	float fibre = smoothstep(4.5, 1.5, edge + (noise21(px * 0.4) - 0.5) * 2.0);

	// L'encre se répand depuis le centre d'intérêt, en suivant les fibres.
	vec2 from = (UV - vec2(0.5)) * vec2(size_px.x / size_px.y, 1.0);
	float front = reveal * 1.75 - length(from) * 0.75 - cloud(px * 0.012 + seed * 3.0) * 0.8;
	float ink = smoothstep(0.0, 0.16, front);
	float wet = ink * (1.0 - smoothstep(0.10, 0.42, front)) * (1.0 - step(0.999, reveal));

	float grey = dot(art, vec3(0.30, 0.59, 0.11));
	art = mix(mix(vec3(grey), art, 0.25) * vec3(0.40, 0.46, 0.58), art, mix(0.45, 1.0, light));
	art = mix(art, vec3(0.012, 0.022, 0.05), wet * 0.85);
	vec3 color = mix(art, mix(vec3(0.62, 0.70, 0.82), eye(accent), 0.45) * mix(0.55, 1.0, light), fibre * 0.8);

	// Lueur qui déborde un peu de la feuille.
	float glow = exp(-max(-edge, 0.0) * 0.22) * (1.0 - sheet) * 0.55 * light * ink;
	COLOR = vec4(shown(mix(eye(accent), color, sheet) * eye(tint.rgb)), max(sheet * ink, glow) * tint.a);
}
