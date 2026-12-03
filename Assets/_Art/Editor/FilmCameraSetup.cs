using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 主菜单 / 大厅里五个人手上的两样道具（UI 提案 10.7；用户 2026-11-30“都按推荐”），只在菜单里用，不进对局：
    /// <list type="bullet">
    /// <item>美穗的胶片相机：Poly Haven “Camera 01”（Rajil Jose Macatangay，CC0），Tools~/camera_build.py →
    ///   Models/Menu/Camera_Film.fbx + Textures/Menu/*.png；机顶加了一个小闪光灯。预制体 Resources/Menu/Camera_Film
    ///   （<see cref="FilmCameraVisual"/> + 一盏平时关着的聚光灯）。</item>
    /// <item>大辅的手电筒：和游戏里的一样（NetworkPlayer.Inspection：圆筒 + 灯头，几何体拼的，握法也一样），
    ///   多一盏窄一点的聚光灯照门上。预制体 Resources/Menu/Flashlight（子节点 Beam 是灯）。</item>
    /// <item>材质在 Materials/Menu，只建一次、打 HakoArtRev 标签，之后在 Unity 里手调的不会被覆盖；想重来就改 Rev。</item>
    /// <item>命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.FilmCameraSetup.Setup -quit</item>
    /// </list>
    /// </summary>
    internal static class FilmCameraSetup
    {
        const string Fbx = "Assets/_Art/Models/Menu/Camera_Film.fbx";
        const string TexDir = "Assets/_Art/Textures/Menu";
        const string MatDir = "Assets/_Art/Materials/Menu";
        const string PrefabDir = "Assets/_Art/Resources/Menu";
        internal const string CameraPrefab = PrefabDir + "/Camera_Film.prefab";
        internal const string FlashlightPrefab = PrefabDir + "/Flashlight.prefab";
        const string RevTag = "HakoArtRev", Rev = "cam1";

        // 闪光：一盏不投影的聚光灯，顺着镜头打出去（FilmCameraVisual 亮 0.07 秒、0.14 秒里暗下去）
        static readonly Color FlashColour = new Color(1f, .97f, .92f);
        const float FlashIntensity = 45f, FlashRange = 9f, FlashAngle = 95f, FlashInner = 50f;
        // 手电筒：筒身、灯头的尺寸和游戏里一样（握法的常数就能照搬）；灯比游戏里的窄，在门上照出一个圈
        static readonly Color BeamColour = new Color(1f, .95f, .84f);
        const float BeamIntensity = 22f, BeamRange = 9f, BeamAngle = 30f, BeamInner = 14f;

        [MenuItem("Hako/Art/菜单道具：相机和手电筒", priority = 71)]
        public static void Setup()
        {
            AssetDatabase.Refresh();
            ArtKit.EnsureFolder(MatDir);
            ArtKit.EnsureFolder(PrefabDir);
            var bodyBase = Tex("Camera_Body_BaseColor", true, false);
            var bodyMask = Tex("Camera_Body_MetallicSmoothness", false, true);
            var lensBase = Tex("Camera_Lens_BaseColor", true, false);
            var lensMask = Tex("Camera_Lens_MetallicSmoothness", false, true);

            var body = Upsert("Camera_Body", m => Textured(m, bodyBase, bodyMask));
            var lens = Upsert("Camera_Lens", m => Textured(m, lensBase, lensMask));
            var glass = Upsert("Camera_Glass", m => Plain(m, new Color(.015f, .02f, .025f), 0f, .95f));
            var leather = Upsert("Camera_Leather", m => Plain(m, new Color(.05f, .045f, .04f), 0f, .3f));
            var flashBody = Upsert("Camera_FlashBody", m => Plain(m, new Color(.045f, .045f, .05f), 0f, .45f));
            var windowOff = Upsert("Camera_FlashWindow", m => Plain(m, new Color(.82f, .82f, .78f), 0f, .6f));
            // 闪的那一下：窗口白得发亮（HDR 线性值，URP 不换算；要标 RealtimeEmissive，见 CarSetup.Glow）
            var windowOn = Upsert("Camera_FlashWindow_On", m =>
            {
                Plain(m, new Color(.82f, .82f, .78f), 0f, .6f);
                Glow(m, new Color(8f, 8f, 7.4f));
            });
            var barrel = Upsert("Flashlight_Barrel", m => Plain(m, new Color(.12f, .14f, .16f), .3f, .45f));
            // 灯头一直亮着（菜单里手电筒是开着的）
            var bulb = Upsert("Flashlight_Lens", m =>
            {
                Plain(m, new Color(.72f, .79f, .83f), 0f, .8f);
                Glow(m, new Color(1.6f, 1.5f, 1.3f));
            });
            AssetDatabase.SaveAssets();

            ConfigureModel(new Dictionary<string, Material>
            {
                ["Camera_Body"] = body, ["Camera_Lens"] = lens, ["Camera_Glass"] = glass, ["Camera_Leather"] = leather,
                ["Camera_FlashBody"] = flashBody, ["Camera_FlashWindow"] = windowOff,
            });
            BuildCamera(windowOff, windowOn);
            BuildFlashlight(barrel, bulb);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Hako Art] 菜单道具：{CameraPrefab}、{FlashlightPrefab}");
        }

        // ------------------------------------------------------------------ 导入设置
        static Texture2D Tex(string name, bool srgb, bool alpha)
        {
            string path = $"{TexDir}/{name}.png";
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp))
                throw new InvalidOperationException("缺少 " + path + "（先跑 Tools~/camera_build.py）");
            var source = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            bool ok = imp.textureType == TextureImporterType.Default && imp.maxTextureSize == 512 && imp.mipmapEnabled && !imp.isReadable
                      && imp.textureCompression == TextureImporterCompression.Compressed && imp.sRGBTexture == srgb && imp.alphaSource == source;
            if (!ok)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = srgb;
                imp.alphaSource = source;
                imp.alphaIsTransparency = false;
                imp.maxTextureSize = 512;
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
                throw new InvalidOperationException("缺少 " + Fbx + "（先跑 Tools~/camera_build.py）");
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

        /// <summary>不透明、两面都画（原模型的材质是 doubleSided）、不投影（巴掌大的东西）。</summary>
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
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.DisableKeyword("_EMISSION");
        }

        /// <summary>贴图材质：mask = 金属度（R）+ 光滑度（A），camera_build.py 从原模型的 ORM 换算的。没有法线贴图（远看用不上）。</summary>
        static void Textured(Material m, Texture2D baseMap, Texture2D mask)
        {
            Opaque(m);
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", null);
            m.DisableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", mask);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", 1f);
            m.SetTexture("_OcclusionMap", null);
            m.DisableKeyword("_OCCLUSIONMAP");
        }

        static void Plain(Material m, Color colour, float metallic, float smooth)
        {
            Opaque(m);
            m.SetTexture("_BaseMap", null);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            m.SetTexture("_MetallicGlossMap", null);
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
        }

        static void Glow(Material m, Color linear)
        {
            m.SetColor("_EmissionColor", linear);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.EnableKeyword("_EMISSION");
        }

        // ------------------------------------------------------------------ 预制体
        static void BuildCamera(Material windowOff, Material windowOn)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
            var root = new GameObject("Camera_Film");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                model.name = "Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                var eye = Anchor(model.transform, "Eyepiece");
                var a = Anchor(model.transform, "Grip_A");
                var b = Anchor(model.transform, "Grip_B");
                var flashAt = Anchor(model.transform, "Flash");
                var lens = Anchor(model.transform, "Lens");
                // 本地坐标要 +Z 朝镜头、+Y 朝上（闪光灯在上面）。Blender 导出时把换坐标的旋转写在了网格节点上，
                // 第一次进来镜头朝上：按两个空节点量出来的方向（取最近的坐标轴）把模型转正
                var ahead = Snap(root.transform.InverseTransformPoint(lens.position));
                var top = Snap(Vector3.ProjectOnPlane(root.transform.InverseTransformPoint(flashAt.position), ahead));
                model.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(ahead, top)) * model.transform.localRotation;
                // 右手握的那头 = +X 那头（拿相机的人的右边）
                bool aRight = root.transform.InverseTransformPoint(a.position).x > root.transform.InverseTransformPoint(b.position).x;
                Transform right = aRight ? a : b, left = aRight ? b : a;

                Renderer body = null;
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = true;
                    if (Array.IndexOf(r.sharedMaterials, windowOff) >= 0) body = r;
                }
                if (body == null) throw new InvalidOperationException(Fbx + " 里找不到闪光灯窗口的材质槽");
                int slot = Array.IndexOf(body.sharedMaterials, windowOff);

                var flash = new GameObject("FlashLight").AddComponent<Light>();
                flash.transform.SetParent(root.transform, false);
                flash.transform.position = flashAt.position + root.transform.forward * .005f;
                flash.transform.localRotation = Quaternion.identity;
                flash.type = LightType.Spot;
                flash.color = FlashColour;
                flash.intensity = FlashIntensity;
                flash.range = FlashRange;
                flash.spotAngle = FlashAngle;
                flash.innerSpotAngle = FlashInner;
                flash.shadows = LightShadows.None;
                flash.enabled = false;

                root.AddComponent<FilmCameraVisual>().EditorSetup(body, slot, windowOff, windowOn, flash, FlashIntensity, eye, left, right, lens);
                PrefabUtility.SaveAsPrefabAsset(root, CameraPrefab);
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[Hako Art] 相机：取景器 {0}，左手 {1}，右手 {2}，闪光灯 {3}，镜头 {4}（预制体坐标）",
                    Local(root, eye), Local(root, left), Local(root, right), Local(root, flashAt), Local(root, lens)));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static string Local(GameObject root, Transform t) => root.transform.InverseTransformPoint(t.position).ToString("F3");

        /// <summary>离 v 最近的坐标轴（带正负）。</summary>
        static Vector3 Snap(Vector3 v)
        {
            float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
            if (x >= y && x >= z) return new Vector3(Mathf.Sign(v.x), 0f, 0f);
            return y >= z ? new Vector3(0f, Mathf.Sign(v.y), 0f) : new Vector3(0f, 0f, Mathf.Sign(v.z));
        }

        static Transform Anchor(Transform model, string name)
        {
            var t = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name == name);
            if (t == null) throw new InvalidOperationException(Fbx + " 里没有 " + name);
            return t;
        }

        /// <summary>和游戏里的手电筒一样的形状：筒身直径 4.7 cm、长 15 cm，沿 +Z；灯头在 +8 cm；灯在 +11 cm。</summary>
        static void BuildFlashlight(Material barrel, Material bulb)
        {
            var root = new GameObject("Flashlight");
            try
            {
                // 2026-12-01：和对局里一样用带贴图的手电筒模型（ItemArtSetup.Ground.cs）；没有模型时退回两个圆柱
                var held = ItemArtSetup.AddHeldFlashlight(root.transform);
                bool model = held != null;
                // 菜单里手电筒是开着的：灯头的玻璃用那块一直发亮的材质
                if (model)
                    foreach (var r in held.GetComponentsInChildren<MeshRenderer>(true))
                        if (r.name == "Glass") r.sharedMaterial = bulb;
                if (!model)
                {
                    Part(root.transform, "Barrel", barrel, new Vector3(.047f, .075f, .047f), Vector3.zero);
                    Part(root.transform, "Lens", bulb, new Vector3(.065f, .018f, .065f), Vector3.forward * .08f);
                }
                var beam = new GameObject("Beam").AddComponent<Light>();
                beam.transform.SetParent(root.transform, false);
                beam.transform.localPosition = Vector3.forward * (model ? .155f : .11f);
                beam.type = LightType.Spot;
                beam.color = BeamColour;
                beam.intensity = BeamIntensity;
                beam.range = BeamRange;
                beam.spotAngle = BeamAngle;
                beam.innerSpotAngle = BeamInner;
                beam.shadows = LightShadows.None;
                PrefabUtility.SaveAsPrefabAsset(root, FlashlightPrefab);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static void Part(Transform parent, string name, Material material, Vector3 scale, Vector3 at)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = at;
            part.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            part.transform.localScale = scale;
            var r = part.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
