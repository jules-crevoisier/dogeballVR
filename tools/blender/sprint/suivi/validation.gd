extends Node3D
const Rig = preload("res://suivi.gd")
const TURN := Basis(Vector3.UP, PI)
const UP := Vector3.UP
const RIGHT := Vector3.RIGHT
var run := OS.get_cmdline_user_args()
var studio := OS.get_system_dir(OS.SYSTEM_DIR_DOCUMENTS).path_join("Dogeball-Studio")
var out := ""
var rig := Rig.new()
var ball: Node3D
var cam: Camera3D
var floor_mat := ShaderMaterial.new()
var results := {}
var invalid := false
var frame := 0
var model_file := "Intercepteur.glb"
var pose_file := "Paumes.json"
var shot := 0
var phase_cursor := 1.
var azimuth := .405
var incline := .132
var view_scale := 2.12
const TESTS := ["Reception","Flexion","Armer","Extension","Lateral","Regard","Prise"]

func _model(path: String) -> Node3D:
    var doc := GLTFDocument.new()
    var state := GLTFState.new()
    var status := doc.append_from_file(studio.path_join(path),state)
    if status != OK:
        push_error(error_string(status) + " / " + studio.path_join(path))
        return null
    var child := doc.generate_scene(state)
    add_child(child)
    return child

func _ready() -> void:
    for s in run:
        if s.begins_with("--model="): model_file = s.trim_prefix("--model=").get_file()
        if s.begins_with("--poses="): pose_file = s.trim_prefix("--poses=").get_file()
        if s.begins_with("--studio="): studio = s.trim_prefix("--studio=")
    out = studio.path_join("Suivi")
    DirAccess.make_dir_recursive_absolute(out)
    var avatar := _model("Robot/" + model_file)
    ball = _model("Balle/Core.glb")
    var data = JSON.parse_string(FileAccess.get_file_as_string(studio.path_join("Robot/" + pose_file)))
    if not avatar or not ball or not data:
        get_tree().quit(2)
        return
    var skels := avatar.find_children("*","Skeleton3D",true,false)
    if skels.size()!=1 or not rig.setup(skels[0],data):
        get_tree().quit(2)
        return
    print("[Rig] ",rig.bones.size(), " os / hauteur des yeux ", rig.neutral_eyes.y, " m")
    if DisplayServer.get_name() != "headless": _stage()
    for test in TESTS:
        _test(test)
    var f := FileAccess.open(out.path_join("Controle.json"),FileAccess.WRITE)
    f.store_string(JSON.stringify(results,"  "))
    f.close()
    if DisplayServer.get_name() == "headless":
        for visual in find_children("*","MeshInstance3D",true,false):
            visual.mesh = null
        get_tree().quit(1 if invalid else 0)
        return
    if run.has("--film"):
        _movie(0)
    elif run.has("--captures"):
        await _photo("Reception", Vector3(.66, .21,1), Vector3(0, .94, .09), 2.03)
        await _photo("Flexion", Vector3(-1, .16,.64), Vector3(0, .735, .14), 1.59)
        await _photo("Armer", Vector3(-.26, .12,1), Vector3(0, .99, .057), 2.11)
        await _photo("Extension", Vector3(1,.08,.54), Vector3(0,.94,.18),2.03)
        await _photo("Lateral", Vector3(.23,.08,1), Vector3(0,.94,.12),2.03)
        await _photo("Reception", Vector3(1,.42,.46), Vector3(0,1.395,.28), .94, "Contact")
        await _photo("Regard",Vector3(.28,.11,1.),Vector3(0,1.365,.162),1.008)
        get_tree().quit(1 if invalid else 0)
    else:
        _choose(0)

