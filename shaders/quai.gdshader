shader_type spatial;
render_mode ambient_light_disabled,specular_disabled,cull_back,fog_disabled;

#include "piste.gdshaderinc"

void fragment(){
    vec3 N=normalize(normal_local);
    vec2 coord=abs(N.y)>.71 ? p.xz : vec2(p.x+p.z,p.y);
    vec3 leather=texture(patine,coord*.86).rgb-.5;
    float grit=leather.b;
    vec3 relief=vec3(leather.x,leather.y,leather.x);
    if(abs(N.y)>.71)relief=vec3(leather.x,0.,leather.y);
    N=normalize(N+relief*(court?.144:.19));
    vec3 V=normalize(eye-p);
    float dist=length(eye-p);
    float sun=max(0.,dot(N,vec3(-.871,.417,-.26)));
    float sky=.52+.48*N.y;
    float fres=pow(max(0.,1.-dot(N,V)),3.);
    vec3 c=pigment*(.13+vec3(.43,.58,.91)*sky+vec3(1.68,.78,.26)*sun);
    if(court && p.y<.006 && normal_local.y>.96){
        c=floor_finish(V)*(1.+grit*.28);
    }else if(mosaic && p.y<-.048 && normal_local.y>.98){
        // Hors de la piste, la mosaïque est précalculée dans Blender.
        // Le même quart sert aux quatre angles de la verrière.
        vec2 st=abs(p.xz)/vec2(12.,13.5);
        vec3 tile=texture(parvis,st).rgb;
        float west=smoothstep(-6.4,6.6,-p.x);
        vec3 shade=mix(vec3(.335,.504,.706),vec3(.99,.615,.399),west);
        float ray=1.-smoothstep(.31,1.18,abs(mod(p.z+.28*p.x+.43,3.54)-1.77));
        c=tile*(shade+vec3(.452,.262,.111)*ray)*(.95+grit*.42);
        vec3 sheen=mix(vec3(.017,.047,.085),vec3(.164,.093,.051),west);
        c+=sheen*(.084+fres*.56)*(1.+grit*.72);
        float haze=smoothstep(7.,23.,dist);
        vec3 skyglass=mix(vec3(.042,.093,.19),vec3(.301,.152,.093),west);
        c=mix(c,skyglass,haze*.43);
    }else{
        float side=smoothstep(-4.,11.,-p.x);
        vec3 h=mix(vec3(.29,.55,1.),vec3(1.,.51,.18),side);
        if(court){
            float along=abs(fract(.225*(p.x+p.z)+.5)-.5);
            float crease=sin(17.*p.x+19.*p.z+sin(11.*p.y))+sin(19.*p.y+5.*p.z+.28*sin(23.*p.x));
            float wrinkles=exp(-19.*abs(p.y-.34))+exp(-21.*abs(p.y-.941));
            c*=.85+smoothstep(.05,.13,along)*.095+.18*wrinkles*crease;
            float spot=pow(max(0.,dot(reflect(-V,N),normalize(vec3(-.72,.42,-.19)))),9.);
            c+=h*spot*.19*(1.+wrinkles*crease);
            float grain=grit;
            float zone=exp(-abs(p.y-.887)*12.);
            vec2 pad=vec2(fract((coord.x-1.11)*.8)-.5,p.y-.64);
            float folds=.5+.5*cos((abs(pad.x)*9.+.027*sin(31.*pad.y)+pad.y*4.)*6.28);
            c*=1.-.145*zone*folds;
            float stripeSun=smoothstep(.04,.18,abs(fract((p.z+.27*p.x+.32*p.y)*.688)-.5));
            c*=.81+.19*stripeSun;
            c*=1.+grain*.51;
            c+=h*(.036+.22*fres)*sky*(1.+.64*grain);
            if(gallery){
                vec2 hall=vec2(p.x,p.z)*(p.x>0.?-1.:1.);
                float pad=length(hall-vec2(-4.63,2.42));
                float bounce=1.-smoothstep(.41,1.42,pad);
                float lamps=exp(-abs(p.y-2.23)*6.8)+exp(-abs(p.y-2.46)*6.8)*.28;
                c+=vec3(.7,.335,.068)*bounce*(.146+.46*lamps);
                // Platelage au-dessus du poste, planches dans la longueur.
                if (abs(p.y-2.45)<.004 && N.y>.95){
                    float timber=texture(patine,p.xz*vec2(.123,2.38)).b;
                    c*=.775+timber*.527;
                    c*=.65+.35*smoothstep(.03,.59,abs(hall.y-3.72));
                    c+=vec3(.36,.138,.047)*fres;
                }
            }
            if(practice){
                float lane=abs(abs(p.x)-(abs(p.x)>3.94?5.9:1.98));
                float glow=1.-smoothstep(.12,1.78,lane+.37*abs(3.47-p.y));
                c+=vec3(.94,.526,.193)*glow*glow*exp(-abs(3.47-p.y)*1.46)*smoothstep(3.21,3.68,abs(p.z))*.69;
            }
            c*=.46+.54*smoothstep(0.,.39,p.y);
        }else{
            float top=smoothstep(1.8,9.2,p.y);
            float arch=(1.-smoothstep(9.,11.,abs(p.x)))*smoothstep(11.,13.,abs(p.z));
            c*=.76+.48*top+arch*.29;
            float z=abs(p.z);
            if(z>12.01 && p.y<5.55 && abs(N.z)>.94 && abs(p.x)<11.32){
                // Joint de briques, bavette de pierre et reflets aux baies.
                float row=floor(p.y*6.);
                vec2 brick=vec2(p.x*2.85+.5*mod(row,2.),p.y*6.);
                vec2 edge=abs(fract(brick)-.5);
                float cut=smoothstep(.432,.488,max(edge.x,edge.y));
                float ash=fract(52.982*fract(dot(floor(brick),vec2(.06711,.005837))));
                c*=1.+(ash*.16-.086-.155*cut)*step(12.69,z);
                float glass_mask=max(1.-smoothstep(.007,.022,abs(z-12.63)),1.-smoothstep(.007,.022,abs(z-13.12)));
                vec3 glow=mix(vec3(.045,.147,.311),vec3(.76,.299,.09),smoothstep(.55,.93,ash+.217*sin(p.x*1.67)));
                c+=mix(vec3(.215,.12,.064),glow,.26)*glass_mask*(.18+.48*sky)*(1.+grit);
                float warm_pool=exp(-length(vec2(mod(p.x+.97,1.94)-.97,p.y-2.31))*2.);
                c+=vec3(.49,.208,.051)*warm_pool*glass_mask;
            }
            float air=smoothstep(7.,24.,dist);
            c+=h*air*(.021+.074*side);
            c+=vec3(.02,.07,.17)*top*.14;
            c+=vec3(.99,.48,.125)*smoothstep(.675,.993,dot(-V,normalize(vec3(-.87,.34,-.29))))*.55*air;
            c+=fres*h*.038;
            c*=1.+grit*.59;
            float bolt=exp(-abs(p.y-4.)*1.14)*exp(-abs(abs(p.x)-11.08)*1.48);
            c+=bolt*vec3(.39,.159,.039)*pow(.5+.5*cos(p.z*1.435),8.);
            float shaft=1.-smoothstep(.09,.47,abs(fract((p.y+.453*p.x)*.636)-.5));
            c+=vec3(.155,.077,.038)*shaft*side*air*side;
            c=mix(c,mix(vec3(.057,.12,.27),vec3(.35,.202,.16),side),.31*smoothstep(8.,28.,dist));
        }
    }
    float lit=1.-lamp;
    float strength=court ? .69 : .48;
    ALBEDO=c*strength*lit;
    EMISSION=mix(c*(1.-strength),pigment*1.52,lamp);
}

// Les personnages projettent leur ombre sur le PC.
void light(){
    if(LIGHT_IS_DIRECTIONAL) DIFFUSE_LIGHT+=vec3(ATTENUATION);
}
