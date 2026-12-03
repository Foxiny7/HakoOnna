using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 2026-12-03：只重建场景里的 3D 地图（Gameplay/HouseMapProxy），场景里别的东西都不动。
    /// 场景里有别的会话还没提交、整场景重新生成会冲掉的补丁，所以地图单独重建：删掉旧的 HouseMapProxy，用现在的生成代码
    /// （BuildMapProxy，含探索者视图）在原来的位置建一个新的。三块外壳网格 MapShell_* 写回原来的网格资源（资源身份、名字不变，
    /// HouseDetail_Meshes_NN.asset 里别的网格不变）；别的都是内置立方体和 LineRenderer，不用存资源。
    /// 不再用的 MP_MapAltar 材质一起删掉。
    /// 命令行：Unity -batchmode -executeMethod HakoOnna.Art.EditorTools.HouseBlockoutGenerator.PatchMapProxyAndShoot -quit
    /// （重建、存场景，再拍 MapSnapshot 的审图截图）。
    /// </summary>
    public static partial class HouseBlockoutGenerator
    {
        [MenuItem("Hako/Art/9d 只重建 3D 地图（场景里别的不动）", priority = 93)]
        public static void PatchMapProxy()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PatchMapProxyInSceneFile();
        }

        /// <summary>命令行用：失败时抛异常，让 Unity 以非 0 退出。</summary>
        public static void PatchMapProxyAndShoot()
        {
            if (!PatchMapProxyInSceneFile()) throw new System.Exception("[Hako Art] 地图补丁失败，场景没存（看上面的错误）");
            MapSnapshot.Shoot();
        }

        static bool PatchMapProxyInSceneFile()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!PatchMapProxyInScene(scene)) return false;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                Debug.LogError("[Hako Art] 地图补丁：场景没存上");
                return false;
            }
            AssetDatabase.SaveAssets();
            return true;
        }

        /// <summary>在已经打开的场景里重建 HouseMapProxy。场景对不上时什么都不改，返回 false。调用方负责存场景。</summary>
        internal static bool PatchMapProxyInScene(Scene scene)
        {
            Transform root = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "House_Blockout") root = go.transform;
            var gameplay = root != null ? root.Find("Gameplay") : null;
            var old = gameplay != null ? gameplay.Find("HouseMapProxy") : null;
            var graphNode = gameplay != null ? gameplay.Find("HouseGraph") : null;
            var graph = graphNode != null ? graphNode.GetComponent<HouseGraph>() : null;
            if (old == null || graph == null)
            {
                Debug.LogError("[Hako Art] 地图补丁：场景里找不到 Gameplay/HouseMapProxy 或 Gameplay/HouseGraph，没改");
                return false;
            }

            // 和 Generate / PatchFloorSeamsInScene 一样：房间、门窗（门窗换成新尺度）
            P = Palette.Load();
            DRooms = DefineRooms(P);
            DOps = DefineOpenings();
            foreach (var o in DOps)
            {
                o.line0 = o.line * OldPS;
                o.center0 = o.center * OldPS;
                o.line *= PlanScale;
                o.center *= PlanScale;
            }
            var rooms = DRooms.Where(r => r.group != GFence).ToList();
            if (rooms.Count != graph.rooms.Length || rooms.Where((r, i) => r.id != graph.rooms[i].id).Any())
            {
                Debug.LogError("[Hako Art] 地图补丁：生成代码里的房间和场景里的 HouseGraph 对不上（要整场景重新生成），没改");
                return false;
            }

            // 旧的三块外壳网格是 HouseDetail_Meshes_NN.asset 里的资源：新网格的数据写回它们
            var keep = new Dictionary<string, Mesh>();
            foreach (var mf in old.GetComponentsInChildren<MeshFilter>(true))
                if (mf.name.StartsWith("MapShell_") && mf.sharedMesh != null && AssetDatabase.Contains(mf.sharedMesh))
                    keep[mf.name] = mf.sharedMesh;
            if (keep.Count != 3)
            {
                Debug.LogError($"[Hako Art] 地图补丁：旧地图的外壳网格应该是 3 块存成资源的，找到 {keep.Count} 块，没改");
                return false;
            }

            int sibling = old.GetSiblingIndex();
            MeshBatch.Created.Clear();
            try
            {
                Object.DestroyImmediate(old.gameObject);
                BuildMapProxy(gameplay, graph, rooms);
                var fresh = gameplay.Find("HouseMapProxy");
                fresh.SetSiblingIndex(sibling);
                int shells = 0;
                foreach (var mf in fresh.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!keep.TryGetValue(mf.name, out var asset)) continue;
                    var made = mf.sharedMesh;
                    OverwriteMesh(asset, made);
                    mf.sharedMesh = asset;
                    Object.DestroyImmediate(made);
                    shells++;
                }
                if (shells != keep.Count)
                    Debug.LogWarning($"[Hako Art] 地图补丁：外壳网格只写回了 {shells} / {keep.Count} 块");

                string altar = $"{DetailMats.Dir}/MP_MapAltar.mat";
                bool altarGone = AssetDatabase.LoadAssetAtPath<Material>(altar) != null && AssetDatabase.DeleteAsset(altar);
                var proxy = fresh.GetComponent<HouseMapProxy>();
                Debug.Log($"[Hako Art] 地图补丁：HouseMapProxy 重建好了（外壳网格 {shells} 块写回原资源），" +
                          $"名字挂点：{string.Join(" ", proxy.landmarkLabels)}" + (altarGone ? "；删掉了不再用的 MP_MapAltar" : ""));
                return true;
            }
            finally
            {
                MeshBatch.Created.Clear();
            }
        }
    }
}
