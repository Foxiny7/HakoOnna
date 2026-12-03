# 山伏的干尸 — 正面图提示词 V1.0（ChatGPT 画正面 → Tripo 生成多视角 → 建模）

> 2026-12-02 写。样子是用户 2026-12-02 定的（返工文档 2.5 最后一条，美术设定 6.6）：干尸，靠墙坐着，锡杖断成两截横在身上，法螺贝系在腰上；他靠着的那扇钉死的旧门上的符纸改成烧焦、撕破的样子。
> - 现成的模型 2026-12-02 找过：Sketchfab 搜 “yamabushi” 没有结果，BOOTH 和 Unity 商店里也没有山伏。能买到的干尸都是通用的埃及式或西式，山伏的装束还得从头做，所以照探索者的做法走。
> - 提示词用**英文**写，每条上面有中文说明。提示词里不出现任何游戏名或现有作品名。
> - 这一轮只做一张正面全身像，交给 Tripo 建模。

---

## 0. 工作流程

1. 开一个**新的** ChatGPT 对话，第一条消息发第 1 节（人物和风格的设定），等它回一句确认。
2. 发第 2 节的提示词，出正面图，按第 3 节检查。哪里不对，用第 6 节的说法只改那一处，不要整张重画。
3. 满意了，传到 Tripo 生成多视角（正面、左、背面、右），按第 4 节检查，再用四张一起建模、导出。生成和修改都花 Tripo 的额度。
4. GLB 放进 `Assets/_Art/Source~/Yamabushi/`（Unity 不导入这个文件夹），告诉我。后面的 Blender 和 Unity 我来做（第 5 节）。

**图里特意不画、以后在 Blender 里做的：**
- 坐着的姿势：Tripo 要的是 A 字站姿的模型，姿势在 Blender 里摆。
- 锡杖：断成两截，横在他腿上。
- 他的笔记：【建议】沿用日记的和綴じ笔记本，放在他腿上，左手压着。

**图里要画清楚的：**
- 头上的小黑帽（頭襟）和系在下巴下面的绳子：最能认出他是山伏的东西。
- 結袈裟上的毛球：正面 4 个，发黄发灰，不是红的（红色只留给郁子的和服）。
- 法螺贝：只有一个，挂在他自己的左胯（画面右边）。Tripo 只看这一张图去猜其余三面，正面画错了边，四张视图会跟着错。
- 空着的手，手指分开；手、脚和两腿之间的空隙看得清。破布条太长会把它们粘在一起，Tripo 分不开。

**左右一律指人物自己的左右。**正面图里，人物的左边在画面右边。

---

## 1. 人物和风格的设定（新对话第一条消息，整段复制）

