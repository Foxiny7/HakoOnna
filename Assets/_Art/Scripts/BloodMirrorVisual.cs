using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 血银镜的镜面（Docs/HakoOnna_Originality_Rework.md 7.6）：用一下，镜面上的血说明她离你多远。
    /// 远 = 镜面边上一圈血，中 = 一半是血，近 = 整面都是血。血从边上往里漫开，带往下淌的血痕；收回时从里往外退。
    /// <list type="bullet">
    /// <item>纯表现，不同步，不放声音。用镜子的那个客户端调 <see cref="Show"/>，过一会儿（时长由玩法定）调 <see cref="Clear"/>。</item>
    /// <item>镜面本身是旧锡镜：灰、发雾、有锈斑，干净的地方有一点冷光【建议】，黑里也看得出血。</item>
    /// <item>血是盖在镜面上 0.2 mm 的一层（子物体 MirrorBlood，Alpha Clip）：_Cutoff = 1 − 血量，用 MaterialPropertyBlock 调，
    ///   不改共享材质。</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BloodMirrorVisual : MonoBehaviour
    {
        /// <summary>她离用镜子的人多远（远近怎么算由玩法定，见 7.6）。</summary>
        public enum Range { None, Far, Mid, Near }

        // 每档盖住多少（贴图里的覆盖顺序 0..1）：远一圈、中一半、近整面
        static readonly float[] Levels = { 0f, .2f, .5f, 1.02f };
        static readonly int CutoffId = Shader.PropertyToID("_Cutoff");

        [Tooltip("盖在镜面上的血（子物体 MirrorBlood）")] [SerializeField] Renderer blood;
        [Tooltip("从没有血到整面要几秒")] [SerializeField] float seepSeconds = 1.6f;
        [Tooltip("从整面到退干净要几秒")] [SerializeField] float fadeSeconds = 2.5f;

        MaterialPropertyBlock block;
        float level, target;

        /// <summary>现在要显示的档。</summary>
        public Range Shown { get; private set; }

        /// <summary>血漫到这一档（比现在少就往回退）。</summary>
        public void Show(Range range)
        {
            Shown = range;
            target = Levels[(int)range];
        }

        /// <summary>血退干净。</summary>
        public void Clear() => Show(Range.None);

        /// <summary>直接变成这一档，不漫（编辑器里拍图用）。</summary>
        public void Snap(Range range)
        {
            Show(range);
            level = target;
            Apply();
        }

        void OnEnable() => Apply();

        void Update()
        {
            if (Mathf.Approximately(level, target)) return;
            float seconds = target > level ? seepSeconds : fadeSeconds;
            level = Mathf.MoveTowards(level, target, Levels[3] / Mathf.Max(.05f, seconds) * Time.deltaTime);
            Apply();
        }

        void Apply()
        {
            if (blood == null) return;
            bool on = level > .003f;
            if (blood.enabled != on) blood.enabled = on;
            if (!on) return;
            block ??= new MaterialPropertyBlock();
            blood.GetPropertyBlock(block);
            block.SetFloat(CutoffId, Mathf.Clamp01(1f - level));
            blood.SetPropertyBlock(block);
        }
    }
}
