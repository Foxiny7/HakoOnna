using System.Collections.Generic;
using HakoOnna.Art;
using HakoOnna.Localization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace HakoOnna.Multiplayer
{
    public sealed partial class NetworkHider
    {
        // The crosshair takes the nearest highlighted box within this share of the screen's height (GhostSight.Pick;
        // the user, 2026-12-03: transfers without exact aiming).
        private const float SnapShare = .4f;
        // How far the mouse moves, in pixels, before the crosshair takes over from the box a number key chose.
        private const float StickyPixels = 12f;

        // The rooms on the bottom bar (HiderRoutes.ReachableRooms), what goes before each name, and at the bar's right end
        // the way to each other part of the house: where it leads and the crossing box to go by. Worked out per container.
        private readonly List<int> neighbours = new();
        private readonly List<string> badges = new();
        private readonly List<(int area, int gate)> exits = new();
        private readonly List<int> areas = new(), leads = new();
        private readonly HashSet<NetworkPlayer> hiddenOwners = new();
        private readonly List<Renderer> hiddenPlayers = new();
        private readonly List<Renderer> scannedParts = new();
        private NetworkList<int> busy;
        private int room = -1, held = -1, suggested = -1;
        private int[] steps, toward;
        private float pressedAt, suggestionUntil, orbit = -140, elevation = 48, zoom, moved, refusedUntil;
        private bool sticky;
        private Camera mapCamera;
        private Vector3 mapCenter;
        private AudioSource cues;
        private bool recovering;
        private Coroutine blend;
        private HouseGraph Graph => session.Routes;
        private HouseMapProxy Map => session.Map;
        private int Home => Graph.RoomOf(Current);
        private bool Mapping => mapCamera && mapCamera.enabled;

        private void Awake() => busy = new NetworkList<int>(null, NetworkVariableReadPermission.Owner);

        private void PlayCue(string cue)
        {
            if (!view || Application.isBatchMode) return;
            if (!cues) cues = view.gameObject.AddComponent<AudioSource>();
            cues.clip = Resources.Load<AudioClip>("Foley/Transfer_" + cue);
            cues.Play();
        }

        private void ResetViews(int next)
        {
            if (blend != null) { StopCoroutine(blend); blend = null; }
            if (Mapping) ShowMap(false);
            HideExplorers(false);
            room = held = -1;
            sticky = false;
            Graph.ReachableRooms(next, neighbours);
            Plan(next);
        }

        // Once per container: what goes before each room on the bar, and the chips at its right end, one for each other
        // part of the house with the nearest crossing box towards it (the user, 2026-12-03). In that box itself there is
        // no chip: the far end is one of the rooms on the bar then. A room beside hers that brings her closer to a chip's
        // box gets the chip's arrow.
        private void Plan(int box)
        {
            int count = Graph.containers.Length, home = Graph.RoomOf(box), area = Graph.AreaOf(box);
            if (steps == null || steps.Length != count) { steps = new int[count]; toward = new int[count]; }
            Graph.Transfers(box, steps);
            badges.Clear();
            exits.Clear();
            foreach (int n in neighbours)
                badges.Add(Link(home, n) == HouseGraph.LinkKind.Wall ? "" : Arrow(area, AreaOfRoom(n)));
            Graph.AreasAcross(box, areas);
            foreach (int there in areas)
            {
                int gate = Graph.NearestGate(box, there, steps);
                if (gate < 0 || gate == box) continue;
                exits.Add((there, gate));
                Graph.Transfers(gate, toward);
                for (int i = 0; i < neighbours.Count; i++)
                {
                    if (Link(home, neighbours[i]) != HouseGraph.LinkKind.Wall) continue;
                    int best = int.MaxValue;
                    for (int j = 0; j < count; j++)
                        if (Graph.RoomOf(j) == neighbours[i] && toward[j] >= 0 && Graph.CanTransfer(box, j)) best = Mathf.Min(best, toward[j]);
                    if (best < toward[box]) badges[i] += Arrow(area, there);
                }
            }
        }

        private int AreaOfRoom(int r) =>
            Graph.rooms[r].building == 1 ? HouseGraph.Storehouse : Graph.rooms[r].floor == 1 ? HouseGraph.UpperFloor : HouseGraph.GroundFloor;

        // ↑ upstairs, ↓ down to the ground floor, ⌂ out to the storehouse, ↩ back into the house (the old bar's symbols;
        // Noto Sans SC lacks ⌂ and ↩, Windows' system font draws them, see HakoOnna_Localization.md section 6).
        private static string Arrow(int from, int to) => to switch
        {
            HouseGraph.UpperFloor => "↑",
            HouseGraph.Storehouse => "⌂",
            _ => from == HouseGraph.Storehouse ? "↩" : "↓",
        };

        // Another part of the house in words: "前往二楼" on a chip and after a box over there, "通往二楼" after a
        // crossing box on her side (`leads`).
        private static string Towards(int from, int to, bool leads) => GameText.Get(to switch
        {
            HouseGraph.UpperFloor => leads ? "hider.leadsUp" : "hider.toUp",
            HouseGraph.Storehouse => leads ? "hider.leadsKura" : "hider.toKura",
            _ when from == HouseGraph.Storehouse => leads ? "hider.leadsMain" : "hider.toMain",
            _ => leads ? "hider.leadsDown" : "hider.toDown",
        });

        private HouseGraph.LinkKind Link(int a, int b)
        {
            Graph.TryGetLink(a,b,out var kind);
            return kind;
        }

        private void HideExplorers(bool hide)
        {
            if (!hide)
            {
                foreach (var renderer in hiddenPlayers) if (renderer) renderer.forceRenderingOff = false;
                hiddenPlayers.Clear();
                hiddenOwners.Clear();
                return;
            }
            // Every frame, not once per explorer: what an explorer takes into the hands or puts on the back while the view
            // is open is made then (NetworkPlayer.Hands.cs), and would float in the room on its own.
            foreach (var obj in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (obj.IsPlayerObject && obj.TryGetComponent<NetworkPlayer>(out var explorer))
                {
                    hiddenOwners.Add(explorer);
                    explorer.GetComponentsInChildren(true, scannedParts);
                    foreach (var renderer in scannedParts)
                        if (!renderer.forceRenderingOff) { renderer.forceRenderingOff = true; hiddenPlayers.Add(renderer); }
                }
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsServer)
                for (int i = 0; i < Graph.containers.Length; i++)
                {
                    bool available = session.Rules.CanHideIn(i);
                    if (available && busy.Contains(i)) busy.Remove(i);
                    else if (!available && !busy.Contains(i)) busy.Add(i);
                }
            if (!IsOwner || sight == null || Current < 0) return;
            if (room >= 0 && !session.Config.showExplorersInRoomView) HideExplorers(true);
            bool wait = readyAt.Value > NetworkManager.ServerTime.Time;
            if (recovering && !wait) PlayCue("Ready");
            recovering = wait;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            bool watched = Application.isFocused || Unattended;   // -hakoHiderShot (NetworkHider.Shots.cs)
#else
            bool watched = Application.isFocused;
#endif
            if (!watched || kb == null || mouse == null) { held = -1; return; }
            // Esc opens the pause menu (GameMenu) over her view; while it is up the keys are the menu's.
            if (kb.escapeKey.wasPressedThisFrame && !GameMenu.TakesEscape) { held = -1; GameMenu.Pause(SetCursor); return; }
            if (GameMenu.Open) { held = -1; return; }
            if (UpdateHunt(kb, mouse)) return;
            if (kb.tabKey.wasPressedThisFrame) ShowMap(!Mapping);
            for (int i = 0; i < neighbours.Count && i < 9; i++)
            {
                var key = kb[(Key)((int)Key.Digit1 + i)];
                int n = neighbours[i];
                if (key.wasPressedThisFrame) { held = n; pressedAt = Time.unscaledTime; }
                if (held != n) continue;
                if (session.Config.quickHopEnabled && key.isPressed && Time.unscaledTime - pressedAt >= session.Config.quickHopHoldSeconds)
                {
                    Available(n,out int nearest);
                    Request(nearest);
                    held = -1;
                }
                else if (key.wasReleasedThisFrame) { LookInto(n); held = -1; }
            }
            if (Mapping) { MapInput(kb,mouse); return; }
            // S or the right button: back to the view from her container (W/A/D went on 2026-12-03, the number keys do that).
            if (kb.sKey.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame) MoveView(Current,Current);
            if (blend != null) return;
            var look = mouse.delta.ReadValue();
            var delta = GameSettings.Look(look, session.Config);
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y,-85,85);
            view.rotation = Quaternion.Euler(pitch,yaw,0);
            if (sticky && (moved += look.magnitude) > StickyPixels) sticky = false;
            if (!sticky)
            {
                int target = sight.Pick(new Vector2(Screen.width,Screen.height) * .5f, Screen.height * SnapShare);
                if (target != hovered) { sight.Aim(Current,hovered,target); hovered = target; feedback = ""; }
            }
            if (kb.eKey.wasPressedThisFrame && hovered >= 0) Request(hovered);
        }

        // Free boxes in a room that one transfer reaches, and the nearest of them.
        private int Available(int targetRoom, out int nearest)
        {
            nearest = -1;
            int count = 0;
            float best = float.PositiveInfinity;
            for (int i = 0; i < Graph.containers.Length; i++)
            {
                if (i == Current || busy.Contains(i) || Graph.RoomOf(i) != targetRoom || !Graph.CanTransfer(Current,i)) continue;
                count++;
                float distance = (Graph.containers[i].transform.position - Graph.containers[Current].transform.position).sqrMagnitude;
                if (distance < best) { best = distance; nearest = i; }
            }
            return count;
        }

        private void Request(int target)
        {
            if (target < 0 || busy.Contains(target)) feedback = "hider.occupied";
            else if (recovering)
            {
                // E during the cooldown used to do nothing; the countdown under the crosshair flares instead (2026-12-03).
                refusedUntil = Time.unscaledTime + .6f;
                PlayCue("Denied");
            }
            else Transfer(target);
        }

        // A number key (the user, 2026-12-03, option A): the room's view with the free box there nearest her already
        // chosen, so E takes her there. Moving the mouse hands the choice back to the crosshair.
        private void LookInto(int target)
        {
            EnterRoom(target);
            if (room != target) return;
            Available(target, out int nearest);
            if (nearest < 0) return;
            sight.Aim(Current, hovered, nearest);
            hovered = nearest;
            sticky = true;
            moved = 0f;
            feedback = "";
        }

        internal void EnterRoom(int target)
        {
            if (target != Home && !neighbours.Contains(target)) return;
            if (Mapping) ShowMap(false);
            var info = Graph.rooms[target];
            bool stairs = info.floor != Graph.rooms[room < 0 ? Home : room].floor;
            room = target;
            hovered = -1;
            sticky = false;
            HideExplorers(!session.Config.showExplorersInRoomView);
            sight.Show(Current,-1,room);
            if (blend != null) StopCoroutine(blend);
            var pos = info.vantage ? info.vantage.position : info.center + Vector3.up * 2.2f;
            var rot = info.vantage ? info.vantage.rotation : Quaternion.Euler(40,0,0);
            blend = StartCoroutine(BlendView(pos,rot,stairs));
        }

        private System.Collections.IEnumerator BlendView(Vector3 pos, Quaternion rot, bool stairs)
        {
            var start = view.position;
            var initial = view.rotation;
            float duration = session.Config.viewBlendSeconds;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float t = Mathf.SmoothStep(0,1,elapsed / duration);
                view.SetPositionAndRotation(Vector3.Lerp(start,pos,t) + Vector3.up * (stairs ? Mathf.Sin(Mathf.PI*t) : 0),
                    Quaternion.Slerp(initial,rot,t));
                yield return null;
            }
            view.SetPositionAndRotation(pos,rot);
            yaw = rot.eulerAngles.y;
            pitch = Mathf.DeltaAngle(0,rot.eulerAngles.x);
            yield return null;
            blend = null;
        }

        private void SetCursor()
        {
            bool free = GameMenu.Open || Mapping;
            Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = free;
        }

        internal void ShowMap(bool open)
        {
            if (!mapCamera)
            {
                mapCamera = new GameObject("Hider map camera").AddComponent<Camera>();
                mapCamera.transform.SetParent(transform,false);
                mapCamera.clearFlags = CameraClearFlags.SolidColor;
                mapCamera.backgroundColor = new Color(.025f,.032f,.04f);
                mapCamera.farClipPlane = 100;
                mapCamera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
                zoom = session.Config.mapOrbitDistance;
            }
            if (open && hovered >= 0) sight.Aim(Current,hovered,-1);
            if (open) Map.SetExplorerView(false);
            Map.Show(open);
            mapCamera.enabled = open;
            view.GetComponent<Camera>().enabled = !open;
            if (open)
            {
                Map.Explode(session.Config.mapFloorGap,session.Config.mapFloorGap);
                // Her own floor (the ground floor with the storehouse), turned about her room (2026-12-03); Z/X/C still switch.
                Filter(Graph.rooms[Home].floor == 1 ? 1 : 0);
                var here = Map.roomAnchors[Home];
                if (here && here.gameObject.activeInHierarchy) mapCenter = here.position;
            }
            hovered = -1;
            sticky = false;
            SetCursor();
        }

        private void Filter(int floor)
        {
            Map.ShowGroup(0,floor != 1);
            Map.ShowGroup(1,floor != 0);
            Map.ShowGroup(2,floor != 1);
            Bounds bounds = default;
            bool first = true;
            foreach (var anchor in Map.roomAnchors)
                if (anchor && anchor.gameObject.activeInHierarchy)
                {
                    if (first) bounds = new Bounds(anchor.position,Vector3.zero);
                    else bounds.Encapsulate(anchor.position);
                    first = false;
                }
            mapCenter = bounds.center;
        }

        private void MapInput(Keyboard kb, Mouse mouse)
        {
            if (kb.zKey.wasPressedThisFrame) Filter(0);
            if (kb.xKey.wasPressedThisFrame) Filter(1);
            if (kb.cKey.wasPressedThisFrame) Filter(2);
            if (mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                orbit += delta.x * .35f;
                elevation = Mathf.Clamp(elevation - delta.y * .35f,15,85);
            }
            zoom = Mathf.Clamp(zoom - mouse.scroll.ReadValue().y * .025f,10,70);
            var rot = Quaternion.Euler(elevation,orbit,0);
            mapCamera.transform.SetPositionAndRotation(mapCenter - rot * Vector3.forward * zoom,rot);
            var ray = mapCamera.ScreenPointToRay(mouse.position.ReadValue());
            hovered = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < Map.containerMarkers.Length; i++)
            {
                var marker = Map.containerMarkers[i];
                if (!marker.gameObject.activeInHierarchy) continue;
                bool reachable = Graph.CanTransfer(Current,i) && !busy.Contains(i);
                Map.Tint(i,i == Current ? Color.red : !reachable ? Color.gray :
                    Graph.TransferKind(Current,i) switch { 0 => Color.yellow, 1 => Color.green, _ => Color.cyan });
                if (marker.bounds.IntersectRay(ray,out float d) && d < nearest) { nearest = d; hovered = i; }
            }
            // The middle button's room view went with W/A/D on 2026-12-03: the number keys do that.
            if (mouse.leftButton.wasPressedThisFrame && hovered >= 0 && hovered != Current)
            {
                if (Graph.CanTransfer(Current,hovered)) Request(hovered);
                else
                {
                    feedback = "hider.notAdjacent";
                    suggested = Toward(hovered);
                    suggestionUntil = Time.unscaledTime + 1;
                }
            }
        }

        // For a box out of reach on the map: the room (her own, or one on the bar) holding a box she can go to that is a
        // transfer closer to it. Its name lights up on the map for a second.
        private int Toward(int target)
        {
            if (toward == null || toward.Length != Graph.containers.Length) toward = new int[Graph.containers.Length];
            Graph.Transfers(target, toward);
            int best = -1, fewest = toward[Current];
            for (int j = 0; j < Graph.containers.Length; j++)
                if (toward[j] >= 0 && toward[j] < fewest && Graph.CanTransfer(Current,j))
                {
                    fewest = toward[j];
                    best = Graph.RoomOf(j);
                }
            return best;
        }

        // A room across the stairs or the yard: only its crossing box is in reach, so the bar names that box.
        private string GateName(int targetRoom)
        {
            for (int i = 0; i < Graph.containers.Length; i++)
                if (Graph.RoomOf(i) == targetRoom && Graph.CanTransfer(Current,i)) return UiText.Box(Graph, i);
            return UiText.Room(Graph, targetRoom);
        }

        // Under the crosshair: the chosen box (room, kind, metres; a crossing box also says where it leads, a box over
        // there says where she would be), then the cooldown, which flares red when E is pressed during it (2026-12-03).
        private void DrawChoice()
        {
            float y = Screen.height * .5f + HudSkin.Px(30);
            if (hovered >= 0)
            {
                int metres = Mathf.RoundToInt(Vector3.Distance(sight.Centre(Current), sight.Centre(hovered)));
                string words = GameText.Get("hider.target", UiText.Box(Graph, hovered), metres);
                int here = Graph.AreaOf(Current), there = Graph.AreaOf(hovered);
                if (there != here) words = GameText.Get("hider.targetMore", words, Towards(here, there, false));
                else
                {
                    Graph.GateLeads(hovered, leads);
                    foreach (int area in leads) words = GameText.Get("hider.targetMore", words, Towards(here, area, true));
                }
                // On a dark strip like the edge markers: over a lit wall or a highlighted box the words were hard to read.
                var size = HudSkin.Size(words, 20f);
                var strip = new Rect((Screen.width - size.x) / 2 - HudSkin.Px(14), y, size.x + HudSkin.Px(28), size.y + HudSkin.Px(8));
                HudSkin.Bar(strip, HudSkin.Faded(HudSkin.Ink, .6f));
                HudSkin.Text(strip, words, 20f, HudSkin.Paper);
                y = strip.yMax + HudSkin.Px(4);
            }
            if (!recovering) return;
            string wait = GameText.Get("hider.wait", Mathf.CeilToInt((float)(readyAt.Value - NetworkManager.ServerTime.Time)));
            bool refused = Time.unscaledTime < refusedUntil;
            float large = refused ? 22f : 18f;
            var block = HudSkin.Size(wait, large);
            var under = new Rect((Screen.width - block.x) / 2 - HudSkin.Px(14), y, block.x + HudSkin.Px(28), block.y + HudSkin.Px(8));
            HudSkin.Bar(under, HudSkin.Faded(HudSkin.Ink, .6f));
            HudSkin.Text(under, wait, large, refused ? HudSkin.Red : HudSkin.Faded(HudSkin.Paper, .8f));
        }

        private void OnGUI()
        {
            // Under the pause menu (GameMenu) the HUD goes: drawn with OnGUI it would land on top of the menu.
            if (!IsSpawned || !IsOwner || sight == null || Current < 0 || GameMenu.Open || (session && session.MatchOver)) return;
            UiText.Begin();
            if (DrawHunt()) return;
            if (Mapping)
            {
                for (int i = 0; i < Map.roomAnchors.Length; i++)
                {
                    var anchor = Map.roomAnchors[i];
                    if (!anchor || !anchor.gameObject.activeInHierarchy) continue;
                    var p = mapCamera.WorldToScreenPoint(anchor.position + Vector3.up);
                    if (p.z <= 0) continue;
                    GUI.color = suggested == i && Time.unscaledTime < suggestionUntil ? Color.yellow : Color.white;
                    UiText.Tag(p.x, Screen.height - p.y, UiText.Room(Graph, i));
                }
                GUI.color = Color.white;
            }
            else
            {
                sight.DrawPeriphery();
                sight.DrawMarkers(Current,hovered);
                HudSkin.Aim(hovered >= 0);
                DrawChoice();
            }
            // Black and dark red, along the bottom (UI proposal 5.2): where she is, then the rooms she can go to with their
            // keys and, at the right end, the way to each other part of the house; then the keys. No box: the picture
            // darkens towards the bottom edge.
            float left = HudSkin.Px(56), wide = Screen.width - left * 2, top = Screen.height - HudSkin.Px(150);
            HudSkin.Fall(new Rect(0, Screen.height - HudSkin.Px(250), Screen.width, HudSkin.Px(250)), .9f);
            string here = UiText.Room(Graph, Home) + "  (" + Available(Home,out _) + ")";
            var row = new Rect(left, top, wide, HudSkin.Px(40));
            HudSkin.Text(row, here, 28f, HudSkin.Paper, TextAnchor.MiddleLeft);
            row.x += HudSkin.Size(here, 28f).x + HudSkin.Px(36);
            if (feedback.Length > 0)
            {
                string said = GameText.Get(feedback);
                HudSkin.Text(row, said, 22f, HudSkin.Red, TextAnchor.MiddleLeft);
                row.x += HudSkin.Size(said, 22f).x + HudSkin.Px(36);
            }
            // A talisman holds her in this container (rework 2.1): no transfer and no hunt until it burns away.
            if (session && session.SealedBox >= 0)
            {
                string held = GameText.Get("hider.sealed", Mathf.CeilToInt(session.SealLeft));
                HudSkin.Text(row, held, 22f, HudSkin.Red, TextAnchor.MiddleLeft);
                row.x += HudSkin.Size(held, 22f).x + HudSkin.Px(36);
            }
            // The countdown sits under the crosshair (DrawChoice); the map has no crosshair, so there it stays on this line.
            if (recovering && Mapping)
                HudSkin.Text(row, GameText.Get("hider.recovering", readyAt.Value - NetworkManager.ServerTime.Time), 20f,
                    HudSkin.Faded(HudSkin.Paper, .7f), TextAnchor.MiddleLeft);
            float rule = top + HudSkin.Px(46);
            HudSkin.Bar(new Rect(left, rule, wide, HudSkin.Px(1)), HudSkin.Faded(HudSkin.Paper, .16f));
            if (recovering)
                HudSkin.Bar(new Rect(left, rule - HudSkin.Px(1), wide * (1f - Mathf.Clamp01((float)((readyAt.Value - NetworkManager.ServerTime.Time) /
                    session.Config.ToRulesSettings().TransferCooldownSeconds))), HudSkin.Px(3)), HudSkin.Red);

            var ways = new string[neighbours.Count];
            var chips = new string[exits.Count];
            float all = 0f, space = HudSkin.Px(40), key = HudSkin.Px(24);
            for (int i = 0; i < neighbours.Count; i++)
            {
                int n = neighbours[i];
                ways[i] = Link(Home,n) == HouseGraph.LinkKind.Wall
                    ? $"{badges[i]}{UiText.Room(Graph, n)} ({Available(n,out _)})"
                    : badges[i] + GateName(n);
                all += key + HudSkin.Size(ways[i], 22f).x + space;
            }
            for (int i = 0; i < exits.Count; i++)
            {
                chips[i] = GameText.Get("hider.via", Towards(Graph.AreaOf(Current), exits[i].area, false), UiText.Box(Graph, exits[i].gate));
                all += HudSkin.Size(chips[i], 20f).x + space;
            }
            // All of them on one line: set smaller when there are many.
            float fit = all > wide ? wide / all : 1f, at = left;
            row = new Rect(left, rule + HudSkin.Px(10), wide, HudSkin.Px(38));
            for (int i = 0; i < neighbours.Count; i++)
            {
                int n = neighbours[i];
                bool shut = Available(n,out _) == 0 || recovering;
                var colour = Link(Home,n) == HouseGraph.LinkKind.Wall ? HudSkin.Paper : HudSkin.Pale;
                HudSkin.Text(new Rect(at, row.y, key, row.height), (i + 1).ToString(), 20f * fit,
                    HudSkin.Faded(HudSkin.Pale, shut ? .4f : 1f), TextAnchor.MiddleLeft, HudSkin.Face.Mono);
                HudSkin.Text(new Rect(at + key * fit, row.y, wide, row.height), ways[i], 22f * fit,
                    HudSkin.Faded(colour, shut ? .32f : 1f), TextAnchor.MiddleLeft);
                at += (key + HudSkin.Size(ways[i], 22f).x + space) * fit;
            }
            // The chips from the right end inwards, quieter than the rooms: no key, they say which box to go by.
            float end = left + wide;
            for (int i = chips.Length - 1; i >= 0; i--)
            {
                float width = HudSkin.Size(chips[i], 20f).x * fit;
                end -= width;
                HudSkin.Text(new Rect(end, row.y, width + HudSkin.Px(8), row.height), chips[i], 20f * fit,
                    HudSkin.Faded(HudSkin.Pale, .75f), TextAnchor.MiddleLeft);
                end -= space * fit;
            }
            HudSkin.TextFit(new Rect(left, Screen.height - HudSkin.Px(46), wide, HudSkin.Px(30)),
                GameText.Get(Mapping ? "hider.mapHelp" : "hider.help"), 16f, HudSkin.Faded(HudSkin.Paper, .5f),
                TextAnchor.MiddleLeft, HudSkin.Face.Sans);
        }
    }
}
