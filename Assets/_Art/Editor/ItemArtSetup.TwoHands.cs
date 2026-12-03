using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 拿法 7（两只手：倒汽油、拉桶；美术设定 5.2）：汽油桶在目录里的点，和给用户挑候选用的审核图。
    /// 接进游戏以后的验证图见 ItemArtSetup.TwoHandsCheck.cs。
    /// <list type="bullet">
    /// <item>汽油桶的点（<see cref="FillCan"/>，SetupAll 里填）：从网格里找。顶上的顶点大多在出油口的盖子上，所以顶上顶点的重心偏向出油口那头；
    ///   顶上三根提手都横跨桶宽（沿短边），握中间那根（在长边的中间）；左手兜桶底靠后那条边。
    ///   2026-11-30 之前把提手当成沿长边的，倒汽油时手腕要么折、要么桶倒不出来。</item>
    /// <item>审核图：打开生成好的场景，在焚烧炉、井边摆人拍，不存盘。身体用动作包里的候选片段，两只手都用 IK
    ///   （和游戏里同一套：<see cref="ExplorerHands.FarGrip"/>、<see cref="ExplorerHands.GripBar"/>、<see cref="ExplorerHands.PalmOn"/>）。
    ///   倒汽油：右手先伸到够得着的地方握提手，桶绕提手倒斜，再把人整个挪到出油口正好落在炉口里面的地方。人最后站在哪写进日志。</item>
    /// <item>图块写到 Source~/Items/review_hold/（u 开头），行和说明写进 holds_two.json，再用 Python 拼成图。
    ///   为了看得清，临时关了雾，加了一盏方向光和平光，不是游戏里的灯光。汽油桶直接摆 FBX，只贴颜色贴图。</item>
    /// </list>
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.ReviewTwoHands -quit
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string HouseScene = "Assets/_Art/Scenes/House_Blockout.unity";
        const string CanModel = ExplorerHands.CanId;
        // 焚烧炉的油桶（和 HouseBlockoutGenerator.RemainsRoute 里一样）：半径 0.29 m，炉口 0.965 m 高
        const float IncDrumR = .29f, IncDrumTop = .965f;
        // 倒汽油时提手（右手）离地多高：桶倒斜以后出油口在提手下面 13 cm 左右，要高过炉口
        const float PourGripY = 1.15f;
        // 拉桶候选 A 站的位置：井绳南边 0.74 m、朝北
        const float HaulStand = .74f;
        const float RopeRadius = .009f;

        // ------------------------------------------------------------------ 汽油桶在目录里的点

        /// <summary>汽油桶上两只手用的点（预制体根节点的坐标）：出油口、朝出油口那头（水平）、提手的方向（横跨桶宽）、
        /// 中间提手的中点、左手兜的桶底靠后那条边。</summary>
        struct CanPoints
        {
            public Vector3 size, spout, front, bar, handle, bottom;
        }

        static CanPoints FindCanPoints(Transform root)
        {
            var pts = root.GetComponentsInChildren<MeshFilter>().SelectMany(f => WorldVerts(f.transform))
                .Select(p => root.InverseTransformPoint(p)).ToArray();
            var b = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            var along = b.size.z >= b.size.x ? Vector3.forward : Vector3.right;
            float half = Vector3.Dot(b.size, along) * .5f;
            var top = pts.Where(p => p.y > b.max.y - .06f).ToArray();
            var lean = top.Aggregate(Vector3.zero, (s, p) => s + p) / top.Length - b.center;
            var c = new CanPoints
            {
                size = b.size, front = Vector3.Dot(lean, along) >= 0f ? along : -along,
                bar = along == Vector3.forward ? Vector3.right : Vector3.forward,
            };
            var cap = top.Where(p => Vector3.Dot(p - b.center, c.front) > half * .5f).ToArray();
            c.spout = cap.Aggregate(Vector3.zero, (s, p) => s + p) / cap.Length;
            c.handle = new Vector3(b.center.x, b.max.y - .0075f, b.center.z);
            // 桶底靠后那条边（倒圆角，往里收 5 mm）
            c.bottom = new Vector3(b.center.x, b.min.y, b.center.z) - c.front * half + (Vector3.up + c.front) * .005f;
            return c;
        }

        /// <summary>
        /// SetupAll 里给汽油桶填拿法 7 用的点：拿法是 None（选中时手上是空的，只在倒汽油时拿出来）；
        /// grip 是中间的提手（axis 沿提手、横跨桶宽，哪头朝哪 ExplorerHands 自己挑），tip 是出油口，support 是左手兜的桶底靠后那条边。
        /// </summary>
        static void FillCan(ItemArtCatalog.Entry e)
        {
            if (e.prefab == null) return;
            var go = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(e.prefab));
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var c = FindCanPoints(go.transform);
                e.hold = HoldStyle.None;
                e.grip = new ItemGrip(c.handle, c.bar, Vector3.up, ExplorerHands.CanHandleRadius, 1f);
                e.tip = c.spout;
                e.support = c.bottom;
                Debug.Log($"[Hako Items] 汽油桶：大小 {c.size}，出油口朝 {c.front}，提手沿 {c.bar}，出油口 {c.spout}，提手 {c.handle}，左手兜 {c.bottom}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(go);
            }
        }

        // ------------------------------------------------------------------ 审核图

        [MenuItem("Hako/Art/物品：拿法 7（两只手）的审核图", priority = 63)]
        public static void ReviewTwoHands()
        {
            // 会打开 House_Blockout、改里面东西的状态（不存）：先让人存好手上的场景
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(HoldDir);
            foreach (var f in Directory.GetFiles(HoldDir, "u*.png")) File.Delete(f);
            var rows = new List<Row>();
            var fp = new Row { group = "first", title = "第一人称 拿法 7：倒汽油、拉桶（都是候选 B 的站法；镜头在眼睛上，视角 75°）" };
            ExplorerAnimSetup.BringSources();
            try
            {
                EditorSceneManager.OpenScene(HouseScene, OpenSceneMode.Single);
                var well = Object.FindFirstObjectByType<WellVisual>();
                var inc = Object.FindFirstObjectByType<IncineratorVisual>();
                if (well == null || inc == null) throw new InvalidOperationException("场景里没有 Well_Ido 或 Incinerator_Shokyakuro（先重新生成场景）");
                var (cam, key) = SceneStage();
                PourRows(cam, key, rows, fp, inc);
                HaulRows(cam, key, rows, fp, well);
                rows.Add(fp);
            }
            finally
            {
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                ExplorerAnimSetup.DropSources();
            }
            WriteRows($"{HoldDir}/holds_two.json", rows);
            Debug.Log($"[Hako Items] 拿法 7 审核图 {rows.Count} 行、{rows.Sum(r => r.tiles.Count)} 张在 {HoldDir}（场景没有存盘）");
            // 编辑器里用的时候，把改过状态的场景扔掉重新打开
            if (!Application.isBatchMode) EditorSceneManager.OpenScene(HouseScene, OpenSceneMode.Single);
        }

        /// <summary>和尸骨路线的审核图一样：关雾，加一盏方向光（拍的时候跟着镜头转）和平光。</summary>
        static (Camera cam, Light key) SceneStage()
        {
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.34f, .35f, .38f);
            var key = new GameObject("ReviewKey").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.25f;
            key.color = new Color(1f, .97f, .92f);
            key.shadows = LightShadows.Soft;
            var cam = new GameObject("ReviewCamera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.1f, .11f, .13f, 1f);
            cam.nearClipPlane = .03f;
            cam.farClipPlane = 80f;
            cam.allowHDR = false;
            cam.gameObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
            return (cam, key);
        }

        /// <summary>探索者站在 at、朝 facing（holder 的 +Z），身体摆成 clip 的 t 秒；片段的根运动不挪人。</summary>
        static ExplorerVisual Stand(string who, Vector3 at, Quaternion facing, AnimationClip clip, float t, out Transform holder)
        {
            holder = new GameObject("ReviewStand").transform;
            holder.SetPositionAndRotation(at, facing);
            var v = ExplorerVisual.Spawn(who, holder);
            v.transform.localPosition = Vector3.zero;
            v.transform.localRotation = Quaternion.identity;
            ExplorerAwake?.Invoke(v, null);
            Sample(v, clip, t);
            v.transform.localPosition = Vector3.zero;
            v.transform.localRotation = Quaternion.identity;
            return v;
        }

        static Vector3 Flat(Vector3 d) => new Vector3(d.x, 0f, d.z);

        static void StandLog(string what, Transform obj, Vector3 stand)
        {
            var l = obj.InverseTransformPoint(stand);
            Debug.Log($"[Hako Items] {what}：人站在 {obj.name} 坐标 ({l.x:0.00}, {l.z:0.00})，离中心 {new Vector2(l.x, l.z).magnitude:0.00} m");
        }

        // ------------------------------------------------------------------ 倒汽油（焚烧炉）

        static void PourRows(Camera cam, Light key, List<Row> rows, Row fp, IncineratorVisual inc)
        {
            inc.ResetAll();
            inc.SetWood(true);   // 柴已经放进去了，汽油浇在柴上
            var t = inc.transform;
            var facing = t.rotation * Quaternion.Euler(0f, 180f, 0f);   // 炉子的 +Z 朝站的地方，人朝炉子
            var fwd = facing * Vector3.forward;
            var right = facing * Vector3.right;
            var stand0 = t.TransformPoint(new Vector3(0f, 0f, 1f));     // 审核时的 InteractPoint
            var want = t.TransformPoint(new Vector3(0f, IncDrumTop, IncDrumR - .07f));   // 出油口落在炉口靠人这边、边沿往里 7 cm
            var from = t.TransformPoint(new Vector3(-1.45f, 1.5f, .2f));                  // 从人的右前方看（炉子坐标的 -X 是人的右边）
            const string who = "Kenta";

            // 人站哪：先站在 stand0，右手伸到够得着的地方握提手、桶倒斜 tilt 度，再整个挪到出油口落在 want
            Vector3 Where(AnimationClip clip, float time, float lateral, float tilt)
            {
                var v = Stand(who, stand0, facing, clip, time, out var h);
                var can = new Can();
                var spout = can.Place(ExplorerHands.FarGrip(v, false, h, lateral, PourGripY, .93f), fwd, tilt);
                Object.DestroyImmediate(can.root.gameObject);
                Object.DestroyImmediate(h.gameObject);
                return stand0 + Flat(want - spout);
            }
            void Pose(Row row, string file, string caption, AnimationClip clip, float time, Vector3 stand, float lateral, float tilt, bool first)
            {
                var v = Stand(who, stand, facing, clip, time, out var h);
                if (first) v.SetFirstPerson(true, false);
                var can = new Can();
                var spout = can.Place(ExplorerHands.FarGrip(v, false, h, lateral, PourGripY, .93f), fwd, tilt);
                Reach(file, can.Hands(v, right));
                // 第一人称看炉口远的那边（看出油口的话，桶正挡在眼前，整个画面都是桶）
                if (first) Shot(cam, key, row, file, caption, v.Eyes.position, want + fwd * .3f, 75f, FW, FH);
                else Shot(cam, key, row, file, caption, from, Vector3.Lerp(spout, stand + Vector3.up * 1.15f, .45f), 46f, WW, WH);
                Object.DestroyImmediate(can.root.gameObject);
                Object.DestroyImmediate(h.gameObject);
            }

            // 候选 A：Farm_Watering（浇水：身子前倾，右手左右扫）。提手跟着右手左右扫，出油口在炉口里来回浇在柴上
            {
                var clip = Take("UAL2", "Farm_Watering");
                float[] times = { .76f, 1.14f, 1.52f, 1.9f, 2.28f };
                var xs = times.Select(tm =>
                {
                    var v = Stand(who, stand0, facing, clip, tm, out var h);
                    float x = h.InverseTransformPoint(v.RightHand.position).x;
                    Object.DestroyImmediate(h.gameObject);
                    return x;
                }).ToArray();
                float Lat(int i) => Mathf.Lerp(-.02f, .14f, Mathf.InverseLerp(xs.Min(), xs.Max(), xs[i]));
                var stand = Where(clip, times[2], Lat(2), 70f);
                StandLog("倒汽油候选 A", t, stand);
                var row = new Row { group = "third", title = "拿法 7 倒汽油（健太）— 候选 A：Farm_Watering（浇水的动作：身子前倾，右手左右扫），桶跟着扫；右手握提手、左手托桶底，都用 IK" };
                for (int i = 0; i < times.Length; i++)
                    Pose(row, $"u07_pourA_{i}", Sec(times[i]), clip, times[i], stand, Lat(i), 70f, false);
                rows.Add(row);
            }

            // 候选 B：Idle_Rail_Loop（身子前倾不动），桶一点点倒斜（程序动）
            var rail = Take("UAL2", "Idle_Rail_Loop");
            var standB = Where(rail, 0f, .06f, 70f);
            StandLog("倒汽油候选 B", t, standB);
            {
                var row = new Row { group = "third", title = "拿法 7 倒汽油（健太）— 候选 B：Idle_Rail_Loop（身子前倾不动），桶一点点倒斜（程序动）；右手握提手、左手托桶底" };
                float[] tilts = { 50f, 70f, 90f };
                for (int i = 0; i < tilts.Length; i++)
                    Pose(row, $"u07_pourB_{i}", $"桶倾 {tilts[i]:0}°", rail, 0f, standB, .06f, tilts[i], false);
                rows.Add(row);
            }

            // 第一人称：镜头在眼睛上，看着出油口下面
            float[] fpTilts = { 60f, 90f };
            for (int i = 0; i < fpTilts.Length; i++)
                Pose(fp, $"u07_fp_pour_{i}", $"倒汽油：桶倾 {fpTilts[i]:0}°", rail, 0f, standB, .06f, fpTilts[i], true);
        }

        // ------------------------------------------------------------------ 拉桶（井）

        static void HaulRows(Camera cam, Light key, List<Row> rows, Row fp, WellVisual well)
        {
            well.SetInstalled(WellPart.Pulley, true);
            well.SetInstalled(WellPart.Rope, true);
            well.SetInstalled(WellPart.Bucket, true);
            well.Remains = WellRemains.InWell;
            well.SalvageProgress = .85f;    // 快提上来了：桶上压着尸骨布包
            var w = well.transform;
            var drop = w.Find("Part_RopeDrop");
            if (drop == null) throw new InvalidOperationException("Well_Ido 下面没有 Part_RopeDrop");
            var rope = w.InverseTransformPoint(drop.position);            // 绳子从轮子东边垂进井里的那一点（井的坐标）

            // 候选 A：站在井绳南边、朝北，弯腰探过井沿，直接把垂进井里的绳子往上拔
            {
                var facing = w.rotation;
                var stand = w.TransformPoint(new Vector3(rope.x, 0f, rope.z - HaulStand));
                var right = facing * Vector3.right;
                Vector3 Rope(float y) => w.TransformPoint(new Vector3(rope.x, y, rope.z));
                // 从人的右边稍微靠前看（避开井架东边的柱子）
                Vector3 from = w.TransformPoint(new Vector3(1.65f, 1.7f, -.25f)), at = w.TransformPoint(new Vector3(rope.x - .05f, .9f, -.38f));
                var clip = Take("UAL2", "Farm_Harvest");
                float[] times = { .45f, .75f, 1f, 1.3f, 1.65f };
                StandLog("拉桶候选 A", w, stand);
                var row = new Row { group = "third", title = "拿法 7 拉桶（美穂）— 候选 A：Farm_Harvest（弯腰探过井沿，直接把垂进井里的绳子往上拔，循环）；两只手用 IK 握在绳子上，高低跟着片段里的手" };
                for (int i = 0; i < times.Length; i++)
                {
                    var v = Stand("Miho", stand, facing, clip, times[i], out var h);
                    float yr = Mathf.Clamp(v.RightHand.position.y - stand.y + .42f, .8f, 1.3f);
                    float yl = Mathf.Clamp(v.LeftHand.position.y - stand.y + .42f, .9f, 1.4f);
                    Reach($"u07_haulA_{i}", (
                        ExplorerHands.GripBar(v, false, Rope(yr), Vector3.up, RopeRadius, right, right - Vector3.up * .5f),
                        ExplorerHands.GripBar(v, true, Rope(yl), Vector3.up, RopeRadius, -right, -right - Vector3.up * .5f)));
                    Shot(cam, key, row, $"u07_haulA_{i}", Sec(times[i]), from, at, 46f, WW, WH);
                    Object.DestroyImmediate(h.gameObject);
                }
                rows.Add(row);
            }

            // 候选 B：站在西边柱子旁，拉滑轮另一头的绳子（柱子上的绳结斜着上到轮子西边那一段），两只手一上一下往下倒。
            // 那一段绳子和 HouseBlockoutGenerator.RemainsRoute 里一样：绳结 (-0.65, 0.95, 0.03) → 中间垂 3 cm → 轮子西边
            {
                var tie = new Vector3(-.65f, .95f, .03f);
                var wheelW = rope - new Vector3(.136f, 0f, 0f);              // 轮子半径 0.068：东边垂下去、西边上来
                var mid = Vector3.Lerp(tie, wheelW, .5f) + Vector3.down * .03f;
                Vector3 Run(float x)
                {
                    var (a, b) = x <= mid.x ? (tie, mid) : (mid, wheelW);
                    return w.TransformPoint(Vector3.Lerp(a, b, Mathf.InverseLerp(a.x, b.x, x)));
                }
                var bar = w.TransformDirection((wheelW - tie).normalized);
                // 柱子南边、腿贴着井沿；握在绳结往上那一段（再往上就伸到井口上面，胳膊得伸直才够得着）
                var stand = w.TransformPoint(new Vector3(-.62f, 0f, -.32f));
                var facing = Quaternion.LookRotation(Flat(Run(-.5f) - stand));
                var right = facing * Vector3.right;
                (float, float) Hands(ExplorerVisual v, float xr, float xl) => (
                    ExplorerHands.GripBar(v, false, Run(xr), bar, RopeRadius, Vector3.up, right - Vector3.up * .6f),
                    ExplorerHands.GripBar(v, true, Run(xl), bar, RopeRadius, Vector3.up, -right - Vector3.up * .6f));
                // 一上一下（不交叉）：两只手抓着往下拉，右手松开往上换，左手再挪上去……
                (float xr, float xl, string cap)[] steps =
                {
                    (-.4f, -.54f, "两只手抓着绳子"), (-.48f, -.6f, "一起往下拉"), (-.38f, -.6f, "右手松开往上换"),
                };
                var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(ExplorerAnimSetup.ClipPath("Idle"));   // 控制器里站着的待机（2026-12-01 起是放松的 C2）
                Vector3 from = w.TransformPoint(new Vector3(.75f, 1.55f, -1.6f)), at = w.TransformPoint(new Vector3(-.42f, 1f, -.2f));
                StandLog("拉桶候选 B", w, stand);
                var row = new Row { group = "third", title = "拿法 7 拉桶（美穂）— 候选 B：站在西边柱子旁，拉滑轮另一头的绳子（真用滑轮的拉法），两只手一上一下往下倒（程序动）；身体是站着的待机（控制器的 Explorer_Idle，2026-12-01 起是放松的 C2）" };
                for (int i = 0; i < steps.Length; i++)
                {
                    var v = Stand("Miho", stand, facing, idle, 0f, out var h);
                    Reach($"u07_haulB_{i}", Hands(v, steps[i].xr, steps[i].xl));
                    Shot(cam, key, row, $"u07_haulB_{i}", steps[i].cap, from, at, 46f, WW, WH);
                    Object.DestroyImmediate(h.gameObject);
                }
                rows.Add(row);

                // 第一人称：看着两只手中间的绳子
                for (int i = 0; i < 2; i++)
                {
                    var v = Stand("Miho", stand, facing, idle, 0f, out var h);
                    v.SetFirstPerson(true, false);
                    var s = steps[i];
                    Reach($"u07_fp_haul_{i}", Hands(v, s.xr, s.xl));
                    Shot(cam, key, fp, $"u07_fp_haul_{i}", "拉桶：" + s.cap, v.Eyes.position,
                        Vector3.Lerp(Run(s.xr), Run(s.xl), .5f) + Vector3.down * .05f, 75f, FW, FH);
                    Object.DestroyImmediate(h.gameObject);
                }
            }
        }

        static void Reach(string tile, (float right, float left) miss)
        {
            if (miss.right > .01f || miss.left > .01f)
                Debug.LogWarning($"[Hako Items] {tile}：手够不着，右手差 {miss.right:0.000} m，左手差 {miss.left:0.000} m");
            else Debug.Log($"[Hako Items] {tile}：两只手都够得着");
        }

        /// <summary>审核图里临时摆的汽油桶：直接摆 FBX（保留导入时的旋转，和物品预制体一样），只贴颜色贴图，不存预制体。</summary>
        sealed class Can
        {
            public readonly Transform root;
            readonly CanPoints c;

            public Can()
            {
                var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{CanModel}.fbx");
                if (fbx == null) throw new InvalidOperationException($"缺少 {ModelDir}/{CanModel}.fbx");
                root = new GameObject(CanModel + " (审核用)").transform;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root);
                inst.transform.localPosition = Vector3.zero;
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/Gasoline/T_Gasoline_Base.png"));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Metallic", .5f);
                mat.SetFloat("_Smoothness", .4f);
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                    r.sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                c = FindCanPoints(root);
            }

            /// <summary>桶摆成提手的中点在 grip，出油口那头朝 fwd（水平）往下倾 tilt 度。返回出油口在哪（世界坐标）。</summary>
            public Vector3 Place(Vector3 grip, Vector3 fwd, float tilt)
            {
                var level = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(c.front, Vector3.up));
                var rot = Quaternion.AngleAxis(tilt, Vector3.Cross(Vector3.up, fwd)) * level;
                root.SetPositionAndRotation(grip - rot * c.handle, rot);
                return root.TransformPoint(c.spout);
            }

            /// <summary>右手握中间的提手（横跨桶宽），左手兜桶底靠后那条边。返回两只手各差多少够不着。</summary>
            public (float right, float left) Hands(ExplorerVisual v, Vector3 right)
            {
                float r = ExplorerHands.GripBar(v, false, root.TransformPoint(c.handle), root.TransformDirection(c.bar),
                    ExplorerHands.CanHandleRadius, Vector3.up + right * .3f, right - Vector3.up * .6f);
                float l = ExplorerHands.PalmOn(v, true, root.TransformPoint(c.bottom), root.TransformDirection((Vector3.down - c.front).normalized),
                    right, -right - Vector3.up * .6f, 1f, 50f);
                return (r, l);
            }
        }
    }
}
