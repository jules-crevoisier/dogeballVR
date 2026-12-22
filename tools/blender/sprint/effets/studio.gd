extends Node3D
const Effet = preload("res://forces.gd")
const FOND = preload("res://studio.gdshader")

var balls := []
var effects := []
var args := OS.get_cmdline_user_args()
var out := ""
var mode := "trio"
var clock := 0.
var frame := 0
var mat := ShaderMaterial.new()
var sample_time := -1.
var paused := false
var mouse_mode := false
var charging := false
var origin_y := 0.
var manual_arc := .17
var manual_side := 1.
var held_at := 0.
var released_at := -5.
var travel_time := .42
var locked := false
var caught := true
var last_film_time := -1.
var sound = null
var diagnostic := false
var timings := PackedFloat32Array()
var last_usec := 0
var checks := 0
var test_inputs := [0.2,1.3,2.1,2.28,3.35,4.52,5.22,5.45]
const CHARGE_TIME := .82
const DUREE := 5.2

var camera := Camera3D.new()
var stage := MeshInstance3D.new()
var sol := MeshInstance3D.new()
var origin := Vector3.ZERO
var orbit_index := -1
var azimuth := 0.
var elevation := .12
var zoom := 1.
var turning := false

func _align(id:int,nose:Vector3,amount:float,roll:=0.) -> void:
    if choice!=1: return
    var seed:Basis=models[id][1].seed
    var target := Basis.looking_at(nose.normalized(),Vector3.UP,true)
    var direction := seed.slerp(target,amount)*Basis(Vector3.BACK,roll)
    var size:Vector3=balls[id].scale
    balls[id].basis=(direction*seed.inverse()).scaled(size)
    effects[id].nose=direction.z

func _set_orbit(index:int) -> void:
    if orbit_index==index: return
    orbit_index=index
    if sound: sound.stop()
    if index<0:
        stage.show()
        sol.hide()
        camera.projection=Camera3D.PROJECTION_ORTHOGONAL
        camera.transform=Transform3D(Basis.IDENTITY, Vector3(0.,0.,1.66))
        for i in 3:
            balls[i].get_parent().show()
            effects[i].scale=Vector3.ONE
            balls[i].scale=Vector3.ONE
        _reset()
        return
    charging=false
    stage.hide()
    sol.show()
    camera.projection=Camera3D.PROJECTION_PERSPECTIVE
    camera.fov=32.
    # Les trois poses sont construites une fois. Le film ne change ensuite
    # que la transformation de la caméra, pas les effets ni les lumières.
    _tableau(0.)
    for i in 3:
        var anchor:Node3D = balls[i].get_parent()
        anchor.visible = index==i
        anchor.position=Vector3.ZERO
        balls[i].show()
        balls[i].scale=Vector3.ONE
        balls[i].rotation=Vector3.ZERO
        effects[i].scale=Vector3.ONE
    origin = Vector3.ZERO
    if index==1:
        var path := PackedVector3Array()
        for i in 64:
            var u := i/63.
            path.append(Vector3.ZERO.bezier_interpolate(Vector3(-.171,.158,-.17),Vector3(-.643,.233,-.23),Vector3(-.434,-.069,.148),u))
        effects[1].voler(.72,path)
        balls[1].rotation.z=-.264
        _align(1,-path[1],1.)
        origin=Vector3(-.185,.018,-.015)
    sol.position=origin-Vector3.UP*.267
    _turn()

func _turn() -> void:
    var radius := (1.33 if orbit_index==1 else 1.07)*zoom
    var delta := Vector3(sin(azimuth)*cos(elevation),sin(elevation),cos(azimuth)*cos(elevation))
    camera.position=origin+radius*delta
    camera.look_at(origin,Vector3.UP)

func _orbit_movie(t:float) -> void:
    var length := 3.75
    var u := fposmod(t/length,1.)
    _set_orbit(int(t/length)%3)
    azimuth=deg_to_rad(-12.+198.*u)
    elevation=deg_to_rad(13.+15.*sin(TAU*u))
    _turn()

const SERIE := ["Core","Kinetic","Plasma"]
const HUE := [Vector3(.145,.055,.038),Vector3(.021,.068,.186),Vector3(.008,.144,.139)]
var choice := 0
var models := []
var ground := ShaderMaterial.new()
var key_lights := []

