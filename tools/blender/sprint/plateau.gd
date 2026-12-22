extends "res://validation.gd"
# Banc combiné. Les mêmes entrées synthétiques pilotent le suivi, les
# pivots internes et les effets spatiaux au centre des deux paumes.
const Motor = preload("res://moteur.gd")
const Fields = preload("res://forces.gd")
const FPS := 48
const STEPS := 156
var rotors := []
var field := Fields.new()
var bounce := OmniLight3D.new()
var beams := [Color("#ff4e24"),Color("#2582ff"),Color("#19f4e3")]
var family := -1

func _ready() -> void:
    for s in run:
        if s.begins_with("--studio="): studio = s.trim_prefix("--studio=")
    out = studio.path_join("Suivi")
    var avatar := _model("Robot/Intercepteur.glb")
    var data = JSON.parse_string(FileAccess.get_file_as_string(studio.path_join("Robot/Paumes.json")))
    var skels := avatar.find_children("*","Skeleton3D",true,false)
    if skels.size()!=1 or not rig.setup(skels[0],data):
        get_tree().quit(2)
        return
    _stage()
    for c in get_children():
        if c is MeshInstance3D and c.mesh is PlaneMesh: c.hide()
        if c is DirectionalLight3D: c.light_energy*=.67
    cam.environment.background_color=Color("#151d28")
    cam.environment.ambient_light_energy=.39
    ball=Node3D.new()
    add_child(ball)
    add_child(field)
    for file in ["Core","Kinetic","Plasma"]:
        var node := _model("Balle/"+file+".glb")
        remove_child(node)
        var mech := Motor.new()
        ball.add_child(mech)
        mech.bind(node,rotors.size())
        mech.visible=false
        rotors.append(mech)
    bounce.omni_range=.64
    bounce.omni_attenuation=1.25
    bounce.light_size=.105
    bounce.light_specular=.13
    add_child(bounce)
    _take(0)
    if run.has("--captures"):
        for i in 3:
            _take(i*STEPS+109)
            await RenderingServer.frame_post_draw
            await RenderingServer.frame_post_draw
            var im := get_viewport().get_texture().get_image()
            im.save_png(out.path_join("En-main-%d.png"%(i+1)))
        get_tree().quit()

func _take(idx:int) -> void:
    var j := floori(idx/float(STEPS))
    if family != j:
        family=j
        for k in 3: rotors[k].visible=k==j
        field.choisir(j)
        bounce.light_color=beams[j]
    var t := (idx%STEPS)/float(STEPS-1)
    var phase := smoothstep(.005,.49,t)
    var sample := _inputs("Prise",phase)
    _apply(sample)
    var k := smoothstep(.32,.753,t)
    var onset := t-.753
    var burst := exp(-18.*absf(onset))
    var seconds := t*STEPS/FPS
    rotors[j].drive(seconds*(.16+.42*k),k,burst,smoothstep(.745,.91,t))
    ball.rotation=Vector3(0.,-.76+.13*t,.04) if j==1 else Vector3(.085,.15-.1*t,.07)
    if j==1: field.nose=ball.basis*rotors[j].seed.z
    field.position=ball.position
    field.charger(seconds,k*.86,onset*STEPS/FPS)
    bounce.position=ball.position+Vector3(0,.02,0)
    bounce.light_energy=(.009+.093*k+.038*burst)
    var closeness := smoothstep(.03,.94,t)
    cam.size=lerpf(1.18,.54,closeness)
    var centre:Vector3=sample.ball.lerp(Vector3(0.,1.45,.24),.91-.87*closeness)
    var az := lerpf(-.61,.48,closeness)
    cam.position=centre+3.*Vector3(sin(az),.17+.27*closeness,cos(az))
    cam.look_at(centre)

func _process(_delta:float) -> void:
    if run.has("--captures"): return
    if frame>=3*STEPS:
        get_tree().quit()
        return
    _take(frame)
    frame+=1

func _unhandled_input(_e:InputEvent) -> void:
    pass

func _unhandled_key_input(_e:InputEvent) -> void:
    pass
