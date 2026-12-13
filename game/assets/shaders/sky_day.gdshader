shader_type sky;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Daytime sky: blue gradient, haze at the horizon, sun disk with a halo and drifting cumulus.
uniform vec3 zenith_color : source_color = vec3(0.16, 0.34, 0.66);
uniform vec3 horizon_color : source_color = vec3(0.62, 0.72, 0.82);
uniform vec3 ground_color : source_color = vec3(0.30, 0.31, 0.30);
uniform vec3 sun_color : source_color = vec3(1.0, 0.95, 0.85);
uniform float sun_size = 0.012;
uniform float cloud_cover = 0.45;
uniform vec3 cloud_color : source_color = vec3(0.96, 0.96, 0.97);

void sky() {
	vec3 d = normalize(EYEDIR);
	float up = d.y;
	float h = clamp(up, 0.0, 1.0);
	vec3 col = mix(horizon_color, zenith_color, pow(h, 0.5));
	col = mix(col, ground_color, smoothstep(0.0, -0.15, up));

	vec3 to_sun = normalize(LIGHT0_DIRECTION);
	float sd = max(dot(d, to_sun), 0.0);
	// Warm glow around the sun
	col += sun_color * (pow(sd, 8.0) * 0.25 + pow(sd, 200.0) * 0.8);

	if (up > 0.0) {
		// Clouds projected onto a flat layer, thinning towards the horizon
		vec2 uv = d.xz / (up + 0.12) * 1.4 + vec2(TIME * 0.004, TIME * 0.0015);
		float n = fbm2(uv * 1.3) * 0.65 + fbm2(uv * 4.1 + 3.0) * 0.35;
		float cloud = smoothstep(1.0 - cloud_cover, 1.0 - cloud_cover + 0.28, n) * smoothstep(0.0, 0.25, up);
		float lit = 0.75 + 0.35 * pow(sd, 3.0) + 0.15 * (n - 0.5);
		vec3 cc = mix(cloud_color * 0.62, cloud_color, clamp(lit, 0.0, 1.0));
		col = mix(col, cc, cloud * 0.9);
	}

	float ang = acos(clamp(dot(d, to_sun), -1.0, 1.0));
	col = mix(col, sun_color * 20.0, smoothstep(sun_size, sun_size * 0.8, ang));
	COLOR = col;
}
