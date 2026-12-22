"""Habitants de la zone test : personnages CC0 de Kenney (Mini Characters 2.0), posés puis figés.

Remplace les personnages faits en code (personnages.py, gardé) : à 4 tours de revue d'affilée, ils
plafonnaient la note à 5-5,5 (« pâte à modeler »). Ceux-ci ont un style de jeu grand public tenu,
~760 triangles chacun, un squelette et des animations : on choisit une image d'une animation, on fige
la pose dans le maillage, on ajoute les accessoires (canne, lunettes) sur les os, puis la cuisson de
zone_test.py les passe dans l'atlas comme le reste. Licence : cc0/kenney-mini-characters/A-PROPOS.md.
"""
import math
import os

import bpy
from mathutils import Matrix, Vector

ICI = os.path.dirname(os.path.abspath(__file__))
KENNEY = os.path.join(ICI, 'cc0', 'kenney-mini-characters')


def _importer(fichier):
    """Importe un .glb Kenney ; rend (armature ou None, maillages). Retire la sphère d'aide du paquet."""
    avant = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(KENNEY, fichier + '.glb'))
    neufs = [o for o in bpy.data.objects if o not in avant]
    for o in [o for o in neufs if o.type == 'MESH' and o.name.startswith('Icosphere')]:
        neufs.remove(o)
        bpy.data.objects.remove(o)
    arm = next((o for o in neufs if o.type == 'ARMATURE'), None)
    return arm, [o for o in neufs if o.type == 'MESH']


def _pose(arm, action, image):
    """Met le squelette dans la pose de l'animation `action` à la fraction `image` (0-1) de sa durée."""
    act = next(a for a in bpy.data.actions if a.name.startswith(action + '_'))
    arm.animation_data_create()
    arm.animation_data.action = act
    debut, fin = act.frame_range
    bpy.context.scene.frame_set(int(round(debut + (fin - debut) * image)))
    bpy.context.view_layer.update()


def _os_monde(arm, os_):
    return arm.matrix_world @ arm.pose.bones[os_].matrix


def _figer(arm, maillages):
    """Applique la pose au maillage et le détache du squelette ; transformations appliquées."""
    dg = bpy.context.evaluated_depsgraph_get()
    figes = []
    for o in maillages:
        me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
        me.transform(o.matrix_world)
        n = bpy.data.objects.new(o.name + '_fige', me)
        bpy.context.scene.collection.objects.link(n)
        figes.append(n)
    for o in maillages:
        bpy.data.objects.remove(o)
    if arm:
        bpy.data.objects.remove(arm)
    return figes


def _accessoire(fichier, arm, os_, decalage):
    """Accroche un accessoire Kenney à un os : placé dans le repère du modèle au repos (`decalage`, en unités
    Kenney, personnage face à -Y), puis il suit l'os quand on pose le squelette."""
    _, ms = _importer(fichier)
    for o in ms:
        w = arm.matrix_world @ Matrix.Translation(decalage) @ o.matrix_world
        o.parent = arm
        o.parent_type = 'BONE'
        o.parent_bone = os_
        bpy.context.view_layer.update()
        o.matrix_world = w
    return ms


def _texture(o):
    for m in o.data.materials:
        for n in (m.node_tree.nodes if m and m.use_nodes else []):
            if n.type == 'TEX_IMAGE' and n.image:
                return n.image
    return None


def _matiere_simple(nom, coul, **_):
    m = bpy.data.materials.get(nom) or bpy.data.materials.new(nom)
    m.use_nodes = True
    m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (
        *[(int(coul[i:i + 2], 16) / 255) ** 2.2 for i in (1, 3, 5)], 1)
    return m


def recolorer(objs, table, matiere=None, tol=0.06):
    """Recolore des faces : la couleur de palette de chaque face (texture colormap lue au centre de ses UV)
    est comparée aux couleurs `table` {'#source': '#cible'} ; les faces proches prennent une matière unie."""
    matiere = matiere or _matiere_simple           # zone_test passe sa fabrique M (arêtes et AO peints)
    for o in objs:
        img = _texture(o)
        if not img or not o.data.uv_layers:
            continue
        w, h = img.size
        px = list(img.pixels)
        uv = o.data.uv_layers.active.data
        for src, dst in table.items():
            r, g, b = (int(src[i:i + 2], 16) / 255 for i in (1, 3, 5))
            mt = matiere('kenney_' + dst[1:], dst, var=0.0, ao=0.35, bord=0.15)
            if mt.name not in o.data.materials:
                o.data.materials.append(mt)
            idx = list(o.data.materials).index(mt)
            for p in o.data.polygons:
                u = sum(uv[i].uv[0] for i in p.loop_indices) / p.loop_total
                v = sum(uv[i].uv[1] for i in p.loop_indices) / p.loop_total
                k = (min(h - 1, max(0, int(v * h))) * w + min(w - 1, max(0, int(u * w)))) * 4
                c = px[k:k + 3]                                 # texture 8 bits : valeurs sRGB telles quelles
                if abs(c[0] - r) + abs(c[1] - g) + abs(c[2] - b) < tol * 3:
                    p.material_index = idx


