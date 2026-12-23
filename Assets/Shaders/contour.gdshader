// Contour d'un objet avec lequel on peut interagir : le modèle, un peu gonflé et vu de l'intérieur.
// L'épaisseur est donnée en pixels : elle reste la même de près comme de loin.
// Les normales doivent être lissées (voir Contour.cs), sinon le trait se déchire aux arêtes.
shader_type spatial;
render_mode unshaded, cull_front, shadows_disabled, fog_disabled;

uniform vec3 tint : source_color = vec3(1.0, 0.784, 0.341);
uniform float width = 2.0;
uniform float energy = 1.0;
uniform float pulse = 0.0;
// Recul de la coque, en mètres : les parties du modèle proches entre elles la cachent, seule la silhouette reste.
uniform float recess = 0.35;

void vertex() {
	vec4 clip = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	vec2 way = (PROJECTION_MATRIX * vec4(MODELVIEW_NORMAL_MATRIX * NORMAL, 0.0)).xy;
	// À l'écran, pas dans l'espace de projection : l'image est plus large que haute.
	way *= VIEWPORT_SIZE;
	float size = length(way);
	if (size > 0.0001) {
		clip.xy += way / size * width * (VIEWPORT_SIZE.y / 1080.0) * 2.0 / VIEWPORT_SIZE * clip.w;
	}
	vec4 back = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	back.z -= recess;
	back = PROJECTION_MATRIX * back;
	clip.z = back.z / back.w * clip.w;
	POSITION = clip;
}

void fragment() {
	ALBEDO = tint * energy * (1.0 + pulse * 0.35 * sin(TIME * 4.0));
}
