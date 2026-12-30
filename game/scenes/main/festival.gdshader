shader_type spatial;

uniform int finish;
uniform bool selected = false;
uniform vec3 tint = vec3(1.);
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
    float specular = .5;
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
        if (finish == -1 && abs(local.y+.6) < .02) {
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
            // At a distance fade the thread pattern before it aliases.
            float thread = finish == 0 ? 27. : 36.;
            vec2 yarn = p*thread + .1*noise(p*11.);
            float detail = 1.-smoothstep(.22,.62,max(fwidth(yarn.x),fwidth(yarn.y)));
            vec2 rib = cos(yarn*6.28318);
            float cross_thread = sin(yarn.x*3.14159)*sin(yarn.y*3.14159);
            float weave = mix(rib.x,rib.y,.5+.5*cross_thread);
            float lint = noise(p*75.);
            base *= .78+.23*lint+.18*weave*detail+.13*noise(p*13.);
            rough = .95;
            specular = .13;
            RIM = .32;
            RIM_TINT = .88;
            if (finish == 0 && c.r < .22) {
                rough = .23;
                specular = .48;
                RIM = 0.;
            }
        } else if (finish == 14 || finish == 17 || finish == 16) {
            base *= .91 + .15*speck;
            rough = .55;
        } else if (finish == 28 || finish == 29 || finish == 31) {
            rough = .19;
            base *= .88 + .18*noise(p*14.);
        } else if (finish == 10 || finish == 12 || finish == 3 || finish == 11 || finish == 13) {
            float fibers = noise(p*vec2(53.,12.))*.55 + noise(p*vec2(13.,67.))*.45;
            float light = .24;
            if (finish == 12) light = .5;
            if (finish == 10 && c.r > .7 && c.g < .2) {
                float longitude = atan(local.x,local.z);
                float ribs = pow(.5+.5*cos(12.*longitude),12.);
                float silk = .5+.5*cos(84.*local.y);
                base *= .92-.22*ribs+.05*silk;
                light = .55*exp(-4.2*local.y*local.y)*(1.-.64*ribs);
                base += vec3(.32,.088,.003)*light;
            }
            base *= .75 + .44*fibers;
            glow = base*light;
            rough = .79;
            specular = .19;
            if (finish == 3) base *= .84 + .16*cos(local.z*46.);
        } else if (finish == 1) {
            // Car paint: clear coat over metallic flake.
            rough = .17;
            specular = .68;
            metal = .10;
            base *= .94 + .12*noise(p*9.);
            RIM = .22;
            RIM_TINT = .95;
        } else if (finish == 2) {
            // Doped enamel over alloy.
            rough = .24;
            specular = .55;
            metal = .18;
            base *= .96 + .08*noise(p*12.);
        } else if (finish == 4) {
            // Molded plastic with a faint sheen break-up.
            rough = .28;
            specular = .6;
            base *= .96 + .08*noise(p*16.);
        } else if (finish == 5) {
            // Foam: matte with a slightly fuzzy edge.
            rough = .93;
            specular = .05;
            base *= .88 + .22*noise(p*40.);
            RIM = .3;
            RIM_TINT = .8;
        } else if (finish == 6 || finish == 20) {
            // Paper: dry matte with fiber speckle.
            rough = .74;
            specular = .14;
            base *= .9 + .16*noise(p*34.);
        } else if (finish == 18) {
            // Candy: glossy sugar shell, hint of translucency at the rim.
            rough = .12;
            specular = .7;
            base += base*.2*pow(1.-abs(dot(NORMAL, VIEW)), 2.);
        } else if (finish == 24) {
            // Drum: silk-wrapped body, drier parchment heads.
            rough = .5;
            specular = .3;
            base *= .9 + .18*noise(p*vec2(30., 12.));
        } else if (finish == 26) {
            // Rattle: lacquered wood with a glossy head.
            float grain = noise(vec2(p.x*40., p.y*4.));
            base *= .86 + .2*grain;
            rough = .38;
            specular = .45;
        } else if (finish == 27) {
            // Bamboo: vertical grain with node sheen.
            float grain = noise(vec2(p.x*60., p.y*3.));
            base *= .8 + .35*grain;
            rough = .42 + .2*grain;
            specular = .35;
        } else if (finish == 30) {
            // Woven basket: coarse straw with dark gaps.
            float straw = noise(p*vec2(48., 48.));
            base *= .72 + .4*straw;
            rough = .82;
            specular = .12;
        }
    }
    if (gilt || finish == 7 || finish == 8 || finish == 25) {
        metal = .72;
        rough = .24 + .10*speck;
        base = mix(vec3(.58,.213,.043),vec3(1.,.675,.245),smoothstep(.44,.90,c.g));
        float band = pow(abs(dot(reflect(-VIEW,NORMAL),normalize(vec3(.25,.85,.46)))),12.);
        glow += base*(.08 + .55*band);
    }
    if (finish == 7 || finish == 8 || (finish == 9 && gilt)) {
        // Warm polished faces, darker stamped recesses and a narrow reflection.
        float shine = dot(reflect(-VIEW,NORMAL),normalize(vec3(.45,.83,.33)));
        float polish = pow(abs(shine),16.);
        float stamp = smoothstep(.4,.66,c.g);
        base = mix(vec3(.67,.245,.009),vec3(1.,.645,.027),stamp);
        glow = base*(.21+.54*polish) + vec3(.07,.027,0.);
        metal = .66;
        rough = .19+.04*speck;
    }
    SPECULAR = specular;
    ALBEDO = base * tint;
    METALLIC = metal;
    ROUGHNESS = rough;
    EMISSION = glow + (selected ? vec3(.85,.72,.18) : vec3(0.));
}
