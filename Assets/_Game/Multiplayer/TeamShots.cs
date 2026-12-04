#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HakoOnna.Localization;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Development builds: -hakoTeamShot <folder> saves pictures of the teammate column (rework 7.11,
    // NetworkPlayer.Teammates.cs) in the solo test and quits. The solo test has nobody else, so the four others are set
    // by hand on this screen (LocalSession.TestMates) and so is how each card is lit (NetworkPlayer.ShotLooks): near
    // enough to hear, over the radio, talking, talking over the radio, out of reach; out of the gate and gone; then one
    // dragged into a container near by — the blood seeping out from under it, this screen seeing it (TeamWatch) — and
    // their card turning over to the funeral photo. Each in Chinese and in English, and the column close up.
    // The server's side (who has found whom, meeting) needs two players and is not shown here.
    // Started from MinimapShots.TryBegin. "[TeamShots] OK / FAIL" lines go to the log.
    //   HakoOnna.exe -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -hakoTeamShot D:\shots
    internal sealed class TeamShots : MonoBehaviour
    {
        private const ulong Miho = 101, Kenta = 102, Yuka = 103, Naoki = 104;
        private const string Holder = "Zashiki_Tansu_02";

        private string folder;
        private int failed;

        internal static bool TryBegin(LocalSession session)
        {
            string folder = LocalSession.Argument("-hakoTeamShot");
            if (folder.Length == 0 || Application.isBatchMode) return false;
            var shots = new GameObject("TeamShots").AddComponent<TeamShots>();
            DontDestroyOnLoad(shots.gameObject);
            shots.folder = folder;
            shots.StartCoroutine(shots.Run(session));
            return true;
        }

        private static IEnumerator Wait(float seconds)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        private IEnumerator Capture(string name, float settle = .8f, NetworkPlayer closeUp = null)
        {
            yield return Wait(settle);
            yield return new WaitForEndOfFrame();
            var screen = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), screen.EncodeToPNG());
            if (closeUp) SaveCloseUp(screen, closeUp, name);
            Destroy(screen);
            yield return null;
        }

        // The column alone, twice the size.
        private void SaveCloseUp(Texture2D screen, NetworkPlayer pawn, string name)
        {
            var cards = pawn.ShotCards;
            if (cards.Count == 0) return;
            var area = cards[0];
            foreach (var card in cards) area = Rect.MinMaxRect(Mathf.Min(area.xMin, card.xMin), Mathf.Min(area.yMin, card.yMin),
                Mathf.Max(area.xMax, card.xMax), Mathf.Max(area.yMax, card.yMax));
            float pad = HudSkin.Px(40);
            int x0 = Mathf.Clamp(Mathf.FloorToInt(area.xMin - pad), 0, screen.width - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(area.xMax + pad), x0 + 1, screen.width);
            int top = Mathf.Clamp(Mathf.FloorToInt(area.yMin - pad), 0, screen.height - 1);
            int bottom = Mathf.Clamp(Mathf.CeilToInt(area.yMax + HudSkin.Px(30) + pad), top + 1, screen.height);
            int w = x1 - x0, h = bottom - top, y0 = screen.height - bottom;
            var crop = new Texture2D(w * 2, h * 2, TextureFormat.RGB24, false);
            for (int y = 0; y < h * 2; y++)
                for (int x = 0; x < w * 2; x++)
                    crop.SetPixel(x, y, screen.GetPixelBilinear((x0 + (x + .5f) / 2f) / screen.width, (y0 + (y + .5f) / 2f) / screen.height));
            crop.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + "_column.png"), crop.EncodeToPNG());
            Destroy(crop);
        }

        private void Check(bool ok, string what)
        {
            if (!ok) failed++;
            Debug.Log("[TeamShots] " + (ok ? "OK   " : "FAIL ") + what);
        }

        private static NetworkPlayer Pawn()
        {
            var manager = NetworkManager.Singleton;
            var pawn = manager && manager.IsListening && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            return pawn ? pawn.GetComponent<NetworkPlayer>() : null;
        }

        private static LocalSession.Mate Row(ulong client, int seat, LocalSession.MateState state) =>
            new LocalSession.Mate { Client = client, Seat = seat, State = state };

        private void CheckColumn(NetworkPlayer pawn, string shot, int count)
        {
            var cards = pawn.ShotCards;
            bool inside = cards.Count == count;
            float lowest = 0f;
            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                inside &= card.xMin > Screen.width * .8f && card.xMax < Screen.width && card.yMin > 0f && card.yMax < Screen.height;
                if (i > 0) inside &= card.yMin > cards[i - 1].yMax;
                lowest = Mathf.Max(lowest, card.yMax);
            }
            Check(inside, shot + ": " + count + " cards down the right edge, one under another, all on the screen (lowest ends at " +
                lowest.ToString("0") + " of " + Screen.height + ")");
        }

        private IEnumerator Run(LocalSession session)
        {
            Directory.CreateDirectory(folder);
            while (!session.Ready) yield return null;
            yield return Wait(3f);
            var language = GameText.Current;
            if (language != GameLanguage.Chinese) GameText.Set(GameLanguage.Chinese);
            if (!session.StartSolo("Kenji", LocalSession.Port))
            {
                Debug.LogWarning("[TeamShots] The solo test did not start.");
                Application.Quit();
                yield break;
            }
            var until = Time.realtimeSinceStartup + 15f;
            while (!Pawn() && Time.realtimeSinceStartup < until) yield return null;
            var pawn = Pawn();
            var watch = session.TestTeamWatch;
            if (!pawn || !watch)
            {
                Debug.LogWarning("[TeamShots] No pawn or no TeamWatch.");
                Application.Quit();
                yield break;
            }
            yield return Wait(2.5f);
            pawn.TestToggleLamp();
            var spawn = GameObject.Find("House_Blockout/Gameplay/ExplorerSpawnPoints").transform.GetChild(0);
            pawn.TestStandAt(spawn.position, spawn.eulerAngles.y);

            // Nobody else: no column.
            yield return Capture("c0_alone", 1.2f);
            Check(pawn.ShotCards.Count == 0, "c0: alone, no column");

            // The four others, as this screen knows them: Miho near (lit), Kenta only over the radio (cool), Yuka near
            // and talking, Naoki out of reach (dark).
            var rows = new List<LocalSession.Mate>
            {
                Row(Miho, 1, LocalSession.MateState.Alive), Row(Kenta, 2, LocalSession.MateState.Alive),
                Row(Yuka, 3, LocalSession.MateState.Alive), Row(Naoki, 4, LocalSession.MateState.Alive),
            };
            session.TestMates(rows);
            pawn.ShotLooks[Miho] = (true, false, 0f, false);
            pawn.ShotLooks[Kenta] = (false, true, 0f, false);
            pawn.ShotLooks[Yuka] = (true, false, .1f, false);
            pawn.ShotLooks[Naoki] = (false, false, 0f, false);
            yield return Capture("c1_column", 1.2f, pawn);
            CheckColumn(pawn, "c1", 4);
            GameText.Set(GameLanguage.English);
            yield return Capture("c2_column_english", 1f, pawn);
            GameText.Set(GameLanguage.Chinese);

            // Kenta talking over the radio; Yuka quiet.
            pawn.ShotLooks[Kenta] = (false, true, .12f, true);
            pawn.ShotLooks[Yuka] = (true, false, 0f, false);
            yield return Capture("c3_radio_talking", 1f, pawn);

            // Yuka out of the gate, Naoki gone from the game.
            rows = new List<LocalSession.Mate>
            {
                Row(Miho, 1, LocalSession.MateState.Alive), Row(Kenta, 2, LocalSession.MateState.Alive),
                Row(Yuka, 3, LocalSession.MateState.Escaped), Row(Naoki, 4, LocalSession.MateState.Left),
            };
            session.TestMates(rows);
            pawn.ShotLooks[Kenta] = (false, false, 0f, false);
            yield return Capture("c4_escaped_offline", 1f, pawn);
            CheckColumn(pawn, "c4", 4);
            GameText.Set(GameLanguage.English);
            yield return Capture("c5_escaped_offline_english", 1f, pawn);
            GameText.Set(GameLanguage.Chinese);

            // Kenta dragged into the tansu in the zashiki: the blood seeps out from under it. Looking away first.
            int box = -1;
            for (int i = 0; i < session.Containers.Length; i++)
                if (session.Containers[i] && session.Containers[i].transform.parent && session.Containers[i].transform.parent.name == Holder)
                    box = i;
            Check(box >= 0, Holder + " found");
            if (box < 0)
            {
                Finish(language);
                yield break;
            }
            Check(session.BloodSpot(box, out var near, out var front, out var size), "where the blood lies under " + Holder);
            // 2.6 m out in front of it, or short of whatever is in the way.
            float back = 2.6f;
            if (Physics.Raycast(near + Vector3.up * 1f + front * size.y, front, out var wall, back, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)) back = Mathf.Max(1.4f, wall.distance + size.y - .45f);
            var stand = near + front * back;
            float yaw = Mathf.Atan2(-front.x, -front.z) * Mathf.Rad2Deg;
            pawn.TestStandAt(stand, yaw + 180f);
            pawn.TestLook(0f, yaw + 180f);
            rows[1] = new LocalSession.Mate
            {
                Client = Kenta, Seat = 2, State = LocalSession.MateState.Alive, HasBody = true, Box = box, At = near,
                DiedAt = Time.unscaledTime - BloodPoolStart,
            };
            session.TestMates(new List<LocalSession.Mate>(rows));
            yield return Wait(1.5f);
            var pool = watch.TestPool(Kenta);
            Check(pool && pool.Box == box, "c6: a pool of blood under " + Holder);
            Check(!watch.TestAsked(Kenta), "c6: looking away, it is not seen");

            // Turned to it: seeping out, then spread, and seen.
            pawn.TestLook(24f, yaw);
            yield return Capture("c6_blood_seeping", .8f, pawn);
            Check(watch.TestAsked(Kenta), "c6: looked at for half a second, it is seen (reported to the server)");
            yield return Capture("c7_blood_spread", 6f, pawn);
            if (pool)
                Check(pool.transform.localScale.z > size.y * .95f, "c7: spread out in front (" + pool.transform.localScale.z.ToString("0.00") +
                    " of " + size.y.ToString("0.00") + " m)");

            // The server says Kenta is found: the card turns over (caught half way), then the funeral photo.
            rows[1].State = LocalSession.MateState.Dead;
            session.TestMates(new List<LocalSession.Mate>(rows));
            yield return Capture("c8_turning", .32f, pawn);
            Check(pawn.ShotTurned(Kenta), "c8: Kenta's card turns over");
            yield return Capture("c9_funeral_photo", 1.2f, pawn);
            GameText.Set(GameLanguage.English);
            yield return Capture("c10_funeral_photo_english", 1f, pawn);
            GameText.Set(GameLanguage.Chinese);

            // Miho executed where she stood: found, no blood under a box.
            rows[0] = new LocalSession.Mate
            {
                Client = Miho, Seat = 1, State = LocalSession.MateState.Dead, HasBody = true, Box = -1, At = stand,
                DiedAt = Time.unscaledTime,
            };
            pawn.ShotLooks.Remove(Miho);
            session.TestMates(new List<LocalSession.Mate>(rows));
            yield return Capture("c11_two_dead", 1.4f, pawn);
            Check(!watch.TestPool(Miho), "c11: no pool for one who lies on the floor");
            CheckColumn(pawn, "c11", 4);

            // The yamabushi's notes once he is emptied (the user 2026-12-03: "放屏幕中间并改一下布局 不挡住任务或者队友UI"):
            // in the middle, clear of the task panel and of every card with its talk bars, the paper's edge counted.
            var corpse = session.Corpse;
            Check(corpse != null, "c12: the yamabushi is in the Genkan");
            if (corpse != null)
            {
                session.TestMates(new List<LocalSession.Mate>
                {
                    Row(Miho, 1, LocalSession.MateState.Alive), Row(Kenta, 2, LocalSession.MateState.Alive),
                    Row(Yuka, 3, LocalSession.MateState.Alive), Row(Naoki, 4, LocalSession.MateState.Alive),
                });
                pawn.ShotLooks[Miho] = (true, false, 0f, false);
                pawn.ShotLooks[Kenta] = (false, true, .12f, true);
                pawn.ShotLooks[Yuka] = (true, false, .1f, false);
                pawn.ShotLooks[Naoki] = (false, false, 0f, false);
                var middle = corpse.Collider.bounds.center;
                NetworkPlayer.ShotAimUnfocused = true;
                Debug.Log("[TeamShots] the window is " + (Application.isFocused ? "focused" : "not focused (the aim is counted anyway)"));
                Face(pawn, corpse.Stand.position, middle);
                yield return Wait(.6f);
                Check(pawn.TestSpillCorpse(), "c12: E on the yamabushi");
                yield return Wait(1.2f);
                Face(pawn, corpse.Stand.position + (corpse.Stand.position - middle).normalized * .6f, middle + Vector3.down * .35f);
                yield return Capture("c12_notes", 1f);
                CheckNotes(pawn, "c12");
                GameText.Set(GameLanguage.English);
                yield return Capture("c13_notes_english", 1f);
                CheckNotes(pawn, "c13");
                GameText.Set(GameLanguage.Chinese);
                NetworkPlayer.ShotAimUnfocused = false;
            }

            Finish(language);
        }

        // Stands the pawn on `feet` looking at the point (as ItemShots does).
        private static void Face(NetworkPlayer pawn, Vector3 feet, Vector3 point)
        {
            var look = Quaternion.LookRotation(point - (feet + Vector3.up * 1.5f)).eulerAngles;
            pawn.TestStandAt(feet, look.y);
            pawn.TestLook(Mathf.DeltaAngle(0f, look.x), look.y);
        }

        private void CheckNotes(NetworkPlayer pawn, string shot)
        {
            bool up = pawn.ShotNotes(out var paper);
            Check(up && pawn.TestReadingCorpse, shot + ": his notes are up while he is looked at");
            if (!up) return;
            Check(Mathf.Abs(paper.center.x - Screen.width / 2f) < 2f && Mathf.Abs(paper.center.y - Screen.height / 2f) < 2f,
                shot + ": the notes sit in the middle of the screen");
            Check(paper.xMin > pawn.ShotTaskPanelRight, shot + ": clear of the task panel (paper from " + paper.xMin.ToString("0") +
                ", panel to " + pawn.ShotTaskPanelRight.ToString("0") + ")");
            var cards = pawn.ShotCards;
            float column = Screen.width;
            foreach (var card in cards) column = Mathf.Min(column, card.xMin - NetworkPlayer.ShotTalkReach);
            Check(cards.Count == 4 && paper.xMax < column, shot + ": clear of the 4 cards and their talk bars (paper to " +
                paper.xMax.ToString("0") + ", column from " + column.ToString("0") + ")");
            Check(paper.yMin > 0f && paper.yMax < Screen.height, shot + ": all on the screen (" + paper.yMin.ToString("0") + " to " +
                paper.yMax.ToString("0") + " of " + Screen.height + ")");
            // His last cry over his dried blood (the user's draft, 2026-12-03: "山伏的暗红色的血迹").
            Check(NetworkPlayer.ShotNotesBlood, shot + ": the dried blood is on the notes (Resources/UI/ui_bloodmark)");
        }

        // OccupiedOpening's hand-over and the start of the seeping (BloodPool.StartAfter): it starts at once.
        private const float BloodPoolStart = 2.4f;

        private void Finish(GameLanguage language)
        {
            GameText.Set(language);
            Debug.Log("[TeamShots] done, " + (failed == 0 ? "all checks passed" : failed + " checks FAILED") + ", pictures in " + folder);
            Application.Quit();
        }
    }
}
#endif
