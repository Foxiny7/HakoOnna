"""Review sheets for explorer_inspect.py and explorer_rig.py renders.

python -I explorer_sheets.py <review_dir>
  <Name>_sheet.jpg  front | own left side | back | own right side, then head front | head 3/4 | left hand | right hand
python -I explorer_sheets.py <review_dir> fit
  fit_compare.jpg   Tripo proportions above, shared skeleton below, same scale, with the changes per person
  fit_crouch.jpg    the same crouch on all five, 3/4 above and from the side below
python -I explorer_sheets.py <review_dir> details
  details_faces_front.jpg / details_faces_34.jpg   face smoothing before / after, textured and clay
  details_glasses.jpg / details_cuffs.jpg / details_magazine.jpg   the three props from explorer_details.py
python -I explorer_sheets.py <review_dir> hands
  details_hands.jpg   old and new hands per person and two first-person views (explorer_hands.py)
python -I explorer_sheets.py <review_dir> wrist
  details_wrist.jpg   the reference picture and the new watch / scrunchie beside it (explorer_wrist.py, tag final;
                      references in ../refs)
"""
import json
import os
import sys

from PIL import Image, ImageDraw, ImageFont

NAMES = ["Daisuke", "Miho", "Kenta", "Yuka", "Naoki"]


def font(sz=15):
    for f in ("C:/Windows/Fonts/msyh.ttc", "C:/Windows/Fonts/consola.ttf"):
        try:
            return ImageFont.truetype(f, sz)
        except Exception:
            pass
    return ImageFont.load_default()


def main():
    d = sys.argv[1]
    rep = json.load(open(os.path.join(d, "report.json"), encoding="utf-8"))
    for n in NAMES:
        if n not in rep:
            continue
        r = rep[n]
        top = [("front", "正面"), ("left", "人物左侧"), ("back", "背面"), ("right", "人物右侧")]
        bot = [("head_front", "脸"), ("head_34", "脸 3/4"), ("hand_L", "左手"), ("hand_R", "右手")]
        W, cap = 1080, 26
        im = Image.new("RGB", (W, cap + 540 + 270 + 18), (24, 24, 26))
        dr = ImageDraw.Draw(im)
        f, fs = font(16), font(13)
        a = r["armature"]
        tex = r["materials"][0]["images"][0]["size"] if r["materials"] and r["materials"][0]["images"] else "?"
        dr.text((8, 4), "%s | %d 三角面 | 骨骼 %s | 贴图 %s | 导出高度 %.2f m" % (
            n, r["mesh"]["tris"], a["bones"] if a else "无", "x".join(map(str, tex)), r["measure"]["height"]),
            fill=(235, 235, 235), font=f)
        for i, (k, label) in enumerate(top):
            p = os.path.join(d, "%s_%s.png" % (n, k))
            if os.path.exists(p):
                im.paste(Image.open(p).convert("RGB").resize((270, 540), Image.LANCZOS), (i * 270, cap))
            dr.text((i * 270 + 6, cap + 4), label, fill=(255, 255, 160), font=fs)
        for i, (k, label) in enumerate(bot):
            p = os.path.join(d, "%s_%s.png" % (n, k))
            y = cap + 540 + 18
            if os.path.exists(p):
                im.paste(Image.open(p).convert("RGB").resize((270, 270), Image.LANCZOS), (i * 270, y))
            else:
                dr.text((i * 270 + 60, y + 120), "(没有骨骼，找不到手)", fill=(200, 120, 120), font=fs)
            dr.text((i * 270 + 6, y - 16), label, fill=(255, 255, 160), font=fs)
        out = os.path.join(d, "%s_sheet.jpg" % n)
        im.save(out, quality=90)
        print("sheet", out, im.size)


def ctext(dr, x, y, s, f, fill=(235, 235, 235)):
    dr.text((x - dr.textlength(s, font=f) / 2, y), s, fill=fill, font=f)


