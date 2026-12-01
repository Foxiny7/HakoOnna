using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 猎枪（Docs/HakoOnna_Originality_Rework.md 2.6）：上下双管，掰开装弹。
    /// <list type="bullet">
    /// <item><see cref="Break"/>(true)：枪管绕铰链往下转 40°，露出两个弹膛；(false) 合上。</item>
    /// <item><see cref="SetLoaded"/>(n)：弹膛里有几发（先下管，再上管）。合上时看不见，掰开才看得见。</item>
    /// <item><see cref="SetEjected"/>(true)：两发散弹从弹膛里退出来一截（2.5 cm），装弹、退壳时用。</item>
    /// <item><see cref="SetPose"/>：直接摆成掰开多少、每一发拉出来多少，不放动画（ExplorerHands 装弹时每帧调）。</item>
    /// <item>拿在手上的几个点（枪托、弹膛口、前托、两发的底火）也由编辑器算好写在这里，ExplorerHands 用。</item>
    /// </list>
    /// 纯表现，不同步，不放声音；开枪的火光、后坐也不在这里。枪管（Barrels）和两发散弹（Shell_Lower、Shell_Upper）
    /// 是模型里的子物体；轴、方向由编辑器菜单“Hako/Art/物品：材质、预制体和目录”从模型算好写进来，不要手改。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShotgunVisual : MonoBehaviour
    {
        [SerializeField] Transform barrels;
        [Tooltip("铰链轴（枪管的父物体的本地坐标）")] [SerializeField] Vector3 hinge = Vector3.right;
        [Tooltip("掰开的角度（带符号：转正角度是枪口往下）")] [SerializeField] float openAngle = 40f;
        [Tooltip("下管、上管里的散弹，和枪管是同一个父物体")] [SerializeField] Transform[] shells = new Transform[0];
        [Tooltip("散弹退出来的方向和距离（父物体的本地坐标，合上时的样子）")] [SerializeField] Vector3 shellOut;
        [Tooltip("掰开、合上要几秒")] [SerializeField] float breakSeconds = .22f;
        [Tooltip("退出来、推进去要几秒")] [SerializeField] float ejectSeconds = .12f;

        [Header("拿在手上（ExplorerHands 用）")]
        [Tooltip("枪托底的中间（根节点坐标，合着）")] [SerializeField] Vector3 butt;
        [Tooltip("弹膛口：两个弹膛中间（根节点坐标，合着）")] [SerializeField] Vector3 breech;
        [Tooltip("枪口朝哪（根节点坐标，合着）")] [SerializeField] Vector3 bore = Vector3.forward;
        [Tooltip("枪的上方（根节点坐标，合着）")] [SerializeField] Vector3 top = Vector3.up;
        [Tooltip("前托：左手托着的地方（枪管的坐标，跟着枪管转）")] [SerializeField] ItemGrip forend;
        [Tooltip("下管、上管那发底火那头的中间（各自的坐标）")] [SerializeField] Vector3[] rims = new Vector3[0];

        Quaternion barrelsRest;
        Vector3 pivot;
        Vector3[] shellPos;
        Quaternion[] shellRot;
        float[] pull = new float[0];
        Vector3 boreInBarrels, topInBarrels;
        bool cached;
        float open, openTarget, eject, ejectTarget;

        /// <summary>是不是掰开着（按目标算，动画还没放完也算）。</summary>
        public bool IsOpen => openTarget > .5f;

        /// <summary>弹膛里有几发。</summary>
        public int Loaded { get; private set; } = 2;

        /// <summary>枪托底、弹膛口（根节点坐标，合着）。</summary>
        public Vector3 Butt => butt;
        public Vector3 Breech => breech;
        /// <summary>枪口、枪的上方（根节点坐标，合着）。</summary>
        public Vector3 Bore => bore;
        public Vector3 Top => top;
        /// <summary>前托的握点，在 <see cref="Barrels"/> 的坐标里。</summary>
        public ItemGrip Forend => forend;
        /// <summary>枪管（掰开时绕铰链转）。</summary>
        public Transform Barrels => barrels;

        /// <summary>现在枪口朝哪、枪管的上方（世界坐标；掰开时跟着枪管往下转）。</summary>
        public Vector3 BoreNow
        {
            get
            {
                Cache();
                return barrels != null ? barrels.TransformDirection(boreInBarrels) : transform.TransformDirection(bore);
            }
        }

        public Vector3 TopNow
        {
            get
            {
                Cache();
                return barrels != null ? barrels.TransformDirection(topInBarrels) : transform.TransformDirection(top);
            }
        }

        /// <summary>第 shell 发（0 下管、1 上管）底火那头的中间，世界坐标。</summary>
        public Vector3 Rim(int shell)
        {
            if (shell < 0 || shell >= shells.Length || shells[shell] == null) return transform.TransformPoint(breech);
            return shells[shell].TransformPoint(shell < rims.Length ? rims[shell] : Vector3.zero);
        }

        void Awake() => Cache();

        void Cache()
        {
            if (cached || barrels == null) return;
            barrelsRest = barrels.localRotation;
            pivot = barrels.localPosition;
            boreInBarrels = barrels.InverseTransformDirection(transform.TransformDirection(bore));
            topInBarrels = barrels.InverseTransformDirection(transform.TransformDirection(top));
            pull = new float[shells.Length];
            shellPos = new Vector3[shells.Length];
            shellRot = new Quaternion[shells.Length];
            for (int i = 0; i < shells.Length; i++)
            {
                if (shells[i] == null) continue;
                shellPos[i] = shells[i].localPosition;
                shellRot[i] = shells[i].localRotation;
            }
            cached = true;
        }

        /// <summary>掰开（true）或合上（false）。</summary>
        public void Break(bool open) => openTarget = open ? 1f : 0f;

        /// <summary>弹膛里显示几发（0–2，先下管）。</summary>
        public void SetLoaded(int count)
        {
            Loaded = Mathf.Clamp(count, 0, shells.Length);
            for (int i = 0; i < shells.Length; i++)
                if (shells[i] != null) shells[i].gameObject.SetActive(i < Loaded);
        }

        /// <summary>散弹从弹膛里退出来一截（true）或推到底（false）。</summary>
        public void SetEjected(bool ejected) => ejectTarget = ejected ? 1f : 0f;

        /// <summary>
        /// 直接摆成这样，不放动画：open01 掰开多少（0 合着、1 全开），lowerPull、upperPull 下管、上管那发从弹膛里拉出来多少米。
        /// 装弹时 ExplorerHands 每帧调；和 Break、SetEjected 的动画不打架（目标一起设好）。
        /// </summary>
        public void SetPose(float open01, float lowerPull = 0f, float upperPull = 0f)
        {
            Cache();
            open = openTarget = Mathf.Clamp01(open01);
            if (pull.Length > 0) pull[0] = lowerPull;
            if (pull.Length > 1) pull[1] = upperPull;
            Apply();
        }

        /// <summary>直接变成这个样子，不放动画（生成时、编辑器里拍图用）。</summary>
        public void Snap(bool isOpen, int loaded, bool ejected)
        {
            Break(isOpen);
            SetEjected(ejected);
            SetLoaded(loaded);
            open = openTarget;
            eject = ejectTarget;
            Apply();
        }

        void Update()
        {
            if (Mathf.Approximately(open, openTarget) && Mathf.Approximately(eject, ejectTarget)) return;
            open = Mathf.MoveTowards(open, openTarget, Time.deltaTime / Mathf.Max(.02f, breakSeconds));
            eject = Mathf.MoveTowards(eject, ejectTarget, Time.deltaTime / Mathf.Max(.02f, ejectSeconds));
            Apply();
        }

        void Apply()
        {
            Cache();
            if (barrels == null) return;
            float t = open * open * (3f - 2f * open);
            var q = Quaternion.AngleAxis(openAngle * t, hinge);
            barrels.localRotation = q * barrelsRest;
            var outDir = shellOut.sqrMagnitude > 1e-10f ? shellOut.normalized : Vector3.zero;
            for (int i = 0; i < shells.Length; i++)
            {
                var s = shells[i];
                if (s == null) continue;
                float extra = i < pull.Length ? pull[i] : 0f;
                s.localPosition = pivot + q * (shellPos[i] - pivot + shellOut * eject + outDir * extra);
                s.localRotation = q * shellRot[i];
            }
        }
    }
}
