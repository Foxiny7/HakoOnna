# 钥匙闪光预览（2026-12-01）：把 ArtSnapshot.ShootKeyGlint 拍的逐帧图拼成对比图和动图。
# 读 Docs/screenshots/detail/glint_*.png 和 glint_shots.tsv（每帧钥匙在画面里的像素位置），
# 写 Docs/screenshots/glint/glint_sheet.jpg（每种情况一行：整张不闪 / 整张最亮 / 放大的不闪和闪的几帧）
# 和 glint_<情况>.gif（左边整张、右边放大，30 帧/秒，闪完停一会儿再循环）。
# 用法：python -I Assets/_Art/Tools~/glint_sheets.py
import csv, os, sys
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
SRC = os.path.join(ROOT, "Docs", "screenshots", "detail")
OUT = os.path.join(ROOT, "Docs", "screenshots", "glint")
FONT = "C:/Windows/Fonts/msyh.ttc"
f_lab = ImageFont.truetype(FONT, 20)
f_big = ImageFont.truetype(FONT, 26)

LABEL = {
    "near": "地上，离 2.5 m，开手电",
    "table": "台面上，离 2.2 m，开手电",
    "mid": "地上，离 6 m，开手电",
    "far": "地上，离 12 m，开手电",
    "twinkle": "地上，离 3 m，不开手电（近处微闪，三成亮）",
    "box": "普通钥匙：地上，离 2.5 m，开手电",
    "room": "房间钥匙：台面上，离 2.2 m，开手电",
    "garden": "院子钥匙：院子地上，离 6 m，开手电",
}
ORDER = ["near", "table", "mid", "far", "twinkle", "box", "room", "garden"]

rows = {}
with open(os.path.join(SRC, "glint_shots.tsv"), encoding="utf-8") as f:
    for r in csv.DictReader(f, delimiter="\t"):
        rows.setdefault(r["case"], []).append(r)

os.makedirs(OUT, exist_ok=True)


def load(name):
    return Image.open(os.path.join(SRC, name + ".png")).convert("RGB")


def crop_box(r, dist):
    w = max(120, min(480, round(1000 / dist)))
    h = round(w * 9 / 16)
    x, y = float(r["px"]), float(r["py"])
    x0 = int(round(min(max(x - w / 2, 0), 1600 - w)))
    y0 = int(round(min(max(y - h / 2, 0), 900 - h)))
    return (x0, y0, x0 + w, y0 + h)


TW, TH = 480, 270
cases = [c for c in ORDER if c in rows]
sheet = Image.new("RGB", (40 + TW * 5 + 4 * 8, 70 + len(cases) * (TH + 58)), (18, 18, 20))
d = ImageDraw.Draw(sheet)
d.text((20, 16), "钥匙闪光预览：四角星（前五行大门钥匙，后三行三种新钥匙；游戏里的光和雾）：左两张是整张画面，右三张是放大的钥匙附近", font=f_big, fill=(235, 235, 235))
y = 70
for c in cases:
    fr = rows[c]
    off = next(r for r in fr if int(r["frame"]) < 0)
    flash = [r for r in fr if int(r["frame"]) >= 0]
    peak = max(flash, key=lambda r: float(r["level"]))
    mid = min(flash, key=lambda r: abs(float(r["t"]) - 0.14))
    dist = float(off["dist"])
    box = crop_box(off, dist)
    d.text((20, y), f"{LABEL.get(c, c)}　·　{off['spot']}", font=f_lab, fill=(220, 200, 150))
    y += 30
    tiles = [
        (load(off["name"]).resize((TW, TH), Image.LANCZOS), "整张：不闪"),
        (load(peak["name"]).resize((TW, TH), Image.LANCZOS), f"整张：最亮（{float(peak['t']):.2f} 秒）"),
        (load(off["name"]).crop(box).resize((TW, TH), Image.LANCZOS), "放大：不闪"),
        (load(peak["name"]).crop(box).resize((TW, TH), Image.LANCZOS), "放大：最亮"),
        (load(mid["name"]).crop(box).resize((TW, TH), Image.LANCZOS), f"放大：{float(mid['t']):.2f} 秒（在缩回去）"),
    ]
    x = 20
    for img, cap in tiles:
        sheet.paste(img, (x, y))
        d.rectangle((x, y + TH - 26, x + 220, y + TH), fill=(0, 0, 0))
        d.text((x + 6, y + TH - 25), cap, font=f_lab, fill=(240, 240, 240))
        x += TW + 8
    y += TH + 28
sheet.save(os.path.join(OUT, "glint_sheet.jpg"), quality=90)

# 动图：左边整张（640×360，框出放大的地方），右边放大（360×360）
for c in cases:
    fr = sorted(rows[c], key=lambda r: int(r["frame"]))
    off = fr[0]
    dist = float(off["dist"])
    x0, y0, x1, y1 = crop_box(off, dist)
    side = y1 - y0
    cx = (x0 + x1) // 2
    sq = (max(0, cx - side // 2), y0, max(0, cx - side // 2) + side, y1)
    frames = []
    seq = [off] * 9 + fr[1:] + [off] * 24
    for r in seq:
        img = load(r["name"])
        full = img.resize((640, 360), Image.LANCZOS)
        fd = ImageDraw.Draw(full)
        k = 640 / 1600
        fd.rectangle((sq[0] * k, sq[1] * k, sq[2] * k, sq[3] * k), outline=(200, 170, 90), width=1)
        zoom = img.crop(sq).resize((360, 360), Image.LANCZOS)
        canvas = Image.new("RGB", (640 + 8 + 360, 360 + 34), (18, 18, 20))
        canvas.paste(full, (0, 34))
        canvas.paste(zoom, (648, 34))
        ImageDraw.Draw(canvas).text((8, 4), LABEL.get(c, c), font=f_lab, fill=(220, 200, 150))
        frames.append(canvas.quantize(colors=255, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE))
    durations = [30 if i % 3 != 1 else 40 for i in range(len(frames))]
    frames[0].save(os.path.join(OUT, f"glint_{c}.gif"), save_all=True, append_images=frames[1:], duration=durations, loop=0, optimize=False)

print("glint sheets:", ", ".join(cases), "->", OUT)
