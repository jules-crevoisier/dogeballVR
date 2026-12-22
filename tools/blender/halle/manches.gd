extends SceneTree
# Partie reproductible, strictement locale. Les casques passent par le pilote VR
# normal. Les touches sont provoquées pour tester les transitions de score.
# Les tirs et leur physique sont testés indépendamment dans salle.gd.
var target=OS.get_environment("HALLE_REVIEW")
var mine=-1
var net=""
var boot=0
func _initialize():
    call_deferred("go")
var snapshots={}
var reached=[]
var done={}
var seen_round=0
var reset=false
var on_deck=false
var dropped=false
var shot
func go():
    var flags=OS.get_cmdline_user_args()
    var host=flags.has("--host")
    if !flags.has("--room-test") or flags.has("--lan") or (!host and !flags.has("--join=127.0.0.1")):
        quit(2)
        return
    boot=Time.get_ticks_msec()
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(10):await process_frame
    var prev=-1
    while Time.get_ticks_msec()-boot<97000:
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
                net="Quest"+str(mine)
            print("[Banc] ",net," en place")
        var ph=timer.get("Phase")
        var now=timer.get("PhaseTime")
        var round_id=timer.get("Round")
        var user=scene.get_node("Joueur0")
        var view=scene.get_node("Joueur2")
        if ph!=prev:
            print("[Banc] ",net," ",Time.get_ticks_msec()-boot," manche=",round_id," phase=",ph," KO=",timer.get("RoundKo")," score=",timer.get("RoundsWon")," étage=",user.get("Level")," ",view.get("Level"))
            prev=ph
            if ph in [3,4,6,7,8] and !(round_id*10+ph in reached):reached.append(round_id*10+ph)
            if ph==6:
                seen_round=round_id
                if user.get("Level")==1:on_deck=true
            if ph==3 and round_id==2 and user.get("Level")==0:dropped=true
            if ph==3 and round_id==1 and seen_round>=2:reset=true
        if !host:
            pose(scene,round_id,ph,now)
        elif ph==4 and !reset:
            if !done.has(round_id):done[round_id]=0
            var k=done[round_id]
            var at=[1.58,4.16,7.36]
            if k<3 and now>=at[k]:
                var victim=scene.get_node("Joueur"+str(3 if k==1 else 2))
                var killer=scene.get_node("Joueur0")
                if !is_instance_valid(shot):
                    for i in range(4):
                        shot=scene.get_node("Joueur"+str(i)).get("HeldBall")
                        if is_instance_valid(shot):break
                # Respecter la récupération après chaque impact. Une seule
                # touche par passe du banc et un K.O. réel pour changer de cible.
                if timer.get("RoundKo")[0]>k:
                    done[round_id]+=1
                elif is_instance_valid(shot) and victim.get("Touchable") and victim.get("Hearts")>0:
                    victim.call("TakeHit",shot,killer,victim.get("HeadPos")+Vector3.DOWN*.3)
                    if timer.get("RoundKo")[0]>k:done[round_id]+=1
        var id=round_id*100+10*ph+floori(now)
        if target!="" and OS.get_environment("HALLE_SHOOT")==net and now>.22 and !snapshots.has(id) and id in [130,131,132,142,144,146,160,161,163,170,171,173,175,177,230,242,260,280,282]:
            await RenderingServer.frame_post_draw
            snapshots[id]=root.get_texture().get_image()
        if reset and ph==4 and now>(1.1 if host else .50):
            var good=reached==[13,14,16,17,23,24,26,28] and on_deck and dropped
            print("[Banc] ",net," ", "OK" if good else "ECHEC"," phases=",reached," montée=",on_deck," descente=",dropped," relance=",reset)
            current_scene.queue_free()
            for i in range(10):await process_frame
            for id2 in snapshots:
                snapshots[id2].save_png(target+"/"+net+"-"+str(id2)+".png")
            quit(0 if good else 1)
            return
    print("[Banc] Délai dépassé ",net)
    quit(1)
func pose(scene,round_id,ph,now):
    var origin=scene.get_node("VrRig/XROrigin3D")
    var cam=origin.get_node("XRCamera3D")
    cam.fov=88.
    var right=origin.get_node("ManetteDroite")
    var left=origin.get_node("ManetteGauche")
    var anchor=Vector3.ZERO
    var lean=0.
    if mine==0 and round_id==1 and !reset and ((ph==4 and now>1.82) or ph==6 or ph==7 and now<4.2):
        var pad=Vector3(-4.63,0,2.42)
        var at=pad if ph==4 and now<2.82 or ph==7 and now>2.9 else Vector3(-2.31,0,2.31)
        anchor=origin.global_transform.affine_inverse()*(at+Vector3.UP*origin.global_position.y)
        anchor.y=0.
        lean=.67
    cam.position=anchor+Vector3.UP*1.65
    cam.rotation=Vector3(-.092,lean,0)
    var front=Basis(Vector3.UP,lean)
    left.position=cam.position+front*Vector3(-.295,-.58,-.32)
    left.rotation=Vector3(-.43,lean-.14,0.)
    right.position=cam.position+front*Vector3(.32,-.54,-.54)
    right.rotation=Vector3(-.35,lean-.11,0.)
