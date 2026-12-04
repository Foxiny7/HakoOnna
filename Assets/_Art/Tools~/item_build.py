"""Key item models (2026-11-24, art bible 5.1). Blender 5.3, headless:

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <project root> [Item ...] [--no-review]

For each item: builds the mesh procedurally in metres, gives it source materials made from the CC0 textures
(Textures/External, Import~/items) and the PIL textures from item_tex.py, bakes base colour / roughness /
metallic / AO / tangent normal into one atlas, exports an FBX (UV0 = atlas), saves the source .blend and
renders review views. Then run item_pack.py (system Python) to pack the masks and the review sheet.

Outputs
  Assets/_Art/Models/Items/<Model>.fbx                  (Unity: useFileScale, bakeAxisConversion)
  Assets/_Art/Source~/Items/bake/<Model>/{base,rough,metal,ao,normal}.png
  Assets/_Art/Source~/Items/<Model>.blend, review/<Model>_<n>.png

Axes: Blender +Z up, +Y forward -> Unity +Y up, +Z forward (Unity x = -Blender x).
Every item is exported in its rest pose (lying on the floor) with the origin at the bottom centre.
"""
import glob
import math
import os
import random
import sys
import time

import bmesh
import bpy
from mathutils import Matrix, Vector

ARGS = sys.argv[sys.argv.index("--") + 1:]
ROOT = os.path.abspath(ARGS[0])
FLAGS = {a for a in ARGS[1:] if a.startswith("--")}
WANT = [a for a in ARGS[1:] if not a.startswith("--")]

ART = os.path.join(ROOT, "Assets", "_Art")
EXT = os.path.join(ART, "Textures", "External")
DL = os.path.join(ART, "Import~", "items")
SRC = os.path.join(ART, "Source~", "Items")
TEXSRC = os.path.join(SRC, "tex")
BAKE = os.path.join(SRC, "bake")
REVIEW = os.path.join(SRC, "review")
FBXDIR = os.path.join(ART, "Models", "Items")
for _d in (BAKE, REVIEW, FBXDIR):
    os.makedirs(_d, exist_ok=True)


def ext(name, kind):
    pat = {"diff": "*_diff*.jpg", "nor": "*_nor_gl*.jpg", "mask": "*_mask*.png"}[kind]
    g = sorted(glob.glob(os.path.join(EXT, "*", name, pat)))
    if not g:
        raise FileNotFoundError(f"{name} {kind}")
    return g[0]


def acg(name, kind):
    return os.path.join(DL, "acg", name, f"{name}_1K-JPG_{kind}.jpg")


def tsrc(name):
    return os.path.join(TEXSRC, name)


def srgb(r, g, b):
    f = lambda c: c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (f(r), f(g), f(b), 1.0)


# ============================================================================ mesh building
BMVert = bmesh.types.BMVert
NO_DECAL = (-4.0, -4.0)


class MB:
    """One mesh object being built with bmesh: material slots by name and a 'decal' UV layer
    (0..1 on decal faces, NO_DECAL elsewhere; the decal images use CLIP extension)."""

    def __init__(self):
        self.bm = bmesh.new()
        self.duv = self.bm.loops.layers.uv.new("decal")
        self.mats = []

    def mi(self, name):
        if name not in self.mats:
            self.mats.append(name)
        return self.mats.index(name)

    def face(self, vs, mat, smooth=True):
        f = self.bm.faces.new(vs)
        f.material_index = self.mi(mat)
        f.smooth = smooth
        for lp in f.loops:
            lp[self.duv].uv = NO_DECAL
        return f

    def verts(self, pts):
        return [self.bm.verts.new(p) for p in pts]

    def connect(self, V, mats, loop=False, close=True):
        """V: list of rings (list of BMVert) or poles (BMVert). Quads [a[k], b[k], b[k+1], a[k+1]]:
        with rings ordered like the lathe below this faces outward."""
        F = []
        pairs = list(zip(V, V[1:])) + ([(V[-1], V[0])] if loop else [])
        for i, (a, b) in enumerate(pairs):
            m = mats[i] if isinstance(mats, (list, tuple)) else mats
            n = len(b) if isinstance(a, BMVert) else len(a)
            for k in range(n if close else n - 1):
                k2 = (k + 1) % n
                if isinstance(a, BMVert):
                    vs = [a, b[k], b[k2]]
                elif isinstance(b, BMVert):
                    vs = [a[k], b, a[k2]]
                else:
                    vs = [a[k], b[k], b[k2], a[k2]]
                F.append(self.face(vs, m))
        return F

    def lathe(self, prof, segs, mats, M=None, phase=0.0):
        """prof: [(r, y)] from the -Y end to the +Y end around the Y axis; r == 0 is a pole.
        mats: one name or one per segment. Outside faces outward; a profile that turns back inside
        (a reflector) faces the axis, as it should."""
        V = []
        for r, y in prof:
            if r <= 1e-7:
                V.append(self.bm.verts.new((0.0, y, 0.0)))
            else:
                V.append(self.verts([(r * math.cos(phase + 2 * math.pi * k / segs), y,
                                      r * math.sin(phase + 2 * math.pi * k / segs)) for k in range(segs)]))
        F = self.connect(V, mats)
        if M is not None:
            self.xform(V, M)
        return F

    def sweep(self, path, radius, segs, mat, closed=False, up=None, cap=(False, False), rfun=None, prof=None,
              M=None, phase=0.0):
        """Tube along a polyline. closed: the path loops; up: fixed reference normal (planar loops);
        rfun(i) scales the radius at path point i; prof: cross-section [(x, y)] instead of a circle."""
        n = len(path)
        path = [Vector(p) for p in path]
        T = []
        for i in range(n):
            if closed:
                d = path[(i + 1) % n] - path[(i - 1) % n]
            else:
                d = path[min(i + 1, n - 1)] - path[max(i - 1, 0)]
            T.append(d.normalized())
        N = []
        if up is not None:
            up = Vector(up)
            for t in T:
                nn = up - t * up.dot(t)
                N.append(nn.normalized() if nn.length > 1e-6 else t.orthogonal().normalized())
        else:
            ref = Vector((0, 0, 1)) if abs(T[0].z) < 0.9 else Vector((1, 0, 0))
            N.append((ref - T[0] * ref.dot(T[0])).normalized())
            for i in range(1, n):
                nn = T[i - 1].rotation_difference(T[i]) @ N[-1]
                N.append((nn - T[i] * nn.dot(T[i])).normalized())
            if closed:      # spread the transport mismatch round the loop so it closes without a twist
                nn = T[-1].rotation_difference(T[0]) @ N[-1]
                nn = (nn - T[0] * nn.dot(T[0])).normalized()
                ang = math.atan2(nn.cross(N[0]).dot(T[0]), nn.dot(N[0]))
                N = [Matrix.Rotation(ang * i / n, 3, T[i]) @ N[i] for i in range(n)]
        cs = prof or [(math.cos(phase + 2 * math.pi * k / segs), math.sin(phase + 2 * math.pi * k / segs))
                      for k in range(segs)]
        V = []
        for i in range(n):
            b = N[i].cross(T[i])
            s = radius * (rfun(i) if rfun else 1.0)
            V.append(self.verts([path[i] + (N[i] * px + b * py) * s for px, py in cs]))
        if not closed:
            ext_r = radius * max(math.hypot(px, py) for px, py in cs) * 0.15
            if cap[0]:
                V.insert(0, self.bm.verts.new(path[0] - T[0] * ext_r * (rfun(0) if rfun else 1.0)))
            if cap[1]:
                V.append(self.bm.verts.new(path[-1] + T[-1] * ext_r * (rfun(n - 1) if rfun else 1.0)))
        F = self.connect(V, mat, loop=closed)
        if M is not None:
            self.xform(V, M)
        return F

    def prism(self, poly, z0, z1, mat, M=None):
        """Extruded CCW polygon [(x, y)] between z0 and z1."""
        bot = self.verts([(x, y, z0) for x, y in poly])
        top = self.verts([(x, y, z1) for x, y in poly])
        n = len(poly)
        F = [self.face([bot[k], bot[(k + 1) % n], top[(k + 1) % n], top[k]], mat) for k in range(n)]
        F.append(self.face(top, mat))
        F.append(self.face(bot[::-1], mat))
        if M is not None:
            self.xform([bot, top], M)
        return F

    def annulus(self, outer, inner, z0, z1, mat, M=None):
        """Flat ring between two CCW outlines with the same point count (a hole through a plate)."""
        n = len(outer)
        ob = self.verts([(x, y, z0) for x, y in outer])
        ot = self.verts([(x, y, z1) for x, y in outer])
        ib = self.verts([(x, y, z0) for x, y in inner])
        it = self.verts([(x, y, z1) for x, y in inner])
        F = []
        for k in range(n):
            k2 = (k + 1) % n
            F.append(self.face([ob[k], ob[k2], ot[k2], ot[k]], mat))
            F.append(self.face([it[k], it[k2], ib[k2], ib[k]], mat))
            F.append(self.face([ot[k], ot[k2], it[k2], it[k]], mat))
            F.append(self.face([ob[k2], ob[k], ib[k], ib[k2]], mat))
        if M is not None:
            self.xform([ob, ot, ib, it], M)
        return F

    def sheet(self, nu, nv, surf, thick, mat, front_uv=True, back_uv=True, uvfun=None, back_mat=None, rim_mat=None):
        """Thin double-sided sheet. surf(u, v) -> Vector for u, v in 0..1 (front faces along du x dv).
        uvfun(u, v) -> (u, v) for the decal UV (default: the parameters); the back mirrors u.
        back_mat / rim_mat: other materials for the back and the edges (default: mat)."""
        P = [[Vector(surf(i / nu, j / nv)) for j in range(nv + 1)] for i in range(nu + 1)]
        Nn = [[None] * (nv + 1) for _ in range(nu + 1)]
        for i in range(nu + 1):
            for j in range(nv + 1):
                du = P[min(i + 1, nu)][j] - P[max(i - 1, 0)][j]
                dv = P[i][min(j + 1, nv)] - P[i][max(j - 1, 0)]
                Nn[i][j] = du.cross(dv).normalized()
        Fv = [[self.bm.verts.new(P[i][j] + Nn[i][j] * thick / 2) for j in range(nv + 1)] for i in range(nu + 1)]
        Bv = [[self.bm.verts.new(P[i][j] - Nn[i][j] * thick / 2) for j in range(nv + 1)] for i in range(nu + 1)]
        uvf = uvfun or (lambda u, v: (u, v))
        F = []
        for i in range(nu):
            for j in range(nv):
                idx = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                f = self.face([Fv[a][b] for a, b in idx], mat)
                if front_uv:
                    for lp, (a, b) in zip(f.loops, idx):
                        lp[self.duv].uv = uvf(a / nu, b / nv)
                F.append(f)
                g = self.face([Bv[a][b] for a, b in idx[::-1]], back_mat or mat)
                if back_uv:
                    for lp, (a, b) in zip(g.loops, idx[::-1]):
                        uu, vv = uvf(a / nu, b / nv)
                        lp[self.duv].uv = (1.0 - uu, vv)
                F.append(g)
        edges = [((i, 0), (i + 1, 0)) for i in range(nu)] + [((nu, j), (nu, j + 1)) for j in range(nv)] + \
                [((i + 1, nv), (i, nv)) for i in range(nu)] + [((0, j + 1), (0, j)) for j in range(nv)]
        for (ai, aj), (bi, bj) in edges:
            F.append(self.face([Fv[bi][bj], Fv[ai][aj], Bv[ai][aj], Bv[bi][bj]], rim_mat or mat))
        return F

    def xform(self, V, M):
        flat = []
        for v in V:
            if isinstance(v, BMVert):
                flat.append(v)
            else:
                flat.extend(v if isinstance(v[0], BMVert) else [x for r in v for x in r])
        bmesh.ops.transform(self.bm, matrix=M, verts=list(set(flat)))

    def bevel(self, faces, width, segs=1, angle=30.0):
        live = [f for f in faces if f.is_valid]
        edges = {e for f in live for e in f.edges
                 if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(angle)}
        if edges:
            bmesh.ops.bevel(self.bm, geom=list(edges), offset=width, offset_type='OFFSET', segments=segs,
                            profile=0.5, affect='EDGES', clamp_overlap=True)

    def decal(self, faces, origin, uax, vax, w, h, facing=None, flip_u=False):
        origin, uax, vax = Vector(origin), Vector(uax), Vector(vax)
        for f in faces:
            if not f.is_valid:
                continue
            f.normal_update()
            if facing is not None and f.normal.dot(Vector(facing)) < 0.5:
                continue
            for lp in f.loops:
                d = lp.vert.co - origin
                u, v = d.dot(uax) / w, d.dot(vax) / h
                lp[self.duv].uv = (1.0 - u if flip_u else u, v)

    def to_object(self, name, mats, sharp_deg=35.0, weighted=True):
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-7)
        bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
        bm.normal_update()
        for e in bm.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(sharp_deg):
                e.smooth = False
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        for m in self.mats:
            me.materials.append(mats[m])
        if weighted:
            mod = ob.modifiers.new("wn", 'WEIGHTED_NORMAL')
            mod.keep_sharp = True
            mod.weight = 50
            apply_mods(ob)
        return ob


def apply_mods(ob):
    sel(ob)
    for m in list(ob.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)


def sel(obs, active=None):
    obs = obs if isinstance(obs, (list, tuple)) else [obs]
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active or obs[0]


def basis(x, z, origin=(0, 0, 0)):
    """4x4 with local X along x and local Z as close to z as possible."""
    x = Vector(x).normalized()
    z = Vector(z)
    z = (z - x * z.dot(x)).normalized()
    y = z.cross(x)
    m = Matrix((x, y, z)).transposed().to_4x4()
    m.translation = Vector(origin)
    return m


def ring_pts(n, rx, ry=None, cx=0.0, cy=0.0, phase=0.0):
    ry = rx if ry is None else ry
    return [(cx + rx * math.cos(phase + 2 * math.pi * k / n), cy + ry * math.sin(phase + 2 * math.pi * k / n))
            for k in range(n)]


