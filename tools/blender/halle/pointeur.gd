extends SceneTree
# Parcours local par le laser des contrôleurs. --pc --pose-test --mode=tuto --salon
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
var room_seen=false
var tuto_seen=false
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
    var prev_active=""
    var expected="Écluse" if flags.has("--tribune") else "Forges" if flags.has("--ecluse") else "Halle 10" if flags.has("--forges") else "Les Tribunes"
    for j in range(1590):
        await process_frame
        var scene=current_scene
        if !is_instance_valid(scene):continue
        var origin=scene.get_node_or_null("VrRig/XROrigin3D")
        if !origin:continue
        pov=origin.get_node("XRCamera3D")
        pov.fov=75.
        pov.position=Vector3(0.,1.681,0.)
        pov.rotation=Vector3(-.052,0.,0.)
        var left=origin.get_node("ManetteGauche")
        var right=origin.get_node("ManetteDroite")
        var menu=scene.get_node_or_null("Showcase/Menu")
        var panel=scene.find_child("MenuPause",true,false)
        var help=panel!=null and panel.visible and panel.get_node("Commandes").visible
        var state="lobby" if menu else ("guide" if help else "pause" if paused else "terrain")
        if state!=prev_active:
            print("[Rayon] ",t," ",state)
            prev_active=state
        var start=Vector3(.344,1.305,-.294)
        var point=Vector3(.14,1.29,-1.7)
        var target=""
        var tap=false
        if t<317 and menu:
            target="match" if t<70 else ("options" if t<121 else ("carte" if t<197 else ("retour" if t<253 else "match")))
            var button=menu.get_node_or_null("Bouton_"+target)
            if button:
                point=origin.to_local(button.global_position)
                for press in [113,157,243,302]:
                    if t>=press and t<press+6:tap=true
            if t==175:
                var labels=menu.find_children("*","Label3D",true,false)
                for label in labels:
                    if label.text==expected.to_upper() and label.is_visible_in_tree():
                        menu_choices=true
        elif t>1070 and menu:
            target="Bouton_salle" if t<1145 else ("Salle/Retour" if t<1225 else "Bouton_tuto")
            var key=menu.get_node_or_null(target)
            if key and key.is_visible_in_tree():
                point=origin.to_local(key.global_position)
                for press in [1131,1209,1288]:
                    if t>=press and t<press+6:tap=true
            if t==1190:room_seen=menu.get_node("Salle").visible
        elif panel and panel.visible:
            var y=-.153 if t<647 else (-.557 if t<781 else .091 if t<947 else -.397)
            point=origin.to_local(panel.to_global(Vector3(.31,y,0.)))
            for press in [642,752,872,1010]:
                if t>=press and t<press+6:tap=true
            if help:help_seen=true
            pause_seen=true
        elif t>500 and menu==null:
            if t>890 and !paused:resumed=true
        if t>1050 and menu!=null:full_return=true
        if t==0:goal=point
        goal=goal.lerp(point,.189)
        var rot=Basis.looking_at(goal-start,Vector3.UP)
        move(r,right,Transform3D(rot,start),tap)
        move(l,left,Transform3D(Basis.IDENTITY, Vector3(-.25,1.085,-.285)),false)
        l.set_input("primary_click",(t>=565 and t<572) or (t>=945 and t<951))
        l.set_input("ax_button",t>=899 and t<907)
        if t in [59,99,150,185,232,284,376,556,610,720,823,917,988,1094,1190,1410,1500]:
            await RenderingServer.frame_post_draw
            if not path.is_empty():root.get_texture().get_image().save_png(path+"/Point"+str(t)+".png")
            print("[Rayon] ",t," suivi=",right.get_has_tracking_data()," choix=",target, " état=",state)
        if t==556:
            menu_choices=menu_choices and expected==scene.get("CourtName")
            print("[Rayon] terrain ",scene.get("CourtName"))
        if t==1500:
            var message=scene.find_child("Consigne",true,false)
            tuto_seen=message!=null and message.is_visible_in_tree() and !message.text.is_empty()
            print("[Rayon] salle=",room_seen," entraînement=",tuto_seen," ",message.text if message else "")
        if t>1510:break
        t+=1
    var ok=menu_choices and pause_seen and help_seen and resumed and full_return and room_seen and tuto_seen
    print("[Rayon] ", "OK" if ok else "Incomplet"," terrain=",menu_choices," pause=",pause_seen," gestes=",help_seen," repris=",resumed," accueil=",full_return)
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
