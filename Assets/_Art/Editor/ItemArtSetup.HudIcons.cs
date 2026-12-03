using UnityEditor;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 物品栏里用的图标（界面方案 11.10）：目录里的 21 件物品已经有图标（<see cref="RenderIcon"/> 出的
    /// Textures/Items/Icons/Icon_*.png），HUD 直接用。这里只补对局里拿得到、但不在目录里的三件：手电筒、大门钥匙、日记。
    /// 它们是第一批的模型（Models/Items、Textures/Items 里都有），照同一个镜头、同一组灯渲染，
    /// 图标放到 UI/Resources/UI/Items/Icon_&lt;ItemKind 的名字&gt;.png，HUD 用 Resources.Load 读。
    /// 渲染时临时建的材质和预制体用完就删：这三件不进目录，也不留没人用的资源。
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.BuildHudIcons -quit
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string HudIconDir = "Assets/_Art/UI/Resources/UI/Items";

        /// <summary>规则里的物品名（ItemKind）和它的模型。</summary>
        static readonly (string kind, string model)[] HudExtra =
        {
            ("Flashlight", "Item_Flashlight"), ("GateKey", "Item_GateKey"), ("Diary", "Item_Diary_Notebook"),
        };

        [MenuItem("Hako/Art/物品：物品栏图标（手电筒、大门钥匙、日记）", priority = 61)]
        public static void BuildHudIcons()
        {
            ArtKit.EnsureFolder(MatDir);
            ArtKit.EnsureFolder(PrefabDir);
            ArtKit.EnsureFolder(IconDir);
            ArtKit.EnsureFolder(HudIconDir);
            int made = 0;
            foreach (var (kind, model) in HudExtra)
            {
                string fbx = $"{ModelDir}/{model}.fbx";
                if (AssetImporter.GetAtPath(fbx) == null)
                {
                    Debug.LogError($"[Hako Items] 缺少 {fbx}，{kind} 的图标没做");
                    continue;
                }
                ConfigureModel(fbx);
                string matPath = $"{MatDir}/M_{Short(model)}.mat";
                bool hadMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath) != null;
                var mat = EnsureMaterial(model);
                var prefab = BuildPrefab(model, fbx, mat, out var bounds);
                string prefabPath = AssetDatabase.GetAssetPath(prefab);
                RenderIcon(model, prefab, bounds);
                string from = $"{IconDir}/Icon_{Short(model)}.png", to = $"{HudIconDir}/Icon_{kind}.png";
                AssetDatabase.DeleteAsset(to);
                string error = AssetDatabase.MoveAsset(from, to);
                if (!string.IsNullOrEmpty(error)) Debug.LogError($"[Hako Items] {from} 没搬到 {to}：{error}");
                else made++;
                if (!string.IsNullOrEmpty(prefabPath)) AssetDatabase.DeleteAsset(prefabPath);
                if (!hadMaterial) AssetDatabase.DeleteAsset(matPath);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Hako Items] 物品栏图标 {made} / {HudExtra.Length} 个，在 {HudIconDir}");
        }
    }
}
