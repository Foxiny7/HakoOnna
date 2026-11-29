using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 符纸贴在东西上、烧掉的样子：预制体 Resources/Items/Ofuda_Stuck（<see cref="OfudaSeal"/>）。
    /// <list type="bullet">
    /// <item>纸：物品模型 Item_Ofuda 立起来（+Z 朝外、+Y 是上方）。平时用 M_Ofuda；烧的时候换成 M_Ofuda_Burn
    ///   （URP Lit + Alpha Clip，贴图 T_Ofuda_BurnBase 的 A 通道是“先后顺序”：从下端往上、带噪声）。</item>
    /// <item>火线和焦边：同一个网格再画一层，着色器 HakoOnna/BurnEdge。</item>
    /// <item>火苗、火星、纸灰：3 个粒子系统；一盏橙色点光（不投影）。</item>
    /// <item>命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.OfudaSealSetup.SetupAll -quit
    ///   （ReviewShots 另外出审核图）。要先跑过 ItemArtSetup（它出 M_Ofuda）。</item>
    /// </list>
    /// </summary>
    internal static class OfudaSealSetup
    {
        const string Fbx = "Assets/_Art/Models/Items/Item_Ofuda.fbx";
        const string TexDir = "Assets/_Art/Textures/Items/Ofuda";
        const string BasePng = TexDir + "/T_Ofuda_Base.png";
        const string BurnPng = TexDir + "/T_Ofuda_BurnBase.png";
        const string DotPng = "Assets/_Art/Textures/Items/Fx/T_FxSoftDot.png";
        internal const string MatDir = "Assets/_Art/Materials/Items";
        const string PaperMat = MatDir + "/M_Ofuda.mat";
        const string BurnMat = MatDir + "/M_Ofuda_Burn.mat";
        const string EdgeMat = MatDir + "/M_Ofuda_BurnEdge.mat";
        internal const string FireMat = MatDir + "/MX_OfudaFire.mat";
        internal const string AshMat = MatDir + "/MX_OfudaAsh.mat";
        const string PrefabPath = "Assets/_Art/Resources/" + OfudaSeal.ResourcePath + ".prefab";

        // 和 OfudaSeal 里的常量一致
        const float OrderMin = .06f, OrderSpan = .78f;

        /// <summary>物品模型（平躺：正面朝 +Y，长边沿 Z）→ 贴着的姿势（正面朝 +Z，字的上方朝 +Y）。</summary>
        static readonly Quaternion Stand = Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, TopAtPlusZ ? 180f : 0f, 0f);
        const bool TopAtPlusZ = true;    // 大印和大字那一头在物品模型的 +Z

        [MenuItem("Hako/Art/符纸：贴上和烧掉", priority = 61)]
        public static void SetupAll()
        {
            var paperMat = AssetDatabase.LoadAssetAtPath<Material>(PaperMat);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
            if (paperMat == null || source == null)
            {
                Debug.LogError("[Hako Ofuda] 缺少 M_Ofuda 或 Item_Ofuda.fbx（先跑“物品：材质、预制体和目录”）");
                return;
            }
            ArtKit.EnsureFolder(Path.GetDirectoryName(DotPng).Replace('\\', '/'));
            var burnTex = BuildBurnTexture(source, out float length);
            var dot = BuildDot();

            var burnMat = Upsert(BurnMat, () => new Material(paperMat));
            burnMat.CopyPropertiesFromMaterial(paperMat);
            burnMat.SetTexture("_BaseMap", burnTex);
            burnMat.SetFloat("_AlphaClip", 1f);
            burnMat.SetFloat("_Cutoff", 0f);
            burnMat.EnableKeyword("_ALPHATEST_ON");
            burnMat.SetOverrideTag("RenderType", "TransparentCutout");
            burnMat.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(burnMat);

            var edgeShader = Shader.Find("HakoOnna/BurnEdge");
            if (edgeShader == null) throw new InvalidOperationException("缺少着色器 HakoOnna/BurnEdge");
            var edgeMat = Upsert(EdgeMat, () => new Material(edgeShader));
            edgeMat.shader = edgeShader;
            edgeMat.SetTexture("_BurnMap", burnTex);
            edgeMat.SetFloat("_Burn", -.3f);
            edgeMat.SetFloat("_EmberWidth", .03f);
            edgeMat.SetFloat("_CharWidth", .13f);
            edgeMat.SetColor("_EmberColor", new Color(4f, 1.1f, .15f, 1f));
            edgeMat.SetColor("_CharColor", new Color(.02f, .015f, .01f, 1f));
            EditorUtility.SetDirty(edgeMat);

            var fire = ParticleMat(FireMat, dot, new Color(2.6f, 1.9f, 1.2f, 1f), true);
            var ashMat = ParticleMat(AshMat, dot, Color.white, false);

            BuildPrefab(source, paperMat, burnMat, edgeMat, fire, ashMat, length);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Hako Ofuda] 预制体 {PrefabPath}，纸长 {length * 100f:0.0} cm");
        }

        internal static Material Upsert(string path, Func<Material> make)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = make();
            m.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ------------------------------------------------------------------ “先后顺序”贴图
        /// <summary>
        /// 底色贴图的 RGB 照抄，A 通道写每个地方第几个烧到（0 最先、1 最后）：按贴着的姿势从下往上，左下角先着，边缘参差。
        /// 做法：把模型的每个三角形画进它自己的 UV 里，按顶点的位置插值。
        /// </summary>
        static Texture2D BuildBurnTexture(GameObject source, out float length)
        {
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(File.ReadAllBytes(BasePng));
            int n = src.width;
            if (src.height != n) throw new InvalidOperationException("T_Ofuda_Base 不是方的");
            var px = src.GetPixels32();
            Object.DestroyImmediate(src);
            var order = new float[n * n];
            var filled = new bool[n * n];

            var filters = source.GetComponentsInChildren<MeshFilter>(true);
            var bounds = new Bounds();
            bool first = true;
            foreach (var mf in filters)
            {
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var p = Stand * mf.transform.localToWorldMatrix.MultiplyPoint3x4(v);
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                    else bounds.Encapsulate(p);
                }
            }
            length = bounds.size.y;
            float halfW = bounds.extents.x;

            float Order(Vector3 p)
            {
                float v = Mathf.InverseLerp(bounds.min.y, bounds.max.y, p.y);
                float x = Mathf.InverseLerp(-halfW, halfW, p.x);
                float fbm = .55f * Mathf.PerlinNoise(p.x * 55f + 3.1f, p.y * 55f + 7.7f)
                            + .30f * Mathf.PerlinNoise(p.x * 140f + 11.3f, p.y * 140f + 2.9f)
                            + .15f * Mathf.PerlinNoise(p.x * 330f + 5.5f, p.y * 330f + 9.1f);
                return OrderMin + (OrderSpan - .06f) * v + .06f * x + .14f * Mathf.Clamp01(fbm);
            }

            foreach (var mf in filters)
            {
                var mesh = mf.sharedMesh;
                var verts = mesh.vertices;
                var uvs = mesh.uv;
                var tris = mesh.triangles;
                var mat = mf.transform.localToWorldMatrix;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    Vector2 a = uvs[tris[t]] * n, b = uvs[tris[t + 1]] * n, c = uvs[tris[t + 2]] * n;
                    Vector3 pa = Stand * mat.MultiplyPoint3x4(verts[tris[t]]);
                    Vector3 pb = Stand * mat.MultiplyPoint3x4(verts[tris[t + 1]]);
                    Vector3 pc = Stand * mat.MultiplyPoint3x4(verts[tris[t + 2]]);
                    float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                    if (Mathf.Abs(area) < 1e-9f) continue;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x) - 1f), 0, n - 1);
                    int x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x) + 1f), 0, n - 1);
                    int y0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y) - 1f), 0, n - 1);
                    int y1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y) + 1f), 0, n - 1);
                    for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float qx = x + .5f, qy = y + .5f;
                        float wa = ((b.x - qx) * (c.y - qy) - (c.x - qx) * (b.y - qy)) / area;
                        float wb = ((c.x - qx) * (a.y - qy) - (a.x - qx) * (c.y - qy)) / area;
                        float wc = 1f - wa - wb;
                        const float e = -.02f;          // 边上多画一点，接缝不漏
                        if (wa < e || wb < e || wc < e) continue;
                        order[y * n + x] = Order(pa * wa + pb * wb + pc * wc);
                        filled[y * n + x] = true;
                    }
                }
            }

            // 往空的地方扩 8 个像素（mip 和双线性不会吃到空白）
            for (int pass = 0; pass < 8; pass++)
            {
                var add = new System.Collections.Generic.List<(int, float)>();
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    if (filled[i]) continue;
                    float sum = 0f;
                    int k = 0;
                    if (x > 0 && filled[i - 1]) { sum += order[i - 1]; k++; }
                    if (x < n - 1 && filled[i + 1]) { sum += order[i + 1]; k++; }
                    if (y > 0 && filled[i - n]) { sum += order[i - n]; k++; }
                    if (y < n - 1 && filled[i + n]) { sum += order[i + n]; k++; }
                    if (k > 0) add.Add((i, sum / k));
                }
                foreach (var (i, v) in add) { order[i] = v; filled[i] = true; }
            }

            for (int i = 0; i < px.Length; i++)
                px[i].a = (byte)Mathf.RoundToInt(Mathf.Clamp01(filled[i] ? order[i] : 1f) * 255f);
            var dst = new Texture2D(n, n, TextureFormat.RGBA32, false);
            dst.SetPixels32(px);
            dst.Apply();
            File.WriteAllBytes(BurnPng, dst.EncodeToPNG());
            Object.DestroyImmediate(dst);
            AssetDatabase.ImportAsset(BurnPng, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(BurnPng);
            if (imp.alphaSource != TextureImporterAlphaSource.FromInput || imp.alphaIsTransparency || imp.wrapMode != TextureWrapMode.Clamp
                || !imp.sRGBTexture || imp.maxTextureSize != 1024)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = true;
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.alphaIsTransparency = false;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.maxTextureSize = 1024;
                imp.mipmapEnabled = true;
                imp.textureCompression = TextureImporterCompression.Compressed;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(BurnPng);
        }

        /// <summary>粒子用的软圆点（白色，A 从中心到边缘淡出）。</summary>
        static Texture2D BuildDot()
        {
            const int n = 64;
            if (AssetImporter.GetAtPath(DotPng) == null)
            {
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x + .5f - n / 2f, y + .5f - n / 2f).magnitude / (n / 2f);
                    float a = Mathf.Clamp01(1f - r);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * a * (3f - 2f * a) * 255f));
                }
                t.SetPixels32(px);
                t.Apply();
                File.WriteAllBytes(DotPng, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(DotPng, ImportAssetOptions.ForceUpdate);
            }
            var imp = (TextureImporter)AssetImporter.GetAtPath(DotPng);
            if (!imp.alphaIsTransparency || imp.wrapMode != TextureWrapMode.Clamp)
            {
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.maxTextureSize = n;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(DotPng);
        }

        static Material ParticleMat(string path, Texture2D tex, Color color, bool additive)
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh == null) throw new InvalidOperationException("缺少 URP Particles/Unlit");
            var m = Upsert(path, () => new Material(sh));
            m.shader = sh;
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent + (additive ? 2 : 1);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ 预制体
        static void BuildPrefab(GameObject source, Material paperMat, Material burnMat, Material edgeMat, Material fire, Material ashMat,
            float length)
        {
            var root = new GameObject("Ofuda_Stuck");
            var seal = root.AddComponent<OfudaSeal>();
            var pose = new GameObject("Pose").transform;
            pose.SetParent(root.transform, false);
            pose.localRotation = Stand;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(source, pose);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            var paper = model.GetComponentsInChildren<MeshRenderer>(true).First();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.sharedMaterials = Enumerable.Repeat(paperMat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                r.shadowCastingMode = ShadowCastingMode.Off;      // 贴在面上，不用投影
                r.receiveShadows = true;
            }
            // 把纸的中心挪到原点（物品模型的原点在底面中心，长边方向可能差一点）
            var b = paper.bounds;
            pose.localPosition = -new Vector3(b.center.x, b.center.y, b.min.z);

            var edgeGo = new GameObject("Edge");
            edgeGo.transform.SetParent(paper.transform, false);
            edgeGo.AddComponent<MeshFilter>().sharedMesh = paper.GetComponent<MeshFilter>().sharedMesh;
            var edge = edgeGo.AddComponent<MeshRenderer>();
            edge.sharedMaterial = edgeMat;
            edge.shadowCastingMode = ShadowCastingMode.Off;
            edge.receiveShadows = false;
            edge.enabled = false;

            var flames = Fx(root.transform, "Flames", fire, 80);
            {
                var main = flames.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.22f, .42f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(.028f, .055f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var em = flames.emission;
                em.rateOverTime = 70f;
                var sh = flames.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(.055f, .012f, .004f);
                World(flames, new Vector2(-.05f, .05f), new Vector2(.35f, .7f), new Vector2(-.02f, .02f));
                Colors(flames, new[] { (0f, new Color(1f, .95f, .7f)), (.25f, new Color(1f, .6f, .15f)), (.7f, new Color(.8f, .2f, .05f)), (1f, new Color(.3f, .05f, 0f)) },
                    new[] { (0f, 0f), (.1f, 1f), (.6f, .6f), (1f, 0f) });
                var sol = flames.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .6f), new Keyframe(.3f, 1f), new Keyframe(1f, .3f)));
            }
            var sparks = Fx(root.transform, "Sparks", fire, 40);
            {
                var main = sparks.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.4f, .9f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(.004f, .009f);
                main.gravityModifier = -.05f;
                var em = sparks.emission;
                em.rateOverTime = 14f;
                var sh = sparks.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(.055f, .012f, .004f);
                World(sparks, new Vector2(-.25f, .25f), new Vector2(.25f, .9f), new Vector2(-.05f, .3f));
                Colors(sparks, new[] { (0f, new Color(1f, .8f, .4f)), (1f, new Color(1f, .3f, .05f)) }, new[] { (0f, 1f), (.7f, .9f), (1f, 0f) });
                var noise = sparks.noise;
                noise.enabled = true;
                noise.strength = .3f;
                noise.frequency = 2f;
            }
            var ash = Fx(root.transform, "Ash", ashMat, 40);
            {
                var main = ash.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1f, 1.6f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(.006f, .016f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(.05f, .045f, .04f, .85f), new Color(.16f, .15f, .14f, .7f));
                main.gravityModifier = .12f;
                var em = ash.emission;
                em.rateOverTime = 9f;
                var sh = ash.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(.055f, .03f, .004f);
                World(ash, new Vector2(-.08f, .08f), new Vector2(-.05f, .15f), new Vector2(-.02f, .12f));
                Colors(ash, new[] { (0f, Color.white), (1f, Color.white) }, new[] { (0f, 0f), (.1f, 1f), (.75f, 1f), (1f, 0f) });
                var noise = ash.noise;
                noise.enabled = true;
                noise.strength = .12f;
                noise.frequency = 1.2f;
            }

            var lg = new GameObject("Glow");
            lg.transform.SetParent(root.transform, false);
            lg.transform.localPosition = new Vector3(0f, 0f, .06f);
            var light = lg.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .52f, .2f);
            light.range = 2.2f;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            light.enabled = false;

            var so = new SerializedObject(seal);
            so.FindProperty("paper").objectReferenceValue = paper;
            so.FindProperty("edge").objectReferenceValue = edge;
            so.FindProperty("paperBurnMaterial").objectReferenceValue = burnMat;
            so.FindProperty("flames").objectReferenceValue = flames;
            so.FindProperty("sparks").objectReferenceValue = sparks;
            so.FindProperty("ash").objectReferenceValue = ash;
            so.FindProperty("glow").objectReferenceValue = light;
            so.FindProperty("length").floatValue = length;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
        }

        internal static ParticleSystem Fx(Transform parent, string name, Material mat, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.maxParticles = max;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        internal static void World(ParticleSystem ps, Vector2 x, Vector2 y, Vector2 z)
        {
            var v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(x.x, x.y);
            v.y = new ParticleSystem.MinMaxCurve(y.x, y.y);
            v.z = new ParticleSystem.MinMaxCurve(z.x, z.y);
        }

        internal static void Colors(ParticleSystem ps, (float, Color)[] colors, (float, float)[] alphas)
        {
            var g = new Gradient();
            g.SetKeys(colors.Select(c => new GradientColorKey(c.Item2, c.Item1)).ToArray(),
                alphas.Select(a => new GradientAlphaKey(a.Item2, a.Item1)).ToArray());
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        // ------------------------------------------------------------------ 审核图
        /// <summary>命令行用：先生成，再出审核图。</summary>
        public static void SetupAndReview()
        {
            SetupAll();
            AssetDatabase.Refresh();
            ReviewShots();
        }

        const string ShotDir = "Docs/screenshots/items";
        const int Tile = 640;

        /// <summary>
        /// 审核图两张：8 种容器各贴两张符纸（挂着锁，场景里的 1.25 倍大小）；一张符纸从没烧到快烧完的 4 个瞬间。
        /// 在临时预览场景里拍，只有两盏方向光，不是游戏里的灯光。
        /// </summary>
        [MenuItem("Hako/Art/符纸：出审核图", priority = 62)]
        public static void ReviewShots()
        {
            var sealPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (sealPrefab == null) { Debug.LogError("[Hako Ofuda] 先跑“符纸：贴上和烧掉”"); return; }
            Directory.CreateDirectory(ShotDir);
            string date = DateTime.Now.ToString("yyyy-MM-dd");
            var kinds = (ContainerKind[])Enum.GetValues(typeof(ContainerKind));
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                AddLight(scene, "Key", new Vector3(38f, -28f, 0f), 1.5f, new Color(1f, .96f, .9f));
                AddLight(scene, "Fill", new Vector3(20f, 140f, 0f), .6f, new Color(.8f, .86f, 1f));
                var cam = AddCamera(scene);

                var sheet = new Color32[Tile * 4 * Tile * 2];
                OfudaSeal burnSeal = null;
                Transform burnVisual = null;
                for (int i = 0; i < kinds.Length; i++)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ContainerPrefabBuilder.PathFor(kinds[i], "A"));
                    if (prefab == null) continue;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                    go.transform.position = new Vector3(i * 6f, 0f, 0f);
                    go.transform.localScale = Vector3.one * 1.25f;
                    var cv = go.GetComponentInChildren<ContainerVisual>();
                    cv.SetLockedImmediate(true);
                    for (int k = 0; k < 2; k++)
                    {
                        OfudaSeal.ContainerPose(cv, k, out var parent, out var pos, out var rot);
                        var s = ((GameObject)PrefabUtility.InstantiatePrefab(sealPrefab, scene)).GetComponent<OfudaSeal>();
                        s.Place(parent, pos, rot);
                        if (kinds[i] == ContainerKind.Tansu && k == 0) { burnSeal = s; burnVisual = parent; }
                    }
                    var size = ContainerPrefabBuilder.Sizes[kinds[i]] * 1.25f;
                    var target = go.transform.position + new Vector3(0f, size.y * .55f, size.z / 2f);
                    float dist = Mathf.Max(size.x, size.y) * 1.25f + .9f;
                    cam.transform.position = target + new Vector3(-.38f, .22f, 1f).normalized * dist;
                    cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, Vector3.up);
                    Blit(Shoot(cam, Tile, Tile), Tile, sheet, Tile * 4, (i % 4) * Tile, (1 - i / 4) * Tile);
                }
                Save(sheet, Tile * 4, Tile * 2, $"{ShotDir}/ofuda_stuck_{date}.png");

                if (burnSeal != null)
                {
                    var strip = new Color32[Tile * 4 * Tile];
                    var c = burnSeal.transform.position;
                    cam.transform.position = c + new Vector3(-.12f, .06f, .42f);
                    cam.transform.rotation = Quaternion.LookRotation(c - cam.transform.position, Vector3.up);
                    float[] ts = { -1f, .25f, .5f, .8f };
                    for (int k = 0; k < ts.Length; k++)
                    {
                        if (ts[k] >= 0f)
                        {
                            burnSeal.PreviewBurn(ts[k]);
                            foreach (var ps in burnSeal.GetComponentsInChildren<ParticleSystem>(true))
                                ps.Simulate(.9f, true, true);
                        }
                        Blit(Shoot(cam, Tile, Tile), Tile, strip, Tile * 4, k * Tile, 0);
                    }
                    Save(strip, Tile * 4, Tile, $"{ShotDir}/ofuda_burn_{date}.png");
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            Debug.Log($"[Hako Ofuda] 审核图在 {ShotDir}");
        }

        static void AddLight(Scene scene, string name, Vector3 euler, float intensity, Color color)
        {
            var lg = new GameObject(name);
            SceneManager.MoveGameObjectToScene(lg, scene);
            lg.transform.rotation = Quaternion.Euler(euler);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.color = color;
            l.shadows = LightShadows.None;
        }

        static Camera AddCamera(Scene scene)
        {
            var cg = new GameObject("ReviewCamera");
            SceneManager.MoveGameObjectToScene(cg, scene);
            var cam = cg.AddComponent<Camera>();
            cam.scene = scene;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.11f, .11f, .12f, 1f);
            cam.fieldOfView = 32f;
            cam.nearClipPlane = .05f;
            cam.farClipPlane = 40f;
            cam.allowHDR = false;
            var extra = cg.AddComponent<UniversalAdditionalCameraData>();
            extra.renderPostProcessing = false;
            extra.renderShadows = false;
            return cam;
        }

        internal static Color32[] Shoot(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            rt.Create();
            cam.targetTexture = rt;
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            var px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            rt.Release();
            return px;
        }

        internal static void Blit(Color32[] src, int size, Color32[] dst, int dstW, int ox, int oy)
        {
            for (int y = 0; y < size; y++)
                Array.Copy(src, y * size, dst, (oy + y) * dstW + ox, size);
        }

        internal static void Save(Color32[] px, int w, int h, string path)
        {
            for (int i = 0; i < px.Length; i++) px[i].a = 255;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
