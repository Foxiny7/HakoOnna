"""The doors, the padlocks and things dropped on the floor (user 2026-12-03: "做"), step 2 of 2: from the ElevenLabs
takes to the files the game loads. Run sfx_items_decode.py in Blender with the folder sfx_doors first.

  python -I sfx_doors.py <project root>

  python -I sfx_doors.py <project root> --install     (also copies them into Assets/_Game/Resources/Foley/)

Reads  Assets/_Art/Import~/sfx_doors/wav/<Name>_<n>.wav     (never written to)
Writes Assets/_Art/Import~/sfx_doors/out/<Name>.wav         (WAV 48 kHz 16-bit mono, like the other Foley)
       Assets/_Art/Import~/sfx_doors/Doors_Preview.wav      (all of them in order, 0.6 s apart, to listen through)
       Assets/_Art/Import~/sfx_doors/picks.json             (which take each file is cut from, and where)

The takes come from two flows (audio brief 12): the doors, padlocks and the glass and gun drops were made for this round
(https://elevenlabs.io/app/flows/mOlldAkuXJDHw1PbKTJq); the other drops are the brief's 7 and 8.1 takes, one item
standing for every item of its kind (Drop_<kind>_<floor>, the kinds in NetworkPlayer.DropSounds.cs).

Doors (brief 6): the game plays the sound the moment a door starts to move, and its animation lasts 0.42-1.4 s, so the
stop (opening) or the knock (closing) is placed where the animation ends: the slide before it is cut short, or, where a
take's slide is shorter, stretched (phase vocoder, same pitch). The rest start on their first hit, within 10 ms.

Loudness: the loudest 0.4 s, K-weighted as LUFS measures it, is set to the brief's level (doors -20, the storehouse
door -18; drops -18 heavy, -21 middling, -26 paper and keys) with a -1 dBFS peak ceiling, a sharp hit held down by
up to 6 dB to get there (the short ticks on tatami still come out quieter); the game plays them all at about the same
volume. Every take is high-passed at 30 Hz first (the takes carry a little rumble below hearing).
"""
import json
import os
import shutil
import sys

import numpy as np
from scipy import signal
from scipy.ndimage import minimum_filter1d
from scipy.io import wavfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sfx_derive as d  # noqa: E402  (the shared helpers: stretch, filt, fade, report)

SR = d.SR
ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
HERE = os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_doors")
TAKES = os.path.join(HERE, "wav")
OUT = os.path.join(HERE, "out")
FOLEY = os.path.join(ROOT, "Assets", "_Game", "Resources", "Foley")
LEAD = .006   # silence before the first sound

# ------------------------------------------------------------------ the doors (brief 6; DoorVisual's animation lengths)
# file: (take, its stop / knock near this second, where it goes in the file, seconds of decay kept after it, why)
DOORS = {
    "DoorOpen_Fusuma": ("DoorOpen_Fusuma_2", 1.06, .50, .50, "one clean stop, the paper's hollow slide the lowest"),
    "DoorClose_Fusuma": ("DoorClose_Fusuma_1", .92, .42, .45, "the slide closest in length to the animation"),
    "DoorOpen_Shoji": ("DoorOpen_Shoji_2", .91, .50, .45, "a single light tick, the slide closest in length"),
    "DoorClose_Shoji": ("DoorClose_Shoji_1", .78, .42, .45, "the one clean clack, the brightest (4.4 kHz)"),
    "DoorOpen_Itado": ("DoorOpen_Itado_2", 1.30, .70, .45, "the lowest grind (1.3 kHz), one dull bump"),
    "DoorClose_Itado": ("DoorClose_Itado_3", 1.23, .60, .42, "a single heavy thud, the slide closest in length"),
    "DoorOpen_Koshi": ("DoorOpen_Koshi_2", 1.41, .75, .45, "the glass rattling to one clear stop"),
    "DoorClose_Koshi": ("DoorClose_Koshi_3", 1.21, .65, .45, "one firm clack, the slide closest in length"),
    "DoorOpen_Kura": ("DoorOpen_Kura_3", 1.97, 1.40, .60, "the deepest (1.1 kHz) and the heaviest halt"),
    "DoorClose_Kura": ("DoorClose_Kura_3", 1.57, 1.20, .85, "the rollers rumbling into the deepest boom, the longest decay"),
    "DoorOpen_Stall": ("DoorOpen_Stall_1", .67, .60, .45, "the creak already as long as the swing"),
    "DoorClose_Stall": ("DoorClose_Stall_2", .60, .50, .45, "the clap, then the latch; its creak stretched 1.4x"),
}

