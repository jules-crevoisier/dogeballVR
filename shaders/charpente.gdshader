shader_type spatial;
render_mode unshaded,cull_back,fog_disabled;

// La verrière a sa propre passe opaque. La patine des poutres et l'éclairage
// sont stables dans la maquette. La perspective conserve la parallaxe des deux yeux.
uniform sampler2D patine:filter_linear_mipmap,repeat_enable;
uniform sampler2D parvis:source_color,filter_linear_mipmap,repeat_disable;
uniform bool mosaic=false;
varying vec3 p;
varying vec3 normal_local;
varying vec3 eye;
varying vec3 paint;
varying vec3 tint;
varying float lamp;

void vertex() {
    p=VERTEX;
    normal_local=NORMAL;
    eye=transpose(mat3(MODEL_MATRIX))*(CAMERA_POSITION_WORLD-MODEL_MATRIX[3].xyz);
    float side=smoothstep(-4.,11.,-p.x);
    tint=mix(vec3(.29,.55,1.),vec3(1.,.51,.18),side);
    float sun=max(0.,dot(NORMAL,vec3(-.871,.417,-.26)));
    float sky=.52+.48*NORMAL.y;
    float arch=(1.-smoothstep(9.,11.,abs(p.x)))*smoothstep(11.,13.,abs(p.z));
    float top=smoothstep(1.8,9.2,p.y);
    vec3 surface=COLOR.rgb*(.13+vec3(.43,.58,.91)*sky+vec3(1.68,.78,.26)*sun);
    surface*=.76+.48*top+arch*.29;
    surface+=vec3(.02,.07,.17)*top*.14;
    lamp=1.-step(.25,COLOR.a);
    paint=mix(surface,COLOR.rgb*1.52,lamp);
}

void fragment() {
    vec3 delta=eye-p;
    float dist=length(delta);
    vec3 V=normalize(delta);
    vec3 N=normal_local;
    float rim=max(0.,1.-dot(N,V));
    float fres=rim*rim*rim;
    vec2 coord=abs(N.y)>.71 ? p.xz : vec2(p.x+p.z,p.y);
    float grit=texture(patine,coord*.86).b-.5;
    float side=smoothstep(-4.,11.,-p.x);
    float air=smoothstep(7.,24.,dist);
    vec3 c=paint;
    if(mosaic && p.y<-.048 && N.y>.98) {
        vec3 tile=texture(parvis,abs(p.xz)/vec2(12.,13.5)).rgb;
        float west=smoothstep(-6.4,6.6,-p.x);
        vec3 shade=mix(vec3(.335,.504,.706),vec3(.99,.615,.399),west);
        float ray=1.-smoothstep(.31,1.18,abs(mod(p.z+.28*p.x+.43,3.54)-1.77));
        c=tile*(shade+vec3(.452,.262,.111)*ray)*(.95+grit*.42);
        vec3 sheen=mix(vec3(.017,.047,.085),vec3(.164,.093,.051),west);
        c+=sheen*(.084+fres*.56)*(1.+grit*.72);
        c=mix(c,mix(vec3(.042,.093,.19),vec3(.301,.152,.093),west),air*.43);
    } else if(lamp<.5) {
        float z=abs(p.z);
        if(z>12.01 && p.y<5.55 && abs(N.z)>.94 && abs(p.x)<11.32) {
            vec2 brick=vec2(p.x*2.85+.5*mod(floor(p.y*6.),2.),p.y*6.);
            vec2 edge=abs(fract(brick)-.5);
            float ash=fract(52.982*fract(dot(floor(brick),vec2(.06711,.005837))));
            float cut=smoothstep(.432,.488,max(edge.x,edge.y));
            c*=1.+(ash*.16-.086-.155*cut)*step(12.69,z);
            float window=1.-smoothstep(.007,.022,min(abs(z-12.63),abs(z-13.12)));
            vec3 glow=mix(vec3(.045,.147,.311),vec3(.76,.299,.09),smoothstep(.55,.93,ash+.217*sin(p.x*1.67)));
            vec2 halo=vec2(mod(p.x+.97,1.94)-.97,p.y-2.31);
            c+=window*(mix(vec3(.215,.12,.064),glow,.26)*(.43+.23*N.y)*(1.+grit)+
                       vec3(.49,.208,.051)*exp(-length(halo)*2.));
        }
        c+=tint*(air*(.021+.074*side)+fres*.038);
        c+=vec3(.99,.48,.125)*smoothstep(.675,.993,dot(-V,vec3(-.888,.347,-.296)))*.55*air;
        c*=1.+grit*.59;
        float shaft=1.-smoothstep(.09,.47,abs(fract((p.y+.453*p.x)*.636)-.5));
        c+=vec3(.155,.077,.038)*shaft*side*air*side;
        c=mix(c,mix(vec3(.057,.12,.27),vec3(.35,.202,.16),side),.31*smoothstep(8.,28.,dist));
    }
    ALBEDO=c;
}
