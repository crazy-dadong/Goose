shader_type spatial;
render_mode unshaded, depth_draw_never, world_vertex_coords;
varying float fade;

void vertex() {
    float seed = float(INSTANCE_ID) * .618034;
    float age = fract(seed + TIME * (.106 + .044 * fract(17.0 * seed)));
    fade = smoothstep(0., .11, age) * (1.0 - smoothstep(.61, .78, age));
    VERTEX.y += .34 + age * (2.7 + fract(seed) * 2.);
    VERTEX.xz += vec2(.14 * sin(age * 8. + seed), .13 * cos(age * 5. + seed));
}

void fragment() {
    float edge = pow(1.0 - clamp(dot(NORMAL, VIEW), 0., 1.), 1.6);
    float gleam = smoothstep(.975, .995, dot(NORMAL, normalize(vec3(-.52,.68,.58))));
    float reflection = smoothstep(.87, .993, dot(NORMAL, normalize(vec3(.28,-.84,.49))));
    vec3 pearl = mix(vec3(.62,.87,1.),vec3(1.,.81,.72), .5+.5*sin(NORMAL.y * 6.));
    ALBEDO = pearl + vec3(gleam+reflection);
    ALPHA = fade * clamp(.055 + .92 * edge + .92 * gleam + .38 * reflection, 0., 1.);
}
