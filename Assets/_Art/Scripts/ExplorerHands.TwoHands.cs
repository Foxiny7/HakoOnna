using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 拿法 7 两只手（美术设定 5.2，用户 2026-11-30 看审核图定的）：倒汽油（焚烧炉）、拉桶（井）。
    /// <list type="bullet">
    /// <item>开始时手上的东西马上收起来（不做往下收的过渡），做完程序再 <see cref="Hold"/> 回去。手电是程序那边的，也要先收起来。</item>
    /// <item>模型挪到动作站点（<see cref="IncineratorVisual.ActionStand"/>、<see cref="WellVisual.ActionStand"/>），朝站点的 +Z；
    ///   碰撞胶囊不动，在触发点上。做完挪回来。第一人称：镜头该跟着挪 <see cref="ActionOffset"/>（和翻容器时镜头凑过去一样），
    ///   没挪的话手臂自己往前补上，但低头时可能看到肩膀。</item>
    /// <item>倒汽油：别人看到的是 Farm_Watering（Hands、HandsLegs 两层，站着整个人播），右手保持片段里的手腕弯度，IK 只把手挪到炉口上方、
    ///   跟着片段左右扫；拳头只绕小臂转（小臂分一部分），转到汽油桶中间那根提手（三根都横跨桶宽）横在拳里：拎着时桶贴着腿，
    ///   倒的时候出油口朝右前方、桶绕提手往前倾；左手兜住桶底靠后那条边（IK）。
    ///   自己看到的：桶按镜头摆、放低，露出炉口。片段放完（<see cref="PourSeconds"/>）自己结束。</item>
    /// <item>拉桶：身体是第 0 层站着的待机（2026-12-01 起是放松的 C2），两只手 IK 握在柱子上的绳结往上那段绳子上，一上一下地倒，不交叉。
    ///   手跟着 <see cref="WellVisual.BucketDepth"/> 走：桶往上提时往下拉，桶放下去时往上送，桶在水里时不动。程序按住结束时调 <see cref="EndTwoHands"/>。</item>
    /// </list>
    /// </summary>
    public sealed partial class ExplorerHands
    {
        /// <summary>汽油桶在物品目录里的 id。</summary>
        public const string CanId = "Item_Gasoline";
        /// <summary>汽油桶提手的半径（米）：握的时候拳心离手心多深。</summary>
        public const float CanHandleRadius = .01f;

        enum Two { None, Pour, Haul }

        // 模型挪到动作站点、挪回来；两只手 IK 淡入、淡出（秒）
        const float SlideSeconds = .3f, TwoFadeIn = .25f, TwoFadeOut = .2f;
        // 倒汽油，别人看到的：拳心（握着提手）离脚底多高、往前伸到手臂长的多少（出油口在拳心前下方，要高过炉口 0.965 m、在炉口里面）；
        // 桶往前倾多少度（桶身挂在提手下面、桶底往人这边甩）
        const float PourGripHeight = 1.15f, PourReach = .93f, PourTilt = 55f;
        // 提起来以后出油口往右偏多少度（水平）：桶稍微斜着拿，桶屁股在人的左前方，左手托得到、不顶肚子；正朝前时桶底正好顶在肚子上。
        // 2026-11-30 验证图拍了 45° 和 25°：25° 从右边看得到左手托着桶底，45° 的左手被桶挡住。验证图可以用反射换着拍（所以不是 const）
        static float pourYaw = 25f;
        // 拳心左右扫的范围（人的坐标，往右为正，米），按片段里右手横着的位置（PourHandX…，2026-11-30 验证图量的：提起来以后 0.00–0.30 m）映射过来。
        // 炉子中心在人的左边 6 cm；出油口在拳心右前方几厘米
        const float PourLateralFrom = -.12f, PourLateralTo = .06f, PourHandXMin = 0f, PourHandXMax = .30f;
        // 桶身从提手往哪边挂（手的坐标里的角度，0 = 指节那边、90 = 手心那边、180 = 手腕）：不穿过手背、不顶进手腕
        const float HangMin = -25f, HangMax = 130f;
        // 拳头绕小臂转（只转不弯，手腕的弯度还是片段的）：最多转多少度；两个方向都行时偏向往里转（拎着时手背朝前）；小臂跟着转多少（手腕不拧成麻花）。
        // 片段里拎着时提手是前后的（桶会横过来插进腿），扫到右边也是前后的，扫到左边才是横的
        const float TwistMax = 100f, TwistBias = 30f, TwistForearmShare = .4f;
        // 左手兜桶底那条边时手腕最多弯多少度，再多手心就顺着小臂翻过去一点（像兜着桶角）。第一版手心平贴桶底，弯到 104°
        const float PourPalmBend = 50f;
        // 第一人称右手握提手时手腕最多弯多少度，再多就让提手斜着穿过拳头
        const float ViewGripBend = 25f;
        // 握绳子时手腕最多弯多少度，再多就让绳子斜着穿过拳头（真的拉绳子也是这样握的）
        const float HaulWristBend = 25f;
        // 片段里桶提到位、开始放下（整段的比例；Farm_Watering 3.8 秒：0.15–0.7 秒提起来，3.1–3.65 秒放下）
        const float PourUp0 = .04f, PourUp1 = .18f, PourDown0 = .82f, PourDown1 = .96f;
        // 倒汽油，自己看到的（镜头坐标）：桶在画面右下，出油口那头往左转 ViewPourYaw 度、朝着画面中间的炉口，往前下倾
        // （镜头自己就低着头，倾得比别人看到的少）；从下面上来；跟着片段的节奏左右晃（周期、幅度）。
        // 第一遍放在 0.58 m 远，右手差 25 cm 够不着；第二遍出油口朝正前方，只看得到桶屁股，一团红的，手也被挡住
        static readonly Vector3 ViewPourGrip = new Vector3(.15f, -.18f, .40f);
        const float ViewPourYaw = 40f, ViewPourTilt = 30f, ViewPourLevelTilt = 8f, ViewPourDrop = .35f, ViewPourSwayPeriod = 1.27f, ViewPourSway = .04f;
        // 第一人称：握点离肩膀最远多少（手臂长的倍数 + 拳头），再远就顺着视线拉近
        const float ViewReach = .98f, ViewReachFist = .08f;
        // 拉桶：两只手握在绳子上哪里（井的本地 x；柱子上的绳结在 -0.65、轮子在 0.13）：上面是右手、下面是左手；一下拉多长（x）
        const float HaulRight = -.40f, HaulLeft = -.53f, HaulStroke = .07f;
        // 一下拉多少米绳子（桶从平时放到底约 2 m）：整数下，桶到底、提上来时两只手都正好握着；换手时手离开绳子多远
        const float HaulRopePerStroke = .35f, HaulLift = .035f, RopeRadius = .009f;
        // 第一人称拉桶：绳子偏出画面这么多（两只手中间的方向和镜头的夹角的余弦，从 Show 到 Hide）手就淡出
        const float HaulViewShow = .64f, HaulViewHide = .26f;

        Two two;
        float twoClock, twoWeight, slide;
        bool twoEnding;
        Transform twoStand;
        Vector3 viewAnchor;          // 第一人称：开始时镜头在哪（水平），ActionOffset 从这里算
        WellVisual well;
        Transform can;
        ItemArtCatalog.Entry canEntry;
        bool canShown = true;
        float missRight, missLeft;

        // ------------------------------------------------------------------ 给程序用的

        /// <summary>正在倒汽油或者拉桶（包括做完往回收的那 0.3 秒）。</summary>
        public bool TwoHanded => two != Two.None;

        /// <summary>倒一次汽油多长（秒）：Farm_Watering 整段，3.8 秒。</summary>
        public float PourSeconds => Length(HandsClip.Pour);

        /// <summary>
        /// 模型现在从原地往动作站点挪了多少（世界坐标，水平）。第一人称时镜头也该挪这么多（像翻容器时镜头凑过去），
        /// 不然手臂得自己往前补，低头时可能看到肩膀。没在做两只手的动作时是 0。
        /// </summary>
        public Vector3 ActionOffset
        {
            get
            {
                if (two == Two.None || twoStand == null) return Vector3.zero;
                var from = view != null ? viewAnchor : transform.parent != null ? transform.parent.position : transform.position;
                return Flat(twoStand.position - from) * Smooth01(slide);
            }
        }

        /// <summary>最近一帧两只手各差多少够不着（米，够得着是 0）。检查图用。</summary>
        public Vector2 TwoHandsMiss => new Vector2(missRight, missLeft);

        /// <summary>两只手腕现在各弯了多少度（小臂和手指方向的夹角：右、左；片段里自然垂着约 15–20°）。检查图用。</summary>
        public Vector2 HandBends()
        {
            Init();
            return visual == null ? Vector2.zero : new Vector2(Bend(visual.RightHand, rightGrip), Bend(visual.LeftHand, leftGrip));
        }

        static float Bend(Transform hand, Quaternion grip) =>
            hand == null || hand.parent == null ? 0f : Vector3.Angle(hand.position - hand.parent.position, hand.rotation * grip * Vector3.forward);

        /// <summary>
        /// 倒汽油（拿法 7）：手上的东西马上收起来，拿出汽油桶，模型挪到炉子的动作站点，浇一遍（<see cref="PourSeconds"/>），放完自己结束。
        /// 汽油桶不在物品目录里、没有站点时不做，返回 false。什么时候算浇上（SetGasoline）由玩法定。
        /// </summary>
        public bool Pour(IncineratorVisual incinerator)
        {
            Init();
            if (visual == null || incinerator == null || incinerator.ActionStand == null) return false;
            var e = CanEntry();
            if (e == null) return false;
            BeginTwo(Two.Pour, incinerator.ActionStand);
            canEntry = e;
            SpawnCan();
            if (view == null) Cue(HandsClip.Pour, true);
            return true;
        }

        /// <summary>
        /// 拉桶（拿法 7）：手上的东西马上收起来，模型挪到井的动作站点，两只手握绳子，跟着桶的深浅一上一下地倒，
        /// 一直到 <see cref="EndTwoHands"/>（按住松手、读条完成）。没有站点时不做，返回 false。
        /// </summary>
        public bool Haul(WellVisual well)
        {
            Init();
            if (visual == null || well == null || well.ActionStand == null) return false;
            BeginTwo(Two.Haul, well.ActionStand);
            this.well = well;
            return true;
        }

        /// <summary>结束倒汽油、拉桶：两只手松开（0.2 秒），模型挪回原地（0.3 秒），汽油桶收起来。没在做时什么都不做。</summary>
        public void EndTwoHands()
        {
            if (two != Two.None) twoEnding = true;
        }

        // ------------------------------------------------------------------ 开始、结束、每帧

        void BeginTwo(Two kind, Transform stand)
        {
            Clear();   // 手上的东西马上收起来，Hands 层归 0；之前的两只手的动作也停了
            two = kind;
            twoStand = stand;
            twoClock = twoWeight = slide = 0f;
            twoEnding = false;
            viewAnchor = view != null ? view.position : Vector3.zero;
        }

        void ClearTwo()
        {
            if (can != null) Kill(can.gameObject);
            can = null;
            canEntry = null;
            well = null;
            twoStand = null;
            if (two != Two.None && view == null && transform.parent != null) transform.localPosition = Vector3.zero;
            two = Two.None;
            twoClock = twoWeight = slide = 0f;
            twoEnding = false;
            missRight = missLeft = 0f;
        }

        static ItemArtCatalog.Entry CanEntry()
        {
            var catalog = ItemArtCatalog.Load();
            var e = catalog != null ? catalog.Find(CanId) : null;
            if (e != null && e.prefab != null && e.grip.IsSet) return e;
            Debug.LogWarning("[ExplorerHands] 物品目录里没有汽油桶 " + CanId + "（先跑“物品：材质、预制体和目录”）");
            return null;
        }

        void SpawnCan()
        {
            if (canEntry == null) return;
            var go = Instantiate(canEntry.prefab, transform, false);
            go.name = canEntry.prefab.name;
            can = go.transform;
            Dress(go, view != null);
            canShown = true;
        }

        void RespawnCan()
        {
            if (can != null) Kill(can.gameObject);
            can = null;
            SpawnCan();
        }

        // Update 里（ExplorerVisual.Animate 之后）：计时、淡入淡出，第三人称把模型挪到站点
        void TickTwo(float dt)
        {
            if (two == Two.None) return;
            twoClock += dt;
            if (two == Two.Pour && twoClock >= PourSeconds) twoEnding = true;
            twoWeight = Mathf.MoveTowards(twoWeight, twoEnding ? 0f : 1f, dt / (twoEnding ? TwoFadeOut : TwoFadeIn));
            slide = Mathf.MoveTowards(slide, twoEnding ? 0f : 1f, dt / SlideSeconds);
            if (twoEnding && twoWeight <= 0f && slide <= 0f)
            {
                ClearTwo();
                return;
            }
            if (view != null || twoStand == null || transform.parent == null) return;
            // 第三人称：模型（不是胶囊）挪到站点、转到站点的朝向。ExplorerVisual.Animate 每帧把朝向设回横移的角度，这里接着它转
            var pawn = transform.parent.position;
            float s = Smooth01(slide);
            transform.position = pawn + Flat(twoStand.position - pawn) * s;
            var face = Flat(twoStand.forward);
            if (face.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), s);
        }

        // LateUpdate 里（程序摆手电、伸手之后）：摆汽油桶，两只手握上去
        void PlaceTwo()
        {
            bool show = view == null || visual.Arms == null || visual.Arms.enabled;   // 第一人称手臂藏起来时（被抓的演出）桶也藏
            if (can != null && show != canShown)
            {
                canShown = show;
                can.gameObject.SetActive(show);
            }
            if (!show) return;
            if (two == Two.Pour)
            {
                if (can == null || canEntry == null) return;
                if (view == null) PourOnBody();
                else PourInView();
            }
            else if (well != null) HaulRope();
        }

        // ------------------------------------------------------------------ 倒汽油

        // 桶提起来多少：0 = 拎在右手里（片段的开头、结尾，右手垂在身边），1 = 倒着
        float PourLift()
        {
            float len = Mathf.Max(.01f, PourSeconds), u = twoClock / len;
            return Smooth01(Mathf.InverseLerp(PourUp0, PourUp1, u)) * (1f - Smooth01(Mathf.InverseLerp(PourDown0, PourDown1, u)));
        }

        // 汽油桶自己的坐标里出油口那头（水平、和提手垂直）。提手（grip.axis）横跨桶宽，顶上三根都是这个方向
        Vector3 CanFront
        {
            get
            {
                var f = Vector3.ProjectOnPlane(Flat(canEntry.tip - canEntry.grip.point), canEntry.grip.axis);
                return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            }
        }

        // 左手兜的那条边（桶底靠后）朝外的方向：桶底朝下、后面朝后，取中间
        Vector3 CanSupportNormal => (Vector3.down - CanFront).normalized;

        // 汽油桶出油口那头朝 fwd（水平），再往前倾 tilt 度
        Quaternion CanRotation(Vector3 fwd, Vector3 up, float tilt)
        {
            var level = Quaternion.LookRotation(fwd, up) * Quaternion.Inverse(Quaternion.LookRotation(CanFront, Vector3.up));
            return Quaternion.AngleAxis(tilt, Vector3.Cross(up, fwd)) * level;
        }

        // 汽油桶的提手放在拳里的 bar 上（哪头朝哪都行），桶身朝 hang 挂着，出油口朝 front 那边
        Quaternion CanOnBar(Vector3 bar, Vector3 hang, Vector3 front)
        {
            var local = Quaternion.Inverse(Quaternion.LookRotation(canEntry.grip.axis, Vector3.up));
            var a = Quaternion.LookRotation(bar, -hang) * local;
            var b = Quaternion.LookRotation(-bar, -hang) * local;
            var f = CanFront;
            return Vector3.Dot(a * f, front) >= Vector3.Dot(b * f, front) ? a : b;
        }

        // 提手的中点放在 grip
        void PlaceCan(Vector3 grip, Quaternion rot) => can.SetPositionAndRotation(grip - rot * canEntry.grip.point, rot);

        // 别人看到的：右手保持片段里手腕的弯度，IK 只把拳心挪到够得着炉口的地方（手臂长的 93%、离地 1.15 m，左右跟着片段里的右手扫；
        // 跟着提起来的程度 s，开头、结尾就是片段里的手），拳头再绕小臂转到提手横着：拎着时桶贴着腿（出油口朝前），
        // 提起来以后出油口朝右前方 pourYaw 度。桶身挂在提手下面、绕着提手往前倾 PourTilt 度。左手兜住桶底靠后那条边。
        // 第一版把桶按“出油口朝前”摆好、再把手扳到提手上，手腕折了（2026-11-30 用户看验证图说“手都歪掉了”）；
        // 第二版让桶跟着片段的手，可是把提手当成顺着桶长的（其实三根都横跨桶宽），桶只会侧着翻、倒不出来，拎着时还会横过来插进腿
        void PourOnBody()
        {
            var body = transform;
            var up = Vector3.up;
            var fwd = Flat(body.forward).normalized;
            var right = Vector3.Cross(up, fwd);
            var hand = visual.RightHand;
            float s = PourLift();
            var clipWrist = hand.position;
            var clipLocal = hand.localRotation;
            float x = body.InverseTransformPoint(clipWrist).x;
            float lateral = Mathf.Lerp(PourLateralFrom, PourLateralTo, Mathf.InverseLerp(PourHandXMin, PourHandXMax, x));
            var target = FarGrip(visual, false, body, lateral, PourGripHeight, PourReach);
            float k = twoWeight * s;
            var elbow = right - up * .6f;
            var spoutDir = Quaternion.AngleAxis(pourYaw * s, up) * fwd;
            var bar = Vector3.Cross(up, spoutDir);
            if (k > 0f)
                for (int i = 0; i < 2; i++)   // 拳头朝向跟着小臂变，第二遍按挪过去以后的小臂再算一次拳心
                {
                    var g0 = Twist(hand, bar, out _) * hand.rotation * rightGrip;
                    visual.PlaceHand(false, Vector3.Lerp(clipWrist, target - g0 * Fist(CanHandleRadius), k), g0, elbow);
                    hand.localRotation = clipLocal;
                }
            // 拳头绕小臂转；小臂自己也跟着转一部分（绕它自己的轴转，手腕的位置不动），手腕的皮不拧成麻花
            var twist = Twist(hand, bar, out float tau);
            var turned = twist * hand.rotation;
            var lower = hand.parent;
            lower.rotation = Quaternion.AngleAxis(tau * TwistForearmShare, (hand.position - lower.position).normalized) * lower.rotation;
            hand.rotation = turned;
            var g = hand.rotation * rightGrip;
            var fist = hand.position + g * Fist(CanHandleRadius);
            float tilt = PourTilt * s * Mathf.Deg2Rad;
            var hang = HangFrom(g, -(up * Mathf.Cos(tilt) + spoutDir * Mathf.Sin(tilt)));
            PlaceCan(fist, CanOnBar(g * Vector3.right, hang, spoutDir));
            visual.GripHand(false, canEntry.grip.curl, 1f);
            missRight = k >= .999f ? Vector3.Distance(fist, target) : 0f;
            missLeft = PalmOn(visual, true, can.TransformPoint(canEntry.support), can.TransformDirection(CanSupportNormal), right,
                -right - up * .6f, twoWeight * s, PourPalmBend);
        }

        // 右手的拳头绕小臂转多少（世界的旋转；tau 是度数，往里转为正），提手方向（拳的 +X）才和 bar 平行。
        // 哪头朝哪都行，挑离 TwistBias 近的那个转法（转 90° 时两种都行：往里转，手背朝前拎着）
        Quaternion Twist(Transform hand, Vector3 bar, out float tau)
        {
            tau = 0f;
            var fore = (hand.position - hand.parent.position).normalized;
            var x = Vector3.ProjectOnPlane(hand.rotation * rightGrip * Vector3.right, fore);
            var b = Vector3.ProjectOnPlane(bar, fore);
            if (x.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f) return Quaternion.identity;
            float a1 = Vector3.SignedAngle(x, b, fore), a2 = Vector3.SignedAngle(x, -b, fore);
            tau = Mathf.Clamp(Mathf.Abs(a1 - TwistBias) <= Mathf.Abs(a2 - TwistBias) ? a1 : a2, -TwistMax, TwistMax);
            return Quaternion.AngleAxis(tau, fore);
        }

        // 桶身从提手往哪边挂（世界方向，和提手垂直）：want 转到和提手（拳的 +X）垂直，不穿过手背、不顶进手腕（HangMin…HangMax）
        static Vector3 HangFrom(Quaternion fist, Vector3 want)
        {
            Vector3 knuckles = fist * Vector3.forward, palm = fist * Vector3.down;
            var d = Vector3.ProjectOnPlane(want, fist * Vector3.right);
            float a = d.sqrMagnitude > 1e-8f ? Mathf.Atan2(Vector3.Dot(d, palm), Vector3.Dot(d, knuckles)) * Mathf.Rad2Deg : 0f;
            if (a < HangMin || a > HangMax)
                a = Mathf.Abs(Mathf.DeltaAngle(a, HangMin)) < Mathf.Abs(Mathf.DeltaAngle(a, HangMax)) ? HangMin : HangMax;
            a *= Mathf.Deg2Rad;
            return knuckles * Mathf.Cos(a) + palm * Mathf.Sin(a);
        }

        // 自己看到的：桶按镜头摆、放低，露出炉口；从下面上来，倒的时候跟着片段的节奏轻轻左右晃
        void PourInView()
        {
            var vr = view.rotation;
            float s = PourLift();
            float sway = ViewPourSway * Mathf.Cos(2f * Mathf.PI * (twoClock - .63f) / ViewPourSwayPeriod) * s;
            var at = ViewPourGrip + Vector3.down * (ViewPourDrop * (1f - Smooth01(s))) + Vector3.right * sway;
            var fwd = Quaternion.AngleAxis(-ViewPourYaw, Vector3.up) * Vector3.forward;
            var rot = vr * CanRotation(fwd, Vector3.up, Mathf.Lerp(ViewPourLevelTilt, ViewPourTilt, s));
            PlaceCan(InReach(false, view.position + vr * at), rot);
            CanHands(vr * Vector3.right, vr * Vector3.up, vr * ViewElbowRight, vr * ViewElbowLeft, twoWeight, twoWeight * s);
        }

        // 右手握中间的提手（手背朝上偏右，手腕最多弯 ViewGripBend），左手兜住桶底靠后那条边
        void CanHands(Vector3 right, Vector3 up, Vector3 elbowRight, Vector3 elbowLeft, float rightWeight, float leftWeight)
        {
            var g = canEntry.grip;
            missRight = GripBar(visual, false, can.TransformPoint(g.point), can.TransformDirection(g.axis), CanHandleRadius,
                up + right * .3f, elbowRight, rightWeight, g.curl, ViewGripBend);
            missLeft = leftWeight > 0f
                ? PalmOn(visual, true, can.TransformPoint(canEntry.support), can.TransformDirection(CanSupportNormal), right, elbowLeft,
                    leftWeight, PourPalmBend)
                : 0f;
        }

        // ------------------------------------------------------------------ 拉桶

        // 两只手握在绳子上的哪里（井的本地 x）、离开绳子多少（0–1）：一下的循环 f（0–1）。
        // 两只手一起往下拉（0–0.45）→ 右手松开往上换（0.45–0.7）→ 左手往上换（0.7–0.95）→ 都握着（0.95–1）。倒着走就是往上送绳子
        static void HaulCycle(float f, out float xr, out float xl, out float liftR, out float liftL)
        {
            xr = HaulRight;
            xl = HaulLeft;
            liftR = liftL = 0f;
            if (f < .45f)
            {
                float u = Smooth01(f / .45f) * HaulStroke;
                xr -= u;
                xl -= u;
            }
            else if (f < .7f)
            {
                float u = Smooth01((f - .45f) / .25f);
                xr = HaulRight - HaulStroke * (1f - u);
                xl = HaulLeft - HaulStroke;
                liftR = Mathf.Sin(Mathf.PI * u);
            }
            else if (f < .95f)
            {
                float u = Smooth01((f - .7f) / .25f);
                xl = HaulLeft - HaulStroke * (1f - u);
                liftL = Mathf.Sin(Mathf.PI * u);
            }
        }

        void HaulRope()
        {
            // 桶的深浅 → 拉了几下：整数下，所以桶在井口、在水底时两只手都正好握着
            int strokes = Mathf.Max(1, Mathf.RoundToInt(well.DropMetres / HaulRopePerStroke));
            float phase = -well.BucketDepth * strokes;
            HaulCycle(phase - Mathf.Floor(phase), out float xr, out float xl, out float liftR, out float liftL);
            var up = Vector3.up;
            var pr = well.PullRope(xr, out var alongR);
            var pl = well.PullRope(xl, out var alongL);
            Vector3 right;
            float look = 1f;
            if (view != null)
            {
                // 第一人称：镜头该在“开始时的地方 + ActionOffset”。程序没让镜头跟着挪的话，手臂自己往前补上（跟着挪了就是 0）；
                // 绳子偏出画面时手淡出
                transform.position += Flat(viewAnchor + ActionOffset - view.position);
                right = view.right;
                look = Mathf.InverseLerp(HaulViewHide, HaulViewShow, Vector3.Dot(view.forward, ((pr + pl) * .5f - view.position).normalized));
                // 手臂跟着镜头俯仰，低头看绳子时肩膀往后缩、够不着（第一遍差 20 cm）：握点顺着视线拉近，画面上还在绳子上
                pr = InReach(false, pr);
                pl = InReach(true, pl);
            }
            else right = Flat(transform.right).normalized;
            float w = twoWeight * look;
            missRight = HaulHand(false, pr, alongR, liftR, up, right - up * .6f, w);
            missLeft = HaulHand(true, pl, alongL, liftL, up, -right - up * .6f, w);
        }

        // 一只手握绳子；换手时松开一点、离开绳子往人这边抬一点
        float HaulHand(bool left, Vector3 at, Vector3 along, float lift, Vector3 up, Vector3 elbow, float weight)
        {
            var hand = left ? visual.LeftHand : visual.RightHand;
            var shoulder = hand.parent.parent.position;
            var away = Flat(shoulder - at).normalized + up * .5f;
            return GripBar(visual, left, at + away * (HaulLift * lift), along, RopeRadius, up, elbow, weight, 1f - .65f * lift, HaulWristBend);
        }

        // 第一人称：握点 p（世界坐标）离肩膀太远时，顺着眼睛到 p 的视线拉近到正好够得着（画面上的位置不变，只是离镜头近一点）。
        // 眼睛本身一定够得着、视线上离肩膀的远近先变小再变大，所以够得着的是从眼睛起的一段：二分找它的尽头
        Vector3 InReach(bool left, Vector3 p)
        {
            var hand = left ? visual.LeftHand : visual.RightHand;
            var fore = hand.parent;
            var shoulder = fore.parent.position;
            float reach = (Vector3.Distance(shoulder, fore.position) + Vector3.Distance(fore.position, hand.position)) * ViewReach + ViewReachFist;
            float r2 = reach * reach;
            if ((p - shoulder).sqrMagnitude <= r2) return p;
            var eye = view.position;
            float lo = 0f, hi = 1f;
            for (int i = 0; i < 12; i++)
            {
                float k = (lo + hi) * .5f;
                if ((eye + (p - eye) * k - shoulder).sqrMagnitude <= r2) lo = k;
                else hi = k;
            }
            return eye + (p - eye) * lo;
        }

        // ------------------------------------------------------------------ 两只手的 IK（审核图和这里一起用）

        /// <summary>
        /// 手伸到够得着的地方：在 frame（人的坐标：x 往右、y 离脚底、z 往前）里横着 lateral、高 height，
        /// 往前伸到手臂长的 reach 倍（再加拳头 9 cm）。返回握点（世界坐标）。
        /// </summary>
        public static Vector3 FarGrip(ExplorerVisual v, bool left, Transform frame, float lateral, float height, float reach)
        {
            var hand = left ? v.LeftHand : v.RightHand;
            var fore = hand.parent;
            var shoulder = fore.parent.position;
            float r = (Vector3.Distance(shoulder, fore.position) + Vector3.Distance(fore.position, hand.position)) * reach + .09f;
            var s = frame.InverseTransformPoint(shoulder);
            float dx = lateral - s.x, dy = height - s.y;
            float f = Mathf.Sqrt(Mathf.Max(.04f, r * r - dx * dx - dy * dy));
            return frame.TransformPoint(new Vector3(lateral, height, s.z + f));
        }

        /// <summary>
        /// 握一根杆子（提手、绳子）：拳头的指节顺着小臂（IK 摆好以后的小臂，肘往 elbow 那边弯）、转到和杆子垂直——
        /// 手腕最多弯 maxBend 度，再多就让杆子斜着穿过拳头（绳子就是这么握的）；手背尽量朝 back。
        /// weight 是 IK 的权重，curl 是手指握多紧。返回手腕差多少够不着（米，够得着是 0；weight 小于 1 时没意义）。
        /// 第一版指节顺着肩膀到握点的方向：肘一弯，手腕就折了（2026-11-30）。
        /// </summary>
        public static float GripBar(ExplorerVisual v, bool left, Vector3 at, Vector3 bar, float radius, Vector3 back, Vector3 elbow,
            float weight = 1f, float curl = 1f, float maxBend = 180f)
        {
            var hand = left ? v.LeftHand : v.RightHand;
            bar = bar.normalized;
            // 先按肩膀到握点的方向猜，再按这样摆出来的小臂算两遍
            var frame = BarFrame(at - hand.parent.parent.position, bar, back, 180f);
            for (int i = 0; i < 2; i++)
            {
                var elbowAt = Elbow(v, left, at - frame * Fist(radius), elbow, out var reached);
                frame = BarFrame(reached - elbowAt, bar, back, maxBend);
            }
            var wrist = at - frame * Fist(radius);
            if (weight <= 0f) return 0f;
            v.PlaceHand(left, wrist, frame, elbow, Mathf.Clamp01(weight));
            v.GripHand(left, curl, 1f);
            return Vector3.Distance(hand.position, wrist);
        }

        // 握杆子时手的朝向：指节（+Z）从小臂的方向往“和杆子垂直”转，最多转 maxBend 度；手背（+Y）和指节、杆子都垂直，挑朝 back 的那边
        static Quaternion BarFrame(Vector3 fore, Vector3 bar, Vector3 back, float maxBend)
        {
            fore = fore.sqrMagnitude > 1e-8f ? fore.normalized : Vector3.down;
            var square = Vector3.ProjectOnPlane(fore, bar);
            if (square.sqrMagnitude < 1e-6f) square = Vector3.ProjectOnPlane(Vector3.down, bar);
            if (square.sqrMagnitude < 1e-6f) square = Vector3.ProjectOnPlane(Vector3.forward, bar);
            var z = Vector3.RotateTowards(fore, square.normalized, maxBend * Mathf.Deg2Rad, 0f).normalized;
            var frame = Quaternion.identity;
            float best = float.MinValue;
            foreach (float s in new[] { 1f, -1f })
            {
                var y = Vector3.Cross(z, bar * s);
                if (y.sqrMagnitude < 1e-8f) continue;
                float d = Vector3.Dot(y.normalized, back);
                if (d > best)
                {
                    best = d;
                    frame = Quaternion.LookRotation(z, y);
                }
            }
            if (best == float.MinValue)   // 指节正好顺着杆子（不会发生在 maxBend 是 180 时）
            {
                var y = Vector3.ProjectOnPlane(back, z);
                if (y.sqrMagnitude < 1e-8f) y = Vector3.ProjectOnPlane(Mathf.Abs(z.y) < .9f ? Vector3.up : Vector3.forward, z);
                frame = Quaternion.LookRotation(z, y);
            }
            return frame;
        }

        /// <summary>
        /// 手掌贴在面上（at；面朝外是 normal，手背也朝那边）。手指顺着小臂贴在面上（fingers 只是先猜的方向），手腕不往旁边折；
        /// 小臂几乎垂直于面的时候（顶着面）用 fingers。这样手腕要弯过 maxBend 度时，手心顺着小臂翻过去一点（不再平贴，像兜着一条边）。
        /// 返回差多少够不着。
        /// </summary>
        public static float PalmOn(ExplorerVisual v, bool left, Vector3 at, Vector3 normal, Vector3 fingers, Vector3 elbow, float weight = 1f,
            float maxBend = 180f)
        {
            var hand = left ? v.LeftHand : v.RightHand;
            var y = normal.normalized;
            var z = Vector3.ProjectOnPlane(fingers, y);
            if (z.sqrMagnitude < 1e-8f) z = Vector3.ProjectOnPlane(Mathf.Abs(y.z) < .9f ? Vector3.forward : Vector3.right, y);
            var frame = Quaternion.LookRotation(z.normalized, y);
            for (int i = 0; i < 2; i++)
            {
                var elbowAt = Elbow(v, left, at - frame * Fist(0f), elbow, out var reached);
                var forearm = reached - elbowAt;
                var fore = Vector3.ProjectOnPlane(forearm, y);
                frame = Quaternion.LookRotation(fore.sqrMagnitude > .0025f * forearm.sqrMagnitude ? fore.normalized : z.normalized, y);
                var fingersNow = frame * Vector3.forward;
                float bend = Vector3.Angle(forearm, fingersNow);
                if (bend > maxBend && forearm.sqrMagnitude > 1e-8f)
                    frame = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(fingersNow, forearm), (bend - maxBend) / bend) * frame;
            }
            var wrist = at - frame * Fist(0f);
            if (weight <= 0f) return 0f;
            v.PlaceHand(left, wrist, frame, elbow, Mathf.Clamp01(weight));
            v.GripHand(left, .35f, .5f);
            return Vector3.Distance(hand.position, wrist);
        }

        // 肘会在哪：和 ExplorerVisual.PlaceHand 一样的算法（手腕摆到 wrist、肘往 hint 那边弯），不动骨头。reached = 手腕实际到得了的地方
        static Vector3 Elbow(ExplorerVisual v, bool left, Vector3 wrist, Vector3 hint, out Vector3 reached)
        {
            var hand = left ? v.LeftHand : v.RightHand;
            Transform lower = hand.parent, upper = lower.parent;
            var a = upper.position;
            float l1 = Vector3.Distance(a, lower.position), l2 = Vector3.Distance(lower.position, hand.position);
            var to = wrist - a;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + .001f, l1 + l2 - .001f);
            var n = to.sqrMagnitude > 1e-8f ? to.normalized : v.transform.forward;
            var h = Vector3.ProjectOnPlane(hint, n);
            h = h.sqrMagnitude > 1e-8f ? h.normalized : Vector3.ProjectOnPlane(Vector3.down, n).normalized;
            float c = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            reached = a + n * d;
            return a + n * (l1 * c) + h * (l1 * Mathf.Sqrt(1f - c * c));
        }

        static Vector3 Flat(Vector3 d) => new Vector3(d.x, 0f, d.z);
    }
}
