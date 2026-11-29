"""Second batch of item models (2026-11-28, Docs/HakoOnna_Originality_Rework.md 4.3): the talisman, the three
well parts (bucket, rope, pulley), matches, an armful of firewood and the walkie-talkie.

Not run on its own: item_build.py exec()s this file after its ITEMS table, so everything here shares that
module's globals (MB, Mat, the shared materials, the bake / export / review pipeline).

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <root> Ofuda Bucket Rope ...
"""

PH_MODELS = os.path.join(ART, "Import~", "PolyHaven")
ROT_Z_TO_Y = Matrix.Rotation(math.radians(-90.0), 4, 'X')     # local +Z -> +Y, local +Y -> -Z
ROT_Y_TO_Z = Matrix.Rotation(math.radians(90.0), 4, 'X')      # local +Y -> +Z (a lathe standing upright)


# ============================================================================ shared: rope
def rope_uv(mb, F, path, n, closed=False, cap0=False):
    """Writes (metres along the path, 0..1 around) into the decal UV of a sweep()'s faces, for mat_rope()."""
    P = [Vector(p) for p in path]
    L = [0.0]
    for a, b in zip(P, P[1:]):
        L.append(L[-1] + (b - a).length)
    if closed:
        L.append(L[-1] + (P[0] - P[-1]).length)
    off = n if cap0 else 0              # the first cap is a fan of n triangles
    for i in range(len(P) if closed else len(P) - 1):
        for k in range(n):
            f = F[off + i * n + k]
            uvs = ((L[i], k / n), (L[i + 1], k / n), (L[i + 1], (k + 1) / n), (L[i], (k + 1) / n))
            for lp, uv in zip(f.loops, uvs):
                lp[mb.duv].uv = uv


def mat_rope(name, lay, light, dark, strands=3, bump=0.0012):
    """Twisted rope from the sweep's own UV (rope_uv): `strands` ridges winding round once every lay * strands."""
    M = Mat(name)
    u, v, _w = M.xyz(M.uv("decal"))
    ph = M.add(M.mul(v, float(strands)), M.math("DIVIDE", u, lay))
    st = M.math("ABSOLUTE", M.math("SINE", M.mul(ph, math.pi)))
    ph2 = M.add(M.mul(v, strands * 5.0), M.math("DIVIDE", u, -lay * 0.35))
    yarn = M.math("ABSOLUTE", M.math("SINE", M.mul(ph2, math.pi)))
    o = M.tc("Object")
    fib = M.noise(o, 700.0, 3, 0.6)
    tone = M.rng(M.noise(o, 14.0, 4, 0.6), 0.3, 0.75)
    base = M.mix(dark, light, M.rng(M.add(M.mul(st, 0.75), M.mul(yarn, 0.25)), 0.15, 0.85))
    base = M.mix(base, M.mix(base, dark, 0.6), M.mul(tone, 0.6))
    base = M.mix(base, srgb(0.20, 0.17, 0.13), M.mul(M.rng(M.noise(o, 40.0, 4, 0.6), 0.55, 0.8), 0.45))    # grime
    base, _d = cavity_dirt(M, base, 0.006, 0.6, srgb(0.12, 0.10, 0.07))
    h = M.add(M.add(M.mul(st, 0.7), M.mul(yarn, 0.18)), M.mul(fib, 0.12))
    return M.out(base, M.add(0.82, M.mul(fib, 0.1)), 0.0, M.bump(h, 0.7, bump))


def offset_hull(points, r, n=40):
    """Outline of the convex hull of 2D points grown by r (what a cord pulled tight round them follows), CCW."""
    out = []
    for k in range(n):
        a = 2 * math.pi * k / n
        dx, dy = math.cos(a), math.sin(a)
        px, py = max(points, key=lambda p: p[0] * dx + p[1] * dy)
        q = (px + dx * r, py + dy * r)
        if not out or math.dist(q, out[-1]) > 0.002:
            out.append(q)
    if len(out) > 2 and math.dist(out[0], out[-1]) < 0.002:
        out.pop()
    return out


# ============================================================================ item: talisman (符纸 / 御札)
def build_ofuda():
    mats = {"ofuda": mat_paper("src_ofuda", "paper_white", srgb(0.90, 0.86, 0.76), decal="ofuda_ink.png",
                               yellow=0.45)}
    mb = MB()
    W, H = 0.065, 0.19

    def surf(u, v):         # folded in half once, the top end lifting, one lower corner curled
        x, y = (u - 0.5) * W, (v - 0.5) * H
        z = 0.0004 + 0.0010 * ((u - 0.5) * 2) ** 2
        z += 0.0075 * smooth01((v - 0.70) / 0.30) ** 2
        z += 0.0020 * max(0.0, 1.0 - abs(v - 0.5) / 0.07)
        z += 0.0045 * max(0.0, (0.22 - v) / 0.22) ** 2 * max(0.0, (0.65 - u) / 0.65)
        return (x, y, z)

    mb.sheet(6, 30, surf, 0.0003, "ofuda", back_uv=False)
    ob = mb.to_object("Item_Ofuda", mats, sharp_deg=60.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.045, 0.003)), 0.045))


# ============================================================================ item: well bucket (Poly Haven wooden_bucket_01)
def import_ph(name, height):
    """A Poly Haven model already in Import~/PolyHaven, joined into one mesh with its own UV ('orig'),
    scaled to `height`. Returns (object, folder)."""
    d = os.path.join(PH_MODELS, name)
    bpy.ops.import_scene.fbx(filepath=os.path.join(d, name + ".fbx"))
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
    me = ob.data
    zs = [v.co.z for v in me.vertices]
    me.transform(Matrix.Scale(height / (max(zs) - min(zs)), 4))
    for uvl in list(me.uv_layers)[1:]:
        me.uv_layers.remove(uvl)
    me.uv_layers[0].name = "orig"
    return ob, d


def build_bucket():
    name = "wooden_bucket_01"           # the same model the well dressing already uses, at the same height
    ob, d = import_ph(name, 0.26)
    ob.name = "Item_Bucket"
    me = ob.data
    M = Mat("src_bucket")
    uv = M.uv("orig")
    diff = M.img(os.path.join(d, f"{name}_diff_1k.jpg"), uv).outputs["Color"]
    mk = M.img(os.path.join(d, f"{name}_mask.png"), uv, nc=True, packed=True)
    nor = M.img(os.path.join(d, f"{name}_nor_gl_1k.jpg"), uv, nc=True).outputs["Color"]
    metal, _g, _b = M.sep(mk.outputs["Color"])
    nm = M.N.new("ShaderNodeNormalMap")
    nm.uv_map = "orig"
    M.set(nm.inputs["Color"], nor)
    o = M.tc("Object")
    _x, _y, z = M.xyz(o)
    # left in the house for decades: dry, grey dust on what faces up, a dark tide mark round the foot
    base = M.mix(diff, srgb(0.36, 0.31, 0.25), 0.18)
    foot = M.mul(M.rng(z, 0.07, 0.0), M.rng(M.noise(o, 30.0, 4, 0.6), 0.25, 0.7))
    base = M.mix(base, srgb(0.10, 0.08, 0.06), M.mul(foot, 0.6))
    dust = M.mul(M.facing("z", 0.5, 0.9), M.rng(M.noise(o, 18.0, 4, 0.6), 0.3, 0.7))
    base = M.mix(base, srgb(0.45, 0.41, 0.35), M.mul(dust, 0.5))
    base, _dd = cavity_dirt(M, base, 0.01, 0.45, srgb(0.09, 0.07, 0.05))
    rough = M.lerp(M.math("SUBTRACT", 1.0, mk.outputs["Alpha"]), 0.92, M.mul(dust, 0.7))
    me.materials.clear()
    me.materials.append(M.out(base, rough, M.mul(metal, M.math("SUBTRACT", 1.0, dust)), nm.outputs["Normal"]))
    me.polygons.foreach_set("material_index", [0] * len(me.polygons))
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    if tris > 3200:                     # small-item budget is 3k; the source model has 5.1k
        mod = ob.modifiers.new("dec", 'DECIMATE')
        mod.ratio = 3000.0 / tris
        mod.delimit = {'UV'}
        apply_mods(ob)
        me = ob.data
    pts = [v.co for v in me.vertices]
    print("  bucket dims", tuple(round(max(p[i] for p in pts) - min(p[i] for p in pts), 4) for i in range(3)),
          "tris", sum(len(p.vertices) - 2 for p in me.polygons))
    top = max(p.z for p in pts)
    return dict(parts=[ob], detail=(Vector((0.0, 0.0, top * 0.8)), 0.12), detail_view=(-25, 30))


