"""Outils communs de modélisation Blender pour « Les Pans de Bois » (lot 4).

Convention : TOUT le code de modélisation raisonne en repère de JEU
(x est, y haut, z sud, mètres). `gv()` convertit vers l'espace Blender
(Z-up : X -> X, Y -> -Z_jeu, Z -> Y_jeu) ; l'export glTF (Y-up) rend le repère de jeu.

Éclairage et occlusion sont CUITS dans les couleurs de sommets (attribut « Col »,
par coin de face) : le Quest n'a pas d'ombres temps réel.
"""
import bpy, bmesh, math, random, os, sys
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
OUT_ARENA = os.path.join(ROOT, 'assets', 'models', 'arena')
OUT_PROPS = os.path.join(ROOT, 'assets', 'models', 'props')
OUT_TEX = os.path.join(ROOT, 'assets', 'textures')
GRAIN_PATH = os.path.join(OUT_TEX, 'grain.png')
PREVIEW_DIR = '/mnt/project-files/eva-arene/modeles/'


def gv(x, y, z):
    """Repère de jeu -> espace Blender."""
    return Vector((x, -z, y))


def gvec(p):
    return gv(p[0], p[1], p[2])


def lin(c):
    return c ** 2.2


def hexc(h, a=1.0):
    """Couleur sRGB '#rrggbb' -> tuple linéaire RGBA."""
    h = h.lstrip('#')
    r, g, b = (int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
    return (lin(r), lin(g), lin(b), a)


def mulc(c, k):
    return (min(c[0] * k, 1.0), min(c[1] * k, 1.0), min(c[2] * k, 1.0), c[3])


def mixc(a, b, t):
    return tuple(a[i] * (1 - t) + b[i] * t for i in range(4))


# --- Palette (rétro-futur années 80 + Troyes), sRGB ---------------------------------
P = dict(
    bois='#6a4126', bois2='#8a5a34', bois_clair='#9a6a3a', planche='#b07a45', planche2='#c58f55',
    ocre='#f6c25a', ocre2='#eaa845', rouge='#c8323c', rouge2='#a02630', bleu='#3f7fc4', bleu2='#2f66a8',
    sauge='#8fae8b', sauge2='#78977a', creme='#f2e4c2', rose='#e8708a', pierre='#9a9aa2', pierre2='#7e7f88',
    pierre_chaude='#b3a590', brique='#b5513a', brique2='#9b4331', tuile='#c4572f', tuile2='#a8452a',
    ardoise='#4b5266', noir='#17151d', violet='#5b2f8f', violet2='#43226e', cyan='#2de2e6', lime='#d2f53c',
    orange='#f2612d', bleu_eq='#2e86de', jaune='#f4c430', blanc='#f5f3ee', metal='#8d93a3',
    metal_f='#4d5262', laiton='#c9a14a', vert='#3c8d5a', turquoise='#1fb3a8',
)


def C(name):
    return hexc(P[name]) if name in P else hexc(name)


# --- Matériaux -----------------------------------------------------------------------
_grain_img = None


def _grain():
    global _grain_img
    if _grain_img is None:
        _grain_img = bpy.data.images.load(GRAIN_PATH)
        _grain_img.colorspace_settings.name = 'sRGB'
    return _grain_img


NEONS = {'Neon_Blanc': '#ffffff', 'Neon_Lime': '#d2f53c', 'Neon_Cyan': '#2de2e6',
         'Neon_Rose': '#ff3d9a', 'Neon_Ambre': '#ffb02e', 'Neon_Orange': '#f2612d'}
EMISSIVE = set(NEONS)
UNSHADED = set(NEONS) | {'Verre_Garde_Corps', 'Verre_Bouclier'}


def get_mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        if n.type != 'OUTPUT_MATERIAL':
            nt.nodes.remove(n)
    out = nt.nodes['Material Output']
    bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
    nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])
    bsdf.inputs['Specular IOR Level'].default_value = 0.35
    if name in ('Decor_Peint', 'Decor_Metal', 'Balle_Cuir', 'Decor_Brillant'):
        rough, metal = {'Decor_Peint': (0.74, 0.0), 'Decor_Metal': (0.42, 0.45),
                        'Balle_Cuir': (0.5, 0.0), 'Decor_Brillant': (0.28, 0.0)}[name]
        bsdf.inputs['Roughness'].default_value = rough
        bsdf.inputs['Metallic'].default_value = metal
        vc = nt.nodes.new('ShaderNodeVertexColor')
        vc.layer_name = 'Col'
        mix = nt.nodes.new('ShaderNodeMix')
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs[0].default_value = 1.0
        tex = nt.nodes.new('ShaderNodeTexImage')
        tex.image = _grain()
        tex.interpolation = 'Linear'
        nt.links.new(vc.outputs['Color'], mix.inputs[6])
        nt.links.new(tex.outputs['Color'], mix.inputs[7])
        nt.links.new(mix.outputs[2], bsdf.inputs['Base Color'])
    elif name in NEONS:
        col = hexc(NEONS[name])
        bsdf.inputs['Base Color'].default_value = (0.02, 0.02, 0.02, 1)
        bsdf.inputs['Emission Color'].default_value = col
        bsdf.inputs['Emission Strength'].default_value = 1.5
        bsdf.inputs['Roughness'].default_value = 0.4
    elif name == 'Verre_Garde_Corps':
        bsdf.inputs['Base Color'].default_value = hexc('#bff6f8')
        bsdf.inputs['Alpha'].default_value = 0.2
        bsdf.inputs['Roughness'].default_value = 0.15
        bsdf.inputs['Emission Color'].default_value = hexc('#2de2e6')
        bsdf.inputs['Emission Strength'].default_value = 0.08
        m.blend_method = 'BLEND'
    elif name == 'Verre_Bouclier':
        bsdf.inputs['Base Color'].default_value = hexc('#6fd8ff')
        bsdf.inputs['Alpha'].default_value = 0.30
        bsdf.inputs['Roughness'].default_value = 0.1
        bsdf.inputs['Emission Color'].default_value = hexc('#38c8ff')
        bsdf.inputs['Emission Strength'].default_value = 0.8
        m.blend_method = 'BLEND'
    return m


