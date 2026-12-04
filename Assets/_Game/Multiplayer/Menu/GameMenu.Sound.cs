using System.Globalization;
using HakoOnna.Localization;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The sound page, behind the settings page's 声音 row: the master volume, the music's (the menu's, MenuMusic; her
    // hunt's, HuntMusic) and the voice chat's mode, loudness and microphone (V1.3 10.2). These rows were on the settings
    // page itself until the music got a volume of its own: with one more row that page no longer fitted the screen.
    internal sealed partial class GameMenu
    {
        private void BuildSound()
        {
            var page = NewPage(PageId.Sound, "hako-settings-page");
            var panel = Box(page.root, "hako-settings");
            Text(panel, "settings.sound", "hako-heading");
            var rows = Box(panel, "hako-rows");
            SliderRow(page, rows, "settings.volume", 0f, 1f, .05f,
                () => GameSettings.MasterVolume, value => GameSettings.MasterVolume = value, PercentText);
            SliderRow(page, rows, "settings.musicVolume", 0f, 1f, .05f,
                () => GameSettings.MusicVolume, value => GameSettings.MusicVolume = value, PercentText);
            ChoiceRow(page, rows, "settings.voiceMode",
                () => VoiceSettings.OpenMic ? GameText.Get("settings.voiceOpen") : GameText.Get("settings.voicePush", VoiceChat.KeyName(session ? session.Config.voiceKey : UnityEngine.InputSystem.Key.V)),
                _ => VoiceSettings.OpenMic = !VoiceSettings.OpenMic);
            SliderRow(page, rows, "settings.voiceVolume", 0f, 1f, .05f,
                () => VoiceSettings.Volume, value => VoiceSettings.Volume = value, PercentText);
            ChoiceRow(page, rows, "settings.microphone",
                () => VoiceSettings.Microphone.Length == 0 ? GameText.Get("settings.microphoneDefault") : VoiceSettings.Microphone,
                step => VoiceSettings.Microphone = Step(VoiceSettings.Microphones(), VoiceSettings.Microphone, step));
            var buttons = Box(panel, "hako-buttons");
            Word(page, buttons, "settings.brightnessDefault", GameSettings.ResetSound);
            Word(page, buttons, "menu.back", Pop);
            page.hidden = GameSettings.Flush;
        }

        private static string PercentText(float value) =>
            Mathf.RoundToInt(value * 100f).ToString(CultureInfo.InvariantCulture) + "%";
    }
}
