"""Fourth batch of item models (2026-11-29, Docs/HakoOnna_Originality_Rework.md 2.4 / 2.6 / 7.6): the two
consumables (提神药 気付け薬, 御守 お守り), the four intel items (伏角计, 血银镜 柄鏡, 寒暖计, 金属探测仪) and the
kill route (柴刀 鉈, 镰刀 鎌, 木刀, the over-and-under hunting shotgun and its shell box).

Not run on its own: item_build.py exec()s this file after item_build_r2.py, so everything here shares that
module's globals (MB, Mat, the shared materials and helpers, ROT_Y_TO_Z, PH_MODELS, mat_rope, rope_uv, the bake /
export / review pipeline).

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <root> Tonic Omamori DipNeedle ...

Art bible 5.1: nothing on these models may read as a clue, so there are no digits anywhere (the dial, the
thermometer scale, the shell box, the detector's painted-out panel), no real brands or place names, and the
bokken's burned inscription is pseudo-glyphs.

Moving parts (Unity turns them about their own origin, which set_pivots() puts on the pivot):
  Item_DipNeedle  Needle + NeedleLume   about local up (Blender Z): + = the lit half tips toward the ring
  Item_Shotgun    Barrels               about local X through the hinge pin: - = muzzle down, breech open
                  Shell_Lower / _Upper  seated in the chambers; shown only while loaded
  Item_BloodMirror MirrorFace           own material M_Item_MirrorFace: blood = mask (mirror_blood.png) < level
"""
from mathutils import geometry as mgeo


# ============================================================================ shared helpers
def se(c, n):
    """Superellipse term: sign(c) |c|^(2/n)."""
    return math.copysign(abs(c) ** (2.0 / n), c)


def slab(mb, nu, nv, top, bot, mat, uv_top=None, uv_bot=None, uv_rim=None):
    """Closed solid between two surfaces over one (u, v) grid, top(u, v) and bot(u, v) -> point, the top facing
    along du x dv (same winding as MB.sheet). mat: a name or fn(i, j, side) with side 'top' / 'bot' / 'rim'.
    uv_*: fn(u, v) -> decal UV. Returns (top and bottom faces, rim faces)."""
    T = [[mb.bm.verts.new(Vector(top(i / nu, j / nv))) for j in range(nv + 1)] for i in range(nu + 1)]
    B = [[mb.bm.verts.new(Vector(bot(i / nu, j / nv))) for j in range(nv + 1)] for i in range(nu + 1)]
    mf = mat if callable(mat) else (lambda i, j, side: mat)
    F, R = [], []
    for i in range(nu):
        for j in range(nv):
            idx = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            f = mb.face([T[a][b] for a, b in idx], mf(i, j, "top"))
            if uv_top:
                for lp, (a, b) in zip(f.loops, idx):
                    lp[mb.duv].uv = uv_top(a / nu, b / nv)
            g = mb.face([B[a][b] for a, b in idx[::-1]], mf(i, j, "bot"))
            if uv_bot:
                for lp, (a, b) in zip(g.loops, idx[::-1]):
                    lp[mb.duv].uv = uv_bot(a / nu, b / nv)
            F += [f, g]
    edges = [((i, 0), (i + 1, 0)) for i in range(nu)] + [((nu, j), (nu, j + 1)) for j in range(nv)] + \
            [((i + 1, nv), (i, nv)) for i in range(nu)] + [((0, j + 1), (0, j)) for j in range(nv)]
    for (ai, aj), (bi, bj) in edges:
        r = mb.face([T[bi][bj], T[ai][aj], B[ai][aj], B[bi][bj]], mf(min(ai, bi), min(aj, bj), "rim"))
        if uv_rim:
            for lp, (a, b) in zip(r.loops, ((bi, bj), (ai, aj), (ai, aj), (bi, bj))):
                lp[mb.duv].uv = uv_rim(a / nu, b / nv)
        R.append(r)
    return F, R


def loft(mb, rings, mats, cap=(False, False)):
    """Surface through rings of points (same count each). Ordered like MB.lathe it faces outward: for a loft
    along T, ring = c + e1 cos a + e2 sin a with e1 x e2 = -T (along +Y: X, Z; along -Y: Z, X; along -X: Y, Z).
    cap: close the first / last ring with a centre pole. mats: one name or one per band (caps included)."""
    V = [mb.verts([tuple(p) for p in r]) for r in rings]
    if cap[0]:
        V.insert(0, mb.bm.verts.new(sum((Vector(p) for p in rings[0]), Vector()) / len(rings[0])))
    if cap[1]:
        V.append(mb.bm.verts.new(sum((Vector(p) for p in rings[-1]), Vector()) / len(rings[-1])))
    return mb.connect(V, mats)


def bevel_faces(mb, F, width, segs=1, angle=30.0):
    """MB.bevel() picks edges by the angle between face normals, and faces just made with bm.faces.new() have
    none yet (every angle reads 0, nothing is bevelled): update them first. MB.bevel() itself is left alone so
    rebuilding an approved item does not change it."""
    for f in F:
        if f.is_valid:
            f.normal_update()
    mb.bevel(F, width, segs, angle)


def sharp_between(mb, a, b):
    """Hard shading edge where faces of material a meet faces of material b (a blade's bevel line)."""
    ia, ib = mb.mi(a), mb.mi(b)
    for e in mb.bm.edges:
        if len(e.link_faces) == 2 and {e.link_faces[0].material_index, e.link_faces[1].material_index} == {ia, ib}:
            e.smooth = False


def spline1(keys, x):
    """C1 cubic through (x, value) keys, tangents from the neighbours; clamped outside the keys."""
    ks = sorted(keys)
    xs, vs = [k[0] for k in ks], [k[1] for k in ks]
    n = len(ks)
    if x <= xs[0]:
        return vs[0]
    if x >= xs[-1]:
        return vs[-1]
    i = max(j for j in range(n - 1) if xs[j] <= x)

    def m(j):
        if j == 0:
            return (vs[1] - vs[0]) / (xs[1] - xs[0])
        if j == n - 1:
            return (vs[-1] - vs[-2]) / (xs[-1] - xs[-2])
        return (vs[j + 1] - vs[j - 1]) / (xs[j + 1] - xs[j - 1])

    h = xs[i + 1] - xs[i]
    t = (x - xs[i]) / h
    return ((2 * t ** 3 - 3 * t ** 2 + 1) * vs[i] + (t ** 3 - 2 * t ** 2 + t) * h * m(i)
            + (-2 * t ** 3 + 3 * t ** 2) * vs[i + 1] + (t ** 3 - t ** 2) * h * m(i + 1))


def settle(objs, base=None, iters=8):
    """Rest rotation of an item dropped on the floor from orientation `base`: the convex-hull face straight under
    the centre of mass (area-weighted surface centroid) is turned to face the floor, again until it stops
    tipping. Returns a 4x4 rotation for item_build.run()'s rest pose."""
    R = (base if base is not None else Matrix.Identity(4)).to_3x3()
    pts, tot, com = [], 0.0, Vector()
    for ob in objs:
        me = ob.data
        pts += [v.co.copy() for v in me.vertices]
        for p in me.polygons:
            tot += p.area
            com += p.center * p.area
    com /= max(tot, 1e-12)
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in pts]
    res = bmesh.ops.convex_hull(bm, input=vs)
    junk = list({e for e in list(res["geom_interior"]) + list(res["geom_unused"]) if isinstance(e, BMVert)})
    if junk:
        bmesh.ops.delete(bm, geom=junk, context="VERTS")
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.normal_update()
    tris = [(f.verts[0].co.copy(), f.verts[1].co.copy(), f.verts[2].co.copy(), f.normal.copy()) for f in bm.faces]
    bm.free()
    down = Vector((0.0, 0.0, -1.0))
    for _ in range(iters):
        ray = R.inverted() @ down               # straight down, in the item's own frame
        hit = None
        for a, b, c, n in tris:
            if n.dot(ray) <= 0.0:
                continue
            if mgeo.intersect_ray_tri(a, b, c, ray, com, True) is not None:
                hit = n
                break
        if hit is None:
            break
        w = R @ hit
        if w.angle(down) < math.radians(0.2):
            break
        R = w.rotation_difference(down).to_matrix() @ R
    return R.to_4x4()


def review_light(sc, dark):
    """Review lights for a state shot: the normal set, or dark (a glimmer of key light, a black world) to show what
    still reads without the flashlight."""
    for nm in ("key", "fill", "rim"):
        ld = sc.objects[nm].data
        if ld.get("e0") is None:
            ld["e0"] = ld.energy
        ld.energy = ld["e0"] * ((0.05 if nm == "key" else 0.0) if dark else 1.0)
    sc.world.node_tree.nodes["Background"].inputs[0].default_value = \
        (0.002, 0.002, 0.0025, 1.0) if dark else (0.05, 0.05, 0.055, 1.0)


# ============================================================================ shared materials
def mat_blued(name, tile=0.2, wear=1.0, rust=0.5, silver=False):
    """Gun and tool steel: blue-black (or the receiver's grey 'coin' finish), bright where it rubbed, rust freckles."""
    M = Mat(name)
    o = M.tc("Object")
    v = M.scaled(1.0 / tile)
    col = M.img(acg("Metal038", "Color"), v, box=0.3).outputs["Color"]
    rg = M.bw(M.img(acg("Metal038", "Roughness"), v, nc=True, box=0.3).outputs["Color"])
    if silver:
        base = M.mix(col, srgb(0.58, 0.58, 0.56), 0.55)
        base = M.mix(base, srgb(0.27, 0.26, 0.24), M.mul(M.rng(M.noise(o, 25.0, 4, 0.6), 0.45, 0.75), 0.55))
    else:
        base = M.mix(col, srgb(0.045, 0.050, 0.062), 0.84)
        base = M.mix(base, srgb(0.17, 0.15, 0.13), M.mul(M.rng(M.noise(o, 18.0, 4, 0.6), 0.45, 0.75), 0.45))
    ew = M.rng(M.add(edge_wear(M, 0.0010), M.mul(M.noise(o, 260.0, 5, 0.6), 0.4)), 0.70, 0.95)
    base = M.mix(base, srgb(0.52, 0.52, 0.50), M.mul(ew, 0.75 * wear))
    rs = M.rng(M.add(M.noise(o, 90.0, 5, 0.65), M.mul(M.math("SUBTRACT", 1.0, M.ao(0.006, 8)), 0.4)), 0.66, 0.80)
    rc = M.img(ext("rust_coarse_01", "diff"), M.scaled(1.0 / 0.12), box=0.3).outputs["Color"]
    rsa = M.mul(rs, rust)
    base = M.mix(base, rc, rsa)
    base, dirt = cavity_dirt(M, base, 0.004, 0.7, srgb(0.06, 0.05, 0.04))
    rough = M.lerp(M.rng(rg, 0.0, 1.0, 0.30, 0.48), 0.85, rsa)
    rough = M.lerp(rough, 0.28, M.mul(ew, wear))
    metal = M.lerp(0.9, 0.2, M.math("MAXIMUM", rsa, M.mul(dirt, 0.6)))
    h = M.add(M.mul(rsa, 0.5), M.mul(M.noise(o, 700.0, 3, 0.5), 0.1))
    return M.out(base, rough, metal, M.bump(h, 0.3, 0.0003))


