shader_type spatial;
render_mode unshaded;
uniform float focus = 0.;
uniform float light = 0.;
uniform float film = 0.;
uniform int series = 0;
float line(float d,float w){return 1.-smoothstep(w*.12,w,abs(d));}
void fragment(){
    vec2 p = (UV-.5)*vec2(1.7777778,1.);
    float d = dot(p,p);
    vec3 col = vec3(.119,.135,.152) + vec3(.051,.055,.061)*(1.-d)*(.8+.2*sin(p.x*7.));
    float glow = smoothstep(.10,.52,p.y);
    col += vec3(.061,.066,.075)*glow;
    float depth = 1.+(p.y-.295)*1.24;
    vec2 v = vec2(p.x,p.y-.295)/max(.02,depth);
    vec2 grid = abs(fract(v*vec2(7.,15.)+.5)-.5);
    float lineG = line(grid.x,.006)+line(grid.y,.015);
    col += vec3(.07,.063,.071)*lineG*smoothstep(.15,.43,p.y);
    vec2 floorUV = v;
    floorUV.x -= round(v.x/.583)*.583;
    float foot = length(floorUV*vec2(1.,3.8));
    col += (vec3(.11,.087,.088)*line(foot-.16,.0036)+vec3(.05,.037,.026)*line(foot-.127,.003))*smoothstep(.15,.28,p.y);
    float focus_area = exp2(-pow(abs((floorUV.x-v.x+focus)*4.7),2.0));
    float brightness = mix(1.,.04+focus_area*(.34+1.6*light),film);
    float family = series==3 ? 1.+round(v.x/.583) : float(series);
    vec3 accent = family<.5 ? vec3(.14,.032,.026) : (family>1.5 ? vec3(.008,.142,.133) : vec3(.029,.059,.19));
    col += accent*exp2(-foot*foot*40.)*brightness;
    float spokes = line(abs(floorUV.x),.00094) + line(abs(floorUV.x)-.1115,.00081);
    col += vec3(.075)*line(foot-.159,.018)*spokes*smoothstep(.15,.28,p.y);
    col *= 1.-.49*exp2(-foot*foot*173.)*mix(1.,focus_area,film);
    col += accent*.64*light*film*exp2(-dot(p-vec2(focus,.0),p-vec2(focus,.0))*6.);
    float grain = fract(52.982*((fract(dot(FRAGCOORD.xy,vec2(.06711056,.00583715))))))-.5;
    ALBEDO = pow(col+grain*.009,vec3(2.2));
}
