extends Node3D
## Charge, trajectoire et réception du Core. Le parent fournit les poses
## réelles. Cette classe ne change ni la position ni la vitesse de la balle.
## La transformation porte sur le centre de la balle, sans sa rotation.
## Toutes les mesures sont en mètres. L'échelle nominale est un rayon de 12 cm.

const FIL = preload("res://fil.gdshader")
const COQUE = preload("res://coque.gdshader")
const FEU = Color(1.,.111,.077)
const ROSE = Color(.94,.044,.086)
const PECHE = Color(1.,.31,.204)
const BRAISE = Color(.936,.211,.167)
const FROID = Color(.27,.406,.91)

var _ribbon := MeshInstance3D.new()
var _sphere := MeshInstance3D.new()
var _shell := ShaderMaterial.new()
var _pass := ShaderMaterial.new()
var _points := PackedVector3Array()
var _tangents := PackedVector3Array()
var _uv := PackedVector2Array()
var _hw := PackedVector2Array()
var _colors := PackedColorArray()
var _indices := PackedInt32Array()
var _mesh := ArrayMesh.new()
# Connectivité immuable pour les variantes ayant le même nombre de nœuds.
static var _faces := {}
var _layout := 0
var _reuse := false

func _ready() -> void:
    _pass.shader = FIL
    _pass.render_priority = 3
    _ribbon.mesh = _mesh
    _ribbon.material_override = _pass
    _ribbon.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    _ribbon.extra_cull_margin = .28
    _ribbon.name = "Rubans"
    add_child(_ribbon)
    var s := SphereMesh.new()
    s.radius = .12
    s.height = .24
    s.radial_segments = 48
    s.rings = 24
    _shell.shader = COQUE
    _sphere.material_override = _shell
    _sphere.mesh = s
    _sphere.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    _sphere.name = "Onde"
    add_child(_sphere)
    _sphere.hide()

func _begin(clock:float, charge:float, impact:float=0., layout:int=0) -> void:
    _layout=layout
    _reuse=_faces.has(layout)
    _points.clear()
    _tangents.clear()
    _uv.clear()
    _hw.clear()
    _colors.clear()
    _indices=_faces[layout] if _reuse else PackedInt32Array()
    _sphere.visible = charge+impact>.01
    if _sphere.visible:
        _shell.set_shader_parameter("charge",charge)
        _shell.set_shader_parameter("impact",impact)
        _shell.set_shader_parameter("clock",clock)
        _sphere.scale = Vector3.ONE*(1.008+impact*.103)

func _submit() -> void:
    _mesh.clear_surfaces()
    if _points.is_empty(): return
    if not _reuse and _faces.size()<48:
        _faces[_layout]=_indices
    var a := []
    a.resize(Mesh.ARRAY_MAX)
    a[Mesh.ARRAY_VERTEX] = _points
    a[Mesh.ARRAY_NORMAL] = _tangents
    a[Mesh.ARRAY_COLOR] = _colors
    a[Mesh.ARRAY_TEX_UV] = _uv
    a[Mesh.ARRAY_TEX_UV2] = _hw
    a[Mesh.ARRAY_INDEX] = _indices
    _mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,a)

# Chaque ligne de champ forme deux tubes concentriques. La gaine diffuse,
# le cœur plus fin reste lisible de près. Les positions des sommets sont
# identiques pour les deux yeux, sans multiplication par la matrice de vue.
var _axis := Vector3.ZERO
const HEX := [Vector2(1.,0.),Vector2(.5,.8660254),Vector2(-.5,.8660254),Vector2(-1.,0.),Vector2(-.5,-.8660254),Vector2(.5,-.8660254)]

func _section(p:Vector3,x:Vector3,y:Vector3,u:float,radius:float,power:float,color:Color,join:bool,stride:int,layer:float,latitude:=0.) -> void:
    var start := _points.size()
    for i in 6:
        var polar:Vector2 = HEX[i]
        var normal := x*polar.x + y*polar.y
        _points.append(p + normal*radius)
        _tangents.append(normal*cos(latitude)+Vector3.BACK*sin(latitude) if latitude!=0. else normal)
        _uv.append(Vector2(u,layer))
        _hw.append(Vector2(0.,power))
        _colors.append(color)
        if join and not _reuse:
            var a := start+i
            var b := start+(i+1)%6
            _indices.append(a-stride)
            _indices.append(b-stride)
            _indices.append(b)
            _indices.append(a-stride)
            _indices.append(b)
            _indices.append(a)

