# 怪谈研究会的最终探险 — 语言设置（中文 / English）V0.9

2026-11-29，语言会话起草。起因是用户的原话：“游戏语言目前只支持英文和中文，新开一个会话给游戏加入语言设置”。
- V0.1：现状和第一轮要定的事。
- V0.2（同一天）：用户答“都按推荐，可以下载”，第 3 节四个问题都按【建议】定了，第 4 节的名字、第 5 节的做法、第 6 节的字体下载也一起定了。代码做完了，第 7 节写怎么加新的文字，第 8 节是改了哪些文件。
- V0.3（2026-11-30）：界面会话做好了设置页的语言项，删了临时切换。它加的菜单文字在表里，测试也查它的键（第 5、7 节）。补上她的真名（4.1）。删了 4.3 里两条用不到的：Fence 和「出口」。
- V0.4（2026-12-01）：用户定了，界面上直接叫她水野郁子 / Mizuno Ikuko（4.1）。「游戏文本AI味去除」会话按用户的用词规矩改了表：80 条中文改成书面用语，9 条英文跟着改。它把 `GameText.txt` 提交了（136365d）。
- V0.5（同一天）：用户定了简称，界面上她叫郁子 / Ikuko（4.1）。表里提到她的 7 条都改了。
- V0.6（同一天）：语言设置随菜单一起提交了（e7524e7）。第 8 节写了哪些进了、哪些还在工作区。大门开场加了 3 条和 `intro.` 前缀（第 5、7 节）。
- V0.7（2026-12-03）：用户看了山伏的手记和讨伐的任务，说“整个游戏都不需要这种AI文，我要官方一点，准确一点的描述”。「游戏文案和讨伐描述优化」会话照代码里的规则改了 63 条（中英文一起改）：山伏的手记（`corpse.notes`，封印秒数改成 `{0}`，由 `NetworkPlayer.Corpse.cs` 从 `sealSeconds` 填）、讨伐任务和五个结局句、各路线步骤、个人路线、封印倒计时、手上物品的用法、情报物品读数、井和焚烧炉的提示、地图两条、大厅的六段人物介绍（Miho 的“心灵照片”改成“灵异照片”）。第 7 节的用词规矩加了一条。
- V0.8（2026-12-03）：「郁子方游玩方式优化」会话改了郁子的转移界面（用户定：冷却 20 秒，楼梯和土仓只走固定的容器，底部栏只列她能转移到的房间，去掉 W/A/D）。表里改了 3 条（`hider.notAdjacent`、`hider.help`、`hider.mapHelp`），加了 12 条 `hider.`（准星下面的选中箱子、恢复中的秒数、“前往二楼　经由 厨房 藤箱”这类说明）和 8 条容器种类名 `box.<种类>`（第 5、7 节）。测试的键检查加上了 `box.` 前缀。用词照第 7 节：不写“还差 1 跳”这类口语。没提交。
- V0.9（2026-12-03 晚）：山伏的手记又改了。用户先问“改成第一人称怎么样而不是纯规则”，又要求“不要分点 要像是急匆匆写下来的作文”，最后自己写了底稿，润色后定稿（“按这版定”）。`corpse.notes` 换成定稿（`{0}` 照旧从 `sealSeconds` 填），新加了 `corpse.notesCry`（最后一句“危险！危险！危险！速速离去！”，压在血渍上）。V0.7 那版 8 条规则作废，详见返工文档 2.5。第 7 节加了一条例外：人物亲手写的东西用这个人的口吻。

标记约定同 V1.4：
- 【已定】：用户明确定下的。
- 【建议】：我的推荐，用户点头前都可以改。
- 【待定】：还没定。
- 【冲突】：和已定的规则对不上，等用户定。
- 【占位】：数值，做成配置项，先填这里的值。

## 1. 分工

- 语言会话（本文档）：
  - 对照表，所有玩家看得到的文字都从这里取。
  - 不带界面的接口：当前语言、切换、记住上次的选择、“语言变了”的事件。
  - 现在 OnGUI 界面上的文字全部接进对照表。
  - 中文字体。
