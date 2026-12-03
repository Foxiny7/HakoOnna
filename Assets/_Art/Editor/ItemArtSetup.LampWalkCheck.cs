using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 手电筒拿在手上的检查图（用户 2026-12-01：移动时穿模；手指奇怪）。
    /// 摆法照抄 NetworkPlayer.Explorer.cs（PlaceLamp、PlaceHands），那边改了这里跟着改。
    /// 批处理：-executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.LampWalkCheck（走 / 跑，全身）
    ///        -executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.LampGripCheck（手的特写）；图在 Logs/lampcheck/。
    /// -lampGrip=0：旧的握拳式握法（GripHand），对比用。
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string LampDir = "Logs/lampcheck";
        const float LampEye = 1.58f;

        static readonly Vector3 LampOwnHeld = new Vector3(-.18f, -.22f, .34f);
        static readonly Quaternion LampOwnTilt = Quaternion.Euler(-4f, 7f, 0f);
        static readonly Vector3 LampElbowAt = new Vector3(-.08f, -.46f, .08f);
        const float LampForearmLength = .22f;
        static readonly Vector3 LampGripFingers = new Vector3(.6f, -.3f, .74f), LampGripBack = new Vector3(-.5f, -.85f, .06f);
        const float LampBarrelRadius = .0205f;

        /// <summary>一种握法：turn = 手绕手背方向转多少度（手指离光束方向更远），at / along / under 同 NetworkPlayer.Explorer.cs 的 Grip*。</summary>
        struct LampHold
        {
            public string id;
            public bool wrap;
            public float turn, roll, at, along, under;
        }

        static readonly LampHold[] LampHolds =
        {
            new LampHold { id = "0old", wrap = false, at = -.02f, along = .092f, under = .034f },
            // 筒轴过食指根的掌纹（手坐标 (.026, -.034, .125)）；手指和光束的夹角 47° / 55° / 64°
            new LampHold { id = "1a47", wrap = true, turn = 5f, at = -.025f, along = .101f, under = .0345f },
            new LampHold { id = "2a55", wrap = true, turn = 13f, at = -.025f, along = .107f, under = .0345f },
            // 游戏里用的（NetworkPlayer.Explorer.cs 的 GripFingers 就是转了 22° 的结果）
            new LampHold { id = "3a64", wrap = true, turn = 22f, at = -.005f, along = .112f, under = .0315f },
        };

        static LampHold lampHold = LampHolds[0];

        static Quaternion LampGripRotation
        {
            get
            {
                var q = Quaternion.LookRotation(LampGripFingers, LampGripBack);
                // turn：绕手背，让手指离光束（+Z）更远；roll：绕筒轴，手往筒的下面转
                var a = Quaternion.AngleAxis(lampHold.turn, q * Vector3.up) * q;
                var b = Quaternion.AngleAxis(-lampHold.turn, q * Vector3.up) * q;
                q = (a * Vector3.forward).z < (b * Vector3.forward).z ? a : b;
                return Quaternion.AngleAxis(lampHold.roll, Vector3.forward) * q;
            }
        }

        static Vector3 LampWristAt =>
            Vector3.forward * lampHold.at - LampGripRotation * new Vector3(0f, -lampHold.under, lampHold.along);

        static Transform LampModel(bool plain)
        {
            var root = new GameObject("Flashlight").transform;
            // 游戏里用的带贴图的模型（Resources/Items/Flashlight_Held）；没有时才是两个圆柱
            var held = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(HeldFlashlight);
            if (held != null)
            {
                ((GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(held, root)).name = "Model";
                return root;
            }
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Transform Part(string name, Vector3 scale, Color c)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                g.name = name;
                Object.DestroyImmediate(g.GetComponent<Collider>());
                g.transform.SetParent(root, false);
                g.transform.localScale = scale;
                g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var m = new Material(shader);
                m.SetColor("_BaseColor", c);
                g.GetComponent<Renderer>().sharedMaterial = m;
                return g.transform;
            }
            // 走 / 跑的图里用显眼的颜色；特写用中灰，看得清手指和筒身的交界
            Part("Barrel", new Vector3(.047f, .075f, .047f), plain ? new Color(.32f, .34f, .37f) : new Color(.85f, .25f, .1f));
            Part("Lens", new Vector3(.065f, .018f, .065f), plain ? new Color(.72f, .79f, .83f) : new Color(.95f, .85f, .3f))
                .localPosition = Vector3.forward * .08f;
            return root;
        }

        /// <summary>walk：自己朝向坐标里的速度；lookUp：抬头为正。</summary>
        static Puppet PerformLamp(string who, bool firstPerson, float until, Vector3 walk, float lookUp, bool plain, out Transform lamp)
        {
            var p = new Puppet { player = new GameObject("Player_" + who).transform };
            var aim = Quaternion.Euler(-lookUp, 0f, 0f);
            if (firstPerson)
            {
                p.lens = new GameObject("Lens").transform;
                p.lens.SetParent(p.player, false);
                p.lens.localPosition = new Vector3(0f, LampEye, 0f);
                p.lens.localRotation = aim;
                p.view = new GameObject("First-person view").transform;
                p.view.SetPositionAndRotation(p.lens.position, p.lens.rotation);
                p.v = ExplorerVisual.Spawn(who, p.view);
                p.v.SetFirstPerson(true, false);
            }
            else p.v = ExplorerVisual.Spawn(who, p.player);
            ExplorerAwake?.Invoke(p.v, null);
            lamp = LampModel(plain);
            lamp.SetParent(p.player, true);
            p.v.Animator.Update(0f);
            int steps = Mathf.Max(1, Mathf.RoundToInt(until / CheckStep));
            lampGap = 0f;
            float stride = 0f, sway = 0f;
            for (int i = 0; i < steps; i++)
            {
                if (p.view == null) p.v.Animate(p.player.rotation * walk, false, true, lookUp, CheckStep);
                else p.v.Animate(Vector3.zero, false, true, 0f, CheckStep);
                p.v.Animator.Update(CheckStep);
                p.v.ApplyPose();
                if (p.view != null)
                {
                    p.view.SetPositionAndRotation(p.lens.position, p.lens.rotation);
                    p.v.transform.position += p.lens.position - p.v.Eyes.position;
                    // 和 NetworkPlayer.Explorer.cs 的 LampBob 一样
                    float speed = new Vector2(walk.x, walk.z).magnitude;
                    sway = Mathf.MoveTowards(sway, Mathf.Clamp01(speed / 3f), CheckStep * 4f);
                    stride += (1.6f + .25f * speed) * Mathf.PI * CheckStep;
                    var bob = new Vector3(Mathf.Sin(stride) * .004f, -Mathf.Abs(Mathf.Sin(stride)) * .007f, 0f) * sway;
                    lamp.SetPositionAndRotation(p.lens.position + aim * (LampOwnHeld + bob), aim * LampOwnTilt);
                }
                else
                {
                    var eye = p.player.position + Vector3.up * LampEye;
                    lamp.SetPositionAndRotation(eye + LampElbowAt + aim * (Vector3.forward * LampForearmLength), aim);
                }
                var r = lamp.rotation;
                var wrist = lamp.position + r * LampWristAt;
                p.v.PlaceHand(true, wrist, r * LampGripRotation, r * new Vector3(-1f, -1f, -.5f));
                GripLamp(p.v, lamp);
                if (i * CheckStep > .5f) lampGap = Mathf.Max(lampGap, Vector3.Distance(p.v.LeftHand.position, wrist));
            }
            return p;
        }

        static void GripLamp(ExplorerVisual v, Transform lamp)
        {
            if (lampHold.wrap) v.WrapHand(true, lamp.position, lamp.forward, LampBarrelRadius);
            else v.GripHand(true, 1.15f, 1f);
        }

        // 手够不到手电筒时，手腕离该在的位置最远多少（米）：演完 0.5 秒以后的最大值
        static float lampGap;

        static void LampArgs()
        {
            lampHold = LampHolds[LampHolds.Length - 1];
            foreach (string a in System.Environment.GetCommandLineArgs())
                if (a.StartsWith("-lampGrip=")) lampHold = LampHolds[int.Parse(a.Substring(10), CultureInfo.InvariantCulture)];
        }

        /// <summary>批处理：预制体（地面物品、手持手电筒、菜单道具）→ 握法特写 → 地上物品的图。</summary>
        public static void GroundBuildAndCheck()
        {
            SetupGround();
            FilmCameraSetup.Setup();
            LampGripCheck();
            GroundCheck();
        }

        /// <summary>掉在地上的九种物品（GroundItem.Model 用的那几个预制体）排在地上，从站着的眼睛高度看。</summary>
        public static void GroundCheck()
        {
            Directory.CreateDirectory(LampDir);
            var (cam, key) = ExplorerSetup.Stage();
            string[] models =
            {
                "Item_Flashlight", "Item_GateKey", "Item_Diary_Notebook", "Item_Pliers", "Item_WhiteWoodenStake",
                "Item_RustyChain", "Item_Bag_Zuda", "Item_Remains", "Item_Gasoline",
            };
            for (int i = 0; i < models.Length; i++)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{models[i]}.prefab");
                if (prefab == null) { Debug.LogError("[Hako Lamp] 没有预制体 " + models[i]); continue; }
                var t = ((GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab)).transform;
                t.SetPositionAndRotation(new Vector3((i % 5 - 2) * .55f, 0f, i / 5 * .75f), Quaternion.Euler(0f, 25f, 0f));
            }
            var from = new Vector3(0f, 1.55f, -1.5f);
            LampShot(cam, key, from, Quaternion.LookRotation(new Vector3(0f, 0f, .35f) - from), 60f, "ground_all", 1280, 720);
            var near = new Vector3(-.2f, .75f, -.75f);
            LampShot(cam, key, near, Quaternion.LookRotation(new Vector3(-.3f, 0f, .0f) - near), 50f, "ground_near", 1280, 720);
        }

        /// <summary>批处理：握法特写 + 走 / 跑的图，一次跑完。</summary>
        public static void LampAll()
        {
            LampGripCheck();
            LampWalkCheck();
        }

        /// <summary>左手各关节在手自己坐标里的位置（+Z 沿手指、+Y 手背、原点在 Hand 骨头），放松姿势：定握法用。</summary>
        public static void LampHandDump()
        {
            Directory.CreateDirectory(LampDir);
            ExplorerSetup.Stage();
            var sb = new System.Text.StringBuilder();
            var gripField = typeof(ExplorerVisual).GetField("leftGrip", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (string who in new[] { "Daisuke", "Miho" })
            {
                var v = ExplorerVisual.Spawn(who, null);
                ExplorerAwake?.Invoke(v, null);
                v.Animator.Update(0f);
                var hand = v.LeftHand;
                var g = hand.rotation * (Quaternion)gripField.GetValue(v);
                sb.AppendLine($"== {who}  forearm->hand in hand frame: {(Quaternion.Inverse(g) * (hand.position - hand.parent.position)).ToString("0.000")}");
                foreach (var t in hand.GetComponentsInChildren<Transform>(true))
                    if (t != hand) sb.AppendLine($"{t.name}: {(Quaternion.Inverse(g) * (t.position - hand.position)).ToString("0.000")}");
                Object.DestroyImmediate(v.gameObject);
            }
            File.WriteAllText($"{LampDir}/hand.txt", sb.ToString());
        }

        /// <summary>几种握法并排：每种拍第一人称（游戏视角、放大）和第三人称绕手四张。</summary>
        public static void LampHoldCompare()
        {
            Directory.CreateDirectory(LampDir);
            foreach (var f in Directory.GetFiles(LampDir, "h_*.png")) File.Delete(f);
            if (UnityEditor.AnimationMode.InAnimationMode()) UnityEditor.AnimationMode.StopAnimationMode();
            var (cam, key) = ExplorerSetup.Stage();
            cam.nearClipPlane = .04f;
            var around = new (string id, Vector3 off)[]
            {
                ("front", new Vector3(-.12f, .12f, .40f)), ("below", new Vector3(-.10f, -.36f, .16f)),
                ("right", new Vector3(.36f, .10f, .20f)), ("above", new Vector3(-.03f, .42f, .04f)),
            };
            string who = "Daisuke";
            foreach (string a in System.Environment.GetCommandLineArgs())
                if (a.StartsWith("-lampWho=")) who = a.Substring(9);
            foreach (var hold in LampHolds)
            {
                lampHold = hold;
                foreach (var (id, fov) in new[] { ("game", GameFov), ("zoom", 24f) })
                {
                    var p = PerformLamp(who, true, 1f, Vector3.zero, 0f, true, out var lamp);
                    var rot = id == "game" ? p.lens.rotation : Quaternion.LookRotation(lamp.position - lamp.forward * .03f - p.lens.position);
                    LampShot(cam, key, p.lens.position, rot, fov, $"h_{hold.id}_0first_{id}", id == "game" ? 560 : 360, 360);
                    Object.DestroyImmediate(lamp.gameObject);
                    p.Remove();
                }
                foreach (bool first in new[] { false, true })
                    foreach (var a in around)
                    {
                        if (first && a.id != "below" && a.id != "right") continue;
                        var p = PerformLamp(who, first, 1f, Vector3.zero, 0f, true, out var lamp);
                        var at = lamp.position - lamp.forward * .02f;
                        LampShot(cam, key, at + a.off, Quaternion.LookRotation(-a.off), 26f, $"h_{hold.id}_{(first ? "2fp" : "1third")}_{a.id}", 360, 360);
                        Object.DestroyImmediate(lamp.gameObject);
                        p.Remove();
                    }
            }
            Debug.Log($"[Hako Lamp] 握法对比图在 {LampDir}");
        }

        static void LampShot(Camera cam, Light key, Vector3 from, Quaternion rot, float fov, string file, int w, int h)
        {
            cam.fieldOfView = fov;
            for (int pass = 0; pass < 2; pass++) ExplorerSetup.Shoot(cam, key, from, rot, $"{LampDir}/{file}.png", w, h);
        }

        /// <summary>手握着筒身的特写：第三人称绕着手拍一圈，第一人称拍游戏视角和放大的。</summary>
        public static void LampGripCheck()
        {
            LampArgs();
            Directory.CreateDirectory(LampDir);
            foreach (var f in Directory.GetFiles(LampDir, "g_*.png")) File.Delete(f);
            if (UnityEditor.AnimationMode.InAnimationMode()) UnityEditor.AnimationMode.StopAnimationMode();
            var (cam, key) = ExplorerSetup.Stage();
            cam.nearClipPlane = .04f;
            var around = new (string id, Vector3 off)[]
            {
                ("front", new Vector3(-.12f, .12f, .40f)), ("left", new Vector3(-.42f, .06f, .05f)), ("below", new Vector3(-.10f, -.36f, .16f)),
                ("right", new Vector3(.36f, .10f, .20f)), ("above", new Vector3(-.03f, .42f, .04f)), ("back", new Vector3(-.22f, .22f, -.30f)),
            };
            foreach (string who in new[] { "Daisuke", "Miho" })
            {
                foreach (var a in around)
                {
                    var p = PerformLamp(who, false, 1f, Vector3.zero, 0f, true, out var lamp);
                    var at = lamp.position - lamp.forward * .02f;
                    LampShot(cam, key, at + a.off, Quaternion.LookRotation(-a.off), 26f, $"g_{who}_third_{a.id}", 420, 420);
                    Object.DestroyImmediate(lamp.gameObject);
                    p.Remove();
                }
                foreach (var (id, fov, w, h) in new[] { ("game", GameFov, 640, 360), ("zoom", 24f, 420, 420) })
                {
                    var p = PerformLamp(who, true, 1f, Vector3.zero, 0f, true, out var lamp);
                    var rot = id == "game" ? p.lens.rotation : Quaternion.LookRotation(lamp.position - lamp.forward * .03f - p.lens.position);
                    LampShot(cam, key, p.lens.position, rot, fov, $"g_{who}_first_{id}", w, h);
                    Object.DestroyImmediate(lamp.gameObject);
                    p.Remove();
                }
                // 第一人称的手从别的角度看（玩家看不到，查穿模用）
                foreach (var a in around)
                {
                    var p = PerformLamp(who, true, 1f, Vector3.zero, 0f, true, out var lamp);
                    var at = lamp.position - lamp.forward * .02f;
                    LampShot(cam, key, at + a.off, Quaternion.LookRotation(-a.off), 26f, $"g_{who}_firstx_{a.id}", 420, 420);
                    Object.DestroyImmediate(lamp.gameObject);
                    p.Remove();
                }
            }
            var reach = new System.Text.StringBuilder();
            foreach (string who in ExplorerVisual.Names)
                foreach (bool first in new[] { false, true })
                {
                    var p = PerformLamp(who, first, 1.5f, new Vector3(0f, 0f, 3f), 0f, true, out var lamp);
                    reach.Append($" {who} {(first ? "first" : "third")} {lampGap * 100f:0.0} cm;");
                    Object.DestroyImmediate(lamp.gameObject);
                    p.Remove();
                }
            Debug.Log($"[Hako Lamp] 握法特写在 {LampDir}（{lampHold.id}）手腕离位：{reach}");
        }

        public static void LampWalkCheck()
        {
            LampArgs();
            Directory.CreateDirectory(LampDir);
            foreach (var f in Directory.GetFiles(LampDir, "*.png"))
                if (!Path.GetFileName(f).StartsWith("g_")) File.Delete(f);
            if (UnityEditor.AnimationMode.InAnimationMode()) UnityEditor.AnimationMode.StopAnimationMode();
            var (cam, key) = ExplorerSetup.Stage();
            var moves = new (string id, Vector3 walk)[]
            {
                ("walk", new Vector3(0f, 0f, 3f)), ("run", new Vector3(0f, 0f, 5f)), ("left", new Vector3(-3f, 0f, 0f)),
                ("right", new Vector3(3f, 0f, 0f)), ("back", new Vector3(0f, 0f, -3f)), ("stand", Vector3.zero),
            };
            float[] times = { 1.0f, 1.13f, 1.27f, 1.4f };
            var views = new (string id, Vector3 from, Vector3 at)[]
            {
                ("front", new Vector3(-1.1f, 1.35f, 2.1f), new Vector3(0f, 1.1f, .1f)),
                ("side", new Vector3(-2.3f, 1.25f, .25f), new Vector3(0f, 1.1f, .15f)),
            };
            var log = new List<string>();
            foreach (string who in ExplorerVisual.Names)
                foreach (bool first in new[] { false, true })
                    foreach (var m in moves)
                    {
                        var p = PerformLamp(who, first, 2.5f, m.walk, 0f, false, out var lamp);
                        log.Add($"{who} {(first ? "first" : "third")} {m.id}: {lampGap * 100f:0.0} cm");
                        Object.DestroyImmediate(lamp.gameObject);
                        p.Remove();
                    }
            File.WriteAllLines($"{LampDir}/gaps.txt", log);
            foreach (string who in new[] { "Daisuke", "Miho" })
                foreach (var m in moves)
                    for (int i = 0; i < times.Length; i++)
                    {
                        foreach (var v in views)
                        {
                            var p = PerformLamp(who, false, times[i], m.walk, 0f, false, out var lamp);
                            LampShot(cam, key, v.from, Quaternion.LookRotation(v.at - v.from), 60f, $"t_{who}_{m.id}_{v.id}_{i}", 300, 380);
                            Object.DestroyImmediate(lamp.gameObject);
                            p.Remove();
                        }
                    }
            // 抬头、低头时走
            foreach (float up in new[] { 35f, -35f })
                for (int i = 0; i < times.Length; i++)
                    foreach (var v in views)
                    {
                        var p = PerformLamp("Daisuke", false, times[i], new Vector3(0f, 0f, 3f), up, false, out var lamp);
                        LampShot(cam, key, v.from, Quaternion.LookRotation(v.at - v.from), 60f,
                            $"t_Daisuke_walk{(up > 0 ? "Up" : "Down")}_{v.id}_{i}", 300, 380);
                        Object.DestroyImmediate(lamp.gameObject);
                        p.Remove();
                    }
            // 第一人称
            cam.nearClipPlane = .04f;
            foreach (string who in new[] { "Daisuke", "Miho" })
                foreach (var m in moves)
                    foreach (float up in new[] { 0f, -40f })
                        for (int i = 0; i < times.Length; i++)
                        {
                            var p = PerformLamp(who, true, times[i], m.walk, up, false, out var lamp);
                            LampShot(cam, key, p.lens.position, p.lens.rotation, GameFov, $"f_{who}_{m.id}{(up < 0 ? "Down" : "")}_{i}", 640, 360);
                            Object.DestroyImmediate(lamp.gameObject);
                            p.Remove();
                        }
            Debug.Log($"[Hako Lamp] 检查图在 {LampDir}");
        }
    }
}
