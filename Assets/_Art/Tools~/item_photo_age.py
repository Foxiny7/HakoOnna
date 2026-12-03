"""Old prints for 郁子的相框 (2026-12-01): the renders of item_photos.py turned into one aged black-and-white snapshot.

  python -I item_photo_age.py <project root>

Reads  Assets/_Art/Source~/Items/photos/raw/<State>.png (1408 x 960, from item_photos.py)
Writes Assets/_Art/Textures/Items/PhotoFrame/T_Photo_<State>.png   1024 x 728 sRGB, the print with its white border
       (both sides divisible by 4 for block compression; the 2L print is 178 x 127 mm, 1.40 : 1)
       Docs/screenshots/items/items_photos_<date>.jpg               the ten prints side by side for review

States: the eight container kinds, Hunt (the empty corner) and Idle, made here from Hunt: blurred and fogged until
nothing can be made out (what the frame shows when nobody is using it, and what teammates see; rework 7.8).
It is one print whose picture changes, so the paper, grain, dust, scratches and stains are the same on every state
(fixed seed): a 1960s silver print kept in a frame, faded and yellowed, soft lens, a flash, a few dust specks and
fine scratches, foxing near the edges, a little silvering in the dark corners.
"""
import datetime
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.abspath(sys.argv[1])
ART = os.path.join(ROOT, "Assets", "_Art")
RAW = os.path.join(ART, "Source~", "Items", "photos", "raw")
OUT = os.path.join(ART, "Textures", "Items", "PhotoFrame")
SHEET_DIR = os.path.join(ROOT, "Docs", "screenshots", "items")
KINDS = ["Oshiire", "YofukuTansu", "Tansu", "ChaTansu", "GetaBako", "Nagamochi", "Tsuzura", "Komebitsu"]
LABELS = {"Oshiire": "押入れ", "YofukuTansu": "洋服箪笥", "Tansu": "箪笥", "ChaTansu": "茶箪笥",
          "GetaBako": "下駄箱", "Nagamochi": "長持", "Tsuzura": "葛籠", "Komebitsu": "米びつ",
          "Hunt": "猎杀中：空墙角", "Idle": "平时：糊掉"}
PRINT = (1024, 728)
BORDER = 22
PIC = (PRINT[0] - 2 * BORDER, PRINT[1] - 2 * BORDER)      # 980 x 684
SEED = 1961
LEVELS = (0.12, 0.74)          # render luminance taken to black and white (the nine renders sit in 0.1-0.75)


# ---------------------------------------------------------------- helpers
def blur(a, sigma):
    """Gaussian blur of a 2D array (FFT, edges reflected)."""
    if sigma <= 0:
        return a
    pad = int(3 * sigma) + 2
    p = np.pad(a, pad, mode="reflect")
    h, w = p.shape
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.rfftfreq(w)[None, :]
    g = np.exp(-2.0 * (np.pi * sigma) ** 2 * (fx * fx + fy * fy))
    out = np.fft.irfft2(np.fft.rfft2(p) * g, s=p.shape)
    return out[pad:-pad, pad:-pad]


def field(shape, sigma, rng):
    """Smooth noise in -1..1."""
    f = blur(rng.standard_normal(shape), sigma)
    return f / (np.abs(f).max() + 1e-9)


def ramp(L):
    """Grey -> a yellowed silver print: warm black, olive-brown mids, cream paper."""
    stops = np.array([[0.0, 0.075, 0.062, 0.052], [0.5, 0.49, 0.425, 0.34], [1.0, 0.925, 0.875, 0.755]])
    out = np.empty(L.shape + (3,), np.float32)
    for c in range(3):
        out[..., c] = np.interp(L, stops[:, 0], stops[:, c + 1])
    return out


def font(px):
    for f in ("msyh.ttc", "msyhbd.ttc", "YuGothM.ttc", "meiryo.ttc", "arial.ttf"):
        p = os.path.join(os.environ.get("WINDIR", "C:/Windows"), "Fonts", f)
        if os.path.exists(p):
            return ImageFont.truetype(p, px)
    return ImageFont.load_default()


