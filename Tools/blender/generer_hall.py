"""Intérieur du hall de la guilde : la salle, son mobilier et le tableau de quêtes (mains : generer_mains.py).

Ici, 1 unité = 1 m (les bâtiments de generer_decor.py, eux, sont mis à l'échelle par le jeu).
Repère Blender : Z en haut, +Y = le fond de la salle (−Z dans Godot), la porte est en −Y.

Usage : blender -b -P generer_hall.py -- [nom d'un seul modèle]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(__file__))
import generer_decor as decor  # noqa: E402
from generer_decor import Builder, box, cylinder  # noqa: E402
from mathutils import Vector  # noqa: E402

HALF_X, HALF_Y, HEIGHT = 10.0, 7.5, 5.4
decor.PALETTE.update({
    "plancher": ((0.135, 0.082, 0.050), 1.0), "plancher_b": ((0.118, 0.070, 0.043), 1.0), "plancher_c": ((0.150, 0.093, 0.057), 1.0),
    "nuit": ((0.004, 0.005, 0.010), 1.0), "liege": ((0.230, 0.150, 0.085), 1.0), "etain": ((0.230, 0.235, 0.250), 0.45), "pain": ((0.420, 0.240, 0.095), 1.0),
    "viande": ((0.250, 0.085, 0.045), 0.8), "verre_vert": ((0.045, 0.130, 0.070), 0.25), "verre_ambre": ((0.330, 0.140, 0.030), 0.25),
    "tapis": ((0.150, 0.030, 0.034), 1.0), "papier": ((0.520, 0.440, 0.310), 1.0), "encre": ((0.020, 0.022, 0.035), 0.6), "os": ((0.480, 0.440, 0.350), 1.0),
})


def door_leaf():
    """Un battant de la porte : les gonds sont à l'origine, le bois part vers +X."""
    b = Builder()
    box(b, 0.0, -0.03, 0.02, 0.905, 0.03, 2.5, "bois")
    for x in (0.28, 0.58):
        box(b, x, -0.034, 0.02, x + 0.015, 0.034, 2.5, "colombage")
    for z in (0.45, 1.95):
        box(b, 0.0, -0.045, z, 0.80, 0.045, z + 0.08, "metal")
    for y in (-0.06, 0.06):
        cylinder(b, 0.80, y, 1.10, 1.26, 0.025, "or", segments=6)
    return b.finish("hall_door")


def candle(b, x, y, z, h=0.10):
    cylinder(b, x, y, z, z + h, 0.018, "toile_creme", segments=6)
    cylinder(b, x, y, z + h, z + h + 0.045, 0.012, "lueur", segments=5, top_radius=0.001)


