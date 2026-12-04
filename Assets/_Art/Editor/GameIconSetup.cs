using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace HakoOnna.Art.EditorTools
{
    /// <summary>
    /// 游戏图标（用户 2026-12-03：“用郁子的脸”“还是之前的2D赛璐璐吧 最好是伸出双手要抓你的样子”“配色要和原来的图片一样”，
    /// 看过各尺寸后：“可以，设成图标”）。
    /// <list type="bullet">
    /// <item>画：Tools~/icon_face.py（Blender，郁子的模型摆成伸出双手的姿势，出六张通道图）→ Tools~/icon_cel.py（合成 2D 赛璐璐，
    ///   Source~/Icon/ikuko_cel.png）→ Tools~/ui_icon.py（每个尺寸各裁一张 UI/Icon/GameIcon_尺寸.png：大的是脸和双手，32 和 16 只留脸）。</item>
    /// <item>这里：八张图的导入设置（不压缩、不生成多级渐远、不缩放到 2 的幂、透明底），再填进 Player Settings：
    ///   默认图标用 1024 那张，电脑平台（Windows / macOS / Linux）每个尺寸用各自裁的那张。</item>
    /// <item>菜单 Hako/Art/游戏图标；批处理 -executeMethod HakoOnna.Art.EditorTools.GameIconSetup.Apply。重复执行结果不变。</item>
    /// </list>
    /// </summary>
    internal static class GameIconSetup
    {
        const string Dir = "Assets/_Art/UI/Icon";
        const int DefaultSize = 1024;

        static string PathOf(int size) => Dir + "/GameIcon_" + size + ".png";

        [MenuItem("Hako/Art/游戏图标")]
        public static void Apply()
        {
            var sizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Any);
            foreach (var size in sizes.Append(DefaultSize).Distinct()) Import(size);

            var fallback = Load(DefaultSize);
            int slots = Mathf.Max(1, PlayerSettings.GetIconSizes(NamedBuildTarget.Unknown, IconKind.Any).Length);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, Enumerable.Repeat(fallback, slots).ToArray(), IconKind.Any);
            PlayerSettings.SetIcons(NamedBuildTarget.Standalone, sizes.Select(Load).ToArray(), IconKind.Any);
            AssetDatabase.SaveAssets();
            Debug.Log("[Hako Icon] 默认图标 " + PathOf(DefaultSize) + "；电脑平台 " + string.Join(" / ", sizes) + " 各用 " + Dir + " 下对应的一张");
        }

        static void Import(int size)
        {
            string path = PathOf(size);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new FileNotFoundException("[Hako Icon] 缺少图标 " + path + "，先运行 Tools~/ui_icon.py");
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;          // 48 不是 2 的幂，不能被缩成 64
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }

        static Texture2D Load(int size)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PathOf(size));
            if (!texture) throw new FileNotFoundException("[Hako Icon] 读不到图标 " + PathOf(size));
            if (texture.width != size || texture.height != size)
                throw new InvalidDataException("[Hako Icon] " + PathOf(size) + " 导入后是 " + texture.width + "×" + texture.height + "，应为 " + size);
            return texture;
        }
    }
}
