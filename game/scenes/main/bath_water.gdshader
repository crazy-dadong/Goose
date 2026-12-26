shader_type spatial;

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

void fragment() {
    float d = length(pos);
    vec3 c = mix(vec3(.25, .82, .84), vec3(.043, .52, .66), smoothstep(1., 6., d));
    c *= 1. - .35 * smoothstep(5.2, 6., d);
    float t = TIME * .43;
    vec2 p = pos + .03 * sin(pos.yx * 3. + t);
    c += vec3(.049, .085, .072) * (ripple(p, t) + ripple(p * .94 + 2., -t));
    float crest = d + .028 * sin(pos.x * 4. - t) * sin(pos.y * 5. + t);
    c += vec3(.28, .38, .39) * (1. - smoothstep(.0,.05,abs(crest - 5.86)));
    vec2 cell = p * 1.18;
    float seed = fract(sin(dot(floor(cell), vec2(51.46, 92.2))) * 814.5);
    vec2 offset = fract(cell) - .5 + .19 * vec2(cos(seed * 11.0),sin(t + seed * 22.));
    float size = .058 + .087 * seed;
    float ring = 1. - smoothstep(.0, .033, abs(length(offset) - size));
    float gleam = 1. - smoothstep(.0, .046, length(offset + size * .49));
    c = mix(c, vec3(.92, 1., 1.), step(.75, seed) * (.52 * ring + .89 * gleam));
    ALBEDO = c;
    ROUGHNESS = .42;
    SPECULAR = .18;
}
