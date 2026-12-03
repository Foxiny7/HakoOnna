"""The final hunt's screams (rework 2.2, user 2026-12-02): when the incinerator is lit she screams once, very
loud and furious, as she comes out, and screams again from time to time for as long as the fire burns.

ElevenLabs refuses prompts for a little girl screaming (audio brief 8.2), so, like Seal_Scream and
Hunt_Knockback, these are made from the game's own HiderShriek.wav and stay the same girl's voice.

  python -I sfx_final_hunt.py <project root>

Reads  Assets/_Game/Resources/Foley/HiderShriek.wav  (never written to)
Writes Assets/_Art/Import~/sfx_final_hunt/FinalHunt_Rage.wav, FinalHunt_Cry_A.wav, _B.wav, _C.wav
       (WAV 48 kHz 16-bit mono). The noise comes from a fixed seed, so a rerun gives the same files.
"""
import os
import sys

import numpy as np
from scipy import signal

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sfx_derive as d  # noqa: E402  (the shared helpers: stretch, pitch, varispeed, filt, level, fade, place, finish)

SR = d.SR
ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
OUT = os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_final_hunt")
RNG = np.random.default_rng(20261202)


def house_ir(seconds, decay, low, high):
    """An empty wooden house: a short dense tail, darker the longer it rings."""
    n = int(seconds * SR)
    t = np.arange(n) / SR
    ir = RNG.standard_normal(n) * np.exp(-t / decay)
    ir = d.filt(d.filt(ir, "lowpass", high), "highpass", low)
    # the first reflections off walls a few metres away
    for ms, g in ((11.0, 0.5), (19.0, -0.42), (31.0, 0.33), (47.0, -0.25), (68.0, 0.18)):
        ir[int(ms * 1e-3 * SR)] += g * 6.0
    return ir / (np.max(np.abs(ir)) + 1e-9)


def torn(x, drive):
    """A voice pushed past what it can give: clipped hard, with the rasp that brings."""
    x = x / (np.max(np.abs(x)) + 1e-9)
    y = np.tanh(drive * x)
    rasp = d.filt(RNG.standard_normal(len(x)), "lowpass", 70.0)
    rasp = 1.0 + 0.3 * rasp / (np.max(np.abs(rasp)) + 1e-9)
    return y * rasp


def growl(x, semis, cutoff):
    """The same scream far lower, kept to its body: the anger under the shriek."""
    return d.filt(d.pitch(x, semis), "lowpass", cutoff, 4)


def rage(src):
    """3.8 s. A beat of it shut in the container, then she is out and the whole house hears it: one long scream that
    climbs, tears and does not let up, with a second surge on top before it dies in the rooms."""
    # shut in: the first quarter second through the chest's wood, swelling
    inside = d.stretch(src[:int(0.5 * SR)], 1.2)[:int(0.32 * SR)]
    inside = signal.fftconvolve(inside, d.box_ir())[:len(inside)]
    inside = d.filt(inside, "lowpass", 1800.0, 4)
    inside *= np.linspace(0.15, 1.0, len(inside)) ** 2

    # out: the scream slowed to twice its length, climbing a little as it goes
    long = d.stretch(src, 1.75)                                           # 3.5 s
    t = np.arange(len(long)) / SR
    climb = 2.0 ** ((-1.5 + 2.5 * np.clip(t / 2.4, 0.0, 1.0) - 3.0 * np.clip((t - 2.8) / 0.7, 0.0, 1.0)) / 12.0)
    main = d.varispeed(long, climb)
    surge = d.fade(d.stretch(d.pitch(src, 2.0), 1.1), 0.12, 0.7)          # the second breath, higher
    body = growl(main, -12.0, 1100.0)
    mix = d.place(3.6, [(0.0, d.fade(main, 0.003, 0.5), 1.0), (1.35, surge, 0.7), (0.0, d.fade(body, 0.02, 0.5), 0.55)])
    mix = torn(mix, 3.2)
    mix = d.air(mix, 0.55)
    mix = d.level(mix, 0.65)                                              # it does not sag between the surges
    mix = mix + 0.5 * d.filt(mix, "highpass", 2600.0)                     # piercing
    mix /= np.max(np.abs(mix)) + 1e-9

    wet = signal.fftconvolve(mix, house_ir(1.6, 0.42, 180.0, 5200.0))
    wet /= np.max(np.abs(wet)) + 1e-9
    total = 3.9
    y = d.place(total + 1.2, [(0.0, inside, 0.55), (0.26, mix, 1.0), (0.275, wet, 0.42)])
    y = d.filt(y, "highpass", 90.0)
    y = d.fade(y[:int((total + 0.9) * SR)], 0.004, 0.9)
    return d.finish(y, -13.5)


def cry(src, start, length, semis_from, semis_to, slow, drive, low_mix, tail):
    """A shorter furious scream from one stretch of the source: its own pitch curve, tear and tail."""
    part = src[int(start * SR):int((start + length) * SR)]
    part = d.stretch(part, slow)
    t = np.arange(len(part)) / len(part)
    part = d.varispeed(part, 2.0 ** ((semis_from + (semis_to - semis_from) * t) / 12.0))
    part = d.fade(part, 0.003, 0.25)
    mix = part + low_mix * d.fade(growl(part, -12.0, 1000.0), 0.01, 0.25)
    mix = torn(mix, drive)
    mix = d.air(mix, 0.5)
    mix = mix + 0.4 * d.filt(mix, "highpass", 2600.0)
    mix /= np.max(np.abs(mix)) + 1e-9
    wet = signal.fftconvolve(mix, house_ir(tail * 2.2, tail, 220.0, 5600.0))
    wet /= np.max(np.abs(wet)) + 1e-9
    y = d.place(len(mix) / SR + tail * 2.0, [(0.0, mix, 1.0), (0.012, wet, 0.34)])
    y = d.filt(y, "highpass", 110.0)
    return d.finish(d.fade(y, 0.003, tail * 1.4), -16.0)


def save(name, x):
    os.makedirs(OUT, exist_ok=True)
    from scipy.io import wavfile
    path = os.path.join(OUT, name)
    wavfile.write(path, SR, np.round(np.clip(x, -1.0, 1.0) * 32767.0).astype(np.int16))
    return path


def main():
    src = d.load(d.SRC)
    made = (
        ("FinalHunt_Rage.wav", rage(src)),
        # A: the top of the shriek, pushed up as it goes: a snarl that breaks into a scream
        ("FinalHunt_Cry_A.wav", cry(src, 0.05, 1.1, -1.0, 3.0, 1.25, 3.0, 0.4, 0.30)),
        # B: lower and longer, falling: hoarse
        ("FinalHunt_Cry_B.wav", cry(src, 0.35, 1.3, 1.0, -4.0, 1.45, 3.6, 0.6, 0.36)),
        # C: short and high, two quick breaths apart from A
        ("FinalHunt_Cry_C.wav", cry(src, 0.0, 0.8, 3.0, 5.0, 1.1, 2.6, 0.3, 0.26)),
    )
    for name, y in made:
        save(name, y)
        d.report(name, y)


if __name__ == "__main__":
    main()
