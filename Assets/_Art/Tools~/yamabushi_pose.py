"""The yamabushi corpse in the 玄関 (rework 2.5, decided 2026-12-02): pose Tripo's rig once, bake a static mesh,
add the snapped shakujō, export for Unity.

blender -b --factory-startup --python-exit-code 1 --python yamabushi_pose.py -- <glb> <out_dir> [--export <assets_art_dir>]

Pose: sitting on the doma floor with his back to the wall, legs out, head down on his chest, the left hand on his lap
(where his notes go), the right hand on the floor. Everything is in metres; in the export his back is at y = 0 (the wall),
he faces +Y, the floor is z = 0 and x = 0 is the middle of his pelvis.
Writes to <out_dir>: renders (front, three-quarter, side, top, face, hands) and report.json.
With --export: <assets_art_dir>/Models/Characters/Yamabushi/Yamabushi.fbx and
<assets_art_dir>/Textures/Characters/Yamabushi_Body.jpg (Tripo's base colour with the eye sockets darkened).
The FBX carries the empties Notes, Slot_0, Slot_1, Slot_2 (where the searched things lie) for the Unity setup.
"""
import json
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

HEIGHT = 1.60          # standing height in metres (an old man, dried)
TRI_BUDGET = 18500     # body; the staff adds about 1.3k (≤ 20k in all, prompt doc §5)
UP = Vector((0, 0, 1))


def cli():
    a = sys.argv[sys.argv.index("--") + 1:]
    export = None
    if "--export" in a:
        i = a.index("--export")
        export = os.path.abspath(a[i + 1])
        a = a[:i] + a[i + 2:]
    return os.path.abspath(a[0]), os.path.abspath(a[1]), export


# ------------------------------------------------------------------ import


def load(glb):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    body = next(o for o in bpy.data.objects if o.type == "MESH" and any(m.type == "ARMATURE" for m in o.modifiers))
    for o in list(bpy.data.objects):
        if o not in (arm, body) and o.type == "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    if arm.animation_data:
        arm.animation_data_clear()
    return arm, body


# ------------------------------------------------------------------ posing (directions in Blender world, he faces -Y)


class Poser:
    def __init__(self, arm):
        self.arm = arm
        self.inv = arm.matrix_world.inverted().to_3x3()
        self.vl = bpy.context.view_layer

    def pb(self, name):
        return self.arm.pose.bones[name]

    def head(self, name):
        self.vl.update()
        return self.arm.matrix_world @ self.pb(name).head

    def _rotate(self, name, rot_arm):
        self.vl.update()
        pb = self.pb(name)
        m = pb.matrix.copy()
        new = (rot_arm @ m.to_3x3()).to_4x4()
        new.translation = m.translation
        pb.matrix = new
        self.vl.update()

    def aim(self, name, d):
        """Turn the bone (about its head) so that it points along world direction d."""
        self.vl.update()
        d = (self.inv @ Vector(d)).normalized()
        y = self.pb(name).matrix.to_3x3().col[1].normalized()
        self._rotate(name, y.rotation_difference(d).to_matrix())

    def turn(self, name, axis, deg):
        """Turn the bone about a world axis through its head."""
        a = (self.inv @ Vector(axis)).normalized()
        self._rotate(name, Matrix.Rotation(math.radians(deg), 3, a))

    def spin(self, name, deg):
        """Roll the bone about its own length."""
        self.vl.update()
        y = self.pb(name).matrix.to_3x3().col[1].normalized()
        self._rotate(name, Matrix.Rotation(math.radians(deg), 3, y))

    def move(self, name, offset):
        self.vl.update()
        pb = self.pb(name)
        m = pb.matrix.copy()
        m.translation = m.translation + self.inv @ Vector(offset)
        pb.matrix = m
        self.vl.update()


FINGERS = ("Index", "Middle", "Ring", "Pinky")


