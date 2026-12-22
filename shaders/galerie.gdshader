shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;

// Le repère du balcon suit le point de recentrage du casque.
// Le bois, les toiles et la ferronnerie restent ancrés à leur géométrie.
uniform sampler2D patine:filter_linear_mipmap,repeat_enable;
varying vec3 p;
varying vec3 n;
varying vec3 paint;
varying float lamp;

void vertex(){
    p=vec3(VERTEX.x,-VERTEX.z,VERTEX.y);
    n=vec3(NORMAL.x,-NORMAL.z,NORMAL.y);
    paint=COLOR.rgb;
    lamp=1.-step(.25,COLOR.a);
}

void fragment(){
    vec3 N=normalize(n);
    vec3 eye=(inverse(MODEL_MATRIX)*vec4(CAMERA_POSITION_WORLD,1.)).xyz;
    vec3 V=normalize(vec3(eye.x,-eye.z,eye.y)-p);
    vec3 R=reflect(-V,N);
    float face=1.-clamp(dot(N,V),0.,1.);
    float s=sign(p.x);
    vec2 centre=vec2(2.24*s,2.31);
    vec2 d=p.xy-centre;
    vec2 q=vec2(d.x*.719-s*d.y*.695,d.y*.719+s*d.x*.695);
    float r=length(d);
    vec2 uv=vec2(p.x+p.y*.41,p.z+p.y*.78);
    vec3 grain=texture(patine,uv*1.14).rgb-.5;
    float sky=clamp(.24+.54*N.z,0.,1.);
    vec3 key=vec3(1.,.57,.246)*max(0.,dot(N,normalize(vec3(-.72,-.34,.64))));
    vec3 bounce=vec3(.16,.42,.71)*max(0.,dot(N,normalize(vec3(.83,-.47,.56))));
    float upper=smoothstep(.72,3.8,p.z);
    vec3 coat=paint*(vec3(.24,.325,.494)+sky*.63+key*.69+bounce*.51);
    float gloss=smoothstep(.69,.98,R.z);
    vec3 beam=mix(vec3(1.,.47,.093),vec3(.125,.42,.92),step(.0,s));
    float pool=exp(-3.65*r*r);
    float window=smoothstep(.62,.98,dot(R,normalize(vec3(.39,.75,.53))));
    float edgeLight=pow(face,3.);
    vec3 glint=(gloss*.155+window*.19)*vec3(.76,.815,.971);
    glint+=vec3(.98,.54,.164)*smoothstep(.988,1.,dot(R,normalize(vec3(-.41,.84,.454))))*.43;
    if(p.z<.02 && N.z>.7){
        float idx=floor(p.x/.201+.5);
        vec2 st=p.yx*vec2(.197,1.);
        st.x+=idx*.174;
        vec3 tex=texture(patine,st*vec2(.44,2.9)).rgb-.5;
        float fibre=sin(p.x*381.+tex.r*7.65+sin(p.y*2.+idx)*2.012);
        float varnish=.91+.105*fibre+.72*tex.b;
        coat=paint*vec3(.64,.484,.359)*varnish;
        coat+=vec3(.085,.108,.143)*gloss;
        coat+=beam*.129*(1.-smoothstep(.145,3.,abs(q.x)))*(1.-pool);
        coat*=.265+.735*smoothstep(.638,1.3,r);
        coat+=vec3(.097,.058,.022)*window;
    }else if(abs(q.x)<.82 && q.y>.47 && q.y<.862 && p.z<3.12 && p.z>.48){
        // Tension, ourlet et ombre des deux montants.
        float outer=abs(q.x);
        float pleat=cos(q.x*24.+sin(.97*p.z+.42)*2.+sin(q.x*17.+p.z));
        float w=sin((q.x+.091*cos(p.z*1.33))*39.+.56*p.z);
        float occl=smoothstep(0.,.26,.83-outer)*smoothstep(0.,.365,3.168-p.z);
        float sun=.52+.455*smoothstep(.56,2.36,p.z);
        float shadow=smoothstep(.213,.615,length(vec2(q.x+.12,(p.z-1.42)*.764)));
        vec3 cloth=paint*(.46+.734*sun)*(.55+.55*occl)*(.597+.49*shadow);
        cloth*=.937+.116*pleat+.051*w+.228*grain.b;
        cloth+=vec3(.128,.098,.064)*pow(max(0.,.5+.5*pleat),8.)*.31*sun;
        coat=cloth+vec3(.165,.102,.049)*smoothstep(2.525,3.026,p.z);
    }else{
        coat+=glint*(.61+edgeLight)+vec3(.067,.093,.149)*edgeLight;
        coat+=vec3(.063,.036,.014)*smoothstep(2.4,3.2,p.z);
        coat+=beam*.034*pool;
        if(r<.851 && p.z<.566 && N.z>.631){
            coat*=.422+.878*smoothstep(.137,.52,r);
            coat+=beam*(.17+.12*grain.y)*smoothstep(.45,.589,r);
        }
        coat*=.995+.419*grain.b;
    }
    float halo=(1.-smoothstep(.01,.43,abs(q.y-.41)))*(1.-smoothstep(.01,.49,abs(p.z-3.)));
    coat+=vec3(.18,.073,.018)*halo;
    ALBEDO=mix(coat,paint*1.844,lamp);
}
