extends SceneTree
# Simule les poses et les axes d'une paire de manettes dans le tracker XR.
# Ne touche ni aux objets du jeu ni aux étapes. Le pointeur est volontairement
# différent de la paume. Le pilote lit les entrées comme sur le casque.
var folder=OS.get_environment("HALLE_REVIEW")
var l
var r
var scene
var rig
var head
var right
var left
var human
var seen=0
var ok=true
var passed=false
var ran=false
var gap=0.
var alignment=0.
var launch=0.
var curves=0
var bent=false
var frames=0
var start=Vector3(.326,.924,-.265)
var goal=Vector3.ZERO
var sign=1.
var movie=false
var slow=false
func _initialize():
    call_deferred("go")
func setup(name):
    var tracker=XRControllerTracker.new()
    tracker.type=XRServer.TRACKER_CONTROLLER
    tracker.name=name
    XRServer.add_tracker(tracker)
    return tracker
func move(tracker,aim,palm,trigger,grip,present=true):
    tracker.set_pose("aim",aim,Vector3.ZERO,Vector3.ZERO,2)
    tracker.set_pose("grip",palm.translated_local(Vector3(-.019 if tracker==r else .019,0.,0.)),Vector3.ZERO,Vector3.ZERO,2)
    if present:tracker.set_pose("palm_pose",palm,Vector3.ZERO,Vector3.ZERO,2)
    else:tracker.invalidate_pose("palm_pose")
    tracker.set_input("trigger",1. if trigger else 0.)
    tracker.set_input("grip",1. if grip else 0.)
func check(cond,label):
    if !cond:
        print("[Entrées] ÉCHEC ",label)
        ok=false
    else:print("[Entrées] OK ",label)
func snap(name):
    if folder.is_empty() or movie:return
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(folder+"/"+name+".png")
func inspect_hand(ctrl,ref,side):
    var mesh=ctrl.get_node("Main").find_children("*","Skeleton3D",true,false)[0]
    var bone=mesh.global_transform*mesh.get_bone_global_pose(mesh.find_bone("hand_r" if side==1 else "hand_l"))
    var measured=rig.global_transform*ref
    var surface=bone*Vector3(-.020*side,.055,.001)
    gap=maxf(gap,measured.origin.distance_to(surface))
    alignment=maxf(alignment,rad_to_deg(bone.basis.y.angle_to(-measured.basis.z)))
    frames+=1
