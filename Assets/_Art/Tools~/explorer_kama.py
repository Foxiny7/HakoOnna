"""The sickle strike for the explorers (Hands layer: KamaHook, then KamaRecover), built on the Quaternius UAL1 skeleton (CC0).

The user, 2026-12-03: redo the sickle swing - across, striking with the tip of the blade, and the body must move the way a
body can. The pack's Melee_Hook (an empty-handed hook) led with the side of the blade (45-54 deg off the tip's path while
fast) on a near-straight arm (elbow 170 deg), and the handle turned over from upright to flat halfway.

The swing here, on the relaxed C2 standing stance (explorer_idle.py) with the feet planted, a little wider:
  0.00-0.20 s  wind-up: torso turns right, the fist comes up in front of the right shoulder; fist upright (handle up),
               blade level, the tip pointing along the arc it is about to sweep
  0.20-0.39 s  sweep: torso turns left and the arm comes across; the tip leads the arc all the way and passes the
               front centre at 0.39 s (Weapon_Kama's swish, NetworkPlayer.WeaponSounds KamaChop)
  0.39-0.47 s  hook: the blade turns in and the elbow bends again, pulling the fist toward the left chest
  Rec 0-0.60 s back down to the carry
Takes Kama_Strike (0.467 s) and Kama_Strike_Rec (0.60 s); ExplorerHands chains them with a 0.08 s fade: 0.99 s in all,
as before (the gameplay's 1 s between swings is unchanged).

The right arm is solved every frame: two-bone IK to the wrist, the elbow aimed so the forearm runs along the blade
(tilted up by the ulnar deviation a hammer grip has), the forearm turned about its own axis so the wrist itself never
twists (a wrist cannot), the hand set to hold the sickle as ExplorerHands holds it (knuckles toward the blade, thumb up
the handle). Every frame is measured against the ranges a body has (report: kama_report.json) and the run fails when
one is out of range.

blender -b --factory-startup -P explorer_kama.py -- <UAL1_Standard.glb> <out_dir> [--render] [--fbx <file.fbx>]
  <UAL1_Standard.glb>  Import~/r9_animations/ual1/x/Universal Animation Library[Standard]/Unreal-Godot/UAL1_Standard.glb
  --fbx                Source~/Explorers/Explorer_Kama.fbx, read by ExplorerAnimSetup ("Kama")
Character faces -Y in Blender (glTF import), left = +X, up = +Z."""
import bpy, sys, os, math, json
from mathutils import Vector, Matrix, Quaternion

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import explorer_idle as idle  # noqa: E402
from explorer_idle import Rig, Source, X, Y, Z, D, leg_ik, knee_flex  # noqa: E402

FPS = 30
STRIKE, REC = "Kama_Strike", "Kama_Strike_Rec"
A_FRAMES, B_FRAMES = 14, 18          # 0.467 s, 0.600 s
HIT = 0.39                            # s: the tip at the front centre

# The sickle (item_build_r3.build_kama, item_grips.py): the fist on the handle 11 cm up; the tip 21 cm further up the
# handle and 17.6 cm out along the blade. ExplorerHands' grip: knuckles toward the blade, thumb toward the blade end.
GRIP_R, TIP_UP, TIP_OUT = 0.012, 0.21, 0.176
FIST_ALONG, FIST_PALM = 0.092, 0.017   # ExplorerHands.Fist: the fist from the Hand bone

# Stance: the C2 idle, feet a little wider, the left one a little ahead (a right-handed swing)
STANCE = {"half_width": 0.14, "stagger": 0.10, "knee": 7.0}

