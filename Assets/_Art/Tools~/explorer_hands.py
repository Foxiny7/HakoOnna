"""Detailed hands for the explorers (first person shows them up close).

Source: Blender Studio "Human Base Meshes" bundle v1.4.1 (CC0), the realistic male / female bodies: their hands are
sculpted down to nails, knuckles and tendons on multires level 3. Kept in Assets/_Art/Import~/r7_hands (not committed).

blender -b --factory-startup --disable-autoexec --python-exit-code 1 --python explorer_hands.py -- probe <bundle.blend> <out_dir>
    joints found on both hands, drawn on the level-1 mesh (check before building)
blender ... explorer_hands.py -- build <bundle.blend> <Explorers_Fit.blend> <Explorers_Hands.blend> <review_dir> <textures_dir>
    explorer_details.py then reads Explorers_Hands.blend

  mesh     multires level 1 of the left hand, cut 4.5 cm above the wrist and tucked inside each sleeve; the right hand is its mirror
  detail   level 3 baked to a tangent-space normal map per gender (Cycles, selected to active); the colour is each
           person's own skin tone, sampled from the Tripo hand before it is removed
  joints   digits = the five most persistent height maxima along the hand; joints at anatomical fractions of each
           digit's centre line. The shared skeleton's finger bones move to the male hand's joints; the female hand
           is fitted to the same bones
  weights  Blender's automatic (bone heat) weights on the shared skeleton, mirrored for the right hand
"""
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import explorer_rig as er  # noqa: E402
import explorer_details as ed  # noqa: E402

REPLACED = ("Daisuke", "Naoki", "Yuka")     # their Tripo watch / wrist scrunchie is removed; explorer_details.py makes new ones
PROUD_BEADS, BEADS_VERTS = 0.0155, 300   # a wrist cover prouder (median, m) or bigger than this is chunky beads, not a
# band: measured 2026-11-28 on the MakeHuman wrist - watches 10.6 / 14.4 mm (102-130 verts), hair tie 8.6, beads 16.6 (492)
BARE_WRIST = {"Daisuke": 0.036, "Naoki": 0.036, "Yuka": 0.019}   # left sleeve ends this far above the wrist joint, so
#                                 the new watch / scrunchie (explorer_wrist.py) has room between the hem and the hand
MALE = dict(thick=1.13, length=0.95, palm_w=1.07, palm_t=1.05)     # men's hands from the slender sculpt
BODIES = {"male": "GEO-body_male_realistic", "female": "GEO-body_female_realistic"}
FINGERS = ("Index", "Middle", "Ring", "Pinky")
CUT = 0.09                        # forearm kept above the wrist (m, source scale)


def append_bodies(bundle):
    with bpy.data.libraries.load(bundle, link=False) as (src, dst):
        dst.objects = [n for n in src.objects if n in BODIES.values()]
    for o in dst.objects:
        bpy.context.scene.collection.objects.link(o)
        o.hide_viewport = False
    bpy.context.view_layer.update()
    return {g: bpy.data.objects[n] for g, n in BODIES.items()}


def level_mesh(o, lv):
    m = o.modifiers[0]
    m.levels = lv
    m.render_levels = lv
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), depsgraph=dg)
    me.transform(o.matrix_world)
    return me


def pca(X):
    c = X.mean(0)
    w, v = np.linalg.eigh(np.cov((X - c).T))
    return c, v[:, ::-1].T, w[::-1]                     # axes by falling variance


def measure(P, e0, e1):
    """Frame, hand vertices and joints. The wrist crease is put where anatomy has it: the middle finger's free
    length is 0.44 of the hand length (the thinnest-slab guess slides up a slender forearm)."""
    h = hand_frame(P)
    ds = digits(P, e0, e1, hand_mask(P, e0, e1, h), h)
    mid = max(ds, key=lambda d: (P[d["tip"]] - h["wrist"]) @ h["u"])
    V = centre_line(P[mid["verts"]], P[mid["tip"]])[1][-1]
    h = hand_frame(P, -V / 0.44)
    mask = hand_mask(P, e0, e1, h)
    J, info = find_joints(P, e0, e1, mask, h)
    return h, mask, J, info


def hand_frame(P, t_wrist=None):
    """Left hand (+x): tip of the longest finger, arm axis u (towards the tip), wrist centre, dorsal normal n."""
    tip = P[int(np.argmax(P[:, 0]))]
    near = P[np.linalg.norm(P - tip, axis=1) < 0.28]
    c, ax, _ = pca(near)
    u = ax[0] if (tip - c) @ ax[0] > 0 else -ax[0]
    for _ in range(2):                                   # the true tip is the furthest point along the arm
        t = (P - c) @ u
        r = np.linalg.norm((P - c) - np.outer(t, u), axis=1)
        arm = (r < 0.12) & (t > ((tip - c) @ u) - 0.30)
        tip = P[np.nonzero(arm)[0][int(np.argmax(t[arm]))]]
        near = P[arm & (t > (tip - c) @ u - 0.28)]
        c, ax, _ = pca(near)
        u = ax[0] if (tip - c) @ ax[0] > 0 else -ax[0]
    t = (P - tip) @ u
    r_ax = np.linalg.norm((P - tip) - np.outer(t, u), axis=1)
    arm = r_ax < 0.12
    slabs = []
    for t0 in np.arange(-0.12, -0.261, -0.004):          # from the palm up the arm
        m = arm & (np.abs(t - t0) < 0.004)
        if m.sum() >= 8:
            cc = P[m].mean(0)
            slabs.append((np.linalg.norm(P[m] - cc, axis=1).mean(), t0, cc))
    if t_wrist is None:                                  # first guess: the thinnest slab
        best = min(slabs, key=lambda s: s[0])
    else:
        best = min(slabs, key=lambda s: abs(s[1] - t_wrist))
    _, t_w, cw = best
    palm = arm & (t > t_w + 0.01) & (t < t_w + 0.085)
    _, ax, _ = pca(P[palm])
    n = ax[2] - u * (ax[2] @ u)
    n /= np.linalg.norm(n)
    if n[0] < 0:
        n = -n                                           # back of the hand: away from the body
    return dict(tip=tip, u=u, n=n, w=np.cross(u, n), wrist=cw, t_w=t_w, t=t, arm=arm, wrist_r=best[0])


def digits(P, e0, e1, region, h):
    """The five digits by persistence of the height (distance along the hand) on the mesh graph."""
    tt = (P - h["wrist"]) @ h["u"]
    idx = np.nonzero(region)[0]
    order = idx[np.argsort(-tt[idx])]
    nbr = {}
    both = region[e0] & region[e1]
    for a, b in zip(e0[both].tolist(), e1[both].tolist()):
        nbr.setdefault(a, []).append(b)
    parent, top, web, died = {}, {}, {}, {}

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    for v in order.tolist():
        parent[v] = v
        top[v] = v
        for b in nbr.get(v, ()):
            if b not in parent:
                continue
            ra, rb = find(v), find(b)
            if ra == rb:
                continue
            hi, lo = (ra, rb) if tt[top[ra]] >= tt[top[rb]] else (rb, ra)
            if tt[top[lo]] - tt[v] > 0.02:               # two real digits meet here: a web
                died[top[lo]] = tt[v]
                web[top[hi]] = max(web.get(top[hi], -1.0), tt[v])
            parent[lo] = hi
    tips = sorted(died, key=lambda k: died[k] - tt[k])[:4]      # most persistent
    survivor = top[find(order[0])]
    out = []
    for tip in tips + [survivor]:
        lvl = max(died.get(tip, -1.0), web.get(tip, -1.0))      # its highest web with a neighbour
        comp, stack = {tip}, [tip]
        while stack:
            a = stack.pop()
            for b in nbr.get(a, ()):
                if b not in comp and tt[b] > lvl + 0.001:
                    comp.add(b)
                    stack.append(b)
        out.append(dict(tip=tip, web=lvl, verts=np.array(sorted(comp))))
    return out


def centre_line(X, tip):
    c, ax, _ = pca(X)
    a = ax[0] if (tip - c) @ ax[0] > 0 else -ax[0]
    s = (X - c) @ a
    pts = []
    for s0 in np.arange(s.min() + 0.002, s.max(), 0.004):
        m = np.abs(s - s0) < 0.003
        if m.sum() >= 4:
            pts.append(X[m].mean(0))
    pts.append(tip - a * 0.002)
    pts = np.array(pts)
    seg = np.linalg.norm(np.diff(pts, axis=0), axis=1)
    return pts, np.concatenate([[0], np.cumsum(seg)])


def along(pts, acc, d):
    if d <= 0:
        d0 = pts[min(3, len(pts) - 1)] - pts[0]
        return pts[0] + d0 / np.linalg.norm(d0) * d      # extend back into the palm along the first phalanx
    d = min(d, acc[-1])
    i = int(np.searchsorted(acc, d, side="right")) - 1
    i = min(i, len(pts) - 2)
    f = (d - acc[i]) / max(acc[i + 1] - acc[i], 1e-9)
    return pts[i] * (1 - f) + pts[i + 1] * f


def find_joints(P, e0, e1, region, h):
    ds = digits(P, e0, e1, region, h)
    thumb = min(ds, key=lambda d: d["web"])
    fingers = [d for d in ds if d is not thumb]
    side = np.sign((P[thumb["tip"]] - h["wrist"]) @ h["w"])              # which way the thumb is
    fingers.sort(key=lambda d: -side * ((P[d["tip"]] - h["wrist"]) @ h["w"]))
    H = (h["tip"] - h["wrist"]) @ h["u"]
    k = H / 0.19
    J = {"Hand_Wrist": h["wrist"]}
    info = {"hand_length_cm": round(H * 100, 1), "thumb_side": float(side)}
    for name, d in zip(FINGERS, fingers):
        pts, acc = centre_line(P[d["verts"]], P[d["tip"]])
        V = acc[-1]
        L = 1.22 * V                                     # knuckle joint lies 0.22 V behind the web
        J[name + "Proximal"] = along(pts, acc, -0.22 * V)
        J[name + "Intermediate"] = along(pts, acc, 0.47 * L - 0.22 * V)
        J[name + "Distal"] = along(pts, acc, 0.75 * L - 0.22 * V)
        J[name + "DistalEnd"] = P[d["tip"]].copy()
        info[name] = {"free_length_cm": round(V * 100, 1), "web_cm": round(d["web"] * 100, 1), "verts": len(d["verts"])}
    pts, acc = centre_line(P[thumb["verts"]], P[thumb["tip"]])
    V = acc[-1]
    L = 1.10 * V
    J["ThumbIntermediate"] = along(pts, acc, -0.10 * V)                  # MCP
    J["ThumbDistal"] = along(pts, acc, 0.53 * L - 0.10 * V)              # IP
    J["ThumbDistalEnd"] = P[thumb["tip"]].copy()
    J["ThumbProximal"] = h["wrist"] + h["u"] * 0.015 * k + h["w"] * side * 0.022 * k - h["n"] * 0.004 * k   # CMC
    info["Thumb"] = {"free_length_cm": round(V * 100, 1), "web_cm": round(thumb["web"] * 100, 1), "verts": len(thumb["verts"])}
    return J, info


