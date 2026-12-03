using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace HakoOnna.Art
{
    /// <summary>猎杀时她怎么走：每次猎杀随机一种（2026-12-02，用户）。</summary>
    public enum HuntGait { Upright, AllFours }

    /// <summary>猎杀形态的动作，顺序和预制体里的片段一致（Models/Characters/HakoOnna/HakoOnna_Hunt.fbx 的 Hunt_&lt;名字&gt;）。</summary>
    public enum HuntClip { Stand, Run, Crouch, Crawl, Grab, Hold, Execute, Knockback, Death }

    /// <summary>
    /// 郁子的猎杀形态（出了容器、在屋里追人的她）的表现层（美术负责），在预制体 Resources/HakoOnna_Hunter 的根节点上。
    /// 根节点 = 她两脚中间的地面，+Z 是她面朝的方向。模型本身身高 1.2 m，Spawn() 整个放大 Stature 倍
    /// （2026-12-02 用户：“太小太小了 一点都不吓人”），现在站直约 1.68 m，和探索者差不多高。
    ///
    /// 程序这样用（接入步骤见 Assets/_Art/README_美术接入说明.md 的“猎杀形态”）：
    ///   var her = HakoOnnaHunter.Spawn();            // 每个客户端各生成一个，位置和朝向自己摆
    ///   her.Gait = HuntGait.AllFours;                // 这次猎杀的走法
    ///   her.Speed = 米每秒;                           // 每帧给：0 = 原地（站着 / 趴着），越快越接近跑 / 爬
    ///   her.Grab();                                  // 扑空（抓到人直接 Hold）
    ///   her.Hold(k);                                 // 抓着人：k 0..1 = 她的嘴压到被抓的人脸上的进度（6 秒里的前 5.6 秒）
    ///   her.Execute();                               // 处决：0.4 秒拧断脖子，松手，站回去（1.25 秒）
    ///   her.Knockback();                             // 被护身符弹开（1.5 秒）
    ///   her.Die();                                   // 被打倒：布娃娃，从当时的姿势按物理瘫下去（不播 Hunt_Death），程序再把 Alpha 降到 0
    ///   her.Alpha = 0..1;                            // 整个人淡出
    /// 被抓的人放哪：VictimEyes / VictimHead（她的本地坐标），被抓的人面朝她；怎么摆见 ExplorerExecution。
    /// Face：两眼中间，+Z 从脸朝外；Mouth：上嘴唇（被抓的人的镜头看着它）。
    ///
    /// 头发、袖子、下摆的甩动和活体细节（下巴发颤、喘气、手指收紧）和 HakoOnnaGhost 一样，只在运行时、各客户端自己算。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class HakoOnnaHunter : MonoBehaviour
    {
        public const string ResourcePath = "HakoOnna_Hunter";
        public const int ClipCount = 9;
        /// <summary>
        /// 【占位】整个人放大多少倍（模型 1.2 m）。步子、脚步声、抓人的距离跟着它走；抓人和处决两个动作是按这个倍数
        /// 做的（被抓的人不放大），改了要把 Tools~/ghost_hunt.py 的 SCALE 改成同一个数重新生成动作。
        /// 她的镜头高度和碰撞体高度在 GameConfig（huntEyeHeight / huntHeight）。
        /// </summary>
        public const float Stature = 1.4f;
        /// <summary>被抓的人跪着时两眼离地多高（米，游戏里的实际高度；ghost_hunt.py 的 EYES）：五个人都跪得到。</summary>
        public const float VictimEyeHeight = 1.06f;
        /// <summary>动作是按这个速度做的（米每秒，没放大时）：Speed 等于它乘上放大倍数时脚不打滑。</summary>
        public const float RunSpeed = 5.5f;
        /// <summary>被抓的人跪着时两眼和头的中心在她本地坐标里的位置（没放大时；Tools~/ghost_hunt.py 的 THEIR_FACE / HEAD）。</summary>
        public static readonly Vector3 VictimEyes = new Vector3(0f, VictimEyeHeight / Stature, .315f),
            VictimHead = VictimEyes + new Vector3(0f, -.025f, .065f) / Stature;
        /// <summary>处决动作里脖子开始拧、拧断、松手的时刻（秒；ghost_hunt.py 的 wring：第 4、9、16 帧）。</summary>
        public const float WringStart = 4f / 24f, WringEnd = 9f / 24f, LetGo = 16f / 24f;

        [Tooltip("Hunt_Stand, Run, Crouch, Crawl, Grab, Hold, Execute, Knockback, Death（顺序同 HuntClip）")]
        [SerializeField] AnimationClip[] clips = new AnimationClip[ClipCount];
        [Tooltip("两眼中间，跟着头动，+Z 从脸朝外")] [SerializeField] Transform face;
        [Tooltip("上嘴唇")] [SerializeField] Transform mouth;
        [Header("头发、袖子、下摆的甩动（只在运行时）")]
        [SerializeField] bool sway = true;
        [Range(.01f, 1f)] [SerializeField] float hairPull = .10f;
        [Range(0f, 1f)] [SerializeField] float hairDrag = .12f;
        [Range(.01f, 1f)] [SerializeField] float clothPull = .16f;
        [Range(0f, 1f)] [SerializeField] float clothDrag = .20f;
        [Range(0f, 90f)] [SerializeField] float swayLimit = 55f;
        [Header("活体细节（只在运行时）")]
        [SerializeField] bool alive = true;
        [Range(0f, 2f)] [SerializeField] float aliveAmount = 1f;

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable[] players = new AnimationClipPlayable[ClipCount];
        readonly float[] weights = new float[ClipCount], times = new float[ClipCount];
        HuntClip action = HuntClip.Stand;   // Stand = 没有在做一次性的动作，按 Speed 走
        float actionTime, alpha = 1f;
        RendererFade fade;
        Renderer[] renderers;

        public Transform Face => face;
        public Transform Mouth => mouth;
        public HuntGait Gait { get; set; }
        public float Speed { get; set; }
        /// <summary>正在做的一次性动作；HuntClip.Stand = 没有（在走 / 站着）。</summary>
        public HuntClip Action => action;
        public float ActionTime => actionTime;
        public float Length(HuntClip clip) => clips[(int)clip] != null ? clips[(int)clip].length : 0f;

        public static HakoOnnaHunter Spawn()
        {
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null) throw new InvalidOperationException("找不到 Resources/" + ResourcePath);
            var her = Instantiate(prefab).GetComponent<HakoOnnaHunter>();
            her.name = prefab.name;
            her.transform.localScale = Vector3.one * Stature;
            return her;
        }

        public void Grab() => Begin(HuntClip.Grab);
        public void Execute() => Begin(HuntClip.Execute);
        public void Knockback() => Begin(HuntClip.Knockback);
        /// <summary>
        /// 被打倒：布娃娃（2026-12-02 用户：“也换成布娃娃”）。从当时的姿势开始按物理瘫下去，动作不再驱动骨头；
        /// 头发、袖子、下摆照常跟着甩。push：开始时的速度（米每秒），不给就朝她面对的方向轻轻带一下。
        /// Hunt_Death 这个片段留在文件里，不再播。
        /// </summary>
        public void Die(Vector3? push = null)
        {
            if (action == HuntClip.Death) return;
            if (!graph.IsValid()) Build();
            Evaluate();
            action = HuntClip.Death;
            actionTime = 0f;
            Transform Bone(string name)
            {
                foreach (var t in GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
                return null;
            }
            Transform[] Chain(string side) => new[] { Bone(side + "_UpperArm"), Bone(side + "_LowerArm"), Bone(side + "_Hand") };
            Transform[] Leg(string side) => new[] { Bone(side + "_UpperLeg"), Bone(side + "_LowerLeg"), Bone(side + "_Foot") };
            var arms = new List<Transform>(Chain("Left"));
            arms.AddRange(Chain("Right"));
            var legs = new List<Transform>(Leg("Left"));
            legs.AddRange(Leg("Right"));
            ragdoll = RagdollRig.Build(transform, Bone("Hips"), Bone("Spine"), Bone("UpperChest") ?? Bone("Chest"), Bone("Head"),
                arms.ToArray(), legs.ToArray(), transform.lossyScale.x * (1.2f / 1.7f), push ?? transform.forward * .4f);
            aliveBones = new AliveBone[0];
            deadFor = 0f;
        }

        /// <summary>编辑器里出检查图用：布娃娃往前算这么多秒。</summary>
        public void AdvanceRagdoll(float seconds)
        {
            ragdoll?.SimulateInEditor(seconds);
            if (Application.isPlaying || !sway) return;
            // 编辑器里 LateUpdate 不跑：头发、袖子、下摆在这里垂好
            if (swayBones == null) BuildSway();
            float scale = transform.lossyScale.x;
            for (int i = 0; i < swayBones.Length; i++)
            {
                ref var b = ref swayBones[i];
                b.t.localRotation = b.animLocal;
                b.tail = b.prev = b.t.position + b.t.rotation * b.axis * (b.length * scale);
            }
            for (int step = 0; step < 90; step++) SwayPass(scale, true);
            SwayPass(scale, false);
        }

        RagdollRig ragdoll;
        float deadFor;
        const float RagdollFreeze = 3.5f;

        /// <summary>抓着人；k 0..1 是嘴压下去的进度。</summary>
        public void Hold(float k)
        {
            action = HuntClip.Hold;
            actionTime = times[(int)HuntClip.Hold] = Mathf.Clamp01(k) * Length(HuntClip.Hold);
        }

        /// <summary>放开（没处决成）：回到走 / 站。</summary>
        public void Release()
        {
            if (action != HuntClip.Death) action = HuntClip.Stand;
        }

        void Begin(HuntClip clip)
        {
            if (action == HuntClip.Death) return;
            action = clip;
            actionTime = times[(int)clip] = 0f;
        }

        /// <summary>直接摆成某个动作的某一刻（检查图、结局演出的第一帧用），不经过过渡。</summary>
        public void Pose(HuntClip clip, float time)
        {
            if (!graph.IsValid()) Build();
            for (int i = 0; i < ClipCount; i++) weights[i] = i == (int)clip ? 1f : 0f;
            times[(int)clip] = time;
            if (clip >= HuntClip.Grab)
            {
                action = clip;
                actionTime = time;
            }
            else
            {
                action = HuntClip.Stand;
                Gait = clip == HuntClip.Crouch || clip == HuntClip.Crawl ? HuntGait.AllFours : HuntGait.Upright;
                Speed = clip == HuntClip.Run || clip == HuntClip.Crawl ? RunSpeed : 0f;
            }
            Evaluate();
            swayReset = true;
        }

        /// <summary>1 = 实的，0 = 看不见。小于 1 时换成透明材质（写深度，免得看见和服里层）。</summary>
        public float Alpha
        {
            get => alpha;
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Approximately(value, alpha)) return;
                alpha = value;
                fade ??= new RendererFade(Renderers());
                fade.Alpha = value;
            }
        }

        /// <summary>她自己的客户端：只留影子（镜头在她头的位置）。</summary>
        public void SetShadowOnly(bool on)
        {
            foreach (var r in Renderers()) r.shadowCastingMode = on ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }

        Renderer[] Renderers() => renderers ??= GetComponentsInChildren<Renderer>(true);

        void Update()
        {
            float dt = Time.deltaTime;
            if (action == HuntClip.Death)
            {
                // 布娃娃：骨头归物理管；躺稳以后不再算
                actionTime += dt;
                deadFor += dt;
                if (ragdoll != null && deadFor >= RagdollFreeze)
                {
                    ragdoll.Freeze();
                    ragdoll = null;
                }
                return;
            }
            if (!graph.IsValid()) Build();
            bool crawl = Gait == HuntGait.AllFours;
            int idle = (int)(crawl ? HuntClip.Crouch : HuntClip.Stand), go = (int)(crawl ? HuntClip.Crawl : HuntClip.Run);
            float moving = Mathf.Clamp01(Speed / (RunSpeed * .6f));
            Advance(idle, dt, true);
            // 人放大了步子也大：同样的速度腿迈得慢一些
            Advance(go, dt * Mathf.Clamp(Speed / (RunSpeed * Mathf.Max(.01f, transform.lossyScale.x)), .35f, 1.4f), true);

            if (action != HuntClip.Stand && action != HuntClip.Hold)
            {
                actionTime += dt;
                float length = Length(action);
                if (actionTime >= length && action != HuntClip.Death) action = HuntClip.Stand;
                else times[(int)action] = Mathf.Min(actionTime, length);
            }

            float blend = action == HuntClip.Stand ? .18f : action == HuntClip.Hold ? .22f : .08f;
            float sum = 0f;
            for (int i = 0; i < ClipCount; i++)
            {
                float target = action != HuntClip.Stand ? (i == (int)action ? 1f : 0f) : i == idle ? 1f - moving : i == go ? moving : 0f;
                weights[i] = Mathf.MoveTowards(weights[i], target, dt / blend);
                sum += weights[i];
            }
            if (sum < 1e-4f) weights[idle] = sum = 1f;
            for (int i = 0; i < ClipCount; i++) weights[i] /= sum;
            Evaluate();
        }

        void Advance(int i, float dt, bool loop)
        {
            float length = clips[i] != null ? clips[i].length : 0f;
            if (length <= 0f) return;
            times[i] += dt;
            if (loop) times[i] = Mathf.Repeat(times[i], length);
        }

        void Evaluate()
        {
            for (int i = 0; i < ClipCount; i++)
            {
                if (!players[i].IsValid()) continue;
                mixer.SetInputWeight(i, weights[i]);
                players[i].SetTime(times[i]);
            }
            graph.Evaluate(0f);
            if (swayBones != null)
                for (int i = 0; i < swayBones.Length; i++) swayBones[i].animLocal = swayBones[i].t.localRotation;
            if (aliveBones != null)
                for (int i = 0; i < aliveBones.Length; i++) aliveBones[i].animLocal = aliveBones[i].t.localRotation;
        }

        void Build()
        {
            if (graph.IsValid()) graph.Destroy();
            graph = PlayableGraph.Create(name + ".Hunt");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Hunt", GetComponent<Animator>());
            mixer = AnimationMixerPlayable.Create(graph, ClipCount);
            for (int i = 0; i < ClipCount; i++)
            {
                if (clips[i] == null) continue;
                players[i] = AnimationClipPlayable.Create(graph, clips[i]);
                players[i].SetApplyFootIK(false);
                graph.Connect(players[i], 0, mixer, i);
            }
            output.SetSourcePlayable(mixer);
            if (weights[0] + weights[1] + weights[2] + weights[3] + weights[4] + weights[5] + weights[6] + weights[7] + weights[8] < 1e-4f)
                weights[(int)(Gait == HuntGait.AllFours ? HuntClip.Crouch : HuntClip.Stand)] = 1f;
        }

        void OnEnable() => swayReset = true;

        void OnDisable()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        void OnDestroy() => fade?.Dispose();

        // ------------------------------------------------------------------ 甩动和活体细节（同 HakoOnnaGhost）

        struct SwayBone
        {
            public Transform t;
            public bool hair;
            public Vector3 axis;
            public float length;
            public Quaternion animLocal;
            public Vector3 tail, prev;
        }

        struct AliveBone
        {
            public Transform t;
            public Quaternion animLocal;
            public Vector3 amp;
            public float freq, seed, atRest;
            public bool jaw;
            public Vector3 axis;
        }

        const float SwayStep = 1f / 60f;
        AliveBone[] aliveBones;
        SwayBone[] swayBones;
        float swayClock;
        bool swayReset = true;

        void LateUpdate()
        {
            if (!graph.IsValid()) return;
            if (swayBones == null) BuildSway();
            if (aliveBones == null) BuildAlive();
            if (alive) AlivePass();
            if (!sway || swayBones.Length == 0) return;
            float scale = transform.lossyScale.x;
            if (swayReset)
            {
                swayReset = false;
                swayClock = 0f;
                for (int i = 0; i < swayBones.Length; i++)
                {
                    ref var b = ref swayBones[i];
                    b.t.localRotation = b.animLocal;
                    b.tail = b.prev = b.t.position + b.t.rotation * b.axis * (b.length * scale);
                }
                return;
            }
            swayClock += Mathf.Min(Time.deltaTime, .1f);
            for (int step = 0; step < 4 && swayClock >= SwayStep; step++)
            {
                swayClock -= SwayStep;
                SwayPass(scale, true);
            }
            SwayPass(scale, false);
        }

        void AlivePass()
        {
            // 抓着人、处决时最凶；走动时只剩一点；倒下后不动
            float fierce = weights[(int)HuntClip.Hold] + weights[(int)HuntClip.Execute] + weights[(int)HuntClip.Grab];
            float amount = aliveAmount * (1f - weights[(int)HuntClip.Death]);
            float time = Time.time;
            for (int i = 0; i < aliveBones.Length; i++)
            {
                ref var b = ref aliveBones[i];
                float k = amount * Mathf.Lerp(b.atRest, 1f, fierce);
                float x = Mathf.PerlinNoise(time * b.freq, b.seed) * 2f - 1f;
                if (b.jaw)
                {
                    b.t.localRotation = b.animLocal * Quaternion.AngleAxis(b.amp.x * x * k, b.axis);
                    continue;
                }
                float y = Mathf.PerlinNoise(time * b.freq, b.seed + 31.7f) * 2f - 1f;
                float z = Mathf.PerlinNoise(time * b.freq, b.seed + 67.3f) * 2f - 1f;
                b.t.localRotation = b.animLocal * Quaternion.Euler(b.amp.x * x * k, b.amp.y * y * k, b.amp.z * z * k);
            }
        }

        void BuildAlive()
        {
            var list = new List<AliveBone>();
            float seed = 0f;
            void Add(Transform t, Vector3 amp, float freq, float atRest, bool jaw = false)
            {
                seed += 13.37f;
                var b = new AliveBone { t = t, animLocal = t.localRotation, amp = amp, freq = freq, seed = seed, atRest = atRest, jaw = jaw };
                if (jaw) b.axis = face != null ? t.InverseTransformDirection(face.right) : Vector3.right;
                list.Add(b);
            }
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n == "Jaw") Add(t, new Vector3(3.5f, 0f, 0f), 12f, 0f, true);
                else if (n == "Head") Add(t, new Vector3(1.2f, 1.2f, 1.6f), 7f, .3f);
                else if (n == "Neck") Add(t, new Vector3(.8f, .8f, 1f), 5f, .3f);
                else if (n == "UpperChest") Add(t, new Vector3(1.6f, .3f, .3f), 2.2f, .35f);
                else if (n.EndsWith("Proximal", StringComparison.Ordinal) || n.EndsWith("Intermediate", StringComparison.Ordinal))
                    Add(t, new Vector3(2.2f, 2.2f, 2.2f), 6f, .2f);
            }
            aliveBones = list.ToArray();
        }

        void SwayPass(float scale, bool integrate)
        {
            for (int i = 0; i < swayBones.Length; i++)
            {
                ref var b = ref swayBones[i];
                var rest = b.t.parent.rotation * b.animLocal;
                Vector3 pos = b.t.position, restDir = rest * b.axis;
                float len = b.length * scale;
                var tail = b.tail;
                // 倒下以后（布娃娃）：不再往做好的方向撑着，朝下垂，落在地上
                bool dead = action == HuntClip.Death;
                var want = dead ? Vector3.Slerp(restDir, Vector3.down, .9f) : restDir;
                if (integrate)
                {
                    float pull = b.hair ? hairPull : clothPull, drag = b.hair ? hairDrag : clothDrag;
                    var next = tail + (tail - b.prev) * (1f - drag) + (pos + want * len - tail) * pull;
                    b.prev = tail;
                    tail = next;
                }
                if (dead) tail.y = Mathf.Max(tail.y, transform.position.y + .02f * scale);
                var dir = tail - pos;
                dir = dir.sqrMagnitude < 1e-10f ? restDir : dir.normalized;
                float angle = Vector3.Angle(restDir, dir), limit = dead ? 175f : swayLimit;
                if (angle > limit) dir = Vector3.Slerp(restDir, dir, limit / angle);
                b.tail = pos + dir * len;
                b.t.rotation = Quaternion.FromToRotation(restDir, dir) * rest;
            }
        }

        void BuildSway()
        {
            var list = new List<SwayBone>();
            var all = GetComponentsInChildren<Transform>(true);
            var axis = Vector3.up;
            foreach (var t in all)
                if (IsSwayBone(t, out _) && t.childCount > 0 && t.GetChild(0).localPosition.sqrMagnitude > 1e-8f)
                {
                    axis = t.GetChild(0).localPosition.normalized;
                    break;
                }
            foreach (var t in all)
            {
                if (!IsSwayBone(t, out bool hair)) continue;
                float length = t.childCount > 0 ? t.GetChild(0).localPosition.magnitude
                    : IsSwayBone(t.parent, out _) ? t.localPosition.magnitude : .06f;
                var a = t.childCount > 0 && length > 1e-4f ? t.GetChild(0).localPosition / length : axis;
                list.Add(new SwayBone { t = t, hair = hair, axis = a, length = Mathf.Max(length, .01f), animLocal = t.localRotation });
            }
            swayBones = list.ToArray();
            swayReset = true;
        }

        static bool IsSwayBone(Transform t, out bool hair)
        {
            hair = t != null && t.name.StartsWith("Hair_", StringComparison.Ordinal);
            return hair || (t != null && (t.name.StartsWith("SleeveBag_", StringComparison.Ordinal)
                                          || t.name.StartsWith("Hem_", StringComparison.Ordinal)));
        }
    }
}
