using System;
using HakoOnna.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace HakoOnna.Multiplayer
{
    // Esc during a match (UI proposal 5.4): a match online cannot stop, so this only lays a menu over it — 继续,
    // 设置, 离开这一局 — with the keys for the player's role underneath.
    internal sealed partial class GameMenu
    {
        private Label pauseHelp;

        private void BuildPause()
        {
            var page = NewPage(PageId.Pause, "hako-pause-page", true);
            var box = Box(page.root, "hako-pause");
            Text(box, "pause.title", "hako-heading");
            Text(box, "pause.note", "hako-note");
            var list = Box(box, "hako-menu");
            Word(page, list, "pause.resume", Pop);
            Word(page, list, "menu.settings", () => Push(PageId.Settings));
            Word(page, list, "pause.leave", ConfirmLeaveMatch);
            pauseHelp = Plain(box, "hako-help");
            // Every frame: the player may be taken while the menu is up, and spectate from then on.
            page.refresh.Add(() => pauseHelp.text = ControlsHelp());
        }

        private void OpenPause(Action onResume)
        {
            escapeFrame = Time.frameCount;
            if (stack.Count > 0) return;
            resume = onResume;
            Push(PageId.Pause);
        }

        private void ConfirmLeaveMatch()
        {
            ShowDialog(GameText.Get(session.IsRoomHost ? "pause.leaveHost" : "pause.leaveAsk"),
                ("pause.leaveYes", (Action)LeaveMatch), ("dialog.cancel", (Action)null));
        }

        private void LeaveMatch()
        {
            if (session.InRoom)
            {
                // The scenes load again and the main menu comes back.
                session.LeaveRoom();
                return;
            }
            // A quick launch: back to the developers' panel in the same house.
            resume = null;
            Reset();
            session.LeaveRoom();
        }

        // The keys for what the player is now: her, a spectator or an explorer.
        private string ControlsHelp()
        {
            var pawn = LocalPawn();
            if (pawn && pawn.GetComponent<NetworkHider>()) return GameText.Get("hider.help");
            if (SpectatorView.Current) return GameText.Get("session.spectatorHelp");
            return GameText.Get("session.explorerHelp", session.Config.explorerMapKey) + "\n" + GameText.Get("session.itemHelp");
        }
    }
}