def hand_mask(P, e0, e1, h):
    """Vertices of the hand and CUT of forearm, connected to the fingertip."""
    m = h["arm"] & (h["t"] > h["t_w"] - CUT)
    tip_i = int(np.argmin(np.linalg.norm(P - h["tip"], axis=1)))
    for comp in ed.components(m, e0, e1):
        if tip_i in set(comp.tolist()):
            out = np.zeros(len(P), bool)
            out[comp] = True
            return out
    raise RuntimeError("fingertip not in the hand region")


def marker(p, r, name):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=10, v_segments=6, radius=r)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.location = p
    return o


def sub_object(name, me, mask):
    """New object with only the faces whose vertices are all in the mask."""
    m2 = me.copy()
    bm = bmesh.new()
    bm.from_mesh(m2)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not mask[v.index]], context="VERTS")
    bm.to_mesh(m2)
    bm.free()
    o = bpy.data.objects.new(name, m2)
    bpy.context.scene.collection.objects.link(o)
    return o


def probe(bundle, out):
    er.reset()
    os.makedirs(out, exist_ok=True)
    bodies = append_bodies(bundle)
    er.setup_render()
    sh = bpy.context.scene.display.shading
    sh.color_type = "SINGLE"
    sh.single_color = (0.78, 0.76, 0.73)
    sh.show_xray = False
    rep = {}
    for g, body in bodies.items():
        me = level_mesh(body, 1)
        P = ed.coords(me)
        e0, e1 = ed.edges(me)
        h, mask, J, info = measure(P, e0, e1)
        info.update(verts=int(mask.sum()), wrist_radius_mm=round(h["wrist_r"] * 1000, 1),
                    uv_layers=[u.name for u in me.uv_layers], attrs=[a.name for a in me.attributes][:20])
        rep[g] = info
        print("HAND", g, json.dumps(info))
        o = sub_object("Hand_" + g, me, mask)
        marks = [marker(Vector(p), 0.0035, "J_%s_%s" % (g, k)) for k, p in J.items()]
        c = Vector(h["wrist"] + h["u"] * 0.09)
        u, n, w = Vector(h["u"]), Vector(h["n"]), Vector(h["w"])
        sh.show_xray = True
        sh.xray_alpha = 0.45
        for nm, d in (("back", n), ("palm", -n), ("side", w * info["thumb_side"])):
            for ob in bpy.data.objects:
                ob.hide_render = ob is not o and ob not in marks
            cam = er.camera(c + d * 0.8, c, lens=85)
            er.shoot(cam, os.path.join(out, "joints_%s_%s.png" % (g, nm)), 600, 760)
        sh.show_xray = False
    json.dump(rep, open(os.path.join(out, "hands_probe.json"), "w"), indent=1)


# ------------------------------------------------------------------ build


def select_only(objs, active):
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active


def source_hand(body, g):
    """Low (level 1, triangles, UVs fitted to 0-1) and high (level 3) hand objects in source space, plus joints."""
    me = level_mesh(body, 1)
    P = ed.coords(me)
    e0, e1 = ed.edges(me)
    h, mask, J, info = measure(P, e0, e1)
    low = sub_object("HandLow_" + g, me, mask)
    bpy.data.meshes.remove(me)
    bm = bmesh.new()
    bm.from_mesh(low.data)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    uvl = bm.loops.layers.uv.active
    uv = np.array([lp[uvl].uv[:] for f in bm.faces for lp in f.loops])
    lo, span = uv.min(0), (uv.max(0) - uv.min(0)).max()
    for f in bm.faces:
        f.smooth = True
        for lp in f.loops:
            q = (np.array(lp[uvl].uv[:]) - lo) / span * 0.96 + 0.02
            lp[uvl].uv = (float(q[0]), float(q[1]))
    bm.to_mesh(low.data)
    bm.free()
    mh = level_mesh(body, 3)
    Ph = ed.coords(mh)
    t = (Ph - h["tip"]) @ h["u"]
    r = np.linalg.norm((Ph - h["tip"]) - np.outer(t, h["u"]), axis=1)
    high = sub_object("HandHigh_" + g, mh, (r < 0.125) & (t > h["t_w"] - CUT - 0.01))
    bpy.data.meshes.remove(mh)
    high.data.shade_smooth()
    info["masks"] = skin_masks(high, h, J, info["thumb_side"])
    info["low_tris"] = len(low.data.polygons)
    info["high_tris"] = sum(len(p.vertices) - 2 for p in high.data.polygons)
    return low, high, h, J, info


def skin_masks(high, h, J, side):
    """Paint masks on the sculpt (vertex colours, baked to the low mesh later).
    mA = (nail, palm side, redness of knuckles and finger pads), mB = (fine folds, broad hollows, 0)."""
    me = high.data
    P, N = ed.coords(me), ed.vertex_normals(me)
    e0, e1 = ed.edges(me)
    deg = np.maximum(np.bincount(e0, minlength=len(P)), 1).astype(float)

    def smooth(X, k):
        for _ in range(k):
            acc = np.zeros_like(X)
            np.add.at(acc, e0, X[e1])
            X = acc / (deg[:, None] if X.ndim == 2 else deg)
        return X

    def hollow(k, pct):                                            # > 0 where the surface folds in
        d = ((smooth(P, k) - P) * N).sum(1)
        return d, np.clip(d / np.percentile(d[d > 0], pct), 0, 1)

    d_fine, cav_f = hollow(3, 99)
    _, cav_b = hollow(24, 99.5)
    u, n, w = h["u"], h["n"], h["w"]
    palm = smooth(np.clip((-(N @ n) + 0.15) / 0.6, 0, 1), 6)
    red = np.zeros(len(P))
    dorsal = np.clip(N @ n, 0, 1)
    for f in FINGERS + ("Thumb",):
        for key, sig, amp in (("Proximal", 0.0075, 1.0), ("Intermediate", 0.006, 0.9), ("Distal", 0.0048, 0.6)):
            if f == "Thumb" and key == "Proximal":
                continue
            c = J[f + key] + n * 0.007
            red += amp * np.exp(-((P - c) ** 2).sum(1) / (2 * sig * sig)) * dorsal
        a_f = J[f + "DistalEnd"] - J[f + "Distal"]
        a_f = a_f / np.linalg.norm(a_f)
        c = J[f + "DistalEnd"] - a_f * 0.011 - n * 0.006           # finger pad
        red += 0.8 * np.exp(-((P - c) ** 2).sum(1) / (2 * 0.0075 ** 2)) * np.clip(-(N @ n) + 0.3, 0, 1)
    red = np.clip(red, 0, 1)
    nail = np.zeros(len(P))
    nbr = {}
    stats = {}
    for f in FINGERS + ("Thumb",):
        dip, tip = J[f + "Distal"], J[f + "DistalEnd"]
        Ld = float(np.linalg.norm(tip - dip))
        a_f = (tip - dip) / Ld
        ref = (w * side) if f == "Thumb" else n                    # the thumbnail faces the thumb side
        n_f = ref - a_f * (ref @ a_f)
        n_f = n_f / np.linalg.norm(n_f)
        w_f = np.cross(a_f, n_f)
        q = P - dip
        sc, x = (q @ a_f) / Ld, q @ w_f
        close = np.linalg.norm(P - (dip + tip) / 2, axis=1) < 1.2 * Ld
        hw = float(np.percentile(np.abs(x[close & (sc > 0.3) & (sc < 0.7)]), 92))
        cand = close & (sc > 0.20) & (sc < 1.04) & (np.abs(x) < 0.82 * hw) & ((N @ n_f) > 0.30)
        ci = np.nonzero(cand)[0]
        if len(ci) < 30:
            stats[f] = "no candidates"
            continue
        seed = ci[int(np.argmin((sc[ci] - 0.62) ** 2 + (x[ci] / (2 * hw)) ** 2))]
        if not nbr:
            for a_, b_ in zip(e0.tolist(), e1.tolist()):
                nbr.setdefault(a_, []).append(b_)
        frac, grown, pct = 1.0, set(), 0
        for pct in (88, 82, 76, 70, 64, 58, 52):                   # the groove round the nail stops the fill:
            ok = cand & (d_fine < float(np.percentile(d_fine[ci], pct)))    # tighten until it is closed
            if not ok[seed]:
                break
            grown, stack = {int(seed)}, [int(seed)]
            while stack:
                v = stack.pop()
                for b_ in nbr.get(v, ()):
                    if b_ not in grown and ok[b_]:
                        grown.add(b_)
                        stack.append(b_)
            frac = len(grown) / len(ci)
            if frac < pct / 100 - 0.12:                            # clearly less than "everything below the bar"
                break
        m = np.zeros(len(P))
        if 0.22 < frac < 0.70:
            m[list(grown)] = 1.0
            stats[f] = "grown %.2f at %d" % (frac, pct)
        else:                                                      # no clear groove: an oval on the nail bed
            m[cand & (((sc - 0.66) / 0.30) ** 2 + (x / (0.62 * hw)) ** 2 < 1)] = 1.0
            stats[f] = "oval (fill %.2f)" % frac
        nail = np.maximum(nail, m)
    nail = np.clip(smooth(nail, 2), 0, 1)
    for name, cols in (("mA", (nail, palm, red)), ("mB", (cav_f, cav_b, np.zeros(len(P))))):
        attr = me.color_attributes.new(name, "FLOAT_COLOR", "POINT")
        attr.data.foreach_set("color", np.stack([*cols, np.ones(len(P))], 1).astype(np.float32).ravel())
    return stats