# ============================================================================ item: well rope (a tied coil)
def build_rope():
    mats = {"rope": mat_rope("src_rope", 0.040, srgb(0.56, 0.49, 0.37), srgb(0.29, 0.24, 0.17)),
            "twine": mat_rope("src_rope_twine", 0.010, srgb(0.52, 0.45, 0.33), srgb(0.27, 0.22, 0.15), strands=2,
                              bump=0.0005)}
    mb = MB()
    rng = random.Random(3)
    d, r, R0 = 0.0145, 0.0070, 0.125
    # six turns piled 3 + 2 + 1 (radial slot, layer); the rope steps from one slot to the next late in each turn
    slots = [(1.0, 0), (0.0, 0), (-1.0, 0), (-0.5, 1), (0.5, 1), (0.0, 2)]

    def slot(j):
        a, lvl = slots[min(j, len(slots) - 1)]
        return a * d, r + lvl * 0.87 * d

    ph = [rng.uniform(0.0, 6.28) for _ in range(3)]
    N = 26
    coil = []
    for j in range(len(slots)):
        (r0, z0), (r1, z1) = slot(j), slot(j + 1)
        for k in range(N):
            t = k / N
            s = smooth01((t - 0.7) / 0.3)
            g = j + t
            rr = R0 + r0 + (r1 - r0) * s + 0.0022 * math.sin(g * 2.3 + ph[0]) + 0.0012 * math.sin(g * 7.1 + ph[1])
            zz = z0 + (z1 - z0) * s + (0.0010 * (1 + math.sin(g * 3.7 + ph[2])) if j >= 3 else 0.0)
            coil.append(Vector((rr * math.cos(2 * math.pi * t), rr * math.sin(2 * math.pi * t), zz)))
    p0 = coil[0]
    tail = [Vector((p0.x + 0.022 * (k / 8) ** 2, -0.13 * (k / 8), r)) for k in range(8, 0, -1)]
    ztop = slot(len(slots))[1]
    tuck = []                           # the free end goes over the pile and down into the hole
    for k in range(1, 11):
        t = k / 10
        rr = R0 - 2.4 * d * smooth01(t)
        s = smooth01((t - 0.45) / 0.55)
        a = 2 * math.pi * 0.16 * t
        tuck.append(Vector((rr * math.cos(a), rr * math.sin(a), ztop * (1 - s) + r * s)))
    path = tail + coil + tuck
    F = mb.sweep(path, r, 7, "rope", cap=(True, True))
    rope_uv(mb, F, path, 7, cap0=True)
    # two twine ties, each two turns round the whole pile
    for a_t in (math.radians(78.0), math.radians(212.0)):
        er = Vector((math.cos(a_t), math.sin(a_t), 0.0))
        et = Vector((-math.sin(a_t), math.cos(a_t), 0.0))
        cs = []
        for j in range(len(slots)):     # where each turn crosses this radial plane
            seg = coil[j * N:(j + 1) * N]
            p = min(seg, key=lambda q: abs((math.atan2(q.y, q.x) - a_t + math.pi) % (2 * math.pi) - math.pi))
            cs.append((p.x * er.x + p.y * er.y, p.z))
        hull = offset_hull(cs, r + 0.0026, 36)
        for off in (-0.0030, 0.0030):
            loop = [er * x + et * off + Vector((0.0, 0.0, max(0.0012, z))) for x, z in hull]
            F = mb.sweep(loop, 0.0026, 5, "twine", closed=True, up=tuple(et))
            rope_uv(mb, F, loop, 5, closed=True)
    ob = mb.to_object("Item_Rope", mats, sharp_deg=80.0)
    return dict(parts=[ob], detail=(Vector((0.125 * math.cos(math.radians(78.0)), 0.125 * math.sin(math.radians(78.0)),
                                            0.02)), 0.07))


# ============================================================================ item: well pulley (滑車)
def mat_old_wood(name, tex="wood_table_worn", tile=0.25, tint=srgb(0.27, 0.19, 0.12), dark=0.45, wear_r=0.002):
    M = Mat(name)
    v = M.scaled(1.0 / tile)
    col = M.img(ext(tex, "diff"), v, box=0.25).outputs["Color"]
    mk = M.img(ext(tex, "mask"), v, nc=True, box=0.25, packed=True)
    o = M.tc("Object")
    base = M.mix(col, tint, dark)
    rub = M.rng(M.add(edge_wear(M, wear_r), M.mul(M.noise(o, 90.0, 5, 0.6), 0.45)), 0.72, 0.95)
    base = M.mix(base, srgb(0.52, 0.42, 0.29), M.mul(rub, 0.7))                 # paler where hands and rope rubbed
    base = M.mix(base, srgb(0.38, 0.36, 0.32), M.mul(M.rng(M.noise(o, 11.0, 4, 0.6), 0.5, 0.8), 0.35))    # grey with age
    base, dirt = cavity_dirt(M, base, 0.008, 0.75, srgb(0.08, 0.06, 0.045))
    rough = M.lerp(M.rng(mk.outputs["Alpha"], 0.0, 1.0, 0.93, 0.62), 0.55, rub)
    return M.out(base, rough, 0.0, M.bump(M.bw(col), 0.5, 0.0008))


def mat_flat_iron(name, tile=0.12, black=0.5):
    """mat_old_iron for flat bars and plates: the bright edges come from edge_wear(), not Pointiness."""
    M = Mat(name)
    v = M.scaled(1.0 / tile)
    col = M.img(ext("rusty_metal_04", "diff"), v, box=0.3).outputs["Color"]
    mk = M.img(ext("rusty_metal_04", "mask"), v, nc=True, box=0.3, packed=True)
    r, _g, _b = M.sep(mk.outputs["Color"])
    o = M.tc("Object")
    base = M.mix(col, srgb(0.09, 0.085, 0.08), black)
    wear = M.rng(M.add(edge_wear(M, 0.0012), M.mul(M.noise(o, 220.0, 5, 0.6), 0.45)), 0.75, 0.95)
    base = M.mix(base, srgb(0.38, 0.37, 0.35), M.mul(wear, 0.75))
    base, dirt = cavity_dirt(M, base, 0.004, 0.7, srgb(0.17, 0.10, 0.06))
    rough = M.lerp(M.rng(mk.outputs["Alpha"], 0.0, 1.0, 0.95, 0.66), 0.45, wear)
    metal = M.mul(M.lerp(M.mul(r, 0.75), 0.9, wear), M.math("SUBTRACT", 1.0, M.mul(dirt, 0.8)))
    return M.out(base, rough, metal, M.bump(M.bw(col), 0.45, 0.0006))


