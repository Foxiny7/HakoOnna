# Build the V1.4 batch-1 review contact sheets from Docs/screenshots/detail/v14_* into Docs/screenshots/v14/.
import csv, os, sys
from PIL import Image, ImageDraw, ImageFont
sys.stdout.reconfigure(encoding="utf-8", errors="replace")

proj = r"D:\UnityProject\HakoOnna"
src = os.path.join(proj, "Docs", "screenshots", "detail")
dst = os.path.join(proj, "Docs", "screenshots", "v14")
os.makedirs(dst, exist_ok=True)
FONT = "C:/Windows/Fonts/msyh.ttc"
f_lab = ImageFont.truetype(FONT, 20)
f_big = ImageFont.truetype(FONT, 26)
f_tag = ImageFont.truetype(FONT, 22)

KINDS = [("Oshiire", "押入れ"), ("YofukuTansu", "洋服箪笥"), ("Tansu", "箪笥"), ("ChaTansu", "茶箪笥"),
         ("GetaBako", "下駄箱"), ("Nagamochi", "長持"), ("Tsuzura", "葛籠"), ("Komebitsu", "米びつ")]
AREAS = [("Forecourt", "门前", "F"), ("MainGarden", "主庭园", "M"), ("BackYard", "后院", "B")]
AREA_RGB = {"Forecourt": (255, 140, 26), "BackYard": (51, 255, 115), "MainGarden": (255, 64, 204)}

def load(name):
    p = os.path.join(src, name + ".png")
    return Image.open(p).convert("RGB") if os.path.exists(p) else None

