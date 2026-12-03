"""
小地图的平面图（返工 7.10，2026-12-03；用户：“都做的太简单了，能不能做高级复杂一点？”）。

读 Unity 菜单 Hako/Art/9e 导出的数据（HouseBlockoutGenerator.MinimapPlan.cs）：
  Source~/Map/minimap_plan.json   房间、地面种类、墙和门窗洞、榻榻米铺法、楼梯踏步、围墙、竹篱笆、出口、任务点
  Source~/Map/minimap_tris.bin    家具和院子里东西的顶面三角形（每个 12 个 float，见导出代码）
画成两张图，放进 Resources/Map（游戏里 NetworkPlayer.Minimap.cs 用 MinimapCompose 着色器转、裁圆、加高亮）：
  MinimapPlan_1F.png   一楼、土蔵和院子
  MinimapPlan_2F.png   二楼；一楼的屋顶、院子画暗做衬底
  MinimapPlan.json     图覆盖的范围（Gameplay 局部坐标，米）、每米像素、每个房间的矩形（游戏里高亮你在的房间）
风格：夜里的平面图。墙是骨白色的实线带一点光晕；门按种类画（拉门两扇错开、障子带格、板门、土蔵的厚门），窗是三道细线，
室外钥匙能开的两组玻璃拉门画成开着的拉门；地面按种类：榻榻米按真实铺法带縁、木地板顺长边的板缝和错开的接缝、土间的颗粒、
浴室厕所的瓷砖格、土蔵的宽板；楼梯一级级画出来，带上楼的箭头；家具和院子里的东西按顶面画出轮廓，越高越亮，带影子；
院子是暗色的地面加草木的团块，水面单独上色；围墙带瓦顶的短线，竹篱笆带竹节。
用法：python -I Tools~/minimap_plan.py [--preview 目录]（--preview 另存一张深色底的预览图）
"""
import json
import math
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
DATA = os.path.join(ART, "Source~", "Map")
OUT = os.path.join(ART, "Resources", "Map")

SIDE = 2048       # 图是正方形、边长 2 的幂：不是 2 的幂时 Unity 导进来不压缩（RGBA32，一张 13.9 MB）
PPM = 24          # 每米像素；fit_scale 按围墙重算，让围墙外留 MARGIN 后正好占满 SIDE（约 29）
MARGIN = 4.0      # 围墙外至少留的边（米）；较窄的那个方向两边留得更多
SS = 3            # 三角形层的超采样倍数


def srgb(*c):
    return np.array([v / 255.0 for v in c], np.float32)


# ---------------------------------------------------------------- 颜色（sRGB）
YARD = srgb(21, 27, 26)
YARD_DUST = srgb(29, 36, 33)
PLANT = srgb(24, 38, 30)
GRASS = srgb(30, 40, 32)
CANOPY = srgb(17, 27, 21)
PLANT_RIM = srgb(52, 72, 56)
WATER = srgb(13, 33, 43)
WATER_LINE = srgb(52, 94, 108)
SOLID = srgb(50, 52, 51)
TATAMI = srgb(66, 72, 52)
TATAMI_WORN = srgb(56, 60, 44)
HERI = srgb(22, 26, 22)
WOOD = srgb(60, 49, 38)
WOOD_LINE = srgb(41, 33, 26)
DOMA = srgb(43, 41, 38)
TILE = srgb(47, 57, 61)
TILE_LINE = srgb(33, 41, 45)
KURA = srgb(51, 46, 41)
KURA_LINE = srgb(35, 31, 27)
STAIR = srgb(70, 57, 44)
STAIR_EDGE = srgb(30, 25, 20)
FURNITURE = srgb(31, 34, 37)
OUTLINE = srgb(178, 172, 156)
WALL = srgb(228, 220, 202)
WINDOW = srgb(128, 168, 188)
GLASS_FILL = srgb(70, 110, 130)
FUSUMA = srgb(186, 176, 156)
SHOJI = srgb(214, 208, 190)
ITADO = srgb(156, 124, 92)
KURA_DOOR = srgb(118, 112, 104)
EXIT = srgb(242, 236, 222)
FENCE = srgb(118, 114, 106)
FENCE_CAP = srgb(78, 76, 72)
GATE = srgb(176, 142, 100)
BAMBOO = srgb(152, 130, 82)
ROOF = srgb(28, 32, 36)
ROOF_LINE = srgb(44, 50, 56)
SHADOW = srgb(0, 0, 0)


