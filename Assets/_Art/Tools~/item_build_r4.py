"""Fifth batch of item models (2026-12-01, Docs/HakoOnna_Originality_Rework.md 7.8 / 7.9 / 4.3 第五批):
郁子的相框 (a Showa wooden 写真立て) and the batteries (two 単1 cells in a paper band).

Not run on its own: item_build.py exec()s this file after item_build_r3.py, so everything here shares that
module's globals (MB, Mat, the shared materials, slab / bevel_faces / review_light from r3, the pipeline).

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <root> PhotoFrame Batteries

Art bible 5.1: no digits and no brands. The only writing is her given name, 郁子, in brush ink on the back of the
frame (【建议】, item_tex.py frame_name); the battery jackets carry colour bands only.

Item_PhotoFrame parts:
  Item_PhotoFrame  moulding, gilt fillet, backboard, strut, turn buttons (the baked atlas)
  Glass            M_Item_Glass, like the other glass parts
  PhotoFace        own material M_Item_PhotoFace: Textures/Items/PhotoFrame/T_Photo_<State>.png over the whole
                   print (UV 0..1 = the 178 x 126.5 mm print, item_photo_age.py), a faint glow in the dark (7.8).
                   States: the 8 container kinds, Hunt (the empty corner), Idle (blurred: what teammates see).
It rests face up. Seen from the front the print's top is +Y in the build frame, Unity +Z after export.
"""

PHOTO_DIR = os.path.join(ART, "Textures", "Items", "PhotoFrame")
PHOTO_GLOW = 0.35          # Blender emission strength of the print: faint, enough to read it with no light


# ============================================================================ item: 郁子の写真立て (郁子的相框)
def mat_frame_wood(name, axis, tint=srgb(0.34, 0.12, 0.05)):
    """Varnished moulding, the grain along its own side (the four pieces are mitred): wood_table_worn mapped
    along `axis` and across by the profile (y + z, or x + z), stretched along the side so the figure reads as
    straight grain, darkened to an old reddish-brown varnish; dust on the top, the varnish crazed and rubbed
    through on the round outer edge."""
    M = Mat(name)
    o = M.tc("Object")
    x, y, z = M.xyz(o)
    if axis == "x":
        u, v = x, M.add(y, z)
    else:
        u, v = M.add(y, 0.37), M.add(x, z)
    vec = M.vec(M.mul(u, 1.0 / 0.30), M.mul(v, 1.0 / 0.07))
    col = M.img(ext("wood_table_worn", "diff"), vec).outputs["Color"]
    mk = M.img(ext("wood_table_worn", "mask"), vec, nc=True, packed=True)
    base = M.mix(M.mix(col, srgb(0.0, 0.0, 0.0), 0.30), tint, 0.22)
    craze = M.rng(M.voronoi(o, 700.0, out="Distance", feature="DISTANCE_TO_EDGE"), 0.0, 0.05, 1.0, 0.0)
    base = M.mix(base, srgb(0.05, 0.03, 0.02), M.mul(craze, 0.25))
    rub = M.rng(M.add(edge_wear(M, 0.0012), M.mul(M.noise(o, 120.0, 4, 0.6), 0.45)), 0.72, 0.95)
    base = M.mix(base, M.mix(col, srgb(0.50, 0.34, 0.20), 0.35), M.mul(rub, 0.6))
    dust = M.mul(M.facing("z", 0.5, 0.9), M.rng(M.noise(o, 25.0, 4, 0.6), 0.30, 0.75))
    base = M.mix(base, srgb(0.38, 0.34, 0.29), M.mul(dust, 0.30))
    base, dirt = cavity_dirt(M, base, 0.004, 0.7, srgb(0.05, 0.035, 0.025))
    gloss = M.rng(mk.outputs["Alpha"], 0.0, 1.0, 0.48, 0.30)
    rough = M.add(M.lerp(gloss, 0.62, dust), M.add(M.mul(rub, 0.12), M.mul(craze, 0.10)))
    h = M.add(M.mul(M.bw(col), 0.5), M.mul(craze, -0.25))
    return M.out(base, rough, 0.0, M.bump(h, 0.35, 0.0003))


