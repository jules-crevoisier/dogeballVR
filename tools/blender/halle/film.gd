extends SceneTree
# Capture de la présentation PC à pas fixe, sans ouvrir de port réseau.
func _initialize():
    call_deferred("go")
func go():
    var target=OS.get_environment("HALLE_REVIEW")
    change_scene_to_file("res://scenes/Main.tscn")
    for i in range(298):
        await process_frame
        await RenderingServer.frame_post_draw
        var f=root.get_texture().get_image()
        if i>=4:
            f.save_jpg(target+"/film%03d.jpg"%(i-4),.978)
        if i==64:f.save_png(target+"/Salle.png")
    current_scene.queue_free()
    for i in range(4):await process_frame
    quit()
