shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled;
uniform vec3 tint : source_color;
uniform float elapsed=0.;
uniform bool catch_in=false;
uniform bool parry=false;
varying float far_view;
void vertex(){
    far_view=smoothstep(.57,2.1,distance(MODEL_MATRIX[3].xyz,CAMERA_POSITION_WORLD));
    MODELVIEW_MATRIX=VIEW_MATRIX*mat4(INV_VIEW_MATRIX[0],INV_VIEW_MATRIX[1],INV_VIEW_MATRIX[2],MODEL_MATRIX[3]);
    VERTEX*=mix(.60,1.48,far_view);
}
void fragment(){
    vec2 d=(UV-.5)*2.;
    float r=length(d);
    float a=atan(d.y,d.x+.00001);
    float k=1.-(1.-elapsed)*(1.-elapsed);
    float f=catch_in?1.-k:k;
    float radius=.19+.6*f;
    float aa=max(.008,fwidth(r));
    float sweep=a+f*1.98+r*(parry?.17:1.75);
    float crown=cos(sweep*(parry?7.:3.))*.5+.5;
    float weight=.019+crown*.082;
    float edge=abs(r-radius+.06*crown);
    float hull=1.-smoothstep(weight,weight+aa,edge);
    float rim=1.-smoothstep(.011,.013+aa,abs(r-radius-.009));
    float gap=smoothstep(.22,.48,crown);
    float hair=1.-smoothstep(.008,.015+aa,abs(r-radius+.182));
    float mask=smoothstep(.23,.44,r)*(1.-smoothstep(.90,1.,r));
    float ray=pow(max(0.,cos(a*(parry?13.:7.)+radius*.8+.45)),26.);
    ray*=smoothstep(-.23,-.04,r-radius)*(1.-smoothstep(.08,.30,r-radius));
    float paper=max(hull*gap,max(rim*gap,max(hair*(1.-gap),ray)));
    ALBEDO=mix(tint,vec3(1.,.884,.57),max(ray,max(rim,.77*hair)));
    ALPHA=mask*paper*(1.-smoothstep(.31,1.,elapsed))*mix(.48,.97,far_view);
}
