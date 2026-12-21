shader_type spatial;
render_mode cull_disabled;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Vertex COLOR: r = trampled ground near bases, g = forest floor, b = crater darkening.
uniform float snow_line = 200.0;
// 0 = forest hills, 1 = desert, 2 = mountains (Artillery.Core.Biome).
uniform int biome = 0;
// Daylight would blow plain white snow out; the renderer dims it by day.
uniform vec3 snow_color : source_color = vec3(0.90, 0.92, 0.95);
// Multiplies the bare ground (not snow): keeps moonlit sand from reading as snow.
uniform vec3 ground_tint = vec3(1.0);
// Steepness where bare rock takes over (lower in the mountains).
uniform float rock_slope = 0.22;

// Tileable ground textures (tools/textures/terrain_textures.py). They only add detail: each one is divided by its own
// average colour, so the large-scale palette below stays the same at any distance.
uniform sampler2D grass_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grass_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D rock_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D rock_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D cliff_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D cliff_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D forest_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D forest_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D sand_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D sand_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float sand_tile = 4.0;
uniform float grass_tile = 4.0;
uniform float dirt_tile = 3.0;
uniform float rock_tile = 7.0;
uniform float forest_tile = 3.0;
uniform float detail_strength = 1.0;

// Stairs down to the ammunition depots: openings (x0, z0, x1, z1 from the base centre) in the ground.
uniform vec2 holes[10];
uniform int hole_count = 0;
uniform vec4 hole_rect = vec4(0.0);

varying vec3 wpos;
varying vec3 wnrm;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float height_detail(vec2 p) {
	// Two octaves suffice for the three finite-difference samples below.
	return vnoise(p * 0.48) * 0.48 + vnoise(p * 2.1) * 0.29;
}

// Two rotated scales of the same texture hide the repeat.
vec2 rot_uv(vec2 p) {
	return mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * p;
}

vec3 detail(sampler2D t, vec2 p, float tile, float far) {
	vec3 avg = max(textureLod(t, vec2(0.5), 10.0).rgb, vec3(0.005));
	vec3 a = texture(t, p / tile).rgb;
	vec3 b = texture(t, rot_uv(p) / (tile * 3.3) + 0.37).rgb;
	vec3 d = mix(a, b, 0.3 + 0.4 * far) / avg;
	return mix(vec3(1.0), d, detail_strength * (1.0 - 0.55 * far));
}

vec2 dnormal(sampler2D t, vec2 p, float tile) {
	vec2 a = texture(t, p / tile).xy * 2.0 - 1.0;
	vec2 b = texture(t, rot_uv(p) / (tile * 3.3) + 0.37).xy * 2.0 - 1.0;
	return a * 0.7 + b * 0.3;
}

