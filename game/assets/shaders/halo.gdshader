shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never;

varying float strength;

void vertex() {
	float scale = length(MODEL_MATRIX[0].xyz);
	float dist = length(MODELVIEW_MATRIX[3].xyz);
	strength = smoothstep(1.0, 4.0, dist) * (1.0 - smoothstep(85.0, 145.0, dist));
	strength *= 0.88 + 0.12 * sin(TIME * 9.0 + MODEL_MATRIX[3].x);
	MODELVIEW_MATRIX = mat4(vec4(scale,0,0,0), vec4(0,scale,0,0), vec4(0,0,scale,0), MODELVIEW_MATRIX[3]);
}

void fragment() {
	float falloff = max(0.0, 1.0 - length(UV * 2.0 - 1.0));
	ALBEDO = vec3(1.25, 0.31, 0.035);
	ALPHA = strength * falloff * falloff * falloff;
}
