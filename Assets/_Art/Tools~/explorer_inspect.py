"""Inspect and render the Tripo explorer exports (GLB) for review.

blender -b --factory-startup --python-exit-code 1 --python explorer_inspect.py -- <glb_dir> <out_dir> [Name ...]

Per <Name>.glb:
  report.json entry: GLB header (extensions, images), size, faces, islands, bones, textures, skin weights
  <Name>_front/_left/_back/_right.png   full body, orthographic; left/right = the character's own side
  <Name>_head_front.png, <Name>_head_34.png
  <Name>_hand_L.png, <Name>_hand_R.png   sleeve, wrist and back of the hand
lineup_raw.png   all models side by side as exported (same scale)
lineup_norm.png  scaled to the art bible heights (men 1.72 m, women 1.66 m) by eye height
"""
import json
import math
import os
import struct
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

NAMES = ["Daisuke", "Miho", "Kenta", "Yuka", "Naoki"]
HEIGHT = {"Daisuke": 1.72, "Kenta": 1.72, "Naoki": 1.72, "Miho": 1.66, "Yuka": 1.66}
UP = Vector((0, 0, 1))


def cli():
    a = sys.argv[sys.argv.index("--") + 1:]
    return os.path.abspath(a[0]), os.path.abspath(a[1]), (a[2:] or NAMES)


# ------------------------------------------------------------------ GLB header


def glb_header(path):
    with open(path, "rb") as f:
        magic, version, length = struct.unpack("<4sII", f.read(12))
        clen, ctype = struct.unpack("<II", f.read(8))
        js = json.loads(f.read(clen).decode("utf-8"))
    imgs = []
    for im in js.get("images", []):
        bv = js["bufferViews"][im["bufferView"]] if "bufferView" in im else None
        imgs.append({"name": im.get("name"), "mime": im.get("mimeType"), "bytes": bv["byteLength"] if bv else None})
    return {
        "bytes": os.path.getsize(path),
        "generator": js.get("asset", {}).get("generator"),
        "extensionsUsed": js.get("extensionsUsed", []),
        "meshes": len(js.get("meshes", [])),
        "materials": [m.get("name") for m in js.get("materials", [])],
        "images": imgs,
        "skins": [len(s.get("joints", [])) for s in js.get("skins", [])],
        "animations": [a.get("name") for a in js.get("animations", [])],
    }


