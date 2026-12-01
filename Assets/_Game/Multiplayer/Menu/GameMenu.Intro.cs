using HakoOnna.Localization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HakoOnna.Rules;
#endif

namespace HakoOnna.Multiplayer
{
    // The gate intro's screen (GateIntro; UI proposal 4.1 and 10.8): black to fade through, the film bars, the
    // camcorder's date and the place in the corner near the end (explorers only), and what Space does. A layer of its
    // own under the menu's, so the pause menu (Esc during the intro) comes up over it; it is there only while an intro
    // runs. The intro itself starts here when the room says the match has begun.
    internal sealed partial class GameMenu
    {
        // 【占位】 Five minutes after the menu's (CamcorderDate). Plain spaces, as there.
        private const string IntroDate = "’98 10 24  23:52";
        // 【建议】 The bars at most this much of the screen's height each, top and bottom.
        private const float IntroBarHeight = 11f;
        // A client may hear that the match began a moment before the intro's times: this long it waits for them.
        private const float IntroGrace = 1f;
        private static readonly Color IntroOrange = new Color(1f, .59f, .16f);

        private GateIntro intro;
        private VisualElement introLayer, introTop, introBottom, introStamp, introBlack;
        private Label introPlace, introSkip;
        private float introWaitSince = -1f;

        // The match has begun (Sync): the intro, if the server runs one. False when there is none (the solo test, an
        // old house without its gate); then the stage simply goes.
        private bool BeginIntro()
        {
            if (session.Intro == null) return false;
            BuildIntroLayer();
            intro = GateIntro.Create(session, this, stage);
            if (!intro)
            {
                DropIntroLayer();
                return false;
            }
            // The stage is the intro's now: it ends it at black. The names over the heads go at once.
            stage = null;
            foreach (var tag in tags) tag.RemoveFromHierarchy();
            tags.Clear();
            return true;
        }

        // On a client, the room may say the match has begun before the intro's times are there (they are sent first, so
        // only if something went wrong): a second at most, then the match starts without it.
        private bool WaitingForIntro()
        {
            var manager = NetworkManager.Singleton;
            if (session.Intro != null || manager == null || manager.IsServer) return false;
            if (introWaitSince < 0f) introWaitSince = Time.unscaledTime;
            return Time.unscaledTime - introWaitSince < IntroGrace;
        }

        private void BuildIntroLayer()
        {
            DropIntroLayer();
            var holder = document ? document.rootVisualElement : null;
            if (holder == null) return;
            introLayer = new VisualElement { name = "HakoIntro", pickingMode = PickingMode.Ignore };
            // Styled as the menu is (the camcorder's date is the menu's), but outside it: the menu hides itself when no
            // page is up.
            introLayer.AddToClassList("hako-root");
            var style = Resources.Load<StyleSheet>(StyleResource);
            if (style) introLayer.styleSheets.Add(style);
            holder.Insert(0, introLayer);

            introTop = Bar(true);
            introBottom = Bar(false);

            introStamp = new VisualElement { pickingMode = PickingMode.Ignore };
            introStamp.style.position = Position.Absolute;
            introStamp.style.left = 140;
            introStamp.style.bottom = Length.Percent(IntroBarHeight + 3f);
            introLayer.Add(introStamp);
            var date = new Label(IntroDate) { pickingMode = PickingMode.Ignore };
            date.AddToClassList("hako-date");
            // In the column, not at the menu's place for it.
            date.style.position = Position.Relative;
            date.style.left = 0;
            date.style.top = 0;
            introStamp.Add(date);
            introPlace = new Label { pickingMode = PickingMode.Ignore };
            introPlace.style.fontSize = 26;
            introPlace.style.color = IntroOrange;
            introPlace.style.letterSpacing = 4;
            introPlace.style.marginTop = 6;
            introPlace.style.textShadow = new TextShadow { offset = Vector2.zero, blurRadius = 8f, color = new Color(1f, .43f, .08f, .75f) };
            introStamp.Add(introPlace);

            introSkip = new Label { pickingMode = PickingMode.Ignore };
            introSkip.style.position = Position.Absolute;
            introSkip.style.right = 140;
            introSkip.style.bottom = Length.Percent(4f);
            introSkip.style.fontSize = 24;
            introSkip.style.color = new Color(.78f, .76f, .72f, .8f);
            introSkip.style.textShadow = new TextShadow { offset = new Vector2(0f, 2f), blurRadius = 6f, color = new Color(0f, 0f, 0f, .85f) };
            introLayer.Add(introSkip);

            // Last, over everything of the intro's.
            introBlack = new VisualElement { pickingMode = PickingMode.Ignore };
            introBlack.AddToClassList("hako-layer");
            introBlack.style.backgroundColor = Color.black;
            introLayer.Add(introBlack);
            ShowIntro(0f, 0f, 0f, "");
        }

