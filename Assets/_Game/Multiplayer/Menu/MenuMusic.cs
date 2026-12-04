using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The main menu's music (UI proposal 11.12): four takes of one slow piece, Resources/Music/MenuTheme_1 … _4
    // (ElevenLabs; cut and levelled to -23 LUFS by Tools~/music_menu.py). Each time the menu comes up one of them plays,
    // picked at random, and when it ends another follows after a short rest, never the one just heard. It starts with the
    // menu (GameMenu.HouseReady) and fades out when the match begins, under the gate intro, or when the session ends and
    // the house is loaded again. How loud: Level times the music volume on the sound page (GameSettings.MusicVolume),
    // read every frame, so the slider is heard as it moves; the master volume is over it as over every sound.
    internal sealed class MenuMusic : MonoBehaviour
    {
        private const string Resource = "Music/MenuTheme_";
        private const int Takes = 4;
        private const float Level = .5f;     // 【建议】 at 100 % music volume
        private const float FadeIn = 2.5f;   // s, as the menu comes up
        private const float Rest = 3f;       // s of quiet between two takes

        private static MenuMusic current;
        private static int last = -1;        // the take heard last, kept while the game runs

        private AudioSource source;
        private float fade, fadeSpeed = 1f / FadeIn, startedAt, restUntil = -1f;
        private bool ending;

        // The menu has come up.
        internal static void Begin()
        {
            if (Application.isBatchMode || current && !current.ending) return;
            if (current) Destroy(current.gameObject);
            current = new GameObject("MenuMusic").AddComponent<MenuMusic>();
        }

        // The match begins or the session ends: quiet within `seconds`, then gone.
        internal static void End(float seconds)
        {
            if (!current || current.ending) return;
            current.ending = true;
            current.fadeSpeed = seconds > 0f ? 1f / seconds : float.PositiveInfinity;
        }

        private void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.priority = 0;
            source.dopplerLevel = 0f;
            source.bypassReverbZones = true;
            source.bypassListenerEffects = true;
            source.ignoreListenerPause = true;
            source.volume = 0f;
            Next();
        }

        // A take other than the last one.
        private void Next()
        {
            int pick = Random.Range(0, last >= 0 ? Takes - 1 : Takes);
            if (last >= 0 && pick >= last) pick++;
            last = pick;
            var clip = Resources.Load<AudioClip>(Resource + (pick + 1));
            if (!clip)
            {
                Debug.LogWarning("[MenuMusic] Resources/" + Resource + (pick + 1) + " is missing.");
                Destroy(gameObject);
                return;
            }
            source.clip = clip;
            source.Play();
            startedAt = Time.unscaledTime;
            restUntil = -1f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log("[MenuMusic] " + clip.name + " (" + clip.length.ToString("0.0") + " s)");
#endif
        }

        private void Update()
        {
            fade = Mathf.MoveTowards(fade, ending ? 0f : 1f, fadeSpeed * Mathf.Min(Time.unscaledDeltaTime, .1f));
            source.volume = Level * GameSettings.MusicVolume * fade * fade;
            if (ending)
            {
                if (fade <= 0f) Destroy(gameObject);
                return;
            }
            // Over (the first second is allowed for a streamed take that is still opening): a rest, then the next.
            if (source.isPlaying || Time.unscaledTime - startedAt < 1f) return;
            if (restUntil < 0f) restUntil = Time.unscaledTime + Rest;
            else if (Time.unscaledTime >= restUntil) Next();
        }

        private void OnDestroy()
        {
            if (current == this) current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            current = null;
            last = -1;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The menu shots' log line: which take, where in it, and how loud it is played.
        internal static string Describe() => !current ? "none"
            : (current.source.clip ? current.source.clip.name : "no clip") + " at " + current.source.time.ToString("0.0") +
              " s, volume " + current.source.volume.ToString("0.000") + " (level " + Level + " × music " +
              GameSettings.MusicVolume.ToString("0.00") + " × fade " + (current.fade * current.fade).ToString("0.00") + ")" +
              (current.ending ? ", ending" : "");
#endif
    }
}
