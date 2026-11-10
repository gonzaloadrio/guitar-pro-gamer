shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
// Additive glowing line/quad that fades with distance along -Z (used for strings, lanes and beat lines).
uniform vec4 color : source_color = vec4(1.0);
uniform float intensity = 1.0;
uniform float fade_near = 2.0;
uniform float fade_far = 26.0;
uniform float edge_soft = 0.0;   // >0 softens the borders across the quad (UV.y)
varying float wz;
void vertex() { wz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).z; }
void fragment() {
	float d = clamp((-wz - fade_near) / max(fade_far - fade_near, 0.001), 0.0, 1.0);
	float a = (1.0 - d) * (1.0 - d);
	float soft = edge_soft > 0.0 ? smoothstep(0.0, edge_soft, min(UV.y, 1.0 - UV.y)) : 1.0;
	ALBEDO = color.rgb * intensity;
	ALPHA = color.a * a * soft;
}
