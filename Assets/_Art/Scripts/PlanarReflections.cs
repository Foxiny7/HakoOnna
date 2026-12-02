using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace HakoOnna.Art
{
    /// <summary>
    /// 镜子和水面的反射（2026-12-02，用户：镜子要能反光，水也要能反光而不是一团黑）。
    /// <list type="bullet">
    /// <item>场景里的镜子（材质 MD_MirrorOld）和水面（MD_WaterDark）都合在细节网格里，没有单独的物体。进场景时从网格里把
    ///   每一块平的镜面 / 水面找出来（<see cref="Surface"/>），材质换成 HakoOnna/PlanarMirror、HakoOnna/PlanarWater。</item>
    /// <item>每帧只给一面做真的反射：离镜头最近、朝着镜头、在视野里、没被墙挡住的那一面。用一台反射相机把场景沿这面翻过去
    ///   渲染到一张贴图上（平面反射），着色器按屏幕坐标取样。别的面显示暗色的玻璃 / 水色（一栋房子里同时看见两面镜子的机会很少）。</item>
    /// <item>没有镜面 / 水面在附近时不渲染，没有开销；有的时候多渲染一遍场景（镜子全分辨率，水面一半）。</item>
    /// <item>玩法那边要在反射里换东西（第一人称只画了手臂：镜子里要看得到整个人），订阅 <see cref="BeforeRender"/> /
    ///   <see cref="AfterRender"/>。</item>
    /// </list>
    /// 不用手动挂：场景加载后自己建（RuntimeInitializeOnLoad）。只是表现，规则不读它。
    /// </summary>
    [DefaultExecutionOrder(20000)]   // LateUpdate 在所有摆镜头的脚本之后
    public sealed class PlanarReflections : MonoBehaviour
    {
        public const string MirrorMaterial = "MD_MirrorOld", WaterMaterial = "MD_WaterDark";
        const string MirrorShader = "Shaders/HakoPlanarMirror", WaterShader = "Shaders/HakoPlanarWater";

        /// <summary>多远以内的镜子 / 水面做反射（米）；最后 2 m 淡出。</summary>
        public const float MirrorRange = 9f, WaterRange = 16f, FadeRange = 2f;
        /// <summary>比这小的面不做反射（平方米）：水渍、茶碗里的水。</summary>
        public const float MinMirrorArea = .02f, MinWaterArea = .012f;
        /// <summary>反射贴图：镜子和屏幕一样大（近看整个人的脸，半分辨率是糊的），水面一半（有水纹，看不出）。</summary>
        const int MaxTextureWidth = 1920;
        const float ClipOffset = .02f;

        /// <summary>反射相机要渲染了 / 渲染完了；参数是正在看的那台相机。</summary>
        public static event Action<Camera> BeforeRender, AfterRender;

        public sealed class Surface
        {
            public Transform owner;          // 镜面所在的物体（衣柜门上的镜子会跟着门动）
            public Vector3 localNormal, localCentre;
            public float radius, area;
            public bool water;
            public Vector3 Normal => owner.TransformDirection(localNormal).normalized;
            public Vector3 Centre => owner.TransformPoint(localCentre);
        }

        static readonly int TexId = Shader.PropertyToID("_HakoReflTex"), PlaneId = Shader.PropertyToID("_HakoReflPlane"),
            CentreId = Shader.PropertyToID("_HakoReflCentre"), FadeId = Shader.PropertyToID("_HakoReflFade");

        /// <summary>镜子把照上来的光反回去：手电（聚光灯）照到正在做反射的镜子时，在镜面上放一盏朝反射方向照的聚光灯。
        /// 亮度是原来的这么多（光走到镜子已经散开了一些）；照不到镜子就关掉。水面不做。</summary>
        public const float BounceShare = .3f;

        readonly List<Surface> surfaces = new List<Surface>();
        Light[] lamps = Array.Empty<Light>();
        float lampsListedAt = -10f;
        Light bounce;
        readonly Plane[] frustum = new Plane[6];
        Camera reflector;
        RenderTexture target;
        Surface active;

        public IReadOnlyList<Surface> Surfaces => surfaces;
        public Surface Active => active;
        public static PlanarReflections Current { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded += (scene, mode) => Scan(scene);
            for (int i = 0; i < SceneManager.sceneCount; i++) Scan(SceneManager.GetSceneAt(i));
        }

        static void Scan(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || Application.isBatchMode) return;
            var mirror = Resources.Load<Shader>(MirrorShader);
            var water = Resources.Load<Shader>(WaterShader);
            if (!mirror || !water) return;
            PlanarReflections host = null;
            var swapped = new Dictionary<Material, Material>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    bool changed = false;
                    for (int sub = 0; sub < materials.Length; sub++)
                    {
                        var material = materials[sub];
                        if (!material) continue;
                        bool isWater = material.name.StartsWith(WaterMaterial, StringComparison.Ordinal);
                        if (!isWater && !material.name.StartsWith(MirrorMaterial, StringComparison.Ordinal)) continue;
                        if (!host)
                        {
                            var holder = new GameObject("PlanarReflections");
                            SceneManager.MoveGameObjectToScene(holder, scene);
                            host = holder.AddComponent<PlanarReflections>();
                        }
                        host.Collect(renderer, sub, isWater);
                        if (!swapped.TryGetValue(material, out var replacement))
                        {
                            replacement = new Material(isWater ? water : mirror) { name = material.name + "_Planar" };
                            if (!isWater && material.HasProperty("_BaseMap"))
                            {
                                replacement.SetTexture("_BaseMap", material.GetTexture("_BaseMap"));
                                replacement.SetTextureScale("_BaseMap", material.GetTextureScale("_BaseMap"));
                            }
                            swapped[material] = replacement;
                        }
                        materials[sub] = replacement;
                        changed = true;
                    }
                    if (changed) renderer.sharedMaterials = materials;
                }
        }

        // ---- 从网格里找出平的面 ----

        struct Patch
        {
            public Vector3 normal, sum;   // 本地坐标；sum = 面积加权的中心
            public float d, area;
            public Bounds bounds;
        }

        void Collect(MeshRenderer renderer, int sub, bool water)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            var mesh = filter ? filter.sharedMesh : null;
            if (!mesh || !mesh.isReadable || sub >= mesh.subMeshCount) return;
            var vertices = mesh.vertices;
            var triangles = mesh.GetTriangles(sub);
            var owner = renderer.transform;
            var scale = owner.lossyScale;
            float areaScale = Mathf.Abs(scale.x * scale.y * scale.z) > 1e-6f
                ? Mathf.Pow(Mathf.Abs(scale.x * scale.y * scale.z), 2f / 3f) : 1f;
            var patches = new List<Patch>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                Vector3 a = vertices[triangles[t]], b = vertices[triangles[t + 1]], c = vertices[triangles[t + 2]];
                var cross = Vector3.Cross(b - a, c - a);
                float area = cross.magnitude * .5f;
                if (area < 1e-7f) continue;
                var normal = cross.normalized;
                float d = Vector3.Dot(normal, a);
                var centre = (a + b + c) / 3f;
                int found = -1;
                for (int p = 0; p < patches.Count && found < 0; p++)
                {
                    var patch = patches[p];
                    if (Vector3.Dot(patch.normal, normal) < .999f || Mathf.Abs(patch.d - d) > .004f) continue;
                    var reach = patch.bounds;
                    reach.Expand(.08f);
                    if (reach.Contains(a) || reach.Contains(b) || reach.Contains(c)) found = p;
                }
                if (found < 0)
                {
                    patches.Add(new Patch { normal = normal, d = d, area = area, sum = centre * area, bounds = new Bounds(a, Vector3.zero) });
                    found = patches.Count - 1;
                }
                else
                {
                    var patch = patches[found];
                    patch.area += area;
                    patch.sum += centre * area;
                    patches[found] = patch;
                }
                var grown = patches[found];
                grown.bounds.Encapsulate(a);
                grown.bounds.Encapsulate(b);
                grown.bounds.Encapsulate(c);
                patches[found] = grown;
            }
            foreach (var patch in patches)
            {
                float area = patch.area * areaScale;
                var worldNormal = owner.TransformDirection(patch.normal);
                if (water ? worldNormal.y < .9f || area < MinWaterArea : area < MinMirrorArea) continue;
                var centre = patch.sum / patch.area;
                surfaces.Add(new Surface
                {
                    owner = owner,
                    localNormal = patch.normal,
                    localCentre = centre,
                    radius = (owner.TransformPoint(patch.bounds.max) - owner.TransformPoint(patch.bounds.min)).magnitude * .5f + .05f,
                    area = area,
                    water = water,
                });
            }
        }

        // ---- 每帧 ----

        void OnEnable() => Current = this;

        void OnDisable()
        {
            if (Current == this) Current = null;
            Shader.SetGlobalVector(CentreId, Vector4.zero);
            Shader.SetGlobalFloat(FadeId, 0f);
            if (reflector) Destroy(reflector.gameObject);
            if (bounce) Destroy(bounce.gameObject);
            if (target) target.Release();
            target = null;
        }

        /// <summary>画到屏幕上的那台相机：开着的、不画到贴图上的游戏相机里 depth 最高的。</summary>
        Camera Viewer()
        {
            Camera best = null;
            foreach (var camera in Camera.allCameras)
            {
                if (camera == reflector || camera.targetTexture || camera.cameraType != CameraType.Game) continue;
                if (!best || camera.depth > best.depth) best = camera;
            }
            return best;
        }

        Surface Pick(Camera viewer, out float fade)
        {
            fade = 0f;
            GeometryUtility.CalculateFrustumPlanes(viewer, frustum);
            var eye = viewer.transform.position;
            Surface best = null;
            float bestDistance = float.MaxValue;
            foreach (var surface in surfaces)
            {
                if (!surface.owner || !surface.owner.gameObject.activeInHierarchy) continue;
                Vector3 centre = surface.Centre, normal = surface.Normal;
                float range = surface.water ? WaterRange : MirrorRange;
                float distance = Mathf.Max(0f, Vector3.Distance(eye, centre) - surface.radius);
                if (distance > range || distance >= bestDistance) continue;
                if (Vector3.Dot(normal, eye - centre) < ClipOffset * 2f) continue;                       // 在背面
                if (!GeometryUtility.TestPlanesAABB(frustum, new Bounds(centre, Vector3.one * surface.radius * 2f))) continue;
                if (!Seen(eye, centre, normal)) continue;
                best = surface;
                bestDistance = distance;
                fade = Mathf.Clamp01((range - distance) / FadeRange);
            }
            return best;
        }

        /// <summary>镜头到这面中间有没有被墙挡住（面自己那件家具的挡块不算）。</summary>
        static bool Seen(Vector3 eye, Vector3 centre, Vector3 normal)
        {
            var point = centre + normal * .06f;
            var to = point - eye;
            float far = to.magnitude;
            if (far < .3f) return true;
            // 留 0.2 m：镜子自己的挡块在这段里。再长的话，隔着薄墙从背面也会算“看得见”。
            return !Physics.Raycast(eye, to / far, far - .2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        void LateUpdate()
        {
            var viewer = Viewer();
            active = viewer && surfaces.Count > 0 ? Pick(viewer, out float fade) : null;
            if (active == null)
            {
                Shader.SetGlobalVector(CentreId, Vector4.zero);
                Shader.SetGlobalFloat(FadeId, 0f);
                if (bounce) bounce.enabled = false;
                return;
            }
            Vector3 normal = active.Normal, centre = active.Centre;
            Bounce(active, centre, normal);
            Render(viewer, centre, normal, active.water ? .5f : 1f);
            Shader.SetGlobalTexture(TexId, target);
            Shader.SetGlobalVector(PlaneId, new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, centre)));
            Shader.SetGlobalVector(CentreId, new Vector4(centre.x, centre.y, centre.z, active.radius));
            Shader.SetGlobalFloat(FadeId, Mathf.Clamp01((float)((active.water ? WaterRange : MirrorRange) -
                Mathf.Max(0f, Vector3.Distance(viewer.transform.position, centre) - active.radius)) / FadeRange));
        }

        /// <summary>照在这面镜子上最亮的那盏聚光灯，沿反射方向从镜面照回房间里。</summary>
        void Bounce(Surface surface, Vector3 centre, Vector3 normal)
        {
            if (surface.water)
            {
                if (bounce) bounce.enabled = false;
                return;
            }
            if (Time.unscaledTime - lampsListedAt > .5f)
            {
                lampsListedAt = Time.unscaledTime;
                lamps = FindObjectsByType<Light>(FindObjectsSortMode.None);
            }
            Light best = null;
            float bestPower = 0f;
            foreach (var lamp in lamps)
            {
                if (!lamp || lamp == bounce || !lamp.isActiveAndEnabled || lamp.type != LightType.Spot || lamp.intensity <= 0f) continue;
                Vector3 origin = lamp.transform.position, along = lamp.transform.forward;
                float facing = -Vector3.Dot(along, normal), height = Vector3.Dot(origin - centre, normal);
                if (facing < .05f || height <= .02f) continue;
                float reach = height / facing;
                if (reach > lamp.range) continue;
                float miss = Vector3.Distance(origin + along * reach, centre);
                float spread = reach * Mathf.Tan(lamp.spotAngle * .5f * Mathf.Deg2Rad);
                if (miss > surface.radius + spread * .7f) continue;
                float power = lamp.intensity / (1f + reach * reach) * Mathf.Clamp01(1f - (miss - surface.radius) / Mathf.Max(.05f, spread));
                if (power <= bestPower) continue;
                bestPower = power;
                best = lamp;
            }
            if (!best)
            {
                if (bounce) bounce.enabled = false;
                return;
            }
            if (!bounce)
            {
                bounce = new GameObject("MirrorBounceLight") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Light>();
                bounce.type = LightType.Spot;
                bounce.shadows = LightShadows.Soft;
            }
            var incoming = (centre - best.transform.position).normalized;
            float covered = Mathf.InverseLerp(best.spotAngle * .5f, best.innerSpotAngle * .5f, Vector3.Angle(best.transform.forward, incoming));
            bounce.transform.SetPositionAndRotation(centre + normal * .04f, Quaternion.LookRotation(Vector3.Reflect(incoming, normal)));
            bounce.color = best.color * new Color(.86f, .9f, .88f);
            bounce.range = best.range;
            bounce.spotAngle = Mathf.Min(100f, best.spotAngle * 1.15f);
            bounce.innerSpotAngle = bounce.spotAngle * .6f;
            bounce.intensity = best.intensity * BounceShare * Mathf.Clamp01(covered + .25f);
            bounce.enabled = bounce.intensity > .05f;
        }

        void Render(Camera viewer, Vector3 centre, Vector3 normal, float scale)
        {
            int width = Mathf.Min(MaxTextureWidth, Mathf.Max(256, Mathf.RoundToInt(viewer.pixelWidth * scale)));
            int height = Mathf.Max(144, Mathf.RoundToInt(width * (float)viewer.pixelHeight / Mathf.Max(1, viewer.pixelWidth)));
            if (!target || target.width != width || target.height != height)
            {
                if (target) target.Release();
                target = new RenderTexture(width, height, 24, RenderTextureFormat.DefaultHDR)
                {
                    name = "HakoPlanarReflection", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                };
            }
            if (!reflector)
            {
                var holder = new GameObject("PlanarReflectionCamera") { hideFlags = HideFlags.HideAndDontSave };
                reflector = holder.AddComponent<Camera>();
                reflector.enabled = false;
            }
            reflector.CopyFrom(viewer);
            reflector.enabled = false;
            reflector.targetTexture = target;
            reflector.rect = new Rect(0, 0, 1, 1);
            reflector.depth = viewer.depth - 10f;
            reflector.useOcclusionCulling = false;

            // 把世界沿这面翻过去看；面后面的东西用斜的近裁面裁掉。投影再左右翻一次，三角形的正反面就和平常一样
            // （不用改剔除方向），着色器取样时把 u 翻回来。
            float d = -Vector3.Dot(normal, centre);
            var reflection = Reflection(new Vector4(normal.x, normal.y, normal.z, d));
            reflector.transform.SetPositionAndRotation(reflection.MultiplyPoint(viewer.transform.position), viewer.transform.rotation);
            reflector.worldToCameraMatrix = viewer.worldToCameraMatrix * reflection;
            reflector.projectionMatrix = viewer.projectionMatrix;
            var view = reflector.worldToCameraMatrix;
            Vector3 point = view.MultiplyPoint(centre + normal * ClipOffset), across = view.MultiplyVector(normal).normalized;
            var oblique = reflector.CalculateObliqueMatrix(new Vector4(across.x, across.y, across.z, -Vector3.Dot(point, across)));
            reflector.projectionMatrix = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f)) * oblique;
            reflector.cullingMatrix = reflector.projectionMatrix * reflector.worldToCameraMatrix;

            var request = new RenderPipeline.StandardRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(reflector, request)) return;
            // 反射里不取反射（这面在裁面后面，别的面显示暗色）。
            Shader.SetGlobalVector(CentreId, Vector4.zero);
            BeforeRender?.Invoke(viewer);
            try { RenderPipeline.SubmitRenderRequest(reflector, request); }
            finally { AfterRender?.Invoke(viewer); }
        }

        static Matrix4x4 Reflection(Vector4 plane)
        {
            var m = Matrix4x4.identity;
            m.m00 = 1f - 2f * plane.x * plane.x;
            m.m01 = -2f * plane.x * plane.y;
            m.m02 = -2f * plane.x * plane.z;
            m.m03 = -2f * plane.w * plane.x;
            m.m10 = -2f * plane.y * plane.x;
            m.m11 = 1f - 2f * plane.y * plane.y;
            m.m12 = -2f * plane.y * plane.z;
            m.m13 = -2f * plane.w * plane.y;
            m.m20 = -2f * plane.z * plane.x;
            m.m21 = -2f * plane.z * plane.y;
            m.m22 = 1f - 2f * plane.z * plane.z;
            m.m23 = -2f * plane.w * plane.z;
            return m;
        }
    }
}
