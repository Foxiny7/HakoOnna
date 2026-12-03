"""The sounds of the things in the hands and in the house (user 2026-12-03: "没有声音的部分都做一下声音"), step 2 of 2:
from the takes picked in two ElevenLabs flows (which take and why: Import~/sfx_items/nodes.json) to the files the game
loads. Run sfx_items_decode.py (in Blender) first.

  python -I sfx_items.py <project root>

  python -I sfx_items.py <project root> --install     (also copies them into Assets/_Game/Resources/Foley/)

Reads  Assets/_Art/Import~/sfx_items/wav/<Name>_<n>.wav           (never written to)
       Assets/_Art/Import~/sfx_b2/derived/Seal_Scream.wav          (her scream inside a sealed box, made 2026-11-28)
Writes Assets/_Art/Import~/sfx_items/out/<Name>.wav               (WAV 48 kHz 16-bit mono, like the other Foley)
       Assets/_Art/Import~/sfx_items/Items_Preview.wav             (the one-shots in order, 0.6 s apart, to listen through)

Every one-shot starts within 10 ms of its first sound (audio brief 0) and peaks at -1 dBFS; the game's volumes set how
loud each is in the house. The loops (her fists in a sealed box, the well being hauled on, the drum burning) are the
whole take, crossfaded over 50 ms into themselves so they go round without a click.

Where a sound has a moment the game times (the tonic's first gulp, the talisman meeting the wood, a blade biting, the
match's flare), its place in the file is printed at the end: that is ItemCueAt in NetworkPlayer.ItemSounds.cs,
WeaponCueAt in NetworkPlayer.WeaponSounds.cs, IgniteAfterMatch in LocalSession.Remains.cs. Change a cut here and the
number goes with it.
"""
import os
import shutil
import sys

import numpy as np
from scipy.io import wavfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sfx_derive as d  # noqa: E402  (the shared helpers: pitch, filt, fade, place, finish, report)

SR = d.SR
ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
TAKES = os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_items", "wav")
SCREAM = os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_b2", "derived", "Seal_Scream.wav")
FOLEY = os.path.join(ROOT, "Assets", "_Game", "Resources", "Foley")
OUT = os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_items", "out")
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
    """`seconds` from sample `start`, faded in over 2 ms and out over `t_out`. A take that ends before that is closed
    over its own last 10 ms and padded."""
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


def from_onset(x, seconds, t_out, at=None):
    """Cut from just before the first sound; returns the cut and where `at` (a sample of x) lands in it, in seconds."""
    start = onset(x) - int(LEAD * SR)
    y = cut(x, start, seconds, t_out)
    return peak_to(y), (LEAD if at is None else (at - start) / SR)


def loop(x, cross=.05):
    """The whole take going round: the decoder's silent first samples dropped, then its last `cross` seconds laid
    under its first, so the end runs on into the start."""
    x = x[int(np.argmax(np.abs(x) > 1e-4)):]
    n = int(cross * SR)
    ramp = np.linspace(0.0, 1.0, n)
    y = x[:len(x) - n].copy()
    y[:n] = x[:n] * np.sqrt(ramp) + x[len(x) - n:] * np.sqrt(1.0 - ramp)
    return d.finish(y, -20.0), None


# ------------------------------------------------------------------ in the hands (NetworkPlayer.ItemSounds.cs)

def tonic():
    """Take 4: the bottle lifted, then two gulps (the first at 600 Hz, the most body of the four takes). The moment is
    the first gulp: the hands have the bottle at the lips 0.37 s into the drink."""
    x = take("Item_Tonic", 4)
    return from_onset(x, 1.1, .25, front(x, -6.0, int(.55 * SR), int(.9 * SR)))


def ofuda():
    """Ofuda_Stick take 2: one clean papery smack on hollow wood (5.1 kHz), nothing after. The moment is the smack: the
    push is at its furthest 0.175 s in."""
    x = take("Ofuda_Stick", 2)
    return from_onset(x, .5, .2, front(x))


def needle():
    """Take 3: the most ticks (five, the needle swinging and settling), its ring held longest."""
    return from_onset(take("Item_Needle", 3), 1.1, .3)


def mirror():
    """Take 1: the glass's ring starts soonest (0.13 s) and stays half tonal under the seep; take 3 rang more but took
    0.3 s to start, late for a thing held up."""
    return from_onset(take("Item_Mirror", 1), 1.45, .35)


