shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
// Expanding ring / flash used for hit effects. progress goes 0 → 1.
uniform vec4 color : source_color = vec4(1.0);
uniform float progress = 0.0;
uniform float thickness = 0.12;
void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float radius = 0.15 + progress * 0.85;
	float ring = smoothstep(thickness, 0.0, abs(r - radius)) ;
	float core = smoothstep(0.5, 0.0, r) * (1.0 - progress) * 0.6;
	float a = (ring + core) * (1.0 - progress) * step(r, 1.0);
	ALBEDO = color.rgb * 1.6;
	ALPHA = a * color.a;
}