func _choose(index:int) -> void:
    choice=index
    mat.set_shader_parameter("series",index)
    ground.set_shader_parameter("tint",HUE[index])
    if not key_lights.is_empty():
        key_lights[2].light_color=[Color("#ffb9b6"),Color("#7fa8ff"),Color("#8afff4")][choice]
        key_lights[3].light_color=[Color("#ff7367"),Color("#8ebeef"),Color("#48efd9")][choice]
    for i in 3:
        for j in 3: models[i][j].visible=j==index
        effects[i].choisir(index)
    if sound: sound.family=index
    DisplayServer.window_set_title(SERIE[index].to_upper()+"     •     4  5  6   balle     •     1  2  3   figer     •     Clic gauche   lancer     •     Clic droit   tourner     •     M   détail     •     Tab   trio")

func _select(index:int) -> void:
    var previous := orbit_index
    mode="film"
    _set_orbit(-1)
    _reset()
    _choose(index)
    if previous>=0: _set_orbit(previous)
    else: _film(0.)

func _three(t:float) -> void:
    for i in 3:
        var anchor:Node3D=balls[i].get_parent()
        anchor.show()
        anchor.position=Vector3((i-1)*.471,.012,0.)
        balls[i].show()
        balls[i].scale=Vector3.ONE
        balls[i].rotation=Vector3(0.,.11*sin(t*.71),0.)
        effects[i].scale=Vector3.ONE
        for j in 3: models[i][j].visible=i==j
        models[i][i].drive(t,.91+.09*sin(t*4.),0.)
        effects[i].choisir(i)
        effects[i].charger(1.055+t*.74,.96+.04*cos(t*3.))
    mat.set_shader_parameter("series",3)
    mat.set_shader_parameter("film",0.)
    key_lights[2].light_color=Color("#d4e5ff")
    key_lights[3].light_color=Color("#aac5f0")

func _gallery() -> void:
    _set_orbit(-1)
    _reset()
    mode="trio"
    _three(0.)
    DisplayServer.window_set_title("TRIO     •     Clique sur le ballon à essayer     •     4   Core     5   Kinetic     6   Plasma     •     Échap   quitter")

func _macro(t:float) -> void:
    _set_orbit(0)
    var u := clampf(t/3.,0.,1.)
    var k := smoothstep(.08,.61,u)*(1.-smoothstep(.72,.991,u))
    var impact := sin(PI*smoothstep(.72,.87,u))
    var phase := t*.33+maxf(.0,t-.45)*maxf(.0,t-.45)*.55-.42*maxf(0.,t-1.91)*maxf(0.,t-1.91)
    azimuth=deg_to_rad(19.+51.*u if choice==1 else -30.+71.*u)
    elevation=deg_to_rad(8.+11.*sin(u*PI))
    zoom=.61+.154*k
    models[0][choice].drive(phase,k,impact)
    effects[0].charger(phase*.69,k*.77)
    _turn()

func _load_model(path:String,id:int) -> Node3D:
    var embedded := "res://"+str(SERIE[id])+".glb"
    if ResourceLoader.exists(embedded): return load(embedded).instantiate()
    var gltf := GLTFDocument.new()
    var state := GLTFState.new()
    var file := path.get_base_dir().path_join(str(SERIE[id])+".glb") if id!=0 else path
    var err := gltf.append_from_file(file,state)
    if err!=OK:
        push_error("GLB "+error_string(err)+" — "+file)
        return null
    return gltf.generate_scene(state)

