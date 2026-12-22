shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled;
uniform float charge;
uniform vec3 accent:source_color;
uniform bool turning;
uniform float steer;
uniform bool lob;
uniform bool blocked;
uniform vec3 teal:source_color=vec3(.231,.698,.722);
uniform vec3 mist:source_color=vec3(.886,.91,.941);
uniform vec3 graphite:source_color=vec3(.102,.118,.141);

float mask(float d,float aa){return 1.-smoothstep(-aa,aa,d);}
void fragment(){
    vec2 p=(UV-.5)*vec2(5.,1.);
    float aa=max(.001,fwidth(p.y)*.65);
    float x=abs(p.x);
    float v=p.y+.049*x*x-.169;
    // Graduation incurvée, deux paliers et index mobile.
    float track=length(vec2(max(x-1.54,0.),v))-.109;
    float base=mask(track,aa);
    float rim=mask(track-.024,aa);
    float shade=mask(track-.060,aa);
    vec3 col=mix(graphite,vec3(.96,.975,1.),rim);
    col=mix(col,mix(mist,vec3(1.),.2),base);
    float opacity=max(.34*shade,.92*rim);
    float rail=mask(max(abs(v)-.053,max(x-1.533,.032-x)),aa);
    float front=charge*3.072-1.536;
    float fill=mask(p.x-front,aa);
    col=mix(col,mix(vec3(.21,.272,.314),accent,fill),rail);
    // Repères majeurs et demi-graduations sur le limbe.
    float ticks=abs(mod(p.x+.128,.256)-.128);
    float h=abs(mod(p.x+.384,.768)-.384)<.065 ? .122 : .066;
    float tick=max(ticks-.018,max(v+.136,-v-.136-h));
    if(x<1.6){
        col=mix(col,mist,mask(tick-.023,aa));
        col=mix(col,graphite,mask(tick,aa));
        opacity=max(opacity,.91*mask(tick-.023,aa));
    }
    float index_mark=max(abs(p.x-front)+.68*v-.175,max(.143-v,v-.255));
    col=mix(col,mist,mask(index_mark-.024,aa));
    col=mix(col,graphite,mask(index_mark,aa));
    opacity=max(opacity,mask(index_mark-.024,aa));
    if(turning){
        // Une seule extrémité pour une courbe, deux flèches montantes pour le lob.
        vec2 q=vec2(x-2.,p.y+.03);
        if(lob) q=vec2(-p.y-.225,p.x);
        float chevron=max(abs(abs(q.x+abs(q.y)-.07)-.084)-.033,abs(q.y)-.148);
        float active_mask=(lob || steer==0. || p.x*steer>0.) ? 1. : 0.;
        float outline=mask(chevron-.036,aa)*active_mask;
        col=mix(col,vec3(.98),outline);
        col=mix(col,blocked ? accent : teal,mask(chevron,aa)*active_mask);
        opacity=max(opacity,outline);
    }
    ALBEDO=col;
    ALPHA=opacity;
}
