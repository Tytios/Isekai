"""Sons de l'eau, fabriqués ici : l'éclaboussure, le bouchon qui se pose, le poisson qui tire, le moulinet.

Usage : blender -b -P generer_sons_eau.py
"""
import os

import aud
import numpy as np

FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Sfx", "Field")
RATE = 44100
rng = np.random.default_rng(41)


def t_of(seconds):
    return np.arange(int(seconds * RATE)) / RATE


def band(signal, low, high):
    spectrum = np.fft.rfft(signal)
    f = np.fft.rfftfreq(len(signal), 1 / RATE)
    return np.fft.irfft(spectrum / (1 + (f / high) ** 8) * (1 - 1 / (1 + (f / low) ** 8)), len(signal))


def bubble(out, at, pitch, length, gain):
    """Une bulle qui éclate : une note courte qui monte."""
    t = t_of(length)
    note = np.sin(2 * np.pi * (pitch * t + pitch * .9 * t ** 2 / length)) * np.exp(-t / length * 5) * np.minimum(1, t / .002)
    first = int(at * RATE)
    note = note[:max(0, len(out) - first)]
    out[first:first + len(note)] += note * gain


def write(name, signal, peak=.8):
    signal = signal - signal.mean()
    n = int(.02 * RATE)
    signal[-n:] *= np.linspace(1, 0, n)
    signal = signal / np.abs(signal).max() * peak
    aud.Sound.buffer(signal.astype(np.float32).reshape(-1, 1), RATE).write(os.path.join(FOLDER, name + ".ogg"), RATE, 1, aud.FORMAT_S16, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 112000)
    print("ECRIT", name)


def splash(seconds, weight, drops):
    """Un souffle d'écume qui retombe, le corps grave de l'eau qu'on pousse, puis des gouttes."""
    t = t_of(seconds)
    noise = rng.normal(size=len(t))
    foam = band(noise, 900, 6500) * np.exp(-t / (.16 * weight)) * np.minimum(1, t / .012)
    body = band(noise, 120, 700) * np.exp(-t / (.12 * weight)) * np.minimum(1, t / .02) * 2.2
    out = foam + body
    for _ in range(drops):
        bubble(out, rng.uniform(.05, seconds * .75), rng.uniform(500, 1700), rng.uniform(.02, .06), rng.uniform(.05, .32))
    return out


def plop(pitch):
    t = t_of(.32)
    out = band(rng.normal(size=len(t)), 1200, 5000) * np.exp(-t / .02) * .25
    bubble(out, .0, pitch, .10, 1.0)
    bubble(out, .07, pitch * 1.6, .05, .35)
    return out


def reel():
    """Le fil qu'on ramène : des cliquets réguliers sur un souffle."""
    t = t_of(.5)
    out = band(rng.normal(size=len(t)), 1800, 5200) * .05 * np.hanning(len(t))
    for k in range(9):
        first = int((k * .052 + rng.uniform(0, .004)) * RATE)
        c = t_of(.018)
        click = np.sin(2 * np.pi * rng.uniform(2100, 2600) * c) * np.exp(-c / .003)
        out[first:first + len(click)] += click * rng.uniform(.6, 1)
    return out


for k in range(3):
    write(f"splash_{k + 1}", splash(1.0, 1.0 + k * .15, 16))
for k, p in enumerate((310, 360, 280)):
    write(f"plop_{k + 1}", plop(p))
for k in range(3):
    write(f"reel_{k + 1}", reel())
for k in range(2):
    write(f"fish_pull_{k + 1}", splash(.45, .5, 6))
