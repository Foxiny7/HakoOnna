"""The weapons' sounds (user 2026-12-03: "猎枪和近战要有音效"), step 2 of 2: from the takes picked in the ElevenLabs flow
"武器音效（猎枪、柴刀、镰刀、木刀）" (which take and why: Import~/sfx_weapon/nodes.json) to the files the game loads.
Run sfx_weapon_decode.py (in Blender) first.

  python -I sfx_weapon.py <project root>

  python -I sfx_weapon.py <project root> --install     (also copies them into Assets/_Game/Resources/Foley/)

Reads  Assets/_Art/Import~/sfx_weapon/wav/<Name>_<n>.wav         (never written to)
Writes Assets/_Art/Import~/sfx_weapon/out/Weapon_<Name>.wav      (WAV 48 kHz 16-bit mono, like the other Foley)
       Assets/_Art/Import~/sfx_weapon/Weapon_Preview.wav          (all of them in order, 0.6 s apart, to listen through)

Every file starts within 10 ms of its first sound (audio brief 0). The game (NetworkPlayer.WeaponSounds.cs) plays each
one so that its moment lands where the hands' animation has it (ExplorerHands: a blade's chop, the barrels coming
down and up, a shell going home): the moment's place in the file is printed at the end, and is the `at` number of
that sound in WeaponSounds.cs. Change a cut here and that number goes with it.
"""
import os
import shutil
import sys

import numpy as np
from scipy.io import wavfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sfx_derive as d  # noqa: E402  (the shared helpers: pitch, filt, fade, place, report)

SR = d.SR
ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
TAKES = os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_weapon", "wav")
FOLEY = os.path.join(ROOT, "Assets", "_Game", "Resources", "Foley")
OUT = os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_weapon", "out")
LEAD = .006   # silence before the first sound


def take(name, n):
    return d.load(os.path.join(TAKES, "%s_%d.wav" % (name, n)))


def envelope(x, ms=5.0):
    w = int(ms / 1000 * SR)
    c = np.concatenate([[0.0], np.cumsum(x * x)])
    return np.sqrt(np.maximum(c[w:] - c[:-w], 0.0) / w)


def front(x, at_db=-6.0, start=0, end=None):
    """The first 5 ms (from sample `start` to `end`) that come within `at_db` of the loudest 5 ms there: a hit."""
    e = envelope(x)[start:end]
    return start + int(np.argmax(e >= e.max() * d.db(at_db)))


def loudest(x, start=0, end=None):
    e = envelope(x)[start:end]
    return start + int(np.argmax(e))


def onset(x, at_db=-30.0):
    e = envelope(x)
    return int(np.argmax(e >= e.max() * d.db(at_db)))


def cut(x, start, seconds, t_out):
    """`seconds` from sample `start` (silence first if `start` is negative), faded in over 2 ms and out. A take that
    ends before that is closed over its own last 10 ms and padded, so the fade does not eat its last sound."""
    if start < 0:
        x, start = np.concatenate([np.zeros(-start), x]), 0
    n = int(seconds * SR)
    y = x[start:start + n]
    if len(y) < n:
        y = np.concatenate([d.fade(y, 0.0, .01), np.zeros(n - len(y))])
        return d.fade(y, .002, 0.0)
    return d.fade(y, .002, min(t_out, len(y) / SR / 2))


def peak_to(x, peak_db=-1.0):
    return x * d.db(peak_db) / (np.max(np.abs(x)) + 1e-12)


def body(x, semis, cutoff, gain):
    """Weight a light take lacks: itself lower, kept to its bottom."""
    return x + gain * d.filt(d.pitch(x, semis), "lowpass", cutoff, 4)


def from_onset(x, seconds, t_out, at=None):
    """Cut from just before the first sound; returns the cut and where `at` (a sample of x) lands in it, in seconds."""
    start = onset(x) - int(LEAD * SR)
    y = cut(x, start, seconds, t_out)
    return y, (None if at is None else (at - start) / SR)


# ------------------------------------------------------------------ the blades (ExplorerHands: chop at .40 / .39 / .58 s)

def nata():
    """Take 3: one heavy swell, the blade's ring on top (9 dB at 2.9 kHz). An octave and a bit lower under it, so the
    machete is the heavier of the two blades. The moment is the loudest instant of the swish."""
    x = take("Nata_Swing", 3)
    x = body(x, -7.0, 900.0, .35)
    y, at = from_onset(x, .55, .2, loudest(x))
    return peak_to(y), at


def kama():
    """Take 3: the brightest and thinnest (centre 1.4 kHz), one quick swell."""
    x = take("Kama_Swing", 3)
    y, at = from_onset(x, .45, .15, loudest(x))
    return peak_to(y), at


