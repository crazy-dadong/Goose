shader_type spatial;
render_mode unshaded, skip_vertex_transform, depth_draw_never;
varying float proximity;

void vertex() {
    float scale = length(MODEL_MATRIX[0].xyz);
    VERTEX = MODEL_MATRIX[3].xyz + VERTEX * scale;
    proximity = smoothstep(-.26, .2, VERTEX.y - 1.18)
        * (1.0 - smoothstep(.55, 1.4, (VERTEX.y - 1.18) / scale));
    VERTEX.y = 1.192;
    VERTEX.z -= 0.04;
    VERTEX = (VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    ALBEDO = vec3(0.005,0.095,0.14);
    ALPHA = proximity * 0.61 * (1.0-smoothstep(0.09,0.5,length(UV-0.5)));
}