- 界面会话「游戏大厅、设置和界面功能」（2026-11-29 来消息对过分工）：
  - 设置页里的语言选项，主菜单上要不要也放，都归它。
  - 它新做的界面文字也走这张表，框架用 UI Toolkit（界面方案第 7 节）。
  - 界面方案 `HakoOnna_UI_Proposal.md` 里指向本文档的链接，由它来加。
- 物品的名字归「游戏物品清单」会话。英文名定下来以后，我告诉它。

## 2. 现状（2026-11-29 核对代码）

界面全是 OnGUI（IMGUI）。项目里没有字体文件，没有 TextMeshPro 资源，也没装 Unity 的 Localization 包。

文字写死在代码里，中、英、日三种混着用：

| 哪里 | 文件 | 现在的文字 |
|---|---|---|
| 左上角调试面板（现在唯一的“菜单”） | `Multiplayer/LocalSession.cs` | 英文。<br>按钮：Host on this PC、Join 127.0.0.1、Play as Hako Onna、Choose Hako Onna for Host / Join、Test occupied container (solo)、Start local server、Capture mouse、Disconnect、Quit Game、Replay occupied opening。<br>状态行：Loading house...、Host connected、Disconnected 等。<br>服务器发来的拒绝理由：Hako Onna is already taken. 等。<br>操作说明：WASD move…、1–9 / Wheel: Equip…。<br>观战那一行是中文。 |
| 探索者 HUD | `NetworkPlayer.Search.cs`、`.Inspection.cs` | 英文。<br>Stamina / Exhausted；Hold E to search \| Hold R for deep search；Searching 40%；E \| Open door / Close door / Try door；E \| Take …；Inventory full；Empty container \| G: Store；F: Take / Click item；Close [E]；Unavailable. Release and try again.<br>背包格和容器里的物品直接显示代码里的枚举名，比如 `GateKey`、`Flashlight`。 |
| 保险箱 | `NetworkPlayer.Safe.cs` | 英文：E \| Enter safe code、Locked 12s、Empty safe、E \| Take gate key、Safe combination (4 digits)、Unlock、Close |
| 探索者地图 | `NetworkPlayer.Map.cs` | 房间名、地标名是日文（下一行）；操作说明是英文 |
| 房间名、地标名（她和探索者的地图、她的通道栏和容器标记） | 场景里的 `HouseGraph.rooms[].label`、`HouseMapProxy.landmarkLabels`，由美术生成器写进场景 | 日文，比如「次の間」「奥の間」「子供部屋」「玄関口」「勝手口」「表門」「金庫」「仏壇」 |
| 她的界面 | `NetworkHider.Views.cs`、`NetworkHider.cs`、`GhostSight.cs` | 英文：Occupied、Not adjacent、Transfer unavailable.、Recovering 3.2s、Resume，还有操作说明。房间名是日文。 |
| 观战 | `SpectatorView.cs` | 中文：你被带走了、观战 · 大輔、← →  换人、没有可以观战的队友了。<br>五个人名是日文写法：大輔、美穂、健太、由香、直樹。 |
| 窗口标题 | `ProjectSettings` 的 productName | `The Kaidan Club's Final Expedition`（2026-12-04 用户定：产品名和 exe 用英文，不再用 `HakoOnna`）。游戏里的标题仍是中文的标志，两种语言都一样。公司名 companyName 同一天改成 `Foxiny7's Studio`。设置的保存位置跟着这两个名字走 |
| exe 名 | 打包时给的路径 | 正式版的包是 `KaidanClub.exe`（数据文件夹 `KaidanClub_Data`）；开发用的包暂时还叫 `HakoOnna.exe` |

不算界面文字、照旧不动的：
- 墙上的血字。它是场景贴图上的日文，比如「開けるな」「みつけた」，只是气氛，不是线索。
- Editor 工具里的中文：Tooltip、菜单名。
- 日志。

还没进代码、以后要接进对照表的：
- 美术 README 接入步骤里写好的提示，比如“E 点灯”、上锁提示、拾取提示、自救 QTE。
- 日记、井的线索、山伏的笔记、结算。
- 界面会话要做的主菜单、大厅、设置、暂停。

字体：OnGUI 用的是 Unity 自带的英文字体。中文字是借 Windows 系统里的字体显示的，借到哪个看机器：
- 中文 Windows 上一般没问题。
- 英文或日文 Windows 上可能借到日文字体。“直”“角”“骨”这类字会变成日本的写法，个别简体字还可能显示不出来。
- 所以中文字体要跟着游戏一起发（第 6 节）。

