"""Essai des compétences Blender installées dans .claude/skills (blender-*) : test d'import
Godot 4.3 et démonstration des règles de variation. Ce n'est PAS la chaîne des vraies cartes
(lumière cuite dans quelques textures, voir tools/blender/usine/quartier.py).

Construit un petit coin d'arène en suivant les règles des compétences :
- blender-environment-artist : grille de 2 m, modules nommés SM_Env_*, origine au
  coin bas ;
- règle dogeballVR « anti-IA » : chaque module répété reçoit au moins une
  cassure (demi-tour, hauteur, encoche, teinte), plus une pièce unique ;
- blender-set-dressing : une seule grappe d'accessoires qui raconte quelque
  chose, passage laissé libre ;
- budget de triangles compté et affiché ;
- blender-godot-export : GLB +Y, collisions par suffixe Godot (-colonly, -col) ; la
  collision d'un mur percé est une copie du maillage percé, la porte reste franchissable.
  Dans le jeu, les collisions viennent de maps/*.json : une collision dans le glb est
  l'exception, elle n'est ici que pour tester l'import.

Les noms SM_* suivent la compétence (habitude Unreal) ; les vraies cartes gardent les noms
que le code lit (voir .claude/docs/blender-dogeballvr.md § 2).

Lancement (Blender 4.2 LTS sans écran, comme les autres scripts du dépôt) :
    /tmp/blender/blender -b -P tools/blender/essais/kit_variation.py -- --out /tmp/essai/out [--render]
Écrit coin.glb, et coin.png si --render (Cycles CPU, peu d'échantillons). Puis :
    GODOT=<Godot 4.3 non-mono> tools/blender/essais/verifier.sh /tmp/essai/out/coin.glb porte
"""

import argparse
import math
import os
import random
import sys

import bpy
import bmesh

GRILLE = 2.0  # m, grille du kit (blender-environment-artist)
HAUT = 3.0    # m, hauteur de mur
EP = 0.25     # m, épaisseur


def vider():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def mat(nom, rgb, rough=0.7):
    m = bpy.data.materials.new(nom)
    m.use_nodes = True
    bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    return m


