using System;
using System.Collections.Generic;
using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 容器的表现层（美术负责）。
    ///
    /// 时序约定：
    ///   读条（开箱进度）期间 —— 容器保持关闭，进度只在 UI 上显示，本组件不参与。
    ///   读条完成            —— 程序设置 IsOpen = true，播放打开动画。
    ///   玩家停止交互        —— 程序设置 IsOpen = false，播放关闭动画。
    ///   开箱致死            —— 程序调用 PlayGrab()（不设置 IsOpen）。
    ///
    /// V1.4（2026-11-26）上锁和一箱多件：
    ///   开局上锁            —— 程序调用 SetLocked(true)：挂上锁（只是显示，不挡任何交互逻辑）。
    ///   用钥匙开锁完成      —— 程序调用 SetLocked(false)：锁梁弹开、挂锁掉到地上、片刻后整组锁具消失。
    ///   中途加入 / 重连     —— SetLockedImmediate(bool)，不播动画。
    ///   没钥匙按 E          —— RattleLock()：挂锁晃、门 / 盖 / 抽屉被拽得动一下。
    ///   摆放点              —— ItemSlots[0..2] = ItemAnchor 的子物体 ItemSlot_0..2，跟着 ItemAnchor 走。
    ///   每局开局            —— 所有客户端用同一个 seed、同样的东西调 ShuffleItemSlots(seed, sizes)：按每件东西的大小随机摆开，
    ///                          左右顺序、间隔、前后、转角每局都不一样，不重叠、不出容器。
    ///   放回一件            —— FitItemSlot(slot, sizes)：别的东西不动，给这一件找空地方。
    ///
    /// 没有 Animator 时用代码驱动门、抽屉、盖子；以后加了 Animator，
    /// 会同时收到 bool 参数 "IsOpen" 和 trigger "Grab"。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class ContainerVisual : MonoBehaviour
    {
        [Serializable]
        public class MovingPart
        {
            public Transform part;
            [Tooltip("完全打开时相对关闭位置的本地位移")] public Vector3 openOffset;
            [Tooltip("完全打开时相对关闭姿态的本地旋转（度）")] public Vector3 openEuler;
            [HideInInspector] public Vector3 closedPos;
            [HideInInspector] public Quaternion closedRot = Quaternion.identity;
            [HideInInspector] public bool cached;
        }

        /// <summary>开锁时跟着转开的锁具零件（搭扣片），绕自己的原点（合页）转。</summary>
        [Serializable]
        public class LockPart
        {
            public Transform part;
            [Tooltip("开锁时转开的本地欧拉角")] public Vector3 openEuler;
            [HideInInspector] public Quaternion restRot = Quaternion.identity;
        }

        static readonly int IsOpenId = Animator.StringToHash("IsOpen");
        static readonly int GrabId = Animator.StringToHash("Grab");

        // 开锁动画（秒 / 米，容器本地的真实尺寸）
        const float ShacklePop = .08f;   // 锁梁弹起
        const float ShackleLift = .014f;
        const float Release = .13f;      // 挂锁离开锁鼻、搭扣开始转开
        const float StrapSwing = .3f;
        const float RestAfterLanding = .5f;
        const float Shrink = .16f;
        const float Gravity = 9.8f;
        const float LieHeight = .014f;   // 平躺时原点（锁梁挂点）离地的高度
        const float RattleLife = .9f;

        [SerializeField] MovingPart[] parts = Array.Empty<MovingPart>();
        [SerializeField] Animator animator;
        [Tooltip("打开动画时长（秒）")] [SerializeField] float openSeconds = 0.35f;
        [Tooltip("关闭动画时长（秒）")] [SerializeField] float closeSeconds = 0.3f;
        [Tooltip("仅编辑器预览用：拖动查看打开姿态，运行时无效")]
        [Range(0f, 1f)] [SerializeField] float editorPreview;

        [Header("V1.4：锁和摆放点（生成预制体时填好）")]
        [Tooltip("整组锁具（锁鼻、搭扣、挂锁）；没上锁时隐藏")] [SerializeField] Transform lockRoot;
        [Tooltip("挂锁：原点在锁梁挂住锁鼻的地方，开锁时整块掉下来")] [SerializeField] Transform padlock;
        [Tooltip("锁梁：开锁时弹起")] [SerializeField] Transform shackle;
        [SerializeField] LockPart[] lockParts = Array.Empty<LockPart>();
        [Tooltip("3 个摆放点：ItemAnchor 的子物体 ItemSlot_0..2")] [SerializeField] Transform[] itemSlots = Array.Empty<Transform>();
        [Tooltip("能放东西的范围（ItemAnchor 本地、真实尺寸）：x / y = 本地 X / Z 的最小值，width / height = 宽 / 深。宽比深小时东西沿进深排")]
        [SerializeField] Rect slotArea;
        [Tooltip("仅编辑器预览用：勾上显示锁。运行时无效——开局都不上锁，等程序调用 SetLocked")]
        [SerializeField] bool editorPreviewLocked;

        bool isOpen;
        float amount; // 当前动画位置 0 = 关，1 = 开

        bool locked;
        bool slotsShuffled;
        int slotSeed;
        bool lockCached, previewDirty;
        Vector3 padlockRestPos, shackleRestPos;
        Quaternion padlockRestRot = Quaternion.identity;
        float lockAge = -1f;   // 开锁动画播了多久；-1 = 没在播
        float landedAge = -1f; // 挂锁落地多久；-1 = 还没落地
        Vector3 fallVel;
        Quaternion lieRot;
        float fallStartY;
        bool bounced;
        float rattleAge = -1f;

        /// <summary>打开动画开始时触发（可接开门音效）。</summary>
        public event Action Opened;
        /// <summary>关闭动画开始时触发（可接关门音效）。</summary>
        public event Action Closed;
        /// <summary>拉入动画开始时触发（可接音效或镜头效果）。</summary>
        public event Action GrabPlayed;
        /// <summary>开锁动画开始（锁梁“咔”地弹开）时触发，接开锁音效。SetLockedImmediate 不触发。</summary>
        public event Action Unlocked;
        /// <summary>挂锁掉到地上时触发，接落地的“哐啷”声。</summary>
        public event Action LockDropped;
        /// <summary>RattleLock() 时触发，接晃锁的“咔哒咔哒”声和提示文字。</summary>
        public event Action LockRattled;

        /// <summary>读条完成后设为 true；停止交互后设为 false。</summary>
        public bool IsOpen
        {
            get => isOpen;
            set
            {
                if (isOpen == value) return;
                isOpen = value;
                if (value) FinishUnlock();
                if (HasController()) animator.SetBool(IsOpenId, value);
                if (value) Opened?.Invoke();
                else Closed?.Invoke();
            }
        }

        /// <summary>当前是否上锁（只是表现层的状态，规则以服务器为准）。</summary>
        public bool IsLocked => locked;

        /// <summary>开锁动画还没播完（挂锁还在掉、或者躺在地上还没消失）。</summary>
        public bool IsUnlocking => lockAge >= 0f;

        /// <summary>
        /// 3 个摆放点（V1.4 一箱最多 3 件）：ItemAnchor 的子物体 ItemSlot_0..2，i 号点放第 i 件。
        /// 每局由 ShuffleItemSlots 按每件东西的大小随机摆开（用户 2026-11-26：每局都随机、错落，不重叠就行）。
        /// 都在容器内底（押入れ在中间那层隔板上），物品的底面贴着摆放点放，朝向用摆放点的 rotation（里面可能已经转了 90° 或 180°）。
        /// 箪笥的 ItemAnchor 会被 LocalSession.ConfigureDrawer 挪到最下层抽屉，三个点是它的子物体，会一起走。
        /// </summary>
        public Transform[] ItemSlots => itemSlots;

        /// <summary>摆放点的参照：容器内底中间、不转（V1.3 一箱一件时东西放这里）。</summary>
        public Transform ItemAnchor => itemSlots.Length > 0 && itemSlots[0] != null ? itemSlots[0].parent : null;

        /// <summary>能放东西的范围（ItemAnchor 本地、真实尺寸）：x / y = 本地 X / Z 的最小值，width / height = 宽 / 深。</summary>
        public Rect ItemArea => slotArea;

        /// <summary>物品之间、物品和内壁之间至少留的空（米，场景里的大小）。</summary>
        public const float SlotGap = .015f;
        /// <summary>每件随机转的小角度（度），放不下时先少转。另外还会整个转 0 / 90 / 180 / 270°。</summary>
        public const float SlotTurnMin = 2f, SlotTurnMax = 12f;
        /// <summary>sizes 给 null 时每件按这么大摆（米，场景里的大小）。</summary>
        public static readonly Vector2 DefaultItemSize = new Vector2(.21f, .15f);

        /// <summary>
        /// 每局开局，所有客户端（包括迟加入的）对每个容器调一次：按容器里每件东西的大小随机摆开——
        /// 左右的顺序、间隔、前后、转角都随机，保证不重叠、不出容器。放东西之前调。
        /// sizes[i] = i 号点上那件东西平放时的占地（米，场景里的大小）：x = 沿物品本地 X、y = 沿物品本地 Z；空着的给 Vector2.zero。
        /// 同一个 seed、同样的 sizes，每台机器结果一样（整数随机数）。sizes 给 null = 三个点都按 DefaultItemSize 摆。
        /// 返回 false = 东西太大放不下，这时挤着放（会重叠）。
        /// 程序一直没调的话，进游戏时按容器名字摆一次（每局都一样）。
        /// </summary>
        public bool ShuffleItemSlots(int seed, Vector2[] sizes = null)
        {
            if (!SlotsReady()) return false;
            slotsShuffled = true;
            slotSeed = seed;
            int n = itemSlots.Length;
            var size = new Vector2[n];
            for (int i = 0; i < n; i++) size[i] = sizes == null ? DefaultItemSize : i < sizes.Length ? Footprint(sizes[i]) : Vector2.zero;
            var f = GetSlotFrame();
            var rng = new SlotRandom(seed);
            float maxB = f.LB - 2f * SlotGap, mid = (f.b0 + f.b1) / 2f;

            // 有东西的点：随机排左右顺序，随机整个转 0 / 90 / 180 / 270° 再加一个小角度
            var order = new List<int>(n);
            for (int i = 0; i < n; i++)
                if (size[i] != Vector2.zero) order.Add(i);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = Mathf.Min(i, (int)(rng.Next() * (i + 1)));
                (order[i], order[j]) = (order[j], order[i]);
            }
            var yaw = new float[n];
            var quarter = new int[n];
            bool ok = true;
            foreach (int i in order)
            {
                quarter[i] = Mathf.Min(3, (int)(rng.Next() * 4f));
                yaw[i] = rng.Sign() * rng.Range(SlotTurnMin, SlotTurnMax);
                // 前后放得下：先少转，再不转，再换个朝向
                for (int t = 0; t < 4 && f.B(size[i], Psi(yaw[i], quarter[i])) > maxB; t++) yaw[i] *= .5f;
                if (f.B(size[i], Psi(yaw[i], quarter[i])) > maxB) yaw[i] = 0f;
                if (f.B(size[i], Psi(yaw[i], quarter[i])) > maxB) quarter[i] = (quarter[i] + 1) % 4;
                if (f.B(size[i], Psi(yaw[i], quarter[i])) > maxB)
                {
                    ok = false;
                    quarter[i] = f.B(size[i], 0f) > f.B(size[i], 90f) ? 1 : 0;   // 取前后占得少的朝向
                }
            }
            // 左右放得下：先都少转，还不行就把最省宽度的那件转 90°
            for (int guard = 0; guard < 24; guard++)
            {
                float need = (order.Count + 1) * SlotGap;
                foreach (int i in order) need += f.A(size[i], Psi(yaw[i], quarter[i]));
                if (need <= f.LA + 1e-5f) break;
                bool less = false;
                foreach (int i in order)
                {
                    if (yaw[i] == 0f) continue;
                    yaw[i] = Mathf.Abs(yaw[i]) > .3f ? yaw[i] * .5f : 0f;
                    less = true;
                }
                if (less) continue;
                int best = -1;
                float gain = 1e-4f;
                foreach (int i in order)
                {
                    float g = f.A(size[i], Psi(yaw[i], quarter[i])) - f.A(size[i], Psi(yaw[i], quarter[i] + 1));
                    if (g > gain && f.B(size[i], Psi(yaw[i], quarter[i] + 1)) <= maxB) { gain = g; best = i; }
                }
                if (best < 0) { ok = false; break; }
                quarter[best] = (quarter[best] + 1) % 4;
            }

            // 剩下的宽度随机分到各个空隙里；前后一件靠前一件靠后
            int m = order.Count;
            float used = (m + 1) * SlotGap;
            foreach (int i in order) used += f.A(size[i], Psi(yaw[i], quarter[i]));
            float slack = f.LA - used;   // < 0：放不下，挤着放
            var share = new float[m + 1];
            float shares = 0f;
            for (int j = 0; j <= m; j++)
            {
                share[j] = rng.Range(.2f, 1f);
                shares += share[j];
            }
            float a = f.a0, side = rng.Sign();
            for (int k = 0; k < m; k++)
            {
                int i = order[k];
                float psi = Psi(yaw[i], quarter[i]);
                float eA = f.A(size[i], psi), room = Mathf.Max(0f, (maxB - f.B(size[i], psi)) / 2f);
                a += SlotGap + slack * share[k] / shares;
                Place(i, f, a + eA / 2f, mid + side * rng.Range(.2f, 1f) * room, psi);
                a += eA;
                side = -side;
            }

            // 空着的点先停在最长的空段中间（放回时 FitItemSlot 会重新找地方）
            var parked = (Vector2[])size.Clone();
            for (int i = 0; i < n; i++)
            {
                if (size[i] != Vector2.zero) continue;
                var span = Longest(FreeSpans(f, parked, -1), f);
                Place(i, f, (span.x + span.y) / 2f, mid, 0f);
                parked[i] = new Vector2(Mathf.Max(.001f, Mathf.Min(DefaultItemSize.x, span.y - span.x)), .001f);
            }
            return ok;
        }

        /// <summary>
        /// 放回一件到空着的 slot 号点：先在剩下的空地方给它随机找个位置和朝向，别的东西不动；
        /// 空地方都不够大时，把旁边的东西往两边推开（只沿一个方向挪，前后、转角不变）；还不行就全部重摆。
        /// sizes = 容器里现在每个点上的东西（这一件也算上，空着的给 Vector2.zero），和 ShuffleItemSlots 一样。所有客户端都调。
        /// 返回 false = 加上这件以后怎么摆都放不下（只有奥の間的箪笥放汽油罐时会这样），这时会重叠：可以不让放回。
        /// </summary>
        public bool FitItemSlot(int slot, Vector2[] sizes)
        {
            if (!SlotsReady() || sizes == null || slot < 0 || slot >= itemSlots.Length || slot >= sizes.Length) return false;
            var size = Footprint(sizes[slot]);
            if (size == Vector2.zero) return false;
            var f = GetSlotFrame();
            float maxB = f.LB - 2f * SlotGap, mid = (f.b0 + f.b1) / 2f;
            var rng = new SlotRandom(unchecked(slotSeed * 31 + 7919 * (slot + 1)));
            var spans = FreeSpans(f, sizes, slot);
            int q0 = Mathf.Min(3, (int)(rng.Next() * 4f));
            float yaw0 = rng.Sign() * rng.Range(SlotTurnMin, SlotTurnMax);
            foreach (float less in new[] { 1f, .5f, .25f, 0f })
                for (int t = 0; t < 2; t++)
                {
                    float psi = Psi(yaw0 * less, q0 + t);
                    float eA = f.A(size, psi), eB = f.B(size, psi);
                    if (eB > maxB + 1e-5f) continue;
                    int fits = 0;
                    foreach (var s in spans)
                        if (s.y - s.x >= eA - 1e-5f) fits++;
                    if (fits == 0) continue;
                    int pick = Mathf.Min(fits - 1, (int)(rng.Next() * fits));
                    foreach (var s in spans)
                    {
                        if (s.y - s.x < eA - 1e-5f || pick-- > 0) continue;
                        float room = Mathf.Max(0f, (maxB - eB) / 2f);
                        Place(slot, f, s.x + eA / 2f + rng.Next() * Mathf.Max(0f, s.y - s.x - eA), mid + rng.Sign() * rng.Range(.2f, 1f) * room, psi);
                        return true;
                    }
                }

            // 空段都不够大：这件不转、取沿排的方向占得少的朝向，把旁边的东西沿排的方向推开一点（前后、转角不变），挑推得最少的空隙
            float psi0 = f.A(size, 0f) <= f.A(size, 90f) ? 0f : 90f;
            if (f.B(size, psi0) > maxB + 1e-5f) psi0 = 90f - psi0;
            float eA0 = f.A(size, psi0), eB0 = f.B(size, psi0);
            var others = new List<int>();
            for (int j = 0; j < itemSlots.Length && j < sizes.Length; j++)
                if (j != slot && Footprint(sizes[j]) != Vector2.zero) others.Add(j);
            others.Sort((u, v) => CenterA(f, u).CompareTo(CenterA(f, v)));
            int m = others.Count;
            var c = new float[m];
            var e = new float[m];
            for (int k = 0; k < m; k++)
            {
                c[k] = CenterA(f, others[k]);
                e[k] = f.A(Footprint(sizes[others[k]]), itemSlots[others[k]].localEulerAngles.y);
            }
            // 往两边挤到头时每件的位置
            var minC = new float[m];
            var maxC = new float[m];
            for (int k = 0; k < m; k++) minC[k] = (k == 0 ? f.a0 + SlotGap : minC[k - 1] + e[k - 1] / 2f + SlotGap) + e[k] / 2f;
            for (int k = m - 1; k >= 0; k--) maxC[k] = (k == m - 1 ? f.a1 - SlotGap : maxC[k + 1] - e[k + 1] / 2f - SlotGap) - e[k] / 2f;
            int bestGap = -1;
            float bestMove = float.MaxValue, bestX = 0f;
            var pushed = new float[m];
            for (int g = 0; g <= m && eB0 <= maxB + 1e-5f; g++)
            {
                float lo = (g > 0 ? minC[g - 1] + e[g - 1] / 2f + SlotGap : f.a0 + SlotGap) + eA0 / 2f;
                float hi = (g < m ? maxC[g] - e[g] / 2f - SlotGap : f.a1 - SlotGap) - eA0 / 2f;
                if (lo > hi + 1e-5f) continue;
                float left = g > 0 ? c[g - 1] + e[g - 1] / 2f : f.a0, right = g < m ? c[g] - e[g] / 2f : f.a1;
                float x = Mathf.Clamp((left + right) / 2f, lo, Mathf.Max(lo, hi));
                float move = Push(c, e, g, x, eA0, pushed);
                if (move < bestMove - 1e-6f) { bestMove = move; bestGap = g; bestX = x; }
            }
            if (bestGap >= 0)
            {
                Push(c, e, bestGap, bestX, eA0, pushed);
                for (int k = 0; k < m; k++)
                {
                    var t = itemSlots[others[k]];
                    var p = t.localPosition;
                    if (f.alongX) p.x = pushed[k] / f.k;
                    else p.z = pushed[k] / f.k;
                    t.localPosition = p;
                }
                Place(slot, f, bestX, mid + rng.Sign() * rng.Range(.2f, 1f) * Mathf.Max(0f, (maxB - eB0) / 2f), psi0);
                return true;
            }
            // 推也推不开（别的东西转着、朝向占地方）：全部重摆
            return ShuffleItemSlots(unchecked(slotSeed * 31 + 7919 * (slot + 1) + 1), sizes);
        }

        float CenterA(SlotFrame f, int j)
        {
            var p = itemSlots[j].localPosition * f.k;
            return f.alongX ? p.x : p.z;
        }

        /// <summary>新的一件（宽 eA）放在第 g 个空隙、中心 x：左边的往左推、右边的往右推到刚好隔开 SlotGap。返回一共推了多远。</summary>
        static float Push(float[] c, float[] e, int g, float x, float eA, float[] result)
        {
            float move = 0f, limit = x - eA / 2f - SlotGap;
            for (int k = g - 1; k >= 0; k--)
            {
                float nc = Mathf.Min(c[k], limit - e[k] / 2f);
                move += c[k] - nc;
                result[k] = nc;
                limit = nc - e[k] / 2f - SlotGap;
            }
            limit = x + eA / 2f + SlotGap;
            for (int k = g; k < c.Length; k++)
            {
                float nc = Mathf.Max(c[k], limit + e[k] / 2f);
                move += nc - c[k];
                result[k] = nc;
                limit = nc + e[k] / 2f + SlotGap;
            }
            return move;
        }

        /// <summary>摆的方向和范围：一般沿 ItemAnchor 本地 X 排（A），前后是本地 Z（B）；范围窄而深时反过来。单位是场景里的米。</summary>
        struct SlotFrame
        {
            public bool alongX;
            public float k;                // 场景里的米 / ItemAnchor 本地单位
            public float a0, a1, b0, b1;
            public float LA => a1 - a0;
            public float LB => b1 - b0;
            public float A(Vector2 size, float psi) { var e = Extent(size, psi); return alongX ? e.x : e.y; }
            public float B(Vector2 size, float psi) { var e = Extent(size, psi); return alongX ? e.y : e.x; }
        }

        /// <summary>只用整数运算的随机数（xorshift32），同一个 seed 每台机器都一样。</summary>
        struct SlotRandom
        {
            uint state;

            public SlotRandom(int seed)
            {
                state = unchecked((uint)seed * 2654435761u) ^ 0x9E3779B9u;
                if (state == 0u) state = 1u;
                for (int i = 0; i < 4; i++) Next();   // 相邻的 seed 先拉开
            }

            public float Next()
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return (state >> 8) / 16777216f;   // [0, 1)
            }

            public float Range(float a, float b) => a + Next() * (b - a);
            public float Sign() => Next() < .5f ? -1f : 1f;
        }

        bool SlotsReady()
        {
            if (itemSlots == null || itemSlots.Length < 3 || slotArea.width <= 0f || slotArea.height <= 0f) return false;
            foreach (var t in itemSlots)
                if (t == null) return false;
            return true;
        }

        SlotFrame GetSlotFrame()
        {
            var anchor = ItemAnchor;
            float k = anchor != null ? Mathf.Abs(anchor.lossyScale.x) : 1f;
            if (k < 1e-4f) k = 1f;
            var r = slotArea;
            return r.width >= r.height
                ? new SlotFrame { alongX = true, k = k, a0 = r.xMin * k, a1 = r.xMax * k, b0 = r.yMin * k, b1 = r.yMax * k }
                : new SlotFrame { alongX = false, k = k, a0 = r.yMin * k, a1 = r.yMax * k, b0 = r.xMin * k, b1 = r.xMax * k };
        }

        static float Psi(float yaw, int quarter) => yaw + 90f * (quarter % 4);

        static Vector2 Footprint(Vector2 v) => v.x > 0f && v.y > 0f ? v : Vector2.zero;

        /// <summary>转了 psi 度以后的外框（沿本地 X、沿本地 Z 的全长）。</summary>
        static Vector2 Extent(Vector2 size, float psi)
        {
            float c = Mathf.Abs(Mathf.Cos(psi * Mathf.Deg2Rad)), s = Mathf.Abs(Mathf.Sin(psi * Mathf.Deg2Rad));
            return new Vector2(size.x * c + size.y * s, size.x * s + size.y * c);
        }

        void Place(int i, SlotFrame f, float a, float b, float psi)
        {
            var t = itemSlots[i];
            if (t == null) return;
            t.localPosition = (f.alongX ? new Vector3(a, 0f, b) : new Vector3(b, 0f, a)) / f.k;
            t.localRotation = Quaternion.Euler(0f, psi, 0f);
        }

        /// <summary>沿 A 方向，除了 skip 号点、别的有东西的点占掉以后剩下的空段（已经扣掉留空：空段里放得下多宽的东西）。</summary>
        List<Vector2> FreeSpans(SlotFrame f, Vector2[] sizes, int skip)
        {
            var taken = new List<Vector2>();
            for (int j = 0; j < itemSlots.Length && j < sizes.Length; j++)
            {
                var sz = Footprint(sizes[j]);
                if (j == skip || sz == Vector2.zero || itemSlots[j] == null) continue;
                var p = itemSlots[j].localPosition * f.k;
                float c = f.alongX ? p.x : p.z, e = f.A(sz, itemSlots[j].localEulerAngles.y);
                taken.Add(new Vector2(c - e / 2f, c + e / 2f));
            }
            taken.Sort((u, v) => u.x.CompareTo(v.x));
            var spans = new List<Vector2>();
            float lo = f.a0 + SlotGap;
            foreach (var u in taken)
            {
                if (u.x - SlotGap > lo) spans.Add(new Vector2(lo, u.x - SlotGap));
                lo = Mathf.Max(lo, u.y + SlotGap);
            }
            if (f.a1 - SlotGap > lo) spans.Add(new Vector2(lo, f.a1 - SlotGap));
            return spans;
        }

        static Vector2 Longest(List<Vector2> spans, SlotFrame f)
        {
            float c = (f.a0 + f.a1) / 2f;
            var best = new Vector2(c, c);
            foreach (var s in spans)
                if (s.y - s.x > best.y - best.x) best = s;
            return best;
        }

        /// <summary>程序没调 ShuffleItemSlots 时用的 seed：容器名字（例如 Tsugi_Tansu_02）的哈希。</summary>
        int DefaultSlotSeed()
        {
            string key = transform.parent != null ? transform.parent.name : name;
            uint h = 2166136261u;
            foreach (char ch in key) { h ^= ch; h = unchecked(h * 16777619u); }
            return unchecked((int)h);
        }

        /// <summary>跳过动画直接到位（例如中途加入或重连时同步状态）。</summary>
        public void SetOpenImmediate(bool open)
        {
            isOpen = open;
            amount = open ? 1f : 0f;
            if (open) FinishUnlock();
            if (HasController()) animator.SetBool(IsOpenId, open);
            Apply(amount);
        }

        public void PlayGrab()
        {
            if (HasController()) animator.SetTrigger(GrabId);
            GrabPlayed?.Invoke();
        }

        /// <summary>
        /// 上锁 / 开锁。上锁立刻挂上；开锁（运行时）播一小段动画：锁梁弹开、搭扣转开、挂锁掉到地上，
        /// 约 1.2 秒后整组锁具消失。动画只是表现，调用以后 IsLocked 立刻是 false。
        /// </summary>
        public void SetLocked(bool value)
        {
            CacheLockPose();
            if (value)
            {
                StopUnlock();
                locked = true;
                ShowLock(true);
                return;
            }
            if (!locked && lockAge < 0f) { ShowLock(false); return; }
            locked = false;
            StopRattle();
            ResetLockPose();
            if (!Application.isPlaying || lockRoot == null || padlock == null || !lockRoot.gameObject.activeSelf)
            {
                ShowLock(false);
                Unlocked?.Invoke();
                return;
            }
            BeginUnlock();
            Unlocked?.Invoke();
        }

        /// <summary>
        /// 仅审图 / 测试用（编辑器里、不播放也行）：挂上锁，再把开锁动画推进到第 seconds 秒（每步 1/60 秒）。
        /// seconds &lt; 0 = 只挂上锁。动画播完就和开过锁一样（锁具隐藏）。不触发事件以外的任何逻辑。
        /// </summary>
        public void PreviewUnlock(float seconds)
        {
            CacheLockPose();
            StopUnlock();
            locked = true;
            ShowLock(true);
            previewDirty = false;
            if (seconds < 0f || lockRoot == null || padlock == null) return;
            locked = false;
            BeginUnlock();
            const float dt = 1f / 60f;
            for (float t = 0f; t + dt * .5f < seconds && lockAge >= 0f; t += dt) TickUnlock(dt);
        }

        void BeginUnlock()
        {
            lockAge = 0f;
            landedAge = -1f;
            bounced = false;
            fallVel = new Vector3(0f, 0f, .32f);
            fallStartY = padlockRestPos.y;
            // 每个容器掉下来的朝向不一样，但每次都一样（按位置算）
            var p = transform.position;
            float yaw = Mathf.Repeat(p.x * 37.1f + p.z * 11.7f, 70f) - 35f;
            lieRot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-90f, 0f, 0f);
        }

        /// <summary>直接切到上锁 / 没上锁，不播动画（中途加入、重连）。</summary>
        public void SetLockedImmediate(bool value)
        {
            CacheLockPose();
            StopUnlock();
            locked = value;
            ShowLock(value);
        }

        /// <summary>
        /// 晃一下（没钥匙时按 E）：挂锁来回摆，门 / 盖 / 抽屉被拽得动一下又弹回去。
        /// 没上锁的容器也能调用（只有门 / 盖 / 抽屉动），例如猎杀时的效果。
        /// </summary>
        public void RattleLock()
        {
            if (lockAge >= 0f) return;
            rattleAge = 0f;
            LockRattled?.Invoke();
        }

        /// <summary>编辑器生成预制体时调用，记录关闭姿态。</summary>
        public void ConfigureParts(MovingPart[] newParts)
        {
            parts = newParts ?? Array.Empty<MovingPart>();
            CacheClosedPose(true);
            Apply(0f);
        }

        /// <summary>编辑器生成预制体时调用：登记锁具和摆放点。锁具整组先藏起来。</summary>
        public void ConfigureLock(Transform root, Transform lockBody, Transform lockShackle, LockPart[] swing, Transform[] slots)
        {
            lockRoot = root;
            padlock = lockBody;
            shackle = lockShackle;
            lockParts = swing ?? Array.Empty<LockPart>();
            itemSlots = slots ?? Array.Empty<Transform>();
            foreach (var lp in lockParts)
                if (lp != null && lp.part != null) lp.restRot = lp.part.localRotation;
            lockCached = false;
            CacheLockPose();
            locked = false;
            editorPreviewLocked = false;
            if (lockRoot != null) lockRoot.gameObject.SetActive(false);
        }

        /// <summary>
        /// 编辑器调用：能放东西的范围（ItemAnchor 本地、真实尺寸；x / y = 本地 X / Z 的最小值）。
        /// 生成预制体时按容器内底填；生成场景时奥の間的箪笥另外覆盖成抽屉里不压被褥的那一段（窄而深，东西沿进深排）。
        /// </summary>
        public void ConfigureItemArea(Rect area) => slotArea = area;

        void OnEnable()
        {
            CacheClosedPose(false);
            CacheLockPose();
            Apply(Application.isPlaying ? amount : editorPreview);
            if (Application.isPlaying && !slotsShuffled) ShuffleItemSlots(DefaultSlotSeed());
            if (Application.isPlaying)
            {
                if (lockAge >= 0f) FinishUnlock();
                ShowLock(locked);
            }
            else previewDirty = true;
        }

        void OnValidate()
        {
            CacheClosedPose(false);
            if (!Application.isPlaying)
            {
                Apply(editorPreview);
                previewDirty = true; // OnValidate 里不能 SetActive，留到 Update
            }
        }

        void Update()
        {
            if (!Application.isPlaying)
            {
                if (previewDirty)
                {
                    previewDirty = false;
                    CacheLockPose();
                    ShowLock(editorPreviewLocked || locked);
                }
                return;
            }

            float target = isOpen ? 1f : 0f;
            bool moved = false;
            if (!Mathf.Approximately(amount, target))
            {
                float seconds = isOpen ? openSeconds : closeSeconds;
                amount = Mathf.MoveTowards(amount, target, Time.deltaTime / Mathf.Max(0.01f, seconds));
                moved = true;
            }
            float tug = 0f;
            if (rattleAge >= 0f)
            {
                rattleAge += Time.deltaTime;
                if (rattleAge >= RattleLife) rattleAge = -1f;
                else if (amount <= 0f)
                {
                    // 拽两下：每下先拉开一点再弹回去（盖子约 1°，抽屉约 5 mm）
                    float a = rattleAge;
                    tug = a < .36f ? .012f * Mathf.Abs(Mathf.Sin(a * Mathf.PI / .18f)) * (1f - a * 1.2f) : 0f;
                }
                SwingPadlock(rattleAge < 0f ? -1f : rattleAge);
                moved = true;
            }
            if (moved) Pose(Mathf.SmoothStep(0f, 1f, amount) + tug);
            if (lockAge >= 0f) TickUnlock(Time.deltaTime);
        }

        void CacheClosedPose(bool force)
        {
            if (parts == null) return;
            foreach (var p in parts)
            {
                if (p == null || p.part == null) continue;
                if (p.cached && !force) continue;
                p.closedPos = p.part.localPosition;
                p.closedRot = p.part.localRotation;
                p.cached = true;
            }
        }

        // 注意：测试用反射按名字取 Apply(float)，不要加同名的重载
        void Apply(float value) => Pose(Mathf.SmoothStep(0f, 1f, value));

        /// <summary>按开度摆放活动件（t 已经过缓动；晃锁时会略大于 0）。</summary>
        void Pose(float t)
        {
            if (parts == null) return;
            foreach (var p in parts)
            {
                if (p == null || p.part == null || !p.cached) continue;
                p.part.localPosition = p.closedPos + p.openOffset * t;
                p.part.localRotation = p.closedRot * Quaternion.Euler(p.openEuler * t);
            }
        }

        // ---------------------------------------------------------------- 锁

        void CacheLockPose()
        {
            if (lockCached || padlock == null) return;
            padlockRestPos = padlock.localPosition;
            padlockRestRot = padlock.localRotation;
            if (shackle != null) shackleRestPos = shackle.localPosition;
            lockCached = true;
        }

        void ShowLock(bool show)
        {
            if (lockRoot != null && lockRoot.gameObject.activeSelf != show) lockRoot.gameObject.SetActive(show);
        }

        /// <summary>挂锁、锁梁、搭扣回到挂着的姿态。</summary>
        void ResetLockPose()
        {
            if (!lockCached) return;
            if (lockRoot != null) lockRoot.localScale = Vector3.one;
            if (padlock != null) padlock.SetLocalPositionAndRotation(padlockRestPos, padlockRestRot);
            if (shackle != null) shackle.localPosition = shackleRestPos;
            if (lockParts == null) return;
            foreach (var lp in lockParts)
                if (lp != null && lp.part != null) lp.part.localRotation = lp.restRot;
        }

        void StopUnlock()
        {
            lockAge = -1f;
            landedAge = -1f;
            StopRattle();
            ResetLockPose();
        }

        /// <summary>晃到一半被打断：门 / 盖 / 抽屉回到原来的开度。</summary>
        void StopRattle()
        {
            if (rattleAge < 0f) return;
            rattleAge = -1f;
            Pose(Mathf.SmoothStep(0f, 1f, amount));
        }

        /// <summary>开锁动画还在播的时候容器要打开了：直接收尾，免得门 / 盖穿过搭扣。</summary>
        void FinishUnlock()
        {
            if (lockAge < 0f) return;
            StopUnlock();
            ShowLock(locked);
        }

        void TickUnlock(float dt)
        {
            lockAge += dt;
            if (shackle != null)
                shackle.localPosition = shackleRestPos + Vector3.up * (ShackleLift * Mathf.SmoothStep(0f, 1f, lockAge / ShacklePop));
            if (lockParts != null)
            {
                float s = Mathf.SmoothStep(0f, 1f, (lockAge - Release) / StrapSwing);
                foreach (var lp in lockParts)
                    if (lp != null && lp.part != null) lp.part.localRotation = lp.restRot * Quaternion.Euler(lp.openEuler * s);
            }

            if (lockAge > Release && landedAge < 0f)
            {
                // 自由落体（容器本地坐标；容器底面 y = 0 就是地面），一边往前飘一边翻成平躺
                fallVel.y -= Gravity * dt;
                var pos = padlock.localPosition + fallVel * dt;
                float fall = Mathf.Max(.01f, fallStartY - LieHeight);
                float k = Mathf.Clamp01((fallStartY - pos.y) / fall);
                if (pos.y <= LieHeight)
                {
                    pos.y = LieHeight;
                    if (!bounced && fallVel.y < -1.2f)
                    {
                        // 弹一下
                        bounced = true;
                        fallVel = new Vector3(0f, -fallVel.y * .22f, fallVel.z * .4f);
                        LockDropped?.Invoke();
                    }
                    else
                    {
                        if (!bounced) LockDropped?.Invoke();
                        landedAge = 0f;
                        fallVel = Vector3.zero;
                        k = 1f;
                    }
                }
                padlock.localPosition = pos;
                padlock.localRotation = Quaternion.Slerp(padlockRestRot, lieRot, bounced ? 1f : Mathf.SmoothStep(0f, 1f, k));
            }
            else if (landedAge >= 0f)
            {
                landedAge += dt;
                if (landedAge > RestAfterLanding)
                {
                    float sc = 1f - Mathf.Clamp01((landedAge - RestAfterLanding) / Shrink);
                    if (lockRoot != null) lockRoot.localScale = Vector3.one * Mathf.Max(sc, .001f);
                    if (sc <= 0f)
                    {
                        StopUnlock();
                        ShowLock(locked);
                    }
                }
            }
        }

        /// <summary>晃锁时挂锁绕挂点左右摆；age &lt; 0 = 回到挂着的姿态。</summary>
        void SwingPadlock(float age)
        {
            if (padlock == null || !lockCached || lockAge >= 0f) return;
            float a = age < 0f ? 0f : 24f * Mathf.Sin(age * Mathf.PI * 2f * 2.6f) * Mathf.Exp(-age * 3.4f);
            float b = age < 0f ? 0f : 9f * Mathf.Sin(age * Mathf.PI * 2f * 3.1f + .6f) * Mathf.Exp(-age * 4f);
            padlock.localRotation = padlockRestRot * Quaternion.Euler(b, 0f, a);
        }

        bool HasController() =>
            Application.isPlaying && animator != null && animator.isActiveAndEnabled &&
            animator.runtimeAnimatorController != null;
    }
}
