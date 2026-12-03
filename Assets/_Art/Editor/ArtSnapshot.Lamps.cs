using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 廊灯审图（2026-11-29，<see cref="OilLampVisual"/>）：阴影检查（ArtSnapshot.Shadows.cs）多三种机位和几个键。
    /// <list type="bullet">
    /// <item>机位 lamp_NN_房间：离灯约 2.5 m，看灯和灯下的地；lampc_NN_房间：站在点灯的地方看灯芯；
    ///   lampo_rouka / lampo_engawa：顺着走廊看，近处一盏、远处的在雾里。</item>
    /// <item>键 lamps=all / none / 0,1,5（这几盏点着；不写 = 都灭，和开局一样）、lampTier（阴影图档 0 低 1 中 2 高）、
    ///   lampRange（照多远）、lampPeak（亮度）、lampShadow（0 = 不投影，只为比较计时）、
    ///   lampOut（光源离灯身中线往屋里挪多少米）、flame / glassGlow（火苗、点着的玻璃罩的颜色 r:g:b）、
    ///   lampBudget（0 = 不限名额、不按距离关灯；N = 最近 N 盏；不写 = 和游戏一样，每个机位只有最近的 <see cref="OilLampVisual.LightBudget"/> 盏照亮周围）、
    ///   lampSoft（软阴影采样档：0 = 跟项目设置（高），1 低，2 中，3 高；不写 = 灯上存的低档）。</item>
    /// <item>only 支持结尾的 *：only=lamp_* 只拍廊灯的机位，only=lamp_*,lampo_* 再加走廊。</item>
    /// </list>
    /// </summary>
    public static partial class ArtSnapshot
    {
        static OilLampVisual[] lampsNow;
        static int lampBudgetNow = OilLampVisual.LightBudget;
        static float lampCullNow = OilLampVisual.CullDistance;

        /// <summary>镜头摆好以后调：和游戏里一样挑出照亮周围的几盏灯（审图没有 Update）。</summary>
        static void ApplyLampBudget(Vector3 viewer)
        {
            if (lampsNow != null && lampsNow.Length > 0) OilLampVisual.Budget(viewer, lampsNow, true, lampBudgetNow, lampCullNow);
        }

        static void SetColorTemp(string matPath, string prop, string rgb, List<System.Action> undo)
        {
            var m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (m == null) { Debug.LogWarning($"[Hako Art] 廊灯审图：找不到 {matPath}"); return; }
            var old = m.GetColor(prop);
            var v = V3(rgb);
            m.SetColor(prop, new Color(v.x, v.y, v.z, old.a));
            undo.Add(() => m.SetColor(prop, old));
        }

        static OilLampVisual[] SceneLamps()
        {
            var lamps = Object.FindObjectsByType<OilLampVisual>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            System.Array.Sort(lamps, (a, b) => a.Id.CompareTo(b.Id));
            return lamps;
        }

        static IEnumerable<ShadowView> LampViews()
        {
            const int mask = Physics.DefaultRaycastLayers;
            foreach (var l in SceneLamps())
            {
                var t = l.transform;
                string tag = $"{l.Id:00}_{l.RoomId.ToLowerInvariant()}";
                var wick = l.Wick != null ? l.Wick.position : t.position + Vector3.down * .27f;
                var ip = l.InteractPoint;
                float floor = ip != null ? ip.position.y : t.position.y - 1.95f;
                var n = t.forward;
                n.y = 0f;
                n.Normalize();
                var a = Vector3.Cross(Vector3.up, n);
                var foot = new Vector3(t.position.x, floor, t.position.z);
                var low = foot + n * .7f + Vector3.up * .6f;
                // 先试顺着墙往两边退，再试屋子中间
                Vector3? eye = null;
                foreach (var off in new[] { n * 1.4f + a * 2.1f, n * 1.4f - a * 2.1f, n * 2.4f + a * 1.1f, n * 2.4f - a * 1.1f, n * 2.2f, n * 1.2f + a * 1.4f, n * 1.2f - a * 1.4f })
                {
                    var c = foot + off + Vector3.up * 1.58f;
                    if (Physics.CheckSphere(c, .25f, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Linecast(c, wick, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Linecast(c, low, mask, QueryTriggerInteraction.Ignore)) continue;
                    eye = c;
                    break;
                }
                if (eye != null) yield return new ShadowView("lamp_" + tag, eye.Value, Vector3.Lerp(low, wick, .55f));
                else Debug.LogWarning($"[Hako Art] 廊灯审图：{l.name} 附近找不到站的地方");
                if (ip != null) yield return new ShadowView("lampc_" + tag, ip.position + Vector3.up * 1.58f, wick);
            }
            yield return new ShadowView("lampo_rouka", new Vector3(11.9f, .55f + 1.58f, 18.65f), new Vector3(30f, .55f + 1.1f, 18.65f));
            yield return new ShadowView("lampo_engawa", new Vector3(11.9f, .55f + 1.58f, 1.5f), new Vector3(30f, .55f + 1.1f, 1.3f));
        }

        static bool OnlyMatch(string[] only, string name)
        {
            if (only == null) return true;
            foreach (var o in only)
                if (o == name || (o.EndsWith("*") && name.StartsWith(o.Substring(0, o.Length - 1)))) return true;
            return false;
        }

        /// <summary>临时点灯、改灯的参数（拍完用 undo 改回去，不存盘）。</summary>
        static void ApplyLampOverrides(Dictionary<string, string> kv, List<System.Action> undo)
        {
            kv.TryGetValue("lamps", out var which);
            var ids = which != null && which != "all" && which != "none" ? which.Split(',') : null;
            lampsNow = SceneLamps();
            bool free = kv.TryGetValue("lampBudget", out var lb) && lb == "0";
            lampBudgetNow = free ? int.MaxValue : lb != null && int.TryParse(lb, out int nb) ? nb : OilLampVisual.LightBudget;
            lampCullNow = free ? float.MaxValue : OilLampVisual.CullDistance;
            undo.Add(() =>
            {
                lampBudgetNow = OilLampVisual.LightBudget;
                lampCullNow = OilLampVisual.CullDistance;
            });
            if (kv.TryGetValue("flame", out var fc)) SetColorTemp("Assets/_Art/Materials/Lamps/MX_LampFlame.mat", "_BaseColor", fc, undo);
            if (kv.TryGetValue("glassGlow", out var gg)) SetColorTemp("Assets/_Art/Materials/Lamps/MX_LampGlass_Lit.mat", "_EmissionColor", gg, undo);
            foreach (var l in lampsNow)
            {
                var lamp = l;
                var light = lamp.GetComponentInChildren<Light>(true);
                if (light != null)
                {
                    float oldRange = light.range;
                    var oldShadows = light.shadows;
                    var oldPos = light.transform.localPosition;
                    if (kv.TryGetValue("lampRange", out var lr)) light.range = F(lr);
                    if (kv.TryGetValue("lampShadow", out var lsh)) light.shadows = lsh == "0" ? LightShadows.None : LightShadows.Soft;
                    if (kv.TryGetValue("lampTier", out var lt) && light.TryGetComponent<UniversalAdditionalLightData>(out var data))
                        SetFieldTemp(data, "m_AdditionalLightsShadowResolutionTier", lt, undo);
                    if (kv.TryGetValue("lampOut", out var lo)) light.transform.localPosition = new Vector3(oldPos.x, oldPos.y, F(lo));
                    if (kv.TryGetValue("lampSoft", out var lsq) && light.TryGetComponent<UniversalAdditionalLightData>(out var sd))
                    {
                        var oldSoft = sd.softShadowQuality;
                        sd.softShadowQuality = (SoftShadowQuality)int.Parse(lsq);
                        undo.Add(() => sd.softShadowQuality = oldSoft);
                    }
                    undo.Add(() =>
                    {
                        light.range = oldRange;
                        light.shadows = oldShadows;
                        light.transform.localPosition = oldPos;
                    });
                }
                if (kv.TryGetValue("lampPeak", out var lp)) SetFieldTemp(lamp, "glowPeak", lp, undo);
                bool on = which == "all" || (ids != null && System.Array.IndexOf(ids, lamp.Id.ToString()) >= 0);
                if (!on) continue;
                lamp.SetLit(true, true);
                undo.Add(() => lamp.SetLit(false, true));
            }
        }
    }
}
