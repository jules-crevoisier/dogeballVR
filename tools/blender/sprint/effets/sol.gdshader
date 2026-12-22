shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
varying vec3 world;
uniform vec3 tint=vec3(.145,.055,.038);
void vertex() { world=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz; }
float line(float d,float w){return 1.-smoothstep(w*.12,w,abs(d));}
void fragment() {
    vec2 p = world.xz;
    float r=length(p);
    vec3 col = vec3(.049,.058,.079);
    vec2 grid = abs(fract(p*7.+.5)-.5);
    float lineG = line(grid.x,.008)+line(grid.y,.008);
    col += vec3(.028,.03,.041)*lineG;
    col += tint*(line(r-.203,.0018)+line(r-.164,.0013)*.51);
    col += tint*.29*exp2(-r*r*39.);
    col *= 1.-.75*exp2(-r*r*155.);
    float angle = atan(p.y,p.x+.00001);
    col += tint*2.*line(mod(angle+.019,.392699)-.019,.005)*line(r-.201,.009);
    col += tint*1.35*line(r-.215,.0013)*smoothstep(.85,1.,sin(angle*3.));
    ALBEDO = mix(col,vec3(.024,.031,.042),smoothstep(.19,.89,r));
}
