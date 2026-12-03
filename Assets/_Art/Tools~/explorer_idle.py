"""Relaxed standing idles for the explorers (the in-match StateStand idle), built on the Quaternius UAL1 skeleton (CC0).

The pack's Idle_Loop is an athletic "ready" stance (feet 36 cm apart and 39 cm staggered, knees bent 14-27 deg, torso
leaning 12-17 deg, fists): the user said it looks like a fighting game (2026-11-30). Every other standing idle in UAL 1/2
shares that stance, so the candidates are rebuilt here from the pack's T-pose:
  B   Idle_Loop edited: same motion as now (slowed to 4 s, softened), narrow stance, straight knees, upright, open hands
  C1  upright symmetric stance + slow breathing (4 s)
  C2  weight on the right leg (contrapposto) + slow breathing (4 s)
The user picked C2 from the review sheet on 2026-12-01 (CHOSEN); the FBX holds only that take unless --only says more.
Legs are placed by analytic two-bone IK (feet planted), arms are built in the character frame (hanging by gravity,
following a share of the chest's breathing), fingers are the pack fist relaxed toward straight.

blender -b -P explorer_idle.py -- <UAL1_Standard.glb> <out_dir> [--only B,C1,C2] [--render] [--fbx <file.fbx>] [--set key=value ...]
  <UAL1_Standard.glb>  Import~/r9_animations/ual1/x/Universal Animation Library[Standard]/Unreal-Godot/UAL1_Standard.glb
  --fbx                Source~/Explorers/Explorer_IdleRelaxed.fbx, read by ExplorerAnimSetup ("Relaxed")
  <out_dir>            idle_report.json (stance numbers per take) and the --render previews
Character faces -Y in Blender (glTF import), left = +X. The FBX is written like the pack's own Unity FBX (Z up,
-Y forward, nothing on the Armature node); ExplorerAnimSetup imports it with Bake Axis Conversion like the pack."""
import bpy, sys, os, math, json
from mathutils import Vector, Matrix, Quaternion

X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
D = math.pi / 180
FPS = 24

# ------------------------------------------------------------------ candidates
BASE = dict(
    length=4.0,            # loop length (s)
    half_width=0.105,      # ankle x from the centre line (m); the pack T-pose has 0.089, Idle_Loop 0.18
    stagger=0.0,           # left ankle ahead of the right (m)
    toe_l=8.0, toe_r=8.0,  # toe-out (deg)
    knee=5.0,              # knee flex of the straighter leg (deg)
    pelvis_x=0.0,          # pelvis shift to the left (+) / right (-) (m)
    pelvis_y=0.0,          # pelvis shift backward (+) (m)
    pelvis_roll=0.0,       # left hip down (+) (deg)
    lean=4.0,              # upper body forward lean, spread over spine_01..03 (deg)
    side=0.0,              # upper body tilt toward the right shoulder (+) (deg)
    head_down=3.0,         # head bone pitch below its rest pitch (deg)
    clav_down=3.0, clav_fwd=4.0,       # shoulders dropped / forward (deg)
    arm_abd=9.0, arm_fwd=3.0, arm_in=12.0,   # upper arm out from vertical, forward, internally rotated (deg)
    elbow=16.0,            # elbow flex (deg)
    wrist_flex=8.0, wrist_ulnar=6.0,
    finger=0.42, thumb=0.30,  # share of the pack fist (0 = straight, 1 = fist)
    breathe=1.0,           # breathing amplitude scale (C); 0 = none
    sway=1.0,              # body sway scale (C)
    follow=0.7,            # how much the arms follow the chest's motion
    motion=0.0,            # share of Idle_Loop's own motion (B)
    bob=0.0,               # share of Idle_Loop's up-down pelvis bob (B)
    arm_motion=0.0,        # share of Idle_Loop's arm motion (B)
    stagger_keep=0.0,      # share of Idle_Loop's foot stagger (B)
)
CANDIDATES = {
    "B": dict(motion=0.5, bob=0.3, arm_motion=0.35, stagger_keep=0.15, toe_l=7.0, toe_r=15.0, knee=5.0, breathe=0.0,
              sway=0.0, side=1.5),
    "C1": dict(),
    "C2": dict(pelvis_x=-0.035, pelvis_roll=3.5, side=4.5, toe_l=14.0, toe_r=7.0, half_width=0.11, stagger=0.06,
               knee=3.0, lean=3.0),
}
CHOSEN = "C2"   # user 2026-12-01
TAKE = "Idle_Relaxed_%s_Loop"


