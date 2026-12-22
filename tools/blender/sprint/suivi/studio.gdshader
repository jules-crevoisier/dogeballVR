shader_type sky;

// Broad studio panels reflected in paint and dark glass.
float card(vec3 d, vec3 aim, vec2 extent){
    vec3 n=normalize(aim);
    float facing=dot(d,n);
    if(facing<=0.) return 0.;
    vec3 right=normalize(cross(n,vec3(0.,1.,0.)));
    vec3 up=cross(right,n);
    vec2 p=abs(vec2(dot(d,right),dot(d,up))/facing)/extent;
    return 1.-smoothstep(.72,1.05,max(p.x,p.y));
}
void sky(){
    vec3 dir=EYEDIR;
    vec3 light=mix(vec3(.16,.18,.2),vec3(.09,.125,.165),smoothstep(-.2,.1,dir.y));
    light+=vec3(.95,.97,1.)*card(dir,vec3(-.48,.5,.75),vec2(.48,.16))*3.5;
    light+=vec3(.9,.95,1.)*card(dir,vec3(.84,.72,.26),vec2(.14,.46))*2.;
    light+=vec3(1.,.96,.89)*card(dir,vec3(.15,.55,-.75),vec2(.46,.22))*2.25;
    COLOR=light;
}

