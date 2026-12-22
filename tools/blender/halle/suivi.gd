extends SceneTree
# Deux casques simulés sur la vraie liaison TCP. Seules les mesures XR sont
# injectées. Sur chaque machine, on lit les os du modèle animé par le jeu.
# tools/Verifier-Salle.ps1 -Essai suivi [-Intercepteur] [-Images Quest0]

const SIDES = ["_l", "_r"]
const INPUTS = ["ManetteGauche", "ManetteDroite"]
const DURATION = 1.35
const STEPS = 5
const OWN = 1 << 19
var mine = -1
var label = ""
var poses
var dropped = false
var faults = {}
var photos = {}
var samples = [0,0]
var frames = [0,0]
var previous = {}
var stable = {}
var covered = [[0,0,0,0,0],[0,0,0,0,0]]
var max_packet = 0.0
var max_wrist = 0.0
var max_axis = 0.0
var max_finger = 0.0
var max_still = 0.0

func _initialize():
    call_deferred("go")

func require(ok, message):
    if !ok and !faults.has(message):
        faults[message] = true
        print("[Suivi] ",label," ",message)

# La hauteur code le mouvement en continu. Chaque destinataire peut retrouver
# la pose émise, même si sa boucle réseau saute une ou plusieurs trames.
func height(seat):
    return 1.62 if seat == 0 else 1.82

func controller(seat, side, u):
    var s = 2.0 * side - 1.0
    var a = u*1.52 + side*1.9 + seat*.47
    var pos = Vector3(s*(.29+.12*sin(a)), -.20+.265*cos(a), -.28-.115*sin(a*.86))
    var axes = Basis.from_euler(Vector3(.47*sin(a), .32*cos(a), s*.92*sin(a*1.2)))
    return Transform3D(axes,pos)

# Deux canaux analogiques indépendants par main. Toutes les valeurs restent
# sous le seuil de grab, un bit de bouton ne peut donc pas valider le test.
func pressures(seat, side, stage):
    var n = (stage + side*2 + seat*2) % STEPS
    return Vector2(.055+.095*n, .515-.097*n)

func drive(scene, t):
    var origin = scene.get_node("VrRig/XROrigin3D")
    var cam = origin.get_node("XRCamera3D")
    var stage = clampi(floori(t/DURATION),0,STEPS-1)
    var u = maxf(0.,stage-1.+smoothstep(.03,.50,t-stage*DURATION))
    var at = Vector3(-1.85 if mine == 0 else 1.85, 0, .48)
    var offset = origin.global_transform.affine_inverse() * at if t >= 0 else Vector3.ZERO
    cam.position = Vector3(offset.x, height(mine)-.115*u, offset.z)
    cam.rotation = Vector3(.055*sin(u), .082*sin(1.7*u), .045*sin(.8*u))
    cam.fov = 85.
    for side in 2:
        var c = origin.get_node(INPUTS[side])
        c.transform = cam.transform * controller(mine,side,u)
        var values = pressures(mine,side,stage)
        c.get_node("Main").set("SimTrigger",values.x)
        c.get_node("Main").set("SimGrip",values.y)

func bone(rig, name):
    return rig.global_transform * rig.get_bone_global_pose(rig.find_bone(name))

func quat(a):
    return Quaternion(a[0],a[1],a[2],a[3]).normalized()

func compare_fingers(rig, seat, side, stage):
    var values = pressures(seat,side,stage)
    for j in 2:
        var digit = ("index_02" if j == 0 else "middle_02") + SIDES[side]
        var weight = roundf(values[j]*255.)/255.
        var wanted = quat(poses.repos[digit]).slerp(quat(poses.poing[digit]),weight)
        var actual = rig.get_bone_pose_rotation(rig.find_bone(digit))
        var err = actual.angle_to(wanted)
        max_finger = maxf(max_finger,err)
        require(err < .009,"pression J%d %s étape %d" % [seat,digit,stage])

