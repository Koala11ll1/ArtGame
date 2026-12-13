shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

// Ribbon trail; vertex COLOR.a fades along the trail.
uniform vec4 color : source_color = vec4(1.0, 0.7, 0.35, 1.0);
uniform float intensity = 2.0;

void fragment() {
	float across = 1.0 - abs(UV.y * 2.0 - 1.0);
	ALBEDO = color.rgb * intensity * COLOR.a * across * across;
}
