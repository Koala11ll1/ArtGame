shader_type spatial;
render_mode cull_disabled;

void vertex() {
	vec3 pos = MODEL_MATRIX[3].xyz;
	float bend = smoothstep(0.0, 0.65, VERTEX.y) * (1.0 - smoothstep(50.0, 110.0, distance(pos, CAMERA_POSITION_WORLD)));
	float gust = sin(dot(pos.xz, vec2(0.46, 0.21)) - TIME * 2.9);
	VERTEX.xz += vec2(0.12, 0.035) * bend * (gust + 0.28 * sin(TIME * 6.0 + pos.z));
}

void fragment() {
	ALBEDO = COLOR.rgb * vec3(1.07, 1.19, 0.95);
	ROUGHNESS = 0.9;
}
