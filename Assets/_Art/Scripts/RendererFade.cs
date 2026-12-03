using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Art
{
    /// <summary>
    /// 把一组渲染器整体淡出（URP Lit）：Alpha 小于 1 时换成各自复制出来的透明材质（照样写深度，免得看见衣服里层），
    /// 回到 1 时换回原来的共享材质。用完 Dispose（销毁复制出来的材质）。
    /// </summary>
    public sealed class RendererFade
    {
        readonly Renderer[] renderers;
        readonly bool[] shown;
        readonly Material[][] solid;
        Material[][] clear;
        float alpha = 1f;

        public RendererFade(Renderer[] renderers)
        {
            this.renderers = renderers;
            solid = new Material[renderers.Length][];
            shown = new bool[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                solid[i] = renderers[i].sharedMaterials;
                shown[i] = renderers[i].enabled;
            }
        }

        public float Alpha
        {
            get => alpha;
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Approximately(value, alpha)) return;
                alpha = value;
                Apply();
            }
        }

        void Apply()
        {
            if (alpha >= 1f)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == null) continue;
                    renderers[i].sharedMaterials = solid[i];
                    renderers[i].enabled = shown[i];
                }
                return;
            }
            if (clear == null)
            {
                clear = new Material[renderers.Length][];
                for (int i = 0; i < renderers.Length; i++)
                {
                    clear[i] = new Material[solid[i].Length];
                    for (int j = 0; j < clear[i].Length; j++)
                    {
                        if (solid[i][j] == null) continue;
                        var m = clear[i][j] = new Material(solid[i][j]);
                        if (!m.HasProperty("_BaseColor")) continue;
                        m.SetFloat("_Surface", 1f);
                        m.SetFloat("_Blend", 0f);
                        m.SetOverrideTag("RenderType", "Transparent");
                        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                        m.SetFloat("_ZWrite", 1f);
                        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        m.renderQueue = (int)RenderQueue.Transparent;
                    }
                }
            }
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].sharedMaterials = clear[i];
                renderers[i].enabled = shown[i] && alpha > .005f;
                foreach (var m in clear[i])
                {
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    var c = m.GetColor("_BaseColor");
                    c.a = alpha;
                    m.SetColor("_BaseColor", c);
                }
            }
        }

        public void Dispose()
        {
            if (clear == null) return;
            foreach (var set in clear)
                foreach (var m in set)
                    if (m != null) Object.Destroy(m);
            clear = null;
        }
    }
}
