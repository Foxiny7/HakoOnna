using System.Collections.Generic;
using HakoOnna.Art;
using HakoOnna.Localization;
using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HakoOnna.Multiplayer
{
    // What the things in the bag do, on the pawn's side (rework 2.1, 2.6, section 3, 7.6–7.15). The rules are
    // MatchRules.Items.cs; what the house shows is LocalSession.Items.cs.
    //   Left button with a thing in hand: a talisman is stuck on a container (held) or on her (a press, close to her);
    //     the tonic is drunk (held); a trap is set (held); a blade swings, the shotgun fires; the dip needle, the blood
    //     mirror, her photo frame and the kokkuri sheet are used; the camera takes a picture.
    //   R: the flashlight gets a battery, the camera a roll of film (both held); the shotgun is reloaded (one press: the
    //     reload runs to the end of the hands' animation, and only then does the gun fire).
    //   E at an oil lamp, with matches in the bag: the lamp is lit.
    //   Held by her with a charm or a talisman in the bag: the keys shown, in order, in time (self-rescue).
    // Also here: the flashlight's charge, the thermometer and the metal detector, the five personal routes (7.14), and
    // the task list at the left edge (7.11). The bag's charge gauges and waits: NetworkPlayer.ItemWaits.cs.
    // What the hands do with all this is NetworkPlayer.Hands.cs (the art's ExplorerHands); the calls into it are marked
    // "hands". Not here yet: the sounds of all this, and Miho's picture of a teammate being dragged into a container.
    public sealed partial class NetworkPlayer
    {
        internal enum Use : byte { None, Ofuda, Tonic, Reload, Battery, Trap, Film }
        private enum Said : byte { GunEmpty, NoFilm, PhotoCaught, PhotoNothing, PersonalDone, Snared, Freed, NoShells, FilmLeft }

        private const float NoteSeconds = 6f;
        private const int Miho = 1, Kenta = 2, Yuka = 3, Naoki = 4;
        private static readonly string[] UseKeys =
            { "", "hud.sticking", "hud.drinking", "hud.reloading", "hud.swapping", "hud.settingTrap", "hud.loadingFilm" };
        private static readonly string[] SaidKeys =
        {
            "hud.gunEmpty", "hud.noFilm", "hud.photoCaught", "hud.photoNothing", "hud.personalDone", "hud.snared",
            "hud.freed", "hud.noShells", "hud.filmLeft",
        };
        private static readonly string[] ThermoKeys = { "hud.thermoLow", "hud.thermoMid", "hud.thermoHigh" };
        private static readonly string[] NeedleKeys = { "hud.needleDown", "hud.needleLevel", "hud.needleUp" };
        private static readonly string[] MirrorKeys = { "hud.mirrorFar", "hud.mirrorMid", "hud.mirrorNear" };
        // In the order of HakoOnnaGhost.Kinds.
        private static readonly string[] KindKeys =
        {
            "hud.kindOshiire", "hud.kindYofukuTansu", "hud.kindChaTansu", "hud.kindGetaBako", "hud.kindTansu",
            "hud.kindNagamochi", "hud.kindTsuzura", "hud.kindKomebitsu",
        };
        // In the order of ExplorerVisual.Names.
        private static readonly string[] PersonalKeys =
            { "hud.personalDaisuke", "hud.personalMiho", "hud.personalKenta", "hud.personalYuka", "hud.personalNaoki" };
        private static readonly string[] RescueLetters = { "Q", "E", "R", "F" };
        private static readonly RaycastHit[] lampHits = new RaycastHit[8];

        // For the owner only: what the rules know about the things carried. Bits 0–1: the thermometer's step + 1
        // (0 without one); 2–8: the flashlight's charge in percent; 9–10: shells in the barrels; 11–16: loose shells;
        // 17–19: pictures on the roll; 20: the tonic works; 21: caught in a trap; 22–28: the walkie-talkie's charge in
        // percent (rework 7.4, 7.9).
        private readonly NetworkVariable<int> itemState = new(100 << 2 | 100 << 22, NetworkVariableReadPermission.Owner);
        // The box key the metal detector points out (a ground item's network id; 0: none).
        private readonly NetworkVariable<ulong> detected = new(0, NetworkVariableReadPermission.Owner);
        // For everyone: 255 while the flashlight has charge to spare, less as it runs low (the beam dims).
        private readonly NetworkVariable<byte> lampLevel = new(255);

        // Owner.
        private Use use;
        private int useId = -1, useKind = -1;
        private bool useOnKey;
        private double useStart;
        private float useSeconds;
        private OilLampVisual aimedLamp;
        private string itemNote = "";
        private float itemNoteUntil, kick;
        private int[] rescueRow;
        private int rescueNext;
        private float rescueUntil, rescueSpan;
        private bool personalDone, rescueHeld;

        // Server.
        private Use serverUse;
        private int serverUseId = -1, itemTicks;
        private ItemKind serverUseKind;
        private double serverUseEnds;
        private bool wasHeldByHer, seenInHunt;
        private float snaredUntil;
        private readonly HashSet<int> roomsSeen = new HashSet<int>();

        private int ThermoStep => (itemState.Value & 3) - 1;
        private int ChargePercent => (itemState.Value >> 2) & 127;
        private int LoadedShells => (itemState.Value >> 9) & 3;
        private int SpareShells => (itemState.Value >> 11) & 63;
        private int ShotsLeft => (itemState.Value >> 17) & 7;
        private bool TonicWorks => (itemState.Value & (1 << 20)) != 0;
        private bool Caught => (itemState.Value & (1 << 21)) != 0;
        private int RadioPercent => (itemState.Value >> 22) & 127;

        private int Seat => session.CharacterFor(OwnerClientId);
        private ItemKind? HeldNow => selected.Value >= 0 && selected.Value < explorer.Capacity ? explorer.Inventory[selected.Value] : null;
        private static bool Unit(Vector3 direction) => float.IsFinite(direction.sqrMagnitude) && Mathf.Abs(direction.sqrMagnitude - 1) < .01f;
        private bool ItemActor => explorer != null && RouteActor && serverUse == Use.None && !HeldByHer;
        // Server, FixedUpdate: a trap's hold on the legs.
        private float ItemSpeed => Time.fixedTime < snaredUntil ? config.trapSpeed : 1f;
        // Server: the tonic is at work, running costs nothing.
        private bool Tireless => session.Rules != null && session.Rules.Tireless(PlayerId);
        // Server, ToggleLampRpc: a flat flashlight does not switch on.
        private bool LampHasCharge => session.Rules == null || session.Rules.LampCharge(PlayerId) > 0;

        // OnNetworkSpawn, after the bag exists. Rework 7.13: Miho starts with her camera, Naoki with his car key.
        // Not in the quick test launches, which place nothing in the house.
        private void InitializeItems()
        {
            if (!IsServer || session.LootSeed == 0) return;
            int seat = Seat;
            var start = seat == Miho ? ItemKind.Camera : seat == Naoki ? ItemKind.CarKey : (ItemKind?)null;
            if (start.HasValue && explorer.Receive(start.Value, 1) >= 0) SyncBag();
            // Rework 7.4: two explorers drawn at the start each have a walkie-talkie (LocalSession.Voice.cs).
            if (session.StartsWithRadio(seat) && explorer.Receive(ItemKind.Radio, 1) >= 0) SyncBag();
        }

        // ---------------------------------------------------------------- owner: the keys

        // Owner, from UpdateSearchInput once the aims are known. `free`: the keys are the pawn's and no container is
        // open. True: the press was spent here, or something is being done that nothing else may interrupt.
        private bool UseItems(Keyboard keyboard, bool free, Vector3 direction)
        {
            var mouse = Mouse.current;
            bool nothingAimed = aimed < 0 && aimedDoor < 0 && !aimedGround && !aimedSafe && !aimedGate && !aimedWell && !aimedFire && !aimedShed &&
                !aimedCorpse;
            aimedLamp = free && nothingAimed ? LampAt(direction) : null;
            if (use != Use.None)
            {
                // The shotgun's reload runs to its end once begun: one press of R, and the gun fires again only once the
                // hands have put in every shell they show and shut it (the user, 2026-12-03: firing in the middle of the
                // reload looked wrong; letting go of R used to stop it with nothing loaded while the hands went on).
                // Putting the gun away, a search or her hands still end it on the server (TickUse).
                bool on = use == Use.Reload ? HeldKind == useKind :
                    free && (useOnKey ? keyboard.rKey.isPressed : mouse != null && mouse.leftButton.isPressed) &&
                    HeldKind == useKind && (use != Use.Ofuda || aimed == useId);
                if (!on)
                {
                    use = Use.None;
                    EndUseRpc();
                }
                return on;
            }
            if (!free) return false;
            if (aimedLamp && keyboard.eKey.wasPressedThisFrame)
            {
                if (!aimedLamp.IsLit && Carried(ItemKind.Matches) > 0) LightLampRpc(aimedLamp.Id, direction);
                return true;
            }
            if (HeldKind < 0) return false;
            var kind = (ItemKind)HeldKind;
            if (keyboard.rKey.wasPressedThisFrame)
            {
                if (kind == ItemKind.Shotgun) return BeginUse(Use.Reload, true, direction);
                if (kind == ItemKind.Flashlight && Carried(ItemKind.Batteries) > 0 && ChargePercent < 100) return BeginUse(Use.Battery, true, direction);
                if (kind == ItemKind.Radio && Carried(ItemKind.Batteries) > 0 && RadioPercent < 100) return BeginUse(Use.Battery, true, direction);
                if (kind == ItemKind.Camera) return BeginUse(Use.Film, true, direction);
            }
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return false;
            switch (kind)
            {
                case ItemKind.Ofuda:
                    // Close to her while she is out, it goes on her; otherwise on the container looked at.
                    if (session.Hunt && session.Hunt.Out &&
                        Vector3.Distance(transform.position, session.Hunt.Position) <= config.ofudaReach + 1f) OfudaOnHerRpc(direction);
                    else if (aimed >= 0) return BeginUse(Use.Ofuda, false, direction, aimed);
                    return true;
                case ItemKind.Tonic: return BeginUse(Use.Tonic, false, direction);
                case ItemKind.Trap: return BeginUse(Use.Trap, false, direction);
                case ItemKind.Nata:
                case ItemKind.Kama:
                case ItemKind.Bokken:
                case ItemKind.Shotgun:
                    SwingRpc(direction);
                    return true;
                case ItemKind.DipNeedle:
                case ItemKind.BloodMirror:
                case ItemKind.PhotoFrame:
                case ItemKind.Kokkuri:
                    // Still waiting: nothing is said, the countdown on its place in the bag is enough (the user, 2026-12-03).
                    if (!WaitOf(kind, out _, out _)) IntelRpc(kind);
                    return true;
                case ItemKind.Camera:
                    ShutterRpc(direction);
                    return true;
            }
            return false;
        }

        private bool BeginUse(Use what, bool onKey, Vector3 direction, int id = -1)
        {
            use = what;
            useId = id;
            useKind = HeldKind;
            useOnKey = onKey;
            useSeconds = 0;
            BeginUseRpc(what, id, direction);
            return true;
        }

        // The oil lamp looked at: its trigger is on the Ignore Raycast layer, like the things on the ground.
        private OilLampVisual LampAt(Vector3 direction)
        {
            if (OilLampVisual.All.Count == 0) return null;
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            float reach = config.SearchReach;
            if (SightRay(eye, direction, out var wall, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                reach = wall.distance + .3f;
            int count = Physics.RaycastNonAlloc(new Ray(eye, direction), lampHits, reach, Physics.IgnoreRaycastLayer, QueryTriggerInteraction.Collide);
            OilLampVisual nearest = null;
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var lamp = lampHits[i].collider.GetComponentInParent<OilLampVisual>();
                if (!lamp || lampHits[i].distance >= best) continue;
                best = lampHits[i].distance;
                nearest = lamp;
            }
            return nearest;
        }

        // ---------------------------------------------------------------- server: where she is

        private Vector3 HerFeet => IsServer ? session.Hunt.ServerPosition : session.Hunt.Position;

        // A clear line from this explorer's eyes to a point; the other explorers do not block it.
        private bool ClearTo(Vector3 point)
        {
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            var to = point - eye;
            float far = to.magnitude;
            return far < .05f || !SightRay(eye, to / far, out var hit, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.collider.GetComponentInParent<NetworkPlayer>();
        }

        // She is out of her container, within `reach` of the eyes and `degrees` of where they look, nothing between.
        private bool AimsAtHer(Vector3 direction, float reach, float degrees)
        {
            var rules = session.Rules;
            if (!session.Hunt || rules.Phase == HuntPhase.Hidden || rules.Phase == HuntPhase.Dead) return false;
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            var feet = HerFeet;
            for (int i = 0; i < 3; i++)
            {
                var point = feet + Vector3.up * (config.huntHeight * (.2f + .3f * i));
                var to = point - eye;
                float far = to.magnitude;
                if (far > reach + .3f) continue;
                float body = Mathf.Atan2(.3f, Mathf.Max(.3f, far)) * Mathf.Rad2Deg;
                if (Vector3.Angle(direction, to) <= degrees + body && ClearTo(point)) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- server: what is held down

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void BeginUseRpc(Use what, int id, Vector3 direction)
        {
            double now = NetworkManager.ServerTime.Time;
            float seconds = 0;
            var held = explorer != null ? HeldNow : null;
            if (ItemActor && Unit(direction) && held.HasValue)
            {
                var rules = session.Rules;
                rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
                switch (what)
                {
                    case Use.Ofuda:
                        if (held == ItemKind.Ofuda && id >= 0 && id < session.Containers.Length && !rules.SealVoid &&
                            !session.Containers[id].IsOpen && LookTarget(direction) == id) seconds = config.ofudaStickSeconds;
                        break;
                    case Use.Tonic:
                        if (held == ItemKind.Tonic) seconds = config.tonicHoldSeconds;
                        break;
                    case Use.Reload:
                        // As long as the hands take to put the shells in (ExplorerHands.ReloadSeconds).
                        if (held == ItemKind.Shotgun && rules.CanReload(PlayerId)) seconds = ExplorerHands.ReloadSeconds(ReloadShells());
                        else if (held == ItemKind.Shotgun && rules.Loaded < rules.Items.Chambers) SayRpc(Said.NoShells);
                        break;
                    case Use.Battery:
                        if (held == ItemKind.Flashlight && explorer.Has(ItemKind.Batteries) && rules.LampCharge(PlayerId) < 1)
                        {
                            seconds = config.batterySwapSeconds;
                            // The flashlight is off while its battery is out (rework 7.9).
                            lampOn.Value = false;
                        }
                        else if (held == ItemKind.Radio && explorer.Has(ItemKind.Batteries) && rules.RadioCharge(PlayerId) < 1)
                            seconds = config.batterySwapSeconds;
                        break;
                    case Use.Trap:
                        if (held == ItemKind.Trap && controller.isGrounded) seconds = config.trapSetSeconds;
                        break;
                    case Use.Film:
                        if (held == ItemKind.Camera && explorer.Has(ItemKind.Film) && rules.Shots == 0) seconds = config.filmLoadSeconds;
                        else if (held == ItemKind.Camera) SayRpc(rules.Shots > 0 ? Said.FilmLeft : Said.NoFilm);
                        break;
                }
            }
            if (seconds > 0)
            {
                serverUse = what;
                serverUseId = id;
                serverUseKind = held.Value;
                serverUseEnds = now + seconds;
                PlayHandsFor(what);   // hands
                // The battery and the film have no hand action, only their sound (NetworkPlayer.ItemSounds.cs).
                if (what == Use.Battery || what == Use.Film) ItemSoundRpc(what == Use.Battery ? ItemCue.Battery : ItemCue.Film);
            }
            UseReplyRpc(what, now, seconds);
        }

        // seconds 0: refused, let go of, or done.
        [Rpc(SendTo.Owner)]
        private void UseReplyRpc(Use what, double start, float seconds)
        {
            if (use != what) return;
            if (seconds <= 0)
            {
                use = Use.None;
                return;
            }
            useStart = start;
            useSeconds = seconds;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void EndUseRpc() => EndServerUse(false);

        private void EndServerUse(bool tell)
        {
            if (serverUse == Use.None) return;
            var what = serverUse;
            serverUse = Use.None;
            if (tell) UseReplyRpc(what, 0, 0);
            // Let go of: the rest of the battery's or the film's sound is not heard.
            if (what == Use.Battery || what == Use.Film) ItemSoundRpc(ItemCue.Stop);
        }

        // Server, FixedUpdate: the held thing takes its time; switching to something else, walking off or being
        // seized ends it, and nothing is spent.
        private void TickUse(bool alive)
        {
            var rules = session.Rules;
            bool keep = alive && !rules.IsHeld(PlayerId) && searching < 0 && HeldNow == serverUseKind;
            if (keep && serverUse == Use.Ofuda)
            {
                var eye = transform.position + Vector3.up * CurrentEyeHeight;
                var box = session.Containers[serverUseId].GetComponentInChildren<Collider>();
                keep = box && (box.ClosestPoint(eye) - eye).magnitude <= config.SearchReach + .4f && !session.Containers[serverUseId].IsOpen;
            }
            if (!keep)
            {
                EndServerUse(true);
                return;
            }
            if (NetworkManager.ServerTime.Time < serverUseEnds) return;
            var what = serverUse;
            int id = serverUseId;
            serverUse = Use.None;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            switch (what)
            {
                case Use.Ofuda:
                    StickOfuda(id);
                    break;
                case Use.Tonic:
                    if (rules.DrinkTonic(PlayerId))
                    {
                        stamina.Value = 1f;
                        exhausted.Value = false;
                    }
                    break;
                case Use.Reload:
                    rules.Reload(PlayerId);
                    break;
                case Use.Battery:
                    if (serverUseKind == ItemKind.Radio) rules.SwapRadioBattery(PlayerId);
                    else rules.SwapBattery(PlayerId);
                    break;
                case Use.Trap:
                    var ahead = transform.position + transform.forward * .7f + Vector3.up * .5f;
                    if (Physics.Raycast(ahead, Vector3.down, out var floor, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                        floor.normal.y > .7f && !floor.collider.GetComponentInParent<NetworkPlayer>() && rules.SetTrap(PlayerId))
                        session.SetTrap(floor.point, transform.eulerAngles.y);
                    break;
                case Use.Film:
                    rules.LoadFilm(PlayerId);
                    break;
            }
            SyncBag();
            SyncItemState();
            UseReplyRpc(what, 0, 0);
        }

        // The talisman on a container, unopened (rework 2.1).
        private void StickOfuda(int id)
        {
            var rules = session.Rules;
            switch (rules.StickOfuda(PlayerId, id))
            {
                case OfudaResult.Wasted:
                    session.Tell(LocalSession.HouseEvent.OfudaWasted, id);
                    break;
                case OfudaResult.Sealed:
                    session.PushOff(id);
                    session.Tell(LocalSession.HouseEvent.OfudaSealed, id);
                    break;
                case OfudaResult.Banished:
                    session.Tell(LocalSession.HouseEvent.OfudaBanished, id);
                    session.CheckEnding(PlayerId);
                    break;
            }
        }

        // Server: the container this explorer was working at has been sealed.
        internal void PushedOff(int box)
        {
            if (searching != box) return;
            SearchReplyRpc(searching, 0, 0);
            EndServerSearch();
        }

        // ---------------------------------------------------------------- server: a press

        // A talisman stuck on her while she is out (rework section 3): she is thrown back and whoever she holds is free.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void OfudaOnHerRpc(Vector3 direction)
        {
            if (!ItemActor || !Unit(direction) || HeldNow != ItemKind.Ofuda) return;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (!AimsAtHer(direction, config.ofudaReach, 50f)) return;
            int freed = rules.Held;
            if (!rules.SpendOfudaOnHer(PlayerId)) return;
            PlayHands(HandsAct.Use, 1);   // hands: the push, before the bag loses it (1: onto her, no paper on wood)
            SyncBag();
            session.Hunt.Repel();
            // Rework 7.14, Daisuke: a teammate saved with a talisman inside the six seconds.
            if (freed >= 0 && freed != PlayerId && Seat == 0) CompletePersonal();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PressRescueRpc(int key)
        {
            if (explorer == null || session.MatchOver) return;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (rules.PressSelfRescue(PlayerId, key) != 1) return;
            SyncBag();
            session.Hunt.Repel();
            SayRpc(Said.Freed);
        }

        // A blade or the wooden sword swings, the shotgun fires (rework 2.6). It only ever hurts her, and only while
        // she is out; it gives her no energy.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SwingRpc(Vector3 direction)
        {
            if (!ItemActor || !Unit(direction)) return;
            var held = HeldNow;
            if (!held.HasValue) return;
            var kind = held.Value;
            bool gun = kind == ItemKind.Shotgun;
            if (!gun && !MatchRules.IsMelee(kind)) return;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (!rules.Swing(PlayerId, kind))
            {
                if (gun && rules.Loaded <= 0)
                {
                    SayRpc(Said.GunEmpty);
                    PlayHands(HandsAct.Empty);   // hands: the dry click, heard by everyone near
                }
                return;
            }
            float reach = gun ? config.shotgunRange : kind == ItemKind.Kama ? config.kamaReach :
                kind == ItemKind.Bokken ? config.bokkenReach : config.nataReach;
            // Rework 2.6: with every other route void this one is void too, and she can no longer be hurt.
            bool hers = !session.RouteIsVoid(Ending.Kill) && AimsAtHer(direction, reach, gun ? config.shotgunSpread : config.meleeArc);
            if (hers) session.Hunt.Strike(PlayerId, rules.DamageOf(kind));
            // A blade that meets a wall, a post or the furniture instead is heard biting into it (sound only).
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            bool struck = !gun && !hers && SightSphere(eye, .06f, direction, out var wall, reach, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) && !wall.collider.GetComponentInParent<NetworkPlayer>();
            SyncItemState();
            SwungRpc(gun, struck);
        }

        [Rpc(SendTo.Everyone)]
        private void SwungRpc(bool gun, bool struck)
        {
            HandsUse();   // hands
            if (struck) WeaponStruck(handsKind);   // NetworkPlayer.WeaponSounds.cs
            if (gun) Flash(new Color(1f, .78f, .45f), 5f, 9f);
            if (!IsOwner) return;
            kick = gun ? 1f : .45f;
            NoteSwing(gun);   // the bag shows the weapon's pace (NetworkPlayer.ItemWaits.cs)
        }

        // Miho's camera (rework 7.14): one picture off the roll; the flash and the shutter are an action's sound.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ShutterRpc(Vector3 direction)
        {
            if (!ItemActor || !Unit(direction) || HeldNow != ItemKind.Camera) return;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            if (!rules.TakePicture(PlayerId))
            {
                SayRpc(Said.NoFilm);
                return;
            }
            session.Hear(transform.position, rules.Hunt.ContainerEnergy);
            bool caught = AimsAtHer(direction, config.photoRange, config.photoAngle);
            SyncItemState();
            FlashRpc();
            // Only her own picture counts for her route.
            if (caught && Seat == Miho && !rules.PersonalRouteDone(PlayerId)) CompletePersonal();
            else SayRpc(caught ? Said.PhotoCaught : Said.PhotoNothing);
        }

        [Rpc(SendTo.Everyone)]
        private void FlashRpc()
        {
            Flash(new Color(.92f, .96f, 1f), 9f, 14f);
            QueueItem(ItemCue.Shutter);   // NetworkPlayer.ItemSounds.cs
        }

        // A moment's light at the eyes, on every screen.
        private void Flash(Color colour, float intensity, float range)
        {
            if (Application.isBatchMode) return;
            var made = new GameObject("Flash");
            made.transform.position = transform.position + Vector3.up * CurrentEyeHeight + transform.forward * .35f;
            var light = made.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = colour;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            Destroy(made, .09f);
        }

        // The dip needle, the blood mirror, her photo frame, the kokkuri sheet (rework 7.6, 7.8, 7.15). Only the one
        // who used it is told what it shows.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void IntelRpc(ItemKind kind)
        {
            if (!ItemActor || HeldNow != kind) return;
            var rules = session.Rules;
            rules.AdvanceTo(Time.realtimeSinceStartupAsDouble);
            double wait = rules.UseLeft(kind);
            if (!rules.UseIntel(PlayerId, kind))
            {
                if (wait > 0) IntelReplyRpc(kind, 0, (float)wait);
                return;
            }
            PlayHands(HandsAct.Raise);   // hands: held up to the eyes
            SyncItemWaits(rules);        // the bag shows the wait at once (NetworkPlayer.ItemWaits.cs)
            bool hidden = rules.Phase == HuntPhase.Hidden;
            int box = rules.HakoOnnaContainer ?? -1;
            bool there = hidden ? box >= 0 && box < session.Containers.Length : rules.Phase != HuntPhase.Dead && session.Hunt;
            if (!there)
            {
                IntelReplyRpc(kind, -1, 0);
                return;
            }
            var hers = hidden ? session.Containers[box].transform.position : session.Hunt.ServerPosition;
            float far = Vector3.Distance(transform.position, hers);
            int value = 0;
            switch (kind)
            {
                case ItemKind.DipNeedle:
                    // 0 below, 1 on this floor, 2 above. The storehouse counts as the ground floor.
                    int theirs = hidden ? session.FloorOfBox(box) : session.FloorAt(hers);
                    value = System.Math.Sign(theirs - session.FloorAt(transform.position)) + 1;
                    session.Hear(transform.position, rules.Hunt.ContainerEnergy);
                    break;
                case ItemKind.BloodMirror:
                    value = far <= config.mirrorNearRange ? 2 : far <= config.mirrorMidRange ? 1 : 0;
                    break;
                case ItemKind.PhotoFrame:
                    // The kind of container in the picture; 8: the corner is empty, she is out.
                    value = hidden ? HakoOnnaGhost.KindIndex(session.Containers[box].transform) : KindKeys.Length;
                    if (value < 0) value = KindKeys.Length;
                    if (hidden && far <= rules.Hunt.HearingRange) rules.GainEnergy(config.intelEnergy);
                    break;
                case ItemKind.Kokkuri:
                    value = session.NearestSeat(hers);
                    if (hidden && far <= rules.Hunt.HearingRange) rules.GainEnergy(config.intelEnergy);
                    break;
            }
            IntelReplyRpc(kind, value, 0);
        }

        [Rpc(SendTo.Owner)]
        private void IntelReplyRpc(ItemKind kind, int value, float wait)
        {
            ShowIntel(kind, value, wait);   // hands
            if (wait > 0) return;           // no words while it waits: the bag counts the seconds down (the user, 2026-12-03)
            string words;
            if (value < 0) words = GameText.Get("hud.intelNothing");
            else if (kind == ItemKind.DipNeedle) words = GameText.Get(NeedleKeys[Mathf.Clamp(value, 0, 2)]);
            else if (kind == ItemKind.BloodMirror) words = GameText.Get(MirrorKeys[Mathf.Clamp(value, 0, 2)]);
            else if (kind == ItemKind.PhotoFrame)
                words = value >= KindKeys.Length ? GameText.Get("hud.photoEmpty") : GameText.Get("hud.photoShows", GameText.Get(KindKeys[value]));
            else words = GameText.Get("hud.kokkuriPoints", UiText.Explorer(value));
            Note(words);
        }

        // E at an oil lamp (rework 7.7): one box of matches from the bag, and it burns until the match ends or she
        // comes out in its room. It gives her no energy.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void LightLampRpc(int id, Vector3 direction)
        {
            if (!ItemActor || !Unit(direction)) return;
            var lamp = OilLampVisual.ById(id);
            if (!lamp || lamp.IsLit) return;
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            var wick = lamp.Wick ? lamp.Wick.position : lamp.transform.position;
            if (Vector3.Distance(eye, wick) > config.SearchReach + .8f || !explorer.TryConsume(ItemKind.Matches)) return;
            SyncBag();
            session.Tell(LocalSession.HouseEvent.LampLit, id);
        }

        [Rpc(SendTo.Owner)]
        private void SayRpc(Said what)
        {
            if (what == Said.PersonalDone) personalDone = true;
            Note(GameText.Get(SaidKeys[(int)what]));
        }

        private void Note(string words)
        {
            itemNote = words;
            itemNoteUntil = Time.unscaledTime + NoteSeconds;
        }

        // ---------------------------------------------------------------- server: every fixed update

        private void TickItems()
        {
            var rules = session.Rules;
            if (rules == null || explorer == null) return;
            session.TickItems();
            if (session.MatchOver) return;
            bool alive = explorer.Role == Role.Explorer && !leaving;
            ShowHands(alive);   // hands
            // She has just taken hold of this explorer: with a charm or a talisman in the bag, one try at the keys.
            bool heldNow = alive && rules.IsHeld(PlayerId);
            if (heldNow && !wasHeldByHer)
            {
                var keys = rules.OfferSelfRescue(session.ItemRandom);
                if (keys != null)
                {
                    int row = 0;
                    for (int i = 0; i < keys.Length && i < 8; i++) row |= (keys[i] & 3) << (2 * i);
                    OfferRescueRpc(row, Mathf.Min(keys.Length, 8), (float)rules.Items.SelfRescueSeconds);
                }
            }
            wasHeldByHer = heldNow;
            if (serverUse != Use.None) TickUse(alive);
            // The flashlight burns its battery only while it is on (rework 7.9).
            if (alive && lampOn.Value && !rules.BurnLamp(PlayerId, Time.fixedDeltaTime)) lampOn.Value = false;
            if (alive) TickPersonal(rules);
            if (++itemTicks % 10 != 0) return;
            ulong key = alive && HeldNow == ItemKind.MetalDetector ? session.SpotKey(detected.Value) : 0;
            if (detected.Value != key) detected.Value = key;
            SyncItemState();
        }

        private void SyncItemState()
        {
            var rules = session.Rules;
            double charge = rules.LampCharge(PlayerId);
            bool gun = explorer.Has(ItemKind.Shotgun);
            int packed = (explorer.Has(ItemKind.Thermometer) ? rules.EnergyStep + 1 : 0) |
                (Mathf.Clamp(Mathf.CeilToInt((float)charge * 100f), 0, 100) << 2) |
                ((gun ? Mathf.Clamp(rules.Loaded, 0, 3) : 0) << 9) |
                ((gun ? Mathf.Clamp(rules.LooseShells, 0, 63) : 0) << 11) |
                ((explorer.Has(ItemKind.Camera) ? Mathf.Clamp(rules.Shots, 0, 7) : 0) << 17) |
                (rules.Tireless(PlayerId) ? 1 << 20 : 0) | (Time.fixedTime < snaredUntil ? 1 << 21 : 0) |
                (Mathf.Clamp(Mathf.CeilToInt((float)rules.RadioCharge(PlayerId) * 100f), 0, 100) << 22);
            if (itemState.Value != packed) itemState.Value = packed;
            SyncItemWaits(rules);
            float low = config.flashlightLowCharge;
            byte level = low <= 0f || charge >= low ? (byte)255 : (byte)Mathf.Clamp(Mathf.RoundToInt((float)(charge / low) * 254f), 0, 254);
            if (lampLevel.Value != level) lampLevel.Value = level;
        }

        // Server: does this explorer step in a trap lying there? Crouching past it does not set it off (rework 7.12).
        internal bool StepsIn(Vector3 trap, float radius)
        {
            if (!CanBeGrabbed || IsCrouched || HeldByHer) return false;
            var from = transform.position - trap;
            return Mathf.Abs(from.y) < .6f && new Vector2(from.x, from.z).magnitude <= radius + config.PlayerRadius * .5f;
        }

        internal void Snare()
        {
            snaredUntil = Time.fixedTime + config.trapSeconds;
            SyncItemState();
            SayRpc(Said.Snared);
        }

        // ---------------------------------------------------------------- the personal routes (rework 7.14)

        private void CompletePersonal()
        {
            if (session.Rules.PersonalRouteDone(PlayerId)) return;
            session.Rules.CompletePersonalRoute(PlayerId);
            SayRpc(Said.PersonalDone);
        }

        private void TickPersonal(MatchRules rules)
        {
            if (rules.PersonalRouteDone(PlayerId)) return;
            int seat = Seat;
            if (seat == Kenta)
            {
                // A hunt in which she had him in sight within six metres, and he is alive when it ends.
                bool hunting = rules.Phase == HuntPhase.Emerging || rules.Phase == HuntPhase.Hunting || rules.Phase == HuntPhase.Holding;
                if (hunting)
                {
                    if (!seenInHunt && session.Hunt)
                    {
                        var hers = session.Hunt.ServerPosition;
                        seenInHunt = Vector3.Distance(transform.position, hers) <= config.narrowEscapeRange &&
                            ClearTo(hers + Vector3.up * (config.huntHeight * .6f));
                    }
                }
                else
                {
                    if (seenInHunt && rules.Phase == HuntPhase.Hidden) CompletePersonal();
                    seenInHunt = false;
                }
            }
            else if (seat == Yuka && itemTicks % 10 == 0 && session.Routes)
            {
                // Every room of the house walked into by herself, and no door a key opens still locked (anyone's key).
                int room = session.Routes.RoomAt(transform.position);
                if (room >= 0) roomsSeen.Add(room);
                if (roomsSeen.Count >= session.Routes.rooms.Length && session.AllDoorsUnlocked()) CompletePersonal();
            }
        }

        // Server, TickGate, once the rules have let this explorer out. Naoki: out of the gate with his own car key.
        private void NoteEscape()
        {
            if (Seat == Naoki && explorer.Has(ItemKind.CarKey)) session.Rules.CompletePersonalRoute(PlayerId);
        }

        // ---------------------------------------------------------------- every screen, LateUpdate

        // After the flashlight is placed: a low battery dims the beam and makes it flicker; a shot kicks the view.
        private void UpdateItemVisuals()
        {
            if (beam && beam.enabled)
            {
                float level = lampLevel.Value >= 255 ? 1f : lampLevel.Value / 254f;
                float flicker = level < 1f && Mathf.PerlinNoise(Time.time * 11f, OwnerClientId * 7.3f) < .22f ? .25f : 1f;
                beam.intensity = 60f * Mathf.Lerp(.3f, 1f, level) * flicker;
            }
            if (IsOwner && kick > 0f && !grabFace)
            {
                float step = Mathf.Min(kick, Time.deltaTime * 6f);
                kick -= step;
                pitch = Mathf.Clamp(pitch - step * 5f, -85f, 85f);
            }
        }

        // ---------------------------------------------------------------- owner: the HUD

        [Rpc(SendTo.Owner)]
        private void OfferRescueRpc(int row, int count, float seconds)
        {
            rescueRow = new int[Mathf.Clamp(count, 1, 8)];
            for (int i = 0; i < rescueRow.Length; i++) rescueRow[i] = (row >> (2 * i)) & 3;
            rescueNext = 0;
            rescueHeld = false;
            rescueSpan = Mathf.Max(.1f, seconds);
            rescueUntil = Time.unscaledTime + rescueSpan;
        }

        // The keys to press while she holds this explorer. They are read here, once a frame: the pawn's own keys are
        // not read while she has the view.
        private void DrawRescue()
        {
            if (rescueRow == null) return;
            float left = rescueUntil - Time.unscaledTime;
            // The row may arrive a moment before this screen hears that she has them: it ends once she lets go.
            rescueHeld |= heldInHunt;
            if (left <= 0f || (rescueHeld && !heldInHunt))
            {
                rescueRow = null;
                return;
            }
            var keyboard = Keyboard.current;
            if (Event.current.type == EventType.Repaint && keyboard != null)
            {
                int pressed = keyboard.qKey.wasPressedThisFrame ? 0 : keyboard.eKey.wasPressedThisFrame ? 1 :
                    keyboard.rKey.wasPressedThisFrame ? 2 : keyboard.fKey.wasPressedThisFrame ? 3 : -1;
                if (pressed >= 0)
                {
                    PressRescueRpc(pressed);
                    // A wrong key ends the try; the last right one too (the server frees them).
                    if (pressed != rescueRow[rescueNext] || ++rescueNext >= rescueRow.Length)
                    {
                        rescueRow = null;
                        return;
                    }
                }
            }
            float cell = HudSkin.Px(72), gap = HudSkin.Px(14), wide = rescueRow.Length * cell + (rescueRow.Length - 1) * gap;
            float x = (Screen.width - wide) / 2f, y = Screen.height * .62f;
            HudSkin.Text(new Rect(0, y - HudSkin.Px(54), Screen.width, HudSkin.Px(40)), GameText.Get("hud.rescueKeys"), 24f, HudSkin.Paper, TextAnchor.MiddleCenter);
            for (int i = 0; i < rescueRow.Length; i++)
            {
                var rect = new Rect(x + i * (cell + gap), y, cell, cell);
                HudSkin.Bar(rect, HudSkin.Faded(i == rescueNext ? HudSkin.Red : HudSkin.Ink, i < rescueNext ? .25f : .8f));
                HudSkin.Text(rect, RescueLetters[rescueRow[i]], 38f, HudSkin.Faded(HudSkin.Paper, i < rescueNext ? .3f : 1f), TextAnchor.MiddleCenter);
            }
            HudSkin.Bar(new Rect(x, y + cell + HudSkin.Px(10), wide, HudSkin.Px(4)), HudSkin.Faded(Color.black, .55f));
            HudSkin.Bar(new Rect(x, y + cell + HudSkin.Px(10), wide * Mathf.Clamp01(left / rescueSpan), HudSkin.Px(4)), HudSkin.Red);
        }

        private string RouteStep(Ending route)
        {
            switch (route)
            {
                case Ending.Escape:
                    return GameText.Get(session.Gate && session.Gate.Unlocked ? "hud.taskGateLeave" :
                        session.Safe && session.Safe.KeyTaken ? "hud.taskGateUnlock" :
                        session.Safe && session.Safe.Open ? "hud.taskGateKey" : "hud.taskGateSafe");
                case Ending.Seal:
                    return session.SealedBox >= 0 ? GameText.Get("hud.taskSealSecond", Mathf.CeilToInt(session.SealLeft)) : GameText.Get("hud.taskSealFirst");
                case Ending.Burn:
                    if (session.FireStage == FireStage.Burning) return GameText.Get("hud.taskBurnWait");
                    if (session.RemainsRaised)
                        return GameText.Get(session.FireStage == FireStage.Empty ? "hud.taskBurnRemains" :
                            session.FireStage == FireStage.Remains ? "hud.taskBurnWood" :
                            session.FireStage == FireStage.Wood ? "hud.taskBurnGasoline" : "hud.taskBurnLight");
                    return GameText.Get(session.Well && !session.Well.AllInstalled ? "hud.taskBurnParts" :
                        !session.WellKnown ? "hud.taskBurnClue" : "hud.taskBurnSalvage");
                default:
                    return GameText.Get("hud.taskKill");
            }
        }

        // The left side of the screen (the user, 2026-12-03): the top left corner is kept for the minimap (rework 7.10,
        // drawn by the map once there is one); the task list sits at the left edge in the middle of the height. What the
        // diaries have told goes into the escape route's card (NetworkPlayer.TaskPanel.cs).
        internal static Rect MinimapSpace => new Rect(HudSkin.Px(28), HudSkin.Px(22), HudSkin.Px(MapSettings.Size), HudSkin.Px(MapSettings.Size));   // its size: the map settings
        private const float TaskLine = 25f, SideLine = 38f;
        private int sideRow;

        // The right side (the user, 2026-12-03: “每次手持物品时把物品的使用方法写在屏幕右边而不是任务栏下面”): how to use the
        // thing in hand and what the things carried say, one line each, set against the right edge and stacked upwards
        // from just above the bag's row. DrawRouteNotes starts it each time the HUD is drawn.
        private void Side(string words)
        {
            float height = HudSkin.Px(34), width = Mathf.Min(HudSkin.Px(560), HudSkin.Size(words, 20f).x + HudSkin.Px(30));
            var rect = new Rect(Screen.width - HudSkin.Px(28) - width, Screen.height - HudSkin.Px(170) - HudSkin.Px(SideLine) * sideRow++, width, height);
            HudSkin.Bar(rect, HudSkin.Faded(HudSkin.Ink, .55f));
            HudSkin.Text(new Rect(rect.x + HudSkin.Px(12), rect.y, rect.width - HudSkin.Px(24), rect.height), words, 20f, HudSkin.Paper, TextAnchor.MiddleRight);
        }

        // Rework 7.11 / 7.14: the open routes with the step each is at, then this explorer's own route.
        private void DrawTasks()
        {
            if (session.TestBox >= 0) return;
            int lines = 1;
            for (var route = Ending.Escape; route <= Ending.Kill; route++)
                if (session.RouteOpen(route)) lines++;
            lines = Mathf.Max(2, lines);
            float left = HudSkin.Px(28), line = HudSkin.Px(TaskLine), wide = HudSkin.Px(640);
            // Centred on the middle of the height, never into the minimap's corner.
            float top = Mathf.Max(MinimapSpace.yMax + HudSkin.Px(16), Screen.height / 2f - lines * line / 2f);
            int shown = 0;
            for (var route = Ending.Escape; route <= Ending.Kill; route++)
            {
                if (!session.RouteOpen(route)) continue;
                string title = GameText.Get(route == Ending.Escape ? "hud.routeEscape" : route == Ending.Seal ? "hud.routeSeal" :
                    route == Ending.Burn ? "hud.routeBurn" : "hud.routeKill");
                bool gone = session.RouteIsVoid(route) || (route == Ending.Seal && session.FireStage == FireStage.Burning);
                HudSkin.Text(new Rect(left, top + shown * line, wide, line), title + "    " + (gone ? GameText.Get("hud.taskVoid") : RouteStep(route)), 16f,
                    HudSkin.Faded(HudSkin.Paper, gone ? .45f : 1f), TextAnchor.MiddleLeft);
                shown++;
            }
            if (shown == 0)
            {
                HudSkin.Text(new Rect(left, top, wide, line), GameText.Get("hud.taskSearch"), 16f, HudSkin.Paper, TextAnchor.MiddleLeft);
                shown = 1;
            }
            int seat = Mathf.Clamp(character.Value, 0, PersonalKeys.Length - 1);
            string own = GameText.Get(PersonalKeys[seat]);
            HudSkin.Text(new Rect(left, top + shown * line, wide, line), personalDone ? GameText.Get("hud.personalFinished", own) : own, 16f,
                HudSkin.Faded(personalDone ? HudSkin.Pale : HudSkin.Paper, .75f), TextAnchor.MiddleLeft);
        }

        // Right (Side): what the things carried say, and how to use the one in hand.
        private void DrawItemStatus()
        {
            void Line(string words) => Side(words);
            if (ThermoStep >= 0) Line(GameText.Get(ThermoKeys[Mathf.Clamp(ThermoStep, 0, 2)]));
            if (session.SealedBox >= 0) Line(GameText.Get("hud.sealHolds", Mathf.CeilToInt(session.SealLeft)));
            if (TonicWorks) Line(GameText.Get("hud.tonicWorks"));
            if (Caught) Line(GameText.Get("hud.snared"));
            if (HeldKind < 0) return;
            switch ((ItemKind)HeldKind)
            {
                case ItemKind.Flashlight:
                    // The charge itself is the battery and percentage on the thing's place in the bag (HudSkin.Charge;
                    // the user, 2026-12-03: “用图标+文字表示 不要单独一个文字表示放左边”); here only how to change it.
                    if (ChargePercent < 100 && Carried(ItemKind.Batteries) > 0) Line(GameText.Get("hud.swapBattery"));
                    break;
                case ItemKind.Ofuda: Line(GameText.Get("hud.useOfuda")); break;
                case ItemKind.Tonic: Line(GameText.Get("hud.useTonic")); break;
                case ItemKind.Trap: Line(GameText.Get("hud.useTrap")); break;
                case ItemKind.Nata:
                case ItemKind.Kama:
                case ItemKind.Bokken: Line(GameText.Get("hud.useBlade")); break;
                case ItemKind.Shotgun: Line(GameText.Get("hud.useGun", LoadedShells, SpareShells + Carried(ItemKind.ShellBox) * config.shellsPerBox)); break;
                case ItemKind.DipNeedle:
                case ItemKind.BloodMirror:
                case ItemKind.PhotoFrame:
                case ItemKind.Kokkuri: Line(GameText.Get("hud.useIntel")); break;
                case ItemKind.Camera: Line(GameText.Get("hud.useCamera", ShotsLeft)); break;
                case ItemKind.MetalDetector: Line(GameText.Get(detected.Value != 0 ? "hud.detectorOn" : "hud.detectorNone")); break;
                case ItemKind.Radio:
                    Line(GameText.Get("hud.useRadio", VoiceChat.KeyName(config.radioKey)));
                    if (RadioPercent < 100 && Carried(ItemKind.Batteries) > 0) Line(GameText.Get("hud.swapBattery"));
                    break;
            }
        }

        // The metal detector's box key, marked through the walls like the well after its clue (rework 7.6).
        private void DrawDetected()
        {
            if (detected.Value == 0 || !playerCamera ||
                !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(detected.Value, out var key) || !key) return;
            var screen = playerCamera.WorldToScreenPoint(key.transform.position + Vector3.up * .15f);
            if (screen.z <= 0) return;
            float w = HudSkin.Px(120), h = HudSkin.Px(34);
            Corner(new Rect(Mathf.Clamp(screen.x - w / 2, 0, Screen.width - w), Mathf.Clamp(Screen.height - screen.y - h, 0, Screen.height - h), w, h),
                GameText.Get("hud.keyMark"));
        }

        // From DrawPlayerHud. True: the line under the crosshair is taken.
        private bool DrawItemHud()
        {
            if (explorer != null && explorer.Role != Role.Explorer) return false;
            DrawRescue();
            if (heldInHunt) return true;
            DrawTaskPanel();   // the task panel (NetworkPlayer.TaskPanel.cs, 2026-12-03) in place of DrawTasks
            DrawItemStatus();
            DrawDetected();
            if (itemNote.Length > 0 && Time.unscaledTime < itemNoteUntil)
                HudSkin.Note(Screen.height - HudSkin.Px(300), itemNote);
            if (use != Use.None)
            {
                float progress = useSeconds > 0 ? Mathf.Clamp01((float)(NetworkManager.ServerTime.Time - useStart) / useSeconds) : 0f;
                HudSkin.Prompt(GameText.Get(UseKeys[(int)use], Mathf.RoundToInt(progress * 100)), progress);
                return true;
            }
            if (aimedLamp && hold == Hold.None && !aimedLamp.IsLit)
            {
                HudSkin.Prompt(GameText.Get(Carried(ItemKind.Matches) > 0 ? "hud.lightLamp" : "hud.lampNeedsMatches"));
                return true;
            }
            return false;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The staged checks: what the keys would send, without the keys.
        internal void TestSwing(Vector3 direction) => SwingRpc(direction);
        internal void TestOfudaOnHer(Vector3 direction) => OfudaOnHerRpc(direction);
        internal void TestIntel(ItemKind kind) => IntelRpc(kind);
        internal void TestLightLamp(int id, Vector3 direction) => LightLampRpc(id, direction);
        internal bool TestHold(Use what, int id, Vector3 direction)
        {
            BeginUseRpc(what, id, direction);
            if (serverUse != what) return false;
            serverUseEnds = NetworkManager.ServerTime.Time;
            return true;
        }
        // A use left to run its whole time (TestHold ends it at once). The reload begun as R begins it, which the bag's
        // wait follows and letting go does not end; the rest straight on the server, as if their key stayed down.
        internal bool TestBeginUse(Use what, Vector3 direction)
        {
            if (what == Use.Reload) BeginUse(what, true, direction);
            else BeginUseRpc(what, -1, direction);
            return serverUse == what;
        }
        internal bool TestUsing => serverUse != Use.None;
        internal string TestItemNote => itemNote;
        internal bool TestPersonalDone => session.Rules.PersonalRouteDone(PlayerId);
#endif
    }
}
