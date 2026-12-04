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
    # fourth batch, 2026-11-29
    ("Item_Tonic", "提神药（気付け薬）"),
    ("Item_Omamori", "御守（お守り）"),
    ("Item_DipNeedle", "伏角计（古い伏角計）"),
    ("Item_BloodMirror", "血银镜（柄鏡）"),
    ("Item_Thermometer", "寒暖计（寒暖計）"),
    ("Item_MetalDetector", "金属探测仪"),
    ("Item_Nata", "柴刀（鉈）"),
    ("Item_Kama", "镰刀（鎌）"),
    ("Item_Bokken", "木刀"),
    ("Item_Shotgun", "猎枪（上下双管）"),
    ("Item_ShellBox", "散弹盒"),
    # fifth batch, 2026-12-01
    ("Item_PhotoFrame", "郁子的相框（写真立て）"),
    ("Item_Batteries", "电池（単1 两节）"),
    # sixth batch, 2026-12-01
    ("Item_Map", "地图（宅子的平面图，間取圖）"),
    # seventh batch, 2026-12-01
    ("Item_Trap", "捕兽夹（虎挟み）"),
    ("Item_TrapSprung", "捕兽夹：夹过以后（合上，坏了）"),
    ("Item_Film", "胶卷"),
    ("Item_CarKey", "直樹的车钥匙"),
    # eighth batch, 2026-12-02
    ("Item_Kokkuri", "狐狗狸的纸（こっくりさん，五个人的名字）"),
    # seventh batch, 2026-12-01
    ("Item_BoxKey", "普通钥匙（开容器）"),
    ("Item_RoomKey", "房间钥匙"),
    ("Item_GardenKey", "室外钥匙（玻璃拉门）"),
    # ninth batch, 2026-12-03
    ("Item_Diary_NotebookOpen", "日记本翻开（按 R 读的时候拿在手上）"),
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
    states_sheet(blocks, p)


def states_sheet(blocks, p):
    """Second sheet next to the first (<sheet>_states.jpg): the looks an item takes in play (the needle in the dark,
    blood on the mirror, the gun broken open), from item_build.py's <Model>_s<k>.png and <Model>_states.json."""
    import json
    T, G, LAB, CAP = 360, 10, 40, 30
    rows = []
    for model, label, _tiles in blocks:
        jp = os.path.join(REVIEW, f"{model}_states.json")
        if not os.path.exists(jp):
            continue
        with open(jp, encoding="utf-8") as f:
            caps = json.load(f)
        tiles = []
        for k, cap in enumerate(caps):
            ip = os.path.join(REVIEW, f"{model}_s{k}.png")
            if os.path.exists(ip):
                tiles.append((Image.open(ip).convert("RGB").resize((T, T), Image.LANCZOS), cap))
        if tiles:
            rows.append((label, tiles))
    if not rows:
        return None
    n = max(len(t) for _l, t in rows)
    W = G * 6 + n * T + (n - 1) * G
    H = G * 2 + len(rows) * (LAB + T + CAP + G * 2)
    sheet = Image.new("RGB", (W, H), (24, 24, 26))
    dr = ImageDraw.Draw(sheet)
    f1, f2 = font(22), font(16)
    for r, (label, tiles) in enumerate(rows):
        y0 = G * 2 + r * (LAB + T + CAP + G * 2)
        dr.text((G * 3, y0 + 4), label + "：状态", fill=(235, 232, 225), font=f1)
        for i, (im, cap) in enumerate(tiles):
            x = G * 3 + i * (T + G)
            sheet.paste(im, (x, y0 + LAB))
            dr.text((x + 2, y0 + LAB + T + 6), cap, fill=(200, 196, 188), font=f2)
    q = p.replace(".jpg", "_states.jpg")
    sheet.save(q, quality=88)
    print("states sheet", q, sheet.size)
    return q


main()
