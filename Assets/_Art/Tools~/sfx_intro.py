"""The gate intro's six sounds (GateIntro.Cues, UI proposal 10.8), from the takes picked in the ElevenLabs flow
"开场音效（大门）" (2026-12-01; which take and why: Import~/sfx_intro/nodes.json) to the files the game loads.

Runs inside Blender, whose audio module (aud) reads the MP3s ElevenLabs gives (this machine has no ffmpeg):

  blender -b --factory-startup --python-exit-code 1 --python Assets/_Art/Tools~/sfx_intro.py -- <project root>

Reads  Assets/_Art/Import~/sfx_intro/<Name>.mp3   (the picked take, saved under the file name; never written to)
Writes Assets/_Game/Resources/Intro/<Name>.wav    (WAV 48 kHz 16-bit mono, like Resources/Foley)

GateIntro plays each sound the frame its cue time comes, so each file starts so that the part that matters lands on
its moment (SOUNDS below): the first sound, the main hit, or the loudest stretch. Each is cut where it has sunk into
its own noise floor (or at its longest), fades out at the end, and peaks at -1 dBFS (the Foley one-shots do).
How loud each one plays against the others is set in GateIntro.Cues, not here.
"""
import os
import struct
import sys
import tempfile

import aud
import numpy as np

SR = 48000
PEAK_DB = -1.0
ONSET_DB = -40.0     # "onset": the first sample this far under the peak
FRONT_DB = -6.0      # "front": the first 5 ms whose level is this close to the loudest 5 ms
TAIL_DB = -60.0      # died away under this (10 ms windows) ...
FLOOR_DB = 6.0       # ... or within this of the take's own noise floor
FADE_IN = .003       # s, so a cut never clicks
LOUD_FADE_IN = .15   # s, when the cut goes into a sound that is already rising ("loud")

# name: (what lines up, seconds into the file it lands, longest in seconds, fade-out in seconds)
SOUNDS = {
    "CarDoor": ("onset", .005, 1.0, .25),      # cue 0.9 s: someone shuts the car behind them
    "GateCreak": ("onset", .005, 3.2, .40),    # cue 1.2 s: the leaves swing open over about 2 s
    "TorchClick": ("onset", .005, .25, .08),   # each flashlight switching on
    "GateGust": ("loud", .60, 3.2, .50),       # cue 10.2 s: loudest at 10.8 s, while the leaves swing shut (10.6-10.95)
    "GateSlam": ("front", .05, 2.8, .40),      # cue SlamHit - .05 s: the hit lands on SlamHit (10.95 s)
    "GateRattle": ("front", .07, .8, .08),     # cues 14.3 / 14.85 / 15.4 s: the knock as the leaves stop, .08 s into
}                                              # their .16 s jolt