# ---------------------------------------------------------------- 画布
class Canvas:
    """预乘 alpha 的 RGBA 浮点画布；坐标是 Gameplay 局部的 x / z（米），z 朝上（图的第 0 行是 z 最大）。"""

    def __init__(self, minx, minz, w, h):
        self.minx, self.minz, self.w, self.h = minx, minz, w, h
        self.maxz = minz + h / PPM
        self.rgb = np.zeros((h, w, 3), np.float32)
        self.a = np.zeros((h, w), np.float32)

    def col(self, x):
        return (x - self.minx) * PPM

    def row(self, z):
        return (self.maxz - z) * PPM

    def over(self, r0, c0, cov, color, alpha=1.0):
        """在 (r0, c0) 起的块上按覆盖率盖一层颜色；color 可以是一种颜色，也可以是和块一样大的颜色图。"""
        h, w = cov.shape
        if h <= 0 or w <= 0:
            return
        a = (cov * alpha).astype(np.float32)
        col = np.asarray(color, np.float32)
        block = self.rgb[r0:r0 + h, c0:c0 + w]
        if col.ndim == 1:
            block *= (1 - a)[..., None]
            block += col * a[..., None]
        else:
            block *= (1 - a)[..., None]
            block += col * a[..., None]
        self.a[r0:r0 + h, c0:c0 + w] = self.a[r0:r0 + h, c0:c0 + w] * (1 - a) + a

    def layer(self, cov, color, alpha=1.0):
        """整张图大小的一层。"""
        self.over(0, 0, cov, color, alpha)

    def rect(self, x0, z0, x1, z1, color, alpha=1.0):
        """轴对齐的矩形，边缘按面积算覆盖率（不用超采样）。"""
        if x1 < x0:
            x0, x1 = x1, x0
        if z1 < z0:
            z0, z1 = z1, z0
        cx0, cx1 = self.col(x0), self.col(x1)
        ry0, ry1 = self.row(z1), self.row(z0)
        c0, c1 = max(0, int(math.floor(cx0))), min(self.w, int(math.ceil(cx1)))
        r0, r1 = max(0, int(math.floor(ry0))), min(self.h, int(math.ceil(ry1)))
        if c1 <= c0 or r1 <= r0:
            return
        cols = np.arange(c0, c1, dtype=np.float32)
        rows = np.arange(r0, r1, dtype=np.float32)
        covx = np.clip(np.minimum(cols + 1, cx1) - np.maximum(cols, cx0), 0, 1)
        covy = np.clip(np.minimum(rows + 1, ry1) - np.maximum(rows, ry0), 0, 1)
        self.over(r0, c0, covy[:, None] * covx[None, :], color, alpha)

    def seg(self, x0, z0, x1, z1, width, color, alpha=1.0, round_cap=False):
        """任意方向的线段，宽 width 米；边缘 1 像素过渡。"""
        p0 = np.array([self.col(x0), self.row(z0)], np.float32)
        p1 = np.array([self.col(x1), self.row(z1)], np.float32)
        hw = width * PPM / 2
        lo = np.floor(np.minimum(p0, p1) - hw - 2).astype(int)
        hi = np.ceil(np.maximum(p0, p1) + hw + 2).astype(int)
        c0, r0 = max(0, lo[0]), max(0, lo[1])
        c1, r1 = min(self.w, hi[0]), min(self.h, hi[1])
        if c1 <= c0 or r1 <= r0:
            return
        cc, rr = np.meshgrid(np.arange(c0, c1, dtype=np.float32) + .5, np.arange(r0, r1, dtype=np.float32) + .5)
        d = p1 - p0
        length = float(np.hypot(*d))
        if length < 1e-4:
            return
        u = d / length
        px, py = cc - p0[0], rr - p0[1]
        along = px * u[0] + py * u[1]
        perp = np.abs(px * -u[1] + py * u[0])
        if round_cap:
            t = np.clip(along, 0, length)
            dist = np.hypot(px - t * u[0], py - t * u[1])
            cov = np.clip(hw - dist + .5, 0, 1)
        else:
            cov = np.clip(hw - perp + .5, 0, 1) * np.clip(np.minimum(along, length - along) + .5, 0, 1)
        self.over(r0, c0, cov, color, alpha)

    def dot(self, x, z, radius, color, alpha=1.0):
        self.seg(x, z, x, z + 1e-3, radius * 2, color, alpha, round_cap=True)

    def result(self):
        rgb = np.where(self.a[..., None] > 1e-5, self.rgb / np.maximum(self.a[..., None], 1e-5), 0)
        out = np.concatenate([np.clip(rgb, 0, 1), np.clip(self.a, 0, 1)[..., None]], axis=2)
        return Image.fromarray((out * 255 + .5).astype(np.uint8), "RGBA")


# ---------------------------------------------------------------- 小工具
def blur(img, radius_px):
    """近似高斯：三遍盒式模糊（用累加和，快）。"""
    r = max(1, int(round(radius_px / 1.7)))
    out = img.astype(np.float32)
    for _ in range(3):
        for axis in (0, 1):
            pad = [(0, 0)] * out.ndim
            pad[axis] = (r + 1, r)
            p = np.pad(out, pad, mode="edge")
            c = np.cumsum(p, axis=axis, dtype=np.float64)
            n = out.shape[axis]
            hi = np.take(c, np.arange(2 * r + 1, 2 * r + 1 + n), axis=axis)
            lo = np.take(c, np.arange(0, n), axis=axis)
            out = ((hi - lo) / (2 * r + 1)).astype(np.float32)
    return out


def shift(img, dx_px, dy_px):
    out = np.zeros_like(img)
    h, w = img.shape[:2]
    sx, sy = int(round(dx_px)), int(round(dy_px))
    out[max(0, sy):h + min(0, sy), max(0, sx):w + min(0, sx)] = img[max(0, -sy):h - max(0, sy), max(0, -sx):w - max(0, sx)]
    return out


def value_noise(h, w, cell_px, seed):
    rng = np.random.default_rng(seed)
    gh, gw = h // cell_px + 2, w // cell_px + 2
    small = Image.fromarray((rng.random((gh, gw)) * 255).astype(np.uint8), "L")
    big = small.resize((gw * cell_px, gh * cell_px), Image.BICUBIC)
    return np.asarray(big, np.float32)[:h, :w] / 255.0


def rect_mask(canvas, rects):
    """几块矩形的并集（覆盖率）。"""
    c = Canvas(canvas.minx, canvas.minz, canvas.w, canvas.h)
    for x0, z0, x1, z1 in rects:
        c.rect(x0, z0, x1, z1, (1, 1, 1))
    return c.a


def subtract(lo, hi, cuts):
    res = [(lo, hi)]
    for a, b in cuts:
        nxt = []
        for s0, s1 in res:
            if b <= s0 or a >= s1:
                nxt.append((s0, s1))
                continue
            if a > s0:
                nxt.append((s0, a))
            if b < s1:
                nxt.append((b, s1))
        res = nxt
    return [(a, b) for a, b in res if b - a > .01]


