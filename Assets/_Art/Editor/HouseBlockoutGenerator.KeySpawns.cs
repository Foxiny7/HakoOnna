using System;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// V1.4：钥匙点，放在东西的台面上和空地上。空物体：
    ///   Gameplay/KeySpawns/&lt;区或房间&gt;/KeySpawn_&lt;区或房间&gt;_NN
    /// 组名：室外是 Forecourt / BackYard / MainGarden；屋里是房间 id（和 HouseGraph 的 rooms[].id 一样，比如 Ima、Kodomo）。
    /// 一个点也没有的区、房间不建组。
    /// 用户 2026-11-26 定：
    ///   “我希望有多个刷新点”；为放钥匙加小物件 → 不加，只用场景里现有的东西；
    ///   “室外就相对少一点，主要分布在室内就好”、“屋里也在台面上放” → 屋里每个房间也找台面（桌子、柜台、凳子、箱子……）。
    /// 用户 2026-12-01 改：“钥匙点能不能多加一点，空旷的地面也能加”（原来 2026-11-26 定的“只放台面上、不放地上”不再适用）：
    ///   原因是钥匙点太少，每局都容易在同一个地方找到钥匙；改成台面 + 空地上一共 220 个左右。同一天又说“院子也可以加钥匙点”：院子 60 个，约占四分之一出头。
    ///   改版文档 7.5：箱钥匙只放钥匙点（不进容器），一局 40–50 把 + 房间、庭园钥匙最多 4 把，约 220 个点时每个点一局约两成的机会有钥匙。
    /// 位置 = 钥匙躺着的那个面上的点；朝向 = 钥匙（连木牌）的长边方向，挑的是整把钥匙都躺得下的角度。
    /// 程序在这里生成 GroundItem，照 DropGroundRpc 往上抬 5 cm。每个点最多放一把（V1.4 3.6）。
    ///
    /// 生成场景的最后自动找台面、挑点（全部用场景里现成的东西量，不靠手写坐标）：
    /// <list type="bullet">
    /// <item>看得见的面：给网格临时加 MeshCollider（第 31 层，量完就删），每 10 cm 从这一层地面往上 1.3 m 往下打。
    ///   先碰到的面离地 0.2–1.1 m、是平的、不是水面、不是叶子 / 草；平贴的落叶、苔藓、污渍贴花穿过去不算。
    ///   一样高（2 cm 内）连成一片的算一个台面，一个台面最多一个点，从台面中间往外试。屋里超过 3 m² 的一片当地板，不放。</item>
    /// <item>放得下钥匙：钥匙连木牌约 27 × 8 cm（第 2 批的模型也按这个大小：以点为中心，沿本地 x 轴躺着），四周再各留 1 cm。
    ///   钥匙是硬的，搁在这块地方最高的地方（不陷进坐垫中间的凹处、米袋的绳箍里），最低的地方不比它低 1.5 cm 以上。
    ///   从随手一放的角度开始，每次转 30°，12 个角度都试；放得下的角度里，先用站的地方能侧着看（看得到整个长边）的，没有就用第一个看得清的。</item>
    /// <item>钥匙上面 2–28 cm 没有看得见的东西（叶子、盆栽边、杂物；保证看得清），0.45 m 内没有碰撞体（准星的射线先碰到碰撞体就捡不到，NetworkPlayer.LookTarget）。
    ///   台面在这件东西自己的挡块（Blocker_*）里面时，把挡块降到和台面一样高：只改碰撞体，降完至少还有 0.2 m 高，人迈不上去（台阶 0.15 m）。</item>
    /// <item>1.3 m 以内有站得下人的地方（室外：同一个区、不在屋里；屋里：同一个房间、站在这个房间的地板上；按 Explorer 的胶囊体），
    ///   从那里眼睛的高度（1.45 m）够得着（2.3 m，SearchReach 2.5 留余量），中间没有碰撞体，也没有看得见的东西挡着；
    ///   整把钥匙看得清：沿钥匙五个点，1 cm 粗的视线碰不到东西（不被人偶、柜子侧板、缝纫机底座挡住一半，不是擦边才看得到一条缝）。</item>
    /// <item>室外：离竹篱笆 1 m 以上，离围墙 0.5 m 以上，不在池塘里；可以挨着房子。
    ///   屋里：楼梯间不放；保险箱、仏坛、座敷的床の間（运行时换模型）旁边不放；容器顶上不放（容器是玩法物体，盖子会动）。
    ///   踩脚的东西不算台面：门口的踏步（ThresholdStep*）、縁側玻璃门外的沓脱石（ShoeStone）。
    ///   不会随手放钥匙的东西也不放：行灯顶上、梯子横档上搭的布（2026-11-26 审图后去掉）。</item>
    /// <item>空地上（2026-12-01）：每个房间按 0.45 m、院子按 0.8 m 的网格（每格错开一点，不排成一行一行）往下打，
    ///   先碰到的面就是这一层的地面（屋里地板 / 榻榻米上 3 cm 以内，院子 -5 – +12 cm）才算：头上有桌面、树冠、草叶的地方不算。
    ///   放得下、上面空着、够得着、看得清的检查和台面一样。另外离墙 0.35 m 以上，
    ///   门口（有门、没门的开口和縁側的玻璃拉门，门两边各 0.9 m）、楼梯口、容器四周 0.7 m、
    ///   玩法物体（廊灯、井、焚烧炉、大门、保险箱、仏坛、暗门候选的地毯）四周 0.6 m、探索者出生点和大门口 1.5 m 以内不放。
    ///   院子里离围墙 0.8 m、离竹篱笆 1 m、离房子 0.6 m 以上。</item>
    /// <item>挑点：屋里每个房间按面积每 7.5 m² 一个（2–12 个），走廊每 4 m 长一个；室外门前 12、后院 30、主庭园 18（院子的密度比屋里低）。
    ///   先挑最大的台面，以后每次挑离已选的点最远的（最多算 8 m）；台面上的点加 1 分（比空地上顺手一点），台面大、高度顺手（离地 0.35–0.95 m）再加一点；
    ///   同一个区 / 房间里点和点之间至少 1.5 m。</item>
    /// </list>
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        public const string KeySpawnRoot = "KeySpawns";
        public static readonly string[] KeyAreas = { "Forecourt", "BackYard", "MainGarden" };
        static readonly string[] KeyAreaLabels = { "门前", "后院", "主庭园" };
        /// <summary>
        /// 室外每区最多几个（和 KeyAreas 同顺序：门前、后院、主庭园）。2026-11-26 用户：室外少一点、主要在屋里（当时 12 / 12 / 12，台面不够只有 4 个）；
        /// 2026-12-01 加空地上的点时先给 8 / 12 / 10，用户看了以后说“院子也可以加钥匙点”，翻倍到 12 / 30 / 18（一共 60，院子的密度还是比屋里低）。
        /// </summary>
        static readonly int[] KeyAreaCaps = { 12, 30, 18 };
        const int KeySpotsRoomMin = 2, KeySpotsRoomMax = 12;
        const float KeyRoomAreaPerSpot = 7.5f, KeyCorridorPerSpot = 4f;
        /// <summary>空地上的点：取样网格（屋里 / 院子）、离墙多远、算地面的高度（离这一层地面；屋里榻榻米比地板高 6.5 mm）。</summary>
        const float KeyFloorStepIn = .45f, KeyFloorStepOut = .8f, KeyFloorWallIn = .35f;
        const float KeyFloorBelow = .05f, KeyFloorUpIn = .03f, KeyFloorUpOut = .12f;
        /// <summary>台面上的点挑的时候加的分（比空地上顺手一点）。</summary>
        const float KeyTopBonus = 1f;
        const float KeySpotGap = 1.5f, KeyRayUp = 1.3f, KeyMinHeight = .2f, KeyMaxHeight = 1.1f;
        const float KeyScanStep = .1f, KeyFlatTol = .015f, KeyFloorLike = 3f;
        // Explorer.prefab 的 CharacterController（半径 0.22、高 1.65、台阶 0.15）和 GameConfig（眼高 1.45、SearchReach 2.5）
        const float KeyPlayerRadius = .24f, KeyPlayerHeight = 1.65f, KeyEye = 1.45f, KeyReach = 2.3f;
        const int KeyProbeLayer = 31;
        const int KeyProbeMask = 1 << KeyProbeLayer;
        const int KeySolidMask = Physics.DefaultRaycastLayers & ~KeyProbeMask;

        /// <summary>钥匙连木牌的占地（以点为中心、沿本地 x 轴，27 × 8 cm 四周各留 1 cm）上取的点：四个角和四条边的中点。</summary>
        static readonly Vector2[] KeyFoot =
        {
            new Vector2(-.145f, -.05f), new Vector2(-.145f, .05f), new Vector2(.145f, -.05f), new Vector2(.145f, .05f),
            new Vector2(0f, -.05f), new Vector2(0f, .05f), new Vector2(-.145f, 0f), new Vector2(.145f, 0f),
        };
        /// <summary>钥匙上面要空着的盒子（半边长；底在台面上 2 cm，顶在 28 cm）。</summary>
        static readonly Vector3 KeyClearHalf = new Vector3(.15f, .13f, .055f);
        /// <summary>踩脚的东西不算台面（用户：不放地上、踏石上）：门口的踏步（式台）、縁側玻璃门外的沓脱石。</summary>
        static readonly string[] KeyStepNames = { "ThresholdStep", "ShoeStone" };
        /// <summary>不会随手放钥匙的东西（2026-11-26 审图后去掉）：行灯顶上、梯子横档上搭的布。</summary>
        static readonly string[] KeyNotOn = { "Andon", "Ladder" };
        /// <summary>
        /// 从站的地方要看得清整把钥匙：沿本地 x 轴 ±12、±6、0 cm 五个点，各瞄钥匙顶面（台面上 0.6 cm），视线按 1 cm 粗算（球扫），
        /// 擦着别的东西边过去的不算看得清；快到钥匙时视线离台面不到 1.2 cm 就停（那是钥匙自己躺的地方）。
        /// 2026-11-26 审图：人偶、柜子侧板挡住一半的点去掉；缝纫机底座后面那个点，细线瞄过去离底座边只有 6 mm，画面里钥匙只露一条缝。
        /// </summary>
        const float KeyEndReach = .12f, KeySeeUp = .006f, KeySeeClear = .01f, KeySeeShort = .012f;
        /// <summary>
        /// 侧着看：站的地方看过去，视线和钥匙长边夹角 45° 以上（|sin| ≥ 0.7），看得到环、杆、齿整个长边。
        /// 顺着长边看只看到一头，远一点就是一小块（2026-11-26 审图：台所灶台那个点）。放钥匙的角度先挑能侧着看的。
        /// </summary>
        const float KeySideOn = .7f;
        /// <summary>钥匙是硬的：从台面上 8 cm 往下扫一块钥匙大小的薄板，碰到的第一处（占地范围里最高的地方）就是钥匙搁的高度。坐垫中间的凹处、米袋的绳箍不会把钥匙吃进去（2026-11-26 审图）。</summary>
        static readonly Vector3 KeyRestHalf = new Vector3(.145f, .002f, .05f);
        const float KeyRestCast = .08f;

        /// <summary>挑好的点（审图截图用）。zone = 组名；level：out = 室外，1F（含土蔵）/ 2F；floor = 这一层地面的高度；view = 确认过看得到钥匙的眼睛位置。</summary>
        internal sealed class KeySpotInfo
        {
            public string zone, label, level, name, surface;
            public Vector3 pos, view;
            public float yaw, floor;
            public bool onFloor; // 空地上（不是台面上）
        }

        internal static readonly List<KeySpotInfo> KeySpots = new List<KeySpotInfo>();

        sealed class KeyZone
        {
            public string id, label, level;
            public Room room;   // null = 室外
            public float floor; // 这一层地面的高度
            public int cap;
            public bool Indoor => room != null;
        }

        sealed class KeyTop
        {
            public KeyZone zone;
            public readonly List<Vector2> cells = new List<Vector2>();
            public float height, size; // 平均高度（世界）、面积（m²）
            public Vector2 center;
        }

        sealed class KeyCandidate
        {
            public KeyZone zone;
            public string surface;
            public Vector3 pos, view;
            public float yaw, topArea;
            public bool onFloor; // 空地上
            public readonly List<BoxCollider> lower = new List<BoxCollider>(); // 要降到台面高的挡块（这件东西自己的）
            public Vector2 Flat => new Vector2(pos.x, pos.z);
        }

        struct KeySurface
        {
            public Vector3 point;
            public MeshRenderer renderer;
            public string material;
        }

        static readonly Dictionary<Collider, (MeshRenderer r, Mesh m)> keyProbes = new Dictionary<Collider, (MeshRenderer, Mesh)>();
        static readonly List<Bounds> keyNoGo = new List<Bounds>();

        /// <summary>
        /// 这个点（x, z）属于哪个室外的区；在屋里、墙根、篱笆根、池塘里返回 null。
        /// wallIn：离围墙至少多远；fenceIn：离竹篱笆至少多远（篱笆另一边看得见、够不着的点不要）；houseEdge：离房子至少多远。
        /// </summary>
        static string KeyAreaAt(float x, float z, float wallIn = .8f, float fenceIn = .6f, float houseEdge = .6f)
        {
            var fence = RoomById("Fence");
            if (fence == null) return null;
            var fr = fence.r;
            if (x < fr.xMin + wallIn || x > fr.xMax - wallIn || z < fr.yMin + wallIn || z > fr.yMax - wallIn) return null;
            foreach (var room in DRooms)
            {
                if (room.id == "Fence" || room.group == G1) continue;
                var r = room.r;
                if (x > r.xMin - houseEdge && x < r.xMax + houseEdge && z > r.yMin - houseEdge && z < r.yMax + houseEdge) return null;
            }
            // 竹篱笆（Garden.cs）：门前 | 主庭园（x = 10.92，z < 0）、门前 | 西侧（z = 0，x < 0）、主庭园东侧 | 后院（z = 20.02，x > 37.31）
            if (z < 0f && Mathf.Abs(x - 10.92f) < fenceIn) return null;
            if (x < 0f && Mathf.Abs(z) < fenceIn) return null;
            if (x > 37.31f && Mathf.Abs(z - 20.02f) < fenceIn) return null;
            // 池塘（中心 (15, -6.7)，半径 2.8 × 2.0，岸边的石头再留 0.7 m）
            float px = (x - 15f) / 3.5f, pz = (z + 6.7f) / 2.7f;
            if (px * px + pz * pz < 1f) return null;
            if (z < 0f) return x < 10.92f ? "Forecourt" : "MainGarden";
            if (x > 37.31f && z < 20.02f) return "MainGarden";
            return "BackYard"; // 后院连着西侧
        }

        /// <summary>钥匙点找台面用的区：离围墙 0.5 m、离竹篱笆 1 m 以上，可以挨着房子（0.1 m）。</summary>
        static string KeyTopAreaAt(float x, float z) => KeyAreaAt(x, z, .5f, 1f, .1f);

        /// <summary>点 (x, z) 在不在这个区 / 房间里能放钥匙的范围（屋里：房间里面，不在保险箱、仏坛、床の間旁边）。</summary>
        static bool KeyInZone(KeyZone zone, float x, float z)
        {
            if (!zone.Indoor) return KeyTopAreaAt(x, z) == zone.id;
            var r = zone.room.r;
            if (x <= r.xMin + .02f || x >= r.xMax - .02f || z <= r.yMin + .02f || z >= r.yMax - .02f) return false;
            foreach (var b in keyNoGo)
                if (x > b.min.x && x < b.max.x && z > b.min.z && z < b.max.z && zone.floor + KeyRayUp > b.min.y && zone.floor < b.max.y) return false;
            return true;
        }

        static List<KeyZone> KeyZones()
        {
            var zones = new List<KeyZone>();
            for (int i = 0; i < KeyAreas.Length; i++)
                zones.Add(new KeyZone { id = KeyAreas[i], label = KeyAreaLabels[i], level = "out", floor = 0f, cap = KeyAreaCaps[i] });
            foreach (var room in DRooms)
            {
                if (room.group == GFence || !room.hasFloor || IsStairRoom(room) || room.id == "Kaidan" || room.id == "UraKaidan") continue;
                // 走廊按长度（每 4 m 一个），房间按面积（每 7.5 m² 一个，2–12 个）
                int cap = IsCorridor(room) ? Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(room.r.width, room.r.height) / KeyCorridorPerSpot))
                    : Mathf.Clamp(Mathf.RoundToInt(room.r.width * room.r.height / KeyRoomAreaPerSpot), KeySpotsRoomMin, KeySpotsRoomMax);
                zones.Add(new KeyZone { id = room.id, label = room.label, level = room.group == G1 ? "2F" : "1F", room = room, floor = FloorY(room), cap = cap });
            }
            return zones;
        }

        static void BuildKeySpawns(Transform gameplay)
        {
            KeySpots.Clear();
            var root = gameplay.parent;
            var probes = BuildKeyProbes(root, gameplay);
            try
            {
                CollectKeyNoGo(root);
                PickKeySpawns(gameplay);
            }
            finally
            {
                foreach (var p in probes)
                    if (p != null) Object.DestroyImmediate(p);
                keyProbes.Clear();
                Physics.SyncTransforms();
            }
        }

        /// <summary>
        /// 试跑：打开存好的场景，把钥匙点删掉重新挑一遍，只看日志、不保存（调钥匙点的规则用，不用整个场景重新生成）。
        /// 存好的场景里上次挑中的挡块已经降过了，这次照样挑得到。
        /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.HouseBlockoutGenerator.DryRunKeySpawns -quit
        /// </summary>
        public static void DryRunKeySpawns()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            P = Palette.Load();
            DRooms = DefineRooms(P);
            var gameplay = GameObject.Find("House_Blockout/Gameplay").transform;
            var old = gameplay.Find(KeySpawnRoot);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Physics.SyncTransforms();
            BuildKeySpawns(gameplay);
        }

        /// <summary>
        /// 查一个钥匙点（审图用）：打开存好的场景，临时加探针，把这个点正下方的面、每个站位的检查结果写进日志，不保存。
        /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.HouseBlockoutGenerator.DebugKeySpot -keySpot KeySpawn_Nando_02 -quit
        /// </summary>
        public static void DebugKeySpot()
        {
            var args = Environment.GetCommandLineArgs();
            int ai = Array.IndexOf(args, "-keySpot");
            string name = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : null;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            P = Palette.Load();
            DRooms = DefineRooms(P);
            var gameplay = GameObject.Find("House_Blockout/Gameplay").transform;
            Transform spot = null;
            foreach (var t in gameplay.Find(KeySpawnRoot).GetComponentsInChildren<Transform>())
                if (t.name == name) spot = t;
            KeyZone zone = null;
            if (spot != null)
                foreach (var z in KeyZones())
                    if (z.id == spot.parent.name) zone = z;
            if (zone == null) { Debug.LogError($"[KeyDebug] 场景里没有钥匙点 {name}（命令行加 -keySpot KeySpawn_<组>_NN）"); return; }
            var probes = BuildKeyProbes(gameplay.parent, gameplay);
            try
            {
                CollectKeyNoGo(gameplay.parent);
                var p = spot.position;
                float yaw = spot.eulerAngles.y;
                Debug.Log($"[KeyDebug] {name} 位置 {p:F3} 朝向 {yaw:F0}° 组 {zone.id} 地面 {zone.floor:F3}");
                foreach (var h in Physics.RaycastAll(p + Vector3.up * .5f, Vector3.down, 1f, KeyProbeMask, QueryTriggerInteraction.Ignore))
                    Debug.Log($"[KeyDebug] 正下方的面 {ProbeName(h.collider)} y {h.point.y:F3} 法线 {h.normal:F2}");
                var near = new Bounds(p, Vector3.one * .8f);
                var probed = new HashSet<Renderer>();
                foreach (var info in keyProbes.Values) probed.Add(info.r);
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (r.bounds.Intersects(near))
                        Debug.Log($"[KeyDebug] 附近的网格 {UnityEditor.AnimationUtility.CalculateTransformPath(r.transform, null)} ({r.GetType().Name}, enabled {r.enabled}, active {r.gameObject.activeInHierarchy}, 探针 {probed.Contains(r)}) bounds {r.bounds.min:F2}–{r.bounds.max:F2}");
                KeyReachable(p, yaw, zone, out var view, out _, msg => Debug.Log("[KeyDebug] " + msg));
                Debug.Log($"[KeyDebug] 截图用的站位（第一个合格的）{view:F3}");
            }
            finally
            {
                foreach (var g in probes)
                    if (g != null) Object.DestroyImmediate(g);
                keyProbes.Clear();
            }
        }

        /// <summary>给院子和屋里看得见的网格临时加碰撞体（子物体，矩阵和网格完全一致；DontSave，量完就删）。玩法物体、灯、容器不加。</summary>
        static List<GameObject> BuildKeyProbes(Transform root, Transform gameplay)
        {
            keyProbes.Clear();
            var probes = new List<GameObject>();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.gameObject.layer == KeyProbeLayer)
                    Debug.LogWarning($"[Hako Art] 钥匙点：{c.name} 已经在第 {KeyProbeLayer} 层，会被当成“看得见的面”");
            var fr = RoomById("Fence").r;
            // 院子 + 房子：地面下 1 m 到二楼的台面以上（二楼地板 4.15 + 1.3）
            var area = new Bounds(new Vector3(fr.center.x, 2.5f, fr.center.y), new Vector3(fr.width + 2f, 7f, fr.height + 2f));
            var lighting = root.Find("Lighting");
            var containers = root.Find("Containers");
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || r.transform.IsChildOf(gameplay)) continue;
                if (lighting != null && r.transform.IsChildOf(lighting)) continue;
                if (containers != null && r.transform.IsChildOf(containers)) continue;
                if (!r.bounds.Intersects(area)) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3) continue;
                var go = new GameObject("_KeyProbe") { layer = KeyProbeLayer, hideFlags = HideFlags.DontSave };
                go.transform.SetParent(r.transform, false);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                keyProbes[mc] = (r, mf.sharedMesh);
                probes.Add(go);
            }
            Physics.SyncTransforms();
            return probes;
        }

        /// <summary>屋里不放钥匙的地方：保险箱、仏坛（玩法物体，放旁边容易看成和它们有关）、座敷的床の間（运行时换模型）。</summary>
        static void CollectKeyNoGo(Transform root)
        {
            keyNoGo.Clear();
            var all = root.GetComponentsInChildren<Transform>(true);
            foreach (var (name, pad) in new[] { ("Safe_Kinko", .6f), ("MemorialPoint_Butsudan", .8f), ("Zashiki_Tokonoma", .3f) })
            {
                int n = 0;
                foreach (var t in all)
                {
                    if (t.name != name) continue;
                    var b = new Bounds(t.position, Vector3.zero);
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true)) b.Encapsulate(r.bounds);
                    b.Expand(new Vector3(pad * 2f, .4f, pad * 2f));
                    keyNoGo.Add(b);
                    n++;
                    Debug.Log($"[Hako Art] 钥匙点：{name} 旁边不放（x {b.min.x:F2}–{b.max.x:F2}，z {b.min.z:F2}–{b.max.z:F2}，y {b.min.y:F2}–{b.max.y:F2}）");
                }
                if (n == 0) Debug.LogWarning($"[Hako Art] 钥匙点：场景里没找到 {name}，它旁边就不避开了");
            }
        }

        /// <summary>空地上不放的地方（平面范围；upper = 二楼）。</summary>
        static readonly List<(Rect r, bool upper, string what)> keyFloorNoGo = new List<(Rect, bool, string)>();

        /// <summary>
        /// 空地上不放钥匙的地方（2026-12-01）：门口（有门、没门的开口，縁側的玻璃拉门 V1.4 能开，也算；门两边各 0.9 m）、楼梯间四周 0.6 m、
        /// 容器四周 0.7 m（开箱的人站的地方，也免得看成从箱子里掉出来的）、玩法物体四周 0.6 m（廊灯、井、焚烧炉、保险箱、仏坛、暗门候选的地毯……）、
        /// 探索者出生点和大门口 1.5 m（开场站人的地方）。
        /// </summary>
        static void CollectKeyFloorNoGo(Transform gameplay)
        {
            keyFloorNoGo.Clear();
            var tooBig = new List<string>();
            // 只认网格和实心碰撞体：粒子（灯焰、焚烧炉的烟）、线（井绳）、大范围的触发器的 bounds 比东西本身大得多，会把整个房间都挡掉
            void Add(Bounds b, float pad, string what)
            {
                if (b.size.x > 4f || b.size.z > 4f) { tooBig.Add($"{what} {b.size.x:F1} × {b.size.z:F1} m"); return; }
                keyFloorNoGo.Add((Rect.MinMaxRect(b.min.x - pad, b.min.z - pad, b.max.x + pad, b.max.z + pad), b.center.y > 3.5f, what));
            }
            bool Solid(Renderer r) => r is MeshRenderer || r is SkinnedMeshRenderer;
            foreach (var o in DefineOpenings())
            {
                if (o.window && !o.glass) continue;
                float line = o.line * PlanScale, c = o.center * PlanScale, half = o.width / 2f + .3f;
                var r = o.alongX ? Rect.MinMaxRect(c - half, line - .9f, c + half, line + .9f) : Rect.MinMaxRect(line - .9f, c - half, line + .9f, c + half);
                keyFloorNoGo.Add((r, o.group == G1, o.glass ? "玻璃拉门口" : "门口"));
            }
            foreach (var room in DRooms)
                if (IsStairRoom(room) || room.id == "Kaidan" || room.id == "UraKaidan")
                {
                    var r = room.r;
                    keyFloorNoGo.Add((Rect.MinMaxRect(r.xMin - .6f, r.yMin - .6f, r.xMax + .6f, r.yMax + .6f), room.group == G1, "楼梯口"));
                }
            var containers = gameplay.parent.Find("Containers");
            if (containers != null)
                foreach (Transform c in containers)
                {
                    var rs = Array.FindAll(c.GetComponentsInChildren<Renderer>(true), Solid);
                    if (rs.Length == 0) { Add(new Bounds(c.position, Vector3.zero), 1f, $"容器旁边（{c.name}）"); continue; }
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    Add(b, .7f, $"容器旁边（{c.name}）");
                }
            var skip = new HashSet<string> { "HouseGraph", "RoomVantages", "HouseMapProxy", KeySpawnRoot };
            foreach (Transform g in gameplay)
            {
                if (skip.Contains(g.name)) continue;
                bool wide = g.name == "ExplorerSpawnPoints" || g.name == "EscapeZone_Gate" || g.name == "Gate_Main";
                float pad = wide ? 1.5f : .6f;
                string what = wide ? "出生点 / 大门口" : $"玩法物体旁边（{g.name}）";
                foreach (var t in g.GetComponentsInChildren<Transform>(true))
                {
                    bool solid = false;
                    foreach (var r in t.GetComponents<Renderer>()) if (Solid(r)) { Add(r.bounds, pad, what); solid = true; }
                    foreach (var col in t.GetComponents<Collider>()) if (!col.isTrigger) { Add(col.bounds, pad, what); solid = true; }
                    if (!solid && t.childCount == 0) Add(new Bounds(t.position, Vector3.zero), pad, what);
                }
            }
            Debug.Log($"[Hako Art] 钥匙点：空地上不放的范围 {keyFloorNoGo.Count} 块（门口、楼梯口、容器、玩法物体、出生点）");
            if (tooBig.Count > 0) Debug.LogWarning($"[Hako Art] 钥匙点：这些东西的范围超过 4 m，没算进空地上不放的范围：{string.Join("，", tooBig)}");
        }

        static bool KeyFloorBlocked(KeyZone zone, float x, float z, out string why)
        {
            bool upper = zone.Indoor && zone.room.group == G1;
            foreach (var (r, up, what) in keyFloorNoGo)
                if (up == upper && r.Contains(new Vector2(x, z))) { why = what; return true; }
            why = null;
            return false;
        }

        /// <summary>空地上取样：rect 里按 step 的网格，每格在格子里错开一点（固定种子，每次生成一样），不排成一行一行。</summary>
        static IEnumerable<Vector2> KeyFloorSamples(Rect rect, float step, string seed)
        {
            int h = 17;
            foreach (char ch in seed) h = h * 31 + ch;
            var rng = new System.Random(h);
            for (float z = rect.yMin + step / 2f; z < rect.yMax; z += step)
                for (float x = rect.xMin + step / 2f; x < rect.xMax; x += step)
                    yield return new Vector2(x + ((float)rng.NextDouble() - .5f) * step * .6f, z + ((float)rng.NextDouble() - .5f) * step * .6f);
        }

        static void PickKeySpawns(Transform gameplay)
        {
            CollectKeyLandmarks();
            var zones = KeyZones();
            var outdoor = new Dictionary<string, KeyZone>();
            foreach (var z in zones) if (!z.Indoor) outdoor[z.id] = z;

            // 1–2. 每 10 cm 往下打一条，记下离地 0.2–1.1 m 的面，一样高、挨着的连成一片台面
            int scanned = 0, raised = 0;
            var tops = new List<KeyTop>();
            var fence = RoomById("Fence").r;
            ScanKeyTops(fence, (x, z) => KeyTopAreaAt(x, z) is string a ? outdoor[a] : null, tops, ref scanned, ref raised);
            foreach (var z in zones)
                if (z.Indoor) ScanKeyTops(z.room.r, (x, y) => KeyInZone(z, x, y) ? z : null, tops, ref scanned, ref raised);

            // 3. 每片台面从中间往外试，第一个合格的格子就是这片台面的点
            var candidates = new List<KeyCandidate>();
            var fails = new Dictionary<string, int>();
            var failList = new List<string>();
            int floorLike = 0;
            foreach (var top in tops)
            {
                string where = $"{top.zone.id} ({top.center.x:F1}, {top.height:F2}, {top.center.y:F1}) 离地 {top.height - top.zone.floor:F2} m {top.size:F2} m²";
                if (top.zone.Indoor && top.size > KeyFloorLike)
                {
                    floorLike++;
                    failList.Add($"{where} {KeySurfaceName(top.center.x, top.center.y, top.zone)}：一大片，当地板");
                    continue;
                }
                var c = top.center;
                top.cells.Sort((a, b) => (a - c).sqrMagnitude.CompareTo((b - c).sqrMagnitude));
                KeyCandidate found = null;
                string why = "太小";
                for (int t = 0; t < top.cells.Count && t < 30; t++)
                {
                    found = TestKeySpot(top.zone, top.cells[t].x, top.cells[t].y, out why);
                    if (found != null) break;
                }
                if (found == null)
                {
                    string reason = why.Split('（')[0];
                    fails[reason] = fails.TryGetValue(reason, out int n) ? n + 1 : 1;
                    if (top.size >= (top.zone.Indoor ? .05f : .03f))
                    {
                        string near = top.zone.Indoor ? KeySurfaceName(top.cells[0].x, top.cells[0].y, top.zone)
                            : NearestKeyLandmark(new Vector3(c.x, top.height, c.y), 2f) is string lm ? "靠着 " + lm : "";
                        failList.Add($"{where} {near}：{why}");
                    }
                    continue;
                }
                found.topArea = top.size;
                candidates.Add(found);
            }
            int topCandidates = candidates.Count;

            // 3b. 空地上（2026-12-01 用户：“空旷的地面也能加”）：每个房间 / 院子按网格（每格错开一点）往下打，先碰到的就是地面才算
            CollectKeyFloorNoGo(gameplay);
            int floorTried = 0;
            var floorFails = new Dictionary<string, int>();
            var zoneFails = new Dictionary<KeyZone, Dictionary<string, int>>(); // 每个房间 / 区不合格的原因（带东西的名字），日志里列最多的几条
            void TryFloor(KeyZone zone, Vector2 at)
            {
                floorTried++;
                string why;
                var k = KeyFloorBlocked(zone, at.x, at.y, out why) ? null : TestKeySpot(zone, at.x, at.y, out why, true);
                if (k == null)
                {
                    string reason = why.Split('（')[0];
                    floorFails[reason] = floorFails.TryGetValue(reason, out int n) ? n + 1 : 1;
                    if (!zoneFails.TryGetValue(zone, out var zf)) zoneFails[zone] = zf = new Dictionary<string, int>();
                    zf[why] = zf.TryGetValue(why, out int m) ? m + 1 : 1;
                    return;
                }
                candidates.Add(k);
            }
            foreach (var zone in zones)
            {
                if (!zone.Indoor) continue;
                var r = zone.room.r;
                var inner = Rect.MinMaxRect(r.xMin + KeyFloorWallIn, r.yMin + KeyFloorWallIn, r.xMax - KeyFloorWallIn, r.yMax - KeyFloorWallIn);
                foreach (var at in KeyFloorSamples(inner, KeyFloorStepIn, zone.id))
                    if (KeyInZone(zone, at.x, at.y)) TryFloor(zone, at);
            }
            foreach (var at in KeyFloorSamples(fence, KeyFloorStepOut, "outdoor"))
                if (KeyAreaAt(at.x, at.y, .8f, 1f, .6f) is string a) TryFloor(outdoor[a], at);

            // 4. 每个区 / 房间挑点
            var spawns = ArtKit.Empty(gameplay, KeySpawnRoot, Vector3.zero);
            var lowered = new Dictionary<BoxCollider, float>();
            var summaryOut = new List<string>();
            var summaryIn = new List<string>();
            int indoorCount = 0, outdoorCount = 0, totalTop = 0;
            foreach (var zone in zones)
            {
                var pool = candidates.FindAll(k => k.zone == zone);
                int validTop = pool.FindAll(k => !k.onFloor).Count, validFloor = pool.Count - validTop;
                var chosen = new List<KeyCandidate>();
                while (chosen.Count < zone.cap && pool.Count > 0)
                {
                    KeyCandidate best = null;
                    float bestScore = float.MinValue;
                    foreach (var k in pool)
                    {
                        float gap = float.MaxValue;
                        foreach (var s in chosen) gap = Mathf.Min(gap, Vector2.Distance(k.Flat, s.Flat));
                        if (gap < KeySpotGap) continue;
                        // 同一个挡块只能降到一个高度
                        bool clash = false;
                        foreach (var b in k.lower)
                            if (lowered.TryGetValue(b, out float ly) && Mathf.Abs(ly - k.pos.y) > .005f) clash = true;
                        if (clash) continue;
                        float h = k.pos.y - zone.floor;
                        float bonus = k.onFloor ? 0f : KeyTopBonus + Mathf.Min(k.topArea, .5f) * 2f + (h >= .35f && h <= .95f ? .5f : 0f);
                        float score = chosen.Count == 0 ? bonus : Mathf.Min(gap, 8f) + bonus;
                        if (score > bestScore) { bestScore = score; best = k; }
                    }
                    if (best == null) break;
                    chosen.Add(best);
                    pool.Remove(best);
                    foreach (var b in best.lower) lowered[b] = best.pos.y;
                }
                if (chosen.Count > 0)
                {
                    var group = ArtKit.Empty(spawns, zone.id, Vector3.zero);
                    for (int i = 0; i < chosen.Count; i++)
                    {
                        var c = chosen[i];
                        string name = $"KeySpawn_{zone.id}_{i + 1:00}";
                        var t = ArtKit.Empty(group, name, c.pos);
                        t.rotation = Quaternion.Euler(0f, c.yaw, 0f);
                        KeySpots.Add(new KeySpotInfo
                        {
                            zone = zone.id, label = zone.label, level = zone.Indoor ? (zone.room.group == G1 ? "2F" : "1F") : "out",
                            name = name, pos = c.pos, view = c.view, yaw = c.yaw, floor = zone.floor, surface = c.surface, onFloor = c.onFloor,
                        });
                    }
                }
                int onTop = chosen.FindAll(k => !k.onFloor).Count;
                string line = $"{zone.id} {chosen.Count}/{zone.cap}（台面 {onTop}、地上 {chosen.Count - onTop}；合格的台面 {validTop}、空地 {validFloor}）";
                if (zone.Indoor)
                {
                    indoorCount += chosen.Count;
                    summaryIn.Add($"{zone.label} {line}");
                }
                else
                {
                    outdoorCount += chosen.Count;
                    summaryOut.Add(line);
                }
                if (chosen.Count < zone.cap)
                    Debug.LogWarning($"[Hako Art] 钥匙点：{zone.label} {zone.id} 只挑到 {chosen.Count}/{zone.cap} 个（合格的台面 {validTop}、空地 {validFloor}，点和点之间至少 {KeySpotGap} m）");
                totalTop += onTop;
            }

            // 5. 挑中的点在挡块里面的，把挡块降到台面
            var lowerLog = new List<string>();
            foreach (var kv in lowered)
            {
                float was = kv.Key.size.y;
                SetBlockerTop(kv.Key, kv.Value);
                lowerLog.Add($"{kv.Key.name} {was:F2} → {kv.Key.size.y:F2} m");
            }
            Physics.SyncTransforms();

            var reasons = new List<string>();
            foreach (var kv in fails) reasons.Add($"{kv.Key} {kv.Value}");
            var floorReasons = new List<string>();
            foreach (var kv in floorFails) floorReasons.Add($"{kv.Key} {kv.Value}");
            Debug.Log($"[Hako Art] V1.4 钥匙点（台面上 + 空地上）：一共 {KeySpots.Count} 个，屋里 {indoorCount}、室外 {outdoorCount}；台面上 {totalTop}、地上 {KeySpots.Count - totalTop}");
            Debug.Log($"[Hako Art]   台面：扫了 {scanned} 格，离地 0.2–1.1 m 的 {raised} 格，连成 {tops.Count} 片台面（屋里当地板的 {floorLike} 片），合格 {topCandidates} 片；" +
                      $"不合格的原因：{string.Join("，", reasons)}");
            Debug.Log($"[Hako Art]   空地：试了 {floorTried} 个点，合格 {candidates.Count - topCandidates} 个；不合格的原因：{string.Join("，", floorReasons)}");
            foreach (var zone in zones)
            {
                if (!zoneFails.TryGetValue(zone, out var zf)) continue;
                var list = new List<KeyValuePair<string, int>>(zf);
                list.Sort((a, b) => b.Value.CompareTo(a.Value));
                int ok = candidates.FindAll(k => k.zone == zone && k.onFloor).Count, bad = 0;
                foreach (var kv in list) bad += kv.Value;
                var top = new List<string>();
                for (int i = 0; i < list.Count && i < 5; i++) top.Add($"{list[i].Key} {list[i].Value}");
                Debug.Log($"[Hako Art]   空地 {zone.label} {zone.id}：合格 {ok}、不合格 {bad}，最多的：{string.Join("，", top)}");
            }
            Debug.Log($"[Hako Art]   室外：{string.Join(" / ", summaryOut)}");
            Debug.Log($"[Hako Art]   屋里：{string.Join(" / ", summaryIn)}");
            Debug.Log($"[Hako Art]   降到台面高的挡块（只改碰撞体）：{(lowerLog.Count == 0 ? "没有" : string.Join("，", lowerLog))}");
            foreach (var s in KeySpots)
                Debug.Log($"[Hako Art]   {s.name} ({s.pos.x:F2}, {s.pos.y:F3}, {s.pos.z:F2}) 朝向 {s.yaw:F0}° {s.surface}");
            foreach (var k in candidates) // 空地上合格的点几千个，日志只列台面
                if (!k.onFloor && !KeySpots.Exists(s => s.pos == k.pos))
                    Debug.Log($"[Hako Art]   （合格没挑）{k.zone.id} ({k.pos.x:F2}, {k.pos.y:F3}, {k.pos.z:F2}) {k.surface}");
            foreach (var f in failList)
                Debug.Log($"[Hako Art]   （不合格的台面）{f}");
        }

        /// <summary>在 rect 里每 10 cm 往下打一条：先碰到的面离这一层地面 0.2–1.1 m 的格子，按一样高（2 cm 内）、挨着、同一个区连成片。</summary>
        static void ScanKeyTops(Rect rect, Func<float, float, KeyZone> zoneAt, List<KeyTop> tops, ref int scanned, ref int raised)
        {
            int nx = Mathf.CeilToInt(rect.width / KeyScanStep), nz = Mathf.CeilToInt(rect.height / KeyScanStep);
            float CellX(int i) => rect.xMin + (i % nx + .5f) * KeyScanStep;
            float CellZ(int i) => rect.yMin + (i / nx + .5f) * KeyScanStep;
            var top = new float[nx * nz];
            var zoneOf = new KeyZone[nx * nz];
            for (int i = 0; i < top.Length; i++)
            {
                top[i] = float.NaN;
                float x = CellX(i), z = CellZ(i);
                var zone = zoneAt(x, z);
                if (zone == null) continue;
                scanned++;
                float rayTop = zone.floor + KeyRayUp;
                // 先粗打一条：最先碰到的东西低于 0.2 m，就是地面（含贴地的落叶、踏石、污渍），不用细看
                if (!Physics.Raycast(new Vector3(x, rayTop, z), Vector3.down, out var hit, KeyRayUp + 1f, KeyProbeMask, QueryTriggerInteraction.Ignore)
                    || hit.point.y < zone.floor + KeyMinHeight - .005f) continue;
                if (!SurfaceBelow(x, z, rayTop, out var s, out _)) continue;
                float h = s.point.y - zone.floor;
                if (h < KeyMinHeight || h > KeyMaxHeight) continue;
                top[i] = s.point.y;
                zoneOf[i] = zone;
                raised++;
            }

            var label = new bool[top.Length];
            var queue = new Queue<int>();
            for (int i = 0; i < top.Length; i++)
            {
                if (float.IsNaN(top[i]) || label[i]) continue;
                var kt = new KeyTop { zone = zoneOf[i] };
                label[i] = true;
                queue.Enqueue(i);
                float sum = 0f;
                var c = Vector2.zero;
                while (queue.Count > 0)
                {
                    int q = queue.Dequeue();
                    var p = new Vector2(CellX(q), CellZ(q));
                    kt.cells.Add(p);
                    c += p;
                    sum += top[q];
                    int cx = q % nx, cz = q / nx;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int ax = cx + dx, az = cz + dz;
                            if (ax < 0 || az < 0 || ax >= nx || az >= nz) continue;
                            int j = az * nx + ax;
                            if (label[j] || float.IsNaN(top[j]) || zoneOf[j] != zoneOf[q] || Mathf.Abs(top[j] - top[q]) > .02f) continue;
                            label[j] = true;
                            queue.Enqueue(j);
                        }
                }
                kt.center = c / kt.cells.Count;
                kt.height = sum / kt.cells.Count;
                kt.size = kt.cells.Count * KeyScanStep * KeyScanStep;
                tops.Add(kt);
            }
        }

        /// <summary>检查一个点；合格返回钥匙躺着的位置、朝向，不合格返回 null 和原因。floor = 找空地上的点（先碰到的面要是这一层的地面），不然找台面。</summary>
        static KeyCandidate TestKeySpot(KeyZone zone, float x, float z, out string why, bool floor = false)
        {
            if (!KeyInZone(zone, x, z)) { why = zone.Indoor ? "在墙根 / 保险箱、仏坛、床の間旁边" : "在屋里 / 墙根 / 篱笆根 / 池塘里"; return null; }
            float rayTop = zone.floor + KeyRayUp;
            if (!SurfaceBelow(x, z, rayTop, out var s, out why)) return null;
            var p = s.point;
            float h = p.y - zone.floor;
            if (floor)
            {
                if (h < -KeyFloorBelow) { why = $"比地面低（{h:F2} m）"; return null; }
                if (h > (zone.Indoor ? KeyFloorUpIn : KeyFloorUpOut)) { why = h >= KeyMinHeight ? "头上有东西（不是空地）" : "地上有矮东西（坐垫、垫子、石头……）"; return null; }
            }
            else
            {
                if (h < KeyMinHeight) { why = "在地上"; return null; }
                if (h > KeyMaxHeight) { why = $"太高（离地 {h:F2} m）"; return null; }
            }
            foreach (var step in KeyStepNames)
                if (s.renderer.name.StartsWith(step)) { why = $"是踩脚的踏步 / 沓脱石（{s.renderer.name}）"; return null; }

            // 整把钥匙（连木牌）躺得下、上面没东西：从随手一放的角度开始，每次转 30°，12 个角度都试，记下放得下的。
            // 钥匙搁在占地范围里最高的地方（rest），占地里最低的地方不能比它低 KeyFlatTol 以上（悬空 / 探出边）
            float yaw0 = Mathf.Repeat(p.x * 73.1f + p.z * 29.7f, 360f);
            var fits = new List<(float yaw, float rest)>();
            string clutter = null;
            for (int i = 0; i < 12; i++)
            {
                float a = Mathf.Repeat(yaw0 + i * 30f, 360f);
                var rot = Quaternion.Euler(0f, a, 0f);
                var over = Physics.OverlapBox(p + Vector3.up * (.02f + KeyClearHalf.y), KeyClearHalf, rot, KeyProbeMask, QueryTriggerInteraction.Ignore);
                if (over.Length > 0) { clutter ??= ProbeName(over[0]); continue; }
                // 上面 2–28 cm 已经确认是空的，薄板从 8 cm 起扫不会一开始就卡在东西里
                var from = p + Vector3.up * KeyRestCast;
                float rest = Physics.BoxCast(from, KeyRestHalf, Vector3.down, out var bh, rot, KeyRestCast, KeyProbeMask, QueryTriggerInteraction.Ignore)
                    ? Mathf.Max(p.y, from.y - bh.distance - KeyRestHalf.y) : p.y;
                bool flat = rest - p.y <= KeyFlatTol;
                foreach (var f in KeyFoot)
                {
                    if (!flat) break;
                    var o = rot * new Vector3(f.x, 0f, f.y);
                    flat = SurfaceBelow(p.x + o.x, p.z + o.z, rayTop, out var q, out _) && q.point.y <= rest + .003f && rest - q.point.y <= KeyFlatTol;
                }
                if (!flat) continue;
                fits.Add((a, rest));
            }
            if (fits.Count == 0)
            {
                why = clutter != null ? $"钥匙上面 / 旁边有东西（{clutter}）" : "放不下钥匙（连木牌 27 × 8 cm：旁边不平或者面太小）";
                return null;
            }
            p.y = fits[0].rest;

            // 钥匙上方的碰撞体：这件东西自己的挡块可以降到台面，别的不行
            var k = new KeyCandidate { zone = zone, pos = p, yaw = fits[0].yaw, onFloor = floor };
            foreach (var c in Physics.OverlapCapsule(p + Vector3.up * .14f, p + Vector3.up * .45f, .12f, KeySolidMask, QueryTriggerInteraction.Ignore))
            {
                if (!floor && c is BoxCollider bc && BlockerHolds(bc, p)) { k.lower.Add(bc); continue; }
                why = $"和碰撞体重叠（{c.name}，准星打不到）";
                return null;
            }
            string what = !floor ? KeyThing(k, s)
                : zone.Indoor ? "地上" : NearestKeyLandmark(p, .8f) is string lm ? "地上，靠着 " + lm : "地上";
            foreach (var word in KeyNotOn)
                if (what.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 || s.renderer.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)
                { why = $"不会随手放钥匙的地方（{what}）"; return null; }
            // 站的地方看过去最好是侧着看钥匙（看得到整个长边）：放得下的角度里先用这样的；都没有，就用第一个看得清的
            var saved = new List<(BoxCollider bc, Vector3 size, Vector3 center)>();
            foreach (var bc in k.lower) saved.Add((bc, bc.size, bc.center));
            try
            {
                bool ok = false;
                foreach (var (fy, fr) in fits)
                {
                    var at = new Vector3(p.x, fr, p.z);
                    foreach (var bc in k.lower) SetBlockerTop(bc, fr);
                    if (!KeyReachable(at, fy, zone, out var view, out bool sideOn)) continue;
                    if (!ok || sideOn) { k.pos = at; k.yaw = fy; k.view = view; ok = true; }
                    if (sideOn) break;
                }
                if (!ok) { why = "附近没有站得下人、看得到（整把钥匙）、够得着的地方"; return null; }
            }
            finally
            {
                foreach (var b in saved) { b.bc.size = b.size; b.bc.center = b.center; }
            }
            k.surface = $"{what} · {s.renderer.name} / {s.material}";
            why = null;
            return k;
        }

        static string ProbeName(Collider c) =>
            keyProbes.TryGetValue(c, out var info) && info.r != null ? $"{info.r.name} / {(MaterialAt(info.r, info.m, -1) is Material m ? m.name : "?")}" : c.name;

        /// <summary>合并过的网格（名字说明不了是什么东西）。</summary>
        static bool IsBatchName(string n)
        {
            foreach (var b in new[] { "GardenDetails", "GardenFlora", "GardenDressing", "GardenDressingFlora", "GardenGround", "BambooFences", "BambooGrove", "ExteriorWalls" })
                if (n == b) return true;
            // Furn_*：按房间 / 类别合并的陈设（Furnish.cs、Furnish3.cs）
            foreach (var b in new[] { "Arch_", "Furn_", "Grime_", "Writing_", "Outskirts_", "Roof_", "Sealed_", "Fence_" })
                if (n.StartsWith(b)) return true;
            return false;
        }

        /// <summary>钥匙躺在什么东西上（审图标签）：降的挡块 → 网格自己的名字 → 底下 25 cm 内的挡块 → 0.6 m 内的院子景物 → “台面”。</summary>
        static string KeyThing(KeyCandidate k, KeySurface s)
        {
            if (k.lower.Count > 0) return k.lower[0].name.Substring("Blocker_".Length);
            string n = s.renderer.name;
            if ((n == "Visual" || n == "Model") && s.renderer.transform.parent != null) n = s.renderer.transform.parent.name;
            if (!IsBatchName(n)) return n;
            foreach (var c in Physics.OverlapCapsule(k.pos - Vector3.up * .02f, k.pos - Vector3.up * .25f, .05f, KeySolidMask, QueryTriggerInteraction.Ignore))
                if (c.name.StartsWith("Blocker_")) return c.name.Substring("Blocker_".Length);
            return NearestKeyLandmark(k.pos, .6f) ?? "台面";
        }

        /// <summary>不合格台面的日志：这一格先碰到的网格 / 材质。</summary>
        static string KeySurfaceName(float x, float z, KeyZone zone) =>
            SurfaceBelow(x, z, zone.floor + KeyRayUp, out var s, out _) ? $"{s.renderer.name} / {s.material}" : "";

        /// <summary>台面是不是这个挡块挡的那件东西自己的：点在挡块的底面范围里、在挡块里面，降到这里以后挡块还有 0.2 m 高。</summary>
        static bool BlockerHolds(BoxCollider bc, Vector3 p)
        {
            if (!bc.name.StartsWith("Blocker_")) return false;
            var local = bc.transform.InverseTransformPoint(p);
            float bottom = bc.center.y - bc.size.y / 2f, topY = bc.center.y + bc.size.y / 2f;
            return Mathf.Abs(local.x - bc.center.x) <= bc.size.x / 2f + .02f && Mathf.Abs(local.z - bc.center.z) <= bc.size.z / 2f + .02f
                && local.y < topY && local.y - bottom >= KeyMinHeight - .001f;
        }

        /// <summary>把挡块的顶降到世界高度 y（底不动；挡块只绕竖轴转、没缩放）。</summary>
        static void SetBlockerTop(BoxCollider bc, float y)
        {
            float bottom = bc.transform.position.y + bc.center.y - bc.size.y / 2f;
            float h = y - bottom;
            var size = bc.size;
            var center = bc.center;
            center.y += (h - size.y) / 2f;
            size.y = h;
            bc.size = size;
            bc.center = center;
        }

        static readonly List<(string name, Bounds b)> keyLandmarks = new List<(string, Bounds)>();

        /// <summary>院子里的景物 = 院子里的 Blocker_* 挡块（树干、石灯笼、井、石头、主庭园的陈设……），不算屋里的。</summary>
        static void CollectKeyLandmarks()
        {
            keyLandmarks.Clear();
            var fr = RoomById("Fence").r;
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (c.isTrigger || !c.name.StartsWith("Blocker_")) continue;
                var p = c.bounds.center;
                if (!fr.Contains(new Vector2(p.x, p.z))) continue;
                bool inside = false;
                foreach (var room in DRooms)
                    if (room.id != "Fence" && room.group != G1 && room.r.Contains(new Vector2(p.x, p.z))) { inside = true; break; }
                if (!inside) keyLandmarks.Add((c.name.Substring("Blocker_".Length), c.bounds));
            }
        }

        /// <summary>maxD 以内最近的院子景物名字；没有返回 null。</summary>
        static string NearestKeyLandmark(Vector3 p, float maxD)
        {
            string best = null;
            float bestD = maxD;
            foreach (var (name, b) in keyLandmarks)
            {
                float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x), dz = Mathf.Max(b.min.z - p.z, 0f, p.z - b.max.z);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d <= bestD) { bestD = d; best = name; }
            }
            return best;
        }

        /// <summary>从 top 往下打“看得见的面”：第一个碰到的面。平贴在面上的落叶、苔藓、污渍（透明裁切、朝上）穿过去接着打。</summary>
        static bool SurfaceBelow(float x, float z, float top, out KeySurface surface, out string why)
        {
            surface = default;
            float from = top, decalY = float.NaN;
            for (int pass = 0; pass < 6; pass++)
            {
                if (!Physics.Raycast(new Vector3(x, from, z), Vector3.down, out var hit, from - top + KeyRayUp + 1f, KeyProbeMask, QueryTriggerInteraction.Ignore)
                    || !keyProbes.TryGetValue(hit.collider, out var info))
                { why = "下面什么都没有"; return false; }
                var mat = MaterialAt(info.r, info.m, hit.triangleIndex);
                string mn = mat != null ? mat.name : "?";
                if (mn.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0) { why = "水面"; return false; }
                bool cutout = mat != null && (mat.IsKeywordEnabled("_ALPHATEST_ON") || mat.renderQueue >= 2450);
                if (cutout)
                {
                    if (hit.normal.y < .9f) { why = $"先碰到叶子 / 草（{mn}）"; return false; }
                    if (float.IsNaN(decalY)) decalY = hit.point.y;
                    from = hit.point.y - .002f; // 平贴的落叶、苔藓、污渍：穿过去
                    continue;
                }
                if (!float.IsNaN(decalY) && decalY - hit.point.y > .04f) { why = $"上面盖着叶子（{mn}）"; return false; }
                if (hit.normal.y < .9f) { why = $"面是斜的（{info.r.name} / {mn}）"; return false; }
                surface = new KeySurface { point = hit.point, renderer = info.r, material = mn };
                why = null;
                return true;
            }
            why = "贴花太多层";
            return false;
        }

        /// <summary>三角形属于哪个子网格的材质（MeshCollider 的 triangleIndex 按子网格顺序连着数）。</summary>
        static Material MaterialAt(MeshRenderer r, Mesh m, int triangle)
        {
            var mats = r.sharedMaterials;
            if (mats.Length == 0) return null;
            if (m.subMeshCount <= 1 || triangle < 0) return mats[0];
            int index = triangle * 3, start = 0;
            for (int i = 0; i < m.subMeshCount; i++)
            {
                var sm = m.GetSubMesh(i);
                if (sm.topology != MeshTopology.Triangles) continue;
                if (index < start + sm.indexCount) return mats[Mathf.Min(i, mats.Length - 1)];
                start += sm.indexCount;
            }
            return mats[mats.Length - 1];
        }

        /// <summary>
        /// 附近有没有一个站得下人、看得到、够得着钥匙的位置：周围 0.7 / 1.0 / 1.3 m 一圈 8 个方向。
        /// 室外：同一个区、不在屋里、站在地上（0.3 m 以下）；屋里：同一个房间、站在这个房间的地板上（上下 6 cm）。
        /// 拾取框的中心（钥匙上 5 cm）中间不能有碰撞体和看得见的东西；沿钥匙五个点（±12、±6、0 cm）瞄钥匙顶面，1 cm 粗的视线碰不到看得见的东西（快到钥匙时停，见 KeySeeClear）。
        /// view = 找到的那个位置的眼睛（审图截图从这里拍）。从外圈往里试：先找离得最远的，截图看得全一点；合不合格和试的顺序无关。
        /// </summary>
        static bool KeyReachable(Vector3 key, float yaw, KeyZone zone, out Vector3 view, out bool sideOn, Action<string> log = null)
        {
            view = default;
            sideOn = false;
            bool found = false;
            var target = key + Vector3.up * .05f;
            var along = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            var axis = along * KeyEndReach;
            var ends = new Vector3[5];
            for (int j = 0; j < ends.Length; j++) ends[j] = key + axis * (j / 2f - 1f) + Vector3.up * KeySeeUp;
            for (int ring = 2; ring >= 0; ring--)
            {
                float dist = .7f + ring * .3f;
                for (int i = 0; i < 8; i++)
                {
                    string at = log != null ? $"{dist:F1} m #{i}" : null;
                    float a = (i + ring * .5f) * Mathf.PI / 4f;
                    float sx = key.x + Mathf.Cos(a) * dist, sz = key.z + Mathf.Sin(a) * dist;
                    RaycastHit floor;
                    if (zone.Indoor)
                    {
                        if (!zone.room.r.Contains(new Vector2(sx, sz))) { log?.Invoke($"{at} 不在房间里"); continue; }
                        if (!Physics.Raycast(new Vector3(sx, zone.floor + 1.2f, sz), Vector3.down, out floor, 1.5f, KeySolidMask, QueryTriggerInteraction.Ignore)
                            || floor.normal.y < .7f || Mathf.Abs(floor.point.y - zone.floor) > .06f) { log?.Invoke($"{at} 不是地板"); continue; }
                    }
                    else
                    {
                        if (KeyAreaAt(sx, sz) != zone.id) { log?.Invoke($"{at} 不在这个区"); continue; }
                        if (!Physics.Raycast(new Vector3(sx, 2.5f, sz), Vector3.down, out floor, 3f, KeySolidMask, QueryTriggerInteraction.Ignore)
                            || floor.normal.y < .7f || floor.point.y > .3f) { log?.Invoke($"{at} 不是地面"); continue; }
                    }
                    var s = floor.point;
                    if (Physics.CheckCapsule(s + Vector3.up * (KeyPlayerRadius + .05f), s + Vector3.up * (KeyPlayerHeight - KeyPlayerRadius),
                            KeyPlayerRadius, KeySolidMask, QueryTriggerInteraction.Ignore)) { log?.Invoke($"{at} 站不下人"); continue; }
                    var eye = s + Vector3.up * KeyEye;
                    if (Vector3.Distance(eye, target) > KeyReach) { log?.Invoke($"{at} 够不着"); continue; }
                    if (Physics.Linecast(eye, target, out var hs, KeySolidMask, QueryTriggerInteraction.Ignore)) { log?.Invoke($"{at} 碰撞体挡着 {hs.collider.name} {hs.point:F3}"); continue; }
                    if (Physics.Linecast(eye, target, out var ht, KeyProbeMask, QueryTriggerInteraction.Ignore)) { log?.Invoke($"{at} 拾取框被挡 {ProbeName(ht.collider)} {ht.point:F3}"); continue; }
                    bool hidden = false;
                    for (int j = 0; j < ends.Length && !hidden; j++)
                    {
                        var e = ends[j];
                        var d = e - eye;
                        float len = d.magnitude;
                        var dir = d / len;
                        // 球离台面（钥匙躺的高度）至少 2 mm 时才算；越平着看，越早停
                        float stop = Mathf.Max(KeySeeShort, (KeySeeClear + .002f - KeySeeUp) / Mathf.Max(-dir.y, .05f));
                        if (Physics.SphereCast(eye, KeySeeClear, dir, out var he, len - stop, KeyProbeMask, QueryTriggerInteraction.Ignore))
                        {
                            hidden = true;
                            log?.Invoke($"{at} 钥匙第 {j} 点被挡 {ProbeName(he.collider)} {he.point:F3}（钥匙点 {e:F3}）");
                        }
                    }
                    if (hidden) continue;
                    // 视线（水平方向）和钥匙长边的夹角：45° 以上算侧着看
                    var look = key - eye;
                    look.y = 0f;
                    float side = Mathf.Abs(Vector3.Cross(look.normalized, along).y);
                    log?.Invoke($"{at} 合格，眼睛 {eye:F3}，和钥匙长边夹角 {Mathf.Asin(Mathf.Min(1f, side)) * Mathf.Rad2Deg:F0}°");
                    if (!found) { view = eye; found = true; }
                    if (side >= KeySideOn && !sideOn)
                    {
                        view = eye;
                        sideOn = true;
                        if (log == null) return true;
                    }
                }
            }
            return found;
        }
    }
}
