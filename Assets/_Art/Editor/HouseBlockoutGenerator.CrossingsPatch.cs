using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 2026-12-03（用户定）：只改场景里的房间图（Gameplay/HouseGraph），场景里别的东西都不动。
    /// <list type="bullet">
    /// <item>風呂↔土蔵 这条后院连接换成 玄関↔土蔵（同一个下标，3D 地图上那条线改个名字接着用），和重新生成的结果一样。</item>
    /// <item>写入楼梯、后院只能走的那几对容器（CrossingPairs → HouseGraph.crossings）。</item>
    /// </list>
    /// 场景里有别的会话还没提交、整场景重新生成会冲掉的补丁，所以单独改。已经改过的场景再跑一遍什么都不变。
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.HouseBlockoutGenerator.PatchCrossingsBatch -quit
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        [MenuItem("Hako/Art/9i 楼梯、土蔵的固定通道（场景里别的不动）", priority = 98)]
        public static void PatchCrossings()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PatchCrossingsInSceneFile();
        }

        /// <summary>命令行用：失败时抛异常，让 Unity 以非 0 退出。</summary>
        public static void PatchCrossingsBatch()
        {
            if (!PatchCrossingsInSceneFile()) throw new System.Exception("[Hako Art] 固定通道补丁失败，场景没存（看上面的错误）");
        }

        static bool PatchCrossingsInSceneFile()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!PatchCrossingsInScene(scene)) return false;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                Debug.LogError("[Hako Art] 固定通道补丁：场景没存上");
                return false;
            }
            return true;
        }

        /// <summary>在已经打开的场景里改房间图。场景对不上时什么都不改，返回 false。调用方负责存场景。</summary>
        internal static bool PatchCrossingsInScene(Scene scene)
        {
            Transform root = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "House_Blockout") root = go.transform;
            var gameplay = root != null ? root.Find("Gameplay") : null;
            var graphNode = gameplay != null ? gameplay.Find("HouseGraph") : null;
            var graph = graphNode != null ? graphNode.GetComponent<HouseGraph>() : null;
            var proxyNode = gameplay != null ? gameplay.Find("HouseMapProxy") : null;
            var proxy = proxyNode != null ? proxyNode.GetComponent<HouseMapProxy>() : null;
            if (graph == null || proxy == null)
            {
                Debug.LogError("[Hako Art] 固定通道补丁：场景里找不到 Gameplay/HouseGraph 或 Gameplay/HouseMapProxy，没改");
                return false;
            }
            int genkan = graph.RoomIndex("Genkan"), furo = graph.RoomIndex("Furo"), kura = graph.RoomIndex("Kura");
            if (genkan < 0 || furo < 0 || kura < 0)
            {
                Debug.LogError("[Hako Art] 固定通道补丁：房间图里没有 Genkan / Furo / Kura，没改");
                return false;
            }
            bool Between(HouseGraph.Link l, int a, int b) => (l.a == a && l.b == b) || (l.a == b && l.b == a);

            var links = graph.links.ToArray();
            int old = System.Array.FindIndex(links, l => Between(l, furo, kura));
            bool already = links.Any(l => Between(l, genkan, kura));
            string changed = "相邻关系没变（已经是 玄関↔土蔵）";
            if (old >= 0)
            {
                if (already)
                {
                    Debug.LogError("[Hako Art] 固定通道补丁：场景里 風呂↔土蔵 和 玄関↔土蔵 都有，和预期不一样（要整场景重新生成），没改");
                    return false;
                }
                links[old] = new HouseGraph.Link { a = Mathf.Min(genkan, kura), b = Mathf.Max(genkan, kura), kind = HouseGraph.LinkKind.Yard };
                changed = $"第 {old} 条 風呂↔土蔵 换成了 玄関↔土蔵";
            }
            else if (!already)
            {
                Debug.LogError("[Hako Art] 固定通道补丁：场景里既没有 風呂↔土蔵 也没有 玄関↔土蔵（要整场景重新生成），没改");
                return false;
            }

            var crossings = ResolveCrossings(graph.containers, graph.containerRoom, links);
            if (crossings == null) return false;
            if (proxy.linkLines.Length != links.Length)
            {
                Debug.LogError($"[Hako Art] 固定通道补丁：3D 地图的连接线 {proxy.linkLines.Length} 条，房间图的连接 {links.Length} 条，对不上，没改");
                return false;
            }

            Undo.RecordObject(graph, "Hako crossings");
            graph.links = links;
            graph.crossings = crossings;
            EditorUtility.SetDirty(graph);
            if (old >= 0 && proxy.linkLines[old] != null)
            {
                var line = proxy.linkLines[old].gameObject;
                Undo.RecordObject(line, "Hako crossings");
                line.name = $"Link_{graph.rooms[links[old].a].id}_{graph.rooms[links[old].b].id}";
                EditorUtility.SetDirty(line);
            }
            // Like the generator: refresh with the map on (lines stay enabled, as a regen leaves them), then off again.
            bool wasOn = proxy.gameObject.activeSelf;
            proxy.gameObject.SetActive(true);
            proxy.Refresh();
            proxy.gameObject.SetActive(wasOn);

            string Name(int box) => graph.containers[box].transform.parent.name;
            Debug.Log($"[Hako Art] 固定通道补丁：{changed}；固定通道 {crossings.Length} 对：" +
                      string.Join("，", crossings.Select(c => $"{Name(c.a)} ↔ {Name(c.b)}")));
            return true;
        }
    }
}
