using System;
using System.Collections.Generic;
using System.Globalization;
using HakoOnna.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace HakoOnna.Multiplayer
{
    // The settings page (UI proposal 5.4, decided 2026-11-29; no key rebinding yet): mouse speed, invert Y, field of
    // view, volume, brightness (its own page with marks to set it by), window, resolution, vertical sync, frame cap and
    // the language. Each change applies and is kept at once (GameSettings); the file is written when the page closes.
    internal sealed partial class GameMenu
    {
        private static readonly string[] WindowKeys = { "settings.windowBorderless", "settings.windowFull", "settings.windowed" };
        private List<Vector2Int> resolutions = new List<Vector2Int>();
        private BrightnessChart chart;

        private void BuildSettings()
        {
            var page = NewPage(PageId.Settings, "hako-settings-page");
            var panel = Box(page.root, "hako-settings");
            Text(panel, "settings.title", "hako-heading");
            var rows = Box(panel, "hako-rows");
            SliderRow(page, rows, "settings.lookSpeed", GameSettings.MinLookSpeed, GameSettings.MaxLookSpeed, .1f,
                () => GameSettings.LookSpeed, value => GameSettings.LookSpeed = value,
                value => value.ToString("0.0", CultureInfo.InvariantCulture) + "×");
            ChoiceRow(page, rows, "settings.invertY", () => OnOff(GameSettings.InvertY), _ => GameSettings.InvertY = !GameSettings.InvertY);
            SliderRow(page, rows, "settings.fieldOfView", GameSettings.MinFieldOfView, GameSettings.MaxFieldOfView, 1f,
                () => GameSettings.FieldOfView, value => GameSettings.FieldOfView = value,
                value => value.ToString("0", CultureInfo.InvariantCulture) + "°");
            SliderRow(page, rows, "settings.volume", 0f, 1f, .05f,
                () => GameSettings.MasterVolume, value => GameSettings.MasterVolume = value,
                value => Mathf.RoundToInt(value * 100f).ToString(CultureInfo.InvariantCulture) + "%");
            // The voice (V1.3 10.2): push-to-talk or an open microphone, the others' loudness, which microphone.
            ChoiceRow(page, rows, "settings.voiceMode",
                () => VoiceSettings.OpenMic ? GameText.Get("settings.voiceOpen") : GameText.Get("settings.voicePush", VoiceChat.KeyName(session ? session.Config.voiceKey : UnityEngine.InputSystem.Key.V)),
                _ => VoiceSettings.OpenMic = !VoiceSettings.OpenMic);
            SliderRow(page, rows, "settings.voiceVolume", 0f, 1f, .05f,
                () => VoiceSettings.Volume, value => VoiceSettings.Volume = value,
                value => Mathf.RoundToInt(value * 100f).ToString(CultureInfo.InvariantCulture) + "%");
            ChoiceRow(page, rows, "settings.microphone",
                () => VoiceSettings.Microphone.Length == 0 ? GameText.Get("settings.microphoneDefault") : VoiceSettings.Microphone,
                step => VoiceSettings.Microphone = Step(VoiceSettings.Microphones(), VoiceSettings.Microphone, step));
            LinkRow(page, rows, "settings.brightness", () => BrightnessText(GameSettings.Brightness), () => Push(PageId.Brightness));
            ChoiceRow(page, rows, "settings.window", () => GameText.Get(WindowKeys[Math.Max(0, Array.IndexOf(GameSettings.WindowModes, GameSettings.WindowMode))]),
                step => GameSettings.WindowMode = Step(GameSettings.WindowModes, GameSettings.WindowMode, step));
            ChoiceRow(page, rows, "settings.resolution", () => SizeText(GameSettings.Resolution),
                step => GameSettings.Resolution = Step(resolutions, GameSettings.Resolution, -step));
            ChoiceRow(page, rows, "settings.vsync", () => OnOff(GameSettings.VSync), _ => GameSettings.VSync = !GameSettings.VSync);
            ChoiceRow(page, rows, "settings.frameCap",
                () => GameSettings.VSync ? GameText.Get("settings.frameCapVsync")
                    : GameSettings.FrameCap <= 0 ? GameText.Get("settings.unlimited")
                    : GameSettings.FrameCap.ToString(CultureInfo.InvariantCulture),
                step => GameSettings.FrameCap = Step(GameSettings.FrameCaps, GameSettings.FrameCap, step),
                () => !GameSettings.VSync);
            LinkRow(page, rows, "settings.map", () => "", () => Push(PageId.MapSettings));   // GameMenu.Map.cs
            ChoiceRow(page, rows, "settings.language", () => GameText.NativeName(GameText.Current),
                step => GameText.Set(GameText.Current == GameLanguage.Chinese ? GameLanguage.English : GameLanguage.Chinese));
            var buttons = Box(panel, "hako-buttons");
            Word(page, buttons, "settings.reset", () => ShowDialog(GameText.Get("settings.resetAsk"),
                ("settings.resetYes", (Action)GameSettings.ResetAll), ("dialog.cancel", (Action)null)));
            Word(page, buttons, "menu.back", Pop);
            page.shown = () => resolutions = GameSettings.Resolutions();
            page.hidden = GameSettings.Flush;
        }

        // The brightness page (UI proposal 5.4: “调到刚好看不见左边那个记号”): the camera draws three marks on black
        // in front of everything, so the picture's own grading and this setting apply to them as to the house.
        private void BuildBrightness()
        {
            var page = NewPage(PageId.Brightness, "hako-brightness-page", true);
            var top = Box(page.root, "hako-brightness-top");
            Text(top, "settings.brightness", "hako-heading");
            Text(top, "settings.brightnessHow", "hako-note");
            var bottom = Box(page.root, "hako-brightness-bottom");
            var rows = Box(bottom, "hako-rows");
            SliderRow(page, rows, "settings.brightness", GameSettings.MinBrightness, GameSettings.MaxBrightness, .02f,
                () => GameSettings.Brightness, value => GameSettings.Brightness = value, BrightnessText);
            var buttons = Box(bottom, "hako-buttons");
            Word(page, buttons, "settings.brightnessDefault", () => GameSettings.Brightness = 0f);
            Word(page, buttons, "settings.done", Pop);
            page.shown = () =>
            {
                if (!chart) chart = BrightnessChart.Show();
            };
            page.hidden = () =>
            {
                if (chart) Destroy(chart.gameObject);
                chart = null;
                GameSettings.Flush();
            };
        }

        private static string OnOff(bool on) => GameText.Get(on ? "settings.on" : "settings.off");

        private static string SizeText(Vector2Int size) =>
            size.x.ToString(CultureInfo.InvariantCulture) + " × " + size.y.ToString(CultureInfo.InvariantCulture);

        // 0 is the picture as the art was set up; shown as -25 … +25.
        private static string BrightnessText(float value)
        {
            int shown = Mathf.RoundToInt(value * 50f);
            return shown > 0 ? "+" + shown.ToString(CultureInfo.InvariantCulture) : shown.ToString(CultureInfo.InvariantCulture);
        }

        private static T Step<T>(IList<T> values, T now, int step)
        {
            if (values.Count == 0) return now;
            int at = values.IndexOf(now);
            if (at < 0) return values[0];
            return values[(at + step % values.Count + values.Count) % values.Count];
        }

        private VisualElement Row(VisualElement parent, string key)
        {
            var row = new VisualElement();   // the whole row answers the mouse
            row.AddToClassList("hako-row");
            Text(row, key, "hako-row-label");
            parent.Add(row);
            return row;
        }

        // ‹ value ›: ← → or the arrows step through the choices; Enter or a click on the row steps forward.
        private void ChoiceRow(Page page, VisualElement parent, string key, Func<string> value, Action<int> step, Func<bool> enabled = null)
        {
            var row = Row(parent, key);
            var control = Box(row, "hako-choice");
            var before = Arrow(control, "‹");
            var shown = Plain(control, "hako-value");
            var after = Arrow(control, "›");
            before.RegisterCallback<ClickEvent>(evt =>
            {
                if (TopPage == page && row.enabledInHierarchy) step(-1);
                evt.StopPropagation();
            });
            after.RegisterCallback<ClickEvent>(evt =>
            {
                if (TopPage == page && row.enabledInHierarchy) step(1);
                evt.StopPropagation();
            });
            Hook(page, new Item { element = row, activate = () => step(1), adjust = step, line = true });
            page.refresh.Add(() =>
            {
                shown.text = value();
                if (enabled != null) row.SetEnabled(enabled());
            });
        }

        // A value with its own page behind it (the brightness).
        private void LinkRow(Page page, VisualElement parent, string key, Func<string> value, Action open)
        {
            var row = Row(parent, key);
            var control = Box(row, "hako-choice");
            // An unseen ‹ keeps the value in the middle, under the other rows' values.
            Arrow(control, "‹").style.visibility = Visibility.Hidden;
            var shown = Plain(control, "hako-value");
            Arrow(control, "›").pickingMode = PickingMode.Ignore;
            Hook(page, new Item { element = row, activate = open, adjust = _ => open(), line = true });
            page.refresh.Add(() => shown.text = value());
        }

        // A line to drag along, or ← → in steps.
        private void SliderRow(Page page, VisualElement parent, string key, float min, float max, float step,
            Func<float> get, Action<float> set, Func<float, string> show)
        {
            var row = Row(parent, key);
            var track = new VisualElement();
            track.AddToClassList("hako-track");
            var line = Box(track, "hako-track-line");
            var fill = Box(track, "hako-track-fill");
            var knob = Box(track, "hako-knob");
            row.Add(track);
            var shown = Plain(row, "hako-value");

            void SetFrom(Vector2 local)
            {
                float width = track.resolvedStyle.width;
                if (!(width > 1f)) return;
                float value = Mathf.Lerp(min, max, Mathf.Clamp01(local.x / width));
                set(Mathf.Clamp(min + Mathf.Round((value - min) / step) * step, min, max));
            }

            track.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (TopPage != page || evt.button != 0) return;
                track.CapturePointer(evt.pointerId);
                SetFrom(evt.localPosition);
                evt.StopPropagation();
            });
            track.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (track.HasPointerCapture(evt.pointerId)) SetFrom(evt.localPosition);
            });
            track.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (track.HasPointerCapture(evt.pointerId)) track.ReleasePointer(evt.pointerId);
            });
            Hook(page, new Item
            {
                element = row,
                line = true,
                adjust = direction => set(Mathf.Clamp(min + Mathf.Round((get() + direction * step - min) / step) * step, min, max)),
            });
            page.refresh.Add(() =>
            {
                float t = Mathf.InverseLerp(min, max, get());
                fill.style.width = Length.Percent(t * 100f);
                knob.style.left = Length.Percent(t * 100f);
                shown.text = show(get());
            });
        }

        private static Label Arrow(VisualElement parent, string glyph)
        {
            var arrow = new Label(glyph);
            arrow.AddToClassList("hako-arrow");
            parent.Add(arrow);
            return arrow;
        }
    }
}
