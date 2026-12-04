"""Source textures for the key items (2026-11-24): ink, stencil, paper faces.
Run with the system Python (PIL + numpy):  python -I item_tex.py <project root>
Writes RGBA PNGs into Assets/_Art/Source~/Items/tex/ (Blender bakes them into each item's atlas).

Rule from the art bible 5.1: nothing on a model may be readable as a clue. All "handwriting" is
pseudo-glyphs (random brush strokes laid out in vertical columns); the only real words are the key
tag's 表門 and the gasoline can's ガソリン / 火気厳禁.
"""
import math, os, random, sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = sys.argv[1]
OUT = os.path.join(ROOT, "Assets", "_Art", "Source~", "Items", "tex")
os.makedirs(OUT, exist_ok=True)
FONTS = r"C:\Windows\Fonts"
KAITI = os.path.join(FONTS, "STKAITI.TTF")
GOTHIC_B = os.path.join(FONTS, "YuGothB.ttc")


def noise(w, h, scale, seed, octaves=4):
    """Value noise in 0..1, tileable enough for masks."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        cw, ch = max(2, int(w / scale * 2 ** o)), max(2, int(h / scale * 2 ** o))
        g = rng.random((ch, cw)).astype(np.float32)
        img = Image.fromarray((g * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
        acc += np.asarray(img, np.float32) / 255 * amp
        tot += amp
        amp *= 0.5
    return acc / tot


def stamp_line(draw, pts, w0, w1, rng, ink=255, jitter=0.0):
    """Brush stroke: stamps discs along a polyline, width w0 -> w1 with a little pressure noise."""
    segs = []
    for a, b in zip(pts, pts[1:]):
        segs.append((a, b, math.dist(a, b)))
    total = sum(s[2] for s in segs) or 1.0
    run = 0.0
    for a, b, d in segs:
        n = max(2, int(d / 0.6))
        for i in range(n):
            t = i / n
            x = a[0] + (b[0] - a[0]) * t + rng.uniform(-jitter, jitter)
            y = a[1] + (b[1] - a[1]) * t + rng.uniform(-jitter, jitter)
            f = (run + d * t) / total
            r = max(0.35, (w0 + (w1 - w0) * f) * (0.85 + 0.3 * rng.random()) / 2)
            draw.ellipse((x - r, y - r, x + r, y + r), fill=ink)
        run += d


def pseudo_glyph(draw, cx, cy, s, rng, w, ink=255, jitter=0.0):
    """One fake character: 3-8 brush strokes inside an s x s cell. Never a real character."""
    strokes = rng.randint(3, 8)
    for _ in range(strokes):
        kind = rng.choice("hhvvlrdkk")
        x0 = cx + rng.uniform(-0.42, 0.42) * s
        y0 = cy + rng.uniform(-0.42, 0.42) * s
        L = rng.uniform(0.25, 0.75) * s
        if kind == "h":
            pts = [(x0 - L / 2, y0 + rng.uniform(-.03, .03) * s), (x0 + L / 2, y0 - rng.uniform(0, .06) * s)]
            stamp_line(draw, pts, w * 1.1, w * 0.8, rng, ink, jitter)
        elif kind == "v":
            pts = [(x0, y0 - L / 2), (x0 + rng.uniform(-.04, .04) * s, y0 + L / 2)]
            stamp_line(draw, pts, w * 1.2, w * 0.5, rng, ink, jitter)
        elif kind == "l":  # left-falling sweep
            pts = [(x0, y0 - L / 2), (x0 - L * .15, y0), (x0 - L * .45, y0 + L / 2)]
            stamp_line(draw, pts, w * 1.1, w * 0.25, rng, ink, jitter)
        elif kind == "r":  # right-falling sweep
            pts = [(x0 - L * .3, y0 - L / 3), (x0 + L * .1, y0 + L * .1), (x0 + L * .45, y0 + L / 2.2)]
            stamp_line(draw, pts, w * 0.6, w * 1.3, rng, ink, jitter)
        elif kind == "d":  # dot
            stamp_line(draw, [(x0, y0), (x0 + w * .8, y0 + w * 1.1)], w * 1.3, w * 0.7, rng, ink, jitter)
        else:  # hooked turn
            pts = [(x0 - L / 2, y0 - L / 3), (x0 + L / 2, y0 - L / 3), (x0 + L / 2 - w, y0 + L / 2),
                   (x0 + L / 2 - w * 2.5, y0 + L / 2 - w * 1.5)]
            stamp_line(draw, pts, w, w * 0.5, rng, ink, jitter)


def columns(draw, box, cell, rng, w, ink=255, chars=(4, 14), jitter=0.0, gap=1.25, ragged=True):
    """Vertical columns of pseudo-glyphs, right to left, inside box (x0, y0, x1, y1)."""
    x0, y0, x1, y1 = box
    x = x1 - cell * 0.6
    while x > x0 + cell * 0.4:
        n = rng.randint(*chars) if ragged else int((y1 - y0) / cell)
        y = y0 + cell * 0.6
        for _ in range(n):
            if y > y1 - cell * 0.5:
                break
            pseudo_glyph(draw, x + rng.uniform(-.05, .05) * cell, y, cell * rng.uniform(.8, 1.0), rng, w, ink, jitter)
            y += cell * rng.uniform(0.95, 1.15)
        x -= cell * gap


def ink_finish(alpha, seed, blur=0.7, bleed=0.0, fade=0.0):
    """Soft edges, uneven ink load, optional bleed into paper fibres and overall fading."""
    a = alpha.filter(ImageFilter.GaussianBlur(blur))
    arr = np.asarray(a, np.float32) / 255
    if bleed:
        halo = np.asarray(alpha.filter(ImageFilter.GaussianBlur(blur * 4)), np.float32) / 255
        arr = np.maximum(arr, halo * bleed)
    w, h = alpha.size
    load = 0.75 + 0.25 * noise(w, h, 24, seed)
    grain = 0.85 + 0.15 * noise(w, h, 3, seed + 1, 2)
    arr = arr * load * grain * (1 - fade * noise(w, h, 60, seed + 2, 3))
    return Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8))


def rgba(color, alpha):
    img = Image.new("RGBA", alpha.size, color + (0,))
    img.putalpha(alpha)
    return img


def save(img, name):
    p = os.path.join(OUT, name)
    img.save(p)
    print("wrote", name, img.size)


# ---------------------------------------------------------------- key tag: 表門
def tag_ink():
    W, H = 384, 896                      # tag 3 x 7 cm
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    font = ImageFont.truetype(KAITI, 300)
    for i, ch in enumerate("表門"):
        bb = d.textbbox((0, 0), ch, font=font)
        cw, chh = bb[2] - bb[0], bb[3] - bb[1]
        d.text(((W - cw) / 2 - bb[0], 190 + i * 330 - bb[1]), ch, font=font, fill=255)
    a = a.rotate(1.5, resample=Image.BICUBIC)
    save(rgba((18, 14, 12), ink_finish(a, 11, blur=1.2, bleed=0.18, fade=0.35)), "tag_hyomon.png")


# ---------------------------------------------------------------- key tags (V1.4 3.2, 2026-12-01): 箱 / 部屋 / 庭
def key_tags():
    """The three everyday keys' wooden tags, 3.5 x 9 cm, brushed with what the key opens (real words, like 表門:
    they name the kind of key, they are no clue)."""
    W, H = 448, 1152
    for name, text, size, top, step, seed in (("tag_box.png", "箱", 330, 420, 0, 21),
                                              ("tag_room.png", "部屋", 300, 330, 340, 22),
                                              ("tag_garden.png", "庭", 330, 420, 0, 23)):
        a = Image.new("L", (W, H), 0)
        d = ImageDraw.Draw(a)
        font = ImageFont.truetype(KAITI, size)
        for i, ch in enumerate(text):
            bb = d.textbbox((0, 0), ch, font=font)
            d.text(((W - (bb[2] - bb[0])) / 2 - bb[0], top + i * step - bb[1]), ch, font=font, fill=255)
        a = a.rotate(1.5 if seed % 2 else -2.0, resample=Image.BICUBIC)
        save(rgba((18, 14, 12), ink_finish(a, seed, blur=1.2, bleed=0.18, fade=0.35)), name)


# ---------------------------------------------------------------- gasoline can stencil
def can_stencil():
    W, H = 1600, 900
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    big = ImageFont.truetype(GOTHIC_B, 300, index=0)
    small = ImageFont.truetype(GOTHIC_B, 190, index=0)
    for text, font, y in (("ガソリン", big, 90), ("火気厳禁", small, 540)):
        bb = d.textbbox((0, 0), text, font=font)
        d.text(((W - (bb[2] - bb[0])) / 2 - bb[0], y - bb[1]), text, font=font, fill=255)
    arr = np.asarray(a.filter(ImageFilter.GaussianBlur(1.6)), np.float32) / 255
    wear = noise(W, H, 40, 21)
    chips = noise(W, H, 9, 22, 3)
    keep = np.clip((wear - 0.30) * 3.0, 0, 1) * np.clip((chips - 0.28) * 4.0, 0, 1)
    arr = arr * (0.25 + 0.75 * keep) * (0.8 + 0.2 * noise(W, H, 4, 23, 2))
    save(rgba((226, 219, 200), Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8))), "can_stencil.png")


# ---------------------------------------------------------------- ofuda (talisman paper on the weakness chain)
def ofuda():
    W, H = 352, 1024                     # 6.5 x 19 cm
    rng = random.Random(31)
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    # big top glyph group, then one central column of large fake characters
    pseudo_glyph(d, W / 2, 120, 150, rng, 13)
    for i in range(6):
        pseudo_glyph(d, W / 2 + rng.uniform(-6, 6), 290 + i * 112, 104, rng, 11)
    ink = rgba((16, 12, 10), ink_finish(a, 32, blur=1.0, bleed=0.15, fade=0.25))
    # two vermilion seals
    s = Image.new("L", (W, H), 0)
    sd = ImageDraw.Draw(s)
    for cx, cy, size in ((W / 2, 200, 120), (W / 2 + 4, 860, 96)):
        sd.rectangle((cx - size / 2, cy - size / 2, cx + size / 2, cy + size / 2), fill=255)
        hole = Image.new("L", (W, H), 0)
        hd = ImageDraw.Draw(hole)
        columns(hd, (cx - size / 2 + 10, cy - size / 2 + 8, cx + size / 2 - 10, cy + size / 2 - 8), size * .42,
                rng, 6, chars=(2, 2), ragged=False, gap=1.05)
        s = Image.fromarray(np.minimum(np.asarray(s), 255 - np.asarray(hole)))
        sd = ImageDraw.Draw(s)
    seal = rgba((170, 40, 28), ink_finish(s, 33, blur=0.9, fade=0.55))
    out = Image.alpha_composite(seal, ink)
    save(out, "ofuda_ink.png")


# ---------------------------------------------------------------- diary: notebook title slip
def notebook_title():
    W, H = 192, 640                      # slip 3 x 10 cm
    rng = random.Random(41)
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    for i in range(4):
        pseudo_glyph(d, W / 2, 90 + i * 140, 120, rng, 9)
    save(rgba((20, 16, 14), ink_finish(a, 42, blur=0.9, bleed=0.12, fade=0.3)), "notebook_title.png")


# ---------------------------------------------------------------- diary: envelope + letter
def envelope_front():
    W, H = 512, 1003                     # 12 x 23.5 cm
    rng = random.Random(51)
    layers = []
    # empty postal-code boxes (printed vermilion), seven of them: never filled with digits
    p = Image.new("L", (W, H), 0)
    pd = ImageDraw.Draw(p)
    for i in range(7):
        x = 150 + i * 44 + (8 if i > 2 else 0)
        pd.rectangle((x, 40, x + 34, 88), outline=255, width=3)
    layers.append(rgba((196, 70, 48), ink_finish(p, 52, blur=0.6, fade=0.5)))
    # faded stamp + postmark ring with no legible marks
    st = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sd = ImageDraw.Draw(st)
    sd.rectangle((24, 30, 122, 150), fill=(122, 146, 120, 150))
    for k in range(0, 98, 9):
        for y in (30, 150):
            sd.ellipse((24 + k - 3, y - 3, 24 + k + 3, y + 3), fill=(0, 0, 0, 0))
    layers.append(st)
    ring = Image.new("L", (W, H), 0)
    rd = ImageDraw.Draw(ring)
    rd.ellipse((60, 70, 190, 200), outline=255, width=4)
    rd.line((40, 135, 210, 132), fill=255, width=3)
    layers.append(rgba((30, 28, 34), ink_finish(ring, 53, blur=1.0, fade=0.6)))
    # address: two brush columns
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    columns(d, (150, 170, 400, 960), 72, rng, 6.5, chars=(7, 11))
    layers.append(rgba((18, 14, 12), ink_finish(a, 54, blur=0.9, bleed=0.12, fade=0.25)))
    out = layers[0]
    for l in layers[1:]:
        out = Image.alpha_composite(out, l)
    save(out, "envelope_front.png")


def letter_paper():
    W, H = 512, 704                      # visible part of the folded letter
    rng = random.Random(61)
    lines = Image.new("L", (W, H), 0)
    ld = ImageDraw.Draw(lines)
    for x in range(30, W, 46):
        ld.line((x, 20, x, H - 20), fill=255, width=2)
    base = rgba((150, 88, 70), ink_finish(lines, 62, blur=0.5, fade=0.4))
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    x = W - 30 - 23
    while x > 40:
        y = 50
        for _ in range(rng.randint(8, 15)):
            pseudo_glyph(d, x, y, 34, rng, 3.0, jitter=0.3)
            y += 40
            if y > H - 40:
                break
        x -= 46
    save(Image.alpha_composite(base, rgba((20, 18, 26), ink_finish(a, 63, blur=0.6, fade=0.35))), "letter_paper.png")


# ---------------------------------------------------------------- diary: calendar page
def calendar_page():
    W, H = 1024, 1456                    # 26 x 37 cm
    rng = random.Random(71)
    pr = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(pr)
    red = Image.new("L", (W, H), 0)
    rd = ImageDraw.Draw(red)
    # header: a big printed block of fake glyphs (never a month number)
    for i in range(3):
        pseudo_glyph(d, 380 + i * 130, 190, 120, rng, 14)
    # grid 7 x 6
    gx0, gy0, gx1, gy1 = 60, 360, W - 60, H - 90
    cw, chh = (gx1 - gx0) / 7, (gy1 - gy0) / 6
    for i in range(8):
        d.line((gx0 + i * cw, gy0, gx0 + i * cw, gy1), fill=170, width=2)
    for j in range(7):
        d.line((gx0, gy0 + j * chh, gx1, gy0 + j * chh), fill=170, width=2)
    # a printed mark in each cell: two short blurred fake strokes, Sundays in red
    for j in range(6):
        for i in range(7):
            if (j == 0 and i < 2) or (j == 5 and i > 3):
                continue
            target = rd if i == 0 else d
            cx, cy = gx0 + i * cw + 30, gy0 + j * chh + 34
            for k in range(2):
                pseudo_glyph(target, cx + k * 22, cy, 26, rng, 4.2)
    printed = Image.alpha_composite(rgba((40, 38, 40), ink_finish(pr, 72, blur=1.6, fade=0.5)),
                                    rgba((168, 52, 44), ink_finish(red, 73, blur=1.6, fade=0.55)))
    # pencil writing across the grid (the diary text lives in the reading UI, not here)
    pc = Image.new("L", (W, H), 0)
    pd = ImageDraw.Draw(pc)
    columns(pd, (180, 420, 880, 1300), 58, rng, 2.4, chars=(6, 14), jitter=0.8)
    pencil = rgba((70, 70, 78), ink_finish(pc, 74, blur=0.5, fade=0.3))
    save(Image.alpha_composite(printed, pencil), "calendar_page.png")


# ---------------------------------------------------------------- diary: photograph
def photo_front():
    """Faded, water-damaged print: the front of a house (eaves, an open doorway) and three people standing
    in front of it, barely there. What the photo shows is [待定] in the art bible; this is the placeholder."""
    W, H = 520, 680
    rng = np.random.default_rng(81)
    dark = Image.new("L", (W, H), 0)                              # how much each area darkens the print
    d = ImageDraw.Draw(dark)
    d.polygon([(0, 0), (W, 0), (W, int(H * 0.20)), (0, int(H * 0.26))], fill=150)                   # eaves
    d.rectangle((int(W * 0.06), int(H * 0.30), int(W * 0.95), int(H * 0.74)), fill=60)               # wall
    d.rectangle((int(W * 0.38), int(H * 0.33), int(W * 0.66), int(H * 0.74)), fill=150)              # open doorway
    for x in (0.12, 0.24, 0.80, 0.90):                                                               # posts
        d.rectangle((int(W * x), int(H * 0.27), int(W * x) + 9, int(H * 0.74)), fill=110)
    d.rectangle((0, int(H * 0.74), W, H), fill=25)                                                   # yard
    for cx, top, sh, lean in ((0.30, 0.47, 0.085, -0.01), (0.50, 0.40, 0.10, 0.0), (0.69, 0.53, 0.075, 0.015)):
        x, y, s = W * cx, H * top, W * sh                         # head centre, shoulder half-width
        hr = s * 0.42
        body = [(x - s * 0.35, y + hr * 0.9), (x + s * 0.35, y + hr * 0.9), (x + s, y + hr * 1.7),
                (x + s * 0.95 + lean * W, y + hr * 5.2), (x + s * 0.55 + lean * W, H * 0.90),
                (x - s * 0.55 + lean * W, H * 0.90), (x - s * 0.95 + lean * W, y + hr * 5.2), (x - s, y + hr * 1.7)]
        d.polygon(body, fill=200)
        d.ellipse((x - hr, y - hr * 1.15, x + hr, y + hr * 1.05), fill=205)
    dark = dark.filter(ImageFilter.GaussianBlur(6))
    arr = 0.70 - np.asarray(dark, np.float32) / 255 * 0.52
    fade = noise(W, H, 50, 82)
    arr = arr * (0.78 + 0.22 * fade) + (0.75 - arr) * 0.35 * np.clip(fade - 0.6, 0, 1) * 2
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    vign = ((xx - W / 2) / (W / 2)) ** 2 + ((yy - H / 2) / (H / 2)) ** 2
    arr = arr * (1 - 0.35 * np.clip(vign - 0.4, 0, 1))
    arr = np.clip(arr + rng.normal(0, 0.03, arr.shape).astype(np.float32), 0, 1)
    sepia = np.stack([arr * 0.98 + 0.03, arr * 0.90 + 0.03, arr * 0.76 + 0.03], -1)
    rgb = np.full((H + 60, W + 60, 3), (0.86, 0.83, 0.76), np.float32)      # white border
    rgb[30:30 + H, 30:30 + W] = sepia
    Hh, Ww = rgb.shape[:2]
    stain = noise(Ww, Hh, 70, 83)
    rgb *= (1 - 0.25 * np.clip(stain - 0.55, 0, 1) * 3)[..., None]
    save(Image.fromarray((np.clip(rgb, 0, 1) * 255).astype(np.uint8)).convert("RGBA"), "photo_front.png")


def photo_back():
    W, H = 580, 740
    rng = random.Random(91)
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    columns(d, (70, 60, W - 60, H - 80), 52, rng, 3.4, chars=(5, 11))
    save(rgba((24, 22, 30), ink_finish(a, 92, blur=0.7, bleed=0.1, fade=0.3)), "photo_back.png")


# ================================================================ second batch (2026-11-28)
# ---------------------------------------------------------------- matchbox label (an invented design, no real brand)
def match_label():
    W, H = 896, 576                      # 5.6 x 3.6 cm, the box's top face
    rng = random.Random(101)
    img = Image.new("RGB", (W, H), (226, 211, 170))
    d = ImageDraw.Draw(img)
    red, navy = (168, 40, 30), (26, 30, 52)
    d.rectangle((14, 14, W - 15, H - 15), outline=red, width=10)
    d.rectangle((34, 34, W - 35, H - 35), outline=red, width=3)
    # left: a red sun with a pale flame in it
    cx, cy, r = 235, H // 2, 150
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=red)
    flame = [(cx, cy - 112), (cx + 34, cy - 50), (cx + 62, cy + 8), (cx + 56, cy + 62), (cx + 22, cy + 100),
             (cx - 22, cy + 100), (cx - 56, cy + 62), (cx - 62, cy + 8), (cx - 30, cy - 40), (cx - 6, cy - 66)]
    d.polygon(flame, fill=(236, 222, 180))
    inner = [(cx + 2, cy - 30), (cx + 26, cy + 26), (cx + 18, cy + 70), (cx - 18, cy + 70), (cx - 28, cy + 30)]
    d.polygon(inner, fill=red)
    # right: the words (generic: "safety matches")
    big = ImageFont.truetype(GOTHIC_B, 150, index=0)
    small = ImageFont.truetype(GOTHIC_B, 62, index=0)
    for text, font, y, col in (("安全燐寸", small, 92, navy), ("マッチ", big, 190, navy), ("家庭用", small, 414, red)):
        bb = d.textbbox((0, 0), text, font=font)
        d.text((640 - (bb[2] - bb[0]) / 2 - bb[0], y - bb[1]), text, font=font, fill=col)
    for x in (470, 810):                 # two small stars beside the bottom line
        pts = [(x + 20 * math.cos(math.radians(-90 + 36 * k)) * (1.0 if k % 2 == 0 else 0.42),
                445 + 20 * math.sin(math.radians(-90 + 36 * k)) * (1.0 if k % 2 == 0 else 0.42)) for k in range(10)]
        d.polygon(pts, fill=red)
    img = img.filter(ImageFilter.GaussianBlur(0.8))
    rgb = np.asarray(img, np.float32) / 255
    # cheap two-colour printing: uneven ink, slight misregistration haze, rubbed patches, yellowing
    load = 0.82 + 0.18 * noise(W, H, 30, 102)
    paper = np.array([226, 211, 170], np.float32) / 255
    rub = np.clip((noise(W, H, 50, 103) - 0.58) * 5.0, 0, 1) * 0.65
    edge = np.minimum.reduce([np.arange(W)[None, :] + 0 * np.arange(H)[:, None], (W - 1 - np.arange(W))[None, :] + 0 * np.arange(H)[:, None],
                              np.arange(H)[:, None] + 0 * np.arange(W)[None, :], (H - 1 - np.arange(H))[:, None] + 0 * np.arange(W)[None, :]])
    rub = np.maximum(rub, np.clip(1 - edge / 26.0, 0, 1) * (0.35 + 0.65 * noise(W, H, 12, 104)))
    rgb = paper + (rgb - paper) * load[..., None]
    rgb = rgb + (paper * 0.97 - rgb) * rub[..., None]
    stain = noise(W, H, 120, 105, 3)
    rgb *= (1 - 0.22 * np.clip(stain - 0.5, 0, 1) * 2.5)[..., None] * np.array([1.0, 0.975, 0.90], np.float32)
    rgb *= (0.94 + 0.06 * noise(W, H, 3, 106, 2))[..., None]
    save(Image.fromarray((np.clip(rgb, 0, 1) * 255).astype(np.uint8)).convert("RGBA"), "match_label.png")


# ---------------------------------------------------------------- walkie-talkie front panel (no brand, no digits)
def radio_front():
    W, H = 560, 1020                     # 5.6 x 10.2 cm, 0.1 mm per pixel; the top row is the antenna end
    col = Image.new("RGB", (W, H), (0, 0, 0))
    a = Image.new("L", (W, H), 0)
    dc, da = ImageDraw.Draw(col), ImageDraw.Draw(a)
    # glossy black bezel under the LCD (the LCD itself is geometry: 30 x 16 mm at y = +22 mm)
    bx, by = W // 2, 290
    dc.rounded_rectangle((bx - 172, by - 104, bx + 172, by + 104), 22, fill=(9, 9, 11))
    da.rounded_rectangle((bx - 172, by - 104, bx + 172, by + 104), 22, fill=255)
    dc.rounded_rectangle((bx - 168, by - 100, bx + 168, by + 100), 20, outline=(60, 60, 64), width=2)
    # licence class printed under the bezel (era-correct for a late-1990s Japanese licence-free set)
    f = ImageFont.truetype(GOTHIC_B, 30, index=0)
    text = "特定小電力"
    bb = dc.textbbox((0, 0), text, font=f)
    tx, ty = bx - (bb[2] - bb[0]) / 2 - bb[0], 400 - bb[1]
    dc.text((tx, ty), text, font=f, fill=(176, 176, 170))
    da.text((tx, ty), text, font=f, fill=215)
    # icons over the three buttons (buttons are geometry at y = 0 mm, row 510): down, dot, up
    for x, kind in ((140, "dn"), (280, "dot"), (420, "up")):
        y = 462
        if kind == "dot":
            dc.ellipse((x - 7, y - 7, x + 7, y + 7), fill=(176, 176, 170))
            da.ellipse((x - 7, y - 7, x + 7, y + 7), fill=215)
        else:
            s = 1 if kind == "dn" else -1
            pts = [(x - 11, y - 7 * s), (x + 11, y - 7 * s), (x, y + 8 * s)]
            dc.polygon(pts, fill=(176, 176, 170))
            da.polygon(pts, fill=215)
    # microphone hole and the speaker slots
    dc.ellipse((bx - 6, 562, bx + 6, 574), fill=(3, 3, 4))
    da.ellipse((bx - 6, 562, bx + 6, 574), fill=255)
    cy, ry, rx = 760, 170, 190
    for k in range(11):
        y = cy - 150 + k * 30
        half = rx * math.sqrt(max(0.0, 1 - ((y - cy) / ry) ** 2))
        if half < 30:
            continue
        dc.rounded_rectangle((bx - half, y - 6, bx + half, y + 6), 6, fill=(3, 3, 4))
        da.rounded_rectangle((bx - half, y - 6, bx + half, y + 6), 6, fill=255)
    a = a.filter(ImageFilter.GaussianBlur(0.7))
    arr = np.asarray(a, np.float32) / 255
    wear = np.clip((noise(W, H, 40, 111) - 0.60) * 4.0, 0, 1)        # print rubbed thin in places
    rgbf = np.asarray(col, np.float32) / 255
    lum = rgbf.mean(axis=2)
    arr = arr * (1 - 0.6 * wear * (lum > 0.3))                        # only the pale print wears, not the slots
    out = np.dstack([rgbf, np.clip(arr, 0, 1)])
    save(Image.fromarray((out * 255).astype(np.uint8), "RGBA"), "radio_front.png")


# ================================================================ fourth batch (2026-11-29)
GOTHIC_M = os.path.join(FONTS, "YuGothM.ttc")


def centre_text(d, text, font, cx, y, fill):
    bb = d.textbbox((0, 0), text, font=font)
    d.text((cx - (bb[2] - bb[0]) / 2 - bb[0], y - bb[1]), text, font=font, fill=fill)
    return bb[3] - bb[1]


def premul_feather(rgb, a, blur):
    """Blurs a patch's edge without a dark halo: premultiplied blur, then divide back."""
    A = Image.fromarray((a * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(blur))
    ab = np.asarray(A, np.float32) / 255
    ch = []
    for k in range(3):
        c = Image.fromarray(np.clip(rgb[..., k] * a * 255, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(blur))
        ch.append(np.asarray(c, np.float32) / 255)
    out = np.stack(ch, -1) / np.maximum(ab[..., None], 1e-4)
    return np.clip(out, 0, 1), ab


def age_print(rgb, seed, paper=None, rub=0.6, stain=0.22):
    """Cheap printing gone old: uneven ink, rubbed patches back to the paper, a water stain, yellowing."""
    H, W = rgb.shape[:2]
    paper = rgb.mean(axis=(0, 1)) if paper is None else np.array(paper, np.float32) / 255
    load = 0.84 + 0.16 * noise(W, H, 30, seed)
    out = paper + (rgb - paper) * load[..., None]
    r = np.clip((noise(W, H, 50, seed + 1) - 0.58) * 5.0, 0, 1) * rub
    out = out + (paper * 0.97 - out) * r[..., None]
    s = noise(W, H, 120, seed + 2, 3)
    out *= (1 - stain * np.clip(s - 0.5, 0, 1) * 2.5)[..., None] * np.array([1.0, 0.975, 0.90], np.float32)
    return np.clip(out, 0, 1)


# ---------------------------------------------------------------- metal detector: paint the brand and the numbered dials off
def md_overlay():
    """Overlay in the Poly Haven metal_detector's own UV: covers its invented brand (two side badges, the coil
    sticker, the model-name badge and line), the dial labels with their digits and the mode labels with plain
    paint taken from round each patch, keeps the serial sticker as a blank one, and reprints the panel outline and
    plain tick marks round the four knobs. No words, no digits (art bible 5.1)."""
    src = os.path.join(ROOT, "Assets", "_Art", "Import~", "PolyHaven", "metal_detector", "metal_detector_diff_1k.jpg")
    im = np.asarray(Image.open(src).convert("RGB"), np.float32) / 255
    H, W = im.shape[:2]
    rgb = np.zeros((H, W, 3), np.float32)
    a = np.zeros((H, W), np.float32)
    boxes = {"brandL": (596, 458, 642, 692), "brandR": (896, 458, 943, 692), "panel": (692, 452, 842, 588),
             "model": (716, 586, 840, 606), "badge": (702, 622, 792, 674), "coil": (444, 768, 566, 870),
             "modes": (860, 360, 990, 398), "label": (700, 323, 750, 354)}
    for i, (name, (x0, y0, x1, y1)) in enumerate(boxes.items()):
        if name == "label":
            col = np.median(im[y0 + 5:y1 - 5, x0 + 5:x1 - 5].reshape(-1, 3), axis=0)
        else:
            band = np.concatenate([im[y0 - 9:y0 - 3, x0:x1].reshape(-1, 3), im[y1 + 3:y1 + 9, x0:x1].reshape(-1, 3),
                                   im[y0:y1, x0 - 9:x0 - 3].reshape(-1, 3), im[y0:y1, x1 + 3:x1 + 9].reshape(-1, 3)])
            col = np.median(band, axis=0)
        w, h = x1 - x0, y1 - y0
        rgb[y0:y1, x0:x1] = col[None, None, :] * (0.93 + 0.14 * noise(w, h, 14, 300 + i))[..., None]
        a[y0:y1, x0:x1] = 1.0
    rgb, a = premul_feather(rgb, a, 1.6)
    ink = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(ink)
    d.rounded_rectangle((695, 455, 839, 585), 5, outline=255, width=2)
    for cx, cy in ((735, 489), (813, 489), (733, 555), (815, 557)):
        for k in range(11):
            t = math.radians(225 - 27 * k)
            r0, r1 = (24, 31) if k in (0, 5, 10) else (25, 29)
            d.line((cx + r0 * math.cos(t), cy - r0 * math.sin(t), cx + r1 * math.cos(t), cy - r1 * math.sin(t)),
                   fill=255, width=2)
    ia = np.asarray(ink.filter(ImageFilter.GaussianBlur(0.6)), np.float32) / 255 * (0.7 + 0.3 * noise(W, H, 30, 330))
    rgb = rgb * (1 - ia[..., None]) + np.array([0.84, 0.84, 0.80], np.float32) * ia[..., None]
    a = np.maximum(a, ia)
    out = np.dstack([rgb, a])
    save(Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8), "RGBA"), "md_overlay.png")