def pose(arm):
    p = Poser(arm)
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
    # The model is about 1 m tall here (Tripo's units); the hip joint sits 7.5 cm over the floor.
    hips = p.head("Hips")
    p.move("Hips", (0, .02, .075 - hips.z))
    # Back against the wall, the shoulders rounding forward, the neck and head fallen onto the chest.
    p.aim("Spine", (0, .34, 1))
    p.aim("Chest", (0, .2, 1))
    p.aim("UpperChest", (0, -.08, 1))
    p.aim("Neck", (-.05, -.55, .8))
    p.aim("Neck_Twist_A", (-.1, -.8, .55))
    p.turn("Head", (1, 0, 0), 32)
    p.turn("Head", (0, -1, 0), -14)     # leaning toward his right shoulder
    # Legs out on the floor, a little apart; the right knee up a little, both feet fallen outward.
    p.aim("Left_UpperLeg", (.2, -1, .04))
    p.aim("Left_LowerLeg", (.1, -1, -.1))
    p.aim("Left_Foot", (.45, -.3, .85))
    p.aim("Left_Toes", (.45, -.15, .9))
    p.aim("Right_UpperLeg", (-.22, -1, .22))
    p.aim("Right_LowerLeg", (-.12, -1, -.3))
    p.aim("Right_Foot", (-.65, -.25, .72))
    p.aim("Right_Toes", (-.65, -.1, .75))
    # Left hand on the lap (on his notes), right arm down, the hand on the floor beside him.
    p.aim("Left_Shoulder", (1, .05, -.25))
    p.aim("Left_UpperArm", (.28, -.25, -1))
    p.aim("Left_LowerArm", (-.12, -1, -.22))
    p.aim("Left_Hand", (-.1, -1, -.45))
    p.aim("Right_Shoulder", (-1, .05, -.25))
    p.aim("Right_UpperArm", (-.3, .03, -1))
    p.aim("Right_LowerArm", (-.22, -.18, -1))
    p.aim("Right_Hand", (-.15, -.8, -.6))
    # the fingers on the floor: drop the arm out to the side a little at a time until the knuckles are 2.5 cm up
    for _ in range(12):
        if p.head("Right_MiddleProximal").z <= .016:
            break
        p.turn("Right_UpperArm", (0, 1, 0), 4)
    for side, roll, sign in (("Left", HAND_ROLL[0], -1), ("Right", HAND_ROLL[1], 1)):
        p.spin(side + "_Hand", roll)
        curl = CURL * sign   # the finger bones' X axes are mirrored: this sign closes both hands
        # Dried fingers: half closed, claw-like; the thumb a little.
        for f in FINGERS:
            for j, deg in (("Proximal", 22), ("Intermediate", 30), ("Distal", 24)):
                n = "%s_%s%s" % (side, f, j)
                if n in arm.pose.bones:
                    p._rotate(n, Matrix.Rotation(math.radians(deg * curl), 3,
                                                 p.pb(n).matrix.to_3x3().col[CURL_AXIS].normalized()))
        for j in ("Intermediate", "Distal"):
            n = "%s_Thumb%s" % (side, j)
            p._rotate(n, Matrix.Rotation(math.radians(15 * curl), 3, p.pb(n).matrix.to_3x3().col[CURL_AXIS].normalized()))
    return p


HAND_ROLL = tuple(float(v) for v in os.environ.get("YAMA_ROLL", "-70,70").split(","))
CURL = float(os.environ.get("YAMA_CURL", "1"))
CURL_AXIS = int(os.environ.get("YAMA_CURL_AXIS", "0"))


# ------------------------------------------------------------------ bake


def bake(arm, body):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(dg)
    mesh = bpy.data.meshes.new_from_object(ev, depsgraph=dg)
    mesh.transform(body.matrix_world)
    obj = bpy.data.objects.new("Yamabushi", mesh)
    bpy.context.scene.collection.objects.link(obj)
    for o in (body,):
        bpy.data.objects.remove(o, do_unlink=True)
    return obj


def scale_of(arm):
    # Tripo's height: from the soles to the top of the cap at rest (measured by explorer_inspect: 0.998).
    return HEIGHT / .998


def triangles(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def decimate(obj, budget):
    tris = triangles(obj)
    if tris <= budget:
        return tris, tris
    bpy.context.view_layer.objects.active = obj
    mod = obj.modifiers.new("Decimate", "DECIMATE")
    mod.ratio = budget / tris
    mod.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=mod.name)
    return tris, triangles(obj)


