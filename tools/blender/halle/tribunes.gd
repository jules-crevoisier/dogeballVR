extends SceneTree
var target=OS.get_environment("HALLE_REVIEW")
func _initialize():
    call_deferred("go")
func go():
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(40): await process_frame
    var cam=Camera3D.new()
    root.add_child(cam)
    cam.make_current()
    for c in current_scene.find_children("*","CanvasLayer",true,false):c.visible=false
    var shots=[
        ["Ensemble",Vector3(-9.17,6.37,5.67),Vector3(-.25,.84,.13),54],
        ["Envers",Vector3(8.67,6.57,-5.43),Vector3(.34,1.22,-.13),54],
        ["Entree",Vector3(-5.9,1.675,-2.2),Vector3(0,1.35,.2),72],
        ["Cabine",Vector3(-.2,1.29,-1.23),Vector3(-3.53,1.33,2.38),62],
        ["Balcon",Vector3(-4.65,4.1,2.42),Vector3(1.63,1.93,-1.06),69],
        ["Quai",Vector3(.03,1.8,-1.),Vector3(2.84,1.56,-2.56),65],
        ["Porte",Vector3(-5.9,1.6,.19),Vector3(-4.67,1.05,2.43),75],
        ["Plan",Vector3(-.13,11.38,.26),Vector3(0,.34,.23),54]]
    for shot in shots:
        cam.fov=shot[3]
        cam.global_position=shot[1]
        cam.look_at(shot[2], Vector3.UP if shot[0]!="Plan" else Vector3.FORWARD)
        for i in range(4):
            await process_frame
            cam.make_current()
        await RenderingServer.frame_post_draw
        root.get_texture().get_image().save_png(target+"/"+shot[0]+".png")
    cam.queue_free()
    current_scene.queue_free()
    for j in range(23):await process_frame
    quit()
