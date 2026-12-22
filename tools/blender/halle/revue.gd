extends SceneTree
# Étude reproductible des modèles importés dans le moteur, sans toucher à la partie réseau.
var target=OS.get_environment("HALLE_REVIEW")
var cam:Camera3D
var mat=preload("res://shaders/halle.gdshader")
func _initialize():
    call_deferred("go")
func snap(tag,pos,goal,fov):
    cam.global_position=pos
    cam.look_at(goal)
    cam.fov=fov
    for i in range(3):await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(target+"/"+tag+".png")
func pose(sk,bone,x,y,z):
    var i=sk.find_bone(bone)
    var b=sk.get_bone_global_rest(i).basis
    sk.set_bone_pose_rotation(i,sk.get_bone_pose_rotation(i)*Quaternion(b.inverse()*Basis.from_euler(Vector3(x,y,z))*b))
func athlete(side):
    var player=load("res://assets/models/halle/"+("relais" if side<0 else "sillage")+("-vr" if OS.get_environment("HALLE_LOD")=="mobile" else "-pc")+".glb").instantiate()
    root.add_child(player)
    player.position=Vector3(1.13*side,-.007,0.12*side)
    player.rotation.y=PI-side*0.68
    var m=ShaderMaterial.new()
    m.shader=mat
    m.set_shader_parameter("suit",true)
    m.set_shader_parameter("patine",load("res://assets/models/halle/patine.png"))
    m.set_shader_parameter("club",Color("ed470f" if side<0 else "1744cc"))
    m.set_shader_parameter("dossards",load("res://assets/models/halle/dossards.png"))
    for n in player.find_children("*","MeshInstance3D",true,false):n.material_override=m
    var sk=player.find_children("*","Skeleton3D",true,false)[0]
    for i in [-1,1]:
        var suffix="_l" if i<0 else "_r"
        pose(sk,"thigh"+suffix,i*.042,0,i*.128)
        pose(sk,"foot"+suffix,-i*.042,-i*.084,-i*.128)
        pose(sk,"upperarm"+suffix,-.2,0,i*.255)
        pose(sk,"lowerarm"+suffix,.61 if side!=i else .39,0,0)
    pose(sk,"Head",.012,side*.19,0)
    var shadow=MeshInstance3D.new()
    shadow.mesh=PlaneMesh.new()
    shadow.mesh.size=Vector2(1.06,.79)
    player.add_child(shadow)
    shadow.position.y=.036
    shadow.material_override=ShaderMaterial.new()
    shadow.material_override.shader=load("res://shaders/appui.gdshader")
    for suffix in ["_l","_r"]:
        var f=sk.get_bone_global_pose(sk.find_bone("foot"+suffix))
        var mark=MeshInstance3D.new()
        mark.mesh=PlaneMesh.new()
        mark.mesh.size=Vector2(.237,.427)
        player.add_child(mark)
        mark.position=f.origin+f.basis.y*.064
        mark.position.y=.012
        mark.rotation.y=atan2(-f.basis.y.x,-f.basis.y.z)
        mark.material_override=ShaderMaterial.new()
        mark.material_override.shader=load("res://shaders/appui.gdshader")
        mark.material_override.set_shader_parameter("sole",true)
    return player
func shoe_shot(tag,body,side):
    var sk=body.find_children("*","Skeleton3D",true,false)[0]
    var foot=sk.global_transform*sk.get_bone_global_pose(sk.find_bone("foot_r" if side==1 else "foot_l"))
    var middle=foot.origin+foot.basis.y*.062
    middle.y=.072
    var offset=foot.basis.x*side*.405+foot.basis.y*.214+Vector3.UP*.131
    await snap(tag,middle+offset,middle,31)
func reset_points():
    for n in current_scene.find_children("Souris","",true,false):
        n.process_mode=Node.PROCESS_MODE_DISABLED
    for n in current_scene.find_children("*","Area3D",true,false):
        if n.has_method("Hover"):n.call("Hover",false)
