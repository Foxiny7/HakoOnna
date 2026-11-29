"""One shared skeleton for the five explorers (art bible 6.1: the five share one rig, so body types stay close;
men about 1.72 m, women about 1.66 m, the same rig scaled).

blender -b --factory-startup --python-exit-code 1 --python explorer_rig.py -- analyze <glb_dir>
blender -b --factory-startup --python-exit-code 1 --python explorer_rig.py -- fit <glb_dir> Explorers_Fit.blend <review_dir>
then:  python -I explorer_sheets.py <review_dir> fit
next:  explorer_details.py (faces, glasses, cuffs, magazine) -> Explorers.blend

fit:
  1. imports the Tripo GLBs (vertices merged along the glTF seams), drops Tripo's helper Icosphere
  2. canonical skeleton = the five Tripo rigs, each normalised to the same ankle-to-eye span, averaged and mirrored
     left/right; men's eyes at EYE_M above the soles, women = the same skeleton scaled by 1.66 / 1.72
  3. every body is moved onto that skeleton with its own Tripo weights: per bone, the source bone is turned onto the
     canonical bone (no twist) and stretched along its axis to the canonical length; the head only moves, end bones
     (eyes, neck twist, finger and toe ends) follow their parent. The moved mesh becomes the new rest mesh, bound to
     the shared armature data "Explorer_Skeleton".
  4. soles put on the ground with the armature object's height (the skeleton itself stays identical)
  5. renders: Tripo proportions vs fitted at the same scale, each fitted body alone, a crouch with both arms forward
     (same pose on all five) from 3/4 and from the side; fit_report.json
"""
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

NAMES = ["Daisuke", "Miho", "Kenta", "Yuka", "Naoki"]
WOMEN = {"Miho", "Yuka"}
EYE_M = 1.605                # men's eye bone above the soles (~1.72 m tall); camera 1.58 m, keep within 4 cm
RATIO_W = 1.66 / 1.72        # women: the same skeleton scaled
RIGID = {"Head"}             # only moves
NEXT = {"Hips": "Spine", "UpperChest": "Neck", "Neck": "Head",
        "Left_Hand": "Left_MiddleProximal", "Right_Hand": "Right_MiddleProximal"}
SPACING = 0.85               # lineup spacing (m)
FRONT = dict(ortho=4.4, z=0.98, rx=1600, ry=760)
CROUCH_SPACING = 1.1


def cli():
    return sys.argv[sys.argv.index("--") + 1:]


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def load(path, merge):
    before = {o.name for o in bpy.data.objects}
    bpy.ops.import_scene.gltf(filepath=path, merge_vertices=merge)
    new = [o for o in bpy.data.objects if o.name not in before]
    arm = next(o for o in new if o.type == "ARMATURE")
    drop = [o.name for o in new if o.type == "MESH" and o.parent != arm
            and not any(m.type == "ARMATURE" for m in o.modifiers)]
    for nm in drop:
        bpy.data.objects.remove(bpy.data.objects[nm], do_unlink=True)
    new = [o for o in bpy.data.objects if o.name not in before]
    if arm.animation_data:
        arm.animation_data.action = None
    arm.data.pose_position = "REST"
    bpy.context.view_layer.update()
    return new, arm, [o for o in new if o.type == "MESH"]


def joints(arm):
    mw = arm.matrix_world
    return {b.name: (mw @ b.head_local, mw @ b.tail_local) for b in arm.data.bones}


def parent_map(arm):
    return {b.name: (b.parent.name if b.parent else None) for b in arm.data.bones}


def child_map(par):
    ch = {}
    for b, p in par.items():
        if p:
            ch.setdefault(p, []).append(b)
    return ch


def next_joint(b, ch):
    """The joint a bone points at (it is stretched towards it); None = end bone."""
    if b in RIGID:
        return None
    cs = ch.get(b, [])
    if b in NEXT:
        return NEXT[b] if NEXT[b] in cs else None
    return cs[0] if len(cs) == 1 else None


def mirror_name(b):
    if b.startswith("Left_"):
        return "Right_" + b[5:]
    if b.startswith("Right_"):
        return "Left_" + b[6:]
    return b


