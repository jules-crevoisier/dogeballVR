extends SceneTree
# Banc local. Aucun casque requis, aucune écriture des scores ou des balles.
# Déplace les capteurs virtuels de la tête et des deux mains. Le bouton A passe
# par le tracker XR, sans appeler PassToMate, Advance, Win ou les actions du jeu.
var out=OS.get_environment("HALLE_REVIEW")
var last=-1
var caught=-1.
var step_count=0
var passed=0
var completed=false
var eye
var grip
var spare
var tracker
var dt=1./72.
var scene
var human
var cam_time=0.
var height=1.695
var detailed=false
var steady=Vector3(.32,-.53,-.34)
var free=Vector3(-.32,-.51,-.34)
var hi=Vector3(.281,-.163,-.424)
func _initialize():
    call_deferred("go")
func go():
    var flags=OS.get_cmdline_user_args()
    if !OS.has_feature("editor") or !flags.has("--pc") or !flags.has("--pose-test") or flags.has("--host"):
        quit(2)
        return
    tracker=XRControllerTracker.new()
    tracker.type=XRServer.TRACKER_CONTROLLER
    tracker.name="right_hand"
    tracker.set_input("ax_button",false)
    XRServer.add_tracker(tracker)
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(5):await physics_frame
    scene=current_scene
    var origin=scene.get_node("VrRig/XROrigin3D")
    human=scene.get_node("Joueur0")
    eye=origin.get_node("XRCamera3D")
    eye.fov=85.
    grip=origin.get_node("ManetteDroite")
    spare=origin.get_node("ManetteGauche")
    detailed=flags.has("--lecon")
    if flags.has("--assis"):height=1.14
    for j in range(75):
        drive(-1,0.)
        await physics_frame
    if flags.has("--apres-finale"):
        scene.get_node("Showcase/Menu/Bouton_match").call("Press")
        for j in range(405):
            drive(-1,0.)
            await physics_frame
        var referee=scene.get_node("Match")
        referee.set("Phase",8)
        scene.get_node("Showcase").call("OpenMenu")
        scene.get_node("Joueur2").set("Position",5)
        scene.get_node("Joueur2").set("Hearts",0)
        if referee.get("Phase")!=8 or scene.get_node("Joueur2").get("Position")!=5:
            push_error("État de finale non reproduit")
            quit(2)
            return
        print("[Atelier] avant ",referee.get("Phase"))
        for j in range(12):await physics_frame
    scene.get_node("Showcase/Menu/Bouton_tuto").call("Press")
    print("[Atelier] phase ",scene.get_node("Match").get("Phase")," yeux ",human.get("Head").origin.y)
    var label=""
    var tick=0
    var length=0
    for i in range(3920):
        await physics_frame
        var lesson=scene.get_node_or_null("Showcase/Tuto")
        if not lesson:
            completed=last==7 and step_count==8 and (passed&254)==254
            break
        var step=lesson.get("Step")
        var hint=lesson.get_node("Guide/Consigne").text
        var sig=lesson.get_node("Guide/Signal").text
        if sig=="RÉUSSI":passed|=1<<step
        if last!=step:
            last=step
            caught=-1.
            tick=0
            step_count+=1
        if tick>(975 if detailed else 456):break
        var t=tick*dt
        if sig in ["MAINTENANT","FRAPPE"] and caught<0.:caught=t
        if label!=hint+sig:
            label=hint+sig
            print("[Atelier] ",i," ",step+1," +",tick," ",hint," / ",sig)
        drive(step,t)
        if not out.is_empty() and (tick in [15,56,85,110,126,147,153,163,168,174,181,189,207,214,220,224] or (caught>=0. and roundi((t-caught)/dt) in [5,11,19,32,55,76])):
            await RenderingServer.frame_post_draw
            root.get_texture().get_image().save_png(out+"/VR"+str(step+1)+"-"+str(tick)+".png")
        tick+=1
        length=i
    for j in range(221 if detailed else 72):
        drive(-1,0.)
        await physics_frame
    completed=completed and scene.get_node_or_null("Showcase/Menu")!=null
    print("[Atelier] Résultat ",step_count,"/8 retour=",completed," fin=",length+80)
    scene.process_mode=Node.PROCESS_MODE_DISABLED
    for n in scene.find_children("*","Area3D",true,false):n.monitoring=false
    for n in scene.find_children("*","AudioStreamPlayer",true,false):n.stop()
    for n in scene.find_children("*","AudioStreamPlayer3D",true,false):n.stop()
    for j in range(26):
        await process_frame
        OS.delay_msec(10)
    XRServer.remove_tracker(tracker)
    scene.queue_free()
    for j in range(24):
        await process_frame
        OS.delay_msec(10)
    quit(0 if completed else 1)