## 3. 第一轮要定的（2026-11-29 问用户）

【已定】2026-11-29，用户原话“都按推荐，可以下载”：下面每一问都按【建议】那一条定。简单说：
- 语言选项放设置页（界面会话做）。设置页做好之前，左上角调试面板顶上有临时的「中文 / English」切换。第一次打开跟系统语言，切过一次就记住。
- 标题两种语言都显示中文《怪谈研究会的最终探险》，11-26 的规则不动。
- 她在界面上叫郁子 / Ikuko，全名水野郁子 / Mizuno Ikuko（2026-12-01 改，原来是 The Girl Who Hid）；五个人和物品、房间照第 4 节的表。
- 玩家看得到的全部做中英两套，中文先写；中文界面里的房间、地标用中文；墙上的血字不翻。

下面是当时的问法，留着备查。

1. **语言选项放在哪，第一次打开默认用哪种语言？**
   - 【建议】正式的选项放在设置页里（设置页由界面会话做，界面方案 5.4），主菜单上不单放。设置页做出来之前，先在左上角调试面板里放一个「中文 / English」切换，方便测试，设置页做好就删掉。
   - 【建议】第一次打开跟系统语言：Windows 是中文（简体、繁体都算）就用中文，其它语言一律用英文。玩家切换过一次，以后就一直用他选的。
   - 其它做法：第一次打开先弹一页让玩家选语言；主菜单角上也放一个切换。
2. **【冲突】英文界面里，标题怎么显示？**
   - 已定的规则（Originality Rework 第 1 节，2026-11-26）：标题《怪谈研究会的最终探险》只用中文，不另起别的语言的名字。
   - 现在要做英文界面，英文玩家读不懂中文标题。标题会出现在界面会话要做的主菜单上，现在游戏里还没有地方显示它。
   - 【建议】A：两种语言都只显示中文标题，当作标志用，规则不动。上架时商店页一定要有英文名，到那时再起、再查重。英文名要避开 The Final Expedition，itch.io 上已经有同名游戏。
   - B：现在就起一个英文标题，只在英文界面显示。这要改 11-26 的规则。选 B 的话，我先出几个候选，查完重再给你挑。
3. **英文名怎么起？**
   - 她 2026-11-28 改叫“藏起来的女孩”，还没有英文名。物品的英文名也还没起。
   - 【建议】她叫 **The Girl Who Hid**：意思是她自己躲了起来，和“藏起来的”一致。
   - 不推荐 The Hidden Girl：hidden 也能读成“被人藏起来”，这正是当初不用“被藏起来的女孩”的原因。
   - 也可以在英文界面里照样写中文名。
   - 五个人和物品、房间：照第 4 节的表。
4. **哪些文字要做中英两套？**
   - 【建议】玩家看得到的全部走对照表：
     - 菜单和调试面板、HUD、提示、物品名、人名、地图上的房间和地标名；
     - 以后加的日记、井的线索、山伏的笔记、结算也一样。
     - 中文原文先写，再翻成英文。
   - 【建议】中文界面里的房间名、地标名改成中文，比如「次の間」改成「次间」、「勝手口」改成「后门」。理由和物品名一样（返工 2.4）：中文玩家读不出假名，「台所」「廊下」这类日文词中文玩家也看不懂。
   - 【建议】墙上的血字是场景美术，不翻。
   - 其它做法：日记这类故事文字只出中文；中文界面里的房间名保留日文写法。

## 4. 名字对照表【已定】

2026-11-29 随第 3 节一起定的。中文界面一列里，凡是没写“改”的，都是已经定下的叫法，照抄。对照表里写的就是这些名字；还没进代码的物品，加进代码时照 4.2 写。

### 4.1 人

| 现在 | 中文界面 | English |
|---|---|---|
| 她（代码里是 Hako Onna；2026-12-01 前界面写“藏起来的女孩”） | 郁子（全名水野郁子） | Ikuko（全名 Mizuno Ikuko） |
| 中村大輔 | 中村大辅（改成简体） | Daisuke Nakamura |
| 吉田美穂 | 吉田美穗（改成简体） | Miho Yoshida |
| 小野健太 | 小野健太 | Kenta Ono |
| 藤井由香 | 藤井由香 | Yuka Fujii |
| 石川直樹 | 石川直树（改成简体） | Naoki Ishikawa |

