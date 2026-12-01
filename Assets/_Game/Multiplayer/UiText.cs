using HakoOnna.Art;
using HakoOnna.Localization;
using HakoOnna.Rules;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // What the HUD shows, through the zh / en table (GameText, Docs/HakoOnna_Localization.md): the names the game
    // builds a key for, the font, and the labels on the 3D maps.
    internal static class UiText
    {
        private static GUIStyle tag, cross;

        // First thing in every OnGUI: the default skin then draws with Noto Sans SC, which has the Chinese and the
        // English both, rather than with whatever font Windows falls back to for Chinese.
        internal static void Begin()
        {
            var font = GameText.UiFont;
            if (font) GUI.skin.font = font;
        }

        internal static string Item(ItemKind kind) => GameText.Get("item." + kind);

        // By the room's id, so the scene keeps its own labels; a room the table lacks shows its scene label.
        internal static string Room(HouseGraph graph, int room)
        {
            var info = graph.rooms[room];
            return GameText.TryGet("room." + info.id, out var name) ? name : info.label;
        }

        // By the name the map gives the landmark (HouseMapProxy.landmarkLabels).
        internal static string Landmark(string label) => GameText.TryGet("landmark." + label, out var name) ? name : label;

        // A teammate's given name, by look (ExplorerVisual.Names).
        internal static string Explorer(int character) =>
            GameText.Get("explorer." + ExplorerVisual.Names[character % ExplorerVisual.Names.Length]);

        // A name on a 3D map, on one line and centred under the point: as wide as its text, since the English names
        // are longer than the old Japanese ones.
        internal static void Tag(float x, float y, string text)
        {
            tag ??= new GUIStyle(GUI.skin.label) { wordWrap = false };
            var size = tag.CalcSize(new GUIContent(text));
            GUI.Label(new Rect(x - size.x / 2, y, size.x, size.y), text, tag);
        }

        // The aiming cross, in the skin's old font: Noto's taller lines would put the "+" a few pixels below the
        // middle of the screen, where the aim is.
        internal static void Crosshair()
        {
            cross ??= new GUIStyle(GUI.skin.label) { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") };
            GUI.Label(new Rect(Screen.width / 2 - 4, Screen.height / 2 - 10, 20, 24), "+", cross);
        }
    }
}
