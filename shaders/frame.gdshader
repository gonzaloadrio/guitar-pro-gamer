shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled, blend_add, depth_draw_never;
// Neon rectangular frame (chord boxes and the hit-plane frame).
uniform vec4 color : source_color = vec4(0.3, 0.9, 1.0, 1.0);
uniform float intensity = 1.0;
uniform float border = 0.06;
uniform float fill = 0.08;
uniform vec2 aspect = vec2(1.0, 1.0);   // world size of the quad, to keep the border uniform
uniform float fade_far = 26.0;
varying float wz;
void vertex() { wz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).z; }
void fragment() {
	vec2 d = min(UV, 1.0 - UV) * aspect;
	float e = min(d.x, d.y);
	float line = smoothstep(border, border * 0.35, e);
	float halo = smoothstep(border * 4.0, 0.0, e) * 0.25;
	float dist = clamp(-wz / fade_far, 0.0, 1.0);
	float far_fade = 1.0 - smoothstep(0.55, 1.0, dist);
	ALBEDO = color.rgb * intensity;
	ALPHA = clamp(line + halo + fill, 0.0, 1.0) * color.a * far_fade;
}