def on_wall(edge, s, d):
    """墙线坐标：s 沿墙，d 往室内（负值在室外）。"""
    w = edge["line"] + edge["inward"] * d
    return (s, w) if edge["alongX"] else (w, s)


def wall_rect(canvas, edge, s0, s1, d0, d1, color, alpha=1.0):
    x0, z0 = on_wall(edge, s0, d0)
    x1, z1 = on_wall(edge, s1, d1)
    canvas.rect(x0, z0, x1, z1, color, alpha)


def wall_seg(canvas, edge, s0, d0, s1, d1, width, color, alpha=1.0):
    x0, z0 = on_wall(edge, s0, d0)
    x1, z1 = on_wall(edge, s1, d1)
    canvas.seg(x0, z0, x1, z1, width, color, alpha)


# ---------------------------------------------------------------- 三角形层（家具、院子）
def raster(tris, canvas, rooms_by_floor, floor):
    """把一层的顶面三角形按“最上面的那个”画进 SS 倍的格子：高度、颜色、种类。草木不在这里（plants）。
    小三角形（不到半个格子）只落它的中心点，大的逐个扫。"""
    W, H = canvas.w * SS, canvas.h * SS
    top = np.full((H, W), -1e9, np.float32)
    colour = np.zeros((H, W, 3), np.float32)
    kind = np.full((H, W), 255, np.uint8)
    if floor == 0:
        sel = ((tris[:, 10] == 0) & (tris[:, 11] == 0)) | (tris[:, 10] == 1) | (tris[:, 10] == 3)
    else:
        sel = (tris[:, 10] == 0) & (tris[:, 11] == 1)
    t = tris[sel]
    t = t[np.argsort(t[:, 6], kind="stable")]          # 低的先画，高的盖上去
    k = SS * PPM
    area = np.abs((t[:, 2] - t[:, 0]) * (t[:, 5] - t[:, 1]) - (t[:, 4] - t[:, 0]) * (t[:, 3] - t[:, 1])) / 2
    big = area >= 2.0 / (k * k)
    # 小的：中心点
    s_ = t[~big]
    ci = (((s_[:, 0] + s_[:, 2] + s_[:, 4]) / 3 - canvas.minx) * k).astype(np.int64)
    ri = ((canvas.maxz - (s_[:, 1] + s_[:, 3] + s_[:, 5]) / 3) * k).astype(np.int64)
    ok = (ci >= 0) & (ci < W) & (ri >= 0) & (ri < H)
    ci, ri, s_ = ci[ok], ri[ok], s_[ok]
    top[ri, ci] = s_[:, 6]                               # 同一格里后写的（更高的）留下
    colour[ri, ci] = s_[:, 7:10]
    kind[ri, ci] = s_[:, 10].astype(np.uint8)
    # 大的：逐个
    b_ = t[big]
    xs = (b_[:, [0, 2, 4]] - canvas.minx) * k
    ys = (canvas.maxz - b_[:, [1, 3, 5]]) * k
    for i in range(len(b_)):
        x, y = xs[i], ys[i]
        c0, c1 = max(0, int(x.min())), min(W, int(math.ceil(x.max())) + 1)
        r0, r1 = max(0, int(y.min())), min(H, int(math.ceil(y.max())) + 1)
        if c1 <= c0 or r1 <= r0:
            continue
        cc, rr = np.meshgrid(np.arange(c0, c1, dtype=np.float32) + .5, np.arange(r0, r1, dtype=np.float32) + .5)
        e0 = (x[1] - x[0]) * (rr - y[0]) - (y[1] - y[0]) * (cc - x[0])
        e1 = (x[2] - x[1]) * (rr - y[1]) - (y[2] - y[1]) * (cc - x[1])
        e2 = (x[0] - x[2]) * (rr - y[2]) - (y[0] - y[2]) * (cc - x[2])
        inside = ((e0 >= 0) & (e1 >= 0) & (e2 >= 0)) | ((e0 <= 0) & (e1 <= 0) & (e2 <= 0))
        block = top[r0:r1, c0:c1]
        write = inside & (b_[i, 6] >= block)
        if not write.any():
            continue
        block[write] = b_[i, 6]
        colour[r0:r1, c0:c1][write] = b_[i, 7:10]
        kind[r0:r1, c0:c1][write] = int(b_[i, 10])
    # 离地板的高度：家具按它所在房间的地板，院子按 0
    floor_y = np.zeros((H, W), np.float32)
    for room in rooms_by_floor:
        x0, z0, x1, z1 = room["rect"]
        c0, c1 = max(0, int((x0 - canvas.minx) * k)), min(W, int(math.ceil((x1 - canvas.minx) * k)))
        r0, r1 = max(0, int((canvas.maxz - z1) * k)), min(H, int(math.ceil((canvas.maxz - z0) * k)))
        floor_y[r0:r1, c0:c1] = room["floorY"]
    covered = kind != 255
    rel = np.zeros((H, W), np.float32)
    rel[covered] = np.where(kind[covered] == 0, top[covered] - floor_y[covered], top[covered])
    return covered, rel, colour, kind, top


