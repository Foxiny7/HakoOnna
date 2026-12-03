using System.Collections.Generic;
using HakoOnna.Localization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HakoOnna.Multiplayer
{
    // Instantiated only for the owning hider's viewport.
    internal sealed class GhostSight
    {
        private readonly LocalSession session;
        private readonly Camera camera;
        private readonly List<Renderer> hidden = new();
        private readonly Material reachable, exit, otherRoom, selected, self;
        private readonly bool[] highlighted;
        private readonly Light nightLight;
        private readonly bool fog = RenderSettings.fog;
        private readonly AmbientMode ambientMode = RenderSettings.ambientMode;
        private readonly Color ambient = RenderSettings.ambientLight;
        private readonly SphericalHarmonicsL2 probe = RenderSettings.ambientProbe;
        private readonly List<GameObject> overlays = new();
        private readonly Texture2D peripheral;
        private readonly Renderer body;
        private readonly Material skin;
        private readonly Bounds[] boxes;

        internal GhostSight(Camera camera, Transform avatar, LocalSession session)
        {
            this.camera = camera;
            this.session = session;
            boxes = System.Array.ConvertAll(session.Containers, c => c.GetComponentInChildren<Collider>().bounds);
            highlighted = new bool[boxes.Length];
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.66f, .92f, .84f);
            var nightProbe = new SphericalHarmonicsL2();
            nightProbe.AddAmbientLight(RenderSettings.ambientLight);
            RenderSettings.ambientProbe = nightProbe;
            nightLight = new GameObject("Night vision light").AddComponent<Light>();
            nightLight.transform.SetParent(camera.transform, false);
            nightLight.type = LightType.Point;
            nightLight.color = new Color(.67f, 1f, .86f);
            nightLight.range = 20;
            nightLight.intensity = 5;
            var shader = Resources.Load<Shader>("GhostSilhouette");
            reachable = Make(new Color(1f,.88f,.015f,.85f), 3110);
            exit = Make(new Color(.30f,.59f,1f,.90f), 3110);
            otherRoom = Make(new Color(.06f,1f,.15f,.90f), 3110);
            selected = Make(new Color(1f,.015f,.025f,1f), 3120);
            self = Make(new Color(1f,.08f,.16f,.91f), 3090);
            foreach (var mat in new[] { reachable, exit, otherRoom, selected })
            {
                mat.SetFloat("_DepthTest", (float)CompareFunction.Always);
                mat.SetFloat("_Solid", mat == selected ? .90f : .70f);
            }
            self.SetFloat("_Solid", .9f);
            peripheral = new Texture2D(128, 80, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[128 * 80];
            for (int y = 0; y < 80; y++)
                for (int x = 0; x < 128; x++)
                {
                    float u = (x / 127f - .5f) * 2, v = (y / 79f - .5f) * 2;
                    float edge = Mathf.Clamp01((u*u + .82f*v*v - .62f) / .95f);
                    float vein = Mathf.PerlinNoise(u * 5 + v * 2, v * 10 + 12);
                    pixels[y * 128 + x] = new Color(.07f + .19f*vein, .23f, .26f + .12f*vein,
                        edge * edge * (.28f + .36f*vein));
                }
            peripheral.SetPixels(pixels);
            peripheral.Apply(false, true);
            body = avatar.GetComponent<Renderer>();
            skin = body.sharedMaterial;
            body.sharedMaterial = self;

            Material Make(Color color, int queue)
            {
                var mat = new Material(shader) { renderQueue = queue };
                mat.SetColor("_Tint", color);
                return mat;
            }
        }

        internal void DrawPeriphery()
        {
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), peripheral);
        }

        // A reachable box behind the camera still has a directional edge marker.
        private bool EdgeMarker(int id, out Vector2 pixel)
        {
            Vector3 projected = camera.WorldToViewportPoint(boxes[id].center);
            var dir = new Vector2(projected.x - .5f, projected.y - .5f);
            if (projected.z > 0 && Mathf.Abs(dir.x) < .46f && Mathf.Abs(dir.y) < .43f)
            {
                pixel = default;
                return false;
            }
            if (projected.z < 0) dir = -dir;
            if (dir.sqrMagnitude < .00001f) dir = Vector2.down;
            float scale = Mathf.Min(.46f / Mathf.Max(.0001f, Mathf.Abs(dir.x)),
                .43f / Mathf.Max(.0001f, Mathf.Abs(dir.y)));
            pixel = Vector2.Scale(Vector2.one * .5f + dir * scale, new Vector2(Screen.width, Screen.height));
            return true;
        }

        private Material TargetMaterial(int current, int id, int choice)
        {
            if (id == choice) return selected;
            return session.Routes.TransferKind(current, id) switch { 0 => reachable, 1 => otherRoom, _ => exit };
        }

        internal void DrawMarkers(int current, int choice)
        {
            for (int i = 0; i < boxes.Length; i++)
            {
                if (!highlighted[i] || !EdgeMarker(i, out var pixel)) continue;
                var tint = TargetMaterial(current, i, choice).GetColor("_Tint");
                tint.a = Mathf.Max(tint.a, .85f);
                var metres = Mathf.RoundToInt(Vector3.Distance(boxes[current].center, boxes[i].center));
                var text = GameText.Get("hider.marker", UiText.Room(session.Routes, session.Routes.RoomOf(i)), metres);
                // As wide as its text (the English room names run long), on a dark strip with a line in the box's colour.
                float width = HudSkin.Size(text, 18f).x + HudSkin.Px(28), height = HudSkin.Px(32);
                var rect = new Rect(Mathf.Clamp(pixel.x - width / 2, 0, Screen.width - width), Screen.height - pixel.y - height / 2, width, height);
                HudSkin.Bar(rect, HudSkin.Faded(HudSkin.Ink, .6f));
                HudSkin.Text(rect, text, 18f, tint);
                HudSkin.Bar(new Rect(rect.x, rect.yMax - HudSkin.Px(2), rect.width, HudSkin.Px(2)), tint);
            }
        }

        internal void Show(int current, int target = -1, int room = -1)
        {
            Restore();

            if (room < 0) foreach (var renderer in session.Containers[current].transform.parent.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.forceRenderingOff) continue;
                renderer.forceRenderingOff = true;
                hidden.Add(renderer);
            }
            System.Array.Clear(highlighted, 0, highlighted.Length);
            for (int i = 0; i < boxes.Length; i++)
            {
                if ((room >= 0 && session.Routes.RoomOf(i) != room) || !session.Routes.CanTransfer(current, i)) continue;
                var material = TargetMaterial(current, i, target);
                foreach (var r in session.Containers[i].GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.enabled || r.forceRenderingOff || !r.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                    var overlay = new GameObject("Transfer highlight");
                    overlay.transform.SetParent(r.transform, false);
                    overlay.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    var renderer = overlay.AddComponent<MeshRenderer>();
                    var tints = new Material[filter.sharedMesh.subMeshCount];
                    System.Array.Fill(tints, material);
                    renderer.sharedMaterials = tints;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.allowOcclusionWhenDynamic = false;
                    overlays.Add(overlay);
                    overlayTargets.Add((renderer, i));
                    highlighted[i] = true;
                }
            }
        }

        internal int Pick(Vector2 pointer)
        {
            var ray = camera.ScreenPointToRay(pointer);
            float closest = float.PositiveInfinity;
            int target = -1;
            for (int i = 0; i < boxes.Length; i++)
            {
                if (!highlighted[i] || !boxes[i].IntersectRay(ray, out float depth) || depth >= closest) continue;
                closest = depth;
                target = i;
            }
            return target;
        }

        private readonly List<(MeshRenderer renderer, int box)> overlayTargets = new();

        internal void Aim(int current, int previous, int target)
        {
            foreach (var (renderer, box) in overlayTargets)
            {
                if (box != previous && box != target) continue;
                var materials = renderer.sharedMaterials;
                System.Array.Fill(materials, TargetMaterial(current, box, target));
                renderer.sharedMaterials = materials;
            }
        }

        private void Restore()
        {
            foreach (var renderer in hidden) if (renderer) renderer.forceRenderingOff = false;
            hidden.Clear();
            foreach (var overlay in overlays)
            {
                overlay.SetActive(false);
                Object.Destroy(overlay);
            }
            overlays.Clear();
            overlayTargets.Clear();
        }

        internal void Dispose()
        {
            Restore();
            if (body) body.sharedMaterial = skin;
            RenderSettings.fog = fog;
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientLight = ambient;
            RenderSettings.ambientProbe = probe;
            Object.Destroy(nightLight.gameObject);
            Object.Destroy(peripheral);
            foreach (var m in new[] { reachable, exit, otherRoom, selected, self }) Object.Destroy(m);
        }
    }
}
