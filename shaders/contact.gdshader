shader_type spatial;
render_mode unshaded,blend_mix,depth_draw_never,cull_disabled,shadows_disabled,fog_disabled;

// Un seul plan à la profondeur de la prise, jamais collé aux yeux.
// Les trois fuseaux du ballon se referment à la réception. Les deux
// familles de traits d'une parade partent du point de contact.
uniform float t : hint_range(0.,1.) = 1.;
uniform bool parry=false;
uniform bool perfect=false;
uniform float gain=1.0;
void fragment(){
    vec2 p=UV*2.-1.;
    float r=length(p);
    float aa=clamp(fwidth(r),.004,.042);
    float phase=atan(p.y,p.x+.00001)*.15915494;
    float ease=t*(2.-t);
    vec3 ivory=vec3(1.,.945,.703);
    float alpha;
    vec3 ink;
    if(parry){
        float ray=fract(phase*12.+.483);
        float long_ray=step(.49,fract(phase*6.+.242));
        float start=mix(.19,.84,ease);
        float span=.09+.26*long_ray+.06*(1.-t);
        float x=(r-start)/span;
        float width=.054*max(0.,1.-x*x);
        float slash=1.-smoothstep(width,width+aa,abs(ray-.5));
        alpha=slash*smoothstep(-.05,.07,x)*(1.-smoothstep(.88,1.,x));
        ink=mix(vec3(1.,.308,.012),ivory,clamp(1.1-x,0.,1.));
    }else{
        float travel=fract(phase*3.+t*.41);
        float radius=mix(.864,.40,ease)+.084*travel;
        float stroke=(.021+.037*travel)*smoothstep(.0,.11,travel)*(1.-smoothstep(.74,.82,travel));
        float blade=1.-smoothstep(stroke-aa,stroke+aa,abs(r-radius));
        alpha=blade*step(.0001,stroke);
        if(perfect){
            float d=abs(fract(phase*12.+.14)-.5);
            float mark=1.-smoothstep(.045,.056+aa,d);
            alpha=max(alpha,.82*mark*(1.-smoothstep(.026,.034+aa,abs(r-radius-.122))));
        }
        ink=mix(vec3(.053,.629,.873),ivory,travel);
    }
    ALBEDO=ink;
    ALPHA=gain*alpha*(1.-smoothstep(.57,1.,t))*smoothstep(.0,.065,t);
}
