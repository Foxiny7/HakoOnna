#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.IO;
using HakoOnna.Art;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;

namespace HakoOnna.Multiplayer
{
    // Development-build acceptance check. Activated explicitly with -hakoSmoke <report path>.
    [DefaultExecutionOrder(1000)]
    public sealed class LocalNetworkSmokeCheck : MonoBehaviour
    {
        [System.Serializable]
        private sealed class PlayerSnapshot
        {
            public ulong owner;
            public Vector3 position;
            public bool serverController;
        }

        [System.Serializable]
        private sealed class Report
        {
            public bool server;
            public bool client;
            public ulong localClient;
            public int peakPlayers;
            public float localDistance;
            public int activeCameras;
            public int hiderObjects, rolls, sector;
            public bool hiderOwner, transferChecks;
            public bool keptFull, swapped, contested;
            public int occupied, groundCount, held;
            public bool actor, sawOpen, sawClose, exchanged;
            public bool jumped, tired, recovered, doorClosed;
            public bool mapOpened, mapClosed, sawCrouch, sawStand, heardCrouchStep;
            public float lowestHeight, finalHeight;
            public bool firstTaken, spectating, pawnGone, spectatorSawGrab, sawVanish, sawDrag, watchSeen;
            public int spectatorRolls;
            public long watched = -1;
            public List<string> errors, shots;
            public List<PlayerSnapshot> players = new List<PlayerSnapshot>();
        }

        private readonly List<string> errors = new List<string>();
        private string reportPath;
        private int expectedPlayers;
        private float allConnectedAt = -1;
        private Vector3 localStart;
        private bool recordedStart;
        private bool reported;
        private bool hiderCheck, blockedTransfer, cooldownHeld, hiderPlaced;
        private int hiderStep, initialBox, expectedSector = -1;
        private int[] nearby;
        private bool groundCheck, keptFull, swapped, contested;
        private int groundStep;
        private ulong raceId;
        private Vector3 raceDirection;
        private bool containerCheck, positioned, actor, sawOpen, sawClose, exchanged, mapLooked;
        private int searchStep;
        private bool sawFaceToFace, sawBlack, sawBlackEnd;
        private float blackStart;
        private (Transform part, Vector3 position, Quaternion rotation)[] closedParts;
        private bool jumped, tired, recovered, doorOpened, doorClosed, nearDoor, jumpSent;
        private bool mapCheck, mapOpened, mapClosed, mapCaptured;
        private bool sawCrouch, sawStand, heardCrouchStep;
        private float lowestHeight = float.MaxValue, finalHeight;
        private Keyboard mapKeyboard;
        private Mouse mapMouse;
        private bool lookCheck, lookReady, lookLamp, lookWarm;
        private float lookZero = -1, lookYaw, lookSide = 1, lookClock = -1, lookOpen = -1, lookLitAt = -1;
        private float lookStepAt, filmSince = -1;
        private int lookStepFrame, filmSinceFrame;
        private Vector3 lookSpawn;
        private int lookStep, lookBox = -1;
        private float workShotFrom = -1;
        private bool spectateCheck, spectateReady, victimPlaced, survivorPlaced, victimSearching, survivorSearching;
        private bool firstTaken, spectatorSawGrab, sawVanish, sawDrag, watchSeen;
        private ulong victimId, survivorId;
        private long watched = -1;
        private int spectatePeak;
        private float vanishedAt = -1;
        private readonly List<string> shots = new List<string>();
        // Shots wait for LateUpdate: the arms, the lamp and the hands are placed in NetworkPlayer.LateUpdate.
        private readonly List<(Camera camera, string shot, System.Action check)> pendingShots =
            new List<(Camera, string, System.Action)>();
        // Client shots of the host's model: each in a window of seconds after the shared zero (the host moving the
        // client in front of it), taken once what it shows has held for `hold` seconds and a few frames, so a frame
        // hitch cannot catch a pose before it is applied. At the end of its window a shot is taken anyway and the
        // check says what is wrong.
        private static readonly (float from, float to, float hold, string shot)[] FilmShots =
        {
            (2f, 3.4f, .3f, "tp-stand"), (3.7f, 4.9f, .15f, "tp-walk"), (5.75f, 6.8f, .15f, "tp-strafe"),
            (7.4f, 8.7f, .4f, "tp-crouch"), (9f, 10.4f, .2f, "tp-crouchwalk"), (11.2f, 12.5f, .5f, "tp-lamp"),
            (13.1f, 14.1f, .4f, "tp-lampup")
        };
        // Then the host works for the client's camera (ActLook steps 3–13): kneeling at the Zashiki tansu while searching
        // it, a quick kneel for an item on the floor, reaching into the Butsuma tea cabinet. Each shot is taken once the
        // remote model shows it for `hold` seconds, or after `wait` seconds anyway (the check then says what is wrong).
        private static readonly (float wait, float hold, string shot)[] WorkShots =
        {
            (40f, .3f, "tp-search"), (25f, .1f, "tp-pickup"), (25f, .3f, "tp-cabinet")
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            var shot = LocalSession.Argument("-hakoVisionShot");
            if (!string.IsNullOrEmpty(shot))
            {
                var review = new GameObject("Ghost vision capture").AddComponent<LocalNetworkSmokeCheck>();
                review.enabled = false;
                review.StartCoroutine(review.CaptureVision(shot));
                DontDestroyOnLoad(review);
                return;
            }
            var path = LocalSession.Argument("-hakoSmoke");
            if (string.IsNullOrEmpty(path))
                return;

            var check = new GameObject("LocalNetworkSmokeCheck").AddComponent<LocalNetworkSmokeCheck>();
            check.reportPath = path;
            check.mapCheck = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hakoMapSmoke") >= 0;
            check.hiderCheck = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hakoHiderSmoke") >= 0;
            check.groundCheck = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hakoGroundSmoke") >= 0;
            check.containerCheck = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hakoContainerSmoke") >= 0;
            check.lookCheck = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hakoLookSmoke") >= 0;
            check.spectateCheck = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hakoSpectateSmoke") >= 0;
            check.expectedPlayers = int.Parse(LocalSession.Argument("-hakoSmokePlayers"));
            DontDestroyOnLoad(check);
        }

        private System.Collections.IEnumerator CaptureVision(string path)
        {
            Camera camera;
            while (!(camera = Camera.allCameras.FirstOrDefault(c => c.name == "HiderView" || c.name == "PlayerCamera")))
                yield return null;
            yield return new WaitForSeconds(1);
            string room = LocalSession.Argument("-hakoAimRoom");
            if (room.Length > 0)
            {
                var session = FindFirstObjectByType<LocalSession>();
                var hider = FindFirstObjectByType<NetworkHider>();
                int target = Enumerable.Range(0, session.Containers.Length).First(i => session.Routes.CanTransfer(hider.Current, i) &&
                    session.Containers[i].transform.parent.name.StartsWith(room + "_"));
                if (LocalSession.Argument("-hakoRouteFrom").Length > 0)
                {
                    int start = hider.Current;
                    string origin = session.Containers[start].transform.parent.name;
                    int roomId = session.Routes.RoomOf(target);
                    hider.ShowMap(true);
                    yield return null;
                    bool mapVisible = session.Map.gameObject.activeInHierarchy && !camera.enabled;
                    hider.EnterRoom(roomId);
                    yield return new WaitForSeconds(session.Config.viewBlendSeconds + .2f);
                    bool roomVisible = camera.enabled && !session.Map.gameObject.activeSelf && hider.Current == start &&
                        Vector3.Distance(camera.transform.position, session.Routes.rooms[roomId].vantage.position) < .02f;
                    hider.Transfer(target);
                    yield return new WaitForSeconds(1);
                    bool arrived = mapVisible && roomVisible && hider.Current == target;
                    Debug.Log($"[Hako] Route {origin} -> {session.Containers[target].transform.parent.name}: {arrived}");
                    Application.Quit(arrived ? 0 : 1);
                    yield break;
                }
                var point = session.Containers[target].GetComponentInChildren<Collider>().bounds.center;
                camera.transform.LookAt(point);
                var offset = point - camera.transform.position;
                var hits = Physics.RaycastAll(camera.transform.position, offset.normalized, offset.magnitude);
                Debug.Log("[Hako] Sight line to " + session.Containers[target].transform.parent.name + " crosses " +
                    string.Join(", ", hits.Select(hit => hit.collider.name)));
            }
            yield return new WaitForEndOfFrame();
            CaptureCamera(camera, path);
            Application.Quit();
        }

