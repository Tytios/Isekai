// Étoffe qui pend dans le dos : elle garde sa matière, et tout ce qui est derrière le corps flotte un peu.
// Le masque vient de la forme elle-même (loin derrière, et bas) : aucune pièce à part dans le modèle.
shader_type spatial;

uniform vec3 tone = vec3(0.5);
uniform float rough = 1.0;
// À quel point il avance : une cape traîne derrière celui qui court.
instance uniform float drag = 0.0;

void vertex() {
	float loose = smoothstep(0.12, 0.30, -VERTEX.z) * smoothstep(1.65, 0.55, VERTEX.y);
	float phase = MODEL_MATRIX[3].x * 1.3 + MODEL_MATRIX[3].z * 1.7;
	float wave = sin(TIME * (1.6 + 5.0 * drag) + VERTEX.y * 3.0 + phase);
	VERTEX.z -= loose * (0.03 + 0.03 * wave + drag * (0.34 + 0.07 * wave));
	VERTEX.y += loose * drag * 0.12;
	VERTEX.x += loose * sin(TIME * (1.1 + 3.0 * drag) + VERTEX.y * 2.0 + phase) * (0.025 + 0.05 * drag);
}

void fragment() {
	ALBEDO = tone * COLOR.rgb;
	ROUGHNESS = rough;
	SPECULAR = 0.3;
}