        private VisualElement Bar(bool top)
        {
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.position = Position.Absolute;
            bar.style.left = 0;
            bar.style.right = 0;
            if (top) bar.style.top = 0;
            else bar.style.bottom = 0;
            bar.style.backgroundColor = Color.black;
            introLayer.Add(bar);
            return bar;
        }

        private void DropIntroLayer()
        {
            introLayer?.RemoveFromHierarchy();
            introLayer = introTop = introBottom = introStamp = introBlack = null;
            introPlace = introSkip = null;
        }

        // GateIntro, each frame: how black the screen is (0-1), how far the bars are in, how much of the stamp shows, and
        // the line about skipping ("" for none).
        internal void ShowIntro(float black, float bars, float stamp, string skip)
        {
            if (introLayer == null) return;
            introBlack.style.opacity = black;
            introBlack.style.display = black > .001f ? DisplayStyle.Flex : DisplayStyle.None;
            var height = Length.Percent(IntroBarHeight * Mathf.Clamp01(bars));
            introTop.style.height = height;
            introBottom.style.height = height;
            introStamp.style.opacity = stamp;
            introStamp.style.display = stamp > .001f ? DisplayStyle.Flex : DisplayStyle.None;
            if (stamp > .001f)
            {
                var place = GameText.Get("intro.place");
                if (introPlace.text != place) introPlace.text = place;
            }
            if (introSkip.text != skip) introSkip.text = skip;
        }

        // GateIntro is gone: so is its layer.
        internal void EndIntro(GateIntro ended)
        {
            if (ended != intro) return;
            intro = null;
            DropIntroLayer();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Development builds: -hakoIntroShot <folder> hosts a room, seats this player (-hakoIntroSeat: 0-4 an explorer in
        // ExplorerVisual.Names order, 5 her; 0 when not given) and made-up players in every other seat, starts, saves a
        // picture of the intro every half second and one of the first moment of play, and quits. -hakoIntroSkip
        // <seconds>: everyone asks to skip at that point of the intro. Run it in a window, for example
        //   HakoOnna.exe -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -hakoIntroShot D:\shots -hakoIntroSeat 5
        private IEnumerator IntroShots(string folder)
        {
            Directory.CreateDirectory(folder);
            yield return Wait(3f);
            int.TryParse(LocalSession.Argument("-hakoIntroSeat"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int seat);
            seat = Mathf.Clamp(seat, 0, LobbyRules.GhostSeat);
            float skipAt = float.TryParse(LocalSession.Argument("-hakoIntroSkip"), NumberStyles.Float, CultureInfo.InvariantCulture,
                out float at) ? at : -1f;
            if (!session.HostRoom("Kenji", LocalSession.Port)) yield break;
            Reset(PageId.Lobby);
            yield return Wait(2.2f);
            session.Ask(LobbyRules.Ask.Seat, seat);
            yield return Wait(.5f);
            // Made-up players in the host's own room; gone again just before the pawns come, as nobody would take theirs.
            var extras = new List<ulong>();
            ulong id = 9001;
            for (int other = 0; other < LobbyRules.SeatCount; other++)
            {
                if (other == seat) continue;
                session.Room.Join(id, "Extra" + id);
                session.Room.TakeSeat(id, other);
                session.Room.SetReady(id, true);
                extras.Add(id++);
            }
            yield return Shot(folder, "000_lobby");
            session.Ask(LobbyRules.Ask.Start);
            var until = Time.realtimeSinceStartup + 10f;
            while (!intro && Time.realtimeSinceStartup < until) yield return null;
            if (!intro)
            {
                Debug.LogWarning("[GameMenu] Intro shots: no intro began.");
                Application.Quit();
                yield break;
            }
            var playing = intro;
            float next = 0f;
            bool asked = false;
            while (playing && playing.Playing)
            {
                var state = session.Intro;
                if (state != null && extras.Count > 0 && state.End - session.ServerNow < .5)
                {
                    foreach (var extra in extras) session.Room.Leave(extra);
                    extras.Clear();
                }
                if (!asked && skipAt >= 0f && playing.Shown >= skipAt)
                {
                    asked = true;
                    session.AskSkipIntro();
                    foreach (var extra in extras) session.SkipIntroFor(extra);
                }
                if (playing.Shown >= next)
                {
                    float shown = playing.Shown;
                    yield return Capture(folder, Mathf.RoundToInt(Mathf.Max(0f, shown) * 10f).ToString("000", CultureInfo.InvariantCulture));
                    next = Mathf.Floor(shown * 2f) / 2f + .5f;
                    continue;
                }
                yield return null;
            }
            yield return Wait(1.5f);
            yield return Capture(folder, "999_play");
            Debug.Log("[GameMenu] Intro shots saved in " + folder);
            Application.Quit();
        }

        // The frame as the player sees it, now.
        private static IEnumerator Capture(string folder, string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return null;
        }
#endif
    }
}