def shell():
    rng = random.Random(4)
    b = Builder()
    X, Y, H = HALF_X, HALF_Y, HEIGHT
    # Plancher : larges lames, coupées à des longueurs différentes.
    width = 0.5
    for i in range(int(2 * Y / width)):
        y, x = -Y + i * width, -X
        while x < X - 0.01:
            end = min(X, x + rng.uniform(2.6, 5.0))
            end = X if X - end < 1.0 else end
            box(b, x + 0.012, y + 0.012, -0.06, end - 0.012, y + width - 0.012, rng.uniform(-0.004, 0.004), rng.choice(("plancher", "plancher_b", "plancher_c")))
            x = end
    box(b, -X, -Y, -0.2, X, Y, -0.05, "colombage")
    # Murs : soubassement de pierre, enduit, poteaux et lisses de bois.
    t = 0.3
    for x0, y0, x1, y1 in ((-X - t, Y, X + t, Y + t), (-X - t, -Y - t, X + t, -Y), (-X - t, -Y, -X, Y), (X, -Y, X + t, Y)):
        box(b, x0, y0, -0.2, x1, y1, H + 0.1, "enduit")
    s = 0.06
    for x0, y0, x1, y1 in ((-X, Y - s, X, Y), (-X, -Y, -1.1, -Y + s), (1.1, -Y, X, -Y + s), (-X, -Y, -X + s, Y), (X - s, -Y, X, Y)):
        box(b, x0, y0, 0, x1, y1, 0.8, "pierre_sombre")
        box(b, x0, y0 - (0.02 if y0 > 0 else 0), 0.8, x1, y1 + (0.02 if y1 < 0 else 0), 0.9, "colombage")
        box(b, x0, y0, 3.3, x1, y1, 3.5, "colombage")
    posts = [-X + 0.12, -5.0, 0.0, 5.0, X - 0.12]
    for x in posts:
        for y, d in ((Y, -1), (-Y, 1)):
            if x == 0.0 and y < 0:
                continue
            box(b, x - 0.12, min(y, y + d * 0.16), 0, x + 0.12, max(y, y + d * 0.16), H, "colombage")
    for y in (-2.5, 2.5):
        for x, d in ((-X, 1), (X, -1)):
            box(b, min(x, x + d * 0.16), y - 0.12, 0, max(x, x + d * 0.16), y + 0.12, H, "colombage")
    # Charpente : grosses poutres en travers, jambes de force, solives et plafond de planches.
    for x in posts[1:-1]:
        box(b, x - 0.16, -Y, H - 0.75, x + 0.16, Y, H - 0.40, "colombage")
        for y, d in ((Y, -1), (-Y, 1)):
            foot, top = Vector((x, y + d * 0.16, H - 1.75)), Vector((x, y + d * 1.15, H - 0.72))
            decor.prism(b, [foot + Vector((-0.07, 0, 0)), foot + Vector((0.07, 0, 0)), top + Vector((0.07, 0, 0)), top + Vector((-0.07, 0, 0))], Vector((0, d * 0.16, -0.02)), "colombage")
    for k in range(9):
        y = -Y + 0.8 + k * (2 * Y - 1.6) / 8
        box(b, -X, y - 0.07, H - 0.40, X, y + 0.07, H - 0.24, "colombage")
    box(b, -X, -Y, H - 0.24, X, Y, H - 0.1, "bois")
    # Porte à deux battants, au sud, sous une imposte.
    box(b, -1.1, -Y, 0, 1.1, -Y + 0.10, 2.75, "colombage")
    # Les battants sont un modèle à part : le jeu les ouvre au passage.
    box(b, -0.92, -Y + 0.10, 0, 0.92, -Y + 0.11, 2.5, "nuit")
    # Fenêtres : hautes sur les longs côtés, le jeu les éclaire selon l'heure.
    def pane(x0, y0, x1, y1):
        box(b, x0, y0, 1.55, x1, y1, 3.0, "colombage")
        along_x = (x1 - x0) > (y1 - y0)
        inner = -0.025 if (y0 > 0 if along_x else x0 > 0) else 0.025
        for i in range(2):
            for k in range(2):
                z0, z1 = 1.65 + k * 0.67, 2.22 + k * 0.68
                if along_x:
                    w = (x1 - x0 - 0.3) / 2
                    a = x0 + 0.1 + i * (w + 0.1)
                    box(b, a, y0 + inner, z0, a + w, y1 + inner, z1, "vitre")
                else:
                    w = (y1 - y0 - 0.3) / 2
                    a = y0 + 0.1 + i * (w + 0.1)
                    box(b, x0 + inner, a, z0, x1 + inner, a + w, z1, "vitre")
    for x in (-7.5, 7.5):
        pane(x - 0.6, Y - 0.08, x + 0.6, Y)
        pane(x - 0.6, -Y, x + 0.6, -Y + 0.08)
    for x in (-3.0, 3.0):
        pane(x - 0.6, -Y, x + 0.6, -Y + 0.08)
    pane(X - 0.08, 4.3, X, 5.5)
    pane(X - 0.08, -5.5, X, -4.3)
    # Cheminée, sur le mur est.
    fx = X
    for y0, y1 in ((-1.7, -1.05), (1.05, 1.7)):
        box(b, fx - 1.1, y0, 0, fx, y1, 1.7, "pierre")
    box(b, fx - 1.25, -1.85, 1.7, fx, 1.85, 1.95, "colombage")
    box(b, fx - 0.95, -1.5, 1.95, fx, 1.5, H - 0.1, "pierre")
    box(b, fx - 0.12, -1.05, 0, fx, 1.05, 1.7, "cendre")
    box(b, fx - 1.6, -1.8, 0, fx, 1.8, 0.07, "pierre_sombre")
    for k in range(4):
        y = -0.55 + k * 0.36
        cylinder(b, fx - 0.55 + rng.uniform(-0.08, 0.08), y, 0.10, 0.30, 0.09, "tronc", segments=6)
    # Un lit de braises ; les flammes sont des particules du jeu.
    for k in range(12):
        cylinder(b, fx - 0.55 + rng.uniform(-0.25, 0.25), rng.uniform(-0.75, 0.75), 0.07, rng.uniform(0.11, 0.17), rng.uniform(0.05, 0.10), "braise", segments=5, top_radius=0.02)
    # Au-dessus du feu : un crâne de cerf et ses bois.
    box(b, fx - 1.02, -0.22, 2.75, fx - 0.95, 0.22, 3.4, "bois")
    cylinder(b, fx - 1.12, 0, 2.85, 3.2, 0.10, "os", segments=6, top_radius=0.14)
    for d in (-1, 1):
        for a, c in (((0.08, 3.18), (0.42, 3.62)), ((0.42, 3.62), (0.40, 4.02)), ((0.42, 3.62), (0.74, 3.86)), ((0.24, 3.40), (0.18, 3.78))):
            decor.add_limb(b, Vector((fx - 1.1, d * a[0], a[1])), Vector((fx - 1.12, d * c[0], c[1])), 0.035, 0.012)
    # Tapis usé de la porte au fond.
    box(b, -1.0, -6.6, 0.0, 1.0, 4.6, 0.016, "tapis")
    for x in (-0.92, 0.84):
        box(b, x, -6.6, 0.0, x + 0.08, 4.6, 0.021, "or")
    # Bannières de la guilde.
    for x in (-5.0, 5.0):
        box(b, x - 0.42, Y - 0.23, 2.2, x + 0.42, Y - 0.20, 4.4, "toile_rouge")
        decor.prism(b, [Vector((x - 0.42, Y - 0.23, 2.2)), Vector((x + 0.42, Y - 0.23, 2.2)), Vector((x, Y - 0.23, 1.8))], Vector((0, 0.03, 0)), "toile_rouge")
        # Emblème : un hexagone et, dedans, une pointe tournée vers le haut.
        ring = [(math.sin(math.radians(60 * k)), math.cos(math.radians(60 * k))) for k in range(6)]
        for (ax, az), (cx, cz) in zip(ring, ring[1:] + ring[:1]):
            decor.prism(b, [Vector((x + px * r, Y - 0.245, 3.35 + pz * r)) for px, pz, r in ((ax, az, 0.27), (cx, cz, 0.27), (cx, cz, 0.33), (ax, az, 0.33))], Vector((0, 0.02, 0)), "or")
        decor.prism(b, [Vector((x + dx, Y - 0.245, 3.35 + dz)) for dx, dz in ((-0.13, -0.13), (0.0, -0.06), (0.13, -0.13), (0.0, 0.19))], Vector((0, 0.02, 0)), "or")
        box(b, x - 0.5, Y - 0.26, 4.38, x + 0.5, Y - 0.18, 4.46, "bois")
    return b.finish("hall_shell")


