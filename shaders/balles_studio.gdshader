shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform int family;
uniform vec4 paint : source_color;
uniform vec3 finish; // métal, rugosité, intensité du brossage
uniform vec3 light_color : source_color = vec3(0.);
uniform float intensity = 0.;
uniform bool core = false;
uniform float lift = 0.; // éclaircit la balle pour la détacher du décor (Feel.BallLift)
uniform vec3 halo : source_color = vec3(.85,1.,.23); // liseré de couleur réservée (Feel.BallRimColor)
uniform float halo_power = 0.; // force du liseré (Feel.BallRim)
uniform sampler2D grain : hint_normal, filter_linear_mipmap;
uniform sampler2D rubber : source_color, hint_default_white, filter_linear_mipmap;
uniform sampler2D polar : source_color, hint_default_white, filter_linear_mipmap;
instance uniform vec4 motion_state : instance_index(0); // phase, puissance, impulsion, vol

void vertex() {
    float rate=UV2.x;
    if (family>0 && abs(rate)>.01) {
        float angle=motion_state.x*rate;
        vec2 pivot=vec2(0.);
        if (family==1) {
            if (abs(rate)>9.) {
                // Deux diaphragmes, chacun à dix pivots fixés dans la monture.
                angle=-sign(rate)*.70*smoothstep(.08,.98,motion_state.y);
                pivot=.033*vec2(cos(UV2.y),sin(UV2.y));
            } else {
                angle+=UV2.y*motion_state.z;
            }
        } else if (abs(rate)<1.9) {
            VERTEX*=1.-.08*motion_state.w;
        }
        float c=cos(angle),s=sin(angle);
        mat2 r=mat2(vec2(c,s),vec2(-s,c));
        if (family==1) {
            VERTEX.xy=pivot+r*(VERTEX.xy-pivot);
            NORMAL.xy=r*NORMAL.xy;
            TANGENT.xy=r*TANGENT.xy;
            BINORMAL.xy=r*BINORMAL.xy;
        } else {
            VERTEX.zx=r*VERTEX.zx;
            NORMAL.zx=r*NORMAL.zx;
        }
    }
}

void fragment() {
    float charge=motion_state.y;
    float kick=motion_state.z;
    vec3 surface=paint.rgb;
    if (family==0) surface*=texture(rubber,UV).rgb;
    surface=mix(surface,vec3(1.),lift*.5);
    ALBEDO=surface;
    METALLIC=finish.x;
    ROUGHNESS=finish.y;
    if (finish.z>0.) {
        NORMAL_MAP=texture(grain,UV).rgb;
        NORMAL_MAP_DEPTH=finish.z;
    }
    float e=core ? .07+1.41*charge+.47*motion_state.w : .54+.71*charge+.62*kick;
    vec3 shine=light_color*intensity*e;
    if (family==2 && intensity>0.) shine*=texture(polar,UV).rgb;
    float rim=1.-clamp(dot(NORMAL,VIEW),0.,1.);
    // Lisibilité des métaux sombres à l'ombre des tribunes.
    EMISSION=shine+surface*(.06+.19*rim*rim);
    if (family==0) EMISSION+=surface*(.09+.18*charge);
    EMISSION+=surface*lift*.3;
    // Contour lumineux d'une couleur que rien d'autre ne porte : la balle se repère à 15 m sur tout fond.
    EMISSION+=halo*halo_power*smoothstep(.1,.85,rim);
}
