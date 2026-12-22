shader_type spatial;
render_mode ambient_light_disabled, specular_disabled, cull_back, fog_disabled;

// RGB : peinture et occlusion de Blender. Alpha < 0,25 : tube lumineux.
uniform sampler2D dalles : filter_linear_mipmap,repeat_disable;
uniform sampler2D patine : filter_linear_mipmap,repeat_enable;
uniform bool court = false;
uniform bool suit = false;
uniform vec3 discharge = vec3(0.);
uniform bool avatar_fade = false;
uniform bool worn = false;
uniform vec3 forearm_end = vec3(0.);
uniform vec3 sleeve_root = vec3(0.);
uniform bool disabled_glove = false;
uniform float proximity = 0.;
uniform vec3 club : source_color = vec3(1.,.15,.01);

varying vec3 world;
varying vec3 n;
varying vec3 surface;
varying float lamp;
varying float lens;
varying float finish;
uniform sampler2D dossards : filter_linear_mipmap,repeat_disable;

// Manche en une seule surface Blender. Les deux courbes partagent la
// même tangente au coude. Le poignet et les phalanges restent suivis.
vec3 align_rib(vec3 u, vec3 axis) {
    vec3 k=cross(vec3(0.,1.,0.),axis);
    if(axis.y<-.999) return vec3(-u.x,-u.y,u.z);
    return u+cross(k,u)+cross(k,cross(k,u))/(1.+axis.y);
}