def table(seed, length):
    rng = random.Random(seed)
    b = Builder()
    h, w = length / 2, 0.46
    for k in range(4):
        y = -w + k * w / 2
        box(b, -h + rng.uniform(-0.03, 0.03), y + 0.006, 0.70, h + rng.uniform(-0.03, 0.03), y + w / 2 - 0.006, 0.76, rng.choice(("bois", "plancher_c")))
    for x in (-h + 0.3, h - 0.3):
        box(b, x - 0.05, -0.36, 0.0, x + 0.05, 0.36, 0.08, "colombage")
        box(b, x - 0.05, -0.07, 0.08, x + 0.05, 0.07, 0.70, "colombage")
    box(b, -h + 0.3, -0.03, 0.30, h - 0.3, 0.03, 0.38, "colombage")
    for side in (-1, 1):
        y = side * 0.86
        box(b, -h + 0.05, y - 0.16, 0.40, h - 0.05, y + 0.16, 0.45, "bois")
        for x in (-h + 0.3, h - 0.3):
            box(b, x - 0.04, y - 0.13, 0.0, x + 0.04, y + 0.13, 0.40, "colombage")
    # Un repas entamé : pain, jambon, écuelles, chopes, bougie.
    candle(b, 0.0, 0.03, 0.76, 0.13)
    cylinder(b, 0.0, 0.03, 0.76, 0.775, 0.06, "etain", segments=8)
    for k in range(int(length * 2)):
        x = -h + 0.3 + k * (length - 0.6) / max(1, int(length * 2) - 1)
        if abs(x) < 0.12:
            continue
        y = (0.27 if k % 2 else -0.27) + rng.uniform(-0.04, 0.04)
        kind = rng.randrange(4)
        if kind == 0:
            cylinder(b, x, y, 0.76, 0.785, 0.12, "etain", segments=8)
            cylinder(b, x, y, 0.785, 0.85, 0.07, "viande", segments=6, top_radius=0.04)
        elif kind == 1:
            cylinder(b, x, y, 0.76, 0.86, 0.095, "pain", segments=7, top_radius=0.05)
        elif kind == 2:
            add_mug(b, x, y, 0.76)
        else:
            cylinder(b, x, y, 0.76, 0.81, 0.09, "bois", segments=8, top_radius=0.11)
            cylinder(b, x, y, 0.80, 0.815, 0.095, "viande", segments=8)
    return b.finish("hall_table")