# Keys. t: seconds from the start of the swing; stop: the motion rests there (zero speed), else it passes through.
#   phi   where the fist is around the body's axis, deg from straight ahead, + to the right (world frame)
#   rho   how far out from the axis (m); dh: fist height from the right shoulder's (m)
#   tau   torso turn spread over the spine (deg, + right); taup: pelvis turn (deg, + right); shift: pelvis to the right (m)
#   lean  forward lean (deg); clav: right shoulder forward (deg)
#   bl    blade: 0 = the carry (pointing ahead and down), 1 = along the arc (the tip leading)
#   hook  blade turned in toward the body from the arc's direction (deg); pitch: tip up (deg)
#   tilt  handle tilted out from upright (deg)
#   v     (optional) how fast it passes through, times the Catmull-Rom speed
KEYS = [
    (0.000, True, dict(phi=28, rho=0.30, dh=-0.40, tau=0, taup=0, shift=0.0, lean=3, clav=0, bl=0.25, hook=0, pitch=0, tilt=10)),
    (0.220, True, dict(phi=78, rho=0.36, dh=-0.08, tau=26, taup=8, shift=0.02, lean=2, clav=-3, bl=1.0, hook=-4, pitch=4, tilt=-5)),
    (HIT, False, dict(phi=18, rho=0.48, dh=-0.12, tau=-10, taup=-5, shift=-0.02, lean=7, clav=8, bl=1.0, hook=8, pitch=0, tilt=-15, v=1.6)),
    (0.467, True, dict(phi=-40, rho=0.32, dh=-0.16, tau=-24, taup=-9, shift=-0.03, lean=8, clav=8, bl=1.0, hook=22, pitch=-4, tilt=-10)),
    (0.717, False, dict(phi=-2, rho=0.31, dh=-0.30, tau=-8, taup=-3, shift=-0.01, lean=5, clav=3, bl=0.6, hook=12, pitch=-2, tilt=0)),
    (1.067, True, dict(phi=28, rho=0.30, dh=-0.40, tau=0, taup=0, shift=0.0, lean=3, clav=0, bl=0.25, hook=0, pitch=0, tilt=10)),
]
A_END = KEYS[3][0]

# What a body can do (deg); the run fails outside these
LIMITS = dict(elbow=(15.0, 140.0), pron=(-80.0, 80.0), roll=(-85.0, 85.0), flex=(-50.0, 60.0), dev=(-30.0, 20.0),
              arm_up=(0.0, 115.0), torso=(-40.0, 40.0))


# ------------------------------------------------------------------ helpers
def hermite(t, name):
    """Key value at time t: cubic through the keys, zero speed at stops, Catmull-Rom speed where it passes through."""
    ks = KEYS
    i = 0
    while i < len(ks) - 2 and t > ks[i + 1][0]:
        i += 1
    t0, s0, k0 = ks[i]
    t1, s1, k1 = ks[i + 1]
    u = min(1.0, max(0.0, (t - t0) / (t1 - t0)))

    def vel(j):
        tj, stop, _ = ks[j]
        if stop or j == 0 or j == len(ks) - 1:
            return 0.0
        return ks[j][2].get("v", 1.0) * (ks[j + 1][2][name] - ks[j - 1][2][name]) / (ks[j + 1][0] - ks[j - 1][0])
    m0, m1 = vel(i) * (t1 - t0), vel(i + 1) * (t1 - t0)
    p0, p1 = k0[name], k1[name]
    u2, u3 = u * u, u * u * u
    return (2 * u3 - 3 * u2 + 1) * p0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * p1 + (u3 - u2) * m1


def keyed(t):
    return {n: hermite(t, n) for n in KEYS[0][2]}


def frame_q(a, b):
    a = a.normalized()
    b = (b - a * b.dot(a)).normalized()
    return Matrix((a, b, a.cross(b))).transposed().to_quaternion()


def map_q(a0, b0, a1, b1):
    """The rotation taking direction a0 to a1 and b0 (as far as it is across a0) to b1."""
    return frame_q(a1, b1) @ frame_q(a0, b0).inverted()


def twist_about(q, axis):
    """Signed angle (rad) of q's twist about axis (swing-twist)."""
    a = axis.normalized()
    t = math.atan2(Vector((q.x, q.y, q.z)).dot(a), q.w) * 2.0
    return math.atan2(math.sin(t), math.cos(t))


def signed(a, b, axis):
    """Signed angle (deg) from a to b about axis, both taken across the axis."""
    ax = axis.normalized()
    a = (a - ax * a.dot(ax))
    b = (b - ax * b.dot(ax))
    if a.length < 1e-8 or b.length < 1e-8:
        return 0.0
    a.normalize()
    b.normalize()
    return math.degrees(math.atan2(a.cross(b).dot(ax), a.dot(b)))


def slerp_dir(a, b, k):
    a, b = a.normalized(), b.normalized()
    q = a.rotation_difference(b)
    return Quaternion().slerp(q, k) @ a


