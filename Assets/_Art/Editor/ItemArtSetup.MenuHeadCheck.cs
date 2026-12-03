using System.Globalization;
using System.IO;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 大厅里美穗跪着低头看手里相机时的脸（用户 2026-12-01：低头时脸缩成一团）。
    /// 背和头的摆法照抄 MenuActor.cs（KneelUp、AimHead），那边改了这里跟着改。
    /// 批处理：-executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.MenuHeadCheck，图在 Logs/headcheck/。
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string HeadDir = "Logs/headcheck";

        /// <summary>mode 0 = 不低头（片段里的头）；1 = MenuActor 现在的 AimHead；2 = 改过的。</summary>
        static ExplorerVisual MenuKneel(string who, int mode, out Vector3 camera)
        {
            var player = new GameObject("Player_" + who).transform;
            var v = ExplorerVisual.Spawn(who, player);
            ExplorerAwake?.Invoke(v, null);
            var animator = v.Animator;
            animator.runtimeAnimatorController = ExplorerMenuPoses.Load();
            animator.Play(Animator.StringToHash(ExplorerMenuPoses.Kneel), 0, .5f);
            animator.Update(0f);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head), neck = animator.GetBoneTransform(HumanBodyBones.Neck),
                spine = animator.GetBoneTransform(HumanBodyBones.Spine), chest = animator.GetBoneTransform(HumanBodyBones.Chest),
                upper = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            // KneelUp：背前倾 12°
            var up = Quaternion.AngleAxis(12f, player.right) * Vector3.up;
            spine.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(neck.position - spine.position, up), .55f) * spine.rotation;
            var top = chest ? chest : spine;
            top.rotation = Quaternion.FromToRotation(neck.position - top.position, up) * top.rotation;
            // HoldCamera：相机在两肩中间往前 0.3、往下 0.28
            var shoulders = (v.LeftHand.parent.parent.position + v.RightHand.parent.parent.position) * .5f;
            camera = shoulders + player.forward * .3f + Vector3.down * .28f;
            if (mode == 0) return v;
            var want = camera - v.Eyes.position;
            var eyesInHead = Quaternion.Inverse(head.rotation) * v.Eyes.rotation;
            if (mode == 1)
            {
                var headWanted = Quaternion.LookRotation(want, Vector3.up) * Quaternion.Inverse(eyesInHead);
                neck.rotation = Quaternion.Slerp(Quaternion.identity, headWanted * Quaternion.Inverse(head.rotation), .33f) * neck.rotation;
                head.rotation = headWanted;
            }
            else MenuAimHead(v, head, neck, upper ? upper : top, want);
            return v;
        }

        // 改过的低头：试在这里，定了再搬进 MenuActor.AimHead
        static void MenuAimHead(ExplorerVisual v, Transform head, Transform neck, Transform chest, Vector3 want)
        {
            // 和 MenuActor.AimHead 一样：视线最多低到水平以下 headLimit 度，脖子分三分之一
            var level = Vector3.ProjectOnPlane(want, Vector3.up);
            if (-want.y > level.magnitude * Mathf.Tan(headLimit * Mathf.Deg2Rad))
                want = level.normalized * Mathf.Cos(headLimit * Mathf.Deg2Rad) + Vector3.down * Mathf.Sin(headLimit * Mathf.Deg2Rad);
            var eyesInHead = Quaternion.Inverse(head.rotation) * v.Eyes.rotation;
            var headWanted = Quaternion.LookRotation(want, Vector3.up) * Quaternion.Inverse(eyesInHead);
            neck.rotation = Quaternion.Slerp(Quaternion.identity, headWanted * Quaternion.Inverse(head.rotation), .33f) * neck.rotation;
            head.rotation = headWanted;
        }

        static float headLimit = 42f, headNeckShare;

        public static void MenuHeadCheck()
        {
            Directory.CreateDirectory(HeadDir);
            foreach (var f in Directory.GetFiles(HeadDir, "*.png")) File.Delete(f);
            if (UnityEditor.AnimationMode.InAnimationMode()) UnityEditor.AnimationMode.StopAnimationMode();
            var (cam, key) = ExplorerSetup.Stage();
            var log = new System.Text.StringBuilder();
            var cases = new (string id, int mode, float limit, float share)[]
            {
                ("0clip", 0, 0f, 0f), ("1old", 1, 0f, 0f), ("2down42", 2, 42f, 0f),
            };
            foreach (var c in cases)
            {
                headLimit = c.limit;
                headNeckShare = c.share;
                var views = new (string id, Vector3 off, float fov)[]
                {
                    ("front", new Vector3(.05f, -.22f, .55f), 28f), ("side", new Vector3(-.6f, -.05f, .1f), 28f),
                    ("menu", new Vector3(.9f, .25f, 2.2f), 24f),
                };
                foreach (var view in views)
                {
                    var v = MenuKneel("Miho", c.mode, out var camera);
                    var head = v.Animator.GetBoneTransform(HumanBodyBones.Head);
                    var at = head.position + Vector3.up * .05f;
                    if (view.id == "front")
                    {
                        var eyes = v.Eyes;
                        log.AppendLine($"{c.id}: eyes pitch {Mathf.Asin(-eyes.forward.y) * Mathf.Rad2Deg:0} deg down, want " +
                                       $"{Mathf.Asin(-(camera - eyes.position).normalized.y) * Mathf.Rad2Deg:0}");
                    }
                    for (int pass = 0; pass < 2; pass++)
                        ExplorerSetup.Shoot(cam, key, at + view.off, Quaternion.LookRotation(-view.off), $"{HeadDir}/{c.id}_{view.id}.png", 420, 420);
                    cam.fieldOfView = view.fov;
                    for (int pass = 0; pass < 2; pass++)
                        ExplorerSetup.Shoot(cam, key, at + view.off, Quaternion.LookRotation(-view.off), $"{HeadDir}/{c.id}_{view.id}.png", 420, 420);
                    Object.DestroyImmediate(v.transform.parent.gameObject);
                }
            }
            File.WriteAllText($"{HeadDir}/head.txt", log.ToString());
            Debug.Log($"[Hako Head] 图在 {HeadDir}\n{log}");
        }
    }
}
