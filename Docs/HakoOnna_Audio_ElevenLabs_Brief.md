# 怪谈研究会的最终探险（代码名 HakoOnna）— 音效制作方案（给 ChatGPT / ElevenLabs）

> 用法：把整份文档发给 ChatGPT。它要为下面每一条音效写出 ElevenLabs Sound Effects 的英文提示词和参数，并在生成后按“验收标准”挑选、剪辑、导出。
> 文件名必须一字不差，游戏代码按文件名从 `Assets/_Game/Resources/Foley/` 加载。

---

## 0. 给 ChatGPT 的总说明

你是一名游戏音效设计师。游戏是**第一人称多人恐怖捉迷藏**，场景是**日本乡下一栋废弃多年的老宅（昭和时代木结构民居）**，带庭院、竹篱笆、石板路、砂石枯山水。夜晚，没有音乐，声音全靠写实拟音。

鬼叫“藏起来的女孩”，外形是**一个小女孩**，藏在宅子里的某个容器（柜子、箱子、壁橱）里。玩家（探索者）逐个打开容器寻找她，打开她藏身的那个时，她会扑出来，并发出尖叫。

**统一风格要求：**
- 写实、干燥、近距离的拟音（foley），**不要**电影化的混响、不要音乐、不要低频轰鸣“恐怖垫音”、不要人声（尖叫除外）。
- 声音应该像在安静的木屋里**近距离（约 1 米）收音**，只带一点点小房间的自然反射。
- 材料是**老旧、干燥、略有松动的日本木器**：桐木、杉木、漆木、铁件合页、藤编、纸拉门。
- 每条提示词用英文写给 ElevenLabs，长度适中、具体描述材质 + 动作 + 节奏 + 结尾。
- 每条至少生成 **4 个候选**，挑最好的一条。

**导出格式（全部一致）：**
- WAV，48 kHz，16-bit
- 一次性音效（容器、脚步、尖叫）：**单声道（mono）**（游戏里是 3D 空间声，立体声会被折叠）
- 环境循环：**立体声（stereo）**
- 开头不留静音（≤ 10 ms），峰值不超过 −1 dBFS
- 文件名区分大小写，严格照抄下表

---

## 1. 容器开/关声（16 个文件）

老宅里共 **45 个容器，分 8 类**。每类有独立的**开启声**和**关闭声**，同类容器共用一套。

**这一组的核心要求：真实，并且有拖尾、时长长一点。**
- 开启：先有一个“动作起头”（卡扣松开 / 木头摩擦起步），然后是**持续的移动声**（推拉、合页转动、抽屉滑出），最后有**自然的余音拖尾**：木板轻微回弹的吱声、铁件轻晃、灰尘落下的细碎声，慢慢消失。
- 关闭：移动声 → **一次明确的落定/撞合声**（这是玩家判断“关上了”的听觉提示）→ 撞合后的**木头共鸣拖尾**、铁件余震，慢慢衰减。
- 拖尾要自然淡出到完全静音，不能被硬切。
- 不要“咚”一下就结束的短促音效。

| # | 容器（数量） | 结构 / 开法 | 开启文件 | 关闭文件 | 建议时长 |
|---|---|---|---|---|---|
| 1 | 押入れ Oshiire 壁橱（4） | 大型纸糊推拉门（fusuma），木框在木轨道上滑动 | `Open_Oshiire.wav` | `Close_Oshiire.wav` | 开 2.5–3.5 s / 关 2.5–3.5 s |
| 2 | 洋服箪笥 YofukuTansu 西式衣柜（4） | 高大双开木门，铁合页 | `Open_YofukuTansu.wav` | `Close_YofukuTansu.wav` | 开 2.5–3.5 s / 关 2–3 s |
| 3 | 箪笥 Tansu 桐木抽屉柜（8） | 大抽屉拉出，桐木与柜体摩擦，铁拉手晃动 | `Open_Tansu.wav` | `Close_Tansu.wav` | 开 2–3 s / 关 2–3 s |
| 4 | 茶箪笥 ChaTansu 餐具柜（4） | 双开小木门，柜内有空的瓷器层板（可有极轻的瓷器轻碰） | `Open_ChaTansu.wav` | `Close_ChaTansu.wav` | 开 2–2.5 s / 关 2–2.5 s |
| 5 | 下駄箱 GetaBako 鞋柜（4） | 单开薄木门，小铁合页，轻、空心感 | `Open_GetaBako.wav` | `Close_GetaBako.wav` | 开 1.5–2.5 s / 关 1.5–2.5 s |
| 6 | 長持 Nagamochi 大木箱（8） | 沉重的掀盖木箱，铁包角，盖子很重 | `Open_Nagamochi.wav` | `Close_Nagamochi.wav` | 开 3–4 s / 关 2.5–3.5 s |
| 7 | 葛籠 Tsuzura 藤编箱（9） | 漆过的藤编箱，掀盖，轻，有藤条的沙沙/嘎吱声 | `Open_Tsuzura.wav` | `Close_Tsuzura.wav` | 开 2–3 s / 关 2–3 s |
| 8 | 米びつ Komebitsu 米柜（4） | 中等木箱，掀盖，盖子木头厚实；里面是空的 | `Open_Komebitsu.wav` | `Close_Komebitsu.wav` | 开 2–3 s / 关 2–3 s |

**每类之间必须听得出区别**：推拉 vs 双开门 vs 抽屉 vs 掀盖；重 vs 轻；木 vs 藤。玩家闭着眼也应该能分辨出是哪种柜子在开。

**提示词示例（供参考，ChatGPT 可改写）：**
- Open_Nagamochi: *"Close-up foley of a heavy antique Japanese wooden chest lid slowly lifted open, old iron hinges creaking, dry cedar wood groaning, lid swinging back and resting, long natural tail of creaks and faint dust settling, quiet dry room, no music, no reverb"*
- Close_Tansu: *"Close-up foley of a large paulownia wood drawer pushed shut into an old Japanese tansu chest, wood sliding friction, solid wooden thud as it seats, iron handle rattling and settling, soft woody resonance fading out, no music"*

**ElevenLabs 参数建议：** 时长手动设置在上表范围内；Prompt Influence 偏高（约 0.5–0.7），让材质描述更准确。

---

## 2. 脚步声（12 个文件）

6 种地面 × 左右脚各一条。游戏每走约 1.1 m（跑步约 1.5 m）播一次，左右脚交替；**停下时代码不再触发新的脚步**，所以每条录音本身必须是**单步、干净、无拖尾**，否则人停下了还会听到声音。

**核心要求：**
- **只有一个脚步**（脚跟 + 脚掌落地），不要两步、不要连续走路的片段。
- **时长 0.20–0.40 s**，结尾硬性淡出到静音（最后 30–50 ms 做 fade-out），**不能有混响尾巴、不能有余响**。
- 音量可以小、轻柔，像穿袜子 / 软底鞋小心翼翼地走（恐怖游戏里探索者是在蹑手蹑脚）。
- 左脚（A）和右脚（B）**是同一材质的两次不同落脚**，音色一致但细节不同，避免机械重复感。
- 参考：《生化危机 7》、《Visage》、《P.T.》、《Phasmophobia》、《Amnesia: The Bunker》中室内慢走的脚步——近距离、干、短、轻，材质辨识度高。

| 地面 | 说明 | 左脚 | 右脚 |
|---|---|---|---|
| Wood 木地板 | 老旧走廊木地板，偶尔轻微吱声（不要每步都吱） | `Step_Wood.wav` | `Step_Wood_B.wav` |
| Tatami 榻榻米 | 草席，柔软、闷、带一点草编的沙沙 | `Step_Tatami.wav` | `Step_Tatami_B.wav` |
| Stone 石板（土间/玄关脱鞋石） | 硬石面，鞋底轻拍，略带砂粒 | `Step_Stone.wav` | `Step_Stone_B.wav` |
| Tile 浴室瓷砖 | 小块瓷砖，略湿，清脆但不响亮 | `Step_Tile.wav` | `Step_Tile_B.wav` |
| Earth 庭院泥土 | 夯实的泥地，夹少量枯叶、细枝 | `Step_Earth.wav` | `Step_Earth_B.wav` |
| Gravel 枯山水砂石 | 细砂石，清楚的颗粒碾压声，但要短、收得干净 | `Step_Gravel.wav` | `Step_Gravel_B.wav` |

**提示词示例：** *"Single soft footstep on old Japanese wooden floorboards, one step only, careful sneaking walk in socks, very close and dry, short, no reverb, no tail"*

**ElevenLabs 参数建议：** 时长设为最小值（0.5 s），生成后**在剪辑软件里裁到 0.20–0.40 s**，只保留一步，并在结尾加短 fade-out。一条生成结果里如果有多步，可以剪出其中最好的两步分别作为 A / B。

---

## 3. 环境声（2 个必做循环 + 可选扩展）

游戏同时播放两层循环，根据玩家在屋内还是庭院，**两层之间约 1.5 秒交叉渐变**。两层都是**无缝循环**。