# ------------------------------------------------------------------ skeleton maths
class Rig:
    def __init__(self, arm):
        self.arm = arm
        bones = arm.data.bones
        self.rest = {b.name: b.matrix_local.copy() for b in bones}
        self.parent = {b.name: (b.parent.name if b.parent else None) for b in bones}
        self.order = []

        def visit(b):
            self.order.append(b.name)
            for c in b.children:
                visit(c)
        for b in bones:
            if b.parent is None:
                visit(b)
        self.rel = {n: (self.rest[p].inverted() @ self.rest[n]) if p else self.rest[n].copy() for n, p in self.parent.items()}
        self.rrot = {n: m.to_quaternion() for n, m in self.rest.items()}

    def fk(self, basis):
        pose = {}
        for n in self.order:
            p = self.parent[n]
            pose[n] = (pose[p] @ self.rel[n] if p else self.rel[n]) @ basis[n]
        return pose

    def set_pose(self, basis, n, M):
        """Set bone n's armature-space pose matrix to M (its parent's current pose stays)."""
        pose = self.fk(basis)
        p = self.parent[n]
        base = pose[p] @ self.rel[n] if p else self.rel[n]
        basis[n] = base.inverted() @ M

    def turn(self, basis, n, q, pivot=None):
        """Rotate bone n (and everything under it) by the armature-space rotation q about pivot (default: its head)."""
        M = self.fk(basis)[n]
        pv = M.translation.copy() if pivot is None else pivot
        R = q.to_matrix().to_4x4()
        self.set_pose(basis, n, Matrix.Translation(pv) @ R @ Matrix.Translation(-pv) @ M)

    def place(self, basis, n, rot, at=None):
        """Bone n gets the armature-space rotation rot (quaternion) at its current head (or at)."""
        M = rot.to_matrix().to_4x4()
        M.translation = self.fk(basis)[n].translation if at is None else at
        self.set_pose(basis, n, M)


def slerp_id(q, k):
    """k of the rotation q, the short way round (q and -q are the same rotation; slerp would take the long path)."""
    if q.w < 0:
        q = -q
    return Quaternion().slerp(q, k)


def mean_quat(qs):
    """Average rotation (signs aligned to the first). Plain floats: mathutils' 4D Vector.normalize() skips the 4th value."""
    ref = tuple(qs[0])
    acc = [0.0, 0.0, 0.0, 0.0]
    for q in qs:
        v = tuple(q)
        s = 1.0 if sum(a * b for a, b in zip(v, ref)) >= 0 else -1.0
        acc = [a + s * b for a, b in zip(acc, v)]
    n = math.sqrt(sum(a * a for a in acc))
    return Quaternion([a / n for a in acc])


def pitch_of(v):
    """Forward (-Y) tilt of a direction from vertical, degrees."""
    return math.degrees(math.atan2(-v.y, v.z))


def leg_ik(rig, basis, s, ankle, toe_deg):
    T, C, F = "thigh_" + s, "calf_" + s, "foot_" + s
    sg = 1.0 if s == "l" else -1.0
    pose = rig.fk(basis)
    H, K, A = pose[T].translation, pose[C].translation, pose[F].translation
    L1, L2 = (K - H).length, (A - K).length
    d = min((ankle - H).length, (L1 + L2) * 0.99995)
    ext_want = math.pi - math.acos(max(-1.0, min(1.0, (L1 * L1 + L2 * L2 - d * d) / (2 * L1 * L2))))
    u1, u2 = (K - H).normalized(), (A - K).normalized()
    ext_now = u1.angle(u2)
    n = u1.cross(u2)
    # the knee bends forward about +X (left); a cross product pointing the other way means it is hyperextended
    if n.length < 1e-6:
        n = X.copy()
    elif n.dot(X) < 0:
        n, ext_now = -n.normalized(), -ext_now
    else:
        n = n.normalized()
    rig.turn(basis, C, Quaternion(n, ext_want - ext_now), K)
    A2 = rig.fk(basis)[F].translation
    rig.turn(basis, T, (A2 - H).rotation_difference(ankle - H), H)
    # knee over the toes
    pose = rig.fk(basis)
    axis = (ankle - H).normalized()
    pole = Vector((math.sin(sg * toe_deg * 0.6 * D), -math.cos(toe_deg * 0.6 * D), 0.0))
    kv = pose[C].translation - H
    kv -= axis * kv.dot(axis)
    pv = pole - axis * pole.dot(axis)
    if kv.length > 1e-5 and pv.length > 1e-5:
        a = kv.angle(pv)
        if kv.cross(pv).dot(axis) < 0:
            a = -a
        rig.turn(basis, T, Quaternion(axis, a), H)
    # foot flat as in the T-pose, turned out
    rig.place(basis, F, Quaternion(Z, sg * toe_deg * D) @ rig.rrot[F])


