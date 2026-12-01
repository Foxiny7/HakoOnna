using System;
using System.Collections.Generic;
using HakoOnna.Localization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HakoOnna.Multiplayer
{
    // The menus (Docs/HakoOnna_UI_Proposal.md 3, 5.4 and 8.5) in UI Toolkit: the main menu and its pages, the room before
    // a match, the pause menu during one, the settings and the notices. Pages are built here in code with every word
    // from the language table (GameText) and styled by Resources/HakoMenu.uss. Mouse and keyboard both work: ↑ ↓ (W S)
    // choose, ← → (A D) change a setting or move between seats, Enter takes it, Esc goes back.
    // Nothing here decides the game: rooms and matches are LocalSession's, settings GameSettings'. The quick test
    // launches (-hakoMode) get only the pause menu; their panel at the top left (LocalSession.OnGUI) stays.
    [DefaultExecutionOrder(-200)]   // the open menu reads Esc before the pawns do
    internal sealed partial class GameMenu : MonoBehaviour
    {
        private const string StyleResource = "HakoMenu";
        private const string ThemeResource = "HakoMenuTheme";
        private const string PrefsPrefix = "HakoOnna.Menu.";
        // The camcorder's date in the corner (UI proposal 3.2: late 1990s, an autumn night). 【占位】 the date itself.
        // Plain spaces: Share Tech Mono has no ideographic one.
        private const string CamcorderDate = "’98 10 24  23:47";

        internal static GameMenu Current { get; private set; }

        // A page is up: the pawns read no input, the HUDs drawn with OnGUI (which would land on top) stay away and the
        // cursor stays free.
        internal static bool Open => Current && Current.stack.Count > 0;

        // Esc is the menu's this frame: a page is up, or one just opened or closed.
        internal static bool TakesEscape => Current && (Current.stack.Count > 0 || Current.escapeFrame == Time.frameCount);

        // Esc during a match (the pawns call it): the pause menu over the game. `resume` runs when the player goes back
        // to the game; without one the cursor goes back to how it was. Without a menu (batch mode) the cursor is freed.
        internal static void Pause(Action resume = null)
        {
            var was = UnityEngine.Cursor.lockState;
            FreeCursor();
            if (Current && Current.ready)
                Current.OpenPause(resume ?? (() => LockCursor(was)));
        }

        internal static void Create(LocalSession session, bool quickLaunch)
        {
            if (Current) return;
            var holder = new GameObject("GameMenu");
            holder.SetActive(false);
            // The document first: it makes its root when enabled, and the menu's own OnEnable adds to that root.
            var document = holder.AddComponent<UIDocument>();
            var menu = holder.AddComponent<GameMenu>();
            menu.document = document;
            menu.session = session;
            menu.quick = quickLaunch;
            menu.Build();
            holder.SetActive(true);
        }

        private enum PageId { Loading, Main, Host, Join, Connecting, Lobby, Settings, Brightness, Credits, Pause, Dialog }

        private sealed class Item
        {
            internal VisualElement element;
            internal Action activate;     // Enter, a click
            internal Action<int> adjust;  // ← → : a setting, the seats
            internal TextField field;     // typed into: choosing it with the keys gives it the keyboard
            internal bool line;           // underlined (rows) rather than circled (words)
        }

        private sealed class Page
        {
            internal PageId id;
            internal VisualElement root;
            internal readonly List<Item> items = new List<Item>();
            internal int selected;
            internal Action back;         // Esc; null = close this page
            internal Action shown;        // each time it comes to the top
            internal Action hidden;       // each time it leaves the top
            internal Action update;       // each frame on top
            internal readonly List<Action> refresh = new List<Action>();   // values shown, set again each frame on top
            internal bool overGame;       // over the match (dimmed) instead of over the gate
        }

        private LocalSession session;
        private bool quick, ready, matchBegun;
        private UIDocument document;
        private VisualElement root, shade, dim, pageLayer, tagLayer;
        private Label date, version;
        private PenMark pen;
        private readonly Dictionary<PageId, Page> pages = new Dictionary<PageId, Page>();
        private readonly List<PageId> stack = new List<PageId>();
        private readonly List<KeyValuePair<TextElement, Func<string>>> texts = new List<KeyValuePair<TextElement, Func<string>>>();
        private int escapeFrame = -1, resumeFrame = -1;
        private Action resume, resuming;
        private MenuStage stage;
        private Texture2D shadeTexture;
        private string loadingKey = "menu.loading";

        private Page TopPage => stack.Count > 0 ? pages[stack[stack.Count - 1]] : null;
        private PageId? Base => stack.Count > 0 ? stack[0] : (PageId?)null;

        // ---- Building ----

        private void Build()
        {
            Current = this;
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "HakoMenuPanel";
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ThemeResource);
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 1f;
            settings.sortingOrder = 100;
            document.panelSettings = settings;

            root = new VisualElement { name = "HakoMenu", pickingMode = PickingMode.Ignore };
            root.AddToClassList("hako-root");
            var style = Resources.Load<StyleSheet>(StyleResource);
            if (style) root.styleSheets.Add(style);
            else Debug.LogWarning("[GameMenu] Resources/" + StyleResource + ".uss is missing.");

            shade = Layer("hako-shade");
            shadeTexture = ShadeTexture();
            shade.style.backgroundImage = new StyleBackground(shadeTexture);
            dim = Layer("hako-dim");
            tagLayer = Layer("hako-tags");
            date = new Label(CamcorderDate) { pickingMode = PickingMode.Ignore };
            date.AddToClassList("hako-date");
            root.Add(date);
            version = new Label { pickingMode = PickingMode.Ignore };
            version.AddToClassList("hako-version");
            Bind(version, () => GameText.Get("menu.version", Application.version));
            root.Add(version);
            pageLayer = Layer("hako-pages");
            pen = new PenMark { pickingMode = PickingMode.Ignore };
            root.Add(pen);

            BuildLoading();
            BuildMain();
            BuildHost();
            BuildJoin();
            BuildConnecting();
            BuildCredits();
            BuildLobby();
            BuildSettings();
            BuildBrightness();
            BuildPause();
            BuildDialog();

            GameText.Changed += Retext;
            if (!quick) Push(PageId.Loading);
            else ShowTop();
        }

        private void OnEnable() => Attach();

        private void Start() => Attach();

        // The document makes its root when it is enabled; ours goes inside it.
        private void Attach()
        {
            if (document && root != null && root.parent == null && document.rootVisualElement != null)
                document.rootVisualElement.Add(root);
        }

        private VisualElement Layer(string className)
        {
            var layer = new VisualElement { pickingMode = PickingMode.Ignore };
            layer.AddToClassList("hako-layer");
            layer.AddToClassList(className);
            root.Add(layer);
            return layer;
        }

        // The dark band behind the menu on the left third, fading out towards the middle (UI proposal 3.1).
        private static Texture2D ShadeTexture()
        {
            var texture = new Texture2D(256, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HakoMenuShade" };
            for (int x = 0; x < texture.width; x++)
            {
                float t = x / (texture.width - 1f);
                float a = .9f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.25f, 1f, t)));
                texture.SetPixel(x, 0, new Color(.004f, .005f, .008f, a));
            }
            texture.Apply(false, true);
            return texture;
        }

        private Page NewPage(PageId id, string className, bool overGame = false)
        {
            var page = new Page { id = id, root = new VisualElement(), overGame = overGame };
            page.root.AddToClassList("hako-page");
            page.root.AddToClassList(className);
            page.root.style.display = DisplayStyle.None;
            page.root.pickingMode = PickingMode.Ignore;
            pageLayer.Add(page.root);
            pages[id] = page;
            return page;
        }

        // A label whose text follows the language.
        private Label Text(VisualElement parent, string key, string className = null)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            if (className != null) label.AddToClassList(className);
            Bind(label, () => GameText.Get(key));
            parent.Add(label);
            return label;
        }

        private Label Plain(VisualElement parent, string className)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }

        private static VisualElement Box(VisualElement parent, string className)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList(className);
            parent.Add(box);
            return box;
        }

        private void Bind(TextElement element, Func<string> text)
        {
            texts.Add(new KeyValuePair<TextElement, Func<string>>(element, text));
            element.text = text();
        }

        private void Retext()
        {
            foreach (var pair in texts) pair.Key.text = pair.Value();
            pen.Restart();
        }

        // A word to choose (a menu entry, a button): circled in red when chosen.
        private Item Word(Page page, VisualElement parent, string key, Action activate, string className = "hako-word")
        {
            var label = new Label();
            label.AddToClassList(className);
            Bind(label, () => GameText.Get(key));
            parent.Add(label);
            return Hook(page, new Item { element = label, activate = activate });
        }

        private Item Hook(Page page, Item item)
        {
            int index = page.items.Count;
            page.items.Add(item);
            item.element.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (TopPage == page && item.element.enabledInHierarchy) Select(page, index, false);
            });
            if (item.field != null)
                item.field.RegisterCallback<FocusInEvent>(_ =>
                {
                    if (TopPage == page) Select(page, index, false);
                });
            else if (item.activate != null)
                item.element.RegisterCallback<ClickEvent>(evt =>
                {
                    if (TopPage != page || !item.element.enabledInHierarchy || evt.button != 0) return;
                    Select(page, index, false);
                    item.activate();
                });
            return item;
        }

        // ---- The stack of pages ----

        private void Push(PageId id)
        {
            var below = TopPage;
            if (below != null) below.hidden?.Invoke();
            stack.Add(id);
            var page = pages[id];
            page.selected = FirstEnabled(page, 0);
            ShowTop();
            page.shown?.Invoke();
        }

        private void Pop()
        {
            if (stack.Count == 0) return;
            var page = TopPage;
            stack.RemoveAt(stack.Count - 1);
            page.hidden?.Invoke();
            ShowTop();
            TopPage?.shown?.Invoke();
            if (stack.Count == 0) Resume();
        }

        // Everything closes; then `first` opens, if given.
        private void Reset(PageId? first = null)
        {
            var top = TopPage;
            stack.Clear();
            top?.hidden?.Invoke();
            resume = null;
            if (first.HasValue) Push(first.Value);
            else ShowTop();
        }

        // Back to the game. The pawn gets the mouse back on the next frame (Update), so the key that closed the menu
        // (Space, Enter) does nothing in the game as well.
        private void Resume()
        {
            resuming = resume;
            resume = null;
            resumeFrame = Time.frameCount;
        }

        private void ShowTop()
        {
            var top = TopPage;
            // A notice stays over the page it was opened on.
            var under = top != null && top.id == PageId.Dialog && stack.Count > 1 ? pages[stack[stack.Count - 2]] : null;
            foreach (var page in pages.Values)
                page.root.style.display = page == top || page == under ? DisplayStyle.Flex : DisplayStyle.None;
            if (top != null) top.root.BringToFront();
            bool any = top != null;
            var behind = under ?? top;
            bool overGame = behind != null && (behind.overGame || behind.id == PageId.Loading || !stage);
            // The brightness marks are drawn by the camera: nothing of the menu may darken them.
            bool clear = behind != null && behind.id == PageId.Brightness;
            root.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
            shade.style.display = any && !overGame && !clear ? DisplayStyle.Flex : DisplayStyle.None;
            dim.style.display = any && !clear && (overGame || top.id == PageId.Dialog) ? DisplayStyle.Flex : DisplayStyle.None;
            dim.EnableInClassList("hako-dim--black", behind != null && behind.id == PageId.Loading);
            bool atGate = any && !overGame && stage;
            date.style.display = atGate ? DisplayStyle.Flex : DisplayStyle.None;
            version.style.display = atGate && behind.id == PageId.Main ? DisplayStyle.Flex : DisplayStyle.None;
            // The names over their heads only with the room itself on top: a notice box would show them through.
            tagLayer.style.display = top != null && top.id == PageId.Lobby ? DisplayStyle.Flex : DisplayStyle.None;
            pen.Restart();
            if (any) FreeCursor();
        }

        private void Back()
        {
            var page = TopPage;
            if (page == null) return;
            if (page.back != null) page.back();
            else Pop();
        }

        // ---- Choosing with the keys and the mouse ----

        private static int FirstEnabled(Page page, int from)
        {
            for (int i = 0; i < page.items.Count; i++)
            {
                int at = (from + i) % page.items.Count;
                if (page.items[at].element.enabledSelf) return at;
            }
            return page.items.Count > 0 ? 0 : -1;
        }

        private void Select(Page page, int index, bool fromKeys)
        {
            if (index < 0 || index >= page.items.Count) return;
            var before = page.selected >= 0 && page.selected < page.items.Count ? page.items[page.selected] : null;
            if (fromKeys && before != null && before.field != null && before != page.items[index]) before.field.Blur();
            if (page.selected != index) pen.Restart();
            page.selected = index;
            var now = page.items[index];
            if (fromKeys && now.field != null) now.field.Focus();
        }

        private void Move(Page page, int step)
        {
            int count = page.items.Count;
            if (count == 0) return;
            int at = page.selected < 0 ? (step > 0 ? -1 : count) : page.selected;
            for (int i = 0; i < count; i++)
            {
                at = (at + step + count) % count;
                if (page.items[at].element.enabledSelf)
                {
                    Select(page, at, true);
                    return;
                }
            }
        }

        private static Item Chosen(Page page) =>
            page.selected >= 0 && page.selected < page.items.Count && page.items[page.selected].element.enabledSelf
                ? page.items[page.selected] : null;

        private bool Typing()
        {
            var focused = root.panel?.focusController?.focusedElement as VisualElement;
            return focused != null && (focused is TextField || focused.GetFirstAncestorOfType<TextField>() != null);
        }

        private void Update()
        {
            if (resuming != null && Time.frameCount > resumeFrame)
            {
                var action = resuming;
                resuming = null;
                if (stack.Count == 0) action();
            }
            Sync();
            if (stack.Count == 0)
            {
                pen.Place(null, false);
                return;
            }
            FreeCursor();
            var page = TopPage;
            foreach (var refresh in page.refresh) refresh();
            page.update?.Invoke();
            if (page != TopPage) return;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                bool typing = Typing();
                if (keyboard.escapeKey.wasPressedThisFrame && escapeFrame != Time.frameCount)
                {
                    escapeFrame = Time.frameCount;
                    Back();
                }
                else if (keyboard.upArrowKey.wasPressedThisFrame || !typing && keyboard.wKey.wasPressedThisFrame) Move(page, -1);
                else if (keyboard.downArrowKey.wasPressedThisFrame || !typing && keyboard.sKey.wasPressedThisFrame) Move(page, 1);
                else if (!typing && (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame)) Chosen(page)?.adjust?.Invoke(-1);
                else if (!typing && (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)) Chosen(page)?.adjust?.Invoke(1);
                else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame ||
                         !typing && keyboard.spaceKey.wasPressedThisFrame)
                    Chosen(page)?.activate?.Invoke();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                else if (keyboard.f1Key.wasPressedThisFrame && Base == PageId.Main && stack.Count == 1) DeveloperPanel(true);
