# 探索者 — 正面图提示词 V1.1（ChatGPT 画正面 → Tripo 生成多视角 → 建模）

> 2026-11-23 写，2026-11-24 改。五个人的外观 2026-11-23 通过，以美术设定文档 6.1 为准。
> - **V1.1 改了做法：**ChatGPT 只画一张正面全身像；左、背面、右三张视图交给 Tripo 从这张正面生成，再用四张一起建模。原因是 ChatGPT 画的三视图经常彼此对不上，而几张视图对不上时，Tripo 会把它们硬拼在一起，做出配件重影、肩膀一高一低的模型。底色也从浅灰改成纯白，免得 Tripo 抠背景时把健太的灰卫衣、大輔的浅灰拼色一起抠掉。
> - 提示词用**英文**写：生图模型对镜头、光线、材质这类术语的英文理解更准。每条上面有中文说明，方便你看懂和改。
> - 原创要求：提示词里不出现任何游戏名、桌游名或现有作品名。
> - 这一轮只做五张正面图（建模用）。箱人版以后直接用这五个模型改，不另外出图。

---

## 0. 工作流程

1. 开一个**新的** ChatGPT 对话，第一条消息发第 1 节（五个人和风格的设定），等它回一句确认。
2. 依次做图 0-1 ~ 0-5，每张是一个人的正面全身像。一个人满意了再做下一个，每张都按第 5 节的清单检查。五个人放在同一个对话里做，画风和比例更容易统一。
3. 把正面图传到 Tripo，生成多视角（正面、左、背面、右四张），按第 4 节检查。哪张不对，只改那一张。
4. 四张都对了，再用这四张建模（设置见第 4 节）。
5. **先拿大輔走一遍完整流程**：他左右不对称的东西最多（腰包在右胯、手表在左腕）。四张视图里这两样的位置都对，这条路就算通了，再做另外四个人。
6. （可选）做图 L：五个人在黑暗里站成一排，看分不分得开。
7. 做到后面如果人物开始串（拿了别人的衣服或配件），就开一个新对话：先发第 1 节，再发那个人的提示词，并附上他之前满意的图。

| 图 | 内容 | 交给 Tripo？ |
|---|---|---|
| 0-1 ~ 0-5 | 五个人各一张正面全身像，A 字站姿，白底 | **是**：先生成多视角，再用四张视图建模 + 自动绑定 |
| L | 五个人在黑暗里站成一排（可选） | 否，只用来检查轮廓 |

**图里特意不画、以后在 Blender 里补的东西：**
- 直樹的圆框眼镜：细金属框 Tripo 做不好，而且箱人版要碎一边，所以单独做。
- 健太盖住半个手背的卫衣袖口：图里先停在手腕，保证手干净、好绑定。
- 由香后兜里卷着的杂志：正面看不到，Tripo 生成的背面也不会有，统一在 Blender 里加。

**图里特意要画清楚的东西：**
- 美穂的头发和由香的马尾：和衣领之间留一道缝，免得 Tripo 把头发和衣服粘成一块。
- 左右不对称的配件：正面就要看得见，而且在对的一边。Tripo 只看这一张图去猜其余三面，正面画反了，四张视图会跟着反。

**左右一律指人物自己的左右。**正面图里，人物的右边在画面左边；背面图里，人物的右边在画面右边。

| 人物 | 人物自己的右边 | 人物自己的左边 |
|---|---|---|
| 大輔 | 黑色腰包挂在右胯 | 黑色电子表 |
| 美穂 | 编绳手链；相机带子挎在右肩 | 小相机挂在左胯 |
| 由香 | — | 备用发圈套在左腕 |
| 直樹 | — | 棕色皮表带的手表 |

健太没有左右不对称的配件，护身符挂在胸前正中的拉链上。

---

## 1. 五个人和风格的设定（新对话第一条消息，整段复制）

里面定义了五个人、左右的说法、两个风格开关（MODEL / FILM）、正面图的固定版式和禁止项。后面每条提示词只要写人物编号和 “Style: MODEL”。