def plant_density(tris, canvas, lo, hi):
    """草木（种类 2）在顶高 lo–hi 米之间的面积，按中心点落进一倍格子：每个像素有多少平方米的叶子。"""
    m = (tris[:, 10] == 2) & (tris[:, 6] >= lo) & (tris[:, 6] < hi)
    t = tris[m]
    area = np.abs((t[:, 2] - t[:, 0]) * (t[:, 5] - t[:, 1]) - (t[:, 4] - t[:, 0]) * (t[:, 3] - t[:, 1])) / 2
    ci = (((t[:, 0] + t[:, 2] + t[:, 4]) / 3 - canvas.minx) * PPM).astype(np.int64)
    ri = ((canvas.maxz - (t[:, 1] + t[:, 3] + t[:, 5]) / 3) * PPM).astype(np.int64)
    ok = (ci >= 0) & (ci < canvas.w) & (ri >= 0) & (ri < canvas.h)
    dens = np.zeros((canvas.h, canvas.w), np.float64)
    np.add.at(dens, (ri[ok], ci[ok]), area[ok])
    col = np.zeros((canvas.h, canvas.w, 3), np.float64)
    for c in range(3):
        np.add.at(col[..., c], (ri[ok], ci[ok]), area[ok] * t[ok, 7 + c])
    return dens.astype(np.float32), col.astype(np.float32)


def draw_plants(canvas, tris, outside):
    """草：院子地面上偏绿的颗粒；灌木：暗绿的团块带亮边和影子；树冠：半透明的大团块，压在最上面。"""
    px_area = 1.0 / (PPM * PPM)
    grass, _ = plant_density(tris, canvas, 0, .6)
    g = np.clip(blur(grass / px_area, .06 * PPM) * .35, 0, 1) * outside
    canvas.layer(g, GRASS, .7)
    bush, _ = plant_density(tris, canvas, .6, 3.0)
    b = np.clip(blur(bush / px_area, .1 * PPM) * .9, 0, 1)
    b = np.clip((b - .12) * 1.6, 0, 1) * outside
    canvas.layer(blur(shift(b, .12 * PPM, .12 * PPM), .15 * PPM) * outside, SHADOW, .45)
    canvas.layer(b, PLANT, .9)
    rim = np.clip(b - blur(b, .08 * PPM), 0, 1) * 2.5
    canvas.layer(np.clip(rim, 0, 1), PLANT_RIM, .6)
    return plant_density(tris, canvas, 3.0, 99)[0]


def draw_canopy(canvas, canopy, outside):
    px_area = 1.0 / (PPM * PPM)
    c = np.clip(blur(canopy / px_area, .25 * PPM) * .5, 0, 1)
    c = np.clip((c - .1) * 1.4, 0, 1) * outside
    canvas.layer(blur(shift(c, .45 * PPM, .45 * PPM), .5 * PPM) * outside, SHADOW, .35)
    canvas.layer(c, CANOPY, .55)
    rim = np.clip(c - blur(c, .12 * PPM), 0, 1) * 2.2
    canvas.layer(np.clip(rim, 0, 1), PLANT_RIM, .45)


def down(a):
    """SS 倍格子缩回一倍：平均。"""
    h, w = a.shape[0] // SS, a.shape[1] // SS
    a = a[:h * SS, :w * SS]
    if a.ndim == 2:
        return a.reshape(h, SS, w, SS).mean(axis=(1, 3))
    return a.reshape(h, SS, w, SS, a.shape[2]).mean(axis=(1, 3))


def edges_of(top, covered, step):
    """高差超过 step 米的地方（和没东西的地方交界也算）：轮廓线。"""
    t = np.where(covered, top, -50.0)
    e = np.zeros(t.shape, bool)
    for dy, dx in ((0, 1), (1, 0), (1, 1), (1, -1)):
        a = t[max(0, dy):, max(0, dx):t.shape[1] + min(0, dx)]
        b = t[:t.shape[0] - dy, max(0, -dx):t.shape[1] - max(0, dx)]
        diff = np.abs(a - b) > step
        e[max(0, dy):, max(0, dx):t.shape[1] + min(0, dx)] |= diff
        e[:t.shape[0] - dy, max(0, -dx):t.shape[1] - max(0, dx)] |= diff
    return e & covered


def draw_objects(canvas, layer, kinds, clip, style):
    """把三角形层里 kinds 那几种画进画布：先影子，再填色（材质色淡淡地带一点，越高越亮），再轮廓。clip：只画在这里面。"""
    covered, rel, colour, kind, top = layer
    mine = covered & np.isin(kind, kinds)
    if not mine.any():
        return
    cov = down(mine.astype(np.float32)) * clip
    hi = down(np.where(mine, rel, 0)) / np.maximum(down(mine.astype(np.float32)), 1e-4)
    col = down(np.where(mine[..., None], colour, 0)) / np.maximum(down(mine.astype(np.float32)), 1e-4)[..., None]
    edge = down(edges_of(np.where(mine, top, -50), mine, style["step"]).astype(np.float32)) * clip
    # 影子：往右下错开、模糊
    sh = blur(shift(cov, style["shadow"] * PPM, style["shadow"] * PPM), style["shadow"] * PPM * 1.2)
    canvas.layer(sh * clip, SHADOW, style["shadowAlpha"])
    lift = np.clip(hi / style["tall"], 0, 1)[..., None]
    grey = col.mean(axis=2, keepdims=True)
    tinted = grey + (col - grey) * .55                     # 材质色收一点
    base = style["base"] * (1 - style["tint"]) + tinted * style["tint"]
    fill = base * (.78 + .5 * lift) + style["lift"] * lift
    canvas.layer(cov, np.clip(fill, 0, 1), style["alpha"])
    canvas.layer(np.clip(edge * 1.6, 0, 1), style["outline"], style["outlineAlpha"])


