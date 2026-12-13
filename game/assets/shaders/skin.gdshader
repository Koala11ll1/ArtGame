shader_type spatial;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Skin for the figures: tone, warmer cheeks and nose, optional stubble on the jaw (head space, face looks to -Z).
uniform vec3 tone : source_color = vec3(0.62, 0.45, 0.36);
uniform vec3 stubble_color : source_color = vec3(0.12, 0.09, 0.07);
uniform float stubble = 0.0;
uniform bool is_head = false;
// Skinned figures: the rest position is baked into UV (x, 1 - y) and UV2.x (z), so patterns don't swim when bones move.
uniform bool use_uv_pos = false;

varying vec3 lpos;

void vertex() {
	lpos = use_uv_pos ? vec3(UV.x, 1.0 - UV.y, UV2.x) : VERTEX;
}

void fragment() {
	vec3 col = tone * (0.93 + 0.12 * vnoise3(lpos * 60.0));
	if (is_head) {
		float front = smoothstep(-0.02, -0.08, lpos.z);
		// rosy cheeks and nose tip
		float cheek = exp(-pow(length(vec2(abs(lpos.x) - 0.055, lpos.y - 0.12)) / 0.03, 2.0)) * front;
		float nose = exp(-pow(length(vec2(lpos.x, lpos.y - 0.12)) / 0.02, 2.0)) * front;
		col = mix(col, col * vec3(1.15, 0.82, 0.78), clamp(cheek * 0.3 + nose * 0.35, 0.0, 1.0));
		// stubble: jaw, chin and upper lip, a bit of grain
		float jaw = smoothstep(0.125, 0.1, lpos.y) * smoothstep(0.02, 0.05, lpos.y) * smoothstep(0.02, -0.04, lpos.z);
		float grain = 0.6 + 0.4 * hash13(floor(lpos * 900.0));
		col = mix(col, stubble_color, clamp(jaw * stubble * grain, 0.0, 0.85));
	}
	ALBEDO = col;
	ROUGHNESS = 0.55;
	SSS_STRENGTH = 0.35;
	RIM = 0.3;
	RIM_TINT = 0.6;
}