func _test(name: String) -> void:
    var previous := {}
    var stats := {"samples":0,"max_joint_step_deg":0., "max_eye_deg":0., "max_digit_deg":0.,"max_palm_mm":0.0, "max_palm_deg":0., "max_eye_mm":0., "max_contact_mm":0.,
                  "max_wrist_deg":0., "max_length_mm":0., "max_feet_mm":0., "max_elbow_deg":0.,
                  "max_knee_deg":0., "clipped_limbs":0}
    for i in range(41):
        var sample := _inputs(name,i/40.)
        _apply(sample)
        for joint in rig.bones:
            var q := rig.global_pose(joint).basis.orthonormalized().get_rotation_quaternion()
            if previous.has(joint):
                var change := rad_to_deg(q.angle_to(previous[joint]))
                if change > stats.max_joint_step_deg:
                    stats.max_joint_step_deg = change
                    stats.max_joint_step_name = joint
            previous[joint] = q
        stats.samples += 1
        stats.clipped_limbs += rig.clipped
        stats.max_eye_mm = maxf(stats.max_eye_mm,rig.eyes().origin.distance_to(sample.head.origin)*1000.)
        for axis in 3:
            var delta := rig.eyes().basis[axis].angle_to(sample.head.basis[axis])
            stats.max_eye_deg = maxf(stats.max_eye_deg,rad_to_deg(delta))
        for k in 2:
            var side: String = Rig.SIDES[k]
            var actual := rig.tracked_hand(side)
            var wanted: Transform3D = sample.hands[k]
            stats.max_palm_mm = maxf(stats.max_palm_mm, actual.origin.distance_to(wanted.origin)*1000.)
            for axis in 3:
                var error := actual.basis[axis].angle_to(wanted.basis[axis])
                stats.max_palm_deg = maxf(stats.max_palm_deg,rad_to_deg(error))
            if sample.hold[k] == 1. or sample.hold[k] == 0.:
                var table: Dictionary = rig.poses.tenue if sample.hold[k] == 1. else rig.poses.repos
                for finger in table:
                    if finger.ends_with(side):
                        var rotation := rig.skeleton.get_bone_pose_rotation(rig.bones[finger])
                        var diff: Quaternion = rotation * table[finger].inverse()
                        stats.max_digit_deg = maxf(stats.max_digit_deg,2.*rad_to_deg(asin(clampf(Vector3(diff.x,diff.y,diff.z).length(),0.,1.))))
            if sample.hold[k] == 1.:
                stats.max_contact_mm = maxf(stats.max_contact_mm,rig.ball_contact(side).distance_to(sample.ball)*1000.)
            for pair in [["upperarm","lowerarm","hand"],["thigh","calf","foot"]]:
                var a: String = pair[0]+side
                var b: String = pair[1]+side
                var c: String = pair[2]+side
                var ab: Vector3 = rig.global_pose(b).origin - rig.global_pose(a).origin
                var bc: Vector3 = rig.global_pose(c).origin - rig.global_pose(b).origin
                var first := absf(ab.length()-rig.rest[b].origin.distance_to(rig.rest[a].origin))
                var second := absf(bc.length()-rig.rest[c].origin.distance_to(rig.rest[b].origin))
                stats.max_length_mm = maxf(stats.max_length_mm,1000.*maxf(first,second))
                if pair[0]=="thigh":
                    stats.max_knee_deg = maxf(stats.max_knee_deg,rad_to_deg(ab.angle_to(bc)))
                    var foot: Vector3 = rig.yaw * rig.rest[c].origin
                    stats.max_feet_mm = maxf(stats.max_feet_mm,foot.distance_to(rig.global_pose(c).origin)*1000.)
                else:
                    stats.max_elbow_deg = maxf(stats.max_elbow_deg,rad_to_deg(ab.angle_to(bc)))
                    stats.max_wrist_deg = maxf(stats.max_wrist_deg,rad_to_deg(bc.angle_to(-actual.basis.z)))
    if maxf(maxf(stats.max_eye_mm,stats.max_palm_mm),maxf(stats.max_length_mm,stats.max_contact_mm)) > .2 or stats.max_feet_mm > .2 or maxf(stats.max_eye_deg,maxf(stats.max_palm_deg,stats.max_digit_deg)) > .05 or stats.clipped_limbs > 0 or stats.max_joint_step_deg > 9.:
        invalid = true
    results[name] = stats
    print("[Rig] ",name," ",stats)

