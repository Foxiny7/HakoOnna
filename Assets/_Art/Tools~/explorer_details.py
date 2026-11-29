"""Explorer details on the shared rig (run after explorer_rig.py fit and explorer_hands.py build).

blender -b --factory-startup --python-exit-code 1 --python explorer_details.py -- <Explorers_Hands.blend> <Explorers.blend> <review_dir> <textures_dir>
then:  python -I explorer_sheets.py <review_dir> details

  faces  all five: the face is smoothed along the vertex normals only (Taubin), so the painted texture does not slide;
         skin is picked from the texture on the Head bone's front half, eye / brow / mouth holes are filled in, hair
         stays out; soft 3-ring edge, at most 2.5 mm
  Naoki  round thin metal glasses on the Head bone, own mesh "Naoki_Glasses" (frame + lens materials), so the game
         can hide them for the local player together with the head
  Kenta  rib cuffs pulled down over half the back of each hand (art bible 6.1), joined into his body mesh; the rib
         texture is copied from the end of the old sleeve, skin weights from the arm under the cuff
  Yuka   rolled A5 ghost-story magazine in her right back pocket (texture: explorer_magazine.py), joined into her
         body mesh as a second material; Hips above the pocket, the jeans' weights inside it; a pocket patch with the
         jeans texture bulges over its lower part
  wrist  Daisuke's digital watch, Naoki's leather-strap watch, Yuka's scrunchie: explorer_wrist.py (own objects)
"""
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform, intersect_ray_tri

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import explorer_rig as er  # noqa: E402

NAMES = er.NAMES
FACE = dict(iters=10, lam=0.5, mu=-0.53, clamp=0.0025)
GLASSES = dict(R=0.0215, wire=0.00125, tilt=7.0, outset=0.003, dz=-0.002, vertex=0.012, ear_back=0.072)
CUFF = dict(top=-0.050, palm=0.015, thumb=0.010, back=0.5, pinky=0.6, clear=0.0014, K=32, NS=12)
# from the old sleeve hem: the cuff starts at the old rib band's seam, ends 1.5 cm past the hem on the palm, 1 cm on
# the thumb side (the thumb stays out), half way to the knuckles on the back of the hand, 60 % of that on the pinky side
MAG = dict(L=0.210, W=0.148, r0=0.016, h=0.004, embed=0.05, out=0.004, lean_out=5.0, bottom_gap=0.015, bend=0.04)
# bend: below the pocket's top edge the magazine and the pocket patch blend from Hips to the jeans' own weights over
# this length, so the part in the pocket follows the thigh (paper bends) and the part above stays on the hips
POCKET = dict(x0=-0.1368, x1=-0.0414, zb=-0.1428, zt=-0.0495)   # Yuka's right back pocket from the Hips joint,
                                                               # rig space, read off a back render (2026-11-26)
HAND_PARTS = ("LowerArm", "Hand", "Thumb", "Index", "Middle", "Ring", "Little", "Pinky")
ARM_PARTS = HAND_PARTS + ("UpperArm",)


# ------------------------------------------------------------------ mesh helpers


def coords(me):
    a = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", a)
    return a.reshape(-1, 3)


def vertex_normals(me):
    n = np.empty(len(me.vertices) * 3)
    if hasattr(me, "vertex_normals"):
        me.vertex_normals.foreach_get("vector", n)
    else:
        me.vertices.foreach_get("normal", n)
    return n.reshape(-1, 3)


def edges(me):
    e = np.empty(len(me.edges) * 2, dtype=np.int64)
    me.edges.foreach_get("vertices", e)
    e = e.reshape(-1, 2)
    return np.concatenate([e[:, 0], e[:, 1]]), np.concatenate([e[:, 1], e[:, 0]])


def dilate(m, e0, e1):
    out = m.copy()
    np.logical_or.at(out, e0, m[e1])
    return out


def erode(m, e0, e1):
    return ~dilate(~m, e0, e1)


