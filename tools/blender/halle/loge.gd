extends SceneTree
# Loge VR. Visée du bouton, match des bots, pose du public, retour Y. --pc --pose-test --mode=tuto --salon
var path=OS.get_environment("HALLE_REVIEW")
var l
var r
var t=0
var goal=Vector3.ZERO
var floor_stage=false
var menu_choices=false
var pause_seen=false
var help_seen=false
var resumed=false
var full_return=false
var pov
func _initialize():
    call_deferred("go")
func setup_controller(name):
    var tracker=XRControllerTracker.new()
    tracker.type=XRServer.TRACKER_CONTROLLER
    tracker.name=name
    XRServer.add_tracker(tracker)
    return tracker
func move(tracker,controller,xform,click):
    tracker.set_pose("aim",xform,Vector3.ZERO,Vector3.ZERO,2)
    controller.transform=xform
    tracker.set_input("trigger",1. if click else 0.)
    controller.get_node("Main").set("SimTrigger",1. if click else 0.)
func go():
    var flags=OS.get_cmdline_user_args()
    if !OS.has_feature("editor") or !flags.has("--pc") or !flags.has("--pose-test") or flags.has("--host"):
        quit(2)
        return
    l=setup_controller("left_hand")
    r=setup_controller("right_hand")
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(5):await process_frame
    var in_box=0
    var started=false
    var done=false
    var alone=true
    var origin_fixed=Transform3D.IDENTITY
    var delta_origin=0.
    var input_ok=false
    var round_started=false
    var seen=0
    for j in range(865):
        await process_frame
        var scene=current_scene
        if !is_instance_valid(scene):continue
        var origin=scene.get_node_or_null("VrRig/XROrigin3D")
        if !origin:continue
        pov=origin.get_node("XRCamera3D")
        pov.fov=81.
        var left=origin.get_node("ManetteGauche")
        var right=origin.get_node("ManetteDroite")
        var menu=scene.get_node_or_null("Showcase/Menu")
        var loge=scene.get_node_or_null("Loge")
        var pitch=-.07
        var pos=Vector3(0.,1.66,0.)
        var yaw=0.
        var tap=false
        var hand=Vector3(.32,1.22,-.31)
        var point=Vector3.ZERO
        if menu:
            if started:
                done=true
                seen+=1
                if seen>35:break
            var b=menu.get_node_or_null("Bouton_spectacle")
            if b!=null:
                point=origin.to_local(b.global_position)
            if t>=55 and t<63:tap=true
        elif loge!=null:
            started=true
            in_box+=1
            if in_box==8:origin_fixed=origin.global_transform
            if in_box>=10:
                delta_origin=maxf(delta_origin,origin.global_position.distance_to(origin_fixed.origin))
                delta_origin=maxf(delta_origin,origin.global_basis.z.distance_to(origin_fixed.basis.z))
                alone=alone and scene.get("Human")==null and root.get_camera_3d()==pov and !scene.has_node("PcDriver") and !scene.has_node("VrGlue")
                for i in range(4):alone=alone and !scene.get_node("Joueur"+str(i)).get("IsHuman")
            if scene.get_node("Match").get("Phase")==4:round_started=true
            pitch=-.435-.61*(smoothstep(70,119,in_box)-smoothstep(132,168,in_box))
            yaw=.588*(smoothstep(181,218,in_box)-smoothstep(223,287,in_box))
            pos.x+=.239*(smoothstep(185,221,in_box)-smoothstep(225,284,in_box))
            pos.y-=.302*(smoothstep(79,127,in_box)-smoothstep(132,166,in_box))
            point=Vector3(.22,.96,-.63)
            hand.y-=.265
            var grip=1. if in_box>=72 and in_box<150 else 0.
            right.get_node("Main").set("SimGrip",grip)
            if in_box==127:input_ok=right.get_node("Main").get("GripValue")>.9
            l.set_input("by_button",in_box>=461 and in_box<=471)
        pov.position=pos
        pov.rotation=Vector3(pitch,yaw,0.)
        if !loge: l.set_input("by_button",false)
        var rot=Basis.looking_at(point-hand,Vector3.UP)
        move(r,right,Transform3D(rot,hand),tap)
        move(l,left,Transform3D(Basis(Vector3.RIGHT,-.49), Vector3(-.25,1.027,-.27)),false)
        if (!loge and t==52) or (loge and in_box in [48,127,223,308,397,449]):
            await RenderingServer.frame_post_draw
            if not path.is_empty():root.get_texture().get_image().save_png(path+"/Loge"+str(in_box)+".png")
        t+=1
    var ok=started and done and alone and input_ok and round_started and delta_origin<.0001
    print("[Loge] ", "OK" if ok else "Incomplet"," première vue=",started," retour=",done," hors terrain=",alone," manettes=",input_ok," match=",round_started," dérive=",delta_origin)

    paused=false
    current_scene.process_mode=Node.PROCESS_MODE_DISABLED
    for n in current_scene.find_children("*","AudioStreamPlayer",true,false):n.stop()
    for n in current_scene.find_children("*","AudioStreamPlayer3D",true,false):n.stop()
    for j in range(21):
        await process_frame
        OS.delay_msec(10)
    XRServer.remove_tracker(l)
    XRServer.remove_tracker(r)
    current_scene.queue_free()
    for j in range(22):
        await process_frame
        OS.delay_msec(10)
    quit(0 if ok else 1)
