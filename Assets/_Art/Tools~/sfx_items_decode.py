"""The item sounds (and the doors, padlocks and drops), step 1 of 2: the ElevenLabs takes as WAV, so that sfx_items.py (numpy, scipy) can read them.

Runs inside Blender, whose audio module (aud) reads the MP3s ElevenLabs gives (this machine has no ffmpeg):

  blender -b --factory-startup --python-exit-code 1 --python Assets/_Art/Tools~/sfx_items_decode.py -- <project root> [folder]

Reads  Assets/_Art/Import~/<folder>/takes/<Name>_<n>.mp3   (never written to; folder: sfx_items, or sfx_doors for
                                                           the doors, padlocks and drops of sfx_doors.py)
Writes Assets/_Art/Import~/<folder>/wav/<Name>_<n>.wav     (WAV 48 kHz 16-bit mono, 12 dB down: aud's mono mix adds
                                                           the two channels; the cut script sets the level)
"""
import os
import sys

import aud

SR = 48000


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    root = args[0] if args else "."
    folder = args[1] if len(args) > 1 else "sfx_items"
    src = os.path.join(root, "Assets", "_Art", "Import~", folder, "takes")
    out = os.path.join(root, "Assets", "_Art", "Import~", folder, "wav")
    os.makedirs(out, exist_ok=True)
    for name in sorted(os.listdir(src)):
        if not name.endswith(".mp3"):
            continue
        sound = aud.Sound(os.path.join(src, name)).rechannel(aud.CHANNELS_MONO).resample(SR, False).volume(.25)
        sound.write(os.path.join(out, name[:-4] + ".wav"), SR, aud.CHANNELS_MONO, aud.FORMAT_S16, aud.CONTAINER_WAV,
                    aud.CODEC_PCM)
        print("decoded", name)


main()