# ---------------------------------------------------------------- 地面
def floor_tatami(canvas, room):
    x0, z0, x1, z1 = room["rect"]
    t = .08
    canvas.rect(x0 + t, z0 + t, x1 - t, z1 - t, HERI)
    for mx0, mz0, mx1, mz1, worn in room.get("tatami", []):
        inset = .012
        body = TATAMI_WORN if worn else TATAMI
        canvas.rect(mx0 + inset, mz0 + inset, mx1 - inset, mz1 - inset, body)
        long_x = (mx1 - mx0) >= (mz1 - mz0)
        heri = .032
        # 縁：长边两条深色带
        if long_x:
            canvas.rect(mx0 + inset, mz0 + inset, mx1 - inset, mz0 + inset + heri, HERI, .9)
            canvas.rect(mx0 + inset, mz1 - inset - heri, mx1 - inset, mz1 - inset, HERI, .9)
        else:
            canvas.rect(mx0 + inset, mz0 + inset, mx0 + inset + heri, mz1 - inset, HERI, .9)
            canvas.rect(mx1 - inset - heri, mz0 + inset, mx1 - inset, mz1 - inset, HERI, .9)
        # 席面的织纹：顺长边几道很淡的细线
        n = 7
        for k in range(1, n):
            if long_x:
                z = mz0 + inset + heri + (mz1 - mz0 - 2 * (inset + heri)) * k / n
                canvas.rect(mx0 + .04, z - .006, mx1 - .04, z + .006, HERI, .16)
            else:
                x = mx0 + inset + heri + (mx1 - mx0 - 2 * (inset + heri)) * k / n
                canvas.rect(x - .006, mz0 + .04, x + .006, mz1 - .04, HERI, .16)


def floor_planks(canvas, room, base, line, pitch, joint, seed):
    x0, z0, x1, z1 = room["rect"]
    t = .08
    x0, z0, x1, z1 = x0 + t, z0 + t, x1 - t, z1 - t
    canvas.rect(x0, z0, x1, z1, base)
    rng = np.random.default_rng(seed)
    along_z = room.get("plankAlongZ", False)
    lo, hi = (x0, x1) if along_z else (z0, z1)          # 板一条条排开的方向
    s_lo, s_hi = (z0, z1) if along_z else (x0, x1)      # 板顺着的方向
    k = 0
    p = lo
    while p < hi - 1e-3:
        q = min(hi, p + pitch)
        # 每块板一点深浅
        shade = float(rng.uniform(-.04, .04))
        tone = np.clip(base * (1 + shade), 0, 1)
        if along_z:
            canvas.rect(p, s_lo, q, s_hi, tone, .8)
            canvas.rect(q - .008, s_lo, q + .008, s_hi, line, .85)
        else:
            canvas.rect(s_lo, p, s_hi, q, tone, .8)
            canvas.rect(s_lo, q - .008, s_hi, q + .008, line, .85)
        # 错开的接缝
        s = s_lo + float(rng.uniform(0, joint))
        while s < s_hi - .2:
            if along_z:
                canvas.rect(p + .01, s - .008, q - .01, s + .008, line, .7)
            else:
                canvas.rect(s - .008, p + .01, s + .008, q - .01, line, .7)
            s += joint
        p = q
        k += 1


def floor_doma(canvas, room, seed):
    x0, z0, x1, z1 = room["rect"]
    t = .08
    canvas.rect(x0 + t, z0 + t, x1 - t, z1 - t, DOMA)
    rng = np.random.default_rng(seed)
    area = (x1 - x0) * (z1 - z0)
    for _ in range(int(area * 55)):
        x = float(rng.uniform(x0 + t, x1 - t))
        z = float(rng.uniform(z0 + t, z1 - t))
        light = rng.random() < .5
        canvas.dot(x, z, float(rng.uniform(.012, .03)), DOMA * (1.35 if light else .7), .7)


def floor_tile(canvas, room):
    x0, z0, x1, z1 = room["rect"]
    t = .08
    canvas.rect(x0 + t, z0 + t, x1 - t, z1 - t, TILE)
    step = .3
    x = x0 + t + step
    while x < x1 - t:
        canvas.rect(x - .007, z0 + t, x + .007, z1 - t, TILE_LINE, .9)
        x += step
    z = z0 + t + step
    while z < z1 - t:
        canvas.rect(x0 + t, z - .007, x1 - t, z + .007, TILE_LINE, .9)
        z += step


def draw_floor(canvas, room, index):
    kind = room["floor"]
    if kind == "none":
        return
    if kind == "tatami":
        floor_tatami(canvas, room)
    elif kind == "doma":
        floor_doma(canvas, room, 31 + index)
    elif kind == "tile":
        floor_tile(canvas, room)
    elif kind == "kura":
        floor_planks(canvas, room, KURA, KURA_LINE, .3, 2.7, 51 + index)
    else:
        floor_planks(canvas, room, WOOD, WOOD_LINE, .18, 1.82, 71 + index)
    hole = room.get("hole")
    if hole:
        hx0, hz0, hx1, hz1 = hole
        canvas.rect(hx0, hz0, hx1, hz1, SHADOW, .35)
        for (ax, az, bx, bz) in ((hx0, hz0, hx1, hz0), (hx0, hz1, hx1, hz1), (hx0, hz0, hx0, hz1), (hx1, hz0, hx1, hz1)):
            canvas.seg(ax, az, bx, bz, .02, OUTLINE, .25)


# ---------------------------------------------------------------- 楼梯
FLIGHT_STEPS = {"Stair_Main": 18, "Stair_Kitchen": 21}


def flight_treads(flight):
    """楼梯的踏步是一块块实心的台阶，导出只拿得到最下面几级：按前两级的间距和高差把整段排出来（BuildFlight 的步数）。"""
    t = sorted(flight["treads"], key=lambda q: q[1])
    count = FLIGHT_STEPS.get(flight["name"], len(t))
    if len(t) < 2:
        return t
    x0, x1 = t[0][0], t[0][2]
    pitch = t[1][1] - t[0][1]
    depth = t[0][3] - t[0][1]
    rise = t[1][4] - t[0][4]
    base = t[0][4] - rise
    return [[x0, t[0][1] + i * pitch, x1, t[0][1] + i * pitch + depth, base + rise * (i + 1)] for i in range(count)]