def components(mask, e0, e1):
    parent = list(range(len(mask)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    both = mask[e0] & mask[e1]
    for a, b in zip(e0[both].tolist(), e1[both].tolist()):
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[ra] = rb
    groups = {}
    for i in np.nonzero(mask)[0].tolist():
        groups.setdefault(find(i), []).append(i)
    return [np.array(g) for g in groups.values()]


def dense_weights(obj):
    W = np.zeros((len(obj.data.vertices), len(obj.vertex_groups)))
    for v in obj.data.vertices:
        for g in v.groups:
            W[v.index, g.group] = g.weight
    return W


def group_cols(obj, parts, side=""):
    return [g.index for g in obj.vertex_groups if g.name.startswith(side) and any(k in g.name for k in parts)]


def triangles(me):
    n = len(me.polygons)
    lt = np.empty(n, dtype=np.int64)
    me.polygons.foreach_get("loop_total", lt)
    if not (lt == 3).all():
        raise RuntimeError("%s: triangles expected" % me.name)
    ls = np.empty(n, dtype=np.int64)
    me.polygons.foreach_get("loop_start", ls)
    vi = np.empty(len(me.loops), dtype=np.int64)
    me.loops.foreach_get("vertex_index", vi)
    uv = np.empty(len(me.loops) * 2, dtype=np.float32)
    me.uv_layers.active.data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    idx = ls[:, None] + np.arange(3)
    return vi[idx], uv[idx]


def base_image(obj):
    mat = obj.data.materials[0]
    return next(nd.image for nd in mat.node_tree.nodes if nd.type == "TEX_IMAGE" and nd.image)


def vertex_colors(obj):
    img = base_image(obj)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    me = obj.data
    nl = len(me.loops)
    uv = np.empty(nl * 2, dtype=np.float32)
    me.uv_layers.active.data.foreach_get("uv", uv)
    uv = uv.reshape(nl, 2)
    vi = np.empty(nl, dtype=np.int64)
    me.loops.foreach_get("vertex_index", vi)
    x = np.clip((uv[:, 0] % 1.0) * w, 0, w - 1).astype(int)
    y = np.clip((uv[:, 1] % 1.0) * h, 0, h - 1).astype(int)
    c = px[y, x, :3]
    del px
    lt = np.empty(len(me.polygons), dtype=np.int64)
    me.polygons.foreach_get("loop_total", lt)
    mi = np.empty(len(me.polygons), dtype=np.int64)
    me.polygons.foreach_get("material_index", mi)
    own = np.repeat(mi, lt) == 0                         # other materials (new hands, magazine) use other textures
    acc = np.zeros((len(me.vertices), 3))
    cnt = np.zeros(len(me.vertices))
    np.add.at(acc, vi[own], c[own])
    np.add.at(cnt, vi[own], 1)
    out = acc / np.maximum(cnt, 1)[:, None]
    out[cnt == 0] = (1.0, 0.0, 1.0)                      # neither skin nor grey
    return out


def hsv(c):
    mx, mn = c.max(1), c.min(1)
    d = np.maximum(mx - mn, 1e-6)
    s = np.where(mx > 1e-6, (mx - mn) / np.maximum(mx, 1e-6), 0)
    r, g, b = c[:, 0], c[:, 1], c[:, 2]
    rm = mx == r
    gm = (mx == g) & ~rm
    bm_ = ~rm & ~gm
    h = np.zeros(len(c))
    h[rm] = ((g - b)[rm] / d[rm]) % 6
    h[gm] = (b - r)[gm] / d[gm] + 2
    h[bm_] = (r - g)[bm_] / d[bm_] + 4
    return h / 6, s, mx


def skin_of(col):
    h, s, v = hsv(col)
    return ((h < 0.12) | (h > 0.97)) & (s > 0.18) & (s < 0.75) & (v > 0.30)


def smoothstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


class Surface:
    """BVH over some triangles of a body mesh, with UV and skin-weight lookups."""

    def __init__(self, P, tri, tri_uv, W, faces):
        self.P, self.tri, self.tri_uv, self.W, self.faces = P, tri, tri_uv, W, faces
        self.bvh = BVHTree.FromPolygons([Vector(p) for p in P], [tuple(tri[f]) for f in faces])

    def corners(self, i):
        f = self.faces[i]
        return [Vector(self.P[v]) for v in self.tri[f]], [Vector((u[0], u[1], 0.0)) for u in self.tri_uv[f]]

    def weights(self, p, keep=4):
        loc, _, i, _ = self.bvh.find_nearest(p)
        (a, b, c), _ = self.corners(i)
        bc = barycentric_transform(loc, a, b, c, Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
        bc = np.clip(np.array(bc), 0, None)
        bc /= max(bc.sum(), 1e-9)
        w = bc @ self.W[self.tri[self.faces[i]]]
        top = [g for g in np.argsort(w)[::-1][:keep] if w[g] > 1e-4]
        s = sum(w[g] for g in top)
        return {int(g): float(w[g] / s) for g in top}

    def uv_face(self, rays):
        """rays: (origin, direction) per corner. Affine copy of the UVs of the one triangle the middle ray hits, so a
        face never straddles a UV seam."""
        o = sum((r[0] for r in rays), Vector()) / len(rays)
        d = sum((r[1] for r in rays), Vector()).normalized()
        loc, _, i, _ = self.bvh.ray_cast(o, d)
        if i is None:
            loc, _, i, _ = self.bvh.find_nearest(o)
        (a, b, c), (ua, ub, uc) = self.corners(i)
        out = []
        for oo, dd in rays:
            p = intersect_ray_tri(a, b, c, dd, oo, False) or loc
            q = barycentric_transform(p, a, b, c, ua, ub, uc)
            out.append((q.x, q.y))
        return out


def new_object(name, me, rig):
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.parent = rig
    o.matrix_parent_inverse = Matrix.Identity(4)
    o.matrix_basis = Matrix.Identity(4)
    mod = o.modifiers.new("Armature", "ARMATURE")
    mod.object = rig
    return o


def material(name, color, metallic=0.0, rough=0.5, alpha=1.0, image=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = rough
    if alpha < 1:
        bsdf.inputs["Alpha"].default_value = alpha
        if hasattr(m, "surface_render_method"):
            m.surface_render_method = "BLENDED"
    m.diffuse_color = (*color, alpha)
    m.metallic, m.roughness = metallic, rough
    if image is not None:
        tex = m.node_tree.nodes.new("ShaderNodeTexImage")
        tex.image = image
        m.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        m.node_tree.nodes.active = tex
    return m


def bm_layers(bm):
    uvl = bm.loops.layers.uv.active or bm.loops.layers.uv[0]
    dl = bm.verts.layers.deform.active or bm.verts.layers.deform.verify()
    return uvl, dl


# ------------------------------------------------------------------ faces


def face_region(obj, rig):
    me = obj.data
    P = coords(me)
    e0, e1 = edges(me)
    g = obj.vertex_groups.get("Head")
    wh = dense_weights(obj)[:, g.index] if g is not None else np.zeros(len(P))
    head = rig.data.bones["Head"].head_local
    eye = (Vector(rig["eye_L"]) + Vector(rig["eye_R"])) / 2
    H = (wh > 0.5) & (P[:, 1] < head.y + 0.015)
    skin = skin_of(vertex_colors(obj)) & H
    filled = 0
    for comp in components(H & ~skin, e0, e1):          # eyes, brows, mouth, nostrils; not the hair
        c = P[comp].mean(0)
        if len(comp) <= 0.08 * H.sum() and c[2] < eye.z + 0.035 and abs(c[0] - eye.x) < 0.05:
            skin[comp] = True
            filled += len(comp)
    m = erode(dilate(skin, e0, e1), e0, e1) & H
    return P, e0, e1, m, filled


def smooth_face(obj, rig):
    me = obj.data
    P, e0, e1, m, filled = face_region(obj, rig)
    w = np.zeros(len(P))
    k = m.copy()
    for _ in range(3):
        w[k] += 1 / 3
        k = erode(k, e0, e1)
    N = vertex_normals(me)
    for _ in range(2):
        acc = N.copy()
        np.add.at(acc, e0, N[e1])
        N = acc / np.maximum(np.linalg.norm(acc, axis=1, keepdims=True), 1e-9)
    deg = np.maximum(np.bincount(e0, minlength=len(P)).astype(float), 1)
    Q = P.copy()
    for _ in range(FACE["iters"]):
        for f in (FACE["lam"], FACE["mu"]):
            acc = np.zeros_like(Q)
            np.add.at(acc, e0, Q[e1])
            dn = ((acc / deg[:, None] - Q) * N).sum(1)
            Q += (f * w * dn)[:, None] * N
    d = Q - P
    n = np.linalg.norm(d, axis=1)
    d *= (np.minimum(n, FACE["clamp"]) / np.maximum(n, 1e-12))[:, None]
    er.set_coords(obj, P + d)
    n = np.linalg.norm(d, axis=1)
    sel = w > 0
    return m, {"face_verts": int(m.sum()), "holes_filled_verts": int(filled), "smoothed_verts": int(sel.sum()),
               "moved_max_mm": round(float(n.max()) * 1000, 2),
               "moved_mean_mm": round(float(n[sel].mean()) * 1000, 2) if sel.any() else 0.0}


# ------------------------------------------------------------------ glasses (Naoki)


def tube(bm, pts, r, closed, seg=6):
    n = len(pts)
    tang = []
    for i in range(n):
        a = pts[(i - 1) % n] if (closed or i > 0) else pts[i]
        b = pts[(i + 1) % n] if (closed or i < n - 1) else pts[i]
        tang.append((b - a).normalized())
    ref = Vector((0, 0, 1)) if abs(tang[0].z) < 0.9 else Vector((1, 0, 0))
    nrm = (ref - tang[0] * ref.dot(tang[0])).normalized()
    rings = []
    for i in range(n):
        if i:
            nrm = tang[i - 1].rotation_difference(tang[i]) @ nrm
            nrm = (nrm - tang[i] * nrm.dot(tang[i])).normalized()
        bi = tang[i].cross(nrm)
        rings.append([bm.verts.new(pts[i] + (nrm * math.cos(2 * math.pi * k / seg) + bi * math.sin(2 * math.pi * k / seg)) * r)
                      for k in range(seg)])
    faces = []
    for i in range(n if closed else n - 1):
        a, b = rings[i], rings[(i + 1) % n]
        for k in range(seg):
            faces.append(bm.faces.new((a[k], a[(k + 1) % seg], b[(k + 1) % seg], b[k])))
    if not closed:
        faces.append(bm.faces.new(list(reversed(rings[0]))))
        faces.append(bm.faces.new(rings[-1]))
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    return faces


def make_glasses(rig, body, face_mask):
    me = body.data
    G = GLASSES
    verts = [v.co.copy() for v in me.vertices]
    polys = [tuple(p.vertices) for p in me.polygons]
    is_face = [all(face_mask[i] for i in p) for p in polys]
    bvh = BVHTree.FromPolygons(verts, polys)
    bvh_face = BVHTree.FromPolygons(verts, [p for p, f in zip(polys, is_face) if f])

    def front(x, z):
        loc, _, i, _ = bvh.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0)))
        return (None, False) if loc is None else (loc.y, is_face[i])

    def front_face(x, z):                               # the face only: bangs may hang over the frame
        loc = bvh_face.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0)))[0]
        return None if loc is None else loc.y

    eL, eR = Vector(rig["eye_L"]), Vector(rig["eye_R"])
    mid = (eL + eR) / 2
    half = (eL - eR).length / 2 + G["outset"]
    R, wire, tilt = G["R"], G["wire"], math.radians(G["tilt"])
    cz = mid.z + G["dz"]
    lens_c = [Vector((mid.x + half, 0, cz)), Vector((mid.x - half, 0, cz))]
    eye_y = min(front_face(c.x, c.z) for c in lens_c)
    y0 = eye_y - G["vertex"]

    def rim_pt(c, a, yp, r=R):
        dz = r * math.sin(a)
        return Vector((c.x + r * math.cos(a), yp - dz * math.sin(tilt), c.z + dz * math.cos(tilt)))

    shift = 0.0                                          # keep the rim 2.5 mm off the face skin
    for c in lens_c:
        for a in np.linspace(0, 2 * math.pi, 48, endpoint=False):
            for rr in (R - 0.004, R, R + wire + 0.001):
                p = rim_pt(c, a, y0, rr)
                y = front_face(p.x, p.z)
                if y is not None:
                    shift = max(shift, p.y - (y - 0.0025))
    y0 -= shift
    bm = bmesh.new()
    frame = []
    angs = np.linspace(0, 2 * math.pi, 36, endpoint=False)
    for c in lens_c:
        frame += tube(bm, [rim_pt(c, a, y0) for a in angs], wire, True)
    pL, pR = rim_pt(lens_c[0], math.pi - 0.42, y0), rim_pt(lens_c[1], 0.42, y0)
    ny, _ = front(mid.x, (pL.z + pR.z) / 2 + 0.002)
    yb = min(y0 - 0.001, ny - 0.0035) if ny is not None else y0 - 0.001
    bridge = []
    for i in range(11):
        t = i / 10
        k = math.sin(math.pi * t)
        p = pL.lerp(pR, t)
        p.z += 0.0035 * k
        p.y = (1 - k) * p.y + k * yb
        bridge.append(p)
    frame += tube(bm, bridge, wire, False)
    temples = {}
    for sign, c, a_out in ((1, lens_c[0], 0.10), (-1, lens_c[1], math.pi - 0.10)):
        def surf_x(y, z, sign=sign):
            loc, _, i, _ = bvh.ray_cast(Vector((mid.x + sign * 0.4, y, z)), Vector((-sign, 0, 0)))
            if loc is None:
                return None
            return loc.x + sign * (0.0025 if is_face[i] else -0.0005)    # on skin, or half sunk into hair

        p0 = rim_pt(c, a_out, y0)
        p1 = p0 + Vector((sign * 0.0045, 0.0025, 0.0))
        yE, zE = eye_y + G["ear_back"], cz + 0.003
        xE = surf_x(yE, zE)
        E = Vector((xE if xE is not None else p1.x + sign * 0.01, yE, zE))
        hy = p1.y + 0.004
        xs = surf_x(hy, p1.z)
        hx = p1.x if xs is None else (max(p1.x, xs) if sign > 0 else min(p1.x, xs))
        H = Vector((hx, hy, p1.z))
        for _ in range(6):
            push = 0.0
            for t in np.linspace(0.1, 0.95, 12):
                p = H.lerp(E, t)
                xs = surf_x(p.y, p.z)
                if xs is not None:
                    push = max(push, sign * (xs - p.x) / t)
            if push <= 1e-5:
                break
            E.x += sign * push
        path = [p0, p1, H] + [H.lerp(E, t) for t in np.linspace(0.12, 1.0, 8)]
        last = E.copy()
        for k in range(1, 6):
            y, z = E.y + 0.0062 * k, E.z - 0.0019 * k * k
            xs = surf_x(y, z)
            last = Vector((xs if xs is not None else last.x, y, z))
            path.append(last)
        frame += tube(bm, path, wire, False)
        temples["left" if sign > 0 else "right"] = {
            "hinge": [round(v, 4) for v in H], "ear": [round(v, 4) for v in E],
            "length_cm": round(sum((path[i + 1] - path[i]).length for i in range(2, len(path) - 1)) * 100, 1)}
    for f in frame:
        f.smooth = True
    a24 = np.linspace(0, 2 * math.pi, 24, endpoint=False)
    for c in lens_c:
        for back in (0, 1):
            off = Vector((0, 0.0004 * back, 0))
            rings = [[bm.verts.new(rim_pt(c, a, y0, (R - 0.0006) * rf) + Vector((0, -0.0015 * (1 - rf * rf), 0)) + off)
                      for a in a24] for rf in (0.35, 0.7, 1.0)]
            cv = bm.verts.new(rim_pt(c, 0.0, y0, 0.0) + Vector((0, -0.0015, 0)) + off)
            fs = [bm.faces.new((cv, rings[0][k], rings[0][(k + 1) % 24])) for k in range(24)]
            for i in range(2):
                a, b = rings[i], rings[i + 1]
                fs += [bm.faces.new((a[k], b[k], b[(k + 1) % 24], a[(k + 1) % 24])) for k in range(24)]
            want = Vector((0, 1 if back else -1, 0))
            for f in fs:
                f.normal_update()
                if f.normal.dot(want) < 0:
                    f.normal_flip()
                f.material_index = 1
                f.smooth = True
    me_g = bpy.data.meshes.new("Naoki_Glasses")
    bm.to_mesh(me_g)
    bm.free()
    me_g.uv_layers.new(name="UVMap")
    me_g.materials.append(material("M_Explorer_Glasses_Frame", (0.50, 0.40, 0.22), metallic=1.0, rough=0.35))
    me_g.materials.append(material("M_Explorer_Glasses_Lens", (0.80, 0.86, 0.92), rough=0.05, alpha=0.18))
    o = new_object("Naoki_Glasses", me_g, rig)
    vg = o.vertex_groups.new(name="Head")
    vg.add(list(range(len(me_g.vertices))), 1.0, "REPLACE")
    return o, {"lens_radius_mm": R * 1000, "wire_radius_mm": wire * 1000, "bridge_mm": round((pL - pR).length * 1000, 1),
               "lens_to_eye_surface_mm": round((eye_y - y0) * 1000, 1), "pushed_forward_mm": round(shift * 1000, 1),
               "temples": temples, "tris": sum(len(p.vertices) - 2 for p in me_g.polygons)}