```
I'm art-directing an original Japanese horror video game. In this conversation you will draw five recurring characters, one at a time, mostly as clean full-body front views that will be turned into 3D models. Each character's identity must stay locked from image to image, and the five must look like they belong to the same game. Read this brief, reply with one short sentence to confirm, then wait for my image requests.

== THE GROUP ==
Five members of a university ghost-story club in Japan, around 1998, on an autumn night trip to explore a rumoured abandoned house. They are ordinary, believable young people: Japanese, aged 19 to 22, natural healthy skin tones, plain original faces with real character, no beauty filter, no resemblance to any real person. All five share the same body proportions: an average, slim build with normal adult proportions. The men are about 172 cm tall, the women about 166 cm. Their clothes are period-accurate Japanese street wear of the late 1990s in medium-weight autumn layers — lived-in and slightly worn, never costume-like, and close enough to the body that nothing is bulky.

CHARACTER 1 — DAISUKE (man, 21). The club president who organised the trip; bossy and confident, secretly scared.
Navy-blue baseball cap worn forwards over short black hair. Colour-blocked nylon windbreaker: a navy body with light-grey panels and a light-grey stripe along the outer forearm of each sleeve. Light-grey crew-neck T-shirt underneath. Light stone-wash straight-leg jeans. Grey sneakers. Black digital wristwatch on his left wrist. A small black nylon waist pouch on his right hip.

CHARACTER 2 — MIHO (woman, 20). The club's most serious member, determined to capture a real spirit photograph; quiet and curious.
Black ribbed knit beanie; chestnut-brown, shoulder-length hair. Olive-drab cotton field jacket with four patch pockets and buttoned cuffs, worn open over an oatmeal-coloured turtleneck sweater. Dark charcoal straight-leg trousers. Dark-brown lace-up ankle boots. A thin braided cord bracelet on her right wrist. A small black compact film camera on a thin strap worn across her body — the strap over her right shoulder — resting on her left hip.

CHARACTER 3 — KENTA (man, 19). The timid newcomer who was dragged along; keeps saying he wants to go home.
Heather-grey pullover hoodie with the hood always up, a little of his black fringe showing; he pulls the ribbed cuffs down over the backs of his hands. A thin, flat, mustard-yellow quilted down vest over the hoodie — lightweight, not puffy. Dark indigo jeans. Dark navy canvas sneakers. A small dark-blue brocade shrine amulet (omamori) hanging from the vest's zip pull.

CHARACTER 4 — YUKA (woman, 20). The ghost-story lover who brought the rumour about the house; lively, always stirring things up.
Black hair in a high ponytail tied with a large black fabric scrunchie; thin, arched late-1990s eyebrows and light natural makeup. Violet zip-up track jacket with a stand collar and a single white piping line down the outer side of each sleeve, over a black turtleneck. Mid-blue flared jeans. Black platform sneakers with thick cream soles. A spare black scrunchie on her left wrist. A rolled-up magazine sticking out of her back jeans pocket, with no legible text.

CHARACTER 5 — NAOKI (man, 22). The senior who drove everyone here in his family's car; calm and sceptical, looks after the others.
Short black hair with a neat side parting, ears showing; round wire-rimmed glasses; large silver-and-black over-ear headphones resting around his neck. Lake-blue polar fleece zip-up jacket — a clear, medium cerulean blue with a slight teal tint and a soft fuzzy texture — over a navy-and-grey plaid flannel shirt whose cuffs show just past the fleece cuffs. Dark-grey cargo trousers. Black leather ankle boots. A slim wristwatch with a brown leather strap on his left wrist.

== LEFT AND RIGHT ==
"Left" and "right" always mean the character's own left and right. In a front view the character's right side appears on the viewer's left, and the character's left side on the viewer's right.

== STYLE TOKENS (I will name one at the end of each request) ==
STYLE: MODEL (the default) — clean, physically based 3D character render for image-to-3D conversion: plain pure-white background, soft even studio light from the front, no cast shadows on the floor or the background, no grain, no depth of field, no post effects, everything in sharp focus, true material colours.
STYLE: FILM — photoreal still from a Japanese horror film shot on 35 mm film: low-key night lighting from cold blue moonlight and one warm-white flashlight beam; deep shadows graded cold teal-green; fine film grain.

== FRONT VIEW (when I ask for one) ==
A technical reference for 3D modelling, not a mood piece. Format: 2:3 portrait. One person, full body, seen perfectly straight-on from the front, centred, with the head and feet fully inside the frame and an empty margin all around the figure.
Pose: relaxed A-pose — standing straight, feet hip-width apart and flat, arms straight and angled about 45° down and away from the body, palms facing down, fingers slightly spread and clearly separated. Head level; a neutral, relaxed expression; mouth closed; eyes looking straight ahead.
Camera: long lens at waist height, orthographic-looking, no perspective distortion, no tilt.
This one view is all the 3D modeller gets, so every accessory must be visible from the front and sit on the correct side.

== RULES FOR EVERY IMAGE ==
- Exactly one head, two arms, two legs and five fingers per hand for every person.
- Each character keeps exactly the face, hair, clothes, colours and accessories defined above; never move an item from one character to another.
- Hands are always empty.

== ALWAYS AVOID ==
anime or manga style, idol or fashion-model looks, heavy makeup, any red or crimson clothing or accessories, large pure-white areas on the characters, backpacks, long coats, long skirts, bulky puffer jackets, logos, brand marks, readable text, mobile phones or any other gadget from after 2000, weapons, blood, injuries, horror make-up, captions, watermarks, borders.
```

