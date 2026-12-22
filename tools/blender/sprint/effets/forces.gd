extends "res://flux.gd"
## Variation de champ selon la mécanique interne. Les couleurs, les routes,
## les sections et la cadence des trois familles sont indépendantes.
const ION := Color(.022,.201,1.)
const ICE := Color(.096,.54,1.)
const BRASS := Color(1.,.477,.121)
const LAGOON := Color(.005,.77,.62)
const STATIC := Color(.31,.97,1.)
const MINT := Color(.061,.48,.88)
var family := 0
var nose := Vector3(.743145,0.,.669131)

func choisir(index:int) -> void:
    family = index
    _pass.set_shader_parameter("whitepoint",[Vector3(.22,.136,.092),Vector3(.083,.137,.25),Vector3(.16,.27,.25)][family])
    _shell.set_shader_parameter("tint",[Vector3(1.,.095,.049),Vector3(.014,.22,1.),Vector3(.012,.9,.82)][family])

static func _frame(axis:Vector3) -> Basis:
    var x := (Vector3.UP if absf(axis.y)<.96 else Vector3.RIGHT).cross(axis).normalized()
    return Basis(x,axis.cross(x).normalized(),axis)

func _circle(at:Vector3,axis:Vector3,r:float,w:float,power:float,color:Color,angle:float=0.,span:float=TAU,count:int=47) -> void:
    var basis := _frame(axis)
    for i in count+1:
        var u := float(i)/count
        var a := angle+span*u
        var p := at+(basis.x*cos(a)+basis.y*sin(a))*r
        var h := basis.y*cos(a)-basis.x*sin(a)
        var k := 1. if span>=TAU else smoothstep(0.,.106,minf(u,1.-u))
        _knot(p,h,u,w*k,power*k,color,i!=0)

func _kinetic(t:float,k:float,blink:float) -> void:
    var axis := nose.normalized()
    var plane := _frame(axis)
    _halo(Vector3.ZERO,.364,.101*k,ION)
    _halo(axis*.108,.051,.68*k*k,ICE)
    _circle(axis*.104,axis,.016,.005,k*k*.6,ICE,0.,TAU,24)
    for j in 3:
        var s := float(j-1)
        var z := s*(.091-.025*k)
        var n := (axis+plane.x*.034*sin(3.*t+j)).normalized()
        var center := n*z
        var radius := .169-.037*absf(s)-.012*(1.-k)+.014*blink
        var phase := t*(1.9+j*.63)*(1. if j==1 else -1.)+j*2.15
        _circle(center,n,radius,.012,k*.36,ION)
        for i in 4:
            var a := phase+i*PI*.5
            _circle(center,n,radius+.004,.014 if j!=1 else .022,k*.87,ICE,a,1.235,13)
            for slot in 3:
                var b := a+1.235+.076*slot
                var radial := plane.x*cos(b)+plane.y*sin(b)
                var tint := BRASS if j==1 else ICE
                _flare(center+radial*(radius+.004),n,.007,.006,k*1.7,tint)
        if j==1:
            var tint := ION
            tint.a=.22
            _circle(center,n,radius,.031,.74*k,tint)
    for i in 26:
        var f := fposmod(_rand(101+i)+t*.91,1.)
        var p := _xy(5.5*i+.73*f)*(.128+.06*f)+Vector3.BACK*(.153-.306*_rand(20+i))
        _flare(p,axis,.011,.0046,sin(f*PI)*k,ICE)

