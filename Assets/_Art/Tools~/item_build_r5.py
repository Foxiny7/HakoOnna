"""Sixth batch of item models (2026-12-01, Docs/HakoOnna_Originality_Rework.md 7.10): the map, 宅子的平面图,
a hand-drawn 間取圖 of the house on one sheet of old paper that was kept folded in four.

Not run on its own: item_build.py exec()s this file after item_build_r4.py and shares that module's globals.

  blender -b --factory-startup --python-exit-code 1 --python item_build.py -- <root> Map

The drawing is item_tex.py map_plan (the generator's own room rectangles). Art bible 5.1: no digits, no brands.
The map is never held in hand and takes no slot (7.10): the model is only seen in a container and as the icon.
It lies face up; the top of the drawing is +Y in the build frame, Unity +Z after export.
"""


def build_map():
    mats = {"face": mat_paper("src_map_face", "paper_aged", srgb(0.80, 0.72, 0.56), decal="map_plan.png",
                              tile=0.25, yellow=0.45, rough=0.88),
            "back": mat_paper("src_map_back", "paper_aged", srgb(0.74, 0.66, 0.50), tile=0.25, yellow=0.5, rough=0.9)}
    mb = MB()
    W, H = 0.210, 0.150

    def surf(u, v):
        """Opened out after years folded in four: the two creases stand up as low ridges, the four panels sag
        between them, and two opposite corners still curl up."""
        x, y = (u - 0.5) * W, (v - 0.5) * H
        cu, cv = abs(u - 0.5) * 2.0, abs(v - 0.5) * 2.0          # 0 on a crease, 1 at the edge
        ridge = 0.0040 * (1.0 - smooth01(cu / 0.22)) + 0.0030 * (1.0 - smooth01(cv / 0.26))
        sag = 0.0010 * math.sin(math.pi * cu) * math.sin(math.pi * cv)
        curl = 0.0075 * smooth01((u - 0.80) / 0.20) * smooth01((v - 0.72) / 0.28)
        curl += 0.0050 * smooth01((0.16 - u) / 0.16) * smooth01((0.22 - v) / 0.22)
        return (x, y, 0.0004 + ridge + sag + curl)

    mb.sheet(16, 12, surf, 0.0004, "face", back_uv=False, back_mat="back", rim_mat="back")
    ob = mb.to_object("Item_Map", mats, sharp_deg=60.0)
    return dict(parts=[ob], detail=(Vector((0.055, 0.045, 0.004)), 0.045), detail_view=(-20, 50))


ITEMS.update({
    "Item_Map": (build_map, 2048, 0.01),
})
