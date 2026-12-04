"""郁子 posed for the app icon and rendered from her in-game model as flat passes; icon_cel.py paints them into the
2D cel picture, ui_icon.py cuts the icon sizes from that.

    blender -b --factory-startup --python-exit-code 1 --python icon_face.py -- <abs out dir> [--size 3072] [--quick]

The pose (2026-12-03, the user: the first test render's face, "2D赛璐璐", "最好是伸出双手要抓你的样子"): her head tipped
to her right with the chin a little up and the lids half shut, leaning at you, both hands out at you with the
fingers clawed, her right hand nearer and higher.
Built the way the pose pipeline builds her (ghost_pose_lib.load_ghost: Tripo FBX + jaw / teeth + hair and cloth
chains; solve: arm IK, fingers, hair and sleeves hung under gravity), smoothed with a subdivision for clean outlines.

Passes, <out dir>/reach_<pass>.png, 16 bit, transparent ground:
  albedo   her texture, unlit (display colours)
  light    white clay under the key light alone, with cast shadows (raw: 1 = facing the light)
  rim      white clay under the back light alone
  normal   camera-space normal, 0.5 + 0.5 n
  depth    distance along the view, 0..1 over DEPTH_RANGE metres around her eyes
  region   red = head skin, green = hands, blue = hair; red + green = inside the mouth; green + blue = eyeballs
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ghost_pose_lib as L   # noqa: E402
import ghost_soft as S       # noqa: E402

UP, FRONT, RIGHT = Vector((0, 0, 1)), Vector((0, -1, 0)), Vector((1, 0, 0))   # she faces -Y; her left is +X
PASSES = ("albedo", "light", "rim", "normal", "depth", "region")
DEPTH_RANGE = 1.0

# the picture
HEAD = (12.0, 9.0)            # chin up, crown tipped to her right (degrees)
LEAN = 14.0                   # trunk toward you
CAM = (0.58, 0.015, 0.055)    # distance from her eyes, height over them, aim below them
LENS = 50.0
HANDS = {   # wrist from her eyes: toward you, out to its side, below; then the hand's own turn
    "Left": dict(ahead=0.105, out=0.108, drop=0.105, dir=(-0.10, -0.50, 0.86), palm=(-0.50, -0.76, -0.42)),
    "Right": dict(ahead=0.155, out=0.104, drop=0.068, dir=(0.14, -0.58, 0.80), palm=(0.44, -0.80, -0.40)),
}
CLAW = {"curl": (14, 50, 42), "spread": 15, "thumb": (4, 24, 22),
        "fingers": {"Index": (6, 40, 34), "Middle": (14, 50, 42), "Ring": (22, 56, 44), "Pinky": (30, 60, 46)}}
KEY_FROM = (-0.34, -0.82, 0.46)     # toward the key light: the camera's upper left
RIM_FROM = (0.72, 0.70, 0.30)       # toward the back light: behind her, the camera's right


def N(*v):
    return Vector(v).normalized()


def lean(deg):
    return Quaternion(RIGHT, math.radians(deg))


def body(rig):
    """Standing, the trunk leaning at you, the head turned as in the picked render."""
    h = rig.head0
    chin_up, roll = HEAD
    q = Quaternion(FRONT, math.radians(roll)) @ Quaternion(RIGHT, math.radians(-chin_up))
    qn = lean(LEAN).slerp(q, 0.5)
    spec = {"root": {"pos": h["Hips"].copy(), "up": lean(LEAN * 0.3) @ UP, "front": lean(LEAN * 0.3) @ FRONT},
            "Spine": {"up": lean(LEAN * 0.6) @ UP, "front": lean(LEAN * 0.6) @ FRONT},
            "Chest": {"up": lean(LEAN) @ UP, "front": lean(LEAN) @ FRONT},
            "UpperChest": {"up": lean(LEAN) @ UP, "front": lean(LEAN) @ FRONT},
            "Neck": {"up": qn @ UP, "front": qn @ FRONT},
            "Head": {"face": q @ FRONT, "crown": q @ UP},
            "hair": {"mode": "gravity"}}
    for side, s in (("Left", 1), ("Right", -1)):      # arms hanging until reach() takes them
        span = rig.length(side + "_UpperArm", side + "_LowerArm") + rig.length(side + "_LowerArm", side + "_Hand")
        spec["arm_" + side[0]] = {"to": h[side + "_UpperArm"] + Vector((s * 0.035, -0.012, -span * 0.96)),
                                  "hint": N(s * 0.2, 1, 0)}
        spec[side + "_Hand"] = {"dir": N(s * 0.05, -0.06, -1), "palm": Vector((-s, 0, 0))}
    return spec


def reach(rig, spec, eyes):
    for side, s in (("Left", 1), ("Right", -1)):
        o = HANDS[side]
        wrist = eyes + FRONT * o["ahead"] + RIGHT * (s * o["out"]) - UP * o["drop"]
        spec["arm_" + side[0]] = {"to": wrist, "hint": N(s * 0.9, 0.25, -0.8)}
        spec[side + "_Hand"] = {"dir": Vector(o["dir"]).normalized(), "palm": Vector(o["palm"]).normalized()}
        spec["hand_" + side[0]] = CLAW
    return spec


# ---------------------------------------------------------------------------- model


def regions(mesh):
    """Point attributes the region pass reads. Hair = every loose part that is not the body, a hand or inside the
    face (as ghost_soft.plan_hair sorts them)."""
    me = mesh.data
    W = S.read_weights(mesh)
    isl = S.islands_of(me)
    main = max(range(len(isl)), key=lambda k: len(isl[k]))
    co = [v.co for v in me.vertices]

    def limb(k):
        tot = lim = 0.0
        for j in isl[k]:
            for nm, w in W[j].items():
                tot += w
                if nm.startswith(("Left_", "Right_")) and "Shoulder" not in nm:
                    lim += w
        return lim > 0.5 * tot

    def face_interior(k):
        return all(abs(co[j].x) < 0.046 and -0.075 < co[j].y < -0.034 and 1.02 < co[j].z < 1.112 for j in isl[k])

    n = len(me.vertices)
    head, hand, hair = [0.0] * n, [0.0] * n, [0.0] * n
    face_bones = ("Head", "Jaw", "MouthCorner_L", "MouthCorner_R", "LipUpper", "Lid_L", "Lid_R")
    fingers = ("_Hand", "Thumb", "Index", "Middle", "Ring", "Pinky")
    for j in range(n):
        tot = sum(W[j].values()) or 1.0
        head[j] = sum(w for nm, w in W[j].items() if nm in face_bones) / tot
        hand[j] = sum(w for nm, w in W[j].items() if any(f in nm for f in fingers)) / tot
    counts = {"hair": 0, "eyes": 0}
    for k in range(len(isl)):
        if k == main or limb(k):
            continue
        if face_interior(k):
            if sum(co[j].z for j in isl[k]) / len(isl[k]) > 1.085:      # the eyeballs; the tooth rows sit lower
                counts["eyes"] += 1
                for j in isl[k]:
                    head[j], hand[j], hair[j] = 0.0, 1.0, 1.0
            continue
        counts["hair"] += 1
        for j in isl[k]:
            head[j], hand[j], hair[j] = 0.0, 0.0, 1.0
    for name, vals in (("reg_head", head), ("reg_hand", hand), ("reg_hair", hair)):
        me.attributes.new(name, "FLOAT", "POINT").data.foreach_set("value", vals)
    # crumbs: what trim_cards left of a strand card that was mostly painted skin reads as specks on her face
    crumbs = set()
    for k in range(len(isl)):
        if hair[isl[k][0]] == 1.0 and hand[isl[k][0]] == 0.0:
            cs = [co[j] for j in isl[k]]
            box = Vector((max(c.x for c in cs) - min(c.x for c in cs), max(c.y for c in cs) - min(c.y for c in cs),
                          max(c.z for c in cs) - min(c.z for c in cs)))
            if box.length < 0.025:
                crumbs.update(isl[k])
    if crumbs:
        import bmesh
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.verts.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[bm.verts[j] for j in crumbs], context="VERTS")
        bm.to_mesh(me)
        bm.free()
        me.update()
    print("regions: %d hair islands (%d crumb vertices dropped), %d eyeballs, %d vertices"
          % (counts["hair"], len(crumbs), counts["eyes"], n))


def smooth(mesh):
    me = mesh.data
    me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    mod = mesh.modifiers.new("IconSmooth", "SUBSURF")
    mod.levels = mod.render_levels = 2


def pass_shaders(mesh):
    """One shader per pass in each material; shoot() links the one being rendered to the output."""
    made = []
    for m in mesh.data.materials:
        if not (m and m.node_tree):
            continue
        nt = m.node_tree
        new, link = nt.nodes.new, nt.links.new
        out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output)
        bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        sh = {}
        emit = new("ShaderNodeEmission")
        src = bsdf.inputs["Base Color"]
        if src.is_linked:
            link(src.links[0].from_socket, emit.inputs["Color"])
        else:
            emit.inputs["Color"].default_value = src.default_value[:]
        sh["albedo"] = emit
        clay = new("ShaderNodeBsdfDiffuse")
        clay.inputs["Color"].default_value = (1, 1, 1, 1)
        sh["light"] = sh["rim"] = clay
        geo, turn, pack = new("ShaderNodeNewGeometry"), new("ShaderNodeVectorTransform"), new("ShaderNodeVectorMath")
        turn.vector_type, turn.convert_from, turn.convert_to = "NORMAL", "WORLD", "CAMERA"
        pack.operation = "MULTIPLY_ADD"
        pack.inputs[1].default_value = pack.inputs[2].default_value = (0.5, 0.5, 0.5)
        link(geo.outputs["Normal"], turn.inputs["Vector"])
        link(turn.outputs["Vector"], pack.inputs[0])
        sh["normal"] = new("ShaderNodeEmission")
        link(pack.outputs["Vector"], sh["normal"].inputs["Color"])
        cam, span = new("ShaderNodeCameraData"), new("ShaderNodeMapRange")
        link(cam.outputs["View Z Depth"], span.inputs["Value"])
        sh["depth"] = new("ShaderNodeEmission")
        link(span.outputs["Result"], sh["depth"].inputs["Color"])
        sh["region"] = new("ShaderNodeEmission")
        if m.name == "HakoOnna_Mouth":
            sh["region"].inputs["Color"].default_value = (1, 1, 0, 1)
        else:
            join = new("ShaderNodeCombineXYZ")
            for axis, name in zip("XYZ", ("reg_head", "reg_hand", "reg_hair")):
                attr = new("ShaderNodeAttribute")
                attr.attribute_type, attr.attribute_name = "GEOMETRY", name
                link(attr.outputs["Fac"], join.inputs[axis])
            link(join.outputs[0], sh["region"].inputs["Color"])
        made.append((nt, out, sh, span))
    return made


# ---------------------------------------------------------------------------- scene


def look(obj, target, up):
    z = (obj.location - target).normalized()
    x = up.cross(z).normalized()
    y = z.cross(x)
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = Matrix((x, y, z)).transposed().to_quaternion()


def add(name, data, loc):
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = loc
    return obj


def stage(size, quick):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    sc.cycles.device = "CPU"
    for kind in ("OPTIX", "CUDA", "HIP", "ONEAPI"):
        try:
            prefs.compute_device_type = kind
        except TypeError:
            continue
        prefs.get_devices()
        if any(d.type == kind for d in prefs.devices):
            for d in prefs.devices:
                d.use = d.type == kind
            sc.cycles.device = "GPU"
            break
    sc.cycles.samples = 24 if quick else 128
    sc.cycles.use_denoising = False
    sc.cycles.max_bounces = 0                  # the light passes are the lamp alone
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = size
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.image_settings.color_depth = "16"
    world = bpy.data.worlds.new("IconWorld")
    sc.world = world
    world.use_nodes = True
    for n in world.node_tree.nodes:
        if n.type == "BACKGROUND":
            n.inputs["Strength"].default_value = 0.0


def sun(name, eyes, toward):
    data = bpy.data.lights.new(name, "SUN")
    data.energy, data.angle = math.pi, math.radians(1.2)     # white clay facing it renders as 1
    obj = add(name, data, eyes + Vector(toward).normalized() * 3.0)
    look(obj, eyes, UP)
    return obj


def shoot(rig, shaders, out_dir):
    ctx = {"eye": Vector((0, -1, 1)), "soft": False}
    spec = body(rig)
    G, P = L.solve(rig, spec, ctx)
    L.apply(rig, G, P)
    eyes = L.eyes(rig)
    ctx = {"eye": Vector((0, -1, 1)), "ik_err": {}}
    G, P = L.solve(rig, reach(rig, spec, eyes), ctx)
    L.apply(rig, G, P)
    eyes = L.eyes(rig)
    print("POSE ik miss cm", ctx["ik_err"], "eyes", tuple(round(x, 3) for x in eyes))
    distance, height, aim = CAM
    data = bpy.data.cameras.new("IconCam")
    data.lens, data.sensor_width, data.clip_start, data.clip_end = LENS, 36.0, 0.01, 20
    cam = add("IconCam", data, eyes + FRONT * distance + UP * height)
    look(cam, eyes - UP * aim, UP)
    sc = bpy.context.scene
    sc.camera = cam
    lamps = {"light": sun("Key", eyes, KEY_FROM), "rim": sun("Rim", eyes, RIM_FROM)}
    for nt, out, sh, span in shaders:
        span.inputs["From Min"].default_value = distance - DEPTH_RANGE / 2
        span.inputs["From Max"].default_value = distance + DEPTH_RANGE / 2
    for name in PASSES:
        for nt, out, sh, span in shaders:
            nt.links.new(sh[name].outputs[0], out.inputs["Surface"])
        for key, lamp in lamps.items():
            lamp.hide_render = key != name
        sc.view_settings.view_transform = "Standard" if name == "albedo" else "Raw"
        sc.render.filepath = os.path.join(out_dir, "reach_%s.png" % name)
        bpy.ops.render.render(write_still=True)
        print("pass", name)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out_dir = os.path.abspath(argv[0])
    size = int(argv[argv.index("--size") + 1]) if "--size" in argv else 3072
    os.makedirs(out_dir, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rig = L.load_ghost()
    regions(rig.mesh)
    smooth(rig.mesh)
    shaders = pass_shaders(rig.mesh)
    stage(size, "--quick" in argv)
    shoot(rig, shaders, out_dir)


if __name__ == "__main__":
    main()
