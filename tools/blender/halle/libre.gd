extends SceneTree
# Deux casques simulés rejoignent une séance sans chrono, puis le même PC lance le match.
var target=OS.get_environment("HALLE_REVIEW")
var mine=-1
var net=""
var boot=0
func _initialize():
    call_deferred("go")
var sent=false
var placed=false
var started=false
var checked=false
var expected=""
func go():
    var flags=OS.get_cmdline_user_args()
    var host=flags.has("--host")
    var binome=flags.has("--binome") or flags.has("--attendu-binome")
    var hoops=flags.has("--test-paniers")
    var aimed_at=-1.
    var goal=false
    var aimed=false
    var match_at=5.1
    var sent_pass=false
    var received_pass=false
    var returned=false
    var recalibrated=false
    if !flags.has("--room-test") or flags.has("--lan") or (!host and !flags.has("--join=127.0.0.1")):
        quit(2)
        return
    for flag in flags:
        if flag.begins_with("--attendu="):
            expected={"halle":"Halle 10","tribune":"Les Tribunes","ecluse":"Écluse","forges":"Forges"}[flag.split("=")[1]]
    boot=Time.get_ticks_msec()
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(10):await process_frame
    while Time.get_ticks_msec()-boot<48000:
        await process_frame
        var scene=current_scene
        if !is_instance_valid(scene):continue
        if !scene.has_node("Match"):continue
        if !host and (!scene.has_node("Salle") or !scene.has_node("VrRig")):continue
        var timer=scene.get_node("Match")
        if mine==-1:
            if host:
                mine=4
                net="Regie"
                if scene.get("Human")!=null or scene.has_node("PcDriver"):
                    print("ERREUR: joueur PC dans la salle")
                    quit(3)
                    return
            else:
                mine=scene.get("Human").get("Id")
                var second=1 if flags.has("--duo") else 2
                if mine!=0 and mine!=second:
                    print("Équipe incorrecte pour le second casque ",mine)
                    quit(4)
                    return
                net="Quest0" if mine==0 else "Quest2"
            print("[Banc] ",net," en place, siège ",mine)
            if host:await shot("regie")
        var ph=timer.get("Phase")
        var practice=timer.get("Practice")
        var now=timer.get("PhaseTime")
        var map=scene.get("CourtName")
        if expected!=map:
            print("Terrain inattendu ",map," au lieu de ",expected)
            quit(2)
            return
        if !host:pose(scene)
        if binome and ph==4 and practice and now>1.3:
            # La première connexion peut lancer le jeu avant l'arrivée de l'autre casque.
            if !checked and (!human(scene,0) or !human(scene,2)):continue
            if !check_binome(scene,timer,true):
                quit(5)
                return
            if !checked:
                match_at=now+(8.0 if hoops else 5.0)
                if host:
                    var adjust=InputEventKey.new()
                    adjust.keycode=KEY_F6
                    adjust.pressed=true
                    Input.parse_input_event(adjust)
                print("[Binome] ",net," deux casques en face à face, deux bots hors terrain")
            var orange=scene.get_node("Joueur0")
            var blue=scene.get_node("Joueur2")
            if timer.call("NormalBallCount")!=1:
                print("[Binome] Nombre de balles incorrect")
                quit(7)
                return
            if blue.get("HeldBall")!=null:received_pass=true
            if received_pass and orange.get("HeldBall")!=null:returned=true
            if hoops and returned:
                if aimed_at<0.:aimed_at=now
                if mine==0:
                    aim(scene,now-aimed_at)
                    if !aimed and now-aimed_at>.52:
                        aimed=true
                        await shot("panier")
                var board=timer.get_node_or_null("Paniers/Est/Compteur")
                if !goal and board and board.text=="J1  01     00  J2":
                    goal=true
                    print("[Binome] ",net," panier apres les deux passes")
                    await shot("point")
                    if host and OS.get_environment("HALLE_SHOOT")==net:
                        await close_up(scene)
            if host and !recalibrated and now>match_at-3.8:
                for p in [orange,blue]:
                    if absf(p.get("StandingHeight")-1.65)>.006 or timer.call("IsAbsent",p):
                        print("[Binome] Recalage ou place incorrecte")
                        quit(9)
                        return
                recalibrated=true
                await shot("taille")
            if !host and !sent_pass and now>1.8 and ((mine==0 and orange.get("HeldBall")!=null) or (mine==2 and received_pass)):
                scene.get_node("Salle").call("Pass")
                sent_pass=true
                print("[Binome] ",net," envoi de la passe")
        if ph==4 and practice and now>1.3 and !checked:
            if timer.get("RoundTimeLeft")!=0 or timer.get("Round")!=1:
                quit(3)
                return
            checked=true
            print("[Libre] ",net," sur ",map," sans chrono")
            await shot("libre")
        if host and practice and ph==4 and now>match_at and !sent:
            var button=InputEventKey.new()
            button.keycode=KEY_M
            button.pressed=true
            Input.parse_input_event(button)
            sent=true
        if checked and !practice:
            if hoops and (!goal or timer.has_node("Paniers")):
                print("[Binome] ",net," panier non confirme ou visible hors exercice")
                quit(10)
                return
            if binome and !returned:
                print("[Binome] ",net," échange incomplet, reçu=",received_pass)
                quit(8)
                return
            if ph==2 or ph==3:placed=true
            if placed and ph==4 and now>.28 and !started:
                if binome:
                    if !check_binome(scene,timer,false):
                        quit(6)
                        return
                    print("[Binome] ",net," les deux bots ont rejoint le match")
                started=true
                await shot("match")
            if started and now>(1.73 if host else .83):
                var good=timer.get("RoundTimeLeft")>0 and timer.get("Round")==1
                print("[Banc] ",net," ", "OK" if good else "ECHEC"," terrain=",map," libre=",checked," direct=",started," chrono=",timer.get("RoundTimeLeft"))
                for n in current_scene.find_children("*","Area3D",true,false):n.process_mode=Node.PROCESS_MODE_DISABLED
                for n in current_scene.find_children("*","AudioStreamPlayer",true,false):n.stop()
                for n in current_scene.find_children("*","AudioStreamPlayer3D",true,false):n.stop()
                for i in range(8):await process_frame
                current_scene.queue_free()
                for i in range(30):await process_frame
                quit(0 if good else 1)
                return
    print("[Banc] Délai dépassé ",net," libre=",checked," direct=",started," placement=",placed)
    quit(1)