> 几处之前没定颜色的地方，这里补上了，都是为了避开红色：健太的护身符是深蓝色（神社护身符常见红色），直樹的格子衬衫是藏青配灰。另外给由香加了 90 年代末流行的细挑眉和淡妆，给美穂的头发定成栗棕色、由香定成黑色，两个人一眼能分开。
>
> V1.1 另外加了 “LEFT AND RIGHT” 一段，并写明美穂的相机带子挎在右肩。生图模型常把 “他的右手” 画到画面右边，所以每条提示词里还会在括号里写一遍画面上的哪一边。

---

## 2. 图 0-1 ~ 0-5：五张正面图

### 0-1 中村大輔

**画面：**会长。藏青鸭舌帽，藏青配浅灰的拼色风衣拉到一半，浅色石洗牛仔裤。黑色腰包挂在他自己的右胯（画面左边），黑色电子表戴在左腕（画面右边）。

```
IMAGE 0-1 — FRONT VIEW: Character 1, Daisuke
Navy cap worn forwards; navy-and-light-grey colour-blocked windbreaker zipped halfway over the light-grey T-shirt; light stone-wash straight jeans; grey sneakers; black digital watch on his left wrist (the viewer's right); small black waist pouch on his right hip (the viewer's left).
For this image: the pouch sits towards the front of his right hip, clearly visible from the front, and does not cover the jacket hem; the cap's peak points straight at the viewer.
Style: MODEL.
```

### 0-2 吉田美穂

**画面：**想拍心灵照片的。黑色毛线帽下面露出栗棕色的头发，军绿野战夹克敞着，里面燕麦色高领毛衣。小相机的带子从她右肩斜挎下来，相机挂在左胯（画面右边）；编绳手链在右腕（画面左边）。头发停在衣领上方，留一道缝。

```
IMAGE 0-2 — FRONT VIEW: Character 2, Miho
Black ribbed beanie over chestnut-brown shoulder-length hair; olive-drab field jacket worn open over the oatmeal turtleneck; dark charcoal straight trousers; dark-brown lace-up ankle boots; braided cord bracelet on her right wrist (the viewer's left); small black compact camera on a thin strap that runs from her right shoulder diagonally across her chest to her left hip (the viewer's right), where the camera rests.
For this image: her hair ends just above the jacket collar, with a visible gap between the hair and the collar and shoulders; the camera hangs flat against the front of her left hip, clearly visible.
Style: MODEL.
```

### 0-3 小野健太

**画面：**被拉来的新人。灰卫衣的兜帽戴着，外面芥末黄的薄羽绒背心，胸前正中的拉链上挂着深蓝色的护身符。这张图里袖口先停在手腕，手要完全露出来。

```
IMAGE 0-3 — FRONT VIEW: Character 3, Kenta
Heather-grey hoodie with the hood up, a little black fringe showing; thin, flat mustard-yellow quilted vest over it; dark indigo jeans; dark navy canvas sneakers; small dark-blue omamori hanging from the vest's zip pull at the centre of his chest.
For this image only: the hoodie cuffs end at the wrists so both hands are completely clear — the pulled-down cuffs will be added in 3D. The hood frames his face without hiding it.
Style: MODEL.
```

### 0-4 藤井由香

**画面：**爱讲怪谈的。黑发高马尾配黑色大发圈，紫色运动外套袖子外侧一道白边，喇叭牛仔裤，黑色厚底运动鞋；备用发圈套在左腕（画面右边）。马尾扎得高，从正面能看到头顶上方的发圈和马尾根。后兜的杂志这张不画，以后在 Blender 里加。

```
IMAGE 0-4 — FRONT VIEW: Character 4, Yuka
Black high ponytail with a large black scrunchie; thin arched eyebrows, light natural makeup; violet zip-up track jacket with one white piping line down the outer side of each sleeve, over the black turtleneck; mid-blue flared jeans; black platform sneakers with thick cream soles; spare black scrunchie on her left wrist (the viewer's right).
For this image: leave out the magazine in her back pocket — it will be added in 3D. The ponytail is tied high at the back of the head, so the scrunchie and the top of the ponytail show above the crown; the tail hangs clear of the neck and collar.
Style: MODEL.
```