func b(a,z,t):return smoothstep(a,z,t)
func move(n,left,p,r,value):
    var offset=Vector3(.09 if left else -.09,-.065,.085)
    n.transform=Transform3D(Basis.from_euler(r),eye.position+p-Basis.from_euler(r)*offset)
    n.get_node("Main").set("SimTrigger",1. if value else 0.)
    n.get_node("Main").set("SimGrip",0.)
func drive(step,t):
    # La démonstration laisse la voix terminer les consignes avant chaque geste.
    if step==7 and detailed:
        if t<1.87:t=t/1.87*.84
        elif t<4.39:t=lerpf(.84,1.49,(t-1.87)/2.52)
        elif t<6.76:t=lerpf(1.50,1.91,(t-4.39)/2.37)
        elif t<7.42:t=lerpf(1.91,2.48,(t-6.76)/.66)
        elif t<8.53:t=lerpf(2.48,2.61,(t-7.42)/1.11)
        else:t=t-8.53+2.61
    var need=step in [0,5,6,7]
    var wait=1.35 if step==0 else .84
    var grab=b(wait-.54,wait,t) if need else (1. if step==1 else 0.)
    var hold=b(wait,wait+.46,t) if need else 0.
    var hand=steady.lerp(Vector3(.05,-.288,-.58),grab).lerp(hi,hold)
    var other=free
    var right=need and t>=wait
    var left=false
    var button=false
    var spin=0.
    var pitch=-.025-.113*grab*(1.-hold)
    var arm=0.
    var u=t-caught if caught>=0 else -1.
    if step==1:hold=b(0.,.48,t)
    if step in [2,3]:
        hand=steady.lerp(Vector3(.076,-.355,-.4),b(.28,1.3,t))
        right=u>.097
        if step==3:
            hand=hand.lerp(hi,b(.33,.56,u))
    if step in [1,3,7]:
        var start=1.39 if step==1 else (2.12 if step==7 else .36)
        var v=(u if step==3 else t)-start
        if step==1:hand=hand.lerp(hi,hold)
        if step==7:spin=-.57*(b(-.21,.36,v)-b(.5,.94,v))
        var draw=b(-.015,.375,v)
        var hit=b(.57,.82,v)
        var finish=b(.82,1.08,v)
        hand=hand.lerp(Vector3(.34,-.053,.055),draw).lerp(Vector3(.087,-.19,-.7),hit).lerp(Vector3(-.16,-.424,-.51),finish)
        other=free.lerp(Vector3(-.25,-.28,-.48),draw-hit)
        arm=draw-hit*.91
        if step==1:right=true
        right=right and v<.762
        var lower=b(1.09,1.51,v)
        hand=hand.lerp(steady,lower)
    elif step==4:
        hand=steady.lerp(Vector3(.175,-.36,-.18),b(.4,1.5,t))
        hand=hand.lerp(Vector3(.023,-.34,-.684),b(.048,.22,u)).lerp(steady,b(.37,.95,u))
    elif step==5:
        var close=b(1.44,1.93,t)
        hand=hand.lerp(Vector3(.081,-.273,-.46),close).lerp(steady,b(2.46,2.95,t))
        other=other.lerp(Vector3(-.084,-.266,-.47),close).lerp(Vector3(-.23,-.218,-.467),b(2.39,2.91,t))
        left=t>2.07
        right=right and t<2.39
    elif step==6:
        button=t>2.0 and t<2.23
        hand=hand.lerp(Vector3(.14,-.27,-.55),b(1.77,2.19,t)).lerp(steady,b(2.46,2.85,t))
        right=right and t<2.38
    elif step==2:
        hand=hand.lerp(hi,b(.34,.8,u))
    cam_time+=dt
    eye.position=Vector3(0.,height+.002*sin(cam_time*3.),0.)
    eye.rotation=Vector3(pitch,-spin,0.)
    move(grip,false,hand,Vector3(-.23+.46*grab+.35*arm,-.18,-.21),right)
    move(spare,true,other,Vector3(-.26,.14,.18),left)
    if step==7 and t>1.49 and t<3.19:grip.get_node("Main").set("SimGrip",1.)
    tracker.set_input("ax_button",button)
