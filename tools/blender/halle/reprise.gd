extends SceneTree
# Diagnostic local du lancer. DOGEBALL_TRACE pointe vers un CSV privé de PlayTrace.
# On rejoue les gestes sur le pilote VR à 72 Hz. Ni les positions de la salle
# ni les données brutes ne sont envoyées, imprimées ou intégrées au jeu.
var data=[]
var indices=[]
var origin
var cam
var controllers=[]
var hands=[]
var player
var director
var samples=0
var max_gap=0.
var total=0.
var max_roll=0.
var active_gap=0.
var off=0
var hidden_samples=0
var hidden_bad=0
var angles=[]
var radial=[]
var dominant_angles=[]
var legacy=OS.get_cmdline_user_args().has("--ancienne-prise")
var lifted=0.
func prepare_height():
    if data.is_empty() or indices.is_empty():return
    var y=data[indices[0]][2].y
    cam.position=Vector3.UP*y
    if y>=.70 and y<1.27:lifted=1.65-y
func metrics():
    for series in [angles,radial,dominant_angles]:
        if series.is_empty():continue
        series.sort()
        print("[Flexion] n=",series.size()," médiane=",snapped(series[series.size()/2],.1)," p95=",snapped(series[int(series.size()*.95)],.1)," max=",snapped(series[-1],.1)," >75°=",series.filter(func(x):return x>75.).size())
func inspect_wrists(dominant):
    var skeleton=player.get_node("Avatar").find_children("*","Skeleton3D",true,false)[0]
    for h in range(2):
        if !hands[h].get("Tracked"):
            # Sans pose optique le gant local est masqué et le coude est
            # estimé. Ne jamais le comparer à une donnée absente du CSV.
            hidden_samples+=1
            var lost=skeleton.global_transform*skeleton.get_bone_global_pose(skeleton.find_bone("hand_r" if h==1 else "hand_l"))
            if not lost.is_finite() or lost.origin.distance_to(player.get("HeadPos"))>1.45:hidden_bad+=1
            continue
        var model=hands[h].find_children("*","Skeleton3D",true,false)[0]
        var key="hand_r" if h==1 else "hand_l"
        var a=skeleton.global_transform*skeleton.get_bone_global_pose(skeleton.find_bone(key))
        var b=model.global_transform*model.get_bone_global_pose(model.find_bone(key))
        var elbow=skeleton.global_transform*skeleton.get_bone_global_pose(skeleton.find_bone("lowerarm_r" if h==1 else "lowerarm_l"))
        var forearm=elbow.origin.direction_to(a.origin)
        var pitch=rad_to_deg(forearm.angle_to(a.basis.y))
        angles.append(pitch)
        if h==dominant:
            dominant_angles.append(pitch)
            if OS.get_cmdline_user_args().has("--details") and (dominant_angles.size()%39==24):
                var local=player.get("Head").basis.inverse()
                var shoulder=skeleton.global_transform*skeleton.get_bone_global_pose(skeleton.find_bone("upperarm_r" if h==1 else "upperarm_l"))
                print("[Angle] ",h," ",snapped(pitch,1),"° s", (local*(shoulder.origin-player.get("HeadPos"))).snapped(Vector3.ONE*.01)," e",(local*(elbow.origin-player.get("HeadPos"))).snapped(Vector3.ONE*.01)," w",(local*(a.origin-player.get("HeadPos"))).snapped(Vector3.ONE*.01)," f",(local*a.basis.y).snapped(Vector3.ONE*.01))
        radial.append(abs(rad_to_deg(asin(clampf(forearm.dot(a.basis.z.normalized()),-1,1)))))
        var gap=a.origin.distance_to(b.origin)
        max_gap=maxf(max_gap,gap)
        total+=gap
        if gap>.005:off+=1
        if h==dominant:active_gap=maxf(active_gap,gap)
        max_roll=maxf(max_roll,a.basis.x.distance_to(b.basis.x))
        samples+=1
var dt=1.0/72.0
var shift=0.0
func _initialize():
    call_deferred("go")