# ------------------------------------------------------------------ the eye sockets (empty, prompt doc §3)


def darken_eyes(obj, eyes, radius):
    mat = obj.data.materials[0]
    img = next(n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    mask = np.zeros((h, w), dtype=np.float32)
    uv = obj.data.uv_layers.active.data
    verts = obj.data.vertices
    faces = 0
    for poly in obj.data.polygons:
        cos = [verts[i].co for i in poly.vertices]
        near = min(min((c - e).length for e in eyes) for c in cos)
        if near > radius:
            continue
        # strength: 1 in the socket, fading at the rim
        strength = max(0.0, min(1.0, (radius - near) / (radius * .45)))
        loops = list(poly.loop_indices)
        pts = [Vector((uv[li].uv.x * w, (1 - uv[li].uv.y) * h)) for li in loops]
        for k in range(1, len(pts) - 1):
            fill(mask, pts[0], pts[k], pts[k + 1], strength)
        faces += 1
    # soften the mask a little (box blur), then darken towards a dry, dark brown
    m = mask
    for _ in range(3):
        m = (np.roll(m, 1, 0) + np.roll(m, -1, 0) + np.roll(m, 1, 1) + np.roll(m, -1, 1) + m * 4) / 8
    m = np.clip(np.maximum(m, mask), 0, 1)[..., None]
    dark = np.array([.035, .022, .015], dtype=np.float32)
    px[..., :3] = px[..., :3] * (1 - m * .92) + dark * m * .92
    img.pixels.foreach_set(px.ravel())
    img.update()
    return img, faces


def fill(mask, a, b, c, value):
    h, w = mask.shape
    x0, x1 = int(max(0, math.floor(min(a.x, b.x, c.x)))), int(min(w - 1, math.ceil(max(a.x, b.x, c.x))))
    y0, y1 = int(max(0, math.floor(min(a.y, b.y, c.y)))), int(min(h - 1, math.ceil(max(a.y, b.y, c.y))))
    if x1 < x0 or y1 < y0:
        return
    ys, xs = np.mgrid[y0:y1 + 1, x0:x1 + 1].astype(np.float32) + .5
    d = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y)
    if abs(d) < 1e-9:
        return
    l1 = ((b.y - c.y) * (xs - c.x) + (c.x - b.x) * (ys - c.y)) / d
    l2 = ((c.y - a.y) * (xs - c.x) + (a.x - c.x) * (ys - c.y)) / d
    inside = (l1 >= -.02) & (l2 >= -.02) & (1 - l1 - l2 >= -.02)
    region = mask[y0:y1 + 1, x0:x1 + 1]
    region[inside] = np.maximum(region[inside], value)


# ------------------------------------------------------------------ the snapped shakujō


def material(name, colour, rough):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*colour, 1)
    bsdf.inputs["Roughness"].default_value = rough
    if name.endswith("Iron"):
        bsdf.inputs["Metallic"].default_value = .55
    return m


def pole(bm, a, b, r, splinter_at_b, rnd, segs=8):
    """A wooden pole from a to b; the end at b is split into ragged fibres if splinter_at_b."""
    axis = (b - a)
    length = axis.length
    axis.normalize()
    side = axis.cross(UP if abs(axis.dot(UP)) < .9 else Vector((1, 0, 0))).normalized()
    up = side.cross(axis).normalized()
    rings = []
    n_rings = max(2, int(length / .12))
    for i in range(n_rings + 1):
        t = i / n_rings
        c = a + axis * (length * t)
        ring = []
        for k in range(segs):
            ang = 2 * math.pi * k / segs
            ring.append(bm.verts.new(c + (side * math.cos(ang) + up * math.sin(ang)) * r * (1 + .06 * math.sin(7 * t + k))))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for k in range(segs):
            bm.faces.new((rings[i][k], rings[i][(k + 1) % segs], rings[i + 1][(k + 1) % segs], rings[i + 1][k]))
    bm.faces.new(list(reversed(rings[0])))
    end = rings[-1]
    if not splinter_at_b:
        bm.faces.new(end)
        return
    # The break: each segment of the end ring runs out into a jagged splinter of its own length.
    for k in range(segs):
        v0, v1 = end[k], end[(k + 1) % segs]
        mid = (v0.co + v1.co) / 2
        tip = mid + axis * (.012 + .05 * rnd.random()) - (mid - (a + axis * length)) * (.5 + .4 * rnd.random())
        t = bm.verts.new(tip)
        bm.faces.new((v0, v1, t))
    centre = bm.verts.new(a + axis * (length + .008))
    for k in range(segs):
        bm.faces.new((end[(k + 1) % segs], end[k], centre))