def mat_frame_raw():
    """The unfinished back of the moulding: pale dry wood, dust in the corners."""
    M = Mat("src_frame_raw")
    col = M.img(ext("wood_table_worn", "diff"), M.scaled(1.0 / 0.3), box=0.3).outputs["Color"]
    base = M.mix(col, srgb(0.42, 0.33, 0.24), 0.55)
    base, _d = cavity_dirt(M, base, 0.003, 0.6, srgb(0.10, 0.08, 0.06))
    return M.out(base, 0.82, 0.0, M.bump(M.bw(col), 0.3, 0.0004))


def mat_gilt():
    """Gilt fillet round the sight edge: old dull gold, tarnished in patches, rubbed through to the red bole on
    its crown."""
    M = Mat("src_frame_gilt")
    o = M.tc("Object")
    col = M.img(ext("gold_dirty", "diff"), M.scaled(1.0 / 0.08), box=0.3).outputs["Color"]
    gold = M.mix(col, srgb(0.48, 0.36, 0.17), 0.65)
    tarn = M.rng(M.noise(o, 40.0, 4, 0.6), 0.28, 0.62)
    gold = M.mix(gold, srgb(0.19, 0.14, 0.075), M.mul(tarn, 0.75))
    rub = M.rng(M.add(M.mul(edge_wear(M, 0.0006), 0.5), M.mul(M.noise(o, 180.0, 4, 0.6), 0.6)), 0.60, 0.86)
    base = M.mix(gold, srgb(0.32, 0.13, 0.075), M.mul(rub, 0.85))
    base, dirt = cavity_dirt(M, base, 0.003, 0.8, srgb(0.08, 0.06, 0.04))
    metal = M.mul(M.lerp(0.8, 0.05, rub), M.math("SUBTRACT", 1.0, M.mul(dirt, 0.6)))
    rough = M.lerp(M.add(0.40, M.mul(tarn, 0.25)), 0.72, rub)
    return M.out(base, rough, metal, M.bump(M.bw(col), 0.2, 0.0003))


def mat_frame_board():
    """Brown card of the backboard and the strut, the name in ink (frame_name.png in the decal UV)."""
    M = Mat("src_frame_board")
    o = M.tc("Object")
    col = M.img(ext("paper_aged", "diff"), M.scaled(1.0 / 0.25), box=0.25).outputs["Color"]
    kraft = srgb(0.46, 0.33, 0.20)
    base = M.mix(M.mix(col, kraft, 1.0, "MULTIPLY"), kraft, 0.35)     # a light paper mixed in reads pink-beige
    base = M.mix(base, srgb(0.30, 0.21, 0.13), M.mul(M.rng(M.noise(o, 12.0, 4, 0.6), 0.45, 0.8), 0.35))
    base, ink = M.decal("frame_name.png", base)
    base, _d = cavity_dirt(M, base, 0.003, 0.5, srgb(0.15, 0.11, 0.07))
    fib = M.noise(o, 900.0, 3, 0.6)
    return M.out(base, M.lerp(0.88, 0.72, ink), 0.0,
                 M.bump(M.add(M.mul(M.bw(col), 0.5), M.mul(fib, 0.5)), 0.12, 0.0003))


def mat_photo_face(state="Idle"):
    """The print behind the glass, its own material (not baked): base colour and a faint glow from the print."""
    M = Mat("M_Item_PhotoFace")
    n = M.img(os.path.join(PHOTO_DIR, f"T_Photo_{state}.png"), M.uv("bake"), ext="EXTEND")
    n.name = "PhotoTex"
    col = n.outputs["Color"]
    gv = M.N.new("ShaderNodeValue")
    gv.name = "Glow"
    gv.outputs[0].default_value = PHOTO_GLOW
    M.out(col, 0.5, 0.0)
    M.set(M.b.inputs["Emission Color"], col)
    M.set(M.b.inputs["Emission Strength"], gv.outputs[0])
    return M.m


def frame_profile():
    """Cross-section of the moulding as (d, z, class of the segment to the next point), d outward from the sight
    edge, z up from the back; one closed loop: the gilt bead, the cove and round of the varnished face, the outer
    wall, the raw back, the rebate, the lip that holds the glass, the bead's inner wall."""
    gilt = [(0.0000, 0.0080), (0.0003, 0.0089), (0.0010, 0.0096), (0.0019, 0.0099), (0.0027, 0.0096),
            (0.0031, 0.0090)]
    wood = [(0.0033, 0.0087), (0.0045, 0.0089), (0.0070, 0.0098), (0.0100, 0.0112), (0.0130, 0.0126),
            (0.0155, 0.0134), (0.0175, 0.0134), (0.0190, 0.0127), (0.0198, 0.0116), (0.0200, 0.0104)]
    pts = [(d, z, "gilt") for d, z in gilt[:-1]] + [(*gilt[-1], "wood")]
    pts += [(p[0], p[1], "wood") for p in catmull(wood, 3)]
    pts += [(0.0200, 0.0012, "raw"), (0.0196, 0.0, "raw"), (FR_RB, 0.0, "raw"), (FR_RB, FR_LIP, "raw"),
            (0.0, FR_LIP, "gilt")]
    return pts


