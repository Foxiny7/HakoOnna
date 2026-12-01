using UnityEngine;

namespace HakoOnna.Localization
{
    // Points at the font IMGUI draws with, from a Resources asset, so that builds include the font file where the UI
    // fonts live (Assets/_Art/UI/Fonts). Resources/GameTextFont.asset is made by GameTextSetup
    // (HakoOnna → Localization → Set Up Font).
    public sealed class GameTextFont : ScriptableObject
    {
        public Font font;
    }
}
