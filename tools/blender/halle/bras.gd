extends "res://tools/blender/halle/reprise.gd"
# Relecture locale des poses mesurées. Aucun hôte, aucun joueur distant.
# Les os du bras sont résolus par AvatarBody.Refresh comme dans la régie.
func track_ball(row,identifier):
    for token in row[17].split("|",false):
        var fields=token.split(":")
        if fields.size()>=3 and fields[0]==identifier:return v(fields[2])
    return null

func go():
    var flags=OS.get_cmdline_user_args()
    var out=OS.get_environment("DOGEBALL_FRAMES")
    if !OS.has_feature("editor") or !flags.has("--pose-test") or !flags.has("--intercepteur") or flags.has("--host") or flags.has("--lan") or out.is_empty() or !read_trace():
        quit(2)
        return
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(12):await physics_frame
    var scene=current_scene
    player=scene.get("Human")
    if player==null:
        quit(3)
        return
    var avatar=player.get_node("Avatar")
    director=scene.get_node("Match")
    var ball=player.get("HeldBall")
    if !is_instance_valid(ball):ball=director.call("GiveBallInHand",player,0)
    if !is_instance_valid(ball):ball=player.get("HeldBall")
    if !is_instance_valid(ball):
        quit(4)
        return
    paused=true
    for layer in scene.find_children("*","CanvasLayer",true,false):layer.visible=false
    for key in ["Tableau","Annonces","Montre","Scores","BandeauScore"]:
        for n in scene.find_children(key,"Node3D",true,false):n.visible=false
    for j in range(1,4):scene.get_node("Joueur"+str(j)).visible=false
    var rig=scene.get_node_or_null("VrRig")
    if rig!=null:rig.visible=false
    var view=Camera3D.new()
    view.fov=39.
    view.cull_mask=1 | (1<<19)
    scene.add_child(view)
    view.make_current()
    var written=0
    var report=FileAccess.open(out.path_join("mesures.csv"),FileAccess.WRITE)
    report.store_line("clip,frame,lateral,height,front,temple,follow,arm,forearm")
    var bones=avatar.find_children("*","Skeleton3D",true,false)[0]
    var step=1./72.
    var label=Label.new()
    var layer=CanvasLayer.new()
    layer.layer=100
    scene.add_child(layer)
    layer.add_child(label)
    label.position=Vector2(35,root.size.y-59)
    label.add_theme_font_size_override("font_size",22)
    label.add_theme_constant_override("outline_size",6)
    label.add_theme_color_override("font_outline_color",Color(.025,.037,.06,.82))
    for requested in OS.get_environment("DOGEBALL_RELEASES").split(",",false):
        var k=-1
        for id in indices:
            if roundi(data[id][0])==int(requested):k=id
        if k<0:continue
        var ref=data[k]
        var side=1 if ref[1].contains("Right") else 0
        var forward=Vector3(ref[3].x,0,ref[3].z).normalized()
        var right=forward.cross(Vector3.UP)
        var foot=Vector3(0,0,.24)
        # Même décalage vertical que le mode assis 2 m pour une prise basse.
        var rise=1.65-ref[2].y if ref[2].y<1.27 else 0.
        var offset=foot-Vector3(ref[2].x,-rise,ref[2].z)
        var lateral=right*(1 if side else -1)
        var centre=foot+Vector3.UP*(ref[2].y+rise-.09)+forward*.115+lateral*.075
        view.global_position=centre+lateral*2.27+forward*.42+Vector3.UP*.19
        view.look_at(centre)
        player.set("StandingHeight",ref[2].y+rise)
        player.set("HeldHand",side)
        var pos=k
        for frame in range(-120,42):
            var ms=ref[0]+frame*step*1000.
            while pos>0 and data[pos][0]>ms:pos-=1
            while pos+1<data.size() and data[pos+1][0]<=ms:pos+=1
            var a=data[pos]
            var b=data[mini(pos+1,data.size()-1)]
            var w=clampf((ms-a[0])/maxf(.001,b[0]-a[0]),0,1)
            if !a[13] or !a[14] or a[10]==null or a[11]==null or a[12]==null:
                print("[Bras] Pose non suivie")
                quit(6)
                return
            var poses=[]
            for h in range(3):
                var c=2 if h==0 else h+3
                poses.append(Transform3D(Basis(a[10+h].slerp(b[10+h],w)),a[c].lerp(b[c],w)+offset))
            player.call("SetPose",poses[0],poses[1],poses[2],step)
            # La balle reste en prise tant que la trace du jeu l'indique.
            # Un relâchement du bouton ne prouve pas qu'un tir a eu lieu.
            var held=a[15]!="" and a[15]==ref[15]
            ball.visible=held
            player.set("HeldBall",ball if held else null)
            if held:
                var hand=poses[1+side]
                ball.global_position=hand.origin-hand.basis.z*.08
            elif ms>=ref[0] and ref[15]!="":
                var start=track_ball(a,ref[15])
                var end=track_ball(b,ref[15])
                if start!=null and end!=null:
                    ball.visible=true
                    ball.global_position=start.lerp(end,w)+offset
            avatar.call("Refresh",step)
            if frame< -90:continue
            var names=["upperarm","lowerarm","hand"]
            var measured=[]
            for joint in names:
                var bone_id=bones.find_bone(joint+("_r" if side else "_l"))
                measured.append(bones.global_transform*bones.get_bone_global_pose(bone_id))
            var pivot=measured[1].origin
            var relative=pivot-measured[0].origin
            var aim=poses[side+1].origin-poses[side+1].basis.z*.08
            var pad=measured[2]*Vector3(-.11 if side else .11,.077,.001)
            report.store_csv_line(PackedStringArray([str(requested),str(frame),str(relative.dot(lateral)),str(relative.y),str(relative.dot(forward)),str(pivot.distance_to(poses[0].origin)),str(aim.distance_to(pad)),str(relative.length()),str(pivot.distance_to(measured[2].origin))]))
            label.text=("DROITE" if side else "GAUCHE")+"     /     × 0,5      "+("%+.2f" % (frame*step))+" s"
            await RenderingServer.frame_post_draw
            var path=out.path_join("%04d.jpg" % written)
            if root.get_texture().get_image().save_jpg(path,.96)!=OK:
                quit(7)
                return
            written+=1
            await process_frame
    print("[Bras] ",written," images")
    report.close()
    scene.queue_free()
    await process_frame
    await process_frame
    quit(0 if written>0 else 8)
