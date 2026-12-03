"""郁子 out of the containers (the hunt, 2026-12-02): every clip of the hunt form, made with the same pose solver as the
hiding poses and the lunges (ghost_pose_lib.py).

blender -b --factory-startup --python-exit-code 1 --python ghost_hunt.py -- <render_dir> [all | Clip,Clip]
        [--fbx <HakoOnna_Hunt.fbx>] [--blend <HakoOnna_Hunt.blend>] [--no-renders]

Her frame: the origin on the floor between her feet, she faces -Y, her left is +X, Z up, metres (she is 1.2 m tall).
Unity gets (X, Y, Z) as (-X, Z, -Y): she looks along +Z there.

The game shows her SCALE times this size (HakoOnnaHunter.Stature; the user, 2026-12-02: far too small to frighten).
Only the hold and the execution know it: the explorer she holds keeps their own size, so in her frame their head is
1 / SCALE as big and their eyes, EYES metres over the floor in the game, are at EYES / SCALE here. Change SCALE or EYES
and HakoOnnaHunter.Stature / VictimEyeHeight in Unity together, and make the clips again.

Clips (24 fps), all in place (the game moves her):
  Hunt_Stand      loop  the upright gait standing still: hunched, head on one side, arms hanging
  Hunt_Run        loop  the upright gait: a bounding run, both hands reaching ahead
  Hunt_Crouch     loop  the all-fours gait standing still: low on hands and feet, the head scanning
  Hunt_Crawl      loop  the all-fours gait: a diagonal scuttle
  Hunt_Grab       0.5 s both hands shoot out (a grab; on a miss it is all there is)
  Hunt_Hold       25 keys = how far the hold has got (0..1): both hands on the head of the explorer kneeling in
                  front of her, her face coming down on theirs, the mouth opening
  Hunt_Execute    1.25 s from the end of the hold: the neck is wrung at 0.4 s, the head let go, back to Hunt_Stand
  Hunt_Knockback  1.5 s a talisman: thrown back, cowering behind her hands, up again
  Hunt_Death      1.8 s beaten down: struck, onto her knees, then down on her left side, curled up like a child asleep
                  (the last frame is held while she fades)

The explorer in the hold kneels facing her with the centre of their head at HEAD (see there); the game poses them
(ExplorerExecution in Unity) and the two must agree.

Each frame is a pose spec solved on its own (body), then hair, sleeves and hem are hung from it by gravity with the
floor under them (ghost_soft.settle) and smoothed over time, so they neither pop nor sink into the floor.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Quaternion, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ghost_face as FACE
import ghost_motion as MOTION
import ghost_pose_lib as L
import ghost_soft as SOFT
from ghost_pose_specs import CLAW, SPREAD, N

FPS = 24
FLOOR = (Vector((-50, -50, 0)), Vector((50, 50, 50)))   # ghost_soft's "container": only its floor matters here
ANKLE = 0.063                                           # height of the ankle joint with the sole flat on the floor
FOOT0 = N(0, -0.848, -0.53)                             # the foot bone, ankle to toes, with the sole flat
SCALE = 1.4                                             # how much bigger the game shows her
EYES = 1.06                                             # the kneeling explorer's eyes over the floor in the game: all five can kneel to it
THEIR_FACE = Vector((0, -0.315, EYES / SCALE))          # the held explorer: their face, tipped up at her ...
HEAD = THEIR_FACE - Vector((0, 0.065, 0.025)) / SCALE   # ... and the centre of their head
HEAD_RADIUS = 0.095 / SCALE
MOUTH_FAR = THEIR_FACE + Vector((0, 0.185, 0.165))      # her mouth as the hold begins (0.25 m from their face) ...
MOUTH_NEAR = THEIR_FACE + N(0, 0.45, 0.9) * 0.12        # ... and as it ends: it fills what they see

RELAX = {"curl": (14, 32, 26), "spread": 6, "thumb": (6, 14, 14)}
CLAWS = {"curl": (20, 60, 50), "spread": 16, "thumb": (-5, 20, 20)}
CLAMP = {"curl": (22, 42, 34), "spread": 12, "thumb": (12, 18, 18)}
LIMP = {"curl": (20, 40, 30), "spread": 4, "thumb": (10, 15, 15)}


def smooth(x):
    x = max(0.0, min(1.0, x))
    return x * x * (3 - 2 * x)


def lerp(a, b, w):
    if isinstance(a, (int, float)):
        return a + (b - a) * w
    return Vector(a) + (Vector(b) - Vector(a)) * w


def turn(yaw=0.0, pitch=0.0, roll=0.0):
    """yaw: her front toward her left; pitch: tipped forward; roll: leaning to her left (degrees)."""
    return (Quaternion((0, 0, 1), math.radians(yaw)) @ Quaternion((1, 0, 0), math.radians(pitch)) @
            Quaternion((0, 1, 0), math.radians(roll)))


def fr(pitch=0.0, yaw=0.0, roll=0.0):
    q = turn(yaw, pitch, roll)
    return {"up": q @ Vector((0, 0, 1)), "front": q @ Vector((0, -1, 0))}


def foot(yaw=0.0, pitch=0.0):
    """pitch: toes down, heel up."""
    q = turn(yaw, pitch)
    return {"dir": q @ FOOT0, "sole": q @ Vector((0, 0, -1))}


def from_shoulder(side, off, hint):
    b = side + "_UpperArm"
    return lambda G, P: {"to": P[b] + Vector(off), "hint": Vector(hint).normalized()}


# ---------------------------------------------------------------------------- solving


def solve_body(rig, spec):
    s = dict(spec)
    s.update(FACE.expression(s.get("_mouth", 0.0)))
    return L.solve(rig, s, {"soft": False})


def eyes_of(P):
    return (P["Left_Eye"] + P["Right_Eye"]) * 0.5


def mouth_of(P):
    return P["LipUpper"] - Vector((0, 0, 0.012))


def resolve(rig, spec):
    """A spec with nothing left to work out: limbs given from the shoulders or by where a knee goes become plain
    targets, `_mouth_at` (where her mouth must be) shifts the hips until it is there, `_ground` lifts the whole pose
    until the lowest point of her body lies on the floor. Two resolved specs can be mixed (mix)."""
    spec = dict(spec)
    spec["root"] = dict(spec["root"])
    target, ground = spec.pop("_mouth_at", None), spec.pop("_ground", False)

    def once():
        s = {k: v for k, v in spec.items() if not callable(v)}
        G, P = solve_body(rig, s)
        for k, v in spec.items():
            if callable(v):
                s[k] = v(G, P)
        for cname, chain in L.CHAINS.items():
            c = s.get(cname)
            if c is not None and "knee" in c:
                c = dict(c)
                c["hint"] = (Vector(c.pop("knee")) - P[chain[0]]).normalized()
                s[cname] = c
        return s

    s = once()
    if target is not None:
        for _ in range(5):
            G, P = solve_body(rig, s)
            err = Vector(target) - mouth_of(P)
            if err.length < 0.001:
                break
            spec["root"]["pos"] = Vector(spec["root"]["pos"]) + err
            s = once()
    if ground:
        G, P = solve_body(rig, s)
        L.apply(rig, G, P)
        dz = -lowest(rig)
        s["root"] = dict(s["root"], pos=Vector(s["root"]["pos"]) + Vector((0, 0, dz)))
        for cname in L.CHAINS:
            s[cname] = dict(s[cname], to=Vector(s[cname]["to"]) + Vector((0, 0, dz)))
    return s


_body_verts = None


def lowest(rig):
    """Lowest point of her body as posed (skin on body bones only: hair and cloth find the floor by themselves)."""
    global _body_verts
    me = rig.mesh
    if _body_verts is None:
        names = {g.index: g.name for g in me.vertex_groups}
        soft = ("Hair_", "Sleeve", "Hem_")
        _body_verts = []
        for v in me.data.vertices:
            if len(v.groups):
                g = max(v.groups, key=lambda g: g.weight)
                if not names[g.group].startswith(soft):
                    _body_verts.append(v.index)
    ev = me.evaluated_get(bpy.context.evaluated_depsgraph_get())
    m = ev.matrix_world
    return min((m @ ev.data.vertices[i].co).z for i in _body_verts)


def mix(a, b, w):
    if isinstance(a, dict):
        if set(a) != set(b):
            raise ValueError("specs differ: %s" % sorted(set(a) ^ set(b)))
        return {k: mix(a[k], b[k], w) for k in a}
    if isinstance(a, (bool, str)) or a is None:
        return a if w < 0.5 else b
    if isinstance(a, (int, float)):
        return a + (b - a) * w
    if isinstance(a, Vector) or all(isinstance(x, (int, float)) for x in a):
        return Vector(a) + (Vector(b) - Vector(a)) * w
    return tuple(mix(x, y, w) for x, y in zip(a, b))


def keyed(keys):
    """frame -> spec from [(frame, resolved spec)], easing in and out of every key."""
    def at(f):
        for (f0, a), (f1, b) in zip(keys, keys[1:]):
            if f <= f1:
                return mix(a, b, smooth((f - f0) / (f1 - f0)))
        return keys[-1][1]
    return at


# ---------------------------------------------------------------------------- poses


def stand(t=0.0):
    s1, s2 = math.sin(2 * math.pi * t), math.sin(4 * math.pi * t + 0.6)
    return {
        "root": dict(pos=(0.008 * s1, 0.035, 0.650 + 0.003 * s2), **fr(6, 0, 1.0 * s1)),
        "Spine": fr(12 + 1.0 * s2, 0, 1.5 * s1), "Chest": fr(20 + 1.5 * s2, 0, 2.0 * s1),
        "UpperChest": fr(28 + 2.0 * s2, 3, 2.0 * s1), "Neck": fr(22, 5, 8),
        "Head": {"face": N(0.06, -1, -0.10), "crown": N(0.34 + 0.05 * s1, -0.05, 1)},
        "leg_L": {"to": (0.070, 0.005, ANKLE), "hint": N(-0.15, -1, 0)},
        "leg_R": {"to": (-0.062, 0.045, ANKLE), "hint": N(0.2, -1, 0)},
        "Left_Foot": foot(-14), "Right_Foot": foot(10),
        "arm_L": from_shoulder("Left", (0.03, -0.045 + 0.006 * s1, -0.275), (0.3, 1, 0)),
        "arm_R": from_shoulder("Right", (-0.03, -0.045 - 0.006 * s1, -0.275), (-0.3, 1, 0)),
        "Left_Hand": {"dir": N(0.05, -0.25, -1), "palm": N(-0.6, 0.8, 0)},
        "Right_Hand": {"dir": N(-0.05, -0.25, -1), "palm": N(0.6, 0.8, 0)},
        "hand_L": RELAX, "hand_R": RELAX, "_mouth": 0.12,
    }


def step(ph):
    """An ankle in the run: (forward of the hips, height, toes down) at this phase of its cycle."""
    ph %= 1.0
    st = 0.30
    if ph < st:
        u = ph / st
        return -0.26 + 0.56 * u, ANKLE + 0.03 * u, -8 + 30 * u
    s = (ph - st) / (1 - st)
    return 0.30 - 0.56 * smooth(s), ANKLE + 0.03 * (1 - s) + 0.22 * math.sin(math.pi * s), 22 - 30 * s + 40 * math.sin(math.pi * s) * (1 - s)


def run(t):
    s1 = math.sin(2 * math.pi * t)
    yl, zl, pl = step(t)
    yr, zr, pr = step(t + 0.5)
    bob = 0.585 - 0.020 * math.cos(4 * math.pi * (t - 0.14))
    return {
        "root": dict(pos=(0.012 * s1, 0.02, bob), **fr(18, 6 * s1)),
        "Spine": fr(26, 3 * s1), "Chest": fr(34, 0), "UpperChest": fr(40, -6 * s1), "Neck": fr(8, 0, 6),
        "Head": {"face": N(0, -1, -0.02), "crown": N(0.22, 0, 1)},
        "leg_L": {"to": (0.065, yl, zl), "hint": N(0.05, -1, 0.1)},
        "leg_R": {"to": (-0.060, yr, zr), "hint": N(-0.05, -1, 0.1)},
        "Left_Foot": foot(-6, pl), "Right_Foot": foot(6, pr),
        "arm_L": from_shoulder("Left", (0.05, -0.25 - 0.03 * s1, 0.03 + 0.035 * s1), (0.6, 0.3, -1)),
        "arm_R": from_shoulder("Right", (-0.05, -0.25 + 0.03 * s1, 0.03 - 0.035 * s1), (-0.6, 0.3, -1)),
        "Left_Hand": {"dir": N(-0.1, -1, 0.25), "palm": N(0, -0.5, -0.85)},
        "Right_Hand": {"dir": N(0.1, -1, 0.25), "palm": N(0, -0.5, -0.85)},
        "hand_L": CLAWS, "hand_R": CLAWS, "_mouth": 0.4,
    }


def reach(ph, amp, lift):
    """A hand or foot in the scuttle: (forward, height) offsets at this phase."""
    ph %= 1.0
    if ph < 0.5:
        return amp - 4 * amp * ph, 0.0
    s = (ph - 0.5) / 0.5
    return -amp + 2 * amp * smooth(s), lift * math.sin(math.pi * s)


def crawl(t, go=1.0, look=0.0, breath=0.0):
    s1 = math.sin(2 * math.pi * t) * go
    ha, hb = reach(t, 0.085 * go, 0.07 * go), reach(t + 0.5, 0.085 * go, 0.07 * go)   # left hand, right hand
    fa, fb = reach(t + 0.5, 0.09 * go, 0.06 * go), reach(t, 0.09 * go, 0.06 * go)     # left foot, right foot
    return {
        "root": dict(pos=(0.012 * s1, 0.17, 0.32 + 0.006 * breath), **fr(100, 5 * s1, 4 * s1)),
        "Spine": fr(108, 2 * s1), "Chest": fr(114 - 1.5 * breath, 0), "UpperChest": fr(118 - 1.5 * breath, -4 * s1),
        "Neck": fr(42, 12 * look, 6),
        "Head": {"face": N(0.35 * look, -1, 0.06), "crown": N(0.2, 0, 1)},
        "leg_L": {"to": (0.12, 0.44 - fa[0], 0.106 + fa[1]), "hint": N(0.25, -1, -0.25)},
        "leg_R": {"to": (-0.12, 0.44 - fb[0], 0.106 + fb[1]), "hint": N(-0.25, -1, -0.25)},
        "Left_Foot": foot(15, 35), "Right_Foot": foot(-15, 35),
        "arm_L": {"to": (0.20, -0.21 - ha[0], 0.035 + ha[1]), "hint": N(1, 0.3, 0.5)},
        "arm_R": {"to": (-0.20, -0.21 - hb[0], 0.035 + hb[1]), "hint": N(-1, 0.3, 0.5)},
        "Left_Hand": {"dir": N(0.3, -1, 0), "palm": (0, 0, -1)},
        "Right_Hand": {"dir": N(-0.3, -1, 0), "palm": (0, 0, -1)},
        "hand_L": SPREAD, "hand_R": SPREAD, "_mouth": 0.25,
    }


def lunge():
    """Both hands out for a head: the grab."""
    return {
        "root": dict(pos=(0, -0.06, 0.62), **fr(22)),
        "Spine": fr(30), "Chest": fr(38), "UpperChest": fr(44), "Neck": fr(4, 0, 5),
        "Head": {"face": N(0, -1, 0.0), "crown": N(0.15, 0, 1)},
        "leg_L": {"to": (0.07, -0.16, ANKLE), "hint": N(0, -1, 0)},
        "leg_R": {"to": (-0.065, 0.10, ANKLE + 0.03), "hint": N(0, -1, 0)},
        "Left_Foot": foot(-6), "Right_Foot": foot(6, 25),
        "arm_L": from_shoulder("Left", (0.0, -0.28, 0.06), (0.8, 0.2, -0.6)),
        "arm_R": from_shoulder("Right", (0.0, -0.28, 0.06), (-0.8, 0.2, -0.6)),
        "Left_Hand": {"dir": N(-0.15, -1, 0.1), "palm": N(-0.9, -0.3, -0.2)},
        "Right_Hand": {"dir": N(0.15, -1, 0.1), "palm": N(0.9, -0.3, -0.2)},
        "hand_L": CLAW, "hand_R": CLAW, "_mouth": 0.7,
    }


def grip(theta=0.0, drop=0.0, fingers=CLAMP):
    """Both hands on the sides of the explorer's head, turned theta degrees about the vertical through it."""
    q = Quaternion((0, 0, 1), math.radians(theta))
    c = HEAD - Vector((0, 0, drop))
    out = {}
    for side, s in (("Left", 1), ("Right", -1)):
        out["arm_" + side[0]] = {"to": c + q @ Vector((s * (HEAD_RADIUS + 0.013), 0.05, 0.01)), "hint": N(s, 0.25, 0.2)}
        out[side + "_Hand"] = {"dir": q @ N(-s * 0.22, -1, 0.05), "palm": q @ Vector((-s, 0, 0))}
        out["hand_" + side[0]] = fingers
    return out


