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
	vec3 col = mix(horizon_color, zenith_color, pow(h, 0.32));
	col = mix(ground_color, col, smoothstep(-0.15, 0.0, up));

	vec3 to_sun = normalize(LIGHT0_DIRECTION);
	float sd = max(dot(d, to_sun), 0.0);
	// Warm glow around the sun
	col += sun_color * (pow(sd, 8.0) * 0.25 + pow(sd, 200.0) * 0.8);

	if (up > 0.0) {
		// Clouds projected onto a flat layer, thinning towards the horizon
		vec2 uv = d.xz / (up + 0.16) * 1.05 + vec2(TIME * 0.004, TIME * 0.0015);
		float n = fbm2(uv * 1.3) * 0.65 + fbm2(uv * 4.1 + 3.0) * 0.35;
		float cloud = smoothstep(0.95 - cloud_cover, 1.15 - cloud_cover, n) * smoothstep(0.0, 0.16, up);
		float silver = 4.0 * cloud * (1.0 - cloud) * pow(sd, 5.0);
		vec3 cc = mix(cloud_color * 1.65, vec3(0.36, 0.49, 0.74), cloud * (0.75 - 0.45 * sd));
		cc += sun_color * silver * 1.4;
		col = mix(col, cc, cloud * 0.9);
	}

	float ang = acos(clamp(dot(d, to_sun), -1.0, 1.0));
	col = mix(sun_color * 20.0, col, smoothstep(sun_size * 0.8, sun_size, ang));
	COLOR = col;
}