func _ready() -> void:
    for s in args:
        if s=="--essai": mode="film"
        if s.begins_with("--serie="): choice=clampi(s.trim_prefix("--serie=").to_int(),0,2)
        if s.begins_with("--sortie="): out = s.trim_prefix("--sortie=")
        if s.begins_with("--instant="): sample_time = s.trim_prefix("--instant=").to_float()
        if s.begins_with("--mode="): mode = s.trim_prefix("--mode=")
    var path := OS.get_system_dir(OS.SYSTEM_DIR_DOCUMENTS).path_join("Dogeball-Studio/Balle/Core.glb")
    for s in args:
        if s.begins_with("--balle="): path = s.trim_prefix("--balle=")
    var masters := []
    for i in 3:
        var model := _load_model(path,i)
        if not model:
            get_tree().quit(1)
            return
        masters.append(model)
    diagnostic = "--essai" in args
    get_tree().auto_accept_quit=false
    if not "--muet" in args and mode!="planche" and out.is_empty() and not OS.has_feature("movie"):
        sound = preload("res://piste.gd").new()
        add_child(sound)
        if diagnostic:
            print("Banque ",sound.cues.size())

    for i in 3:
        var anchor := Node3D.new()
        add_child(anchor)
        var holder := Node3D.new()
        anchor.add_child(holder)
        balls.append(holder)
        var row := []
        for j in 3:
            var rig := preload("res://moteur.gd").new()
            holder.add_child(rig)
            rig.bind(masters[j] if i==2 else masters[j].duplicate(),j)
            row.append(rig)
        models.append(row)
        if diagnostic and i==0:
            print("Pivots Kinetic ",row[1].pivots.keys())
            print("Pivots Plasma ",row[2].pivots.keys())
        var fx := Effet.new()
        anchor.add_child(fx)
        effects.append(fx)
    camera.projection = Camera3D.PROJECTION_ORTHOGONAL
    camera.size = .807
    camera.position = Vector3(0,0.,1.66)
    camera.near = .01
    add_child(camera)
    var env := Environment.new()
    env.background_mode = Environment.BG_COLOR
    env.background_color=Color(.169,.192,.227)
    env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
    env.ambient_light_color = Color(.75,.78,.85)
    env.ambient_light_energy = .39
    env.tonemap_mode = Environment.TONE_MAPPER_ACES
    env.tonemap_white = 5.
    camera.environment = env
    var plane := QuadMesh.new()
    plane.size = Vector2(.807*16./9.,.807)
    stage.mesh = plane
    stage.position.z = -.63
    add_child(stage)
    mat.shader = FOND
    stage.material_override = mat
    var floor_mesh := PlaneMesh.new()
    floor_mesh.size = Vector2(6.,6.)
    sol.mesh = floor_mesh
    ground.shader=preload("res://sol.gdshader")
    sol.material_override=ground
    add_child(sol)
    sol.hide()
    _light(Vector3(-.51,1.02,.58), Color("#fffafa"),.9)
    _light(Vector3(.5,.2,.3),Color("#cddfff"),.29)
    _light(Vector3(-.3,.51,-.66),Color("#ffb9b6"),1.58)
    _light(Vector3(.36,-.5,-.35),Color("#ff7367"),1.)
    _choose(choice)
    if mode=="trio":
        _gallery()
    elif mode=="macro":
        _macro(0.)
    elif mode=="orbite":
        _orbit_movie(0.)
    elif mode=="planche":
        _tableau(.0)
    else:
        _film(0.)

func _light(p:Vector3,c:Color,e:float) -> void:
    var sun := DirectionalLight3D.new()
    sun.light_color = c
    sun.light_energy = e
    sun.light_specular = .45
    add_child(sun)
    key_lights.append(sun)
    sun.position = p
    sun.look_at(Vector3.ZERO)

func _tableau(t:float) -> void:
    for i in 3: balls[i].rotation=Vector3.ZERO
    balls[0].get_parent().position = Vector3(-.481,.006,0)
    balls[1].get_parent().position = Vector3(.10,-.047,0)
    balls[2].get_parent().position = Vector3(.48,.006,0)
    balls[1].rotation.z = -.264
    balls[1].scale = Vector3.ONE*.816
    balls[2].scale = Vector3.ONE*.81
    effects[1].scale = Vector3.ONE*.816
    effects[2].scale = Vector3.ONE*.81
    for i in 3: models[i][choice].drive(.53+t,.41 if i==2 else 1.,.89 if i==2 else 0.,1. if i==1 else 0.)
    effects[0].charger(1.055+t,1.)
    var path := PackedVector3Array()
    for i in 64:
        var a := i/63.
        var p := Vector3.ZERO.bezier_interpolate(Vector3(-.13,.213,0),Vector3(-.554,.256,-.03),Vector3(-.246,-.088,0),a)
        path.append(p)
    _align(1,-path[1],1.)
    effects[1].voler(.72+t,path)
    effects[2].recevoir(.093)

# La trajectoire n'est calculée ici que pour la démonstration isolée.
# Dans le jeu, "voler" lit l'historique déjà produit par la physique.
func _trajectoire(u:float,side:float) -> Vector3:
    var start := Vector3(-.461*side,-.036,0.)
    var end := Vector3(.461*side,-.036,.0)
    var arc := manual_arc if mouse_mode else (.247 if side>0. else .183)
    return start.bezier_interpolate(Vector3(-.322*side,arc,-.18),Vector3(.279*side,arc*.81,-.29),end,u)