def hold(k, theta=0.0, drop=0.0, back=Vector(), mouth=None):
    e = smooth(k)
    at = lerp(MOUTH_FAR, MOUTH_NEAR, e) + back
    spec = {
        "root": dict(pos=lerp((0, 0.03, 0.655), (0, -0.08, 0.56), e), **fr(lerp(8, 14, e), 0.1 * theta)),
        "Spine": fr(lerp(12, 20, e), 0.15 * theta), "Chest": fr(lerp(16, 28, e), 0.25 * theta),
        "UpperChest": fr(lerp(20, 34, e), 0.4 * theta), "Neck": fr(lerp(28, 45, e), 0.3 * theta),
        "Head": {"face": (THEIR_FACE - Vector((0, 0, drop)) - at).normalized(), "crown": N(0.35 * (1 - e), 0.3, 1)},
        "leg_L": {"to": (0.085, 0.0, ANKLE), "hint": N(0.25, -1, 0)},
        "leg_R": {"to": (-0.08, 0.085, ANKLE), "hint": N(-0.25, -1, 0)},
        "Left_Foot": foot(-8), "Right_Foot": foot(6),
        "_mouth": 0.1 + 1.1 * smooth((k - 0.3) / 0.7) if mouth is None else mouth, "_mouth_at": at,
    }
    spec.update(grip(theta, drop))
    return spec


