shader_type spatial;
render_mode unshaded;
uniform vec2 left;
uniform vec2 right;

float ellipse(vec2 p, vec2 width){
    vec2 q=p/width;
    return exp(-dot(q,q));
}
float shoe(vec2 p){
    p.y-=.036;
    return .39*ellipse(p,vec2(.087,.20))+.38*ellipse(p,vec2(.055,.122));
}
void fragment(){
    vec2 p=((INV_VIEW_MATRIX*vec4(VERTEX,1.)).xz);
    vec2 uv=SCREEN_UV-vec2(.5,.4);
    vec3 backdrop=mix(vec3(.68,.75,.81),vec3(.42,.49,.59),smoothstep(.05,.81,length(uv)));
    float a=shoe(p-left)+shoe(p-right)+.21*ellipse(p,vec2(.44,.34));
    ALBEDO=backdrop*(1.-a);
}

