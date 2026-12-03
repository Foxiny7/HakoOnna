using System;
using System.Globalization;
using HakoOnna.Localization;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The map's own settings page (rework 7.10), behind the settings page's 地图 row: the minimap's size, opacity,
    // turning, zoom, and whether the route and the sound range are drawn (MapSettings).
    internal sealed partial class GameMenu
    {
        private void BuildMapSettings()
        {
            var page = NewPage(PageId.MapSettings, "hako-settings-page");
            var panel = Box(page.root, "hako-settings");
            Text(panel, "settings.map", "hako-heading");
            var rows = Box(panel, "hako-rows");
            SliderRow(page, rows, "settings.minimapSize", MapSettings.MinSize, MapSettings.MaxSize, 20f,
                () => MapSettings.Size, value => MapSettings.Size = value,
                value => value.ToString("0", CultureInfo.InvariantCulture));
            SliderRow(page, rows, "settings.minimapOpacity", MapSettings.MinOpacity, MapSettings.MaxOpacity, .05f,
                () => MapSettings.Opacity, value => MapSettings.Opacity = value,
                value => Mathf.RoundToInt(value * 100f).ToString(CultureInfo.InvariantCulture) + "%");
            ChoiceRow(page, rows, "settings.minimapTurn",
                () => GameText.Get(MapSettings.Turns ? "settings.minimapTurns" : "settings.minimapNorth"),
                _ => MapSettings.Turns = !MapSettings.Turns);
            SliderRow(page, rows, "settings.minimapZoom", MapSettings.MinZoom, MapSettings.MaxZoom, .25f,
                () => MapSettings.Zoom, value => MapSettings.Zoom = value,
                value => value.ToString("0.00", CultureInfo.InvariantCulture) + "×");
            ChoiceRow(page, rows, "settings.mapRoute", () => OnOff(MapSettings.Route), _ => MapSettings.Route = !MapSettings.Route);
            ChoiceRow(page, rows, "settings.mapSound", () => OnOff(MapSettings.Sound), _ => MapSettings.Sound = !MapSettings.Sound);
            var buttons = Box(panel, "hako-buttons");
            Word(page, buttons, "settings.brightnessDefault", MapSettings.ResetAll);
            Word(page, buttons, "menu.back", Pop);
            page.hidden = GameSettings.Flush;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // MinimapShots: the settings page, then the map's page on it; and back to where it was.
        internal void ShotMapSettings(bool open)
        {
            if (open)
            {
                Push(PageId.Settings);
                Push(PageId.MapSettings);
            }
            else
            {
                Pop();
                Pop();
            }
        }
#endif
    }
}
