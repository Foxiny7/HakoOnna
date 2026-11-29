"""Two shrieks derived from the game's own HiderShriek.wav (2026-11-28).

ElevenLabs refused the prompts for Seal_Scream and Hunt_Knockback (audio brief 8.2), so both are made here from
the shriek the game already has, which also keeps them the same girl's voice.

  python -I sfx_derive.py <project root>

Reads  Assets/_Game/Resources/Foley/HiderShriek.wav  (never written to)
Writes Assets/_Art/Import~/sfx_b2/derived/Seal_Scream.wav, Hunt_Knockback.wav  (WAV 48 kHz 16-bit mono)
The noise in both comes from a fixed seed, so a rerun gives the same files.
"""
import os
import sys

import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 48000
ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
SRC = os.path.join(ROOT, "Assets", "_Game", "Resources", "Foley", "HiderShriek.wav")
OUT = os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_b2", "derived")
RNG = np.random.default_rng(20261128)


def load(path):
    sr, x = wavfile.read(path)
    x = x.astype(np.float64) / 32768.0
    if x.ndim > 1:
        x = x.mean(axis=1)
    if sr != SR:
        x = signal.resample_poly(x, SR, sr)
    return x


def db(v):
    return 10.0 ** (v / 20.0)


def rms_db(x):
    return 20.0 * np.log10(np.sqrt(np.mean(x * x)) + 1e-12)


def stretch(x, factor, n=2048, hop=512):
    """Phase vocoder: `factor` times longer at the same pitch."""
    _f, _t, D = signal.stft(x, SR, window="hann", nperseg=n, noverlap=n - hop)
    steps = np.arange(0.0, D.shape[1] - 1, 1.0 / factor)
    adv = np.linspace(0.0, np.pi * hop, D.shape[0])
    acc = np.angle(D[:, 0])
    Y = np.zeros((D.shape[0], len(steps)), dtype=complex)
    for i, s in enumerate(steps):
        k = int(s)
        a = s - k
        c0, c1 = D[:, k], D[:, k + 1]
        Y[:, i] = ((1.0 - a) * np.abs(c0) + a * np.abs(c1)) * np.exp(1j * acc)
        d = np.angle(c1) - np.angle(c0) - adv
        d -= 2.0 * np.pi * np.round(d / (2.0 * np.pi))
        acc = acc + adv + d
    _t, y = signal.istft(Y, SR, window="hann", nperseg=n, noverlap=n - hop)
    return y


def pitch(x, semis):
    """Same length, `semis` semitones higher (negative: lower)."""
    f = 2.0 ** (semis / 12.0)
    return signal.resample(stretch(x, f), len(x))


def varispeed(x, speed):
    """Tape-style playback at a changing speed (one value per output sample): pitch and pace move together."""
    up = signal.resample_poly(x, 4, 1)
    pos = np.concatenate(([0.0], np.cumsum(speed[:-1]))) * 4.0
    pos = pos[pos < len(up) - 1]
    return np.interp(pos, np.arange(len(up)), up)


def filt(x, kind, freq, order=2):
    return signal.sosfilt(signal.butter(order, freq, kind, fs=SR, output="sos"), x)


def peak(x, f, q, gain_db):
    """Adds a resonance: the band-passed signal mixed back in."""
    b, a = signal.iirpeak(f, q, fs=SR)
    return x + (db(gain_db) - 1.0) * signal.lfilter(b, a, x)


def level(x, amount, window=0.08):
    """Evens out the loudness: amount 0 leaves it alone, 1 flattens it (never lifts the quiet tail by over 12 dB)."""
    n = int(window * SR)
    env = np.sqrt(signal.fftconvolve(x * x, np.ones(n) / n, mode="same") + 1e-12)
    ref = np.sqrt(np.mean(x * x))
    return x * np.minimum((ref / env) ** amount, db(12.0))


def fade(x, t_in, t_out):
    y = x.copy()
    n = int(t_in * SR)
    if n > 1:
        y[:n] *= np.linspace(0.0, 1.0, n)
    n = int(t_out * SR)
    if n > 1:
        y[-n:] *= np.linspace(1.0, 0.0, n) ** 2
    return y


