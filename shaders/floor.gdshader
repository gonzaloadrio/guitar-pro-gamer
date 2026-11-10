shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, fog_disabled;
// Translucent neck/floor under the notes: alternating fret columns, fading into the distance.
uniform vec4 color : source_color = vec4(0.1, 0.25, 0.6, 1.0);
uniform float fret_w = 1.15;
uniform float fade_far = 27.0;
uniform float strength = 0.5;
varying vec3 wpos;
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	float col = mod(floor(wpos.x / fret_w), 2.0);
	float d = clamp(-wpos.z / fade_far, 0.0, 1.0);
	float a = (1.0 - d) * (1.0 - d);
	float near = smoothstep(0.8, -0.2, wpos.z);   // fade right at the hit plane
	ALBEDO = color.rgb * (0.65 + 0.35 * col);
	ALPHA = strength * a * (0.55 + 0.45 * col) * (1.0 - near * 0.5);
}