def rounded_rect(w, h, r, n=4, cx=0.0, cy=0.0):
    pts = []
    for (sx, sy, a0) in ((1, 1, 0.0), (-1, 1, 90.0), (-1, -1, 180.0), (1, -1, 270.0)):
        ccx, ccy = cx + sx * (w / 2 - r), cy + sy * (h / 2 - r)
        for k in range(n + 1):
            a = math.radians(a0 + 90.0 * k / n)
            pts.append((ccx + r * math.cos(a), ccy + r * math.sin(a)))
    return pts


def ray_outline(poly, center, n):
    """Resample a convex CCW polygon by n rays from center (for annulus() around a hole)."""
    cx, cy = center
    out = []
    for k in range(n):
        a = 2 * math.pi * k / n
        dx, dy = math.cos(a), math.sin(a)
        best = None
        for (x1, y1), (x2, y2) in zip(poly, poly[1:] + poly[:1]):
            ex, ey = x2 - x1, y2 - y1
            den = dx * ey - dy * ex
            if abs(den) < 1e-12:
                continue
            t = ((x1 - cx) * ey - (y1 - cy) * ex) / den
            s = ((x1 - cx) * dy - (y1 - cy) * dx) / den
            if t > 0 and -1e-9 <= s <= 1 + 1e-9 and (best is None or t < best):
                best = t
        out.append((cx + dx * best, cy + dy * best))
    return out


def resample(pts, step):
    """Polyline -> (points, cumulative lengths) resampled to about `step`."""
    pts = [Vector(p) for p in pts]
    out = [pts[0]]
    for a, b in zip(pts, pts[1:]):
        n = max(1, int((b - a).length / step))
        out += [a.lerp(b, (k + 1) / n) for k in range(n)]
    L = [0.0]
    for a, b in zip(out, out[1:]):
        L.append(L[-1] + (b - a).length)
    return out, L


def at_length(pts, L, s):
    s = max(0.0, min(s, L[-1]))
    lo, hi = 0, len(L) - 1
    while hi - lo > 1:
        mid = (lo + hi) // 2
        if L[mid] <= s:
            lo = mid
        else:
            hi = mid
    t = (s - L[lo]) / max(1e-9, L[hi] - L[lo])
    return pts[lo].lerp(pts[hi], t)


def link_path(inner_len, inner_w, wire, nend=5):
    """Centreline of a stadium chain link in local XY, long axis X."""
    R = (inner_w + wire) / 2
    S = (inner_len + wire) / 2 - R
    pts = [(S + R * math.cos(-math.pi / 2 + math.pi * k / nend), R * math.sin(-math.pi / 2 + math.pi * k / nend), 0.0)
           for k in range(nend + 1)]
    pts += [(-S + R * math.cos(math.pi / 2 + math.pi * k / nend), R * math.sin(math.pi / 2 + math.pi * k / nend), 0.0)
            for k in range(nend + 1)]
    return pts


def chain_along(mb, curve_pts, up_fn, pitch, inner_len, inner_w, wire, segs, mat, nend=5, start=0.0, count=None,
                flat_first=True, z_lift=None):
    """Interlocking links along a curve: alternately flat (plane ~ up) and upright. up_fn(p) -> surface normal.
    z_lift(i, flat) -> extra offset along up. Returns the link frames (matrix, flat)."""
    pts, L = resample(curve_pts, pitch / 6)
    n = count or int((L[-1] - start) / pitch) + 1
    frames = []
    lp = link_path(inner_len, inner_w, wire, nend)
    for i in range(n):
        s = start + i * pitch
        c = at_length(pts, L, s)
        d = (at_length(pts, L, s + pitch / 2) - at_length(pts, L, s - pitch / 2)).normalized()
        up = Vector(up_fn(c)).normalized()
        flat = (i % 2 == 0) == flat_first
        nrm = up if flat else d.cross(up)
        lift = (wire / 2 if flat else (inner_w + 2 * wire) / 2)
        if z_lift:
            lift += z_lift(i, flat)
        M = basis(d, nrm, c + up * lift)
        mb.sweep(lp, wire / 2, segs, mat, closed=True, up=(0, 0, 1), M=M)
        frames.append((M, flat))
    return frames


# ============================================================================ materials
class Mat:
    """Node-tree helper. Every source material ends in one Principled BSDF called BSDF, so the baker can
    tap its Base Color / Roughness / Metallic / Normal inputs."""

    def __init__(self, name):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        self.m, self.nt = m, m.node_tree
        self.N, self.L = self.nt.nodes, self.nt.links
        for n in list(self.N):
            self.N.remove(n)
        self.o = self.N.new("ShaderNodeOutputMaterial")
        self.b = self.N.new("ShaderNodeBsdfPrincipled")
        self.b.name = "BSDF"
        self.L.new(self.b.outputs["BSDF"], self.o.inputs["Surface"])
        self._tc = self._geo = None
        self._uv = {}

    def set(self, sock, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.L.new(v, sock)
            return
        if sock.type == 'RGBA':
            v = (v, v, v, 1.0) if isinstance(v, (int, float)) else (tuple(v) + (1.0,))[:4]
        elif sock.type == 'VECTOR' and isinstance(v, (int, float)):
            v = (v, v, v)
        sock.default_value = v

    def tc(self, out="Object"):
        if not self._tc:
            self._tc = self.N.new("ShaderNodeTexCoord")
        return self._tc.outputs[out]

    def geo(self, out):
        if not self._geo:
            self._geo = self.N.new("ShaderNodeNewGeometry")
        return self._geo.outputs[out]

    def uv(self, name="decal"):
        if name not in self._uv:
            n = self.N.new("ShaderNodeUVMap")
            n.uv_map = name
            self._uv[name] = n
        return self._uv[name].outputs["UV"]

    def math(self, op, a, b=0.0, c=0.0, clamp=False):
        n = self.N.new("ShaderNodeMath")
        n.operation = op
        n.use_clamp = clamp
        self.set(n.inputs[0], a)
        self.set(n.inputs[1], b)
        self.set(n.inputs[2], c)
        return n.outputs[0]

    def add(self, a, b):
        return self.math("ADD", a, b)

    def mul(self, a, b):
        return self.math("MULTIPLY", a, b)

    def vmath(self, op, a, b=(0.0, 0.0, 0.0), scale=None):
        n = self.N.new("ShaderNodeVectorMath")
        n.operation = op
        self.set(n.inputs[0], a)
        self.set(n.inputs[1], b)
        if scale is not None:
            self.set(n.inputs["Scale"], scale)
        return n.outputs["Value"] if op in ("DOT_PRODUCT", "LENGTH", "DISTANCE") else n.outputs["Vector"]

    def scaled(self, s, offset=(0.0, 0.0, 0.0)):
        v = self.vmath("SCALE", self.tc("Object"), scale=s)
        return self.vmath("ADD", v, offset) if any(offset) else v

    def sep(self, c):
        n = self.N.new("ShaderNodeSeparateColor")
        self.set(n.inputs[0], c)
        return n.outputs["Red"], n.outputs["Green"], n.outputs["Blue"]

    def xyz(self, v):
        n = self.N.new("ShaderNodeSeparateXYZ")
        self.set(n.inputs[0], v)
        return n.outputs["X"], n.outputs["Y"], n.outputs["Z"]

    def vec(self, x, y, z=0.0):
        n = self.N.new("ShaderNodeCombineXYZ")
        for i, c in enumerate((x, y, z)):
            self.set(n.inputs[i], c)
        return n.outputs[0]

    def mix(self, a, b, fac, blend="MIX"):
        n = self.N.new("ShaderNodeMix")
        n.data_type = 'RGBA'
        n.blend_type = blend
        n.clamp_factor = True
        cols = [s for s in n.inputs if s.type == 'RGBA']
        self.set(n.inputs[0], fac)
        self.set(cols[0], a)
        self.set(cols[1], b)
        return [s for s in n.outputs if s.type == 'RGBA'][0]

    def lerp(self, a, b, t, clamp=True):
        return self.rng(t, 0.0, 1.0, a, b, clamp)

    def rng(self, v, a0, a1, b0=0.0, b1=1.0, clamp=True, smooth=False):
        n = self.N.new("ShaderNodeMapRange")
        n.data_type = 'FLOAT'
        n.interpolation_type = 'SMOOTHSTEP' if smooth else 'LINEAR'
        n.clamp = clamp
        for i, x in enumerate((v, a0, a1, b0, b1)):
            self.set(n.inputs[i], x)
        return n.outputs[0]

    def bw(self, c):
        n = self.N.new("ShaderNodeRGBToBW")
        self.set(n.inputs[0], c)
        return n.outputs[0]

    def img(self, path, vec=None, nc=False, box=None, ext="REPEAT", packed=False):
        n = self.N.new("ShaderNodeTexImage")
        im = bpy.data.images.load(path, check_existing=True)
        if nc:
            im.colorspace_settings.name = "Non-Color"
        if packed:
            im.alpha_mode = 'CHANNEL_PACKED'
        n.image = im
        n.extension = ext
        if box is not None:
            n.projection = 'BOX'
            n.projection_blend = box
        if vec is not None:
            self.set(n.inputs["Vector"], vec)
        return n

    def decal(self, name, base, uv="decal"):
        """Alpha-composites a decal image (CLIP) over base. Returns (colour, alpha)."""
        n = self.img(tsrc(name), self.uv(uv), ext="CLIP")
        return self.mix(base, n.outputs["Color"], n.outputs["Alpha"]), n.outputs["Alpha"]

    def noise(self, vec, scale, detail=4.0, rough=0.5, dist=0.0, out="Fac"):
        n = self.N.new("ShaderNodeTexNoise")
        self.set(n.inputs["Vector"], vec)
        n.inputs["Scale"].default_value = scale
        n.inputs["Detail"].default_value = detail
        n.inputs["Roughness"].default_value = rough
        n.inputs["Distortion"].default_value = dist
        return n.outputs[out]

    def voronoi(self, vec, scale, out="Distance", feature="F1"):
        n = self.N.new("ShaderNodeTexVoronoi")
        n.feature = feature
        self.set(n.inputs["Vector"], vec)
        n.inputs["Scale"].default_value = scale
        return n.outputs[out]

    def wave(self, vec, scale, kind="BANDS", direction="X", distortion=0.0, detail=2.0, profile="SIN"):
        n = self.N.new("ShaderNodeTexWave")
        n.wave_type = kind
        if kind == "BANDS":
            n.bands_direction = direction
        else:
            n.rings_direction = direction
        n.wave_profile = profile
        self.set(n.inputs["Vector"], vec)
        n.inputs["Scale"].default_value = scale
        n.inputs["Distortion"].default_value = distortion
        n.inputs["Detail"].default_value = detail
        return n.outputs["Fac"]

    def ao(self, dist, samples=16, inside=False):
        n = self.N.new("ShaderNodeAmbientOcclusion")
        n.samples = samples
        n.inside = inside
        n.only_local = True
        n.inputs["Distance"].default_value = dist
        return n.outputs["AO"]

    def bump(self, h, strength, dist, normal=None):
        n = self.N.new("ShaderNodeBump")
        self.set(n.inputs["Height"], h)
        n.inputs["Strength"].default_value = strength
        n.inputs["Distance"].default_value = dist
        if normal is not None:
            self.set(n.inputs["Normal"], normal)
        return n.outputs["Normal"]

    def facing(self, axis, lo=0.6, hi=0.85):
        """1 where the object-space normal points along axis ('x', '-y', ...)."""
        x, y, z = self.xyz(self.tc("Normal"))
        c = {"x": x, "y": y, "z": z}[axis[-1]]
        if axis.startswith("-"):
            c = self.mul(c, -1.0)
        return self.rng(c, lo, hi)

    def out(self, base, rough, metal=0.0, normal=None):
        self.set(self.b.inputs["Base Color"], base)
        self.set(self.b.inputs["Roughness"], rough)
        self.set(self.b.inputs["Metallic"], metal)
        if normal is not None:
            self.set(self.b.inputs["Normal"], normal)
        return self.m


def cavity_dirt(M, base, dist, amount, color=srgb(0.13, 0.11, 0.08), samples=16):
    """Darkens creases (AO in the shader, so it is part of the baked base colour). Returns (colour, mask)."""
    ao = M.ao(dist, samples)
    d = M.rng(ao, 0.2, 0.95, 1.0, 0.0)
    return M.mix(base, color, M.mul(d, amount)), d


def edge_wear(M, radius, lo=0.04, hi=0.22):
    """Convex-edge mask worked out per pixel with the Bevel node (0 flat, 1 on the edge). Pointiness is per
    vertex: a flat face whose only vertices sit on its bevelled rim comes out 'edge' all over (that made the
    padlock a gold bar and the bolt-cutter jaws bare white steel). Use Pointiness only on round, dense parts."""
    bv = M.N.new("ShaderNodeBevel")
    bv.samples = 8
    bv.inputs["Radius"].default_value = radius
    kink = M.math("SUBTRACT", 1.0, M.vmath("DOT_PRODUCT", bv.outputs["Normal"], M.geo("Normal")))
    convex = M.rng(M.ao(radius * 3.0, 8), 0.8, 0.97)        # a concave crease kinks the normal too
    return M.mul(M.rng(kink, lo, hi), convex)


# ============================================================================ item: white wooden stake
def mat_stake():
    M = Mat("src_stake_wood")
    x, y, z = M.xyz(M.tc("Object"))
    # grain along the stake: u = length, v = a clean board of the hinoki planks ping-ponged four times around
    th = M.math("ARCTAN2", M.mul(x, -1.0), z)
    band = M.math("PINGPONG", M.math("DIVIDE", th, math.pi / 2), 1.0)
    v = M.math("SUBTRACT", 1.0, M.math("DIVIDE", M.add(M.mul(band, 54.0), 484.0), 1024.0))
    u = M.add(M.mul(y, 0.95), 0.08)
    uvw = M.vec(u, v)
    hd = os.path.join(DL, "ph", "hinoki_planks")
    diff = M.img(os.path.join(hd, "hinoki_planks_diff_1k.jpg"), uvw).outputs["Color"]
    arm = M.img(os.path.join(hd, "hinoki_planks_arm_1k.jpg"), uvw, nc=True).outputs["Color"]
    # 白木: paler and creamier than the planks, a little grey with age
    col = M.mix(diff, srgb(0.84, 0.77, 0.62), 0.30)
    col = M.mix(col, srgb(0.62, 0.60, 0.55), M.mul(M.noise(M.tc("Object"), 9.0, 3, 0.5), 0.35))
    # end grain on the butt (faces -Y)
    rings = M.wave(M.vmath("ADD", M.tc("Object"), (0.09, 0.0, 0.17)), 150.0, "RINGS", "Y", distortion=3.0, detail=3.0)
    endc = M.mix(srgb(0.66, 0.55, 0.40), srgb(0.50, 0.38, 0.25), M.rng(rings, 0.3, 0.9))
    endf = M.facing("-y", 0.8, 0.95)
    col = M.mix(col, endc, endf)
    # dirt toward the point (it has been driven into earth once), soot-grey in the knife cuts
    tipm = M.mul(M.rng(y, 0.40, 0.60), M.rng(M.noise(M.tc("Object"), 40.0, 5, 0.6), 0.35, 0.65))
    col = M.mix(col, srgb(0.36, 0.31, 0.25), M.mul(tipm, 0.75))
    col, dirt = cavity_dirt(M, col, 0.006, 0.5, srgb(0.30, 0.26, 0.20))
    sep = M.N.new("ShaderNodeSeparateColor")
    M.set(sep.inputs[0], arm)
    rough = M.rng(sep.outputs["Green"], 0.0, 1.0, 0.62, 0.92)
    rough = M.add(rough, M.mul(tipm, 0.05))
    h = M.add(M.mul(M.bw(diff), 1.0), M.mul(rings, M.mul(endf, 0.4)))
    nrm = M.bump(h, 0.35, 0.0008)
    return M.out(col, rough, 0.0, nrm)


def build_stake():
    mats = {"wood": mat_stake()}
    mb = MB()
    rng = random.Random(7)
    base_r = [0.0275 * (1 + rng.uniform(-0.06, 0.06)) for _ in range(8)]
    ang = [k * math.pi / 4 + math.pi / 8 + rng.uniform(-0.05, 0.05) for k in range(8)]

    def ring(y, s, twist=0.0, jit=0.0015):
        pts = []
        for k in range(8):
            r = base_r[k] * s + rng.uniform(-jit, jit) * s
            a = ang[k] + twist
            pts.append(Vector((r * math.cos(a), y, r * math.sin(a))))
        return pts

    R = [Vector((0.0, 0.0, 0.0)), ring(0.0, 0.86, jit=0.0), ring(0.005, 1.0, jit=0.0)]
    for y, s in ((0.10, 1.0), (0.20, 0.99), (0.30, 0.985), (0.38, 0.975), (0.44, 0.95)):
        R.append(ring(y, s))
    R += [ring(0.50, 0.62, 0.18, 0.001), ring(0.56, 0.30, 0.34, 0.0008), Vector((0.0015, 0.60, -0.002))]
    V = [r if isinstance(r, Vector) else r for r in R]
    Vb = [mb.bm.verts.new(v) if isinstance(v, Vector) else mb.verts(v) for v in V]
    mb.connect(Vb, "wood")
    ob = mb.to_object("Item_WhiteWoodenStake", mats, sharp_deg=14.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.52, 0.0)), 0.10))