# ---------------------------------------------------------------- the print's own wear (same on every state)
def wear(shape):
    rng = np.random.default_rng(SEED)
    h, w = shape
    yy, xx = np.mgrid[0:h, 0:w]
    W = {}
    W["fade"] = field(shape, 110, rng)                     # uneven fading
    W["grain"] = blur(rng.standard_normal(shape), 0.65)
    W["grain"] /= W["grain"].std()
    W["grain2"] = blur(rng.standard_normal(shape), 1.6)
    W["grain2"] /= W["grain2"].std()
    r = np.sqrt(((xx - w / 2) / (w / 2)) ** 2 + ((yy - h / 2) / (h / 2)) ** 2) / np.sqrt(2)
    W["vignette"] = 1.0 - 0.30 * r ** 2.3
    edge = np.minimum(np.minimum(xx, w - 1 - xx) / w, np.minimum(yy, h - 1 - yy) / h)
    W["edge"] = np.clip(1.0 - edge / 0.07, 0, 1) ** 2      # 1 at the edge, 0 inside 7 %
    # dust: dark specks and white pinholes; fine white scratches; two dark fibres; brown foxing spots
    dark = np.zeros(shape, np.float32)
    light = np.zeros(shape, np.float32)
    for _ in range(80):
        cx, cy, rad = rng.uniform(0, w), rng.uniform(0, h), rng.uniform(0.6, 1.9)
        a = rng.uniform(0.45, 0.95)
        d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
        dark = np.maximum(dark, a * np.clip(1.2 - d / rad, 0, 1))
    for _ in range(30):
        cx, cy, rad = rng.uniform(0, w), rng.uniform(0, h), rng.uniform(0.5, 1.3)
        d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
        light = np.maximum(light, rng.uniform(0.4, 0.8) * np.clip(1.2 - d / rad, 0, 1))
    for _ in range(6):        # scratches: long, thin, almost vertical, gently curved
        x0 = rng.uniform(0.05, 0.95) * w
        y0, y1 = sorted(rng.uniform(0, h, 2))
        y1 = min(h, y0 + max(y1 - y0, 0.25 * h))
        tilt, bend, a = rng.uniform(-0.08, 0.08), rng.uniform(-12, 12), rng.uniform(0.18, 0.45)
        t = np.linspace(0, 1, int((y1 - y0) * 2))
        sx = x0 + tilt * (y1 - y0) * t + bend * np.sin(np.pi * t)
        sy = y0 + (y1 - y0) * t
        ok = (sx >= 0) & (sx < w - 1)
        light[sy[ok].astype(int).clip(0, h - 1), sx[ok].astype(int)] = np.maximum(
            light[sy[ok].astype(int).clip(0, h - 1), sx[ok].astype(int)], a)
    for _ in range(2):        # fibres
        x, y, ang = rng.uniform(0.1, 0.9) * w, rng.uniform(0.1, 0.9) * h, rng.uniform(0, 2 * np.pi)
        for _s in range(int(rng.uniform(60, 140))):
            ang += rng.normal(0, 0.12)
            x, y = x + np.cos(ang), y + np.sin(ang)
            if 0 <= x < w and 0 <= y < h:
                dark[int(y), int(x)] = max(dark[int(y), int(x)], 0.55)
    W["dark"] = blur(dark, 0.45)
    W["light"] = blur(light, 0.4)
    fox = np.zeros(shape, np.float32)
    for _ in range(7):
        side = rng.integers(4)
        cx = rng.uniform(0, w) if side < 2 else (rng.uniform(0, 0.09) * w if side == 2 else w - rng.uniform(0, 0.09) * w)
        cy = (rng.uniform(0, 0.1) * h if side == 0 else h - rng.uniform(0, 0.1) * h) if side < 2 else rng.uniform(0, h)
        rad = rng.uniform(4, 13)
        d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
        fox = np.maximum(fox, rng.uniform(0.25, 0.5) * np.clip(1.0 - d / rad, 0, 1) ** 0.7)
    W["fox"] = np.clip(fox * (0.75 + 0.25 * field(shape, 3, rng)), 0, 1)
    return W


