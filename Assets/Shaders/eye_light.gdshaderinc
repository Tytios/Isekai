// Sortie HDR : le moteur attend alors de l'interface une lumière « linéaire », et lui donne ses couleurs ainsi.
// Nos effets sont réglés à l'œil, sur l'image ordinaire : ils ramènent ce qu'ils lisent par eye(), calculent
// comme toujours, puis rendent le résultat par shown(). Sans HDR, les deux ne changent rien.

// Le témoin : le moteur ne l'assombrit que dans une fenêtre HDR, ce qui nous dit où l'on dessine.
uniform vec3 half_tone : source_color = vec3(0.5);

vec3 eye(vec3 c) {
	return half_tone.r > 0.4 ? c : mix(1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, c * 12.92, vec3(lessThan(c, vec3(0.0031308))));
}

vec3 shown(vec3 c) {
	return half_tone.r > 0.4 ? c : mix(pow((max(c, vec3(0.0)) + 0.055) / 1.055, vec3(2.4)), c / 12.92, vec3(lessThan(c, vec3(0.04045))));
}