def fit_sheets(d):
    rep = json.load(open(os.path.join(d, "fit_report.json"), encoding="utf-8"))
    cols = rep["columns_px"]
    b = Image.open(os.path.join(d, "fit_before.png")).convert("RGB")
    a = Image.open(os.path.join(d, "fit_after.png")).convert("RGB")
    W, H = b.size
    top, gap = 40, 58
    im = Image.new("RGB", (W, top + H + 34 + H + gap), (24, 24, 26))
    dr = ImageDraw.Draw(im)
    f, fb, fs = font(20), font(17), font(14)
    yellow = (255, 255, 160)
    dr.text((12, 8), "统一骨骼前后（同一比例尺）：上排是 Tripo 原来的比例，下排是换到共用骨骼以后", fill=(235, 235, 235), font=f)
    im.paste(b, (0, top))
    dr.text((12, top + 8), "原来", fill=yellow, font=fb)
    for i, n in enumerate(NAMES):
        ctext(dr, cols[i], top + H + 6, n, fb)
    y2 = top + H + 34
    im.paste(a, (0, y2))
    dr.text((12, y2 + 8), "共用骨骼", fill=yellow, font=fb)
    for i, n in enumerate(NAMES):
        r = rep["models"][n]
        c = r["change_pct"]
        ctext(dr, cols[i], y2 + H + 4, "%s  眼睛 %.2f m  最高点 %.2f m" % (n, r["eye_mesh_m"], r["top_m"]), fs)
        ctext(dr, cols[i], y2 + H + 26, "腿 %+.0f%%  躯干 %+.0f%%  肩宽 %+.0f%%" % (c["leg"], c["torso"], c["shoulder_w"]),
              fs, (200, 200, 200))
    out = os.path.join(d, "fit_compare.jpg")
    im.save(out, quality=90)
    print("sheet", out, im.size)

    t = Image.open(os.path.join(d, "fit_crouch_34.png")).convert("RGB")
    sides = [Image.open(os.path.join(d, "fit_crouch_side_%s.png" % n)).convert("RGB") for n in NAMES]
    sw, sh = sides[0].size
    W = max(t.size[0], sw * len(NAMES))
    im = Image.new("RGB", (W, top + t.size[1] + sh + 30), (24, 24, 26))
    dr = ImageDraw.Draw(im)
    dr.text((12, 8), "同一个蹲姿（双手前伸）套在五个人身上：上面 3/4 视角，下面侧面", fill=(235, 235, 235), font=f)
    im.paste(t, ((W - t.size[0]) // 2, top))
    y = top + t.size[1]
    for i, (n, s) in enumerate(zip(NAMES, sides)):
        im.paste(s, (i * sw, y))
        ctext(dr, i * sw + sw / 2, y + sh + 4, n, fs)
    out = os.path.join(d, "fit_crouch.jpg")
    im.save(out, quality=90)
    print("sheet", out, im.size)


def tile(im, d, name, box, label=None, f=None):
    x, y, w, h = box
    p = os.path.join(d, name + ".png")
    if os.path.exists(p):
        im.paste(Image.open(p).convert("RGB").resize((w, h), Image.LANCZOS), (x, y))
    if label:
        ImageDraw.Draw(im).text((x + 6, y + 4), label, fill=(255, 255, 160), font=f)


def details_sheets(d):
    rep = json.load(open(os.path.join(d, "details_report.json"), encoding="utf-8"))
    f, fb, fs = font(20), font(16), font(14)
    c, top, lab = 300, 40, 110
    rows = [("before", "tex", "原来"), ("after", "tex", "平滑后"), ("before", "clay", "原来·素模"), ("after", "clay", "平滑后·素模")]
    for view, vname in (("front", "正面"), ("34", "3/4")):
        im = Image.new("RGB", (lab + c * len(NAMES), top + 26 + c * len(rows)), (24, 24, 26))
        dr = ImageDraw.Draw(im)
        dr.text((12, 8), "脸部平滑（%s）：只沿法线移动，贴图不滑动；眼睛、眉毛、嘴一起平滑，头发不动，最多 2.5 mm" % vname,
                fill=(235, 235, 235), font=f)
        for i, n in enumerate(NAMES):
            r = rep["faces"][n]
            ctext(dr, lab + i * c + c / 2, top + 2, "%s  平均移动 %.1f mm" % (n, r["moved_mean_mm"]), fs)
        for j, (tag, mode, label) in enumerate(rows):
            y = top + 26 + j * c
            dr.text((10, y + c / 2 - 10), label, fill=(255, 255, 160), font=fb)
            for i, n in enumerate(NAMES):
                tile(im, d, "face_%s_%s_%s_%s" % (n, tag, mode, view), (lab + i * c, y, c, c))
        out = os.path.join(d, "details_faces_%s.jpg" % view)
        im.save(out, quality=90)
        print("sheet", out, im.size)

    g = rep["glasses"]
    c = 360
    im = Image.new("RGB", (c * 5, top + c + 30), (24, 24, 26))
    dr = ImageDraw.Draw(im)
    dr.text((12, 8), "直樹的圆框眼镜：单独的物体 Naoki_Glasses，挂在头骨上（第一人称时跟头一起隐藏）", fill=(235, 235, 235), font=f)
    for i, (k, label) in enumerate((("front", "正面"), ("34", "3/4"), ("side", "侧面"), ("back34", "后侧（镜腿挂耳朵）"),
                                    ("bust", "1.4 米外"))):
        tile(im, d, "glasses_" + k, (i * c, top, c, c), label, fs)
    dr.text((12, top + c + 6), "镜片半径 %.1f mm，金属丝半径 %.2f mm，镜片离眼睛表面 %.0f mm，%d 三角面" % (
        g["lens_radius_mm"], g["wire_radius_mm"], g["lens_to_eye_surface_mm"], g["tris"]), fill=(200, 200, 200), font=fs)
    out = os.path.join(d, "details_glasses.jpg")
    im.save(out, quality=90)
    print("sheet", out, im.size)

    k = rep["cuffs"]["Left"]
    im = Image.new("RGB", (c * 4, top + c + 540 + 40), (24, 24, 26))
    dr = ImageDraw.Draw(im)
    dr.text((12, 8), "健太的罗纹袖口拉到手背一半：并进身体网格，第一人称能看到", fill=(235, 235, 235), font=f)
    for i, (n, label) in enumerate((("cuff_before_back", "原来 手背"), ("cuff_after_back", "现在 手背"),
                                    ("cuff_after_palm", "现在 手心"), ("cuff_after_thumb", "现在 拇指侧"))):
        tile(im, d, n, (i * c, top, c, c), label, fs)
    tile(im, d, "cuff_fp", ((c * 4 - 960) // 2, top + c + 10, 960, 540), "第一人称（相机 1.58 m，只显示手臂）", fs)
    h = k["old_hem_cm"]
    dr.text((12, top + c + 552), "原来的袖口只到手腕。现在比原来多盖：手背 %.1f cm（到指根的一半），小指一侧 %.1f cm，手心 %.1f cm，"
            "拇指一侧 %.1f cm（拇指露在外面）" % (k["ends_back_cm"] - h, k["ends_pinky_cm"] - h, k["ends_palm_cm"] - h,
                                    k["ends_thumb_cm"] - h), fill=(200, 200, 200), font=fs)
    out = os.path.join(d, "details_cuffs.jpg")
    im.save(out, quality=90)
    print("sheet", out, im.size)

    m = rep["magazine"]
    im = Image.new("RGB", (c + c * 3, top + c * 2 + 30), (24, 24, 26))
    dr = ImageDraw.Draw(im)
    dr.text((12, 8), "由香后裤袋里卷起来的怪谈杂志（并进身体网格，第二个材质）", fill=(235, 235, 235), font=f)
    tile(im, d, "mag_back_full", (0, top, c, c * 2), "背面", fs)
    for i, (n, label) in enumerate((("mag_back", "背面近看"), ("mag_side", "右侧"), ("mag_top", "上方"),
                                    ("mag_crouch_side", "蹲下 右侧"), ("mag_crouch_back", "蹲下 背面"))):
        tile(im, d, n, (c + (i % 3) * c, top + (i // 3) * c, c, c), label, fs)
    dr.text((12, top + c * 2 + 6), "A5 杂志长 %.0f cm，卷 %.2f 圈，半径 %.0f mm，露出口袋 %.0f cm，向后倾 %d°，向外倾 %.0f°" % (
        m["length_cm"], m["turns"], m["outer_radius_mm"], m["out_of_pocket_cm"], m["lean_back_deg"], m["lean_out_deg"]),
        fill=(200, 200, 200), font=fs)
    out = os.path.join(d, "details_magazine.jpg")
    im.save(out, quality=90)
    print("sheet", out, im.size)


def hands_sheet(d):
    """details_hands.jpg: per person the old hand, then the new ones in first person (relaxed, gripping) and close up.
    Images from explorer_hands.py: build (hands_before_*) and beauty <Explorers.blend> <review> final."""
    rep = json.load(open(os.path.join(d, "hands_report.json"), encoding="utf-8"))
    f, fb, fs = font(22), font(17), font(15)
    c, fw, top, lab = 300, 532, 44, 96
    cols = [("hands_before_%s_back", c, "原来的手"), ("beauty_final_%s_fp", fw, "第一人称 放松"), ("beauty_final_%s_fpgrip", fw, "第一人称 握拳"),
            ("beauty_final_%s_back", c, "手背"), ("beauty_final_%s_palm", c, "手心"), ("beauty_final_%s_fist", c, "握拳近看")]
    W = lab + sum(w for _, w, _ in cols)
    im = Image.new("RGB", (W, top + 26 + c * len(NAMES)), (24, 24, 26))
    dr = ImageDraw.Draw(im)
    dr.text((12, 8), "换成 MakeHuman 的手（CC0）：网格、关节、蒙皮和皮肤照片贴图都来自 MakeHuman，肤色调到各人原来的肤色；握拳用来检查蒙皮",
            fill=(235, 235, 235), font=f)
    x = lab
    for _, w, label in cols:
        ctext(dr, x + w / 2, top + 2, label, fb, (255, 255, 160))
        x += w
    for j, n in enumerate(NAMES):
        y = top + 26 + j * c
        r = rep["people"][n]
        dr.text((8, y + c / 2 - 22), n, fill=(235, 235, 235), font=fb)
        dr.text((8, y + c / 2 + 2), "女手" if r["hand"] == "female" else "男手", fill=(200, 200, 200), font=fs)
        x = lab
        for pat, w, _ in cols:
            tile(im, d, pat % n, (x, y, w, c))
            x += w
    out = os.path.join(d, "details_hands.jpg")
    im.save(out, quality=90)
    print("sheet", out, im.size)


def wrist_sheet(d):
    """details_wrist.jpg: per accessory the generated reference picture, then the model from five sides."""
    f, fb, fs = font(22), font(17), font(15)
    c, rw, top, lab = 360, 640, 44, 110
    rows = [("Daisuke", "ref_watch_daisuke.jpg", "黑色树脂\n电子表"), ("Naoki", "ref_watch_naoki.jpg", "钢壳指针表\n棕色皮表带"),
            ("Yuka", "ref_scrunchie_yuka.jpg", "黑色发圈")]
    cols = [("face", "正面"), ("worn", "戴在手上"), ("side", "侧面"), ("palm", "手心一侧（表扣）"), ("fpzoom", "第一人称低头看")]
    im = Image.new("RGB", (lab + rw + c * len(cols), top + 26 + c * len(rows)), (24, 24, 26))
    dr = ImageDraw.Draw(im)
    dr.text((12, 8), "手腕饰品重做：左边是生成的参考图，右边是照着它建的模型（独立网格 + 1024 贴图，不再是 Tripo 的糊图）",
            fill=(235, 235, 235), font=f)
    ctext(dr, lab + rw / 2, top + 2, "参考图", fb, (255, 255, 160))
    for i, (_, label) in enumerate(cols):
        ctext(dr, lab + rw + c * i + c / 2, top + 2, label, fb, (255, 255, 160))
    for j, (n, ref, what) in enumerate(rows):
        y = top + 26 + j * c
        dr.text((8, y + c / 2 - 34), n, fill=(235, 235, 235), font=fb)
        dr.multiline_text((8, y + c / 2 - 8), what, fill=(200, 200, 200), font=fs)
        p = os.path.join(d, "..", "refs", ref)
        if os.path.exists(p):
            im.paste(Image.open(p).convert("RGB").resize((rw, c), Image.LANCZOS), (lab, y))
        for i, (v, _) in enumerate(cols):
            tile(im, d, "wrist_final_%s_%s" % (n, v), (lab + rw + c * i, y, c, c))
    out = os.path.join(d, "details_wrist.jpg")
    im.save(out, quality=92)
    print("sheet", out, im.size)


if __name__ == "__main__":
    if len(sys.argv) > 2 and sys.argv[2] == "wrist":
        wrist_sheet(sys.argv[1])
    elif len(sys.argv) > 2 and sys.argv[2] == "fit":
        fit_sheets(sys.argv[1])
    elif len(sys.argv) > 2 and sys.argv[2] == "details":
        details_sheets(sys.argv[1])
    elif len(sys.argv) > 2 and sys.argv[2] == "hands":
        hands_sheet(sys.argv[1])
    else:
        main()