# --- Constructeur de maillage -------------------------------------------------------
LIGHT_SUN = Vector((0.35, -0.45, 0.82)).normalized()   # dir. vers le soleil, espace Blender


def _hemi_dirs(n=10):
    d = []
    for i in range(n):
        u = (i + 0.5) / n
        phi = i * 2.399963
        r = math.sqrt(u)
        d.append(Vector((r * math.cos(phi), r * math.sin(phi), math.sqrt(1 - u))))
    return d


class Builder:
    """Accumule des primitives (coordonnées de jeu), cuit lumière + AO, crée l'objet."""

    def __init__(self, name, mats=('Decor_Peint',), ao=10, ao_dist=0.7, seed=1, uv_scale=1.0, tex_ground_dark=True):
        self.name = name
        self.mats = list(mats)
        assert len(self.mats) <= 2, 'budget : 2 matériaux max par modèle'
        self.bm = bmesh.new()
        self.lay = self.bm.loops.layers.float_color.new('Col')
        self.uvl = self.bm.loops.layers.uv.new('UVMap')
        self.rnd = random.Random(seed)
        self.ao = ao
        self.ao_dist = ao_dist
        self.uv_scale = uv_scale
        self.ground_dark = tex_ground_dark

    # -- interne
    def _mi(self, mat):
        if isinstance(mat, int):
            return mat
        return self.mats.index(mat)

    def _merge(self, t, col, mat=0, smooth=False, colfn=None, jitter=0.05, uv=True, matfn=None):
        mi = self._mi(mat)
        vm = {v: self.bm.verts.new(v.co) for v in t.verts}
        t.normal_update()
        j = 1.0 + (self.rnd.random() - 0.5) * 2 * jitter if jitter else 1.0
        off = (self.rnd.random(), self.rnd.random())
        new = []
        for f in t.faces:
            try:
                nf = self.bm.faces.new([vm[v] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = self._mi(matfn(f)) if matfn else mi
            nf.smooth = smooth
            c = colfn(f) if colfn else col
            c = mulc(c, j)
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for l in nf.loops:
                l[self.lay] = c
                co = l.vert.co
                if ax == 0:
                    u, v = co.y, co.z
                elif ax == 1:
                    u, v = co.x, co.z
                else:
                    u, v = co.x, co.y
                l[self.uvl].uv = (u / self.uv_scale + off[0], v / self.uv_scale + off[1])
            new.append(nf)
        t.free()
        return new

    @staticmethod
    def _xform(t, center, rot=None):
        M = Matrix.Translation(gvec(center))
        if rot is not None:
            M = M @ rot.to_4x4()
        bmesh.ops.transform(t, matrix=M, verts=t.verts)

    @staticmethod
    def ry(deg):
        """Rotation autour de l'axe Y de JEU (sens Godot : +X vers -Z)."""
        return Matrix.Rotation(math.radians(deg), 3, 'Z')

    @staticmethod
    def rx(deg):
        return Matrix.Rotation(math.radians(deg), 3, 'X')

    @staticmethod
    def rz(deg):
        """Rotation autour de l'axe Z de jeu (Blender -Y)."""
        return Matrix.Rotation(math.radians(deg), 3, 'Y')

    # -- primitives
    def box(self, c, s, col, bevel=0.0, seg=1, mat=0, rot=None, colfn=None, jitter=0.05):
        """Pavé centré en c, taille s=(sx,sy,sz) en repère de jeu. rot : Matrix 3x3 Blender (après)."""
        t = bmesh.new()
        r = bmesh.ops.create_cube(t, size=1.0)
        for v in r['verts']:
            v.co = Vector((v.co.x * s[0], v.co.y * s[2], v.co.z * s[1]))
        if bevel > 0:
            bw = min(bevel, min(s) * 0.45)
            bmesh.ops.bevel(t, geom=list(t.edges), offset=bw, segments=seg, affect='EDGES', profile=0.5)
        self._xform(t, c, rot)
        return self._merge(t, col, mat, colfn=colfn, jitter=jitter)

    def box_between(self, p0, p1, w, th, col, bevel=0.0, mat=0, jitter=0.05, roll=0.0):
        """Poutre de section (w=largeur locale X, th=épaisseur locale Y en Blender) entre deux points de jeu."""
        a, b = gvec(p0), gvec(p1)
        d = b - a
        L = d.length
        t = bmesh.new()
        r = bmesh.ops.create_cube(t, size=1.0)
        for v in r['verts']:
            v.co = Vector((v.co.x * w, v.co.y * th, v.co.z * L))
        if bevel > 0:
            bmesh.ops.bevel(t, geom=list(t.edges), offset=min(bevel, min(w, th) * 0.45), segments=1,
                            affect='EDGES', profile=0.5)
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        M = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()
        if roll:
            M = M @ Matrix.Rotation(roll, 4, 'Z')
        bmesh.ops.transform(t, matrix=M, verts=t.verts)
        return self._merge(t, col, mat, jitter=jitter)

    def cyl(self, c, r, h, col, seg=12, r2=None, axis='y', mat=0, smooth=False, caps=True,
            bevel=0.0, colfn=None, jitter=0.04, rot=None):
        """Cylindre/cône centré en c, hauteur h le long de l'axe de jeu `axis`, r (bas) r2 (haut)."""
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=caps, cap_tris=False, segments=seg, radius1=r,
                              radius2=r if r2 is None else r2, depth=h)
        if bevel > 0:
            bmesh.ops.bevel(t, geom=[e for e in t.edges if len(e.link_faces) == 2 and
                                     not all(f.smooth for f in e.link_faces) and e.is_boundary is False
                                     and abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-5],
                            offset=bevel, segments=1, affect='EDGES')
        R = None
        if axis == 'x':
            R = Matrix.Rotation(math.radians(90), 3, 'Y')
        elif axis == 'z':
            R = Matrix.Rotation(math.radians(90), 3, 'X')
        if R is not None:
            bmesh.ops.transform(t, matrix=R.to_4x4(), verts=t.verts)
        self._xform(t, c, rot)
        return self._merge(t, col, mat, smooth=smooth, colfn=colfn, jitter=jitter)

    def cyl_between(self, p0, p1, r, col, seg=8, r2=None, mat=0, smooth=True, jitter=0.03):
        a, b = gvec(p0), gvec(p1)
        d = b - a
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=True, cap_tris=False, segments=seg, radius1=r,
                              radius2=r if r2 is None else r2, depth=d.length)
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        bmesh.ops.transform(t, matrix=Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4(), verts=t.verts)
        return self._merge(t, col, mat, smooth=smooth, jitter=jitter)

    def sphere(self, c, r, col, u=8, v=5, scale=(1, 1, 1), mat=0, smooth=True, rot=None, colfn=None, jitter=0.04, matfn=None):
        t = bmesh.new()
        bmesh.ops.create_uvsphere(t, u_segments=u, v_segments=v, radius=r)
        for vv in t.verts:
            vv.co = Vector((vv.co.x * scale[0], vv.co.y * scale[2], vv.co.z * scale[1]))
        self._xform(t, c, rot)
        return self._merge(t, col, mat, smooth=smooth, colfn=colfn, jitter=jitter, matfn=matfn)

    def poly(self, pts, col, mat=0, smooth=False, double=False, jitter=0.0, up=None):
        """Face plane à partir de points de jeu (sens trigo vu du côté visible). double : 2 faces."""
        t = bmesh.new()
        vs = [t.verts.new(gvec(p)) for p in pts]
        f = t.faces.new(vs)
        if up is not None:
            t.normal_update()
            if (f.normal.z > 0) != up:
                f.normal_flip()
        if double:
            vs2 = [t.verts.new(v.co) for v in f.verts]
            t.faces.new(vs2[::-1])
        return self._merge(t, col, mat, smooth=smooth, jitter=jitter)

    def solid(self, pts8, col, mat=0, jitter=0.04, colfn=None):
        """Hexaèdre à 8 sommets de jeu : 0-3 face du bas (sens trigo vu d'en haut), 4-7 face du haut au-dessus."""
        t = bmesh.new()
        vs = [t.verts.new(gvec(p)) for p in pts8]
        for idx in ((0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)):
            t.faces.new([vs[i] for i in idx])
        bmesh.ops.recalc_face_normals(t, faces=list(t.faces))
        return self._merge(t, col, mat, jitter=jitter, colfn=colfn)

    def ring(self, c, r_in, r_out, h, col, seg=16, axis='y', mat=0, jitter=0.02, col_in=None):
        """Anneau plat (annulus extrudé) : c = centre, h = hauteur le long de l'axe."""
        t = bmesh.new()
        hh = h / 2
        top_o, top_i, bot_o, bot_i = [], [], [], []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            ca, sa = math.cos(a), math.sin(a)
            top_o.append(t.verts.new((r_out * ca, r_out * sa, hh)))
            top_i.append(t.verts.new((r_in * ca, r_in * sa, hh)))
            bot_o.append(t.verts.new((r_out * ca, r_out * sa, -hh)))
            bot_i.append(t.verts.new((r_in * ca, r_in * sa, -hh)))
        for i in range(seg):
            j = (i + 1) % seg
            t.faces.new([top_o[i], top_o[j], top_i[j], top_i[i]])
            t.faces.new([bot_o[i], bot_i[i], bot_i[j], bot_o[j]])
            t.faces.new([bot_o[i], bot_o[j], top_o[j], top_o[i]])
            if r_in > 0:
                t.faces.new([bot_i[i], top_i[i], top_i[j], bot_i[j]])
        R = None
        if axis == 'x':
            R = Matrix.Rotation(math.radians(90), 4, 'Y')
        elif axis == 'z':
            R = Matrix.Rotation(math.radians(90), 4, 'X')
        if R is not None:
            bmesh.ops.transform(t, matrix=R, verts=t.verts)
        self._xform(t, c)
        bmesh.ops.recalc_face_normals(t, faces=list(t.faces))
        return self._merge(t, col, mat, jitter=jitter)

    def disc(self, c, r, col, seg=16, axis='y', mat=0, down=False, jitter=0.0, double=False):
        """Disque plat (une face), normale vers +axe (ou -axe si down)."""
        t = bmesh.new()
        vs = [t.verts.new((r * math.cos(2 * math.pi * i / seg), r * math.sin(2 * math.pi * i / seg), 0))
              for i in range(seg)]
        t.faces.new(vs if not down else vs[::-1])
        if double:
            vs2 = [t.verts.new(v.co) for v in vs]
            t.faces.new(vs2[::-1] if not down else vs2)
        R = None
        if axis == 'x':
            R = Matrix.Rotation(math.radians(90), 4, 'Y')
        elif axis == 'z':
            R = Matrix.Rotation(math.radians(-90), 4, 'X')
        if R is not None:
            bmesh.ops.transform(t, matrix=R, verts=t.verts)
        self._xform(t, c)
        return self._merge(t, col, mat, jitter=jitter)

    # -- finition
    def bake(self):
        bm = self.bm
        bm.normal_update()
        bvh = BVHTree.FromBMesh(bm) if self.ao else None
        dirs = _hemi_dirs(self.ao) if self.ao else []
        for f in bm.faces:
            if self.mats[f.material_index] in UNSHADED:
                for l in f.loops:
                    c = l[self.lay]
                    l[self.lay] = (c[0], c[1], c[2], 1.0)
                continue
            fn = f.normal
            for l in f.loops:
                n = l.vert.normal if f.smooth else fn
                p = l.vert.co
                # lumière douce : ciel (haut) + soleil chaud + rebond au sol, teinte chaude/froide
                up = max(n.z, 0.0)
                sun = max(n.dot(LIGHT_SUN), 0.0)
                k = 0.92 + 0.15 * up + 0.30 * sun
                warm = sun * 0.5
                tint = (0.93 + 0.12 * warm + 0.02 * (1 - warm), 0.96 + 0.03 * warm, 1.04 - 0.14 * warm)
                ao = 1.0
                if bvh:
                    q = n.to_track_quat('Z', 'Y').to_matrix()
                    org = p + n * 0.004
                    occ = 0.0
                    for d in dirs:
                        h = bvh.ray_cast(org, q @ d, self.ao_dist)
                        if h[0] is not None:
                            occ += 1.0 - h[3] / self.ao_dist
                    ao = max(1.0 - 0.35 * occ / len(dirs), 0.72)
                if self.ground_dark:
                    h = max(p.z, 0.0)
                    g = 0.92 + 0.08 * min(h / 0.35, 1.0)
                    ao *= g
                c = l[self.lay]
                s = k * ao
                l[self.lay] = (min(c[0] * s * tint[0], 1.0), min(c[1] * s * tint[1], 1.0),
                               min(c[2] * s * tint[2], 1.0), 1.0)

    def finish(self, name=None, location=(0, 0, 0), bake=True):
        if bake:
            self.bake()
        bm = self.bm
        mesh = bpy.data.meshes.new(name or self.name)
        bm.to_mesh(mesh)
        bm.free()
        for mn in self.mats:
            mesh.materials.append(get_mat(mn))
        mesh.color_attributes.active_color = mesh.color_attributes['Col']
        ob = bpy.data.objects.new(name or self.name, mesh)
        bpy.context.scene.collection.objects.link(ob)
        ob.location = gvec(location)
        return ob


