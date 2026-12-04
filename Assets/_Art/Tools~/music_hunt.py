"""Her hunt's music (HuntMusic.cs): the picked ElevenLabs take, made to sit under her own sounds.

  python -I Assets/_Art/Tools~/music_hunt.py <project root> [take number]

Reads  Assets/_Art/Import~/music_hunt/wav/HuntChase_<n>.wav   (Tools~/audio_wav.py makes them from the MP3s)
Writes Assets/_Art/Import~/music_hunt/out/HuntChase.wav       (16-bit 48 kHz stereo, TPDF dither)

The game's file, Assets/_Game/Resources/Music/HuntChase.ogg (192 kb/s; its .meta keeps it compressed in memory and
loaded before it is needed, so the opening hit is not late), comes from that with Tools~/audio_ogg.py.

Take 1 (2026-12-03) was picked from the four by analysis, not by ear: it opens at full force on the first beat, drives
without a break and ends on one heavy hit that rings out (take 2 drops out at 13.5 s, take 3 is silent for 4 s after its
opening hit, take 4 starts soft); and it has the least in the band of her cries and screams (6 % of its power at
1-4 kHz, where 75-90 % of theirs is). What is done to it:
- the silence after the last ring-out goes (below SILENCE_DB; PAD of it is kept); short ramps at both ends;
- a broad dip of DIP_DB around DIP_HZ (her voice's peak band, Foley/Hunt_*, FinalHunt_*, HiderShriek), so that
  what is left there of the music does not sit on top of her;
- TARGET_LUFS integrated, true peak at most PEAK_DBTP. How loud it plays is HuntMusic.Level on top of that.
"""
import os
import sys

import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 48000
DEFAULT_TAKE = 1
SILENCE_DB = -60.0
PAD = .05
EDGE_IN = .005       # s: the opening hit starts on the first beat
EDGE_OUT = .05
DIP_HZ, DIP_Q, DIP_DB = 2200.0, .9, -5.0
TARGET_LUFS = -20.0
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


def integrated(x):
    xk = k_weight(x)
    n, h = int(.4 * SR), int(.1 * SR)
    power = (xk ** 2).sum(axis=1)
    c = np.concatenate([[0.0], np.cumsum(power)])
    starts = np.arange(0, len(power) - n + 1, h)
    l = -0.691 + 10 * np.log10(np.maximum((c[starts + n] - c[starts]) / n, 1e-12))
    p = 10 ** ((l + .691) / 10)
    keep = l > -70
    rel = -0.691 + 10 * np.log10(p[keep].mean()) - 10
    keep &= l > rel
    return -0.691 + 10 * np.log10(p[keep].mean())


def true_peak_db(x):
    return 20 * np.log10(np.abs(signal.resample_poly(x, 4, 1, axis=0)).max() + 1e-12)


def peaking(f0, q, gain_db):
    """RBJ audio EQ cookbook peaking filter, as second-order sections."""
    a = 10 ** (gain_db / 40)
    w0 = 2 * np.pi * f0 / SR
    alpha = np.sin(w0) / (2 * q)
    b = np.array([1 + alpha * a, -2 * np.cos(w0), 1 - alpha * a])
    d = np.array([1 + alpha / a, -2 * np.cos(w0), 1 - alpha / a])
    return np.concatenate([b / d[0], d / d[0]])[None, :]


def ramp(x, seconds, at_end):
    n = min(int(seconds * SR), len(x))
    shape = np.sin(np.linspace(0, np.pi / 2, n)) ** 2
    if at_end:
        x[-n:] *= shape[::-1, None]
    else:
        x[:n] *= shape[:, None]


def band_share(x, lo, hi):
    f, p = signal.welch(x.mean(axis=1), SR, nperseg=8192)
    return 100 * p[(f >= lo) & (f < hi)].sum() / p.sum()


def write16(path, y, seed):
    rng = np.random.default_rng(seed)
    dither = (rng.random(y.shape) - rng.random(y.shape)) / 32768.0
    pcm = np.clip(np.round((y + dither) * 32767.0), -32768, 32767).astype("<i2")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    wavfile.write(path, SR, pcm)


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    root = args[0] if args else "."
    take = int(args[1]) if len(args) > 1 else DEFAULT_TAKE
    base = os.path.join(root, "Assets", "_Art", "Import~", "music_hunt")
    x = read(os.path.join(base, "wav", f"HuntChase_{take}.wav"))
    loud = np.flatnonzero(np.abs(x).max(axis=1) > 10 ** (SILENCE_DB / 20))
    a, b = max(loud[0] - int(PAD * SR), 0), min(loud[-1] + int(PAD * SR) + 1, len(x))
    print(f"take {take}: {len(x) / SR:.2f} s, kept {a / SR:.3f} .. {b / SR:.3f} s; "
          f"1-4 kHz {band_share(x, 1000, 4000):.1f} % of its power before the dip")
    x = signal.sosfilt(peaking(DIP_HZ, DIP_Q, DIP_DB), x[a:b], axis=0)
    ramp(x, EDGE_IN, False)
    ramp(x, EDGE_OUT, True)
    lufs, tp = integrated(x), true_peak_db(x)
    gain_db = min(TARGET_LUFS - lufs, PEAK_DBTP - tp)
    y = x * 10 ** (gain_db / 20)
    out = os.path.join(base, "out", "HuntChase.wav")
    write16(out, y, 2026)
    check = read(out)
    print(f"{out}: {len(check) / SR:.2f} s, gain {gain_db:+.2f} dB, now {integrated(check):.2f} LUFS, "
          f"true peak {true_peak_db(check):.2f} dBTP, 1-4 kHz {band_share(check, 1000, 4000):.1f} % of its power")


main()