def mat_blade(name, ground):
    """Edge-tool steel. ground: the honed bevel, bright with scratches along the edge (X); else the black forging
    scale of the flats and the spine. Rust in spots either way: years in a shed."""
    M = Mat(name)
    o = M.tc("Object")
    streak = M.noise(M.vmath("MULTIPLY", o, (30.0, 1600.0, 1600.0)), 1.0, 3, 0.6)
    rs = M.rng(M.noise(o, 55.0, 5, 0.65), 0.60, 0.76)
    rc = M.img(ext("rust_coarse_01", "diff"), M.scaled(1.0 / 0.10), box=0.3).outputs["Color"]
    if ground:
        base = M.mix(srgb(0.60, 0.60, 0.58), srgb(0.40, 0.40, 0.39), streak)
        rough, metal, rsa = M.add(0.24, M.mul(streak, 0.14)), 1.0, 0.45
    else:
        col = M.img(acg("Metal038", "Color"), M.scaled(1.0 / 0.15), box=0.3).outputs["Color"]
        base = M.mix(col, srgb(0.06, 0.06, 0.06), 0.82)
        ew = M.rng(M.add(edge_wear(M, 0.0012), M.mul(M.noise(o, 200.0, 4, 0.6), 0.4)), 0.75, 0.95)
        base = M.mix(base, srgb(0.36, 0.36, 0.35), M.mul(ew, 0.6))
        rough, metal, rsa = M.lerp(0.62, 0.40, ew), M.lerp(0.55, 0.95, ew), 0.85
    r = M.mul(rs, rsa)
    base = M.mix(base, rc, r)
    base, _d = cavity_dirt(M, base, 0.004, 0.6, srgb(0.06, 0.05, 0.04))
    return M.out(base, M.lerp(rough, 0.88, r), M.lerp(metal, 0.15, r),
                 M.bump(M.add(M.mul(r, 0.6), M.mul(streak, 0.15)), 0.35, 0.0003))


def mat_axis_wood(name, axis, c=(0.0, 0.0), tint=srgb(0.30, 0.20, 0.12), dark=0.5, gloss=0.0):
    """Handle wood with the grain along one axis ('x' or 'y'): one clean board of the hinoki planks wrapped round
    it as on the stake, tinted, hand-darkened, rubbed pale on the edges. c: the handle's centre in the other two
    coordinates."""
    M = Mat(name)
    x, y, z = M.xyz(M.tc("Object"))
    if axis == "x":
        a, p, q = x, M.add(y, -c[0]), M.add(z, -c[1])
    else:
        a, p, q = y, M.add(x, -c[0]), M.add(z, -c[1])
    th = M.math("ARCTAN2", p, q)
    band = M.math("PINGPONG", M.math("DIVIDE", th, math.pi / 2), 1.0)
    v = M.math("SUBTRACT", 1.0, M.math("DIVIDE", M.add(M.mul(band, 54.0), 484.0), 1024.0))
    hd = os.path.join(DL, "ph", "hinoki_planks")
    diff = M.img(os.path.join(hd, "hinoki_planks_diff_1k.jpg"), M.vec(M.mul(a, 0.95), v)).outputs["Color"]
    o = M.tc("Object")
    col = M.mix(diff, tint, dark)
    grime = M.mul(M.rng(M.noise(o, 14.0, 4, 0.6), 0.45, 0.8), 0.5)
    col = M.mix(col, M.mix(col, srgb(0.10, 0.07, 0.05), 0.5), grime)
    rub = M.rng(M.add(edge_wear(M, 0.0015), M.mul(M.noise(o, 90.0, 5, 0.6), 0.4)), 0.72, 0.95)
    col = M.mix(col, M.mix(col, srgb(0.62, 0.50, 0.34), 0.6), M.mul(rub, 0.6))
    col, _d = cavity_dirt(M, col, 0.006, 0.6, srgb(0.08, 0.06, 0.04))
    rough = M.lerp(M.add(0.66 - gloss, M.mul(M.noise(o, 30.0, 3, 0.5), 0.12)), 0.5, rub)
    return M.out(col, rough, 0.0, M.bump(M.bw(diff), 0.4, 0.0006))


def mat_card(name, decal, tint):
    """Printed card box: the print (decal UV) on aged card, the card showing through on worn edges."""
    M = Mat(name)
    o = M.tc("Object")
    col = M.img(ext("paper_aged", "diff"), M.scaled(1.0 / 0.2), box=0.25).outputs["Color"]
    base = M.mix(col, tint, 0.6)
    base, _ink = M.decal(decal, base)
    rub = M.rng(M.add(edge_wear(M, 0.0012), M.mul(M.noise(o, 160.0, 4, 0.6), 0.45)), 0.72, 0.95)
    base = M.mix(base, srgb(0.62, 0.56, 0.45), M.mul(rub, 0.8))
    base = M.mix(base, srgb(0.30, 0.25, 0.18), M.mul(M.rng(M.noise(o, 9.0, 4, 0.6), 0.5, 0.8), 0.3))
    base, _d = cavity_dirt(M, base, 0.004, 0.5, srgb(0.12, 0.09, 0.06))
    fib = M.noise(o, 900.0, 3, 0.6)
    return M.out(base, M.lerp(0.62, 0.85, rub), 0.0, M.bump(M.add(M.mul(M.bw(col), 0.5), M.mul(fib, 0.5)), 0.12, 0.0003))


def mat_lume():
    """Luminous paint on the needle's pointer half: its own material (emission), not baked."""
    m = bpy.data.materials.new("M_Item_Lume")
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = srgb(0.80, 0.86, 0.62)
    b.inputs["Roughness"].default_value = 0.5
    b.inputs["Emission Color"].default_value = srgb(0.55, 0.95, 0.55)
    b.inputs["Emission Strength"].default_value = 1.5
    return m


# ============================================================================ item: 気付け薬 (提神药), a 50 ml brown bottle
def mat_amber_glass():
    """Brown glass, opaque in the atlas: darker below the fill line where the tonic is, dust on the shoulder."""
    M = Mat("src_amber_glass")
    o = M.tc("Object")
    _x, y, _z = M.xyz(o)
    full = M.rng(y, 0.0665, 0.0645)
    col = M.mix(srgb(0.30, 0.13, 0.035), srgb(0.10, 0.035, 0.012), full)
    dust = M.mul(M.facing("y", 0.4, 0.9), M.rng(M.noise(o, 60.0, 4, 0.6), 0.35, 0.7))
    smear = M.rng(M.noise(M.vmath("MULTIPLY", o, (90.0, 25.0, 90.0)), 1.0, 4, 0.6), 0.45, 0.75)
    col = M.mix(col, srgb(0.42, 0.37, 0.30), M.mul(dust, 0.55))
    col, _d = cavity_dirt(M, col, 0.003, 0.5, srgb(0.10, 0.08, 0.05))
    rough = M.add(0.06, M.add(M.mul(smear, 0.10), M.mul(dust, 0.5)))
    return M.out(col, rough, 0.0, M.bump(M.noise(o, 900.0, 2, 0.5), 0.05, 0.0001))


def mat_cap():
    """Gold-anodised aluminium screw cap, ribbed round the side, scratched to bare metal."""
    M = Mat("src_tonic_cap")
    o = M.tc("Object")
    x, y, z = M.xyz(o)
    th = M.math("ARCTAN2", z, x)
    rib = M.mul(M.math("ABSOLUTE", M.math("SINE", M.mul(th, 30.0))), M.mul(M.rng(y, 0.0797, 0.0801), M.rng(y, 0.0900, 0.0896)))
    col = M.mix(srgb(0.72, 0.58, 0.30), srgb(0.50, 0.38, 0.18), M.rng(M.noise(o, 80.0, 3, 0.6), 0.3, 0.8))
    scr = M.rng(M.add(edge_wear(M, 0.0006), M.mul(M.noise(o, 400.0, 4, 0.6), 0.4)), 0.75, 0.95)
    col = M.mix(col, srgb(0.78, 0.77, 0.74), M.mul(scr, 0.7))
    col, _d = cavity_dirt(M, col, 0.002, 0.6)
    return M.out(col, M.lerp(0.32, 0.22, scr), 1.0, M.bump(rib, 0.4, 0.0002))


def build_tonic():
    mats = {"glass": mat_amber_glass(), "cap": mat_cap(),
            "label": mat_paper("src_tonic_label", "paper_white", srgb(0.93, 0.91, 0.86), decal="tonic_label.png",
                               tile=0.1, yellow=0.35, rough=0.75)}
    mb = MB()
    glass = [(0.0, 0.0016), (0.0080, 0.0012), (0.0128, 0.0003), (0.0146, 0.0), (0.0156, 0.0010), (0.0160, 0.0030),
             (0.0160, 0.0600), (0.0157, 0.0638), (0.0148, 0.0668), (0.0130, 0.0696), (0.0108, 0.0718),
             (0.0094, 0.0734), (0.0088, 0.0748), (0.0086, 0.0760), (0.0086, 0.0790), (0.0, 0.0795)]
    mb.lathe(glass, 24, "glass")
    cap = [(0.0086, 0.0750), (0.0098, 0.0752), (0.0098, 0.0788), (0.0094, 0.0792), (0.0099, 0.0796),
           (0.0099, 0.0902), (0.0094, 0.0915), (0.0084, 0.0920), (0.0, 0.0921)]
    mb.lathe(cap, 24, "cap")
    # label round 300 degrees of the body, the gap at the back; u runs left to right seen from outside
    R, a0, a1 = 0.01618, math.radians(-60.0), math.radians(240.0)

    def label(u, v):
        a = a1 - u * (a1 - a0)
        return (R * math.cos(a), 0.014 + 0.038 * v, R * math.sin(a))

    mb.sheet(32, 4, label, 0.00015, "label", back_uv=False)
    ob = mb.to_object("Item_Tonic", mats, sharp_deg=50.0)
    return dict(parts=[ob], rest=lambda objs: ROT_Y_TO_Z.copy(), detail=(Vector((0.0, 0.034, 0.016)), 0.032),
                detail_view=(-5, 15), views=[(-30, 22), (150, 30)])


