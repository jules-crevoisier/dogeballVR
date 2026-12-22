"""Blender 4.3 • Main articulée en 16 corps rigides.

Repère interne des coques en mm : X dorsal, Y poignet → doigts, Z côté pouce.
Les vertices livrés à bind et les pivots livrés à add_bone sont absolus en m.
"""
import math
from math import sin, cos, pi
import bpy
from mathutils import Vector, Matrix, Quaternion

DIGITS = ('Index', 'Middle', 'Ring', 'Pinky', 'Thumb')
# axe dorsal, distance du poignet, déport vers le pouce, longueurs, demi-largeur, éventail
SPEC = (
    (0, 94, 31.7, (43, 26, 20), 10.1, 6),
    (1, 96, 10.4, (46, 28, 20), 10.35, 1),
    (-1, 92, -10.7, (43, 26, 19), 9.9, -3),
    (-5, 85, -30.4, (35, 22, 17), 8.95, -9),
    (-5, 34, 28, (32, 29, 24), 12, 0)
)
PALETTE = {
    'Ivoire': ('f3f2ec', .145, .29),
    'Safran': ('ff7624', .20, .295),
    'Graphite': ('2d343f', .49, .35),
    'Joint': ('141820', .075, .58),
    'Grip': ('41464d', .06, .55),
    'Titane': ('606a76', .75, .29),
}
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


def _mat(n):
    # Partage de la palette de l'Intercepteur pour l'export monomaillage.
    part = {'Ivoire':'01 / Porcelaine','Safran':'03 / Mandarine','Titane':'04 / Titane',
            'Joint':'05 / Silicone','Graphite':'06 / Céramique','Grip':'06 / Céramique'}
    common = bpy.data.materials.get(part[n])
    if common is not None:
        return common
    name = 'Paume · ' + n
    m = bpy.data.materials.get(name)
    if m is None:
        col, metal, rough = PALETTE[n]
        rgb = tuple(((v / 255. + .055) / 1.055) ** 2.4 for v in bytes.fromhex(col))
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        m.diffuse_color, m.metallic, m.roughness = (*rgb, 1), metal, rough
        shader = m.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Base Color'].default_value = (*rgb, 1)
        shader.inputs['Metallic'].default_value = metal
        shader.inputs['Roughness'].default_value = rough
    return m


def _basis(s, axe, avant):
    y = Vector(axe).normalized()
    x = -s * y.cross(Vector(avant)).normalized()
    z = -s * x.cross(y)
    return Matrix((x, y, z)).transposed()


def _outline(n, power):
    def sp(q):
        return math.copysign(abs(q) ** power, q)
    return [(sp(cos(2*pi*i/n)), sp(sin(2*pi*i/n))) for i in range(n)]


class _Piece:
    def __init__(self, base, convert):
        self.base, self.convert = base, convert
        self.v, self.f, self.col, self.smooth = [], [], [], []

    def loft(self, loops, mat):
        # Section (x,z) parcourue dans le sens X → Z, extrudée vers +Y
        n = len(loops[0])
        def face(ids, colour, smooth=True):
            self.f.append(ids)
            self.col.append(colour)
            self.smooth.append(smooth)
        for j, ring in enumerate(loops):
            k = len(self.v)
            self.v.extend(ring)
            if j == 0:
                face(tuple(range(k, k+n)), mat if isinstance(mat, str) else mat[0], False)
                continue
            c = mat if isinstance(mat, str) else mat[j-1]
            for i in range(n):
                a, b = k+i, k+(i+1) % n
                face((a-n, a, b, b-n), c)
        face(tuple(reversed(range(k, k+n))), mat if isinstance(mat, str) else mat[-1], False)

    def form(self, profile, mat, n=10, power=.86, trans=None):
        outline = _outline(n, power)
        rings = [[Vector((x+u*rx, y, z+v*rz)) for u, v in outline]
                 for y, x, z, rx, rz in profile]
        if trans:
            rings = [[trans(p) for p in ring] for ring in rings]
        self.loft(rings, mat)

    def axle(self, profile, mat, n=10):
        self.form([(z, 0, 0, r, r) for z, r in profile], mat, n, 1.,
                  lambda p: Vector((p.x, -p.z, p.y)))

    def finish(self, name, bind):
        me = bpy.data.meshes.new('Main · ' + name)
        pts = [self.base + .001 * (self.convert @ v) for v in self.v]
        if self.convert.determinant() < 0:
            self.f = [tuple(reversed(ids)) for ids in self.f]
        me.from_pydata(pts, [], self.f)
        palette = list(dict.fromkeys(self.col))
        for c in palette:
            me.materials.append(_mat(c))
        for poly, c, smooth in zip(me.polygons, self.col, self.smooth):
            poly.material_index = palette.index(c)
            poly.use_smooth = smooth
        me.update()
        ob = bpy.data.objects.new(me.name, me)
        bpy.context.collection.objects.link(ob)
        bind(ob, name)


