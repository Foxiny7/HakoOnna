using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 尸骨路线（井、焚烧炉）的审核图：打开生成好的场景，把各个状态摆出来拍，不存盘。
    /// 为了看得清，临时关了雾、加了一盏方向光和环境光，不是游戏里的灯光。
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.RemainsRouteReview.Shots -quit
    /// </summary>
    internal static class RemainsRouteReview
    {
        const string ShotDir = "Docs/screenshots/items";
        const int Tile = 640;

        [MenuItem("Hako/Art/尸骨路线：出审核图", priority = 64)]
        public static void Shots()
        {
            EditorSceneManager.OpenScene("Assets/_Art/Scenes/House_Blockout.unity", OpenSceneMode.Single);
            var well = Object.FindFirstObjectByType<WellVisual>();
            var inc = Object.FindFirstObjectByType<IncineratorVisual>();
            if (well == null || inc == null) { Debug.LogError("[Hako Remains] 场景里没有 Well_Ido 或 Incinerator_Shokyakuro（先重新生成场景）"); return; }
            Directory.CreateDirectory(ShotDir);
            string date = DateTime.Now.ToString("yyyy-MM-dd");

            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.34f, .35f, .38f);
            var key = new GameObject("ReviewKey").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.3f;
            key.color = new Color(1f, .97f, .92f);
            key.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(48f, 150f, 0f);
            var cam = new GameObject("ReviewCamera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.1f, .11f, .13f, 1f);
            cam.fieldOfView = 34f;
            cam.nearClipPlane = .05f;
            cam.farClipPlane = 80f;
            cam.allowHDR = false;
            var extra = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            extra.renderPostProcessing = false;

            void Look(Vector3 target, Vector3 offset)
            {
                cam.transform.position = target + offset;
                cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, Vector3.up);
            }

            // ---- 井：6 个状态 ----
            var wp = well.transform.position;
            var sheet = new Color32[Tile * 3 * Tile * 2];
            void WellShot(int i, bool pulley, bool rope, bool bucket, float salvage, WellRemains remains, bool close)
            {
                well.SetInstalled(WellPart.Pulley, pulley);
                well.SetInstalled(WellPart.Rope, rope);
                well.SetInstalled(WellPart.Bucket, bucket);
                well.Remains = remains;
                well.SalvageProgress = salvage;
                if (close) Look(wp + new Vector3(.15f, 1.15f, 0f), new Vector3(1.9f, .75f, -2.6f));
                else Look(wp + new Vector3(0f, 1f, 0f), new Vector3(2.4f, 1.3f, -4.2f));
                OfudaSealSetup.Blit(OfudaSealSetup.Shoot(cam, Tile, Tile), Tile, sheet, Tile * 3, (i % 3) * Tile, (1 - i / 3) * Tile);
            }
            WellShot(0, false, false, false, 0f, WellRemains.InWell, false);
            WellShot(1, true, false, true, 0f, WellRemains.InWell, false);
            WellShot(2, true, true, false, 0f, WellRemains.InWell, false);
            WellShot(3, true, true, true, 0f, WellRemains.InWell, false);
            WellShot(4, true, true, true, .3f, WellRemains.InWell, true);
            WellShot(5, true, true, true, 0f, WellRemains.Raised, true);
            OfudaSealSetup.Save(sheet, Tile * 3, Tile * 2, $"{ShotDir}/well_states_{date}.png");

            // ---- 焚烧炉：5 个状态 + 后院俯视 ----
            var ip = inc.transform.position;
            sheet = new Color32[Tile * 3 * Tile * 2];
            void IncShot(int i, Action set, Vector3 target, Vector3 offset)
            {
                set();
                Look(target, offset);
                OfudaSealSetup.Blit(OfudaSealSetup.Shoot(cam, Tile, Tile), Tile, sheet, Tile * 3, (i % 3) * Tile, (1 - i / 3) * Tile);
            }
            var at = ip + new Vector3(0f, .6f, 0f);
            var from = new Vector3(1.5f, 1.25f, 2.3f);
            IncShot(0, () => inc.ResetAll(), at, from);
            IncShot(1, () => inc.SetRemains(true), at + Vector3.up * .25f, new Vector3(.7f, 1.05f, 1.1f));
            IncShot(2, () => { inc.SetWood(true); inc.SetGasoline(true); }, at, from);
            IncShot(3, () =>
            {
                inc.Ignite(true);
                foreach (var ps in inc.GetComponentsInChildren<ParticleSystem>(true)) ps.Simulate(4f, true, true);
                key.intensity = .12f;
                RenderSettings.ambientLight = new Color(.05f, .055f, .07f);
            }, at + Vector3.up * .7f, new Vector3(2.4f, 1.1f, 3.6f));
            IncShot(4, () =>
            {
                inc.BurnOut();
                foreach (var ps in inc.GetComponentsInChildren<ParticleSystem>(true))
                    if (ps.name == "Smoke") ps.Simulate(4f, true, true);
                    else ps.Clear(true);
                key.intensity = 1.3f;
                RenderSettings.ambientLight = new Color(.34f, .35f, .38f);
            }, at + Vector3.up * .25f, new Vector3(.7f, 1.05f, 1.1f));
            IncShot(5, () =>
            {
                inc.ResetAll();
                well.Remains = WellRemains.InWell;
                cam.orthographic = true;
                cam.orthographicSize = 6.5f;
            }, new Vector3(3.2f, 0f, 25f), new Vector3(0f, 30f, -.01f));
            OfudaSealSetup.Save(sheet, Tile * 3, Tile * 2, $"{ShotDir}/incinerator_states_{date}.png");
            Debug.Log($"[Hako Remains] 审核图在 {ShotDir}（场景没有存盘）");
        }
    }
}
