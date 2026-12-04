#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Development builds: -hakoHiderShot <folder> saves pictures of Ikuko's own screen and quits, so the transfer HUD
    // (2026-12-03: the bar of reachable rooms, the chips, the label and the countdown under the crosshair, the map) can
    // be looked at without playing. She starts in -hakoVisionBox <holder name> when given.
    //   HakoOnna.exe -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -hakoMode host -hakoRole hider
    //       -hakoVisionBox Daidokoro_Tsuzura_02 -hakoHiderShot D:\shots
    public sealed partial class NetworkHider
    {
        // The pictures are taken with nobody at the keyboard: her view must not stop when the window loses focus.
        internal static bool Unattended;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BeginShots()
        {
            string folder = LocalSession.Argument("-hakoHiderShot");
            if (folder.Length == 0 || Application.isBatchMode) return;
            Unattended = true;
            var runner = new GameObject("HiderShots").AddComponent<ShotRunner>();
            DontDestroyOnLoad(runner.gameObject);
            runner.StartCoroutine(runner.Run(folder));
        }

        private sealed class ShotRunner : MonoBehaviour
        {
            private static IEnumerator Wait(float seconds)
            {
                var until = Time.realtimeSinceStartup + seconds;
                while (Time.realtimeSinceStartup < until) yield return null;
            }

            private static IEnumerator Capture(string folder, string name)
            {
                yield return Wait(.8f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
                yield return null;
                yield return null;
            }

            internal IEnumerator Run(string folder)
            {
                Directory.CreateDirectory(folder);
                NetworkHider her = null;
                var until = Time.realtimeSinceStartup + 40f;
                while (Time.realtimeSinceStartup < until)
                {
                    her = FindFirstObjectByType<NetworkHider>();
                    if (her && her.IsSpawned && her.IsOwner && her.Current >= 0 && her.sight != null) break;
                    yield return null;
                }
                if (!her || her.Current < 0 || her.sight == null)
                {
                    Debug.LogWarning("[HiderShots] No hider of this player's.");
                    Application.Quit();
                    yield break;
                }
                yield return Wait(2.5f);
                string name = her.session.Containers[her.Current].transform.parent.name;
                Debug.Log("[HiderShots] in " + name + ", ways " + her.neighbours.Count + ", chips " + her.exits.Count);
                yield return Capture(folder, name + "_1_box");
                for (int i = 0; i < her.neighbours.Count && i < 3; i++)
                {
                    her.LookInto(her.neighbours[i]);
                    yield return Wait(her.session.Config.viewBlendSeconds + .3f);
                    yield return Capture(folder, name + "_2_room" + (i + 1));
                }
                // E twice: the transfer, then the refusal during the cooldown (the red countdown).
                int chosen = her.hovered;
                if (chosen >= 0)
                {
                    her.Request(chosen);
                    yield return Wait(1.2f);
                    Debug.Log("[HiderShots] transfer to " + her.session.Containers[chosen].transform.parent.name + ": " + (her.Current == chosen));
                    yield return Capture(folder, name + "_3_arrived");
                    if (her.neighbours.Count > 0)
                    {
                        her.LookInto(her.neighbours[0]);
                        yield return Wait(her.session.Config.viewBlendSeconds + .3f);
                        if (her.hovered >= 0) her.Request(her.hovered);
                        yield return new WaitForEndOfFrame();
                        ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + "_4_refused.png"));
                        yield return Wait(.3f);
                    }
                    her.MoveView(her.Current, her.Current);
                }
                her.ShowMap(true);
                yield return Capture(folder, name + "_5_map");
                her.ShowMap(false);
                Debug.Log("[HiderShots] done, pictures in " + folder);
                Application.Quit();
            }
        }
    }
}
#endif
