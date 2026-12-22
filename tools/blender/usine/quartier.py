"""Carte « Le Quartier » pour le jeu : terrain de basket de quartier au coucher du soleil, plan exact de maps/quartier.json
(= maps/halle10.json). Mêmes objets que le rendu de direction concept_playground.py, mais préparés pour le Quest :

- tout l'éclairage (soleil couchant, rebonds, fenêtres et lampadaires allumés) est cuit par Cycles dans une texture ;
- deux maillages opaques seulement (terrain proche, fond de ville), chacun une matière, donc deux appels de dessin ;
- le grillage translucide reste à part (troisième appel), sans cuisson ;
- le ciel du coucher de soleil est rendu en panorama pour le ciel de Godot.

Le jeu affiche ces textures sans calcul de lumière (matière non éclairée) : c'est le look du rendu, au coût le plus bas.
Les collisions viennent du JSON (Arena.Build), pas de ce modèle.

    /tmp/blender/blender -b -P tools/blender/usine/quartier.py            (TEX=4096 FOND=2048 SPP=32 par défaut)
Écrit assets/models/quartier/{quartier.glb, ciel.jpg}.
"""
import bpy, sys, os, json, math, tempfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import concept_playground as cp
from concept_sechoir import ROOT, mat, box, scene

OUT = os.path.join(ROOT, 'assets', 'models', 'quartier')
TEX = int(os.environ.get('TEX', '4096'))
FOND = int(os.environ.get('FOND', '2048'))
SPP = int(os.environ.get('SPP', '32'))
# Zone « proche » en repère de jeu : tout ce qui est dedans va dans le maillage terrain (texture fine).
PROCHE_X, PROCHE_Z, PROCHE_H = 10.2, 6.6, 6.0


def construire():
    scene(512, SPP)
    sc = bpy.context.scene
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.look = 'AgX - Punchy'
    cp.sol()
    cp.decor()
    cp.lumiere()
    d = json.load(open(os.path.join(ROOT, 'maps', 'quartier.json'), encoding='utf-8'))
    for b in d['blocks']:
        team = 'Orange' if b['id'].endswith('_o') else 'Bleu'
        {'tour': lambda: cp.distributeur(b, team), 'rail': lambda: cp.jardiniere(b), 'aile': lambda: cp.benne(b)}[b['kind']]()
    for p in d['pads']:
        cp.porte_balles(p['pos'][0], p['pos'][1], p['team'])
    # Le grand plan d'asphalte (80 x 80 m) est coupé : un carré proche (texture fine) et le reste en fond.
    sol = next(o for o in sc.objects if o.type == 'MESH' and o.dimensions.x > 70)
    bpy.data.objects.remove(sol)
    asphalte = next(m for m in bpy.data.materials if m.name == 'asphalte')
    for (cx, cz, sx, sz) in ((0, 0, 2 * PROCHE_X, 2 * PROCHE_Z),):
        box((cx, -0.01, cz), (sx, 0.02, sz), asphalte)
    for (cx, cz, sx, sz) in ((0, -23.3, 80, 33.4), (0, 23.3, 80, 33.4), (-25.1, 0, 29.8, 13.2), (25.1, 0, 29.8, 13.2)):
        box((cx, -0.01, cz), (sx, 0.02, sz), asphalte)


