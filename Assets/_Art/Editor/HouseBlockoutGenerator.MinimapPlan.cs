using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 2026-12-03 小地图的平面图（返工 7.10；用户：“都做的太简单了，能不能做高级复杂一点？”）。这里只导出数据，
    /// 画图的是 Tools~/minimap_plan.py，画好的图放在 Resources/Map（MinimapPlan_1F.png、MinimapPlan_2F.png、MinimapPlan.json）。
    /// <list type="bullet">
    /// <item>Source~/Map/minimap_plan.json：生成代码里的房间、地面种类、墙和门窗洞（带门的种类、扇数，室外钥匙能开的两组玻璃拉门），
    ///   榻榻米铺法（和 TatamiFloor 同一套随机数，旧席子一样），围墙和大门，出口；场景里的楼梯踏步、竹篱笆、金庫、井、焚烧炉。</item>
    /// <item>Source~/Map/minimap_tris.bin：朝上的三角形（顶面），每个 12 个 float：x0 z0 x1 z1 x2 z2 顶高 r g b 类别 楼层。
    ///   类别 0 = 屋里的家具（离地板 6 cm 到 1.75 m），1 = 院子里的东西（地面以上 2.5 cm 到 6 m），2 = 草木（材质名认），3 = 水面。
    ///   颜色是材质的 _BaseColor 乘贴图的平均色。地图模型、楼梯（单独画）、门扇、楼板和屋顶都不要。</item>
    /// </list>
    /// 坐标都是 Gameplay 下的局部坐标（米），和生成代码、HouseMapProxy 一样。场景只读，不改不存。
    /// 命令行：Unity -batchmode -quit -executeMethod HakoOnna.Art.EditorTools.HouseBlockoutGenerator.ExportMinimapPlan
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        const string PlanDataDir = "Assets/_Art/Source~/Map";
        const float PlanFurnitureLow = .06f, PlanFurnitureHigh = 1.75f, PlanGardenLow = .025f, PlanGardenHigh = 6f;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        [MenuItem("Hako/Art/9h 导出小地图平面数据（Tools~/minimap_plan.py 画图）", priority = 97)]
        public static void ExportMinimapPlan()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Transform root = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "House_Blockout") root = go.transform;
            var gameplay = root != null ? root.Find("Gameplay") : null;
            if (gameplay == null) throw new System.Exception("[Hako Art] 小地图平面：场景里找不到 House_Blockout/Gameplay");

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

            Directory.CreateDirectory(PlanDataDir);
            var json = new StringBuilder(1 << 20);
            json.Append("{\n");
            PlanRooms(json, gameplay);
            PlanFence(json);
            PlanExits(json);
            PlanScene(json, root, gameplay);
            json.Append("\"planScale\": ").Append(F(PlanScale)).Append(", \"wallThick\": ").Append(F(T)).Append("\n}\n");
            File.WriteAllText(Path.Combine(PlanDataDir, "minimap_plan.json"), json.ToString(), new UTF8Encoding(false));
            int tris = PlanTriangles(root, gameplay, Path.Combine(PlanDataDir, "minimap_tris.bin"));
            Debug.Log($"[Hako Art] 小地图平面：导出 {DRooms.Count} 个房间、{tris} 个顶面三角形 → {PlanDataDir}");
        }

        static string F(float v) => v.ToString("0.####", Inv);

        static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        static string FloorKind(Room room)
        {
            if (!room.hasFloor) return "none";
            if (IsTatami(room)) return "tatami";
            if (IsDoma(room)) return "doma";
            if (IsTileRoom(room)) return "tile";
            return room.group == GKura ? "kura" : "wood";
        }

        // 和 GapsOn 一样的规则，带上开口本身（门的种类、扇数、窗台高）。
        static List<(Gap gap, Opening o)> PlanGaps(Room room, Edge e)
        {
            var list = new List<(Gap, Opening)>();
            var gaps = GapsOn(room, e);
            foreach (var g in gaps)
            {
                Opening best = null;
                foreach (var o in DOps)
                {
                    if (o.group != room.group || o.alongX != e.alongX || Mathf.Abs(o.line - e.line) > .01f) continue;
                    if (o.center + o.width / 2 <= e.from || o.center - o.width / 2 >= e.to) continue;
                    if (Mathf.Abs(Mathf.Max(e.from, o.center - o.width / 2) - g.a) < .001f && Mathf.Abs(Mathf.Min(e.to, o.center + o.width / 2) - g.b) < .001f)
                    {
                        best = o;
                        break;
                    }
                }
                list.Add((g, best));
            }
            return list;
        }

        static void PlanRooms(StringBuilder json, Transform gameplay)
        {
            var gardenGlass = GardenGlassDoorBounds(gameplay);
            json.Append("\"rooms\": [\n");
            bool firstRoom = true;
            foreach (var room in DRooms)
            {
                if (room.group == GFence) continue;
                if (!firstRoom) json.Append(",\n");
                firstRoom = false;
                var r = room.r;
                var inner = Rect.MinMaxRect(r.xMin + T, r.yMin + T, r.xMax - T, r.yMax - T);
                json.Append("{\"id\": ").Append(Q(room.id)).Append(", \"label\": ").Append(Q(room.label))
                    .Append(", \"group\": ").Append(room.group)
                    .Append(", \"rect\": [").Append(F(r.xMin)).Append(", ").Append(F(r.yMin)).Append(", ").Append(F(r.xMax)).Append(", ").Append(F(r.yMax)).Append("]")
                    .Append(", \"floorY\": ").Append(F(FloorY(room)))
                    .Append(", \"floor\": ").Append(Q(FloorKind(room)))
                    .Append(", \"corridor\": ").Append(IsCorridor(room) ? "true" : "false")
                    .Append(", \"stair\": ").Append(IsStairRoom(room) || room.id == "Kaidan" || room.id == "UraKaidan" ? "true" : "false")
                    .Append(", \"plankAlongZ\": ").Append(inner.height > inner.width ? "true" : "false");
                if (room.id == "Ima" || room.id == "Zashiki" || room.id == "Nando" || room.id == "Kura")
                    json.Append(", \"hole\": [").Append(F(r.center.x - 1f)).Append(", ").Append(F(r.center.y - .75f)).Append(", ")
                        .Append(F(r.center.x + 1f)).Append(", ").Append(F(r.center.y + .75f)).Append("]");

                // 榻榻米：TatamiFloor 的同一套格子和随机数（旧席子 = 用了 TatamiWorn 的那几张）
                if (IsTatami(room) && room.hasFloor)
                {
                    int nx = Mathf.Max(1, Mathf.RoundToInt(inner.width / .955f));
                    int nz = Mathf.Max(1, Mathf.RoundToInt(inner.height / .955f));
                    float cw = inner.width / nx, cd = inner.height / nz;
                    var rnd = new System.Random(StableHash(room.id));
                    json.Append(", \"tatami\": [");
                    bool firstMat = true;
                    foreach (var m in SolveTatami(nx, nz))
                    {
                        bool worn = R01(rnd) < .3f;
                        R01(rnd); R01(rnd); R01(rnd);
                        if (!firstMat) json.Append(", ");
                        firstMat = false;
                        json.Append("[").Append(F(inner.xMin + m.xMin * cw)).Append(", ").Append(F(inner.yMin + m.yMin * cd)).Append(", ")
                            .Append(F(inner.xMin + m.xMax * cw)).Append(", ").Append(F(inner.yMin + m.yMax * cd)).Append(", ").Append(worn ? 1 : 0).Append("]");
                    }
                    json.Append("]");
                }

                // 墙：每条有墙的边，带它上面的门窗洞（画图时扣掉洞就是墙）
                json.Append(", \"edges\": [");
                bool firstEdge = true;
                if (room.hasFloor)
                    foreach (var e in EdgesOf(room))
                    {
                        if (!HasWall(room, e)) continue;
                        if (!firstEdge) json.Append(", ");
                        firstEdge = false;
                        json.Append("{\"alongX\": ").Append(e.alongX ? "true" : "false").Append(", \"line\": ").Append(F(e.line))
                            .Append(", \"from\": ").Append(F(e.from)).Append(", \"to\": ").Append(F(e.to))
                            .Append(", \"inward\": ").Append(F(e.inward)).Append(", \"side\": ").Append(e.side).Append(", \"gaps\": [");
                        bool firstGap = true;
                        foreach (var (g, o) in PlanGaps(room, e))
                        {
                            if (!firstGap) json.Append(", ");
                            firstGap = false;
                            int garden = g.glass ? GardenGlassDoorAt(gardenGlass, e, g, FloorY(room)) : -1;
                            json.Append("{\"a\": ").Append(F(g.a)).Append(", \"b\": ").Append(F(g.b))
                                .Append(", \"door\": ").Append(g.door ? "true" : "false")
                                .Append(", \"window\": ").Append(g.window ? "true" : "false")
                                .Append(", \"glass\": ").Append(g.glass ? "true" : "false")
                                .Append(", \"gardenDoor\": ").Append(garden >= 0 ? "true" : "false")
                                .Append(", \"kind\": ").Append(Q(o != null ? o.kind.ToString() : "None"))
                                .Append(", \"leaves\": ").Append(o != null ? o.leaves : 0)
                                .Append(", \"sill\": ").Append(F(o != null ? o.sill : 0f)).Append("}");
                        }
                        json.Append("]}");
                    }
                json.Append("]}");
            }
            json.Append("\n],\n");
        }

        static void PlanFence(StringBuilder json)
        {
            var fence = RoomById("Fence");
            if (fence == null)
            {
                Debug.LogWarning("[Hako Art] 小地图平面：找不到围墙（Fence）");
                return;
            }
            var r = fence.r;
            json.Append("\"fence\": {\"rect\": [").Append(F(r.xMin)).Append(", ").Append(F(r.yMin)).Append(", ").Append(F(r.xMax)).Append(", ").Append(F(r.yMax))
                .Append("], \"edges\": [");
            bool first = true;
            foreach (var e in EdgesOf(fence))
            {
                if (!first) json.Append(", ");
                first = false;
                json.Append("{\"alongX\": ").Append(e.alongX ? "true" : "false").Append(", \"line\": ").Append(F(e.line))
                    .Append(", \"from\": ").Append(F(e.from)).Append(", \"to\": ").Append(F(e.to)).Append(", \"inward\": ").Append(F(e.inward)).Append(", \"gaps\": [");
                bool firstGap = true;
                foreach (var g in GapsOn(fence, e))
                {
                    if (!firstGap) json.Append(", ");
                    firstGap = false;
                    json.Append("[").Append(F(g.a)).Append(", ").Append(F(g.b)).Append("]");
                }
                json.Append("]}");
            }
            json.Append("]},\n");
        }

        // 出口：和 BuildMapExplorerView 一样，一楼不是窗的开口里只有一个房间挨着的（另一边是室外），加上围墙的大门。
        static void PlanExits(StringBuilder json)
        {
            json.Append("\"exits\": [");
            bool first = true;
            foreach (var o in DOps)
            {
                if (o.window || (o.group != G0 && o.group != GFence)) continue;
                Room owner = null;
                Edge edge = default;
                int faced = 0;
                foreach (var r in DRooms)
                {
                    if (r.group != o.group) continue;
                    foreach (var e in EdgesOf(r))
                        if (e.alongX == o.alongX && Mathf.Abs(e.line - o.line) < .01f && o.center > e.from && o.center < e.to)
                        {
                            faced++;
                            owner = r;
                            edge = e;
                        }
                }
                if (faced != 1) continue;
                if (!first) json.Append(", ");
                first = false;
                string label = owner.id == "Genkan" ? "玄関口" : owner.id == "Daidokoro" ? "勝手口" : owner.group == GFence ? "表門" : "出口";
                json.Append("{\"label\": ").Append(Q(label)).Append(", \"room\": ").Append(Q(owner.id))
                    .Append(", \"alongX\": ").Append(edge.alongX ? "true" : "false").Append(", \"line\": ").Append(F(edge.line))
                    .Append(", \"inward\": ").Append(F(edge.inward)).Append(", \"center\": ").Append(F(o.center))
                    .Append(", \"width\": ").Append(F(o.width)).Append(", \"gate\": ").Append(owner.group == GFence ? "true" : "false").Append("}");
            }
            json.Append("],\n");
        }

        static void AppendBox(StringBuilder json, Bounds b, Transform gameplay)
        {
            var lo = gameplay.InverseTransformPoint(b.min);
            var hi = gameplay.InverseTransformPoint(b.max);
            json.Append("[").Append(F(Mathf.Min(lo.x, hi.x))).Append(", ").Append(F(Mathf.Min(lo.z, hi.z))).Append(", ")
                .Append(F(Mathf.Max(lo.x, hi.x))).Append(", ").Append(F(Mathf.Max(lo.z, hi.z))).Append(", ").Append(F(Mathf.Max(lo.y, hi.y))).Append("]");
        }

        static void PlanScene(StringBuilder json, Transform root, Transform gameplay)
        {
            // 楼梯踏步：每一级的范围和顶高（主楼梯、厨房楼梯）
            json.Append("\"stairs\": [");
            bool first = true;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Stair_Main" && t.name != "Stair_Kitchen") continue;
                if (!first) json.Append(", ");
                first = false;
                json.Append("{\"name\": ").Append(Q(t.name)).Append(", \"treads\": [");
                bool firstStep = true;
                foreach (var mr in t.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var b = mr.bounds;
                    if (b.size.y > .6f) continue;   // 侧板之类
                    if (!firstStep) json.Append(", ");
                    firstStep = false;
                    AppendBox(json, b, gameplay);
                }
                json.Append("]}");
            }
            json.Append("],\n");

            // 竹篱笆：真篱笆的碰撞体
            json.Append("\"bamboo\": [");
            first = true;
            var fences = root.Find("Structure/GardenFences");
            if (fences != null)
                foreach (var c in fences.GetComponentsInChildren<BoxCollider>())
                {
                    if (!first) json.Append(", ");
                    first = false;
                    AppendBox(json, BoxWorldBounds(c), gameplay);
                }
            else Debug.LogWarning("[Hako Art] 小地图平面：找不到 Structure/GardenFences");
            json.Append("],\n");

            // 任务点的样子（图标在游戏里画，这里只给范围）
            json.Append("\"landmarks\": {");
            first = true;
            foreach (var name in new[] { "Safe_Kinko", "Well_Ido", "Incinerator_Shokyakuro", "Gate_Main" })
            {
                var t = gameplay.Find(name);
                if (t == null || !TryRendererBounds(t, out var b)) continue;
                if (!first) json.Append(", ");
                first = false;
                json.Append(Q(name)).Append(": ");
                AppendBox(json, b, gameplay);
            }
            json.Append("},\n");
        }

        static readonly string[] PlanPlantWords = { "leaf", "leaves", "foliage", "grass", "bamboo", "plant", "moss", "fern", "ivy", "bush", "hedge", "shrub", "weed", "flora", "pine", "needle", "sasa", "kusa" };
        static readonly string[] PlanWaterWords = { "water", "pond", "ike" };

        static bool PlanWords(string name, string[] words)
        {
            var low = name.ToLowerInvariant();
            return words.Any(low.Contains);
        }

        // 材质的颜色：_BaseColor（或 _Color）乘贴图缩到 1 × 1 的颜色（GPU 缩，贴图不用可读）。
        static Color PlanMaterialColor(Material m, Dictionary<Material, Color> cache)
        {
            if (m == null) return new Color(.5f, .5f, .5f);
            if (cache.TryGetValue(m, out var known)) return known;
            var tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            var average = Color.white;
            if (tex != null)
            {
                var rt = RenderTexture.GetTemporary(4, 4, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var keep = RenderTexture.active;
                try
                {
                    Graphics.Blit(tex, rt);
                    RenderTexture.active = rt;
                    var read = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                    read.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
                    read.Apply();
                    var px = read.GetPixels();
                    average = new Color(px.Average(c => c.r), px.Average(c => c.g), px.Average(c => c.b));
                    Object.DestroyImmediate(read);
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Hako Art] 小地图平面：{m.name} 的贴图读不出平均色（{ex.Message}），只用颜色");
                }
                finally
                {
                    RenderTexture.active = keep;
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
            var c = new Color(tint.r * average.r, tint.g * average.g, tint.b * average.b);
            cache[m] = c;
            return c;
        }

        // 每个朝上的三角形 12 个 float（见文件头）。返回个数。
        static int PlanTriangles(Transform root, Transform gameplay, string path)
        {
            var rooms = DRooms.Where(r => r.group != GFence && r.hasFloor).ToList();
            var fence = RoomById("Fence");
            var yard = fence != null ? fence.r : new Rect(-20f, -20f, 120f, 120f);
            yard = Rect.MinMaxRect(yard.xMin - .4f, yard.yMin - .4f, yard.xMax + .4f, yard.yMax + .4f);
            var mapModel = gameplay.Find("HouseMapProxy");
            var skip = new List<Transform>();
            if (mapModel != null) skip.Add(mapModel);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Stairs" || t.name == "Doors" || t.name == "Slabs") skip.Add(t);
            var colours = new Dictionary<Material, Color>();
            var data = new List<float>(1 << 20);
            int count = 0, renderers = 0, unreadable = 0;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!mr.enabled || skip.Any(s => mr.transform.IsChildOf(s))) continue;
                var mf = mr.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                var name = mr.name.ToLowerInvariant();
                if (name.StartsWith("roof") || name.StartsWith("slab") || name.Contains("ceiling") || name.StartsWith("glass_")) continue;
                Vector3[] verts;
                try { verts = mesh.vertices; }
                catch { unreadable++; continue; }
                if (verts == null || verts.Length == 0) { unreadable++; continue; }
                renderers++;
                var world = mr.transform.localToWorldMatrix;
                for (int i = 0; i < verts.Length; i++) verts[i] = gameplay.InverseTransformPoint(world.MultiplyPoint3x4(verts[i]));
                var mats = mr.sharedMaterials;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                    var mat = sub < mats.Length ? mats[sub] : null;
                    string matName = mat != null ? mat.name : "";
                    bool plant = PlanWords(matName, PlanPlantWords) || PlanWords(name, PlanPlantWords);
                    bool water = PlanWords(matName, PlanWaterWords);
                    var colour = PlanMaterialColor(mat, colours);
                    var tri = mesh.GetTriangles(sub);
                    for (int k = 0; k + 2 < tri.Length; k += 3)
                    {
                        Vector3 a = verts[tri[k]], b = verts[tri[k + 1]], c = verts[tri[k + 2]];
                        var n = Vector3.Cross(b - a, c - a);
                        float len = n.magnitude;
                        if (len < 1e-7f || Mathf.Abs(n.y / len) < .55f) continue;   // 只要顶面（两面都算：有的网格法线朝下）
                        float top = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                        var mid = new Vector2((a.x + b.x + c.x) / 3f, (a.z + b.z + c.z) / 3f);
                        int kind = -1, floor = 0;
                        // 屋里：先看二楼，再看一楼和土蔵
                        Room inside = null;
                        foreach (var room in rooms)
                        {
                            if (!room.r.Contains(mid)) continue;
                            float fl = FloorY(room);
                            if (top < fl + PlanFurnitureLow || top > fl + PlanFurnitureHigh) continue;
                            if (inside == null || room.group == G1) inside = room;
                        }
                        if (inside != null)
                        {
                            kind = 0;
                            floor = inside.group == G1 ? 1 : 0;
                        }
                        else if (!rooms.Any(room => room.r.Contains(mid)) && yard.Contains(mid))
                        {
                            if (water) kind = 3;
                            else if (top >= PlanGardenLow && top <= PlanGardenHigh) kind = plant ? 2 : 1;
                        }
                        if (kind < 0) continue;
                        data.Add(a.x); data.Add(a.z); data.Add(b.x); data.Add(b.z); data.Add(c.x); data.Add(c.z);
                        data.Add(top); data.Add(colour.r); data.Add(colour.g); data.Add(colour.b); data.Add(kind); data.Add(floor);
                        count++;
                    }
                }
            }
            using (var file = new BinaryWriter(File.Create(path)))
                foreach (float v in data) file.Write(v);
            Debug.Log($"[Hako Art] 小地图平面：{renderers} 个网格，{unreadable} 个读不了顶点，{colours.Count} 种材质");
            return count;
        }
    }
}
