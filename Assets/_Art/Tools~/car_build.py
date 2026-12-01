"""
The explorers' car outside the gate (UI proposal 3.1 / 8.5, user 2026-11-30: download it).
Source: Grab3D "1990s Station Wagon", CC0 1.0 (https://grab3d.com/models/vehicles/1990s-station-wagon/),
kept as downloaded in Assets/_Art/Source~/Car/1990s-station-wagon.glb.

What this does (Blender 5.3, background):
  - one mesh per material group: Car_Body (paint, head lamps, tail lamps as their own slots), Car_Glass, Car_Wheels;
    duplicated wheel materials merged, rim + hubcap one silver;
  - the head lamp and tail lamp faces of the body get their own material slots (same textures), so Unity can light
    them without lighting the paint (CarVisual);
  - turned so the front points along +Y (= Unity +Z after the usual export), origin on the ground in the middle;
  - textures for URP Lit: base colour, normal (OpenGL, as glTF), metallic-smoothness (R metal, A 1 - roughness),
    and an emission map for the lit lamps that covers only the lenses drawn in the base colour;
  - review pictures with the lamp faces painted bright.

usage: blender -b --factory-startup --python car_build.py -- <glb> <fbx out> <texture dir> <review dir>
Axes as item_build.py: Blender +Z up, +Y forward -> Unity +Y up, +Z forward (Unity x = -Blender x).
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

glb, fbx_path, tex_dir, review_dir = sys.argv[sys.argv.index("--") + 1:][:4]
os.makedirs(tex_dir, exist_ok=True)
os.makedirs(review_dir, exist_ok=True)
os.makedirs(os.path.dirname(fbx_path), exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)

PREFIX = "1990s-station-wagon"
objects = {o.name: o for o in bpy.context.scene.objects}
root = objects[PREFIX]
body = objects[PREFIX + "_body"]
glass = objects[PREFIX + "_windows"]
wheels = [objects[PREFIX + "_wheel_" + k] for k in ("fl", "fr", "rl", "rr")]

# Unparent with transforms kept, drop the empty, turn the car round (front -Y -> +Y) and bake it all into the meshes.
turn = Matrix.Rotation(math.pi, 4, "Z")
for o in [body, glass] + wheels:
    world = o.matrix_world.copy()
    o.parent = None
    o.matrix_world = turn @ world
bpy.data.objects.remove(root)
for o in [body, glass] + wheels:
    o.data.transform(o.matrix_world)
    o.matrix_world = Matrix.Identity(4)


def material(name, source):
    """A copy of `source` under our name (the FBX carries only names; Unity builds its own materials)."""
    m = source.copy()
    m.name = name
    return m


mats = {m.name: m for m in bpy.data.materials}
paint = mats[PREFIX + "_body_pbr"]
paint.name = "Car_Body"
head = material("Car_HeadLamp", paint)
tail = material("Car_TailLamp", paint)
mats[PREFIX + "_window_glass_x"].name = "Car_Glass"
silver = mats[PREFIX + "_rim_x"]
silver.name = "Car_Rim"
tire = mats[PREFIX + "_tire_x"]
tire.name = "Car_Tire"
trim = mats[PREFIX + "_trim_charcoal_x"]
trim.name = "Car_Trim"
merge = {}
for name, m in mats.items():
    for base, target in (("_rim_x", silver), ("_hubcap_x", silver), ("_tire_x", tire), ("_trim_charcoal_x", trim)):
        if (PREFIX + base) in name and m is not target:
            merge[m.name] = target

# Wheels: one object, materials deduplicated.
for w in wheels:
    for slot in w.material_slots:
        if slot.material and slot.material.name in merge:
            slot.material = merge[slot.material.name]
bpy.ops.object.select_all(action="DESELECT")
for w in wheels:
    w.select_set(True)
bpy.context.view_layer.objects.active = wheels[0]
bpy.ops.object.join()
wheel_obj = bpy.context.view_layer.objects.active
wheel_obj.name = "Car_Wheels"
wheel_obj.data.name = "Car_Wheels"
# Joining keeps one slot per source slot: fold slots that point at the same material.
bpy.ops.object.material_slot_remove_unused()
seen = {}
bm = bmesh.new()
bm.from_mesh(wheel_obj.data)
for f in bm.faces:
    m = wheel_obj.material_slots[f.material_index].material
    if m.name not in seen:
        seen[m.name] = len(seen)
    f.material_index = seen[m.name]
bm.to_mesh(wheel_obj.data)
bm.free()
order = sorted(seen, key=seen.get)
wheel_obj.data.materials.clear()
for name in order:
    wheel_obj.data.materials.append(bpy.data.materials[name])

body.name = body.data.name = "Car_Body"
glass.name = glass.data.name = "Car_Glass"

# ---- Lamp faces: by where they are and the colour of the texture under them. ----
image = None
for n in paint.node_tree.nodes:
    if n.type == "TEX_IMAGE" and n.image and n.image.colorspace_settings.name == "sRGB":
        image = n.image
W, H = image.size
pixels = np.array(image.pixels[:], dtype=np.float32).reshape(H, W, 4)

body.data.materials.append(head)
body.data.materials.append(tail)
HEAD, TAIL = len(body.data.materials) - 2, len(body.data.materials) - 1
bm = bmesh.new()
bm.from_mesh(body.data)
uv = bm.loops.layers.uv.active
lo = Vector((min(v.co.x for v in bm.verts), min(v.co.y for v in bm.verts), 0))
hi = Vector((max(v.co.x for v in bm.verts), max(v.co.y for v in bm.verts), max(v.co.z for v in bm.verts)))
stats = {"head": 0, "tail": 0}
# Area-weighted middle of each lamp, left and right, for the beams in Unity (CarSetup.HeadLamps / TailLamps).
middles = {}


def note(kind, f, c):
    key = (kind, "left" if c.x > 0 else "right")    # Blender +x = Unity -x = the car's left
    a = f.calc_area()
    s = middles.setdefault(key, [Vector((0, 0, 0)), 0.0, Vector((1e9, 1e9, 1e9)), Vector((-1e9, -1e9, -1e9))])
    s[0] += c * a
    s[1] += a
    for v in f.verts:
        s[2] = Vector((min(s[2].x, v.co.x), min(s[2].y, v.co.y), min(s[2].z, v.co.z)))
        s[3] = Vector((max(s[3].x, v.co.x), max(s[3].y, v.co.y), max(s[3].z, v.co.z)))
# Texel classes over the whole base colour (values as stored, sRGB). The champagne paint is warm (b well under r):
# the head lamp lenses are the cool and neutral whites, the projector centres yellow, the side markers amber;
# the tail lamps red.
_r, _g, _b = pixels[..., 0], pixels[..., 1], pixels[..., 2]
_lum = .2126 * _r + .7152 * _g + .0722 * _b
lens_white = (_lum > .45) & (_b - _r > -.06)
lens_yellow = (_r > .6) & (_g > .6) & (_r - _b > .3) & (np.abs(_r - _g) < .12)
lens_amber = (_r > .8) & (_r - _g > .15) & (_g - _b > -.1)
lens_head = lens_white | lens_yellow | lens_amber
lens_tail = (_r > .45) & (_r - _g > .2) & (_r - _b > .2)


def face_texels(f):
    """The texels under a face's UV triangles: [(y0, y1, x0, x1, inside)] (row = v * H, as `pixels`)."""
    pts = [(l[uv].uv.x * W, l[uv].uv.y * H) for l in f.loops]
    cover = []
    for k in range(1, len(pts) - 1):
        (ax, ay), (bx, by), (cx, cy) = pts[0], pts[k], pts[k + 1]
        x0, x1 = max(0, int(min(ax, bx, cx)) - 1), min(W, int(max(ax, bx, cx)) + 2)
        y0, y1 = max(0, int(min(ay, by, cy)) - 1), min(H, int(max(ay, by, cy)) + 2)
        d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if x0 >= x1 or y0 >= y1 or abs(d) < 1e-9:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5)
        w0 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / d
        w1 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / d
        cover.append((y0, y1, x0, x1, (w0 >= -.02) & (w1 >= -.02) & (1 - w0 - w1 >= -.02)))
    return cover