def add_mug(b, x, y, z):
    cylinder(b, x, y, z, z + 0.13, 0.052, "bois", segments=8, top_radius=0.046)
    cylinder(b, x, y, z + 0.025, z + 0.04, 0.055, "metal", segments=8)
    cylinder(b, x, y, z + 0.095, z + 0.11, 0.052, "metal", segments=8)
    cylinder(b, x, y, z + 0.13, z + 0.15, 0.044, "toile_creme", segments=7, top_radius=0.03)
    box(b, x + 0.045, y - 0.012, z + 0.03, x + 0.095, y + 0.012, z + 0.045, "bois")
    box(b, x + 0.08, y - 0.012, z + 0.03, x + 0.098, y + 0.012, z + 0.11, "bois")
    box(b, x + 0.045, y - 0.012, z + 0.095, x + 0.095, y + 0.012, z + 0.11, "bois")


def mug():
    """Chope tenue en main : l'anse dans le poing, à l'échelle des personnages du jeu."""
    b = Builder()
    add_mug(b, -0.085, 0.0, -0.07)
    obj = b.finish("mug")
    obj.scale = (1.35, 1.35, 1.35)
    decor.apply_scale(obj)
    return obj


def bar():
    """Comptoir de Marthe, contre le mur ouest : le client est en +X, les étagères en −X."""
    rng = random.Random(8)
    b = Builder()
    box(b, 0.75, -2.6, 0.0, 1.35, 2.6, 1.02, "bois")
    for k in range(7):
        y = -2.5 + k * 0.78
        box(b, 1.35, y, 0.08, 1.38, y + 0.62, 0.94, "plancher_c")
    box(b, 0.65, -2.75, 1.02, 1.50, 2.75, 1.10, "colombage")
    box(b, 1.40, -2.6, 0.12, 1.46, 2.6, 0.18, "or")
    for z in (1.15, 1.75, 2.35):
        box(b, -0.95, -2.5, z, -0.60, 2.5, z + 0.05, "colombage")
        y = -2.35
        while y < 2.35:
            r = rng.uniform(0.045, 0.07)
            h = rng.uniform(0.18, 0.32)
            mat = rng.choice(("verre_vert", "verre_ambre", "etain", "bois"))
            cylinder(b, -0.78, y, z + 0.05, z + 0.05 + h, r, mat, segments=6)
            if mat.startswith("verre"):
                cylinder(b, -0.78, y, z + 0.05 + h, z + 0.14 + h, r * 0.4, mat, segments=5)
            y += rng.uniform(0.17, 0.34)
    for y in (-2.5, 0.0, 2.5):
        box(b, -0.96, y - 0.04, 0, -0.60, y + 0.04, 2.7, "colombage")
    # Tonneaux couchés sous les étagères, robinets vers la salle.
    for y in (-1.85, -0.65, 0.65, 1.85):
        cylinder(b, -0.55, y, 0.12, 0.92, 0.36, "bois", segments=10)
        for z in (0.25, 0.75):
            cylinder(b, -0.55, y, z, z + 0.05, 0.375, "metal", segments=10)
    for y in (-1.9, -1.55, 0.9, 1.7):
        add_mug(b, 1.05, y, 1.10)
    candle(b, 1.1, 0.0, 1.10, 0.14)
    cylinder(b, 1.12, 2.3, 1.10, 1.24, 0.14, "pain", segments=7, top_radius=0.07)
    return b.finish("hall_bar")


