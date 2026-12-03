"""Seventh batch of item models (2026-12-01, Docs/HakoOnna_Originality_Rework.md 7.12 / 7.13):
捕兽夹 (a set leg-hold trap, 虎挟み), 胶卷 (a 35 mm film cartridge) and 直樹的车钥匙 (a 1990s car key on a ring).
美穂的相机 is the menu's Camera_Film model, not built here.

Not run on its own: item_build.py exec()s this file after the other batches and shares that module's globals.

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <root> Trap Film CarKey

Art bible 5.1: no digits, no brands. The film jacket is an invented plain design (no maker's colours), the key
head and the fob carry no badge.
"""

_UP = Matrix.Rotation(math.pi / 2, 4, 'X')                 # lathe axis (Y) -> world Z
_SIDE = Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1)))    # prism (x, y, z) -> world (Y, Z, X)


# ============================================================================ item: 虎挟み (捕兽夹), set open
def build_trap(sprung=False):
    """sprung: the jaws have snapped shut and stand up together, the pan is down, the dog thrown clear
    (Item_TrapSprung, what is left on the floor after it caught someone: it works once, rework 7.12)."""
    mats = {"iron": mat_heavy_rust("src_trap_rust", tile=0.16), "jaw": mat_old_iron("src_trap_jaw", tile=0.12, black=0.35)}
    mb = MB()
    R0, R1, T = 0.078, 0.090, 0.004           # jaws: flat bar 12 x 4 mm bent to a half ring
    zj = 0.016                                # the open jaws lie level, this high
    n = 14
    for sx in (1, -1):
        # each jaw turns about the hinge line (the Y axis at jaw height): flat when set, 84 degrees up when sprung
        J = Matrix.Identity(4)
        if sprung:
            J = (Matrix.Translation((0.0, 0.0, zj + T / 2)) @ Matrix.Rotation(math.radians(-84.0 * sx), 4, 'Y')
                 @ Matrix.Translation((0.0, 0.0, -zj - T / 2)))
        outer = [(sx * R1 * math.cos(a), R1 * math.sin(a)) for a in
                 [-math.pi / 2 + math.pi * k / n for k in range(n + 1)]]
        inner = [(sx * R0 * math.cos(a), R0 * math.sin(a)) for a in
                 [math.pi / 2 - math.pi * k / n for k in range(n + 1)]]
        F = mb.prism(ccw(outer + inner), zj, zj + T, "jaw", M=J)
        mb.bevel(F, 0.0006, 1)
        for k in range(1, n, 2):              # teeth along the inner edge, pointing up while the trap is set
            a = -math.pi / 2 + math.pi * k / n
            r = R0 + 0.004
            mb.lathe([(0.0040, 0.0), (0.0026, 0.006), (0.0, 0.011)], 6, "jaw",
                     M=J @ Matrix.Translation((sx * r * math.cos(a), r * math.sin(a), zj + T)) @ _UP)
    # base: a flat bar under the hinge line, a cross bar under the pan
    for poly in (rounded_rect(0.026, 0.215, 0.004, 2), rounded_rect(0.150, 0.020, 0.004, 2)):
        mb.bevel(mb.prism(poly, 0.0, 0.004, "iron"), 0.0006, 1)
    for sy in (1, -1):                        # hinge posts, the jaw ends sit in them
        mb.bevel(mb.prism(rounded_rect(0.030, 0.006, 0.001, 1, cy=sy * 0.097), 0.004, zj + T + 0.006, "iron"), 0.0005, 1)
        mb.sweep([(-0.019, sy * 0.090, zj + T / 2), (0.019, sy * 0.090, zj + T / 2)], 0.0028, 8, "iron", cap=(True, True))
    # the pan on its post, and the dog that holds one jaw down
    mb.lathe([(0.0, 0.0), (0.034, 0.0), (0.036, 0.0015), (0.034, 0.003), (0.0, 0.003)], 20, "iron",
             M=Matrix.Translation((0.0, 0.0, zj - (0.009 if sprung else 0.002))) @ _UP)
    mb.lathe([(0.0045, 0.0), (0.0045, zj - (0.013 if sprung else 0.006))], 8, "iron", M=Matrix.Translation((0.0, 0.0, 0.004)) @ _UP)
    if sprung:      # the dog lies thrown back on the floor
        mb.bevel(mb.prism(rounded_rect(0.064, 0.009, 0.002, 1, cx=0.130), 0.0, 0.0025, "iron"), 0.0004, 1)
    else:
        mb.bevel(mb.prism(rounded_rect(0.064, 0.009, 0.002, 1, cx=0.062), zj + T, zj + T + 0.0025, "iron"), 0.0004, 1)
    mb.bevel(mb.prism(rounded_rect(0.006, 0.012, 0.001, 1, cx=0.096), 0.004, zj + T + 0.0025, "iron"), 0.0004, 1)
    # the long leaf spring: a V of spring steel, its eye round the hinge post (it has risen up the jaws when sprung)
    up = 0.030 if sprung else 0.0
    for poly in ([(0.100, 0.004), (0.215, 0.004), (0.215, 0.0068), (0.100, 0.0068)],
                 [(0.104, 0.0235 + up), (0.212, 0.0068), (0.215, 0.0094), (0.104, 0.0263 + up)]):
        mb.bevel(mb.prism(poly, -0.012, 0.012, "jaw", M=_SIDE), 0.0005, 1)
    mb.sweep([(-0.012, 0.2155, 0.0068), (0.012, 0.2155, 0.0068)], 0.0030, 8, "jaw", cap=(True, True))
    # the anchor ring at the other end
    F = mb.annulus(ring_pts(18, 0.016, cy=-0.119), ring_pts(18, 0.0105, cy=-0.119), 0.0, 0.004, "iron")
    mb.bevel(F, 0.0006, 1)
    ob = mb.to_object("Item_TrapSprung" if sprung else "Item_Trap", mats, sharp_deg=50.0)
    # the user, 2026-12-03: half as big again (jaws 27 cm across, 53 cm end to end); the rust keeps its size per metre
    ob.data.transform(Matrix.Scale(TRAP_SCALE, 4))
    ob.data.update()
    return dict(parts=[ob], detail=(Vector((0.05, 0.03, 0.02)) * TRAP_SCALE, 0.07 * TRAP_SCALE), detail_view=(-35, 32))


