using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 山伏尸体的审图（HouseBlockoutGenerator.Yamabushi.cs）：相机照游戏（75°、不开 HDR），手电在眼睛正下方（和阴影检查一样）。
    /// 每个机位两张：游戏里的样子（只有手电）、看清模型用的（再加一盏暖白的补光）。
    /// 机位：enter 从玄関中间看过去、close 蹲下来近看、top 俯视、door 那扇门上烧焦的符纸。
    /// 截图在 Docs/screenshots/yamabushi/。
    /// </summary>
    public static partial class ArtSnapshot
    {
        const string YamaShotDir = "Docs/screenshots/yamabushi";

        public static void ShootYamabushi()
        {
            if (GameObject.Find("House_Blockout") == null) EditorSceneManager.OpenScene(ShadowScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var corpse = GameObject.Find(HouseBlockoutGenerator.YamaName);
            var door = GameObject.Find("Sealed_Genkan_Engawa_Genkan");
            if (corpse == null || door == null)
            {
                Debug.LogError("[Hako Art] 山伏审图：场景里没有 " + HouseBlockoutGenerator.YamaName + " 或玄関的旧门");
                return;
            }
            Directory.CreateDirectory(YamaShotDir);
            var t = corpse.transform;
            Vector3 f = t.forward, r = t.right, o = t.position;
            var lap = o + f * .5f + Vector3.up * .45f;
            var doorBounds = door.GetComponent<Renderer>().bounds;
            // 门板最薄的那一轴是它的朝向，往山伏那一边退 0.9 m 看
            var size = doorBounds.size;
            var normal = size.x < size.z ? Vector3.right : Vector3.forward;
            if (Vector3.Dot(o - doorBounds.center, normal) < 0f) normal = -normal;
            var doorFace = doorBounds.center + normal * .9f;
            var views = new List<(string name, Vector3 eye, Vector3 look)>();
            // 从屋里站着看过去：先试正前方远一点，再往两边
            const int mask = Physics.DefaultRaycastLayers;
            foreach (var off in new[] { f * 2.8f + r * 1.2f, f * 2.8f - r * 1.2f, f * 2.4f, f * 2f + r * 1.6f, f * 2f - r * 1.6f, f * 1.7f,
                         f * 3.5f + r * 2f, f * 3.5f - r * 2f, f * 3.2f, f * 1.4f + r * 1.4f, f * 1.4f - r * 1.4f })
            {
                var eye = o + off + Vector3.up * 1.55f;
                if (Physics.CheckSphere(eye, .25f, mask, QueryTriggerInteraction.Ignore) || (Physics.Linecast(eye, lap, out var hit, mask, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(t))) continue;
                views.Add(("enter", eye, lap));
                break;
            }
            // 走到跟前站着看（手电在眼睛下面，再近就整片照白了，屋里的墙也一样）
            views.Add(("close", o + f * 1.8f + r * .4f + Vector3.up * 1.35f, o + f * .35f + Vector3.up * .5f));
            views.Add(("top", o + f * .75f + Vector3.up * 2.1f, o + f * .55f));
            views.Add(("face", o + f * .75f + r * .1f + Vector3.up * .35f, o + f * .12f + Vector3.up * .72f));
            views.Add(("door", doorFace + Vector3.up * .3f, doorBounds.center + Vector3.up * .1f));
            // 给他让位挪走的衝立（HouseBlockoutGenerator.Yamabushi.cs）
            var screen = GameObject.Find("Furn_Genkan_Tsuitate");
            var screenBlock = GameObject.Find("Blocker_Genkan_Tsuitate");
            if (screen != null && screenBlock != null)
            {
                var sb = screenBlock.GetComponent<Collider>().bounds;
                var sf = screenBlock.transform.forward;
                views.Add(("screen", sb.center + sf * 2.6f + screenBlock.transform.right * .8f + Vector3.up * .75f, sb.center));
            }

            var camGo = new GameObject("YamaCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 75f;
            cam.nearClipPlane = .04f;
            cam.farClipPlane = 200f;
            cam.allowHDR = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var beamGo = new GameObject("YamaBeam");
            beamGo.transform.SetParent(camGo.transform, false);
            var beam = beamGo.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.range = 30f;
            beam.spotAngle = 70f;
            beam.innerSpotAngle = 35f;
            beam.color = new Color(1f, .95f, .84f);
            beam.shadows = LightShadows.Soft;
            beam.intensity = GameBeamIntensity;
            var fillGo = new GameObject("YamaFill");
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 6f;
            fill.intensity = 2.5f;
            fill.color = new Color(1f, .93f, .82f);
            fill.shadows = LightShadows.Soft;
            int count = 0;
            try
            {
                foreach (var (name, eye, look) in views)
                {
                    camGo.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
                    PlaceBeamLikeSource(camGo.transform, beamGo.transform, GameBeamDrop, 6f);
                    foreach (bool lit in new[] { false, true })
                    {
                        fill.enabled = lit;
                        fillGo.transform.position = eye + Vector3.up * .6f + camGo.transform.right * .8f;
                        Random.InitState(6024);
                        RenderJpg(cam, Path.Combine(YamaShotDir, $"yamabushi_{name}_{(lit ? "lit" : "game")}.jpg"), 1600, 900);
                        count++;
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(fillGo);
            }
            Debug.Log($"[Hako Art] 山伏审图：{count} 张，在 {YamaShotDir}");
        }
    }
}
