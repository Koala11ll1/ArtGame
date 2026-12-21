shader_type spatial;
render_mode unshaded, cull_disabled;

varying vec3 heat;

void vertex() {
	float seed = dot(MODEL_MATRIX[3].xz, vec2(0.73, 1.31));
	float dist = length(MODELVIEW_MATRIX[3].xyz);
	if (UV.x < 0.0) {
		// Each spark is a tiny triangle with a common seed on all three corners.
		float phase = seed - UV.x * 2.4;
		float age = fract(TIME * (0.65 + 0.13 * sin(phase)) + phase);
		float size = (1.0 - smoothstep(25.0, 65.0, dist)) * sin(age * PI);
		VERTEX *= size;
		VERTEX += vec3(0.32 * sin(phase + age * 4.0) + age * 0.4,
			0.26 + 2.1 * age, 0.28 * cos(phase + age * 3.0));
		heat = vec3(6.0, 1.8, 0.14) * (1.0 - age);
	} else {
		float h = VERTEX.y;
		float phase = seed + dot(VERTEX.xz, vec2(8.0, 13.0));
		float pulse = sin(TIME * 9.0 + phase) + 0.5 * sin(TIME * 16.0 - phase);
		VERTEX.y += h * pulse * 0.16;
		VERTEX.xz += h * h * vec2(0.11 + 0.15 * sin(TIME * 6.0 + seed), 0.09 * pulse);
		heat = mix(vec3(6.5, 3.3, 0.6), vec3(3.0, 0.19, 0.01), smoothstep(0.0, 0.86, h));
		heat *= 1.0 + pulse * 0.11;
		VERTEX *= 1.0 - smoothstep(110.0, 170.0, dist);
	}
}

void fragment() {
	ALBEDO = heat;
}