- 观战只显示名，不带姓：大辅 / Daisuke。
- 美术设定和文档里照旧写日文写法。
- 她的真名【已定】2026-11-30，用户原话：“女鬼正式有名字了：水野 郁子（Mizuno Ikuko）”。
  - 中文写水野郁子。英文写 Mizuno Ikuko，姓在前，不改成 Ikuko Mizuno。
  - 【已定】2026-12-01，用户：“直接叫水野郁子 不用藏日记里”。界面上直接写真名：`ghost.name` 和其他提到她的句子，中文写水野郁子，英文写 Mizuno Ikuko。上面的 The Girl Who Hid 不再用。
  - 【已定】同一天，用户：“简称就叫郁子，就像其它恐怖游戏里面的 贞子啊 沙耶子之类的”。
    - 界面上一律用简称：中文写郁子，英文写 Ikuko。`ghost.name` 和提到她的另外 6 条都改了。
    - 要写全名的地方，照旧写水野郁子 / Mizuno Ikuko。
  - 写不写进 6 本密码日记【待定】。日记的文字归「游戏物品清单」。

### 4.2 物品

中文名照返工 2.4 和 7.6；英文名是我起的，用户 2026-11-29 定了，已经告诉物品清单会话。

| 中文界面 | English |
|---|---|
| 手电筒 | Flashlight |
| 日记 | Diary |
| 井的线索 | Well clue |
| 符纸 | Talisman |
| 木桶 | Bucket |
| 绳子 | Rope |
| 滑轮 | Pulley |
| 汽油 | Gasoline |
| 火柴 | Matches |
| 提神药 | Tonic |
| 御守 | Omamori |
| 伏角计 | Dip needle |
| 血银镜 | Blood mirror |
| 寒暖计 | Thermometer |
| 金属探测仪 | Metal detector |
| 柴刀 | Machete |
| 镰刀 | Sickle |
| 木刀 | Wooden sword |
| 猎枪 | Shotgun |
| 散弹 | Shells |
| 大门钥匙 | Gate key |
| 普通钥匙 | Box key |
| 房间钥匙 | Room key |
| 室外钥匙 | Garden key |
| 对讲机 | Walkie-talkie |
| 尸骨 | Remains |
| 柴 | Firewood |
| 包（信玄袋） | Drawstring bag。中文界面名【待定】，归物品清单会话 |

代码里还留着返工去掉的 4 样（`ItemKind` 枚举）：白木桩、生锈的锁链、Mary 玩偶、老虎钳。代码删掉它们之前，表里先留着，免得背包格里显示代码名：White stake、Rusty chain、Mary doll、Pliers。烟雾测试用老虎钳填满背包。

### 4.3 房间和地标

| 代码 id | 现在（日文） | 中文界面（改） | English |
|---|---|---|---|
| Genkan | 玄関 | 玄关 | Entrance |
| Daidokoro | 台所 | 厨房 | Kitchen |
| Tsugi | 次の間 | 次间 | Anteroom |
| Butsuma | 仏間 | 佛堂 | Altar room |
| Zashiki | 座敷 | 客厅 | Guest room |
| Ima | 居間 | 起居室 | Living room |
| Nando | 納戸 | 储藏室 | Storeroom |
| Oku | 奥の間 | 里间 | Inner room |
| Engawa | 縁側 | 檐廊 | Veranda |
| EngawaE | 東縁側 | 东檐廊 | East veranda |
| Rouka | 廊下 | 走廊 | Hallway |
| UraKaidan | 裏階段 | 后楼梯 | Back stairs |
| Benjo | 便所 | 厕所 | Toilet |
| Furo | 風呂 | 浴室 | Bath |
| Kaidan | 階段 | 主楼梯 | Main stairs |
| Kura | 土蔵 | 土仓 | Storehouse |
| Shinshitsu | 寝室 | 卧室 | Bedroom |
| Washitsu2F | 二階和室 | 二楼和室 | Upstairs tatami room |
| Rouka2F | 二階中廊下 | 二楼中走廊 | Upstairs hallway |
| StairW2F | 裏階段井 | 后楼梯口 | Back stairwell |
| Monooki | 物置 | 杂物间 | Junk room |
| Kodomo | 子供部屋 | 儿童房 | Children's room |
| StairE2F | 主階段井 | 主楼梯口 | Main stairwell |
| Rouka2FN | 二階北廊下 | 二楼北走廊 | Upstairs north hallway |
| （地标） | 玄関口 | 玄关门 | Front door |
| （地标） | 勝手口 | 后门 | Back door |
| （地标） | 表門 | 大门 | Gate |
| （地标） | 金庫 | 保险箱 | Safe |
| （地标） | 仏壇 | 佛龛 | Altar |

