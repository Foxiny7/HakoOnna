using HakoOnna.Art;
using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // What the voice (VoiceChat) needs from an explorer's pawn: whether its owner may talk, where the mouth and the
    // walkie-talkie are, and the hand at the ear that the others see while it talks into the radio (rework 7.4).
    public sealed partial class NetworkPlayer
    {
        // The radio rides at the hip, in the bag; the voice comes out a little under the eyes.
        private const float MouthDrop = .1f, RadioHeight = 1.0f;
        // A call that has not been heard for this long is over (the packets come every 40 ms).
        private const float RadioQuietSeconds = .3f;

        // For everyone: talking into the radio right now.
        private readonly NetworkVariable<bool> onRadio = new(false);
        // For everyone: carries a walkie-talkie with charge left (the teammate column lights cool over it).
        private readonly NetworkVariable<bool> radioReady = new(false);
        private float radioHeardUntil;
        private bool radioShown;
        private Vector3 radioLastPosition;

        internal Vector3 Mouth => Head + Vector3.down * MouthDrop;
        internal Vector3 RadioPoint => transform.position + Vector3.up * RadioHeight;

        // Owner: alive in the house, so the microphone may go out.
        internal bool VoiceMayTalk => IsOwner && IsSpawned && !taken && !escaped;

        // Owner: a walkie-talkie in the bag, and its charge (0–1).
        internal bool CarriesRadio => Carried(ItemKind.Radio) > 0;
        internal float RadioLeft => RadioPercent / 100f;

        // Anyone's copy: a charged walkie-talkie in the bag.
        internal bool RadioReady => radioReady.Value;

        // Server: alive in the house, so what this explorer says is passed on.
        internal bool VoiceAliveOnServer => IsServer && IsSpawned && explorer != null && explorer.Role == Role.Explorer && !taken && !leaving;

        internal int VoicePlayerId => PlayerId;

        // Server, for every frame that went out over the radio.
        internal void HeardOnRadio()
        {
            radioHeardUntil = Time.unscaledTime + RadioQuietSeconds;
            if (!onRadio.Value) onRadio.Value = true;
        }

        // Server, VoiceChat's Update.
        internal void TickRadioServer()
        {
            if (onRadio.Value && Time.unscaledTime > radioHeardUntil) onRadio.Value = false;
            bool ready = VoiceAliveOnServer && CarriesRadio && RadioLeft > 0f;
            if (radioReady.Value != ready) radioReady.Value = ready;
        }

        // Others' copies, VoiceChat's Update: the hand goes to the ear while the call lasts, standing and not busy at a
        // container; walking ends it as it ends every action (NetworkPlayer.Explorer.cs).
        internal void ShowRadio()
        {
            if (!visual || view || IsOwner) return;
            var position = transform.position;
            float pace = Time.deltaTime > 0f ? new Vector2(position.x - radioLastPosition.x, position.z - radioLastPosition.z).magnitude / Time.deltaTime : 0f;
            radioLastPosition = position;
            bool want = onRadio.Value && workBox.Value < 0 && pace <= WalkAway;
            if (want && !radioShown && !visual.Acting)
            {
                visual.PlayAction(ExplorerAction.Radio);
                radioShown = true;
            }
            else if (radioShown && (!want || !visual.InAction(ExplorerAction.Radio, out _)))
            {
                if (visual.InAction(ExplorerAction.Radio, out _)) visual.StopAction();
                radioShown = false;
            }
        }
    }
}
