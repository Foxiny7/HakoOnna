using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 钥匙的闪光（HakoOnna.Art.KeyGlint + Shaders/HakoKeyGlint.shader），2026-12-01：钥匙铁的部分上方闪一个四角星。
    /// <list type="bullet">
    /// <item>材质 Materials/Effects/M_KeyGlint.mat：挂在钥匙预制体上，shader 才会进包。</item>
    /// <item>星星的位置：按模型材质的金属遮罩（_MetallicGlossMap 的 R）找出铁的顶点，取离铁的中心最近的那一点、再往上 8 mm
    /// （不会落在钥匙环的空心里、木牌上）。见 <see cref="MetalAnchor"/>。</item>
    /// <item>“挂到钥匙上”：给 Resources/Items 里钥匙的地面模型加 KeyGlint（<see cref="KeyModels"/>）。
    /// 这些预制体是物品的编辑器脚本重新生成的（三种钥匙在 ItemArtSetup.Parts.cs 的 RigParts，大门钥匙在 ItemArtSetup.Ground.cs），
    /// 手挂的会被下一次生成冲掉：长久的做法是在生成里调 <see cref="Attach"/>。用户看过预览、定了样子以后才挂。</item>
    /// </list>
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.KeyGlintSetup.ApplyToKeys -quit
    /// 预览图：HakoOnna.Art.EditorTools.ArtSnapshot.ShootKeyGlint（ArtSnapshot.KeyGlint.cs）
    /// </summary>
    internal static class KeyGlintSetup
    {
        internal const string MaterialPath = "Assets/_Art/Materials/Effects/M_KeyGlint.mat";
        const string ItemsDir = "Assets/_Art/Resources/Items";

        /// <summary>地面上会闪的钥匙模型（Resources/Items 里的预制体名）。</summary>
        internal static readonly string[] KeyModels = { "Item_GateKey", "Item_BoxKey", "Item_RoomKey", "Item_GardenKey" };

        /// <summary>没有一处金属度到 0.5 的钥匙（锈铁）按这个门槛算铁，见 <see cref="MetalAnchor"/>。</summary>
        const float RustyMetal = .01f;

        internal static Material EnsureMaterial()
        {
            var shader = Shader.Find(KeyGlint.ShaderName);
            if (shader == null) throw new System.Exception($"[Hako Art] 找不到 shader {KeyGlint.ShaderName}（Shaders/HakoKeyGlint.shader 没编译过？）");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
                mat = new Material(shader) { name = "M_KeyGlint" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            else if (mat.shader != shader) mat.shader = shader;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
            return mat;
        }

        /// <summary>给一个物体（钥匙地面模型的根）挂 KeyGlint，填材质和星星的位置（预览和预制体共用）。</summary>
        internal static KeyGlint Attach(GameObject go, Material mat)
        {
            var glint = go.GetComponent<KeyGlint>();
            if (glint == null) glint = go.AddComponent<KeyGlint>();
            var so = new SerializedObject(glint);
            so.FindProperty("glintMaterial").objectReferenceValue = mat;
            var at = MetalAnchor(go);
            so.FindProperty("hasAnchor").boolValue = at.HasValue;
            if (at.HasValue) so.FindProperty("anchor").vector3Value = at.Value;
            so.ApplyModifiedPropertiesWithoutUndo();
            return glint;
        }

        /// <summary>
        /// 星星放哪（根的本地坐标）：铁的顶点里，离它们中心（水平方向）最近的那一个，
        /// 高度取它附近 2 cm 以内铁的最高点再往上 8 mm。没有遮罩贴图就当整个模型都是铁；一个铁的顶点都没有返回 null（放模型正上方）。
        /// 铁 = 金属度 ≥ 0.5；整把钥匙都没到 0.5 的（庭院钥匙是锈铁，金属度最高 0.35）就退到 ≥ <see cref="RustyMetal"/>：
        /// 木牌、绳子的金属度是 0，锈也比它高。
        /// </summary>
        internal static Vector3? MetalAnchor(GameObject root)
        {
            var all = new List<(Vector3 p, float r)>();
            var masks = new Dictionary<Texture, Texture2D>();
            try
            {
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr = mf.GetComponent<MeshRenderer>();
                    var mesh = mf.sharedMesh;
                    if (mr == null || mesh == null || mf.name == KeyGlint.StarName) continue;
                    var mat = mr.sharedMaterial;
                    var tex = mat != null && mat.HasProperty("_MetallicGlossMap") ? mat.GetTexture("_MetallicGlossMap") : null;
                    Texture2D mask = null;
                    if (tex != null && !masks.TryGetValue(tex, out mask))
                    {
                        string path = AssetDatabase.GetAssetPath(tex);
                        if (File.Exists(path))
                        {
                            mask = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                            if (!mask.LoadImage(File.ReadAllBytes(path))) { Object.DestroyImmediate(mask); mask = null; }
                        }
                        masks[tex] = mask;
                    }
                    var v = mesh.vertices;
                    var uv = mesh.uv;
                    for (int i = 0; i < v.Length; i++)
                    {
                        float r = mask != null && i < uv.Length ? mask.GetPixelBilinear(uv[i].x, uv[i].y).r : 1f;
                        all.Add((root.transform.InverseTransformPoint(mf.transform.TransformPoint(v[i])), r));
                    }
                }
            }
            finally
            {
                foreach (var m in masks.Values)
                    if (m != null) Object.DestroyImmediate(m);
            }
            float maxR = 0f;
            foreach (var a in all) maxR = Mathf.Max(maxR, a.r);
            float cut = maxR >= .5f ? .5f : RustyMetal;
            var pts = new List<Vector3>();
            foreach (var a in all)
                if (a.r >= cut) pts.Add(a.p);
            if (pts.Count == 0) return null;
            var c = Vector3.zero;
            foreach (var p in pts) c += p;
            c /= pts.Count;
            var best = pts[0];
            float bestD = float.MaxValue;
            foreach (var p in pts)
            {
                float d = (p.x - c.x) * (p.x - c.x) + (p.z - c.z) * (p.z - c.z);
                if (d < bestD) { bestD = d; best = p; }
            }
            float top = best.y;
            foreach (var p in pts)
                if ((p.x - best.x) * (p.x - best.x) + (p.z - best.z) * (p.z - best.z) < .02f * .02f) top = Mathf.Max(top, p.y);
            return new Vector3(best.x, top + .008f, best.z);
        }

        [MenuItem("Hako/Art/钥匙闪光：挂到钥匙上", priority = 62)]
        public static void ApplyToKeys()
        {
            var mat = EnsureMaterial();
            int done = 0;
            foreach (var model in KeyModels)
            {
                string path = $"{ItemsDir}/{model}.prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                {
                    Debug.LogWarning($"[Hako Art] 钥匙闪光：没有 {path}，先跑“物品：地面和手持的预制体”");
                    continue;
                }
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Attach(root, mat);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    done++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Hako Art] 钥匙闪光：挂好 {done}/{KeyModels.Length} 个钥匙预制体（{string.Join("、", KeyModels)}）");
        }
    }
}
