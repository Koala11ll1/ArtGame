shader_type spatial;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Clothing and kit for the figures. Patterns live in object space, so every part gets its own blobs.
// 0 plain, 1 camouflage, 2 MOLLE webbing, 3 knit ribs, 4 check scarf.
uniform int pattern = 0;
uniform vec3 c0 : source_color = vec3(0.30, 0.31, 0.20);
uniform vec3 c1 : source_color = vec3(0.19, 0.24, 0.12);
uniform vec3 c2 : source_color = vec3(0.40, 0.33, 0.22);
uniform vec3 c3 : source_color = vec3(0.10, 0.10, 0.07);
uniform float scale = 9.0;
uniform float rough = 0.92;
// Moon-coloured edge light so figures read against the dark yard.
uniform float rim = 0.45;
// Skinned figures: the rest position is baked into UV (x, 1 - y) and UV2.x (z), so patterns don't swim when bones move.
uniform bool use_uv_pos = false;
// A builder's hi-vis vest painted over the jacket's torso (rest pose metres).
uniform bool vest = false;

varying vec3 lpos;

void vertex() {
	lpos = use_uv_pos ? vec3(UV.x, 1.0 - UV.y, UV2.x) : VERTEX;
}

void fragment() {
	vec3 col = c0;
	vec3 p = lpos * scale;
	if (pattern == 1) {
		float a = vnoise3(p) + 0.45 * vnoise3(p * 2.7 + 7.0);
		float b = vnoise3(p * 1.4 + 31.0) + 0.4 * vnoise3(p * 3.3 + 3.0);
		float c = vnoise3(p * 2.2 + 57.0) + 0.3 * vnoise3(p * 5.0 + 1.0);
		col = mix(col, c1, smoothstep(0.80, 0.84, a));
		col = mix(col, c2, smoothstep(0.92, 0.96, b));
		col = mix(col, c3, smoothstep(0.88, 0.92, c) * smoothstep(0.55, 0.7, a));
	} else if (pattern == 2) {
		// rows of 25 mm webbing with stitching gaps
		float row = fract(lpos.y * 38.0);
		float band = smoothstep(0.02, 0.1, row) * smoothstep(0.62, 0.54, row);
		float stitch = step(0.5, fract(lpos.x * 26.0 + lpos.z * 26.0));
		col = mix(c0 * 0.62, c0 * 1.12, band) * mix(1.0, 0.86, band * stitch * 0.5);
	} else if (pattern == 3) {
		float rib = 0.5 + 0.5 * sin(atan(lpos.x, lpos.z) * 46.0);
		col = c0 * (0.8 + 0.3 * rib);
	} else if (pattern == 4) {
		vec2 g = fract(vec2(lpos.x + lpos.z, lpos.y) * 30.0);
		float line = max(step(0.78, g.x), step(0.78, g.y));
		col = mix(c0, c1, line);
	}
	if (vest && abs(lpos.x) < 0.175 && lpos.y > 1.03 && lpos.y < 1.47) {
		col = abs(lpos.y - 1.17) < 0.022 ? vec3(0.62) : vec3(1.0, 0.17, 0.0); // reflective band, hi-vis orange
	}
	// weave and dirt
	col *= 0.88 + 0.2 * vnoise3(lpos * 140.0);
	col *= 0.85 + 0.15 * vnoise3(lpos * 6.0 + 11.0);
	ALBEDO = col;
	ROUGHNESS = rough;
	RIM = rim;
	RIM_TINT = 0.25;
}
