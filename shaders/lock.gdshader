shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled;
uniform vec3 accent:source_color;
uniform float progress;
uniform bool blocked;
uniform bool locked;
uniform vec3 amber:source_color=vec3(.902,.604,.271);
uniform vec3 pearl:source_color=vec3(.957,.961,.969);
uniform vec3 slate:source_color=vec3(.165,.18,.208);

float line(float d,float w,float aa){
    return 1.-smoothstep(w-aa,w+aa,abs(d));
}
void fragment(){
    vec2 p=UV-.5;
    float r=length(p);
    float aa=max(fwidth(r)*.65,.001);
    float minor=min(abs(p.x),abs(p.y));
    float diagonal=abs(abs(p.x)-abs(p.y))*.7071;
    // Quatre branches ouvertes. Aucun aplat sur la cible.
    float mark=blocked ? max(diagonal-.015,abs(r-.087)-.053)
                       : max(minor-.009,abs(r-.060)-.024);
    float ring=max(abs(r-.307)-.008,.065-minor);
    float cardinal=max(minor-.010,abs(r-.356)-.085);
    float d=mark;
    if(locked){
        d=min(mark,min(ring,cardinal));
    }
    float ink=1.-smoothstep(-aa,aa,d);
    float rim=1.-smoothstep(.009-aa,.009+aa,d);
    float edge=1.-smoothstep(.015-aa,.015+aa,d);
    vec3 glyph=blocked ? accent : ((locked && r>.18) ? accent : slate);
    vec3 out_col=mix(slate,pearl,rim);
    out_col=mix(out_col,glyph,ink);
    float opacity=max(edge*.48,rim*.98);
    if(locked && !blocked && progress>.001){
        // Départ à six heures, un quart de cercle par palier sur chaque côté.
        // Retirer les lacunes aux points cardinaux du calcul de remplissage.
        float a=atan(abs(p.x),p.y+.00001)/3.141593;
        float gap=.052;
        a=clamp((a-gap-(a>.5?2.*gap:0.))/(1.-4.*gap),0.,1.);
        float amount=1.-smoothstep(progress-aa,progress+aa,a);
        amount*=smoothstep(.059-aa,.059+aa,minor);
        if(progress>.995) amount=smoothstep(.059-aa,.059+aa,minor);
        float stroke=abs(r-.379);
        float band=line(stroke,.016,aa)*amount;
        float border=line(stroke,.024,aa)*amount;
        out_col=mix(out_col,pearl,border);
        out_col=mix(out_col,amber,band);
        opacity=max(opacity,border);
    }
    ALBEDO=out_col;
    ALPHA=opacity;
}