func _film(seconds:float) -> void:
    var t := fposmod(seconds,DUREE)
    var side := 1. if t<2.66 else -1.
    var shot := 1.4 if side>0. else 3.82
    var duration := .87 if side>0. else .42
    if choice==1: duration=.95 if side>0. else .61
    if choice==2: duration=.587 if side>0. else .314
    var start := .2 if side>0. else 2.85
    var power_level := 1.
    var lock_at := shot-.238
    if mouse_mode:
        side = manual_side
        t = seconds
        start = held_at
        shot = (t+1.) if charging else released_at
        duration = travel_time
        lock_at = held_at+CHARGE_TIME
        power_level = smoothstep(0.,CHARGE_TIME,minf(t,shot)-held_at)
        if charging and not locked and t>=lock_at:
            locked = true
            _cue("verrou")
        if not charging and not caught and t>=shot+duration:
            caught = true
            _cue("prise")
    elif sound!=null and not paused:
        if t<last_film_time: last_film_time = -1.
        if last_film_time<start and start<=t: _cue("charge",.985/(lock_at-start))
        if last_film_time<lock_at and lock_at<=t: _cue("verrou")
        if last_film_time<shot and shot<=t:
            _cue("depart")
            _cue("vol",.87/duration)
        if last_film_time<shot+duration and shot+duration<=t: _cue("prise")
        last_film_time = t
    var age := t-shot
    var lock := t-lock_at
    var elapsed := age-duration
    var u := clampf(age/duration,0.,1.)
    var pos := _trajectoire(u,side)
    var power := .0
    var sample_clock := t*.67
    if choice>0:
        var power_rise := smoothstep(start,lock_at,t)
        var decay := 1.-smoothstep(.0,.44,elapsed)
        var strength := (power_rise if age<0. else power_level)*decay
        var braking := smoothstep(.0,.53,elapsed)
        var phase := t*.19+maxf(.0,minf(t,shot)-start)*.92+u*(1.71 if choice==1 else 2.45)+.255*braking
        var transit := smoothstep(-.046,.048,age)*(1.-smoothstep(.0,.13,elapsed))
        models[0][choice].drive(phase,strength,decay if elapsed>0. else .0,transit)
    var main = effects[0]
    var fade = effects[1]
    balls[1].hide()
    balls[2].get_parent().hide()
    if age<0.:
        var k := smoothstep(start,lock_at,t)
        power = k+.51*(1.-smoothstep(.0,.18,absf(lock)))
        pos.y += .017*sin(PI*k)-.026*sin(PI*smoothstep(-.226,0.,age))
        pos.x -= side*.038*sin(PI*smoothstep(-.226,0.,age))
        if mouse_mode: pos.y += (manual_arc-.17)*.14
        main.charger(sample_clock,k,lock)
        fade.arreter()
    elif elapsed<0.:
        power = 1.
        if age<.12:
            fade.charger(sample_clock,power_level*(1.-smoothstep(.0,.12,age)))
        else:
            fade.arreter()
        var path := PackedVector3Array()
        for i in 43:
            var a := u-minf(.532,u)*(i/42.)
            path.append(_trajectoire(a,side)-pos)
        main.voler(sample_clock,path,smoothstep(.0,.075,u)*(.42+.58*power_level),.48)
    else:
        power = 1.85*(1.-smoothstep(.0,.43,elapsed))
        var absorb := .049*sin(elapsed*29.)*exp(-elapsed*13.)
        pos += Vector3(side,-.82,-.21)*absorb
        main.recevoir(elapsed)
        if elapsed<.15:
            var k := 1.-smoothstep(.0,.15,elapsed)
            var path := PackedVector3Array()
            for i in 43:
                var a := 1.-.532*(.22+.78*k)*(i/42.)
                path.append(_trajectoire(a,side)-pos)
            fade.voler(sample_clock,path,k*(.42+.58*power_level),.48)
        else:
            fade.arreter()
    balls[0].get_parent().position = pos
    balls[1].get_parent().position = pos
    var spin := u*TAU*(2. if choice==2 else 1.)
    if elapsed>0.: spin += sin(33.*elapsed)*.33*exp(-13.*elapsed)
    if age<0.: spin -= .21*sin(PI*smoothstep(-.24,0.,age))
    balls[0].rotation = Vector3(sin(spin)*.17,side*spin,-side*spin+.084*sin(spin))
    if choice==1:
        var forward := _trajectoire(minf(1.,u+.01),side)-_trajectoire(maxf(0.,u-.01),side)
        var lean := smoothstep(-.17,.0,age)*(1.-smoothstep(.02,.47,elapsed))
        _align(0,forward,lean,side*spin)
        effects[1].nose=effects[0].nose
    mat.set_shader_parameter("film",1.)
    mat.set_shader_parameter("focus",pos.x/.807)
    mat.set_shader_parameter("light",power)