func _knot(p:Vector3,tangent:Vector3,u:float,radius:float,power:float,color:Color,join:bool) -> void:
    # Transport parallèle de la section pour qu'elle ne se retourne pas
    # au passage d'un axe de la scène.
    var t := tangent.normalized() if tangent.length_squared()>.000001 else Vector3.UP
    if not join or absf(_axis.dot(t))>.987:
        _axis = Vector3.UP if absf(t.y)<.8 else Vector3.LEFT
    _axis = (_axis-t*_axis.dot(t)).normalized()
    var y := t.cross(_axis)
    if (color.a>.15 and color.a<.6) or (color.a>.8 and color.a<.96):
        _section(p,_axis,y,u,radius*.76,power,color,join,6,1.)
    else:
        _section(p,_axis,y,u,radius*.052,power,color,join,12,0.)
        _section(p,_axis,y,u,radius*.62,power,color,join,12,1.)

func _halo(p:Vector3,r:float,power:float,tint:=FEU) -> void:
    tint.a = .5
    # Les halos sont des ellipsoïdes translucides imbriqués dans la géométrie.
    var segments := 12 if r>.1 else 5
    var radius := r*.78
    for i in segments+1:
        var a := PI*i/segments-PI*.5
        _section(p+Vector3.BACK*(radius*sin(a)),Vector3.RIGHT,Vector3.UP,
            0.,radius*cos(a),power,tint,i>0,6,1.,a)

func _flare(p:Vector3,dir:Vector3,half_length:float,width:float,power:float,tint:=PECHE) -> void:
    tint.a = .7
    _knot(p-dir*half_length,dir,-1,.00004,.0,tint,false)
    _knot(p,dir,0,width,power,tint,true)
    _knot(p+dir*half_length,dir,1,.00004,.0,tint,true)

func _star(p:Vector3,dir:Vector3,scale_factor:float,power:float) -> void:
    var side := Vector3(-dir.y,dir.x,.02).normalized()
    _flare(p,dir,.089*scale_factor,.013*scale_factor,1.3*power)
    _flare(p,side,.046*scale_factor,.009*scale_factor,.91*power)
    _halo(p,.065*scale_factor,.62*power)
    _halo(p,.018*scale_factor,.84*power,PECHE)

static func _rand(i:int) -> float:
    return fposmod(sin(i*267.269+3.146)*4555.655,1.0)

static func _xy(a:float) -> Vector3:
    return Vector3(cos(a),sin(a),0.)

func _orbit(angle:float,phase:float,f:float,k:float,i:int) -> void:
    var x := _xy(angle)
    var y := _xy(angle+PI*.5)
    var z := Vector3.BACK
    var radius := lerpf(.118,.159,k)
    for j in 3:
        var tint := FEU if j==0 else (ROSE if j==1 else PECHE)
        tint.a = .2 if j==1 else 1.
        var n := 56 if j==0 else 44
        for b in n+1:
            var u := float(b)/n
            var a := u*TAU + phase
            var dir := x*cos(a)+y*sin(a)*f + z*(.9*sin(a))
            var side := .012*sin(3.*a+phase) + (.006*j)*cos(3.*a+phase*.43+i)
            var p := radius*dir + y*side
            var t := (-x*sin(a)+y*cos(a)*f+z*.9*cos(a)).normalized()
            var weight := .52+.48*sin(2.*a-phase*2.7+.3*j)
            var level := (.10+weight*weight)*(.61+.41*absf(cos(a)))*k
            if j==1: level *= .81
            if j==2: level *= .32
            var thick := (.02 if j==0 else (.041 if j==1 else .005))*(.55+.47*weight)
            _knot(p,t,u,thick,level,tint,b!=0)

