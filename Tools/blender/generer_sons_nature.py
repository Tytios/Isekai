"""Sons de la nature. Les enregistrements CC0 (voir CREDITS.md) sont nettoyés et mis en boucle ; le reste est fabriqué ici.

Usage : blender -b -P generer_sons_nature.py -- dossier_des_enregistrements
"""
import os
import sys

import aud
import numpy as np

FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Sfx", "Nature")
SOURCE = sys.argv[-1]
RATE = 44100
rng = np.random.default_rng(23)
os.makedirs(FOLDER, exist_ok=True)


def read(name, start=0., seconds=None):
    sound = aud.Sound(os.path.join(SOURCE, name)).resample(RATE, aud.RESAMPLE_QUALITY_HIGH if hasattr(aud, "RESAMPLE_QUALITY_HIGH") else 3)
    data = sound.data().mean(1).astype(np.float64)
    first = int(start * RATE)
    return data[first:first + int(seconds * RATE)] if seconds else data[first:]


def band(signal, low, high):
    """Ne garde que ces fréquences."""
    spectrum = np.fft.rfft(signal)
    f = np.fft.rfftfreq(len(signal), 1 / RATE)
    return np.fft.irfft(spectrum / (1 + (f / high) ** 8) * (1 - 1 / (1 + (f / low) ** 8)), len(signal))


def loop(signal, fade=1.5):
    """Raccorde la fin au début, à puissance égale : la boucle ne s'entend pas."""
    n = int(fade * RATE)
    ramp = np.linspace(0, np.pi / 2, n)
    out = signal[:-n].copy()
    out[:n] = signal[:n] * np.sin(ramp) + signal[-n:] * np.cos(ramp)
    return out


def write(name, signal, rms=None, peak=.85):
    """Écrit au niveau moyen voulu (les couches se règlent alors toutes pareil), sans jamais saturer."""
    signal = signal - signal.mean()
    if rms:
        signal = signal * rms / np.sqrt((signal ** 2).mean())
        signal = np.tanh(signal / peak) * peak
    else:
        signal = signal / np.abs(signal).max() * peak
    data = signal.astype(np.float32).reshape(-1, 1)
    aud.Sound.buffer(data, RATE).write(os.path.join(FOLDER, name + ".ogg"), RATE, 1, aud.FORMAT_S16, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 112000)
    print("ECRIT", name, "%.1f s" % (len(signal) / RATE), "crete %.2f" % np.abs(signal).max(), "moyenne %.3f" % np.sqrt((signal ** 2).mean()))


def t_of(seconds):
    return np.arange(int(seconds * RATE)) / RATE


def edges(signal, attack=.004, release=.03):
    a, r = int(attack * RATE), int(release * RATE)
    signal[:a] *= np.linspace(0, 1, a)
    signal[-r:] *= np.linspace(1, 0, r) ** 2
    return signal


def leaves(seconds=22):
    """Le vent dans les feuillages : un souffle aigu qui enfle et retombe, sans période audible."""
    n = int(seconds * RATE)
    t = np.arange(n) / n * 2 * np.pi
    gust = .5 + sum(np.sin(k * t + rng.uniform(0, 6.3)) / k ** .8 for k in (1, 2, 3, 5)) * .2
    gust = np.clip(gust, .12, 1.2)
    flutter = band(np.random.default_rng(5).normal(size=n), 2, 9)
    flutter = 1 + flutter / np.abs(flutter).max() * .5
    return band(rng.normal(size=n), 900, 5200) * gust ** 1.6 * flutter + band(rng.normal(size=n), 160, 700) * gust * .8


def owl(base, pattern):
    """Hululement : une note presque pure, qui tremble."""
    parts = []
    for length, gap, bend in pattern:
        t = t_of(length)
        shape = np.sin(np.pi * np.clip(t / length, 0, 1)) ** .6
        pitch = base * (1 + bend * np.sin(np.pi * t / length) + (.012 * np.sin(2 * np.pi * 13 * t) if length > .7 else 0))
        phase = 2 * np.pi * np.cumsum(pitch) / RATE
        note = (np.sin(phase) + .16 * np.sin(2 * phase) + .05 * np.sin(3 * phase)) * shape + band(rng.normal(size=len(t)), base * .7, base * 2.4) * .03 * shape
        parts += [edges(note, .02, .05), np.zeros(int(gap * RATE))]
    return echo(np.concatenate(parts), .16, .22)