func _plasma(t:float,k:float,blink:float) -> void:
    _halo(Vector3.ZERO,.356,.089*k,LAGOON)
    var axis := Vector3(-.19,.909,.38).normalized()
    var plane := _frame(axis)
    for j in 12:
        var phase := (j%2)*PI+t*2.88
        var tint := Color(.04,.51,.91) if j<4 else (Color(.17,.95,1.) if j<8 else MINT)
        if j<4: tint.a=.21
        for i in 55:
            var u := i/54.
            var a := phase+u*7.64+.054*sin(38.*u+3.1*t+j)
            var y := (u-.5)*.303+.009*cos(a*3.+t*4.+j*.7)
            var n := plane.x*cos(a)+plane.y*sin(a)
            var twist := -plane.x*sin(a)+plane.y*cos(a)
            var lift := .087*sin(u*PI)+.066+.009*sin(u*45.+t*6.+j)
            var r := (lift+.024*blink)*(.82+.18*k)
            var p := axis*y+n*r
            var tangent := (twist*r*7.64+axis*.303).normalized()
            var e := maxf(.0,sin(PI*u))*k
            var w := .044 if j<4 else (.014 if j<8 else .007)
            _knot(p,tangent,u,w*sqrt(e),e*(.44 if j>=8 else .79),tint,i>0)
    for j in 6:
        var phase := TAU*j/6.+t*1.77
        var n := plane.x*cos(phase)+plane.y*sin(phase)
        for i in 26:
            var u := i/25.
            var a := -.69+u*1.43
            var dir := n*cos(a)+axis*sin(a)
            var h := axis*cos(a)-n*sin(a)
            var amp := .5+.5*cos(t*12.+j*4.)
            var p := dir*(.12+sin(u*PI)*(.036+.011*sin(u*33.+t*9.))*amp)
            _knot(p,h,u,.009,k*amp*.81*sin(PI*u),STATIC,i>0)
    for j in 38:
        var f := fposmod(_rand(j*3)+t*(.311+_rand(188+j)*.58),1.)
        var a := j*1.71+f*2.78
        var h := (plane.y*cos(a)-plane.x*sin(a)+axis*.51).normalized()
        var p := (plane.x*cos(a)+plane.y*sin(a))*(.13+.057*_rand(15+j))+axis*(f-.5)*.244
        _flare(p,h,.012,.006,k*sin(PI*f),LAGOON)

func charger(clock:float,level:float,locked_for:float=-1.) -> void:
    if family==0:
        super.charger(clock,level,locked_for)
        return
    if level<.002:
        arreter()
        return
    var blink := 1.-smoothstep(.0,.24,locked_for) if locked_for>=0. else 0.
    _begin(clock,level,0.,family*1000)
    if family==1: _kinetic(clock,level,blink)
    else: _plasma(clock,level,blink)
    _submit()

