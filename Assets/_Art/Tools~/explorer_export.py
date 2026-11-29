"""Explorers -> Unity (run after explorer_details.py; set up in Unity by Assets/_Art/Editor/ExplorerSetup.cs).

blender -b --factory-startup --python-exit-code 1 --python explorer_export.py -- <Explorers.blend> <models_dir> <textures_dir>

  <models_dir>/<Name>.fbx    one per explorer, nothing is saved back to the .blend:
      Armature                 the shared 66-bone skeleton, rest pose (arms down 60 degrees, relaxed fingers), scale 1;
                               the women's 0.965 is applied to bones and meshes
      Body                     everything (Tripo body + new hands [+ Kenta's cuffs, Yuka's magazine])
      Arms                     only the faces on the arm bones (upper arm to fingertips): the local player's first
                               person view shows this instead of Body
      Watch / Scrunchie / Glasses   own meshes where the person has them
    materials: M_Explorer_Body_<Name>, M_Explorer_Hands_<Name>, M_Explorer_Yuka_Magazine, M_Explorer_Watch_<Name>,
    M_Explorer_Scrunchie_Yuka, M_Explorer_Glasses_Frame / _Lens
  <textures_dir>/...         <Name>_Body.jpg (Tripo's own 4096 JPEG, bytes untouched) and the PNGs of the other materials

Axes: Unity (Bake Axis Conversion on) maps Blender (X, Y, Z) to (X, Z, Y). The explorers face Blender -Y, so they are
turned 180 degrees about Z first and land facing Unity +Z with their left on -X (the same turn as the ghost's export).
At most 4 bone weights per vertex, triangles only, sharp edges go out as split normals.
"""
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import explorer_rig as er  # noqa: E402

ARM = ("UpperArm", "LowerArm", "Hand", "Thumb", "Index", "Middle", "Ring", "Pinky")
EXTRA = {"_Watch": "Watch", "_Scrunchie": "Scrunchie", "_Glasses": "Glasses"}


def limit_weights(o, keep=4):
    """Top `keep` weights per vertex, normalised. Returns how many vertices lost a weight."""
    n = 0
    for v in o.data.vertices:
        gs = sorted(((g.weight, g.group) for g in v.groups if g.weight > 1e-5), reverse=True)
        cut = gs[:keep]
        s = sum(w for w, _ in cut)
        if len(gs) > keep:
            n += 1
        want = {g: w / s for w, g in cut} if s > 0 else {}
        for g in [g.group for g in v.groups]:
            if g not in want:
                o.vertex_groups[g].remove([v.index])
        for g, w in want.items():
            o.vertex_groups[g].add([v.index], w, "REPLACE")
    return n


def triangulate(o):
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    bm.to_mesh(o.data)
    bm.free()


def arms_copy(body):
    """The faces whose corners all ride mostly on arm bones, as a new object on the same rig."""
    o = body.copy()
    o.data = body.data.copy()
    bpy.context.scene.collection.objects.link(o)
    cols = {g.index for g in o.vertex_groups if any(k in g.name for k in ARM)}
    keep = [sum(g.weight for g in v.groups if g.group in cols) >= 0.5 for v in o.data.vertices]
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not all(keep[v.index] for v in f.verts)], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(o.data)
    bm.free()
    used = {p.material_index for p in o.data.polygons}
    for i in sorted(set(range(len(o.data.materials))) - used, reverse=True):      # e.g. Yuka's magazine
        o.data.materials.pop(index=i)
    return o


def export(src, models, textures):
    os.makedirs(models, exist_ok=True)
    os.makedirs(textures, exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=src)
    report, written = {}, set()
    for n in er.NAMES:
        rig = bpy.data.objects[n + "_Rig"]
        for pb in rig.pose.bones:
            pb.matrix_basis = Matrix.Identity(4)
        body = bpy.data.objects[n]
        extras = {EXTRA[o.name[len(n):]]: o for o in bpy.data.objects
                  if o.type == "MESH" and o.parent is rig and o.name[len(n):] in EXTRA}
        body.data.materials[0].name = "M_Explorer_Body_" + n
        info = {"weights_cut": {}, "tris": {}, "materials": {}}
        for o in [body] + list(extras.values()):
            triangulate(o)
        meshes = {"Body": body, "Arms": arms_copy(body), **extras}
        # everything into Unity's frame: at the origin, turned to face +Z there, the women's scale in the data
        M = Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Translation((0, 0, rig.location.z)) @ Matrix.Diagonal((*rig.scale, 1.0))
        rig.data = rig.data.copy()
        rig.data.transform(M)
        rig.matrix_world = Matrix.Identity(4)
        for name, o in meshes.items():
            o.data.transform(M)
            o.matrix_parent_inverse = Matrix.Identity(4)
            o.matrix_basis = Matrix.Identity(4)
            info["weights_cut"][name] = limit_weights(o)
            info["tris"][name] = len(o.data.polygons)
            info["materials"][name] = [m.name for m in o.data.materials]
            o.name = o.data.name = name
        rig.name = rig.data.name = "Armature"
        bpy.context.view_layer.update()
        zs = [v.co.z for v in body.data.vertices]
        info["height_m"] = round(max(zs), 3)
        info["soles_m"] = round(min(zs), 4)
        info["bones"] = len(rig.data.bones)
        for o in bpy.context.view_layer.objects:
            o.select_set(False)
        rig.select_set(True)
        for o in meshes.values():
            o.select_set(True)
        bpy.context.view_layer.objects.active = rig
        path = os.path.join(models, n + ".fbx")
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"},
                                 apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z",
                                 axis_up="Y", add_leaf_bones=False, bake_anim=False, mesh_smooth_type="OFF",
                                 use_mesh_modifiers=False, use_armature_deform_only=False, path_mode="STRIP",
                                 embed_textures=False)
        info["fbx_kb"] = os.path.getsize(path) // 1024
        # textures of this person's materials
        for o in meshes.values():
            for m in o.data.materials:
                for nd in (m.node_tree.nodes if m.use_nodes else ()):
                    if nd.type != "TEX_IMAGE" or nd.image is None or nd.image.packed_file is None:
                        continue
                    img = nd.image
                    fn = (n + "_Body.jpg") if img.name.endswith("_basecolor.jpg") else img.name + ".png"
                    if fn not in written:
                        with open(os.path.join(textures, fn), "wb") as f:
                            f.write(img.packed_file.data)
                        written.add(fn)
        for name, o in meshes.items():                              # free the names for the next person
            o.name = o.data.name = "%s_%s_done" % (n, name)
        rig.name = rig.data.name = n + "_Rig_done"
        report[n] = info
        print("export", n, json.dumps(info))
    report["textures"] = sorted(written)
    review = os.path.join(os.path.dirname(src), "review")           # not into Assets: Unity would import it
    os.makedirs(review, exist_ok=True)
    with open(os.path.join(review, "export_report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("textures", len(written), sorted(written))


if __name__ == "__main__":
    a = er.cli()
    export(*(os.path.abspath(x) for x in a[:3]))
