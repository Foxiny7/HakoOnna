"""Paints the passes icon_face.py renders into the 2D cel picture of 郁子 for the app icon: each part in its own
calmed colours, two tones of light, a thin back-light rim, ink lines found from depth, normals and part borders.

    python icon_cel.py <pass dir> <out.png> [--size 2048] [--debug <sheet.jpg>]

Writes <out>.json beside the picture: her face's box in the picture (0..1), which ui_icon.py crops around.

Colours (2026-12-03, the user: "配色要和原来的图片一样", the first render they picked): the flat dark grey ground
#323232, her texture's own colours (pale skin, the red smeared round the eyes, the dusty red kimono) under a cold
light, grey shadows, black hair with a cold grey sheen. No tinted ground, no coloured shadows, no glow.

Sizes below are in pixels of a 1024 picture and scale with the passes.
"""
import json
import os
import sys

import cv2
import numpy as np

GROUND = (0.196, 0.196, 0.196)
LIGHT = (0.95, 0.975, 1.0)            # the cold key, on what it reaches
SKIN_SHADE = (0.60, 0.635, 0.69)      # multiplies in the shadow tone
CLOTH_SHADE = (0.64, 0.64, 0.69)
HAIR_LIT, HAIR_DARK = (0.150, 0.165, 0.190), (0.034, 0.037, 0.044)
INK, INK_HAIR = (0.060, 0.048, 0.056), (0.0, 0.0, 0.0)
RIM, RIM_GAIN = (0.72, 0.82, 1.0), 0.50
TONE = {"skin": 0.30, "cloth": 0.34, "hair": 0.62}     # light above this is the lit tone
NEAR_DIM = 0.16                       # how much what reaches out past her face is held back, so the face leads


def read(folder, name):
    im = cv2.imread(os.path.join(folder, "reach_%s.png" % name), cv2.IMREAD_UNCHANGED).astype(np.float32) / 65535.0
    return np.ascontiguousarray(im[..., 2::-1]), np.ascontiguousarray(im[..., 3])


def step(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def blur(im, sigma):
    return cv2.GaussianBlur(im, (0, 0), sigma)


def disc(r):
    r = max(1, int(round(r)))
    return cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * r + 1, 2 * r + 1))


def col(c):
    return np.array(c, dtype=np.float32)