def photo():
    """Take 3: one wooden knock (1 kHz) with the loose glass rattling on to 0.9 s."""
    return from_onset(take("Item_Photo", 3), .9, .3)


def kokkuri():
    """Take 3: the paper, then the coin sliding louder until it stops at 1.25 s."""
    return from_onset(take("Item_Kokkuri", 3), 1.35, .2)


def shutter():
    """Take 2: the click is cut to the file's start, the flash goes the same frame; the motor's whirr after it was the
    loudest of the four (the second before the click is left out)."""
    x = take("Item_Shutter", 2)
    click = front(x)
    start = click - int((LEAD + .004) * SR)
    return peak_to(cut(x, start, .5, .2)), LEAD + .004


def battery():
    """Take 2: the cap off at once, the batteries in and the cap home 1.2-1.7 s later; inside the 2 s the hands take
    (GameConfig.batterySwapSeconds). Letting go stops it."""
    return from_onset(take("Item_Battery", 2), 1.85, .15)


def film():
    """Take 2: the back popped at 0.4 s, shut at 1.5 s, the advance at 1.85 s; inside the 2 s (filmLoadSeconds)."""
    return from_onset(take("Item_Film", 2), 1.95, .1)


def hit_blade():
    """Weapon_HitBlade take 1: the machete or sickle biting into wood, the lowest bite (1.5 kHz) and the longest ring.
    The moment is the bite (NetworkPlayer.WeaponSounds.cs, a swing that met something)."""
    x = take("Weapon_HitBlade", 1)
    return from_onset(x, .5, .2, front(x))


def hit_wood():
    """Weapon_HitWood take 1: the wooden sword's crack with the most body (37 % under 250 Hz), two small bounces."""
    x = take("Weapon_HitWood", 1)
    return from_onset(x, .45, .2, front(x))


# ------------------------------------------------------------------ in the house (LocalSession.Items.cs, ItemFoley)

def trap_set():
    """Take 3: the spring creaking up, the catch at 0.25 s in, a few ticks after."""
    return from_onset(take("Item_TrapSet", 3), .75, .2)


def trap_snap():
    """Take 4: the jaws slam (bright, 3.5 kHz) and the chain rattles on for 0.3 s, the longest of the four."""
    return from_onset(take("Item_TrapSnap", 4), .65, .25)


def lamp_light():
    """Take 2: the match's rasp, then the wick catching with the most body (a fifth of it under 250 Hz)."""
    return from_onset(take("Item_LampLight", 2), 1.1, .3)


def lamp_out():
    """Take 4: the densest sputtering and the loudest of the four, the chimney rattling at the end."""
    return from_onset(take("Item_LampOut", 4), 1.3, .3)


def ofuda_burn():
    """Take 2: the biggest sudden flare (from -60 to -25 dB in 0.1 s), crackling on, ending in a hiss."""
    return from_onset(take("Ofuda_Burn", 2), 2.0, .4)


def seal_pound():
    """Take 2: the hardest alternation of thump and gap (30 dB), small fists; low end 77 %."""
    return loop(take("Seal_Pound_Loop", 2))


def seal_finish():
    """Take 3: the only one that does all of it, the scream from the start, choked off at 1.75 s, then one hollow thud
    at 2.2 s (takes 1 and 2 stop dead without the thud)."""
    return from_onset(take("Seal_Finish", 3), 2.7, .25)


# ------------------------------------------------------------------ the well and the drum (LocalSession.Remains.cs)

def well_pulley():
    """Take 3: the hook's clank (4.9 kHz) and the wheel squeaking on to 0.8 s."""
    return from_onset(take("Well_Install_Pulley", 3), 1.3, .3)


def well_rope():
    """Take 3: the steadiest rasp, the lowest of the three (2 kHz)."""
    return from_onset(take("Well_Install_Rope", 3), 1.75, .25)


def well_bucket():
    """Take 1: two creaks of the rope pulled tight, then the bucket's knock."""
    return from_onset(take("Well_Install_Bucket", 1), 1.0, .3)


def well_salvage():
    """Take 1: the pulley's squeak every 0.75 s over the rope's strain (three quarters of it under 250 Hz)."""
    return loop(take("Well_Salvage_Loop", 1))


def well_haul_up():
    """Take 1: the water pouring off for 1.4 s, dripping, then the bundle set down on the stone at 2.1 s (the other
    two are only water)."""
    return from_onset(take("Well_HaulUp", 1), 2.55, .3)


