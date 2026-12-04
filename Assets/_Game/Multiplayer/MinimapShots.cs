#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Development builds: -hakoMapShot <folder> saves pictures of the explorer's maps (rework 7.10,
    // NetworkPlayer.Minimap.cs) and quits: the map's settings page from the main menu, then in the solo test the HUD
    // before the plan is found, and after it the minimap with the ways to the open routes and the sound range (walking,
    // crouching, running; turning with the view and north up; downstairs and upstairs) and the Tab map with the same.
    // "[MinimapShots] OK / FAIL" lines go to the log.
    //   HakoOnna.exe -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -hakoMapShot D:\shots
    internal sealed class MinimapShots : MonoBehaviour
    {
        private string folder;
        private int failed;

        internal static void TryBegin(LocalSession session)
        {
            if (TaskPanelShots.TryBegin(session)) return;   // -hakoTaskShot (the task panel, rework 7.11)
            if (TeamShots.TryBegin(session)) return;   // -hakoTeamShot (the teammate column, rework 7.11)
            string folder = LocalSession.Argument("-hakoMapShot");
            if (folder.Length == 0 || Application.isBatchMode) return;
            var shots = new GameObject("MinimapShots").AddComponent<MinimapShots>();
            DontDestroyOnLoad(shots.gameObject);
            shots.folder = folder;
            shots.StartCoroutine(shots.Run(session));
        }

        private static IEnumerator Wait(float seconds)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        private IEnumerator Capture(string name)
        {
            yield return Wait(.6f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return null;
            yield return null;
        }

        private void Check(bool ok, string what)
        {
            if (!ok) failed++;
            Debug.Log("[MinimapShots] " + (ok ? "OK   " : "FAIL ") + what);
        }

        private static NetworkPlayer Pawn()
        {
            var manager = NetworkManager.Singleton;
            var pawn = manager && manager.IsListening && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            return pawn ? pawn.GetComponent<NetworkPlayer>() : null;
        }

        // Where one stands to search the container whose holder is called `holder`; with `floor` given instead, the
        // first container on that floor. TaskPanelShots stands there too.
        internal static bool Stand(LocalSession session, string holder, int floor, out Vector3 at)
        {
            at = default;
            foreach (var box in session.Containers)
            {
                var parent = box.transform.parent;
                if (!parent) continue;
                if (holder != null ? parent.name != holder : session.FloorAt(box.transform.position + Vector3.up * .3f) != floor) continue;
                var point = parent.Find("InteractPoint");
                at = point ? point.position : box.transform.position;
                return true;
            }
            return false;
        }

        private static bool EndsAt(NetworkPlayer pawn, Vector3 place)
        {
            for (int r = 0; r < pawn.ShotRoutes; r++)
                if ((pawn.ShotRouteEnd(r) - place).sqrMagnitude < .01f) return true;
            return false;
        }

        private void Report(NetworkPlayer pawn, string where)
        {
            string ways = "";
            for (int r = 0; r < pawn.ShotRoutes; r++)
                ways += " [" + pawn.ShotRouteLength(r).ToString("0.0") + " m" + (pawn.ShotRouteBlocked(r) ? ", stops at a locked door" : "") + "]";
            Check(pawn.ShotMinimapDrawn, where + ": the minimap is drawn, " + pawn.ShotRoutes + " ways" + ways);
        }

        private IEnumerator Run(LocalSession session)
        {
            Directory.CreateDirectory(folder);
            while (!session.Ready) yield return null;
            yield return Wait(3f);
            var menu = GameMenu.Current;
            Check(menu, "the main menu is up");
            if (menu)
            {
                menu.ShotMapSettings(true);
                yield return Capture("m0_settings");
                menu.ShotMapSettings(false);
                yield return Wait(.5f);
            }
            if (!session.StartSolo("Kenji", LocalSession.Port))
            {
                Debug.LogWarning("[MinimapShots] The solo test did not start.");
                Application.Quit();
                yield break;
            }
            var until = Time.realtimeSinceStartup + 15f;
            while (!Pawn() && Time.realtimeSinceStartup < until) yield return null;
            var pawn = Pawn();
            if (!pawn || !session.Map)
            {
                Debug.LogWarning("[MinimapShots] No pawn or map model.");
                Application.Quit();
                yield break;
            }
            yield return Wait(2.5f);
            pawn.TestToggleLamp();
            var spawn = GameObject.Find("House_Blockout/Gameplay/ExplorerSpawnPoints").transform.GetChild(0);
            pawn.TestStandAt(spawn.position, spawn.eulerAngles.y);
            yield return Wait(.5f);
            Check(!session.MapAvailable && !pawn.ShotMinimapDrawn, "no minimap before the house plan is found");
            yield return Capture("m1_no_plan");

            // The plan found; the gate route opened (as by coming up to the safe) and the well's (as by finding a part).
            Check(pawn.TestGive(ItemKind.Map), "the house plan picked up");
            session.Tell(LocalSession.HouseEvent.MapFound);
            session.Tell(LocalSession.HouseEvent.RouteOpened, (int)Ending.Escape);
            session.Tell(LocalSession.HouseEvent.RouteOpened, (int)Ending.Burn);
            yield return Wait(.5f);
            Check(session.MapAvailable, "the team has the map");
            var nav = session.Nav;
            until = Time.realtimeSinceStartup + 20f;
            while (!nav.Ready && Time.realtimeSinceStartup < until) yield return null;
            Check(nav.Ready, "the walking mesh is built");
            yield return Wait(1f);
            // The user (2026-12-03): a way only where the step can be done now, the safe excepted.
            Check(pawn.ShotRoutes == 1 && EndsAt(pawn, session.Safe.transform.position),
                "with nothing in the bag, one way: to the safe (" + pawn.ShotRoutes + " ways)");
            Check(pawn.TestGive(ItemKind.Rope), "a rope picked up");
            yield return Wait(1f);
            Check(pawn.ShotRoutes == 2 && EndsAt(pawn, session.WellPoint), "with the rope, a second way: to the well");

            float keepSize = MapSettings.Size, keepZoom = MapSettings.Zoom;
            bool keepTurns = MapSettings.Turns;
            pawn.ShotRing(0);
            yield return Capture("m2_start_walk");
            Report(pawn, "at the start");

            if (Stand(session, "Zashiki_Tansu_02", -1, out var zashiki))
            {
                pawn.TestStandAt(zashiki, 0f);
                pawn.TestLook(10f, 200f);
                yield return Wait(1f);
                pawn.ShotRing(2);
                yield return Capture("m3_zashiki_crouch");
                Report(pawn, "in the zashiki");
                MapSettings.Turns = false;
                MapSettings.Zoom = MapSettings.MinZoom;
                MapSettings.Size = MapSettings.MaxSize;
                pawn.ShotRing(0);
                yield return Capture("m4_zashiki_north_wide");
                MapSettings.Turns = keepTurns;
                MapSettings.Zoom = keepZoom;
                MapSettings.Size = keepSize;
            }
            else Check(false, "Zashiki_Tansu_02 found");

            if (Stand(session, null, 1, out var upstairs))
            {
                pawn.TestStandAt(upstairs, 90f);
                yield return Wait(1f);
                pawn.ShotRing(1);
                yield return Capture("m5_upstairs_run");
                Report(pawn, "upstairs");
            }
            else Check(false, "a container upstairs found");

            pawn.ShotRing(-1);
            if (Stand(session, "Zashiki_Tansu_02", -1, out zashiki)) pawn.TestStandAt(zashiki, 0f);
            yield return Wait(1f);
            pawn.ShotMap(true);
            yield return Wait(1f);
            Check(pawn.Mapping, "the Tab map is open");
            yield return Capture("m6_tab_map");
            pawn.ShotMap(false);
            yield return Wait(.5f);

            // The gate key in the bag: the escape way goes to the gate instead of the safe.
            Check(pawn.TestGive(ItemKind.GateKey), "the gate key picked up");
            yield return Wait(1f);
            Check(EndsAt(pawn, session.GatePoint) && !EndsAt(pawn, session.Safe.transform.position),
                "with the gate key, the way goes to the gate");

            Debug.Log("[MinimapShots] done, " + (failed == 0 ? "all checks passed" : failed + " checks FAILED") + ", pictures in " + folder);
            Application.Quit();
        }
    }
}
#endif
