using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Multiplayer
{
    // The marks the brightness is set by (settings page, UI proposal 5.4): three dots on black, just in front of the
    // camera that is drawing (the menu's at the gate, the pawn's in a match). Being drawn by the camera they go through
    // the same exposure, tone mapping and brightness setting as the dark corners of the house. Set right, the left dot
    // is just gone, the middle one barely there and the right one plain.
    internal sealed class BrightnessChart : MonoBehaviour
    {
        // 【建议】 Linear values of the three dots before the camera's grading, read off the menu shots' probe pictures
        // (GameMenu.Shots) on 2026-11-30 with the grading of VP_Normal: at brightness 0 they come out at about 2, 7 and
        // 20 of 255 (green). The outer two are a little brighter here because the vignette takes about 17 % off them.
        // Measure again with the shots if the grading changes.
        private static readonly float[] Marks = { .006f, .0125f, .033f };
        private const float Spacing = .22f;   // of the picture's width
        private const float Size = .1f;       // of the picture's height

        private Camera view;
        private Transform board;
        private readonly Transform[] dots = new Transform[3];
        private Texture2D disc;
        private Material backMaterial;
        private readonly Material[] dotMaterials = new Material[3];

        internal static BrightnessChart Show()
        {
            var view = DrawingCamera();
            var shader = Shader.Find("UI/Default");
            if (!view || !shader) return null;
            var holder = new GameObject("BrightnessChart");
            var chart = holder.AddComponent<BrightnessChart>();
            chart.Build(view, shader);
            return chart;
        }

        // The camera that ends up on the screen: the enabled one drawn last.
        private static Camera DrawingCamera()
        {
            Camera best = null;
            foreach (var camera in Camera.allCameras)
                if (camera.targetTexture == null && (best == null || camera.depth >= best.depth))
                    best = camera;
            return best;
        }

        private void Build(Camera camera, Shader shader)
        {
            view = camera;
            transform.SetParent(view.transform, false);
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            backMaterial = Flat(shader, Color.black, 4000, null);
            board = Part("Black", quad, backMaterial);
            disc = Disc();
            for (int i = 0; i < dots.Length; i++)
            {
                dotMaterials[i] = Flat(shader, new Color(Marks[i], Marks[i], Marks[i]).gamma, 4001, disc);
                dots[i] = Part("Mark" + i, quad, dotMaterials[i]);
            }
            LateUpdate();
        }

        private static Material Flat(Shader shader, Color color, int queue, Texture texture)
        {
            var material = new Material(shader) { color = color, renderQueue = queue };
            if (texture) material.mainTexture = texture;
            // In front of everything: the chart sits just past the near plane anyway.
            material.SetFloat("unity_GUIZTestMode", (float)CompareFunction.Always);
            return material;
        }

        private Transform Part(string name, Mesh mesh, Material material)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(transform, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return part.transform;
        }

        private static Texture2D Disc()
        {
            const int Width = 64;
            var texture = new Texture2D(Width, Width, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "BrightnessMark" };
            var centre = (Width - 1) * .5f;
            for (int y = 0; y < Width; y++)
                for (int x = 0; x < Width; x++)
                {
                    float r = Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre)) / (Width * .5f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) * 24f)));
                }
            texture.Apply(false, true);
            return texture;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The menu shots (GameMenu.Shots) put other linear values on the three dots to read the grading off the pictures.
        internal void ShowLevels(float left, float middle, float right)
        {
            float[] levels = { left, middle, right };
            for (int i = 0; i < dotMaterials.Length; i++)
                if (dotMaterials[i]) dotMaterials[i].color = new Color(levels[i], levels[i], levels[i]).gamma;
        }
#endif

        private void LateUpdate()
        {
            if (!view) return;
            float distance = view.nearClipPlane + .01f;
            float height = 2f * distance * Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad);
            float width = height * view.aspect;
            transform.localPosition = Vector3.forward * distance;
            transform.localRotation = Quaternion.identity;
            board.localScale = new Vector3(width * 1.2f, height * 1.2f, 1f);
            for (int i = 0; i < dots.Length; i++)
            {
                dots[i].localPosition = new Vector3((i - 1) * Spacing * width, .02f * height, -.0001f);
                dots[i].localScale = new Vector3(Size * height, Size * height, 1f);
            }
        }

        private void OnDestroy()
        {
            if (disc) Destroy(disc);
            if (backMaterial) Destroy(backMaterial);
            foreach (var material in dotMaterials)
                if (material) Destroy(material);
        }
    }
}
