extends Node3D
## Le roulement, les diaphragmes et les rotors sont les pivots du GLB.
## Les rotations relatives conservent leurs axes et leur position locale.
var pivots := {}
var rest := {}
var glow := []
var model_id := 0
var seed := Basis.IDENTITY

func bind(model:Node3D,id:int) -> void:
    model_id = id
    add_child(model)
    if id==1: seed=Basis(Vector3.UP,deg_to_rad(48.))
    if id==2: seed=Basis(Vector3.BACK,deg_to_rad(28.))*Basis.from_euler(Vector3(deg_to_rad(-27.),deg_to_rad(-34.),0.))
    model.basis=seed*model.basis
    if id==0: return
    var surfaces := {}
    for node in model.find_children("*","Node3D",true,false):
        var key := str(node.name)
        pivots[key]=node
        rest[key]=node.basis
        if not node is MeshInstance3D or node.mesh==null: continue
        for slot in node.mesh.get_surface_count():
            var mat = node.mesh.surface_get_material(slot)
            if not mat is BaseMaterial3D or not mat.emission_enabled: continue
            if not surfaces.has(mat):
                surfaces[mat]=mat.duplicate()
                glow.append([surfaces[mat],mat.emission_energy_multiplier,mat.resource_name])
            node.set_surface_override_material(slot,surfaces[mat])

func _rotate(part:String,axis:Vector3,angle:float) -> void:
    if pivots.has(part): pivots[part].basis=rest[part]*Basis(axis,angle)

func drive(phase:float,k:float,kick:float,flight:=0.) -> void:
    if model_id==0: return
    for pair in glow:
        var e := .54+.71*k+.85*kick
        if str(pair[2]).begins_with("Noyau"): e=.07+1.41*k+.47*flight
        if str(pair[2]).begins_with("Ailette"): e=.19+.98*k
        pair[0].emission_energy_multiplier=pair[1]*e
    if model_id==1:
        var axis := Vector3.BACK
        _rotate("Roulement",axis,.64*phase)
        for side in [1,-1]:
            var suffix := "" if side==1 else "Dos"
            _rotate("Rotor"+suffix,axis,side*phase*2.7)
            _rotate("Lentille"+suffix,axis,-side*.54*phase)
            _rotate("Verrou"+suffix,axis,side*(-1.44*phase+kick*.61))
            for j in 10:
                var opening := smoothstep(.08,.98,k)
                _rotate("Iris"+suffix+"_%02d"%(j+1),axis,-side*.70*opening)
    else:
        for wing in ["Turbine","TurbineSecondaire"]:
            if pivots.has(wing):
                var angle := deg_to_rad(-150. if wing=="Turbine" else 60.)*phase
                pivots[wing].basis=(rest[wing]*Basis(Vector3.UP,angle)).scaled(Vector3.ONE*(1.-.08*flight))
        _rotate("Rotor",Vector3.UP,deg_to_rad(210.)*phase)
        _rotate("RotorSecondaire",Vector3.UP,deg_to_rad(-150.)*phase)
        _rotate("Noyau",Vector3.UP,deg_to_rad(-300.)*phase)