func observe(scene, seat, t):
    var idx = seat >> 1
    var p = scene.get_node("Joueur"+str(seat))
    var av = p.get_node("Avatar")
    var sk = av.find_children("*","Skeleton3D",true,false)[0]
    var body = av.find_children("*","MeshInstance3D",true,false)[0]
    var cam = root.get_camera_3d()
    var local = seat == mine
    require(p.get("IsHuman") == (mine == 4 or local),"siège humain incorrect J"+str(seat))
    require(body.is_visible_in_tree() and body.skin != null and body.get_node(body.skeleton)==sk,"modèle et squelette J"+str(seat))
    require(body.layers == (OWN if mine == 4 or local else 1),"couche J"+str(seat))
    require(((cam.cull_mask & body.layers)!=0) == !local,"visibilité caméra J"+str(seat))
    if local:
        require(cam == scene.get_node("VrRig/XROrigin3D/XRCamera3D"),"caméra XR inactive")
        return
    if mine == 4:
        var wide = scene.get_node("Serveur/PlanLarge")
        require(cam == scene.get_node("CameraTV/CameraTV") and (wide.cull_mask & body.layers)!=0,"TV et plan large")
    for anim in av.find_children("*","AnimationPlayer",true,false):
        require(!anim.is_playing(),"animation forcée J"+str(seat))
    var head = p.get("Head")
    var u = (height(seat)-head.origin.y+p.get("FloorY"))/.115
    var stage = roundi(u)
    var settled = stage >= 0 and stage < STEPS and absf(stage-u)<.001 and t-stage*DURATION>.89 and t-stage*DURATION<1.27
    require(absf(p.get("StandingHeight")-height(seat)) < .006,"taille J"+str(seat))
    var in_view = true
    for side in 2:
        var key = str(seat)+SIDES[side]
        var source = head * controller(seat,side,u)
        var contact = source * Vector3(.09 if side == 0 else -.09,-.065,.085)
        var received = p.call("HandPose",side)
        max_packet = maxf(max_packet,contact.distance_to(received.origin))
        var wrist = bone(sk,"hand"+SIDES[side])
        var elbow = bone(sk,"lowerarm"+SIDES[side])
        var shoulder = bone(sk,"upperarm"+SIDES[side])
        require(wrist.is_finite() and elbow.is_finite() and shoulder.is_finite(),"os non fini "+key)
        var grip = wrist * Vector3(.11 if side == 0 else -.11,.077,.001)
        max_wrist = maxf(max_wrist,grip.distance_to(contact-source.basis.z*.08))
        for pair in [[source.basis.x,received.basis.x],[source.basis.z,received.basis.z],
                     [-source.basis.z,wrist.basis.y],[source.basis.y,wrist.basis.z]]:
            max_axis = maxf(max_axis,pair[0].distance_to(pair[1]))
        for part in [wrist,elbow,shoulder]:
            in_view = in_view and cam.is_position_in_frustum(part.origin)
        # Au service, le régisseur retire la balle sans toucher aux capteurs.
        # La pose doit survivre à la transition tenue / main libre.
        if t < .52 and p.get("HeldBall") != null:
            previous[key] = [shoulder,elbow,wrist]
        if settled:
            compare_fingers(sk,seat,side,stage)
            if stage == 0:
                require(previous.has(key) and p.get("HeldBall") == null,"transition de prise "+key)
                if previous.has(key):
                    for j in 3:
                        var curr = [shoulder,elbow,wrist][j]
                        var old = previous[key][j]
                        max_still = maxf(max_still,old.origin.distance_to(curr.origin))
                        require(old.basis.y.distance_to(curr.basis.y)<.005,"rotation imposée "+key)
            if stage == 1: stable[key] = elbow.origin-head.origin
            if stage == 3 and stable.has(key):
                require(stable[key].distance_to(elbow.origin-head.origin)>.025,"coude figé "+key)
    samples[idx]+=1
    if in_view: frames[idx]+=1
    if settled: covered[idx][stage]+=1

func go():
    var flags = OS.get_cmdline_user_args()
    var host = flags.has("--host")
    if !flags.has("--room-test") or flags.has("--lan") or (!host and !flags.has("--join=127.0.0.1")):
        quit(2)
        return
    poses = JSON.parse_string(FileAccess.get_file_as_string("res://assets/studio/Paumes.json")).poses
    var boot = Time.get_ticks_msec()
    change_scene_to_file("res://scenes/Main.tscn")
    while Time.get_ticks_msec()-boot < 48000:
        await process_frame
        var scene = current_scene
        if !is_instance_valid(scene) or !scene.has_node("Match"): continue
        if !host and (!scene.has_node("Salle") or !scene.has_node("VrRig")): continue
        if mine == -1:
            mine = 4 if host else scene.get("Human").get("Id")
            label = "Regie" if host else "Quest"+str(mine)
            require(!host or (scene.get("Human")==null and !scene.has_node("PcDriver")),"joueur PC inattendu")
        var match_clock = scene.get_node("Match")
        var t = match_clock.get("PhaseTime") if match_clock.get("Phase") == 4 else -1.
        if !host: drive(scene,t)
        if t < 0: continue
        if host and !dropped:
            # Isoler cette mesure des tirs des deux bots, sans toucher aux joueurs suivis.
            for id in [1,3]: scene.get_node("Joueur"+str(id)).set_physics_process(false)
            if t > .56:
                for id in [0,2]: scene.get_node("Joueur"+str(id)).call("DropBall")
                dropped = true
        if t > .31 and t < STEPS*DURATION:
            for id in [0,2]: observe(scene,id,t)
            var stage = floori(t/DURATION)
            if OS.get_environment("HALLE_SHOOT")==label and t-stage*DURATION>1.0 and !photos.has(stage):
                await RenderingServer.frame_post_draw
                photos[stage] = root.get_texture().get_image()
        if t < STEPS*DURATION+(.85 if host else .05): continue
        for id in [0,2]:
            if id == mine: continue
            var idx = id >> 1
            require(samples[idx]>=55 and covered[idx].min()>=2,"échantillons insuffisants J"+str(id))
            if !host: require(frames[idx]>=15,"bras adverses hors champ")
        if host: require(frames.max()>=15,"bras hors du cadre TV")
        require(max_packet < .0005,"contact réseau")
        require(max_wrist < .002,"position des poignets")
        require(max_axis < .001,"orientation des poignets")
        require(max_still < .002,"bras déplacé au lâcher")
        print("[Suivi] ",label," échantillons=",samples," paliers=",covered," cadrage=",frames)
        print("[Banc] ",label," ","OK" if faults.is_empty() else "ECHEC"," paquet_mm=",max_packet*1000," prise_mm=",max_wrist*1000," axe=",max_axis," doigts_deg=",rad_to_deg(max_finger)," dérive_mm=",max_still*1000)
        # Laisser les nœuds réseau et les ressources du personnage sortir
        # de l'arbre avant de fermer chaque processus du banc.
        current_scene.queue_free()
        for frame in 9: await process_frame
        for i in photos:
            photos[i].save_png(OS.get_environment("HALLE_REVIEW")+"/"+label+"-"+str(i)+".png")
        quit(0 if faults.is_empty() else 1)
        return
    print("[Banc] Délai dépassé ",label)
    quit(1)
