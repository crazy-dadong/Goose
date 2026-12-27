shader_type spatial;

// Local XZ and remaining lifetime, shared by pickups and surfacing toys.
uniform vec3 ripples[3];
uniform float basin_radius = 6.0;
varying vec2 pos;

void vertex() {
    pos = VERTEX.xz;
}

// Two counter-moving wave fronts form the bright ribbons on the porcelain.
float ripple(vec2 p, float time) {
    vec2 q = p + .32 * sin(p.yx * 2.1 + time) + .11 * sin(p * 3.7 + time);
    float wave = sin(q.x * 3.1 + time) + sin(q.y * 3.3 - time) + sin((q.x + q.y) * 2.25 + time);
    return pow(1.0 - smoothstep(0., .52, abs(wave)), 1.6);
}

// Lit meniscus and a small offset highlight on each floating bead of foam.
float bead(vec2 p, float scale, float offset, float density) {
    vec2 cell = p * scale + offset;
    float id = fract(sin(dot(floor(cell), vec2(51.46, 92.2))) * 814.5);
    vec2 v = fract(cell) - .5 + .18 * vec2(cos(id * 11.), sin(id * 22.));
    float radius = .085 + .186 * id;
    float dist = length(v);
    float rim = 1. - smoothstep(.005, .05, abs(dist - radius));
    float glint = 1. - smoothstep(.0, .083, length(v + radius * .42));
    return step(1. - density, id) * (.63 * rim + glint + .10 * step(dist, radius));
}

void fragment() {
    float d = length(pos);
    // Dark toward the centre where the bowl is deepest, bright at the rim.
    float t = TIME * .68;
    vec2 drift = sin(pos.yx * 2.4 + t) + .45 * sin(pos * 4.2 - t);
    vec2 p = pos + .036 * drift;
    vec3 c = mix(vec3(.017, .32, .57), vec3(.067, .73, .80), smoothstep(1., basin_radius - .32, d));
    c *= 1. - .32 * smoothstep(basin_radius - .42, basin_radius, d);
    float threads = ripple(p, t) + ripple(p * .92 + 2., -t);
    c += vec3(.11, .166, .137) * threads;
    float crest = d - basin_radius + .034 * drift.x;
    float foam = .63 * (1. - smoothstep(.0, .057, abs(crest + .14)));
    foam += .39 * bead(p, 1.42, .3, .19);
    if (d > basin_radius - .87) {
        float edge = smoothstep(-.87, -.2, crest + .115 * drift.y);
        foam += edge * (bead(p, 2.9, .7, .69) + bead(p, 5.8, .24, .52));
    }
    for (int i = 0; i < 3; i++) {
        vec3 impact = ripples[i];
        if (impact.z > 0.) {
            float x = length(p - impact.xy) - (3.13 - 2.72 * impact.z);
            float wave = 1. - smoothstep(.012, .097, abs(x));
            wave += .48 * (1. - smoothstep(.0, .065, abs(x + .34)));
            foam += wave * impact.z;
        }
    }
    float foam_light = clamp(foam, 0., 1.);
    ALBEDO = mix(c, vec3(.90, 1., 1.), foam_light);
    EMISSION = vec3(.03, .16, .18) * (foam_light + .18);
    ROUGHNESS = .22;
    SPECULAR = .28;
}
