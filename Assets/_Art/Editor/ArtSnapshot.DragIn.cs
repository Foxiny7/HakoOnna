using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 被拖进容器的检查图（2026-11-30）：旁边的人站在两米多外看同伴被抓。八种容器各拍一组，照 OccupiedOpening.cs 的时间线摆：
    /// 门 / 盖开合、她扑出来又缩回去（Lunge）、受害者被扯（pull）和缩进去（swallow）都用游戏里同一条曲线，抖动按同一个时间算。
    /// 受害者摆成游戏里翻这个容器时别人看到的样子（HoldAction 中间那一帧：箪笥的下层抽屉和带盖的箱子跪着，别的站着伸手），
    /// 手电已经被收走；她脸前那盏冷白补光和游戏一样（强度 3 × 开门程度）；看的人开着手电（游戏里的强度和摆法）。
    /// 图在 Docs/screenshots/dragin/&lt;容器&gt;_&lt;秒&gt;.jpg。
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ArtSnapshot.ShootDragIn -quit
    ///   可选 -hakoDragOut 目录（试参数时用）、-hakoDragOnly 容器名,容器名、-hakoDragTimes 秒,秒、-hakoDragDist 米（看的人离多远）。
    /// </summary>
    public static partial class ArtSnapshot
    {
        const string DragOutDir = "Docs/screenshots/dragin";
        // 每种容器一个：下駄箱、箪笥、押入れ、洋服箪笥、茶箪笥、長持、葛籠、米びつ（都在一楼）。
        // 箪笥不用座敷那个：游戏里它换了一套箱子的样子（ZashikiArt.DressChest，在程序那边，这里调不到）
        static readonly string[] DragBoxes =
        {
            "Genkan_GetaBako_01", "Ima_Tansu_01", "Oku_Oshiire_01", "Oku_YofukuTansu_02",
            "Ima_ChaTansu_02", "Zashiki_Nagamochi_01", "Butsuma_Tsuzura_02", "Daidokoro_Komebitsu_03",
        };
        // 开门还没扑出来、扑到头抓住、挣扎、往回缩、缩进去一半、快没了
        static readonly float[] DragTimes = { .1f, .36f, .8f, 1.2f, 1.3f, 1.4f };
        static readonly MethodInfo DragExplorerAwake = typeof(ExplorerVisual).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);

        [MenuItem("Hako/Art/9g 被拖进容器（旁人看到的）", priority = 96)]
        public static void ShootDragIn()
        {
            if (GameObject.Find("House_Blockout") == null) EditorSceneManager.OpenScene(ShadowScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            string outDir = ShadowArg("-hakoDragOut");
            if (outDir.Length == 0) outDir = DragOutDir;
            Directory.CreateDirectory(outDir);
            string onlyArg = ShadowArg("-hakoDragOnly");
            string[] only = onlyArg.Length > 0 ? onlyArg.Split(',') : null;
            string timesArg = ShadowArg("-hakoDragTimes");
            float[] times = timesArg.Length > 0 ? timesArg.Split(',').Select(F).ToArray() : DragTimes;
            string distArg = ShadowArg("-hakoDragDist");
            float dist = distArg.Length > 0 ? F(distArg) : 2.4f;

            var camGo = new GameObject("DragCheckCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 75f;
            cam.nearClipPlane = .04f;
            cam.farClipPlane = 1000f;
            cam.allowHDR = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var beamGo = new GameObject("DragCheckBeam");
            beamGo.transform.SetParent(camGo.transform, false);
            var beam = beamGo.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.range = 30f;
            beam.spotAngle = 70f;
            beam.innerSpotAngle = 35f;
            beam.color = new Color(1f, .95f, .84f);
            beam.shadows = LightShadows.Soft;
            beam.intensity = GameBeamIntensity;

            int shots = 0;
            try
            {
                for (int i = 0; i < DragBoxes.Length; i++)
                {
                    string name = DragBoxes[i];
                    if (only != null && !only.Contains(name)) continue;
                    var go = GameObject.Find("House_Blockout/Containers/" + name);
                    var cv = go != null ? go.GetComponentInChildren<ContainerVisual>(true) : null;
                    if (cv == null) { Debug.LogWarning($"[Hako Art] 被拖进容器：找不到 {name}，跳过"); continue; }
                    shots += ShootDragBox(cam, beamGo.transform, cv, ExplorerVisual.Names[i % ExplorerVisual.Names.Length], times, dist, outDir);
                }
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
            Debug.Log($"[Hako Art] 被拖进容器：{shots} 张 → {outDir}");
        }

        static int ShootDragBox(Camera cam, Transform beamT, ContainerVisual cv, string who, float[] times, float dist, string outDir)
        {
            var root = cv.transform.parent;
            var marker = root.Find("InteractPoint");
            if (marker == null) { Debug.LogWarning($"[Hako Art] 被拖进容器：{root.name} 没有 InteractPoint，跳过"); return 0; }
            var undoDrawer = DragDrawerLikeGame(cv);
            try
            {
                return ShootDragFrames(cam, beamT, cv, root, marker, who, times, dist, outDir);
            }
            finally
            {
                undoDrawer?.Invoke();
            }
        }

        static readonly FieldInfo ContainerParts = typeof(ContainerVisual).GetField("parts", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// 游戏开局时箪笥只开最下层的抽屉，东西也在那层（LocalSession.ConfigureDrawer，在程序那边，这里照着做一遍）。
        /// 游戏里把上层抽屉里的 ItemAnchor 和抽屉槽（Tray*）挪到下层；编辑器里预制体实例的子物体不让挪，
        /// 所以复制一份放进下层、原来的先藏起来。返回拍完以后放回原样的办法；不是箪笥返回 null。只改内存里的场景，不存盘。
        /// </summary>
        static System.Action DragDrawerLikeGame(ContainerVisual cv)
        {
            var top = cv.transform.Find("Drawer_0");
            var bottom = cv.transform.Find("Drawer_2");
            if (top == null || bottom == null || top.Find("ItemAnchor") == null || ContainerParts == null) return null;
            var before = (ContainerVisual.MovingPart[])ContainerParts.GetValue(cv);
            var closed = top.localPosition;
            cv.SetOpenImmediate(true);
            var travel = top.localPosition - closed;
            cv.SetOpenImmediate(false);
            var hidden = new System.Collections.Generic.List<(GameObject original, bool wasActive)>();
            var copies = new System.Collections.Generic.List<GameObject>();
            for (int i = top.childCount - 1; i >= 0; i--)
            {
                var child = top.GetChild(i);
                if (child.name != "ItemAnchor" && !child.name.StartsWith("Tray")) continue;
                var copy = Object.Instantiate(child.gameObject, bottom, false);
                copy.name = child.name;
                copies.Add(copy);
                hidden.Add((child.gameObject, child.gameObject.activeSelf));
                child.gameObject.SetActive(false);
            }
            cv.ConfigureParts(new[] { new ContainerVisual.MovingPart { part = bottom, openOffset = travel } });
            return () =>
            {
                cv.SetOpenImmediate(false);
                foreach (var copy in copies)
                    if (copy != null) Object.DestroyImmediate(copy);
                foreach (var (original, wasActive) in hidden)
                    if (original != null) original.SetActive(wasActive);
                cv.ConfigureParts(before);
            };
        }

        static int ShootDragFrames(Camera cam, Transform beamT, ContainerVisual cv, Transform root, Transform marker, string who,
            float[] times, float dist, string outDir)
        {
            const int mask = Physics.DefaultRaycastLayers;
            // 和 OccupiedOpening 一样：先记下关着和开着时各个零件的位置，每帧按开门程度插值
            var parts = cv.GetComponentsInChildren<Transform>();
            cv.SetOpenImmediate(false);
            var closedPos = parts.Select(t => t.localPosition).ToArray();
            var closedRot = parts.Select(t => t.localRotation).ToArray();
            cv.SetOpenImmediate(true);
            var openPos = parts.Select(t => t.localPosition).ToArray();
            var openRot = parts.Select(t => t.localRotation).ToArray();

            // 翻箱子的人站在 InteractPoint 上（NetworkPlayer.TickSearch 走到那儿），脸朝容器
            var stand = marker.position;
            if (Physics.Raycast(stand + Vector3.up * .5f, Vector3.down, out var ground, 2f, mask, QueryTriggerInteraction.Ignore)) stand = ground.point;
            var outward = Vector3.ProjectOnPlane(marker.forward, Vector3.up).normalized;
            var facing = Quaternion.LookRotation(-outward, Vector3.up);
            bool kneel = cv.transform.Find("Drawer_2/ItemAnchor") || cv.transform.Find("Lid_Pivot");   // NetworkPlayer.WorkAt
            var front = marker.position - marker.forward * .6f;   // 容器正面（InteractPoint 在正面外 0.6 m）
            var look = Vector3.Lerp(stand, front, .5f) + Vector3.up * (kneel ? .75f : 1f);
            var head = stand + Vector3.up * (kneel ? 1f : 1.5f);
            if (!DragViewpoint(root, stand, outward, look, head, dist, out var eye))
                Debug.LogWarning($"[Hako Art] 被拖进容器：{root.name} 旁边找不到站得下、看得见的地方，从正后方拍");

            int shot = 0;
            try
            {
                foreach (float t in times)
                {
                    HakoOnnaGhost ghost = null;
                    ExplorerVisual victim = null;
                    try
                    {
                        // 她：和 OccupiedOpening 一样，门开着时生成、扑到终点量出脸的位置，再缩回去
                        cv.SetOpenImmediate(true);
                        ghost = HakoOnnaGhost.Spawn(cv);   // 每帧新建：批处理里蒙皮只在实例第一次渲染时算
                        var pose = DragGhostPose(ghost, cv);
                        pose(1f);
                        var lungeEyes = ghost.Face.position;
                        pose(0f);
                        float open = Mathf.SmoothStep(0, 1, t / .22f) * (1 - Mathf.SmoothStep(0, 1, (t - 1.25f) / .45f));
                        for (int i = 0; i < parts.Length; i++)
                        {
                            parts[i].localPosition = Vector3.Lerp(closedPos[i], openPos[i], open);
                            parts[i].localRotation = Quaternion.Slerp(closedRot[i], openRot[i], open);
                        }

                        victim = ExplorerVisual.Spawn(who, null);
                        victim.transform.SetPositionAndRotation(stand, facing);
                        DragExplorerAwake?.Invoke(victim, null);   // 编辑器里 Awake 不会自己跑；GripHand 要它找到的手指
                        victim.SetFirstPerson(false);
                        PoseWork(victim, kneel ? ExplorerAction.KneelWork : ExplorerAction.Interact);
                        // 和 OccupiedOpening 一样：箱子和下层抽屉从上面的开口头朝下栽进去，带盖的箱子先被扯得站起来
                        bool chest = cv.transform.Find("Lid_Pivot") != null;
                        var drag = new ExplorerDragIn(victim, ghost, lungeEyes, kneel ? root.up : Vector3.zero, chest);

                        float rise = Mathf.SmoothStep(0, 1, (t - .12f) / .24f);
                        pose(rise * (1 - Mathf.SmoothStep(0, 1, (t - 1.1f) / .3f)));
                        float swallow = Mathf.SmoothStep(0, 1, (t - 1.15f) / .3f);
                        drag.Apply(rise, swallow, t);
                        if (swallow >= 1f) victim.gameObject.SetActive(false);

                        var faceLight = new GameObject("DragCheckFaceLight").AddComponent<Light>();
                        faceLight.transform.SetParent(ghost.Face, false);
                        faceLight.transform.localPosition = new Vector3(0, -.12f, .45f);
                        faceLight.transform.localRotation = Quaternion.LookRotation(new Vector3(0, .12f, -.45f));
                        faceLight.type = LightType.Spot;
                        faceLight.spotAngle = 70;
                        faceLight.innerSpotAngle = 35;
                        faceLight.range = 2;
                        faceLight.color = new Color(.82f, .88f, 1);
                        faceLight.shadows = LightShadows.None;
                        faceLight.intensity = 3f * open;

                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
                        ApplyLampBudget(eye);
                        PlaceBeamLikeSource(cam.transform, beamT, GameBeamDrop, Vector3.Distance(eye, look));
                        Random.InitState(6024);
                        string file = $"{root.name}_{t.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}.jpg";
                        RenderJpg(cam, Path.Combine(outDir, file), 960, 540);
                        shot++;
                    }
                    finally
                    {
                        if (victim != null) Object.DestroyImmediate(victim.gameObject);
                        if (ghost != null) Object.DestroyImmediate(ghost.gameObject);   // 补光挂在她脸上，一起删
                    }
                }
            }
            finally
            {
                cv.SetOpenImmediate(false);
            }
            return shot;
        }

        // 看的人：受害者侧前方（离 dist 米，站不下就近一点、换个角度），眼睛 1.58 m，看得见受害者的头、两人中间和整个容器
        // （容器的顶面中间和左右两侧都看得到：只挡住一半的拉门、屏风不算看得见）
        static bool DragViewpoint(Transform box, Vector3 stand, Vector3 outward, Vector3 look, Vector3 head, float dist, out Vector3 eye)
        {
            const int mask = Physics.DefaultRaycastLayers;
            var colliders = box.GetComponentsInChildren<Collider>();
            var bounds = colliders.Length > 0 ? colliders[0].bounds : new Bounds(box.position + Vector3.up * .5f, Vector3.one * .6f);
            foreach (var c in colliders) bounds.Encapsulate(c.bounds);
            var side = Vector3.Cross(Vector3.up, outward).normalized * Mathf.Max(bounds.extents.x, bounds.extents.z) * .8f;
            var mid = bounds.center + outward * Mathf.Min(bounds.extents.x, bounds.extents.z) * .5f;
            Vector3[] seen = { look, head, bounds.center + Vector3.up * bounds.extents.y * .8f, mid + side, mid - side };
            float[] scales = { 1f, .83f, .67f };
            float[] angles = { 50f, -50f, 70f, -70f, 30f, -30f };
            foreach (float s in scales)
                foreach (float a in angles)
                {
                    var c = stand + Quaternion.AngleAxis(a, Vector3.up) * outward * (dist * s);
                    if (!Physics.Raycast(c + Vector3.up * 1.2f, Vector3.down, out var floor, 3f, mask, QueryTriggerInteraction.Ignore)) continue;
                    var e = floor.point + Vector3.up * ExplorerVisual.CameraHeight;
                    if (Physics.CheckSphere(e, .25f, mask, QueryTriggerInteraction.Ignore)) continue;
                    bool clear = true;
                    foreach (var p in seen)
                        if (Physics.Linecast(e, p, out var hit, mask, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(box))
                        {
                            clear = false;
                            break;
                        }
                    if (!clear) continue;
                    eye = e;
                    return true;
                }
            eye = stand + outward * dist + Vector3.up * ExplorerVisual.CameraHeight;
            return false;
        }

        // 翻箱子时别人看到的那一帧：HoldAction 来回放的那段的中点（ExplorerVisual.HoldSpan：Interact .22–.55、KneelWork .22–.76）
        static void PoseWork(ExplorerVisual v, ExplorerAction action)
        {
            var animator = v.Animator;
            if (animator == null) return;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            float mid = action == ExplorerAction.KneelWork ? (.22f + .76f) * .5f : (.22f + .55f) * .5f;
            animator.Play(ExplorerVisual.ActionState(action), 0, mid);
            animator.Update(0f);
        }

        // 她的姿势，照 OccupiedOpening.Play 里的 Pose：箪笥的下层抽屉单独摆（腿保持折着，上身从抽屉面板后面直起来）
        static System.Action<float> DragGhostPose(HakoOnnaGhost ghost, ContainerVisual box)
        {
            var bottom = box.transform.Find("Drawer_2");
            if (ghost.Kind != "Tansu" || bottom == null) return reach => ghost.Lunge = reach;
            var bones = ghost.GetComponentsInChildren<Transform>();
            var hips = bones.First(b => b.name == "Hips");
            var spine = bones.First(b => b.name == "Spine");
            var folded = bones.Where(b => b.name.EndsWith("_UpperLeg") || b.name.EndsWith("_LowerLeg") || b.name.EndsWith("_Foot"))
                .Select(b => (leg: b, rotation: Quaternion.Inverse(bottom.rotation) * b.rotation)).ToArray();
            var floor = bottom.Find("ItemAnchor").localPosition;
            var handle = bottom.Find("Handle").localPosition;
            float height = (handle.y - floor.y) * 2f;
            var tucked = new Vector3(floor.x, floor.y + height * .29f, floor.z - .08f);
            var raised = new Vector3(floor.x, floor.y + height * .57f, floor.z + .02f);
            ghost.AttachTo(bottom, System.Array.IndexOf(HakoOnnaGhost.Kinds, "ChaTansu"));
            return reach =>
            {
                ghost.Lunge = reach;
                hips.position = bottom.TransformPoint(Vector3.Lerp(tucked, raised, reach));
                foreach (var (leg, rotation) in folded) leg.rotation = bottom.rotation * rotation;
                spine.rotation = Quaternion.AngleAxis(-65f * (1f - reach), bottom.right) * spine.rotation;
            };
        }
    }
}
