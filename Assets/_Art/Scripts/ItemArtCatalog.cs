using System;
using System.Collections.Generic;
using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 物品的美术目录：每种物品的预制体、图标、占地大小。由编辑器菜单“Hako/Art/物品：材质、预制体和目录”生成，
    /// 存在 Resources/Items/ItemArtCatalog。
    /// <list type="bullet">
    /// <item>程序用法：<c>var e = ItemArtCatalog.Load().Find("Item_Ofuda");</c>，然后 <c>Instantiate(e.prefab)</c>。</item>
    /// <item>id 就是模型名（Item_Ofuda、Item_Bucket……），和 ItemKind 怎么对应由玩法那边定。</item>
    /// <item>预制体只有网格和材质：原点在底面中心，躺在地上的姿势，没有碰撞体，也没有脚本。</item>
    /// <item>footprint 是躺着时占的地方（本地 X、Z，米），可以直接当 ContainerVisual.ShuffleItemSlots / FitItemSlot 的 sizes。</item>
    /// </list>
    /// </summary>
    public sealed class ItemArtCatalog : ScriptableObject
    {
        public const string ResourcePath = "Items/ItemArtCatalog";

        [Serializable]
        public sealed class Entry
        {
            [Tooltip("模型名，例如 Item_Ofuda")] public string id;
            [Tooltip("只有网格和材质的预制体")] public GameObject prefab;
            [Tooltip("物品栏图标，256 × 256，透明底")] public Sprite icon;
            [Tooltip("躺在地上时占的地方：本地 X、Z（米）")] public Vector2 footprint;
            [Tooltip("躺在地上时的高度（米）")] public float height;
        }

        [SerializeField] Entry[] entries = Array.Empty<Entry>();

        public IReadOnlyList<Entry> Entries => entries;

        static ItemArtCatalog cached;

        /// <summary>从 Resources 读目录（读一次）。没生成过时返回 null。</summary>
        public static ItemArtCatalog Load()
        {
            if (cached == null) cached = Resources.Load<ItemArtCatalog>(ResourcePath);
            return cached;
        }

        /// <summary>按模型名找；没有时返回 null。</summary>
        public Entry Find(string id)
        {
            for (int i = 0; i < entries.Length; i++)
                if (entries[i] != null && entries[i].id == id) return entries[i];
            return null;
        }

#if UNITY_EDITOR
        /// <summary>编辑器生成目录时用。</summary>
        public void EditorSetEntries(Entry[] value) => entries = value ?? Array.Empty<Entry>();
#endif
    }
}