# ============================================================================ item: お守り (御守), an amulet bag
def mat_omamori_cloth():
    """Brocade from omamori_cloth.png (front | back in the decal UV); the gold thread is a little metallic."""
    M = Mat("src_omamori_cloth")
    o = M.tc("Object")
    c = M.img(tsrc("omamori_cloth.png"), M.uv("decal"), ext="EXTEND").outputs["Color"]
    _r, g, b = M.sep(c)
    gold = M.rng(M.math("SUBTRACT", g, b), 0.12, 0.30)
    base = M.mix(c, srgb(0.30, 0.22, 0.16), M.mul(M.rng(M.noise(o, 25.0, 4, 0.6), 0.5, 0.8), 0.3))
    base, _d = cavity_dirt(M, base, 0.003, 0.5, srgb(0.10, 0.04, 0.03))
    weave = M.mul(M.wave(o, 2600.0, "BANDS", "X"), M.wave(o, 2600.0, "BANDS", "Y"))
    h = M.add(M.mul(gold, 0.6), M.mul(weave, 0.25))
    return M.out(base, M.lerp(0.82, 0.42, gold), M.mul(gold, 0.55), M.bump(h, 0.4, 0.0003))


def build_omamori():
    mats = {"cloth": mat_omamori_cloth(),
            "cord": mat_rope("src_omamori_cord", 0.006, srgb(0.88, 0.74, 0.44), srgb(0.55, 0.40, 0.18), strands=2,
                             bump=0.0003)}
    mb = MB()
    W, H, c = 0.045, 0.070, 0.009
    Te, Tb = 0.0047, 0.0018           # bulge of the front over the seam, seam height above the floor

    def halfw(y):                     # the two top corners cut off
        return W / 2 - c * max(0.0, (y - (H - c)) / c)

    def puff(u, v):
        return max(0.08, math.sin(math.pi * u) ** 0.45 * math.sin(math.pi * v) ** 0.35)

    def top(u, v):
        y = v * H
        return ((u - 0.5) * 2 * halfw(y), y, Tb + Te * puff(u, v))

    def bot(u, v):
        y = v * H
        return ((u - 0.5) * 2 * halfw(y), y, Tb * (1.0 - puff(u, v)))

    front = lambda u, v: (u * 0.5, v)
    back = lambda u, v: (0.5 + (1.0 - u) * 0.5, v)
    slab(mb, 12, 16, top, bot, "cloth", uv_top=front, uv_bot=back, uv_rim=front)

    rc = 0.0011
    yk = H - 0.016                    # the knot, on the front near the top

    def onfront(x, y, lift=rc * 0.9):
        return Vector((x, y, top(x / (2 * halfw(y)) + 0.5, y / H)[2] + lift))

    def cord(pts, r=rc, closed=False, n=3):
        path = catmull(pts, n, closed=closed)
        F = mb.sweep(path, r, 6, "cord", closed=closed, cap=(False, False) if closed else (True, True))
        rope_uv(mb, F, path, 6, closed=closed, cap0=not closed)

    # the hanging loop: up out of the knot, over the top seam and lying on the floor above the bag
    cord([onfront(-0.0016, yk + 0.004), onfront(-0.0016, H - 0.004), Vector((-0.0022, H + 0.002, 0.0026)),
          Vector((-0.006, H + 0.010, rc)), Vector((-0.011, H + 0.022, rc)), Vector((-0.010, H + 0.034, rc)),
          Vector((-0.003, H + 0.041, rc)), Vector((0.005, H + 0.038, rc)), Vector((0.010, H + 0.028, rc)),
          Vector((0.009, H + 0.016, rc)), Vector((0.0045, H + 0.007, rc + 0.0004)),
          Vector((0.0022, H + 0.002, 0.0026)), onfront(0.0016, H - 0.004), onfront(0.0016, yk + 0.004)], n=4)
    # the knot: two leaf loops, a fat core across them and two tails
    for s in (-1.0, 1.0):
        cord([onfront(s * 0.0015, yk + 0.0012), onfront(s * 0.0055, yk + 0.0040), onfront(s * 0.0095, yk + 0.0022),
              onfront(s * 0.0098, yk - 0.0012), onfront(s * 0.0060, yk - 0.0030), onfront(s * 0.0018, yk - 0.0010)],
             closed=True)
        cord([onfront(s * 0.0012, yk - 0.0020), onfront(s * 0.0030, yk - 0.0100), onfront(s * 0.0042, yk - 0.0190)])
    cord([onfront(-0.0030, yk, rc * 1.3), onfront(0.0, yk, rc * 1.6), onfront(0.0030, yk, rc * 1.3)], r=rc * 1.5)
    ob = mb.to_object("Item_Omamori", mats, sharp_deg=70.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.052, 0.006)), 0.028), detail_view=(-10, 62),
                views=[(-20, 60), (160, 45)])


# ============================================================================ item: 伏角計 (伏角计), an old pocket dip needle
def build_dip_needle():
    mats = {"brass": mat_brass(),
            "dial": mat_paper("src_dip_dial", "paper_aged", srgb(0.86, 0.80, 0.66), decal="dip_dial.png", tile=0.1,
                              yellow=0.25, rough=0.7),
            "steel": mat_blued("src_dip_needle", tile=0.05, wear=0.3, rust=0.25)}
    mb = MB()
    case = [(0.0, 0.0006), (0.020, 0.0004), (0.030, 0.0001), (0.0335, 0.0), (0.0346, 0.0006), (0.0350, 0.0020),
            (0.0350, 0.0140), (0.0347, 0.0158), (0.0340, 0.0170), (0.0330, 0.0175), (0.0318, 0.0172),
            (0.0313, 0.0160), (0.0312, 0.0150), (0.0312, 0.0062), (0.0, 0.0056)]
    mb.lathe(case, 48, "brass", M=ROT_Y_TO_Z)
    F = mb.prism(ring_pts(48, 0.0311), 0.0058, 0.0064, "dial")
    mb.decal(F, (-0.0311, -0.0311, 0.0), (1, 0, 0), (0, 1, 0), 0.0622, 0.0622, facing=(0, 0, 1))
    zN = 0.0105                       # the needle's plane; it turns about Z (the dial's normal)
    mb.lathe([(0.0, 0.0063), (0.0006, 0.0063), (0.0006, zN - 0.0006), (0.0, zN - 0.0006)], 6, "brass", M=ROT_Y_TO_Z)
    # crown at +Y (up, when it hangs) and the bow through it, lying on the floor
    zs = 0.009
    mb.lathe([(0.0, 0.0340), (0.0026, 0.0340), (0.0026, 0.0392), (0.0040, 0.0394), (0.0042, 0.0400),
              (0.0042, 0.0418), (0.0036, 0.0424), (0.0, 0.0426)], 12, "brass", M=Matrix.Translation((0.0, 0.0, zs)))
    Rr, wr = 0.0105, 0.0014
    th = math.asin(max(-1.0, min(1.0, (zs - wr) / (2 * Rr))))
    ctr = Vector((0.0, 0.0420, zs)) + Vector((0.0, Rr * math.cos(th), -Rr * math.sin(th)))
    ring = [(Rr * math.cos(2 * math.pi * k / 28), Rr * math.sin(2 * math.pi * k / 28), 0.0) for k in range(28)]
    mb.sweep(ring, wr, 8, "brass", closed=True, up=(0, 0, 1),
             M=basis((1, 0, 0), (0, math.sin(th), math.cos(th)), ctr))
    body = mb.to_object("Item_DipNeedle", mats, sharp_deg=40.0)
    # the needle: blued steel lozenge and hub (atlas), luminous paint on the pointer half only (own material)
    nb = MB()
    nb.prism([(0.028, 0.0), (0.0, 0.0019), (-0.028, 0.0), (0.0, -0.0019)], zN - 0.0003, zN + 0.0003, "steel")
    nb.prism(ring_pts(12, 0.0025), zN - 0.0007, zN + 0.0007, "steel")
    needle = nb.to_object("Needle", mats, sharp_deg=40.0)
    lb = MB()
    lb.prism([(0.0275, 0.0), (0.005, 0.0013), (0.005, -0.0013)], zN + 0.0003, zN + 0.00055, "lume")
    lume = lb.to_object("NeedleLume", {"lume": mat_lume()}, sharp_deg=40.0)
    planar_uv(lume, "x", "y", 0.06)
    gb = MB()
    gb.lathe([(0.0313, 0.0158), (0.022, 0.0160), (0.0, 0.0162)], 48, "glass", M=ROT_Y_TO_Z)
    glass = gb.to_object("Glass", {"glass": mat_glass()}, sharp_deg=60.0)
    planar_uv(glass, "x", "y", 0.07)

    def needle_at(deg, dark):
        def fn(P, sc, rot):
            review_light(sc, dark)
            for nm in ("Needle", "NeedleLume"):
                P[nm].rotation_euler = (0.0, 0.0, math.radians(deg))
            return None
        return fn

    states = [("黑暗里：针往上翘（她在楼上）", needle_at(35.0, True), (0, 78)),
              ("亮处：针往下垂（她在楼下）", needle_at(-35.0, False), (0, 78))]
    return dict(parts=[body, needle], glass=[glass, lume], pivots={"Needle": (0, 0, zN), "NeedleLume": (0, 0, zN)},
                bake_apart={"Needle": (0.12, 0.0, 0.0)}, detail=(Vector((0.0, 0.0, 0.012)), 0.036),
                detail_view=(-10, 60), views=[(-30, 40), (150, 40)], states=states)