def _hand(p, detail):
    # Rotule et manchon de poignet
    n = 16 if detail else 10
    p.form([(-18,0,0,13,14),(-11,0,0,20,20),(0,0,0,23,23),
            (10,0,0,20,21),(18,0,0,14,17)], 'Joint', n, 1)
    p.form([(1,0,0,22.9,23),(3,0,0,23.5,24),(7,0,0,23.4,25),
            (8,0,0,22.3,25.5)], ['Titane','Graphite','Titane'], n, .94)
    # L'extrémité du métacarpe suit l'arc des quatre têtes osseuses.
    def arc(q):
        t = min(1,max(0,(q.y-45)/31))
        return Vector((q.x, q.y+t*(.118*q.z-.0062*q.z*q.z), q.z))
    p.form([(7,0,0,21,24),(14,-1.7,0,21,27),(26,-2,-1,20.5,30),
            (50,-1,-2,18.3,37),(72,-1,-1,14.7,39),
            (82,-1,0,12,39),(88,-1,0,8.5,36.5)],
           'Joint', n, .7, arc)
    # Plaque dorsale emboutie avec retour le long des flancs
    rows = [(9,4,0,18,24),(12,4,0,19,28),(22,5,0,17.7,31.8),
            (47,5,-1,14.8,39.8),(67,5,-1,12.6,42.4),
            (77,5,0,11.3,42.1),(82,5,0,10.3,41.6),(84,5,0,8.6,40)]
    p.form(rows,['Titane']+['Ivoire']*6,24 if detail else 12,.59,arc)
    # Profil calculé depuis l'enveloppe dorsale
    def back(q):
        y,z = q.y,q.z
        for prev, nxt in zip(rows, rows[1:]):
            if y <= nxt[0]:
                t=(y-prev[0])/(nxt[0]-prev[0])
                x,c,rx,rz = (a*(1-t)+b*t for a,b in zip(prev[1:],nxt[1:]))
                height=x+rx*(max(0,1-abs((z-c)/rz)**(2/.59)))**(.59/2)
                return arc(Vector((height+q.x,y,z)))
        return arc(Vector((12+q.x,y,z)))
    # Médaillon dorsal, joint de sertissage
    for lift, c in ((0, 'Graphite'), (.82, 'Safran')):
        w = .95 if lift else 0
        p.form([(13+1.6*w,-.47+lift,0,.81,9-w),(15+w,-.66+lift,0,1.56,14-w),
                (26,-.97+lift,0,2.1,15-w),(44,-.92+lift,0,1.91,13-w),
                (51-w,-.84+lift,0,1.62,8-w),(52-w,-.62+lift,0,1,7-w)],
               c, 12, .48, back)
    if detail:
        for i in range(3):
            y = 55.5 + 3.65*i
            p.form([(y,-.18,0,.4,4+i),(y+.47,-.15,0,.61,5+i),(y+1.4,-.17,0,.5,4+i)],
                   'Graphite', 8, .65, back)
        # Nervures gravées, prolongées jusqu'au bord distal
        for z in (-21,0,21):
            a=31 if z else 68
            p.form([(y,-.21,zz,.42,w) for y,zz,w in
                [(a,z*.84,.09), ((a+80)*.5,z,.34), (77,z,.47),(82,z,.52),(84,z,.47)]],
                'Graphite',6,.66,back)
    if not detail:
        p.form([(20,-11,11,8,11),(34,-14,18,11,17),(58,-10,21,8.5,12)],'Grip',8)
        p.form([(56,-10,0,6,26),(70,-11,0,7,37),(83,-9,0,6,34)],'Grip',10,.66,arc)
        for x,y,z,_,r,_ in SPEC[:4]:
            p.form([(y-17,x,z*.94,r*1.1,r),(y-1,x,z,r*.78,r*.78)],'Graphite',6,.7)
        return
    # Peau d'appui, éminences thénar et hypothénar
    p.form([(14,-10,-9,7,11),(22,-12,-12,10.5,16),(40,-11,-19,10.2,18),
            (55,-9,-24,9.7,15),(61,-8,-24,8.5,11)],'Grip',12,.74)
    p.form([(14,-11,11,8,10),(25,-13,15,11.5,17),(39,-14,19,12,19),
            (52,-12,20,10.5,17),(61,-10,21,8.5,11)],'Grip',12,.8)
    for k in range(4):
        x,y,z,l,r,a = SPEC[k]
        p.form([(y-31,-12,z*.85,3.8,r*.53),(y-23,-12,z*.94,6.1,r*.97),
                (y-12,-12,z,6.6,r*.99),(y-7,-11,z,5,r*.86)],
               'Grip',8,.69)
        p.form([(y-22,5,z*.9,4,r*.82),(y-12,3,z,8,r*.97),
                (y-5,2,z,8,r*.93),(y-1,1,z,7,r*.84)],'Graphite',12,.72)


