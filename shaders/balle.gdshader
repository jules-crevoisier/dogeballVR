shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;

// Le même patron sert à l'édition Blender et au ballon de match. Le relief R,
// la graduation G et le vernis B sont empaquetés dans une deuxième texture.
uniform sampler2D fleche : source_color, filter_linear_mipmap,repeat_disable;
uniform sampler2D empreinte : filter_linear_mipmap,repeat_disable;
uniform float charge=0.;
uniform vec3 signal_color : source_color=vec3(1.,.71,.12);
uniform float flight=0.;
uniform bool reduce_flashes=false;

void fragment(){
    vec3 ink=texture(fleche,UV).rgb;
    vec3 grip=texture(empreinte,UV).rgb;
    float seam=clamp(COLOR.r,0.,1.);
    float coat=grip.b;
    vec3 V=normalize(VIEW);
    vec3 N=normalize(NORMAL);
    float h=grip.r;
    vec2 gradient=vec2(dFdx(h),dFdy(h));
    float size=max(length(dFdx(UV)),length(dFdy(UV)))*1024.;
    N=normalize(N+vec3(-gradient.x,gradient.y,0.)*(.92-smoothstep(1.,4.,size)*.91));
    vec3 L=normalize(mat3(VIEW_MATRIX)*vec3(-.72,.69,.38));
    vec3 sky=normalize(mat3(VIEW_MATRIX)*vec3(.39,.75,-.53));
    vec3 R=mat3(INV_VIEW_MATRIX)*reflect(-V,N);
    float fres=1.-clamp(dot(N,V),0.,1.);
    float key=clamp(dot(N,L)*.61+.56,0.,1.);
    float fill=max(0.,dot(N,sky));
    float flash=pow(max(0.,dot(N,normalize(L+V))),25.+coat*68.);
    float bar=smoothstep(.71,.99,R.y);
    float foil=smoothstep(.67,.84,abs(R.x))*(1.-smoothstep(.10,.27,abs(R.y-.36)));
    float progress=clamp(charge,0.,1.);
    float live=max(flight,progress);
    float printed=smoothstep(.032,.086,grip.g);
    float segment=smoothstep(grip.g-.037,grip.g+.004,progress)*printed;
    float edge=4.*seam*(1.-seam);
    vec3 base=ink*(vec3(.35,.38,.49)+key*vec3(.803,.664,.438)+fill*vec3(.18,.24,.34));
    vec3 paint=base*(.935+.16*h+.084*edge);
    paint+=flash*vec3(.35,.291,.259)*(.61+coat*.96)+vec3(.45,.7,.98)*(.078+coat*.19)*(bar+foil);
    paint*=1.-seam*.77;
    vec3 team=mix(signal_color,vec3(1.,.916,.653),.18);
    float shine=reduce_flashes?1.:.96+.04*sin(TIME*9.);
    paint+=team*segment*1.16*shine;
    paint+=team*seam*smoothstep(.0,.28,live)*(.15+live*1.23);
    paint+=fres*fres*(vec3(.201,.185,.126)+team*(.49*live+.38*flight));
    paint+=team*(.048*flight+.06*progress);
    ALBEDO=paint;
}
