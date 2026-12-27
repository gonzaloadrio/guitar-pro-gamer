shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
// Studio reflections for the lacquer and polished hardware. The same light
// rig works in the isolated tuner viewport and in the game's night scene.
#include "wood.gdshaderinc"
uniform int finish = 0; // 0 lacquer, 1 nickel, 2 brass, 3 bone, 4 graphite, 5 string, 6 slotted screw
uniform vec3 tint : source_color = vec3(1.);
varying vec3 p;
void vertex() { p = VERTEX; }
void fragment() {
    vec3 n = normalize(NORMAL);
    vec3 r = reflect(-VIEW, n);
    float key = max(0., dot(n, normalize(vec3(-.4,.75,.65))));
    float sweep = r.y + r.x*.36 + .07*p.y;
    float strip = smoothstep(.72,.96,cos(9.*sweep+1.));
    float rim = pow(1.-abs(n.z),2.);
    vec3 metal = vec3(.14,.18,.24) + vec3(.6,.65,.71)*(.55*key+.75*strip)
        + vec3(.42,.38,.29)*smoothstep(.72,.97,sin(18.*r.x+4.*r.y))
        + vec3(.18,.28,.35)*rim;
    // A broad softbox and a narrow edge reflection across the machined keys.
    float brush = sin(p.x*17.+p.y*2.+r.x*4.);
    metal = metal*.71 + vec3(.34,.38,.42)*smoothstep(-.6,.9,brush)
        + vec3(.25)*smoothstep(.85,1.,brush);
    vec3 c = metal;
    if (finish == 0) {
        float fiber = grain(p.xy);
        float curl = wood_noise(vec2(7.*p.x+1.6*wood_noise(p.xy*3.), p.y*1.6));
        float light = clamp(.63 - .60*abs(p.y) + .28*curl + .45*fiber,0.,1.);
        c = mix(vec3(.018,.035,.067),vec3(.049,.47,.54),light*light);
        // Contact shadow where the washers meet the finish.
        float post = clamp(round((-p.x-.83)/.96),0.,2.);
        float d = length(vec2(p.x+.83+.96*post,abs(p.y)-.69));
        c *= mix(.37,1.,smoothstep(.215,.32,d));
        c *= .53 + .72*key;
        c += vec3(.38,.57,.67)*(.15*strip+.55*rim+.17*max(0.,p.y));
    } else if (finish == 2) {
        c = metal*vec3(1.13,.83,.49) + vec3(.18,.09,.015);
    } else if (finish == 3) {
        c = vec3(.96,.88,.72)*(.4+.7*key);
    } else if (finish == 4) {
        c = vec3(.024,.027,.049)+.06*metal;
    } else if (finish == 5) {
        c = tint*(.38+.65*key)+.13*strip+.22*metal;
    } else if (finish == 6) {
        // The cap's local Y axis is the post axis. Cut a dark slot with a bright lip
        // across the face and knurl the sloping rim independently of its rotation.
        float radius = length(p.xz);
        float aa = max(.001, .5*fwidth(p.z));
        float slot = max(abs(p.z)-.019,abs(p.x)-.093);
        float cut = 1.-smoothstep(-aa,aa,slot);
        float lip = 1.-smoothstep(0.,.009+aa,abs(slot-.004));
        float ridges = cos(24.*atan(p.z,p.x));
        float rim_mask = smoothstep(.101,.109,radius);
        c = metal*.77 + vec3(.19,.18,.16);
        c *= 1.-rim_mask*(.32+.24*ridges);
        c += .38*lip;
        c = mix(c,vec3(.045,.054,.072),cut);
    }
    ALBEDO = c;
}