# ============================================================================ item: 柄鏡 (血银镜), a bronze hand mirror
def mat_old_bronze(name="src_mirror_bronze"):
    """Cast bronze: dark, green-brown patina in the hollows, the 流水に梅 relief on the back (mirror_back.png as
    height, read straight from the object's XY) rubbed bright on its high points and on the rim."""
    M = Mat(name)
    o = M.tc("Object")
    x, y, _z = M.xyz(o)
    col = M.img(ext("bronze_old", "diff"), M.scaled(1.0 / 0.10), box=0.3).outputs["Color"]
    base = M.mix(col, srgb(0.20, 0.13, 0.07), 0.62)
    u = M.add(M.math("DIVIDE", x, 0.111), 0.5)
    v = M.add(M.math("DIVIDE", y, 0.111), 0.5)
    rel = M.bw(M.img(tsrc("mirror_back.png"), M.vec(u, v), nc=True, ext="CLIP").outputs["Color"])
    back = M.facing("-z", 0.6, 0.85)
    pat = M.rng(M.add(M.noise(o, 26.0, 5, 0.6), M.mul(M.math("SUBTRACT", 1.0, M.ao(0.004, 8)), 0.6)), 0.45, 0.75)
    base = M.mix(base, srgb(0.17, 0.22, 0.15), M.mul(pat, 0.6))
    high = M.mul(M.rng(rel, 0.62, 0.85), back)
    rub = M.rng(M.add(M.add(M.mul(high, 0.9), M.mul(edge_wear(M, 0.0012), 0.8)), M.mul(M.noise(o, 140.0, 4, 0.6), 0.3)),
                0.6, 0.95)
    base = M.mix(base, srgb(0.58, 0.44, 0.25), M.mul(rub, 0.75))
    base, dirt = cavity_dirt(M, base, 0.003, 0.8, srgb(0.06, 0.05, 0.035))
    rough = M.lerp(M.add(0.55, M.mul(pat, 0.2)), 0.32, rub)
    metal = M.mul(M.lerp(0.55, 0.95, rub), M.math("SUBTRACT", 1.0, M.mul(M.math("MAXIMUM", pat, dirt), 0.7)))
    return M.out(base, rough, metal, M.bump(M.add(M.mul(rel, back), M.mul(M.bw(col), 0.1)), 0.9, 0.0008))


def mat_mirror_face(level=0.0):
    """The mirror face, its own material: a tarnished speculum with foxing; blood (mirror_blood.png: the order in
    which it covers the face) wherever the mask is below BloodLevel, glossy and darker where it is thick.
    【建议】 a faint cold glow on the clean metal so the blood still reads in the dark."""
    M = Mat("M_Item_MirrorFace")
    o = M.tc("Object")
    lv = M.N.new("ShaderNodeValue")
    lv.name = "BloodLevel"
    lv.outputs[0].default_value = level
    mk = M.bw(M.img(tsrc("mirror_blood.png"), M.uv("bake"), nc=True, ext="EXTEND").outputs["Color"])
    d = M.math("SUBTRACT", lv.outputs[0], mk)
    blood = M.rng(d, -0.004, 0.004)
    thick = M.rng(d, 0.0, 0.06)
    tarn = M.rng(M.noise(o, 30.0, 5, 0.6), 0.45, 0.8)
    fox = M.rng(M.noise(o, 260.0, 3, 0.6), 0.66, 0.74)
    # an old tin-amalgam face: grey and cloudy rather than a clean mirror (a clean one reads as a white plate
    # whenever it catches a light)
    spec = M.mix(srgb(0.66, 0.66, 0.64), srgb(0.46, 0.43, 0.37), M.mul(tarn, 0.7))
    spec = M.mix(spec, srgb(0.20, 0.17, 0.12), M.mul(fox, 0.7))
    bcol = M.mix(srgb(0.42, 0.035, 0.025), srgb(0.17, 0.008, 0.006), thick)
    M.out(M.mix(spec, bcol, blood), M.lerp(M.add(0.17, M.mul(tarn, 0.22)), 0.16, blood), M.lerp(1.0, 0.0, blood))
    M.set(M.b.inputs["Emission Color"], srgb(0.60, 0.66, 0.74))
    M.set(M.b.inputs["Emission Strength"], M.mul(M.math("SUBTRACT", 1.0, blood), 0.12))
    return M.m


def build_blood_mirror():
    mats = {"bronze": mat_old_bronze()}
    mb = MB()
    # the disc lies face up: a raised rim round the back underneath, the face 5.4 mm up
    disc = [(0.0, 0.0012), (0.0500, 0.0012), (0.0506, 0.0006), (0.0512, 0.0), (0.0540, 0.0), (0.0548, 0.0005),
            (0.0552, 0.0018), (0.0552, 0.0042), (0.0548, 0.0055), (0.0540, 0.0060), (0.0532, 0.0061),
            (0.0526, 0.0058), (0.0524, 0.0054), (0.0, 0.0054)]
    mb.lathe(disc, 56, "bronze", M=ROT_Y_TO_Z)
    # the handle along -Y, flared where it joins the disc, a rounded end; its top stays under the face (5.0 mm)
    rings = []
    for y in (-0.046, -0.052, -0.058, -0.066, -0.080, -0.110, -0.135, -0.146, -0.1505, -0.1525):
        t = (-0.046 - y) / 0.105
        hw = 0.0075 + 0.0060 * max(0.0, 1.0 - t / 0.18) ** 2 + 0.0010 * smooth01((t - 0.7) / 0.3)
        k = 1.0 if y > -0.147 else (0.92 if y > -0.151 else 0.7)
        rings.append([(hw * k * se(math.sin(a), 3.0), y, 0.0026 + 0.0024 * k * se(math.cos(a), 3.0))
                      for a in (2 * math.pi * i / 16 for i in range(16))])
    loft(mb, rings, "bronze", cap=(False, True))
    body = mb.to_object("Item_BloodMirror", mats, sharp_deg=45.0)
    fb = MB()
    fb.prism(ring_pts(56, 0.0525), 0.0054, 0.0056, "face")
    face = fb.to_object("MirrorFace", {"face": mat_mirror_face(0.0)}, sharp_deg=60.0)
    planar_uv(face, "x", "y", 0.105)

    def blood(level, dark=False, flip=False):
        def fn(P, sc, rot):
            review_light(sc, dark)
            f = P["MirrorFace"]
            f.data.materials[0].node_tree.nodes["BloodLevel"].outputs[0].default_value = level
            vs = [f.matrix_world @ v.co for v in f.data.vertices]
            ctr = sum(vs, Vector()) / len(vs)
            if flip:                    # turned over about the handle's axis to show the cast back
                piv = Vector((ctr.x, ctr.y, 0.003))
                Mf = Matrix.Translation(piv) @ Matrix.Rotation(math.pi, 4, 'Y') @ Matrix.Translation(-piv)
                for ob in P.values():
                    ob.matrix_world = Mf @ ob.matrix_world
                ctr = Vector((ctr.x, ctr.y, 0.0054))
            return (0.0, 62.0, ctr, 0.062)
        return fn

    states = [("远：镜面边上一圈血", blood(0.20), (0, 62)), ("中：一半是血", blood(0.50), (0, 62)),
              ("近：整面都是血", blood(1.02), (0, 62)), ("黑暗里（中）", blood(0.50, dark=True), (0, 62)),
              ("背面：铸出来的流水与梅花", blood(0.0, flip=True), (0, 62))]
    # the face mirrors the review softboxes: these angles put a box edge across it instead of a whole box (white)
    return dict(parts=[body], glass=[face], detail=(Vector((0.0, -0.065, 0.004)), 0.035), detail_view=(105, 50),
                views=[(-20, 62), (105, 50)], states=states)


# ============================================================================ item: 寒暖計 (寒暖计), a wall thermometer
def mat_thermo_plate():
    """Pale varnished board with the printed scale (thermo_scale.png in the decal UV)."""
    M = Mat("src_thermo_plate")
    v = M.scaled(1.0 / 0.25)
    col = M.img(ext("wood_cabinet_worn_long", "diff"), v, box=0.25).outputs["Color"]
    mk = M.img(ext("wood_cabinet_worn_long", "mask"), v, nc=True, box=0.25, packed=True)
    o = M.tc("Object")
    base = M.mix(col, srgb(0.74, 0.62, 0.44), 0.55)
    base = M.mix(base, srgb(0.52, 0.44, 0.33), M.mul(M.rng(M.noise(o, 9.0, 4, 0.6), 0.45, 0.8), 0.4))
    base, _ink = M.decal("thermo_scale.png", base)
    rub = M.rng(M.add(edge_wear(M, 0.0010), M.mul(M.noise(o, 120.0, 4, 0.6), 0.4)), 0.72, 0.95)
    base = M.mix(base, srgb(0.80, 0.72, 0.56), M.mul(rub, 0.6))
    base, _d = cavity_dirt(M, base, 0.004, 0.6, srgb(0.16, 0.12, 0.08))
    rough = M.lerp(M.rng(mk.outputs["Alpha"], 0.0, 1.0, 0.70, 0.45), 0.6, rub)
    return M.out(base, rough, 0.0, M.bump(M.bw(col), 0.25, 0.0004))


def build_thermometer():
    mats = {"plate": mat_thermo_plate(), "spirit": Mat("src_thermo_spirit").out(srgb(0.58, 0.05, 0.04), 0.12, 0.0),
            "tin": mat_bolt()}
    mb = MB()
    W, L, T, rc = 0.042, 0.210, 0.008, 0.004
    poly = [(W / 2 - rc + rc * math.cos(math.radians(a)), rc + rc * math.sin(math.radians(a))) for a in (270, 300, 330, 360)]
    poly += [(W / 2 * math.cos(math.radians(a)), L - W / 2 + W / 2 * math.sin(math.radians(a))) for a in range(0, 181, 15)]
    poly += [(-W / 2 + rc + rc * math.cos(math.radians(a)), rc + rc * math.sin(math.radians(a))) for a in (180, 210, 240, 270)]
    outer, inner = poly_ring(poly, 80, (0.0, L - 0.014), 0.0028)
    F = mb.annulus(outer, inner, 0.0, T, "plate")
    bevel_faces(mb, F, 0.0012, 1)
    mb.decal([f for f in mb.bm.faces if f.material_index == mb.mi("plate")], (-W / 2, 0.0, T), (1, 0, 0), (0, 1, 0),
             W, L, facing=(0, 0, 1))
    za = T + 0.0050                   # the tube's axis, held off the board by the clips
    mb.lathe([(0.0, 0.0215), (0.0025, 0.0220), (0.0037, 0.0240), (0.0039, 0.0265), (0.0033, 0.0292), (0.0010, 0.0315),
              (0.0010, 0.0980), (0.0, 0.0985)], 12, "spirit", M=Matrix.Translation((0.0, 0.0, za)))
    for yc in (0.050, 0.150):         # two tin clips over the tube, nailed down
        path = catmull([(-0.0075, yc, T + 0.0003), (-0.0045, yc, T + 0.0004), (-0.0034, yc, T + 0.0045),
                        (-0.0020, yc, T + 0.0080), (0.0, yc, T + 0.0083), (0.0020, yc, T + 0.0080),
                        (0.0034, yc, T + 0.0045), (0.0045, yc, T + 0.0004), (0.0075, yc, T + 0.0003)], 3)
        mb.sweep(path, 1.0, 4, "tin", prof=rounded_rect(0.004, 0.0005, 0.0002, 1), up=(0, 1, 0))
        for sx in (-1.0, 1.0):
            mb.lathe([(0.0, T - 0.0003), (0.0011, T - 0.0003), (0.0011, T + 0.0006), (0.0007, T + 0.0009), (0.0, T + 0.0010)],
                     8, "tin", M=Matrix.Translation((sx * 0.0064, yc, 0.0)) @ ROT_Y_TO_Z)
    body = mb.to_object("Item_Thermometer", mats, sharp_deg=40.0)
    gb = MB()
    gb.lathe([(0.0, 0.0205), (0.0030, 0.0210), (0.0045, 0.0235), (0.0047, 0.0265), (0.0040, 0.0295), (0.0026, 0.0320),
              (0.0026, 0.1680), (0.0018, 0.1715), (0.0, 0.1725)], 12, "glass", M=Matrix.Translation((0.0, 0.0, za)))
    glass = gb.to_object("Glass", {"glass": mat_glass()}, sharp_deg=70.0)
    planar_uv(glass, "x", "y", 0.22)
    return dict(parts=[body], glass=[glass], detail=(Vector((0.0, 0.10, T)), 0.05), detail_view=(-20, 60),
                views=[(-30, 50), (150, 45)])


