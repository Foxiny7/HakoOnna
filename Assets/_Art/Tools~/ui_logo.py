"""Draws the title logo (Docs/HakoOnna_UI_Proposal.md 11.8): 最终探险 in heavy, narrow letters of worn red print,
scratched and chipped, with 怪谈研究会的 small above it on a ruled line. Made in code from the fonts already in the
project (Noto Sans SC thickened and narrowed for the big line, Noto Serif SC for the small one); no image model.

    python ui_logo.py [preview.png]            the Chinese logo, Assets/_Art/UI/Resources/UI/ui_logo.png
    python ui_logo.py --en [preview.png]       the English one, ui_logo_en.png

Both are 2048 x 1024, straight alpha, red kept under the transparent parts.
"""
import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ART = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
FONTS = os.path.join(ART, "UI", "Fonts")
OUT = os.path.join(ART, "UI", "Resources", "UI", "ui_logo.png")
W, H = 2048, 1024
RNG = np.random.default_rng(1998)
RED = np.array([0.72, 0.12, 0.10])

MAIN, SUB = "最终探险", "怪谈研究会的"
EN_MAIN, EN_SUB = "LAST FIELD TRIP", "THE KAIDAN CLUB'S"     # decided by the user 2026-12-01: The Kaidan Club's Last Field Trip
SIZE, NARROW, GAP = 600, 0.56, 34      # the big letters: drawn this high, squeezed to this width, this far apart
THICK_X, THICK_Y = 13, 6               # how far their strokes are thickened sideways and up-down


