"""Unity prefab -> Blender objects (2026-12-01), for the photo studio of 郁子的相框 (item_photos.py).

Reads a builder-made prefab (GameObject / Transform / MeshFilter / MeshRenderer, no nested prefabs), the text
mesh assets it points at (hex vertex and index buffers), Unity's built-in Cube / Cylinder / Sphere and URP Lit
materials (_BaseMap, _BumpMap, _MetallicGlossMap, _EmissionMap, _BaseColor, _Smoothness, _Metallic, _EmissionColor).
Inactive GameObjects (the containers' Lock root) and disabled renderers stay out.

Axes: a Unity point (x, y, z) becomes Blender (-x, -z, y). That keeps the physical shape (left-handed -> right-handed)
and turns it 180 degrees about the up axis, so a prefab's front (Unity +Z) faces Blender -Y, as in front view.
Unity draws clockwise triangles, Blender counter-clockwise ones, so every triangle is reversed.

    import unity_prefab as UP
    root, objs = UP.load_prefab(prefab_path, assets_dir)   # an Empty at the origin with the parts parented to it
"""
import math
import os
import re
import struct

import bpy
from mathutils import Matrix, Quaternion, Vector

M3 = Matrix(((-1.0, 0.0, 0.0), (0.0, 0.0, -1.0), (0.0, 1.0, 0.0)))
M4 = M3.to_4x4()
M4I = M4.inverted()
BUILTIN = "0000000000000000e000000000000000"
_DOC = re.compile(r"^--- !u!(\d+) &(-?\d+)( stripped)?[ \t]*$", re.M)
_GUIDS = {}


# ---------------------------------------------------------------- Unity YAML, just the parts we need
def documents(path):
    text = open(path, encoding="utf-8").read()
    heads = list(_DOC.finditer(text))
    out = []
    for i, m in enumerate(heads):
        end = heads[i + 1].start() if i + 1 < len(heads) else len(text)
        out.append((int(m.group(1)), int(m.group(2)), text[m.end():end]))
    return out


def field(body, name):
    m = re.search(r"^[ \t]*" + name + r":[ \t]*(.*)$", body, re.M)
    return m.group(1).strip() if m else None


def inline(s):
    return {k: v.strip() for k, v in re.findall(r"(\w+):\s*([^,}]+)", s or "")}


def ref(s):
    d = inline(s)
    return int(d.get("fileID", 0)), d.get("guid", "")


def list_after(body, name):
    lines = body.split("\n")
    for i, ln in enumerate(lines):
        m = re.match(r"^(\s*)" + name + r":\s*$", ln)
        if not m:
            continue
        ind, items = m.group(1), []
        for ln2 in lines[i + 1:]:
            if ln2.startswith(ind + "- "):
                items.append(ln2[len(ind) + 2:])
            else:
                break
        return items
    return []


def guid_index(assets_dir):
    """guid -> asset path for everything under assets_dir (read once)."""
    if _GUIDS:
        return _GUIDS
    for dp, _dn, fns in os.walk(assets_dir):
        for fn in fns:
            if not fn.endswith(".meta"):
                continue
            p = os.path.join(dp, fn)
            try:
                with open(p, encoding="utf-8", errors="replace") as f:
                    head = f.read(400)
            except OSError:
                continue
            m = re.search(r"^guid: ([0-9a-f]{32})", head, re.M)
            if m:
                _GUIDS[m.group(1)] = p[:-5]
    return _GUIDS


# ---------------------------------------------------------------- meshes
_FMT = {0: ("f", 4), 1: ("e", 2), 2: ("B", 1), 4: ("H", 2), 6: ("B", 1), 8: ("H", 2), 10: ("I", 4)}


