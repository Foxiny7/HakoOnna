using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Grip = HakoOnna.Art.ItemGrip;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 郁子的相框（第五批，2026-12-01 用户定了样子：“都可以定”；返工 4.3、7.8）：
    /// <list type="bullet">
    /// <item>照片是模型里单独的一块 PhotoFace，自己的材质 M_Item_PhotoFace（不进烘焙的那张）：照片的颜色，自己微微发光（× 0.35）。</item>
    /// <item>上面 0.1 mm 再盖一层糊掉的照片 PhotoBlur（M_Item_PhotoBlur，半透明，平时关着），
    ///   <see cref="PhotoFrameVisual"/> 用它把照片从糊掉慢慢显出来、再慢慢糊回去。</item>
    /// <item>照片贴图 Textures/Items/PhotoFrame/T_Photo_&lt;种类&gt;.png（1024 × 728，8 种容器 + Hunt + Idle）：
    ///   Tools~/item_photos.py 拍，item_photo_age.py 做旧。导入时不缩成 2 的幂（不然 728 会被压成 512）。</item>
    /// <item>拿法 4（举在胸口前），握点在 Holds.cs：右手握着右边框中间，照片朝自己、背面朝外。</item>
    /// </list>
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string PhotoFrameModel = "Item_PhotoFrame";
        const string PhotoTexDir = TexDir + "/PhotoFrame";
        const string PhotoFaceMatPath = MatDir + "/M_Item_PhotoFace.mat";
        const string PhotoBlurMatPath = MatDir + "/M_Item_PhotoBlur.mat";
        const string PhotoRev = "photo1";
        /// <summary>照片自己发的光：照片的颜色 × 0.35（Blender 里的 PHOTO_GLOW）。线性值，原样写（见 Emissive）。</summary>
        const float PhotoGlow = .35f;

        /// <summary>一张照片：sRGB、不要 alpha、有 mipmap、Clamp（照片比看得见的地方大一点，边上不能卷回来）、不缩成 2 的幂。</summary>
        static Texture2D PhotoTexture(string state)
        {
            string path = $"{PhotoTexDir}/T_Photo_{state}.png";
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp))
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) throw new InvalidOperationException("缺少 " + path + "（先跑 Tools~/item_photos.py 和 item_photo_age.py）");
            }
            bool ok = imp.textureType == TextureImporterType.Default && imp.sRGBTexture
                      && imp.alphaSource == TextureImporterAlphaSource.None && !imp.alphaIsTransparency
                      && imp.mipmapEnabled && !imp.isReadable && imp.maxTextureSize == 1024
                      && imp.npotScale == TextureImporterNPOTScale.None && imp.wrapMode == TextureWrapMode.Clamp
                      && imp.textureCompression == TextureImporterCompression.CompressedHQ;
            if (!ok)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = true;
                imp.alphaSource = TextureImporterAlphaSource.None;
                imp.alphaIsTransparency = false;
                imp.mipmapEnabled = true;
                imp.isReadable = false;
                imp.maxTextureSize = 1024;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>照片：平时是糊掉的那张（换照片用 MaterialPropertyBlock），光滑度 0.5（相纸），自己微微发光。</summary>
        static Material PhotoFaceMaterial() => Upsert(PhotoFaceMatPath, m =>
        {
            Opaque(m);
            var idle = PhotoTexture("Idle");
            m.SetTexture("_BaseMap", idle);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", .5f);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_EmissionMap", idle);
            m.SetColor("_EmissionColor", new Color(PhotoGlow, PhotoGlow, PhotoGlow));
            Emissive(m);
        }, PhotoRev);

        /// <summary>
        /// 盖在照片上的糊掉的那张：普通的半透明（不保留高光），这样高光和自发光也跟着透明度淡掉，
        /// 看清时不会还留着糊掉那张的光。在玻璃（3000）前面画。
        /// </summary>
        static Material PhotoBlurMaterial() => Upsert(PhotoBlurMatPath, m =>
        {
            var idle = PhotoTexture("Idle");
            m.SetFloat("_WorkflowMode", 1f);
            m.SetTexture("_BaseMap", idle);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", .5f);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_EmissionMap", idle);
            m.SetColor("_EmissionColor", new Color(PhotoGlow, PhotoGlow, PhotoGlow));
            Emissive(m);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_BlendModePreserveSpecular", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_CastShadows", 0f);
            m.SetFloat("_Cull", (float)CullMode.Back);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHAMODULATE_ON");
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)RenderQueue.Transparent - 1;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
        }, PhotoRev);

        /// <summary>相框：照片上面盖一层糊掉的那张（同一个网格，高 0.1 mm，平时关着），挂 PhotoFrameVisual，填 10 张照片。</summary>
        static void RigPhotoFrame(GameObject root)
        {
            var face = Part(root, "PhotoFace");
            float thick = Spread(WorldVerts(face), Vector3.up);
            if (thick > .001f) Debug.LogWarning($"[Hako Items] 相框的照片沿竖直方向有 {thick * 1000f:0.0} mm 厚，可能不是朝上的");
            var go = new GameObject("PhotoBlur");
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(face.position + Vector3.up * BloodLift, face.rotation);
            go.transform.localScale = face.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = face.GetComponent<MeshFilter>().sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = PhotoBlurMaterial();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            r.enabled = false;
            var vis = root.AddComponent<PhotoFrameVisual>();
            var so = new SerializedObject(vis);
            SetRef(so, "face", face.GetComponent<Renderer>());
            SetRef(so, "blur", r);
            SetRef(so, "idle", PhotoTexture("Idle"));
            SetRef(so, "hunt", PhotoTexture(PhotoFrameVisual.Hunt));
            var prints = so.FindProperty("prints");
            prints.arraySize = HakoOnnaGhost.Kinds.Length;
            for (int i = 0; i < HakoOnnaGhost.Kinds.Length; i++)
                prints.GetArrayElementAtIndex(i).objectReferenceValue = PhotoTexture(HakoOnnaGhost.Kinds[i]);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ 拿在手上（拿法 4）的检查图

        /// <summary>
        /// 批处理：只重拍相框拿在手上的图，行写进 Source~/Items/review_hold/holds_frame.json。要临时导入动作包，约 5 分钟。
        /// 先在 Idle_Torch_Loop（镜像成右手）的 6 个时刻记下手的姿势，再把握柄绕指节方向转 β（相框在自己的平面里转）、
        /// 绕握柄转 γ（照片左右转）每 1° 算一遍，挑长边最平、照片最朝眼睛的一组，日志里给出新的握柄和指节方向（抄进 Grips）。
        /// 图按挑出来的握法拍（t04_frame / f04_frame），另拍一组只转 β、γ = 0 的（t04_alt / f04_alt）对比。
        /// 握法只在这次运行的内存里换，Grips 和物品目录都不动。
        /// </summary>
        public static void ReviewFrameHold()
        {
            Directory.CreateDirectory(HoldDir);
            var rows = new List<Row>();
            var g0 = Grips[PhotoFrameModel];
            ExplorerAnimSetup.BringSources();
            try
            {
                var (cam, key) = ExplorerSetup.Stage();
                var torch = Take("UAL1", "Idle_Torch_Loop");
                var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(ExplorerAnimSetup.ClipPath("Idle"));
                var (best, flat) = MeasureFrameHold(torch);
                var studio = StudioCube();
                var probe = new GameObject("StudioReflection").AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Custom;
                probe.customBakedTexture = studio;
                probe.size = Vector3.one * 20f;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = studio;
                RenderSettings.reflectionIntensity = 1f;
                Vector3 from = new Vector3(1.05f, 1.5f, 2.2f), at = new Vector3(.05f, 1.22f, .1f);

                void Shoot(Grip g, string third, string thirdTitle, string first, string firstTitle)
                {
                    Grips[PhotoFrameModel] = g;
                    ClipRow(cam, key, rows, third, thirdTitle, "Kenta", PhotoFrameModel, Loop(torch, 3), from, at, 32f, true);
                    var row = new Row { group = "first", title = firstTitle };
                    var poses = new[] { FrameView(FrameCarryAt, FrameCarryTilt), FrameView(FrameRaisedAt, FrameRaisedTilt) };
                    for (int i = 0; i < poses.Length; i++)
                    {
                        var v = Actor("Kenta");
                        Sample(v, idle, 0f);
                        v.SetFirstPerson(true, false);
                        var eye = new Vector3(0f, ExplorerVisual.CameraHeight, v.Eyes.position.z);
                        var item = Prop(PhotoFrameModel);
                        if (i == 1) item.GetComponent<PhotoFrameVisual>().Snap("ChaTansu");
                        Hold(item, g, eye + poses[i].at, poses[i].axis, poses[i].face);
                        HandOnto(v, item, g, false, new Vector3(1f, -1f, -.5f));
                        Shot(cam, key, row, $"{first}_{i}", i == 0 ? "郁子的相框：拿着（糊掉的旧照片）" : "郁子的相框：举起来看（照片里是茶箪笥）",
                            eye, eye + Vector3.forward, 60f, FW, FH);
                        Object.DestroyImmediate(item.gameObject);
                        Object.DestroyImmediate(v.gameObject);
                    }
                    rows.Add(row);
                }

                Shoot(best, "t04_frame", "拿法 4 举在胸口前：郁子的相框（健太）— Idle_Torch_Loop（镜像成右手；别人看到的是背面）",
                    "f04_frame", "第一人称：郁子的相框（平视；右手 IK，不用片段）");
                Shoot(flat, "t04_alt", "对比：只转 β（γ = 0）", "f04_alt", "对比：只转 β（γ = 0），第一人称");
            }
            finally
            {
                Grips[PhotoFrameModel] = g0;
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                ExplorerAnimSetup.DropSources();
            }
            WriteRows($"{HoldDir}/holds_frame.json", rows);
            Debug.Log($"[Hako Items] 相框拿法图 {rows.Sum(r => r.tiles.Count)} 张在 {HoldDir}");
        }

        /// <summary>批处理：重填物品目录（握点、第一人称的姿势），再拍相框拿在手上的图。</summary>
        public static void SetupAndReviewFrameHold()
        {
            SetupAll();
            AssetDatabase.Refresh();
            ReviewFrameHold();
        }

        /// <summary>批处理：只按 Grips 和 HoldSpecs 重填物品目录里相框那一条拿在手上的数据，不重做预制体和图标。</summary>
        public static void RefillFrameHold()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemArtCatalog>(CatalogPath);
            var e = catalog != null ? catalog.Find(PhotoFrameModel) : null;
            if (e == null) throw new InvalidOperationException("物品目录里没有 " + PhotoFrameModel + "（先跑 SetupAll）");
            FillHold(e);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Hako Items] 目录里相框的握法：握柄 {e.grip.axis:F4}，指节 {e.grip.face:F4}；拿着 {e.view.at:F3}，举起来 {e.viewRaised.at:F3}");
        }

        /// <summary>
        /// 第三人称里相框歪多少，6 个时刻平均：长边和水平面的夹角（握着的那头高为正），照片上边的仰角（90 = 竖直），
        /// 照片法线离“照片 → 眼睛”的角度。手的姿势只量一次，β、γ 的每一种都按 PutInHand 的算法直接算。
        /// 返回 (挑出来的握法：|长边| + 0.25 × 离正对眼睛 最小，β ±45°、γ ±20° 以内；只转 β、长边最平的握法)。
        /// </summary>
        static (Grip best, Grip flat) MeasureFrameHold(AnimationClip torch)
        {
            var g0 = Grips[PhotoFrameModel];
            var hands = new List<(Quaternion grip, Vector3 pos, Vector3 eyes)>();
            foreach (var (clip, t, _) in Loop(torch, 6))
            {
                var v = Actor("Kenta");
                Sample(v, clip, t);
                MirrorPose(v);
                hands.Add((v.RightHand.rotation * HandGrip(v, false), v.RightHand.position, v.Eyes.position));
                Object.DestroyImmediate(v.gameObject);
            }

            Grip Turn(float beta, float gamma)
            {
                var axis = Quaternion.AngleAxis(beta, g0.face) * g0.axis;
                return new Grip(g0.point, axis, Quaternion.AngleAxis(gamma, axis) * g0.face, g0.radius, g0.curl);
            }

            (float tilt, float roll, float facing) Measure(Grip g)
            {
                float tilt = 0f, roll = 0f, facing = 0f;
                foreach (var (grip, pos, eyes) in hands)
                {
                    var rot = grip * Quaternion.Inverse(Frame(g.axis, g.face, false));
                    var root = pos + grip * Fist(g) - rot * g.point;
                    tilt += Mathf.Asin(Mathf.Clamp((rot * Vector3.right).y, -1f, 1f)) * Mathf.Rad2Deg;
                    roll += Mathf.Asin(Mathf.Clamp((rot * Vector3.forward).y, -1f, 1f)) * Mathf.Rad2Deg;
                    facing += Vector3.Angle(rot * Vector3.up, eyes - (root + rot * FramePhoto));
                }
                return (tilt / hands.Count, roll / hands.Count, facing / hands.Count);
            }

            string Describe(float beta, float gamma, Grip g)
            {
                var (tilt, roll, facing) = Measure(g);
                return $"β {beta,4:+0;-0;0}° γ {gamma,4:+0;-0;0}°：长边 {tilt,6:+0.0;-0.0}°，上边仰角 {roll,5:0.0}°，离正对眼睛 {facing,5:0.0}°" +
                       $"（握柄 {g.axis.x:0.0000}f, {g.axis.y:0.0000}f, {g.axis.z:0.0000}f；指节 {g.face.x:0.0000}f, {g.face.y:0.0000}f, {g.face.z:0.0000}f）";
            }

            var sb = new StringBuilder($"[Hako Items] 相框拿法 4（第三人称，健太，Idle_Torch_Loop 镜像，6 个时刻平均）：现在的握柄 {g0.axis}，指节 {g0.face}\n");
            for (int b = -30; b <= 30; b += 10)
                for (int c = -20; c <= 20; c += 10)
                    sb.AppendLine("  " + Describe(b, c, Turn(b, c)));
            float bestScore = float.MaxValue, flatTilt = float.MaxValue;
            int bestB = 0, bestC = 0, flatB = 0;
            for (int b = -45; b <= 45; b++)
                for (int c = -20; c <= 20; c++)
                {
                    var (tilt, _, facing) = Measure(Turn(b, c));
                    float score = Mathf.Abs(tilt) + .25f * facing;
                    if (score < bestScore) { bestScore = score; bestB = b; bestC = c; }
                    if (c == 0 && Mathf.Abs(tilt) < flatTilt) { flatTilt = Mathf.Abs(tilt); flatB = b; }
                }
            var best = Turn(bestB, bestC);
            var flat = Turn(flatB, 0);
            sb.AppendLine("  挑出来的（|长边| + 0.25 × 离正对眼睛 最小）：" + Describe(bestB, bestC, best));
            sb.AppendLine("  只转 β（γ = 0，长边最平）：" + Describe(flatB, 0, flat));
            Debug.Log(sb.ToString());
            return (best, flat);
        }
    }
}
