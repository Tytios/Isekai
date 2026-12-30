// Eau du monde : nappe sombre, vaguelettes en facettes, liseré d'écume près des berges.
shader_type spatial;
render_mode cull_back, diffuse_burley, shadows_disabled;

#include "res://Assets/Shaders/world_fog.gdshaderinc"

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
uniform vec3 shallow : source_color = vec3(0.10, 0.27, 0.30);
uniform vec3 deep : source_color = vec3(0.02, 0.07, 0.12);

// Reflets : pas de la recherche dans l'image (0 : le ciel seulement), et couleur du ciel.
uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;
uniform int reflect_steps = 28;
uniform vec3 sky_color : source_color = vec3(0.3, 0.35, 0.4);

// Eau vivante (option) : écume en festons, lumière qui danse sur le fond, scintillement, ronds autour du héros.
uniform bool rich = true;
uniform vec3 hero = vec3(0.0, -1000.0, 0.0);

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	VERTEX.y += (sin(TIME * 0.9 + world_position.x * 0.7) + sin(TIME * 1.3 + world_position.z * 0.9 + world_position.x * 0.3)) * 0.05;
	world_position.y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

float scene_depth(vec2 uv, mat4 inv_projection) {
	vec4 at = inv_projection * vec4(uv * 2.0 - 1.0, texture(depth_texture, uv).r, 1.0);
	return at.z / at.w;
}

// Suit le rayon réfléchi dans l'image déjà dessinée. Hors de l'écran ou dans le ciel : la couleur du ciel.
vec3 mirror(vec3 from, vec3 ray, mat4 projection, mat4 inv_projection, float jitter) {
	float stride = 0.22;
	vec3 at = from + ray * stride * jitter;
	for (int i = 0; i < reflect_steps; i++) {
		vec3 next = at + ray * stride;
		vec4 clip = projection * vec4(next, 1.0);
		vec2 uv = clip.xy / clip.w * 0.5 + 0.5;
		if (clip.w <= 0.0 || uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
			break;
		}
		float gap = scene_depth(uv, inv_projection) - next.z;
		if (gap > 0.0 && gap < 0.4 + stride * 2.0) {
			// On resserre entre les deux derniers pas.
			vec3 low = at;
			vec3 high = next;
			for (int k = 0; k < 4; k++) {
				vec3 mid = (low + high) * 0.5;
				vec4 c = projection * vec4(mid, 1.0);
				uv = c.xy / c.w * 0.5 + 0.5;
				if (scene_depth(uv, inv_projection) > mid.z) { high = mid; } else { low = mid; }
			}
			vec2 edge = smoothstep(vec2(0.0), vec2(0.12), uv) * smoothstep(vec2(0.0), vec2(0.12), 1.0 - uv);
			return mix(sky_color, texture(screen_texture, uv).rgb, edge.x * edge.y);
		}
		at = next;
		stride *= 1.17;
	}
	return sky_color;
}

void fragment() {
	float raw = texture(depth_texture, SCREEN_UV).r;
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	float thickness = max(0.0, VERTEX.z - behind.z / behind.w);
	// Normale de la facette, pour des reflets francs.
	NORMAL = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
	vec3 albedo = mix(shallow, deep, clamp(thickness * 0.45, 0.0, 1.0));
	float foam = 1.0 - smoothstep(0.05, 0.35 + 0.15 * sin(TIME * 1.1 + world_position.x), thickness);
	albedo = mix(albedo, vec3(0.45, 0.52, 0.55), foam * 0.5);
	vec3 sparkle = vec3(0.0);
	if (rich) {
		vec2 spot = world_position.xz;
		float drift = fog_noise(spot * 0.8 + TIME * 0.10) - 0.5;
		// L'écume avance et recule par vagues parallèles à la berge, déchirées par le bruit.
		float crest = sin(thickness * 9.0 - TIME * 1.1 + drift * 5.0);
		float lace = smoothstep(0.55, 0.95, crest) * (1.0 - smoothstep(0.25, 1.1, thickness)) * smoothstep(0.42, 0.66, fog_noise(spot * 3.1 - TIME * 0.12)) * 0.7;
		foam = max(foam, lace);
		// Ronds dans l'eau, là où marche le héros.
		float ring = distance(spot, hero.xz);
		float wade = (1.0 - smoothstep(0.3, 2.4, ring)) * step(abs(world_position.y - hero.y), 0.9);
		foam = max(foam, wade * smoothstep(0.75, 1.0, sin(ring * 11.0 - TIME * 5.0)));
		albedo = mix(albedo, vec3(0.62, 0.68, 0.68), foam * 0.35);
		// Mailles de lumière sur les hauts-fonds : deux bruits qui se croisent.
		float net = 1.0 - abs(fog_noise(spot * 1.7 + TIME * 0.22) - fog_noise(spot * 1.9 - TIME * 0.18)) * 3.2;
		sparkle += shallow * pow(clamp(net, 0.0, 1.0), 6.0) * (1.0 - smoothstep(0.1, 1.5, thickness)) * 0.55 * (1.0 - foam);
		// Éclats de ciel, surtout en regardant loin.
		float glint = fog_hash(floor(spot * 9.0)) * 0.6 + 0.4 * fog_noise(spot * 2.3 + TIME * 0.9);
		sparkle += sky_color * smoothstep(0.90, 0.97, glint) * smoothstep(0.0, 1.0, sin(TIME * 2.6 + fog_hash(floor(spot * 9.0) + 7.0) * 6.28)) * smoothstep(0.4, 1.6, thickness) * 1.6;
	}
	vec3 emission = sparkle;
	float seen = fog_seen(world_position);
	fog_apply(seen, albedo, emission);
	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = mix(1.0, 0.12, smoothstep(0.5, 0.9, seen));
	SPECULAR = 0.5 * smoothstep(0.3, 0.9, seen);
	// La houle casse un peu le reflet, sans l'éparpiller en miettes.
	vec3 up = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	vec3 face = normalize(mix(up, NORMAL, 0.3));
	vec3 look = normalize(VERTEX);
	float grazing = 0.05 + 0.75 * pow(1.0 - max(dot(-look, face), 0.0), 3.0);
	grazing *= smoothstep(0.6, 0.95, seen) * (1.0 - foam * 0.7);
	if (grazing > 0.01) {
		float jitter = 0.5 + fract(52.9829189 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711056, 0.00583715))));
		EMISSION += mirror(VERTEX, reflect(look, face), PROJECTION_MATRIX, INV_PROJECTION_MATRIX, jitter) * grazing;
		ALBEDO *= 1.0 - grazing;
	}
	ALPHA = mix(1.0, clamp(0.45 + thickness * 0.5, 0.0, 0.96), smoothstep(0.1, 0.5, seen));
}