def knee_flex(rig, basis, s):
    pose = rig.fk(basis)
    H, K, A = (pose[b + s].translation for b in ("thigh_", "calf_", "foot_"))
    return math.degrees((K - H).angle(A - K))


# ------------------------------------------------------------------ one frame
class Source:
    """The pack clips this needs: T-pose, Idle_Loop samples (B's motion, the fist)."""

    def __init__(self, rig, scene):
        self.rig, self.scene = rig, scene
        self.tpose = self.sample("A_TPose", 0)
        idle = bpy.data.actions["Idle_Loop"]
        self.f0, self.f1 = idle.frame_range
        self.idle = [self.sample("Idle_Loop", self.f0 + (self.f1 - self.f0) * i / 60) for i in range(61)]
        names = rig.order
        self.idle_mean = {n: mean_quat([b[n].to_quaternion() for b in self.idle[:-1]]) for n in names}
        poses = [rig.fk(b) for b in self.idle[:-1]]
        self.pel_mean = sum((p["pelvis"].translation for p in poses), Vector()) / len(poses)
        self.pel_rot_mean = mean_quat([p["pelvis"].to_quaternion() for p in poses])
        self.ank_mean = {s: sum((p["foot_" + s].translation for p in poses), Vector()) / len(poses) for s in "lr"}
        self.poses = poses + [rig.fk(self.idle[-1])]

    def sample(self, act_name, frame):
        arm = self.rig.arm
        act = bpy.data.actions[act_name]
        ad = arm.animation_data
        ad.action = act
        if len(act.slots):
            ad.action_slot = act.slots[0]
        self.scene.frame_set(int(frame), subframe=frame - int(frame))
        return {pb.name: pb.matrix_basis.copy() for pb in arm.pose.bones}

    def idle_at(self, u):
        """Idle_Loop basis at loop fraction u (0..1), linear between the 61 samples (quaternion slerp)."""
        x = (u % 1.0) * 60
        i = min(int(x), 59)
        f = x - i
        a, b = self.idle[i], self.idle[i + 1]
        out = {}
        for n in a:
            qa, qb = a[n].to_quaternion(), b[n].to_quaternion()
            if qa.dot(qb) < 0:
                qb = -qb
            M = qa.slerp(qb, f).to_matrix().to_4x4()
            M.translation = a[n].translation.lerp(b[n].translation, f)
            out[n] = M
        return out

    def idle_pose_at(self, u):
        x = (u % 1.0) * 60
        i = min(int(x), 59)
        f = x - i
        return self.poses[i], self.poses[i + 1], f


SPINE = ("spine_01", "spine_02", "spine_03")
FINGERS = ("index", "middle", "ring", "pinky")


