shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
// A note "gem": translucent body, bright beveled frame, slight vertical gradient.
uniform vec4 color : source_color = vec4(1.0);
uniform float alpha = 1.0;
uniform float glow = 1.0;
uniform float pop = 0.0;      // 0 far … 1 at the hit plane: brighter white bevel
uniform float hollow = 0.0;   // 1 = tied note (outline only)
uniform float fade_far = 26.0;
varying float wz;
void vertex() { wz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).z; }
void fragment() {
	vec2 uv = UV;
	float e = min(min(uv.x, 1.0 - uv.x) * 2.2, min(uv.y, 1.0 - uv.y));
	// dark rim → white bevel → darker centre: stands out over a string of its own colour and keeps the number readable
	float rim = 1.0 - smoothstep(0.035, 0.075, e);
	float frame = smoothstep(0.30, 0.14, e) * (1.0 - rim);
	float centre = smoothstep(0.26, 0.40, e);
	float body = mix(0.78, 1.0, uv.y) * (1.0 - hollow * 0.85) * mix(1.0, 0.62, centre);
	vec3 col = color.rgb * (body + frame * 0.9) * glow;
	col += vec3(1.0) * frame * (0.3 + 0.25 * pop);
	col = mix(col, vec3(0.01, 0.015, 0.04), rim);
	frame = max(frame, rim);
	float d = clamp(-wz / fade_far, 0.0, 1.0);
	float far_fade = 1.0 - smoothstep(0.6, 1.0, d);
	ALBEDO = col;
	ALPHA = alpha * far_fade * mix(0.92, 1.0, frame) * (1.0 - hollow * (1.0 - frame) * 0.9);
}