TRAP_SCALE = 1.5


# ============================================================================ item: フィルム (胶卷), 35 mm cartridge
def mat_film_jacket():
    """Printed tin jacket, an invented design: dull grey-blue with one cream band, no text, rubbed at the ends."""
    M = Mat("src_film_jacket")
    o = M.tc("Object")
    _x, y, _z = M.xyz(o)
    col = M.mix(srgb(0.20, 0.27, 0.33), srgb(0.72, 0.67, 0.55), M.mul(M.rng(y, -0.0075, -0.0069), M.rng(y, -0.0015, -0.0021)))
    col = M.mix(col, srgb(0.30, 0.28, 0.24), M.mul(M.rng(M.noise(o, 40.0, 4, 0.6), 0.45, 0.8), 0.35))
    rub = M.rng(M.add(edge_wear(M, 0.0008), M.mul(M.noise(o, 200.0, 5, 0.6), 0.45)), 0.72, 0.93)
    base = M.mix(col, srgb(0.70, 0.69, 0.66), M.mul(rub, 0.8))
    base, _d = cavity_dirt(M, base, 0.002, 0.6, srgb(0.08, 0.07, 0.05))
    return M.out(base, M.lerp(0.42, 0.34, rub), M.mul(rub, 0.7), M.bump(M.noise(o, 300.0, 3, 0.6), 0.1, 0.0002))


def mat_film_strip():
    """The leader: grey-brown undeveloped film, the emulsion side dull."""
    M = Mat("src_film_strip")
    o = M.tc("Object")
    base = M.mix(srgb(0.16, 0.12, 0.10), srgb(0.24, 0.19, 0.16), M.rng(M.noise(o, 60.0, 3, 0.5), 0.3, 0.8))
    return M.out(base, 0.36, 0.0, M.bump(M.noise(o, 500.0, 2, 0.5), 0.05, 0.0001))


