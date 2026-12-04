"""The main menu's music (UI proposal 11.12), step 2 of 3: the four ElevenLabs takes cut and levelled. The menu plays
one of them at random each time it comes up and, when that one ends, another one, never the same twice running
(MenuMusic.cs).

  python -I Assets/_Art/Tools~/music_menu.py <project root>

Reads  Assets/_Art/Import~/music_menu/wav/MenuTheme_<n>.wav    (step 1, music_menu_decode.py, makes them from the MP3s)
Writes Assets/_Art/Import~/music_menu/out/MenuTheme_<n>.wav    (16-bit 48 kHz stereo, TPDF dither)

Step 3 makes the files the game loads, Assets/_Game/Resources/Music/MenuTheme_<n>.ogg (192 kb/s; their .meta files
stream them, Vorbis quality 0.8), with Blender:

  blender -b --factory-startup --python-exit-code 1 --python Assets/_Art/Tools~/audio_ogg.py --
      Assets/_Art/Import~/music_menu/out/MenuTheme_1.wav Assets/_Game/Resources/Music/MenuTheme_1.ogg  (and 2, 3, 4)

Per take:
- the digital silence at both ends goes (below SILENCE_DB; PAD of it is kept);
- a take that stops while it is still playing (its last 2 s no more than ABRUPT_LU under its body) fades out over its
  last FADE_OUT seconds; a take that comes to its own end keeps it. Every take starts and ends on a short ramp, so the
  first and last samples are zero;
- level: TARGET_LUFS integrated (BS.1770: K-weighting, 400 ms blocks, -70 LUFS absolute and -10 LU relative gates),
  unless that would put the true peak (4x oversampled) over PEAK_DBTP; then the peak decides and the script says so.
"""
import os
import sys

import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 48000
TAKES = (1, 2, 3, 4)
SILENCE_DB = -60.0
PAD = .05            # s of the silence kept at each end
EDGE = .03           # s: the ramp at both ends
ABRUPT_LU = 12.0     # the last 2 s at least this much under the body: the take has its own ending
FADE_OUT = 6.0       # s
TARGET_LUFS = -23.0
PEAK_DBTP = -1.0



def read(path):
    rate, data = wavfile.read(path)
    if rate != SR:
        raise ValueError(f"{path}: {rate} Hz, expected {SR}")
    if data.dtype.kind == "i":
        data = data.astype(np.float64) / 32768.0
    data = data.astype(np.float64)
    if data.ndim == 1:
        data = np.stack([data, data], axis=1)
    return data


def k_weight(x):
    b1 = [1.53512485958697, -2.69169618940638, 1.19839281085285]
    a1 = [1.0, -1.69065929318241, 0.73248077421585]
    b2 = [1.0, -2.0, 1.0]
    a2 = [1.0, -1.99004745483398, 0.99007225036621]
    return signal.lfilter(b2, a2, signal.lfilter(b1, a1, x, axis=0), axis=0)


def blocks(x, window, hop):
    """Loudness of each window (s) every hop (s): times of the windows' centres, LUFS."""
    xk = k_weight(x)
    n, h = int(window * SR), int(hop * SR)
    power = (xk ** 2).sum(axis=1)
    c = np.concatenate([[0.0], np.cumsum(power)])
    starts = np.arange(0, max(len(power) - n + 1, 1), h)
    ms = (c[np.minimum(starts + n, len(power))] - c[starts]) / n
    return starts / SR + window / 2, -0.691 + 10 * np.log10(np.maximum(ms, 1e-12))


def integrated(x):
    _, l = blocks(x, .4, .1)
    p = 10 ** ((l + .691) / 10)
    keep = l > -70
    rel = -0.691 + 10 * np.log10(p[keep].mean()) - 10
    keep &= l > rel
    return -0.691 + 10 * np.log10(p[keep].mean())


def true_peak_db(x):
    return 20 * np.log10(np.abs(signal.resample_poly(x, 4, 1, axis=0)).max() + 1e-12)


def trim(x):
    loud = np.abs(x).max(axis=1) > 10 ** (SILENCE_DB / 20)
    idx = np.flatnonzero(loud)
    pad = int(PAD * SR)
    a, b = max(idx[0] - pad, 0), min(idx[-1] + pad + 1, len(x))
    return x[a:b], a / SR, (len(x) - b) / SR


def ending(x):
    """The body's short-term loudness (median of 3 s windows away from the ends) against the last 2 s."""
    t, l = blocks(x, 3.0, .5)
    dur = len(x) / SR
    body = float(np.median(l[(t > 15) & (t < dur - 15)]))
    last = float(blocks(x[-2 * SR:], 2.0, 2.0)[1][0])
    return body, last


def ramp(x, seconds, at_end):
    n = min(int(seconds * SR), len(x))
    shape = np.sin(np.linspace(0, np.pi / 2, n)) ** 2
    if at_end:
        x[-n:] *= shape[::-1, None]
    else:
        x[:n] *= shape[:, None]


def write16(path, y, seed):
    rng = np.random.default_rng(seed)
    dither = (rng.random(y.shape) - rng.random(y.shape)) / 32768.0
    pcm = np.clip(np.round((y + dither) * 32767.0), -32768, 32767).astype("<i2")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    wavfile.write(path, SR, pcm)


def main():
    root = sys.argv[1] if len(sys.argv) > 1 else "."
    src = os.path.join(root, "Assets", "_Art", "Import~", "music_menu", "wav")
    out = os.path.join(root, "Assets", "_Art", "Import~", "music_menu", "out")
    for take in TAKES:
        x, cut_head, cut_tail = trim(read(os.path.join(src, f"MenuTheme_{take}.wav")))
        body, last = ending(x)
        abrupt = last > body - ABRUPT_LU
        if abrupt:
            ramp(x, FADE_OUT, True)
        ramp(x, EDGE, False)
        ramp(x, EDGE, True)
        lufs, tp = integrated(x), true_peak_db(x)
        gain_db = TARGET_LUFS - lufs
        limited = tp + gain_db > PEAK_DBTP
        if limited:
            gain_db = PEAK_DBTP - tp
        y = x * 10 ** (gain_db / 20)
        name = f"MenuTheme_{take}.wav"
        write16(os.path.join(out, name), y, 1998 + take)
        check = read(os.path.join(out, name))
        print(f"{name}: {len(y) / SR:6.1f} s (cut {cut_head:.2f} s / {cut_tail:.2f} s of silence)  "
              f"body {body:.1f}, last 2 s {last:.1f} LUFS -> {'faded over ' + str(FADE_OUT) + ' s' if abrupt else 'own ending'}  "
              f"gain {gain_db:+.2f} dB{' (peak-limited)' if limited else ''}  "
              f"now {integrated(check):.2f} LUFS, true peak {true_peak_db(check):.2f} dBTP")


main()