| 文件 | 内容 | 时长 | 备注 |
|---|---|---|---|
| `Indoor.wav` | 老宅室内：很低的风声从缝隙钻入，偶尔木结构“咔”“吱”的热胀冷缩声，纸拉门被风轻轻震动，极远处的风 | 30–60 s | 很低调，是“安静本身”；不能有明显的标志性事件（会在循环里被听出重复） |
| `Yard.wav` | 夜晚庭院：竹叶被风吹动的沙沙声（一阵一阵），远处的秋虫鸣叫（蟋蟀/铃虫），极远处的风 | 30–60 s | 虫鸣保持“远”，不要压过竹叶 |

**要求：**
- 立体声，循环首尾无缝（ElevenLabs 若有 Loop 选项就开启；否则生成后手动做交叉淡化接缝）。
- ElevenLabs 单次时长有上限，不够长可以生成 2–3 段再拼接、交叉淡化。
- 不要音乐、不要低频“恐怖嗡嗡”、不要人声、不要鸟叫（夜晚）、不要现代声音（车、电器）。
- 室内那条里的“木头咔哒”要稀疏且随机分布，间隔不规律。

### 可选扩展（我建议加，需要另外接入代码）

下面这些是**新文件，目前游戏代码不会读取**，做好后需要由负责玩法代码的人接入。优先级从高到低：

| 文件 | 内容 | 用途 |
|---|---|---|
| `Creak_01.wav` … `Creak_06.wav` | 单次的木梁 / 地板 / 柱子“咔”“吱”声，每条 0.5–2 s，有自然拖尾 | 在室内随机位置、随机间隔（15–60 s）以 3D 声播放，比写死在循环里更真实、不易听出重复 |
| `Wind_Gust_01.wav` … `_03.wav` | 一阵较强的风扫过屋檐，纸拉门 / 雨户（木防雨板）哐啷轻响，3–6 s | 偶发事件，增加紧张感 |
| `Yard_Bamboo_Knock_01.wav` … `_03.wav` | 竹篱笆 / 竹竿被风吹得相互轻敲，1–2 s | 庭院里的随机 3D 点缀 |
| `Threshold_Wind.wav` | 开着的玄关门 / 后门处的气流声，短循环 10–20 s | 放在门口，让进出房屋的过渡更明显 |

---

## 4. 藏起来的女孩尖叫（1 个文件）

| 文件 | `HiderShriek.wav` |
|---|---|
| 时长 | 1.5–2.5 s |
| 格式 | 单声道 48 kHz |

**触发时序（已由代码处理，不要把开柜声做进这条里）：**
1. 玩家打开容器 → 先播放该容器自己的开启声（第 1 节的文件）。
2. 约 0.1 秒后，藏起来的女孩扑向玩家 → **同时**播放 `HiderShriek.wav`。

所以这条音效必须：
- **零起头**：第一帧就是尖叫的爆发，没有吸气、没有前置静音、没有渐入。
- **只有尖叫本身**，不包含柜门声、撞击声、音乐 stinger。

**声音描述：**
- **小女孩**的尖叫（约 8–10 岁），高、尖、刺耳，带撕裂和失真感；不是成年女性的尖叫。
- 非人化处理：带一点不自然的音高扭曲 / 喉音颤动 / 多层叠加，让人觉得“像孩子但不是孩子”。
- 开头最猛烈，然后在 1–2 秒内带着嘶哑的气声迅速衰减。
- 参考：日本恐怖片（《咒怨》《午夜凶铃》）里的尖叫，以及《Visage》《Phasmophobia》中鬼魂扑脸时的尖叫。

**提示词示例：** *"Sudden piercing scream of a ghostly little girl, high-pitched, shrill and distorted, inhuman pitch warble, instant attack with no breath or lead-in, decaying into a raspy hiss, close and dry, horror jump scare, no music"*

> 如果 ElevenLabs 的 Sound Effects 生成的人声不够像小女孩，可以改用 ElevenLabs 的 Voice Design / Voice Changer 生成或处理女孩声音，再叠加 1–2 层失真、降调副本，混合成最终版本。

---

## 5. 交付清单与验收标准

**必须交付的 31 个文件：**
- 容器 16 个：`Open_` / `Close_` × Oshiire, YofukuTansu, Tansu, ChaTansu, GetaBako, Nagamochi, Tsuzura, Komebitsu
- 脚步 12 个：`Step_` × Wood, Tatami, Stone, Tile, Earth, Gravel（各含 `_B`）
- 环境 2 个：`Indoor.wav`, `Yard.wav`
- 尖叫 1 个：`HiderShriek.wav`

**验收检查（每一条都要过）：**
- [ ] 文件名、大小写完全一致，WAV 48 kHz 16-bit，单/立体声符合要求
- [ ] 开头无静音（≤ 10 ms），峰值 ≤ −1 dBFS，没有削波爆音
- [ ] 容器：有起头 + 移动 + 落定（关闭）+ 自然拖尾，时长在表格范围内；8 类之间能听出区别
- [ ] 脚步：单步、0.20–0.40 s、结尾无余响，左右两条不完全相同
- [ ] 环境：无缝循环，听 3 遍以上不出现明显的“同一个咔哒声”重复
- [ ] 尖叫：第一帧即爆发，没有开柜声或音乐混在里面，听起来像小女孩而非成年女性
- [ ] 所有文件里没有音乐、没有现代噪声、没有不相关的人声

**响度参考：** 容器开关约 −18 LUFS（短时），脚步约 −24 LUFS，环境循环约 −30 LUFS，尖叫约 −12 LUFS。游戏内还会再调音量，这只是让素材之间大致平衡。

---

## 6. 房门开关声（13 个文件，2026-11-20 加，需要另外接入代码）

老宅里能开关的门有六种：襖、障子、板戸、玄関的格子玻璃拉门、土蔵的大门、便所隔间的铰链门；縁側朝院子的玻璃拉门锁着，只能晃。游戏在**门开始动的那一刻**播放声音，门的动画很短（0.4–1.4 s），所以声音要和动画对上。

**这一组的要求：**
- 剪好后，开门声的“停住”、关门声的“撞合”要落在下表的时间点上（从文件开头算，±0.05 s）。
- 门会被频繁开关，余音比容器短：停住 / 撞合之后只留 0.3–0.8 s 自然衰减（土蔵大门 1–1.5 s），淡出到完全静音，不要硬切。
- 老宅废弃多年：轨道里有灰和砂，木头干裂、有点变形；但不要每扇门都吱吱尖叫。
- 六种门之间要听得出区别：纸门轻、板门闷重、玻璃格子门哗啦响、土蔵门很沉。
- 导出同第 0 节：WAV 48 kHz 16-bit 单声道，开头静音 ≤ 10 ms，峰值 ≤ −1 dBFS；响度约 −20 LUFS（短时），土蔵大门约 −18 LUFS。
- ElevenLabs：Duration 填表里的“生成时长”，Prompt Influence 约 0.6，每条至少 4 个候选。

| 门（游戏里在哪） | 开门文件 | 关门文件 | 生成时长 | 停住 / 撞合在 | 剪好后长度 |
|---|---|---|---|---|---|
| 襖 Fusuma（房间之间的纸拉门） | `DoorOpen_Fusuma.wav` | `DoorClose_Fusuma.wav` | 1.5 s | 开 0.50 s / 关 0.42 s | 0.9–1.2 s |
| 障子 Shoji（房间朝縁側的格子纸门） | `DoorOpen_Shoji.wav` | `DoorClose_Shoji.wav` | 1.5 s | 开 0.50 s / 关 0.42 s | 0.8–1.1 s |
| 板戸 Itado（台所、勝手口、便所、風呂、納戸、物置、土蔵侧门） | `DoorOpen_Itado.wav` | `DoorClose_Itado.wav` | 2 s | 开 0.70 s / 关 0.60 s | 1.2–1.6 s |
| 格子戸 Koshi（玄関正门，木格子 + 玻璃） | `DoorOpen_Koshi.wav` | `DoorClose_Koshi.wav` | 2 s | 开 0.75 s / 关 0.65 s | 1.2–1.6 s |
| 土蔵の扉 Kura（土蔵正门，又厚又重） | `DoorOpen_Kura.wav` | `DoorClose_Kura.wav` | 3 s | 开 1.40 s / 关 1.20 s | 2.2–3.0 s |
| 便所隔间的铰链门 Stall | `DoorOpen_Stall.wav` | `DoorClose_Stall.wav` | 1.5 s | 开 0.60 s / 关 0.50 s | 0.9–1.2 s |

锁着的玻璃拉门：`DoorRattle_Glass.wav`，生成 1 s，晃动集中在前 0.45 s，剪到 0.6–0.9 s。

