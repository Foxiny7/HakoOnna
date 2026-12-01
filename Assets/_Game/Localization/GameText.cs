using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("HakoOnna.Tests.EditMode")]

namespace HakoOnna.Localization
{
    // The languages the game ships in, in the table's column order (Docs/HakoOnna_Localization.md).
    public enum GameLanguage { Chinese, English }

    // Every line the player reads comes from one table, Resources/GameText.txt: one entry per line, its key, the
    // Chinese, the English and a note, separated by tabs. The doc's §7 says how to add one.
    // Which language: what the player picked last (PlayerPrefs), else Chinese on a Chinese Windows (Simplified or
    // Traditional) and English on any other. -hakoLanguage zh|en on the command line wins over both for that run and is
    // not remembered.
    public static class GameText
    {
        public const string PrefsKey = "HakoOnna.Language";
        public const string Argument = "-hakoLanguage";
        internal const string TableResource = "GameText";
        internal const string FontResource = "GameTextFont";

        private static Dictionary<string, string[]> table;
        private static GameLanguage? current;
        private static Font font;
        private static bool fontLoaded;
        private static readonly HashSet<string> reported = new HashSet<string>();

        // After the language changes. IMGUI reads its text every frame and needs nothing; UI that keeps text around
        // (UI Toolkit labels) sets it again here.
        public static event Action Changed;

        public static GameLanguage Current => current ??= StartLanguage();

        // Switch and remember it: the next launch starts in this language too.
        public static void Set(GameLanguage language)
        {
            PlayerPrefs.SetString(PrefsKey, Code(language));
            PlayerPrefs.Save();
            Use(language);
        }

        // Switch for this run only (tests).
        internal static void Use(GameLanguage language)
        {
            if (current == language) return;
            current = language;
            Changed?.Invoke();
        }

        // The language's own name for itself, the way language menus list them. Not in the table on purpose.
        public static string NativeName(GameLanguage language) => language == GameLanguage.Chinese ? "中文" : "English";

        public static string Code(GameLanguage language) => language == GameLanguage.Chinese ? "zh" : "en";

        public static bool TryParse(string code, out GameLanguage language)
        {
            switch ((code ?? "").Trim().ToLowerInvariant())
            {
                case "zh": language = GameLanguage.Chinese; return true;
                case "en": language = GameLanguage.English; return true;
                default: language = GameLanguage.English; return false;
            }
        }

        internal static GameLanguage FromSystem(SystemLanguage system) =>
            system == SystemLanguage.Chinese || system == SystemLanguage.ChineseSimplified ||
            system == SystemLanguage.ChineseTraditional ? GameLanguage.Chinese : GameLanguage.English;

        private static GameLanguage StartLanguage()
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, Argument);
            if (at >= 0 && at + 1 < args.Length && TryParse(args[at + 1], out var forced)) return forced;
            if (TryParse(PlayerPrefs.GetString(PrefsKey, ""), out var picked)) return picked;
            return FromSystem(Application.systemLanguage);
        }

        // The text for a key in the current language. A key the table lacks shows as itself, and is logged once.
        public static string Get(string key)
        {
            if (TryGet(key, out var text)) return text;
            Report(key, "is not in Resources/GameText.txt");
            return key ?? "";
        }

        // The same with {0}, {1}… filled in, in the invariant culture (2.5 s, never 2,5 s).
        public static string Get(string key, params object[] args)
        {
            var pattern = Get(key);
            try { return string.Format(CultureInfo.InvariantCulture, pattern, args); }
            catch (FormatException)
            {
                Report(key, "has other placeholders than the code fills in");
                return pattern;
            }
        }

        public static bool Has(string key) => key != null && Table.ContainsKey(key);

        public static bool TryGet(string key, out string text)
        {
            if (key == null || !Table.TryGetValue(key, out var row))
            {
                text = null;
                return false;
            }
            text = row[(int)Current];
            // Chinese is written first: an entry without its English yet shows the Chinese rather than nothing.
            if (text.Length == 0) text = row[(int)GameLanguage.Chinese];
            return true;
        }

        // The font IMGUI draws with: Noto Sans SC, which has the Chinese and the Latin letters both, so the screen keeps
        // one look in either language. Null if Resources/GameTextFont.asset is missing (the skin's own font is used).
        public static Font UiFont
        {
            get
            {
                if (!fontLoaded)
                {
                    fontLoaded = true;
                    var holder = Resources.Load<GameTextFont>(FontResource);
                    font = holder ? holder.font : null;
                }
                return font;
            }
        }

        internal static Dictionary<string, string[]> Table
        {
            get
            {
                if (table != null) return table;
                var asset = Resources.Load<TextAsset>(TableResource);
                var problems = new List<string>();
                if (!asset) problems.Add("Resources/" + TableResource + ".txt is missing");
                table = Parse(asset ? asset.text : "", problems);
                foreach (var problem in problems) Debug.LogWarning("[GameText] " + problem);
                return table;
            }
        }

        // Read the table and the saved choice again, as the next launch will (tests).
        internal static void Reload()
        {
            table = null;
            current = null;
        }

        // Columns: key, zh, en, then an optional note for whoever writes the text. Blank lines and lines starting with #
        // are skipped; the first other line is the header. In a cell, \n is a line break and \\ a backslash.
        internal static Dictionary<string, string[]> Parse(string text, List<string> problems)
        {
            var rows = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var lines = text.TrimStart('﻿').Replace("\r\n", "\n").Split('\n');
            bool header = true;
            for (int n = 0; n < lines.Length; n++)
            {
                var line = lines[n];
                if (line.Trim().Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                var cells = line.Split('\t');
                if (header)
                {
                    header = false;
                    if (cells.Length < 3 || cells[0] != "key" || cells[1] != "zh" || cells[2] != "en")
                        problems.Add($"line {n + 1}: the header has to be key, zh, en, note (tab-separated)");
                    continue;
                }
                if (cells.Length < 3 || cells.Length > 4)
                {
                    problems.Add($"line {n + 1}: {cells.Length} cells; an entry is key, zh, en and a note, between tabs");
                    continue;
                }
                var key = cells[0].Trim();
                if (key.Length == 0) problems.Add($"line {n + 1}: no key");
                else if (rows.ContainsKey(key)) problems.Add($"line {n + 1}: {key} is in the table twice");
                else rows.Add(key, new[] { Unescape(cells[1]), Unescape(cells[2]) });
            }
            return rows;
        }

        private static string Unescape(string cell)
        {
            if (cell.IndexOf('\\') < 0) return cell;
            var text = new StringBuilder(cell.Length);
            for (int i = 0; i < cell.Length; i++)
            {
                char c = cell[i];
                if (c == '\\' && i + 1 < cell.Length)
                {
                    char next = cell[++i];
                    text.Append(next == 'n' ? '\n' : next);
                }
                else text.Append(c);
            }
            return text.ToString();
        }

        private static void Report(string key, string problem)
        {
            if (reported.Add(key + " " + problem)) Debug.LogWarning($"[GameText] {key} {problem}");
        }

        // Play mode without a domain reload keeps statics: every run starts from the files and the saved choice.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            table = null;
            current = null;
            font = null;
            fontLoaded = false;
            reported.Clear();
            Changed = null;
        }
    }
}