        private static void CaptureCamera(Camera camera, string path)
        {
            Debug.Log("[Hako] Capturing " + camera.name);
            var frame = RenderTexture.GetTemporary(1100, 700, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = frame };
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = frame;
            var image = new Texture2D(frame.width, frame.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(frame);
            Destroy(image);
        }

        private System.Collections.IEnumerator CaptureAfterGrab(Camera camera)
        {
            yield return new WaitForEndOfFrame();
            CaptureCamera(camera, reportPath + ".after.png");
            var extra = new GameObject("Screen check").AddComponent<UnityEngine.Rendering.Volume>();
            extra.isGlobal = true;
            extra.priority = 1000;
            var profile = extra.profile;
            var bloom = profile.Add<Bloom>();
            bloom.intensity.Override(0f);
            var grain = profile.Add<FilmGrain>();
            grain.intensity.Override(0f);
            var tone = profile.Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.None);
            var grade = profile.Add<ColorAdjustments>();
            grade.contrast.Override(0);
            var tint = profile.Add<ShadowsMidtonesHighlights>();
            tint.shadows.Override(Vector4.one - new Vector4(0,0,0,1));
            foreach (var effect in profile.components) effect.active = false;
            foreach (var effect in profile.components)
            {
                effect.active = true;
                yield return null;
                yield return new WaitForEndOfFrame();
                var screenshot = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(reportPath + "." + effect.GetType().Name + ".png", screenshot.EncodeToPNG());
                Destroy(screenshot);
                effect.active = false;
            }
            Destroy(extra.gameObject);
            var rotation = camera.transform.rotation;
            camera.transform.rotation = Quaternion.Euler(-8, rotation.eulerAngles.y + 140, 0);
            CaptureCamera(camera, reportPath + ".room.png");
            camera.transform.rotation = rotation;
        }

        private void Awake()
        {
            Application.logMessageReceived += RecordError;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= RecordError;
        }

        private void RecordError(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(message + "\n" + trace);
        }

        private void Update()
        {
            if (reported)
                return;
            var manager = NetworkManager.Singleton;
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None);
            var session = FindFirstObjectByType<LocalSession>();
            if (session && session.Ready && session.TestBox >= 0 && players.Length == 1)
            {
                if (allConnectedAt < 0) allConnectedAt = Time.unscaledTime;
                var box = session.Containers[session.TestBox];

                if (!positioned)
                {
                    closedParts = box.GetComponentsInChildren<Transform>()
                        .Select(t => (t, t.localPosition, t.localRotation)).ToArray();
                    box.GrabPlayed += () => exchanged = true;
                    positioned = true;
                }
                if (Time.unscaledTime - allConnectedAt > 1 && searchStep == 0)
                    players[0].CheckContainerExchange(box, session.TestBox, ref searchStep, ref actor);
                bool displaced = closedParts.Any(p => (p.part.localPosition - p.position).sqrMagnitude > .000025f ||
                    Quaternion.Angle(p.part.localRotation, p.rotation) > 1f);
                sawOpen |= exchanged && displaced;
                sawClose |= sawOpen && !displaced;
                if (!sawBlack && players[0].IsBlackedOut)
                {
                    sawBlack = true;
                    blackStart = Time.unscaledTime;
                    if (!Application.isBatchMode) ScreenCapture.CaptureScreenshot(reportPath + ".black.png");
                }
                if (sawBlack && !sawBlackEnd && !players[0].IsBlackedOut)
                {
                    sawBlackEnd = true;
                    if (!Application.isBatchMode)
                        StartCoroutine(CaptureAfterGrab(players[0].GetComponentInChildren<Camera>()));
                    if (Mathf.Abs(Time.unscaledTime - blackStart - 1.8f) > .15f)
                        errors.Add("Blackout duration outside 1.8 s tolerance.");
                }
                if (Time.unscaledTime - allConnectedAt > 9)
                {
                    if (!sawBlackEnd || !sawClose) errors.Add("Grab did not finish blackout and close the container.");
                    if (!sawFaceToFace) errors.Add("Grab did not bring the face to the centre of the victim camera.");
                    WriteReport(manager, players);
                }
                return;
            }
            if (hiderCheck)
            {
                CheckHider(manager, players);
                return;
            }
            if (allConnectedAt < 0 && players.Length == expectedPlayers)
                allConnectedAt = Time.unscaledTime;

            if (Time.unscaledTime > 50 && allConnectedAt < 0)
            {
                WriteReport(manager, players);
                return;
            }
            if (allConnectedAt < 0)
                return;