func human(scene,seat):
    var p=scene.get_node("Joueur"+str(seat))
    return p.get("IsHuman") or p.get("RemoteHuman")
func check_binome(scene,timer,practice):
    for seat in range(4):
        var p=scene.get_node("Joueur"+str(seat))
        var bot=seat==1 or seat==3
        var absent=timer.call("IsAbsent",p)
        var parked=bot and practice
        var ghost=p.get("IsGhost")
        var y=p.get("HeadPos").y
        if human(scene,seat)==bot or absent!=parked or ghost!=parked or (y < -4.)!=parked or (parked and p.get("HeldBall")!=null):
            print("[Binome] ",net," siège ",seat," libre=",practice," humain=",human(scene,seat),
                " absent=",absent," fantôme=",ghost," hauteur=",y," balle=",p.get("HeldBall")!=null)
            return false
    return true
func shot(name):
    if target!="" and OS.get_environment("HALLE_SHOOT")==net:
        await RenderingServer.frame_post_draw
        root.get_texture().get_image().save_png(target+"/"+net+"-"+name+".png")

func close_up(scene):
    # Caméra de contrôle de l'animation du filet, sur le banc uniquement.
    var before=root.get_camera_3d()
    var camera=Camera3D.new()
    camera.fov=43.
    scene.add_child(camera)
    camera.global_position=Vector3(4.22,3.55,1.58)
    camera.look_at(Vector3(6.76,3.18,0),Vector3.UP)
    camera.make_current()
    for i in range(5):await process_frame
    await shot("filet")
    if is_instance_valid(before):before.make_current()
    camera.queue_free()

func pose(scene):
    var origin=scene.get_node("VrRig/XROrigin3D")
    var cam=origin.get_node("XRCamera3D")
    cam.fov=88.
    var right=origin.get_node("ManetteDroite")
    var left=origin.get_node("ManetteGauche")
    var lean=0.
    cam.position=Vector3.ZERO+Vector3.UP*1.65
    cam.rotation=Vector3(-.092,lean,0)
    var front=Basis(Vector3.UP,lean)
    left.position=cam.position+front*Vector3(-.295,-.58,-.32)
    left.rotation=Vector3(-.43,lean-.14,0.)
    right.position=cam.position+front*Vector3(.32,-.54,-.54)
    right.rotation=Vector3(-.35,lean-.11,0.)

# Le geste réel traverse les deux manettes simulées, la salle et le filet.
func aim(scene,t):
    var origin=scene.get_node("VrRig/XROrigin3D")
    var cam=origin.get_node("XRCamera3D")
    cam.look_at(Vector3(6.66,3.05,0),Vector3.UP)
    var h=scene.get_node("Joueur0").get("HeldHand")
    var move=smoothstep(.71,.91,t)
    for i in [0,1]:
        var hand=origin.get_node("ManetteDroite" if i==1 else "ManetteGauche")
        var pos=Vector3(.32 if i==1 else -.32,-.4,-.23)
        if h==i:pos+=Vector3(0,.24,-.523)*move
        hand.position=cam.position+Basis(Vector3.UP,cam.rotation.y)*pos
        hand.rotation=Vector3(-.19,cam.rotation.y,0)
        hand.get_node("Main").set("SimTrigger",1. if i==h and t<.858 else 0.)
        hand.get_node("Main").set("SimGrip",1. if t>.21 and t<1.08 else 0.)
