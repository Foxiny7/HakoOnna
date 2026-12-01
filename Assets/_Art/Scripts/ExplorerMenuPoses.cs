using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 主菜单 / 大厅里五个人各自的姿势（UI 提案 10.7；用户 2026-11-30：“站姿太统一”“待机动画像格斗游戏”，方案“都按推荐”）。
    /// 一个只在菜单里用的控制器 Resources/Menu/Explorer_Menu（编辑器里 Hako/Art/探索者：菜单里的姿势，ExplorerAnimSetup.BuildMenu 建）：
    /// 每个状态一个动作，没有参数、没有过渡，菜单的程序直接 Animator.Play。对局用的 Explorer.controller 不动。
    /// 动作都来自 Quaternius Universal Animation Library 1、2（CC0）。
    /// <list type="bullet">
    /// <item><see cref="Lantern"/>：右手往前举着灯（大辅，手上换成手电筒）。</item>
    /// <item><see cref="Talk"/>：边说边比划（由香）。</item>
    /// <item><see cref="No"/>：摇头（健太）。</item>
    /// <item><see cref="FoldArms"/>：抱着胳膊（直树，靠在车头上）。</item>
    /// <item><see cref="Kneel"/>：单膝跪着摆弄东西（美穗，手上换成相机）；是对局里 KneelWork 那一段（跪下、摆弄、站起来），
    ///   停在 <see cref="KneelSpan"/> 里来回放。</item>
    /// </list>
    /// </summary>
    public static class ExplorerMenuPoses
    {
        public const string ControllerResource = "Menu/Explorer_Menu";
        public const string Lantern = "Menu_Lantern", Talk = "Menu_Talk", No = "Menu_No", FoldArms = "Menu_FoldArms", Kneel = "Menu_Kneel";

        /// <summary>Kneel：跪稳以后、站起来以前的那一段（占整段的比例）。</summary>
        public static readonly Vector2 KneelSpan = new Vector2(.40f, .60f);

        /// <summary>菜单的控制器；没建过时是 null（菜单退回到对局的站姿）。</summary>
        public static RuntimeAnimatorController Load() => Resources.Load<RuntimeAnimatorController>(ControllerResource);
    }
}
