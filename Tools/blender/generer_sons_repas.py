"""Sons de ce qu'on consomme, fabriqués ici : mordre et mâcher, enrouler une bande.

Usage : blender -b -P generer_sons_repas.py
"""
import os

import aud
import numpy as np

FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Sfx", "Field")
RATE = 44100
rng = np.random.default_rng(12)


def t_of(seconds):
    return np.arange(int(seconds * RATE)) / RATE


def band(signal, low, high):
    spectrum = np.fft.rfft(signal)
    f = np.fft.rfftfreq(len(signal), 1 / RATE)
    return np.fft.irfft(spectrum / (1 + (f / high) ** 8) * (1 - 1 / (1 + (f / low) ** 8)), len(signal))


def write(name, signal, peak=.8):
    signal = signal - signal.mean()
    n = int(.02 * RATE)
    signal[-n:] *= np.linspace(1, 0, n)
    signal = signal / np.abs(signal).max() * peak
    aud.Sound.buffer(signal.astype(np.float32).reshape(-1, 1), RATE).write(os.path.join(FOLDER, name + ".ogg"), RATE, 1, aud.FORMAT_S16, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 112000)
    print("ECRIT", name)


def crunch(out, at, length, gain, bright):
    """Une bouchée : des dizaines de petites cassures serrées, plus denses au début."""
    for _ in range(int(150 * length / .2)):
        when = at + length * rng.beta(1.2, 2.6)
        t = t_of(rng.uniform(.004, .014))
        snap = rng.normal(size=len(t)) * np.exp(-t / .0028) * rng.uniform(.15, 1) * gain
        first = int(when * RATE)
        out[first:first + len(snap)] += snap[:max(0, len(out) - first)]
    t = t_of(length)
    jaw = band(rng.normal(size=len(t)), 90, 420) * np.sin(np.pi * t / length) ** 2 * gain * .9
    first = int(at * RATE)
    out[first:first + len(jaw)] += jaw[:max(0, len(out) - first)]


def bite(bites, bright):
    out = np.zeros(int((.42 + .27 * bites) * RATE))
    crunch(out, .01, .16, 1.0, bright)
    for k in range(bites):
        crunch(out, .30 + .25 * k + rng.uniform(-.02, .02), .13, .5 - .08 * k, bright)
    return band(out, 140, bright)


def wrap(turns):
    """Du tissu qu'on tire, tour après tour, et le petit coup sec du noeud."""
    out = np.zeros(int((.30 + .26 * turns) * RATE))
    for k in range(turns):
        t = t_of(.24)
        weave = 1 + .5 * np.sin(2 * np.pi * rng.uniform(70, 95) * t)
        pull = band(rng.normal(size=len(t)), 700, 4200) * np.sin(np.pi * t / .24) ** 1.5 * weave
        first = int(.26 * k * RATE)
        out[first:first + len(pull)] += pull * rng.uniform(.7, 1)
    t = t_of(.12)
    knot = band(rng.normal(size=len(t)), 300, 2600) * np.exp(-t / .025) * 2.0
    first = int((.26 * turns + .04) * RATE)
    out[first:first + len(knot)] += knot
    return out


write("eat_1", bite(3, 5200))
write("eat_2", bite(2, 4300))
write("bandage_1", wrap(3), .7)
write("bandage_2", wrap(2), .7)