def build_pulley():
    mats = {"wood": mat_old_wood("src_pulley_wood", "weathered_planks", 0.30, srgb(0.34, 0.27, 0.19), 0.30),
            "iron": mat_flat_iron("src_pulley_iron")}
    mb = MB()
    # grooved wooden sheave, 17 cm, lying flat (axle along Z)
    half = [(0.0, 0.0220), (0.0215, 0.0220), (0.0245, 0.0205), (0.0275, 0.0150), (0.0320, 0.0135),
            (0.0640, 0.0135), (0.0690, 0.0150), (0.0720, 0.0200), (0.0810, 0.0205), (0.0850, 0.0185),
            (0.0850, 0.0140), (0.0745, 0.0045), (0.0725, 0.0)]
    prof = [(r_, -y_) for r_, y_ in half] + [(r_, y_) for r_, y_ in reversed(half[:-1])]
    mb.lathe(prof, 24, "wood", M=ROT_Y_TO_Z)
    # axle pin with a riveted head on each side
    ax = [(0.0, -0.0345), (0.0085, -0.0345), (0.0115, -0.0328), (0.0120, -0.0304), (0.0075, -0.0302),
          (0.0075, 0.0302), (0.0120, 0.0304), (0.0115, 0.0328), (0.0085, 0.0345), (0.0, 0.0345)]
    mb.lathe(ax, 10, "iron", M=ROT_Y_TO_Z)
    # strap frame: one flat bar bent round the sheave, over the top
    zt = 0.0280
    bar = [(0.0, -0.022, zt), (0.0, 0.030, zt), (0.0, 0.098, zt)]
    bar += [(0.0, 0.098 + zt * math.cos(a), zt * math.sin(a))
            for a in [math.radians(90.0 - 180.0 * k / 8) for k in range(1, 8)]]
    bar += [(0.0, 0.098, -zt), (0.0, 0.030, -zt), (0.0, -0.022, -zt)]
    sp = [(0.002, -0.013), (0.002, 0.013), (-0.002, 0.013), (-0.002, -0.013)]
    F = mb.sweep(bar, 1.0, 4, "iron", prof=sp, cap=(True, True))
    mb.bevel(F, 0.0008, 1)
    # forged hook on top, lying in the same plane
    hk = [(0.0, 0.120, 0.0), (0.0, 0.138, 0.0), (0.003, 0.150, 0.0), (0.017, 0.163, 0.0), (0.026, 0.180, 0.0),
          (0.020, 0.199, 0.0), (0.003, 0.208, 0.0), (-0.015, 0.201, 0.0), (-0.024, 0.186, 0.0), (-0.022, 0.176, 0.0)]
    hp = catmull(hk, 4)
    n = len(hp)
    mb.sweep(hp, 0.0055, 8, "iron", cap=(False, True), rfun=lambda i: 1.0 if i < n - 7 else 1.0 - 0.55 * (i - (n - 7)) / 6)
    # collar where the hook's shank goes through the strap
    mb.lathe([(0.0090, 0.1245), (0.0090, 0.1300), (0.0070, 0.1320), (0.0055, 0.1320)], 10, "iron")
    ob = mb.to_object("Item_Pulley", mats, sharp_deg=50.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.15, 0.0)), 0.075), detail_view=(-25, 50))


# ============================================================================ item: matchbox
def mat_striker():
    M = Mat("src_striker")
    o = M.tc("Object")
    grit = M.noise(o, 2600.0, 2, 0.6)
    base = M.mix(srgb(0.17, 0.09, 0.07), srgb(0.27, 0.16, 0.12), grit)
    streak = M.rng(M.noise(M.vmath("MULTIPLY", o, (900.0, 70.0, 400.0)), 1.0, 3, 0.6), 0.60, 0.72)    # struck marks
    base = M.mix(base, srgb(0.48, 0.40, 0.34), M.mul(streak, 0.6))
    return M.out(base, 0.95, 0.0, M.bump(grit, 0.6, 0.0002))


def mat_plain(name, col_a, col_b, rough, scale=400.0, bump=0.0002, dirt=0.003):
    M = Mat(name)
    o = M.tc("Object")
    n = M.noise(o, scale, 3, 0.6)
    base = M.mix(col_a, col_b, n)
    base, _d = cavity_dirt(M, base, dirt, 0.6)
    return M.out(base, rough, 0.0, M.bump(n, 0.4, bump))


def build_matches():
    mats = {"sleeve": mat_paper("src_matchbox", "paper_aged", srgb(0.80, 0.74, 0.58), decal="match_label.png",
                                tile=0.15, yellow=0.3),
            "striker": mat_striker(),
            "tray": mat_paper("src_match_tray", "paper_aged", srgb(0.36, 0.40, 0.54), tile=0.15, yellow=0.12),
            "stick": mat_plain("src_match_stick", srgb(0.80, 0.70, 0.50), srgb(0.66, 0.55, 0.36), 0.8, 900.0),
            "head": mat_plain("src_match_head", srgb(0.47, 0.10, 0.08), srgb(0.30, 0.07, 0.06), 0.62, 1500.0)}
    mb = MB()
    rng = random.Random(9)
    L, W, Hh = 0.056, 0.036, 0.017
    # sleeve: a thin-walled tube along Y
    F = mb.annulus(rounded_rect(W, Hh, 0.0006, 1), rounded_rect(W - 0.0012, Hh - 0.0012, 0.0004, 1), -L / 2, L / 2,
                   "sleeve", M=Matrix.Translation((0.0, 0.0, Hh / 2)) @ ROT_Z_TO_Y)
    top = []
    for f in F:
        f.normal_update()
        c = f.calc_center_median()
        if abs(f.normal.x) > 0.9 and abs(c.x) > W / 2 - 0.0003:
            f.material_index = mb.mi("striker")
        if f.normal.z > 0.9 and c.z > Hh - 0.0003:
            top.append(f)
    mb.decal(top, (W / 2, -L / 2, Hh), (0, 1, 0), (-1, 0, 0), L, W)
    # tray pushed 15 mm out of the +Y end
    off = 0.015
    Wt, Lt, z0, z1 = W - 0.0016, L - 0.001, 0.0008, 0.0162
    mb.annulus(rounded_rect(Wt, Lt, 0.0005, 1, cy=off), rounded_rect(Wt - 0.0016, Lt - 0.0016, 0.0003, 1, cy=off),
               z0, z1, "tray")
    mb.prism(rounded_rect(Wt - 0.0016, Lt - 0.0016, 0.0003, 1, cy=off), z0, z0 + 0.0008, "tray")
    # only the matches that show at the mouth: a filled bed and one loose top layer, heads toward the open end
    ya, yb = L / 2 - 0.007, off + Lt / 2 - 0.0058
    wi = Wt - 0.0022
    mb.prism([(-wi / 2, ya), (wi / 2, ya), (wi / 2, yb + 0.003), (-wi / 2, yb + 0.003)], z0 + 0.0008, 0.0098, "stick")
    cnt = 11
    for i in range(cnt):
        x = -wi / 2 + wi * (i + 0.5) / cnt + rng.uniform(-0.0002, 0.0002)
        zc = 0.0098 + 0.00115 + rng.uniform(0.0, 0.0006)
        a, yaw = 0.00105, rng.uniform(-0.02, 0.02)
        y1 = yb + rng.uniform(-0.0012, 0.0008)
        Mx = Matrix.Translation((x, 0.0, zc)) @ Matrix.Rotation(rng.uniform(0.0, 1.5), 4, 'Y')
        flipped = i in (3, 8)           # two went back in the wrong way round: bare ends at the mouth
        mb.prism([(-a, ya), (a, ya), (a + yaw * 0.02, y1), (-a + yaw * 0.02, y1)], -a, a, "stick", M=Mx)
        if not flipped:
            hd = [(0.0, y1 - 0.0006), (0.0013, y1 - 0.0003), (0.00185, y1 + 0.0012), (0.0016, y1 + 0.0028),
                  (0.0008, y1 + 0.0037), (0.0, y1 + 0.0039)]
            mb.lathe(hd, 6, "head", M=Mx)
    ob = mb.to_object("Item_Matches", mats, sharp_deg=65.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.034, 0.012)), 0.022), detail_view=(20, 42))