            var elapsed = Time.unscaledTime - allConnectedAt;
            if (spectateCheck)
            {
                // The pawn is removed during this check: test the object itself, not just the reference.
                var own = manager.LocalClient?.PlayerObject;
                CheckSpectate(manager, players, own ? own.GetComponent<NetworkPlayer>() : null, session, elapsed);
                return;
            }
            var local = manager.LocalClient?.PlayerObject?.GetComponent<NetworkPlayer>();
            if (lookCheck)
            {
                CheckLook(manager, players, local, session);
                return;
            }
            if (mapCheck)
            {
                var actorPawn = players.FirstOrDefault(p => p.OwnerClientId != NetworkManager.ServerClientId);
                if (actorPawn)
                {
                    finalHeight = actorPawn.transform.localScale.y * actorPawn.Config.PlayerHeight;
                    lowestHeight = Mathf.Min(lowestHeight, finalHeight);
                    sawCrouch |= Mathf.Abs(finalHeight - actorPawn.Config.crouchHeight) < .01f;
                    sawStand |= sawCrouch && Mathf.Abs(finalHeight - actorPawn.Config.PlayerHeight) < .01f;
                    var steps = actorPawn.GetComponent<AudioSource>();
                    heardCrouchStep |= steps && Mathf.Abs(steps.volume - .14f * actorPawn.Config.crouchStepVolume) < .001f
                        && Mathf.Abs(steps.maxDistance - 12 * actorPawn.Config.crouchStepRange) < .01f;
                }
                if (local && !manager.IsServer)
                {
                    if (mapKeyboard == null)
                    {
                        mapKeyboard = InputSystem.AddDevice<Keyboard>();
                        mapMouse = InputSystem.AddDevice<Mouse>();
                        MapFrame(local, new KeyboardState(Key.T));
                    }
                    if (!mapOpened && elapsed >= .7f)
                    {
                        MapFrame(local, new KeyboardState(local.Config.explorerMapKey));
                        mapOpened = true;
                        if (!session.Map.ExplorerView || !session.Map.gameObject.activeSelf)
                            errors.Add("Owner failed to open explorer map.");
                        else CheckMapControls(local, session);
                    }
                    if (!Application.isBatchMode && !mapCaptured && local.Mapping && elapsed > 2)
                    {
                        mapCaptured = true;
                        ScreenCapture.CaptureScreenshot(reportPath + ".png");
                    }
                    if (!mapClosed && elapsed >= 17)
                    {
                        MapFrame(local, new KeyboardState(Key.Escape));
                        mapClosed = true;
                        if (session.Map.gameObject.activeSelf || Cursor.lockState != CursorLockMode.None || !local.LampLit)
                            errors.Add("Escape did not restore the player view, cursor and lit lamp.");
                        MapFrame(local, new KeyboardState(local.Config.explorerMapKey));
                        MapFrame(local, default);
                        MapFrame(local, new KeyboardState(local.Config.explorerMapKey));
                        if (local.Mapping) errors.Add("Tab failed to close the map.");
                    }
                }
                else if (session.Map.gameObject.activeSelf && !errors.Contains("Remote explorer map became visible."))
                    errors.Add("Remote explorer map became visible.");
            }
            if (groundCheck)
            {
                CheckGround(manager, players, local, elapsed);
                return;
            }
            if (containerCheck)
            {
                var containers = FindFirstObjectByType<LocalSession>().Containers;
                var drawerId = System.Array.FindIndex(containers, box => box.transform.parent.name == "Zashiki_Tansu_02");
                var visual = containers[drawerId];
                var searcher = players.OrderByDescending(player => player.OwnerClientId).First();
                actor = local == searcher;
                if (manager.IsServer && !positioned)
                {
                    var character = searcher.GetComponent<CharacterController>();
                    character.enabled = false;
                    var marker = visual.transform.parent.Find("InteractPoint");
                    searcher.transform.position = marker.position + marker.forward * .35f + marker.right * .25f + Vector3.up * .05f;
                    character.enabled = true;
                    positioned = true;
                    // The host's own explorer looks away while the client searches the drawer (explorer map colours).
                    if (local && local != searcher)
                        local.TestLook(0, Quaternion.LookRotation(Vector3.ProjectOnPlane(
                            local.transform.position - visual.transform.position, Vector3.up)).eulerAngles.y);
                }
                if (visual.IsOpen)
                {
                    var marker = visual.transform.parent.Find("InteractPoint");
                    var delta = Vector3.ProjectOnPlane(searcher.transform.position - marker.position, Vector3.up);
                    var bottom = visual.transform.Find("Drawer_2");
                    var top = visual.transform.Find("Drawer_0");
                    sawOpen |= delta.magnitude < .07f && bottom.localPosition.z > top.localPosition.z + .01f;
                }
                if (sawOpen && !visual.IsOpen) sawClose = true;
                if (actor && elapsed > 2)
                    searcher.CheckContainerExchange(visual, drawerId, ref searchStep, ref exchanged);
                var door = FindFirstObjectByType<LocalSession>().Doors.First(d => d.name == "Door_Outside_Genkan");
                if (manager.IsServer && sawClose && !nearDoor)
                {
                    if (local && local != searcher) WalkUpToMapBox(local, visual, drawerId);
                    var frame = door.WorldOpening;
                    var outward = frame.size.z < frame.size.x ? Vector3.forward : Vector3.right;
                    var foot = new Vector3(frame.center.x, frame.min.y + .05f, frame.center.z);
                    var character = searcher.GetComponent<CharacterController>();
                    character.enabled = false;
                    searcher.transform.position = manager.IsHost ? foot + outward : foot - outward;
                    character.enabled = true;
                    nearDoor = true;
                }
                doorOpened |= door.IsOpen && !door.IsMoving;
                doorClosed |= doorOpened && !door.IsOpen && !door.IsMoving;
                if (actor && exchanged && sawClose && !doorClosed && !door.IsMoving)
                    searcher.TryTestDoor(door);
                if (elapsed > 12)
                {
                    if (actor && !local.MapShowsOpened(drawerId))
                        errors.Add("The searcher's own map did not show the drawer green.");
                    // Only the host walks its own explorer up to the drawer; a dedicated server has no explorer of its own.
                    if (manager.IsHost && local && !actor && (!mapLooked || !local.MapShowsOpened(drawerId)))
                        errors.Add("A teammate's opened drawer did not turn green on the map once seen.");
                    WriteReport(manager, players);
                }
                return;
            }
            if (local != null)
            {
                if (!recordedStart)
                {
                    localStart = local.transform.position;
                    recordedStart = true;
                }
                // First move within the room, then keep walking into the west wall.
                // Both steps enter through normal owner input and server collision.
                var direction = elapsed >= 1 && elapsed < 2 ? Vector2.up :
                    elapsed >= 3 && elapsed < 5 ? Vector2.left : Vector2.zero;
                bool running = elapsed >= 7 && elapsed < 16;
                if (running)
                    direction = Mathf.Repeat(elapsed - 7, 1f) < .5f ? Vector2.right : Vector2.left;
                bool jump = elapsed > 1 && !jumpSent;
                jumpSent |= jump;
                bool crouch = mapCheck && !manager.IsServer && elapsed >= 5 && elapsed < 7;
                if (mapCheck && local.Mapping)
                {
                    var keys = new KeyboardState();
                    if (crouch) keys.Press(local.Config.crouchKey);
                    if (direction.x > 0 || crouch) keys.Press(Key.D);
                    if (direction.x < 0) keys.Press(Key.A);
                    if (direction.y > 0) keys.Press(Key.W);
                    if (running || crouch) keys.Press(Key.LeftShift);
                    if (jump || crouch) keys.Press(Key.Space);
                    MapFrame(local, keys);
                }
                else local.SupplyTestInput(direction, 0, running, jump);
                jumped |= local.transform.position.y - localStart.y > .35f;
                tired |= local.IsExhausted;
                recovered |= tired && !local.IsExhausted;
            }
            if (elapsed >= 21)
                WriteReport(manager, players);
        }

        // Batch players have no focused game window. Feed Input System devices through the owner input path.
        private void MapFrame(NetworkPlayer player, KeyboardState keys, MouseState mouse = default)
        {
            InputSystem.QueueStateEvent(mapKeyboard, keys);
            InputSystem.QueueStateEvent(mapMouse, mouse);
            InputSystem.Update();
            player.ReadOwnerInput(true);
        }

        private void CheckMapControls(NetworkPlayer player, LocalSession session)
        {
            var map = session.Map;
            int room = session.Routes.RoomAt(player.transform.position);
            bool upstairs = room >= 0 && session.Routes.rooms[room].floor == 1;
            if (map.groups[1].gameObject.activeSelf != upstairs || map.groups[0].gameObject.activeSelf == upstairs ||
                (room >= 0 && !map.roomHighlights[room].gameObject.activeSelf) || !player.LampLit)
                errors.Add("Incorrect opening floor, room highlight or lamp state.");
            var camera = map.transform.Find("Explorer map camera");
            var heading = Vector3.ProjectOnPlane(camera.forward, Vector3.up);
            if (Vector3.Angle(heading, player.transform.forward) > 1) errors.Add("Opening map heading is incorrect.");
            var rotation = camera.rotation;
            var target = room >= 0 ? map.roomAnchors[room].position :
                new Vector3(player.transform.position.x, map.transform.position.y, player.transform.position.z);
            if (Vector3.Distance(camera.position + camera.forward * player.Config.mapOrbitDistance, target) > .1f)
                errors.Add("Opening map camera is off target.");
            MapFrame(player, new KeyboardState(Key.X));
            if (map.groups[0].gameObject.activeSelf || !map.groups[1].gameObject.activeSelf) errors.Add("X floor filter failed.");
            MapFrame(player, new KeyboardState(Key.Z));
            if (!map.groups[0].gameObject.activeSelf || map.groups[1].gameObject.activeSelf) errors.Add("Z floor filter failed.");
            var gesture = new MouseState { delta = new Vector2(40, 12), scroll = new Vector2(0, 120) };
            MapFrame(player, new KeyboardState(Key.C, Key.E, Key.F, Key.G, Key.R), gesture.WithButton(MouseButton.Right));
            if (map.groups.Any(g => !g.gameObject.activeSelf) || Quaternion.Angle(rotation, camera.rotation) < 2 ||
                Vector3.Distance(camera.position, target) >= player.Config.mapOrbitDistance - .5f)
                errors.Add("All floors, orbit or wheel zoom failed.");
        }

