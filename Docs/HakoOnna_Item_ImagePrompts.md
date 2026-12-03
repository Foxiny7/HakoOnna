# 关键物品 — Mary 玩偶和亡骸的正面图提示词 V1.0（ChatGPT 画正面 → Tripo 生成多视角 → 建模）

> 「返工」这份提示词不用了（2026-11-26 原创化返工，`Docs/HakoOnna_Originality_Rework.md` 第 5 节：“让 Tripo 做 Mary 玩偶和亡骸：取消”）。Mary 玩偶去掉了；亡骸改成尸骨布包（她那件红和服的残片包着骨头），2026-11-28 由 Claude 在 Blender 里做了，用户定稿（`Item_Remains`，返工 4.3）。下面留作记录。

> 2026-11-24 写。外观以美术设定文档第 5 节为准，分工见 5.1：9 种物品里只有这两件交给 Tripo，其余由 Claude 做。
> - 做法和探索者一样：ChatGPT 只画一张白底正面图；左、背面、右三张视图由 Tripo 从这张正面生成，检查后用四张一起建模。
> - 提示词用**英文**写，每条上面有中文说明，方便你看懂和改。
> - 原创要求：提示词里不出现任何游戏名、桌游名或现有作品名。

---

## 0. 工作流程

1. 开一个**新的** ChatGPT 对话，第一条消息发第 1 节（两件道具和风格的设定），等它回一句确认。
2. 做图 1（娃娃），满意了再做图 2（亡骸）。每张按第 4 节检查。
3. 把图传到 Tripo，生成多视角（正面、左、背面、右），按第 4 节检查；哪张不对，只改那一张。四张都对了再建模（设置见第 5 节）。
4. 把 FBX 和贴图分别放进 `Assets/_Art/Models/External/Tripo/Items/MaryDoll/` 和 `Assets/_Art/Models/External/Tripo/Items/Remains/`，告诉我文件名。

| 图 | 内容 | 交给 Tripo？ |
|---|---|---|
| 1 | Mary 玩偶，正面全身，直立，白底 | **是**：生成多视角后建模 |
| 2 | 亡骸，斜上方 3/4 视角，横躺，白底 | **是**：同上；多视角不好时直接用这一张建模 |

**左右一律指物件自己的左右。**正面图里，娃娃自己的左边在画面右边。

---

## 1. 两件道具和风格的设定（新对话第一条消息，整段复制）

后面每条提示词只要写道具编号和 “Style: PRODUCT”。

```
I'm art-directing an original Japanese horror video game set in an abandoned rural Japanese house. In this conversation you will draw two key story props, one at a time, as clean product views that will be turned into 3D models with an image-to-3D tool. Read this brief, reply with one short sentence to confirm, then wait for my image requests.

== THE PROPS ==
PROP 1 — THE DOLL. An antique Western bisque porcelain doll, about 45 cm tall, that has lain in a closed box in a damp Japanese house for decades. Porcelain head, shoulder plate and lower arms; a stuffed cloth body under the dress. A gently rounded child's face with closed lips, faded painted cheeks and a fine hairline crack running from the temple down across the cheek on the doll's own left side (the viewer's right in a front view). Glass eyes, pale grey-blue, slightly clouded. A matted, dusty blonde mohair wig of loose ringlets, flattened on one side. A long-sleeved, ankle-length dress in faded dark wine-red cotton velvet — the only strong colour on the doll — with a yellowed lace collar and lace cuffs, a few small moth holes and pale dust caught in the folds. Ivory stockings, small black leather button shoes with scuffed toes. Old, sad and neglected rather than monstrous: no fangs, no blood, no exaggerated evil expression.

PROP 2 — THE BUNDLE. The remains of a small person, long dead: a bundle about 50 cm long and 25 cm thick, wrapped in an old, faded, unbleached cotton cloth gone yellow-grey, with water stains, brown mould spots and frayed edges. It is tied tightly with old straw rope in three places along its length, with crude knots and loose rope ends hanging. At one end the cloth has slipped open and the top of a small, dry, brownish-ivory skull shows — the crown and one empty eye socket — and the tips of two or three thin, small bones poke out of a fold near the same end. Everything is dry and very old: no flesh, no blood, no gore, no insects.

== STYLE: PRODUCT ==
(use for every image unless I say otherwise)
Neutral studio product view for 3D reconstruction. One single object, centred, the whole object in frame with a generous margin on every side. Pure white seamless background (#FFFFFF). Soft, even, shadowless light from all sides: no cast shadow, no visible floor, no reflection, no rim light, no vignette. True, slightly desaturated colours; sharp focus across the whole object; realistic photographic textures at high detail. Long-lens view (about 100 mm) so the perspective is nearly flat. Straight-on front view at the height of the object's centre, unless the request says otherwise.

== NEVER ==
No text, letters, labels, logos or watermark. No human hands holding the object, no people. No other objects, stands, tables, boxes or display bases. No dramatic lighting, fog, darkness or coloured background. Do not copy the look of any existing doll, character, film or game.
```