# print 178 x 126.5 mm (the aged prints are 1024 x 728); the sight shows all but 2.25 mm of each edge, so a thin
# line of the print's paper border stays in view
FR_PW, FR_PH = 0.178, 0.178 * 728 / 1024
FR_SW, FR_SH = FR_PW - 0.0045, FR_PH - 0.0045
FR_RB = 0.0045             # rebate: how far the glass and the backboard reach under the moulding
FR_LIP = 0.0057            # underside of the lip, on the glass
FR_BOARD = 0.0006          # back of the backboard (recessed 0.6 mm into the frame)


def build_photo_frame():
    mats = {"gilt": mat_gilt(), "wood_x": mat_frame_wood("src_frame_wood_x", "x"),
            "wood_y": mat_frame_wood("src_frame_wood_y", "y"), "raw": mat_frame_raw(),
            "board": mat_frame_board(),
            "tape": mat_fibre("src_frame_tape", srgb(0.17, 0.15, 0.13), srgb(0.08, 0.07, 0.065), rough=0.8,
                              scale=1.2),
            "brass": mat_brass()}
    mb = MB()
    prof = frame_profile()
    rings = []
    for d, z, _c in prof:
        hx, hy = FR_SW / 2 + d, FR_SH / 2 + d
        rings.append(mb.verts([(hx, hy, z), (-hx, hy, z), (-hx, -hy, z), (hx, -hy, z)]))
    n = len(prof)
    for k in range(n):
        a, b, cls = rings[k], rings[(k + 1) % n], prof[k][2]
        for i in range(4):
            mat = ("wood_x" if i % 2 == 0 else "wood_y") if cls == "wood" else cls
            mb.face([a[i], b[i], b[(i + 1) % 4], a[(i + 1) % 4]], mat)
    for k in range(n):          # the mitres: hard seams, so a side's long faces keep their own normals
        a, b = rings[k], rings[(k + 1) % n]
        for i in range(4):
            e = mb.bm.edges.get((a[i], b[i]))
            if e is not None:
                e.smooth = False
    # backboard: only its back shows (the print covers the front); the name in ink right of the strut as seen
    # from behind (the viewer's right is -X there)
    bw, bh = FR_SW + 2 * FR_RB - 0.0005, FR_SH + 2 * FR_RB - 0.0005
    bv = mb.verts([(bw / 2, bh / 2, FR_BOARD), (bw / 2, -bh / 2, FR_BOARD), (-bw / 2, -bh / 2, FR_BOARD),
                   (-bw / 2, bh / 2, FR_BOARD)])
    back = mb.face(bv, "board", smooth=False)
    nw, nh, nx, ny = 0.030, 0.075, -0.052, 0.006
    mb.decal([back], (nx + nw / 2, ny - nh / 2, FR_BOARD), (-1, 0, 0), (0, 1, 0), nw, nh, facing=(0, 0, -1))
    # strut, folded flat on the backboard: tapered, round bottom corners, hinged at the top with cloth tape
    zs0, zs1 = FR_BOARD - 0.0025, FR_BOARD
    st = [(0.013, 0.044), (-0.013, 0.044)]
    st += [(-0.015 + 0.004 * math.cos(math.radians(a)), -0.072 + 0.004 * math.sin(math.radians(a))) for a in (180, 225, 270)]
    st += [(0.015 + 0.004 * math.cos(math.radians(a)), -0.072 + 0.004 * math.sin(math.radians(a))) for a in (270, 315, 360)]
    F = mb.prism(st, zs0, zs1, "board")
    bevel_faces(mb, F, 0.0004, 1)

    def tape(u, v):
        y = 0.030 + 0.026 * v
        z = (zs0 - 0.0002) + (FR_BOARD - 0.0002 - (zs0 - 0.0002)) * smooth01((y - 0.0440) / 0.0030)
        return ((u - 0.5) * 0.024, y, z)

    mb.sheet(2, 8, tape, 0.0003, "tape", front_uv=False, back_uv=False)
    # four brass turn buttons across the joint of the backboard and the moulding, top and bottom
    yj = FR_SH / 2 + FR_RB
    for sx in (1, -1):
        for sy in (1, -1):
            F = mb.prism(rounded_rect(0.005, 0.013, 0.0015, 2, cx=sx * 0.060, cy=sy * (yj + 0.0005)),
                         -0.0009, -0.0001, "brass")
            bevel_faces(mb, F, 0.0002, 1)
    body = mb.to_object("Item_PhotoFrame", mats, sharp_deg=32.0)
    # glass and the print: their own materials, not in the atlas
    gb = MB()
    gb.prism(rounded_rect(bw, bh, 0.0004, 1), 0.0039, 0.0056, "glass")
    glass = gb.to_object("Glass", {"glass": mat_glass()}, sharp_deg=60.0)
    planar_uv(glass, "x", "y", 0.2)
    pb = MB()
    pb.face(pb.verts([(-bw / 2, -bh / 2, 0.0037), (bw / 2, -bh / 2, 0.0037), (bw / 2, bh / 2, 0.0037),
                      (-bw / 2, bh / 2, 0.0037)]), "photo", smooth=False)
    photo = pb.to_object("PhotoFace", {"photo": mat_photo_face("Idle")}, sharp_deg=60.0, weighted=False)
    me = photo.data
    uvl = me.uv_layers.new(name="bake")
    for poly in me.polygons:
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uvl.data[li].uv = (co.x / FR_PW + 0.5, co.y / FR_PH + 0.5)

    def show(state, dark=False, flip=False):
        def fn(P, sc, rot):
            review_light(sc, dark)
            if not dark:            # the rim softbox would show in the glass from straight over the print
                sc.objects["rim"].data.energy = 0.0
            node = P["PhotoFace"].data.materials[0].node_tree.nodes["PhotoTex"]
            node.image = bpy.data.images.load(os.path.join(PHOTO_DIR, f"T_Photo_{state}.png"), check_existing=True)
            vs = [o.matrix_world @ v.co for o in P.values() for v in o.data.vertices]
            lo = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
            hi = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
            ctr = (lo + hi) / 2
            if flip:                # turned over about its long axis to show the back
                Mf = Matrix.Translation(ctr) @ Matrix.Rotation(math.pi, 4, 'Y') @ Matrix.Translation(-ctr)
                for ob in P.values():
                    ob.matrix_world = Mf @ ob.matrix_world
            return (0.0, 66.0, Vector((ctr.x, ctr.y, hi.z if not flip else ctr.z * 2 - lo.z)), 0.118)
        return fn

    states = [("平时：糊掉的旧照片（队友看到的也是这张）", show("Idle"), (0, 66)),
              ("用的时候：照片里是茶箪笥", show("ChaTansu"), (0, 66)),
              ("猎杀中：只剩墙角，没有容器", show("Hunt"), (0, 66)),
              ("黑暗里（茶箪笥）：照片微微发亮", show("ChaTansu", dark=True), (0, 66)),
              ("背面：支脚和墨写的「郁子」", show("Idle", flip=True), (0, 66))]
    # views turned so the glass mirrors none of the review softboxes
    corner = Vector((FR_SW / 2 + 0.010, -(FR_SH / 2 + 0.010), 0.010))
    return dict(parts=[body], glass=[glass, photo], detail=(corner, 0.032), detail_view=(35, 40),
                views=[(30, 55), (205, 25)], states=states, uv_weight={"src_frame_board": 0.5}, uv_fix=frame_uv)


