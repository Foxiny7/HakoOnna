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


if __name__ == "__main__":
    ALL = [tag_ink, can_stencil, ofuda, notebook_title, envelope_front, letter_paper, calendar_page, photo_front,
           photo_back, match_label, radio_front]
    want = set(sys.argv[2:])             # optional: only these functions
    for fn in ALL:
        if not want or fn.__name__ in want:
            fn()