## Charge continue de 0 à 1. Le pic bref à 1 est synchronisé avec le verrou.
func charger(clock:float,level:float,locked_for:float=-1.) -> void:
    var k := clampf(level,0.,1.)
    if k<=.0001:
        arreter()
        return
    _begin(clock,k,0.,1 if locked_for>=0. and locked_for<.19 else 0)
    _halo(Vector3.ZERO,.33,k*.086)
    for i in 4:
        var a := i*PI*.25 + .105*sin(clock*1.6+i*1.2)
        _orbit(a,clock*(1.82+i*.14)+i*2.7,.44+.07*sin(clock*2.+i),k,i)
    for i in 44:
        var u := fposmod(_rand(i)+clock*(.6+.7*_rand(i+102)),1.)
        var d := _xy(5.171*i+.65*u)
        var dir := (d+Vector3.BACK*1.52*(_rand(3*i+8)-.5)).normalized()
        var p := dir*(.14+.073*(1.-u))
        var t := (_xy(5.171*i+.65*u+1.57)-dir*.88).normalized()
        var e := sin(PI*u)*k
        _flare(p,t,.0022+.005*_rand(i+5),.0035+.003*u,e*.82)
        _halo(p,.011,e*.13)
    for i in 4:
        var a := clock*1.8+i*PI*.5
        _star(_xy(a)*.125 + Vector3.BACK*.029,_xy(a+1.57),.48,k*(.36+.36*cos(2.*clock+i)))
    for i in 2:
        var tint := BRAISE
        tint.a = 1.
        var shift := (clock-1.055)*2.42+i*PI+.53
        for b in 57:
            var u := b/56.
            var a := u*PI+shift
            var p := Vector3(.139*cos(a),.103*sin(a),.166*sin(a))
            var h := Vector3(-.138*sin(a),.103*cos(a),.166*cos(a)).normalized()
            p = p.rotated(Vector3.BACK,-.83)
            h = h.rotated(Vector3.BACK,-.83)
            _knot(p,h,u,.014,k*.56*sin(u*PI),tint,b!=0)
    if locked_for>=0. and locked_for<.19:
        var peak := locked_for/.19
        var energy := (1.-peak)*k
        _ring(lerpf(.18,.123,sqrt(peak)),energy*.54,clock,false)
        _halo(Vector3.ZERO,.406,.19*energy)
        for i in 4:
            var a := i*PI*.5+PI*.25+peak*.16
            _star(_xy(a)*.13,_xy(a),.69,energy)
    _submit()

## Historique dans le repère du centre, du point le plus récent (0,0,0)
## au plus ancien. Les points doivent être répartis à intervalles réguliers.
func voler(clock:float,path:PackedVector3Array,level:=1.,turbulence:=1.) -> void:
    var n := path.size()-1
    if n<1 or level<.002:
        arreter()
        return
    _begin(clock,.38*level,0.,3+n)
    _halo(Vector3.ZERO,.29,.067*level)
    for j in 16:
        var phase := _rand(j)*TAU
        var tint := FEU if j%3==0 else (ROSE if j%3==1 else PECHE)
        if j==11: tint = FROID
        var veil := j<5
        tint.a = .2 if veil else 0.
        var radial := .12 if j==5 or j==6 else .018+.09*_rand(j+29)
        for i in n+1:
            var t := _tangent(path,i)
            var up := Vector3.BACK.cross(t)
            if up.length_squared()<.0001: up=Vector3.UP
            up = up.normalized()
            var outward := t.cross(up).normalized()
            var f := float(i)/n
            # Deux faisceaux hélicoïdaux enroulés autour de la vraie courbe.
            # Le cercle de départ épouse la périphérie du ballon.
            var group := j%3
            var b := group*TAU/3.+f*4.85+clock*2.52+.29*sin(9.*f+j)
            var twist := b+turbulence*.54*sin(6.7*f-clock*5.2+j*.64)+.11*j
            if j>11: twist=phase-f*5.3+clock*1.72
            var h := up*cos(twist)+outward*sin(twist)
            var shift := lerpf(.118,radial,smoothstep(.04,.44,f))*(1.-f*.91)
            var p := path[i]+h*shift
            if veil: p = path[i]+h*shift*.68
            var taper := (1.-f*f)*(.76+.31*cos(12.*f-b*2.3))*smoothstep(.0,.23 if j%2==1 else .135,f)
            var e := level*taper*(.68 if j>=9 else 1.11)
            var width := (.089 if veil else (.023 if j<=7 else .011))
            if j==11: e *= .35
            _knot(p,t,f+clock*.33,width*(1.-f*.87),e,tint,i!=0)
    for i in 40:
        var f := fposmod(_rand(i+7)+clock*(.79+.1*_rand(i)),1.)
        var x := f*n
        var b := mini(n-1,int(x))
        var t := _tangent(path,b)
        var u := Vector3.BACK.cross(t).normalized()
        var p := path[b].lerp(path[b+1],x-b)
        var side := 1. if i%2==0 else -1.
        p += u*side*(.04+_rand(i+9)*.094)+Vector3.BACK*.11*_rand(i+47)
        _flare(p,t,.003+.009*_rand(i+41),.004,level*sin(f*PI)*.8)
    _submit()