def wring(f):
    """The execution, frame by frame until she lets go: a breath back (0-4), the head wrung round (4-9), the body
    going slack in her hands (9-16)."""
    wind, snap, sag = smooth(f / 4.0), smooth((f - 4) / 5.0), smooth((f - 9) / 7.0)
    back = Vector((0, 0.03, 0.025)) * wind * (1 - 0.5 * snap) + Vector((0, 0.05, 0.04)) * sag
    return hold(1.0, 85 * snap, 0.13 / SCALE * sag, back, 1.2 - 0.5 * sag)


def thrown():
    return {
        "root": dict(pos=(0, 0.08, 0.63), **fr(-14)),
        "Spine": fr(-22), "Chest": fr(-30), "UpperChest": fr(-36), "Neck": fr(-50),
        "Head": {"face": N(0, -0.5, 0.87), "crown": N(0, 0.87, 0.5)},
        "leg_L": {"to": (0.09, -0.08, ANKLE), "hint": N(0.2, -1, 0)},
        "leg_R": {"to": (-0.08, 0.16, ANKLE + 0.04), "hint": N(-0.2, -1, 0)},
        "Left_Foot": foot(-10), "Right_Foot": foot(10, 30),
        "arm_L": from_shoulder("Left", (0.22, 0.02, 0.14), (0, 1, -0.3)),
        "arm_R": from_shoulder("Right", (-0.22, 0.02, 0.14), (0, 1, -0.3)),
        "Left_Hand": {"dir": N(0.6, 0, 0.8), "palm": N(0, -1, 0)},
        "Right_Hand": {"dir": N(-0.6, 0, 0.8), "palm": N(0, -1, 0)},
        "hand_L": SPREAD, "hand_R": SPREAD, "_mouth": 1.0,
    }


