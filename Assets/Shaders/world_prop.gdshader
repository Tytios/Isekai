// Décor du monde (arbres, rochers, herbes) : couleur unie de la palette, vent, brouillard de
// guerre. Ce qui frôle la caméra se dissout ; le héros caché se voit en silhouette (silhouette.gdshader).
shader_type spatial;
render_mode cull_disabled, diffuse_burley;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

uniform vec3 tint : source_color = vec3(1.0);
uniform vec3 glow : source_color = vec3(0.0);
uniform float glow_energy = 0.0;
uniform float surface_roughness = 1.0;
uniform float surface_metallic = 0.0;
// Balancement au vent, en mètres par mètre de hauteur.
uniform float sway = 0.0;
// Les herbes prennent l'éclairage du sol (normale vers le haut), sinon elles scintillent.
uniform bool ground_lit = false;

// Héros (repère du monde) : ce qui le cache à la caméra s'efface.
uniform vec3 hero = vec3(0.0, -1000.0, 0.0);

varying vec3 world_position;
varying float shade;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float height = length(MODEL_MATRIX[1].xyz) * max(VERTEX.y, 0.0);
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float gust = sin(TIME * 1.1 + origin.x * 0.21 + origin.z * 0.17) + 0.45 * sin(TIME * 2.7 + origin.x * 0.9);
	world_position.xz += vec2(0.8, 0.45) * gust * height * sway;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world_position, 1.0)).xyz;
	if (ground_lit) {
		NORMAL = normalize(inverse(mat3(MODEL_MATRIX)) * vec3(0.0, 1.0, 0.0));
	}
	// Chaque arbre a sa nuance, le pied des herbes est plus sombre que la pointe.
	shade = 0.82 + 0.36 * fog_hash(origin.xz * 16.0);
	shade *= ground_lit ? mix(0.55, 1.35, clamp(VERTEX.y * 2.2, 0.0, 1.0)) : 1.0;
}

void fragment() {
	// La projection de l'ombre (orthogonale) ne doit pas être percée, sinon l'arbre perd son ombre.
	// Sans héros à dégager (les pavés d'une place), rien ne s'efface : le sol ne cache personne.
	if (PROJECTION_MATRIX[3][3] < 0.5 && hero.y > -900.0) {
		vec3 target = (VIEW_MATRIX * vec4(hero, 1.0)).xyz;
		// Plus la caméra recule, plus elle passe au-dessus des cimes : tout ce premier plan s'efface.
		float near = max(3.0, min(length(target), 45.0) * 0.5);
		float hole = 1.0 - smoothstep(near, near * 1.4 + 2.8, length(VERTEX));
		// Couloir de vue : un cône qui s'élargit de la caméra vers le héros.
		float along = dot(VERTEX, target) / max(dot(target, target), 0.01);
		if (along > 0.0 && along < 0.93) {
			float gap = length(VERTEX - target * along);
			hole = max(hole, 1.0 - smoothstep(2.0, 3.2, gap));
		}
		// Trame ordonnée : une transparence sans tri, compatible avec les ombres et le SSAO.
		float dither = fract(52.9829189 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711056, 0.00583715))));
		if (hole > dither) {
			discard;
		}
	}
	// Ombre de contact peinte dans les sommets par Blender (blanc quand le modèle n'en a pas).
	vec3 albedo = tint * shade * COLOR.rgb;
	vec3 up = (INV_VIEW_MATRIX * vec4(FRONT_FACING || ground_lit ? NORMAL : -NORMAL, 0.0)).xyz;
	season_apply(up.y * (ground_lit ? 0.62 : 1.0), world_position.xz, albedo);
	vec3 emission = glow * glow_energy;
	fog_apply(fog_seen(world_position), albedo, emission);
	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = surface_roughness;
	METALLIC = surface_metallic;
	SPECULAR = 0.25;
	if (!FRONT_FACING && !ground_lit) {
		NORMAL = -NORMAL;
	}
}