def desk():
    """Bureau de la guilde : le registre d'Elwen, la plume, les sceaux, les casiers à dossiers."""
    rng = random.Random(3)
    b = Builder()
    box(b, -1.5, -0.35, 0.0, 1.5, 0.35, 0.98, "bois")
    box(b, -1.6, -0.45, 0.98, 1.6, 0.45, 1.06, "colombage")
    for k in range(3):
        x = -1.32 + k * 0.93
        box(b, x, -0.38, 0.15, x + 0.78, -0.35, 0.85, "plancher_c")
        box(b, x + 0.34, -0.395, 0.45, x + 0.44, -0.38, 0.55, "or")
    # Registre ouvert.
    for d in (-1, 1):
        x0, x1 = sorted((0.0, d * 0.30))
        box(b, x0, -0.22, 1.06, x1, 0.20, 1.10, "papier")
        for k in range(6):
            box(b, min(d * 0.04, d * 0.26), 0.13 - k * 0.05, 1.10, max(d * 0.04, d * 0.26), 0.14 - k * 0.05, 1.102, "encre")
    box(b, -0.32, -0.24, 1.055, 0.32, 0.22, 1.068, "tapis")
    cylinder(b, 0.52, 0.1, 1.06, 1.13, 0.05, "encre", segments=7)
    decor.add_limb(b, Vector((0.52, 0.1, 1.10)), Vector((0.66, 0.16, 1.42)), 0.006, 0.022)
    candle(b, -0.75, 0.08, 1.06, 0.18)
    for k in range(4):
        box(b, 0.95, -0.2 + k * 0.004, 1.06 + k * 0.03, 1.30, 0.15, 1.09 + k * 0.03, rng.choice(("papier", "toile_creme")))
    # Casiers, contre le mur derrière elle.
    box(b, -1.5, 1.42, 0.0, 1.5, 1.80, 0.10, "colombage")
    for i in range(6):
        x = -1.5 + i * 0.6
        box(b, x - 0.03 if i else x, 1.42, 0.1, x + 0.03, 1.80, 2.3, "colombage")
    for k in range(5):
        z = 0.1 + k * 0.55
        box(b, -1.5, 1.42, z - 0.02, 1.53, 1.80, z + 0.03, "colombage")
        if k == 4:
            continue
        for i in range(5):
            x = -1.44 + i * 0.6
            for j in range(rng.randrange(2, 6)):
                box(b, x + j * 0.085, 1.50, z + 0.03, x + j * 0.085 + 0.065, 1.76, z + rng.uniform(0.28, 0.44), rng.choice(("papier", "tapis", "volet", "bois", "toile_creme")))
    return b.finish("hall_desk")


