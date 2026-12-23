# Vérifie l'import d'un glb par Godot 4.3 sans C# (lancé par verifier.sh).
# Affiche les corps statiques, les formes de collision, les maillages et les matières qui
# reprennent la couleur de sommet. Avec « porte » après « -- », tire aussi trois rayons sur
# le coin de kit_variation.py : par la porte (doit passer), dans le linteau et dans un mur
# plein (doivent toucher).
extends SceneTree

var scene_root: Node3D
var porte := false

func _init() -> void:
	porte = "porte" in OS.get_cmdline_user_args()
	scene_root = load("res://essai.glb").instantiate()
	get_root().add_child(scene_root)
	var corps := 0
	var maillages := 0
	var formes := {}
	var teintes := []
	var pile: Array[Node] = [scene_root]
	while pile.size() > 0:
		var n: Node = pile.pop_back()
		pile.append_array(n.get_children())
		if n is StaticBody3D:
			corps += 1
		if n is CollisionShape3D:
			var c: String = n.shape.get_class()
			formes[c] = formes.get(c, 0) + 1
		if n is MeshInstance3D:
			maillages += 1
			for i in n.mesh.get_surface_count():
				var m := n.mesh.surface_get_material(i) as BaseMaterial3D
				if m and m.vertex_color_use_as_albedo:
					teintes.append(m.resource_name)
	print("StaticBody3D=%d formes=%s MeshInstance3D=%d" % [corps, formes, maillages])
	print("couleur de sommet en albédo : ", teintes)
	var temoin := scene_root.find_child("COL_Temoin_Unreal", true, false)
	if temoin:
		var corps_temoin := temoin.find_children("*", "StaticBody3D", true, false).size()
		print("préfixe COL_ : ", temoin.get_class(), ", corps statiques = ", corps_temoin,
			"" if temoin is MeshInstance3D and corps_temoin == 0 else "  <- inattendu")

func _physics_process(_delta: float) -> bool:
	if porte:
		var espace := scene_root.get_world_3d().direct_space_state
		# Repère Godot : le mur du fond est en z ∈ [-0,25 ; 0], la porte en x ∈ [8,55 ; 9,45], 2,1 m de haut.
		var ok := true
		# [x, hauteur, nom, doit toucher]
		for essai in [[9.0, 1.0, "porte", false], [9.0, 2.5, "linteau", true], [5.0, 1.0, "mur plein", true]]:
			var q := PhysicsRayQueryParameters3D.create(Vector3(essai[0], essai[1], 2.0), Vector3(essai[0], essai[1], -2.0))
			var touche := not espace.intersect_ray(q).is_empty()
			print("rayon ", essai[2], " : ", "touche" if touche else "passe", "" if touche == essai[3] else "  <- ÉCHEC")
			ok = ok and touche == essai[3]
		quit(0 if ok else 1)
		return true
	quit(0)
	return true
