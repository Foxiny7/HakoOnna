"""WAV to Ogg Vorbis, for music the game keeps in the repository (no Git LFS here, see .gitattributes; a 150 s stereo
WAV is 29 MB, the same as Ogg about 3.6 MB). Runs inside Blender, whose audio module (aud) writes Ogg Vorbis through
Blender's own FFmpeg (this machine has no ffmpeg):

  blender -b --factory-startup --python-exit-code 1 --python Assets/_Art/Tools~/audio_ogg.py -- <in.wav> <out.ogg> [...]

Takes pairs of paths. Stereo, 48 kHz, BITRATE bits a second.
"""
import os
import sys

import aud

SR = 48000
BITRATE = 192000


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args or len(args) % 2:
        raise SystemExit("expected pairs: <in.wav> <out.ogg>")
    for src, dst in zip(args[::2], args[1::2]):
        os.makedirs(os.path.dirname(os.path.abspath(dst)), exist_ok=True)
        aud.Sound(src).write(dst, SR, aud.CHANNELS_STEREO, aud.FORMAT_FLOAT32, aud.CONTAINER_OGG, aud.CODEC_VORBIS,
                             BITRATE)
        print("encoded", dst, os.path.getsize(dst), "bytes")


main()
