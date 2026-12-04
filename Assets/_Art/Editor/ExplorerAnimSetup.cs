using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 探索者的动作和 Animator 控制器。
    /// <list type="bullet">
    /// <item>来源：Quaternius 的 Universal Animation Library 1、2 免费版（CC0，2026-11-28 从 itch.io 下载，
    ///   压缩包解在 Assets/_Art/Import~/r9_animations，不进仓库）。站着不动的 Idle 是自己做的（2026-12-01）：
    ///   Tools~/explorer_idle.py 用 UAL1 的骨架搭、导出 Source~/Explorers/Explorer_IdleRelaxed.fbx，这里和包里的 FBX 一样导入。</item>
    /// <item>包里的 FBX 每个 24 MB、几十个动作，所以不放进工程：这里把它临时拷进 _Source、按 Humanoid 导入、
    ///   把用到的动作另存成独立的 .anim（Humanoid 肌肉曲线，和原文件无关），再把 _Source 删掉。</item>
    /// <item>控制器 Explorer.controller：站（静止 / 走 / 慢跑按速度混合）、蹲、腾空，外加几个一次性和循环的动作
    ///   （<see cref="ExplorerAction"/>）。参数由 ExplorerVisual.Animate 设，程序不直接碰 Animator。</item>
    /// <item>命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ExplorerAnimSetup.BuildAndCheck -quit
    ///   [-explorerAnimOut 目录]。Probe 是把两个包里所有动作都拍一遍，挑动作时用。</item>
    /// </list>
    /// </summary>
    internal static partial class ExplorerAnimSetup
    {
        public const string AnimDir = "Assets/_Art/Animations/Explorers";
        public const string SourceDir = AnimDir + "/_Source";
        public const string ControllerPath = AnimDir + "/Explorer.controller";
        const string ImportDir = "Assets/_Art/Import~/r9_animations";
        const string Stamp = "hako-explorer-anim-2";
        const string DefaultCheckDir = "Temp/explorer_anim_check";

        /// <summary>库名 → 压缩包解开后的 FBX。_RM 是带位移的版本，只用来读每个动作本来的速度。
        /// Relaxed 是自己做的站立待机（Tools~/explorer_idle.py 用 UAL1 的骨架从 T 姿势搭的，进仓库），写的是从工程根算的路径。</summary>
        static readonly (string lib, string file)[] Sources =
        {
            ("UAL1", "ual1/x/Universal Animation Library[Standard]/Unity/UAL1_Standard.fbx"),
            ("UAL1_RM", "ual1/x/Universal Animation Library[Standard]/Unity/UAL1_Standard_RM.fbx"),
            ("UAL2", "ual2/x/Universal Animation Library 2[Standard]/Unity/UAL2_Standard.fbx"),
            ("UAL2_RM", "ual2/x/Universal Animation Library 2[Standard]/Unity/UAL2_Standard_RM.fbx"),
            ("Relaxed", "Assets/_Art/Source~/Explorers/Explorer_IdleRelaxed.fbx"),
            // 镰刀横挥（2026-12-03，用户：横着用刀尖攻击、动作要符合人体）：Tools~/explorer_kama.py 用 UAL1 的骨架做的
            ("Kama", "Assets/_Art/Source~/Explorers/Explorer_Kama.fbx"),
        };

        /// <summary>工程里的名字（Explorer_&lt;名字&gt;.anim）← 哪个包的哪个动作。</summary>
        static readonly (string name, string lib, string take)[] Takes =
        {
            // 只留游戏里用得上的（用户 2026-11-28：只要必要的动作）。要加别的：在这里加一行，再在 ExplorerAction 里加一项
            // 站着不动：包里的 Idle_Loop 像格斗游戏的架势（用户 2026-11-30），换成自己做的放松站姿，
            // 用户 2026-12-01 看对比图选了 C2（重心在右腿、左膝放松，加呼吸，4 秒一循环）
            ("Idle", "Relaxed", "Idle_Relaxed_C2_Loop"), ("Walk", "UAL1", "Walk_Loop"), ("Jog", "UAL1", "Jog_Fwd_Loop"),
            ("CrouchIdle", "UAL1", "Crouch_Idle_Loop"), ("CrouchWalk", "UAL1", "Crouch_Fwd_Loop"), ("JumpAir", "UAL1", "Jump_Loop"),
            ("Interact", "UAL1", "Interact"), ("PickUp", "UAL1", "PickUp_Table"), ("KneelWork", "UAL1", "Fixing_Kneeling"),
            ("ChestOpen", "UAL2", "Chest_Open"), ("Radio", "UAL2", "Idle_TalkingPhone_Loop"),
        };

        static string SourcePath(string lib) => $"{SourceDir}/{lib}.fbx";
        public static string ClipPath(string name) => $"{AnimDir}/Explorer_{name}.anim";
        internal static string TakeOf(AnimationClip c) => c.name.Substring(c.name.LastIndexOf('|') + 1);

        // ------------------------------------------------------------------ 源文件

        /// <summary>把包里的 FBX 拷进工程并导入；用完调 <see cref="DropSources"/>（物品拿法的审核图也用）。</summary>
        internal static void BringSources()
        {
            ArtKit.EnsureFolder(SourceDir);
            foreach (var (lib, file) in Sources)
            {
                bool own = file.StartsWith("Assets/", StringComparison.Ordinal);
                string from = own ? file : Path.Combine(ImportDir, file);
                if (!File.Exists(from))
                    throw new InvalidOperationException("缺少 " + from + (own
                        ? "（Tools~/explorer_idle.py 生成，要先解开 UAL1 的压缩包）"
                        : "（Quaternius Universal Animation Library 免费版，解压到 Import~/r9_animations）"));
                if (!File.Exists(SourcePath(lib))) File.Copy(from, SourcePath(lib));
            }
            AssetDatabase.Refresh();
            foreach (var (lib, _) in Sources)
            {
                var imp = (ModelImporter)AssetImporter.GetAtPath(SourcePath(lib));
                if (imp.animationType != ModelImporterAnimationType.Human)
                    AssetDatabase.ImportAsset(SourcePath(lib), ImportAssetOptions.ForceUpdate);   // 后处理器第一次还没编译时
                imp = (ModelImporter)AssetImporter.GetAtPath(SourcePath(lib));
                if (imp.userData == Stamp) continue;
                // 作者的说明（Unity_Setup.png）：根运动取骨架里的 root 骨头；名字以 _Loop 结尾的动作循环
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath(lib));
                var root = ExplorerSetup.Find(go.transform, "root");
                imp.motionNodeName = root != null ? AnimationUtility.CalculateTransformPath(root, go.transform) : "";
                var clips = imp.defaultClipAnimations;
                foreach (var c in clips)
                {
                    c.loopTime = c.name.EndsWith("_Loop");
                    c.keepOriginalOrientation = c.keepOriginalPositionY = c.keepOriginalPositionXZ = true;
                    c.lockRootRotation = c.lockRootHeightY = true;
                    c.lockRootPositionXZ = !lib.EndsWith("_RM");
                }
                imp.clipAnimations = clips;
                imp.userData = Stamp;
                imp.SaveAndReimport();
                Debug.Log($"[Hako ExplorerAnim] {lib}: 根运动节点 \"{imp.motionNodeName}\"，{clips.Length} 个动作");
            }
        }

        internal static void DropSources()
        {
            AssetDatabase.DeleteAsset(SourceDir);
        }

        internal static List<AnimationClip> Clips(string lib) =>
            AssetDatabase.LoadAllAssetsAtPath(SourcePath(lib)).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).OrderBy(c => c.name, StringComparer.Ordinal).ToList();

        // ------------------------------------------------------------------ 动作和控制器

        [MenuItem("Hako/Art/探索者：动作和控制器", priority = 46)]
        public static void Build()
        {
            var speed = new Dictionary<string, float>();
            var log = new StringBuilder();
            BringSources();
            try
            {
                float sourceScale = 1f;
                var srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath("UAL1"));
                var srcAnimator = srcGo.GetComponent<Animator>();
                if (srcAnimator != null) sourceScale = srcAnimator.humanScale;
                foreach (var (name, lib, take) in Takes)
                {
                    var src = Clips(lib).FirstOrDefault(c => TakeOf(c) == take);
                    if (src == null) throw new InvalidOperationException($"{lib} 里没有动作 {take}");
                    var moving = Clips(lib + "_RM").FirstOrDefault(c => TakeOf(c) == take);
                    speed[name] = moving != null ? moving.averageSpeed.z : 0f;
                    var copy = new AnimationClip();
                    EditorUtility.CopySerialized(src, copy);
                    copy.name = "Explorer_" + name;
                    var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath(name));
                    if (existing == null) AssetDatabase.CreateAsset(copy, ClipPath(name));
                    else
                    {
                        EditorUtility.CopySerialized(copy, existing);   // 保住 GUID：控制器和别处的引用不断
                        EditorUtility.SetDirty(existing);
                        Object.DestroyImmediate(copy);
                    }
                    log.Append(string.Format(CultureInfo.InvariantCulture, "  {0,-11} ← {1} / {2,-24} {3:F2} s{4}{5}\n", name, lib, take, src.length,
                        src.isLooping ? "，循环" : "", speed[name] > .05f ? string.Format(CultureInfo.InvariantCulture, "，本来的速度 {0:F2} m/s", speed[name]) : ""));
                }
                CopyHandClips(log);   // Hands 层的片段（ExplorerAnimSetup.Hands.cs）
                log.Append(string.Format(CultureInfo.InvariantCulture, "  源骨架 humanScale {0:F4}\n", sourceScale));
            }
            finally
            {
                DropSources();
            }
            AssetDatabase.SaveAssets();
            Controller(speed);
            ExplorerSetup.Setup();   // 预制体挂上控制器
            log.Append(CalibrateCrouch());
            Debug.Log("[Hako ExplorerAnim] 动作和控制器：\n" + log);
        }

        static AnimationClip Clip(string name)
        {
            var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath(name));
            if (c == null) throw new InvalidOperationException("缺少 " + ClipPath(name));
            return c;
        }

        static void Controller(Dictionary<string, float> speed)
        {
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter(ExplorerVisual.ParamSpeed, AnimatorControllerParameterType.Float);
            ctrl.AddParameter(ExplorerVisual.ParamRate, AnimatorControllerParameterType.Float);
            ctrl.AddParameter(ExplorerVisual.ParamCrouch, AnimatorControllerParameterType.Bool);
            ctrl.AddParameter(ExplorerVisual.ParamGrounded, AnimatorControllerParameterType.Bool);
            ctrl.AddParameter(ExplorerVisual.ParamAirPose, AnimatorControllerParameterType.Float);
            ctrl.AddParameter(ExplorerVisual.ParamCrouchPose, AnimatorControllerParameterType.Float);
            var ps = ctrl.parameters;
            foreach (var p in ps)
            {
                if (p.name == ExplorerVisual.ParamRate) p.defaultFloat = 1f;
                if (p.name == ExplorerVisual.ParamGrounded) p.defaultBool = true;
                if (p.name == ExplorerVisual.ParamAirPose) p.defaultFloat = ExplorerVisual.AirPose;
                if (p.name == ExplorerVisual.ParamCrouchPose) p.defaultFloat = 1f;   // CalibrateCrouch 再定
            }
            ctrl.parameters = ps;

            var sm = ctrl.layers[0].stateMachine;
            // 站：按实际速度在 静止 / 走 / 慢跑 之间混合；阈值是每个动作本来的移动速度，脚不打滑。
            // 游戏最快 5 m/s，到不了包里冲刺的 8 m/s，所以没有放冲刺
            var stand = ctrl.CreateBlendTreeInController(ExplorerVisual.StateStand, out var standTree, 0);
            Tree(standTree, ExplorerVisual.ParamSpeed, ("Idle", 0f), ("Walk", speed["Walk"]), ("Jog", speed["Jog"]));
            // 蹲：包里的蹲姿很低（手快碰到地，两眼约 0.7 m），游戏蹲下时镜头在 0.95 m，所以和站姿混一部分把人抬高
            var crouch = ctrl.CreateBlendTreeInController("Crouch", out var crouchTree, 0);
            crouchTree.blendType = BlendTreeType.Simple1D;
            crouchTree.blendParameter = ExplorerVisual.ParamCrouchPose;
            crouchTree.useAutomaticThresholds = false;
            Tree(crouchTree.CreateBlendTreeChild(0f), ExplorerVisual.ParamSpeed, ("Idle", 0f), ("Walk", speed["CrouchWalk"]));
            Tree(crouchTree.CreateBlendTreeChild(1f), ExplorerVisual.ParamSpeed, ("CrouchIdle", 0f), ("CrouchWalk", speed["CrouchWalk"]));
            // 腾空：包里的跳跃姿势两臂平举，太夸张，和站姿混一半
            var air = ctrl.CreateBlendTreeInController("Air", out var airTree, 0);
            Tree(airTree, ExplorerVisual.ParamAirPose, ("Idle", 0f), ("JumpAir", 1f));
            foreach (var s in new[] { stand, crouch })
            {
                s.speedParameterActive = true;
                s.speedParameter = ExplorerVisual.ParamRate;
            }
            sm.defaultState = stand;
            Go(stand, crouch, .25f, (ExplorerVisual.ParamCrouch, AnimatorConditionMode.If));
            Go(crouch, stand, .25f, (ExplorerVisual.ParamCrouch, AnimatorConditionMode.IfNot));
            Go(stand, air, .10f, (ExplorerVisual.ParamGrounded, AnimatorConditionMode.IfNot));
            Go(crouch, air, .10f, (ExplorerVisual.ParamGrounded, AnimatorConditionMode.IfNot));
            Go(air, stand, .15f, (ExplorerVisual.ParamGrounded, AnimatorConditionMode.If));

            foreach (ExplorerAction a in Enum.GetValues(typeof(ExplorerAction)))
            {
                var clip = Clip(a.ToString());
                var st = sm.AddState(ExplorerVisual.ActionState(a));
                st.motion = clip;
                if (clip.isLooping) continue;   // 循环的：等程序叫停
                var t = st.AddTransition(stand);
                t.hasExitTime = true;
                t.hasFixedDuration = true;
                t.duration = .2f;
                t.exitTime = Mathf.Max(.1f, 1f - .2f / clip.length);
            }
            HandsLayer(ctrl);   // 第 1 层：物品拿在手上时的上半身（ExplorerAnimSetup.Hands.cs）
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
        }

        /// <summary>蹲着不动时大輔两眼的目标高度（米）：GameConfig.crouchEyeHeight。</summary>
        const float CrouchEyes = .95f;

        /// <summary>定 CrouchPose 的默认值（蹲姿里“包里的深蹲”占多少），让大輔蹲着不动时两眼在 <see cref="CrouchEyes"/>。</summary>
        static string CalibrateCrouch()
        {
            float lo = 0f, hi = 1f;
            float deep = EyesWhenCrouched(1f);
            for (int i = 0; i < 8; i++)
            {
                float mid = (lo + hi) * .5f;
                if (EyesWhenCrouched(mid) > CrouchEyes) lo = mid;
                else hi = mid;
            }
            float pose = deep >= CrouchEyes ? 1f : (lo + hi) * .5f;
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var ps = ctrl.parameters;
            foreach (var p in ps)
                if (p.name == ExplorerVisual.ParamCrouchPose) p.defaultFloat = pose;
            ctrl.parameters = ps;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return string.Format(CultureInfo.InvariantCulture, "  蹲姿：包里的深蹲两眼 {0:F3} m；CrouchPose = {1:F3} 时两眼 {2:F3} m" + '\n',
                deep, pose, EyesWhenCrouched(pose));
        }

        static float EyesWhenCrouched(float pose)
        {
            // Build 里控制器刚重建、重新导入过，这时 Resources.Load 给的预制体上 Animator 的控制器是空的（指着旧的那个），
            // 根本不播：Animate 直接返回，设参数报 “Animator is not playing an AnimatorController”。8bfa012 到 2026-12-01
            // 量到的一直是不动的姿势（1.609 m），CrouchPose 落到 1，蹲着两眼 0.82 m。所以预制体从 AssetDatabase 拿，
            // Avatar 和控制器当场再设一遍，再像游戏里一样每一步都设参数（ExplorerVisual.Animate），最后确认真的在蹲
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ExplorerSetup.PrefabPath("Daisuke"));
            var v = Object.Instantiate(prefab).GetComponent<ExplorerVisual>();
            try
            {
                var a = v.Animator;
                a.avatar = AssetDatabase.LoadAllAssetsAtPath(ExplorerSetup.ModelPath("Daisuke")).OfType<Avatar>().First();
                a.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
                a.Rebind();
                a.Update(0f);
                for (int i = 0; i < 20; i++)
                {
                    v.Animate(Vector3.zero, true, true, 0f, .05f);
                    a.SetFloat(ExplorerVisual.ParamCrouchPose, pose);
                    a.Update(.05f);
                }
                if (!a.GetCurrentAnimatorStateInfo(0).IsName("Crouch") || a.IsInTransition(0))
                    throw new InvalidOperationException("蹲姿校准：Animator 没进 Crouch 状态，量不到蹲着的眼高");
                return v.Eyes.position.y;
            }
            finally
            {
                Object.DestroyImmediate(v.gameObject);
            }
        }

        /// <summary>控制器（没建过就是 null）和蹲着走那个动作本来的速度：ExplorerSetup 建预制体时写进 ExplorerVisual。</summary>
        internal static AnimatorController LoadController(out float crouchWalkSpeed)
        {
            crouchWalkSpeed = .73f;
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) return null;
            foreach (var s in ctrl.layers[0].stateMachine.states)
                if (s.state.name == "Crouch" && s.state.motion is BlendTree tree && tree.children.Length > 1 &&
                    tree.children[1].motion is BlendTree low && low.children.Length > 1)
                    crouchWalkSpeed = low.children[1].threshold;
            return ctrl;
        }

        static void Tree(BlendTree tree, string parameter, params (string clip, float at)[] children)
        {
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = parameter;
            tree.useAutomaticThresholds = false;
            foreach (var (clip, at) in children) tree.AddChild(Clip(clip), at);
        }

        static void Go(AnimatorState from, AnimatorState to, float seconds, (string parameter, AnimatorConditionMode mode) when)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = seconds;
            t.AddCondition(when.mode, 0f, when.parameter);
        }

        // ------------------------------------------------------------------ 检查

        /// <summary>命令行入口：导动作、建控制器，再出检查用的帧。</summary>
        /// <summary>命令行入口：只出检查帧（动作和控制器已经建好时）。</summary>
        public static void CheckOnly()
        {
            ExplorerSetup.Setup();
            Check(ExplorerSetup.ArgValue("-explorerAnimOut") ?? DefaultCheckDir);
        }

        public static void BuildAndCheck()
        {
            Build();
            Check(ExplorerSetup.ArgValue("-explorerAnimOut") ?? DefaultCheckDir);
        }

        /// <summary>检查用的一段“表演”：时间 → 相对自己朝向的速度、蹲、落地、抬头角度、说明。</summary>
        static readonly (float until, Vector3 velocity, bool crouch, bool ground, float pitch, string caption)[] Script =
        {
            (1.5f, Vector3.zero, false, true, 0f, "站着不动"),
            (4.0f, new Vector3(0, 0, 3f), false, true, 0f, "走（游戏里 3 m/s）"),
            (6.0f, new Vector3(0, 0, 5f), false, true, 0f, "跑（游戏里 5 m/s）"),
            (7.0f, Vector3.zero, false, true, 0f, "停下"),
            (8.5f, Vector3.zero, true, true, 0f, "蹲下"),
            (11.0f, new Vector3(0, 0, 1.5f), true, true, 0f, "蹲着走（游戏里 1.5 m/s）"),
            (12.0f, Vector3.zero, false, true, 0f, "站起来"),
            (12.5f, Vector3.zero, false, false, 0f, "跳（腾空 0.5 s）"),
            (13.5f, Vector3.zero, false, true, 0f, "落地"),
            (15.5f, new Vector3(3f, 0, 0), false, true, 0f, "向右横移（身体转向移动方向，头看前方）"),
            (17.5f, new Vector3(0, 0, -3f), false, true, 0f, "后退（倒放向前走的动作）"),
            (18.5f, Vector3.zero, false, true, 35f, "抬头看"),
            (19.5f, Vector3.zero, false, true, -40f, "低头看"),
            (20.0f, Vector3.zero, false, true, 0f, "站着不动"),
        };

        const float Fps = 12f;
        const int SubSteps = 3;
        const float CrouchScale = 1.1f / 1.65f;   // 游戏蹲下时把玩家根节点的 Y 缩放成这样（GameConfig.crouchHeight / PlayerHeight）

        public static void Check(string outDir)
        {
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            var (cam, key) = ExplorerSetup.Stage();
            var names = ExplorerVisual.Names;
            var report = new StringBuilder();

            // 1. 五个人一起演一遍：每一帧都从头模拟到那一刻（批处理里蒙皮网格只画第一次的姿势，所以每帧新生成）
            int frames = Mathf.RoundToInt(Script[Script.Length - 1].until * Fps);
            var captions = new StringBuilder();
            cam.fieldOfView = 22f;
            var camPos = new Vector3(2.6f, 1.3f, -7.0f);
            float dt = 1f / (Fps * SubSteps);
            for (int k = 0; k < frames; k++)
            {
                var all = Cast(names, k * SubSteps + 1, dt, k == frames / 3 ? report : null);
                ExplorerSetup.Shoot(cam, key, camPos, Quaternion.LookRotation(new Vector3(0, .88f, 0) - camPos),
                    Path.Combine(outDir, $"play_{k:D3}.png"), 1100, 500);
                captions.Append(k).Append('\t').Append(At(k / Fps).caption).Append('\n');
                foreach (var g in all) Object.DestroyImmediate(g);
            }
            File.WriteAllText(Path.Combine(outDir, "play.tsv"), captions.ToString());

            // 2. 每个动作在大輔身上拍 5 帧
            cam.fieldOfView = 26f;
            foreach (ExplorerAction a in Enum.GetValues(typeof(ExplorerAction)))
            {
                var clip = Clip(a.ToString());
                for (int i = 0; i < 5; i++)
                {
                    var v = ExplorerVisual.Spawn("Daisuke", null);
                    v.transform.rotation = Quaternion.Euler(0, 180, 0);
                    float t = clip.length * (clip.isLooping ? i / 5f : i / 4f);
                    v.PlayAction(a, 0f);
                    v.Animator.Update(0f);
                    v.Animator.Update(Mathf.Min(t, clip.length - .01f));
                    var p = new Vector3(1.5f, 1.25f, -3.9f);
                    ExplorerSetup.Shoot(cam, key, p, Quaternion.LookRotation(new Vector3(0, .8f, 0) - p),
                        Path.Combine(outDir, $"act_{a}_{i}.png"), 260, 360);
                    Object.DestroyImmediate(v.gameObject);
                }
            }
            File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
            Debug.Log($"[Hako ExplorerAnim] 检查帧 → {outDir}\n{report}");
        }

        static (Vector3 velocity, bool crouch, bool ground, float pitch, string caption) At(float t)
        {
            foreach (var s in Script)
                if (t < s.until) return (s.velocity, s.crouch, s.ground, s.pitch, s.caption);
            var e = Script[Script.Length - 1];
            return (e.velocity, e.crouch, e.ground, e.pitch, e.caption);
        }

        /// <summary>五个人站一排、面对镜头，从 0 模拟 steps 步；每个人挂在一个会像游戏那样缩放的父节点下。</summary>
        static List<GameObject> Cast(string[] names, int steps, float dt, StringBuilder report)
        {
            var all = new List<GameObject>();
            float mid = (names.Length - 1) * .95f * .5f;
            for (int i = 0; i < names.Length; i++)
            {
                var player = new GameObject("Player_" + names[i]).transform;
                player.SetPositionAndRotation(new Vector3(i * .95f - mid, 0, 0), Quaternion.Euler(0, 180, 0));
                var v = ExplorerVisual.Spawn(names[i], player);
                for (int j = 0; j < steps; j++)
                {
                    var s = At(j * dt);
                    player.localScale = new Vector3(1, s.crouch ? CrouchScale : 1f, 1);
                    v.Animate(player.rotation * s.velocity, s.crouch, s.ground, s.pitch, dt);
                    v.Animator.Update(dt);   // 编辑器里也能推进：预制体的 Animator 是 AlwaysAnimate（默认的剔除模式下没画过的人不摆姿势）
                }
                v.ApplyPose();
                if (report != null && i == 0)
                    foreach (float t in new[] { 1f, 8.4f, 10.5f })
                    {
                        var probe = ExplorerVisual.Spawn(names[i], null);
                        for (int j = 0; j < Mathf.RoundToInt(t / dt); j++)
                        {
                            var s = At(j * dt);
                            probe.Animate(s.velocity, s.crouch, s.ground, s.pitch, dt);
                            probe.Animator.Update(dt);
                        }
                        report.Append(string.Format(CultureInfo.InvariantCulture, "{0}: t={1:F1} s（{2}）两眼高 {3:F3} m" + '\n',
                            names[i], t, At(t).caption, probe.Eyes.position.y));
                        Object.DestroyImmediate(probe.gameObject);
                    }
                if (report != null)
                    report.Append(string.Format(CultureInfo.InvariantCulture, "{0}: t={1:F2} s 两眼高 {2:F3} m，缩放 {3}\n",
                        names[i], steps * dt, v.Eyes.position.y, v.transform.lossyScale.ToString("F3")));
                all.Add(player.gameObject);
            }
            return all;
        }

        // ------------------------------------------------------------------ 摸底

        /// <summary>
        /// 列出两个包里所有动作（名字、时长、本来的移动速度），并把每个动作套到大輔身上各拍 5 帧。
        /// Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ExplorerAnimSetup.Probe -explorerAnimOut 目录 -quit
        /// </summary>
        public static void Probe()
        {
            string outDir = ExplorerSetup.ArgValue("-explorerAnimOut") ?? "Temp/explorer_anim_probe";
            Directory.CreateDirectory(outDir);
            BringSources();
            try
            {
                var (cam, key) = ExplorerSetup.Stage();
                cam.fieldOfView = 26f;
                var tsv = new StringBuilder("lib\tclip\tlength\tloop\tspeed_z\n");
                foreach (var lib in new[] { "UAL1", "UAL2" })
                {
                    var moving = Clips(lib + "_RM").ToDictionary(TakeOf, c => c);
                    foreach (var clip in Clips(lib))
                    {
                        moving.TryGetValue(TakeOf(clip), out var rm);
                        tsv.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:F3}\t{3}\t{4:F3}\n",
                            lib, TakeOf(clip), clip.length, clip.isLooping, rm != null ? rm.averageSpeed.z : 0f));
                        for (int i = 0; i < 5; i++)
                        {
                            var v = ExplorerVisual.Spawn("Daisuke", null);
                            v.transform.rotation = Quaternion.Euler(0, 180, 0);
                            if (!AnimationMode.InAnimationMode()) AnimationMode.StartAnimationMode();
                            AnimationMode.BeginSampling();
                            AnimationMode.SampleAnimationClip(v.gameObject, clip, clip.length * i / 5f);
                            AnimationMode.EndSampling();
                            var p = new Vector3(1.5f, 1.25f, -3.9f);
                            ExplorerSetup.Shoot(cam, key, p, Quaternion.LookRotation(new Vector3(0, .8f, 0) - p),
                                Path.Combine(outDir, $"{lib}__{TakeOf(clip)}__{i}.png"), 260, 360);
                            Object.DestroyImmediate(v.gameObject);
                        }
                    }
                }
                File.WriteAllText(Path.Combine(outDir, "clips.tsv"), tsv.ToString());
                Debug.Log("[Hako ExplorerAnim] 摸底 → " + outDir + "\n" + tsv);
            }
            finally
            {
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                DropSources();
            }
        }
    }

    /// <summary>动作库源文件的导入设置：Humanoid，自己生成 Avatar，带动作，不要材质。</summary>
    internal sealed class ExplorerAnimImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ExplorerAnimSetup.SourceDir + "/") || !assetPath.EndsWith(".fbx")) return;
            var imp = (ModelImporter)assetImporter;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            imp.bakeAxisConversion = true;   // 作者的说明第 1 条；不开的话整个人背过身
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.importAnimation = true;
            imp.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
            imp.animationRotationError = .25f;
            imp.animationPositionError = .25f;
            imp.animationScaleError = .5f;
        }
    }
}