# ------------------------------------------------------------------ scene


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def import_glb(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    objs = [o for o in bpy.data.objects if o not in before]
    arms = [o for o in objs if o.type == "ARMATURE"]
    arm = arms[0] if arms else None
    # rigged Tripo exports carry an unskinned 2 m "Icosphere" next to the body: drop meshes the rig does not drive
    helpers = [o.name for o in objs if arm and o.type == "MESH" and o.parent != arm
               and not any(m.type == "ARMATURE" for m in o.modifiers)]
    keep = [o.name for o in objs if o.name not in helpers]
    for nm in helpers:
        bpy.data.objects.remove(bpy.data.objects[nm], do_unlink=True)
    import_glb.helpers = helpers
    objs = [bpy.data.objects[nm] for nm in keep]
    meshes = [o for o in objs if o.type == "MESH"]
    if arm:
        if arm.animation_data:
            arm.animation_data.action = None
        arm.data.pose_position = "REST"
    bpy.context.view_layer.update()
    return objs, arm, meshes


def find_bone(arm, side, keys, avoid=()):
    """First bone (in key priority order) whose name has the side marker and the key."""
    if not arm:
        return None
    s = side.lower()
    names = [(b, b.name.lower().replace(" ", "_").replace("-", "_")) for b in arm.data.bones]
    for k in keys:
        for b, n in names:
            if side:
                tagged = (s in n) or n.startswith(s[0] + "_") or n.endswith("_" + s[0]) or n.endswith("." + s[0])
                if not tagged:
                    continue
            if k in n and not any(x in n for x in avoid):
                return b
    return None


def bone_head(arm, b):
    return arm.matrix_world @ b.head_local if b else None


def world_verts(meshes):
    pts = []
    for o in meshes:
        mw = o.matrix_world
        pts.extend(mw @ v.co for v in o.data.vertices)
    return pts


def bbox(pts):
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def frame(arm):
    """(facing, left) unit vectors in the ground plane, from the shoulder bones; glTF default otherwise."""
    ls = find_bone(arm, "left", ["upperarm", "upper_arm", "shoulder", "arm"], avoid=("fore", "lower"))
    rs = find_bone(arm, "right", ["upperarm", "upper_arm", "shoulder", "arm"], avoid=("fore", "lower"))
    if ls and rs:
        lv = bone_head(arm, ls) - bone_head(arm, rs)
        lv.z = 0
        if lv.length > 1e-4:
            lv.normalize()
            return lv.cross(UP).normalized(), lv, "bones"
    return Vector((0, -1, 0)), Vector((1, 0, 0)), "default"


# ------------------------------------------------------------------ stats


def islands(meshes):
    out = []
    for o in meshes:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bm.verts.ensure_lookup_table()
        seen = [False] * len(bm.verts)
        mw = o.matrix_world
        for v in bm.verts:
            if seen[v.index]:
                continue
            stack, comp = [v], []
            seen[v.index] = True
            while stack:
                x = stack.pop()
                comp.append(mw @ x.co)
                for e in x.link_edges:
                    y = e.other_vert(x)
                    if not seen[y.index]:
                        seen[y.index] = True
                        stack.append(y)
            lo, hi = bbox(comp)
            out.append({"verts": len(comp), "center": [round(c, 3) for c in (lo + hi) / 2],
                        "size": [round(c, 3) for c in hi - lo]})
        bm.free()
    out.sort(key=lambda i: -i["verts"])
    return out


def mesh_stats(meshes):
    st = {"objects": [o.name for o in meshes], "verts": 0, "faces": 0, "tris": 0, "quads": 0, "ngons": 0,
          "uv_layers": [len(o.data.uv_layers) for o in meshes], "shape_keys": []}
    for o in meshes:
        me = o.data
        st["verts"] += len(me.vertices)
        st["faces"] += len(me.polygons)
        for p in me.polygons:
            n = len(p.vertices)
            st["tris"] += n - 2
            st["quads"] += n == 4
            st["ngons"] += n > 4
        if me.shape_keys:
            st["shape_keys"] += [k.name for k in me.shape_keys.key_blocks]
    isl = islands(meshes)
    st["islands"] = len(isl)
    st["largest_islands"] = isl[:14]
    return st


def material_info(meshes):
    out, seen = [], set()
    for o in meshes:
        for slot in o.material_slots:
            m = slot.material
            if not m or m.name in seen:
                continue
            seen.add(m.name)
            info = {"name": m.name, "images": []}
            base = None
            if m.use_nodes:
                for n in m.node_tree.nodes:
                    if n.type == "TEX_IMAGE" and n.image:
                        to = sorted({"%s@%s" % (l.to_socket.name, l.to_node.bl_idname) for s in n.outputs for l in s.links})
                        info["images"].append({"image": n.image.name, "size": list(n.image.size),
                                               "format": n.image.file_format, "to": to})
                        if any(t.startswith("Base Color@") for t in to):
                            base = n
                if base:   # workbench TEXTURE mode shows the active image node, glTF leaves another one active
                    m.node_tree.nodes.active = base
            out.append(info)
    return out


def skin_info(meshes):
    maxinf, zero, total, hist = 0, 0, 0, {}
    for o in meshes:
        for v in o.data.vertices:
            n = sum(1 for g in v.groups if g.weight > 1e-4)
            maxinf = max(maxinf, n)
            hist[n] = hist.get(n, 0) + 1
            total += 1
            zero += n == 0
    return {"verts": total, "unweighted": zero, "max_influences": maxinf, "influence_hist": hist}


def measures(arm, meshes, facing, left):
    pts = world_verts(meshes)
    lo, hi = bbox(pts)
    m = {"bbox_lo": [round(c, 4) for c in lo], "bbox_hi": [round(c, 4) for c in hi],
         "height": round(hi.z - lo.z, 4), "width_lr": None, "depth_fb": None}
    lr = [p.dot(left) for p in pts]
    fb = [p.dot(facing) for p in pts]
    m["width_lr"] = round(max(lr) - min(lr), 4)
    m["depth_fb"] = round(max(fb) - min(fb), 4)
    if arm:
        def z(side, keys, avoid=()):
            b = find_bone(arm, side, keys, avoid)
            return (b.name, round(bone_head(arm, b).z - lo.z, 4)) if b else None
        m["head_bone"] = z("", ["head"], avoid=("top", "end", "hair"))
        m["neck_bone"] = z("", ["neck"])
        m["eye_L"] = z("left", ["eye"])
        m["eye_R"] = z("right", ["eye"])
        m["hips_bone"] = z("", ["hips", "pelvis", "hip"])
        ua = find_bone(arm, "left", ["upperarm", "upper_arm", "shoulder", "arm"], avoid=("fore", "lower"))
        fa = find_bone(arm, "left", ["forearm", "lowerarm", "lower_arm", "elbow"])
        if ua and fa:
            d = bone_head(arm, fa) - bone_head(arm, ua)
            m["arm_angle_from_down_deg"] = round(math.degrees(d.angle(Vector((0, 0, -1)))), 1)
    return m, lo, hi


def eye_height(arm, lo, hi):
    if arm:
        es = [find_bone(arm, s, ["eye"]) for s in ("left", "right")]
        es = [e for e in es if e]
        if es:
            return sum(bone_head(arm, e).z for e in es) / len(es) - lo.z
        hb = find_bone(arm, "", ["head"], avoid=("top", "end", "hair"))
        if hb:
            return bone_head(arm, hb).z - lo.z + 0.07
    return (hi.z - lo.z) * 0.935


# ------------------------------------------------------------------ rendering


def setup_render():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sh = sc.display.shading
    sh.light = "STUDIO"
    sh.color_type = "TEXTURE"
    sh.show_cavity = True
    sh.cavity_type = "BOTH"
    sh.show_backface_culling = False
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"
    sc.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.new("W")
    w.color = (0.28, 0.28, 0.30)
    sc.world = w


def camera(loc, target, ortho=None, lens=50):
    cd = bpy.data.cameras.new("C")
    if ortho:
        cd.type = "ORTHO"
        cd.ortho_scale = ortho
    else:
        cd.lens = lens
    cd.clip_start, cd.clip_end = 0.01, 60
    co = bpy.data.objects.new("C", cd)
    bpy.context.scene.collection.objects.link(co)
    co.location = loc
    co.rotation_euler = (target - loc).to_track_quat("-Z", "Y").to_euler()
    return co


def shoot(cam, path, rx, ry):
    sc = bpy.context.scene
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = rx, ry
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)


