using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 美穗在主菜单和大厅里拿着的胶片相机，带一个闪光灯（用户 2026-11-30“都按推荐”：找 CC0 的老相机，再加个小闪光灯；只在菜单里用）。
    /// 模型 Poly Haven “Camera 01”（CC0）→ Tools~/camera_build.py → Models/Menu/Camera_Film.fbx；
    /// 预制体 Resources/Menu/Camera_Film（FilmCameraSetup 建）。纯表现，不同步。
    /// <list type="bullet">
    /// <item><c>FilmCameraVisual.Spawn(parent)</c>：生成一台，挂在 parent 下。</item>
    /// <item><c>Flash()</c>：闪光灯闪一下（窗口亮、一盏聚光灯顺着镜头打出去，约 0.2 秒）。</item>
    /// <item><see cref="Eyepiece"/> 取景器（眼睛贴着它）、<see cref="LeftGrip"/> / <see cref="RightGrip"/> 机身左右两端（两只手握的地方）、
    ///   <see cref="Lens"/> 镜头前端。</item>
    /// </list>
    /// 本地坐标：+Z 是镜头朝向，+Y 朝上，+X 是拿相机的人的右手边；原点在机身中间。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FilmCameraVisual : MonoBehaviour
    {
        public const string ResourcePath = "Menu/Camera_Film";
        const float LitTime = .07f, FadeTime = .14f;

        [Tooltip("相机（材质槽里有闪光灯窗口）")] [SerializeField] Renderer body;
        [SerializeField] int windowSlot = -1;
        [SerializeField] Material windowOff, windowOn;
        [Tooltip("闪光：一盏聚光灯，平时关着")] [SerializeField] Light flash;
        [SerializeField] float flashIntensity = 45f;
        [SerializeField] Transform eyepiece, leftGrip, rightGrip, lens;

        float clock = -1f;
        bool windowLit;

        public Transform Eyepiece => eyepiece;
        public Transform LeftGrip => leftGrip;
        public Transform RightGrip => rightGrip;
        public Transform Lens => lens;
        public Light FlashLight => flash;
        /// <summary>正在闪（灯还没灭完）。</summary>
        public bool Flashing => clock >= 0f;

        /// <summary>生成一台相机，挂在 parent 下（位置 0、不旋转）。没有预制体时返回 null。</summary>
        public static FilmCameraVisual Spawn(Transform parent)
        {
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null) return null;
            var go = Instantiate(prefab, parent, false);
            go.name = prefab.name;
            return go.GetComponent<FilmCameraVisual>();
        }

        /// <summary>闪一下：窗口亮 0.07 秒，灯在 0.14 秒里暗下去。正在闪时再叫就从头来。</summary>
        public void Flash()
        {
            clock = 0f;
            Window(true);
            if (flash != null)
            {
                flash.intensity = flashIntensity;
                flash.enabled = true;
            }
        }

        void Update()
        {
            if (clock < 0f) return;
            clock += Time.deltaTime;
            if (clock >= LitTime) Window(false);
            float k = 1f - Mathf.Clamp01((clock - LitTime) / FadeTime);
            if (flash != null)
            {
                flash.intensity = flashIntensity * k;
                flash.enabled = k > 0f;
            }
            if (k <= 0f) clock = -1f;
        }

        void OnDisable()
        {
            clock = -1f;
            Window(false);
            if (flash != null) flash.enabled = false;
        }

        void Window(bool on)
        {
            if (windowLit == on || body == null || windowSlot < 0) return;
            windowLit = on;
            var mats = body.sharedMaterials;
            if (windowSlot >= mats.Length) return;
            mats[windowSlot] = on ? windowOn : windowOff;
            body.sharedMaterials = mats;
        }

#if UNITY_EDITOR
        /// <summary>FilmCameraSetup 搭预制体时填进来。</summary>
        public void EditorSetup(Renderer bodyRenderer, int slot, Material dark, Material lit, Light lamp, float intensity,
            Transform eye, Transform left, Transform right, Transform front)
        {
            body = bodyRenderer;
            windowSlot = slot;
            windowOff = dark;
            windowOn = lit;
            flash = lamp;
            flashIntensity = intensity;
            eyepiece = eye;
            leftGrip = left;
            rightGrip = right;
            lens = front;
        }
#endif
    }
}
