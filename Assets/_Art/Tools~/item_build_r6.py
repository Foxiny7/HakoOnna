"""Seventh batch of item models (2026-12-01, Docs/HakoOnna_DevPlan_V1.4.md 3.2, art batch 2): the three everyday
keys. 普通钥匙 (opens any locked container), 房间钥匙 (a locked room's door), 室外钥匙 (the glass doors to the garden).

Not run on its own: item_build.py exec()s this file after item_build_r5.py and shares that module's globals.

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <root> BoxKey RoomKey GardenKey

V1.4 3.2: keys must be easy to find. An old iron key blown up to about 14 cm on a pale wooden tag of 3.5 x 9 cm,
27 cm from tip to tag end; they lie flat along +Y (Unity +Z), the bit at +Y. Told apart at a glance three ways:
the word brushed on the tag (箱 / 部屋 / 庭, item_tex.py key_tags), the metal and the shape of the bow.
  Box    blackened iron, round bow, NO tag (the user, 2026-12-01: only the special keys carry one): 16.8 cm alone
  Room   old brass, square bow with rounded corners, a red band painted across the tag's end
  Garden rusted iron, lozenge bow, a green band
The glint (3.2) is made in Unity, not in the mesh.
"""


def mat_key_tag(name, decal, band=None):
    M = Mat(name)
    x, y, z = M.xyz(M.tc("Object"))
    vec = M.vec(M.add(y, 0.35), M.add(x, 0.501), z)        # grain along the tag, inside one clean board
    col = M.img(os.path.join(DL, "ph", "hinoki_planks", "hinoki_planks_diff_1k.jpg"), vec).outputs["Color"]
    o = M.tc("Object")
    base = M.mix(col, srgb(0.62, 0.55, 0.43), 0.5)         # paler than the gate key's: it has to show on dark wood
    base = M.mix(base, srgb(0.36, 0.30, 0.23), M.mul(M.rng(M.geo("Pointiness"), 0.51, 0.6), 0.7))
    base = M.mix(base, srgb(0.44, 0.38, 0.30), M.mul(M.rng(M.noise(o, 30.0, 4, 0.6), 0.5, 0.75), 0.5))
    rough = 0.82
    if band is not None:
        # a band of old paint across the far end, worn thin where fingers took hold of it
        bm = M.mul(M.rng(y, -0.1270, -0.1262), M.rng(y, -0.1120, -0.1128))
        worn = M.rng(M.noise(o, 90.0, 5, 0.65), 0.42, 0.66)
        base = M.mix(base, band, M.mul(bm, M.math("SUBTRACT", 1.0, M.mul(worn, 0.7))))
    base, _d = cavity_dirt(M, base, 0.003, 0.5, srgb(0.25, 0.20, 0.15))
    base, ink = M.decal(decal, base)
    return M.out(base, M.lerp(rough, 0.6, ink), 0.0, M.bump(M.bw(col), 0.3, 0.0004))