def _segments(i):
    x,y,z,lengths,width,spread = SPEC[i]
    p = Vector((x,y,z))
    for j,length in enumerate(lengths):
        if i == 4:
            d = Vector(((-.36,.71,.64), (-.33,.91,.26), (-.39,.92,.035))[j]).normalized()
            # Pouce en opposition, dos de l'ongle vers le pouce (+Z).
            normal = Vector((.45,.02,.89))
        else:
            angle = math.radians((6,16,24)[j]+(0,1,3,7)[i]*(1+.32*j))
            d = Vector((-sin(angle), cos(angle), math.radians(spread))).normalized()
            normal = X
        zdir = normal.cross(d).normalized()
        basis = Matrix((d.cross(zdir),d,zdir)).transposed()
        endpoint = p+d*length
        yield j, p, endpoint, basis, width*(1,.92,.825)[j]
        p = endpoint


def _phalange(p, i, j, l, w, detail):
    if not detail:
        # LOD vu à distance. Enveloppe monobloc et huit pans par articulation.
        p.axle([(-w,w*.7),(0,w*1.08),(w,w*.7)],'Joint',8)
        tip=j==2
        stop=l if tip else l-.34*w
        start=.54*w
        p.form([(-.22*w,0,0,.68*w,.69*w),(start,0,0,.93*w,.95*w),
                (start+.17*w,0,0,1.05*w,w),(stop-.41*w,0,0,.985*w,.94*w),
                (stop,0,0,(.58 if tip else .72)*w,.74*w)],
               ['Joint','Ivoire','Ivoire','Ivoire'],8,.7)
        for k in range(3):
            # Deux facettes côté préhension, à l'opposé du dos du doigt.
            for face in (3,4):
                p.col[-1-(k+1)*8+face]='Grip'
        return
    n = 12
    # Axe traversant + bague sertie. Diamètre et rayons varient avec la charge.
    r = w * (.985 if j == 0 else .927)
    p.axle([(-w,r*.73),(-w*.8,r),(w*.8,r),(w,r*.73)],'Joint',n)
    if detail:
        for s in (-1,1):
            p.axle(sorted([(w*s*.94,r*.565),(w*s*1.022,r*.505),(w*s*1.043,r*.4)]),
                   'Titane',10)
            p.axle(sorted([(w*s*1.035,r*.345),(w*s*1.053,r*.325)]),'Graphite',8)
    # Fourreau, puis coque arrondie et inserts de préhension
    tip = j == 2
    end = l - (.29*w if tip else .36*w)
    p.form([(0,0,0,.69*w,.7*w),(.52*w,0,0,.84*w,.85*w),
            (end,0,0,.69*w,.74*w),(l-.13*w,0,0,.48*w,.53*w)], 'Graphite', n,.8)
    start=.59*w
    stop=l - (.0 if tip else .54*w)
    # Sur la face dorsale, le bord s'avance sur l'axe des pivots.
    def shell(q):
        t = (q.y-start)/(stop-start)
        bend = (.28 if tip else .38)*q.x
        delta = (t-1)*bend + (0 if tip else t*bend)
        return Vector((q.x, q.y+delta, q.z))
    p.form([(start,.17*w,0,.67*w,.87*w),(start+.21*w,.17*w,0,.82*w,.996*w),
            (stop-(.62 if tip else .23)*w,.15*w,0,.77*w,.93*w),
            (stop+.02*w,.10*w,0,(.46 if tip else .67)*w,(.63 if tip else .82)*w)],
           'Ivoire',n,.7,shell)
    p.form([(start+.12*w,-.52*w,0,.29*w,.63*w),
            (start+.41*w,-.60*w,0,.44*w,.815*w),
            (stop-(.46 if tip else .33)*w,-.57*w,0,.41*w,.77*w),
            (stop+.04*w,-.4*w,0,.31*w,.58*w)],'Grip',8,.79)
    if detail and j == 0:
        p.form([(start+.35*w,.91*w,0,.08*w,.48*w),
                (start+.46*w,.94*w,0,.08*w,.52*w),
                (start+.55*w,.91*w,0,.06*w,.46*w)],'Titane',8,.6)