# ============================================================================ item: flashlight
def mat_flash_nickel(name="src_flash_nickel", flat=False):
    """flat=True for the slide-switch plate: a small flat prism, so its edges come from edge_wear()."""
    M = Mat(name)
    o = M.tc("Object")
    v = M.scaled(4.0)
    col = M.img(acg("Metal045B", "Color"), v, box=0.3).outputs["Color"]
    rg = M.bw(M.img(acg("Metal045B", "Roughness"), v, nc=True, box=0.3).outputs["Color"])
    nickel = M.mix(col, srgb(0.80, 0.78, 0.73), 0.55)
    # worn plating: brass shows through on edges and where the hand holds it
    pt = M.geo("Pointiness")
    n1 = M.noise(o, 160.0, 6, 0.65)
    x, y, z = M.xyz(o)
    grip = M.mul(M.rng(y, -0.09, -0.07), M.rng(y, 0.03, 0.01))
    edge = edge_wear(M, 0.0006) if flat else M.rng(pt, 0.505, 0.56)
    wear = M.rng(M.add(M.add(edge, M.mul(grip, 0.35)), M.mul(n1, 0.55)), 0.80, 0.95)
    base = M.mix(nickel, srgb(0.55, 0.42, 0.23), wear)          # dull old brass, not bright gold
    base, dirt = cavity_dirt(M, base, 0.006, 0.85, srgb(0.12, 0.10, 0.07))
    sp = M.rng(M.noise(o, 45.0, 4, 0.55), 0.56, 0.70)
    base = M.mix(base, srgb(0.33, 0.29, 0.22), M.mul(sp, 0.55))
    rough = M.rng(rg, 0.0, 1.0, 0.20, 0.42)
    rough = M.add(rough, M.add(M.mul(dirt, 0.25), M.mul(sp, 0.10)))
    metal = M.rng(M.add(dirt, M.mul(sp, 0.5)), 0.0, 1.0, 1.0, 0.35)
    # knurled tail ring: diamond pattern, 110 pitches round
    th = M.math("ARCTAN2", z, x)
    a = M.mul(th, 110.0)
    b = M.mul(y, 110.0 / 0.0225)
    h = M.mul(M.math("SINE", M.add(a, b)), M.math("SINE", M.math("SUBTRACT", a, b)))
    knm = M.mul(M.rng(y, -0.1160, -0.1155), M.rng(y, -0.1006, -0.1011))
    hgt = M.add(M.mul(h, knm), M.mul(n1, 0.05))
    if not flat:
        # 2026-12-01 (the user: not a plain tube): pressed flutes along the grip, a straight-knurled band round the
        # head, three turned grooves on the neck and two rolled beads by the tail cap. Old dirt sits in all of them.
        flm = M.mul(M.rng(y, -0.0900, -0.0860, smooth=True), M.rng(y, 0.0300, 0.0260, smooth=True))
        flute = M.mul(M.rng(M.math("SINE", M.mul(th, 26.0)), -0.2, 0.9, smooth=True), flm)
        bzm = M.mul(M.rng(y, 0.0930, 0.0936), M.rng(y, 0.1120, 0.1114))
        bez = M.mul(M.rng(M.math("SINE", M.mul(th, 96.0)), -0.6, 0.6), bzm)
        gvm = M.mul(M.rng(y, 0.0395, 0.0400), M.rng(y, 0.0475, 0.0470))
        grv = M.mul(M.rng(M.math("SINE", M.mul(y, 2.0 * math.pi / 0.0026)), 0.3, 0.9, smooth=True), gvm)
        bdm = M.mul(M.rng(y, -0.0985, -0.0980), M.rng(y, -0.0925, -0.0930))
        bead = M.mul(M.rng(M.math("SINE", M.mul(y, 2.0 * math.pi / 0.0030)), -0.5, 0.8, smooth=True), bdm)
        hgt = M.add(hgt, M.add(M.add(M.mul(flute, 1.6), M.mul(bez, 0.9)), M.add(M.mul(grv, -1.4), M.mul(bead, 1.2))))
        pit = M.add(M.add(M.mul(M.math("SUBTRACT", flm, flute), 0.30), M.mul(M.math("SUBTRACT", bzm, bez), 0.35)),
                    M.add(M.mul(grv, 0.75), M.mul(M.math("SUBTRACT", bdm, bead), 0.35)))
        pit = M.mul(pit, M.rng(M.noise(o, 70.0, 4, 0.6), 0.30, 0.62))
        base = M.mix(base, srgb(0.11, 0.09, 0.06), pit)
        rough = M.add(rough, M.mul(pit, 0.35))
        metal = M.math("SUBTRACT", metal, M.mul(pit, 0.6), clamp=True)
    nrm = M.bump(hgt, 0.55, 0.0005)
    return M.out(base, rough, metal, nrm)


def mat_chrome():
    M = Mat("src_chrome")
    o = M.tc("Object")
    dust = M.rng(M.noise(o, 60.0, 4, 0.6), 0.45, 0.75)
    base = M.mix(srgb(0.92, 0.91, 0.88), srgb(0.55, 0.50, 0.42), M.mul(dust, 0.5))
    rough = M.add(0.07, M.mul(dust, 0.25))
    return M.out(base, rough, M.rng(dust, 0.0, 1.0, 1.0, 0.6))


def mat_black_plastic():
    M = Mat("src_black_plastic")
    v = M.scaled(10.0)
    col = M.img(ext("black_smudged", "diff"), v, box=0.3).outputs["Color"]
    base = M.mix(col, srgb(0.05, 0.05, 0.05), 0.4)
    base, dirt = cavity_dirt(M, base, 0.003, 0.6, srgb(0.10, 0.09, 0.07))
    rough = M.add(0.42, M.mul(M.noise(M.tc("Object"), 300.0, 2, 0.5), 0.12))
    ridges = M.wave(M.tc("Object"), 900.0, "BANDS", "Y")
    nrm = M.bump(M.mul(ridges, M.facing("z", 0.7, 0.9)), 0.3, 0.0003)
    return M.out(base, rough, 0.0, nrm)


def mat_bulb():
    M = Mat("src_bulb")
    return M.out(srgb(0.86, 0.82, 0.70), 0.12, 0.0)


def mat_glass(name="M_Item_Glass"):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = srgb(0.92, 0.93, 0.90)
    b.inputs["Roughness"].default_value = 0.04
    b.inputs["Transmission Weight"].default_value = 1.0
    b.inputs["IOR"].default_value = 1.5
    return m


def build_flashlight():
    mats = {"nickel": mat_flash_nickel(), "switch": mat_flash_nickel("src_switch_nickel", flat=True),
            "chrome": mat_chrome(), "black": mat_black_plastic(), "bulb": mat_bulb()}
    mb = MB()
    N, C = "nickel", "chrome"
    prof = [(0.0, -0.1200), (0.0172, -0.1200), (0.0196, -0.1195), (0.0207, -0.1186), (0.0212, -0.1172),
            (0.0222, -0.1166), (0.0225, -0.1160), (0.0225, -0.1010), (0.0219, -0.1004), (0.0207, -0.1000),
            (0.0205, -0.0990), (0.0205, -0.0400), (0.0205, 0.0380), (0.0202, 0.0388), (0.0207, 0.0398),
            (0.0209, 0.0412), (0.0213, 0.0470), (0.0232, 0.0565), (0.0262, 0.0680), (0.0289, 0.0785),
            (0.0304, 0.0848), (0.0314, 0.0858), (0.0323, 0.0868), (0.0325, 0.0882), (0.0325, 0.1148),
            (0.0322, 0.1176), (0.0315, 0.1193), (0.0304, 0.1200), (0.0286, 0.1200), (0.0278, 0.1192),
            (0.0276, 0.1168), (0.0270, 0.1160), (0.0205, 0.1085), (0.0132, 0.1013), (0.0074, 0.0963),
            (0.0056, 0.0948), (0.0, 0.0944)]
    segmat = [N] * 30 + [C] * (len(prof) - 1 - 30)
    mb.lathe(prof, 40, segmat)
    # hanging bail on the tail cap (2026-12-01): a wire staple soldered to the cap and a ring through it, drooping
    st = [(0.0042 * math.cos(math.pi * k / 8), -0.1200 - 0.0042 * math.sin(math.pi * k / 8), 0.0) for k in range(9)]
    mb.sweep(st, 0.0011, 8, N, up=(0, 0, 1))
    rr, tilt = 0.0105, math.radians(52.0)
    D = Vector((0.0, -math.cos(tilt), -math.sin(tilt)))
    c0 = Vector((0.0, -0.1229, 0.0)) + D * rr
    ring = [c0 + Vector((1, 0, 0)) * (rr * math.cos(2 * math.pi * k / 28)) + D * (rr * math.sin(2 * math.pi * k / 28))
            for k in range(28)]
    mb.sweep(ring, 0.0010, 8, N, closed=True)
    # bulb
    f0 = math.asin(0.0030 / 0.0042)
    bp = [(0.0042 * math.sin(f0 + (math.pi - f0) * k / 6), 0.1000 - 0.0042 * math.cos(f0 + (math.pi - f0) * k / 6))
          for k in range(7)]
    bp[-1] = (0.0, bp[-1][1])
    mb.lathe([(0.0030, 0.0945)] + bp, 12, [C] + ["bulb"] * (len(bp) - 1))
    # slide switch: nickel plate + black knob on top of the body (+Z)
    zb = 0.0205
    F = mb.prism(rounded_rect(0.0115, 0.026, 0.004, 3), zb - 0.0009, zb + 0.0011, "switch",
                 M=Matrix.Translation((0.0, 0.004, 0.0)))
    mb.bevel(F, 0.0005, 1)
    F = mb.prism(rounded_rect(0.0075, 0.0105, 0.0022, 3), zb + 0.0011, zb + 0.0040, "black",
                 M=Matrix.Translation((0.0, 0.0010, 0.0)))
    mb.bevel(F, 0.0007, 2)
    body = mb.to_object("Body", mats, sharp_deg=40.0)
    # the glass is its own object with its own (transparent) material, not in the atlas
    gb = MB()
    gp = [(0.0, 0.1167)] + [(0.0277 * k / 6, 0.1167 - 0.0006 * (k / 6) ** 2) for k in range(1, 7)]
    gb.lathe(gp[::-1], 28, "glass")          # rim -> centre pole: the dome faces +Y
    glass = gb.to_object("Glass", {"glass": mat_glass()}, sharp_deg=60.0)
    planar_uv(glass, "x", "z", 0.06)

    def rest(obs):
        # lying on its side: switch up, tilted so the bezel and the tail cap both touch the floor
        a = math.atan2(0.0325 - 0.0225, 0.24)
        return Matrix.Rotation(a, 4, "X")
    # "Axis": the barrel's own frame for whoever holds it (Unity: +Z along the beam, +Y the switch side), origin at
    # the middle of the straight part of the body
    return dict(parts=[body], glass=[glass], rest=rest, detail=(Vector((0.0, 0.09, 0.0)), 0.06),
                anchors={"Axis": Matrix.Translation((0.0, -0.030, 0.0))})


