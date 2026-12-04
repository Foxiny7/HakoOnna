"""The main menu's music (UI proposal 11.12), step 1 of 2: the ElevenLabs takes as WAV, so that music_menu.py (numpy,
scipy) can read them.

Runs inside Blender, whose audio module (aud) reads the MP3s ElevenLabs gives (this machine has no ffmpeg):

  blender -b --factory-startup --python-exit-code 1 --python Assets/_Art/Tools~/music_menu_decode.py -- <project root>

Reads  Assets/_Art/Import~/music_menu/takes/MenuTheme_<n>.mp3   (never written to)
Writes Assets/_Art/Import~/music_menu/wav/MenuTheme_<n>.wav     (WAV 48 kHz 32-bit float stereo, the takes' own rate
                                                                and level: nothing is mixed down, so nothing clips)
"""
import os
import sys

import aud

SR = 48000


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    root = args[0] if args else "."
    src = os.path.join(root, "Assets", "_Art", "Import~", "music_menu", "takes")
    out = os.path.join(root, "Assets", "_Art", "Import~", "music_menu", "wav")
    os.makedirs(out, exist_ok=True)
    for name in sorted(os.listdir(src)):
        if not name.endswith(".mp3"):
            continue
        sound = aud.Sound(os.path.join(src, name)).resample(SR, True)
        sound.write(os.path.join(out, name[:-4] + ".wav"), SR, aud.CHANNELS_STEREO, aud.FORMAT_FLOAT32,
                    aud.CONTAINER_WAV, aud.CODEC_PCM)
        print("decoded", name)


main()