# ------------------------------------------------------------------ cuffs (Kenta)


def convex_hull(pts):
    pts = sorted(set(map(tuple, np.round(pts, 6))))
    if len(pts) < 3:
        return np.array(pts)

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])

    lower, upper = [], []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    return np.array(lower[:-1] + upper[:-1])


def ray_poly(c, d, poly):
    best = None
    for i in range(len(poly)):
        a, b = poly[i], poly[(i + 1) % len(poly)]
        e = b - a
        den = -d[0] * e[1] + e[0] * d[1]
        if abs(den) < 1e-12:
            continue
        w = a - c
        r = (-w[0] * e[1] + e[0] * w[1]) / den
        s = (d[0] * w[1] - w[0] * d[1]) / den
        if r > 0 and -1e-9 <= s <= 1 + 1e-9:
            best = r if best is None else min(best, r)
    return best


def arm_frame(rig, side, sgn):
    b = rig.data.bones
    la, hd, md = (b[side + k].head_local for k in ("LowerArm", "Hand", "MiddleProximal"))
    ix, pk = b[side + "IndexProximal"].head_local, b[side + "PinkyProximal"].head_local
    u = (md - la).normalized()
    ac = ix - pk
    ac = (ac - u * ac.dot(u)).normalized()
    e1 = u.cross(ac)
    if e1.x * sgn < 0:
        e1 = -e1                                         # back of the hand: away from the body
    return hd, u, e1, u.cross(e1), (md - hd).dot(u)