# ------------------------------------------------------------------ the arm
class Arm:
    def __init__(self, rig, s):
        self.rig, self.s = rig, s
        self.U, self.L, self.H = "upperarm_" + s, "lowerarm_" + s, "hand_" + s
        r = rig.rest
        self.L1 = (r[self.L].translation - r[self.U].translation).length
        self.L2 = (r[self.H].translation - r[self.L].translation).length
        self.u0 = r[self.U].col[1].xyz.normalized()
        self.l0 = r[self.L].col[1].xyz.normalized()
        fwd = -Y
        self.h0 = self.u0.cross(fwd).normalized()     # the elbow bends forward from the rest pose
        # the grip frame in the hand bone's rest: X little-finger side, Z along the fingers, Y = Z x X
        hand = r[self.H].translation
        zr = (r["middle_01_" + s].translation - hand).normalized()
        xr = r["pinky_01_" + s].translation - r["index_01_" + s].translation
        xr = (xr - zr * xr.dot(zr)).normalized()
        yr = zr.cross(xr)
        self.back = 1.0 if yr.dot(Z) > 0 else -1.0      # rest: palms down, so the back of the hand is up
        g_rest = Matrix((xr, yr, zr)).transposed().to_quaternion()
        self.K = rig.rrot[self.H].inverted() @ g_rest
        print("ARM %s L1 %.3f L2 %.3f u0 %s l0 %s back %+d" % (s, self.L1, self.L2, tuple(round(c, 3) for c in self.u0),
                                                         tuple(round(c, 3) for c in self.l0), self.back))

    def grip(self, blade, handle):
        """Grip frame (quaternion) for knuckles toward blade, thumb toward handle (the blade end)."""
        xg = -handle.normalized()
        zg = (blade - xg * blade.dot(xg)).normalized()
        yg = zg.cross(xg)
        return Matrix((xg, yg, zg)).transposed().to_quaternion()

    def palm(self, g):
        return -self.back * (g @ Y)

    def solve(self, basis, fist, blade, handle, dev_up=20.0):
        """Fist at `fist` holding the sickle so; returns measurements."""
        rig = self.rig
        g = self.grip(blade, handle)
        zg = g @ Z
        wrist = fist - zg * FIST_ALONG - self.palm(g) * (FIST_PALM + GRIP_R)
        # the forearm runs along the knuckles tilted toward the thumb (ulnar deviation of a hammer grip)
        thumb = handle.normalized()
        fd = (zg * math.cos(dev_up * D) + thumb * math.sin(dev_up * D)).normalized()
        pose = rig.fk(basis)
        S = pose[self.U].translation.copy()
        dv = wrist - S
        d = min(max(dv.length, abs(self.L1 - self.L2) + 1e-4), (self.L1 + self.L2) * 0.9999)
        ax = dv.normalized()
        a = (self.L1 ** 2 - self.L2 ** 2 + d * d) / (2 * d)
        h = math.sqrt(max(0.0, self.L1 ** 2 - a * a))
        pv = (wrist - fd * self.L2) - S
        pv -= ax * pv.dot(ax)
        if pv.length < 1e-6:
            pv = -Z - ax * (-Z).dot(ax)
        pv.normalize()
        E = S + ax * a + pv * h
        W = S + ax * d
        u, l = (E - S).normalized(), (W - E).normalized()
        hn = u.cross(l)
        hn = hn.normalized() if hn.length > 1e-6 else self.h0.copy()
        qu = map_q(self.u0, self.h0, u, hn)
        ql = map_q(self.l0, self.h0, l, hn)
        mh = g @ self.K.inverted()
        psi = twist_about(mh @ (ql @ rig.rrot[self.H]).inverted(), l)
        ql = Quaternion(l, psi) @ ql
        rig.place(basis, self.U, qu @ rig.rrot[self.U])
        rig.place(basis, self.L, ql @ rig.rrot[self.L])
        rig.place(basis, self.H, mh)
        # measurements
        h_min = self.u0.rotation_difference(u) @ self.h0
        palm = self.palm(g)
        flex = math.degrees(math.atan2(zg.dot((palm - l * palm.dot(l)).normalized()), zg.dot(l)))
        dev = math.degrees(math.atan2(zg.dot((thumb - l * thumb.dot(l)).normalized()), zg.dot(l)))
        return dict(elbow=math.degrees(u.angle(l)), pron=math.degrees(psi), roll=signed(h_min, hn, u), flex=flex, dev=dev,
                    arm_up=math.degrees(u.angle(-Z)), reach_short=(wrist - W).length, wrist=W, elbow_at=E)