def build_film():
    mats = {"jacket": mat_film_jacket(), "cap": mat_chrome(), "black": mat_black_plastic(), "film": mat_film_strip()}
    mb = MB()
    R, L = 0.0125, 0.0440
    C = Matrix.Translation((0.0, 0.0, R))
    mb.lathe([(R, -L / 2 + 0.003), (R, L / 2 - 0.003)], 24, "jacket", M=C)
    for s in (1, -1):                         # crimped end caps
        prof = [(R, 0.0), (R + 0.0006, 0.0003), (R + 0.0006, 0.0030), (R - 0.0010, 0.0036), (0.0058, 0.0036), (0.0058, 0.0030)]
        prof = [(r, s * (L / 2 - 0.003 + y)) for r, y in prof]
        mb.lathe(prof if s > 0 else prof[::-1], 24, "cap", M=C)
    # the spool: a knob on one end, a flush hub on the other
    mb.lathe([(0.0058, -L / 2 - 0.0002), (0.0, -L / 2 - 0.0002)][::-1] + [], 14, "black", M=C)
    mb.lathe([(0.0058, L / 2 + 0.0002), (0.0050, L / 2 + 0.0040), (0.0, L / 2 + 0.0040)], 14, "black", M=C)
    # the light-trap lip along the jacket, the leader coming out of it and lying on the floor
    lip = [(R - 0.0010, 0.0), (R + 0.0100, 0.0), (R + 0.0100, 0.0030), (R - 0.0030, 0.0030)]
    mb.bevel(mb.prism(lip, -L / 2 + 0.0035, L / 2 - 0.0035, "jacket",
                      M=Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))), 0.0004, 1)
    W = 0.0350

    def leader(u, v):
        x = R + 0.0095 + u * 0.060
        z = 0.0015 * (1.0 - smooth01(u / 0.25)) + 0.0003 + 0.0030 * smooth01((u - 0.7) / 0.3) ** 2
        half = W / 2 if u < 0.55 else W / 2 - (W * 0.26) * smooth01((u - 0.55) / 0.2)     # the cut tongue
        return (x, -W / 2 + v * (W / 2 + half), z)

    mb.sheet(12, 3, leader, 0.00016, "film", front_uv=False, back_uv=False)
    ob = mb.to_object("Item_Film", mats, sharp_deg=45.0)
    return dict(parts=[ob], detail=(Vector((0.0, L / 2, R)), 0.02), detail_view=(-30, 30))


# ============================================================================ item: 車の鍵 (直樹的车钥匙)
def mat_fob_leather():
    M = Mat("src_fob_leather")
    o = M.tc("Object")
    base = M.mix(srgb(0.20, 0.10, 0.055), srgb(0.31, 0.17, 0.09), M.rng(M.noise(o, 35.0, 4, 0.6), 0.3, 0.8))
    worn = M.rng(M.add(edge_wear(M, 0.0012), M.mul(M.noise(o, 120.0, 4, 0.6), 0.4)), 0.65, 0.9)
    base = M.mix(base, srgb(0.46, 0.30, 0.18), M.mul(worn, 0.7))
    base, _d = cavity_dirt(M, base, 0.002, 0.5, srgb(0.07, 0.05, 0.04))
    return M.out(base, M.lerp(0.55, 0.42, worn), 0.0, M.bump(M.voronoi(o, 900.0), 0.25, 0.0003))


def build_car_key():
    mats = {"steel": mat_chrome(), "head": mat_black_plastic(), "fob": mat_fob_leather()}
    mb = MB()
    zc = 0.0035                                # the key lies flat, its blade this high (the head is thicker)
    # blade: 46 mm, cuts along both edges like a double-sided car key, a groove would be texture only
    cuts = [(0.000, 0.0040), (0.030, 0.0040), (0.032, 0.0031), (0.035, 0.0036), (0.038, 0.0026), (0.041, 0.0034),
            (0.044, 0.0024), (0.047, 0.0031), (0.050, 0.0022), (0.053, 0.0016), (0.056, 0.0)]
    blade = [(x, y) for y, x in cuts] + [(-x, y) for y, x in reversed(cuts[:-1])]
    mb.bevel(mb.prism(ccw(blade), zc - 0.0011, zc + 0.0011, "steel"), 0.0003, 1)
    # head: black moulded plastic, a slot for the ring
    head = rounded_rect(0.030, 0.027, 0.007, 4, cy=-0.0115)
    outer, inner = poly_ring(head, 36, (0.0, -0.0185), 0.0032)
    F = mb.annulus(outer, inner, 0.0, 0.0070, "head")
    mb.bevel(F, 0.0012, 2)
    # split ring through the head, a leather fob on it
    ring = [(0.0125 * math.cos(a), -0.0300 + 0.0125 * math.sin(a), 0.0038 + 0.0030 * math.sin(a)) for a in
            [2 * math.pi * k / 28 for k in range(28)]]
    mb.sweep(ring, 0.0009, 6, "steel", closed=True)
    fob = rounded_rect(0.024, 0.052, 0.008, 4, cx=0.004, cy=-0.064)
    outer, inner = poly_ring(fob, 36, (0.004, -0.0445), 0.0026)
    F = mb.annulus(outer, inner, 0.0, 0.0032, "fob")
    mb.bevel(F, 0.0007, 1)
    ob = mb.to_object("Item_CarKey", mats, sharp_deg=50.0)
    return dict(parts=[ob], detail=(Vector((0.0, 0.01, 0.004)), 0.035), detail_view=(-25, 40))


ITEMS.update({
    "Item_Trap": (build_trap, 2048, 0.02),
    "Item_TrapSprung": (lambda: build_trap(True), 2048, 0.02),
    "Item_Film": (build_film, 512, 0.01),
    "Item_CarKey": (build_car_key, 1024, 0.01),
})