def bake_map(low, high, name, size, tex_dir=None, attr=None):
    """Selected-to-active bake from the sculpt: the tangent normals, or (attr) one of the painted masks."""
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 4
    mat = bpy.data.materials.new("Bake_low")
    mat.use_nodes = True
    node = mat.node_tree.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.new(name, size, size, alpha=False)
    img.colorspace_settings.name = "Non-Color"
    node.image = img
    mat.node_tree.nodes.active = node
    low.data.materials.clear()
    low.data.materials.append(mat)
    high.data.materials.clear()
    hm = None
    if attr:
        hm = bpy.data.materials.new("Bake_high")
        hm.use_nodes = True
        nt = hm.node_tree
        for nd in list(nt.nodes):
            nt.nodes.remove(nd)
        at = nt.nodes.new("ShaderNodeAttribute")
        at.attribute_name = attr
        em = nt.nodes.new("ShaderNodeEmission")
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        nt.links.new(at.outputs["Color"], em.inputs["Color"])
        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
        high.data.materials.append(hm)
    for o in bpy.data.objects:
        if o.type == "MESH":                                       # lights stay on for the review renders
            o.hide_render = o not in (low, high)
    select_only([high, low], low)
    kw = dict(normal_space="TANGENT") if not attr else {}
    bpy.ops.object.bake(type="EMIT" if attr else "NORMAL", use_selected_to_active=True, cage_extrusion=0.003,
                        max_ray_distance=0.008, margin=12, use_clear=True, **kw)
    if tex_dir:
        img.filepath_raw = os.path.join(tex_dir, name + ".png")
        img.file_format = "PNG"
        img.save()
        img.pack()
    px = np.empty(size * size * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    low.data.materials.clear()
    bpy.data.materials.remove(mat)
    if hm:
        high.data.materials.clear()
        bpy.data.materials.remove(hm)
    return img, px.reshape(size, size, 4)[:, :, :3].copy()


def half(a):
    h, w = a.shape[:2]
    return a.reshape(h // 2, 2, w // 2, 2, -1).mean((1, 3))


def color_image(name, tone, A, B, tex_dir, seed):
    """Per-person hand colour (RGB) and smoothness (alpha): this person's skin tone, palm lighter and pinker,
    knuckles and finger pads redder, folds darker, nails paler and glossy."""
    A, B = half(A), half(B)
    nail, palm, red = A[:, :, 0:1], A[:, :, 1:2], A[:, :, 2:3]
    cf, cb = B[:, :, 0:1], B[:, :, 1:2]
    t = np.asarray(tone, dtype=np.float64)
    col = np.ones((*A.shape[:2], 3)) * t
    palm_c = np.clip(t * np.array([1.05, 0.985, 0.965]) + np.array([0.02, 0.0, 0.0]), 0, 1)
    col = col * (1 - 0.8 * palm) + palm_c * (0.8 * palm)
    col = col * (1 - 0.30 * red) + (t * np.array([1.0, 0.90, 0.88])) * (0.30 * red)
    rng = np.random.default_rng(seed)                              # faint blotches: skin is never one colour
    g = rng.random((34, 34)) * 2 - 1
    xs = np.linspace(0, 33, col.shape[1])
    ys = np.linspace(0, 33, col.shape[0])
    rows = np.stack([np.interp(xs, np.arange(34), g[i]) for i in range(34)])
    m = np.stack([np.interp(ys, np.arange(34), rows[:, j]) for j in range(col.shape[1])], 1)[:, :, None]
    col = col * (1 + m * np.array([0.022, -0.012, -0.018]))
    col = col * (1 - (0.24 * cf + 0.04 * cb) * np.array([0.55, 0.85, 0.90]))
    nail_c = np.clip(t * np.array([1.03, 0.93, 0.91]) + np.array([0.05, 0.03, 0.035]), 0, 1)
    col = col * (1 - 0.85 * nail) + nail_c * (0.85 * nail)
    smooth = np.clip(0.40 - 0.06 * palm - 0.12 * np.clip(cf + cb, 0, 1) + 0.34 * nail, 0.05, 0.95)
    out = np.concatenate([np.clip(col, 0, 1), smooth], 2).astype(np.float32)
    img = bpy.data.images.new("Hands_%s_Color" % name, out.shape[1], out.shape[0], alpha=True)
    img.alpha_mode = "CHANNEL_PACKED"
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = os.path.join(tex_dir, "Hands_%s_Color.png" % name)
    img.file_format = "PNG"
    img.save()
    img.pack()
    return img


def hand_material(name, color, normal, strength=1.6):
    """Colour in RGB, smoothness in alpha (URP Lit: smoothness from albedo alpha) + the shared normal map."""
    m = bpy.data.materials.new("M_Explorer_Hands_" + name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tc = nt.nodes.new("ShaderNodeTexImage")
    tc.image = color
    nt.links.new(tc.outputs["Color"], bsdf.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tc.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    tn = nt.nodes.new("ShaderNodeTexImage")
    tn.image = normal
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nm.inputs["Strength"].default_value = strength               # Unity: the same normal map scale
    nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    nt.nodes.active = tc
    return m


def similarity(J, h, rig, scale):
    """Source hand -> rig space. The wrist centre sits on the forearm bone's line and the hand's own axis (wrist
    centre to middle knuckle) continues that line, so the hand grows out of the arm instead of sitting beside it.
    Returns the matrix and the hand's axes there (along, back of hand, across)."""
    b = rig.data.bones
    la, hd = np.array(b["Left_LowerArm"].head_local), np.array(b["Left_Hand"].head_local)
    _, _, e1, _, t_knu = ed.arm_frame(rig, "Left_", 1)
    uf = (hd - la) / np.linalg.norm(hd - la)
    nt = np.array(e1) - uf * (np.array(e1) @ uf)
    nt /= np.linalg.norm(nt)
    wt = np.cross(uf, nt)
    a = J["MiddleProximal"] - J["Hand_Wrist"]
    L = float(np.linalg.norm(a))
    a = a / L
    ns = h["n"] - a * (h["n"] @ a)
    ns /= np.linalg.norm(ns)
    ws = np.cross(a, ns)
    R = np.stack([uf, nt, wt], 1) @ np.stack([a, ns, ws], 1).T * scale
    wrist = hd + uf * max(t_knu - L * scale, 0.02)                 # the knuckles stay about where they were
    M = np.eye(4)
    M[:3, :3], M[:3, 3] = R, wrist - R @ J["Hand_Wrist"]
    return M, (uf, nt, wt), wrist


CHAINS = [[f + k for k in ("Proximal", "Intermediate", "Distal", "DistalEnd")] for f in FINGERS + ("Thumb",)]


def reshape(P, W, J, wrist, axes, thick, length, palm_w, palm_t):
    """Proportions: fingers thicker / shorter per phalanx, palm and wrist wider and deeper (the sculpt is a slender
    base mesh). J: joints by short name; returns the new points and joints."""
    u, n, w = axes

    def palm(X):
        q = X - wrist
        return wrist + np.outer(q @ u, u) + np.outer(q @ n, n) * palm_t + np.outer(q @ w, w) * palm_w

    Jn = {"Hand_Wrist": J["Hand_Wrist"]}
    for ch in CHAINS:
        Jn[ch[0]] = palm(J[ch[0]][None, :])[0]
        for i in range(1, 4):
            Jn[ch[i]] = Jn[ch[i - 1]] + (J[ch[i]] - J[ch[i - 1]]) * length
    seg = {ch[i]: (ch[i + 1], thick * (0.97 if ch[0].startswith("Thumb") else 1.0)) for ch in CHAINS for i in range(3)}
    acc, ws = np.zeros_like(P), np.zeros(len(P))
    for b, wb in W.items():
        key = b[5:]
        if key in seg:
            nxt, th = seg[key]
            ax = J[nxt] - J[key]
            ax = ax / np.linalg.norm(ax)
            q = P - J[key]
            al = q @ ax
            T = Jn[key] + np.outer(al * length, ax) + (q - np.outer(al, ax)) * th
        else:
            T = palm(P)
        acc += wb[:, None] * T
        ws += wb
    return acc / ws[:, None], Jn


def relax_spec(rig):
    """A resting hand: fingers closer together and gently curled, more towards the little finger; thumb in."""
    curls = {"Index": (6, 12, 8), "Middle": (9, 15, 9), "Ring": (12, 18, 10), "Pinky": (15, 21, 12)}
    spec, bones = {}, rig.data.bones
    for side, sgn in (("Left_", 1), ("Right_", -1)):
        _, u, e1, e2, _ = ed.arm_frame(rig, side, sgn)
        for f, angs in curls.items():
            names = [side + f + k for k in ("Proximal", "Intermediate", "Distal")]
            tot, axis = 0.0, None
            for i, nm in enumerate(names):
                nxt = bones[names[i + 1]].head_local if i < 2 else bones[nm].tail_local
                d = (nxt - bones[nm].head_local).normalized()
                d = (d - e2 * d.dot(e2) * 0.6).normalized()          # 60 % of the spread taken out
                if axis is None:
                    axis = d.cross(-e1).normalized()
                tot += math.radians(angs[i])
                spec[nm] = Matrix.Rotation(tot, 3, axis) @ d
        wt = e2 if (bones[side + "ThumbProximal"].head_local - bones[side + "Hand"].head_local).dot(e2) > 0 else -e2
        for k, (ku, kw, ke) in zip(("Proximal", "Intermediate", "Distal"),
                                   ((0.80, 0.50, 0.30), (0.90, 0.35, 0.28), (0.95, 0.20, 0.25))):
            spec[side + "Thumb" + k] = (u * ku + wt * kw - e1 * ke).normalized()    # the thumb lies along the index
    return spec


def posed(rig, obj, J):
    """Deformed points of obj and the joints J (left hand, short names) in the rig's current pose."""
    bpy.context.view_layer.update()
    ev = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    co = np.empty(len(ev.data.vertices) * 3)
    ev.data.vertices.foreach_get("co", co)
    out = {"Hand_Wrist": J["Hand_Wrist"]}
    for ch in CHAINS:
        for i, k in enumerate(ch):
            pb = rig.pose.bones.get("Left_" + k)
            if pb is not None:
                out[k] = np.array(pb.head)
            else:
                pp = rig.pose.bones["Left_" + ch[i - 1]]
                out[k] = np.array(pp.matrix @ rig.data.bones["Left_" + ch[i - 1]].matrix_local.inverted() @ Vector(J[k]))
    return co.reshape(-1, 3), out


def apply(M, P):
    return P @ M[:3, :3].T + M[:3, 3]


def set_finger_bones(rig, J, dorsal):
    """Move the skeleton's finger bones (both sides) onto the joints J (rig space, left hand)."""
    select_only([rig], rig)
    bpy.ops.object.mode_set(mode="EDIT")
    eb = rig.data.edit_bones
    moved = 0
    for side, sx in (("Left_", 1.0), ("Right_", -1.0)):
        def P(k, sx=sx):
            v = Vector(J[k])
            return Vector((v.x * sx, v.y, v.z))

        chains = [[f + s for s in ("Proximal", "Intermediate", "Distal", "DistalEnd")] for f in FINGERS]
        chains.append(["Thumb" + s for s in ("Proximal", "Intermediate", "Distal", "DistalEnd")])
        for ch in chains:
            for i, k in enumerate(ch):
                b = eb.get(side + k)
                if b is None:
                    continue
                b.use_connect = False
                b.head = P(k)
                if i + 1 < len(ch):
                    b.tail = P(ch[i + 1])
                else:
                    d = (P(k) - P(ch[i - 1])).normalized()
                    b.tail = P(k) + d * 0.012
                b.align_roll(Vector((dorsal[0] * sx, dorsal[1], dorsal[2])))
                moved += 1
    bpy.ops.object.mode_set(mode="OBJECT")
    return moved


def auto_weights(hand, rig):
    """Bone-heat weights from the arm and hand bones only; returns {bone name: weights}."""
    keep = {}
    for b in rig.data.bones:
        keep[b.name] = b.use_deform
        b.use_deform = b.name.startswith("Left_") and any(k in b.name for k in ed.HAND_PARTS) and not b.name.endswith("End")
    select_only([hand, rig], rig)
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    for b in rig.data.bones:
        b.use_deform = keep[b.name]
    W = ed.dense_weights(hand)
    names = [g.name for g in hand.vertex_groups]
    order = np.argsort(-W, axis=1)[:, 4:]                           # at most 4 bones per vertex
    np.put_along_axis(W, order, 0.0, axis=1)
    s = W.sum(1)
    if (s < 1e-6).any():
        raise RuntimeError("automatic weights left %d vertices unweighted" % int((s < 1e-6).sum()))
    W /= s[:, None]
    return {n: W[:, i] for i, n in enumerate(names) if W[:, i].max() > 1e-4}


def fit_to_bones(P, W, Js, Jt, rig):
    """Move a hand whose joints are Js onto the skeleton joints Jt (swing + stretch per bone, as explorer_rig)."""
    par_all = {b.name: (b.parent.name if b.parent else None) for b in rig.data.bones}
    par = {b: (par_all[b] if par_all[b] in Js else None) for b in Js}
    D = er.bone_deforms(Js, Jt, par, er.child_map(par), {})
    acc, ws = np.zeros_like(P), np.zeros(len(P))
    for b, w in W.items():
        M = np.array(D[b]) if b in D else np.eye(4)
        acc += w[:, None] * (P @ M[:3, :3].T + M[:3, 3])
        ws += w
    return acc / ws[:, None]


def hand_object(name, tris, uvs, P, W, rig, uv_name, mirror=False):
    me = bpy.data.meshes.new(name)
    if mirror:                                                     # P is already on the right side
        tris, uvs = tris[:, ::-1], uvs[:, ::-1]
    me.from_pydata([tuple(p) for p in P], [], [tuple(int(i) for i in t) for t in tris])
    me.uv_layers.new(name=uv_name).data.foreach_set("uv", uvs.reshape(-1).astype(np.float32))
    me.shade_smooth()
    o = ed.new_object(name, me, rig)
    for b, w in W.items():
        vg = o.vertex_groups.new(name=("Right_" + b[5:]) if mirror else b)
        for i in np.nonzero(w > 1e-4)[0].tolist():
            vg.add([i], float(w[i]), "REPLACE")
    return o


def remove_old_hands(body, rig, t_wrist, hands_P, hand_tris):
    """Delete the Tripo hands. A wrist with a watch or bracelet is cut with one clean plane just past it (the old
    wrist under it stays, the new hand comes out of the cut); a bare wrist loses its skin by colour and keeps the
    sleeve end. Returns the sampled skin tone."""
    from mathutils.bvhtree import BVHTree
    me = body.data
    P = ed.coords(me)
    W = ed.dense_weights(body)
    tri, tri_uv = ed.triangles(me)
    e0, e1 = ed.edges(me)
    img = ed.base_image(body)
    iw, ih = img.size
    px = np.empty(iw * ih * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(ih, iw, 4)
    votes, cols = np.zeros(len(tri)), []
    for bc in ((1 / 3, 1 / 3, 1 / 3), (0.6, 0.2, 0.2), (0.2, 0.6, 0.2), (0.2, 0.2, 0.6)):   # colour inside each face
        uv = tri_uv[:, 0] * bc[0] + tri_uv[:, 1] * bc[1] + tri_uv[:, 2] * bc[2]
        c = px[np.clip((uv[:, 1] % 1.0) * ih, 0, ih - 1).astype(int), np.clip((uv[:, 0] % 1.0) * iw, 0, iw - 1).astype(int), :3]
        votes += ed.skin_of(c.astype(np.float64))
        cols.append(c)
    del px
    centre = P[tri].mean(1)
    frames, sure = [], np.zeros(len(tri), bool)
    for (side, sgn), Ph in zip((("Left_", 1), ("Right_", -1)), hands_P):
        hd, u, e1_, e2_, t_knu = ed.arm_frame(rig, side, sgn)
        hand = W[:, ed.group_cols(body, HAND_ONLY, side)].sum(1) >= 0.5
        arm = W[:, ed.group_cols(body, ed.HAND_PARTS, side)].sum(1) >= 0.5
        frames.append((np.array(hd), np.array(u), np.array(e1_), np.array(e2_), t_knu, hand, Ph, arm))
        sure |= (hand[tri].sum(1) == 3) & ((centre - np.array(hd)) @ np.array(u) > t_knu - 0.05) & (votes >= 2)
    ref = np.median(cols[0][sure].astype(np.float64), axis=0)      # this person's hand colour
    votes[:] = 0
    for c in cols:                                                 # same hue as the hand, not just "skin-ish": a
        c = c.astype(np.float64)                                   # warm grey sleeve in shadow is not skin
        lum = c.sum(1)
        chroma = c / np.maximum(lum, 1e-6)[:, None]
        votes += (np.abs(chroma - ref / ref.sum()).max(1) < 0.045) & (lum > 0.45 * ref.sum())
    skin_face = votes >= 2
    warm = np.zeros(len(tri))                                      # any skin-hued face, also in the old watch's shadow
    for c in cols:
        h_, s_, v_ = ed.hsv(c.astype(np.float64))
        warm += ((h_ < 0.13) | (h_ > 0.95)) & (s_ > 0.15) & (v_ > 0.06)
    warm_face = warm >= 2
    dead_face, hand_face = np.zeros(len(tri), bool), np.zeros(len(tri), bool)
    kept, planes, cuts = 0, [], []
    for hd, u, e1_, e2_, t_knu, hand, Ph, arm in frames:
        nh = hand[tri].sum(1)
        tc = (centre - hd) @ u
        tv = (P - hd) @ u
        arm_face = arm[tri].all(1)
        cover = arm_face & ~skin_face & (tc > t_wrist - 0.12) & (tc < t_wrist + 0.03)
        cv = np.zeros(len(P), bool)
        cv[tri[cover].ravel()] = True
        reach = None
        hbvh = BVHTree.FromPolygons([Vector(p) for p in Ph], [tuple(int(i) for i in t) for t in hand_tris])
        zone_v = arm & (tv > t_wrist - 0.03) & (tv < t_wrist + 0.02)
        qa, qb = (P - hd) @ e1_, (P - hd) @ e2_
        ca, cb = (qa[zone_v].max() + qa[zone_v].min()) / 2, (qb[zone_v].max() + qb[zone_v].min()) / 2
        sec_v = ((np.arctan2(qb - cb, qa - ca) % (2 * np.pi)) / (2 * np.pi) * 16).astype(int) % 16
        sleeve_v, drop = np.zeros(len(P), bool), (9.0, -9.0)
        for comp in ed.components(cv, e0, e1):                     # a watch or bracelet: a non-skin band that goes
            if len(comp) < 14:                                     # round the wrist and is not the sleeve coming
                continue                                           # down the arm
            round_ = len(set(sec_v[comp].tolist()))
            proud = float(np.median([hbvh.find_nearest(Vector(P[i]))[3] for i in comp[::3]]))
            if tv[comp].min() <= t_wrist - 0.10:
                sleeve_v[comp] = True                              # the sleeve itself: reaches up the arm
            elif len(comp) >= 60 and round_ >= 9 and body.name in REPLACED:
                drop = (min(drop[0], float(tv[comp].min())), max(drop[1], float(tv[comp].max())))
                continue                                           # a blurry Tripo watch / scrunchie: remade later
            if 60 <= len(comp) < BEADS_VERTS and round_ >= 9 and tv[comp].min() > t_wrist - 0.10 and proud < PROUD_BEADS:
                # a band lying on the wrist (watch, hair tie); chunky beads keep their own shape instead
                r = min(float(tv[comp].max()), t_wrist + 0.036)
                reach = r if reach is None else max(reach, r)
        cuts.append(None if reach is None else reach + 0.003)
        if reach is not None:
            planes.append((hd, u, reach + 0.003, arm_face & (tc > t_wrist - 0.12)))
            continue
        cand = skin_face & (nh >= 2)
        bvh = BVHTree.FromPolygons([Vector(p) for p in Ph], [tuple(int(i) for i in t) for t in hand_tris])
        zone = np.nonzero(cand & (tc < t_wrist + 0.03))[0]
        if len(zone):
            dist = np.array([bvh.find_nearest(Vector(centre[f]))[3] for f in zone])
            q = centre[zone] - hd
            q1, q2 = q @ e1_, q @ e2_
            sec = ((np.arctan2(q2 - np.median(q2), q1 - np.median(q1)) % (2 * np.pi)) / (2 * np.pi) * 16).astype(int) % 16
            base = np.full(16, np.median(dist))
            for k in range(16):
                near3 = (sec == k) | (sec == (k + 1) % 16) | (sec == (k - 1) % 16)
                if near3.sum() >= 6:
                    base[k] = np.median(dist[near3])               # where the old skin lies in this direction
            proud = dist > np.maximum(base[sec] + 0.005, 0.006)
            cand[zone[proud]] = False
            kept += int(proud.sum())
        dead_face |= cand | ((nh == 3) & (tc > t_knu - 0.03))      # skin, and everything from mid palm on
        if drop[1] > drop[0]:                                      # the old accessory and whatever sat under it
            dead_face |= arm_face & (tc > drop[0] - 0.004) & (tc < drop[1] + 0.004) & ~sleeve_v[tri].any(1)
            dead_face |= arm_face & (skin_face | warm_face) & (tc > t_wrist - 0.12)   # and the old forearm skin that
            #                                 showed above it (their sleeves are blue, navy or purple, never skin-hued)
        hand_face |= nh == 3
    tone = cols[0][sure & skin_face].astype(np.float64)
    lum = tone @ np.array([0.3, 0.6, 0.1])
    tone = tone[lum >= np.median(lum)].mean(0)                     # the lit half: the textures carry baked shadow
    count0 = np.bincount(tri.ravel(), minlength=len(P))            # faces round each vertex before anything goes
    arm_any = np.zeros(len(P), bool)
    for fr in frames:
        arm_any |= fr[-1]
    bm = bmesh.new()
    bm.from_mesh(me)
    vi_ = bm.verts.layers.int.new("origv")
    for v in bm.verts:
        v[vi_] = v.index
    fi = bm.faces.layers.int.new("orig")                           # deleting renumbers the faces
    for f in bm.faces:
        f[fi] = f.index
    dead = [f for f in bm.faces if dead_face[f.index]]
    n = len(dead)
    bmesh.ops.delete(bm, geom=dead, context="FACES")
    for hd, u, t_cut, region in planes:                            # one clean cut past the watch or bracelet
        fs = [f for f in bm.faces if region[f[fi]]]
        geom = list({v for f in fs for v in f.verts}) + list({e for f in fs for e in f.edges}) + fs
        n += sum(1 for f in fs if (f.calc_center_median() - Vector(hd)).dot(Vector(u)) > t_cut)
        bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-6, plane_co=Vector(hd) + Vector(u) * t_cut, plane_no=Vector(u),
                               clear_outer=True, clear_inner=False)
    seen, scraps = set(), []                                       # small skin-coloured scraps left around the wrist
    for f0 in bm.faces:
        if f0 in seen or not hand_face[f0[fi]]:
            continue
        isl, stack = [f0], [f0]
        seen.add(f0)
        while stack:
            f = stack.pop()
            for e in f.edges:
                for g in e.link_faces:
                    if g not in seen and hand_face[g[fi]]:
                        seen.add(g)
                        isl.append(g)
                        stack.append(g)
        if len(isl) < 80 and np.mean([votes[f[fi]] >= 1 for f in isl]) > 0.6:
            scraps.extend(isl)
    n += len(scraps)
    bmesh.ops.delete(bm, geom=scraps, context="FACES")
    for _ in range(2):                                             # slivers left hanging into the removed hand: a
        tips = [v for v in bm.verts if arm_any[v[vi_]] and 0 < len(v.link_faces) <= 2     # corner that lost most of
                and len(v.link_faces) <= count0[v[vi_]] * 0.34]                              # its faces
        hang = list({f for v in tips for f in v.link_faces})
        n += len(hang)
        bmesh.ops.delete(bm, geom=hang, context="FACES")
    bm.faces.layers.int.remove(fi)
    bm.verts.layers.int.remove(vi_)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    bm.to_mesh(me)
    bm.free()
    me.update()
    return tone, n, cuts


def raise_cuff(body, rig, side, sgn, t_to, span=0.11):
    """Push a sleeve end up the arm to t_to (along the hand axis from the Hand joint): the last `span` of sleeve is
    squeezed evenly, as cloth pushed up behind a watch. Returns how far the hem moved."""
    me = body.data
    P = ed.coords(me)
    W = ed.dense_weights(body)
    hd, u, _, _, _ = ed.arm_frame(rig, side, sgn)
    hd_, u_ = np.array(hd), np.array(u)
    arm = W[:, ed.group_cols(body, ed.ARM_PARTS, side)].sum(1) >= 0.5
    t = (P - hd_) @ u_
    t0 = t_to - span
    sel = arm & (t > t0)
    if not sel.any():
        return 0.0
    hem = float(t[sel].max())
    if hem <= t_to:
        return 0.0
    P[sel] -= np.outer((hem - t_to) * (t[sel] - t0) / (hem - t0), u_)
    me.vertices.foreach_set("co", P.ravel())
    me.update()
    return hem - t_to


def tuck_into_sleeve(Ph, body, rig, side, sgn, t_wrist):
    """Pull the new forearm inside this person's sleeve where it would poke through (1.5 mm clear)."""
    from mathutils.bvhtree import BVHTree
    me = body.data
    bvh = BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(p.vertices) for p in me.polygons])
    hd, u, e1, e2, _ = ed.arm_frame(rig, side, sgn)
    hd_, u_ = np.array(hd), np.array(u)
    t = (Ph - hd_) @ u_
    m = t < t_wrist + 0.015
    off = (Ph[m] - hd_ - np.outer(t[m], u_)).mean(0)               # the stub's own axis
    out, moved = Ph.copy(), 0
    for i in np.nonzero(m)[0]:
        c = hd_ + u_ * t[i] + off
        d = Ph[i] - c
        r = float(np.linalg.norm(d))
        if r < 1e-5:
            continue
        hit = bvh.ray_cast(Vector(c), Vector(d / r), r + 0.03)
        if hit[0] is None:
            continue
        rs = hit[3] - 0.0015 - 0.006 * ed.smoothstep(0.01, 0.04, t_wrist - float(t[i]))   # deeper in: well clear
        if rs < r:
            w = ed.smoothstep(t_wrist + 0.012, t_wrist - 0.003, float(t[i]))
            out[i] = c + d / r * (r + (max(rs, 0.3 * r) - r) * w)
            moved += 1
    return out, moved


def close_sleeves(body, rig, hands_P, tris, cuts):
    """Give each sleeve opening an inside: the hem turns in, runs 3 cm up the sleeve and closes on the forearm
    there, so the arm visibly goes into a tube. A wrist cut past a watch or bracelet just gets a short lip."""
    from mathutils.bvhtree import BVHTree
    me = body.data
    P = ed.coords(me)
    W = ed.dense_weights(body)
    bm = bmesh.new()
    bm.from_mesh(me)
    uvl, dl = ed.bm_layers(bm)
    new_faces = []
    for (side, sgn), Ph, cut in zip((("Left_", 1), ("Right_", -1)), hands_P, cuts):
        hd, u, e1, e2, t_knu = ed.arm_frame(rig, side, sgn)
        arm = W[:, ed.group_cols(body, ed.HAND_PARTS, side)].sum(1) >= 0.5
        t = (P - np.array(hd)) @ np.array(u)
        near = arm & (t > t_knu - 0.18) & (t < t_knu - 0.02)
        bvh = BVHTree.FromPolygons([Vector(p) for p in Ph], [tuple(int(i) for i in tr) for tr in tris])
        open_edges = [e for e in bm.edges if e.is_boundary and all(v.index >= 0 and near[v.index] for v in e.verts)]
        hd_, u_ = np.array(hd), np.array(u)
        q1v, q2v = (P - hd_) @ np.array(e1), (P - hd_) @ np.array(e2)
        c1 = (q1v[near].max() + q1v[near].min()) / 2 if near.any() else 0.0
        c2 = (q2v[near].max() + q2v[near].min()) / 2 if near.any() else 0.0
        axis0 = hd + e1 * c1 + e2 * c2                              # a point on the sleeve's own centre line
        loops, partial, todo = [], [], set(open_edges)
        while todo:                                                # boundary loops; small ones are the undersides of
            e = todo.pop()                                         # beads and watches and stay as they are
            loop, stack = [e], [e]
            while stack:
                for v in stack.pop().verts:
                    for e2b in v.link_edges:
                        if e2b in todo:
                            todo.discard(e2b)
                            loop.append(e2b)
                            stack.append(e2b)
            secs = {int(((math.atan2(q2v[v.index] - c2, q1v[v.index] - c1) % (2 * math.pi)) / (2 * math.pi)) * 16) % 16
                    for e3 in loop for v in e3.verts}
            if len(secs) >= 12:
                loops.append(loop)
            elif len(secs) >= 7:
                partial.append(loop)
        if not loops and partial:                                  # a hem broken into pieces: take the largest
            loops = [max(partial, key=len)]
        if loops:                                                  # the sleeve's hem is the loop furthest up the arm;
            loops = min(loops, key=lambda lp_: np.mean([t[v.index] for e3 in lp_ for v in e3.verts]))   # a bracelet's
        # inner rim also goes round the wrist and must not grow a tube
        if loops:                                                  # a bead or watch touching the hem joins its loop:
            lv = list({v for e3 in loops for v in e3.verts})       # keep only the hem itself (same radius, same height)
            rr = {v: ((v.co - axis0) - u * (v.co - axis0).dot(u)).length for v in lv}
            r_med, t_med = float(np.median(list(rr.values()))), float(np.median([t[v.index] for v in lv]))
            hem = {v for v in lv if rr[v] < 1.3 * r_med and abs(t[v.index] - t_med) < 0.02}
            loops = [e3 for e3 in loops if all(v in hem for v in e3.verts)]
        rings = {}

        def column(v):
            if v not in rings:
                q = v.co - axis0
                rad = (q - u * q.dot(u))
                rad = rad.normalized() if rad.length > 1e-6 else e1
                if cut is None:
                    pts = [v.co - rad * 0.0025 - u * 0.002, v.co - rad * 0.004 - u * 0.03]
                    loc, nrm = bvh.find_nearest(pts[-1])[:2]
                    pts.append(loc + nrm * 0.0005)
                else:
                    loc, nrm = bvh.find_nearest(v.co - u * 0.008)[:2]
                    pts = [loc + nrm * 0.001]
                col = []
                for pt in pts:
                    w = bm.verts.new(pt)
                    for g, x in v[dl].items():
                        w[dl][g] = x
                    col.append(w)
                rings[v] = col
            return rings[v]

        for e in loops:
            f = e.link_faces[0]
            lp = next(l for l in f.loops if l.edge == e)           # runs a -> b inside the old face
            a, b = lp.vert, lp.link_loop_next.vert
            uvc = lp.link_loop_prev[uvl].uv                        # the inside takes the cloth's colour a little way
            uva = lp[uvl].uv.lerp(uvc, 0.7)                        # up the sleeve: the hem's own texels are the old
            uvb = lp.link_loop_next[uvl].uv.lerp(uvc, 0.7)         # skin / cloth border
            ca, cb = [a] + column(a), [b] + column(b)
            for i in range(len(ca) - 1):
                quad = (cb[i], ca[i], ca[i + 1], cb[i + 1])
                if len({v for v in quad}) < 4 or (ca[i + 1].co - cb[i + 1].co).length < 1e-6:
                    continue
                nf = bm.faces.new(quad)
                nf.smooth = True
                nf.material_index = f.material_index
                for l2, uv in zip(nf.loops, (uvb, uva, uva, uvb)):
                    l2[uvl].uv = uv
                new_faces.append(nf)
    lips = len(new_faces)
    bmesh.ops.triangulate(bm, faces=new_faces)
    bm.to_mesh(me)
    bm.free()
    me.update()
    return lips


HAND_ONLY = ("Hand", "Thumb", "Index", "Middle", "Ring", "Little", "Pinky")


def cycles_look():
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 24
    sc.cycles.use_denoising = False
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.30, 0.30, 0.32, 1)
    bg.inputs["Strength"].default_value = 0.9
    sd = bpy.data.lights.new("Key", "SUN")
    sd.energy = 2.6
    sd.angle = math.radians(12)
    so = bpy.data.objects.new("Key", sd)
    sc.collection.objects.link(so)
    so.rotation_euler = (math.radians(50), math.radians(8), math.radians(35))


def hand_shots(review, tag, n, rig, body):
    hd, u, e1, e2, t_knu = ed.arm_frame(rig, "Left_", 1)
    c = ed.world(rig, hd + u * (t_knu + 0.01))
    er.only([body])
    for v, d in (("back", e1), ("side", e2), ("palm", -e1)):
        ed.shot(review, "hands_%s_%s_%s" % (tag, n, v), c + d * 0.34, c, 512, 512, lens=70, clip=0.05)


def beauty_look(samples=96):
    """Three lights and a denoised Cycles render: what the hands are judged by."""
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    sc.view_settings.view_transform = "Standard"
    if sc.world is None:
        sc.world = bpy.data.worlds.new("W")
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.20, 0.21, 0.24, 1)
    bg.inputs["Strength"].default_value = 0.55
    for o in [o for o in bpy.data.objects if o.type == "LIGHT"]:
        bpy.data.objects.remove(o, do_unlink=True)


