shader_type spatial;

#include "res://assets/shaders/common_noise.gdshaderinc"

uniform vec3 wood_color : source_color = vec3(0.26, 0.17, 0.10);
uniform float plank_width = 0.22;

void fragment() {
	float plank = floor(UV.x / plank_width);
	float id = hash12(vec2(plank, 1.0));
	float grain = vnoise(vec2(UV.x * 40.0, UV.y * 1.5 + id * 10.0));
	float seam = 1.0 - smoothstep(0.0, 0.015, min(fract(UV.x / plank_width), 1.0 - fract(UV.x / plank_width)) * plank_width);
	vec3 col = wood_color * (0.75 + 0.4 * id) * (0.8 + 0.35 * grain);
	col *= 1.0 - seam * 0.6;
	ALBEDO = col;
	ROUGHNESS = 0.85;
}