# ---------------------------------------------------------------- 気付け薬: label round the brown bottle (an invented design)
def leaf(d, cx, cy, L, ang, fill):
    pts = []
    for k in range(13):
        t = k / 12
        w = math.sin(math.pi * t) * 0.32 * L
        pts.append((t * L, w))
    pts += [(t, -w) for t, w in reversed(pts[1:-1])]
    c, s = math.cos(math.radians(ang)), math.sin(math.radians(ang))
    d.polygon([(cx + x * c - y * s, cy - (x * s + y * c)) for x, y in pts], fill=fill)


def tonic_label():
    """Label round the bottle, 85 x 38 mm, the bare paper transparent (the material's paper shows through):
    red bands, a framed 気付薬 with 家庭常備 under it and a small leaf crest, grey bars for the small print on the
    two ends. No brand, no digits."""
    W, H = 1024, 458
    rng = random.Random(601)
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    red, navy, ink = (168, 34, 28, 255), (30, 38, 72, 255), (26, 22, 20, 255)
    d.rectangle((0, 0, W, 48), fill=red)
    d.rectangle((0, H - 48, W, H), fill=red)
    d.rectangle((0, 56, W, 61), fill=navy)
    d.rectangle((0, H - 61, W, H - 56), fill=navy)
    cx = W // 2
    d.rectangle((cx - 310, 88, cx + 310, H - 88), outline=red, width=6)
    ccx, ccy, r = cx - 228, H // 2, 64                       # crest: three leaves in a ring
    d.ellipse((ccx - r, ccy - r, ccx + r, ccy + r), outline=red, width=6)
    for ang in (90, 210, 330):
        leaf(d, ccx, ccy, 50, ang, red)
    f = ImageFont.truetype(GOTHIC_B, 112, index=0)
    centre_text(d, "気付薬", f, cx + 62, 118, ink)
    centre_text(d, "家庭常備", ImageFont.truetype(GOTHIC_B, 40, index=0), cx + 62, 262, red)
    for x0 in (34, W - 226):                                   # the two ends: small print as bars, never words
        for k in range(7):
            y = 100 + k * 38
            d.rectangle((x0, y, x0 + rng.randint(118, 192), y + 10), fill=(72, 66, 60, 215))
    arr = np.asarray(img, np.float32) / 255
    rgb = age_print(arr[..., :3], 602, paper=(236, 228, 208), rub=0.2, stain=0.0)
    al = arr[..., 3] * (0.86 + 0.14 * noise(W, H, 8, 603, 2))
    al *= 1 - 0.5 * np.clip((noise(W, H, 40, 604) - 0.66) * 5.0, 0, 1)            # rubbed off in places
    save(Image.fromarray((np.dstack([rgb, al]) * 255).astype(np.uint8), "RGBA"), "tonic_label.png")