void fragment() {
	vec2 p = wpos.xz;
	for (int i = 0; i < hole_count; i++) {
		vec2 o = p - holes[i];
		if (all(greaterThan(o, hole_rect.xy)) && all(lessThan(o, hole_rect.zw))) discard;
	}
	float n_large = fbm2(p * 0.006);
	float n_mid = fbm2(p * 0.045);
	float n_fine = vnoise(p * 0.9);
	float slope = 1.0 - clamp(wnrm.y, 0.0, 1.0);

	vec3 grass = mix(vec3(0.025, 0.094, 0.047), vec3(0.18, 0.29, 0.055), smoothstep(0.25, 0.76, n_large + (n_mid - 0.5) * 0.42));
	grass = mix(grass, vec3(0.32, 0.22, 0.052), smoothstep(0.56, 0.78, n_mid) * 0.82);
	grass *= 0.82 + 0.36 * n_fine;

	vec3 forest = mix(vec3(0.045, 0.060, 0.035), vec3(0.075, 0.065, 0.040), n_mid);
	vec3 dirt = mix(vec3(0.150, 0.115, 0.080), vec3(0.225, 0.180, 0.130), n_mid) * (0.85 + 0.3 * n_fine);
	float strata = fbm2(vec2(p.x * 0.02 + wpos.y * 0.25, p.y * 0.02 - wpos.y * 0.2));
	vec3 rock = mix(vec3(0.200, 0.200, 0.205), vec3(0.330, 0.320, 0.300), strata) * (0.8 + 0.4 * n_fine);
	vec3 snow = snow_color * (0.92 + 0.12 * n_fine) * mix(vec3(1.0), vec3(0.61, 0.78, 1.08), n_mid);

	float dist = length(wpos - CAMERA_POSITION_WORLD);
	float far = smoothstep(40.0, 450.0, dist);
	// Rock on steep slopes is projected from the side so cliffs do not show stretched texels.
	vec3 an = abs(wnrm);
	vec2 rock_p = an.x > an.z ? vec2(wpos.z, wpos.y) : vec2(wpos.x, wpos.y);
	rock_p = mix(p, rock_p, smoothstep(0.3, 0.6, slope));
	if (biome == 1) {
		// Desert: sand instead of grass, pale hard-pan instead of mud, red sandstone.
		grass = mix(vec3(0.30, 0.21, 0.11), vec3(0.42, 0.31, 0.17), n_large) * (0.9 + 0.2 * n_mid);
		grass *= detail(sand_albedo, p, sand_tile, far);
		dirt = mix(vec3(0.26, 0.19, 0.12), vec3(0.34, 0.25, 0.16), n_mid) * (0.9 + 0.2 * n_fine);
		rock *= vec3(1.35, 0.95, 0.72);
	} else {
		if (biome == 2) {
			// Alpine meadow: shorter, yellower grass.
			grass = mix(grass, vec3(0.13, 0.13, 0.07), 0.45);
		}
		grass *= detail(grass_albedo, p, grass_tile, far);
	}
	dirt *= detail(dirt_albedo, p, dirt_tile, far);
	forest *= detail(forest_albedo, p, forest_tile, far);
	float patch_w = smoothstep(0.61, 0.79, n_mid + (n_large - 0.5) * 0.36)
		* (1.0 - COLOR.r) * (1.0 - COLOR.g);
	float cliff_w = max(patch_w, smoothstep(rock_slope, rock_slope + 0.16, slope));
	rock *= mix(detail(rock_albedo, rock_p, rock_tile, far),
		detail(cliff_albedo, rock_p, 11.0, far), cliff_w);

	float forest_w = clamp(COLOR.g, 0.0, 1.0);
	float dirt_w = COLOR.r * COLOR.r * (0.12 + 0.77 * smoothstep(0.32, 0.72, n_mid));
	vec3 c = mix(grass, forest, forest_w);
	c = mix(c, dirt, dirt_w);
	float rock_w = smoothstep(rock_slope, rock_slope + 0.18, slope + (n_mid - 0.5) * 0.18);
	rock_w = max(rock_w, 0.84 * patch_w);
	c = mix(c, rock, rock_w);
	c *= ground_tint;
	float snow_w = smoothstep(snow_line - 25.0, snow_line + 15.0, wpos.y + (n_large - 0.5) * 70.0);
	snow_w *= 1.0 - smoothstep(0.50, 0.75, slope);
	// Let patches of textured ground show through on exposed base plateaus.
	snow_w *= 1.0 - COLOR.r * (0.35 + 0.55 * n_mid);
	c = mix(c, snow, snow_w);
	// Broad pools of skylight across valleys, using the existing noise samples.
	c *= mix(vec3(0.56, 0.68, 0.86), vec3(1.12, 1.08, 1.0),
		smoothstep(0.25, 0.67, n_large * 0.8 + strata * 0.2));
	c = mix(c, vec3(0.03, 0.025, 0.02), clamp(COLOR.b, 0.0, 1.0));

	// Small-scale bump from procedural detail, converted back to view space.
	float e = 0.15;
	float h0 = height_detail(p);
	float hx = height_detail(p + vec2(e, 0.0));
	float hz = height_detail(p + vec2(0.0, e));
	float bump_strength = mix(0.6, 1.6, rock_w) * (1.0 - snow_w * 0.7);
	vec2 ground_n = biome == 1 ? dnormal(sand_normal, p, sand_tile) : dnormal(grass_normal, p, grass_tile);
	vec2 tn = mix(ground_n, dnormal(forest_normal, p, forest_tile), forest_w);
	tn = mix(tn, dnormal(dirt_normal, p, dirt_tile), dirt_w);
	tn = mix(tn, mix(dnormal(rock_normal, rock_p, rock_tile),
		1.35 * dnormal(cliff_normal, rock_p, 11.0), cliff_w), rock_w);
	tn *= (1.0 - snow_w) * (1.0 - far * 0.8) * detail_strength;
	vec3 n = normalize(wnrm + vec3(h0 - hx, 0.0, h0 - hz) * bump_strength * 0.6 + vec3(tn.x, 0.0, -tn.y) * 0.8);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	ALBEDO = c;
	ROUGHNESS = mix(0.95, 0.55, snow_w);
	SPECULAR = 0.3;
}
