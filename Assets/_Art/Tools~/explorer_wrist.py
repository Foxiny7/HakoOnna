"""Wrist accessories as real geometry (2026-11-28): the Tripo watches and the wrist scrunchie were too blurry, so
explorer_hands.py removes them and this file models new ones after reference pictures.

explorer_details.py calls build_all(), so they end up in Explorers.blend. For working on them alone:

blender -b --factory-startup --python-exit-code 1 --python explorer_wrist.py -- <Explorers_Hands.blend> <out_dir> [tag] [Names]
    builds them on the hands file, writes the textures into <out_dir> and renders close-ups (nothing is saved);
    given Explorers.blend, which already has them, it only renders (tag "final" feeds explorer_sheets.py wrist)

  Daisuke  black resin digital watch, left wrist: "Daisuke_Watch" (LCD 21:47, four steel buttons, ribbed strap)
  Naoki    round steel watch, off-white dial, brown stitched leather strap, left wrist: "Naoki_Watch"
  Yuka     spare black scrunchie on the left wrist: "Yuka_Scrunchie"

Each is its own skinned object (one material, one colour texture; watches also a mask: R metallic, A smoothness,
the scrunchie a normal map). Watches ride rigidly on Left_LowerArm; the scrunchie takes the skin's own weights.
Local frame of a watch, in mm: x along the arm towards the fingers (3 o'clock), y towards 12 o'clock (the little
finger's side on a left wrist), z out of the back of the wrist, origin under the middle of the case.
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

WATCH_T = -0.0147        # middle of a watch from the wrist joint, along the hand axis (m): on the narrowest part
SCRUNCHIE_T = -0.0035    # the scrunchie slides down to where the hand widens
TEX = 1024
STRIP_A, STRIP_B = (0.0, 0.1875), (0.1875, 0.1875)     # (u0, du): strap halves, full height of the texture
DIAL = (448, 512, 512)                                 # x, y, size in pixels: the watch face


# ------------------------------------------------------------------ the wrist


class Wrist:
    """The bare skin of one forearm: sections, the frame a watch sits in, weights."""

    def __init__(self, body, rig, side="Left_", sgn=1):
        me = body.data
        P = ed.coords(me)
        tri, tri_uv = ed.triangles(me)
        mi = np.empty(len(me.polygons), dtype=np.int64)
        me.polygons.foreach_get("material_index", mi)
        skin = [i for i, m in enumerate(me.materials) if m.name.startswith("M_Explorer_Hands")]
        W = ed.dense_weights(body)
        arm = W[:, ed.group_cols(body, ed.ARM_PARTS, side)].sum(1) >= 0.5
        faces = np.nonzero(np.isin(mi, skin) & arm[tri].all(1))[0]
        if not len(faces):
            raise RuntimeError("%s: no new hand skin on %s (run explorer_hands.py first)" % (body.name, side))
        self.surf = ed.Surface(P, tri, tri_uv, W, faces)
        self.groups = [g.name for g in body.vertex_groups]
        self.side = side
        self.hd, self.u0, self.e10, _, _ = ed.arm_frame(rig, side, sgn)
        self.t_wrist = float(rig["wrist_t"])

    def ring(self, c, u, a, b, K=96):
        pts = []
        for k in range(K):
            ang = 2 * math.pi * k / K
            hit = self.surf.bvh.ray_cast(c, a * math.cos(ang) + b * math.sin(ang), 0.09)[0]
            if hit is None:
                raise RuntimeError("wrist section: a ray left the arm")
            pts.append(hit)
        return pts

    def frame(self, t):
        """Centre of the arm at t (from the Hand joint along the hand axis), the arm's own direction there, the
        flat (back of the wrist) direction and the across direction."""
        u, e1 = self.u0, self.e10
        e2 = u.cross(e1)
        c0 = self.hd + u * t - e1 * 0.010

        def centre(c, ax, a, b):
            for _ in range(3):
                pts = self.ring(c, ax, a, b, 48)
                c = sum(pts, Vector()) / len(pts)
            return c

        ca, cb = centre(c0 - u * 0.011, u, e1, e2), centre(c0 + u * 0.011, u, e1, e2)
        ax = (cb - ca).normalized()
        e1 = (e1 - ax * e1.dot(ax)).normalized()
        e2 = ax.cross(e1)
        c = centre((ca + cb) / 2, ax, e1, e2)
        pts = self.ring(c, ax, e1, e2)
        Q = np.array([[(p - c).dot(e1), (p - c).dot(e2)] for p in pts])
        _, vec = np.linalg.eigh(np.cov(Q.T))
        minor = vec[:, 0] * (1 if vec[0, 0] > 0 else -1)
        turn = math.atan2(minor[1], minor[0])
        turn = max(-math.radians(18), min(math.radians(18), turn))     # the flat of the wrist, near the hand's back
        f1 = (e1 * math.cos(turn) + e2 * math.sin(turn)).normalized()
        return c, ax, f1, ax.cross(f1), math.degrees(turn)

    def hull(self, c, u, e1, e2, offsets, clear, extra=()):
        """Convex outline (a along e1, b along e2, mm) of the arm over the given offsets along it, grown by clear."""
        pts = []
        for dx in offsets:
            for p in self.ring(c + u * dx, u, e1, e2):
                a, b = (p - c).dot(e1) * 1000, (p - c).dot(e2) * 1000
                r = math.hypot(a, b)
                pts.append((a * (r + clear) / r, b * (r + clear) / r))
        pts += list(extra)
        return ed.convex_hull(np.array(pts))

    def weights(self, p):
        return {self.groups[g]: w for g, w in self.surf.weights(p).items()}


def strap_path(hull, Lp, Lm):
    """From the lug at +b the long way round (under the wrist) to the lug at -b."""
    a0 = math.atan2(Lp[1], Lp[0])
    rel = (np.arctan2(hull[:, 1], hull[:, 0]) - a0) % (2 * math.pi)
    rel[rel > 2 * math.pi - 1e-6] = 0.0
    end = (math.atan2(Lm[1], Lm[0]) - a0) % (2 * math.pi)
    keep = rel <= end + 1e-6
    pts = hull[keep][np.argsort(rel[keep])]
    pts[0], pts[-1] = Lp, Lm
    return pts


class Path:
    def __init__(self, pts, a0, step=0.5, smooth=14):
        pts = np.asarray(pts, dtype=np.float64)
        seg = np.linalg.norm(np.diff(pts, axis=0), axis=1)
        s = np.concatenate([[0.0], np.cumsum(seg)])
        ss = np.linspace(0, s[-1], int(s[-1] / step) + 1)
        p = np.stack([np.interp(ss, s, pts[:, 0]), np.interp(ss, s, pts[:, 1])], 1)
        for _ in range(smooth):
            p[1:-1] = (p[:-2] + 2 * p[1:-1] + p[2:]) / 4
        self.p, self.a0 = p, a0
        self.s = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
        self.S = float(self.s[-1])
        under = p[:, 0] < 0
        self.s_palm = float(self.s[under][np.argmin(np.abs(p[under, 1]))])

    def _pt(self, s):
        return np.array([np.interp(s, self.s, self.p[:, 0]), np.interp(s, self.s, self.p[:, 1])])

    def at(self, s):
        sc = min(max(s, 0.0), self.S)
        t = self._pt(min(sc + 0.6, self.S)) - self._pt(max(sc - 0.6, 0.0))
        t /= np.linalg.norm(t)
        pos = self._pt(sc)
        n = np.array([t[1], -t[0]])
        if n @ pos < 0:
            n = -n
        return pos + t * (s - sc), t, n

    def frame(self, s):
        """Local mm: point on the strap's inner line, outward normal, direction of travel."""
        pos, t, n = self.at(s)
        return Vector((0, -pos[1], pos[0] - self.a0)), Vector((0, -n[1], n[0])), Vector((0, -t[1], t[0]))


