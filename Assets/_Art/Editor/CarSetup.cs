using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 门外停着的车（UI 提案 3.1 / 8.5；用户 2026-11-30 同意下载）：Grab3D “1990s Station Wagon”，CC0，
    /// 原文件留在 Source~/Car/1990s-station-wagon.glb。
    /// <list type="bullet">
    /// <item>Blender：Tools~/car_build.py → Models/Car/Car_Wagon.fbx（车身带车漆、前大灯、尾灯三个材质槽；玻璃；四个轮子一个网格）
    ///   和 Textures/Car/*.png（含车灯亮着用的自发光贴图 Car_Body_Emission）。</item>
    /// <item>这里：导入设置；Materials/Car 下的 URP Lit 材质（按 FBX 里的材质名重映射）；
    ///   Prefabs/Car_Wagon.prefab（<see cref="CarVisual"/> + 两盏车灯，灭着）；放进场景 House_Blockout/Dressing/Outskirts/Outskirts_Car
    ///   （场景生成器 BuildOutskirts 也调 <see cref="Place"/>）。</item>
    /// <item>院外的规矩：没有碰撞体、不投影；不标 static（灯要换材质）。</item>
    /// <item>命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.CarSetup.SetupAndPlace -quit</item>
    /// </list>
    /// 材质只建一次、打 HakoArtRev 标签，之后在 Unity 里手调的不会被覆盖；想重来就改 Rev。
    /// </summary>
    internal static class CarSetup
    {
        const string Fbx = "Assets/_Art/Models/Car/Car_Wagon.fbx";
        const string TexDir = "Assets/_Art/Textures/Car";
        const string MatDir = "Assets/_Art/Materials/Car";
        internal const string PrefabPath = "Assets/_Art/Prefabs/Car_Wagon.prefab";
        const string ScenePath = "Assets/_Art/Scenes/House_Blockout.unity";
        const string RevTag = "HakoArtRev", Rev = "car2";
        internal const string NodeName = "Outskirts_Car";

        /// <summary>
        /// 【建议】停在大门东边、村道的北半边，车头朝西对着大门，往路中间斜 10°（从 Gate_Main 量，世界坐标；路在大门外 0.5–4.1 m）。
        /// 菜单的镜头从西南看过来，车在画面右边，两盏大灯正对着门口的五个人。离电线杆（大门东 3.55 m、贴着路北边）约 30 cm。
        /// </summary>
        internal static readonly Vector3 FromGate = new Vector3(5.1f, 0f, -2f);
        internal const float Yaw = -100f;

        // 两盏前大灯在车上的位置（car_build.py 量的灯罩中心，模型坐标：+Z 车头，+X 右），聚光灯放在灯罩前面一点、往下压一点
        static readonly Vector3[] HeadLamps = { new Vector3(-.505f, .601f, 2.332f), new Vector3(.505f, .601f, 2.332f) };
        const float BeamAhead = .14f, BeamDip = 3f;
        static readonly Color BeamColour = new Color(1f, .86f, .66f);   // 卤素灯，偏暖
        const float BeamIntensity = 30f, BeamRange = 24f, BeamAngle = 70f, BeamInner = 34f;

        /// <summary>开过山路的车：一层灰，压暗一点、去一点饱和。</summary>
        static readonly Color Dust = new Color(.84f, .82f, .78f, 1f);

        [MenuItem("Hako/Art/门外的车：材质、预制体，放进场景", priority = 70)]
        public static void SetupAndPlace()
        {
            Setup();
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var outskirts = GameObject.Find("House_Blockout/Dressing/Outskirts");
            var gate = GameObject.Find("Gate_Main");
            if (outskirts == null || gate == null) throw new InvalidOperationException(ScenePath + " 里找不到 Dressing/Outskirts 或 Gate_Main");
            var car = Place(outskirts.transform, gate.transform.position);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Hako Art] 门外的车放好了：{car.transform.position}，朝向 {Yaw}°");
        }

        /// <summary>材质、导入设置、预制体。</summary>
        public static void Setup()
        {
            AssetDatabase.Refresh();
            ArtKit.EnsureFolder(MatDir);
            var paintBase = Tex("Car_Body_BaseColor", true, false, false, 1024);
            var paintNormal = Tex("Car_Body_Normal", false, true, false, 1024);
            var paintMask = Tex("Car_Body_MetallicSmoothness", false, false, true, 1024);
            var lampGlow = Tex("Car_Body_Emission", true, false, false, 1024);
            var tireBase = Tex("Car_Tire_BaseColor", true, false, false, 256);
            var tireNormal = Tex("Car_Tire_Normal", false, true, false, 256);

            // 车漆（贴图里本来就不是金属漆）：光滑度压到 0.7 倍，像蒙了灰
            var paint = Upsert("Car_Body", m => Textured(m, paintBase, paintNormal, paintMask, Dust, .7f));
            // 灯罩：同一张贴图上的那一块，灰少一点、亮一点
            var headOff = Upsert("Car_HeadLamp", m => Textured(m, paintBase, paintNormal, paintMask, new Color(.9f, .9f, .88f), .95f));
            var tailOff = Upsert("Car_TailLamp", m => Textured(m, paintBase, paintNormal, paintMask, new Color(.9f, .88f, .86f), .95f));
            // 亮着：自发光贴图 × HDR 颜色（线性值；URP 不换算，见 ItemArtSetup.Emissive）。自发光贴图是 car_build.py 按灯罩的颜色画的：
            // 只有灯罩本身亮（前灯白、两角的示宽灯琥珀色、尾灯红），灯罩外面那一圈面不亮，边就不会一齿一齿的
            var headOn = Upsert("Car_HeadLamp_On", m =>
            {
                Textured(m, paintBase, paintNormal, paintMask, new Color(.9f, .9f, .88f), .95f);
                Glow(m, lampGlow, new Color(2.4f, 2.05f, 1.5f));
            });
            var tailOn = Upsert("Car_TailLamp_On", m =>
            {
                Textured(m, paintBase, paintNormal, paintMask, new Color(.9f, .88f, .86f), .95f);
                Glow(m, lampGlow, new Color(2.2f, .3f, .2f));
            });
            // 车窗：发暗的旧玻璃，看得见里面的座椅
            var glass = Upsert("Car_Glass", m => Glass(m, new Color(.16f, .19f, .2f, .55f), .9f));
            var tire = Upsert("Car_Tire", m => Textured(m, tireBase, tireNormal, null, Dust, .12f));
            var rim = Upsert("Car_Rim", m => Plain(m, new Color(.74f, .74f, .72f), .5f, .55f));
            var trim = Upsert("Car_Trim", m => Plain(m, new Color(.22f, .23f, .26f), 0f, .32f));
            AssetDatabase.SaveAssets();

            ConfigureModel(new Dictionary<string, Material>
            {
                ["Car_Body"] = paint, ["Car_HeadLamp"] = headOff, ["Car_TailLamp"] = tailOff, ["Car_Glass"] = glass,
                ["Car_Tire"] = tire, ["Car_Rim"] = rim, ["Car_Trim"] = trim,
            });
            BuildPrefab(headOff, headOn, tailOff, tailOn);
            AssetDatabase.SaveAssets();
        }

        /// <summary>把车摆进院外（已有的 Outskirts_Car 先删掉）。预制体还没建就跳过，返回 null。</summary>
        internal static GameObject Place(Transform outskirts, Vector3 gate)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[Hako Art] 没有 {PrefabPath}：门外的车没放（先跑 Hako/Art/门外的车）");
                return null;
            }
            var old = outskirts.Find(NodeName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab, outskirts);
            car.name = NodeName;
            car.transform.SetPositionAndRotation(new Vector3(gate.x, 0f, gate.z) + FromGate, Quaternion.Euler(0f, Yaw, 0f));
            return car;
        }

        // ------------------------------------------------------------------ 导入设置
        static Texture2D Tex(string name, bool srgb, bool normal, bool alpha, int max)
        {
            string path = $"{TexDir}/{name}.png";
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp))
                throw new InvalidOperationException("缺少 " + path + "（先跑 Tools~/car_build.py）");
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            var source = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            bool ok = imp.textureType == type && imp.maxTextureSize == max && imp.mipmapEnabled && !imp.isReadable
                      && imp.textureCompression == TextureImporterCompression.Compressed
                      && (normal || (imp.sRGBTexture == srgb && imp.alphaSource == source));
            if (!ok)
            {
                imp.textureType = type;
                if (!normal)
                {
                    imp.sRGBTexture = srgb;
                    imp.alphaSource = source;
                    imp.alphaIsTransparency = false;
                }
                imp.maxTextureSize = max;
                imp.mipmapEnabled = true;
                imp.isReadable = false;
                imp.textureCompression = TextureImporterCompression.Compressed;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void ConfigureModel(Dictionary<string, Material> byName)
        {
            if (!(AssetImporter.GetAtPath(Fbx) is ModelImporter imp))
                throw new InvalidOperationException("缺少 " + Fbx + "（先跑 Tools~/car_build.py）");
            bool dirty = !(imp.materialImportMode == ModelImporterMaterialImportMode.ImportViaMaterialDescription
                           && imp.materialLocation == ModelImporterMaterialLocation.InPrefab
                           && !imp.importAnimation && imp.animationType == ModelImporterAnimationType.None
                           && imp.useFileScale && imp.bakeAxisConversion && !imp.importCameras && !imp.importLights
                           && !imp.importBlendShapes && !imp.addCollider && !imp.isReadable
                           && imp.meshCompression == ModelImporterMeshCompression.Off
                           && imp.importNormals == ModelImporterNormals.Import
                           && imp.importTangents == ModelImporterTangents.CalculateMikk);
            if (dirty)
            {
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
                imp.importAnimation = false;
                imp.animationType = ModelImporterAnimationType.None;
                imp.globalScale = 1f;
                imp.useFileScale = true;
                imp.bakeAxisConversion = true;
                imp.importCameras = false;
                imp.importLights = false;
                imp.importVisibility = false;
                imp.importBlendShapes = false;
                imp.addCollider = false;
                imp.isReadable = false;
                imp.meshCompression = ModelImporterMeshCompression.Off;
                imp.importNormals = ModelImporterNormals.Import;
                imp.importTangents = ModelImporterTangents.CalculateMikk;
            }
            var map = imp.GetExternalObjectMap();
            foreach (var pair in byName)
            {
                var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key);
                if (map.TryGetValue(key, out var current) && current == pair.Value) continue;
                imp.AddRemap(key, pair.Value);
                dirty = true;
            }
            if (dirty) imp.SaveAndReimport();
        }

        // ------------------------------------------------------------------ 材质
        static Material Upsert(string name, Action<Material> fill)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null && m.GetTag(RevTag, false, "") == Rev) return m;
            bool created = m == null;
            if (created) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            fill(m);
            m.SetOverrideTag(RevTag, Rev);
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>不透明；两面都画（原模型的材质全是 doubleSided，薄片和后视镜不能缺一面）。</summary>
        static void Opaque(Material m)
        {
            m.SetFloat("_WorkflowMode", 1f);
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_CastShadows", 0f);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.Zero);
            m.SetFloat("_ZWrite", 1f);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "Opaque");
            m.renderQueue = -1;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", true);
        }

        /// <summary>贴图材质；mask = 金属度（R）+ 光滑度（A），smooth 是乘在 A 上的系数（没有 mask 时就是光滑度）。</summary>
        static void Textured(Material m, Texture2D baseMap, Texture2D normal, Texture2D mask, Color tint, float smooth)
        {
            Opaque(m);
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", mask);
            if (mask != null) m.EnableKeyword("_METALLICSPECGLOSSMAP");
            else m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetFloat("_Metallic", mask != null ? 1f : 0f);    // 有 mask 时金属度取贴图的 R
            m.SetFloat("_Smoothness", smooth);
            m.SetTexture("_OcclusionMap", null);
            m.DisableKeyword("_OCCLUSIONMAP");
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.DisableKeyword("_EMISSION");
        }

        static void Plain(Material m, Color colour, float metallic, float smooth)
        {
            Opaque(m);
            m.SetTexture("_BaseMap", null);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
        }

        /// <summary>自发光 = 贴图 × HDR 颜色。URP 新建材质时按 globalIlluminationFlags 重设 _EMISSION，所以要标 RealtimeEmissive。</summary>
        static void Glow(Material m, Texture2D map, Color linear)
        {
            m.SetTexture("_EmissionMap", map);
            m.SetColor("_EmissionColor", linear);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.EnableKeyword("_EMISSION");
        }

        /// <summary>透明玻璃：保留高光，不写深度，不投影，两面都画。</summary>
        static void Glass(Material m, Color colour, float smooth)
        {
            m.SetFloat("_WorkflowMode", 1f);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_BlendModePreserveSpecular", 1f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_CastShadows", 0f);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
        }

        // ------------------------------------------------------------------ 预制体
        static void BuildPrefab(Material headOff, Material headOn, Material tailOff, Material tailOn)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
            var root = new GameObject("Car_Wagon");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                model.name = "Model";
                model.transform.localPosition = Vector3.zero;
                Renderer body = null;
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = true;
                    if (r.name == "Car_Body") body = r;
                }
                if (body == null) throw new InvalidOperationException(Fbx + " 里没有 Car_Body");
                var slots = body.sharedMaterials;
                int head = Array.IndexOf(slots, headOff), tail = Array.IndexOf(slots, tailOff);
                if (head < 0 || tail < 0)
                    throw new InvalidOperationException("车身上找不到灯的材质槽：" + string.Join(", ", slots.Select(s => s ? s.name : "空")));

                var beams = new Light[HeadLamps.Length];
                for (int i = 0; i < beams.Length; i++)
                {
                    var beam = new GameObject(HeadLamps[i].x < 0f ? "Beam_L" : "Beam_R").AddComponent<Light>();
                    beam.transform.SetParent(root.transform, false);
                    beam.transform.localPosition = HeadLamps[i] + Vector3.forward * BeamAhead;
                    beam.transform.localRotation = Quaternion.Euler(BeamDip, 0f, 0f);
                    beam.type = LightType.Spot;
                    beam.color = BeamColour;
                    beam.intensity = BeamIntensity;
                    beam.range = BeamRange;
                    beam.spotAngle = BeamAngle;
                    beam.innerSpotAngle = BeamInner;
                    // 只有左灯（靠镜头那边）投影：两盏都投影时，五个人互相挡成一片黑，只剩靠车那边的轮廓
                    beam.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
                    beam.enabled = false;
                    beams[i] = beam;
                }
                root.AddComponent<CarVisual>().EditorSetup(body, head, tail, headOff, headOn, tailOff, tailOn, beams);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