def cower(shake=0.0):
    face = N(0.05 * shake, -0.6, -0.8)

    def over_face(side, s):
        return lambda G, P: {"to": P["Head"] + face * 0.10 + Vector((s * 0.06, 0, -0.03)), "hint": N(s, 0.2, -0.6)}
    return {
        "root": dict(pos=(0.01 * shake, 0.10, 0.42), **fr(30)),
        "Spine": fr(45), "Chest": fr(60), "UpperChest": fr(70), "Neck": fr(60),
        "Head": {"face": face, "crown": N(0.1 * shake, -0.8, 0.6)},
        "leg_L": {"to": (0.09, -0.02, ANKLE), "hint": N(0.5, -1, 0.2)},
        "leg_R": {"to": (-0.09, 0.08, ANKLE), "hint": N(-0.5, -1, 0.2)},
        "Left_Foot": foot(-12), "Right_Foot": foot(12),
        "arm_L": over_face("Left", 1), "arm_R": over_face("Right", -1),
        "Left_Hand": {"dir": N(-0.25, -0.5, 0.8), "palm": N(-0.2, 0.75, 0.6)},
        "Right_Hand": {"dir": N(0.25, -0.5, 0.8), "palm": N(0.2, 0.75, 0.6)},
        "hand_L": CLAW, "hand_R": CLAW, "_mouth": 0.5,
    }