def bokken():
    """Take 8 of the second prompt: one round wooden whoom (a thick stick sings at a few hundred hertz; every take of
    both prompts did, the first ones at 140 Hz, too low for small speakers). A little of the machete's air on top,
    high-passed, so it is still a swing and not only a tone."""
    x = take("Bokken_Swing", 8)
    air = take("Nata_Swing", 2)
    air = d.filt(air, "highpass", 900.0, 2)
    shift = loudest(x) - loudest(air)
    if shift > 0:
        air = np.concatenate([np.zeros(shift), air])[:len(x)]
    else:
        air = air[-shift:]
    air = np.pad(air, (0, max(0, len(x) - len(air))))[:len(x)]
    x = x / (np.max(np.abs(x)) + 1e-12) + .22 * air / (np.max(np.abs(air)) + 1e-12)
    y, at = from_onset(x, .5, .2, loudest(x))
    return peak_to(y), at


# ------------------------------------------------------------------ the shotgun

def shot():
    """Take 4 (the most low end, a tight room that is gone by 0.65 s) with the first 0.15 s of take 3 on top for the
    crack. The moment is the file's start: the shot is heard the frame the swing comes back (SwungRpc)."""
    boom = take("Shotgun_Fire", 4)
    crack = take("Shotgun_Fire", 3)
    boom = boom[onset(boom) - int(LEAD * SR):]
    crack = cut(crack, onset(crack) - int(LEAD * SR), .15, .08)
    boom = boom / (np.max(np.abs(boom)) + 1e-12)
    crack = crack / (np.max(np.abs(crack)) + 1e-12)
    y = boom.copy()
    y[:len(crack)] += .6 * crack
    y = d.filt(y, "highpass", 35.0)
    y = d.fade(y[:int(1.0 * SR)], .002, .3)
    return peak_to(y), LEAD


def empty():
    """Take 2: one dry click (its second, at 0.48 s, is cut off)."""
    x = take("Shotgun_Empty", 2)
    hit = front(x, -6.0, 0, int(.4 * SR))
    y, at = from_onset(x[:int(.4 * SR)], .2, .08, hit)
    return peak_to(y), at


def open_():
    """Take 3, its two sounds moved to the animation (ExplorerHands.GunTick): the lever's click at 0.10 s and the
    barrels stopping at 0.32 s, 0.22 s apart (the take has 0.46). The moment is the click."""
    x = take("Shotgun_Open", 3)
    latch = front(x, -6.0, 0, int(.35 * SR))
    stop = front(x, -6.0, int(.45 * SR))
    a = cut(x, latch - int(.02 * SR), .2, .08)
    b = cut(x, stop - int(.02 * SR), .25, .12)
    y = d.place(.5, [(LEAD, a, 1.0), (LEAD + .22, b, 1.0)])
    return peak_to(d.fade(y, 0.0, .1)), LEAD + .02


def shell():
    """Take 2: the shell's slide, then it goes home 0.21 s later. The moment is it going home."""
    x = take("Shotgun_ShellIn", 2)
    home = front(x, -6.0, int(.35 * SR))
    y, at = from_onset(x, .36, .08, home)
    return peak_to(y), at


def close():
    """Take 3: one solid snap with some body (centre 2.6 kHz, the lowest of the four), gone by 0.24 s."""
    x = take("Shotgun_Close", 3)
    y, at = from_onset(x, .3, .1, front(x))
    return peak_to(y), at


def write(name, made):
    x, at = made
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, np.round(np.clip(x, -1.0, 1.0) * 32767.0).astype(np.int16))
    d.report(name, x)
    return name, x, at


def main():
    made = [write("Weapon_Nata", nata()), write("Weapon_Kama", kama()), write("Weapon_Bokken", bokken()),
            write("Weapon_Shot", shot()), write("Weapon_Empty", empty()), write("Weapon_Open", open_()),
            write("Weapon_Shell", shell()), write("Weapon_Close", close())]
    gap = np.zeros(int(.6 * SR))
    preview = np.concatenate([part for _, x, _ in made for part in (x, gap)])
    wavfile.write(os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_weapon", "Weapon_Preview.wav"), SR,
                  np.round(np.clip(preview, -1.0, 1.0) * 32767.0).astype(np.int16))
    print("preview %.1f s: %s" % (len(preview) / SR, ", ".join(name[7:] for name, _, _ in made)))
    for name, x, at in made:
        print("%-14s %.2f s long, moment at %.3f s" % (name, len(x) / SR, at))
    if "--install" in sys.argv:
        for name, _, _ in made:
            shutil.copyfile(os.path.join(OUT, name + ".wav"), os.path.join(FOLEY, name + ".wav"))
        print("installed in " + FOLEY)


main()
