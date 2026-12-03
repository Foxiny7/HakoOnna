using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 玄関的山伏尸体（返工 2.5，2026-12-02 定：干尸，背靠玄関钉死旧门旁边的墙坐着，腿伸出去，头垂到胸口，左手压在腿上，
    /// 锡杖断成两截，法螺贝挂在他自己的左胯；那扇门上的符纸烧焦、撕破）。
    /// <para>模型：用户给的 Tripo GLB（Source~/Yamabushi/Yamabushi.glb）→ Tools~/yamabushi_pose.py 摆姿势、烘成静态、做断锡杖 →
    /// Models/Characters/Yamabushi/Yamabushi.fbx（背在 z = 0、朝 +Z、脚底 y = 0），贴图 Textures/Characters/Yamabushi_Body.jpg（眼窝涂黑）。
    /// 模型里带 4 个空物体：Notes（他的笔记，左大腿上）、Slot_0–2（搜出来的东西放的地方：两腿之间、右大腿、右手边的地上）。</para>
    /// <para>这里做：材质、预制体（碰撞体只包身体，地上的锡杖不挡路）、场景补丁（不重新生成：烧焦的符纸换到那面门上，
    /// 把他放在门边、离门 20 cm 以外，挪到放得下、不压别的东西的地方）。玩法（像容器一样搜）是下一轮的事，这里只摆着。</para>
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        const string YamaModel = "Assets/_Art/Models/Characters/Yamabushi/Yamabushi.fbx";
        const string YamaTexture = "Assets/_Art/Textures/Characters/Yamabushi_Body.jpg";
        const string YamaMatDir = "Assets/_Art/Materials/Characters";
        const string YamaPrefabDir = "Assets/_Art/Prefabs/Characters";
        const string YamaPrefab = YamaPrefabDir + "/Yamabushi.prefab";
        /// <summary>场景里那一个的名字（Props 下面）。</summary>
        public const string YamaName = "Yamabushi_Corpse";
        /// <summary>他占的地方（本地，背 z = 0）：连锡杖。查空位用。</summary>
        static readonly Bounds YamaFootprint = new Bounds(new Vector3(0f, .5f, .58f), new Vector3(1.36f, .9f, 1.04f));
        /// <summary>背离墙面多远：衣服背后的法螺贝凸出来 3.7 cm。</summary>
        const float YamaWallGap = .04f;

        static Material YamaMat(string name, System.Action<Material> fill)
        {
            ArtKit.EnsureFolder(YamaMatDir);
            string path = $"{YamaMatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            fill(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        [MenuItem("Hako/Art/山伏：材质和预制体", priority = 22)]
        public static GameObject BuildYamabushiPrefab()
        {
            var mi = AssetImporter.GetAtPath(YamaModel) as ModelImporter;
            if (mi == null) throw new System.InvalidOperationException("没有 " + YamaModel + "（先跑 Tools~/yamabushi_pose.py --export）");
            if (mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.importAnimation || mi.animationType != ModelImporterAnimationType.None ||
                mi.importCameras || mi.importLights || mi.importNormals != ModelImporterNormals.Calculate)
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.importAnimation = false;
                mi.animationType = ModelImporterAnimationType.None;
                mi.importCameras = false;
                mi.importLights = false;
                // FBX 里带的法线在 Unity 里照出来整片发白（手电一照就过曝），让 Unity 自己算
                mi.importNormals = ModelImporterNormals.Calculate;
                mi.normalSmoothingAngle = 60f;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.SaveAndReimport();
            }
            var ti = AssetImporter.GetAtPath(YamaTexture) as TextureImporter;
            if (ti != null && ti.maxTextureSize != 2048)
            {
                ti.maxTextureSize = 2048;
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(YamaTexture);
            if (tex == null) throw new System.InvalidOperationException("贴图没导进来：" + YamaTexture);
            {
                // 看一眼导进来的贴图是不是真的（平均色应该是褐色，不是白的）
                var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(tex, rt);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var probe = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                probe.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                Color sum = Color.clear;
                foreach (var c in probe.GetPixels()) sum += c;
                Object.DestroyImmediate(probe);
                Debug.Log($"[Hako Art] 山伏贴图：{tex.width}×{tex.height} {tex.format}，平均色 {sum / 4096f}");
            }
            // 木杖用屋里旧木头的贴图（T_WoodGrain 是给细节叠用的，单独当底色太白）
            var grain = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Art/Textures/External/PolyHaven/wood_cabinet_worn_long/wood_cabinet_worn_long_diff_aged.jpg");
            var body = YamaMat("M_Yamabushi_Body", m =>
            {
                m.SetTexture("_BaseMap", tex);
                // 原贴图的法衣是米白的，比屋里的木头、灰泥亮得多，手电贴近一照就过曝（调色后发蓝白）；
                // 压到和屋里差不多暗、偏土色，像积了几十年的灰
                m.SetColor("_BaseColor", new Color(.4f, .36f, .31f));
                m.SetFloat("_Smoothness", .12f);
                m.SetFloat("_Metallic", 0f);
            });
            var wood = YamaMat("M_Yamabushi_Wood", m =>
            {
                m.SetTexture("_BaseMap", grain);
                m.SetTextureScale("_BaseMap", new Vector2(.25f, 1.5f));
                m.SetColor("_BaseColor", new Color(.62f, .5f, .4f));
                m.SetFloat("_Smoothness", .08f);
                m.SetFloat("_Metallic", 0f);
            });
            var iron = YamaMat("M_Yamabushi_Iron", m =>
            {
                m.SetTexture("_BaseMap", null);
                m.SetColor("_BaseColor", new Color(.17f, .095f, .055f));
                m.SetFloat("_Smoothness", .22f);
                m.SetFloat("_Metallic", .45f);
            });

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(YamaModel);
            var root = new GameObject("Yamabushi");
            try
            {
                var inst = Object.Instantiate(model, root.transform, false);
                inst.name = "Model";
                // 他朝 +Z：两腿之间的 Slot_0 要在前面；左大腿上的笔记在他左边（-X）
                var slot0 = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Slot_0");
                var notes = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Notes");
                if (slot0 == null || notes == null) throw new System.InvalidOperationException("模型里没有 Slot_0 / Notes");
                if (root.transform.InverseTransformPoint(slot0.position).z < 0f) inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                if (root.transform.InverseTransformPoint(notes.position).x > 0f)
                    Debug.LogError("[Hako Art] 山伏：笔记跑到他右边去了（模型左右反了？）");
                // 搜开时三样东西的名字不能叠在一起（2026-12-03 接搜索时看到的）：模型里 Slot_0（两腿之间的地上）和 Slot_1（右大腿）
                // 从前面看几乎在一处。改成：Slot_0 右大腿上，Slot_1 左膝外边的地上（右手边那个的镜像），Slot_2 右手边的地上不动。
                var slots = Enumerable.Range(0, 3)
                    .Select(i => inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Slot_" + i)).ToArray();
                if (slots.Any(s => s == null)) throw new System.InvalidOperationException("模型里没有 Slot_0–2");
                var thigh = slots[1].position;
                var right = root.transform.InverseTransformPoint(slots[2].position);
                slots[0].position = thigh;
                slots[1].position = root.transform.TransformPoint(new Vector3(-right.x, right.y, right.z));
                Bounds bodyBounds = default;
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.sharedMaterial = r.name.StartsWith("Shakujo_Wood") ? wood : r.name.StartsWith("Shakujo_Iron") ? iron : body;
                    r.shadowCastingMode = ShadowCastingMode.On;
                    r.receiveShadows = true;
                    if (r.sharedMaterial == body) bodyBounds = r.bounds;
                }
                // 只包身体：伸出去的腿和身子挡路，地上的锡杖不挡
                var col = new GameObject("Collider");
                col.transform.SetParent(root.transform, false);
                var box = col.AddComponent<BoxCollider>();
                box.center = bodyBounds.center;
                box.size = bodyBounds.size;
                // 以后搜他时站的地方（和容器一样，InteractPoint 的 forward 朝外）
                var ip = new GameObject("InteractPoint");
                ip.transform.SetParent(root.transform, false);
                ip.transform.localPosition = new Vector3(0f, 0f, bodyBounds.max.z + .35f);
                ArtKit.EnsureFolder(YamaPrefabDir);
                var saved = PrefabUtility.SaveAsPrefabAsset(root, YamaPrefab);
                Debug.Log($"[Hako Art] 山伏预制体：身体 {bodyBounds.size.x:0.00} × {bodyBounds.size.y:0.00} × {bodyBounds.size.z:0.00} m，" +
                          $"三角面 {inst.GetComponentsInChildren<MeshFilter>(true).Sum(f => f.sharedMesh.triangles.Length / 3)}");
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>批处理：补场景再拍审图。Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.HouseBlockoutGenerator.PatchYamabushiAndShoot -quit</summary>
        public static void PatchYamabushiAndShoot()
        {
            PatchYamabushi();
            ArtSnapshot.ShootYamabushi();
        }

        /// <summary>
        /// 场景补丁（不重新生成；再跑一次也一样）：玄関那面钉死旧门的符纸换成烧焦的；山伏放在门边的墙下。
        /// 门边原来摆着衝立（按房间补家具时摆的，合在 Furn_Fill_Genkan 里）：第一次跑时把它的三角面从合并网格里剪掉，
        /// 再单独画一个（Furn_Genkan_Tsuitate，网格存 Generated/Yamabushi_Tsuitate.asset）放到离正门最近的空墙下，挡块跟着挪
        /// （用户 2026-12-03：“挪衝立坐旧门边”）。重新生成场景以后要再跑一次（生成时门上的符纸已经是烧焦的，人和衝立要补）。
        /// </summary>
        [MenuItem("Hako/Art/2c 场景补丁：玄関的山伏和烧焦的符纸", priority = 23)]
        public static void PatchYamabushi()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            DM.Load();
            var prefab = BuildYamabushiPrefab();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().First(g => g.name == "House_Blockout").transform;

            // 1. 烧焦的符纸
            var face = root.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "Sealed_Genkan_Engawa_Genkan");
            if (face == null) throw new System.InvalidOperationException("场景里没有 Sealed_Genkan_Engawa_Genkan");
            var mats = face.sharedMaterials;
            int swapped = 0;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] == DM.Ofuda) { mats[i] = DM.OfudaBurnt; swapped++; }
            face.sharedMaterials = mats;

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
            var spec = Sealed.First(s => s.boardRoom == "Genkan");
            SealedWorld(spec, out float line, out float lo, out float hi);
            var room = RoomById("Genkan");
            if (room == null || !FaceEdge(room, new Opening { group = spec.group, alongX = spec.alongX, line = line }, out var e))
                throw new System.InvalidOperationException("找不到玄関那面墙");
            float fl = FloorY(room);
            var old = root.GetComponentsInChildren<Transform>(true).Where(t => t.name == YamaName || t.name == TsuitateName).ToList();
            bool cutBefore = old.Any(t => t.name == TsuitateName);
            foreach (var t in old) Object.DestroyImmediate(t.gameObject);

            // 2. 衝立：第一次把它从合并网格里剪掉，挡块先关掉，等山伏坐下以后再给它找地方
            var screenPiece = PTsuitate();
            float S = FurnitureScale;
            var screenSize = new Vector3(S * screenPiece.w, S * screenPiece.blockH, S * screenPiece.d);
            var blocker = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Blocker_Genkan_Tsuitate");
            if (blocker == null) throw new System.InvalidOperationException("场景里没有 Blocker_Genkan_Tsuitate");
            if (!cutBefore)
            {
                var fill = root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "Furn_Fill_Genkan");
                if (fill == null) throw new System.InvalidOperationException("场景里没有 Furn_Fill_Genkan");
                var box = blocker.GetComponent<BoxCollider>().bounds;
                box.Expand(.02f);
                int cut = CutTriangles(fill, box, new[] { D.Lacquer, D.Paper, D.Ink, D.ClothRed });
                if (cut == 0) throw new System.InvalidOperationException("Furn_Fill_Genkan 里在 " + box + " 找不到衝立的三角面");
                Debug.Log($"[Hako Art] 山伏：从 Furn_Fill_Genkan 剪掉衝立 {cut} 个三角面（{box}）");
            }
            blocker.gameObject.SetActive(false);
            Physics.SyncTransforms();

            var keySpots = new List<Vector3>();
            var keyRoot = root.Find("Gameplay/" + KeySpawnRoot);
            if (keyRoot != null)
                foreach (Transform g in keyRoot)
                    foreach (Transform k in g) keySpots.Add(k.position);

            // 墙上找空位：footprint 是“墙线上的那一点”坐标系里的盒子（x 沿墙、z 离墙），near 是希望靠近的点，取最近的
            (Edge wall, float s, float far)? FindSpot(string what, Vector3 near, float wallGap, Bounds local, float frontDepth, bool shunSealedDoor, List<Bounds> avoid)
            {
                float half = local.extents.x;
                var list = new List<(Edge wall, float s, float far)>();
                var skipped = new List<string>();
                foreach (var w in WallsOf(room))
                {
                    var turn = Quaternion.LookRotation(Inward(w), Vector3.up);
                    float a = Mathf.Min(w.from, w.to) + half + .05f, b = Mathf.Max(w.from, w.to) - half - .05f;
                    for (float s = a; s <= b; s += .1f)
                    {
                        // 钉死的旧门本身不能挡；别的门（正门的格子拉门在南墙上）和摆家具一样，门口两侧 0.3 m、前后 1 m 不放
                        if (shunSealedDoor && w.side == e.side && s + half > lo - .2f && s - half < hi + .2f) continue;
                        var at = OnWall(w, s, fl, wallGap);
                        var size = local.size;
                        var foot = new Bounds(at + turn * local.center, w.alongX ? size : new Vector3(size.z, size.y, size.x));
                        if (DOps.Any(o => !o.window && o.sill <= 0 && o.group == room.group &&
                                          (foot.Intersects(DoorZone(o, .3f, 1f)) || foot.Intersects(DoorFront(o))))) continue;
                        var flat = foot;
                        flat.Expand(new Vector3(.3f, 10f, .3f));
                        if (keySpots.Any(k => flat.Contains(k))) { skipped.Add($"墙 {w.side} s={s:0.00} 钥匙点"); continue; }
                        if (avoid.Any(v => v.Intersects(foot))) continue;
                        list.Add((w, s, Vector3.Distance(at + turn * local.center, near)));
                    }
                }
                var tried = new System.Text.StringBuilder();
                foreach (var c in list.OrderBy(x => x.far))
                {
                    var turn = Quaternion.LookRotation(Inward(c.wall), Vector3.up);
                    var at = OnWall(c.wall, c.s, fl, wallGap);
                    // 地面以上、离墙 6 cm 以外
                    var hits = Physics.OverlapBox(at + turn * local.center + Vector3.up * .05f, local.extents - new Vector3(0f, .05f, .06f), turn,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    if (hits.Length == 0 && frontDepth > 0f)
                        // 前面要留出站人、走路的地方
                        hits = Physics.OverlapBox(at + turn * new Vector3(0f, .75f, local.max.z + frontDepth / 2f), new Vector3(half, .7f, frontDepth / 2f), turn,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    if (hits.Length > 0)
                    {
                        if (tried.Length < 2000) tried.Append($"\n  墙 {c.wall.side} s={c.s:0.00}（离 {c.far:0.00} m）压到 " + string.Join("、", hits.Select(h => h.name)));
                        continue;
                    }
                    Debug.Log($"[Hako Art] 山伏：{what} 放在墙 {c.wall.side}（0 南 1 北 2 西 3 东；旧门在 {e.side}）s={c.s:0.00}，中心离目标 {c.far:0.00} m；" +
                              $"更近的被拒：{tried}\n  因钥匙点跳过 {skipped.Count} 处：{string.Join("、", skipped.Take(12))}");
                    return c;
                }
                Debug.LogError("[Hako Art] 山伏：玄関里放不下" + what + tried);
                return null;
            }

            // 3. 他：贴着钉死的旧门坐，腿前要有 1 m 的路
            var doorPoint = OnWall(e, (lo + hi) / 2f, fl, 0f);
            var him = FindSpot("山伏", doorPoint, T + YamaWallGap, YamaFootprint, 1f, true, new List<Bounds>());
            if (him == null) throw new System.InvalidOperationException("玄関里放不下山伏");
            var facing = Quaternion.LookRotation(Inward(him.Value.wall), Vector3.up);
            var spot = OnWall(him.Value.wall, him.Value.s, fl, T + YamaWallGap);
            var parent = root.Find("Props") ?? root;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = YamaName;
            go.transform.SetPositionAndRotation(spot, facing);
            Physics.SyncTransforms();
            // 衝立离他（连伸出去的腿和木杖）至少 0.4 m
            var hisFoot = new Bounds(spot + facing * YamaFootprint.center,
                him.Value.wall.alongX ? YamaFootprint.size : new Vector3(YamaFootprint.size.z, YamaFootprint.size.y, YamaFootprint.size.x));
            hisFoot.Expand(new Vector3(.8f, 0f, .8f));

            // 4. 衝立：离正门最近的空墙下（衝立本来就是摆在玄関正对着进门的地方），前面留 0.9 m
            var front = DOps.First(o => o.group == room.group && o.kind == DoorKind.Koshi);
            var frontPoint = front.alongX ? new Vector3(front.center, fl, front.line) : new Vector3(front.line, fl, front.center);
            var screenLocal = new Bounds(new Vector3(0f, screenSize.y / 2f, screenSize.z / 2f), screenSize);
            var place = FindSpot("衝立", frontPoint, T + FillGap, screenLocal, .9f, true, new List<Bounds> { hisFoot });
            if (place == null) throw new System.InvalidOperationException("玄関里放不下衝立");
            var we = place.Value.wall;
            float yaw = WallYaw(we);
            var kit = new Kit();
            kit.PushS(OnWall(we, place.Value.s, fl + screenPiece.lift, T + FillGap), new Vector3(0, yaw, 0), Vector3.one * S);
            screenPiece.draw(kit, new System.Random(StableHash("Genkan/Tsuitate") ^ 0x2F6B1));
            kit.Pop();
            var furnParent = root.GetComponentsInChildren<Transform>(true).First(t => t.name == "Furn_Fill_Genkan").parent;
            var screen = kit.mb.Build(furnParent, TsuitateName);
            var mesh = screen.GetComponent<MeshFilter>().sharedMesh;
            MeshBatch.Created.Remove(mesh);
            MeshPack.Compact(mesh);
            AssetDatabase.DeleteAsset(TsuitateMeshPath);
            AssetDatabase.CreateAsset(mesh, TsuitateMeshPath);
            blocker.SetPositionAndRotation(OnWall(we, place.Value.s, fl, T + FillGap + screenSize.z / 2f), Quaternion.Euler(0f, yaw, 0f));
            blocker.gameObject.SetActive(true);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Hako Art] 山伏场景补丁：符纸换了 {swapped} 处材质；他在 ({spot.x:0.00}, {spot.y:0.00}, {spot.z:0.00})，面朝 {facing * Vector3.forward}；" +
                      $"衝立在 {blocker.position}");
        }

        const string TsuitateName = "Furn_Genkan_Tsuitate";
        const string TsuitateMeshPath = "Assets/_Art/Generated/Yamabushi_Tsuitate.asset";

        /// <summary>合并网格里三个顶点都在 box 里、材质在 only 里的三角面删掉（顶点留着）。返回删掉几个。</summary>
        static int CutTriangles(MeshFilter filter, Bounds box, Material[] only)
        {
            var mesh = filter.sharedMesh;
            var mats = filter.GetComponent<MeshRenderer>().sharedMaterials;
            var v = mesh.vertices;
            var tr = filter.transform;
            int cut = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (sub >= mats.Length || !only.Contains(mats[sub])) continue;
                var tris = mesh.GetTriangles(sub);
                var keep = new List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    bool inside = box.Contains(tr.TransformPoint(v[tris[i]])) && box.Contains(tr.TransformPoint(v[tris[i + 1]])) &&
                                  box.Contains(tr.TransformPoint(v[tris[i + 2]]));
                    if (inside) { cut++; continue; }
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                if (keep.Count != tris.Length) mesh.SetTriangles(keep, sub, false);
            }
            if (cut > 0) EditorUtility.SetDirty(mesh);
            return cut;
        }
    }
}
