using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Art
{
    /// <summary>
    /// 探索者身上背着的东西（美术负责，纯表现，不同步；每个客户端自己调）：
    /// 扩展背包的包（信玄袋，最多 2 个，挂在腰两侧）和尸骨布包（背在背上）。
    /// <list type="bullet">
    /// <item><c>var carry = ExplorerCarry.For(explorerVisual);</c>（没有就加一个，加在探索者预制体的根节点上）</item>
    /// <item><c>carry.SetBags(n);</c> n = 0–2：第 1 个在左腰，第 2 个在右腰。</item>
    /// <item><c>carry.SetRemains(true / false);</c> 背上 / 放下尸骨布包。</item>
    /// </list>
    /// 模型来自物品目录（Item_Bag_Shingen、Item_Remains），跟着骨头动（腰、胸），不晃。
    /// 第一人称（ExplorerVisual.FirstPerson）时不画，只留影子。
    /// 挂点按骨架的 T 姿势算，所以什么时候调都行（蹲着、走着都一样）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExplorerCarry : MonoBehaviour
    {
        public const int MaxBags = 2;
        public const string BagId = "Item_Bag_Shingen", RemainsId = "Item_Remains";
        /// <summary>尸骨布包顶上的结离它底面（预制体原点）多高（米）：挂在井绳上时，把预制体的原点放在绳头下面这么多。</summary>
        public const float RemainsKnotHeight = .2f;

        // 挂的位置（探索者根节点的坐标：脚底在原点，脸朝 +Z，左边是 −X；米）
        const float BagScale = .85f;         // 挂在腰上比放在地上的略小一点，不然挡手
        const float BagSide = .195f;         // 离身体中线
        const float BagDrop = .165f;         // 包底在腰骨下面多少
        const float BagBack = -.11f;         // 挂在腰后侧，让开垂着和摆动的手
        const float BagLean = 8f;            // 上口往身体这边靠（度）
        const float RemainsDown = .04f;      // 布包中心在胸骨下面多少
        const float RemainsBack = -.115f;    // 布包底面（贴着背的那面）在胸骨后面多少
        const float RemainsRoll = 25f;       // 斜着背（度）

        ExplorerVisual visual;
        Animator animator;
        readonly GameObject[] bags = new GameObject[MaxBags];
        GameObject remains;
        bool firstPerson;
        Dictionary<string, SkeletonBone> bind;

        /// <summary>现在挂着几个包。</summary>
        public int Bags { get; private set; }
        /// <summary>背上有没有尸骨布包。</summary>
        public bool Remains => remains != null;

        /// <summary>这个探索者的 ExplorerCarry，没有就加一个。</summary>
        public static ExplorerCarry For(ExplorerVisual explorer)
        {
            if (explorer == null) return null;
            return explorer.TryGetComponent<ExplorerCarry>(out var c) ? c : explorer.gameObject.AddComponent<ExplorerCarry>();
        }

        void Awake() => Bind();

        void Bind()
        {
            if (visual == null) visual = GetComponent<ExplorerVisual>();
            if (animator == null) animator = visual != null ? visual.Animator : GetComponentInChildren<Animator>();
        }

        /// <summary>挂 count 个包（0–2）。多的拿掉，少的补上。</summary>
        public void SetBags(int count)
        {
            Bind();
            count = Mathf.Clamp(count, 0, MaxBags);
            for (int i = 0; i < MaxBags; i++)
            {
                if (i < count && bags[i] == null)
                {
                    float side = i == 0 ? -1f : 1f;
                    var hips = Bone(HumanBodyBones.Hips);
                    if (hips == null) break;
                    var at = BindToRoot(hips).GetColumn(3);
                    bags[i] = Attach(BagId, "Carry_Bag_" + i, hips,
                        new Vector3(side * BagSide, at.y - BagDrop, at.z + BagBack),
                        Quaternion.Euler(0f, side * -25f, side * BagLean), BagScale);
                }
                else if (i >= count && bags[i] != null)
                {
                    Remove(bags[i]);
                    bags[i] = null;
                }
            }
            Bags = 0;
            foreach (var b in bags) if (b != null) Bags++;
            ApplyView(true);
        }

        /// <summary>背上（true）或放下（false）尸骨布包。</summary>
        public void SetRemains(bool on)
        {
            Bind();
            if (on && remains == null)
            {
                var chest = Bone(HumanBodyBones.UpperChest);
                if (chest == null) chest = Bone(HumanBodyBones.Chest);
                if (chest == null) chest = Bone(HumanBodyBones.Spine);
                if (chest == null) return;
                var at = BindToRoot(chest).GetColumn(3);
                // 布包平放时 +Y 是打结的那面：转成结朝后、底面贴背，再斜过来
                remains = Attach(RemainsId, "Carry_Remains", chest,
                    new Vector3(0f, at.y - RemainsDown, at.z + RemainsBack),
                    Quaternion.Euler(0f, 0f, RemainsRoll) * Quaternion.Euler(-90f, 0f, 0f), 1f);
            }
            else if (!on && remains != null)
            {
                Remove(remains);
                remains = null;
            }
            ApplyView(true);
        }

        Transform Bone(HumanBodyBones b) => animator != null && animator.isHuman ? animator.GetBoneTransform(b) : null;

        GameObject Attach(string id, string name, Transform bone, Vector3 rootPos, Quaternion rootRot, float scale)
        {
            var entry = ItemArtCatalog.Load()?.Find(id);
            if (entry == null || entry.prefab == null) return null;
            var anchor = new GameObject(name).transform;
            anchor.SetParent(bone, false);
            var local = BindToRoot(bone).inverse * Matrix4x4.TRS(rootPos, rootRot, Vector3.one * scale);
            anchor.localPosition = local.GetColumn(3);
            anchor.localRotation = local.rotation;
            anchor.localScale = local.lossyScale;
            Instantiate(entry.prefab, anchor, false).name = "Model";
            return anchor.gameObject;
        }

        static void Remove(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        /// <summary>
        /// 骨头在 T 姿势下相对探索者根节点（Animator 所在的节点）的矩阵。用 Avatar 里记的骨架，和现在摆成什么姿势没有关系。
        /// </summary>
        Matrix4x4 BindToRoot(Transform bone)
        {
            if (bind == null)
            {
                bind = new Dictionary<string, SkeletonBone>();
                if (animator != null && animator.avatar != null)
                    foreach (var sb in animator.avatar.humanDescription.skeleton)
                        bind[sb.name] = sb;
            }
            var m = Matrix4x4.identity;
            var root = animator != null ? animator.transform : transform;
            for (var t = bone; t != null && t != root; t = t.parent)
                m = (bind.TryGetValue(t.name, out var sb)
                    ? Matrix4x4.TRS(sb.position, sb.rotation, sb.scale)
                    : Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale)) * m;
            return m;
        }

        void LateUpdate() => ApplyView(false);

        void ApplyView(bool force)
        {
            bool fp = visual != null && visual.FirstPerson;
            if (!force && fp == firstPerson) return;
            firstPerson = fp;
            var mode = fp ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            // 只投影子的那份：渲染层和身体完全一样（游戏把这份身体单放一层，自己的手电不给它投影）
            uint layers = fp && visual.Body != null ? visual.Body.renderingLayerMask : 0u;
            foreach (var b in bags) SetMode(b, mode, layers);
            SetMode(remains, mode, layers);
        }

        static void SetMode(GameObject go, ShadowCastingMode mode, uint layers)
        {
            if (go == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = mode;
                if (layers != 0u) r.renderingLayerMask = layers;
            }
        }
    }
}
