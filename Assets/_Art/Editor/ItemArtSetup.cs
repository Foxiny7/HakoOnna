using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 物品（外观已定稿的那些）：模型和贴图的导入设置、材质、预制体、图标、目录。
    /// <list type="bullet">
    /// <item>来源：Blender 脚本 Tools~/item_build.py + item_pack.py 出的
    ///   Models/Items/&lt;模型&gt;.fbx 和 Textures/Items/&lt;名字&gt;/T_&lt;名字&gt;_{Base,Normal,Mask}.png。</item>
    /// <item>生成：Materials/Items/M_&lt;名字&gt;.mat、Resources/Items/&lt;模型&gt;.prefab、
    ///   Textures/Items/Icons/Icon_&lt;名字&gt;.png、Resources/Items/ItemArtCatalog.asset。</item>
    /// <item>命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.SetupAll -quit</item>
    /// </list>
    /// 新物品外观定稿后，把模型名加进 <see cref="Models"/> 再跑一次。
    /// 有自己材质的零件（玻璃、夜光漆、镜面）和会动的物品（伏角计、血银镜、猎枪）见 ItemArtSetup.Parts.cs；
    /// 郁子的相框（照片和换照片）见 ItemArtSetup.Photo.cs。
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string ModelDir = "Assets/_Art/Models/Items";
        const string TexDir = "Assets/_Art/Textures/Items";
        const string MatDir = "Assets/_Art/Materials/Items";
        const string PrefabDir = "Assets/_Art/Resources/Items";
        const string IconDir = "Assets/_Art/Textures/Items/Icons";
        const string CatalogPath = "Assets/_Art/Resources/" + ItemArtCatalog.ResourcePath + ".asset";
        const string RevTag = "HakoArtRev", Rev = "item1";
        const int IconSize = 256;

        /// <summary>外观已定稿的物品（2026-11-28：第二批 7 件；同一天用户选了信玄袋当扩展背包的包，尸骨布包也定稿。
        /// 2026-11-29：第四批 11 件。2026-11-30：第一批的汽油桶，倒汽油（拿法 7）要用。2026-12-01：第五批的郁子的相框和电池，第六批的地图）。</summary>
        static readonly string[] Models =
        {
            "Item_Ofuda", "Item_Bucket", "Item_Rope", "Item_Pulley", "Item_Matches", "Item_Firewood", "Item_Radio",
            "Item_Bag_Shingen", "Item_Remains",
            "Item_Tonic", "Item_Omamori", "Item_DipNeedle", "Item_BloodMirror", "Item_Thermometer", "Item_MetalDetector",
            "Item_Nata", "Item_Kama", "Item_Bokken", "Item_Shotgun", "Item_ShellBox",
            "Item_Gasoline",
            "Item_PhotoFrame", "Item_Batteries",
            "Item_Map",
            BoxKeyModel, RoomKeyModel, GardenKeyModel,   // 第七批的三种钥匙（2026-12-01 定稿，ItemArtSetup.Keys.cs）
            "Item_Trap", "Item_TrapSprung", "Item_Film", "Item_CarKey",   // 捕兽夹、胶卷、直樹的车钥匙（2026-12-01 定稿，返工 7.12、7.13）
            "Item_Diary_Calendar",                      // 第一批的日历页，当第七本日记用（返工 7.16）
            "Item_Diary_Letter",                        // 第一批的信，当井的线索用（返工 2.2）
            "Item_Kokkuri",                             // 狐狗狸的纸（返工 7.15，2026-12-02）
            NotebookModel,                              // 第一批的日记本：2026-12-03 起拿在手上（拿法 4），从地面预制体挪到目录里
            NotebookOpenModel,                          // 日记本翻开（第九批，2026-12-03）：只在按 R 读的时候拿在手上（ItemArtSetup.Papers.cs）
        };

        static string Short(string model) => model.StartsWith("Item_", StringComparison.Ordinal) ? model.Substring(5) : model;

        [MenuItem("Hako/Art/物品：材质、预制体和目录", priority = 60)]
        public static void SetupAll()
        {
            ArtKit.EnsureFolder(MatDir);
            ArtKit.EnsureFolder(PrefabDir);
            ArtKit.EnsureFolder(IconDir);
            var entries = new List<ItemArtCatalog.Entry>();
            var report = new StringBuilder();
            foreach (string model in Models)
            {
                string fbx = $"{ModelDir}/{model}.fbx";
                if (AssetImporter.GetAtPath(fbx) == null)
                {
                    Debug.LogError($"[Hako Items] 缺少 {fbx}（先用 Blender 脚本导出）");
                    continue;
                }
                ConfigureModel(fbx);
                var mat = EnsureMaterial(model);
                var prefab = BuildPrefab(model, fbx, mat, out var bounds);
                Sprite icon = null;
                try { icon = RenderIcon(model, prefab, bounds); }
                catch (Exception e) { Debug.LogWarning($"[Hako Items] {model} 的图标没出来：{e.Message}"); }
                var entry = new ItemArtCatalog.Entry
                {
                    id = model, prefab = prefab, icon = icon,
                    footprint = new Vector2(bounds.size.x, bounds.size.z), height = bounds.size.y,
                };
                FillHold(entry);   // 拿在手上（ExplorerHands）：拿法、握点、第一人称的姿势
                if (model == CanModel) FillCan(entry);   // 拿法 7：汽油桶的提手、出油口、左手托的地方
                entries.Add(entry);
                if (entry.hold != HoldStyle.None) report.AppendLine($"  {model}: 拿法 {(int)entry.hold} {entry.hold}，片段 {entry.useClip}");
                report.AppendLine($"  {model}: {bounds.size.x * 100f:0.0} × {bounds.size.z * 100f:0.0} × {bounds.size.y * 100f:0.0} cm" +
                                  $"（X × Z × 高），底面中心偏移 {bounds.center.x * 1000f:0.0}, {bounds.min.y * 1000f:0.0}, {bounds.center.z * 1000f:0.0} mm");
            }
            var camera = CameraEntry();   // 美穂的相机：主菜单的模型，不在 Models 里（ItemArtSetup.Camera.cs）
            if (camera != null) entries.Add(camera);
            var catalog = AssetDatabase.LoadAssetAtPath<ItemArtCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ItemArtCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.EditorSetEntries(entries.ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Hako Items] {entries.Count} 件物品，目录 {CatalogPath}\n{report}");
        }

        // ------------------------------------------------------------------ 导入设置
        static void ConfigureModel(string path)
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(path);
            bool ok = imp.materialImportMode == ModelImporterMaterialImportMode.None && !imp.importAnimation
                      && imp.animationType == ModelImporterAnimationType.None && imp.useFileScale && imp.bakeAxisConversion
                      && !imp.importCameras && !imp.importLights && !imp.importBlendShapes && !imp.isReadable
                      && imp.meshCompression == ModelImporterMeshCompression.Off
                      && imp.importTangents == ModelImporterTangents.CalculateMikk;
            if (ok) return;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.importAnimation = false;
            imp.animationType = ModelImporterAnimationType.None;
            imp.globalScale = 1f;
            imp.useFileScale = true;
            imp.bakeAxisConversion = true;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            imp.isReadable = false;
            imp.meshCompression = ModelImporterMeshCompression.Off;
            imp.importNormals = ModelImporterNormals.Import;
            imp.importTangents = ModelImporterTangents.CalculateMikk;
            imp.SaveAndReimport();
        }

        enum Map { Base, Normal, Mask }

        static Texture2D EnsureTexture(string model, Map map)
        {
            string s = Short(model);
            string path = $"{TexDir}/{s}/T_{s}_{map}.png";
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp))
                throw new InvalidOperationException("缺少 " + path + "（先跑 Tools~/item_pack.py）");
            var type = map == Map.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool srgb = map == Map.Base;
            var alpha = map == Map.Mask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            bool ok = imp.textureType == type && imp.maxTextureSize == 2048 && imp.mipmapEnabled && !imp.isReadable
                      && imp.textureCompression == TextureImporterCompression.Compressed
                      && imp.wrapMode == TextureWrapMode.Clamp
                      && (map == Map.Normal || (imp.sRGBTexture == srgb && imp.alphaSource == alpha));
            if (!ok)
            {
                imp.textureType = type;
                if (map != Map.Normal)
                {
                    imp.sRGBTexture = srgb;
                    imp.alphaSource = alpha;
                    imp.alphaIsTransparency = false;
                }
                imp.maxTextureSize = 2048;
                imp.mipmapEnabled = true;
                imp.isReadable = false;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.textureCompression = TextureImporterCompression.Compressed;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ 材质
        /// <summary>URP Lit：Base + Normal + Mask（R 金属、G 遮蔽、A 光滑度）。</summary>
        static Material EnsureMaterial(string model)
        {
            string path = $"{MatDir}/M_{Short(model)}.mat";
            var baseMap = EnsureTexture(model, Map.Base);
            var normal = EnsureTexture(model, Map.Normal);
            var mask = EnsureTexture(model, Map.Mask);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = Path.GetFileNameWithoutExtension(path) };
            else if (m.GetTag(RevTag, false, "") == Rev && m.GetTexture("_BaseMap") == baseMap) return m;
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", mask);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetTexture("_OcclusionMap", mask);
            m.SetFloat("_OcclusionStrength", 1f);
            m.EnableKeyword("_OCCLUSIONMAP");
            m.SetFloat("_WorkflowMode", 1f);
            m.SetFloat("_Metallic", 1f);        // 有 _MetallicGlossMap 时金属度取贴图的 R
            m.SetFloat("_Smoothness", 1f);      // 这时它是乘在贴图 A 上的系数
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.DisableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", (float)CullMode.Back);
            m.SetOverrideTag("RenderType", "Opaque");
            m.renderQueue = -1;
            m.SetOverrideTag(RevTag, Rev);
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ 预制体
        static GameObject BuildPrefab(string model, string fbx, Material mat, out Bounds bounds)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            // 根物体不带旋转和缩放，程序可以随便摆；模型挂在下面，保留导入时的旋转
            // （Blender 是 Z 朝上，FBX 把“转成 Y 朝上”的那 −90° 记在模型节点上，清掉它物品就竖起来了）。
            var go = new GameObject(model);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(source, go.transform);
            inst.name = "Model";
            inst.transform.localPosition = Vector3.zero;
            var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException(fbx + " 里没有网格");
            bounds = renderers[0].bounds;
            foreach (var r in renderers)
            {
                var m = PartMaterial(r.name, mat, out bool casts);
                r.sharedMaterials = Enumerable.Repeat(m, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                r.shadowCastingMode = casts ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                bounds.Encapsulate(r.bounds);
            }
            RigParts(model, go);
            string path = $"{PrefabDir}/{model}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ------------------------------------------------------------------ 图标
        /// <summary>在一个临时预览场景里拍一张透明底的图标：从左前上方看，两盏灯。</summary>
        static Sprite RenderIcon(string model, GameObject prefab, Bounds bounds)
        {
            string path = $"{IconDir}/Icon_{Short(model)}.png";
            var scene = EditorSceneManager.NewPreviewScene();
            RenderTexture rt = null;
            Texture2D tex = null;
            try
            {
                var item = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                item.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                Light AddLight(string name, Vector3 euler, float intensity, Color color)
                {
                    var lg = new GameObject(name);
                    EditorSceneManager.MoveGameObjectToScene(lg, scene);
                    lg.transform.rotation = Quaternion.Euler(euler);
                    var l = lg.AddComponent<Light>();
                    l.type = LightType.Directional;
                    l.intensity = intensity;
                    l.color = color;
                    l.shadows = LightShadows.None;
                    return l;
                }

                AddLight("Key", new Vector3(48f, -35f, 0f), 1.6f, new Color(1f, .97f, .92f));
                AddLight("Fill", new Vector3(25f, 130f, 0f), .7f, new Color(.80f, .86f, 1f));
                if (model == "Item_BloodMirror")
                {
                    // 镜面照的是环境：预览场景的环境是深蓝的，图标里像一块深蓝的盘子；给它一间灰色的“屋子”
                    var pg = new GameObject("StudioReflection");
                    EditorSceneManager.MoveGameObjectToScene(pg, scene);
                    var probe = pg.AddComponent<ReflectionProbe>();
                    probe.mode = ReflectionProbeMode.Custom;
                    probe.customBakedTexture = StudioCube();
                    probe.size = Vector3.one * 20f;
                }

                var cg = new GameObject("IconCamera");
                EditorSceneManager.MoveGameObjectToScene(cg, scene);
                var cam = cg.AddComponent<Camera>();
                cam.scene = scene;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.orthographic = true;
                cam.allowHDR = false;
                cam.allowMSAA = true;
                var extra = cg.AddComponent<UniversalAdditionalCameraData>();
                extra.renderPostProcessing = false;
                extra.renderShadows = false;
                extra.antialiasing = AntialiasingMode.None;

                var dir = Quaternion.Euler(38f, 28f, 0f) * Vector3.forward;       // 镜头朝向：从左前上方往下看
                float radius = bounds.extents.magnitude;
                cam.transform.position = bounds.center - dir * (radius * 4f + .2f);
                cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                cam.nearClipPlane = .01f;
                cam.farClipPlane = radius * 8f + 1f;
                // 正交大小：把包围盒 8 个角投到镜头平面上，取最大的一边，再留 6% 的边
                float half = 0f;
                for (int i = 0; i < 8; i++)
                {
                    var corner = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    var local = cam.transform.InverseTransformPoint(corner);
                    half = Mathf.Max(half, Mathf.Abs(local.x), Mathf.Abs(local.y));
                }
                cam.orthographicSize = half * 1.06f;

                rt = new RenderTexture(IconSize * 2, IconSize * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.Create();
                cam.targetTexture = rt;
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var big = new Texture2D(IconSize * 2, IconSize * 2, TextureFormat.RGBA32, false);
                big.ReadPixels(new Rect(0, 0, IconSize * 2, IconSize * 2), 0, 0);
                big.Apply();
                RenderTexture.active = prev;
                cam.targetTexture = null;
                // 2 × 2 取平均，缩到 256
                var src = big.GetPixels32();
                var dst = new Color32[IconSize * IconSize];
                int w2 = IconSize * 2;
                for (int y = 0; y < IconSize; y++)
                for (int x = 0; x < IconSize; x++)
                {
                    int r = 0, g = 0, b = 0, a = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        var c = src[(y * 2 + (k >> 1)) * w2 + x * 2 + (k & 1)];
                        r += c.r; g += c.g; b += c.b; a += c.a;
                    }
                    dst[y * IconSize + x] = new Color32((byte)(r / 4), (byte)(g / 4), (byte)(b / 4), (byte)(a / 4));
                }
                Object.DestroyImmediate(big);
                tex = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false);
                tex.SetPixels32(dst);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                if (rt != null) rt.Release();
                if (tex != null) Object.DestroyImmediate(tex);
                EditorSceneManager.ClosePreviewScene(scene);
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp.textureType != TextureImporterType.Sprite || !imp.alphaIsTransparency || imp.mipmapEnabled)
            {
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = false;
                imp.sRGBTexture = true;
                imp.maxTextureSize = IconSize;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