- 场景里的 `label` 不改，翻译按房间 id 和地标名去表里查。美术生成器不用动。
- 「大门」和「大门钥匙」是同一扇门，叫法对得上。
- 【已做】2026-11-30 从对照表里删了 Fence（院子）和「出口」（Exit）两条，两条都用不到。界面会话同意后删的。
  - Fence 是做表时补的，当时以为 HouseGraph 里有这个房间。其实生成器建 HouseGraph 时把围墙这一组去掉了（`HouseBlockoutGenerator.HouseGraph.cs` 第 71 行），地图和她的界面都查不到它。
  - 「出口」是给别的出口留的地标名。现在的房子里没有这种出口，场景里的地标只有玄関口、勝手口、表門、金庫、仏壇。
  - 以后房子里真有了新的房间或地标，照第 7 节第 3 条加。

## 5. 做法【已定，已做好】

2026-11-29 随第 3 节一起定的。

- 对照表：`Assets/_Game/Localization/Resources/GameText.txt`。
  - 一行一条，四格用 Tab 分开：键、中文、英文、备注（备注可以不写）。`#` 开头的行是注释，第一条不是注释的行是表头。
  - 扩展名用 `.txt`：Unity 文档列出的文本资源扩展名里没有 `.tsv`。
  - 加一条就是加一行，不用开 Unity，几个会话都能直接改。
  - 2026-12-01 共 225 条，各会话还会接着加：
    - 游戏里的 110 条：她和五个人 6、物品 9、房间 24、地标 5、左上角面板 33、HUD 14、保险箱 7、地图 1、她的界面 7、观战 4。
    - 界面会话的菜单 111 条：主菜单 `menu.` 23、大厅 `lobby.` 39、设置 `settings.` 24、Esc 菜单 `pause.` 7、制作名单 `credits.` 8、对话框 `dialog.` 10。
    - 加人机的会话加的 1 条：`menu.solo`（单人测试 / Solo Test）。
    - 大门开场会话加的 3 条：`intro.skip`、`intro.waiting`、`intro.place`。`intro.place` 是开场里的地名，还是【占位】。
- 代码里取字用 `GameText`（程序集和命名空间都是 `HakoOnna.Localization`，不依赖别的程序集，界面会话直接引用）：

  | 接口 | 做什么 |
  |---|---|
  | `GameText.Get("hud.stamina")` | 当前语言的文字 |
  | `GameText.Get("hud.take", 物品名)` | 按 `{0}`、`{1}` 填参数；数字按 invariant culture 写，2.5 不会变成 2,5 |
  | `GameText.TryGet(key, out text)`、`GameText.Has(key)` | 查有没有这一条 |
  | `GameText.Current` | 当前语言：`GameLanguage.Chinese` / `GameLanguage.English` |
  | `GameText.Set(language)` | 切换并记住（PlayerPrefs 的 `HakoOnna.Language`，存 `zh` / `en`） |
  | `GameText.Changed` | 语言变了以后触发。OnGUI 每帧重新取字，不用管它；UI Toolkit 的界面在这里把文字重设一遍 |
  | `GameText.NativeName(language)` | 语言自己的名字「中文」「English」，语言菜单照这个写；不进对照表 |
  | `GameText.UiFont` | OnGUI 用的字体（Noto Sans SC） |

  - 表里没有的键：显示键本身，日志里警告一次。英文那格空着：先显示中文。