**提示词（直接用，不用改写）：**
- `DoorOpen_Fusuma`: *"Close-up foley of an old Japanese fusuma sliding door slid open by hand: a light wooden frame covered in thick paper gliding along a dry, dusty wooden groove, a tiny catch as it starts, a soft hollow papery whoosh with a faint gritty rumble, slowing to a gentle stop with a soft wooden tap, short natural decay, quiet old wooden house, no music"*
- `DoorClose_Fusuma`: *"Close-up foley of an old Japanese fusuma sliding door slid shut by hand: a light paper-covered wooden frame gliding along a dry, dusty wooden groove, a soft hollow papery whoosh, ending in a clear but gentle hollow wooden knock as the frame meets the doorpost, the paper panel buzzing faintly, short soft woody decay, no music"*
- `DoorOpen_Shoji`: *"Close-up foley of an old Japanese shoji door slid open: a very light wooden lattice frame with taut rice paper sliding along a worn wooden track, a delicate rattle of loose lattice joints, a dry papery flutter, stopping with a light wooden tick, very short decay, quiet room, no music"*
- `DoorClose_Shoji`: *"Close-up foley of an old Japanese shoji door slid shut: a very light wooden lattice frame with taut rice paper sliding along a worn wooden track, loose lattice joints rattling, ending in a light hollow wooden clack against the doorpost, the taut paper trembling with a brief dry buzz, very short decay, no music"*
- `DoorOpen_Itado`: *"Close-up foley of a heavy old wooden plank sliding door dragged open: solid, slightly warped boards scraping and grinding along a dry wooden groove, a low uneven wooden rumble that judders once or twice, a creak from the boards, coming to rest with a dull wooden bump, short woody decay, no music"*
- `DoorClose_Itado`: *"Close-up foley of a heavy old wooden plank sliding door pushed shut: solid, slightly warped boards scraping and rumbling along a dry wooden groove, ending in a solid, heavy wooden thud against the doorpost, the boards rattling briefly in their frame, short woody resonance fading out, no music"*
- `DoorOpen_Koshi`: *"Close-up foley of an old Japanese front entrance door slid open: a wooden lattice door with loose glass panes rolling on small worn metal wheels along a rail, a rhythmic rattling rumble, the glass panes chattering in the frame, slowing to a stop with a light glassy rattle, short decay, no music"*
- `DoorClose_Koshi`: *"Close-up foley of an old Japanese front entrance door slid shut: a wooden lattice door with loose glass panes rolling on small worn metal wheels along a rail, a rattling rumble, ending in a firm wooden clack against the doorframe, the glass panes shivering and rattling for a moment, short decay, no music"*
- `DoorOpen_Kura`: *"Close-up foley of a massive old Japanese storehouse door slowly dragged open: a very thick, heavy wooden door grinding on rusty iron rollers along a gritty track, a deep low rumble, a short iron squeal, the heavy door shuddering, coming to a heavy halt with a dull deep thud, low wooden resonance and dust trickling, no music"*
- `DoorClose_Kura`: *"Close-up foley of a massive old Japanese storehouse door slowly pushed shut: a very thick, heavy wooden door grinding on rusty iron rollers along a gritty track, a deep rumble, ending in a massive deep wooden boom as it seals against the frame, iron fittings rattling, dust trickling, low resonance slowly fading out, no music"*
- `DoorOpen_Stall`: *"Close-up foley of a small, thin wooden toilet stall door swung open on old dry hinges: a short rising hinge creak, a light hollow plank, a soft brush of wood at the end of the swing, very short decay, small tiled room, no music"*
- `DoorClose_Stall`: *"Close-up foley of a small, thin wooden toilet stall door swung shut on old dry hinges: a short hinge creak, ending in a light hollow wooden clap against the frame and a small metal latch click, very short decay, small tiled room, no music"*
- `DoorRattle_Glass`: *"Close-up foley of someone yanking a locked old glass sliding door in a wooden frame: two or three quick, hard rattles as the door jolts against its screw lock, loose glass panes buzzing and chattering in the frame, wooden knocks in the track, then silence, no music"*

**验收：** 文件名一字不差；停住 / 撞合落在表里的时间点；余音自然淡出；六种门闭着眼能分出来；没有音乐和人声。

**接入（给玩法那边）：**（2026-12-03 已生成、已接进游戏，见第 12 节；下面是当时的说明。）文件放进 `Assets/_Game/Resources/Foley/`，现在的代码还不会读取。`DoorVisual` 已经有 `Opened` / `Closed` / `Rattled` 事件（门开始动、被晃的那一刻触发），在门上挂 3D 声源播放即可，做法和 `ContainerFoley` 一样。`DoorVisual` 现在还不知道自己是哪种门：要美术在生成房子时给每扇门记上种类（Fusuma / Shoji / Itado / Koshi / Kura / Stall / Glass），程序再按 `Foley/DoorOpen_<种类>` 加载。

---

## 7. 物品落地声（27 个文件，2026-11-24 加，需要另外接入代码）

> 「返工」2026-11-26 原创化返工去掉了白木桩、生锈的锁链、老虎钳（`Pliers`）和 Mary 玩偶，这 12 条不用挑了，也不用接。照常挑的 15 条：汽油、日记、大门钥匙、手电筒，加上原来给亡骸做的 3 条，改给尸骨布包用（返工 4.1）。新物品的落地声在第 8 节。

探索者按 G 把手上的东西丢在地上（V1.2 第 2.9 条）。东西碰到地面的那一刻，在物品的位置播一条 3D 声。9 种物品 × 3 类地面 = 27 条。

**地面分三类**（脚步分 6 种地面，落地声合成 3 类）：

| 落地声的地面 | 包含脚步的哪几种 | 听感 |
|---|---|---|
| `Wood` 木地板 | Wood（走廊、縁側、板の間、楼梯） | 空心，有木头共鸣 |
| `Tatami` 榻榻米 | Tatami；Earth（院子里的泥地） | 闷、软 |
| `Stone` 石地 | Stone（土间、玄関）；Tile（浴室、便所）；Gravel（砂石） | 硬、清脆 |

**这一组的要求：**
- **第一帧就是落地的那一下**（开头静音 ≤ 10 ms）：程序在物品碰到地面的那一刻开始播。
- 一次落地，最多一个小弹跳，然后安静下来；结尾 50–100 ms 淡出到完全静音。剪好后 0.4–1.2 s，锁链和汽油罐可以到 1.5 s。
- 只有这一件东西落地的声音：不要脚步、人声、喘气、捡起来的声音。
- **东西不会摔坏**：娃娃的瓷头只轻轻磕一下，不能有碎裂声。
- 每种物品闭着眼也能听出是什么；同一种物品的三条地面要听得出区别。
- 导出同第 0 节：WAV 48 kHz 16-bit 单声道，峰值 ≤ −1 dBFS。响度（短时）：锁链、断线钳、汽油罐约 −18 LUFS；木桩、手电、娃娃、亡骸约 −21 LUFS；日记、钥匙约 −26 LUFS。
- ElevenLabs：Sound Effects 用最新模型（v3），时长 1.5 s（或 Auto），Prompt Influence 约 0.6，每条 4 个候选挑一个。v3 喜欢短而具体的一句话，下面的提示词直接用，不用改写。

