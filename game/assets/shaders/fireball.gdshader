shader_type spatial;
render_mode blend_add, unshaded, cull_back, depth_draw_never, fog_disabled, shadows_disabled;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Turbulent fireball: white-hot core, orange body, dark red ragged edge.
uniform float intensity = 8.0;
uniform float age = 0.0;      // 0..1
uniform float seed = 0.0;

varying vec3 lpos;

void vertex() {
	lpos = VERTEX;
	float n = fbm2(VERTEX.xz * 2.5 + VERTEX.y * 1.7 + seed * 11.0 + age * 3.0);
	VERTEX *= 0.75 + 0.6 * n;
}

void fragment() {
	float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	float turb = fbm2(lpos.xy * 4.0 + lpos.z * 2.0 + seed * 7.0 - age * 5.0);
	float heat = facing * (0.6 + 0.8 * turb) * (1.0 - age);
	vec3 col = mix(vec3(0.5, 0.06, 0.01), vec3(1.0, 0.45, 0.08), smoothstep(0.1, 0.5, heat));
	col = mix(col, vec3(1.0, 0.92, 0.7), smoothstep(0.55, 0.95, heat));
	ALBEDO = col * intensity * smoothstep(0.0, 0.25, heat);
}