def parse_mesh(body):
    """One Mesh document -> {"name", "pos", "nrm", "uv", "subs": [(start index, count, base vertex)], "idx"}."""
    fmt = int(field(body, "m_IndexFormat") or 0)
    ib = bytes.fromhex(field(body, "m_IndexBuffer") or "")
    isz = 2 if fmt == 0 else 4
    idx = struct.unpack("<%d%s" % (len(ib) // isz, "H" if fmt == 0 else "I"), ib)
    subs = [(int(a) // isz, int(b), int(d)) for a, b, c, d, e, f in re.findall(
        r"firstByte: (\d+)\s+indexCount: (\d+)\s+topology: (\d+)\s+baseVertex: (\d+)\s+firstVertex: (\d+)\s+"
        r"vertexCount: (\d+)", body) if int(c) == 0]
    n = int(field(body, "m_VertexCount") or 0)
    chans = [tuple(int(g) for g in m) for m in re.findall(
        r"- stream: (\d+)\s+offset: (\d+)\s+format: (\d+)\s+dimension: (\d+)", body)]
    data = bytes.fromhex(field(body, "_typelessdata") or "")
    strides = {}
    for s, o, f, d in chans:
        if d:
            strides[s] = max(strides.get(s, 0), o + _FMT[f][1] * (d & 15))
    base, start = 0, {}
    for s in sorted(strides):
        start[s] = base
        base += n * strides[s]
        base = (base + 15) // 16 * 16

    def read(ch):
        if ch >= len(chans):
            return None
        s, o, f, d = chans[ch]
        d &= 15
        if not d:
            return None
        code, size = _FMT[f]
        out = []
        for v in range(n):
            p = start[s] + v * strides[s] + o
            vals = struct.unpack_from("<%d%s" % (d, code), data, p)
            if f in (2, 4):
                vals = tuple(x / (255.0 if f == 2 else 65535.0) for x in vals)
            out.append(vals)
        return out
    return {"name": field(body, "m_Name"), "pos": read(0), "nrm": read(1), "uv": read(4), "subs": subs, "idx": idx}


def mesh_assets(path, cache):
    if path not in cache:
        cache[path] = {fid: parse_mesh(body) for cls, fid, body in documents(path) if cls == 43}
    return cache[path]


def to_blender_mesh(name, m):
    """Unity mesh data -> bpy mesh (one material index per submesh)."""
    me = bpy.data.meshes.new(name)
    verts = [tuple(M3 @ Vector(p[:3])) for p in m["pos"]]
    faces, mats = [], []
    for si, (first, count, basev) in enumerate(m["subs"]):
        tri = m["idx"][first:first + count]
        for k in range(0, count - 2, 3):
            a, b, c = tri[k] + basev, tri[k + 1] + basev, tri[k + 2] + basev
            if len({a, b, c}) == 3:
                faces.append((a, c, b))
                mats.append(si)
    me.from_pydata(verts, [], faces)
    me.polygons.foreach_set("material_index", mats)
    if m["uv"]:
        uvl = me.uv_layers.new(name="UVMap")
        uv = m["uv"]
        loop_uv = []
        for poly in me.polygons:
            for li in poly.loop_indices:
                u = uv[me.loops[li].vertex_index]
                loop_uv += [u[0], u[1]]
        uvl.data.foreach_set("uv", loop_uv)
    me.update()
    if m["nrm"]:
        nr = [tuple(M3 @ Vector(n[:3])) for n in m["nrm"]]
        try:
            me.normals_split_custom_set_from_vertices(nr)
        except Exception as e:  # noqa
            print("custom normals:", name, e)
    for p in me.polygons:
        p.use_smooth = True
    return me


def builtin_mesh(fid):
    """Unity's built-in Cube (10202), Cylinder (10206: r 0.5, y -1..1) and Sphere (10207: r 0.5), Blender axes."""
    me = bpy.data.meshes.new({10202: "Cube", 10206: "Cylinder", 10207: "Sphere"}.get(fid, "Builtin%d" % fid))
    verts, faces, uvs, smooth = [], [], [], []
    if fid == 10206:
        n = 20
        for k in range(n):
            a = 2 * math.pi * k / n
            verts += [(0.5 * math.cos(a), 0.5 * math.sin(a), -1.0), (0.5 * math.cos(a), 0.5 * math.sin(a), 1.0)]
        for k in range(n):
            k2 = (k + 1) % n
            faces.append((2 * k, 2 * k2, 2 * k2 + 1, 2 * k + 1))
            uvs.append([(k / n, 0), ((k + 1) / n, 0), ((k + 1) / n, 1), (k / n, 1)])
            smooth.append(True)
        faces.append(tuple(2 * k + 1 for k in range(n)))
        faces.append(tuple(2 * k for k in reversed(range(n))))
        for f in faces[-2:]:
            uvs.append([(0.5 + 0.5 * verts[i][0] * 2, 0.5 + 0.5 * verts[i][1] * 2) for i in f])
            smooth.append(False)
    elif fid == 10207:
        nu, nv = 24, 16
        verts.append((0, 0, -0.5))
        for j in range(1, nv):
            t = math.pi * j / nv - math.pi / 2
            for k in range(nu):
                a = 2 * math.pi * k / nu
                verts.append((0.5 * math.cos(t) * math.cos(a), 0.5 * math.cos(t) * math.sin(a), 0.5 * math.sin(t)))
        verts.append((0, 0, 0.5))
        top = len(verts) - 1
        for k in range(nu):
            k2 = (k + 1) % nu
            faces.append((0, 1 + k2, 1 + k))
            uvs.append([(0.5, 0), (0.5, 0), (0.5, 0)])
            smooth.append(True)
        for j in range(nv - 2):
            for k in range(nu):
                k2 = (k + 1) % nu
                a, b = 1 + j * nu, 1 + (j + 1) * nu
                faces.append((a + k, a + k2, b + k2, b + k))
                uvs.append([(k / nu, j / nv), ((k + 1) / nu, j / nv), ((k + 1) / nu, (j + 1) / nv), (k / nu, (j + 1) / nv)])
                smooth.append(True)
        a = 1 + (nv - 2) * nu
        for k in range(nu):
            k2 = (k + 1) % nu
            faces.append((a + k, a + k2, top))
            uvs.append([(0.5, 1), (0.5, 1), (0.5, 1)])
            smooth.append(True)
    else:   # cube
        h = 0.5
        for nrm, u_ax, v_ax in (((0, -1, 0), (1, 0, 0), (0, 0, 1)), ((0, 1, 0), (-1, 0, 0), (0, 0, 1)),
                                ((1, 0, 0), (0, 1, 0), (0, 0, 1)), ((-1, 0, 0), (0, -1, 0), (0, 0, 1)),
                                ((0, 0, 1), (1, 0, 0), (0, 1, 0)), ((0, 0, -1), (1, 0, 0), (0, -1, 0))):
            nv_, ua, va = Vector(nrm), Vector(u_ax), Vector(v_ax)
            base = len(verts)
            for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                verts.append(tuple((nv_ + ua * su + va * sv) * h))
            faces.append((base, base + 1, base + 2, base + 3))
            uvs.append([(0, 0), (1, 0), (1, 1), (0, 1)])
            smooth.append(False)
    me.from_pydata(verts, [], faces)
    uvl = me.uv_layers.new(name="UVMap")
    flat = []
    for poly, uv in zip(me.polygons, uvs):
        flat += [c for t in uv for c in t]
    uvl.data.foreach_set("uv", flat)
    for p, s in zip(me.polygons, smooth):
        p.use_smooth = s
    me.update()
    return me


# ---------------------------------------------------------------- materials
def srgb_to_lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def load_material(path, assets_dir, cache):
    if path in cache:
        return cache[path]
    body = next(b for c, _f, b in documents(path) if c == 21)   # URP .mat files may lead with a MonoBehaviour
    name = field(body, "m_Name")
    tex = {}
    for k, t, s, o in re.findall(r"- (\w+):\s*\n\s*m_Texture: \{([^}]*)\}\s*\n\s*m_Scale: \{([^}]*)\}\s*\n"
                                 r"\s*m_Offset: \{([^}]*)\}", body):
        fid, guid = ref("{" + t + "}")
        if fid and guid:
            sd, od = inline("{" + s + "}"), inline("{" + o + "}")
            tex[k] = (guid, (float(sd["x"]), float(sd["y"])), (float(od["x"]), float(od["y"])))
    floats = {k: float(v) for k, v in re.findall(r"^\s*- (_\w+): ([-\d.eE]+)\s*$", body, re.M)}
    cols = {k: (float(r), float(g), float(b), float(a)) for k, r, g, b, a in re.findall(
        r"- (_\w+): \{r: ([^,]+), g: ([^,]+), b: ([^,]+), a: ([^}]+)\}", body)}
    kw = set(list_after(body, "m_ValidKeywords"))
    gi = guid_index(assets_dir)

    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    N, L = nt.nodes, nt.links
    b = N.get("Principled BSDF")
    uv = N.new("ShaderNodeUVMap")
    uv.uv_map = "UVMap"
    base_t = tex.get("_BaseMap") or tex.get("_MainTex")
    mp = N.new("ShaderNodeMapping")
    if base_t:
        mp.inputs["Scale"].default_value = (base_t[1][0], base_t[1][1], 1.0)
        mp.inputs["Location"].default_value = (base_t[2][0], base_t[2][1], 0.0)
    L.new(uv.outputs[0], mp.inputs[0])

    def image(key, color):
        t = tex.get(key)
        if not t or t[0] not in gi:
            return None
        p = gi[t[0]]
        if not os.path.exists(p):
            return None
        im = bpy.data.images.load(p, check_existing=True)
        if not color:
            im.colorspace_settings.name = "Non-Color"
        n = N.new("ShaderNodeTexImage")
        n.image = im
        L.new(mp.outputs[0], n.inputs[0])
        return n

    bc = cols.get("_BaseColor") or cols.get("_Color") or (1, 1, 1, 1)
    bcl = (srgb_to_lin(bc[0]), srgb_to_lin(bc[1]), srgb_to_lin(bc[2]), 1.0)
    tb = image("_BaseMap", True) or image("_MainTex", True)
    if tb:
        mul = N.new("ShaderNodeMix")
        mul.data_type = "RGBA"
        mul.blend_type = "MULTIPLY"
        mul.inputs["Factor"].default_value = 1.0
        L.new(tb.outputs["Color"], mul.inputs[6])
        mul.inputs[7].default_value = bcl
        L.new(mul.outputs[2], b.inputs["Base Color"])
    else:
        b.inputs["Base Color"].default_value = bcl
    if floats.get("_Surface", 0) >= 1 or floats.get("_AlphaClip", 0) >= 1:
        if tb:
            am = N.new("ShaderNodeMath")
            am.operation = "MULTIPLY"
            L.new(tb.outputs["Alpha"], am.inputs[0])
            am.inputs[1].default_value = bc[3]
            L.new(am.outputs[0], b.inputs["Alpha"])
        else:
            b.inputs["Alpha"].default_value = bc[3]
    tn = image("_BumpMap", False)
    if tn:
        nm = N.new("ShaderNodeNormalMap")
        nm.uv_map = "UVMap"
        nm.inputs["Strength"].default_value = floats.get("_BumpScale", 1.0)
        L.new(tn.outputs["Color"], nm.inputs["Color"])
        L.new(nm.outputs[0], b.inputs["Normal"])
    sm = floats.get("_Smoothness", floats.get("_Glossiness", 0.5))
    tm = image("_MetallicGlossMap", False)
    if tm:
        sep = N.new("ShaderNodeSeparateColor")
        L.new(tm.outputs["Color"], sep.inputs[0])
        L.new(sep.outputs[0], b.inputs["Metallic"])
        s = N.new("ShaderNodeMath")
        s.operation = "MULTIPLY"
        L.new(tm.outputs["Alpha"], s.inputs[0])
        s.inputs[1].default_value = sm
        r = N.new("ShaderNodeMath")
        r.operation = "SUBTRACT"
        r.inputs[0].default_value = 1.0
        L.new(s.outputs[0], r.inputs[1])
        L.new(r.outputs[0], b.inputs["Roughness"])
    else:
        b.inputs["Metallic"].default_value = floats.get("_Metallic", 0.0)
        b.inputs["Roughness"].default_value = 1.0 - sm
    if "_EMISSION" in kw:
        ec = cols.get("_EmissionColor", (0, 0, 0, 1))
        te = image("_EmissionMap", True)
        if te:
            em = N.new("ShaderNodeMix")
            em.data_type = "RGBA"
            em.blend_type = "MULTIPLY"
            em.inputs["Factor"].default_value = 1.0
            L.new(te.outputs["Color"], em.inputs[6])
            em.inputs[7].default_value = (ec[0], ec[1], ec[2], 1.0)
            L.new(em.outputs[2], b.inputs["Emission Color"])
        else:
            b.inputs["Emission Color"].default_value = (ec[0], ec[1], ec[2], 1.0)
        b.inputs["Emission Strength"].default_value = 1.0
    cache[path] = m
    return m


# ---------------------------------------------------------------- prefab
def trs(body):
    t = inline(field(body, "m_LocalPosition"))
    q = inline(field(body, "m_LocalRotation"))
    s = inline(field(body, "m_LocalScale"))
    T = Matrix.Translation((float(t["x"]), float(t["y"]), float(t["z"])))
    R = Quaternion((float(q["w"]), float(q["x"]), float(q["y"]), float(q["z"]))).to_matrix().to_4x4()
    S = Matrix.Diagonal((float(s["x"]), float(s["y"]), float(s["z"]), 1.0))
    return T @ R @ S


def load_prefab(prefab_path, assets_dir, name=None, collection=None, mesh_cache=None, mat_cache=None,
                skip=lambda go_name: False):
    """Builds the prefab under a new Empty at the origin. Returns (root, [mesh objects])."""
    mesh_cache = {} if mesh_cache is None else mesh_cache
    mat_cache = {} if mat_cache is None else mat_cache
    gi = guid_index(assets_dir)
    col = collection or bpy.context.scene.collection
    gos, trs_of, father, filt, rend, go_of = {}, {}, {}, {}, {}, {}
    for cls, fid, body in documents(prefab_path):
        if cls == 1:
            gos[fid] = {"name": field(body, "m_Name"), "active": field(body, "m_IsActive") != "0"}
        elif cls == 4:
            go = ref(field(body, "m_GameObject"))[0]
            go_of[fid] = go
            trs_of[go] = (fid, trs(body))
            father[fid] = ref(field(body, "m_Father"))[0]
        elif cls == 33:
            filt[ref(field(body, "m_GameObject"))[0]] = ref(field(body, "m_Mesh"))
        elif cls == 23:
            if field(body, "m_Enabled") != "0":
                rend[ref(field(body, "m_GameObject"))[0]] = [ref(s) for s in list_after(body, "m_Materials")]
    tr_go = {tid: go for tid, go in go_of.items()}

    def chain(go):
        """Transforms from the root down to go, and whether every GameObject on the way is active."""
        mats, ok, tid = [], True, trs_of[go][0]
        while tid:
            g = tr_go[tid]
            ok = ok and gos[g]["active"] and not skip(gos[g]["name"])
            if father.get(tid):
                mats.append(trs_of[g][1])
            tid = father.get(tid)
        W = Matrix.Identity(4)
        for m in reversed(mats):
            W = W @ m
        return W, ok

    root = bpy.data.objects.new(name or os.path.splitext(os.path.basename(prefab_path))[0], None)
    col.objects.link(root)
    objs = []
    for go, (mfid, mguid) in filt.items():
        if go not in rend:
            continue
        W, ok = chain(go)
        if not ok:
            continue
        if mguid == BUILTIN:
            me = builtin_mesh(mfid)
        else:
            assets = mesh_assets(gi[mguid], mesh_cache)
            md = assets.get(mfid)
            if md is None or not md["pos"]:
                continue
            me = to_blender_mesh(md["name"], md)
        for fid, guid in rend[go]:
            mp = gi.get(guid)
            me.materials.append(load_material(mp, assets_dir, mat_cache) if mp and mp.endswith(".mat") else None)
        ob = bpy.data.objects.new(gos[go]["name"], me)
        col.objects.link(ob)
        ob.parent = root
        ob.matrix_parent_inverse = Matrix.Identity(4)
        ob.matrix_basis = M4 @ W @ M4I
        objs.append(ob)
    return root, objs


def bounds(objs):
    pts = [ob.matrix_world @ Vector(c) for ob in objs for c in ob.bound_box]
    return (Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))),
            Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))))
