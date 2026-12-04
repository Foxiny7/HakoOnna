using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Grip = HakoOnna.Art.ItemGrip;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 物品拿在手里（美术设定 5.2 的拿法）：每件物品的握点，和给用户挑动作片段用的审核图。
    /// <list type="bullet">
    /// <item>握点 = 拳头握在物品上的地方，在物品预制体根节点的坐标里：point 拳心；axis 沿握柄、朝拇指那头（刀身、瓶口、镜面）；
    ///   face 指节朝哪（刃口、枪口、御守的正面）。数字由 Tools~/item_grips.py 从建模脚本算出来（Blender 里重建一遍，不导出）。</item>
    /// <item>手的朝向和 ExplorerVisual.PlaceHand 一样：+Z 沿手指、+Y 手背；右手 +X 是小指那边，左手 +X 是拇指那边。
    ///   拳心离 Hand 骨头沿手指 9.2 cm、往手心 1.7 cm + 握柄半径（和 NetworkPlayer.Explorer.cs 握手电的数一样）。</item>
    /// <item>审核图：第三人称是动作包里的候选片段，物品跟着片段里的右手；猎枪和探测仪的两只手 / 右手用 IK 摆上去。
    ///   第一人称不用片段（5.2 第 3 条）：物品按镜头摆，右手用 IK 握上去。图块写到 Source~/Items/review_hold/
    ///   （第三人称 t 开头、第一人称 f 开头），holds_third.json / holds_first.json 写行和说明，再用 Python 拼成图。</item>
    /// </list>
    /// </summary>
    internal static partial class ItemArtSetup
    {
        // item_grips.py，2026-11-29（第二遍：Blender → Unity 是 (x, z, y)，第一遍弄成了 (-x, z, -y)，东西全拿反了）
        static readonly Dictionary<string, Grip> Grips = new Dictionary<string, Grip>
        {
            ["Item_Tonic"] = new Grip(new Vector3(0f, .036f, .00013f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, -1f), .016f, 1f),
            ["Item_Omamori"] = new Grip(new Vector3(0f, .00309f, -.03207f), new Vector3(0f, 0f, 1f), new Vector3(0f, 1f, 0f), .006f, 1.2f),
            ["Item_DipNeedle"] = new Grip(new Vector3(0f, .009f, .02606f), new Vector3(0f, 0f, 1f), new Vector3(0f, -1f, 0f), .006f, 1.25f),
            ["Item_BloodMirror"] = new Grip(new Vector3(0f, .0025f, -.05635f), new Vector3(0f, 0f, 1f), new Vector3(0f, -1f, 0f), .008f, 1.2f),
            ["Item_MetalDetector"] = new Grip(new Vector3(.03329f, .09128f, .55534f), new Vector3(.09595f, .98085f, .16949f),
                new Vector3(.00118f, .19533f, -.98074f), .016f, 1f),
            ["Item_Nata"] = new Grip(new Vector3(-.10546f, .01359f, .01012f), new Vector3(.99999f, -.00435f, .00056f),
                new Vector3(-.00056f, -.25392f, -.96723f), .013f, 1.15f),
            ["Item_Kama"] = new Grip(new Vector3(-.08051f, .01146f, -.06214f), new Vector3(.00016f, .00479f, .99999f),
                new Vector3(.9977f, -.06775f, .00016f), .012f, 1.15f),
            ["Item_Bokken"] = new Grip(new Vector3(.00288f, .03694f, -.31852f), new Vector3(.00334f, -.0401f, .99919f),
                new Vector3(-.98625f, -.16524f, -.00334f), .014f, 1.1f),
            ["Item_Shotgun"] = new Grip(new Vector3(-.02164f, .02064f, -.25575f), new Vector3(-.9038f, -.04204f, .42589f),
                new Vector3(0f, 0f, 1f), .017f, 1f),
            // 郁子的相框（item_grips.py，2026-12-01）：右边框中间，拳头包着框条（2.0 × 1.3 cm），指节朝背面。
            // 握柄从照片的上边往相框中间斜 24°、再绕握柄转 5°（ItemArtSetup.ReviewFrameHold 量的）：不斜的话，
            // 第三人称 Idle_Torch_Loop（镜像）里相框的长边歪 22.5°，斜了以后是平的
            ["Item_PhotoFrame"] = new Grip(new Vector3(.0967f, .00895f, 0f), new Vector3(-.4067f, 0f, .9135f), new Vector3(.0796f, -.9962f, .0354f), .0085f, 1f),
        };
        /// <summary>猎枪的前托（左手，手心朝上托着，拇指朝枪口），跟着枪管转。</summary>
        static readonly Grip ShotgunForend = new Grip(new Vector3(-.03962f, .0198f, .06625f), new Vector3(0f, 0f, 1f),
            new Vector3(-.04646f, .99892f, 0f), .019f, .75f);
        static readonly Vector3 GunButt = new Vector3(.0313f, .0231f, -.55575f), GunBreech = new Vector3(-.06559f, .0186f, -.10375f);
        static readonly Vector3 GunBore = new Vector3(0f, 0f, 1f), GunUp = new Vector3(-.99892f, -.04646f, 0f);

        // ------------------------------------------------------------------ 目录里的拿法（ExplorerHands 用；用户 2026-11-29 看审核图定的）

        /// <summary>一件物品的拿法：别人看到的用哪个片段，自己看到的（镜头坐标）怎么摆。</summary>
        readonly struct HoldSpec
        {
            public readonly HoldStyle style;
            public readonly HandsClip clip;
            public readonly ViewPose view, raised;
            public readonly ViewKey[] motion;

            public HoldSpec(HoldStyle style, HandsClip clip, ViewPose view, ViewPose raised, params ViewKey[] motion)
            {
                this.style = style;
                this.clip = clip;
                this.view = view;
                this.raised = raised;
                this.motion = motion ?? Array.Empty<ViewKey>();
            }
        }

        static ViewPose V(float x, float y, float z, Vector3 axis, Vector3 face) => new ViewPose(new Vector3(x, y, z), axis, face);

        static ViewKey K(float time, ViewPose pose) => new ViewKey(time, pose);

        /// <summary>带肘方向的关键姿势；through = 不停，顺着弧线过去（镰刀横挥用，2026-12-03）。</summary>
        static ViewKey K(float time, bool through, Vector3 at, Vector3 axis, Vector3 face, Vector3 elbow) =>
            new ViewKey(time, new ViewPose(at, axis, face, elbow), through);

        // 第一人称的姿势（镜头坐标：x 右、y 上、z 前，米）。拿着的样子和审核图 f04–f08 一样
        static readonly Vector3 Fwd = Vector3.forward;
        static readonly ViewPose SmallCarry = V(.17f, -.19f, .40f, Vector3.up, Fwd);
        static readonly ViewPose CharmCarry = V(.15f, -.18f, .40f, Vector3.up, Fwd);
        static readonly ViewPose CharmPush = V(.06f, -.10f, .46f, Vector3.up, Fwd);
        // 喝：瓶子举到嘴边（瓶口出了画面下边），瓶底朝前上翘；真放到嘴上手就糊满画面，所以停在 20 cm
        static readonly ViewPose TonicDrink = V(.02f, -.085f, .20f, new Vector3(-.1f, -.5f, -.86f), new Vector3(-.7f, .7f, .2f));
        static readonly ViewPose NataCarry = V(.22f, -.24f, .40f, new Vector3(-.15f, .55f, .82f), Fwd);
        static readonly ViewPose KamaCarry = V(.22f, -.25f, .40f, new Vector3(-.1f, .8f, .6f), Fwd);
        // 镰刀用一次的秒数：Kama_Strike 0.467 + Kama_Strike_Rec 0.6 − 两段交叉 0.08（ExplorerHands.UseSecondsFor）；下面的关键姿势按秒写，除以它变成比例
        const float KamaUse = .9867f;
        static readonly ViewPose BokkenCarry = V(.22f, -.26f, .38f, new Vector3(-.25f, .62f, .74f), Fwd);
        // 郁子的相框（2026-12-01）：按照片中心摆，长边水平，照片正对着眼睛（上边往外仰的角度 = 眼睛往下看它的角度）。
        // 拿着：画面右下，露出上面一半（照片是糊的）；举起来看：镜头正前方略低、离眼睛 30 cm，整个相框都在画面里
        static readonly Vector3 FramePhoto = new Vector3(0f, .00595f, 0f);     // 照片中心（预制体根节点的坐标，item_grips.py）
        static readonly Vector3 FrameCarryAt = new Vector3(.10f, -.23f, .40f), FrameRaisedAt = new Vector3(0f, -.055f, .30f);
        const float FrameCarryTilt = 30f, FrameRaisedTilt = 10f;
        static readonly ViewPose FrameCarry = FrameView(FrameCarryAt, FrameCarryTilt);
        static readonly ViewPose FrameRaised = FrameView(FrameRaisedAt, FrameRaisedTilt);

        /// <summary>相框在镜头坐标里的姿势：照片中心放到 photo，长边朝右，照片朝镜头，上边往外仰 tilt 度。握点和握法从 Grips 来。</summary>
        static ViewPose FrameView(Vector3 photo, float tilt)
        {
            float t = tilt * Mathf.Deg2Rad;
            var rot = Quaternion.LookRotation(new Vector3(0f, Mathf.Cos(t), Mathf.Sin(t)), new Vector3(0f, Mathf.Sin(t), -Mathf.Cos(t)));
            var g = Grips[PhotoFrameModel];
            return new ViewPose(photo + rot * (g.point - FramePhoto), rot * g.axis, rot * g.face);
        }

        /// <summary>
        /// 拿在手上的物品（美术设定 5.2）。不在这里的（水桶、绳子、柴、包……）不拿在手上：拿法 0、2、3、7 由程序和 ExplorerVisual 的动作管。
        /// 第一人称用一次时经过的姿势（viewMotion）是 2026-11-30 新加的，还没给用户看过。
        /// </summary>
        static readonly Dictionary<string, HoldSpec> HoldSpecs = new Dictionary<string, HoldSpec>
        {
            // 拿法 1：第一人称的 view 和第三人称的探头最低点由 DetectorHold 算
            ["Item_MetalDetector"] = new HoldSpec(HoldStyle.Carry, HandsClip.None, default, default),
            // 拿法 4：举到眼前
            ["Item_BloodMirror"] = new HoldSpec(HoldStyle.HoldUp, HandsClip.HoldUp, SmallCarry,
                V(.05f, -.17f, .33f, new Vector3(0f, .97f, -.24f), new Vector3(0f, .24f, .97f))),
            ["Item_DipNeedle"] = new HoldSpec(HoldStyle.HoldUp, HandsClip.HoldUp, SmallCarry, V(.05f, -.08f, .32f, Vector3.up, Fwd)),
            ["Item_PhotoFrame"] = new HoldSpec(HoldStyle.HoldUp, HandsClip.HoldUp, FrameCarry, FrameRaised),
            // 日记、日历页、信（2026-12-03）：握点和姿势按纸的大小算（ItemArtSetup.Papers.cs，PaperHold）
            [NotebookModel] = new HoldSpec(HoldStyle.HoldUp, HandsClip.HoldUp, default, default),
            [NotebookOpenModel] = new HoldSpec(HoldStyle.HoldUp, HandsClip.HoldUp, default, default),
            ["Item_Diary_Calendar"] = new HoldSpec(HoldStyle.HoldUp, HandsClip.HoldUp, default, default),
            ["Item_Diary_Letter"] = new HoldSpec(HoldStyle.HoldUp, HandsClip.HoldUp, default, default),
            // 拿法 5：举到嘴边停一下再放回来
            ["Item_Tonic"] = new HoldSpec(HoldStyle.Drink, HandsClip.Drink, SmallCarry, default, K(.28f, TonicDrink), K(.78f, TonicDrink)),
            // 拿法 6：推向她的脸，停一下再收回来
            ["Item_Omamori"] = new HoldSpec(HoldStyle.Push, HandsClip.Push, CharmCarry, default, K(.35f, CharmPush), K(.72f, CharmPush)),
            ["Item_Ofuda"] = new HoldSpec(HoldStyle.Push, HandsClip.Push, CharmCarry, default, K(.35f, CharmPush), K(.72f, CharmPush)),
            // 拿法 8：各用各的片段（用户 2026-11-29）；第一人称：举起来 → 劈 / 勾过画面 → 收回来
            ["Item_Nata"] = new HoldSpec(HoldStyle.Melee, HandsClip.NataChop, NataCarry, default,
                K(.12f, V(.24f, -.02f, .30f, new Vector3(-.1f, .85f, -.5f), new Vector3(0f, .5f, .85f))),
                K(.30f, V(.12f, -.14f, .40f, new Vector3(-.1f, .15f, .98f), Vector3.down)),
                K(.42f, V(.04f, -.36f, .36f, new Vector3(-.15f, -.6f, .78f), new Vector3(0f, -.78f, -.6f)))),
            // 镰刀 2026-12-03 重做（用户：横着用刀尖攻击，动作要符合人体）：0.24 s 往右拉开停住 → 横扫过去不停 → 0.39 s 刀尖过画面正中
            // （打中，和 KamaChop 声音同一刻）→ 0.55 s 往左下勾回来停住 → 收回拿着的样子。第一人称的肩膀不动（没有片段、身子不转），
            // 姿势是拿模拟（Motion 的插值 + PlaceHand 的 IK + 量手腕和前臂）挑的：挥的那段手腕屈 ≤ 42°、往两边偏 ≤ 9°、前臂旋转 ≤ 45°、
            // 肘 29–117°，刀尖一路在前。拿着的样子（KamaCarry）没动。用户 2026-12-03 看图定了（“可以定”）。
            ["Item_Kama"] = new HoldSpec(HoldStyle.Melee, HandsClip.KamaHook, KamaCarry, default,
                K(.24f / KamaUse, false, new Vector3(.338f, -.204f, .225f), new Vector3(-.854f, .394f, -.341f), new Vector3(-.082f, .544f, .835f), new Vector3(.445f, -.653f, -.613f)),
                K(.33f / KamaUse, true, new Vector3(.305f, -.236f, .261f), new Vector3(-.234f, .895f, -.381f), new Vector3(-.691f, .123f, .712f), new Vector3(.594f, -.55f, -.587f)),
                K(.39f / KamaUse, true, new Vector3(.127f, -.241f, .37f), new Vector3(.055f, .962f, -.266f), new Vector3(-.876f, .175f, .45f), new Vector3(.699f, -.683f, -.215f)),
                K(.45f / KamaUse, true, new Vector3(-.136f, -.208f, .463f), new Vector3(-.16f, .96f, -.23f), new Vector3(-.592f, .093f, .801f), new Vector3(.309f, -.949f, .072f)),
                K(.55f / KamaUse, false, new Vector3(-.146f, -.218f, .232f), new Vector3(.404f, .885f, -.23f), new Vector3(-.914f, .397f, -.08f), new Vector3(.526f, -.833f, .17f)),
                K(.75f / KamaUse, true, new Vector3(.106f, -.362f, .237f), new Vector3(-.467f, .774f, -.427f), new Vector3(-.304f, .313f, .9f), new Vector3(.47f, -.668f, -.577f))),
            ["Item_Bokken"] = new HoldSpec(HoldStyle.Melee, HandsClip.BokkenSwing, BokkenCarry, default,
                K(.25f, V(.14f, .10f, .22f, new Vector3(-.1f, .5f, -.86f), new Vector3(0f, .86f, .5f))),
                K(.38f, V(.06f, -.10f, .46f, new Vector3(-.05f, .05f, 1f), Vector3.down)),
                K(.50f, V(.04f, -.34f, .40f, new Vector3(-.1f, -.55f, .83f), new Vector3(0f, -.83f, -.55f)))),
            // 拿法 9：第一人称的 view、viewRaised、viewReload 由 GunHold 算
            ["Item_Shotgun"] = new HoldSpec(HoldStyle.Gun, HandsClip.None, default, default),
        };

        /// <summary>
        /// SetupAll 里给每件物品填拿法；不拿在手上的什么都不填。预制体在单独的预览场景里打开（不碰打开着的场景），
        /// 摆在原点、不转，算完关掉、不保存。
        /// </summary>
        static void FillHold(ItemArtCatalog.Entry e)
        {
            if (e.prefab == null || !HoldSpecs.TryGetValue(e.id, out var spec)) return;
            var go = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(e.prefab));
            var root = go.transform;
            try
            {
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var g = Grips.TryGetValue(e.id, out var known) ? known : FlatGrip(root);
                e.hold = spec.style;
                e.grip = g;
                e.useClip = spec.clip;
                e.view = spec.view;
                e.viewRaised = spec.raised;
                e.viewMotion = (ViewKey[])spec.motion.Clone();
                e.viewReload = default;
                e.tip = Vector3.zero;
                if (spec.style == HoldStyle.Carry) DetectorHold(e, root, g);
                else if (spec.style == HoldStyle.Gun) GunHold(e, root, g);
                else if (PaperFlip.TryGetValue(e.id, out bool flip)) PaperHold(e, root, flip);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(go);
            }
        }

        /// <summary>
        /// 扁的东西（符纸）：捏住近手那头的中间（离那头 18%），握柄顺着长边、朝另一头，指节朝纸的正面（躺着时朝上的那面），
        /// 和御守一样：推出去时正面朝着她。
        /// </summary>
        static Grip FlatGrip(Transform root)
        {
            var pts = root.GetComponentsInChildren<MeshFilter>().SelectMany(f => WorldVerts(f.transform)).ToArray();
            var b = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            var axis = b.size.z >= b.size.x ? Vector3.forward : Vector3.right;
            float len = Vector3.Dot(b.size, axis);
            return new Grip(root.InverseTransformPoint(b.center - axis * (len * .32f)), axis, Vector3.up, .004f, 1.2f);
        }

        /// <summary>探测仪：第一人称和审核图 f01 一样（镜头在原点平视）；第三人称贴地扫用的探头最低点（往前斜 45° 拿着时）。</summary>
        static void DetectorHold(ItemArtCatalog.Entry e, Transform item, Grip g)
        {
            var at = new Vector3(.25f, -.22f, .46f);
            DetectorView(item, g, Vector3.zero, at, -17f, 20f);
            e.view = new ViewPose(at, item.TransformDirection(g.axis), item.TransformDirection(g.face));
            var q = Quaternion.AngleAxis(45f, Vector3.right);
            Hold(item, g, Vector3.zero, q * Vector3.up, q * Vector3.forward);
            var low = item.GetComponentsInChildren<MeshFilter>().SelectMany(f => WorldVerts(f.transform)).OrderBy(p => p.y).First();
            e.tip = item.InverseTransformPoint(low);
        }

        /// <summary>猎枪：第一人称端着、抵肩、装弹，和审核图 f09 一样（镜头在原点平视）。</summary>
        static void GunHold(ItemArtCatalog.Entry e, Transform root, Grip g)
        {
            var gun = new Gun(root);
            ViewPose Read(Quaternion cam)
            {
                var inv = Quaternion.Inverse(cam);
                return new ViewPose(inv * root.TransformPoint(g.point), inv * root.TransformDirection(g.axis), inv * root.TransformDirection(g.face));
            }
            // 端着：枪托夹在右肩窝下面，枪管从画面右下斜着伸向中间偏下
            gun.Place(GunBreech, new Vector3(.14f, -.16f, .32f), new Vector3(-.2f, -.03f, 1f).normalized, Vector3.up);
            e.view = Read(Quaternion.identity);
            // 抵肩：弹膛在右眼前下方，枪管指向前方 0.91 m、低 6 cm
            var breech = new Vector3(.035f, -.085f, .25f);
            gun.Place(GunBreech, breech, (new Vector3(0f, -.06f, .91f) - breech).normalized, Vector3.up);
            e.viewRaised = Read(Quaternion.identity);
            // 装弹：审核图是低头 40° 看着装的；游戏里镜头不跟着低头，枪摆到画面里同一个地方
            gun.Place(GunBreech, new Vector3(.05f, -.55f, .38f), new Vector3(-.1f, -.75f, .65f).normalized, Vector3.up);
            e.viewReload = Read(Quaternion.AngleAxis(40f, Vector3.right));
        }

        static Vector3 Fist(Grip g) => ExplorerHands.Fist(g.radius);

        /// <summary>握点要的手的朝向（+Z 指节、+Y 手背），在给出 axis / face 的那个坐标里。</summary>
        static Quaternion Frame(Vector3 axis, Vector3 face, bool left) => ExplorerHands.Frame(axis, face, left);

        static Quaternion HandGrip(ExplorerVisual v, bool left) =>
            new SerializedObject(v).FindProperty(left ? "leftGrip" : "rightGrip").quaternionValue;

        /// <summary>物品放进动作（或 PlaceHand）留下的那只手里。</summary>
        static void PutInHand(ExplorerVisual v, Transform item, Grip g, bool left)
        {
            var hand = left ? v.LeftHand : v.RightHand;
            var frame = hand.rotation * HandGrip(v, left);
            var rot = frame * Quaternion.Inverse(Frame(g.axis, g.face, left));
            item.SetPositionAndRotation(hand.position + frame * Fist(g) - rot * g.point, rot);
            ExplorerHands.Fingers(v, left, g, item);
        }

        /// <summary>手用 IK 握到已经摆好的物品上。</summary>
        static void HandOnto(ExplorerVisual v, Transform item, Grip g, bool left, Vector3 elbow)
        {
            var frame = item.rotation * Frame(g.axis, g.face, left);
            v.PlaceHand(left, item.TransformPoint(g.point) - frame * Fist(g), frame, elbow);
            ExplorerHands.Fingers(v, left, g, item);
        }

        /// <summary>摆物品：握点在 at，握柄朝 axis（拇指那头），指节那边朝 face。</summary>
        static void Hold(Transform item, Grip g, Vector3 at, Vector3 axis, Vector3 face)
        {
            var rot = Frame(axis, face, false) * Quaternion.Inverse(Frame(g.axis, g.face, false));
            item.SetPositionAndRotation(at - rot * g.point, rot);
        }

        /// <summary>探测仪：握点在 at，往 fwd 那边低下去，直到探头离地 clear。</summary>
        static void DetectorDown(Transform item, Grip g, Vector3 at, Vector3 fwd, float clear)
        {
            var side = Vector3.Cross(Vector3.up, fwd).normalized;
            float best = 45f, err = float.MaxValue;
            for (float a = 5f; a <= 85f; a += 1f)
            {
                var q = Quaternion.AngleAxis(a, side);
                Hold(item, g, at, q * Vector3.up, q * fwd);
                float e = Mathf.Abs(item.GetComponentsInChildren<Renderer>().Min(r => r.bounds.min.y) - clear);
                if (e < err)
                {
                    err = e;
                    best = a;
                }
            }
            var b = Quaternion.AngleAxis(best, side);
            Hold(item, g, at, b * Vector3.up, b * fwd);
        }

        /// <summary>
        /// 探测仪在第一人称（跟着镜头，镜头朝 +Z 平视）：握点在 at，往 yaw 那边偏，往下压到探头最远那头在视线下面 below 度。
        /// </summary>
        static void DetectorView(Transform item, Grip g, Vector3 eye, Vector3 at, float yaw, float below)
        {
            var tip = item.GetComponentsInChildren<MeshFilter>().SelectMany(f => WorldVerts(f.transform))
                .Select(p => item.InverseTransformPoint(p)).OrderByDescending(p => (p - g.point).sqrMagnitude).First();
            float best = 0f, err = float.MaxValue;
            for (float a = -30f; a <= 70f; a += 1f)
            {
                var q = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(a, Vector3.right);
                Hold(item, g, at, q * Vector3.up, q * Vector3.forward);
                var d = item.TransformPoint(tip) - eye;
                float e = Mathf.Abs(Mathf.Atan2(-d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg - below);
                if (e < err)
                {
                    err = e;
                    best = a;
                }
            }
            var b = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(best, Vector3.right);
            Hold(item, g, at, b * Vector3.up, b * Vector3.forward);
        }

        // ------------------------------------------------------------------ 猎枪：枪管转，前托跟着转

        sealed class Gun
        {
            public readonly Transform root, barrels;
            public readonly Transform[] shells;   // 下管、上管
            public readonly ShotgunVisual vis;
            readonly Vector3 fPoint, fAxis, fFace, bore, up;   // 在枪管自己的坐标里

            public Gun(Transform root)
            {
                this.root = root;
                vis = root.GetComponent<ShotgunVisual>();
                barrels = Part(root.gameObject, "Barrels");
                shells = new[] { Part(root.gameObject, "Shell_Lower"), Part(root.gameObject, "Shell_Upper") };
                vis.Snap(false, 2, false);
                fPoint = barrels.InverseTransformPoint(root.TransformPoint(ShotgunForend.point));
                fAxis = barrels.InverseTransformDirection(root.TransformDirection(ShotgunForend.axis));
                fFace = barrels.InverseTransformDirection(root.TransformDirection(ShotgunForend.face));
                bore = barrels.InverseTransformDirection(root.TransformDirection(GunBore));
                up = barrels.InverseTransformDirection(root.TransformDirection(GunUp));
            }

            public Grip Forend => new Grip(root.InverseTransformPoint(barrels.TransformPoint(fPoint)),
                root.InverseTransformDirection(barrels.TransformDirection(fAxis)),
                root.InverseTransformDirection(barrels.TransformDirection(fFace)), ShotgunForend.radius, ShotgunForend.curl);
            public Vector3 BoreNow => barrels.TransformDirection(bore);
            public Vector3 UpNow => barrels.TransformDirection(up);

            /// <summary>枪身上的 itemPoint 放到 at，枪口朝 boreDir，枪的上面朝 upDir。</summary>
            public void Place(Vector3 itemPoint, Vector3 at, Vector3 boreDir, Vector3 upDir)
            {
                var rot = Quaternion.LookRotation(boreDir, upDir) * Quaternion.Inverse(Quaternion.LookRotation(GunBore, GunUp));
                root.SetPositionAndRotation(at - rot * itemPoint, rot);
            }

            /// <summary>两只手：右手握把，左手托前托。</summary>
            public void Hands(ExplorerVisual v, Vector3 rightElbow, Vector3 leftElbow)
            {
                HandOnto(v, root, Grips["Item_Shotgun"], false, rightElbow);
                HandOnto(v, root, Forend, true, leftElbow);
            }

            /// <summary>
            /// 左手往弹膛里塞第 shell 发（0 下管、1 上管；先 Snap 成掰开、那一发已经显示）：那一发拉出来一截，
            /// 手背朝上、手指顺着枪管，捏着它的底火那头往里推。
            /// </summary>
            public void Loading(ExplorerVisual v, int shell, Vector3 elbow)
            {
                var b = BoreNow;
                var u = UpNow;
                var s = shells[shell];
                s.position -= b * .035f;
                var c = Center(s);
                var rim = c + b * (WorldVerts(s).Min(p => Vector3.Dot(p, b)) - Vector3.Dot(c, b));
                var frame = Quaternion.LookRotation(b, u);
                v.PlaceHand(true, rim - frame * new Vector3(0f, -.03f, .08f), frame, elbow);
                v.GripHand(true, .7f, .8f);
            }
        }

        // ------------------------------------------------------------------ 审核图

        const string HoldDir = "Assets/_Art/Source~/Items/review_hold";
        const int TW = 300, TH = 380, WW = 400, WH = 340, FW = 480, FH = 270;   // 竖图、长东西的横图、第一人称

        sealed class Row
        {
            public string group, title;
            public readonly List<(string file, string caption)> tiles = new List<(string file, string caption)>();
        }

        static readonly MethodInfo ExplorerAwake = typeof(ExplorerVisual).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);

        static ExplorerVisual Actor(string name)
        {
            var v = ExplorerVisual.Spawn(name, null);
            v.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // 脸朝 +Z，右手在 +X
            ExplorerAwake?.Invoke(v, null);   // 编辑器里 Awake 不会自己跑；GripHand 要它找到的手指
            return v;
        }

        static void Sample(ExplorerVisual v, AnimationClip clip, float t)
        {
            if (!AnimationMode.InAnimationMode()) AnimationMode.StartAnimationMode();
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(v.gameObject, clip, Mathf.Clamp(t, 0f, clip.length));
            AnimationMode.EndSampling();
        }

        /// <summary>
        /// 左右镜像当前的姿势（Humanoid 肌肉：左右对调，躯干、脖子、头、下巴的“左右”反号；身体按根节点的 YZ 面翻过去）。
        /// 动作包里举火把、吃喝、施法、伸手这几个是左手做的，物品在右手（5.2 第 1 条）；游戏里是控制器那个状态勾 Mirror，效果一样。
        /// </summary>
        static void MirrorPose(ExplorerVisual v)
        {
            using (var h = new HumanPoseHandler(v.Animator.avatar, v.transform))
            {
                var pose = new HumanPose();
                h.GetHumanPose(ref pose);
                var names = HumanTrait.MuscleName;
                var m = (float[])pose.muscles.Clone();
                for (int i = 0; i < m.Length; i++)
                {
                    string n = names[i];
                    if (n.StartsWith("Left ") || n.StartsWith("Right "))
                    {
                        int j = Array.IndexOf(names, n.StartsWith("Left ") ? "Right " + n.Substring(5) : "Left " + n.Substring(6));
                        if (j >= 0) m[i] = pose.muscles[j];
                    }
                    else if (n.Contains("Left-Right")) m[i] = -pose.muscles[i];
                }
                pose.muscles = m;
                pose.bodyPosition = new Vector3(-pose.bodyPosition.x, pose.bodyPosition.y, pose.bodyPosition.z);
                var q = pose.bodyRotation;
                pose.bodyRotation = new Quaternion(q.x, -q.y, -q.z, q.w);
                h.SetHumanPose(ref pose);
            }
        }

        static Transform Prop(string model)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{model}.prefab");
            if (prefab == null) throw new InvalidOperationException("缺少预制体 " + model + "（先跑 SetupAll）");
            var t = ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).transform;
            t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            return t;
        }

        static AnimationClip Take(string lib, string take)
        {
            var c = ExplorerAnimSetup.Clips(lib).FirstOrDefault(x => ExplorerAnimSetup.TakeOf(x) == take);
            if (c == null) throw new InvalidOperationException($"{lib} 里没有动作 {take}");
            return c;
        }

        static string Sec(float t) => t.ToString("0.00", CultureInfo.InvariantCulture) + " s";

        /// <summary>批处理：配材质、预制体、目录，拍状态图，再拍拿法审核图。</summary>
        public static void SetupReviewAndHolds()
        {
            SetupAndReview();
            ReviewHolds();
        }

        [MenuItem("Hako/Art/物品：拿法和动作的审核图", priority = 62)]
        public static void ReviewHolds() => ReviewHolds(true, true);

        /// <summary>批处理：只重拍第一人称（不用动作包，几分钟就完）。</summary>
        public static void ReviewHoldsFirstPerson() => ReviewHolds(false, true);

        /// <summary>
        /// 第三人称的图块以 t 开头、行写进 holds_third.json；第一人称以 f 开头、写进 holds_first.json。只拍一边时另一边的图留着。
        /// </summary>
        static void ReviewHolds(bool third, bool first)
        {
            Directory.CreateDirectory(HoldDir);
            foreach (var f in Directory.GetFiles(HoldDir, "*.png"))
            {
                char c = Path.GetFileName(f)[0];
                if (third && c == 't' || first && c == 'f') File.Delete(f);
            }
            var thirdRows = new List<Row>();
            var firstRows = new List<Row>();
            if (third) ExplorerAnimSetup.BringSources();
            try
            {
                var (cam, key) = ExplorerSetup.Stage();
                // 金属和血银镜的镜面照的是环境：和别的物品审核图一样给它们一间灰色的“屋子”（探针 + 默认反射）
                var studio = StudioCube();
                var probe = new GameObject("StudioReflection").AddComponent<ReflectionProbe>();
                probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
                probe.customBakedTexture = studio;
                probe.size = Vector3.one * 20f;
                RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = studio;
                RenderSettings.reflectionIntensity = 1f;
                if (third) ThirdPerson(cam, key, thirdRows);
                if (first) FirstPerson(cam, key, firstRows);
            }
            finally
            {
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                if (third) ExplorerAnimSetup.DropSources();
            }
            if (third) WriteRows($"{HoldDir}/holds_third.json", thirdRows);
            if (first) WriteRows($"{HoldDir}/holds_first.json", firstRows);
            var all = thirdRows.Concat(firstRows).ToList();
            Debug.Log($"[Hako Items] 拿法审核图 {all.Count} 行、{all.Sum(r => r.tiles.Count)} 张在 {HoldDir}");
        }

        static void WriteRows(string file, List<Row> rows)
        {
            var sb = new StringBuilder("[\n");
            for (int r = 0; r < rows.Count; r++)
            {
                sb.Append($"  {{\"group\": \"{rows[r].group}\", \"title\": \"{rows[r].title}\", \"tiles\": [");
                sb.Append(string.Join(", ", rows[r].tiles.Select(t => $"{{\"file\": \"{t.file}.png\", \"caption\": \"{t.caption}\"}}")));
                sb.Append(r + 1 < rows.Count ? "]},\n" : "]}\n");
            }
            sb.Append("]\n");
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        }

        static void Shot(Camera cam, Light key, Row row, string file, string caption, Vector3 from, Vector3 at, float fov, int w, int h)
        {
            cam.fieldOfView = fov;
            // 画两次，留第二次：批处理里血银镜的镜面头一次画出来是品红的，第二次起就对了（2026-11-29 排查过：和反射、灯、HDR 都无关）
            for (int pass = 0; pass < 2; pass++)
                ExplorerSetup.Shoot(cam, key, from, Quaternion.LookRotation(at - from), $"{HoldDir}/{file}.png", w, h);
            row.tiles.Add((file, caption));
        }

        // ------------------------------------------------------------------ 第三人称：别人看到的

        static void ThirdPerson(Camera cam, Light key, List<Row> rows)
        {
            var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(ExplorerAnimSetup.ClipPath("Idle"));
            Vector3 infoFrom = new Vector3(1.05f, 1.5f, 2.2f), infoAt = new Vector3(.05f, 1.22f, .1f);
            Vector3 meleeFrom = new Vector3(1.35f, 1.45f, 2.9f), meleeAt = new Vector3(0f, 1.05f, 0f);
            Vector3 gunFrom = new Vector3(2.3f, 1.45f, 1.55f), gunAt = new Vector3(.05f, 1.2f, .5f);   // 侧前方，枪不缩短

            // 拿法 1：探测仪，站着，右手 IK，探头贴地左右扫
            {
                var row = new Row { group = "third", title = "拿法 1 拿着：金属探测仪（大輔）— 站着的动作，右手用 IK 握着，探头离地 4 cm 左右扫（程序动）" };
                var g = Grips["Item_MetalDetector"];
                float[] yaws = { -22f, 0f, 22f };
                for (int i = 0; i < yaws.Length; i++)
                {
                    var v = Actor("Daisuke");
                    Sample(v, idle, 0f);
                    var item = Prop("Item_MetalDetector");
                    var turn = Quaternion.AngleAxis(yaws[i], Vector3.up);
                    var shoulder = v.RightHand.parent.parent.position;
                    DetectorDown(item, g, shoulder + turn * new Vector3(.03f, -.46f, .30f), turn * Vector3.forward, .04f);
                    HandOnto(v, item, g, false, new Vector3(1f, -1f, -.4f));
                    Shot(cam, key,row, $"t01_detector_{i}", i == 1 ? "正前方" : yaws[i] < 0 ? "扫到左边 22°" : "扫到右边 22°",
                        new Vector3(2.45f, 1.25f, 1.45f), new Vector3(.1f, .8f, .55f), 44f, WW, WH);
                    Object.DestroyImmediate(item.gameObject);
                    Object.DestroyImmediate(v.gameObject);
                }
                rows.Add(row);
            }

            // 拿法 4、5、6：物品跟着片段里的右手。这几个片段动作包里是左手做的，镜像成右手
            var torch = Take("UAL1", "Idle_Torch_Loop");
            ClipRow(cam, key, rows, "t04_mirror", "拿法 4 举到眼前：血银镜（由香）— Idle_Torch_Loop（镜像成右手）", "Yuka", "Item_BloodMirror",
                Loop(torch, 3), infoFrom, infoAt, 32f, true, t => t.GetComponent<BloodMirrorVisual>().Snap(BloodMirrorVisual.Range.Mid));
            ClipRow(cam, key, rows, "t04_dip", "拿法 4 举到眼前：伏角计（直樹）— Idle_Torch_Loop（镜像成右手）", "Naoki", "Item_DipNeedle",
                Loop(torch, 3), infoFrom, infoAt, 32f, true, t => t.GetComponent<DipNeedleVisual>().Snap(1));
            ClipRow(cam, key, rows, "t04_frame", "拿法 4 举在胸口前：郁子的相框（健太）— Idle_Torch_Loop（镜像成右手；别人看到的是背面）", "Kenta",
                PhotoFrameModel, Loop(torch, 3), infoFrom, infoAt, 32f, true);
            ClipRow(cam, key, rows, "t05_tonic", "拿法 5 往嘴边：提神药（美穂）— Consume（镜像成右手）", "Miho", "Item_Tonic",
                Once(Take("UAL2", "Consume"), 5), infoFrom, infoAt, 32f, true);
            ClipRow(cam, key, rows, "t06_spell", "拿法 6 推向她：御守（健太）— 候选 A：Spell_Simple_Shoot（镜像成右手）", "Kenta", "Item_Omamori",
                Once(Take("UAL1", "Spell_Simple_Shoot"), 5), infoFrom, infoAt, 32f, true);
            ClipRow(cam, key, rows, "t06_interact", "拿法 6 推向她：御守（健太）— 候选 B：Interact（镜像成右手，游戏里快放）", "Kenta", "Item_Omamori",
                Once(Take("UAL1", "Interact"), 5), infoFrom, infoAt, 32f, true);

            // 拿法 8：近战（这几个片段本来就是右手）
            ClipRow(cam, key, rows, "t08_nata", "拿法 8 近战：柴刀（大輔）— Sword_Regular_A 接 Sword_Regular_A_Rec", "Daisuke", "Item_Nata",
                Pair(Take("UAL2", "Sword_Regular_A"), Take("UAL2", "Sword_Regular_A_Rec")), meleeFrom, meleeAt, 38f, false);
            ClipRow(cam, key, rows, "t08_kama", "拿法 8 近战：镰刀（美穂）— Kama_Strike 接 Kama_Strike_Rec（横挥，刀尖在前，打中后往回一勾）", "Miho", "Item_Kama",
                Pair(Take("Kama", "Kama_Strike"), Take("Kama", "Kama_Strike_Rec")), meleeFrom, meleeAt, 38f, false);
            ClipRow(cam, key, rows, "t08_bokken", "拿法 8 近战：木刀（健太）— Sword_Attack", "Kenta", "Item_Bokken",
                Once(Take("UAL1", "Sword_Attack"), 5), meleeFrom, meleeAt, 38f, false);

            // 拿法 9：猎枪，枪按身体摆，两只手用 IK 握上去
            GunRows(cam, key, rows, gunFrom, gunAt);
        }

        static (AnimationClip clip, float t, string caption)[] Loop(AnimationClip c, int n) =>
            Enumerable.Range(0, n).Select(i => (c, c.length * i / n, Sec(c.length * i / n))).ToArray();

        static (AnimationClip clip, float t, string caption)[] Once(AnimationClip c, int n) =>
            Enumerable.Range(0, n).Select(i => (c, c.length * i / (n - 1), Sec(c.length * i / (n - 1)) + " / " + Sec(c.length))).ToArray();

        static (AnimationClip clip, float t, string caption)[] Pair(AnimationClip a, AnimationClip rec) => new[]
        {
            (a, 0f, "挥：0"), (a, a.length * .5f, "挥：" + Sec(a.length * .5f)), (a, a.length, "挥：" + Sec(a.length)),
            (rec, rec.length * .5f, "收：" + Sec(rec.length * .5f)), (rec, rec.length, "收：" + Sec(rec.length)),
        };

        static void ClipRow(Camera cam, Light key, List<Row> rows, string id, string title, string actor, string model,
            (AnimationClip clip, float t, string caption)[] frames, Vector3 from, Vector3 at, float fov, bool mirror,
            Action<Transform> state = null)
        {
            var row = new Row { group = "third", title = title };
            var g = Grips[model];
            for (int i = 0; i < frames.Length; i++)
            {
                var v = Actor(actor);
                Sample(v, frames[i].clip, frames[i].t);
                if (mirror) MirrorPose(v);
                var item = Prop(model);
                state?.Invoke(item);
                PutInHand(v, item, g, false);
                Shot(cam, key, row, $"{id}_{i}", frames[i].caption, from, at, fov, TW, TH);
                Object.DestroyImmediate(item.gameObject);
                Object.DestroyImmediate(v.gameObject);
            }
            rows.Add(row);
        }

        static void GunRows(Camera cam, Light key, List<Row> rows, Vector3 from, Vector3 at)
        {
            const string who = "Naoki";
            // 身体的坐标：右肩、朝前、朝右（片段里人会转一点身，枪跟着眼睛看的方向）
            void Body(ExplorerVisual v, out Vector3 shoulder, out Vector3 fwd, out Vector3 right)
            {
                shoulder = v.RightHand.parent.parent.position;
                fwd = Vector3.ProjectOnPlane(v.Eyes.forward, Vector3.up).normalized;
                right = Vector3.Cross(Vector3.up, fwd);
            }

            // 抵肩瞄准：枪托在右肩窝，枪管指向眼睛前方 3 m、低 6 cm 的地方；pitch 往上为正，kick 是开枪时往上跳的角度
            void Aim(ExplorerVisual v, Gun gun, float pitch, float kick)
            {
                Body(v, out var shoulder, out var fwd, out var right);
                var aim = Quaternion.AngleAxis(-pitch, right) * fwd;
                var butt = shoulder - right * .05f + fwd * .06f - Vector3.up * .03f;
                var bore = (v.Eyes.position + aim * 3f - Vector3.up * .06f - butt).normalized;
                bore = Quaternion.AngleAxis(-kick, Vector3.Cross(Vector3.up, bore).normalized) * bore;
                gun.Place(GunButt, butt, bore, Vector3.up);
                gun.Hands(v, right - Vector3.up - fwd * .3f, -right * .4f - Vector3.up);
            }

            Gun Spawn(ExplorerVisual v, AnimationClip clip, float t)
            {
                Sample(v, clip, t);
                return new Gun(Prop("Item_Shotgun"));
            }

            void Done(ExplorerVisual v, Gun gun)
            {
                Object.DestroyImmediate(gun.root.gameObject);
                Object.DestroyImmediate(v.gameObject);
            }

            // 端着：枪口朝前下 35°，枪托夹在腋下前面
            {
                var row = new Row { group = "third", title = "拿法 9 猎枪：端着（直樹）— Pistol_Idle_Loop 的身体，两只手用 IK 握在枪上" };
                var clip = Take("UAL1", "Pistol_Idle_Loop");
                for (int i = 0; i < 3; i++)
                {
                    var v = Actor(who);
                    var gun = Spawn(v, clip, clip.length * i / 3f);
                    Body(v, out var shoulder, out var fwd, out var right);
                    var bore = Quaternion.AngleAxis(35f, right) * fwd;
                    gun.Place(GunButt, shoulder + fwd * .10f - Vector3.up * .12f - right * .02f, bore, Vector3.up);
                    gun.Hands(v, right - Vector3.up, -right * .4f - Vector3.up);
                    Shot(cam, key,row, $"t09_ready_{i}", Sec(clip.length * i / 3f), from, at, 36f, WW, WH);
                    Done(v, gun);
                }
                rows.Add(row);
            }

            // 瞄准：往上、平、往下
            {
                var row = new Row { group = "third", title = "拿法 9 猎枪：瞄准（直樹）— Pistol_Aim_Up / Neutral / Down 的身体，枪抵肩，两只手 IK" };
                (string take, float pitch, string cap)[] aims = { ("Pistol_Aim_Up", 25f, "往上 25°"), ("Pistol_Aim_Neutral", 0f, "平"), ("Pistol_Aim_Down", -25f, "往下 25°") };
                for (int i = 0; i < aims.Length; i++)
                {
                    var v = Actor(who);
                    var gun = Spawn(v, Take("UAL1", aims[i].take), 0f);
                    Aim(v, gun, aims[i].pitch, 0f);
                    Shot(cam, key,row, $"t09_aim_{i}", aims[i].cap, from, at, 36f, WW, WH);
                    Done(v, gun);
                }
                rows.Add(row);
            }

            // 开枪：枪口往上跳再落回来
            {
                var row = new Row { group = "third", title = "拿法 9 猎枪：开枪（直樹）— Pistol_Shoot 的身体，枪口往上跳 10° 再落回（程序动）" };
                var clip = Take("UAL1", "Pistol_Shoot");
                (float t, float kick)[] shots = { (0f, 0f), (.07f, 10f), (.16f, 5f), (.40f, 1f) };
                for (int i = 0; i < shots.Length; i++)
                {
                    var v = Actor(who);
                    var gun = Spawn(v, clip, shots[i].t);
                    Aim(v, gun, 0f, shots[i].kick);
                    Shot(cam, key,row, $"t09_shoot_{i}", $"{Sec(shots[i].t)}，跳 {shots[i].kick:0}°", from, at, 36f, WW, WH);
                    Done(v, gun);
                }
                rows.Add(row);
            }

            // 装弹：站着，枪口朝前下，掰开 → 塞两发 → 合上
            {
                var row = new Row { group = "third", title = "拿法 9 猎枪：装弹（直樹）— Pistol_Reload 的身体；掰开、塞两发、合上是枪自己动 + 左手 IK" };
                var clip = Take("UAL1", "Pistol_Reload");
                (bool open, int loaded, int shell, string cap)[] steps =
                {
                    (false, 2, -1, "合着"), (true, 0, -1, "掰开"), (true, 1, 0, "塞第一发"), (true, 2, 1, "塞第二发"), (false, 2, -1, "合上"),
                };
                for (int i = 0; i < steps.Length; i++)
                {
                    var v = Actor(who);
                    float t = clip.length * i / (steps.Length - 1);
                    var gun = Spawn(v, clip, t);
                    Body(v, out var shoulder, out var fwd, out var right);
                    var bore = Quaternion.AngleAxis(-15f, Vector3.up) * Quaternion.AngleAxis(48f, right) * fwd;
                    gun.Place(GunBreech, shoulder + fwd * .34f - Vector3.up * .28f - right * .14f, bore, Vector3.up);
                    gun.vis.Snap(steps[i].open, steps[i].loaded, false);
                    HandOnto(v, gun.root, Grips["Item_Shotgun"], false, right - Vector3.up);
                    if (steps[i].shell >= 0) gun.Loading(v, steps[i].shell, -right * .3f - Vector3.up);
                    else HandOnto(v, gun.root, gun.Forend, true, -right * .4f - Vector3.up);
                    Shot(cam, key,row, $"t09_reload_{i}", $"{steps[i].cap}（{Sec(t)}）", from, at, 36f, WW, WH);
                    Done(v, gun);
                }
                rows.Add(row);
            }
        }

        // ------------------------------------------------------------------ 第一人称：自己看到的

        static void FirstPerson(Camera cam, Light key, List<Row> rows)
        {
            var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(ExplorerAnimSetup.ClipPath("Idle"));

            // 镜头在眼睛，平视；at / axis / face 都在镜头的坐标里（x 右、y 上、z 前，米）
            ExplorerVisual Me(string who, out Vector3 eye)
            {
                var v = Actor(who);
                Sample(v, idle, 0f);
                v.SetFirstPerson(true, false);
                eye = new Vector3(0f, ExplorerVisual.CameraHeight, v.Eyes.position.z);
                return v;
            }

            void Shoot(Row row, string file, string caption, Vector3 eye, float down = 0f) =>
                Shot(cam, key,row, file, caption, eye, eye + Quaternion.AngleAxis(down, Vector3.right) * Vector3.forward, 60f, FW, FH);

            void One(Row row, string file, string caption, string who, string model, Vector3 at, Vector3 axis, Vector3 face,
                Action<Transform> state = null)
            {
                var v = Me(who, out var eye);
                var item = Prop(model);
                state?.Invoke(item);
                var g = Grips[model];
                Hold(item, g, eye + at, axis, face);
                HandOnto(v, item, g, false, new Vector3(1f, -1f, -.5f));
                Shoot(row, file, caption, eye);
                Object.DestroyImmediate(item.gameObject);
                Object.DestroyImmediate(v.gameObject);
            }

            var info = new Row { group = "first", title = "第一人称 拿法 1、4：探测仪、血银镜、伏角计、郁子的相框（平视；右手 IK，不用片段；左手垂在画面外）" };
            for (int i = 0; i < 2; i++)
            {
                var v = Me("Daisuke", out var eye);
                var item = Prop("Item_MetalDetector");
                var g = Grips["Item_MetalDetector"];
                DetectorView(item, g, eye, eye + new Vector3(.25f, -.22f, .46f), i == 0 ? -17f : -37f, 20f);
                HandOnto(v, item, g, false, new Vector3(1f, -1f, -.5f));
                Shoot(info, $"f01_detector_{i}", i == 0 ? "探测仪：拿着（跟着镜头，探头在画面下方）" : "探测仪：往左扫", eye);
                Object.DestroyImmediate(item.gameObject);
                Object.DestroyImmediate(v.gameObject);
            }
            One(info, "f04_mirror", "血银镜：举到眼前（中：一半是血）", "Yuka", "Item_BloodMirror",
                new Vector3(.05f, -.17f, .33f), new Vector3(0f, .97f, -.24f), new Vector3(0f, .24f, .97f),
                t => t.GetComponent<BloodMirrorVisual>().Snap(BloodMirrorVisual.Range.Mid));
            One(info, "f04_dip", "伏角计：举到眼前（她在楼上，针往上翘）", "Naoki", "Item_DipNeedle",
                new Vector3(.05f, -.08f, .32f), Vector3.up, Vector3.forward, t => t.GetComponent<DipNeedleVisual>().Snap(1));
            One(info, "f04_frame_0", "郁子的相框：拿着（糊掉的旧照片）", "Kenta", PhotoFrameModel, FrameCarry.at, FrameCarry.axis, FrameCarry.face);
            One(info, "f04_frame_1", "郁子的相框：举起来看（照片里是茶箪笥）", "Kenta", PhotoFrameModel, FrameRaised.at, FrameRaised.axis,
                FrameRaised.face, t => t.GetComponent<PhotoFrameVisual>().Snap("ChaTansu"));
            rows.Add(info);

            var use = new Row { group = "first", title = "第一人称 拿法 5、6：提神药、御守" };
            One(use, "f05_tonic_0", "提神药：拿着", "Miho", "Item_Tonic", new Vector3(.17f, -.19f, .40f), Vector3.up, Vector3.forward);
            // 喝：瓶子举到嘴边（瓶口出了画面下边），瓶底朝前上翘；手背朝右上，手腕在瓶子右边，前臂往右下出画面。
            // 真放到嘴上（离眼睛 10 cm）手就糊满整个画面，所以停在 20 cm
            One(use, "f05_tonic_1", "提神药：喝（举到嘴边，瓶底朝前上翘）", "Miho", "Item_Tonic",
                new Vector3(.02f, -.085f, .20f), new Vector3(-.1f, -.5f, -.86f), new Vector3(-.7f, .7f, .2f));
            One(use, "f06_omamori_0", "御守：拿着", "Kenta", "Item_Omamori", new Vector3(.15f, -.18f, .40f), Vector3.up, Vector3.forward);
            One(use, "f06_omamori_1", "御守：推向她的脸", "Kenta", "Item_Omamori", new Vector3(.06f, -.10f, .46f), Vector3.up, Vector3.forward);
            rows.Add(use);

            var melee = new Row { group = "first", title = "第一人称 拿法 8：近战（拿着；挥的时候武器划过画面，程序动）" };
            One(melee, "f08_nata_0", "柴刀：拿着", "Daisuke", "Item_Nata", new Vector3(.22f, -.24f, .40f), new Vector3(-.15f, .55f, .82f), Vector3.forward);
            One(melee, "f08_nata_1", "柴刀：劈到一半（刃朝下）", "Daisuke", "Item_Nata", new Vector3(.12f, -.14f, .40f), new Vector3(-.1f, .15f, .98f), Vector3.down);
            One(melee, "f08_kama", "镰刀：拿着", "Miho", "Item_Kama", new Vector3(.22f, -.25f, .40f), new Vector3(-.1f, .8f, .6f), Vector3.forward);
            One(melee, "f08_bokken", "木刀：拿着", "Kenta", "Item_Bokken", new Vector3(.22f, -.26f, .38f), new Vector3(-.25f, .62f, .74f), Vector3.forward);
            rows.Add(melee);

            var gunRow = new Row { group = "first", title = "第一人称 拿法 9：猎枪（两只手；开枪时整把枪往上跳，程序动）" };
            for (int i = 0; i < 3; i++)
            {
                var v = Me("Naoki", out var eye);
                var gun = new Gun(Prop("Item_Shotgun"));
                var elbowR = new Vector3(1f, -1f, -.3f);
                if (i == 0)
                {
                    // 端着：枪托夹在右肩窝下面，枪管从画面右下斜着伸向中间偏下，左手托着前托在画面里
                    gun.Place(GunBreech, eye + new Vector3(.14f, -.16f, .32f), new Vector3(-.2f, -.03f, 1f).normalized, Vector3.up);
                    gun.Hands(v, elbowR, new Vector3(-.4f, -1f, 0f));
                    Shoot(gunRow, "f09_gun_0", "猎枪：端着", eye);
                }
                else if (i == 1)
                {
                    var breech = eye + new Vector3(.035f, -.085f, .25f);
                    gun.Place(GunBreech, breech, (eye + new Vector3(0f, -.06f, .91f) - breech).normalized, Vector3.up);
                    gun.Hands(v, elbowR, new Vector3(-.4f, -1f, 0f));
                    Shoot(gunRow, "f09_gun_1", "猎枪：抵肩瞄准", eye);
                }
                else
                {
                    // 低头看着装弹：枪托夹在右臂下面，枪口朝前下
                    gun.Place(GunBreech, eye + new Vector3(.05f, -.55f, .38f), new Vector3(-.1f, -.75f, .65f).normalized, Vector3.up);
                    gun.vis.Snap(true, 2, false);
                    HandOnto(v, gun.root, Grips["Item_Shotgun"], false, elbowR);
                    gun.Loading(v, 1, new Vector3(-.5f, -1f, -.3f));
                    Shoot(gunRow, "f09_gun_2", "猎枪：掰开，塞第二发（低头 40°）", eye, 40f);
                }
                Object.DestroyImmediate(gun.root.gameObject);
                Object.DestroyImmediate(v.gameObject);
            }
            rows.Add(gunRow);
        }
    }
}
