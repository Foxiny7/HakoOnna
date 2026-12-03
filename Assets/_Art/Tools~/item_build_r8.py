"""Eighth batch of item models (2026-12-02, Docs/HakoOnna_Originality_Rework.md 7.15): 狐狗狸的纸, the sheet the club
used for こっくりさん with the five members' names on it, and the coin that slides to a name.

Not run on its own: item_build.py exec()s this file after the other batches and shares that module's globals.

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <root> Kokkuri

The drawing is item_tex.py kokkuri_sheet. Art bible 5.1: no digits (a real sheet has them; this one does not), and
the coin is a plain worn copper disc with a square hole, no value on it.
Parts: Item_Kokkuri (the sheet, baked atlas) and Coin (same atlas, its own object so the game can slide it to a name:
it rests at the torii; the five boxes' centres are 54 mm apart along X, 27 mm below the sheet's middle).
"""


def build_kokkuri():
    mats = {"face": mat_paper("src_kokkuri_face", "paper_white", srgb(0.86, 0.83, 0.74), decal="kokkuri_sheet.png",
                              tile=0.25, yellow=0.3, rough=0.88),
            "back": mat_paper("src_kokkuri_back", "paper_white", srgb(0.84, 0.81, 0.72), tile=0.25, yellow=0.35, rough=0.9),
            "coin": mat_brass()}
    mb = MB()
    W, H = 0.260, 0.180

    def surf(u, v):
        """Notebook paper folded once across and carried in a pocket: one low crease, the right half lifting a little."""
        x, y = (u - 0.5) * W, (v - 0.5) * H
        cu = abs(u - 0.5) * 2.0
        ridge = 0.0030 * (1.0 - smooth01(cu / 0.2))
        lift = 0.0040 * smooth01((u - 0.78) / 0.22) * (0.4 + 0.6 * v)
        return (x, y, 0.0003 + ridge + lift + 0.0006 * math.sin(math.pi * u) * math.sin(math.pi * v))

    mb.sheet(16, 10, surf, 0.0003, "face", back_uv=False, back_mat="back", rim_mat="back")
    sheet = mb.to_object("Item_Kokkuri", mats, sharp_deg=60.0)
    # the coin: a worn copper disc with a square hole, lying on the torii
    mc = MB()
    outer = ring_pts(28, 0.0118)
    hole = [(0.0030 * math.cos(a) / max(abs(math.cos(a)), abs(math.sin(a))), 0.0030 * math.sin(a) / max(abs(math.cos(a)), abs(math.sin(a))))
            for a in [2 * math.pi * k / 28 for k in range(28)]]
    F = mc.annulus(outer, hole, 0.0, 0.0014, "coin")
    mc.bevel(F, 0.0003, 1)
    coin = mc.to_object("Coin", mats, sharp_deg=40.0)
    coin.location = Vector((0.0, 0.058, 0.0036))
    return dict(parts=[sheet, coin], detail=(Vector((0.0, 0.05, 0.004)), 0.05), detail_view=(-20, 48))


ITEMS.update({
    "Item_Kokkuri": (build_kokkuri, 2048, 0.01),
})