# ------------------------------------------------------------------ mesh building (local mm)


def loft(bm, uvl, rings, uv, caps=(True, True), wrap=False):
    """Quads between closed rings of equal length. uv: one (u, v) for everything, or uv(i, k, j, p) for ring i,
    column k (between vertex k and k+1; -1 on a cap), vertex j (-1 the cap's middle), local point p."""
    m, n = len(rings), len(rings[0])
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    faces = []

    def UV(i, k, j, p):
        return uv(i, k, j, p) if callable(uv) else uv

    for i in range(m if wrap else m - 1):
        i2 = (i + 1) % m
        for k in range(n):
            k2 = (k + 1) % n
            f = bm.faces.new((vr[i][k], vr[i][k2], vr[i2][k2], vr[i2][k]))
            for lp, (ii, jj) in zip(f.loops, ((i, k), (i, k2), (i + 1, k2), (i + 1, k))):
                lp[uvl].uv = UV(ii, k, jj, rings[ii % m][jj])
            faces.append(f)
    if not wrap:
        for i, on in ((0, caps[0]), (m - 1, caps[1])):
            if not on:
                continue
            cp = sum(rings[i], Vector()) / n
            c = bm.verts.new(cp)
            for k in range(n):
                k2 = (k + 1) % n
                f = bm.faces.new((c, vr[i][k], vr[i][k2]))
                for lp, (jj, p) in zip(f.loops, ((-1, cp), (k, rings[i][k]), (k2, rings[i][k2]))):
                    lp[uvl].uv = UV(i, -1, jj, p)
                faces.append(f)
    return faces


class Build:
    """One accessory: a bmesh in local mm, closed parts with outward normals, sharp edges by angle per part."""

    def __init__(self):
        self.bm = bmesh.new()
        self.uvl = self.bm.loops.layers.uv.new("UVMap")
        self.thr = {}

    def part(self, faces, sharp=32.0, uv=None):
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        vol = sum(f.verts[0].co.dot(f.verts[i].co.cross(f.verts[i + 1].co)) for f in faces for i in range(1, len(f.verts) - 1))
        if vol < 0:
            for f in faces:
                f.normal_flip()
        for f in faces:
            self.thr[f] = sharp
            if uv is not None:
                for lp in f.loops:
                    lp[self.uvl].uv = uv
        return faces

    def loft(self, rings, uv, sharp=32.0, **kw):
        return self.part(loft(self.bm, self.uvl, rings, uv, **kw), sharp)

    def tube(self, pts, r, closed, uv, seg=6):
        return self.part(ed.tube(self.bm, pts, r, closed, seg), 60.0, uv)

    def finish(self, name, M):
        bm = self.bm
        bm.normal_update()
        for f in bm.faces:
            f.smooth = True
        for e in bm.edges:
            if len(e.link_faces) == 2:
                e.smooth = e.calc_face_angle() < math.radians(self.thr.get(e.link_faces[0], 32.0))
        bmesh.ops.transform(bm, matrix=M, verts=bm.verts)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        return me


def rrect(hx, hy, r, z, nc=4):
    r = min(r, hx, hy)
    pts = []
    for sx, sy, a0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
        for i in range(nc + 1):
            a = math.radians(a0 + 90.0 * i / nc)
            pts.append(Vector((sx * (hx - r) + r * math.cos(a), sy * (hy - r) + r * math.sin(a), z)))
    return pts


def circle(r, z, n=32):
    return [Vector((r * math.cos(2 * math.pi * k / n), r * math.sin(2 * math.pi * k / n), z)) for k in range(n)]


def placed(rings, origin, x, y, z):
    """Rings built round the local z axis, moved into another frame."""
    M = Matrix((x, y, z)).transposed()
    return [[Vector(origin) + M @ p for p in r] for r in rings]


def box(build, a, b, half_w, z0, th, uv):
    """A flat bar from a to b (x, y), half_w wide, z0 .. z0 + th."""
    d = (Vector(b) - Vector(a)).normalized()
    w = Vector((-d.y, d.x)) * half_w
    ring = [Vector(a) - w, Vector(b) - w, Vector(b) + w, Vector(a) + w]
    return build.loft([[Vector((p.x, p.y, z)) for p in ring] for z in (z0, z0 + th)], uv, 40.0)


def band(build, path, rows, strip, sw_side, length):
    """A strap half: closed 8-point sections along the path. rows: dicts s (along the path), d (from its lug),
    th, w, lift. The outer face maps into the strip (u across, v = d / length), the rest is one flat colour."""
    rings, xn = [], []
    for r in rows:
        p, n, _ = path.frame(r["s"])
        w, th = r["w"], r["th"]
        bv = min(0.55, th * 0.3, w * 0.2)
        prof = [(-w / 2 + bv, 0), (w / 2 - bv, 0), (w / 2, bv), (w / 2, th - bv), (w / 2 - bv, th), (-w / 2 + bv, th),
                (-w / 2, th - bv), (-w / 2, bv)]
        rings.append([p + n * (r["lift"] + h) + Vector((x, 0, 0)) for x, h in prof])
        xn.append([x / (w / 2) for x, _ in prof])
    u0, du = strip

    def uv(i, k, j, p):
        if k in (3, 4, 5):
            x = xn[i][j]
            return (u0 + du * (0.5 + (0.42 * x if abs(x) < 0.999 else 0.46 * x)), rows[i]["d"] / length)
        if k in (2, 6):
            return (u0 + du * (0.97 if k == 2 else 0.03), rows[i]["d"] / length)
        return sw_side

    return build.loft(rings, uv, 50.0)