def struck():
    s = thrown()
    s["root"] = dict(pos=(0, 0.06, 0.64), **fr(-8))
    s["arm_L"] = from_shoulder("Left", (0.12, 0.04, -0.20), (0, 1, 0))
    s["arm_R"] = from_shoulder("Right", (-0.12, 0.04, -0.20), (0, 1, 0))
    s["hand_L"], s["hand_R"] = LIMP, LIMP
    return s


def kneel(slump=0.0):
    return {
        "root": dict(pos=(0, 0.10, 0.24), **fr(25 + 10 * slump)),
        "Spine": fr(40 + 12 * slump), "Chest": fr(55 + 12 * slump), "UpperChest": fr(65 + 12 * slump), "Neck": fr(70),
        "Head": {"face": N(0, -0.3, -0.95), "crown": N(0.2 * slump, -0.95, 0.3)},
        "leg_L": {"to": (0.075, 0.18, 0.05), "knee": (0.08, -0.12, 0.045)},
        "leg_R": {"to": (-0.075, 0.18, 0.05), "knee": (-0.08, -0.12, 0.045)},
        "Left_Foot": {"dir": N(0, 1, -0.05), "sole": Vector((0, 0, 1))},
        "Right_Foot": {"dir": N(0, 1, -0.05), "sole": Vector((0, 0, 1))},
        "arm_L": from_shoulder("Left", (0.04, -0.03, -0.28), (0.3, 1, 0)),
        "arm_R": from_shoulder("Right", (-0.04, -0.03, -0.28), (-0.3, 1, 0)),
        "Left_Hand": {"dir": N(0.05, -0.25, -1), "palm": N(-0.6, 0.8, 0)},
        "Right_Hand": {"dir": N(-0.05, -0.25, -1), "palm": N(0.6, 0.8, 0)},
        "hand_L": LIMP, "hand_R": LIMP, "_mouth": 0.3,
    }


