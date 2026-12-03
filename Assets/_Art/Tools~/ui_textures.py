"""Bakes the backings of the menus and the HUD (Docs/HakoOnna_UI_Proposal.md 11.6) from CC0 textures already in the
project: aged paper (ambientCG Paper006) for the grain, leak decals (ambientCG Leaking001/003) for the water marks.

    python ui_textures.py [preview.png]

Writes Assets/_Art/UI/Resources/UI/*.png (power-of-two sizes, straight alpha, colour kept under the transparent parts so
no dark fringe shows). With a path, also saves a sheet of all of them over a dark picture to look at.
"""
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

ART = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
EXTERNAL = os.path.join(ART, "Textures", "External", "ambientCG")
OUT = os.path.join(ART, "UI", "Resources", "UI")
RNG = np.random.default_rng(1998)


def smooth(edge0, edge1, x):
    t = np.clip((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def fbm(width, height, cells_x, cells_y, octaves=4):
    """Smooth noise 0..1: random grids scaled up and summed, each octave twice as fine and half as strong."""
    total = np.zeros((height, width), np.float32)
    weight, norm = 1.0, 0.0
    for _ in range(octaves):
        grid = RNG.random((max(2, int(cells_y) + 1), max(2, int(cells_x) + 1))).astype(np.float32)
        image = Image.fromarray((grid * 255).astype(np.uint8)).resize((width, height), Image.BICUBIC)
        total += np.asarray(image, np.float32) / 255.0 * weight
        norm += weight
        weight *= 0.5
        cells_x *= 2
        cells_y *= 2
    return total / norm


def paper_grain(width, height, offset=(0, 0)):
    """The fibres of the aged paper, about -1..1, with its large patches taken out."""
    paper = Image.open(os.path.join(EXTERNAL, "paper_aged", "paper_aged_diff.jpg")).convert("L")
    side = min(paper.size)
    scale = max(width, height) * 1.6 / side
    paper = paper.resize((int(paper.width * scale), int(paper.height * scale)), Image.LANCZOS)
    paper = paper.crop((offset[0], offset[1], offset[0] + width, offset[1] + height))
    fine = np.asarray(paper, np.float32) / 255.0
    coarse = np.asarray(paper.filter(ImageFilter.GaussianBlur(18)), np.float32) / 255.0
    grain = fine - coarse
    return grain / (np.abs(grain).max() + 1e-6)


def leak(name, width, height):
    """How much a leak decal covers, 0..1, stretched over the picture."""
    decal = Image.open(os.path.join(EXTERNAL, name, name + "_decal.png")).convert("RGBA")
    return np.asarray(decal.resize((width, height), Image.LANCZOS), np.float32)[..., 3] / 255.0


def grid(width, height):
    u = np.linspace(0.0, 1.0, width, dtype=np.float32)[None, :].repeat(height, 0)
    v = np.linspace(0.0, 1.0, height, dtype=np.float32)[:, None].repeat(width, 1)
    return u, v


def save(name, rgb, alpha):
    data = np.dstack([np.clip(rgb, 0, 1), np.clip(alpha, 0, 1)[..., None]])
    Image.fromarray((data * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, name + ".png"))
    return data


def edge_distance(width, height):
    x = np.arange(width, dtype=np.float32)[None, :].repeat(height, 0)
    y = np.arange(height, dtype=np.float32)[:, None].repeat(width, 1)
    return np.minimum(np.minimum(x, width - 1 - x), np.minimum(y, height - 1 - y))


def panel():
    """A sheet of old paper gone almost black with damp: under the settings, the seat list, a notice, the safe."""
    w = h = 1024
    grain = paper_grain(w, h)
    patches = fbm(w, h, 4, 4)
    marks = np.maximum(leak("Leaking001", w, h), leak("Leaking003", w, h)[:, ::-1] * 0.8)
    soft = np.asarray(Image.fromarray((marks * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(6)), np.float32) / 255
    value = 0.075 + grain * 0.045 + (patches - 0.5) * 0.06
    value *= 1.0 - soft * 0.6                       # where water ran the paper is darker
    value += np.clip(marks - soft, 0, 1) * 0.1      # and its dried edge a little lighter
    rgb = np.dstack([value * 0.94, value * 0.97, value * 1.1])
    ragged = fbm(w, h, 9, 9, 5)
    alpha = 0.97 * smooth(4.0, 70.0, edge_distance(w, h) + (ragged - 0.5) * 110.0)
    return save("ui_panel", rgb, alpha)


def heading():
    """A stroke of a wide brush, dark red going dry towards the right, with a pale line along its foot."""
    w, h = 1024, 128
    u, v = grid(w, h)
    grain = paper_grain(w, h, (300, 500))
    streaks = fbm(w, h, 3, 40, 3)
    ragged = fbm(w, h, 30, 6, 3)
    body = smooth(0.0, 0.2, v + (ragged - 0.5) * 0.18) * smooth(0.0, 0.16, (0.9 - v) + (ragged - 0.5) * 0.12)
    dry = 1.0 - smooth(0.3, 1.0, u) * smooth(0.72, 0.28, streaks) - smooth(0.62, 1.0, u) * 0.75
    start = smooth(0.0, 0.03, u + (ragged - 0.5) * 0.03)
    alpha = np.clip(body * dry * start, 0, 1) * 0.86
    tone = 0.75 + grain * 0.2 + (streaks - 0.5) * 0.35
    rgb = np.dstack([0.27 * tone, 0.03 * tone, 0.035 * tone])
    line = smooth(3.5, 0.0, np.abs(v * h - (h - 9.0))) * (1.0 - smooth(0.25, 0.98, u)) * start
    rgb = rgb * (1 - line[..., None]) + np.array([0.91, 0.88, 0.82]) * line[..., None]
    alpha = np.maximum(alpha, line * 0.85)
    return save("ui_heading", rgb, alpha)


def blood(name, w, h, reach):
    """A stain of blood behind what is chosen: thick and wet on the left, dragged out to the right, darker where
    its edge has dried. `reach` is how far along it stays whole."""
    u, v = grid(w, h)
    grain = paper_grain(w, h, (120, 80))
    blot = fbm(w, h, 9, 4, 4)
    streaks = fbm(w, h, 3, 30, 3)
    ragged = fbm(w, h, 26, 10, 3)
    body = 1.0 - np.maximum(np.abs(u - 0.5) * 2.0, 0.0) ** 9 - (np.abs(v - 0.5) * 2.0) ** 2.6
    amount = smooth(0.16, 0.5, body + (ragged - 0.5) * 0.6 + (blot - 0.5) * 0.3)
    amount *= 1.0 - smooth(reach, 1.0, u) * smooth(0.66, 0.3, streaks)
    amount *= 1.0 - smooth(reach + 0.25, 1.02, u) * 0.6
    wet = smooth(0.35, 0.75, blot)
    rgb = np.dstack([0.3 + 0.24 * wet, 0.012 + 0.025 * wet, 0.02 + 0.025 * wet]) * (0.9 + grain[..., None] * 0.18)
    rgb *= (0.45 + 0.55 * smooth(0.0, 0.75, amount))[..., None]
    return save(name, rgb, amount * 0.95)


def wash():
    """Ink let run into wet paper, behind the title: nearly black, with the pale tide line water leaves as it dries."""
    w, h = 1024, 512
    u, v = grid(w, h)
    grain = paper_grain(w, h, (40, 300))
    blot = fbm(w, h, 5, 3, 5)
    shape = 1.0 - ((u - 0.46) / 0.42) ** 2 - ((v - 0.5) / 0.36) ** 2 + (blot - 0.5) * 0.9
    amount = smooth(0.0, 0.34, shape)
    rim = smooth(0.0, 0.07, shape) * smooth(0.2, 0.07, shape)
    value = 0.02 + grain * 0.01 + rim * 0.04
    rgb = np.dstack([value * 0.95, value * 0.97, value * 1.08])
    return save("ui_wash", rgb, amount * 0.96)


def main():
    os.makedirs(OUT, exist_ok=True)
    made = {
        "ui_panel": panel(),
        "ui_heading": heading(),
        "ui_chosen": blood("ui_chosen", 512, 128, 0.55),
        "ui_chosen_row": blood("ui_chosen_row", 1024, 64, 0.4),
        "ui_wash": wash(),
    }
    for name, data in made.items():
        print(name, data.shape[1], "x", data.shape[0])
    if len(sys.argv) > 1:
        sheet = np.zeros((1300, 1100, 3), np.float32)
        sheet[...] = np.array([0.10, 0.11, 0.13])    # lighter than the game's night, to see the edges
        y = 20
        for name, data in made.items():
            scale = min(1.0, 1024 / data.shape[1], 400 / data.shape[0])
            image = Image.fromarray((data * 255).astype(np.uint8), "RGBA").resize(
                (int(data.shape[1] * scale), int(data.shape[0] * scale)), Image.LANCZOS)
            part = np.asarray(image, np.float32) / 255
            hh, ww = part.shape[:2]
            a = part[..., 3:4]
            sheet[y:y + hh, 20:20 + ww] = sheet[y:y + hh, 20:20 + ww] * (1 - a) + part[..., :3] * a
            y += hh + 20
        Image.fromarray((sheet[:y] * 255).astype(np.uint8)).save(sys.argv[1])


if __name__ == "__main__":
    main()