# ============================================================================ item: an armful of firewood
def mat_bark():
    """Bark from the faces' own UV (around, along) so the furrows run along every log."""
    M = Mat("src_bark")
    uv = M.uv("decal")
    col = M.img(ext("pine_bark", "diff"), uv).outputs["Color"]
    mk = M.img(ext("pine_bark", "mask"), uv, nc=True, packed=True)
    o = M.tc("Object")
    base = M.mix(col, srgb(0.20, 0.16, 0.12), 0.35)
    base = M.mix(base, srgb(0.42, 0.40, 0.36), M.mul(M.rng(M.noise(o, 16.0, 4, 0.6), 0.45, 0.8), 0.4))     # dry, grey
    base, _d = cavity_dirt(M, base, 0.012, 0.6, srgb(0.07, 0.055, 0.04))
    rough = M.rng(mk.outputs["Alpha"], 0.0, 1.0, 0.96, 0.78)
    return M.out(base, rough, 0.0, M.bump(M.bw(col), 0.9, 0.003))


def mat_split_wood():
    """Split faces: one clean hinoki board through the faces' UV (grain along the log), aged."""
    M = Mat("src_split")
    uv = M.uv("decal")
    hd = os.path.join(DL, "ph", "hinoki_planks")
    diff = M.img(os.path.join(hd, "hinoki_planks_diff_1k.jpg"), uv).outputs["Color"]
    o = M.tc("Object")
    base = M.mix(diff, srgb(0.47, 0.38, 0.27), 0.55)
    fibre = M.noise(M.vmath("MULTIPLY", o, (260.0, 9.0, 260.0)), 1.0, 4, 0.65)
    base = M.mix(base, srgb(0.36, 0.26, 0.15), M.mul(M.rng(fibre, 0.45, 0.75), 0.55))                    # torn fibres
    base = M.mix(base, srgb(0.44, 0.41, 0.36), M.mul(M.rng(M.noise(o, 9.0, 4, 0.6), 0.4, 0.75), 0.65))     # weathered
    base, _d = cavity_dirt(M, base, 0.012, 0.6, srgb(0.09, 0.07, 0.05))
    return M.out(base, 0.86, 0.0, M.bump(M.add(M.mul(fibre, 0.7), M.mul(M.bw(diff), 0.3)), 0.8, 0.0015))


def mat_end_grain():
    """Sawn ends: growth rings centred on each log's pith (UV 0.5, 0.5 = the pith, 1 unit = 12 cm)."""
    M = Mat("src_end_grain")
    u, v, _w = M.xyz(M.uv("decal"))
    o = M.tc("Object")
    du, dv = M.math("SUBTRACT", u, 0.5), M.math("SUBTRACT", v, 0.5)
    rad = M.math("SQRT", M.add(M.mul(du, du), M.mul(dv, dv)))
    wob = M.mul(M.noise(o, 22.0, 3, 0.6), 0.09)
    rings = M.math("ABSOLUTE", M.math("SINE", M.mul(M.add(rad, wob), 210.0)))
    base = M.mix(srgb(0.50, 0.42, 0.31), srgb(0.38, 0.30, 0.21), M.rng(rings, 0.25, 1.0))
    ang = M.math("ARCTAN2", dv, du)
    crack = M.mul(M.rng(M.noise(M.vec(M.mul(ang, 5.0), M.mul(rad, 1.2), 0.0), 3.0, 3, 0.6), 0.64, 0.70),
                  M.rng(rad, 0.05, 0.3))
    base = M.mix(base, srgb(0.10, 0.08, 0.06), M.mul(crack, 0.85))                                       # drying checks
    base = M.mix(base, srgb(0.40, 0.38, 0.34), M.mul(M.rng(M.noise(o, 14.0, 4, 0.6), 0.35, 0.75), 0.75))
    saw = M.wave(o, 380.0, "BANDS", "X", distortion=1.5)
    base, _d = cavity_dirt(M, base, 0.01, 0.5)
    h = M.add(M.add(M.mul(rings, 0.25), M.mul(saw, 0.35)), M.mul(crack, -1.0))
    return M.out(base, 0.9, 0.0, M.bump(h, 0.6, 0.0008))


def build_firewood():
    mats = {"bark": mat_bark(), "split": mat_split_wood(), "end": mat_end_grain(),
            "rope": mat_rope("src_wara", 0.012, srgb(0.57, 0.50, 0.36), srgb(0.30, 0.25, 0.17), strands=2,
                             bump=0.0007)}
    mb = MB()
    rng = random.Random(11)
    # pieces split from rounds: (pith x, pith z, radius, arc from deg, arc to deg) in the bundle's cross-section.
    # three on the floor with a split face down, two resting in the valleys
    logs = [(-0.060, 0.000, 0.052, 0.0, 180.0), (0.000, 0.000, 0.062, 0.0, 90.0), (0.125, 0.000, 0.058, 90.0, 180.0),
            (-0.030, 0.062, 0.050, 10.0, 190.0), (0.066, 0.030, 0.055, 35.0, 145.0)]
    NA, NR = 7, 4
    outline = []
    for li, (px, pz, R, a0, a1) in enumerate(logs):
        Lg = rng.uniform(0.335, 0.375)
        yc = rng.uniform(-0.012, 0.012)
        yaw = math.radians(rng.uniform(-0.9, 0.9))
        rj = [R * rng.uniform(0.93, 1.04) for _ in range(NA)]
        ang = [math.radians(a0 + (a1 - a0) * k / (NA - 1)) for k in range(NA)]
        rings, ys = [], []
        for i in range(NR):
            y = yc + Lg * (i / (NR - 1) - 0.5)
            sx = px + math.tan(yaw) * y + rng.uniform(-0.0015, 0.0015)
            sz = pz + rng.uniform(0.0, 0.0015)
            pts = [Vector((sx, y, sz))]
            for k in range(NA):
                rr = rj[k] * rng.uniform(0.975, 1.025)
                pts.append(Vector((sx + rr * math.cos(ang[k]), y, sz + rr * math.sin(ang[k]))))
            rings.append(pts)
            ys.append(y)
        outline += [(p.x, p.z) for p in rings[0]] + [(p.x, p.z) for p in rings[-1]]
        V = [mb.verts(r_) for r_ in rings]
        n = NA + 1
        F = mb.connect(V, "bark")
        S = [0.0, 0.0]
        for k in range(1, NA):
            S.append(S[-1] + (rings[0][k + 1] - rings[0][k]).length)
        bu, bv = rng.uniform(0.0, 1.0), rng.uniform(0.0, 1.0)
        su = [rng.uniform(0.0, 0.6), rng.uniform(0.0, 0.6)]

        def split_uv(i, t, which):
            return (ys[i] * 0.95 + 0.2 + su[which], 1.0 - (484.0 + t * 54.0) / 1024.0)

        for i in range(NR - 1):
            for k in range(n):
                f = F[i * n + k]
                k2 = (k + 1) % n
                if k == 0 or k == n - 1:            # the two split faces: pith -> first / last arc point
                    f.material_index = mb.mi("split")
                    f.smooth = False
                    w = 0 if k == 0 else 1
                    ta, tb = (0.0, 1.0) if k == 0 else (1.0, 0.0)
                    uvs = (split_uv(i, ta, w), split_uv(i + 1, ta, w), split_uv(i + 1, tb, w), split_uv(i, tb, w))
                else:
                    uvs = ((S[k] / 0.2 + bu, ys[i] / 0.2 + bv), (S[k] / 0.2 + bu, ys[i + 1] / 0.2 + bv),
                           (S[k2] / 0.2 + bu, ys[i + 1] / 0.2 + bv), (S[k2] / 0.2 + bu, ys[i] / 0.2 + bv))
                for lp, uv in zip(f.loops, uvs):
                    lp[mb.duv].uv = uv
        for ring, vs in ((rings[0], V[0]), (rings[-1], V[-1][::-1])):
            f = mb.face(vs, "end", smooth=False)
            c = ring[0]
            for lp in f.loops:
                lp[mb.duv].uv = ((lp.vert.co.x - c.x) / 0.12 + 0.5, (lp.vert.co.z - c.z) / 0.12 + 0.5)
    # two straw-rope ties pulled tight round the bundle, each with a twisted stub on top
    rr = 0.0032
    hull = offset_hull(outline, rr + 0.001, 44)
    for y in (-0.098, 0.092):
        for dy in (-0.0038, 0.0038):
            loop = [Vector((x, y + dy + 0.003 * math.sin(i * 0.9 + y * 40.0), max(0.0016, z)))
                    for i, (x, z) in enumerate(hull)]
            F = mb.sweep(loop, rr, 6, "rope", closed=True, up=(0.0, 1.0, 0.0))
            rope_uv(mb, F, loop, 6, closed=True)
        # the knot: a short turn of the same rope across the two wraps, on top
        tx, tz = max(hull, key=lambda q: q[1])
        knot = catmull([(tx - 0.012, y - 0.008, tz - 0.001), (tx - 0.004, y - 0.003, tz + 0.004),
                        (tx + 0.004, y + 0.003, tz + 0.004), (tx + 0.013, y + 0.009, tz - 0.001)], 3)
        F = mb.sweep(knot, rr, 6, "rope", cap=(True, True))
        rope_uv(mb, F, knot, 6, cap0=True)
    bmesh.ops.recalc_face_normals(mb.bm, faces=mb.bm.faces[:])
    ob = mb.to_object("Item_Firewood", mats, sharp_deg=62.0)
    return dict(parts=[ob], detail=(Vector((0.03, -0.17, 0.05)), 0.10), detail_view=(-12, 22))