def age(rgb, W, idle=False):
    """rgb: float 0..1 (the render, already cropped to the picture's shape) -> the toned, worn picture."""
    L = 0.30 * rgb[..., 0] + 0.59 * rgb[..., 1] + 0.11 * rgb[..., 2]
    L = (L - LEVELS[0]) / (LEVELS[1] - LEVELS[0])                    # the renders are flat: same stretch for all
    if idle:                  # fogged out: nothing to make out but light and dark
        L = blur(L, 26)
        L = 0.55 * L + 0.45 * 0.72
    L = 0.72 * blur(L, 0.9) + 0.28 * blur(L, 2.8)                    # a soft lens
    L = L + 0.20 * blur(np.clip(L - 0.85, 0, None), 16)             # flash highlights bleed a little
    L = np.clip(L, 0, 1)
    L = L + 0.55 * L * (1 - L) * (2 * L - 1)                         # more contrast in the mids
    L = L * W["vignette"]
    L = L * (1 + 0.05 * W["fade"]) + 0.03 * W["fade"]
    L = 0.06 + 0.86 * np.clip(L, 0, 1)                               # faded: lifted black, dull white
    L = L + 0.022 * (0.35 + 4 * L * (1 - L)) * W["grain"] + 0.008 * W["grain2"]
    L = np.clip(L, 0, 1)
    out = ramp(L)
    silver = W["edge"][..., None] * ((1 - L) ** 2)[..., None] * 0.22   # silvering in the dark corners
    out = out * (1 - silver) + np.array([0.46, 0.48, 0.50]) * silver
    fox = W["fox"][..., None]
    out = out * (1 - fox) + out * np.array([0.78, 0.6, 0.36]) * fox
    out = out * (1 - W["dark"][..., None]) + np.array([0.10, 0.085, 0.07]) * W["dark"][..., None]
    out = out * (1 - W["light"][..., None]) + np.array([0.90, 0.87, 0.76]) * W["light"][..., None]
    return np.clip(out, 0, 1)


def paper(rng_seed=SEED + 1):
    """The white border: cream paper, yellowed unevenly, a little darker at the outer edge."""
    rng = np.random.default_rng(rng_seed)
    h, w = PRINT[1], PRINT[0]
    base = np.ones((h, w, 3), np.float32) * np.array([0.915, 0.885, 0.79])
    f = field((h, w), 60, rng)[..., None]
    base = base * (1 + 0.025 * f) - np.array([0.0, 0.01, 0.035]) * np.clip(f, 0, 1)
    yy, xx = np.mgrid[0:h, 0:w]
    edge = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy))
    base = base * (1 - 0.08 * np.clip(1 - edge / 4.0, 0, 1))[..., None]
    base = base + 0.012 * blur(rng.standard_normal((h, w)), 0.8)[..., None]
    return np.clip(base, 0, 1)


def load_raw(name):
    im = Image.open(os.path.join(RAW, name + ".png")).convert("RGB")
    a = np.asarray(im, np.float32) / 255.0
    h, w = a.shape[:2]
    cw = int(round(h * PIC[0] / PIC[1]))         # crop to the picture's shape
    x0 = (w - cw) // 2
    return a[:, x0:x0 + cw]


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(SHEET_DIR, exist_ok=True)
    states = KINDS + ["Hunt", "Idle"]
    first = load_raw(KINDS[0])
    W = wear(first.shape[:2])
    border = paper()
    prints = {}
    for st in states:
        raw = load_raw("Hunt" if st == "Idle" else st)
        pic = age(raw, W, idle=(st == "Idle"))
        im = Image.fromarray((pic * 255 + 0.5).astype(np.uint8)).resize(PIC, Image.LANCZOS)
        full = border.copy()
        full[BORDER:BORDER + PIC[1], BORDER:BORDER + PIC[0]] = np.asarray(im, np.float32) / 255.0
        out = Image.fromarray((full * 255 + 0.5).astype(np.uint8))
        path = os.path.join(OUT, "T_Photo_%s.png" % st)
        out.save(path, optimize=True)
        prints[st] = out
        print("WROTE", path)
    # review sheet: two rows of five
    tw, th = 512, 364
    pad, lab = 24, 44
    sheet = Image.new("RGB", (5 * tw + 6 * pad, 2 * (th + lab) + 3 * pad), (28, 27, 26))
    d = ImageDraw.Draw(sheet)
    f = font(26)
    for i, st in enumerate(states):
        x = pad + (i % 5) * (tw + pad)
        y = pad + (i // 5) * (th + lab + pad)
        sheet.paste(prints[st].resize((tw, th), Image.LANCZOS), (x, y))
        d.text((x, y + th + 8), LABELS[st], font=f, fill=(225, 220, 205))
    date = datetime.date.today().strftime("%Y%m%d")
    sp = os.path.join(SHEET_DIR, "items_photos_%s.jpg" % date)
    sheet.save(sp, quality=90)
    print("SHEET", sp)


if __name__ == "__main__":
    main()