# ------------------------------------------------------------------ one frame
SPINE = ("spine_01", "spine_02", "spine_03")
SHARES = (0.25, 0.35, 0.40)


def body_frame(rig, base, k, arm_r, arm_l, axis_xy, shoulder_z):
    b = {n: m.copy() for n, m in base.items()}
    pose = rig.fk(b)
    ank = {s: pose["foot_" + s].translation.copy() for s in "lr"}
    P = pose["pelvis"]
    rig.place(b, "pelvis", Quaternion(Z, -k["taup"] * D) @ P.to_quaternion(), P.translation + Vector((-k["shift"], 0.0, 0.0)))
    for s in "lr":
        leg_ik(rig, b, s, ank[s], STANCE_TOE[s])
    # spine: lean, then turn (about the world's up)
    for n, sh in zip(SPINE, SHARES):
        rig.turn(b, n, Quaternion(Z, -sh * k["tau"] * D) @ Quaternion(Quaternion(Z, -k["taup"] * D) @ X, sh * k["lean"] * D))
    # head and neck keep the eyes ahead (most of the turn undone)
    turn = k["tau"] + k["taup"]
    rig.turn(b, "neck_01", Quaternion(Z, 0.35 * 0.85 * turn * D))
    rig.turn(b, "Head", Quaternion(Z, 0.65 * 0.85 * turn * D))
    # right shoulder forward on the strike
    rig.turn(b, "clavicle_r", Quaternion(Z, k["clav"] * D))
    # the fist on its arc around the body's axis
    phi = k["phi"] * D
    radial = Vector((-math.sin(phi), -math.cos(phi), 0.0))          # right = -X, ahead = -Y
    fist = Vector((axis_xy.x, axis_xy.y, shoulder_z + k["dh"])) + radial * k["rho"]
    tangent = Vector((math.cos(phi), -math.sin(phi), 0.0))          # the way the arc goes right to left
    tb = (tangent * math.cos(k["hook"] * D) - radial * math.sin(k["hook"] * D)).normalized()
    tb = (tb * math.cos(k["pitch"] * D) + Z * math.sin(k["pitch"] * D)).normalized()
    up_t = (Z * math.cos(k["tilt"] * D) + radial * math.sin(k["tilt"] * D)).normalized()
    carry_b = Vector((0.0, -math.cos(35 * D), -math.sin(35 * D)))
    carry_h = Vector((0.0, -math.sin(35 * D), math.cos(35 * D)))
    blade = slerp_dir(carry_b, tb, k["bl"])
    handle = slerp_dir(carry_h, up_t, k["bl"])
    handle = (handle - blade * handle.dot(blade)).normalized()
    m = arm_r.solve(b, fist, blade, handle, dev_up=20.0)
    # left hand: in front of the belly as if holding the flashlight (the game puts it on the lamp)
    pose = rig.fk(b)
    pel = pose["pelvis"].translation
    lfist = Vector((pel.x + 0.12, pel.y - 0.30, pel.z + 0.10))
    arm_l.solve(b, lfist, Vector((-0.25, -1.0, 0.1)).normalized(), Vector((0.0, -0.2, 1.0)).normalized(), dev_up=10.0)
    # fingers: fist on the right, a looser one on the left
    for s, k_f, k_t in (("r", 1.0, 1.0), ("l", 0.85, 0.8)):
        for fn in ("index", "middle", "ring", "pinky"):
            for j in (1, 2, 3):
                n = "%s_0%d_%s" % (fn, j, s)
                b[n] = idle.slerp_id(SRC.idle_mean[n], k_f).to_matrix().to_4x4()
        for j in (1, 2, 3):
            n = "thumb_0%d_%s" % (j, s)
            b[n] = idle.slerp_id(SRC.idle_mean[n], k_t).to_matrix().to_4x4()
    # where the tip is (from the hand as placed)
    pose = rig.fk(b)
    g = arm_r.grip(blade, handle)
    hand = pose["hand_r"].translation
    fist_now = hand + (g @ Z) * FIST_ALONG + arm_r.palm(g) * (FIST_PALM + GRIP_R)
    tip = fist_now + handle * TIP_UP + blade * TIP_OUT
    m.update(fist=fist_now, tip=tip, blade=blade, handle=handle, torso=k["tau"] + k["taup"])
    return b, m


STANCE_TOE = {}
SRC = None