| 物品（`ItemKind`） | 文件 | 提示词 |
|---|---|---|
| 汽油罐 Gasoline | `Drop_Gasoline_Wood.wav` | *Half-full metal jerrycan dropped on old wooden floorboards, hollow tinny clank, liquid sloshing inside, close-mic* |
| | `Drop_Gasoline_Tatami.wav` | *Half-full metal jerrycan dropped onto a straw tatami mat, dull muffled thump, liquid sloshing inside, close-mic* |
| | `Drop_Gasoline_Stone.wav` | *Half-full metal jerrycan dropped on a stone floor, sharp tinny clang, liquid sloshing inside, close-mic* |
| 白木桩 WhiteWoodenStake | `Drop_WhiteWoodenStake_Wood.wav` | *Thick wooden stake dropped on old wooden floorboards, hollow wooden clatter with one small bounce, close-mic* |
| | `Drop_WhiteWoodenStake_Tatami.wav` | *Thick wooden stake dropped onto a straw tatami mat, soft dull wooden thud, close-mic* |
| | `Drop_WhiteWoodenStake_Stone.wav` | *Thick wooden stake dropped on a stone floor, hard bright wooden clack with one small bounce, close-mic* |
| 生锈的锁链 RustyChain | `Drop_RustyChain_Wood.wav` | *Heavy rusty iron chain dropped in a heap on old wooden floorboards, loud rattling links settling, close-mic* |
| | `Drop_RustyChain_Tatami.wav` | *Heavy rusty iron chain dropped in a heap onto a straw tatami mat, muffled jingling links settling, close-mic* |
| | `Drop_RustyChain_Stone.wav` | *Heavy rusty iron chain dropped in a heap on a stone floor, harsh clanking links settling, close-mic* |
| 日记 Diary | `Drop_Diary_Wood.wav` | *Old paper notebook dropped flat on wooden floorboards, soft paper slap, faint page flutter, close-mic* |
| | `Drop_Diary_Tatami.wav` | *Old paper notebook dropped flat onto a straw tatami mat, very soft muffled pat, close-mic* |
| | `Drop_Diary_Stone.wav` | *Old paper notebook dropped flat on a stone floor, crisp paper slap, faint page flutter, close-mic* |
| 大门钥匙 GateKey | `Drop_GateKey_Wood.wav` | *Small old iron key with a wooden tag dropped on wooden floorboards, light metallic clink and a wooden tick, close-mic* |
| | `Drop_GateKey_Tatami.wav` | *Small old iron key with a wooden tag dropped onto a straw tatami mat, tiny muffled tick, close-mic* |
| | `Drop_GateKey_Stone.wav` | *Small old iron key with a wooden tag dropped on a stone floor, bright metallic clink and a wooden tick, close-mic* |
| Mary 玩偶 MaryDoll | `Drop_MaryDoll_Wood.wav` | *Old porcelain doll with a stuffed cloth body dropped on wooden floorboards, soft cloth thump and a small hollow porcelain knock, nothing breaks, close-mic* |
| | `Drop_MaryDoll_Tatami.wav` | *Old porcelain doll with a stuffed cloth body dropped onto a straw tatami mat, soft muffled thump, faint porcelain tap, close-mic* |
| | `Drop_MaryDoll_Stone.wav` | *Old porcelain doll with a stuffed cloth body dropped on a stone floor, cloth thump and a sharp porcelain tick, nothing breaks, close-mic* |
| 亡骸 Remains | `Drop_Remains_Wood.wav` | *Bundle of dry bones wrapped in cloth dropped on wooden floorboards, muffled thump, bones clattering inside the cloth, close-mic* |
| | `Drop_Remains_Tatami.wav` | *Bundle of dry bones wrapped in cloth dropped onto a straw tatami mat, soft thump, faint bones knocking inside, close-mic* |
| | `Drop_Remains_Stone.wav` | *Bundle of dry bones wrapped in cloth dropped on a stone floor, dull thump, dry bones clattering inside the cloth, close-mic* |
| 断线钳 Pliers | `Drop_Pliers_Wood.wav` | *Large steel bolt cutter dropped on old wooden floorboards, heavy metal clank, jaws rattling, close-mic* |
| | `Drop_Pliers_Tatami.wav` | *Large steel bolt cutter dropped onto a straw tatami mat, heavy muffled thud, small metal rattle, close-mic* |
| | `Drop_Pliers_Stone.wav` | *Large steel bolt cutter dropped on a stone floor, loud heavy steel clang, jaws rattling, close-mic* |
| 手电筒 Flashlight | `Drop_Flashlight_Wood.wav` | *Metal flashlight dropped on old wooden floorboards, hollow metal clunk, batteries rattling inside, close-mic* |
| | `Drop_Flashlight_Tatami.wav` | *Metal flashlight dropped onto a straw tatami mat, soft muffled clunk, batteries rattling inside, close-mic* |
| | `Drop_Flashlight_Stone.wav` | *Metal flashlight dropped on a stone floor, bright metal clank, batteries rattling inside, close-mic* |

文件名里的物品名和程序的 `ItemKind` 一字不差（断线钳在程序里叫 `Pliers`）。4 种外观的日记共用 `Drop_Diary_*`。

**验收：**文件名一字不差；第一帧就是落地；没有碎裂声；9 种物品闭着眼听得出来；每种物品的三条地面听得出区别；没有音乐和人声。

**接入（给玩法那边）：**（2026-12-03 已接进游戏：落地声按材质合成 12 类，不再每种物品一套，见第 12 节；下面是当时的说明。）
- 文件放进 `Assets/_Game/Resources/Foley/`，现在的代码还不会读取。
- 物品落地时（`GroundItem` 生成时）在物品位置播一次：
  - 地面类别用 `HouseFoley.SurfaceAt(位置)` 换算：Wood → `Wood`；Tatami、Earth → `Tatami`；Stone、Tile、Gravel → `Stone`；
  - 文件 `Foley/Drop_<ItemKind>_<类别>`；
  - 声源用 `HouseFoley.Source(物品, 音量)`，音高随机 0.95–1.05。
- 中途加入的玩家看到已经躺在地上的物品时，不要播。
- 美术之后会给物品加一个很短的落地动画（从手的高度落下、轻弹一下）。到时改成在动画碰地的那一刻播，接法写在美术 README 里。
- 可选：把物品放回容器时，播同一物品的 `Wood` 那条，音量 0.6。
- **【待定】**丢东西的声音算不算 V1.2 第 2.5 条的“动作声音”（给藏起来的女孩能量）。这是玩法规则，等设计者定。

---

## 8. 第二批：新物品的落地声和玩法声音（40 条，其中 2 条没生成，2026-11-28 加，需要另外接入代码）

规则见 `HakoOnna_Originality_Rework.md`（符纸 2.1、尸骨路线 2.2、对讲机 7.4）。这一批由 Claude 直接在 ElevenLabs 里生成，每条 3–4 个候选，等设计者试听挑选。

- 流程：<https://elevenlabs.io/app/flows/98SDHYN7eEiZLuhYsKHg>，节点的名字就是文件名（不带 `.wav`）。
- 模型 `eleven_text_to_sound_v3`，Prompt Influence 0.5；名字以 `_Loop` 结尾的开了 Loop。
- 导出格式和第 0 节一样：WAV、48 kHz、16-bit、单声道，开头静音 ≤ 10 ms，峰值不超过 −1 dBFS。

### 8.1 落地声（19 条）

要求和第 7 节一样。符纸很轻，三种地面听不出区别，只做一条，剪好后复制成 `Drop_Ofuda_Wood.wav`、`Drop_Ofuda_Tatami.wav`、`Drop_Ofuda_Stone.wav`。尸骨布包用第 7 节已经生成的 `Drop_Remains_*`。

| 物品 | 文件名 | 时长 | 英文提示词 |
|---|---|---|---|
| 符纸 Ofuda | `Drop_Ofuda.wav` | 1.0 s | *Thin stiff paper slip dropped flat onto a floor, very soft papery tick and a brief flutter, close-mic* |
| 木桶 Bucket | `Drop_Bucket_Wood.wav` | 1.5 s | *Empty old wooden bucket with an iron handle dropped on old wooden floorboards, hollow woody knock, handle rattling, one small bounce, close-mic* |
| | `Drop_Bucket_Tatami.wav` | 1.5 s | *Empty old wooden bucket with an iron handle dropped onto a straw tatami mat, dull muffled woody thump, handle rattling, close-mic* |
| | `Drop_Bucket_Stone.wav` | 1.5 s | *Empty old wooden bucket with an iron handle dropped on a stone floor, hard hollow woody clack, handle clanking, one small bounce, close-mic* |
| 绳子 Rope | `Drop_Rope_Wood.wav` | 1.2 s | *Heavy coil of thick hemp rope dropped on old wooden floorboards, soft heavy fibrous thump, close-mic* |
| | `Drop_Rope_Tatami.wav` | 1.2 s | *Heavy coil of thick hemp rope dropped onto a straw tatami mat, very soft muffled fibrous thud, close-mic* |
| | `Drop_Rope_Stone.wav` | 1.2 s | *Heavy coil of thick hemp rope dropped on a stone floor, soft heavy fibrous slap, close-mic* |
| 滑轮 Pulley | `Drop_Pulley_Wood.wav` | 1.5 s | *Old wooden pulley wheel in an iron frame with a hook dropped on old wooden floorboards, heavy wooden knock with an iron clank, close-mic* |
| | `Drop_Pulley_Tatami.wav` | 1.5 s | *Old wooden pulley wheel in an iron frame with a hook dropped onto a straw tatami mat, heavy muffled thud, faint iron rattle, close-mic* |
| | `Drop_Pulley_Stone.wav` | 1.5 s | *Old wooden pulley wheel in an iron frame with a hook dropped on a stone floor, hard wooden clack and a sharp iron clang, close-mic* |
| 火柴 Matches | `Drop_Matches_Wood.wav` | 1.0 s | *Small cardboard box of wooden matches dropped on wooden floorboards, light tap, matchsticks rattling inside, close-mic* |
| | `Drop_Matches_Tatami.wav` | 1.0 s | *Small cardboard box of wooden matches dropped onto a straw tatami mat, tiny muffled pat, matchsticks rattling inside, close-mic* |
| | `Drop_Matches_Stone.wav` | 1.0 s | *Small cardboard box of wooden matches dropped on a stone floor, crisp light tap, matchsticks rattling inside, close-mic* |
| 一抱柴 Firewood | `Drop_Firewood_Wood.wav` | 1.5 s | *Tied bundle of split firewood logs dropped on old wooden floorboards, heavy woody clatter of logs knocking together, close-mic* |
| | `Drop_Firewood_Tatami.wav` | 1.5 s | *Tied bundle of split firewood logs dropped onto a straw tatami mat, heavy muffled thud, logs knocking together, close-mic* |
| | `Drop_Firewood_Stone.wav` | 1.5 s | *Tied bundle of split firewood logs dropped on a stone floor, hard bright woody clatter of logs knocking together, close-mic* |
| 对讲机 Radio | `Drop_Radio_Wood.wav` | 1.2 s | *Small plastic handheld walkie-talkie dropped on old wooden floorboards, hard plastic clack with one small bounce, close-mic* |
| | `Drop_Radio_Tatami.wav` | 1.2 s | *Small plastic handheld walkie-talkie dropped onto a straw tatami mat, soft muffled plastic thump, close-mic* |
| | `Drop_Radio_Stone.wav` | 1.2 s | *Small plastic handheld walkie-talkie dropped on a stone floor, sharp hard plastic clack with one small bounce, close-mic* |

