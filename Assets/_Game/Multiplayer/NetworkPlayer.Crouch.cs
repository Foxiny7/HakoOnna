using UnityEngine;
using UnityEngine.SceneManagement;

namespace HakoOnna.Multiplayer
{
    public sealed partial class NetworkPlayer
    {
        // The existing NetworkTransform carries the authoritative height to observers and late joiners.
        private float CrouchScale => Mathf.Clamp(config.crouchHeight, 2 * config.PlayerRadius, config.PlayerHeight) / config.PlayerHeight;
        internal bool IsCrouched => transform.localScale.y < .999f;
        private float CurrentEyeHeight => Mathf.Lerp(config.EyeHeight, config.crouchEyeHeight,
            Mathf.InverseLerp(1, CrouchScale, transform.localScale.y));
        private readonly Collider[] headroomHits = new Collider[2];

        internal bool SetCrouch(bool crouch)
        {
            if (crouch == IsCrouched) return true;
            if (!crouch)
            {
                float radius = controller.radius - controller.skinWidth;
                var bottom = transform.position + Vector3.up * (config.PlayerHeight * CrouchScale - controller.radius);
                var top = transform.position + Vector3.up * (config.PlayerHeight - controller.radius);
                int count = gameObject.scene.GetPhysicsScene().OverlapCapsule(bottom, top, radius, headroomHits,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (headroomHits[i] != controller) return false;
            }
            var scale = transform.localScale;
            scale.y = crouch ? CrouchScale : 1;
            transform.localScale = scale;
            return true;
        }
    }
}
