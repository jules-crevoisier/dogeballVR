extends "res://tools/blender/halle/reprise.gd"
# Rejeu visuel facultatif, local et hors ligne. Relire le CSV confidentiel
# avec le vrai pilote VR. Aucune trajectoire de bras n'est appliquée à l'avatar.
var observer
var scene
var out=OS.get_environment("HALLE_REVIEW")
var movie=OS.get_cmdline_user_args().has("--film")
var draw_marks=OS.get_cmdline_user_args().has("--os")
var start=Vector3(-3.2,0,-1.7)
var layer
var sk
var period=0
var mark
class Marks extends Node2D:
    var player
    var bones
    var view
    var limb=1
    var ready_to_draw=false
    func _draw():
        if not ready_to_draw or !is_instance_valid(bones) or !is_instance_valid(view):return
        var px=get_viewport_rect().size.y/900.
        var suffix="_r" if limb==1 else "_l"
        var names=["upperarm","lowerarm","hand"]
        var joints=[]
        var dark=Color("111e2cde")
        var brass=Color("ffc750")
        var white=Color("fffbeb")
        for key in names:
            var bone=bones.get_bone_global_pose(bones.find_bone(key+suffix))
            var pos=view.unproject_position(bones.global_transform*bone.origin)
            joints.append(pos)
        for k in range(2):
            var a=joints[k]
            var b=joints[k+1]
            draw_line(a,b,dark,px*5.2,true)
            draw_line(a,b,white,px*2.35,true)
        for k in range(3):
            var x=joints[k]
            var c=brass if k==1 else white
            draw_circle(x,8.5*px,dark)
            draw_arc(x,7.3*px,0.,TAU,48,c,2.2*px,true)
            draw_circle(x,px*2.65,c)
func prep():
    if is_instance_valid(observer) and is_instance_valid(scene):
        observer.cull_mask=1048575
        scene.get_node("Pause").visible=false
        scene.get_node("Presentation/Montre").visible=false
func go():
    var flags=OS.get_cmdline_user_args()
    if !OS.has_feature("editor") or !flags.has("--pc") or !flags.has("--pose-test") or flags.has("--host") or !read_trace():
        quit(2)
        return
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(9):await physics_frame
    scene=current_scene
    origin=scene.get_node("VrRig/XROrigin3D")
    cam=origin.get_node("XRCamera3D")
    player=scene.get("Human")
    director=scene.get_node("Match")
    for key in ["ManetteGauche","ManetteDroite"]:
        controllers.append(origin.get_node(key))
        hands.append(controllers.back().get_node("Main"))
    for j in range(1,4):
        var q=scene.get_node("Joueur"+str(j))
        q.set_physics_process(false)
        q.visible=false
    observer=Camera3D.new()
    root.add_child(observer)
    observer.make_current()
    scene.get_node("VrRig").visible=false
    RenderingServer.frame_pre_draw.connect(prep)
    for c in scene.find_children("*","CanvasLayer",true,false):c.visible=false
    sk=player.get_node("Avatar").find_children("*","Skeleton3D",true,false)[0]
    layer=CanvasLayer.new()
    root.add_child(layer)
    mark=Marks.new()
    layer.add_child(mark)
    mark.view=observer
    mark.bones=sk
    HUD(false)
    prepare_height()
    for j in range(350):
        await physics_frame
        if director.get("Phase")==4: break
    if director.get("Phase")!=4:
        quit(4)
        return
    var used=0
    var no=0
    for k in indices:
        no+=1
        var line=data[k]
        var side=1 if line[1].contains("Right") else 0
        var stamp=line[0]
        if movie and no not in [1,3,5,7,9,14,15]:continue
        if flags.has("--court") and no not in [3,5,7,14]:continue
        var previous=player.get("HeldBall")
        if is_instance_valid(previous):previous.call("Despawn")
        var view=line[3]
        view.y=0.
        var yaw=Basis.looking_at(view.normalized(),Vector3.UP) if view.length()>.1 else Basis.IDENTITY
        var sign=1 if side==1 else -1
        var base=start+Vector3.UP*(line[2].y+lifted-.154)
        observer.global_position=base+yaw*Vector3(2.06*sign,.083,-1.322)
        observer.look_at(base+yaw*Vector3(.126*sign,0,-.196))
        observer.fov=47.
        mark.limb=side
        for j in range(16):
            pose(k,stamp-530)
            for hand in hands:
                hand.set("SimGrip",0.)
                hand.set("SimTrigger",0.)
            await physics_frame
        var ball=director.call("GiveBallInHand",player,0)
        if !is_instance_valid(ball):ball=player.get("HeldBall")
        if !is_instance_valid(ball):
            quit(5)
            return
        player.call("GiveBall",ball,side)
        var shot=false
        print("[Position] ",no," premiere=",Engine.get_frames_drawn())
        for tick in range(-38,32):
            pose(k,stamp+1000*dt*tick)
            HUD(true)
            await physics_frame
            if !shot and player.get("HeldBall")!=ball:
                shot=true
                print("[Capteurs] ",no," départ ",period+tick+38)
            if !movie and tick in [-36,-18,-8,0,9,19,29]:
                await RenderingServer.frame_post_draw
                root.get_texture().get_image().save_png(out+"/T"+str(no)+"-"+str(tick+38)+".png")
        print("[Capteurs] ",no," séquence ",period," ",period+69," tir=",shot)
        if is_instance_valid(ball):ball.call("Despawn")
        used+=1
        HUD(false)
        period+=86
    print("[Capteurs] Relecture ",used)
    RenderingServer.frame_pre_draw.disconnect(prep)
    for node in [layer,observer,scene]:
        if is_instance_valid(node):node.queue_free()
    for i in range(28):
        await process_frame
        OS.delay_msec(10)
    quit()
func HUD(on):
    mark.ready_to_draw=on and draw_marks
    mark.queue_redraw()
