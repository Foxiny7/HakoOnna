"""The game's app icon in every size Unity's Player Settings take, cut from the 2D cel picture of 郁子
(icon_face.py renders the passes, icon_cel.py paints Source~/Icon/ikuko_cel.png and notes where her face is).

    python ui_icon.py                    writes Assets/_Art/UI/Icon/GameIcon_<size>.png
    python ui_icon.py --sheet <out.png>  the same icons on one review sheet: large, then every size on dark and light

Each size is cut on its own: the large ones show her face between both hands, 64 and 48 come in to the face and the
nearest fingers, 32 and 16 are the face alone with more contrast, so the pale face and the two eyes still read.
The tile has rounded corners; outside them it is transparent.
"""
import json
import os
import sys

import cv2
import numpy as np

ART = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
SOURCE = os.path.join(ART, "Source~", "Icon", "ikuko_cel.png")
OUT = os.path.join(ART, "UI", "Icon")
SIZES = (1024, 512, 256, 128, 64, 48, 32, 16)
# window = side of the square cut, as a part of the picture; shift = its centre below the middle of her face
CUTS = ((128, dict(window=0.80, shift=0.092, corner=0.15, punch=0.0)),
        (48, dict(window=0.52, shift=0.030, corner=0.15, punch=0.25)),
        (0, dict(window=0.34, shift=0.012, corner=0.13, punch=0.60)))


def cut_for(size):
    return next(c for least, c in CUTS if size >= least)


def icon(size, pic=None, box=None):
    if pic is None:
        pic = cv2.imread(SOURCE, cv2.IMREAD_COLOR).astype(np.float32) / 255.0
        with open(os.path.splitext(SOURCE)[0] + ".json", encoding="utf-8") as f:
            box = json.load(f)["face_box"]
    c = cut_for(size)
    n = pic.shape[0]
    cx, cy = (box[0] + box[2]) / 2 * n, ((box[1] + box[3]) / 2 + c["shift"]) * n
    half = c["window"] * n / 2
    cx, cy = min(max(cx, half), n - half), min(max(cy, half), n - half)
    x0, y0 = int(round(cx - half)), int(round(cy - half))
    side = int(round(2 * half))
    tile = cv2.resize(pic[y0:y0 + side, x0:x0 + side], (size, size), interpolation=cv2.INTER_AREA)
    p = c["punch"]
    if p:                                   # small sizes: a steeper curve and a little sharpening
        tile = np.clip(tile + (tile - cv2.GaussianBlur(tile, (0, 0), 0.8)) * p, 0, 1)
        lum = tile.mean(axis=2, keepdims=True)
        curve = lum * lum * (3 - 2 * lum)
        tile = np.clip(tile * (1 - p * 0.7) + tile * (curve / np.maximum(lum, 1e-3)) * p * 0.7, 0, 1)
        tile = np.clip(lum + (tile - lum) * (1 + 0.35 * p), 0, 1)
    big = 4
    mask = np.zeros((size * big, size * big), np.uint8)
    r = int(c["corner"] * size * big)
    cv2.rectangle(mask, (r, 0), (size * big - r - 1, size * big - 1), 255, -1)
    cv2.rectangle(mask, (0, r), (size * big - 1, size * big - r - 1), 255, -1)
    for px, py in ((r, r), (size * big - r - 1, r), (r, size * big - r - 1), (size * big - r - 1, size * big - r - 1)):
        cv2.circle(mask, (px, py), r, 255, -1, cv2.LINE_AA)
    alpha = cv2.resize(mask, (size, size), interpolation=cv2.INTER_AREA)
    return np.dstack([(tile * 255 + 0.5).astype(np.uint8), alpha])        # BGRA


def over(sheet, tile, x, y):
    a = tile[..., 3:].astype(np.float32) / 255.0
    h, w = tile.shape[:2]
    sheet[y:y + h, x:x + w] = (sheet[y:y + h, x:x + w] * (1 - a) + tile[..., :3] * a).astype(np.uint8)


def sheet(path):
    icons = {s: icon(s) for s in SIZES}
    out = np.full((640, 1500, 3), (26, 24, 24), np.uint8)
    over(out, icons[512], 24, 24)
    x0 = 572
    for ground, y in (((32, 32, 32), 24), ((243, 243, 243), 190)):
        cv2.rectangle(out, (x0, y), (1476, y + 146), ground, -1)
        x = x0 + 14
        for s in (128, 64, 48, 32, 16):
            over(out, icons[s], x, y + 9 + (128 - s) // 2)
            x += s + 26
    x = x0
    for s, scale in ((48, 4), (32, 6), (16, 12)):
        blown = cv2.resize(icons[s], (s * scale, s * scale), interpolation=cv2.INTER_NEAREST)
        over(out, blown, x, 360)
        x += s * scale + 24
    cv2.imwrite(path, out)
    print(path)


def main():
    if "--sheet" in sys.argv:
        sheet(sys.argv[sys.argv.index("--sheet") + 1])
        return
    os.makedirs(OUT, exist_ok=True)
    for s in SIZES:
        cv2.imwrite(os.path.join(OUT, "GameIcon_%d.png" % s), icon(s))
    print("wrote", len(SIZES), "icons to", OUT)


if __name__ == "__main__":
    main()
