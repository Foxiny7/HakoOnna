using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    public static partial class ArtSnapshot
    {
        static readonly ContainerKind[] V14Kinds =
        {
            ContainerKind.Oshiire, ContainerKind.YofukuTansu, ContainerKind.Tansu, ContainerKind.ChaTansu,
            ContainerKind.GetaBako, ContainerKind.Nagamochi, ContainerKind.Tsuzura, ContainerKind.Komebitsu,
        };

        /// <summary>开锁动画拍 3 种锁：往下翻的搭扣（長持）、往旁边转的搭扣（洋服箪笥）、箪笥的竖铁条。</summary>
        static readonly ContainerKind[] V14UnlockKinds = { ContainerKind.Nagamochi, ContainerKind.YofukuTansu, ContainerKind.Tansu };
        /// <summary>开锁动画的帧（秒）：挂着、锁梁弹开、刚松开往下掉、快落地、躺在地上。</summary>
        static readonly float[] V14UnlockFrames = { -1f, .1f, .24f, .42f, .9f };

        static readonly Color[] SlotColors = { new Color(1f, .85f, .1f), new Color(.1f, .9f, 1f), new Color(1f, .2f, .85f) };
        static readonly Color CanColor = new Color(.78f, .1f, .06f);
        /// <summary>摆放点审图拍两局，每局放的东西（名字见 HouseBlockoutGenerator.SlotTestItems）：第 i 件放 i 号点。</summary>
        static readonly string[][] V14SlotRounds =
        {
            new[] { "挂历页", "信封", "笔记本" },
            new[] { "汽油罐（侧躺）", "挂历页", "照片" },
        };
        /// <summary>摆放点审图：代表物品的板厚 3 cm；汽油罐侧躺高 17 cm。</summary>
        const float SlabHeight = .03f, CanHeight = .17f;
        static readonly Dictionary<string, Color> KeyAreaColors = new Dictionary<string, Color>
        {
            { "Forecourt", new Color(1f, .55f, .1f) }, { "BackYard", new Color(.2f, 1f, .45f) }, { "MainGarden", new Color(1f, .25f, .8f) },
        };
        /// <summary>屋里的钥匙点标记（所有房间一个颜色，房间看标号）。</summary>
        static readonly Color KeyIndoorColor = new Color(.1f, .85f, 1f);

        /// <summary>
        /// V1.4 第 1 批审图（截图在 Docs/screenshots/detail/v14_*）：
        /// 每种容器一个上锁的特写（室内补光 / 游戏光各一张）、3 种锁的开锁动画各 5 帧、
        /// 每种容器打开后的摆放点，拍两局（ShuffleItemSlots 每局随机摆，V14SlotRounds 是每局放的东西；板子是东西的占地，
        /// 黄 = 0 号、青 = 1 号、品红 = 2 号，红 = 侧躺的汽油罐 35 × 17 × 45.5 cm）、
        /// 钥匙点的俯视图（院子整块 + 三个区 + 屋里一楼、二楼，标记是竖杆 + 球 = 台面上、竖杆 + 方块 = 空地上）
        /// 和抽样的游戏光视角（每个房间 / 区最多 3 个；放一把约 15 cm 的铁钥匙 + 浅色木牌替身）。
        /// 另外写两张表给拼图脚本标号：v14_keyspots.tsv、v14_plans.tsv。
        /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ArtSnapshot.GenerateAndShootV14 -quit
        /// </summary>
        public static void GenerateAndShootV14()
        {
            HouseBlockoutGenerator.Generate();
            ShootV14();
        }

        [MenuItem("Hako/Art/9e V1.4 锁、摆放点、钥匙点截图检查", priority = 94)]
        public static void ShootV14() => ShootV14Core(keys: true);

        /// <summary>
        /// 不重新生成，只重拍容器的锁、开锁动画、摆放点（打开存好的场景，不保存）。
        /// 钥匙点的近看要用生成时确认过的站位，所以只在 GenerateAndShootV14 里拍。
        /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ArtSnapshot.ShootV14Containers -quit
        /// </summary>
        public static void ShootV14Containers() => ShootV14Core(keys: false);

        static void ShootV14Core(bool keys)
        {
            if (GameObject.Find("House_Blockout") == null)
                EditorSceneManager.OpenScene("Assets/_Art/Scenes/House_Blockout.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            Directory.CreateDirectory(OutDir);
            var temp = new List<Object>();
            var shots = new List<Shot>();
            try
            {
                AddLockShots(shots, temp);
                if (keys) AddKeySpotShots(shots, temp);
                ShootList(shots);
            }
            finally
            {
                foreach (var o in temp)
                    if (o != null) Object.DestroyImmediate(o);
            }
        }

        // ------------------------------------------------------------ 容器：锁、开锁动画、摆放点

        static void AddLockShots(List<Shot> shots, List<Object> temp)
        {
            var root = GameObject.Find("House_Blockout/Containers");
            if (root == null) { Debug.LogWarning("[Hako Art] V1.4 审图：场景里没有 House_Blockout/Containers"); return; }
            var slotMats = new Material[SlotColors.Length];
            for (int i = 0; i < slotMats.Length; i++) slotMats[i] = TempMat(temp, "Universal Render Pipeline/Unlit", SlotColors[i]);
            var canMat = TempMat(temp, "Universal Render Pipeline/Unlit", CanColor);
            // 每局放了什么，给拼图脚本写标签
            var rounds = new StringBuilder("round\titems\n");
            for (int r = 0; r < V14SlotRounds.Length; r++) rounds.Append($"{(char)('a' + r)}\t{string.Join(" + ", V14SlotRounds[r])}\n");
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "v14_slots.tsv"), rounds.ToString(), new UTF8Encoding(false));
            foreach (var kind in V14Kinds)
            {
                var c = PickContainer(root.transform, kind, out var cam, out var look, out var fwd, out var right);
                if (c == null) { Debug.LogWarning($"[Hako Art] V1.4 审图：找不到拍得到的 {kind}"); continue; }
                var cv = c.GetComponentInChildren<ContainerVisual>(true);
                string key = kind.ToString();
                System.Action reset = () => { cv.SetLockedImmediate(false); cv.SetOpenImmediate(false); };
                System.Action lockIt = () => cv.SetLockedImmediate(true);
                shots.Add(new Shot($"v14_lock_{key}", Mode.Detail, cam, look, 50f) { raw = true, prepare = lockIt, restore = reset });
                shots.Add(new Shot($"v14_lockmood_{key}", Mode.MoodX, cam, look, 50f) { raw = true, prepare = lockIt, restore = reset });

                // 开锁动画：低一点、偏到一边，看得到挂锁掉到地上
                if (System.Array.IndexOf(V14UnlockKinds, kind) >= 0)
                {
                    // 从挂锁和地面的中间往外退 1.35 m、偏到一边：挂着的锁和掉到地上的锁都在画面里
                    float floorY = c.Find("InteractPoint").position.y;
                    var fallLook = new Vector3(look.x, (floorY + look.y) / 2f, look.z) + fwd * .1f;
                    var low = fallLook + fwd * 1.35f + right * .45f + Vector3.up * .35f;
                    if (Physics.CheckSphere(low, .2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        low = fallLook + fwd * 1.35f - right * .45f + Vector3.up * .35f;
                    foreach (float t in V14UnlockFrames)
                    {
                        float tt = t;
                        string frame = t < 0f ? "0locked" : $"{Mathf.RoundToInt(t * 100):000}";
                        shots.Add(new Shot($"v14_unlock_{key}_{frame}", Mode.Detail, low, fallLook, 55f)
                            { raw = true, prepare = () => cv.PreviewUnlock(tt), restore = reset });
                    }
                }

                // 摆放点：打开以后从斜上方往里看。拍两局（两个 seed、两组东西），每件东西用一块和它占地一样大的板代替
                var slots = cv.ItemSlots;
                var anchor = cv.ItemAnchor;
                if (slots == null || slots.Length < 3 || anchor == null) { Debug.LogWarning($"[Hako Art] V1.4 审图：{c.name} 没有摆放点"); continue; }
                cv.SetOpenImmediate(true);
                var anchorOpen = anchor.position;
                cv.SetOpenImmediate(false);
                // 掀盖的箱子、抽屉：和游戏里打开时的镜头一样（NetworkPlayer.InspectionPosition：ItemAnchor 往前 0.17 m 的正上方往下看，
                // 镜头在箱子里面的上空，前壁、抽屉面板挡不住靠前的东西）；柜子从斜上方看
                bool lid = kind is ContainerKind.Nagamochi or ContainerKind.Tsuzura or ContainerKind.Komebitsu;
                var slotCam = lid ? anchorOpen + fwd * .17f + Vector3.up * 1.45f
                    : kind == ContainerKind.Tansu ? anchorOpen + fwd * .17f + Vector3.up * 1.1f
                    : anchorOpen + fwd * .75f + right * .12f + Vector3.up * .85f;
                if (Physics.CheckSphere(slotCam, .15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    slotCam = anchorOpen + fwd * .95f + Vector3.up * 1.0f;
                var restPos = new Vector3[3];
                var restRot = new Quaternion[3];
                for (int i = 0; i < 3; i++) { restPos[i] = slots[i].localPosition; restRot[i] = slots[i].localRotation; }
                int kindIndex = System.Array.IndexOf(V14Kinds, kind);
                for (int round = 0; round < V14SlotRounds.Length; round++)
                {
                    int seed = 1009 * (round + 1) + 37 * kindIndex;
                    string shot = $"v14_slots_{key}_{(char)('a' + round)}";
                    var sizes = new Vector2[3];
                    var pieces = new List<(GameObject go, Transform at, float h)>();
                    for (int i = 0; i < V14SlotRounds[round].Length && i < 3; i++)
                    {
                        string item = V14SlotRounds[round][i];
                        sizes[i] = HouseBlockoutGenerator.SlotTestItems.First(t => t.name == item).size;
                        bool can = item.StartsWith("汽油罐");
                        float h = can ? CanHeight : SlabHeight;
                        pieces.Add((TempPrimitive(temp, PrimitiveType.Cube, can ? canMat : slotMats[i], new Vector3(sizes[i].x, h, sizes[i].y)), slots[i], h));
                    }
                    foreach (var p in pieces)
                    {
                        p.go.name = $"_V14Slot_{c.name}_{round}";
                        p.go.SetActive(false);
                    }
                    shots.Add(new Shot(shot, Mode.Detail, slotCam, anchorOpen, 55f)
                    {
                        raw = true,
                        prepare = () =>
                        {
                            cv.SetOpenImmediate(true);
                            if (!cv.ShuffleItemSlots(seed, sizes)) Debug.LogWarning($"[Hako Art] V1.4 审图：{shot} 放不下");
                            foreach (var p in pieces)
                            {
                                p.go.transform.SetPositionAndRotation(p.at.position + p.at.up * (p.h / 2f + .002f), p.at.rotation);
                                p.go.SetActive(true);
                            }
                        },
                        restore = () =>
                        {
                            foreach (var p in pieces) p.go.SetActive(false);
                            for (int i = 0; i < 3; i++) slots[i].SetLocalPositionAndRotation(restPos[i], restRot[i]);
                            reset();
                        },
                    });
                }
                Debug.Log($"[Hako Art] V1.4 审图：{kind} 用 {c.name}");
            }
        }

        /// <summary>挑一个镜头拍得到锁的容器：从 InteractPoint 往外退一点、抬到 1.3 m，相机不在墙里、到挂锁之间没东西挡。</summary>
        static Transform PickContainer(Transform root, ContainerKind kind, out Vector3 cam, out Vector3 look, out Vector3 fwd, out Vector3 right)
        {
            cam = look = fwd = right = default;
            string tag = "_" + kind + "_";
            Transform first = null;
            Vector3 firstCam = default, firstLook = default, firstFwd = default, firstRight = default;
            foreach (Transform c in root)
            {
                if (!c.name.Contains(tag)) continue;
                var cv = c.GetComponentInChildren<ContainerVisual>(true);
                var ip = c.Find("InteractPoint");
                var pad = FindDeep(c, "Padlock");
                if (cv == null || ip == null || pad == null) continue;
                var f = Vector3.ProjectOnPlane(ip.position - c.position, Vector3.up).normalized;
                var r = Vector3.Cross(Vector3.up, f);
                var target = pad.position + Vector3.down * .04f;
                foreach (float side in new[] { .35f, -.35f, 0f })
                {
                    var p = ip.position + f * .45f + r * side + Vector3.up * 1.3f;
                    if (first == null) { first = c; firstCam = p; firstLook = target; firstFwd = f; firstRight = r; }
                    if (Physics.CheckSphere(p, .2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    var to = target + f * .08f - p;
                    if (Physics.Raycast(p, to.normalized, to.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    cam = p; look = target; fwd = f; right = r;
                    return c;
                }
            }
            cam = firstCam; look = firstLook; fwd = firstFwd; right = firstRight;
            return first;
        }

        static Transform FindDeep(Transform t, string name)
        {
            foreach (var x in t.GetComponentsInChildren<Transform>(true))
                if (x.name == name) return x;
            return null;
        }

        // ------------------------------------------------------------ 钥匙点（室外 + 屋里）

        static void AddKeySpotShots(List<Shot> shots, List<Object> temp)
        {
            var root = GameObject.Find("House_Blockout/Gameplay/" + HouseBlockoutGenerator.KeySpawnRoot);
            if (root == null) { Debug.LogWarning("[Hako Art] V1.4 审图：场景里没有钥匙点"); return; }
            var outdoorAreas = new HashSet<string>(HouseBlockoutGenerator.KeyAreas);
            // 用户 2026-11-26 定：旧式铁钥匙放大到约 15 cm，挂一块浅色木牌（钥匙模型第 2 批做；这里是替身）
            var iron = TempMat(temp, "Universal Render Pipeline/Lit", new Color(.34f, .31f, .29f));
            iron.SetFloat("_Metallic", .75f);
            iron.SetFloat("_Smoothness", .42f);
            var tagWood = TempMat(temp, "Universal Render Pipeline/Lit", new Color(.88f, .8f, .64f));
            tagWood.SetFloat("_Smoothness", .15f);
            var cord = TempMat(temp, "Universal Render Pipeline/Lit", new Color(.62f, .12f, .08f));
            cord.SetFloat("_Smoothness", .2f);
            var areaMats = new Dictionary<string, Material>();
            foreach (var kv in KeyAreaColors) areaMats[kv.Key] = TempMat(temp, "Universal Render Pipeline/Unlit", kv.Value);
            var indoorMat = TempMat(temp, "Universal Render Pipeline/Unlit", KeyIndoorColor);
            var pole = TempMat(temp, "Universal Render Pipeline/Unlit", new Color(.95f, .95f, .95f));

            var info = new Dictionary<string, HouseBlockoutGenerator.KeySpotInfo>();
            foreach (var s in HouseBlockoutGenerator.KeySpots) info[s.name] = s;
            // 2026-12-01 起点多了（台面 + 空地上约 200 个），近看只拍抽样：每个房间 / 区最多 3 个（台面、空地上都有的话两种都拍）。先清掉上次的近看
            foreach (var f in Directory.GetFiles(OutDir, "v14_key_*.png")) File.Delete(f);
            var table = new StringBuilder("name\tarea\tlevel\tlabel\tx\ty\tz\th\tyaw\tsurface\tkind\tshot\n");
            var markers = new List<(GameObject m, string level)>();
            int index = 0;
            foreach (Transform area in root.transform)
            {
                var group = new List<Transform>();
                foreach (Transform spot in area) group.Add(spot);
                bool OnFloor(Transform t) => info.TryGetValue(t.name, out var i) && i.onFloor;
                var tops = group.FindAll(t => !OnFloor(t));
                var floors = group.FindAll(OnFloor);
                var sample = new HashSet<Transform>();
                if (tops.Count > 0) sample.Add(tops[0]);
                if (floors.Count > 0) sample.Add(floors[floors.Count / 3]);
                if (floors.Count > 2) sample.Add(floors[floors.Count * 2 / 3]);
                if (sample.Count < 3 && tops.Count > 1) sample.Add(tops[tops.Count / 2]);
                foreach (var spot in group)
                {
                    var p = spot.position;
                    info.TryGetValue(spot.name, out var si);
                    bool onFloor = si != null && si.onFloor;
                    bool shoot = sample.Contains(spot);
                    // 只拍不重新生成时没有生成时的记录：组名是三个区之一就是室外，不然按高度分一楼 / 二楼
                    string level = si?.level ?? (outdoorAreas.Contains(area.name) ? "out" : p.y > 3f ? "2F" : "1F");
                    // h = 离这一层地面的高度（只拍不重新生成时不知道地面，按世界高度写）
                    table.Append($"{spot.name}\t{area.name}\t{level}\t{si?.label ?? area.name}\t{p.x:F3}\t{p.y:F3}\t{p.z:F3}\t{p.y - (si?.floor ?? 0f):F3}\t{spot.eulerAngles.y:F0}\t{si?.surface}\t{(onFloor ? "floor" : "top")}\t{(shoot ? 1 : 0)}\n");
                    KeyProxy(temp, p, spot.rotation, iron, tagWood, cord);

                    // 俯视图的标记：竖杆 + 球（台面上）/ 方块（空地上）。顶在钥匙上方 2.85 m，但不超过平面图截面以下 0.45 m（截面：一楼 3.5 m、二楼 7.0 m）
                    float ballY = Mathf.Min(p.y + 2.85f, HouseBlockoutGenerator.PlanCutHeight(level == "2F") - .45f), len = ballY - p.y;
                    var m = new GameObject($"_V14KeyMarker_{spot.name}") { hideFlags = HideFlags.DontSave };
                    temp.Add(m);
                    var stick = TempPrimitive(temp, PrimitiveType.Cylinder, pole, new Vector3(.08f, len / 2f, .08f));
                    stick.transform.SetParent(m.transform, false);
                    stick.transform.position = p + Vector3.up * (len / 2f);
                    var head = TempPrimitive(temp, onFloor ? PrimitiveType.Cube : PrimitiveType.Sphere,
                        level != "out" ? indoorMat : areaMats.TryGetValue(area.name, out var am) ? am : pole, Vector3.one * (onFloor ? .55f : .7f));
                    head.transform.SetParent(m.transform, false);
                    head.transform.position = p + Vector3.up * len;
                    m.SetActive(false);
                    markers.Add((m, level));

                    // 游戏光视角：站在生成时确认过看得到、够得着钥匙的位置（水平 0.7–1.3 m，眼睛离地 1.45 m），往钥匙看。
                    // 只拍不重新生成时没有这个记录，退回 2.4 / 1.8 / 1.2 m 外（只躲碰撞体，可能被树丛挡住）
                    if (!shoot) continue;
                    var eye = si != null ? si.view : KeyViewPoint(p, index);
                    index++;
                    shots.Add(new Shot($"v14_key_{spot.name}", Mode.MoodX, eye, p + Vector3.up * .03f, 60f) { raw = true });
                }
            }
            File.WriteAllText(Path.Combine(OutDir, "v14_keyspots.tsv"), table.ToString(), new UTF8Encoding(false));

            // 俯视图：院子整块（连一楼屋里）+ 三个区 + 屋里一楼（含土蔵）、二楼（中心 x / z、半边长都是世界坐标；levels = 这张图标哪些点）
            var plans = new (string name, Mode mode, float cx, float cz, float half, string levels)[]
            {
                ("all", Mode.Plan1F, 19.1f, 20f, 33f, "out,1F"), ("Forecourt", Mode.Plan1F, .9f, -5.5f, 11.5f, "out"),
                ("MainGarden", Mode.Plan1F, 29f, 4.5f, 19f, "out"), ("BackYard", Mode.Plan1F, 19f, 35.5f, 30f, "out"),
                ("house1F", Mode.Plan1F, 18.7f, 21.8f, 23.5f, "1F"), ("house2F", Mode.Plan2F, 18.2f, 19.6f, 12f, "2F"),
            };
            float k = HouseBlockoutGenerator.PlanStretch;
            var planTable = new StringBuilder("shot\tcx\tcz\thalf\tlevels\n");
            foreach (var pl in plans)
            {
                string name = $"v14_keys_plan_{pl.name}";
                planTable.Append($"{name}\t{pl.cx}\t{pl.cz}\t{pl.half}\t{pl.levels}\n");
                var levels = new HashSet<string>(pl.levels.Split(','));
                System.Action show = () => { foreach (var (m, level) in markers) m.SetActive(levels.Contains(level)); };
                System.Action hide = () => { foreach (var (m, _) in markers) m.SetActive(false); };
                shots.Insert(0, new Shot(name, pl.mode, new Vector3(pl.cx / k, 0f, pl.cz / k), Vector3.zero, pl.half / k) { prepare = show, restore = hide });
            }
            File.WriteAllText(Path.Combine(OutDir, "v14_plans.tsv"), planTable.ToString(), new UTF8Encoding(false));
        }

        /// <summary>找一个站得下人、看得到钥匙的眼睛位置（和钥匙点的检查一样，只是离得远一点；站的地方要比钥匙低）。</summary>
        static Vector3 KeyViewPoint(Vector3 key, int seed)
        {
            var target = key + Vector3.up * .05f;
            foreach (float dist in new[] { 2.4f, 1.8f, 1.2f })
                for (int i = 0; i < 8; i++)
                {
                    float a = ((i + seed * 3) % 8) * Mathf.PI / 4f;
                    var c = key + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * dist;
                    if (!Physics.Raycast(new Vector3(c.x, key.y + 1.3f, c.z), Vector3.down, out var floor, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        || floor.normal.y < .7f || floor.point.y > key.y - .15f) continue;
                    var s = floor.point;
                    if (Physics.CheckCapsule(s + Vector3.up * .29f, s + Vector3.up * 1.41f, .24f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    var eye = s + Vector3.up * 1.45f;
                    if (Physics.Linecast(eye, target, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    return eye;
                }
            return key + new Vector3(1.2f, 1.45f, 1.2f);
        }

        /// <summary>
        /// 钥匙替身：约 15 cm 的旧式铁钥匙（环 + 杆 + 齿）+ 红绳拴着的一块 9 × 3.5 cm 浅色木牌，平躺在钥匙点上，
        /// 一共约 27 × 8 cm，以点为中心、沿本地 x 轴（找钥匙点时按这个占地量的），在 GroundItem 的拾取框（28 × 30 cm）里。
        /// 用户 2026-11-26 定的大小，模型第 2 批做。
        /// </summary>
        static void KeyProxy(List<Object> temp, Vector3 pos, Quaternion rot, Material iron, Material tagWood, Material cord)
        {
            var go = new GameObject("_V14KeyProxy") { hideFlags = HideFlags.DontSave };
            temp.Add(go);
            go.transform.SetPositionAndRotation(pos, rot);
            void Part(PrimitiveType type, Material m, Vector3 local, Vector3 size, float yaw = 0f)
            {
                var p = TempPrimitive(temp, type, m, size);
                p.transform.SetParent(go.transform, false);
                p.transform.localPosition = local;
                p.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
            Part(PrimitiveType.Cylinder, iron, new Vector3(.013f, .003f, -.016f), new Vector3(.045f, .003f, .045f));  // 环（圆柱高 2 × 0.003）
            Part(PrimitiveType.Cube, iron, new Vector3(.083f, .0045f, -.016f), new Vector3(.1f, .009f, .011f));        // 杆
            Part(PrimitiveType.Cube, iron, new Vector3(.123f, .0045f, -.03f), new Vector3(.02f, .009f, .02f));         // 齿
            Part(PrimitiveType.Cube, iron, new Vector3(.103f, .0045f, -.028f), new Vector3(.01f, .009f, .016f));       // 齿
            Part(PrimitiveType.Cube, cord, new Vector3(-.032f, .002f, -.004f), new Vector3(.05f, .004f, .004f), -25f); // 绳
            Part(PrimitiveType.Cube, tagWood, new Vector3(-.087f, .003f, .014f), new Vector3(.09f, .006f, .035f), -12f); // 木牌
        }

        static Material TempMat(List<Object> temp, string shader, Color color)
        {
            var s = Shader.Find(shader);
            var m = new Material(s != null ? s : Shader.Find("Universal Render Pipeline/Lit")) { hideFlags = HideFlags.DontSave };
            m.SetColor("_BaseColor", color);
            temp.Add(m);
            return m;
        }

        static GameObject TempPrimitive(List<Object> temp, PrimitiveType type, Material mat, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.hideFlags = HideFlags.DontSave;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.transform.localScale = scale;
            temp.Add(go);
            return go;
        }
    }
}
