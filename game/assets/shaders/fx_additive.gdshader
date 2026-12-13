shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

// Emissive fireballs, tracers and flashes: unaffected by fog so they read from far away.
uniform vec4 color : source_color = vec4(1.0, 0.6, 0.2, 1.0);
uniform float intensity = 4.0;

void fragment() {
	float rim = pow(clamp(dot(NORMAL, VIEW), 0.0, 1.0), 1.5);
	ALBEDO = color.rgb * intensity * rim * COLOR.a * color.a;
}