def tri_count(objs):
    n = 0
    for o in objs:
        if o.type != 'MESH':
            continue
        for p in o.data.polygons:
            n += len(p.vertices) - 2
    return n


def mat_names(objs):
    s = []
    for o in objs:
        if o.type != 'MESH':
            continue
        for m in o.data.materials:
            if m.name not in s:
                s.append(m.name)
    return s


def reset_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes):
        bpy.data.meshes.remove(m)


def export(objs, path):
    """Export glb Y-up, matériaux, couleurs de sommets (attribut actif)."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=True,
              export_texcoords=True, export_normals=True, export_materials='EXPORT',
              export_cameras=False, export_lights=False, export_extras=False)
    try:
        bpy.ops.export_scene.gltf(export_vertex_color='ACTIVE', **kw)
    except TypeError:
        bpy.ops.export_scene.gltf(**kw)


def spread_check(objs):
    """Retourne l'emprise (min, max) en repère de JEU de plusieurs objets."""
    mn = [1e9] * 3
    mx = [-1e9] * 3
    for o in objs:
        if o.type != 'MESH':
            continue
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            g = (p.x, p.z, -p.y)
            for i in range(3):
                mn[i] = min(mn[i], g[i])
                mx[i] = max(mx[i], g[i])
    return mn, mx


def empty(name, pos):
    """Marqueur (Empty) exporté comme nœud glTF vide."""
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.location = gvec(pos)
    return e