def echo(signal, delay, amount, repeats=4):
    out = np.concatenate([signal, np.zeros(int(delay * repeats * RATE))])
    dry = out.copy()
    for k in range(1, repeats + 1):
        shift = int(delay * k * RATE)
        out[shift:] += band(dry, 60, 5200 / k)[:-shift] * amount ** k
    return out


def drip(pitch):
    """Une goutte dans une flaque : une bulle dont la note monte, puis la salle."""
    t = t_of(.12)
    note = np.sin(2 * np.pi * np.cumsum(pitch * (1 + 2.4 * t)) / RATE) * np.exp(-t * 42)
    return echo(edges(note, .001, .01), .19, .42, 6)


def cicadas(seconds=16):
    """Cigales d'été : un grésillement haché, plusieurs bêtes."""
    n = int(seconds * RATE)
    t = np.arange(n) / RATE
    out = np.zeros(n)
    for f, rate, k in ((4300, 82, 2), (4850, 94, 3), (5300, 77, 5)):
        swell = .55 + .45 * np.sin(2 * np.pi * k * t / seconds + rng.uniform(0, 6))
        saw = np.clip(np.sin(2 * np.pi * round(rate * seconds) / seconds * t), 0, 1) ** 2
        out += band(rng.normal(size=n), f * .93, f * 1.07) * saw * swell
    return out


def bell(note=294, seconds=6.5):
    """La cloche du beffroi : les partiels d'une vraie cloche (la tierce mineure lui donne son air grave)."""
    t = t_of(seconds)
    out = sum(np.sin(2 * np.pi * note * ratio * t + rng.uniform(0, 6)) * level * np.exp(-t * decay)
              for ratio, level, decay in ((.5, .5, .55), (1, .8, .8), (1.003, .4, .9), (1.19, .7, 1.1), (1.5, .35, 1.5), (2, .9, 1.7), (2.52, .35, 2.6), (3.01, .3, 3.4), (4.1, .2, 5), (5.4, .12, 8)))
    out += band(rng.normal(size=len(t)), 1200, 5000) * np.exp(-t * 60) * .5
    return edges(out, .002, .8)


write("birds_loop", loop(band(read("birds-isaiah658_0.ogg", 0, 28.5), 900, 9000)), .055)
write("crickets_loop", loop(band(read("crickets-oneloop.mp3"), 1500, 9500), .8), .05)
write("river_loop", loop(band(read("park_ambience_river.wav", 8, 30), 160, 9000)), .06)
write("cave_loop", loop(band(read("dungeon_ambient_1_0.ogg", 2, 88), 50, 6000), 3), .06)
write("leaves_loop", leaves(), .06)
write("cicadas_loop", cicadas(), .05)
write("owl_1", owl(392, ((.42, .42, .03), (.16, .10, .02), (1.15, 0, -.06))))
write("owl_2", owl(350, ((.30, .24, .02), (.30, .24, .02), (.62, 0, -.05))))
for i, pitch in enumerate((760, 980, 1240), 1):
    write("drip_%d" % i, drip(pitch))
hammer = read("blacksmithhammer.wav")
write("anvil_1", echo(hammer, .11, .3, 3))
write("anvil_2", echo(np.concatenate([hammer[:int(.19 * RATE)] * np.linspace(1, .25, int(.19 * RATE)), hammer * .55]), .11, .3, 3))
write("bell_1", bell())
# Des chants d'oiseaux seuls, plus proches que le fond : on découpe là où l'enregistrement chante, entre deux silences.
song = band(read("birds-isaiah658_0.ogg"), 1500, 9000)
hop = int(.02 * RATE)
level = np.array([np.sqrt((song[i:i + hop] ** 2).mean()) for i in range(0, len(song) - hop, hop)])
loud = level > np.quantile(level, .5) * 1.6
calls, start = [], None
quiet = 0
for i, on in enumerate(loud):
    if on:
        start, quiet = (i if start is None else start), 0
    elif start is not None:
        quiet += 1
        if quiet > 9:
            calls.append((start, i - quiet))
            start = None
calls = sorted((c for c in calls if .25 < (c[1] - c[0]) * .02 < 2.6), key=lambda c: -level[c[0]:c[1] + 1].max())[:5]
for i, (a, b) in enumerate(calls, 1):
    write("bird_%d" % i, echo(edges(song[max(0, a - 2) * hop:(b + 5) * hop].copy(), .01, .08), .13, .18, 3))