# ============================================================================ item: 金属探测仪 (Poly Haven metal_detector, CC0)
def build_metal_detector():
    d = os.path.join(PH_MODELS, "metal_detector")
    bpy.ops.import_scene.fbx(filepath=os.path.join(d, "metal_detector_1k.fbx"))
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    for o in [o for o in bpy.context.scene.objects if o.type != 'MESH']:
        bpy.data.objects.remove(o, do_unlink=True)
    sel(meshes)
    if len(meshes) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.parent = None
    ob.matrix_world = Matrix.Identity(4)      # keep its own frame: X along the shaft, Y up, Z across
    ob.name = "Item_MetalDetector"
    me = ob.data
    pts = [v.co for v in me.vertices]
    if max(max(p[i] for p in pts) - min(p[i] for p in pts) for i in range(3)) > 3.0:
        me.transform(Matrix.Scale(0.01, 4))
    for uvl in list(me.uv_layers)[1:]:
        me.uv_layers.remove(uvl)
    me.uv_layers[0].name = "orig"
    n = sum(len(p.vertices) - 2 for p in me.polygons)
    if n > 5200:                              # 15.5k in the source; a long item, 5k
        mod = ob.modifiers.new("dec", 'DECIMATE')
        mod.ratio = 5000.0 / n
        mod.delimit = {'UV'}
        apply_mods(ob)
        me = ob.data
    try:
        sel(ob)
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    except Exception as e:  # noqa
        print("  no custom normals to clear:", e)
    bm = bmesh.new()
    bm.from_mesh(me)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(40.0):
            e.smooth = False
    bm.to_mesh(me)
    bm.free()
    # material: its own textures through its own UV, the invented brand and the numbered dials painted out
    M = Mat("src_detector")
    uv = M.uv("orig")
    diff = M.img(os.path.join(d, "metal_detector_diff_1k.jpg"), uv).outputs["Color"]
    ov = M.img(tsrc("md_overlay.png"), uv, ext="CLIP")
    col = M.mix(diff, ov.outputs["Color"], ov.outputs["Alpha"])
    arm = M.img(os.path.join(d, "metal_detector_arm_1k.jpg"), uv, nc=True).outputs["Color"]
    a_ao, a_r, a_m = M.sep(arm)
    nor = M.img(os.path.join(d, "metal_detector_nor_gl_1k.jpg"), uv, nc=True).outputs["Color"]
    nm = M.N.new("ShaderNodeNormalMap")
    nm.uv_map = "orig"
    M.set(nm.inputs["Color"], nor)
    o = M.tc("Object")
    col = M.mix(col, M.mix(col, a_ao, 1.0, "MULTIPLY"), 0.5)
    col = M.mix(col, srgb(0.33, 0.31, 0.27), 0.10)
    dust = M.mul(M.facing("y", 0.5, 0.9), M.rng(M.noise(o, 12.0, 5, 0.6), 0.3, 0.7))
    col = M.mix(col, srgb(0.44, 0.41, 0.36), M.mul(dust, 0.4))
    col, _d = cavity_dirt(M, col, 0.012, 0.4, srgb(0.08, 0.07, 0.05))
    rough = M.lerp(M.lerp(a_r, 0.55, ov.outputs["Alpha"]), 0.9, M.mul(dust, 0.6))
    metal = M.mul(M.lerp(a_m, 0.0, ov.outputs["Alpha"]), M.math("SUBTRACT", 1.0, dust))
    me.materials.clear()
    me.materials.append(M.out(col, rough, metal, nm.outputs["Normal"]))
    me.polygons.foreach_set("material_index", [0] * len(me.polygons))
    # lying on the floor: shaft along Y, control box up, then let it settle
    R = settle([ob], Matrix(((0.0, 0.0, 1.0), (1.0, 0.0, 0.0), (0.0, 1.0, 0.0))).to_4x4())
    # detail: the painted-out control panel, found by its UV box; view along its normal in the rest pose
    uvd = me.uv_layers["orig"].data
    acc, nrm, cnt = Vector(), Vector(), 0
    for p in me.polygons:
        uc = sum((uvd[li].uv for li in p.loop_indices), Vector((0.0, 0.0))) / p.loop_total
        if 692 <= uc.x * 1024 <= 842 and 452 <= (1.0 - uc.y) * 1024 <= 588:
            acc += p.center
            nrm += p.normal * p.area
            cnt += 1
    pts = [v.co for v in me.vertices]
    print("  detector dims", tuple(round(max(p[i] for p in pts) - min(p[i] for p in pts), 3) for i in range(3)),
          "tris", sum(len(p.vertices) - 2 for p in me.polygons), "panel faces", cnt)
    if cnt:
        nw = (R.to_3x3() @ nrm).normalized()
        az, el = math.degrees(math.atan2(nw.x, -nw.y)), max(20.0, min(75.0, math.degrees(math.asin(nw.z))))
        det = (acc / cnt, 0.08)
    else:
        az, el = -20.0, 40.0
        det = (sum(pts, Vector()) / len(pts), 0.2)
    return dict(parts=[ob], rest=lambda objs: R, detail=det, detail_view=(az, el), views=[(-35, 35), (150, 40)])


# ============================================================================ item: 鉈 (柴刀)
def build_nata():
    mats = {"bevel": mat_blade("src_nata_bevel", True), "flat": mat_blade("src_nata_flat", False),
            "wood": mat_axis_wood("src_nata_handle", "x", (0.0, 0.0), srgb(0.24, 0.15, 0.09), 0.55, gloss=0.12),
            "iron": mat_flat_iron("src_nata_ferrule", 0.10, 0.6)}
    mb = MB()
    # X = length (blade +X), +Y = spine, -Y = edge, Z = thickness; single bevel on +Z, the back flat
    Lb, ysp, vb, nu, nv = 0.185, 0.012, 0.30, 14, 8

    def um(u):                        # denser toward the tip
        return 1.0 - (1.0 - u) ** 1.6

    def vm(v):                        # a grid line exactly on the bevel line
        return v * 2 * vb if v <= 0.5 else vb + (v - 0.5) * 2 * (1 - vb)

    def h(u):
        return 0.0062 - 0.0016 * u

    def xy(u, v):
        x = -0.004 + (Lb + 0.004) * u
        x += (0.007 * max(0.0, 1.0 - v / 0.22) ** 1.5 - 0.004 * smooth01((v - 0.8) / 0.2)) * u ** 6
        ye = -(0.036 + 0.006 * u + 0.002 * math.sin(math.pi * u))
        return x, ye + (ysp - ye) * v

    def top(u, v):
        u, v = um(u), vm(v)
        x, y = xy(u, v)
        hh = h(u)
        t = 0.0004 + (0.92 * hh - 0.0004) * v / vb if v < vb else 0.92 * hh + 0.08 * hh * smooth01((v - vb) / (1 - vb))
        return (x, y, -hh / 2 + t)

    def bot(u, v):
        u, v = um(u), vm(v)
        x, y = xy(u, v)
        return (x, y, -h(u) / 2)

    def bmat(i, j, side):
        if side == "top":
            return "bevel" if j < nv // 2 else "flat"
        return "bevel" if side == "rim" and j == 0 else "flat"

    slab(mb, nu, nv, top, bot, bmat)
    sharp_between(mb, "bevel", "flat")
    # wooden handle along -X with a slight droop, rounded butt
    N = 12

    def hrad(x):
        t = max(0.0, (-0.004 - x) / 0.146)
        return (0.0150 + 0.0012 * min(1.0, t / 0.5) + 0.0008 * max(0.0, (t - 0.5) / 0.5),
                0.0118 + 0.0010 * min(1.0, t / 0.5) + 0.0002 * max(0.0, (t - 0.5) / 0.5), -0.006 * t * t)

    def ring_x(x, k=1.0, grow=0.0):
        hy, hz, cy = hrad(x)
        return [(x, cy + (hy * k + grow) * math.cos(a), (hz * k + grow) * math.sin(a))
                for a in (2 * math.pi * i / N for i in range(N))]

    loft(mb, [ring_x(x, k) for x, k in ((-0.004, 1.0), (-0.020, 1.0), (-0.040, 1.0), (-0.070, 1.0), (-0.100, 1.0),
                                         (-0.125, 1.0), (-0.140, 1.0), (-0.1465, 0.97), (-0.1495, 0.88),
                                         (-0.1510, 0.68))], "wood", cap=(False, True))
    # iron ferrule over the blade's root, a step down to the wood at its back, two rivets
    loft(mb, [ring_x(0.001, 0.93, 0.0012), ring_x(-0.002, 1.0, 0.0012), ring_x(-0.016, 1.0, 0.0012),
              ring_x(-0.019, 1.0, 0.0012), ring_x(-0.019, 1.0, 0.0001)], "iron", cap=(True, False))
    _hy, hz, _cy = hrad(-0.010)
    dome = [(0.0, 0.0), (0.0024, 0.0), (0.0024, 0.0004), (0.0018, 0.0010), (0.0, 0.0013)]
    mb.lathe(dome, 10, "iron", M=Matrix.Translation((-0.010, 0.0, hz + 0.0009)) @ ROT_Y_TO_Z)
    mb.lathe(dome, 10, "iron", M=Matrix.Translation((-0.010, 0.0, -hz - 0.0009)) @ ROT_Z_TO_Y)
    ob = mb.to_object("Item_Nata", mats, sharp_deg=35.0)
    return dict(parts=[ob], rest=lambda objs: settle(objs), detail=(Vector((0.14, -0.015, 0.0)), 0.055),
                detail_view=(-15, 55), views=[(-25, 50), (155, 40)])


