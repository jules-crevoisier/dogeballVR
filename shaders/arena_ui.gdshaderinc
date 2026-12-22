// Surfaces de l'interface, unités relatives à la hauteur de chaque pièce.
// La très légère courbure se fait dans l'espace du monde, avant les vues XR.
uniform vec3 accent : source_color;
uniform float ratio = 2.5;
uniform float mode = 0.0;
uniform float active = 0.0;
uniform float dim = 0.0;
uniform float bow = 0.;
uniform vec3 frost : source_color = vec3(.886,.91,.941);
uniform vec3 white : source_color = vec3(.957,.961,.969);
uniform vec3 aqua : source_color = vec3(.231,.698,.722);
uniform vec3 graphite : source_color = vec3(.102,.118,.141);

void vertex(){
    float u=UV.x*2.-1.;
    VERTEX.z+=bow*u*u;
}
void fragment(){
    vec2 p=(UV-.5)*vec2(ratio,1.);
    float aa=clamp(fwidth(p.y)*.71,.0005,.06);
    bool pane=mode==5. || mode==6. || mode==13.;
    bool button=mode==11. || mode==12. || mode==14.;
    float r=min(ratio*.44,pane ? .057 : (mode==14. ? .465 : .188));
    float margin=pane?.014:.032;
    vec2 q=abs(p)-vec2(.5*ratio,.5)+r+margin;
    float d=r-length(max(q,vec2(0.)))-min(0.,max(q.x,q.y));
    float edge=pane?.0035:.013;
    float rim=1.-smoothstep(edge-aa,edge+aa,d);
    vec3 col=mix(white,frost,UV.y);
    float alpha=.89;
    if(pane){
        // Une face opaline, un bord poli, un filet intérieur sur la tranche basse.
        float sheen=.42*pow(1.-UV.y,3.)+.19*(1.-smoothstep(0.,.48,abs(UV.x+UV.y*.39-.27)));
        col=mix(frost,vec3(1.),sheen);
        float bevel=1.-smoothstep(.0,.017,d);
        col=mix(col,vec3(.39,.485,.57),bevel*UV.y*.42);
        col=mix(col,vec3(1.),rim*.97);
        alpha=mode==6.?.965:mix(.68,.81,1.-UV.y);
        alpha=mix(alpha,1.,rim);
    }else if(button){
        float button_alpha=mode==12.?.95:.82;
        col=mix(white,vec3(1.),.86*(1.-UV.y));
        col=mix(col,mix(white,aqua,.38),active);
        if(mode==14.)col=mix(aqua,mix(aqua,white,.28),active);
        col=mix(col,active>.0?aqua:vec3(1.),rim*.88);
        alpha=mix(button_alpha,1.,max(active,mode==14.?1.:0.))*(1.-.73*dim);
    }else if(mode==4.){
        col=accent; alpha=1.; d=.5;
    }else if(mode==8.){
        d=.486-length(p);
        col=mix(graphite,accent,1.-smoothstep(.245-aa,.245+aa,length(p)));
        alpha=1.;
    }else{
        col=accent;
        alpha=mode==1.?.91:.94;
    }
    float mask=smoothstep(-aa,aa,d);
    float sh=(1.-smoothstep(0.,margin,max(0.,-d)))*(.06+.25*UV.y);
    ALBEDO=mix(graphite,col,mask);
    ALPHA=mix(sh,alpha,mask);
}
