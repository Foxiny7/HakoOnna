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
    /// 物品里有自己材质的零件、会动的物品（第四批，2026-11-29）：
    /// <list type="bullet">
    /// <item>零件按模型里的名字配材质：Glass = 玻璃（透明，不投影），NeedleLume = 夜光漆（自己发绿光），MirrorFace = 血银镜的镜面，
    ///   PhotoFace = 郁子的相框的照片（第五批，ItemArtSetup.Photo.cs）。</item>
    /// <item>伏角计挂 <see cref="DipNeedleVisual"/>，血银镜挂 <see cref="BloodMirrorVisual"/>（再加一层 MirrorBlood），
    ///   猎枪挂 <see cref="ShotgunVisual"/>，相框挂 <see cref="PhotoFrameVisual"/>（再加一层 PhotoBlur）；轴和方向从模型的形状算出来写进去。</item>
    /// <item>状态审核图：<see cref="ReviewStates"/>，在一个临时空场景里拍，不是游戏里的灯光。</item>
    /// </list>
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.SetupAndReview -quit
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string GlassMatPath = MatDir + "/M_Item_Glass.mat";
        const string LumeMatPath = MatDir + "/M_Item_Lume.mat";
        const string MirrorFaceMatPath = MatDir + "/M_BloodMirror_Face.mat";
        const string MirrorBloodMatPath = MatDir + "/M_BloodMirror_Blood.mat";
        const string MirrorTexDir = TexDir + "/BloodMirror";
        const string PartsRev = "parts3";
        const float BloodLift = .0001f;          // 血那一层比镜面高 0.1 mm

        // ------------------------------------------------------------------ 零件的材质
        /// <summary>零件用哪种材质：Glass 是玻璃，NeedleLume 是夜光漆，MirrorFace 是镜面；其余用烘好的那张。</summary>
        static Material PartMaterial(string part, Material atlas, out bool castsShadow)
        {
            castsShadow = true;
            switch (part)
            {
                case "Glass":
                    castsShadow = false;
                    return GlassMaterial();
                case "NeedleLume": return LumeMaterial();
                case "MirrorFace": return MirrorFaceMaterial();
                case "PhotoFace":                       // 郁子的相框的照片（ItemArtSetup.Photo.cs）
                    castsShadow = false;
                    return PhotoFaceMaterial();
                default: return atlas;
            }
        }

        /// <summary>材质有就用，标记（rev）不对或者没有才（重新）填；rev 默认是这一批的 PartsRev。</summary>
        static Material Upsert(string path, Action<Material> fill, string rev = PartsRev)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null && m.GetTag(RevTag, false, "") == rev) return m;
            bool created = m == null;
            if (created) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = Path.GetFileNameWithoutExtension(path) };
            fill(m);
            m.SetOverrideTag(RevTag, rev);
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return m;
        }

        static void Opaque(Material m)
        {
            m.SetFloat("_WorkflowMode", 1f);
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_CastShadows", 1f);
            m.SetFloat("_Cull", (float)CullMode.Back);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.Zero);
            m.SetFloat("_ZWrite", 1f);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "Opaque");
            m.renderQueue = -1;
            m.SetShaderPassEnabled("ShadowCaster", true);
            m.SetShaderPassEnabled("DepthOnly", true);
        }

        /// <summary>伏角计的表盘玻璃、寒暖计的玻璃管：透明，保留高光，不写深度，不投影。</summary>
        static Material GlassMaterial() => Upsert(GlassMatPath, m =>
        {
            m.SetFloat("_WorkflowMode", 1f);
            m.SetColor("_BaseColor", new Color(.92f, .93f, .90f, .12f));
            m.SetFloat("_Smoothness", .95f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_BlendModePreserveSpecular", 1f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_CastShadows", 0f);
            m.SetFloat("_Cull", (float)CullMode.Back);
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
        });

        /// <summary>伏角计针上的夜光漆：自己发绿光，黑里看得见（和 Blender 里一样：srgb(.55, .95, .55) × 1.5）。</summary>
        static Material LumeMaterial() => Upsert(LumeMatPath, m =>
        {
            Opaque(m);
            m.SetColor("_BaseColor", new Color(.80f, .86f, .62f));
            m.SetFloat("_Smoothness", .5f);
            m.SetFloat("_Metallic", 0f);
            m.SetColor("_EmissionColor", new Color(.39f, 1.34f, .39f));    // 线性值，原样写（见 Emissive）
            Emissive(m);
        });

        /// <summary>
        /// 打开自发光。这一版 URP 新建材质时按 globalIlluminationFlags 重设 _EMISSION：
        /// 标志里没有 RealtimeEmissive / BakedEmissive 就把关键字关掉（标成 None 也会关），所以要标 RealtimeEmissive。
        /// _EmissionColor 是 [HDR] 颜色：存进去的值原样进着色器，不做 sRGB → 线性的换算，所以直接写线性值，
        /// 不要 .gamma（2026-11-29 量过：存 0.215 → 不调色的画面上 128/255，正好是 0.215 线性）。
        /// </summary>
        static void Emissive(Material m)
        {
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.EnableKeyword("_EMISSION");
        }

        /// <summary>血银镜的镜面：旧锡镜，灰、发雾、有锈斑；干净的地方有一点冷光【建议】。</summary>
        static Material MirrorFaceMaterial() => Upsert(MirrorFaceMatPath, m =>
        {
            Opaque(m);
            m.SetTexture("_BaseMap", SideTexture($"{MirrorTexDir}/T_BloodMirror_FaceBase.png", true, false));
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_MetallicGlossMap", SideTexture($"{MirrorTexDir}/T_BloodMirror_FaceMask.png", false, true));
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", 1f);
            m.SetColor("_EmissionColor", new Color(.038f, .047f, .061f));   // 线性值：Blender 的 srgb(.60, .66, .74) × 0.12，原样写
            Emissive(m);
        });

        /// <summary>盖在镜面上的血：Alpha Clip，贴图的 alpha = 1 − 覆盖顺序；_Cutoff = 1 时一点都不显示。</summary>
        static Material MirrorBloodMaterial() => Upsert(MirrorBloodMatPath, m =>
        {
            Opaque(m);
            m.SetTexture("_BaseMap", SideTexture($"{MirrorTexDir}/T_BloodMirror_Blood.png", true, true));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", .84f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 1f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.SetFloat("_CastShadows", 0f);
            m.SetShaderPassEnabled("ShadowCaster", false);
        });

        static Texture2D SideTexture(string path, bool srgb, bool alpha)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp))
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) throw new InvalidOperationException("缺少 " + path + "（先跑 Tools~/item_tex.py <项目> mirror_face_maps）");
            }
            var src = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            bool ok = imp.textureType == TextureImporterType.Default && imp.sRGBTexture == srgb && imp.alphaSource == src
                      && !imp.alphaIsTransparency && imp.mipmapEnabled && !imp.isReadable && imp.maxTextureSize == 1024
                      && imp.wrapMode == TextureWrapMode.Clamp && imp.textureCompression == TextureImporterCompression.CompressedHQ;
            if (!ok)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = srgb;
                imp.alphaSource = src;
                imp.alphaIsTransparency = false;
                imp.mipmapEnabled = true;
                imp.isReadable = false;
                imp.maxTextureSize = 1024;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ 会动的物品
        static void RigParts(string model, GameObject root)
        {
            switch (model)
            {
                case "Item_DipNeedle": RigDipNeedle(root); break;
                case "Item_BloodMirror": RigMirror(root); break;
                case "Item_Shotgun": RigShotgun(root); break;
                case PhotoFrameModel: RigPhotoFrame(root); break;     // ItemArtSetup.Photo.cs
                // The four-point star over a key (the map session's KeyGlintSetup; the user approved it 2026-12-01).
                case "Item_GateKey": case BoxKeyModel: case RoomKeyModel: case GardenKeyModel:
                    KeyGlintSetup.Attach(root, KeyGlintSetup.EnsureMaterial()); break;
            }
        }

        static Transform Part(GameObject root, string name)
        {
            var t = root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.transform).FirstOrDefault(x => x.name == name);
            if (t == null) throw new InvalidOperationException($"{root.name} 里没有 {name}（模型变了？）");
            return t;
        }

        static Vector3[] WorldVerts(Transform t)
        {
            var mesh = t.GetComponent<MeshFilter>().sharedMesh;
            var m = t.localToWorldMatrix;
            return mesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
        }

        static Vector3 Farthest(IEnumerable<Vector3> pts, Vector3 from) => pts.OrderByDescending(p => (p - from).sqrMagnitude).First();

        static Vector3 Center(Transform t) => t.GetComponent<Renderer>().bounds.center;

        static float Spread(IEnumerable<Vector3> pts, Vector3 axis)
        {
            var d = pts.Select(p => Vector3.Dot(p, axis)).ToArray();
            return d.Max() - d.Min();
        }

        static void SetRef(SerializedObject so, string field, Object value) => so.FindProperty(field).objectReferenceValue = value;

        /// <summary>伏角计：针和夜光漆绕表盘法线转；往表冠（顶上的环）那边是“往上”。</summary>
        static void RigDipNeedle(GameObject root)
        {
            var needle = Part(root, "Needle");
            var lume = Part(root, "NeedleLume");
            var body = Part(root, "Item_DipNeedle");
            Vector3 pivot = needle.position, n = Vector3.up;            // 放在地上时表盘朝上
            float thick = Spread(WorldVerts(needle), n);
            if (thick > .003f) Debug.LogWarning($"[Hako Items] 伏角计的针沿竖直方向有 {thick * 1000f:0.0} mm 厚，表盘可能不是朝上的");
            Vector3 tip = Farthest(WorldVerts(lume), pivot);
            Vector3 crown = Farthest(WorldVerts(body), pivot);
            Vector3 Turn(Vector3 p, float deg) => pivot + Quaternion.AngleAxis(deg, n) * (p - pivot);
            float sign = (Turn(tip, 35f) - crown).sqrMagnitude < (Turn(tip, -35f) - crown).sqrMagnitude ? 1f : -1f;
            var axis = needle.parent.InverseTransformDirection(n).normalized;
            var vis = root.AddComponent<DipNeedleVisual>();
            var so = new SerializedObject(vis);
            SetRef(so, "needle", needle);
            SetRef(so, "lume", lume);
            so.FindProperty("axis").vector3Value = axis;
            so.FindProperty("upSign").floatValue = sign;
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Hako Items] 伏角计：针轴（本地）{axis}，往上的符号 {sign}");
        }

        /// <summary>血银镜：镜面上再盖一层血（同一个网格，高 0.1 mm，平时关着）。</summary>
        static void RigMirror(GameObject root)
        {
            var face = Part(root, "MirrorFace");
            float thick = Spread(WorldVerts(face), Vector3.up);
            if (thick > .001f) Debug.LogWarning($"[Hako Items] 血银镜的镜面沿竖直方向有 {thick * 1000f:0.0} mm 厚，可能不是朝上的");
            var go = new GameObject("MirrorBlood");
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(face.position + Vector3.up * BloodLift, face.rotation);
            go.transform.localScale = face.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = face.GetComponent<MeshFilter>().sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MirrorBloodMaterial();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            r.enabled = false;
            var vis = root.AddComponent<BloodMirrorVisual>();
            var so = new SerializedObject(vis);
            SetRef(so, "blood", r);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>猎枪：枪管绕铰链销转（枪口往下），两发散弹跟着枪管转，退壳沿枪管往后。</summary>
        static void RigShotgun(GameObject root)
        {
            var barrels = Part(root, "Barrels");
            var lower = Part(root, "Shell_Lower");
            var upper = Part(root, "Shell_Upper");
            if (lower.parent != barrels.parent || upper.parent != barrels.parent)
                throw new InvalidOperationException("猎枪的散弹和枪管不在同一个父物体下（模型变了？）");
            GunFrame(barrels, lower, upper, out var pivot, out var bore, out var gunUp, out var hinge, out _);
            Vector3 muzzle = Farthest(WorldVerts(barrels), (Center(lower) + Center(upper)) / 2f);
            Vector3 Turn(Vector3 p, float deg) => pivot + Quaternion.AngleAxis(deg, hinge) * (p - pivot);
            float sign = Vector3.Dot(Turn(muzzle, 40f) - muzzle, -gunUp) > 0f ? 1f : -1f;
            var parent = barrels.parent;
            var vis = root.AddComponent<ShotgunVisual>();
            var so = new SerializedObject(vis);
            SetRef(so, "barrels", barrels);
            so.FindProperty("hinge").vector3Value = parent.InverseTransformDirection(hinge).normalized;
            so.FindProperty("openAngle").floatValue = 40f * sign;
            var shells = so.FindProperty("shells");
            shells.arraySize = 2;
            shells.GetArrayElementAtIndex(0).objectReferenceValue = lower;
            shells.GetArrayElementAtIndex(1).objectReferenceValue = upper;
            so.FindProperty("shellOut").vector3Value = parent.InverseTransformVector(-bore * .025f);
            // 拿在手上（ExplorerHands）：枪托、弹膛、方向（根节点坐标，合着；和 Holds.cs 审核图用的一样）
            so.FindProperty("butt").vector3Value = GunButt;
            so.FindProperty("breech").vector3Value = GunBreech;
            so.FindProperty("bore").vector3Value = GunBore;
            so.FindProperty("top").vector3Value = GunUp;
            // 前托（左手）换到枪管的坐标里，掰开时跟着枪管转
            var rt = root.transform;
            var forend = so.FindProperty("forend");
            forend.FindPropertyRelative("point").vector3Value = barrels.InverseTransformPoint(rt.TransformPoint(ShotgunForend.point));
            forend.FindPropertyRelative("axis").vector3Value = barrels.InverseTransformDirection(rt.TransformDirection(ShotgunForend.axis)).normalized;
            forend.FindPropertyRelative("face").vector3Value = barrels.InverseTransformDirection(rt.TransformDirection(ShotgunForend.face)).normalized;
            forend.FindPropertyRelative("radius").floatValue = ShotgunForend.radius;
            forend.FindPropertyRelative("curl").floatValue = ShotgunForend.curl;
            // 每发散弹底火那头的中间（各自的坐标）：装弹时左手捏着它往里推
            var along = rt.TransformDirection(GunBore).normalized;
            var rims = so.FindProperty("rims");
            rims.arraySize = 2;
            var pair = new[] { lower, upper };
            for (int i = 0; i < pair.Length; i++)
            {
                var c = Center(pair[i]);
                var rim = c + along * (WorldVerts(pair[i]).Min(p => Vector3.Dot(p, along)) - Vector3.Dot(c, along));
                rims.GetArrayElementAtIndex(i).vector3Value = pair[i].InverseTransformPoint(rim);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Hako Items] 猎枪：铰链（本地）{parent.InverseTransformDirection(hinge).normalized}，掰开 {40f * sign}°");
        }

        /// <summary>枪的方向（世界坐标）：铰链销、枪管朝前、枪的上方、铰链轴、两发散弹的中点。</summary>
        static void GunFrame(Transform barrels, Transform lower, Transform upper, out Vector3 pivot, out Vector3 bore,
                             out Vector3 gunUp, out Vector3 hinge, out Vector3 breech)
        {
            pivot = barrels.position;
            breech = (Center(lower) + Center(upper)) / 2f;
            bore = (Farthest(WorldVerts(barrels), breech) - breech).normalized;
            gunUp = Vector3.ProjectOnPlane(Center(upper) - Center(lower), bore).normalized;
            hinge = Vector3.Cross(bore, gunUp).normalized;
        }

        // ------------------------------------------------------------------ 状态审核图
        const string ReviewDir = "Assets/_Art/Source~/Items/review_unity";
        const int Tile = 560;

        /// <summary>批处理：先配材质、预制体、目录，再拍状态图。</summary>
        public static void SetupAndReview()
        {
            SetupAll();
            AssetDatabase.Refresh();
            ReviewStates();
        }

        /// <summary>
        /// 第四批会动的三件在 Unity 里的样子：伏角计（亮处平着 / 黑里往上 / 亮处往下）、血银镜（没有 / 远 / 中 / 近 / 黑里的中）、
        /// 猎枪（合上 / 掰开 / 退壳），还有第五批的郁子的相框（平时 / 显到一半 / 看清 / 猎杀中 / 黑里）。在临时空场景里拍：一盏主光、一盏补光、灰色渐变的环境反射，不是游戏里的灯光；
        /// “黑里”是灯全关、没有环境光。图块和说明写到 Source~/Items/review_unity/，再用 Python 拼成一张。
        /// </summary>
        [MenuItem("Hako/Art/物品：会动的几件在 Unity 里的状态图", priority = 61)]
        public static void ReviewStates()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(ReviewDir);
            foreach (var f in Directory.GetFiles(ReviewDir, "*.png")) File.Delete(f);

            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            var floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            floorMat.SetColor("_BaseColor", new Color(.36f, .35f, .33f));
            floorMat.SetFloat("_Smoothness", .12f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.name = "Floor";
            floor.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            floor.transform.localScale = Vector3.one * 6f;
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;

            var cube = StudioCube();
            var probe = new GameObject("StudioReflection").AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = cube;
            probe.size = Vector3.one * 20f;
            probe.importance = 1;

            Light Dir(string name, Vector3 euler, float intensity, Color color, bool shadows)
            {
                var l = new GameObject(name).AddComponent<Light>();
                l.type = LightType.Directional;
                l.transform.rotation = Quaternion.Euler(euler);
                l.intensity = intensity;
                l.color = color;
                l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
                l.shadowStrength = .8f;
                return l;
            }

            var key = Dir("Key", new Vector3(52f, -35f, 0f), 1.5f, new Color(1f, .97f, .92f), true);
            var fill = Dir("Fill", new Vector3(28f, 140f, 0f), .55f, new Color(.80f, .86f, 1f), false);
            var cam = new GameObject("ReviewCamera").AddComponent<Camera>();
            cam.fieldOfView = 30f;
            cam.nearClipPlane = .01f;
            cam.farClipPlane = 20f;
            cam.allowHDR = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            var extra = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            extra.renderPostProcessing = false;
            extra.renderShadows = true;

            void Mood(bool dark)
            {
                key.enabled = fill.enabled = !dark;
                probe.enabled = !dark;
                RenderSettings.reflectionIntensity = dark ? 0f : 1f;
                var amb = dark ? Color.black : new Color(.30f, .31f, .33f);
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = amb;
                var sh = new SphericalHarmonicsL2();
                sh.AddAmbientLight(amb.linear);
                RenderSettings.ambientProbe = sh;
                cam.backgroundColor = dark ? Color.black : new Color(.11f, .11f, .12f);
            }

            void Look(Vector3 target, Vector3 fromDir, float dist)
            {
                cam.transform.position = target + fromDir.normalized * dist;
                cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, Vector3.up);
            }

            var captions = new List<(string file, string caption)>();
            void Shot(string file, string caption)
            {
                var px = OfudaSealSetup.Shoot(cam, Tile, Tile);
                OfudaSealSetup.Save(px, Tile, Tile, $"{ReviewDir}/{file}.png");
                captions.Add((file, caption));
            }

            GameObject Spawn(string model)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{model}.prefab");
                if (prefab == null) throw new InvalidOperationException("缺少预制体 " + model + "（先跑 SetupAll）");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                return go;
            }

            // 伏角计：表冠朝画面上方
            {
                var go = Spawn("Item_DipNeedle");
                var dip = go.GetComponent<DipNeedleVisual>();
                var needle = Part(go, "Needle");
                Vector3 c = needle.position;
                Vector3 crown = Vector3.ProjectOnPlane(Farthest(WorldVerts(Part(go, "Item_DipNeedle")), c) - c, Vector3.up).normalized;
                Vector3 from = -crown * .30f + Vector3.up * 1f;
                Mood(false); dip.Snap(0); Look(c, from, .26f); Shot("dip_0", "伏角计：亮处，同一层（针平着）");
                Mood(true); dip.Snap(1); Look(c, from, .26f); Shot("dip_1", "伏角计：黑里，她在楼上（针往上翘）");
                Mood(false); dip.Snap(-1); Look(c, from, .26f); Shot("dip_2", "伏角计：亮处，她在楼下（针往下垂）");
                Object.DestroyImmediate(go);
            }

            // 血银镜：柄朝画面下方
            {
                var go = Spawn("Item_BloodMirror");
                var mirror = go.GetComponent<BloodMirrorVisual>();
                var face = Part(go, "MirrorFace");
                Vector3 c = face.GetComponent<Renderer>().bounds.center;
                Vector3 handle = Vector3.ProjectOnPlane(Farthest(WorldVerts(Part(go, "Item_BloodMirror")), c) - c, Vector3.up).normalized;
                Vector3 from = handle * .55f + Vector3.up * 1f;
                (BloodMirrorVisual.Range r, bool dark, string cap)[] looks =
                {
                    (BloodMirrorVisual.Range.None, false, "血银镜：没有血"),
                    (BloodMirrorVisual.Range.Far, false, "血银镜：远（边上一圈血）"),
                    (BloodMirrorVisual.Range.Mid, false, "血银镜：中（一半是血）"),
                    (BloodMirrorVisual.Range.Near, false, "血银镜：近（整面都是血）"),
                    (BloodMirrorVisual.Range.Mid, true, "血银镜：黑里的中（镜面的微光）"),
                };
                for (int i = 0; i < looks.Length; i++)
                {
                    Mood(looks[i].dark);
                    mirror.Snap(looks[i].r);
                    Look(c, from, .30f);
                    Shot($"mirror_{i}", looks[i].cap);
                }
                Object.DestroyImmediate(go);
            }

            // 猎枪：合上看机匣，掰开从弹膛那边看
            {
                var go = Spawn("Item_Shotgun");
                var gun = go.GetComponent<ShotgunVisual>();
                var barrels = Part(go, "Barrels");
                var lower = Part(go, "Shell_Lower");
                var upper = Part(go, "Shell_Upper");
                GunFrame(barrels, lower, upper, out _, out var bore, out var gunUp, out _, out var breech);
                Mood(false);
                gun.Snap(false, 2, false);
                Vector3 side = Vector3.Dot(Vector3.up, Vector3.Cross(bore, gunUp)) >= 0f ? Vector3.Cross(bore, gunUp) : Vector3.Cross(gunUp, bore);
                Look(breech - bore * .05f, side * 1f - bore * .25f, .42f);
                Shot("gun_0", "猎枪：合上（机匣的刻花）");
                for (int k = 1; k <= 2; k++)
                {
                    gun.Snap(true, 2, k == 2);
                    Vector3 shellsAt = (Center(lower) + Center(upper)) / 2f;
                    Vector3 boreNow = (Farthest(WorldVerts(barrels), shellsAt) - shellsAt).normalized;   // 掰开以后枪管朝哪
                    Look(shellsAt, -boreNow * .9f + Vector3.up * .8f, .26f);
                    Shot($"gun_{k}", k == 1 ? "猎枪：掰开，两发在弹膛里" : "猎枪：掰开，退出来一截");
                }
                Object.DestroyImmediate(go);
            }

            // 郁子的相框：照片朝上，下边朝镜头；黑里只有照片自己的光
            {
                var go = Spawn(PhotoFrameModel);
                var photo = go.GetComponent<PhotoFrameVisual>();
                Vector3 c = Part(go, "PhotoFace").GetComponent<Renderer>().bounds.center;
                Vector3 from = new Vector3(0f, 1f, -.42f);
                (string kind, float clarity, bool dark, string cap)[] looks =
                {
                    (null, 0f, false, "相框：平时（糊掉的旧照片，队友看到的也是这张）"),
                    ("ChaTansu", .5f, false, "相框：显到一半（茶箪笥）"),
                    ("ChaTansu", 1f, false, "相框：看清了（茶箪笥）"),
                    ("Oshiire", 1f, false, "相框：看清了（押入れ）"),
                    (PhotoFrameVisual.Hunt, 1f, false, "相框：猎杀中（只剩墙角）"),
                    ("ChaTansu", 1f, true, "相框：黑里（照片自己微微发亮）"),
                };
                for (int i = 0; i < looks.Length; i++)
                {
                    Mood(looks[i].dark);
                    photo.Snap(looks[i].kind, looks[i].clarity);
                    Look(c, from, .50f);
                    Shot($"photo_{i}", looks[i].cap);
                }
                Object.DestroyImmediate(go);
            }

            var sb = new StringBuilder("[\n");
            for (int i = 0; i < captions.Count; i++)
                sb.Append($"  {{\"file\": \"{captions[i].file}.png\", \"caption\": \"{captions[i].caption}\"}}{(i + 1 < captions.Count ? "," : "")}\n");
            sb.Append("]\n");
            File.WriteAllText($"{ReviewDir}/states.json", sb.ToString(), new UTF8Encoding(false));
            Object.DestroyImmediate(floorMat);
            Debug.Log($"[Hako Items] 状态图 {captions.Count} 张在 {ReviewDir}");
        }

        /// <summary>灰色的环境反射：上面亮、地平线中灰、下面暗，加一圈高窗；金属和镜子照出来像在一间灰色的屋子里。
        /// 只给审核图和血银镜的图标用，游戏里照的是场景自己的环境。</summary>
        static Cubemap StudioCube()
        {
            const int N = 64;
            var cube = new Cubemap(N, TextureFormat.RGBA32, true);
            var top = new Color(.56f, .56f, .58f);
            var horizon = new Color(.27f, .26f, .25f);
            var bottom = new Color(.08f, .075f, .07f);
            var window = new Color(.92f, .92f, .90f);
            foreach (CubemapFace face in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY,
                                                 CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
            {
                var px = new Color[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + .5f) / N * 2f - 1f, v = (y + .5f) / N * 2f - 1f;     // y = 0 是这一面的最上一行
                    Vector3 d = face switch
                    {
                        CubemapFace.PositiveX => new Vector3(1f, -v, -u),
                        CubemapFace.NegativeX => new Vector3(-1f, -v, u),
                        CubemapFace.PositiveY => new Vector3(u, 1f, v),
                        CubemapFace.NegativeY => new Vector3(u, -1f, -v),
                        CubemapFace.PositiveZ => new Vector3(u, -v, 1f),
                        _ => new Vector3(-u, -v, -1f),
                    };
                    float h = d.normalized.y;
                    var c = h >= 0f ? Color.Lerp(horizon, top, Mathf.SmoothStep(0f, 1f, h))
                                    : Color.Lerp(horizon, bottom, Mathf.SmoothStep(0f, 1f, -h * 1.6f));
                    // 一圈高窗（仰角 40°–56° 亮）：镜子斜着看时照出一道亮边，看得出是镜子
                    float el = Mathf.Asin(Mathf.Clamp(h, -1f, 1f)) * Mathf.Rad2Deg;
                    float band = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(36f, 42f, el))
                                 * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(52f, 58f, el)));
                    px[y * N + x] = Color.Lerp(c, window, band * .85f);
                }
                cube.SetPixels(px, face);
            }
            cube.Apply(true);
            return cube;
        }
    }
}