# ---------------------------------------------------------------- お守り: brocade, front | back
def omamori_cloth():
    """The amulet bag's cloth, front and back side by side (each 45 x 70 mm, 512 x 796 px): deep red brocade
    with gold 七宝 rings, the front embroidered 御守 in gold thread inside a thread frame (the generic word; no
    shrine name anywhere). Opaque: the material uses it as the base colour."""
    HW, H = 512, 796
    W = HW * 2
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    weave = 0.90 + 0.10 * ((np.sin(xx * 1.9) * np.sin(yy * 2.3)) > 0)
    ground = np.array([0.50, 0.06, 0.075], np.float32)
    rgb = ground * (0.80 + 0.35 * noise(W, H, 90, 401))[..., None] * weave[..., None]
    ring = Image.new("L", (HW, H), 0)          # one half, mirrored into the other: seamless over both side edges
    gd = ImageDraw.Draw(ring)
    r = 34
    rr = r * math.sqrt(2)
    for oy, ox in ((0, 0), (r, r)):
        for cy in range(-2 * r, H + 3 * r, 2 * r):
            for cx in range(-2 * r, HW + 3 * r, 2 * r):
                gd.ellipse((cx + ox - rr, cy + oy - rr, cx + ox + rr, cy + oy + rr), outline=255, width=4)
    ga = np.asarray(ring.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255
    ga = np.concatenate([ga, ga[:, ::-1]], axis=1)
    ga *= 0.55 + 0.45 * ((np.sin((xx + yy) * 1.4)) > -0.3)           # woven: broken into short floats
    gold = np.array([0.74, 0.56, 0.22], np.float32)
    rgb = rgb * (1 - ga[..., None] * 0.85) + gold * (ga * 0.85)[..., None] * (0.8 + 0.2 * weave)[..., None]
    # front: embroidered 御守 and a thread frame, satin stitches on the slant, a dark edge round each stroke
    emb = Image.new("L", (W, H), 0)
    ed = ImageDraw.Draw(emb)
    f = ImageFont.truetype(KAITI, 236)
    centre_text(ed, "御", f, HW / 2, 196, 255)
    centre_text(ed, "守", f, HW / 2, 452, 255)
    ed.rectangle((70, 168, HW - 70, 730), outline=255, width=7)
    e = np.asarray(emb, np.float32) / 255
    edge = np.clip(np.asarray(emb.filter(ImageFilter.GaussianBlur(4.0)), np.float32) / 255 * 1.6, 0, 1)
    rgb = rgb * (1 - 0.65 * edge[..., None] * (1 - e[..., None]))                    # shadow round the thread
    satin = 0.78 + 0.22 * np.sin((xx * 0.8 - yy * 1.1) * 1.3)
    thread = np.array([0.86, 0.68, 0.30], np.float32)
    rgb = rgb * (1 - e[..., None]) + thread * (e * satin)[..., None]
    # age: faded, darker toward the bottom and the edges where it was handled
    fadeb = np.clip((yy / H - 0.65) / 0.35, 0, 1) * 0.25
    xh = np.abs((xx % HW) / HW - 0.5) * 2
    rgb *= (1 - fadeb - 0.18 * np.clip((xh - 0.8) / 0.2, 0, 1))[..., None]
    rgb = rgb * 0.92 + 0.08 * rgb.mean(axis=2, keepdims=True)
    save(Image.fromarray((np.clip(rgb, 0, 1) * 255).astype(np.uint8)).convert("RGBA"), "omamori_cloth.png")


# ---------------------------------------------------------------- 伏角計: dial card
def dip_dial():
    """Dial card of the old dip needle, 63 mm across: ticks every 5 degrees, longer every 10, long marks and small
    triangles at level (left and right) and at 90; a fine level line. No digits."""
    S = 1024
    c = S / 2
    R = S / 2
    img = Image.new("RGB", (S, S), (224, 212, 184))
    d = ImageDraw.Draw(img)
    ink = (28, 24, 22)

    def P(r, deg):
        t = math.radians(deg)
        return c + r * math.cos(t), c - r * math.sin(t)

    d.ellipse((c - 0.94 * R, c - 0.94 * R, c + 0.94 * R, c + 0.94 * R), outline=ink, width=5)
    d.ellipse((c - 0.80 * R, c - 0.80 * R, c + 0.80 * R, c + 0.80 * R), outline=ink, width=2)
    for k in range(72):
        deg = k * 5
        if deg % 90 == 0:
            r0 = 0.66
        elif deg % 10 == 0:
            r0 = 0.82
        else:
            r0 = 0.87
        d.line((*P(r0 * R, deg), *P(0.93 * R, deg)), fill=ink, width=4 if deg % 90 == 0 else 3)
    for deg in (0, 180):
        d.polygon([P(0.58 * R, deg), P(0.66 * R, deg + 4), P(0.66 * R, deg - 4)], fill=(150, 36, 28))
    d.line((*P(0.14 * R, 0), *P(0.56 * R, 0)), fill=ink, width=2)
    d.line((*P(0.14 * R, 180), *P(0.56 * R, 180)), fill=ink, width=2)
    rgb = np.asarray(img.filter(ImageFilter.GaussianBlur(0.7)), np.float32) / 255
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    rr = np.sqrt((xx - c) ** 2 + (yy - c) ** 2) / R
    rgb *= (1 - 0.22 * np.clip((rr - 0.7) / 0.3, 0, 1))[..., None] * np.array([1.0, 0.96, 0.86], np.float32)
    fox = np.clip((noise(S, S, 6, 611, 2) - 0.78) * 6.0, 0, 1)                     # foxing spots
    rgb *= (1 - 0.35 * fox)[..., None]
    rgb = age_print(rgb, 612, paper=(224, 212, 184), rub=0.25, stain=0.18)
    save(Image.fromarray((rgb * 255).astype(np.uint8)).convert("RGBA"), "dip_dial.png")


# ---------------------------------------------------------------- 柄鏡: relief on the back, blood order on the face
def mirror_back():
    """Height map of the cast relief on the mirror's back (111 mm square over the disc): 流水に梅 - plum blossoms
    over flowing water - inside a raised border ring. Bump only, so the bronze shows its shape under the light."""
    S = 1024
    c = S / 2
    px = S / 0.111                                              # pixels per metre
    Rf = 0.0500 * px
    img = Image.new("L", (S, S), 102)
    d = ImageDraw.Draw(img)
    d.ellipse((c - Rf, c - Rf, c + Rf, c + Rf), outline=190, width=16)
    water = Image.new("L", (S, S), 0)
    wd = ImageDraw.Draw(water)
    for k in range(5):
        y0 = c - 0.70 * Rf + k * 0.34 * Rf
        pts = [(c - Rf + x, y0 + 0.07 * Rf * math.sin(x / Rf * 5.2 + k * 1.3) + 0.03 * Rf * math.sin(x / Rf * 13.0 + k))
               for x in range(0, int(2 * Rf), 6)]
        wd.line(pts, fill=255, width=9, joint="curve")
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).ellipse((c - Rf + 22, c - Rf + 22, c + Rf - 22, c + Rf - 22), fill=255)
    img.paste(158, (0, 0), Image.fromarray(np.minimum(np.asarray(water), np.asarray(mask))))
    for (bx, by, br) in ((-0.014, 0.013, 0.0165), (0.021, -0.008, 0.0115), (-0.004, -0.028, 0.0080)):
        X, Y, Rb = c + bx * px, c - by * px, br * px
        for k in range(5):
            t = math.radians(90 + 72 * k)
            pc = (X + 0.55 * Rb * math.cos(t), Y - 0.55 * Rb * math.sin(t))
            pr = 0.47 * Rb
            d.ellipse((pc[0] - pr, pc[1] - pr, pc[0] + pr, pc[1] + pr), fill=225)
        d.ellipse((X - 0.30 * Rb, Y - 0.30 * Rb, X + 0.30 * Rb, Y + 0.30 * Rb), fill=170)
        for k in range(10):
            t = math.radians(18 + 36 * k)
            q = (X + 0.22 * Rb * math.cos(t), Y - 0.22 * Rb * math.sin(t))
            d.ellipse((q[0] - 4, q[1] - 4, q[0] + 4, q[1] + 4), fill=245)
    h = np.asarray(img.filter(ImageFilter.GaussianBlur(2.2)), np.float32) / 255
    h += 0.035 * (noise(S, S, 5, 621, 2) - 0.5)                                    # casting grain
    save(Image.fromarray((np.clip(h, 0, 1) * 255).astype(np.uint8)).convert("RGBA"), "mirror_back.png")


