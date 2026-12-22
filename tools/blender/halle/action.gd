extends SceneTree
# Étude du geste directement dans le moteur, sans enregistrer l'utilisateur.
# --pc --pose-test --mode=vitrine --salon --tribune [--gaucher] [--angle=...]
var dest=OS.get_environment("HALLE_REVIEW")
var angle="yeux"
var southpaw=false
var eye
var grip
var free
var runner
var rig
var our_ball
var rival
var origin
var scene
var observer
var clock
var step=0
var armed=false
var cast=false
var take=[.28,.6,.82,1.,1.4,1.66,1.95,2.25,2.57,2.89,3.2,3.43,3.65,3.71,3.74,3.77,3.8,3.85,3.92,4.,4.09,4.19,4.31,4.44,4.68,5.25]
var pad=Vector3(-4.63,0,2.42)
var post=Vector3(-2.31,0,2.31)
func _initialize():
    call_deferred("go")
func go():
    var flags=OS.get_cmdline_user_args()
    if !OS.has_feature("editor") or !flags.has("--pose-test") or !flags.has("--pc"):
        quit(2)
        return
    for s in flags:
        if s.begins_with("--angle="):angle=s.get_slice("=",1)
    southpaw=flags.has("--gaucher")
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(8):await process_frame
    scene=current_scene
    clock=scene.get_node("Match")
    runner=scene.get_node("Joueur0")
    rival=scene.get_node("Joueur2")
    # Le défenseur se déplace sur la tribune opposée, sans modifier le tir.
    rival.set_physics_process(false)
    rig=scene.get_node("VrRig")
    origin=rig.get_node("XROrigin3D")
    eye=origin.get_node("XRCamera3D")
    grip=origin.get_node("ManetteGauche" if southpaw else "ManetteDroite")
    free=origin.get_node("ManetteDroite" if southpaw else "ManetteGauche")
    eye.fov=83.
    if angle!="yeux":
        observer=Camera3D.new()
        root.add_child(observer)
        observer.make_current()
        rig.visible=false
        RenderingServer.frame_pre_draw.connect(prepare)
        for c in scene.find_children("*","CanvasLayer",true,false):c.visible=false
    var movie_mode=flags.has("--film")
    for j in range(890):
        await physics_frame
        var t=clock.get("PhaseTime")-(3. if clock.get("Phase")==3 else 0.)
        drive(t)
        if observer!=null:frame(t)
        if t>=.04 and !armed:
            our_ball=runner.get("HeldBall")
            armed=true
        if t>0 and !cast and is_instance_valid(our_ball) and runner.get("HeldBall")!=our_ball:
            cast=true
            print("[Geste] ",snapped(t,.001)," départ   vitesse ",snapped(our_ball.get("Velocity").length(),.01)," courbe ",our_ball.get("Bend")," cible ",our_ball.get("Target")," étage ",runner.get("Level")," / ",rival.get("Level"))
        if !movie_mode and step<take.size() and t>=take[step]:
            await RenderingServer.frame_post_draw
            print(step,"  ",snapped(t,.01)," prise ",runner.get("HeldBall")!=null," lock ",runner.get("LockTarget")," cible ",rival.get("Hearts")," moi ",runner.get("Hearts"))
            root.get_texture().get_image().save_png(dest+"/"+angle+str(step)+".png")
            step+=1
        if t>=6.15:break
    print("[Geste] ",angle," fin, départ ",cast," cible ",rival.get("Hearts")," moi ",runner.get("Hearts"))
    if observer!=null:
        RenderingServer.frame_pre_draw.disconnect(prepare)
        observer.queue_free()
    scene.queue_free()
    for j in range(12):
        await process_frame
        OS.delay_msec(9)
    quit(0 if cast else 1)