- 第一次打开：Windows 是中文（简体、繁体都算）用中文，其它用英文。以后用玩家选过的。
- 启动参数 `-hakoLanguage zh|en`：这次启动用指定的语言，不改存下来的选择（测试、截图用）。
- 服务器拒绝加入的理由发的是键（`session.reject.*`），客户端按自己的语言显示。房主是中文、加入的人是英文也不会乱。
- 物品、房间、地标、人名在代码里由 `UiText`（`Assets/_Game/Multiplayer/UiText.cs`）按名字拼键：`item.<ItemKind>`、`room.<房间 id>`、`landmark.<地标名>`、`explorer.<ExplorerVisual.Names>`、`box.<容器种类>`。房间、地标、容器种类万一表里没有，先显示场景里原来的名字。
  - 容器种类是场景里容器名字的中间一段（`Oku_YofukuTansu_02` 的 `YofukuTansu`），和 `HakoOnnaGhost.Kinds` 一致。`UiText.Box` 拼成“房间 种类”（“里间 西式衣柜”），郁子的界面用它。
- 没装 Unity 的 Localization 包：它要连带装 Addressables 等包，每次打包还要多建一次资源包，只做两种语言用不上。以后要加第三种语言，表里加一列就行；真要换成官方的包，这张表也能导进去。

## 6. 字体【已定，已下载】

2026-11-29 用户批准下载（“都按推荐，可以下载”）；三种都只要 Regular（界面会话说的）。都是 SIL Open Font License 1.1：免费、可以商用、可以随游戏发。放在 `Assets/_Art/UI/Fonts/`（界面方案第 7 节定的文件夹），来源和许可记在同一个文件夹的 `README_来源.md`。下载后用 `git hash-object` 核对过，和 GitHub 上的文件一字不差。

| 文件 | 大小 | 来源 | 谁用 |
|---|---|---|---|
| NotoSansSC-Regular.otf | 8.3 MB | GitHub notofonts/noto-cjk，`Sans/SubsetOTF/SC/` | 现在所有 OnGUI 界面的中英文 |
| NotoSerifSC-Regular.otf | 11.6 MB | 同上，`Serif/SubsetOTF/SC/` | 界面会话：标题和正文的衬线字（还没接） |
| ShareTechMono-Regular.ttf | 43 KB | GitHub google/fonts，`ofl/sharetechmono/` | 界面会话：摄像机日期和数字（还没接） |
| LICENSE_NotoCJK.txt、OFL_ShareTechMono.txt | 各约 4 KB | 同上 | 许可全文。两种 Noto 的许可文件一字不差，放一份 |

OnGUI 怎么用上它：
- `Assets/_Game/Localization/Resources/GameTextFont.asset` 指向 Noto Sans SC。它在 Resources 里，所以打包时字体会跟着进去（动态字体，整个文件，大约多 8 MB）。
- 每个 OnGUI 开头调 `UiText.Begin()`，把默认皮肤的字体换成它。原来的样式都没写字号（0 = 用字体自己的字号），所以字号就是导入设置里的那个。
- 导入设置由 `Assets/_Game/Localization/Editor/GameTextSetup.cs` 设：12 号、动态、带字体数据、Hinted Smooth、FaceAscender。菜单 HakoOnna → Localization → Set Up Font；字体文件换了要再跑一次。
- 为什么是 12 号：原来的字体（Unity 自带的 LegacyRuntime，像 Arial）是 13 号、行高 14 像素。Noto 在 12 号时英文字母和原来差不多大（小写字母高 6.5 像素，原来 6.7），中文 12 像素，行高 17 像素。试过 14 号：行高 20 像素，HUD 里 24 像素高的框会把字母底下切掉。
- 行高多了 3 像素，所以改了三处固定的框（第 8 节）：她界面底部的面板加高 12 像素，她的容器标记从 21 高改成 24，左上角面板改成跟着内容变高。
- 准星“+”还用原来的字体画：Noto 的行更高，“+”会往下偏几个像素，偏离瞄准的屏幕正中。
- 表里的每一个字 Noto Sans SC 都有（EditMode 测试逐字查，另外用 Windows 的字体工具也核对过）。她的通道栏里的符号 ⌂ ↩ 它没有，和以前一样由 Windows 的系统字体补上。

## 7. 以后怎么加新的文字