def build(rig, src, p, u, still=False):
    """Basis dict for loop fraction u. still=True leaves out every time-varying part (the static base pose)."""
    basis = {n: m.copy() for n, m in src.tpose.items()}
    w = 0.0 if still else 1.0
    ph = 2 * math.pi * u
    breath = (math.sin(ph) - 0.22 * math.sin(2 * ph + 0.6)) * p["breathe"] * w   # inhale quicker than exhale
    sway = math.sin(ph + 0.9) * p["sway"] * w
    sway2 = math.cos(ph + 0.4) * p["sway"] * w
    mot = p["motion"] * w
    amot = p["arm_motion"] * w
    if mot or amot:
        ib = src.idle_at(u)
        delta = lambda n: ib[n].to_quaternion() @ src.idle_mean[n].inverted()
        pa, pb, f = src.idle_pose_at(u)
        pel_now = pa["pelvis"].translation.lerp(pb["pelvis"].translation, f)
        qa, qb = pa["pelvis"].to_quaternion(), pb["pelvis"].to_quaternion()
        if qa.dot(qb) < 0:
            qb = -qb
        pel_rot_delta = qa.slerp(qb, f) @ src.pel_rot_mean.inverted()

    # pelvis: place, tilt, breathe / borrow Idle_Loop's bob
    pose = rig.fk(basis)
    P = pose["pelvis"]
    off = Vector((p["pelvis_x"], p["pelvis_y"], p["_z"]))
    off += Vector((0.005 * sway, 0.003 * sway2, 0.0))   # no up-down: near straight the knee angle is hypersensitive
    rot = Quaternion(Y, p["pelvis_roll"] * D) @ P.to_quaternion()
    if mot:
        dm = (pel_now - src.pel_mean) * mot
        dm.z = (pel_now.z - src.pel_mean.z) * p["bob"] * w
        off += dm
        rot = slerp_id(pel_rot_delta, mot) @ rot
    rig.place(basis, "pelvis", rot, P.translation + off)

    # legs: feet planted
    for s in "lr":
        sg = 1.0 if s == "l" else -1.0
        y = (p["stagger"] * (-0.5 if s == "l" else 0.5))
        if p["stagger_keep"]:
            m = (src.ank_mean["l"].y + src.ank_mean["r"].y) * 0.5
            y += (src.ank_mean[s].y - m) * p["stagger_keep"]
        ankle = Vector((sg * p["half_width"], src.tpose_ankle_y + y, src.tpose_ankle_z))
        leg_ik(rig, basis, s, ankle, p["toe_" + s])

    # spine: lean forward, tilt sideways, breathe (chest lifts on the in-breath)
    shares = (0.25, 0.35, 0.40)
    for n, k in zip(SPINE, shares):
        q = Quaternion(X, k * p["lean"] * D) @ Quaternion(Y, -k * p["side"] * D)
        if n != "spine_01":
            q = Quaternion(X, -0.5 * breath * D * (1.0 if n == "spine_03" else 0.6)) @ q
        rig.turn(basis, n, q)
        if mot:
            basis[n] = (slerp_id(delta(n), mot).to_matrix().to_4x4()) @ basis[n]
    # pelvis roll: put the shoulders back level-ish (the rest of the counter-tilt is in "side")
    # neck + head: look ahead, a little down; slow drift
    if mot:
        for n in ("neck_01", "Head"):
            basis[n] = (slerp_id(delta(n), mot).to_matrix().to_4x4()) @ basis[n]
    pose = rig.fk(basis)
    hd = pose["Head"].col[1].xyz.normalized()
    want = pitch_of(rig.rest["Head"].col[1].xyz) + p["head_down"]
    rig.turn(basis, "neck_01", Quaternion(X, 0.4 * (want - pitch_of(hd)) * D))
    pose = rig.fk(basis)
    hd = pose["Head"].col[1].xyz.normalized()
    side_now = math.degrees(math.atan2(hd.x, hd.z))
    q = Quaternion(X, (want - pitch_of(hd)) * D) @ Quaternion(Y, -side_now * 0.8 * D)
    q = Quaternion(Z, 1.3 * math.sin(ph + 2.1) * w * p["sway"] * D) @ Quaternion(X, 0.5 * math.sin(2 * ph + 0.5) * w * p["sway"] * D) @ q
    rig.turn(basis, "Head", q)

    # shoulders
    for s in "lr":
        sg = 1.0 if s == "l" else -1.0
        q = Quaternion(Z, -sg * p["clav_fwd"] * D) @ Quaternion(Y, sg * (p["clav_down"] - 1.1 * breath) * D)
        rig.turn(basis, "clavicle_" + s, q)
        if amot:
            n = "clavicle_" + s
            basis[n] = (slerp_id(delta(n), amot).to_matrix().to_4x4()) @ basis[n]

    # arms: hanging by gravity in the character frame; follow part of the chest's motion
    pose = rig.fk(basis)
    chest = pose["spine_03"].to_quaternion() @ rig.rrot["spine_03"].inverted()
    if not still:
        follow = slerp_id(chest @ p["_chest0"].inverted(), p["follow"])
    else:
        follow = Quaternion()
    for s in "lr":
        sg = 1.0 if s == "l" else -1.0
        r_down = Quaternion(Y, sg * (90.0 - p["arm_abd"]) * D)
        swing = p["arm_fwd"] + 0.5 * math.sin(ph + 1.7) * p["sway"] * w
        r_fwd = Quaternion(X, -swing * D)
        r0 = r_fwd @ r_down
        d = r0 @ Vector((sg, 0, 0))
        r_ua = Quaternion(d, sg * p["arm_in"] * D) @ r0
        rig.place(basis, "upperarm_" + s, follow @ r_ua @ rig.rrot["upperarm_" + s])
        flex = Quaternion(r_ua @ Z, -sg * p["elbow"] * D) @ r_ua
        rig.place(basis, "lowerarm_" + s, follow @ flex @ rig.rrot["lowerarm_" + s])
        wrist = Quaternion(Y, sg * p["wrist_flex"] * D) @ Quaternion(Z, sg * p["wrist_ulnar"] * D)
        rig.place(basis, "hand_" + s, follow @ flex @ wrist @ rig.rrot["hand_" + s])
        if amot:
            for n in ("upperarm_" + s, "lowerarm_" + s):
                basis[n] = (slerp_id(delta(n), amot).to_matrix().to_4x4()) @ basis[n]
        # fingers: the pack fist, relaxed toward straight
        for fn in FINGERS:
            for j in (1, 2, 3):
                n = "%s_0%d_%s" % (fn, j, s)
                basis[n] = slerp_id(src.idle_mean[n], p["finger"]).to_matrix().to_4x4()
        for j in (1, 2, 3):
            n = "thumb_0%d_%s" % (j, s)
            basis[n] = slerp_id(src.idle_mean[n], p["thumb"]).to_matrix().to_4x4()
    return basis


