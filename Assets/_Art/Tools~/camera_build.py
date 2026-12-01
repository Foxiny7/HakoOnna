"""
Miho's film camera, held in the main menu only (UI proposal 10.7; user 2026-11-30, "都按推荐": find a CC0 camera,
add a small flash unit). Source: Poly Haven "Camera 01" by Rajil Jose Macatangay, CC0, https://polyhaven.com/a/Camera_01;
the 1K glTF kept as downloaded in Assets/_Art/Import~/r10_camera (not in git).

What this does (Blender 5.3, background):
  - drops the strap; the camera decimated to about 3k triangles (15 cm wide, seen from metres away);
  - material slots Camera_Body and Camera_Lens (their own textures), Camera_Glass and Camera_Leather (flat colours
    in Unity), and a small flash unit on the accessory shoe built here: Camera_FlashBody and Camera_FlashWindow
    (the window lights up when it fires: FilmCameraVisual);
  - turned so the lens points along +Y (= Unity +Z), origin in the middle of the body;
  - empties for the hands, the eye and the flash: Eyepiece, Grip_A / Grip_B (the two ends of the body), Flash;
  - textures for URP Lit at 512 px: base colour (with the ambient occlusion multiplied in) and metallic-smoothness;
  - review pictures with the empties marked.

usage: blender -b --factory-startup --python camera_build.py -- <gltf> <fbx out> <texture dir> <review dir>
Axes as car_build.py / item_build.py: Blender +Z up, +Y forward -> Unity +Y up, +Z forward.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

# Absolute: Blender saves images with a relative path against the (unsaved) .blend, not the working directory.
gltf, fbx_path, tex_dir, review_dir = map(os.path.abspath, sys.argv[sys.argv.index("--") + 1:][:4])
for d in (tex_dir, review_dir, os.path.dirname(fbx_path)):
    os.makedirs(d, exist_ok=True)

SIZE = 512             # texture size
TRIS = 3000            # about this many triangles after decimating (the flash adds a few dozen)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=gltf)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
strap = next(o for o in meshes if "strap" in o.name.lower())
cam = next(o for o in meshes if o is not strap)
bpy.data.objects.remove(strap)
for o in list(bpy.context.scene.objects):
    if o is not cam and o.type != "MESH":
        bpy.data.objects.remove(o)

# Bake the transform into the mesh, then turn the lens from -Y to +Y.
world = cam.matrix_world.copy()
cam.parent = None
cam.data.transform(world)
cam.matrix_world = Matrix.Identity(4)
cam.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
cam.name = cam.data.name = "Camera_Film"


# ---- Textures (taken before the materials are renamed) ----
def node_image(mat, colorspace, contains=None):
    for n in mat.node_tree.nodes:
        if n.type == "TEX_IMAGE" and n.image and n.image.colorspace_settings.name == colorspace:
            if contains is None or contains in n.image.name.lower():
                return n.image
    return None


def sized(img):
    """The image's pixels at SIZE x SIZE (rows bottom up, as Blender keeps them), as stored (sRGB stays sRGB)."""
    im = img.copy()
    if tuple(im.size) != (SIZE, SIZE):
        im.scale(SIZE, SIZE)
    return np.array(im.pixels[:], dtype=np.float32).reshape(SIZE, SIZE, 4)


def save(name, array, colour):
    out = bpy.data.images.new(name, SIZE, SIZE, alpha=True, float_buffer=False)
    out.colorspace_settings.name = "sRGB" if colour else "Non-Color"
    out.pixels.foreach_set(np.clip(array, 0, 1).astype(np.float32).ravel())
    out.filepath_raw = os.path.join(tex_dir, name + ".png")
    out.file_format = "PNG"
    out.save()
    print("wrote", out.filepath_raw)


slots = {s.material.name: i for i, s in enumerate(cam.material_slots)}
print("== source slots", slots)
names = {"Camera_01_body": "Camera_Body", "Camera_01_lens_body": "Camera_Lens",
         "Camera_01_lens": "Camera_Glass", "Camera_01_strap": "Camera_Leather"}