def asleep():
    """On her left side, knees drawn up, hands by her face."""
    return {
        "root": {"pos": (0.0, 0.06, 0.095), "up": N(0, -1, 0.04), "front": N(-1, 0, 0)},
        "Spine": {"up": N(-0.20, -1, 0.05), "front": N(-1, 0.20, 0)},
        "Chest": {"up": N(-0.42, -1, 0.03), "front": N(-1, 0.42, 0)},
        "UpperChest": {"up": N(-0.62, -1, 0), "front": N(-1, 0.62, 0)},
        "Neck": {"up": N(-0.75, -0.8, -0.08), "front": N(-0.8, 0.75, 0)},
        "Head": {"face": N(-0.9, 0.35, -0.2), "crown": N(-0.5, -0.85, -0.1)},
        "leg_L": {"to": (-0.12, 0.40, 0.04), "knee": (-0.27, 0.14, 0.045)},
        "leg_R": {"to": (-0.10, 0.36, 0.11), "knee": (-0.25, 0.10, 0.14)},
        "Left_Foot": {"dir": N(-0.55, 0.83, -0.05), "sole": N(0.83, 0.55, 0)},
        "Right_Foot": {"dir": N(-0.55, 0.83, -0.10), "sole": N(0.83, 0.55, 0)},
        "arm_L": from_shoulder("Left", (-0.20, -0.10, 0.02), (0, 1, -0.2)),
        "arm_R": from_shoulder("Right", (-0.22, -0.06, -0.10), (0, 1, 0.4)),
        "Left_Hand": {"dir": N(-0.3, -1, 0), "palm": N(0.2, 0, 1)},
        "Right_Hand": {"dir": N(-0.3, -1, -0.1), "palm": N(0, 0, -1)},
        "hand_L": LIMP, "hand_R": LIMP, "_mouth": 0.1, "_ground": True,
    }


# ---------------------------------------------------------------------------- clips


def clips(rig):
    """name -> (frames, loop, frame -> resolved spec, frames to render)."""
    R = lambda s: resolve(rig, s)
    stand0 = R(stand(0))
    grab = keyed([(0, stand0), (3, R(lunge())), (7, R(lunge())), (12, stand0)])
    back = keyed([(0, stand0), (4, R(thrown())), (12, R(cower(-1))), (17, R(cower(1))), (22, R(cower(-1))), (36, stand0)])
    death = keyed([(0, stand0), (5, R(struck())), (20, R(kneel(0))), (27, R(kneel(1))), (44, R(asleep()))])

    def execute(f):
        return mix(R(wring(f)), stand0, smooth((f - 16) / 14.0))
    return {
        "Hunt_Stand": (48, True, lambda f: R(stand(f / 48.0)), (0, 12, 24, 36)),
        "Hunt_Run": (10, True, lambda f: R(run(f / 10.0)), (0, 2, 4, 5, 7, 9)),
        "Hunt_Crouch": (48, True, lambda f: R(crawl(0.25, 0.0, math.sin(2 * math.pi * f / 48.0),
                                                    math.sin(4 * math.pi * f / 48.0))), (0, 12, 36)),
        "Hunt_Crawl": (8, True, lambda f: R(crawl(f / 8.0)), (0, 2, 4, 6)),
        "Hunt_Grab": (12, False, grab, (0, 2, 4, 9)),
        "Hunt_Hold": (24, False, lambda f: R(hold(f / 24.0)), (0, 8, 16, 24)),
        "Hunt_Execute": (30, False, execute, (0, 4, 7, 9, 15, 22)),
        "Hunt_Knockback": (36, False, back, (2, 4, 9, 14, 26)),
        "Hunt_Death": (44, False, death, (3, 5, 13, 20, 32, 44)),
    }