def cylinder(build, origin, axis, r, length, uv, n=10, sink=1.0, dome=0.35):
    axis = Vector(axis).normalized()
    x = axis.orthogonal().normalized()
    y = axis.cross(x)
    rings = [circle(r, -sink, n), circle(r, length - dome, n), circle(r - dome, length, n)]
    return build.loft(placed(rings, origin, x, y, axis), uv, 40.0)


# ------------------------------------------------------------------ textures


class Canvas:
    """Colour + metallic + smoothness, y up, painted through signed distances in mm."""

    def __init__(self, n, rgb, met=0.0, smo=0.3):
        self.n = n
        self.rgb = np.empty((n, n, 3))
        self.rgb[:] = rgb
        self.met = np.full((n, n), float(met))
        self.smo = np.full((n, n), float(smo))
        self.slot = 0

    def paint(self, at, sdf, box, rgb=None, met=None, smo=None, alpha=1.0):
        """at = (ox, oy, px per mm); sdf(x, y) in mm; box = (x0, y0, x1, y1) in mm."""
        ox, oy, s = at
        x0, x1 = max(0, int(ox + box[0] * s) - 2), min(self.n, int(ox + box[2] * s) + 3)
        y0, y1 = max(0, int(oy + box[1] * s) - 2), min(self.n, int(oy + box[3] * s) + 3)
        if x1 <= x0 or y1 <= y0:
            return
        yy, xx = np.mgrid[y0:y1, x0:x1]
        a = np.clip(0.5 - sdf((xx + 0.5 - ox) / s, (yy + 0.5 - oy) / s) * s, 0, 1) * alpha
        if rgb is not None:
            self.rgb[y0:y1, x0:x1] = self.rgb[y0:y1, x0:x1] * (1 - a[..., None]) + np.asarray(rgb) * a[..., None]
        if met is not None:
            self.met[y0:y1, x0:x1] = self.met[y0:y1, x0:x1] * (1 - a) + met * a
        if smo is not None:
            self.smo[y0:y1, x0:x1] = self.smo[y0:y1, x0:x1] * (1 - a) + smo * a

    def swatch(self, rgb, met=0.0, smo=0.3):
        """A flat 64 px square; returns the UV of its middle."""
        x = 448 + 72 * (self.slot % 8)
        y = 64 + 72 * (self.slot // 8)
        self.slot += 1
        self.rgb[y:y + 64, x:x + 64] = rgb
        self.met[y:y + 64, x:x + 64] = met
        self.smo[y:y + 64, x:x + 64] = smo
        return ((x + 32) / self.n, (y + 32) / self.n)

    def images(self, name, tex_dir):
        col = save_image(name + "_Color", np.concatenate([self.rgb, np.ones((self.n, self.n, 1))], 2), tex_dir)
        z = np.zeros((self.n, self.n))
        mask = save_image(name + "_Mask", np.stack([self.met, z, z, self.smo], 2), tex_dir, True)
        return col, mask


def save_image(name, arr, tex_dir, non_color=False):
    old = bpy.data.images.get(name)
    if old is not None:
        bpy.data.images.remove(old)
    h, w = arr.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.alpha_mode = "CHANNEL_PACKED"
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(np.clip(arr, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = os.path.join(tex_dir, name + ".png")
    img.file_format = "PNG"
    img.save()
    img.pack()
    return img


def sd_box(cx, cy, hx, hy, r=0.0):
    def f(x, y):
        qx, qy = np.abs(x - cx) - (hx - r), np.abs(y - cy) - (hy - r)
        return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r
    return f


def sd_circle(cx, cy, r):
    return lambda x, y: np.hypot(x - cx, y - cy) - r


def sd_seg(ax, ay, bx, by, w):
    def f(x, y):
        px, py, dx, dy = x - ax, y - ay, bx - ax, by - ay
        h = np.clip((px * dx + py * dy) / (dx * dx + dy * dy), 0, 1)
        return np.hypot(px - dx * h, py - dy * h) - w / 2
    return f


def sd_union(fs):
    return lambda x, y: np.minimum.reduce([f(x, y) for f in fs])


def vnoise(rng, h, w, cell):
    g = rng.random((h // cell + 3, w // cell + 3))
    ys, xs = np.arange(h) / cell, np.arange(w) / cell
    y0, x0 = ys.astype(int), xs.astype(int)
    fy, fx = (ys - y0)[:, None], (xs - x0)[None, :]
    fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    return (g[y0][:, x0] * (1 - fy) * (1 - fx) + g[y0 + 1][:, x0] * fy * (1 - fx)
            + g[y0][:, x0 + 1] * (1 - fy) * fx + g[y0 + 1][:, x0 + 1] * fy * fx)


def strip_grid(cv, strip, width, length):
    """Pixel block of a strap strip and, per pixel, mm across the strap face (0 in the middle) and mm from the lug."""
    x0, x1 = int(round(strip[0] * cv.n)), int(round((strip[0] + strip[1]) * cv.n))
    X = ((np.arange(x0, x1) + 0.5) / cv.n - strip[0]) / strip[1]
    xmm = np.broadcast_to(((X - 0.5) / 0.42 * width / 2)[None, :], (cv.n, x1 - x0))
    ymm = np.broadcast_to(((np.arange(cv.n) + 0.5) / cv.n * length)[:, None], (cv.n, x1 - x0))
    return slice(x0, x1), xmm, ymm


def material(name, color, mask=None, normal=None, rough=0.6, normal_strength=1.0):
    old = bpy.data.materials.get(name)
    if old is not None:
        bpy.data.materials.remove(old)
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = rough
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = color
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if mask is not None:                                   # Unity URP: metallic map, R metallic, A smoothness
        tm = nt.nodes.new("ShaderNodeTexImage")
        tm.image = mask
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(tm.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
        inv = nt.nodes.new("ShaderNodeMath")
        inv.operation = "SUBTRACT"
        inv.inputs[0].default_value = 1.0
        nt.links.new(tm.outputs["Alpha"], inv.inputs[1])
        nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])
    if normal is not None:
        tn = nt.nodes.new("ShaderNodeTexImage")
        tn.image = normal
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = normal_strength
        nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    nt.nodes.active = tex
    return m


def skinned(name, me, rig, mat, weights):
    """weights: a bone name for everything, or a list of {bone: weight} per vertex."""
    old = bpy.data.objects.get(name)
    if old is not None:
        bpy.data.objects.remove(old, do_unlink=True)
    me.materials.append(mat)
    o = ed.new_object(name, me, rig)
    if isinstance(weights, str):
        o.vertex_groups.new(name=weights).add(list(range(len(me.vertices))), 1.0, "REPLACE")
    else:
        for i, ws in enumerate(weights):
            for b, w in ws.items():
                (o.vertex_groups.get(b) or o.vertex_groups.new(name=b)).add([i], w, "REPLACE")
    return o


# ------------------------------------------------------------------ watches


def seat(wr, half_x, half_w, lug_b, lug_z):
    """Where a watch sits: frame, the height of the case's underside, the strap's line round the wrist."""
    c, u, e1, e2, turn = wr.frame(wr.t_wrist + WATCH_T)
    case = wr.hull(c, u, e1, e2, [k * half_x * 0.001 for k in (-1, -0.5, 0, 0.5, 1)], 0.0)
    a0 = float(case[:, 0].max()) + 0.3
    Lp, Lm = (a0 + lug_z, lug_b), (a0 + lug_z, -lug_b)
    hull = wr.hull(c, u, e1, e2, [k * half_w * 0.001 for k in (-1, 0, 1)], 0.7, (Lp, Lm))
    path = Path(strap_path(hull, Lp, Lm), a0)
    M = Matrix.Translation(c + e1 * (a0 * 0.001)) @ (Matrix((u, -e2, e1)).transposed() * 0.001).to_4x4()
    info = {"turned_deg": round(turn, 1), "wrist_mm": [round(float(np.ptp(case[:, 1])), 1), round(float(np.ptp(case[:, 0])), 1)],
            "strap_mm": round(path.S, 1), "under_wrist_at_mm": round(path.s_palm, 1)}
    return path, M, (c, u, e1, e2), info


def strap_rows(path, lug_w, end_w, th0, th1, tail, over, ribs=None):
    """Rows for both halves. B starts at the +b lug (6 o'clock), passes under the wrist and lies over A for `tail`;
    A starts at the -b lug (12 o'clock) and ends at the buckle. ribs = (from, to, period, groove, depth) near a lug."""
    sp, S = path.s_palm, path.S

    def shape(d):
        k = ed.smoothstep(0.0, 24.0, d)
        return dict(th=th0 + (th1 - th0) * k, w=lug_w + (end_w - lug_w) * k)

    def dists(end):
        out, d = [], 0.0
        if ribs:
            r0, r1, per, gr, depth = ribs
            out.append((0.0, 0.0))
            g = r0
            while g + gr <= r1:
                out += [(g, 0.0), (g + 0.3, depth), (g + gr - 0.3, depth), (g + gr, 0.0)]
                g += per
            d = out[-1][0]
        else:
            out.append((0.0, 0.0))
        while d + 2.4 < end - 0.5:
            d += 2.4
            out.append((d, 0.0))
        return out

    B = []
    LB = sp + tail
    for d, cut in dists(LB - 4.0):
        r = shape(d)
        B.append(dict(s=d, d=d, th=r["th"] - cut, w=r["w"], lift=over * ed.smoothstep(sp - 6.0, sp + 1.5, d)))
    for d, k in ((LB - 4.0, 1.0), (LB - 2.0, 0.88), (LB - 0.7, 0.62), (LB, 0.3)):       # rounded tip
        B.append(dict(s=d, d=d, th=th1, w=end_w * k, lift=over))
    A = []
    LA = S - sp - 3.0
    for d, cut in dists(LA) + [(LA, 0.0)]:
        r = shape(d)
        A.append(dict(s=S - d, d=d, th=r["th"] - cut, w=r["w"], lift=0.0))
    return A, B, LA, LB


def buckle(build, path, w, thB, over, uv, wire=0.85):
    """Steel frame hinged on the end of A; B passes under its far bar and over the hinge; the pin lies on B."""
    sp = path.s_palm

    def P(s, x, h):
        p, n, _ = path.frame(s)
        return p + n * h + Vector((x, 0, 0))

    sf, sh = sp - 5.5, sp + 3.0
    hf = over * ed.smoothstep(sp - 6.0, sp + 1.5, sf) + thB + wire * 0.9
    hh = 1.1
    hw = w / 2 + 1.5
    ch = 1.3
    pts = [P(sf, -hw + ch, hf), P(sf, hw - ch, hf), P(sf + ch, hw, hf - 0.2), P(sh - ch, hw, hh + 0.2), P(sh, hw - ch, hh),
           P(sh, -hw + ch, hh), P(sh - ch, -hw, hh + 0.2), P(sf + ch, -hw, hf - 0.2)]
    build.tube(pts, wire, True, uv)
    top = over + thB
    build.tube([P(sp + 2.2, 0, top - 0.3), P(sp + 0.5, 0, top + 0.45), P(sf + 1.0, 0, hf + 0.35), P(sf - 0.9, 0, hf + 0.75)],
               0.6, False, uv, 5)


def keeper(build, path, s, w, total, uv, length=4.6):
    p, n, t = path.frame(s)
    hy = total / 2 + 0.95
    rings = [rrect(w / 2 + 0.8, hy - 0.3, 1.0, -length / 2), rrect(w / 2 + 1.1, hy, 1.2, -length / 2 + 0.5),
             rrect(w / 2 + 1.1, hy, 1.2, length / 2 - 0.5), rrect(w / 2 + 0.8, hy - 0.3, 1.0, length / 2)]
    build.loft(placed(rings, p + n * (total / 2), Vector((1, 0, 0)), t.cross(Vector((1, 0, 0))), t), uv, 50.0)


SEG7 = {"0": "abcdef", "1": "bc", "2": "abged", "3": "abgcd", "4": "fgbc", "5": "afgcd", "6": "afgecd", "7": "abc",
        "8": "abcdefg", "9": "abfgcd"}


def seg7(x0, y0, w, h, tk, which):
    """Segments of one digit as rounded boxes (mm)."""
    g, r = 0.09, tk * 0.32
    hl, vl = w / 2 - tk * 0.62 - g, h / 4 - tk * 0.56 - g
    spec = {"a": (w / 2, h - tk / 2, hl, tk / 2), "g": (w / 2, h / 2, hl, tk / 2), "d": (w / 2, tk / 2, hl, tk / 2),
            "f": (tk / 2, h * 0.75 - tk * 0.06, tk / 2, vl), "b": (w - tk / 2, h * 0.75 - tk * 0.06, tk / 2, vl),
            "e": (tk / 2, h * 0.25 + tk * 0.06, tk / 2, vl), "c": (w - tk / 2, h * 0.25 + tk * 0.06, tk / 2, vl)}
    return [sd_box(x0 + spec[k][0], y0 + spec[k][1], spec[k][2], spec[k][3], r) for k in which]


def digital_watch(body, rig, tex_dir):
    """Daisuke: black resin digital sports watch."""
    hx, hy, bx, by = 15.0, 16.5, 11.4, 10.8
    gx, gy = bx - 2.1, by - 2.1                                    # the glass
    wr = Wrist(body, rig)
    path, M, fr, info = seat(wr, hx, 11.0, hy - 1.6, 0.6)
    cv = Canvas(TEX, (0.045, 0.045, 0.05), 0.0, 0.36)
    cv.swatch((0.045, 0.045, 0.05), 0.0, 0.36)
    rng = np.random.default_rng(11)
    gr = vnoise(rng, 256, 256, 2)                                  # moulded resin: fine grain, a little dust
    dust = (vnoise(rng, 256, 256, 1) > 0.93) * 0.035
    cv.rgb[256:512, 448:704] = np.array((0.045, 0.045, 0.05)) * (0.80 + 0.4 * gr)[..., None] + dust[..., None]
    cv.smo[256:512, 448:704] = 0.30 + 0.12 * gr
    cv.met[256:512, 448:704] = 0.0

    def resin(p):
        return ((448 + 128 + p.x * 6.4) / TEX, (256 + 128 + p.y * 6.4) / TEX)

    resin_dark = cv.swatch((0.03, 0.03, 0.034), 0.0, 0.28)
    steel = cv.swatch((0.62, 0.62, 0.60), 1.0, 0.62)
    dx, dy, dn = DIAL
    sc = dn / (2 * max(gx, gy))
    at = (dx + dn / 2, dy + dn / 2, sc)

    def face_uv(i, k, j, p):
        if k == -1 and i > 0:
            return ((at[0] + p.x * sc) / TEX, (at[1] + p.y * sc) / TEX)
        return resin(p)

    b = Build()
    prof = [(hx - 2.2, hy - 2.2, 5.5, 0.0), (hx - 0.5, hy - 0.5, 6.6, 0.6), (hx, hy, 7.0, 1.7), (hx, hy, 7.0, 6.0),
            (hx - 1.1, hy - 1.1, 6.2, 7.2), (bx + 0.8, by + 0.8, 4.6, 7.3), (bx, by, 4.0, 8.7), (bx - 0.45, by - 0.45, 3.7, 9.1),
            (bx - 1.8, by - 1.8, 2.6, 9.1), (gx, gy, 2.0, 8.5)]
    b.loft([rrect(*p) for p in prof], face_uv, 34.0)
    for sx in (1, -1):                                             # four steel buttons
        for y in (6.2, -6.2):
            cylinder(b, (sx * (hx - 0.2), y, 3.9), (sx, 0, 0), 1.45, 1.7, steel)
    A, B, LA, LB = strap_rows(path, 22.0, 17.0, 4.3, 2.2, 27.0, 2.45, ribs=(2.6, 33.0, 3.6, 1.3, 0.7))
    length = LB + 1.0
    band(b, path, B, STRIP_B, resin_dark, length)
    band(b, path, A, STRIP_A, resin_dark, length)
    buckle(b, path, 17.0, 2.2, 2.45, steel)
    keeper(b, path, path.s_palm + 13.0, 17.0, 2.45 + 2.2, resin_dark)
    # textures: the strap halves
    for strip, holes in ((STRIP_A, ()), (STRIP_B, [path.s_palm + 2.0 + 5.0 * k for k in range(-3, 5)])):
        sl, xmm, ymm = strip_grid(cv, strip, 17.0, length)
        n = vnoise(rng, cv.n, sl.stop - sl.start, 5)
        cv.rgb[:, sl] = np.array((0.045, 0.045, 0.05)) * (0.86 + 0.28 * n)[..., None]
        cv.smo[:, sl] = 0.30 + 0.10 * n
        px = cv.n / length
        for hy_ in holes:                                         # square adjustment holes with a moulded rim
            d = np.maximum(np.abs(xmm) - 1.25, np.abs(ymm - hy_) - 1.0)
            rim = np.clip(0.5 - (d - 0.45) * px, 0, 1)[..., None]
            cv.rgb[:, sl] = cv.rgb[:, sl] * (1 - 0.5 * rim) + np.array((0.075, 0.075, 0.08)) * 0.5 * rim
            hole = np.clip(0.5 - d * px, 0, 1)[..., None]
            cv.rgb[:, sl] = cv.rgb[:, sl] * (1 - hole) + np.array((0.008, 0.008, 0.01)) * hole
            cv.smo[:, sl] = cv.smo[:, sl] * (1 - hole[..., 0]) + 0.1 * hole[..., 0]
    # the face: black glass with the LCD window
    lcd, ink, ghost = (0.57, 0.61, 0.52), (0.09, 0.105, 0.09), (0.47, 0.51, 0.43)
    cv.paint(at, sd_box(0, 0, gx + 1, gy + 1), (-gx - 1, -gy - 1, gx + 1, gy + 1), (0.022, 0.022, 0.026), 0.0, 0.86)
    cv.paint(at, sd_box(0, 0.2, 7.95, 5.45, 1.1), (-9, -6, 9, 6), (0.20, 0.21, 0.19), 0.0, 0.86)
    cv.paint(at, sd_box(0, 0.2, 7.7, 5.2, 0.9), (-9, -6, 9, 6), lcd, 0.0, 0.86)
    yy, xx = np.mgrid[0:dn, 0:dn]                                  # the glass shades the top of the LCD
    shade = np.clip(1 - ((dy + dn / 2 + 5.4 * sc) - (yy + dy)) / (1.1 * sc), 0, 1) * 0.22
    inside = sd_box(0, 0.2, 7.7, 5.2, 0.9)((xx + dx + 0.5 - at[0]) / sc, (yy + dy + 0.5 - at[1]) / sc) < 0
    cv.rgb[dy:dy + dn, dx:dx + dn] *= (1 - shade * inside)[..., None]
    w, h, tk, gap = 2.45, 5.1, 0.62, 0.85
    xs = [-6.75, -6.75 + w + gap, 0.95, 0.95 + w + gap]
    y0, k = -2.35, math.tan(math.radians(7))

    def sheared(f):
        return lambda x, y: f(x - (y - 0.2) * k, y)

    box_all = (-8, -3.2, 8, 3.6)
    for x0, ch in zip(xs, "2147"):
        cv.paint(at, sheared(sd_union(seg7(x0, y0, w, h, tk, "abcdefg"))), box_all, ghost, alpha=0.2)
        cv.paint(at, sheared(sd_union(seg7(x0, y0, w, h, tk, SEG7[ch]))), box_all, ink)
    cx = (xs[1] + w + xs[2]) / 2
    cv.paint(at, sheared(sd_union([sd_box(cx, y0 + h * 0.31, 0.33, 0.33, 0.08), sd_box(cx, y0 + h * 0.69, 0.33, 0.33, 0.08)])),
             box_all, ink)
    col, mask = cv.images("Watch_Daisuke", tex_dir)
    me = b.finish("Daisuke_Watch", M)
    o = skinned("Daisuke_Watch", me, rig, material("M_Explorer_Watch_Daisuke", col, mask), wr.side + "LowerArm")
    o["seat"] = [x for v in fr for x in v]                          # centre of the arm, along, back of the wrist, across
    info.update(tris=len(me.polygons), case_mm=[2 * hx, 2 * hy, 9.1], strap_mm_wide=[22.0, 17.0])
    return o, info


def analogue_watch(body, rig, tex_dir):
    """Naoki: round steel watch on a brown stitched leather strap."""
    R, rd, lug_y = 15.5, 13.1, 16.9
    w0, w1 = 16.0, 14.0
    wr = Wrist(body, rig)
    path, M, fr, info = seat(wr, R, 8.0, lug_y, 0.5)
    leather, edge, suede, thread = (0.30, 0.165, 0.085), (0.16, 0.085, 0.045), (0.36, 0.24, 0.15), (0.74, 0.68, 0.55)
    cv = Canvas(TEX, (0.63, 0.63, 0.61), 1.0, 0.6)
    steel = cv.swatch((0.63, 0.63, 0.61), 1.0, 0.6)
    steel_hi = cv.swatch((0.70, 0.70, 0.68), 1.0, 0.82)
    black = cv.swatch((0.03, 0.03, 0.035), 0.0, 0.5)
    sw_suede = cv.swatch(suede, 0.0, 0.15)
    sw_leather = cv.swatch(leather, 0.0, 0.3)
    dx, dy, dn = DIAL
    sc = dn / (2 * rd)
    at = (dx + dn / 2, dy + dn / 2, sc)

    def case_uv(i, k, j, p):
        if k == -1:
            return ((at[0] + p.x * sc) / TEX, (at[1] + p.y * sc) / TEX) if i > 0 else steel
        return steel_hi if i in (5, 6, 7) and k >= 0 else steel

    b = Build()
    prof = [(12.2, 0.0), (14.7, 0.5), (R, 1.6), (R, 4.6), (R - 0.3, 5.3), (14.7, 6.3), (14.0, 6.9), (13.4, 6.9), (rd, 6.0)]
    b.loft([circle(r, z) for r, z in prof], case_uv, 30.0, caps=(True, True))
    cylinder(b, (R - 0.3, 0, 3.1), (1, 0, 0), 2.0, 2.6, steel, n=12, sink=0.8, dome=0.4)      # crown
    for sx in (1, -1):                                             # four lugs
        for sy in (1, -1):
            x = sx * (w0 / 2 + 1.25)
            rings = []
            for y, z0, z1, hw in ((10.5, 0.7, 5.0, 1.2), (14.8, 0.3, 4.5, 1.2), (17.2, 0.0, 3.5, 1.05), (18.5, 0.25, 2.3, 0.8)):
                rings.append([Vector((x - hw, sy * y, z0)), Vector((x + hw, sy * y, z0)), Vector((x + hw, sy * y, z1)),
                              Vector((x - hw, sy * y, z1))])
            b.loft(rings, steel, 28.0)
    for ang, ln, hw, tail, z in ((304.5, 7.4, 0.55, 1.6, 6.22), (54.0, 11.3, 0.4, 1.9, 6.42), (204.0, 11.8, 0.13, 3.2, 6.6)):
        a = math.radians(ang)
        d = Vector((math.sin(a), math.cos(a)))
        box(b, -d * tail, d * ln, hw, z, 0.12, black)
    b.loft([circle(0.85, 6.0, 12), circle(0.85, 6.72, 12), circle(0.55, 6.82, 12)], black, 40.0)
    A, B, LA, LB = strap_rows(path, w0, w1, 2.9, 2.0, 30.0, 2.25)
    length = LB + 1.0
    band(b, path, B, STRIP_B, sw_suede, length)
    band(b, path, A, STRIP_A, sw_suede, length)
    buckle(b, path, w1, 2.0, 2.25, steel)
    for ds in (8.5, 18.5):
        keeper(b, path, path.s_palm + ds, w1, 2.25 + 2.0, sw_leather, 3.6)
    # textures: leather with stitching
    rng = np.random.default_rng(5)
    for strip, holes in ((STRIP_A, ()), (STRIP_B, [path.s_palm + 2.0 + 6.0 * k for k in range(-2, 4)])):
        sl, xmm, ymm = strip_grid(cv, strip, 15.0, length)
        nx = sl.stop - sl.start
        grain = 0.45 * vnoise(rng, cv.n, nx, 2) + 0.35 * vnoise(rng, cv.n, nx, 5) + 0.2 * vnoise(rng, cv.n, nx, 19)
        ax = np.abs(xmm)
        burn = 1 - 0.30 * np.clip((ax - 5.2) / 2.3, 0, 1)
        rgb = np.array(leather) * ((0.74 + 0.5 * grain) * burn)[..., None]
        rgb = np.where((ax > 7.5)[..., None], np.array(edge), rgb)
        smo = 0.24 + 0.16 * grain
        px = cv.n / length
        dash = np.abs((ymm - 3.0) % 3.0 - 1.1) - 1.0                 # 2 mm stitches, 1 mm apart, along both edges
        d = np.maximum(np.abs(ax - 6.0) - 0.26, dash)
        d = np.where(ymm < 3.0, 9.0, d)
        bar = np.maximum(np.abs(ymm - 3.0) - 0.26, np.abs((xmm + 6.0) % 3.0 - 1.1) - 1.0)        # across, near the lug
        d = np.minimum(d, np.where(ax < 6.3, bar, 9.0))
        dent = np.clip(0.5 - (d - 0.35) * px, 0, 1)[..., None]
        rgb = rgb * (1 - 0.35 * dent)
        st = np.clip(0.5 - d * px, 0, 1)[..., None]
        rgb = rgb * (1 - st) + np.array(thread) * (0.85 + 0.3 * vnoise(rng, cv.n, nx, 3))[..., None] * st
        smo = smo * (1 - st[..., 0]) + 0.12 * st[..., 0]
        for hy_ in holes:
            dh = np.hypot(xmm, ymm - hy_) - 0.85
            rim = np.clip(0.5 - (dh - 0.4) * px, 0, 1)[..., None]
            rgb = rgb * (1 - 0.3 * rim)
            hole = np.clip(0.5 - dh * px, 0, 1)[..., None]
            rgb = rgb * (1 - hole) + np.array((0.04, 0.025, 0.015)) * hole
        cv.rgb[:, sl], cv.smo[:, sl], cv.met[:, sl] = rgb, smo, 0.0
    # the dial
    dial, mark = (0.83, 0.82, 0.77), (0.07, 0.07, 0.075)
    cv.paint(at, sd_circle(0, 0, rd + 0.6), (-rd - 1, -rd - 1, rd + 1, rd + 1), dial, 0.0, 0.8)
    yy, xx = np.mgrid[0:dn, 0:dn]
    rr = np.hypot(xx + 0.5 - dn / 2, yy + 0.5 - dn / 2) / sc
    cv.rgb[dy:dy + dn, dx:dx + dn] *= (1 - 0.10 * np.clip((rr - 10.5) / 2.6, 0, 1) ** 2)[..., None]   # shade under the rim
    ticks, batons = [], []
    for i in range(60):
        a = math.radians(i * 6)
        s_, c_ = math.sin(a), math.cos(a)
        if i % 5:
            ticks.append(sd_seg(s_ * 11.5, c_ * 11.5, s_ * 12.15, c_ * 12.15, 0.13))
        else:
            batons.append(sd_seg(s_ * 9.0, c_ * 9.0, s_ * 12.1, c_ * 12.1, 0.5))
    full = (-rd, -rd, rd, rd)
    cv.paint(at, sd_union(ticks), full, (0.25, 0.25, 0.25))
    cv.paint(at, sd_union(batons), full, mark)
    col, mask = cv.images("Watch_Naoki", tex_dir)
    me = b.finish("Naoki_Watch", M)
    o = skinned("Naoki_Watch", me, rig, material("M_Explorer_Watch_Naoki", col, mask), wr.side + "LowerArm")
    o["seat"] = [x for v in fr for x in v]
    info.update(tris=len(me.polygons), case_mm=[2 * R, 6.9], strap_mm_wide=[w0, w1])
    return o, info


# ------------------------------------------------------------------ scrunchie


def fold(X, Y):
    """Gathers of the fabric, 0 in a crease .. 1 on a ridge; X round the wrist, Y round the tube, both 0 .. 1."""
    tp = 2 * math.pi
    Xw = X + 0.010 * np.sin(tp * 3 * X + 0.7) + 0.006 * np.sin(tp * 7 * X + 2.3) + 0.004 * np.sin(tp * 11 * X + 4.1)   # uneven
    lean = 0.32 * np.sin(tp * 2 * X + 1.1) + 0.22 * np.sin(tp * 5 * X + 3.0)       # each gather leans its own way
    a = np.abs(np.sin(math.pi * 23 * Xw + lean * np.sin(tp * Y) + 0.18 * np.sin(tp * (2 * Y + 4 * X)))) ** 0.6
    b = np.abs(np.sin(math.pi * 37 * Xw + 1.3 + 0.8 * lean * np.sin(tp * Y + 1.0))) ** 0.9
    mix = 0.34 + 0.18 * np.cos(tp * Y)                             # small gathers between the big ones, more at the skin
    return a * (1 - mix * (1 - b))


def scrunchie(body, rig, tex_dir):
    """Yuka: a spare black fabric scrunchie."""
    r0, K, NP = 10.6, 156, 12
    wr = Wrist(body, rig)
    c, u, e1, e2, turn = wr.frame(wr.t_wrist + SCRUNCHIE_T)
    hull = wr.hull(c, u, e1, e2, (0.0,), 0.0)
    th = np.arange(K) / K * 2 * math.pi
    rh = np.array([ed.ray_poly(np.zeros(2), np.array([math.cos(t), math.sin(t)]), hull) for t in th])
    for _ in range(3):
        rh = (np.roll(rh, 1) + 2 * rh + np.roll(rh, -1)) / 4
    X = np.arange(K) / K
    amp = 0.80 + 0.20 * np.sin(2 * math.pi * 3 * X + 1.0)
    puff = 1 + 0.09 * np.sin(2 * math.pi * 4 * X + 0.3) + 0.06 * np.sin(2 * math.pi * 9 * X + 1.9)
    side = 1.3 * np.sin(2 * math.pi * 2 * X + 0.5) + 0.7 * np.sin(2 * math.pi * 5 * X + 2.0)      # it does not lie in a plane
    rings, cols = [], []
    for i in range(K):
        d = e1 * math.cos(th[i]) + e2 * math.sin(th[i])
        ring = []
        for j in range(NP):
            Y = j / NP
            ph = 2 * math.pi * Y
            rho = r0 * puff[i] * (0.68 + 0.38 * amp[i] * float(fold(np.array(X[i]), np.array(Y))))
            rad = rh[i] + 0.70 * r0 * 0.9 - rho * 0.9 * math.cos(ph)       # phi = 0 faces the skin
            ax = side[i] + rho * 1.15 * math.sin(ph)
            q = c + u * (ax * 0.001)
            hit = wr.surf.bvh.ray_cast(q, d, 0.09)[0]
            if hit is not None:
                rad = max(rad, (hit - q).length * 1000 + 0.35)             # pressed flat on the skin, never inside it
            ring.append(Vector((ax, rad * math.cos(th[i]), rad * math.sin(th[i]))))      # local: x along, (y, z) section
        rings.append(ring)
        cols.append(wr.weights(c + d * (rh[i] * 0.001)))

    def uv(i, k, j, p):
        return (i / K, (NP if (k == NP - 1 and j == 0) else j) / NP)

    b = Build()
    faces = loft(b.bm, b.uvl, rings, uv, wrap=True)
    b.part(faces, 180.0)
    M = Matrix.Translation(c) @ (Matrix((u, e1, e2)).transposed() * 0.001).to_4x4()
    if M.to_3x3().determinant() < 0:
        raise RuntimeError("scrunchie frame is mirrored")
    order = [(i, j) for i in range(K) for j in range(NP)]
    me = b.finish("Yuka_Scrunchie", M)
    # textures: creases darker, small wrinkles and weave in the normal map
    w, h = 1024, 512
    Xg, Yg = np.meshgrid((np.arange(w) + 0.5) / w, (np.arange(h) + 0.5) / h)
    tp = 2 * math.pi
    f1 = fold(Xg, Yg)
    f2 = np.abs(np.sin(math.pi * 37 * Xg + 1.7 * np.sin(tp * (Yg + 0.3)) + np.sin(tp * (4 * Xg + Yg))))
    f3 = np.abs(np.sin(math.pi * 61 * Xg + 2.5 * np.sin(tp * 2 * Yg) + 1.0))
    weave = np.sin(tp * 190 * Xg) * np.sin(tp * 70 * Yg)
    rng = np.random.default_rng(3)
    speck = vnoise(rng, h, w, 2)
    lum = 0.040 + 0.040 * f1 + 0.018 * f2 + 0.004 * weave + 0.012 * (speck - 0.5)
    col = np.stack([lum * 1.0, lum * 1.0, lum * 1.04, np.full_like(lum, 0.12)], 2)          # alpha: smoothness
    hgt = 0.50 * f2 + 0.26 * f3 + 0.015 * weave                                            # mm
    gx = (np.roll(hgt, -1, 1) - np.roll(hgt, 1, 1)) / (2 * 170.0 / w)
    gy = (np.roll(hgt, -1, 0) - np.roll(hgt, 1, 0)) / (2 * 60.0 / h)
    nz = 1.0 / np.sqrt(gx * gx + gy * gy + 1.0)
    nrm = np.stack([-gx * nz * 0.5 + 0.5, -gy * nz * 0.5 + 0.5, nz * 0.5 + 0.5, np.ones_like(nz)], 2)
    cimg = save_image("Scrunchie_Yuka_Color", col, tex_dir)
    nimg = save_image("Scrunchie_Yuka_Normal", nrm, tex_dir, True)
    mat = material("M_Explorer_Scrunchie_Yuka", cimg, None, nimg, rough=0.88)
    o = skinned("Yuka_Scrunchie", me, rig, mat, [cols[i] for i, _ in order])
    o["seat"] = [x for v in (c, u, e1, e2) for x in v]
    info = {"turned_deg": round(turn, 1), "tris": len(me.polygons), "tube_mm": 2 * r0,
            "wrist_mm": [round(float(np.ptp(hull[:, 1])), 1), round(float(np.ptp(hull[:, 0])), 1)]}
    return o, info


# ------------------------------------------------------------------ all three, review renders

MAKERS = {"Daisuke": digital_watch, "Naoki": analogue_watch, "Yuka": scrunchie}
OBJECTS = {"Daisuke": "Daisuke_Watch", "Naoki": "Naoki_Watch", "Yuka": "Yuka_Scrunchie"}


def build_all(rigs, bodies, tex_dir, names=None):
    out, report = {}, {}
    for n, make in MAKERS.items():
        if names and n not in names:
            continue
        out[n], report[n] = make(bodies[n], rigs[n], tex_dir)
        print("wrist", n, json.dumps(report[n]))
    return out, report


def look(loc, target, up, lens):
    co = er.camera(loc, target, lens=lens)
    z = (Vector(loc) - Vector(target)).normalized()
    x = Vector(up).cross(z).normalized()
    co.rotation_euler = Matrix((x, z.cross(x), z)).transposed().to_euler()
    co.data.clip_start = 0.02
    return co


def review_shots(out, tag, n, rig, body, acc):
    import explorer_hands as eh
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.hide_render = not (o is body or o.parent is rig)
    q = list(acc["seat"])
    c, u, e1, e2 = (Vector(q[i:i + 3]) for i in (0, 3, 6, 9))
    c = c + e1 * 0.018
    pb, bone = rig.pose.bones["Left_LowerArm"], rig.data.bones["Left_LowerArm"]

    def posed():
        Mp = rig.matrix_world @ pb.matrix @ bone.matrix_local.inverted()
        R = Mp.to_3x3().normalized()
        return Mp @ c, R @ u, R @ e1, R @ e2

    er.aim_pose(rig, {"Left_UpperArm": Vector((0.93, -0.15, -0.33)).normalized(),
                      "Left_LowerArm": Vector((0.95, -0.25, -0.15)).normalized(),
                      "Left_Hand": Vector((0.95, -0.25, -0.15)).normalized()}, Vector())
    cw, U, E1, E2 = posed()
    for name, d, up, dist, lens in (("face", E1, -E2, 0.15, 70), ("worn", E1 * 0.80 - E2 * 0.40 - U * 0.35, -E2 + U * 0.6, 0.26, 60),
                                    ("side", E2 * 0.95 + E1 * 0.3, E1, 0.17, 70), ("end", -E2 * 0.9 + E1 * 0.35 + U * 0.3, E1, 0.17, 70),
                                    ("palm", -E1 * 0.9 + E2 * 0.25, -E2, 0.19, 70)):
        d = d.normalized()
        tgt = cw - E1 * (0.018 if name in ("palm", "side", "end") else 0.008)
        eh.light_rig(tgt, d, up=Vector(up).normalized())
        er.shoot(look(tgt + d * dist, tgt, up, lens), os.path.join(out, "wrist_%s_%s_%s.png" % (tag, n, name)), 640, 640)
    eh.pose_hands(rig, 0.0)
    eye = ed.eye_mid(rig)
    cam = Vector((eye.x, eye.y, 1.58))
    cw, U, E1, E2 = posed()
    eh.light_rig(cw, cam - cw)
    co = look(cam, cw, Vector((0, 0, 1)), 75)
    co.data.clip_start = 0.15
    er.shoot(co, os.path.join(out, "wrist_%s_%s_fpzoom.png" % (tag, n)), 640, 640)
    mw = rig.matrix_world
    tgt = (mw @ rig.pose.bones["Left_MiddleProximal"].head + mw @ rig.pose.bones["Right_MiddleProximal"].head) / 2
    eh.light_rig(tgt, cam - tgt)
    co = er.camera(cam, tgt + Vector((0, 0, 0.03)), lens=26)
    co.data.clip_start = 0.12
    er.shoot(co, os.path.join(out, "wrist_%s_%s_fp.png" % (tag, n)), 1100, 620)
    ed.reset_pose(rig)


def main():
    a = er.cli()
    src, out = os.path.abspath(a[0]), os.path.abspath(a[1])
    tag = a[2] if len(a) > 2 else "v"
    names = a[3:] or list(MAKERS)
    os.makedirs(out, exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=src)
    rigs = {n: bpy.data.objects[n + "_Rig"] for n in er.NAMES}
    bodies = {n: bpy.data.objects[n] for n in er.NAMES}
    for n in er.NAMES:
        ed.reset_pose(rigs[n])
    if all(bpy.data.objects.get(OBJECTS[n]) for n in names):       # already built (Explorers.blend): only render
        acc, report = {n: bpy.data.objects[OBJECTS[n]] for n in names}, {}
    else:
        acc, report = build_all(rigs, bodies, out, names)
    import explorer_hands as eh
    er.setup_render()
    eh.beauty_look(64)
    for n, o in acc.items():
        review_shots(out, tag, n, rigs[n], bodies[n], o)
    if report:
        with open(os.path.join(out, "wrist_report_%s.json" % tag), "w", encoding="utf-8") as f:
            json.dump(report, f, ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