def frame_of(J):
    g = (J["Left_Foot"][0] + J["Right_Foot"][0]) / 2
    e = (J["Left_Eye"][0] + J["Right_Eye"][0]) / 2
    return g, e.z - g.z


def sole_z(meshes):
    return min((m.matrix_world @ v.co).z for m in meshes for v in m.data.vertices)


def top_z(meshes):
    return max((m.matrix_world @ v.co).z for m in meshes for v in m.data.vertices)


def topo(par):
    out, seen = [], set()

    def visit(b):
        if b in seen:
            return
        if par[b]:
            visit(par[b])
        seen.add(b)
        out.append(b)
    for b in par:
        visit(b)
    return out


# ------------------------------------------------------------------ analyze


def proportions(J, meshes):
    g, span = frame_of(J)

    def d(a, b):
        return (J[a][0] - J[b][0]).length / span

    def hz(a):
        return (J[a][0].z - g.z) / span

    ua = J["Left_LowerArm"][0] - J["Left_UpperArm"][0]
    return {
        "span_raw": span, "ankle_above_sole": (g.z - sole_z(meshes)) / span, "top_above_eye": (top_z(meshes) - g.z) / span - 1,
        "hips_h": hz("Hips"), "upleg_h": hz("Left_UpperLeg"), "thigh": d("Left_UpperLeg", "Left_LowerLeg"),
        "shin": d("Left_LowerLeg", "Left_Foot"), "torso": d("Hips", "Neck"), "neck_head": d("Neck", "Head"),
        "head_eye": hz("Left_Eye") - hz("Head"), "shoulder_w": d("Left_UpperArm", "Right_UpperArm"),
        "hip_w": d("Left_UpperLeg", "Right_UpperLeg"), "upperarm": d("Left_UpperArm", "Left_LowerArm"),
        "forearm": d("Left_LowerArm", "Left_Hand"), "hand": d("Left_Hand", "Left_MiddleProximal"),
        "foot": d("Left_Foot", "Left_Toes"), "arm_deg": math.degrees(ua.angle(Vector((0, 0, -1)))),
    }


def analyze(glb_dir):
    rows = {}
    for n in NAMES:
        reset()
        _, arm, meshes = load(os.path.join(glb_dir, n + ".glb"), False)
        rows[n] = proportions(joints(arm), meshes)
    keys = list(rows[NAMES[0]].keys())
    print("PROP %-17s" % "" + "".join("%9s" % n for n in NAMES) + "      mean   spread%")
    for k in keys:
        vals = [rows[n][k] for n in NAMES]
        m = sum(vals) / len(vals)
        sp = (max(vals) - min(vals)) / abs(m) * 100 if m else 0
        print("PROP %-17s" % k + "".join("%9.4f" % v for v in vals) + "%10.4f %8.1f" % (m, sp))


# ------------------------------------------------------------------ fit


def build_skeleton(canon, tails, par, ref_z):
    ad = bpy.data.armatures.new("Explorer_Skeleton")
    ao = bpy.data.objects.new("Explorer_Skeleton", ad)
    bpy.context.scene.collection.objects.link(ao)
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    bpy.context.view_layer.objects.active = ao
    ao.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    ch = child_map(par)
    order = topo(par)
    for b in order:
        eb = ad.edit_bones.new(b)
        eb.head = canon[b]
        nx = next_joint(b, ch)
        tail = canon[nx] if nx else canon[b] + tails[b]
        if (tail - canon[b]).length < 0.004:
            tail = canon[b] + Vector((0, 0, 0.02))
        eb.tail = tail
    for b in order:
        eb = ad.edit_bones[b]
        if par[b]:
            eb.parent = ad.edit_bones[par[b]]
        eb.use_connect = False
        if b in ref_z:
            eb.align_roll(ref_z[b])
    bpy.ops.object.mode_set(mode="OBJECT")
    ao.select_set(False)
    return ao