def smooth_soft(rig, frames, loop):
    """Hair and cloth were hung frame by frame, each from scratch: even them out over time."""
    soft = rig.soft
    names = {b for ch in soft["chains"] for b in ch["bones"]} | {r["bone"] for r in soft["rolls"]}
    names = [b for b in rig.order if b in names]
    n = len(frames)
    loc = [MOTION.locals_of(rig, G, P) for G, P in frames]
    for _ in range(2):
        new = []
        for i in range(n):
            a = loc[(i - 1) % n] if loop else loc[max(i - 1, 0)]
            c = loc[(i + 1) % n] if loop else loc[min(i + 1, n - 1)]
            q, o = dict(loc[i][0]), dict(loc[i][1])
            for b in names:
                q[b] = MOTION.slerp(loc[i][0][b], MOTION.slerp(a[0][b], c[0][b], 0.5), 0.5)
                o[b] = loc[i][1][b] * 0.5 + (a[1][b] + c[1][b]) * 0.25
            new.append((q, o))
        loc = new
    for (G, P), (q, o) in zip(frames, loc):
        for b in names:
            p = rig.parent[b]
            G[b] = G[p] @ q[b]
            P[b] = P[p] + G[p] @ (rig.head0[b] - rig.head0[p] + o[b])


def build(rig, name, n, loop, at):
    frames, worst = [], 0.0
    for f in range(n if loop else n + 1):
        spec = dict(at(f))
        spec.update(FACE.expression(spec.get("_mouth", 0.0)))
        ctx = {"soft": False}
        G, P = L.solve(rig, spec, ctx)
        worst = max([worst] + list(ctx.get("ik_err", {}).values()))
        SOFT.settle(rig, spec, {"zone": FLOOR}, G, P)
        frames.append((G, P))
    smooth_soft(rig, frames, loop)
    if loop:
        frames.append(frames[0])
    old = bpy.data.actions.get(name)
    if old is not None:
        bpy.data.actions.remove(old)
    for i, (G, P) in enumerate(frames):
        L.apply(rig, G, P)
        L.key_action(rig, name, (i + 1,))
    print("CLIP %s: %d keys, %.2f s%s, worst limb miss %.1f cm" % (name, len(frames), (len(frames) - 1) / FPS,
                                                                " loop" if loop else "", worst))
    return frames


# ---------------------------------------------------------------------------- pictures and files


def stage():
    """A floor, and the kneeling explorer as a head and a block (only for the pictures)."""
    bpy.ops.mesh.primitive_plane_add(size=3, location=(0, 0, -0.001))
    floor = bpy.context.active_object
    floor.name = "Floor"
    bpy.ops.mesh.primitive_uv_sphere_add(radius=HEAD_RADIUS, location=HEAD, segments=24, ring_count=12)
    head = bpy.context.active_object
    head.name = "Victim_Head"
    tall = HEAD.z - HEAD_RADIUS - 0.03 / SCALE
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, HEAD.y - 0.06 / SCALE, tall * 0.5))
    body = bpy.context.active_object
    body.name = "Victim_Body"
    body.scale = (0.36 / SCALE, 0.22 / SCALE, tall)
    return floor, [head, body]


def pov_cam():
    cd = bpy.data.cameras.new("Cam_victim")
    cd.sensor_fit = "VERTICAL"
    cd.angle_y = math.radians(60)
    cd.clip_start, cd.clip_end = 0.01, 50
    co = bpy.data.objects.new("Cam_victim", cd)
    bpy.context.scene.collection.objects.link(co)
    co.location = THEIR_FACE
    return co


