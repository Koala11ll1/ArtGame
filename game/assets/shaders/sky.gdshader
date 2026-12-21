shader_type sky;

#include "res://assets/shaders/common_noise.gdshaderinc"

uniform vec3 zenith_color : source_color = vec3(0.004, 0.007, 0.020);
uniform vec3 horizon_color : source_color = vec3(0.080, 0.155, 0.29);
uniform vec3 moon_color : source_color = vec3(1.0, 0.97, 0.88);
uniform bool aurora = false;
uniform float moon_size = 0.052;
uniform float star_brightness = 3.0;

float star_layer(vec3 dir, float scale, float threshold) {
	vec3 p = dir * scale;
	vec3 cell = floor(p);
	float r = hash13(cell);
	if (r < threshold) return 0.0;
	vec3 jitter = hash33(cell) * 0.7 + 0.15;
	vec3 f = fract(p) - jitter;
	float d = length(f);
	float twinkle = 0.6 + 0.4 * hash13(cell + 7.0);
	return (1.0 - smoothstep(0.035, 0.16, d)) * (r - threshold) / (1.0 - threshold) * twinkle;
}

void sky() {
	vec3 d = normalize(EYEDIR);
	float up = clamp(d.y, -1.0, 1.0);
	float h = clamp(up, 0.0, 1.0);
	vec3 col = mix(horizon_color, zenith_color, pow(h, 0.45));
	col = mix(col, horizon_color * 0.6, smoothstep(0.0, -0.2, up));

	if (!AT_CUBEMAP_PASS) {
		// Folded curtains above the snow line, kept out of the reflection cube.
		if (aurora && up > 0.0) {
			float arc = d.x * 4.0 + d.z * 2.6;
			float fold = arc + 0.35 * sin(arc * 2.0);
			float y = h - 0.17 - 0.075 * sin(fold) - 0.028 * sin(5.0 * arc);
			float veil = smoothstep(-0.04, 0.02, y) * exp(-max(y, 0.0) * 9.0);
			float rays = 0.45 + vnoise(vec2(fold * 38.0, h * 2.0));
			col += mix(vec3(0.01, 0.21, 0.14), vec3(0.14, 0.04, 0.3),
				smoothstep(0.02, 0.17, y)) * veil * rays * smoothstep(0.0, 0.09, h);
		}
		// Milky way: a soft band across the sky
		vec3 band_axis = normalize(vec3(0.35, 0.25, 0.9));
		float band = 1.0 - abs(dot(d, band_axis));
		float mw = pow(band, 10.0) * (0.4 + 0.9 * fbm2(vec2(atan(d.x, d.z) * 4.0, d.y * 6.0)));
		col += vec3(0.020, 0.024, 0.040) * mw * smoothstep(0.0, 0.25, h);

		float stars = star_layer(d, 115.0, 0.965) + star_layer(d, 255.0, 0.977) * 0.6 + mw * star_layer(d, 900.0, 0.97) * 0.5;
		vec3 star_tint = mix(vec3(0.75, 0.82, 1.0), vec3(1.0, 0.9, 0.75), hash13(floor(d * 220.0)));
		col += stars * star_brightness * star_tint * smoothstep(0.0, 0.10, h);
	}

	// Moon (follows the first directional light)
	vec3 to_moon = normalize(LIGHT0_DIRECTION);
	float md = dot(d, to_moon);
	float ang = acos(clamp(md, -1.0, 1.0));
	float disk = smoothstep(moon_size, moon_size * 0.93, ang);
	if (disk > 0.0) {
		vec3 tangent = normalize(cross(to_moon, vec3(0.0, 1.0, 0.0)));
		vec3 bitan = cross(tangent, to_moon);
		vec2 mp = vec2(dot(d, tangent), dot(d, bitan)) / moon_size;
		float maria = smoothstep(0.45, 0.7, fbm2(mp * 2.2 + 3.0));
		float craters = vnoise(mp * 9.0);
		float limb = sqrt(max(0.0, 1.0 - dot(mp, mp)));
		vec3 surface = moon_color * (1.0 - maria * 0.35) * (0.85 + 0.15 * craters) * (0.55 + 0.45 * limb);
		col = mix(col, surface * 4.0, disk);
	}
	col += moon_color * (pow(max(md, 0.0), 900.0) * 0.6 + pow(max(md, 0.0), 40.0) * 0.035);

	COLOR = col;
}
