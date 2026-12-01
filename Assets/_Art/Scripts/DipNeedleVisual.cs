using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 伏角计的针（Docs/HakoOnna_Originality_Rework.md 7.6）：她在楼上，针往上翘（往表冠那边）；在楼下往下垂；
    /// 和你在同一层时是平的。针像真的指针一样摆过去、晃几下才停；拿在手上时还会轻轻抖。
    /// <list type="bullet">
    /// <item>纯表现，不同步，不放声音。拿着它的那个客户端按自己算出的结果调 <see cref="SetReading"/>。</item>
    /// <item>针（Needle）和夜光漆（NeedleLume）是模型里的两个子物体，原点都在表盘中心，一起转。夜光漆自己发绿光，黑里也看得见。</item>
    /// <item>轴和“往上”是哪边，由编辑器菜单“Hako/Art/物品：材质、预制体和目录”从模型算好写进来，不要手改。</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DipNeedleVisual : MonoBehaviour
    {
        [SerializeField] Transform needle;
        [SerializeField] Transform lume;
        [Tooltip("表盘的法线（针的父物体的本地坐标）")] [SerializeField] Vector3 axis = Vector3.up;
        [Tooltip("绕 axis 转正角度时针往表冠那边翘就是 1，反过来是 -1")] [SerializeField] float upSign = 1f;
        [Tooltip("翘起、下垂的角度（度）")] [SerializeField] float tilt = 35f;
        [Tooltip("回弹的硬度：越大摆得越快")] [SerializeField] float stiffness = 32f;
        [Tooltip("阻尼：越小晃得越久")] [SerializeField] float damping = 4.5f;
        [Tooltip("拿在手上时针的轻微抖动（度）")] [SerializeField] float tremble = 1.2f;

        Quaternion needleRest, lumeRest;
        bool cached;
        float angle, velocity, target, seed;

        /// <summary>现在显示的读数：1 = 她在楼上，-1 = 楼下，0 = 同一层。</summary>
        public int Reading { get; private set; }

        /// <summary>拿在手上时设成 true（针会轻轻抖），放下、收起来设成 false。</summary>
        public bool Held { get; set; }

        void Awake()
        {
            Cache();
            seed = Random.value * 100f;
        }

        void Cache()
        {
            if (cached || needle == null) return;
            needleRest = needle.localRotation;
            lumeRest = lume != null ? lume.localRotation : Quaternion.identity;
            cached = true;
        }

        /// <summary>她在楼上传正数，在楼下传负数，同一层传 0。针摆过去、晃几下停住。</summary>
        public void SetReading(int floorDelta)
        {
            Reading = floorDelta > 0 ? 1 : floorDelta < 0 ? -1 : 0;
            target = Reading * tilt * upSign;
        }

        /// <summary>直接停在读数上，不摆（生成时、编辑器里拍图用）。</summary>
        public void Snap(int floorDelta)
        {
            SetReading(floorDelta);
            angle = target;
            velocity = 0f;
            Apply(angle);
        }

        void Update()
        {
            if (needle == null) return;
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            velocity += (stiffness * (target - angle) - damping * velocity) * dt;
            angle += velocity * dt;
            float shake = Held ? (Mathf.PerlinNoise(seed, Time.time * 2.3f) - .5f) * 2f * tremble : 0f;
            Apply(angle + shake);
        }

        void Apply(float degrees)
        {
            Cache();
            if (needle == null) return;
            var q = Quaternion.AngleAxis(degrees, axis);
            needle.localRotation = q * needleRest;
            if (lume != null) lume.localRotation = q * lumeRest;
        }
    }
}
