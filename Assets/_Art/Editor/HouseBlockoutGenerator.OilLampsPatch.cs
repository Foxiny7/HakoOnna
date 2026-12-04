using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 2026-12-03 场景补丁（不重新生成；再跑一次也一样）：加上 <see cref="LampSpecs"/> 里 12 号以后的灯，所有灯的照亮范围改成 <see cref="LampRange"/>。
    /// 场景里有别的会话的补丁和还没提交的改动，整场景重新生成会冲掉，所以灯单独补。原来的 12 盏不挪，只改照亮范围。
    /// <para>挑柱子和生成时一样（PickLampPost），只是补家具时存下的禁区（FillCtx）现在没有，按场景里现有的东西重新算：
    /// 门窗按 DefineOpenings；门扇停靠处 = 场景里每扇门（默认开着）的范围 + 钉死旧门前面；容器正面按场景里的容器；
    /// 交互站位 = 场景里的 InteractPoint / ActionStand；家具不看包围盒，直接查灯的范围里有没有陈设的三角面（<see cref="LampMeshes"/>）。</para>
    /// <para>灯钩、火苗的网格和 00 号灯共用（每盏都一样；原来的灯的这两块存在场景文件里），不往网格资源里加东西。</para>
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.HouseBlockoutGenerator.PatchOilLampsAndShoot -quit
    ///   （补灯、存场景，再按 -hakoShadowSets 拍 ArtSnapshot 的审图截图）。
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        /// <summary>补丁里加的第一盏灯（之前的 12 盏是整场景生成时摆的）。</summary>
        const int FirstPatchedLamp = 12;

        sealed class LampMesh
        {
            public string name;
            public Bounds box;
            public MeshFilter filter;   // null = 只有包围盒（蒙皮网格）
            public Vector3[] tris;      // 世界坐标，每 3 个一个三角形；第一次用到时才算
            public int[] sub;           // 每个三角形属于第几个子网格（记录里写材质用）
            public Material[] mats;
        }

        /// <summary>补丁时查灯的范围里有没有陈设用的网格；null = 整场景生成（家具看 FillCtx）。</summary>
        static List<LampMesh> LampMeshes;

        [MenuItem("Hako/Art/2d 场景补丁：新加的 8 盏廊灯、照亮范围 8 m", priority = 24)]
        public static void PatchOilLamps()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PatchOilLampsInSceneFile();
        }

        /// <summary>命令行用：失败时抛异常，让 Unity 以非 0 退出；补好以后拍审图（ArtSnapshot.ShootShadowCheck 的参数）。</summary>
        public static void PatchOilLampsAndShoot()
        {
            if (!PatchOilLampsInSceneFile()) throw new System.Exception("[Hako Art] 廊灯补丁失败，场景没存（看上面的错误）");
            ArtSnapshot.ShootShadowCheck();
        }

        static bool PatchOilLampsInSceneFile()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "House_Blockout")?.transform;
            var gameplay = root != null ? root.Find("Gameplay") : null;
            var parent = gameplay != null ? gameplay.Find("OilLamps") : null;
            if (parent == null)
            {
                Debug.LogError("[Hako Art] 廊灯补丁：场景里找不到 House_Blockout/Gameplay/OilLamps，没改");
                return false;
            }
            if (!PatchOilLampsInScene(root, parent)) return false;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                Debug.LogError("[Hako Art] 廊灯补丁：场景没存上");
                return false;
            }
            AssetDatabase.SaveAssets();
            return true;
        }

        static bool PatchOilLampsInScene(Transform root, Transform parent)
        {
            var lamps = parent.GetComponentsInChildren<OilLampVisual>(true);
            var first = lamps.FirstOrDefault(l => l.Id == 0);
            var hookMesh = first != null ? first.transform.Find("Hook")?.GetComponent<MeshFilter>()?.sharedMesh : null;
            var flameMesh = first != null ? first.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "FlameMesh")?.sharedMesh : null;
            if (hookMesh == null || flameMesh == null)
            {
                Debug.LogError($"[Hako Art] 廊灯补丁：00 号灯上找不到灯钩（{hookMesh != null}）或火苗（{flameMesh != null}）的网格（场景不对？），没改");
                return false;
            }
            // 生成时灯在存细节网格之后才摆，这两块网格存在场景文件里（不是资源）；新灯引用同一块，存场景时只存一份
            Debug.Log($"[Hako Art] 廊灯补丁：新灯共用 00 号灯的网格 {hookMesh.name}（{(AssetDatabase.Contains(hookMesh) ? "资源" : "场景里")}）、" +
                      $"{flameMesh.name}（{(AssetDatabase.Contains(flameMesh) ? "资源" : "场景里")}）");

            // 和 Generate / 别的补丁一样：材质、房间、门窗（门窗换成新尺度）
            D = DetailMats.Load();
            P = Palette.Load();
            DRooms = DefineRooms(P);
            DOps = DefineOpenings();
            foreach (var o in DOps)
            {
                o.line0 = o.line * OldPS;
                o.center0 = o.center * OldPS;
                o.line *= PlanScale;
                o.center *= PlanScale;
            }
            Physics.SyncTransforms();

            // 1. 原来的灯：照亮范围；补丁以前加过的新灯删掉重摆
            int ranged = 0, removed = 0;
            foreach (var l in lamps)
            {
                if (l.Id >= FirstPatchedLamp)
                {
                    Object.DestroyImmediate(l.gameObject);
                    removed++;
                    continue;
                }
                foreach (var light in l.GetComponentsInChildren<Light>(true))
                {
                    light.range = LampRange;
                    EditorUtility.SetDirty(light);
                    ranged++;
                }
            }
            Physics.SyncTransforms();

            // 2. 重新算挑柱子要避开的东西（MakeCtx 用的几张表，用完清掉）
            ContainerFronts = ComputeContainerFronts(root);
            ParkZones.Clear();
            ParkZones.AddRange(SealedKeepZones());
            foreach (var door in root.GetComponentsInChildren<DoorVisual>(true))
            {
                var b = WorldBounds(door.transform);
                if (b != null) ParkZones.Add(b.Value);
            }
            KeepOut = new List<Bounds>();
            var containers = root.Find("Containers");
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if ((t.name == "InteractPoint" || t.name == "ActionStand") && !t.IsChildOf(parent) && (containers == null || !t.IsChildOf(containers)))
                    KeepOut.Add(StandZone(t.position));
            Occupied = new List<Bounds>();
            OccupiedSoft = new List<bool>();
            LampMeshes = CollectLampMeshes(root);
            LampStandBlockers = StandBlockersOf(root);

            var flameMat = LampFlameMat();
            var smokeMat = AssetDatabase.LoadAssetAtPath<Material>(OfudaSealSetup.AshMat);
            if (smokeMat == null) Debug.LogWarning("[Hako Art] 廊灯补丁：缺少烟的粒子材质，新灯灭灯不冒烟");
            var boxes = ContainerCentres(root);
            Material glassLit = null;
            var report = new List<string>();
            var fails = new List<string>();
            MeshBatch.Created.Clear();
            try
            {
                for (int id = FirstPatchedLamp; id < LampSpecs.Length; id++)
                {
                    var spec = LampSpecs[id];
                    var room = RoomById(spec.room);
                    if (room == null) { fails.Add($"{id:00} 找不到房间 {spec.room}"); continue; }
                    var ctx = MakeCtx(room);
                    LampTrace = new List<string>();
                    var post = PickLampPost(spec, room, ctx, boxes, out string why);
                    Debug.Log($"[Hako Art] 廊灯补丁 {id:00} {room.id} 逐根柱子（地面 {FloorY(room):0.00}，顶 {CeilY(room):0.00}，長押 {ctx.top:0.00}，" +
                              $"禁区 {ctx.hardFixed} + 站位 {ctx.hard.Count - ctx.hardFixed}）：\n  " + string.Join("\n  ", LampTrace));
                    LampTrace = null;
                    if (post == null) { fails.Add($"{id:00} {room.id}：没有合适的柱子（{why}）"); continue; }
                    BuildLamp(parent, id, room, post, flameMat, smokeMat, ref glassLit);
                    // 网格换成 00 号灯存好的那两块（一模一样），这次做的扔掉
                    var made = parent.Find($"OilLamp_{id:00}_{room.id}");
                    foreach (var mf in made.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var shared = mf.name == "Hook" ? hookMesh : mf.name == "FlameMesh" ? flameMesh : null;
                        if (shared == null || mf.sharedMesh == shared) continue;
                        var fresh = mf.sharedMesh;
                        mf.sharedMesh = shared;
                        if (fresh != null && !AssetDatabase.Contains(fresh)) Object.DestroyImmediate(fresh);
                    }
                    string where = $"{SideName(post.e.side)}墙 {(post.e.alongX ? "x" : "z")} {post.s:0.00}";
                    report.Add(spec.at != null
                        ? $"{id:00} {room.id} {where}（离指定处 {post.dist:0.0} m），钉子 {post.hookY:0.00}"
                        : $"{id:00} {room.id} {where}，{BoxReach:0.0} m 内容器 {post.boxes} 个，钉子 {post.hookY:0.00}");
                    // 这间房里柱子没选上的原因也打出来，审图时对照
                    if (!string.IsNullOrEmpty(why)) report[report.Count - 1] += $"（别的柱子：{why}）";
                }
            }
            finally
            {
                if (LampMeshes != null) Debug.Log("[Hako Art] 廊灯补丁：查过的陈设网格里顶点是 NaN 的三角形（跳过了）：" + NaNReport());
                MeshBatch.Created.Clear();
                LampTrace = null;
                LampMeshes = null;
                LampStandBlockers = null;
                Occupied = null;
                OccupiedSoft = null;
                KeepOut = null;
                ContainerFronts = new List<Bounds>();
                ParkZones.Clear();
            }
            int total = parent.GetComponentsInChildren<OilLampVisual>(true).Length;
            Debug.Log($"[Hako Art] 廊灯补丁：原来的灯照亮范围改成 {LampRange:0} m（{ranged} 盏），删掉旧补丁的 {removed} 盏，" +
                      $"新加 {report.Count} 盏，现在一共 {total} 盏：\n  {string.Join("\n  ", report)}");
            if (fails.Count > 0) Debug.LogWarning($"[Hako Art] 廊灯补丁：少了 {fails.Count} 盏：{string.Join("；", fails)}");
            return fails.Count == 0 || report.Count > 0;
        }

        /// <summary>房子里看得见的网格（3D 地图、廊灯不算）。</summary>
        static List<LampMesh> CollectLampMeshes(Transform root)
        {
            var list = new List<LampMesh>();
            var gameplay = root.Find("Gameplay");
            var map = gameplay != null ? gameplay.Find("HouseMapProxy") : null;
            var lamps = gameplay != null ? gameplay.Find("OilLamps") : null;
            bool Skip(Transform t) => (map != null && t.IsChildOf(map)) || (lamps != null && t.IsChildOf(lamps));
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf.sharedMesh == null || Skip(mf.transform)) continue;
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || !r.enabled) continue;
                list.Add(new LampMesh { name = mf.name, box = r.bounds, filter = mf });
            }
            foreach (var sr in root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                if (sr.enabled && !Skip(sr.transform)) list.Add(new LampMesh { name = sr.name, box = sr.bounds });
            return list;
        }

        /// <summary>q 里有没有陈设的三角面（蒙皮网格按包围盒）。有的话 what = 那件东西的名字，detail = 材质和三角形中心。</summary>
        static bool LampMeshHit(Bounds q, out string what, out string detail)
        {
            what = detail = null;
            if (LampMeshes == null) return false;
            Vector3 c = q.center, h = q.extents;
            foreach (var m in LampMeshes)
            {
                if (!m.box.Intersects(q)) continue;
                if (m.filter == null) { what = m.name; detail = "蒙皮网格的包围盒"; return true; }
                if (m.tris == null)
                {
                    var mesh = m.filter.sharedMesh;
                    var v = mesh.vertices;
                    var w = m.filter.transform.localToWorldMatrix;
                    var tl = new List<Vector3>();
                    var sl = new List<int>();
                    for (int k = 0; k < mesh.subMeshCount; k++)
                    {
                        var t = mesh.GetTriangles(k);
                        for (int i = 0; i < t.Length; i++) tl.Add(w.MultiplyPoint3x4(v[t[i]]));
                        for (int i = 0; i < t.Length / 3; i++) sl.Add(k);
                    }
                    m.tris = tl.ToArray();
                    m.sub = sl.ToArray();
                    m.mats = m.filter.GetComponent<MeshRenderer>().sharedMaterials;
                }
                var tr = m.tris;
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    Vector3 a = tr[i], b = tr[i + 1], d = tr[i + 2];
                    // 合并网格里有顶点是 NaN 的三角形（画不出来）：NaN 比较全是假，会被当成到处都碰到，跳过
                    if (!Finite(a) || !Finite(b) || !Finite(d)) continue;
                    // 先按三角形的包围盒粗筛
                    if (Mathf.Max(a.x, Mathf.Max(b.x, d.x)) < q.min.x || Mathf.Min(a.x, Mathf.Min(b.x, d.x)) > q.max.x) continue;
                    if (Mathf.Max(a.y, Mathf.Max(b.y, d.y)) < q.min.y || Mathf.Min(a.y, Mathf.Min(b.y, d.y)) > q.max.y) continue;
                    if (Mathf.Max(a.z, Mathf.Max(b.z, d.z)) < q.min.z || Mathf.Min(a.z, Mathf.Min(b.z, d.z)) > q.max.z) continue;
                    if (TriBoxOverlap(c, h, a, b, d))
                    {
                        what = m.name;
                        int k = m.sub[i / 3];
                        var mat = m.mats != null && k < m.mats.Length ? m.mats[k] : null;
                        var mid = (a + b + d) / 3f;
                        detail = $"{(mat != null ? mat.name : "?")}，三角形中心 {mid.x:0.00},{mid.y:0.00},{mid.z:0.00}";
                        return true;
                    }
                }
            }
            return false;
        }

        static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        /// <summary>记录用：查过的网格里有几块含 NaN 顶点的三角形（名字、材质、个数）。</summary>
        static string NaNReport()
        {
            var parts = new List<string>();
            foreach (var m in LampMeshes)
            {
                if (m.tris == null) continue;
                var bySub = new Dictionary<string, int>();
                for (int i = 0; i + 2 < m.tris.Length; i += 3)
                    if (!Finite(m.tris[i]) || !Finite(m.tris[i + 1]) || !Finite(m.tris[i + 2]))
                    {
                        int k = m.sub[i / 3];
                        string mat = m.mats != null && k < m.mats.Length && m.mats[k] != null ? m.mats[k].name : "?";
                        bySub[mat] = bySub.TryGetValue(mat, out int n) ? n + 1 : 1;
                    }
                foreach (var kv in bySub) parts.Add($"{m.name}[{kv.Key}] {kv.Value}");
            }
            return parts.Count == 0 ? "没有" : string.Join("，", parts);
        }

        /// <summary>三角形和轴对齐盒子相交（分离轴：盒子的 3 个面法线已经粗筛过，这里查 9 个棱叉积和三角形法线）。</summary>
        static bool TriBoxOverlap(Vector3 c, Vector3 h, Vector3 a, Vector3 b, Vector3 d)
        {
            a -= c; b -= c; d -= c;
            Vector3 e0 = b - a, e1 = d - b, e2 = a - d;
            bool Sep(Vector3 l)
            {
                if (l.sqrMagnitude < 1e-12f) return false;
                float p0 = Vector3.Dot(a, l), p1 = Vector3.Dot(b, l), p2 = Vector3.Dot(d, l);
                float r = h.x * Mathf.Abs(l.x) + h.y * Mathf.Abs(l.y) + h.z * Mathf.Abs(l.z);
                return Mathf.Min(p0, Mathf.Min(p1, p2)) > r || Mathf.Max(p0, Mathf.Max(p1, p2)) < -r;
            }
            foreach (var e in new[] { e0, e1, e2 })
                if (Sep(Vector3.Cross(e, Vector3.right)) || Sep(Vector3.Cross(e, Vector3.up)) || Sep(Vector3.Cross(e, Vector3.forward)))
                    return false;
            return !Sep(Vector3.Cross(e0, e1));
        }
    }
}