# file: (take, its first hit near this second, length, fade-out, loudness, why)
ONE_SHOTS = {
    "DoorRattle_Glass": ("DoorRattle_Glass_3", .03, .85, .15, -20.0, "three hard rattles inside 0.42 s"),
    "DoorRattle_Wood": ("DoorRattle_Wood_2", .11, .80, .15, -20.0, "three jolts against the bolt, the most of the three"),
    "Door_Unlock": ("Door_Unlock_2", .44, .62, .12, -22.0, "the bolt's clunk at once, the latch settling 0.4 s later"),
    "Padlock_Rattle": ("Padlock_Rattle_1", .18, .55, .12, -22.0, "two shakes of the shackle, the most body"),
    "Padlock_Unlock": ("Padlock_Unlock_3", .31, .40, .10, -24.0, "the key's turn and the shackle's pop 0.07 s apart"),
    "Padlock_Drop": ("Padlock_Drop_3", .34, .45, .10, -22.0, "one clank and the small bounce the padlock makes"),
}

# ------------------------------------------------------------------ the drops (brief 7, 8.1, 12)
# kind: (loudness, longest, {floor: (take, its impact near this second)}, why)
DROPS = {
    "Paper": (-26.0, .60, {"Wood": ("Drop_Diary_Wood_1", 2.06), "Tatami": ("Drop_Diary_Tatami_1", 1.25),
                           "Stone": ("Drop_Diary_Stone_2", .31)}, "the diary's: one slap each, nothing before it"),
    "Key": (-26.0, .70, {"Wood": ("Drop_GateKey_Wood_2", .54), "Tatami": ("Drop_GateKey_Tatami_1", .31),
                         "Stone": ("Drop_GateKey_Stone_2", .68)}, "the gate key's: a clink and a tick, a small bounce"),
    "Box": (-26.0, .70, {"Wood": ("Drop_Matches_Wood_2", .094), "Tatami": ("Drop_Matches_Tatami_2", .168),
                         "Stone": ("Drop_Matches_Stone_2", .0)}, "the matchbox's: the sticks rattling inside"),
    "Plastic": (-21.0, .80, {"Wood": ("Drop_Radio_Wood_1", .29), "Tatami": ("Drop_Radio_Tatami_1", .39),
                             "Stone": ("Drop_Radio_Stone_2", .29)}, "the walkie-talkie's: a clack, a bounce on the hard floors"),
    "Glass": (-21.0, .80, {"Wood": ("Drop_Glass_Wood_1", .13), "Tatami": ("Drop_Glass_Tatami_3", .16),
                           "Stone": ("Drop_Glass_Stone_1", .12)}, "one knock and a smaller bounce, nothing breaks"),
    "Metal": (-21.0, 1.00, {"Wood": ("Drop_Flashlight_Wood_1", 1.56), "Tatami": ("Drop_Flashlight_Tatami_2", 2.05),
                            "Stone": ("Drop_Flashlight_Stone_1", 1.69)}, "the flashlight's: a clunk and a rattle"),
    "Iron": (-18.0, 1.20, {"Wood": ("Drop_Pliers_Wood_2", 1.16), "Tatami": ("Drop_Pliers_Tatami_1", 1.06),
                           "Stone": ("Drop_Pliers_Stone_1", 1.00)}, "the bolt cutter's: a heavy clank, the jaws rattling"),
    "Timber": (-21.0, .90, {"Wood": ("Drop_Stake_Wood_2", .56), "Tatami": ("Drop_Stake_Tatami_2", .70),
                            "Stone": ("Drop_Stake_Stone_2", .15)}, "the stake's: one knock, a bounce on stone"),
    "Gun": (-18.0, 1.10, {"Wood": ("Drop_Gun_Wood_2", .34), "Tatami": ("Drop_Gun_Tatami_3", .24),
                          "Stone": ("Drop_Gun_Stone_1", .30)}, "the stock, then the barrel"),
    "Can": (-18.0, 1.40, {"Wood": ("Drop_Gasoline_Wood_1", .53), "Tatami": ("Drop_Gasoline_Tatami_1", .89),
                          "Stone": ("Drop_Gasoline_Stone_1", .42)}, "the jerrycan's: one clank, the petrol sloshing on"),
    "Soft": (-21.0, .70, {"Wood": ("Drop_Rope_Wood_1", .39), "Tatami": ("Drop_Rope_Tatami_1", .33),
                          "Stone": ("Drop_Rope_Stone_2", .70)}, "the rope's: one soft heavy thump, the lowest"),
    "Bones": (-21.0, 1.00, {"Wood": ("Drop_Remains_Wood_1", 1.88), "Tatami": ("Drop_Remains_Tatami_2", 1.98),
                            "Stone": ("Drop_Remains_Stone_1", 1.43)}, "the bundle's thump, the bones knocking after"),
}

