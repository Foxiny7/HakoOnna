using System;
using System.Collections.Generic;
using HakoOnna.Localization;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HakoOnna.Multiplayer
{
    // The game's own voice (V1.3 phase 10, rework 7.4; the user, 2026-12-03: built on the game's connection, not Vivox,
    // so players need nothing online). The living explorers talk; she and the dead only listen.
    //
    //   microphone → 16 kHz → 40 ms frames → IMA ADPCM (VoiceCodec) → the server
    //   the server: only from a living explorer; energy for her as for any sound (Hear); sent on to every client whose
    //     ears are within voiceRange of the mouth (LocalSession.VoiceEar). With the radio key held and a charged radio
    //     carried, also to the ears near every other charged radio, as if it came out of that radio (MatchRules.Radio).
    //   the clients: each voice plays from its mouth or its radio in 3D (VoiceStream), muffled through walls and floors
    //     by the same factors as her hearing (V1.3 7.3).
    //
    // Push-to-talk on voiceKey (V) or an open microphone (VoiceSettings). Development builds: -hakoVoiceTone talks a
    // steady tone instead of the microphone, and -hakoVoiceRadio holds the radio key, for the two-process check.
    internal sealed class VoiceChat : MonoBehaviour
    {
        internal const string UpMessage = "Hako/VoiceUp", DownMessage = "Hako/Voice";
        private const byte RadioFlag = 1;
        // How many frames a talker may be ahead of real time before the server drops them.
        private const float BurstFrames = 4f;

        internal enum Source : byte { Mouth, Radio }

        private LocalSession session;
        private NetworkManager manager;
        private GameConfig config;

        // The microphone.
        private AudioClip mic;
        private string micDevice;
        private int micRate, micRead;
        private float[] micChunk = new float[2048];
        private double resamplePhase = -1;
        private float resamplePrevious;
        private readonly float[] frame = new float[VoiceCodec.FrameSamples];
        private int frameFill;
        private bool tone, toneRadio;
        private double toneAt, toneDue;
        private ushort sequence;
        private float gateUntil, talkingUntil, radioUntil;
        private float muteOverride = -1f;

        // The server.
        private sealed class Talker { public float Tokens = BurstFrames, At; }
        private readonly Dictionary<ulong, Talker> talkers = new Dictionary<ulong, Talker>();

        // Playback.
        private readonly Dictionary<(ulong, Source), VoiceStream> streams = new Dictionary<(ulong, Source), VoiceStream>();
        private readonly List<(ulong, Source)> gone = new List<(ulong, Source)>();
        private readonly float[] decoded = new float[VoiceCodec.FrameSamples];
        private readonly List<NetworkPlayer> pawns = new List<NetworkPlayer>();
        private AudioListener listener;
        private float listenerLookedAt = -10f;
        private AudioSource local;
        private static AudioClip click, squelch;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal int FramesSent { get; private set; }
        internal int FramesHeard { get; private set; }
        internal int RadioFramesHeard { get; private set; }
        private float logEvery, loggedAt;

        // -hakoVoiceLog: what went out and came in, every few seconds.
        private void LogCounts()
        {
            if (logEvery <= 0f || Time.unscaledTime - loggedAt < logEvery) return;
            loggedAt = Time.unscaledTime;
            var pawn = LocalPawn();
            Debug.Log($"Voice: sent {FramesSent}, heard {FramesHeard}, radio heard {RadioFramesHeard}, " +
                      $"carries radio {(pawn && pawn.CarriesRadio)}, radio charge {(pawn ? pawn.RadioLeft : -1f):0.00}, " +
                      $"on radio {OnRadio}, streams {streams.Count}, microphone {(mic ? micDevice ?? "default" : "none")}");
        }
#endif

        internal bool Talking => Time.unscaledTime < talkingUntil;
        internal bool OnRadio => Time.unscaledTime < radioUntil;

        internal static string KeyName(Key key)
        {
            var keyboard = Keyboard.current;
            string shown = keyboard != null && key != Key.None ? keyboard[key].displayName : null;
            return string.IsNullOrEmpty(shown) ? key.ToString() : shown;
        }

        internal void Begin(LocalSession owner, NetworkManager network)
        {
            session = owner;
            manager = network;
            config = owner.Config;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = Environment.GetCommandLineArgs();
            tone = Array.IndexOf(args, "-hakoVoiceTone") >= 0;
            toneRadio = Array.IndexOf(args, "-hakoVoiceRadio") >= 0;
            logEvery = Array.IndexOf(args, "-hakoVoiceLog") >= 0 ? 3f : 0f;
            // -hakoRadioMute <metres>: the mute range for this run (the two copies start side by side).
            if (float.TryParse(LocalSession.Argument("-hakoRadioMute"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float mute)) muteOverride = mute;
#endif
            talkers.Clear();
            VoiceSettings.Changed -= StopMicrophone;
            VoiceSettings.Changed += StopMicrophone;
            if (!click) MakeSounds();
            if (!local)
            {
                local = gameObject.AddComponent<AudioSource>();
                local.playOnAwake = false;
                local.spatialBlend = 0f;
            }
        }

        private void OnDestroy()
        {
            VoiceSettings.Changed -= StopMicrophone;
            StopMicrophone();
        }

        private void Update()
        {
            if (!manager || !manager.IsListening || session == null)
            {
                StopMicrophone();
                ClearStreams();
                return;
            }
            FindPawns();
            if (manager.IsServer)
                foreach (var pawn in pawns) pawn.TickRadioServer();
            foreach (var pawn in pawns) pawn.ShowRadio();
            Capture();
            UpdateStreams();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LogCounts();
#endif
        }

        private void FindPawns()
        {
            pawns.Clear();
            if (manager.SpawnManager == null) return;
            foreach (var spawned in manager.SpawnManager.SpawnedObjectsList)
                if (spawned && spawned.TryGetComponent<NetworkPlayer>(out var pawn)) pawns.Add(pawn);
        }

        private NetworkPlayer LocalPawn()
        {
            var mine = manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            return mine && mine.TryGetComponent<NetworkPlayer>(out var pawn) ? pawn : null;
        }

        // ---------------------------------------------------------------- the microphone

        private void Capture()
        {
            var pawn = LocalPawn();
            bool may = pawn && pawn.VoiceMayTalk && (tone || !Application.isBatchMode);
            if (!may)
            {
                StopMicrophone();
                return;
            }
            var keyboard = Keyboard.current;
            bool keys = keyboard != null && !GameMenu.Open && Application.isFocused;
            bool push = tone || keys && keyboard[config.voiceKey].isPressed;
            bool radioKey = toneRadio || keys && keyboard[config.radioKey].isPressed;
            // A flat radio: the key clicks and nothing goes out (rework 7.9).
            if (keys && keyboard[config.radioKey].wasPressedThisFrame && pawn.CarriesRadio && pawn.RadioLeft <= 0f && click)
                local.PlayOneShot(click, .5f);
            bool radio = radioKey && pawn.CarriesRadio && pawn.RadioLeft > 0f;

            if (tone)
            {
                // A steady 440 Hz at a third of full scale, as much as real time asks for.
                toneDue += Time.unscaledDeltaTime * VoiceCodec.SampleRate;
                int due = Mathf.Min((int)toneDue, VoiceCodec.SampleRate / 4);
                toneDue -= (int)toneDue;
                for (int i = 0; i < due; i++)
                {
                    toneAt += 440.0 / VoiceCodec.SampleRate;
                    Take((float)(Math.Sin(toneAt * Math.PI * 2) * .33), push, radio);
                }
                return;
            }
            if (!mic && !StartMicrophone()) return;
            int position = Microphone.GetPosition(micDevice);
            int length = mic.samples;
            int fresh = (position - micRead + length) % length;
            while (fresh > 0)
            {
                int take = Mathf.Min(fresh, micChunk.Length, length - micRead);
                var chunk = take == micChunk.Length ? micChunk : new float[take];
                mic.GetData(chunk, micRead);
                Resample(chunk, take, push, radio);
                micRead = (micRead + take) % length;
                fresh -= take;
            }
        }

        private bool StartMicrophone()
        {
            string[] devices;
            try { devices = Microphone.devices; }
            catch (Exception) { return false; }
            if (devices.Length == 0) return false;
            string wanted = VoiceSettings.Microphone;
            micDevice = string.IsNullOrEmpty(wanted) || Array.IndexOf(devices, wanted) < 0 ? null : wanted;
            Microphone.GetDeviceCaps(micDevice, out int min, out int max);
            micRate = min == 0 && max == 0 ? VoiceCodec.SampleRate : Mathf.Clamp(VoiceCodec.SampleRate, min, max);
            mic = Microphone.Start(micDevice, true, 1, micRate);
            if (!mic) return false;
            micRate = mic.frequency;
            micRead = 0;
            resamplePhase = -1;
            resamplePrevious = 0f;
            frameFill = 0;
            return true;
        }

        private void StopMicrophone()
        {
            if (mic)
            {
                Microphone.End(micDevice);
                Destroy(mic);
            }
            mic = null;
            frameFill = 0;
        }

        // The microphone's rate to 16 kHz, a straight line between neighbouring samples.
        private void Resample(float[] input, int count, bool push, bool radio)
        {
            if (micRate == VoiceCodec.SampleRate)
            {
                for (int i = 0; i < count; i++) Take(input[i], push, radio);
                return;
            }
            double stride = micRate / (double)VoiceCodec.SampleRate;
            while (resamplePhase < count - 1)
            {
                int at = (int)Math.Floor(resamplePhase);
                float a = at < 0 ? resamplePrevious : input[at], b = input[at + 1];
                Take(a + (b - a) * (float)(resamplePhase - at), push, radio);
                resamplePhase += stride;
            }
            resamplePhase -= count;
            resamplePrevious = input[count - 1];
        }

        private void Take(float sample, bool push, bool radio)
        {
            frame[frameFill++] = sample;
            if (frameFill < frame.Length) return;
            frameFill = 0;
            float now = Time.unscaledTime;
            if (VoiceCodec.Level(frame, 0, frame.Length) >= config.openMicLevel) gateUntil = now + config.openMicHoldSeconds;
            bool send = radio || tone || (VoiceSettings.OpenMic ? now < gateUntil : push);
            if (!send) return;
            talkingUntil = now + .25f;
            if (radio) radioUntil = now + .25f;
            var bytes = VoiceCodec.Encode(frame);
            byte flags = radio ? RadioFlag : (byte)0;
            sequence++;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            FramesSent++;
#endif
            if (manager.IsServer)
            {
                Relay(manager.LocalClientId, flags, sequence, bytes);
                return;
            }
            using (var writer = new FastBufferWriter(bytes.Length + 32, Allocator.Temp))
            {
                writer.WriteValueSafe(flags);
                writer.WriteValueSafe(sequence);
                writer.WriteValueSafe(bytes);
                manager.CustomMessagingManager.SendNamedMessage(UpMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.Unreliable);
            }
        }

        // ---------------------------------------------------------------- the server

        internal void ReceiveUp(ulong sender, FastBufferReader reader)
        {
            if (!manager || !manager.IsServer) return;
            try
            {
                reader.ReadValueSafe(out byte flags);
                reader.ReadValueSafe(out ushort number);
                reader.ReadValueSafe(out byte[] bytes);
                Relay(sender, flags, number, bytes);
            }
            catch (OverflowException) { }
        }

        private void Relay(ulong sender, byte flags, ushort number, byte[] bytes)
        {
            if (bytes == null || bytes.Length != VoiceCodec.FrameBytes) return;
            var pawn = session.PawnOf((long)sender);
            if (!pawn || !pawn.VoiceAliveOnServer || !Allow(sender)) return;
            var rules = session.Rules;
            double energy = rules != null ? rules.Hunt.VoicePerSecond * VoiceCodec.FrameSeconds : 0;
            var mouth = pawn.Mouth;
            session.Hear(mouth, energy);
            Send(Source.Mouth, sender, sender, number, bytes, mouth);
            if ((flags & RadioFlag) == 0 || rules == null) return;
            // Those within radioMuteRange are left out (the user, 2026-12-03): they hear the talker anyway.
            var talker = pawn.transform.position;
            float mute = muteOverride >= 0f ? muteOverride : config.radioMuteRange;
            var listeners = rules.TalkOnRadio(pawn.VoicePlayerId, VoiceCodec.FrameSeconds, id =>
            {
                var other = session.PawnOf(id);
                return other && (other.transform.position - talker).sqrMagnitude <= mute * mute;
            });
            if (listeners.Count == 0) return;
            pawn.HeardOnRadio();
            foreach (int id in listeners)
            {
                var other = session.PawnOf(id);
                if (!other || !other.VoiceAliveOnServer) continue;
                var radio = other.RadioPoint;
                session.Hear(radio, energy);
                Send(Source.Radio, other.OwnerClientId, sender, number, bytes, radio);
            }
        }

        // A talker sends one frame every 40 ms; a few may bunch up, more than that are dropped.
        private bool Allow(ulong sender)
        {
            float now = Time.realtimeSinceStartup;
            if (!talkers.TryGetValue(sender, out var talker)) talkers[sender] = talker = new Talker { At = now };
            talker.Tokens = Mathf.Min(BurstFrames, talker.Tokens + (now - talker.At) / VoiceCodec.FrameSeconds);
            talker.At = now;
            if (talker.Tokens < 1f) return false;
            talker.Tokens -= 1f;
            return true;
        }

        // To everyone whose ears are near enough to where it comes out, the talker excepted.
        private void Send(Source source, ulong from, ulong speaker, ushort number, byte[] bytes, Vector3 at)
        {
            using (var writer = new FastBufferWriter(bytes.Length + 48, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)source);
                writer.WriteValueSafe(from);
                writer.WriteValueSafe(speaker);
                writer.WriteValueSafe(number);
                writer.WriteValueSafe(bytes);
                foreach (ulong client in manager.ConnectedClientsIds)
                {
                    if (client == speaker || !session.VoiceEar(client, out var ear, out float range) ||
                        (ear - at).sqrMagnitude > range * range) continue;
                    if (client == manager.LocalClientId) Play(source, from, speaker, number, bytes);
                    else manager.CustomMessagingManager.SendNamedMessage(DownMessage, client, writer, NetworkDelivery.Unreliable);
                }
            }
        }

        // ---------------------------------------------------------------- playback

        internal void ReceiveDown(ulong sender, FastBufferReader reader)
        {
            if (!manager || manager.IsServer) return;
            try
            {
                reader.ReadValueSafe(out byte source);
                reader.ReadValueSafe(out ulong from);
                reader.ReadValueSafe(out ulong speaker);
                reader.ReadValueSafe(out ushort number);
                reader.ReadValueSafe(out byte[] bytes);
                if (source <= (byte)Source.Radio) Play((Source)source, from, speaker, number, bytes);
            }
            catch (OverflowException) { }
        }

        private void Play(Source source, ulong from, ulong speaker, ushort number, byte[] bytes)
        {
            if (Application.isBatchMode && !tone && !toneRadio) return;
            if (!VoiceCodec.Decode(bytes, decoded)) return;
            var key = (from, source);
            if (!streams.TryGetValue(key, out var stream) || !stream)
            {
                var pawn = session.PawnOf((long)from);
                if (!pawn) return;
                stream = VoiceStream.Create(pawn, source == Source.Radio, squelch);
                streams[key] = stream;
            }
            stream.Push(speaker, number, decoded);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (source == Source.Radio) RadioFramesHeard++;
            else FramesHeard++;
#endif
        }

        private void UpdateStreams()
        {
            if (streams.Count == 0) return;
            if ((!listener || !listener.isActiveAndEnabled) && Time.unscaledTime - listenerLookedAt > .5f)
            {
                listenerLookedAt = Time.unscaledTime;
                listener = null;
                foreach (var candidate in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                    if (candidate.isActiveAndEnabled) { listener = candidate; break; }
            }
            var ears = listener ? listener.transform.position : Vector3.zero;
            float range = config.voiceRange;
            var mine = manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            if (mine && mine.GetComponent<NetworkHider>() && session.Hunt && session.Hunt.Out) range *= config.huntVoiceRangeScale;
            gone.Clear();
            foreach (var pair in streams)
            {
                var stream = pair.Value;
                if (!stream || !stream.Pawn)
                {
                    if (stream) Destroy(stream.gameObject);
                    gone.Add(pair.Key);
                    continue;
                }
                var at = stream.Radio ? stream.Pawn.RadioPoint : stream.Pawn.Mouth;
                stream.transform.position = at;
                float cutoff = 22000f, through = listener ? Through(at, ears, out cutoff) : 1f;
                stream.Set(VoiceSettings.Volume * through, cutoff, range);
                if (stream.Radio && stream.InCall && Time.unscaledTime - stream.HeardAt > .25f)
                {
                    stream.InCall = false;
                    stream.Squelch();
                }
            }
            foreach (var key in gone) streams.Remove(key);
        }

        // Walls and floors between (V1.3 7.3's factors): the same room is clear, another room on the floor is half as
        // loud and dull, another floor a quarter and duller.
        private float Through(Vector3 from, Vector3 to, out float cutoff)
        {
            cutoff = 22000f;
            var routes = session.Routes;
            if (!routes) return 1f;
            int a = routes.RoomAt(from), b = routes.RoomAt(to);
            if (a < 0 || b < 0 || a == b) return 1f;
            if (routes.rooms[a].floor == routes.rooms[b].floor)
            {
                cutoff = 2500f;
                return config.wallFactor;
            }
            cutoff = 1000f;
            return config.floorFactor;
        }

        // The teammate column: how loud this explorer is heard right now (0 when not), and whether over the radio.
        internal float Hearing(ulong speaker, out bool radio)
        {
            radio = false;
            float loudest = 0f;
            foreach (var stream in streams.Values)
            {
                if (!stream || stream.Speaker != speaker || Time.unscaledTime - stream.HeardAt > .2f) continue;
                if (stream.Level <= loudest) continue;
                loudest = stream.Level;
                radio = stream.Radio;
            }
            return loudest;
        }

        private void ClearStreams()
        {
            foreach (var stream in streams.Values)
                if (stream) Destroy(stream.gameObject);
            streams.Clear();
        }

        // 【占位】 sounds drawn in code until the real ones are made (rework 4.4 lists them): the key's click, and the
        // click with a short hiss when the far end lets go.
        private static void MakeSounds()
        {
            const int rate = 22050;
            var random = new System.Random(7);
            var tick = new float[(int)(rate * .035f)];
            for (int i = 0; i < tick.Length; i++)
            {
                float t = i / (float)rate;
                tick[i] = (float)(Math.Sin(t * 2 * Math.PI * 1800) * .5 + (random.NextDouble() - .5) * .6) * Mathf.Exp(-t * 140f);
            }
            click = AudioClip.Create("RadioClick", tick.Length, 1, rate, false);
            click.SetData(tick, 0);
            var hiss = new float[(int)(rate * .4f)];
            float low = 0f;
            for (int i = 0; i < hiss.Length; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(random.NextDouble() * 2 - 1);
                low += (noise - low) * .35f;
                float body = (noise - low) * .45f * Mathf.Clamp01(1f - t / .4f) * Mathf.Clamp01(t / .01f);
                hiss[i] = (i < tick.Length ? tick[i] : 0f) + body;
            }
            squelch = AudioClip.Create("RadioSquelch", hiss.Length, 1, rate, false);
            squelch.SetData(hiss, 0);
        }

        // ---------------------------------------------------------------- the HUD

        // Bottom left, while the microphone is going out: talking, or on the radio with its charge.
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !Talking || GameMenu.Open) return;
            var pawn = manager && manager.IsListening ? LocalPawn() : null;
            if (!pawn) return;
            HudSkin.Begin();
            // No charge here: it is on the radio's place in the bag (the user, 2026-12-03).
            string words = GameText.Get(OnRadio ? "hud.voiceRadio" : "hud.voiceTalking");
            float left = HudSkin.Px(36), height = HudSkin.Px(28);
            var rect = new Rect(left, Screen.height - HudSkin.Px(150), HudSkin.Px(420), height);
            HudSkin.Text(rect, words, 18f, OnRadio ? HudSkin.Pale : HudSkin.Faded(HudSkin.Paper, .85f), TextAnchor.MiddleLeft);
        }
    }
}
