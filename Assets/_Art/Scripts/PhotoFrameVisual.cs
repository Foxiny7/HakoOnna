using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 郁子的相框（Docs/HakoOnna_Originality_Rework.md 7.8，美术见 4.3 第五批）：照片平时是一张糊掉的旧照片；
    /// 用一下，照片慢慢显出她现在藏的那种容器（猎杀中是一个空墙角，没有容器），看完再慢慢糊回去。
    /// <list type="bullet">
    /// <item>纯表现，不同步，不放声音。用相框的那个客户端调 <see cref="Show"/>（容器名和 <see cref="HakoOnnaGhost.Kinds"/> 一样，
    ///   猎杀中用 <see cref="Hunt"/>），看完（7.8：举起来看 3 秒【占位】）调 <see cref="Clear"/>。
    ///   只有用的人看得到照片（7.8），所以只在他自己那一份上调，别人看到的一直是糊掉的那张。</item>
    /// <item>照片自己微微发光（照片的颜色 × 0.35，和 Blender 里一样），拿着它时手电收起来了，黑里也看得清。</item>
    /// <item>糊掉的那张是盖在照片上 0.1 mm 的一层（子物体 PhotoBlur，半透明，平时关着）：显出来 = 这层慢慢变透明，
    ///   糊回去 = 慢慢变不透明。换照片和透明度都用 MaterialPropertyBlock，不改共享材质。</item>
    /// <item>正在显示一张时换另一张：先糊回去，再显出新的那张。</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PhotoFrameVisual : MonoBehaviour
    {
        /// <summary>猎杀中的那张（空墙角），传给 <see cref="Show"/>。</summary>
        public const string Hunt = "Hunt";

        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("照片（模型里的 PhotoFace）")] [SerializeField] Renderer face;
        [Tooltip("盖在照片上的糊掉的那张（子物体 PhotoBlur）")] [SerializeField] Renderer blur;
        [Tooltip("平时：糊掉的旧照片（T_Photo_Idle）")] [SerializeField] Texture2D idle;
        [Tooltip("猎杀中：空墙角（T_Photo_Hunt）")] [SerializeField] Texture2D hunt;
        [Tooltip("8 种容器各一张（T_Photo_<种类>），顺序和 HakoOnnaGhost.Kinds 一样")] [SerializeField] Texture2D[] prints = new Texture2D[0];
        [Tooltip("从糊掉到看清要几秒")] [SerializeField] float developSeconds = .8f;
        [Tooltip("从看清到糊回去要几秒")] [SerializeField] float fadeSeconds = 3f;

        MaterialPropertyBlock faceBlock, blurBlock;
        Texture2D onFace, next;
        float clear, target;     // 0 = 糊掉，1 = 看清

        /// <summary>要显示的那张：容器名、<see cref="Hunt"/>，或者 null（糊掉的）。</summary>
        public string Shown { get; private set; }

        /// <summary>照片现在有多清楚：0 糊掉，1 看清。</summary>
        public float Clarity => clear;

        /// <summary>照片显出这种容器（名字同 <see cref="HakoOnnaGhost.Kinds"/>）；<see cref="Hunt"/> 是猎杀中的空墙角。
        /// 不认识的名字只报个警告，照片不变。</summary>
        public void Show(string kind)
        {
            var tex = PrintOf(kind);
            if (tex == null)
            {
                Debug.LogWarning($"[PhotoFrameVisual] 没有“{kind}”的照片", this);
                return;
            }
            Shown = kind;
            if (Current == tex)
            {
                next = null;
                target = 1f;
            }
            else if (clear <= 0f)
            {
                next = null;
                target = 1f;
                SetFace(tex);
            }
            else
            {
                next = tex;          // 先糊回去，再换上这张
                target = 0f;
            }
        }

        /// <summary>猎杀中：照片里只剩墙角。</summary>
        public void ShowHunt() => Show(Hunt);

        /// <summary>慢慢糊回去。</summary>
        public void Clear()
        {
            Shown = null;
            next = null;
            target = 0f;
        }

        /// <summary>直接变成这样，不慢慢变（编辑器里拍图用）：kind = null 是糊掉的那张；clarity 0 糊掉，1 看清。</summary>
        public void Snap(string kind, float clarity = 1f)
        {
            next = null;
            if (kind == null)
            {
                Shown = null;
                clear = target = 0f;
                SetFace(idle);
                return;
            }
            var tex = PrintOf(kind);
            if (tex == null) return;
            Shown = kind;
            clear = target = Mathf.Clamp01(clarity);
            SetFace(tex);
        }

        Texture2D Current => onFace != null ? onFace : idle;

        Texture2D PrintOf(string kind)
        {
            if (kind == Hunt) return hunt;
            int i = System.Array.IndexOf(HakoOnnaGhost.Kinds, kind);
            return i >= 0 && i < prints.Length ? prints[i] : null;
        }

        void OnEnable() => Apply();

        void Update()
        {
            if (clear != target)
            {
                float seconds = target > clear || next != null ? developSeconds : fadeSeconds;
                clear = Mathf.MoveTowards(clear, target, Time.deltaTime / Mathf.Max(.05f, seconds));
                Apply();
            }
            else if (next != null)       // 糊回去了：换上要显示的那张，再显出来
            {
                var tex = next;
                next = null;
                target = 1f;
                SetFace(tex);
            }
            else if (clear <= 0f && Current != idle) SetFace(idle);
        }

        /// <summary>照片换成这张（糊掉的那张就去掉 MaterialPropertyBlock，用材质里的）。</summary>
        void SetFace(Texture2D tex)
        {
            onFace = tex;
            if (face != null)
            {
                if (tex == null || tex == idle) face.SetPropertyBlock(null);
                else
                {
                    faceBlock ??= new MaterialPropertyBlock();
                    faceBlock.SetTexture(BaseMapId, tex);
                    faceBlock.SetTexture(EmissionMapId, tex);
                    face.SetPropertyBlock(faceBlock);
                }
            }
            Apply();
        }

        /// <summary>糊掉的那层：照片不是糊掉的那张时才开，透明度 = 1 − 清楚的程度。</summary>
        void Apply()
        {
            if (blur == null) return;
            float a = 1f - Mathf.SmoothStep(0f, 1f, clear);
            bool on = Current != idle && a > .003f;
            if (blur.enabled != on) blur.enabled = on;
            if (!on) return;
            blurBlock ??= new MaterialPropertyBlock();
            blurBlock.SetColor(BaseColorId, new Color(1f, 1f, 1f, a));
            blur.SetPropertyBlock(blurBlock);
        }
    }
}
