using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 探索者控制器的 Hands 层：物品拿在手上时的动作（美术设定 5.2，片段是用户 2026-11-29 看审核图挑的）。
    /// <list type="bullet">
    /// <item>片段和走、跑、蹲一样从 Quaternius UAL 1、2（CC0）里另存成 Explorer_&lt;HandsClip&gt;.anim：Build 里动作包还在时调 CopyHandClips。</item>
    /// <item>第 1 层 "Hands"：只管上半身（Explorer_UpperBody.mask：身体、头、两条胳膊、手指；腿和根不管），覆盖第 0 层，默认权重 0。
    ///   一个空状态 Hands_Empty，每个片段一个状态 Hands_&lt;HandsClip&gt;。</item>
    /// <item>第 2 层 "HandsLegs"：状态、过渡和 Hands 一模一样，只管根（身体的位置和朝向）和两条腿（Explorer_Legs.mask）。
    ///   站着不动时 ExplorerHands 把它调上来，整个人和审核图一样；走着、蹲着时是 0，腿照常走。</item>
    /// <item>两层的权重和播哪个状态都由运行时的 ExplorerHands 设（两层一起切）。</item>
    /// <item>动作包里举火把、吃喝、施法是左手做的，物品拿在右手（5.2 第 1 条）：这几个状态勾 Mirror。</item>
    /// <item>拿法 7 倒汽油（2026-11-30）是 Farm_Watering，整段 3.8 秒：提起来、往前左右浇、放下来。</item>
    /// <item>柴刀劈 → 收、镰刀勾 → 收在控制器里自动接上（ExplorerHands.ChainFade）。</item>
    /// <item>每个片段整段全身播时胯的朝向记进 Resources/Items/ExplorerHandsTracks.asset（WriteHandsTracks）：走着用时 ExplorerHands 按它拧上半身。</item>
    /// </list>
    /// </summary>
    internal static partial class ExplorerAnimSetup
    {
        const string MaskPath = AnimDir + "/Explorer_UpperBody.mask";
        const string LegsMaskPath = AnimDir + "/Explorer_Legs.mask";

        /// <summary>Hands 层的片段 ← 哪个包的哪个动作，要不要镜像成右手。要加：这里加一行，再在 HandsClip 里加一项。</summary>
        static readonly (HandsClip clip, string lib, string take, bool mirror)[] HandTakes =
        {
            (HandsClip.HoldUp, "UAL1", "Idle_Torch_Loop", true),
            (HandsClip.Drink, "UAL2", "Consume", true),
            (HandsClip.Push, "UAL1", "Spell_Simple_Shoot", true),
            (HandsClip.NataChop, "UAL2", "Sword_Regular_A", false),
            (HandsClip.NataRecover, "UAL2", "Sword_Regular_A_Rec", false),
            // 镰刀：自己做的横挥（Tools~/explorer_kama.py，2026-12-03）。包里的 Melee_Hook 是空手的勾拳，刀身侧面扫过去、胳膊几乎伸直
            (HandsClip.KamaHook, "Kama", "Kama_Strike", false),
            (HandsClip.KamaRecover, "Kama", "Kama_Strike_Rec", false),
            (HandsClip.BokkenSwing, "UAL1", "Sword_Attack", false),
            (HandsClip.GunReady, "UAL1", "Pistol_Idle_Loop", false),
            (HandsClip.GunAim, "UAL1", "Pistol_Aim_Neutral", false),
            (HandsClip.GunShoot, "UAL1", "Pistol_Shoot", false),
            (HandsClip.GunReload, "UAL1", "Pistol_Reload", false),
            // 拿法 7 倒汽油（2026-11-30 用户看审核图选的）：浇水的动作本来就是右手。拉桶不用片段（站着的 Idle_Loop 在第 0 层）
            (HandsClip.Pour, "UAL2", "Farm_Watering", false),
        };

        /// <summary>Build 里、动作包还在的时候调：把 Hands 层的片段另存出来（已经有的就覆盖内容，保住 GUID）。</summary>
        static void CopyHandClips(StringBuilder log)
        {
            foreach (var (clip, lib, take, mirror) in HandTakes)
            {
                var src = Clips(lib).FirstOrDefault(c => TakeOf(c) == take);
                if (src == null) throw new InvalidOperationException($"{lib} 里没有动作 {take}");
                string name = clip.ToString();
                var copy = new AnimationClip();
                EditorUtility.CopySerialized(src, copy);
                copy.name = ExplorerHands.ClipName(clip);
                var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath(name));
                if (existing == null) AssetDatabase.CreateAsset(copy, ClipPath(name));
                else
                {
                    EditorUtility.CopySerialized(copy, existing);
                    EditorUtility.SetDirty(existing);
                    Object.DestroyImmediate(copy);
                }
                log.Append(string.Format(CultureInfo.InvariantCulture, "  Hands {0,-12} ← {1} / {2,-22} {3:F2} s{4}{5}\n",
                    name, lib, take, src.length, src.isLooping ? "，循环" : "", mirror ? "，镜像成右手" : ""));
            }
            WriteHandsTracks(log);
        }

        const string TracksPath = "Assets/_Art/Resources/Items/ExplorerHandsTracks.asset";
        const string TracksController = AnimDir + "/_HandsTracks.controller";   // 临时，采完删
        const float TrackRate = 30f;   // 每秒采几次

        /// <summary>
        /// 每个片段整段全身播（状态勾 Mirror，和游戏里 HandsLegs 层全上来时一样）时胯的朝向，在一个探索者身上采，
        /// 存进 ExplorerHandsTracks（Resources）。朝向用关节位置算（ExplorerHandsTracks.Frame），五个人通用。
        /// 走着用时 ExplorerHands 拿它把上半身拧到片段里的样子。没有探索者预制体时不更新（留着旧的）。
        /// </summary>
        static void WriteHandsTracks(StringBuilder log)
        {
            string who = ExplorerVisual.Names[0];
            if (Resources.Load<GameObject>(ExplorerVisual.ResourcePath(who)) == null)
            {
                log.Append($"  没有探索者预制体 {who}：ExplorerHandsTracks 没更新\n");
                Debug.LogWarning("[Hako ExplorerAnim] 没有探索者预制体，ExplorerHandsTracks 没更新");
                return;
            }
            var tracks = new List<ExplorerHandsTracks.Track>();
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(TracksController);
            ExplorerVisual v = null;
            try
            {
                var sm = ctrl.layers[0].stateMachine;
                foreach (var (clip, _, _, mirror) in HandTakes)
                {
                    var st = sm.AddState("T_" + clip);
                    st.motion = Clip(clip.ToString());
                    st.mirror = mirror;
                }
                AssetDatabase.SaveAssets();
                v = ExplorerVisual.Spawn(who, null);
                v.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var a = v.GetComponentInChildren<Animator>();
                var root = a.transform;   // 和运行时一样：模型根节点 = Animator 那个物体
                a.runtimeAnimatorController = ctrl;
                a.applyRootMotion = false;
                a.Rebind();
                a.Update(0f);
                log.Append($"  Hands 片段里胯的朝向（整段全身播，{who} 身上采；左右转，度；镜像后）：");
                foreach (var (clip, _, _, _) in HandTakes)
                {
                    var c = Clip(clip.ToString());
                    int n = Mathf.Max(2, Mathf.CeilToInt(c.length * TrackRate) + 1);
                    var hips = new Quaternion[n];
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int k = 0; k < n; k++)
                    {
                        a.Play("T_" + clip, 0, (float)k / (n - 1));
                        a.Update(0f);
                        if (!ExplorerHandsTracks.Frame(a, out var frame)) throw new InvalidOperationException(who + " 缺胯、脊柱或大腿的骨头");
                        var q = Quaternion.Inverse(root.rotation) * frame;
                        if (k > 0 && Quaternion.Dot(q, hips[k - 1]) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        hips[k] = q;
                        var f = q * Vector3.forward;
                        float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                        lo = Mathf.Min(lo, yaw);
                        hi = Mathf.Max(hi, yaw);
                    }
                    tracks.Add(new ExplorerHandsTracks.Track { clip = clip, loop = c.isLooping, hips = hips });
                    log.Append(string.Format(CultureInfo.InvariantCulture, " {0} {1:F0}…{2:F0}", clip, lo, hi));
                }
                log.Append('\n');
            }
            finally
            {
                if (v != null) Object.DestroyImmediate(v.gameObject);
                AssetDatabase.DeleteAsset(TracksController);
            }
            var asset = AssetDatabase.LoadAssetAtPath<ExplorerHandsTracks>(TracksPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ExplorerHandsTracks>();
                AssetDatabase.CreateAsset(asset, TracksPath);
            }
            asset.tracks = tracks.ToArray();
            EditorUtility.SetDirty(asset);
        }

        /// <summary>Controller 里调：加第 1 层 Hands（上半身）、第 2 层 HandsLegs（根和腿，状态一样）。</summary>
        static void HandsLayer(AnimatorController ctrl)
        {
            HandsLayer(ctrl, ExplorerHands.LayerName, Mask(MaskPath, "Explorer_UpperBody",
                AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head, AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm,
                AvatarMaskBodyPart.LeftFingers, AvatarMaskBodyPart.RightFingers, AvatarMaskBodyPart.LeftHandIK, AvatarMaskBodyPart.RightHandIK));
            HandsLayer(ctrl, ExplorerHands.LegsLayerName, Mask(LegsMaskPath, "Explorer_Legs",
                AvatarMaskBodyPart.Root, AvatarMaskBodyPart.LeftLeg, AvatarMaskBodyPart.RightLeg,
                AvatarMaskBodyPart.LeftFootIK, AvatarMaskBodyPart.RightFootIK));
        }

        static void HandsLayer(AnimatorController ctrl, string name, AvatarMask mask)
        {
            ctrl.AddLayer(name);
            var layers = ctrl.layers;
            int index = layers.Length - 1;
            layers[index].avatarMask = mask;
            layers[index].defaultWeight = 0f;
            layers[index].blendingMode = AnimatorLayerBlendingMode.Override;
            var sm = layers[index].stateMachine;
            sm.defaultState = sm.AddState(ExplorerHands.EmptyState, new Vector3(250f, 0f, 0f));
            var states = new Dictionary<HandsClip, AnimatorState>();
            for (int i = 0; i < HandTakes.Length; i++)
            {
                var (clip, _, _, mirror) = HandTakes[i];
                var st = sm.AddState(ExplorerHands.StateName(clip), new Vector3(250f * (i % 4), 80f * (1 + i / 4), 0f));
                st.motion = Clip(clip.ToString());
                st.mirror = mirror;
                states[clip] = st;
            }
            foreach (var (clip, _, _, _) in HandTakes)
            {
                var next = ExplorerHands.Chain(clip);
                if (next == HandsClip.None) continue;
                var from = states[clip];
                var t = from.AddTransition(states[next]);
                t.hasExitTime = true;
                t.hasFixedDuration = true;
                t.duration = ExplorerHands.ChainFade;
                t.exitTime = Mathf.Max(.01f, 1f - ExplorerHands.ChainFade / Mathf.Max(.01f, ((AnimationClip)from.motion).length));
            }
            ctrl.layers = layers;
        }

        /// <summary>
        /// 遮罩：只开 parts。上半身 = 身体（脊柱、胸）、头、两条胳膊、手指、手的 IK；根和腿 = 根（身体的位置和朝向）、两条腿、脚的 IK。
        /// </summary>
        static AvatarMask Mask(string path, string name, params AvatarMaskBodyPart[] parts)
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            if (mask == null)
            {
                mask = new AvatarMask { name = name };
                AssetDatabase.CreateAsset(mask, path);
            }
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                mask.SetHumanoidBodyPartActive(part, Array.IndexOf(parts, part) >= 0);
            mask.transformCount = 0;
            EditorUtility.SetDirty(mask);
            return mask;
        }
    }
}
