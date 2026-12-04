using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 物品拿在手上接进游戏以后的验证图：用游戏里真的那一套（控制器的 Hands 层、ExplorerHands、目录里的握点和姿势），
    /// 像游戏那样一帧一帧推（每秒 30 帧）。第三人称是队友看到的；第一人称是自己看到的，镜头 75°（游戏的视角）。
    /// 图块写到 Source~/Items/review_hold/（第三人称 c 开头、第一人称 v 开头），holds_check.json 写行和说明，再用 Python 拼成图。
    /// <list type="bullet">
    /// <item>批处理 HandsBuildAndCheck：物品目录（SetupAll，写握点和姿势）→ 探索者控制器（ExplorerAnimSetup.Build，加 Hands 层，
    ///   要临时导入动作包，几分钟）→ 拍图。</item>
    /// <item>批处理 CheckHands：只拍图（目录和控制器已经是新的时候）。</item>
    /// </list>
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const float GameFov = 75f, CheckStep = 1f / 30f;

        /// <summary>一个演给相机看的探索者。批处理里蒙皮网格只画第一次的姿势，所以每张图都新生成一个、从头演到那一刻。</summary>
        sealed class Puppet
        {
            public Transform player, view, lens;
            public ExplorerVisual v;
            public ExplorerHands h;

            public void Remove()
            {
                if (view != null) Object.DestroyImmediate(view.gameObject);
                if (player != null) Object.DestroyImmediate(player.gameObject);
            }
        }

        static (float at, Action<ExplorerHands> act)[] Cues(params (float at, Action<ExplorerHands> act)[] cues) => cues;

        static readonly (float at, Action<ExplorerHands> act)[] NoCues = Array.Empty<(float, Action<ExplorerHands>)>();

        /// <summary>
        /// 生成 who，手上拿 item，从 0 演到 until 秒：每帧走 walk（自己朝向的坐标，米/秒）、抬头 pitch 度，到了 cues 的时刻调一下。
        /// firstPerson：和 NetworkPlayer.Explorer.cs 一样，手臂那份挂在跟着镜头的节点下，眼睛对在镜头上。
        /// </summary>
        static Puppet Perform(string who, bool firstPerson, string item, float until, Vector3 walk, float pitch,
            (float at, Action<ExplorerHands> act)[] cues)
        {
            var p = new Puppet { player = new GameObject("Player_" + who).transform };
            if (firstPerson)
            {
                p.lens = new GameObject("Lens").transform;
                p.lens.SetParent(p.player, false);
                p.lens.localPosition = new Vector3(0f, ExplorerVisual.CameraHeight, 0f);
                p.lens.localRotation = Quaternion.Euler(-pitch, 0f, 0f);
                p.view = new GameObject("First-person view").transform;
                p.view.SetPositionAndRotation(p.lens.position, p.lens.rotation);
                p.v = ExplorerVisual.Spawn(who, p.view);
                p.v.SetFirstPerson(true, false);
            }
            else p.v = ExplorerVisual.Spawn(who, p.player);
            ExplorerAwake?.Invoke(p.v, null);
            p.h = ExplorerHands.For(p.v);
            p.h.View = p.view;
            p.v.Animator.Update(0f);
            p.h.Hold(item);
            if (p.h.Holding != item) Debug.LogError($"[Hako Items] {who} 拿不起 {item}（目录里没有，或者拿法是 None）");
            var ordered = cues.OrderBy(c => c.at).ToArray();
            int steps = Mathf.Max(1, Mathf.RoundToInt(until / CheckStep)), next = 0;
            for (int i = 0; i < steps; i++)
            {
                float t = i * CheckStep;
                while (next < ordered.Length && ordered[next].at <= t + 1e-4f) ordered[next++].act(p.h);
                if (p.view == null) p.v.Animate(p.player.rotation * walk, false, true, pitch, CheckStep);
                else p.v.Animate(p.view.rotation * walk, false, true, 0f, CheckStep);
                p.h.Tick(CheckStep);
                p.v.Animator.Update(CheckStep);
                p.v.ApplyPose();
                if (p.view != null)
                {
                    p.view.SetPositionAndRotation(p.lens.position, p.lens.rotation);
                    p.v.transform.position += p.lens.position - p.v.Eyes.position;
                }
                p.h.Place();
            }
            return p;
        }

        /// <summary>这件物品用一次多长（从控制器里的片段算，和游戏里一样）。</summary>
        static float UseOf(string item)
        {
            var p = Perform("Daisuke", false, item, CheckStep, Vector3.zero, 0f, NoCues);
            float s = p.h.UseSeconds;
            p.Remove();
            return s;
        }

        /// <summary>从 start 开始、长 total 的动作里，按比例取几个时刻。</summary>
        static (float t, string cap)[] Through(float start, float total, params float[] at) =>
            at.Select(f => (start + f * total, Sec(f * total) + " / " + Sec(total))).ToArray();

        /// <summary>批处理：物品目录 → 探索者控制器 → 拍验证图。</summary>
        public static void HandsBuildAndCheck()
        {
            SetupAll();
            ExplorerAnimSetup.Build();
            CheckHands();
        }

        [MenuItem("Hako/Art/物品：拿在手上的验证图", priority = 63)]
        public static void CheckHands()
        {
            Directory.CreateDirectory(HoldDir);
            foreach (var f in Directory.GetFiles(HoldDir, "*.png"))
            {
                char c = Path.GetFileName(f)[0];
                if (c == 'c' || c == 'v') File.Delete(f);
            }
            if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            var rows = new List<Row>();
            var (cam, key) = ExplorerSetup.Stage();
            // 和拿法审核图一样：金属和镜面照的是一间灰色的“屋子”
            var studio = StudioCube();
            var probe = new GameObject("StudioReflection").AddComponent<ReflectionProbe>();
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
            probe.customBakedTexture = studio;
            probe.size = Vector3.one * 20f;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = studio;
            RenderSettings.reflectionIntensity = 1f;
            var lengths = new StringBuilder("[Hako Items] 用一次多长（从控制器里的片段算）：");
            foreach (string id in new[] { "Item_Tonic", "Item_Omamori", "Item_Ofuda", "Item_Nata", "Item_Kama", "Item_Bokken", "Item_Shotgun" })
                lengths.Append($"\n  {id}: {Sec(UseOf(id))}");
            lengths.Append($"\n  猎枪装 1 发 {Sec(ExplorerHands.ReloadSeconds(1))}，装 2 发 {Sec(ExplorerHands.ReloadSeconds(2))}");
            Debug.Log(lengths.ToString());
            ThirdCheck(cam, key, rows);
            FirstCheck(cam, key, rows);
            WriteRows($"{HoldDir}/holds_check.json", rows);
            Debug.Log($"[Hako Items] 拿在手上的验证图 {rows.Count} 行、{rows.Sum(r => r.tiles.Count)} 张在 {HoldDir}");
        }

        // ------------------------------------------------------------------ 第三人称：队友看到的

        static void ThirdCheck(Camera cam, Light key, List<Row> rows)
        {
            Vector3 infoFrom = new Vector3(1.05f, 1.5f, 2.2f), infoAt = new Vector3(.05f, 1.22f, .1f);
            Vector3 walkFrom = new Vector3(2.3f, 1.3f, 1.7f), walkAt = new Vector3(0f, .95f, .1f);
            Vector3 meleeFrom = new Vector3(1.35f, 1.45f, 2.9f), meleeAt = new Vector3(0f, 1.05f, 0f);
            Vector3 gunFrom = new Vector3(2.3f, 1.45f, 1.55f), gunAt = new Vector3(.05f, 1.2f, .5f);
            Vector3 detFrom = new Vector3(2.45f, 1.25f, 1.45f), detAt = new Vector3(.1f, .8f, .55f);
            var walk = new Vector3(0f, 0f, 3f);   // 游戏里走 3 m/s

            void Add(string title, string id, string who, string item, Vector3 move, Vector3 from, Vector3 at, float fov, int w, int h,
                (float, Action<ExplorerHands>)[] cues, params (float t, string cap)[] frames)
            {
                var row = new Row { group = "third", title = title };
                for (int i = 0; i < frames.Length; i++)
                {
                    var p = Perform(who, false, item, frames[i].t, move, 0f, cues);
                    Shot(cam, key, row, $"c{id}_{i}", frames[i].cap, from, at, fov, w, h);
                    p.Remove();
                }
                rows.Add(row);
            }

            Add("拿法 1 探测仪（大輔）：走着（3 m/s），探头贴地左右扫", "01_detector", "Daisuke", "Item_MetalDetector", walk,
                detFrom, detAt, 44f, WW, WH, NoCues, (.6f, "扫到右边"), (1.2f, "正前方"), (1.8f, "扫到左边"));
            Add("拿法 4 血银镜（由香）：走着，0.2 秒时举起来（Hands 层只管上半身，腿照常走）", "04_mirror", "Yuka", "Item_BloodMirror", walk,
                walkFrom, walkAt, 40f, TW, TH, Cues((.2f, x => x.SetRaised(true))),
                (.15f, "拿着走"), (.4f, "举起来"), (.9f, "举着走"), (1.3f, "举着走"));
            Add("拿法 4 伏角计（直樹）：站着，0.2 秒时举起来", "04_dip", "Naoki", "Item_DipNeedle", Vector3.zero,
                infoFrom, infoAt, 32f, TW, TH, Cues((.2f, x => x.SetRaised(true))), (.15f, "拿着"), (.8f, "举着"));
            float tonic = UseOf("Item_Tonic"), charm = UseOf("Item_Omamori");
            Add("拿法 5 提神药（美穂）：站着，0.2 秒时喝（站着不动时腿也播片段，和审核图一样）", "05_tonic", "Miho", "Item_Tonic", Vector3.zero,
                infoFrom, infoAt, 32f, TW, TH, Cues((.2f, x => x.Use())), Through(.2f, tonic, .15f, .35f, .55f, .8f));
            Add("拿法 5 提神药（美穂）：走着（3 m/s）喝：腿照常走，上身拧到片段里的朝向", "05_tonic_walk", "Miho", "Item_Tonic", walk,
                infoFrom, infoAt, 32f, TW, TH, Cues((.2f, x => x.Use())), Through(.2f, tonic, .15f, .35f, .55f, .8f));
            Add("拿法 6 御守（健太）：站着，0.2 秒时往前推", "06_omamori", "Kenta", "Item_Omamori", Vector3.zero, infoFrom, infoAt, 32f, TW, TH,
                Cues((.2f, x => x.Use())), Through(.2f, charm, .2f, .45f, .7f, .95f));
            Add("拿法 6 御守（健太）：走着推", "06_omamori_walk", "Kenta", "Item_Omamori", walk, infoFrom, infoAt, 32f, TW, TH,
                Cues((.2f, x => x.Use())), Through(.2f, charm, .2f, .45f, .7f, .95f));
            Add("拿法 6 符纸（由香）：拿着、往前推", "06_ofuda", "Yuka", "Item_Ofuda", Vector3.zero, infoFrom, infoAt, 32f, TW, TH,
                Cues((.2f, x => x.Use())), (.15f, "拿着"), (.2f + charm * .45f, "推"));

            float nata = UseOf("Item_Nata"), kama = UseOf("Item_Kama"), bokken = UseOf("Item_Bokken");
            Add("拿法 8 柴刀（大輔）：站着，0.2 秒时劈，控制器自动接“收”（站着不动时整个人播片段，和审核图一样）", "08_nata", "Daisuke", "Item_Nata",
                Vector3.zero, meleeFrom, meleeAt, 38f, TW, TH, Cues((.2f, x => x.Use())), Through(.2f, nata, .1f, .25f, .4f, .65f, .9f));
            Add("拿法 8 柴刀（大輔）：走着（3 m/s）劈：腿照常走，上身最多拧 60°、弯 20°", "08_nata_walk", "Daisuke", "Item_Nata", walk,
                meleeFrom, meleeAt, 38f, TW, TH, Cues((.2f, x => x.Use())), Through(.2f, nata, .1f, .25f, .4f, .65f, .9f));
            // 镰刀（2026-12-03 重做）：0.22 s 拉开到最右、0.39 s 刀尖过正前方（打中）、0.47 s 勾到底，然后“收”
            Add("拿法 8 镰刀（美穂）：站着，0.2 秒时横挥（刀尖在前，打中后往回一勾），控制器自动接“收”", "08_kama", "Miho", "Item_Kama", Vector3.zero,
                meleeFrom, meleeAt, 38f, TW, TH, Cues((.2f, x => x.Use())), Through(.2f, kama, .22f, .395f, .47f, .75f));
            Add("拿法 8 镰刀（美穂）：走着横挥", "08_kama_walk", "Miho", "Item_Kama", walk, meleeFrom, meleeAt, 38f, TW, TH,
                Cues((.2f, x => x.Use())), Through(.2f, kama, .22f, .395f, .47f, .75f));
            Add("拿法 8 木刀（健太）：站着，0.2 秒时举过头劈", "08_bokken", "Kenta", "Item_Bokken", Vector3.zero, meleeFrom, meleeAt, 38f, TW, TH,
                Cues((.2f, x => x.Use())), Through(.2f, bokken, .2f, .35f, .5f, .75f));
            Add("拿法 8 木刀（健太）：走着劈", "08_bokken_walk", "Kenta", "Item_Bokken", walk, meleeFrom, meleeAt, 38f, TW, TH,
                Cues((.2f, x => x.Use())), Through(.2f, bokken, .2f, .35f, .5f, .75f));

            // 猎枪
            Add("拿法 9 猎枪（直樹）：端着走（3 m/s）", "09_walk", "Naoki", "Item_Shotgun", walk, gunFrom, gunAt, 36f, WW, WH, NoCues,
                (.5f, "0.50 s"), (1.0f, "1.00 s"));
            {
                var row = new Row { group = "third", title = "拿法 9 猎枪（直樹）：抵肩瞄准，上下看由抬头低头（ExplorerVisual）带着身体" };
                (float pitch, string cap)[] aims = { (25f, "往上 25°"), (0f, "平"), (-25f, "往下 25°") };
                for (int i = 0; i < aims.Length; i++)
                {
                    var p = Perform("Naoki", false, "Item_Shotgun", .6f, Vector3.zero, aims[i].pitch, Cues((.1f, x => x.SetRaised(true))));
                    Shot(cam, key, row, $"c09_aim_{i}", aims[i].cap, gunFrom, gunAt, 36f, WW, WH);
                    p.Remove();
                }
                rows.Add(row);
            }
            Add("拿法 9 猎枪（直樹）：抵肩，0.6 秒时开枪（枪口绕右手往上跳）", "09_shoot", "Naoki", "Item_Shotgun", Vector3.zero, gunFrom, gunAt, 36f,
                WW, WH, Cues((.1f, x => x.SetRaised(true)), (.6f, x => x.Use())), (.63f, "0.03 s"), (.65f, "0.05 s"), (.76f, "0.16 s"), (1.0f, "0.40 s"));
            float load = ExplorerHands.ReloadSeconds(2);
            Add("拿法 9 猎枪（直樹）：0.2 秒时装两发（掰开、退壳、一发一发塞、合上）", "09_reload", "Naoki", "Item_Shotgun", Vector3.zero, gunFrom, gunAt,
                36f, WW, WH, Cues((.2f, x => x.Reload(2))), Through(.2f, load, .12f, .3f, .55f, .8f, .97f));
        }

        // ------------------------------------------------------------------ 第一人称：自己看到的（镜头 75°，平视）

        static void FirstCheck(Camera cam, Light key, List<Row> rows)
        {
            void Add(string title, string id, params (string who, string item, float t, string cap, (float, Action<ExplorerHands>)[] cues)[] shots)
            {
                var row = new Row { group = "first", title = title };
                for (int i = 0; i < shots.Length; i++)
                {
                    var s = shots[i];
                    var p = Perform(s.who, true, s.item, s.t, Vector3.zero, 0f, s.cues);
                    Shot(cam, key, row, $"v{id}_{i}", s.cap, p.lens.position, p.lens.position + p.lens.forward, GameFov, FW, FH);
                    p.Remove();
                }
                rows.Add(row);
            }

            var raise = Cues((.1f, x => x.SetRaised(true)));
            var use = Cues((.1f, x => x.Use()));
            Add("第一人称 拿法 1：探测仪（大輔），探头左右扫", "01",
                ("Daisuke", "Item_MetalDetector", .6f, "扫到右边", NoCues), ("Daisuke", "Item_MetalDetector", 1.8f, "扫到左边", NoCues));
            Add("第一人称 拿法 4：拿着 / 举到眼前（血银镜：由香，伏角计：直樹）", "04",
                ("Yuka", "Item_BloodMirror", .5f, "血银镜：拿着", NoCues), ("Yuka", "Item_BloodMirror", .6f, "血银镜：举起来", raise),
                ("Naoki", "Item_DipNeedle", .5f, "伏角计：拿着", NoCues), ("Naoki", "Item_DipNeedle", .6f, "伏角计：举起来", raise));
            float tonic = UseOf("Item_Tonic"), charm = UseOf("Item_Omamori");
            Add("第一人称 拿法 5、6：提神药（美穂）、御守（健太）、符纸（由香）", "0506",
                ("Miho", "Item_Tonic", .5f, "提神药：拿着", NoCues), ("Miho", "Item_Tonic", .1f + tonic * .5f, "提神药：喝", use),
                ("Kenta", "Item_Omamori", .5f, "御守：拿着", NoCues), ("Kenta", "Item_Omamori", .1f + charm * .5f, "御守：推", use),
                ("Yuka", "Item_Ofuda", .1f + charm * .5f, "符纸：推", use));
            float nata = UseOf("Item_Nata"), bokken = UseOf("Item_Bokken");
            Add("第一人称 拿法 8：柴刀（大輔）拿着、举起来、劈、劈到底", "08_nata",
                ("Daisuke", "Item_Nata", .5f, "拿着", NoCues), ("Daisuke", "Item_Nata", .1f + nata * .12f, Sec(nata * .12f), use),
                ("Daisuke", "Item_Nata", .1f + nata * .3f, Sec(nata * .3f), use), ("Daisuke", "Item_Nata", .1f + nata * .42f, Sec(nata * .42f), use));
            // 镰刀（2026-12-03 重做）：关键姿势在 0.24 / 0.33 / 0.39（打中）/ 0.45 / 0.55 / 0.75 s（ItemArtSetup.Holds.cs）
            Add("第一人称 拿法 8：镰刀（美穂）拿着、往右拉开、横扫、刀尖过正前方（打中）、勾到底", "08_kama",
                ("Miho", "Item_Kama", .5f, "拿着", NoCues), ("Miho", "Item_Kama", .1f + .24f, Sec(.24f), use),
                ("Miho", "Item_Kama", .1f + .33f, Sec(.33f), use), ("Miho", "Item_Kama", .1f + .39f, Sec(.39f), use),
                ("Miho", "Item_Kama", .1f + .55f, Sec(.55f), use));
            Add("第一人称 拿法 8：木刀（健太）拿着、举过头、劈、劈到底", "08_bokken",
                ("Kenta", "Item_Bokken", .5f, "拿着", NoCues), ("Kenta", "Item_Bokken", .1f + bokken * .25f, Sec(bokken * .25f), use),
                ("Kenta", "Item_Bokken", .1f + bokken * .38f, Sec(bokken * .38f), use), ("Kenta", "Item_Bokken", .1f + bokken * .5f, Sec(bokken * .5f), use));
            float load = ExplorerHands.ReloadSeconds(2);
            var reload = Cues((.1f, x => x.Reload(2)));
            Add("第一人称 拿法 9：猎枪（直樹）端着、抵肩、开枪、装弹", "09",
                ("Naoki", "Item_Shotgun", .5f, "端着", NoCues), ("Naoki", "Item_Shotgun", .6f, "抵肩", raise),
                ("Naoki", "Item_Shotgun", .65f, "开枪（往上跳 10°）", Cues((.1f, x => x.SetRaised(true)), (.6f, x => x.Use()))),
                ("Naoki", "Item_Shotgun", .1f + load * .2f, "装弹：掰开、退壳", reload),
                ("Naoki", "Item_Shotgun", .1f + load * .45f, "装弹：塞第一发", reload),
                ("Naoki", "Item_Shotgun", .1f + load * .75f, "装弹：塞第二发", reload));
            var swap = Cues((.5f, x => x.Hold("Item_BloodMirror")));
            Add("第一人称 换东西（大輔）：柴刀 → 血银镜，旧的往下出画面，新的从下面上来", "swap",
                ("Daisuke", "Item_Nata", .58f, "0.08 s：柴刀往下", swap), ("Daisuke", "Item_Nata", .68f, "0.18 s", swap),
                ("Daisuke", "Item_Nata", .8f, "0.30 s：血银镜上来", swap), ("Daisuke", "Item_Nata", 1.0f, "0.50 s", swap));
        }
    }
}
