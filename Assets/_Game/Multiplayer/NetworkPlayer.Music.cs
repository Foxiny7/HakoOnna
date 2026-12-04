using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // What her hunt's music (HuntMusic) asks of the local explorer's pawn.
    public sealed partial class NetworkPlayer
    {
        // Owner: this explorer is still in the match, alive and in the house: not taken, not killed in her hands, not
        // out through the gate.
        internal bool AliveInside => IsOwner && IsSpawned && !taken && !executed && !escaped;

        // Owner: she holds this explorer in the open (HuntView); they are looking at her, whatever a ray would say.
        internal bool HeldInTheOpen => heldInHunt;

        // Owner: the camera this explorer sees through, for the music's sight test.
        internal Camera EyeCamera => playerCamera;
    }
}
