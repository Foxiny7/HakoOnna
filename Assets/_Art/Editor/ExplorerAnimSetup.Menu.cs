using System;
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
    /// 主菜单 / 大厅用的控制器 Resources/Menu/Explorer_Menu（<see cref="ExplorerMenuPoses"/>；用户 2026-11-30“都按推荐”）。
    /// <list type="bullet">
    /// <item>动作和对局的一样从 Quaternius UAL 1、2（CC0）里另存（Animations/Explorers/Menu/ExplorerMenu_&lt;名字&gt;.anim）；
    ///   跪姿直接用对局的 Explorer_KneelWork。</item>
    /// <item>一层，开 IK Pass（看人用 Animator 的 LookAt，直树往后靠在 OnAnimatorIK 里挪身体），每个动作一个状态，没有过渡和参数。</item>
    /// <item>对局的 Explorer.controller 不碰。</item>
    /// <item>命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ExplorerAnimSetup.BuildMenu -quit</item>
    /// </list>
    /// </summary>
    internal static partial class ExplorerAnimSetup
    {
        const string MenuAnimDir = AnimDir + "/Menu";
        const string MenuControllerPath = "Assets/_Art/Resources/" + ExplorerMenuPoses.ControllerResource + ".controller";

        /// <summary>菜单的状态 ← 哪个包的哪个动作。</summary>
        static readonly (string state, string lib, string take)[] MenuTakes =
        {
            (ExplorerMenuPoses.Lantern, "UAL2", "Idle_Lantern_Loop"),
            (ExplorerMenuPoses.Talk, "UAL1", "Idle_Talking_Loop"),
            (ExplorerMenuPoses.No, "UAL2", "Idle_No_Loop"),
            (ExplorerMenuPoses.FoldArms, "UAL2", "Idle_FoldArms_Loop"),
        };

        static string MenuClipPath(string state) => $"{MenuAnimDir}/ExplorerMenu_{state.Substring(state.IndexOf('_') + 1)}.anim";

        [MenuItem("Hako/Art/探索者：菜单里的姿势", priority = 47)]
        public static void BuildMenu()
        {
            var log = new StringBuilder();
            BringSources();
            try
            {
                ArtKit.EnsureFolder(MenuAnimDir);
                foreach (var (state, lib, take) in MenuTakes)
                {
                    var src = Clips(lib).FirstOrDefault(c => TakeOf(c) == take);
                    if (src == null) throw new InvalidOperationException($"{lib} 里没有动作 {take}");
                    string path = MenuClipPath(state);
                    var copy = new AnimationClip();
                    EditorUtility.CopySerialized(src, copy);
                    copy.name = System.IO.Path.GetFileNameWithoutExtension(path);
                    var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (existing == null) AssetDatabase.CreateAsset(copy, path);
                    else
                    {
                        EditorUtility.CopySerialized(copy, existing);
                        EditorUtility.SetDirty(existing);
                        Object.DestroyImmediate(copy);
                    }
                    log.Append(string.Format(CultureInfo.InvariantCulture, "  {0,-14} ← {1} / {2,-20} {3:F2} s{4}\n",
                        state, lib, take, src.length, src.isLooping ? "，循环" : ""));
                }
            }
            finally
            {
                DropSources();
            }
            AssetDatabase.SaveAssets();
            MenuController();
            log.Append($"  {ExplorerMenuPoses.Kneel,-14} ← {ClipPath("KneelWork")}\n");
            Debug.Log("[Hako ExplorerAnim] 菜单里的姿势 → " + MenuControllerPath + "\n" + log);
        }

        static void MenuController()
        {
            ArtKit.EnsureFolder(MenuControllerPath.Substring(0, MenuControllerPath.LastIndexOf('/')));
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(MenuControllerPath);
            var layers = ctrl.layers;
            layers[0].iKPass = true;
            ctrl.layers = layers;
            var sm = ctrl.layers[0].stateMachine;
            AnimatorState first = null;
            foreach (var (state, _, _) in MenuTakes)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(MenuClipPath(state));
                if (clip == null) throw new InvalidOperationException("缺少 " + MenuClipPath(state));
                var st = sm.AddState(state);
                st.motion = clip;
                st.writeDefaultValues = true;
                first ??= st;
            }
            var kneel = sm.AddState(ExplorerMenuPoses.Kneel);
            kneel.motion = Clip("KneelWork");
            sm.defaultState = first;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
        }
    }
}