#endif
            }
        }

        private void LateUpdate()
        {
            var page = TopPage;
            var item = page != null ? Chosen(page) : null;
            pen.Place(item?.element, item != null && item.line);
            pen.Tick(Time.unscaledDeltaTime);
            // The room has a framing of its own (its texts and seat list take both sides of the picture).
            if (stage) stage.Frame(stack.Contains(PageId.Lobby));
            if (page != null && page.id == PageId.Lobby || stack.Count > 1 && stack[stack.Count - 2] == PageId.Lobby)
                PlaceTags();
        }

        // What LocalSession did since the last frame: connected, the match began, the session is ending.
        private void Sync()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (developerPanel && Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame && !session.QuickRunning)
                DeveloperPanel(false);
#endif
            if (!ready || !session) return;
            if (session.Leaving)
            {
                if (Base != PageId.Loading)
                {
                    loadingKey = "menu.leaving";
                    Reset(PageId.Loading);
                }
                return;
            }
            if (!quick && session.QuickRunning)
            {
                // The developers' panel started a quick session: from here on this run behaves like a quick launch.
                quick = true;
                EndStage();
                Reset();
                return;
            }
            if (quick || !session.InRoom) return;
            var room = session.Room;
            if (room != null && room.Started)
            {
                if (!matchBegun)
                {
                    // The gate intro first, if the server runs one (GameMenu.Intro.cs); a client waits a moment for it.
                    if (WaitingForIntro()) return;
                    matchBegun = true;
                    if (!BeginIntro()) EndStage();
                    Reset();
                }
                return;
            }
            if (Base == PageId.Connecting && session.Connected && room != null)
                Reset(PageId.Lobby);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool developerPanel;

        // F1 on the main menu: the developers' panel (quick host / join, playing her, the solo grab test) over the
        // gate; F1 again brings the menu back.
        private void DeveloperPanel(bool on)
        {
            developerPanel = on;
            session.DebugPanel = on;
            if (on) Reset();
            else Reset(PageId.Main);
        }