def bone_deforms(Js, Jt, par_s, ch_s, pins):
    """Per bone 4x4 in canonical space: source bone -> canonical bone, swing only, stretched along the bone.
    pins = {rigid bone: (source point, canonical point)} - the head is placed by its eyes, not by its joint."""
    D = {}
    for b in topo(par_s):
        hs, ht = Js[b], Jt[b]
        p = par_s[b]
        nx = next_joint(b, ch_s)
        ds = (Js[nx] - hs) if nx else None
        if b in RIGID or (p is None and not nx):
            src, tgt = pins.get(b, (hs, ht))
            D[b] = Matrix.Translation(tgt - src)
        elif nx and nx in Jt and ds.length > 1e-6:
            dt = Jt[nx] - ht
            q = ds.rotation_difference(dt)
            k = dt.length / ds.length
            u = ds.normalized()
            S = Matrix.Identity(3)
            for i in range(3):
                for j in range(3):
                    S[i][j] += (k - 1) * u[i] * u[j]
            D[b] = Matrix.Translation(ht) @ (q.to_matrix() @ S).to_4x4() @ Matrix.Translation(-hs)
        else:
            D[b] = D[p]
    return D


def deform(mesh, T, D):
    me = mesh.data
    n = len(me.vertices)
    co = np.empty(n * 3)
    me.vertices.foreach_get("co", co)
    co = co.reshape(n, 3)
    mw = np.array(mesh.matrix_world)
    tm = np.array(T)
    W = co @ mw[:3, :3].T + mw[:3, 3]
    P = W @ tm[:3, :3].T + tm[:3, 3]
    gname = {g.index: g.name for g in mesh.vertex_groups}
    idx, wts = {}, {}
    for v in me.vertices:
        for g in v.groups:
            if g.weight > 0:
                idx.setdefault(g.group, []).append(v.index)
                wts.setdefault(g.group, []).append(g.weight)
    acc, ws = np.zeros((n, 3)), np.zeros(n)
    for gi, ids in idx.items():
        name = gname[gi]
        if name not in D:
            continue
        M = np.array(D[name])
        ids = np.array(ids)
        w = np.array(wts[gi])
        acc[ids] += w[:, None] * (P[ids] @ M[:3, :3].T + M[:3, 3])
        ws[ids] += w
    out = P.copy()
    ok = ws > 1e-6
    out[ok] = acc[ok] / ws[ok][:, None]
    disp = np.linalg.norm(out - P, axis=1)
    return out, disp, P


def clear_custom_normals(obj):
    me = obj.data
    a = me.attributes.get("custom_normal")
    if a is not None:
        me.attributes.remove(a)
        return "attribute"
    if getattr(me, "has_custom_normals", False):
        with bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj],
                                       selected_editable_objects=[obj]):
            bpy.ops.mesh.customdata_custom_splitnormals_clear()
        return "operator"
    return "none"


def set_coords(obj, coords):
    me = obj.data
    me.vertices.foreach_set("co", coords.astype(np.float32).ravel())
    me.update()
    how = clear_custom_normals(obj)
    me.shade_smooth()
    return how


def rebind(mesh, arm_obj, coords):
    mesh.parent = None
    mesh.matrix_world = Matrix.Identity(4)
    how = set_coords(mesh, coords)
    for m in [m for m in mesh.modifiers if m.type == "ARMATURE"]:
        mesh.modifiers.remove(m)
    mesh.parent = arm_obj
    mesh.matrix_parent_inverse = Matrix.Identity(4)
    mesh.matrix_basis = Matrix.Identity(4)
    mod = mesh.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    return how


def parts(J):
    """Body measures from joint heads (canonical space, metres)."""
    def d(a, b):
        return (J[a] - J[b]).length
    sides = ("Left_", "Right_")
    hipmid = (J["Left_UpperLeg"] + J["Right_UpperLeg"]) / 2
    return {
        "leg": sum(d(s + "UpperLeg", s + "LowerLeg") + d(s + "LowerLeg", s + "Foot") for s in sides) / 2,
        "torso": (J["Neck"] - hipmid).length,
        "arm": sum(d(s + "UpperArm", s + "LowerArm") + d(s + "LowerArm", s + "Hand") for s in sides) / 2,
        "shoulder_w": d("Left_UpperArm", "Right_UpperArm"),
        "hip_w": d("Left_UpperLeg", "Right_UpperLeg"),
        "hip_h": hipmid.z,
    }


