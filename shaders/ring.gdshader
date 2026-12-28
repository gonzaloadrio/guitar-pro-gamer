shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
// Expanding ring / flash used for hit effects. progress goes 0 → 1.
uniform vec4 color : source_color = vec4(1.0);
uniform float progress = 0.0;
uniform float thickness = 0.12;
uniform bool broken = false;
void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float radius = 0.15 + progress * 0.85;
	float ring = 1.0 - smoothstep(0.0, thickness, abs(r - radius));
	float core = 1.0 - smoothstep(0.0, 0.5, r);
	if (broken) {
		// Fractured wave and a short-lived cross at the missed fret.
		ring *= step(0.0, sin(atan(p.y,p.x) * 9.0 + progress * 4.0));
		core = (1.0 - smoothstep(0.04,0.12,abs(abs(p.x)-abs(p.y)))) * (1.0-smoothstep(0.48,0.66,r));
	} else {
		vec2 axes = abs(p);
		float flare = 1.0 - smoothstep(0.0,0.09,min(axes.x,axes.y));
		core = core * 0.65 + flare * (1.0 - r) * 1.4;
	}
	core *= 1.0 - progress;
	float a = (ring + core) * (1.0 - progress) * step(r, 1.0);
	ALBEDO = color.rgb * 1.6;
	ALPHA = a * color.a;
}