def planar_uv(ob, ax_u, ax_v, size):
    me = ob.data
    uvl = me.uv_layers.get("bake") or me.uv_layers.new(name="bake")
    iu, iv = "xyz".index(ax_u), "xyz".index(ax_v)
    for poly in me.polygons:
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uvl.data[li].uv = (co[iu] / size + 0.5, co[iv] / size + 0.5)


# ============================================================================ helpers for the other items
def catmull(pts, n=4, closed=False):
    """Catmull-Rom through pts, n samples per segment."""
    P = [Vector(p) for p in pts]
    m = len(P)
    out = []
    for i in (range(m) if closed else range(m - 1)):
        p0 = P[(i - 1) % m] if closed else P[max(i - 1, 0)]
        p1, p2 = P[i], P[(i + 1) % m]
        p3 = P[(i + 2) % m] if closed else P[min(i + 2, m - 1)]
        for k in range(n):
            t = k / n
            out.append(0.5 * ((2 * p1) + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * (t * t)
                              + (3 * p1 - p0 - 3 * p2 + p3) * (t * t * t)))
    if not closed:
        out.append(P[-1])
    return out


def ccw(poly):
    a = sum(x1 * y2 - x2 * y1 for (x1, y1), (x2, y2) in zip(poly, poly[1:] + poly[:1]))
    return poly if a > 0 else poly[::-1]


def smooth01(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def poly_ring(poly, n, center, hole_r):
    """Convex CCW polygon resampled to n points with its corners kept, and a matching hole circle round center
    (for annulus())."""
    E = list(zip(poly, poly[1:] + poly[:1]))
    L = [math.dist(a, b) for a, b in E]
    cnt = [max(1, round(n * l / sum(L))) for l in L]
    while sum(cnt) < n:
        i = max(range(len(L)), key=lambda k: L[k] / cnt[k])
        cnt[i] += 1
    while sum(cnt) > n:
        i = min((k for k in range(len(L)) if cnt[k] > 1), key=lambda k: L[k] / cnt[k])
        cnt[i] -= 1
    outer = [(a[0] + (b[0] - a[0]) * k / c, a[1] + (b[1] - a[1]) * k / c) for (a, b), c in zip(E, cnt)
             for k in range(c)]
    cx, cy = center
    inner = []
    for x, y in outer:
        d = math.hypot(x - cx, y - cy)
        inner.append((cx + (x - cx) / d * hole_r, cy + (y - cy) / d * hole_r))
    return outer, inner


# ============================================================================ shared materials
def mat_old_iron(name, tile=0.15, black=0.55):
    M = Mat(name)
    v = M.scaled(1.0 / tile)
    col = M.img(ext("rusty_metal_04", "diff"), v, box=0.3).outputs["Color"]
    mk = M.img(ext("rusty_metal_04", "mask"), v, nc=True, box=0.3, packed=True)
    r, _g, _b = M.sep(mk.outputs["Color"])
    o = M.tc("Object")
    base = M.mix(col, srgb(0.09, 0.085, 0.08), black)
    wear = M.rng(M.add(M.rng(M.geo("Pointiness"), 0.51, 0.58), M.mul(M.noise(o, 220.0, 5, 0.6), 0.5)), 0.75, 0.95)
    base = M.mix(base, srgb(0.40, 0.39, 0.37), M.mul(wear, 0.8))
    base, dirt = cavity_dirt(M, base, 0.004, 0.7, srgb(0.17, 0.10, 0.06))
    rough = M.lerp(M.rng(mk.outputs["Alpha"], 0.0, 1.0, 0.95, 0.66), 0.42, wear)
    metal = M.mul(M.lerp(M.mul(r, 0.75), 0.9, wear), M.math("SUBTRACT", 1.0, M.mul(dirt, 0.8)))
    return M.out(base, rough, metal, M.bump(M.bw(col), 0.45, 0.0006))


def mat_fibre(name, light, dark, rough=0.85, scale=1.0):
    M = Mat(name)
    o = M.tc("Object")
    fib = M.noise(o, 1400.0 * scale, 2.0, 0.6)
    tw = M.wave(o, 300.0 * scale, "BANDS", "DIAGONAL", distortion=2.0, detail=2.0)
    f = M.add(M.mul(fib, 0.55), M.mul(tw, 0.45))
    base, _d = cavity_dirt(M, M.mix(dark, light, f), 0.002, 0.5)
    return M.out(base, rough, 0.0, M.bump(f, 0.5, 0.0003))


def mat_paper(name, tex, tint, decal=None, tile=0.3, yellow=0.2, rough=0.86):
    M = Mat(name)
    col = M.img(ext(tex, "diff"), M.scaled(1.0 / tile), box=0.25).outputs["Color"]
    base = M.mix(col, tint, 0.55)
    o = M.tc("Object")
    base = M.mix(base, srgb(0.78, 0.68, 0.48), M.mul(M.rng(M.noise(o, 6.0, 3, 0.5), 0.3, 0.8), yellow))
    ink = None
    if decal:
        base, ink = M.decal(decal, base)
    base, _d = cavity_dirt(M, base, 0.002, 0.35, srgb(0.45, 0.40, 0.32))
    fib = M.noise(o, 900.0, 3, 0.6)
    r = rough if ink is None else M.lerp(rough, rough - 0.12, ink)
    return M.out(base, r, 0.0, M.bump(M.add(M.mul(M.bw(col), 0.6), M.mul(fib, 0.4)), 0.12, 0.0003))


def mat_heavy_rust(name="src_heavy_rust", tile=0.18):
    M = Mat(name)
    c1 = M.img(ext("rust_coarse_01", "diff"), M.scaled(1.0 / tile), box=0.3).outputs["Color"]
    v2 = M.scaled(1.0 / (tile * 1.3), (0.37, 0.11, 0.5))
    c2 = M.img(ext("rusty_metal_04", "diff"), v2, box=0.3).outputs["Color"]
    mk = M.img(ext("rusty_metal_04", "mask"), v2, nc=True, box=0.3, packed=True)
    o = M.tc("Object")
    m = M.rng(M.noise(o, 18.0, 4, 0.6), 0.35, 0.65)
    base = M.mix(M.mix(c1, c2, m), srgb(0.16, 0.09, 0.05), 0.25)
    base, dirt = cavity_dirt(M, base, 0.006, 0.8, srgb(0.08, 0.05, 0.03))
    r, _g, _b = M.sep(mk.outputs["Color"])
    metal = M.mul(M.mul(r, m), 0.6)
    rough = M.rng(mk.outputs["Alpha"], 0.0, 1.0, 0.95, 0.6)
    h = M.add(M.mul(M.bw(c1), 0.7), M.mul(M.noise(o, 400.0, 4, 0.7), 0.3))
    return M.out(base, rough, metal, M.bump(h, 0.6, 0.0008))


def mat_galv():
    """Galvanised chain: mottled grey zinc, white zinc bloom, orange rust in the joints."""
    M = Mat("src_galv")
    v = M.scaled(1.0 / 0.25)
    col = M.img(acg("Metal038", "Color"), v, box=0.3).outputs["Color"]
    rgh = M.bw(M.img(acg("Metal038", "Roughness"), v, nc=True, box=0.3).outputs["Color"])
    base = M.mix(col, srgb(0.40, 0.41, 0.40), 0.4)
    o = M.tc("Object")
    rustm = M.rng(M.add(M.noise(o, 25.0, 5, 0.6), M.mul(M.math("SUBTRACT", 1.0, M.ao(0.01, 8)), 0.6)), 0.50, 0.74)
    rc = M.img(ext("rust_coarse_01", "diff"), M.scaled(1.0 / 0.15), box=0.3).outputs["Color"]
    base = M.mix(base, rc, rustm)
    white = M.rng(M.noise(o, 60.0, 3, 0.5), 0.62, 0.72)
    base = M.mix(base, srgb(0.66, 0.65, 0.62), M.mul(white, 0.45))
    base = M.mix(base, srgb(0.16, 0.14, 0.12), M.mul(M.rng(M.noise(o, 9.0, 3, 0.5), 0.4, 0.7), 0.35))   # grime
    base, _d = cavity_dirt(M, base, 0.005, 0.7)
    rough = M.lerp(M.rng(rgh, 0.0, 1.0, 0.5, 0.72), 0.92, rustm)
    metal = M.lerp(0.9, 0.15, M.math("MAXIMUM", rustm, M.mul(white, 0.6)))
    h = M.add(M.mul(rustm, 0.6), M.mul(M.noise(o, 500.0, 3, 0.6), 0.2))
    return M.out(base, rough, metal, M.bump(h, 0.4, 0.0005))


def mat_brass():
    M = Mat("src_brass")
    col = M.img(ext("bronze_old", "diff"), M.scaled(1.0 / 0.12), box=0.3).outputs["Color"]
    base = M.mix(col, srgb(0.27, 0.20, 0.10), 0.75)                     # old tarnished brass, not new gold
    o = M.tc("Object")
    # dark oxide film in broad patches: duller and less metallic, so a flat face never reads as a gold bar
    tarnish = M.rng(M.noise(o, 18.0, 4, 0.6), 0.36, 0.62)
    base = M.mix(base, srgb(0.13, 0.11, 0.08), M.mul(tarnish, 0.8))
    rub = M.rng(M.add(edge_wear(M, 0.0012), M.mul(M.noise(o, 120.0, 4, 0.6), 0.4)), 0.7, 0.95)
    base = M.mix(base, srgb(0.56, 0.44, 0.24), M.mul(rub, 0.8))
    base, dirt = cavity_dirt(M, base, 0.004, 0.9, srgb(0.07, 0.06, 0.045))
    verd = M.mul(dirt, M.rng(M.noise(o, 50.0, 3, 0.5), 0.45, 0.7))
    base = M.mix(base, srgb(0.30, 0.37, 0.29), M.mul(verd, 0.6))
    rough = M.lerp(M.add(0.6, M.mul(M.add(dirt, tarnish), 0.15)), 0.4, rub)
    metal = M.mul(M.lerp(M.lerp(0.85, 0.45, tarnish), 0.9, rub), M.math("SUBTRACT", 1.0, M.mul(dirt, 0.7)))
    return M.out(base, rough, metal, M.bump(M.bw(col), 0.25, 0.0004))


def mat_bolt():
    M = Mat("src_bolt")
    col = M.img(acg("Metal038", "Color"), M.scaled(1.0 / 0.15), box=0.3).outputs["Color"]
    base = M.mix(col, srgb(0.48, 0.47, 0.44), 0.3)
    o = M.tc("Object")
    rustm = M.rng(M.add(M.noise(o, 70.0, 5, 0.6), M.mul(M.math("SUBTRACT", 1.0, M.ao(0.006, 8)), 0.5)), 0.6, 0.8)
    base = M.mix(base, srgb(0.33, 0.17, 0.08), rustm)
    base, _d = cavity_dirt(M, base, 0.004, 0.6)
    return M.out(base, M.lerp(0.42, 0.9, rustm), M.lerp(0.9, 0.2, rustm), M.bump(rustm, 0.4, 0.0003))


def mat_forged():
    """Bolt-cutter jaws: black forging scale, rust spots, a bright ground cutting edge."""
    M = Mat("src_jaw")
    col = M.img(acg("Metal038", "Color"), M.scaled(1.0 / 0.2), box=0.3).outputs["Color"]
    base = M.mix(col, srgb(0.07, 0.07, 0.07), 0.8)
    o = M.tc("Object")
    x, y, _z = M.xyz(o)
    rustm = M.rng(M.noise(o, 40.0, 5, 0.6), 0.56, 0.74)
    base = M.mix(base, srgb(0.27, 0.14, 0.07), rustm)
    wear = M.rng(M.add(edge_wear(M, 0.0015), M.mul(M.noise(o, 200.0, 4, 0.6), 0.4)), 0.75, 0.95)
    edge = M.mul(M.rng(M.math("ABSOLUTE", x), 0.0030, 0.0014), M.rng(y, 0.545, 0.56))
    bright = M.math("MAXIMUM", edge, M.mul(wear, 0.7))
    base = M.mix(base, srgb(0.55, 0.54, 0.51), bright)
    base, _d = cavity_dirt(M, base, 0.005, 0.7)
    rough = M.lerp(M.lerp(0.7, 0.9, rustm), 0.32, bright)
    metal = M.lerp(M.lerp(0.65, 0.2, rustm), 1.0, bright)
    return M.out(base, rough, metal, M.bump(M.add(rustm, M.mul(M.noise(o, 600.0, 3, 0.6), 0.2)), 0.35, 0.0004))


def mat_painted(name, paint):
    M = Mat(name)
    o = M.tc("Object")
    chips = M.rng(M.add(M.mul(edge_wear(M, 0.0015), 0.8), M.mul(M.noise(o, 70.0, 6, 0.65), 0.5)), 0.62, 0.8)
    rust = M.rng(M.noise(o, 16.0, 5, 0.6), 0.56, 0.70)                  # spots where the paint flaked off
    steel = M.img(acg("Metal038", "Color"), M.scaled(1.0 / 0.2), box=0.3).outputs["Color"]
    steel = M.mix(steel, srgb(0.28, 0.17, 0.10), M.rng(M.noise(o, 30.0, 4, 0.6), 0.4, 0.7))
    pcol = M.mix(paint, srgb(0.30, 0.30, 0.30), M.mul(M.noise(o, 12.0, 3, 0.5), 0.25))
    pcol = M.mix(pcol, srgb(0.24, 0.22, 0.19), 0.3)                    # dust film over the old paint
    bare = M.math("MAXIMUM", chips, M.mul(rust, 0.9))
    base = M.mix(pcol, steel, bare)
    base = M.mix(base, srgb(0.26, 0.13, 0.06), M.mul(rust, 0.7))       # flaked spots have rusted
    base, _d = cavity_dirt(M, base, 0.005, 0.6)
    rough = M.lerp(M.add(0.55, M.mul(M.noise(o, 25.0, 3, 0.5), 0.15)), 0.75, bare)
    metal = M.mul(M.mul(chips, 0.8), M.math("SUBTRACT", 1.0, M.mul(rust, 0.8)))
    return M.out(base, rough, metal, M.bump(M.mul(bare, -1.0), 0.4, 0.0003))


def mat_grip():
    M = Mat("src_grip")
    o = M.tc("Object")
    col = M.img(ext("plastic_smudged", "diff"), M.scaled(1.0 / 0.12), box=0.3).outputs["Color"]
    red = M.mix(srgb(0.50, 0.05, 0.04), srgb(0.40, 0.13, 0.10), M.rng(M.noise(o, 10.0, 3, 0.5), 0.3, 0.8))
    base = M.mix(red, M.mix(red, col, 1.0, "MULTIPLY"), 0.6)
    _x, y, _z = M.xyz(o)
    ribs = M.mul(M.wave(o, 105.0, "BANDS", "Y"), M.mul(M.rng(y, 0.02, 0.03), M.rng(y, 0.145, 0.135)))
    base, _d = cavity_dirt(M, base, 0.004, 0.7, srgb(0.10, 0.07, 0.05))
    rough = M.add(0.52, M.mul(M.noise(o, 40.0, 3, 0.5), 0.15))
    return M.out(base, rough, 0.0, M.bump(ribs, 0.6, 0.0006))


# ============================================================================ item: gate key with its 表門 tag
def mat_tag_wood():
    M = Mat("src_tag_wood")
    x, y, z = M.xyz(M.tc("Object"))
    vec = M.vec(M.add(y, 0.35), M.add(x, 0.501), z)        # grain along the tag, inside one clean board
    col = M.img(os.path.join(DL, "ph", "hinoki_planks", "hinoki_planks_diff_1k.jpg"), vec).outputs["Color"]
    o = M.tc("Object")
    base = M.mix(col, srgb(0.55, 0.48, 0.38), 0.5)
    base = M.mix(base, srgb(0.36, 0.30, 0.23), M.mul(M.rng(M.geo("Pointiness"), 0.51, 0.6), 0.7))
    base = M.mix(base, srgb(0.40, 0.35, 0.28), M.mul(M.rng(M.noise(o, 30.0, 4, 0.6), 0.5, 0.75), 0.5))
    base, _d = cavity_dirt(M, base, 0.003, 0.5, srgb(0.25, 0.20, 0.15))
    base, ink = M.decal("tag_hyomon.png", base)
    return M.out(base, M.lerp(0.82, 0.6, ink), 0.0, M.bump(M.bw(col), 0.3, 0.0004))


def build_key():
    mats = {"iron": mat_old_iron("src_key_iron"), "tag": mat_tag_wood(),
            "twine": mat_fibre("src_twine", srgb(0.62, 0.52, 0.37), srgb(0.36, 0.29, 0.20))}
    mb = MB()
    zc = 0.0048
    F = mb.annulus(ring_pts(28, 0.0150, 0.0175), ring_pts(28, 0.0090, 0.0110), zc - 0.0025, zc + 0.0025, "iron")
    mb.bevel(F, 0.0008, 1)
    prof = [(0.0, 0.0150), (0.0040, 0.0150), (0.0046, 0.0168), (0.0048, 0.0190), (0.0043, 0.0212),
            (0.0040, 0.0232), (0.0047, 0.0248), (0.0047, 0.0266), (0.0040, 0.0282), (0.0040, 0.1000),
            (0.0035, 0.1016), (0.0, 0.1022)]
    mb.lathe(prof, 16, "iron", M=Matrix.Translation((0.0, 0.0, zc)))
    bit = [(0.0030, 0.0830), (0.0175, 0.0830), (0.0175, 0.0870), (0.0135, 0.0870), (0.0135, 0.0895),
           (0.0175, 0.0895), (0.0175, 0.0935), (0.0110, 0.0935), (0.0110, 0.0952), (0.0175, 0.0952),
           (0.0175, 0.0995), (0.0030, 0.0995)]
    F = mb.prism(ccw(bit), zc - 0.0015, zc + 0.0015, "iron")
    mb.bevel(F, 0.0004, 1)
    # wooden tag inked 表門 (the one legible text besides the jerrycan), hole at the top for the twine
    pent = [(-0.015, -0.115), (0.015, -0.115), (0.015, -0.056), (0.0, -0.045), (-0.015, -0.056)]
    outer, inner = poly_ring(pent, 40, (0.0, -0.0545), 0.0022)
    mb.annulus(outer, inner, 0.0, 0.004, "tag")
    mb.bevel([f for f in mb.bm.faces if f.material_index == mb.mi("tag")], 0.0006, 1)
    mb.decal([f for f in mb.bm.faces if f.material_index == mb.mi("tag")], (-0.015, -0.115, 0.0), (1, 0, 0),
             (0, 1, 0), 0.030, 0.070, facing=(0, 0, 1))
    # hemp twine: one loop hooked over the bow's rim, along the floor and into the tag hole
    half = [(0.0025, -0.0080, 0.0045), (0.0030, -0.0112, 0.0084), (0.0032, -0.0145, 0.0090),
            (0.0035, -0.0186, 0.0066), (0.0040, -0.0215, 0.0021), (0.0046, -0.0300, 0.0012),
            (0.0040, -0.0400, 0.0012), (0.0030, -0.0465, 0.0045), (0.0020, -0.0515, 0.0055),
            (0.0012, -0.0542, 0.0032)]
    loop = half + [(0.0, -0.0552, 0.0020)] + [(-x, y, z) for x, y, z in reversed(half)] + [(0.0, -0.0072, 0.0038)]
    mb.sweep(catmull(loop, 4, closed=True), 0.0011, 6, "twine", closed=True)
    ob = mb.to_object("Item_GateKey", mats, sharp_deg=65.0)
    return dict(parts=[ob], detail=(Vector((0.0, -0.08, 0.004)), 0.05))


# ============================================================================ item: bolt cutter (the "pliers")
def build_pliers():
    mats = {"jaw": mat_forged(), "plate": mat_painted("src_plate", srgb(0.11, 0.11, 0.12)),
            "handle": mat_painted("src_handle", srgb(0.13, 0.13, 0.14)), "bolt": mat_bolt(), "grip": mat_grip()}
    mb = MB()
    zc = 0.0150
    hprof = [(0.0085 * math.cos(2 * math.pi * k / 12), 0.0115 * math.sin(2 * math.pi * k / 12)) for k in range(12)]
    gprof = [(0.0128 * math.cos(2 * math.pi * k / 14), 0.0158 * math.sin(2 * math.pi * k / 14)) for k in range(14)]
    tailr = [0.93, 0.78, 0.50]
    for sx in (1.0, -1.0):
        hp = catmull([(sx * 0.0130, 0.468, zc), (sx * 0.0180, 0.400, zc), (sx * 0.0250, 0.280, zc),
                      (sx * 0.0300, 0.170, zc), (sx * 0.0310, 0.140, zc)], 3)
        mb.sweep(hp, 1.0, 12, "handle", prof=hprof, cap=(True, True))
        gp = catmull([(sx * 0.0297, 0.152, zc), (sx * 0.0316, 0.110, zc), (sx * 0.0331, 0.060, zc),
                      (sx * 0.0339, 0.012, zc), (sx * 0.0340, 0.000, zc)], 3)
        n = len(gp)
        mb.sweep(gp, 1.0, 14, "grip", prof=gprof, cap=(True, True),
                 rfun=lambda i, n=n: 1.0 if i < n - 3 else tailr[i - (n - 3)])
    jaw = [(0.0005, 0.6095), (0.0045, 0.6085), (0.0095, 0.6040), (0.0145, 0.5960), (0.0190, 0.5850),
           (0.0225, 0.5700), (0.0245, 0.5520), (0.0250, 0.5320), (0.0240, 0.5120), (0.0215, 0.4950),
           (0.0170, 0.4830), (0.0110, 0.4800), (0.0055, 0.4880), (0.0025, 0.5150), (0.0008, 0.5520)]
    for sx in (1.0, -1.0):
        F = mb.prism(ccw([(sx * x, y) for x, y in jaw]), 0.0080, 0.0220, "jaw")
        mb.bevel(F, 0.0012, 2)
    for z0, z1 in ((0.0040, 0.0080), (0.0220, 0.0260)):
        F = mb.prism(rounded_rect(0.060, 0.080, 0.012, 4, 0.0, 0.507), z0, z1, "plate")
        mb.bevel(F, 0.0009, 1)
    for bx, by in ((0.0175, 0.532), (-0.0175, 0.532), (0.0165, 0.482), (-0.0165, 0.482)):
        F = mb.prism(ring_pts(6, 0.0062, cx=bx, cy=by, phase=math.pi / 6), 0.0260, 0.0305, "bolt")
        mb.bevel(F, 0.0006, 1)
        F = mb.prism(ring_pts(12, 0.0030, cx=bx, cy=by), 0.0305, 0.0325, "bolt")
        mb.bevel(F, 0.0004, 1)
        F = mb.prism(ring_pts(12, 0.0058, cx=bx, cy=by), 0.0008, 0.0040, "bolt")
        mb.bevel(F, 0.0008, 1)
    ob = mb.to_object("Item_Pliers", mats, sharp_deg=38.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.54, 0.015)), 0.075))


