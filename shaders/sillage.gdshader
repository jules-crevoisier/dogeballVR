shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled;
uniform vec3 tint : source_color;
uniform float heat;
uniform float curl;
uniform float motion;
uniform bool passage=false;
uniform bool soft=false;
uniform int family=-1;
varying float distance_to_eye;
void vertex() {
    distance_to_eye=length((MODELVIEW_MATRIX*vec4(VERTEX,1.)).xyz);
}
float stripe(float d,float w,float aa) {
    return 1.-smoothstep(w-aa,w+aa,d);
}
void fragment(){
    float u=UV.x;
    float layer=floor((UV.y+2.)*.25);
    float y=UV.y-4.*layer;
    float aa=clamp(fwidth(y)*.59,.01,.32);
    float m=soft?0.:motion;
    float life=smoothstep(.03,.38,u)*(.44+.56*u);
    vec3 ivory=vec3(1.,.89,.59);
    vec3 brass=vec3(1.,.43,.037);
    float alpha;
    vec3 ink;
    if(layer<.5){
        float tail=1.-u;
        float rip=tail*(.102*sin(u*19.+m)+.036*sin(u*36.-m));
        float off=y-rip;
        float h=abs(off);
        float edge=(.17+.36*u+.078*heat);
        float hull=stripe(h,edge,aa);
        float flame=stripe(abs(off+.088*tail),(.06+.16*heat)*u,aa);
        float rule=stripe(abs(off+edge-.084),.043+.018*heat,aa);
        float strokes=stripe(abs(h-(.83-.19*u+sin(u*18.+m)*.048)),.04,aa);
        strokes*=smoothstep(-.64,.06,cos(18.*u-2.*m+sign(off)*1.7));
        float break_up=smoothstep(.03,.58,u+.18*sin(19.*off+u*5.+m));
        ink=mix(vec3(.015,.021,.057),tint*1.14,.47+.53*stripe(h,edge-.065,aa));
        ink=mix(ink,ivory,flame*(.62+.36*heat));
        ink=mix(ink,mix(ivory,brass,curl),max(rule*.93,strokes));
        alpha=max(hull*break_up,strokes)*life;
        if(passage){
            float chevron=fract(5.*u-.14*abs(off)+.09*m);
            alpha*=.57+.43*smoothstep(.07,.14,chevron);
            ink=mix(ink,vec3(.69,1.,.83),stripe(abs(chevron-.2),.097,.034));
        }
    }else{
        float k=cos(13.*u+layer*2.7+m);
        float w=clamp(.38+k*.33+.14*heat,.05,.97);
        alpha=stripe(abs(y),w,aa)*life*smoothstep(-.96,-.3,k);
        ink=mix(mix(ivory,tint,.32),brass,curl*.78);
    }
    if (family>=0 && !passage) {
        vec3 shell=family==0 ? vec3(1.,.092,.056) : (family==1 ? vec3(.034,.32,1.) : vec3(.008,.90,.76));
        vec3 hot=family==0 ? vec3(1.,.67,.43) : (family==1 ? vec3(.33,.86,1.) : vec3(.64,1.,.98));
        if (layer<.5) {
            // Le filet central conserve la couleur de l'équipe du lanceur.
            float w=abs(y+.09*(1.-u)*sin(21.*u+m));
            float fire=stripe(w,.043+.083*u+.072*heat,aa);
            float edge=stripe(abs(w-.34*u-.16),.062,aa);
            ink=mix(ink,shell,.43*edge);
            ink=mix(ink,hot*1.22,fire*.89);
            alpha=max(alpha,.47*life*(1.-smoothstep(.0,.97,w)));
        } else if (layer>2.5) {
            ink=mix(shell,hot,1.-smoothstep(.07,.55,abs(y)));
            alpha=life*(1.-smoothstep(.23,.94,abs(y)))*.83;
        } else {
            float bright=1.-smoothstep(.01,.47,abs(y));
            ink=mix(shell,hot*1.19,bright);
            float plume=family==0 ? .87+.13*cos(u*21.+m) : .93;
            alpha=max(alpha,life*plume*(1.-smoothstep(.1,.98,abs(y))));
        }
    }
    ALBEDO=ink;
    ALPHA=min(.94,alpha)*(soft?.52:1.)*smoothstep(.26,.97,distance_to_eye);
}
