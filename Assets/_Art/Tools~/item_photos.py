"""Photos for 郁子的相框 (2026-12-01, Docs/HakoOnna_Originality_Rework.md 7.8 and 4.3). The user, 2026-12-01: no girl
in them, only the container. One old snapshot per container kind (the kind she is hiding in now), standing against
the wall of a tatami room, and one of the same corner with nothing in it (she is out hunting). Blender 5.3, headless:

  blender -b --factory-startup --python-exit-code 1 --python item_photos.py -- <project root> [State ...] [--test]

  Oshiire YofukuTansu Tansu ChaTansu GetaBako Nagamochi Tsuzura Komebitsu   that container (variant A), alone
  Hunt    the corner with nothing in it
Writes Assets/_Art/Source~/Items/photos/raw/<State>.png; item_photo_age.py turns them into old prints (and makes the
fogged Idle print from Hunt).

The containers are the game's own prefabs (unity_prefab.py: meshes and URP materials read from the project), scaled
by HouseBlockoutGenerator.FurnitureScale like in the house. The room uses the house materials (M_Plaster_Tsuchikabe,
MD_Tatami, MD_TatamiHeri, MD_WoodPost, MD_WoodTrimMid), the plaster's stains toned down: the house was lived in then.
Each container is framed on its own, so even the small ones read at a glance: the camera a little to the left of its
front at a photographer's height, moved in until the container fills about 62 % of the width or 74 % of the height.
A 1960s snapshot: 40 mm lens, a flash gun on the camera, daylight from a window on the left.
"""
import math
import os
import sys

import bpy
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import unity_prefab as UP  # noqa: E402

ARGS = sys.argv[sys.argv.index("--") + 1:]
ROOT = os.path.abspath(ARGS[0])
FLAGS = {a for a in ARGS[1:] if a.startswith("--")}
WANT = [a for a in ARGS[1:] if not a.startswith("--")]
ASSETS = os.path.join(ROOT, "Assets")
ART = os.path.join(ASSETS, "_Art")
OUT = os.path.join(ART, "Source~", "Items", "photos", "raw")
MATS = os.path.join(ART, "Materials")
KINDS = ["Oshiire", "YofukuTansu", "Tansu", "ChaTansu", "GetaBako", "Nagamochi", "Tsuzura", "Komebitsu"]
STATES = KINDS + ["Hunt"]
FS = 1.25                      # HouseBlockoutGenerator.FurnitureScale: containers in the house are 1.25x the prefab
RES = (1408, 960)              # the picture inside the print's white border (item_photo_age.py adds the border)
LENS = 40.0
POST_X = 1.2                   # posts either side of the container: the oshiire's 2.25 m opening fits between them
FILL = (0.62, 0.74)            # how much of the width / height the container may take
# camera a few degrees to the left of the container's front (0 = straight on); the oshiire is in the wall
ANGLE = {"Oshiire": 8.0, "YofukuTansu": 15.0}
EMPTY = (Vector((-0.75, -0.55, 0.0)), Vector((0.75, 0.0, 1.35)))   # what the Hunt shot frames: the bare corner
TEST = "--test" in FLAGS


def device(sc):
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        for dt in ("OPTIX", "CUDA", "HIP", "ONEAPI"):
            try:
                prefs.compute_device_type = dt
            except TypeError:
                continue
            prefs.get_devices()
            devs = [d for d in prefs.devices if d.type == dt]
            if devs:
                for d in prefs.devices:
                    d.use = d.type == dt
                sc.cycles.device = "GPU"
                print("cycles device:", dt)
                return
    except Exception as e:  # noqa
        print("GPU setup failed:", e)
    sc.cycles.device = "CPU"


def mat(rel, cache):
    return UP.load_material(os.path.join(MATS, rel), ASSETS, cache)


