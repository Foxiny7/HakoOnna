using HakoOnna.Multiplayer;
using NUnit.Framework;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace HakoOnna.Tests
{
    public sealed class HiderPresentationTests
    {
        [Test]
        public void PrivateHiderHasExplorerDimensionsAndRedBody()
        {
            var prefab = Resources.Load<GameObject>("HakoOnnaPlayer");
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Config/GameConfig.asset");
            Assert.That(prefab.GetComponent<NetworkHider>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<NetworkObject>().SynchronizeTransform, Is.False);
            var body = prefab.transform.Find("Body");
            Assert.That(body.localScale, Is.EqualTo(new Vector3(config.PlayerRadius * 2,
                config.PlayerHeight / 2, config.PlayerRadius * 2)));
            var color = body.GetComponent<Renderer>().sharedMaterial.color;
            Assert.That(color.r, Is.GreaterThan(color.g * 5));
            Assert.That(color.r, Is.GreaterThan(color.b * 5));
            Assert.That(body.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void AllHouseContainersReachEachOtherInLocalSteps()
        {
            var house = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(LocalSession.HouseScene);
            try
            {
                var root = System.Array.Find(house.GetRootGameObjects(), obj => obj.name == "House_Blockout");
                var boxes = root.GetComponentsInChildren<HakoOnna.Art.ContainerVisual>();
                Assert.AreEqual(45, boxes.Length);
                var graph = root.GetComponentInChildren<HakoOnna.Art.HouseGraph>();
                CollectionAssert.AreEqual(boxes, graph.containers);
                int kitchen = graph.RoomIndex("Daidokoro"), store = graph.RoomIndex("Kura");
                Assert.IsTrue(graph.TryGetLink(kitchen, store, out var kind));
                Assert.AreEqual(HakoOnna.Art.HouseGraph.LinkKind.Yard, kind);
                for (int a = 0; a < boxes.Length; a++)
                    for (int b = 0; b < boxes.Length; b++)
                    {
                        int hops = graph.Hops(graph.RoomOf(a), graph.RoomOf(b));
                        Assert.That(hops, Is.GreaterThanOrEqualTo(0));
                        Assert.AreEqual(a != b && hops <= 1, graph.CanTransfer(a, b));
                    }
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(house); }
        }

        [Test]
        public void CrouchKeepsFeetPlantedAndRequiresStandingClearance()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Explorer.prefab");
            var pawn = Object.Instantiate(prefab);
            var ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                pawn.transform.position = new Vector3(1000, 10, 1000);
                var player = pawn.GetComponent<NetworkPlayer>();
                player.ConfigureDimensions();
                var controller = pawn.GetComponent<CharacterController>();
                controller.enabled = true;
                Assert.IsTrue(player.SetCrouch(true));
                Physics.SyncTransforms();
                Assert.That(controller.bounds.min.y, Is.EqualTo(pawn.transform.position.y).Within(.01f));
                Assert.That(controller.bounds.size.y, Is.EqualTo(player.Config.crouchHeight).Within(.01f));
                ceiling.transform.position = pawn.transform.position + Vector3.up * 1.45f;
                ceiling.transform.localScale = new Vector3(2, .2f, 2);
                Physics.SyncTransforms();
                Assert.IsFalse(player.SetCrouch(false));
                Assert.IsTrue(player.IsCrouched);
                ceiling.SetActive(false);
                Assert.IsTrue(player.SetCrouch(false));
                Physics.SyncTransforms();
                Assert.That(controller.bounds.size.y, Is.EqualTo(player.Config.PlayerHeight).Within(.01f));
            }
            finally
            {
                Object.DestroyImmediate(ceiling);
                Object.DestroyImmediate(pawn);
            }
        }

        [Test]
        public void ExplorerMapFollowsRoomAndClosesForExclusivePlayerStates()
        {
            var house = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(LocalSession.HouseScene);
            var sessionRoot = new GameObject("Map test session");
            var pawn = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Explorer.prefab"));
            var player = pawn.GetComponent<NetworkPlayer>();
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            void State(string name, object value) => typeof(NetworkPlayer).GetField(name, fields).SetValue(player, value);
            try
            {
                var root = System.Array.Find(house.GetRootGameObjects(), obj => obj.name == "House_Blockout");
                var map = root.GetComponentInChildren<HakoOnna.Art.HouseMapProxy>(true);
                var graph = map.graph;
                var session = sessionRoot.AddComponent<LocalSession>();
                typeof(LocalSession).GetProperty("Map", fields).SetValue(session, map);
                typeof(LocalSession).GetProperty("Routes", fields).SetValue(session, graph);
                State("session", session);
                player.ShowExplorerMap(true);
                Assert.IsFalse(player.Mapping, "Remote explorer");
                typeof(NetworkBehaviour).GetProperty("IsOwner").SetValue(player, true);
                typeof(NetworkBehaviour).GetProperty("IsSpawned").SetValue(player, true);
                int upstairs = System.Array.FindIndex(graph.rooms, r => r.floor == 1 && r.id.Contains("Washitsu"));
                Assert.GreaterOrEqual(upstairs, 0);
                pawn.transform.position = graph.rooms[upstairs].center;
                player.ShowExplorerMap(true);
                player.ReadOwnerInput(false);
                Assert.IsFalse(map.groups[0].gameObject.activeSelf);
                Assert.IsTrue(map.roomHighlights[upstairs].gameObject.activeInHierarchy);
                int next = System.Array.FindIndex(graph.rooms, r => r.floor == 1 && r.id != graph.rooms[upstairs].id
                    && map.roomHighlights[graph.RoomIndex(r.id)] && graph.Adjacent(upstairs, graph.RoomIndex(r.id)));
                Assert.GreaterOrEqual(next, 0);
                pawn.transform.position = graph.rooms[next].center;
                player.ReadOwnerInput(false);
                Assert.IsFalse(map.roomHighlights[upstairs].gameObject.activeSelf);
                Assert.IsTrue(map.roomHighlights[next].gameObject.activeInHierarchy);
                var yard = map.explorerOnly[0].transform.Find("Yard_Ground").GetComponent<Renderer>().bounds;
                pawn.transform.position = new Vector3(yard.max.x - 1, 0, yard.min.z + 1);
                Assert.AreEqual(-1, graph.RoomAt(pawn.transform.position));
                player.ReadOwnerInput(false);
                foreach (var plate in map.roomHighlights) if (plate) Assert.IsFalse(plate.gameObject.activeSelf);

                void Block(string field, object value, object reset)
                {
                    player.ShowExplorerMap(true);
                    Assert.IsTrue(player.Mapping, field);
                    State(field, value);
                    player.ReadOwnerInput(false);
                    Assert.IsFalse(player.Mapping, field + " closes an open map");
                    State(field, value);
                    player.ShowExplorerMap(true);
                    Assert.IsFalse(player.Mapping, field + " prevents opening");
                    State(field, reset);
                }
                Block("searching", 0, -1);
                // An inspection owns its input until the normal release.
                State("smokeHoldingSearch", true);
                Block("requested", 0, -1);
                State("smokeHoldingSearch", false);
                Block("safePanel", true, false);
                Block("grabFace", pawn.transform, null);
                Block("blackUntil", Time.unscaledTime + 30, 0f);
                Block("taken", true, false);
            }
            finally
            {
                typeof(NetworkBehaviour).GetProperty("IsSpawned").SetValue(player, false);
                Object.DestroyImmediate(pawn);
                Object.DestroyImmediate(sessionRoot);
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(house);
            }
        }

        [Test]
        public void ExplorerMapShowsLocalLandmarksAndRestoresHiderView()
        {
            var house = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(LocalSession.HouseScene);
            try
            {
                var root = System.Array.Find(house.GetRootGameObjects(), obj => obj.name == "House_Blockout");
                var map = root.GetComponentInChildren<HakoOnna.Art.HouseMapProxy>(true);
                var graph = map.graph;
                map.SetExplorerView(true);
                map.Show(true);
                map.Explode(5, 0);
                Assert.AreEqual(Vector3.zero, map.groups[2].localPosition);
                // 仏壇 left the map on 2026-12-03 (the purification route is gone, nothing uses it any more).
                CollectionAssert.AreEquivalent(new[] { "玄関口", "勝手口", "表門", "金庫" }, map.landmarkLabels);
                Assert.AreEqual(map.landmarkLabels.Length, map.landmarks.Length);
                foreach (var marker in map.landmarks) Assert.IsTrue(marker.gameObject.activeInHierarchy);
                Assert.AreEqual(graph.rooms.Length, map.roomHighlights.Length);
                int floorless = 0;
                foreach (var plate in map.roomHighlights) if (!plate) floorless++;
                Assert.AreEqual(2, floorless);
                int room = graph.RoomIndex("Daidokoro");
                map.Highlight(room);
                for (int i = 0; i < map.roomHighlights.Length; i++)
                    if (map.roomHighlights[i]) Assert.AreEqual(i == room, map.roomHighlights[i].gameObject.activeSelf);
                map.Highlight(-1);
                Assert.IsFalse(map.roomHighlights[room].gameObject.activeSelf);

                var tint = new MaterialPropertyBlock();
                Assert.AreEqual(graph.containers.Length, map.containerMarkers.Length);
                foreach (var marker in map.containerMarkers)
                {
                    marker.GetPropertyBlock(tint);
                    Vector4 difference = tint.GetColor("_BaseColor") - HakoOnna.Art.HouseMapProxy.ExplorerUnopened;
                    Assert.That(difference.magnitude, Is.LessThan(.0001f));
                }
                for (int i = 0; i < graph.links.Length; i++)
                    if (graph.links[i].kind == HakoOnna.Art.HouseGraph.LinkKind.Yard)
                        Assert.IsFalse(map.linkLines[i].enabled);
                map.ShowGroup(0, false);
                foreach (var marker in map.landmarks) Assert.IsFalse(marker.gameObject.activeInHierarchy);
                map.ShowGroup(0, true);
                map.SetExplorerView(false);
                foreach (var marker in map.landmarks) Assert.IsFalse(marker.gameObject.activeInHierarchy);
                foreach (var marker in map.containerMarkers) Assert.IsFalse(marker.HasPropertyBlock());
                for (int i = 0; i < graph.links.Length; i++)
                    if (graph.links[i].kind == HakoOnna.Art.HouseGraph.LinkKind.Yard)
                        Assert.IsTrue(map.linkLines[i].enabled);
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(house); }
        }

        [Test]
        public void SafeUsesAuthoredPivotsAndHidesTakenKey()
        {
            var house = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(LocalSession.HouseScene);
            try
            {
                var root = System.Array.Find(house.GetRootGameObjects(), obj => obj.name == "House_Blockout");
                var model = root.transform.Find("Gameplay/Safe_Kinko");
                var safe = model.gameObject.AddComponent<HouseSafe>();
                safe.Bind(Resources.Load<GameObject>("GroundItem").transform.Find("Parcel"));
                safe.ResetMatch(true);
                safe.SetDigit(3);
                Assert.Less(Quaternion.Angle(model.Find("Door/Dial").localRotation, Quaternion.Euler(0, 0, 108)), .01f);
                var key = model.Find("KeyAnchor").GetChild(model.Find("KeyAnchor").childCount - 1);
                Assert.IsFalse(key.gameObject.activeSelf);
                safe.Apply(true, false, 0);
                Assert.IsTrue(key.gameObject.activeSelf);
                safe.Apply(true, true, 0);
                Assert.IsFalse(key.gameObject.activeSelf);
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(house); }
        }

        [Test]
        public void RollClipIsMonoForSpatialPlayback()
        {
            var roll = Resources.Load<AudioClip>("HiderRoll");
            Assert.That(roll.channels, Is.EqualTo(1));
            Assert.That(roll.length, Is.InRange(.5f, 1.5f));
        }
    }
}
