using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using CPB = HakoOnna.Art.EditorTools.ContainerPrefabBuilder;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// V1.4 一箱 3 件：每局按每件东西的大小随机摆（用户 2026-11-26：不用排得工整，每局都随机、错落，只要不重叠）。
    ///
    /// 摆是运行时的事：程序每局开局对每个容器调 ContainerVisual.ShuffleItemSlots(seed, sizes)，放回一件调 FitItemSlot。
    /// 能放东西的范围在生成预制体时写好（ContainerPrefabBuilder.SlotArea）。这里在生成场景时做两件事：
    /// <list type="bullet">
    /// <item>奥の間的箪笥 Oku_Tansu_03：程序运行时把它的 ItemAnchor 往抽屉本地 −X 挪 0.336 m 躲开客用被褥（LocalSession.ConfigureDrawer），
    ///   范围改成抽屉里不压被褥的那一段（场景覆盖 ContainerVisual.ConfigureItemArea；窄而深，东西沿进深排）。美术第 2 批挪开被褥以后删掉这一段。</item>
    /// <item>检查：每种容器拿预制体的临时副本（放大到场景里的 FurnitureScale 倍），把 SlotTestItems 里凑得到一起的 1–3 件
    ///   每种组合摆 SlotCheckSeeds 局，用另一套算法（分离轴）查：互相至少隔 SlotGap、都不出范围。
    ///   再查放回：两件的时候放进第三件，FitItemSlot 找不找得到地方（找不到时全部重摆能不能放下）。</item>
    /// </list>
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        const string OkuTansu = "Oku_Tansu_03";
        /// <summary>Oku_Tansu_03：ItemAnchor 挪到抽屉本地 x = −0.336 以后，抽屉里不压被褥的那一段（x &lt; −0.2）相对 ItemAnchor 的范围（真实尺寸）。</summary>
        static readonly Vector2 OkuRoomX = new Vector2(-.218f, .136f);
        const int SlotCheckSeeds = 12;

        /// <summary>
        /// 检查用的物品：平放时的占地（米，场景里的大小；x = 沿物品本地 X，y = 沿本地 Z）和一局最多几件。
        /// 日记 4 件按 item_build.py 的模型；符还没有模型，先按 30 × 9 cm。
        /// 钥匙按用户 2026-11-26 定的：约 15 cm 的铁钥匙挂浅色木牌，连木牌 27 × 8 cm，三种钥匙都一样（和钥匙点、V1.4 第 5 节一致；原来按 12 cm、挂木牌的 16 cm）。
        /// </summary>
        public static readonly (string name, Vector2 size, int count)[] SlotTestItems =
        {
            ("钥匙（挂木牌）", new Vector2(.27f, .08f), 3),
            ("照片", new Vector2(.11f, .085f), 1),
            ("信封", new Vector2(.235f, .12f), 1),
            ("笔记本", new Vector2(.21f, .15f), 1),
            ("符", new Vector2(.30f, .09f), 3),
            ("挂历页", new Vector2(.37f, .26f), 1),
            ("汽油罐（侧躺）", new Vector2(.455f, .35f), 1),
        };

        /// <summary>一件东西在 ItemAnchor 平面上的占地（场景里的米）：中心、半宽半深、转角（度）。</summary>
        struct Foot
        {
            public Vector2 c, h;
            public float yaw;
        }

        class SlotStats
        {
            public int arranged, fitTries, fitOk, fitMoved;
            public readonly SortedSet<string> tooBig = new SortedSet<string>();
            public readonly List<string> bugs = new List<string>();
        }

        /// <summary>Oku_Tansu_03 的范围（ItemAnchor 挪过以后的本地，真实尺寸）。</summary>
        static Rect OkuArea()
        {
            float hz = CPB.SlotRoom(ContainerKind.Tansu).y;
            return new Rect(OkuRoomX.x, -hz, OkuRoomX.y - OkuRoomX.x, 2f * hz);
        }

        static void CheckItemSlots(Transform containers)
        {
            var okuArea = OkuArea();
            var oku = containers.Find(OkuTansu)?.GetComponentInChildren<ContainerVisual>(true);
            if (oku != null)
            {
                oku.ConfigureItemArea(okuArea);
                PrefabUtility.RecordPrefabInstancePropertyModifications(oku);
            }
            else Debug.LogWarning($"[Hako Art] 摆放点：找不到 {OkuTansu}，它的范围没改成不压被褥的那一段");

            var combos = SlotCombos();
            var stats = new Dictionary<string, SlotStats>();
            var missing = new List<string>();
            foreach (var kind in CPB.Sizes.Keys)
                foreach (var variant in CPB.Variants)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CPB.PathFor(kind, variant));
                    if (prefab == null) { missing.Add($"{kind}_{variant} 没有预制体"); continue; }
                    var temp = Object.Instantiate(prefab);
                    temp.hideFlags = HideFlags.HideAndDontSave;
                    temp.transform.localScale = Vector3.one * FurnitureScale;
                    try
                    {
                        var cv = temp.GetComponentInChildren<ContainerVisual>(true);
                        var slots = cv != null ? cv.ItemSlots : null;
                        if (slots == null || slots.Length < 3 || slots.Any(t => t == null) || slots[0].name != "ItemSlot_0" || cv.ItemArea.width <= 0f)
                        {
                            missing.Add($"{kind}_{variant} 没有 ItemSlot_0..2 或摆放范围");
                            continue;
                        }
                        CheckSlotArea(cv, combos, Stat(stats, kind.ToString()));
                        if (kind == ContainerKind.Tansu && variant == CPB.Variants[0])
                        {
                            cv.ConfigureItemArea(okuArea);
                            CheckSlotArea(cv, combos, Stat(stats, OkuTansu));
                        }
                    }
                    finally
                    {
                        Object.DestroyImmediate(temp);
                    }
                }

            int arranged = stats.Values.Sum(s => s.arranged), bugs = stats.Values.Sum(s => s.bugs.Count);
            var sb = new StringBuilder($"[Hako Art] 摆放点每局随机摆：{combos.Count} 种 1–3 件的组合 × {SlotCheckSeeds} 局 × 16 个预制体（外加 {OkuTansu}），共摆了 {arranged} 次；");
            sb.Append(bugs == 0 ? "摆出来的都不重叠、不出范围" : $"有 {bugs} 次摆出来重叠或出范围：{string.Join("；", stats.SelectMany(kv => kv.Value.bugs.Take(3).Select(b => kv.Key + " " + b)))}");
            foreach (var kv in stats)
            {
                var s = kv.Value;
                sb.Append($"\n  {kv.Key}：");
                sb.Append(s.tooBig.Count == 0 ? "所有组合都放得下" : $"放不下 {s.tooBig.Count} 种：{string.Join("、", s.tooBig.Take(40))}{(s.tooBig.Count > 40 ? " …" : "")}");
                sb.Append($"；放回 {s.fitOk}/{s.fitTries} 次放得下（其中 {s.fitMoved} 次要把别的东西推开或全部重摆）");
            }
            if (missing.Count > 0) sb.Append($"\n  缺：{string.Join("；", missing)}");
            Debug.Log(sb.ToString());

            var table = new StringBuilder("[Hako Art] 摆放范围（宽 × 深，场景里的米，内壁以内；东西之间、东西和内壁之间各留 1.5 cm）：");
            foreach (var k in CPB.Sizes.Keys)
            {
                var a = CPB.SlotArea(k);
                table.Append($"{k} {a.width * FurnitureScale:0.00}×{a.height * FurnitureScale:0.00}；");
            }
            table.Append($"{OkuTansu} {okuArea.width * FurnitureScale:0.00}×{okuArea.height * FurnitureScale:0.00}（沿进深排）");
            Debug.Log(table.ToString());
            if (bugs > 0 || missing.Count > 0) Debug.LogWarning("[Hako Art] 摆放点检查没通过，见上面");
        }

        /// <summary>
        /// 试跑：打开存好的场景，只跑一遍上面的摆放点检查，只看日志、不保存（改了 SlotTestItems 用，不用整个场景重新生成）。
        /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.HouseBlockoutGenerator.DryRunItemSlots -quit
        /// </summary>
        public static void DryRunItemSlots()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            CheckItemSlots(GameObject.Find("House_Blockout/Containers").transform);
        }

        static SlotStats Stat(Dictionary<string, SlotStats> stats, string key)
        {
            if (!stats.TryGetValue(key, out var s)) stats[key] = s = new SlotStats();
            return s;
        }

        /// <summary>凑得到一起的 1–3 件（下标进 SlotTestItems，从小到大，每件不超过它的 count）。</summary>
        static List<int[]> SlotCombos()
        {
            var list = new List<int[]>();
            int n = SlotTestItems.Length;
            for (int a = 0; a < n; a++)
            {
                list.Add(new[] { a });
                for (int b = a; b < n; b++)
                {
                    if (b == a && SlotTestItems[a].count < 2) continue;
                    list.Add(new[] { a, b });
                    for (int c = b; c < n; c++)
                    {
                        if (c == b && SlotTestItems[b].count < (b == a ? 3 : 2)) continue;
                        list.Add(new[] { a, b, c });
                    }
                }
            }
            return list;
        }

        static string ComboName(IEnumerable<int> combo) => string.Join(" + ", combo.Select(i => SlotTestItems[i].name));

        static void CheckSlotArea(ContainerVisual cv, List<int[]> combos, SlotStats s)
        {
            foreach (var combo in combos)
            {
                for (int seed = 0; seed < SlotCheckSeeds; seed++)
                {
                    // 第几件放几号点每局换一换
                    var sizes = new Vector2[3];
                    for (int k = 0; k < combo.Length; k++) sizes[(seed + k) % 3] = SlotTestItems[combo[k]].size;
                    int gameSeed = seed * 7919 + combo.Sum() * 131 + combo.Length;
                    s.arranged++;
                    if (!cv.ShuffleItemSlots(gameSeed, sizes)) { s.tooBig.Add(ComboName(combo)); break; }
                    string why = VerifySlots(cv, sizes);
                    if (why != null) { s.bugs.Add($"{ComboName(combo)}（seed {gameSeed}）{why}"); break; }

                    // 放回：两件的时候放进第三件
                    if (combo.Length != 2) continue;
                    int empty = (seed + 2) % 3;
                    for (int x = 0; x < SlotTestItems.Length; x++)
                    {
                        if (combo.Count(i => i == x) >= SlotTestItems[x].count) continue;
                        var three = combo.Append(x).OrderBy(i => i).ToArray();
                        var after = (Vector2[])sizes.Clone();
                        after[empty] = SlotTestItems[x].size;
                        cv.ShuffleItemSlots(gameSeed, sizes);
                        var before = cv.ItemSlots.Select(t => t.localPosition).ToArray();
                        s.fitTries++;
                        if (cv.FitItemSlot(empty, after))
                        {
                            s.fitOk++;
                            for (int j = 0; j < 3; j++)
                                if (j != empty && sizes[j] != Vector2.zero && (cv.ItemSlots[j].localPosition - before[j]).sqrMagnitude > 1e-10f)
                                {
                                    s.fitMoved++;
                                    break;
                                }
                            why = VerifySlots(cv, after);
                            if (why != null) s.bugs.Add($"放回 {SlotTestItems[x].name} 到 {ComboName(combo)}（seed {gameSeed}）{why}");
                        }
                        else if (cv.ShuffleItemSlots(gameSeed + 1, after))
                            s.bugs.Add($"放回 {SlotTestItems[x].name} 放不下，可是 {ComboName(three)} 全部重摆放得下（seed {gameSeed + 1}）");
                    }
                }
            }
        }

        /// <summary>用分离轴查摆出来的结果（和 ContainerVisual 里摆的算法无关）：每件都在范围里、互相至少隔 SlotGap。</summary>
        static string VerifySlots(ContainerVisual cv, Vector2[] sizes)
        {
            var area = cv.ItemArea;
            float fs = Mathf.Abs(cv.ItemAnchor.lossyScale.x), gap = ContainerVisual.SlotGap;
            var slots = cv.ItemSlots;
            var placed = new List<(int i, Foot f)>();
            for (int i = 0; i < slots.Length && i < sizes.Length; i++)
            {
                if (sizes[i].x <= 0f || sizes[i].y <= 0f) continue;
                var f = FootAt(slots[i], sizes[i], fs);
                if (!FootInside(f, area.xMin * fs, area.xMax * fs, area.yMin * fs, area.yMax * fs, gap)) return $"{i} 号出了范围";
                foreach (var (j, g) in placed)
                    if (FootsOverlap(g, f, gap)) return $"{j} 号和 {i} 号重叠";
                placed.Add((i, f));
            }
            return null;
        }

        static Foot FootAt(Transform slot, Vector2 size, float fs) => new Foot
        {
            c = new Vector2(slot.localPosition.x, slot.localPosition.z) * fs,
            h = size / 2f,
            yaw = slot.localEulerAngles.y,
        };

        /// <summary>转过以后的外框（半宽、半深）。</summary>
        static Vector2 FootExtent(Foot f)
        {
            float s = Mathf.Abs(Mathf.Sin(f.yaw * Mathf.Deg2Rad)), c = Mathf.Abs(Mathf.Cos(f.yaw * Mathf.Deg2Rad));
            return new Vector2(f.h.x * c + f.h.y * s, f.h.x * s + f.h.y * c);
        }

        /// <summary>外框在 x ∈ [minX, maxX]、z ∈ [minZ, maxZ] 里，四边至少留 gap。</summary>
        static bool FootInside(Foot f, float minX, float maxX, float minZ, float maxZ, float gap)
        {
            var e = FootExtent(f);
            const float eps = 1e-4f;
            return f.c.x - e.x >= minX + gap - eps && f.c.x + e.x <= maxX - gap + eps &&
                   f.c.y - e.y >= minZ + gap - eps && f.c.y + e.y <= maxZ - gap + eps;
        }

        /// <summary>
        /// 两个转过的长方形之间不到 gap 就算碰上：两个长方形各自的两条边方向、再加 ItemAnchor 的 X / Z，
        /// 只要有一个方向上投影隔开 gap 就算没碰（这样算偏严，不会漏掉真碰上的）。
        /// </summary>
        static bool FootsOverlap(Foot a, Foot b, float gap)
        {
            Vector2 Ax(Foot f) { float r = f.yaw * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(r), -Mathf.Sin(r)); }   // 本地 X 在 (x, z) 平面上
            Vector2 Az(Foot f) { float r = f.yaw * Mathf.Deg2Rad; return new Vector2(Mathf.Sin(r), Mathf.Cos(r)); }    // 本地 Z
            float Radius(Foot f, Vector2 n) => f.h.x * Mathf.Abs(Vector2.Dot(Ax(f), n)) + f.h.y * Mathf.Abs(Vector2.Dot(Az(f), n));
            var d = b.c - a.c;
            foreach (var n in new[] { Ax(a), Az(a), Ax(b), Az(b), Vector2.right, Vector2.up })
                if (Mathf.Abs(Vector2.Dot(d, n)) >= Radius(a, n) + Radius(b, n) + gap - 1e-4f) return false;
            return true;
        }
    }
}
