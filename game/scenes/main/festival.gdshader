shader_type spatial;

uniform int finish;
uniform bool selected = false;
varying vec3 local;
varying vec3 grain_axis;

float hash(vec2 p) {
    vec3 q = fract(p.xyx * vec3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
    vec2 tile = floor(p);
    vec2 t = smoothstep(vec2(0.), vec2(1.), fract(p));
    return mix(mix(hash(tile), hash(tile+vec2(1,0)), t.x),
               mix(hash(tile+vec2(0,1)), hash(tile+1.), t.x), t.y);
}

void vertex() {
    local = VERTEX;
    grain_axis = abs(NORMAL);
}

void fragment() {
    vec3 c = COLOR.rgb;
    vec3 base = pow(c,vec3(2.2));
    vec2 p = grain_axis.y > .6 ? local.xz : (grain_axis.x > .6 ? local.zy : local.xy);
    float speck = hash(floor(p*235.));
    float rough = .32;
    float metal = 0.;
    vec3 glow = vec3(0.);
    bool gilt = distance(c,vec3(1.,.769,.306)) < .012 ||
        distance(c,vec3(1.,.894,.604)) < .012 ||
        distance(c,vec3(.929,.675,.263)) < .012 ||
        distance(c,vec3(1.,.827,.478)) < .012;
    if (finish < 0) {
        float wood = p.y + .035*sin(p.x*2. + p.y*5.) + .07*noise(p*vec2(.42,2.1));
        float streak = noise(vec2(p.x*.91,wood*28.));
        float pores = noise(vec2(p.x*4.,wood*115.));
        base *= (.42 + streak*.42 + pores*.22) * vec3(.65,.53,.47);
        rough = .35 + .19*pores;
        if (finish == -1 && local.y < -1.19 && local.y > -1.36) {
            vec2 rug = local.xz;
            float flower = cos(8.*atan(rug.y,rug.x));
            float vine = sin(length(rug)*8. + flower*1.4);
            base *= .75 + .155*vine + speck*.21;
            rough = .86;
        }
        if (finish == -1 && local.y > 2. && c.r > .90 && c.g < .34) {
            glow = vec3(1.,.122,.013)*(.36 + .5*abs(dot(NORMAL, VIEW)));
        }
        if (finish == -1 && abs(local.y-.73) < .02) {
            vec2 margin = vec2(6.65,5.3)-abs(local.xz);
            base *= .48 + .52*smoothstep(0.,.67,min(margin.x,margin.y));
        }
        if (finish == -1 && c.r > .95 && c.g > .85 && c.b > .57)
            glow = vec3(.9,.52,.22);
    } else {
        base *= vec3(.86,.80,.76);
        if (finish == 1 || finish == 2) {
            metal = c.b > c.r ? .36 : .14;
            rough = c.r < .16 && c.b < .18 ? .67 : .23;
        }
        if (finish == 0 || finish == 19 || finish == 6 || finish == 23 || finish == 21) {
            float weave = sin(149.*p.x)*sin(149.*p.y);
            base *= .86 + .19*speck + .08*weave;
            rough = .83;
            RIM = .22;
            RIM_TINT = .8;
        } else if (finish == 14 || finish == 17 || finish == 16) {
            base *= .91 + .15*speck;
            rough = .55;
        } else if (finish == 28 || finish == 29 || finish == 31) {
            rough = .19;
            base *= .88 + .18*noise(p*14.);
        } else if (finish == 10 || finish == 12 || finish == 3) {
            glow = base*.13;
            rough = .49;
            if (finish == 3) base *= .84 + .16*cos(local.z*46.);
        }
    }
    if (gilt || finish == 7 || finish == 8 || finish == 25) {
        metal = .72;
        rough = .24 + .10*speck;
        base = mix(vec3(.58,.213,.043),vec3(1.,.675,.245),smoothstep(.44,.90,c.g));
        float band = pow(abs(dot(reflect(-VIEW,NORMAL),normalize(vec3(.25,.85,.46)))),12.);
        glow += base*(.08 + .55*band);
    }
    ALBEDO = base;
    METALLIC = metal;
    ROUGHNESS = rough;
    EMISSION = glow + (selected ? vec3(.85,.72,.18) : vec3(0.));
}
