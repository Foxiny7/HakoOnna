using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// V1.4（2026-11-26）：容器的锁具和 3 个摆放点。
    ///
    /// 锁具整组在 Visual/Lock 下，默认隐藏，由 ContainerVisual.SetLocked 显示 / 开锁：
    /// <list type="bullet">
    /// <item>挂锁（南京錠）：黄铜锁身、底下半圆、铁锁梁，挂在一个向外伸出的铁锁鼻上。</item>
    /// <item>葛籠、米びつ：盖子前沿垂下一块搭扣片，锁鼻从片上的长孔穿出来；長持用盖子上原来的搭扣（Fit_Hasp）。</item>
    /// <item>洋服箪笥、茶箪笥：右门上横着一块搭扣片扣住左门的锁鼻（拉手上方 15 cm）。下駄箱：搭扣片从柜子右侧面绕过柜角扣住门。
    ///   押入れ：右扇的搭扣片扣住左扇的锁鼻。</item>
    /// <item>箪笥：一根竖着的铁闩压住三个拉手，下端插在地上的铁靴里，上端被顶上垂下的搭扣片和挂锁扣住。</item>
    /// <item>不用链子：不和“生锈的锁链”、秘密出口的锁链混，也不像装饰物“封死”的样子（绳子、封条、灰）。</item>
    /// </list>
    /// 开锁时挂锁掉下来、搭扣片转开（ContainerVisual.LockPart），最后整组消失。没上锁的容器和以前一模一样。
    /// 每把锁合成 3–4 个网格（Fit_Lock_*，存在预制体旁边的 *_Meshes.asset 里），名字以 Fit_ 开头，量容器尺寸时跳过。
    /// 坐标是容器本地的真实尺寸（场景里 ×1.25）。
    /// </summary>
    public static partial class ContainerPrefabBuilder
    {
        const string LockName = "Lock";
        const string LockMeshPrefix = "Fit_Lock_";
        // 挂锁：锁身宽 5.8 cm、方的部分高 5 cm、厚 2.4 cm，底下半圆；锁梁直径 9 mm、直的部分 2.8 cm；锁鼻的杆直径 7 mm
        const float PadW = .058f, PadH = .05f, PadD = .024f, ShD = .009f, ShLeg = .028f, RodD = .007f;
        const float ShX = PadW / 2f - .012f;            // 锁梁两条腿的 x
        const float PadOut = .0125f;                     // 锁梁所在的面在搭扣片前面多少
        const float StapleOut = .027f;                   // 锁鼻伸出搭扣片中心面多少（锁梁前面留 3 mm）

        /// <summary>挂点（锁鼻下面那根杆的中心）到锁身中心的竖直距离：锁梁内侧顶点压在杆上。</summary>
        static float HangDrop => PadH / 2f + ShLeg + ShX - ShD / 2f - RodD / 2f;

        /// <summary>预制体里 1、2 号摆放点离 0 号的距离（米，真实尺寸；场景里 ×1.25）。只是没调 ShuffleItemSlots 时的样子，每局会重新摆。</summary>
        public static float SlotSpacing(ContainerKind kind) => kind switch
        {
            ContainerKind.Oshiire => .25f,     // 中间那层隔板的右半边（右扇推开后露出来的那一半）
            ContainerKind.YofukuTansu => .28f,
            ContainerKind.ChaTansu => .28f,
            ContainerKind.GetaBako => .25f,
            // 抽屉里（内宽 1.12 m）。LocalSession 会把 Oku_Tansu_03 的 ItemAnchor 往本地 −X 挪 0.34 m（+X 那边抽屉拉开后压进客用被褥），
            // 那边只剩 0.35 m 宽：生成器把那一个的摆放范围改成不压被褥的那一段，东西沿进深排（HouseBlockoutGenerator.ItemSlots.cs）
            ContainerKind.Tansu => .32f,
            ContainerKind.Nagamochi => .42f,
            ContainerKind.Tsuzura => .24f,
            _ => .21f,                         // Komebitsu
        };

        /// <summary>
        /// 3 个摆放点，都是 ItemAnchor 的子物体、同一个高度。预制体里排成一排（0 = ItemSlot_0 居中，1 = ItemSlot_1 本地 −X，
        /// 2 = ItemSlot_2 本地 +X）；每局由程序调 ContainerVisual.ShuffleItemSlots(seed, sizes) 按每件东西的大小随机摆开
        /// （用户 2026-11-26：不用工整，每局都随机、错落，放上去的东西不重叠就行）。能放东西的范围（SlotArea）在这里写进 ContainerVisual。
        /// </summary>
        static Transform[] ItemSlots(Transform anchor, ContainerKind kind, ContainerVisual cv)
        {
            float dx = SlotSpacing(kind);
            cv.ConfigureItemArea(SlotArea(kind));
            return new[]
            {
                ArtKit.Empty(anchor, "ItemSlot_0", Vector3.zero),
                ArtKit.Empty(anchor, "ItemSlot_1", new Vector3(-dx, 0f, 0f)),
                ArtKit.Empty(anchor, "ItemSlot_2", new Vector3(dx, 0f, 0f)),
            };
        }

        /// <summary>
        /// ItemAnchor 周围能放东西的地方（ItemAnchor 本地，真实尺寸）：左右各 x、前后各 y（前后取近的那边）。
        /// 押入れ只算右扇推开后露出来的那一半隔板；箪笥是抽屉的内底。
        /// </summary>
        public static Vector2 SlotRoom(ContainerKind kind)
        {
            var s = Sizes[kind];
            return kind switch
            {
                ContainerKind.Oshiire => new Vector2(s.x / 4f - K, s.z / 2f - K),
                ContainerKind.Tansu => new Vector2((s.x - 2f * K - .02f) / 2f - .006f, (s.z - K - .01f) / 2f - (K + .01f) / 2f),
                _ => new Vector2(s.x / 2f - K, s.z / 2f - K),
            };
        }

        /// <summary>写进 ContainerVisual 的范围（ItemAnchor 本地，真实尺寸）：以 ItemAnchor 为中心，SlotRoom 那么大。</summary>
        public static Rect SlotArea(ContainerKind kind)
        {
            var r = SlotRoom(kind);
            return new Rect(-r.x, -r.y, 2f * r.x, 2f * r.y);
        }

        static void BuildLock(Transform visual, ContainerVisual cv, ContainerKind kind, float w, float h, float d, Transform[] slots)
        {
            var root = ArtKit.Empty(visual, LockName, Vector3.zero);
            var fixedParts = new MeshBatch();
            var swing = new List<ContainerVisual.LockPart>();
            float yL, x = 0f, face, strapZ;   // yL：锁鼻下面那根杆的高度；face：锁鼻底板贴着的面；strapZ：搭扣片的中心面
            switch (kind)
            {
                case ContainerKind.Tsuzura:
                case ContainerKind.Komebitsu:
                    // 盖子前沿垂下来的搭扣片，锁鼻在箱身上（葛籠的黑漆口沿下面）
                    yL = h - .062f;
                    face = d / 2f + .001f;
                    strapZ = d / 2f + .019f;
                    StrapDown(root, swing, new Vector3(0f, h + .03f, strapZ), .105f, yL + .01f);
                    break;
                case ContainerKind.Nagamochi:
                    // 盖子上原来就有搭扣（Fit_Hasp，跟着盖子），锁鼻从锁板上伸出来穿过它；补一个暗色的长孔
                    yL = h - .058f;
                    face = d / 2f + .004f;
                    strapZ = d / 2f + .016f;
                    fixedParts.Box(D.Black, new Vector3(0f, yL + .01f, d / 2f + .0195f), new Vector3(.012f, .03f, .001f));
                    break;
                case ContainerKind.YofukuTansu:
                case ContainerKind.ChaTansu:
                {
                    // 右门上一块横的搭扣片，扣住左门的锁鼻；在两个拉手上方 15 cm
                    float knobY = kind == ContainerKind.YofukuTansu ? h * .5f : h * .55f;
                    yL = knobY + .15f;
                    x = -.022f;
                    face = d / 2f + .025f;
                    strapZ = d / 2f + .033f;
                    StrapSide(root, swing, new Vector3(.08f, yL + .01f, strapZ), .125f, .08f - x);
                    break;
                }
                case ContainerKind.GetaBako:
                {
                    // 搭扣片的合页在柜子右前角，片从侧面绕过来扣住门上的锁鼻（拉手上方 15 cm）
                    yL = h * .55f + .15f;
                    x = w / 2f - .055f;
                    face = d / 2f + .025f;
                    strapZ = d / 2f + .031f;
                    float hx = w / 2f + .004f;
                    StrapSide(root, swing, new Vector3(hx, yL + .01f, strapZ), .09f, hx - x);
                    fixedParts.Box(D.Iron, new Vector3(w / 2f + .0015f, yL + .01f, d / 2f - .011f), new Vector3(.003f, .032f, .078f));
                    break;
                }
                case ContainerKind.Oshiire:
                    // 右扇（前轨道，往左推开）的搭扣片扣住左扇的锁鼻，在两扇的交接处
                    yL = .95f;
                    x = -.03f;
                    face = d / 2f + .027f;
                    strapZ = d / 2f + .057f;
                    StrapSide(root, swing, new Vector3(.07f, yL + .01f, strapZ), .125f, .07f - x);
                    break;
                default: // Tansu
                {
                    // 竖着的铁闩压住三个拉手（拉手前面 5 mm），下端插在地上的铁靴里，上端被顶上垂下的搭扣片扣住
                    float bz = d / 2f + .051f;
                    fixedParts.Box(D.Iron, new Vector3(0f, (.032f + h - .012f) / 2f, bz), new Vector3(.032f, h - .044f, .012f));
                    fixedParts.Box(D.Iron, new Vector3(0f, .016f, d / 2f + .03f), new Vector3(.06f, .032f, .07f));
                    yL = h - .06f;
                    face = bz + .006f;
                    strapZ = d / 2f + .061f;
                    // 合页的固定片钉在柜顶上，伸出柜面到搭扣片的合页
                    fixedParts.Box(D.Iron, new Vector3(0f, h + .0015f, d / 2f + .014f), new Vector3(.036f, .003f, .1f));
                    StrapDown(root, swing, new Vector3(0f, h + .004f, strapZ), .09f, yL + .01f);
                    break;
                }
            }

            // 锁鼻：贴面的底板 + 上下两根往外伸的杆 + 杆头一根竖杆；锁梁从两根杆中间穿过、压在下面那根上
            var iron = D.Iron;
            float len = strapZ + StapleOut - face;
            var along = Quaternion.Euler(90f, 0f, 0f);
            fixedParts.Box(iron, new Vector3(x, yL + .01f, face + .002f), new Vector3(.026f, .042f, .004f));
            foreach (float dy in new[] { 0f, .02f })
                fixedParts.Cyl(iron, new Vector3(x, yL + dy, face), RodD / 2f, RodD / 2f, len, 8, true, along);
            fixedParts.Cyl(iron, new Vector3(x, yL - RodD / 2f, face + len - RodD / 2f), RodD / 2f, RodD / 2f, .02f + RodD, 8);
            Finish(fixedParts, root, "Fixed");

            // 挂锁：原点在挂点；锁身、锁梁各一个网格
            var padlock = ArtKit.Empty(root, "Padlock", new Vector3(x, yL, strapZ + PadOut));
            var body = ArtKit.Empty(padlock, "Body", new Vector3(0f, -HangDrop, 0f));
            var bm = new MeshBatch();
            var brass = D.Brass;
            bm.Box(brass, Vector3.zero, new Vector3(PadW, PadH, PadD));
            bm.Cyl(brass, new Vector3(0f, -PadH / 2f, -PadD / 2f), PadW / 2f, PadW / 2f, PadD, 20, true, along);
            // 前面一圈略凸的框和底下的钥匙孔
            bm.Box(brass, new Vector3(0f, .004f, PadD / 2f + .0008f), new Vector3(PadW - .012f, PadH - .016f, .0016f));
            bm.Box(D.Black, new Vector3(0f, -PadH / 2f - .006f, PadD / 2f + .0005f), new Vector3(.0045f, .014f, .001f));
            bm.Cyl(D.Black, new Vector3(0f, -PadH / 2f + .004f, PadD / 2f), .0042f, .0042f, .001f, 10, true, along);
            Finish(bm, body, "PadBody");

            var shackle = ArtKit.Empty(body, "Shackle", Vector3.zero);
            var sm = new MeshBatch();
            var steel = D.IronWorn; // 锁梁比锁鼻亮一点，U 形才看得出来
            float top = PadH / 2f + ShLeg;
            foreach (float sx in new[] { -ShX, ShX })
                sm.Cyl(steel, new Vector3(sx, PadH / 2f - .006f, 0f), ShD / 2f, ShD / 2f, ShLeg + .006f, 10, false);
            const int arcN = 7;
            for (int i = 0; i < arcN; i++)
            {
                float a0 = Mathf.PI * i / arcN, a1 = Mathf.PI * (i + 1) / arcN;
                var p0 = new Vector3(ShX * Mathf.Cos(a0), top + ShX * Mathf.Sin(a0), 0f);
                var p1 = new Vector3(ShX * Mathf.Cos(a1), top + ShX * Mathf.Sin(a1), 0f);
                var dir = p1 - p0;
                // 每节往两头各多伸 1 mm，接缝处不露缝
                sm.Cyl(steel, p0 - dir.normalized * .001f, ShD / 2f, ShD / 2f, dir.magnitude + .002f, 10, false,
                    Quaternion.FromToRotation(Vector3.up, dir));
            }
            Finish(sm, shackle, "Shackle");

            cv.ConfigureLock(root, padlock, shackle, swing.ToArray(), slots);
        }

        /// <summary>从盖子前沿（或柜顶）垂下来的搭扣片，合页在上端，开锁时往前上方翻开。</summary>
        static void StrapDown(Transform root, List<ContainerVisual.LockPart> swing, Vector3 hinge, float len, float slotY)
        {
            var strap = ArtKit.Empty(root, "Strap", hinge);
            var mb = new MeshBatch();
            mb.Box(D.Iron, new Vector3(0f, -len / 2f, 0f), new Vector3(.032f, len, .004f));
            mb.Box(D.Black, new Vector3(0f, slotY - hinge.y, .0021f), new Vector3(.012f, .03f, .001f));
            mb.Cyl(D.Iron, new Vector3(-.018f, 0f, 0f), .004f, .004f, .036f, 8, true, Quaternion.Euler(0f, 0f, -90f));
            Finish(mb, strap, "Strap");
            swing.Add(new ContainerVisual.LockPart { part = strap, openEuler = new Vector3(-100f, 0f, 0f) });
        }

        /// <summary>横着的搭扣片：合页（竖轴）在右端，片往左伸，开锁时往前转开。</summary>
        static void StrapSide(Transform root, List<ContainerVisual.LockPart> swing, Vector3 hinge, float len, float slotDist)
        {
            var strap = ArtKit.Empty(root, "Strap", hinge);
            var mb = new MeshBatch();
            mb.Box(D.Iron, new Vector3(-len / 2f, 0f, 0f), new Vector3(len, .032f, .004f));
            mb.Box(D.Black, new Vector3(-slotDist, 0f, .0021f), new Vector3(.012f, .03f, .001f));
            mb.Cyl(D.Iron, new Vector3(0f, -.018f, 0f), .004f, .004f, .036f, 8);
            Finish(mb, strap, "Strap");
            swing.Add(new ContainerVisual.LockPart { part = strap, openEuler = new Vector3(0f, 100f, 0f) });
        }

        /// <summary>合成网格挂到 parent 下（名字 Fit_Lock_*）；不进场景的细节网格列表，存盘时由 SaveUvMeshes 存进预制体的网格文件。</summary>
        static void Finish(MeshBatch mb, Transform parent, string name)
        {
            var go = mb.Build(parent, LockMeshPrefix + name);
            if (go == null) return;
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            MeshBatch.Created.Remove(mesh);
            GameObjectUtility.SetStaticEditorFlags(go, 0); // 挂锁会掉下来、搭扣片会转：不能是静态的
        }
    }
}
