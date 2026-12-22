shader_type spatial;
render_mode unshaded,cull_back,fog_disabled;
#define PISTE_XR
#include "piste.gdshaderinc"

// Lumière cuite et peintures communes à la régie et aux deux yeux.
// La charpente et le parvis ont leur propre matériau sur le casque.
void fragment(){
    vec3 V=normalize(eye-p);
    if(p.y<.006 && normal_local.y>.96){
        float grit=texture(patine,p.xz*.86).b-.5;
        ALBEDO=floor_finish(V)*(1.+grit*.28);
    }else{
        vec3 N=normalize(normal_local);
        bool top=abs(N.y)>.71;
        vec2 st=top ? p.xz : vec2(p.x+p.z,p.y);
        vec3 leather=texture(patine,st*.86).rgb-.5;
        N=normalize(N+.144*(top ? vec3(leather.x,0.,leather.y) : leather.xyx));
        float sun=max(0.,dot(N,vec3(-.871,.417,-.26)));
        float sky=.52+.48*N.y;
        float f=max(0.,1.-dot(N,V));
        float fres=f*f*f;
        vec3 c=pigment*(.13+vec3(.43,.58,.91)*sky+vec3(1.68,.78,.26)*sun);
        float side=smoothstep(-4.,11.,-p.x);
        vec3 h=mix(vec3(.29,.55,1.),vec3(1.,.51,.18),side);
        float along=abs(fract(.225*(p.x+p.z)+.5)-.5);
        float stripeSun=smoothstep(.04,.18,abs(fract((p.z+.27*p.x+.32*p.y)*.688)-.5));
        c*=.85+smoothstep(.05,.13,along)*.095;
        c*=(.81+.19*stripeSun)*(1.+leather.b*.51);
        float spot=max(0.,dot(reflect(-V,N),vec3(-.843,.492,-.222)));
        spot*=spot; spot*=spot;
        c+=h*(.185*spot*spot+(.036+.22*fres)*sky*(1.+.64*leather.b));
        if(gallery){
            vec2 hall=p.xz*(p.x>0.?-1.:1.);
            float bounce=1.-smoothstep(.41,1.42,length(hall-vec2(-4.63,2.42)));
            float lamps=1.-smoothstep(0.,.38,abs(p.y-2.23));
            c+=vec3(.7,.335,.068)*bounce*(.146+.46*lamps);
            if(abs(p.y-2.45)<.004 && N.y>.95){
                c*=.775+texture(patine,p.xz*vec2(.123,2.38)).b*.527;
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
        ALBEDO=mix(c,pigment*1.52,lamp);
    }
}
