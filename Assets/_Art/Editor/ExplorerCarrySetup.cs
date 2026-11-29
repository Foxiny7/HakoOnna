using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 探索者背着包和尸骨布包（<see cref="ExplorerCarry"/>）的审核图：五个人各挂 2 个包、背着布包，正面、背面、走路时的侧面。
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ExplorerCarrySetup.ReviewShots -quit
    /// 用探索者检查图的同一个台子（ExplorerSetup.Stage / Shoot），不改探索者的预制体。
    /// </summary>
    internal static class ExplorerCarrySetup
    {
        const string ShotDir = "Docs/screenshots/items";

        [MenuItem("Hako/Art/探索者背的东西：出审核图", priority = 63)]
        public static void ReviewShots()
        {
            Directory.CreateDirectory(ShotDir);
            string date = DateTime.Now.ToString("yyyy-MM-dd");
            var (cam, key) = ExplorerSetup.Stage();
            cam.fieldOfView = 22f;

            // 蒙皮网格在批处理里只画第一次的姿势，所以每张图重新生成一遍人
            void Shot(string name, Vector3 velocity, float seconds, Vector3 camPos)
            {
                var all = Cast(velocity, seconds);
                ExplorerSetup.Shoot(cam, key, camPos, Quaternion.LookRotation(new Vector3(0f, .9f, 0f) - camPos),
                    $"{ShotDir}/carry_{name}_{date}.png", 1500, 680);
                foreach (var g in all) Object.DestroyImmediate(g);
            }

            Shot("front", Vector3.zero, .5f, new Vector3(2.2f, 1.3f, -7f));
            Shot("back", Vector3.zero, .5f, new Vector3(-2.2f, 1.3f, 7f));
            Shot("walk", new Vector3(0f, 0f, 1.4f), 1.3f, new Vector3(7f, 1.2f, -2.2f));
            Debug.Log($"[Hako Carry] 审核图在 {ShotDir}");
        }

        static List<GameObject> Cast(Vector3 velocity, float seconds)
        {
            var names = ExplorerVisual.Names;
            var all = new List<GameObject>();
            float mid = (names.Length - 1) * .95f * .5f;
            const float dt = 1f / 30f;
            for (int i = 0; i < names.Length; i++)
            {
                var player = new GameObject("Player_" + names[i]).transform;
                player.SetPositionAndRotation(new Vector3(i * .95f - mid, 0f, 0f), Quaternion.Euler(0f, 180f, 0f));
                var v = ExplorerVisual.Spawn(names[i], player);
                var carry = ExplorerCarry.For(v);
                carry.SetBags(ExplorerCarry.MaxBags);
                carry.SetRemains(true);
                for (int j = 0; j < Mathf.RoundToInt(seconds / dt); j++)
                {
                    v.Animate(player.rotation * velocity, false, true, 0f, dt);
                    v.Animator.Update(dt);
                }
                v.ApplyPose();
                all.Add(player.gameObject);
            }
            return all;
        }
    }
}
