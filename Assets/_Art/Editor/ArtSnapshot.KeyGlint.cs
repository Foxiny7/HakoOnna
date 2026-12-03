using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 钥匙闪光的预览（2026-12-01；同一天改成钥匙上闪一个四角星）：把钥匙的地面模型放到真正的钥匙点上（前五种是大门钥匙，后三种是另一个会话做的三种钥匙），游戏里的光、雾、手电摆法（MoodX），
    /// 拍 5 种情况，每种是一整次闪的逐帧（30 帧/秒）：
    /// near 地上 2.5 m、table 台面上 2.2 m、mid 地上 6 m、far 地上 12 m（这四种开手电、光照在钥匙上），
    /// twinkle 地上 3 m、不开手电（近处的微闪，三成亮）；box 普通钥匙地上 2.5 m、room 房间钥匙台面上 2.2 m、garden 院子钥匙院子地上 6 m。
    /// 闪光直接摆到某一帧（KeyGlint.ShowFrame），不靠手电检测；钥匙点从 v14_keyspots.tsv 里挑（优先列出来的房间），
    /// 眼睛高 1.58 m，在离钥匙 d 米、站得住（脚下 1.58 m 有地、周围 0.3 m 没东西）、看得见钥匙的方向上找。
    /// 只拍不存场景。图在 Docs/screenshots/detail/glint_*.png，钥匙在画面里的位置写进 glint_shots.tsv，
    /// 再用 Tools~/glint_sheets.py 拼成 Docs/screenshots/glint/ 里的对比图和动图。
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.ArtSnapshot.ShootKeyGlint -quit
    /// </summary>
    public static partial class ArtSnapshot
    {
        const float GlintEye = 1.58f;
        const int GlintW = 1600, GlintH = 900;

        struct GlintCase
        {
            public string name, model;
            public float dist;
            public bool top, beam;
            public string[] zones;
            public GlintCase(string n, string m, float d, bool t, bool b, params string[] z) { name = n; model = m; dist = d; top = t; beam = b; zones = z; }
        }

        struct KeySpotRow { public string name, area, kind; public Vector3 pos; public float h, yaw; }

        public static void ShootKeyGlint()
        {
            EditorSceneManager.OpenScene(ShadowScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var mat = KeyGlintSetup.EnsureMaterial();
            var rows = ReadKeySpotRows(Path.Combine(OutDir, "v14_keyspots.tsv"));

            const string gate = "Item_GateKey";
            var cases = new[]
            {
                new GlintCase("near", gate, 2.5f, false, true, "Zashiki", "Ima", "Oku", "Tsugi", "Kura"),
                new GlintCase("table", gate, 2.2f, true, true, "Daidokoro", "Genkan", "Nando", "Ima", "Shinshitsu"),
                new GlintCase("mid", gate, 6f, false, true, "Rouka", "Engawa", "Daidokoro", "Zashiki", "Kura", "Washitsu2F"),
                new GlintCase("far", gate, 12f, false, true, "Engawa", "EngawaE", "Rouka", "Washitsu2F", "BackYard", "Forecourt"),
                new GlintCase("twinkle", gate, 3f, false, false, "Tsugi", "Zashiki", "Ima", "Oku"),
                // 另一个会话今天做好的三种钥匙（用户定了模型），各拍一种
                new GlintCase("box", "Item_BoxKey", 2.5f, false, true, "Ima", "Oku", "Kura", "Washitsu2F", "Kodomo"),
                new GlintCase("room", "Item_RoomKey", 2.2f, true, true, "Genkan", "Nando", "Shinshitsu", "Oku", "Tsugi"),
                new GlintCase("garden", "Item_GardenKey", 6f, false, true, "BackYard", "Forecourt", "MainGarden"),
            };

            // 先挑机位：看得见的网格都临时加碰撞体（第 31 层），这样没有碰撞体的墙、雨户也算挡着
            var views = new List<(GlintCase c, KeySpotRow row, Vector3 eye)>();
            var used = new HashSet<string>();
            var probes = AddGlintViewProbes();
            try
            {
                foreach (var c in cases)
                {
                    if (PickGlintView(rows, c, used, out var row, out var eye)) { views.Add((c, row, eye)); used.Add(row.name); }
                    else Debug.LogWarning($"[Hako Art] 钥匙闪光预览：{c.name} 找不到合适的钥匙点和站的位置，跳过");
                }
            }
            finally
            {
                foreach (var p in probes)
                    if (p != null) Object.DestroyImmediate(p);
                Physics.SyncTransforms();
            }

            var shots = new List<Shot>();
            var spawned = new List<GameObject>();
            var tsv = new StringBuilder("name\tcase\tframe\tt\tlevel\tpx\tpy\tdist\tspot\tmodel\n");
            var ci = CultureInfo.InvariantCulture;
            try
            {
                foreach (var (c, row, eye) in views)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Art/Resources/Items/{c.model}.prefab");
                    if (prefab == null)
                    {
                        Debug.LogWarning($"[Hako Art] 钥匙闪光预览：没有 Resources/Items/{c.model}.prefab，{c.name} 跳过");
                        continue;
                    }
                    var key = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    key.name = "GlintPreview_" + c.name;
                    key.transform.SetPositionAndRotation(row.pos, Quaternion.Euler(0f, row.yaw, 0f));
                    spawned.Add(key);
                    var glint = KeyGlintSetup.Attach(key, mat);
                    glint.ShowFrame(0f, 0f, 0f);
                    var centre = key.transform.TransformPoint(glint.Anchor);
                    float d = Vector3.Distance(eye, centre);
                    Debug.Log($"[Hako Art] 钥匙闪光预览：{c.name} = {c.model} 放在 {row.name}（{row.area}，{row.kind}），站在 {eye.x:F2},{eye.y:F2},{eye.z:F2}，离钥匙 {d:F1} m");

                    float level = c.beam ? 1f : KeyGlint.TwinkleLevel, size = c.beam ? 1f : KeyGlint.TwinkleSize;
                    int frames = Mathf.CeilToInt(KeyGlint.FlashSeconds * 30f) + 1;
                    for (int f = -1; f < frames; f++)
                    {
                        float t = f < 0 ? -1f : f / 30f;
                        float lv = f < 0 ? 0f : KeyGlint.Envelope(t) * level;
                        float sc = f < 0 ? 0f : KeyGlint.ScaleAt(t) * size;
                        float an = f < 0 ? 0f : KeyGlint.AngleAt(t);
                        string shotName = f < 0 ? $"glint_{c.name}_off" : $"glint_{c.name}_{f:00}";
                        bool beamOn = c.beam;
                        int frame = f;
                        var s = new Shot(shotName, Mode.MoodX, eye, centre, 75f) { raw = true };
                        var g = glint;
                        var at = centre;
                        float aim = d;
                        s.prepare = () =>
                        {
                            var camGo = GameObject.Find("ArtSnapshotCam");
                            var cam = camGo != null ? camGo.GetComponent<Camera>() : null;
                            var beam = camGo != null ? camGo.transform.Find("ArtSnapshotFlashlight") : null;
                            if (beam != null)
                            {
                                PlaceBeamLikeSource(camGo.transform, beam, GameBeamDrop, aim);
                                beam.GetComponent<Light>().enabled = beamOn;
                            }
                            g.ShowFrame(lv, sc, an);
                            if (cam != null)
                            {
                                cam.aspect = (float)GlintW / GlintH;
                                var vp = cam.WorldToViewportPoint(at);
                                tsv.Append(string.Join("\t", shotName, c.name, frame.ToString(ci), t.ToString("F3", ci), lv.ToString("F3", ci),
                                    (vp.x * GlintW).ToString("F1", ci), ((1f - vp.y) * GlintH).ToString("F1", ci), aim.ToString("F2", ci), row.name, c.model)).Append('\n');
                            }
                        };
                        s.restore = () =>
                        {
                            var camGo = GameObject.Find("ArtSnapshotCam");
                            var beam = camGo != null ? camGo.transform.Find("ArtSnapshotFlashlight") : null;
                            if (beam != null)
                            {
                                beam.localPosition = Vector3.zero;
                                beam.localRotation = Quaternion.identity;
                                beam.GetComponent<Light>().enabled = true;
                            }
                            g.ShowFrame(0f, 0f, 0f);
                        };
                        shots.Add(s);
                    }
                }
                foreach (var old in Directory.GetFiles(OutDir, "glint_*.png")) File.Delete(old);
                ShootList(shots, null, true);
                File.WriteAllText(Path.Combine(OutDir, "glint_shots.tsv"), tsv.ToString(), new UTF8Encoding(false));
            }
            finally
            {
                foreach (var go in spawned)
                    if (go != null) Object.DestroyImmediate(go);
            }
        }

        static List<KeySpotRow> ReadKeySpotRows(string file)
        {
            var list = new List<KeySpotRow>();
            if (!File.Exists(file)) throw new System.Exception($"[Hako Art] 钥匙闪光预览：没有 {file}（先拍一次 V1.4 的钥匙点）");
            var ci = CultureInfo.InvariantCulture;
            var lines = File.ReadAllLines(file);
            var head = new List<string>(lines[0].Split('\t'));
            int iName = head.IndexOf("name"), iArea = head.IndexOf("area"), iX = head.IndexOf("x"), iY = head.IndexOf("y"), iZ = head.IndexOf("z"),
                iH = head.IndexOf("h"), iYaw = head.IndexOf("yaw"), iKind = head.IndexOf("kind");
            for (int i = 1; i < lines.Length; i++)
            {
                var p = lines[i].Split('\t');
                if (p.Length < head.Count) continue;
                list.Add(new KeySpotRow
                {
                    name = p[iName], area = p[iArea], kind = p[iKind],
                    pos = new Vector3(float.Parse(p[iX], ci), float.Parse(p[iY], ci), float.Parse(p[iZ], ci)),
                    h = float.Parse(p[iH], ci), yaw = float.Parse(p[iYaw], ci),
                });
            }
            return list;
        }

        /// <summary>按房间的先后挑一个钥匙点，再在离它 dist 米的一圈上找一个站得住、看得见钥匙的眼睛位置。</summary>
        /// <summary>给场景里看得见的网格临时加 MeshCollider（第 31 层、DontSave），挑机位时“看不看得见”按画出来的东西算。透明的（玻璃）不加。</summary>
        static List<GameObject> AddGlintViewProbes()
        {
            var list = new List<GameObject>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.name == KeyGlint.StarName) continue;
                var m = r.sharedMaterial;
                if (m != null && m.renderQueue >= 3000) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3) continue;
                var go = new GameObject("_GlintProbe") { layer = 31, hideFlags = HideFlags.DontSave };
                go.transform.SetParent(r.transform, false);
                go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                list.Add(go);
            }
            Physics.SyncTransforms();
            Debug.Log($"[Hako Art] 钥匙闪光预览：挑机位时临时加了 {list.Count} 个网格碰撞体");
            return list;
        }

        static bool PickGlintView(List<KeySpotRow> rows, GlintCase c, HashSet<string> used, out KeySpotRow row, out Vector3 eye)
        {
            const int mask = Physics.DefaultRaycastLayers;
            const QueryTriggerInteraction ign = QueryTriggerInteraction.Ignore;
            foreach (var zone in c.zones)
                foreach (var r in rows)
                {
                    if (r.area != zone || (r.kind == "top") != c.top || used.Contains(r.name)) continue;
                    float floorY = r.pos.y - r.h;
                    var target = r.pos + Vector3.up * .03f;
                    for (int k = 0; k < 24; k++)
                    {
                        float yaw = r.yaw + 180f + k * 15f;
                        var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                        var e = new Vector3(r.pos.x, floorY + GlintEye, r.pos.z) + dir * c.dist;
                        if (Physics.CheckSphere(e, .3f, mask, ign)) continue;
                        if (!Physics.Raycast(e, Vector3.down, out var down, 2.2f, mask, ign) || Mathf.Abs(down.distance - GlintEye) > .12f) continue;
                        var to = target - e;
                        if (Physics.Raycast(e, to.normalized, to.magnitude - .08f, mask, ign)) continue;
                        // 手电的发光点（眼睛下方 45 cm）也要照得到
                        var low = e + Vector3.down * GameBeamDrop + to.normalized * .3f;
                        var toLow = target - low;
                        if (Physics.Raycast(low, toLow.normalized, toLow.magnitude - .08f, mask, ign)) continue;
                        row = r;
                        eye = e;
                        return true;
                    }
                }
            row = default;
            eye = default;
            return false;
        }
    }
}
