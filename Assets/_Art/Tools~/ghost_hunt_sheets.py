"""Contact sheets for ghost_hunt.py renders.

python -I ghost_hunt_sheets.py <render_dir> <out_prefix>
  <out_prefix>_<Clip>.jpg   the clip's sampled frames: front three-quarter view over side view (and, for the hold,
                            what the held explorer sees)
"""
import json
import os
import sys

from PIL import Image, ImageDraw, ImageFont


def font():
    try:
        return ImageFont.truetype("C:/Windows/Fonts/consola.ttf", 13)
    except Exception:
        return ImageFont.load_default()


def main():
    d, prefix = sys.argv[1], sys.argv[2]
    rep = json.load(open(os.path.join(d, "hunt_report.json"), encoding="utf-8"))
    f = font()
    for name, r in rep.items():
        shots = r["shots"]
        tags = [t for t in ("front", "side", "pov") if os.path.exists(os.path.join(d, "%s_0_%s.png" % (name, t)))]
        if not tags:
            continue
        cell = 360
        widths = {"front": cell, "side": cell, "pov": int(cell * 854 / 480)}
        W = max(sum(widths[t] for _ in shots) for t in tags)
        im = Image.new("RGB", (W, 20 + cell * len(tags)), (20, 20, 22))
        dr = ImageDraw.Draw(im)
        for row, t in enumerate(tags):
            x = 0
            for i in range(len(shots)):
                p = os.path.join(d, "%s_%d_%s.png" % (name, i, t))
                if os.path.exists(p):
                    im.paste(Image.open(p).convert("RGB").resize((widths[t], cell), Image.LANCZOS), (x, 20 + row * cell))
                x += widths[t]
        extra = " | mouth to their face %.2f -> %.2f m" % (r["eyes_to_face_0"], r["eyes_to_face_%d" % (r["keys"] - 1)]) \
            if "eyes_to_face_0" in r else ""
        dr.text((6, 3), "%s | %.2f s%s | frames %s%s" % (name, r["seconds"], " loop" if r["loop"] else "", shots, extra),
                fill=(230, 230, 230), font=f)
        out = "%s_%s.jpg" % (prefix, name)
        im.save(out, quality=88)
        print("sheet", out, im.size)


if __name__ == "__main__":
    main()