def burn_remains():
    """Take 1: the bundle's thump into the drum with the most of the drum's boom (low end 56 %), the bones after."""
    return from_onset(take("Burn_PlaceRemains", 1), 1.0, .3)


def burn_wood():
    """Take 1: the heaviest clatter (1.3 kHz), four logs over 0.75 s."""
    return from_onset(take("Burn_PlaceWood", 1), 1.2, .25)


def burn_gasoline():
    """Take 2: the steadiest glugging, 2 s of it."""
    return from_onset(take("Burn_PourGasoline", 2), 2.6, .5)


def burn_match():
    """Take 2: the strike at once and the loudest flare. The moment is the flare: the drum catches just after it."""
    x = take("Burn_StrikeMatch", 2)
    return from_onset(x, .95, .2, loudest(x))


def burn_ignite():
    """Take 3, the deepest roar of the three; none had the whoomp asked for, so one is made from it: its first 0.6 s
    an octave down, kept under 250 Hz, swelling in 15 ms and dying over 0.4 s."""
    x = take("Burn_Ignite", 3)
    x = x[onset(x):]
    n = int(.6 * SR)
    t = np.arange(n) / SR
    swell = np.minimum(t / .015, 1.0) * np.exp(-t / .2)
    low = d.filt(d.pitch(x[:n], -12.0), "lowpass", 250.0, 4) * swell
    low = low / (np.max(np.abs(low)) + 1e-12) * np.max(np.abs(x)) * 1.6
    x = x.copy()
    x[:n] += low
    y = cut(x, -int(LEAD * SR), 2.4, .5)
    return peak_to(y), LEAD


def burn_loop():
    """Take 3: the lowest (3.9 kHz centre, 57 % under 250 Hz) and the steadiest (4 dB), one pop at 6.5 s."""
    return loop(take("Burn_Loop", 3))


def write(name, made):
    x, at = made
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, np.round(np.clip(x, -1.0, 1.0) * 32767.0).astype(np.int16))
    d.report(name, x)
    return name, x, at


def main():
    made = [
        write("Item_Tonic", tonic()), write("Ofuda_Stick", ofuda()), write("Item_Needle", needle()),
        write("Item_Mirror", mirror()), write("Item_Photo", photo()), write("Item_Kokkuri", kokkuri()),
        write("Item_Shutter", shutter()), write("Item_Battery", battery()), write("Item_Film", film()),
        write("Weapon_HitBlade", hit_blade()), write("Weapon_HitWood", hit_wood()),
        write("Item_TrapSet", trap_set()), write("Item_TrapSnap", trap_snap()),
        write("Item_LampLight", lamp_light()), write("Item_LampOut", lamp_out()),
        write("Ofuda_Burn", ofuda_burn()), write("Seal_Finish", seal_finish()),
        write("Well_Install_Pulley", well_pulley()), write("Well_Install_Rope", well_rope()),
        write("Well_Install_Bucket", well_bucket()), write("Well_HaulUp", well_haul_up()),
        write("Burn_PlaceRemains", burn_remains()), write("Burn_PlaceWood", burn_wood()),
        write("Burn_PourGasoline", burn_gasoline()), write("Burn_StrikeMatch", burn_match()),
        write("Burn_Ignite", burn_ignite()),
    ]
    loops = [write("Seal_Pound_Loop", seal_pound()), write("Well_Salvage_Loop", well_salvage()),
             write("Burn_Loop", burn_loop())]
    gap = np.zeros(int(.6 * SR))
    preview = np.concatenate([part for _, x, _ in made for part in (x, gap)])
    wavfile.write(os.path.join(ROOT, "Assets", "_Art", "Import~", "sfx_items", "Items_Preview.wav"), SR,
                  np.round(np.clip(preview, -1.0, 1.0) * 32767.0).astype(np.int16))
    print("preview %.1f s" % (len(preview) / SR))
    for name, x, at in made + loops:
        print("%-20s %.2f s long%s" % (name, len(x) / SR, "" if at is None else ", moment at %.3f s" % at))
    if "--install" in sys.argv:
        for name, _, _ in made + loops:
            shutil.copyfile(os.path.join(OUT, name + ".wav"), os.path.join(FOLEY, name + ".wav"))
        shutil.copyfile(SCREAM, os.path.join(FOLEY, "Seal_Scream.wav"))
        print("installed in " + FOLEY + " (and Seal_Scream.wav)")


main()