# ============================================================================ item: walkie-talkie (late-1990s licence-free set)
def mat_radio_body():
    M = Mat("src_radio_body")
    o = M.tc("Object")
    col = M.img(ext("black_smudged", "diff"), M.scaled(8.0), box=0.3).outputs["Color"]
    base = M.mix(col, srgb(0.060, 0.062, 0.068), 0.6)
    scuff = M.rng(M.add(M.mul(edge_wear(M, 0.0012), 0.9), M.mul(M.noise(o, 180.0, 5, 0.65), 0.45)), 0.70, 0.95)
    base = M.mix(base, srgb(0.21, 0.21, 0.22), M.mul(scuff, 0.7))
    base, da = M.decal("radio_front.png", base)
    dust = M.mul(M.facing("z", 0.6, 0.9), M.rng(M.noise(o, 30.0, 4, 0.6), 0.45, 0.8))
    base = M.mix(base, srgb(0.36, 0.33, 0.28), M.mul(dust, 0.30))
    base, dirt = cavity_dirt(M, base, 0.003, 0.7, srgb(0.16, 0.14, 0.11))
    grain = M.noise(o, 2500.0, 2, 0.5)
    rough = M.add(M.add(0.46, M.mul(scuff, 0.2)), M.mul(dust, 0.15))
    h = M.add(M.mul(grain, 0.15), M.mul(da, -1.0))              # the printed slots read as recessed
    return M.out(base, rough, 0.0, M.bump(h, 0.5, 0.0004))


def mat_lcd():
    M = Mat("src_radio_lcd")
    o = M.tc("Object")
    scr = M.rng(M.noise(o, 500.0, 5, 0.7, 2.0), 0.62, 0.72)
    base = M.mix(srgb(0.34, 0.39, 0.31), srgb(0.46, 0.49, 0.42), M.noise(o, 60.0, 3, 0.5))
    base = M.mix(base, srgb(0.55, 0.56, 0.52), M.mul(scr, 0.5))
    return M.out(base, M.add(0.12, M.mul(scr, 0.4)), 0.0, M.bump(scr, 0.15, 0.0001))


def build_radio():
    mats = {"body": mat_radio_body(), "lcd": mat_lcd(),
            "rubber": mat_plain("src_radio_rubber", srgb(0.035, 0.035, 0.038), srgb(0.075, 0.075, 0.078), 0.72, 600.0),
            "btn": mat_plain("src_radio_btn", srgb(0.30, 0.31, 0.32), srgb(0.20, 0.21, 0.22), 0.62, 700.0),
            "led": mat_plain("src_radio_led", srgb(0.46, 0.07, 0.06), srgb(0.30, 0.05, 0.05), 0.28, 300.0)}
    mb = MB()
    Wb, Lb, Tb = 0.056, 0.102, 0.027
    F = mb.prism(rounded_rect(Wb, Lb, 0.010, 5), 0.0, Tb, "body")
    mb.bevel(F, 0.0035, 3)
    mb.decal([f for f in mb.bm.faces if f.material_index == mb.mi("body")], (-Wb / 2, -Lb / 2, Tb), (1, 0, 0),
             (0, 1, 0), Wb, Lb, facing=(0, 0, 1))
    zc = Tb / 2
    # stub antenna and the volume knob on the top end
    ant = [(0.0076, 0.0490), (0.0076, 0.0560), (0.0062, 0.0580), (0.0050, 0.0600), (0.0047, 0.1040),
           (0.0052, 0.1110), (0.0050, 0.1170), (0.0035, 0.1205), (0.0, 0.1215)]
    mb.lathe(ant, 12, "rubber", M=Matrix.Translation((-0.0155, 0.0, zc)))
    knob = [(0.0070, 0.0490), (0.0070, 0.0520), (0.0064, 0.0524), (0.0064, 0.0588), (0.0056, 0.0600), (0.0, 0.0600)]
    mb.lathe(knob, 12, "rubber", M=Matrix.Translation((0.0150, 0.0, zc)))
    # push-to-talk bar and a small key on the left side
    F = mb.prism(rounded_rect(0.0040, 0.0260, 0.0012, 2, cx=-Wb / 2 - 0.0002, cy=0.0140), 0.0075, 0.0195, "btn")
    mb.bevel(F, 0.0008, 1)
    F = mb.prism(rounded_rect(0.0034, 0.0100, 0.0010, 2, cx=-Wb / 2 - 0.0001, cy=-0.0110), 0.0090, 0.0180, "btn")
    mb.bevel(F, 0.0006, 1)
    # front: LCD window, three keys, a small LED
    mb.prism(rounded_rect(0.0300, 0.0160, 0.0015, 2, cx=0.0, cy=0.0220), Tb - 0.0005, Tb + 0.0003, "lcd")
    for bx in (-0.0140, 0.0, 0.0140):
        F = mb.prism(rounded_rect(0.0095, 0.0055, 0.0020, 3, cx=bx, cy=0.0), Tb - 0.0010, Tb + 0.0011, "btn")
        mb.bevel(F, 0.0005, 1)
    mb.prism(ring_pts(8, 0.0017, cx=0.0190, cy=0.0405), Tb - 0.0005, Tb + 0.0006, "led")
    ob = mb.to_object("Item_Radio", mats, sharp_deg=40.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.012, Tb)), 0.042), detail_view=(-15, 55))


