"""Packs the Blender item bakes for URP and tiles the review sheet (2026-11-24). System Python + Pillow:

  python -I item_pack.py <project root> [blender log] [Model ...] [--tag=<sheet suffix>]

For every Assets/_Art/Source~/Items/bake/<Model>/ (from item_build.py) writes
  Assets/_Art/Textures/Items/<Short>/T_<Short>_Base.png    sRGB base colour
  Assets/_Art/Textures/Items/<Short>/T_<Short>_Normal.png  OpenGL tangent normal (import as Normal map)
  Assets/_Art/Textures/Items/<Short>/T_<Short>_Mask.png    R metallic, G occlusion, B 0, A smoothness (1 - rough):
                                                           linear, used as both _MetallicGlossMap and _OcclusionMap
<Short> is the model name without "Item_" (Hatch_ExitChain keeps its name).
Then tiles Source~/Items/review/<Model>_<n>.png plus each base atlas into
  Docs/screenshots/items/items_review_<date>.jpg
"""
import datetime
import os
import re
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = os.path.abspath(sys.argv[1])
LOG = sys.argv[2] if len(sys.argv) > 2 else None
ART = os.path.join(ROOT, "Assets", "_Art")
SRC = os.path.join(ART, "Source~", "Items")
BAKE = os.path.join(SRC, "bake")
REVIEW = os.path.join(SRC, "review")
OUT = os.path.join(ART, "Textures", "Items")
SHEET_DIR = os.path.join(ROOT, "Docs", "screenshots", "items")

ORDER = [
    ("Item_WhiteWoodenStake", "白木桩（弱点）"),
    ("Item_Flashlight", "手电筒"),
    ("Item_GateKey", "大门钥匙 + 表門木牌"),
    ("Item_Pliers", "老虎钳（断线钳）"),
    ("Item_Diary_Notebook", "日记 0：线装本"),
    ("Item_Diary_Letter", "日记 1：信"),
    ("Item_Diary_Calendar", "日记 2：日历页"),
    ("Item_Diary_Photo", "日记 3：照片"),
    ("Item_RustyChain", "生锈的锁链 + 御札（弱点）"),
    ("Hatch_ExitChain", "秘密出口：锁链 ×2 + 挂锁 + 骑马钉"),
    ("Item_Gasoline", "汽油罐（弱点）"),
    # second batch, 2026-11-28
    ("Item_Ofuda", "符纸"),
    ("Item_Bucket", "打捞部件：木桶"),
    ("Item_Rope", "打捞部件：绳子"),
    ("Item_Pulley", "打捞部件：滑轮"),
    ("Item_Matches", "火柴"),
    ("Item_Firewood", "一抱柴"),
    ("Item_Radio", "对讲机"),
    ("Item_Remains", "尸骨布包"),
    ("Item_Bag_Zuda", "包 1：頭陀袋"),
    ("Item_Bag_Shingen", "包 2：信玄袋"),
]
ONLY = [a for a in sys.argv[3:] if not a.startswith("--")]          # optional: pack and tile only these models
TAG = next((a[6:] for a in sys.argv[3:] if a.startswith("--tag=")), "")


def short(model):
    return model[5:] if model.startswith("Item_") else model


def pack(model):
    d = os.path.join(BAKE, model)
    s = short(model)
    od = os.path.join(OUT, s)
    os.makedirs(od, exist_ok=True)
    base = Image.open(os.path.join(d, "base.png")).convert("RGB")
    base.save(os.path.join(od, f"T_{s}_Base.png"), optimize=True)
    Image.open(os.path.join(d, "normal.png")).convert("RGB").save(os.path.join(od, f"T_{s}_Normal.png"), optimize=True)
    metal = Image.open(os.path.join(d, "metal.png")).convert("L")
    ao = Image.open(os.path.join(d, "ao.png")).convert("L")
    smooth = ImageChops.invert(Image.open(os.path.join(d, "rough.png")).convert("L"))
    zero = Image.new("L", base.size, 0)
    Image.merge("RGBA", (metal, ao, zero, smooth)).save(os.path.join(od, f"T_{s}_Mask.png"), optimize=True)
    return base


def stats_from_log():
    out = {}
    if not LOG or not os.path.exists(LOG):
        return out
    for line in open(LOG, encoding="utf-8", errors="replace"):
        m = re.match(r"((?:Item|Hatch)_\w+): (\d+) tris, size (\([^)]*\)|-)", line)
        if m:
            out[m.group(1)] = (int(m.group(2)), m.group(3))
    return out


def font(px):
    for f in ("msyh.ttc", "msyhbd.ttc", "YuGothM.ttc", "meiryo.ttc", "arial.ttf"):
        p = os.path.join(os.environ.get("WINDIR", "C:/Windows"), "Fonts", f)
        if os.path.exists(p):
            return ImageFont.truetype(p, px)
    return ImageFont.load_default()


def main():
    stats = stats_from_log()
    T, G, LAB, PER_ROW = 320, 10, 46, 2
    blocks = []
    for model, label in ORDER:
        if ONLY and model not in ONLY:
            continue
        if not os.path.isdir(os.path.join(BAKE, model)):
            print("missing bake:", model)
            continue
        base = pack(model)
        tiles = []
        for i in range(3):
            p = os.path.join(REVIEW, f"{model}_{i}.png")
            tiles.append(Image.open(p).convert("RGB").resize((T, T), Image.LANCZOS) if os.path.exists(p) else None)
        tiles.append(base.resize((T, T), Image.LANCZOS))
        blocks.append((model, label, tiles))
        print("packed", model)
    rows = (len(blocks) + PER_ROW - 1) // PER_ROW
    bw = 4 * T + 3 * G
    W = PER_ROW * bw + (PER_ROW + 1) * G * 3
    H = rows * (T + LAB + G * 2) + G * 2
    sheet = Image.new("RGB", (W, H), (24, 24, 26))
    dr = ImageDraw.Draw(sheet)
    f1, f2 = font(22), font(15)
    for k, (model, label, tiles) in enumerate(blocks):
        r, c = divmod(k, PER_ROW)
        x0 = G * 3 + c * (bw + G * 3)
        y0 = G * 2 + r * (T + LAB + G * 2)
        st = stats.get(model)
        dr.text((x0, y0 + 2), label, fill=(235, 232, 225), font=f1)
        info = model
        if st:
            nums = re.findall(r"[-\d.]+", st[1]) if st[1] != "-" else []
            size = " × ".join(f"{float(v) * 100:.1f}" for v in nums) + " cm" if nums else "placed on the hatch"
            info += f"   {st[0]:,} tris   {size}"
        dr.text((x0, y0 + 28), info, fill=(150, 150, 150), font=f2)
        for i, t in enumerate(tiles):
            x = x0 + i * (T + G)
            if t is None:
                dr.rectangle([x, y0 + LAB, x + T - 1, y0 + LAB + T - 1], outline=(60, 60, 60))
            else:
                sheet.paste(t, (x, y0 + LAB))
        dr.text((x0 + 3 * (T + G) + 6, y0 + LAB + T - 22), "base atlas", fill=(255, 255, 255), font=f2)
    os.makedirs(SHEET_DIR, exist_ok=True)
    p = os.path.join(SHEET_DIR, f"items_review_{datetime.date.today().isoformat()}{'_' + TAG if TAG else ''}.jpg")
    sheet.save(p, quality=88)
    print("sheet", p, sheet.size)


main()