def habitant(fichier, piece, action='idle', image=0.0, hauteur=1.25, accessoires=(), os_tournes=None, tenus=()):
    """Un habitant figé, debout à l'origine, face à -Y, `hauteur` m. accessoires : (fichier, os, Matrix)."""
    for o in bpy.context.selected_objects:
        o.select_set(False)
    arm, ms = _importer(fichier)
    for f, os_, dec in accessoires:                 # au repos, avant la pose
        ms += _accessoire(f, arm, os_, dec)
    _pose(arm, action, image)
    for nom, (rx, ry, rz) in (os_tournes or {}).items():     # retouches de pose par-dessus l'animation
        pb = arm.pose.bones[nom]
        pb.rotation_mode = 'XYZ'
        pb.rotation_euler = [math.radians(a) for a in (rx, ry, rz)]
    if os_tournes:
        arm.animation_data.action = None
        bpy.context.view_layer.update()
    objs = _figer(arm, ms)
    pts0 = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    for f, cote in tenus:                             # objets tenus, placés après la pose
        sg = -1 if cote.startswith('droite') else 1   # le perso regarde -Y : sa droite est en -X
        pts = [p for p in pts0 if p.x * sg > 0.24]
        _, acc = _importer(f)
        zh = max(v.co.z for o in acc for v in o.data.vertices)
        if cote.endswith('_haut'):                    # brandi au-dessus de la tête : part du poing levé
            haut = sorted(pts, key=lambda p: -p.z)[:6]
            main = sum(haut, Vector()) / len(haut)
            T = Matrix.Translation((main.x, main.y, main.z - 0.08)) @ Matrix.Scale(1.5, 4)
        else:                                         # appuyé au sol, jusqu'à la main
            bas = sorted(pts, key=lambda p: p.z)[:6]
            main = sum(bas, Vector()) / len(bas)
            sol = min(p.z for p in pts0)
            T = Matrix.Translation((main.x, main.y, sol)) @ Matrix.Scale((main.z + 0.03 - sol) / zh, 4)
        for o in acc:
            o.parent = None
            o.matrix_world = T @ o.matrix_world
        objs += _figer(None, acc)
    zmax = max((o.matrix_world @ v.co).z for o in objs for v in o.data.vertices)
    zmin = min((o.matrix_world @ v.co).z for o in objs for v in o.data.vertices)
    k = hauteur / (zmax - zmin)
    S = Matrix.Translation((0, 0, -zmin * k)) @ Matrix.Scale(k, 4)
    for o in objs:
        o.data.transform(S)
        o['piece'] = piece
        for p in o.data.polygons:
            p.use_smooth = False                     # style Kenney : faces nettes
        _uv_separes(o)
    return objs


def _uv_separes(o):
    """Garde les UV Kenney (lecture de colormap) sous le nom 'kenney' et ajoute la couche 'UV', active, que la
    zone dépliera pour l'atlas : sans ça, le dépliage écrase les UV de la palette."""
    uvs = o.data.uv_layers
    if not uvs or 'kenney' in uvs:
        return
    uvs.new(name='kenney')                            # copie des UV Kenney en 2e couche
    uvs[0].name = 'UV'                                # la 1re couche reste active, même après figer() : c'est elle
    uvs.active_index = 0                              # que la zone déplie et cuit
    uvs[0].active_render = True
    for m in o.data.materials:
        if not (m and m.use_nodes):
            continue
        nt = m.node_tree
        for n in nt.nodes:
            if n.type == 'UVMAP':                     # l'import glTF pointe sur « UVMap », renommée
                n.uv_map = 'kenney'
        for n in [n for n in nt.nodes if n.type == 'TEX_IMAGE']:
            if not n.inputs['Vector'].is_linked:
                uvn = nt.nodes.new('ShaderNodeUVMap')
                uvn.uv_map = 'kenney'
                nt.links.new(uvn.outputs['UV'], n.inputs['Vector'])


CHEVEUX_BLANCS = {'#9b5a41': '#e4e1db', '#915841': '#d6d3cd', '#ab5f41': '#eeebe5', '#a35c41': '#e8e5df'}


def papy(matiere=None):
    """Le papy du quartier : cheveux blancs, lunettes, brandit sa canne vers le match."""
    objs = habitant('character-male-e', 'papy', 'idle', 0.5, 1.5,           # ses lunettes sont d'origine
                    os_tournes={'arm-left': (0, 0, 55)},
                    tenus=[('aid-cane', 'gauche_haut')])            # brandit sa canne vers le match
    recolorer(objs, CHEVEUX_BLANCS, matiere, tol=0.05)
    return objs


def gamin():
    """Le gamin qui supporte : saute de joie (image haute du saut)."""
    return habitant('character-male-a', 'gamin', 'idle', 0.5, 1.12,
                    os_tournes={'arm-left': (0, 0, 60), 'arm-right': (0, 0, -60)})      # les deux bras levés


def voisine():
    """Une voisine qui fait signe au match."""
    return habitant('character-female-b', 'gamin', 'idle', 0.5, 1.45, os_tournes={'arm-right': (0, 0, -45)})