def fit(glb_dir, out_blend, review):
    reset()
    models = {}
    for n in NAMES:
        objs, arm, meshes = load(os.path.join(glb_dir, n + ".glb"), True)
        if len(meshes) != 1:
            raise RuntimeError("%s: %d skinned meshes" % (n, len(meshes)))
        J = joints(arm)
        par = parent_map(arm)
        ch = child_map(par)
        for b, cs in ch.items():
            if len(cs) > 1 and b not in NEXT and b not in RIGID:
                print("WARN", n, b, "has children", cs, "and no NEXT entry")
        g, span = frame_of(J)
        sh = J["Left_UpperArm"][0] - J["Right_UpperArm"][0]
        models[n] = dict(objs=objs, arm=arm, mesh=meshes[0], J=J, par=par, ch=ch, g=g, span=span,
                         a=(g.z - sole_z(meshes)) / span, yaw=math.degrees(math.atan2(sh.y, sh.x)), ref_z={
                             b.name: (arm.matrix_world.to_3x3() @ b.matrix_local.to_3x3()).col[2].normalized()
                             for b in arm.data.bones})
    union, par = [], {}
    for n in NAMES:
        for b, p in models[n]["par"].items():
            if b not in par:
                par[b] = p
                union.append(b)

    def nh(n, b):
        m = models[n]
        return (m["J"][b][0] - m["g"]) / m["span"]

    def nt(n, b):
        m = models[n]
        return (m["J"][b][1] - m["J"][b][0]) / m["span"]

    def avg(fn, b):
        pts = [fn(n, b) for n in NAMES if b in models[n]["J"]]
        mb = mirror_name(b)
        pts += [Vector((-p.x, p.y, p.z)) for p in (fn(n, mb) for n in NAMES if mb in models[n]["J"])]
        return sum(pts, Vector()) / len(pts)

    a_avg = sum(models[n]["a"] for n in NAMES) / len(NAMES)
    S = EYE_M / (1 + a_avg)
    lift = Vector((0, 0, a_avg * S))
    canon = {b: avg(nh, b) * S + lift for b in union}
    tails = {b: avg(nt, b) * S for b in union}
    ref = {}
    for n in NAMES:
        for b, z in models[n]["ref_z"].items():
            ref.setdefault(b, z)
    skel = build_skeleton(canon, tails, par, ref)
    skel.hide_render = True
    skel.hide_viewport = True
    report = {"eye_bone_m": EYE_M, "ankle_above_sole_avg_m": round(a_avg * S, 4), "ankle_to_eye_m": round(S, 4),
              "bones": len(union), "women_scale": round(RATIO_W, 4), "models": {}}
    scene = bpy.context.scene
    tripo, fitted, normals = [], [], set()
    for i, n in enumerate(NAMES):
        m = models[n]
        T = Matrix.Translation(lift) @ Matrix.Scale(S / m["span"], 4) @ Matrix.Translation(-m["g"])
        Js = {b: T @ p[0] for b, p in m["J"].items()}
        eye_s = (Js["Left_Eye"] + Js["Right_Eye"]) / 2
        eye_t = (canon["Left_Eye"] + canon["Right_Eye"]) / 2
        D = bone_deforms(Js, canon, m["par"], m["ch"], {"Head": (eye_s, eye_t)})
        head_shift = (eye_t - eye_s) - (canon["Head"] - Js["Head"])
        mesh = m["mesh"]
        coords, disp, P = deform(mesh, T, D)
        s = RATIO_W if n in WOMEN else 1.0
        x = i * SPACING
        bo = bpy.data.objects.new(n + "_Tripo", mesh.data.copy())
        scene.collection.objects.link(bo)
        normals.add(set_coords(bo, P))
        zb = float(P[:, 2].min())
        bo.scale = (s, s, s)
        bo.location = (x, 0, -zb * s)
        tripo.append(bo)
        ao = bpy.data.objects.new(n + "_Rig", skel.data)
        scene.collection.objects.link(ao)
        normals.add(rebind(mesh, ao, coords))
        for o in m["objs"]:
            if o != mesh:
                bpy.data.objects.remove(o, do_unlink=True)
        mesh.name = n
        mesh.data.name = n
        zmin, zmax = float(coords[:, 2].min()), float(coords[:, 2].max())
        ao.scale = (s, s, s)
        ao.location = (x, 0, -zmin * s)
        ao["eye_L"] = list(D["Head"] @ Js["Left_Eye"])      # this person's eyes, rig space (explorer_details.py)
        ao["eye_R"] = list(D["Head"] @ Js["Right_Eye"])
        ao["ground_offset"] = -zmin
        fitted.append(mesh)
        pb, pa = parts(Js), parts(canon)
        eye_after = D["Head"] @ eye_s
        report["models"][n] = {
            "scale_from_tripo": round(S / m["span"] * s, 4), "ground_offset_cm": round(-zmin * s * 100, 1),
            "eye_mesh_m": round((eye_after.z - zmin) * s, 3), "eye_bone_m": round((EYE_M - zmin) * s, 3),
            "head_vs_neck_joint_cm": round(head_shift.length * s * 100, 2),
            "top_m": round((zmax - zmin) * s, 3), "tripo_yaw_deg": round(m["yaw"], 2),
            "change_pct": {k: round((pa[k] / pb[k] - 1) * 100, 1) for k in ("leg", "torso", "arm", "shoulder_w", "hip_w")},
            "hip_joint_moved_cm": round((pa["hip_h"] - pb["hip_h"]) * s * 100, 1),
            "moved_max_cm": round(float(disp.max()) * 100 * s, 2),
            "moved_p95_cm": round(float(np.percentile(disp, 95)) * 100 * s, 2),
            "moved_mean_cm": round(float(disp.mean()) * 100 * s, 2),
            "verts": len(mesh.data.vertices), "tris": sum(len(p.vertices) - 2 for p in mesh.data.polygons)}
        print("fit", n, json.dumps(report["models"][n], ensure_ascii=False))
    print("custom normals cleared via", normals)
    for d in list(bpy.data.objects):
        if d.type == "EMPTY":
            bpy.data.objects.remove(d, do_unlink=True)
    bpy.context.view_layer.update()
    os.makedirs(review, exist_ok=True)
    render_review(review, report, tripo, fitted)
    for i, n in enumerate(NAMES):
        ao = bpy.data.objects[n + "_Rig"]
        for pb in ao.pose.bones:
            pb.matrix_basis = Matrix.Identity(4)
        ao.location.x = i * SPACING
    for o in fitted:
        o.hide_render = False
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    with open(os.path.join(review, "fit_report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("saved", out_blend)


# ------------------------------------------------------------------ test pose and renders


def aim_pose(ao, spec, hips_offset):
    """Swing-only FK in armature space: spec = {bone: wanted direction of bone -> next joint}."""
    bones = ao.data.bones
    par = {b.name: (b.parent.name if b.parent else None) for b in bones}
    ch = child_map(par)
    R, P = {}, {}
    for b in topo(par):
        bone = bones[b]
        p = par[b]
        if p is None:
            racc, head = Matrix.Identity(3).to_quaternion(), bone.head_local + hips_offset
        else:
            racc = R[p]
            head = P[p] + racc @ (bone.head_local - bones[p].head_local)
        if b in spec:
            nx = next_joint(b, ch)
            d_rest = (bones[nx].head_local - bone.head_local) if nx else (bone.tail_local - bone.head_local)
            racc = (racc @ d_rest).rotation_difference(spec[b]) @ racc
        R[b], P[b] = racc, head
        ao.pose.bones[b].matrix = (Matrix.Translation(head) @ racc.to_matrix().to_4x4()
                                   @ bone.matrix_local.to_3x3().to_4x4())
        bpy.context.view_layer.update()


def crouch_spec(ao):
    bones = ao.data.bones

    def v(x, y, z):
        return Vector((x, y, z)).normalized()

    spec = {"Spine": v(0, -0.32, 0.95), "Chest": v(0, -0.30, 0.95), "UpperChest": v(0, -0.15, 0.99),
            "Neck": v(0, -0.05, 1.0)}
    for side, sx in (("Left_", 1), ("Right_", -1)):
        spec[side + "UpperLeg"] = v(0.12 * sx, -0.93, -0.35)
        spec[side + "LowerLeg"] = v(0.04 * sx, 0.32, -0.95)
        spec[side + "Foot"] = (bones[side + "Toes"].head_local - bones[side + "Foot"].head_local).normalized()
        spec[side + "UpperArm"] = v(0.18 * sx, -0.80, -0.57)
        spec[side + "LowerArm"] = v(-0.06 * sx, -0.97, 0.12)
        spec[side + "Hand"] = v(-0.04 * sx, -0.97, 0.05)
    L1 = (bones["Left_LowerLeg"].head_local - bones["Left_UpperLeg"].head_local).length
    L2 = (bones["Left_Foot"].head_local - bones["Left_LowerLeg"].head_local).length
    ankle = bones["Left_Foot"].head_local
    off = ankle - bones["Left_UpperLeg"].head_local - spec["Left_UpperLeg"] * L1 - spec["Left_LowerLeg"] * L2
    off.x = 0
    return spec, off


def setup_render():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sh = sc.display.shading
    sh.light = "STUDIO"
    sh.color_type = "TEXTURE"
    sh.show_cavity = True
    sh.cavity_type = "BOTH"
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"
    sc.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.new("W")
    w.color = (0.28, 0.28, 0.30)
    sc.world = w
    for mat in bpy.data.materials:
        if mat.use_nodes:
            for nd in mat.node_tree.nodes:
                if nd.type == "TEX_IMAGE" and any(l.to_socket.name == "Base Color" for s in nd.outputs for l in s.links):
                    mat.node_tree.nodes.active = nd


def camera(loc, target, ortho=None, lens=50):
    cd = bpy.data.cameras.new("C")
    if ortho:
        cd.type, cd.ortho_scale = "ORTHO", ortho
    else:
        cd.lens = lens
    cd.clip_start, cd.clip_end = 0.01, 80
    co = bpy.data.objects.new("C", cd)
    bpy.context.scene.collection.objects.link(co)
    co.location = loc
    co.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    return co


def shoot(cam, path, rx, ry):
    sc = bpy.context.scene
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = rx, ry
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)


def only(visible):
    keep = {o.name for o in visible}
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.hide_render = o.name not in keep


def render_review(review, report, tripo, fitted):
    setup_render()
    cx = SPACING * (len(NAMES) - 1) / 2
    ppm = FRONT["rx"] / FRONT["ortho"]
    report["columns_px"] = [round(FRONT["rx"] / 2 + (i * SPACING - cx) * ppm) for i in range(len(NAMES))]

    def front():
        return camera((cx, -15, FRONT["z"]), (cx, 0, FRONT["z"]), ortho=FRONT["ortho"])

    only(tripo)
    shoot(front(), os.path.join(review, "fit_before.png"), FRONT["rx"], FRONT["ry"])
    only(fitted)
    shoot(front(), os.path.join(review, "fit_after.png"), FRONT["rx"], FRONT["ry"])
    for i, n in enumerate(NAMES):
        x = i * SPACING
        only([fitted[i]])
        shoot(camera((x, -15, 0.9), (x, 0, 0.9), ortho=1.9), os.path.join(review, "fit_%s_front.png" % n), 540, 1080)
        shoot(camera((x + 15, 0, 0.9), (x, 0, 0.9), ortho=1.9), os.path.join(review, "fit_%s_side.png" % n), 540, 1080)
    for o in tripo:
        bpy.data.objects.remove(o, do_unlink=True)
    for i, n in enumerate(NAMES):
        ao = bpy.data.objects[n + "_Rig"]
        ao.location.x = i * CROUCH_SPACING
        spec, off = crouch_spec(ao)
        aim_pose(ao, spec, off)
    only(fitted)
    c2 = CROUCH_SPACING * (len(NAMES) - 1) / 2
    shoot(camera((c2 - 1.6, -6.6, 1.6), (c2, -0.25, 0.55), lens=38), os.path.join(review, "fit_crouch_34.png"), 1800, 600)
    for i, n in enumerate(NAMES):
        x = i * CROUCH_SPACING
        only([fitted[i]])
        shoot(camera((x + 15, -0.3, 0.62), (x, -0.3, 0.62), ortho=1.9),
              os.path.join(review, "fit_crouch_side_%s.png" % n), 360, 420)


def main():
    a = cli()
    if a[0] == "analyze":
        analyze(os.path.abspath(a[1]))
    elif a[0] == "fit":
        fit(os.path.abspath(a[1]), os.path.abspath(a[2]), os.path.abspath(a[3]))


if __name__ == "__main__":
    main()