`ItemKind` 里这几种物品叫什么由玩法那边定；定了以后文件名里的物品名跟着改。

### 8.2 符纸（6 条）

| 用在哪 | 文件名 | 时长 | 英文提示词 |
|---|---|---|---|
| 把符纸贴到容器上 | `Ofuda_Stick.wav` | 1.0 s | *Paper talisman slapped flat onto a wooden chest with an open palm, sharp papery smack on hollow wood, close-mic* |
| 贴错容器，或封锁到时第一张烧掉 | `Ofuda_Burn.wav` | 2.5 s | *Sheet of dry paper bursting into flame and burning up in two seconds, loud sudden fiery whoosh, fast crackle, ending in a short hiss, close-mic* |
| 第一张贴对，她在箱子里尖叫 | `Seal_Scream.wav` | 4 s | *Little girl ghost shrieking in rage from inside a closed wooden chest, muffled piercing furious scream, raw and torn, long* |
| 被封住的 20 秒里一直拍箱子（循环） | `Seal_Pound_Loop.wav` | 4 s | *Small fists pounding frantically on the inside of a closed wooden chest, rapid hollow wooden thumps, lid rattling, close-mic* |
| 第二张贴上，封印完成 | `Seal_Finish.wav` | 3.5 s | *Little girl's furious scream from inside a wooden box rising to a peak then abruptly choked off, one deep hollow wooden thud, then silence* |
| 猎杀中符纸贴到她身上，她被弹开（声音键 `hunt_knockback`） | `Hunt_Knockback.wav` | 2 s | *Little girl ghost's sharp pained shriek as she is flung backwards, with a searing sizzling hiss, short, close* |

尖叫的音色要和第 4 节的 `HiderShriek.wav` 像同一个小女孩；挑的时候对着听。

**2026-11-28：`Seal_Scream` 和 `Hunt_Knockback` 没生成。**ElevenLabs 拦下了这两条提示词（“may violate our Terms of Service”），节点是失败状态，没有换说法重试。设计者 2026-11-28 同意用已有的 `HiderShriek.wav` 加工，当天做好了（`Assets/_Art/Tools~/sfx_derive.py`，原文件不改）。设计者当天试听：`Hunt_Knockback` 第 2 版“可以用”；`Seal_Scream` 没提意见。两条还在下面的目录里，等 8.1–8.5 其余的挑好以后一起放进 `Assets/_Game/Resources/Foley/`：
- `Assets/_Art/Import~/sfx_b2/derived/Seal_Scream.wav`，4.0 s：尖叫放慢、叠两段（第二段低一点），加低一个八度的一层，再过“关着的木箱”——低通约 2.3 kHz、箱体的短回声和 3 个共鸣。
- `Assets/_Art/Import~/sfx_b2/derived/Hunt_Knockback.wav`，2.0 s，第 2 版：取尖叫开头约 1.4 秒，一下子升 7 个半音、之后一直停在高 3–4 个半音，带一点疼得发抖的颤；开头加一声贴符的脆响；补了 4 kHz 以上的高频；只加很少一点明亮的房间回声；灼烧的嘶嘶声用噪声合成，比尖叫低 6 dB，一直拖到结尾。第 1 版是音调往下滑、变闷变远，设计者 2026-11-28 听后说钝、沉重、没有身临其境的感觉，所以改成这样。
- 两条都是 WAV 48 kHz 16-bit 单声道，开头没有静音，峰值在 −1 dBFS 以下；响度约 −19、−17.6 dBFS（RMS）。
`Seal_Finish` 生成成功。

### 8.3 井（5 条）

| 用在哪 | 文件名 | 时长 | 英文提示词 |
|---|---|---|---|
| 把滑轮挂到井架上 | `Well_Install_Pulley.wav` | 1.8 s | *Heavy iron hook hung onto an iron bracket, metallic clank, then a short squeak of a wooden pulley wheel swinging, outdoors, close-mic* |
| 把绳子穿过滑轮 | `Well_Install_Rope.wav` | 2 s | *Thick hemp rope pulled through a wooden pulley wheel, fibrous rasp and a few wooden squeaks, outdoors, close-mic* |
| 把木桶系到绳子上 | `Well_Install_Bucket.wav` | 2 s | *Rope knotted onto the handle of a wooden bucket and pulled tight, rope creaking, one hollow wooden knock, close-mic* |
| 打捞的 10 秒（循环） | `Well_Salvage_Loop.wav` | 10 s | *Hauling a heavy load up a deep stone well by hand, old wooden pulley squeaking rhythmically, hemp rope creaking under strain, faint water dripping far below* |
| 捞上来 | `Well_HaulUp.wav` | 3.5 s | *Heavy waterlogged cloth bundle lifted out of well water, water pouring and dripping off it, then set down wet on a stone rim, close-mic* |

### 8.4 焚烧（7 条）

| 用在哪 | 文件名 | 时长 | 英文提示词 |
|---|---|---|---|
| 把尸骨放进炉里 | `Burn_PlaceRemains.wav` | 1.8 s | *Cloth bundle of dry bones dropped into an empty rusty steel oil drum, muffled thump with a hollow metallic boom, bones knocking, close-mic* |
| 放柴 | `Burn_PlaceWood.wav` | 2 s | *Armful of split firewood dumped into a rusty steel oil drum, logs clattering against hollow metal, close-mic* |
| 浇汽油 | `Burn_PourGasoline.wav` | 3.5 s | *Gasoline poured from a metal jerrycan onto firewood inside a steel drum, glugging and splashing liquid, close-mic* |
| 划火柴 | `Burn_StrikeMatch.wav` | 1.5 s | *Wooden match struck on a matchbox, dry rasp then the flare of the flame catching, close-mic* |
| 起火 | `Burn_Ignite.wav` | 2.5 s | *Gasoline-soaked wood igniting inside a steel oil drum, sudden deep whoomp of flame, then roaring fire* |
| 烧 30 秒（循环） | `Burn_Loop.wav` | 10 s | *Fierce fire roaring inside a steel oil drum, loud crackling and popping wood, steady, close-mic* |
| 烧完的收尾 | `Burn_End.wav` | 5 s | *Fire in a steel drum dying down to embers, crackles thinning out, hot metal ticking as it cools, a last soft hiss* |

### 8.5 对讲机（3 条）

| 用在哪 | 文件名 | 时长 | 英文提示词 |
|---|---|---|---|
| 按下通话键 | `Radio_PTT_Down.wav` | 0.6 s | *Walkie-talkie push-to-talk button pressed, plastic click and a very short burst of radio static* |
| 松开通话键 | `Radio_PTT_Up.wav` | 0.8 s | *Walkie-talkie transmission ending, short squelch tail burst of static, then a plastic button click* |
| 接收时垫在人声下面的底噪（循环） | `Radio_Static_Loop.wav` | 4 s | *Quiet steady walkie-talkie receiver static hiss, narrow band, faint crackle* |

接收那头的人声另外要过一层对讲机的音色（窄频、轻微失真），那是代码里的滤波，不是录音。

### 8.6 这一批没做的

- 自救 QTE 按对、按错的提示音：等界面的风格定了一起做。
- 扩展背包的包：种类还没定。
- 井的线索被读到时的提示声：【待定】要不要有。

---

## 9. 猎杀音效（9 个文件，2026-12-02 加，已接进游戏）

用户 2026-12-02 看实机时说“中途没有音效呀”，当天补上。都在 `Assets/_Game/Resources/Foley/`，WAV 48 kHz 16-bit 单声道。**用户还没试听**：候选是按波形量出来的（几下、什么时候落、低频多少、有没有嗡声或人声）挑的，不是听出来的。

| 用在哪 | 文件名 | 时长 | 怎么来的 |
|---|---|---|---|
| 她从容器里出来，落到地上 | `Hunt_Emerge.wav` | 1.0 s | ElevenLabs 第 2 条：手先着地，0.3 秒后身子落下。容器自己的开门声照旧 |
| 抓空 | `Hunt_Whiff.wav` | 0.45 s | ElevenLabs 第 2 条：袖子挥过去的一声 |
| 抓住人 | `Hunt_Grab.wav` | 1.0 s | ElevenLabs 第 2 条：手拍上去，0.34 秒时膝盖落地（原件两下隔 0.9 秒，挪近了，底下垫一层低的闷响） |
| 僵持的 6 秒 | `Hunt_Hold.wav` | 5.6 s | ElevenLabs 第 3 条：筋骨和布被拧紧的吱嘎声，脚本让它从头到尾升 14 dB，到拧断前戛然而止 |
| 拧断脖子 | `Hunt_NeckSnap.wav` | 0.45 s | ElevenLabs 第 1 条（一声脆响加两声碎响）叠第 2 条的脆响，再垫低八度的一层 |
| 尸体倒地 | `Hunt_BodyFall.wav` | 1.45 s | ElevenLabs 第 1 条：先是衣服，0.72 秒时落地（尸体 0.75 秒倒到地上） |
| 她挨了一下（击杀路线） | `Hunt_Hit.wav` | 0.9 s | 第 2 版。ElevenLabs 第 2 条的闷响，叠一声从 `HiderShriek.wav` 做的短促痛叫（0.3 秒就收） |
| 她被打倒（击杀结局） | `Hunt_Death.wav` | 3.0 s | 第 2 版。从 `HiderShriek.wav` 做：整段一声惨叫，挨打时最响，跟着她跪下、倒下一路弱下去，倒地时没了；0.2 秒挨打、0.82 秒跪地、1.58 秒倒地各垫一声闷响 |
| 猎杀中被符纸弹开 | `Hunt_Knockback.wav` | 1.7 s | 第 2 版。纸拍上去的一声，接一声从 `HiderShriek.wav` 做的痛叫，从最高处往下落 |