        // Explorer map colours (V1.4 step 6). The host's own explorer looked away while the client searched the drawer,
        // so its map has to keep it yellow; now it stands at the drawer and looks at it, and the drawer has to turn green.
        private void WalkUpToMapBox(NetworkPlayer other, ContainerVisual visual, int box)
        {
            if (!other.MapHeardOpened(box) || other.MapShowsOpened(box))
                errors.Add("A teammate's drawer opened out of sight did not stay yellow and pending on the map.");
            var stand = visual.transform.parent.Find("InteractPoint");
            var character = other.GetComponent<CharacterController>();
            character.enabled = false;
            other.transform.position = stand.position + Vector3.up * .05f;
            character.enabled = true;
            var eye = stand.position + Vector3.up * other.Config.EyeHeight;
            var look = Quaternion.LookRotation(visual.GetComponentInChildren<Collider>().bounds.center - eye).eulerAngles;
            other.TestLook(Mathf.DeltaAngle(0, look.x), look.y);
            mapLooked = true;
        }

        private void LateUpdate()
        {
            if (pendingShots.Count > 0) FlushShots();
            if (!exchanged || !positioned || sawFaceToFace) return;
            var session = FindFirstObjectByType<LocalSession>();
            if (!session || session.TestBox < 0) return;
            var ghost = FindFirstObjectByType<HakoOnnaGhost>();
            if (!ghost || ghost.Lunge < .999f) return;
            var face = ghost.Face;
            var camera = session.GetComponent<NetworkManager>().LocalClient.PlayerObject.GetComponentInChildren<Camera>(true);
            var offset = face.position - camera.transform.position;
            sawFaceToFace = Mathf.Abs(offset.magnitude - .2f) < .02f &&
                Vector3.Angle(camera.transform.forward, offset) < 1f;
            if (sawFaceToFace && !Application.isBatchMode)
                CaptureCamera(camera, reportPath + ".face.png");
        }

        private void CheckHider(NetworkManager manager, NetworkPlayer[] players)
        {
            var hider = FindFirstObjectByType<NetworkHider>();
            bool ready = manager && manager.IsListening && players.Length == 1 &&
                (!manager.IsServer || manager.ConnectedClientsList.Count == 2) &&
                (!hider || hider.Current >= 0);
            if (!ready)
            {
                if (Time.unscaledTime > 50) WriteReport(manager, players);
                return;
            }
            if (allConnectedAt < 0) allConnectedAt = Time.unscaledTime;
            float elapsed = Time.unscaledTime - allConnectedAt;
            if (hider)
            {
                var session = FindFirstObjectByType<LocalSession>();
                var explorer = players[0];
                // The explorers start out at the car since the gate intro (2026-12-01), past the 12 m a roll carries from
                // the entrance hall: the server stands this one by her first box, and every peer waits a second for that
                // to arrive before choosing the boxes by their distance from the explorer.
                if (manager.IsServer && !hiderPlaced)
                {
                    hiderPlaced = true;
                    var stand = session.Containers[hider.Current].transform.parent.Find("InteractPoint");
                    explorer.TestStandAt(stand ? stand.position : session.Containers[hider.Current].transform.position, 0f);
                }
                if (elapsed < 1) return;
                if (nearby == null)
                {
                    initialBox = hider.Current;
                    nearby = Enumerable.Range(0, session.Containers.Length).Where(i => session.Routes.CanTransfer(initialBox, i))
                        .OrderBy(i => (session.Containers[i].transform.position - explorer.transform.position).sqrMagnitude)
                        .Take(2).Append(initialBox).ToArray();
                    if (manager.IsServer)
                        session.Rules.ReserveSearch((int)explorer.OwnerClientId, nearby[0]);
                }
                if (hider.IsOwner)
                {
                    if (hiderStep == 0 && elapsed > 2)
                    {
                        int far = Enumerable.Range(0, session.Containers.Length).First(i => i != initialBox && !session.Routes.CanTransfer(initialBox, i));
                        hider.Transfer(far);
                        hider.Transfer(nearby[0]);
                        hiderStep++;
                    }
                    else if (hiderStep == 1 && elapsed > 4)
                    {
                        blockedTransfer = hider.Current == initialBox;
                        hider.Transfer(nearby[1]);
                        hider.Transfer(nearby[2]);
                        hiderStep++;
                    }
                    // After the cooldown the transfer from step 1 started (20 s since 2026-12-03, GameConfig).
                    else if (hiderStep == 2 && elapsed > 5 + Cooldown(session))
                    {
                        cooldownHeld = hider.Current == nearby[1];
                        hider.Transfer(nearby[2]);
                        hiderStep++;
                    }
                }
                if (manager.IsServer && hider.Current == nearby[2])
                {
                    var delta = session.Containers[hider.Current].transform.position - explorer.transform.position;
                    expectedSector = (Mathf.RoundToInt(Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg / 45) + 8) % 8;
                }
            }
            // Every peer waits out the cooldown: the explorer's client has no hider object (privacy) and must still be
            // there for the second roll.
            if (elapsed > 9 + Cooldown(FindFirstObjectByType<LocalSession>())) WriteReport(manager, players);
        }

        private static float Cooldown(LocalSession session) => (float)session.Config.ToRulesSettings().TransferCooldownSeconds;

        // -hakoSpectateSmoke (host, or a dedicated server and two clients): a ghost that exists only in the rules sits in
        // the Genkan shoe cabinet. The explorer with the higher client id opens it and is taken. Once that pawn is gone,
        // its client must watch the other explorer (and the server must know it), hear a roll that explorer hears, and
        // see that explorer taken at the same cabinet. Then nobody is left to watch.
        private void CheckSpectate(NetworkManager manager, NetworkPlayer[] players, NetworkPlayer local, LocalSession session,
            float elapsed)
        {
            spectatePeak = Mathf.Max(spectatePeak, players.Length);
            int boxId = System.Array.FindIndex(session.Containers, c => c.transform.parent.name == "Genkan_GetaBako_01");
            var box = session.Containers[boxId];
            var marker = box.transform.parent.Find("InteractPoint");
            if (!spectateReady)
            {
                var order = players.OrderBy(p => p.OwnerClientId).ToArray();
                survivorId = order[0].OwnerClientId;
                victimId = order[order.Length - 1].OwnerClientId;
                firstTaken = manager.IsClient && manager.LocalClientId == victimId;
                box.GrabPlayed += () =>
                {
                    if (SpectatorView.Current) spectatorSawGrab = true;
                };
                if (manager.IsServer) session.Rules.PlaceHakoOnna(-1, boxId);
                spectateReady = true;
            }
            var victim = players.FirstOrDefault(p => p.OwnerClientId == victimId);
            var survivor = players.FirstOrDefault(p => p.OwnerClientId == survivorId);
            if (!victim && vanishedAt < 0) vanishedAt = Time.unscaledTime;
            if (manager.IsServer)
            {
                if (!victimPlaced && elapsed > .5f && victim)
                {
                    PlaceAt(victim, marker);
                    victimPlaced = true;
                }
                if (!survivorPlaced && !victim && survivor && session.SpectatorsOf(survivor).Contains(victimId))
                {
                    watchSeen = true;
                    // A roll 4 m east of the survivor, the way a transfer sends it (NetworkHider.TransferRpc).
                    survivor.HearRoll(survivor.transform.position + Vector3.right * 4f);
                    PlaceAt(survivor, marker);
                    survivorPlaced = true;
                }
            }
            if (local && local.OwnerClientId == victimId && !victimSearching && elapsed > 2f)
                victimSearching = local.TestBeginInspection(box, boxId);
            if (local && local.OwnerClientId == survivorId)
            {
                sawVanish |= !victim;
                var stand = marker.position + marker.forward * .22f;
                if (!survivorSearching && sawVanish && Time.unscaledTime - vanishedAt > 1.5f &&
                    Vector3.ProjectOnPlane(local.transform.position - stand, Vector3.up).magnitude < .3f)
                    survivorSearching = local.TestBeginInspection(box, boxId);
            }
            // Whoever saw a grab saw her drag the explorer in (ExplorerDragIn on that client's copy of the pawn).
            sawDrag |= players.Any(p => p && p.TestDragFrames > 2);
            var spectator = SpectatorView.Current;
            if (spectator && spectator.Target && watched < 0) watched = (long)spectator.Target.OwnerClientId;
            if (elapsed > 18f) WriteReport(manager, players);
        }

