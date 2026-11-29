using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 尸骨路线在后院的两样东西（2026-11-28，Docs/HakoOnna_Originality_Rework.md 2.2）：
    /// <list type="bullet">
    /// <item>`Gameplay/Well_Ido`（<see cref="WellVisual"/>）：井上能装的滑轮、绳子、木桶，和捞上来的尸骨布包。
    ///   井圈、木盖、井架还是 GardenStone.cs 的静态网格；这里的东西默认都不显示，程序装一件显示一件。</item>
    /// <item>`Gameplay/Incinerator_Shokyakuro`（<see cref="IncineratorVisual"/>）：生锈铁桶焚烧炉，在井和薪棚之间的空地上。
    ///   铁桶、垫的砖、靠着的桶盖、拨火的铁条是静态的；放进去的布包、柴、汽油的湿痕、火、烟、灰是能开关的。</item>
    /// </list>
    /// 物品模型用外观已定稿的那几个预制体（Resources/Items）。不用场景生成的随机数，不影响别的东西的摆放。
    /// 焚烧炉自己带一个 BoxCollider，不放进 Dressing_Blockers（那里的挡块会被当成能放钥匙的台面）。
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        /// <summary>焚烧炉的位置（世界坐标，地面）：井东南约 2.5 m，勝手口出来那条飞石小路的西边约 1.5 m（不压飞石）。</summary>
        internal static readonly Vector3 IncineratorPos = new Vector3(2.5f, 0f, 25.9f);
        const float DrumBase = .1f, DrumR = .29f, DrumTop = .965f;

        static GameObject ItemPrefab(string id) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Art/Resources/Items/{id}.prefab");

        static GameObject PlaceItem(string id, Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            var prefab = ItemPrefab(id);
            if (prefab == null)
            {
                Debug.LogWarning($"[Hako Art] 尸骨路线：缺少物品预制体 {id}（先跑“物品：材质、预制体和目录”）");
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.SetLocalPositionAndRotation(pos, rot);
            return go;
        }

        static GameObject Dynamic(MeshBatch mb, Transform parent, string name, bool shadows = true)
        {
            var go = mb.Build(parent, name, shadows);
            if (go != null) GameObjectUtility.SetStaticEditorFlags(go, 0);   // 会开关、会动：不能是静态的
            return go;
        }

        static void BuildRemainsRoute(Transform root)
        {
            var gameplay = root.Find("Gameplay");
            if (gameplay == null) return;
            BuildWellRig(gameplay);
            BuildIncinerator(gameplay);
        }

        // ------------------------------------------------------------------ 井
        static void BuildWellRig(Transform gameplay)
        {
            float gk = OutdoorScale;
            var wb = new Vector3(.5f * gk, 0f, 19.5f * gk);              // 和 Garden.cs 里的井同一个位置
            var well = ArtKit.Empty(gameplay, "Well_Ido", wb);
            var cv = well.gameObject.AddComponent<WellVisual>();

            // 滑轮：物品模型竖起来，挂钩那头朝上，挂在横梁下的铁环上；轮子的轴沿 Z，绳子沿 X 绕过去
            const float hookY = 1.76f, wheelR = .068f;
            float wheelY = hookY - .21f;
            var pulley = PlaceItem("Item_Pulley", well, "Part_Pulley", new Vector3(WellHookX, hookY - .149f, -.035f),
                Quaternion.Euler(-90f, 0f, 0f));

            // 绳子：一盘放在西边井架脚边；有滑轮时从柱子上的绳结斜着上去、绕过轮子
            var coil = PlaceItem("Item_Rope", well, "Part_RopeCoil", new Vector3(-1.06f, 0f, .33f), Quaternion.Euler(0f, 25f, 0f));
            var run = new MeshBatch();
            var post = new Vector3(-.7f, .95f, 0f);
            foreach (float dy in new[] { -.012f, .012f })
            {
                var wrap = new List<Vector3>();
                for (int i = 0; i < 10; i++)
                {
                    float a = Mathf.PI * 2f * i / 10f;
                    wrap.Add(post + new Vector3(Mathf.Cos(a) * .058f, dy, Mathf.Sin(a) * .058f));
                }
                Tube(run, D.Straw, wrap, .009f, 5, true);
            }
            var line = new List<Vector3> { post + new Vector3(.05f, 0f, .03f) };
            var centre = new Vector3(WellHookX, wheelY, 0f);
            var from = post + new Vector3(.05f, 0f, .03f);
            line.Add(Vector3.Lerp(from, centre + new Vector3(-wheelR, 0f, 0f), .5f) + Vector3.down * .03f);
            for (int i = 0; i <= 8; i++)
            {
                float a = Mathf.PI * (1f - i / 8f);
                line.Add(centre + new Vector3(Mathf.Cos(a) * wheelR, Mathf.Sin(a) * wheelR, 0f));
            }
            Tube(run, D.Straw, line, .009f, 5);
            // 盘着的绳子接到柱子上的那一段
            Tube(run, D.Straw, new List<Vector3> { post + new Vector3(-.05f, -.01f, .03f), new Vector3(-.84f, .5f, .12f), new Vector3(-.98f, .06f, .3f) }, .009f, 5);
            var ropeRun = Dynamic(run, well, "Part_RopeRun");

            var dropTop = centre + new Vector3(wheelR, 0f, 0f);
            var drop = ArtKit.Empty(well, "Part_RopeDrop", dropTop);
            var dm = new MeshBatch();
            dm.Cyl(D.Straw, new Vector3(0f, -1f, 0f), .009f, .009f, 1f, 6, false);
            Dynamic(dm, drop, "Rope");

            // 木桶：没装齐时放在东边井架脚边的地上；装齐了吊在绳头上（提梁上面留 4 cm 的绳结）
            var bucketGround = PlaceItem("Item_Bucket", well, "Part_BucketOnGround", new Vector3(1.05f, 0f, -.3f), Quaternion.Euler(0f, 40f, 0f));
            var hang = ArtKit.Empty(well, "Part_BucketOnRope", dropTop);
            const float bucketDown = .3f;
            PlaceItem("Item_Bucket", hang, "Bucket", new Vector3(0f, -bucketDown, 0f), Quaternion.Euler(0f, 15f, 0f));
            var knot = new MeshBatch();
            knot.Cyl(D.Straw, new Vector3(0f, -.04f, 0f), .016f, .012f, .04f, 6);
            Dynamic(knot, hang, "Knot");
            // 尸骨布包压在桶口上（比桶宽，湿的布垂在桶沿外面）
            var remains = PlaceItem("Item_Remains", hang, "Remains", new Vector3(0f, -bucketDown + .2f, 0f), Quaternion.Euler(0f, 60f, 6f));

            var stand = ArtKit.Empty(well, "InteractPoint", new Vector3(1.25f, 0f, 0f));
            stand.localRotation = Quaternion.Euler(0f, -90f, 0f);

            // 平时：桶底在井口上面 12 cm；到底：桶没进水面（井里的水面在 0.2 m）以下
            float rest = dropTop.y - bucketDown - (.73f + .12f);
            float deep = dropTop.y - bucketDown + 1.2f;
            cv.EditorConfigure(pulley, coil, ropeRun, drop, bucketGround, hang, remains, stand, rest, deep);
        }

        // ------------------------------------------------------------------ 焚烧炉
        static void BuildIncinerator(Transform gameplay)
        {
            var inc = ArtKit.Empty(gameplay, "Incinerator_Shokyakuro", IncineratorPos);
            inc.localRotation = Quaternion.Euler(0f, 20f, 0f);
            var cv = inc.gameObject.AddComponent<IncineratorVisual>();
            var col = inc.gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, DrumTop / 2f, 0f);
            col.size = new Vector3(DrumR * 2f + .04f, DrumTop, DrumR * 2f + .04f);
            var up = Vector3.up;
            var id = Quaternion.identity;

            // ---------- 静态：铁桶、砖、桶盖、铁条 ----------
            var mb = new MeshBatch();
            // 桶身：两道滚筋、卷边的桶口；桶底的锈比上面重（下面单独一圈）
            Lathe(mb, D.RustSheet, Vector3.zero, id, new[]
            {
                new Vector2(DrumR - .008f, DrumBase), new Vector2(DrumR, DrumBase + .02f), new Vector2(DrumR, .375f), new Vector2(DrumR + .01f, .39f),
                new Vector2(DrumR, .405f), new Vector2(DrumR, .665f), new Vector2(DrumR + .01f, .68f), new Vector2(DrumR, .695f),
                new Vector2(DrumR, DrumTop - .025f), new Vector2(DrumR + .01f, DrumTop - .01f), new Vector2(DrumR + .004f, DrumTop),
                new Vector2(DrumR - .014f, DrumTop), new Vector2(DrumR - .014f, DrumTop - .02f),
            }, 28);
            // 里面烧黑了
            Lathe(mb, D.Black, Vector3.zero, id, new[] { new Vector2(DrumR - .0135f, DrumTop - .018f), new Vector2(DrumR - .0135f, .26f) }, 28);
            mb.Cyl(D.Ash, new Vector3(0f, .26f, 0f), DrumR - .014f, DrumR - .014f, .012f, 20);
            // 桶底一圈风孔，正面一个撬开的方口
            for (int i = 0; i < 9; i++)
            {
                if (i == 0) continue;
                var q = Quaternion.Euler(0f, i * 40f, 0f);
                mb.Cyl(D.Black, q * new Vector3(0f, .21f, DrumR - .001f), .021f, .021f, .003f, 8, true, q * Quaternion.Euler(90f, 0f, 0f));
            }
            mb.Box(D.Black, new Vector3(0f, .2f, DrumR - .004f), new Vector3(.13f, .11f, .012f));
            mb.Box(D.RustSheet, new Vector3(0f, .275f, DrumR + .028f), new Vector3(.135f, .004f, .075f), Quaternion.Euler(-38f, 0f, 0f));   // 往上掀开的铁皮
            // 垫着的三块水泥砖
            for (int i = 0; i < 3; i++)
            {
                var q = Quaternion.Euler(0f, i * 120f + 30f, 0f);
                BevelBox(mb, D.Stone, q * new Vector3(0f, DrumBase / 2f, .2f), new Vector3(.19f, DrumBase, .39f), .008f, q);
            }
            // 靠在桶上的桶盖
            var axis = Quaternion.Euler(0f, 0f, 65f);
            var contact = new Vector3(-.56f, .004f, .08f);
            var lidCentre = contact + axis * Vector3.right * -.31f;
            mb.Cyl(D.RustSheet, lidCentre - axis * up * .004f, .31f, .31f, .008f, 20, true, axis);
            // 拨火的铁条，斜搭在桶口
            var a0 = new Vector3(.62f, .01f, .42f);
            var a1 = new Vector3(.2f, DrumTop + .005f, .16f);
            mb.Cyl(D.Iron, a0, .007f, .007f, (a1 - a0).magnitude + .12f, 6, true, Quaternion.FromToRotation(up, a1 - a0));
            mb.Build(inc, "Drum");

            // ---------- 能开关的 ----------
            var remains = PlaceItem("Item_Remains", inc, "Load_Remains", new Vector3(.01f, .5f, 0f), Quaternion.Euler(0f, 35f, 0f));
            var wood = ArtKit.Empty(inc, "Load_Wood", Vector3.zero);
            // 一抱柴（平放时长边沿 Z）竖着插在布包上，上端露出桶口
            PlaceItem("Item_Firewood", wood, "Bundle_A", new Vector3(-.06f, .88f, .03f), Quaternion.Euler(-78f, 20f, 0f));
            PlaceItem("Item_Firewood", wood, "Bundle_B", new Vector3(.09f, .85f, -.05f), Quaternion.Euler(-98f, 110f, 6f));

            var gas = ArtKit.Empty(inc, "Load_Gasoline", Vector3.zero);
            var gm = new MeshBatch();
            gm.Cyl(D.Stain, new Vector3(.34f, .006f, .3f), .3f, .3f, .002f, 16);
            gm.Cyl(D.Stain, new Vector3(.12f, .0065f, .48f), .16f, .16f, .002f, 12);
            Dynamic(gm, gas, "Spill", false);

            var burnt = new MeshBatch();
            burnt.Cyl(D.Ash, new Vector3(0f, .27f, 0f), DrumR - .02f, DrumR - .1f, .1f, 14);
            burnt.Cyl(D.Black, new Vector3(.05f, .36f, .02f), .09f, .03f, .06f, 8);
            var burntGo = Dynamic(burnt, inc, "Burnt");

            // 风孔里的红光
            var glowMat = OfudaSealSetup.Upsert(OfudaSealSetup.MatDir + "/MX_FireGlow.mat", () => new Material(Shader.Find("Universal Render Pipeline/Unlit")));
            glowMat.SetColor("_BaseColor", new Color(3.2f, 1.1f, .2f, 1f));
            EditorUtility.SetDirty(glowMat);
            var hg = new MeshBatch();
            for (int i = 1; i < 9; i++)
            {
                var q = Quaternion.Euler(0f, i * 40f, 0f);
                hg.Cyl(glowMat, q * new Vector3(0f, .21f, DrumR + .002f), .019f, .019f, .002f, 8, true, q * Quaternion.Euler(90f, 0f, 0f));
            }
            hg.Box(glowMat, new Vector3(0f, .2f, DrumR + .003f), new Vector3(.12f, .1f, .002f));
            var holeGlow = Dynamic(hg, inc, "HoleGlow", false);

            // ---------- 火 ----------
            var fire = AssetDatabase.LoadAssetAtPath<Material>(OfudaSealSetup.FireMat);
            var soft = AssetDatabase.LoadAssetAtPath<Material>(OfudaSealSetup.AshMat);
            ParticleSystem flames = null, embers = null, smoke = null;
            if (fire == null || soft == null)
                Debug.LogWarning("[Hako Art] 焚烧炉：缺少粒子材质（先跑“符纸：贴上和烧掉”），这次没有火");
            else
            {
                flames = OfudaSealSetup.Fx(inc, "Flames", fire, 120);
                flames.transform.localPosition = new Vector3(0f, DrumTop - .12f, 0f);
                {
                    var main = flames.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, .95f);
                    main.startSpeed = 0f;
                    main.startSize = new ParticleSystem.MinMaxCurve(.28f, .55f);
                    main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                    var sh = flames.shape;
                    sh.shapeType = ParticleSystemShapeType.Circle;
                    sh.radius = DrumR - .09f;
                    sh.rotation = new Vector3(90f, 0f, 0f);
                    OfudaSealSetup.World(flames, new Vector2(-.12f, .12f), new Vector2(1.1f, 2.1f), new Vector2(-.12f, .12f));
                    OfudaSealSetup.Colors(flames,
                        new[] { (0f, new Color(1f, .78f, .38f)), (.25f, new Color(1f, .42f, .08f)), (.7f, new Color(.7f, .14f, .03f)), (1f, new Color(.2f, .03f, 0f)) },
                        new[] { (0f, 0f), (.12f, .34f), (.6f, .22f), (1f, 0f) });
                    var sol = flames.sizeOverLifetime;
                    sol.enabled = true;
                    sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .7f), new Keyframe(.25f, 1f), new Keyframe(1f, .25f)));
                }
                embers = OfudaSealSetup.Fx(inc, "Embers", fire, 120);
                embers.transform.localPosition = new Vector3(0f, DrumTop, 0f);
                {
                    var main = embers.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
                    main.startSpeed = 0f;
                    main.startSize = new ParticleSystem.MinMaxCurve(.012f, .028f);
                    main.gravityModifier = -.03f;
                    var sh = embers.shape;
                    sh.shapeType = ParticleSystemShapeType.Circle;
                    sh.radius = DrumR - .06f;
                    sh.rotation = new Vector3(90f, 0f, 0f);
                    OfudaSealSetup.World(embers, new Vector2(-.45f, .45f), new Vector2(1f, 2.6f), new Vector2(-.45f, .45f));
                    OfudaSealSetup.Colors(embers, new[] { (0f, new Color(1f, .8f, .4f)), (1f, new Color(1f, .25f, .04f)) }, new[] { (0f, 1f), (.7f, .8f), (1f, 0f) });
                    var noise = embers.noise;
                    noise.enabled = true;
                    noise.strength = .5f;
                    noise.frequency = 1.1f;
                }
                smoke = OfudaSealSetup.Fx(inc, "Smoke", soft, 80);
                smoke.transform.localPosition = new Vector3(0f, DrumTop + .5f, 0f);
                {
                    var main = smoke.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5f);
                    main.startSpeed = 0f;
                    main.startSize = new ParticleSystem.MinMaxCurve(.55f, .9f);
                    main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(.05f, .05f, .05f, .32f), new Color(.12f, .11f, .1f, .22f));
                    var sh = smoke.shape;
                    sh.shapeType = ParticleSystemShapeType.Circle;
                    sh.radius = DrumR - .1f;
                    sh.rotation = new Vector3(90f, 0f, 0f);
                    OfudaSealSetup.World(smoke, new Vector2(-.1f, .25f), new Vector2(.8f, 1.3f), new Vector2(-.1f, .15f));
                    OfudaSealSetup.Colors(smoke, new[] { (0f, Color.white), (1f, Color.white) }, new[] { (0f, 0f), (.15f, 1f), (.6f, .7f), (1f, 0f) });
                    var sol = smoke.sizeOverLifetime;
                    sol.enabled = true;
                    sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .5f), new Keyframe(1f, 2.4f)));
                }
            }

            var lg = ArtKit.Empty(inc, "Glow", new Vector3(0f, DrumTop + .3f, 0f)).gameObject;
            var light = lg.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .5f, .18f);
            light.range = 9f;
            light.intensity = 0f;
            light.shadows = LightShadows.Soft;
            light.enabled = false;

            var stand = ArtKit.Empty(inc, "InteractPoint", new Vector3(0f, 0f, 1f));
            stand.localRotation = Quaternion.Euler(0f, 180f, 0f);
            cv.EditorConfigure(remains, wood.gameObject, gas.gameObject, burntGo, holeGlow, flames, embers, smoke, light, stand);
        }
    }
}
