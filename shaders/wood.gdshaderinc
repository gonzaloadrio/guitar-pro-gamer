// Local coordinates keep the pores anchored while the camera follows the player.
float wood_hash(vec2 cell) {
    vec3 h = fract(vec3(cell.xyx) * vec3(.1031,.1030,.0973));
    h += dot(h,h.yzx + 33.33);
    return fract((h.x+h.y)*h.z);
}

float wood_noise(vec2 uv) {
    vec2 cell = floor(uv);
    vec2 t = smoothstep(vec2(0.), vec2(1.), fract(uv));
    return mix(mix(wood_hash(cell), wood_hash(cell+vec2(1,0)), t.x),
               mix(wood_hash(cell+vec2(0,1)), wood_hash(cell+vec2(1,1)), t.x), t.y);
}

float grain(vec2 pos) {
    float bend = wood_noise(pos*vec2(.8,2.4));
    vec2 uv = vec2(pos.x, pos.y + .11*bend + .013*wood_noise(pos*vec2(2.,9.)));
    float bands = wood_noise(uv*vec2(.66,13.));
    float fibers = wood_noise(uv*vec2(2.4,46.));
    float pores = smoothstep(.62,.95,wood_noise(uv*vec2(13.,145.)));
    // Suppress subpixel detail at playing distance.
    float pixel = fwidth(uv.y);
    fibers = mix(fibers,.5,smoothstep(.011,.04,pixel));
    pores *= 1.-smoothstep(.004,.016,pixel);
    return clamp(.68*bands + .46*fibers - .20*pores,0.,1.);
}