def place(total, parts):
    """Mixes (start seconds, samples, gain) onto a buffer `total` seconds long."""
    y = np.zeros(int(total * SR))
    for t0, x, g in parts:
        i = int(t0 * SR)
        n = min(len(x), len(y) - i)
        y[i:i + n] += x[:n] * g
    return y


def finish(x, target_rms_db, ceil_db=-1.0):
    """Level to a loudness, then a soft ceiling so no sample goes over `ceil_db`."""
    x = x * db(target_rms_db - rms_db(x))
    c = db(ceil_db)
    return np.tanh(x / c) * c if np.max(np.abs(x)) > c else x


def save(name, x):
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, name)
    wavfile.write(path, SR, np.round(np.clip(x, -1.0, 1.0) * 32767.0).astype(np.int16))
    return path


def box_ir(seconds=0.14):
    """A closed wooden chest: a few reflections a couple of milliseconds apart, then a short dull ring."""
    n = int(seconds * SR)
    t = np.arange(n) / SR
    ir = RNG.standard_normal(n) * np.exp(-t / 0.028)
    ir = filt(filt(ir, "lowpass", 1700.0), "highpass", 140.0)
    ir *= 0.5 / (np.max(np.abs(ir)) + 1e-9)
    ir[0] += 1.0
    for ms, g in ((1.3, 0.62), (2.4, -0.48), (3.3, 0.40), (4.9, -0.31), (6.8, 0.24), (9.1, -0.17)):
        ir[int(ms * 1e-3 * SR)] += g
    return ir


def seal_scream(src):
    """4 s. Raging inside the sealed chest: two surges of the scream, slowed and layered, then heard through wood."""
    first = stretch(src, 1.45)                                   # 2.9 s
    second = stretch(pitch(src, -2.0), 1.15)                     # 2.3 s, a little lower: the second breath
    mix = place(4.2, [(0.0, fade(first, 0.004, 0.9), 1.0), (1.85, fade(second, 0.25, 0.9), 0.95)])
    low = filt(pitch(mix, -12.0), "lowpass", 900.0, 4)           # an octave down: the chest's own boom
    mix = mix + 0.35 * low
    t = np.arange(len(mix)) / SR
    wob = filt(RNG.standard_normal(len(mix)), "lowpass", 9.0)    # uneven shake, not a steady tremolo
    mix *= 1.0 + 0.22 * wob / (np.max(np.abs(wob)) + 1e-9) + 0.06 * np.sin(2.0 * np.pi * 13.0 * t)
    mix = np.tanh(2.2 * mix / np.max(np.abs(mix)))               # torn
    wet = signal.fftconvolve(mix, box_ir())[:len(mix)]
    y = 0.35 * mix + 0.65 * wet
    y = filt(filt(filt(y, "lowpass", 2300.0), "lowpass", 3400.0), "highpass", 110.0)   # the lid is shut
    y = level(y, 0.5)                                            # the rage does not let up between the surges
    for f, q, g in ((205.0, 5.0, 8.0), (430.0, 7.0, 6.0), (770.0, 8.0, 4.0)):
        y = peak(y, f, q, g)
    y = fade(y[:int(4.0 * SR)], 0.004, 0.45)
    return finish(y, -19.0)


def sizzle(seconds):
    """Paper talisman searing her: bright hiss that spits and dies away."""
    n = int(seconds * SR)
    t = np.arange(n) / SR
    hiss = filt(filt(RNG.standard_normal(n), "highpass", 2800.0, 4), "lowpass", 14000.0, 4)
    flutter = filt(RNG.standard_normal(n), "lowpass", 45.0)
    flutter = 0.6 + 0.4 * flutter / (np.max(np.abs(flutter)) + 1e-9)
    spits = (RNG.random(n) < (220.0 * np.exp(-t / 0.45) + 10.0) / SR).astype(float) * RNG.uniform(0.4, 1.0, n)
    spits = signal.fftconvolve(spits, np.exp(-np.arange(int(0.004 * SR)) / (0.0010 * SR)))[:n]
    crackle = filt(RNG.standard_normal(n), "highpass", 2500.0) * spits
    env = (1.0 - np.exp(-t / 0.004)) * (0.6 * np.exp(-t / 0.5) + 0.4 * np.exp(-t / 1.3))
    return (hiss * flutter + 3.2 * crackle) * env


