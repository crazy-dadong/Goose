shader_type spatial;
varying vec2 position;

void vertex() {
    position = vec2(14.6 * atan(VERTEX.x, -VERTEX.z), VERTEX.y);
}

void fragment() {
    vec2 p = (position + vec2(.64, 1.05)) / vec2(1.28, 1.27);
    vec2 index = floor(p);
    vec2 sq = abs(fract(p) - .5);
    float edge = max(sq.x, sq.y);
    float tint = .021 * sin(dot(index, vec2(14.6, 81.1)));
    vec3 tile = vec3(.285, .62, .56) + tint;
    tile += .11 * (1.0 - smoothstep(.0, .023, abs(edge - .463)));
    vec3 finish = mix(tile, vec3(.76, .86, .79), smoothstep(.469, .498, edge));
    vec3 upper_wall = vec3(.61, .81, .747) + .036 * cos(p.x * 3.14);
    finish = mix(finish, upper_wall, step(2.88, position.y));
    finish *= .78 + .22 * smoothstep(-1.14, .72, position.y);
    ALBEDO = finish;
    ROUGHNESS = .74;
}
