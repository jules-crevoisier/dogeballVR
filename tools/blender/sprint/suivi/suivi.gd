extends RefCounted

## Avatar facing +Z. XR transforms are world-space, in metres, with -Z
## forward and +Y top (thumb for the hand). No animation player or time input.
const EYES := Vector3(0, .100, .075)
const XR_TO_MODEL := Basis(Vector3.UP, PI)
const SIDES := ["_l","_r"]
const DIGITS := ["index", "middle", "ring", "pinky", "thumb"]

var skeleton: Skeleton3D
var bones := {}
var rest := {}
var fk := {}
var poses := {}
var frame := {}
var centres := {}
var hand_ball := {}
var neutral_eyes: Vector3
var yaw := Basis.IDENTITY
var clipped := 0

static func vec(a: Array) -> Vector3:
    return Vector3(a[0], a[1], a[2])

func setup(s: Skeleton3D, data: Dictionary) -> bool:
    skeleton = s
    s.reset_bone_poses()
    for i in s.get_bone_count():
        var name := s.get_bone_name(i).to_lower().replace(".","_")
        bones[name] = i
        rest[name] = s.global_transform * s.get_bone_global_rest(i)
        fk[i] = rest[name]
    fk[-1] = s.global_transform
    var required := ["pelvis","chest","neck_01","head"]
    for side in SIDES:
        for limb in ["upperarm", "lowerarm", "hand", "thigh", "calf", "foot"]:
            required.append(limb + side)
        for digit in DIGITS:
            for j in range(1,4):
                required.append(digit + "_0" + str(j) + side)
    for n in required:
        if not bones.has(n):
            push_error("Os manquant : " + n + " / " + str(bones.keys()))
            return false
    neutral_eyes = rest.head.origin + EYES
    for side in SIDES:
        var name: String = "hand" + side
        var item: Dictionary = data.hands[name]
        var f := vec(item.fingers).normalized()
        var t := vec(item.thumb).normalized()
        frame[side] = Basis(f.cross(t), t, -f).orthonormalized()
        hand_ball[side] = vec(item.ball_center_m)
        centres[side] = hand_ball[side] - vec(item.palm) * (data.radius_m + .020)
    for pose in data.poses:
        poses[pose] = {}
        for name in data.poses[pose]:
            var q: Array = data.poses[pose][name]
            poses[pose][name] = Quaternion(q[0],q[1],q[2],q[3]).normalized()
    return true

func global_pose(name: String) -> Transform3D:
    return skeleton.global_transform * skeleton.get_bone_global_pose(bones[name])

func tracked_hand(side: String) -> Transform3D:
    var g := global_pose("hand" + side)
    return Transform3D(g.basis * frame[side], g * centres[side])

func eyes() -> Transform3D:
    var g := global_pose("head")
    var delta: Basis = g.basis * rest.head.basis.inverse()
    return Transform3D(delta * XR_TO_MODEL, g.origin + delta * EYES)

func ball_contact(side: String) -> Vector3:
    return global_pose("hand"+side) * hand_ball[side]

func _parent(i: int) -> Transform3D:
    return fk[skeleton.get_bone_parent(i)]

func _anchor(name: String) -> Vector3:
    var i: int = bones[name]
    return _parent(i) * skeleton.get_bone_rest(i).origin

func _orient(name: String, world: Basis) -> void:
    var i: int = bones[name]
    var parent := _parent(i)
    var local := (parent.basis.inverse() * world).orthonormalized()
    skeleton.set_bone_pose_rotation(i, local.get_rotation_quaternion())
    fk[i] = Transform3D(world, _anchor(name))

func _rotate(name: String, delta: Basis) -> void:
    _orient(name, delta * rest[name].basis)

func _fingers(side: String, held: float, trigger: float, grip: float) -> void:
    for finger in DIGITS:
        var amount := trigger if finger == "index" else grip
        if finger == "thumb":
            amount = lerpf(grip,trigger,.4)
        for j in range(1,4):
            var name: String = finger + "_0" + str(j) + side
            var free: Quaternion = poses.repos[name].slerp(poses.poing[name],amount)
            skeleton.set_bone_pose_rotation(bones[name],free.slerp(poses.tenue[name],held).normalized())

# Use the wrist twist about the forearm only. The elbow hinge and the flexion
# of the wrist itself are not inferred from the orientation of a gun-style grip.
static func _roll(aim: Vector3, ref: Vector3, target: Vector3) -> Basis:
    var p := ref.slide(aim)
    var q := target.slide(aim)
    var w := smoothstep(.12, .55, minf(p.length(), q.length()))
    return Basis(aim, clampf(p.signed_angle_to(q, aim), -1.60, 1.60) * w)