# K-weighting (ITU-R BS.1770) at 48 kHz.
K_SHELF = ([1.53512485958697, -2.69169618940638, 1.19839281085285], [1.0, -1.69065929318241, .73248077421585])
K_HIGH = ([1.0, -2.0, 1.0], [1.0, -1.99004745483398, .99007225036621])


def take(name):
    return d.filt(d.load(os.path.join(TAKES, name + ".wav")), "highpass", 30.0, 2)


def envelope(x, ms=5.0):
    w = int(ms / 1000 * SR)
    c = np.concatenate([[0.0], np.cumsum(x * x)])
    return np.sqrt(np.maximum(c[w:] - c[:-w], 0.0) / w)


def front(x, near, span=.06, at_db=-6.0):
    """The hit near second `near`: the first 5 ms within `at_db` of the loudest 5 ms from near - span to near + span."""
    e = envelope(x)
    a, b = max(int((near - span) * SR), 0), min(int((near + span) * SR), len(e))
    w = e[a:b]
    return a + int(np.argmax(w >= w.max() * d.db(at_db)))


def onset(x, at_db=-30.0):
    e = envelope(x)
    return int(np.argmax(e >= e.max() * d.db(at_db)))


def loudness(x):
    """The loudest 0.4 s, K-weighted (LUFS)."""
    y = signal.lfilter(*K_HIGH, signal.lfilter(*K_SHELF, x))
    w, hop = int(.4 * SR), int(.05 * SR)
    if len(y) <= w:
        return -.691 + 10 * np.log10(np.mean(y * y) + 1e-12)
    return max(-.691 + 10 * np.log10(np.mean(y[i:i + w] ** 2) + 1e-12) for i in range(0, len(y) - w + 1, hop))


def level(x, lufs, limit_db=6.0):
    """To `lufs`. Where that takes a hit past -1 dBFS, the hit is held down by up to `limit_db` (attack within 1 ms,
    release over 40 ms); a sound that would need more stays quieter than asked."""
    ceiling = d.db(-1.0)
    peak = np.max(np.abs(x)) + 1e-12
    gain = min(d.db(lufs - loudness(x)), ceiling * d.db(limit_db) / peak)
    y = x * gain
    if gain * peak <= ceiling:
        return y
    held = minimum_filter1d(np.minimum(1.0, ceiling / (np.abs(y) + 1e-12)), int(.002 * SR))
    smooth = np.empty_like(held)
    release = np.exp(-1.0 / (.04 * SR))
    g = 1.0
    for i, v in enumerate(held):
        g = v if v < g else v + (g - v) * release
        smooth[i] = g
    return np.clip(y * smooth, -ceiling, ceiling)


def window(x, start, seconds, t_in, t_out):
    if start < 0:
        x, start = np.concatenate([np.zeros(-start), x]), 0
    n = int(seconds * SR)
    y = x[start:start + n]
    if len(y) < n:
        y = np.concatenate([d.fade(y, 0.0, .01), np.zeros(n - len(y))])
        return d.fade(y, t_in, 0.0)
    return d.fade(y, t_in, min(t_out, len(y) / SR / 2))