```
I'm art-directing an original Japanese horror video game. In this conversation you will draw one character as a clean, full-body front view that will be turned into a 3D model. Read this brief, reply with one short sentence to confirm, then wait for my image request.

== THE CHARACTER ==
The mummified remains of a yamabushi — a Japanese mountain ascetic of the Shugendo tradition — who came to an abandoned country house decades ago to free a restless spirit and died there. His body has dried out over the decades in the closed house. In life he was a small, wiry Japanese man of about fifty, around 162 cm tall; now his body is gaunt and shrunken, but his outfit still sits on him the way it was worn.

Face and skin: naturally mummified — dried out, not rotting and not gory. Dark brown, leathery skin shrunk tight over the skull and bones; sunken, empty eye sockets in shadow; a collapsed nose; dried lips drawn back from long, yellowed teeth; a few wisps of thin grey hair at the sides and back of the head. Thin, bony hands with long, dried fingers like claws, the skin tight over the knuckles. No blood, no open wounds, no exposed organs, no insects.

Outfit (traditional Shugendo attire, worn for decades and decayed):
- Tokin: a small, black, lacquered, pleated pillbox cap worn on the forehead, held by a thin black cord tied under the chin.
- Suzukake: a hemp jacket with wide sleeves and matching pleated hakama trousers; undyed hemp faded to a dirty off-white and ash grey, stained with dust and old grime; the hems and sleeve ends torn into short, ragged strips.
- Yuigesa: a narrow stole over both shoulders carrying six round, fluffy pompoms — four on the chest, two on each side, and two on the upper back. The pompoms are faded to a dirty yellowish grey, matted and clumped.
- Kyahan: dirty off-white cloth leg wrappings from the knee to the ankle.
- Waraji: worn straw sandals tied with straw cords.
- Horagai: one conch-shell trumpet in a loose, knotted rope net, hanging from a cord tied to his belt at his left hip.

== LEFT AND RIGHT ==
"Left" and "right" always mean the character's own left and right. In a front view his left side appears on the viewer's right.

== STYLE ==
A clean, physically based 3D character render for image-to-3D conversion: plain pure-white background, soft even studio light from the front, no cast shadows on the floor or the background, no grain, no depth of field, no post effects, everything in sharp focus, true material colours.

== FRONT VIEW ==
A technical reference for 3D modelling, not a mood piece. Format: 2:3 portrait. One figure, full body, seen perfectly straight-on from the front, centred, with the head and feet fully inside the frame and an empty margin all around the figure.
Pose: although he is a mummified body, show him standing in a relaxed A-pose purely as a modelling reference — the final pose is set later in 3D. Standing straight, feet hip-width apart and flat, arms straight and angled about 45 degrees down and away from the body, palms facing down, fingers slightly spread and clearly separated. Head level and facing straight ahead.
Camera: long lens at waist height, orthographic-looking, no perspective distortion, no tilt.
This one view is all the 3D modeller gets, so every item must be visible from the front and sit on the correct side.

== RULES ==
- Exactly one head, two arms, two legs and five fingers per hand.
- The hands are empty: no staff, no rosary, no scroll, no paper.
- Only the items listed above. The conch is the only thing hanging from his belt.

== ALWAYS AVOID ==
any red or crimson (on the pompoms, the cords or anywhere else), persimmon-orange robes, a Buddhist monk's robes, a wide straw hat, a shaved head without the cap, Egyptian-style bandages, a clean white skeleton, rotting flesh, blood, gore, insects, anime or manga style, cartoon proportions, a backpack or a wooden box frame on the back, a fur pelt on the back, staffs or weapons, logos, readable text, captions, watermarks, borders.
```

---

## 2. 图 Y-1：正面图

**画面：**干尸站成 A 字。额头上的小黑帽，下巴下系着绳；灰白的麻衣和袴，下摆、袖口破成短短的布条；胸前 4 个发黄发灰的毛球；腿上缠着灰白的脚绊，脚上是草鞋；法螺贝挂在他自己的左胯（画面右边）。脸看得出是干尸，但没有血。

```
IMAGE Y-1 — FRONT VIEW: the mummified yamabushi
Black pleated tokin cap on his forehead, its cord tied under the chin; ragged off-white hemp suzukake jacket and pleated hakama; the yuigesa stole with four matted, yellowish-grey pompoms on the chest; off-white kyahan leg wrappings; straw waraji; one conch-shell trumpet in a rope net hanging from a cord at his left hip (the viewer's right).
For this image: the face is clearly mummified — dark brown leathery skin, empty eye sockets, lips drawn back from the teeth — but not gory. The torn strips on the hems and sleeves stay short, so the hands, the feet and the gap between the legs stay clearly visible. The conch hangs at hip height on the outside of his left thigh and does not touch the hand.
Style: the clean front-view model render from the brief.
```

---

## 3. 检查正面图

- 一个人，全身正面，A 字站姿；头和脚都在画面里，四周留白；底是纯白。
- 脸是干尸：深褐色的干皮紧贴着骨头，眼窝空了，露着牙。没有血，没有伤口。不是白骨，也不是缠绷带的埃及木乃伊。
- 头上是小黑帽（頭襟），不是斗笠，也不是和尚的光头；下巴下面有系绳。
- 胸前 4 个毛球，发黄发灰，不是红的。
- 法螺贝只有一个，在他自己的左胯（画面右边）。
- 衣服是灰白的麻，破成布条但不长；手、脚和两腿之间的空隙看得清。
- 手里没有东西，手指分开，每只手五根。
- 没有锡杖、念珠、背箱、背后的毛皮、文字、水印。

---

## 4. 交给 Tripo

### 4.1 生成多视角

在 Tripo 里上传正面图，生成多视角（正面、左、背面、右四张）。哪张不对，只改那一张；改不好就重新生成一次多视角。截图发给我也可以，我帮你对。

