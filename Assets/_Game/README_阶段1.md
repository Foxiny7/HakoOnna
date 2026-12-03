# 阶段 1 本机联机验收

连接地址为 `127.0.0.1:7777`。本阶段使用探索者灰盒角色与老宅的 5 个出生点，最多接入 5 名测试玩家。联机测试会临时提高环境补光，方便检查移动。移动由服务器执行，玩家位置通过 Netcode 同步。

## 单人测试

一个人测试时不用开房间、选座位（2026-12-01 起）：

1. 在 Unity 点 Play，主菜单选 **单人测试**。
2. 直接以大辅进入老宅。屋里只有你一个人，没有郁子，可以随意走动、开门、搜容器。按 Esc 打开菜单，选“离开对局”回到主菜单。

- 这一项只在编辑器和开发版（打包时勾 Development Build，例如 **Hako → Playtest → 2 Build Windows player**）里出现。正式版没有这一项，开局要郁子加至少 3 名探索者。
- 房间只监听本机，别人连不进来。端口用“开始游戏”里最后填的端口，默认 7777；端口被占用时会提示无法创建房间。
- 想换别的探索者：主菜单 **开始游戏** → 创建房间 → 在大厅选座位 → 开始。编辑器和开发版里一个人坐下就能开始。

## 主机模式

1. Unity 菜单 **Hako → Playtest → 1 Create local multiplayer scene** 打开启动场景。
2. 用 **2 Build Windows player** 生成测试游戏。
3. 在 Unity 点 Play，在主菜单按 **F1** 打开调试面板，点 **Host on this PC**。
4. 用菜单 **3 Start extra local client** 启动第二个玩家。
5. 切换两个窗口，用 WASD 移动、Shift 奔跑、鼠标转向。按 Esc 打开菜单（鼠标同时放开），点“继续”或再按 Esc 回到游戏。

两边应显示 `Players visible: 2`，转向后能看到对方的胶囊角色。移动应相互同步，墙体应阻挡玩家。每个窗口显示自己的手臂。

## 独立服务器模式

1. 结束主机测试并关闭额外的客户端。
2. 用 **4 Start local dedicated server** 在本机启动后台服务器。
3. 在 Unity 点 Play，在主菜单按 **F1**，再点 **Join 127.0.0.1**。
4. 用 **3 Start extra local client** 加入第二名玩家，重复移动验收。
5. 结束时退出客户端，并用 **5 Stop local dedicated server** 停止这一编辑器会话启动的服务器。

两种模式共用一个 Windows 程序，输出在 `Builds/PhaseOne/HakoOnna.exe`。可通过参数 `-hakoMode host`、`-hakoMode client` 或 `-batchmode -nographics -hakoMode server` 启动。这些参数是测试用的快速启动，不经过主菜单和大厅。

正式的流程（主菜单 → 开始游戏 / 加入房间 → 大厅选位子 → 开局）和专用服务器（`-batchmode -nographics -hakoMode dedicated [-hakoPort 7777]`）见 `Docs/HakoOnna_UI_Proposal.md` 第 10 节。快速启动的客户端连不进正式的房间（版本检查会拒绝），两边要用同一种方式。

## 自动检查

从项目根目录运行以下命令，执行前结束正在运行的联机房间。脚本会启动测试进程、通过正常输入 RPC 驱动玩家，核对服务器移动、墙体碰撞和每个客户端的位置，并在结束后关闭测试进程。报告保存在 `Logs/network-*`。

```powershell
powershell -File Assets/_Game/Tests/RunLocalNetwork.ps1 -Mode host
powershell -File Assets/_Game/Tests/RunLocalNetwork.ps1 -Mode server
```

死后观战另有一个检查（`Docs/HakoOnna_Spectator_Design.md`）：两个探索者先后在玄関的下駄箱被带走，第一个死者要跟着看第二个人，听到第二个人听到的滚动声，看到第二个人被抓。

```powershell
powershell -File Assets/_Game/Tests/RunLocalNetwork.ps1 -Mode host -Spectate
powershell -File Assets/_Game/Tests/RunLocalNetwork.ps1 -Mode server -Spectate
```

探索者地图和蹲下另有一个检查（`Docs/HakoOnna_DevPlan_V1.4.md` 步骤 2、步骤 6）。客户端打开地图，开着地图照常走、蹲、跳、跑，再用 `Esc` 和 `Tab` 关掉；两边都要看到蹲下、站起和蹲着走的轻脚步声，主机上不能显示地图。只能用 host 模式跑：脚步声只发给客户端和主机，专用服务器听不到。

```powershell
powershell -File Assets/_Game/Tests/RunLocalNetwork.ps1 -Mode host -Map
```

`GameConfig.asset` 中的阶段 1 占位值为步行 3 米/秒、奔跑 5 米/秒、鼠标灵敏度 0.1。角色高 1.65 米、半径 0.22 米、视点高 1.58 米（2026-11-28 与探索者模型的第一人称镜头统一，原 1.45 米；蹲下 0.95 米），也可在该配置中调整。测试运行后检查 Console 错误数为 0。