func b(a,z,t):return smoothstep(a,z,t)
func drive(t):
    var side=-1. if southpaw else 1.
    var low=b(1.37,1.86,t)-b(2.07,2.55,t)
    var h=1.681-.756*low
    var loc=Vector3.ZERO
    if t>.28:
        var w=pad if t<1.17 or t>5.09 else post
        loc=origin.global_transform.affine_inverse()*(w+Vector3.UP*origin.global_position.y)
        loc.y=0.
    var yaw=.785*b(.61,1.34,t)
    var spin=.575*side*(b(2.96,3.37,t)-b(3.43,3.83,t))
    var forward=Basis(Vector3.UP,yaw)
    var ready=b(2.3,2.73,t)
    var draw=b(2.66,3.31,t)
    var lead=b(3.34,3.64,t)
    var action=b(3.61,3.81,t)
    var finish=b(3.81,4.12,t)
    var down=b(4.05,4.75,t)
    var tilt=Vector3(.085*side*(draw-action),h-.058*draw+.057*lead-.043*action+.043*down,.08*draw-.228*action+.148*down)
    eye.position=loc+forward*tilt
    eye.rotation=Vector3(-.07-.14*low-.16*ready+.16*draw,-spin+yaw,-.035*(draw-action))
    var wrist=Vector3(.26*side,-.50,-.34)
    wrist=wrist.lerp(Vector3(.24*side,-.22,-.51),ready)
    wrist=wrist.lerp(Vector3(.36*side,-.071,.11),draw)
    wrist=wrist.lerp(Vector3(.407*side,.082,.022),lead)
    wrist=wrist.lerp(Vector3(.092*side,-.076,-.645),action)
    wrist=wrist.lerp(Vector3(-.19*side,-.39,-.49),finish)
    wrist=wrist.lerp(Vector3(.262*side,-.61,-.27),down)
    grip.position=eye.position+forward*wrist
    grip.rotation=Vector3(-.23+.46*ready+.47*draw-.855*action-.44*finish+.24*down, yaw-.1*side+.24*side*finish, -.35*spin+.5*side*(action-down))
    var spare=Vector3(-.267*side,-.53,-.30)
    spare=spare.lerp(Vector3(-.24*side,-.22,-.56),ready)
    spare=spare.lerp(Vector3(-.304*side,-.59,-.163),action)
    spare=spare.lerp(Vector3(-.264*side,-.49,-.297),down)
    free.position=eye.position+forward*spare
    free.rotation=Vector3(-.42+.45*ready-.44*action,yaw-.14*side,.14*side)
    grip.get_node("Main").set("SimTrigger",1. if t>-.31 and t<3.755 else 0.)
    grip.get_node("Main").set("SimGrip",1. if t>2.66 and t<3.93 else 0.)
    var q=Vector3(5.9,0,2.2)
    if t>.26:q=-pad if t<1.15 or t>5.17 else -post
    if t>5.69 and rival.get("Level")==1:
        if rival.has_method("ChangeDeck"):rival.call("ChangeDeck",0,0.)
        else:
            rival.set("FloorY",0.)
            rival.set("Level",0)
    if t>.79 and t<5.68 and rival.get("Level")==0:
        if rival.has_method("ChangeDeck"):rival.call("ChangeDeck",1,2.45)
        else:
            rival.set("FloorY",2.45)
            rival.set("Level",1)
    q.y=rival.get("FloorY")
    var stance=Vector3.UP*(1.71-.35*(b(1.34,1.65,t)-b(1.75,2.23,t)))
    var pose=Basis.looking_at(Vector3(-1,0,1).normalized(),Vector3.UP)
    var tr=Transform3D(pose,q+stance)
    rival.call("SetPose",tr,tr.translated_local(Vector3(-.32,-.55,-.33)),tr.translated_local(Vector3(.33,-.44,-.38)),1./72.)
    rival.global_position=q
func prepare():
    if is_instance_valid(observer) and is_instance_valid(scene):
        observer.cull_mask=1048575
        scene.get_node("Pause").visible=false
        scene.get_node("Presentation/Montre").visible=false
func frame(t):
    observer.make_current()
    observer.cull_mask=1048575
    var feet=Vector3(-5.9,0,-2.2)
    if t>.28:feet=pad if t<1.17 or t>5.09 else post
    feet.y=runner.get("FloorY")
    var local=Basis.looking_at(Vector3(1.,0.,-1.).normalized(),Vector3.UP)
    var s=-1. if southpaw else 1.
    var cam=Vector3(2.38*s,1.19,-1.51)
    var at=Vector3(0,1.04,-.15)
    var angle_fov=43.
    if angle=="profil":
        cam=Vector3(2.98*s,1.16,-.13)
        at=Vector3(0,1.04,-.015)
        angle_fov=40.
    if angle=="dessus":
        cam=local.inverse()*(Vector3(-.51,10.65,.84)-feet)
        at=local.inverse()*(Vector3(0,3.76,0)-feet)
        angle_fov=59.
    if angle=="plan":
        cam=local.inverse()*(Vector3(-.08,6.1,5.69)-feet)
        at=local.inverse()*(Vector3(0,3.41,0)-feet)
        angle_fov=58.
    if t<1.17 or t>5.09:
        cam=local.inverse()*(Vector3(-5.3,7.14,6.85)-feet)
        at=local.inverse()*(Vector3(-2.2,1.71,.73)-feet)
        angle_fov=61.
    observer.fov=angle_fov
    observer.global_position=feet+local*cam
    observer.look_at(feet+local*at)