1. 在 `Assets/_Game/Localization/Resources/GameText.txt` 里加一行：键、Tab、中文、Tab、英文，要写备注就再加一个 Tab。
   - 键写成“哪里.什么”。现在的前缀：
     - `session.` 左上角面板，`hud.` 探索者 HUD，`safe.` 保险箱，`map.` 地图，`hider.` 她的界面，`spectator.` 观战；
     - `menu.` 主菜单，`lobby.` 大厅，`settings.` 设置，`pause.` Esc 菜单，`credits.` 制作名单，`dialog.` 对话框（界面会话 2026-11-30 加的），`intro.` 大门开场（2026-12-01 加的）；
     - `item.`、`room.`、`landmark.`、`explorer.`、`ghost.`、`box.`（容器种类，2026-12-03 加的）是名字。
   - 新的界面开新的前缀，比如 `diary.`、`result.`。新前缀要加进 `GameTextTests.EveryKeyTheCodeNamesIsInTheTable` 的列表，测试才会查写错的键。
   - 那个测试把代码里整个写出来的 `"前缀.xxx"` 都当成键，所以 `"settings.json"` 这样的文件名也会被当成键去查。别的字符串不要用这些前缀开头。
   - 中文先写。英文暂时空着也能跑（游戏里先显示中文），但 EditMode 测试会报缺英文，交之前要补上。
   - 用词照用户 2026-12-01 定的规矩：写书面的游戏用语，不要太口语，比如写“体力耗尽”，不写“没力气了”。也不要用“·”。
   - 2026-12-03 用户又说：“我要官方一点，准确一点的描述”。说明文字照代码里的规则写准：写清楚条件、效果和代价，有配置的数字用 `{0}` 从配置填；写郁子，不写含糊的“她”；不写旁白式、渲染气氛的句子（“宅子里再也没有声音”），不写“一阵”“了结她”这类含糊的说法，不加“我的符用完了”这种收尾句。
   - 例外（用户 2026-12-03 晚定的）：人物亲手写下的东西，比如山伏的手记和日记，写成这个人的口吻，像急匆匆写下的一段话，不分点，可以用那个时代的说法（“贫僧”“施主”“拿人”）。内容仍然不能跟代码里的规则对不上。用户自己定下的句子照用户的写（比如“女鬼也被惊动了”）。界面上的说明和提示还是照上一条写。
   - 程序填进去的东西写 `{0}`、`{1}`，两种语言要一样，格式也要一样（比如都写 `{0:F1}`）。别的地方不要用花括号。
   - 要换行写 `\n`。两头不要留空格。
2. 代码里写 `GameText.Get("键")` 或 `GameText.Get("键", 值…)`。键要整个写在代码里、不要拼，测试才查得到写错的键。
3. 名字不用在代码里写键，加进表就行：
   - 物品：`ItemKind` 枚举加了一项，表里就要加 `item.<枚举名>`，中英文照 4.2 的表。
   - 房间：美术生成器加了房间，就加 `room.<房间 id>`。
   - 地标：加 `landmark.<HouseMapProxy.landmarkLabels 里的名字>`。
   - 容器种类：`HakoOnnaGhost.Kinds` 加了一种，就加 `box.<种类>`。
4. 跑 EditMode 测试，`GameTextTests` 查这些：
   - 表的格式（每行 3 或 4 格、键不重复）；中英文都写了，两头没空格，花括号只用来占位；
   - 中英文的占位一样，从 `{0}` 起不跳号；
   - 每个物品枚举、场景里的每个房间 id 和地标、五个人、每种容器，表里都有；
   - 代码里写出来的每个键，表里都有；
   - 表里每一个字，Noto Sans SC 里都有，不会借系统字体或显示成方块；
   - 第一次打开跟系统语言、切换会触发事件、选择会记住。
5. 新的界面：
   - OnGUI：开头调一次 `UiText.Begin()`。固定大小的框按 17 像素的行高留位置。
   - UI Toolkit（界面会话）：文字从 `GameText.Get` 取，订阅 `GameText.Changed`，触发时把文字重设一遍。字体用 `Assets/_Art/UI/Fonts/` 里的。

## 8. 改了哪些文件（2026-11-29 起）