def mirror_blood():
    """Order in which blood covers the mirror face (0 = first, 1 = last), over the face's square UV: 1 - r^2, so a
    level L covers about the fraction L of the face (far 0.2 = a rim, mid 0.5 = half, near 1.0 = all), warped so
    the front is ragged, with drips running from the rim toward the handle (image bottom) and a few spots."""
    S = 1024
    c = (S - 1) / 2
    R = S / 2
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    dx, dy = (xx - c) / R, (yy - c) / R
    r = np.sqrt(dx * dx + dy * dy)
    m = 1.0 - r * r
    m += 0.11 * (noise(S, S, 140, 631) - 0.5) + 0.05 * (noise(S, S, 28, 632) - 0.5)
    rng = np.random.default_rng(633)
    for i in range(16):
        ang = math.radians(rng.uniform(195.0, 345.0))                  # rim points in the upper part (PIL y down)
        x0, y0 = c + 0.985 * R * math.cos(ang), c + 0.985 * R * math.sin(ang)
        L = rng.uniform(0.18, 0.62) * R
        w0 = rng.uniform(4.0, 10.0)
        ph, amp = rng.uniform(0, 6.28), rng.uniform(2.0, 7.0)
        for row in range(int(y0), min(S, int(y0 + L))):
            t = (row - y0) / L
            xc = x0 + amp * math.sin(t * 7.0 + ph)
            hw = w0 * (1.0 - 0.45 * t) + (w0 * 0.9 if t > 0.93 else 0.0)          # a bead at the end
            lo, hi = max(0, int(xc - hw - 1)), min(S, int(xc + hw + 2))
            seg = np.arange(lo, hi, dtype=np.float32)
            inside = np.clip(hw - np.abs(seg - xc), 0, 1)
            val = 0.03 + 0.30 * t
            m[row, lo:hi] = np.where(inside > 0, np.minimum(m[row, lo:hi], val + (1 - inside) * 0.08), m[row, lo:hi])
    for i in range(34):                                               # spatter near the rim
        a = rng.uniform(0, 2 * math.pi)
        rr = rng.uniform(0.74, 0.95) * R
        X, Y, s = c + rr * math.cos(a), c + rr * math.sin(a), rng.uniform(2.5, 8.0)
        d2 = (xx - X) ** 2 + (yy - Y) ** 2
        m = np.where(d2 < s * s, np.minimum(m, 0.06 + 0.2 * rng.random()), m)
    m = np.where(r > 1.0, 0.0, m)
    save(Image.fromarray((np.clip(m, 0, 1) * 255).astype(np.uint8)).convert("RGBA"), "mirror_blood.png")


