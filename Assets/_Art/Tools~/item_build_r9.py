"""Ninth batch (2026-12-03): the diary notebook opened, for the reading view only. The closed Item_Diary_Notebook is
what lies in containers and in the hand; while the player reads (R), the hands show this one instead (the user,
2026-12-03: "日记的话，也要做一个手持视角"; reading the closed cover showed no pages).

Not run on its own: item_build.py exec()s this file after the other batches and shares that module's globals.

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <root> Item_Diary_NotebookOpen

Same cloth, pages and page size as build_notebook (15 x 21 cm a page, 四つ目綴じ on the spine); the drawing is
item_tex.py notebook_spread. Lies open on its back, pages up (+Z), the top of the pages toward +Y, the gutter on
X = 0, origin at the gutter's foot. A stab-bound book does not open flat: the two halves rise 8 degrees from the
gutter and the pages dip into it.
"""


def build_notebook_open():
    W, H = 0.150, 0.210                     # one page, as the closed notebook
    mats = {"cover": mat_indigo_cover(2 * W, H), "pages": mat_pages(),
            "spread": mat_paper("src_spread", "paper_aged", srgb(0.88, 0.84, 0.74), decal="notebook_spread.png",
                                tile=0.25, yellow=0.35)}
    mb = MB()
    th = math.radians(8.0)
    c, s = math.cos(th), math.sin(th)
    tc = 0.0009                             # cover board

    def half(side, x, y, z):
        """Point of one half (side +1 right, -1 left): x from the gutter outward, z up from the cover's underside."""
        return (side * (x * c - z * s), y, x * s + z * c)

    for side, block, wave in ((1, 0.0060, 0.0), (-1, 0.0042, 1.3)):
        # the cover board under this half (its cloth shows as a thin margin round the pages)
        def cover(u, v, side=side):
            x = (u if side > 0 else 1.0 - u) * (W - 0.0004) + 0.0004
            return half(side, x, (v - 0.5) * H, tc / 2)

        mb.sheet(4, 6, cover, tc, "cover", front_uv=False, back_uv=False)

        # the page block: front = the open page (with the drawing), back and edges = page edges
        x0, x1, h2 = 0.0012, W - 0.0025, H / 2 - 0.0015

        def page(u, v, side=side, block=block, wave=wave):
            t = u if side > 0 else 1.0 - u              # 0 at the gutter, 1 at the fore-edge
            x = x0 + t * (x1 - x0)
            y = (v - 0.5) * 2 * h2
            dip = (block * 0.75) * (1.0 - smooth01(x / 0.028))    # pinched by the binding
            curl = 0.0022 * smooth01((t - 0.80) / 0.20) * (0.6 + 0.4 * v)
            ripple = 0.0004 * math.sin(t * 9.0 + wave) * math.sin(v * math.pi)
            return half(side, x, y, tc + block / 2 - dip + curl + ripple)

        def uv(u, v, side=side):
            return (0.5 + 0.5 * u, v) if side > 0 else (0.5 * u, v)

        mb.sheet(16, 12, page, block, "spread", back_uv=False, uvfun=uv, back_mat="pages", rim_mat="pages")
    ob = mb.to_object("Item_Diary_NotebookOpen", mats, sharp_deg=60.0)
    # the open pages are all that is seen up close; the cover's underside never is
    return dict(parts=[ob], detail=(Vector((0.06, 0.04, 0.012)), 0.07), detail_view=(-15, 55),
                uv_weight={"src_spread": 2.5, "src_cover": 0.35})


ITEMS.update({
    "Item_Diary_NotebookOpen": (build_notebook_open, 2048, 0.01),
})