---

## 2. 图 1：Mary 玩偶

**画面：**娃娃正面全身，自己站着（像有一个看不见的支架），脸正对镜头。两只手臂稍微离开身体，手和裙子之间留出缝，Tripo 才分得开。双脚并拢，整条裙子、两只鞋、整个假发都在画面里。竖版 2:3。

```
Image 1 — PROP 1, the doll. Style: PRODUCT.
Full-length straight-on front view of the doll standing upright on its own, as if held up by an invisible stand. Head level and facing the camera, the glass eyes looking straight ahead. Both porcelain arms hang slightly away from the body, with a clear gap between each arm and the dress; hands relaxed, palms turned towards the thighs. Feet together, toes pointing forward. The whole dress, both shoes and the whole wig are visible, and nothing touches the edges of the frame. Portrait, 2:3.
```

---

## 3. 图 2：亡骸

**画面：**布包横躺，长的一边横过画面，有骷髅的那一头在画面左边。镜头在斜前方、比物件高约 30°，同时看得到顶面和一个长侧面。三道草绳、两头、露出骷髅的开口都看得清。布包保持圆鼓、稍微下塌的样子，骷髅在布里，不是放在外面。横版 3:2。

```
Image 2 — PROP 2, the bundle. Style: PRODUCT, but with this camera: a three-quarter view from the front, about 30 degrees above the object, so that the top and one long side are both visible.
The bundle lies on its side with its long axis running left to right across the frame, the open end with the skull to the viewer's left. All three rope ties, both ends and the opening with the skull are clearly visible. The bundle keeps its rounded, slightly sagging cloth shape; the skull sits inside the cloth, never loose on its own. Landscape, 3:2.
```

---

## 4. 检查清单

**每张图都要过：**
- 底色纯白、干净，没有地面、阴影、支架、文字或水印。
- 物件完整，没有被画面边缘切掉。
- 只有一件东西。

**图 1 娃娃：**
- 裂纹在娃娃自己的左脸（画面右边）。
- 两只手臂和裙子之间都有缝。
- 裙子是唯一的浓颜色，暗酒红色，不是鲜红。
- 脸是旧而悲伤，不是怪物：没有尖牙、血、狞笑。

**图 2 亡骸：**
- 三道草绳；骷髅只在一头露出来，看得到头顶和一个眼窝。
- 布是发黄的灰米色，不是纯白，也不是红色。
- 没有肉、血、虫子。
- 长度大约是粗细的两倍。

**Tripo 生成的多视角：**
- 背面图：娃娃的后脑全是头发，没有第二张脸；裙子背后可以有一排小扣子或系带。
- 亡骸的另一头是收拢的布结，没有第二个骷髅。
- 四张视图里裂纹、骷髅开口的位置和正面一致。

---

## 5. Tripo 设置

- 图生模型 → 多视角：正面放图 1（或图 2），让 Tripo 生成左、背面、右，检查后用四张建模。亡骸的多视角如果对不上，直接用图 2 单张建模。
- 面数：两件都 ≤ 10k；开 PBR 贴图（高清）；导出 FBX，按第 2.1 节选四边面重拓扑。
- **不要**自动绑定：两件都是不会动的道具。

## 6. 导入后交给我

- 比例和轴向：娃娃高约 45 cm，亡骸长约 50 cm。
- 材质：重新接到 URP Lit；娃娃的瓷面和玻璃眼会单独调光泽。
- 五种摆法：容器里、地上、第一人称手上、物品栏图标，以及以后的第三人称拿法（美术设定文档 5.1）。
- 落地声由 ElevenLabs 另做（`HakoOnna_Audio_ElevenLabs_Brief.md` 第 7 节）。