def door(name, near, moment, decay):
    """The stop / knock at `moment` seconds into the file, `decay` seconds kept after it."""
    x = take(name)
    hit = front(x, near)
    on = onset(x)
    lead = int(LEAD * SR)
    want = int(moment * SR)
    seconds = moment + decay
    if hit - on >= want - lead:
        start = hit - want
        cut_in = start > on + int(.01 * SR)
        return window(x, start, seconds, .03 if cut_in else .002, .2), hit - start, 1.0
    # A slide shorter than the animation: stretched to fit, joined to the rest 3 ms before the hit over 3 ms.
    m = int(.003 * SR)
    j = hit - m
    pre = x[max(on - lead, 0):j]
    factor = (want - (hit - j)) / len(pre)
    s = d.stretch(pre, factor)
    n = want - (hit - j)
    s = s[len(s) - n:] if len(s) >= n else np.concatenate([np.zeros(n - len(s)), s])
    post = x[j - m:]
    r = np.linspace(0.0, 1.0, m)
    y = np.concatenate([s[:-m], s[-m:] * (1.0 - r) + post[:m] * r, post[m:]])
    return window(y, 0, seconds, .002, .2), want, factor


def one_shot(name, near, seconds, t_out):
    x = take(name)
    hit = front(x, near)
    start = hit - int(LEAD * SR)
    return window(x, start, seconds, .001, t_out), start


def drop(name, near, longest):
    """From the impact; as long as the take still sounds (down to 45 dB under its peak), 0.4 s to `longest`."""
    x = take(name)
    hit = front(x, near)
    start = hit - int(LEAD * SR)
    e = envelope(x)
    above = np.nonzero(e[hit:] >= e[hit:].max() * d.db(-45.0))[0]
    seconds = float(np.clip((above[-1] if len(above) else 0) / SR + .08, .4, longest))
    return window(x, start, seconds, .001, .09), start, seconds


def write(name, x):
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, np.round(np.clip(x, -1.0, 1.0) * 32767.0).astype(np.int16))
    return x


def main():
    made, picks = [], {}
    for name, (src, near, moment, decay, why) in DOORS.items():
        y, at, factor = door(src, near, moment, decay)
        y = write(name, level(y, -18.0 if "Kura" in name else -20.0))
        landed = front(y, at / SR) / SR
        made.append((name, y))
        picks[name] = {"take": src, "moment": round(landed, 3), "stretch": round(factor, 3), "why": why}
        print("%-18s %.2f s, stop/knock at %.3f s (wanted %.2f)%s, %.1f LUFS, peak %.1f dBFS" % (
            name, len(y) / SR, landed, moment, "" if factor == 1.0 else ", slide x%.2f" % factor,
            loudness(y), 20 * np.log10(np.max(np.abs(y)))))
    for name, (src, near, seconds, t_out, lufs, why) in ONE_SHOTS.items():
        y, start = one_shot(src, near, seconds, t_out)
        y = write(name, level(y, lufs))
        made.append((name, y))
        picks[name] = {"take": src, "from": round(start / SR, 3), "why": why}
        print("%-18s %.2f s, %.1f LUFS, peak %.1f dBFS" % (name, len(y) / SR, loudness(y),
                                                         20 * np.log10(np.max(np.abs(y)))))
    for kind, (lufs, longest, floors, why) in DROPS.items():
        for floor, (src, near) in floors.items():
            name = "Drop_%s_%s" % (kind, floor)
            y, start, seconds = drop(src, near, longest)
            y = write(name, level(y, lufs))
            made.append((name, y))
            picks[name] = {"take": src, "from": round(start / SR, 3), "why": why}
            print("%-18s %.2f s, %.1f LUFS, peak %.1f dBFS" % (name, len(y) / SR, loudness(y),
                                                             20 * np.log10(np.max(np.abs(y)))))
    gap = np.zeros(int(.6 * SR))
    preview = np.concatenate([part for _, x in made for part in (x, gap)])
    wavfile.write(os.path.join(HERE, "Doors_Preview.wav"), SR,
                  np.round(np.clip(preview, -1.0, 1.0) * 32767.0).astype(np.int16))
    with open(os.path.join(HERE, "picks.json"), "w", encoding="utf-8") as f:
        json.dump(picks, f, ensure_ascii=False, indent=1)
    print("%d files, preview %.1f s" % (len(made), len(preview) / SR))
    if "--install" in sys.argv:
        for name, _ in made:
            shutil.copyfile(os.path.join(OUT, name + ".wav"), os.path.join(FOLEY, name + ".wav"))
        print("installed in " + FOLEY)


main()