### 0-5 石川直樹

**画面：**开车的学长。侧分黑色短发，脖子上挂着银黑两色的大耳机，湖蓝抓绒外套拉到一半，袖口露出一点格子衬衫，棕色皮表带的手表在左腕（画面右边）。这张图里**不戴眼镜**。

```
IMAGE 0-5 — FRONT VIEW: Character 5, Naoki
Short black side-parted hair, ears showing; large silver-and-black over-ear headphones resting around his neck on top of the collar; lake-blue polar fleece jacket zipped halfway over the navy-and-grey plaid flannel shirt, the plaid cuffs showing just past the fleece cuffs; dark-grey cargo trousers; black leather ankle boots; brown leather-strap watch on his left wrist (the viewer's right).
For this image only: draw him without his glasses — they will be modelled separately in 3D.
Style: MODEL.
```

**备用办法（Tripo 生成的视图怎么改都不对时）：**让 ChatGPT 照着正面画一张背面，然后在 Tripo 里只放正面 + 背面两张建模（Tripo 最少要两张）。背面比侧面好画，也更容易和正面对上。附上满意的正面图再发：
```
Draw the back view of the attached front view: the same person in exactly the same pose, scale and framing, seen perfectly straight-on from behind, feet on the same baseline. Same proportions, hair, clothes, colours and accessories; from behind, the character's right side appears on the viewer's right. Style: MODEL.
```

---

## 3. 图 L：五个人在黑暗里站成一排（可选）

**画面：**夜里，老宅玄関的土间。五个人面朝镜头站成一排，从左到右：大輔、美穂、健太、由香、直樹（这张戴眼镜）。身后障子透进冷蓝的月光，把他们照成剪影；镜头后面一道暗暗的手电光，只勉强照出脸和外套颜色。用来看五个头部轮廓和五种外套颜色在黑暗里分不分得开。

```
IMAGE L — Group check in the dark (optional)
All five characters from the brief, standing in a loose row in the dark earthen-floored entrance hall of an old abandoned Japanese country house at night, facing the camera, each clearly separated from the others. From left to right: Daisuke, Miho, Kenta, Yuka, Naoki. Naoki wears his glasses. Hands empty.
Light: cold blue moonlight through a paper shoji screen behind them turns them into near-silhouettes with a thin rim of light; a dim warm-white flashlight beam from behind the camera catches their faces and the colours of their jackets only faintly.
Camera: 35 mm lens at chest height, full bodies in frame.
Purpose: the five head shapes — cap, beanie, hood, high ponytail, short hair with glasses and headphones — and the five jacket colours must read apart even in this light.
Style: FILM.
```

---

## 4. 交给 Tripo 与后续制作

### 4.1 生成多视角

1. 在 Tripo 里上传正面图，生成多视角。Studio 里的按钮应该叫 Generate Multi-Views，以你看到的为准。它会出正面、左、背面、右四张。
2. 按下面两张表检查这四张。截图发给 Claude 也可以，帮你一起对。
3. 哪张不对，只改那一张：用 Tripo 的修改功能写一句英文（下面有常用的），没问题的几张不要动。改不好就重新生成一次多视角；还是不行，用第 2 节最后的备用办法。
4. 生成多视角和每次修改都要花额度。

**四张都要对的地方（所有人）：**
- 四张是同一个人：身高、头身比、肩宽、腿长一样，A 字站姿一样。
- 左右不对称的配件在对的一边（第 0 节的表）。背面图里，人物的右边在画面右边。
- 每样配件只有一个，没有两边各长一个。
- 背面没有脸，头发、帽子、兜帽的后面看着合理。
- 底是干净的白，脚底没有被抠掉。

**每个人要特别看的：**

| 人物 | 四张视图里要对的地方 |
|---|---|
| 大輔 | 腰包只有一个，在右胯；手表只在左腕；帽子后面是帽圈和调节带 |
| 美穂 | 相机只有一个，在左胯；背面能看到带子从右肩斜到左胯；手链只在右腕；头发和衣领之间有缝 |
| 健太 | 兜帽从背面看是完整的一个帽兜；背心薄，不鼓；护身符在正中 |
| 由香 | 背面看得清高马尾，发圈在马尾根上；备用发圈只在左腕；奶白色的鞋底没被抠掉；后兜没有杂志不要紧 |
| 直樹 | 耳机的头梁绕在后颈；手表只在左腕；没有眼镜 |