def light_rig(target, view_dir, up=Vector((0, 0, 1))):
    """Key, fill and rim placed relative to the camera direction (view_dir points from target to camera)."""
    for o in [o for o in bpy.data.objects if o.type == "LIGHT"]:
        bpy.data.objects.remove(o, do_unlink=True)
    v = view_dir.normalized()
    side = v.cross(up).normalized()
    if side.length < 0.1:
        side = Vector((1, 0, 0))
    top = side.cross(v).normalized()
    for name, pos, power, size, col in (("Key", v * 0.5 + side * 0.55 + top * 0.6, 11, 0.5, (1.0, 0.96, 0.9)),
                                        ("Fill", v * 0.7 - side * 0.7 + top * 0.1, 3.5, 0.9, (0.85, 0.9, 1.0)),
                                        ("Rim", -v * 0.6 - side * 0.3 + top * 0.7, 9, 0.4, (1.0, 1.0, 1.0))):
        ld = bpy.data.lights.new(name, "AREA")
        ld.energy, ld.size, ld.color = power, size, col
        lo = bpy.data.objects.new(name, ld)
        bpy.context.scene.collection.objects.link(lo)
        lo.location = target + pos
        lo.rotation_euler = (target - lo.location).to_track_quat("-Z", "Y").to_euler()


