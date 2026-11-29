"""Texture for Yuka's rolled ghost-story magazine (art bible 6.1: 后裤袋插着卷起来的怪谈杂志).

python -I explorer_magazine.py <out.png>
1024 x 1024: front cover (0,0)-(512,724), back cover ad (512,0)-(1024,724), page edges (0,744)-(1024,1024).
Made-up 1998 monthly "幽冥通信"; no real titles or brands. No large red areas (red is kept for the ghost and key
items). Text is rasterised from the Windows font Yu Gothic (only the picture ships, not the font).
"""
import math
import random
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

W = 1024
COVER = (512, 724)
FONT_B = "C:/Windows/Fonts/YuGothB.ttc"
FONT_M = "C:/Windows/Fonts/YuGothM.ttc"


def font(path, size):
    return ImageFont.truetype(path, size)


def grain(im, amount, seed):
    rnd = random.Random(seed)
    px = im.load()
    w, h = im.size
    for y in range(h):
        for x in range(w):
            r, g, b = px[x, y][:3]
            n = rnd.randint(-amount, amount)
            px[x, y] = (max(0, min(255, r + n)), max(0, min(255, g + n)), max(0, min(255, b + n)))
    return im


def photo(w, h):
    """Grainy black-and-white snapshot: a dark tatami room, a shoji door, a pale blur in the doorway."""
    im = Image.new("L", (w, h), 18)
    d = ImageDraw.Draw(im)
    for y in range(h):
        d.line([(0, y), (w, y)], fill=int(14 + 30 * (y / h) ** 1.5))
    sx0, sy0, sx1, sy1 = int(w * 0.30), int(h * 0.10), int(w * 0.80), int(h * 0.78)
    d.rectangle([sx0, sy0, sx1, sy1], fill=62)
    for i in range(1, 4):
        x = sx0 + (sx1 - sx0) * i // 4
        d.line([(x, sy0), (x, sy1)], fill=30, width=3)
    for j in range(1, 7):
        y = sy0 + (sy1 - sy0) * j // 7
        d.line([(sx0, y), (sx1, y)], fill=30, width=3)
    d.rectangle([sx0, sy0, sx1, sy1], outline=22, width=6)
    gap = int(w * 0.07)
    d.rectangle([sx0 + (sx1 - sx0) // 2 - gap // 2, sy0, sx0 + (sx1 - sx0) // 2 + gap // 2, sy1], fill=8)
    blur = Image.new("L", (w, h), 0)
    bd = ImageDraw.Draw(blur)
    cx = sx0 + (sx1 - sx0) // 2
    bd.ellipse([cx - 26, int(h * 0.22), cx + 26, int(h * 0.36)], fill=150)
    bd.rectangle([cx - 20, int(h * 0.33), cx + 20, int(h * 0.70)], fill=110)
    blur = blur.filter(ImageFilter.GaussianBlur(14))
    im = Image.composite(Image.new("L", (w, h), 200), im, blur)
    d = ImageDraw.Draw(im)
    for y in range(int(h * 0.80), h):
        d.line([(0, y), (w, y)], fill=int(40 + 25 * ((y - h * 0.8) / (h * 0.2))))
    for k in range(9):
        x = int(-w * 0.2 + k * w * 0.18)
        d.line([(x, h), (x + int(w * 0.25), int(h * 0.80))], fill=28, width=2)
    im = im.filter(ImageFilter.GaussianBlur(1.2)).convert("RGB")
    return grain(im, 22, 7)


def front():
    w, h = COVER
    im = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(im)
    for y in range(h):
        t = y / h
        d.line([(0, y), (w, y)], fill=(int(24 - 14 * t), int(16 - 8 * t), int(32 - 20 * t)))
    d.text((22, 16), "月刊", font=font(FONT_B, 30), fill=(235, 235, 235))
    f = font(FONT_M, 22)
    s = "1998年11月号"
    d.text((w - 22 - d.textlength(s, font=f), 22), s, font=f, fill=(235, 235, 235))
    ft = font(FONT_B, 108)
    title = "幽冥通信"
    tx = (w - d.textlength(title, font=ft)) / 2
    d.text((tx + 4, 54 + 4), title, font=ft, fill=(0, 0, 0))
    d.text((tx, 54), title, font=ft, fill=(242, 208, 58))
    ph = photo(400, 320)
    frame = Image.new("RGB", (412, 332), (236, 232, 222))
    frame.paste(ph, (6, 6))
    frame = frame.rotate(-2.5, resample=Image.BICUBIC, expand=True, fillcolor=(0, 0, 0))
    mask = Image.new("L", (412, 332), 255).rotate(-2.5, resample=Image.BICUBIC, expand=True, fillcolor=0)
    im.paste(frame, ((w - frame.size[0]) // 2, 196), mask)
    d = ImageDraw.Draw(im)
    d.rectangle([0, 548, w, 606], fill=(92, 40, 128))
    fb = font(FONT_B, 42)
    s = "特集 開かずの蔵"
    d.text(((w - d.textlength(s, font=fb)) / 2, 552), s, font=fb, fill=(255, 255, 255))
    f2 = font(FONT_B, 25)
    d.text((26, 620), "読者投稿 本当にあった廃屋の話", font=f2, fill=(242, 208, 58))
    d.text((26, 654), "心霊写真 鑑定スペシャル", font=f2, fill=(235, 235, 235))
    d.text((26, 692), "定価580円", font=font(FONT_M, 18), fill=(200, 200, 200))
    rnd = random.Random(3)
    d.rectangle([396, 672, 494, 716], fill=(240, 240, 240))
    x = 400
    while x < 490:
        bw = rnd.choice((1, 1, 2, 3))
        d.rectangle([x, 676, x + bw - 1, 710], fill=(10, 10, 10))
        x += bw + rnd.choice((1, 2, 2, 3))
    return grain(im, 6, 11)


def back():
    w, h = COVER
    im = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(im)
    for y in range(h):
        t = y / h
        d.line([(0, y), (w, y)], fill=(int(120 + 120 * t), int(190 + 55 * t), int(235 + 15 * t)))
    d.rounded_rectangle([126, 150, 386, 470], radius=34, fill=(52, 58, 70))
    d.rounded_rectangle([150, 196, 362, 300], radius=10, fill=(150, 176, 120))
    d.text((176, 214), "0840", font=font(FONT_B, 64), fill=(40, 52, 36))
    for i, cx in enumerate((190, 256, 322)):
        d.ellipse([cx - 22, 360, cx + 22, 404], fill=(88, 96, 110))
    fb = font(FONT_B, 46)
    s = "いつでも、つながる。"
    d.text(((w - d.textlength(s, font=fb)) / 2, 520), s, font=fb, fill=(30, 50, 90))
    f = font(FONT_M, 22)
    for i, s in enumerate(("数字で伝える、きみの気持ち。", "新色 5色そろいました")):
        d.text(((w - d.textlength(s, font=f)) / 2, 600 + i * 34), s, font=f, fill=(40, 60, 100))
    return grain(im, 5, 13)


def edges(w, h):
    im = Image.new("RGB", (w, h), (232, 226, 208))
    d = ImageDraw.Draw(im)
    rnd = random.Random(5)
    for y in range(0, h, 3):
        c = rnd.choice(((200, 194, 178), (214, 208, 192), (190, 184, 170), (160, 120, 170), (226, 220, 204)))
        d.line([(0, y), (w, y)], fill=c)
    return im


def main():
    out = sys.argv[1]
    tex = Image.new("RGB", (W, W), (40, 36, 44))
    tex.paste(front(), (0, 0))
    tex.paste(back(), (512, 0))
    tex.paste(edges(W, W - 744), (0, 744))
    tex.save(out)
    print("magazine", out, tex.size)


if __name__ == "__main__":
    main()