# ------------------------------------------------------------------ main
def main():
    global SRC
    argv = sys.argv[sys.argv.index("--") + 1:]
    glb, out = argv[0], argv[1]
    opts = argv[2:]
    fbx = opts[opts.index("--fbx") + 1] if "--fbx" in opts else None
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
    SRC = Source(rig, scene)
    tp = rig.fk(SRC.tpose)
    SRC.tpose_ankle_y = (tp["foot_l"].translation.y + tp["foot_r"].translation.y) * 0.5
    SRC.tpose_ankle_z = (tp["foot_l"].translation.z + tp["foot_r"].translation.z) * 0.5

    p = idle.params(idle.CHOSEN, STANCE)
    idle.solve_height(rig, SRC, p)
    p["_chest0"] = Quaternion()
    base = idle.build(rig, SRC, p, 0.0, still=True)
    STANCE_TOE.update(l=p["toe_l"], r=p["toe_r"])
    pose0 = rig.fk(base)
    axis_xy = pose0["spine_01"].translation.copy()
    shoulder_z = pose0["upperarm_r"].translation.z
    print("BASE shoulder %.3f m, axis (%.3f, %.3f), head %.3f m" % (shoulder_z, axis_xy.x, axis_xy.y, pose0["Head"].translation.z))
    arm_r, arm_l = Arm(rig, "r"), Arm(rig, "l")

    takes = [(STRIKE, 0.0, A_FRAMES), (REC, A_END, B_FRAMES)]
    rows, bad, made = [], [], []
    prev_tip = None
    for name, t0, frames in takes:
        act = bpy.data.actions.new(name)
        ad.action = act
        prev = {}
        for i in range(frames + 1):
            t = t0 + i / FPS
            b, m = body_frame(rig, base, keyed(t), arm_r, arm_l, axis_xy, shoulder_z)
            for pb in arm.pose.bones:
                loc, q, sc = b[pb.name].decompose()
                if pb.name in prev and q.dot(prev[pb.name]) < 0:
                    q = -q
                prev[pb.name] = q
                pb.location, pb.rotation_quaternion, pb.scale = loc, q, sc
                pb.keyframe_insert("location", frame=i, group=pb.name)
                pb.keyframe_insert("rotation_quaternion", frame=i, group=pb.name)
                pb.keyframe_insert("scale", frame=i, group=pb.name)
            row = dict(take=name, frame=i, t=round(t, 3))
            for key in ("elbow", "pron", "roll", "flex", "dev", "arm_up", "torso"):
                row[key] = round(m[key], 1)
            row["reach_short_cm"] = round(m["reach_short"] * 100, 1)
            row["fist"] = [round(c, 3) for c in m["fist"]]
            row["tip"] = [round(c, 3) for c in m["tip"]]
            if prev_tip is not None and not (name == REC and i == 0):
                v = (m["tip"] - prev_tip) * FPS
                row["tip_speed"] = round(v.length, 2)
                row["blade_vs_path"] = round(math.degrees(v.angle(m["blade"])), 1) if v.length > 0.05 else None
            prev_tip = m["tip"].copy()
            for key, (lo, hi) in LIMITS.items():
                if not lo <= m[key] <= hi:
                    bad.append("%s f%d %s %.1f outside %s" % (name, i, key, m[key], (lo, hi)))
            if m["reach_short"] > 0.005:
                bad.append("%s f%d wrist %.1f cm short" % (name, i, m["reach_short"] * 100))
            rows.append(row)
        for fc in getattr(act, "fcurves", []):
            for kp in fc.keyframe_points:
                kp.interpolation = "LINEAR"
        act.use_fake_user = True
        made.append(act)
        print("BUILT", name, frames, "frames")
    for r in rows:
        print("ROW %-16s f%2d t%.3f elbow %5.1f pron %6.1f roll %6.1f flex %6.1f dev %6.1f armup %5.1f torso %5.1f tip %s speed %s lead %s" % (
            r["take"], r["frame"], r["t"], r["elbow"], r["pron"], r["roll"], r["flex"], r["dev"], r["arm_up"], r["torso"],
            r["tip"], r.get("tip_speed"), r.get("blade_vs_path")))
    sweep = [r["blade_vs_path"] for r in rows if r["take"] == STRIKE and 0.24 <= r["t"] <= 0.44 and r.get("blade_vs_path") is not None]
    hit = min(rows, key=lambda r: abs(r["t"] - HIT) if r["take"] == STRIKE else 9)
    summary = dict(sweep_lead_max=max(sweep) if sweep else None, sweep_lead_mean=sum(sweep) / len(sweep) if sweep else None,
                   hit_frame=hit, out_of_range=bad, strike_seconds=A_FRAMES / FPS, rec_seconds=B_FRAMES / FPS)
    with open(os.path.join(out, "kama_report.json"), "w") as f:
        json.dump(dict(summary=summary, rows=rows), f, indent=1)
    print("SWEEP blade-vs-path max %s mean %s" % (summary["sweep_lead_max"], summary["sweep_lead_mean"]))
    print("OUT_OF_RANGE", len(bad))
    for x in bad:
        print("  ", x)

    if "--render" in opts:
        render(scene, arm, rig, base, arm_r, arm_l, axis_xy, shoulder_z, out)
    if fbx:
        if bad:
            raise SystemExit("not exported: out of range")
        idle.export(scene, arm, made, fbx)