def arms_spec():
    spec = {}
    for side, sx in (("Left_", 1), ("Right_", -1)):
        spec[side + "UpperArm"] = Vector((0.20 * sx, -0.70, -0.68)).normalized()
        spec[side + "LowerArm"] = Vector((-0.20 * sx, -0.95, 0.24)).normalized()
        spec[side + "Hand"] = Vector((-0.16 * sx, -0.96, 0.22)).normalized()
    return spec


def pose_hands(rig, curl):
    """Arms forward; fingers curled by `curl` (0 relaxed, 1 a fist), in-plane curl towards the palm."""
    spec = arms_spec()
    er.aim_pose(rig, spec, Vector())
    if curl <= 0:
        return
    bones = rig.data.bones
    for side, sgn in (("Left_", 1), ("Right_", -1)):
        _, u, e1, e2, _ = ed.arm_frame(rig, side, sgn)
        R = rig.pose.bones[side + "Hand"].matrix.to_3x3() @ bones[side + "Hand"].matrix_local.to_3x3().inverted()
        wt = e2 if (bones[side + "ThumbProximal"].head_local - bones[side + "Hand"].head_local).dot(e2) > 0 else -e2
        for k, (ku, kw, ke) in zip(("Proximal", "Intermediate", "Distal"),
                                   ((0.70, 0.30, 0.65), (0.75, -0.15, 0.65), (0.60, -0.50, 0.60))):
            nm = side + "Thumb" + k                                 # the thumb closes over the index
            d = (bones[nm].tail_local - bones[nm].head_local).normalized()
            spec[nm] = R @ (d * (1 - curl) + (u * ku + wt * kw - e1 * ke).normalized() * curl).normalized()
        for f, angs in [(x, (55, 70, 40)) for x in FINGERS]:
            names = [side + f + k for k in ("Proximal", "Intermediate", "Distal")]
            d0 = (bones[names[1]].head_local - bones[names[0]].head_local).normalized()
            axis = d0.cross(-e1).normalized()
            tot = 0.0
            for i, nm in enumerate(names):
                nxt = bones[names[i + 1]].head_local if i < 2 else bones[nm].tail_local
                d = (nxt - bones[nm].head_local).normalized()
                tot += math.radians(angs[i]) * curl
                spec[nm] = R @ (Matrix.Rotation(tot, 3, axis) @ d)
    er.aim_pose(rig, spec, Vector())