func _chain(a: String, b: String, c: String, target: Vector3, pole: Vector3, end_basis: Basis, thumb: Vector3) -> void:
    var origin := _anchor(a)
    var axis := (target - origin).normalized()
    var u: Vector3 = rest[b].origin - rest[a].origin
    var v: Vector3 = rest[c].origin - rest[b].origin
    var near := absf(u.length() - v.length()) + .00001
    var far := u.length() + v.length() - .00001
    var d := clampf(origin.distance_to(target), near, far)
    if absf(origin.distance_to(target)-d) > .0001: clipped += 1
    if axis.is_zero_approx(): axis = Vector3.DOWN
    var bend := pole.slide(axis)
    if bend.length_squared() < .00001:
        bend = yaw.x.slide(axis)
        if bend.length_squared() < .00001: bend = yaw.y.slide(axis)
    var x := (u.length_squared() - v.length_squared() + d*d) / (2.*d)
    var y := sqrt(maxf(0., u.length_squared() - x*x))
    var elbow := origin + axis*x + bend.normalized()*y
    var first := (elbow - origin).normalized()
    var second := (origin + d*axis - elbow).normalized()
    var up := Basis(Quaternion(u.normalized(),first))
    var low := Basis(Quaternion(v.normalized(),second))
    # The physical hinge is the transverse X axis of the Blender metal
    # shell. Align its axle with the elbow / knee bending plane. Only the
    # wrist turns with the tracked palm when the elbow is flexed.
    var arm := not thumb.is_zero_approx()
    var hinge := second.cross(first) if arm else first.cross(second)
    var neutral := Basis(Quaternion(Vector3.DOWN,v.normalized())) * Vector3.RIGHT
    if arm:
        var ref: Vector3 = low * (rest[c].basis * thumb)
        low = _roll(second,ref,end_basis * thumb) * low
    if not hinge.is_zero_approx():
        var influence := smoothstep(.015,.16,hinge.length())
        var twist := (low * neutral).signed_angle_to(hinge,second)
        low = Basis(second,twist*influence)*low
    _rotate(a,up)
    _rotate(b,low)
    _orient(c,end_basis)

func _arm(side: String, tracking: Transform3D, hold: float, trigger: float, grip: float) -> void:
    var sign_x := 1. if side == "_l" else -1.
    var basis: Basis = tracking.basis * frame[side].inverse()
    var wrist: Vector3 = tracking.origin - basis * centres[side]
    var axis := (wrist - _anchor("upperarm"+side)).normalized()
    var pole := (yaw * Vector3(sign_x*.78, -.83, -.56)).slide(axis).normalized()
    var hint := tracking.basis.z.slide(axis)
    if not hint.is_zero_approx():
        pole = pole.lerp(hint.normalized(), .45 * smoothstep(.08,.38,hint.length()))
    _chain("upperarm"+side,"lowerarm"+side,"hand"+side,wrist,pole,basis,frame[side].y)
    _fingers(side,hold,trigger,grip)

func _leg(side: String, base: Vector3) -> void:
    var sign_x := 1. if side=="_l" else -1.
    var name := "foot"+side
    var foot: Vector3 = base + yaw * rest[name].origin
    var facing := yaw * Basis(Vector3.UP,sign_x*.105)
    _chain("thigh"+side,"calf"+side,name,foot,yaw * Vector3(sign_x*.34,0,1),facing*rest[name].basis,Vector3.ZERO)

## head and palms are measured. Knees and elbows are inferred by a two-link
## geometric solve. Orient planted feet with the body in this stationary preview.
func solve(head: Transform3D, left: Transform3D, right: Transform3D, hold := Vector2.ZERO, trigger := Vector2.ZERO, grip := Vector2.ZERO, floor_pose = null) -> void:
    clipped = 0
    var look := head.basis * XR_TO_MODEL
    var direction := look.z.slide(Vector3.UP)
    # Optional floor transform separates the optical heading from the planted
    # feet (e.g. looking to one side with the torso still facing the ball).
    if floor_pose is Transform3D:
        yaw = floor_pose.basis.orthonormalized()
    elif direction.length_squared() > .001:
        var forward := direction.normalized()
        yaw = Basis(Vector3.UP.cross(forward), Vector3.UP, forward)
    var squat := clampf((neutral_eyes.y - head.origin.y)/.49,0.,1.)
    var pelvis := yaw * Basis(Vector3.RIGHT, squat * .205)
    var chest := yaw * Basis(Vector3.RIGHT, squat * .385)
    var neck := chest.slerp(look,.5)
    var hip: Vector3 = head.origin - look * EYES
    hip -= neck * (rest.head.origin-rest.neck_01.origin)
    hip -= chest * (rest.neck_01.origin-rest.chest.origin)
    hip -= pelvis * (rest.chest.origin-rest.pelvis.origin)
    var id: int = bones.pelvis
    skeleton.set_bone_pose_position(id, _parent(id).affine_inverse() * hip)
    _rotate("pelvis",pelvis)
    fk[id] = Transform3D(fk[id].basis,hip)
    _rotate("chest",chest)
    _rotate("neck_01",neck)
    _rotate("head",look)
    var base := (head.origin - yaw*neutral_eyes).slide(Vector3.UP)
    if floor_pose is Transform3D:
        base = floor_pose.origin
    _leg("_l",base)
    _leg("_r",base)
    _arm("_l",left,hold.x,trigger.x,grip.x)
    _arm("_r",right,hold.y,trigger.y,grip.y)
    skeleton.force_update_all_bone_transforms()

