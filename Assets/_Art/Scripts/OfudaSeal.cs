using System;
using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 贴在东西上的一张符纸，会烧掉（美术负责，纯表现，不同步；每个客户端自己调）。
    /// 预制体在 Resources/Items/Ofuda_Stuck，由编辑器菜单“Hako/Art/符纸：贴上和烧掉”生成。
    /// <list type="bullet">
    /// <item>贴到容器上：<c>var seal = OfudaSeal.Stick(containerVisual, 0);</c>（0 = 第一张，1 = 第二张）。</item>
    /// <item>贴到别的东西上（猎杀中贴到她身上）：<c>OfudaSeal.Stick(parent, 位置, 朝外的方向, 纸的上方);</c></item>
    /// <item>烧掉：<c>seal.Burn();</c> 默认 2.5 秒（和 Ofuda_Burn.wav 一样长），烧完自己销毁，<see cref="Burned"/> 在纸烧光时触发。</item>
    /// <item>不烧、直接拿掉：<c>Destroy(seal.gameObject);</c></item>
    /// </list>
    /// 本地坐标：+Z 朝外（离开贴着的面），+Y 是符纸的上方，原点在纸背面的中心。大小不跟着父物体缩放，一直是 6.5 × 19 cm。
    /// 声音不在这里放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OfudaSeal : MonoBehaviour
    {
        public const string ResourcePath = "Items/Ofuda_Stuck";
        /// <summary>默认烧多久（秒），和 Ofuda_Burn.wav 一样长。</summary>
        public const float DefaultBurnSeconds = 2.5f;

        const float OrderMin = .06f, OrderSpan = .78f;   // 和 OfudaSealSetup 里“先后顺序”贴图的写法一致
        const float BurnFrom = -.16f, BurnTo = 1.02f;
        const float Tail = 1.7f;                         // 纸烧光以后火星和灰还飘多久

        static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
        static readonly int BurnId = Shader.PropertyToID("_Burn");

        [SerializeField] MeshRenderer paper;
        [SerializeField] MeshRenderer edge;
        [SerializeField] Material paperBurnMaterial;
        [SerializeField] ParticleSystem flames;
        [SerializeField] ParticleSystem sparks;
        [SerializeField] ParticleSystem ash;
        [SerializeField] Light glow;
        [SerializeField] float length = .19f;
        [SerializeField] float glowPeak = .4f;

        MaterialPropertyBlock block;
        float seconds = DefaultBurnSeconds;
        float age = -1f;
        bool burnedRaised;

        /// <summary>正在烧（包括纸烧光以后火星还没散的那一小段）。</summary>
        public bool IsBurning => age >= 0f;

        /// <summary>纸烧光的那一刻触发一次。</summary>
        public event Action Burned;

        static OfudaSeal prefabCache;

        static OfudaSeal Prefab()
        {
            if (prefabCache == null) prefabCache = Resources.Load<OfudaSeal>(ResourcePath);
            return prefabCache;
        }

        /// <summary>贴到容器上。index：0 = 第一张，1 = 第二张。预制体没生成时返回 null。</summary>
        public static OfudaSeal Stick(ContainerVisual container, int index)
        {
            if (container == null || Prefab() == null) return null;
            ContainerPose(container, index, out var parent, out var pos, out var rot);
            var seal = Instantiate(Prefab(), parent);
            seal.Place(parent, pos, rot);
            return seal;
        }

        /// <summary>挂到 parent 下的本地位置上，并抵消 parent 的缩放（符纸一直是真实大小）。</summary>
        public void Place(Transform parent, Vector3 localPosition, Quaternion localRotation)
        {
            transform.SetParent(parent, false);
            transform.SetLocalPositionAndRotation(localPosition, localRotation);
            KeepRealSize();
        }

        /// <summary>
        /// 贴到任意东西上。position = 纸背面的中心（世界坐标），outward = 离开贴着的面的方向，up = 符纸的上方（大致就行）。
        /// </summary>
        public static OfudaSeal Stick(Transform parent, Vector3 position, Vector3 outward, Vector3 up)
        {
            if (Prefab() == null) return null;
            if (outward.sqrMagnitude < 1e-8f) outward = Vector3.forward;
            if (Vector3.Cross(outward, up).sqrMagnitude < 1e-6f) up = Mathf.Abs(outward.y) < .9f ? Vector3.up : Vector3.forward;
            var seal = Instantiate(Prefab(), position, Quaternion.LookRotation(outward, up), parent);
            seal.KeepRealSize();
            return seal;
        }

        void KeepRealSize()
        {
            var p = transform.parent;
            if (p == null) return;
            var s = p.lossyScale;
            transform.localScale = new Vector3(Inv(s.x), Inv(s.y), Inv(s.z));
        }

        static float Inv(float v) => Mathf.Abs(v) > 1e-5f ? 1f / v : 1f;

        /// <summary>
        /// 符纸在容器上贴在哪：parent = 容器的 Visual，pos / rot 是它的本地坐标（容器本身的真实尺寸）。
        /// 按容器的种类贴在开口的缝上（盖子和箱身之间、两扇门之间、最上面两个抽屉之间），避开锁具；
        /// 认不出种类时贴在正面中间。
        /// </summary>
        public static void ContainerPose(ContainerVisual container, int index, out Transform parent, out Vector3 pos, out Quaternion rot)
        {
            parent = container.transform;
            bool second = index > 0;
            float side = second ? 1f : -1f;
            float roll = second ? 5f : -4f;
            var col = parent.Find("Collision")?.GetComponent<BoxCollider>();
            Vector3 size = col != null ? col.size : new Vector3(1f, 1f, .6f);
            float w = size.x, h = size.y, front = size.z / 2f;
            const float gap = .0015f;                    // 纸背面离贴着的面
            float tilt = 0f;

            if (parent.Find("Lid_Pivot") != null)
            {
                // 掀盖的箱子：竖着压在盖子和箱身的缝上，上端贴着盖沿，下端贴着箱身（盖沿比箱身凸出 1 cm）
                const float lidOut = .0105f, below = .155f;
                tilt = Mathf.Atan2(lidOut, below) * Mathf.Rad2Deg;
                var up = Quaternion.Euler(tilt, 0f, 0f) * Vector3.up;
                var top = new Vector3(side * Mathf.Min(.22f, w * .19f), h + .03f, front + lidOut + gap);
                pos = top - up * (.19f / 2f);
            }
            else if (parent.Find("Drawer_0") != null)
            {
                // 箪笥：压在最上面两个抽屉之间的缝上，离中间的拉手和铁闩远一点
                float dh = (h - .06f) / 3f;
                pos = new Vector3(side * w * .27f, h - .03f - dh, front + .025f + gap);
            }
            else if (parent.Find("Fusuma_R") != null)
            {
                // 押入れ：贴在能推开的右扇上，靠近两扇交接的地方，在锁的上面
                pos = new Vector3(second ? .075f : .06f, second ? 1.44f : 1.19f, front + .049f + gap);
            }
            else if (parent.Find("Door_L_Pivot") != null && parent.Find("Door_R_Pivot") != null)
            {
                // 两扇门的柜子：压在两扇门中间的缝上；第一张在锁的上面，第二张高的柜子再往上、矮的柜子在拉手下面
                bool tall = h > 1.5f;
                float lockY = (tall ? h * .5f : h * .55f) + .15f;
                float y = !second ? lockY + .16f : tall ? lockY + .42f : h * .55f - .2f;
                pos = new Vector3(second ? .004f : -.003f, y, front + .025f + gap);
            }
            else if (parent.Find("Door_Pivot") != null)
            {
                // 下駄箱：单扇门，贴在门上半的百叶上、靠开口那一侧，锁的上面（百叶和门板比门面凸出 2–4 mm）
                pos = new Vector3(w / 2f - (second ? .27f : .16f), h * .55f + .33f, front + .029f + gap);
            }
            else
            {
                pos = new Vector3(side * .06f, h * .6f, front + gap);
            }

            rot = Quaternion.Euler(tilt, 0f, 0f) * Quaternion.Euler(0f, 0f, roll);
        }

        /// <summary>烧掉。seconds = 纸烧光要多久；烧光后火星再飘一会儿，然后整个物体自己销毁。重复调没有反应。</summary>
        public void Burn(float seconds = DefaultBurnSeconds)
        {
            if (IsBurning) return;
            this.seconds = Mathf.Max(.2f, seconds);
            age = 0f;
            if (paper != null && paperBurnMaterial != null) paper.sharedMaterial = paperBurnMaterial;
            if (edge != null) edge.enabled = true;
            if (flames != null) flames.Play(true);
            if (sparks != null) sparks.Play(true);
            if (ash != null) ash.Play(true);
            if (glow != null) glow.enabled = true;
            Apply(0f, 0f);
        }

        /// <summary>
        /// 编辑器里看效果用：直接摆到烧了 t（0–1）的样子，不播粒子。t &lt; 0 回到没烧的样子（材质不换回去，只用于截图）。
        /// </summary>
        public void PreviewBurn(float t)
        {
            if (paper != null && paperBurnMaterial != null) paper.sharedMaterial = paperBurnMaterial;
            if (edge != null) edge.enabled = t >= 0f;
            if (glow != null) glow.enabled = t >= 0f;
            Apply(Mathf.Clamp01(t), 0f);
        }

        void Update()
        {
            if (age < 0f) return;
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / seconds);
            Apply(t, age);
            if (t >= 1f && !burnedRaised)
            {
                burnedRaised = true;
                StopEmitting(flames);
                StopEmitting(sparks);
                StopEmitting(ash);
                if (paper != null) paper.enabled = false;
                if (edge != null) edge.enabled = false;
                Burned?.Invoke();
            }
            if (age >= seconds + Tail) Destroy(gameObject);
        }

        static void StopEmitting(ParticleSystem ps)
        {
            if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void Apply(float t, float time)
        {
            // 开头慢一点（刚点着），中间快，最后一小截慢下来
            float eased = t * t * (3f - 2f * t) * .6f + t * .4f;
            float burn = Mathf.Lerp(BurnFrom, BurnTo, eased);
            block ??= new MaterialPropertyBlock();
            if (paper != null)
            {
                paper.GetPropertyBlock(block);
                block.SetFloat(CutoffId, Mathf.Clamp01(burn));
                paper.SetPropertyBlock(block);
            }
            if (edge != null)
            {
                edge.GetPropertyBlock(block);
                block.SetFloat(BurnId, burn);
                edge.SetPropertyBlock(block);
            }

            // 火线从纸的下端往上走
            float frontY = (Mathf.Clamp01((burn - OrderMin - .07f) / OrderSpan) - .5f) * length;
            var at = new Vector3(0f, frontY, .01f);
            // 火苗离面 3 cm：贴着面的话，朝着镜头的火苗片会被面切出一条直边
            if (flames != null) flames.transform.localPosition = new Vector3(0f, frontY, .03f);
            if (sparks != null) sparks.transform.localPosition = at;
            if (ash != null) ash.transform.localPosition = at;
            if (glow != null)
            {
                glow.transform.localPosition = new Vector3(0f, frontY, .3f);   // 离面远一点，不然贴着的那块面会过曝
                float rise = Mathf.Clamp01(t / .12f);
                float fall = 1f - Mathf.Clamp01((t - .8f) / .2f);
                float flicker = .82f + .18f * Mathf.PerlinNoise(time * 17f, GetInstanceID() * .37f)
                                + .08f * Mathf.Sin(time * 61f);
                glow.intensity = glowPeak * rise * fall * flicker;
                if (t >= 1f) glow.enabled = false;
            }
        }
    }
}