def beauty_shots(review, tag, n, rig, body, extra=()):
    """First person relaxed and gripping, plus close-ups of the left hand with the arm held out to the side."""
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.hide_render = o is not body and o not in extra
    eye = ed.eye_mid(rig)
    cam = Vector((eye.x, eye.y, 1.58))
    mw, pb = rig.matrix_world, rig.pose.bones

    def frame():
        R = pb["Left_Hand"].matrix.to_3x3() @ rig.data.bones["Left_Hand"].matrix_local.to_3x3().inverted()
        _, u, e1, e2, _ = ed.arm_frame(rig, "Left_", 1)
        ctr = mw @ ((pb["Left_Hand"].head + pb["Left_MiddleProximal"].head * 2 + pb["Left_MiddleDistal"].head) / 4)
        return ctr, R @ u, R @ e1, R @ e2

    def close(name, d, dist=0.34):
        ctr, u, e1, e2 = frame()
        d = (u * d[0] + e1 * d[1] + e2 * d[2]).normalized()
        light_rig(ctr, d)
        c = er.camera(ctr + d * dist, ctr, lens=60)
        c.data.clip_start = 0.05
        er.shoot(c, os.path.join(review, "beauty_%s_%s_%s.png" % (tag, n, name)), 620, 620)

    for nm, curl in (("fp", 0.0), ("fpgrip", 0.75)):
        pose_hands(rig, curl)
        tgt = (mw @ pb["Left_MiddleProximal"].head + mw @ pb["Right_MiddleProximal"].head) / 2
        light_rig(tgt, cam - tgt)
        c = er.camera(cam, tgt + Vector((0, 0, 0.03)), lens=26)
        c.data.clip_start = 0.12
        er.shoot(c, os.path.join(review, "beauty_%s_%s_%s.png" % (tag, n, nm)), 1100, 620)
    close("fist", (-0.25, 0.9, 0.35))
    out = {"Left_UpperArm": Vector((0.93, -0.15, -0.33)).normalized(), "Left_LowerArm": Vector((0.95, -0.25, -0.15)).normalized(),
           "Left_Hand": Vector((0.95, -0.25, -0.15)).normalized()}
    er.aim_pose(rig, out, Vector())
    close("back", (-0.2, 0.9, 0.35))
    close("palm", (0.05, -0.92, 0.35))
    close("tips", (0.75, 0.55, 0.3), 0.26)
    close("wrist", (-0.75, 0.6, -0.3), 0.30)
    ed.reset_pose(rig)


# ------------------------------------------------------------------ MakeHuman hands (plan A, 2026-11-28)

MH_BONES = {"wrist": "Hand", "metacarpal1": "Hand", "metacarpal2": "Hand", "metacarpal3": "Hand", "metacarpal4": "Hand",
            "lowerarm01": "LowerArm", "lowerarm02": "LowerArm"}
for _i, _f in enumerate(("Thumb", "Index", "Middle", "Ring", "Pinky")):
    for _j, _k in enumerate(("Proximal", "Intermediate", "Distal")):
        MH_BONES["finger%d-%d" % (_i + 1, _j + 1)] = _f + _k


