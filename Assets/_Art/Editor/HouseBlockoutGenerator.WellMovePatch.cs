using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 2026-12-03（用户：“柴井和焚烧的地方全放一起太简单了”）：井从后院挪进主庭园东南角（WellPos），薪棚从裏階段西墙挪到土蔵西墙外
    /// （ShedWallX / ShedZ），焚烧炉不动。场景里有别的会话没提交的补丁，所以不整场景重新生成，只改这几处：
    /// <list type="bullet">
    /// <item>Dressing/Garden/GardenDetails 的网格：把旧井、旧薪棚（连劈柴墩）那两块地方的三角形去掉，在新位置建井圈和薪棚接进去，
    /// 写回原来的网格资源；</item>
    /// <item>Props/Dressing_Blockers 里井的三块挡块、薪棚和劈柴墩的挡块挪过去；</item>
    /// <item>Gameplay/Well_Ido 挪过去；新加 Gameplay/Woodshed_Makidana（抱柴站的地方，玩法读它）；</item>
    /// <item>旧井盖上的那个钥匙点落到地上；被新井、新薪棚压到的钥匙点挪到同一个区里最近的空地。</item>
    /// </list>
    /// 再跑一次不会重复改。命令行 PatchWellMoveAndShoot：改、存场景，再拍新旧四处的审图（-hakoShotDir）。
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        [MenuItem("Hako/Art/9j 场景补丁：井挪进主庭园、薪棚挪到土蔵旁（场景里别的不动）", priority = 99)]
        public static void PatchWellMove()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new StringBuilder();
            bool ok = PatchWellMoveInSceneFile(log, out _);
            if (ok) Debug.Log("[Hako Art] 井和薪棚补丁：\n" + log);
            else Debug.LogError("[Hako Art] 井和薪棚补丁没做完，场景没存：\n" + log);
        }

        /// <summary>命令行用：失败时抛异常（Unity 非 0 退出）。</summary>
        public static void PatchWellMoveAndShoot()
        {
            string shots = ExplorerSetup.ArgValue("-hakoShotDir") ?? Path.GetFullPath("Logs/WellMove");
            Directory.CreateDirectory(shots);
            var log = new StringBuilder();
            try
            {
                if (!PatchWellMoveInSceneFile(log, out var root)) throw new System.Exception("[Hako Art] 井和薪棚补丁没做完，场景没存");
                var old = new Vector3(.5f * OutdoorScale, 0f, 19.5f * OutdoorScale);
                var up = Vector3.up;
                ShootView(shots, "well_from_zashiki_door", new Vector3(34.5f, 1.6f, -1.2f), WellPos + up * .9f, 62f);
                ShootView(shots, "well_from_east_door", new Vector3(39.4f, 1.6f, 4.6f), WellPos + up * .9f, 62f);
                ShootView(shots, "well_near", WellPos + new Vector3(-2.4f, 1.6f, -2.0f), WellPos + up * .9f, 62f);
                ShootView(shots, "well_top", WellPos + up * 9f, WellPos, 60f, 6f);
                var shed = new Vector3(ShedWallX - .5f, 0f, ShedZ);
                ShootView(shots, "shed_near", shed + new Vector3(-3.6f, 1.6f, 1.6f), shed + up * .9f, 62f);
                ShootView(shots, "shed_from_path", new Vector3(5.2f, 1.6f, 31.5f), shed + up * .9f, 62f);
                ShootView(shots, "shed_top", shed + up * 9f, shed, 60f, 6f);
                ShootView(shots, "old_well_spot", old + new Vector3(2.6f, 1.6f, -2.6f), old + up * .5f, 62f);
                ShootView(shots, "old_shed_spot", new Vector3(3.4f, 1.6f, 23.2f), new Vector3(7f, .9f, 24.6f), 62f);
                ShootView(shots, "backdoor_yard_top", new Vector3(3.6f, 9f, 25.5f), new Vector3(3.6f, 0f, 25.5f), 60f, 6.5f);
            }
            finally
            {
                File.WriteAllText(Path.Combine(shots, "report.txt"), log.ToString(), new UTF8Encoding(false));
                Debug.Log("[Hako Art] 井和薪棚补丁报告：\n" + log);
            }
        }

        static bool PatchWellMoveInSceneFile(StringBuilder log, out Transform root)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            root = HouseRootOf(scene);
            if (root == null)
            {
                log.AppendLine("场景里没有 House_Blockout");
                return false;
            }
            if (!ApplyWellMove(root, log, out bool changed)) return false;
            if (!changed) return true;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                log.AppendLine("场景没存上");
                return false;
            }
            AssetDatabase.SaveAssets();
            return true;
        }

        static bool Inside(Bounds b, Vector3 p) => b.Contains(p);

        static bool ApplyWellMove(Transform root, StringBuilder log, out bool changed)
        {
            changed = false;
            var gameplay = root.Find("Gameplay");
            var well = gameplay != null ? gameplay.Find("Well_Ido") : null;
            var blockers = root.Find("Props/Dressing_Blockers");
            var gd = root.Find("Dressing/Garden/GardenDetails");
            var mf = gd != null ? gd.GetComponent<MeshFilter>() : null;
            var mr = gd != null ? gd.GetComponent<MeshRenderer>() : null;
            if (well == null || well.GetComponent<WellVisual>() == null || blockers == null || mf == null || mr == null ||
                mf.sharedMesh == null || !AssetDatabase.Contains(mf.sharedMesh))
            {
                log.AppendLine("场景里找不到 Gameplay/Well_Ido、Props/Dressing_Blockers 或 Dressing/Garden/GardenDetails（网格要是资源），没改");
                return false;
            }
            var oldWell = well.position;
            if ((oldWell - WellPos).magnitude < .01f)
            {
                log.AppendLine("井已经在主庭园了，跳过");
                return true;
            }
            var wellBlocks = new List<BoxCollider>();
            BoxCollider shedBlock = null, stumpBlock = null;
            foreach (Transform t in blockers)
            {
                if (!t.TryGetComponent<BoxCollider>(out var bc)) continue;
                if (t.name == "Blocker_Well") wellBlocks.Add(bc);
                else if (t.name == "Blocker_FirewoodShed") shedBlock = bc;
                else if (t.name == "Blocker_ChoppingBlock") stumpBlock = bc;
            }
            if (wellBlocks.Count != WellBlockers.Length || shedBlock == null || stumpBlock == null)
            {
                log.AppendLine($"挡块对不上：Blocker_Well {wellBlocks.Count} 块（要 {WellBlockers.Length}）、薪棚 {(shedBlock ? 1 : 0)}、劈柴墩 {(stumpBlock ? 1 : 0)}，没改");
                return false;
            }

            D = DetailMats.Load();
            P = Palette.Load();
            DRooms = DefineRooms(P);
            FurnishPass = false;
            var up = Vector3.up;

            // 土蔵西墙外皮：从墙外往东打一条，和代码里的 ShedWallX 对一下
            Physics.SyncTransforms();
            if (Physics.Raycast(new Vector3(ShedWallX - 2f, 1f, ShedZ), Vector3.right, out var wallHit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                log.AppendLine($"土蔵西墙外皮 x = {wallHit.point.x:0.000}（{wallHit.collider.name}），代码里 {ShedWallX:0.000}");
                if (Mathf.Abs(wallHit.point.x - ShedWallX) > .05f)
                {
                    log.AppendLine("差得太多，没改");
                    return false;
                }
            }
            else log.AppendLine("土蔵西墙没打到（没有碰撞体？），照代码里的 x 放");

            // ---------- 1. GardenDetails：去掉旧的，接上新的 ----------
            var oldShed = BoxWorldBounds(shedBlock);
            var oldStump = BoxWorldBounds(stumpBlock);
            var cutWell = new Bounds(oldWell + up * 1f, new Vector3(1.9f, 2.4f, 1.5f));
            var cutShed = new Bounds(oldShed.center, oldShed.size);
            cutShed.Encapsulate(new Bounds(oldStump.center, oldStump.size + new Vector3(1.7f, 0f, 1.5f)));
            cutShed.Expand(new Vector3(.75f, 0f, .5f));
            cutShed.SetMinMax(new Vector3(Mathf.Max(cutShed.min.x, 4.85f), -.2f, cutShed.min.z), new Vector3(oldShed.max.x + .04f, 2.6f, cutShed.max.z));

            var asset = mf.sharedMesh;
            var mats = new List<Material>(mr.sharedMaterials);
            var ov = asset.vertices;
            var on = asset.normals;
            var ou = asset.uv;
            var V = new List<Vector3>(ov.Length);
            var N = new List<Vector3>(ov.Length);
            var U = new List<Vector2>(ov.Length);
            var tris = new List<List<int>>();
            var remap = new int[ov.Length];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            int cutW = 0, cutS = 0;
            for (int s = 0; s < asset.subMeshCount; s++)
            {
                var src = asset.GetTriangles(s);
                var dst = new List<int>(src.Length);
                for (int i = 0; i < src.Length; i += 3)
                {
                    Vector3 a = ov[src[i]], b = ov[src[i + 1]], c = ov[src[i + 2]];
                    if (Inside(cutWell, a) && Inside(cutWell, b) && Inside(cutWell, c)) { cutW++; continue; }
                    if (Inside(cutShed, a) && Inside(cutShed, b) && Inside(cutShed, c)) { cutS++; continue; }
                    for (int k = 0; k < 3; k++)
                    {
                        int o = src[i + k];
                        if (remap[o] < 0)
                        {
                            remap[o] = V.Count;
                            V.Add(ov[o]); N.Add(on[o]); U.Add(o < ou.Length ? ou[o] : Vector2.zero);
                        }
                        dst.Add(remap[o]);
                    }
                }
                tris.Add(dst);
            }
            while (tris.Count < mats.Count) tris.Add(new List<int>());

            var before = new HashSet<Transform>(blockers.Cast<Transform>());
            BlockerRoot = blockers;
            MeshBatch.Created.Clear();
            GameObject tmpGo = null;
            Mesh combined = null;
            try
            {
                // 旧井有多少三角形：在原地再建一个数一数，和去掉的对得上才算切对了
                var probe = new MeshBatch();
                WellStone(probe, oldWell);
                var probeGo = probe.Build(null, "WellMove_Probe", false);
                int wellTris = probeGo.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
                Object.DestroyImmediate(probeGo);
                log.AppendLine($"GardenDetails：去掉旧井 {cutW} 个三角形（井圈本来 {wellTris} 个）、旧薪棚 {cutS} 个");
                if (cutW != wellTris)
                {
                    log.AppendLine("旧井的三角形数对不上（那块地方有别的东西，或者井的做法变了），没改");
                    return false;
                }
                if (cutS < 500)
                {
                    log.AppendLine("旧薪棚的三角形太少，位置不对？没改");
                    return false;
                }

                var nb = new MeshBatch();
                WellStone(nb, WellPos);
                FirewoodShed(nb, ShedWallX, ShedZ, ShedLen, new System.Random(1203));
                tmpGo = nb.Build(null, "WellMove_New", false);
                var nm = tmpGo.GetComponent<MeshFilter>().sharedMesh;
                var nMats = tmpGo.GetComponent<MeshRenderer>().sharedMaterials;
                var nv = nm.vertices;
                var nn = nm.normals;
                var nu = nm.uv;
                int off = V.Count;
                V.AddRange(nv); N.AddRange(nn); U.AddRange(nu);
                for (int s = 0; s < nm.subMeshCount; s++)
                {
                    int slot = mats.IndexOf(nMats[s]);
                    if (slot < 0)
                    {
                        slot = mats.Count;
                        mats.Add(nMats[s]);
                        tris.Add(new List<int>());
                    }
                    foreach (int i in nm.GetTriangles(s)) tris[slot].Add(i + off);
                }
                combined = new Mesh { name = asset.name };
                if (V.Count > 65000) combined.indexFormat = IndexFormat.UInt32;
                combined.SetVertices(V); combined.SetNormals(N); combined.SetUVs(0, U);
                combined.subMeshCount = tris.Count;
                for (int s = 0; s < tris.Count; s++) combined.SetTriangles(tris[s], s, false);
                OverwriteMesh(asset, combined);
                if (mats.Count != mr.sharedMaterials.Length) mr.sharedMaterials = mats.ToArray();
                log.AppendLine($"GardenDetails：接上新井和新薪棚 {nm.triangles.Length / 3} 个三角形，现在一共 {asset.triangles.Length / 3} 个、{mats.Count} 种材质");
            }
            finally
            {
                if (tmpGo != null) Object.DestroyImmediate(tmpGo);
                if (combined != null) Object.DestroyImmediate(combined);
                foreach (var m in MeshBatch.Created)
                    if (m != null && !AssetDatabase.Contains(m)) Object.DestroyImmediate(m);
                MeshBatch.Created.Clear();
            }
            changed = true;

            // ---------- 2. 挡块 ----------
            // FirewoodShed 新建了两块挡块：数据抄给原来的两块（层、静态标记不变），新建的删掉
            foreach (Transform t in blockers.Cast<Transform>().ToList())
            {
                if (before.Contains(t)) continue;
                var target = t.name == "Blocker_FirewoodShed" ? shedBlock : t.name == "Blocker_ChoppingBlock" ? stumpBlock : null;
                if (target != null && t.TryGetComponent<BoxCollider>(out var made))
                {
                    target.transform.SetPositionAndRotation(t.position, t.rotation);
                    target.center = made.center;
                    target.size = made.size;
                }
                Object.DestroyImmediate(t.gameObject);
            }
            for (int i = 0; i < WellBlockers.Length; i++)
            {
                var (at, size) = WellBlockers[i];
                wellBlocks[i].transform.SetPositionAndRotation(WellPos + at, Quaternion.identity);
                wellBlocks[i].center = new Vector3(0f, size.y / 2f, 0f);
                wellBlocks[i].size = size;
            }

            // ---------- 3. Gameplay ----------
            well.position = WellPos;
            var mark = Child(gameplay, "Woodshed_Makidana");
            mark.position = ShedTakePoint;
            Physics.SyncTransforms();

            // ---------- 4. 钥匙点 ----------
            var spawns = gameplay.Find("KeySpawns");
            var spots = new List<(Transform t, string area)>();
            if (spawns != null)
                foreach (Transform g in spawns)
                    foreach (Transform t in g) spots.Add((t, g.name));
            var solid = new List<Bounds>();
            foreach (var bc in wellBlocks) solid.Add(BoxWorldBounds(bc));
            solid.Add(BoxWorldBounds(shedBlock));
            solid.Add(BoxWorldBounds(stumpBlock));
            var standPoints = new List<Vector3> { well.Find("InteractPoint").position, well.Find("ActionStand").position, new Vector3(BoxWorldBounds(shedBlock).min.x - .4f, 0f, ShedTakePoint.z) };
            bool Pressed(Vector3 p)
            {
                foreach (var b in solid)
                {
                    var e = new Bounds(b.center, b.size + new Vector3(1.4f, 4f, 1.4f));
                    if (e.Contains(new Vector3(p.x, b.center.y, p.z))) return true;
                }
                foreach (var s in standPoints)
                    if (new Vector2(p.x - s.x, p.z - s.z).magnitude < .9f) return true;
                return false;
            }
            foreach (var (t, area) in spots)
            {
                var p = t.position;
                // 旧井盖上的：落到地上（井没了，底下是空地）
                if (p.y > .2f && Mathf.Abs(p.x - oldWell.x) < .8f && Mathf.Abs(p.z - oldWell.z) < .8f)
                {
                    t.position = new Vector3(p.x, 0f, p.z);
                    log.AppendLine($"钥匙点 {t.name}：原来在旧井盖上，落到地上 ({p.x:0.00}, 0, {p.z:0.00})");
                    continue;
                }
                if (!Pressed(p)) continue;
                Vector3? found = null;
                foreach (var shift in NudgeShifts(.25f, 5f))
                {
                    var q = new Vector3(p.x + shift.x, 0f, p.z + shift.z);
                    if (KeyAreaAt(q.x, q.z) != area || Pressed(q)) continue;
                    if (spots.Any(o => o.t != t && Vector3.Distance(o.t.position, q) < 1.5f)) continue;
                    if (!Physics.Raycast(q + up * 2.5f, Vector3.down, out var hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.point.y > .03f) continue;
                    if (Physics.CheckBox(q + up * .45f, new Vector3(.3f, .35f, .3f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    found = q;
                    break;
                }
                if (found == null)
                {
                    log.AppendLine($"钥匙点 {t.name} 被压到了，5 m 以内找不到空地，没挪（要看看）");
                    continue;
                }
                t.position = found.Value;
                log.AppendLine($"钥匙点 {t.name}：被新井 / 新薪棚压到，({p.x:0.00}, {p.y:0.00}, {p.z:0.00}) → ({found.Value.x:0.00}, 0, {found.Value.z:0.00})");
            }

            // ---------- 5. 查 ----------
            bool ok = true;
            var furniture = root.Find("Containers").GetComponentsInChildren<BoxCollider>().Concat(root.Find("Props").GetComponentsInChildren<BoxCollider>()).ToArray();
            var mine = new HashSet<Collider>(wellBlocks) { shedBlock, stumpBlock };
            // 和 PlayerDoorwayTests 一样：新挡块的包围盒不碰别的家具、挡块
            foreach (var bc in mine.Cast<BoxCollider>())
                foreach (var other in furniture)
                {
                    if (other == bc || (mine.Contains(other) && bc.name == other.name)) continue;
                    var a = BoxWorldBounds(bc);
                    var b = BoxWorldBounds(other);
                    a.Expand(-.002f);
                    if (a.Intersects(b))
                    {
                        log.AppendLine($"不对：{bc.name} 碰到 {other.name}");
                        ok = false;
                    }
                }
            var ip = well.Find("InteractPoint");
            var standing = new Bounds(ip.position + up * .83f, new Vector3(.48f, 1.64f, .48f));
            foreach (var item in furniture)
                if (standing.Intersects(item.bounds))
                {
                    log.AppendLine($"不对：井的触发点放不下人，碰到 {item.name}");
                    ok = false;
                }
            foreach (var (name, at) in new[] { ("井的触发点", ip.position), ("抱柴的地方", new Vector3(BoxWorldBounds(shedBlock).min.x - .4f, 0f, ShedTakePoint.z)) })
            {
                var bottom = at + up * .25f;
                foreach (var c in Physics.OverlapCapsule(bottom, bottom + up * 1.2f, .22f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    log.AppendLine($"不对：{name}站不下人，胶囊碰到 {c.name}");
                    ok = false;
                }
            }
            log.AppendLine($"井：({oldWell.x:0.00}, {oldWell.z:0.00}) → ({WellPos.x:0.00}, {WellPos.z:0.00})；薪棚挡块：{oldShed.center.x:0.00}, {oldShed.center.z:0.00} → " +
                           $"{BoxWorldBounds(shedBlock).center.x:0.00}, {BoxWorldBounds(shedBlock).center.z:0.00}；抱柴点 ({ShedTakePoint.x:0.00}, {ShedTakePoint.z:0.00})");
            return ok;
        }
    }
}
