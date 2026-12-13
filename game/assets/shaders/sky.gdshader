shader_type sky;

#include "res://assets/shaders/common_noise.gdshaderinc"

uniform vec3 zenith_color : source_color = vec3(0.004, 0.007, 0.020);
uniform vec3 horizon_color : source_color = vec3(0.030, 0.045, 0.085);
uniform vec3 moon_color : source_color = vec3(1.0, 0.97, 0.88);
uniform float moon_size = 0.035;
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
	return smoothstep(0.09, 0.0, d) * (r - threshold) / (1.0 - threshold) * twinkle;
}

void sky() {
	vec3 d = normalize(EYEDIR);
	float up = clamp(d.y, -1.0, 1.0);
	float h = clamp(up, 0.0, 1.0);
	vec3 col = mix(horizon_color, zenith_color, pow(h, 0.45));
	col = mix(col, horizon_color * 0.6, smoothstep(0.0, -0.2, up));

	if (!AT_CUBEMAP_PASS) {
		// Milky way: a soft band across the sky
		vec3 band_axis = normalize(vec3(0.35, 0.25, 0.9));
		float band = 1.0 - abs(dot(d, band_axis));
		float mw = pow(band, 10.0) * (0.4 + 0.9 * fbm2(vec2(atan(d.x, d.z) * 4.0, d.y * 6.0)));
		col += vec3(0.020, 0.024, 0.040) * mw * smoothstep(0.0, 0.25, h);

		float stars = star_layer(d, 220.0, 0.985) + star_layer(d, 480.0, 0.992) * 0.6 + mw * star_layer(d, 900.0, 0.97) * 0.5;
		vec3 star_tint = mix(vec3(0.75, 0.82, 1.0), vec3(1.0, 0.9, 0.75), hash13(floor(d * 220.0)));
		col += stars * star_brightness * star_tint * smoothstep(0.0, 0.18, h);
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
