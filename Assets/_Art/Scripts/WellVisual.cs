using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>井上能装的三件（尸骨路线，Docs/HakoOnna_Originality_Rework.md 2.2）。</summary>
    public enum WellPart { Pulley, Rope, Bucket }

    /// <summary>尸骨现在在哪：还在井底、捞上来挂在井口、已经被人拿走。</summary>
    public enum WellRemains { InWell, Raised, Taken }

    /// <summary>
    /// 后院水井的表现层（美术负责，纯表现，不同步；每个客户端自己调），在场景的 Gameplay/Well_Ido 上。
    /// <list type="bullet">
    /// <item><c>SetInstalled(WellPart.Pulley, true)</c>：装上一件。三件谁先谁后都行，每种组合都有样子：
    ///   滑轮挂在横梁的铁钩上；绳子没有滑轮时是一盘放在井架脚边，有滑轮就穿过去；木桶没装齐时放在井边地上，装齐了吊在井口。</item>
    /// <item><c>SalvageProgress = 0..1</c>：打捞读条。桶放下去、停一会儿、提上来，后半段桶上压着尸骨布包。松手就设回 0。</item>
    /// <item><c>Remains = WellRemains.Raised</c>：捞上来了，布包留在井口的桶上；有人背走以后设成 Taken。</item>
    /// </list>
    /// 井圈、木盖、井架是场景里的静态网格，不归这个组件管。声音不在这里放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WellVisual : MonoBehaviour
    {
        // 打捞读条里的三段：放下去、在水里捞、提上来
        const float DownEnd = .35f, UpStart = .55f;

        [SerializeField] GameObject pulley;
        [Tooltip("一盘绳子，放在井架脚边")] [SerializeField] GameObject ropeCoil;
        [Tooltip("从井架柱子到滑轮、绕过滑轮的那一段")] [SerializeField] GameObject ropeRun;
        [Tooltip("从滑轮垂下去的那一段：原点在滑轮边上，网格往下 1 m，按长度缩放 Y")] [SerializeField] Transform ropeDrop;
        [Tooltip("没装齐时放在井边地上的木桶")] [SerializeField] GameObject bucketOnGround;
        [Tooltip("装齐以后吊在绳头上的木桶：原点 = 绳头")] [SerializeField] Transform bucketOnRope;
        [Tooltip("压在桶上的尸骨布包（bucketOnRope 的子物体）")] [SerializeField] GameObject remains;
        [Tooltip("探索者站的地方（井没盖住的那一侧）")] [SerializeField] Transform interactPoint;
        [SerializeField] float restDrop = .44f;   // 平时绳子垂多长（米）：桶底在井口上面一点
        [SerializeField] float deepDrop = 2.5f;   // 放到底垂多长：桶没进水面以下
        [SerializeField] float looseDrop = .3f;   // 没挂桶时绳头垂多长

        [SerializeField] bool hasPulley, hasRope, hasBucket;
        [SerializeField] WellRemains remainsState = WellRemains.InWell;
        [SerializeField, Range(0f, 1f)] float salvage;

        public bool IsInstalled(WellPart part) => part == WellPart.Pulley ? hasPulley : part == WellPart.Rope ? hasRope : hasBucket;
        /// <summary>三件都装上了（可以打捞）。</summary>
        public bool AllInstalled => hasPulley && hasRope && hasBucket;
        /// <summary>探索者站的地方，+Z 朝井。</summary>
        public Transform InteractPoint => interactPoint;
        /// <summary>尸骨布包捞上来以后所在的位置（它的预制体原点）。</summary>
        public Transform RemainsAnchor => remains != null ? remains.transform : null;

        /// <summary>装上 / 拿掉一件。</summary>
        public void SetInstalled(WellPart part, bool on)
        {
            if (part == WellPart.Pulley) hasPulley = on;
            else if (part == WellPart.Rope) hasRope = on;
            else hasBucket = on;
            Refresh();
        }

        /// <summary>打捞读条 0–1（三件没装齐时没有效果）。松手设回 0；读完以后设 Remains = Raised，再设回 0。</summary>
        public float SalvageProgress
        {
            get => salvage;
            set { salvage = Mathf.Clamp01(value); Refresh(); }
        }

        /// <summary>尸骨在哪。开局是 InWell。</summary>
        public WellRemains Remains
        {
            get => remainsState;
            set { remainsState = value; Refresh(); }
        }

        void OnEnable() => Refresh();
#if UNITY_EDITOR
        void OnValidate() { if (pulley != null) Refresh(); }
#endif

        void Refresh()
        {
            bool threaded = hasPulley && hasRope;
            bool ready = AllInstalled;
            if (pulley != null) pulley.SetActive(hasPulley);
            if (ropeCoil != null) ropeCoil.SetActive(hasRope);
            if (ropeRun != null) ropeRun.SetActive(threaded);
            if (bucketOnGround != null) bucketOnGround.SetActive(hasBucket && !ready);

            float drop = !ready ? looseDrop : Mathf.Lerp(restDrop, deepDrop, Depth(salvage));
            if (ropeDrop != null)
            {
                ropeDrop.gameObject.SetActive(threaded);
                ropeDrop.localScale = new Vector3(1f, drop, 1f);
                if (bucketOnRope != null)
                {
                    bucketOnRope.gameObject.SetActive(ready);
                    bucketOnRope.localPosition = ropeDrop.localPosition + Vector3.down * drop;
                }
            }
            if (remains != null)
                remains.SetActive(ready && (remainsState == WellRemains.Raised
                                            || (remainsState == WellRemains.InWell && salvage >= UpStart)));
        }

        /// <summary>读条 → 放下去多少（0 = 平时的位置，1 = 到底）。</summary>
        static float Depth(float t)
        {
            if (t <= 0f) return 0f;
            if (t < DownEnd) return Mathf.SmoothStep(0f, 1f, t / DownEnd);
            if (t < UpStart) return 1f;
            return 1f - Mathf.SmoothStep(0f, 1f, (t - UpStart) / (1f - UpStart));
        }

#if UNITY_EDITOR
        /// <summary>生成场景时用。</summary>
        public void EditorConfigure(GameObject pulley, GameObject ropeCoil, GameObject ropeRun, Transform ropeDrop, GameObject bucketOnGround,
            Transform bucketOnRope, GameObject remains, Transform interactPoint, float restDrop, float deepDrop)
        {
            this.pulley = pulley; this.ropeCoil = ropeCoil; this.ropeRun = ropeRun; this.ropeDrop = ropeDrop;
            this.bucketOnGround = bucketOnGround; this.bucketOnRope = bucketOnRope; this.remains = remains;
            this.interactPoint = interactPoint; this.restDrop = restDrop; this.deepDrop = deepDrop;
            hasPulley = hasRope = hasBucket = false;
            remainsState = WellRemains.InWell;
            salvage = 0f;
            Refresh();
        }
#endif
    }
}