func _cue(key:String,rate:=1.) -> void:
    if sound: sound.play(key,rate)
    if diagnostic:
        print("Effet ",key,"  ",snappedf(clock,.001),"  ",manual_side,"  ",manual_arc)
        if key=="prise" and mouse_mode: checks+=1

func _unhandled_input(event:InputEvent) -> void:
    if mode=="planche": return
    if mode=="trio" and event is InputEventMouseButton and event.pressed:
        var idx := clampi(int(event.position.x/get_viewport().get_visible_rect().size.x*3.),0,2)
        _select(idx)
        if event.button_index==MOUSE_BUTTON_LEFT: return
    if event is InputEventMouseButton and event.button_index==MOUSE_BUTTON_RIGHT:
        turning=event.pressed
        if turning and orbit_index<0: _set_orbit(0)
        return
    if orbit_index>=0:
        if event is InputEventMouseMotion and turning:
            azimuth-=event.relative.x*.0065
            elevation=clampf(elevation+event.relative.y*.005,-.195,1.31)
        if event is InputEventMouseButton and event.pressed:
            if event.button_index==MOUSE_BUTTON_WHEEL_UP: zoom=maxf(.63,zoom-.07)
            if event.button_index==MOUSE_BUTTON_WHEEL_DOWN: zoom=minf(1.63,zoom+.07)
        _turn()
        return
    if event is InputEventMouseMotion and charging:
        manual_arc = clampf(.17+(origin_y-event.position.y)*.0012,-.146,.279)
    elif event is InputEventMouseButton and event.button_index==MOUSE_BUTTON_LEFT:
        if event.pressed and not charging and caught:
            if not mouse_mode:
                manual_side = 1. if balls[0].get_parent().position.x<0. else -1.
                if sound: sound.stop()
            else:
                manual_side *= -1.
            origin_y = event.position.y
            manual_arc = .17
            mouse_mode=true
            paused=false
            charging=true
            held_at=clock
            locked=false
            _cue("charge",.985/CHARGE_TIME)
        elif not event.pressed and charging:
            released_at=clock
            charging=false
            caught=false
            travel_time=lerpf(.72,.395,smoothstep(0.,CHARGE_TIME,clock-held_at))*[1.,1.24,.75][choice]
            _cue("depart")
            _cue("vol",.87/travel_time)

func _reset() -> void:
    mouse_mode=false
    charging=false
    caught=true
    clock=0.
    paused=false
    last_film_time=-1.
    if sound: sound.stop()

var done := false

func _quit(code:=0) -> void:
    if done: return
    done=true
    if sound:
        sound.stop()
        await get_tree().create_timer(.095).timeout
    get_tree().quit(code)

func _notification(what:int) -> void:
    if what==NOTIFICATION_WM_CLOSE_REQUEST: _quit()
    if what==NOTIFICATION_APPLICATION_FOCUS_OUT and charging and not diagnostic: _reset()

func _unhandled_key_input(event:InputEvent) -> void:
    if event.is_pressed() and not event.is_echo():
        if event.keycode==KEY_ESCAPE: _quit()
        if event.keycode==KEY_M:
            _set_orbit(-1)
            _reset()
            _choose(choice)
            mode="macro"
            _macro(0.)
            return
        if event.keycode==KEY_TAB:
            _gallery()
            return
        var id := [KEY_Q,KEY_W,KEY_E].find(event.keycode)
        if id<0: id=[KEY_4,KEY_5,KEY_6].find(event.keycode)
        if id<0: id=[KEY_4,KEY_5,KEY_6].find(event.physical_keycode)
        if id<0: id=[KEY_KP_4,KEY_KP_5,KEY_KP_6].find(event.keycode)
        if id>=0:
            _select(id)
            return
        if event.keycode==KEY_R:
            _set_orbit(-1)
            _select(choice)
        var digit := [KEY_1,KEY_2,KEY_3].find(event.keycode)
        if digit<0: digit=[KEY_1,KEY_2,KEY_3].find(event.physical_keycode)
        if digit<0: digit=[KEY_KP_1,KEY_KP_2,KEY_KP_3].find(event.keycode)
        if digit>=0:
            if mode=="trio": _select(choice)
            if mode=="macro": mode="film"
            _set_orbit(digit)
            return
        if orbit_index>=0: return
        if event.keycode==KEY_SPACE and not charging:
            paused=not paused
            if paused and sound: sound.stop()
        if event.keycode in [KEY_LEFT,KEY_RIGHT] and not mouse_mode:
            paused=true
            if sound: sound.stop()
            clock+=.01666667 if event.keycode==KEY_RIGHT else -.01666667
            last_film_time = fposmod(clock,DUREE)