ITEMS.update({
    "Item_Ofuda": (build_ofuda, 1024, 0.005),
    "Item_Bucket": (build_bucket, 1024, 0.05),
    "Item_Rope": (build_rope, 1024, 0.02),
    "Item_Pulley": (build_pulley, 1024, 0.02),
    "Item_Matches": (build_matches, 1024, 0.004),
    "Item_Firewood": (build_firewood, 2048, 0.04),
    "Item_Radio": (build_radio, 1024, 0.008),
})


# ============================================================================ third batch (2026-11-28): cloth items
from mathutils import noise as mnoise


def blob_pts(c, r, n=60):
    """Points on an ellipsoid (Fibonacci sphere), for hull samples."""
    rx, ry, rz = (r, r, r) if isinstance(r, (int, float)) else r
    out = []
    for i in range(n):
        z = 1.0 - 2.0 * (i + 0.5) / n
        rad = math.sqrt(max(0.0, 1.0 - z * z))
        a = i * 2.39996323
        out.append(Vector((c[0] + rx * rad * math.cos(a), c[1] + ry * rad * math.sin(a), c[2] + rz * z)))
    return out


def capsule_pts(a, b, r, steps=5, n=36):
    a, b = Vector(a), Vector(b)
    out = []
    for k in range(steps + 1):
        out += blob_pts(a.lerp(b, k / steps), r, n)
    return out