func v(s):
    var a=s.split(" ",false)
    if a.size()!=3: return Vector3.ZERO
    return Vector3(float(a[0]),float(a[1]),float(a[2]))
func orientation(fields,index):
    if fields.size()<=index:return null
    var a=fields[index].split(" ",false)
    if a.size()!=4:return null
    var q=Quaternion(float(a[0]),float(a[1]),float(a[2]),float(a[3]))
    return q.normalized() if q.is_finite() and q.length_squared()>.1 else null
func read_trace():
    var path=OS.get_environment("DOGEBALL_TRACE")
    if !FileAccess.file_exists(path):return false
    var f=FileAccess.open(path,FileAccess.READ)
    var head=f.get_csv_line()
    if head.size()<29 or head[1]!="event" or head[12]!="gripR" or head[18]!="right":return false
    while !f.eof_reached():
        var r=f.get_csv_line()
        if r.size()<29 or r[2]=="spectateur" or (r.size()>41 and r[41]=="public"):continue
        if r[1].begins_with("release:"):indices.append(data.size())
        data.append([float(r[0]),r[1],v(r[15]),v(r[16]),v(r[17]),v(r[18]),
            float(r[11]),float(r[12]),float(r[13]),float(r[14]),
            orientation(r,35),orientation(r,36),orientation(r,37),
            r[8].to_lower()=="true",r[9].to_lower()=="true",r[21],r[22],r[29] if r.size()>29 else "",r[38].to_float() if r.size()>38 else 0.])
    f.close()
    return !indices.is_empty()
func pose(k,ms):
    var i=k
    while i>0 and data[i][0]>ms:i-=1
    while i+1<data.size() and data[i+1][0]<=ms:i+=1
    var a=data[i]
    var b=data[mini(i+1,data.size()-1)]
    var f=clampf((ms-a[0])/maxf(.001,b[0]-a[0]),0,1)
    var direction=a[3].lerp(b[3],f).normalized()
    if direction.length_squared()<.2:direction=Vector3.RIGHT
    # Déplacement d'ensemble vers le centre d'une allée vide. Restent les
    # gestes relatifs à la tête, l'orientation et le mouvement du corps.
    var position=a[2].lerp(b[2],f)
    var offset=Vector3(-3.2-data[k][2].x,lifted,-1.7-data[k][2].z)
    var basis=Basis.looking_at(direction,Vector3.UP if abs(direction.y)<.999 else Vector3.RIGHT)
    if a[10]!=null and b[10]!=null:basis=Basis(a[10].slerp(b[10],f))
    cam.global_transform=Transform3D(basis,position+offset)
    for h in range(2):
        var anchor=Vector3(.09 if h==0 else -.09,-.065,.085)
        var hand=a[h+4].lerp(b[h+4],f)
        var wrist=basis
        if a[h+11]!=null and b[h+11]!=null:wrist=Basis(a[h+11].slerp(b[h+11],f))
        controllers[h].global_transform=Transform3D(wrist,hand+offset-wrist*anchor)
        hands[h].set("SimTracked",a[13+h])
        var major=lerpf(a[6+h],b[6+h],f)
        var index=lerpf(a[8+h],b[8+h],f)
        # Traces de l'ancienne commande : reprendre le même instant d'ouverture
        # sur le nouvel axe. Elles ne mesuraient pas une consigne d'effet séparée.
        hands[h].set("SimGrip",0. if legacy else major)
        hands[h].set("SimTrigger",major if legacy else index)