def sickle_mesh():
    """A plain stand-in for the renders: the handle along +Y from the fist, the blade along +X at the top."""
    me = bpy.data.meshes.new("kama_proxy")
    v, f = [], []

    def box(x0, x1, y0, y1, z0, z1):
        n = len(v)
        for x in (x0, x1):
            for y in (y0, y1):
                for z in (z0, z1):
                    v.append((x, y, z))
        f.extend([(n, n + 1, n + 3, n + 2), (n + 4, n + 6, n + 7, n + 5), (n, n + 4, n + 5, n + 1),
                  (n + 2, n + 3, n + 7, n + 6), (n, n + 2, n + 6, n + 4), (n + 1, n + 5, n + 7, n + 3)])
    box(-0.012, 0.012, -0.11, TIP_UP + 0.02, -0.012, 0.012)
    box(0.0, TIP_OUT, TIP_UP - 0.012, TIP_UP + 0.018, -0.003, 0.003)
    box(TIP_OUT - 0.03, TIP_OUT + 0.005, TIP_UP - 0.03, TIP_UP + 0.0, -0.004, 0.004)   # the tip, marked
    me.from_pydata(v, [], f)
    ob = bpy.data.objects.new("kama_proxy", me)
    bpy.context.scene.collection.objects.link(ob)
    mat = bpy.data.materials.new("kama_red")
    mat.diffuse_color = (0.8, 0.1, 0.08, 1)
    ob.data.materials.append(mat)
    return ob


def render(scene, arm, rig, base, arm_r, arm_l, axis_xy, shoulder_z, out):
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0))
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light, sh.color_type = "STUDIO", "MATERIAL"
    sh.show_shadows, sh.show_cavity = True, True
    scene.render.resolution_x, scene.render.resolution_y = 420, 520
    for m in bpy.data.materials:
        if m.name != "kama_red":
            m.diffuse_color = (0.72, 0.70, 0.66, 1)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = 50
    scene.collection.objects.link(cam)
    scene.camera = cam
    proxy = sickle_mesh()
    views = {"front": ((1.4, -3.2, 1.55), (0, 0, 1.15)), "top": ((0.0, -0.35, 4.2), (0, -0.35, 1.2)),
             "right": ((-3.3, -0.6, 1.5), (0, -0.2, 1.15))}
    shots = [("a", t) for t in (0.0, 0.10, KEYS[1][0], 0.30, HIT, A_END)] + [("b", A_END + t) for t in (0.25, 0.60)]
    for tag, t in shots:
        b, m = body_frame(rig, base, keyed(t), arm_r, arm_l, axis_xy, shoulder_z)
        ad = arm.animation_data
        ad.action = None
        for pb in arm.pose.bones:
            loc, q, sc = b[pb.name].decompose()
            pb.location, pb.rotation_quaternion, pb.scale = loc, q, sc
        bl, hd = m["blade"], m["handle"]
        M = Matrix((bl, hd, bl.cross(hd))).transposed().to_4x4()
        M.translation = m["fist"]
        proxy.matrix_world = arm.matrix_world @ M
        bpy.context.view_layer.update()
        for vname, (loc, tgt) in views.items():
            cam.location = loc
            cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
            if vname == "top":
                cam.rotation_euler = (0.0, 0.0, 0.0)
            scene.render.filepath = os.path.join(out, "kama_%s_%03d_%s.png" % (tag, int(round(t * 1000)), vname))
            bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(proxy)


if __name__ == "__main__":
    main()