def mh_hand(folder):
    """Left hand of the MakeHuman base mesh (CC0): points in metres, triangles, UVs, joints from its own skeleton
    (short names), weights from its own weight file mapped to our bones, and the frame the placement code needs."""
    V, VT, F = [], [], []
    grp = None
    for line in open(os.path.join(folder, "base.obj"), encoding="utf-8", errors="replace"):
        if line.startswith("v "):
            V.append([float(x) for x in line.split()[1:4]])
        elif line.startswith("vt "):
            VT.append([float(x) for x in line.split()[1:3]])
        elif line.startswith("g "):
            grp = line.split()[1]
        elif line.startswith("f ") and grp == "body":
            F.append([[int(i) for i in c.split("/")[:2]] for c in line.split()[1:]])
    V = np.array(V)
    V = np.stack([V[:, 0], -V[:, 2], V[:, 1]], 1) * 0.1            # y-up decimetres, facing +z -> z-up metres, facing -y
    VT = np.array(VT)
    sk = json.load(open(os.path.join(folder, "default.mhskel"), encoding="utf-8"))
    wt = json.load(open(os.path.join(folder, "default_weights.mhw"), encoding="utf-8"))["weights"]

    def joint(name):
        return V[np.array(sk["joints"][name])].mean(0)

    bones = sk["bones"]
    J = {"Hand_Wrist": joint(bones["wrist.L"]["head"])}
    for i, f in enumerate(("Thumb", "Index", "Middle", "Ring", "Pinky")):
        for j, k in enumerate(("Proximal", "Intermediate", "Distal")):
            J[f + k] = joint(bones["finger%d-%d.L" % (i + 1, j + 1)]["head"])
        J[f + "DistalEnd"] = joint(bones["finger%d-3.L" % (i + 1)]["tail"])
    W = {}
    for mb, ours in MH_BONES.items():
        w = W.setdefault("Left_" + ours, np.zeros(len(V)))
        for vi, x in wt.get(mb + ".L", []):
            w[vi] += x
    tot = sum(W.values())
    hand_w = tot - W["Left_LowerArm"]
    a = J["MiddleProximal"] - J["Hand_Wrist"]
    a /= np.linalg.norm(a)
    t = (V - J["Hand_Wrist"]) @ a
    keep = (hand_w > 0.5) | ((tot > 0.5) & (t > -0.09))            # the hand and 9 cm of forearm
    quads = [f for f in F if all(keep[c[0] - 1] for c in f)]
    used = sorted({c[0] - 1 for f in quads for c in f})
    remap = {v: i for i, v in enumerate(used)}
    P = V[used]
    tris, uvs = [], []
    for f in quads:
        idx = [remap[c[0] - 1] for c in f]
        uv = [VT[c[1] - 1] for c in f]
        order = [(0, 1, 2), (0, 2, 3)] if len(f) == 4 else [(0, 1, 2)]
        if len(f) == 4 and np.linalg.norm(P[idx[1]] - P[idx[3]]) < np.linalg.norm(P[idx[0]] - P[idx[2]]):
            order = [(0, 1, 3), (1, 2, 3)]                         # split along the shorter diagonal
        for o in order:
            tris.append([idx[k] for k in o])
            uvs.append([uv[k] for k in o])
    tris, uvs = np.array(tris), np.array(uvs)
    W = {b: w[used] for b, w in W.items()}
    s = sum(W.values())
    W = {b: w / np.maximum(s, 1e-9) for b, w in W.items() if w.max() > 1e-4}
    palm = (W["Left_Hand"] > 0.8)
    _, ax, _ = pca(P[palm])
    n = ax[2] - a * (ax[2] @ a)
    n /= np.linalg.norm(n)
    if (J["ThumbIntermediate"] - J["Hand_Wrist"]) @ np.cross(a, n) < 0:
        n = -n                                                     # the thumb is on the +w side of (along, back, across)
    island = uvs[:, :, 1].max(1) < 0.27                            # the hands' own UV islands sit at the bottom of the
    hv = np.unique(tris[island])                                   # skin texture; the forearm is on the body's island
    vuv = {}
    for f in np.nonzero(island)[0]:
        for k in range(3):
            vuv.setdefault(int(tris[f, k]), uvs[f, k])
    fore = np.nonzero(~island)[0]                                  # forearm faces: the skin colour round the wrist's
    rim = np.intersect1d(hv, np.unique(tris[fore]))                # rim carried straight up the arm (smooth, no blocks)
    wv, c0 = np.cross(a, n), P[rim].mean(0)

    def ang(pts):
        return np.arctan2((pts - c0) @ wv, (pts - c0) @ n)

    r_ang, r_uv = ang(P[rim]), np.array([vuv[int(v)] for v in rim])

    def nearest(x):
        return np.abs((np.atleast_1d(x)[:, None] - r_ang[None, :] + np.pi) % (2 * np.pi) - np.pi).argmin(1)

    for f in fore:
        fa = ang(P[tris[f]])
        cu = r_uv[nearest(fa)]
        ref = r_uv[nearest(np.arctan2(np.sin(fa).mean(), np.cos(fa).mean()))[0]]
        for k in range(3):                                         # a face never straddles a seam of the hand's UVs
            uvs[f, k] = cu[k] if np.abs(cu[k] - ref).max() < 0.08 else ref
    lo, hi = uvs[island].reshape(-1, 2).min(0), uvs[island].reshape(-1, 2).max(0)
    return dict(P=P, tris=tris, uvs=uvs, J=J, W=W, h=dict(n=n, u=a, w=np.cross(a, n)), uv_box=(lo, hi),
                length=float(np.linalg.norm(J["MiddleDistalEnd"] - J["Hand_Wrist"])))


def mh_skin(folder, gender, uv_box, size=1024):
    """The hand's part of the MakeHuman skin photo texture, enlarged to size x size (RGB 0-1, rows bottom-up) and
    the UV transform into it."""
    name = "young_lightskinned_%s_diffuse3.png" % gender
    img = bpy.data.images.load(os.path.join(folder, name))
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)[:, :, :3]
    bpy.data.images.remove(img)
    lo, hi = uv_box
    c, half = (lo + hi) / 2, (hi - lo).max() / 2 * 1.06
    lo, span = c - half, 2 * half
    xs = np.clip((lo[0] + (np.arange(size) + 0.5) / size * span) * w - 0.5, 0, w - 1)
    ys = np.clip((lo[1] + (np.arange(size) + 0.5) / size * span) * h - 0.5, 0, h - 1)
    x0, y0 = np.floor(xs).astype(int), np.floor(ys).astype(int)
    x1, y1 = np.minimum(x0 + 1, w - 1), np.minimum(y0 + 1, h - 1)
    fx, fy = (xs - x0)[None, :, None], (ys - y0)[:, None, None]
    out = (px[y0][:, x0] * (1 - fx) + px[y0][:, x1] * fx) * (1 - fy) + (px[y1][:, x0] * (1 - fx) + px[y1][:, x1] * fx) * fy
    return out, lo, span, (w * span / size)


def skin_images(name, tone, skin, tex_dir, normal_name=None):
    """Per-person hand colour from the MakeHuman skin photo: sharpened, tinted to this person's own skin tone,
    smoothness in alpha. With normal_name also a fine normal map from the photo's own light and dark."""
    def blur(a, k):
        for _ in range(k):
            a = (np.roll(a, 1, 0) + 2 * a + np.roll(a, -1, 0)) / 4
            a = (np.roll(a, 1, 1) + 2 * a + np.roll(a, -1, 1)) / 4
        return a

    col = skin + (skin - blur(skin, 3)) * 0.7                      # the 2048 body texture is enlarged ~2.5x: unsharp mask
    lum = col @ np.array([0.3, 0.6, 0.1])
    body = lum > 0.25
    mean = col[body].mean(0)
    gain = np.clip(np.asarray(tone, dtype=np.float64) / mean, 0.6, 1.5)
    col = np.clip(col * gain, 0, 1)
    out = np.concatenate([col, np.full((*col.shape[:2], 1), 0.36)], 2).astype(np.float32)
    img = bpy.data.images.new("Hands_%s_Color" % name, out.shape[1], out.shape[0], alpha=True)
    img.alpha_mode = "CHANNEL_PACKED"
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = os.path.join(tex_dir, "Hands_%s_Color.png" % name)
    img.file_format = "PNG"
    img.save()
    img.pack()
    nimg = None
    if normal_name:
        h = blur(lum - blur(lum, 10), 1)                           # fine light / dark as height: creases sit lower
        gx, gy = np.gradient(h, axis=1) * 9.0, np.gradient(h, axis=0) * 9.0
        nz = 1.0 / np.sqrt(gx * gx + gy * gy + 1.0)
        nrm = np.stack([-gx * nz * 0.5 + 0.5, -gy * nz * 0.5 + 0.5, nz * 0.5 + 0.5, np.ones_like(nz)], 2).astype(np.float32)
        nimg = bpy.data.images.new(normal_name, nrm.shape[1], nrm.shape[0], alpha=False)
        nimg.colorspace_settings.name = "Non-Color"
        nimg.pixels.foreach_set(nrm.ravel())
        nimg.filepath_raw = os.path.join(tex_dir, normal_name + ".png")
        nimg.file_format = "PNG"
        nimg.save()
        nimg.pack()
    return img, nimg


def mh_probe(folder, out):
    er.reset()
    os.makedirs(out, exist_ok=True)
    er.setup_render()
    beauty_look()
    for g in ("male", "female"):
        hd = mh_hand(folder)
        skin, lo, span, mag = mh_skin(folder, g, hd["uv_box"])
        print("MH", g, "verts", len(hd["P"]), "tris", len(hd["tris"]), "hand length cm", round(hd["length"] * 100, 1),
              "uv box", hd["uv_box"][0].round(3), hd["uv_box"][1].round(3), "source pixels per output pixel", round(mag, 3),
              "bones", sorted(hd["W"]))
        img = bpy.data.images.new("mh_" + g, 1024, 1024, alpha=False)
        img.pixels.foreach_set(np.concatenate([skin, np.ones((1024, 1024, 1))], 2).astype(np.float32).ravel())
        img.filepath_raw = os.path.join(out, "mh_skin_%s.png" % g)
        img.file_format = "PNG"
        img.save()
        me = bpy.data.meshes.new("mh_" + g)
        me.from_pydata([tuple(p) for p in hd["P"]], [], [tuple(int(i) for i in t) for t in hd["tris"]])
        uv = (hd["uvs"] - lo) / span
        me.uv_layers.new(name="UVMap").data.foreach_set("uv", uv.reshape(-1).astype(np.float32))
        me.shade_smooth()
        mat = bpy.data.materials.new("mh_" + g)
        mat.use_nodes = True
        tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
        tex.image = img
        mat.node_tree.links.new(tex.outputs["Color"], mat.node_tree.nodes.get("Principled BSDF").inputs["Base Color"])
        me.materials.append(mat)
        o = bpy.data.objects.new("mh_" + g, me)
        bpy.context.scene.collection.objects.link(o)
        marks = [marker(Vector(pt), 0.003, "J") for pt in hd["J"].values()]
        for ob in bpy.data.objects:
            if ob.type == "MESH":
                ob.hide_render = ob is not o
        h = hd["h"]
        c = Vector(hd["J"]["Hand_Wrist"] + h["u"] * 0.09)
        for nm, d in (("back", Vector(h["n"])), ("palm", -Vector(h["n"])), ("side", Vector(h["w"])),
                      ("tips", Vector(h["u"] * 0.8 + h["n"] * 0.6))):
            light_rig(c, d)
            er.shoot(er.camera(c + d.normalized() * 0.42, c, lens=60), os.path.join(out, "mh_%s_%s.png" % (g, nm)), 640, 640)
        for ob in marks:
            ob.hide_render = False
        bpy.context.scene.display.shading.show_xray = True
        d = Vector(h["n"])
        bpy.context.scene.render.engine = "BLENDER_WORKBENCH"
        er.shoot(er.camera(c + d * 0.42, c, lens=60), os.path.join(out, "mh_%s_joints.png" % g), 640, 640)
        bpy.context.scene.render.engine = "CYCLES"
        bpy.context.scene.display.shading.show_xray = False
        for ob in marks + [o]:
            bpy.data.objects.remove(ob, do_unlink=True)