# ============================================================================ item: 鎌 (镰刀)
def build_kama():
    mats = {"bevel": mat_blade("src_kama_bevel", True), "flat": mat_blade("src_kama_flat", False),
            "wood": mat_axis_wood("src_kama_handle", "y", (0.0, 0.0), srgb(0.50, 0.38, 0.25), 0.45),
            "iron": mat_flat_iron("src_kama_band", 0.10, 0.55)}
    mb = MB()
    N = 12
    # handle along +Y, the blade fixed in a slot at the top under an iron band
    hx, hz = 0.0135, 0.0112

    def ring_y(y, k=1.0, grow=0.0):
        return [((hx * k + grow) * math.cos(a), y, (hz * k + grow) * math.sin(a)) for a in (2 * math.pi * i / N for i in range(N))]

    loft(mb, [ring_y(y, k) for y, k in ((0.0, 0.70), (0.002, 0.90), (0.006, 0.98), (0.05, 1.0), (0.15, 1.0),
                                         (0.25, 1.0), (0.30, 1.0), (0.330, 1.0))], "wood", cap=(True, True))
    loft(mb, [ring_y(0.300, 1.0, 0.0001), ring_y(0.300, 1.0, 0.0012), ring_y(0.322, 1.0, 0.0012),
              ring_y(0.322, 1.0, 0.0001)], "iron")
    mb.lathe([(0.0, 0.0), (0.0020, 0.0), (0.0020, 0.0004), (0.0015, 0.0009), (0.0, 0.0011)], 10, "iron",
             M=Matrix.Translation((0.0, 0.311, hz + 0.0010)) @ ROT_Y_TO_Z)
    # blade: spine along +X curving down to the point, the edge on -Y (inside the curve), single bevel on +Z
    nu, nv, vb = 16, 6, 0.35

    def vm(v):
        return v * 2 * vb if v <= 0.5 else vb + (v - 0.5) * 2 * (1 - vb)

    def th(u):
        return 0.0018 - 0.0008 * u

    def xy(u, v):
        x, y = 0.004 + 0.172 * u, 0.338 + 0.010 * math.sin(math.pi * u) - 0.026 * u ** 2.2
        return x, y - (0.031 * (1 - u) ** 0.6 + 0.0012) * (1 - v)

    def top(u, v):
        v = vm(v)
        x, y = xy(u, v)
        t = th(u)
        z = 0.0003 + (0.9 * t - 0.0003) * v / vb if v < vb else 0.9 * t + 0.1 * t * smooth01((v - vb) / (1 - vb))
        return (x, y, -t / 2 + z)

    def bot(u, v):
        v = vm(v)
        x, y = xy(u, v)
        return (x, y, -th(u) / 2)

    def bmat(i, j, side):
        if side == "top":
            return "bevel" if j < nv // 2 else "flat"
        return "bevel" if side == "rim" and j == 0 else "flat"

    slab(mb, nu, nv, top, bot, bmat)
    sharp_between(mb, "bevel", "flat")
    ob = mb.to_object("Item_Kama", mats, sharp_deg=35.0)
    return dict(parts=[ob], rest=lambda objs: settle(objs), detail=(Vector((0.08, 0.33, 0.0)), 0.06),
                detail_view=(-10, 60), views=[(-20, 55), (155, 40)])


# ============================================================================ item: 木刀, a souvenir-shop bokken
def mat_bokken():
    """Honey-varnished oak-ish wood: one hinoki board wrapped along the blade (grain along it), the grip darker and
    glossier from hands, varnish worn off the edges, a burned pseudo-glyph inscription on the +Z flat."""
    M = Mat("src_bokken")
    x, y, z = M.xyz(M.tc("Object"))
    th = M.math("ARCTAN2", M.mul(M.add(x, 0.012), -1.0), z)
    band = M.math("PINGPONG", M.math("DIVIDE", th, math.pi / 2), 1.0)
    v = M.math("SUBTRACT", 1.0, M.math("DIVIDE", M.add(M.mul(band, 54.0), 484.0), 1024.0))
    hd = os.path.join(DL, "ph", "hinoki_planks")
    diff = M.img(os.path.join(hd, "hinoki_planks_diff_1k.jpg"), M.vec(M.mul(y, 0.95), v)).outputs["Color"]
    o = M.tc("Object")
    col = M.mix(diff, srgb(0.62, 0.42, 0.22), 0.45)
    grip = M.rng(y, 0.262, 0.245)
    col = M.mix(col, srgb(0.33, 0.21, 0.11), M.mul(grip, 0.55))
    # the inscription: 18 x 72 mm over y 0.30..0.372, centred a little toward the back of the curved blade
    xc = M.add(-0.0166, M.mul(M.add(y, -0.30), -0.0323))
    bu = M.add(M.math("DIVIDE", M.add(M.math("SUBTRACT", x, xc), -0.004), 0.018), 0.5)
    bv = M.math("DIVIDE", M.add(y, -0.30), 0.072)
    br = M.img(tsrc("bokken_brand.png"), M.vec(bu, bv), ext="CLIP")
    ba = M.mul(br.outputs["Alpha"], M.facing("z", 0.7, 0.9))
    col = M.mix(col, br.outputs["Color"], ba)
    scuff = M.rng(M.add(edge_wear(M, 0.0015), M.mul(M.noise(o, 140.0, 4, 0.6), 0.4)), 0.72, 0.95)
    col = M.mix(col, srgb(0.70, 0.55, 0.36), M.mul(scuff, 0.6))
    dust = M.mul(M.facing("z", 0.5, 0.9), M.rng(M.noise(o, 12.0, 4, 0.6), 0.4, 0.75))
    col = M.mix(col, srgb(0.45, 0.41, 0.35), M.mul(dust, 0.35))
    col, _d = cavity_dirt(M, col, 0.006, 0.5, srgb(0.14, 0.10, 0.06))
    rough = M.lerp(M.lerp(0.42, 0.30, grip), 0.7, M.math("MAXIMUM", scuff, dust))
    return M.out(col, rough, 0.0, M.bump(M.add(M.mul(M.bw(diff), 0.4), M.mul(ba, -0.6)), 0.35, 0.0005))


def build_bokken():
    mats = {"wood": mat_bokken(), "tsuba": mat_black_plastic(),
            "rubber": mat_plain("src_bokken_rubber", srgb(0.05, 0.05, 0.05), srgb(0.09, 0.08, 0.08), 0.75, 500.0)}
    mb = MB()
    L, H, Tk, k0 = 1.02, 0.032, 0.024, 0.82

    def xc(y):                        # the curve (sori), bowing toward -X: the edge is on the outside
        t = y / L
        return -0.020 * 4 * t * (1 - t)

    def tangent(y):
        t = y / L
        return Vector((-0.08 * (1 - 2 * t) / L, 1.0, 0.0)).normalized()

    def tear(n, s=1.0):
        """Teardrop section, CCW in (thickness along Z, height with + toward the edge)."""
        out = []
        for k in range(n):
            a = 2 * math.pi * k / n
            py = 0.5 * math.sin(a)
            out.append((0.5 * math.cos(a) * (1 - 0.55 * (py + 0.5)) * Tk * s, py * H * s))
        return out

    def scale(y):
        if y < 0.010:
            return 0.80 + 0.20 * smooth01(y / 0.010)
        if y < 0.26:
            return 1.0
        if y <= 0.97:
            return 1.0 - (1.0 - k0) * (y - 0.26) / (0.97 - 0.26)
        return k0 * (1.0 - 0.75 * ((y - 0.97) / (L - 0.97)) ** 1.6)

    ys = [0.0, 0.003, 0.010, 0.03, 0.08, 0.14, 0.20, 0.245, 0.255, 0.263, 0.276, 0.30, 0.40, 0.50, 0.60, 0.70, 0.80,
          0.88, 0.93, 0.955, 0.970, 0.985, 0.997, 1.006, 1.013, 1.018]
    # through the point the section shrinks toward the back line: the edge sweeps up to meet it
    path = [Vector((xc(y) + (0.5 * H * (k0 - scale(y)) if y > 0.97 else 0.0), y, 0.0)) for y in ys]
    mb.sweep(path, 1.0, 16, "wood", up=(0, 0, 1), cap=(True, True), rfun=lambda i: scale(ys[i]), prof=tear(16))
    # black plastic tsuba (an annulus round the section) and the rubber stopper above it
    yt = 0.255
    inner = [(p[0] * 1.02, -p[1] * 1.02) for p in tear(32, scale(yt))][::-1]
    outer = [(0.034 * math.cos(math.atan2(y_, x_)), 0.039 * math.sin(math.atan2(y_, x_))) for x_, y_ in inner]
    F = mb.annulus(outer, inner, 0.0, 0.008, "tsuba", M=basis((0, 0, 1), tangent(yt), (xc(yt), yt, 0.0)))
    bevel_faces(mb, F, 0.0008, 1)
    yd = [0.2632, 0.2665, 0.2720, 0.2762]
    kd = [1.17, 1.17, 1.11, 1.03]
    mb.sweep([Vector((xc(y), y, 0.0)) for y in yd], 1.0, 16, "rubber", up=(0, 0, 1), cap=(True, True),
             rfun=lambda i: kd[i] * scale(yd[i]), prof=tear(16))
    ob = mb.to_object("Item_Bokken", mats, sharp_deg=50.0)
    return dict(parts=[ob], rest=lambda objs: settle(objs), detail=(Vector((xc(0.31), 0.31, 0.012)), 0.075),
                detail_view=(-20, 65), views=[(-25, 45), (155, 35)])


