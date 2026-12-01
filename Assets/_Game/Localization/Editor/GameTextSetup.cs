using System.Text;
using UnityEditor;
using UnityEngine;

namespace HakoOnna.Localization.EditorTools
{
    // Sets up the IMGUI font (Docs/HakoOnna_Localization.md §6): the import settings of Noto Sans SC, and
    // Resources/GameTextFont.asset, which points at it so that builds include it. Run again whenever the font file
    // changes: HakoOnna → Localization → Set Up Font, or in batch mode
    // Unity.exe -batchmode -quit -projectPath <project> -executeMethod HakoOnna.Localization.EditorTools.GameTextSetup.Run
    // The log line lists the metrics of the skin's old font and of Noto, which the size below was chosen from.
    internal static class GameTextSetup
    {
        internal const string FontPath = "Assets/_Art/UI/Fonts/NotoSansSC-Regular.otf";
        internal const string HolderPath = "Assets/_Game/Localization/Resources/GameTextFont.asset";
        // The size every style of the default skin draws at (they all say 0: the font's own size). The skin's old font
        // (LegacyRuntime, Arial-like) is 13 with lines of 14 px; Noto at 12 has Latin letters of nearly that size
        // (x-height 6.5 px against 6.7) and Chinese at 12 px, on lines of 17 px. At 14 the lines are 20 px and the
        // 24 px boxes of the HUD cut the bottoms of the letters off.
        internal const int FontSize = 12;

        [MenuItem("HakoOnna/Localization/Set Up Font")]
        internal static void Run()
        {
            if (!(AssetImporter.GetAtPath(FontPath) is TrueTypeFontImporter importer))
            {
                Debug.LogError("[GameText] " + FontPath + " is missing");
                return;
            }
            var before = $"import before: size {importer.fontSize}, {importer.fontTextureCase}, data {importer.includeFontData}, " +
                $"{importer.fontRenderingMode}, ascent {importer.ascentCalculationMode}, names {string.Join(",", importer.fontNames ?? new string[0])}";
            importer.fontSize = FontSize;
            importer.fontTextureCase = FontTextureCase.Dynamic;
            importer.includeFontData = true;
            importer.fontRenderingMode = FontRenderingMode.HintedSmooth;
            importer.ascentCalculationMode = AscentCalculationMode.FaceAscender;
            importer.SaveAndReimport();

            var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            var holder = AssetDatabase.LoadAssetAtPath<GameTextFont>(HolderPath);
            if (!holder)
            {
                holder = ScriptableObject.CreateInstance<GameTextFont>();
                AssetDatabase.CreateAsset(holder, HolderPath);
            }
            holder.font = font;
            EditorUtility.SetDirty(holder);
            AssetDatabase.SaveAssets();
            Debug.Log("[GameText] font set up\n" + before + "\n" + Metrics(font));
        }

        private static string Metrics(Font noto)
        {
            var text = new StringBuilder();
            var skin = EditorGUIUtility.GetBuiltinSkin(EditorSkin.Game);
            Describe(text, "game skin font", skin ? skin.font : null);
            Describe(text, "LegacyRuntime.ttf", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Describe(text, "Noto Sans SC", noto);
            if (skin)
                foreach (var style in new[] { skin.label, skin.button, skin.box, skin.toggle, skin.textField })
                    text.AppendLine($"  {style.name}: fontSize {style.fontSize}, padding {style.padding}, wrap {style.wordWrap}, " +
                        $"clip {style.clipping}, {style.alignment}, height {Height(style)}");
            return text.ToString();
        }

        // Outside OnGUI this can fail; the number is only for the log.
        private static string Height(GUIStyle style)
        {
            try { return style.CalcHeight(new GUIContent("Ag 字"), 400).ToString("0.#"); }
            catch (System.Exception e) { return "? (" + e.GetType().Name + ")"; }
        }

        private static void Describe(StringBuilder text, string what, Font font)
        {
            if (!font) text.AppendLine(what + ": none");
            else text.AppendLine($"{what}: {font.name}, size {font.fontSize}, lineHeight {font.lineHeight}, ascent {font.ascent}, dynamic {font.dynamic}");
        }
    }
}
