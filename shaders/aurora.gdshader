shader_type canvas_item;
// Dusk over the same mountain range as the note highway.
uniform float energy = 0.5;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1,311.7))) * 43758.5453); }
float ridge(float x, float seed) {
    float a = 0.0;
    for (int i=0; i<6; i++) {
        a += mix(hash(vec2(floor(x),seed)), hash(vec2(floor(x)+1.0,seed)), fract(x)) * exp2(-float(i));
        x *= 2.15;
    }
    return a;
}
void fragment() {
    vec2 p = UV - vec2(0.742,0.43);
    p.x *= SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
    float d = length(p);
    vec3 base = vec3(0.018,0.036,0.077);
    vec3 sky = base + vec3(0.055,0.21,0.41)*exp(-2.2*d);
    sky += vec3(0.0,0.56,0.56)*exp(-4.2*d);
    vec2 g = UV * vec2(170.0,105.0);
    float stars = step(0.974,hash(floor(g))) * (1.0-smoothstep(0.0,0.19,length(fract(g)-0.5)));
    sky += vec3(0.65,0.83,0.96) * stars * (0.8 + 0.2*sin(TIME + g.x));
    float sun = 1.0-smoothstep(0.221,0.223,d);
    float bands = smoothstep(0.0,0.22,p.y) * step(0.75,fract(p.y*50.0));
    sky = mix(sky, mix(vec3(0.82,1.,1.),vec3(0.13,0.84,0.94),smoothstep(-0.2,0.18,p.y)),sun*(1.0-bands));
    for (int i=0; i<4; i++) {
        float layer=float(i);
        float y=0.67+layer*0.058-ridge(UV.x*7.0,layer+4.0)*0.128-abs(p.x)*0.17;
        vec3 rock=base+vec3(0.018,0.29,0.4)*(1.0-0.31*layer)*exp(-1.6*d);
        sky=mix(sky,rock,smoothstep(y,y+0.002,UV.y));
    }
    float mask=smoothstep(0.13,0.68,UV.x)*(1.0-smoothstep(0.59,0.87,UV.y));
    COLOR=vec4(mix(base,sky,mask*energy),1.);
}
