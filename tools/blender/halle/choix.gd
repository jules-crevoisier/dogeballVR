extends SceneTree
# Test de la régie à salle vide, sur le port local réservé à la vérification.
var path=OS.get_environment("HALLE_REVIEW")
func _initialize():
    call_deferred("go")
func press(key):
    var event=InputEventKey.new()
    event.pressed=true
    event.keycode=key
    Input.parse_input_event(event)
func click(at):
    var event=InputEventMouseButton.new()
    event.pressed=true
    event.button_index=MOUSE_BUTTON_LEFT
    event.position=at
    Input.parse_input_event(event)
func go():
    var flags=OS.get_cmdline_user_args()
    if !flags.has("--room-test") or flags.has("--lan") or !flags.has("--host"):
        quit(2)
        return
    change_scene_to_file("res://scenes/Main.tscn")
    var ok=true
    for i in range(6):
        for j in range(34):await process_frame
        var scene=current_scene
        if !is_instance_valid(scene):quit(3);return
        var practice=scene.get_node("Match").get("Practice")
        var name=scene.get("CourtName")
        ok=ok and name==["Les Tribunes","Halle 10","Écluse","Écluse","Forges","Forges"][i] and practice==(i==3 or i==4)
        print("[Choix] ",i," ",name," libre=",practice)
        await RenderingServer.frame_post_draw
        if path!="":root.get_texture().get_image().save_png(path+"/Carte"+str(i)+".png")
        match i:
            0:press(KEY_H)
            1:click(Vector2(722,37))
            2:press(KEY_L)
            3:press(KEY_F)
            4:click(Vector2(730,552))
    print("[Choix] ", "OK" if ok else "ECHEC")
    current_scene.queue_free()
    for i in range(28):await process_frame
    quit(0 if ok else 1)