# ============================================================================ item: diary pages (4 looks)
def mat_indigo_cover(W, H):
    M = Mat("src_cover")
    col = M.img(ext("linen_aged", "diff"), M.scaled(1.0 / 0.12), box=0.25).outputs["Color"]
    o = M.tc("Object")
    fade = M.rng(M.noise(o, 8.0, 4, 0.55), 0.3, 0.75)
    base = M.mix(srgb(0.08, 0.11, 0.22), srgb(0.22, 0.27, 0.38), M.mul(fade, 0.7))
    base = M.mix(base, M.mix(base, col, 1.0, "MULTIPLY"), 0.35)                         # cloth texture
    stains = M.rng(M.noise(o, 6.0, 4, 0.6), 0.62, 0.76)
    base = M.mix(base, srgb(0.24, 0.21, 0.16), M.mul(stains, 0.45))                     # old water stains
    # worn only along the cover's outline (pointiness smears across a whole cell on a thin sheet)
    x, y, _z = M.xyz(o)
    edge = M.math("MINIMUM", M.math("SUBTRACT", W / 2, M.math("ABSOLUTE", x)),
                  M.math("SUBTRACT", H / 2, M.math("ABSOLUTE", y)))
    worn = M.rng(M.add(M.rng(edge, 0.0035, 0.0), M.mul(M.noise(o, 150.0, 4, 0.6), 0.45)), 0.75, 0.95)
    base = M.mix(base, srgb(0.50, 0.48, 0.43), M.mul(worn, 0.8))
    base, _d = cavity_dirt(M, base, 0.003, 0.4)
    weave = M.mul(M.wave(o, 650.0, "BANDS", "X"), M.wave(o, 650.0, "BANDS", "Y"))
    return M.out(base, M.add(0.78, M.mul(worn, 0.1)), 0.0, M.bump(M.add(weave, M.mul(M.bw(col), 0.5)), 0.25, 0.0003))


def mat_pages():
    M = Mat("src_pages")
    col = M.img(ext("paper_aged", "diff"), M.scaled(1.0 / 0.2), box=0.2).outputs["Color"]
    base = M.mix(col, srgb(0.80, 0.71, 0.54), 0.6)
    o = M.tc("Object")
    lines = M.wave(o, 520.0, "BANDS", "Z", distortion=4.0, detail=3.0)
    base = M.mix(base, srgb(0.55, 0.47, 0.34), M.mul(lines, 0.35))
    base = M.mix(base, srgb(0.45, 0.38, 0.28), M.mul(M.rng(M.noise(o, 20.0, 4, 0.6), 0.5, 0.8), 0.5))
    base, _d = cavity_dirt(M, base, 0.002, 0.5)
    return M.out(base, 0.85, 0.0, M.bump(lines, 0.3, 0.0002))


def mat_photo_front():
    M = Mat("src_photo_front")
    base, _a = M.decal("photo_front.png", srgb(0.86, 0.83, 0.76))
    o = M.tc("Object")
    scratch = M.rng(M.noise(o, 300.0, 6, 0.7, 2.0), 0.62, 0.70)
    base = M.mix(base, srgb(0.80, 0.78, 0.72), M.mul(scratch, 0.5))
    worn = M.rng(M.geo("Pointiness"), 0.52, 0.6)
    base = M.mix(base, srgb(0.88, 0.86, 0.80), M.mul(worn, 0.6))
    return M.out(base, M.add(0.30, M.mul(scratch, 0.35)), 0.0, M.bump(scratch, 0.15, 0.0002))


def build_notebook():
    mats = {"cover": mat_indigo_cover(0.150, 0.210), "pages": mat_pages(),
            "slip": mat_paper("src_slip", "paper_aged", srgb(0.88, 0.84, 0.74), decal="notebook_title.png", tile=0.25),
            "thread": mat_fibre("src_thread", srgb(0.84, 0.81, 0.72), srgb(0.62, 0.58, 0.50), rough=0.6, scale=1.4)}
    mb = MB()
    W, H, t0 = 0.150, 0.210, 0.0106
    F = mb.prism(rounded_rect(W, H, 0.002, 2), 0.0, 0.0009, "cover")
    mb.bevel(F, 0.0003, 1)
    F = mb.prism(rounded_rect(W - 0.0025, H - 0.003, 0.0015, 2, cx=-0.0008), 0.0009, t0, "pages")
    mb.bevel(F, 0.0005, 1)

    def lift(x, y):     # the front cover has warped up at the fore-edge's lower corner (binding on +X)
        sx = max(0.0, (-x / (W / 2) - 0.35) / 0.65)
        sy = max(0.0, (-y / (H / 2) - 0.35) / 0.65)
        return 0.0028 * (sx * sy) ** 1.5 + 0.00015 * math.sin(x * 40.0) * math.sin(y * 31.0)

    def cover(u, v, dz=0.0):
        x, y = (u - 0.5) * W, (v - 0.5) * H
        return (x, y, t0 + 0.00045 + lift(x, y) + dz)

    mb.sheet(12, 16, cover, 0.0009, "cover", front_uv=False, back_uv=False)
    sw, sh = 0.030, 0.100                       # 題簽 at the upper left
    sx0, sy0 = -W / 2 + 0.009, H / 2 - 0.009 - sh
    mb.sheet(3, 8, lambda u, v: cover((sx0 + u * sw) / W + 0.5, (sy0 + v * sh) / H + 0.5, 0.00065), 0.0002, "slip",
             back_uv=False)
    hx, zt = W / 2 - 0.011, t0 + 0.0015
    mb.sweep([(hx, -H / 2 - 0.0012, zt - 0.0012), (hx, -H / 2 + 0.003, zt), (hx, H / 2 - 0.003, zt),
              (hx, H / 2 + 0.0012, zt - 0.0012)], 0.0006, 5, "thread", cap=(True, True))
    for y in (-0.072, -0.024, 0.024, 0.072):    # 四つ目綴じ: the thread wraps the spine at each hole
        mb.sweep(catmull([(hx, y, zt), (W / 2 - 0.002, y, zt), (W / 2 + 0.0004, y, zt - 0.0018),
                          (W / 2 + 0.0007, y, 0.0058), (W / 2 + 0.0004, y, 0.0012), (W / 2 - 0.0015, y, 0.0004)], 2),
                 0.0006, 5, "thread", cap=(True, True))
    ob = mb.to_object("Item_Diary_Notebook", mats, sharp_deg=75.0)
    return dict(parts=[ob], detail=(Vector((-0.04, 0.05, 0.012)), 0.06))