for src, dst in (("Camera_01_body", "Camera_Body"), ("Camera_01_lens_body", "Camera_Lens")):
    m = cam.material_slots[slots[src]].material
    base, arm = node_image(m, "sRGB"), node_image(m, "Non-Color", "metallic")
    b, a = sized(base), sized(arm)
    ao = a[..., 0:1]
    b[..., :3] *= .45 + .55 * ao             # the occlusion baked into the colour (Unity gets no AO map)
    b[..., 3] = 1.0
    save(dst + "_BaseColor", b, True)
    ms = np.empty_like(a)
    ms[..., 0] = ms[..., 1] = ms[..., 2] = a[..., 2]   # metal (glTF: blue)
    ms[..., 3] = 1.0 - a[..., 1]                        # smoothness = 1 - roughness (glTF: green)
    save(dst + "_MetallicSmoothness", ms, False)
for src, dst in names.items():
    cam.material_slots[slots[src]].material.name = dst

# ---- Decimate ----
before = sum(len(p.vertices) - 2 for p in cam.data.polygons)
mod = cam.modifiers.new("Decimate", "DECIMATE")
mod.decimate_type = "COLLAPSE"
mod.ratio = min(1.0, TRIS / before)
mod.use_collapse_triangulate = True
bpy.context.view_layer.objects.active = cam
bpy.ops.object.modifier_apply(modifier=mod.name)
after = sum(len(p.vertices) - 2 for p in cam.data.polygons)
print("== triangles", before, "->", after)
# The imported custom normals do not survive the decimation: smooth by angle instead.
bpy.ops.object.select_all(action="DESELECT")
cam.select_set(True)
try:
    bpy.ops.mesh.customdata_custom_splitnormals_clear()
except RuntimeError as e:
    print("== no custom normals to clear:", e)
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(40))

# ---- Origin: the middle of the body ----
mesh = cam.data
body_slot = slots["Camera_01_body"]
glass_slot = slots["Camera_01_lens"]
bv = {v for p in mesh.polygons if p.material_index == body_slot for v in p.vertices}
pts = np.array([mesh.vertices[i].co[:] for i in bv])
lo, hi = pts.min(axis=0), pts.max(axis=0)
centre = Vector(((lo + hi) / 2).tolist())
mesh.transform(Matrix.Translation(-centre))
lo, hi = lo - np.array(centre[:]), hi - np.array(centre[:])
print("== body box", tuple(round(float(c), 4) for c in lo), tuple(round(float(c), 4) for c in hi))
all_pts = np.array([v.co[:] for v in mesh.vertices])
print("== whole box", tuple(round(float(c), 4) for c in all_pts.min(axis=0)), tuple(round(float(c), 4) for c in all_pts.max(axis=0)))

# The eyepiece: the glass at the back of the body (the viewfinder window seen from behind).
back = [mesh.vertices[v].co.copy() for p in mesh.polygons if p.material_index == glass_slot
        for v in p.vertices if mesh.vertices[v].co.y < lo[1] + .006]
if back:
    eyepiece = sum(back, Vector()) / len(back)
    print("== eyepiece glass", len(back), "verts at", tuple(round(c, 4) for c in eyepiece))
else:
    eyepiece = Vector((lo[0] * .55, lo[1], hi[2] * .6))
    print("== no glass at the back: eyepiece guessed at", tuple(round(c, 4) for c in eyepiece))

# The lens axis (for the flash and the review): the middle of the lens barrel's front ring.
lens_slot = slots["Camera_01_lens_body"]
lv = np.array([mesh.vertices[v].co[:] for p in mesh.polygons if p.material_index == lens_slot for v in p.vertices])
lens_x = float((lv[:, 0].min() + lv[:, 0].max()) / 2)
lens_z = float((lv[:, 2].min() + lv[:, 2].max()) / 2)
lens_front = float(lv[:, 1].max())
print("== lens axis x", round(lens_x, 4), "z", round(lens_z, 4), "front y", round(lens_front, 4))

# ---- The flash on the accessory shoe, above the lens ----
fx = lens_x
near = all_pts[(np.abs(all_pts[:, 0] - fx) < .016) & (np.abs(all_pts[:, 1]) < .012)]
top = float(near[:, 2].max()) if len(near) else float(hi[2])
print("== top plate under the flash at z", round(top, 4))
for nm in ("Camera_FlashBody", "Camera_FlashWindow"):
    if nm not in bpy.data.materials:
        bpy.data.materials.new(nm)
    cam.data.materials.append(bpy.data.materials[nm])
flash_body = len(cam.material_slots) - 2
flash_window = len(cam.material_slots) - 1

bm = bmesh.new()
bm.from_mesh(mesh)


