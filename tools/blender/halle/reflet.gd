extends SceneTree
# Quatre vues de la halle à hauteur de joueur pour les reflets flous du sol.
func _initialize():
    call_deferred("go")
func go():
    change_scene_to_file("res://scenes/Main.tscn")
    for i in range(25):await process_frame
    for kind in ["Node3D","Control","CanvasLayer"]:
        for n in current_scene.find_children("*",kind,true,false):n.visible=false
    var shell=load("res://assets/models/halle/verriere.glb").instantiate()
    root.add_child(shell)
    var m=ShaderMaterial.new()
    m.shader=load("res://shaders/quai.gdshader")
    m.set_shader_parameter("patine",load("res://assets/models/halle/patine.png"))
    for n in shell.find_children("*","MeshInstance3D",true,false):n.material_override=m
    var cam=Camera3D.new()
    root.add_child(cam)
    cam.make_current()
    cam.position=Vector3.UP
    cam.fov=90
    var atlas=Image.create(1280,1280,false,Image.FORMAT_RGB8)
    for k in range(4):
        cam.look_at(cam.position+[Vector3.FORWARD,Vector3.BACK,Vector3.LEFT,Vector3.RIGHT][k])
        for i in range(6):await process_frame
        await RenderingServer.frame_post_draw
        var f=root.get_texture().get_image()
        if f.get_size()!=Vector2i(640,640):
            push_error("Il faut une fenêtre de 640 x 640")
            quit(2)
            return
        f.convert(Image.FORMAT_RGB8)
        atlas.blit_rect(f,Rect2i(0,0,640,640),Vector2i(k%2,k/2)*640)
    quit(atlas.save_png("res://assets/models/halle/reflet.png"))