def frame_uv(parts):
    """The moulding unrolled, one island per side: u along the side, v the arc length round the profile (the loop
    closes with a seam at the bead's inner wall). Smart Project made thin rings of the faces that point the same
    way on all four sides and filled 12 % of the atlas."""
    ob = parts[0]
    me = ob.data
    uv = me.uv_layers["bake"].data
    names = [s.material.name if s.material else "" for s in ob.material_slots]
    mould = {"src_frame_gilt", "src_frame_wood_x", "src_frame_wood_y", "src_frame_raw"}
    prof = frame_profile()
    n = len(prof)
    s = [0.0]
    for k in range(1, n):
        s.append(s[-1] + math.dist(prof[k - 1][:2], prof[k][:2]))
    total = s[-1] + math.dist(prof[-1][:2], prof[0][:2])
    cnt = 0
    for p in me.polygons:
        if names[p.material_index] not in mould:
            continue
        c = p.center
        if abs(c.y) - FR_SH / 2 > abs(c.x) - FR_SW / 2:
            side = "top" if c.y > 0 else "bottom"
        else:
            side = "right" if c.x > 0 else "left"
        ks = []
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            d = abs(co.x) - FR_SW / 2
            ks.append(min(range(n), key=lambda k: (prof[k][0] - d) ** 2 + (prof[k][1] - co.z) ** 2))
        wrap = (n - 1) in ks and 0 in ks
        for li, k in zip(p.loop_indices, ks):
            co = me.vertices[me.loops[li].vertex_index].co
            u = {"top": co.x, "bottom": -co.x, "left": co.y, "right": -co.y}[side]
            uv[li].uv = (u, total if (wrap and k == 0) else s[k])
        cnt += 1
    print(f"  {ob.name}: moulding unrolled, {cnt} faces, profile {total * 1000:.1f} mm round")


