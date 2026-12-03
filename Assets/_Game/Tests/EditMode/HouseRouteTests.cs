using System.Collections.Generic;
using System.Linq;
using HakoOnna.Art;
using HakoOnna.Multiplayer;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HakoOnna.Tests
{
    // Rework 7.10: the way the explorer's map draws, on the real house. From where the explorers start, it reaches the
    // safe, the gate, the well and the incinerator, through the doors anyone can open. A door a key opens is in the way
    // only while it is locked: then the way stops at that door.
    public sealed class HouseRouteTests
    {
        private const float Near = 2.6f;

        [Test]
        public void RoutesReachTheTaskPlacesAndStopAtLockedKeyDoors()
        {
            var house = EditorSceneManager.OpenPreviewScene(LocalSession.HouseScene);
            var nav = new HouseNav();
            try
            {
                var root = System.Array.Find(house.GetRootGameObjects(), obj => obj.name == "House_Blockout").transform;
                var map = root.GetComponentInChildren<HouseMapProxy>(true);
                var graph = map.graph;
                var doors = root.GetComponentsInChildren<DoorVisual>(true);
                var keyed = LocalSession.LockableDoorNames.Concat(LocalSession.GardenDoorNames).ToArray();
                // The match's start: the room doors open, the garden doors locked.
                foreach (var door in doors)
                    if (LocalSession.LockableDoorNames.Contains(door.name) && door.Locked) door.SetLocked(false);
                nav.Build(root, doors, index => keyed.Contains(doors[index].name), map.transform, true);
                Assert.IsTrue(nav.Ready, "the walking mesh is built");

                var start = root.Find("Gameplay/ExplorerSpawnPoints").GetChild(0).position;
                var gate = root.Find("Gameplay/Gate_Main");
                var places = new (string name, Vector3 at)[]
                {
                    ("safe", root.Find("Gameplay/Safe_Kinko").position),
                    ("gate", gate.position + gate.forward * 1.5f),   // LocalSession.GatePoint
                    ("well", root.Find("Gameplay/Well_Ido").position + Vector3.up * .7f),   // LocalSession.WellPoint
                    ("incinerator", root.Find("Gameplay/Incinerator_Shokyakuro").position + Vector3.up * .6f),
                };
                var corners = new List<Vector3>();
                var gardenDoors = doors.Where(door => LocalSession.GardenDoorNames.Contains(door.name)).ToArray();

                // Locked garden doors: every way either gets there or stops at one of them.
                foreach (var (name, at) in places)
                {
                    Assert.IsTrue(nav.Route(start, at, corners, out bool blocked), name + ": a way");
                    if (blocked) Assert.IsTrue(InsideAny(gardenDoors, corners[corners.Count - 1]), name + ": stops at a garden door");
                    else Assert.Less(Flat(corners[corners.Count - 1], at), Near, name + ": gets there");
                }

                // Open them and every way gets there.
                foreach (var door in gardenDoors) door.SetLocked(false);
                foreach (var (name, at) in places)
                {
                    Assert.IsTrue(nav.Route(start, at, corners, out bool blocked), name + ": a way");
                    Assert.IsFalse(blocked, name + ": nothing locked in the way");
                    Assert.Less(Flat(corners[corners.Count - 1], at), Near, name + ": gets there");
                    // The explorers start in the forecourt, next to the gate; the rest is a walk away.
                    if (name != "gate") Assert.Greater(HouseNav.Length(corners), 5f, name + ": a real walk");
                    TestContext.WriteLine(name + ": " + HouseNav.Length(corners).ToString("0.0") + " m, " + corners.Count + " corners");
                }

                // A locked room: the way to it stops at its door; unlocked, it goes in.
                var benjo = doors.First(door => door.name == "Door_Rouka_Benjo");
                int room = graph.RoomIndex("Benjo");
                Assert.GreaterOrEqual(room, 0);
                var inside = graph.containers.Select(Stand).First(point => graph.RoomAt(point) == room);
                benjo.SetLocked(true);
                Assert.IsTrue(nav.Route(start, inside, corners, out bool shut), "a way to the locked room");
                Assert.IsTrue(shut, "stops at the locked door");
                Assert.IsTrue(InsideAny(new[] { benjo }, corners[corners.Count - 1]), "stops in its doorway");
                benjo.SetLocked(false);
                Assert.IsTrue(nav.Route(start, inside, corners, out bool stillShut), "a way into the room");
                Assert.IsFalse(stillShut);
                Assert.Less(Flat(corners[corners.Count - 1], inside), Near);
            }
            finally
            {
                nav.Release();
                EditorSceneManager.ClosePreviewScene(house);
            }
        }

        // Where one stands to search a container (its InteractPoint), else the container itself.
        private static Vector3 Stand(Component container)
        {
            var point = container.transform.parent ? container.transform.parent.Find("InteractPoint") : null;
            return point ? point.position : container.transform.position;
        }

        private static bool InsideAny(IEnumerable<DoorVisual> doors, Vector3 point)
        {
            foreach (var door in doors)
            {
                var box = door.WorldOpening;
                box.Expand(new Vector3(1f, 1f, 1f));
                if (box.Contains(point)) return true;
            }
            return false;
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