def paint(folder, debug=None):
    alb, a = read(folder, "albedo")
    light = read(folder, "light")[0][..., 0]
    back = read(folder, "rim")[0][..., 0]
    nrm = read(folder, "normal")[0] * 2.0 - 1.0
    depth = read(folder, "depth")[0][..., 0]
    reg = read(folder, "region")[0]
    h, w = a.shape
    k = w / 1024.0
    inside = a > 0.5
    depth = np.where(inside, depth, 1.0)

    # ---- parts
    r, g, b = (reg[..., i] > 0.5 for i in range(3))
    mouth, eyes = inside & r & g & ~b, inside & g & b & ~r
    hair, hands, face = inside & b & ~g, inside & g & ~r & ~b, inside & r & ~g & ~b
    rest = inside & ~(mouth | eyes | hair | hands | face)
    alb8 = (np.clip(alb, 0, 1) * 255).astype(np.uint8)
    hsv = cv2.cvtColor(cv2.medianBlur(alb8, 2 * int(4 * k) + 1), cv2.COLOR_RGB2HSV)
    red = ((hsv[..., 0] < 14) | (hsv[..., 0] > 166)) & (hsv[..., 1] > 100) & (hsv[..., 2] < 180)
    cloth = cv2.morphologyEx((rest & red).astype(np.uint8), cv2.MORPH_OPEN, disc(3 * k))
    cloth = cv2.morphologyEx(cloth, cv2.MORPH_CLOSE, disc(5 * k))
    cloth = (cv2.medianBlur(cloth * 255, 2 * int(6 * k) + 1) > 127) & rest      # the painted hem of the collar is ragged
    count, comp, stats, _ = cv2.connectedComponentsWithStats((rest & ~cloth).astype(np.uint8), connectivity=8)
    fleck = np.isin(comp, 1 + np.flatnonzero(stats[1:, cv2.CC_STAT_AREA] < 300 * k * k))     # a pale fleck in the weave is not skin
    cloth = cloth | fleck
    body_skin = rest & ~cloth
    label = np.zeros((h, w), np.uint8)
    for i, m in enumerate((face, hands, body_skin, cloth, hair, eyes, mouth), 1):
        label[m] = i
    d_face = float(np.median(depth[face])) if face.any() else 0.5

    # ---- each part's own colours, calmed
    pale = face & (hsv[..., 1] < 45) & (hsv[..., 2] > 150)
    skin = np.percentile(alb[pale], 75, axis=0).astype(np.float32) if pale.sum() > 100 else col((0.86, 0.83, 0.84))
    soft = cv2.bilateralFilter(alb, 0, 0.08, 5 * k)
    soft = cv2.bilateralFilter(soft, 0, 0.06, 5 * k)
    wide = blur(alb, 10 * k)
    calm = cv2.medianBlur(alb8, 2 * int(7 * k) + 1).astype(np.float32) / 255.0
    calm = cv2.bilateralFilter(calm, 0, 0.10, 6 * k)              # the kimono's weave quietened, its colour and bands kept
    base = np.zeros_like(alb)
    base[face] = soft[face]
    base[body_skin] = (skin * 0.5 + soft * 0.5)[body_skin]
    limbs = hands | (body_skin & (depth < d_face - 0.02))
    base[limbs] = (skin * 0.8 + wide * 0.2)[limbs]                # hands and forearms: no veins
    base[cloth] = (calm * 0.7 + soft * 0.3)[cloth]
    base[fleck] = calm[fleck]
    base[eyes] = soft[eyes]
    base[mouth] = alb[mouth]

    # ---- two tones
    lb = blur(light, 1.3 * k)

    def tone(name, tidy):
        """Lit / shadow as clean shapes: slivers of either thinner than `tidy` are dropped, as a painter would."""
        m = (lb > TONE[name]).astype(np.uint8)
        if tidy:
            m = cv2.morphologyEx(m, cv2.MORPH_CLOSE, disc(tidy * k))
            m = cv2.morphologyEx(m, cv2.MORPH_OPEN, disc(tidy * k))
        return step(0.25, 0.75, blur(m.astype(np.float32), 0.8 * k))

    lit_skin = np.where(limbs, tone("skin", 4.5), tone("skin", 2.5))[..., None]     # the hands in broader shapes
    lit_cloth, lit_hair = tone("cloth", 6.0)[..., None], tone("hair", 0)[..., None]
    out = np.zeros_like(alb)
    skinlike = face | hands | body_skin | mouth
    shade = lit_skin * col(LIGHT) + (1 - lit_skin) * col(SKIN_SHADE)
    out[skinlike] = (base * shade)[skinlike]
    out[eyes] = (base * (0.80 + 0.20 * shade))[eyes]              # the pale eyes keep most of their light
    out[cloth] = (base * (lit_cloth * col(LIGHT) + (1 - lit_cloth) * col(CLOTH_SHADE)))[cloth]
    out[hair] = (lit_hair * col(HAIR_LIT) + (1 - lit_hair) * col(HAIR_DARK))[hair]
    near = step(0.03, 0.20, d_face - depth)[..., None] * NEAR_DIM
    out = out * (1 - near) + out * col((0.62, 0.64, 0.68)) * near

    # ---- edges
    kernel3 = np.ones((3, 3), np.uint8)
    sil = cv2.morphologyEx(inside.astype(np.uint8), cv2.MORPH_GRADIENT, kernel3) > 0
    lap = np.abs(cv2.Laplacian(depth, cv2.CV_32F, ksize=3))
    jump = (lap > 0.0035) & cv2.dilate(inside.astype(np.uint8), kernel3).astype(bool)
    o = max(1, int(round(1.5 * k)))
    bend = np.zeros((h, w), np.float32)
    for dy, dx in ((0, o), (o, 0)):
        d = 1.0 - (nrm * np.roll(nrm, (dy, dx), axis=(0, 1))).sum(axis=2)
        bend = np.maximum(bend, d)
    crease = (bend > 0.30) & inside & ~hair
    parts = np.where(label == 2, 3, label)                        # no line where a hand becomes its arm
    border = (cv2.morphologyEx(parts, cv2.MORPH_GRADIENT, kernel3) > 0) & inside
    edge = (sil | jump | crease | border).astype(np.uint8)
    count, comp, stats, _ = cv2.connectedComponentsWithStats(edge, connectivity=8)
    specks = np.flatnonzero(stats[:, cv2.CC_STAT_AREA] < 45 * k * k)          # a pinch in the mesh is not a line
    edge[np.isin(comp, specks)] = 0
    thin = cv2.dilate(edge, disc(0.9 * k))
    thick = cv2.dilate(edge, disc(1.7 * k))
    nearer = step(0.04, 0.16, d_face - cv2.erode(depth, disc(3 * k)))
    ink = thin * (1 - nearer) + thick * nearer
    ink = step(0.30, 0.70, blur(ink.astype(np.float32), 0.6 * k))

    # ---- rim light: only a band along the edges that face the back light
    dist = cv2.distanceTransform(1 - ((sil | jump) & (edge > 0)).astype(np.uint8), cv2.DIST_L2, 5)   # the specks dropped above cast no rim
    rim = step(0.20, 0.28, blur(back, 1.0 * k)) * step(9 * k, 5 * k, dist) * inside
    rim = rim * np.where(cloth, 0.25, 1.0)
    out = 1 - (1 - out) * (1 - col(RIM) * RIM_GAIN * rim[..., None])

    alpha = cv2.erode(a, kernel3)[..., None]
    pic = col(GROUND) * (1 - alpha) + out * alpha
    line = np.where(cv2.dilate(hair.astype(np.uint8), disc(2 * k)).astype(bool)[..., None], col(INK_HAIR), col(INK))
    pic = np.clip(pic * (1 - ink[..., None]) + line * ink[..., None], 0, 1)
    if debug:
        palette = col([(0, 0, 0), (1, .8, .8), (.6, 1, .6), (1, 1, .5), (.8, .1, .2), (.2, .2, .8), (0, 1, 1), (1, 0, 1)])
        tiles = [palette[label], np.repeat(lb[..., None], 3, 2), np.repeat(ink[..., None], 3, 2), pic]
        tiles = [cv2.resize(np.clip(t_, 0, 1), (768, 768), interpolation=cv2.INTER_AREA) for t_ in tiles]
        cv2.imwrite(debug, (np.hstack(tiles)[..., ::-1] * 255).astype(np.uint8), [cv2.IMWRITE_JPEG_QUALITY, 90])
    ys, xs = np.nonzero(face) if face.any() else (np.array([h * 0.4, h * 0.5]), np.array([w * 0.45, w * 0.55]))
    box = [float(xs.min()) / w, float(ys.min()) / h, float(xs.max()) / w, float(ys.max()) / h]
    return pic, box


def main():
    argv = sys.argv[1:]
    size = int(argv[argv.index("--size") + 1]) if "--size" in argv else 2048
    debug = argv[argv.index("--debug") + 1] if "--debug" in argv else None
    pic, box = paint(argv[0], debug)
    with open(os.path.splitext(argv[1])[0] + ".json", "w", encoding="utf-8") as f:
        json.dump({"face_box": [round(v, 4) for v in box]}, f)        # where her face is, for ui_icon.py's crops
    if pic.shape[0] != size:
        pic = cv2.resize(pic, (size, size), interpolation=cv2.INTER_AREA if size < pic.shape[0] else cv2.INTER_CUBIC)
    cv2.imwrite(argv[1], (np.clip(pic, 0, 1)[..., ::-1] * 255 + 0.5).astype(np.uint8))
    print(argv[1], pic.shape)


if __name__ == "__main__":
    main()
