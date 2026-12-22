extends SceneTree
# Partie reproductible, strictement locale. Les casques passent par le pilote VR
# normal, les paquets de la salle et les collisions réelles du jeu.
var target=OS.get_environment("HALLE_REVIEW")
var mine=-1
var net=""
var start=-1
var size_ok=[false,false]
var errors=[0.,0.]
var checks=[0,0]
var effects=[0.,0.]
var lobbed=[false,false]
var skins=[-1,-1]
var tracked=[null,null]
var safe=[true,true]
var initial=[-1,-1]
var rising=-1.
var lefty=false
var physical=false
var images={}
var steps=[-1,-1]
var seen=[false,false]
var back=[false,false]
var duck=[false,false]
var snaps=[.09,.46,.74,.98,1.31,1.78,2.1,2.58,2.94,3.27,3.56,3.69,3.82,3.95,4.2,4.62,5.25,5.91,6.47,6.98]
var took=0
var boot=0
var last=-1
func _initialize():
    call_deferred("go")
func go():
    var flags=OS.get_cmdline_user_args()
    lefty=flags.has("--gaucher")
    physical=!flags.has("--salon")
    var host=flags.has("--host")
    if !flags.has("--room-test") or flags.has("--lan") or (!host and !flags.has("--join=127.0.0.1")):
        quit(2)
        return
    boot=Time.get_ticks_msec()
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(10):await process_frame
    while Time.get_ticks_msec()-boot<42000:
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
        if start<0 and timer.get("Phase")==4:
            start=Time.get_ticks_msec()
        var t=-1. if start<0 else (Time.get_ticks_msec()-start)*.001
        if !host:
            pose(scene,t)
        if t<0.:continue
        var status=""
        for index in range(2):
            var p=scene.get_node("Joueur"+str(index*2))
            var level=p.get("Level")
            var head=p.get("HeadPos")
            if initial[index]<0 and p.get("HeldBall")!=null:
                initial[index]=p.get("HeldHand")
            if t>.15 and t<1.6 and p.get("HeldBall")!=null:tracked[index]=p.get("HeldBall")
            if t>2.3 and t<3.36 and p.get("HeldBall")==null:safe[index]=false
            if is_instance_valid(tracked[index]):
                if tracked[index].get("IsLob"):lobbed[index]=true
                skins[index]=tracked[index].get("StudioIndex")
                var v=tracked[index].get("Bend")
                if v!=null and abs(v)>abs(effects[index]):effects[index]=v
            if level!=steps[index]:
                print("[Banc] ",snapped(t,.01)," f",index*2," étage ",level," tête ",head)
                steps[index]=level
            var typical=1.575 if index==0 else 1.81
            if t>.5 and t<6.45 and absf(p.get("StandingHeight")-typical)<.006:
                if t>1.91 and t<2.66:size_ok[index]=true
                if t>1.35 and t<4.64:
                    var avatar=p.get_node("Avatar")
                    var sk=avatar.find_children("*","Skeleton3D",true,false)[0]
                    var h=1-index
                    var wrist=sk.global_transform*sk.get_bone_global_pose(sk.find_bone("hand_r" if h==1 else "hand_l"))
                    # L'origine du gant doit toujours être à la même distance
                    # du point de contact, même juste après la libération.
                    var pad_centre=wrist*Vector3(-.11 if h==1 else .11,.077,.001)
                    var hand=p.call("HandPose",h)
                    var aim=hand.origin-hand.basis.z*.08
                    var gap=pad_centre.distance_to(aim)
                    if gap>maxf(.002,errors[index]+.001):
                        var shoulder=sk.global_transform*sk.get_bone_global_pose(sk.find_bone("upperarm_r" if h==1 else "upperarm_l"))
                        print("[Prise] ",index," t=",snapped(t,.01)," delta=",gap," m, épaule-poignet=",shoulder.origin.distance_to(wrist.origin)," m")
                    errors[index]=maxf(errors[index],gap)
                    checks[index]+=1
            if level==1 and head.y>3.9:seen[index]=true
            if seen[index] and level==1 and head.y>3. and head.y<3.51:duck[index]=true
            if seen[index] and level==0 and head.y<1.9:back[index]=true
            status+=str(" ",index*2," pos",p.get("Position")," ",head.snapped(Vector3.ONE*.01)," main",p.get("HandsState")," balle=",p.get("HeldBall")!=null)
        if floori(t*4)>last:
            last=floori(t*4)
            var gates=""
            for seat in [0,1,2,3]:
                var actor=scene.get_node("Joueur"+str(seat))
                if seat%2==0:
                    gates+=str(" ",seat," cabine=",actor.get("GateBusy"),"/",actor.get("GateLatched")," progression=",actor.get("GateCharge"))
                else:
                    gates+=str(" bot",seat," ",actor.get("HeadPos").snapped(Vector3.ONE*.01))
            print("[Suivi] ",snapped(t,.01),status,gates)
        if took<snaps.size() and t>=snaps[took]:
            if target!="" and OS.get_environment("HALLE_SHOOT")==net:
                await RenderingServer.frame_post_draw
                images[took]=root.get_texture().get_image()
            took+=1
        if t>(8.25 if host else 7.68):
            var curves=effects[0]>.4 and effects[1]<-.4
            if flags.has("--test-lob"):
                curves=lobbed[0] and !lobbed[1] and effects[1]>.4
            print("[Prises] ",net," lob=",lobbed," modèles=",skins)
            var good=(initial[0]+initial[1]==1) and skins==[0,1] and curves and !safe.has(false) and !seen.has(false) and !duck.has(false) and !back.has(false)
            print("[Mesures] ",net," taille=",size_ok," échantillons=",checks," écart maximal de prise J1 / J2 (m)=",errors)
            good=good and !size_ok.has(false) and checks.min()>25 and errors.max()<.002
            print("[Banc] ",net," ", "OK" if good else "ECHEC"," montée=",seen," flexion=",duck," descente=",back," index sans tir=",safe," courbes=",effects," service=",initial," grand=",physical)
            for n in current_scene.find_children("*","Area3D",true,false):n.process_mode=Node.PROCESS_MODE_DISABLED
            for n in current_scene.find_children("*","AudioStreamPlayer",true,false):n.stop()
            for n in current_scene.find_children("*","AudioStreamPlayer3D",true,false):n.stop()
            for i in range(8):await process_frame
            current_scene.queue_free()
            for i in range(25):await process_frame
            for id in images:
                images[id].save_png(target+"/"+net+"-"+str(id)+".png")
            quit(0 if good else 1)
            return
    print("[Banc] Délai dépassé ",net)
    quit(1)
