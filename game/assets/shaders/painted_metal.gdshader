shader_type spatial;

#include "res://assets/shaders/common_noise.gdshaderinc"

// Military paint with wear: edges and random scratches show bare metal.
uniform vec3 paint_color : source_color = vec3(0.20, 0.23, 0.15);
uniform float wear = 0.35;

varying vec3 lpos;

void vertex() {
	lpos = VERTEX;
}

void fragment() {
	float n = fbm2(UV * 6.0 + lpos.xz * 2.0);
	float scratches = smoothstep(0.72, 0.80, fbm2(UV * vec2(30.0, 4.0)));
	float bare = clamp(smoothstep(1.0 - wear, 1.0, n) + scratches * wear, 0.0, 1.0);
	vec3 paint = paint_color * (0.8 + 0.35 * fbm2(UV * 1.5));
	vec3 metal = vec3(0.32, 0.31, 0.30);
	ALBEDO = mix(paint, metal, bare);
	METALLIC = mix(0.2, 0.9, bare);
	// Broad highlights on enamel, a tighter reflection along exposed steel.
	ROUGHNESS = mix(0.56, 0.22, bare);
	RIM = 0.24 + 0.21 * bare;
	RIM_TINT = 0.35;
}