def boite(nom, sx, sy, sz, loc=(0, 0, 0), materiau=None, origine_coin=True):
    """Pavé de sx × sy × sz, origine au coin bas (snap de grille) ou au centre bas."""
    me = bpy.data.meshes.new(nom)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co.x = (v.co.x + 0.5) * sx if origine_coin else v.co.x * sx
        v.co.y = (v.co.y + 0.5) * sy if origine_coin else v.co.y * sy
        v.co.z = (v.co.z + 0.5) * sz
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(nom, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.location = loc
    if materiau:
        me.materials.append(materiau)
    return ob


def joindre(base, autres):
    """Fusionne des pavés dans base (une seule pièce de kit)."""
    bpy.ops.object.select_all(action="DESELECT")
    for o in [base] + autres:
        o.select_set(True)
    bpy.context.view_layer.objects.active = base
    bpy.ops.object.join()
    return base


def encoche(ob, x0, x1, z0, z1):
    """Creuse une encoche (cassure de silhouette) par booléen appliqué."""
    trou = boite("tmp_trou", x1 - x0, EP * 3, z1 - z0, loc=(ob.location.x + x0, ob.location.y - EP, z0))
    mod = ob.modifiers.new("encoche", "BOOLEAN")
    mod.object = trou
    mod.operation = "DIFFERENCE"
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(trou)


def teinte(ob, rgb):
    """Variation par couleur de sommet (exportée en COLOR_0 dans le glTF).

    Le matériau du module est dupliqué avec un nœud Color Attribute multiplié à
    la couleur de base, pour que Cycles (et l'export) en tiennent compte.
    """
    me = ob.data
    attr = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for d in attr.data:
        d.color = (*rgb, 1.0)
    src = me.materials[0]
    m = src.copy()
    m.name = src.name + "_Tinted"
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    ca = nt.nodes.new("ShaderNodeVertexColor")
    ca.layer_name = "Col"
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 1.0
    mix.inputs["A"].default_value = bsdf.inputs["Base Color"].default_value
    nt.links.new(ca.outputs["Color"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
    me.materials[0] = m


def construire(rng):
    beton = mat("MAT_Wall_Concrete", (0.62, 0.58, 0.52))
    brique = mat("MAT_Wall_Brick", (0.55, 0.27, 0.2))
    sol = mat("MAT_Floor_Court", (0.18, 0.32, 0.45), 0.5)
    bois = mat("MAT_Prop_Wood", (0.5, 0.33, 0.18))
    tissu = mat("MAT_Prop_Bag", (0.85, 0.55, 0.1))
    vert = mat("MAT_Prop_Bottle", (0.2, 0.6, 0.3), 0.2)
    orange = mat("MAT_Prop_Ball", (0.95, 0.4, 0.1), 0.4)

    murs = []
    # Mur du fond : 5 modules de 2 m, chacun cassé d'une façon différente.
    cassures = ["hauteur", "encoche", "teinte", "demi_tour", "unique"]
    for i, c in enumerate(cassures):
        x = i * GRILLE
        h = HAUT
        m = brique if i % 2 else beton
        if c == "hauteur":
            h = HAUT - 0.6  # muret plus bas : la ligne de toit ne se répète pas
        nom = f"SM_Env_Wall_Straight_2m_{i:02d}"
        if c == "unique":
            nom = "SM_Env_Wall_Door_2m_00"
        w = boite(nom, GRILLE, EP, h, loc=(x, 0, 0), materiau=m)
        if c == "encoche":
            encoche(w, 0.4, 1.3, 1.6, HAUT + 0.1)  # vitre cassée / brèche
        if c == "unique":
            encoche(w, 0.55, 1.45, -0.1, 2.1)      # porte 0,9 × 2,1 m
        if c == "teinte":
            teinte(w, (0.55, 0.75, 0.85))          # pan repeint en bleu passé
        if c == "demi_tour":
            # Pièce asymétrique (pilastre et gouttière d'un seul côté), posée retournée :
            # la gouttière passe devant (à droite), le pilastre derrière.
            pil = boite("tmp_pil", 0.35, 0.2, h, loc=(x, -0.2, 0), materiau=m)
            gout = boite("tmp_gout", 0.1, 0.1, h - 0.2, loc=(x + 0.05, EP + 0.05, 0), materiau=beton)
            joindre(w, [pil, gout])
            w.rotation_euler.z = math.pi
            w.location.x += GRILLE
            w.location.y += EP
        murs.append(w)

    # Coin de 90° puis mur latéral de 2 modules.
    coin = boite("SM_Env_Wall_Corner_2m_00", EP, EP, HAUT, loc=(-EP, 0, 0), materiau=beton)
    murs.append(coin)
    for j in range(2):
        w = boite(f"SM_Env_Wall_Straight_2m_L{j}", EP, GRILLE, HAUT - 0.3 * j,
                  loc=(-EP, -GRILLE * (j + 1), 0), materiau=beton if j else brique)
        murs.append(w)

    # Sol : un seul pavé (le jeu le texture ailleurs).
    s = boite("SM_Env_Floor_10m", 10.0, 6.0, 0.1, loc=(-EP, -6.0, -0.1), materiau=sol)

    # Collision : une copie invisible du maillage final de chaque mur (-colonly =
    # StaticBody3D sans maillage). Copier le maillage percé garde la porte et la brèche
    # ouvertes ; une boîte englobante les boucherait.
    for w in murs:
        c = w.copy()
        c.data = w.data.copy()
        c.data.materials.clear()
        c.name = w.name + "-colonly"
        bpy.context.scene.collection.objects.link(c)
    # Témoin : préfixe Unreal conseillé par la compétence d'origine, que Godot 4.3 ignore
    # (il doit arriver comme simple maillage, sans StaticBody3D). Hors rendu.
    temoin = boite("COL_Temoin_Unreal", 0.5, 0.5, 0.5, loc=(9.0, -5.0, 0), materiau=beton)
    temoin.hide_render = True
    # Le sol garde son maillage ET une collision (-col).
    s.name = "SM_Env_Floor_10m-col"

    # Grappe de set dressing (3 à 7 accessoires, une histoire) : « vestiaire de
    # fortune contre le muret bas », passage libre devant la porte.
    banc = boite("SM_Prop_Bench_00", 1.6, 0.4, 0.45, loc=(0.2, -0.75, 0), materiau=bois)
    sac = boite("SM_Prop_Bag_00", 0.55, 0.3, 0.3, loc=(0.5, -0.8, 0.45), materiau=tissu, origine_coin=False)
    sac.rotation_euler.z = math.radians(rng.uniform(-25, 25))
    bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=0.04, depth=0.25, location=(1.3, -0.6, 0.575))
    bouteille = bpy.context.active_object
    bouteille.name = "SM_Prop_Bottle_00"
    bouteille.data.materials.append(vert)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2, radius=0.11, location=(2.1, -1.3, 0.11))
    ballon = bpy.context.active_object
    ballon.name = "SM_Prop_Ball_00"
    ballon.data.materials.append(orange)
    # Usure : une tache au sol sous le banc (decal simple).
    boite("SM_Decal_Scuff_00", 1.2, 0.8, 0.005, loc=(1.0, -0.6, 0.001), materiau=mat("MAT_Decal_Scuff", (0.1, 0.12, 0.15), 0.9), origine_coin=False)
    return murs


def compter_triangles():
    total = 0
    deps = bpy.context.evaluated_depsgraph_get()
    for ob in bpy.context.scene.objects:
        if ob.type != "MESH" or ob.name.endswith("-colonly"):
            continue
        me = ob.evaluated_get(deps).to_mesh()
        me.calc_loop_triangles()
        total += len(me.loop_triangles)
        ob.evaluated_get(deps).to_mesh_clear()
    return total


def rendre(chemin):
    sc = bpy.context.scene
    cam_data = bpy.data.cameras.new("cam")
    cam = bpy.data.objects.new("cam", cam_data)
    sc.collection.objects.link(cam)
    cam.location = (4.6, -10.5, 2.4)
    cam.rotation_euler = (math.radians(82), 0, math.radians(-4))
    cam_data.lens = 22
    sc.camera = cam
    soleil = bpy.data.objects.new("soleil", bpy.data.lights.new("soleil", "SUN"))
    soleil.data.energy = 3.5
    soleil.data.color = (1.0, 0.85, 0.65)
    soleil.rotation_euler = (math.radians(55), 0, math.radians(-35))
    sc.collection.objects.link(soleil)
    monde = bpy.data.worlds.new("monde")
    monde.use_nodes = True  # nécessaire en 4.2 (déprécié en 5.x, sans effet)
    monde.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.62, 0.75, 1)
    monde.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6
    sc.world = monde
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 24
    sc.render.resolution_x, sc.render.resolution_y = 960, 540
    sc.render.filepath = chemin
    # Les collisions ne se rendent pas.
    for ob in sc.objects:
        if ob.name.endswith("-colonly"):
            ob.hide_render = True
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    ap.add_argument("--render", action="store_true")
    a = ap.parse_args(argv)
    os.makedirs(a.out, exist_ok=True)
    vider()
    construire(random.Random(7))
    tris = compter_triangles()
    print(f"TRIANGLES visibles : {tris}")
    glb = os.path.join(a.out, "coin.glb")
    bpy.ops.export_scene.gltf(filepath=glb, export_format="GLB", export_yup=True,
                              export_apply=True, export_vertex_color="ACTIVE")
    print(f"GLB : {glb} ({os.path.getsize(glb)} octets)")
    if a.render:
        rendre(os.path.join(a.out, "coin.png"))
        print("RENDU : coin.png")


if __name__ == "__main__":
    main()