# ---------------------------------------------------------------- 寒暖計: the scale printed on the plate
def thermo_scale():
    """Print on the thermometer's wooden plate (42 x 210 mm, 384 x 1920 px, bottom of the plate at the image
    bottom): 寒暖計 at the top, tick ladders either side of the tube, 暑 / 適 / 寒 beside them. No digits.
    Transparent where the wood shows."""
    W, H, L = 384, 1920, 0.210
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    red = Image.new("L", (W, H), 0)
    rd = ImageDraw.Draw(red)

    def row(y):
        return (1.0 - y / L) * H

    cx = W / 2
    centre_text(d, "寒暖計", ImageFont.truetype(GOTHIC_M, 44, index=0), cx, row(0.186), 255)
    y0, y1 = 0.040, 0.160
    for side in (-1, 1):
        x = cx + side * 30
        d.line((x, row(y1), x, row(y0)), fill=255, width=3)
        for k in range(0, 81, 2):
            yy = row(y0 + (y1 - y0) * k / 80)
            ln = 34 if k % 10 == 0 else 16
            d.line((x, yy, x + side * ln, yy), fill=255, width=3 if k % 10 == 0 else 2)
    f = ImageFont.truetype(GOTHIC_M, 46, index=0)
    for ch, y, target in (("暑", 0.142, rd), ("適", 0.102, d), ("寒", 0.058, d)):
        centre_text(target, ch, f, cx + 112, row(y) - 24, 255)
    d.rectangle((16, row(0.172), W - 16, row(0.020)), outline=255, width=2)
    ink = rgba((24, 20, 18), ink_finish(a, 641, blur=0.8, fade=0.35))
    out = Image.alpha_composite(ink, rgba((160, 34, 28), ink_finish(red, 642, blur=0.8, fade=0.35)))
    save(out, "thermo_scale.png")


