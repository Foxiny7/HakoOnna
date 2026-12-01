# 探索者的车 — 图片提示词 V1.0（ChatGPT 画斜前方 → Tripo → Blender）

> **2026-11-30：没用上。** 用户 2026-11-29 选了“先找现成的免费车”，11-30 同意下载 Grab3D 的 CC0 车模“1990s Station Wagon”，已经停在门外（`HakoOnna_UI_Proposal.md` 8.5 第 2 条、10.1；来源见 `Assets/_Art/Textures/External/README_来源.md` 最后一节）。这份留着备用：要换成自己做的车时再用。

> 2026-11-26 写。用户定：车就是场景，要做，停在门外，主菜单、开场动画和对局里都在（`HakoOnna_UI_Proposal.md` 第 1 节第 6 条，美术设定 3.5）。
> - 设定：直樹开家里的车载大家来（美术设定 6.1）。车型【建议】是淡香槟色的五门旅行车，还等你点头（UI 方案 8.3 第 4 问）。理由：五个人坐得下；车身矮，主菜单里不挡后面的大门和老宅。
> - 提示词用**英文**写，每条上面有中文说明，方便你看懂和改。
> - 原创要求：不照着任何一款真车做，没有厂标、品牌外形和看得清的字。
> - 为什么不用现成的车模：11-24 做院外时找过，没有合适的 CC0 车；写实的现成车模常常是照着真车做的，带品牌外形，游戏里要避开。

---

## 0. 流程

1. 开一个**新的** ChatGPT 对话，第一条消息发第 1 节，等它回一句确认。
2. 做图 C-1（斜前方），按第 3 节检查。不满意就在同一个对话里让它改。
3. 把 C-1 传给 Tripo，用这一张图生成模型，不用绑定骨骼。Tripo 猜出来的侧面不对，再做图 C-2（正侧面），两张一起给 Tripo。
4. 模型（GLB）放进 `Assets/_Art/Source~/Car/`，告诉我。我在 Blender 里：
   - 把车灯、尾灯、车窗分成单独的材质：车灯能发光，车窗是暗的反光玻璃；
   - 对尺寸（长约 4.6 m），减面到约 2–3 万个三角面；
   - 车牌先空着；
   - 导进 Unity，停到门外（第 4 节）。

| 图 | 内容 | 交给 Tripo？ |
|---|---|---|
| C-1 | 白底，从左前方斜着看的整辆车 | **是** |
| C-2 | 白底，正侧面（需要时才做） | 是，和 C-1 一起 |

---

## 1. 车的设定（新对话第一条消息，整段复制）

**说明：**定义这辆车、出图的风格和禁止项。后面每条提示词只写图号和 “Style: MODEL”。车身颜色特意不用纯白：纯白的车放在白底上，Tripo 抠背景时会把车身一起抠掉。

```
I'm art-directing an original Japanese horror video game set in the Japanese countryside around 1998. In this conversation you will draw one vehicle: the family car a university student borrowed to drive four friends up a mountain road to an abandoned house on an autumn night. The images are clean references that will be turned into a 3D model. Read this brief, reply with one short sentence to confirm, then wait for my image requests.

== THE CAR ==
An ordinary, believable late-1990s Japanese family car: a five-door mid-size station wagon of the kind common on Japanese roads between 1993 and 1999. Right-hand drive. About 4.6 m long, 1.7 m wide and 1.45 m tall. A long, flat roof that ends in a near-vertical tailgate; slim black roof rails; a plain front with a simple, thin horizontal grille; wide rectangular headlights with clear glass lenses and amber corner indicators; black plastic door mirrors and door handles; black rubber window seals; a plain black protective strip along the rear bumper. 15-inch steel wheels with plain silver plastic wheel covers; black tyres with ordinary wear.
Paint: pale champagne-beige metallic, slightly faded, with road dust and dried mud splashed along the lower doors, the sills and behind each wheel from the mountain road. Glass: clean and intact with a light grey tint; the cabin is dark and barely visible through it. Front and rear licence plates are blank white rectangles with a thin dark border and no characters.
It must be an original, generic design that does not resemble any real car model: keep the styling plain and slightly anonymous, like a design study that blends many cars of that era rather than copying one. No badges, emblems or manufacturer logos, no brand-identifiable grille or headlight shapes, no readable text anywhere.

== STYLE TOKEN (I will name it at the end of each request) ==
STYLE: MODEL — clean, physically based 3D render for image-to-3D conversion: plain pure-white background, soft even studio light, no cast shadow on the ground or the background, only soft gradients in the paint and glass with no reflected studio or scenery, no grain, no depth of field, no post effects, everything in sharp focus, true material colours.

== REFERENCE VIEW (when I ask for one) ==
A technical reference for 3D modelling, not a mood piece. Format: 3:2 landscape. The whole car in frame with an empty margin all around it; nothing cropped. Camera: long lens at about 1.2 m height, minimal perspective distortion, no tilt, no roll. Doors, bonnet and tailgate closed; front wheels pointing straight ahead; headlights and all other lamps switched off.

== ALWAYS AVOID ==
badges, logos, brand marks, readable text, licence-plate characters, stickers, racing stripes, spoilers, body kits, sporty or aftermarket wheels, roof boxes, sunroofs, red paint, people, animals, crash damage, blood, broken glass, any feature from after 2000 (LED strips, parking sensors, cameras, screens), captions, watermarks, borders.
```

---

## 2. 图 C-1：斜前方（交给 Tripo）

**画面：**从车的左前角斜着看过去。车头在画面左边，车的整个左侧（日本是右舵车，左边是副驾驶那一侧）从左边的前保险杠一直排到右边的尾门，左边两个车轮都看得全。

```
IMAGE C-1 — REFERENCE VIEW, FRONT THREE-QUARTER
The car seen from its front-left corner at a three-quarter angle: the front of the car is on the viewer's left, and the whole left side of the car (the passenger side on a Japanese right-hand-drive car) runs from the front bumper on the left of the image to the tailgate on the right. Both left-side wheels are fully visible.
Style: MODEL.
```

## 3. 检查清单（C-1）

- 整辆车都在画面里，四周有空白，地上没有影子。
- 没有厂标、字、车牌上的字。看着不像某一款真车；要是像，让它“把车头改得更普通、更不像任何一款车”再出一张。
- 车灯、转向灯、车窗的轮廓清楚。Blender 里要按这些边分材质。
- 车身是淡香槟色的金属漆，不是纯白。
- 泥点只在车身下半截，车身的线条看得清。
- 普通铁轮配银色塑料轮罩，不是运动轮毂。

## 4. 图 C-2：正侧面（需要时才做）

**画面：**同一辆车，一点不改，正对着它的左侧看，车头朝画面左边。

```
IMAGE C-2 — REFERENCE VIEW, LEFT SIDE
The same car as in the previous image, unchanged in every detail — shape, colour, wheels, mirrors, roof rails, dirt and blank plates — seen exactly side-on from its left: the front of the car points to the viewer's left.
Style: MODEL.
```

---

## 5. 进了 Unity 以后（美术）

- 停在哪【建议】：大门外的村道上，车头斜对着大门，离门约 6–8 m。主菜单里车灯照着门前的五个人和大门。
- 车灯：两盏聚光灯加灯罩发光，在主菜单、大厅和开场里亮。对局里亮不亮【待定】（UI 方案 8.3 第 2 问；推荐大门关上时一起灭）。
- 没有碰撞体，院外照旧走不过去。
- 出图给你看过、你点头以后再提交。
