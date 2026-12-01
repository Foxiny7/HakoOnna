using System;
using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 控制器 Hands 层每个片段里胯（骨盆）的朝向：整段全身播（状态勾的 Mirror 也算上）时在模型根节点的坐标里，按时间均匀采样。
    /// 编辑器生成（ExplorerAnimSetup.Hands.cs，Resources/Items/ExplorerHandsTracks.asset），不要手改。
    /// <para>
    /// Hands 层只管上半身，胯来自底下站、走、蹲那层；可喝、推、挥这些片段做的时候整个人是转着身、弯着腰的。
    /// 边走边用时 ExplorerHands 拿这里的朝向把上半身拧过去（第三人称），不然胳膊会冲着旁边。
    /// 站着不动时腿也播片段（HandsLegs 层），胯本来就对，不用拧。
    /// </para>
    /// <para>朝向用关节的位置算（<see cref="Frame(Vector3, Vector3, Vector3, Vector3)"/>）：两条大腿根的连线是“右”，胯到脊柱是“上”。
    /// 和骨头自己的轴无关，五个人通用。</para>
    /// </summary>
    public sealed class ExplorerHandsTracks : ScriptableObject
    {
        /// <summary>Resources 里的路径。</summary>
        public const string ResourcePath = "Items/ExplorerHandsTracks";

        [Serializable]
        public sealed class Track
        {
            public HandsClip clip;
            public bool loop;
            [Tooltip("胯的朝向（模型根节点的坐标里，用 Frame 算的），从片段开头到末尾均匀采样")]
            public Quaternion[] hips = Array.Empty<Quaternion>();

            /// <summary>片段里 t 处（0–1，和 AnimatorStateInfo.normalizedTime 一样；循环的取小数部分）胯的朝向。</summary>
            public Quaternion At(float t)
            {
                int n = hips.Length;
                if (n == 0) return Quaternion.identity;
                if (n == 1) return hips[0];
                t = loop ? t - Mathf.Floor(t) : Mathf.Clamp01(t);
                float f = t * (n - 1);
                int i = Mathf.Min((int)f, n - 2);
                return Quaternion.Slerp(hips[i], hips[i + 1], f - i);
            }
        }

        public Track[] tracks = Array.Empty<Track>();

        /// <summary>这个片段的；没有时 null。</summary>
        public Track Find(HandsClip clip)
        {
            if (clip == HandsClip.None) return null;
            foreach (var t in tracks)
                if (t != null && t.clip == clip) return t;
            return null;
        }

        /// <summary>胯的朝向（世界坐标）：+X 从左大腿根到右大腿根，+Y 从胯往脊柱（和 +X 垂直），+Z 朝前。</summary>
        public static Quaternion Frame(Vector3 hips, Vector3 spine, Vector3 leftLeg, Vector3 rightLeg)
        {
            var right = rightLeg - leftLeg;
            var up = Vector3.ProjectOnPlane(spine - hips, right);
            if (right.sqrMagnitude < 1e-10f || up.sqrMagnitude < 1e-10f) return Quaternion.identity;
            return Quaternion.LookRotation(Vector3.Cross(right, up), up);
        }

        /// <summary>这个 Humanoid Animator 现在胯的朝向（世界坐标）；缺骨头时 false。</summary>
        public static bool Frame(Animator a, out Quaternion frame)
        {
            frame = Quaternion.identity;
            if (a == null || !a.isHuman) return false;
            Transform hips = a.GetBoneTransform(HumanBodyBones.Hips), spine = a.GetBoneTransform(HumanBodyBones.Spine),
                left = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg), right = a.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (hips == null || spine == null || left == null || right == null) return false;
            frame = Frame(hips.position, spine.position, left.position, right.position);
            return true;
        }

        static ExplorerHandsTracks cached;

        /// <summary>从 Resources 读；没有时 null。</summary>
        public static ExplorerHandsTracks Load()
        {
            if (cached == null) cached = Resources.Load<ExplorerHandsTracks>(ResourcePath);
            return cached;
        }
    }
}
