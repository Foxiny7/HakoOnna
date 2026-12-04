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
    /// <item>预制体只有网格和材质：原点在底面中心，躺在地上的姿势，没有碰撞体。只有会动的四件带一个表现脚本：
    ///   伏角计 <see cref="DipNeedleVisual"/>、血银镜 <see cref="BloodMirrorVisual"/>、猎枪 <see cref="ShotgunVisual"/>、
    ///   郁子的相框 <see cref="PhotoFrameVisual"/>（2026-12-01，换照片）。</item>
    /// <item>footprint 是躺着时占的地方（本地 X、Z，米），可以直接当 ContainerVisual.ShuffleItemSlots / FitItemSlot 的 sizes。</item>
    /// <item>汽油桶（Item_Gasoline，2026-11-30 进目录）：拿法是 None（选中时手上是空的），只在倒汽油（拿法 7，ExplorerHands.Pour）时拿出来；
    ///   grip 是中间的提手（axis 沿提手、朝出油口那头），tip 是出油口，support 是左手托的桶底。</item>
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

            [Header("拿在手上（美术设定 5.2，ExplorerHands 用）")]
            [Tooltip("拿法；None = 不拿在手上")] public HoldStyle hold;
            [Tooltip("右手握在哪（物品根节点的坐标）")] public ItemGrip grip;
            [Tooltip("别人看到的：用一次（喝、推、挥）或者举起来（拿法 4）时，控制器 Hands 层播哪个片段")] public HandsClip useClip;
            [Tooltip("第一人称：拿着（跟着镜头）")] public ViewPose view;
            [Tooltip("第一人称：举到眼前（拿法 4）、抵肩瞄准（猎枪）")] public ViewPose viewRaised;
            [Tooltip("第一人称：用一次时中间经过的姿势（时刻 0–1；开头和结尾是 view，不用写）")]
            public ViewKey[] viewMotion = Array.Empty<ViewKey>();
            [Tooltip("第一人称：装弹（猎枪）")] public ViewPose viewReload;
            [Tooltip("拿法 1（探测仪）：探头最低的那一点；拿法 7（汽油桶）：出油口。物品根节点的坐标")] public Vector3 tip;
            [Tooltip("拿法 7（汽油桶）：左手托的地方（桶底靠后那头，手心贴着、朝 -Y），物品根节点的坐标")] public Vector3 support;
            [Tooltip("拿法 4：举起来读的时候手上换成这件（目录里的 id，例如日记本换成翻开的 Item_Diary_NotebookOpen）；空 = 不换")]
            public string readAs;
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
