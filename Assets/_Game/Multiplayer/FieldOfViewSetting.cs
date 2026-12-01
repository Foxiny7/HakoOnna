using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The field of view from the settings (GameSettings.FieldOfView) on the player's own camera: the explorer's, hers,
    // and the same camera when a dead player spectates. It follows the slider while the settings page moves it.
    [RequireComponent(typeof(Camera))]
    internal sealed class FieldOfViewSetting : MonoBehaviour
    {
        private Camera view;

        private void OnEnable()
        {
            view = GetComponent<Camera>();
            GameSettings.Changed += Apply;
            Apply();
        }

        private void OnDisable() => GameSettings.Changed -= Apply;

        private void Apply()
        {
            if (view) view.fieldOfView = GameSettings.FieldOfView;
        }
    }
}