def build_letter():
    mats = {"env": mat_paper("src_envelope", "paper_white", srgb(0.88, 0.85, 0.77), decal="envelope_front.png",
                             yellow=0.3),
            "flap": mat_paper("src_flap", "paper_white", srgb(0.86, 0.83, 0.75), yellow=0.3),
            "letter": mat_paper("src_letter", "paper_white", srgb(0.93, 0.91, 0.85), decal="letter_paper.png",
                                yellow=0.2)}
    mb = MB()
    W, H = 0.120, 0.235
    mb.sheet(8, 14, lambda u, v: ((u - 0.5) * W, (v - 0.5) * H,
                                  0.0013 + 0.0007 * math.sin(math.pi * u) * math.sin(math.pi * v)), 0.0022, "env",
             back_uv=False)
    mb.sheet(6, 3, lambda u, v: ((u - 0.5) * 2 * (0.06 - 0.02 * v), H / 2 + 0.035 * v, 0.00022 + 0.0003 * v * v),
             0.0003, "flap", front_uv=False, back_uv=False)
    Lw, L0, L1 = 0.105, 0.020, 0.165

    def letter(u, v):   # pulled half out of the envelope, lying over the open flap
        y = L0 + v * (L1 - L0)
        return ((u - 0.5) * Lw, y, 0.0013 - 0.0002 * smooth01((y - (H / 2 - 0.004)) / 0.012))

    mb.sheet(6, 10, letter, 0.0006, "letter", back_uv=False)
    ob = mb.to_object("Item_Diary_Letter", mats, sharp_deg=50.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.13, 0.002)), 0.05))


def build_calendar():
    mats = {"cal": mat_paper("src_calendar", "paper_white", srgb(0.91, 0.89, 0.83), decal="calendar_page.png",
                             tile=0.4, yellow=0.35)}
    mb = MB()
    W, H = 0.26, 0.37
    rng = random.Random(5)
    jag = [rng.uniform(0.0, 1.0) for _ in range(41)]

    def vt(u, v):       # torn off the nail at the top
        if v <= 0.93:
            return v
        return v - (0.004 + 0.016 * jag[min(40, int(round(u * 40)))]) / H * ((v - 0.93) / 0.07)

    Rc, Lc = 0.016, 0.060

    def surf(u, v):
        v2 = vt(u, v)
        d = v2 * H
        x = (u - 0.5) * W
        if d < Lc:      # the bottom edge has rolled up
            ph = (Lc - d) / Rc
            y, z = -H / 2 + Lc - Rc * math.sin(ph), Rc * (1 - math.cos(ph))
        else:
            y, z = -H / 2 + d, 0.0
        z += 0.0012 * math.sin(u * 7.0 + v2 * 3.0) * math.sin(v2 * 5.0)
        c = max(0.0, (u - 0.72) / 0.28 + (v2 - 0.78) / 0.22 - 1.0)
        return (x, y, z + 0.03 * c * c + 0.0004)

    mb.sheet(20, 26, surf, 0.0003, "cal", back_uv=False, uvfun=lambda u, v: (u, vt(u, v)))
    ob = mb.to_object("Item_Diary_Calendar", mats, sharp_deg=60.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.05, 0.0)), 0.09))


def build_photo():
    mats = {"front": mat_photo_front(),
            "back": mat_paper("src_photo_back", "paper_white", srgb(0.90, 0.88, 0.82), decal="photo_back.png",
                              yellow=0.3)}
    mb = MB()
    W, H = 0.084, 0.1072

    def surf(u, v):     # cupped, one corner lifted
        x, y = (u - 0.5) * W, (v - 0.5) * H
        z = 0.0022 * ((u - 0.5) * 2) ** 2 + 0.004 * max(0.0, (v - 0.75) / 0.25) ** 2 * max(0.0, 1 - u * 1.6)
        return (x, y, z + 0.0002)

    mb.sheet(8, 10, surf, 0.0003, "front", back_mat="back", rim_mat="back")
    ob = mb.to_object("Item_Diary_Photo", mats, sharp_deg=60.0)
    return dict(parts=[ob], detail=None)


# ============================================================================ item: rusty chain (weakness)
def build_rusty_chain():
    mats = {"rust": mat_heavy_rust(),
            "ofuda": mat_paper("src_ofuda", "paper_white", srgb(0.90, 0.86, 0.76), decal="ofuda_ink.png",
                               yellow=0.45),
            "cord": mat_fibre("src_kamiyori", srgb(0.88, 0.86, 0.80), srgb(0.66, 0.63, 0.56), rough=0.8, scale=0.7)}
    mb = MB()
    wire, inl, inw = 0.012, 0.036, 0.012
    R = (inw + wire) / 2                # centreline radius of a link end
    S = (inl + wire) / 2 - R            # half length of a link's straight
    H = (inw + 2 * wire) / 2            # centre height of an upright link standing on the floor
    turns, r0, dr = 2.0, 0.150, 0.037
    coil = []
    for k in range(361):
        t = k / 360
        ph = -t * turns * 2 * math.pi
        r = r0 - dr * turns * t
        coil.append(Vector((r * math.cos(ph), r * math.sin(ph), 0.0)))
    e = coil[-1]
    tail = [e + Vector((0.010, -0.006, 0.014)), Vector((0.100, -0.028, 0.036)), Vector((0.128, -0.050, 0.041)),
            Vector((0.158, -0.072, 0.040)), Vector((0.186, -0.092, 0.020)), Vector((0.206, -0.108, 0.002)),
            Vector((0.226, -0.124, 0.0))]
    curve = coil + catmull([e] + tail, 6)[1:]
    _p, L = resample(curve, inl / 6)
    n = int(L[-1] / inl) + 1
    n -= n % 2                          # even count: the last link stands upright for the ring
    # flat links ride on the upright links' bottom wires, one wire above the floor
    frames = chain_along(mb, curve, lambda p: (0, 0, 1), inl, inl, inw, wire, 6, "rust", nend=5, count=n,
                         z_lift=lambda i, flat: wire if flat else 0.0)
    # big iron ring through the last link's end, the far side resting on the floor
    Ml = frames[-1][0]
    d = Ml.to_3x3() @ Vector((1, 0, 0))
    d = Vector((d.x, d.y, 0.0)).normalized()
    Rr, rw = 0.048, 0.0055
    th = math.asin(max(0.0, min(0.9, (Ml.translation.z - rw) / (2 * Rr))))
    rc = Ml.translation + d * (S + Rr * math.cos(th))
    rc.z = rw + Rr * math.sin(th)
    xr = d * math.cos(th) - Vector((0, 0, 1)) * math.sin(th)
    zr = Vector((0, 0, 1)) * math.cos(th) + d * math.sin(th)
    circ = [Vector((Rr * math.cos(a), Rr * math.sin(a), 0.0)) for a in [2 * math.pi * k / 28 for k in range(28)]]
    mb.sweep(circ, rw, 8, "rust", closed=True, up=(0, 0, 1), M=basis(xr, zr, rc))
    # 御札 tied with a paper cord to an upright link of the outer turn, lying inward across the coil,
    # its lower end slipping down into the centre hole
    def polar(v):
        return math.degrees(math.atan2(v.y, v.x)), math.hypot(v.x, v.y)

    cands = [(abs((polar(Mx.translation)[0] - 70.0 + 180.0) % 360.0 - 180.0), i)
             for i, (Mx, fl) in enumerate(frames)
             if not fl and 0.105 < polar(Mx.translation)[1] < 0.135 and Mx.translation.z < 0.03]
    Mt = frames[min(cands)[1]][0]
    dt = (Mt.to_3x3() @ Vector((1, 0, 0))).normalized()
    pw = Mt @ Vector((0.0, R, 0.0))                 # middle of the tied link's top wire
    rad = Vector((pw.x, pw.y, 0.0)).normalized()
    dO = Matrix.Rotation(math.radians(-12.0), 3, 'Z') @ (-rad)
    wO = Vector((0, 0, 1)).cross(dO)
    Lo, Wo, zt = 0.19, 0.065, H + R + wire / 2 + 0.0004
    A2 = Vector((pw.x, pw.y, 0.0)) - dO * 0.010
    s0 = next((k / 400 * Lo for k in range(401) if (A2 + dO * (k / 400 * Lo)).length < 0.067), Lo)

    def ofuda_z(s):
        if s < s0:
            return zt
        return 0.0005 + (zt - 0.0005) * (1.0 - smooth01((s - s0) / 0.035))

    def ofuda(u, v):
        s = (1.0 - v) * Lo
        p = A2 + dO * s + wO * ((u - 0.5) * Wo)
        return (p.x, p.y, ofuda_z(s) + 0.0012 * ((u - 0.5) * 2) ** 2 * (1.0 if s < s0 else 0.4))

    mb.sheet(4, 24, ofuda, 0.0003, "ofuda", back_uv=False)
    loopc = [Vector((0.0085 * math.cos(a), 0.0085 * math.sin(a), 0.0)) for a in [2 * math.pi * k / 12 for k in range(12)]]
    mb.sweep(loopc, 0.0016, 6, "cord", closed=True, up=(0, 0, 1), M=basis((0, 0, 1), dt, pw))
    base = Vector((pw.x, pw.y, zt + 0.00015 + 0.0014))
    for side in (-1.0, 1.0):
        mb.sweep(catmull([base + Vector((0, 0, 0.0008)), base + dO * 0.012 + wO * (0.003 * side),
                          base + dO * 0.030 + wO * (0.008 * side)], 4), 0.0014, 6, "cord", cap=(True, True))
    ob = mb.to_object("Item_RustyChain", mats, sharp_deg=65.0)
    print(f"  rusty chain: {n} links")
    return dict(parts=[ob], detail=(Vector((pw.x, pw.y, 0.03)) + dO * 0.05, 0.08))


# ============================================================================ secret exit: chains + padlock on the hatch
def hatch_context():
    wood = Mat("ctx_wood").out(srgb(0.22, 0.16, 0.11), 0.8)
    mb = MB()
    mb.prism(rounded_rect(0.96, 0.76, 0.004, 1), -0.045, -0.005, "door")
    for cx, cy, w, h in ((0.0, 0.43, 1.12, 0.06), (0.0, -0.43, 1.12, 0.06), (-0.53, 0.0, 0.06, 0.80),
                         (0.53, 0.0, 0.06, 0.80)):
        mb.prism(rounded_rect(w, h, 0.003, 1, cx, cy), -0.075, -0.045, "door")
    mb.to_object("hatch_ctx", {"door": wood}, weighted=False)