def solve_height(rig, src, p):
    """Pelvis height so the straighter knee bends at least p['knee'] degrees all through the loop (never locks, the
    feet never leave the floor)."""
    p["_chest0"] = Quaternion()
    us = [i / 16 for i in range(16)]

    def straightest(z):
        p["_z"] = z
        return min(min(knee_flex(rig, b, "l"), knee_flex(rig, b, "r")) for b in (build(rig, src, p, u) for u in us))
    lo, hi = -0.15, 0.08
    for _ in range(26):
        mid = (lo + hi) * 0.5
        if straightest(mid) > p["knee"]:
            lo = mid        # too bent: raise
        else:
            hi = mid
    p["_z"] = (lo + hi) * 0.5


def params(name, overrides):
    p = dict(BASE)
    p.update(CANDIDATES[name])
    p.update(overrides)
    return p


# ------------------------------------------------------------------ main
def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    glb, out = argv[0], argv[1]
    opts = argv[2:]
    only = opts[opts.index("--only") + 1].split(",") if "--only" in opts else [CHOSEN]
    fbx = opts[opts.index("--fbx") + 1] if "--fbx" in opts else None
    overrides = {}
    if "--set" in opts:
        for kv in opts[opts.index("--set") + 1:]:
            if kv.startswith("--"):
                break
            k, v = kv.split("=")
            overrides[k] = float(v)
    os.makedirs(out, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb)
    scene = bpy.context.scene
    scene.render.fps, scene.render.fps_base = FPS, 1.0
    arm = next(o for o in scene.objects if o.type == "ARMATURE")
    ad = arm.animation_data or arm.animation_data_create()
    for t in list(ad.nla_tracks):
        ad.nla_tracks.remove(t)
    rig = Rig(arm)
    src = Source(rig, scene)
    tp = rig.fk(src.tpose)
    src.tpose_ankle_y = (tp["foot_l"].translation.y + tp["foot_r"].translation.y) * 0.5
    src.tpose_ankle_z = (tp["foot_l"].translation.z + tp["foot_r"].translation.z) * 0.5

    report = {}
    made = []
    for name in only:
        p = params(name, overrides)
        solve_height(rig, src, p)
        p["_chest0"] = Quaternion()
        b0 = build(rig, src, p, 0.0, still=True)
        pose0 = rig.fk(b0)
        p["_chest0"] = pose0["spine_03"].to_quaternion() @ rig.rrot["spine_03"].inverted()
        act = bpy.data.actions.new(TAKE % name)
        ad.action = act
        n = int(round(p["length"] * FPS))
        prev = {}
        stats = []
        for i in range(n + 1):
            b = build(rig, src, p, i / n)
            for pb in arm.pose.bones:
                loc, q, sc = b[pb.name].decompose()
                if pb.name in prev and q.dot(prev[pb.name]) < 0:
                    q = -q
                prev[pb.name] = q
                pb.location, pb.rotation_quaternion, pb.scale = loc, q, sc
                pb.keyframe_insert("location", frame=i, group=pb.name)
                pb.keyframe_insert("rotation_quaternion", frame=i, group=pb.name)
                pb.keyframe_insert("scale", frame=i, group=pb.name)
            pose = rig.fk(b)
            stats.append(dict(knee_l=knee_flex(rig, b, "l"), knee_r=knee_flex(rig, b, "r"),
                              pelvis=list(pose["pelvis"].translation),
                              ank_l=list(pose["foot_l"].translation), ank_r=list(pose["foot_r"].translation),
                              lean=pitch_of(pose["spine_03"].col[1].xyz.normalized()),
                              head=pitch_of(pose["Head"].col[1].xyz.normalized())))
        for fc in getattr(act, "fcurves", []):
            for kp in fc.keyframe_points:
                kp.interpolation = "LINEAR"
        made.append(act)
        report[name] = dict(params={k: v for k, v in p.items() if not k.startswith("_")}, pelvis_z_offset=p["_z"],
                            frames=n, first=stats[0], mid=stats[n // 2],
                            knee_range=[min(min(s["knee_l"], s["knee_r"]) for s in stats), max(max(s["knee_l"], s["knee_r"]) for s in stats)])
        print("BUILT", act.name, "frames", n, "pelvis dz %.3f" % p["_z"], "knees", report[name]["knee_range"])
    with open(os.path.join(out, "idle_report.json"), "w") as f:
        json.dump(report, f, indent=1)

    if "--render" in opts:
        render(scene, arm, made + [bpy.data.actions["Idle_Loop"]], out)
    if fbx:
        export(scene, arm, made, fbx)


def render(scene, arm, acts, out):
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0))
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light, sh.color_type, sh.single_color = "STUDIO", "SINGLE", (0.75, 0.72, 0.68)
    sh.show_shadows, sh.show_cavity = True, True
    scene.render.resolution_x, scene.render.resolution_y = 380, 640
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = 85
    scene.collection.objects.link(cam)
    scene.camera = cam
    views = {"front": ((2.4, -6.2, 1.15), (0, 0, 0.88)), "side": ((6.6, 0, 1.0), (0, 0, 0.88))}
    ad = arm.animation_data
    for act in acts:
        ad.action = act
        if len(act.slots):
            ad.action_slot = act.slots[0]
        f0, f1 = act.frame_range
        for i, fr in enumerate((0.0, 0.5)):
            frame = f0 + (f1 - f0) * fr
            scene.frame_set(int(frame), subframe=frame - int(frame))
            for v, (loc, tgt) in views.items():
                cam.location = loc
                cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
                scene.render.filepath = os.path.join(out, "%s__%d__%s.png" % (act.name, i, v))
                bpy.ops.render.render(write_still=True)