def draw_stairs(canvas, stairs, floor, rooms):
    for flight in stairs:
        treads = flight_treads(flight)
        if not treads:
            continue
        lo_y, hi_y = treads[0][4], treads[-1][4]
        for i, (x0, z0, x1, z1, y) in enumerate(treads):
            f = (y - lo_y) / max(1e-3, hi_y - lo_y)
            if floor == 0:
                tone, alpha = STAIR * (.7 + .6 * f), 1.0
            else:
                tone, alpha = STAIR * (.4 + .35 * f), .92      # 从二楼往下看：暗一些
            canvas.rect(x0, z0, x1, z1 + .015, np.clip(tone, 0, 1), alpha)
            canvas.rect(x0, z0 - .012, x1, z0 + .012, STAIR_EDGE, .9)   # 踏步的前沿（低的一边）
        for x in (treads[0][0], treads[0][2]):
            canvas.rect(x - .02, treads[0][1], x + .02, treads[-1][3], STAIR_EDGE, .8)
        # 箭头：一楼指上楼（朝高的一头），二楼指下楼
        cx = (treads[0][0] + treads[0][2]) / 2
        za, zb = treads[0][1] + .3, treads[-1][3] - .3
        if floor == 1:
            za, zb = zb, za
        width = treads[0][2] - treads[0][0]
        head = math.copysign(.5, zb - za)
        canvas.seg(cx, za, cx, zb - head * .3, .06, EXIT, .8)
        for side in (-1, 1):
            canvas.seg(cx, zb, cx + side * min(.4, width * .2), zb - head, .06, EXIT, .8, round_cap=True)
        canvas.dot(cx, za, .09, EXIT, .8)
        if floor == 0:
            # 剖切线：楼梯上半段画在二楼图上
            mid = treads[len(treads) * 2 // 3]
            canvas.seg(mid[0], mid[1] - .25, mid[2], mid[1] + .25, .035, OUTLINE, .45)


# ---------------------------------------------------------------- 墙、门、窗
def draw_walls(canvas, rooms, glow_alpha):
    t = .1
    glow = Canvas(canvas.minx, canvas.minz, canvas.w, canvas.h)
    for room in rooms:
        for edge in room["edges"]:
            cuts = [(g["a"], g["b"]) for g in edge["gaps"]]
            for s0, s1 in subtract(edge["from"], edge["to"], cuts):
                wall_rect(glow, edge, s0, s1, -.02, t, WALL)
    if glow_alpha > 0:
        canvas.layer(blur(glow.a, .22 * PPM), WALL, glow_alpha)
    for room in rooms:
        for edge in room["edges"]:
            cuts = [(g["a"], g["b"]) for g in edge["gaps"]]
            for s0, s1 in subtract(edge["from"], edge["to"], cuts):
                wall_rect(canvas, edge, s0, s1, 0, t, WALL)
            for g in edge["gaps"]:
                draw_gap(canvas, edge, g, t)


def draw_gap(canvas, edge, g, t):
    a, b = g["a"], g["b"]
    if g["window"] and not g["gardenDoor"]:
        # 窗、关着的玻璃拉门：两道墙面线 + 一道玻璃线；落地的玻璃门带一点玻璃色
        if g["glass"]:
            wall_rect(canvas, edge, a, b, .015, t - .015, GLASS_FILL, .45)
        wall_rect(canvas, edge, a, b, 0, .018, WINDOW, .95)
        wall_rect(canvas, edge, a, b, t - .018, t, WINDOW, .95)
        wall_rect(canvas, edge, a, b, t / 2 - .01, t / 2 + .01, WINDOW, .8)
        for s in (a, b):
            wall_rect(canvas, edge, s - .02, s + .02, 0, t, WALL)
        return
    kind = g["kind"]
    leaves = max(1, g["leaves"] or 0)
    if g["gardenDoor"]:
        # 室外钥匙能开的玻璃拉门：两扇拉开的玻璃门
        width = (b - a)
        leaf = width * .5
        wall_rect(canvas, edge, a, a + leaf * .55, .01, .04, WINDOW, .9)
        wall_rect(canvas, edge, b - leaf * .55, b, t - .04, t - .01, WINDOW, .9)
        wall_rect(canvas, edge, a, b, -.02, .0, EXIT, .25)
        return
    if kind == "None":
        # 没有门扇的口子：门槛一道虚线
        n = max(2, int((b - a) / .12))
        for k in range(n):
            if k % 2 == 0:
                s0 = a + (b - a) * k / n
                s1 = a + (b - a) * (k + 1) / n
                wall_rect(canvas, edge, s0, s1, t / 2 - .008, t / 2 + .008, OUTLINE, .35)
        return
    colour = {"Fusuma": FUSUMA, "Shoji": SHOJI, "Itado": ITADO, "Koshi": ITADO, "Kura": KURA_DOOR}.get(kind, FUSUMA)
    thick = .09 if kind == "Kura" else .035
    width = b - a
    if kind == "Kura":
        wall_rect(canvas, edge, a + .03, b - .03, t / 2 - thick / 2, t / 2 + thick / 2, colour, .95)
        return
    # 拉门：扇数那么多，前后两条轨道交替，互相压一点
    leaf = width / leaves
    for k in range(leaves):
        s0 = a + k * leaf - (.03 if k > 0 else 0)
        s1 = a + (k + 1) * leaf + (.03 if k < leaves - 1 else 0)
        d = .022 if k % 2 == 0 else t - .022
        wall_rect(canvas, edge, s0 + .01, s1 - .01, d - thick / 2, d + thick / 2, colour, .82)
        if kind == "Shoji":
            # 障子的格子：每扇几道小横杠
            n = 3
            for j in range(1, n + 1):
                s = s0 + (s1 - s0) * j / (n + 1)
                wall_rect(canvas, edge, s - .008, s + .008, d - thick, d + thick, colour, .6)


def draw_exits(canvas, exits, rooms_by_id):
    for ex in exits:
        edge = {"alongX": ex["alongX"], "line": ex["line"], "inward": ex["inward"]}
        half = ex["width"] / 2
        c = ex["center"]
        t = .22 if ex["gate"] else .1
        wall_rect(canvas, edge, c - half + .05, c + half - .05, -.03, t + .03, EXIT, .9)
        tip = on_wall(edge, c, -1.7)
        for side in (-1, 1):
            end = on_wall(edge, c + side * min(half * .8, .9), -.85)
            canvas.seg(tip[0], tip[1], end[0], end[1], .1, EXIT, .85, round_cap=True)


def draw_fence(canvas, fence, gate_box, alpha=1.0):
    t = .22
    for edge in fence["edges"]:
        cuts = [tuple(g) for g in edge["gaps"]]
        for s0, s1 in subtract(edge["from"], edge["to"], cuts):
            wall_rect(canvas, edge, s0, s1, 0, t, FENCE, alpha)
            # 瓦顶：每 0.4 m 一道短线
            s = s0 + .2
            while s < s1 - .1:
                wall_rect(canvas, edge, s - .02, s + .02, .02, t - .02, FENCE_CAP, .8 * alpha)
                s += .4
            wall_rect(canvas, edge, s0, s1, t / 2 - .012, t / 2 + .012, FENCE_CAP, .6 * alpha)
        for a, b in cuts:
            # 大门：两根柱子和一道门楣
            for s in (a, b):
                wall_rect(canvas, edge, s - .14, s + .14, -.06, t + .06, GATE, alpha)
            wall_rect(canvas, edge, a, b, t / 2 - .03, t / 2 + .03, GATE, .7 * alpha)


def draw_bamboo(canvas, boxes, alpha=1.0):
    for x0, z0, x1, z1, _ in boxes:
        along_x = (x1 - x0) >= (z1 - z0)
        if along_x:
            zc = (z0 + z1) / 2
            for off in (-.05, .05):
                canvas.rect(x0, zc + off - .02, x1, zc + off + .02, BAMBOO, .9 * alpha)
            x = x0 + .15
            while x < x1:
                canvas.rect(x - .015, zc - .09, x + .015, zc + .09, BAMBOO, .8 * alpha)
                x += .3
        else:
            xc = (x0 + x1) / 2
            for off in (-.05, .05):
                canvas.rect(xc + off - .02, z0, xc + off + .02, z1, BAMBOO, .9 * alpha)
            z = z0 + .15
            while z < z1:
                canvas.rect(xc - .09, z - .015, xc + .09, z + .015, BAMBOO, .8 * alpha)
                z += .3


def draw_roof(canvas, rects, cut_rects):
    """二楼图上：一楼的屋顶（二楼房间以外的部分）画成瓦的横线。"""
    roof = np.clip(rect_mask(canvas, rects) - rect_mask(canvas, cut_rects), 0, 1)
    canvas.layer(roof, ROOF, .95)
    rows = np.arange(canvas.h, dtype=np.float32)
    lines = ((rows / PPM) % .25 < .045).astype(np.float32)[:, None]
    canvas.layer(roof * lines, ROOF_LINE, .9)
    canvas.layer(blur(shift(roof, .2 * PPM, .2 * PPM), .3 * PPM) * (1 - roof), SHADOW, .45)


# ---------------------------------------------------------------- 一张图
def paint(plan, tris, floor):
    rooms = [r for r in plan["rooms"]]
    fence = plan.get("fence")
    fx0, fz0, fx1, fz1 = fence_rect(plan)
    span = SIDE / PPM
    minx, minz = (fx0 + fx1 - span) / 2, (fz0 + fz1 - span) / 2
    w = h = SIDE
    canvas = Canvas(minx, minz, w, h)
    here = [r for r in rooms if (r["group"] == 1) == (floor == 1) and r["floor"] != "none" or
            ((r["group"] == 1) == (floor == 1) and r["stair"])]
    ground_rooms = [r for r in rooms if r["group"] != 1]
    upper_rooms = [r for r in rooms if r["group"] == 1]

    # 院子
    yard = rect_mask(canvas, [(fx0, fz0, fx1, fz1)])
    noise = value_noise(h, w, int(1.6 * PPM), 7) * .6 + value_noise(h, w, int(.35 * PPM), 8) * .4
    dim = 1.0 if floor == 0 else .5
    canvas.layer(yard, YARD * dim)
    canvas.layer(yard * np.clip(noise - .45, 0, 1) * 1.6, YARD_DUST * dim, .9)

    house = rect_mask(canvas, [tuple(r["rect"]) for r in ground_rooms])
    if floor == 0:
        canvas.layer(blur(shift(house, .3 * PPM, .3 * PPM), .45 * PPM) * (1 - house) * yard, SHADOW, .6)
        # 楼梯的台阶由 draw_stairs 画：楼梯范围里的“家具”三角形（台阶的顶面）不要
        flights = [flight_treads(f) for f in plan.get("stairs", [])]
        cx = (tris[:, 0] + tris[:, 2] + tris[:, 4]) / 3
        cz = (tris[:, 1] + tris[:, 3] + tris[:, 5]) / 3
        keep = np.ones(len(tris), bool)
        for tr in flights:
            if tr:
                keep &= ~((tris[:, 10] == 0) & (cx > tr[0][0] - .05) & (cx < tr[0][2] + .05) &
                          (cz > tr[0][1] - .05) & (cz < tr[-1][3] + .05))
        layer = raster(tris[keep], canvas, [r for r in ground_rooms], 0)
        outside = yard * (1 - house)
        draw_objects(canvas, layer, [3], outside, dict(step=.05, shadow=.0, shadowAlpha=0, base=WATER, tint=0, lift=0, tall=1,
                                                         alpha=.95, outline=WATER_LINE, outlineAlpha=.8))
        canopy = draw_plants(canvas, tris, outside)
        draw_objects(canvas, layer, [1], outside, dict(step=.08, shadow=.14, shadowAlpha=.5, base=SOLID, tint=.3,
                                                         lift=srgb(40, 40, 36), tall=2.5, alpha=1, outline=OUTLINE, outlineAlpha=.55))
    else:
        draw_roof(canvas, [tuple(r["rect"]) for r in ground_rooms], [tuple(r["rect"]) for r in upper_rooms])
        canvas.layer(blur(shift(rect_mask(canvas, [tuple(r["rect"]) for r in upper_rooms]), .3 * PPM, .3 * PPM), .45 * PPM), SHADOW, .5)
        layer = raster(tris, canvas, upper_rooms, 1)

    # 地面
    floor_rooms = ground_rooms if floor == 0 else upper_rooms
    for i, room in enumerate(floor_rooms):
        draw_floor(canvas, room, i)
    draw_stairs(canvas, plan.get("stairs", []), floor, floor_rooms)

    # 家具：只画在这层的房间里
    inside = rect_mask(canvas, [tuple(r["rect"]) for r in floor_rooms])
    draw_objects(canvas, layer, [0], inside, dict(step=.06, shadow=.07, shadowAlpha=.55, base=FURNITURE, tint=.25,
                                                  lift=srgb(34, 33, 30), tall=1.75, alpha=1, outline=OUTLINE, outlineAlpha=.6))

    if floor == 0:
        draw_canopy(canvas, canopy, outside)

    # 墙、门窗、出口
    draw_walls(canvas, floor_rooms, .2)
    if floor == 0:
        draw_exits(canvas, plan.get("exits", []), {r["id"]: r for r in rooms})
    if fence:
        draw_fence(canvas, fence, None, 1.0 if floor == 0 else .45)
    draw_bamboo(canvas, plan.get("bamboo", []), 1.0 if floor == 0 else .45)
    return canvas


def fence_rect(plan):
    fence = plan.get("fence")
    return fence["rect"] if fence else (-20, -20, 60, 60)


def fit_scale(plan):
    """每米像素：围墙较长的那边加两边 MARGIN 正好是 SIDE。"""
    global PPM
    fx0, fz0, fx1, fz1 = fence_rect(plan)
    PPM = SIDE / (max(fx1 - fx0, fz1 - fz0) + 2 * MARGIN)


def write_meta(path, guid):
    meta = path + ".meta"
    if os.path.exists(meta):
        return
    with open(os.path.join(HERE, "minimap_plan_meta.txt"), encoding="utf-8") as f:
        text = f.read().replace("{guid}", guid)
    with open(meta, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def main():
    plan = json.load(open(os.path.join(DATA, "minimap_plan.json"), encoding="utf-8"))
    raw = np.fromfile(os.path.join(DATA, "minimap_tris.bin"), dtype="<f4")
    tris = raw.reshape(-1, 12)
    # 院子里贴地的大三角形是地面本身，不算东西
    area = np.abs((tris[:, 2] - tris[:, 0]) * (tris[:, 5] - tris[:, 1]) - (tris[:, 4] - tris[:, 0]) * (tris[:, 3] - tris[:, 1])) / 2
    tris = tris[~((tris[:, 10] == 1) & (area > 2.0) & (tris[:, 6] < .2))]
    print(f"{len(plan['rooms'])} rooms, {len(tris)} triangles "
          f"(furniture {int((tris[:, 10] == 0).sum())}, garden {int((tris[:, 10] == 1).sum())}, plants {int((tris[:, 10] == 2).sum())}, water {int((tris[:, 10] == 3).sum())})")
    os.makedirs(OUT, exist_ok=True)
    fit_scale(plan)
    print(f"{SIDE} x {SIDE}, {PPM:.2f} px/m")
    names = ["MinimapPlan_1F", "MinimapPlan_2F"]
    guids = ["5f0a1c7e2b9d4e6f8a3b1c2d4e5f6a71", "5f0a1c7e2b9d4e6f8a3b1c2d4e5f6a72"]
    info = None
    preview = None
    if "--preview" in sys.argv:
        preview = sys.argv[sys.argv.index("--preview") + 1]
        os.makedirs(preview, exist_ok=True)
    for floor in (0, 1):
        canvas = paint(plan, tris, floor)
        img = canvas.result()
        path = os.path.join(OUT, names[floor] + ".png")
        img.save(path, optimize=True)
        write_meta(path, guids[floor])
        print(f"{names[floor]}: {img.size[0]} x {img.size[1]}")
        if preview:
            bg = Image.new("RGBA", img.size, (9, 12, 14, 255))
            bg.alpha_composite(img)
            bg.convert("RGB").save(os.path.join(preview, names[floor] + "_preview.png"))
        info = dict(minX=canvas.minx, minZ=canvas.minz, sizeX=canvas.w / PPM, sizeZ=canvas.h / PPM, ppm=PPM, floors=names,
                    rooms=[dict(id=r["id"], floor=1 if r["group"] == 1 else 0, minX=r["rect"][0], minZ=r["rect"][1],
                                maxX=r["rect"][2], maxZ=r["rect"][3]) for r in plan["rooms"]])
    with open(os.path.join(OUT, "MinimapPlan.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(info, f, ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
