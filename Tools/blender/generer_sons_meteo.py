"""Bruits de la météo, fabriqués de toutes pièces : pluie, vent de neige (en boucle), deux coups de tonnerre.

Usage : blender -b -P generer_sons_meteo.py
"""
import os

import aud
import numpy as np

FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Sfx", "Field")
RATE = 44100
rng = np.random.default_rng(11)


def band(noise, low, high):
    """Ne garde que ces fréquences. Le signal filtré boucle sans couture : la transformée le suppose périodique."""
    spectrum = np.fft.rfft(noise)
    f = np.fft.rfftfreq(len(noise), 1 / RATE)
    spectrum *= 1 / (1 + (f / high) ** 4) * (1 - 1 / (1 + (f / low) ** 4))
    out = np.fft.irfft(spectrum, len(noise))
    return out / np.abs(out).max()


def write(name, signal, peak):
    signal = (signal / np.abs(signal).max() * peak).astype(np.float32).reshape(-1, 1)
    aud.Sound.buffer(signal, RATE).write(os.path.join(FOLDER, name + ".ogg"), RATE, 1, aud.FORMAT_S16, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 128000)


def rain(seconds=9):
    n = seconds * RATE
    bed = band(rng.normal(size=n), 700, 6500) * .5 + band(rng.normal(size=n), 150, 700) * .22
    # Des gouttes plus proches que les autres.
    drops = np.zeros(n)
    for at in rng.integers(0, n, 900):
        length = int(rng.uniform(.004, .014) * RATE)
        t = np.arange(length) / RATE
        drop = np.sin(2 * np.pi * rng.uniform(1400, 4200) * t) * np.exp(-t * rng.uniform(300, 700)) * rng.uniform(.05, .35)
        drops[(at + np.arange(length)) % n] += drop
    return bed + drops


def wind(seconds=12):
    n = seconds * RATE
    t = np.arange(n) / n * 2 * np.pi
    slow = .55 + .3 * np.sin(t) + .15 * np.sin(3 * t + 1)
    return band(rng.normal(size=n), 90, 420) * slow + band(rng.normal(size=n), 500, 1100) * slow ** 3 * .35


def thunder(far):
    n = int(5.5 * RATE)
    t = np.arange(n) / RATE
    roll = np.zeros(n)
    for _ in range(9):
        at, power = rng.uniform(0, 2.6), rng.uniform(.3, 1)
        roll += power * np.exp(-np.maximum(t - at, 0) * rng.uniform(1.2, 2.6)) * (t > at) * np.minimum((t - at) * 14, 1).clip(0)
    out = band(rng.normal(size=n), 28, 150 if far else 260) * roll
    if not far:
        out += band(rng.normal(size=n), 400, 3500) * np.exp(-t * 9) * .7
    return out * np.minimum((t[-1] - t) * 2, 1)


write("rain_loop", rain(), .7)
write("snow_wind_loop", wind(), .6)
write("thunder_1", thunder(False), .9)
write("thunder_2", thunder(True), .85)