#endif

        // ---- Called by LocalSession ----

        // The house has loaded: the stage outside the gate and the main menu, with what sent the player back, if anything.
        internal void HouseReady()
        {
            ready = true;
            if (quick)
            {
                Reset();
                return;
            }
            stage = MenuStage.Create(session);
            Reset(PageId.Main);
            var notice = LocalSession.TakeNotice();
            if (!string.IsNullOrEmpty(notice)) Notice(notice);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var shots = LocalSession.Argument("-hakoMenuShot");
            if (shots.Length > 0) StartCoroutine(Shots(shots));
            var introShots = LocalSession.Argument("-hakoIntroShot");
            if (introShots.Length > 0) StartCoroutine(IntroShots(introShots));
#endif
        }

        private void EndStage()
        {
            if (stage) stage.End();
            stage = null;
            foreach (var tag in tags) tag.RemoveFromHierarchy();
            tags.Clear();
        }

        // ---- Notices ----

        private Page dialog;
        private Label dialogText;
        private VisualElement dialogButtons;

        private void BuildDialog()
        {
            dialog = NewPage(PageId.Dialog, "hako-dialog-page");
            var box = Box(dialog.root, "hako-dialog");
            box.pickingMode = PickingMode.Position;
            dialogText = Plain(box, "hako-dialog-text");
            dialogButtons = Box(box, "hako-dialog-buttons");
        }

        // A message with buttons (table keys and what each does; the last one is also Esc).
        private void ShowDialog(string text, params (string key, Action action)[] buttons)
        {
            if (TopPage == dialog) Pop();
            dialogText.text = text;
            dialogButtons.Clear();
            dialog.items.Clear();
            foreach (var (key, action) in buttons)
            {
                var act = action;
                Word(dialog, dialogButtons, key, () =>
                {
                    if (TopPage == dialog) Pop();
                    act?.Invoke();
                }, "hako-word");
            }
            var last = buttons.Length > 0 ? buttons[buttons.Length - 1].action : null;
            dialog.back = () =>
            {
                Pop();
                last?.Invoke();
            };
            Push(PageId.Dialog);
        }

        private void Notice(string key) => ShowDialog(GameText.TryGet(key, out var text) ? text : key, ("dialog.ok", (Action)null));

        // ---- The cursor ----

        private static void FreeCursor()
        {
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        private static void LockCursor(CursorLockMode mode)
        {
            UnityEngine.Cursor.lockState = mode;
            UnityEngine.Cursor.visible = mode != CursorLockMode.Locked;
        }

        private void OnDestroy()
        {
            GameText.Changed -= Retext;
            if (Current == this) Current = null;
            if (shadeTexture) Destroy(shadeTexture);
            EndStage();
            if (document && document.panelSettings) Destroy(document.panelSettings);
        }

        // The local player's pawn, if they have one.
        private static NetworkObject LocalPawn()
        {
            var manager = NetworkManager.Singleton;
            return manager != null && manager.IsListening && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
        }

        // The red pen's mark around what is chosen (UI proposal 6: a circle around words, a stroke under rows),
        // drawn as if by hand each time the choice moves.
        private sealed class PenMark : VisualElement
        {
            private static readonly Color Red = new Color(.78f, .12f, .1f, .92f);
            private float drawn = 1f;
            private int seed;
            private bool line;
            private VisualElement target;

            internal PenMark()
            {
                AddToClassList("hako-pen");
                generateVisualContent += Draw;
            }

            internal void Restart()
            {
                drawn = 0f;
                seed++;
                MarkDirtyRepaint();
            }

            internal void Tick(float deltaTime)
            {
                if (drawn >= 1f) return;
                drawn = Mathf.Min(1f, drawn + deltaTime / .24f);
                MarkDirtyRepaint();
            }

            internal void Place(VisualElement element, bool underline)
            {
                if (element == null || element.panel == null || element.resolvedStyle.display == DisplayStyle.None)
                {
                    style.display = DisplayStyle.None;
                    target = null;
                    return;
                }
                if (element != target) Restart();
                target = element;
                line = underline;
                var box = element.worldBound;
                if (float.IsNaN(box.width) || box.width < 1f)
                {
                    style.display = DisplayStyle.None;
                    return;
                }
                float padX = underline ? 0f : 22f, padY = underline ? 0f : 10f;
                var origin = parent != null ? parent.worldBound.position : Vector2.zero;
                style.display = DisplayStyle.Flex;
                style.left = box.x - origin.x - padX;
                style.top = box.y - origin.y - padY;
                style.width = box.width + padX * 2f;
                style.height = box.height + padY * 2f;
            }

            private void Draw(MeshGenerationContext context)
            {
                var rect = contentRect;
                if (rect.width < 2f || drawn <= 0f) return;
                var paint = context.painter2D;
                paint.strokeColor = Red;
                paint.lineCap = LineCap.Round;
                paint.lineJoin = LineJoin.Round;
                var random = new System.Random(seed * 7919);
                float Jitter(float size) => ((float)random.NextDouble() * 2f - 1f) * size;
                paint.BeginPath();
                if (line)
                {
                    paint.lineWidth = 2.4f;
                    float y = rect.yMax - 3f, rise = Jitter(2.5f), wave = Jitter(1.2f);
                    const int Steps = 24;
                    int last = Mathf.Max(1, Mathf.RoundToInt(Steps * drawn));
                    for (int i = 0; i <= last; i++)
                    {
                        float t = i / (float)Steps;
                        var point = new Vector2(Mathf.Lerp(rect.xMin + 4f, rect.xMax - 4f, t),
                            y - rise * t + Mathf.Sin(t * 9f) * wave);
                        if (i == 0) paint.MoveTo(point);
                        else paint.LineTo(point);
                    }
                }
                else
                {
                    paint.lineWidth = 2.8f;
                    var centre = rect.center + new Vector2(Jitter(2f), Jitter(1.5f));
                    float a = rect.width * .5f, b = rect.height * .5f, tilt = Jitter(.05f), phase = Jitter(3f);
                    float start = Mathf.PI * (1.05f + Jitter(.08f));
                    float sweep = Mathf.PI * 2f + .55f;
                    const int Steps = 72;
                    int last = Mathf.Max(1, Mathf.RoundToInt(Steps * drawn));
                    for (int i = 0; i <= last; i++)
                    {
                        float t = i / (float)Steps;
                        float angle = start - sweep * t;
                        // A hand never closes the loop: it spirals in a little and runs on past the start.
                        float scale = 1.05f - .08f * t + .025f * Mathf.Sin(angle * 2f + phase);
                        var p = new Vector2(Mathf.Cos(angle) * a * scale, Mathf.Sin(angle) * b * scale);
                        p = new Vector2(p.x * Mathf.Cos(tilt) - p.y * Mathf.Sin(tilt), p.x * Mathf.Sin(tilt) + p.y * Mathf.Cos(tilt));
                        if (i == 0) paint.MoveTo(centre + p);
                        else paint.LineTo(centre + p);
                    }
                }
                paint.Stroke();
            }
        }
    }
}
