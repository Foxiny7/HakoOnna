using System.Collections.Generic;
using System.Linq;
using HakoOnna.Art;
using HakoOnna.Localization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HakoOnna.Multiplayer
{
    // What a taken explorer sees from then on (Docs/HakoOnna_Spectator_Design.md). Like Lethal Company and R.E.P.O.:
    // the camera that was theirs follows a living teammate from behind and above their head, turned with the mouse;
    // ← → or the mouse buttons change teammate. The ears sit on the watched teammate's head, so the dead hear what that
    // teammate hears, from where they stand.
    // Nothing secret reaches this client: the teammates' pawns are on every client already, and the server forwards
    // only what the watched teammate gets (her rolls, a grab within 12 m of them). Her container is never sent.
    internal sealed class SpectatorView : MonoBehaviour
    {
        internal static SpectatorView Current { get; private set; }

        // Presentation numbers, not rules. The orbit: how far behind the head, how high above the eyes it turns,
        // the pitch range (positive looks down), and the ball that keeps it out of walls, ceilings, closed doors and
        // furniture. The pitch stops at 40° so that it stays under the ceilings it is pushed against.
        internal const float Distance = 1.9f, HeadClearance = .12f, Radius = .2f;
        internal const float MinPitch = -25f, MaxPitch = 40f, StartPitch = 15f;
        // Black for the death card after the grab's own blackout, then the fade into the first teammate; a short
        // fade on every later change of teammate.
        private const float CardSeconds = 1.4f, FadeSeconds = .8f, SwitchFadeSeconds = .35f;

        // The five looks in ExplorerVisual.Names order, by their given names (art bible 6.1) in the current language:
        // explorer.<Name> in the zh / en table.
        internal static string[] DisplayNames => ExplorerVisual.Names.Select((_, i) => UiText.Explorer(i)).ToArray();

        private LocalSession session;
        private string cardKey = "spectator.taken";
        private GameConfig config;
        private Camera view;
        private Transform ears;
        private NetworkPlayer target;
        private Vector3 pivot;
        private float yaw, pitch = StartPitch, distance = Distance;
        private float cardUntil, fadeStart, fadeSeconds;
        private readonly RaycastHit[] hits = new RaycastHit[16];

        internal NetworkPlayer Target => target;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal int HeardRolls { get; private set; }
        internal bool Carded => Time.unscaledTime >= cardUntil;
#endif

        // The owner's pawn is being removed after the grab: keep its camera (with its post-processing and the house
        // ambience on it), drop everything else that hung from it, and start watching the teammate nearest to where
        // they were taken.
        // `card`: the line on the black card (a table key): taken by her, or out of the gate.
        internal static SpectatorView Begin(LocalSession session, Camera camera, Vector3 takenAt, string card = "spectator.taken")
        {
            var root = new GameObject("Spectator");
            var spectator = root.AddComponent<SpectatorView>();
            spectator.session = session;
            spectator.cardKey = card;
            spectator.config = session.Config;
            spectator.view = camera;
            camera.transform.SetParent(root.transform, true);
            for (int i = camera.transform.childCount - 1; i >= 0; i--)
                Destroy(camera.transform.GetChild(i).gameObject);
            if (camera.TryGetComponent<AudioListener>(out var own)) own.enabled = false;
            spectator.ears = new GameObject("Ears", typeof(AudioListener)).transform;
            spectator.ears.SetParent(root.transform, false);
            spectator.ears.position = camera.transform.position;
            spectator.cardUntil = Time.unscaledTime + CardSeconds;
            spectator.fadeStart = spectator.cardUntil;
            spectator.fadeSeconds = FadeSeconds;
            spectator.pivot = takenAt;
            spectator.SetTarget(Nearest(Living(), takenAt));
            Current = spectator;
            if (!Application.isBatchMode)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            return spectator;
        }

        // Every explorer still in the house, in a fixed order: by look, which every client knows.
        internal static List<NetworkPlayer> Living() =>
            FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None)
                .Where(p => p && p.IsSpawned && !p.IsOwner && !p.Taken)
                .OrderBy(p => p.Character).ThenBy(p => p.OwnerClientId).ToList();

        private static NetworkPlayer Nearest(List<NetworkPlayer> living, Vector3 point) =>
            living.OrderBy(p => (p.transform.position - point).sqrMagnitude).FirstOrDefault();

        // The next one along the list, wrapping round; from no one, the first (forward) or the last (back).
        internal static int Next(int index, int count, int direction)
        {
            if (count <= 0) return -1;
            if (index < 0 || index >= count) return direction >= 0 ? 0 : count - 1;
            return ((index + (direction >= 0 ? 1 : -1)) % count + count) % count;
        }

        private void Step(int direction)
        {
            var living = Living();
            int next = Next(living.IndexOf(target), living.Count, direction);
            SetTarget(next >= 0 ? living[next] : null);
        }

        private void SetTarget(NetworkPlayer next)
        {
            if (next == target && next) return;
            target = next;
            if (!target) return;
            pivot = target.Head + Vector3.up * HeadClearance;
            yaw = target.transform.eulerAngles.y;
            pitch = StartPitch;
            distance = Distance;
            if (Time.unscaledTime >= cardUntil)
            {
                fadeStart = Time.unscaledTime;
                fadeSeconds = SwitchFadeSeconds;
            }
            // The server sends this client what the watched teammate hears and sees nearby (LocalSession.Watch).
            target.WatchRpc();
        }

        private void Update()
        {
            var manager = NetworkManager.Singleton;
            if (!manager || !manager.IsListening || !session)
            {
                Destroy(gameObject);
                return;
            }
            // Gone (taken pawns go once the lid has shut, so the grab is seen to the end): on to whoever is nearest
            // to where they were.
            if (!target || !target.IsSpawned) SetTarget(Nearest(Living(), pivot));
            if (Time.unscaledTime < cardUntil || Application.isBatchMode) return;

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            // Esc opens the pause menu (GameMenu), which takes the mouse back when it closes.
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !GameMenu.TakesEscape)
                GameMenu.Pause();
            if (GameMenu.Open) return;
            bool locked = Cursor.lockState == CursorLockMode.Locked && Application.isFocused;
            if (!locked)
            {
                // The first click back in the window only takes the mouse again (the session menu has a button too).
                if (mouse != null && mouse.leftButton.wasPressedThisFrame && Application.isFocused &&
                    GUIUtility.hotControl == 0)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                return;
            }
            if ((keyboard != null && keyboard.rightArrowKey.wasPressedThisFrame) ||
                (mouse != null && mouse.leftButton.wasPressedThisFrame))
                Step(1);
            else if ((keyboard != null && keyboard.leftArrowKey.wasPressedThisFrame) ||
                (mouse != null && mouse.rightButton.wasPressedThisFrame))
                Step(-1);
            if (mouse != null)
            {
                var delta = GameSettings.Look(mouse.delta.ReadValue(), config);
                yaw = Mathf.Repeat(yaw + delta.x, 360f);
                pitch = Mathf.Clamp(pitch - delta.y, MinPitch, MaxPitch);
            }
        }

        // After the pawns have moved (NetworkTransform) and posed.
        private void LateUpdate()
        {
            if (!target)
            {
                if (ears && view) ears.SetPositionAndRotation(view.transform.position, view.transform.rotation);
                return;
            }
            var head = target.Head;
            float dt = Time.unscaledDeltaTime;
            pivot = Vector3.Lerp(pivot, head + Vector3.up * HeadClearance, 1f - Mathf.Exp(-14f * dt));
            var look = Quaternion.Euler(pitch, yaw, 0f);
            var back = look * Vector3.back;
            float clear = Clearance(target.gameObject.scene.GetPhysicsScene(), pivot, back, Distance, Radius, hits);
            // In at once when something comes between, back out gently when it has gone.
            distance = clear < distance ? clear : Mathf.MoveTowards(distance, clear, 2.5f * dt);
            if (view) view.transform.SetPositionAndRotation(pivot + back * distance, look);
            ears.SetPositionAndRotation(head, look);
        }

        // How far the camera can go from the pivot along `back` (up to `distance`) with a ball of `radius` round it,
        // never passing through a collider. Explorer capsules (live on the host) and triggers (ground items) don't
        // count. A ball that starts against something is checked by a ray, so a thin wall right behind the head still
        // stops it.
        internal static float Clearance(PhysicsScene physics, Vector3 pivot, Vector3 back, float distance, float radius,
            RaycastHit[] buffer)
        {
            float clear = distance;
            int count = physics.SphereCast(pivot, radius, back, buffer, distance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            bool started = false;
            for (int i = 0; i < count; i++)
            {
                if (IsExplorer(buffer[i].collider)) continue;
                if (buffer[i].distance <= 0f) started = true;
                else clear = Mathf.Min(clear, buffer[i].distance);
            }
            if (started)
            {
                count = physics.Raycast(pivot, back, buffer, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (!IsExplorer(buffer[i].collider))
                        clear = Mathf.Min(clear, Mathf.Max(0f, buffer[i].distance - radius));
            }
            return clear;
        }

        private static bool IsExplorer(Collider collider) => collider.GetComponentInParent<NetworkPlayer>();

        // Her roll, as the watched teammate heard it (NetworkPlayer.HearRoll): same side, same loudness.
        internal void HearRoll(byte sector, byte level)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HeardRolls++;
#endif
            if (!Application.isBatchMode) NetworkPlayer.PlayRollCue(config, ears.position, sector, level);
        }

        private void OnGUI()
        {
            // Under the pause menu (GameMenu) the card and the names go: drawn with OnGUI they would land on top of it.
            if (Application.isBatchMode || GameMenu.Open || (session && session.MatchOver)) return;
            UiText.Begin();
            GUI.depth = -1000;
            float now = Time.unscaledTime;
            float black = now < cardUntil ? 1f : 1f - Mathf.Clamp01((now - fadeStart) / fadeSeconds);
            if (black > 0f)
            {
                GUI.color = new Color(0f, 0f, 0f, black);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            float centre = Screen.width / 2f;
            if (now < cardUntil)
            {
                // 【建议】 the line; the settlement page uses 被带走 too (UI proposal 5.4).
                var card = new Rect(0, Screen.height * .44f, Screen.width, HudSkin.Px(84));
                HudSkin.Text(card, GameText.Get(cardKey), 40f, HudSkin.Paper);
                HudSkin.Line(centre - HudSkin.Px(240), card.yMax, HudSkin.Px(480), HudSkin.Faded(HudSkin.Red, .9f));
                return;
            }
            HudSkin.Fall(new Rect(0, Screen.height - HudSkin.Px(230), Screen.width, HudSkin.Px(230)), .6f);
            var line = new Rect(0, Screen.height - HudSkin.Px(150), Screen.width, HudSkin.Px(54));
            if (target)
            {
                HudSkin.Text(line, GameText.Get("spectator.watching", DisplayName(target.Character)), 34f, HudSkin.Paper);
                HudSkin.Line(centre - HudSkin.Px(200), line.yMax + HudSkin.Px(2), HudSkin.Px(400), HudSkin.Faded(HudSkin.Paper, .4f));
                HudSkin.Text(new Rect(0, line.yMax + HudSkin.Px(12), Screen.width, HudSkin.Px(32)), GameText.Get("spectator.switch"), 19f,
                    HudSkin.Faded(HudSkin.Paper, .65f));
            }
            else HudSkin.Text(line, GameText.Get("spectator.nobody"), 34f, HudSkin.Paper);
        }

        internal static string DisplayName(int character) => UiText.Explorer(character);

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }
    }
}
