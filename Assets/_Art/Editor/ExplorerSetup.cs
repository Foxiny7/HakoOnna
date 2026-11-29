using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 五个探索者：模型导入设置（Humanoid）、贴图设置、材质、预制体，和检查截图。
    /// <list type="bullet">
    /// <item>模型：Models/Characters/Explorers/&lt;名字&gt;.fbx，由 Blender 脚本导出（Tools~/explorer_export.py）。
    ///   每个文件里：Armature（66 根骨头）、Body、Arms（第一人称用的手臂）、有的人还有 Watch / Scrunchie / Glasses。</item>
    /// <item>贴图：Textures/Characters/Explorers（同一个脚本写出来）。身体是 Tripo 的 4096 图；手、手表、发圈、杂志各 1024。</item>
    /// <item>材质：Materials/Characters/Explorers/M_Explorer_*，URP Lit。只建一次，之后在 Unity 里手调的不覆盖；想重来就换 Rev。</item>
    /// <item>预制体：Resources/Explorers/Explorer_&lt;名字&gt;（ExplorerVisual 组件，程序用法见那个类的注释）。</item>
    /// <item>检查：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ExplorerSetup.SetupAndCheck -quit
    ///   [-explorerCheckOut 目录]：五个人站一排的正面 / 背面；每个人的脸、Humanoid 肌肉全 0 的姿势（检查骨骼映射）、
    ///   第一人称（用 ExplorerVisual.PlaceHand 摆的手）和手腕近景，外加 report.json。</item>
    /// </list>
    /// </summary>
    internal static class ExplorerSetup
    {
        public const string ModelDir = "Assets/_Art/Models/Characters/Explorers";
        public const string TextureDir = "Assets/_Art/Textures/Characters/Explorers";
        public const string MaterialDir = "Assets/_Art/Materials/Characters/Explorers";
        public const string PrefabDir = "Assets/_Art/Resources/Explorers";
        const string RevTag = "HakoArtRev", Rev = "explorer1";
        const string DefaultCheckDir = "Docs/screenshots/explorers";
        static readonly string[] Women = { "Miho", "Yuka" };

        public static string ModelPath(string n) => $"{ModelDir}/{n}.fbx";
        public static string PrefabPath(string n) => $"{PrefabDir}/Explorer_{n}.prefab";

        [MenuItem("Hako/Art/探索者：材质和预制体", priority = 44)]
        public static void Setup()
        {
            foreach (var n in ExplorerVisual.Names)
            {
                var imp = AssetImporter.GetAtPath(ModelPath(n)) as ModelImporter;
                if (imp == null) throw new InvalidOperationException("缺少 " + ModelPath(n) + "（先用 Tools~/explorer_export.py 导出）");
                if (imp.animationType != ModelImporterAnimationType.Human)
                    AssetDatabase.ImportAsset(ModelPath(n), ImportAssetOptions.ForceUpdate);   // 第一次导入时后处理器还没编译
            }
            Textures();
            var mats = Materials();
            foreach (var n in ExplorerVisual.Names)
            {
                var imp = (ModelImporter)AssetImporter.GetAtPath(ModelPath(n));
                bool remapped = false;
                var map = imp.GetExternalObjectMap();
                foreach (var kv in mats)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                    if (map.TryGetValue(id, out var mapped) && mapped == kv.Value) continue;
                    imp.AddRemap(id, kv.Value);
                    remapped = true;
                }
                if (remapped) imp.SaveAndReimport();
            }
            var log = new StringBuilder();
            foreach (var n in ExplorerVisual.Names) log.Append(BuildPrefab(n, mats)).Append('\n');
            AssetDatabase.SaveAssets();
            Debug.Log("[Hako Explorer] 预制体：\n" + log);
        }

        /// <summary>命令行入口：建材质、预制体，再出检查图。</summary>
        public static void SetupAndCheck()
        {
            Setup();
            Check(ArgValue("-explorerCheckOut") ?? DefaultCheckDir);
        }

        [MenuItem("Hako/Art/探索者：检查截图", priority = 45)]
        static void MenuCheck()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string prev = EditorSceneManager.GetActiveScene().path;
            try { Check(DefaultCheckDir); }
            finally
            {
                if (!string.IsNullOrEmpty(prev)) EditorSceneManager.OpenScene(prev);
            }
            EditorUtility.RevealInFinder(DefaultCheckDir);
        }

        // ------------------------------------------------------------------ 贴图

        static void Textures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                bool normal = file.EndsWith("_Normal"), mask = file.EndsWith("_Mask"), bodyTex = file.EndsWith("_Body");
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                int size = bodyTex ? 4096 : 1024;   // 身体的图第一人称里看袖子，保持 4096
                bool srgb = !normal && !mask;
                if (ti.textureType == type && ti.maxTextureSize == size && (normal || ti.sRGBTexture == srgb) &&
                    !ti.alphaIsTransparency && ti.mipmapEnabled && ti.wrapMode == TextureWrapMode.Repeat) continue;
                ti.textureType = type;
                ti.maxTextureSize = size;
                if (!normal) ti.sRGBTexture = srgb;
                ti.alphaIsTransparency = false;   // Alpha 是光滑度，不是透明度
                ti.mipmapEnabled = true;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.SaveAndReimport();
            }
        }

        static Texture2D Tex(string file)
        {
            foreach (var ext in new[] { ".png", ".jpg" })
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureDir}/{file}{ext}");
                if (t != null) return t;
            }
            throw new InvalidOperationException($"缺少贴图 {TextureDir}/{file}（Tools~/explorer_export.py 导出时写出）");
        }

        // ------------------------------------------------------------------ 材质

        /// <summary>FBX 里的材质名 → Unity 材质（同名）。</summary>
        static Dictionary<string, Material> Materials()
        {
            ArtKit.EnsureFolder(MaterialDir);
            var d = new Dictionary<string, Material>();
            foreach (var n in ExplorerVisual.Names)
            {
                // 身体：Tripo 的贴图里已经画了明暗，材质做哑光
                d["M_Explorer_Body_" + n] = Lit("M_Explorer_Body_" + n, m =>
                {
                    m.SetTexture("_BaseMap", Tex(n + "_Body"));
                    m.SetFloat("_Smoothness", .18f);
                });
                // 手：MakeHuman 的皮肤照片 + 从明暗算出来的细纹法线
                d["M_Explorer_Hands_" + n] = Lit("M_Explorer_Hands_" + n, m =>
                {
                    m.SetTexture("_BaseMap", Tex("Hands_" + n + "_Color"));
                    m.SetFloat("_Smoothness", .36f);
                    Normal(m, Tex(Women.Contains(n) ? "Hands_Female_Normal" : "Hands_Male_Normal"), 1f);
                });
            }
            d["M_Explorer_Yuka_Magazine"] = Lit("M_Explorer_Yuka_Magazine", m =>
            {
                m.SetTexture("_BaseMap", Tex("Yuka_Magazine"));
                m.SetFloat("_Smoothness", .35f);
            });
            foreach (var n in new[] { "Daisuke", "Naoki" })
                d["M_Explorer_Watch_" + n] = Lit("M_Explorer_Watch_" + n, m =>
                {
                    // 一张图上有表盘、表带和纯色块；金属度在 Mask 的 R，光滑度在 Mask 的 Alpha
                    m.SetTexture("_BaseMap", Tex("Watch_" + n + "_Color"));
                    m.SetTexture("_MetallicGlossMap", Tex("Watch_" + n + "_Mask"));
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                    m.SetFloat("_Smoothness", 1f);
                });
            d["M_Explorer_Scrunchie_Yuka"] = Lit("M_Explorer_Scrunchie_Yuka", m =>
            {
                m.SetTexture("_BaseMap", Tex("Scrunchie_Yuka_Color"));
                m.SetFloat("_Smoothness", .12f);
                Normal(m, Tex("Scrunchie_Yuka_Normal"), 1f);
            });
            d["M_Explorer_Glasses_Frame"] = Lit("M_Explorer_Glasses_Frame", m =>
            {
                m.SetColor("_BaseColor", new Color(.50f, .40f, .22f));
                m.SetFloat("_Metallic", 1f);
                m.SetFloat("_Smoothness", .65f);
            });
            d["M_Explorer_Glasses_Lens"] = Lit("M_Explorer_Glasses_Lens", m =>
            {
                m.SetColor("_BaseColor", new Color(.80f, .86f, .92f, .18f));
                m.SetFloat("_Smoothness", .95f);
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.SetShaderPassEnabled("DepthOnly", false);
            });
            return d;
        }

        static Material Lit(string name, Action<Material> fill)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            else if (m.GetTag(RevTag, false, "") == Rev) return m;
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_WorkflowMode", 1f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.DisableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", (float)CullMode.Back);
            m.SetOverrideTag("RenderType", "Opaque");
            m.renderQueue = -1;
            fill(m);
            m.SetOverrideTag(RevTag, Rev);
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return m;
        }

        static void Normal(Material m, Texture2D tex, float scale)
        {
            m.SetTexture("_BumpMap", tex);
            m.SetFloat("_BumpScale", scale);
            m.EnableKeyword("_NORMALMAP");
        }

        // ------------------------------------------------------------------ 预制体

        static string BuildPrefab(string n, Dictionary<string, Material> mats)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(n));
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                go.name = "Explorer_" + n;
                var root = go.transform;
                var animator = go.GetComponent<Animator>();
                if (animator == null) animator = go.AddComponent<Animator>();
                var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath(n)).OfType<Avatar>().FirstOrDefault();
                if (avatar == null || !avatar.isValid || !avatar.isHuman)
                    throw new InvalidOperationException($"{ModelPath(n)}：Humanoid Avatar 无效（看导入日志里的骨骼映射）");
                animator.avatar = avatar;
                animator.runtimeAnimatorController = ExplorerAnimSetup.LoadController(out float crouchWalkSpeed);   // 没建过动作时是 null
                animator.applyRootMotion = false;
                // 本地玩家的 Body 只投影子、镜头看不到；默认的剔除模式下看不到的人不更新骨头，影子和第一人称的手臂会停住
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                SkinnedMeshRenderer body = null, arms = null;
                var wrist = new List<Renderer>();
                var headItems = new List<Renderer>();
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var src = smr.sharedMaterials;
                    for (int i = 0; i < src.Length; i++)
                        if (src[i] != null && mats.TryGetValue(src[i].name, out var mm)) src[i] = mm;
                    smr.sharedMaterials = src;
                    switch (smr.name)
                    {
                        case "Body": body = smr; break;
                        case "Arms":
                            arms = smr;
                            smr.updateWhenOffscreen = true;   // 就在镜头跟前，默认包围盒会被错误剔除
                            break;
                        case "Watch":
                        case "Scrunchie":
                            wrist.Add(smr);
                            smr.updateWhenOffscreen = true;
                            break;
                        case "Glasses": headItems.Add(smr); break;
                        default: throw new InvalidOperationException($"{ModelPath(n)}：没见过的网格 {smr.name}");
                    }
                }
                if (body == null || arms == null) throw new InvalidOperationException($"{ModelPath(n)} 里缺少 Body / Arms");

                Transform head = Find(root, "Head"), le = Find(root, "Left_Eye"), re = Find(root, "Right_Eye");
                var eyes = new GameObject("Eyes").transform;
                eyes.SetParent(head, false);
                eyes.position = (le.position + re.position) * .5f;
                eyes.rotation = root.rotation;

                var v = go.GetComponent<ExplorerVisual>();
                if (v == null) v = go.AddComponent<ExplorerVisual>();
                var so = new SerializedObject(v);
                so.FindProperty("explorerName").stringValue = n;
                so.FindProperty("animator").objectReferenceValue = animator;
                so.FindProperty("body").objectReferenceValue = body;
                so.FindProperty("arms").objectReferenceValue = arms;
                SetArray(so.FindProperty("wristItems"), wrist);
                SetArray(so.FindProperty("headItems"), headItems);
                so.FindProperty("eyes").objectReferenceValue = eyes;
                so.FindProperty("head").objectReferenceValue = head;
                so.FindProperty("leftHand").objectReferenceValue = Find(root, "Left_Hand");
                so.FindProperty("rightHand").objectReferenceValue = Find(root, "Right_Hand");
                so.FindProperty("leftGrip").quaternionValue = Grip(root, "Left_");
                so.FindProperty("rightGrip").quaternionValue = Grip(root, "Right_");
                var look = new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head }
                    .Select(b => animator.GetBoneTransform(b)).ToArray();
                if (look.Any(t => t == null)) throw new InvalidOperationException($"{ModelPath(n)}：Humanoid 里缺 Spine / Chest / Neck / Head");
                var lb = so.FindProperty("lookBones");
                lb.arraySize = look.Length;
                for (int i = 0; i < look.Length; i++) lb.GetArrayElementAtIndex(i).objectReferenceValue = look[i];
                so.FindProperty("crouchWalkSpeed").floatValue = crouchWalkSpeed;
                so.ApplyModifiedPropertiesWithoutUndo();
                v.SetFirstPerson(false);

                var missing = Enum.GetValues(typeof(HumanBodyBones)).Cast<HumanBodyBones>()
                    .Where(b => b != HumanBodyBones.LastBone && animator.GetBoneTransform(b) == null).Select(b => b.ToString()).ToList();
                ArtKit.EnsureFolder(PrefabDir);
                PrefabUtility.SaveAsPrefabAsset(go, PrefabPath(n));
                return string.Format(CultureInfo.InvariantCulture,
                    "{0}: 两眼 {1:F3} m，Body {2} 三角面，Arms {3}，手腕 {4} 件，头上 {5} 件；没有映射到的 Humanoid 骨头：{6}",
                    n, eyes.position.y - root.position.y, Tris(body.sharedMesh), Tris(arms.sharedMesh),
                    wrist.Count, headItems.Count, missing.Count == 0 ? "无" : string.Join(", ", missing));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>手的朝向（+Z 沿手指、+Y 手背）在 Hand 骨头自己坐标里的旋转；静止姿势里手背朝身体外侧。</summary>
        static Quaternion Grip(Transform root, string side)
        {
            Transform hand = Find(root, side + "Hand"), mid = Find(root, side + "MiddleProximal");
            var fwd = (mid.position - hand.position).normalized;
            var up = Vector3.Cross(fwd, Find(root, side + "IndexProximal").position - Find(root, side + "PinkyProximal").position).normalized;
            if (Vector3.Dot(up, side == "Left_" ? -root.right : root.right) < 0f) up = -up;
            return Quaternion.Inverse(hand.rotation) * Quaternion.LookRotation(fwd, up);
        }

        static long Tris(Mesh m)
        {
            long n = 0;
            for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3;
            return n;
        }

        static void SetArray(SerializedProperty p, List<Renderer> items)
        {
            p.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        internal static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var r = Find(c, name);
                if (r != null) return r;
            }
            return null;
        }

        // ------------------------------------------------------------------ 检查截图

        const float Spacing = .85f;

        /// <summary>检查图用的空场景：地面、一盏主光、一个镜头。</summary>
        internal static (Camera cam, Light key) Stage()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            var ambient = new Color(.42f, .42f, .44f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(ambient);
            RenderSettings.ambientProbe = sh;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.localScale = new Vector3(2f, 1f, 2f);
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.1f;
            key.shadows = LightShadows.Soft;
            var cam = new GameObject("CheckCam").AddComponent<Camera>();
            cam.nearClipPlane = .03f;
            cam.farClipPlane = 60f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.16f, .16f, .18f);
            return (cam, key);
        }

        public static void Check(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var (cam, key) = Stage();

            var names = ExplorerVisual.Names;
            float mid = (names.Length - 1) * Spacing * .5f;
            var json = new StringBuilder("{\n");

            // 站一排：静止姿势的正面和背面
            foreach (var (file, back) in new[] { ("lineup_front", false), ("lineup_back", true) })
            {
                var all = new List<GameObject>();
                for (int i = 0; i < names.Length; i++)
                {
                    var v = ExplorerVisual.Spawn(names[i], null);
                    v.transform.position = new Vector3(i * Spacing - mid, 0, 0);   // 面对镜头时从左到右和设定图一样
                    v.transform.rotation = Quaternion.Euler(0, 180, 0);
                    all.Add(v.gameObject);
                    if (file == "lineup_front")
                        json.Append(string.Format(CultureInfo.InvariantCulture, "  \"{0}\": {{\"eyes_m\": {1:F4}, \"human\": {2}, \"bones\": {3}}},\n",
                            names[i], v.Eyes.position.y, v.Animator.avatar.isHuman ? "true" : "false",
                            v.GetComponentsInChildren<Transform>(true).Count(t => t.GetComponent<Renderer>() == null) - 1));
                }
                cam.fieldOfView = 24f;
                var pos = new Vector3(0, 1.0f, back ? 10.8f : -10.8f);
                Shoot(cam, key, pos, Quaternion.LookRotation(new Vector3(0, .9f, 0) - pos), Path.Combine(outDir, file + ".png"), 1600, 760);
                foreach (var g in all) Object.DestroyImmediate(g);
            }

            // 每个人：脸；Humanoid 肌肉全 0 的姿势（骨骼映射错了这里手脚会扭）；第一人称和左手腕近景
            foreach (var n in names)
            {
                foreach (var shot in new[] { "fp", "wrist", "face", "muscle0" })
                {
                    var v = ExplorerVisual.Spawn(n, null);
                    var eye = new Vector3(0, ExplorerVisual.CameraHeight, v.Eyes.position.z);
                    if (shot == "face")
                    {
                        cam.fieldOfView = 20f;
                        var target = v.Eyes.position + Vector3.down * .04f;
                        var p = target + new Vector3(-.45f, .05f, 1.25f);
                        Shoot(cam, key, p, Quaternion.LookRotation(target - p), Path.Combine(outDir, $"{n}_face.png"), 760, 760);
                    }
                    else if (shot == "muscle0")
                    {
                        MuscleZero(v.Animator);   // 会把人放回世界原点、朝 +Z，所以一个人拍一张
                        cam.fieldOfView = 24f;
                        var p = new Vector3(1.6f, 1.25f, 4.2f);
                        Shoot(cam, key, p, Quaternion.LookRotation(new Vector3(0, .85f, 0) - p), Path.Combine(outDir, $"{n}_muscle0.png"), 480, 760);
                    }
                    else
                    {
                        v.SetFirstPerson(true);
                        ArmsForward(v, eye, Quaternion.LookRotation(new Vector3(0, -.36f, 1f)));
                        if (shot == "fp")
                        {
                            cam.fieldOfView = 60f;
                            Shoot(cam, key, eye, Quaternion.LookRotation(new Vector3(0, -.36f, 1f)), Path.Combine(outDir, $"{n}_fp.png"), 1100, 620);
                        }
                        else
                        {
                            cam.fieldOfView = 16f;
                            var wrist = Find(v.transform, "Left_Hand").position;
                            Shoot(cam, key, eye, Quaternion.LookRotation(wrist - eye), Path.Combine(outDir, $"{n}_wrist.png"), 760, 760);
                        }
                    }
                    Object.DestroyImmediate(v.gameObject);
                }
            }
            json.Append("  \"note\": \"eyes_m = 静止姿势两眼的高度；bones = 预制体里不带网格的节点数\"\n}\n");
            File.WriteAllText(Path.Combine(outDir, "report.json"), json.ToString());
            Debug.Log($"[Hako Explorer] 检查图和 report.json → {outDir}");
        }

        /// <summary>Humanoid 肌肉全设成 0：Unity 自己的中立姿势。映射或 T 姿势有问题时，这张图里手脚会扭。</summary>
        static void MuscleZero(Animator animator)
        {
            using (var h = new HumanPoseHandler(animator.avatar, animator.transform))
            {
                var pose = new HumanPose();
                h.GetHumanPose(ref pose);
                for (int i = 0; i < pose.muscles.Length; i++) pose.muscles[i] = 0f;
                h.SetHumanPose(ref pose);
            }
        }

        /// <summary>两只手抬到镜头前：用程序接入时要用的同一个接口（ExplorerVisual.PlaceHand）。</summary>
        static void ArmsForward(ExplorerVisual v, Vector3 eye, Quaternion look)
        {
            foreach (var (left, sx) in new[] { (true, -1f), (false, 1f) })
                v.PlaceHand(left, eye + look * new Vector3(.17f * sx, -.20f, .42f),
                    look * Quaternion.LookRotation(new Vector3(-.12f * sx, .22f, 1f), new Vector3(.6f * sx, 1f, 0f)),
                    look * new Vector3(sx, -1f, -.5f));
        }

        internal static void Shoot(Camera cam, Light key, Vector3 pos, Quaternion rot, string file, int w, int h)
        {
            cam.transform.SetPositionAndRotation(pos, rot);
            key.transform.rotation = Quaternion.LookRotation(rot * Vector3.forward + Vector3.down * .45f + rot * Vector3.right * .25f);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            cam.targetTexture = rt;
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        internal static string ArgValue(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }

    /// <summary>探索者模型的导入设置（每次导入都按这里来）：Humanoid，Avatar 由模型自己生成，不带动作。</summary>
    internal sealed class ExplorerImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ExplorerSetup.ModelDir + "/") || !assetPath.EndsWith(".fbx")) return;
            var imp = (ModelImporter)assetImporter;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importVisibility = false;
            imp.importBlendShapes = false;
            imp.addCollider = false;
            imp.isReadable = false;
            imp.meshCompression = ModelImporterMeshCompression.Off;
            imp.importNormals = ModelImporterNormals.Import;            // 手表的硬边是导出时拆开的法线
            imp.importTangents = ModelImporterTangents.CalculateMikk;   // 手和发圈有法线贴图
            imp.useFileScale = true;
            imp.globalScale = 1f;
            imp.bakeAxisConversion = true;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.optimizeGameObjects = false;   // 程序要找头、眼睛、手
            imp.importAnimation = false;
        }
    }
}