def render(rig, out_dir, name, frames, which, victim):
    sc = bpy.context.scene
    held = name in ("Hunt_Hold", "Hunt_Execute")
    for o in victim:
        o.hide_render = not held
    views = [("front", L.ortho_cam("Cam_front", (1.3, -2.6, 1.0), (0, -0.1, 0.55), 1.6)),
             ("side", L.ortho_cam("Cam_side", (3.0, -0.1, 0.55), (0, -0.1, 0.55), 1.6))]
    sc.render.resolution_x, sc.render.resolution_y = 480, 480
    for i, f in enumerate(which):
        G, P = frames[f]
        L.apply(rig, G, P)
        for tag, cam in views:
            sc.camera = cam
            sc.render.filepath = os.path.join(out_dir, "%s_%d_%s.png" % (name, i, tag))
            bpy.ops.render.render(write_still=True)
        if name == "Hunt_Hold":   # what the explorer sees
            for o in victim:
                o.hide_render = True
            cam = pov_cam()
            cam.rotation_euler = (mouth_of(P) - THEIR_FACE).to_track_quat("-Z", "Z").to_euler()
            sc.camera = cam
            sc.render.resolution_x, sc.render.resolution_y = 854, 480
            sc.render.filepath = os.path.join(out_dir, "%s_%d_pov.png" % (name, i))
            bpy.ops.render.render(write_still=True)
            sc.render.resolution_x, sc.render.resolution_y = 480, 480
            bpy.data.objects.remove(cam, do_unlink=True)
            for o in victim:
                o.hide_render = False
    for _, cam in views:
        bpy.data.objects.remove(cam, do_unlink=True)
    if name == "Hunt_Death":   # the last frame from above
        cam = L.ortho_cam("Cam_top", (0, 0.05, 3.0), (0, 0.05, 0), 1.2)
        sc.camera = cam
        sc.render.filepath = os.path.join(out_dir, "%s_top.png" % name)
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(cam, do_unlink=True)


def export_clips(rig, path):
    """The clips only: the armature in its rest pose with one take per action, and a one-triangle mesh beside it so
    that Unity keeps the file's two top nodes and the clips' paths start at "Armature/" like HakoOnna.fbx's.
    Same axes as ghost_pose_lib.export_fbx (the armature turned half round for the export)."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    rig.arm.animation_data.action = None
    L.rest(rig)
    me = bpy.data.meshes.new("HuntClips")
    me.from_pydata([(0, 0, 0), (0.01, 0, 0), (0, 0, 0.01)], [], [(0, 1, 2)])
    dummy = bpy.data.objects.new("HuntClips", me)
    bpy.context.scene.collection.objects.link(dummy)
    turn0 = rig.arm.rotation_euler.copy()
    rig.arm.rotation_euler.z += math.pi
    bpy.context.view_layer.update()
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    rig.arm.select_set(True)
    dummy.select_set(True)
    try:
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
                                 apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z",
                                 axis_up="Y", add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True,
                                 bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
                                 bake_anim_simplify_factor=0.0, path_mode="STRIP", embed_textures=False)
    finally:
        bpy.data.objects.remove(dummy)
        bpy.data.meshes.remove(me)
        rig.arm.rotation_euler = turn0
        bpy.context.view_layer.update()
    print("EXPORTED", path)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    out_dir = argv[0]
    which = argv[1] if len(argv) > 1 and not argv[1].startswith("--") else "all"
    opts = argv[1:]
    blend = opts[opts.index("--blend") + 1] if "--blend" in opts else None
    fbx = opts[opts.index("--fbx") + 1] if "--fbx" in opts else None
    os.makedirs(out_dir, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS
    rig = L.load_ghost()
    L.setup_render(False)
    floor, victim = stage()
    table = clips(rig)
    names = list(table) if which == "all" else which.split(",")
    report = {}
    for name in names:
        n, loop, at, shots = table[name]
        frames = build(rig, name, n, loop, at)
        report[name] = {"keys": len(frames), "seconds": (len(frames) - 1) / FPS, "loop": loop, "shots": list(shots)}
        if name == "Hunt_Hold":
            for k in (0, n):
                report[name]["eyes_to_face_%d" % k] = round((mouth_of(frames[k][1]) - THEIR_FACE).length, 3)
        if "--no-renders" not in opts:
            render(rig, out_dir, name, frames, shots, victim)
    with open(os.path.join(out_dir, "hunt_report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1)
    print("REPORT", json.dumps(report))
    for o in victim + [floor]:
        bpy.data.objects.remove(o, do_unlink=True)
    if fbx:
        export_clips(rig, fbx)
    if blend:
        rig.arm.animation_data.action = bpy.data.actions.get(names[0])
        bpy.context.scene.frame_set(1)
        try:
            bpy.ops.file.pack_all()
        except Exception as e:
            print("pack_all:", e)
        bpy.ops.wm.save_as_mainfile(filepath=blend, compress=True)
        print("SAVED", blend)


if __name__ == "__main__":
    main()
