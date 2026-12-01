using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 后院生锈铁桶焚烧炉（焼却炉）的表现层（美术负责，纯表现，不同步；每个客户端自己调），在场景的 Gameplay/Incinerator_Shokyakuro 上。
    /// 对应 Docs/HakoOnna_Originality_Rework.md 2.2 的点火四步：
    /// <list type="bullet">
    /// <item><c>SetRemains(true)</c>：尸骨布包放进炉里。</item>
    /// <item><c>SetWood(true)</c>：柴放进去（两捆竖着插在桶里，露出桶口）。</item>
    /// <item><c>SetGasoline(true)</c>：浇上汽油（柴上和炉边地上湿了一片）。</item>
    /// <item><c>Ignite()</c>：点着。火苗、火星、烟，一盏照亮后院的火光，桶底的风孔透出红光。</item>
    /// <item><c>BurnOut()</c>：烧完（30 秒到）。火灭，只剩一缕烟和桶里的灰。</item>
    /// <item><c>ResetAll()</c>：回到空炉子（新的一局）。</item>
    /// </list>
    /// 迟加入的人：按现在的状态把上面几个依次调一遍，Ignite(true) 表示火已经烧起来了（不从小火苗开始）。
    /// 铁桶本身、垫的砖、靠着的桶盖是静态的；桶有一个 BoxCollider 挡路。声音不在这里放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IncineratorVisual : MonoBehaviour
    {
        const float Kindle = 2.5f;   // 从点着到烧旺（秒）
        const float Die = 4f;        // 烧完以后火光暗下去（秒）

        [SerializeField] GameObject remains;
        [SerializeField] GameObject wood;
        [SerializeField] GameObject gasoline;
        [Tooltip("烧完以后桶里的灰")] [SerializeField] GameObject burnt;
        [Tooltip("桶底风孔里的红光")] [SerializeField] GameObject holeGlow;
        [SerializeField] ParticleSystem flames;
        [SerializeField] ParticleSystem embers;
        [SerializeField] ParticleSystem smoke;
        [SerializeField] Light glow;
        [SerializeField] float glowPeak = 3.2f;
        [SerializeField] float flameRate = 45f, emberRate = 25f, smokeRate = 8f;
        [Tooltip("探索者站的地方，也是倒汽油时站的地方（离炉子中心 0.72 m，2026-11-30 拿法 7 从 1 m 挪近）")]
        [SerializeField] Transform interactPoint;

        float age = -1f;      // 点着了多久；< 0 = 没点着
        float dying = -1f;    // 烧完了多久；< 0 = 还没烧完

        public bool HasRemains => remains != null && remains.activeSelf;
        public bool HasWood => wood != null && wood.activeSelf;
        public bool HasGasoline => gasoline != null && gasoline.activeSelf;
        /// <summary>正在烧。</summary>
        public bool IsBurning => age >= 0f && dying < 0f;
        /// <summary>已经烧完。</summary>
        public bool IsBurntOut => dying >= 0f;
        /// <summary>探索者站的地方，+Z 朝炉子。</summary>
        public Transform InteractPoint => interactPoint;
        /// <summary>倒汽油时模型站的地方（拿法 7，ExplorerHands.Pour 用）：就是 InteractPoint，站在这里出油口正好落在炉口里。</summary>
        public Transform ActionStand => interactPoint;

        public void SetRemains(bool on) { if (remains != null) remains.SetActive(on); }
        public void SetWood(bool on) { if (wood != null) wood.SetActive(on); }
        public void SetGasoline(bool on) { if (gasoline != null) gasoline.SetActive(on); }

        /// <summary>点着。alreadyBurning = 火已经烧旺了（迟加入的人用）。</summary>
        public void Ignite(bool alreadyBurning = false)
        {
            if (age >= 0f) return;
            age = alreadyBurning ? Kindle : 0f;
            dying = -1f;
            if (burnt != null) burnt.SetActive(false);
            if (holeGlow != null) holeGlow.SetActive(true);
            if (glow != null) glow.enabled = true;
            Play(flames);
            Play(embers);
            Play(smoke);
            Apply();
        }

        /// <summary>烧完：火灭了，柴和布包不见了，桶里只剩灰，还冒一缕烟。</summary>
        public void BurnOut()
        {
            if (dying >= 0f) return;
            if (age < 0f) age = Kindle;
            dying = 0f;
            SetRemains(false);
            SetWood(false);
            SetGasoline(false);
            if (burnt != null) burnt.SetActive(true);
            Stop(flames);
            Stop(embers);
            Apply();
        }

        /// <summary>回到空炉子。</summary>
        public void ResetAll()
        {
            age = dying = -1f;
            SetRemains(false);
            SetWood(false);
            SetGasoline(false);
            if (burnt != null) burnt.SetActive(false);
            if (holeGlow != null) holeGlow.SetActive(false);
            if (glow != null) glow.enabled = false;
            Clear(flames);
            Clear(embers);
            Clear(smoke);
        }

        void Update()
        {
            if (age < 0f) return;
            age += Time.deltaTime;
            if (dying >= 0f) dying += Time.deltaTime;
            Apply();
        }

        void Apply()
        {
            float up = Mathf.Clamp01(age / Kindle);
            float down = dying < 0f ? 1f : 1f - Mathf.Clamp01(dying / Die);
            float level = up * up * down;
            Rate(flames, flameRate * Mathf.Lerp(.25f, 1f, up));
            Rate(embers, emberRate * up);
            Rate(smoke, dying < 0f ? smokeRate * Mathf.Lerp(.4f, 1f, up) : smokeRate * .25f);
            if (glow != null)
            {
                float flicker = .8f + .2f * Mathf.PerlinNoise(age * 9f, 3.7f) + .07f * Mathf.Sin(age * 47f);
                glow.intensity = glowPeak * (dying < 0f ? level * flicker : Mathf.Max(level * flicker, .06f * down + .02f));
                glow.enabled = glow.intensity > .01f;
            }
            if (holeGlow != null && dying >= Die) holeGlow.SetActive(false);
        }

        static void Play(ParticleSystem ps) { if (ps != null) ps.Play(true); }
        static void Stop(ParticleSystem ps) { if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
        static void Clear(ParticleSystem ps) { if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); }

        static void Rate(ParticleSystem ps, float rate)
        {
            if (ps == null) return;
            var em = ps.emission;
            em.rateOverTime = rate;
        }

#if UNITY_EDITOR
        /// <summary>生成场景时用。</summary>
        public void EditorConfigure(GameObject remains, GameObject wood, GameObject gasoline, GameObject burnt, GameObject holeGlow,
            ParticleSystem flames, ParticleSystem embers, ParticleSystem smoke, Light glow, Transform interactPoint)
        {
            this.remains = remains; this.wood = wood; this.gasoline = gasoline; this.burnt = burnt; this.holeGlow = holeGlow;
            this.flames = flames; this.embers = embers; this.smoke = smoke; this.glow = glow; this.interactPoint = interactPoint;
            foreach (var go in new[] { remains, wood, gasoline, burnt, holeGlow })
                if (go != null) go.SetActive(false);
            if (glow != null) glow.enabled = false;
        }
#endif
    }
}
