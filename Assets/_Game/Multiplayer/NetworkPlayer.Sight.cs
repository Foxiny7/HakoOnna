using UnityEngine;

namespace HakoOnna.Multiplayer
{
    public sealed partial class NetworkPlayer
    {
        // Rays and sweeps from the eye look past this player's own body. A CharacterController answers ray queries with
        // a capsule 80 % of its size (PhysX's controller scale coefficient): its top is about 1.48 m above the feet,
        // under the 1.58 m eye (2026-11-28; the old 1.45 m eye was inside it). Without this, on the server, looking down
        // more than about 50° hits your own body: ground items, low containers, doors, the safe and the beam's reach.
        // The second cast starts inside the capsule, where a query no longer sees it.
        private bool SightRay(Vector3 origin, Vector3 direction, out RaycastHit hit, float distance, int mask,
            QueryTriggerInteraction triggers)
        {
            if (!Physics.Raycast(origin, direction, out hit, distance, mask, triggers)) return false;
            if (hit.collider != controller) return true;
            float skip = hit.distance + .001f;
            if (!Physics.Raycast(origin + direction * skip, direction, out hit, distance - skip, mask, triggers)) return false;
            hit.distance += skip;
            return true;
        }

        private bool SightSphere(Vector3 origin, float radius, Vector3 direction, out RaycastHit hit, float distance,
            int mask, QueryTriggerInteraction triggers)
        {
            if (!Physics.SphereCast(origin, radius, direction, out hit, distance, mask, triggers)) return false;
            if (hit.collider != controller) return true;
            float skip = hit.distance + .001f;
            if (!Physics.SphereCast(origin + direction * skip, radius, direction, out hit, distance - skip, mask, triggers))
                return false;
            hit.distance += skip;
            return true;
        }
    }
}