def lens_share(f, lens):
    """How much of the face's texture is lens; a face too small to cover a texel is read at its UV middle."""
    total = hits = 0
    for y0, y1, x0, x1, inside in face_texels(f):
        total += int(inside.sum())
        hits += int(lens[y0:y1, x0:x1][inside].sum())
    if total >= 3:
        return hits / total
    u = sum(l[uv].uv.x for l in f.loops) / len(f.loops)
    v = sum(l[uv].uv.y for l in f.loops) / len(f.loops)
    return float(lens[min(H - 1, max(0, int(v % 1.0 * H))), min(W - 1, max(0, int(u % 1.0 * W)))])


def patches(faces):
    """The faces grouped into patches that touch. Touching = a corner in the same place: the imported mesh is split
    at its UV seams, so its own edges do not link a lamp together."""
    def spot(v):
        return round(v.co.x, 4), round(v.co.y, 4), round(v.co.z, 4)
    at = {}
    for f in faces:
        for v in f.verts:
            at.setdefault(spot(v), []).append(f)
    left = set(faces)
    out = []
    while left:
        seed = left.pop()
        group, todo = [seed], [seed]
        while todo:
            for v in todo.pop().verts:
                for g in at[spot(v)]:
                    if g in left:
                        left.remove(g)
                        group.append(g)
                        todo.append(g)
        out.append(group)
    return out


