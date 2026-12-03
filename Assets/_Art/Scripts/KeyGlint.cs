using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Art
{
    /// <summary>
    /// 钥匙的闪光（V1.4 §3.2）：钥匙铁的部分上方闪一个四角星，钥匙本身不亮。扮演郁子的玩家看不到。
    /// 2026-12-01 用户先选了“金属高光一闪”，看过预览以后改成“能不能不钥匙全闪 闪一个 四角星就好了”。
    /// 纯表现、不同步，每个客户端自己算。挂在钥匙的地面模型的根上（Resources/Items/Item_*Key.prefab），GroundItem 生成模型时就带着。
    /// <list type="bullet">
    /// <item>手电照到（12 m 以内、在光锥中间那一圈、中间没东西挡着）：星星闪一下（约 0.45 秒，长出来、转一点、缩回去）。
    /// 一直照着不常亮，每 2.8 秒左右再轻闪一下；光移开再照回来，重新闪。</item>
    /// <item>不用手电：看的人在 4 m 以内、中间没东西挡着时，每 3–5 秒微闪一下（小一点、三成亮）。</item>
    /// <item>别的时候一点都不亮（夜里不常亮）。</item>
    /// </list>
    /// 手电不用登记：场景里开着的聚光灯都算（游戏里的手电、开场的手电和车灯）。
    /// 星星的位置 <see cref="Anchor"/>（本地坐标）由编辑器按模型的金属遮罩算好（KeyGlintSetup），没算过就放在模型正上方。
    /// 星星是一个子物体 “Glint”：朝着镜头的方片、HakoOnna/KeyGlint 材质，平时 Renderer 关着，只在闪的时候打开。
    /// 游戏要接的只有：本机玩家是郁子时 <c>KeyGlint.ShownToLocalPlayer = false;</c>（探索者、观战的人是 true）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KeyGlint : MonoBehaviour
    {
        public const string ShaderName = "HakoOnna/KeyGlint";
        public const string StarName = "Glint";

        /// <summary>本机玩家看不看得到钥匙闪光。本机玩家是郁子时游戏设成 false。</summary>
        public static bool ShownToLocalPlayer = true;

        /// <summary>手电照到多远以内会闪（米）。手电本身射程 30 m，取小的。</summary>
        public const float BeamReach = 12f;
        /// <summary>不用手电，看的人多近会偶尔微闪（米）。</summary>
        public const float NearReach = 4f;

        const float Attack = .06f, Decay = .4f, Turn = .35f;
        const float TwinkleMin = 3f, TwinkleMax = 5f;
        /// <summary>微闪有多亮、多大（和手电照到的那一下比）。</summary>
        public const float TwinkleLevel = .3f, TwinkleSize = .7f;
        const float RelitEvery = 2.8f, RelitLevel = .55f;
        const float RearmAfter = .25f;      // 光移开多久以后再照到算“又照到了”
        const float SceneRefresh = .5f;     // 多久重新找一遍聚光灯和看的人

        static readonly int StrengthId = Shader.PropertyToID("_Strength");
        static readonly int ScaleId = Shader.PropertyToID("_Scale");
        static readonly int AngleId = Shader.PropertyToID("_Angle");
        static readonly int ColorId = Shader.PropertyToID("_GlintColor");

        [SerializeField] Material glintMaterial;
        [SerializeField, ColorUsage(false, true)] Color color = new Color(1f, .95f, .85f);
        [Tooltip("最亮的时候多亮（HDR 倍数）")]
        [SerializeField] float peak = 6f;
        [Tooltip("星星在哪（本地坐标）。编辑器按金属遮罩算，没算过就放在模型正上方")]
        [SerializeField] Vector3 anchor;
        [SerializeField] bool hasAnchor;

        Renderer star;
        MaterialPropertyBlock block;
        bool built, shown;
        float age = -1f, level, size = 1f;
        float nextTwinkle, nextRelit;
        bool lit;
        float unlitFor = 99f;

        static readonly List<Light> spots = new List<Light>();
        static readonly RaycastHit[] hits = new RaycastHit[8];
        static Transform viewer;
        static float sceneAt = -99f;
        static int sceneFrame = -1;
        static Material fallback;
        static Mesh quad;

        /// <summary>星星的位置（本地坐标）。</summary>
        public Vector3 Anchor => hasAnchor ? anchor : DefaultAnchor();

        /// <summary>编辑器用：设星星的位置（本地坐标）。</summary>
        public void SetAnchor(Vector3 local)
        {
            anchor = local;
            hasAnchor = true;
            if (star != null) star.transform.localPosition = local;
        }

        /// <summary>闪的亮度曲线（0–1），t = 闪了多久（秒）。</summary>
        public static float Envelope(float t)
        {
            if (t < 0f) return 0f;
            if (t < Attack) return t / Attack;
            float u = (t - Attack) / Decay;
            return u >= 1f ? 0f : (1f - u) * (1f - u);
        }

        /// <summary>星星多大（0–1，乘在最大半径上）：跟着亮度长出来、缩回去，但不缩到没有。</summary>
        public static float ScaleAt(float t) => t < 0f ? 0f : .35f + .65f * Mathf.Sqrt(Envelope(t));

        /// <summary>星星转了多少（弧度）：一次闪从 -Turn/2 转到 +Turn/2。</summary>
        public static float AngleAt(float t) => Mathf.Lerp(-Turn * .5f, Turn * .5f, Mathf.Clamp01(t / FlashSeconds));

        /// <summary>一次闪完要多久（秒）。</summary>
        public static float FlashSeconds => Attack + Decay;

        void OnEnable()
        {
            nextTwinkle = Time.time + Random.Range(TwinkleMin, TwinkleMax);
            nextRelit = Time.time + RelitEvery;
        }

        void OnDisable()
        {
            age = -1f;
            Apply(0f, 0f, 0f);
        }

        void OnDestroy()
        {
            if (star == null) return;
            if (Application.isPlaying) Destroy(star.gameObject);
            else DestroyImmediate(star.gameObject);
        }

        void LateUpdate()
        {
            if (!ShownToLocalPlayer)
            {
                age = -1f;
                lit = false;
                Apply(0f, 0f, 0f);
                return;
            }
            Build();
            if (star == null) return;
            RefreshScene();
            var at = star.transform.position;
            bool nowLit = LitByBeam(at);
            if (nowLit)
            {
                if (!lit && unlitFor >= RearmAfter) Flash(1f, 1f);
                else if (Time.time >= nextRelit) Flash(RelitLevel, 1f);
                unlitFor = 0f;
            }
            else
            {
                unlitFor += Time.deltaTime;
                if (Time.time >= nextTwinkle && viewer != null && (viewer.position - at).sqrMagnitude <= NearReach * NearReach)
                {
                    // 隔着墙、拉门不微闪（星星往镜头方向提过，深度测试挡不住隔壁房间的）
                    if (Clear(viewer.position, at, 0f)) Flash(TwinkleLevel, TwinkleSize);
                    else nextTwinkle = Time.time + Random.Range(TwinkleMin, TwinkleMax);
                }
            }
            lit = nowLit;

            if (age < 0f) { Apply(0f, 0f, 0f); return; }
            age += Time.deltaTime;
            if (age >= FlashSeconds) { age = -1f; Apply(0f, 0f, 0f); return; }
            Apply(Envelope(age) * level, ScaleAt(age) * size, AngleAt(age));
        }

        void Flash(float strength, float scale)
        {
            nextTwinkle = Time.time + Random.Range(TwinkleMin, TwinkleMax);
            nextRelit = Time.time + RelitEvery * Random.Range(.85f, 1.15f);
            // 正在闪、而且比这次亮：不打断
            if (age >= 0f && Envelope(age) * level >= strength) return;
            age = 0f;
            level = strength;
            size = scale;
        }

        /// <summary>编辑器拍预览用：直接摆到某一帧（strength 0–1，scale 见 <see cref="ScaleAt"/>，angle 弧度）。</summary>
        public void ShowFrame(float strength, float scale, float angle)
        {
            Build();
            Apply(strength, scale, angle);
        }

        void Apply(float strength, float scale, float angle)
        {
            bool on = strength > .002f && scale > .001f;
            if (!on && !shown) return;
            shown = on;
            if (star == null) return;
            star.enabled = on;
            if (!on) return;
            if (block == null) block = new MaterialPropertyBlock();
            block.Clear();
            block.SetColor(ColorId, color);
            block.SetFloat(StrengthId, strength * peak);
            block.SetFloat(ScaleId, scale);
            block.SetFloat(AngleId, angle);
            star.SetPropertyBlock(block);
        }

        void Build()
        {
            if (built) return;
            built = true;
            var mat = glintMaterial != null ? glintMaterial : Fallback();
            if (mat == null)
            {
                Debug.LogWarning($"[Hako Art] {name}：找不到 {ShaderName}，钥匙不会闪");
                return;
            }
            var go = new GameObject(StarName);
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Anchor;
            go.AddComponent<MeshFilter>().sharedMesh = Quad();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;
            r.enabled = false;
            star = r;
        }

        /// <summary>没算过位置：放在模型（所有网格合起来）的正上方 1 cm。</summary>
        Vector3 DefaultAnchor()
        {
            bool any = false;
            var b = new Bounds();
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == StarName) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!any) return Vector3.up * .01f;
            return transform.InverseTransformPoint(new Vector3(b.center.x, b.max.y + .01f, b.center.z));
        }

        /// <summary>星星的方片：顶点只用 UV（shader 按原点朝镜头摆），包围盒放大一点，免得被视锥剔掉。</summary>
        static Mesh Quad()
        {
            if (quad != null) return quad;
            quad = new Mesh { name = "KeyGlintQuad", hideFlags = HideFlags.DontSave };
            quad.vertices = new[] { new Vector3(-.1f, -.1f, 0f), new Vector3(.1f, -.1f, 0f), new Vector3(-.1f, .1f, 0f), new Vector3(.1f, .1f, 0f) };
            quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            quad.bounds = new Bounds(Vector3.zero, Vector3.one * .6f);
            return quad;
        }

        /// <summary>from 到星星之间有没有东西挡着（钥匙自己、它所在的地面物品不算）。skip：起点往前跳过多少米（手电前面的手和身体）。</summary>
        bool Clear(Vector3 from, Vector3 at, float skip)
        {
            var self = transform.parent != null ? transform.parent : transform;
            var to = at - from;
            float dist = to.magnitude;
            if (dist < .05f) return true;
            var dir = to / dist;
            float start = Mathf.Min(skip, dist * .5f);
            float span = dist - start - Mathf.Min(.1f, dist * .25f);
            int n = Physics.RaycastNonAlloc(from + dir * start, dir, hits, Mathf.Max(span, 0f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!hits[i].collider.transform.IsChildOf(self)) return false;
            return true;
        }

        bool LitByBeam(Vector3 at)
        {
            foreach (var l in spots)
            {
                if (l == null || !l.isActiveAndEnabled || l.intensity <= 0f) continue;
                var lt = l.transform;
                var to = at - lt.position;
                float dist = to.magnitude, reach = Mathf.Min(l.range, BeamReach);
                if (dist > reach || dist < .05f) continue;
                float cone = Mathf.Lerp(l.innerSpotAngle, l.spotAngle, .5f) * .5f;
                if (Vector3.Angle(lt.forward, to) > cone) continue;
                if (Clear(lt.position, at, .3f)) return true;
            }
            return false;
        }

        /// <summary>每 0.5 秒重新找一遍场景里的聚光灯和看的人（一帧只找一次，所有钥匙共用）。</summary>
        static void RefreshScene()
        {
            if (sceneFrame == Time.frameCount) return;
            sceneFrame = Time.frameCount;
            if (Time.unscaledTime - sceneAt < SceneRefresh && Time.unscaledTime >= sceneAt) return;
            sceneAt = Time.unscaledTime;
            spots.Clear();
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Spot) spots.Add(l);
            var main = Camera.main;
            if (main != null && main.isActiveAndEnabled) { viewer = main.transform; return; }
            viewer = null;
            float best = float.NegativeInfinity;
            foreach (var c in Camera.allCameras)
                if (c.targetTexture == null && c.depth > best) { best = c.depth; viewer = c.transform; }
        }

        static Material Fallback()
        {
            if (fallback != null) return fallback;
            var shader = Shader.Find(ShaderName);
            if (shader == null) return null;
            fallback = new Material(shader) { name = "KeyGlint (runtime)", hideFlags = HideFlags.DontSave };
            return fallback;
        }
    }
}
