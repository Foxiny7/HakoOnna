using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 2026-12-01 土间门洞的地面接缝（HouseBlockoutGenerator.FloorSeams.cs）：修改前拍一组、打补丁、修改后再拍一组。
    /// 机位 seam_1、seam_2 是从用户两张截图反推出来的（眼高 1.58 m、竖直视角 75°，误差 1 像素左右）；
    /// 其余几张查别的土间门洞（玄関正门、勝手口、台所↔裏階段、玄関↔次の間的踏步）和院子地面。游戏里的光和手电摆法（MoodX）。
    /// 图在 Docs/screenshots/detail/seam_*_before.png / seam_*_after.png。
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ArtSnapshot.PatchAndShootFloorSeams -quit
    /// 只拍不改：-executeMethod HakoOnna.Art.EditorTools.ArtSnapshot.ShootFloorSeams（文件名后缀 _now）
    /// </summary>
    public static partial class ArtSnapshot
    {
        public static void PatchAndShootFloorSeams()
        {
            var scene = EditorSceneManager.OpenScene(ShadowScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            ShootList(FloorSeamShots("before"));
            if (!HouseBlockoutGenerator.PatchFloorSeamsInScene(scene))
                throw new System.Exception("[Hako Art] 地面接缝补丁没打上，见上面的报错");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Physics.SyncTransforms();
            ShootList(FloorSeamShots("after"));
        }

        public static void ShootFloorSeams()
        {
            if (GameObject.Find("House_Blockout") == null) EditorSceneManager.OpenScene(ShadowScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            ShootList(FloorSeamShots("now"));
        }

        static List<Shot> FloorSeamShots(string tag) => new List<Shot>
        {
            // 用户的两张截图：玄関里朝东北看玄関↔台所的开口
            SeamShot($"seam_1_{tag}", new Vector3(1.96f, 1.58f, 7.98f), 53.9f, 19.6f),
            SeamShot($"seam_2_{tag}", new Vector3(2.52f, 1.58f, 8.51f), 46.1f, 23.8f),
            // 同一个开口从台所那边看回来
            SeamShot($"seam_3_{tag}", new Vector3(7.6f, 1.58f, 12.9f), 215f, 30f),
            // 玄関正门：屋里、门外
            SeamShot($"seam_front_in_{tag}", new Vector3(5.46f, 1.58f, 2.6f), 180f, 35f),
            SeamShot($"seam_front_out_{tag}", new Vector3(5.46f, 1.58f, -2.6f), 0f, 35f),
            // 勝手口：屋里、门外
            SeamShot($"seam_katte_in_{tag}", new Vector3(3.64f, 1.58f, 17.5f), 0f, 35f),
            SeamShot($"seam_katte_out_{tag}", new Vector3(3.64f, 1.58f, 22.5f), 180f, 35f),
            // 台所↔裏階段
            SeamShot($"seam_ura_{tag}", new Vector3(9.08f, 1.58f, 17.2f), 0f, 32f),
            // 玄関↔次の間：踏步端头到墙线那 1 cm
            SeamShot($"seam_step_{tag}", new Vector3(8.9f, 1.58f, 6.37f), 90f, 45f),
            // 院子地面（主庭园，看縁側的墙根）：裁掉房子以后院子里应该一点不变
            SeamShot($"seam_yard_{tag}", new Vector3(14f, 1.58f, -4.5f), 45f, 25f),
        };

        /// <summary>眼睛位置 + 朝向（yaw 从北顺时针，pitch 往下为正），竖直视角 75°，手电照游戏里的摆法。</summary>
        static Shot SeamShot(string name, Vector3 eye, float yaw, float pitch)
        {
            var look = eye + Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward * 4f;
            var s = new Shot(name, Mode.MoodX, eye, look, 75f) { raw = true };
            s.prepare = () =>
            {
                var cam = GameObject.Find("ArtSnapshotCam");
                var beam = cam != null ? cam.transform.Find("ArtSnapshotFlashlight") : null;
                if (beam != null) PlaceBeamLikeSource(cam.transform, beam, GameBeamDrop, 6f);
            };
            s.restore = () =>
            {
                var cam = GameObject.Find("ArtSnapshotCam");
                var beam = cam != null ? cam.transform.Find("ArtSnapshotFlashlight") : null;
                if (beam != null) { beam.localPosition = Vector3.zero; beam.localRotation = Quaternion.identity; }
            };
            return s;
        }
    }
}