# ============================================================================ item: over-and-under hunting shotgun
def mat_walnut(name="src_gun_walnut"):
    """Oiled walnut for the stock and the forend: rings stretched along the grain, open pores, darker and glossier
    where hands held it, cut checkering on the grip and the forend sides (object space: Y forward, Z up)."""
    M = Mat(name)
    o = M.tc("Object")
    x, y, z = M.xyz(o)
    st = M.vmath("MULTIPLY", o, (1.0, 0.22, 1.0))
    rings = M.wave(M.vmath("ADD", st, (0.031, 0.0, 0.117)), 26.0, "RINGS", "Y", distortion=9.0, detail=4.0)
    pores = M.noise(M.vmath("MULTIPLY", o, (1400.0, 40.0, 1400.0)), 1.0, 2, 0.5)
    col = M.mix(srgb(0.27, 0.15, 0.08), srgb(0.43, 0.27, 0.15), M.rng(rings, 0.2, 0.9))
    col = M.mix(col, srgb(0.17, 0.09, 0.05), M.mul(M.rng(pores, 0.55, 0.75), 0.6))
    fig = M.rng(M.noise(M.vmath("MULTIPLY", o, (40.0, 8.0, 40.0)), 1.0, 4, 0.6), 0.4, 0.7)
    col = M.mix(col, srgb(0.20, 0.11, 0.06), M.mul(fig, 0.45))
    k = 1480.0
    chk = M.math("MINIMUM", M.math("ABSOLUTE", M.math("SINE", M.mul(M.add(y, z), k))),
                 M.math("ABSOLUTE", M.math("SINE", M.mul(M.math("SUBTRACT", y, z), k))))
    side = M.math("MAXIMUM", M.facing("x", 0.45, 0.75), M.facing("-x", 0.45, 0.75))
    grip = M.mul(M.mul(M.rng(y, -0.172, -0.168), M.rng(y, -0.113, -0.117)),
                 M.mul(M.rng(z, -0.067, -0.063), M.rng(z, 0.012, 0.008)))
    fore = M.mul(M.mul(M.rng(y, 0.128, 0.132), M.rng(y, 0.272, 0.268)),
                 M.mul(M.rng(z, -0.018, -0.015), M.rng(z, 0.005, 0.002)))
    worn = M.math("MAXIMUM", grip, fore)
    cm = M.mul(worn, side)
    col = M.mix(col, srgb(0.12, 0.07, 0.04), M.mul(cm, M.rng(chk, 0.35, 0.0)))
    col = M.mix(col, M.mix(col, srgb(0.12, 0.07, 0.04), 0.5), M.mul(worn, 0.35))
    dust = M.mul(M.facing("x", 0.5, 0.9), M.rng(M.noise(o, 10.0, 4, 0.6), 0.4, 0.75))   # +X faces up at rest
    col = M.mix(col, srgb(0.40, 0.36, 0.30), M.mul(dust, 0.25))
    ding = M.rng(M.add(edge_wear(M, 0.0015), M.mul(M.noise(o, 70.0, 5, 0.6), 0.45)), 0.75, 0.95)
    col = M.mix(col, srgb(0.50, 0.36, 0.22), M.mul(ding, 0.55))
    col, _d = cavity_dirt(M, col, 0.006, 0.6, srgb(0.07, 0.04, 0.025))
    rough = M.lerp(M.lerp(0.44, 0.34, worn), 0.65, M.math("MAXIMUM", dust, ding))
    rough = M.lerp(rough, 0.6, M.mul(cm, 0.6))
    return M.out(col, rough, 0.0, M.bump(M.add(M.mul(chk, cm), M.mul(pores, 0.15)), 0.5, 0.0004))


def mat_pad():
    """Old black rubber recoil pad: grooves round it every 3 mm, perished grey in places."""
    M = Mat("src_gun_pad")
    o = M.tc("Object")
    _x, y, _z = M.xyz(o)
    ribs = M.math("ABSOLUTE", M.math("SINE", M.mul(y, math.pi / 0.003)))
    base = M.mix(srgb(0.035, 0.033, 0.032), srgb(0.07, 0.065, 0.06), M.noise(o, 300.0, 3, 0.5))
    base = M.mix(base, srgb(0.20, 0.19, 0.17), M.mul(M.rng(M.noise(o, 20.0, 4, 0.6), 0.55, 0.8), 0.4))
    base, _d = cavity_dirt(M, base, 0.003, 0.6)
    return M.out(base, 0.8, 0.0, M.bump(ribs, 0.6, 0.0006))


def mat_receiver():
    """The action: a silver 'coin' finish gone grey and tarnished, scroll engraving on both sides (gun_engrave.png in
    the decal UV) cut in and filled with old oil and dirt, bright on the edges, a few rust freckles."""
    M = Mat("src_gun_receiver")
    o = M.tc("Object")
    v = M.scaled(1.0 / 0.12)
    col = M.img(acg("Metal038", "Color"), v, box=0.3).outputs["Color"]
    rg = M.bw(M.img(acg("Metal038", "Roughness"), v, nc=True, box=0.3).outputs["Color"])
    base = M.mix(col, srgb(0.47, 0.47, 0.45), 0.6)
    tarn = M.rng(M.noise(o, 22.0, 4, 0.6), 0.40, 0.75)
    base = M.mix(base, srgb(0.22, 0.21, 0.19), M.mul(tarn, 0.55))
    eng = M.img(tsrc("gun_engrave.png"), M.uv("decal"), ext="CLIP").outputs["Alpha"]
    base = M.mix(base, srgb(0.06, 0.055, 0.05), M.mul(eng, 0.85))
    ew = M.rng(M.add(edge_wear(M, 0.0010), M.mul(M.noise(o, 260.0, 5, 0.6), 0.4)), 0.70, 0.95)
    base = M.mix(base, srgb(0.66, 0.66, 0.64), M.mul(ew, 0.7))
    rs = M.mul(M.rng(M.add(M.noise(o, 90.0, 5, 0.65), M.mul(M.math("SUBTRACT", 1.0, M.ao(0.006, 8)), 0.4)), 0.68, 0.80),
               0.3)
    rc = M.img(ext("rust_coarse_01", "diff"), M.scaled(1.0 / 0.12), box=0.3).outputs["Color"]
    base = M.mix(base, rc, rs)
    base, dirt = cavity_dirt(M, base, 0.004, 0.7, srgb(0.06, 0.05, 0.04))
    rough = M.lerp(M.lerp(M.rng(rg, 0.0, 1.0, 0.34, 0.52), 0.70, eng), 0.85, rs)
    rough = M.lerp(rough, 0.28, M.mul(ew, M.math("SUBTRACT", 1.0, eng)))
    metal = M.lerp(0.9, 0.25, M.math("MAXIMUM", M.math("MAXIMUM", rs, M.mul(eng, 0.7)), M.mul(dirt, 0.6)))
    return M.out(base, rough, metal, M.bump(M.add(M.mul(eng, -1.0), M.mul(rs, 0.4)), 0.6, 0.0004))