# A lamp face: in the lamp's band of the car and at least a third lens. (Picking by the colour at the UV middle alone
# left a ragged edge: neighbouring faces over the same white lens fell either side of the line.) The front band has no
# side limit of its own: its faces are grouped into patches, and a patch is a head lamp when its middle lies off the
# middle of the car (|x| > .38), where the badge and the number plate are. (A cut by each face's own x left a dark
# wedge at the inner end of each lamp.)
front_band, rear_band = [], []
for f in bm.faces:
    c = f.calc_center_median()
    if c.y > hi.y - .32 and .38 < c.z < .95 and lens_share(f, lens_head) >= 1 / 3:
        front_band.append(f)
    elif c.y < lo.y + .35 and .45 < c.z < 1.3 and lens_share(f, lens_tail) >= 1 / 3:
        rear_band.append(f)
dropped = []
for group in patches(front_band):
    area = sum(f.calc_area() for f in group)
    mid = sum((f.calc_center_median() * f.calc_area() for f in group), Vector()) / max(area, 1e-9)
    if abs(mid.x) <= .38:
        dropped.append((len(group), tuple(round(v, 3) for v in mid)))
        continue
    print("== head patch", len(group), "faces, middle (Blender)", tuple(round(v, 3) for v in mid))
    for f in group:
        f.material_index = HEAD
        stats["head"] += 1
        note("head", f, f.calc_center_median())
print("== head patches left out (middle of the car):", len(dropped), "biggest", sorted(dropped, reverse=True)[:6])
for f in rear_band:
    f.material_index = TAIL
    stats["tail"] += 1
    note("tail", f, f.calc_center_median())

# What sits inside a head lamp without being lens-coloured: the projectors' rings and centres (tiny faces in warm grey
# and dull yellow). They stayed dark when the lamps were lit. Every patch of the other body faces that lies wholly
# inside a head lamp's box joins that lamp; the paint round a lamp hangs together with the rest of the body, so it is
# never wholly inside. The box reaches 8 cm further back, where the projectors sit.
lamp_boxes = []
for side in (1, -1):
    corners = [v.co for f in bm.faces if f.material_index == HEAD and f.calc_center_median().x * side > 0
               for v in f.verts]
    lamp_boxes.append((Vector((min(p.x for p in corners), min(p.y for p in corners) - .08, min(p.z for p in corners))),
                       Vector((max(p.x for p in corners), max(p.y for p in corners), max(p.z for p in corners)))))


