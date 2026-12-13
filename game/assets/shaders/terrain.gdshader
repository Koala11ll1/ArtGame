shader_type spatial;
render_mode cull_disabled;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Vertex COLOR: r = trampled ground near bases, g = forest floor, b = crater darkening.
uniform float snow_line = 200.0;

varying vec3 wpos;
varying vec3 wnrm;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float height_detail(vec2 p) {
	return fbm2(p * 0.35) * 0.6 + vnoise(p * 2.1) * 0.25;
}

void fragment() {
	vec2 p = wpos.xz;
	float n_large = fbm2(p * 0.006);
	float n_mid = fbm2(p * 0.045);
	float n_fine = vnoise(p * 0.9);
	float slope = 1.0 - clamp(wnrm.y, 0.0, 1.0);

	vec3 grass = mix(vec3(0.075, 0.115, 0.050), vec3(0.135, 0.165, 0.065), n_large);
	grass = mix(grass, vec3(0.165, 0.150, 0.080), smoothstep(0.55, 0.85, n_mid) * 0.6);
	grass *= 0.82 + 0.36 * n_fine;

	vec3 forest = mix(vec3(0.045, 0.060, 0.035), vec3(0.075, 0.065, 0.040), n_mid);
	vec3 dirt = mix(vec3(0.150, 0.115, 0.080), vec3(0.225, 0.180, 0.130), n_mid) * (0.85 + 0.3 * n_fine);
	float strata = fbm2(vec2(p.x * 0.02 + wpos.y * 0.25, p.y * 0.02 - wpos.y * 0.2));
	vec3 rock = mix(vec3(0.200, 0.200, 0.205), vec3(0.330, 0.320, 0.300), strata) * (0.8 + 0.4 * n_fine);
	vec3 snow = vec3(0.78, 0.82, 0.90);

	vec3 c = mix(grass, forest, clamp(COLOR.g, 0.0, 1.0));
	c = mix(c, dirt, clamp(COLOR.r * (0.7 + 0.6 * n_mid), 0.0, 1.0));
	float rock_w = smoothstep(0.22, 0.40, slope + (n_mid - 0.5) * 0.18);
	c = mix(c, rock, rock_w);
	float snow_w = smoothstep(snow_line - 25.0, snow_line + 15.0, wpos.y + (n_large - 0.5) * 70.0);
	snow_w *= 1.0 - smoothstep(0.50, 0.75, slope);
	c = mix(c, snow, snow_w);
	c = mix(c, vec3(0.03, 0.025, 0.02), clamp(COLOR.b, 0.0, 1.0));

	// Small-scale bump from procedural detail, converted back to view space.
	float e = 0.15;
	float h0 = height_detail(p);
	float hx = height_detail(p + vec2(e, 0.0));
	float hz = height_detail(p + vec2(0.0, e));
	float bump_strength = mix(0.6, 1.6, rock_w) * (1.0 - snow_w * 0.7);
	vec3 n = normalize(wnrm + vec3(h0 - hx, 0.0, h0 - hz) * bump_strength);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	ALBEDO = c;
	ROUGHNESS = mix(0.95, 0.55, snow_w);
	SPECULAR = 0.3;
}