# Synthetic sensor fixture. Humanoid limb positions are never keyed. Direction
# is the optical axis and positions specify metacarpal centres, not wrists.
func _inputs(name: String, phase: float) -> Dictionary:
    var drop := .032
    var yaw := 0.
    var hold := Vector2.ONE
    var z := lerpf(.55,.418,phase)
    var point := Vector3(0.,1.302,z)
    if name == "Flexion":
        drop += .41*phase
        point += Vector3(.071,-.41,.006)*phase
    if name == "Armer":
        point = Vector3(-.27,1.405+.30*phase,.395-.318*phase)
        hold = Vector2(0,1)
    if name == "Extension":
        point = Vector3(-.155,1.332,.303+.309*phase)
        hold = Vector2(0,1)
    if name == "Lateral":
        point = Vector3(.31+.172*phase,1.314,.394)
        yaw = phase * .26
        hold = Vector2(1,0)
    if name == "Prise":
        hold = Vector2.ONE*smoothstep(.35,.76,phase)
    var turn := Basis(UP,yaw)
    var visor := turn * Basis(RIGHT,.058 + .21*drop)
    var eyes := turn*rig.neutral_eyes-UP*drop
    if name=="Regard":
        visor = Basis(UP,.68*sin(TAU*phase-.91))*Basis(RIGHT,.11)*Basis(Vector3.BACK,.08)
        eyes += visor * Rig.EYES - Rig.EYES
    var hmd := Transform3D(visor*TURN,eyes)
    var hands := []
    for k in 2:
        var s := 1. if k==0 else -1.
        var orientation := Basis(UP,-.145*s)*Basis(RIGHT,-.14)*TURN
        if name=="Armer" and k==1:
            orientation = Basis(UP,.16) * Basis(RIGHT,-.46-1.11*phase) * TURN
        if name=="Extension" and k==1:
            orientation = Basis(UP,.067)*Basis(RIGHT,-.052)*TURN
        if name=="Lateral" and k==0:
            orientation = Basis(UP,.49)*Basis(RIGHT,-.12)*TURN
        var position := point - orientation.x*(.14*s)
        if name=="Prise":
            position.x += s*.075*(1.-smoothstep(.0,.56,phase))
        elif hold[k]==0.:
            position = Vector3(s*.254,1.16,.378)
            orientation = Basis(UP,-.42*s)*Basis(RIGHT,-.048)*TURN
        hands.append(Transform3D(turn*orientation,turn*position))
    if name=="Prise":
        point.z += .19 * (1.-smoothstep(.05,.52,phase))
    return {"base":Transform3D(turn,Vector3.ZERO),"head":hmd, "hands":hands,"hold":hold,"ball":turn*point}

func _apply(signal_data: Dictionary) -> void:
    rig.solve(signal_data.head,signal_data.hands[0],signal_data.hands[1],signal_data.hold,Vector2.ZERO,Vector2.ZERO,signal_data.base)
    ball.position = signal_data.ball
    if not floor_mat.shader: return
    for id in ["foot_l","foot_r"]:
        var p := rig.global_pose(id).origin
        floor_mat.set_shader_parameter("left" if id=="foot_l" else "right", Vector2(p.x,p.z))

func _stage() -> void:
    cam = Camera3D.new()
    add_child(cam)
    cam.projection = Camera3D.PROJECTION_ORTHOGONAL
    var env := Environment.new()
    env.background_mode = Environment.BG_COLOR
    env.background_color = Color("#b4c3ce")
    var sky := Sky.new()
    var studio_light := ShaderMaterial.new()
    studio_light.shader = preload("res://studio.gdshader")
    sky.sky_material = studio_light
    sky.process_mode = Sky.PROCESS_MODE_QUALITY
    env.sky = sky
    env.reflected_light_source=Environment.REFLECTION_SOURCE_SKY
    env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
    env.ambient_light_color = Color("#cdd8e1")
    env.ambient_light_energy = .58
    env.tonemap_mode = Environment.TONE_MAPPER_ACES
    env.tonemap_white = 3.2
    cam.environment = env
    _light(Vector3(-.72,1.24,.68), Color("#fff4e9"),1.22,true)
    _light(Vector3(.52,.56,.67), Color("#c7dbef"),.27,false)
    _light(Vector3(.64,.74,-.80), Color("#faffff"),1.08,false)
    var mesh := PlaneMesh.new()
    mesh.size = Vector2(200,200)
    floor_mat.shader = preload("res://sol.gdshader")
    mesh.material=floor_mat
    var floor_node := MeshInstance3D.new()
    floor_node.mesh=mesh
    floor_node.position.y=-.008
    add_child(floor_node)

func _light(p: Vector3, color: Color, power: float, shadow: bool) -> void:
    var lamp := DirectionalLight3D.new()
    lamp.light_color = color
    lamp.light_energy = power
    lamp.light_specular = .39
    lamp.shadow_enabled = shadow
    lamp.directional_shadow_max_distance = 6.
    lamp.shadow_blur = 3.75
    add_child(lamp)
    lamp.position=p
    lamp.look_at(Vector3.ZERO)