2026-12-01 的提交：
- 对照表 `GameText.txt` 先由「游戏文本AI味去除」会话提交（136365d），郁子的改名在 8d5f3a8。
- 下面新加的文件，以及 `LocalSession.cs`、`NetworkPlayer.Search.cs`、`NetworkPlayer.Inspection.cs` 里的语言改动，随界面会话的菜单一起提交（e7524e7）。
- 测试的键检查加上了 `intro.` 前缀（7feae1f），紧跟在大门开场的提交 0e487f2 后面。

还在工作区、等对应那批一起提交的：
- `GameTextTests.cs` 里比对 `SpectatorView.DisplayNames` 的两条断言，跟观战那批一起；
- `NetworkHider.cs`（`hider.denied`）和 `NetworkHider.Views.cs`，跟鬼界面那批一起；
- `GhostSight.cs` 的 `hider.marker`，跟房间图那批一起；
- `LocalSession.cs` 里 `session.explorerHelp`（要地图键）、`session.hiderHelp`、`session.spectatorHelp` 三条；
- `NetworkPlayer.Safe.cs`、`NetworkPlayer.Map.cs`、`SpectatorView.cs` 里的语言改动，这几个文件本身还没提交。

新加的：
- `Assets/_Game/Localization/`：
  - `HakoOnna.Localization.asmdef`；
  - `GameText.cs`：接口、读表、第一次打开的语言、记住选择；
  - `GameTextFont.cs`；
  - `Resources/GameText.txt`：对照表；
  - `Resources/GameTextFont.asset`：Unity 生成，指向字体。
- `Assets/_Game/Localization/Editor/`：`HakoOnna.Localization.Editor.asmdef`、`GameTextSetup.cs`（字体导入设置）。
- `Assets/_Game/Multiplayer/UiText.cs`：字体、名字、地图上的标签、准星。
- `Assets/_Game/Tests/EditMode/GameTextTests.cs`：9 个测试。键检查后来加上了界面会话的 6 个前缀。跑测试的结果：
  - 2026-11-30 05:09Z，EditMode 103/103，那时界面会话的菜单文字还没加进来；
  - 2026-12-01 02:55Z，界面会话又跑了一遍：113/113，`GameTextTests` 9 个全过。这一遍菜单文字已经加进来，用不到的两条也删了。
  - 2026-12-01 08:17Z，加人机的会话又跑了一遍：113/113，`GameTextTests` 9 个全过。这一遍包括改成书面用语的文字、她改叫郁子 / Ikuko，还有新加的 `menu.solo`。
- `Assets/_Art/UI/Fonts/`：三种字体、两份许可、`README_来源.md`。

改了的（只换显示的文字和框的大小，玩法没动）：
- `HakoOnna.Multiplayer.asmdef`、`HakoOnna.Tests.EditMode.asmdef`：加引用 `HakoOnna.Localization`。
- `LocalSession.cs`：
  - 面板文字、状态行都从表里取；
  - 服务器拒绝加入的理由改成发键；
  - 面板顶上加过临时的「中文 / English」切换。2026-11-30 界面会话做好了设置页的语言项（`Menu/GameMenu.Settings.cs`，调 `GameText.Set`），把它删了；
  - 面板的框原来固定 250 像素高，现在跟着内容变高（加了一行，放不下了）。
- `NetworkPlayer.Search.cs`、`.Inspection.cs`、`.Safe.cs`、`.Map.cs`：HUD、背包格里的物品名、保险箱、探索者地图。
- `NetworkHider.cs`、`NetworkHider.Views.cs`、`GhostSight.cs`：她的界面、房间名、容器标记；底部面板加高 12 像素，容器标记从 21 高改成 24。
- `SpectatorView.cs`：观战的文字；`DisplayNames` 改成按当前语言从表里取。
- 地图上的房间名、地标名原来是固定 90 宽的框，英文名放不下，改成以那个点为中心、跟着字变宽的一行字。她的容器标记也一样，名字长了框就变宽。

## 9. 还没做的、要注意的

- 【待定】背包格只有 76 像素宽。以后加的长英文名，比如 Metal detector、Walkie-talkie，会折成两行。界面会话重做 HUD 时一起处理。
- 美术 README 里写好、还没进代码的提示，比如 E 点灯、上锁、拾取、自救 QTE，接进代码时照第 7 节加进表里。