def _key(model, metal, decal, bow, band=None, bit=None):
    mats = {"iron": metal}
    if decal is not None:
        mats.update({"tag": mat_key_tag("src_tag_" + model, decal, band),
                     "twine": mat_fibre("src_twine", srgb(0.62, 0.52, 0.37), srgb(0.36, 0.29, 0.20))})
    mb = MB()
    s = 1.4
    zc = 0.0048 * s
    if bow == "round":
        outer, inner = ring_pts(28, 0.0150 * s, 0.0175 * s), ring_pts(28, 0.0090 * s, 0.0110 * s)
    elif bow == "square":
        outer, inner = poly_ring(rounded_rect(0.0320 * s, 0.0340 * s, 0.0085 * s, 4), 32, (0.0, 0.0), 0.0100 * s)
    else:   # lozenge
        loz = [(0.0, -0.0185 * s), (0.0170 * s, 0.0), (0.0, 0.0185 * s), (-0.0170 * s, 0.0)]
        outer, inner = poly_ring(loz, 32, (0.0, 0.0), 0.0085 * s)
    F = mb.annulus(outer, inner, zc - 0.0025 * s, zc + 0.0025 * s, "iron")
    mb.bevel(F, 0.0008 * s, 1)
    prof = [(0.0, 0.0150), (0.0040, 0.0150), (0.0046, 0.0168), (0.0048, 0.0190), (0.0043, 0.0212),
            (0.0040, 0.0232), (0.0047, 0.0248), (0.0047, 0.0266), (0.0040, 0.0282), (0.0040, 0.1000),
            (0.0035, 0.1016), (0.0, 0.1022)]
    mb.lathe([(r * s, y * s) for r, y in prof], 16, "iron", M=Matrix.Translation((0.0, 0.0, zc)))
    bit = bit or [(0.0030, 0.0830), (0.0175, 0.0830), (0.0175, 0.0870), (0.0135, 0.0870), (0.0135, 0.0895),
                  (0.0175, 0.0895), (0.0175, 0.0935), (0.0110, 0.0935), (0.0110, 0.0952), (0.0175, 0.0952),
                  (0.0175, 0.0995), (0.0030, 0.0995)]
    F = mb.prism(ccw([(x * s, y * s) for x, y in bit]), zc - 0.0015 * s, zc + 0.0015 * s, "iron")
    mb.bevel(F, 0.0004 * s, 1)
    if decal is None:
        # the ordinary key has no tag (the user, 2026-12-01: only the special keys carry one): the key alone
        ob = mb.to_object(model, mats, sharp_deg=65.0)
        return dict(parts=[ob], detail=(Vector((0.0, 0.0, 0.006)), 0.05))
    # the tag: 3.5 x 9 cm, the hole near its top, the word brushed down it
    rect = [(-0.0175, -0.1280), (0.0175, -0.1280), (0.0175, -0.0380), (-0.0175, -0.0380)]
    outer, inner = poly_ring(rect, 44, (0.0, -0.0460), 0.0024)
    mb.annulus(outer, inner, 0.0, 0.004, "tag")
    tagf = [f for f in mb.bm.faces if f.material_index == mb.mi("tag")]
    mb.bevel(tagf, 0.0007, 1)
    tagf = [f for f in mb.bm.faces if f.material_index == mb.mi("tag")]
    mb.decal(tagf, (-0.0175, -0.1280, 0.0), (1, 0, 0), (0, 1, 0), 0.035, 0.090, facing=(0, 0, 1))
    # hemp twine: one loop hooked over the bow's rim, along the table and into the tag hole
    half = [(0.0025, -0.0080, 0.0045), (0.0030, -0.0112, 0.0084), (0.0032, -0.0145, 0.0090),
            (0.0035, -0.0186, 0.0066), (0.0040, -0.0215, 0.0021), (0.0046, -0.0300, 0.0012),
            (0.0040, -0.0400, 0.0012), (0.0030, -0.0465, 0.0045), (0.0020, -0.0515, 0.0055),
            (0.0012, -0.0542, 0.0032)]

    def over(p):    # the gate key's loop, stretched over the bigger bow and shortened to the nearer tag hole
        x, y, z = p
        if y >= -0.0215:
            return (x, y * s, z * s if z > 0.003 else z + 0.0012)
        return (x, -0.0301 + (y + 0.0215) * 0.4955, z)

    loop = [over(p) for p in half] + [(0.0, -0.0468, 0.0020)] + [over((-x, y, z)) for x, y, z in reversed(half)] + \
           [(0.0, -0.0101, 0.0053)]
    mb.sweep(catmull(loop, 4, closed=True), 0.0012, 6, "twine", closed=True)
    ob = mb.to_object(model, mats, sharp_deg=65.0)
    return dict(parts=[ob], detail=(Vector((0.0, -0.07, 0.004)), 0.06))


def build_box_key():
    return _key("Item_BoxKey", mat_old_iron("src_boxkey_iron"), None, "round")


def build_room_key():
    # a longer ward cut: two teeth and a deep slot
    bit = [(0.0030, 0.0800), (0.0185, 0.0800), (0.0185, 0.0850), (0.0100, 0.0850), (0.0100, 0.0905),
           (0.0185, 0.0905), (0.0185, 0.0995), (0.0030, 0.0995)]
    return _key("Item_RoomKey", mat_brass(), "tag_room.png", "square", band=srgb(0.50, 0.11, 0.08), bit=bit)


def build_garden_key():
    bit = [(0.0030, 0.0845), (0.0165, 0.0845), (0.0165, 0.0900), (0.0195, 0.0900), (0.0195, 0.0940),
           (0.0120, 0.0940), (0.0120, 0.0962), (0.0195, 0.0962), (0.0195, 0.0995), (0.0030, 0.0995)]
    return _key("Item_GardenKey", mat_heavy_rust("src_gardenkey_rust", tile=0.12), "tag_garden.png", "lozenge",
                band=srgb(0.16, 0.30, 0.20), bit=bit)


ITEMS.update({
    "Item_BoxKey": (build_box_key, 1024, 0.01),
    "Item_RoomKey": (build_room_key, 1024, 0.01),
    "Item_GardenKey": (build_garden_key, 1024, 0.01),
})