**四张都要对的地方：**
- 四张是同一个人：身高、头身比、肩宽、腿长一样，A 字站姿一样。
- 法螺贝只有一个，在他左胯；背面看得到系它的绳子绕过腰。
- 背面：没有脸；看得到頭襟的系绳绕到脑后，和結袈裟背上的 2 个毛球。
- 侧面：帽子是额头上的一个小方块，不是盖满头顶的帽子。
- 底是干净的白，草鞋底没被抠掉。

**常用修改说法（Tripo 单张修改）：**

| 问题 | 写这句 |
|---|---|
| 法螺贝跑到另一边，或变成两个 | `There is only one conch-shell trumpet, hanging at the character's own left hip. Remove any other.` |
| 背面出现了脸 | `This is the back view: show only the back of the head, the cap's cord and the thin grey hair, no face.` |
| 背面没有毛球 | `Show the two pompoms of the yuigesa stole on his upper back, matching the front.` |
| 毛球变成红色 | `Make all six pompoms a faded, dirty yellowish grey. No red anywhere.` |
| 比例和正面不一样 | `Match the front view exactly: same height, head size, shoulder width, leg length and pose.` |

### 4.2 建模和导出

- 和探索者一样：四张都放，多视角转模型，面数 ≤ 20k，Quad remesh，**做 Auto Rig**（只用来在 Blender 里摆姿势，游戏里不带骨骼）。
- 导出：格式 **GLB**，纹理 4K，**打开“导出骨骼”**，大小不填，文件名 `Yamabushi`。
- 放进 `Assets/_Art/Source~/Yamabushi/`。

---

## 5. 之后我来做的（Blender、Unity）

1. 检查模型：面数、骨骼、贴图，渲正面、侧面、背面和脸。
2. 摆姿势：用 Tripo 自己绑的骨骼（他不动，不用换成探索者那套骨骼）。背靠玄関东墙那扇钉死的旧门旁边的墙坐着，腿伸出去，头垂到胸口，左手压着腿上的笔记。
3. 手：Tripo 的手形状一般不行（探索者那次就是）。先看生成出来的样子，不行就用项目里已有的 MakeHuman 手（CC0）改成干枯的爪子，贴干皮的贴图。
4. 锡杖：在 Blender 里做，木杆断成两截，断口是劈开的木纤维，铁头上 6 个锈环，横在他腿上。
5. 烘成静态模型：姿势烘进网格，删掉骨骼，连锡杖不超过 2 万三角面。
6. 留位置：搜出来的东西放在腿上和右手边，3 个位置，和容器的 3 个格子一样；他的笔记一个位置；搜的交互点；一个碰撞体。
7. Unity：材质、预制体，放进玄関，避开 3 个容器和门洞；那扇门上的符纸改成烧焦、撕破的样子。拍审核图（从门口进来、近看、俯视）给你看。
8. 外观定了以后，另做一轮接进游戏：像容器一样搜，身上 1–3 件从気付け薬、お守り、电池里挑（返工 2.5）。

---

## 6. 修图（ChatGPT 的正面图）

**局部修改，不要整张重画**：每句都以 “Keep everything else exactly the same.” 开头，只说要改的那一处。

| 问题 | 写这句 |
|---|---|
| 脸太烂、有血 | `Keep everything else exactly the same. Make the face a dry, naturally mummified face: dark brown leathery skin tight over the skull, empty eye sockets, dried lips drawn back from the teeth. No blood, no wounds, no rotting flesh.` |
| 画成了白骨 | `Keep everything else exactly the same. Cover the skull and the hands with dried, dark brown leathery skin; he is a mummified body, not a bare skeleton.` |
| 帽子不对 | `Keep everything else exactly the same. Replace the headwear with a small black lacquered pleated pillbox cap (tokin) worn on the forehead, its thin black cord tied under the chin.` |
| 毛球是红的 | `Keep everything else exactly the same. Make all the pompoms a faded, dirty yellowish grey, matted and clumped. No red anywhere.` |
| 法螺贝在错的一边 | `Keep everything else exactly the same. Move the conch-shell trumpet to the character's own left hip (the viewer's right). There is only one.` |
| 手里拿了东西 | `Keep everything else exactly the same. The hands are empty, the fingers slightly spread and clearly separated.` |
| 破布条太长，挡住手脚 | `Keep everything else exactly the same. Shorten the torn strips on the hems and sleeves so that the hands, the feet and the gap between the legs are clearly visible.` |
| 背上多了背箱或毛皮 | `Keep everything else exactly the same. Remove the backpack frame and the fur pelt; nothing is carried on his back.` |
