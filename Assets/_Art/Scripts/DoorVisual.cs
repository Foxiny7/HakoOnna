using System;
using System.Collections.Generic;
using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 门的表现层（美术负责，不含玩法逻辑）。
    ///
    /// 推拉门：门扇挂在门洞一侧墙面的上轨道上，沿墙滑动：
    ///   开度 0 = 关（门扇盖住门洞），1 = 开（门扇停在门洞旁边的墙面上，门洞全宽可走）。
    /// 铰链门（只有便所隔间那一扇）：门扇绕门轴转，开度 1 = 向外转开 90°。
    /// 每扇门扇是一个子物体（Leaf_*），带 BoxCollider 和运动学 Rigidbody：关着时挡人，开着时贴在墙上（铰链门开着时贴着隔间板）。
    ///
    /// 程序（服务器权威）只需要：
    ///   · 设置 IsOpen（播放开 / 关动画）；中途加入、重连时用 SetOpenImmediate 直接到位；
    ///   · 准星打到的碰撞体用 DoorVisual.FromCollider(hit.collider) 判断是不是门；
    ///   · 关门前可以用 WorldClosedVolume 检查门口有没有人（这个组件不检查）。
    /// 锁着的门（縁側朝院子的玻璃拉门）：IsOpen 不起作用，交互时调用 Rattle() 晃一下。
    /// V1.4：运行时用 SetLocked(bool) 上锁 / 开锁（上锁的房间、主庭园的玻璃拉门）。
    /// 主庭园那两组玻璃拉门（2026-12-03 起能拉开）：中间两扇叠到旁边那扇上；关着时由 Structure 里看不见的 Window_Glass 挡人，
    /// 开到一半以后换成门扇自己的碰撞体（MakeOpenable）。别的玻璃拉门照旧只能晃。
    /// 场景是生成的，不要在场景里给门加组件；联网逻辑请在运行时挂（和容器一样）。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class DoorVisual : MonoBehaviour
    {
        [Serializable]
        public class Leaf
        {
            public Transform part;
            [Tooltip("完全打开时相对关闭位置的本地位移（沿墙）")] public Vector3 openOffset;
            [Tooltip("铰链门：完全打开时绕门轴转的角度（本地欧拉角，门扇的原点就是门轴）；推拉门留 0")] public Vector3 openEuler;
            [HideInInspector] public Vector3 closedPos;
            [HideInInspector] public Quaternion closedRot;
            [HideInInspector] public bool cached;

            public bool Hinged => openEuler.sqrMagnitude > 1e-6f;
        }

        static readonly List<DoorVisual> all = new List<DoorVisual>();

        /// <summary>场景里当前启用的所有门（含锁着的玻璃门）。</summary>
        public static IReadOnlyList<DoorVisual> All => all;

        [SerializeField] Leaf[] leaves = Array.Empty<Leaf>();
        [Tooltip("锁着的门不会打开，只能 Rattle()")] [SerializeField] bool locked;
        [Tooltip("开局状态")] [SerializeField] bool startOpen = true;
        [Tooltip("打开动画时长（秒）")] [SerializeField] float openSeconds = .55f;
        [Tooltip("关闭动画时长（秒）")] [SerializeField] float closeSeconds = .45f;
        [Tooltip("门洞（本地坐标）")] [SerializeField] Bounds opening;
        [Tooltip("门扇全部关上时占的空间（本地坐标）")] [SerializeField] Bounds closedVolume;
        [Tooltip("仅编辑器预览用：拖动查看开关，运行时无效")]
        [Range(0f, 1f)] [SerializeField] float editorPreview = 1f;
        [Tooltip("只在关着时挡人的碰撞体（能开的玻璃拉门：Structure 里那层看不见的 Window_Glass）")]
        [SerializeField] Collider[] closedColliders = Array.Empty<Collider>();
        [Tooltip("只在开着时挡人的碰撞体（能开的玻璃拉门：门扇自己的碰撞体，跟着门扇走）")]
        [SerializeField] Collider[] openColliders = Array.Empty<Collider>();

        bool isOpen;
        bool started;
        float amount;       // 当前开度 0..1
        float rattleAge = -1f;

        /// <summary>开门动画开始时触发（接拉门音效）。</summary>
        public event Action Opened;
        /// <summary>关门动画开始时触发（接拉门音效）。</summary>
        public event Action Closed;
        /// <summary>锁着的门被晃了一下（接“咔哒咔哒”音效、提示文字）。</summary>
        public event Action Rattled;

        public bool Locked => locked;
        /// <summary>开 / 关动画的时长（秒）：门的声音按它对齐停住、撞合的那一下（DoorFoley）。</summary>
        public float OpenSeconds => openSeconds;
        public float CloseSeconds => closeSeconds;
        /// <summary>开局状态（锁着的门永远是 false）。</summary>
        public bool StartsOpen => startOpen && !locked;
        /// <summary>当前动画开度：0 = 完全关上，1 = 完全打开。</summary>
        public float Amount => amount;
        /// <summary>动画还没走完。</summary>
        public bool IsMoving => !Mathf.Approximately(amount, isOpen ? 1f : 0f);
        /// <summary>门扇全部关上时占的世界空间（关门前查有没有人站在门口用）。</summary>
        public Bounds WorldClosedVolume => ToWorld(closedVolume);
        /// <summary>门洞的世界空间范围。</summary>
        public Bounds WorldOpening => ToWorld(opening);
        /// <summary>开、关时换着挡人的碰撞体（能开的玻璃拉门）。</summary>
        public bool SwapsColliders => openColliders != null && openColliders.Length > 0;

        /// <summary>目标状态。设置后播放动画；锁着的门忽略。</summary>
        public bool IsOpen
        {
            get => isOpen;
            set
            {
                EnsureStarted();
                if (locked || isOpen == value) return;
                isOpen = value;
                if (value) Opened?.Invoke();
                else Closed?.Invoke();
            }
        }

        /// <summary>跳过动画直接到位（中途加入、重连时同步状态）。</summary>
        public void SetOpenImmediate(bool open)
        {
            EnsureStarted();
            isOpen = open && !locked;
            amount = isOpen ? 1f : 0f;
            Apply(amount, 0f);
            ApplyColliders(amount);
        }

        /// <summary>
        /// 运行时改锁的状态（V1.4：納戸 / 便所 / 風呂朝廊下的门、主庭园那两组玻璃拉门，名字见美术 README）。
        /// 上锁：门立刻关上（开着就直接到位，不播动画、不触发 Closed）并锁住，之后设 IsOpen 不起作用，只能 Rattle()。
        /// 开锁：只解除锁定，门还是关着，之后和别的门一样开关。中途加入的客户端同样调用这个，再 SetOpenImmediate。
        /// </summary>
        public void SetLocked(bool value)
        {
            EnsureStarted();
            locked = value;
            if (!value) return;
            isOpen = false;
            amount = 0f;
            rattleAge = -1f;
            if (!Application.isPlaying) editorPreview = 0f;
            Apply(0f, 0f);
            ApplyColliders(0f);
        }

        /// <summary>晃一下（锁着的门被拉的时候；没锁的门也能用，例如猎杀时的效果）。</summary>
        public void Rattle()
        {
            rattleAge = 0f;
            Rattled?.Invoke();
        }

        /// <summary>碰撞体属于哪扇门：门扇自己的碰撞体，或者玻璃门对应的 Window_Glass（DoorLink）。不是门返回 null。</summary>
        public static DoorVisual FromCollider(Collider c)
        {
            if (c == null) return null;
            var link = c.GetComponent<DoorLink>();
            if (link != null && link.Door != null) return link.Door;
            return c.GetComponentInParent<DoorVisual>();
        }

        /// <summary>编辑器生成场景时调用：记录关闭姿态、门洞和关门占的空间，并摆到开局状态。</summary>
        public void Configure(Leaf[] newLeaves, Bounds localOpening, Bounds localClosedVolume, bool isLocked, bool open,
            float openTime, float closeTime)
        {
            leaves = newLeaves ?? Array.Empty<Leaf>();
            foreach (var l in leaves)
            {
                if (l == null || l.part == null) continue;
                l.closedPos = l.part.localPosition;
                l.closedRot = l.part.localRotation;
                l.cached = true;
            }
            opening = localOpening;
            closedVolume = localClosedVolume;
            locked = isLocked;
            startOpen = open && !isLocked;
            openSeconds = openTime;
            closeSeconds = closeTime;
            editorPreview = startOpen ? 1f : 0f;
            Apply(editorPreview, 0f);
        }

        /// <summary>
        /// 编辑器生成 / 补丁时调用（V1.4 3.4 主庭园那两组玻璃拉门，门要关着调）：每扇门扇开到哪（相对关闭位置的本地位移），
        /// 关着时由哪些碰撞体挡人（Structure 里看不见的 Window_Glass），开到一半以后换成哪些（门扇自己的）。
        /// </summary>
        public void MakeOpenable(Vector3[] leafOffsets, Collider[] whenClosed, Collider[] whenOpen)
        {
            for (int i = 0; i < leaves.Length && leafOffsets != null && i < leafOffsets.Length; i++)
                if (leaves[i] != null) leaves[i].openOffset = leafOffsets[i];
            closedColliders = whenClosed ?? Array.Empty<Collider>();
            openColliders = whenOpen ?? Array.Empty<Collider>();
            ApplyColliders(Application.isPlaying ? amount : editorPreview);
        }

        void OnEnable()
        {
            if (!all.Contains(this)) all.Add(this);
            if (Application.isPlaying) EnsureStarted();
            else Apply(editorPreview, 0f);
        }

        void OnDisable() => all.Remove(this);

        void OnValidate()
        {
            if (!Application.isPlaying) Apply(editorPreview, 0f);
        }

        void EnsureStarted()
        {
            if (started || !Application.isPlaying) return;
            started = true;
            isOpen = startOpen && !locked;
            amount = isOpen ? 1f : 0f;
            Apply(amount, 0f);
            ApplyColliders(amount);
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            EnsureStarted();
            float target = isOpen ? 1f : 0f;
            bool moved = false;
            if (!Mathf.Approximately(amount, target))
            {
                float seconds = isOpen ? openSeconds : closeSeconds;
                amount = Mathf.MoveTowards(amount, target, Time.deltaTime / Mathf.Max(.01f, seconds));
                moved = true;
            }
            float shake = 0f;
            if (rattleAge >= 0f)
            {
                rattleAge += Time.deltaTime;
                const float life = .45f;
                if (rattleAge >= life) rattleAge = -1f;
                else shake = Mathf.Sin(rattleAge * 70f) * Mathf.Exp(-rattleAge * 7f) * .009f;
                moved = true;
            }
            if (moved)
            {
                Apply(amount, shake);
                ApplyColliders(amount);
            }
        }

        /// <summary>开到一半以后换碰撞体（只在真的开关时换：编辑器里拖预览不动碰撞体）。</summary>
        void ApplyColliders(float value)
        {
            bool open = value >= .5f;
            if (closedColliders != null)
                foreach (var c in closedColliders)
                    if (c != null && c.enabled == open) c.enabled = !open;
            if (openColliders != null)
                foreach (var c in openColliders)
                    if (c != null && c.enabled != open) c.enabled = open;
        }

        void Apply(float value, float shake)
        {
            if (leaves == null) return;
            float t = Mathf.SmoothStep(0f, 1f, value);
            for (int i = 0; i < leaves.Length; i++)
            {
                var l = leaves[i];
                if (l == null || l.part == null || !l.cached) continue;
                // 晃的时候相邻门扇反向，像在轨道里碰撞
                float s = (i & 1) == 0 ? shake : -shake * .8f;
                if (l.Hinged)
                {
                    // 铰链门：绕门轴转；晃 = 在门框里碰一下（约 1°）
                    l.part.localRotation = l.closedRot * Quaternion.Euler(l.openEuler * t + l.openEuler.normalized * (s * 120f));
                    continue;
                }
                var along = l.openOffset.sqrMagnitude > 1e-8f ? l.openOffset.normalized : Vector3.right;
                l.part.localPosition = l.closedPos + l.openOffset * t + along * s;
            }
        }

        Bounds ToWorld(Bounds local)
        {
            var b = new Bounds(transform.TransformPoint(local.center), Vector3.zero);
            var e = local.extents;
            for (int i = 0; i < 8; i++)
                b.Encapsulate(transform.TransformPoint(local.center + new Vector3(
                    (i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z)));
            return b;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, .6f, .1f, .6f);
            var w = WorldOpening;
            Gizmos.DrawWireCube(w.center, w.size);
            Gizmos.color = new Color(.2f, .8f, 1f, .6f);
            var c = WorldClosedVolume;
            Gizmos.DrawWireCube(c.center, c.size);
        }
    }
}