**常用修改说法（Tripo 单张修改）：**

| 问题 | 写这句 |
|---|---|
| 配件跑到另一边 | `Move the [item] to the character's own [left/right] side; it must not appear on the other side.` |
| 配件变成两个 | `There is only one [item], on the character's own [left/right] side. Remove the extra one.` |
| 背面看不到马尾 | `Show her high black ponytail tied with a large black scrunchie, hanging down to between the shoulder blades.` |
| 背面看不到相机带子 | `Show the thin camera strap running diagonally across her back from her right shoulder to her left hip.` |
| 比例和别的视图不一样 | `Match the front view exactly: same height, head size, shoulder width, leg length and pose.` |
| 背面出现了脸或五官 | `This is the back view: show only the back of the head and hair, no face.` |

### 4.2 建模

| 用什么 | Tripo 设置 | 用途 |
|---|---|---|
| 0-1 ~ 0-5 生成并检查过的四张视图 | 多视角转模型，四张都放，面数 ≤ 20k，Quad remesh，**做 Auto Rig** | 正式的游戏模型 |
| L | 不交给 Tripo | 只用来检查五个人在黑暗里分不分得开 |

- Tripo 多视角最多放四张：正面必填，左、背面、右至少再放一张。Tripo 自己生成的四张一般不用自己摆位置；走备用办法时，正面放正面位，背面放背面位。
- **导出**（2026-11-26 定）：格式选 **GLB**，纹理分辨率 4K，**打开“导出骨骼”**，大小不填，文件名填人名（`Daisuke` / `Miho` / `Kenta` / `Yuka` / `Naoki`）。放进 `Assets/_Art/Source~/Explorers/`，这个文件夹 Unity 不会导入。GLB 一个文件就带着模型、骨骼和贴图；进 Unity 的 FBX 由 Blender 导出。

### 4.3 之后在 Blender 里做

- 检查：`Assets/_Art/Tools~/explorer_inspect.py`（Blender 无界面运行）统计面数、骨骼、贴图，渲正面 / 两侧 / 背面、脸和手；`explorer_sheets.py` 拼成检查图，都在 `Source~/Explorers/review/`。
- Tripo 导出的 GLB（2026-11-26 第一批）：全身约 1 m 高；全是三角面；只有一张 4K 颜色贴图；骨骼 62–65 根，名字是 `Hips`、`Spine`、`Chest`、`UpperChest`、`Neck`、`Head`、`Left_Eye`、`Left_Shoulder`、`Left_UpperArm`、`Left_LowerArm`、`Left_Hand`、手指、`Left_UpperLeg`、`Left_LowerLeg`、`Left_Foot`、`Left_Toes` 这一套（右边同名）。带骨骼的文件里还多一个 2 m 大、没绑定的 `Icosphere`，导入后删掉。
- 缩放（Unity 1 单位 = 1 米）：大輔、健太、直樹约 **1.72 m**；美穂、由香约 **1.66 m**。
- 五个人要换到同一套骨骼上（Tripo 自动绑出来的骨骼各不相同）。箱人的 8 个折叠姿势和第三人称拉人动画都做在这套骨骼上。
- **统一骨骼**（2026-11-26 做好，当天确认）：`Assets/_Art/Tools~/explorer_rig.py`，Blender 无界面运行 `fit` 模式，再用 `explorer_sheets.py <review> fit` 拼检查图。
  - 共用骨骼 `Explorer_Skeleton`：五个人的 Tripo 骨骼按“脚踝到眼睛”的长度对齐后取平均，再左右对称；66 根，名字沿用 Tripo 的（Unity Humanoid 认得）。
  - 身体用各自的 Tripo 权重挪到共用骨骼上：每根骨骼转到共用骨骼的方向，沿骨骼拉伸到共用的长度；头不变形，只平移到眼睛对齐。
  - 结果：男生眼睛 1.60–1.61 m，最高点 1.73–1.74 m（含帽子、兜帽）；女生用同一套骨骼 ×0.965，眼睛 1.55–1.56 m，美穂最高点 1.67 m，由香的马尾到 1.74 m。和第一人称镜头 1.58 m 最多差 3.3 cm。
  - 体型变化最大的是由香（腿 −9%，躯干 +16%），其次是健太（躯干 −9%，腿 +5%），其他人在 ±6% 以内；脸和发型不变。
  - 文件：`Source~/Explorers/Explorers_Fit.blend`（每人一个 `<名字>_Rig`，共用同一份骨骼数据；女生的缩放在物体上，导出 FBX 时应用）；检查图 `review/fit_compare.jpg`、`review/fit_crouch.jpg`；数据 `review/fit_report.json`。