def make_cuffs(body, rig):
    me = body.data
    P = coords(me)
    W = dense_weights(body)
    tri, tri_uv = triangles(me)
    _, sat, _ = hsv(vertex_colors(body))
    grey = sat < 0.14
    own = np.empty(len(me.polygons), dtype=np.int64)
    me.polygons.foreach_get("material_index", own)
    own = own == 0
    bm = bmesh.new()
    bm.from_mesh(me)
    uvl, dl = bm_layers(bm)
    K, NS = CUFF["K"], CUFF["NS"]
    th = np.linspace(0, 2 * np.pi, K, endpoint=False)
    dirs = np.stack([np.cos(th), np.sin(th)], 1)
    report = {}
    for side, sgn in (("Left_", 1), ("Right_", -1)):
        hd, u, e1, e2, t_knu = arm_frame(rig, side, sgn)
        sel = W[:, group_cols(body, HAND_PARTS, side)].sum(1) >= 0.5
        t = (P - np.array(hd)) @ np.array(u)
        g = sel & grey & (t > -0.10) & (t < 0.10)
        t_hem = float(np.percentile(t[g], 98))           # where the old sleeve ends
        top, palm = t_hem + CUFF["top"], t_hem + CUFF["palm"]
        back = t_hem + CUFF["back"] * (t_knu - t_hem)    # half way from the old hem to the knuckles
        tsg = 1.0 if (rig.data.bones[side + "ThumbProximal"].head_local - hd).dot(e2) > 0 else -1.0
        thumb_end, pinky_end = t_hem + CUFF["thumb"], palm + CUFF["pinky"] * (back - palm)
        ctrl = [(0, back), (40, back), (90, thumb_end), (180, palm), (270, pinky_end), (320, back), (360, back)]
        tab = np.interp(np.arange(360), [p[0] for p in ctrl], [p[1] for p in ctrl])
        for _ in range(400):                             # ~15 degree soft corners
            tab = (np.roll(tab, 1) + 2 * tab + np.roll(tab, -1)) / 4

        def t_end(a, tab=tab, tsg=tsg):                  # a from the back of the hand towards e2
            d = (math.degrees(a) * tsg) % 360.0
            i = int(d) % 360
            w = d - int(d)
            return tab[i] * (1 - w) + tab[(i + 1) % 360] * w

        surf = Surface(P, tri, tri_uv, W, np.nonzero(sel[tri].all(1))[0])
        surf_uv = Surface(P, tri, tri_uv, W, np.nonzero(sel[tri].all(1) & own)[0])   # the sleeve, not the grafted hand
        ts = np.arange(top - 0.015, back + 0.0151, 0.005)
        rad = np.zeros((len(ts), K))
        rel = P - np.array(hd)
        q1, q2 = rel @ np.array(e1), rel @ np.array(e2)
        cen = np.full((len(ts), 2), np.nan)              # centre of each cross-section: the bone line can sit off
        for i, t0 in enumerate(ts):                      # centre (it touches the palm on the grafted hands)
            m = sel & (np.abs(t - t0) < 0.008)
            if m.sum() >= 6:
                cen[i] = [(q1[m].max() + q1[m].min()) / 2, (q2[m].max() + q2[m].min()) / 2]
        ok = ~np.isnan(cen[:, 0])
        for j in range(2):
            cen[~ok, j] = np.interp(np.nonzero(~ok)[0], np.nonzero(ok)[0], cen[ok, j])
        for _ in range(2):
            cen[1:-1] = (cen[:-2] + 2 * cen[1:-1] + cen[2:]) / 4

        def c_at(tq, cen=cen, ts=ts):
            return np.array([np.interp(tq, ts, cen[:, 0]), np.interp(tq, ts, cen[:, 1])])

        for i, t0 in enumerate(ts):                      # cross-sections: rays towards the centre, convex hull
            c0 = hd + u * t0 + e1 * cen[i, 0] + e2 * cen[i, 1]
            pts = []
            for k in range(K):
                radial = e1 * dirs[k, 0] + e2 * dirs[k, 1]
                loc = surf.bvh.ray_cast(c0 + radial * 0.15, -radial, 0.15)[0]
                if loc is not None:
                    q = loc - c0
                    pts.append((q.dot(e1), q.dot(e2)))
            if len(pts) >= 3:
                hull = convex_hull(np.array(pts))
                rad[i] = [ray_poly(np.zeros(2), dirs[k], hull) or 0.0 for k in range(K)]
        for i in range(len(ts)):
            ok = rad[i] > 0
            if ok.any() and not ok.all():
                rad[i, ~ok] = np.interp(np.nonzero(~ok)[0], np.nonzero(ok)[0], rad[i, ok], period=K)
        good = (rad > 0).all(1)
        for i in range(len(ts)):
            if not good[i]:
                j = np.nonzero(good)[0]
                rad[i] = rad[j[np.argmin(np.abs(j - i))]]
        raw = rad.copy()                                 # every arm vertex under the cuff stays inside it
        q1 = q1 - np.interp(t, ts, cen[:, 0])
        q2 = q2 - np.interp(t, ts, cen[:, 1])
        rv, av = np.hypot(q1, q2), np.arctan2(q2, q1)
        for vi in np.nonzero(sel & (t >= ts[0]) & (t <= ts[-1]))[0]:
            if t[vi] > t_end(av[vi]) + 0.003:
                continue
            fi = (t[vi] - ts[0]) / 0.005
            gk = (av[vi] % (2 * math.pi)) / (2 * math.pi) * K
            for i in {int(math.floor(fi)), min(int(math.ceil(fi)), len(ts) - 1)}:
                for k in {int(math.floor(gk)) % K, int(math.ceil(gk)) % K}:
                    raw[i, k] = max(raw[i, k], rv[vi])
        rad = raw.copy()                                 # smoothing only lifts: the fabric bridges hollows
        for _ in range(2):
            rad = np.maximum(raw, (np.roll(rad, 1, 1) + 2 * rad + np.roll(rad, -1, 1)) / 4)
        sm = rad.copy()
        sm[1:-1] = (rad[:-2] + 2 * rad[1:-1] + rad[2:]) / 4
        rad = np.maximum(raw, sm)

        def r_at(tq, a, rad=rad, ts=ts):
            f = min(max((tq - ts[0]) / 0.005, 0.0), len(ts) - 1.0001)
            i = int(f)
            w = f - i
            gk = (a % (2 * math.pi)) / (2 * math.pi) * K
            k = int(gk) % K
            v = gk - int(gk)
            k1 = (k + 1) % K
            r0 = rad[i, k] * (1 - v) + rad[i, k1] * v
            r1 = rad[i + 1, k] * (1 - v) + rad[i + 1, k1] * v
            return r0 * (1 - w) + r1 * w

        def radial_of(a, e1=e1, e2=e2):
            return e1 * math.cos(a) + e2 * math.sin(a)

        def pos(s, a, inset, hd=hd, u=u, top=top, e1=e1, e2=e2):
            tq = top + s * (t_end(a) - top)
            r = r_at(tq, a) + CUFF["clear"] + 0.0015 * (1 - s) + 0.0010 * math.sin(3 * a + 1.3) * s ** 3 - inset
            c = c_at(tq)
            return hd + u * tq + e1 * c[0] + e2 * c[1] + radial_of(a) * r

        src0, src1 = t_hem - 0.046, t_hem - 0.004        # the old rib band: its texture goes onto the new cuff

        def src_ray(s, a, hd=hd, u=u, src0=src0, src1=src1, e1=e1, e2=e2):
            tq = src0 + s * (src1 - src0)
            radial = radial_of(a)
            c = c_at(tq)
            return hd + u * tq + e1 * c[0] + e2 * c[1] + radial * (r_at(tq, a) + 0.03), -radial

        angs = [2 * math.pi * k / K for k in range(K)]
        lip_in = CUFF["clear"] + 0.0015 + 0.001

        def vert(s, a, inset, surf=surf):
            p = pos(s, a, inset)
            v = bm.verts.new(p)
            for gi, w in surf.weights(p).items():
                v[dl][gi] = w
            return (v, s, a)

        outer = [[vert(i / NS, a, 0.0) for a in angs] for i in range(NS + 1)]
        inner = [[vert(i / NS, a, 0.0025) for a in angs] for i in range(NS // 2, NS + 1)]
        lip = [vert(0.0, a, lip_in) for a in angs]
        made = []

        def quad(cs, expect, smooth=True, made=made):
            f = bm.faces.new([c[0] for c in cs])
            f.smooth = smooth
            f.material_index = 0
            f.normal_update()
            if f.normal.dot(expect) < 0:
                f.normal_flip()
            made.append((f, cs))

        for i in range(NS):
            for k in range(K):
                k1 = (k + 1) % K
                quad((outer[i][k], outer[i][k1], outer[i + 1][k1], outer[i + 1][k]), radial_of(angs[k] + math.pi / K))
        for j in range(len(inner) - 1):
            for k in range(K):
                k1 = (k + 1) % K
                quad((inner[j][k], inner[j][k1], inner[j + 1][k1], inner[j + 1][k]), -radial_of(angs[k] + math.pi / K))
        for k in range(K):
            k1 = (k + 1) % K
            quad((outer[NS][k], outer[NS][k1], inner[-1][k1], inner[-1][k]), u, False)
            quad((outer[0][k], outer[0][k1], lip[k1], lip[k]), -u, False)
        for f, cs in made:
            uvs = surf_uv.uv_face([src_ray(s, a) for _, s, a in cs])
            m = {c[0]: uv for c, uv in zip(cs, uvs)}
            for lp in f.loops:
                lp[uvl].uv = m[lp.vert]
        poke, n_poke = 0.0, 0                            # old arm vertices that would show through the cuff
        for vi in np.nonzero(sel & (t > top + 0.003))[0]:
            tq = float(t[vi])
            a = float(av[vi])
            te = t_end(a)
            if tq > te - 0.003:
                continue
            s = (tq - top) / (te - top)
            d = float(rv[vi]) - (r_at(tq, a) + CUFF["clear"] + 0.0015 * (1 - s) - 0.001)
            if d > 0:
                n_poke += 1
                poke = max(poke, d)
        report[side.strip("_")] = {
            "old_hem_cm": round(t_hem * 100, 1), "knuckles_cm": round(t_knu * 100, 1),
            "cuff_from_cm": round(top * 100, 1), "ends_palm_cm": round(palm * 100, 1), "ends_back_cm": round(back * 100, 1),
            "ends_thumb_cm": round(thumb_end * 100, 1), "ends_pinky_cm": round(pinky_end * 100, 1),
            "min_radius_mm": round(float(rad.min()) * 1000, 1), "poking_verts": n_poke, "poke_max_mm": round(poke * 1000, 2),
            "faces": len(made)}
    bm.to_mesh(me)
    bm.free()
    me.update()
    return report


# ------------------------------------------------------------------ magazine (Yuka)


def spiral_angle(width, r0, h):
    """Total spiral angle of a sheet of this width rolled from radius r0, thickness h (outer face arc length)."""
    a1, a2 = r0 + 0.92 * h, h / (4 * math.pi)
    return (-a1 + math.sqrt(a1 * a1 + 4 * a2 * width)) / (2 * a2)


def make_magazine(body, rig, img_path):
    me = body.data
    M = MAG
    P = coords(me)
    W = dense_weights(body)
    tri, tri_uv = triangles(me)
    keep = W[:, group_cols(body, ARM_PARTS)].sum(1) < 0.5
    surf = Surface(P, tri, tri_uv, W, np.nonzero(keep[tri].all(1))[0])
    hips = rig.data.bones["Hips"].head_local
    x0, x1 = hips.x + POCKET["x0"], hips.x + POCKET["x1"]
    zb, zt = hips.z + POCKET["zb"], hips.z + POCKET["zt"]
    Phi = spiral_angle(M["W"], M["r0"], M["h"])
    R = M["r0"] + M["h"] * Phi / (2 * math.pi) + 0.92 * M["h"]

    def back_y(x, z):
        loc = surf.bvh.ray_cast(Vector((x, 1.0, z)), Vector((0, -1, 0)))[0]
        if loc is None:
            raise RuntimeError("no body behind (%.3f, %.3f)" % (x, z))
        return loc.y

    xc = (x0 + x1) / 2 - M["out"]
    A = Vector((xc, back_y(xc, zt) + R * (1 - M["embed"]), zt))   # axis point at the pocket's top edge
    beta = math.radians(M["lean_out"])

    def axes(alpha):
        c = Vector((-math.tan(beta), math.tan(alpha), 1.0)).normalized()
        eb = (Vector((0, 1, 0)) - c * c.y).normalized()
        return c, eb.cross(c), eb

    def clearance(c, ea, eb, s0, s1):
        """How far the roll stays behind the body's back surface (jeans, jacket hem), measured from behind."""
        worst = 1.0
        for s in np.arange(s0, s1 + 1e-9, 0.005):
            for k in range(16):
                a = 2 * math.pi * k / 16
                p = A + c * s + (ea * math.cos(a) + eb * math.sin(a)) * R
                loc = surf.bvh.ray_cast(Vector((p.x, 1.0, p.z)), Vector((0, -1, 0)))[0]
                if loc is not None:
                    worst = min(worst, p.y - loc.y)
        return worst

    for deg in range(3, 31):                             # least backward lean that clears the jacket
        c, ea, eb = axes(math.radians(deg))
        s_b = (zb + M["bottom_gap"] - A.z) / c.z
        s_t = s_b + M["L"]
        worst = clearance(c, ea, eb, 0.02, s_t)
        if worst >= 0.002:
            break
    grp = body.vertex_groups.get("Hips") or body.vertex_groups.new(name="Hips")
    img = bpy.data.images.load(img_path)
    img.name = "Yuka_Magazine"
    img.pack()
    me.materials.append(material("M_Explorer_Yuka_Magazine", (1.0, 1.0, 1.0), rough=0.65, image=img))
    mi = len(me.materials) - 1
    bm = bmesh.new()
    bm.from_mesh(me)
    uvl, dl = bm_layers(bm)
    O = A + c * s_b
    NP, NZ = max(20, int(round(Phi / (2 * math.pi) * 24))), 7

    def pocket_weights(p, flat=0.0):
        """Hips above the pocket's top edge, the jeans' weights deeper in (flat = 1: the jeans' weights anyway)."""
        b = max(smoothstep(zt, zt - M["bend"], p.z), flat)
        if b <= 0.0:
            return {grp.index: 1.0}
        w = {g: b * x for g, x in surf.weights(p).items()}
        w[grp.index] = w.get(grp.index, 0.0) + (1 - b)
        return w
    psis = np.linspace(0, Phi, NP + 1)
    zs = np.linspace(0, M["L"], NZ + 1)
    phi0 = math.pi / 2 - Phi / 2                         # the cover's middle faces backwards

    def spiral(ps, z, outer):
        r = M["r0"] + M["h"] * ps / (2 * math.pi) + (0.92 * M["h"] if outer else 0.0)
        a = ps + phi0
        return O + c * z + (ea * math.cos(a) + eb * math.sin(a)) * r

    Og = [[bm.verts.new(spiral(ps, z, True)) for z in zs] for ps in psis]
    Ig = [[bm.verts.new(spiral(ps, z, False)) for z in zs] for ps in psis]
    mag_verts = [v for row in Og + Ig for v in row]
    for v in mag_verts:
        for g, x in pocket_weights(v.co).items():
            v[dl][g] = x
    mag_faces = []

    def face(vs, uvs, expect, smooth):
        f = bm.faces.new(vs)
        f.material_index = mi
        f.smooth = smooth
        f.normal_update()
        if f.normal.dot(expect) < 0:
            f.normal_flip()
        m = dict(zip(vs, uvs))
        for lp in f.loops:
            lp[uvl].uv = m[lp.vert]
        mag_faces.append(f)

    V0 = 1 - 724 / 1024                                  # cover rows in the atlas (explorer_magazine.py)

    def vc(z):
        return V0 + (1 - V0) * z / M["L"]

    for i in range(NP):
        am = (psis[i] + psis[i + 1]) / 2 + phi0
        rad = ea * math.cos(am) + eb * math.sin(am)
        u0, u1 = psis[i] / Phi, psis[i + 1] / Phi
        for j in range(NZ):
            z0, z1 = zs[j], zs[j + 1]
            face([Og[i][j], Og[i + 1][j], Og[i + 1][j + 1], Og[i][j + 1]],
                 [(0.5 * u0, vc(z0)), (0.5 * u1, vc(z0)), (0.5 * u1, vc(z1)), (0.5 * u0, vc(z1))], rad, True)
            face([Ig[i][j], Ig[i + 1][j], Ig[i + 1][j + 1], Ig[i][j + 1]],
                 [(0.5 + 0.5 * u0, vc(z0)), (0.5 + 0.5 * u1, vc(z0)), (0.5 + 0.5 * u1, vc(z1)), (0.5 + 0.5 * u0, vc(z1))],
                 -rad, True)
        for j, sg in ((0, -1), (NZ, 1)):
            face([Og[i][j], Og[i + 1][j], Ig[i + 1][j], Ig[i][j]],
                 [(u0, 0.25), (u1, 0.25), (u1, 0.02), (u0, 0.02)], c * sg, False)
    for i, sg in ((0, -1), (NP, 1)):
        a = psis[i] + phi0
        tang = (-ea * math.sin(a) + eb * math.cos(a)) * sg
        for j in range(NZ):
            v0, v1 = 0.02 + 0.96 * j / NZ, 0.02 + 0.96 * (j + 1) / NZ
            face([Og[i][j], Og[i][j + 1], Ig[i][j + 1], Ig[i][j]], [(v0, 0.25), (v1, 0.25), (v1, 0.02), (v0, 0.02)],
                 tang, False)
    vidx = {v: k for k, v in enumerate(mag_verts)}
    mbvh = BVHTree.FromPolygons([v.co.copy() for v in mag_verts], [[vidx[v] for v in f.verts] for f in mag_faces])
    # pocket patch: a membrane over the magazine, pinned to the jeans on the sides and bottom, open at the top
    NX, NZP = 14, 11
    xs, zz = np.linspace(x0, x1, NX + 1), np.linspace(zb, zt, NZP + 1)
    YB, BR = np.zeros((NZP + 1, NX + 1)), np.zeros((NZP + 1, NX + 1))
    for j, z in enumerate(zz):
        for i, x in enumerate(xs):
            YB[j, i] = back_y(x, z)
            loc = mbvh.ray_cast(Vector((x, 1.0, z)), Vector((0, -1, 0)))[0]
            if loc is not None:
                BR[j, i] = max(0.0, loc.y + 0.0025 - YB[j, i])
    base = 0.0012
    B = np.maximum(BR, base)
    for _ in range(600):
        avg = B.copy()
        avg[1:-1, 1:-1] = (B[:-2, 1:-1] + B[2:, 1:-1] + B[1:-1, :-2] + B[1:-1, 2:]) / 4
        avg[-1, 1:-1] = (B[-2, 1:-1] + B[-1, :-2] + B[-1, 2:]) / 3
        B = np.maximum(np.maximum(BR, avg), base)
        B[0, :] = base
        B[:, 0] = base
        B[:, -1] = base
    sheets = ([], [])
    for j in range(NZP + 1):
        rows = ([], [])
        for i in range(NX + 1):
            w = pocket_weights(Vector((xs[i], YB[j, i], zz[j])), flat=1.0 - smoothstep(0.003, 0.012, B[j, i]))
            for row, off in zip(rows, (0.0, -0.0008)):
                v = bm.verts.new(Vector((xs[i], YB[j, i] + B[j, i] + off, zz[j])))
                for g, x in w.items():
                    v[dl][g] = x
                row.append(v)
        for sh_, row in zip(sheets, rows):
            sh_.append(row)
    down = Vector((0, -1, 0))
    for j in range(NZP):
        for i in range(NX):
            cells = ((j, i), (j, i + 1), (j + 1, i + 1), (j + 1, i))
            uvs = surf.uv_face([(Vector((xs[ii], 1.0, zz[jj])), down) for jj, ii in cells])
            for sh_, flip in zip(sheets, (True, False)):        # outer sheet faces backwards (+y)
                vs = [sh_[jj][ii] for jj, ii in cells]
                uu = list(uvs)
                if flip:
                    vs, uu = vs[::-1], uu[::-1]
                f = bm.faces.new(vs)
                f.material_index = 0
                f.smooth = True
                m = dict(zip(vs, uu))
                for lp in f.loops:
                    lp[uvl].uv = m[lp.vert]
    bm.to_mesh(me)
    bm.free()
    me.update()
    top = O + c * M["L"]
    return {"turns": round(Phi / (2 * math.pi), 2), "outer_radius_mm": round(R * 1000, 1),
            "lean_back_deg": deg, "lean_out_deg": M["lean_out"], "length_cm": round(M["L"] * 100, 1),
            "out_of_pocket_cm": round(s_t * 100, 1), "clearance_mm": round(worst * 1000, 1),
            "pocket_bulge_max_mm": round(float(B.max()) * 1000, 1),
            "top_local": list(top), "mid_local": list(A + c * (s_t * 0.5)), "pocket_top_local": list(A)}


# ------------------------------------------------------------------ renders


def world(rig, p):
    return rig.matrix_world @ Vector(p)


def eye_mid(rig):
    return world(rig, (Vector(rig["eye_L"]) + Vector(rig["eye_R"])) / 2)


def reset_pose(rig):
    for pb in rig.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()


def shot(review, name, loc, target, rx=420, ry=420, lens=50, ortho=None, clip=None):
    cam = er.camera(loc, target, ortho=ortho, lens=lens)
    if clip:
        cam.data.clip_start = clip
    er.shoot(cam, os.path.join(review, name + ".png"), rx, ry)


def face_shots(review, tag, n, rig, body):
    sh = bpy.context.scene.display.shading
    tgt = eye_mid(rig) + Vector((0, 0, -0.03))
    a = math.radians(38)
    er.only([body])
    for mode, ct in (("tex", "TEXTURE"), ("clay", "SINGLE")):
        sh.color_type = ct
        shot(review, "face_%s_%s_%s_front" % (n, tag, mode), tgt + Vector((0, -0.78, 0)), tgt, lens=85)
        shot(review, "face_%s_%s_%s_34" % (n, tag, mode),
             tgt + Vector((0.78 * math.sin(a), -0.78 * math.cos(a), 0.05)), tgt, lens=85)
    sh.color_type = "TEXTURE"


def cuff_shots(review, tag, rig, body):
    hd, u, e1, e2, _ = arm_frame(rig, "Left_", 1)
    c = world(rig, hd + u * 0.05)
    sh = bpy.context.scene.display.shading
    er.only([body])
    views = [("back", e1), ("palm", -e1), ("thumb", e2)] if tag == "after" else [("back", e1)]
    for v, d in views:
        sh.show_backface_culling = v == "palm"
        shot(review, "cuff_%s_%s" % (tag, v), c + d * 0.36 + Vector((0, 0, 0.02)), c, lens=70, clip=0.05)
    sh.show_backface_culling = False


def fp_shot(review, rig, body):
    spec = {}
    for side, sx in (("Left_", 1), ("Right_", -1)):
        spec[side + "UpperArm"] = Vector((0.22 * sx, -0.80, -0.56)).normalized()
        spec[side + "LowerArm"] = Vector((-0.14 * sx, -0.97, 0.18)).normalized()
        spec[side + "Hand"] = Vector((-0.10 * sx, -0.98, 0.10)).normalized()
    er.aim_pose(rig, spec, Vector())
    arms = body.copy()
    arms.data = body.data.copy()
    arms.name = "FP_Arms"
    bpy.context.scene.collection.objects.link(arms)
    keep = dense_weights(arms)[:, group_cols(arms, ARM_PARTS)].sum(1) >= 0.5
    bm = bmesh.new()
    bm.from_mesh(arms.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not all(keep[v.index] for v in f.verts)], context="FACES")
    bm.to_mesh(arms.data)
    bm.free()
    er.only([arms])
    e = eye_mid(rig)
    cam = Vector((e.x, e.y, 1.58))                       # the game camera height
    shot(review, "cuff_fp", cam, cam + Vector((0, -1, -0.36)), 960, 540, lens=20, clip=0.05)
    me = arms.data
    bpy.data.objects.remove(arms, do_unlink=True)
    bpy.data.meshes.remove(me)
    reset_pose(rig)


def glasses_shots(review, rig, body, glasses):
    tgt = eye_mid(rig)
    er.only([body, glasses])
    a = math.radians(40)
    shot(review, "glasses_front", tgt + Vector((0, -0.6, 0.0)), tgt, lens=85)
    shot(review, "glasses_34", tgt + Vector((0.6 * math.sin(a), -0.6 * math.cos(a), 0.04)), tgt, lens=85)
    shot(review, "glasses_side", tgt + Vector((0.6, 0.04, 0.0)), tgt + Vector((0, 0.04, 0)), lens=85)
    shot(review, "glasses_back34", tgt + Vector((0.42, 0.30, 0.06)), tgt + Vector((0.03, 0.03, 0)), lens=85)
    shot(review, "glasses_bust", tgt + Vector((0.55, -1.3, 0.1)), tgt + Vector((0, 0, -0.15)), lens=50)


def magazine_shots(review, rig, body, info):
    top, mid = world(rig, info["top_local"]), world(rig, info["mid_local"])
    hips = world(rig, rig.data.bones["Hips"].head_local)
    er.only([body])
    shot(review, "mag_back_full", Vector((hips.x, 15, 0.9)), Vector((hips.x, 0, 0.9)), 540, 1080, ortho=1.9)
    shot(review, "mag_back", mid + Vector((-0.28, 0.75, 0.10)), mid, lens=60)
    shot(review, "mag_side", mid + Vector((-0.80, 0.32, 0.06)), mid, lens=60)
    shot(review, "mag_top", top + Vector((-0.20, 0.32, 0.30)), top + Vector((0, 0, -0.03)), lens=60)
    spec, off = er.crouch_spec(rig)
    er.aim_pose(rig, spec, off)
    t = rig.matrix_world @ rig.pose.bones["Hips"].head + Vector((-0.09 * rig.scale.x, 0.06, 0.0))
    shot(review, "mag_crouch_side", t + Vector((-0.85, 0.40, 0.10)), t, lens=50)
    shot(review, "mag_crouch_back", t + Vector((-0.30, 0.85, 0.35)), t, lens=50)
    reset_pose(rig)


# ------------------------------------------------------------------ main


def main():
    a = er.cli()
    src, out_blend, review, tex_dir = (os.path.abspath(x) for x in a[:4])
    os.makedirs(review, exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=src)
    er.setup_render()
    sh = bpy.context.scene.display.shading
    sh.single_color = (0.78, 0.76, 0.73)
    rigs = {n: bpy.data.objects[n + "_Rig"] for n in NAMES}
    bodies = {n: bpy.data.objects[n] for n in NAMES}
    for n in NAMES:
        reset_pose(rigs[n])
    report = {"faces": {}}
    for n in NAMES:
        face_shots(review, "before", n, rigs[n], bodies[n])
    cuff_shots(review, "before", rigs["Kenta"], bodies["Kenta"])
    masks = {}
    for n in NAMES:
        masks[n], report["faces"][n] = smooth_face(bodies[n], rigs[n])
        print("face", n, json.dumps(report["faces"][n]))
        face_shots(review, "after", n, rigs[n], bodies[n])
    import explorer_wrist as ew                         # here: it reads the bodies while they are still all triangles
    _, report["wrist"] = ew.build_all(rigs, bodies, tex_dir)
    glasses, report["glasses"] = make_glasses(rigs["Naoki"], bodies["Naoki"], masks["Naoki"])
    print("glasses", json.dumps(report["glasses"]))
    report["cuffs"] = make_cuffs(bodies["Kenta"], rigs["Kenta"])
    print("cuffs", json.dumps(report["cuffs"]))
    report["magazine"] = make_magazine(bodies["Yuka"], rigs["Yuka"], os.path.join(tex_dir, "Yuka_Magazine.png"))
    print("magazine", json.dumps(report["magazine"]))
    glasses_shots(review, rigs["Naoki"], bodies["Naoki"], glasses)
    cuff_shots(review, "after", rigs["Kenta"], bodies["Kenta"])
    fp_shot(review, rigs["Kenta"], bodies["Kenta"])
    magazine_shots(review, rigs["Yuka"], bodies["Yuka"], report["magazine"])
    for n in NAMES:
        reset_pose(rigs[n])
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.hide_render = False
    sh.color_type = "TEXTURE"
    report["tris"] = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons)
                      for o in bpy.data.objects if o.type == "MESH"}
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    with open(os.path.join(review, "details_report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("saved", out_blend, json.dumps(report["tris"]))


if __name__ == "__main__":
    main()
