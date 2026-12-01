using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 2026-12-01 地面接缝：玄関↔台所的开口里有一条随角度变色的缝（一个角度一条暗线，换个角度一条亮带）。
    /// 原因：土间（玄関、台所、裏階段）的三和土只铺到墙内皮，土间一侧又不放敷居，门洞里那一条墙厚
    /// （两个土间之间 16 cm）露出两块 y = 0 的面：灰盒 Room_*/Floor 的顶（M_Stone_Doma，偏亮）和
    /// 铺满整个院子、房子底下也有的 GardenGround（偏暗）。两块完全共面，谁画在上面随机位变。
    /// 修法（两处都改在生成代码里）：
    /// - 有门洞的那条边补一条三和土，从墙线铺到墙内皮，和房间地面同高、同 UV，两个土间在共用的墙线上碰头（DomaDoorwayFloors）；
    /// - 院子地面的顶面裁掉房子占的地方（一楼和土蔵各房间的矩形），房子底下不再有第二块 y = 0 的面（GardenGroundBox）。
    /// 已经生成好的场景用 PatchFloorSeams 只改这两个物体，不用整场景重新生成。
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        /// <summary>
        /// 土间门洞里那一条墙厚补上三和土。BuildDetails 最后建：新网格接在生成顺序的最后，前面网格文件的内容不变。
        /// 有门洞的边整条铺（墙线到墙内皮、墙内皮的一端到另一端）：内侧两个角就是房间地面那块的角（同样的浮点数），
        /// 没有 T 形接缝；门洞以外的部分在墙里，看不见。
        /// 门外是院子的（玄関正门、勝手口），门槛线上再补一条朝外的立面，从门外低着看不会露出三和土底下那 2 mm。
        /// </summary>
        static GameObject DomaDoorwayFloors(Transform arch)
        {
            var mb = new MeshBatch();
            foreach (var room in DRooms)
            {
                if (!room.hasFloor || !IsDoma(room)) continue;
                float fl = FloorY(room), y = fl + .002f; // 和 InteriorArchitecture 里房间的三和土同高
                var r = room.r;
                var inner = Rect.MinMaxRect(r.xMin + T, r.yMin + T, r.xMax - T, r.yMax - T); // 和 InteriorArchitecture 同一个式子
                foreach (var e in EdgesOf(room))
                {
                    if (!HasWall(room, e)) continue;
                    var doors = GapsOn(room, e).FindAll(g => g.door);
                    if (doors.Count == 0) continue;
                    float s0 = e.alongX ? inner.xMin : inner.yMin, s1 = e.alongX ? inner.xMax : inner.yMax;
                    float wIn = e.alongX ? (e.inward > 0 ? inner.yMin : inner.yMax) : (e.inward > 0 ? inner.xMin : inner.xMax);
                    float wOut = e.line;
                    Vector3 Pt(float s, float w) => e.alongX ? new Vector3(s, y, w) : new Vector3(w, y, s);
                    var pts = new[] { Pt(s0, wOut), Pt(s1, wOut), Pt(s1, wIn), Pt(s0, wIn) };
                    var uv = new Vector2[4];
                    for (int i = 0; i < 4; i++) uv[i] = new Vector2(pts[i].x, pts[i].z); // 房间地面的 UV（三和土不转向）
                    mb.Poly(D.Tataki, pts, uv, Vector3.up);

                    foreach (var g in doors)
                    {
                        var outside = OnWall(e, (g.a + g.b) / 2, fl, -.1f);
                        if (RoomAt(outside, G0) != null || RoomAt(outside, GKura) != null) continue;
                        // 两头各伸进墙里 2 cm，下沿埋进地下 1 cm：和院子地面、灰盒地面的交线上不会漏出细缝
                        float a = Mathf.Max(s0, g.a - .02f), b = Mathf.Min(s1, g.b + .02f);
                        var rp = new[] { OnWall(e, a, fl - .01f, 0f), OnWall(e, b, fl - .01f, 0f), OnWall(e, b, y, 0f), OnWall(e, a, y, 0f) };
                        var ruv = new Vector2[4];
                        for (int i = 0; i < 4; i++) ruv[i] = new Vector2(e.alongX ? rp[i].x : rp[i].z, rp[i].y);
                        mb.Poly(D.Tataki, rp, ruv, -Inward(e));
                    }
                }
            }
            return mb.Build(arch, "Arch_DomaDoorways");
        }

        static readonly float[] GroundS1 = { -1, 1, 1, -1 }, GroundS2 = { -1, -1, 1, 1 };

        /// <summary>
        /// 院子地面：和 MeshBatch.Box 一样的盒子（侧面、底面的位置和 UV 都一样），只是顶面裁掉房子占的地方。
        /// 顶面按一楼、土蔵各房间矩形的边切成格子，房子底下的格子不铺；格子之间共用顶点，没有 T 形接缝。
        /// 顶面 UV 照 Box 的规则：长的那条边在前（院子南北长，是 (z, x)），裁开以后贴图不转向、不错位。
        /// </summary>
        static void GardenGroundBox(MeshBatch mb, Material m, Vector3 c, Vector3 size)
        {
            var h = size * .5f;
            var corners = new Vector3[4];
            var uvs = new Vector2[4];
            for (int axis = 0; axis < 3; axis++)
            {
                int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    if (axis == 1 && sgn > 0) continue; // 顶面在下面按格子铺
                    var n = Vector3.zero; n[axis] = sgn;
                    bool uFirst = size[a1] >= size[a2];
                    for (int i = 0; i < 4; i++)
                    {
                        var lp = Vector3.zero;
                        lp[axis] = sgn * h[axis];
                        lp[a1] = GroundS1[i] * h[a1];
                        lp[a2] = GroundS2[i] * h[a2];
                        corners[i] = c + lp;
                        float cu = lp[a1] + c[a1], cv = lp[a2] + c[a2];
                        uvs[i] = uFirst ? new Vector2(cu, cv) : new Vector2(cv, cu);
                    }
                    mb.Poly(m, corners, uvs, n);
                }
            }

            float x0 = c.x - h.x, x1 = c.x + h.x, z0 = c.z - h.z, z1 = c.z + h.z, y = c.y + h.y;
            var foot = new List<Rect>();
            foreach (var room in DRooms)
                if (room.group == G0 || room.group == GKura) foot.Add(room.r);
            var xs = new List<float> { x0, x1 };
            var zs = new List<float> { z0, z1 };
            foreach (var f in foot)
            {
                if (f.xMin > x0 && f.xMin < x1) xs.Add(f.xMin);
                if (f.xMax > x0 && f.xMax < x1) xs.Add(f.xMax);
                if (f.yMin > z0 && f.yMin < z1) zs.Add(f.yMin);
                if (f.yMax > z0 && f.yMax < z1) zs.Add(f.yMax);
            }
            SortUnique(xs);
            SortUnique(zs);
            bool topUFirst = size.z >= size.x; // Box 的顶面：a1 = z、a2 = x
            var pts = new Vector3[4];
            var uv = new Vector2[4];
            for (int i = 0; i + 1 < xs.Count; i++)
                for (int j = 0; j + 1 < zs.Count; j++)
                {
                    var mid = new Vector2((xs[i] + xs[i + 1]) * .5f, (zs[j] + zs[j + 1]) * .5f);
                    bool under = false;
                    foreach (var f in foot) if (f.Contains(mid)) { under = true; break; }
                    if (under) continue;
                    pts[0] = new Vector3(xs[i], y, zs[j]);
                    pts[1] = new Vector3(xs[i], y, zs[j + 1]);
                    pts[2] = new Vector3(xs[i + 1], y, zs[j + 1]);
                    pts[3] = new Vector3(xs[i + 1], y, zs[j]);
                    for (int k = 0; k < 4; k++) uv[k] = topUFirst ? new Vector2(pts[k].z, pts[k].x) : new Vector2(pts[k].x, pts[k].z);
                    mb.Poly(m, pts, uv, Vector3.up);
                }
        }

        /// <summary>排序并去掉几乎重合的值（相邻房间的边是同一条线，Rect 算 xMax 时可能差一点点浮点误差）。</summary>
        static void SortUnique(List<float> v)
        {
            v.Sort();
            var keep = new List<float>(v.Count);
            foreach (float x in v)
                if (keep.Count == 0 || x - keep[keep.Count - 1] >= .001f) keep.Add(x);
            v.Clear();
            v.AddRange(keep);
        }

        // =====================================================================
        // 场景补丁：只改这两个物体（场景里有别的会话还没提交的东西：钥匙点、门前出生点、廊灯，不整场景重新生成）
        // =====================================================================
        [MenuItem("Hako/Art/补丁：土间门洞和院子地面的接缝（2026-12-01）", priority = 97)]
        public static void PatchFloorSeams()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!PatchFloorSeamsInScene(scene)) return;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>
        /// 在已经打开的场景里：新建（或原地更新）Dressing/Architecture/Arch_DomaDoorways，网格存进最后一个 HouseDetail_Meshes_NN.asset
        /// （整场景生成时它也是最后一个网格）；Dressing/Garden/GardenGround 的网格原地换成裁掉房子的那份（资源还是原来那个）。
        /// 再跑一次也行：已有的就原地更新。调用方负责存场景。
        /// </summary>
        internal static bool PatchFloorSeamsInScene(Scene scene)
        {
            Transform root = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "House_Blockout") root = go.transform;
            var arch = root != null ? root.Find("Dressing/Architecture") : null;
            var gg = root != null ? root.Find("Dressing/Garden/GardenGround") : null;
            var ggMf = gg != null ? gg.GetComponent<MeshFilter>() : null;
            if (arch == null || ggMf == null || ggMf.sharedMesh == null || !AssetDatabase.Contains(ggMf.sharedMesh))
            {
                Debug.LogError("[Hako Art] 地面接缝补丁：场景里找不到 Dressing/Architecture 或 Dressing/Garden/GardenGround（或它的网格不是资源），没改");
                return false;
            }

            D = DetailMats.Load();
            P = Palette.Load();
            DRooms = DefineRooms(P);
            // 和 Generate 里一样把门窗换成新尺度
            DOps = DefineOpenings();
            foreach (var o in DOps)
            {
                o.line0 = o.line * OldPS;
                o.center0 = o.center * OldPS;
                o.line *= PlanScale;
                o.center *= PlanScale;
            }
            MeshBatch.Created.Clear();
            try
            {
                // 1. 土间门洞
                var old = arch.Find("Arch_DomaDoorways");
                int oldIndex = old != null ? old.GetSiblingIndex() : -1;
                var oldMesh = old != null && old.TryGetComponent<MeshFilter>(out var omf) ? omf.sharedMesh : null;
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var doorways = DomaDoorwayFloors(arch);
                if (doorways == null)
                {
                    Debug.LogError("[Hako Art] 地面接缝补丁：没有土间门洞可补（房间、门洞数据不对？），没改");
                    return false;
                }
                if (oldIndex >= 0) doorways.transform.SetSiblingIndex(oldIndex);
                var dmf = doorways.GetComponent<MeshFilter>();
                var fresh = dmf.sharedMesh;
                if (oldMesh != null && AssetDatabase.Contains(oldMesh))
                {
                    OverwriteMesh(oldMesh, fresh);
                    dmf.sharedMesh = oldMesh;
                    Object.DestroyImmediate(fresh);
                }
                else
                {
                    var files = Directory.GetFiles(DetailMeshDir, DetailMeshPrefix + "*.asset");
                    System.Array.Sort(files, System.StringComparer.Ordinal);
                    if (files.Length == 0)
                    {
                        Debug.LogError("[Hako Art] 地面接缝补丁：找不到 HouseDetail_Meshes_NN.asset，没改");
                        Object.DestroyImmediate(doorways);
                        return false;
                    }
                    MeshPack.Compact(fresh);
                    AssetDatabase.AddObjectToAsset(fresh, files[files.Length - 1].Replace('\\', '/'));
                }
                int doorwayTris = dmf.sharedMesh.triangles.Length / 3;

                // 2. 院子地面：盒子还是原来那块（网格的包围盒），只把顶面换成裁掉房子的格子
                var ggMesh = ggMf.sharedMesh;
                var b = ggMesh.bounds;
                var gmb = new MeshBatch();
                GardenGroundBox(gmb, D.Ground, b.center, b.size);
                var tmp = gmb.Build(null, "GardenGround_Patch", false);
                var tmpMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                OverwriteMesh(ggMesh, tmpMesh);
                Object.DestroyImmediate(tmp);
                Object.DestroyImmediate(tmpMesh);
                var ggR = gg.GetComponent<MeshRenderer>();
                if (ggR != null && ggR.sharedMaterials.Length != 1) ggR.sharedMaterials = new[] { D.Ground };

                AssetDatabase.SaveAssets();
                Debug.Log($"[Hako Art] 地面接缝补丁：Arch_DomaDoorways {doorwayTris} 个三角形；GardenGround 顶面裁掉房子，现在 {ggMesh.triangles.Length / 3} 个三角形");
                return true;
            }
            finally
            {
                MeshBatch.Created.Clear();
            }
        }

        /// <summary>把 src 的顶点、三角形抄进已经存成资源的 dst（资源身份、名字不变），再像 SaveDetailMeshes 一样压紧。</summary>
        static void OverwriteMesh(Mesh dst, Mesh src)
        {
            string name = dst.name;
            dst.Clear(false); // 连顶点格式一起清掉：压紧过的 16 位法线不能直接收 32 位浮点的数据
            dst.indexFormat = src.indexFormat;
            dst.SetVertices(src.vertices);
            dst.SetNormals(src.normals);
            dst.SetUVs(0, src.uv);
            dst.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) dst.SetTriangles(src.GetTriangles(s), s, false);
            dst.RecalculateBounds();
            dst.RecalculateTangents();
            MeshPack.Compact(dst);
            dst.name = name;
            EditorUtility.SetDirty(dst);
        }
    }
}
