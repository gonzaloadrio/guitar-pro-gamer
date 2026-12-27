shader_type spatial;
render_mode unshaded, cull_back, depth_draw_never, fog_disabled;
uniform vec4 color : source_color = vec4(1.);
uniform float intensity = 1.;
void fragment() {
    vec3 n = normalize(NORMAL);
    float lit = max(dot(n,normalize(vec3(-.38,.55,.72))),0.);
    ALBEDO = color.rgb * (.62 + .5*lit)*intensity + vec3(.31)*pow(lit,12.);
    ALPHA = color.a;
}