func pose(scene,t):
    var rig=scene.get_node("VrRig")
    var origin=rig.get_node("XROrigin3D")
    var cam=origin.get_node("XRCamera3D")
    cam.fov=88.
    var right=origin.get_node("ManetteDroite")
    var left=origin.get_node("ManetteGauche")
    if lefty:
        var temp=right
        right=left
        left=temp
    var hand=right.get_node("Main")
    var p=scene.get("Human")
    var dir=1. if mine==0 else -1.
    var low=smoothstep(1.46,1.91,t)-smoothstep(2.16,2.68,t)
    var h=(1.575 if mine==0 else 1.81)-(.70 if mine==0 else .827)*low
    var pad=Vector3(-4.63,0,2.42)*dir
    var perch=Vector3(-2.31,0,2.31)*dir
    # Un Quest attend la confirmation de l'étage avant de changer de poste.
    # Les prises GPU et la régie n'avancent pas toutes à la même cadence.
    if p.get("Level")==1 and rising<0.:rising=maxf(.98,t+.035)
    var stop=0. if rising<0. else smoothstep(rising,rising+.45,t)-smoothstep(4.79,5.46,t)
    var loc=Vector3.ZERO
    if t>.27:
        loc=origin.global_transform.affine_inverse()*(pad.lerp(perch,stop)+Vector3.UP*origin.global_position.y)
        loc.y=0.
    var lean=.76*smoothstep(1.09,1.56,t)
    if physical and mine==2 and t>=0:lean+=PI
    var twist=.56*dir*(smoothstep(2.95,3.40,t)-smoothstep(3.76,4.22,t))
    var grip_only=OS.get_cmdline_user_args().has("--grip-only")
    if grip_only:twist=0.
    cam.position=loc+Vector3.UP*h
    cam.rotation=Vector3(-.092,lean-twist,0)
    var front=Basis(Vector3.UP,lean)
    left.position=cam.position+front*Vector3(.295 if lefty else -.295,-.58,-.32)
    left.rotation=Vector3(-.43,lean-.14,0.)
    if OS.get_cmdline_user_args().has("--test-lob"):
        left.position=cam.position+front*Vector3(.32 if lefty else -.32,-.205,-.51)
        left.rotation.z=3.1*smoothstep(1.7,3.55,t)
    var charge=smoothstep(2.5,2.89,t)
    var throw_action=smoothstep(3.53,3.74,t)
    var extend_end=smoothstep(3.82,4.42,t)
    var a=Vector3(.32,-.55,-.29).lerp(Vector3(.327,-.035,.112),charge)
    a=a.lerp(Vector3(.18,-.121,-.70),throw_action)
    a=a.lerp(Vector3(.29,-.61,-.32),extend_end)
    if lefty:a.x*=-1.
    right.position=cam.position+front*a
    right.rotation=Vector3(-.23+.6*charge-.78*throw_action,lean-.08,-twist)
    hand.set("SimTrigger",1. if t>.18 and t<3.695 else 0.)
    hand.set("SimGrip",1. if t>2.66 and t<(3.62 if grip_only else 3.93) else 0.)
    if OS.get_cmdline_user_args().has("--test-lob"):
        if lefty:hand.set("SimGrip",0.)
        left.get_node("Main").set("SimGrip",1. if t>2.68 and t<3.69 else 0.)
