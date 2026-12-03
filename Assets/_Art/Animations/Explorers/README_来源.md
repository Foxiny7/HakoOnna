# 探索者动作的来源

这个目录里的 `Explorer_*.anim` 都取自 Quaternius 的两个免费动作包，许可是 CC0 1.0（公有领域，可商用，不要求署名）。

| 包 | 版本 | 下载页 | 下载日期 |
|---|---|---|---|
| Universal Animation Library [Standard] | v3.0（2026-06-16） | https://quaternius.itch.io/universal-animation-library | 2026-11-28 |
| Universal Animation Library 2 [Standard] | v2.2（2026-09-28） | https://quaternius.itch.io/universal-animation-library-2 | 2026-11-28 |

- 压缩包解在 `Assets/_Art/Import~/r9_animations`（`ual1`、`ual2`），不进仓库。包里的 `License.txt` 写明 CC0。
- 包里的 FBX 没有放进工程：`Assets/_Art/Editor/ExplorerAnimSetup.cs` 把它临时按 Humanoid 导入，把用到的动作另存成这里的 `.anim`，再删掉。哪个文件取自哪个动作见那个脚本里的 `Takes`。
- `Explorer_Idle.anim`（站着不动）是 2026-12-01 自己做的，不是包里原样的动作：`Assets/_Art/Tools~/explorer_idle.py` 用 UAL1 的骨架和 T 姿势搭出放松的站姿（手指取包里 `Idle_Loop` 的拳头，再松开一半多），导出 `Assets/_Art/Source~/Explorers/Explorer_IdleRelaxed.fbx`（进仓库），再由上面那个脚本当作库 `Relaxed` 导入、另存。底子是 CC0 的包，许可不变。
- `Explorer.controller` 也是那个脚本生成的，不要手改（重新生成会覆盖）。
- 作者：Quaternius（动画由 Gonzalo Furnier 协助制作）。CC0 不要求署名，这里记下来是为了以后查来源。
