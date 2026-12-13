shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Billboard smoke puffs for particles. COLOR comes from the particle color ramp.
uniform vec3 smoke_color : source_color = vec3(0.12, 0.11, 0.10);
uniform float emission = 0.0;

varying vec2 seed;

void vertex() {
	seed = INSTANCE_CUSTOM.xy;
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0), vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
}

void fragment() {
	vec2 c = UV - 0.5;
	float r = length(c) * 2.0;
	float n = fbm2(UV * 4.0 + vec2(seed.x * 13.0, seed.y * 7.0));
	float a = (1.0 - smoothstep(0.35, 1.0, r + (n - 0.5) * 0.6)) * COLOR.a;
	ALBEDO = smoke_color * COLOR.rgb * (0.7 + 0.5 * n);
	EMISSION = COLOR.rgb * emission * (1.0 - r);
	ALPHA = clamp(a, 0.0, 1.0);
	ROUGHNESS = 1.0;
}