def render_model(name, out, arm, meshes, facing, left, lo, hi):
    c = (lo + hi) / 2
    h = hi.z - lo.z
    for tag, d in (("front", facing), ("left", left), ("back", -facing), ("right", -left)):
        shoot(camera(c + d * 6.0, c, ortho=h * 1.08), os.path.join(out, "%s_%s.png" % (name, tag)), 540, 1080)
    # head: vertices above the neck
    nb = find_bone(arm, "", ["neck"]) if arm else None
    nz = bone_head(arm, nb).z if nb else lo.z + h * 0.82
    head = [p for p in world_verts(meshes) if p.z > nz - 0.02]
    hlo, hhi = bbox(head)
    hc = (hlo + hhi) / 2
    hs = max(hhi.z - hlo.z, (hhi - hlo).length * 0.75) * 1.25
    shoot(camera(hc + facing * 3.0, hc, ortho=hs), os.path.join(out, "%s_head_front.png" % name), 540, 540)
    q = (facing * math.cos(math.radians(35)) + left * math.sin(math.radians(35))).normalized()
    shoot(camera(hc + q * 3.0, hc, ortho=hs), os.path.join(out, "%s_head_34.png" % name), 540, 540)
    # hands: from above and outside, looking at the middle of the forearm
    for side, tag in (("left", "L"), ("right", "R")):
        hb = find_bone(arm, side, ["hand", "wrist"]) if arm else None
        fb = find_bone(arm, side, ["forearm", "lowerarm", "lower_arm", "elbow"]) if arm else None
        if not hb:
            continue
        hp = bone_head(arm, hb)
        tgt = (hp + bone_head(arm, fb)) / 2 if fb else hp
        out_dir = left if side == "left" else -left
        loc = tgt + out_dir * 0.30 + UP * 0.42 + facing * 0.22
        shoot(camera(loc, tgt, lens=40), os.path.join(out, "%s_hand_%s.png" % (name, tag)), 540, 540)


