shader_type canvas_item;

// Keep the artwork still. Soften the edges and sweep light across the printed ink.
void fragment() {
    vec2 p = UV;
    float edge = smoothstep(0.0, 0.1, p.x) * (1.0 - smoothstep(0.9, 1.0, p.y));
    float lit = smoothstep(0.28, 0.54, p.x);
    float beam = p.x + 0.34 * p.y - 0.86 + 0.19 * sin(TIME * 0.65);
    float light = (1.0 - smoothstep(0.0, 0.12, abs(beam))) * lit;
    COLOR.rgb *= 1.0 + 0.11 * light;
    COLOR.a *= edge * mix(0.68, 1.0, lit);
}