没有新做、用现成的：
- 她的脚步：宅子自己的 `Step_*`，按她脚下的地面取，音调高 5%–15%（她放大到 1.68 m 以后从 20%–35% 降下来），四肢着地时步子更密。
- 处决时嘴压下来的那一声：`HiderShriek.wav`。
- 最终猎杀的 `FinalHunt_*`：尸骨路线那边做的（rework 2.2）。

提示词（ElevenLabs flow “猎杀音效（出箱、抓、处决、被打）”，`eleven_text_to_sound_v3`，每条 4 个候选）、每条挑了哪个和原因：`Assets/_Art/Import~/sfx_hunt/nodes.json`。小女孩的惨叫没有交给 ElevenLabs（8.2 被拦过），三条都是脚本从 `HiderShriek.wav` 加工的。

**这三条的第 1 版被用户否了（2026-12-02）：“这三个音频我非常不满意 像虫子的叫声”。** 第 1 版的做法：音调比原来的尖叫还高，加了每秒 23–31 次的抖动，补了高频，弹开那条还叠了一层嘶嘶声。又高又抖又嘶，听起来就是虫子。第 2 版的做法：音调和原来的尖叫一样或低 2–3 个半音，不抖，不补高频，不加嘶声，底下垫她自己低八度的一层，贴近、干。**第 2 版用户还没确认。** 和 2026-11-28 的意见（不要往下滑着发闷）不矛盾：这次只是不再往高处推。新版先写到 `Assets/_Art/Import~/sfx_hunt/out/`，加 `--install` 才覆盖游戏里的。

重做：`Assets/_Art/Tools~/sfx_hunt_decode.py`（在 Blender 里把 MP3 解成 WAV）→ `python -I Assets/_Art/Tools~/sfx_hunt.py <项目根> [--install]`（切到动作的时刻，写到 `Import~/sfx_hunt/out/`；加 `--install` 才抄进 `Resources/Foley/`）。连着听一遍：`Assets/_Art/Import~/sfx_hunt/Hunt_Preview.wav`（顺序：出箱、抓空、抓住、僵持、拧断、倒地、挨打、被打倒、弹开）。

每条传多远、多响在 `HuntView.cs` 里（【占位】：动作声 1.5–14 m，叫声 2–24 m）。

没做的：
- 被抓的人自己的声音（喘、呛）：五个人男女都有，要分人做，【待定】要不要。
- 她追人时的喘息或喉音：【待定】要不要；现在追的时候只有脚步。
- 她回到容器：现在没有声音。

## 10. 武器音效（8 个文件，2026-12-03 加，已接进游戏）

用户 2026-12-03：“猎枪和近战要有音效”。当天做完接进游戏。文件都在 `Assets/_Game/Resources/Foley/`，WAV 48 kHz 16-bit 单声道，开头的静音不到 10 ms。**用户还没试听。** 候选是按波形测量挑的，看的是几下、什么时候响、低频多少、亮不亮、像不像一个音调，不是听出来的。

| 用在哪 | 文件名 | 时长 | 怎么来的 | 什么时候响 |
|---|---|---|---|---|
| 挥柴刀 | `Weapon_Nata.wav` | 0.55 s | 第 3 条：一声，带刀刃的金属余音。底下垫它自己低 7 个半音的一层，比镰刀重 | 劈下那一刻最响（挥出后 0.40 秒） |
| 挥镰刀 | `Weapon_Kama.wav` | 0.45 s | 第 3 条：四条里最细最亮的 | 勾过去那一刻最响（0.39 秒） |
| 挥木刀 | `Weapon_Bokken.wav` | 0.50 s | 第二次提示词的第 8 条：一声圆的“呼”。上面薄薄垫一层柴刀的风声 | 劈下那一刻最响（0.58 秒） |
| 开枪 | `Weapon_Shot.wav` | 1.0 s | 第 4 条（低频最多，房间的回声 0.65 秒就没了），开头叠第 3 条前 0.15 秒的脆响 | 扣下那一刻 |
| 没子弹扣扳机 | `Weapon_Empty.wav` | 0.2 s | 第 2 条：一声干的“咔” | 扣下那一刻，最多 0.2 秒一次 |
| 装弹：掰开 | `Weapon_Open.wav` | 0.5 s | 第 3 条：扳机杆一声，枪管落下停住一声，挪成隔 0.22 秒（原件隔 0.46 秒） | 0.10 秒扳杆，0.32 秒枪管停住 |
| 装弹：塞一发 | `Weapon_Shell.wav` | 0.36 s | 第 2 条：滑进去，0.21 秒后到底 | 每发到底那一刻（0.81 秒、1.36 秒） |
| 装弹：合上 | `Weapon_Close.wav` | 0.3 s | 第 3 条：一声实的“咔嗒” | 合上那一刻（塞完后 0.22 秒） |

木刀为什么用第二次的提示词：第一次的 4 条都只是 140 Hz 的一个低音，小音箱、笔记本放不出来。第二次 4 条也都带音调（粗棍子挥起来本来就会“呜”一声），挑了最响、单峰、在 330 Hz 左右的一条。

播放：`Assets/_Game/Multiplayer/NetworkPlayer.WeaponSounds.cs`。
- 每个客户端都在这个人自己的模型上播，3D，挂在手的位置。
- 跟着手上动作的事件走：挥刀、开枪走 `SwungRpc`；装弹、空扣走 `HandsActRpc`。
- 时刻对着 `ExplorerHands` 的动画。手被收起来（被她抓住、拖进去、死了）或换了东西，还没响的装弹声就不响了。
- 挥刀每次音调随机高低 4%，连挥两下不会一模一样。

传多远、多响【占位】：开枪 5–45 m，其余 1.5–12 m。响度：开枪 1，刀 0.75–0.85，装弹和空扣 0.55–0.65。

没做的：
- 刀砍中她：用猎杀那边的 `Hunt_Hit.wav`。它在服务器判中的那一刻响，也就是一挥就响，比画面上劈到早 0.4–0.6 秒。【建议】改成等劈到再响，要改猎杀那边的 `HuntView`。
- 砍空、砍到墙或家具：没有声音。
- 枪声在屋里的回声：没按房间大小区分。

提示词（ElevenLabs flow “武器音效（猎枪、柴刀、镰刀、木刀）”，`eleven_text_to_sound_v3`，每条 4 个候选，木刀 8 个）、每条挑了哪个和原因：`Assets/_Art/Import~/sfx_weapon/nodes.json`。

重做：
1. `Assets/_Art/Tools~/sfx_weapon_decode.py`：在 Blender 里把 MP3 解成 WAV。
2. `python -I Assets/_Art/Tools~/sfx_weapon.py <项目根> [--install]`：切好、对好时刻，写到 `Import~/sfx_weapon/out/`。加 `--install` 才抄进 `Resources/Foley/`。脚本最后打印每个文件的时刻，要和 `WeaponSounds.cs` 的 `WeaponCueAt` 一致。

连着听一遍：`Assets/_Art/Import~/sfx_weapon/Weapon_Preview.wav`，顺序是柴刀、镰刀、木刀、开枪、空扣、掰开、塞弹、合上。

## 11. 物品和宅子里的玩法声音（30 个文件，2026-12-03 加，已接进游戏）

用户 2026-12-03：“没有声音的部分都做一下声音”。当天做完接进游戏。文件都在 `Assets/_Game/Resources/Foley/`，WAV 48 kHz 16-bit 单声道，开头的静音不到 10 ms。**用户还没试听。** 候选是按波形测量挑的，看的是几下、什么时候响、中心频率、低频多少、像不像一个音调，不是听出来的。

两个 ElevenLabs 流程（`eleven_text_to_sound_v3`）：
- 新做的“物品使用音效”：<https://elevenlabs.io/app/flows/gJoLiKl68sB8Xjd1N2a7>，14 条，每条 4 个候选。
- 第 8 节 2026-11-28 那个流程（8.2–8.4：符纸、井、焚烧），每条 3 个候选，这次第一次下载进项目。

### 11.1 手上的物品（每个客户端在这个人的模型上播，3D，1.2–10 m【占位】）