def read_wav16(path):
    """A 16-bit mono WAV at SR as written by aud (RIFF, fmt tag 1)."""
    data = open(path, "rb").read()
    pos, fmt, body16 = 12, None, None
    while pos + 8 <= len(data):
        tag, size = data[pos:pos + 4], struct.unpack("<I", data[pos + 4:pos + 8])[0]
        body = data[pos + 8:pos + 8 + size]
        if tag == b"fmt ":
            fmt = struct.unpack("<HHIIHH", body[:16])
        elif tag == b"data":
            body16 = body[:len(body) // 2 * 2]
        pos += 8 + size + (size & 1)
    if fmt is None or body16 is None or fmt[0] not in (1, 0xFFFE) or fmt[1] != 1 or fmt[2] != SR or fmt[5] != 16:
        raise ValueError(f"{path}: unexpected WAV {fmt}")
    return np.frombuffer(body16, dtype="<i2").astype(np.float64) / 32768.0


def write_wav16(path, x):
    pcm = np.clip(np.round(x * 32767.0), -32768, 32767).astype("<i2").tobytes()
    head = struct.pack("<4sI4s4sIHHIIHH4sI", b"RIFF", 36 + len(pcm), b"WAVE", b"fmt ", 16, 1, 1, SR, SR * 2, 2, 16,
                       b"data", len(pcm))
    with open(path, "wb") as f:
        f.write(head + pcm)


def db(x):
    return 20.0 * np.log10(np.maximum(x, 1e-12))


def level(x, win, hop):
    """RMS over win-second windows every hop seconds, and the sample at each window's middle."""
    w, h = max(1, int(round(win * SR))), max(1, int(round(hop * SR)))
    c = np.concatenate([[0.0], np.cumsum(x * x)])
    s = np.arange(0, max(1, len(x) - w + 1), h)
    return np.sqrt(np.maximum(c[np.minimum(s + w, len(x))] - c[s], 0.0) / w), s + w // 2


def anchor(x, mode):
    """The sample that has to land on the cue's moment."""
    peak = np.max(np.abs(x))
    if mode == "onset":
        return int(np.argmax(np.abs(x) >= peak * 10 ** (ONSET_DB / 20.0)))
    if mode == "front":
        e, mid = level(x, .005, .001)
        return int(mid[int(np.argmax(e >= e.max() * 10 ** (FRONT_DB / 20.0)))])
    if mode == "loud":
        e, mid = level(x, .1, .005)
        return int(mid[int(np.argmax(e))])
    raise ValueError(mode)


def shape(x, mode, at, longest, fade):
    peak = np.max(np.abs(x))
    if peak <= 0:
        raise ValueError("silent take")
    point = anchor(x, mode)
    start = point - int(round(at * SR))
    if start < 0:  # less in front of it than wanted: silence first
        x, start = np.concatenate([np.zeros(-start), x]), 0
    x = x[start:]
    win = int(.01 * SR)
    frames = len(x) // win
    lv = np.array([np.max(np.abs(x[i * win:(i + 1) * win])) for i in range(frames)])
    floor = np.percentile(lv, 5)
    alive = np.nonzero(lv >= max(peak * 10 ** (TAIL_DB / 20.0), floor * 10 ** (FLOOR_DB / 20.0)))[0]
    end = (alive[-1] + 1) * win + int(fade * SR) if len(alive) else len(x)
    x = x[:min(len(x), end, int(longest * SR))].copy()
    n = min(int(fade * SR), len(x) // 2)
    if n > 0:
        x[-n:] *= np.cos(np.linspace(0.0, np.pi / 2.0, n)) ** 2
    rise = min(int((LOUD_FADE_IN if mode == "loud" else FADE_IN) * SR), len(x))
    x[:rise] *= np.sin(np.linspace(0.0, np.pi / 2.0, rise)) ** 2
    x *= 10 ** (PEAK_DB / 20.0) / np.max(np.abs(x))
    return x, start / SR, point / SR


def main():
    root = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "."
    src_dir = os.path.join(root, "Assets", "_Art", "Import~", "sfx_intro")
    out_dir = os.path.join(root, "Assets", "_Game", "Resources", "Intro")
    os.makedirs(out_dir, exist_ok=True)
    missing = []
    with tempfile.TemporaryDirectory() as tmp:
        for name, (mode, at, longest, fade) in SOUNDS.items():
            src = os.path.join(src_dir, name + ".mp3")
            if not os.path.exists(src):
                missing.append(name)
                continue
            raw = os.path.join(tmp, name + ".wav")
            # aud's WAV writer takes 16-bit, not float, and only what the sound already is (mono, SR): mixed down
            # and resampled first. Its mono mix adds the two channels, so 12 dB down keeps even an MP3 overshoot in
            # both channels from clipping here (shape() brings the peak back up).
            sound = aud.Sound(src).rechannel(aud.CHANNELS_MONO).resample(SR, False).volume(.25)
            sound.write(raw, SR, aud.CHANNELS_MONO, aud.FORMAT_S16, aud.CONTAINER_WAV, aud.CODEC_PCM)
            x, cut, point = shape(read_wav16(raw), mode, at, longest, fade)
            write_wav16(os.path.join(out_dir, name + ".wav"), x)
            rms = db(np.sqrt(np.mean(x * x)))
            print(f"SFX {name:11s} {len(x) / SR:5.2f} s  from {cut:5.3f} s of the take  {mode} at {point:5.3f} s"
                  f" -> {at:5.3f} s  rms {rms:6.1f} dB")
    if missing:
        print("SFX missing takes:", ", ".join(missing))
        sys.exit(1)


main()