# ============================================================================ item: 電池 (电池), two 単1 cells
BT_R = 0.0171              # 単1 (D): 34.2 mm across, 61.5 mm long with the nub


def mat_battery():
    """Lithographed steel jacket, an invented design with no text: faded red body, a cream band with a black rule
    toward the positive end; bare tin-plate on both ends and wherever the print has rubbed off. t runs along each
    cell from its flat negative end to its nub (the two cells lie head to tail)."""
    M = Mat("src_battery")
    o = M.tc("Object")
    x, y, _z = M.xyz(o)
    t = M.mul(y, M.math("SIGN", x))
    _nx, ny, _nz = M.xyz(M.tc("Normal"))
    end = M.rng(M.math("ABSOLUTE", ny), 0.35, 0.7)
    red = M.mix(srgb(0.36, 0.085, 0.065), srgb(0.33, 0.15, 0.115), M.rng(M.noise(o, 18.0, 3, 0.5), 0.3, 0.8))
    col = M.mix(red, srgb(0.70, 0.64, 0.50), M.rng(t, 0.0192, 0.0198))
    rule = M.mul(M.rng(t, 0.0175, 0.0178), M.rng(t, 0.0188, 0.0185))
    col = M.mix(col, srgb(0.06, 0.05, 0.045), rule)
    col = M.mix(col, srgb(0.33, 0.29, 0.24), M.mul(M.rng(M.noise(o, 22.0, 4, 0.6), 0.45, 0.8), 0.35))  # grime
    rub = M.rng(M.add(edge_wear(M, 0.0010), M.mul(M.noise(o, 160.0, 5, 0.6), 0.5)), 0.70, 0.93)
    tin = M.mix(srgb(0.80, 0.79, 0.76), srgb(0.58, 0.56, 0.52), M.rng(M.noise(o, 60.0, 4, 0.6), 0.4, 0.8))
    # the nub's side faces sideways like the jacket, but it is bare metal: everything within 6 mm of the axis
    _x, _y, z = M.xyz(o)
    r = M.vmath("LENGTH", M.vec(M.math("SUBTRACT", M.math("ABSOLUTE", x), BT_R), 0.0, M.math("SUBTRACT", z, BT_R)))
    bare = M.math("MAXIMUM", M.math("MAXIMUM", end, M.rng(r, 0.0064, 0.0058)), M.mul(rub, 0.8))
    base = M.mix(col, tin, bare)
    rust = M.mul(M.rng(M.noise(o, 120.0, 5, 0.65), 0.68, 0.80), end)
    rc = M.img(ext("rust_coarse_01", "diff"), M.scaled(1.0 / 0.10), box=0.3).outputs["Color"]
    base = M.mix(base, rc, M.mul(rust, 0.7))
    base, dirt = cavity_dirt(M, base, 0.003, 0.7, srgb(0.08, 0.07, 0.05))
    rough = M.lerp(M.lerp(0.36, 0.40, bare), 0.85, rust)
    # dull tin, not a mirror: a fully metallic end only mirrors the dark room and reads brown
    metal = M.mul(M.lerp(0.0, 0.8, bare), M.math("SUBTRACT", 1.0, M.math("MAXIMUM", rust, M.mul(dirt, 0.5))))
    return M.out(base, rough, metal, M.bump(M.add(M.mul(rust, 0.5), M.mul(rub, -0.2)), 0.3, 0.0002))


