using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace HakoOnna.Multiplayer
{
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class NetworkPlayer : NetworkBehaviour
    {
        [SerializeField] private GameConfig config;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Renderer body;
        [SerializeField] private GameObject arms;

        private CharacterController controller;
        private Vector2 move;
        private enum Gait : byte { Walk, Run, Crouch }
        private Gait gait, serverGait;
        private float yaw;
        private float pitch;
        private Transform grabFace;

        private Vector3 grabStart, grabReveal, grabEnd;
        private Vector2 lookBeforeGrab;
        private Quaternion grabStartRotation, grabRevealRotation, grabEndRotation;
        private float grabPull, grabRevealWeight, blackUntil;
        private Light afterGrabLight;
        internal bool IsBlackedOut => Time.unscaledTime < blackUntil;

        internal void BlackOut(float seconds)
        {
            if (!IsOwner) return;
            blackUntil = Time.unscaledTime + seconds;
            if (!afterGrabLight)
            {
                var fill = new GameObject("After-grab vision");
                fill.transform.SetParent(playerCamera.transform, false);
                afterGrabLight = fill.AddComponent<Light>();
                afterGrabLight.type = LightType.Point;
                afterGrabLight.color = new Color(.77f, .85f, 1f);
                afterGrabLight.range = 9;
                afterGrabLight.intensity = 3f;
                afterGrabLight.shadows = LightShadows.Soft;
                CastOwnBody(afterGrabLight);
            }
            afterGrabLight.enabled = false;
        }

        internal void SetGrabPull(float pull, float reveal)
        {
            if (!IsOwner) return;
            grabPull = pull;
            grabRevealWeight = reveal;
        }

        internal void TrackGrab(Transform face, Vector3 lungeEyes, Vector3? referenceEye, Vector3 containerForward, bool lowerDrawer)
        {
            if (!IsOwner) return;
            grabFace = face;
            lookBeforeGrab = new Vector2(pitch, yaw);
            if (afterGrabLight) afterGrabLight.enabled = false;
            grabStart = playerCamera.transform.position;
            grabStartRotation = playerCamera.transform.rotation;
            grabRevealWeight = 0;
            grabReveal = grabStart;
            grabRevealRotation = grabStartRotation;
            if (lowerDrawer)
            {
                grabReveal += containerForward * .18f + Vector3.up * .06f;
                grabRevealRotation = Quaternion.LookRotation(lungeEyes - grabReveal, Vector3.up);
            }
            var outward = ((referenceEye ?? grabStart) - lungeEyes).normalized;
            grabEnd = lungeEyes + outward * .2f;
            var up = referenceEye.HasValue && Mathf.Abs(outward.y) > .9f ? -containerForward : grabStartRotation * Vector3.up;
            grabEndRotation = Quaternion.LookRotation(-outward, up);
            grabPull = 0;
            arms.SetActive(false);
            if (visual) visual.SetArmsHidden(true);
            move = Vector2.zero;
            gait = Gait.Walk;
            jumpQueued = false;
        }

        internal void ReleaseGrabFace(Transform face)
        {
            if (!IsOwner || grabFace != face) return;
            grabFace = null;
            pitch = lookBeforeGrab.x;
            yaw = lookBeforeGrab.y;
            arms.SetActive(true);
            if (visual) visual.SetArmsHidden(false);
        }
        private float verticalSpeed;
        private float lastInputAt;
        private Vector2 serverMove;
        private bool jumpQueued, serverJump;
        private readonly NetworkVariable<float> stamina = new(1, NetworkVariableReadPermission.Owner);
        private readonly NetworkVariable<bool> exhausted = new(false, NetworkVariableReadPermission.Owner);
        private float recoveryAt;
        private float serverYaw;
        internal GameConfig Config => config;

        public override void OnNetworkSpawn()
        {
            ConfigureDimensions();
            controller.enabled = IsServer;
            playerCamera.gameObject.SetActive(IsOwner && !Application.isBatchMode);
            arms.SetActive(IsOwner);
            body.shadowCastingMode = IsOwner ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            yaw = transform.eulerAngles.y;
            serverYaw = yaw;
            InitializeSearch();
            InitializeItems();
            taken = false;
            InitializeEquipment();
            InitializeVisual();
            if (IsOwner && !IsServer) RequestSafeStateRpc();
            if (session.TestBox >= 0 && IsOwner)
            {
                var target = session.Containers[session.TestBox].GetComponentInChildren<Collider>().bounds.center;
                var look = Quaternion.LookRotation(target - playerCamera.transform.position).eulerAngles;
                pitch = Mathf.DeltaAngle(0, look.x);
                yaw = look.y;
                ToggleLampRpc();
            }
            if (IsOwner && !IsServer) RequestDoorsRpc();
            if (IsOwner && !Application.isBatchMode)
            {
                playerCamera.gameObject.AddComponent<HouseAmbience>().Begin(session.Foley);
                playerCamera.gameObject.AddComponent<FieldOfViewSetting>();
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        public void ConfigureDimensions()
        {
            controller = GetComponent<CharacterController>();
            controller.enabled = false;
            controller.height = config.PlayerHeight;
            controller.radius = config.PlayerRadius;
            controller.center = Vector3.up * (config.PlayerHeight * 0.5f);
            controller.stepOffset = 0.15f;
            controller.skinWidth = 0.03f;
            controller.minMoveDistance = 0;
            body.transform.localPosition = controller.center;
            body.transform.localScale = new Vector3(config.PlayerRadius * 2, config.PlayerHeight * 0.5f,
                config.PlayerRadius * 2);
            playerCamera.transform.localPosition = Vector3.up * config.EyeHeight;
            arms.transform.localScale = Vector3.one * 0.75f;
        }

        private void Update()
        {
            ReadOwnerInput(Application.isFocused && Cursor.lockState == CursorLockMode.Locked);
            AnimateVisual();
            UpdateHands();
        }

        internal void ReadOwnerInput(bool playing)
        {
            if (!IsSpawned || !IsOwner)
                return;

            move = Vector2.zero;
            gait = Gait.Walk;
            // The match is over: the ending and the results have the screen (LocalSession.Ending.cs).
            if (session && session.MatchOver)
            {
                if (Mapping) ShowExplorerMap(false);
                return;
            }
            var keyboard = Keyboard.current;
            // An Esc the open menu used (GameMenu) is not the pawn's.
            bool escape = keyboard?.escapeKey.wasPressedThisFrame == true && !GameMenu.TakesEscape;
            if (Mapping && (escape || !CanOpenMap)) ShowExplorerMap(false);
            if (escape)
            {
                playing = false;
                // A search or the safe's panel closes below and takes the mouse back; otherwise the pause menu opens.
                if (requested >= 0 || safePanel)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else GameMenu.Pause();
            }
            if (grabFace || IsBlackedOut) return;
            if (safePanel)
            {
                if (escape || !Application.isFocused) CloseSafe();
                return;
            }
            if (!escape && playing && keyboard != null && CanOpenMap && keyboard[config.explorerMapKey].wasPressedThisFrame)
                ShowExplorerMap(!Mapping);
            if (Mapping)
            {
                if (playing && keyboard != null) ReadEquipmentKeys(keyboard);
                UpdateExplorerMap(playing ? keyboard : null, playing ? Mouse.current : null);
            }
            else UpdateSearchInput(keyboard, playing);
            if (requested >= 0 || !playing || safePanel)
                return;

            if (keyboard != null)
            {
                move = new Vector2(
                    (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                    (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
                if (!taken && keyboard[config.crouchKey].isPressed)
                {
                    gait = Gait.Crouch;
                    jumpQueued = false;
                }
                else
                {
                    if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed) gait = Gait.Run;
                    jumpQueued |= keyboard.spaceKey.wasPressedThisFrame;
                }
            }
            if (!Mapping && Mouse.current != null)
            {
                var delta = GameSettings.Look(Mouse.current.delta.ReadValue(), config);
                yaw = Mathf.Repeat(yaw + delta.x, 360f);
                pitch = Mathf.Clamp(pitch - delta.y, -85f, 85f);
            }
        }

        private void FixedUpdate()
        {
            if (!IsSpawned)
                return;

            if (IsOwner)
            {
                SubmitInputRpc(move, yaw, gait, new Vector2(playerCamera.transform.eulerAngles.x, playerCamera.transform.eulerAngles.y), jumpQueued);
                jumpQueued = false;
            }

            if (!IsServer)
                return;

            bool hasInput = searching < 0 && !session.MatchOver && !HeldByHer && Time.unscaledTime - lastInputAt <= .25f;
            var input = hasInput ? serverMove : Vector2.zero;
            SetCrouch(hasInput && serverGait == Gait.Crouch && explorer.Role == HakoOnna.Rules.Role.Explorer);
            var facing = Quaternion.Euler(0, serverYaw, 0);
            if (searching >= 0)
                facing = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(-standPoint.forward),
                    360 * Time.fixedDeltaTime);
            transform.rotation = facing;
            var direction = transform.right * input.x + transform.forward * input.y;
            bool running = !IsCrouched && serverGait == Gait.Run && input.sqrMagnitude > .01f && !exhausted.Value;
            var speed = (IsCrouched ? config.crouchSpeed : running ? config.RunSpeed : config.WalkSpeed) * ItemSpeed;
            // Falling (also off a step) pulls harder than rising (GameConfig.fallGravityScale); the jump keeps its height.
            verticalSpeed = controller.isGrounded ? -2f : verticalSpeed + Physics.gravity.y * Time.fixedDeltaTime *
                (verticalSpeed > 0f ? 1f : config.FallGravityScale);
            if (serverJump && !IsCrouched && searching < 0 && controller.isGrounded)
                verticalSpeed = Mathf.Sqrt(-2 * Physics.gravity.y * config.JumpHeight);
            serverJump = false;
            var previous = transform.position;
            var flags = controller.Move((direction * speed + Vector3.up * verticalSpeed) * Time.fixedDeltaTime);
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
            if (running && Vector3.ProjectOnPlane(transform.position - previous, Vector3.up).sqrMagnitude > .000001f)
            {
                if (!Tireless) stamina.Value = Mathf.Max(0, stamina.Value - Time.fixedDeltaTime / config.SprintSeconds);
                exhausted.Value = stamina.Value <= 0;
                recoveryAt = Time.fixedTime + config.RecoveryDelay;
            }
            else if (Time.fixedTime >= recoveryAt && stamina.Value < 1)
            {
                stamina.Value = Mathf.Min(1, stamina.Value + Time.fixedDeltaTime / config.RecoverySeconds);
                if (stamina.Value >= config.ResumeStamina) exhausted.Value = false;
            }
            TickSearch();
            TickHold();
            TickGate();
            TickFire();
            TickHunt(running);
            TickItems();
            TickFootsteps(transform.position - previous, (flags & CollisionFlags.Below) != 0, running);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SubmitInputRpc(Vector2 direction, float facingYaw, Gait movement, Vector2 viewAngles, bool jump)
        {
            if (!float.IsFinite(direction.x) || !float.IsFinite(direction.y) || !float.IsFinite(facingYaw))
                return;

            serverMove = Vector2.ClampMagnitude(direction, 1);
            // The view's angles go to everyone while the flashlight is on, and while the shotgun is in hand (it aims
            // with them on the others' screens, NetworkPlayer.Hands.cs).
            if ((lampOn.Value || HoldsShotgun) && float.IsFinite(viewAngles.x) && float.IsFinite(viewAngles.y))
                lampAngles.Value = viewAngles;
            serverYaw = Mathf.Repeat(facingYaw, 360f);
            serverGait = movement;
            serverJump |= jump && searching < 0;
            lastInputAt = Time.unscaledTime;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            reachWeight = 0;
            if (IsOwner)
            {
                if (afterGrabLight && !afterGrabLight.enabled && !IsBlackedOut && !grabFace)
                    afterGrabLight.enabled = true;
                if (grabFace)
                {
                    var eye = Vector3.Lerp(Vector3.Lerp(grabStart, grabReveal, grabRevealWeight), grabEnd, grabPull);
                    var facing = Quaternion.Slerp(Quaternion.Slerp(grabStartRotation, grabRevealRotation, grabRevealWeight), grabEndRotation, grabPull);
                    playerCamera.transform.SetPositionAndRotation(eye, facing);
                    pitch = Mathf.DeltaAngle(0, facing.eulerAngles.x);
                    yaw = facing.eulerAngles.y;
                }
                else UpdateInspectionPose();
                UpdateBoxModels();
                UpdateMapSight();
                UpdateMinimap();   // NetworkPlayer.Minimap.cs
                if (footsteps && footsteps.isPlaying && !OwnerWalking) footsteps.Stop();
            }
            FollowCamera();
            UpdateEquipmentPose();
            UpdateItemVisuals();
            PlaceVisualHands();
            PoseDragIn();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Used by the multi-process smoke check through the same owner RPC as keyboard input.
        internal bool IsExhausted => exhausted.Value;
        internal bool LampLit => lampOn.Value;
        internal void SupplyTestInput(Vector2 direction, float facingYaw, bool running, bool jump = false, bool crouch = false)
        {
            move = direction;
            yaw = facingYaw;
            gait = crouch ? Gait.Crouch : running ? Gait.Run : Gait.Walk;
            jumpQueued |= jump;
        }

        internal void TestLook(float lookPitch, float lookYaw)
        {
            pitch = Mathf.Clamp(lookPitch, -85f, 85f);
            yaw = Mathf.Repeat(lookYaw, 360f);
        }

        // Batch players keep the owner camera inactive. The look check renders it on request.
        internal Camera TestCamera()
        {
            if (!playerCamera.gameObject.activeSelf) playerCamera.gameObject.SetActive(true);
            return playerCamera;
        }

        internal void TestToggleLamp() => ToggleLampRpc();
        internal int TestCharacter => character.Value;
        internal Transform TestLamp => lampModel;
        internal float TestReachWeight => reachWeight;
        internal Vector3 TestReachGrip => reachGrip;
        internal bool TestObserving => Observing;
        internal bool TestSearchClockStarted => requested >= 0 && duration > 0;

        // Same entry as holding E on a container, kept open by the smoke flag instead of a held key.
        internal bool TestBeginInspection(HakoOnna.Art.ContainerVisual box, int id)
        {
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            var direction = (box.GetComponentInChildren<Collider>().bounds.center - eye).normalized;
            if (LookTarget(direction) != id) return false;
            var look = Quaternion.LookRotation(direction).eulerAngles;
            TestLook(Mathf.DeltaAngle(0, look.x), look.y);
            requested = id;
            smokeHoldingSearch = true;
            PrepareInspection(box.transform);
            feedback = "";
            BeginSearchRpc(id, direction);
            return true;
        }

        internal void TestEndInspection()
        {
            if (requested >= 0) CloseInspection();
        }
#endif

        public override void OnNetworkDespawn()
        {
            if (Mapping) ShowExplorerMap(false);
            if (mapCamera) Destroy(mapCamera.gameObject);
            ReleaseMinimap();   // NetworkPlayer.Minimap.cs
            grabFace = null;
            blackUntil = 0;
            if (afterGrabLight) Destroy(afterGrabLight.gameObject);
            ReleaseVisual();
            ReleaseSearch();
            // Taken by her: the server removes the pawn after the grab, and this camera goes on watching the living
            // (SpectatorView). Not when the game is leaving the session, and not in the solo grab test.
            // Out of the gate (NetworkPlayer.Locks.cs): the same, under a different line.
            bool spectate = IsOwner && (taken || escaped) && session && session.TestBox < 0 && !NetworkManager.ShutdownInProgress;
            if (spectate) SpectatorView.Begin(session, playerCamera, transform.position, escaped ? "spectator.escaped" : TakenLine);
            else playerCamera.gameObject.SetActive(false);
            if (IsOwner && !spectate)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}