| 用在哪 | 文件名 | 时长 | 挑的哪条、为什么 | 什么时候响 |
|---|---|---|---|---|
| 手电筒开关（`F`） | `Intro/TorchClick.wav` | — | 大门开场那一声，没新做 | 按下就响，没电时也响 |
| 喝提神药 | `Item_Tonic.wav` | 1.1 s | 第 4 条：拿起瓶子、两口吞咽，第一口最有分量 | 瓶子到嘴边（喝的动作 0.37 秒） |
| 贴符纸、对她推符纸 | `Ofuda_Stick.wav` | 0.5 s | 8.2 第 2 条：一声干净的纸拍在空木头上 | 推到最远（0.175 秒） |
| 伏角计举起来 | `Item_Needle.wav` | 1.1 s | 第 3 条：针晃了五下才停，余音最长 | 举起就响 |
| 血银镜举起来 | `Item_Mirror.wav` | 1.45 s | 第 1 条：玻璃的嗡声起得最早（0.13 秒），渗血声底下一直带着音调 | 举起就响 |
| 郁子的相框举起来 | `Item_Photo.wav` | 0.9 s | 第 3 条：木框一声，松了的玻璃响到 0.9 秒 | 举起就响 |
| 狐狗狸的纸 | `Item_Kokkuri.wav` | 1.35 s | 第 3 条：纸声，硬币越滑越响，1.25 秒停住 | 用的那一刻 |
| 相机快门 | `Item_Shutter.wav` | 0.5 s | 第 2 条：咔嚓切到文件开头，和闪光同一帧；后面的过片马达声四条里最响 | 闪光那一刻 |
| 换电池 | `Item_Battery.wav` | 1.85 s | 第 2 条：一开始就拧开盖，1.2–1.7 秒放进去、拧回去；在 2 秒的换电池时间内 | 开始换就响，松手就停 |
| 装胶卷 | `Item_Film.wav` | 1.95 s | 第 2 条：0.4 秒打开后盖，1.5 秒合上，1.85 秒过片；在 2 秒内 | 开始装就响，松手就停 |
| 刀砍到墙、柱子、家具 | `Weapon_HitBlade.wav` | 0.5 s | 第 1 条：砍进木头，四条里最低（1.5 kHz）、余音最长 | 劈下后 0.03 秒（服务器沿挥砍方向探到东西才响） |
| 木刀打到墙、柱子、家具 | `Weapon_HitWood.wav` | 0.45 s | 第 1 条：最有分量的一声（37% 在 250 Hz 以下），弹两下 | 同上 |

### 11.2 宅子里（在事情发生的地方播，每个客户端自己播）

| 用在哪 | 文件名 | 时长 | 挑的哪条、为什么 | 多远【占位】 |
|---|---|---|---|---|
| 放下捕兽夹 | `Item_TrapSet.wav` | 0.75 s | 第 3 条：弹簧压上去，0.25 秒卡住，后面几下小响 | 1.2–10 m |
| 捕兽夹夹住 | `Item_TrapSnap.wav` | 0.65 s | 第 4 条：夹子合上（亮，3.5 kHz），链子响 0.3 秒，四条里最长 | 2–20 m |
| 点廊灯 | `Item_LampLight.wav` | 1.1 s | 第 2 条：划火柴，灯芯着起来，最有分量 | 1.2–12 m |
| 廊灯熄灭（猎杀开始） | `Item_LampOut.wav` | 1.3 s | 第 4 条：噼啪最密、最响，最后灯罩一响 | 1.2–12 m |
| 符纸贴错容器、封印到时烧掉 | `Ofuda_Burn.wav` | 2.0 s | 8.2 第 2 条：一下子蹿起来最猛（0.1 秒从 −60 到 −25 dB），噼啪，最后嘶一声 | 2–18 m |
| 封印：她在箱子里尖叫 | `Seal_Scream.wav` | 4.0 s | 8.2 里说的 `sfx_b2/derived` 那条（`HiderShriek` 加工），这次放进游戏 | 2–22 m |
| 封印的 20 秒里拍箱子（循环） | `Seal_Pound_Loop.wav` | 4.0 s | 8.2 第 2 条：一下一空分得最开（30 dB），小拳头 | 1.5–14 m，封印结束就停 |
| 第二张贴上，封印完成 | `Seal_Finish.wav` | 2.7 s | 8.2 第 3 条：只有它全有，尖叫、1.75 秒掐断、2.2 秒一声空的闷响（另两条掐断就没了） | 2–26 m |
| 挂滑轮 | `Well_Install_Pulley.wav` | 1.3 s | 8.3 第 3 条：钩子一声，轮子吱到 0.8 秒 | 1.5–14 m |
| 穿绳子 | `Well_Install_Rope.wav` | 1.75 s | 8.3 第 3 条：最稳、最低（2 kHz） | 1.5–14 m |
| 系木桶 | `Well_Install_Bucket.wav` | 1.0 s | 8.3 第 1 条：绳子拉紧吱两声，木桶一响 | 1.5–14 m |
| 打捞（循环） | `Well_Salvage_Loop.wav` | 10 s | 8.3 第 1 条：每 0.75 秒滑轮吱一声，下面绳子吃力 | 1.5–14 m，**只有打捞的人自己听得到** |
| 捞上来 | `Well_HaulUp.wav` | 2.55 s | 8.3 第 1 条：水流 1.4 秒、滴水，2.1 秒布包放到井沿上（另两条只有水声） | 1.5–16 m |
| 尸骨放进炉 | `Burn_PlaceRemains.wav` | 1.0 s | 8.4 第 1 条：布包落进油桶，桶的回声最多 | 1.5–14 m |
| 放柴 | `Burn_PlaceWood.wav` | 1.2 s | 8.4 第 1 条：最重的一阵，四根柴 0.75 秒 | 1.5–14 m |
| 浇汽油 | `Burn_PourGasoline.wav` | 2.6 s | 8.4 第 2 条：咕嘟最稳，2 秒 | 1.5–12 m |
| 划火柴 | `Burn_StrikeMatch.wav` | 0.95 s | 8.4 第 2 条：一开始就划，火苗那一下最响（0.52 秒） | 1.2–10 m |
| 起火 | `Burn_Ignite.wav` | 2.4 s | 8.4 第 3 条，三条里最低沉；三条都没有要的“轰”一下，脚本拿它开头 0.6 秒降一个八度、只留 250 Hz 以下垫在下面 | 2.5–30 m，划火柴后 0.6 秒 |
| 烧（循环） | `Burn_Loop.wav` | 10 s | 8.4 第 3 条：最低（3.9 kHz 中心，57% 在 250 Hz 以下）、最稳（起伏 4 dB），6.5 秒一声爆 | 2.5–30 m，起火后 1 秒接上，烧到这局结束 |

代码：手上的在 `NetworkPlayer.ItemSounds.cs`（喝药、贴符、举起来、快门、电池、胶卷、手电开关）和 `NetworkPlayer.WeaponSounds.cs`（砍到东西）；宅子里的经 `ItemFoley`，在 `LocalSession.Items.cs`（符纸、封印、廊灯、捕兽夹）和 `LocalSession.Remains.cs`（井、焚烧）。每个文件的时刻（瓶子到嘴、纸拍上去那一下）由脚本打印，要和 `ItemSounds.cs` 的 `ItemCueAt`、`WeaponSounds.cs` 的 `WeaponCueAt` 一致。

每条挑了哪个：`Assets/_Art/Import~/sfx_items/nodes.json`（节点编号和文件名对照、挑的第几条）；原因写在 `sfx_items.py` 每个函数的说明里。

重做：
1. `Assets/_Art/Tools~/sfx_items_decode.py`：在 Blender 里把 `Import~/sfx_items/takes/*.mp3` 解成 WAV。
2. `python -I Assets/_Art/Tools~/sfx_items.py <项目根> [--install]`：切好、对好时刻，写到 `Import~/sfx_items/out/`。加 `--install` 才抄进 `Resources/Foley/`（`Seal_Scream` 从 `sfx_b2/derived` 抄）。

连着听一遍：`Assets/_Art/Import~/sfx_items/Items_Preview.wav`。

没做的：
- 物品落地（第 7 节、8.1）、房门开关（第 6 节）：12-03 补上了，见第 12 节。
- `Burn_End`（烧完的收尾）：现在烧到这局结束，用不上。
- 别人打捞时旁人听不到打捞的循环，只听到捞上来那一声（打捞的进度只在打捞的人自己机器上）。
- 狐狗狸的纸拿在手上的动作还没有，声音只在用的那一刻响。
- 对讲机的声音归语音会话（8.5）。

---

## 12. 房门、挂锁和物品落地（54 个文件，2026-12-03 加，已接进游戏）

用户 2026-12-03 回“做”（问的是“要接着给物品落地和房门做声音吗？”）。当天做完接进游戏。文件都在 `Assets/_Game/Resources/Foley/`，WAV 48 kHz 16-bit 单声道。**用户还没试听。** 候选是按波形测量挑的（几下、什么时候响、中心频率、低频多少），不是听出来的。

候选从哪来（`eleven_text_to_sound_v3`）：
- 新流程“房门和挂锁”：<https://elevenlabs.io/app/flows/mOlldAkuXJDHw1PbKTJq>，24 条，每条 3 个候选：第 6 节的 13 条门（提示词照抄第 6 节）、`DoorRattle_Wood`、`Door_Unlock`、3 条挂锁、玻璃和猎枪的落地各 3 条（地面三种）。
- 第 7 节 2026-11-24 的流程（<https://elevenlabs.io/app/flows/k2QQs0K3fi3I8UJwpkC2>）和第 8.1 节的流程（<https://elevenlabs.io/app/flows/98SDHYN7eEiZLuhYsKHg>）里已经生成的落地声，每条取前 2 个候选。