def cloth_wrap(name, pts, voxel, smooth_it=6):
    """Cloth pulled tight round a pile of things: their convex hull, remeshed to even quads and relaxed."""
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in pts]
    res = bmesh.ops.convex_hull(bm, input=vs)
    junk = {e for e in list(res["geom_interior"]) + list(res["geom_unused"]) if isinstance(e, BMVert)}
    if junk:
        bmesh.ops.delete(bm, geom=list(junk), context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    rm = ob.modifiers.new("remesh", "REMESH")
    rm.mode = "VOXEL"
    rm.voxel_size = voxel
    sm = ob.modifiers.new("smooth", "SMOOTH")
    sm.factor = 0.5
    sm.iterations = smooth_it
    apply_mods(ob)
    return ob


def decimate_to(ob, tris):
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if n > tris:
        mod = ob.modifiers.new("dec", "DECIMATE")
        mod.ratio = tris / n
        apply_mods(ob)
    for p in ob.data.polygons:
        p.use_smooth = True


def mat_canvas(name, tint, tex="linen_aged", tile=0.12, stains=0.5, weave=700.0, flecks=0.0):
    """Plain woven cloth: tint times a cloth texture, old stains, grime in the folds, a crumpled bump."""
    M = Mat(name)
    o = M.tc("Object")
    col = M.img(ext(tex, "diff"), M.scaled(1.0 / tile), box=0.3).outputs["Color"]
    base = M.mix(tint, M.mix(tint, col, 1.0, "MULTIPLY"), 0.55)
    base = M.mix(base, M.mix(base, srgb(0.75, 0.72, 0.64), 0.5), M.mul(M.rng(M.noise(o, 5.0, 3, 0.5), 0.45, 0.8), 0.35))
    if flecks:
        fl = M.rng(M.noise(M.vmath("MULTIPLY", o, (900.0, 900.0, 120.0)), 1.0, 2, 0.5), 0.66, 0.74)
        base = M.mix(base, srgb(0.62, 0.64, 0.66), M.mul(fl, flecks))
    base = M.mix(base, srgb(0.27, 0.23, 0.17), M.mul(M.rng(M.noise(o, 8.0, 4, 0.6), 0.5, 0.8), stains))
    fray = M.rng(M.add(edge_wear(M, 0.003), M.mul(M.noise(o, 120.0, 4, 0.6), 0.4)), 0.75, 0.95)
    base = M.mix(base, M.mix(base, srgb(0.70, 0.67, 0.60), 0.6), M.mul(fray, 0.6))
    base, _d = cavity_dirt(M, base, 0.008, 0.7, srgb(0.09, 0.075, 0.055))
    wv = M.mul(M.wave(o, weave, "BANDS", "X"), M.wave(o, weave, "BANDS", "Y"))
    crumple = M.noise(M.vmath("MULTIPLY", o, (45.0, 45.0, 45.0)), 1.0, 4, 0.6)
    h = M.add(M.add(M.mul(wv, 0.25), M.mul(crumple, 0.55)), M.mul(M.bw(col), 0.3))
    return M.out(base, 0.9, 0.0, M.bump(h, 0.6, 0.0012))


# ============================================================================ item: the remains (bones wrapped in a piece of kimono)
def mat_remains_cloth(kx, ky, kz):
    """A piece of crimson kimono after decades at the bottom of the well: slime, silt, still wet."""
    M = Mat("src_remains_cloth")
    o = M.tc("Object")
    x, y, z = M.xyz(o)
    col = M.img(ext("crepe_aged", "diff"), M.scaled(1.0 / 0.10), box=0.3).outputs["Color"]
    red = M.mix(srgb(0.15, 0.035, 0.035), srgb(0.30, 0.065, 0.055), M.rng(M.noise(o, 9.0, 4, 0.6), 0.3, 0.75))
    base = M.mix(red, M.mix(red, col, 1.0, "MULTIPLY"), 0.5)
    dots = M.rng(M.voronoi(o, 46.0), 0.20, 0.13)                       # small pale motif, mostly gone
    base = M.mix(base, srgb(0.50, 0.40, 0.33), M.mul(M.mul(dots, M.rng(M.noise(o, 20.0, 3, 0.6), 0.42, 0.7)), 0.45))
    slime = M.rng(M.noise(o, 13.0, 5, 0.65), 0.36, 0.66)
    base = M.mix(base, srgb(0.06, 0.075, 0.05), M.mul(slime, 0.8))
    silt = M.mul(M.rng(z, 0.15, 0.0), M.rng(M.noise(o, 30.0, 4, 0.6), 0.2, 0.65))
    base = M.mix(base, srgb(0.19, 0.165, 0.12), M.mul(silt, 0.85))
    base, dirt = cavity_dirt(M, base, 0.012, 0.85, srgb(0.025, 0.025, 0.02))
    rough = M.lerp(M.lerp(0.80, 0.36, slime), 0.9, silt)
    ang = M.math("ARCTAN2", M.math("SUBTRACT", y, ky), M.math("SUBTRACT", x, kx))
    gather = M.rng(z, kz - 0.11, kz - 0.01)
    folds = M.math("SINE", M.add(M.mul(ang, 27.0), M.mul(M.noise(o, 11.0, 3, 0.5), 7.0)))
    crumple = M.noise(M.vmath("MULTIPLY", o, (55.0, 55.0, 26.0)), 1.0, 4, 0.6)
    h = M.add(M.add(M.mul(M.mul(folds, gather), 0.5), M.mul(crumple, 0.55)), M.mul(M.bw(col), 0.25))
    return M.out(base, rough, 0.0, M.bump(h, 0.7, 0.0026))


def mat_bone():
    M = Mat("src_bone")
    o = M.tc("Object")
    base = M.mix(srgb(0.70, 0.64, 0.50), srgb(0.46, 0.39, 0.28), M.noise(o, 60.0, 4, 0.6))
    base = M.mix(base, srgb(0.10, 0.11, 0.07), M.mul(M.rng(M.noise(o, 25.0, 4, 0.6), 0.5, 0.75), 0.6))
    base, _d = cavity_dirt(M, base, 0.006, 0.8, srgb(0.05, 0.04, 0.03))
    pores = M.noise(o, 900.0, 3, 0.6)
    return M.out(base, 0.7, 0.0, M.bump(pores, 0.35, 0.0003))


def build_remains():
    kx, ky = 0.005, 0.0
    # what is inside: a small skull, the hip bones, the long bones laid alongside, a heap of small ones
    pts = blob_pts((-0.075, 0.005, 0.074), 0.072, 90)
    pts += blob_pts((0.085, 0.015, 0.058), (0.066, 0.085, 0.055), 90)
    pts += capsule_pts((-0.125, -0.095, 0.026), (0.135, -0.085, 0.030), 0.024)
    pts += capsule_pts((-0.105, 0.105, 0.026), (0.130, 0.100, 0.034), 0.022)
    pts += blob_pts((0.010, -0.020, 0.050), (0.060, 0.070, 0.048), 60)
    cloth = cloth_wrap("Item_Remains", pts, 0.0065)
    me = cloth.data
    C = Vector((kx, ky, 0.060))
    up = Vector((0.0, 0.0, 1.0))
    for v in me.vertices:
        p = v.co.copy()
        d = p - C
        th = d.angle(up) if d.length > 1e-6 else 0.0
        g = smooth01((math.radians(105.0) - th) / math.radians(80.0))   # 0 at the sides, 1 toward the knot
        phi = math.atan2(d.y, d.x)
        fold = math.sin(phi * 9.0 + mnoise.noise(p * 9.0) * 3.5) + 0.5 * math.sin(phi * 23.0 + mnoise.noise(p * 15.0) * 3.0)
        sag = mnoise.noise(p * 11.0 + Vector((3.1, 0.0, 7.7)))          # slack between the bones
        disp = 0.0075 * g * fold + 0.0035 * mnoise.noise(p * 30.0) - 0.004 * g - 0.008 * max(0.0, sag) * (1.0 - g)
        p = p + v.normal * disp
        t = smooth01((math.radians(40.0) - th) / math.radians(40.0))   # gathered up into a neck under the knot
        if t > 0.0:
            p.x = kx + (p.x - kx) * (1.0 - 0.74 * t)
            p.y = ky + (p.y - ky) * (1.0 - 0.74 * t)
            p.z += 0.030 * t
        p.z = max(p.z, 0.0)
        v.co = p
    me.update()
    decimate_to(cloth, 3400)
    me = cloth.data
    kz = max(v.co.z for v in me.vertices if math.hypot(v.co.x - kx, v.co.y - ky) < 0.02)
    cmat = mat_remains_cloth(kx, ky, kz)
    me.materials.append(cmat)
    # the knot: a lump and two ends of the cloth, and the head of a thigh bone that has worked its way out
    mats = {"cloth": cmat, "bone": mat_bone()}
    mb = MB()
    K = Vector((kx, ky, kz - 0.004))
    mb.lathe([(0.0, -0.020), (0.012, -0.017), (0.021, -0.008), (0.023, 0.002), (0.018, 0.012), (0.009, 0.018),
              (0.0, 0.020)], 10, "cloth", M=Matrix.Translation(K + Vector((0.0, 0.0, 0.010))) @ ROT_Y_TO_Z
             @ Matrix.Scale(1.25, 4, (1, 0, 0)))
    ear = [(0.0040 * math.cos(2 * math.pi * k / 10), 0.030 * math.sin(2 * math.pi * k / 10)) for k in range(10)]

    def ear_r(i, n):
        m = n * 0.62
        if i < m:
            return 0.55 + 0.55 * math.sin(math.pi * 0.5 * i / m)
        return 1.10 - 0.80 * (i - m) / (n - m)

    for s, drop in ((1.0, -0.004), (-1.0, -0.016)):
        path = catmull([K + Vector((0.0, 0.0, 0.012)), K + Vector((s * 0.026, 0.008 * s, 0.022)),
                        K + Vector((s * 0.058, 0.020 * s, 0.006)), K + Vector((s * 0.082, 0.030 * s, -0.022 + drop))], 4)
        n = len(path)
        mb.sweep(path, 1.0, 10, "cloth", prof=ear, cap=(False, True), rfun=lambda i, n=n: ear_r(i, n))
    bone = [(0.0, -0.030), (0.0085, -0.028), (0.0080, 0.040), (0.0092, 0.056), (0.0140, 0.066), (0.0160, 0.076),
            (0.0125, 0.086), (0.0, 0.090)]
    mb.lathe(bone, 10, "bone", M=Matrix.Translation(K + Vector((0.016, -0.014, -0.022)))
             @ Matrix.Rotation(math.radians(128.0), 4, "X") @ Matrix.Rotation(math.radians(-16.0), 4, "Z"))
    knot = mb.to_object("Knot", mats, sharp_deg=50.0)
    sel([cloth, knot], active=cloth)
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = "Item_Remains"
    return dict(parts=[ob], detail=(K + Vector((0.0, -0.02, 0.0)), 0.09), detail_view=(-20, 35))


# ============================================================================ item: bag 1, zuda-bukuro (flat canvas shoulder bag)
def build_bag_zuda():
    mats = {"canvas": mat_canvas("src_zuda", srgb(0.60, 0.54, 0.41), stains=0.7),
            "strap": mat_canvas("src_zuda_strap", srgb(0.44, 0.39, 0.29), stains=0.6, weave=1100.0),
            "toggle": mat_old_wood("src_zuda_toggle", "wood_table_worn", 0.08, srgb(0.30, 0.21, 0.13), 0.4, 0.0008),
            "cord": mat_rope("src_zuda_cord", 0.008, srgb(0.50, 0.44, 0.33), srgb(0.27, 0.22, 0.15), strands=2,
                             bump=0.0004)}
    mb = MB()
    W, H, T = 0.30, 0.25, 0.046
    nu, nv = 16, 13

    def top(x, y):
        u, v = x / W + 0.5, y / H + 0.5
        e = (max(0.0, math.sin(math.pi * u)) ** 0.42) * (max(0.0, math.sin(math.pi * v)) ** 0.42)
        lump = 0.72 + 0.28 * math.sin(u * 5.3 + 0.8) * math.sin(v * 4.1 + 2.0) + 0.10 * math.sin(u * 13.0) * math.sin(v * 11.0)
        return 0.0030 + T * e * lump

    Tg = [[mb.bm.verts.new(((i / nu - 0.5) * W, (j / nv - 0.5) * H, top((i / nu - 0.5) * W, (j / nv - 0.5) * H)))
           for j in range(nv + 1)] for i in range(nu + 1)]
    Bg = [[mb.bm.verts.new(((i / nu - 0.5) * W, (j / nv - 0.5) * H,
                            0.0030 if i in (0, nu) or j in (0, nv) else 0.0))
           for j in range(nv + 1)] for i in range(nu + 1)]
    for i in range(nu):
        for j in range(nv):
            mb.face([Tg[i][j], Tg[i + 1][j], Tg[i + 1][j + 1], Tg[i][j + 1]], "canvas")
            mb.face([Bg[i][j], Bg[i][j + 1], Bg[i + 1][j + 1], Bg[i + 1][j]], "canvas")

    # flap over the upper part of the front, its lower edge a shallow curve
    def flap(u, v):
        x = (u - 0.5) * (W + 0.004)
        y0 = H / 2 - 0.108 - 0.014 * math.sin(math.pi * u)
        y = y0 + (H / 2 + 0.001 - y0) * v
        lift = 0.0030 + 0.0025 * (1.0 - v) ** 2 * (0.6 + 0.4 * math.sin(u * 9.0))
        return (x, y, top(max(-W / 2, min(W / 2, x)), min(H / 2, y)) + lift)

    mb.sheet(nu, 6, flap, 0.0024, "canvas", front_uv=False, back_uv=False)
    # wooden toggle on the flap and the cord loop from the body that goes over it
    fy = H / 2 - 0.108 - 0.014
    tz = top(0.0, fy + 0.016) + 0.0030 + 0.0052
    mb.lathe([(0.0, -0.017), (0.0038, -0.0155), (0.0050, -0.006), (0.0050, 0.006), (0.0038, 0.0155), (0.0, 0.017)],
             8, "toggle", M=Matrix.Translation((0.0, fy + 0.016, tz)) @ Matrix.Rotation(math.radians(90.0), 4, "Z"))
    loop = [Vector((0.0045 * math.cos(a), fy - 0.016 + 0.036 * (0.5 + 0.5 * math.sin(a)),
                    top(0.0, fy - 0.010) + 0.0030 + (0.0075 if math.sin(a) > 0.2 else 0.0035)))
            for a in [2 * math.pi * k / 14 for k in range(14)]]
    F = mb.sweep(loop, 0.0015, 5, "cord", closed=True, up=(0.0, 0.0, 1.0))
    rope_uv(mb, F, loop, 5, closed=True)
    # shoulder strap folded across the front
    sp = [(-0.140, 0.124), (-0.128, 0.060), (-0.085, -0.035), (-0.020, -0.085), (0.060, -0.080), (0.108, -0.030),
          (0.080, 0.030), (0.110, 0.085), (0.140, 0.124)]
    path = []
    for q in catmull([(x, y, 0.0) for x, y in sp], 5):
        xx, yy = max(-W / 2, min(W / 2, q.x)), max(-H / 2, min(H / 2, q.y))
        path.append(Vector((q.x, q.y, top(xx, yy) + 0.0058 + (0.0030 if q.y > fy else 0.0))))
    band = [(0.0011, -0.016), (0.0011, 0.016), (-0.0011, 0.016), (-0.0011, -0.016)]
    for f in mb.sweep(path, 1.0, 4, "strap", prof=band, up=(0.0, 0.0, 1.0), cap=(True, True)):
        f.smooth = False
    ob = mb.to_object("Item_Bag_Zuda", mats, sharp_deg=75.0)
    return dict(parts=[ob], detail=(Vector((0.0, fy + 0.01, 0.03)), 0.085), detail_view=(-18, 48))


# ============================================================================ item: bag 2, shingen-bukuro (drawstring bag with a flat base)
def build_bag_shingen():
    mats = {"cloth": mat_canvas("src_shingen", srgb(0.085, 0.115, 0.20), stains=0.5, flecks=0.5),
            "base": mat_canvas("src_shingen_base", srgb(0.07, 0.085, 0.13), stains=0.5, weave=500.0),
            "lining": mat_canvas("src_shingen_lining", srgb(0.34, 0.30, 0.24), stains=0.4),
            "cord": mat_rope("src_shingen_cord", 0.010, srgb(0.52, 0.20, 0.15), srgb(0.24, 0.08, 0.07), strands=3,
                             bump=0.0006)}
    mb = MB()
    NP, SEG = 10, 60
    # (height, radius x, radius y, pleat depth, material of the band up to the next ring)
    rings = [(0.000, 0.094, 0.060, 0.00, "base"), (0.006, 0.100, 0.065, 0.00, "base"),
             (0.030, 0.104, 0.069, 0.00, "cloth"), (0.070, 0.107, 0.072, 0.015, "cloth"),
             (0.115, 0.102, 0.072, 0.035, "cloth"), (0.155, 0.086, 0.066, 0.075, "cloth"),
             (0.185, 0.060, 0.052, 0.14, "cloth"), (0.203, 0.040, 0.037, 0.20, "cloth"),
             (0.213, 0.033, 0.031, 0.22, "cloth"), (0.224, 0.039, 0.036, 0.20, "cloth"),
             (0.240, 0.052, 0.047, 0.17, "cloth"), (0.252, 0.058, 0.052, 0.15, "lining"),
             (0.246, 0.051, 0.046, 0.15, "lining"), (0.224, 0.033, 0.030, 0.14, "lining"),
             (0.208, 0.018, 0.017, 0.0, "lining")]

    def lean(z):
        return 0.016 * (z / 0.25) ** 2, -0.006 * (z / 0.25) ** 2

    V = [mb.bm.verts.new((0.0, 0.0, 0.0))]
    for ri, (z, rx, ry, pd, _m) in enumerate(rings):
        lx, ly = lean(z)
        ring = []
        for k in range(SEG):
            a = 2 * math.pi * k / SEG
            s = 1.0 + pd * math.cos(NP * a + ri * 0.35) + 0.012 * math.sin(3 * a + ri)
            ring.append((lx + rx * s * math.cos(a), ly + ry * s * math.sin(a), z + 0.0025 * pd * math.sin(NP * a * 0.5)))
        V.append(mb.verts(ring))
    lx, ly = lean(0.205)
    V.append(mb.bm.verts.new((lx, ly, 0.205)))
    mb.connect(V, ["base"] + [r[4] for r in rings[:-1]] + ["lining"])
    # the drawstring: two turns round the neck, two ends hanging down the front with a knot on each
    zg, rgx, rgy = 0.213, 0.033 * 1.22 + 0.0030, 0.031 * 1.22 + 0.0030
    lx, ly = lean(zg)
    for dz in (-0.0034, 0.0034):
        loop = [Vector((lx + rgx * math.cos(a), ly + rgy * math.sin(a), zg + dz + 0.0012 * math.sin(3 * a + dz * 400)))
                for a in [2 * math.pi * k / 20 for k in range(20)]]
        F = mb.sweep(loop, 0.0030, 6, "cord", closed=True, up=(0.0, 0.0, 1.0))
        rope_uv(mb, F, loop, 6, closed=True)
    for sx in (1.0, -1.0):
        end = catmull([(lx + 0.010 * sx, ly - rgy, zg), (lx + 0.020 * sx, -0.058, 0.186), (0.030 * sx, -0.079, 0.130),
                       (0.036 * sx, -0.083, 0.060), (0.044 * sx, -0.090, 0.012), (0.060 * sx, -0.112, 0.004),
                       (0.085 * sx, -0.122, 0.004)], 4)
        F = mb.sweep(end, 0.0030, 6, "cord", cap=(True, True))
        rope_uv(mb, F, end, 6, cap0=True)
        e = Vector(end[-1])
        mb.lathe([(0.0, -0.008), (0.0050, -0.006), (0.0065, 0.0), (0.0050, 0.006), (0.0, 0.008)], 8, "cord",
                 M=Matrix.Translation(e + Vector((0.004 * sx, -0.002, 0.0025))) @ Matrix.Rotation(math.radians(70.0 * sx), 4, "Z"))
    bmesh.ops.recalc_face_normals(mb.bm, faces=mb.bm.faces[:])
    ob = mb.to_object("Item_Bag_Shingen", mats, sharp_deg=70.0)
    return dict(parts=[ob], detail=(Vector((0.01, -0.03, 0.215)), 0.075), detail_view=(-15, 30))


ITEMS.update({
    "Item_Remains": (build_remains, 2048, 0.05),
    "Item_Bag_Zuda": (build_bag_zuda, 1024, 0.03),
    "Item_Bag_Shingen": (build_bag_shingen, 1024, 0.03),
})