static func _tangent(path:PackedVector3Array,i:int) -> Vector3:
    var d := path[mini(i+1,path.size()-1)]-path[maxi(0,i-1)]
    return d.normalized() if d.length_squared()>.0000001 else Vector3.LEFT

func _ring(radius:float,k:float,spin:float,wide:bool,offset:float=0.) -> void:
    var tint := Color(.57,.31,.31) if wide else BRAISE
    tint.a = .91 if wide else .0
    for i in 97:
        var u := i/96.
        var a := TAU*u
        var weight := .58+.42*cos(a*8.+spin)
        var sag := .027*sin(3.*a+spin*2.)
        var p := _xy(a)*radius+Vector3.BACK*(offset+sag)
        _knot(p,_xy(a+PI*.5),u,.021 if wide else .011,k*weight,tint,i!=0)

## elapsed en secondes depuis la réception. Le plan de contact est XY
## dans le repère de ce nœud. Orientez son axe Z selon la normale d'impact.
func recevoir(elapsed:float) -> void:
    var f := clampf(elapsed/.43,0.,1.)
    if f >= 1.:
        arreter()
        return
    var k := 1.-smoothstep(.19,1.,f)
    var burst := 1.-smoothstep(.24,.57,f)
    var r := .13+.116*(1.-pow(1.-f,2.4))
    _begin(elapsed,k*.47,k,2)
    _halo(Vector3.ZERO,.36,.084*k)
    _ring(r,k*.43,f,false)
    _ring(r-.012,k*.38,f*1.3,true,-.018)
    _ring(r*.88,k*.32,f+1.57,false,-.072)
    _ring(r*.74,k*.27,f+1.,false,-.114)
    # Coupelle d'absorption, depuis la lèvre jusqu'au pôle arrière.
    for j in 12:
        var tint := BRAISE if j%2==0 else ROSE
        tint.a = 0.
        for i in 19:
            var u := i/18.
            var a := TAU*j/12.+u*.71
            var radial := _xy(a)
            var p := radial*r*cos(1.44*u)
            p.z = -.175*sin(1.48*u)+.027*sin(a*3.+f*2.)*(1.-u)
            var h := (-radial*sin(u*1.44)+Vector3.FORWARD*cos(u*1.48)).normalized()
            var e := (.27+.21*sin(TAU*u+float(j)))*(1.-u*u)*k
            _knot(p,h,u,.009,e,tint,i>0)
    for j in 8:
        var a := PI*.25*j
        var d := _xy(a)
        if j%2==0:
            _star(d*r,d,.71,k*.63)
        else:
            _star(d*.12+Vector3.BACK*.037,d,1.37,k)
            for s in [-1,1]:
                var tint := PECHE
                tint.a = .0

                for i in 9:
                    var q := i/8.
                    var ri := .118+(.03+.012*cos(j*2.4+11.*q))*sin(q*PI)
                    var p := _xy(a+s*q*.57)*(ri+.013*_rand(37*i+j+s+int(elapsed*38.)))

                    p.z = .027*sin(a*3.+f*2.)-.033*sin(q*PI)
                    var dir := _xy(a+PI*.5*s)
                    _knot(p,dir,q,.012,burst*(1.35-q*1.25),tint,i>0)

    for i in 116:
        var dir := (_xy(_rand(i)*TAU)+Vector3.BACK*2.*(_rand(i+103)-.5)).normalized()
        var p := dir*(.11+(.045+.17*_rand(i+8))*(1.-pow(1.-f,3.)))
        var size := .001+.035*pow(_rand(i+32),5.2)
        _flare(p,dir,size,.004,k*_rand(i+49)*1.31)
    _submit()

func arreter() -> void:
    _sphere.hide()
    _mesh.clear_surfaces()
