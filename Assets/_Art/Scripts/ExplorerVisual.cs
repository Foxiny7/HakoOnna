using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Art
{
    /// <summary>
    /// ExplorerVisual.PlayAction 能播的动作。只留了游戏里用得上的（用户 2026-11-28）；
    /// 动作包里还有别的（倒地、挨打、说话、坐等），要用时在 ExplorerAnimSetup.Takes 和这里各加一项。
    /// </summary>
    public enum ExplorerAction
    {
        /// <summary>伸右手碰一下面前的东西（2.0 s）</summary>
        Interact,
        /// <summary>从桌面高度拿起东西（0.8 s）</summary>
        PickUp,
        /// <summary>单膝跪下摆弄地上的东西，再站起来（5.2 s，三段都在里面）</summary>
        KneelWork,
        /// <summary>弯腰掀开面前的箱盖（1.4 s）</summary>
        ChestOpen,
        /// <summary>一只手举到耳边说话：对讲机（循环，要 StopAction 叫停）</summary>
        Radio,
    }

    /// <summary>
    /// 探索者模型的表现层（美术负责），在预制体 Resources/Explorers/Explorer_&lt;名字&gt; 的根节点上。
    /// 五个人：Daisuke（大輔）、Miho（美穂）、Kenta（健太）、Yuka（由香）、Naoki（直樹），共用一套 Humanoid 骨骼和一个控制器。
    ///
    /// 程序这样用（接入步骤见 Assets/_Art/README_美术接入说明.md 的“探索者模型”）：
    ///   var v = ExplorerVisual.Spawn("Daisuke", playerRoot);   // 脚底在 playerRoot 的原点，脸朝 +Z
    ///   v.SetFirstPerson(true);                                // 本地玩家：只画手臂（和手表 / 发圈），身体只留影子
    ///   （游戏里本地玩家用两份：手臂那份挂在跟着镜头走的节点下，SetFirstPerson(true, false)，眼睛对在镜头上；
    ///    影子那份站在玩家根节点下，SetFirstPerson(true) 再 SetArmsHidden(true)。见 NetworkPlayer.Explorer.cs）
    ///   v.Animate(velocity, crouched, grounded, lookPitch);    // 每帧调（Update 里）：走、跑、蹲、腾空、抬头低头
    ///   v.PlayAction(ExplorerAction.ChestOpen);                // 伸手、拿起、跪下摆弄、掀箱盖、对讲机；v.StopAction() 回到走 / 站
    ///   v.HoldAction(ExplorerAction.KneelWork);                // 一直做下去（队友翻箱子），v.ReleaseAction() 做完、站起来
    ///   v.PlaceHand(left, wrist, rotation, elbowHint);         // 在 LateUpdate 里每帧调：把一只手摆到世界坐标的某个位置
    ///   v.GripHand(left, curl, thumb);                         // PlaceHand 之后每帧调：手指握住手里的东西（手电筒）
    ///   v.Eyes                                                 // 两眼中间，跟着头动，+Z 朝前；站直时男 1.60 m、女 1.55 m
    ///
    /// 模型里的网格：Body（整个人）、Arms（只有上臂到指尖，第一人称用，平时不画）、
    /// Watch / Scrunchie（手腕上的东西，第一人称也画）、Glasses（直樹的眼镜，第一人称不画）。
    /// 动作来自 Quaternius 的 Universal Animation Library（CC0），只有向前的走、跑、蹲走：
    /// 横移时身体转向移动方向、头和上身转回来看前方；后退时倒放向前的动作。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]   // LateUpdate 里先转头，程序的 PlaceHand 在这之后
    public class ExplorerVisual : MonoBehaviour
    {
        /// <summary>预制体名字的后缀，也是模型文件名。顺序和美术设定 6.1 一样。</summary>
        public static readonly string[] Names = { "Daisuke", "Miho", "Kenta", "Yuka", "Naoki" };
        /// <summary>第一人称镜头的高度（米），所有人一样。</summary>
        public const float CameraHeight = 1.58f;

        // 控制器（Assets/_Art/Animations/Explorers/Explorer.controller）里的名字；编辑器脚本 ExplorerAnimSetup 用同一组
        public const string ParamSpeed = "Speed", ParamRate = "Rate", ParamCrouch = "Crouch", ParamGrounded = "Grounded", ParamAirPose = "AirPose", ParamCrouchPose = "CrouchPose";
        public const string StateStand = "Stand";
        /// <summary>腾空姿势里“跳跃”占多少（剩下的是站姿）。</summary>
        public const float AirPose = .35f;
        public static string ActionState(ExplorerAction a) => "Act_" + a;

        static readonly int SpeedId = Animator.StringToHash(ParamSpeed), RateId = Animator.StringToHash(ParamRate),
            CrouchId = Animator.StringToHash(ParamCrouch), GroundedId = Animator.StringToHash(ParamGrounded);
        // 转头、抬头分给 脊柱 / 胸 / 脖子 / 头 的份额：转头加起来是 1（头正好看回前方），抬头只做一部分
        static readonly float[] YawShare = { .20f, .25f, .20f, .35f }, PitchShare = { .08f, .12f, .15f, .30f };
        const float MaxBodyYaw = 70f, YawSpeed = 420f, MaxPitch = 70f, MaxCrouchRate = 1.6f;

        [SerializeField] string explorerName;
        [SerializeField] Animator animator;
        [Tooltip("整个人")] [SerializeField] SkinnedMeshRenderer body;
        [Tooltip("只有手臂：第一人称用")] [SerializeField] SkinnedMeshRenderer arms;
        [Tooltip("手表、发圈：第一人称也画")] [SerializeField] Renderer[] wristItems = Array.Empty<Renderer>();
        [Tooltip("眼镜：第一人称不画")] [SerializeField] Renderer[] headItems = Array.Empty<Renderer>();
        [Tooltip("两眼中间，跟着头动，+Z 朝前")] [SerializeField] Transform eyes;
        [SerializeField] Transform head, leftHand, rightHand;
        [Tooltip("手的朝向（+Z 沿手指、+Y 手背）在 Hand 骨头自己坐标里的旋转")]
        [SerializeField] Quaternion leftGrip = Quaternion.identity, rightGrip = Quaternion.identity;
        [Tooltip("脊柱、胸、脖子、头：转头和抬头用")] [SerializeField] Transform[] lookBones = Array.Empty<Transform>();
        [Tooltip("蹲着走那个动作本来的移动速度（米/秒）")] [SerializeField] float crouchWalkSpeed = .73f;
        [Header("编辑器预览")]
        [SerializeField] bool previewFirstPerson;

        float bodyYaw, speedNow, lookPitch;
        bool backward, animated, inAction;
        // HoldAction
        ExplorerAction held;
        bool holding, releasing, swinging;
        float swingClock;
        const float HurryRate = 5f;   // 放开以后，中间剩下那段按几倍速放过去

        public string ExplorerName => explorerName;
        public Animator Animator => animator;
        public SkinnedMeshRenderer Body => body;
        public SkinnedMeshRenderer Arms => arms;
        public Transform Eyes => eyes;
        public Transform Head => head;
        public Transform LeftHand => leftHand;
        public Transform RightHand => rightHand;
        public bool FirstPerson { get; private set; }
        public static string ResourcePath(string name) => "Explorers/Explorer_" + name;

        /// <summary>生成一个探索者，挂在 parent 下（位置 0、不旋转、缩放 1）。name 是 Names 里的一个。</summary>
        public static ExplorerVisual Spawn(string name, Transform parent)
        {
            var prefab = Resources.Load<GameObject>(ResourcePath(name));
            if (prefab == null) throw new ArgumentException("没有探索者预制体 " + ResourcePath(name), nameof(name));
            var go = Instantiate(prefab, parent, false);
            go.name = prefab.name;
            return go.GetComponent<ExplorerVisual>();
        }

        /// <summary>
        /// 本地玩家自己：on = 只画 Arms 和手腕上的东西，Body 和眼镜不画（keepShadow 时仍然投影子）。
        /// 别人看到的：off（默认）= 画 Body、眼镜和手腕上的东西，不画 Arms。
        /// keepShadow = false：这个模型什么影子都不投（手腕上的东西也不投）。手臂跟着镜头走的第一人称（view model）用，
        /// 影子另外放一个站直的模型来投：SetFirstPerson(true) 再 SetArmsHidden(true)，就只剩身体的影子。
        /// </summary>
        public void SetFirstPerson(bool on, bool keepShadow = true)
        {
            FirstPerson = on;
            foreach (var r in wristItems)
            {
                if (r == null) continue;
                r.enabled = true;
                r.shadowCastingMode = on && !keepShadow ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            var hidden = keepShadow ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            if (body != null)
            {
                body.enabled = !on || keepShadow;
                body.shadowCastingMode = on ? hidden : ShadowCastingMode.On;
            }
            foreach (var r in headItems)
            {
                if (r == null) continue;
                r.enabled = !on || keepShadow;
                r.shadowCastingMode = on ? hidden : ShadowCastingMode.On;
            }
            if (arms != null)
            {
                arms.enabled = on;
                arms.shadowCastingMode = ShadowCastingMode.Off;   // 影子由 Body 投，不重复
            }
        }

        /// <summary>
        /// 第一人称时临时藏起手臂和手腕上的东西（被抓的演出里，免得挡住她的脸）；false 恢复。第三人称时什么都不做。
        /// </summary>
        public void SetArmsHidden(bool hidden)
        {
            if (!FirstPerson) return;
            if (arms != null) arms.enabled = !hidden;
            foreach (var r in wristItems)
                if (r != null) r.enabled = !hidden;
        }

        /// <summary>
        /// 每帧调一次（Update 里，本地玩家和别的玩家都调）：
        /// velocity = 这个人现在的移动速度（世界坐标，米/秒；只看水平部分），crouched = 蹲着，grounded = 脚在地上，
        /// lookPitch = 抬头的角度（度，抬头为正、低头为负）。朝向以父节点的 +Z 为“前”。
        /// </summary>
        public void Animate(Vector3 velocity, bool crouched, bool grounded, float lookPitch) =>
            Animate(velocity, crouched, grounded, lookPitch, Time.deltaTime);

        /// <summary>同上，自己给时间步长（编辑器里出检查图用）。</summary>
        public void Animate(Vector3 velocity, bool crouched, bool grounded, float lookPitch, float deltaTime)
        {
            animated = true;
            this.lookPitch = Mathf.Clamp(lookPitch, -MaxPitch, MaxPitch);
            var up = transform.up;
            var front = transform.parent != null ? transform.parent.forward : Quaternion.AngleAxis(-bodyYaw, up) * transform.forward;
            var flat = Vector3.ProjectOnPlane(velocity, up);
            float speed = flat.magnitude, wantYaw = 0f;
            if (speed > .25f)
            {
                float a = Vector3.SignedAngle(front, flat, up);
                if (Mathf.Abs(a) > (backward ? 80f : 100f)) { backward = true; a -= 180f * Mathf.Sign(a); }
                else backward = false;
                wantYaw = FirstPerson ? 0f : Mathf.Clamp(a, -MaxBodyYaw, MaxBodyYaw);   // 第一人称的手臂要正对前方
            }
            else backward = false;
            bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, wantYaw, YawSpeed * deltaTime);
            transform.localRotation = Quaternion.Euler(0f, bodyYaw, 0f);
            speedNow = Mathf.MoveTowards(speedNow, speed, 12f * deltaTime);
            // 蹲着走的动作本来只有 0.7 m/s：游戏里更快时把动作加速，最多 1.6 倍，再快脚会有一点滑
            float rate = crouched && speedNow > crouchWalkSpeed ? Mathf.Min(speedNow / crouchWalkSpeed, MaxCrouchRate) : 1f;
            if (animator == null || animator.runtimeAnimatorController == null) return;
            animator.SetFloat(SpeedId, speedNow);
            animator.SetFloat(RateId, backward ? -rate : rate);
            animator.SetBool(CrouchId, crouched);
            animator.SetBool(GroundedId, grounded);
        }

        /// <summary>播一个动作（从当前姿势过渡 fade 秒）。一次性的播完自己回到站 / 走；循环的（Radio）要 StopAction。</summary>
        public void PlayAction(ExplorerAction action, float fade = .15f)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            inAction = true;
            holding = false;
            if (fade <= 0f) animator.Play(ActionState(action), 0, 0f);
            else animator.CrossFadeInFixedTime(ActionState(action), fade, 0);
        }

        /// <summary>结束动作，回到站 / 走。</summary>
        public void StopAction(float fade = .2f)
        {
            holding = false;
            if (animator == null || animator.runtimeAnimatorController == null || !inAction) return;
            inAction = false;
            animator.CrossFadeInFixedTime(StateStand, fade, 0);
        }

        /// <summary>
        /// 播一个动作，并让它一直做下去，直到 ReleaseAction()：Interact 手一直伸在面前摆弄，KneelWork 一直跪着摆弄
        /// （动作中间那段来回放，中点是正常速度）。别人看到队友翻箱子的整个过程用。别的动作拿不住，和 PlayAction 一样。
        /// </summary>
        public void HoldAction(ExplorerAction action, float fade = .15f)
        {
            PlayAction(action, fade);
            holding = HoldSpan(action, out _);
            held = action;
            releasing = swinging = false;
        }

        /// <summary>
        /// 让拿住的动作做完：中间剩下的那段快放过去，再正常放完（跪着的站起来）。
        /// 刚 HoldAction 就放开 = 跪下去、拿一下、站起来（从地上捡东西）。
        /// </summary>
        public void ReleaseAction()
        {
            if (holding) releasing = true;
        }

        /// <summary>正在播（或正过渡到）一个动作。</summary>
        public bool Acting
        {
            get
            {
                if (animator == null || animator.runtimeAnimatorController == null) return false;
                if (IsActionState(animator.GetCurrentAnimatorStateInfo(0).shortNameHash)) return true;
                return animator.IsInTransition(0) && IsActionState(animator.GetNextAnimatorStateInfo(0).shortNameHash);
            }
        }

        /// <summary>现在正播着这个动作（不在过渡里），normalizedTime = 播到整段的多少（0–1）。</summary>
        public bool InAction(ExplorerAction action, out float normalizedTime)
        {
            normalizedTime = 0f;
            if (animator == null || animator.runtimeAnimatorController == null || animator.IsInTransition(0)) return false;
            var state = animator.GetCurrentAnimatorStateInfo(0);
            normalizedTime = state.normalizedTime;
            return state.shortNameHash == ActionHashes[(int)action];
        }

        // 拿住时来回放的那一段（占整段的比例）。Interact：手伸在面前；KneelWork：.18 跪稳，.80 开始站起来
        static bool HoldSpan(ExplorerAction action, out Vector2 span)
        {
            span = action switch
            {
                ExplorerAction.Interact => new Vector2(.22f, .55f),
                ExplorerAction.KneelWork => new Vector2(.22f, .76f),
                _ => Vector2.zero,
            };
            return span != Vector2.zero;
        }

        static readonly int[] ActionHashes = Array.ConvertAll((ExplorerAction[])Enum.GetValues(typeof(ExplorerAction)),
            a => Animator.StringToHash(ActionState(a)));
        static bool IsActionState(int hash) => Array.IndexOf(ActionHashes, hash) >= 0;

        // 拿住的动作：Animator 每帧在所有 Update 之后才算姿势，这里先把时间设好（执行顺序 -100，在程序调 HoldAction 之前也没关系）
        void Update()
        {
            if (!holding) return;
            if (animator == null || animator.runtimeAnimatorController == null) { holding = false; return; }
            int hash = ActionHashes[(int)held];
            if (animator.IsInTransition(0))
            {
                // 还在过渡进来就等；过渡去了别的状态（StopAction、别的动作、播完）就不管了
                if (animator.GetNextAnimatorStateInfo(0).shortNameHash != hash) holding = false;
                return;
            }
            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != hash) { holding = false; return; }
            HoldSpan(held, out var span);
            float t = state.normalizedTime, length = Mathf.Max(state.length, .01f);
            if (releasing)
            {
                if (t < span.x) return;                        // 还在跪下去 / 伸出去：正常放
                if (t >= span.y) { holding = false; return; }  // 剩下的（站起来、收手）正常放完，播完自己回到站
                animator.Play(hash, 0, Mathf.Min(span.y, t + Time.deltaTime * HurryRate / length));
                return;
            }
            float mid = (span.x + span.y) * .5f, half = (span.y - span.x) * .5f;
            if (!swinging)
            {
                if (t < mid) return;                           // 先正常放到中点
                swinging = true;
                swingClock = 0f;
            }
            swingClock += Time.deltaTime;
            animator.Play(hash, 0, mid + half * Mathf.Sin(swingClock / (half * length)));
        }

        void LateUpdate() => ApplyPose();

        /// <summary>
        /// 动画之后的修正（LateUpdate 里自动调）：抵消父节点的缩放（游戏蹲下时把玩家根节点压扁，模型自己有蹲的动作，不能跟着扁），
        /// 再把头和上身转回玩家看的方向、按抬头角度仰俯。
        /// </summary>
        public void ApplyPose()
        {
            Relax(leftFingers);
            Relax(rightFingers);
            var p = transform.parent;
            if (p != null)
            {
                var s = p.lossyScale;
                var want = new Vector3(Inv(s.x), Inv(s.y), Inv(s.z));
                if (transform.localScale != want) transform.localScale = want;
            }
            if (!animated || lookBones.Length != YawShare.Length) return;
            if (Mathf.Abs(bodyYaw) < .01f && Mathf.Abs(lookPitch) < .01f) return;
            var up = transform.up;
            var right = Quaternion.AngleAxis(-bodyYaw, up) * transform.right;
            for (int i = 0; i < lookBones.Length; i++)
            {
                if (lookBones[i] == null) continue;
                lookBones[i].rotation = Quaternion.AngleAxis(-bodyYaw * YawShare[i], up) *
                                        Quaternion.AngleAxis(-lookPitch * PitchShare[i], right) * lookBones[i].rotation;
            }
        }

        static float Inv(float v) => Mathf.Abs(v) > 1e-4f ? 1f / v : 1f;

        /// <summary>
        /// 把一只手摆到指定位置（两段骨头的 IK，不用 Animator）：在 LateUpdate 里每帧调，动画之后。
        /// wrist = Hand 骨头（手腕往上约 3 cm）的世界位置；rotation = 手的世界朝向，+Z 沿手指、+Y 是手背；
        /// elbowHint = 肘往哪边弯的世界方向（一般是朝下偏外）。够不到时手臂伸直指向目标。
        /// </summary>
        public void PlaceHand(bool left, Vector3 wrist, Quaternion rotation, Vector3 elbowHint)
        {
            var hand = left ? leftHand : rightHand;
            if (hand == null) return;
            Transform lower = hand.parent, upper = lower.parent;
            var a = upper.position;
            float l1 = Vector3.Distance(a, lower.position), l2 = Vector3.Distance(lower.position, hand.position);
            var to = wrist - a;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + .001f, l1 + l2 - .001f);
            var n = to.sqrMagnitude > 1e-8f ? to.normalized : transform.forward;
            var h = Vector3.ProjectOnPlane(elbowHint, n);
            h = h.sqrMagnitude > 1e-8f ? h.normalized : Vector3.ProjectOnPlane(Vector3.down, n).normalized;
            float c = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            var elbow = a + n * (l1 * c) + h * (l1 * Mathf.Sqrt(1f - c * c));
            upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, a + n * d - lower.position) * lower.rotation;
            hand.rotation = rotation * Quaternion.Inverse(left ? leftGrip : rightGrip);
        }

        /// <summary>
        /// 同上，带权重：0 = 不动（手留在动作里的位置），1 = 正好摆到 wrist / rotation，中间 = 从动作里的手往目标过渡。
        /// 手伸出去、收回来时用，免得一下跳过去。
        /// </summary>
        public void PlaceHand(bool left, Vector3 wrist, Quaternion rotation, Vector3 elbowHint, float weight)
        {
            var hand = left ? leftHand : rightHand;
            if (hand == null || weight <= 0f) return;
            if (weight < 1f)
            {
                wrist = Vector3.Lerp(hand.position, wrist, weight);
                rotation = Quaternion.Slerp(hand.rotation * (left ? leftGrip : rightGrip), rotation, weight);
            }
            PlaceHand(left, wrist, rotation, elbowHint);
        }

        // ------------------------------------------------------------------ 握东西

        sealed class Fingers
        {
            public readonly Transform[] bones = new Transform[15];      // 食指、中指、无名指、小指、拇指，各三节
            public readonly Quaternion[] rest = new Quaternion[15];     // 预制体里的姿势（放松的手）
            public Transform thumbTip;
            public bool gripped;
        }

        static readonly string[] FingerNames = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
        static readonly string[] JointNames = { "Proximal", "Intermediate", "Distal" };
        // 握拳时每节手指再弯多少度（在放松姿势上加）；小指那边握得紧一点
        static readonly float[] CurlAngles = { 50f, 62f, 36f, 55f, 68f, 38f, 58f, 72f, 40f, 62f, 76f, 42f };
        // 握拳时拇指三节的方向（沿手指、朝拇指那一侧、朝手心），拇指压在食指上
        static readonly Vector3[] ThumbFist = { new(.70f, .30f, .65f), new(.75f, -.15f, .65f), new(.60f, -.50f, .60f) };
        Fingers leftFingers, rightFingers;
        Quaternion leftHandRest = Quaternion.identity, rightHandRest = Quaternion.identity;   // 预制体里手相对小臂的朝向（没拧的）

        void Awake()
        {
            leftFingers = FindFingers(leftHand, "Left_");
            rightFingers = FindFingers(rightHand, "Right_");
            if (leftHand != null) leftHandRest = leftHand.localRotation;
            if (rightHand != null) rightHandRest = rightHand.localRotation;
        }

        /// <summary>
        /// 手相对小臂绕小臂的轴拧了多少，把其中 share 分给小臂（手的位置、朝向都不变）：PlaceHand 之后调。
        /// 手心翻过来朝自己（捏纸）时手腕要拧一百多度，全拧在手腕那一圈，袖口和皮肤就绞在一起、互相穿出来。
        /// </summary>
        public void ShareForearmTwist(bool left, float share)
        {
            var hand = left ? leftHand : rightHand;
            if (hand == null || hand.parent == null) return;
            var lower = hand.parent;
            var keep = hand.rotation;
            var delta = hand.localRotation * Quaternion.Inverse(left ? leftHandRest : rightHandRest);
            var a = hand.localPosition.normalized;
            float tau = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), a), delta.w) * Mathf.Rad2Deg);
            lower.rotation = lower.rotation * Quaternion.AngleAxis(tau * share, a);
            hand.rotation = keep;
        }

        static Fingers FindFingers(Transform hand, string side)
        {
            if (hand == null) return null;
            var f = new Fingers();
            foreach (var t in hand.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == side + "ThumbDistalEnd") f.thumbTip = t;
                for (int i = 0; i < 15; i++)
                    if (t.name == side + FingerNames[i / 3] + JointNames[i % 3])
                    {
                        f.bones[i] = t;
                        f.rest[i] = t.localRotation;
                    }
            }
            return f;
        }

        // 上一帧握过的手先放回放松的姿势（这一帧不再握的话就留在这儿，动作里有手指的话下一帧由动作接管）
        static void Relax(Fingers f)
        {
            if (f == null || !f.gripped) return;
            f.gripped = false;
            for (int i = 0; i < 15; i++)
                if (f.bones[i] != null) f.bones[i].localRotation = f.rest[i];
        }

        /// <summary>
        /// 让一只手握住东西（手电筒的筒身）：在 LateUpdate 里每帧调，PlaceHand 之后。四指朝手心弯，拇指从另一边合上来。
        /// curl = 握多紧（0 放松，1 握拳），thumb = 拇指合上多少（0 留在放松的位置，1 压到食指上）。哪帧不调，手就放松回去。
        /// </summary>
        public void GripHand(bool left, float curl = 1f, float thumb = 1f)
        {
            var f = left ? leftFingers : rightFingers;
            var hand = left ? leftHand : rightHand;
            if (f == null || hand == null) return;
            f.gripped = true;
            var g = hand.rotation * (left ? leftGrip : rightGrip);
            Vector3 along = g * Vector3.forward, back = g * Vector3.up, across = g * Vector3.right;
            for (int i = 0; i < 12; i++)
            {
                var b = f.bones[i];
                if (b == null) continue;
                b.localRotation = f.rest[i];
                b.rotation = Quaternion.AngleAxis(CurlAngles[i] * curl, across) * b.rotation;   // 绕“右”转 = 手指朝手心
            }
            ThumbFistPose(f, hand, g, thumb);
        }

        // 拇指合上：thumb = 0 留在放松的位置，1 压到食指那一侧（握拳的拇指）。g = 手的握持朝向（+Z 沿手指、+Y 手背）
        static void ThumbFistPose(Fingers f, Transform hand, Quaternion g, float thumb)
        {
            if (f.bones[12] == null) return;
            Vector3 along = g * Vector3.forward, back = g * Vector3.up, across = g * Vector3.right;
            float side = Vector3.Dot(f.bones[12].position - hand.position, across) >= 0f ? 1f : -1f;
            for (int j = 0; j < 3; j++)
            {
                var b = f.bones[12 + j];
                if (b == null) continue;
                b.localRotation = f.rest[12 + j];
                var next = j < 2 ? f.bones[13 + j] : f.thumbTip;
                if (next == null || thumb <= 0f) continue;
                var want = along * ThumbFist[j].x + across * (side * ThumbFist[j].y) - back * ThumbFist[j].z;
                b.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(next.position - b.position, want), thumb) * b.rotation;
            }
        }

        // 捏纸时拇指三节的粗细多留的缝、四指从放松姿势最多往回伸多少度
        const float PinchSkin = .004f, PinchOpen = 12f, PinchBack = 24f, PinchTip = .008f, PinchForearmTwist = .6f;
        /// <summary>捏纸时握拳的拇指整根从手心往手指那边抬多少度。纸的摆法（Editor/ItemArtSetup.Papers.cs）跟着这个数算。</summary>
        public const float PinchThumbSwing = 17f;

        /// <summary>
        /// 让一只手捏住一张纸（日记、日历页、信）：在 LateUpdate 里每帧调，PlaceHand 之后，代替 GripHand。
        /// point = 纸的厚度中间的一点，normal = 纸的正面朝哪（世界坐标），thickness = 纸的厚度。
        /// 手在纸的背面：四指一节一节往手心弯，弯到贴上背面为止；拇指绕过纸边压到正面上。手指当成圆条算，哪一节都不进纸。
        /// </summary>
        public void PinchHand(bool left, Vector3 point, Vector3 normal, float thickness)
        {
            var f = left ? leftFingers : rightFingers;
            var hand = left ? leftHand : rightHand;
            if (f == null || hand == null) return;
            f.gripped = true;
            ShareForearmTwist(left, PinchForearmTwist);
            normal.Normalize();
            float half = thickness * .5f;
            var g = hand.rotation * (left ? leftGrip : rightGrip);
            var across = g * Vector3.right;
            var chain = new Transform[3];
            for (int k = 0; k < 4; k++)
            {
                bool whole = true;
                for (int j = 0; j < 3; j++)
                {
                    chain[j] = f.bones[k * 3 + j];
                    whole &= chain[j] != null;
                    if (chain[j] != null) chain[j].localRotation = f.rest[k * 3 + j];
                }
                if (!whole) continue;
                // 指尖记在末节自己的坐标里：有的手指末节底下没有骨头，End 是按上一节的方向估的，不跟着末节转
                var tip = chain[2].InverseTransformPoint(End(chain[2], null));
                // 后两节先伸开：前一节弯的时候，后面伸直的那几节哪一节先碰上背面就停（不然根节弯到头，后两节只能穿过去）
                for (int j = 1; j < 3; j++) chain[j].rotation = Quaternion.AngleAxis(-PinchOpen, across) * chain[j].rotation;
                for (int j = 0; j < 3; j++)
                {
                    chain[j].localRotation = f.rest[k * 3 + j];
                    Press(chain, j, tip, across, -PinchOpen, WrapMax[j], point, -normal, half + PinchSkin);
                }
            }
            // 拇指：和握拳时一样合上（GripHand 的拇指，压在食指那一侧），再整根绕拇指根往手指那边抬 PinchThumbSwing 度
            // （三节之间的弯法不动，只是拇指根少对掌一点，像捏钥匙）。纸的正面由握点摆到拇指指腹正好贴上的地方，
            // 拇指自己不去凑纸：一节一节对着纸面摆会把拇指根翻出手掌、指节拧歪（用户 2026-12-03：“一点都不符合人体”）。
            ThumbFistPose(f, hand, g, 1f);
            if (f.bones[12] != null)
            {
                Vector3 along = g * Vector3.forward, palm = -(g * Vector3.up);
                f.bones[12].rotation = Quaternion.AngleAxis(PinchThumbSwing, Vector3.Cross(palm, along)) * f.bones[12].rotation;
            }
        }


        // 绕 about 把 chain[j] 从 from 度转到这一节和后面几节的末端有一个离平面（过 p、n 朝手指这边）不到 reach + 那一节的粗细为止，最多到 to 度
        static void Press(Transform[] chain, int j, Vector3 tip, Vector3 about, float from, float to, Vector3 p, Vector3 n, float reach)
        {
            var b = chain[j];
            var start = b.rotation;
            float Gap(float angle)
            {
                b.rotation = Quaternion.AngleAxis(angle, about) * start;
                float gap = float.MaxValue;
                for (int i = j; i < chain.Length; i++)
                {
                    bool last = i + 1 >= chain.Length;
                    var end = last ? chain[i].TransformPoint(tip) : chain[i + 1].position;
                    // 指尖的肉比骨头的末端长一截
                    if (last) end += (end - chain[i].position).normalized * PinchTip;
                    gap = Mathf.Min(gap, Vector3.Dot(end - p, n) - reach - WrapThick[i]);
                }
                return gap;
            }
            const float step = 4f;
            if (Gap(from) <= 0f)
            {
                // 伸开了还在纸里（卷起来的厚边伸到这根手指的位置）：这一节再往手背那边让，让到出来为止
                for (float a = from - step; a >= from - PinchBack; a -= step)
                    if (Gap(a) > 0f) return;
                return;
            }
            float lo = from, hi = to;
            for (float a = from + step; ; a += step)
            {
                if (a >= to) { if (Gap(to) > 0f) return; hi = to; break; }
                if (Gap(a) <= 0f) { hi = a; break; }
                lo = a;
            }
            for (int i = 0; i < 6; i++)
            {
                float mid = (lo + hi) * .5f;
                if (Gap(mid) <= 0f) hi = mid; else lo = mid;
            }
            Gap(lo);
        }

        // 环握时每节手指从放松姿势最多再弯多少度、最多往回伸多少度；手指当成这么粗的圆条（半径，米）
        static readonly float[] WrapMax = { 85f, 100f, 70f };
        const float WrapOpen = 25f;
        static readonly float[] WrapThick = { .0085f, .0075f, .0065f };
        static readonly float[] ThumbThick = { .011f, .009f, .008f };

        /// <summary>
        /// 让一只手环握一根圆筒（手电筒的筒身）：在 LateUpdate 里每帧调，PlaceHand 之后，代替 GripHand。
        /// point = 筒轴上的一点，axis = 筒轴方向（世界坐标），radius = 筒的半径。
        /// 四指一节一节往手心弯，弯到碰上筒面为止；拇指从另一边绕着筒轴合上来，也是碰上为止。够不到筒的手指弯到头（握拳）。
        /// GripHand 是不管手里东西多粗的握拳，筒粗了手指会插进去、筒斜着手指会攥在筒外面（用户 2026-12-01）。
        /// </summary>
        public void WrapHand(bool left, Vector3 point, Vector3 axis, float radius)
        {
            var f = left ? leftFingers : rightFingers;
            var hand = left ? leftHand : rightHand;
            if (f == null || hand == null) return;
            f.gripped = true;
            axis.Normalize();
            var across = hand.rotation * (left ? leftGrip : rightGrip) * Vector3.right;
            for (int k = 0; k < 4; k++)
                for (int j = 0; j < 3; j++)
                {
                    var b = f.bones[k * 3 + j];
                    if (b == null) continue;
                    b.localRotation = f.rest[k * 3 + j];
                    Close(b, j < 2 ? f.bones[k * 3 + j + 1] : null, across, -WrapOpen, WrapMax[j], point, axis, radius + WrapThick[j]);
                }
            // 拇指：从拇指根那一侧贴着筒面绕到手心对面（四指的另一边），一节比一节绕得远，同时顺着筒往拇指本来指的方向走
            var root = f.bones[12];
            if (root == null || f.thumbTip == null) return;
            for (int j = 0; j < 3; j++)
                if (f.bones[12 + j] != null) f.bones[12 + j].localRotation = f.rest[12 + j];
            var rel = root.position - point;
            float s = Vector3.Dot(rel, axis);
            var from = rel - axis * s;
            if (from.sqrMagnitude < 1e-8f) return;
            from.Normalize();
            var over = Vector3.ProjectOnPlane(-(hand.rotation * (left ? leftGrip : rightGrip) * Vector3.up), axis);
            float turn = Vector3.Dot(Vector3.Cross(axis, from), over) >= 0f ? 1f : -1f;
            float along = Vector3.Dot(f.thumbTip.position - root.position, axis) >= 0f ? 1f : -1f;
            for (int j = 0; j < 3; j++)
            {
                var b = f.bones[12 + j];
                if (b == null) continue;
                var end = End(b, j < 2 ? f.bones[13 + j] : f.thumbTip);
                s += (end - b.position).magnitude * ThumbAlong[j] * along;
                var normal = Quaternion.AngleAxis(ThumbAround[j] * turn, axis) * from;
                var target = point + axis * s + normal * (radius + ThumbThick[j]);
                b.rotation = Quaternion.FromToRotation(end - b.position, target - b.position) * b.rotation;
            }
        }

        // 拇指三节的末端绕筒轴转到多少度（从拇指根那一侧算起）、顺着筒走这一节长度的多少
        static readonly float[] ThumbAround = { 45f, 80f, 105f };
        static readonly float[] ThumbAlong = { .5f, .6f, .6f };

        // 这一节的末端：下一节的关节；最后一节没有子节点时按上一节的方向估一个指尖
        static Vector3 End(Transform b, Transform next) =>
            next != null ? next.position : b.childCount > 0 ? b.GetChild(0).position
                : b.position + (b.position - b.parent.position).normalized * .022f;

        // 绕 about 把这一节从 from 度转到碰上筒面（这一节离筒轴 reach 以内）为止，最多到 to 度
        static void Close(Transform b, Transform next, Vector3 about, float from, float to, Vector3 point, Vector3 axis, float reach)
        {
            var start = b.rotation;
            var tip = b.InverseTransformPoint(End(b, next));   // 跟着这一节转
            float Gap(float angle)
            {
                b.rotation = Quaternion.AngleAxis(angle, about) * start;
                return SegmentToLine(b.position, b.TransformPoint(tip), point, axis) - reach;
            }
            if (Gap(from) <= 0f) return;                 // 伸开了还贴着：就留在伸开的位置
            float lo = from, hi = to;
            const float step = 4f;
            for (float a = from + step; ; a += step)
            {
                if (a >= to) { if (Gap(to) > 0f) return; hi = to; break; }   // 弯到头也碰不到
                if (Gap(a) <= 0f) { hi = a; break; }
                lo = a;
            }
            for (int i = 0; i < 6; i++)
            {
                float mid = (lo + hi) * .5f;
                if (Gap(mid) <= 0f) hi = mid; else lo = mid;
            }
            Gap(lo);
        }

        // 线段 a–b 到直线（过 p、方向 d，单位向量）的最近距离
        static float SegmentToLine(Vector3 a, Vector3 b, Vector3 p, Vector3 d)
        {
            Vector3 u = Vector3.ProjectOnPlane(a - p, d), v = Vector3.ProjectOnPlane(b - p, d), w = v - u;
            float t = w.sqrMagnitude > 1e-10f ? Mathf.Clamp01(-Vector3.Dot(u, w) / w.sqrMagnitude) : 0f;
            return (u + w * t).magnitude;
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            if (!Application.isPlaying && body != null) SetFirstPerson(previewFirstPerson);
        }
#endif
    }
}