func go():
    change_scene_to_file("res://scenes/Main.tscn")
    for i in range(15):await process_frame
    reset_points()
    for i in range(15):await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(target+"/Lobby.png")
    var play_button=current_scene.get_node("Showcase/Menu/Bouton_match")
    play_button.call("Hover",true)
    for i in range(15):await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(target+"/Focus.png")
    play_button.call("Hover",false)
    current_scene.get_node("Showcase/Menu/Bouton_options").call("Press")
    for i in range(6):await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(target+"/Reglages.png")
    current_scene.get_node("Showcase/Menu/Bouton_retour").call("Press")
    current_scene.get_node("Showcase/Menu/Bouton_salle").call("Press")
    for i in range(3):await process_frame
    current_scene.get_node("Showcase/Menu/Salle/Saisir IP").call("Press")
    for i in range(3):await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(target+"/Salle.png")
    current_scene.get_node("Showcase/Menu/Salle/Retour").call("Press")
    current_scene.get_node("Showcase/Menu/Bouton_match").call("Press")
    for i in range(48):await process_frame
    var pause_menu=current_scene.find_child("MenuPause",true,false)
    if pause_menu:
        pause_menu.get_parent().call("Toggle")
        reset_points()
        for i in range(5):await process_frame
        await RenderingServer.frame_post_draw
        root.get_texture().get_image().save_png(target+"/Pause.png")
        pause_menu.call("SetHelp",true)
        for i in range(4):await process_frame
        await RenderingServer.frame_post_draw
        root.get_texture().get_image().save_png(target+"/Commandes.png")
        pause_menu.call("SetHelp",false)
        pause_menu.get_parent().call("Toggle")
    current_scene.process_mode=Node.PROCESS_MODE_DISABLED
    for n in current_scene.find_children("*","CanvasLayer",true,false):n.visible=false
    for n in current_scene.find_children("*","Control",true,false):n.visible=false
    for n in current_scene.find_children("*","Label3D",true,false):
        if n.get_parent().name=="Tableau":continue
        if not n.text in ["A","B","10","TROYES","T R O Y E S","HALLE","HALLE 10","01","02"]:n.visible=false
    for i in range(4):current_scene.get_node("Joueur"+str(i)).visible=false
    cam=Camera3D.new()
    root.add_child(cam)
    cam.make_current()
    await snap("Terrain",Vector3(0,2.4,3.69),Vector3(0,2.62,-5.7),74)
    await snap("Poste",Vector3(-5.92,1.64,-2.14),Vector3(1.86,1.56,0),76)
    await snap("Large",Vector3(-1.35,5.2,6.89),Vector3(0,.68,0),77)
    var orange=athlete(-1)
    var bleu=athlete(1)
    await snap("Duo",Vector3(0,.81,2.126),Vector3(0,.941,0),61)
    await shoe_shot("Semelle",orange,1)
    await shoe_shot("Course",bleu,-1)
    await snap("Relais",Vector3(-1.14,1.45,1.33),Vector3(-1.13,1.29,-.12),47)
    await snap("Sillage",Vector3(1.14,1.41,1.59),Vector3(1.13,1.25,.12),49)
    await snap("Dos",Vector3(-.05,1.02,-2.02),Vector3(0,1.02,0),61)
    orange.queue_free()
    bleu.queue_free()
    var demo=load("res://scripts/Room/HalleWarmup.cs").new()
    root.add_child(demo)
    for i in range(165):
        await process_frame
        if i==46:
            demo.process_mode=Node.PROCESS_MODE_DISABLED
            var holder=demo.find_children("*","MeshInstance3D",true,false).filter(func(n): return n.material_override is ShaderMaterial and n.material_override.shader.resource_path.ends_with("/balle.gdshader"))[0]
            var middle=holder.global_position
            cam.make_current()
            await snap("Prise",middle+Vector3(.286,.114,.325),middle+Vector3(-.023,-.024,0),37)
            await snap("Doigts",middle+Vector3(.316,-.111,-.266),middle+Vector3(-.023,-.03,0),36)
            await snap("Contact",middle+Vector3(-.194,-.174,.271),middle+Vector3(-.023,-.036,0),42)
            demo.find_children("*","Camera3D",true,false)[0].make_current()
            demo.process_mode=Node.PROCESS_MODE_INHERIT
        if i in [31,105,149]:
            await RenderingServer.frame_post_draw
            root.get_texture().get_image().save_png(target+"/Passe"+str(i)+".png")
    demo.queue_free()
    cam.queue_free()
    # Let the dummy audio driver drain its last buffer before disposing the scene.
    for n in current_scene.find_children("*","AudioStreamPlayer",true,false):n.stop()
    for n in current_scene.find_children("*","AudioStreamPlayer3D",true,false):n.stop()
    for i in range(6):await process_frame
    current_scene.queue_free()
    for i in range(18):await process_frame
    quit()
