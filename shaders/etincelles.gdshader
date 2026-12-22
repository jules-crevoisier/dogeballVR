shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
uniform float elapsed=0.;
uniform vec3 tint : source_color;
uniform bool soft=false;
uniform bool inward=false;
uniform float size=1.;
varying float d;
void vertex(){
    // Chaque losange a sa propre direction, durée de vie et longueur.
    // Les normales stockent son axe transversal. Le shader les étire vers l'extérieur.
    float t=clamp(elapsed*(.87+.42*COLOR.r),0.,1.);
    float k=inward?1.-t:t;
    float dist=1.-(1.-k)*(1.-k);
    float span=mix(.28,1.,COLOR.g)*(.084+.13*(1.-k));
    float width=(.011+COLOR.r*.017)*(1.-.86*k);
    vec3 dir=normalize(VERTEX);
    VERTEX=VERTEX*(.065+.935*dist)+dir*(UV.x*span)+NORMAL*(UV.y*width);
    VERTEX.y-=.53*k*k;
    VERTEX*=size;
    d=length((MODELVIEW_MATRIX*vec4(VERTEX,1.)).xyz);
    COLOR.a=1.-smoothstep(.34,1.,t);
}
void fragment(){
    vec3 gold=mix(vec3(1.,.32,.018),vec3(1.,.925,.58),clamp(UV.x+.48,0.,1.));
    ALBEDO=mix(tint,gold,step(.32,COLOR.b));
    ALPHA=COLOR.a*smoothstep(.47,1.67,d)*(soft?.4:.97);
}