def build_shotgun():
    mats = {"blued": mat_blued("src_gun_barrel"),
            "silver": mat_receiver(),
            "black": mat_blued("src_gun_parts", tile=0.08, wear=0.5, rust=0.3),
            "walnut": mat_walnut(), "brass": mat_brass(), "pad": mat_pad(),
            "spacer": mat_plain("src_gun_spacer", srgb(0.80, 0.78, 0.72), srgb(0.70, 0.68, 0.62), 0.5, 600.0),
            "hull": mat_plain("src_shell_hull", srgb(0.48, 0.07, 0.05), srgb(0.36, 0.05, 0.04), 0.40, 900.0)}
    # Y forward (breech face at y = 0, muzzles at 0.66), Z up; lower bore on z = 0, upper on z = 0.024
    bb = MB()

    def block(z0, z1, rb, rt, n=4):
        """Monoblock section between z0 and z1, x +-17.5 mm, bottom / top corners rounded rb / rt, CCW in (x, z)."""
        pts = []
        for cx, cz, a0, r in ((0.0175, z0, 270.0, rb), (0.0175, z1, 0.0, rt), (-0.0175, z1, 90.0, rt),
                              (-0.0175, z0, 180.0, rb)):
            if r <= 0.0:
                pts.append((cx, cz))
                continue
            ox, oz = cx - math.copysign(r, cx), cz + (r if cz == z0 else -r)
            pts += [(ox + r * math.cos(math.radians(a0 + 90.0 * k / n)), oz + r * math.sin(math.radians(a0 + 90.0 * k / n)))
                    for k in range(n + 1)]
        return pts

    for (z0, z1, rb, rt, zc) in ((-0.0135, 0.012, 0.006, 0.0, 0.0), (0.012, 0.0375, 0.0, 0.004, 0.024)):
        o_, i_ = poly_ring(block(z0, z1, rb, rt), 40, (0.0, zc), 0.0112)
        bb.annulus(o_, i_, -0.075, 0.0, "blued", M=ROT_Y_TO_Z)
        Tz = Matrix.Translation((0.0, 0.0, zc))
        bb.lathe([(0.0, 0.10), (0.0104, 0.10), (0.0104, 0.0015), (0.0112, 0.0015)], 20, "blued", M=Tz)   # chamber
        bb.lathe([(0.0112, 0.075), (0.0110, 0.10), (0.0106, 0.25), (0.01025, 0.62), (0.01025, 0.66), (0.0093, 0.66),
                  (0.0093, 0.60), (0.0, 0.60)], 20, "blued", M=Tz)                                          # barrel
    bb.prism([(-0.0068, 0.004), (0.0068, 0.004), (0.0068, 0.020), (-0.0068, 0.020)], -0.655, -0.075, "blued",
             M=ROT_Y_TO_Z)                                                                                    # side ribs
    bb.prism([(-0.0042, 0.0375), (0.0042, 0.0375), (0.0042, 0.0405), (-0.0042, 0.0405)], -0.075, -0.002, "blued",
             M=ROT_Y_TO_Z)
    bb.prism([(-0.0042, 0.0385), (0.0042, 0.0385), (0.0042, 0.0405), (-0.0042, 0.0405)], -0.652, -0.075, "blued",
             M=ROT_Y_TO_Z)                                                                                    # vent rib
    y = 0.09
    while y < 0.645:
        bb.prism([(-0.0022, 0.0330), (0.0022, 0.0330), (0.0022, 0.0386), (-0.0022, 0.0386)], -(y + 0.003), -y, "blued",
                 M=ROT_Y_TO_Z)
        y += 0.032
    bb.lathe([(0.0, 0.0), (0.0010, 0.0002), (0.0015, 0.0010), (0.0014, 0.0020), (0.0008, 0.0027), (0.0, 0.0029)], 8,
             "brass", M=Matrix.Translation((0.0, 0.646, 0.0403)) @ ROT_Y_TO_Z)                                # bead
    fr = []                                     # starts in front of the action's knuckle (hinge pin at y 0.047)
    for yy, kk in ((0.056, 0.95), (0.062, 0.99), (0.074, 1.0), (0.12, 1.0), (0.20, 0.99), (0.255, 0.96), (0.280, 0.90),
                   (0.293, 0.80), (0.300, 0.62)):
        fr.append([(0.0195 * kk * se(math.cos(a), 2.6), yy, -0.007 + 0.0130 * kk * se(math.sin(a), 2.6))
                   for a in (2 * math.pi * i / 24 for i in range(24))])
    loft(bb, fr, "walnut", cap=(True, True))                                                                  # forend
    barrels = bb.to_object("Barrels", mats, sharp_deg=40.0)

    mb = MB()
    C = Matrix(((0.0, 0.0, 1.0), (1.0, 0.0, 0.0), (0.0, 1.0, 0.0))).to_4x4()      # local X -> Y, Y -> Z, Z -> X
    # receiver (side outline in y, z): the body behind the breech and the bar running forward under the monoblock
    # to a rounded knuckle round the hinge pin, so the barrels swing about a point well forward of the breech and the
    # chambers rise clear of the standing breech when the gun is broken open. item_tex.GUN_BODY follows this outline.
    pin, rk = (0.047, -0.0188), 0.0052
    rec = ccw([(0.0, 0.0375), (-0.078, 0.0375), (-0.088, 0.036), (-0.095, 0.033), (-0.099, 0.028), (-0.101, 0.022),
               (-0.101, -0.016), (-0.099, -0.021), (-0.095, -0.024)]
              + [(pin[0] + rk * math.cos(math.radians(a)), pin[1] + rk * math.sin(math.radians(a))) for a in range(-90, 91, 30)]
              + [(0.0, pin[1] + rk)])
    F = mb.prism(rec, -0.0175, 0.0175, "silver", M=C)                                                         # receiver
    bevel_faces(mb, F, 0.0015, 2)
    rf = [f for f in mb.bm.faces if f.material_index == mb.mi("silver")]
    for fac in ((1, 0, 0), (-1, 0, 0)):          # the engraving: the same side view on both sides
        mb.decal(rf, (0.0, -0.104, -0.027), (0, 1, 0), (0, 0, 1), 1024 / 6400.0, 435 / 6400.0, facing=fac)
    mb.lathe([(0.0, -0.0181), (0.0030, -0.0181), (0.0030, 0.0181), (0.0, 0.0181)], 12, "black",
             M=Matrix.Translation((0.0, pin[0], pin[1])) @ Matrix.Rotation(math.radians(-90.0), 4, 'Z'))       # hinge pin
    ztop = [(-0.096, 0.031), (-0.110, 0.026), (-0.130, 0.016), (-0.160, 0.006), (-0.200, 0.002), (-0.432, -0.019)]
    zbot = [(-0.096, -0.022), (-0.110, -0.026), (-0.125, -0.036), (-0.145, -0.056), (-0.165, -0.074), (-0.185, -0.082),
            (-0.205, -0.080), (-0.230, -0.082), (-0.300, -0.100), (-0.432, -0.150)]
    hwid = [(-0.096, 0.0168), (-0.130, 0.0160), (-0.170, 0.0175), (-0.220, 0.0195), (-0.432, 0.0210)]
    tg = [(-0.026, -0.0235), (-0.030, -0.036), (-0.040, -0.047), (-0.058, -0.051), (-0.078, -0.049), (-0.092, -0.041),
          (-0.100, -0.031), (-0.112, -0.027), (-0.135, spline1(zbot, -0.135) + 0.003)]
    mb.sweep(catmull([(0.0, a, b) for a, b in tg], 3), 1.0, 8, "black", up=(1, 0, 0),
             prof=rounded_rect(0.0096, 0.004, 0.0015, 2), cap=(True, True))                                   # guard
    mb.sweep(catmull([(0.0, -0.050, -0.0230), (0.0, -0.051, -0.031), (0.0, -0.054, -0.038), (0.0, -0.059, -0.043)], 3),
             1.0, 8, "black", up=(1, 0, 0), prof=rounded_rect(0.0055, 0.0030, 0.0012, 2), cap=(True, True))  # trigger
    ca, sa = math.cos(math.radians(-15.0)), math.sin(math.radians(-15.0))
    lever = [(x * ca - y_ * sa + 0.004, x * sa + y_ * ca - 0.062) for x, y_ in rounded_rect(0.010, 0.034, 0.004, 3)]
    F = mb.prism(lever, 0.0372, 0.0405, "black")                                                              # top lever
    bevel_faces(mb, F, 0.0006, 1)
    NS = 28

    def sring(yy, k=1.0):
        zt, zb, hw = spline1(ztop, yy), spline1(zbot, yy), spline1(hwid, yy)
        ne = 2.2 + 0.8 * min(1.0, max(0.0, (-0.096 - yy) / 0.336))
        zc, hz = (zt + zb) / 2, (zt - zb) / 2
        return [(hw * k * se(math.sin(a), ne), yy, zc + hz * k * se(math.cos(a), ne))
                for a in (2 * math.pi * i / NS for i in range(NS))]

    ys = [-0.096, -0.102, -0.110, -0.118, -0.126, -0.135, -0.145, -0.155, -0.165, -0.175, -0.185, -0.195, -0.205,
          -0.218, -0.235, -0.26, -0.29, -0.32, -0.35, -0.38, -0.405, -0.425, -0.432]
    rings = [sring(yy) for yy in ys] + [sring(-0.434), sring(-0.443, 1.008), sring(-0.4515, 0.995), sring(-0.4525, 0.92)]
    loft(mb, rings, ["walnut"] * (len(ys) - 1) + ["spacer", "pad", "pad", "pad", "pad"], cap=(False, True))  # stock
    body = mb.to_object("Body", mats, sharp_deg=40.0)
    shells = []
    for name, zc in (("Shell_Lower", 0.0), ("Shell_Upper", 0.024)):
        sb = MB()
        prof = [(0.0, -0.0001), (0.0026, -0.0001), (0.0028, 0.0001), (0.0030, 0.0), (0.0108, 0.0), (0.0111, 0.0003),
                (0.0111, 0.0012), (0.0104, 0.0015), (0.0102, 0.0018), (0.0102, 0.0160), (0.0100, 0.0163),
                (0.0100, 0.0680), (0.0094, 0.0695), (0.0070, 0.0702), (0.0, 0.0700)]
        sb.lathe(prof, 16, ["brass"] * 10 + ["hull"] * 4, M=Matrix.Translation((0.0, 0.0002, zc)))
        shells.append(sb.to_object(name, mats, sharp_deg=40.0))
    pivot = Vector((0.0, pin[0], pin[1]))
    OPEN = 40.0                                  # degrees the barrels drop when broken open (Unity: about local X, -)

    def broken(P, sc, rot):
        b = P["Barrels"]
        R3 = rot.to_3x3() if rot is not None else Matrix.Identity(3)
        pv = b.location.copy()
        ax = (R3 @ Vector((1.0, 0.0, 0.0))).normalized()
        Mrot = Matrix.Translation(pv) @ Matrix.Rotation(math.radians(-OPEN), 4, ax) @ Matrix.Translation(-pv)
        b.matrix_world = Mrot @ b.matrix_world
        bore = (R3 @ Vector((0.0, 1.0, 0.0))).normalized()
        up = (R3 @ Vector((0.0, 0.0, 1.0))).normalized()
        for nm in ("Shell_Lower", "Shell_Upper"):     # two shells half pushed in
            P[nm].matrix_world = Mrot @ Matrix.Translation(-bore * 0.025) @ P[nm].matrix_world
        pts = [P[nm].matrix_world @ v.co for nm in ("Shell_Lower", "Shell_Upper") for v in P[nm].data.vertices]
        tgt = sum(pts, Vector()) / len(pts)
        a = math.radians(OPEN)
        face = -bore * math.cos(a) + up * math.sin(a)  # where the opened breech face looks
        d = (face + Vector((0.0, 0.0, 0.8))).normalized()
        return (math.degrees(math.atan2(d.x, -d.y)), math.degrees(math.asin(max(-1.0, min(1.0, d.z)))), tgt, 0.085)

    return dict(parts=[body, barrels] + shells,
                rest=lambda objs: settle(objs, Matrix.Rotation(math.radians(-90.0), 4, 'Y')),
                pivots={"Barrels": tuple(pivot)}, uv_weight={"src_gun_receiver": 2.0},
                bake_apart={"Barrels": (0.0, 0.35, 0.0), "Shell_Lower": (0.3, 0.0, 0.0), "Shell_Upper": (0.3, 0.1, 0.0)},
                detail=(Vector((0.0, -0.04, 0.005)), 0.10), detail_view=(-25, 55), views=[(-20, 60), (160, 40)],
                states=[("掰开装弹：枪管下折，露出两个弹膛", broken, (0, 45))])


# ============================================================================ item: shotgun shell box (散弾)
def build_shell_box():
    mats = {"card": mat_card("src_shellbox", "shell_box.png", srgb(0.50, 0.12, 0.10))}
    mb = MB()
    W = D = 0.114
    Hb = 0.072
    F = mb.prism(rounded_rect(W, D, 0.002, 2), 0.0, Hb, "card")
    bevel_faces(mb, F, 0.0015, 1)
    tv = 658.0 / 1682.0               # the side panel's share of the card image (bottom rows), the top's above it
    faces = list(mb.bm.faces)
    for org, ua, w, fac in (((-W / 2, -D / 2, 0.0), (1, 0, 0), W, (0, -1, 0)), ((W / 2, -D / 2, 0.0), (0, 1, 0), D, (1, 0, 0)),
                            ((W / 2, D / 2, 0.0), (-1, 0, 0), W, (0, 1, 0)), ((-W / 2, D / 2, 0.0), (0, -1, 0), D, (-1, 0, 0))):
        mb.decal(faces, org, ua, (0, 0, 1), w, Hb / tv, facing=fac)
    mb.decal(faces, (-W / 2, -D / 2 - tv * D / (1 - tv), Hb), (1, 0, 0), (0, 1, 0), W, D / (1 - tv), facing=(0, 0, 1))
    ob = mb.to_object("Item_ShellBox", mats, sharp_deg=40.0)
    return dict(parts=[ob], detail=(Vector((0.0, -0.03, 0.06)), 0.06), detail_view=(-20, 35), views=[(-30, 35), (145, 40)])


ITEMS.update({
    "Item_Tonic": (build_tonic, 1024, 0.01),
    "Item_Omamori": (build_omamori, 1024, 0.008),
    "Item_DipNeedle": (build_dip_needle, 1024, 0.01),
    "Item_BloodMirror": (build_blood_mirror, 1024, 0.012),
    "Item_Thermometer": (build_thermometer, 1024, 0.01),
    "Item_MetalDetector": (build_metal_detector, 2048, 0.05),
    "Item_Nata": (build_nata, 1024, 0.02),
    "Item_Kama": (build_kama, 1024, 0.02),
    "Item_Bokken": (build_bokken, 2048, 0.03),
    "Item_Shotgun": (build_shotgun, 2048, 0.03),
    "Item_ShellBox": (build_shell_box, 1024, 0.02),
})
