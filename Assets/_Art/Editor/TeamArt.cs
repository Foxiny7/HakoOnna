using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 右边队友栏（返工 7.11，用户 2026-12-03）用的美术：
    /// <list type="bullet">
    /// <item>五个人的头像：从探索者模型渲染，胸口以上、4:5（卡片 86×108）。正常一张、黑白遗影一张（Portrait_名字_Mourning）。</item>
    /// <item>被拖进箱子的人：箱子底下渗到地上的一摊血（用户：“箱子底下渗到地上就好了”）。代码画的贴图 + 湿的透明材质。</item>
    /// </list>
    /// 菜单 Hako/Art/队友栏；批处理 -executeMethod HakoOnna.Art.EditorTools.TeamArt.Build，检查图在 Logs/teamart/。
    /// 游戏里：NetworkPlayer.Teammates.cs 读头像，TeamWatch.cs 的 BloodPool 读材质。
    /// </summary>
    internal static class TeamArt
    {
        const string PortraitDir = "Assets/_Art/Resources/Portraits";
        const string TeamDir = "Assets/_Art/Resources/Team";
        const string BloodPng = TeamDir + "/T_BloodPool.png";
        const string BloodMat = TeamDir + "/M_BloodPool.mat";
        const string BloodSource = "Assets/_Art/Materials/Detail/MH_BloodDrag.mat";
        const string CheckDir = "Logs/teamart";

        // 圆头像，只要脸（用户 2026-12-03：“改成圆形的头像，不用半身照 主要脸部就可以了”）。
        // 1080 高的屏上直径 80 → 头像 320×320（4 倍，4K 也够），渲染时再大一倍缩下来当抗锯齿；圆外透明。
        const int W = 320, H = 320, Super = 2;
        // 取景：画面高 0.3 米，两眼在上沿往下 45%（下巴、头顶、帽子都在圆里）；镜头略偏 6°
        const float FrameTall = .3f, EyesFromTop = .45f, Fov = 20f, Turn = 6f;

        [MenuItem("Hako/Art/队友栏")]
        public static void Build()
        {
            Directory.CreateDirectory(PortraitDir);
            Directory.CreateDirectory(TeamDir);
            Directory.CreateDirectory(CheckDir);
            var sheet = BakePortraits();
            BakeBlood();
            AssetDatabase.SaveAssets();
            File.WriteAllBytes(Path.Combine(CheckDir, "portraits.png"), sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            Debug.Log("[Hako Team] 头像 → " + PortraitDir + "，血迹 → " + BloodMat + "，检查图 → " + CheckDir);
        }

        /// <summary>
        /// 拍队友栏截图用的开发版，放在 Builds/TeamCheck（和 PhaseOneSetup.Build 一样的两个场景、一样的选项），
        /// 这样有人正在玩 Builds/PhaseOne 时也能打包。批处理 -executeMethod HakoOnna.Art.EditorTools.TeamArt.BuildCheck。
        /// </summary>
        /// <summary>批处理一次做完：烘焙头像和血迹，再打 Builds/TeamCheck。</summary>
        public static void BakeAndBuildCheck()
        {
            Build();
            BuildCheck();
        }

        public static void BuildCheck()
        {
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/_Game/Scenes/LocalMultiplayer.unity", "Assets/_Art/Scenes/House_Blockout.unity" },
                locationPathName = "Builds/TeamCheck/HakoOnna.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            });
            if (result == null || result.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new System.InvalidOperationException("[Hako Team] 打包失败");
            Debug.Log("[Hako Team] 开发版 → Builds/TeamCheck/HakoOnna.exe");
        }

        // ------------------------------------------------------------------ 头像

        static Texture2D BakePortraits()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            var ambient = new Color(.2f, .2f, .22f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(ambient);
            RenderSettings.ambientProbe = probe;

            // 主光左上偏暖、补光右边偏冷、轮廓光从后上方
            var key = AddLight("Key", new Vector3(.55f, -.5f, -1f), new Color(1f, .93f, .84f), 1.25f, true);
            AddLight("Fill", new Vector3(-.7f, -.1f, -1f), new Color(.78f, .85f, 1f), .32f, false);
            AddLight("Rim", new Vector3(-.45f, -.4f, 1f), new Color(.92f, .95f, 1f), 1.1f, false);
            RenderSettings.sun = key;

            var cam = new GameObject("PortraitCam").AddComponent<Camera>();
            cam.nearClipPlane = .05f;
            cam.farClipPlane = 20f;
            cam.fieldOfView = Fov;
            cam.clearFlags = CameraClearFlags.SolidColor;

            var names = ExplorerVisual.Names;
            var sheet = new Texture2D(W * names.Length, H * 2, TextureFormat.RGB24, false);
            var controller = ExplorerAnimSetup.LoadController(out _);
            for (int i = 0; i < names.Length; i++)
            {
                var v = ExplorerVisual.Spawn(names[i], null);
                v.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // 脸朝 +Z
                var animator = v.Animator;
                if (controller && animator)
                {
                    animator.runtimeAnimatorController = controller;
                    animator.Play(ExplorerVisual.StateStand, 0, .3f);
                    animator.Update(0f);
                }
                var eyes = v.Eyes.position;
                float distance = FrameTall * .5f / Mathf.Tan(Fov * .5f * Mathf.Deg2Rad);
                var centre = new Vector3(eyes.x, eyes.y - FrameTall * (.5f - EyesFromTop), eyes.z);
                var way = Quaternion.Euler(0f, Turn, 0f) * Vector3.forward;
                cam.transform.SetPositionAndRotation(centre + way * distance + Vector3.up * .03f,
                    Quaternion.LookRotation(-way + Vector3.down * .03f / distance));

                // 黑底、白底各拍一次，差出透明度，再垫上画的背景
                var black = Shoot(cam, Color.black);
                var white = Shoot(cam, Color.white);
                var normal = new Color[W * H];
                var mourning = new Color[W * H];
                var noise = new System.Random(17 + i);
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        Color a = Average(black, x, y), b = Average(white, x, y);
                        float alpha = Mathf.Clamp01(1f - ((b.r - a.r) + (b.g - a.g) + (b.b - a.b)) / 3f);
                        var person = alpha > .001f ? new Color(a.r / alpha, a.g / alpha, a.b / alpha) : Color.black;
                        float u = (x + .5f) / W, w = (y + .5f) / H;
                        float grain = (float)(noise.NextDouble() - .5);
                        // 圆外透明，边上软一个半像素
                        float dx = u - .5f, dy = w - .5f;
                        float round = Mathf.Clamp01((.5f - Mathf.Sqrt(dx * dx + dy * dy)) * W / 1.5f);
                        var n = Normal(person, alpha, u, w, grain);
                        var m = Mourning(person, alpha, u, w, grain);
                        n.a = m.a = round;
                        normal[y * W + x] = n;
                        mourning[y * W + x] = m;
                    }
                Save(normal, $"{PortraitDir}/Portrait_{names[i]}.png");
                Save(mourning, $"{PortraitDir}/Portrait_{names[i]}_Mourning.png");
                // 检查图垫在深灰上
                var under = new Color(.1f, .1f, .1f, 1f);
                sheet.SetPixels(i * W, H, W, H, System.Array.ConvertAll(normal, c => Color.Lerp(under, c, c.a)));
                sheet.SetPixels(i * W, 0, W, H, System.Array.ConvertAll(mourning, c => Color.Lerp(under, c, c.a)));
                Object.DestroyImmediate(v.gameObject);
            }
            sheet.Apply();
            return sheet;
        }

        static Light AddLight(string name, Vector3 forward, Color colour, float intensity, bool shadows)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = colour;
            light.intensity = intensity;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.transform.rotation = Quaternion.LookRotation(forward);
            return light;
        }

        // 拍下来的像素（W·Super × H·Super，从下往上一行一行）
        static Color[] Shoot(Camera cam, Color background)
        {
            int w = W * Super, h = H * Super;
            cam.backgroundColor = background;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            cam.targetTexture = rt;
            Texture2D tex = null;
            // 第一次常常是着色器还没准备好的样子，拍两次
            for (int pass = 0; pass < 2; pass++)
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                if (!tex) tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
            }
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            var pixels = tex.GetPixels();
            Object.DestroyImmediate(tex);
            return pixels;
        }

        // 大图里 Super×Super 一格的平均
        static Color Average(Color[] big, int x, int y)
        {
            var sum = Color.clear;
            for (int dy = 0; dy < Super; dy++)
                for (int dx = 0; dx < Super; dx++) sum += big[(y * Super + dy) * W * Super + x * Super + dx];
            return sum / (Super * Super);
        }

        // 正常的：暗的旧照相馆背景（头后面亮一点），颜色略褪、暗部偏暖，四角压暗，一点颗粒
        static Color Normal(Color person, float alpha, float u, float v, float grain)
        {
            float glow = Glow(u, v);
            var backdrop = Color.Lerp(new Color(.05f, .045f, .04f), new Color(.24f, .2f, .17f), glow);
            backdrop *= 1f + (Mathf.PerlinNoise(u * 5f + 3f, v * 5f + 1f) - .5f) * .18f;
            var c = Color.Lerp(backdrop, person, alpha);
            float grey = c.r * .299f + c.g * .587f + c.b * .114f;
            c = Color.Lerp(new Color(grey, grey, grey), c, .78f);
            c = new Color(Curve(c.r), Curve(c.g), Curve(c.b));
            c += new Color(.025f, .012f, 0f) * (1f - grey);
            c *= Vignette(u, v, .5f);
            c += new Color(grain, grain, grain) * .025f;
            c.a = 1f;
            return c;
        }

        // 遗影：黑白，背景是浅一点的灰，反差大一些，颗粒多一些
        static Color Mourning(Color person, float alpha, float u, float v, float grain)
        {
            float glow = Glow(u, v);
            float backdrop = Mathf.Lerp(.16f, .46f, glow) * (1f + (Mathf.PerlinNoise(u * 4f + 7f, v * 4f + 2f) - .5f) * .14f);
            float face = person.r * .299f + person.g * .587f + person.b * .114f;
            float grey = Mathf.Lerp(backdrop, face, alpha);
            grey = Curve(Curve(grey));
            grey *= Vignette(u, v, .42f);
            grey += grain * .035f;
            return new Color(grey, grey, grey, 1f);
        }

        // 头后面的亮处：中间偏上
        static float Glow(float u, float v)
        {
            float dx = (u - .5f) / .55f, dy = (v - .62f) / .6f;
            return Mathf.Clamp01(1f - (dx * dx + dy * dy));
        }

        static float Vignette(float u, float v, float strength)
        {
            float dx = u - .5f, dy = v - .55f;
            return 1f - strength * Mathf.Clamp01((dx * dx + dy * dy) * 2.2f);
        }

        // 一点 S 形反差
        static float Curve(float x)
        {
            x = Mathf.Clamp01(x);
            return Mathf.Lerp(x, x * x * (3f - 2f * x), .35f);
        }

        static void Save(Color[] pixels, string path)
        {
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.maxTextureSize = 512;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        // ------------------------------------------------------------------ 箱子底下的血

        // 贴图上沿（v = 1）在箱子底下，整条都是实的；往下（往箱子前面）摊开成几瓣，边上薄、颜色浅，外面几滴溅点。
        static void BakeBlood()
        {
            const int S = 256;
            var random = new System.Random(4211);
            var lobes = new float[4];
            for (int i = 0; i < lobes.Length; i++) lobes[i] = (float)random.NextDouble() * Mathf.PI * 2f;
            var drops = new (float c, float d, float r)[7];
            for (int i = 0; i < drops.Length; i++)
            {
                float angle = Mathf.Lerp(-62f, 62f, (float)random.NextDouble()) * Mathf.Deg2Rad;
                float reach = Edge(angle, lobes) + .03f + (float)random.NextDouble() * .07f;
                drops[i] = (Mathf.Sin(angle) * reach / .85f, Mathf.Cos(angle) * reach - .12f, .008f + (float)random.NextDouble() * .018f);
            }

            var pixels = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float c = ((x + .5f) / S - .5f) * 2f;   // -1 … 1 横着
                    float d = 1f - (y + .5f) / S;            // 0 在上沿（箱子底下）… 1 最前面
                    float px = c * .85f, py = d + .12f;
                    float r = Mathf.Sqrt(px * px + py * py);
                    float angle = Mathf.Atan2(px, py);
                    float edge = Edge(angle, lobes) + (Mathf.PerlinNoise(angle * 6f + 11f, 3.3f) - .5f) * .05f;
                    float inside = Mathf.Clamp01((edge - r) / .022f);
                    float thick = Mathf.Clamp01((edge - r) / .28f);
                    foreach (var drop in drops)
                    {
                        float dx = (c - drop.c) * .85f, dy = d - drop.d;
                        float near = Mathf.Clamp01((drop.r - Mathf.Sqrt(dx * dx + dy * dy)) / .006f);
                        if (near > inside)
                        {
                            inside = near;
                            thick = .25f;
                        }
                    }
                    if (inside <= 0f)
                    {
                        pixels[y * S + x] = new Color(.2f, .02f, .015f, 0f);
                        continue;
                    }
                    // 厚的地方近黑，边上偏亮偏棕；边缘一圈干得深一点
                    var colour = Color.Lerp(new Color(.32f, .035f, .025f), new Color(.085f, .006f, .005f), Mathf.Sqrt(thick));
                    float rim = Mathf.Clamp01((edge - r) / .03f);
                    colour *= Mathf.Lerp(.72f, 1f, rim) * (1f + (Mathf.PerlinNoise(c * 9f + 2f, d * 9f + 5f) - .5f) * .16f);
                    colour.a = inside * Mathf.Lerp(.78f, .97f, thick);
                    pixels[y * S + x] = colour;
                }
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(BloodPng, tex.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(CheckDir, "blood.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(BloodPng, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(BloodPng);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(BloodPng);

            // 材质：照 MH_BloodDrag（URP Lit 透明、不写深度、不投影），更湿
            var source = AssetDatabase.LoadAssetAtPath<Material>(BloodSource);
            if (!source)
            {
                Debug.LogError("[Hako Team] 没有 " + BloodSource);
                return;
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(BloodMat);
            bool fresh = !material;
            if (fresh) material = new Material(source);
            else material.CopyPropertiesFromMaterial(source);
            material.name = "M_BloodPool";
            material.SetTexture("_BaseMap", texture);
            material.SetTexture("_MainTex", texture);
            material.SetFloat("_Smoothness", .78f);
            material.SetColor("_BaseColor", Color.white);
            if (fresh) AssetDatabase.CreateAsset(material, BloodMat);
            else EditorUtility.SetDirty(material);
        }

        // 血边到上沿中间下面那一点的距离：几瓣叠起来
        static float Edge(float angle, float[] lobes) =>
            .8f + .12f * Mathf.Sin(3f * angle + lobes[0]) + .07f * Mathf.Sin(5f * angle + lobes[1]) +
            .04f * Mathf.Sin(8f * angle + lobes[2]) + .02f * Mathf.Sin(13f * angle + lobes[3]);
    }
}