def box(x0, x1, y0, y1, z0, z1, slot):
    r = bmesh.ops.create_cube(bm, size=1.0)
    vs = r["verts"]
    bmesh.ops.scale(bm, vec=(x1 - x0, y1 - y0, z1 - z0), verts=vs)
    bmesh.ops.translate(bm, vec=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), verts=vs)
    faces = {f for v in vs for f in v.link_faces}
    for f in faces:
        f.material_index = slot
        f.smooth = False
    return faces


# A small clip-on flash of the time: 4.4 cm wide, 3.6 cm tall over the shoe.
box(fx - .010, fx + .010, -.008, .008, top - .001, top + .003, flash_body)            # the foot in the shoe
box(fx - .019, fx + .019, -.011, .011, top + .003, top + .018, flash_body)            # battery body
head = box(fx - .022, fx + .022, -.012, .014, top + .018, top + .036, flash_body)     # the head
front = max(head, key=lambda f: f.calc_center_median().y)
bmesh.ops.inset_region(bm, faces=[front], thickness=.003, depth=-.0008)
front.material_index = flash_window
window = Vector((fx, .014 - .0008, top + .027))
bm.to_mesh(mesh)
bm.free()
mesh.update()

# ---- Empties ----
mid_z = float((lo[2] + hi[2]) / 2)
anchors = {
    "Eyepiece": eyepiece,
    "Grip_A": Vector((float(lo[0]), 0.0, mid_z)),
    "Grip_B": Vector((float(hi[0]), 0.0, mid_z)),
    "Flash": window,
    "Lens": Vector((lens_x, lens_front, lens_z)),
}
empties = []
for nm, at in anchors.items():
    e = bpy.data.objects.new(nm, None)
    e.empty_display_size = .01
    e.location = at
    bpy.context.scene.collection.objects.link(e)
    e.parent = cam
    empties.append(e)
    print("== anchor", nm, tuple(round(c, 4) for c in at))

# ---- FBX ----
bpy.ops.object.select_all(action="DESELECT")
cam.select_set(True)
for e in empties:
    e.select_set(True)
bpy.ops.export_scene.fbx(filepath=fbx_path, use_selection=True, object_types={"MESH", "EMPTY"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF",
                         use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP",
                         embed_textures=False, use_custom_props=False)
print("wrote", fbx_path)
print("== triangles", sum(len(p.vertices) - 2 for p in mesh.polygons))
print("== slots", [s.material.name for s in cam.material_slots])

# ---- Review: flat colours per slot, the anchors as little spheres ----
review = {"Camera_Body": (.12, .12, .13), "Camera_Lens": (.55, .55, .58), "Camera_Glass": (.1, .3, .6),
          "Camera_Leather": (.35, .2, .1), "Camera_FlashBody": (.08, .08, .08), "Camera_FlashWindow": (1, 1, .9)}
for s in cam.material_slots:
    m = s.material
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF") or m.node_tree.nodes.new("ShaderNodeBsdfPrincipled")
    out = next((n for n in m.node_tree.nodes if n.type == "OUTPUT_MATERIAL"), None) or m.node_tree.nodes.new("ShaderNodeOutputMaterial")
    m.node_tree.links.new(bsdf.outputs[0], out.inputs[0])
    for link in list(bsdf.inputs["Base Color"].links):
        m.node_tree.links.remove(link)
    bsdf.inputs["Base Color"].default_value = (*review.get(m.name, (1, 0, 1)), 1)
for nm, at in anchors.items():
    bpy.ops.mesh.primitive_uv_sphere_add(radius=.004, location=at)
    dot = bpy.context.active_object
    mat = bpy.data.materials.new("dot_" + nm)
    mat.diffuse_color = (1, .1, .1, 1) if nm != "Eyepiece" else (.1, 1, .2, 1)
    dot.data.materials.append(mat)
scene = bpy.context.scene
scene.render.engine = "BLENDER_WORKBENCH"
scene.display.shading.light = "STUDIO"
scene.display.shading.color_type = "MATERIAL"
scene.render.resolution_x, scene.render.resolution_y = 900, 640
shot = bpy.data.objects.new("Shot", bpy.data.cameras.new("Shot"))
scene.collection.objects.link(shot)
scene.camera = shot


def shoot(name, at, lens=50):
    shot.data.lens = lens
    shot.location = Vector(at)
    shot.rotation_euler = (Vector((0, .01, .01)) - shot.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(review_dir, name + ".png")
    bpy.ops.render.render(write_still=True)


shoot("camera_front", (.22, .42, .16))
shoot("camera_back", (-.25, -.4, .18))
shoot("camera_top", (.02, .05, .5))
print("== done")