def en_maillages():
    """Courbes et textes en maillages, transformations appliquées."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in bpy.context.scene.objects:
        if o.type in ('CURVE', 'FONT'):
            o.select_set(True)
            bpy.context.view_layer.objects.active = o
    if bpy.context.selected_objects:
        bpy.ops.object.convert(target='MESH')
    bpy.ops.object.select_all(action='DESELECT')
    for o in bpy.context.scene.objects:
        if o.type == 'MESH':
            o.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # Faces tournées vers le sol et posées dessus : jamais vues, elles gaspilleraient de la texture cuite.
    import bmesh
    for o in bpy.context.scene.objects:
        if o.type != 'MESH':
            continue
        bm = bmesh.new()
        bm.from_mesh(o.data)
        cachees = [f for f in bm.faces if f.normal.z < -0.9 and max(v.co.z for v in f.verts) < 0.3]
        if cachees:
            bmesh.ops.delete(bm, geom=cachees, context='FACES')
            bm.to_mesh(o.data)
        bm.free()


def proche(o):
    """Centre du maillage dans la zone proche (repère de jeu : x = x Blender, z = -y Blender, haut = z Blender)."""
    c = sum((o.matrix_world @ v.co for v in o.data.vertices), o.location * 0) / max(len(o.data.vertices), 1)
    return abs(c.x) <= PROCHE_X and abs(c.y) <= PROCHE_Z and c.z <= PROCHE_H


def joindre(objs, nom):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = nom
    o.data.name = nom
    return o


def cuire(o, taille, nom):
    """UV automatiques, cuisson de la lumière diffuse + émission dans une image, puis une seule matière qui l'affiche."""
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=2.5 / taille, area_weight=0.0, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    img = bpy.data.images.new(nom, taille, taille, float_buffer=True)
    for slot in o.material_slots:
        nt = slot.material.node_tree
        n = nt.nodes.new('ShaderNodeTexImage')
        n.image = img
        nt.nodes.active = n
    sc = bpy.context.scene
    sc.cycles.samples = SPP
    sc.render.bake.margin = 4
    sc.render.bake.use_pass_direct = True
    sc.render.bake.use_pass_indirect = True
    sc.render.bake.use_pass_diffuse = True
    sc.render.bake.use_pass_glossy = False
    sc.render.bake.use_pass_transmission = True
    sc.render.bake.use_pass_emit = True
    bpy.ops.object.bake(type='COMBINED')
    # Le look AgX du rendu de direction est appliqué à l'enregistrement : la texture est déjà « à l'écran ».
    # image intermédiaire hors du projet Godot : le glb embarque sa copie en JPEG
    chemin = os.path.join(tempfile.gettempdir(), nom + '.png')
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_depth = '8'
    img.save_render(chemin, scene=sc)
    cuite = bpy.data.images.load(chemin)
    m = bpy.data.materials.new(nom)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage')
    t.image = cuite
    nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = 1.0
    o.data.materials.clear()
    o.data.materials.append(m)
    return chemin


def grillage(objs):
    o = joindre(objs, 'Grillage') if len(objs) > 1 else objs[0]
    o.name = 'Grillage'
    m = bpy.data.materials.new('Grillage')
    m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (0.32, 0.3, 0.3, 1)
    b.inputs['Alpha'].default_value = 0.18
    m.blend_method = 'BLEND'
    o.data.materials.clear()
    o.data.materials.append(m)
    return o


def ciel():
    """Panorama équirectangulaire du ciel de coucher de soleil seul (Nishita), pour le PanoramaSkyMaterial de Godot."""
    sc = bpy.context.scene
    for o in list(sc.objects):
        o.hide_render = True
    cam = bpy.data.cameras.new('pano')
    cam.type = 'PANO'
    cam.panorama_type = 'EQUIRECTANGULAR'
    co = bpy.data.objects.new('pano', cam)
    sc.collection.objects.link(co)
    co.location = (0, 0, 1.6)
    co.rotation_euler = (math.pi / 2, 0, -math.pi / 2)   # centre du panorama vers -Z de jeu (Godot)
    sc.camera = co
    sc.render.resolution_x, sc.render.resolution_y = 2048, 1024
    sc.render.resolution_percentage = 100
    sc.cycles.samples = 16
    sc.render.image_settings.file_format = 'JPEG'
    sc.render.image_settings.quality = 88
    sc.render.filepath = os.path.join(OUT, 'ciel.jpg')
    bpy.ops.render.render(write_still=True)


def main():
    os.makedirs(OUT, exist_ok=True)
    construire()
    en_maillages()
    sc = bpy.context.scene
    maillages = [o for o in sc.objects if o.type == 'MESH']
    grille = [o for o in maillages if any(s.material and s.material.name.startswith('grillage') for s in o.material_slots)]
    reste = [o for o in maillages if o not in grille]
    pres = [o for o in reste if proche(o)]
    loin = [o for o in reste if o not in pres]
    terrain = joindre(pres, 'Terrain')
    fond = joindre(loin, 'Fond')
    g = grillage(grille)
    for o in (terrain, fond, g):
        print(f'[quartier] {o.name} : {len(o.data.polygons)} faces')
    cuire(terrain, TEX, 'quartier_terrain')
    cuire(fond, FOND, 'quartier_fond')
    bpy.ops.object.select_all(action='DESELECT')
    for o in (terrain, fond, g):
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, 'quartier.glb'), use_selection=True, export_format='GLB',
                              export_image_format='JPEG', export_jpeg_quality=90, export_apply=True,
                              export_materials='EXPORT', export_yup=True)
    ciel()
    print('[quartier] fini')


if __name__ == '__main__':
    main()