def creer(s, poignet, axe, avant, add_bone, bind, detail=True):
    """Crée les 15 phalanges sous Hand.L ou Hand.R. detail=False pour le LOD distant."""
    suffix = '.L' if s == 1 else '.R'
    hand = 'Hand'+suffix
    frame = _basis(s, axe, avant)
    def world(v):
        return Vector(poignet) + .001*(frame @ v)
    p = _Piece(Vector(poignet), frame)
    _hand(p, detail)
    p.finish(hand, bind)
    for i, digit in enumerate(DIGITS):
        parent = hand
        for j, a, b, basis, width in _segments(i):
            name = '%s.%02d%s' % (digit, j+1, suffix)
            add_bone(name, world(a), world(b), parent)
            ph = _Piece(world(a), frame @ basis)
            _phalange(ph, i, j, (b-a).length, width, detail)
            ph.finish(name, bind)
            parent = name


def _key(rig, name):
    """Accepte la convention d'édition et celle du GLB pour Godot."""
    if name in rig.data.bones:
        return name
    return name.replace('.', '_').lower()


def _frame_from_rig(rig, s, suffix):
    # Mesurer le transversal du métacarpe pour tolérer le roll de Hand.
    wrist = rig.data.bones[_key(rig,'Hand'+suffix)]
    y = (wrist.tail_local - wrist.head_local).normalized()
    u = rig.data.bones[_key(rig,'Index.01'+suffix)].head_local - rig.data.bones[_key(rig,'Pinky.01'+suffix)].head_local
    u -= y*u.dot(y)
    z = u*(SPEC[0][2]-SPEC[3][2]) + s*y.cross(u)*(SPEC[0][0]-SPEC[3][0])
    return _basis(s, y, z)


def _cup(point, length, i, j, width, radius):
    # Intersection cercle/sphère, à écartement constant des doigts.
    # Le pouce s'oppose en XZ, les 4 autres contacts roulent en XY.
    centre = Vector((-radius-20,77,1))
    v = point-centre
    thumb = i == 4
    h, k = (2,1) if thumb else (1,2)
    spread = (43+10*j-point.y) if thumb else sin(math.radians(SPEC[i][5])) * length
    offset = v[k]+spread
    tip = radius + width*(1.025 if j==2 else 1.073)
    a = math.hypot(v.x,v[h])
    b = math.sqrt(max(.01,tip*tip-offset*offset))
    theta = math.atan2(v[h],v.x) + math.acos(max(-1,min(1,
           (a*a+b*b-length*length+spread*spread)/(2*a*b))))
    target = Vector((b*cos(theta),0,0))
    target[h], target[k] = b*sin(theta), offset
    return (target-v).normalized()


def pose(armature, s, index=0, grip=0, tenue=0, rayon=.12):
    """Pressions et tenue de 0 à 1. Rayon du ballon en mètres.

    Fonctionne sans mise à jour intermédiaire de la scène, y compris si
    le poignet ou le coude est déjà animé. Rotation uniquement des 15 doigts.
    """
    suffix = '.L' if s == 1 else '.R'
    frame = _frame_from_rig(armature, s, suffix)
    wrist = armature.data.bones[_key(armature,'Hand'+suffix)].matrix_local.to_quaternion()
    index,grip,tenue = [min(1.,max(0.,q)) for q in (index,grip,tenue)]
    for i,digit in enumerate(DIGITS):
        curl = index if i==0 else .60*grip+.40*index if i==4 else grip
        prev_rest = prev_closed = prev_cup = wrist
        p = Vector(SPEC[i][:3])
        for j,a,b,basis,width in _segments(i):
            name = '%s.%02d%s' % (digit, j+1, suffix)
            pb = armature.pose.bones[_key(armature,name)]
            rest = pb.bone.matrix_local.to_quaternion()
            neutral = rest @ Y
            if i==4:
                bent = Vector(((-.78,.53,.33),(-.39,.79,-.47),(-.07,.59,-.81))[j]).normalized()
            else:
                angle = math.radians((54,126,171)[j]+i*2.7)
                bent = Vector((-sin(angle), cos(angle), 0))
            target = _cup(p,(b-a).length,i,j,width,1000*rayon)
            p += target*(b-a).length
            closed = neutral.rotation_difference(frame @ bent) @ rest
            cup = neutral.rotation_difference(frame @ target) @ rest
            relative_inv = rest.inverted() @ prev_rest
            q_closed = relative_inv @ prev_closed.inverted() @ closed
            q_cup = relative_inv @ prev_cup.inverted() @ cup
            pb.rotation_mode='QUATERNION'
            pb.rotation_quaternion=Quaternion().slerp(q_closed,curl).slerp(q_cup,tenue)
            prev_rest, prev_closed, prev_cup = rest, closed, cup
