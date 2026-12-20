shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;

// RGB : peinture et occlusion de Blender. Alpha < 0,25 : tube lumineux.
uniform sampler2D dalles : filter_linear_mipmap,repeat_disable;
uniform bool court = false;
uniform bool suit = false;
uniform vec3 club : source_color = vec3(1.,.15,.01);

varying vec3 world;
varying vec3 n;
varying vec3 surface;
varying float lamp;
varying float lens;

void vertex() {
    world = (MODEL_MATRIX * vec4(VERTEX,1.)).xyz;
    n = normalize(MODEL_NORMAL_MATRIX * NORMAL);
    surface = COLOR.rgb;
    lens = suit && COLOR.r > .9 && COLOR.b > .9 && COLOR.g < .025 ? 1. : 0.;
    lamp = 1.-step(.25,COLOR.a);
    if(suit && COLOR.g > .53 && COLOR.r < .04 && COLOR.b < .09) surface=club;
}
void fragment() {
    vec3 N=normalize(n);
    vec3 V=normalize(CAMERA_POSITION_WORLD-world);
    vec3 R=reflect(-V,N);
    float rim=1.-clamp(dot(N,V),0.,1.);
    float key=max(0.,dot(N,vec3(-.413,.717,.56)));
    float sky=.52+.48*N.y;
    float strip=smoothstep(.865,.99,dot(R,vec3(-.28,.6,.75)));
    vec3 light=vec3(.18,.26,.43)+sky*vec3(.27,.44,.55)+key*vec3(1.,.62,.32);
    vec3 paint=surface*light;
    float f=rim*rim;
    paint+=vec3(.4,.72,1.)*(.04+f*.23)*strip;
    paint+=vec3(.045,.09,.16)*f*sky;
    if(suit){
        if (length(CAMERA_POSITION_WORLD-world)<.58){
            float d=length(CAMERA_POSITION_WORLD-world);
            if(fract(52.982*fract(dot(FRAGCOORD.xy,vec2(.06711,.005837))))>smoothstep(.24,.58,d)) discard;
        }
        paint+=vec3(.14,.28,.39)*f*f + vec3(.6,.65,.79)*strip*strip*.13;
        paint+=surface*.24;
        if(lens>.5){
            float glass = smoothstep(-.25,.84,R.y);
            float bar = smoothstep(.83,.96,abs(dot(R,normalize(vec3(-.5,.4,.7)))));
            float glint=1.-smoothstep(.0,.08,abs(R.y-.33));
            paint = mix(vec3(.006,.013,.027), mix(club,vec3(.22,.62,.98),.65),glass*.78);
            paint += vec3(.52,.79,1.)*(glint*.48+bar*.22+f*.23);
        }
    }else{
        vec3 endLight=mix(vec3(1.,.125,.025),vec3(.01,.43,1.),step(0.,world.x));
        float spill=smoothstep(3.,11.,abs(world.x));
        paint+=endLight*spill*(.032+max(0.,-sign(world.x)*N.x)*.18);
        if(court && world.y<.04 && N.y>.77){
            vec2 p=world.xz;
            vec3 tile=texture(dalles,p/vec2(15.,8.)+.5).rgb;
            // Ombres des poutres et reflets très flous des deux turbines.
            float projection=p.x+.37*p.y;
            float sun=smoothstep(.025,.069,abs(fract(projection/3.4+.5)-.5));
            float rail=smoothstep(.01,.035,abs(fract(p.y*.32+.4)-.5));
            float pool=1.-smoothstep(.2,4.8,abs(p.y+.17*p.x));
            paint*=.54+.7*sun*rail*pool;
            vec2 q=R.xz*max(0.,9.85-abs(p.x))/max(abs(R.x),.28);
            vec2 hit=vec2(p.y+q.y,length(q)*R.y-2.7);
            float radial=abs(length(hit)-3.2);
            paint+=endLight*(.17*f+.022)*max(0.,1.-radial*.53);
            paint+=vec3(.09,.16,.22)*f*pool;
            paint*=tile.r*(.51+tile.g*.85);
            paint+=vec3(.11,.14,.17)*tile.b*tile.r;
            paint+=vec3(.27,.16,.07)*smoothstep(.59,.84,tile.g)*sun*pool;
            paint*=.42+.58*smoothstep(0.,.74,min(7.36-abs(p.x),3.84-abs(p.y)));
        }
        paint+=vec3(.12,.07,.035)*smoothstep(3.,10.,world.y)*key;
    }
    vec3 c=mix(paint,surface*2.35,lamp);
    float depth=length(CAMERA_POSITION_WORLD-world);
    vec3 haze=mix(vec3(.066,.123,.208),vec3(.61,.33,.15),smoothstep(.0,.93,-V.z));
    float fog=smoothstep(7.,32.,depth);
    ALBEDO=mix(c,haze,fog*.78);
}