def inside_lamp(f):
    c = f.calc_center_median()
    return any(a.x <= c.x <= b.x and a.y <= c.y <= b.y and a.z <= c.z <= b.z for a, b in lamp_boxes)


inner = []
for group in patches([f for f in bm.faces if f.material_index not in (HEAD, TAIL)]):
    if all(inside_lamp(f) for f in group):
        inner.append(len(group))
        for f in group:
            f.material_index = HEAD
            stats["head"] += 1
print("== inside the head lamps (projectors):", len(inner), "patches,", sum(inner), "faces, biggest", sorted(inner)[-6:])


def islands_of(faces):
    out = np.zeros((H, W), dtype=bool)
    for f in faces:
        for y0, y1, x0, x1, inside in face_texels(f):
            out[y0:y1, x0:x1] |= inside
    return out


def grow(mask, steps):
    for _ in range(steps):
        m = mask.copy()
        m[1:, :] |= mask[:-1, :]
        m[:-1, :] |= mask[1:, :]
        m[:, 1:] |= mask[:, :-1]
        m[:, :-1] |= mask[:, 1:]
        mask = m
    return mask


islands = {"head": islands_of([f for f in bm.faces if f.material_index == HEAD]),
           "tail": islands_of([f for f in bm.faces if f.material_index == TAIL])}
bm.to_mesh(body.data)
bm.free()
print("== lamp faces", stats, "body bounds", tuple(round(x, 3) for x in lo), tuple(round(x, 3) for x in hi))
for key in sorted(middles):
    total, area, mn, mx = middles[key]
    m = total / area
    # Unity axes: x = -Blender x, y = Blender z, z = Blender y.
    print("== lamp", key, "middle (Unity)", (round(-m.x, 3), round(m.z, 3), round(m.y, 3)),
          "front-most z", round(mx.y, 3), "rear-most z", round(mn.y, 3))

# Emission map for the lit lamps (CarVisual): only the texels under the lamp faces glow, so the light follows the lens
# drawn in the texture, not the edges of the faces. Head lamps: everything bright under them white (the lens, the
# projectors' rings and centres), the side markers amber; tail lamps: their own red. Unity multiplies it by each
# lamp's HDR colour.
near_head, near_tail = grow(islands["head"], 2), grow(islands["tail"], 2)
head_glow = near_head & (lens_head | (_lum > .45))
emission = np.zeros_like(pixels)
emission[..., 3] = 1.0
emission[head_glow] = (1.0, 1.0, 1.0, 1.0)
emission[near_head & lens_amber & ~lens_white & ~lens_yellow] = (1.0, .55, .15, 1.0)
red = near_tail & lens_tail
emission[red, :3] = pixels[red, :3]
# Soften the texel stairs a little (3 x 3 average).
soft = emission[..., :3].copy()
for dy in (-1, 0, 1):
    for dx in (-1, 0, 1):
        if dy or dx:
            soft += np.roll(np.roll(emission[..., :3], dy, 0), dx, 1)
emission[..., :3] = soft / 9.0
print("== emission texels head", int(head_glow.sum()), "tail", int(red.sum()))


# ---- Textures for URP Lit ----
def save(name, array, colour):
    h, w = array.shape[:2]
    out = bpy.data.images.new(name, w, h, alpha=True, float_buffer=False)
    out.colorspace_settings.name = "sRGB" if colour else "Non-Color"
    out.pixels.foreach_set(array.astype(np.float32).ravel())
    out.filepath_raw = os.path.join(tex_dir, name + ".png")
    out.file_format = "PNG"
    out.save()
    print("wrote", out.filepath_raw)


