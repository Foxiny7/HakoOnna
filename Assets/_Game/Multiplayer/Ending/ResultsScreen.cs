using HakoOnna.Localization;
using HakoOnna.Rules;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The results page (rework 7.14, UI proposal 5.4), after the ending's picture (EndingCinematic): how the match
    // ended, how long it ran, and for each explorer who they played, what became of them and their rating, D to S.
    // Drawn with the HUD's own skin (HudSkin), over what is left of the ending's last frame. One way on: back to the
    // main menu (a room does not survive its match: leaving loads the house again, LocalSession.ReturnToMenu).
    internal sealed class ResultsScreen : MonoBehaviour
    {
        private const float FadeSeconds = .8f;

        private LocalSession session;
        private LocalSession.EndingInfo info;
        private float shown;

        internal static ResultsScreen Current { get; private set; }

        internal static ResultsScreen Show(LocalSession session, LocalSession.EndingInfo info)
        {
            if (Application.isBatchMode) return null;
            if (Current) Destroy(Current.gameObject);
            var screen = new GameObject("ResultsScreen").AddComponent<ResultsScreen>();
            screen.session = session;
            screen.info = info;
            Current = screen;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return screen;
        }

        private void Update()
        {
            if (!session || session.Leaving)
            {
                Destroy(gameObject);
                return;
            }
            shown = Mathf.MoveTowards(shown, 1f, Time.unscaledDeltaTime / FadeSeconds);
        }

        private static string Clock(float seconds)
        {
            int whole = Mathf.Max(0, Mathf.RoundToInt(seconds));
            return (whole / 60).ToString("00") + ":" + (whole % 60).ToString("00");
        }

        private void OnGUI()
        {
            if (GameMenu.Open) return;
            UiText.Begin();
            GUI.depth = -950;
            var paper = HudSkin.Faded(HudSkin.Paper, shown);
            float centre = Screen.width / 2f;
            float wide = Mathf.Min(HudSkin.Px(1040), Screen.width - HudSkin.Px(80));
            float left = centre - wide / 2f;
            float y = Screen.height * .1f;

            // How it ended.
            HudSkin.Text(new Rect(0, y, Screen.width, HudSkin.Px(96)), GameText.Get("result.title." + info.Ending), 64f, paper);
            y += HudSkin.Px(100);
            HudSkin.Line(centre - HudSkin.Px(260), y, HudSkin.Px(520), HudSkin.Faded(HudSkin.Red, .9f * shown));
            y += HudSkin.Px(18);
            HudSkin.Text(new Rect(0, y, Screen.width, HudSkin.Px(36)), GameText.Get("result.line." + info.Ending), 22f,
                HudSkin.Faded(HudSkin.Paper, .8f * shown));
            y += HudSkin.Px(40);
            HudSkin.Text(new Rect(0, y, Screen.width, HudSkin.Px(30)), GameText.Get("result.time", Clock(info.Seconds)), 18f,
                HudSkin.Faded(HudSkin.Paper, .55f * shown));
            y += HudSkin.Px(64);

            // One line per explorer: who, what became of them, the rating.
            float row = Mathf.Min(HudSkin.Px(84), (Screen.height * .86f - y - HudSkin.Px(90)) / Mathf.Max(1, info.Rows.Length));
            HudSkin.Text(new Rect(left + wide - HudSkin.Px(160), y - HudSkin.Px(34), HudSkin.Px(160), HudSkin.Px(28)),
                GameText.Get("result.rating"), 17f, HudSkin.Faded(HudSkin.Paper, .5f * shown));
            foreach (var entry in info.Rows)
            {
                var line = new Rect(left, y, wide, row - HudSkin.Px(8));
                bool own = entry.Client == session.LocalId;
                HudSkin.Bar(line, own ? HudSkin.Faded(HudSkin.Red, .2f * shown) : HudSkin.Faded(Color.black, .35f * shown));
                float pad = HudSkin.Px(26);
                string who = UiText.Explorer(entry.Seat);
                HudSkin.Text(new Rect(line.x + pad, line.y, wide * .3f, line.height), who, 30f, paper, TextAnchor.MiddleLeft);
                if (!string.IsNullOrEmpty(entry.Name))
                    HudSkin.Text(new Rect(line.x + pad + wide * .2f, line.y, wide * .24f, line.height), entry.Name, 19f,
                        HudSkin.Faded(HudSkin.Paper, .6f * shown), TextAnchor.MiddleLeft);
                bool gone = entry.Fate == Fate.Taken || entry.Fate == Fate.Left;
                HudSkin.Text(new Rect(line.x + wide * .46f, line.y, wide * .2f, line.height), GameText.Get("result.fate." + entry.Fate), 24f,
                    HudSkin.Faded(gone ? HudSkin.Pale : HudSkin.Paper, shown), TextAnchor.MiddleLeft);
                if (entry.PersonalRoute)
                    HudSkin.Text(new Rect(line.x + wide * .62f, line.y, wide * .22f, line.height), GameText.Get("result.personal"), 18f,
                        HudSkin.Faded(HudSkin.Paper, .75f * shown), TextAnchor.MiddleLeft);
                HudSkin.Text(new Rect(line.xMax - HudSkin.Px(160), line.y, HudSkin.Px(160), line.height), entry.Rating.ToString(), 46f,
                    HudSkin.Faded(entry.Rating == Rating.S ? HudSkin.Red : HudSkin.Paper, shown));
                y += row;
            }

            if (shown < 1f) return;
            var button = new Rect(centre - HudSkin.Px(150), Screen.height * .88f, HudSkin.Px(300), HudSkin.Px(52));
            if (HudSkin.Word(button, GameText.Get("result.menu"), 26f))
            {
                UiSound.Play(UiSound.Cue.Slot);
                session.LeaveRoom();
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }
    }
}