func voler(clock:float,path:PackedVector3Array,level:=1.,turbulence:=1.) -> void:
    if family==0:
        super.voler(clock,path,level,turbulence)
        return
    if path.size()<2 or level<.002:
        arreter()
        return
    var n := path.size()-1
    var heavy := family==1
    _begin(clock,.51*level,0.,family*1000+3+n)
    var fill := ION if heavy else LAGOON
    _halo(Vector3.ZERO,.321,.079*level,fill)
    var previous := Vector3.ZERO
    var frames := []
    for i in n+1:
        var d := _tangent(path,i)
        if previous==Vector3.ZERO or absf(previous.dot(d))>.985: previous=_frame(d).x
        var x := (previous-d*d.dot(previous)).normalized()
        previous=x
        frames.append(Basis(x,d.cross(x).normalized(),d))
    for j in (9 if heavy else 14):
        var tint := fill
        if j<4: tint.a=.23
        elif j%2==0: tint=ICE if heavy else STATIC
        var width := (.097 if heavy else .069) if j<4 else (.014 if heavy else .012)
        for i in n+1:
            var u := float(i)/n
            var basis:Basis = frames[i]
            var phase := (j%4)*PI*.5+clock*2.4+u*1.71 if heavy else (j%2)*PI+clock*3.13+u*10.146
            var a := phase+sin(11.*u+clock+j)*(.067 if heavy else .26)+j*.059
            var edge := basis.x*cos(a)+basis.y*sin(a)
            var r := ((.045 if j<4 else .117) if heavy else (.075+.017*cos(clock+j*10.+u*13.)))*(1.-u*(.82 if heavy else .99))
            var p := path[i]+edge*r
            var e := level*(1.-u*u)*smoothstep(0.,.12,u)
            _knot(p,basis.z,u,width*(1.-u*.73),e*.78,tint,i!=0)
    if heavy:
        var head := -_tangent(path,0)
        _halo(head*.126,.077,level*.89,ICE)
        for i in 3:
            var u := fposmod(clock*.89+i/3.,1.)
            var at := head*(.117+.103*u)
            _circle(at,head,.071-.054*u,.016,level*sin(PI*u)*.94,ICE,0.,TAU,28)
            _circle(at-head*.005,head,.071-.054*u,.011,level*sin(PI*u)*.41,ION,0.,TAU,28)
        _flare(head*.16,head,.091,.028,level*.74,ICE)
        for i in 5:
            var u := fposmod(i/5.+clock*.56,1.)
            var at := mini(n-1,int(n*u))
            var p := path[at].lerp(path[at+1],n*u-at)
            var axis:Vector3 = frames[at].z
            var r := .134-.069*u
            _circle(p,axis,r,.016,sin(PI*u)*level,ICE,0.,TAU,32)
            _circle(p-axis*.014,axis,r*.93,.009,sin(PI*u)*level*.59,ION,0.,TAU,32)
    for j in 36:
        var f := fposmod(_rand(104+j)+clock*1.02,1.)
        var at := mini(n-1,int(n*f))
        var basis:Basis = frames[at]
        var p := path[at].lerp(path[at+1],n*f-at)
        p += (basis.x*cos(14.*j)+basis.y*sin(14.*j))*(.091+.073*_rand(j*3))
        _flare(p,basis.z,.009 if heavy else .027,.006,level*sin(PI*f)*1.44,BRASS if heavy else STATIC)
    _submit()

func recevoir(elapsed:float) -> void:
    if family==0:
        super.recevoir(elapsed)
        return
    var heavy := family==1
    var f := clampf(elapsed/(.527 if heavy else .34),0.,1.)
    if f>=1.:
        arreter()
        return
    var k := 1.-smoothstep(.11,1.,f)
    _begin(elapsed,k*.71,k,family*1000+1)
    var tint := ION if heavy else LAGOON
    _halo(Vector3.ZERO,.431,.11*k,tint)
    var flight_axis := Vector3(.374,.13,.944).normalized()
    var span := _frame(flight_axis)
    var extent := .129+.116*(1.-pow(1.-f,2.4))
    if heavy:
        for j in 4:
            var r := extent*(1.-j*.09)
            var p := flight_axis*(.037-.054*j)
            _circle(p,flight_axis,r,.023,k*.72,ICE)
            _circle(p,flight_axis,r+.006,.009,k*.84,ION)
            for i in 6:
                var a := i*TAU/6.+f*.7
                _circle(p,flight_axis,r+.015,.015,k*.76,BRASS if j==0 else ICE,a,.29,5)
    else:
        for j in 16:
            var a := j*TAU/16.
            var ray := span.x*cos(a)+span.y*sin(a)
            for i in 19:
                var u := i/18.
                var t := 1.43*u
                var r := .122+sin(u*PI)*(.065+.042*_rand(17*i+j))+.062*f
                var p := ray*r*cos(t)-flight_axis*r*sin(t)
                var h := -ray*sin(t)-flight_axis*cos(t)
                _knot(p,h,u,.011,k*(.4+.46*sin(PI*u)),STATIC if j%2 else LAGOON,i>0)
        _circle(Vector3.ZERO,flight_axis,extent,.011,k,STATIC)
        _circle(Vector3.FORWARD*.057,flight_axis,extent*.94,.01,k,LAGOON)
    for j in 54:
        var ray := (_xy(_rand(j+1)*TAU)+Vector3.BACK*2.*(_rand(j+73)-.5)).normalized()
        _flare(ray*(extent+.038*_rand(j)),ray,.032 if j%6==0 else .009,.009,k,BRASS if heavy else STATIC)
    _submit()