def tone_down(m, amount):
    """Mix a material's base colour toward its own average: fewer stains on the plaster."""
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.bl_idname == "ShaderNodeBsdfPrincipled")
    link = next((l for l in nt.links if l.to_socket == b.inputs["Base Color"]), None)
    img = next((n.image for n in nt.nodes if n.bl_idname == "ShaderNodeTexImage" and n.image), None)
    if link is None or img is None:
        return
    px = img.pixels[:]
    n = len(px) // 4
    step = max(1, n // 20000)
    avg = [sum(px[i * 4 + c] for i in range(0, n, step)) / len(range(0, n, step)) for c in range(3)]
    tint = (1.0, 1.0, 1.0)
    if link.from_node.bl_idname == "ShaderNodeMix" and not link.from_node.inputs[7].is_linked:
        tint = link.from_node.inputs[7].default_value[:3]
    flat = [(a ** 2.2) * t for a, t in zip(avg, tint)]          # the image values are sRGB, the shader linear
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.inputs["Factor"].default_value = amount
    nt.links.new(link.from_socket, mix.inputs[6])
    mix.inputs[7].default_value = (*flat, 1.0)
    nt.links.new(mix.outputs[2], b.inputs["Base Color"])


# ---------------------------------------------------------------- the room
def box(name, lo, hi, material, uv_m=1.0):
    """Axis-aligned box with metre UVs (1 UV unit = uv_m metres) on every face."""
    lo, hi = Vector(lo), Vector(hi)
    me = bpy.data.meshes.new(name)
    v = [(x, y, z) for z in (lo.z, hi.z) for y in (lo.y, hi.y) for x in (lo.x, hi.x)]
    f = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    me.from_pydata(v, [], f)
    uvl = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        n = p.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        a, b = [i for i in range(3) if i != ax]
        if ax == 1:            # faces along y: u = x, v = z
            a, b = 0, 2
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uvl.data[li].uv = (co[a] / uv_m, co[b] / uv_m)
    me.materials.append(material)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def build_room(cache):
    """A tatami room's wall in house metres, the container's place at x = 0: plaster between two posts, a nageshi
    over the kamoi line, a tatami floor."""
    plaster = mat("Placeholder/M_Plaster_Tsuchikabe.mat", cache)
    tone_down(plaster, 0.45)
    post = mat("Detail/MD_WoodPost.mat", cache)
    trim = mat("Detail/MD_WoodTrimMid.mat", cache)
    tatami = mat("Detail/MD_Tatami.mat", cache)
    heri = mat("Detail/MD_TatamiHeri.mat", cache)
    room = {"wall": [], "oshiire_wall": []}
    # the wall: whole, or with the opening the oshiire (2.25 x 2.25 m) sits in, flush with the plaster
    room["wall"].append(box("Wall", (-4.0, 0.0, 0.0), (4.0, 0.12, 3.2), plaster))
    ow, oh = 0.9 * 2 * FS, 1.8 * FS
    room["oshiire_wall"] += [box("Wall_L", (-4.0, 0.0, 0.0), (-ow / 2, 0.12, 3.2), plaster),
                             box("Wall_R", (ow / 2, 0.0, 0.0), (4.0, 0.12, 3.2), plaster),
                             box("Wall_T", (-ow / 2, 0.0, oh), (ow / 2, 0.12, 3.2), plaster)]
    # posts (12 cm x 1.25, standing 3 cm proud of the plaster) and the nageshi over the kamoi line
    for px in (-POST_X, POST_X):
        box("Post", (px - 0.075, -0.035, 0.0), (px + 0.075, 0.10, 3.2), post)
    box("Nageshi", (-4.0, -0.055, 2.275), (4.0, 0.0, 2.365), trim)
    box("Tatamiyose", (-4.0, -0.012, 0.0), (4.0, 0.0, 0.035), trim)
    # tatami: one row with the long sides along the wall, then rows across; 2.275 x 1.1375 m mats, heri 4 cm
    L, W = 1.82 * FS, 0.91 * FS
    mats = []
    for i in range(-3, 3):        # row along the wall
        mats.append(((0.35 + i * L, -W), (0.35 + (i + 1) * L, 0.0), "x"))
    for i in range(-5, 5):        # mats across, toward the camera
        for j in range(2):
            y1 = -W - j * L
            mats.append(((-0.2 + i * W, y1 - L), (-0.2 + (i + 1) * W, y1), "y"))
    for (ax0, ay0), (ax1, ay1), along in mats:
        box("Tatami", (ax0 + 0.004, ay0 + 0.004, -0.06), (ax1 - 0.004, ay1 - 0.004, 0.0), tatami, uv_m=0.9)
        h = 0.04
        if along == "x":
            for yy in (ay0, ay1 - h):
                box("Heri", (ax0, yy, -0.06), (ax1, yy + h, 0.003), heri, uv_m=0.25)
        else:
            for xx in (ax0, ax1 - h):
                box("Heri", (xx, ay0, -0.06), (xx + h, ay1, 0.003), heri, uv_m=0.25)
    return room


# ---------------------------------------------------------------- the containers
def load_boxes(cache):
    mc, out = {}, {}
    for k in KINDS:
        root, objs = UP.load_prefab(os.path.join(ART, "Prefabs", "Containers", "Container_%s_A.prefab" % k), ASSETS,
                                    name="Box_" + k, mesh_cache=mc, mat_cache=cache)
        bpy.context.view_layer.update()
        lo, hi = UP.bounds(objs)
        root.scale = (FS, FS, FS)
        if k == "Oshiire":    # built into the wall: its front flush with the plaster
            y = -FS * lo.y - 0.005
        else:                 # stands with its back to the wall
            y = -0.012 - FS * hi.y
        root.location = (0.0, y, 0.0)
        bpy.context.view_layer.update()
        lo, hi = UP.bounds(objs)
        out[k] = (root, objs, lo, hi)
        print("BOX %s size %s" % (k, tuple(round(c, 2) for c in (hi - lo))))
    return out


def show(objs, on):
    for o in objs:
        o.hide_render = not on
        o.hide_viewport = not on


# ---------------------------------------------------------------- camera and light
def frame(sc, cam, lo, hi, angle):
    """Put the camera a little to the left of the box's front at a photographer's height (lower for low boxes, so
    their lids show) and move it in until the box fills FILL of the picture, centred."""
    size = hi - lo
    height = min(1.65, max(1.05, 0.55 * size.z + 0.6))
    aim = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z + size.z * 0.46))
    d = Vector((-math.sin(math.radians(angle)), -math.cos(math.radians(angle)), 0.0))
    corners = [Vector((x, y, z)) for x in (lo.x, hi.x) for y in (lo.y, hi.y) for z in (lo.z, hi.z)]

    def place(dist, target):
        cam.location = Vector((aim.x, aim.y, 0.0)) + d * dist + Vector((0.0, 0.0, height))
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        bpy.context.view_layer.update()
        p = [world_to_camera_view(sc, cam, c) for c in corners]
        xs, ys = [q.x for q in p], [q.y for q in p]
        return max(xs) - min(xs), max(ys) - min(ys), (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2

    target = aim.copy()
    near, far = 0.6, 14.0
    for _ in range(36):
        mid = (near + far) / 2
        w, h, _cx, _cy = place(mid, target)
        if w > FILL[0] or h > FILL[1]:
            near = mid
        else:
            far = mid
    for _ in range(4):      # centre it: a hair below the middle, like a snapshot
        w, h, cx, cy = place(far, target)
        right = cam.matrix_world.to_3x3() @ Vector((1, 0, 0))
        up = cam.matrix_world.to_3x3() @ Vector((0, 1, 0))
        span = 2.0 * (target - cam.location).length * math.tan(cam.data.angle_x / 2)
        target = target + right * (cx - 0.5) * span + up * (cy - 0.47) * span * RES[1] / RES[0]
    w, h, cx, cy = place(far, target)
    return height, far, w, h


def camera_and_light(sc):
    cd = bpy.data.cameras.new("Cam")
    cd.lens = LENS
    cd.sensor_fit = "HORIZONTAL"
    cd.sensor_width = 36.0
    cd.clip_start, cd.clip_end = 0.05, 30.0
    cam = bpy.data.objects.new("Cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    # a flash gun on the camera's left: small and hard, it leaves a shadow edge on the wall right of the container
    fd = bpy.data.lights.new("Flash", "AREA")
    fd.size = 0.06
    fd.energy = 150.0
    fd.color = (1.0, 0.97, 0.93)
    fl = bpy.data.objects.new("Flash", fd)
    sc.collection.objects.link(fl)
    # daylight through a shoji on the left: broad and soft
    wd = bpy.data.lights.new("Window", "AREA")
    wd.shape = "RECTANGLE"
    wd.size, wd.size_y = 1.8, 1.4
    wd.energy = 110.0
    wd.color = (1.0, 0.98, 0.95)
    wl = bpy.data.objects.new("Window", wd)
    sc.collection.objects.link(wl)
    wl.location = (-3.3, -1.6, 1.35)
    wl.rotation_euler = Vector((1.0, 0.25, -0.05)).to_track_quat("-Z", "Y").to_euler()
    w = bpy.data.worlds.new("Room")
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.85, 0.82, 0.78, 1.0)
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.02
    sc.world = w
    return cam, fl


def flash_on(cam, fl, dist):
    """The flash follows the camera; its power follows the distance (a guide-number exposure)."""
    m = cam.matrix_world.to_3x3()
    fl.location = cam.location + m @ Vector((-0.18, 0.10, 0.0))
    fl.rotation_euler = cam.rotation_euler
    fl.data.energy = 150.0 * (dist / 3.0) ** 2


def setup():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    device(sc)
    sc.cycles.samples = 48 if TEST else 256
    sc.cycles.use_denoising = True
    sc.cycles.max_bounces = 6
    sc.render.resolution_x, sc.render.resolution_y = RES
    sc.render.resolution_percentage = 50 if TEST else 100
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_depth = "16"
    for vt in ("AgX", "Filmic", "Standard"):
        try:
            sc.view_settings.view_transform = vt
            break
        except TypeError:
            continue
    sc.view_settings.look = "None"
    sc.view_settings.exposure = -0.2
    return sc


def main():
    os.makedirs(OUT, exist_ok=True)
    sc = setup()
    cache = {}
    room = build_room(cache)
    boxes = load_boxes(cache)
    cam, fl = camera_and_light(sc)
    for st in WANT or STATES:
        for k, (_root, objs, _lo, _hi) in boxes.items():
            show(objs, k == st)
        show(room["wall"], st != "Oshiire")
        show(room["oshiire_wall"], st == "Oshiire")
        lo, hi = (boxes[st][2], boxes[st][3]) if st in boxes else EMPTY
        height, dist, w, h = frame(sc, cam, lo, hi, ANGLE.get(st, 20.0))
        flash_on(cam, fl, dist)
        print("FRAME %s camera %.2f m high, %.2f m away, fills %.2f x %.2f" % (st, height, dist, w, h))
        sc.render.filepath = os.path.join(OUT, st + ".png")
        bpy.ops.render.render(write_still=True)
        print("RENDERED", sc.render.filepath)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(OUT), "PhotoStudio.blend"), compress=True)


if __name__ == "__main__":
    main()
