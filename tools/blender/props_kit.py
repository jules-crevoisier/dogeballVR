"""Kit de props de décor (DA Knockout City : cartoon rétro 60s, formes arrondies et biseautées, couleurs peintes).

Chaque prop est construit en bmesh (biseaux, tranches, coupes), puis toutes ses pièces sont fusionnées en un seul maillage
« peinture » : couleur de sommet (domaine coin de face, donc rayures nettes possibles) = couleur de la pièce
× occlusion ambiante cuite par lancer de rayons sur tout le prop + le sol, × usure (arêtes vives éclaircies ou écaillées
jusqu'au métal), × crasse au pied, × léger lavis de bruit. Les parties lumineuses restent des objets à part (matériaux
« neon_* » ou matériau émissif doux), que le shader du jeu (kc_toon / kc_pbr) fait briller.

Axes Blender : Z haut, origine au sol au centre du prop, échelle en mètres. Export glTF Y haut.

    python3 -I tools/blender/props_kit.py assets/models/props            # tous les props
    python3 -I tools/blender/props_kit.py assets/models/props cone pneus # quelques-uns
    python3 -I tools/blender/props_kit.py assets/models/props_quest --quest   # versions allégées Quest
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Euler, Matrix, Vector, noise  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

import lib  # noqa: E402
from kc import kmat  # noqa: E402
from organic import vcol_mat  # noqa: E402

TAU = math.pi * 2


# ------------------------------------------------------------------ couleurs
def C(h):
    """Couleur hexadécimale sRGB -> Vector linéaire."""
    return Vector(lib.hex_rgba(h)[:3])


def mix(a, b, t):
    t = max(0.0, min(1.0, t))
    return a * (1 - t) + b * t


def sstep(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def flat(h):
    c = C(h)
    return lambda p, n, f: c


def vgrad(h0, h1, z0, z1):
    """Dégradé vertical (bas -> haut)."""
    a, b = C(h0), C(h1)
    return lambda p, n, f: mix(a, b, sstep(z0, z1, p.z))


# ------------------------------------------------------------------ maillages (bmesh, transformés à la création)
def _new_obj(bm, name="piece"):
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    return ob


def _xf(bm, loc=(0, 0, 0), rot=(0, 0, 0)):
    m = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)


def _bevel(bm, w, seg=2, angle=math.radians(30), profile=0.5):
    if w <= 0:
        return
    edges = [e for e in bm.edges if e.is_manifold and e.calc_face_angle(0) > angle]
    if edges:
        bmesh.ops.bevel(bm, geom=edges, offset=w, offset_type="OFFSET", segments=seg, profile=profile,
                        affect="EDGES", clamp_overlap=True)


def box(size, loc=(0, 0, 0), rot=(0, 0, 0), bev=0.02, seg=2, cuts=0, name="box"):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if cuts:
        bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=cuts, use_grid_fill=True)
    _bevel(bm, bev, seg)
    _xf(bm, loc, rot)
    return _new_obj(bm, name)


def cyl(r, h, loc=(0, 0, 0), rot=(0, 0, 0), n=16, bev=0.0, seg=2, r2=None, name="cyl", caps=True):
    """Cylindre (ou tronc de cône) posé sur loc (base en loc.z, axe Z avant rotation)."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=n, radius1=r, radius2=r if r2 is None else r2, depth=h)
    bmesh.ops.translate(bm, vec=(0, 0, h / 2), verts=bm.verts)
    _bevel(bm, bev, seg, angle=math.radians(40))
    _xf(bm, loc, rot)
    return _new_obj(bm, name)


def sphere(r, loc=(0, 0, 0), sub=2, scale=(1, 1, 1), name="sph"):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    _xf(bm, loc)
    return _new_obj(bm, name)


def uvsphere(r, loc=(0, 0, 0), u=12, v=8, scale=(1, 1, 1), rot=(0, 0, 0), name="uvs"):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    _xf(bm, loc, rot)
    return _new_obj(bm, name)


def lathe(prof, n=24, loc=(0, 0, 0), rot=(0, 0, 0), closed=False, name="lathe", twist=None):
    """Révolution d'un profil [(r, z), ...] autour de Z. r == 0 aux extrémités -> pôle (fermé)."""
    bm = bmesh.new()
    rings = []
    for (r, z) in prof:
        if not callable(r) and r <= 1e-6:
            rings.append([bm.verts.new((0, 0, z))])
            continue
        ring = []
        for i in range(n):
            a = TAU * i / n
            rr = r(a) if callable(r) else r
            ring.append(bm.verts.new((math.cos(a) * rr, math.sin(a) * rr, z)))
        rings.append(ring)
    pairs = list(zip(rings[:-1], rings[1:]))
    if closed:
        pairs.append((rings[-1], rings[0]))
    for ra, rb in pairs:
        for i in range(n):
            j = (i + 1) % n
            if len(ra) == 1:
                bm.faces.new((ra[0], rb[i], rb[j]))
            elif len(rb) == 1:
                bm.faces.new((ra[i], rb[0], ra[j]))
            else:
                bm.faces.new((ra[i], rb[i], rb[j], ra[j]))
    if not closed:
        for ring, flip in ((rings[0], True), (rings[-1], False)):
            if len(ring) > 2:
                f = bm.faces.new(ring[::-1] if flip else ring)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    _xf(bm, loc, rot)
    return _new_obj(bm, name)