func go():
    var flags=OS.get_cmdline_user_args()
    if !OS.has_feature("editor") or !flags.has("--pc") or !flags.has("--pose-test") or !flags.has("--capteurs") or flags.has("--host"):
        quit(2)
        return
    if flags.has("--gauche"):sign=-1.
    movie=flags.has("--film")
    slow=flags.has("--lecon")
    l=setup("left_hand")
    r=setup("right_hand")
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(5):await physics_frame
    scene=current_scene
    rig=scene.get_node("VrRig/XROrigin3D")
    head=rig.get_node("XRCamera3D")
    head.fov=83.
    right=rig.get_node("ManetteDroite")
    left=rig.get_node("ManetteGauche")
    human=scene.get_node("Joueur0")
    for j in range(240):
        head.position=Vector3(0,1.14,0)
        head.rotation.x=-.106
        var menu=scene.get_node_or_null("Showcase/Menu")
        var aim=Transform3D.IDENTITY
        if menu:
            var id="options" if j<96 else ("posture" if j<159 else "courbe")
            var key=menu.get_node("Bouton_"+id)
            goal=goal.lerp(rig.to_local(key.global_position),.17)
        aim=Transform3D(Basis.looking_at(goal-start,Vector3.UP),start)
        var tap=(j>=81 and j<88) or (j>=141 and j<149) or j>=213
        var palm=aim.translated_local(Vector3(.008,-.029,.041)).rotated_local(Vector3.RIGHT,.15)
        var off=Transform3D(Basis.from_euler(Vector3(-.16,.22,.33)),Vector3(-.273,.871,-.34))
        move(l,off,off,false,false)
        move(r,aim,palm,tap,false,j>34)
        await physics_frame
        if j>48 and j<200:
            inspect_hand(left,off,-1)
            inspect_hand(right,palm,1)
        if j==124:await snap("PositionAuto")
        if j==192:await snap("Acces")
        if j==231:
            var lesson=scene.get_node_or_null("Showcase/Tuto")
            check(lesson!=null and lesson.get("Step")==7,"rayon vers réglages et tir courbe")
            check(human.get("HeldBall")==null,"le clic du menu ne prend pas le ballon")
            check(abs(human.get("Head").origin.y-1.65)<.002,"hauteur assise au départ")
    var held
    var active=right if sign>0 else left
    var passive=left if sign>0 else right
    var track=r if sign>0 else l
    for j in range(970 if slow else 630):
        var t=j/72.
        var lesson=scene.get_node_or_null("Showcase/Tuto")
        if !is_instance_valid(lesson):
            ran=true
            break
        var moment=t
        if slow:
            # Temps de prise, bras, première pression du majeur puis pivot.
            if t<1.6:t=t/1.6*1.14
            elif t<4.2:t=lerpf(1.14,2.18,(t-1.6)/2.6)
            elif t<6.45:t=lerpf(2.19,2.56,(t-4.2)/2.25)
            elif t<7.25:t=lerpf(2.57,3.17,(t-6.45)/.8)
            elif t<8.19:t=lerpf(3.17,3.41,(t-7.25)/.94)
            elif t<8.76:t=lerpf(4.9,5.41,(t-8.19)/.57)
            else:t+=5.41-8.76
        var arm=smoothstep(.33,1.08,t)
        var up=smoothstep(1.34,2.1,t)
        var movement=smoothstep(5.41,5.83,t)
        var fall=smoothstep(6.12,6.85,t)
        var index=(moment>=1.6 and moment<9.05) if slow else t>=1.14 and t<5.7
        var middle=(t>=.21 and t<.69) or (t>=2.19 and t<3.51) or (t>=3.88 and t<6.12)
        if slow:middle=moment>=4.2 and moment<9.43
        var yaw=.38*(smoothstep(2.57,3.17,t)-smoothstep(3.47,3.78,t))+.565*(smoothstep(4.08,4.87,t)-smoothstep(5.01,5.52,t))
        head.position=Vector3(0,1.14,0)
        if slow:yaw=.565*(smoothstep(6.45,7.27,moment)-smoothstep(8.09,8.85,moment))
        head.rotation=Vector3(-.098-.173*arm+.209*up,-sign*yaw,0)
        var pos=Vector3(.285,-.39,-.32).lerp(Vector3(.115,-.34,-.55),arm)
        pos=pos.lerp(Vector3(.311,-.185,-.37),up).lerp(Vector3(.14,-.138,-.681),movement).lerp(Vector3(.273,-.46,-.32),fall)
        pos.x*=sign
        var hand=Transform3D(Basis.from_euler(Vector3(.087+.39*up-.7*movement,-sign*.17,-sign*(.09+.23*up))),head.position+pos)
        var ray=hand.translated_local(Vector3(0,.028,-.067)).rotated_local(Vector3.RIGHT,-.285)
        var off=Transform3D(Basis.from_euler(Vector3(-.24,.17*sign,.253*sign)),head.position+Vector3(-.284*sign,-.377,-.383))
        move(track,ray,hand,index,middle)
        move(l if track==r else r,off,off,false,false)
        await physics_frame
        inspect_hand(active,hand,sign)
        if !is_instance_valid(lesson) or lesson.is_queued_for_deletion():
            ran=true
            break
        var sig=lesson.get_node("Guide/Signal").text
        if sig=="RÉUSSI":passed=true
        if j==38:check(human.get("HeldBall")==null and !human.get("GuardOpen"),"majeur seul")
        if j==(164 if slow else 119):
            held=human.get("HeldBall")
            check(held!=null and human.get("HeldHand")==int(sign>0),"prise par l'index")
        if j==270 and !slow:check(human.get("HeldBall")==held and held!=null,"annulation au majeur")
        if is_instance_valid(held) and human.get("HeldBall")==null and !bent:
            launch=held.get("Bend")
            bent=true
            print("[Entrées] Départ ",j," arc ",launch)
        if j in [33,78,100,132,156,182,214,242,273,295,312,328,347,375,398,413,420,427,442]:
            await snap("Effet"+str(j))
    if slow:
        for tick in range(207):
            move(r,Transform3D(Basis.IDENTITY,start),Transform3D(Basis.IDENTITY,start),false,false)
            await physics_frame
    print("[Entrées] ",frames," mesures, paume ",snapped(gap*1000,.001)," mm, axe ",snapped(alignment,.001),"°")
    check(gap<.002 and alignment<.05 and frames>500,"poignet en face de la paume suivie")
    check(bent and sign*launch>.1,"arc choisi et départ à l'index")
    check(passed and ran and scene.has_node("Showcase/Menu"),"impact et retour au lobby")
    scene.process_mode=Node.PROCESS_MODE_DISABLED
    for n in scene.find_children("*","AudioStreamPlayer",true,false):n.stop()
    for n in scene.find_children("*","AudioStreamPlayer3D",true,false):n.stop()
    for j in range(20):
        await process_frame
        OS.delay_msec(10)
    XRServer.remove_tracker(l)
    XRServer.remove_tracker(r)
    scene.queue_free()
    for j in range(20):
        await process_frame
        OS.delay_msec(10)
    quit(0 if ok else 1)
