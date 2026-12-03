using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Rework 7.10 (the user, 2026-12-01: “设置里可以改自己的地图设置”): each player's own minimap and map settings, kept
    // in PlayerPrefs like the rest of the settings page (GameSettings) and applied at once. The items are the rework's
    // 【建议】 list: size, opacity, turning with the player or north up, zoom, the route, the sound range.
    internal static class MapSettings
    {
        private const string Prefix = "HakoOnna.Settings.Map.";

        // The minimap's side in HUD pixels (HudSkin.Px); 260 is the corner the HUD keeps free for it.
        internal const float MinSize = 180f, MaxSize = 360f, DefaultSize = 260f;
        internal const float MinOpacity = .3f, MaxOpacity = 1f, DefaultOpacity = .85f;
        // 1× shows this many metres from the middle to the edge.
        internal const float MinZoom = .5f, MaxZoom = 2f, ZoomMetres = 16f;

        private static bool loaded, turns, route, sound;
        private static float size, opacity, zoom;

        internal static float Size
        {
            get { Load(); return size; }
            set => Save("Size", size = Mathf.Round(Mathf.Clamp(value, MinSize, MaxSize)));
        }

        internal static float Opacity
        {
            get { Load(); return opacity; }
            set => Save("Opacity", opacity = Mathf.Clamp(value, MinOpacity, MaxOpacity));
        }

        // True: the minimap turns with the player, who always faces up; false: north is always up.
        internal static bool Turns
        {
            get { Load(); return turns; }
            set => Save("Turns", (turns = value) ? 1 : 0);
        }

        internal static float Zoom
        {
            get { Load(); return zoom; }
            set => Save("Zoom", zoom = Mathf.Clamp(value, MinZoom, MaxZoom));
        }

        // Metres from the minimap's middle to its edge.
        internal static float Metres => ZoomMetres / Zoom;

        internal static bool Route
        {
            get { Load(); return route; }
            set => Save("Route", (route = value) ? 1 : 0);
        }

        internal static bool Sound
        {
            get { Load(); return sound; }
            set => Save("Sound", (sound = value) ? 1 : 0);
        }

        internal static void ResetAll()
        {
            foreach (var key in new[] { "Size", "Opacity", "Turns", "Zoom", "Route", "Sound" })
                PlayerPrefs.DeleteKey(Prefix + key);
            PlayerPrefs.Save();
            loaded = false;
        }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            size = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Size", DefaultSize), MinSize, MaxSize);
            opacity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Opacity", DefaultOpacity), MinOpacity, MaxOpacity);
            turns = PlayerPrefs.GetInt(Prefix + "Turns", 1) != 0;
            zoom = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Zoom", 1f), MinZoom, MaxZoom);
            route = PlayerPrefs.GetInt(Prefix + "Route", 1) != 0;
            sound = PlayerPrefs.GetInt(Prefix + "Sound", 1) != 0;
        }

        private static void Save(string key, float value) => PlayerPrefs.SetFloat(Prefix + key, value);

        private static void Save(string key, int value) => PlayerPrefs.SetInt(Prefix + key, value);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => loaded = false;
    }
}