def ring(bm, centre, normal, major, minor, segs=14, sides=5):
    normal = normal.normalized()
    u = normal.cross(UP if abs(normal.dot(UP)) < .9 else Vector((1, 0, 0))).normalized()
    v = normal.cross(u).normalized()
    grid = []
    for i in range(segs):
        ang = 2 * math.pi * i / segs
        c = centre + (u * math.cos(ang) + v * math.sin(ang)) * major
        out = (c - centre).normalized()
        row = []
        for j in range(sides):
            b = 2 * math.pi * j / sides
            row.append(bm.verts.new(c + (out * math.cos(b) + normal * math.sin(b)) * minor))
        grid.append(row)
    for i in range(segs):
        for j in range(sides):
            bm.faces.new((grid[i][j], grid[(i + 1) % segs][j], grid[(i + 1) % segs][(j + 1) % sides], grid[i][(j + 1) % sides]))


def rest_height(tree, x, y, r):
    """Where something of radius r lying at (x, y) rests: on him or on the floor."""
    hit = tree.ray_cast(Vector((x, y, 3)), Vector((0, 0, -1)))
    z = hit[0].z if hit[0] is not None else 0.0
    return max(z, 0.0) + r


def staff(body, rnd):
    """Two pieces: the upper part with the iron head across his thighs, the lower part on the floor by his right hand."""
    bm_body = bmesh.new()
    bm_body.from_mesh(body.data)
    tree = BVHTree.FromBMesh(bm_body)
    wood = bmesh.new()
    iron = bmesh.new()
    r = .016
    # Upper piece (he faces +Y, his left is -X): the iron head down on the floor beyond his left knee, the pole across
    # both thighs, the broken end past his right thigh.
    head_end = Vector((-.56, .97, 0))
    break_end = Vector((.33, .64, 0))
    axis2 = (break_end - head_end).normalized()
    # where the pole touches his legs: the highest point under the line (past the first fifth: the head is on the floor)
    best, best_t = 0.0, .5
    for i in range(20, 101, 4):
        t = i / 100
        q = head_end.lerp(break_end, t)
        z = rest_height(tree, q.x, q.y, r)
        if z > .3:          # a hand or an arm, not the legs
            continue
        slope = (z - r) / max(.05, t)
        if slope > best:
            best, best_t = slope, t
    za = r + .006
    a = Vector((head_end.x, head_end.y, za))
    b = Vector((break_end.x, break_end.y, za + best * 1.0))
    pole(wood, a, b, r, True, rnd)
    # the iron head: a loop on the end of the pole, fallen over onto the floor, the six loose rings lying round it
    axis = (a - b).normalized()
    flat = Vector((axis.x, axis.y, 0)).normalized()
    top = a + flat * .015
    loop_c = Vector((top.x, top.y, .009)) + flat * .08
    ring(iron, loop_c, Vector((0, 0, 1)) + flat * .25, .075, .0065, 18, 5)
    ring(iron, top, axis, .012, .006, 10, 4)                         # the collar on the pole's end
    rr = random.Random(77)
    for i in range(6):
        ang = 2 * math.pi * (i + .3 * rr.random()) / 6
        on = loop_c + Vector((math.cos(ang), math.sin(ang), 0)) * .075
        out = Vector((math.cos(ang), math.sin(ang), 0)) * (.012 + .01 * rr.random())
        ring(iron, Vector((on.x, on.y, .0035)) + out, Vector((.15 * rr.random(), .15 * rr.random(), 1)), .021, .0032, 10, 4)
    # lower piece on the floor by the right hand, the broken end toward him
    c0 = Vector((.66, .78, r))
    c1 = Vector((.47, .30, r))
    pole(wood, c0, c1, r, True, rnd)
    objs = []
    for bm, name, mat in ((wood, "Shakujo_Wood", material("Yamabushi_Wood", (.16, .10, .06), .85)),
                          (iron, "Shakujo_Iron", material("Yamabushi_Iron", (.12, .07, .04), .7))):
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        me.materials.append(mat)
        uvs = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                co = me.vertices[me.loops[li].vertex_index].co
                uvs.data[li].uv = (co.x * 4 + co.z * 4, co.y * 4)
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        objs.append(o)
    bm_body.free()
    return objs, (a, b)


