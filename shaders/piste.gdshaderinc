// Repère de la maquette : valable également sous la coursive du lobby.
uniform sampler2D lightmap : filter_linear_mipmap,repeat_disable;
uniform sampler2D facades : source_color,filter_linear_mipmap,repeat_disable,hint_default_black;
uniform sampler2D patine : filter_linear_mipmap,repeat_enable;
uniform sampler2D parvis:source_color,filter_linear_mipmap,repeat_disable;
uniform bool mosaic=false;
uniform bool court=false;
uniform bool practice=false;
uniform bool gallery=false;
uniform bool printed=false;
varying vec3 p;
varying vec3 eye;
varying vec3 normal_local;
varying vec3 pigment;
varying float lamp;
void vertex(){
    p=VERTEX;
    eye=transpose(mat3(MODEL_MATRIX))*(CAMERA_POSITION_WORLD-MODEL_MATRIX[3].xyz);
    normal_local=NORMAL;
    pigment=COLOR.rgb;
    lamp=1.-step(.25,COLOR.a);
    #ifndef PISTE_XR
    // Hors terrain, la régie filme depuis la galerie ou derrière la
    // zone de départ. Effacer uniquement la coulisse située devant l'objectif.
    if(printed){
        float wing=min(COLOR.a,1.-COLOR.a);
        bool endwall=wing>.073 && wing<.16 && abs(eye.x)>7.51 && p.x*eye.x>0.;
        bool gallerywall=wing>=.16 && abs(eye.z)>4.12 && p.z*eye.z>0.;
        if(endwall || gallerywall) VERTEX=vec3(0.);
    }
    #endif
}
float stripe(float d,float w,float aa){return 1.-smoothstep(w-aa,w+aa,abs(d));}
vec3 glass(vec3 dir){
    float side=step(abs(dir.z),abs(dir.x));
    float face=mix(dir.z,dir.x,side);
    float horizontal=mix(-dir.x,dir.z,side)*sign(face);
    vec2 uv=vec2(horizontal,-dir.y)/max(.1,abs(face))*.5+.5;
    vec2 tile=vec2(step(0.,face),side);
    return textureLod(facades,(tile+clamp(uv,.022,.978))*.5,3.8).rgb;
}
vec3 floor_finish(vec3 view){
    vec2 q=p.xz;
    vec4 atlas=texture(lightmap,q/vec2(15.,8.)+.5);
    vec3 b=atlas.rgb;
    if(printed){
        // Pigments, filets et lumière projetée calculés ensemble dans Blender.
        // Aucun calcul de motifs par pixel, y compris dans la passe stéréo.
        float grazing=1.-clamp(view.y,0.,1.);
        vec3 ray=reflect(-view,vec3(0.,1.,0.));
        vec2 walls=(vec2(11.42,13.16)-sign(ray.xz)*q)/max(abs(ray.xz),vec2(.0001));
        vec3 hit=p+ray*min(walls.x,walls.y)-vec3(0.,1.,0.);
        hit.xy+=(atlas.a-.5)*vec2(.91,2.7);
        vec3 reflection=glass(hit)*(.035+.23*grazing*grazing)*(1.-smoothstep(8.7,12.8,hit.y));
        return b*b*1.7+reflection;
    }
    float ao=b.r,grain=b.g-.5,direct=b.b;
    vec2 a=abs(q);
    float aa=clamp(fwidth(q.x)+fwidth(q.y),.004,.04)*.55;
    float radius=length(q);
    float arc=length(vec2(a.x-6.94,q.y));
    vec3 red=vec3(.69,.083,.013);
    vec3 blue=vec3(.016,.09,.43);
    vec3 club=mix(red,blue,step(0.,q.x));
    vec3 base=vec3(.023,.059,.093);
    float edge=max(a.x-6.98,a.y-3.57);
    base=mix(base,club,.72*max(smoothstep(-aa,aa,edge),stripe(arc-2.27,.14,aa)));
    base=mix(base,club,.56*(1.-smoothstep(1.11,1.14,radius)));
    float paint=max(stripe(radius-1.17,.038,aa),stripe(edge+.095,.034,aa));
    paint=max(paint,stripe(q.x,.034,aa));
    paint=max(paint,stripe(arc-2.08,.031,aa));
    paint=max(paint,stripe(arc-2.48,.022,aa));
    paint=max(paint,stripe(a.x-5.62,.026,aa)*smoothstep(1.9,2.,a.y));
    base=mix(base,vec3(.84,.72,.54),paint*.91);
    if(practice){
        // Lames décalées vernies et traits d'exercice, sans les ombres des abris.
        float lane=abs(a.x-(a.x>3.94?5.9:1.98));
        vec2 st=q*vec2(6.7,.67);
        st.y+=fract(.437*floor(st.x));
        float tile=fract(dot(floor(st),vec2(.4356,.2763)));
        vec2 join=abs(fract(st)-.5);
        float seam=1.-max(stripe(join.x-.5,.015,aa*6.7),stripe(join.y-.5,.002,aa*.67));
        vec3 oak=mix(vec3(.363,.147,.05),vec3(.583,.32,.115),tile);
        float mark=length(vec2(lane,a.y-2.2));
        vec3 color=mix(vec3(.033,.102,.164),vec3(.506,.069,.023),step(0.,q.y));
        base=mix(oak,color,.9*smoothstep(1.452-aa,1.452+aa,lane));
        base=mix(base,color,(1.-smoothstep(.795-aa,.795+aa,mark))*.76);
        float paint2=max(stripe(lane-1.355,.022,aa),stripe(mark-.815,.028,aa));
        paint2=max(paint2,stripe(q.y,.028,aa)*step(lane,1.36));
        paint2=max(paint2,stripe(lane-1.24,.072,aa)*stripe(fract(q.y*2.+.5)-.5,.021,aa*2.));
        base=mix(base,vec3(.892,.793,.615),paint2*.95);
        base*=.91+.09*seam;
        ao=.49+.51*smoothstep(.03,1.,min(7.39-a.x,3.8-a.y));
    }
    float glint=1.-smoothstep(.0,.005+aa,abs(fract(q.x*.74+.5)-.5));
    float warm=1.-smoothstep(-6.,4.,q.x);
    vec3 lighting=vec3(.36,.51,.73)+vec3(1.55,.65,.18)*direct+vec3(.31,.1,.036)*warm;
    vec3 c=base*lighting*(1.+grain*.73-glint*.12);
    vec3 r=reflect(-view,vec3(0.,1.,0.));
    vec2 wall=(vec2(11.42,13.16)-sign(r.xz)*q)/max(abs(r.xz),vec2(.0001));
    float t=min(wall.x,wall.y);
    vec3 hit=p+r*t-vec3(0.,1.,0.);
    #ifdef PISTE_XR
    hit.y+=grain*3.1;
#else
    hit.y+=grain*3.1+sin(q.y*13.+q.x*1.1)*.12;
#endif
    hit.x+=grain*.85;
    float f=1.-max(0.,view.y);
    vec3 room=glass(hit);
    c+=room*(.075+.354*f*f)*(1.-smoothstep(8.7,12.8,hit.y))*(1.+grain*.8);
    float streak=exp(-abs(q.y+1.6-.3*q.x+grain*.51)*1.01);
    c+=vec3(.96,.43,.09)*direct*warm*(.07+.58*streak)*(.21+.79*f)*(1.+1.2*grain);
    return c*ao;
}