BOARD_W, BOARD_H = 4.1, 2.5


def board():
    """Tableau de quêtes : liège usé, cadre de chêne, petit toit. Son centre est à l'origine, face à −Y."""
    b = Builder()
    w, h = BOARD_W / 2, BOARD_H / 2
    box(b, -w, 0.0, -h, w, 0.06, h, "liege")
    for z0, z1 in ((-h - 0.11, -h), (h, h + 0.11)):
        box(b, -w - 0.11, -0.05, z0, w + 0.11, 0.08, z1, "colombage")
    for x0, x1 in ((-w - 0.11, -w), (w, w + 0.11)):
        box(b, x0, -0.045, -h, x1, 0.08, h, "colombage")
    # L'enseigne est clouée sur le cadre : le plafond est juste au-dessus.
    box(b, -0.62, -0.085, h - 0.05, 0.62, -0.05, h + 0.15, "bois")
    box(b, -0.52, -0.10, h + 0.03, 0.52, -0.085, h + 0.07, "or")
    for x in (-w - 0.03, w - 0.03):
        box(b, x, 0.0, -h - 0.9, x + 0.12, 0.10, -h - 0.11, "colombage")
    return b.finish("hall_board")


def chandelier():
    """Roue de chariot suspendue, huit bougies."""
    b = Builder()
    n, r = 12, 0.85
    for i in range(n):
        a0, a1 = i / n * math.tau, (i + 1) / n * math.tau
        p = lambda a, k, z: Vector((math.cos(a) * k, math.sin(a) * k, z))
        decor.prism(b, [p(a0, r, 0), p(a1, r, 0), p(a1, r - 0.1, 0), p(a0, r - 0.1, 0)], Vector((0, 0, 0.08)), "colombage")
    for a in (0, 90):
        dx, dy = math.cos(math.radians(a)), math.sin(math.radians(a))
        decor.add_limb(b, Vector((-dx * 0.8, -dy * 0.8, 0.04)), Vector((dx * 0.8, dy * 0.8, 0.04)), 0.03, 0.03)
    for i in range(8):
        a = (i + 0.5) / 8 * math.tau
        candle(b, math.cos(a) * 0.80, math.sin(a) * 0.80, 0.08, 0.11)
    for i in range(3):
        a = i / 3 * math.tau
        decor.add_limb(b, Vector((math.cos(a) * 0.8, math.sin(a) * 0.8, 0.08)), Vector((0, 0, 0.9)), 0.012, 0.012)
    decor.add_limb(b, Vector((0, 0, 0.88)), Vector((0, 0, 1.7)), 0.015, 0.015)
    return b.finish("hall_chandelier")


MODELS = {
    "hall_shell": shell, "hall_door": door_leaf, "hall_table_long": lambda: table(2, 2.6), "hall_table_short": lambda: table(5, 1.7), "hall_bar": bar,
    "hall_desk": desk, "hall_board": board, "hall_chandelier": chandelier, "mug": mug,
}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    folder = os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Models", "Generated", "hall")
    for name, build in MODELS.items():
        if argv and name not in argv:
            continue
        decor.clear_scene()
        decor.export(build(), os.path.join(folder, name + ".glb"))


if __name__ == "__main__":
    main()
