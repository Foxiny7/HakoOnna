using System;
using HakoOnna.Art;
using HakoOnna.Rules;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Her hunts in the house (rules: MatchRules.Hunt.cs; rework 7.17). One of these sits on the session object.
    //
    // On the server it is her body while she is out: a character controller moved by her player's input, the grab,
    // the way back into a container, and the talisman and weapon entries the items call (Repel, Strike). Whatever it
    // does goes to every screen as one small snapshot (phase, where she is, whom she holds, counters for the things
    // that happen once).
    //
    // On every screen it shows that snapshot: she bursts out of the container she was in, runs upright or on all
    // fours (one of the two, picked per hunt), forces the explorer she caught to their knees and breaks their neck
    // six seconds later, leaving the body where it fell (the art side poses both: HakoOnnaHunter, ExplorerExecution).
    // The explorer she holds sees her mouth come down; her own player keeps an ordinary first-person view.
    [DefaultExecutionOrder(200)]
    internal sealed class HuntView : MonoBehaviour
    {
        internal const string Message = "Hako/Hunt";
        private const float LungeSeconds = .6f, AppearAt = .45f, AppearSeconds = .45f, ShutAt = 1.15f, VanishSeconds = .35f;
        private const float SettleSeconds = .35f, KnockSeconds = .35f, KneelDistance = .55f * HakoOnnaHunter.Stature, BodyRadius = .26f;
        private const float CryNear = 3f, CryFar = 35f;   // 【占位】 how far her cries carry in the final hunt
        // 【占位】 The hunt's own sounds (Foley/Hunt_*, Tools~/sfx_hunt.py): how far each carries, and her strides.
        private const float FoleyNear = 1.5f, FoleyFar = 14f, YelpNear = 2f, YelpFar = 24f;
        private const float RunStride = .95f * HakoOnnaHunter.Stature, CrawlStride = .6f * HakoOnnaHunter.Stature, StepFar = 16f;

        private struct Snapshot
        {
            public HuntPhase Phase;
            public HuntGait Gait;
            public Vector3 Position, Velocity;
            public float Yaw;
            public long Held;            // the client she holds (-1: nobody)
            public double GrabbedAt;     // server time of the grab
            public double Since;         // server time she began to come out
            public int Box;              // the container she came out of (-1 while she hides: nobody is told where)
            public byte Whiffs, Repels, Executions, Hits;
            public bool Final;           // the final hunt (rework 2.2): the fire is lit and she is out until the end
        }

        private LocalSession session;
        private NetworkManager manager;
        private HuntSettings settings = new HuntSettings();
        private Snapshot state = new Snapshot { Held = -1, Box = -1 };
        private bool hasState;
        private float stateAt;

        internal HuntSettings Settings => settings;
        internal HuntPhase Phase => hasState ? state.Phase : HuntPhase.Hidden;
        // She is out of her container (on this screen's latest news).
        internal bool Out => Phase != HuntPhase.Hidden;
        internal Vector3 Position => shownPosition;
        // Server: where her body really is. Position is what this screen shows, which a server without a screen
        // never moves (the items' reach and the traps go by this one).
        internal Vector3 ServerPosition => body ? body.transform.position : lastPosition;
        internal HuntGait Gait => state.Gait;
        // The final hunt has begun (MatchRules.FinalHunt.cs): no way back for her, and she screams.
        internal bool Final => hasState && state.Final;
        // 0–1 through the six seconds she holds someone.
        internal float HoldProgress => Phase == HuntPhase.Holding
            ? Mathf.Clamp01((float)((session.ServerNow - state.GrabbedAt) / settings.ExecuteSeconds)) : 0f;

        internal void Begin(LocalSession owner, NetworkManager network)
        {
            session = owner;
            manager = network;
            settings = owner.Config.ToHuntSettings();
            Clear();
        }

        private void Clear()
        {
            RemoveBody();
            DropHold(false);
            EndEmerge();
            if (her) Destroy(her.gameObject);
            her = null;
            state = new Snapshot { Held = -1, Box = -1 };
            hasState = false;
            hider = null;
            ghostId = int.MinValue;
            move = Vector2.zero;
            box = hiddenBox = -1;
            raged = false;
            nextCryAt = 0f;
            lastCry = -1;
            whiffs = repels = executions = hits = 0;
            seenExecutions = 0;
            knockLeft = 0f;
            velocity = Vector3.zero;
            Fell = null;
            pendingWhiff = pendingRepel = pendingExecution = false;
            SetAtmosphere(false);
        }

        private bool Server => manager && manager.IsListening && manager.IsServer && session && session.Rules != null;

        // ------------------------------------------------------------------ server

        private NetworkHider hider;            // her player's pawn (none in the staged tests)
        private int ghostId = int.MinValue;    // her id in the rules, known once she first comes out
        private CharacterController body;
        private Vector2 move;
        private float yaw, vertical, lastInputAt, knockLeft, lookForHiderAt;
        private Vector3 knock, velocity, lastPosition;
        private int ticks, seenExecutions, box = -1, hiddenBox = -1;
        private double grabbedAt, since;
        private HuntGait gait;
        private byte whiffs, repels, executions, hits;

        // Where she fell, for the kill ending's picture (LocalSession.Ending.cs).
        internal Vector3? Fell { get; private set; }
        internal float FellYaw { get; private set; }

        private void FixedUpdate()
        {
            if (!Server) return;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (!hider && Time.unscaledTime >= lookForHiderAt)
            {
                lookForHiderAt = Time.unscaledTime + 1f;
                hider = FindFirstObjectByType<NetworkHider>();
            }
            if (hider) hider.SyncHunt((float)rules.Energy, rules.CooldownLeft);
            if (rules.Executions != seenExecutions)
            {
                seenExecutions = rules.Executions;
                var victim = session.PawnOf(rules.LastExecuted);
                if (victim) victim.ExecutedByHer();
                executions++;
                Send();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (TestKeepMatch) return;
#endif
                session.CheckEnding();
            }
            if (rules.Phase == HuntPhase.Hidden)
            {
                hiddenBox = rules.HakoOnnaContainer ?? hiddenBox;
                if (body || state.Phase != HuntPhase.Hidden)
                {
                    RemoveBody();
                    Send();
                }
                return;
            }
            if (!body)
            {
                // Out without having asked: the fire was lit and the final hunt sent her (MatchRules.FinalHunt.cs).
                if (rules.Phase == HuntPhase.Dead || hiddenBox < 0) return;
                if (hider) ghostId = checked((int)hider.OwnerClientId);
                ComeOut(hiddenBox);
            }
            if (rules.MustReturn && !session.MatchOver)
            {
                PutBack(NearestBox(true), true);
                return;
            }
            Step(rules);
            if (++ticks % 2 == 0) Send();
        }

        private void Step(MatchRules rules)
        {
            float dt = Time.fixedDeltaTime;
            bool free = rules.Phase == HuntPhase.Hunting && !rules.Staggered && !session.MatchOver;
            if (free) body.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var wish = free && Time.unscaledTime - lastInputAt <= .25f
                ? body.transform.rotation * new Vector3(move.x, 0f, move.y) * (session.Config.huntSpeed * (float)rules.HuntSpeedFactor)
                : Vector3.zero;
            if (knockLeft > 0f)
            {
                knockLeft -= dt;
                wish += knock;
            }
            vertical = body.isGrounded ? -2f : vertical + Physics.gravity.y * dt;
            var before = body.transform.position;
            body.Move((wish + Vector3.up * vertical) * dt);
            velocity = Vector3.ProjectOnPlane(body.transform.position - before, Vector3.up) / dt;
            lastPosition = body.transform.position;
        }

        // Her player's keys (NetworkHider.Hunt.cs), or a staged test's.
        internal void Input(Vector2 direction, float facing)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (TestDriven) return;
#endif
            Steer(direction, facing);
        }

        private void Steer(Vector2 direction, float facing)
        {
            if (!float.IsFinite(direction.x) || !float.IsFinite(direction.y) || !float.IsFinite(facing)) return;
            move = Vector2.ClampMagnitude(direction, 1f);
            yaw = Mathf.Repeat(facing, 360f);
            lastInputAt = Time.unscaledTime;
        }

        // She comes out of the container she hides in. `id`: her id in the rules.
        internal bool StartHunt(int id)
        {
            if (!Server || session.MatchOver) return false;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            int from = rules.HakoOnnaContainer ?? -1;
            if (from < 0 || !rules.StartHunt(id)) return false;
            ghostId = id;
            ComeOut(from);
            return true;
        }

        // Her body, on the floor in front of the container she was in.
        private void ComeOut(int from)
        {
            box = from;
            var marker = session.Containers[from].transform.parent.Find("InteractPoint");
            var spot = marker ? marker.position : session.Containers[from].transform.position;
            var outward = marker ? Vector3.ProjectOnPlane(marker.forward, Vector3.up).normalized : Vector3.forward;
            // Not on top of whoever stands at the container.
            foreach (var peer in manager.ConnectedClientsList)
                if (peer.PlayerObject && peer.PlayerObject.TryGetComponent<NetworkPlayer>(out var pawn) &&
                    Vector3.ProjectOnPlane(pawn.transform.position - spot, Vector3.up).sqrMagnitude < .55f * .55f)
                {
                    spot += outward * .7f;
                    break;
                }
            if (Physics.Raycast(spot + Vector3.up * .6f, Vector3.down, out var floor, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                spot = floor.point;
            RemoveBody();
            var made = new GameObject("Ikuko (hunt)") { layer = 2 };   // Ignore Raycast: the explorers' aim goes through her
            made.transform.SetPositionAndRotation(spot + Vector3.up * .05f, Quaternion.LookRotation(outward));
            body = made.AddComponent<CharacterController>();
            body.height = session.Config.huntHeight;
            body.radius = BodyRadius;
            body.center = Vector3.up * (session.Config.huntHeight * .5f);
            body.stepOffset = .15f;
            body.skinWidth = .03f;
            body.minMoveDistance = 0f;
            yaw = made.transform.eulerAngles.y;
            move = Vector2.zero;
            vertical = 0f;
            knockLeft = 0f;
            velocity = Vector3.zero;
            lastPosition = made.transform.position;
            gait = UnityEngine.Random.value < .5f ? HuntGait.Upright : HuntGait.AllFours;
            since = session.ServerNow;
            Send();
        }

        // Her grab: the nearest living explorer in front of her, within reach and not behind a wall. A grab that
        // catches nobody holds her up for a moment (MatchRules.Whiff).
        internal void Grab()
        {
            if (!Server || !body || session.MatchOver) return;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (rules.Phase != HuntPhase.Hunting || rules.Staggered) return;
            Vector3 at = body.transform.position, forward = body.transform.forward;
            NetworkPlayer caught = null;
            float nearest = session.Config.grabRange;
            foreach (var peer in manager.ConnectedClientsList)
            {
                if (!peer.PlayerObject || !peer.PlayerObject.TryGetComponent<NetworkPlayer>(out var pawn) || !pawn.CanBeGrabbed) continue;
                var to = pawn.transform.position - at;
                float rise = Mathf.Abs(to.y);
                to.y = 0f;
                float distance = to.magnitude;
                if (distance > nearest || rise > 1f || (distance > .3f && Vector3.Angle(forward, to) > 70f)) continue;
                if (Physics.Linecast(at + Vector3.up * .8f, pawn.transform.position + Vector3.up * .8f, out var hit,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(pawn.transform)) continue;
                caught = pawn;
                nearest = distance;
            }
            if (!caught || !rules.Grab(ghostId, checked((int)caught.OwnerClientId)))
            {
                rules.Whiff();
                whiffs++;
                Send();
                return;
            }
            var toward = Vector3.ProjectOnPlane(caught.transform.position - at, Vector3.up);
            if (toward.sqrMagnitude > 1e-4f)
            {
                yaw = Quaternion.LookRotation(toward).eulerAngles.y;
                body.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            grabbedAt = session.ServerNow;
            caught.SeizedByHer(at + body.transform.forward * KneelDistance);
            Send();
        }

        // By her own choice: into the nearest free container within reach. False: none there.
        internal bool Return()
        {
            if (!Server || !body || session.MatchOver) return false;
            session.Rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            int target = NearestBox(false);
            return target >= 0 && PutBack(target, false);
        }

        // E on a door she looks at (the user, 2026-12-03: "加上开关门"): it opens or shuts as it does for an explorer
        // (NetworkPlayer.UseDoorRpc), and never shuts on somebody standing in it. A locked one only rattles: she has
        // no keys. A door she moves is not a noise she feeds on (no LocalSession.Hear). False: nothing happened.
        internal bool UseDoor(int id)
        {
            if (!Server || !body || session.MatchOver || id < 0 || id >= session.Doors.Length) return false;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (rules.Phase != HuntPhase.Hunting || rules.Staggered) return false;
            var door = session.Doors[id];
            float reach = session.Config.SearchReach + DoorSlack;
            var eye = body.transform.position + Vector3.up * session.Config.huntEyeHeight;
            if (door.IsMoving || door.WorldOpening.SqrDistance(eye) > reach * reach) return false;
            if (door.Locked) door.Rattle();
            else
            {
                if (door.IsOpen)
                {
                    if (door.WorldClosedVolume.Intersects(body.bounds)) return false;
                    foreach (var peer in manager.ConnectedClientsList)
                        if (peer.PlayerObject && peer.PlayerObject.TryGetComponent<CharacterController>(out var character) &&
                            door.WorldClosedVolume.Intersects(character.bounds)) return false;
                }
                door.IsOpen = !door.IsOpen;
            }
            if (hider) hider.DoorChanged(id, door.IsOpen);
            return true;
        }

        // Her player aims from where its own screen shows her, a little behind or ahead of the server's body.
        private const float DoorSlack = .5f;

        // The nearest container nobody is at; `anywhere`: however far, and if every one is being handled, the nearest
        // of them all (whoever is at it is pushed off, MatchRules.ReturnTo).
        private int NearestBox(bool anywhere)
        {
            var from = body.transform.position + Vector3.up * .5f;
            int best = -1, fallback = -1;
            float nearest = float.PositiveInfinity, nearestOfAll = float.PositiveInfinity;
            float reach = session.Config.returnRange;
            for (int i = 0; i < session.Containers.Length; i++)
            {
                var hull = session.Containers[i].GetComponentInChildren<Collider>();
                if (!hull) continue;
                float distance = Mathf.Sqrt(hull.bounds.SqrDistance(from));
                if (distance < nearestOfAll) { nearestOfAll = distance; fallback = i; }
                if ((!anywhere && distance > reach) || !session.Rules.CanHideIn(i) || distance >= nearest) continue;
                nearest = distance;
                best = i;
            }
            return best >= 0 || !anywhere ? best : fallback;
        }

        private bool PutBack(int target, bool force)
        {
            if (target < 0 || !session.Rules.ReturnTo(ghostId, target, force)) return false;
            box = target;
            RemoveBody();
            if (hider) hider.PutIn(target);
            Send();
            return true;
        }

        // A talisman stuck on her (rework section 3): whoever she holds is free, she is thrown back and dazed.
        // False: she is not out.
        internal bool Repel()
        {
            if (!Server || !body) return false;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (rules.Phase != HuntPhase.Hunting && rules.Phase != HuntPhase.Holding) return false;
            rules.Repel();
            repels++;
            knock = -body.transform.forward * (session.Config.knockbackDistance / KnockSeconds);
            knockLeft = KnockSeconds;
            Send();
            return true;
        }

        // A weapon hit her (rework 2.6). False: out of reach (she hides) or already down. The last of her health ends
        // the match where she stands.
        internal bool Strike(int byExplorer, double amount)
        {
            if (!Server) return false;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (!rules.Damage(byExplorer, amount)) return false;
            hits++;
            if (rules.Phase == HuntPhase.Dead && body)
            {
                Fell = body.transform.position;
                FellYaw = body.transform.eulerAngles.y;
            }
            Send();
            if (rules.Phase == HuntPhase.Dead) session.CheckEnding(byExplorer);
            return true;
        }

        private void RemoveBody()
        {
            if (body) Destroy(body.gameObject);
            body = null;
            velocity = Vector3.zero;
        }

        private void Send()
        {
            if (!Server) return;
            var rules = session.Rules;
            var next = new Snapshot
            {
                Phase = rules.Phase, Gait = gait, Position = body ? body.transform.position : lastPosition, Velocity = velocity,
                Yaw = body ? body.transform.eulerAngles.y : yaw, Held = rules.Held, GrabbedAt = grabbedAt, Since = since,
                Box = rules.Phase == HuntPhase.Hidden ? -1 : box, Whiffs = whiffs, Repels = repels, Executions = executions, Hits = hits,
                Final = rules.FinalHunt,
            };
            Apply(next);
            using (var writer = new FastBufferWriter(128, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)next.Phase);
                writer.WriteValueSafe((byte)next.Gait);
                writer.WriteValueSafe(next.Position);
                writer.WriteValueSafe(next.Velocity);
                writer.WriteValueSafe(next.Yaw);
                writer.WriteValueSafe(next.Held);
                writer.WriteValueSafe(next.GrabbedAt);
                writer.WriteValueSafe(next.Since);
                writer.WriteValueSafe(next.Box);
                writer.WriteValueSafe(next.Whiffs);
                writer.WriteValueSafe(next.Repels);
                writer.WriteValueSafe(next.Executions);
                writer.WriteValueSafe(next.Hits);
                writer.WriteValueSafe(next.Final);
                foreach (ulong client in manager.ConnectedClientsIds)
                    if (client != manager.LocalClientId)
                        manager.CustomMessagingManager.SendNamedMessage(Message, client, writer);
            }
        }

        internal void Receive(ulong sender, FastBufferReader reader)
        {
            if (!manager || manager.IsServer) return;
            try
            {
                var next = new Snapshot();
                reader.ReadValueSafe(out byte phase);
                reader.ReadValueSafe(out byte walk);
                reader.ReadValueSafe(out next.Position);
                reader.ReadValueSafe(out next.Velocity);
                reader.ReadValueSafe(out next.Yaw);
                reader.ReadValueSafe(out next.Held);
                reader.ReadValueSafe(out next.GrabbedAt);
                reader.ReadValueSafe(out next.Since);
                reader.ReadValueSafe(out next.Box);
                reader.ReadValueSafe(out next.Whiffs);
                reader.ReadValueSafe(out next.Repels);
                reader.ReadValueSafe(out next.Executions);
                reader.ReadValueSafe(out next.Hits);
                reader.ReadValueSafe(out next.Final);
                next.Phase = (HuntPhase)phase;
                next.Gait = (HuntGait)walk;
                Apply(next);
            }
            catch (OverflowException) { }
        }

        // ------------------------------------------------------------------ every screen

        private HakoOnnaHunter her;
        private HakoOnnaGhost bursting;
        private HuntAtmosphere atmosphere;
        private ExplorerExecution execution;
        private NetworkPlayer heldPawn;
        private Vector3 shownPosition;
        private float shownYaw, vanish, fallFor;
        private bool pendingWhiff, pendingRepel, pendingExecution, pendingHit, executing, blacked, emerging, openedBox, mine;
        private AudioSource feet, strain;
        private float strideLeft;
        private bool leftFoot;
        private int emergeBox = -1, lastCry = -1;
        private bool raged;
        private float nextCryAt;

        private void Apply(Snapshot next)
        {
            if (hasState)
            {
                pendingWhiff |= next.Whiffs != state.Whiffs;
                pendingRepel |= next.Repels != state.Repels;
                pendingExecution |= next.Executions != state.Executions;
                pendingHit |= next.Hits != state.Hits;
            }
            // A new hunt starts where she comes out, not where the last one ended.
            if (next.Phase != HuntPhase.Hidden && (!hasState || state.Phase == HuntPhase.Hidden))
            {
                shownPosition = next.Position;
                shownYaw = next.Yaw;
            }
            state = next;
            hasState = true;
            stateAt = Time.unscaledTime;
        }

        private NetworkHider MyHider()
        {
            var pawn = manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            return pawn && pawn.TryGetComponent<NetworkHider>(out var mineHider) ? mineHider : null;
        }

        private void Update()
        {
            if (!session || !manager) return;
            if (!manager.IsListening)
            {
                if (hasState || her) Clear();
                return;
            }
            if (Application.isBatchMode) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DevKeys();
#endif
            var own = MyHider();
            mine = own;
            if (pendingHit)
            {
                pendingHit = false;
                Sound("Hunt_Hit", null, shownPosition + Vector3.up * .8f, YelpNear, YelpFar);
            }
            if (own) own.ShowHunt(hasState && state.Phase != HuntPhase.Hidden);
            bool live = hasState && state.Phase != HuntPhase.Hidden && !session.MatchOver;
            SetAtmosphere(live && state.Phase != HuntPhase.Dead);
            if (!live)
            {
                // Beaten down as the match ends: she goes on falling until the ending's picture has gone to black.
                if (her && session.MatchOver && hasState && state.Phase == HuntPhase.Dead && (fallFor += Time.unscaledDeltaTime) < .6f)
                {
                    if (her.Action != HuntClip.Death)
                    {
                        DropHold(false);
                        her.Die();
                    }
                    return;
                }
                Withdraw();
                return;
            }
            fallFor = 0f;
            vanish = 0f;
            Scream();
            float emerged = (float)(session.ServerNow - state.Since);
            if (state.Phase == HuntPhase.Emerging) Emerge(emerged);
            else EndEmerge();
            if (!her)
            {
                if (state.Phase == HuntPhase.Emerging && emerged < AppearAt) return;
                her = HakoOnnaHunter.Spawn();
                her.Gait = HuntGait.AllFours;
                her.Pose(HuntClip.Crouch, 0f);
                if (mine) her.SetShadowOnly(true);
                shownPosition = state.Position;
                shownYaw = state.Yaw;
                if (state.Phase == HuntPhase.Emerging) Sound("Hunt_Emerge", null, shownPosition + Vector3.up * .3f, YelpNear, FoleyFar + 4f);
            }
            float dt = Time.deltaTime;
            var target = state.Position + state.Velocity * Mathf.Min(Time.unscaledTime - stateAt, .12f);
            shownPosition = (target - shownPosition).sqrMagnitude > 9f ? target : Vector3.Lerp(shownPosition, target, 1f - Mathf.Exp(-16f * dt));
            shownYaw = Mathf.LerpAngle(shownYaw, state.Yaw, 1f - Mathf.Exp(-14f * dt));
            her.transform.SetPositionAndRotation(shownPosition, Quaternion.Euler(0f, shownYaw, 0f));
            her.Alpha = state.Phase == HuntPhase.Emerging ? Mathf.Clamp01((emerged - AppearAt) / AppearSeconds) : 1f;
            // She comes out crouching, then takes this hunt's gait.
            her.Gait = state.Phase == HuntPhase.Emerging ? HuntGait.AllFours : state.Gait;
            her.Speed = state.Phase == HuntPhase.Hunting ? state.Velocity.magnitude : 0f;
            Steps(dt);
            if (pendingWhiff)
            {
                pendingWhiff = false;
                her.Grab();
                Sound("Hunt_Whiff", her.transform, Vector3.up * .8f, FoleyNear, FoleyFar);
            }
            if (pendingRepel)
            {
                pendingRepel = false;
                DropHold(false);
                her.Knockback();
                Sound("Hunt_Knockback", her.transform, Vector3.up * .8f, YelpNear, YelpFar);
            }
            if (state.Phase == HuntPhase.Dead && her.Action != HuntClip.Death)
            {
                DropHold(false);
                her.Die();
            }
        }

        // The final hunt (rework 2.2): one scream of rage the moment the fire is lit, as loud everywhere in the house
        // but from where she is, then a cry from her every four to seven seconds, never the same one twice running.
        private void Scream()
        {
            if (!state.Final || state.Phase == HuntPhase.Dead) return;
            if (!raged)
            {
                raged = true;
                var rage = Resources.Load<AudioClip>("Foley/FinalHunt_Rage");
                Voice(rage, null, shownPosition + Vector3.up, 500f, 600f);
                nextCryAt = Time.time + (rage ? rage.length : 4.8f) + UnityEngine.Random.Range(1f, 3f);
                return;
            }
            if (!her || Time.time < nextCryAt) return;
            int cry = UnityEngine.Random.Range(0, 3);
            if (cry == lastCry) cry = (cry + 1) % 3;
            lastCry = cry;
            Voice(Resources.Load<AudioClip>("Foley/FinalHunt_Cry_" + "ABC"[cry]), her.transform, Vector3.up * .9f, CryNear, CryFar);
            nextCryAt = Time.time + UnityEngine.Random.Range(4f, 7f);
        }

        // One of the hunt's own sounds (Foley/<name>), on `on` at `at` or, without it, at the point `at`.
        private static AudioSource Sound(string name, Transform on, Vector3 at, float near, float far, float volume = 1f) =>
            Voice(Resources.Load<AudioClip>("Foley/" + name), on, at, near, far, volume);

        // Her feet: the house's own footsteps for the floor she is on, bare and a little lighter than a grown-up in
        // shoes (she is their height now, HakoOnnaHunter.Stature), more of them on all fours.
        private void Steps(float dt)
        {
            if (state.Phase != HuntPhase.Hunting || her.Speed < 1f || session.Foley == null)
            {
                strideLeft = 0f;
                return;
            }
            strideLeft -= her.Speed * dt;
            if (strideLeft > 0f) return;
            bool crawling = state.Gait == HuntGait.AllFours;
            strideLeft += crawling ? CrawlStride : RunStride;
            leftFoot = !leftFoot;
            var clip = session.Foley.Step(session.Foley.SurfaceAt(shownPosition), leftFoot);
            if (!clip) return;
            if (!feet)
            {
                feet = HouseFoley.Source(her.gameObject, 1f);
                feet.maxDistance = StepFar;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (TestLogSounds && leftFoot) Debug.Log("[Hunt sound] step " + clip.name + (crawling ? " (all fours)" : " (upright)"));
#endif
            feet.pitch = (crawling ? 1.05f : 1.15f) + UnityEngine.Random.Range(-.06f, .06f);
            feet.PlayOneShot(clip, crawling ? .55f : .75f);
        }

        private static AudioSource Voice(AudioClip clip, Transform on, Vector3 at, float near, float far, float volume = 1f)
        {
            if (!clip) return null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (TestLogSounds) Debug.Log("[Hunt sound] " + clip.name);
#endif
            var made = new GameObject("Ikuko's voice");
            if (on)
            {
                made.transform.SetParent(on, false);
                made.transform.localPosition = at;
            }
            else made.transform.position = at;
            var source = made.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = near;
            source.maxDistance = far;
            source.volume = volume;
            source.Play();
            Destroy(made, clip.length + .2f);
            return source;
        }

        // She is back in a container (or the match is over): she fades where she stood.
        private void Withdraw()
        {
            EndEmerge();
            DropHold(false);
            pendingWhiff = pendingRepel = pendingExecution = false;
            if (!her) return;
            vanish += Time.deltaTime;
            her.Speed = 0f;
            her.Alpha = 1f - vanish / VanishSeconds;
            if (vanish < VanishSeconds && !session.MatchOver) return;
            Destroy(her.gameObject);
            her = null;
        }

        // The first moment: the container flies open and she bursts out of it (the approved lunge of the opening
        // kill), then she is on the floor in front of it. Not on her own screen (its view is inside the container),
        // not from a padlocked container and not from the drawers of a chest: there she only appears in front.
        private void Emerge(float t)
        {
            if (!emerging)
            {
                emerging = true;
                emergeBox = state.Box;
                openedBox = false;
                if (!mine && emergeBox >= 0 && emergeBox < session.Containers.Length && t < LungeSeconds)
                {
                    var visual = session.Containers[emergeBox];
                    if (!visual.IsLocked && HakoOnnaGhost.KindIndex(visual.transform) >= 0 &&
                        HakoOnnaGhost.Kinds[HakoOnnaGhost.KindIndex(visual.transform)] != "Tansu")
                    {
                        openedBox = !visual.IsOpen;
                        visual.IsOpen = true;
                        bursting = HakoOnnaGhost.Spawn(visual);
                    }
                }
            }
            if (bursting)
            {
                bursting.Lunge = Mathf.Clamp01(t / LungeSeconds);
                if (t >= LungeSeconds)
                {
                    Destroy(bursting.gameObject);
                    bursting = null;
                }
            }
            if (openedBox && t >= ShutAt) ShutEmergeBox();
        }

        private void EndEmerge()
        {
            if (bursting) Destroy(bursting.gameObject);
            bursting = null;
            if (openedBox) ShutEmergeBox();
            emerging = false;
        }

        // Shut again, unless someone is searching it and has it open.
        private void ShutEmergeBox()
        {
            openedBox = false;
            if (!session || emergeBox < 0 || emergeBox >= session.Containers.Length) return;
            foreach (var spawned in manager.SpawnManager.SpawnedObjectsList)
                if (spawned.TryGetComponent<NetworkPlayer>(out var pawn) && pawn.OpenBox == emergeBox) return;
            session.Containers[emergeBox].IsOpen = false;
        }

        private void LateUpdate()
        {
            if (!session || !manager || !manager.IsListening)
            {
                DropHold(false);
                return;
            }
            if (her) PoseHold();
            else DropHold(false);
            if (!mine || !hasState || state.Phase == HuntPhase.Hidden || session.MatchOver) return;
            var own = MyHider();
            if (own) own.HuntCamera(shownPosition, shownYaw, heldPawn && her ? her.transform.TransformPoint(HakoOnnaHunter.VictimEyes) : (Vector3?)null);
        }

        // Whoever she holds, on their knees in front of her, and the view of the one it is happening to.
        private void PoseHold()
        {
            // The neck broke on the server: the body stays where it was killed.
            if (pendingExecution)
            {
                pendingExecution = false;
                DropHold(true);
            }
            long held = state.Phase == HuntPhase.Holding ? state.Held : -1;
            if (heldPawn && (held < 0 || heldPawn.OwnerClientId != (ulong)held || !heldPawn.IsSpawned)) DropHold(false);
            if (held >= 0 && !heldPawn)
            {
                heldPawn = session.PawnOf(held);
                if (heldPawn)
                {
                    // The owner's first-person model is only arms: the whole body there is the one that casts the shadow.
                    var model = heldPawn.IsOwner && heldPawn.BodyShadow ? heldPawn.BodyShadow : heldPawn.Visual;
                    execution = model ? new ExplorerExecution(model, her) : null;
                    executing = blacked = false;
                    heldPawn.BeginHeld(her.Face);
                    // Her hands on their head, their knees on the floor, and the strain of it until the neck goes.
                    var between = Vector3.forward * .3f + Vector3.up * .8f;
                    Sound("Hunt_Grab", her.transform, between, FoleyNear, FoleyFar);
                    strain = Sound("Hunt_Hold", her.transform, between, FoleyNear, FoleyFar, .8f);
                    if (strain) strain.time = Mathf.Clamp((float)(session.ServerNow - state.GrabbedAt), 0f, strain.clip.length - .05f);
                }
            }
            if (heldPawn)
            {
                // The last of the six seconds is the execution itself: the neck is wrung just as the rules take them.
                float h = (float)(session.ServerNow - state.GrabbedAt);
                float executeAt = (float)settings.ExecuteSeconds - HakoOnnaHunter.WringEnd;
                if (h < executeAt && !executing) her.Hold(h / executeAt);
                else if (!executing)
                {
                    executing = true;
                    her.Execute();
                    // Her mouth comes down on them: the scream of the opening kill, in their face.
                    Sound("HiderShriek", her.transform, Vector3.up * .95f + Vector3.forward * .1f, YelpNear, YelpFar);
                }
                float wring = executing ? Mathf.InverseLerp(HakoOnnaHunter.WringStart, HakoOnnaHunter.WringEnd, h - executeAt) : 0f;
                execution?.Apply(h / SettleSeconds, wring, Time.time);
                if (heldPawn.IsOwner)
                {
                    var eye = her.transform.TransformPoint(HakoOnnaHunter.VictimEyes);
                    var at = her.Mouth ? her.Mouth.position : her.Face.position;
                    heldPawn.HeldCamera(eye, Quaternion.LookRotation(at - eye, Vector3.up), h / SettleSeconds);
                    if (wring >= 1f && !blacked)
                    {
                        blacked = true;
                        heldPawn.BlackOut(3f);
                    }
                }
            }
        }

        // `killed`: the execution ran its course and the body is left lying; otherwise the explorer is free again
        // (a talisman, she was beaten down, they left the match).
        private void DropHold(bool killed)
        {
            if (execution != null)
            {
                if (killed) execution.Leave();
                else execution.End();
            }
            if (killed && her)
            {
                var neck = her.transform.TransformPoint(HakoOnnaHunter.VictimHead);
                Sound("Hunt_NeckSnap", null, neck, FoleyNear, FoleyFar);
                Sound("Hunt_BodyFall", null, neck - Vector3.up * .5f, FoleyNear, FoleyFar);
            }
            if (strain) Destroy(strain.gameObject);
            strain = null;
            execution = null;
            if (heldPawn)
            {
                if (killed) heldPawn.DieHeld();
                else heldPawn.EndHeld();
            }
            heldPawn = null;
            if (!killed && her && (her.Action == HuntClip.Hold || her.Action == HuntClip.Execute)) her.Release();
            executing = blacked = false;
        }

        private void SetAtmosphere(bool on)
        {
            if (!atmosphere)
            {
                if (!on) return;
                atmosphere = FindFirstObjectByType<HuntAtmosphere>();
                if (!atmosphere) return;
            }
            if (atmosphere.IsHunting != on) atmosphere.SetHunt(on);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Until the talismans and the weapons are in: on the host, F9 is a talisman stuck on her, F10 a blow of 100 from
        // the host's own explorer, F11 fills her energy.
        // The shot tool (HuntShots): it steers her instead of her player's keys, picks the gait, sets her down
        // somewhere, and may keep the match from ending on an execution.
        internal bool TestDriven, TestKeepMatch;
        internal static bool TestLogSounds;
        internal void TestSteer(Vector2 direction, float facing) => Steer(direction, facing);
        internal void TestGait(HuntGait chosen)
        {
            gait = chosen;
            Send();
        }
        internal void TestPlace(Vector3 at, float facing)
        {
            if (!body) return;
            body.enabled = false;
            body.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, facing, 0f));
            body.enabled = true;
            yaw = facing;
            Send();
        }

        private void DevKeys()
        {
            if (!Server) return;
            var keys = UnityEngine.InputSystem.Keyboard.current;
            if (keys == null) return;
            if (keys.f9Key.wasPressedThisFrame) Repel();
            if (keys.f10Key.wasPressedThisFrame) Strike(checked((int)manager.LocalClientId), 100);
            if (keys.f11Key.wasPressedThisFrame) session.Rules.GainEnergy(100);
        }
#endif
    }
}
