using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Grip = HakoOnna.Art.ItemGrip;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 日记、撕下的日历页、井的信拿在手上（用户 2026-12-03：“日记的话，也要做一个手持视角”）。拿法 4 举到眼前：
    /// 平时在画面右下拿着、正面朝自己；按 R 读的时候举到眼前（读完就从包里没了，NetworkPlayer.Hands.cs 让它在手上多留一会儿）。
    /// <list type="bullet">
    /// <item>握点（2026-12-03 第四版，用户“重做右手物品的拿法 日记”“不要穿模”）：从下面托着捏住，像单手拿书。纸贴在四指的手心那一面、
    ///   拇指压在正面，小臂从画面下方偏右伸上来；翻开的本子捏在书脊下端，别的捏在下边偏右。目录里 grip.sheet 大于 0，
    ///   手指由 ExplorerVisual.PinchHand 摆（四指弯到贴上背面为止，拇指压到正面为止，小臂分走六成手腕的拧转）。
    ///   前三版：捏下边中间（手挡在纸前）、握右边（用户：太奇怪）、握拳托下边（拇指和指尖穿过纸）。</item>
    /// <item>Flip：模型里字的上边在长边的哪一头（true：在 -长边 那头）。</item>
    /// <item>第一人称的姿势按纸的中心摆：正面朝镜头，上边朝上、往外仰 tilt 度。举起来读：纸在正前方，
    ///   离眼睛按纸的高度定（游戏的镜头 75°，纸占画面高的 45–70%），下边留出手的位置。</item>
    /// <item>审核图每张都查穿模（<see cref="PaperClips"/>：手的网格的边对纸做线段检测），日志里“穿模 …：0”才算过。</item>
    /// <item>日记本按 R 读的时候手上换成翻开的本子（<see cref="NotebookOpenModel"/>，目录里日记本的 readAs，ExplorerHands 换），
    ///   翻开的本子也按这里的规则捏（书脊下端）。用户 2026-12-03 点头，已接进游戏（<see cref="NotebookOpenInGame"/>）。</item>
    /// </list>
    /// 审核图：-executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.SetupAndReviewPapers（Source~/Items/review_hold/f10_*.png）。
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string NotebookModel = "Item_Diary_Notebook";
        const string NotebookOpenModel = "Item_Diary_NotebookOpen";

        /// <summary>翻开的日记本接进游戏（日记本的 readAs）。用户 2026-12-03 看过审核图点头（“Approve, hook it in”）。</summary>
        const bool NotebookOpenInGame = true;

        /// <summary>纸类物品：字的上边是不是在长边的负方向那头。</summary>
        static readonly Dictionary<string, bool> PaperFlip = new Dictionary<string, bool>
        {
            [NotebookModel] = false,
            ["Item_Diary_Calendar"] = false,
            ["Item_Diary_Letter"] = false,
            [NotebookOpenModel] = false,
        };

        // 拿着：纸的中心在画面右下，往外仰 30°；举起来读：纸在正前方，往外仰 12°
        const float PaperCarryX = .16f, PaperCarryY = -.07f, PaperCarryZ = .42f, PaperCarryTilt = 30f;
        const float PaperRaisedX = -.01f, PaperRaisedY = .0f, PaperRaisedTilt = 12f;
        const float PaperGripRight = .45f;   // 握点在下边、离中间往右（半宽的比例）；翻开的本子是 0（书脊）
        // 第四版（用户 2026-12-03：“不要穿模”）：握拳握不住一张纸，拇指、指尖都会穿过去。改成捏：纸在四指的手心那一面，
        // 四指由 ExplorerVisual.PinchHand 弯到贴上背面（目录里 grip.sheet 大于 0 的走这条）。
        // 第五版（用户同一天：拇指“一点都不符合人体”）：拇指不去凑纸，就是握拳时的拇指；纸的正面摆到拇指指腹正好贴上的地方。
        // 下面几个数是在手的坐标里量的（原点 Hand 骨头，+Z 沿手指、+Y 手背、+X 小指那边；健太的手，五个人的手一样）：
        // 纸从下边往 d = (0, -sin φ, cos φ) 伸出去，正面朝 n = (0, -cos φ, -sin φ)。握拳的拇指整个平贴在 φ = 45°、n·x = -0.0502 这个面上
        // （指尖离面 1.3 mm）；下边在 d·x = 0.10 时拇指盖住纸 45 mm。
        // 纸直接摆在 45° 上，手掌会整个摊开对着镜头（试过，像托盘）。所以拇指整根绕拇指根（ThumbRoot）往手指那边抬
        // ExplorerVisual.PinchThumbSwing 度，纸的面跟着转到 45° - 这个数（28°，手竖起来，镜头里只见拇指和虎口）。
        const float PinchThumbPhi = 45f;
        const float PinchFront = -.0512f;    // 纸的正面：n·x（拇指贴的面再让 1 mm），拇指没抬之前
        const float PinchEdgeThin = .10f, PinchEdgeThick = .125f, PinchThinMax = .011f;   // 纸的下边：d·x，拇指没抬之前；厚的（日历页卷起来的下边）往外放
        static readonly Vector3 ThumbRoot = new Vector3(-.023f, -.015f, .066f);   // ThumbProximal 在手的坐标里
        const float PinchX = -.022f;         // 握点在手上横着的位置（拇指和食指之间）
        const float PinchLean = 10f;         // 手指往纸的左上偏（度）：小臂从右下方来
        const float PinchRadius = .006f;

        static Bounds ItemBounds(Transform root)
        {
            var pts = root.GetComponentsInChildren<MeshFilter>().SelectMany(f => WorldVerts(f.transform)).ToArray();
            var b = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            return b;
        }

        /// <summary>FillHold 里：纸类物品的握点和两个第一人称姿势（root 摆在原点、不转；纸躺着，正面朝上）。</summary>
        static void PaperHold(ItemArtCatalog.Entry e, Transform root, bool flip)
        {
            var pts = root.GetComponentsInChildren<MeshFilter>().SelectMany(f => WorldVerts(f.transform)).ToArray();
            var b = ItemBounds(root);
            var front = Vector3.up;
            // 字的上边：翻开的本子是 +Z（页的上边，书沟顺着 Z）；别的是长边
            var top = e.id == NotebookOpenModel ? Vector3.forward : b.size.z >= b.size.x ? Vector3.forward : Vector3.right;
            if (flip) top = -top;
            var right = Vector3.Cross(front, top);   // 正面朝镜头、上边朝上时在画面右边
            float halfW = Mathf.Abs(Vector3.Dot(b.size, right)) / 2f, height = Mathf.Abs(Vector3.Dot(b.size, top));
            float along = e.id == NotebookOpenModel ? 0f : PaperGripRight * halfW;
            var edge = b.center + right * along - top * (height / 2f);
            // 背面按整件最低的地方算（四指在背面摊得开），正面按握点附近 4 cm 里最高的地方算（拇指压在那儿）
            var near = pts.Where(p => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(edge.x, edge.z)) < .04f).ToArray();
            float lo = b.min.y, hi = near.Length > 0 ? near.Max(p => p.y) : b.max.y;
            edge.y = (lo + hi) / 2f;
            // 手在纸的坐标里：先在纸面里转 PinchLean，再让手指往背面仰 φ（PinchThumbPhi 减拇指抬的度数）
            float phi0 = PinchThumbPhi * Mathf.Deg2Rad, phi = (PinchThumbPhi - ExplorerVisual.PinchThumbSwing) * Mathf.Deg2Rad;
            float lean = PinchLean * Mathf.Deg2Rad;
            Vector3 top2 = top * Mathf.Cos(lean) - right * Mathf.Sin(lean), right2 = right * Mathf.Cos(lean) + top * Mathf.Sin(lean);
            Vector3 hx = -right2, hz = top2 * Mathf.Cos(phi) - front * Mathf.Sin(phi);
            var frame = Frame(-hx, hz, false);
            float sheet = Mathf.Max(hi - lo, .001f);
            // 纸的正面、下边上的握点在手的坐标里：握拳拇指贴的面，跟着拇指绕 ThumbRoot 转过去
            Vector3 n0 = new Vector3(0f, -Mathf.Cos(phi0), -Mathf.Sin(phi0)), d0 = new Vector3(0f, -Mathf.Sin(phi0), Mathf.Cos(phi0));
            Vector3 n = new Vector3(0f, -Mathf.Cos(phi), -Mathf.Sin(phi)), d = new Vector3(0f, -Mathf.Sin(phi), Mathf.Cos(phi));
            float face = PinchFront + Vector3.Dot(n - n0, ThumbRoot);
            float foot = (sheet <= PinchThinMax ? PinchEdgeThin : PinchEdgeThick) + Vector3.Dot(d - d0, ThumbRoot);
            var inHand = n * face + d * foot + new Vector3(PinchX, 0f, 0f);
            var onFront = new Vector3(edge.x, hi, edge.z);
            var g = new Grip(onFront + frame * (ExplorerHands.Fist(PinchRadius) - inHand), -hx, hz, PinchRadius, 1f)
            {
                sheet = sheet,
                sheetPoint = edge,
                sheetNormal = front,
            };
            var centre = b.center;
            e.grip = g;
            e.view = PaperView(g, centre, top, front, new Vector3(PaperCarryX, PaperCarryY, PaperCarryZ), PaperCarryTilt);
            float z = Mathf.Clamp(height * .95f, .30f, .42f);
            // 纸的下边最低到画面下半的 62%，底下留出手的位置
            float y = Mathf.Max(PaperRaisedY, height / 2f - Mathf.Tan(37.5f * Mathf.Deg2Rad) * z * .62f);
            e.viewRaised = PaperView(g, centre, top, front, new Vector3(PaperRaisedX, y, z), PaperRaisedTilt);
            if (e.id == NotebookModel && NotebookOpenInGame) e.readAs = NotebookOpenModel;
        }

        /// <summary>纸在镜头坐标里：中心放到 at，正面（front）朝镜头，上边（top）朝上、往外仰 tilt 度。</summary>
        static ViewPose PaperView(Grip g, Vector3 centre, Vector3 top, Vector3 front, Vector3 at, float tilt)
        {
            float t = tilt * Mathf.Deg2Rad;
            var normal = new Vector3(0f, Mathf.Sin(t), -Mathf.Cos(t));
            var up = new Vector3(0f, Mathf.Cos(t), Mathf.Sin(t));
            var rot = Quaternion.LookRotation(normal, up) * Quaternion.Inverse(Quaternion.LookRotation(front, top));
            return new ViewPose(at + rot * (g.point - centre), rot * g.axis, rot * g.face);
        }

        /// <summary>
        /// 手穿没穿过纸：探索者所有蒙皮网格烘出来，每条边对物品的网格做线段检测（两个方向，背面也算）。
        /// 返回穿过去的边数；where = 这些边主要归哪几根骨头。
        /// </summary>
        static int PaperClips(ExplorerVisual v, Transform item, out string where)
        {
            var cols = new List<MeshCollider>();
            foreach (var f in item.GetComponentsInChildren<MeshFilter>())
            {
                var c = f.gameObject.AddComponent<MeshCollider>();
                c.sharedMesh = f.sharedMesh;
                cols.Add(c);
            }
            Physics.SyncTransforms();
            var by = new Dictionary<string, int>();
            int total = 0;
            foreach (var smr in v.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!smr.enabled || smr.sharedMesh == null) continue;
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                var p = baked.vertices.Select(x => m.MultiplyPoint3x4(x)).ToArray();
                var w = smr.sharedMesh.boneWeights;
                var tris = baked.triangles;
                var seen = new HashSet<long>();
                for (int i = 0; i < tris.Length; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = tris[i + k], b = tris[i + (k + 1) % 3];
                        if (!seen.Add(a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a)) continue;
                        if (!Crosses(p[a], p[b], cols) && !Crosses(p[b], p[a], cols)) continue;
                        total++;
                        string bone = w.Length > a ? smr.bones[w[a].boneIndex0].name : smr.name;
                        by[bone] = by.TryGetValue(bone, out int n) ? n + 1 : 1;
                    }
                Object.DestroyImmediate(baked);
            }
            foreach (var c in cols) Object.DestroyImmediate(c);
            where = string.Join("，", by.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Key} {x.Value}"));
            return total;
        }

        static bool Crosses(Vector3 a, Vector3 b, List<MeshCollider> cols)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 1e-6f) return false;
            var ray = new Ray(a, d / len);
            foreach (var c in cols)
                if (c.Raycast(ray, out _, len)) return true;
            return false;
        }

        /// <summary>批处理：配预制体和目录，再拍纸类物品的第一人称审核图（拿着、举起来读）。</summary>
        public static void SetupAndReviewPapers()
        {
            SetupAll();
            ReviewPapers();
        }

        [MenuItem("Hako/Art/物品：日记拿在手上的审核图", priority = 63)]
        public static void ReviewPapers()
        {
            Directory.CreateDirectory(HoldDir);
            foreach (var f in Directory.GetFiles(HoldDir, "f10_*.png")) File.Delete(f);
            var catalog = AssetDatabase.LoadAssetAtPath<ItemArtCatalog>(CatalogPath);
            var (cam, key) = ExplorerSetup.Stage();
            var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(ExplorerAnimSetup.ClipPath("Idle"));
            var row = new Row { group = "first", title = "第一人称 拿法 4：日记、日历页、信（拿着；按 R 举到眼前读；镜头 75°，和游戏一样）" };
            try
            {
                foreach (var model in PaperFlip.Keys.Where(m => m != NotebookOpenModel))
                {
                    var e = catalog.Find(model);
                    if (e == null || e.hold != HoldStyle.HoldUp)
                    {
                        Debug.LogError($"[Hako Items] {model} 不在目录里或没有拿法");
                        continue;
                    }
                    for (int raised = 0; raised < 2; raised++)
                    {
                        // 日记本举起来读：换成翻开的本子（readAs 还没接进游戏时也这样拍，给用户看）
                        var shown = raised == 1 && model == NotebookModel ? catalog.Find(NotebookOpenModel) ?? e : e;
                        var v = Actor("Kenta");
                        Sample(v, idle, 0f);
                        v.SetFirstPerson(true, false);
                        var eye = new Vector3(0f, ExplorerVisual.CameraHeight, v.Eyes.position.z);
                        var item = Prop(shown.id);
                        var pose = raised == 1 ? shown.viewRaised : shown.view;
                        Hold(item, shown.grip, eye + pose.at, pose.axis, pose.face);
                        HandOnto(v, item, shown.grip, false, new Vector3(1f, -1f, -.5f));
                        int clips = PaperClips(v, item, out string where);
                        if (clips > 0) Debug.LogWarning($"[Hako Items] 穿模 {Short(model)}_{raised}：手的网格有 {clips} 条边穿过纸（{where}）");
                        else Debug.Log($"[Hako Items] 穿模 {Short(model)}_{raised}：0");
                        Shot(cam, key, row, $"f10_{Short(model)}_{raised}",
                            Short(model) + (raised == 1 ? (shown != e ? "：举起来读（换成翻开的本子）" : "：举起来读") : "：拿着"),
                            eye, eye + Vector3.forward, 75f, 1280, 720);
                        // 凑近看手：从眼睛看、从纸的背面看（只给自己查穿模，不进审核图）
                        var gp = item.TransformPoint(shown.grip.point);
                        var side = new Row();
                        Shot(cam, key, side, $"f11_{Short(model)}_{raised}_eye", "", eye, gp, 18f, 960, 720);
                        Shot(cam, key, side, $"f11_{Short(model)}_{raised}_back", "", gp + new Vector3(.12f, .06f, .30f), gp, 30f, 960, 720);
                        Shot(cam, key, side, $"f11_{Short(model)}_{raised}_side", "", gp + new Vector3(.30f, .02f, .0f), gp, 30f, 960, 720);
                        Object.DestroyImmediate(item.gameObject);
                        Object.DestroyImmediate(v.gameObject);
                    }
                }
            }
            finally
            {
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            }
            WriteRows($"{HoldDir}/holds_papers.json", new List<Row> { row });
            Debug.Log($"[Hako Items] 日记拿在手上的审核图 {row.tiles.Count} 张在 {HoldDir}");
        }
    }
}