void vertex() {
    if(worn && VERTEX.y>.032 && dot(forearm_end,forearm_end)>.0001){
        vec3 a=vec3(0.,.032,0.);
        vec3 b=forearm_end;
        vec3 c=sleeve_root;
        bool first=VERTEX.y<.292;
        float t=clamp(first?(VERTEX.y-.032)/.260:(VERTEX.y-.292)/.273,0.,1.);
        vec3 u=normalize(b-a);
        vec3 v=normalize(c-b);
        vec3 tangent=normalize(u+v+.0001*u);
        vec3 p=first?a:b;
        vec3 q=first?b:c;
        float span=length(q-p);
        vec3 e=p+span*(first?vec3(0.,.22,0.):.215*tangent);
        vec3 f=q-span*(first?.215*tangent:.34*v);
        vec3 m=mix(mix(p,e,t),mix(e,f,t),t);
        vec3 l=mix(mix(e,f,t),mix(f,q,t),t);
        vec3 dir=normalize(l-m);
        vec3 rib=vec3(VERTEX.x,0.,VERTEX.z);
        VERTEX=mix(m,l,t)+align_rib(rib,dir);
        NORMAL=align_rib(NORMAL,dir);
    }
    world = (MODEL_MATRIX * vec4(VERTEX,1.)).xyz;
    n = normalize(MODEL_NORMAL_MATRIX * NORMAL);
    surface = COLOR.rgb;
    finish = COLOR.a;
    lens = suit && COLOR.r > .9 && COLOR.b > .9 && COLOR.g < .025 ? 1. : 0.;
    lamp = 1.-step(.25,COLOR.a);
    if(suit && COLOR.g > .04 && COLOR.r < .002 && COLOR.b < .002) surface=club*COLOR.g;
}
void fragment() {
    vec3 N=normalize(n);
    vec3 grain=texture(patine,UV*.76).rgb-.5;
    if(suit)N=normalize(N+vec3(grain.x,grain.y,grain.x)*.116);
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
        if (avatar_fade && !worn && length(CAMERA_POSITION_WORLD-world)<.58){
            float d=length(CAMERA_POSITION_WORLD-world);
            if(fract(52.982*fract(dot(FRAGCOORD.xy,vec2(.06711,.005837))))>smoothstep(.24,.58,d)) discard;
        }
        // Les UV suivent les pièces du vêtement, y compris les replis des ourlets.
        float cloth=step(.49,finish)*step(finish,.94);
        float shirt=step(.68,finish)*step(finish,.84);
        vec3 base=surface;
        float fiber=1.;
        if(shirt>.5){
            vec3 atlas=texture(dossards,UV).rgb;
            float ink=mix(atlas.g,atlas.r,step(.753,finish));
            float ao=clamp(max(surface.r,max(surface.b,surface.g))/max(.05,max(club.r,club.b)),.25,1.);
            base=mix(base,vec3(.95,.795,.546)*ao,ink);
            fiber=.25+atlas.b*.95;
        }else if(abs(finish-.56)<.008){
            // Le tissage ajouré de la tige disparaît à distance avant le moiré.
            vec2 grid=UV*71.;
            float fine=1.-smoothstep(.26,.83,max(fwidth(grid.x),fwidth(grid.y)));
            grid.x+=mod(floor(grid.y),2.)*.5;
            float hole=1.-smoothstep(.116,.236,length(fract(grid)-.5));
            fiber=.89-.43*hole*fine;
        }else if(cloth>.5){
            bool rib=finish>.85;
            float step_u=rib ? UV.x*61.+UV.y*9. : UV.x*114.+UV.y*29.;
            float visibility=1.-smoothstep(.28,.92,fwidth(step_u));
            float ridge=cos(step_u*6.283);
            fiber=1.+visibility*ridge*(rib?.29:(finish<.54?.035:.09));
            if(finish>.615 && finish<.68){
                float v=1.-UV.y;
                float hem=1.-smoothstep(.004,.012,abs(v-.062));
                fiber*=1.-.44*hem;
            }
        }
        float sun=max(0.,dot(N,vec3(-.871,.417,-.26)));
        float edge=max(0.,dot(N,vec3(.76,.52,-.384)));
        vec3 fill=vec3(.125,.158,.245)+sky*vec3(.26,.34,.55)+key*vec3(.51,.32,.16);
        vec3 lit=fill+vec3(1.13,.492,.168)*sun+vec3(.115,.26,.56)*edge;
        float lacquer=step(.434,finish)*step(finish,.453);
        float chrome=(1.-cloth)*(1.-lacquer*.74);
        vec3 bounce=vec3(1.,.452,.138)*sun*sun+vec3(.212,.415,1.)*edge;
        float glint=smoothstep(.86,.97,R.y);
        float bar=1.-smoothstep(.018,.09,abs(R.y-.37));
        float hot=smoothstep(.88,.993,dot(R,vec3(-.871,.417,-.26)));
        vec3 highlight=vec3(.5,.71,1.)*(strip*.29+glint*.11+bar*.22)+vec3(1.,.64,.33)*hot;
        float abrasion=1.+grain.b*(.25+.41*chrome);
        float glancing=pow(max(0.,dot(R,normalize(vec3(.68,.25,-.41)))),29.);
        float silk=pow(max(0.,dot(N,normalize(V+vec3(-.72,.46,.39)))),16.);
        paint=base*lit*fiber*abrasion;
        paint+=vec3(.15,.26,.56)*chrome*glancing;
        paint+=vec3(.046,.036,.027)*silk*cloth;
        paint+=vec3(.74,.59,.42)*smoothstep(.368,.497,grain.b)*chrome*.36;
        paint+=chrome*highlight*(.56+.86*f);
        paint+=bounce*f*(.31+.47*chrome);
        paint+=vec3(.32,.43,.68)*f*sky*(.051+.16*chrome);
        paint+=vec3(.043,.056,.084)*cloth*key*key*(.54+f)*fiber;
        if(finish<.36)paint+=base*.41;
        if (worn) {
            if (distance(CAMERA_POSITION_WORLD,world)<.112) discard;
            if (disabled_glove) paint=mix(paint,vec3(dot(paint,vec3(.30,.59,.11)))*.52,.88);
            paint+=proximity*vec3(.035,.48,.9)*(.14+f*1.7);
        }
        if(lens>.5){
            float glass = smoothstep(-.25,.84,R.y);
            float reflection = smoothstep(.83,.96,abs(dot(R,normalize(vec3(-.5,.4,.7)))));
            float sparkle=1.-smoothstep(.0,.08,abs(R.y-.33));
            paint = mix(vec3(.006,.013,.027), mix(club,vec3(.22,.62,.98),.65),glass*.78);
            paint += vec3(.52,.79,1.)*(sparkle*.48+reflection*.22+f*.23);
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
    if(suit && discharge.x>.001){
        // Front de décharge ambre du col aux chaussures. Les imprimés restent lisibles.
        float level=discharge.z-world.y-1.68*(1.-discharge.y);
        float fuse=1.-smoothstep(.006,.069,abs(level));
        float hot=f*.67+.11*lamp+fuse*(.24+.47*f);
        c=mix(c,c*vec3(.67,.46,.39)+vec3(1.,.352,.027)*hot,discharge.x);
    }
    float depth=length(CAMERA_POSITION_WORLD-world);
    vec3 haze=mix(vec3(.066,.123,.208),vec3(.61,.33,.15),smoothstep(.0,.93,-V.z));
    float fog=smoothstep(7.,32.,depth);
    c=mix(c,haze,fog*.78);
    float amount=suit?.41:0.;
    ALBEDO=c*amount;
    EMISSION=c*(1.-amount);
}

// Les personnages projettent leur ombre sur le PC. En VR, le soleil sans
// ombre donne ATTENUATION=1 et on conserve l'éclairage précalculé.
void light(){
    if(LIGHT_IS_DIRECTIONAL) DIFFUSE_LIGHT+=vec3(ATTENUATION);
}