- **手（2026-11-28 换成 MakeHuman 的手，当天确认）**：`Assets/_Art/Tools~/explorer_hands.py build <MakeHuman 文件夹> Explorers_Fit.blend Explorers_Hands.blend <review> <textures>`；`explorer_hands.py beauty <blend> <review> final` 出第一人称和近景渲染（Cycles，三盏灯）；检查图 `explorer_sheets.py <review> hands` → `review/details_hands.jpg`，数据 `review/hands_report.json`。
  - 经过：Tripo 的手形状不行（没有指甲、指尖是平的、手指粘连）；先试了 Blender Studio 的雕刻基础模型加程序上色（脚本里还留着这条路，第一个参数给 .blend 就走它），用户看了说“不像真的手”，改用 MakeHuman。
  - 来源：MakeHuman（素材 CC0，见 `LICENSE.ASSETS.md`），放在 `Assets/_Art/Import~/r8_makehuman`（约 10 MB，不提交）：`base.obj`（基础网格，手上有建模的指甲）、`default.mhskel`（骨骼，带每个手指关节的位置）、`default_weights.mhw`（配套蒙皮权重）来自 GitHub `makehumancommunity/makehuman`；两张皮肤照片贴图 `young_lightskinned_male_diffuse3.png`、`young_lightskinned_female_diffuse3.png` 取自官方素材包 `makehuman_system_assets_cc0.zip`（只取了这两个文件）。
  - 网格：基础网格的左手加 9 cm 小臂，每只 3416 三角面；右手是镜像。男手加粗 6%，女手收细 5%。
  - 骨骼和蒙皮：手指关节直接用 MakeHuman 骨骼里的位置，权重用它自带的（掌骨并进 Hand，小臂两段并进 LowerArm）。握拳测试自然。
  - 位置：手腕中心放在小臂骨骼的延长线上，手自己的轴线和小臂同向（之前按中指指根对位，偏离小臂中线约 1 cm，像“插进去的”）。
  - 默认姿势：静止姿势是自然放松（四指收拢、从食指到小指越来越弯，拇指靠向食指），烘进了网格和骨骼的静止状态。
  - 贴图：MakeHuman 的皮肤是全身共用一张 2048 图，手只占约 400 像素；裁出手的部分放大到 1024、做了锐化，再按每个人原来的肤色调色，存成 `textures/Hands_<名字>_Color.png`（Alpha 是光滑度）。法线贴图 `Hands_Male_Normal.png` / `Hands_Female_Normal.png` 是从照片的明暗算出来的细纹，强度 1.0。近看偏软，没有毛孔级细节。
  - 袖口：原来手的皮肤按贴图颜色删掉；袖口开口做了里面（袖口边向里翻，沿袖筒往上 3 cm 再收到小臂上）。小臂只在会穿出袖子的地方往里收。
  - 饰品：美穂右手的编绳在外侧用一个平面切断，绳子和下面的旧手腕保留。大輔、直樹的手表和由香左腕的发圈（Tripo 生成的太糊）连同下面的旧皮肤整个删掉，重做的见下面“手腕饰品”。
  - 左袖口（2026-11-28）：大輔、直樹、由香的左袖口往上收了 1.2 / 2.9 / 1.5 cm（袖子最后 11 cm 均匀压短，像被推上去），给手表和发圈腾出位置；右袖口不动。露出来的小臂皮肤颜色取手腕一圈的肤色顺着手臂延伸。
  - 已知的不足：手的贴图分辨率有限。
  - 面数：每人多约 5000 三角面，五个人现在是 2.1–2.3 万。
