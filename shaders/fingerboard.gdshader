shader_type spatial;
render_mode unshaded, cull_back, depth_draw_never, fog_disabled;
// Grain and inlays stay fixed to the frets as the game camera moves.
#include "wood.gdshaderinc"
uniform float pitch = 1.15;
varying vec3 p;
void vertex() { p = VERTEX; p.x += MODEL_MATRIX[3].x; }
void fragment() {
    float x = p.x/pitch;
    float y = abs(p.y);
    float streak = grain(p.xy);
    vec3 wood = mix(vec3(.085,.035,.038),vec3(.39,.212,.12),streak);
    wood *= (.9+.16*p.y)*(1.-.52*smoothstep(.56,.78,y));
    float f = floor(x)+1.;
    float mark = mod(f,12.);
    bool pair = mark == 0.;
    if (x>=0. && (pair || mark==3. || mark==5. || mark==7. || mark==9.)) {
        float d = length(vec2((fract(x)-.5)*pitch,y-(pair ? .36 : 0.)));
        wood = mix(wood,vec3(.65,.67,.61)+.12*(streak-.5),1.-smoothstep(.06,.085,d));
    }
    if(y>.726) wood = vec3(.47,.32,.18)+.3*smoothstep(.74,.78,y);
    if(y>.782 || NORMAL.z<.4) wood = vec3(.12,.066,.048);
    ALBEDO = wood;
    ALPHA = .97;
}
