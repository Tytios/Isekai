"""Le dessin du livre (chapitre 1) : un enfant et son reflet, chacun sa cuillère d'une main différente. Encre et lavis sur vieux papier.

    godot --headless --path . -s Tools/dessin_reflet/calques.gd -- <dossier>
    python Tools/dessin_reflet/peindre.py <dossier> Assets/Story/5_reflection.png
"""
import struct
import sys
import zlib

import numpy as np

W, H = 1216, 832
rng = np.random.default_rng(5)


def noise(size, octaves=4):
    """Bruit doux entre 0 et 1, de taches larges d'environ « size » pixels."""
    total, weight = np.zeros((H, W)), 0
    for o in range(octaves):
        cell = max(2, size / 2 ** o)
        grid = rng.random((int(H / cell) + 3, int(W / cell) + 3))
        y, x = np.mgrid[0:H, 0:W] / cell
        iy, ix = y.astype(int), x.astype(int)
        fy, fx = y - iy, x - ix
        fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
        value = (grid[iy, ix] * (1 - fx) + grid[iy, ix + 1] * fx) * (1 - fy) + (grid[iy + 1, ix] * (1 - fx) + grid[iy + 1, ix + 1] * fx) * fy
        total, weight = total + value / 2 ** o, weight + 1 / 2 ** o
    return total / weight


def layer(name):
    raw = np.frombuffer(open(f"{sys.argv[1]}/{name}.raw", "rb").read(), np.uint8).reshape(H, W, 4) / 255
    return raw[..., :3] * raw[..., 3:], raw[..., 3]


def shake(image, size, far):
    """Le trait tremble : chaque point est pris un peu à côté."""
    y, x = np.mgrid[0:H, 0:W]
    dy, dx = (noise(size) - .5) * 2 * far, (noise(size) - .5) * 2 * far
    return image[np.clip(y + dy, 0, H - 1).astype(int), np.clip(x + dx, 0, W - 1).astype(int)]


def blur(a, n):
    for axis in (0, 1):
        pad = [(0, 0)] * a.ndim
        pad[axis] = (n, n)
        sums = np.cumsum(np.pad(a, pad, "edge"), axis=axis)
        take = lambda i, j: np.take(sums, range(i, j), axis)
        a = (take(2 * n, 2 * n + a.shape[axis]) - take(0, a.shape[axis])) / (2 * n)
    return a


def wash(page, name, far, strength):
    """Un lavis : bord irrégulier plus foncé, eau qui a mal séché au milieu."""
    color, alpha = layer(name)
    both = shake(np.dstack([color, alpha]), 90, far)
    both = blur(both, 2)
    color, alpha = both[..., :3], both[..., 3]
    edge = np.clip((alpha - blur(alpha, 9)) * 1.5, 0, .5)
    pool = np.clip(.45 + 1.1 * (noise(120, 5) - .32), .18, 1)
    tint = color / np.maximum(alpha, 1e-4)[..., None]
    amount = np.clip(alpha * pool * strength + edge * alpha, 0, 1)[..., None]
    return page * (1 - amount) + page * tint * 1.12 * amount


paper = np.array([.91, .85, .73])[None, None] * (1 - .16 * np.clip(noise(260, 5) - .42, 0, 1) * 2.4)[..., None]
page = np.repeat(paper, 1, 2)
page = wash(page, "piece", 42, 1.0)
page = wash(page, "enfants", 14, 1.25)
color, alpha = layer("encre")
both = shake(np.dstack([color, alpha]), 34, 3.2)
dry = np.clip(1.12 - .5 * np.clip(noise(7, 2) - .55, 0, 1) * 3, .6, 1)
ink = (both[..., 3] * dry)[..., None]
page = page * (1 - ink) + both[..., :3] * dry[..., None]
page *= (1 - .10 * (rng.random((H, W)) - .5))[..., None]
y, x = np.mgrid[0:H, 0:W]
rim = np.minimum(np.minimum(x, W - 1 - x), np.minimum(y, H - 1 - y)) + (noise(60) - .5) * 60
page *= (1 - .45 * np.clip(1 - rim / 130, 0, 1) ** 2)[..., None] * np.array([1, .98, .93])
data = (np.clip(page, 0, 1) * 255).astype(np.uint8)
rows = b"".join(b"\0" + row.tobytes() for row in data)
chunk = lambda kind, body: struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
open(sys.argv[2], "wb").write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", W, H, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))