func _photo(label: String, view: Vector3, target: Vector3, size: float, file := "") -> void:
    _apply(_inputs(label,1.))
    cam.size=size
    cam.position=target + 4.*view.normalized()
    cam.look_at(target)
    for i in 3: await RenderingServer.frame_post_draw
    var texture := get_viewport().get_texture().get_image()
    var path := (file if not file.is_empty() else label) + ".png"
    texture.save_png(out.path_join(path))
    print("[Capture] ",path)

func _choose(i: int) -> void:
    shot = i
    var sample := _inputs(TESTS[shot],phase_cursor)
    _apply(sample)
    cam.size = view_scale
    var zoom := clampf((2.12-view_scale)/1.65,0.,1.)
    var focus := Vector3(0,.94,.16).lerp(sample.ball,zoom)
    var direction := Vector3(sin(azimuth)*cos(incline),sin(incline),cos(azimuth)*cos(incline))
    cam.position = focus + 4.*direction
    cam.look_at(focus)
    DisplayServer.window_set_title("Intercepteur  /  %s   ·   %d %%     |     1–7 poses    ← → geste    souris vue" % [TESTS[shot],roundi(100.*phase_cursor)])

func _unhandled_input(e: InputEvent) -> void:
    if run.has("--film") or run.has("--captures"): return
    if e is InputEventMouseMotion and e.button_mask & MOUSE_BUTTON_MASK_LEFT:
        azimuth -= .008 * e.relative.x
        incline = clampf(incline+.006 * e.relative.y, -.03, 1.26)
        _choose(shot)
    if e is InputEventMouseButton and e.pressed:
        if e.button_index == MOUSE_BUTTON_WHEEL_UP: view_scale = maxf(.41,view_scale*.874)
        if e.button_index == MOUSE_BUTTON_WHEEL_DOWN: view_scale = minf(2.64,view_scale/.874)
        _choose(shot)

func _unhandled_key_input(e: InputEvent) -> void:
    if run.has("--film") or run.has("--captures"): return
    if e is InputEventKey and e.pressed:
        if e.keycode in [KEY_LEFT,KEY_RIGHT]:
            phase_cursor = clampf(phase_cursor+(.025 if e.keycode==KEY_RIGHT else -.025),0.,1.)
            _choose(shot)
        if e.keycode>=KEY_1 and e.keycode<=KEY_7: _choose(e.keycode-KEY_1)
        if e.keycode==KEY_ESCAPE: get_tree().quit()

# A controlled sweep of synthetic sensor inputs. The cameras move here;
# all joints are reconstructed afresh by Rig.solve, never interpolated.
func _movie(index: int) -> void:
    const STEPS := 100
    const SHOTS := [
        ["Prise", Vector3(.66,.32,1.), Vector3(1.,.52,.40), Vector3(0,1.411,.31),1.12],
        ["Flexion", Vector3(-1.,.11,.54),Vector3(-.72,.24,.89),Vector3(0,.919,.14),2.02],
        ["Armer",Vector3(.5,.16,1.),Vector3(-.13,.14,1.),Vector3(-.067,1.39,.10),1.15],
        ["Extension",Vector3(.17,.16,1.),Vector3(.81,.08,.56),Vector3(-.071,1.397,.259),1.104],
        ["Regard",Vector3(-.23,.12,1.),Vector3(.53,.162,1.),Vector3(0,1.395,.13),1.101]
    ]
    if index >= STEPS*SHOTS.size():
        get_tree().quit(1 if invalid else 0)
        return
    var segment: Array = SHOTS[floori(float(index)/float(STEPS))]
    var t := (index % STEPS)/float(STEPS-1)
    var phase := smoothstep(.08,.81, t)
    if segment[0]=="Flexion": phase = .5-.5*cos(TAU*t)
    if segment[0]=="Regard": phase = t
    var sample := _inputs(segment[0],phase)
    _apply(sample)
    cam.size=segment[4]
    var target: Vector3 = segment[3]
    if segment[0]=="Prise": target.z = sample.ball.z-.085
    cam.position=target + 4.*segment[1].lerp(segment[2],t).normalized()
    cam.look_at(target)

func _process(_delta:float) -> void:
    if run.has("--film"):
        _movie(frame)
        frame += 1

