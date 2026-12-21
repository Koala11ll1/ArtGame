shader_type spatial;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Shingles along UV.y (meters), staggered rows.
uniform vec3 tile_color : source_color = vec3(0.22, 0.12, 0.09);
uniform vec2 tile_size = vec2(0.45, 0.32);

void fragment() {
	vec2 uv = UV / tile_size;
	float row = floor(uv.y);
	uv.x += mod(row, 2.0) * 0.5;
	vec2 cell = floor(uv);
	vec2 f = fract(uv);
	float id = hash12(cell + row * 7.3);
	float round_edge = length(vec2((f.x - 0.5) * 1.6, max(0.0, 0.25 - f.y) * 3.0));
	float gap = smoothstep(0.80, 0.92, round_edge) + (1.0 - smoothstep(0.0, 0.12, f.y)) * 0.6;
	vec3 col = tile_color * (0.7 + 0.55 * id) * (0.85 + 0.3 * fbm2(UV * 2.5));
	col = mix(col, col * 0.35, clamp(gap, 0.0, 1.0));
	float detail = 1.0 - smoothstep(0.15, 0.65, length(fwidth(UV / tile_size)));
	NORMAL_MAP = vec3(0.5 + (f - 0.5) * vec2(0.18, 0.24) * detail, 1.0);
	ALBEDO = col;
	RIM = 0.22;
	RIM_TINT = 0.45;
	ROUGHNESS = mix(0.64, mix(0.27, 0.51, id), detail * (1.0 - clamp(gap, 0.0, 1.0)));
}