def fbm(width, height, cells, octaves=4):
    total = np.zeros((height, width), np.float32)
    weight, norm, cx, cy = 1.0, 0.0, cells, max(2, cells * height // width)
    for _ in range(octaves):
        grid = RNG.random((cy + 1, cx + 1)).astype(np.float32)
        total += np.asarray(Image.fromarray((grid * 255).astype(np.uint8)).resize((width, height), Image.BICUBIC),
                            np.float32) / 255 * weight
        norm += weight
        weight *= 0.5
        cx *= 2
        cy *= 2
    return total / norm


def thicken(mask, rx, ry):
    """Square-cornered thickening, so the corners stay sharp (a round brush would turn the letters to dough)."""
    out = mask.copy()
    for dx in range(-rx, rx + 1):
        out = np.maximum(out, np.roll(mask, dx, axis=1))
    wide = out.copy()
    for dy in range(-ry, ry + 1):
        out = np.maximum(out, np.roll(wide, dy, axis=0))
    return out


def big_line():
    """The four big letters as one mask, and the box they fill."""
    font = ImageFont.truetype(os.path.join(FONTS, "NotoSansSC-Regular.otf"), SIZE)
    cell = int(SIZE * NARROW)
    total = cell * len(MAIN) + GAP * (len(MAIN) - 1)
    left, top = (W - total) // 2, 300
    mask = np.zeros((H, W), np.float32)
    for i, ch in enumerate(MAIN):
        glyph = Image.new("L", (SIZE + 80, SIZE + 200), 0)
        ImageDraw.Draw(glyph).text((40, 20), ch, font=font, fill=255)
        box = glyph.getbbox()
        glyph = glyph.crop(box).resize((cell - 2 * THICK_X, SIZE - 30), Image.LANCZOS)
        x = left + i * (cell + GAP) + THICK_X
        part = np.asarray(glyph, np.float32) / 255
        mask[top:top + part.shape[0], x:x + part.shape[1]] = part
    mask = thicken((mask > 0.5).astype(np.float32), THICK_X, THICK_Y)
    mask = np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255
    return mask, (left, top - THICK_Y, left + total, top + SIZE - 30 + THICK_Y)


def big_line_latin():
    """The English big line: drawn as one run of capitals, squeezed to the same width as the Chinese one."""
    size, wide, tall, top = 430, 1560, 330, 400
    font = ImageFont.truetype(os.path.join(FONTS, "NotoSansSC-Regular.otf"), size)
    run = Image.new("L", (size * len(EN_MAIN), size + 200), 0)
    ImageDraw.Draw(run).text((40, 20), EN_MAIN, font=font, fill=255)
    run = run.crop(run.getbbox()).resize((wide - 2 * THICK_X, tall), Image.LANCZOS)
    left = (W - wide) // 2
    mask = np.zeros((H, W), np.float32)
    part = np.asarray(run, np.float32) / 255
    mask[top:top + tall, left + THICK_X:left + THICK_X + part.shape[1]] = part
    mask = thicken((mask > 0.5).astype(np.float32), THICK_X, THICK_Y)
    mask = np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255
    return mask, (left, top - THICK_Y, left + wide, top + tall + THICK_Y)


def small_line_latin(box):
    """The English small line, in spaced capitals, with the same rule and tick after it."""
    image = Image.new("L", (W, H), 0)
    draw = ImageDraw.Draw(image)
    font = ImageFont.truetype(os.path.join(FONTS, "NotoSerifSC-Regular.otf"), 76)
    x, y = box[0] + 6, box[1] - 140
    for ch in EN_SUB:
        draw.text((x, y), ch, font=font, fill=255)
        x += draw.textlength(ch, font=font) + 16
    rule = y + 58
    draw.line((x + 14, rule, box[2] - 4, rule), fill=255, width=4)
    draw.line((box[2] - 4, rule - 22, box[2] - 4, rule + 22), fill=255, width=4)
    return np.asarray(image, np.float32) / 255


def small_line(box):
    """怪谈研究会的 above the big line at its left, then a rule out to the big line's right edge with a tick at the end."""
    image = Image.new("L", (W, H), 0)
    draw = ImageDraw.Draw(image)
    font = ImageFont.truetype(os.path.join(FONTS, "NotoSerifSC-Regular.otf"), 84)
    x, y = box[0] + 6, box[1] - 150
    for ch in SUB:
        draw.text((x, y), ch, font=font, fill=255)
        x += 84 + 30
    rule = y + 62
    draw.line((x + 10, rule, box[2] - 4, rule), fill=255, width=4)
    draw.line((box[2] - 4, rule - 22, box[2] - 4, rule + 22), fill=255, width=4)
    return np.asarray(image, np.float32) / 255


def scratches(count, box):
    """Thin lines where the print has been scraped off: most run the same way, a few go their own."""
    image = Image.new("L", (W, H), 0)
    draw = ImageDraw.Draw(image)
    for i in range(count):
        x = RNG.uniform(box[0] - 40, box[2] + 40)
        y = RNG.uniform(box[1] - 30, box[3] + 30)
        angle = math.radians(RNG.normal(58, 9) if RNG.random() < 0.7 else RNG.uniform(0, 180))
        length = float(np.clip(RNG.lognormal(4.4, 0.8), 20, 620))
        dx, dy = math.cos(angle) * length / 2, math.sin(angle) * length / 2
        draw.line((x - dx, y - dy, x + dx, y + dy), fill=int(RNG.uniform(120, 255)), width=1 if RNG.random() < 0.6 else int(RNG.uniform(2, 4)))
    return np.asarray(image.filter(ImageFilter.GaussianBlur(0.6)), np.float32) / 255


def spatter(count, box):
    """Flecks of the same red thrown clear of the letters."""
    image = Image.new("L", (W, H), 0)
    draw = ImageDraw.Draw(image)
    for _ in range(count):
        x = RNG.uniform(box[0] - 70, box[2] + 90)
        y = RNG.uniform(box[1] - 60, box[3] + 80)
        r = float(np.clip(RNG.lognormal(0.7, 0.6), 1.2, 7))
        draw.ellipse((x - r, y - r * RNG.uniform(0.8, 1.6), x + r, y + r * RNG.uniform(0.8, 1.6)), fill=255)
    return np.asarray(image.filter(ImageFilter.GaussianBlur(0.7)), np.float32) / 255


def worn(mask, box, amount, chipped=True):
    """Takes the print off in chips along the edges, in rubbed patches inside, in pinholes and along scratches."""
    soft = np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(7)), np.float32) / 255
    edge = 4 * soft * (1 - soft)                       # 1 along the outline, 0 well inside or outside
    chips = fbm(W, H, 70, 3)
    rubbed = fbm(W, H, 26, 5)
    grit = RNG.random((H, W)).astype(np.float32)
    keep = np.ones((H, W), np.float32)
    if chipped:
        keep *= 1 - ((chips < 0.33 + 0.05 * amount) & (edge > 0.5)).astype(np.float32)
    patch = np.clip((0.27 + 0.05 * amount - rubbed) * 12, 0, 1)
    keep *= 1 - patch * (grit > 0.5)                   # rubbed thin: half the grains gone
    holes = (grit > 1 - 0.003 * amount).astype(np.uint8) * 255
    holes = np.asarray(Image.fromarray(holes).filter(ImageFilter.MaxFilter(3)), np.float32) / 255
    keep *= 1 - holes
    keep *= 1 - np.clip(scratches(int(90 * amount), box) * 1.6, 0, 1)
    return mask * keep


def main():
    english = "--en" in sys.argv
    args = [a for a in sys.argv[1:] if a != "--en"]
    out = OUT.replace("ui_logo.png", "ui_logo_en.png") if english else OUT
    big, box = big_line_latin() if english else big_line()
    small = small_line_latin(box) if english else small_line(box)
    alpha = np.maximum(worn(big, box, 1.0), worn(small, box, 0.25, chipped=False) * 0.95)
    alpha = np.maximum(alpha, spatter(20, box) * 0.9)
    tone = 0.82 + 0.3 * fbm(W, H, 9, 4)                 # the red is not one flat ink
    rgb = np.clip(RED[None, None, :] * tone[..., None], 0, 1)
    data = np.dstack([rgb, np.clip(alpha, 0, 1)[..., None]])
    os.makedirs(os.path.dirname(out), exist_ok=True)
    Image.fromarray((data * 255 + 0.5).astype(np.uint8), "RGBA").save(out)
    print(os.path.basename(out), W, "x", H)
    if args:
        sheet = np.zeros((H, W, 3), np.float32)
        sheet[...] = np.array([0.03, 0.035, 0.045])
        a = data[..., 3:4]
        sheet = sheet * (1 - a) + data[..., :3] * a
        Image.fromarray((sheet * 255).astype(np.uint8)).resize((W // 2, H // 2), Image.LANCZOS).save(args[0])


if __name__ == "__main__":
    main()
