shader_type canvas_item;
// Animated neon aurora used as the background of the menus.
uniform vec4 color_a : source_color = vec4(0.05, 0.85, 0.95, 1.0);
uniform vec4 color_b : source_color = vec4(0.65, 0.2, 1.0, 1.0);
uniform vec4 base : source_color = vec4(0.03, 0.04, 0.09, 1.0);
uniform float energy = 0.5;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) {
	float v = 0.0, a = 0.5;
	for (int i = 0; i < 5; i++) { v += a * noise(p); p *= 2.02; a *= 0.5; }
	return v;
}
void fragment() {
	vec2 uv = UV;
	float t = TIME * 0.05;
	vec2 q = vec2(fbm(uv * 3.0 + t), fbm(uv * 3.0 - t + 5.2));
	float n = fbm(uv * 2.5 + 2.0 * q + vec2(t, -t));
	float ribbon = smoothstep(0.35, 0.8, n) * (1.0 - uv.y * 0.6);
	vec3 col = base.rgb;
	col += mix(color_a.rgb, color_b.rgb, q.x) * ribbon * (0.35 + energy * 0.6);
	col += color_b.rgb * pow(max(0.0, 1.0 - length(uv - vec2(0.5, 1.05)) * 1.3), 3.0) * 0.35;
	float vig = smoothstep(1.25, 0.25, length(uv - 0.5));
	COLOR = vec4(col * (0.55 + 0.45 * vig), 1.0);
}