# Répète quatre gestes sous le moteur réel, incluant la prise rapide
# et les deux directions extrêmes, et mesure les intervalles réels.
func _check() -> void:
    var now := Time.get_ticks_usec()
    if last_usec>0 and clock>.4:
        timings.append((now-last_usec)/1000.)
    last_usec=now
    if not test_inputs.is_empty() and clock>=test_inputs[0]:
        var event := InputEventMouseButton.new()
        event.button_index=MOUSE_BUTTON_LEFT
        event.position=Vector2(512.,533.)
        event.pressed=test_inputs.size()%2==0
        test_inputs.pop_front()
        get_viewport().push_input(event,true)
        if event.pressed:
            var drag := InputEventMouseMotion.new()
            drag.position = Vector2(500.,920. if checks%2 else 230.)
            get_viewport().push_input(drag,true)
    if clock>=6.75:
        timings.sort()
        var count := timings.size()
        var total := .0
        for dt in timings: total+=dt
        print("TEST   receptions ",checks,"/4  images ",count,
          "  fps ",snappedf(1000.*count/total,.1),"  p50 ",snappedf(timings[count/2],.01),
          " ms  p95 ",snappedf(timings[int(count*.95)],.01)," ms  p99 ",
          snappedf(timings[int(count*.99)],.01)," ms")
        var valid := 0
        for index in 3:
            var button := InputEventKey.new()
            button.keycode=KEY_1+index
            button.pressed=true
            get_viewport().push_input(button,true)
            var press := InputEventMouseButton.new()
            press.button_index=MOUSE_BUTTON_RIGHT
            press.pressed=true
            get_viewport().push_input(press,true)
            var drag := InputEventMouseMotion.new()
            drag.relative=Vector2(152.,42.)
            var old := camera.global_position
            get_viewport().push_input(drag,true)
            if orbit_index==index and camera.global_position.distance_to(old)>.7:
                valid+=1
        print("TEST   Orbites ",valid,"/3")
        var variants := 0
        for index in 3:
            var button := InputEventKey.new()
            button.keycode=KEY_4+index
            button.pressed=true
            get_viewport().push_input(button,true)
            if choice==index and orbit_index==2 and effects[2].family==index and models[2][index].is_visible_in_tree():
                variants+=1
        var mekanism := 0
        for idx in [1,2]:
            var driver = models[0][idx]
            var part := "Iris_01" if idx==1 else "RotorSecondaire"
            if driver.pivots.has(part):
                driver.drive(0.,0.,0.)
                var a:Basis = driver.pivots[part].basis
                driver.drive(.63,1.,.51)
                if not driver.pivots[part].basis.is_equal_approx(a): mekanism+=1
        print("TEST   GLB ",variants,"/3   Pivots ",mekanism,"/2")
        _quit(0 if checks==4 and valid==3 and variants==3 and mekanism==2 else 1)

func _process(delta:float) -> void:
    if done: return
    if diagnostic: _check()
    if mode=="trio":
        if not paused: _three(sample_time if sample_time>=0. else clock)
    elif mode=="macro":
        _macro(sample_time if sample_time>=0. else clock)
        if clock>=3. and not OS.has_feature("movie") and out.is_empty(): mode="film"
    elif mode=="orbite":
        _orbit_movie(sample_time if sample_time>=0. else clock)
    elif orbit_index>=0:
        return
    elif mode!="planche":
        _film(sample_time if sample_time>=0. else clock)
    elif out.is_empty() and not paused:
        _tableau(clock)
    if not paused:
        clock += delta
    frame += 1
    if frame==5 and not out.is_empty():
        await RenderingServer.frame_post_draw
        var image := get_viewport().get_texture().get_image()
        print("PNG ",out," ",image.get_size()," ",error_string(image.save_png(out)))
        get_tree().quit()
