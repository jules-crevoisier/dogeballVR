extends SceneTree
# Visite de l'accueil, de la pause et du match sur le client PC.
# Les événements appartiennent au bac à sable d'entrée de cette instance Godot.
var target=OS.get_environment("HALLE_REVIEW")
var last_focus
func _initialize():
    call_deferred("go")
func key(code,down):
    var e=InputEventKey.new()
    e.keycode=code
    e.pressed=down
    Input.parse_input_event(e)
func charge(down):
    var e=InputEventMouseButton.new()
    e.button_index=MOUSE_BUTTON_LEFT
    e.pressed=down
    Input.parse_input_event(e)
func focus(id):
    if is_instance_valid(last_focus):last_focus.call("Hover",false)
    last_focus=current_scene.get_node("Showcase/Menu/Bouton_"+id)
    last_focus.call("Hover",true)
func point():
    var menu=current_scene.get_node_or_null("Showcase/Menu")
    if not menu:return
    var mouse=menu.get_node_or_null("Souris")
    if mouse:mouse.process_mode=Node.PROCESS_MODE_DISABLED
    for b in menu.find_children("*","Area3D",true,false):
        if b.has_method("Hover"):b.call("Hover",false)
func hit():
    if is_instance_valid(last_focus):last_focus.call("Press")
func go():
    change_scene_to_file("res://scenes/Main.tscn")
    for i in range(992):
        await process_frame
        match i:
            8: point()
            39: focus("options")
            55: hit()
            71: focus("carte")
            79: hit()
            97: focus("retour")
            109: hit()
            125: focus("match")
            143: hit()
            295: charge(true)
            328: charge(false)
            365,503,547: key(KEY_P,true)
            369,507,551: key(KEY_P,false)
            405,478: key(KEY_X,true)
            408,482: key(KEY_X,false)
            569: key(KEY_L,true)
            572: key(KEY_L,false)
            584: point()
            597: focus("options")
            606: hit()
            612: focus("carte")
            618: hit()
            628: focus("retour")
            634: hit()
            643: focus("spectacle")
            651: hit()
            746: key(KEY_L,true)
            749: key(KEY_L,false)
            763: point()
            776: focus("match")
            787: hit()
            879: key(KEY_P,true)
            882: key(KEY_P,false)
            892: key(KEY_L,true)
            895: key(KEY_L,false)
            919: point()
        if target!="" and i in [31,83,145,204,290,304,319,327,331,333,381,420,514,559,586,620,646,670,705,766,827,862,888,950]:
            await RenderingServer.frame_post_draw
            root.get_texture().get_image().save_png(target+"/Parcours"+str(i)+".png")
            print("  ",i," ",root.get_camera_3d().get_path()," pause=",paused," terrain ",current_scene.get("Arena").get("Gallery")," accueil ",current_scene.has_node("Showcase/Menu"))
    paused=false
    current_scene.queue_free()
    for i in range(14):await process_frame
    quit()