- **细节**（2026-11-26 做好，2026-11-28 确认）：`Assets/_Art/Tools~/explorer_details.py`，读 `Explorers_Hands.blend`，写 `Source~/Explorers/Explorers.blend`（以后导出 FBX 用这一份），再用 `explorer_sheets.py <review> details` 拼检查图 `review/details_*.jpg`，数据 `review/details_report.json`。
  - 脸部平滑（五个人）：只沿法线移动，贴图不滑动；眼睛、眉毛、嘴一起平滑，头发不动；平均移动 0.8–0.9 mm，最多 2.5 mm。贴图上原有的斑点没动。
  - 直樹的圆框眼镜：单独的物体 `Naoki_Glasses`（暗金色细金属框 + 半透明镜片两个材质，1848 三角面），全部挂在 Head 骨骼上。本地玩家隐藏头的时候要一起隐藏。
  - 健太的罗纹袖口：并进身体网格（+2560 三角面），包在新手外面，从原来罗纹的接缝开始，手背多盖 4.4 cm（到指根的一半），小指一侧 3.2 cm，手心 1.5 cm，拇指一侧 1 cm（拇指露在外面）。罗纹贴图取自原来的袖口，权重取自袖口下面的手臂。
  - 由香的怪谈杂志：卷起来的 A5 杂志（长 21 cm，半径 2.4 cm），插在右后裤袋，露出 13 cm，向后倾 20°；并进身体网格（连口袋补片 +1476 三角面），用第二个材质 `M_Explorer_Yuka_Magazine`。口袋布做成一块鼓起来的补片盖住杂志下半截。口袋以上跟 Hips 骨骼，口袋里面跟牛仔裤的权重（蹲下时不会从裤子里戳出来）。
  - 杂志贴图 `Source~/Explorers/textures/Yuka_Magazine.png` 由 `Tools~/explorer_magazine.py` 生成：虚构的 1998 年月刊《幽冥通信》，没有真实刊名和品牌。字用 Windows 自带的游ゴシック字体画成图片（字体文件不进项目）；发售前建议换成开放授权的字体（比如 Noto Sans JP）重新生成一次。
- **手腕饰品**（2026-11-28 重做，当天确认）：`Assets/_Art/Tools~/explorer_wrist.py`，由 `explorer_details.py` 调用，结果在 `Explorers.blend` 里。先生成了三张参考图（`Source~/Explorers/refs/ref_*.jpg`），照着建模；对照图 `explorer_wrist.py -- Explorers.blend <review> final` 加 `explorer_sheets.py <review> wrist` → `review/details_wrist.jpg`。
  - 大輔的电子表 `Daisuke_Watch`（2692 三角面）：黑色树脂方壳 30 × 33 × 9 mm，凸起的表圈，液晶屏显示 21:47（七段数字是画出来的贴图），四个钢按钮，带横纹的树脂表带 22 → 17 mm，钢表扣和表带环。
  - 直樹的指针表 `Naoki_Watch`（2404 三角面）：圆形钢壳直径 31 mm，米白表盘加黑色刻度，三根指针是实体，表冠朝手的方向，四个表耳；棕色皮表带 16 → 14 mm，两边米色缝线，钢表扣，两个皮表带环。
  - 由香的备用发圈 `Yuka_Scrunchie`（3744 三角面）：黑色布发圈，粗约 21 mm，褶子是建出来的，细皱纹在法线贴图里；贴着皮肤的一侧压平，不会穿进手腕。美术设定写的是发圈，不是珠串。
  - 三样都是单独的蒙皮物体（各一个材质），挂在各自的骨架下。手表整块跟 `Left_LowerArm`（硬的，不变形）；发圈用手腕皮肤的权重。位置在手腕最细的地方，表壳底面贴着手腕背面，表带沿手腕截面的外轮廓绕一圈。
  - 贴图在 `Source~/Explorers/textures`，都是 1024：`Watch_Daisuke_Color.png`、`Watch_Naoki_Color.png`（表盘、表带、纯色块排在一张图上）和各自的 `_Mask.png`（R 金属度，A 光滑度，对应 URP Lit 的金属贴图）；`Scrunchie_Yuka_Color.png`（1024 × 512，Alpha 光滑度）和 `Scrunchie_Yuka_Normal.png`。
  - 尺寸比真表小约一成：MakeHuman 的手腕偏细（宽约 49 mm），按真实尺寸会显得太大。
  - 本地玩家的第一人称手臂要一起显示这三样。