def export(scene, arm, acts, path):
    """Armature + mannequin, one take per candidate, facing Unity +Z."""
    keep = set(a.name for a in acts)
    for a in list(bpy.data.actions):
        if a.name not in keep:
            bpy.data.actions.remove(a)
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.location, pb.rotation_quaternion, pb.scale = (0, 0, 0), (1, 0, 0, 0), (1, 1, 1)
    for o in list(scene.objects):
        if o.type == "MESH" and o.parent is not arm:
            bpy.data.objects.remove(o)
    # Same axes as the pack's own Unity FBX (Z up, -Y forward: GlobalSettings Up Z+, Front Y+, Coord X-). That export
    # turns the scene 180 deg about Z, the turn below cancels it, so the Armature and root nodes carry no rotation and
    # Unity's Bake Axis Conversion stands the rig up. A Y-up export put -90 deg on the Armature node instead, and with
    # the root bone as the root motion node (Based Upon: Original) the body came out lying face down.
    arm.matrix_world = Matrix.Rotation(math.pi, 4, "Z") @ arm.matrix_world
    bpy.context.view_layer.update()
    for o in bpy.context.view_layer.objects:
        o.select_set(o is arm or o.parent is arm)
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Y",
                             axis_up="Z", add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True,
                             bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
                             bake_anim_simplify_factor=0.0, path_mode="STRIP", embed_textures=False)
    print("EXPORTED", path, [a.name for a in acts])


if __name__ == "__main__":
    main()