def node_image(mat, colorspace, contains=None):
    for n in mat.node_tree.nodes:
        if n.type == "TEX_IMAGE" and n.image and n.image.colorspace_settings.name == colorspace:
            if contains is None or contains in n.image.name:
                return n.image
    return None


def as_array(img):
    w, h = img.size
    return np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)


def save_review(name, array):
    h, w = array.shape[:2]
    out = bpy.data.images.new(name, w, h, alpha=True, float_buffer=False)
    out.colorspace_settings.name = "sRGB"
    out.pixels.foreach_set(array.astype(np.float32).ravel())
    out.filepath_raw = os.path.join(review_dir, name + ".png")
    out.file_format = "PNG"
    out.save()


# Review: what of the texture the lamp faces cover (magenta = outside them), and its commonest colours.
for kind, isl in islands.items():
    ys, xs = np.nonzero(isl)
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    crop = pixels[y0:y1, x0:x1].copy()
    crop[~isl[y0:y1, x0:x1]] = (1, 0, 1, 1)
    save_review("island_" + kind, crop)
    print("== island", kind, "pixels", int(isl.sum()), "box", (int(x0), int(y0), int(x1), int(y1)))
    keys = np.round(pixels[isl][:, :3] * 5) / 5
    uniq, counts = np.unique(keys, axis=0, return_counts=True)
    for o in np.argsort(-counts)[:12]:
        print("   ", kind, tuple(float(x) for x in uniq[o]), int(counts[o]))

save("Car_Body_BaseColor", pixels, True)
save("Car_Body_Emission", emission, True)
mr = as_array(node_image(paint, "Non-Color", "metallic"))
ms = np.zeros_like(mr)
ms[..., 0] = mr[..., 2]           # metal (glTF: blue)
ms[..., 1] = mr[..., 2]
ms[..., 2] = mr[..., 2]
ms[..., 3] = 1.0 - mr[..., 1]     # smoothness = 1 - roughness (glTF: green)
save("Car_Body_MetallicSmoothness", ms, False)
save("Car_Body_Normal", as_array(node_image(paint, "Non-Color", "normal")), False)
save("Car_Tire_BaseColor", as_array(node_image(tire, "sRGB")), True)
save("Car_Tire_Normal", as_array(node_image(tire, "Non-Color")), False)

# ---- FBX ----
bpy.ops.object.select_all(action="DESELECT")
for o in (body, glass, wheel_obj):
    o.select_set(True)
bpy.ops.export_scene.fbx(filepath=fbx_path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF",
                         use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP",
                         embed_textures=False, use_custom_props=False)
print("wrote", fbx_path)
tris = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in (body, glass, wheel_obj)}
print("== tris", tris, "total", sum(tris.values()))
print("== slots", {o.name: [s.material.name for s in o.material_slots] for o in (body, glass, wheel_obj)})

# ---- Review: lamp faces painted, front and rear close up ----
for m, colour in ((head, (1, .1, .8, 1)), (tail, (.1, 1, .2, 1))):
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    for link in list(bsdf.inputs["Base Color"].links):
        m.node_tree.links.remove(link)
    bsdf.inputs["Base Color"].default_value = colour
    bsdf.inputs["Emission Color"].default_value = colour
    bsdf.inputs["Emission Strength"].default_value = 2.0
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 1000, 700
world = bpy.data.worlds.new("Grey")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.52, 0.55, 1)
scene.world = world
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
scene.collection.objects.link(cam)
scene.camera = cam


def shoot(name, at, target, lens):
    cam.data.lens = lens
    cam.location = Vector(at)
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(review_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


shoot("lamps_front", (1.6, 6.2, 1.3), (0, 2.2, .65), 50)
shoot("lamps_rear", (-1.6, -6.2, 1.5), (0, -2.2, .8), 50)
shoot("car_34", (-4.5, 5.5, 2.2), (0, 0, .7), 35)
print("== done")