def build_exit_chain():
    """In the hatch prefab's Chain group space (Unity y 0.075 above the hatch base). Blender (x, y, z) = Unity
    (-x, z, y): door top Unity y 0.07 -> z -0.005, frame top Unity y 0.03 -> z -0.045. Chain_A follows Unity
    Euler(0, 35, 0), Chain_B Euler(0, -35, 0), as the blockout boxes did. B rides over A at the crossing; the
    padlock lies on its edge, its shackle through both crossing links; staples on the frame hold the ends."""
    mats = {"galv": mat_galv(), "brass": mat_brass(), "steel": mat_bolt(),
            "rust": mat_heavy_rust("src_staple_rust", 0.12),
            "keyhole": Mat("src_keyhole").out(srgb(0.02, 0.02, 0.02), 0.6, 0.0)}
    wire, inl, inw = 0.008, 0.030, 0.013
    R = (inw + wire) / 2
    S = (inl + wire) / 2 - R
    H = (inw + 2 * wire) / 2
    zdoor, zframe = -0.005, -0.045
    tE, tS = 0.586, 0.647
    a35 = math.radians(35.0)
    hump = 2 * H + 0.0005               # B's crossing link sits on top of A's
    parts, ends = [], []
    for name, sgn, lift in (("Chain_A", 1.0, 0.0), ("Chain_B", -1.0, hump)):
        d = Vector((math.cos(a35), sgn * math.sin(a35), 0.0))
        pts = []
        for k in range(-200, 201):
            t = tS * k / 200
            z = zdoor + (zframe - zdoor) * smooth01((abs(t) - (tE - 0.008)) / ((tS - 0.016) - (tE - 0.008)))
            z += lift * math.exp(-(t / 0.08) ** 2)
            p = d * t
            pts.append(Vector((p.x, p.y, z)))
        _p, L = resample(pts, 0.002)
        Ls = L[-1] / 2
        K = max(2, 2 * round((Ls - S) / (2 * inl)))        # even: the crossing and end links stand upright
        pitch = (Ls - S) / K
        mb = MB()
        chain_along(mb, pts, lambda p: (0, 0, 1), pitch, inl, inw, wire, 5, "galv", nend=4, start=S,
                    count=2 * K + 1, flat_first=False, z_lift=lambda i, flat: wire if flat else 0.0)
        parts.append(mb.to_object(name, mats, sharp_deg=80.0))
        ends += [(d * tS, d), (d * -tS, -d)]
        print(f"  {name}: {2 * K + 1} links, pitch {pitch * 1000:.2f} mm")
    # brass padlock on its edge south of the crossing; lower leg through A's crossing link, upper leg through B's
    zA, zB = zdoor + H, zdoor + hump + H
    hx, Tz = (zB - zA) / 2, (zA + zB) / 2
    mb = MB()
    F = mb.prism(rounded_rect(2 * (Tz - zdoor) - 0.0004, 0.060, 0.009, 3), 0.0, 0.020, "brass")
    mb.bevel(F, 0.0015, 2)
    yl = 0.066
    sh = [(hx, 0.024, 0.010), (hx, yl, 0.010)] + \
         [(hx * math.cos(a), yl + hx * math.sin(a), 0.010) for a in [math.pi * k / 10 for k in range(1, 10)]] + \
         [(-hx, yl, 0.010), (-hx, 0.024, 0.010)]
    mb.sweep(sh, 0.0042, 10, "steel", cap=(True, True))
    arc = [(0.0030 * math.cos(a), -0.004 + 0.0030 * math.sin(a)) for a in [math.radians(-68 + 316 * k / 14)
                                                                           for k in range(15)]]
    mb.prism(ccw([(-0.0020, -0.0150), (0.0020, -0.0150)] + arc), 0.0198, 0.0203, "keyhole")
    rot = Matrix(((0, 0, -1, 0), (0, 1, 0, 0), (1, 0, 0, 0), (0, 0, 0, 1)))  # local x -> up, local z -> -x
    bmesh.ops.transform(mb.bm, matrix=Matrix.Translation((0.010, -0.056, Tz)) @ rot, verts=mb.bm.verts[:])
    parts.append(mb.to_object("Padlock", mats, sharp_deg=40.0))
    # iron staples on the frame through each chain's end link (they stay when the chains are cut)
    mb = MB()
    Ra = H
    for p, dd in ends:
        perp = Vector((-dd.y, dd.x, 0.0))
        path = [(-Ra, 0.0, -0.008), (-Ra, 0.0, 0.0)] + \
               [(Ra * math.cos(a), 0.0, Ra * math.sin(a)) for a in [math.pi - math.pi * k / 10 for k in range(1, 10)]] + \
               [(Ra, 0.0, 0.0), (Ra, 0.0, -0.008)]
        mb.sweep(path, 0.0019, 8, "rust", cap=(True, True), M=basis(perp, (0, 0, 1), (p.x, p.y, zframe)))
    parts.append(mb.to_object("Staples", mats, sharp_deg=50.0))
    return dict(parts=parts, place=False, floor_z=-0.075, context=hatch_context,
                detail=(Vector((0.0, -0.025, 0.02)), 0.085), views=[(-25, 55), (150, 40)])


# ============================================================================ item: gasoline can (Poly Haven metal_jerrycan + stencil)
def mat_jerrycan(wc, cz, sw):
    """Original Poly Haven textures through their own UV ('orig'), plus the worn stencil on the +X side panel
    (readable standing in front of that side), dust on top and grime in the creases."""
    M = Mat("src_jerrycan")
    d = os.path.join(DL, "ph", "metal_jerrycan")
    uv = M.uv("orig")
    diff = M.img(os.path.join(d, "metal_jerrycan_diff_2k.jpg"), uv).outputs["Color"]
    arm = M.img(os.path.join(d, "metal_jerrycan_arm_2k.jpg"), uv, nc=True).outputs["Color"]
    nor = M.img(os.path.join(d, "metal_jerrycan_nor_gl_2k.jpg"), uv, nc=True).outputs["Color"]
    _ao, a_r, a_m = M.sep(arm)
    nm = M.N.new("ShaderNodeNormalMap")
    nm.uv_map = "orig"
    M.set(nm.inputs["Color"], nor)
    x, y, z = M.xyz(M.tc("Object"))
    sh = sw * 900.0 / 1600.0
    u = M.add(M.math("DIVIDE", M.math("SUBTRACT", y, wc), sw), 0.5)
    v = M.add(M.math("DIVIDE", M.math("SUBTRACT", z, cz), sh), 0.5)
    st = M.img(tsrc("can_stencil.png"), M.vec(u, v), ext="CLIP")
    sa = M.mul(st.outputs["Alpha"], M.facing("x", 0.6, 0.85))
    base = M.mix(diff, st.outputs["Color"], sa)
    o = M.tc("Object")
    dust = M.mul(M.facing("z", 0.55, 0.9), M.rng(M.noise(o, 14.0, 5, 0.6), 0.3, 0.7))
    base = M.mix(base, srgb(0.47, 0.43, 0.38), M.mul(dust, 0.55))
    base, _d = cavity_dirt(M, base, 0.012, 0.5, srgb(0.10, 0.08, 0.06))
    rough = M.lerp(M.lerp(a_r, 0.62, sa), 0.9, M.mul(dust, 0.7))
    metal = M.mul(a_m, M.math("SUBTRACT", 1.0, M.math("MAXIMUM", sa, M.mul(dust, 0.8))))
    return M.out(base, rough, metal, nm.outputs["Normal"])


def build_gasoline():
    d = os.path.join(DL, "ph", "metal_jerrycan")
    bpy.ops.import_scene.fbx(filepath=os.path.join(d, "metal_jerrycan_2k.fbx"))
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    for o in meshes:
        mw = o.matrix_world.copy()
        o.parent = None
        o.data.transform(mw)
        o.matrix_world = Matrix.Identity(4)
    for o in [o for o in bpy.context.scene.objects if o.type != 'MESH']:
        bpy.data.objects.remove(o, do_unlink=True)
    sel(meshes)
    if len(meshes) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = "Item_Gasoline"
    me = ob.data

    def bounds():
        pts = [v.co for v in me.vertices]
        return (Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))),
                Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))))

    mn, mx = bounds()
    if max(mx - mn) > 3.0:
        me.transform(Matrix.Scale(0.01, 4))
        mn, mx = bounds()
    if (mx - mn).x > (mx - mn).y:       # long side along +Y, side panels facing +-X
        me.transform(Matrix.Rotation(math.radians(90.0), 4, 'Z'))
        mn, mx = bounds()
    dims = mx - mn
    print("  jerrycan dims", tuple(round(c, 4) for c in dims), "tris", sum(len(p.vertices) - 2 for p in me.polygons),
          "uv layers", [u.name for u in me.uv_layers])
    for uvl in list(me.uv_layers)[1:]:
        me.uv_layers.remove(uvl)
    me.uv_layers[0].name = "orig"
    wc, cz = (mn.y + mx.y) / 2, mn.z + 0.42 * dims.z
    me.materials.clear()
    me.materials.append(mat_jerrycan(wc, cz, 0.22))
    me.polygons.foreach_set("material_index", [0] * len(me.polygons))
    return dict(parts=[ob], detail=(Vector((mx.x, wc, cz)), 0.16), detail_view=(75, 15))


# ============================================================================ pipeline
ITEMS = {
    # model name: (builder, atlas size, AO distance)
    "Item_WhiteWoodenStake": (build_stake, 1024, 0.02),
    "Item_Flashlight": (build_flashlight, 2048, 0.02),
    "Item_GateKey": (build_key, 1024, 0.01),
    "Item_Pliers": (build_pliers, 2048, 0.03),
    "Item_Diary_Notebook": (build_notebook, 1024, 0.01),
    "Item_Diary_Letter": (build_letter, 1024, 0.01),
    "Item_Diary_Calendar": (build_calendar, 2048, 0.02),
    "Item_Diary_Photo": (build_photo, 1024, 0.005),
    "Item_RustyChain": (build_rusty_chain, 2048, 0.04),
    "Hatch_ExitChain": (build_exit_chain, 2048, 0.03),
    "Item_Gasoline": (build_gasoline, 2048, 0.05),
}

# second batch (2026-11-28): its builders live in item_build_r2.py and share this module's globals
_R2 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "item_build_r2.py")
exec(compile(open(_R2, encoding="utf-8").read(), _R2, "exec"))
# fourth batch (2026-11-29): new intel items, consumables and the kill-route weapons, same pattern
_R3 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "item_build_r3.py")
exec(compile(open(_R3, encoding="utf-8").read(), _R3, "exec"))
# fifth batch (2026-12-01): 郁子的相框 and the batteries, same pattern
_R4 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "item_build_r4.py")
exec(compile(open(_R4, encoding="utf-8").read(), _R4, "exec"))
# sixth batch (2026-12-01): the map, same pattern
_R5 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "item_build_r5.py")
exec(compile(open(_R5, encoding="utf-8").read(), _R5, "exec"))
# seventh batch (2026-12-01): the three everyday keys (V1.4 3.2), same pattern
_R6 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "item_build_r6.py")
exec(compile(open(_R6, encoding="utf-8").read(), _R6, "exec"))
# seventh batch (2026-12-01): the trap, the film and the car key, same pattern
_R7 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "item_build_r7.py")
exec(compile(open(_R7, encoding="utf-8").read(), _R7, "exec"))
# eighth batch (2026-12-02): the kokkuri sheet, same pattern
_R8 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "item_build_r8.py")
exec(compile(open(_R8, encoding="utf-8").read(), _R8, "exec"))
# ninth batch (2026-12-03): the diary notebook opened, for the reading view, same pattern
_R9 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "item_build_r9.py")
exec(compile(open(_R9, encoding="utf-8").read(), _R9, "exec"))


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.unit_settings.system = 'METRIC'
    sc.world = bpy.data.worlds.new("World")
    sc.world.use_nodes = True
    setup_device(sc)
    return sc


_DEVICE = None


def setup_device(sc):
    global _DEVICE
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
                sc.cycles.device = 'GPU'
                if _DEVICE != dt:
                    print("cycles device:", dt, [d.name for d in devs])
                _DEVICE = dt
                return
    except Exception as e:  # noqa
        print("GPU setup failed:", e)
    sc.cycles.device = 'CPU'
    _DEVICE = "CPU"


def smart_uv(parts):
    for ob in parts:
        me = ob.data
        uvl = me.uv_layers.get("bake") or me.uv_layers.new(name="bake")
        me.uv_layers.active = uvl
    sel(parts)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60.0), island_margin=0.006, area_weight=0.0,
                             correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')


def split_long_islands(parts, max_aspect=4.0):
    """Long thin UV islands (stake sides, handles, chain links) pack badly into a square: cut them in chunks."""
    for ob in parts:
        me = ob.data
        uv = me.uv_layers["bake"].data
        loops = me.loops
        parent = list(range(len(me.polygons)))

        def find(a):
            while parent[a] != a:
                parent[a] = parent[parent[a]]
                a = parent[a]
            return a

        e2l = {}
        for p in me.polygons:
            idx = list(p.loop_indices)
            for j, li in enumerate(idx):
                e2l.setdefault(loops[li].edge_index, []).append((p.index, li, idx[(j + 1) % len(idx)]))
        for lst in e2l.values():
            if len(lst) != 2:
                continue
            (p1, a1, b1), (p2, a2, b2) = lst
            if loops[a1].vertex_index == loops[b2].vertex_index:
                same = (uv[a1].uv - uv[b2].uv).length < 1e-5 and (uv[b1].uv - uv[a2].uv).length < 1e-5
            else:
                same = (uv[a1].uv - uv[a2].uv).length < 1e-5 and (uv[b1].uv - uv[b2].uv).length < 1e-5
            if same:
                ra, rb = find(p1), find(p2)
                if ra != rb:
                    parent[ra] = rb
        groups = {}
        for p in me.polygons:
            groups.setdefault(find(p.index), []).append(p)
        cut = 0
        for ps in groups.values():
            us = [uv[li].uv for p in ps for li in p.loop_indices]
            mnu, mxu = min(u.x for u in us), max(u.x for u in us)
            mnv, mxv = min(u.y for u in us), max(u.y for u in us)
            w, h = mxu - mnu, mxv - mnv
            if min(w, h) < 1e-6 or max(w, h) / min(w, h) <= max_aspect:
                continue
            k = math.ceil(max(w, h) / min(w, h) / max_aspect)
            ax, lo, span = (0, mnu, w) if w >= h else (1, mnv, h)
            for p in ps:
                c = sum(uv[li].uv[ax] for li in p.loop_indices) / p.loop_total
                ch = min(k - 1, int((c - lo) / (span / k)))
                if ch:
                    for li in p.loop_indices:
                        uv[li].uv = (uv[li].uv.x + 3.0 * ch, uv[li].uv.y)
            cut += 1
        print(f"  {ob.name}: {len(groups)} UV islands, {cut} long ones cut")


def weight_uvs(parts, weights):
    """A builder's info['uv_weight'] = {source material name: factor}: scales those faces' smart-project UVs before
    packing, so a part seen up close (the shotgun's engraved action) gets more of the atlas than its share of the
    area. Only for a material that covers whole mesh pieces of its own: an island it shares with another would tear."""
    for ob in parts:
        me = ob.data
        uv = me.uv_layers["bake"].data
        names = [s.material.name if s.material else "" for s in ob.material_slots]
        n = 0
        for p in me.polygons:
            f = weights.get(names[p.material_index]) if p.material_index < len(names) else None
            if f:
                for li in p.loop_indices:
                    uv[li].uv = uv[li].uv * f
                n += 1
        if n:
            print(f"  {ob.name}: {n} faces weighted in the atlas")


def unwrap(parts, res, weights=None, fix=None):
    smart_uv(parts)
    if fix:                 # a builder's info['uv_fix'](parts): its own UVs for some faces before packing
        fix(parts)
    if weights:
        weight_uvs(parts, weights)
    split_long_islands(parts)
    sel(parts)
    bpy.ops.object.mode_set(mode='EDIT')
    try:
        bpy.context.scene.tool_settings.use_uv_select_sync = True
        bpy.ops.mesh.select_all(action='SELECT')
        try:
            bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=8.0 / res)
        except TypeError:
            bpy.ops.uv.pack_islands(rotate=True, margin=8.0 / res)
    except Exception as e:  # noqa
        print("pack_islands failed:", e)
    bpy.ops.object.mode_set(mode='OBJECT')
    # how much of the atlas the islands cover
    area = 0.0
    for ob in parts:
        uv = ob.data.uv_layers["bake"].data
        for p in ob.data.polygons:
            li = list(p.loop_indices)
            for a, b in zip(li[1:-1], li[2:]):
                p0, p1, p2 = uv[li[0]].uv, uv[a].uv, uv[b].uv
                area += abs((p1 - p0).cross(p2 - p0)) / 2
    print(f"  UV coverage {area * 100:.0f}%")


