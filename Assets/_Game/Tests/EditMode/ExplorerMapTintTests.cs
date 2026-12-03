using HakoOnna.Art;
using HakoOnna.Multiplayer;
using NUnit.Framework;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HakoOnna.Tests
{
    // V1.4 step 6 (rules in Docs/HakoOnna_DevPlan_V1.4.md 3.7): an explorer's map shows the containers they searched
    // open green straight away, and one a teammate opened only once they see it: on screen, within mapSeenRange and
    // not behind anything, where people don't count.
    public sealed class ExplorerMapTintTests
    {
        private const System.Reflection.BindingFlags Hidden =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

        [Test]
        public void ExplorerMapGreensOwnSearchesAndTeammateBoxesOnceSeen()
        {
            var house = EditorSceneManager.OpenPreviewScene(LocalSession.HouseScene);
            var sessionRoot = new GameObject("Map tint session");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Explorer.prefab");
            var pawn = Object.Instantiate(prefab);
            var mate = Object.Instantiate(prefab);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var player = pawn.GetComponent<NetworkPlayer>();
            var config = player.Config;
            var shortSighted = Object.Instantiate(config);
            try
            {
                var root = System.Array.Find(house.GetRootGameObjects(), obj => obj.name == "House_Blockout");
                var map = root.GetComponentInChildren<HouseMapProxy>(true);
                var graph = map.graph;
                var session = sessionRoot.AddComponent<LocalSession>();
                typeof(LocalSession).GetProperty("Map", Hidden).SetValue(session, map);
                typeof(LocalSession).GetProperty("Routes", Hidden).SetValue(session, graph);
                typeof(LocalSession).GetProperty("Containers", Hidden).SetValue(session, graph.containers);
                typeof(NetworkPlayer).GetField("session", Hidden).SetValue(player, session);
                typeof(NetworkBehaviour).GetProperty("IsOwner").SetValue(player, true);
                typeof(NetworkBehaviour).GetProperty("IsSpawned").SetValue(player, true);
                foreach (var thing in new[] { pawn, mate, wall }) SceneManager.MoveGameObjectToScene(thing, house);
                player.ConfigureDimensions();
                mate.GetComponent<NetworkPlayer>().ConfigureDimensions();
                wall.SetActive(false);

                int box = System.Array.FindIndex(graph.containers, c => c.transform.parent.name == "Zashiki_Tansu_02");
                Assert.GreaterOrEqual(box, 0);
                var stand = graph.containers[box].transform.parent.Find("InteractPoint");
                pawn.transform.position = stand.position;
                var view = ((Camera)typeof(NetworkPlayer).GetField("playerCamera", Hidden).GetValue(player)).transform;
                var eye = view.position;
                var target = graph.containers[box].GetComponentInChildren<Collider>().bounds.center;
                view.rotation = Quaternion.LookRotation(target - eye);
                Physics.SyncTransforms();

                // In view, but nobody opened it: the record only follows openings.
                player.CheckMapSight();
                Assert.IsFalse(player.MapShowsOpened(box), "Nobody opened it");

                // A teammate opens it while I look the other way.
                player.NoteTeammateOpened(box);
                view.rotation = Quaternion.LookRotation(eye - target);
                player.CheckMapSight();
                Assert.IsFalse(player.MapShowsOpened(box), "Behind me");
                Assert.IsTrue(player.MapHeardOpened(box));

                // Facing it, with a wall in between.
                view.rotation = Quaternion.LookRotation(target - eye);
                wall.transform.SetPositionAndRotation(Vector3.Lerp(eye, target, .3f), view.rotation);
                wall.transform.localScale = new Vector3(3, 3, .02f);
                wall.SetActive(true);
                Physics.SyncTransforms();
                player.CheckMapSight();
                Assert.IsFalse(player.MapShowsOpened(box), "Behind a wall");
                wall.SetActive(false);
                Physics.SyncTransforms();

                // Facing it in the open, but from further than mapSeenRange.
                shortSighted.mapSeenRange = .1f;
                typeof(NetworkPlayer).GetField("config", Hidden).SetValue(player, shortSighted);
                player.CheckMapSight();
                Assert.IsFalse(player.MapShowsOpened(box), "Too far");
                typeof(NetworkPlayer).GetField("config", Hidden).SetValue(player, config);

                // A teammate standing in the line of sight does not hide it.
                var body = mate.GetComponent<CharacterController>();
                var middle = Vector3.Lerp(eye, target, .5f);
                mate.transform.position = new Vector3(middle.x, stand.position.y, middle.z);
                body.enabled = true;
                Physics.SyncTransforms();
                Assert.IsTrue(house.GetPhysicsScene().Raycast(eye, (target - eye).normalized, out var first,
                    Vector3.Distance(eye, target), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "Line of sight");
                Assert.AreSame(body, first.collider, "The teammate stands in the line of sight");
                player.CheckMapSight();
                Assert.IsTrue(player.MapShowsOpened(box), "Seen with only a teammate in between");
                Assert.IsFalse(player.MapHeardOpened(box));
                body.enabled = false;

                // My own search: green straight away, wherever I am looking.
                int own = box == 0 ? 1 : 0;
                player.RecordOpenedOnMap(own);
                Assert.IsTrue(player.MapShowsOpened(own));

                // The map shows the record: those two green, the rest yellow. One opened while it is up turns green at once.
                player.ShowExplorerMap(true);
                Assert.IsTrue(player.Mapping);
                AssertTints(map, i => i == box || i == own);
                int later = 0;
                while (later == box || later == own) later++;
                player.RecordOpenedOnMap(later);
                AssertTints(map, i => i == box || i == own || i == later);
                player.ShowExplorerMap(false);
            }
            finally
            {
                typeof(NetworkBehaviour).GetProperty("IsSpawned").SetValue(player, false);
                Object.DestroyImmediate(shortSighted);
                Object.DestroyImmediate(pawn);
                Object.DestroyImmediate(mate);
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(sessionRoot);
                EditorSceneManager.ClosePreviewScene(house);
            }
        }

        private static void AssertTints(HouseMapProxy map, System.Func<int, bool> opened)
        {
            var tint = new MaterialPropertyBlock();
            for (int i = 0; i < map.containerMarkers.Length; i++)
            {
                map.containerMarkers[i].GetPropertyBlock(tint);
                Vector4 difference = tint.GetColor("_BaseColor") -
                    (opened(i) ? HouseMapProxy.ExplorerOpened : HouseMapProxy.ExplorerUnopened);
                Assert.That(difference.magnitude, Is.LessThan(.0001f), map.containerMarkers[i].name);
            }
        }
    }
}