- **导出到 Unity**（2026-11-28，用户确认外观后做）：`Assets/_Art/Tools~/explorer_export.py -- Explorers.blend <Models/Characters/Explorers> <Textures/Characters/Explorers>`，再在 Unity 里跑 `Hako → Art → 探索者：材质和预制体`（`Editor/ExplorerSetup.cs`；命令行 `-executeMethod HakoOnna.Art.EditorTools.ExplorerSetup.SetupAndCheck`）。
  - 每人一个 FBX（1.2–1.6 MB）：`Armature`（66 根骨头）、`Body`、`Arms`（只有上臂到指尖，7.8–11k 三角面，第一人称用）、有的人还有 `Watch` / `Scrunchie` / `Glasses`。女生的 0.965 缩放已经烘进骨骼和网格，所有节点缩放都是 1。每个顶点最多 4 根骨头。
  - 朝向：导出前绕竖轴转 180°，进 Unity 后脸朝 +Z、左手在 −X，脚底在原点。
  - 贴图 19 张（约 24 MB）：身体用 Tripo 原来的 4096 JPEG，字节原样写出；其余是 1024 的 PNG。
  - Unity 里：Humanoid（Avatar 由模型自己生成，五个都有效；没映射的只有可选的眼睛和下巴），16 个 URP Lit 材质，预制体 `Resources/Explorers/Explorer_<名字>`，根节点上是 `ExplorerVisual`。检查图在 `Docs/screenshots/explorers`。
  - **动作**（2026-11-28，用户让去找 CC0 动作包并批准下载）：Quaternius 的 Universal Animation Library 1、2 免费版（CC0，itch.io）。`Editor/ExplorerAnimSetup.cs` 把包里的 Unity FBX 临时按 Humanoid 导入，把 11 个动作另存成独立的 `.anim`（`Assets/_Art/Animations/Explorers`，约 4 MB），建控制器 `Explorer.controller`（站 / 走 / 慢跑按速度混合、蹲、腾空，和 5 个单独的动作：伸手、拿起、跪下摆弄、掀箱盖、对讲机；用户 2026-11-28 定只留游戏里必要的，坐、说话、挨打、倒地等没有放），由 `ExplorerVisual.Animate` / `PlayAction` 驱动。免费版只有向前的动作：横移靠转身加转头，后退靠倒放。预览 `Docs/screenshots/explorers/anim_preview.gif`、`sheet_anim_actions.jpg`。用户 2026-11-28 看过并确认这 11 个动作（可以定）。
- 第一人称手臂：只显示模型的手臂部分。袖子和手是玩家自己看得最多的地方，袖子的条纹、扣子、抓绒质感和美穂的手绳要在贴图上补细。
  - 手已经换成精细的（见上面“精细的手”）。袖子贴图还没补细。
- 箱人版以后用这五个模型改（美术设定文档 6.3），不另外出图。

---

## 5. 修图与补救（ChatGPT 的正面图）

**局部修改，不要整张重画：**
- 在 ChatGPT 里点开图片，用选择工具圈出画错的地方，然后写：
  `Fix only the selected area: [要改成什么]. Keep everything else exactly as it is.`
- 整体只差一点时：
  `Keep everything exactly the same; only change: [要改的地方].`

**常见问题的补充说法：**

| 问题 | 发这句 |
|---|---|
| 配件画在了错的一边 | `The [item] is on the wrong side. It belongs on the character's own [left/right] — the viewer's [right/left] in this front view. Keep everything else exactly as it is.` |
| 人物串了 | `This is Character [N], [name]. Use only the clothes and accessories the brief gives this character; remove the [item], which belongs to someone else. Keep everything else exactly as it is.` |
| 太好看，像偶像或模特 | `Make this character look like an ordinary Japanese university student of the late 1990s: a plainer face, natural skin texture, no beauty filter. Keep everything else exactly as it is.` |
| 衣服太现代 | `The clothes look too modern. Make every garment period-accurate for Japanese street wear around 1998, slightly worn. Keep the colours and the layout.` |
| 出现 logo 或文字 | `Remove every logo, brand mark and piece of text. Keep everything else exactly as it is.` |
| 出现红色 | `Remove all red: change the [item] to [colour]. Keep everything else exactly as it is.` |
| 手里拿着东西、手指粘在一起 | `Hands empty, fingers slightly spread and clearly separated. Keep everything else exactly as it is.` |
| 头发贴着衣领 | `Leave a clear gap between the ends of the hair and the collar and shoulders. Keep everything else exactly as it is.` |
| 底不是纯白，或者有地面阴影 | `Make the background plain pure white with no floor shadow. Keep the character exactly as it is.` |
| 有透视（头大脚小、俯拍或仰拍） | `Redraw as a straight-on, orthographic-looking front view from waist height, with no perspective. Keep the character exactly as it is.` |

**每张图的检查清单：**
- [ ] 和第 1 节一致：头部轮廓、外套颜色、配件都对
- [ ] 左右不对称的配件在对的一边（第 0 节的表；正面图里人物的右边在画面左边）
- [ ] 没有拿别人的衣服或配件
- [ ] 没有红色，身上没有大面积纯白，没有 logo 和文字
- [ ] 正面直视、没有透视；头和脚都在画面里，四周留白
- [ ] 纯白底，平光，没有地面阴影；手里没东西，手指分开
- [ ] 特意不画的没画：直樹的眼镜、健太盖住手背的袖口、由香后兜的杂志；头发和衣领之间有缝
