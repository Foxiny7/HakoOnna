using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 郁子的猎杀形态：动作文件的导入设置、预制体，和检查截图。
    /// <list type="bullet">
    /// <item>动作：Models/Characters/HakoOnna/HakoOnna_Hunt.fbx，只有骨架和 9 段动作 Hunt_&lt;名字&gt;
    ///   （Blender 脚本 Tools~/ghost_hunt.py … --fbx 导出）；模型和材质用 HakoOnna.fbx 的。</item>
    /// <item>预制体：Resources/HakoOnna_Hunter（HakoOnnaHunter 组件，程序用法见那个类的注释）。</item>
    /// <item>检查：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.HakoOnnaHunterSetup.SetupAndCheck -quit
    ///   [-hunterCheckOut 目录]：每段动作几帧（斜前方、侧面），抓人和处决带一个探索者（加上被抓的人看到的、她自己看到的），
    ///   和处决后倒在地上的尸体。</item>
    /// </list>
    /// </summary>
    internal static class HakoOnnaHunterSetup
    {
        public const string ClipsPath = "Assets/_Art/Models/Characters/HakoOnna/HakoOnna_Hunt.fbx";
        public const string PrefabPath = "Assets/_Art/Resources/" + HakoOnnaHunter.ResourcePath + ".prefab";
        public static readonly string[] Loops = { "Hunt_Stand", "Hunt_Run", "Hunt_Crouch", "Hunt_Crawl" };
        const string DefaultCheckDir = "Docs/screenshots/hunt";

        [MenuItem("Hako/Art/箱女：猎杀形态预制体", priority = 43)]
        public static void Setup()
        {
            var imp = AssetImporter.GetAtPath(ClipsPath) as ModelImporter;
            if (imp == null) throw new InvalidOperationException("缺少 " + ClipsPath + "（先用 Tools~/ghost_hunt.py 导出）");
            if (imp.animationType != ModelImporterAnimationType.Generic || imp.clipAnimations.Length != HakoOnnaHunter.ClipCount ||
                imp.clipAnimations.Any(c => !c.name.StartsWith("Hunt_", StringComparison.Ordinal)))
                AssetDatabase.ImportAsset(ClipsPath, ImportAssetOptions.ForceUpdate);   // 第一次导入时后处理器还没编译
            var clips = AssetDatabase.LoadAllAssetsAtPath(ClipsPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToDictionary(c => c.name);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(HakoOnnaGhostSetup.ModelPath);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(HakoOnnaGhostSetup.MaterialPath);
            var mouthMat = AssetDatabase.LoadAssetAtPath<Material>(HakoOnnaGhostSetup.MouthMaterialPath);
            var ghost = AssetDatabase.LoadAssetAtPath<GameObject>(HakoOnnaGhostSetup.PrefabPath);
            if (model == null || mat == null || mouthMat == null || ghost == null)
                throw new InvalidOperationException("先建开箱用的箱女（Hako/Art/箱女：材质和预制体）：猎杀形态用同一个模型和材质");
            var ghostFace = ghost.GetComponent<HakoOnnaGhost>().Face;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                go.name = HakoOnnaHunter.ResourcePath;
                var animator = go.GetComponent<Animator>();
                if (animator == null) animator = go.AddComponent<Animator>();
                animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mats = smr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        mats[i] = mats[i] != null && mats[i].name.Contains("Mouth") ? mouthMat : mat;
                    smr.sharedMaterials = mats;
                    smr.updateWhenOffscreen = true;
                }
                Transform head = Find(go.transform, "Head"), lip = Find(go.transform, "LipUpper");
                if (head == null || lip == null) throw new InvalidOperationException("模型里找不到 Head / LipUpper");
                var face = new GameObject("Face").transform;
                face.SetParent(head, false);
                face.SetLocalPositionAndRotation(ghostFace.localPosition, ghostFace.localRotation);

                var hunter = go.GetComponent<HakoOnnaHunter>();
                if (hunter == null) hunter = go.AddComponent<HakoOnnaHunter>();
                var so = new SerializedObject(hunter);
                var list = so.FindProperty("clips");
                list.arraySize = HakoOnnaHunter.ClipCount;
                var missing = new List<string>();
                for (int i = 0; i < HakoOnnaHunter.ClipCount; i++)
                {
                    string name = "Hunt_" + (HuntClip)i;
                    if (!clips.TryGetValue(name, out var clip)) throw new InvalidOperationException($"{ClipsPath} 里缺少 {name}");
                    list.GetArrayElementAtIndex(i).objectReferenceValue = clip;
                    // 动作是另一个文件里的：每条曲线的路径都要在这个模型里找得到
                    foreach (var path in AnimationUtility.GetCurveBindings(clip).Select(b => b.path).Distinct())
                        if (go.transform.Find(path) == null) missing.Add(name + ": " + path);
                }
                if (missing.Count > 0)
                    throw new InvalidOperationException($"动作里有 {missing.Count} 条路径在模型里找不到：{string.Join(" | ", missing.Take(6))}");
                so.FindProperty("face").objectReferenceValue = face;
                so.FindProperty("mouth").objectReferenceValue = lip;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Hako Hunter] 预制体 {PrefabPath}：" +
                      string.Join(", ", clips.Values.OrderBy(c => c.name).Select(c => $"{c.name} {c.length.ToString("0.00", CultureInfo.InvariantCulture)}s{(c.isLooping ? " 循环" : "")}")));
        }

        public static void SetupAndCheck()
        {
            Setup();
            Check(ArgValue("-hunterCheckOut") ?? DefaultCheckDir);
        }

        [MenuItem("Hako/Art/箱女：猎杀形态检查截图", priority = 44)]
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

        static Transform Find(Transform t, string name)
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

        static readonly MethodInfo ExplorerAwake = typeof(ExplorerVisual).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);

        public static void Check(string outDir)
        {
            Directory.CreateDirectory(outDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            var ambient = new Color(.40f, .40f, .43f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(ambient);
            RenderSettings.ambientProbe = sh;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.localScale = new Vector3(.6f, 1f, .6f);
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.1f;
            key.shadows = LightShadows.Soft;
            var cam = new GameObject("CheckCam").AddComponent<Camera>();
            cam.nearClipPlane = .02f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.16f, .16f, .18f);

            int shots = 0;
            string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            void Views(string tag, Vector3 look, bool wide = false)
            {
                float d = (wide ? 3.6f : 2.9f) * Mathf.Lerp(1f, HakoOnnaHunter.Stature, .7f);
                Shoot(cam, key, look + new Vector3(-.55f, .25f, .83f).normalized * d, look, 34f, Path.Combine(outDir, tag + "_front.jpg"));
                Shoot(cam, key, look + new Vector3(-1f, .08f, 0f).normalized * d, look, 34f, Path.Combine(outDir, tag + "_side.jpg"));
                shots += 2;
            }

            // 走、跑、趴、爬、扑、被弹开、倒下：她一个人
            var alone = new (HuntClip clip, float[] at)[]
            {
                (HuntClip.Stand, new[] { 0f }), (HuntClip.Run, new[] { 0f, .33f, .66f }),
                (HuntClip.Crouch, new[] { 0f }), (HuntClip.Crawl, new[] { 0f, .33f, .66f }),
                (HuntClip.Grab, new[] { .3f, .6f, 1f }), (HuntClip.Knockback, new[] { .15f, .5f, 1f }),
            };
            // 被打倒（布娃娃）：站着、跑着各倒一次，0.4 秒、1 秒、3 秒
            foreach (var from in new[] { HuntClip.Stand, HuntClip.Run })
                foreach (float seconds in new[] { .4f, 1f, 3f })
                {
                    var her = HakoOnnaHunter.Spawn();
                    her.Pose(from, .1f);
                    her.Die();
                    her.AdvanceRagdoll(seconds);
                    Views($"Die_{from}_{F(seconds)}", new Vector3(0f, .4f, .3f) * HakoOnnaHunter.Stature, true);
                    Object.DestroyImmediate(her.gameObject);
                }
            foreach (var (clip, at) in alone)
                foreach (float k in at)
                {
                    var her = HakoOnnaHunter.Spawn();   // 每帧新建：批处理里蒙皮只在实例第一次渲染时算
                    her.Pose(clip, k * her.Length(clip));
                    Views($"{clip}_{F(k)}", new Vector3(0f, .55f, .1f) * HakoOnnaHunter.Stature, clip == HuntClip.Knockback || clip == HuntClip.Death);
                    Object.DestroyImmediate(her.gameObject);
                }

            // 抓着人：三个进度；处决：开始拧、拧断、松手。被抓的人从 0.9 m 外站着被抓过来
            var held = new (string tag, HuntClip clip, float time, float wring)[]
            {
                ("Hold_0.00", HuntClip.Hold, 0f, 0f), ("Hold_0.50", HuntClip.Hold, .5f, 0f), ("Hold_1.00", HuntClip.Hold, 1f, 0f),
                ("Execute_start", HuntClip.Execute, HakoOnnaHunter.WringStart, 0f),
                ("Execute_mid", HuntClip.Execute, (HakoOnnaHunter.WringStart + HakoOnnaHunter.WringEnd) * .5f, .5f),
                ("Execute_snap", HuntClip.Execute, HakoOnnaHunter.WringEnd, 1f),
                ("Execute_slack", HuntClip.Execute, HakoOnnaHunter.LetGo, 1f),
            };
            foreach (string who in new[] { "Daisuke", "Miho" })
                foreach (var (tag, clip, time, wring) in held)
                {
                    var her = HakoOnnaHunter.Spawn();
                    her.Pose(clip, clip == HuntClip.Hold ? time * her.Length(clip) : time);
                    var victim = Victim(who);
                    var pose = new ExplorerExecution(victim, her);
                    pose.Apply(1f, wring, 1.7f);
                    var look = new Vector3(0f, .6f, .25f) * HakoOnnaHunter.Stature;
                    Views($"{who}_{tag}", look);
                    if (who == "Daisuke")
                    {
                        // 被抓的人看到的：自己的模型不画
                        foreach (var r in victim.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                        var eye = her.transform.TransformPoint(HakoOnnaHunter.VictimEyes);
                        Shoot(cam, key, eye, her.Mouth.position, 75f, Path.Combine(outDir, $"{tag}_victim.jpg"));
                        // 她自己看到的：镜头在她脸前一点，自己只留影子
                        foreach (var r in victim.GetComponentsInChildren<Renderer>(true)) r.enabled = r != victim.Arms;
                        her.SetShadowOnly(true);
                        var from = her.Face.position + her.Face.forward * .04f;
                        Shoot(cam, key, from, victim.Eyes.position, 75f, Path.Combine(outDir, $"{tag}_hers.jpg"));
                        shots += 2;
                    }
                    Object.DestroyImmediate(victim.gameObject);
                    Object.DestroyImmediate(her.gameObject);
                }

            // 尸体（布娃娃）：0.3 秒、0.75 秒、3 秒
            foreach (float t in new[] { .4f, 1f, 4f })
            {
                var her = HakoOnnaHunter.Spawn();
                her.Pose(HuntClip.Execute, Mathf.Lerp(HakoOnnaHunter.LetGo, her.Length(HuntClip.Execute), t));
                var victim = Victim("Daisuke");
                var pose = new ExplorerExecution(victim, her);
                pose.Apply(1f, 1f, 1.7f);
                var corpse = pose.Leave();
                Object.DestroyImmediate(victim.gameObject);
                corpse.Advance(ExplorerCorpse.FallSeconds * t);
                Views($"Corpse_{F(t)}", new Vector3(0f, .4f, .35f) * HakoOnnaHunter.Stature, true);
                Object.DestroyImmediate(corpse.gameObject);
                Object.DestroyImmediate(her.gameObject);
            }
            // 个子：原来的大小、大辅、现在的大小、美穂，站成一排
            {
                var old = HakoOnnaHunter.Spawn();
                old.transform.localScale = Vector3.one;
                old.transform.position = new Vector3(-1.2f, 0f, 0f);
                old.Pose(HuntClip.Stand, 0f);
                var now = HakoOnnaHunter.Spawn();
                now.transform.position = new Vector3(.4f, 0f, 0f);
                now.Pose(HuntClip.Stand, 0f);
                var first = Victim("Daisuke");
                first.transform.SetPositionAndRotation(new Vector3(-.4f, 0f, 0f), Quaternion.identity);
                var second = Victim("Miho");
                second.transform.SetPositionAndRotation(new Vector3(1.2f, 0f, 0f), Quaternion.identity);
                Shoot(cam, key, new Vector3(0f, 1f, 5.6f), new Vector3(0f, .92f, 0f), 30f, Path.Combine(outDir, "Size_compare.jpg"));
                shots++;
                foreach (var made in new[] { old.gameObject, now.gameObject, first.gameObject, second.gameObject }) Object.DestroyImmediate(made);
            }
            // 五个人跪直了够不够得到她的脸
            foreach (string who in ExplorerVisual.Names)
            {
                var her = HakoOnnaHunter.Spawn();
                her.Pose(HuntClip.Hold, 0f);
                var victim = Victim(who);
                var pose = new ExplorerExecution(victim, her);
                Debug.Log($"[Hako Hunter] {who}：跪直了离 VictimEyes 还差 {pose.Sunk.ToString("0.000", CultureInfo.InvariantCulture)} m");
                Object.DestroyImmediate(victim.gameObject);
                Object.DestroyImmediate(her.gameObject);
            }
            Debug.Log($"[Hako Hunter] {shots} 张检查图 → {outDir}");
        }

        static ExplorerVisual Victim(string who)
        {
            var victim = ExplorerVisual.Spawn(who, null);
            victim.transform.SetPositionAndRotation(new Vector3(.25f, 0f, .9f), Quaternion.Euler(0f, 195f, 0f));
            ExplorerAwake?.Invoke(victim, null);   // 编辑器里 Awake 不会自己跑；GripHand 要它找到的手指
            victim.SetFirstPerson(false);
            if (victim.Animator != null)
            {
                victim.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                victim.Animator.Play(ExplorerVisual.StateStand, 0, 0f);
                victim.Animator.Update(0f);
            }
            return victim;
        }

        static void Shoot(Camera cam, Light key, Vector3 eye, Vector3 look, float fov, string file)
        {
            cam.fieldOfView = fov;
            var rot = Quaternion.LookRotation(look - eye, Vector3.up);
            cam.transform.SetPositionAndRotation(eye, rot);
            key.transform.rotation = Quaternion.LookRotation(rot * Vector3.forward + Vector3.down * .45f);
            const int w = 960, h = 720;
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
            File.WriteAllBytes(file, tex.EncodeToJPG(90));
            cam.targetTexture = null;
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        static string ArgValue(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }

    /// <summary>猎杀动作文件的导入设置：只留 Hunt_ 开头的动作，走 / 跑 / 趴 / 爬循环。</summary>
    internal sealed class HakoOnnaHunterImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (assetPath != HakoOnnaHunterSetup.ClipsPath) return;
            var imp = (ModelImporter)assetImporter;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importVisibility = false;
            imp.importBlendShapes = false;
            imp.addCollider = false;
            imp.isReadable = false;
            imp.useFileScale = true;
            imp.globalScale = 1f;
            imp.bakeAxisConversion = true;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.optimizeGameObjects = false;
            imp.motionNodeName = "";
            imp.importAnimation = true;
            imp.resampleCurves = true;
            imp.animationCompression = ModelImporterAnimationCompression.Off;
        }

        void OnPreprocessAnimation()
        {
            if (assetPath != HakoOnnaHunterSetup.ClipsPath) return;
            var imp = (ModelImporter)assetImporter;
            var clips = new List<ModelImporterClipAnimation>();
            foreach (var c in imp.defaultClipAnimations)
            {
                string n = c.takeName.Substring(c.takeName.LastIndexOf('|') + 1);
                if (!n.StartsWith("Hunt_", StringComparison.Ordinal)) continue;
                c.name = n;
                c.loopTime = Array.IndexOf(HakoOnnaHunterSetup.Loops, n) >= 0;
                c.loopPose = false;
                c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = false;
                clips.Add(c);
            }
            imp.clipAnimations = clips.ToArray();
        }
    }
}
