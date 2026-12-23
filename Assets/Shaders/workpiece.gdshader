shader_type spatial;
// Pièce sur l'enclume : elle se plie, chauffe au rouge et refroidit. Facettes nettes, quel que soit le pli.

uniform vec3 albedo : source_color = vec3(0.4);
uniform float roughness : hint_range(0.0, 1.0) = 0.5;
uniform float metallic : hint_range(0.0, 1.0) = 0.5;
// Pli : 1 = lame bien tordue, 0 = droite.
uniform float bend = 0.0;
// Chaleur : 0 = froide, 1 = orange vif.
uniform float heat : hint_range(0.0, 1.0) = 0.0;
varying float along;

void vertex() {
	float x = VERTEX.x;
	// Deux coudes opposés : une lame tordue n'est pas un arc régulier.
	VERTEX.y += bend * (0.045 * smoothstep(0.02, 0.24, x) - 0.012 * smoothstep(0.16, 0.30, x) + 0.018 * exp(-pow((x + 0.05) * 14.0, 2.0)));
	VERTEX.z += bend * (0.030 * sin(x * 11.0) + 0.05 * smoothstep(0.05, 0.30, x));
	along = x;
}

void fragment() {
	NORMAL = normalize(cross(dFdx(VERTEX), dFdy(VERTEX)));
	if (dot(NORMAL, VIEW) < 0.0) {
		NORMAL = -NORMAL;
	}
	// Le bout tenu reste sombre : seul ce qui sort du feu rougeoie.
	float glow = heat * smoothstep(-0.20, -0.02, along);
	vec3 hot = mix(vec3(0.75, 0.05, 0.01), vec3(1.0, 0.42, 0.08), glow);
	ALBEDO = mix(albedo, vec3(0.10, 0.03, 0.02), glow);
	ROUGHNESS = roughness;
	METALLIC = metallic * (1.0 - glow);
	EMISSION = hot * glow * glow * 2.6;
}
