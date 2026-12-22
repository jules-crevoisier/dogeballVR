extends SceneTree
# Mesure reproductible du coût de rendu mono avec la variante mobile des Tribunes.
# --disable-vsync --fixed-fps 72 --resolution 1440x810 -- --pc --pose-test --mode=tuto --salon --mobile-preview --tribune
var path=OS.get_environment("HALLE_REVIEW")
var l
var r
var t=0
var goal=Vector3.ZERO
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
    if !OS.has_feature("editor") or !flags.has("--pc") or !flags.has("--pose-test") or flags.has("--host") or not flags.has("--mobile-preview"):
        quit(2)
        return
    l=setup_controller("left_hand")
    r=setup_controller("right_hand")
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(5):await process_frame
    var draws=[]
    var tris=[]
    var spans=[]
    var before=0
    var adjusted=false
    for j in range(1020):
        await process_frame
        var scene=current_scene
        if !is_instance_valid(scene):continue
        var origin=scene.get_node_or_null("VrRig/XROrigin3D")
        if !origin:continue
        pov=origin.get_node("XRCamera3D")
        pov.fov=88.
        pov.position=Vector3(0.,1.681,0.)
        pov.rotation=Vector3(-.12,.32*sin(.017*t) if t>100 else 0.,0.)
        var left=origin.get_node("ManetteGauche")
        var right=origin.get_node("ManetteDroite")
        var menu=scene.get_node_or_null("Showcase/Menu")
        var start=Vector3(.32,1.305,-.294)
        var point=origin.to_local(menu.get_node("Bouton_match").global_position) if menu else start+Vector3.FORWARD
        move(r,right,Transform3D(Basis.looking_at(point-start,Vector3.UP),start),t>=55 and t<62 or t>420 and t<545)
        move(l,left,Transform3D(Basis.IDENTITY, Vector3(-.25,1.085,-.285)),false)
        if menu==null and not adjusted:
            adjusted=true
            if OS.has_environment("HALLE_TEST_LOD"):
                root.mesh_lod_threshold=float(OS.get_environment("HALLE_TEST_LOD"))
            print("[Profil] salle ",scene.get_node("Arena").get("Gallery")," LOD ",root.mesh_lod_threshold)
        if t==355 or t==584:
            await RenderingServer.frame_post_draw
            if !path.is_empty():root.get_texture().get_image().save_png(path+"/Profil"+str(t)+".png")
        var now=Time.get_ticks_usec()
        if t>=320 and t<960 and t not in [355,356,584,585]:
            draws.append(RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_DRAW_CALLS_IN_FRAME))
            tris.append(RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_PRIMITIVES_IN_FRAME))
            spans.append(now-before)
        before=now
        if t>961:break
        t+=1
    var ok=adjusted and tris.size()>600 and tris.max()>5000
    for line in [["draw",draws],["prim",tris],["us",spans]]:
        var values=line[1]
        if values.is_empty():continue
        values.sort()
        print("[Profil] ",line[0]," p10=",values[int(values.size()*.1)]," p50=",values[int(values.size()*.5)]," p90=",values[int(values.size()*.9)])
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