# ---------------------------------------------------------------- 散弾: the shell box's printed card (an invented design)
def shell_shape(d, cx, cy, L, ang, hull, brass, outline=None):
    """Side view of a shotgun shell: red hull with crimp lines, brass head with its rim."""
    c, s = math.cos(math.radians(ang)), math.sin(math.radians(ang))

    def T(pts):
        return [(cx + x * c - y * s, cy - (x * s + y * c)) for x, y in pts]

    w = L * 0.30
    d.polygon(T([(-L / 2 + 0.24 * L, -w / 2), (L / 2, -w / 2), (L / 2, w / 2), (-L / 2 + 0.24 * L, w / 2)]), fill=hull)
    d.polygon(T([(-L / 2 + 0.03 * L, -w / 2), (-L / 2 + 0.25 * L, -w / 2), (-L / 2 + 0.25 * L, w / 2),
                 (-L / 2 + 0.03 * L, w / 2)]), fill=brass)
    d.polygon(T([(-L / 2, -w * 0.58), (-L / 2 + 0.035 * L, -w * 0.58), (-L / 2 + 0.035 * L, w * 0.58),
                 (-L / 2, w * 0.58)]), fill=brass)
    for k in range(3):
        y = (-0.3 + 0.3 * k) * w
        d.line(T([(L / 2 - 0.10 * L, y), (L / 2, y * 0.6)]), fill=outline or (0, 0, 0), width=4)


