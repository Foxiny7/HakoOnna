using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 对局里看得见、但不在物品目录里的物品（用户 2026-12-01：游戏里没纹理的物品都要有纹理）：
    /// 掉在地上的东西原来是一个灰方块 / 一根圆柱，手里的手电筒是两个纯色圆柱。这里给它们配上第一批烘好贴图的模型。
    /// <list type="bullet">
    /// <item><see cref="GroundModels"/>：Resources/Items/&lt;模型名&gt;.prefab（只有网格和材质，躺在地上的姿势，原点在底面中心），
    ///   和目录里的预制体一样做法，但不进 ItemArtCatalog（目录是新物品表的，这几件是现在规则里的旧物品）。</item>
    /// <item><see cref="HeldFlashlight"/>：Resources/Items/Flashlight_Held.prefab，拿在手上用：原点在筒身直段的中间，
    ///   +Z 沿光束、+Y 是开关那一面（模型里的 Axis 节点）。筒身直段半径 2.05 cm、从 -6.9 到 +6.8 cm，灯头前沿在 +15 cm。</item>
    /// </list>
    /// 菜单：Hako/Art/物品：地面和手持的预制体。批处理：-executeMethod HakoOnna.Art.EditorTools.ItemArtSetup.SetupGround
    /// </summary>
    internal static partial class ItemArtSetup
    {
        static readonly string[] GroundModels =
        {
            "Item_Flashlight", "Item_GateKey", "Item_Pliers", "Item_RustyChain", "Item_WhiteWoodenStake",
            "Item_Bag_Zuda",
            // 日记本 Item_Diary_Notebook 2026-12-03 起在目录里（拿在手上，ItemArtSetup.Papers.cs）
        };

        internal const string FlashlightModel = "Item_Flashlight";
        internal const string HeldFlashlight = PrefabDir + "/Flashlight_Held.prefab";

        [MenuItem("Hako/Art/物品：地面和手持的预制体", priority = 61)]
        public static void SetupGround()
        {
            AssetDatabase.Refresh();
            ArtKit.EnsureFolder(MatDir);
            ArtKit.EnsureFolder(PrefabDir);
            var report = new StringBuilder();
            foreach (string model in GroundModels)
            {
                string fbx = $"{ModelDir}/{model}.fbx";
                if (AssetImporter.GetAtPath(fbx) == null)
                {
                    Debug.LogError($"[Hako Items] 缺少 {fbx}（先用 Blender 脚本导出）");
                    continue;
                }
                ConfigureModel(fbx);
                var mat = EnsureMaterial(model);
                BuildPrefab(model, fbx, mat, out var bounds);
                report.AppendLine($"  {model}: {bounds.size.x * 100f:0.0} × {bounds.size.z * 100f:0.0} × {bounds.size.y * 100f:0.0} cm");
            }
            report.AppendLine("  " + BuildHeldFlashlight());
            AssetDatabase.SaveAssets();
            // 菜单 / 开场用的手电筒预制体（FilmCameraSetup.Setup）要等对局的握法常数跟着新模型改完再重建，这里不自动跑
            Debug.Log($"[Hako Items] 地面和手持的预制体：\n{report}");
        }

        /// <summary>手电筒的模型挂到 parent 下，摆成“原点在筒身中间、+Z 沿光束、+Y 开关朝上”。菜单的手电筒预制体也用这个。</summary>
        internal static GameObject AddHeldFlashlight(Transform parent)
        {
            string fbx = $"{ModelDir}/{FlashlightModel}.fbx";
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (source == null) return null;
            var mat = EnsureMaterial(FlashlightModel);
            var holder = new GameObject("Model");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(source, holder.transform);
            var axis = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Axis");
            if (axis == null)
            {
                Object.DestroyImmediate(holder);
                throw new InvalidOperationException(fbx + " 里没有 Axis 节点（重新跑 item_build.py Item_Flashlight）");
            }
            // 让 Axis 落在 holder 的原点、朝向一致
            // （FBX 导入只把网格转成 Y 朝上，空节点自己的轴还是 Blender 的：它的 +Y 是光束、+Z 是开关那一面）
            var turn = Quaternion.Inverse(Quaternion.LookRotation(axis.up, axis.forward));
            inst.transform.rotation = turn * inst.transform.rotation;
            inst.transform.position -= axis.position;   // 转完以后 Axis 的新位置
            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = PartMaterial(r.name, mat, out bool casts);
                r.sharedMaterials = Enumerable.Repeat(m, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                r.shadowCastingMode = casts ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = true;
            }
            holder.transform.SetParent(parent, false);
            return holder;
        }

        static string BuildHeldFlashlight()
        {
            ConfigureModel($"{ModelDir}/{FlashlightModel}.fbx");
            var root = new GameObject("Flashlight_Held");
            try
            {
                if (AddHeldFlashlight(root.transform) == null) return "Flashlight_Held: 没有模型";
                var b = new Bounds(Vector3.zero, Vector3.zero);
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) b.Encapsulate(r.bounds);
                PrefabUtility.SaveAsPrefabAsset(root, HeldFlashlight);
                return $"Flashlight_Held: Z {b.min.z * 100f:0.0} … {b.max.z * 100f:0.0} cm，X ±{b.extents.x * 100f:0.0}，Y {b.min.y * 100f:0.0} … {b.max.y * 100f:0.0}";
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
