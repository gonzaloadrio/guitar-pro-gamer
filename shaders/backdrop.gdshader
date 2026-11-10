shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, fog_disabled;
// Big animated backdrop behind the highway: neon energy clouds, reacts to the combo.
uniform vec4 color_a : source_color = vec4(0.0, 0.9, 0.8, 1.0);
uniform vec4 color_b : source_color = vec4(0.6, 0.15, 1.0, 1.0);
uniform vec4 base : source_color = vec4(0.015, 0.02, 0.05, 1.0);
uniform float energy = 0.3;
uniform float pulse = 0.0;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) {
	float v = 0.0, a = 0.5;
	for (int i = 0; i < 5; i++) { v += a * noise(p); p *= 2.03; a *= 0.5; }
	return v;
}
void fragment() {
	vec2 uv = UV;
	float t = TIME * 0.07;
	vec2 q = vec2(fbm(uv * 4.0 + t), fbm(uv * 4.0 - t + 3.7));
	float n = fbm(uv * 3.0 + 2.2 * q + vec2(t * 1.3, -t));
	float ribbon = smoothstep(0.34, 0.8, n) * smoothstep(0.1, 0.45, uv.y);
	vec3 col = base.rgb;
	col += mix(color_a.rgb, color_b.rgb, clamp(q.x * 1.4, 0.0, 1.0)) * ribbon * (0.55 + energy * 1.0 + pulse * 0.4);
	// horizon glow
	col += mix(color_a.rgb, color_b.rgb, 0.5) * pow(max(0.0, 1.0 - abs(uv.y - 0.6) * 4.2), 2.0) * (0.45 + energy * 0.7 + pulse * 0.6);
	// soft light orbs
	vec2 g = uv * vec2(16.0, 8.0);
	vec2 id = floor(g);
	float h = hash(id);
	vec2 c = id + 0.5 + 0.09 * vec2(sin(TIME * 0.4 + h * 6.28), cos(TIME * 0.33 + h * 9.0));
	float orb = smoothstep(0.4, 0.0, length(g - c)) * step(0.72, h);
	col += mix(color_a.rgb, vec3(1.0), 0.3) * orb * 0.7;
	float lowfade = smoothstep(0.88, 0.62, uv.y);
	ALBEDO = mix(base.rgb, col, lowfade);
}