        // Server: in front of a container, facing it, as the solo grab test spawns.
        private static void PlaceAt(NetworkPlayer pawn, Transform marker)
        {
            var character = pawn.GetComponent<CharacterController>();
            character.enabled = false;
            pawn.transform.SetPositionAndRotation(marker.position + marker.forward * .22f + Vector3.up * .05f,
                Quaternion.LookRotation(-marker.forward));
            character.enabled = true;
        }

        private void CheckGround(NetworkManager manager, NetworkPlayer[] players, NetworkPlayer local, float elapsed)
        {
            var first = players.OrderBy(p => p.OwnerClientId).First();
            if (manager.IsServer && !positioned)
            {
                var second = players.First(p => p != first);
                var controller = second.GetComponent<CharacterController>();
                controller.enabled = false;
                second.transform.position = first.transform.position + Vector3.right * .85f;
                controller.enabled = true;
                first.SeedExchangeTest(true);
                second.SeedExchangeTest(false);
                positioned = true;
            }
            if (elapsed > 16) { WriteReport(manager, players); return; }
            if (!local) return;
            bool fullPlayer = local == first;
            var items = FindObjectsByType<GroundItem>(FindObjectsSortMode.None);
            var key = items.FirstOrDefault(i => i.Kind.Value == HakoOnna.Rules.ItemKind.GateKey);
            var diary = items.FirstOrDefault(i => i.Kind.Value == HakoOnna.Rules.ItemKind.Diary);
            var eye = local.transform.position + Vector3.up * local.Config.EyeHeight;
            if (groundStep == 0 && elapsed > 2)
            {
                if (!fullPlayer) local.DropGroundRpc();
            }
            else if (groundStep == 1 && elapsed > 3 && key)
            {
                if (fullPlayer) local.TakeGroundRpc(key.NetworkObjectId, (key.transform.position - eye).normalized);
            }
            else if (groundStep == 2 && elapsed > 5 && key)
            {
                keptFull = !fullPlayer || local.TestOccupied == HakoOnna.Rules.MatchRules.InventorySize;
                if (fullPlayer) local.DropGroundRpc();
            }
            else if (groundStep == 3 && elapsed > 7 && (fullPlayer ? key : diary))
            {
                var target = fullPlayer ? key : diary;
                local.TakeGroundRpc(target.NetworkObjectId, (target.transform.position - eye).normalized);
            }
            else if (groundStep == 4 && elapsed > 9)
            {
                swapped = local.TestHeld == (int)(fullPlayer ? HakoOnna.Rules.ItemKind.GateKey : HakoOnna.Rules.ItemKind.Diary);
                local.DropGroundRpc();
            }
            else if (groundStep == 5 && elapsed > 11 && diary)
            {
                raceId = diary.NetworkObjectId;
                raceDirection = (diary.transform.position - eye).normalized;
            }
            else if (groundStep == 6 && elapsed > 13)
            {
                local.TakeGroundRpc(raceId, raceDirection);
                contested = true;
            }
            else return;
            groundStep++;
        }

        // -hakoLookSmoke (host mode, both peers rendering): the explorer models in play. The host acts while the client
        // films it through the remote path (replicated position only); then the host films its own first person.
        // Images: <report>.<shot>.png. The numbers catch a missing model, a squashed crouch, a model that does not walk,
        // a flashlight outside the left hand and a reach that misses the handle; the looks are judged from the images.
        private void CheckLook(NetworkManager manager, NetworkPlayer[] players, NetworkPlayer local, LocalSession session)
        {
            if (!local) return;
            var other = players.FirstOrDefault(p => p != local);
            float now = Time.unscaledTime;
            if (lookZero < 0)
            {
                if (!lookWarm)
                {
                    // Render once through the capture path before anything is timed: the first renders compile
                    // shaders, and a hitch of a few seconds would swallow part of the timeline.
                    if (now - allConnectedAt < 1) return;
                    Warm(local.TestCamera());
                    lookWarm = true;
                    return;
                }
                if (manager.IsServer)
                {
                    // The client lights its lamp once it is warm. Give both peers time to compile the beam's
                    // shaders, then move the client in front of the host.
                    if (!other || !other.LampLit) return;
                    if (lookLitAt < 0) lookLitAt = now;
                    if (now - lookLitAt < 2.5f) return;
                    PlaceLookSubject(local, other);
                }
                else
                {
                    if (other) AimAt(local, other);
                    if (!lookReady)
                    {
                        lookReady = true;
                        lookSpawn = local.transform.position;
                        local.TestToggleLamp();
                    }
                    bool timedOut = now - allConnectedAt >= 15;
                    if ((local.transform.position - lookSpawn).sqrMagnitude < .09f && !timedOut) return;
                    if (timedOut) errors.Add("Look check: the host never moved this client.");
                }
                lookZero = now;
            }
            float t = now - lookZero;
            if (manager.IsServer) ActLook(manager, players, local, other, session, t);
            else FilmLook(manager, players, local, other, t);
        }

        // Host: put the client 2–3 m in front where there is room; walk toward the side with more room.
        private void PlaceLookSubject(NetworkPlayer host, NetworkPlayer subject)
        {
            var origin = host.transform.position;
            float best = -1, distance = 2;
            for (int i = 0; i < 16; i++)
            {
                float yaw = i * 22.5f;
                float ahead = Mathf.Min(Clearance(origin, yaw), 3.8f);
                float left = Clearance(origin, yaw - 90), right = Clearance(origin, yaw + 90);
                float score = ahead + Mathf.Min(Mathf.Max(left, right), 2.5f);
                if (score <= best) continue;
                best = score;
                lookYaw = yaw;
                lookSide = right >= left ? 1 : -1;
                distance = Mathf.Clamp(ahead - .8f, 2, 3);
            }
            var controller = subject.GetComponent<CharacterController>();
            controller.enabled = false;
            subject.transform.position = origin + Quaternion.Euler(0, lookYaw, 0) * Vector3.forward * distance;
            controller.enabled = true;
        }

