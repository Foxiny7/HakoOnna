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
        private readonly List<int> neighbours = new();
        private readonly HashSet<NetworkPlayer> hiddenOwners = new();
        private readonly List<Renderer> hiddenPlayers = new();
        private readonly List<Renderer> scannedParts = new();
        private NetworkList<int> busy;
        private int room = -1, held = -1, suggested = -1;
        private float pressedAt, suggestionUntil, orbit = -140, elevation = 48, zoom;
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
            int origin = Graph.RoomOf(next);
            Graph.Neighbours(origin, neighbours);
            neighbours.Sort((a,b) => Link(origin,a).CompareTo(Link(origin,b)));
        }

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
            if (!Application.isFocused || kb == null || mouse == null) { held = -1; return; }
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
                else if (key.wasReleasedThisFrame) { EnterRoom(n); held = -1; }
            }
            if (Mapping) { MapInput(kb,mouse); return; }
            if (kb.sKey.wasPressedThisFrame) MoveView(Current,Current);
            if (kb.aKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)
            {
                int count = neighbours.Count + 1;
                int index = (neighbours.IndexOf(room) + 1 + count + (kb.aKey.wasPressedThisFrame ? -1 : 1)) % count;
                EnterRoom(index == 0 ? Home : neighbours[index-1]);
            }
            if (kb.wKey.wasPressedThisFrame)
            {
                int next = -1;
                float best = 0;
                foreach (int n in neighbours)
                {
                    if (n == room) continue;
                    var direction = Vector3.ProjectOnPlane(Graph.rooms[n].center - view.position,Vector3.up);
                    float score = Vector3.Dot(view.forward,direction.normalized);
                    if (score > best) { best = score; next = n; }
                }
                if (next >= 0) EnterRoom(next);
            }
            if (blend != null) return;
            var delta = GameSettings.Look(mouse.delta.ReadValue(), session.Config);
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y,-85,85);
            view.rotation = Quaternion.Euler(pitch,yaw,0);
            int target = sight.Pick(new Vector2(Screen.width,Screen.height) * .5f);
            if (target != hovered) { sight.Aim(Current,hovered,target); hovered = target; feedback = ""; }
            if (kb.eKey.wasPressedThisFrame && hovered >= 0) Request(hovered);
        }

        private int Available(int targetRoom, out int nearest)
        {
            nearest = -1;
            int count = 0;
            float best = float.PositiveInfinity;
            for (int i = 0; i < Graph.containers.Length; i++)
            {
                if (i == Current || busy.Contains(i) || Graph.RoomOf(i) != targetRoom) continue;
                count++;
                float distance = (Graph.containers[i].transform.position - Graph.containers[Current].transform.position).sqrMagnitude;
                if (distance < best) { best = distance; nearest = i; }
            }
            return count;
        }

        private void Request(int target)
        {
            if (target < 0 || busy.Contains(target)) feedback = "hider.occupied";
            else if (!recovering) Transfer(target);
        }

        internal void EnterRoom(int target)
        {
            if (target != Home && !Graph.Adjacent(Home,target)) return;
            if (Mapping) ShowMap(false);
            var info = Graph.rooms[target];
            bool stairs = info.floor != Graph.rooms[room < 0 ? Home : room].floor;
            room = target;
            hovered = -1;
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
                Filter(2);
            }
            hovered = -1;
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
            if (mouse.middleButton.wasPressedThisFrame)
            {
                int target = Graph.RoomOf(hovered);
                if (target < 0)
                    for (int i = 0; i < Map.roomAnchors.Length; i++)
                    {
                        var anchor = Map.roomAnchors[i];
                        if (!anchor || !anchor.gameObject.activeInHierarchy) continue;
                        var size = Graph.rooms[i].size;
                        if (new Bounds(anchor.position,new Vector3(size.x,.2f,size.y)).IntersectRay(ray,out float d) && d < nearest)
                        { nearest = d; target = i; }
                    }
                if (target >= 0) EnterRoom(target);
            }
            if (mouse.leftButton.wasPressedThisFrame && hovered >= 0 && hovered != Current)
            {
                if (Graph.CanTransfer(Current,hovered)) Request(hovered);
                else
                {
                    feedback = "hider.notAdjacent";
                    suggested = neighbours.Find(n => Graph.Hops(n,Graph.RoomOf(hovered)) < Graph.Hops(Home,Graph.RoomOf(hovered)));
                    suggestionUntil = Time.unscaledTime + 1;
                }
            }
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
            }
            // Black and dark red, along the bottom (UI proposal 5.2): where she is, then the ways out with their keys,
            // then the keys. No box: the picture darkens towards the bottom edge.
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
            if (recovering)
                HudSkin.Text(row, GameText.Get("hider.recovering", readyAt.Value - NetworkManager.ServerTime.Time), 20f,
                    HudSkin.Faded(HudSkin.Paper, .7f), TextAnchor.MiddleLeft);
            float rule = top + HudSkin.Px(46);
            HudSkin.Bar(new Rect(left, rule, wide, HudSkin.Px(1)), HudSkin.Faded(HudSkin.Paper, .16f));
            if (recovering)
                HudSkin.Bar(new Rect(left, rule - HudSkin.Px(1), wide * (1f - Mathf.Clamp01((float)((readyAt.Value - NetworkManager.ServerTime.Time) /
                    session.Config.ToRulesSettings().TransferCooldownSeconds))), HudSkin.Px(3)), HudSkin.Red);

            var ways = new string[neighbours.Count];
            float all = 0f, space = HudSkin.Px(40), key = HudSkin.Px(24);
            for (int i = 0; i < neighbours.Count; i++)
            {
                int n = neighbours[i];
                var kind = Link(Home,n);
                string badge = kind switch { HouseGraph.LinkKind.Stairs => Graph.rooms[n].floor > Graph.rooms[Home].floor ? "↑" : "↓",
                    HouseGraph.LinkKind.Yard => Graph.rooms[n].building == 1 ? "⌂" : "↩", _ => "" };
                if (kind == HouseGraph.LinkKind.Wall && Graph.LeadsToward(Home,n,r => Graph.rooms[r].floor != Graph.rooms[Home].floor))
                    badge += Graph.rooms[Home].floor == 0 ? "↑" : "↓";
                if (kind == HouseGraph.LinkKind.Wall && Graph.LeadsToward(Home,n,r => Graph.rooms[r].building == 1)) badge += "⌂";
                ways[i] = $"{badge}{UiText.Room(Graph, n)} ({Available(n,out _)})";
                all += key + HudSkin.Size(ways[i], 22f).x + space;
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
            HudSkin.TextFit(new Rect(left, Screen.height - HudSkin.Px(46), wide, HudSkin.Px(30)),
                GameText.Get(Mapping ? "hider.mapHelp" : "hider.help"), 16f, HudSkin.Faded(HudSkin.Paper, .5f),
                TextAnchor.MiddleLeft, HudSkin.Face.Sans);
        }
    }
}
