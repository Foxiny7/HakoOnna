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
    ///   v.Animate(velocity, crouched, grounded, lookPitch);    // 每帧调（Update 里）：走、跑、蹲、腾空、抬头低头
    ///   v.PlayAction(ExplorerAction.ChestOpen);                // 伸手、拿起、跪下摆弄、掀箱盖、对讲机；v.StopAction() 回到走 / 站
    ///   v.PlaceHand(left, wrist, rotation, elbowHint);         // 在 LateUpdate 里每帧调：把一只手摆到世界坐标的某个位置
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
        /// </summary>
        public void SetFirstPerson(bool on, bool keepShadow = true)
        {
            FirstPerson = on;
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
            if (fade <= 0f) animator.Play(ActionState(action), 0, 0f);
            else animator.CrossFadeInFixedTime(ActionState(action), fade, 0);
        }

        /// <summary>结束动作，回到站 / 走。</summary>
        public void StopAction(float fade = .2f)
        {
            if (animator == null || animator.runtimeAnimatorController == null || !inAction) return;
            inAction = false;
            animator.CrossFadeInFixedTime(StateStand, fade, 0);
        }

        void LateUpdate() => ApplyPose();

        /// <summary>
        /// 动画之后的修正（LateUpdate 里自动调）：抵消父节点的缩放（游戏蹲下时把玩家根节点压扁，模型自己有蹲的动作，不能跟着扁），
        /// 再把头和上身转回玩家看的方向、按抬头角度仰俯。
        /// </summary>
        public void ApplyPose()
        {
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

#if UNITY_EDITOR
        void OnValidate()
        {
            if (!Application.isPlaying && body != null) SetFirstPerson(previewFirstPerson);
        }
#endif
    }
}