def shell_box():
    """Card of the shell box, 1024 x 1682: the top (114 x 114 mm) over the side panel (114 x 72 mm, used on all
    four sides). Deep red with cream: 散弾 and a shell drawn on the top with the lid's tuck line, 狩猟用散弾 on the
    sides. No brand, no digits, no count (a is still open)."""
    W, Ht, Hs = 1024, 1024, 658
    img = Image.new("RGB", (W, Ht + Hs), (150, 30, 25))
    d = ImageDraw.Draw(img)
    cream, ink, brass = (232, 216, 172), (26, 20, 18), (196, 150, 64)
    d.rectangle((38, 38, W - 38, Ht - 38), outline=cream, width=14)
    d.ellipse((512 - 230, 370 - 230, 512 + 230, 370 + 230), fill=cream)
    shell_shape(d, 512, 370, 330, 28, (150, 30, 25), brass, ink)
    centre_text(d, "散弾", ImageFont.truetype(GOTHIC_B, 190, index=0), 512, 640, cream)
    centre_text(d, "狩猟用", ImageFont.truetype(GOTHIC_B, 56, index=0), 512, 856, cream)
    d.line((60, 952, W - 60, 952), fill=(112, 20, 17), width=4)                      # the tuck flap's fold
    y0 = Ht
    d.rectangle((0, y0 + 30, W, y0 + 40), fill=cream)
    d.rectangle((0, y0 + Hs - 40, W, y0 + Hs - 30), fill=cream)
    d.rectangle((0, y0 + 190, W, y0 + 468), fill=cream)
    centre_text(d, "狩猟用散弾", ImageFont.truetype(GOTHIC_B, 132, index=0), 512, y0 + 262, ink)
    for x in (92, W - 92):
        shell_shape(d, x, y0 + 329, 120, 90, ink, ink, cream)
    rgb = np.asarray(img.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255
    rgb = age_print(rgb, 651, paper=(214, 196, 160), rub=0.28, stain=0.15)
    save(Image.fromarray((rgb * 255).astype(np.uint8)).convert("RGBA"), "shell_box.png")


# ---------------------------------------------------------------- 木刀: a burned souvenir inscription
def bokken_brand():
    """Burned-in column on the souvenir bokken, 18 x 72 mm: four pseudo-glyphs (it reads as a place name without
    being one: no real place names), scorched brown with a soft halo."""
    W, H = 160, 640
    rng = random.Random(661)
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    for i in range(4):
        pseudo_glyph(d, W / 2, 88 + i * 154, 122, rng, 11)
    save(rgba((46, 24, 12), ink_finish(a, 662, blur=1.3, bleed=0.35, fade=0.2)), "bokken_brand.png")


# ---------------------------------------------------------------- 猎枪: scroll engraving on the action's sides
# side view of the receiver in item_build_r3.build_shotgun (y forward, z up, metres): keep the two in step
GUN_SIDE = dict(y0=-0.104, z0=-0.027, S=6400.0, W=1024, H=435)
GUN_BODY = [(0.0, 0.0375), (-0.078, 0.0375), (-0.088, 0.036), (-0.095, 0.033), (-0.099, 0.028), (-0.101, 0.022),
            (-0.101, -0.016), (-0.099, -0.021), (-0.095, -0.024), (0.0, -0.024)]          # action body, CCW


def gun_engrave():
    """Engraving cut into both sides of the shotgun's action, 160 x 68 mm seen from +X (forward to the right): a
    double border round the body, a line with a curl along the bar, and bold rose-and-scroll in the panel.
    Alpha only (the grooves); mat_receiver darkens and sinks it. Lines are 0.5-1 mm so they survive the bake:
    the action gets twice the texel density of the rest of the gun (uv_weight)."""
    g = GUN_SIDE
    k = 2                                                   # drawn at twice the size, then reduced
    W, H, S = g["W"] * k, g["H"] * k, g["S"] * k

    def P(y, z):
        return ((y - g["y0"]) * S, H - (z - g["z0"]) * S)

    def inset(poly, dist):                                  # mitred offset of a convex CCW outline
        out = []
        for i in range(len(poly)):
            a, b, c = poly[i - 1], poly[i], poly[(i + 1) % len(poly)]
            n1 = (-(b[1] - a[1]), b[0] - a[0])
            n2 = (-(c[1] - b[1]), c[0] - b[0])
            l1, l2 = math.hypot(*n1), math.hypot(*n2)
            n1, n2 = (n1[0] / l1, n1[1] / l1), (n2[0] / l2, n2[1] / l2)
            f = dist / max(0.3, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
            out.append((b[0] + (n1[0] + n2[0]) * f, b[1] + (n1[1] + n2[1]) * f))
        return out

    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    rng = random.Random(681)
    for dist, w in ((0.0022, 7), (0.0034, 4)):              # double border
        pts = [P(*p) for p in inset(GUN_BODY, dist)]
        d.line(pts + pts[:2], fill=255, width=w, joint="curve")

    def leafo(y, z, ang, L, curl):
        """A leaf cut as an outline with a vein: base at (y, z), pointing along ang, bending by curl."""
        left, right, vein = [], [], []
        for i in range(13):
            s = i / 12
            a_ = ang + curl * s
            cy_, cz_ = y + L * s * math.cos(a_), z + L * s * math.sin(a_)
            w_ = 0.21 * L * math.sin(math.pi * s) ** 0.8
            left.append(P(cy_ - w_ * math.sin(a_), cz_ + w_ * math.cos(a_)))
            right.append(P(cy_ + w_ * math.sin(a_), cz_ - w_ * math.cos(a_)))
            if s <= 0.75:
                vein.append(P(cy_, cz_))
        d.line(left + right[::-1], fill=255, width=6, joint="curve")
        d.line(vein, fill=255, width=4)

    def spiral(cy, cz, R, phi0, sgn, turns=1.7, leaves=3):
        pts = []
        for i in range(91):
            t = turns * 2 * math.pi * i / 90
            r = R * math.exp(-0.32 * t)
            pts.append(P(cy + r * math.cos(phi0 + sgn * t), cz + r * math.sin(phi0 + sgn * t)))
        stamp_line(d, pts, 9.0, 3.0, rng)
        for j in range(leaves):                             # leaves growing out of the outer turn
            t = (0.35 + 0.42 * j) * math.pi
            r = R * math.exp(-0.32 * t)
            ang = phi0 + sgn * t
            leafo(cy + r * math.cos(ang), cz + r * math.sin(ang), ang + sgn * 0.5, 0.62 * r, sgn * 0.7)
        return (cy + R * math.cos(phi0), cz + R * math.sin(phi0))

    # foliate scroll: one wavy stem along the panel, a spiral branching off every crest and trough on the outer side
    # (it leaves the stem along it, so it reads as growing out of it), leaves between, a small curl at each end
    y_a, y_b, zc, A = -0.091, -0.009, 0.0065, 0.0068
    om = 2 * math.pi / ((y_b - y_a) / 2)

    def stem(y):
        return zc + A * math.sin(om * (y - y_a))

    d_stem = [P(y_a + (y_b - y_a) * i / 120, stem(y_a + (y_b - y_a) * i / 120)) for i in range(121)]
    stamp_line(d, d_stem, 7.0, 7.0, rng)
    for m in range(4):                                      # crest, trough, crest, trough
        y = y_a + (math.pi / 2 + math.pi * m) / om
        side = 1 if m % 2 == 0 else -1
        ty = 1.0
        tz = A * om * math.cos(om * (y - y_a))
        L = math.hypot(ty, tz)
        ty, tz = ty / L, tz / L
        R = 0.0095
        cy, cz = y - side * R * tz, stem(y) + side * R * ty        # centre on the outer side, R from the stem
        spiral(cy, cz, R, math.atan2(stem(y) - cz, y - cy), side, leaves=4)
    for j in range(8):                                      # leaves along the stem, alternating sides
        y = y_a + (y_b - y_a) * (0.06 + 0.125 * j)
        z = stem(y)
        side = 1 if j % 2 else -1
        base = math.atan2(A * om * math.cos(om * (y - y_a)), 1.0)
        leafo(y, z, base + side * 0.75, 0.0068, -side * 0.5)
    spiral(y_a - 0.0035 * 0.0, stem(y_a) - 0.0040, 0.0040, math.radians(90), 1, turns=1.4)
    spiral(y_b, stem(y_b) + 0.0040, 0.0040, math.radians(-90), 1, turns=1.4)
    pts = [P(0.003, -0.0188), P(0.036, -0.0188)]            # the bar: a line ending in a small curl
    d.line(pts, fill=255, width=6)
    spiral(0.0395, -0.0188, 0.0034, math.radians(180), -1, turns=1.3)
    a = a.resize((g["W"], g["H"]), Image.LANCZOS).filter(ImageFilter.GaussianBlur(0.5))
    save(rgba((38, 34, 30), a), "gun_engrave.png")


# ---------------------------------------------------------------- 柄鏡: the face in Unity
def mirror_face_maps():
    """Unity maps for the mirror face, which is its own material and not in the baked atlas (item_build_r3.py
    mat_mirror_face, same colours). Written straight to Assets/_Art/Textures/Items/BloodMirror/ over the face's
    planar UV (the 105 mm disc fills the square):
      T_BloodMirror_FaceBase.png  sRGB: grey cloudy speculum, brown foxing specks
      T_BloodMirror_FaceMask.png  linear: R metallic, G occlusion, B 0, A smoothness
      T_BloodMirror_Blood.png     sRGB blood colour + alpha = 1 - mirror_blood.png (the order blood covers the
                                  face): an alpha-clip overlay shows it where alpha >= _Cutoff = 1 - level."""
    od = os.path.join(ROOT, "Assets", "_Art", "Textures", "Items", "BloodMirror")
    os.makedirs(od, exist_ok=True)

    def lin(c):
        c = np.asarray(c, np.float32)
        return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)

    def enc(c):
        c = np.clip(c, 0.0, 1.0)
        return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)

    def mix(a, b, t):
        return a + (b - a) * t[..., None]

    S = 512
    tarn = np.clip((noise(S, S, 160, 641, 5) - 0.45) / 0.35, 0, 1)
    # foxing: small sparse specks (the first Unity look, 0.66-0.74 at 18 px, read as a speckled plate, not a mirror)
    fox = np.clip((noise(S, S, 11, 642, 3) - 0.71) / 0.07, 0, 1)
    shape = (S, S, 3)
    base = mix(np.broadcast_to(lin((0.66, 0.66, 0.64)), shape), np.broadcast_to(lin((0.46, 0.43, 0.37)), shape), tarn * 0.7)
    base = mix(base, np.broadcast_to(lin((0.20, 0.17, 0.12)), shape), fox * 0.5)
    Image.fromarray((enc(base) * 255 + 0.5).astype(np.uint8), "RGB").save(os.path.join(od, "T_BloodMirror_FaceBase.png"))
    smooth = np.clip(1.0 - (0.17 + 0.22 * tarn + 0.25 * fox), 0, 1)
    metal = 1.0 - 0.4 * fox
    mask = np.stack([metal, np.ones_like(metal), np.zeros_like(metal), smooth], -1)
    Image.fromarray((mask * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(od, "T_BloodMirror_FaceMask.png"))

    order = np.asarray(Image.open(os.path.join(OUT, "mirror_blood.png")).convert("L"), np.float32) / 255
    B = order.shape[0]
    t = np.clip((order - 0.55) / 0.45, 0, 1)
    t = t * t * (3 - 2 * t) * 0.25                                 # the centre a little fresher (0.6 read as a glow)
    shape = (B, B, 3)
    col = mix(np.broadcast_to(lin((0.17, 0.008, 0.006)), shape), np.broadcast_to(lin((0.42, 0.035, 0.025)), shape), t)
    col = col * (0.85 + 0.25 * noise(B, B, 60, 643, 3))[..., None]
    alpha = 255 - np.clip(np.round(order * 255), 1, 255)            # never 255: at level 0 (_Cutoff 1) nothing shows
    rgba_ = np.dstack([(enc(col) * 255 + 0.5).astype(np.uint8), alpha.astype(np.uint8)])
    Image.fromarray(rgba_, "RGBA").save(os.path.join(od, "T_BloodMirror_Blood.png"))
    print("wrote BloodMirror face maps to", od)


# ================================================================ fifth batch (2026-12-01)
# ---------------------------------------------------------------- 郁子的相框: her name on the backboard
def frame_name():
    """Her given name in brush ink down the back of the photo frame, a 30 x 75 mm column (item_build_r4.py puts it
    right of the strut): 郁子 only, no surname and no date (art bible 5.1). 【建议】"""
    W, H = 320, 800
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    font = ImageFont.truetype(os.path.join(FONTS, "STXINGKA.TTF"), 250)
    for i, ch in enumerate("郁子"):
        bb = d.textbbox((0, 0), ch, font=font)
        cw = bb[2] - bb[0]
        d.text(((W - cw) / 2 - bb[0] + (i * 10 - 5), 90 + i * 330 - bb[1]), ch, font=font, fill=255)
    a = a.rotate(-1.2, resample=Image.BICUBIC)
    save(rgba((22, 18, 16), ink_finish(a, 1961, blur=1.0, bleed=0.15, fade=0.3)), "frame_name.png")


def map_plan():
    """The map item (rework 7.10): a hand-drawn 間取図 of the house in brush ink on a 210 x 150 mm sheet.
    The rooms are the generator's own rectangles (HouseBlockoutGenerator.cs, metres: x0, z0, x1, z1), so the
    drawing matches the house: the ground floor with the detached 土蔵 on the left, the upper floor on the right.
    Kanji room names only: no digits (the floors are 階下 / 階上), no scale, no date (art bible 5.1)."""
    W, H = 1400, 1000
    rng = random.Random(710)
    down = [("玄関", 0, 0, 5.46, 5.005), ("台所", 0, 5.005, 5.46, 10.01), ("次の間", 5.46, 1.365, 9.1, 5.005),
            ("仏間", 9.1, 1.365, 12.74, 5.005), ("座敷", 12.74, 1.365, 17.29, 5.005), ("居間", 5.46, 5.005, 9.1, 8.645),
            ("納戸", 9.1, 5.005, 12.74, 8.645), ("奥の間", 12.74, 5.005, 17.29, 8.645), ("縁側", 5.46, 0, 17.29, 1.365),
            ("", 17.29, 0, 18.655, 10.01), ("廊下", 5.46, 8.645, 17.29, 10.01), ("", 3.64, 10.01, 5.46, 14.56),
            ("便所", 5.46, 10.01, 7.28, 14.56), ("風呂", 7.28, 10.01, 12.74, 14.56), ("階段", 12.74, 10.01, 14.56, 14.56),
            ("土蔵", 5.46, 17.29, 10.92, 21.84)]
    up = [("寝室", 3.64, 5.005, 9.1, 8.645), ("和室", 9.1, 5.005, 14.56, 8.645), ("廊下", 3.64, 8.645, 14.56, 10.01),
          ("", 3.64, 10.01, 5.46, 13.195), ("物置", 5.46, 10.01, 8.19, 13.195), ("子供部屋", 8.19, 10.01, 12.74, 13.195),
          ("階段", 12.74, 10.01, 14.56, 13.195), ("", 3.64, 13.195, 14.56, 14.56)]
    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)
    font = ImageFont.truetype(KAITI, 30)
    small = ImageFont.truetype(KAITI, 24)
    big = ImageFont.truetype(KAITI, 66)    # STXINGKA has no 間; the old form 圖 suits a pre-war plan

    def plan(rooms, ox, oy, s, x0, z1):
        """z grows up the sheet (the front door at the bottom)."""
        def P(x, z):
            return (ox + (x - x0) * s, oy + (z1 - z) * s)
        for name, ax, az, bx, bz in rooms:
            c = [P(ax, az), P(bx, az), P(bx, bz), P(ax, bz)]
            for k in range(4):          # each wall its own stroke, slightly overshooting like a ruled brush line
                p, q = c[k], c[(k + 1) % 4]
                e = 5.0 / max(1.0, math.dist(p, q))
                p2 = (p[0] - (q[0] - p[0]) * e, p[1] - (q[1] - p[1]) * e)
                q2 = (q[0] + (q[0] - p[0]) * e, q[1] + (q[1] - p[1]) * e)
                stamp_line(d, [p2, q2], 4.2, 3.2, rng, jitter=0.5)
            if not name:
                continue
            cx, cy = (c[0][0] + c[1][0]) / 2, (c[0][1] + c[2][1]) / 2
            w, h = abs(c[1][0] - c[0][0]), abs(c[2][1] - c[0][1])
            f = font if min(w, h) > 62 or max(w, h) > 150 else small
            if w < 70 and h > w:       # narrow rooms: written downward
                y = cy - len(name) * f.size / 2
                for ch in name:
                    bb = d.textbbox((0, 0), ch, font=f)
                    d.text((cx - (bb[2] - bb[0]) / 2 - bb[0], y - bb[1]), ch, font=f, fill=235)
                    y += f.size + 2
            else:
                bb = d.textbbox((0, 0), name, font=f)
                d.text((cx - (bb[2] - bb[0]) / 2 - bb[0], cy - (bb[3] - bb[1]) / 2 - bb[1]), name, font=f, fill=235)

    s = 38.0
    plan(down, 70, 85, s, 0.0, 21.84)
    plan(up, 880, 330, s, 3.64, 14.56)
    for text, x, y in (("階下", 250, 28), ("階上", 1040, 262)):
        d.text((x, y), text, font=font, fill=235)
    for i, ch in enumerate("間取圖"):      # the title, down the right edge
        d.text((1290, 60 + i * 74), ch, font=big, fill=255)
    stamp_line(d, [(1268, 52), (1268, 300)], 3.5, 2.5, rng, jitter=0.5)
    # the well and the gate, the way a household plan marks them
    wx, wy = 70 + 0.5 * s + 30, 85 + (21.84 - 19.5) * s    # Garden.cs: the well at W(0.5, 19.5), west of the 土蔵
    d.ellipse((wx - 20, wy - 20, wx + 20, wy + 20), outline=235, width=4)
    d.text((wx + 30, wy - 16), "井戸", font=small, fill=235)
    gx, gy = 70 + 2.7 * s, 85 + 21.84 * s + 30
    stamp_line(d, [(gx - 40, gy), (gx + 40, gy)], 5.0, 4.0, rng, jitter=0.5)
    d.text((gx + 52, gy - 16), "表門", font=small, fill=235)
    a = a.rotate(0.5, resample=Image.BICUBIC)
    save(rgba((24, 20, 18), ink_finish(a, 711, blur=0.8, bleed=0.12, fade=0.35)), "map_plan.png")


