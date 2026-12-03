using HakoOnna.Localization;
using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    public sealed partial class NetworkPlayer
    {
        private bool aimedSafe, safePanel;
        private string digits = "";
        private Vector3 SafeLook => Quaternion.Euler(pitch,yaw,0) * Vector3.forward;

        private bool AimsAtSafe(Vector3 direction) =>
            float.IsFinite(direction.sqrMagnitude) && Mathf.Abs(direction.sqrMagnitude-1) < .01f &&
            SightRay(transform.position + Vector3.up * CurrentEyeHeight,direction,out var hit,config.SearchReach,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(session.Safe.transform);

        private void OpenSafe()
        {
            safePanel = true;
            digits = "";
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CloseSafe()
        {
            safePanel = false;
            Cursor.lockState = Application.isFocused ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !Application.isFocused;
        }

        private void DrawSafePrompt()
        {
            double wait = session.Safe.LockUntil - NetworkManager.ServerTime.Time;
            string label = wait > 0 ? GameText.Get("safe.locked", wait) : GameText.Get(!session.Safe.Open ? "safe.enterCode" :
                session.Safe.KeyTaken ? "safe.empty" : "safe.takeKey");
            HudSkin.Prompt(label);
        }

        // The dial: four cells for the digits (typed into a box nobody sees), 开锁 and 关闭 under them.
        private void DrawSafe()
        {
            if (session.Safe.Open || session.Safe.LockUntil > NetworkManager.ServerTime.Time) { CloseSafe(); return; }
            HudSkin.Bar(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, .45f));
            var box = new Rect(Screen.width / 2f - HudSkin.Px(280), Screen.height / 2f - HudSkin.Px(170), HudSkin.Px(560), HudSkin.Px(340));
            HudSkin.Panel(box);
            HudSkin.TextFit(new Rect(box.x + HudSkin.Px(24), box.y + HudSkin.Px(30), box.width - HudSkin.Px(48), HudSkin.Px(40)),
                GameText.Get("safe.title"), 24f, HudSkin.Paper);
            float cell = HudSkin.Px(76), gap = HudSkin.Px(20), top = box.y + HudSkin.Px(100), tall = HudSkin.Px(100);
            float left = box.center.x - (cell * 4 + gap * 3) / 2;
            GUI.SetNextControlName("SafeCode");
            string entry = HudSkin.HiddenField(new Rect(left, top, cell * 4 + gap * 3, tall), digits, 4);
            GUI.FocusControl("SafeCode");
            if (entry != digits && System.Array.TrueForAll(entry.ToCharArray(),c => c >= '0' && c <= '9'))
            {
                digits = entry;
                session.Safe.SetDigit(digits.Length == 0 ? 0 : digits[digits.Length-1]-'0');
            }
            for (int i = 0; i < 4; i++)
                HudSkin.Cell(new Rect(left + i * (cell + gap), top, cell, tall), i < digits.Length ? digits[i].ToString() : "", i == digits.Length);
            var words = new Rect(box.center.x - HudSkin.Px(200), box.yMax - HudSkin.Px(96), HudSkin.Px(180), HudSkin.Px(56));
            bool submit = HudSkin.Word(words, GameText.Get("safe.unlock"), 28f) || (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return);
            if (submit && digits.Length == 4 && int.TryParse(digits,out int guess)) TryCodeRpc(guess,SafeLook);
            words.x = box.center.x + HudSkin.Px(20);
            if (HudSkin.Word(words, GameText.Get("safe.close"), 28f)) CloseSafe();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TryCodeRpc(int guess, Vector3 direction)
        {
            var safe = session.Safe;
            double now = NetworkManager.ServerTime.Time;
            if (searching >= 0 || explorer.Role != Role.Explorer || guess < 0 || guess > 9999 ||
                safe.Open || safe.LockUntil > now || !AimsAtSafe(direction)) return;
            // The code is the rules' (four different digits, MatchRules.Routes.cs); the safe's own only without one.
            bool correct = session.Rules.SafeCode >= 0 ? session.Rules.OpensSafe(guess) : safe.Matches(guess);
            if (!correct) session.Hear(transform.position, session.Rules.Hunt.SafeWrongEnergy);
            safe.Apply(correct,false,correct ? 0 : now + config.SafeLockSeconds);
            SafeChangedRpc(safe.Open,safe.KeyTaken,safe.LockUntil);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TakeKeyRpc(Vector3 direction)
        {
            var safe = session.Safe;
            if (!safe.Open || safe.KeyTaken || searching >= 0 || !AimsAtSafe(direction)) return;
            int slot = explorer.Receive(ItemKind.GateKey, selected.Value);
            if (slot < 0) return;
            safe.Apply(true,true,0);
            SyncGroundSlot(slot);
            SafeChangedRpc(true,true,0);
        }

        [Rpc(SendTo.NotServer)]
        private void SafeChangedRpc(bool open, bool taken, double until) => session.Safe.Apply(open,taken,until);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestSafeStateRpc() => SafeSnapshotRpc(session.Safe.Open,session.Safe.KeyTaken,session.Safe.LockUntil);

        [Rpc(SendTo.Owner)]
        private void SafeSnapshotRpc(bool open, bool taken, double until) => session.Safe.Apply(open,taken,until);
    }
}
