extends SceneTree
# Partie d'entraînement jouée uniquement par des événements d'entrée sur PC.
var out=OS.get_environment("HALLE_REVIEW")
var tick=0
var last=-1
var caught=-1
var return_at=-1
var pressed={}
var completed=false
func _initialize():
    call_deferred("go")
func send(key,on):
    if pressed.get(key,false)==on:return
    var e
    if key in [MOUSE_BUTTON_LEFT,MOUSE_BUTTON_RIGHT]:
        e=InputEventMouseButton.new()
        e.button_index=key
    else:
        e=InputEventKey.new()
        e.keycode=key
    e.pressed=on
    pressed[key]=on
    Input.parse_input_event(e)
func release_all():
    for k in pressed:send(k,false)
func go():
    change_scene_to_file("res://scenes/Main.tscn")
    for i in range(24):await process_frame
    current_scene.get_node("Showcase/Menu/Bouton_tuto").call("Press")
    var label=""
    var step_count=0
    var passed=0
    var running=0
    for i in range(1650):
        await process_frame
        var lesson=current_scene.get_node_or_null("Showcase/Tuto")
        if not lesson:
            # La première prise conserve le ballon et passe immédiatement au lancer.
            completed=last==7 and step_count==8 and (passed&254)==254
            break
        var step=lesson.get("Step")
        var hint=lesson.get_node("Guide/Consigne").text
        var signal_text=lesson.get_node("Guide/Signal").text
        if signal_text=="RÉUSSI":passed|=1<<step
        if label!=hint+signal_text:
            label=hint+signal_text
            print("  ",i," ",step," ",hint," / ",signal_text)
        if last!=step:
            release_all()
            last=step
            caught=-1
            return_at=-1
            tick=0
            step_count+=1
        # Laisser passer le temps de confirmation après la réception + le contre.
        if tick>310:break
        match step:
            0:
                if tick==56:send(MOUSE_BUTTON_RIGHT,true)
            1:
                if tick==24:send(MOUSE_BUTTON_LEFT,true)
                if tick==61:send(MOUSE_BUTTON_LEFT,false)
            2,3:
                if signal_text=="MAINTENANT" and caught==-1:caught=tick
                if caught>=0:
                    if tick==caught+3:send(MOUSE_BUTTON_RIGHT,true)
                    # Commencer le contre à la réception effective. Un clic
                    # anticipé remplace la garde par l'armement avant le contact.
                    if step==3 and return_at<0 and current_scene.get("Human").get("HeldBall")!=null:
                        return_at=tick
                    if return_at>=0:
                        if tick==return_at+2:send(MOUSE_BUTTON_RIGHT,false)
                        if tick==return_at+4:send(MOUSE_BUTTON_LEFT,true)
                        if tick==return_at+17:send(MOUSE_BUTTON_LEFT,false)
            4:
                if signal_text=="ESPACE" and caught==-1:caught=tick
                if caught>=0:
                    if tick==caught+2:send(KEY_SPACE,true)
                    if tick==caught+9:send(KEY_SPACE,false)
            5,6:
                if tick==32:send(MOUSE_BUTTON_RIGHT,true)
                if tick==43:send(MOUSE_BUTTON_RIGHT,false)
                if tick==72:send(KEY_F,true)
                if tick==77:send(KEY_F,false)
            7:
                if tick==19:send(MOUSE_BUTTON_RIGHT,true)
                if tick==29:send(MOUSE_BUTTON_RIGHT,false)
                if tick==36:send(MOUSE_BUTTON_LEFT,true)
                if tick==41:send(KEY_SHIFT,true)
                var pc=current_scene.find_child("CameraPc",true,false).get_parent()
                if tick>=50 and tick<62:pc.call("AddLook",-.044,0.)
                if tick>=63 and tick<75:pc.call("AddLook",.044,0.)
                if tick==78:send(MOUSE_BUTTON_LEFT,false)
                if tick==93:send(KEY_SHIFT,false)
        if not out.is_empty() and (tick in [17,53,71,73,77,81,85,91] or tick==caught+6 and caught>=0):
            await RenderingServer.frame_post_draw
            root.get_texture().get_image().save_png(out+"/Jeu"+str(step+1)+"-"+str(tick)+".png")
        tick+=1
        running=i
    release_all()
    for i in range(36):await process_frame
    completed=completed and current_scene.get_node_or_null("Showcase/Menu")!=null
    print("Parcours ",step_count,"/8 retour=",completed," fin=",running)
    for n in current_scene.find_children("*","Area3D",true,false):n.process_mode=Node.PROCESS_MODE_DISABLED
    for n in current_scene.find_children("*","AudioStreamPlayer",true,false):n.stop()
    for n in current_scene.find_children("*","AudioStreamPlayer3D",true,false):n.stop()
    for i in range(20):await process_frame
    current_scene.queue_free()
    for i in range(50):await process_frame
    quit(0 if completed else 1)
