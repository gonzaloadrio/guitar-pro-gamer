shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
uniform vec4 color : source_color = vec4(1.0);
uniform float alpha = 1.0;
uniform float aspect = 2.0;
uniform float glow = 1.0;
uniform float pop = 0.0;
uniform float hollow = 0.0;
uniform bool pending = false;
uniform float fade_far = 26.0;
varying float wz;
void vertex() { wz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).z; }
void fragment() {
    // Rounded note with a dark silhouette, so it remains separate from its string.
    vec2 p = abs(UV-.5)*vec2(aspect,1.);
    float edge = length(max(p-vec2(aspect*.5-.42,.08),vec2(0.)))-.42;
    float aa = max(.004, fwidth(edge)*.65);
    float border = 1.-smoothstep(-.075-aa,-.075+aa,edge);
    float core = 1.-smoothstep(-.15-aa,-.15+aa,edge);
    vec3 ink = vec3(.012,.021,.045);
    vec3 fill = color.rgb * mix(.83,.45,UV.y);
    vec3 body = mix(color.rgb*(1.+.18*pop),fill,core);
    ALBEDO = mix(ink,body*glow,border);
    if (pending) {
        float rim = smoothstep(-.045-aa, -.045+aa, edge);
        ALBEDO = mix(ALBEDO, vec3(1.0, .98, .87), rim);
    }
    float fade = 1.-smoothstep(.6,1.,-wz/fade_far);
    ALPHA = alpha*fade*(1.-smoothstep(-aa,aa,edge))*(1.-hollow*core*.88);
}