### 12.1 房门（`DoorFoley.cs`，在门上播，3D，1.25–12 m，音量 0.75）

门开始动的那一刻播。开门的“停住”、关门的“撞合”落在门动画结束的那一刻（第 6 节的时间点，量过误差 ≤ 1 ms）：候选里滑动比动画长的，从中间切进去（淡入 30 ms）；比动画短的（便所的门）把撞合前那段拉长（相位声码器，音高不变）。

| 门 | 文件 | 停住 / 撞合在 | 挑的哪条、为什么 |
|---|---|---|---|
| 襖 | `DoorOpen_Fusuma` / `DoorClose_Fusuma` | 0.50 / 0.42 s | 开第 2 条：一声干净的停住，纸的空响最低；关第 1 条：滑动长度最接近动画 |
| 障子 | `DoorOpen_Shoji` / `DoorClose_Shoji` | 0.50 / 0.42 s | 开第 2 条：一声轻的嗒；关第 1 条：唯一一声干净的咔，最亮（4.4 kHz） |
| 板戸 | `DoorOpen_Itado` / `DoorClose_Itado` | 0.70 / 0.60 s | 开第 2 条：摩擦声最低（1.3 kHz）；关第 3 条：一声重的闷响 |
| 格子戸（玄関） | `DoorOpen_Koshi` / `DoorClose_Koshi` | 0.75 / 0.65 s | 开第 2 条：玻璃哗啦到一声清楚的停住；关第 3 条：一声实的咔 |
| 土蔵の扉 | `DoorOpen_Kura` / `DoorClose_Kura` | 1.40 / 1.20 s | 都是第 3 条：最低沉，关的那条余音最长 |
| 便所隔间 | `DoorOpen_Stall` / `DoorClose_Stall` | 0.60 / 0.50 s | 开第 1 条：合页的吱声本来就和动画一样长；关第 2 条：拍上、再一声插销，前面的吱声拉长 1.47 倍 |
| 锁着的门被拉 | `DoorRattle_Glass`（玻璃拉门）/ `DoorRattle_Wood`（納戸、便所、風呂的门） | — | 玻璃第 3 条：0.42 秒内三下；木门第 2 条：撞门闩三下，三条里最多 |
| 用钥匙开门锁 | `Door_Unlock` | — | 第 2 条：门闩“咔”一下就来，0.4 秒后再一声落定 |

- 程序怎么知道是哪种门（美术没给门记种类，按生成时的样子认）：名字 `Door_Benjo_Stall` 是便所隔间；`GlassDoor_*` 是玻璃拉门；动画 ≥ 1.2 秒是土蔵、≥ 0.73 秒是格子戸、≥ 0.65 秒是板戸；剩下的纸门里门扇有单独 `Paper` 网格的是障子，没有的是襖（`DoorFoley.KindOf`，读 `DoorVisual.OpenSeconds`）。
- 玻璃拉门（V1.4 主庭园那两扇，用庭园钥匙打开以后能开关）没有单独的开关声，用格子戸的，跳过开头 0.25 秒，让停住落在玻璃门 0.5 秒的动画结束。动画长度和文件对不上的门都这样自动对齐（文件早了就跳过，晚了就推迟）。
- 门锁开的声音：服务器发 `DoorUnlocked`（`LocalSession.Loot.cs`）时每个客户端在门上播。大门有自己的声音（`HouseGate`，开场用的 `GateCreak` / `GateRattle`），没动。
- 中途加入、新开一局时门直接到位，不出声。

### 12.2 挂锁（`ContainerFoley.cs`，在容器上播，同容器开关声的声源）

| 什么时候 | 文件 | 挑的哪条、为什么 |
|---|---|---|
| 没钥匙按 E，晃锁（只在还锁着时响） | `Padlock_Rattle` | 第 1 条：锁梁晃两下，最有分量 |
| 用钥匙开锁，锁梁弹开 | `Padlock_Unlock` | 第 3 条：钥匙一拧、锁梁一弹，隔 0.07 秒 |
| 挂锁掉到地上（第一次着地） | `Padlock_Drop` | 第 3 条：一声哐，后面一下小弹，和挂锁的动画一样 |

### 12.3 物品落地（`NetworkPlayer.DropSounds.cs`，在落地的位置播，3D，1.25–12 m，音量 0.75，音高随机 0.95–1.05）

按 G 放下东西时，服务器把东西放到地上，再让每个客户端在那个位置播一次（中途加入的人只看到东西躺着，不播）。41 种物品按材质合成 12 类，每类 3 种地面，共 36 个文件 `Drop_<类>_<Wood|Tatami|Stone>`（只做必要的：同一类东西落地听起来本来就差不多）。地面按 `HouseFoley.SurfaceAt` 换算（第 7 节的表）；比所有地板都高、但还在屋里的（柜子、桌子上）算木头。

| 类 | 哪些物品 | 用的哪套候选 | 响度 |
|---|---|---|---|
| `Paper` | 日记、井的线索、日历页、地图、狐狗狸的纸、符纸、护身符 | 第 7 节日记（木第 1、榻榻米第 1、石第 2 条）：各一声拍，前面没杂声 | −26 |
| `Key` | 四种钥匙、车钥匙、电池 | 第 7 节大门钥匙（木 2、榻榻米 1、石 2）：一声叮加一下小弹 | −26 |
| `Box` | 火柴、子弹盒、胶卷 | 8.1 火柴（木 2、榻榻米 2、石 2）：盒里火柴响 | −26 |
| `Plastic` | 对讲机、相机 | 8.1 对讲机（木 1、榻榻米 1、石 2）：塑料一声，硬地上弹一下 | −21（实际 −22.6 到 −23.3） |
| `Glass` | 提神药、血银镜、伏角计、寒暖計、相框 | 新流程（木 1、榻榻米 3、石 1）：一声磕、一下更小的弹，不碎 | −21（榻榻米 −24.2） |
| `Metal` | 手电、金属探测仪、镰刀 | 第 7 节手电（木 1、榻榻米 2、石 1）：一声和电池晃 | −21 |
| `Iron` | 柴刀、滑轮、捕兽夹、断线钳、锈锁链 | 第 7 节断线钳（木 2、榻榻米 1、石 1）：重的一声，钳口晃 | −18 |
| `Timber` | 木刀、木桶、柴、白木桩 | 第 7 节白木桩（木 2、榻榻米 2、石 2）：一声，石地上弹一下 | −21（实际 −22.5 到 −25.5） |
| `Gun` | 猎枪 | 新流程（木 2、榻榻米 3、石 1）：先枪托、后枪管 | −18 |
| `Can` | 汽油罐 | 第 7 节（木 1、榻榻米 1、石 1）：一声，汽油晃到 1.4 秒 | −18 |
| `Soft` | 绳子、包、Mary 玩偶 | 8.1 绳子（木 1、榻榻米 1、石 2）：一声软的闷响 | −21（石 −27.1） |
| `Bones` | 尸骨布包 | 第 7 节亡骸（木 1、榻榻米 2、石 1）：布包一声，骨头在里面磕 | −21（榻榻米 −28.6） |

- 第一帧就是落地（开头静音 6 ms），0.4–1.4 秒，最后 90 ms 淡出。
- 响度：K 加权后最响的 0.4 秒对到上表（第 7 节的值），峰值不过 −1 dBFS，硬的一下最多压 6 dB。括号里的几条是太短的一下，压 6 dB 也到不了，比同类别的地面轻一些。
- **【待定】（第 7 节）**：丢东西的声音给不给郁子能量，等设计者定；现在规则听不到。

### 12.4 重做、检查

1. Blender：`blender -b --factory-startup --python-exit-code 1 --python Assets/_Art/Tools~/sfx_items_decode.py -- <项目根> sfx_doors`（把 `Import~/sfx_doors/takes/*.mp3` 解成 WAV）。
2. `python -I Assets/_Art/Tools~/sfx_doors.py <项目根> [--install]`：切好、对好时刻和响度，写到 `Import~/sfx_doors/out/`，加 `--install` 才抄进 `Resources/Foley/`。每条挑的哪个候选、从哪里切：`Import~/sfx_doors/picks.json`；原因写在脚本的表里。
3. 连着听一遍：`Assets/_Art/Import~/sfx_doors/Doors_Preview.wav`（75 秒，顺序：门、挂锁、落地）。
4. 开发版 `-hakoItemShot`：丢一本日记、开关一扇门、晃和打开主庭园的玻璃门、晃和打开一个容器的挂锁，检查这些声音都播了（听起来对不对要用耳朵）。2026-12-03 跑过一次 63/63：玄関的石地上听到 `Drop_Paper_Stone`，襖 `DoorOpen_Fusuma` / `DoorClose_Fusuma`，`DoorRattle_Glass`、`Door_Unlock`，`Padlock_Rattle`、`Padlock_Unlock`、`Padlock_Drop`。
