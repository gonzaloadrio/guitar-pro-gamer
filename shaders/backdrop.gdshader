shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, fog_disabled;

uniform float energy = 0.3;
uniform float pulse = 0.0;
uniform float miss = 0.0;
uniform float surge = 0.0;
uniform vec4 accent : source_color = vec4(0.2,0.8,1.0,1.0);

// A distant stage in screen space, independent of fretboard camera motion.
void vertex() {
    POSITION = vec4(UV.x * 2.0 - 1.0, 1.0 - UV.y * 2.0, CLIP_SPACE_FAR, 1.0);
}

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1,311.7))) * 43758.5453); }
float ridge(float x, float seed) {
    float a = 0.0;
    for (int i = 0; i < 6; i++) {
        a += mix(hash(vec2(floor(x),seed)), hash(vec2(floor(x)+1.0,seed)), fract(x)) * exp2(-float(i));
        x *= 2.15;
    }
    return a;
}
void fragment() {
    vec2 p = vec2(UV.x,1.0-UV.y) - vec2(0.5, 0.47);
    float d = length(p * vec2(1.3, 2.7));
    vec3 col = vec3(0.024,0.043,0.09);
    vec3 hue = mix(vec3(0.02,0.56,0.67),vec3(0.29,0.21,0.64),smoothstep(-0.2,0.45,p.x));
    col += hue * exp(-2.8*d) * (0.9 + energy*0.26 + pulse*0.12);
    float beam = sin(p.x*39.0/(0.76-p.y) + TIME*0.08);
    col += hue * pow(max(beam,0.0),6.0) * 0.08 * (1.0-smoothstep(0.0,0.48,d));
    vec2 g = UV * vec2(150.0,90.0);
    float stars = step(0.982,hash(floor(g))) * (1.0-smoothstep(0.0,0.16,length(fract(g)-0.5)));
    col += vec3(0.37,0.68,0.88) * stars * smoothstep(0.12,0.34,UV.y);
    for (int i=0; i<3; i++) {
        float layer = float(i);
        float y = 0.08 + 0.075 * layer - ridge(UV.x*8.0,layer+4.0) * 0.105 - abs(p.x)*0.16;
        vec3 rock = vec3(0.018,0.035,0.066) + hue * (0.23-layer*0.095) * exp(-d);
        col = mix(col,rock,smoothstep(y,y+0.002,p.y));
    }
    col = mix(col,vec3(0.016,0.028,0.055),smoothstep(0.12,0.48,p.y));
    // Stage lighting stays on the wings, leaving the central sight line dark.
    float wings = smoothstep(0.12,0.44,abs(p.x));
    float heat = max(energy - 0.25, 0.0);
    float power = heat * 0.22 + pulse * 0.12 + surge * 0.48;
    float angle = (abs(p.x)-0.07) / (0.72-UV.y*0.55) + sin(TIME*1.3)*0.042;
    float rays = pow(max(0.0,cos(angle*28.0)),10.0);
    float sky = smoothstep(0.24,0.46,UV.y) * (1.0-smoothstep(0.62,0.91,UV.y));
    float edge = pow(abs(p.x)*2.0,6.0);
    col += accent.rgb * wings * power * sky * (0.22 + 0.8*rays);
    col += accent.rgb * edge * (0.22 + 0.78*sky) * (heat*0.18 + pulse*0.25 + surge*0.4);
    col = mix(col,vec3(0.98,0.025,0.095),miss*(0.6*edge+0.12*wings)*(0.5+0.5*sky));
    ALBEDO = col;
}
