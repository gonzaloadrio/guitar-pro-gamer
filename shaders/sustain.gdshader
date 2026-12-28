shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled;

// The strip ends on its own string, including the strings below the edge of the neck.
uniform vec4 color : source_color = vec4(1.0);
uniform float fade_far = 27.0;
varying float wz;
void vertex() { wz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).z; }
void fragment() {
    float x = abs(UV.x * 2.0 - 1.0);
    float edge = 1.0 - smoothstep(.70, 1.0, x);
    float core = 1.0 - smoothstep(.0, .50, x);
    float distance_fade = 1.0 - smoothstep(1.0, fade_far, -wz);
    ALBEDO = mix(color.rgb, vec3(1.0), core * .24);
    ALPHA = color.a * edge * distance_fade;
}