def air(x, amount):
    """Puts back the top the source does not have: harmonics made from its upper band, added above 4 kHz."""
    hi = filt(x, "highpass", 1800.0)
    made = filt(np.abs(hi) * hi + 0.5 * hi * hi * np.sign(hi), "highpass", 4000.0, 4)
    return x + amount * made * (np.max(np.abs(x)) / (np.max(np.abs(made)) + 1e-9))


def hunt_knockback(src):
    """2 s. The talisman hits her mid-hunt, right in front of the player: a crack, a piercing yelp that jumps up
    and stays high, the paper searing loud and close. Kept bright and dry (2026-11-28: the first version dropped
    in pitch and went muffled as she flew back, and the user found it dull and heavy)."""
    part = src[:int(1.45 * SR)]
    n = int(1.2 * SR)
    t = np.arange(n) / SR
    semis = 4.0 + 3.0 * np.exp(-t / 0.07) - 1.0 * np.clip(t / 1.1, 0.0, 1.0)          # jerked up, stays high
    semis += 0.45 * np.sin(2.0 * np.pi * 31.0 * t) * np.clip(t / 0.15, 0.0, 1.0)     # a pained shake in the voice
    yelp = varispeed(part, 2.0 ** (semis / 12.0))
    t = np.arange(len(yelp)) / SR
    yelp *= np.where(t < 0.50, 1.0, np.exp(-(t - 0.50) / 0.22))
    yelp = air(yelp, 0.5)
    yelp = yelp + 0.8 * filt(yelp, "highpass", 3000.0)                                # presence
    yelp /= np.max(np.abs(yelp))
    # the hit itself: a dry snap of paper and a short whip of air
    m = int(0.06 * SR)
    tc = np.arange(m) / SR
    crack = filt(RNG.standard_normal(m), "highpass", 1800.0) * np.exp(-tc / 0.007)
    crack /= np.max(np.abs(crack))
    m = int(0.22 * SR)
    tw = np.arange(m) / SR
    whip = filt(filt(RNG.standard_normal(m), "highpass", 1500.0, 4), "lowpass", 7000.0, 4)
    whip *= np.sin(np.pi * tw / tw[-1]) ** 2
    whip /= np.max(np.abs(whip))
    # a little of the room, bright and short, so it sits in the house instead of in the player's head
    ir_n = int(0.35 * SR)
    ir = RNG.standard_normal(ir_n) * np.exp(-np.arange(ir_n) / (0.075 * SR))
    room = filt(filt(signal.fftconvolve(yelp + 0.6 * np.pad(crack, (0, len(yelp) - len(crack))), ir),
                     "highpass", 500.0), "lowpass", 9000.0)
    room /= np.max(np.abs(room)) + 1e-9
    s = sizzle(1.95)
    k = int(0.3 * SR)
    s *= db(rms_db(yelp[:k]) - 6.0 - rms_db(s[:k]))                                   # the hiss sits 6 dB under the yelp
    y = place(2.0, [(0.0, yelp, 1.0), (0.0, crack, 0.9), (0.01, whip, 0.22), (0.018, room, 0.16), (0.0, s, 1.0)])
    y = filt(y, "highpass", 280.0)
    y = fade(y, 0.0, 0.30)
    return finish(y, -17.0)


def report(name, x):
    lead = np.argmax(np.abs(x) > db(-40.0)) / SR * 1000.0
    S = np.abs(np.fft.rfft(x))
    f = np.fft.rfftfreq(len(x), 1.0 / SR)
    hop = int(0.1 * SR)
    env = " ".join("%.0f" % rms_db(x[i:i + hop]) for i in range(0, len(x) - hop + 1, hop))
    print("%s: %.2f s, peak %.1f dBFS, rms %.1f dBFS, lead silence %.1f ms, centroid %.0f Hz"
          % (name, len(x) / SR, 20.0 * np.log10(np.max(np.abs(x))), rms_db(x), lead, (f * S).sum() / S.sum()))
    print("  level per 0.1 s (dBFS): " + env)


def main():
    src = load(SRC)
    report("HiderShriek (source)", src)
    for name, fn in (("Seal_Scream.wav", seal_scream), ("Hunt_Knockback.wav", hunt_knockback)):
        y = fn(src)
        save(name, y)
        report(name, y)


if __name__ == "__main__":
    main()
