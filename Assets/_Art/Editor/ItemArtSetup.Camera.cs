using System;
using UnityEditor;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 美穂的相机当物品用（返工 7.13、7.14：初始道具，占背包格，能丢能给）。模型就是主菜单那台
    /// （<see cref="FilmCameraSetup"/> 的 Resources/Menu/Camera_Film，Poly Haven CC0），不走物品的烘焙流程：
    /// 这里只给它包一个放在地上的预制体 Resources/Items/Item_Camera（底面贴地、水平居中），拍图标，加一条物品目录。
    /// 拿在手上的样子没有做（拿法 0）：拍照时怎么举，等玩法定了再做。
    /// </summary>
    internal static partial class ItemArtSetup
    {
        const string CameraModel = "Item_Camera";

        /// <summary>相机的目录条目；主菜单的相机预制体不在时返回 null（先跑 FilmCameraSetup）。</summary>
        static ItemArtCatalog.Entry CameraEntry()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(FilmCameraSetup.CameraPrefab);
            if (source == null)
            {
                Debug.LogWarning($"[Hako Items] 没有 {FilmCameraSetup.CameraPrefab}，相机没进物品目录");
                return null;
            }
            var root = new GameObject(CameraModel);
            GameObject prefab;
            Bounds bounds;
            try
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                body.name = "Body";
                // 转半圈：物品图标是从左前上方拍的，镜头要朝着那边（不转拍到的是机背）
                body.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 180f, 0f));
                foreach (var l in body.GetComponentsInChildren<Light>(true)) l.enabled = false;   // 闪光灯只在主菜单里亮
                var rs = body.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) throw new InvalidOperationException("相机预制体里没有网格");
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                body.transform.position = new Vector3(-b.center.x, -b.min.y, -b.center.z);        // 底面贴地，水平居中
                bounds = new Bounds(new Vector3(0f, b.extents.y, 0f), b.size);
                prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{CameraModel}.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            Sprite icon = null;
            try { icon = RenderIcon(CameraModel, prefab, bounds); }
            catch (Exception e) { Debug.LogWarning($"[Hako Items] {CameraModel} 的图标没出来：{e.Message}"); }
            Debug.Log($"[Hako Items] {CameraModel}: {bounds.size.x * 100f:0.0} × {bounds.size.z * 100f:0.0} × {bounds.size.y * 100f:0.0} cm（X × Z × 高）");
            return new ItemArtCatalog.Entry
            {
                id = CameraModel, prefab = prefab, icon = icon,
                footprint = new Vector2(bounds.size.x, bounds.size.z), height = bounds.size.y,
            };
        }
    }
}
