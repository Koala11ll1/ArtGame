shader_type spatial;
// Unshaded: fires and the lobby spotlight must not bleach the player's colours into a white glow
render_mode cull_disabled, unshaded;

uniform sampler2D design : source_color, filter_linear_mipmap, repeat_disable;
varying float fold;

void vertex() {
	float u = UV.x;
	float phase = 9.0 * u - 4.8 * TIME + MODEL_MATRIX[3].x;
	float wave = sin(phase) + 0.22 * sin(phase * 2.0);
	fold = u * cos(phase);
	VERTEX.z += 0.54 * u * wave;
	VERTEX.y += u * (0.18 * cos(phase) - 0.15);
}

void fragment() {
	if (UV.x > 0.79 + 0.42 * abs(UV.y - 0.5)) discard;
	ALBEDO = texture(design, UV).rgb * (0.62 + 0.16 * fold);
}