def build(bundle, src, out_blend, review, tex_dir):
    os.makedirs(review, exist_ok=True)
    os.makedirs(tex_dir, exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=src)
    rigs = {n: bpy.data.objects[n + "_Rig"] for n in er.NAMES}
    bodies = {n: bpy.data.objects[n] for n in er.NAMES}
    for n in er.NAMES:
        ed.reset_pose(rigs[n])
    er.setup_render()
    cycles_look()
    for n in er.NAMES:
        hand_shots(review, "before", n, rigs[n], bodies[n])
    mh = os.path.isdir(bundle)                                     # a folder: MakeHuman files; a .blend: the sculpt bundle
    src_bodies = {} if mh else append_bodies(bundle)
    rig0 = rigs["Daisuke"]
    report, hands = {"source": "MakeHuman base mesh, skeleton, weights and skins (CC0)" if mh
                     else "Blender Studio Human Base Meshes v1.4.1 (CC0)"}, {}
    for g in (() if mh else ("male", "female")):
        low, high, h, J, info = source_hand(src_bodies[g], g)
        nimg, _ = bake_map(low, high, "Hands_%s_Normal" % g.title(), 2048, tex_dir)
        _, mA = bake_map(low, high, "mA_" + g, 2048, attr="mA")
        _, mB = bake_map(low, high, "mB_" + g, 2048, attr="mB")
        me = low.data
        tris, uvs = ed.triangles(me)
        hands[g] = dict(P=ed.coords(me), tris=tris, uvs=uvs, h=h, J=J, normal=nimg, mA=mA, mB=mB)
        report[g] = info
        print("source", g, json.dumps(info))
        for o in (low, high):
            m = o.data
            bpy.data.objects.remove(o, do_unlink=True)
            bpy.data.meshes.remove(m)
    for o in src_bodies.values():
        bpy.data.objects.remove(o, do_unlink=True)
    uv_name = bodies["Daisuke"].data.uv_layers.active.name
    old = {b.name: b.head_local.copy() for b in rig0.data.bones}
    _, _, e1, _, _ = ed.arm_frame(rig0, "Left_", 1)
    if mh:
        # MakeHuman: one base hand with its own joints and weights; men's a little thicker, women's a little finer
        src = mh_hand(bundle)
        M, axes, wrist = similarity(src["J"], src["h"], rig0, 0.187 / src["length"])
        Jm = {k: apply(M, v) for k, v in src["J"].items()}
        P0 = apply(M, src["P"])
        report["makehuman"] = {"tris_per_hand": len(src["tris"]), "hand_length_cm": 18.7}
        for g, (th, pt) in (("male", (1.06, 1.04)), ("female", (0.95, 0.97))):
            skin, lo, span, mag = mh_skin(bundle, g, src["uv_box"])
            Pg, _ = reshape(P0, src["W"], Jm, wrist, axes, th, 1.0, 1.0, pt)
            hands[g] = dict(P=Pg, tris=src["tris"], uvs=(src["uvs"] - lo) / span, W=src["W"], skin=skin, normal=None)
        set_finger_bones(rig0, Jm, e1)
    else:
        # the male hand: on the forearm axis, weighted, given a man's proportions; it sets the skeleton's finger joints
        hm, hf = hands["male"], hands["female"]
        M, axes, wrist = similarity(hm["J"], hm["h"], rig0, 1.72 / 1.69)
        Jm = {k: apply(M, v) for k, v in hm["J"].items()}
        hm["P"] = apply(M, hm["P"])
        set_finger_bones(rig0, Jm, e1)
        tmp = hand_object("HandTmp_male", hm["tris"], hm["uvs"], hm["P"], {}, rig0, uv_name)
        hm["W"] = auto_weights(tmp, rig0)
        hm["P"], Jm = reshape(hm["P"], hm["W"], Jm, wrist, axes, MALE["thick"], MALE["length"], MALE["palm_w"], MALE["palm_t"])
        set_finger_bones(rig0, Jm, e1)
        # the female hand: same wrist-to-knuckle length, weighted, then moved onto the same joints
        k = np.linalg.norm(hm["J"]["MiddleProximal"] - hm["J"]["Hand_Wrist"]) / np.linalg.norm(hf["J"]["MiddleProximal"] - hf["J"]["Hand_Wrist"])
        Mf, _, _ = similarity(hf["J"], hf["h"], rig0, 1.72 / 1.69 * k)
        hf["P"] = apply(Mf, hf["P"])
        tmpf = hand_object("HandTmp_female", hf["tris"], hf["uvs"], hf["P"], {}, rig0, uv_name)
        hf["W"] = auto_weights(tmpf, rig0)
        Js = {"Left_" + kk: Vector(apply(Mf, v)) for kk, v in hf["J"].items() if kk != "Hand_Wrist"}
        Js = {b: p for b, p in Js.items() if b in rig0.data.bones}
        Jt = {b: rig0.data.bones[b].head_local.copy() for b in Js}
        Js["Left_Hand"] = Jt["Left_Hand"] = rig0.data.bones["Left_Hand"].head_local.copy()
        report["female_to_bones_cm"] = {b[5:]: round((Js[b] - Jt[b]).length * 100, 1) for b in sorted(Js)}
        hf["P"] = fit_to_bones(hf["P"], hf["W"], Js, Jt, rig0)
        for t in (tmp, tmpf):
            m = t.data
            bpy.data.objects.remove(t, do_unlink=True)
            bpy.data.meshes.remove(m)
    # a resting pose becomes the rest shape: with no animation playing the hands already look natural
    objs = {g: hand_object("HandRest_" + g, hands[g]["tris"], hands[g]["uvs"], hands[g]["P"], hands[g]["W"], rig0, uv_name)
            for g in ("male", "female")}
    er.aim_pose(rig0, relax_spec(rig0), Vector())
    for g, o in objs.items():
        hands[g]["P"], Jr = posed(rig0, o, Jm)
    ed.reset_pose(rig0)
    report["finger_bones_moved"] = set_finger_bones(rig0, Jr, e1)
    report["finger_joint_shift_cm"] = {k: round((Vector(Jr[k]) - old["Left_" + k]).length * 100, 1)
                                       for k in sorted(Jr) if "Left_" + k in old}
    for o in objs.values():
        m = o.data
        bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.meshes.remove(m)
    hd, u, _, _, _ = ed.arm_frame(rig0, "Left_", 1)
    report["people"] = {}
    t_wrist = float((wrist - np.array(hd)) @ np.array(u))
    for r in rigs.values():
        r["wrist_t"] = t_wrist                                    # along the hand axis from the Hand joint (explorer_details.py)
    for n in er.NAMES:
        g = "female" if n in er.WOMEN else "male"
        hx, body, rig = hands[g], bodies[n], rigs[n]
        before = len(body.data.polygons)
        mirrored = hx["P"] * np.array([-1.0, 1.0, 1.0])
        tone, removed, cuts = remove_old_hands(body, rig, t_wrist, (hx["P"], mirrored), hx["tris"])
        if mh:
            nname = "Hands_%s_Normal" % g.title()
            cimg, nimg = skin_images(n, tone, hx["skin"], tex_dir, None if hx["normal"] else nname)
            hx["normal"] = hx["normal"] or nimg
            mat = hand_material(n, cimg, hx["normal"], 1.0)
        else:
            mat = hand_material(n, color_image(n, tone, hx["mA"], hx["mB"], tex_dir, er.NAMES.index(n) + 7), hx["normal"])
        raised = raise_cuff(body, rig, "Left_", 1, t_wrist - BARE_WRIST[n]) if n in BARE_WRIST else 0.0
        PL, tucked_l = tuck_into_sleeve(hx["P"], body, rig, "Left_", 1, t_wrist)
        PR, tucked_r = tuck_into_sleeve(mirrored, body, rig, "Right_", -1, t_wrist)
        lips = close_sleeves(body, rig, (PL, PR), hx["tris"], cuts)
        if tucked_l + tucked_r == 0:                               # seen once: a build where no ray hit the sleeves
            raise RuntimeError("%s: wrist not tucked into the sleeves (tucked %d, lips %d); run again" % (n, tucked_l + tucked_r, lips))
        parts = []
        for mirror, Pp in ((False, PL), (True, PR)):
            o = hand_object("Hand_%s_%s" % (n, "R" if mirror else "L"), hx["tris"], hx["uvs"], Pp, hx["W"], rig,
                            body.data.uv_layers.active.name, mirror)
            o.data.materials.append(mat)
            parts.append(o)
        with bpy.context.temp_override(active_object=body, selected_objects=[body] + parts,
                                       selected_editable_objects=[body] + parts):
            bpy.ops.object.join()
        report["people"][n] = {"hand": g, "skin_tone": [round(float(c), 3) for c in tone], "old_hand_tris_removed": removed, "cut_past_accessory_cm_from_wrist": [None if c is None else round((c - t_wrist) * 100, 1) for c in cuts], "sleeve_lip_faces": lips, "stub_verts_tucked": tucked_l + tucked_r, "left_cuff_raised_cm": round(raised * 100, 1),
                               "tris_before": before, "tris_after": len(body.data.polygons)}
        print("hands", n, json.dumps(report["people"][n]))
    er.setup_render()
    cycles_look_restore()
    for n in er.NAMES:
        hand_shots(review, "after", n, rigs[n], bodies[n])
    for n in ("Daisuke", "Miho"):
        ed.fp_shot(review, rigs[n], bodies[n])
        os.replace(os.path.join(review, "cuff_fp.png"), os.path.join(review, "hands_fp_%s.png" % n))
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.hide_render = False
    bpy.context.scene.render.engine = "BLENDER_WORKBENCH"
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for d in [d for d in coll if d.users == 0]:
            coll.remove(d)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    with open(os.path.join(review, "hands_report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("saved", out_blend)


def cycles_look_restore():
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.30, 0.30, 0.32, 1)
    bg.inputs["Strength"].default_value = 0.9


def main():
    a = er.cli()
    if a[0] == "probe":
        probe(os.path.abspath(a[1]), os.path.abspath(a[2]))
    elif a[0] == "build":
        build(*(os.path.abspath(x) for x in a[1:6]))
    elif a[0] == "mhprobe":                              # mhprobe <makehuman_folder> <out_dir>
        mh_probe(os.path.abspath(a[1]), os.path.abspath(a[2]))
    elif a[0] == "beauty":                               # beauty <blend> <out_dir> <tag> [Names...]
        bpy.ops.wm.open_mainfile(filepath=os.path.abspath(a[1]))
        os.makedirs(a[2], exist_ok=True)
        er.setup_render()
        beauty_look()
        for n in (a[4:] or er.NAMES):
            extra = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == bpy.data.objects[n + "_Rig"]]
            beauty_shots(os.path.abspath(a[2]), a[3], n, bpy.data.objects[n + "_Rig"], bpy.data.objects[n], extra)


if __name__ == "__main__":
    main()