func go():
    var flags=OS.get_cmdline_user_args()
    if OS.has_environment("DOGEBALL_SHIFT_MS"):
        shift=clampf(float(OS.get_environment("DOGEBALL_SHIFT_MS")),-7.,7.)
    if !OS.has_feature("editor") or !flags.has("--pose-test") or !flags.has("--pc") or !read_trace():
        print("[Rejeu] Lancer depuis l'éditeur avec --pc --pose-test et une trace locale contenant des lâchers.")
        quit(2)
        return
    change_scene_to_file("res://scenes/Main.tscn")
    for j in range(9):await physics_frame
    var scene=current_scene
    if !scene.has_node("VrRig"):
        quit(3)
        return
    origin=scene.get_node("VrRig/XROrigin3D")
    cam=origin.get_node("XRCamera3D")
    player=scene.get("Human")
    director=scene.get_node("Match")
    for name in ["ManetteGauche","ManetteDroite"]:
        controllers.append(origin.get_node(name))
        hands.append(controllers.back().get_node("Main"))
    for j in range(1,4):
        var q=scene.get_node("Joueur"+str(j))
        q.set_physics_process(false)
    prepare_height()
    for j in range(350):
        await physics_frame
        if director.get("Phase")==4: break
    if director.get("Phase")!=4:
        print("[Rejeu] Pas de départ")
        quit(4)
        return
    var count=0
    var shots=0
    var drops=0
    var same=0
    for k in indices:
        var ref=data[k]
        var side=1 if ref[1].contains("Right") else 0
        var stamp=ref[0]
        var old=player.get("HeldBall")
        if is_instance_valid(old):old.call("Despawn")
        for j in range(5):
            pose(k,stamp-530)
            for hand in hands:
                hand.set("SimGrip",0.)
                hand.set("SimTrigger",0.)
            await physics_frame
        var ball=director.call("GiveBallInHand",player,0)
        if !is_instance_valid(ball):ball=player.get("HeldBall")
        if !is_instance_valid(ball):
            print("[Rejeu] Marquage impossible")
            quit(5)
            return
        player.call("GiveBall",ball,side)
        var max_grip=0.
        var marker=""
        var when_ms=0
        var speed=0.
        var bend=0.
        for j in range(-38,17):
            pose(k,stamp+1000*dt*j+shift)
            max_grip=maxf(max_grip,hands[side].get("SimTrigger"))
            await physics_frame
            inspect_wrists(side)
            if player.get("HeldBall")==ball:continue
            when_ms=roundi(1000*dt*j+shift)
            if is_instance_valid(ball):
                marker="tir" if ball.get("LastThrower")==player else "dépose"
                speed=ball.get("Velocity").length()
                bend=ball.get("Bend")
            else:marker="retrait"
            break
        if marker.is_empty():marker="gardée"
        count+=1
        if marker=="tir":shots+=1
        elif marker=="dépose":drops+=1
        else:same+=1
        print("[Rejeu] ",count, " ", "G" if side==0 else "D"," prise=",snapped(max_grip,.01)," ",marker," écart=",when_ms," ms vitesse=",snapped(speed,.1)," m/s courbe=",snapped(bend,.1))
        if is_instance_valid(ball):ball.call("Despawn")
        await physics_frame
    print("[Rejeu] ",count," essais, ",shots," tirs, ",drops," déposes, ",same," conservations")
    metrics()
    print("[Masqués] ",hidden_samples," poignets sans mesure et ",hidden_bad," hors de portée")
    print("[Ancrage] ",samples," poignets, écart moyen ", snapped(1000*total/max(1,samples),.01)," mm, max ",snapped(max_gap*1000,.01)," mm, au lancer ",snapped(active_gap*1000,.01)," mm ; hors tolérance ",off," ; repère ",snapped(max_roll,.001))
    await process_frame
    scene.process_mode=Node.PROCESS_MODE_DISABLED
    for n in scene.find_children("*","Area3D",true,false):
        n.monitoring=false
        n.monitorable=false
    for n in scene.find_children("*","AudioStreamPlayer",true,false):n.stop()
    for n in scene.find_children("*","AudioStreamPlayer3D",true,false):n.stop()
    player=null
    director=null
    origin=null
    cam=null
    hands.clear()
    controllers.clear()
    for i in range(24):
        await process_frame
        OS.delay_msec(12)
    scene.queue_free()
    # En cadence forcée le pilote audio travaille encore en temps réel.
    for i in range(36):
        await process_frame
        OS.delay_msec(12)
    quit(1 if off>0 or hidden_bad>0 else 0)