# ------------------------------------------------------------------ renders


def look_at(cam, target):
    d = (target - cam.location)
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()


def setup_render(out):
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 900, 900
    sc.render.film_transparent = False
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (.55, .55, .57, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = .9
    sc.world = world
    for nm, rot, e in (("Key", (math.radians(55), 0, math.radians(30)), 3.5),
                       ("Fill", (math.radians(60), 0, math.radians(-120)), 1.2)):
        ld = bpy.data.lights.new(nm, "SUN")
        ld.energy = e
        lo = bpy.data.objects.new(nm, ld)
        lo.rotation_euler = rot
        sc.collection.objects.link(lo)
    # the wall behind him and the floor, for reading the pose
    for nm, loc, scale in (("Wall", (0, -.02, 1), (1.4, .01, 1)), ("Floor", (0, .8, -.005), (1.4, 1, .005))):
        bpy.ops.mesh.primitive_cube_add(location=loc)
        o = bpy.context.active_object
        o.name = nm
        o.scale = scale
    cd = bpy.data.cameras.new("Cam")
    cam = bpy.data.objects.new("Cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return cam


def shoot(cam, out, name, loc, target, lens=35):
    cam.location = Vector(loc)
    cam.data.lens = lens
    look_at(cam, Vector(target))
    bpy.context.scene.render.filepath = os.path.join(out, name + ".png")
    bpy.ops.render.render(write_still=True)


# ------------------------------------------------------------------ main


def main():
    glb, out, export = cli()
    os.makedirs(out, exist_ok=True)
    rnd = random.Random(2512)
    arm, body = load(glb)
    s = scale_of(arm)
    rest_eyes = [arm.matrix_world @ arm.data.bones[n].head_local for n in ("Left_Eye", "Right_Eye")]
    p = pose(arm)
    hand_l = p.head("Left_MiddleProximal")
    hand_r = p.head("Right_MiddleProximal")
    hips = p.head("Hips")
    eyes = [p.head("Left_Eye"), p.head("Right_Eye")]
    obj = bake(arm, body)
    report = {"scale": s}
    img, eye_faces = darken_eyes(obj, eyes, .019)
    report["eye_faces"] = eye_faces
    bpy.data.objects.remove(arm, do_unlink=True)
    for o in list(bpy.data.objects):
        if o.type == "EMPTY":
            bpy.data.objects.remove(o, do_unlink=True)
    # to metres, turned to face +Y (as explorer_export does), the back on y = 0, the floor at z = 0, x = 0 on the pelvis
    M = Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Scale(s, 4)
    obj.data.transform(M)
    hand_l, hand_r, hips = (M @ v for v in (hand_l, hand_r, hips))
    xs = [v.co.x for v in obj.data.vertices]
    ys = [v.co.y for v in obj.data.vertices]
    zs = [v.co.z for v in obj.data.vertices]
    # The back: the 2nd percentile of y over the torso (above the seat), so a single stray strand does not set it.
    torso = sorted(v.co.y for v in obj.data.vertices if v.co.z > .25)
    back = torso[max(0, int(len(torso) * .02))]
    shift = Vector((-hips.x, -back, -min(zs)))
    obj.data.transform(Matrix.Translation(shift))
    hand_l, hand_r, hips = (v + shift for v in (hand_l, hand_r, hips))
    tris_before, tris = decimate(obj, TRI_BUDGET)
    report.update({"tris_tripo": tris_before, "tris_body": tris})
    parts, (sa, sb) = staff(obj, rnd)
    report["tris_staff"] = sum(triangles(o) for o in parts)
    xs = [v.co.x for v in obj.data.vertices]
    ys = [v.co.y for v in obj.data.vertices]
    zs = [v.co.z for v in obj.data.vertices]
    report["bounds"] = {"x": [round(min(xs), 3), round(max(xs), 3)], "y": [round(min(ys), 3), round(max(ys), 3)],
                        "z": [round(min(zs), 3), round(max(zs), 3)]}
    report["behind_wall_cm"] = round(-min(ys) * 100, 1)
    # where the things lie: the notes under the left hand; two places on the lap; one on the floor by the right hand
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    tree = BVHTree.FromBMesh(bm)
    anchors = {
        # on the left thigh, just in front of the hand that rests on it
        "Notes": Vector((hand_l.x + .01, hand_l.y + .13, 0)),
        "Slot_0": Vector((.06, .52, 0)),
        "Slot_1": Vector((.15, .58, 0)),       # on the right thigh, clear of the staff
        "Slot_2": Vector((hand_r.x + .13, hand_r.y + .12, 0)),
    }
    for name, at in anchors.items():
        hit = tree.ray_cast(Vector((at.x, at.y, 3)), Vector((0, 0, -1)))
        z = hit[0].z if hit[0] is not None and name != "Slot_2" else 0.0
        at.z = max(z, 0.0)
        e = bpy.data.objects.new(name, None)
        e.location = at
        bpy.context.scene.collection.objects.link(e)
    bm.free()
    report["anchors"] = {k: [round(c, 3) for c in v] for k, v in anchors.items()}
    report["hand_l"] = [round(c, 3) for c in hand_l]
    report["hand_r"] = [round(c, 3) for c in hand_r]
    report["staff_on_lap"] = [[round(c, 3) for c in sa], [round(c, 3) for c in sb]]
    obj.data.materials[0].name = "Yamabushi_Body"
    # renders
    cam = setup_render(out)
    ctr = Vector((0, .35, .45))
    shoot(cam, out, "front", (0, 2.4, .9), ctr)
    shoot(cam, out, "threequarter", (1.5, 1.9, 1.2), ctr)
    shoot(cam, out, "side", (2.3, .45, .55), ctr)
    shoot(cam, out, "top", (.01, .5, 2.6), (0, .45, 0))
    shoot(cam, out, "doorway", (-.6, 3.2, 1.55), ctr, 30)       # as an explorer at 1.55 m eye height first sees him
    shoot(cam, out, "face", (.05, .62, .5), (0, .1, .72), 60)
    shoot(cam, out, "face_low", (.25, .55, .25), (0, .1, .72), 50)
    shoot(cam, out, "hand_L", (hand_l.x - .3, hand_l.y + .35, hand_l.z + .3), hand_l, 60)
    shoot(cam, out, "hand_R", (hand_r.x + .35, hand_r.y + .3, hand_r.z + .3), hand_r, 60)
    if export:
        for nm in ("Wall", "Floor", "Cam", "Key", "Fill"):
            o = bpy.data.objects.get(nm)
            if o:
                bpy.data.objects.remove(o, do_unlink=True)
        models = os.path.join(export, "Models", "Characters", "Yamabushi")
        textures = os.path.join(export, "Textures", "Characters")
        os.makedirs(models, exist_ok=True)
        os.makedirs(textures, exist_ok=True)
        tex_path = os.path.join(textures, "Yamabushi_Body.jpg")
        img.filepath_raw = tex_path
        img.file_format = "JPEG"
        bpy.context.scene.render.image_settings.file_format = "JPEG"
        bpy.context.scene.render.image_settings.quality = 90
        img.save_render(tex_path)
        for o in bpy.context.view_layer.objects:
            o.select_set(o.type in ("MESH", "EMPTY"))
        bpy.context.view_layer.objects.active = obj
        path = os.path.join(models, "Yamabushi.fbx")
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH", "EMPTY"},
                                 apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z",
                                 axis_up="Y", add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE",
                                 use_mesh_modifiers=True, path_mode="STRIP", embed_textures=False)
        report["fbx_kb"] = os.path.getsize(path) // 1024
        report["texture"] = tex_path
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(glb), "Yamabushi_Seated.blend"))
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("report", json.dumps(report))


if __name__ == "__main__":
    main()