def kokkuri_sheet():
    """The intel item of rework 7.15, 狐狗狸的纸: the sheet the club used for こっくりさん, 260 x 180 mm. A red torii at
    the top with はい and いいえ either side of it, and under it the five members' given names in a row, each in its
    own ruled box: the coin slides to the name of whoever is nearest her. Written with a pen, not a brush (students,
    late 1990s). No digits, no kana table (art bible 5.1: a real sheet has the numbers, this one leaves them out)."""
    W, H = 1560, 1080
    rng = random.Random(715)
    red = Image.new("L", (W, H), 0)
    rd = ImageDraw.Draw(red)
    cx, top = W // 2, 110
    # torii: two posts leaning in, the curved top beam, the tie beam under it
    for s in (-1, 1):
        stamp_line(rd, [(cx + s * 78, top + 40), (cx + s * 96, top + 250)], 13, 15, rng, jitter=0.6)
    stamp_line(rd, [(cx - 150, top + 10), (cx - 80, top + 22), (cx, top + 26), (cx + 80, top + 22), (cx + 150, top + 10)], 17, 17, rng, jitter=0.6)
    stamp_line(rd, [(cx - 112, top + 82), (cx + 112, top + 82)], 11, 11, rng, jitter=0.6)
    stamp_line(rd, [(cx, top + 30), (cx, top + 78)], 9, 9, rng, jitter=0.5)
    ink = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(ink)
    big = ImageFont.truetype(KAITI, 92)
    name = ImageFont.truetype(KAITI, 104)
    for text, x in (("はい", cx - 470), ("いいえ", cx + 300)):
        d.text((x, top + 90), text, font=big, fill=245)
    # the five names, each written downward in a ruled box
    names = ["大輔", "美穂", "健太", "由香", "直樹"]
    bw, bh, gap = 220, 330, 46
    left = cx - (5 * bw + 4 * gap) // 2
    y0 = 560
    for i, who in enumerate(names):
        x = left + i * (bw + gap)
        box = [(x, y0), (x + bw, y0), (x + bw, y0 + bh), (x, y0 + bh), (x, y0)]
        for p, q in zip(box, box[1:]):
            stamp_line(d, [p, q], 4.5, 4.0, rng, jitter=0.7)
        yy = y0 + 42
        for ch in who:
            bb = d.textbbox((0, 0), ch, font=name)
            d.text((x + bw / 2 - (bb[2] - bb[0]) / 2 - bb[0] + rng.uniform(-4, 4), yy - bb[1]), ch, font=name, fill=245)
            yy += 124
    ink = ink.rotate(-0.4, resample=Image.BICUBIC)
    img = rgba((150, 30, 26), ink_finish(red, 716, blur=0.9, bleed=0.1, fade=0.3))
    save(Image.alpha_composite(img, rgba((22, 24, 40), ink_finish(ink, 717, blur=0.7, fade=0.3))), "kokkuri_sheet.png")


# ---------------------------------------------------------------- diary: the notebook opened (2026-12-03, reading view)
def notebook_spread():
    """Both pages of the diary opened to read (2 x 15 x 21 cm, gutter in the middle). Faint printed vertical rules;
    pen pseudo-glyph columns right to left. The right page is full; on the left page the last entry gets shakier
    and stops partway down a column. No real words, no digits (art bible 5.1)."""
    W, H = 1536, 1076
    rng = random.Random(91)
    top, bot, pitch = 74, 64, 44
    pages = ((40, W // 2 - 56), (W // 2 + 56, W - 40))           # (x0, x1) of the ruled area, left and right page
    rules = Image.new("L", (W, H), 0)
    rd = ImageDraw.Draw(rules)
    for x0, x1 in pages:
        rd.rectangle((x0, top, x1, H - bot), outline=255, width=2)
        x = x1 - pitch
        while x > x0 + 8:
            rd.line((x, top, x, H - bot), fill=190, width=1)
            x -= pitch
    printed = rgba((150, 98, 72), ink_finish(rules, 92, blur=0.5, fade=0.5))

    a = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(a)

    def column(x, n, size=34.0, jitter=0.3, width=3.0):
        y = top + 30
        for _ in range(n):
            if y > H - bot - 26:
                break
            pseudo_glyph(d, x + rng.uniform(-2.0, 2.0), y, size * rng.uniform(.85, 1.05), rng, width, jitter=jitter)
            y += size * rng.uniform(1.08, 1.22)

    # right page: written full; an entry opens with a short heading column, then a blank one
    x0, x1 = pages[1]
    x, k = x1 - pitch / 2, 0
    while x > x0 + pitch * .4:
        if k in (0, 9):
            column(x, rng.randint(3, 4), 30)
            x -= pitch * 2
        else:
            column(x, rng.randint(12, 21))
            x -= pitch
        k += 1
    # left page: one more entry, the hand going bad toward the end, then empty columns
    x0, x1 = pages[0]
    x = x1 - pitch / 2
    column(x, 4, 30)
    x -= pitch * 2
    for i in range(8):
        shake = i / 7.0
        n = rng.randint(14, 21) if i < 7 else 9
        column(x, n, 34 + 8 * shake, jitter=0.3 + 1.6 * shake, width=3.0 + 1.2 * shake)
        x -= pitch * (1.0 + 0.15 * shake)
    ink = rgba((22, 18, 24), ink_finish(a, 93, blur=0.6, bleed=0.08, fade=0.3))
    save(Image.alpha_composite(printed, ink), "notebook_spread.png")


if __name__ == "__main__":
    ALL = [tag_ink, key_tags, can_stencil, ofuda, notebook_title, envelope_front, letter_paper, calendar_page, photo_front,
           photo_back, match_label, radio_front, md_overlay, tonic_label, omamori_cloth, dip_dial, mirror_back,
           mirror_blood, thermo_scale, shell_box, bokken_brand, gun_engrave, mirror_face_maps, frame_name, map_plan,
           kokkuri_sheet, notebook_spread]
    want = set(sys.argv[2:])             # optional: only these functions
    for fn in ALL:
        if not want or fn.__name__ in want:
            fn()
