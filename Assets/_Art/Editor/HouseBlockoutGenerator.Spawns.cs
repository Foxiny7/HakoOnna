using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    public static partial class HouseBlockoutGenerator
    {
        // 2026-12-01 用户定：大门开场动画（GateIntro）之后在门前院子交出操作，探索者出生点从玄関搬到院子里，就是开场
        // 动画里五个人最后站的地方。从大门（Gate_Main）量，世界坐标，+Z 朝房子；按座位（ExplorerVisual.Names 的顺序：
        // 大辅、美保、健太、由佳、直树）。【建议】位置和朝向，按开场截图再调（GameMenu.Intro.cs，-hakoIntroShot）。
        static readonly Vector2[] ForecourtSpawns =
        {
            new Vector2(.30f, 1.8f), new Vector2(-1.45f, 2.7f), new Vector2(1.75f, 2.6f), new Vector2(-.55f, 3.6f), new Vector2(.85f, 3.7f),
        };
        static readonly float[] ForecourtYaw = { 0f, 8f, -10f, 4f, -6f };
        // 和 GameConfig.asset 的 playerRadius / playerHeight 一致（美术程序集不引用游戏配置；PlayerDoorwayTests 用配置再查一遍）
        const float SpawnRadius = .22f, SpawnHeight = 1.65f;
        // 地面：从这么高往下找，只认大门地面往上这么多以内的（地面、踏脚石，不要灯笼顶、篱笆顶）
        const float SpawnProbe = 1.5f, SpawnStepUp = .35f;

        /// <summary>把五个出生点放到门前院子的地面上（场景里所有碰撞体都在以后调用）。</summary>
        static void PlaceExplorerSpawns(Transform gameplay)
        {
            var spawns = gameplay.Find("ExplorerSpawnPoints");
            var gate = gameplay.Find("Gate_Main");
            if (spawns == null || gate == null)
            {
                Debug.LogWarning("[Hako Art] 找不到 ExplorerSpawnPoints 或 Gate_Main，出生点没搬");
                return;
            }
            Physics.SyncTransforms();
            var origin = gate.position;
            for (int i = 0; i < spawns.childCount && i < ForecourtSpawns.Length; i++)
            {
                var flat = origin + new Vector3(ForecourtSpawns[i].x, 0f, ForecourtSpawns[i].y);
                var at = new Vector3(flat.x, SpawnGround(flat, origin.y), flat.z);
                var spawn = spawns.GetChild(i);
                spawn.SetPositionAndRotation(at, Quaternion.Euler(0f, ForecourtYaw[i], 0f));
                var blocked = Physics.OverlapCapsule(at + Vector3.up * (SpawnRadius + .03f), at + Vector3.up * (SpawnHeight - SpawnRadius),
                    SpawnRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (blocked.Length > 0) Debug.LogWarning($"[Hako Art] 出生点 {spawn.name} 站不下：碰到 {blocked[0].name}");
            }
            Debug.Log("[Hako Art] 探索者出生点放到了门前院子（大门开场之后在这里交出操作）");
        }

        static float SpawnGround(Vector3 at, float gateY)
        {
            float best = gateY;
            bool found = false;
            var hits = Physics.RaycastAll(new Vector3(at.x, gateY + SpawnProbe, at.z), Vector3.down, SpawnProbe * 2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits)
            {
                if (hit.point.y > gateY + SpawnStepUp || found && hit.point.y <= best) continue;
                best = hit.point.y;
                found = true;
            }
            return best;
        }

        /// <summary>不重新生成场景，只把现有场景里的出生点搬到门前院子（场景里别的会话的改动都留着）。</summary>
        [MenuItem("Hako/Art/出生点搬到门前院子（不重新生成）", priority = 41)]
        public static void PatchExplorerSpawns()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var gameplay = GameObject.Find("House_Blockout/Gameplay");
            if (gameplay == null)
            {
                Debug.LogError("[Hako Art] " + ScenePath + " 里找不到 House_Blockout/Gameplay");
                return;
            }
            PlaceExplorerSpawns(gameplay.transform);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
