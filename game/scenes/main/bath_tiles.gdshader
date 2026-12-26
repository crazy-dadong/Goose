shader_type spatial;

varying vec2 pos;

void vertex() {
    pos = VERTEX.xz;
}

void fragment() {
    vec2 q = (pos + vec2(.42, .27)) / 1.65;
    vec2 index = floor(q);
    vec2 square = abs(fract(q) - .5);
    float diamond = square.x + square.y;
    float edge = max(max(square.x, square.y), diamond - .34);
    float jitter = .02 * sin(dot(index, vec2(12.3, 7.75)));
    vec3 tile = vec3(.91, .76, .584) + jitter;
    vec3 grout = vec3(.71, .555, .43);
    vec3 color = mix(tile, grout, smoothstep(.48, .496, edge));
    color = mix(color, vec3(.225, .55, .49), smoothstep(.86, .878, diamond));
    color += vec3(.105) * (1. - smoothstep(.0, .013, abs(edge - .475)));
    // A soft contact shadow around the ceramic foot and diagonal window light.
    color *= mix(.51, 1., smoothstep(5.9, 7., length(pos)));
    color *= .90 + .1 * smoothstep(-.85, .45, sin(pos.x * 1.56 + pos.y * .78));
    ALBEDO = color;
    ROUGHNESS = .69;
}