def prism(poly, depth, loc=(0, 0, 0), rot=(0, 0, 0), bev=0.02, seg=2, angle=30, name="prism", cuts=0):
    """Polygone 2D [(x, z), ...] dans le plan XZ, extrudé sur Y (centré)."""
    bm = bmesh.new()
    vs = [bm.verts.new((x, -depth / 2, z)) for (x, z) in poly]
    f = bm.faces.new(vs)
    ext = bmesh.ops.extrude_face_region(bm, geom=[f])
    nv = [g for g in ext["geom"] if isinstance(g, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, vec=(0, depth, 0), verts=nv)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if cuts:
        side = [e for e in bm.edges if abs(e.verts[0].co.y - e.verts[1].co.y) > depth * 0.5]
        bmesh.ops.subdivide_edges(bm, edges=side, cuts=cuts, use_grid_fill=False)
    _bevel(bm, bev, seg, angle=math.radians(angle))
    _xf(bm, loc, rot)
    return _new_obj(bm, name)


def fillet(pts, rad, k=4):
    """Arrondit les coins d'une polyligne 3D (arcs de rayon rad, k segments)."""
    pts = [Vector(p) for p in pts]
    out = [pts[0]]
    for i in range(1, len(pts) - 1):
        a, b, c = pts[i - 1], pts[i], pts[i + 1]
        d1, d2 = (a - b).normalized(), (c - b).normalized()
        rr = min(rad, (a - b).length * 0.45, (c - b).length * 0.45)
        p1, p2 = b + d1 * rr, b + d2 * rr
        for s in range(k + 1):
            t = s / k
            q = (1 - t) ** 2 * p1 + 2 * (1 - t) * t * b + t * t * p2
            out.append(q)
    out.append(pts[-1])
    return out


def sweep(path, r, n=10, caps=True, closed=False, name="tube", rfn=None):
    """Tube le long d'une polyligne (repères à transport parallèle). rfn(i, t) -> rayon local."""
    path = [Vector(p) for p in path]
    m = len(path)
    tans = []
    for i in range(m):
        if closed:
            t = path[(i + 1) % m] - path[i - 1]
        else:
            t = path[min(i + 1, m - 1)] - path[max(i - 1, 0)]
        tans.append(t.normalized())
    up = Vector((0, 0, 1)) if abs(tans[0].z) < 0.9 else Vector((1, 0, 0))
    nrm = tans[0].cross(up).normalized()
    bm = bmesh.new()
    rings = []
    for i in range(m):
        if i > 0:
            axis = tans[i - 1].cross(tans[i])
            if axis.length > 1e-6:
                ang = tans[i - 1].angle(tans[i])
                nrm = Matrix.Rotation(ang, 3, axis.normalized()) @ nrm
        bn = tans[i].cross(nrm).normalized()
        rr = rfn(i, i / max(1, m - 1)) if rfn else r
        ring = [bm.verts.new(path[i] + (nrm * math.cos(TAU * j / n) + bn * math.sin(TAU * j / n)) * rr) for j in range(n)]
        rings.append(ring)
    pairs = list(zip(rings[:-1], rings[1:]))
    if closed:
        pairs.append((rings[-1], rings[0]))
    for ra, rb in pairs:
        for j in range(n):
            k = (j + 1) % n
            bm.faces.new((ra[j], ra[k], rb[k], rb[j]))
    if caps and not closed:
        bm.faces.new(rings[0])
        bm.faces.new(rings[-1][::-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return _new_obj(bm, name)


def torus(R, r, loc=(0, 0, 0), rot=(0, 0, 0), seg=24, rseg=8, name="tore", arc=TAU):
    full = abs(arc - TAU) < 1e-6
    cnt = seg if full else seg + 1
    pts = [(math.cos(arc * i / seg) * R, math.sin(arc * i / seg) * R, 0) for i in range(cnt)]
    ob = sweep(pts, r, rseg, caps=not full, closed=full, name=name)
    me = ob.data
    m = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    me.transform(m)
    return ob


def bisect(ob, planes):
    """Coupe le maillage par des plans [(point, normale), ...] (pour des rayures peintes nettes)."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    for co, no in planes:
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector(co), plane_no=Vector(no).normalized(), dist=1e-5)
    bm.to_mesh(ob.data)
    bm.free()
    return ob


def displace(ob, fn):
    """fn(co) -> nouveau co."""
    for v in ob.data.vertices:
        v.co = fn(v.co.copy())
    return ob


def boolean(ob, cutter, op="DIFFERENCE"):
    bpy.context.view_layer.objects.active = ob
    m = ob.modifiers.new("bool", "BOOLEAN")
    m.object = cutter
    m.operation = op
    m.solver = "EXACT"
    with bpy.context.temp_override(object=ob, active_object=ob):
        bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.data.objects.remove(cutter, do_unlink=True)
    return ob


def text_mesh(body, size=0.3, extrude=0.02, bevel=0.0, loc=(0, 0, 0), rot=(0, 0, 0), align="CENTER", res=2, name="texte"):
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = body
    cu.size = size
    cu.extrude = extrude
    cu.bevel_depth = bevel
    cu.bevel_resolution = 1
    cu.resolution_u = res
    cu.align_x = align
    cu.align_y = "CENTER"
    tob = bpy.data.objects.new(name + "_c", cu)
    bpy.context.collection.objects.link(tob)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(tob.evaluated_get(dg))
    bpy.data.objects.remove(tob, do_unlink=True)
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    m = Matrix.Translation(Vector(loc)) @ Euler(rot, "XYZ").to_matrix().to_4x4()
    me.transform(m)
    return ob


# ------------------------------------------------------------------ prop : pièces peintes + lumières, cuisson, export
class Prop:
    GAIN = 0.86   # exposition globale : l'éclairage du jeu (ciel + soleil 1,4) est très lumineux

    def __init__(self, name, ao_dist=0.4, ao_strength=0.7, rays=40, grime_h=0.25):
        self.name = name
        self.parts = []   # (obj, fn, wear, wear_col, grime, noise, groupe)
        self.lights = []
        self.origins = {}   # groupe -> pivot (pièces animables : hélice…)
        self.ao_dist, self.ao_strength, self.rays, self.grime_h = ao_dist, ao_strength, rays, grime_h
        self.rough = {}   # objet -> rugosité PBR rangée dans l'alpha (1 = mat, défaut des props)

    def add(self, ob, fn, wear=0.5, wear_col=None, grime=1.0, noise_amt=0.06, group=None, rough=None):
        """fn(p, n, centre_de_face) -> couleur linéaire (ou hex). wear : éclaircissement des arêtes vives
        (vers wear_col si donné : peinture écaillée jusqu'au métal). group : nom d'un sous-objet séparé (animable)."""
        if isinstance(fn, str):
            fn = flat(fn)
        elif isinstance(fn, Vector):
            fn = (lambda v: lambda p, n, f: v)(fn.copy())
        if rough is not None:
            self.rough[ob.name] = rough
        if isinstance(wear_col, str):
            wear_col = C(wear_col)
        self.parts.append((ob, fn, wear, wear_col, grime, noise_amt, group))
        return ob

    def light(self, ob, kind=None, color=None, strength=1.0):
        """Pièce lumineuse : kind = 'neon_cyan'… (brille fort) ou color + strength (émissif doux, < 1,5)."""
        mt = kmat(kind) if kind else lib.mat("lumiere_" + color.lstrip("#"), color, emissive=strength)
        ob.data.materials.clear()
        ob.data.materials.append(mt)
        self.lights.append(ob)
        return ob

    def _tree(self):
        bm = bmesh.new()
        for ob in [p[0] for p in self.parts] + self.lights:
            bm.from_mesh(ob.data)
        gz = getattr(self, "ground", -0.001)   # sol (occlusion au pied) ; les balles le mettent loin dessous
        g = [bm.verts.new(v) for v in ((-40, -40, gz), (40, -40, gz), (40, 40, gz), (-40, 40, gz))]
        bm.faces.new(g)
        tree = BVHTree.FromBMesh(bm)
        bm.free()
        return tree

    def _paint(self, ob, fn, wear, wear_col, grime, nz, tree, dirs):
        me = ob.data
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.verts.ensure_lookup_table()
        bm.normal_update()
        ao, convex = [], []
        for v in bm.verts:
            n = v.normal
            hit = tot = 0.0
            for d in dirs:
                c = d.dot(n)
                if c < 0:
                    d, c = -d, -c
                loc, _nn, _i, dist = tree.ray_cast(v.co + n * 0.004, d, self.ao_dist)
                if loc is not None:
                    hit += c * (1.0 - 0.5 * dist / self.ao_dist)
                tot += c
            ao.append(1.0 - self.ao_strength * hit / max(tot, 1e-6))
            s = 0.0
            for e in v.link_edges:
                dv = e.other_vert(v).co - v.co
                if dv.length > 1e-6:
                    s += n.dot(dv.normalized())
            convex.append(max(0.0, min(1.0, -s / max(1, len(v.link_edges)) * 2.2)))
        col = bm.loops.layers.float_color.new("Col")
        rough = self.rough.get(ob.name, 1.0)
        tint = Vector((0.55, 0.5, 0.78))   # ombres qui virent au violet (comme le shader)
        grime_c = Vector((0.55, 0.47, 0.42))
        for f in bm.faces:
            fc = f.calc_center_median()
            for lp in f.loops:
                v = lp.vert
                p, n = v.co, v.normal
                c = Vector(fn(p, n, fc))
                cv = convex[v.index]
                if wear > 0:
                    if wear_col is not None:
                        c = mix(c, wear_col, sstep(0.25, 0.7, cv) * wear)
                    else:
                        c = c * (1.0 + 0.55 * wear * cv)
                a = ao[v.index]
                c = Vector([c[k] * (tint[k] + (1 - tint[k]) * a) * a ** 0.35 for k in range(3)])
                if grime > 0:
                    gz = 1.0 - sstep(0.0, self.grime_h, p.z)
                    c = Vector([c[k] * (1 - grime * 0.55 * gz * (1 - grime_c[k])) for k in range(3)])
                c *= (0.93 + 0.1 * max(-1.0, min(1.0, n.z))) * self.GAIN
                if nz > 0:
                    c *= 1.0 + nz * (noise.noise(p * 2.7) + 0.5 * noise.noise(p * 7.1))
                lp[col] = (max(0, c.x), max(0, c.y), max(0, c.z), rough)
        bm.to_mesh(me)
        bm.free()
        me.color_attributes.active_color = me.color_attributes["Col"]
        me.materials.clear()
        me.materials.append(vcol_mat())

    def bake(self):
        tree = self._tree()
        rnd = random.Random(11)
        dirs = []
        while len(dirs) < self.rays:
            d = Vector((rnd.gauss(0, 1), rnd.gauss(0, 1), rnd.gauss(0, 1)))
            if d.length > 1e-3:
                dirs.append(d.normalized())
        groups = {}
        for (ob, fn, wear, wear_col, grime, nz, group) in self.parts:
            self._paint(ob, fn, wear, wear_col, grime, nz, tree, dirs)
            groups.setdefault(group, []).append(ob)
        out = []
        for group, objs in groups.items():
            bpy.ops.object.select_all(action="DESELECT")
            for o in objs:
                o.select_set(True)
            bpy.context.view_layer.objects.active = objs[0]
            if len(objs) > 1:
                bpy.ops.object.join()
            body = objs[0]
            nm = self.name if group is None else group
            body.name = nm
            body.data.name = nm
            if group in self.origins:
                o = Vector(self.origins[group])
                body.data.transform(Matrix.Translation(-o))
                body.location = o
            if getattr(self, "soft", False):
                body.data.shade_smooth()   # surface lisse (balles) : pas de normales pondérées, qui marquent les arêtes de l'icosphère
            else:
                _shade(body)
            out.append(body)
        for lo in self.lights:
            _shade(lo)
        return out + self.lights


def _shade(ob, angle=75):
    me = ob.data
    me.shade_smooth()
    try:
        me.set_sharp_from_angle(angle=math.radians(angle))
    except Exception:
        pass
    bpy.context.view_layer.objects.active = ob
    w = ob.modifiers.new("wn", "WEIGHTED_NORMAL")
    w.keep_sharp = True
    w.weight = 50
    with bpy.context.temp_override(object=ob, active_object=ob):
        bpy.ops.object.modifier_apply(modifier=w.name)


_REG = []


def prop(f):
    """Décorateur : enregistre une fonction de prop dans PROPS (ordre de déclaration)."""
    _REG.append(f)
    return f


# ------------------------------------------------------------------ palette du kit
PAL = {
    "beton": "#C2BCB4", "beton_bas": "#9A938F", "jaune": "#F4C431", "encre": "#2A2C3B", "acier": "#B9C0CE",
    "rouille": "#9A5A3A", "bois": "#C98A4B", "bois_f": "#94592F", "orange": "#FF6A1A", "blanc": "#F2EFE6",
    "creme": "#F1E3C2", "teal": "#2B8C99", "rouge": "#D9473A", "vert": "#3F9A62", "vert_f": "#2C6E4B",
    "bleu": "#3C78C8", "gomme": "#3B3C49", "metal_f": "#4A5068",
}


# ====================================================================== PROPS PBR SCULPTÉS AAA
import kc_sculpt  # noqa: E402

_ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
_TEX_DIR = os.path.join(_ROOT, "assets", "textures")


def _tex(name: str):
    p = os.path.join(_TEX_DIR, name)
    return p if os.path.exists(p) else None


def _smooth(ob):
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def _assign(ob, mat):
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    return ob


def _sharp_bevel(ob, angle=62):
    me = ob.data
    me.shade_smooth()
    try:
        me.set_sharp_from_angle(angle=math.radians(angle))
    except Exception:
        pass
    return ob


def _sbox(size, loc=(0, 0, 0), rot=(0, 0, 0), bev=0.015, seg=1, cuts=0, mat=None, name="sbox", wobble=0.0, drop_bot=False):
    ob = box(size, loc, rot, bev=bev, seg=seg, cuts=cuts, name=name)
    if wobble > 0:
        displace(ob, lambda co: co + Vector((
            wobble * noise.noise(co * 6.5),
            wobble * noise.noise(co * 6.5 + Vector((11.0, 3.0, 7.0))),
            wobble * 0.5 * noise.noise(co * 6.5 + Vector((2.0, 17.0, 5.0))),
        )))
    if drop_bot:
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bot = [f for f in bm.faces if f.normal.z < -0.85]
        if bot:
            bmesh.ops.delete(bm, geom=bot, context="FACES")
        bm.to_mesh(ob.data)
        bm.free()
    _sharp_bevel(ob, 62)
    if mat:
        _assign(ob, mat)
    return ob


def _scyl(r, h, loc=(0, 0, 0), rot=(0, 0, 0), n=12, bev=0.0, seg=1, r2=None, mat=None, name="scyl", caps=True):
    ob = cyl(r, h, loc, rot, n=n, bev=bev, seg=seg, r2=r2, name=name, caps=caps)
    _sharp_bevel(ob, 62)
    if mat:
        _assign(ob, mat)
    return ob


def _sprism(poly, depth, loc=(0, 0, 0), rot=(0, 0, 0), bev=0.012, seg=1, angle=35, mat=None, name="sprism"):
    ob = prism(poly, depth, loc, rot, bev=bev, seg=seg, angle=angle, name=name)
    _sharp_bevel(ob, 62)
    if mat:
        _assign(ob, mat)
    return ob


def _slathe(prof, n=16, loc=(0, 0, 0), rot=(0, 0, 0), closed=False, mat=None, name="slathe", smooth=True):
    ob = lathe(prof, n=n, loc=loc, rot=rot, closed=closed, name=name)
    if smooth:
        _smooth(ob)
    else:
        _sharp_bevel(ob, 62)
    if mat:
        _assign(ob, mat)
    return ob


def _hose(pts, r, mat=None, radii=None, bevel_res=1, res_u=4, name="Hose", close=False):
    return kc_sculpt.curve_tube(
        pts, radius=r, radii=radii, bevel_res=bevel_res, res_u=res_u, mat=mat, name=name, close=close
    )


def _img_mat(name, key, tint=None, rough=0.75, metallic=0.0, scale=1.0, use_orm=True):
    alb = _tex(f"{key}_alb.png")
    if not alb:
        return kc_sculpt.make_painterly_mat(name, tint or "#9096A8", rough_a=rough, metallic=metallic)
    nrm = _tex(f"{key}_nrm.png")
    orm = _tex(f"{key}_orm.png") if use_orm else None
    return kc_sculpt.make_image_mat(name, alb, nrm, orm, rough=rough, metallic=metallic, scale=scale, tint=tint)


def _pmat(name, ca, cb=None, rough_a=0.72, rough_b=None, metallic=0.0, noise_scale=8.0, bump_strength=0.18, bump_scale=16.0):
    return kc_sculpt.make_painterly_mat(
        name, ca, cb, rough_a=rough_a, rough_b=rough_b, metallic=metallic,
        noise_scale=noise_scale, bump_strength=bump_strength, bump_scale=bump_scale,
    )


def _camber_slat(length, width, thick, loc, rot_x=0.0, camber_y=0.014, camber_z=0.010, segs=4, mat=None, name="Slat"):
    """Latte de bois galbée ergonomiquement (légèrement courbée en arc + chanfrein doux)."""
    bm = bmesh.new()
    hw, ht = width * 0.5, thick * 0.5
    rings = []
    for i in range(segs + 1):
        u = i / segs
        x = -length * 0.5 + u * length
        arch = math.sin(u * math.pi)
        yc = camber_y * arch
        zc = camber_z * arch
        pts = [
            (x, -hw, -ht * 0.75 + zc),
            (x, -hw * 0.92, ht + zc),
            (x, hw * 0.92, ht + zc),
            (x, hw, -ht * 0.75 + zc),
        ]
        rings.append([bm.verts.new((px, py + yc, pz)) for (px, py, pz) in pts])
    for ra, rb in zip(rings[:-1], rings[1:]):
        for j in range(4):
            k = (j + 1) % 4
            bm.faces.new((ra[j], ra[k], rb[k], rb[j]))
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    m = Matrix.Translation(Vector(loc)) @ Euler((rot_x, 0, 0), "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    _sharp_bevel(ob, 55)
    if mat:
        _assign(ob, mat)
    return ob


def round_poly(pts, r, k=3):
    """Polygone 2D fermé aux coins arrondis."""
    out = []
    m = len(pts)
    for i in range(m):
        a, b, c = Vector(pts[i - 1]), Vector(pts[i]), Vector(pts[(i + 1) % m])
        d1, d2 = (a - b).normalized(), (c - b).normalized()
        rr = min(r, (a - b).length * 0.45, (c - b).length * 0.45)
        p1, p2 = b + d1 * rr, b + d2 * rr
        for s in range(k + 1):
            t = s / k
            q = (1 - t) ** 2 * p1 + 2 * (1 - t) * t * b + t * t * p2
            out.append((q.x, q.y))
    return out


# ====================================================================== MATÉRIAUX SPÉCIAUX SHADER
def _mat_jersey_concrete():
    name = "jersey_concrete_chevron"
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    # Béton de base (concrete_kc)
    alb_p = _tex("concrete_kc_alb.png")
    nrm_p = _tex("concrete_kc_nrm.png")
    if alb_p:
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (0.7, 0.7, 0.7)
        nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])
        ta = nt.nodes.new("ShaderNodeTexImage")
        ia = bpy.data.images.load(alb_p, check_existing=True)
        ia.colorspace_settings.name = "sRGB"
        ta.image = ia
        ta.projection = "BOX"
        ta.projection_blend = 0.25
        nt.links.new(mp.outputs["Vector"], ta.inputs["Vector"])

        tint = nt.nodes.new("ShaderNodeMix")
        tint.data_type = "RGBA"
        tint.blend_type = "MULTIPLY"
        tint.inputs["Factor"].default_value = 1.0
        tint.inputs["B"].default_value = kc_sculpt.hex_lin("#CFC8BE")
        nt.links.new(ta.outputs["Color"], tint.inputs["A"])
        conc_col = tint.outputs["Result"]

        if nrm_p:
            tn = nt.nodes.new("ShaderNodeTexImage")
            im_n = bpy.data.images.load(nrm_p, check_existing=True)
            im_n.colorspace_settings.name = "Non-Color"
            tn.image = im_n
            tn.projection = "BOX"
            tn.projection_blend = 0.25
            nt.links.new(mp.outputs["Vector"], tn.inputs["Vector"])
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nm.inputs["Strength"].default_value = 0.9
            nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    else:
        ns = nt.nodes.new("ShaderNodeTexNoise")
        ns.inputs["Scale"].default_value = 6.0
        nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])
        conc_mix = nt.nodes.new("ShaderNodeMix")
        conc_mix.data_type = "RGBA"
        conc_mix.inputs["A"].default_value = kc_sculpt.hex_lin("#7A736D")
        conc_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#A69E94")
        nt.links.new(ns.outputs["Fac"], conc_mix.inputs["Factor"])
        conc_col = conc_mix.outputs["Result"]

    # Bande de chevrons jaune/encre entre Z=0.42 et Z=0.66
    gt_lo = nt.nodes.new("ShaderNodeMath")
    gt_lo.operation = "GREATER_THAN"
    gt_lo.inputs[1].default_value = 0.42
    nt.links.new(sep.outputs["Z"], gt_lo.inputs[0])

    lt_hi = nt.nodes.new("ShaderNodeMath")
    lt_hi.operation = "LESS_THAN"
    lt_hi.inputs[1].default_value = 0.66
    nt.links.new(sep.outputs["Z"], lt_hi.inputs[0])

    ax = nt.nodes.new("ShaderNodeMath")
    ax.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["X"], ax.inputs[0])
    lt_x = nt.nodes.new("ShaderNodeMath")
    lt_x.operation = "LESS_THAN"
    lt_x.inputs[1].default_value = 0.94
    nt.links.new(ax.outputs["Value"], lt_x.inputs[0])

    bmask1 = nt.nodes.new("ShaderNodeMath")
    bmask1.operation = "MULTIPLY"
    nt.links.new(gt_lo.outputs["Value"], bmask1.inputs[0])
    nt.links.new(lt_hi.outputs["Value"], bmask1.inputs[1])
    bmask = nt.nodes.new("ShaderNodeMath")
    bmask.operation = "MULTIPLY"
    nt.links.new(bmask1.outputs["Value"], bmask.inputs[0])
    nt.links.new(lt_x.outputs["Value"], bmask.inputs[1])

    # Chevrons symétriques en |X| + Z
    add_xz = nt.nodes.new("ShaderNodeMath")
    add_xz.operation = "ADD"
    nt.links.new(ax.outputs["Value"], add_xz.inputs[0])
    nt.links.new(sep.outputs["Z"], add_xz.inputs[1])

    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.wave_type = "BANDS"
    wv.bands_direction = "X"
    wv.wave_profile = "SAW"
    wv.inputs["Scale"].default_value = 2.1
    wv.inputs["Distortion"].default_value = 0.35
    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(add_xz.outputs["Value"], comb.inputs["X"])
    nt.links.new(comb.outputs["Vector"], wv.inputs["Vector"])

    cr = nt.nodes.new("ShaderNodeValToRGB")
    cr.color_ramp.interpolation = "CONSTANT"
    cr.color_ramp.elements[0].color = kc_sculpt.hex_lin("#242638")
    e1 = cr.color_ramp.elements.new(0.50)
    e1.color = kc_sculpt.hex_lin("#F0BC2C")
    nt.links.new(wv.outputs["Fac"], cr.inputs["Fac"])

    final = nt.nodes.new("ShaderNodeMix")
    final.data_type = "RGBA"
    nt.links.new(bmask.outputs["Value"], final.inputs["Factor"])
    nt.links.new(conc_col, final.inputs["A"])
    nt.links.new(cr.outputs["Color"], final.inputs["B"])
    nt.links.new(final.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Roughness"].default_value = 0.80
    return m


def _mat_drum_painted():
    name = "bidon_paint_mat"
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 9.0
    ns.inputs["Detail"].default_value = 6.0
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    # Corps bleu canard rétro-60s + bande crème centrale + usure acier/rouille
    body_mix = nt.nodes.new("ShaderNodeMix")
    body_mix.data_type = "RGBA"
    body_mix.inputs["A"].default_value = kc_sculpt.hex_lin("#194F66")
    body_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#267290")
    nt.links.new(ns.outputs["Fac"], body_mix.inputs["Factor"])

    # Bande crème Z in [0.68, 0.80] ou [0.42, 0.48]
    gt1 = nt.nodes.new("ShaderNodeMath"); gt1.operation = "GREATER_THAN"; gt1.inputs[1].default_value = 0.69
    lt1 = nt.nodes.new("ShaderNodeMath"); lt1.operation = "LESS_THAN"; lt1.inputs[1].default_value = 0.80
    nt.links.new(sep.outputs["Z"], gt1.inputs[0]); nt.links.new(sep.outputs["Z"], lt1.inputs[0])
    b1 = nt.nodes.new("ShaderNodeMath"); b1.operation = "MULTIPLY"
    nt.links.new(gt1.outputs["Value"], b1.inputs[0]); nt.links.new(lt1.outputs["Value"], b1.inputs[1])

    gt2 = nt.nodes.new("ShaderNodeMath"); gt2.operation = "GREATER_THAN"; gt2.inputs[1].default_value = 0.42
    lt2 = nt.nodes.new("ShaderNodeMath"); lt2.operation = "LESS_THAN"; lt2.inputs[1].default_value = 0.48
    nt.links.new(sep.outputs["Z"], gt2.inputs[0]); nt.links.new(sep.outputs["Z"], lt2.inputs[0])
    b2 = nt.nodes.new("ShaderNodeMath"); b2.operation = "MULTIPLY"
    nt.links.new(gt2.outputs["Value"], b2.inputs[0]); nt.links.new(lt2.outputs["Value"], b2.inputs[1])

    band = nt.nodes.new("ShaderNodeMath"); band.operation = "MAXIMUM"
    nt.links.new(b1.outputs["Value"], band.inputs[0]); nt.links.new(b2.outputs["Value"], band.inputs[1])

    stripe_mix = nt.nodes.new("ShaderNodeMix")
    stripe_mix.data_type = "RGBA"
    stripe_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#CFB688")
    nt.links.new(band.outputs["Value"], stripe_mix.inputs["Factor"])
    nt.links.new(body_mix.outputs["Result"], stripe_mix.inputs["A"])

    # Coulures de rouille légères
    ns_rust = nt.nodes.new("ShaderNodeTexNoise")
    ns_rust.inputs["Scale"].default_value = 6.5
    ns_rust.inputs["Detail"].default_value = 5.0
    mp_r = nt.nodes.new("ShaderNodeMapping")
    mp_r.inputs["Scale"].default_value = (4.0, 4.0, 0.7)
    nt.links.new(tc.outputs["Object"], mp_r.inputs["Vector"])
    nt.links.new(mp_r.outputs["Vector"], ns_rust.inputs["Vector"])
    rmap = nt.nodes.new("ShaderNodeMapRange")
    rmap.inputs["From Min"].default_value = 0.56
    rmap.inputs["From Max"].default_value = 0.72
    nt.links.new(ns_rust.outputs["Fac"], rmap.inputs["Value"])

    final = nt.nodes.new("ShaderNodeMix")
    final.data_type = "RGBA"
    final.inputs["B"].default_value = kc_sculpt.hex_lin("#854B2E")
    nt.links.new(rmap.outputs["Result"], final.inputs["Factor"])
    nt.links.new(stripe_mix.outputs["Result"], final.inputs["A"])
    nt.links.new(final.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Roughness"].default_value = 0.44
    bsdf.inputs["Metallic"].default_value = 0.34

    bmp = nt.nodes.new("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = 0.20
    bmp.inputs["Distance"].default_value = 0.008
    nt.links.new(ns.outputs["Fac"], bmp.inputs["Height"])
    nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def _mat_tire_tread(stripe_hex: str | None = None, inv_mat=None):
    """Matériau pneu caoutchouc sculpté avec bande de roulement à crans et liseré flanc optionnel."""
    tag = (stripe_hex or "none").lstrip("#")
    name = f"tire_mat_{tag}_{id(inv_mat) & 0xFFFF}"
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (1.6, 1.6, 1.6)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])

    # Base rubber_kc
    alb_p = _tex("rubber_kc_alb.png")
    nrm_p = _tex("rubber_kc_nrm.png")
    if alb_p:
        ta = nt.nodes.new("ShaderNodeTexImage")
        ia = bpy.data.images.load(alb_p, check_existing=True)
        ia.colorspace_settings.name = "sRGB"
        ta.image = ia
        ta.projection = "BOX"
        ta.projection_blend = 0.25
        nt.links.new(mp.outputs["Vector"], ta.inputs["Vector"])
        tint = nt.nodes.new("ShaderNodeMix")
        tint.data_type = "RGBA"
        tint.blend_type = "MULTIPLY"
        tint.inputs["Factor"].default_value = 1.0
        tint.inputs["B"].default_value = kc_sculpt.hex_lin("#3E414F")
        nt.links.new(ta.outputs["Color"], tint.inputs["A"])
        base_col = tint.outputs["Result"]
    else:
        base_col = None

    # Sculpture de bande de roulement en coordonnée locale du pneu (via Mapping inv_mat)
    mp_loc = nt.nodes.new("ShaderNodeMapping")
    if inv_mat is not None:
        mp_loc.vector_type = "POINT"
        loc, rot_q, scl = inv_mat.decompose()
        mp_loc.inputs["Location"].default_value = tuple(loc)
        mp_loc.inputs["Rotation"].default_value = tuple(rot_q.to_euler("XYZ"))
        mp_loc.inputs["Scale"].default_value = tuple(scl)
    nt.links.new(tc.outputs["Object"], mp_loc.inputs["Vector"])

    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(mp_loc.outputs["Vector"], sep.inputs["Vector"])

    # Rayon r = hypot(x, y)
    x2 = nt.nodes.new("ShaderNodeMath"); x2.operation = "POWER"; x2.inputs[1].default_value = 2.0
    y2 = nt.nodes.new("ShaderNodeMath"); y2.operation = "POWER"; y2.inputs[1].default_value = 2.0
    nt.links.new(sep.outputs["X"], x2.inputs[0]); nt.links.new(sep.outputs["Y"], y2.inputs[0])
    r2 = nt.nodes.new("ShaderNodeMath"); r2.operation = "ADD"
    nt.links.new(x2.outputs["Value"], r2.inputs[0]); nt.links.new(y2.outputs["Value"], r2.inputs[1])
    rad = nt.nodes.new("ShaderNodeMath"); rad.operation = "SQRT"
    nt.links.new(r2.outputs["Value"], rad.inputs[0])

    # Crans radiaux sur la bande extérieure (r > 0.31)
    at2 = nt.nodes.new("ShaderNodeMath"); at2.operation = "ARCTAN2"
    nt.links.new(sep.outputs["Y"], at2.inputs[0]); nt.links.new(sep.outputs["X"], at2.inputs[1])
    wv_tread = nt.nodes.new("ShaderNodeTexWave")
    wv_tread.wave_type = "BANDS"
    wv_tread.bands_direction = "X"
    wv_tread.inputs["Scale"].default_value = 3.2
    wv_tread.inputs["Distortion"].default_value = 0.0
    comb_a = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(at2.outputs["Value"], comb_a.inputs["X"])
    nt.links.new(sep.outputs["Z"], comb_a.inputs["Y"])
    nt.links.new(comb_a.outputs["Vector"], wv_tread.inputs["Vector"])

    tread_zone = nt.nodes.new("ShaderNodeMapRange")
    tread_zone.inputs["From Min"].default_value = 0.305
    tread_zone.inputs["From Max"].default_value = 0.328
    nt.links.new(rad.outputs["Value"], tread_zone.inputs["Value"])

    tread_bump = nt.nodes.new("ShaderNodeMath"); tread_bump.operation = "MULTIPLY"
    nt.links.new(tread_zone.outputs["Result"], tread_bump.inputs[0])
    nt.links.new(wv_tread.outputs["Fac"], tread_bump.inputs[1])

    cur_col = base_col
    if cur_col is None:
        cur_col = nt.nodes.new("ShaderNodeRGB")
        cur_col.outputs[0].default_value = kc_sculpt.hex_lin("#353744")
        cur_col = cur_col.outputs[0]

    # Assombrit les rainures de la bande de roulement
    dark_tread = nt.nodes.new("ShaderNodeMix")
    dark_tread.data_type = "RGBA"
    dark_tread.inputs["B"].default_value = kc_sculpt.hex_lin("#1D1F28")
    nt.links.new(tread_bump.outputs["Value"], dark_tread.inputs["Factor"])
    nt.links.new(cur_col, dark_tread.inputs["A"])
    out_col = dark_tread.outputs["Result"]

    if stripe_hex:
        gt_r = nt.nodes.new("ShaderNodeMath"); gt_r.operation = "GREATER_THAN"; gt_r.inputs[1].default_value = 0.258
        lt_r = nt.nodes.new("ShaderNodeMath"); lt_r.operation = "LESS_THAN"; lt_r.inputs[1].default_value = 0.282
        nt.links.new(rad.outputs["Value"], gt_r.inputs[0]); nt.links.new(rad.outputs["Value"], lt_r.inputs[0])
        rmask = nt.nodes.new("ShaderNodeMath"); rmask.operation = "MULTIPLY"
        nt.links.new(gt_r.outputs["Value"], rmask.inputs[0]); nt.links.new(lt_r.outputs["Value"], rmask.inputs[1])

        az = nt.nodes.new("ShaderNodeMath"); az.operation = "ABSOLUTE"
        nt.links.new(sep.outputs["Z"], az.inputs[0])
        gt_z = nt.nodes.new("ShaderNodeMath"); gt_z.operation = "GREATER_THAN"; gt_z.inputs[1].default_value = 0.088
        nt.links.new(az.outputs["Value"], gt_z.inputs[0])
        smask = nt.nodes.new("ShaderNodeMath"); smask.operation = "MULTIPLY"
        nt.links.new(rmask.outputs["Value"], smask.inputs[0]); nt.links.new(gt_z.outputs["Value"], smask.inputs[1])

        smix = nt.nodes.new("ShaderNodeMix")
        smix.data_type = "RGBA"
        smix.inputs["B"].default_value = kc_sculpt.hex_lin(stripe_hex)
        nt.links.new(smask.outputs["Value"], smix.inputs["Factor"])
        nt.links.new(out_col, smix.inputs["A"])
        out_col = smix.outputs["Result"]

    nt.links.new(out_col, bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.68

    bmp = nt.nodes.new("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = 0.55
    bmp.inputs["Distance"].default_value = 0.012
    nt.links.new(tread_bump.outputs["Value"], bmp.inputs["Height"])
    if nrm_p:
        tn = nt.nodes.new("ShaderNodeTexImage")
        im_n = bpy.data.images.load(nrm_p, check_existing=True)
        im_n.colorspace_settings.name = "Non-Color"
        tn.image = im_n
        tn.projection = "BOX"
        tn.projection_blend = 0.25
        nt.links.new(mp.outputs["Vector"], tn.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.7
        nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bmp.inputs["Normal"])
    nt.links.new(bmp.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def _mat_crosswalk_asphalt():
    """Asphalte + dents de requin jaunes sur les rampes + 7 bandes blanches usées."""
    name = "passage_asphalt_mat"
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])

    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (0.35, 0.35, 0.35)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])

    alb_p = _tex("asphalt_kc_alb.png")
    nrm_p = _tex("asphalt_kc_nrm.png")
    if alb_p:
        ta = nt.nodes.new("ShaderNodeTexImage")
        ia = bpy.data.images.load(alb_p, check_existing=True)
        ia.colorspace_settings.name = "sRGB"
        ta.image = ia
        ta.projection = "BOX"
        ta.projection_blend = 0.2
        nt.links.new(mp.outputs["Vector"], ta.inputs["Vector"])
        tint = nt.nodes.new("ShaderNodeMix")
        tint.data_type = "RGBA"
        tint.blend_type = "MULTIPLY"
        tint.inputs["Factor"].default_value = 1.0
        tint.inputs["B"].default_value = kc_sculpt.hex_lin("#D8D8E4")
        nt.links.new(ta.outputs["Color"], tint.inputs["A"])
        asph_col = tint.outputs["Result"]
        if nrm_p:
            tn = nt.nodes.new("ShaderNodeTexImage")
            im_n = bpy.data.images.load(nrm_p, check_existing=True)
            im_n.colorspace_settings.name = "Non-Color"
            tn.image = im_n
            tn.projection = "BOX"
            tn.projection_blend = 0.2
            nt.links.new(mp.outputs["Vector"], tn.inputs["Vector"])
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nm.inputs["Strength"].default_value = 0.85
            nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    else:
        ns = nt.nodes.new("ShaderNodeTexNoise")
        ns.inputs["Scale"].default_value = 4.0
        nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])
        mix_a = nt.nodes.new("ShaderNodeMix")
        mix_a.data_type = "RGBA"
        mix_a.inputs["A"].default_value = kc_sculpt.hex_lin("#383A48")
        mix_a.inputs["B"].default_value = kc_sculpt.hex_lin("#4D4F60")
        nt.links.new(ns.outputs["Fac"], mix_a.inputs["Factor"])
        asph_col = mix_a.outputs["Result"]

    # Dents de requin jaunes sur les rampes calculées analytiquement (netteté pixel 512px)
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])

    # x_shift = x + 2.0 ; pingpong(x_shift, 0.25) * 4.0 -> profil triangle 0..1..0 sur période 0.5 m
    add_x = nt.nodes.new("ShaderNodeMath"); add_x.operation = "ADD"; add_x.inputs[1].default_value = 2.0
    nt.links.new(sep.outputs["X"], add_x.inputs[0])
    pp = nt.nodes.new("ShaderNodeMath"); pp.operation = "PINGPONG"; pp.inputs[1].default_value = 0.25
    nt.links.new(add_x.outputs["Value"], pp.inputs[0])
    tri_h = nt.nodes.new("ShaderNodeMath"); tri_h.operation = "MULTIPLY"; tri_h.inputs[1].default_value = 4.0
    nt.links.new(pp.outputs["Value"], tri_h.inputs[0])

    ay = nt.nodes.new("ShaderNodeMath"); ay.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["Y"], ay.inputs[0])
    vv = nt.nodes.new("ShaderNodeMapRange")
    vv.clamp = False
    vv.inputs["From Min"].default_value = 2.08
    vv.inputs["From Max"].default_value = 1.70
    vv.inputs["To Min"].default_value = 0.0
    vv.inputs["To Max"].default_value = 1.0
    nt.links.new(ay.outputs["Value"], vv.inputs["Value"])

    lt_tri = nt.nodes.new("ShaderNodeMath"); lt_tri.operation = "LESS_THAN"
    nt.links.new(vv.outputs["Result"], lt_tri.inputs[0])
    nt.links.new(tri_h.outputs["Value"], lt_tri.inputs[1])

    gt_y = nt.nodes.new("ShaderNodeMath"); gt_y.operation = "GREATER_THAN"; gt_y.inputs[1].default_value = 1.68
    nt.links.new(ay.outputs["Value"], gt_y.inputs[0])
    lt_y = nt.nodes.new("ShaderNodeMath"); lt_y.operation = "LESS_THAN"; lt_y.inputs[1].default_value = 2.08
    nt.links.new(ay.outputs["Value"], lt_y.inputs[0])

    ax = nt.nodes.new("ShaderNodeMath"); ax.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["X"], ax.inputs[0])
    lt_x = nt.nodes.new("ShaderNodeMath"); lt_x.operation = "LESS_THAN"; lt_x.inputs[1].default_value = 1.98
    nt.links.new(ax.outputs["Value"], lt_x.inputs[0])

    m1 = nt.nodes.new("ShaderNodeMath"); m1.operation = "MULTIPLY"
    nt.links.new(lt_tri.outputs["Value"], m1.inputs[0]); nt.links.new(gt_y.outputs["Value"], m1.inputs[1])
    m2 = nt.nodes.new("ShaderNodeMath"); m2.operation = "MULTIPLY"
    nt.links.new(lt_y.outputs["Value"], m2.inputs[0]); nt.links.new(lt_x.outputs["Value"], m2.inputs[1])
    tooth_raw = nt.nodes.new("ShaderNodeMath"); tooth_raw.operation = "MULTIPLY"
    nt.links.new(m1.outputs["Value"], tooth_raw.inputs[0]); nt.links.new(m2.outputs["Value"], tooth_raw.inputs[1])

    # Usure organique sur la peinture routière
    ns_wear = nt.nodes.new("ShaderNodeTexNoise")
    ns_wear.inputs["Scale"].default_value = 3.2
    ns_wear.inputs["Detail"].default_value = 5.0
    nt.links.new(tc.outputs["Object"], ns_wear.inputs["Vector"])
    wmap = nt.nodes.new("ShaderNodeMapRange")
    wmap.inputs["From Min"].default_value = 0.25
    wmap.inputs["From Max"].default_value = 0.65
    wmap.inputs["To Min"].default_value = 0.70
    wmap.inputs["To Max"].default_value = 1.0
    nt.links.new(ns_wear.outputs["Fac"], wmap.inputs["Value"])

    y_mask = nt.nodes.new("ShaderNodeMath"); y_mask.operation = "MULTIPLY"
    nt.links.new(tooth_raw.outputs["Value"], y_mask.inputs[0]); nt.links.new(wmap.outputs["Result"], y_mask.inputs[1])

    mix2 = nt.nodes.new("ShaderNodeMix")
    mix2.data_type = "RGBA"
    mix2.inputs["B"].default_value = kc_sculpt.hex_lin("#ECC034")
    nt.links.new(y_mask.outputs["Value"], mix2.inputs["Factor"])
    nt.links.new(asph_col, mix2.inputs["A"])
    nt.links.new(mix2.outputs["Result"], bsdf.inputs["Base Color"])

    bsdf.inputs["Roughness"].default_value = 0.78
    return m


# ====================================================================== 18 PROPS URBAINS
@prop
def barriere_jersey():
    """Séparateur béton architectural avec fentes, usure organique, chevrons jaune/encre, anses rebar & plaques acier."""
    L = 2.0
    prof = [
        (-0.32, 0.0), (0.32, 0.0), (0.32, 0.07), (0.21, 0.29), (0.13, 0.78),
        (0.11, 0.82), (-0.11, 0.82), (-0.13, 0.78), (-0.21, 0.29), (-0.32, 0.07),
    ]
    body = prism(prof, L, rot=(0, 0, math.pi / 2), bev=0.0, name="Corps")
    for sx in (-0.55, 0.55):
        boolean(body, box((0.28, 1.0, 0.20), (sx, 0, 0.0), bev=0.0))
    bm = bmesh.new()
    bm.from_mesh(body.data)
    _bevel(bm, 0.028, 1, angle=math.radians(28))
    bm.to_mesh(body.data)
    bm.free()
    displace(body, lambda co: co + Vector((0, 0.005 * noise.noise(co * 5.0) * (1.0 if abs(co.y) > 0.06 else 0.0), 0.003 * noise.noise(co * 7.0))))
    _sharp_bevel(body, 60)
    _assign(body, _mat_jersey_concrete())

    mat_rebar = _pmat("jersey_rebar", "#8E5136", "#5D3320", rough_a=0.72, metallic=0.25, bump_strength=0.25)
    mat_steel = _pmat("jersey_steel", "#A6B0C4", "#5F667A", rough_a=0.38, metallic=0.38, bump_strength=0.14)
    objs = [body]
    for sx in (-0.6, 0.6):
        pts = [(sx - 0.07, 0.0, 0.81), (sx - 0.055, 0.0, 0.875), (sx, 0.0, 0.895), (sx + 0.055, 0.0, 0.875), (sx + 0.07, 0.0, 0.81)]
        objs.append(_hose(pts, 0.016, mat=mat_rebar, bevel_res=1, res_u=3, name=f"Anse{sx}"))

    for sx in (-1, 1):
        objs.append(_sbox((0.03, 0.20, 0.50), (sx * (L / 2 + 0.005), 0, 0.42), bev=0.010, seg=1, mat=mat_steel))
        for zz in (0.25, 0.59):
            objs.append(_sbox((0.06, 0.10, 0.07), (sx * (L / 2 + 0.03), 0, zz), bev=0.012, seg=1, mat=mat_steel))
            objs.append(_scyl(0.022, 0.07, (sx * (L / 2 + 0.03), 0, zz - 0.06), n=6, mat=mat_steel))
    return objs, [], {"ao_dist": 0.40}


@prop
def caisse_bois():
    """Caisse de transport 1 m : ossature bois texturée wood_kc, panneaux lattes, écharpes, coins acier & rivets."""
    S, t = 1.0, 0.11
    h = S * 0.5
    mat_frame = _img_mat("crate_frame", "wood_kc", tint="#A97444", rough=0.76, scale=1.2)
    mat_plank = _img_mat("crate_plank", "wood_kc", tint="#D6A16B", rough=0.72, scale=1.4)
    mat_diag = _img_mat("crate_diag", "wood_kc", tint="#C58E58", rough=0.74, scale=1.3)
    mat_steel = _pmat("crate_steel", "#5A6278", "#3B4154", rough_a=0.40, metallic=0.38, bump_strength=0.16)
    mat_core = _pmat("crate_core", "#2D1D14", "#22150F", rough_a=0.92, bump_strength=0.05)

    objs = [_sbox((S - 0.10, S - 0.10, S - 0.10), (0, 0, h), bev=0.0, mat=mat_core)]

    # 4 poteaux verticaux + 4 longerons bas + 4 longerons hauts
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(_sbox((t, t, S), (sx * (h - t * 0.5), sy * (h - t * 0.5), h), bev=0.014, seg=1, mat=mat_frame, wobble=0.002))
    for sz in (-1, 1):
        zz = h + sz * (h - t * 0.5)
        for sy in (-1, 1):
            objs.append(_sbox((S - 2 * t + 0.004, t, t), (0, sy * (h - t * 0.5), zz), bev=0.012, seg=1, mat=mat_frame))
        for sx in (-1, 1):
            objs.append(_sbox((t, S - 2 * t + 0.004, t), (sx * (h - t * 0.5), 0, zz), bev=0.012, seg=1, mat=mat_frame))

    # Panneaux sculptés en 3 planches chanfreinées par face (légère variation organique)
    inner = S - 2 * t
    np_ = 3
    pw = inner / np_
    rnd = random.Random(8)
    for face in ("+x", "-x", "+y", "-y", "+z"):
        for i in range(np_):
            off = -inner * 0.5 + pw * (i + 0.5)
            th = 0.032 + rnd.uniform(-0.003, 0.004)
            d = h - th * 0.5 - 0.018
            if face in ("+x", "-x"):
                s = 1 if face == "+x" else -1
                loc, sz_b = (s * d, 0, h + off), (th, inner + 0.006, pw - 0.014)
            elif face in ("+y", "-y"):
                s = 1 if face == "+y" else -1
                loc, sz_b = (0, s * d, h + off), (inner + 0.006, th, pw - 0.014)
            else:
                loc, sz_b = (0, off, h + d), (inner + 0.006, pw - 0.014, th)
            objs.append(_sbox(sz_b, loc, bev=0.005, seg=1, mat=mat_plank, wobble=0.0018, drop_bot=(face == "+z")))

    # Écharpes en diagonale sur les 4 faces
    diag = math.hypot(inner, inner) - 0.06
    ang = math.atan2(inner, inner)
    for face in ("+x", "-x", "+y", "-y"):
        sgn = 1 if face[0] == "+" else -1
        d = h - 0.016
        flip = rnd.choice((-1, 1))
        if face[1] == "x":
            o = _sbox((0.038, diag, 0.095), (sgn * d, 0, h), rot=(flip * ang, 0, 0), bev=0.0, seg=1, mat=mat_diag)
        else:
            o = _sbox((diag, 0.038, 0.095), (0, sgn * d, h), rot=(0, flip * ang, 0), bev=0.0, seg=1, mat=mat_diag)
        objs.append(o)

    # Coins acier chanfreinés
    for sx in (-1, 1):
        for sy in (-1, 1):
            for z in (0.068, S - 0.068):
                objs.append(_sbox((0.145, 0.145, 0.145), (sx * (h - 0.066), sy * (h - 0.066), z), bev=0.0, seg=1, mat=mat_steel))

    return objs, [], {"ao_dist": 0.28}


@prop
def bidon():
    """Fût métallique 200 L sculpté avec cerclages roulés, bosses organiques, coulures de rouille et bondes acier."""
    R, H = 0.29, 0.88
    prof = [
        (0.0, 0.012), (0.268, 0.012), (0.272, 0.0), (0.295, 0.006), (0.299, 0.032), (0.287, 0.048), (R, 0.062),
        (R, 0.245), (0.303, 0.265), (0.308, 0.290), (0.303, 0.315), (R, 0.335),
        (R, 0.545), (0.303, 0.565), (0.308, 0.590), (0.303, 0.615), (R, 0.635),
        (R, 0.805), (0.287, 0.833), (0.299, 0.852), (0.295, H), (0.272, H - 0.004), (0.262, H - 0.020), (0.0, H - 0.020),
    ]
    ob = _slathe(prof, n=24, mat=_mat_drum_painted(), name="Fut", smooth=True)
    rnd = random.Random(5)
    dents = [(rnd.uniform(0, TAU), rnd.uniform(0.15, 0.74), rnd.uniform(0.08, 0.12), rnd.uniform(0.014, 0.024)) for _ in range(4)]

    def dent(co):
        r = math.hypot(co.x, co.y)
        if r > 0.24 and 0.06 < co.z < 0.83:
            a = math.atan2(co.y, co.x)
            k = 1.0
            for da, dz, dr, dd in dents:
                dist = math.hypot((a - da + math.pi) % TAU - math.pi, (co.z - dz) / R) * R
                if dist < dr:
                    k -= dd * (1.0 - dist / dr) ** 2 / r
            co.x *= k
            co.y *= k
        return co
    displace(ob, dent)
    _smooth(ob)

    mat_bung = _pmat("bidon_bung", "#B4BCCF", "#6B7285", rough_a=0.35, metallic=0.40)
    objs = [ob]
    for bx, by, rr in ((0.15, 0.06, 0.04), (-0.17, -0.02, 0.028)):
        objs.append(_scyl(rr, 0.020, (bx, by, H - 0.02), n=8, bev=0.005, seg=1, mat=mat_bung))
        objs.append(_scyl(rr * 0.5, 0.030, (bx, by, H - 0.02), n=6, mat=mat_bung))
    return objs, [], {"ao_dist": 0.25}


def _tire_obj(M, R=0.34, r_in=0.20, hw=0.115, n=16, mat=None):
    top = [
        (R, 0.0), (R, 0.045), (R - 0.008, hw - 0.025), (R - 0.032, hw - 0.002),
        (0.285, hw + 0.002), (0.232, hw - 0.015), (r_in + 0.006, hw - 0.048), (r_in, 0.0),
    ]
    bot = [(r, -z) for (r, z) in reversed(top[1:-1])]
    prof = top + bot
    ob = lathe(prof, n=n, closed=True, name="Pneu")
    ob.data.transform(M)
    _smooth(ob)
    if mat:
        _assign(ob, mat)
    return ob


@prop
def pile_pneus():
    """4 pneus sculptés avec flancs arrondis, sculptures de bande de roulement et usure caoutchouc (rubber_kc)."""
    rnd = random.Random(2)
    hw, n = 0.115, 16
    stack = [(0.0, 0.0, 0.0), (0.045, -0.03, 0.4), (-0.03, 0.025, 0.85)]
    stripes = ["#F0B92A", None, "#FF6A1A"]
    objs = []
    for i, (dx, dy, rz) in enumerate(stack):
        z = hw + i * (2 * hw - 0.004)
        rot = (rnd.uniform(-0.035, 0.035), rnd.uniform(-0.035, 0.035), rz)
        M = Matrix.Translation(Vector((dx, dy, z))) @ Euler(rot, "XYZ").to_matrix().to_4x4()
        mat = _mat_tire_tread(stripes[i], M.inverted())
        objs.append(_tire_obj(M, n=n, mat=mat))
    M_lean = Matrix.Translation((0.47, 0.06, 0.345)) @ Euler((0, math.radians(-74), 0.25), "XYZ").to_matrix().to_4x4()
    objs.append(_tire_obj(M_lean, n=n, mat=_mat_tire_tread("#EAE4D6", M_lean.inverted())))
    return objs, [], {"ao_dist": 0.30}


@prop
def cone():
    """Cône de chantier souple : semelle caoutchouc rubber_kc + corps orange légèrement courbé à deux colliers blancs."""
    mat_base = _img_mat("cone_rubber", "rubber_kc", tint="#393D4E", rough=0.68, scale=2.0)
    base = _sbox((0.40, 0.40, 0.036), (0, 0, 0.018), bev=0.018, seg=1, mat=mat_base, name="Semelle")

    # Matériau cône : bandes blanches réfléchissantes entre Z=0.27..0.41 et Z=0.52..0.585
    m = bpy.data.materials.new("cone_body_mat")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Object"], sep.inputs["Vector"])
    ns = nt.nodes.new("ShaderNodeTexNoise")
    ns.inputs["Scale"].default_value = 9.0
    ns.inputs["Detail"].default_value = 5.0
    nt.links.new(tc.outputs["Object"], ns.inputs["Vector"])

    org_mix = nt.nodes.new("ShaderNodeMix")
    org_mix.data_type = "RGBA"
    org_mix.inputs["A"].default_value = kc_sculpt.hex_lin("#DF4F10")
    org_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#FF7424")
    nt.links.new(ns.outputs["Fac"], org_mix.inputs["Factor"])

    def band(z0, z1):
        g = nt.nodes.new("ShaderNodeMath"); g.operation = "GREATER_THAN"; g.inputs[1].default_value = z0
        l = nt.nodes.new("ShaderNodeMath"); l.operation = "LESS_THAN"; l.inputs[1].default_value = z1
        nt.links.new(sep.outputs["Z"], g.inputs[0]); nt.links.new(sep.outputs["Z"], l.inputs[0])
        b = nt.nodes.new("ShaderNodeMath"); b.operation = "MULTIPLY"
        nt.links.new(g.outputs["Value"], b.inputs[0]); nt.links.new(l.outputs["Value"], b.inputs[1])
        return b.outputs["Value"]

    band_tot = nt.nodes.new("ShaderNodeMath"); band_tot.operation = "MAXIMUM"
    nt.links.new(band(0.275, 0.415), band_tot.inputs[0])
    nt.links.new(band(0.520, 0.585), band_tot.inputs[1])

    col_mix = nt.nodes.new("ShaderNodeMix")
    col_mix.data_type = "RGBA"
    col_mix.inputs["B"].default_value = kc_sculpt.hex_lin("#ECE9E0")
    nt.links.new(band_tot.outputs["Value"], col_mix.inputs["Factor"])
    nt.links.new(org_mix.outputs["Result"], col_mix.inputs["A"])
    nt.links.new(col_mix.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.44

    prof = [
        (0.0, 0.036), (0.188, 0.036), (0.190, 0.052), (0.160, 0.070), (0.130, 0.200),
        (0.115, 0.275), (0.088, 0.415), (0.070, 0.520), (0.058, 0.585),
        (0.036, 0.705), (0.031, 0.712), (0.022, 0.712), (0.020, 0.688), (0.0, 0.688),
    ]
    cone_ob = _slathe(prof, n=18, mat=m, name="Cone", smooth=True)
    # Souplesse organique : légère cambrure PVC
    displace(cone_ob, lambda co: co + Vector((0.012 * max(0.0, co.z - 0.1) ** 1.6, 0.006 * max(0.0, co.z - 0.1) ** 1.6, 0.0)))
    return [base, cone_ob], [], {"ao_dist": 0.18}


@prop
def banc_parc():
    """Banc de parc 1,86 m : lattes de bois galbées ergonomiques (wood_kc) + pieds/accoudoirs fonte volute (curve_tube)."""
    mat_iron = _pmat("banc_iron", "#2C504A", "#1C3531", rough_a=0.45, rough_b=0.60, metallic=0.35, noise_scale=12.0, bump_strength=0.18)
    mat_wood = _img_mat("banc_wood", "wood_kc", tint="#C58B52", rough=0.68, scale=1.4)
    mat_foot = _pmat("banc_foot", "#252935", "#191C26", rough_a=0.65, metallic=0.20)
    mat_bolt = _pmat("banc_bolt", "#A6B0C4", "#747E94", rough_a=0.35, metallic=0.40)

    objs = []
    for sx in (-0.78, 0.78):
        def yz(pts, sx=sx):
            return [(sx, y, z) for (y, z) in pts]

        # Accoudoir & pied avant en volute gracieuse
        arm = yz([(-0.29, 0.03), (-0.23, 0.36), (-0.27, 0.62), (-0.08, 0.675), (0.10, 0.635), (0.14, 0.56)])
        back = yz([(0.27, 0.03), (0.17, 0.39), (0.215, 0.62), (0.30, 0.935)])
        rail = yz([(-0.27, 0.39), (0.0, 0.382), (0.21, 0.37)])
        objs.append(_hose(arm, 0.026, mat=mat_iron, bevel_res=1, res_u=4, name=f"Arm{sx}"))
        objs.append(_hose(back, 0.028, mat=mat_iron, bevel_res=1, res_u=4, name=f"Back{sx}"))
        objs.append(_hose(rail, 0.022, mat=mat_iron, bevel_res=1, res_u=3, name=f"Rail{sx}"))
        objs.append(sphere(0.036, (sx, 0.30, 0.935), sub=1))
        _assign(objs[-1], mat_iron)
        for fy in (-0.29, 0.27):
            objs.append(_sbox((0.085, 0.125, 0.038), (sx, fy, 0.019), bev=0.012, seg=1, mat=mat_foot))

    # Arche centrale en volute sous l'assise (sommet relevé pour compenser le lissage NURBS et ancrer TieC)
    cy = [(0, -0.20, 0.0), (0, -0.15, 0.27), (0, 0.0, 0.445), (0, 0.15, 0.27), (0, 0.20, 0.0)]
    objs.append(_hose(cy, 0.020, mat=mat_iron, bevel_res=1, res_u=4, name="ArcheC"))
    objs.append(_hose([(0, -0.26, 0.385), (0, 0.20, 0.37)], 0.018, mat=mat_iron, bevel_res=1, res_u=2, name="TieC"))

    # 4 lattes d'assise galbées + 3 lattes de dossier ergonomiques
    L = 1.86
    for i in range(4):
        y = -0.245 + i * 0.105
        z = 0.422 - i * 0.008
        objs.append(_camber_slat(L, 0.086, 0.034, (0, y, z), rot_x=math.radians(-4), camber_y=0.0, camber_z=0.010, segs=4, mat=mat_wood))
        for sx in (-0.78, 0.78):
            objs.append(_scyl(0.011, 0.008, (sx, y, z + 0.022), n=6, mat=mat_bolt))
    for i in range(3):
        t = 0.30 + i * 0.25
        y = 0.215 + (0.30 - 0.215) * t - 0.045
        z = 0.62 + (0.93 - 0.62) * t - 0.05
        objs.append(_camber_slat(L, 0.082, 0.032, (0, y, z), rot_x=math.radians(-75), camber_y=0.014, camber_z=0.0, segs=4, mat=mat_wood))

    return objs, [], {"ao_dist": 0.30}


@prop
def jardiniere():
    """Bac en béton architectural mouluré (concrete_kc) + terreau sculpté + buissons organiques (foliage_cluster + foliage_kc)."""
    W, D, H = 1.2, 0.62, 0.50
    mat_base = _img_mat("jard_plinth", "concrete_kc", tint="#7D524A", rough=0.84, scale=1.1)
    mat_body = _img_mat("jard_body", "concrete_kc", tint="#CF6E4F", rough=0.80, scale=1.2)
    mat_rim = _img_mat("jard_rim", "concrete_kc", tint="#E4D3B8", rough=0.72, scale=1.2)
    mat_soil = _pmat("jard_soil", "#3E2B21", "#261A13", rough_a=0.94, noise_scale=14.0, bump_strength=0.36)
    mat_fol = _img_mat("jard_foliage", "foliage_kc", tint="#F0FAEA", rough=0.66, scale=1.5)

    objs = [
        _sbox((W - 0.08, D - 0.08, 0.08), (0, 0, 0.04), bev=0.016, seg=1, mat=mat_base),
        _sbox((W, D, H - 0.16), (0, 0, 0.08 + (H - 0.16) * 0.5), bev=0.032, seg=2, mat=mat_body, wobble=0.002),
    ]
    for i in (-2, -1, 1, 2):
        for sy in (-1, 1):
            objs.append(_sbox((0.048, 0.026, 0.22), (i * 0.24, sy * (D * 0.5 + 0.002), 0.25), bev=0.010, seg=1, mat=mat_base))

    # Rebord architectural mouluré
    for sy in (-1, 1):
        objs.append(_sbox((W + 0.08, 0.10, 0.09), (0, sy * (D * 0.5 - 0.01), H - 0.045), bev=0.024, seg=2, mat=mat_rim))
    for sx in (-1, 1):
        objs.append(_sbox((0.10, D - 0.10, 0.09), (sx * (W * 0.5 - 0.01), 0, H - 0.045), bev=0.024, seg=2, mat=mat_rim))

    soil = box((W - 0.12, D - 0.12, 0.06), (0, 0, H - 0.07), bev=0.0, cuts=2, name="Terreau")
    displace(soil, lambda co: co + Vector((0, 0, 0.018 * noise.noise(co * 8.5))) if co.z > H - 0.05 else co)
    _smooth(soil)
    _assign(soil, mat_soil)
    objs.append(soil)

    # Vrais buissons feuillus organiques multi-lobes ancrés solidement dans le terreau
    z_soil = H - 0.04
    bush_l = kc_sculpt.foliage_cluster(center=(-0.22, 0.0, H + 0.18), radius=0.31, lobes=5, seed=11, mat=mat_fol, name="BuissonG")
    bush_r = kc_sculpt.foliage_cluster(center=(0.24, 0.0, H + 0.15), radius=0.28, lobes=5, seed=23, mat=mat_fol, name="BuissonD")

    def _seat_bush(ob, cx):
        mw = ob.matrix_world.copy()
        min_z = min((mw @ v.co).z for v in ob.data.vertices)
        z_anchor = z_soil - 0.04
        for v in ob.data.vertices:
            w = mw @ v.co
            w.x = max(-0.58, min(0.58, cx + (w.x - cx) * 1.10))
            w.y = max(-0.30, min(0.30, w.y * 0.90))
            w.z = z_anchor + (w.z - min_z) * 1.28
            v.co = w
        ob.matrix_world = Matrix.Identity(4)
        ob.data.update()

    _seat_bush(bush_l, -0.22)
    _seat_bush(bush_r, 0.24)
    objs.extend([bush_l, bush_r])

    # Petites fleurs colorées nichées directement à la surface réelle des lobes supérieurs
    fl_cols = ["#FF6FA8", "#FFD84A", "#FFF3E6"]
    fl_mats = [_pmat(f"fl_{i}", c, rough_a=0.45, bump_strength=0.08) for i, c in enumerate(fl_cols)]
    bush_pts = [
        (v.co.copy(), v.normal.copy())
        for ob in (bush_l, bush_r)
        for v in ob.data.vertices
        if v.co.z > z_soil + 0.24 and abs(v.co.y) < 0.22
    ]
    targets_x = [-0.40, -0.24, -0.09, 0.08, 0.24, 0.39]
    for i, tx in enumerate(targets_x):
        side_y = -0.08 if (i % 2 == 0) else 0.08
        if bush_pts:
            p, n = min(bush_pts, key=lambda pn: (pn[0].x - tx) ** 2 + (pn[0].y - side_y) ** 2 - pn[0].z * 0.15)
            fpos = p + n * 0.004
        else:
            fpos = Vector((tx, side_y, z_soil + 0.30))
        fl = sphere(0.028, tuple(fpos), sub=1, scale=(1.0, 1.0, 0.65), name=f"Fleur{i}")
        _assign(fl, fl_mats[i % 3])
        objs.append(fl)

    return objs, [], {"ao_dist": 0.35}


@prop
def tuyaux():
    """Trois conduites industrielles courbes (curve_tube) sur traverses béton, brides boulonnées et vanne à volant."""
    pipes = [
        (-0.34, 0.098, "#E2A62A", "#9E6E14", [(-1.6, -0.34, 0.33), (-0.2, -0.34, 0.33), (0.85, -0.34, 0.33), (1.05, -0.34, 0.55), (1.05, -0.34, 1.55)]),
        (0.0, 0.084, "#C8483A", "#8A2B22", [(-1.6, 0.0, 0.33), (0.0, 0.0, 0.33), (1.6, 0.0, 0.33)]),
        (0.34, 0.116, "#2F7F93", "#1D5260", [(-1.6, 0.34, 0.35), (0.50, 0.34, 0.35), (0.85, 0.34, 0.25), (0.85, 0.34, -0.20)]),
    ]
    mat_iron = _pmat("tuyaux_iron", "#4F556B", "#313647", rough_a=0.42, metallic=0.38)
    mat_steel = _pmat("tuyaux_steel", "#B2BACD", "#778096", rough_a=0.34, metallic=0.40)
    mat_red = _pmat("tuyaux_valve", "#DC4A3D", "#9B2C24", rough_a=0.40, metallic=0.25)
    mat_conc = _img_mat("tuyaux_conc", "concrete_kc", tint="#9C958B", rough=0.84, scale=0.9)

    objs = []
    for idx, (y, r, ca, cb, path) in enumerate(pipes):
        pmat = _pmat(f"pipe_{idx}", ca, cb, rough_a=0.42, rough_b=0.58, metallic=0.30, noise_scale=6.0, bump_strength=0.14)
        objs.append(_hose(path, r, mat=pmat, bevel_res=1, res_u=3 if idx != 1 else 1, name=f"Conduite{idx}"))
        flanges = [(Vector((-1.57, y, path[0][2])), (0, math.pi / 2, 0)), (Vector((0.35, y, path[0][2])), (0, math.pi / 2, 0))]
        if idx == 0:
            flanges.append((Vector((1.05, y, 1.10)), (0, 0, 0)))
        for fpos, frot in flanges:
            objs.append(_scyl(r * 1.42, 0.055, fpos, frot, n=10, mat=pmat))
            for k in range(3):
                a = TAU * k / 3 + 0.5
                if frot == (0, 0, 0):
                    q = fpos + Vector((math.cos(a) * r * 1.2, math.sin(a) * r * 1.2, -0.01))
                    objs.append(_scyl(0.015, 0.075, q, n=4, mat=mat_iron))
                else:
                    q = fpos + Vector((-0.01, math.cos(a) * r * 1.2, math.sin(a) * r * 1.2))
                    objs.append(_scyl(0.015, 0.075, q, (0, math.pi / 2, 0), n=4, mat=mat_iron))

    top = Vector((1.05, -0.34, 1.55))
    objs.append(_scyl(0.115, 0.075, top + Vector((0, 0, -0.04)), n=10, bev=0.010, seg=1, mat=mat_iron))
    objs.append(_scyl(0.024, 0.16, top, n=6, mat=mat_steel))
    wh_pts = [(top.x + math.cos(TAU * i / 10) * 0.16, top.y + math.sin(TAU * i / 10) * 0.16, top.z + 0.16) for i in range(10)]
    objs.append(_hose(wh_pts, 0.021, mat=mat_red, bevel_res=0, res_u=1, name="Volant", close=True))
    for k in range(4):
        a = TAU * k / 4
        objs.append(_hose([top + Vector((0, 0, 0.16)), top + Vector((math.cos(a) * 0.16, math.sin(a) * 0.16, 0.16))], 0.013, mat=mat_red, bevel_res=0, res_u=1, name=f"Spoke{k}"))

    for x in (-1.15, 0.0):
        objs.append(_sbox((0.32, 1.2, 0.20), (x, 0, 0.10), bev=0.018, seg=1, mat=mat_conc, drop_bot=True))
        for y, r, _, _, path in pipes:
            cpts = [(x, y + math.cos(math.pi * i / 5) * (r + 0.016), path[0][2] + math.sin(math.pi * i / 5) * (r + 0.016)) for i in range(6)]
            objs.append(_hose(cpts, 0.015, mat=mat_iron, bevel_res=0, res_u=1, name="Collier"))

    objs.append(_scyl(0.20, 0.05, (0.85, 0.34, 0.0), n=10, bev=0.010, seg=1, mat=mat_iron))
    return objs, [], {"ao_dist": 0.35}


@prop
def transformateur():
    """Poste de transformation : socle béton, armoire vert sauge bombée, portes, ailettes, isolateurs céramique."""
    W, D, H = 1.2, 0.85, 1.25
    mat_pad = _img_mat("trans_pad", "concrete_kc", tint="#9C948A", rough=0.84, scale=0.9)
    mat_green = _pmat("trans_green", "#407E60", "#2A5842", rough_a=0.46, rough_b=0.62, metallic=0.28, noise_scale=6.0, bump_strength=0.16)
    mat_dark = _pmat("trans_dark", "#343948", "#232734", rough_a=0.52, metallic=0.32)
    mat_brass = _pmat("trans_brass", "#E0AA32", "#A8761A", rough_a=0.35, metallic=0.38)
    mat_steel = _pmat("trans_steel", "#C4CBD8", "#8891A5", rough_a=0.35, metallic=0.40)
    mat_yel = _pmat("trans_warn", "#F2BE2C", "#D09B1A", rough_a=0.42)
    mat_ink = _pmat("trans_ink", "#1E2030", "#141622", rough_a=0.60)
    mat_ceram = _pmat("trans_ceram", "#964E30", "#6B341E", rough_a=0.26, rough_b=0.38, metallic=0.05, bump_strength=0.10)

    objs = [_sbox((W + 0.4, D + 0.4, 0.14), (0, 0, 0.07), bev=0.022, seg=1, mat=mat_pad, drop_bot=True)]
    objs.append(_sbox((W, D, H), (0, 0, 0.14 + H * 0.5), bev=0.042, seg=1, mat=mat_green, wobble=0.002))
    roof = _sbox((W + 0.12, D + 0.12, 0.08), (0, 0, 0.14 + H + 0.04), bev=0.028, seg=1, mat=mat_green)
    displace(roof, lambda co: co + Vector((0, 0, 0.032 * (1.0 - (co.x / (W * 0.5 + 0.06)) ** 2) if co.z > H + 0.17 else 0.0)))
    objs.append(roof)

    fy = -D * 0.5 - 0.012
    for sx in (-1, 1):
        objs.append(_sbox((W * 0.5 - 0.09, 0.024, H - 0.22), (sx * (W * 0.25 - 0.005), fy, 0.14 + H * 0.5), bev=0.008, seg=1, mat=mat_green))
        for zz in (0.42, 1.12):
            objs.append(_scyl(0.020, 0.12, (sx * (W * 0.5 - 0.035), fy - 0.01, zz), n=6, mat=mat_dark))
    objs.append(_sbox((0.035, 0.05, 0.22), (0.06, fy - 0.03, 0.82), bev=0.008, seg=1, mat=mat_steel))
    objs.append(_sbox((0.07, 0.03, 0.08), (-0.06, fy - 0.02, 0.82), bev=0.0, mat=mat_brass))
    objs.append(_hose([(-0.082, fy - 0.02, 0.86), (-0.082, fy - 0.02, 0.895), (-0.038, fy - 0.02, 0.895), (-0.038, fy - 0.02, 0.86)], 0.007, mat=mat_steel, bevel_res=0, res_u=1, name="AnseCadenas"))

    tri = [(-0.13, -0.11), (0.13, -0.11), (0.0, 0.12)]
    objs.append(_sprism(tri, 0.012, (0.0, fy - 0.018, 1.13), bev=0.0, angle=50, mat=mat_yel))
    bolt = [(-0.01, 0.07), (0.035, 0.07), (0.005, 0.0), (0.04, 0.0), (-0.03, -0.085), (-0.005, -0.015), (-0.04, -0.015)]
    objs.append(_sprism(bolt, 0.010, (0.0, fy - 0.024, 1.11), bev=0.0, mat=mat_ink))

    for sx in (-1, 1):
        x = sx * (W * 0.5 + 0.012)
        objs.append(_sbox((0.028, 0.50, 0.42), (x, 0.05, 0.75), bev=0.0, mat=mat_dark))
        for k in range(5):
            objs.append(_sbox((0.024, 0.44, 0.042), (x + sx * 0.018, 0.05, 0.60 + k * 0.075), rot=(0, sx * math.radians(-35), 0), bev=0.0, mat=mat_green))

    for k in range(7):
        x = -0.45 + k * 0.15
        objs.append(_sbox((0.030, 0.14, H - 0.40), (x, D * 0.5 + 0.065, 0.14 + H * 0.5 - 0.05), bev=0.0, mat=mat_green))

    for x in (-0.32, 0.0, 0.32):
        base = Vector((x, 0.10, 0.14 + H + 0.06))
        prof = [(0.0, 0.0), (0.05, 0.0)]
        z = 0.0
        for _ in range(2):
            prof += [(0.038, z + 0.025), (0.075, z + 0.04), (0.075, z + 0.06), (0.038, z + 0.085)]
            z += 0.085
        prof += [(0.028, z + 0.035), (0.0, z + 0.035)]
        objs.append(_slathe(prof, n=8, loc=base, mat=mat_ceram, name=f"Isolateur{x}"))
        objs.append(_scyl(0.012, 0.07, base + Vector((0, 0, z + 0.02)), n=5, mat=mat_steel))

    return objs, [], {"ao_dist": 0.35}


@prop
def clim():
    """Climatisation rétro-60s : caisson crème bombé, grille & hélice sculptée, gaines frigorifiques courbes (curve_tube)."""
    W, D, H = 1.25, 0.95, 0.80
    mat_rail = _pmat("clim_rail", "#4D536B", "#353A4C", rough_a=0.44, metallic=0.38)
    mat_cream = _pmat("clim_cream", "#C9BFA9", "#988D79", rough_a=0.48, rough_b=0.65, metallic=0.18, noise_scale=7.0, bump_strength=0.16)
    mat_dark = _pmat("clim_dark", "#2E3340", "#1E222C", rough_a=0.58, metallic=0.25)
    mat_pit = _pmat("clim_pit", "#141720", "#101219", rough_a=0.90)
    mat_blade = _pmat("clim_blade", "#9EA6B8", "#70788A", rough_a=0.36, metallic=0.38)
    mat_box = _pmat("clim_ebox", "#B8AB92", "#8E826C", rough_a=0.52, metallic=0.20)
    mat_yel = _pmat("clim_lbl", "#F0B92A", "#D0981A", rough_a=0.45)
    mat_pipe = _img_mat("clim_pipe", "rubber_kc", tint="#383C4C", rough=0.60, scale=2.0)
    mat_cop = _pmat("clim_copper", "#C67E4C", "#8F542D", rough_a=0.36, metallic=0.38)

    objs = []
    for sy in (-1, 1):
        objs.append(_sbox((W + 0.2, 0.12, 0.10), (0, sy * (D * 0.5 - 0.12), 0.05), bev=0.0, mat=mat_rail, drop_bot=True))
    objs.append(_sbox((W, D, H), (0, 0, 0.10 + H * 0.5), bev=0.055, seg=2, mat=mat_cream, wobble=0.002))

    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(_sbox((0.085, 0.085, H + 0.02), (sx * (W * 0.5 - 0.02), sy * (D * 0.5 - 0.02), 0.10 + H * 0.5), bev=0.0, mat=mat_rail))

    zt = 0.10 + H
    fc = Vector((0.05, 0.0, zt))
    shroud_prof = [(0.36, -0.01), (0.42, 0.0), (0.45, 0.03), (0.44, 0.07), (0.40, 0.08), (0.37, 0.06), (0.36, -0.01)]
    objs.append(_slathe(shroud_prof[:-1], n=16, loc=fc, closed=True, mat=mat_cream, name="BagueVent"))
    objs.append(_scyl(0.36, 0.01, fc + Vector((0, 0, -0.05)), n=12, mat=mat_pit))

    objs.append(_scyl(0.065, 0.065, fc + Vector((0, 0, -0.05)), n=8, mat=mat_dark))
    for k in range(5):
        a = TAU * k / 5
        bl = _sbox((0.26, 0.115, 0.012), (0, 0, 0), bev=0.0, mat=mat_blade)
        bl.data.transform(Matrix.Translation(fc + Vector((math.cos(a) * 0.185, math.sin(a) * 0.185, -0.02))) @ Matrix.Rotation(a, 4, "Z") @ Matrix.Rotation(0.38, 4, "X"))
        objs.append(bl)

    for rr in (0.14, 0.28):
        pts = [(fc.x + math.cos(TAU * i / 12) * rr, fc.y + math.sin(TAU * i / 12) * rr, fc.z + 0.07) for i in range(12)]
        objs.append(_hose(pts, 0.008, mat=mat_dark, bevel_res=0, res_u=1, name=f"GrilleR{rr}", close=True))
    for k in range(4):
        a = TAU * k / 4 + 0.35
        objs.append(_hose([fc + Vector((0, 0, 0.07)), fc + Vector((math.cos(a) * 0.41, math.sin(a) * 0.41, 0.07))], 0.008, mat=mat_dark, bevel_res=0, res_u=1, name=f"GrilleB{k}"))
    objs.append(_scyl(0.048, 0.025, fc + Vector((0, 0, 0.06)), n=8, mat=mat_dark))

    objs.append(_sbox((0.02, 0.74, 0.50), (W * 0.5 - 0.004, 0, 0.47), bev=0.0, mat=mat_pit))
    for k in range(6):
        objs.append(_sbox((0.022, 0.68, 0.028), (W * 0.5 + 0.006, 0, 0.28 + k * 0.076), rot=(0, math.radians(-30), 0), bev=0.0, mat=mat_rail))

    objs.append(_sbox((0.35, 0.055, 0.28), (-0.30, -D * 0.5 - 0.02, 0.50), bev=0.012, seg=1, mat=mat_box))
    objs.append(_sbox((0.12, 0.010, 0.045), (-0.30, -D * 0.5 - 0.05, 0.56), bev=0.0, mat=mat_yel))

    for k, (yy, r) in enumerate(((-0.12, 0.034), (0.05, 0.044))):
        pts = [(-W * 0.5 + 0.05, yy, 0.42 - k * 0.08), (-W * 0.5 - 0.16, yy, 0.40 - k * 0.08), (-W * 0.5 - 0.24, yy, 0.15), (-W * 0.5 - 0.35, yy, 0.04), (-W * 0.5 - 0.60, yy, 0.035)]
        objs.append(_hose(pts, r, mat=mat_pipe, bevel_res=1, res_u=3, name=f"Liaison{k}"))
        objs.append(_scyl(r + 0.012, 0.03, (-W * 0.5 - 0.01, yy, 0.42 - k * 0.08), (0, math.pi / 2, 0), n=8, mat=mat_cop))

    return objs, [], {"ao_dist": 0.35}


@prop
def escalier_secours():
    """Escalier de secours 3 m : caillebotis, garde-corps tubulaires courbes, limons, marches, consoles murales."""
    W, Dp, Z = 3.0, 1.0, 3.0
    mat_iron = _pmat("esc_iron", "#2C4852", "#1C2F37", rough_a=0.48, rough_b=0.64, metallic=0.35, noise_scale=6.0, bump_strength=0.18)
    mat_tread = _pmat("esc_tread", "#43495E", "#2D3244", rough_a=0.58, metallic=0.32, noise_scale=18.0, bump_strength=0.30)
    mat_plate = _pmat("esc_plate", "#565E78", "#3D4357", rough_a=0.45, metallic=0.38)
    mat_pad = _img_mat("esc_pad", "concrete_kc", tint="#8C857D", rough=0.84, scale=1.0)

    objs = [_sbox((W, Dp, 0.06), (0, Dp * 0.5 + 0.02, Z), bev=0.0, mat=mat_tread)]
    for sy in (0.04, Dp):
        objs.append(_sbox((W, 0.05, 0.12), (0, sy, Z - 0.03), bev=0.0, mat=mat_iron))
    for sx in (-1, 1):
        objs.append(_sbox((0.05, Dp, 0.12), (sx * W * 0.5, Dp * 0.5 + 0.02, Z - 0.03), bev=0.0, mat=mat_iron))

    H = 1.0
    rail = [(-W * 0.5, 0.04, Z + H), (-W * 0.5, Dp, Z + H), (W * 0.5, Dp, Z + H), (W * 0.5, 0.04, Z + H)]
    objs.append(_hose(rail, 0.026, mat=mat_iron, bevel_res=0, res_u=3, name="LisseHaut"))
    objs.append(_hose([(x, y, Z + 0.5) for (x, y, _) in rail], 0.017, mat=mat_iron, bevel_res=0, res_u=3, name="LisseMid"))
    for (x, y) in ((-W * 0.5, 0.04), (-W * 0.5, Dp), (0.0, Dp), (W * 0.5, Dp), (W * 0.5, 0.04)):
        objs.append(_scyl(0.028, H, (x, y, Z), n=6, mat=mat_iron))
        objs.append(sphere(0.038, (x, y, Z + H + 0.01), sub=1))
        _assign(objs[-1], mat_iron)
    for k in range(1, 9):
        x = -W * 0.5 + k * W / 9
        if abs(x) < 0.06 or x > 0.55:
            continue
        objs.append(_scyl(0.011, H, (x, Dp, Z), n=4, mat=mat_iron, caps=False))

    sw = 0.75
    y0 = Dp + 0.05 + sw * 0.5
    x_top, x_bot = 1.35, -0.95
    steps = 11
    run = x_top - x_bot
    ang = math.atan2(Z, run)
    Ls = math.hypot(run, Z)
    for sy in (-1, 1):
        yy = y0 + sy * sw * 0.5
        objs.append(_sbox((Ls + 0.1, 0.04, 0.20), ((x_top + x_bot) * 0.5, yy, Z * 0.5), rot=(0, -ang, 0), bev=0.0, mat=mat_iron))
        hr = [(x_bot - 0.1, yy, 0.95), (x_top, yy, Z + 0.95), (x_top + 0.25, yy, Z + 0.95)]
        objs.append(_hose(hr, 0.022, mat=mat_iron, bevel_res=0, res_u=3, name=f"MainCourante{sy}"))
        for t in (0.0, 0.35, 0.70):
            objs.append(_scyl(0.020, 0.95, (x_bot + run * t + 0.05, yy, Z * t + 0.05), n=5, mat=mat_iron, caps=False))

    for i in range(steps):
        t = (i + 0.5) / steps
        objs.append(_sbox((0.24, sw, 0.034), (x_bot + run * t, y0, Z * t), bev=0.0, mat=mat_tread))

    for x in (-1.2, 0.0, 1.2):
        objs.append(_sbox((0.055, 0.04, 0.88), (x, 0.03, Z - 0.50), bev=0.0, mat=mat_plate))
        objs.append(_sbox((0.045, 1.22, 0.045), (x, Dp * 0.5 - 0.05, Z - 0.48), rot=(math.atan2(0.8, 0.9), 0, 0), bev=0.0, mat=mat_iron))
        objs.append(_sbox((0.18, 0.03, 0.18), (x, 0.015, Z - 0.85), bev=0.0, mat=mat_plate))
    objs.append(_sbox((0.56, sw + 0.16, 0.10), (x_bot + 0.04, y0, 0.05), bev=0.016, seg=1, mat=mat_pad, drop_bot=True))
    return objs, [], {"ao_dist": 0.40}


def _bubble(a, b, n=18, tail=True):
    pts = []
    for i in range(n):
        t = TAU * i / n
        if tail and 3.6 < t < 4.2:
            continue
        pts.append((math.cos(t) * a, math.sin(t) * b))
        if tail and 3.35 < t < 3.65:
            pts.append((-a * 0.62, -b * 1.45))
    return pts


@prop
def enseigne_bulle():
    """Enseigne-drapeau néon bulle BD « 24/7 » avec potences courbes et tubes lumineux double face."""
    a, b = 0.72, 0.46
    cz, cy = 0.55, 0.42 + a

    def to_world(ob):
        ob.data.transform(Matrix.Translation((0, cy, cz)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
        return ob

    mat_rim = _pmat("bulle_rim", "#D23F73", "#982750", rough_a=0.38, metallic=0.22)
    mat_face = _pmat("bulle_face", "#20264A", "#151934", rough_a=0.28, metallic=0.15)
    mat_iron = _pmat("bulle_iron", "#484E64", "#2F3445", rough_a=0.45, metallic=0.38)

    outer = round_poly(_bubble(a + 0.07, b + 0.07), 0.05, 1)
    inner = round_poly(_bubble(a, b), 0.05, 1)
    objs = [
        _assign(to_world(_sprism(outer, 0.10, bev=0.022, seg=1, angle=45)), mat_rim),
        _assign(to_world(_sprism(inner, 0.13, bev=0.014, seg=1, angle=45)), mat_face),
    ]

    for zz in (cz + 0.30, cz - 0.30):
        objs.append(_hose([(0, 0.0, zz), (0, (cy - a + 0.12) * 0.5, zz + 0.04), (0, cy - a + 0.10, zz)], 0.024, mat=mat_iron, bevel_res=0, res_u=3, name=f"Potence{zz}"))
        objs.append(_sbox((0.16, 0.03, 0.12), (0, 0.015, zz), bev=0.0, mat=mat_iron))
    objs.append(_sbox((0.12, 0.03, 0.12), (0, 0.015, cz - 0.50), bev=0.0, mat=mat_iron))
    objs.append(_hose([(0, 0.02, cz - 0.50), (0, 0.24, cz - 0.42), (0, cy - a + 0.06, cz - 0.30)], 0.018, mat=mat_iron, bevel_res=0, res_u=3, name="GussetBulle"))

    extras = []
    tube = [(x * 0.9, 0, z * 0.88) for (x, z) in round_poly(_bubble(a, b), 0.05, 1)]
    for side in (-1, 1):
        t = sweep(tube + [tube[0]], 0.018, n=5, caps=False, closed=False, name=f"TubeNeon{side}")
        t.data.transform(Matrix.Translation((0, side * 0.075, 0)))
        t.data.materials.append(kmat("neon_rose"))
        _smooth(to_world(t))
        extras.append(t)

        txt = text_mesh("24/7", size=0.42, extrude=0.012, loc=(0, 0, 0), res=1, name=f"Txt{side}")
        face = Matrix.Rotation(math.pi / 2, 4, "X") if side < 0 else Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Rotation(math.pi / 2, 4, "X")
        txt.data.transform(Matrix.Translation((0, side * 0.078, 0.02)) @ face)
        txt.data.materials.append(kmat("neon_cyan"))
        to_world(txt)
        kc_sculpt.decimate_ratio(txt, 140)
        extras.append(txt)

    return objs, extras, {"ao_dist": 0.25}


@prop
def guirlande_ampoules():
    """Guirlande 6 m : vrai câble en chaînette caténaire (curve_tube), mâts bois wood_kc, socles béton, douilles et ampoules galbées."""
    Lg, sag, Za = 6.0, 0.60, 2.90
    mat_wire = _pmat("guir_wire", "#252732", "#1A1C24", rough_a=0.65)
    mat_wood = _img_mat("guir_wood", "wood_kc", tint="#875838", rough=0.78, scale=1.1)
    mat_conc = _img_mat("guir_conc", "concrete_kc", tint="#968F86", rough=0.84, scale=1.0)
    mat_brass = _pmat("guir_sock", "#303445", "#222532", rough_a=0.45, metallic=0.35)
    mat_steel = _pmat("guir_ring", "#9AA2B5", "#6E768A", rough_a=0.36, metallic=0.38)

    k_cat = 1.45
    denom = math.cosh(k_cat) - 1.0
    cat_pts = []
    for i in range(15):
        u = i / 14.0
        z = Za - sag * (1.0 - (math.cosh(k_cat * (2.0 * u - 1.0)) - 1.0) / denom)
        cat_pts.append((Lg * u, 0.0, z))
    objs = [_hose(cat_pts, 0.011, mat=mat_wire, bevel_res=0, res_u=1, name="Cable")]

    for x in (0.0, Lg):
        objs.append(_scyl(0.068, Za + 0.24, (x, 0, 0.12), r2=0.052, n=8, bev=0.008, seg=1, mat=mat_wood))
        objs.append(_slathe([(0.0, 0.0), (0.20, 0.0), (0.21, 0.04), (0.18, 0.11), (0.13, 0.14), (0.0, 0.14)], n=10, loc=(x, 0, 0.0), mat=mat_conc, name=f"Socle{x}"))
        objs.append(sphere(0.058, (x, 0, Za + 0.37), sub=1))
        _assign(objs[-1], mat_brass)
        r_pts = [(x + (0.05 if x == 0 else -0.05) + 0.03 * math.cos(TAU * j / 8), 0, Za + 0.03 * math.sin(TAU * j / 8)) for j in range(8)]
        objs.append(_hose(r_pts, 0.008, mat=mat_steel, bevel_res=0, res_u=1, name=f"Oeillet{x}", close=True))

    cols = ["#FFC36B", "#FF9A4D", "#FFE08A"]
    extras = []
    for i in range(11):
        u = (i + 0.5) / 11.0
        x = Lg * u
        z = Za - sag * (1.0 - (math.cosh(k_cat * (2.0 * u - 1.0)) - 1.0) / denom)
        objs.append(_scyl(0.026, 0.065, (x, 0, z - 0.075), r2=0.020, n=5, mat=mat_brass, caps=False))
        objs.append(_hose([(x, 0, z), (x, 0, z - 0.014)], 0.006, mat=mat_wire, bevel_res=0, res_u=1, name=f"Fil{i}"))
        bulb = lathe([(0.0, -0.20), (0.035, -0.19), (0.058, -0.155), (0.054, -0.112), (0.026, -0.078), (0.0, -0.074)], n=6, loc=(x, 0, z), name=f"Ampoule{i}")
        _smooth(bulb)
        bulb.data.materials.append(lib.mat("lumiere_" + cols[i % 3].lstrip("#"), cols[i % 3], emissive=3.8))
        extras.append(bulb)

    return objs, extras, {"ao_dist": 0.18}


@prop
def lampadaire():
    """Lampadaire rétro 4,2 m : socle mouluré, fût effilé, crosse col de cygne élégante (curve_tube), lanterne & globe."""
    mat_teal = _pmat("lamp_teal", "#2B5368", "#1A3544", rough_a=0.40, rough_b=0.55, metallic=0.34, noise_scale=7.0, bump_strength=0.14)
    mat_hatch = _pmat("lamp_hatch", "#1B3442", "#132632", rough_a=0.48, metallic=0.34)
    mat_plaque = _pmat("lamp_plaque", "#F0B92A", "#C4911C", rough_a=0.38, metallic=0.20)

    pole = [
        (0.0, 0.0), (0.24, 0.0), (0.245, 0.045), (0.218, 0.068), (0.198, 0.125), (0.168, 0.165),
        (0.175, 0.205), (0.148, 0.225), (0.118, 0.42), (0.105, 0.56), (0.122, 0.585), (0.122, 0.625),
        (0.090, 0.655), (0.075, 0.78), (0.064, 2.40), (0.080, 2.43), (0.080, 2.48), (0.060, 2.51),
        (0.052, 3.88), (0.070, 3.92), (0.070, 3.98), (0.048, 4.02), (0.0, 4.05),
    ]
    objs = [_slathe(pole, n=12, mat=mat_teal, name="Mat")]
    objs.append(sphere(0.068, (0, 0, 4.08), sub=1))
    _assign(objs[-1], mat_teal)

    arm_pts = [(0.0, 0.0, 3.75), (0.08, 0.0, 3.96), (0.25, 0.0, 4.10), (0.55, 0.0, 4.14), (0.82, 0.0, 4.08), (0.95, 0.0, 3.98)]
    objs.append(_hose(arm_pts, 0.036, radii=[0.042, 0.038, 0.034, 0.031, 0.029, 0.028], mat=mat_teal, bevel_res=1, res_u=5, name="ColCygne"))

    curl_pts = [(0.56, 0.0, 4.12)] + [(0.42 - 0.18 * math.sin(t) * (1.0 - t / 8.5), 0.0, 3.90 + 0.12 * math.cos(t) * (1.0 - t / 8.5)) for t in [i * 0.5 for i in range(11)]]
    objs.append(_hose(curl_pts, 0.015, mat=mat_teal, bevel_res=0, res_u=2, name="Volute"))

    hx = 0.95
    hood = [(0.0, 0.18), (0.05, 0.18), (0.10, 0.15), (0.20, 0.08), (0.27, 0.02), (0.28, 0.0), (0.26, -0.015), (0.20, -0.01), (0.0, -0.01)]
    objs.append(_slathe(hood, n=14, loc=(hx, 0, 3.94), mat=mat_teal, name="Capot"))
    objs.append(sphere(0.038, (hx, 0, 4.14), sub=1))
    _assign(objs[-1], mat_teal)

    objs.append(_sbox((0.18, 0.012, 0.34), (0, -0.068, 1.3), bev=0.0, mat=mat_plaque))
    objs.append(_sbox((0.11, 0.034, 0.20), (0, -0.072, 0.9), bev=0.0, mat=mat_hatch))

    lens = lathe([(0.0, -0.145), (0.085, -0.132), (0.165, -0.082), (0.198, -0.020), (0.198, -0.01), (0.0, -0.01)], n=14, loc=(hx, 0, 3.94), name="Globe")
    _smooth(lens)
    lens.data.materials.append(lib.mat("lumiere_FFE2A8", "#FFE2A8", emissive=3.0))
    return objs, [lens], {"ao_dist": 0.30}


@prop
def poubelle():
    """Poubelle de rue rétro : cuve cannelée verte, ceinture jaune, couvercle dôme, sac froissé et papier."""
    n = 24
    mat_body = _pmat("poub_body", "#328362", "#1E5640", rough_a=0.45, rough_b=0.60, metallic=0.25)
    mat_band = _pmat("poub_band", "#EEB838", "#C5901E", rough_a=0.40, metallic=0.15)
    mat_dark = _pmat("poub_dark", "#2E3345", "#1F2230", rough_a=0.52, metallic=0.30)
    mat_pit = _pmat("poub_pit", "#13151D", "#0E1016", rough_a=0.92)
    mat_bag = _pmat("poub_bag", "#3C4236", "#272B23", rough_a=0.35, rough_b=0.55, noise_scale=12.0, bump_strength=0.28)
    mat_pap = _pmat("poub_paper", "#DFD8C6", "#BFB6A2", rough_a=0.88, noise_scale=16.0, bump_strength=0.25)

    bm = bmesh.new()
    prof = [
        (0.0, 0.0), (0.24, 0.0), (0.25, 0.02), (0.245, 0.06), (0.255, 0.075), (0.270, 0.50),
        (0.275, 0.62), (0.292, 0.635), (0.295, 0.725), (0.288, 0.74), (0.278, 0.755),
        (0.282, 0.84), (0.290, 0.85), (0.290, 0.87), (0.268, 0.875), (0.0, 0.875),
    ]
    rings = []
    for r, z in prof:
        if r <= 1e-4:
            rings.append([bm.verts.new((0, 0, z))])
        else:
            ring = []
            for i in range(n):
                a = TAU * i / n
                rib = 0.011 * (1 if i % 2 == 0 else 0) if (0.07 <= z <= 0.625 or 0.75 <= z <= 0.845) else 0.0
                rr = r + rib
                ring.append(bm.verts.new((math.cos(a) * rr, math.sin(a) * rr, z)))
            rings.append(ring)
    for ra, rb in zip(rings[:-1], rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            if len(ra) == 1:
                bm.faces.new((ra[0], rb[i], rb[j]))
            elif len(rb) == 1:
                bm.faces.new((ra[i], rb[0], ra[j]))
            else:
                bm.faces.new((ra[i], ra[j], rb[j], rb[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Cuve")
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    cuve = bpy.data.objects.new("Cuve", me)
    bpy.context.collection.objects.link(cuve)
    _smooth(cuve)
    cuve.data.materials.append(mat_body)
    cuve.data.materials.append(mat_band)
    for p in cuve.data.polygons:
        if 0.63 <= p.center.z <= 0.74:
            p.material_index = 1

    objs = [cuve]
    lid = [(0.0, 1.13), (0.06, 1.125), (0.16, 1.09), (0.22, 1.04), (0.25, 0.99), (0.265, 0.98), (0.27, 0.965), (0.0, 0.965)]
    objs.append(_slathe(lid, n=16, mat=mat_dark, name="Couvercle"))
    objs.append(_scyl(0.252, 0.10, (0, 0, 0.875), n=12, mat=mat_pit))
    for k in range(4):
        a = TAU * k / 4 + 0.4
        objs.append(_sbox((0.048, 0.032, 0.12), (math.cos(a) * 0.262, math.sin(a) * 0.262, 0.92), rot=(0, 0, a), bev=0.0, mat=mat_dark))

    bag = _slathe([(0.26, 0.80), (0.285, 0.86), (0.30, 0.885), (0.28, 0.90), (0.25, 0.86)], n=14, mat=mat_bag, name="Sac")
    displace(bag, lambda co: co + Vector((co.x, co.y, 0)).normalized() * 0.016 * noise.noise(co * 13.0))
    objs.append(bag)
    objs.append(_slathe([(0.0, 0.0), (0.30, 0.0), (0.31, 0.02), (0.30, 0.05), (0.0, 0.05)], n=16, mat=mat_dark, name="Socle"))

    pap = sphere(0.058, (0.38, 0.10, 0.055), sub=2)
    displace(pap, lambda co: co + (co - Vector((0.38, 0.10, 0.055))) * 0.42 * noise.noise(co * 22.0))
    _smooth(pap)
    _assign(pap, mat_pap)
    objs.append(pap)

    finial = sphere(0.034, (0, 0, 1.135), sub=1, scale=(1, 1, 0.7))
    _assign(finial, mat_band)
    objs.append(finial)
    return objs, [], {"ao_dist": 0.25}


@prop
def distributeur():
    """Distributeur soda années 50 bombé (Streamline Moderne) : vitrine sculptée, canettes/boutons en relief, chromes arrondis, enseigne SODA."""
    W, D, H = 1.0, 0.8, 1.95
    mat_red = _pmat("dist_red", "#DB453A", "#9E2A25", rough_a=0.30, rough_b=0.45, metallic=0.18, noise_scale=6.0, bump_strength=0.10)
    mat_cream = _pmat("dist_cream", "#EDE0C4", "#CEC0A2", rough_a=0.34, metallic=0.10)
    mat_chrome = _pmat("dist_chrome", "#D6DEEC", "#98A4BA", rough_a=0.20, rough_b=0.30, metallic=0.45, noise_scale=12.0, bump_strength=0.06)
    mat_dark = _pmat("dist_dark", "#2B2F3D", "#1B1E28", rough_a=0.52, metallic=0.25)
    mat_niche = _pmat("dist_niche", "#212533", "#181B26", rough_a=0.72)
    mat_gold = _pmat("dist_gold", "#F0B92A", "#C4911C", rough_a=0.36)

    shell = box((W, D, H), (0, 0, 0.06 + H * 0.5), bev=0.08, seg=1, cuts=1, name="Caisse")
    boolean(shell, box((0.62, 0.48, 1.10), (-0.12, -D * 0.5, 0.62 + 0.55), bev=0.0))
    displace(shell, lambda co: co + Vector((
        0.0,
        -0.022 * max(0.0, 1.0 - (co.x / 0.52) ** 2) if co.y < -0.25 else 0.0,
        0.045 * max(0.0, 1.0 - (co.x / 0.52) ** 2 - (co.y / 0.42) ** 2) if co.z > 1.88 else 0.0,
    )))
    _sharp_bevel(shell, 58)
    _assign(shell, mat_red)
    for p in shell.data.polygons:
        if 0.60 <= p.center.z <= 1.74 and -0.45 <= p.center.x <= 0.21 and -0.38 <= p.center.y <= -0.12:
            if mat_niche.name not in shell.data.materials:
                shell.data.materials.append(mat_niche)
            p.material_index = shell.data.materials.find(mat_niche.name)

    objs = [shell]
    mat_foot = _img_mat("dist_foot", "rubber_kc", tint="#2B2E3B", rough=0.72, scale=2.0)
    for sx in (-1, 1):
        for sy in (-1, 1):
            objs.append(_scyl(0.05, 0.06, (sx * 0.4, sy * 0.3, 0.0), n=6, mat=mat_foot))

    fy = -D * 0.5 - 0.015
    vx, vw, vz, vh = -0.12, 0.62, 0.62, 1.10
    for sz, ox in (
        ((vw + 0.10, 0.06, 0.06), (vx, fy - 0.012, vz - 0.02)),
        ((vw + 0.10, 0.06, 0.06), (vx, fy - 0.012, vz + vh + 0.02)),
        ((0.06, 0.06, vh + 0.10), (vx - vw * 0.5 - 0.02, fy - 0.012, vz + vh * 0.5)),
        ((0.06, 0.06, vh + 0.10), (vx + vw * 0.5 + 0.02, fy - 0.012, vz + vh * 0.5)),
    ):
        objs.append(_sbox(sz, ox, bev=0.018, seg=1, mat=mat_chrome))

    can_mats = [_pmat(f"can_{i}", c, rough_a=0.25, metallic=0.40) for i, c in enumerate(["#F0B92A", "#2FA3C7", "#E0457B", "#6CC24A"])]
    for r in range(4):
        z = vz + 0.06 + r * 0.265
        objs.append(_sbox((vw, 0.20, 0.02), (vx, fy + 0.10, z - 0.01), bev=0.0, mat=mat_chrome))
        for c in range(3):
            x = vx - vw * 0.5 + 0.11 + c * 0.20
            objs.append(_scyl(0.046, 0.145, (x, fy + 0.08, z), n=6, mat=can_mats[(r + c) % 4]))
        objs.append(_sbox((vw - 0.02, 0.012, 0.032), (vx, fy - 0.032, z - 0.005), bev=0.0, mat=mat_gold))

    cx = 0.34
    objs.append(_sbox((0.22, 0.045, 1.20), (cx, fy - 0.012, 1.20), bev=0.016, seg=1, mat=mat_chrome))
    objs.append(_sbox((0.08, 0.024, 0.12), (cx, fy - 0.038, 1.12), bev=0.0, mat=mat_chrome))
    objs.append(_sbox((0.014, 0.012, 0.06), (cx, fy - 0.050, 1.13), bev=0.0, mat=mat_niche))
    objs.append(_sbox((0.14, 0.050, 0.10), (cx, fy - 0.016, 0.82), bev=0.0, mat=mat_niche))

    objs.append(_sbox((0.60, 0.05, 0.24), (-0.10, fy - 0.012, 0.32), bev=0.022, seg=1, mat=mat_chrome))
    objs.append(_sbox((0.50, 0.03, 0.16), (-0.10, fy - 0.036, 0.33), rot=(0.25, 0, 0), bev=0.0, mat=mat_dark))

    objs.append(_sbox((W - 0.06, 0.065, 0.24), (0, fy - 0.015, 1.85), bev=0.024, seg=1, mat=mat_chrome))
    objs.append(_sbox((W - 0.14, 0.025, 0.18), (0, fy - 0.042, 1.85), bev=0.0, mat=mat_niche))
    for bx, bz, br in ((0.0, 1.25, 0.16), (0.14, 1.02, 0.09)):
        for sx in (-1, 1):
            objs.append(_scyl(br, 0.014, (sx * (W * 0.5 - 0.002), bx, bz), (0, sx * math.pi / 2, 0), n=10, mat=mat_cream))
            objs.append(_scyl(br * 0.62, 0.018, (sx * (W * 0.5 - 0.002), bx, bz), (0, sx * math.pi / 2, 0), n=8, mat=mat_red))
    for k in range(4):
        objs.append(_sbox((0.60, 0.028, 0.028), (0, D * 0.5 + 0.004, 0.36 + k * 0.08), bev=0.0, mat=mat_dark))

    extras = []
    win = box((vw, 0.02, vh), (vx, fy + 0.21, vz + vh * 0.5), bev=0.0, name="VitrineLum")
    win.data.materials.append(lib.mat("lumiere_BDEBFF", "#BDEBFF", emissive=1.5))
    extras.append(win)

    disp = box((0.15, 0.02, 0.09), (cx, fy - 0.038, 1.66), bev=0.0, name="Afficheur")
    disp.data.materials.append(kmat("neon_cyan"))
    extras.append(disp)

    for i in range(6):
        btn = box((0.068, 0.028, 0.048), (cx - 0.04 + 0.08 * (i % 2), fy - 0.038, 1.48 - 0.08 * (i // 2)), bev=0.0, name=f"Btn{i}")
        col = "#FFE08A" if i % 2 == 0 else "#BDEBFF"
        btn.data.materials.append(lib.mat("lumiere_" + col.lstrip("#"), col, emissive=1.6))
        extras.append(btn)

    t = text_mesh("SODA", size=0.165, extrude=0.012, res=1, name="EnseigneSoda")
    t.data.transform(Matrix.Translation((0, fy - 0.056, 1.84)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    t.data.materials.append(kmat("neon_rose"))
    kc_sculpt.decimate_ratio(t, 120)
    extras.append(t)
    return objs, extras, {"ao_dist": 0.35}


@prop
def passage_pieton():
    """Plateau surélevé passage piéton 4 x 3,2 m : asphalte asphalt_kc, dents de requin jaunes, bandes blanches, plots ambre."""
    Lx, Ly, Hh, ramp = 4.0, 3.2, 0.10, 0.50
    prof = [(-Ly * 0.5 - ramp, 0.0), (Ly * 0.5 + ramp, 0.0), (Ly * 0.5 + ramp, 0.012), (Ly * 0.5, Hh), (-Ly * 0.5, Hh), (-Ly * 0.5 - ramp, 0.012)]
    tab = prism(prof, Lx, rot=(0, 0, math.pi / 2), bev=0.0, cuts=0, name="Plateau")
    bm = bmesh.new()
    bm.from_mesh(tab.data)
    _bevel(bm, 0.025, 1, angle=math.radians(5))
    bot_faces = [f for f in bm.faces if f.normal.z < -0.9 and f.calc_center_median().z < 0.005]
    if bot_faces:
        bmesh.ops.delete(bm, geom=bot_faces, context="FACES")
    bm.normal_update()
    bm.to_mesh(tab.data)
    bm.free()
    _sharp_bevel(tab, 55)
    _assign(tab, _mat_crosswalk_asphalt())

    mat_stripe = _pmat("pass_stripe", "#ECE9E0", "#C8C4BA", rough_a=0.72, noise_scale=8.0, bump_strength=0.14)
    mat_curb = _img_mat("pass_curb", "concrete_kc", tint="#968F86", rough=0.84, scale=0.8)
    objs = [tab]
    for i in range(7):
        x = -Lx * 0.5 + 0.35 + i * 0.55
        objs.append(_sbox((0.36, Ly - 0.22, 0.012), (x, 0, Hh + 0.005), bev=0.004, seg=1, mat=mat_stripe, drop_bot=True))
    for sx in (-1, 1):
        objs.append(_sbox((0.25, Ly + 2 * ramp + 0.2, 0.18), (sx * (Lx * 0.5 + 0.125), 0, 0.09), bev=0.020, seg=1, mat=mat_curb, drop_bot=True))

    extras = []
    stud_mat = lib.mat("lumiere_FFD36B", "#FFD36B", emissive=1.8)
    for sx in (-1, 1):
        for y in (-Ly * 0.5 - 0.25, Ly * 0.5 + 0.25):
            st = _sbox((0.10, 0.06, 0.022), (sx * (Lx * 0.5 - 0.15), y, 0.06), bev=0.0, mat=stud_mat)
            extras.append(st)

    return objs, extras, {"ao_dist": 0.22}


@prop
def panneau_avertissement():
    """Panneau d'avertissement : socle béton concrete_kc, poteau galva, triangle bord rouge à balle rapide & « ZONE DE JEU »."""
    mat_base = _img_mat("pan_base", "concrete_kc", tint="#9A9288", rough=0.84, scale=1.0)
    mat_post = _pmat("pan_post", "#A6AEBF", "#788094", rough_a=0.38, metallic=0.38)
    mat_dark = _pmat("pan_dark", "#2B2F3D", "#1E212D", rough_a=0.55, metallic=0.25)
    mat_red = _pmat("pan_red", "#D8353B", "#A2242A", rough_a=0.40)
    mat_yel = _pmat("pan_yel", "#F4C431", "#D8A622", rough_a=0.38)
    mat_wht = _pmat("pan_wht", "#ECE9E0", "#D0CCC2", rough_a=0.42)
    mat_ink = _pmat("pan_ink", "#1F2130", "#141620", rough_a=0.55)
    mat_clamp = _pmat("pan_clamp", "#60687D", "#444A5B", rough_a=0.44, metallic=0.38)

    objs = [
        _scyl(0.16, 0.10, (0, 0, 0), n=12, bev=0.022, seg=1, mat=mat_base),
        _scyl(0.035, 2.35, (0, 0, 0.08), n=10, mat=mat_post),
        _scyl(0.040, 0.03, (0, 0, 2.42), n=10, bev=0.008, seg=1, mat=mat_dark),
    ]
    cz, s = 2.0, 0.42
    tri = [(-s, -s * 0.58), (s, -s * 0.58), (0, s * 0.97)]
    outer = round_poly(tri, 0.07, 2)
    inner = round_poly([(x * 0.78, z * 0.78 - 0.01) for (x, z) in tri], 0.05, 2)
    objs.append(_sprism(outer, 0.025, (0, -0.06, cz), bev=0.007, seg=1, angle=50, mat=mat_red))
    objs.append(_sprism(inner, 0.008, (0, -0.075, cz), bev=0.003, seg=1, angle=50, mat=mat_yel))

    objs.append(_scyl(0.075, 0.006, (0.08, -0.080, cz - 0.04), (math.pi / 2, 0, 0), n=12, mat=mat_ink))
    for dz, ln in ((0.05, 0.16), (0.0, 0.22), (-0.05, 0.14)):
        objs.append(_sbox((ln, 0.006, 0.026), (-0.04 - ln * 0.5, -0.081, cz - 0.04 + dz), bev=0.0, mat=mat_ink))
    objs.append(_sbox((0.16, 0.006, 0.018), (0.0, -0.081, cz - 0.20), bev=0.0, mat=mat_ink))

    objs.append(_sbox((0.62, 0.020, 0.17), (0, -0.06, 1.55), bev=0.010, seg=1, mat=mat_wht))
    t = text_mesh("ZONE DE JEU", size=0.082, extrude=0.004, res=1, name="PanTexte")
    t.data.transform(Matrix.Translation((0, -0.072, 1.55)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    kc_sculpt.decimate_ratio(t, 260)
    _assign(t, mat_ink)
    objs.append(t)

    for zz in (cz - 0.12, cz + 0.12, 1.55):
        pts = [(math.cos(TAU * i / 8) * 0.042, math.sin(TAU * i / 8) * 0.042, zz) for i in range(8)]
        objs.append(_hose(pts, 0.009, mat=mat_clamp, bevel_res=0, res_u=1, name=f"Collier{zz}", close=True))
        objs.append(_sbox((0.05, 0.06, 0.04), (0, -0.04, zz), bev=0.0, mat=mat_clamp))

    return objs, [], {"ao_dist": 0.25}


# ---------------------------------------------------------------------- registre & cuisson PBR
PROPS = {f.__name__: f for f in _REG}
QUEST_TARGET_TRIS = 600
PC_MAX_TRIS = 1480


def build(name, out_dir, quest_dir=None, quest_only=False):
    lib.reset()
    res = PROPS[name]()
    if isinstance(res, tuple):
        objs, extras, opts = res
    else:
        baked = res.bake()
        path = os.path.join(out_dir, name + ".glb")
        return lib.export(path, baked)

    os.makedirs(out_dir, exist_ok=True)
    pc_path = os.path.join(out_dir, name + ".glb")
    ao_dist = opts.get("ao_dist", 0.32)
    bake_em = opts.get("bake_emission", False)
    samples = opts.get("samples", 8)

    # Joint et garantit budget PC <= 1 500 tris avant cuisson PBR
    target_pre = objs[0] if len(objs) == 1 else kc_sculpt._join_meshes(objs, name=name, apply_xf=True)
    dg = bpy.context.evaluated_depsgraph_get()
    ex_tris = sum(len(p.vertices) - 2 for o in extras if o.type == "MESH" for p in o.evaluated_get(dg).to_mesh().polygons)
    body_tris = sum(len(p.vertices) - 2 for p in target_pre.evaluated_get(dg).to_mesh().polygons)
    if body_tris + ex_tris > PC_MAX_TRIS:
        kc_sculpt.decimate_ratio(target_pre, max(200, PC_MAX_TRIS - ex_tris))

    target, pc_tris = kc_sculpt.bake_pbr_object(
        [target_pre],
        pc_path,
        tex_size=512,
        samples=samples,
        unwrap=True,
        ao_dist=ao_dist,
        bake_emission=bake_em,
        extra_objs_export=extras,
        name=name,
        jpeg_albedo=True,
    )

    if quest_dir or quest_only:
        q_out = os.path.join(quest_dir if quest_dir else out_dir, name + ".glb")
        os.makedirs(os.path.dirname(os.path.abspath(q_out)), exist_ok=True)
        dg = bpy.context.evaluated_depsgraph_get()
        ex_tris = sum(len(p.vertices) - 2 for o in extras if o.type == "MESH" for p in o.evaluated_get(dg).to_mesh().polygons)
        if ex_tris > 180:
            per_cap = max(24, int(200 / max(1, len(extras))))
            for o in extras:
                kc_sculpt.decimate_ratio(o, per_cap)
            dg = bpy.context.evaluated_depsgraph_get()
            ex_tris = sum(len(p.vertices) - 2 for o in extras if o.type == "MESH" for p in o.evaluated_get(dg).to_mesh().polygons)
        body_budget = max(120, QUEST_TARGET_TRIS - ex_tris)
        kc_sculpt.decimate_ratio(target, body_budget)

        export_objs = [target] + list(extras)
        bpy.ops.object.select_all(action="DESELECT")
        for o in export_objs:
            o.select_set(True)
        bpy.ops.export_scene.gltf(
            filepath=q_out,
            export_format="GLB",
            use_selection=True,
            export_apply=True,
            export_yup=True,
            export_materials="EXPORT",
            export_image_format="AUTO",
            export_cameras=False,
            export_lights=False,
        )
        dg = bpy.context.evaluated_depsgraph_get()
        q_tris = sum(len(p.vertices) - 2 for o in export_objs if o.type == "MESH" for p in o.evaluated_get(dg).to_mesh().polygons)
        q_kb = os.path.getsize(q_out) // 1024
        print(f"[QuestGLB] {os.path.basename(q_out)}: {q_tris} tris, {q_kb} Ko")
        if quest_only:
            return q_tris
    return pc_tris


def main(out_dir, names=None, quest_dir=None, quest_only=False):
    os.makedirs(out_dir, exist_ok=True)
    res = {}
    for nm in names or list(PROPS):
        res[nm] = build(nm, out_dir, quest_dir=quest_dir, quest_only=quest_only)
        print(f"{nm:22s} {res[nm]:6d} triangles")
    return res


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    quest_only = False
    if "--quest" in argv:
        argv.remove("--quest")
        quest_only = True
    quest_dir = None
    if "--quest-dir" in argv:
        idx = argv.index("--quest-dir")
        quest_dir = argv[idx + 1]
        del argv[idx:idx + 2]
    out = argv[0] if argv else os.path.join(_ROOT, "assets", "models", "props")
    main(out, argv[1:] or None, quest_dir=quest_dir, quest_only=quest_only)