def lineup(glb_dir, out, names, normalize):
    reset()
    setup_render()
    x, tops = 0.0, 0.0
    placed = []
    for n in names:
        objs, arm, meshes = import_glb(os.path.join(glb_dir, n + ".glb"))
        facing, left, _ = frame(arm)
        lo, hi = bbox(world_verts(meshes))
        s = HEIGHT[n] * 0.935 / eye_height(arm, lo, hi) if normalize else 1.0
        # turn to face -Y, scale, stand on z=0, step along +X
        roots = [o for o in objs if o.parent is None]
        ang = math.atan2(facing.x, -facing.y)
        for o in roots:
            o.matrix_world = (
                Matrix.Translation((x, 0, -lo.z * s))
                @ Matrix.Rotation(-ang, 4, "Z")
                @ Matrix.Scale(s, 4)
                @ Matrix.Translation((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, 0))
                @ o.matrix_world)
        bpy.context.view_layer.update()
        lo2, hi2 = bbox(world_verts(meshes))
        tops = max(tops, hi2.z)
        placed.append((n, hi2.z))
        x += 0.85
    c = Vector(((x - 0.85) / 2, 0, tops / 2))
    shoot(camera(c + Vector((0, -12, 0)), c, ortho=max(tops * 1.12, x * 1.02)),
          os.path.join(out, "lineup_%s.png" % ("norm" if normalize else "raw")), 1600, 900)
    return [(n, round(t, 3)) for n, t in placed]


def main():
    glb_dir, out, names = cli()
    os.makedirs(out, exist_ok=True)
    report = {}
    for n in names:
        path = os.path.join(glb_dir, n + ".glb")
        r = {"glb": glb_header(path)}
        reset()
        setup_render()
        objs, arm, meshes = import_glb(path)
        facing, left, how = frame(arm)
        r["facing"] = [round(c, 3) for c in facing]
        r["left"] = [round(c, 3) for c in left]
        r["frame_from"] = how
        r["objects"] = [(o.name, o.type, o.parent.name if o.parent else None) for o in objs]
        r["removed_helpers"] = import_glb.helpers
        r["mesh"] = mesh_stats(meshes)
        r["materials"] = material_info(meshes)
        r["skin"] = skin_info(meshes)
        r["armature"] = None if not arm else {
            "bones": len(arm.data.bones), "names": [b.name for b in arm.data.bones],
            "roots": [b.name for b in arm.data.bones if not b.parent],
            "obj_scale": [round(c, 4) for c in arm.matrix_world.to_scale()]}
        r["measure"], lo, hi = measures(arm, meshes, facing, left)
        r["eye_height"] = round(eye_height(arm, lo, hi), 4)
        render_model(n, out, arm, meshes, facing, left, lo, hi)
        report[n] = r
        print("done", n, r["measure"]["height"], r["mesh"]["faces"], r["armature"] and r["armature"]["bones"])
    report["_lineup_raw_tops"] = lineup(glb_dir, out, names, False)
    report["_lineup_norm_tops"] = lineup(glb_dir, out, names, True)
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("report", os.path.join(out, "report.json"))


if __name__ == "__main__":
    main()