def ringed(img, tw, th, crop=(260, 146)):
    """Eye-level key shot: the camera looks straight at the key, so it sits in the image centre.
    Downscale to the tile, ring the centre, and paste a 1:1 crop of the centre in the bottom-right corner."""
    if img is None:
        return None
    W, H = img.size
    cw, ch = crop
    inset = img.crop((W // 2 - cw // 2, H // 2 - ch // 2, W // 2 + cw // 2, H // 2 + ch // 2))
    out = img.resize((tw - 4, th - 4), Image.LANCZOS)
    d = ImageDraw.Draw(out)
    cx, cy, r = out.width / 2, out.height / 2, 16
    d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=(255, 215, 0), width=2)
    ix, iy = out.width - cw - 6, out.height - ch - 6
    out.paste(inset, (ix, iy))
    d.rectangle((ix - 2, iy - 2, ix + cw + 1, iy + ch + 1), outline=(255, 215, 0), width=2)
    d.text((ix + 4, iy + 2), "放大 2.5×", font=f_lab, fill=(255, 215, 0), stroke_width=2, stroke_fill=(0, 0, 0))
    return out

def sheet(tiles, cols, tw, th, title, out):
    """tiles: list of (image or None, label)."""
    lab = 30
    rows = (len(tiles) + cols - 1) // cols
    W, H = cols * tw, 44 + rows * (th + lab)
    im = Image.new("RGB", (W, H), (18, 18, 20))
    d = ImageDraw.Draw(im)
    d.text((12, 8), title, font=f_big, fill=(235, 235, 235))
    for i, (img, label) in enumerate(tiles):
        x, y = (i % cols) * tw, 44 + (i // cols) * (th + lab)
        if img is not None:
            im.paste(img if img.size == (tw - 4, th - 4) else img.resize((tw - 4, th - 4), Image.LANCZOS), (x + 2, y + 2))
        else:
            d.rectangle((x + 2, y + 2, x + tw - 3, y + th - 3), outline=(120, 40, 40))
            d.text((x + 12, y + 12), "（没有这张）", font=f_lab, fill=(200, 90, 90))
        d.text((x + 6, y + th + 2), label, font=f_lab, fill=(220, 220, 220))
    im.save(os.path.join(dst, out), quality=87, optimize=True)
    print("wrote", out, im.size)

# 1. 上锁：每种容器 补光 / 游戏光
tiles = []
for k, jp in KINDS:
    tiles.append((load(f"v14_lock_{k}"), f"{jp} {k} · 补光"))
    tiles.append((load(f"v14_lockmood_{k}"), f"{jp} · 游戏光（雾 + 手电）"))
sheet(tiles, 4, 480, 270, "V1.4 第 1 批 · 上锁的样子（8 种容器）", "v14_locks.jpg")

# 2. 开锁动画
frames = [("0locked", "挂着"), ("010", "0.10 s 锁梁弹开"), ("024", "0.24 s 往下掉"), ("042", "0.42 s 快落地"), ("090", "0.90 s 躺在地上")]
tiles = []
for k, jp in [("Nagamochi", "長持"), ("YofukuTansu", "洋服箪笥"), ("Tansu", "箪笥")]:
    for f, fl in frames:
        tiles.append((load(f"v14_unlock_{k}_{f}"), f"{jp} · {fl}"))
sheet(tiles, 5, 384, 216, "V1.4 第 1 批 · 开锁动画（長持搭扣往下翻 / 洋服箪笥搭扣往旁边转 / 箪笥竖铁闩；之后 0.16 s 缩没）", "v14_unlock.jpg")

# 3. 摆放点：每局按东西的大小随机摆，拍两局（每局放的东西见 v14_slots.tsv）；板子 = 东西的占地
round_path = os.path.join(src, "v14_slots.tsv")
rounds = {r["round"]: r["items"] for r in csv.DictReader(open(round_path, encoding="utf-8"), delimiter="\t")} if os.path.exists(round_path) else {}
tiles = []
for k, jp in KINDS:
    for r, word in (("a", "一局"), ("b", "另一局")):
        tiles.append((load(f"v14_slots_{k}_{r}"), f"{jp} · {word}：{rounds.get(r, '')}".replace("（侧躺）", "")))
sheet(tiles, 4, 480, 270, "V1.4 第 1 批 · 一箱 3 件，每局随机摆（两局示例）：板子 = 东西的占地，黄 0 / 青 1 / 品红 2，红 = 侧躺的汽油罐", "v14_slots.jpg")

# 4. 钥匙点：俯视图标号 + 每个区 / 每层的游戏光视角
spots = list(csv.DictReader(open(os.path.join(src, "v14_keyspots.tsv"), encoding="utf-8"), delimiter="\t"))
plans = list(csv.DictReader(open(os.path.join(src, "v14_plans.tsv"), encoding="utf-8"), delimiter="\t"))
INDOOR_RGB = (26, 217, 255)
for f in [p for p in os.listdir(dst) if p.startswith("v14_keys_eye_")]:
    os.remove(os.path.join(dst, f))  # 屋里的近看图按张数分页，先清掉上次的
def short(s):
    """室外：F/M/B + 号；屋里：房间名 + 号。"""
    n = str(int(s["name"].rsplit("_", 1)[1]))
    if s["level"] == "out":
        return next(t for a, _, t in AREAS if a == s["area"]) + n
    return s["label"] + n
def color(s):
    return AREA_RGB.get(s["area"], INDOOR_RGB) if s["level"] == "out" else INDOOR_RGB
PLAN_TITLE = {"all": "整块院子（连一楼屋里）", "house1F": "屋里一楼（含土蔵）", "house2F": "屋里二楼（截在 7.0 m 高）"}
f_num = ImageFont.truetype(FONT, 17)
f_room = ImageFont.truetype(FONT, 24)
def on_floor(s):
    return s.get("kind") == "floor"
for pl in plans:
    img = load(pl["shot"])
    if img is None:
        print("missing", pl["shot"]); continue
    cx, cz, half = float(pl["cx"]), float(pl["cz"]), float(pl["half"])
    levels = set(pl.get("levels", "out").split(","))
    W, H = img.size
    d = ImageDraw.Draw(img)
    def to_px(x, z):
        return (x - cx) / half * (W / 2) + W / 2, H / 2 - (z - cz) / half * (H / 2)
    groups = {}
    for s in spots:
        if s["level"] not in levels: continue
        px, py = to_px(float(s["x"]), float(s["z"]))
        if not (0 <= px < W and 0 <= py < H): continue
        groups.setdefault((s["area"], s["label"], s["level"]), []).append((px, py))
        # 号码：台面上的用区 / 房间的颜色，空地上的用白色
        n = str(int(s["name"].rsplit("_", 1)[1]))
        d.text((px + 10, py - 24), n, font=f_num, fill=(245, 245, 245) if on_floor(s) else color(s), stroke_width=3, stroke_fill=(0, 0, 0))
    # 房间 / 区名写在这一组点的中间（一组一个，不跟着每个点写）
    for (area, label, level), pts in groups.items():
        mx, my = sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts)
        name = next((cn for a, cn, _ in AREAS if a == area), label) if level == "out" else label
        d.text((mx - 30, my + 6), f"{name} {len(pts)}", font=f_room, fill=(255, 235, 120), stroke_width=4, stroke_fill=(0, 0, 0))
    area = pl["shot"].replace("v14_keys_plan_", "")
    where = PLAN_TITLE.get(area) or next(cn for a, cn, _ in AREAS if a == area)
    title = ("钥匙点俯视：" if area == "house2F" else "钥匙点俯视（截在 3.5 m 高）：") + where
    d.text((16, 12), title, font=f_big, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
    d.text((16, 46), "球 = 台面上（号码带颜色），方块 = 空地上（号码白色）；黄字 = 房间 / 区和点数", font=f_lab, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
    img.save(os.path.join(dst, f"v14_keys_plan_{area}.jpg"), quality=87, optimize=True)
    print("wrote", f"v14_keys_plan_{area}.jpg")
def eye_tile(s):
    note = s["surface"].split(" · ")[0] if " · " in s["surface"] else (s["surface"].split(" / ")[-1] if s["surface"] else "")
    where = "地上" if on_floor(s) else f"台面 离地 {float(s['h']):.2f} m"
    if on_floor(s) and note.startswith("地上"):
        note = note[2:].lstrip("，")
    return (ringed(load(f"v14_key_{s['name']}"), 640, 360), f"{short(s)} · {where}{' · ' + note if note else ''}")
EYE_NOTE = "抽样，每个房间 / 区最多 3 个；游戏光：雾 + 手电；站在确认过够得着的位置，水平 0.7–1.3 m；黄圈里是约 15 cm 的铁钥匙 + 浅色木牌替身，没有闪光，右下角放大"
shot = [s for s in spots if s.get("shot", "1") == "1"]
tiles = [eye_tile(s) for s in shot if s["level"] == "out"]
if tiles:
    sheet(tiles, 3, 640, 360, f"钥匙点 · 院子（{EYE_NOTE}）", "v14_keys_eye_out.jpg")
PER_PAGE = 18
for level, cn in (("1F", "屋里一楼（含土蔵）"), ("2F", "屋里二楼")):
    group = [s for s in shot if s["level"] == level]
    pages = [group[i:i + PER_PAGE] for i in range(0, len(group), PER_PAGE)]
    for i, page in enumerate(pages):
        part = f" {i + 1}/{len(pages)}" if len(pages) > 1 else ""
        sheet([eye_tile(s) for s in page], 3, 640, 360, f"钥匙点 · {cn}{part}（{EYE_NOTE}）",
              f"v14_keys_eye_{level}{'_' + str(i + 1) if len(pages) > 1 else ''}.jpg")
