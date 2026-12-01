using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 拿法 7（两只手：倒汽油、拉桶）接进游戏以后的验证图：生成好的场景里，人站在焚烧炉、井的触发点（InteractPoint）上，
    /// 用游戏里真的那一套（<see cref="ExplorerHands.Pour"/> / <see cref="ExplorerHands.Haul"/>、控制器的 Hands_Pour、
    /// 目录里汽油桶的点、井的绳子），像游戏那样每秒 30 帧推。
    /// <list type="bullet">
    /// <item>第一人称的镜头跟着 <see cref="ExplorerHands.ActionOffset"/> 挪到动作站点（游戏该这么接，README 里写了）。</item>
    /// <item>拉桶时推 <see cref="WellVisual.SalvageProgress"/> = 时刻 ÷ 10 秒（打捞读条 10 秒）。</item>
    /// <item>图块写到 Source~/Items/review_hold/（w 开头），holds_two_check.json 写行和说明，再用 Python 拼成图。
    ///   和审核图一样临时关了雾、加了灯，场景不存盘。</item>
    /// <item>批处理 TwoHandsBuildAndCheck：物品目录（汽油桶进目录）→ 探索者控制器（加 Hands_Pour，要临时导入动作包，几分钟）
    ///   → 场景补丁（井的碰撞体、两个站点）→ 拍图。只拍图用 CheckTwoHands。</item>
    /// </list>
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const float SalvageSeconds = 10f;   // 打捞读条（返工文档定的 10 秒）
        // 倒汽油的对照：出油口往右前方偏这么多度，和游戏里的（ExplorerHands.pourYaw）一起拍。想比别的角度时往这里加
        // （2026-11-30 比过 45°，定了 25°）
        static readonly float[] PourYawAlts = { };

        /// <summary>批处理：物品目录 → 探索者控制器 → 井和焚烧炉的站点补丁 → 拍拿法 7 的验证图。</summary>
        public static void TwoHandsBuildAndCheck()
        {
            SetupAll();
            ExplorerAnimSetup.Build();
            HouseBlockoutGenerator.PatchTwoHandStands();
            CheckTwoHands();
        }

        /// <summary>批处理：只重填汽油桶在目录里的点（<see cref="FillCan"/>，不重做别的物品），再拍拿法 7 的验证图。</summary>
        public static void TwoHandsCanCheck()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemArtCatalog>(CatalogPath);
            var e = catalog != null ? catalog.Find(CanModel) : null;
            if (e == null) throw new InvalidOperationException("物品目录里没有 " + CanModel + "（先跑 SetupAll）");
            FillCan(e);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            CheckTwoHands();
        }

        [MenuItem("Hako/Art/物品：拿法 7（两只手）的验证图", priority = 64)]
        public static void CheckTwoHands()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(HoldDir);
            foreach (var f in Directory.GetFiles(HoldDir, "w*.png")) File.Delete(f);
            if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            EditorSceneManager.OpenScene(HouseScene, OpenSceneMode.Single);
            var well = Object.FindFirstObjectByType<WellVisual>();
            var inc = Object.FindFirstObjectByType<IncineratorVisual>();
            if (well == null || inc == null) throw new InvalidOperationException("场景里没有 Well_Ido 或 Incinerator_Shokyakuro（先重新生成场景）");
            if (inc.ActionStand == null || well.ActionStand == null) throw new InvalidOperationException("井或焚烧炉没有站点（先跑场景补丁 2b）");
            var rows = new List<Row>();
            var fp = new Row { group = "first", title = "自己看到的（镜头 75°，跟着 ActionOffset 挪到动作站点）：倒汽油桶放低、露出炉口；拉桶看着两只手" };
            var (cam, key) = SceneStage();
            PourCheck(cam, key, rows, fp, inc);
            HaulCheck(cam, key, rows, fp, well);
            rows.Add(fp);
            WriteRows($"{HoldDir}/holds_two_check.json", rows);
            Debug.Log($"[Hako Items] 拿法 7 验证图 {rows.Count} 行、{rows.Sum(r => r.tiles.Count)} 张在 {HoldDir}（场景没有存盘）");
            if (!Application.isBatchMode) EditorSceneManager.OpenScene(HouseScene, OpenSceneMode.Single);
        }

        /// <summary>
        /// 和 Perform 一样一帧一帧演，只是人站在 at、朝 yaw，手上什么都不拿，站着不动。每帧开头调 before(时刻)（推井的读条），
        /// ApplyPose 之后、Place 之前调 posed(时刻)（量片段里的手），Place 之后调 placed(时刻)。
        /// 第一人称的镜头跟着 ActionOffset 挪（游戏该这么接）；抬头 pitch 度（负的是低头）。
        /// </summary>
        static Puppet Act(string who, bool firstPerson, Vector3 at, Quaternion yaw, float pitch, float until,
            (float at, Action<ExplorerHands> act)[] cues, Action<float> before = null, Action<Puppet, float> posed = null,
            Action<Puppet, float> placed = null)
        {
            var p = new Puppet { player = new GameObject("Player_" + who).transform };
            p.player.SetPositionAndRotation(at, yaw);
            var eye = new Vector3(0f, ExplorerVisual.CameraHeight, 0f);
            if (firstPerson)
            {
                p.lens = new GameObject("Lens").transform;
                p.lens.SetParent(p.player, false);
                p.lens.localPosition = eye;
                p.lens.localRotation = Quaternion.Euler(-pitch, 0f, 0f);
                p.view = new GameObject("First-person view").transform;
                p.view.SetPositionAndRotation(p.lens.position, p.lens.rotation);
                p.v = ExplorerVisual.Spawn(who, p.view);
                p.v.SetFirstPerson(true, false);
            }
            else p.v = ExplorerVisual.Spawn(who, p.player);
            ExplorerAwake?.Invoke(p.v, null);
            p.h = ExplorerHands.For(p.v);
            p.h.View = p.view;
            p.v.Animator.Update(0f);
            var ordered = cues.OrderBy(c => c.at).ToArray();
            int steps = Mathf.Max(1, Mathf.RoundToInt(until / CheckStep)), next = 0;
            for (int i = 0; i < steps; i++)
            {
                float t = i * CheckStep;
                before?.Invoke(t);
                while (next < ordered.Length && ordered[next].at <= t + 1e-4f) ordered[next++].act(p.h);
                p.v.Animate(Vector3.zero, false, true, p.view == null ? pitch : 0f, CheckStep);
                p.h.Tick(CheckStep);
                p.v.Animator.Update(CheckStep);
                p.v.ApplyPose();
                if (p.view != null)
                {
                    p.lens.position = p.player.TransformPoint(eye) + p.h.ActionOffset;   // 镜头跟着挪到动作站点
                    p.view.SetPositionAndRotation(p.lens.position, p.lens.rotation);
                    p.v.transform.position += p.lens.position - p.v.Eyes.position;
                }
                posed?.Invoke(p, t);
                p.h.Place();
                placed?.Invoke(p, t);
            }
            return p;
        }

        static void Miss(string tile, ExplorerHands h) => Reach(tile, (h.TwoHandsMiss.x, h.TwoHandsMiss.y));

        static Transform CanOf(Puppet p) => p.v.transform.Find(CanModel);

        // ------------------------------------------------------------------ 倒汽油

        static void PourCheck(Camera cam, Light key, List<Row> rows, Row fp, IncineratorVisual inc)
        {
            inc.ResetAll();
            inc.SetWood(true);   // 柴已经放进去了，汽油浇在柴上
            var t = inc.transform;
            var ip = inc.InteractPoint;
            var yaw = Quaternion.LookRotation(Flat(ip.forward));
            var entry = ItemArtCatalog.Load()?.Find(CanModel);
            if (entry == null) throw new InvalidOperationException("物品目录里没有 " + CanModel + "（先跑 SetupAll）");
            var cues = Cues((0f, h =>
            {
                if (!h.Pour(inc)) Debug.LogError("[Hako Items] Pour 没开始（目录里没有汽油桶，或者炉子没有站点）");
            }));
            const string who = "Kenta";

            float len = 0f;
            {
                var p0 = Act(who, false, ip.position, yaw, 0f, CheckStep, cues);
                len = p0.h.PourSeconds;
                p0.Remove();
            }
            // 出油口往右前方偏多少度：游戏里的（ExplorerHands.pourYaw）和对照的（PourYawAlts）各拍一遍，用反射换，拍完换回来
            var yawField = typeof(ExplorerHands).GetField("pourYaw", BindingFlags.NonPublic | BindingFlags.Static);
            if (yawField == null && PourYawAlts.Length > 0) Debug.LogWarning("[Hako Items] ExplorerHands 里没有 pourYaw，对照不拍");
            float yaw0 = yawField != null ? (float)yawField.GetValue(null) : 0f;
            try
            {
                foreach (float pourYaw in yawField != null ? new[] { yaw0 }.Concat(PourYawAlts) : new[] { yaw0 })
                {
                    yawField?.SetValue(null, pourYaw);
                    bool main = Mathf.Approximately(pourYaw, yaw0);
                    PourTakes(cam, key, rows, inc, entry, cues, who, yaw, len, pourYaw, main ? "" : $"y{pourYaw:0}_", main);
                }
            }
            finally
            {
                yawField?.SetValue(null, yaw0);
            }

            // 第一人称：低头 35° 看着炉口
            foreach (float tm in new[] { 1f, 2.2f })
            {
                var p = Act(who, true, ip.position, yaw, -35f, tm, cues);
                Miss($"w07_fp_pour_{tm:0.0}", p.h);
                Shot(cam, key, fp, $"w07_fp_pour_{Mathf.RoundToInt(tm * 10):00}", "倒汽油 " + Sec(tm), p.lens.position,
                    p.lens.position + p.lens.forward, GameFov, FW, FH);
                p.Remove();
            }
        }

        // 倒汽油的第三人称一遍：整段演一遍、每帧量（片段里的右手横着在哪、出油口在炉子坐标里的哪、两只手够不够得着、手腕弯多少），
        // 再拍 6 张；main 的那遍再从人的左前方拍 2 张看左手
        static void PourTakes(Camera cam, Light key, List<Row> rows, IncineratorVisual inc, ItemArtCatalog.Entry entry,
            (float at, Action<ExplorerHands> act)[] cues, string who, Quaternion yaw, float len, float pourYaw, string tag, bool main)
        {
            var t = inc.transform;
            var ip = inc.InteractPoint;
            var xs = new List<(float t, float x)>();
            float rMax = 0f, yMin = float.MaxValue, missMax = 0f, clipBend = 0f;
            var bendMax = Vector2.zero;
            var bendAt = Vector2.zero;
            var p1 = Act(who, false, ip.position, yaw, 0f, len + .6f, cues,   // 放完再淡出 0.2 秒、挪回 0.3 秒
                posed: (p, tm) =>
                {
                    xs.Add((tm, p.v.transform.InverseTransformPoint(p.v.RightHand.position).x));
                    clipBend = Mathf.Max(clipBend, p.h.HandBends().x);   // 片段自己的右手腕
                },
                placed: (p, tm) =>
                {
                    var b = p.h.HandBends();
                    if (b.x > bendMax.x) { bendMax.x = b.x; bendAt.x = tm; }
                    if (b.y > bendMax.y) { bendMax.y = b.y; bendAt.y = tm; }
                    var can = CanOf(p);
                    if (can == null || tm < len * .22f || tm > len * .78f) return;   // 提到位以后、放下之前
                    var s = t.InverseTransformPoint(can.TransformPoint(entry.tip));
                    rMax = Mathf.Max(rMax, new Vector2(s.x, s.z).magnitude);
                    yMin = Mathf.Min(yMin, s.y);
                    missMax = Mathf.Max(missMax, p.h.TwoHandsMiss.x, p.h.TwoHandsMiss.y);
                });
            bool ended = !p1.h.TwoHanded && CanOf(p1) == null;
            p1.Remove();
            var lifted = xs.Where(a => a.t >= len * .18f && a.t <= len * .82f).Select(a => a.x).ToArray();
            var sb = new StringBuilder($"[Hako Items] 倒汽油（出油口往右前方偏 {pourYaw:0}°）：片段 {Sec(len)}，" +
                                       $"放完{(ended ? "自己结束了（桶收起来、人挪回原地）" : "还没结束（不对）")}");
            if (lifted.Length > 0)
                sb.Append($"\n  片段里右手横着（人的坐标 x）：提起来时 {lifted.Min():0.000} … {lifted.Max():0.000} m（ExplorerHands.PourHandXMin/Max 要对上）");
            sb.Append($"\n  出油口（炉子坐标）：离中心最远 {rMax:0.000} m（炉口半径 {IncDrumR}），最低 {yMin:0.000} m（炉口 {IncDrumTop} m 高）");
            sb.Append($"\n  两只手最多差 {missMax:0.000} m 够不着");
            sb.Append($"\n  手腕最多弯（小臂和手指的夹角）：右 {bendMax.x:0}°（{Sec(bendAt.x)}），左 {bendMax.y:0}°（{Sec(bendAt.y)}）；" +
                      $"片段自己的右手腕最多 {clipBend:0}°");
            foreach (float tm in new[] { .5f, 1f, 1.6f, 2.2f, 2.8f, 3.4f })
            {
                var near = xs.OrderBy(a => Mathf.Abs(a.t - tm)).FirstOrDefault();
                sb.Append($"\n  {Sec(tm)}：右手 x {near.x:0.000}");
            }
            Debug.Log(sb.ToString());

            // 第三人称：从人的右前方看（炉子坐标的 -X 是人的右边）
            var from = t.TransformPoint(new Vector3(-1.45f, 1.5f, .2f));
            var at = t.TransformPoint(new Vector3(-.04f, 1f, .4f));
            var row = new Row
            {
                group = "third",
                title = main
                    ? $"倒汽油（健太）：Farm_Watering 整段 {Sec(len)}，右手照片段的手腕弯度、IK 挪到炉口上方左右扫，拳头绕小臂转到提手横在拳里；" +
                      $"桶挂在提手下面往前倾，出油口朝右前方 {pourYaw:0}°；左手兜桶底靠后那条边；放完自己结束"
                    : $"对照：出油口朝右前方 {pourYaw:0}°，别的一样",
            };
            foreach (float tm in new[] { .5f, 1f, 1.6f, 2.2f, 2.8f, 3.4f })
            {
                string file = $"w07_pour_{tag}{Mathf.RoundToInt(tm * 10):00}";
                var p = Act(who, false, ip.position, yaw, 0f, tm, cues);
                Miss(file, p.h);
                var b = p.h.HandBends();
                var can = CanOf(p);
                var s = can != null ? t.InverseTransformPoint(can.TransformPoint(entry.tip)) : Vector3.zero;
                Debug.Log($"[Hako Items] {file}：手腕弯 右 {b.x:0}° 左 {b.y:0}°；出油口（炉子坐标）离中心 " +
                          $"{new Vector2(s.x, s.z).magnitude:0.000} m、高 {s.y:0.000} m");
                Shot(cam, key, row, file, Sec(tm), from, at, 46f, WW, WH);
                p.Remove();
            }
            rows.Add(row);
            if (!main) return;

            // 从人的左前方看左手（炉子坐标的 +X 是人的左边）
            var side = new Row { group = "third", title = "同上，从人的左前方看：左手兜着桶底靠后那条边" };
            Vector3 from2 = t.TransformPoint(new Vector3(1.2f, 1.5f, .2f)), at2 = t.TransformPoint(new Vector3(.12f, 1f, .45f));
            foreach (float tm in new[] { 1.6f, 2.2f })
            {
                string file = $"w07_pour_left_{Mathf.RoundToInt(tm * 10):00}";
                var p = Act(who, false, ip.position, yaw, 0f, tm, cues);
                Shot(cam, key, side, file, Sec(tm), from2, at2, 46f, WW, WH);
                p.Remove();
            }
            rows.Add(side);
        }

        // ------------------------------------------------------------------ 拉桶

        static void HaulCheck(Camera cam, Light key, List<Row> rows, Row fp, WellVisual well)
        {
            well.SetInstalled(WellPart.Pulley, true);
            well.SetInstalled(WellPart.Rope, true);
            well.SetInstalled(WellPart.Bucket, true);
            well.Remains = WellRemains.InWell;
            well.SalvageProgress = 0f;
            var w = well.transform;
            var ip = well.InteractPoint;
            var stand = well.ActionStand;
            var cues = Cues((0f, h =>
            {
                if (!h.Haul(well)) Debug.LogError("[Hako Items] Haul 没开始（井没有站点）");
            }));
            void Salvage(float tm) => well.SalvageProgress = tm / SalvageSeconds;
            const string who = "Miho";
            var slide = Flat(stand.position - ip.position).magnitude;
            Debug.Log($"[Hako Items] 拉桶：触发点 → 动作站点 {slide:0.000} m；桶放到底 {well.DropMetres:0.00} m，" +
                      $"一下拉 0.35 m（来回 {Mathf.Max(1, Mathf.RoundToInt(well.DropMetres / .35f))} 下）");

            // 整段演一遍（读条 0 → 1），每帧量两只手够不够得着
            {
                float missMax = 0f, missAt = 0f;
                var bendMax = Vector2.zero;
                var p = Act(who, false, ip.position, Quaternion.LookRotation(Flat(ip.forward)), 0f, SalvageSeconds, cues, Salvage,
                    placed: (q, tm) =>
                    {
                        if (tm < .35f) return;   // 挪到站点、手握上去之前不算
                        float m = Mathf.Max(q.h.TwoHandsMiss.x, q.h.TwoHandsMiss.y);
                        if (m > missMax) { missMax = m; missAt = tm; }
                        bendMax = Vector2.Max(bendMax, q.h.HandBends());
                    });
                Debug.Log($"[Hako Items] 拉桶：整段读条里两只手最多差 {missMax:0.000} m 够不着（{Sec(missAt)}）；" +
                          $"手腕最多弯 右 {bendMax.x:0}° 左 {bendMax.y:0}°");
                p.h.EndTwoHands();
                p.Remove();
            }

            // 第三人称：从人的右后方看（审核图候选 B 的角度）
            Vector3 from = w.TransformPoint(new Vector3(.75f, 1.55f, -1.6f)), at = w.TransformPoint(new Vector3(-.42f, 1f, -.2f));
            var row = new Row { group = "third", title = "拉桶（美穂）：从触发点挪到西边柱子旁（0.3 秒），两只手一上一下倒绳子，跟着桶走：放下去时往上送，在水里不动，提上来时往下拉" };
            (float tm, string cap)[] shots =
            {
                (.15f, "0.15 s 挪到站点"), (1f, "读条 10%：往下送绳子"), (4.5f, "45%：桶在水里"),
                (6f, "60%：往上拉"), (6.8f, "68%：右手换上去"), (7.6f, "76%：左手换上去"),
            };
            foreach (var s in shots)
            {
                var p = Act(who, false, ip.position, Quaternion.LookRotation(Flat(ip.forward)), 0f, s.tm, cues, Salvage);
                Miss($"w07_haul_{s.tm:0.00}", p.h);
                var b = p.h.HandBends();
                Debug.Log($"[Hako Items] w07_haul_{s.tm:0.00}：手腕弯 右 {b.x:0}° 左 {b.y:0}°");
                Shot(cam, key, row, $"w07_haul_{Mathf.RoundToInt(s.tm * 100):000}", s.cap, from, at, 46f, WW, WH);
                p.Remove();
            }
            rows.Add(row);

            // 第一人称：转过去看着绳子（朝动作站点的方向），低头 38°
            foreach (var s in new[] { (tm: 6f, cap: "拉桶 60%：往上拉"), (tm: 7f, cap: "拉桶 70%：右手换上去") })
            {
                var p = Act(who, true, ip.position, Quaternion.LookRotation(Flat(stand.forward)), -38f, s.tm, cues, Salvage);
                Miss($"w07_fp_haul_{s.tm:0.0}", p.h);
                Shot(cam, key, fp, $"w07_fp_haul_{Mathf.RoundToInt(s.tm * 10):00}", s.cap, p.lens.position,
                    p.lens.position + p.lens.forward, GameFov, FW, FH);
                p.Remove();
            }
            well.SalvageProgress = 0f;
        }
    }
}