        // A step behind a container's interact point: the search walks the host onto it.
        private static void StandBehind(NetworkPlayer host, ContainerVisual box)
        {
            var marker = box.transform.parent.Find("InteractPoint");
            var controller = host.GetComponent<CharacterController>();
            controller.enabled = false;
            host.transform.position = marker.position + marker.forward * .35f + Vector3.up * .05f;
            controller.enabled = true;
        }

        // Put the client where its camera sees the host work at a container: out to the side of the interact point,
        // on free floor, with nothing between the two. Side views first.
        private static bool PlaceWatcher(NetworkPlayer subject, ContainerVisual box)
        {
            var marker = box.transform.parent.Find("InteractPoint");
            var work = marker.position + Vector3.up * .8f;
            foreach (float angle in new[] { 70f, -70f, 50f, -50f, 90f, -90f, 30f, -30f, 110f, -110f })
                foreach (float distance in new[] { 1.9f, 1.6f, 2.3f })
                {
                    var spot = marker.position + Quaternion.Euler(0, angle, 0) * marker.forward * distance;
                    if (!Physics.Raycast(spot + Vector3.up * .6f, Vector3.down, out var floor, 1.2f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .7f ||
                        floor.collider.GetComponentInParent<NetworkPlayer>())
                        continue;
                    spot = floor.point;
                    bool free = Physics.OverlapCapsule(spot + Vector3.up * .45f, spot + Vector3.up * 1.45f, .3f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .All(c => c.GetComponentInParent<NetworkPlayer>());
                    var eye = spot + Vector3.up * 1.5f;
                    bool seen = Physics.RaycastAll(eye, (work - eye).normalized, Vector3.Distance(eye, work),
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .All(h => h.collider.GetComponentInParent<NetworkPlayer>());
                    if (!free || !seen) continue;
                    var controller = subject.GetComponent<CharacterController>();
                    controller.enabled = false;
                    subject.transform.position = spot + Vector3.up * .03f;
                    controller.enabled = true;
                    return true;
                }
            return false;
        }

        // Free distance from a standing person along a heading, at chest and at knee height.
        private static float Clearance(Vector3 feet, float yaw)
        {
            var direction = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            float free = 6;
            foreach (var (height, radius) in new[] { (1.1f, .3f), (.45f, .25f) })
                foreach (var hit in Physics.SphereCastAll(feet + Vector3.up * height, radius, direction, 6,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (!hit.collider.GetComponentInParent<NetworkPlayer>()) free = Mathf.Min(free, hit.distance);
            return free;
        }

        private static float YawTo(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        // Host: act for the client's camera (FilmShots), then film its own first person.
        private void ActLook(NetworkManager manager, NetworkPlayer[] players, NetworkPlayer host, NetworkPlayer subject,
            LocalSession session, float t)
        {
            if (t < 14.2f)
            {
                float toClient = subject ? YawTo(host.transform.position, subject.transform.position) : lookYaw;
                float side = toClient + 90 * lookSide, yaw = toClient, pitch = 0;
                var move = Vector2.zero;
                bool crouch = t >= 6.8f && t < 10.4f;
                if (t >= 3.5f && t < 4.2f || t >= 8.8f && t < 9.6f) { yaw = side; move = Vector2.up; }
                else if (t >= 4.2f && t < 4.9f || t >= 9.6f && t < 10.4f) { yaw = side + 180; move = Vector2.up; }
                else if (t >= 5.6f && t < 6.2f) move = new Vector2(lookSide, 0);
                else if (t >= 6.2f && t < 6.8f) move = new Vector2(-lookSide, 0);
                else if (t >= 10.6f) { yaw = toClient + 40 * lookSide; pitch = t >= 12.6f ? -30 : 0; }
                if (!lookLamp && t >= 10.5f) { host.TestToggleLamp(); lookLamp = true; }
                host.TestLook(pitch, yaw);
                host.SupplyTestInput(move, yaw, false, false, crouch);
                lookYaw = toClient;
                lookStepFrame = Time.frameCount;
                lookStepAt = t;
                return;
            }
            var camera = host.TestCamera();
            float aside = lookYaw + 90 * lookSide;
            switch (lookStep)
            {
                case 0:   // facing the client: own arms, flashlight in the left hand
                    host.TestLook(8, lookYaw);
                    host.SupplyTestInput(Vector2.zero, lookYaw, false);
                    if (t < 15 || !Settled(t, .3f)) return;
                    Shoot(camera, "fp-lamp", () => CheckOwnModel(host, camera, "fp-lamp"));
                    break;
                case 1:   // looking down at the feet
                    host.TestLook(62, lookYaw);
                    host.SupplyTestInput(Vector2.zero, lookYaw, false);
                    if (!Settled(t, .5f)) return;
                    Shoot(camera, "fp-down", () => CheckOwnModel(host, camera, "fp-down"));
                    break;
                case 2:   // walking with the flashlight, toward the side with room
                    host.TestLook(8, aside);
                    host.SupplyTestInput(Vector2.up, aside, false);
                    if (!Settled(t, .6f)) return;
                    Shoot(camera, "fp-walk", () => CheckOwnModel(host, camera, "fp-walk"));
                    break;
                case 3:   // a step behind the Zashiki tansu's interact point, the client watching from the side
                    lookBox = System.Array.FindIndex(session.Containers, b => b.transform.parent.name == "Zashiki_Tansu_02");
                    StandBehind(host, session.Containers[lookBox]);
                    if (subject && !PlaceWatcher(subject, session.Containers[lookBox]))
                        errors.Add("Look check: no free spot beside Zashiki_Tansu_02 for the client's camera.");
                    break;
                case 4:   // hold E on it
                    if (!Settled(t, .5f)) return;
                    if (!host.TestBeginInspection(session.Containers[lookBox], lookBox))
                    {
                        errors.Add("Look check: could not aim at Zashiki_Tansu_02 from its interact point.");
                        lookStep = 7;
                        return;
                    }
                    break;
                case 5:   // the search clock runs: the right hand is on the drawer handle
                    if (lookClock < 0 && host.TestSearchClockStarted) lookClock = t;
                    if (lookClock < 0 || t - lookClock < .6f || !Settled(t, 0))
                    {
                        if (lookClock < 0 && t - lookStepAt > 6) { errors.Add("Look check: the search clock never started."); lookStep = 7; }
                        return;
                    }
                    Shoot(camera, "fp-reach", () => CheckOwnModel(host, camera, "fp-reach"));
                    break;
                case 6:   // the drawer is out
                    if (lookOpen < 0 && host.TestObserving) lookOpen = t;
                    if (lookOpen < 0 || t - lookOpen < 1)
                    {
                        if (lookOpen < 0 && t - lookClock > 10) { errors.Add("Look check: the container never opened."); lookStep = 7; }
                        return;
                    }
                    Shoot(camera, "fp-open", () => CheckOwnModel(host, camera, "fp-open"));
                    break;
                case 7:
                    host.TestEndInspection();
                    break;
                case 8:   // stand up from the drawer, then face the client
                    if (!Settled(t, 1.6f)) return;
                    float facing = subject ? YawTo(host.transform.position, subject.transform.position) : lookYaw;
                    host.TestLook(40, facing);
                    host.SupplyTestInput(Vector2.zero, facing, false);
                    break;
                case 9:   // put the held item (the flashlight) on the floor between the two
                    if (!Settled(t, .4f)) return;
                    host.DropGroundRpc();
                    break;
                case 10:  // and pick it up again: the client sees a quick kneel
                {
                    var item = FindObjectsByType<GroundItem>(FindObjectsSortMode.None)
                        .OrderBy(g => Vector3.Distance(g.transform.position, host.transform.position)).FirstOrDefault();
                    if (!item || !Settled(t, .6f))
                    {
                        if (t - lookStepAt > 5) { errors.Add("Look check: the dropped item never reached the floor."); lookStep = 11; }
                        return;
                    }
                    var eye = host.transform.position + Vector3.up * host.Config.EyeHeight;
                    var shape = item.GetComponentInChildren<Collider>();
                    var target = shape ? shape.bounds.center : item.transform.position + Vector3.up * .05f;
                    host.TakeGroundRpc(item.NetworkObjectId, (target - eye).normalized);
                    break;
                }
                case 11:  // a step behind the Butsuma tea cabinet (doors at standing height), the client beside it
                    if (!Settled(t, 2.5f)) return;
                    lookBox = System.Array.FindIndex(session.Containers, b => b.transform.parent.name.StartsWith("Butsuma_ChaTansu"));
                    if (lookBox < 0) { errors.Add("Look check: no Butsuma_ChaTansu in the house."); lookStep = 14; return; }
                    StandBehind(host, session.Containers[lookBox]);
                    if (subject && !PlaceWatcher(subject, session.Containers[lookBox]))
                        errors.Add("Look check: no free spot beside the Butsuma tea cabinet for the client's camera.");
                    lookClock = -1;
                    break;
                case 12:
                    if (!Settled(t, .5f)) return;
                    if (!host.TestBeginInspection(session.Containers[lookBox], lookBox))
                    {
                        errors.Add("Look check: could not aim at the Butsuma tea cabinet from its interact point.");
                        lookStep = 14;
                        return;
                    }
                    break;
                case 13:  // the client films the reach while the clock runs and the doors open
                    if (lookClock < 0 && host.TestSearchClockStarted) lookClock = t;
                    if (lookClock < 0 || t - lookClock < 2.5f)
                    {
                        if (lookClock < 0 && t - lookStepAt > 6) { errors.Add("Look check: the tea cabinet's search clock never started."); lookStep = 14; }
                        return;
                    }
                    break;
                case 14:
                    host.TestEndInspection();
                    break;
                default:
                    if (t - lookStepAt > 1) WriteReport(manager, players);
                    return;
            }
            lookStep++;
            lookStepFrame = Time.frameCount;
            lookStepAt = t;
        }

        // A host step's pose has been applied for a few frames and held for `hold` seconds.
        private bool Settled(float t, float hold) => Time.frameCount - lookStepFrame >= 3 && t - lookStepAt >= hold;

        // Client: keep the camera on the host's model and take the FilmShots.
        private void FilmLook(NetworkManager manager, NetworkPlayer[] players, NetworkPlayer local, NetworkPlayer other, float t)
        {
            var camera = local.TestCamera();
            if (other) AimAt(local, other);
            if (lookStep >= FilmShots.Length)
            {
                FilmWork(manager, players, local, other, camera, t);
                return;
            }
            var (from, to, hold, shot) = FilmShots[lookStep];
            bool showing = other && Showing(other, shot);
            if (!showing) filmSince = -1;
            else if (filmSince < 0)
            {
                filmSince = t;
                filmSinceFrame = Time.frameCount;
            }
            bool held = showing && t - filmSince >= hold && Time.frameCount - filmSinceFrame >= 3;
            if (t < from || !held && t < to) return;
            Shoot(camera, shot, () =>
            {
                if (other) CheckRemoteModel(local, other, shot);
                else errors.Add(shot + ": the host's explorer is gone.");
            });
            lookStep++;
            filmSince = -1;
        }

        // The host's work, filmed while it happens (WorkShots); the client reports after the last one.
        private void FilmWork(NetworkManager manager, NetworkPlayer[] players, NetworkPlayer local, NetworkPlayer other,
            Camera camera, float t)
        {
            int index = lookStep - FilmShots.Length;
            if (index >= WorkShots.Length)
            {
                if (pendingShots.Count == 0) WriteReport(manager, players, 3);
                return;
            }
            var (wait, hold, shot) = WorkShots[index];
            if (workShotFrom < 0) workShotFrom = t;
            bool showing = other && Showing(other, shot);
            if (!showing) filmSince = -1;
            else if (filmSince < 0)
            {
                filmSince = t;
                filmSinceFrame = Time.frameCount;
            }
            bool held = showing && t - filmSince >= hold && Time.frameCount - filmSinceFrame >= 3;
            if (!held && t - workShotFrom < wait) return;
            Shoot(camera, shot, () =>
            {
                if (other) CheckRemoteModel(local, other, shot);
                else errors.Add(shot + ": the host's explorer is gone.");
            });
            lookStep++;
            filmSince = -1;
            workShotFrom = -1;
        }

        // What each client shot is waiting to see on the host's model.
        private static bool Showing(NetworkPlayer other, string shot)
        {
            var model = other.Visual;
            if (!model) return false;
            float speed = model.Animator.GetFloat(ExplorerVisual.ParamSpeed);
            bool crouched = model.Animator.GetBool(ExplorerVisual.ParamCrouch), lamp = other.TestLamp.gameObject.activeSelf;
            return shot switch
            {
                "tp-stand" => speed < .2f && !crouched,
                "tp-walk" or "tp-strafe" => speed > 2f,
                "tp-crouch" => crouched && speed < .2f && other.transform.localScale.y < .9f,
                "tp-crouchwalk" => crouched && speed > .5f,
                "tp-lamp" => lamp,
                "tp-lampup" => lamp && other.TestLamp.forward.y > .34f,
                "tp-search" or "tp-pickup" or "tp-cabinet" => ShowsWork(other, shot) == null,
                _ => true
            };
        }

        // Null when the host's model shows the work the shot is for, else what is wrong.
        private static string ShowsWork(NetworkPlayer other, string shot)
        {
            var model = other.Visual;
            bool kneel = model.InAction(ExplorerAction.KneelWork, out float kneelAt);
            bool reach = model.InAction(ExplorerAction.Interact, out float reachAt);
            // The flashlight goes down with the kneeling head instead of pulling the arm up over it.
            if (kneel && other.TestLamp.gameObject.activeSelf && other.TestLamp.position.y > model.Eyes.position.y)
                return "the flashlight is held above the kneeling host's head";
            return shot switch
            {
                "tp-search" => other.TestWork < 0 ? "the host's search is not replicated (workBox)" :
                    kneel && kneelAt > .2f && kneelAt < .8f ? null : "the host is not kneeling at the tansu's bottom drawer",
                // Not the end of the search: the kneel after the pickup itself.
                "tp-pickup" => other.TestWork >= 0 ? "the host is still searching" :
                    other.TestPickupsSeen == 0 ? "the host's pickup has not arrived" :
                    kneel && kneelAt > .17f && kneelAt < .8f ? null : "the host did not kneel for the item on the floor",
                "tp-cabinet" => other.TestWork < 0 ? "the host's search is not replicated (workBox)" :
                    reach && reachAt > .2f && reachAt < .6f ? null : "the host is not reaching into the tea cabinet",
                _ => null
            };
        }

        // Client camera on the middle of the host's body, standing or crouched.
        private static void AimAt(NetworkPlayer local, NetworkPlayer other)
        {
            var eye = local.transform.position + Vector3.up * local.Config.EyeHeight;
            var target = other.transform.position + Vector3.up * (other.transform.localScale.y < .9f ? .55f : .85f);
            float flat = new Vector2(target.x - eye.x, target.z - eye.z).magnitude;
            float yaw = YawTo(eye, target);
            local.TestLook(Mathf.Atan2(eye.y - target.y, flat) * Mathf.Rad2Deg, yaw);
            local.SupplyTestInput(Vector2.zero, yaw, false);
        }

        private void CheckRemoteModel(NetworkPlayer local, NetworkPlayer other, string shot)
        {
            var model = other.Visual;
            if (!model || model.FirstPerson || !model.Body.enabled ||
                model.Body.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.On ||
                !local.Visual || !local.Visual.FirstPerson || local.TestCharacter == other.TestCharacter)
            {
                errors.Add(shot + ": the explorer models are missing, in the wrong view or share a look.");
                return;
            }
            float speed = model.Animator.GetFloat(ExplorerVisual.ParamSpeed);
            bool crouched = model.Animator.GetBool(ExplorerVisual.ParamCrouch);
            if ((shot == "tp-walk" || shot == "tp-strafe") && speed < 1.5f)
                errors.Add(shot + ": the remote model did not walk (Speed " + speed + ").");
            if (shot == "tp-crouchwalk" && speed < .5f)
                errors.Add(shot + ": the remote model did not crouch-walk (Speed " + speed + ").");
            if (shot.StartsWith("tp-crouch") && (!crouched || other.transform.localScale.y > .9f ||
                Mathf.Abs(model.transform.lossyScale.y - 1) > .01f))
                errors.Add(shot + ": crouch not shown, or the model was squashed with the pawn.");
            if (shot.StartsWith("tp-lamp") && (!other.TestLamp.gameObject.activeSelf || LampGap(other) > .02f))
                errors.Add(shot + ": the remote flashlight is hidden or not in the left hand.");
            if ((shot == "tp-search" || shot == "tp-pickup" || shot == "tp-cabinet") && ShowsWork(other, shot) is string wrong)
                errors.Add(shot + ": " + wrong + ".");
        }

        // First person: arms only, riding with the camera (the model's eyes on the lens), and an upright copy under the
        // pawn that only casts the body's shadow.
        private void CheckOwnModel(NetworkPlayer host, Camera camera, string shot)
        {
            var arms = host.Visual;
            var shadow = host.BodyShadow;
            float eyeGap = arms ? Vector3.Distance(arms.Eyes.position, camera.transform.position) : 0;
            if (!arms || !arms.FirstPerson || !arms.Arms.enabled || arms.Body.enabled || arms.transform.IsChildOf(host.transform) ||
                !shadow || !shadow.Body.enabled || shadow.Arms.enabled || !shadow.transform.IsChildOf(host.transform) ||
                shadow.Body.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                errors.Add(shot + ": the first-person arms or the body's shadow are missing or drawn wrong.");
            else if (eyeGap > .01f)
                errors.Add(shot + ": the first-person arms are " + eyeGap + " m off the camera.");
            else if ((shot == "fp-lamp" || shot == "fp-walk") && LampGap(host) > .02f)
                errors.Add(shot + ": the left hand is " + LampGap(host) + " m from the flashlight grip.");
            else if (shot == "fp-reach")
            {
                // The hand closes on the handle along the line of sight (NetworkPlayer.AlongSight).
                var eye = camera.transform.position;
                float aim = Vector3.Angle(host.TestReachSight - eye, host.TestReachGrip - eye);
                float slack = Mathf.Abs(Vector3.Distance(arms.RightHand.position, host.TestReachSight) - NetworkPlayer.ReachShort);
                if (host.TestReachWeight < .9f || aim > 1f || slack > .03f)
                    errors.Add(shot + ": the right hand is not on the line of sight to the drawer handle (weight " +
                        host.TestReachWeight + ", " + aim + "°, " + slack + " m short).");
            }
        }

        private static float LampGap(NetworkPlayer player) => Vector3.Distance(player.Visual.LeftHand.position,
            player.TestLamp.position + player.TestLamp.rotation * NetworkPlayer.LampWrist);

        // Checked and captured in LateUpdate, once the arms, the lamp and the hands are placed for the frame.
        private void Shoot(Camera camera, string shot, System.Action check) => pendingShots.Add((camera, shot, check));

        private void FlushShots()
        {
            foreach (var (camera, shot, check) in pendingShots)
            {
                check();
                CaptureCamera(camera, reportPath + "." + shot + ".png");
                shots.Add(shot);
            }
            pendingShots.Clear();
        }

        // One render through the capture path, thrown away.
        private static void Warm(Camera camera)
        {
            var frame = RenderTexture.GetTemporary(1100, 700, 24, RenderTextureFormat.ARGB32);
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,
                new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = frame });
            RenderTexture.ReleaseTemporary(frame);
        }

        private void WriteReport(NetworkManager manager, NetworkPlayer[] players, float linger = 5)
        {
            reported = true;
            if (mapCheck && (!sawCrouch || !sawStand || !heardCrouchStep))
                errors.Add("Crouch, stand or quiet footstep not observed.");
            var report = new Report
            {
                lowestHeight = mapCheck ? lowestHeight : 0, finalHeight = finalHeight,
                mapOpened = mapOpened, mapClosed = mapClosed, sawCrouch = sawCrouch,
                sawStand = sawStand, heardCrouchStep = heardCrouchStep,
                server = manager != null && manager.IsServer,
                client = manager != null && manager.IsClient,
                localClient = manager != null ? manager.LocalClientId : 0,
                peakPlayers = players.Length,
                activeCameras = FindObjectsByType<Camera>(FindObjectsSortMode.None).Length,
                errors = errors, shots = shots,
                actor = actor, sawOpen = sawOpen, sawClose = sawClose, exchanged = exchanged,
                jumped = jumped, tired = tired, recovered = recovered, doorClosed = doorClosed
            };
            var local = manager?.LocalClient?.PlayerObject;
            if (hiderCheck)
            {
                var hider = FindFirstObjectByType<NetworkHider>();
                report.hiderObjects = hider ? 1 : 0;
                report.hiderOwner = hider && hider.IsOwner;
                report.transferChecks = report.hiderOwner && nearby != null && blockedTransfer && cooldownHeld &&
                    hider.Current == nearby[2];
                report.sector = expectedSector;
                if (local && local.TryGetComponent<NetworkPlayer>(out var listener))
                {
                    report.rolls = listener.ReceivedRolls;
                    report.sector = listener.LastRollSector;
                }
            }
            if (groundCheck)
            {
                report.keptFull = keptFull;
                report.swapped = swapped;
                report.contested = contested;
                report.groundCount = FindObjectsByType<GroundItem>(FindObjectsSortMode.None).Length;
                if (local)
                {
                    var owner = local.GetComponent<NetworkPlayer>();
                    report.held = owner.TestHeld;
                    report.occupied = owner.TestOccupied;
                }
            }
            if (local != null)
                report.localDistance = Vector3.Distance(localStart, local.transform.position);
            if (spectateCheck)
            {
                var spectator = SpectatorView.Current;
                report.peakPlayers = spectatePeak;
                report.firstTaken = firstTaken;
                report.spectating = spectator;
                report.spectatorRolls = spectator ? spectator.HeardRolls : 0;
                report.spectatorSawGrab = spectatorSawGrab;
                report.watched = watched;
                report.watchSeen = watchSeen;
                report.sawVanish = sawVanish;
                report.sawDrag = sawDrag;
                report.pawnGone = local == null;
            }

            foreach (var player in players)
            {
                report.players.Add(new PlayerSnapshot
                {
                    owner = player.OwnerClientId,
                    position = player.transform.position,
                    serverController = player.GetComponent<CharacterController>().enabled
                });
            }
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Debug.Log("[Hako smoke] report " + reportPath);
            // Keep the peer alive long enough for all observers to sample before disconnecting.
            Invoke(nameof(Finish), linger);
        }

        private void Finish()
        {
            Application.Quit(errors.Count == 0 ? 0 : 1);
        }
    }
}
#endif