def bake(model, parts, res, ao_dist):
    sc = bpy.context.scene
    d = os.path.join(BAKE, model)
    os.makedirs(d, exist_ok=True)
    imgs = {}
    for k in ("base", "rough", "metal", "normal", "ao"):
        im = bpy.data.images.new(f"{model}_{k}", res, res, alpha=False)
        im.colorspace_settings.name = "sRGB" if k == "base" else "Non-Color"
        imgs[k] = im
    mats = {s.material for ob in parts for s in ob.material_slots}
    for m in mats:
        n = m.node_tree.nodes.new("ShaderNodeTexImage")
        n.name = "BAKE_TARGET"

    def target(im):
        for m in mats:
            n = m.node_tree.nodes["BAKE_TARGET"]
            n.image = im
            m.node_tree.nodes.active = n

    sel(parts)
    rb = sc.render.bake
    rb.margin = 8
    rb.margin_type = 'EXTEND'
    rb.use_clear = True
    rb.target = 'IMAGE_TEXTURES'
    sc.cycles.use_denoising = False
    for key, sock in (("base", "Base Color"), ("rough", "Roughness"), ("metal", "Metallic")):
        t1 = time.time()
        saved = []
        for m in mats:
            nt = m.node_tree
            bsdf, out = nt.nodes["BSDF"], next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
            em = nt.nodes.new("ShaderNodeEmission")
            em.name = "BAKE_EMIT"
            src = bsdf.inputs[sock]
            if src.is_linked:
                nt.links.new(src.links[0].from_socket, em.inputs["Color"])
            else:
                v = src.default_value
                em.inputs["Color"].default_value = (v, v, v, 1.0) if isinstance(v, float) else tuple(v)
            nt.links.new(em.outputs[0], out.inputs["Surface"])
            saved.append((nt, bsdf, out, em))
        target(imgs[key])
        sc.cycles.samples = 8
        bpy.ops.object.bake(type='EMIT', uv_layer="bake")
        for nt, bsdf, out, em in saved:
            nt.nodes.remove(em)
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        print(f"  bake {key}: {time.time() - t1:.1f} s")
    t1 = time.time()
    target(imgs["normal"])
    sc.cycles.samples = 8
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', uv_layer="bake")
    print(f"  bake normal: {time.time() - t1:.1f} s")
    t1 = time.time()
    target(imgs["ao"])
    try:
        sc.world.light_settings.distance = ao_dist
    except AttributeError:
        print("no world AO distance setting; AO bake uses the default")
    sc.cycles.samples = 64
    bpy.ops.object.bake(type='AO', uv_layer="bake")
    print(f"  bake ao: {time.time() - t1:.1f} s")
    for k, im in imgs.items():
        im.filepath_raw = os.path.join(d, k + ".png")
        im.file_format = 'PNG'
        im.save()
    for m in mats:
        m.node_tree.nodes.remove(m.node_tree.nodes["BAKE_TARGET"])
    return imgs


def export_material(model, imgs):
    m = bpy.data.materials.new("M_" + model)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes.get("Principled BSDF")
    uv = nt.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "bake"

    def tex(im):
        n = nt.nodes.new("ShaderNodeTexImage")
        n.image = im
        nt.links.new(uv.outputs[0], n.inputs[0])
        return n

    nt.links.new(tex(imgs["base"]).outputs[0], b.inputs["Base Color"])
    nt.links.new(tex(imgs["rough"]).outputs[0], b.inputs["Roughness"])
    nt.links.new(tex(imgs["metal"]).outputs[0], b.inputs["Metallic"])
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nm.uv_map = "bake"
    nt.links.new(tex(imgs["normal"]).outputs[0], nm.inputs["Color"])
    nt.links.new(nm.outputs[0], b.inputs["Normal"])
    return m


def to_export(parts, mat):
    for ob in parts:
        me = ob.data
        me.materials.clear()
        me.materials.append(mat)
        me.polygons.foreach_set("material_index", [0] * len(me.polygons))
        for uvl in list(me.uv_layers):
            if uvl.name != "bake":
                me.uv_layers.remove(uvl)
        for a in [a for a in me.attributes if a.name in ("part",)]:
            me.attributes.remove(a)


def place_rest(objs, rot=None):
    """Applies the rest rotation to the mesh data, then moves everything so the bounds' bottom centre is the origin."""
    if rot is not None:
        for ob in objs:
            ob.data.transform(rot)
    pts = [v.co for ob in objs for v in ob.data.vertices]
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    off = Matrix.Translation((-(mn.x + mx.x) / 2, -(mn.y + mx.y) / 2, -mn.z))
    for ob in objs:
        ob.data.transform(off)
        ob.data.update()
    return mx - mn, off


def export_fbx(model, objs):
    sel(objs)
    path = os.path.join(FBXDIR, model + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z',
                             axis_up='Y', mesh_smooth_type='OFF', use_mesh_modifiers=True, add_leaf_bones=False,
                             bake_anim=False, path_mode='STRIP', embed_textures=False, use_custom_props=False)
    return path


def review(model, objs, detail, info, rot=None):
    sc = bpy.context.scene
    fz = info.get("floor_z", 0.0)
    pts = [ob.matrix_world @ v.co for ob in objs for v in ob.data.vertices]
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    ctr, rad = (mn + mx) / 2, (mx - mn).length / 2
    fl = bpy.data.materials.new("floor")
    fl.use_nodes = True
    fb = fl.node_tree.nodes.get("Principled BSDF")
    fb.inputs["Base Color"].default_value = srgb(0.36, 0.35, 0.33)
    fb.inputs["Roughness"].default_value = 0.85
    me = bpy.data.meshes.new("floor")
    s = max(4.0, rad * 12)
    me.from_pydata([(-s, -s, fz), (s, -s, fz), (s, s, fz), (-s, s, fz)], [], [(0, 1, 2, 3)])
    me.materials.append(fl)
    floor = bpy.data.objects.new("floor", me)
    sc.collection.objects.link(floor)
    # 10 cm ruler, 1 cm blocks
    rk = [bpy.data.materials.new("rk0"), bpy.data.materials.new("rk1")]
    for m, c in zip(rk, (0.03, 0.8)):
        m.use_nodes = True
        m.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (c, c, c, 1)
    rme = bpy.data.meshes.new("ruler")
    rv, rf = [], []
    for k in range(10):
        x0 = k * 0.01
        base = len(rv)
        for (x, y, z) in ((0, 0, 0), (0.01, 0, 0), (0.01, 0.006, 0), (0, 0.006, 0)):
            rv.append((x0 + x, y, z + 0.0012))
        rf.append((base, base + 1, base + 2, base + 3))
    rme.from_pydata(rv, [], rf)
    rme.materials.append(rk[0])
    rme.materials.append(rk[1])
    rme.polygons.foreach_set("material_index", [k % 2 for k in range(10)])
    ruler = bpy.data.objects.new("ruler", rme)
    ruler.location = (ctr.x - 0.05, mn.y - 0.035, fz)
    sc.collection.objects.link(ruler)
    if info.get("context"):
        info["context"]()
    sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.05, 0.055, 1)
    sc.world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
    D = rad * 4 + 0.4

    def light(name, az, el, power, size):
        ld = bpy.data.lights.new(name, 'AREA')
        ld.size = size
        ld.energy = power * (D / 1.0) ** 2
        lo = bpy.data.objects.new(name, ld)
        dvec = Vector((math.cos(math.radians(el)) * math.sin(math.radians(az)),
                       -math.cos(math.radians(el)) * math.cos(math.radians(az)), math.sin(math.radians(el))))
        lo.location = ctr + dvec * D
        lo.rotation_euler = (-dvec).to_track_quat('-Z', 'Y').to_euler()
        sc.collection.objects.link(lo)

    # area light irradiance ~ P / (pi D^2): these give the key about 2.5 W/m2 at the item whatever its size
    # big soft boxes: same irradiance, low radiance, so flat metal does not mirror the lights as white patches
    light("key", -40, 50, 8.0, D * 1.0)
    light("fill", 60, 25, 2.0, D * 1.2)
    light("rim", 160, 35, 6.0, D * 0.8)
    cd = bpy.data.cameras.new("cam")
    cd.lens = 50
    cam = bpy.data.objects.new("cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.resolution_x = sc.render.resolution_y = 720
    sc.render.film_transparent = False
    sc.cycles.samples = 96
    sc.cycles.use_denoising = True
    for vt in ("Khronos PBR Neutral", "AgX", "Standard"):     # keeps base colours, rolls highlights off
        try:
            sc.view_settings.view_transform = vt
            break
        except TypeError:
            continue
    sc.view_settings.look = 'None'
    views = [(az, el, ctr, rad * 1.08) for az, el in info.get("views", [(-35, 32), (140, 38)])]
    if detail is not None:
        views.append((*info.get("detail_view", (-20, 40)), detail[0], detail[1]))

    def shoot(az, el, tgt, r, p):
        dvec = Vector((math.cos(math.radians(el)) * math.sin(math.radians(az)),
                       -math.cos(math.radians(el)) * math.cos(math.radians(az)), math.sin(math.radians(el))))
        dist = r / math.sin(math.atan(18.0 / 50.0)) * 1.04
        cd.clip_start = max(0.001, dist * 0.02)
        cam.location = tgt + dvec * dist
        cam.rotation_euler = (-dvec).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        return p

    out = [shoot(az, el, tgt, r, os.path.join(REVIEW, f"{model}_{i}.png")) for i, (az, el, tgt, r) in enumerate(views)]
    # extra looks for the review sheet (blood on the mirror, the needle in the dark, the gun broken open):
    # each state is (label, fn(parts by name, scene, rest rotation) -> (az, el, target, radius) or None, view)
    for p in glob.glob(os.path.join(REVIEW, f"{model}_s*.png")) + glob.glob(os.path.join(REVIEW, f"{model}_states.json")):
        os.remove(p)
    states = info.get("states") or []
    labels = []
    for k, (label, fn, view) in enumerate(states):
        v = fn({o.name: o for o in objs}, sc, rot) or view
        az, el, tgt, r = v if len(v) == 4 else (v[0], v[1], ctr, rad * 1.08)
        out.append(shoot(az, el, tgt, r, os.path.join(REVIEW, f"{model}_s{k}.png")))
        labels.append(label)
    if labels:
        import json
        with open(os.path.join(REVIEW, f"{model}_states.json"), "w", encoding="utf-8") as f:
            json.dump(labels, f, ensure_ascii=False)
    return out


def run(model):
    fn, res, ao_dist = ITEMS[model]
    print(f"==== {model}")
    t0 = time.time()
    reset_scene()
    info = fn()
    parts, glass = info["parts"], info.get("glass", [])
    if "--build-only" in FLAGS:
        tris = sum(len(p.vertices) - 2 for ob in parts + glass for p in ob.data.polygons)
        print(f"{model}: built, {tris} tris, {time.time() - t0:.1f} s")
        return
    unwrap(parts, res, info.get("uv_weight"), info.get("uv_fix"))
    # glass-type parts (own material, not in the atlas) and parts that move in the game (a needle, the barrels)
    # must not shade the others in the AO bake: hide the first, move the second out of the way meanwhile
    apart = {ob.name: Vector(info.get("bake_apart", {}).get(ob.name, (0.0, 0.0, 0.0))) for ob in parts}
    for g in glass:
        g.hide_render = True
    for ob in parts:
        ob.location += apart[ob.name]
    imgs = bake(model, parts, res, ao_dist)
    for ob in parts:
        ob.location -= apart[ob.name]
    for g in glass:
        g.hide_render = False
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SRC, model + ".blend"), compress=True)
    mat = export_material(model, imgs)
    to_export(parts, mat)
    for g in glass:
        to_export([g], g.data.materials[0])
    allobs = parts + glass
    rot = info["rest"](allobs) if info.get("rest") else None
    det = info.get("detail")
    size = off = None
    if info.get("place", True):
        size, off = place_rest(allobs, rot)
        if det is not None:
            det = (off @ (rot @ det[0] if rot is not None else det[0]), det[1])
    set_pivots(allobs, info.get("pivots"), rot, off)
    # named frames given in build space (the flashlight's barrel axis): exported as empties in the rest pose
    marks = []
    for name, m in (info.get("anchors") or {}).items():
        e = bpy.data.objects.new(name, None)
        bpy.context.scene.collection.objects.link(e)
        w = m.copy()
        if rot is not None:
            w = rot.to_4x4() @ w
        if off is not None:
            w = off @ w
        e.matrix_world = w
        marks.append(e)
    bpy.context.view_layer.update()
    export_fbx(model, allobs + marks)
    tris = sum(len(p.vertices) - 2 for ob in allobs for p in ob.data.polygons)
    print(f"{model}: {tris} tris, size {tuple(round(c, 4) for c in size) if size else '-'}, "
          f"{time.time() - t0:.0f} s to export")
    if "--no-review" not in FLAGS:
        review(model, allobs, det, info, rot)
    print(f"{model}: done in {time.time() - t0:.0f} s")


def set_pivots(objs, pivots, rot, off):
    """Moves each named part's origin to its pivot (a build-space point), so Unity can turn the part there."""
    for name, p in (pivots or {}).items():
        q = Vector(p)
        if rot is not None:
            q = rot @ q
        if off is not None:
            q = off @ q
        ob = next(o for o in objs if o.name == name)
        ob.data.transform(Matrix.Translation(-q))
        ob.data.update()
        ob.location = q
        print(f"  pivot {name}: {tuple(round(c, 4) for c in q)}")
    bpy.context.view_layer.update()


def main():
    todo = WANT or list(ITEMS)
    failed = []
    for m in todo:
        m = m if m.startswith(("Item_", "Hatch_")) else "Item_" + m
        try:
            run(m)
        except Exception:  # noqa
            import traceback
            traceback.print_exc()
            failed.append(m)
    if failed:
        print("FAILED:", failed)
        sys.exit(1)


main()
