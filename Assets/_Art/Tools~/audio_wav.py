"""Any audio file Blender can read (the MP3s ElevenLabs gives) to WAV, 48 kHz 32-bit float stereo, so that the numpy /
scipy tools can read it. Runs inside Blender, whose audio module (aud) decodes through Blender's own FFmpeg (this
machine has no ffmpeg):

  blender -b --factory-startup --python-exit-code 1 --python Assets/_Art/Tools~/audio_wav.py -- <in> <out.wav> [...]

Takes pairs of paths. Nothing is mixed down or levelled, so nothing clips.
"""
import os
import sys

import aud

SR = 48000


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args or len(args) % 2:
        raise SystemExit("expected pairs: <in> <out.wav>")
    for src, dst in zip(args[::2], args[1::2]):
        os.makedirs(os.path.dirname(os.path.abspath(dst)), exist_ok=True)
        aud.Sound(src).resample(SR, True).write(dst, SR, aud.CHANNELS_STEREO, aud.FORMAT_FLOAT32, aud.CONTAINER_WAV,
                                                aud.CODEC_PCM)
        print("decoded", dst)


main()