def mat_battery_band():
    """Kraft paper band round the pair, a red double rule printed along both edges."""
    M = Mat("src_battery_band")
    col = M.img(ext("paper_aged", "diff"), M.scaled(1.0 / 0.2), box=0.25).outputs["Color"]
    kraft = srgb(0.55, 0.40, 0.25)
    base = M.mix(M.mix(col, kraft, 1.0, "MULTIPLY"), kraft, 0.35)
    _x, y, _z = M.xyz(M.tc("Object"))
    ay = M.math("ABSOLUTE", y)

    def line(c, half):
        return M.rng(M.math("ABSOLUTE", M.math("SUBTRACT", ay, c)), half, half * 0.5)

    rule = M.math("MAXIMUM", line(0.0101, 0.00045), line(0.0110, 0.00022))
    base = M.mix(base, srgb(0.52, 0.11, 0.08), M.mul(rule, 0.85))
    o = M.tc("Object")
    base = M.mix(base, srgb(0.30, 0.22, 0.14), M.mul(M.rng(M.noise(o, 30.0, 4, 0.6), 0.5, 0.8), 0.4))
    base, _d = cavity_dirt(M, base, 0.002, 0.4, srgb(0.20, 0.15, 0.10))
    return M.out(base, 0.86, 0.0, M.bump(M.add(M.mul(M.bw(col), 0.6), M.mul(M.noise(o, 900.0, 3, 0.6), 0.4)),
                                          0.12, 0.0003))


def build_batteries():
    mats = {"cell": mat_battery(), "band": mat_battery_band()}
    mb = MB()
    R = BT_R
    L = 0.0615
    prof = [(0.0, 0.0005), (0.0135, 0.0005), (0.0160, 0.0), (0.0171, 0.0013), (0.0171, 0.0587), (0.0160, 0.0600),
            (0.0130, 0.0600), (0.0120, 0.0596), (0.0052, 0.0598), (0.0049, 0.0613), (0.0, 0.0615)]
    prof = [(r, y - L / 2) for r, y in prof]
    for sx in (1, -1):          # side by side, head to tail
        M = Matrix.Translation((sx * R, 0.0, R)) @ (Matrix.Identity(4) if sx > 0 else Matrix.Rotation(math.pi, 4, 'Z'))
        mb.lathe(prof, 22, "cell", M=M)
    # the paper band round the middle: outer face and its two edges (the inside lies on the cells)
    w, ro, ri, na = 0.025, R + 0.0004, R + 0.0001, 10

    def stadium(r):
        pts = [(R + r * math.cos(-math.pi / 2 + math.pi * k / na), R + r * math.sin(-math.pi / 2 + math.pi * k / na))
               for k in range(na + 1)]
        return pts + [(-R + r * math.cos(math.pi / 2 + math.pi * k / na), R + r * math.sin(math.pi / 2 + math.pi * k / na))
                      for k in range(na + 1)]

    so, si = stadium(ro), stadium(ri)
    n = len(so)
    O0 = mb.verts([(x, -w / 2, z) for x, z in so])
    O1 = mb.verts([(x, w / 2, z) for x, z in so])
    I0 = mb.verts([(x, -w / 2, z) for x, z in si])
    I1 = mb.verts([(x, w / 2, z) for x, z in si])
    band = []
    for k in range(n):
        k2 = (k + 1) % n
        band.append((mb.face([O0[k], O0[k2], O1[k2], O1[k]], "band"), None))
        band.append((mb.face([O0[k], O0[k2], I0[k2], I0[k]], "band"), Vector((0.0, -1.0, 0.0))))
        band.append((mb.face([O1[k], O1[k2], I1[k2], I1[k]], "band"), Vector((0.0, 1.0, 0.0))))
    for f, out in band:         # face every piece outward (the edges along -Y / +Y)
        f.normal_update()
        if out is None:
            c = f.calc_center_median()
            out = c - Vector((max(-R, min(R, c.x)), c.y, R))
        if f.normal.dot(out) < 0.0:
            f.normal_flip()
    ob = mb.to_object("Item_Batteries", mats, sharp_deg=40.0)
    return dict(parts=[ob], detail=(Vector((-R, -L / 2, R)), 0.024), detail_view=(-25, 28))


ITEMS.update({
    "Item_PhotoFrame": (build_photo_frame, 2048, 0.01),
    "Item_Batteries": (build_batteries, 512, 0.01),
})
