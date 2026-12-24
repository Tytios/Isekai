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
    "tapis": ((0.150, 0.030, 0.034), 1.0), "papier": ((0.520, 0.440, 0.310), 1.0), "encre": ((0.020, 0.022, 0.035), 0.6), "chat": ((0.330, 0.150, 0.050), 1.0), "chat_sombre": ((0.210, 0.090, 0.032), 1.0),
    "sauge_seche": ((0.150, 0.165, 0.075), 1.0),
    "os": ((0.480, 0.440, 0.350), 1.0),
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


# Passage des cuisines, dans le mur ouest : de y0 à y1, haut de z.
KITCHEN = (3.05, 4.15, 2.30)


# Ce qui distingue une salle d'une autre : taille, poteaux des longs murs, fenêtres du nord, du sud et de l'est.
HALL = dict(name="hall_shell", size=(HALF_X, HALF_Y), posts=(-5.0, 0.0, 5.0), side_posts=2.5, north=(-7.5, 7.5), south=(-7.5, -3.0, 3.0, 7.5), east=((4.3, 5.5), (-5.5, -4.3)), guild=True)
TAVERN = dict(name="tavern_shell", size=(8.5, 6.5), posts=(-4.3, 0.0, 4.3), side_posts=2.3, north=(2.2,), south=(-6.4, 6.4), east=((3.4, 4.6), (-4.6, -3.4)), guild=False)


def shell(room=HALL):
    rng = random.Random(4)
    b = Builder()
    (X, Y), H = room["size"], HEIGHT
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
    k0, k1, kz = KITCHEN
    for x0, y0, x1, y1 in ((-X - t, Y, X + t, Y + t), (-X - t, -Y - t, X + t, -Y), (-X - t, -Y, -X, k0), (-X - t, k1, -X, Y), (X, -Y, X + t, Y)):
        box(b, x0, y0, -0.2, x1, y1, H + 0.1, "enduit")
    box(b, -X - t, k0, kz, -X, k1, H + 0.1, "enduit")
    # Montants et linteau du passage des cuisines, seuil de pierre usée.
    for y0, y1 in ((k0 - 0.14, k0 + 0.02), (k1 - 0.02, k1 + 0.14)):
        box(b, -X - t - 0.04, y0, 0, -X + 0.10, y1, kz + 0.02, "colombage")
    # Au-dessus, deux poteaux montent jusqu'au plafond : le pan de mur entre eux est un panneau à part.
    for y0, y1 in ((k0 - 0.14, k0 + 0.02), (k1 - 0.02, k1 + 0.14)):
        box(b, -X, y0, kz, -X + 0.10, y1, H, "colombage")
    box(b, -X - t - 0.06, k0 - 0.24, kz, -X + 0.13, k1 + 0.24, kz + 0.20, "colombage")
    box(b, -X - t, k0, -0.05, -X + 0.02, k1, 0.012, "pierre")
    # L'enseigne : une marmite au-dessus du linteau.
    cylinder(b, -X + 0.10, (k0 + k1) / 2, kz + 0.34, kz + 0.60, 0.13, "metal", segments=8, top_radius=0.17)
    cylinder(b, -X + 0.10, (k0 + k1) / 2, kz + 0.60, kz + 0.64, 0.19, "metal", segments=8)
    s = 0.06
    for x0, y0, x1, y1 in ((-X, Y - s, X, Y), (-X, -Y, -1.1, -Y + s), (1.1, -Y, X, -Y + s), (-X, -Y, -X + s, k0 - 0.14), (-X, k1 + 0.14, -X + s, Y), (X - s, -Y, X, Y)):
        box(b, x0, y0, 0, x1, y1, 0.8, "pierre_sombre")
        box(b, x0, y0 - (0.02 if y0 > 0 else 0), 0.8, x1, y1 + (0.02 if y1 < 0 else 0), 0.9, "colombage")
        box(b, x0, y0, 3.3, x1, y1, 3.5, "colombage")
    box(b, -X, k0 - 0.14, 3.3, -X + s, k1 + 0.14, 3.5, "colombage")
    posts = [-X + 0.12, *room["posts"], X - 0.12]
    for x in posts:
        for y, d in ((Y, -1), (-Y, 1)):
            if x == 0.0 and y < 0:
                continue
            box(b, x - 0.12, min(y, y + d * 0.16), 0, x + 0.12, max(y, y + d * 0.16), H, "colombage")
    for y in (-room["side_posts"], room["side_posts"]):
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
    for x in room["north"]:
        pane(x - 0.6, Y - 0.08, x + 0.6, Y)
    for x in room["south"]:
        pane(x - 0.6, -Y, x + 0.6, -Y + 0.08)
    for y0, y1 in room["east"]:
        pane(X - 0.08, y0, X, y1)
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
    if not room["guild"]:
        # Une taverne n'a qu'un paillasson.
        box(b, -0.8, -Y + 0.35, 0.0, 0.8, -Y + 1.35, 0.018, "chaume")
        return b.finish(room["name"])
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


def kitchen():
    """Les cuisines, vues par leur porte : l'origine est au milieu du passage, la pièce part vers −X.

    On n'y entre jamais : seul compte ce qui se voit de la salle, par-dessus les demi-battants.
    """
    rng = random.Random(12)
    b = Builder()
    x0, x1, y0, y1, h = -4.6, -0.3, -2.4, 2.4, 3.0
    for i in range(9):
        for k in range(10):
            box(b, x0 + i * 0.48, y0 + k * 0.48, -0.08, x0 + i * 0.48 + 0.465, y0 + k * 0.48 + 0.465, rng.uniform(-0.006, 0.004), rng.choice(("pierre", "pierre_sombre", "pierre")))
    for a in ((x0 - 0.2, y0, x0, y1), (x0, y0 - 0.2, x1, y0), (x0, y1, x1, y1 + 0.2)):
        box(b, a[0], a[1], -0.1, a[2], a[3], h, "enduit")
    # Côté salle, le mur du hall n'a qu'une face visible d'ici : on le double, de part et d'autre du passage.
    box(b, x1 - 0.04, y0, 0, x1 - 0.01, -0.70, h, "enduit")
    box(b, x1 - 0.04, 0.70, 0, x1 - 0.01, y1, h, "enduit")
    box(b, x0 - 0.2, y0 - 0.2, h, x1, y1 + 0.2, h + 0.1, "bois")
    for y in (-1.6, 0.0, 1.6):
        box(b, x0, y - 0.07, h - 0.18, x1, y + 0.07, h, "colombage")
    # Le grand fourneau, face à la porte : foyer rouge, marmites, hotte.
    box(b, x0, -1.15, 0, x0 + 0.85, 1.15, 0.86, "pierre")
    box(b, x0 - 0.02, -1.20, 0.86, x0 + 0.92, 1.20, 0.94, "pierre_sombre")
    box(b, x0 + 0.80, -0.42, 0.14, x0 + 0.86, 0.42, 0.62, "nuit")
    for k in range(9):
        cylinder(b, x0 + 0.86, -0.34 + k * 0.085, 0.16, 0.22 + rng.uniform(0, 0.12), 0.055, "braise", segments=5, top_radius=0.02)
    for y, r, z in ((-0.62, 0.24, 0.34), (0.10, 0.20, 0.26), (0.72, 0.27, 0.38)):
        cylinder(b, x0 + 0.45, y, 0.94, 0.94 + z, r * 0.86, "metal", segments=9, top_radius=r)
        cylinder(b, x0 + 0.45, y, 0.94 + z - 0.02, 0.96 + z, r * 0.9, "viande", segments=9)
    decor.add_limb(b, Vector((x0 + 0.45, 0.72, 1.30)), Vector((x0 + 0.66, 0.62, 1.72)), 0.018, 0.018)
    decor.prism(b, [Vector((x0, -1.25, 1.95)), Vector((x0 + 0.95, -1.25, 1.95)), Vector((x0 + 0.40, -1.25, h)), Vector((x0, -1.25, h))], Vector((0, 2.5, 0)), "enduit")
    box(b, x0, -1.30, 1.88, x0 + 1.0, 1.30, 1.97, "colombage")
    # Le billot au milieu, un peu de côté : on tourne autour.
    box(b, -3.0, 0.95, 0.72, -1.7, 1.75, 0.84, "bois")
    for x in (-2.9, -1.86):
        for y in (1.02, 1.60):
            box(b, x, y, 0, x + 0.08, y + 0.08, 0.72, "colombage")
    cylinder(b, -2.7, 1.3, 0.84, 0.98, 0.13, "pain", segments=7, top_radius=0.07)
    cylinder(b, -2.45, 1.52, 0.84, 0.96, 0.11, "pain", segments=7, top_radius=0.06)
    box(b, -2.22, 1.12, 0.84, -1.84, 1.42, 0.875, "plancher_c")
    cylinder(b, -2.02, 1.27, 0.875, 0.96, 0.08, "viande", segments=6, top_radius=0.05)
    # Étagères, pots et assiettes contre le mur du fond de la vue.
    for z in (1.25, 1.75):
        box(b, -3.5, y0, z, -0.9, y0 + 0.30, z + 0.04, "colombage")
        x = -3.4
        while x < -1.05:
            r, tall = rng.uniform(0.06, 0.10), rng.uniform(0.10, 0.24)
            cylinder(b, x, y0 + 0.16, z + 0.04, z + 0.04 + tall, r, rng.choice(("etain", "bois", "verre_vert", "pierre")), segments=7, top_radius=r * rng.uniform(0.7, 1.05))
            x += r + rng.uniform(0.10, 0.20)
    box(b, -3.4, y0, 0.78, -1.0, y0 + 0.62, 0.86, "bois")
    for x in (-3.35, -1.13):
        box(b, x, y0 + 0.02, 0, x + 0.08, y0 + 0.58, 0.78, "colombage")
    # Jambons, saucissons et bouquets pendus à la poutre du milieu.
    for x, r, long, mat in ((-3.3, 0.11, 0.42, "viande"), (-2.8, 0.05, 0.40, "viande"), (-2.45, 0.09, 0.30, "sauge_seche"), (-2.0, 0.12, 0.40, "viande"), (-1.5, 0.09, 0.32, "sauge_seche")):
        cylinder(b, x, 0.0, h - 0.18 - 0.16, h - 0.18, 0.008, "bois", segments=4)
        cylinder(b, x, 0.0, h - 0.34 - long, h - 0.34, r, mat, segments=7, top_radius=r * 0.35)
    # Tonneau et sacs, dans le coin.
    cylinder(b, -4.1, 1.95, 0, 0.82, 0.32, "bois", segments=10)
    for z in (0.16, 0.62):
        cylinder(b, -4.1, 1.95, z, z + 0.05, 0.335, "metal", segments=10)
    for x, y in ((-4.15, -1.95), (-3.72, -1.98)):
        cylinder(b, x, y, 0, 0.42, 0.24, "toile_creme", segments=7, top_radius=0.17)
        cylinder(b, x, y, 0.42, 0.52, 0.07, "toile_creme", segments=6, top_radius=0.12)
    return b.finish("hall_kitchen")


def kitchen_leaf():
    """Demi-battant de cuisine : on voit passer les têtes au-dessus et les pieds dessous."""
    b = Builder()
    for k in range(4):
        x = 0.02 + k * 0.128
        top = 1.42 + 0.10 * math.sin(math.pi * (k + 0.5) / 4)
        box(b, x, -0.018, 0.42, x + 0.118, 0.018, top, "bois" if k % 2 else "plancher_c")
    for z in (0.52, 1.24):
        box(b, 0.0, -0.032, z, 0.53, 0.032, z + 0.09, "colombage")
    for y in (-0.036, 0.036):
        box(b, 0.42, y - 0.004, 0.92, 0.52, y + 0.004, 1.16, "or")
    return b.finish("hall_kitchen_leaf")


TOP = 0.76  # hauteur de toutes les tables


def candlestick(b, x, y):
    candle(b, x, y, TOP, 0.13)
    cylinder(b, x, y, TOP, TOP + 0.015, 0.06, "etain", segments=8)


def table(seed, length):
    """Longue table et ses deux bancs. Nue : le jeu pose devant chacun ce qu'il a commandé."""
    rng = random.Random(seed)
    b = Builder()
    h, w = length / 2, 0.46
    for k in range(4):
        y = -w + k * w / 2
        box(b, -h + rng.uniform(-0.03, 0.03), y + 0.006, 0.70, h + rng.uniform(-0.03, 0.03), y + w / 2 - 0.006, TOP, rng.choice(("bois", "plancher_c")))
    for x in (-h + 0.3, h - 0.3):
        box(b, x - 0.05, -0.36, 0.0, x + 0.05, 0.36, 0.08, "colombage")
        box(b, x - 0.05, -0.07, 0.08, x + 0.05, 0.07, 0.70, "colombage")
    box(b, -h + 0.3, -0.03, 0.30, h - 0.3, 0.03, 0.38, "colombage")
    for side in (-1, 1):
        y = side * 0.86
        box(b, -h + 0.05, y - 0.16, 0.40, h - 0.05, y + 0.16, 0.45, "bois")
        for x in (-h + 0.3, h - 0.3):
            box(b, x - 0.04, y - 0.13, 0.0, x + 0.04, y + 0.13, 0.40, "colombage")
    candlestick(b, 0.0, 0.03)
    return b.finish("hall_table")


def chair(b, x, y, yaw):
    """Chaise paysanne tournée vers la table (yaw : direction du dossier, en degrés)."""
    a = math.radians(yaw)
    back, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
    at = Vector((x, y, 0))
    p = lambda u, v, z: at + side * u + back * v + Vector((0, 0, z))
    slab = lambda u0, u1, v0, v1, z0, z1, mat: decor.prism(b, [p(u0, v0, z0), p(u1, v0, z0), p(u1, v1, z0), p(u0, v1, z0)], Vector((0, 0, z1 - z0)), mat)
    slab(-0.21, 0.21, -0.20, 0.20, 0.41, 0.45, "bois")
    for u in (-0.17, 0.17):
        decor.add_limb(b, p(u, -0.16, 0.42), p(u * 1.12, -0.19, 0.0), 0.022, 0.018)
        decor.add_limb(b, p(u, 0.18, 0.90), p(u * 1.12, 0.21, 0.0), 0.024, 0.020)
    for z in (0.60, 0.78):
        slab(-0.17, 0.17, 0.165, 0.190, z, z + 0.09, "plancher_c")


def round_table(seed, radius, chairs):
    """Table ronde sur un pied, entourée de chaises : on y joue aux dés, on y refait le monde."""
    rng = random.Random(seed)
    b = Builder()
    cylinder(b, 0, 0, 0.70, TOP, radius, "bois", segments=16)
    cylinder(b, 0, 0, TOP, TOP + 0.004, radius * 0.86, "plancher_c", segments=16)
    cylinder(b, 0, 0, 0.69, 0.735, radius + 0.012, "colombage", segments=16)
    cylinder(b, 0, 0, 0.05, 0.70, 0.085, "colombage", segments=8, top_radius=0.065)
    for k in range(4):
        a = math.radians(45 + 90 * k)
        decor.add_limb(b, Vector((0, 0, 0.16)), Vector((math.cos(a) * 0.42, math.sin(a) * 0.42, 0.03)), 0.055, 0.035)
    for k in range(chairs):
        a = 360 * k / chairs - 90
        d = radius + 0.36
        chair(b, math.cos(math.radians(a)) * d, math.sin(math.radians(a)) * d, a + rng.uniform(-6, 6))
    candlestick(b, 0.02, 0.0)
    return b.finish("hall_table_round")


def square_table(seed, half, chairs):
    """Table carrée ; chairs : côtés garnis d'une chaise (0 = vers la porte, puis en tournant)."""
    rng = random.Random(seed)
    b = Builder()
    n = 4
    for k in range(n):
        y = -half + k * 2 * half / n
        box(b, -half, y + 0.004, 0.70, half, y + 2 * half / n - 0.004, TOP, rng.choice(("bois", "plancher_c", "plancher_b")))
    box(b, -half + 0.05, -half + 0.05, 0.62, half - 0.05, half - 0.05, 0.70, "colombage")
    for x in (-1, 1):
        for y in (-1, 1):
            cx, cy = x * (half - 0.07), y * (half - 0.07)
            box(b, cx - 0.035, cy - 0.035, 0, cx + 0.035, cy + 0.035, 0.66, "colombage")
    for k in chairs:
        a = 90 * k - 90
        d = half + 0.36
        chair(b, math.cos(math.radians(a)) * d, math.sin(math.radians(a)) * d, a + rng.uniform(-5, 5))
    if len(chairs) > 1:
        candlestick(b, 0.0, 0.0)
    else:
        candlestick(b, half - 0.12, half - 0.14)
    return b.finish("hall_table_square")


def stool():
    """Tabouret de comptoir (80 cm), un barreau pour les pieds."""
    b = Builder()
    cylinder(b, 0, 0, 0.755, 0.80, 0.19, "bois", segments=12)
    for k in range(4):
        a = math.radians(45 + 90 * k)
        decor.add_limb(b, Vector((math.cos(a) * 0.12, math.sin(a) * 0.12, 0.76)), Vector((math.cos(a) * 0.21, math.sin(a) * 0.21, 0.0)), 0.026, 0.022)
        c = math.radians(135 + 90 * k)
        decor.add_limb(b, Vector((math.cos(a) * 0.18, math.sin(a) * 0.18, 0.25)), Vector((math.cos(c) * 0.18, math.sin(c) * 0.18, 0.25)), 0.014, 0.014)
    return b.finish("hall_stool")


def tray():
    """Plateau de la serveuse : l'origine est au creux de la paume."""
    b = Builder()
    cylinder(b, 0, 0, 0.0, 0.014, 0.21, "bois", segments=16)
    cylinder(b, 0, 0, 0.014, 0.018, 0.195, "plancher_c", segments=16)
    for k in range(16):
        a0, a1 = k / 16 * math.tau, (k + 1) / 16 * math.tau
        q = lambda a, r: Vector((math.cos(a) * r, math.sin(a) * r, 0.0))
        decor.prism(b, [q(a0, 0.215), q(a1, 0.215), q(a1, 0.200), q(a0, 0.200)], Vector((0, 0, 0.034)), "colombage")
    return b.finish("tray")


def cloth():
    b = Builder()
    decor.prism(b, [Vector((-0.10, -0.07, 0)), Vector((0.09, -0.08, 0)), Vector((0.11, 0.06, 0)), Vector((-0.07, 0.08, 0))], Vector((0.01, 0, 0.018)), "toile_creme")
    decor.prism(b, [Vector((-0.06, -0.05, 0.018)), Vector((0.07, -0.04, 0.018)), Vector((0.05, 0.05, 0.018))], Vector((0, 0.01, 0.014)), "toile_creme")
    return b.finish("cloth")


def plate(b, r=0.12):
    cylinder(b, 0, 0, 0, 0.012, r * 0.72, "etain", segments=12)
    cylinder(b, 0, 0, 0.012, 0.024, r * 0.72, "etain", segments=12, top_radius=r)


def meal():
    """Une assiette bien remplie : cuisse rôtie, pain, pomme de terre."""
    b = Builder()
    plate(b, 0.135)
    decor.add_limb(b, Vector((-0.055, -0.01, 0.050)), Vector((0.025, 0.015, 0.050)), 0.040, 0.028, 7)
    decor.add_limb(b, Vector((0.025, 0.015, 0.050)), Vector((0.085, 0.032, 0.060)), 0.012, 0.010)
    cylinder(b, 0.045, -0.055, 0.024, 0.060, 0.034, "pain", segments=7, top_radius=0.018)
    cylinder(b, -0.03, 0.065, 0.024, 0.055, 0.026, "toile_creme", segments=6, top_radius=0.014)
    for f in list(b.bm.faces):
        if f.material_index == b.slot("tronc"):
            f.material_index = b.slot("viande")
    return b.finish("meal")


def meal_empty():
    b = Builder()
    plate(b, 0.135)
    decor.add_limb(b, Vector((-0.045, -0.02, 0.032)), Vector((0.045, 0.02, 0.032)), 0.010, 0.008)
    for f in list(b.bm.faces):
        if f.material_index == b.slot("tronc"):
            f.material_index = b.slot("os")
    cylinder(b, 0.03, -0.045, 0.024, 0.034, 0.014, "pain", segments=5)
    return b.finish("meal_empty")


def stew(full=True):
    b = Builder()
    cylinder(b, 0, 0, 0, 0.012, 0.055, "bois", segments=10)
    cylinder(b, 0, 0, 0.012, 0.075, 0.060, "bois", segments=10, top_radius=0.108)
    cylinder(b, 0, 0, 0.0755, 0.0765, 0.096, "viande" if full else "colombage", segments=10)
    if full:
        for x, y, mat in ((0.03, 0.02, "pain"), (-0.04, 0.03, "mousse"), (-0.01, -0.045, "pain"), (0.05, -0.03, "toile_creme")):
            cylinder(b, x, y, 0.074, 0.088, 0.017, mat, segments=5, top_radius=0.010)
    decor.add_limb(b, Vector((0.02, 0.0, 0.080)), Vector((0.135, 0.075, 0.125)), 0.008, 0.007)
    return b.finish("stew" if full else "stew_empty")


def bottle():
    """Bouteille entamée et son gobelet."""
    b = Builder()
    cylinder(b, 0, 0, 0, 0.17, 0.042, "verre_vert", segments=9)
    cylinder(b, 0, 0, 0.17, 0.215, 0.042, "verre_vert", segments=9, top_radius=0.016)
    cylinder(b, 0, 0, 0.215, 0.275, 0.016, "verre_vert", segments=7)
    cylinder(b, 0, 0, 0.05, 0.12, 0.0435, "papier", segments=9)
    cylinder(b, 0.105, -0.02, 0, 0.075, 0.028, "etain", segments=8, top_radius=0.034)
    return b.finish("bottle")


def mug_table(full):
    """Chope posée ; vide, elle n'a plus de mousse."""
    b = Builder()
    if full:
        add_mug(b, 0, 0, 0)
    else:
        cylinder(b, 0, 0, 0, 0.13, 0.052, "bois", segments=8, top_radius=0.046)
        for z in (0.025, 0.095):
            cylinder(b, 0, 0, z, z + 0.015, 0.0545, "metal", segments=8)
        cylinder(b, 0, 0, 0.1305, 0.1315, 0.036, "nuit", segments=8)
        box(b, 0.045, -0.012, 0.03, 0.095, 0.012, 0.045, "bois")
        box(b, 0.08, -0.012, 0.03, 0.098, 0.012, 0.11, "bois")
        box(b, 0.045, -0.012, 0.095, 0.095, 0.012, 0.11, "bois")
    obj = b.finish("mug_full" if full else "mug_empty")
    obj.scale = (1.2, 1.2, 1.2)
    decor.apply_scale(obj)
    return obj


def belongings(kind):
    """Ce que les gens posent à côté d'eux sur la table."""
    b = Builder()
    if kind == "book":
        for d in (-1, 1):
            x0, x1 = sorted((0, d * 0.13))
            box(b, x0, -0.09, 0.006, x1, 0.09, 0.024, "papier")
            for k in range(5):
                box(b, min(d * 0.02, d * 0.115), 0.055 - k * 0.028, 0.024, max(d * 0.02, d * 0.115), 0.061 - k * 0.028, 0.0245, "encre")
        box(b, -0.14, -0.10, 0, 0.14, 0.10, 0.006, "tapis")
    elif kind == "pouch":
        cylinder(b, 0, 0, 0, 0.055, 0.045, "pain", segments=9, top_radius=0.058)
        cylinder(b, 0, 0, 0.055, 0.095, 0.058, "pain", segments=9, top_radius=0.018)
        cylinder(b, 0, 0, 0.095, 0.125, 0.018, "pain", segments=9, top_radius=0.036)
        cylinder(b, 0, 0, 0.088, 0.100, 0.024, "toile_rouge", segments=9)
        for x, y in ((0.09, 0.02), (0.075, -0.04), (0.105, -0.015)):
            cylinder(b, x, y, 0, 0.006, 0.014, "or", segments=8)
    elif kind == "helmet":
        cylinder(b, 0, 0, 0, 0.09, 0.105, "metal", segments=12, top_radius=0.100)
        cylinder(b, 0, 0, 0.09, 0.155, 0.100, "metal", segments=12, top_radius=0.062)
        cylinder(b, 0, 0, 0.155, 0.185, 0.062, "metal", segments=12, top_radius=0.010)
        cylinder(b, 0, 0, 0, 0.018, 0.112, "or", segments=12)
        box(b, -0.012, -0.118, -0.0, 0.012, -0.095, 0.10, "or")
        for x in (-0.045, 0.045):
            box(b, x - 0.028, -0.110, 0.055, x + 0.028, -0.092, 0.072, "nuit")
    else:  # dés et cartes
        for k, (x, y) in enumerate(((-0.05, 0.02), (0.0, -0.03), (0.055, 0.03))):
            box(b, x - 0.013, y - 0.013, 0, x + 0.013, y + 0.013, 0.026, "os")
            box(b, x - 0.003, y - 0.003, 0.026, x + 0.003, y + 0.003, 0.0265, "encre")
        for k in range(3):
            box(b, -0.12 + k * 0.035, 0.07 + k * 0.006, k * 0.0015, -0.07 + k * 0.035, 0.145 + k * 0.006, 0.0015 + k * 0.0015, "papier")
    return b.finish(kind)


def podium():
    """Petite estrade du barde, un tonneau pour s'asseoir et une chope à ses pieds pour les pièces."""
    b = Builder()
    cylinder(b, 0, 0, 0, 0.16, 1.15, "colombage", segments=14)
    cylinder(b, 0, 0, 0.16, 0.20, 1.10, "bois", segments=14)
    cylinder(b, 0, 0, 0.20, 0.206, 0.85, "tapis", segments=14)
    for x, y in ((-0.62, 0.55), (0.66, 0.50)):
        cylinder(b, x, y, 0.20, 0.74, 0.21, "bois", segments=10, top_radius=0.20)
        for z in (0.30, 0.60):
            cylinder(b, x, y, z, z + 0.04, 0.218, "metal", segments=10)
        candle(b, x, y, 0.74, 0.14)
    cylinder(b, 0.45, -0.62, 0.206, 0.24, 0.12, "etain", segments=10, top_radius=0.15)
    for x, y in ((0.42, -0.64), (0.48, -0.60), (0.46, -0.66)):
        cylinder(b, x, y, 0.236, 0.245, 0.02, "or", segments=7)
    return b.finish("hall_podium")


def lute():
    """Luth du barde : couché en travers du torse, le manche vers sa gauche (+X). Origine au centre de la caisse."""
    b = Builder()
    n = 14
    outline = []
    for i in range(n):
        a = i / n * math.tau
        r = 0.135 * (1 - 0.18 * math.cos(a))
        outline.append(Vector((math.cos(a) * r * 1.25, 0, math.sin(a) * r)))
    decor.prism(b, [p + Vector((0, -0.035, 0)) for p in outline], Vector((0, 0.010, 0)), "coupe")
    decor.prism(b, [p * 0.98 + Vector((0, -0.025, 0)) for p in outline], Vector((0, 0.040, 0)), "bois")
    decor.prism(b, [p * 0.72 + Vector((0, 0.015, 0)) for p in outline], Vector((0, 0.035, 0)), "bois")
    ring = [Vector((math.cos(i / 10 * math.tau) * 0.034 + 0.01, -0.0365, math.sin(i / 10 * math.tau) * 0.034)) for i in range(10)]
    decor.prism(b, ring, Vector((0, 0.002, 0)), "nuit")
    box(b, 0.12, -0.036, -0.020, 0.46, -0.012, 0.020, "colombage")
    decor.prism(b, [Vector((0.46, -0.036, -0.024)), Vector((0.46, -0.036, 0.024)), Vector((0.56, -0.010, 0.030)), Vector((0.56, -0.010, -0.030))], Vector((0, 0.018, 0)), "colombage")
    for k in range(4):
        z = -0.012 + k * 0.008
        box(b, -0.09, -0.040, z - 0.0008, 0.47, -0.0385, z + 0.0008, "toile_creme")
    box(b, -0.10, -0.042, -0.030, -0.085, -0.035, 0.030, "colombage")
    return b.finish("lute")


def cat():
    """Le chat de la guilde, roulé en boule devant l'âtre."""
    b = Builder()

    def ball(x, y, z, rx, ry, rz, mat, sub=2):
        ico = decor.bmesh.new()
        decor.bmesh.ops.create_icosphere(ico, subdivisions=sub, radius=1.0)
        b.merge(ico, lambda f: mat, lambda co: Vector((x + co.x * rx, y + co.y * ry, max(0.0, z + co.z * rz))))
        ico.free()
    ball(0, 0, 0.075, 0.19, 0.155, 0.095, "chat")
    ball(0.05, 0.03, 0.10, 0.12, 0.10, 0.085, "chat")
    ball(-0.115, -0.105, 0.065, 0.068, 0.064, 0.058, "chat")
    for d in (-1, 1):
        x, y = -0.115 + d * 0.030, -0.095 - d * 0.012
        decor.prism(b, [Vector((x - 0.020, y, 0.105)), Vector((x + 0.020, y, 0.105)), Vector((x, y + 0.004, 0.155))], Vector((0, 0.016, 0)), "chat_sombre")
    ball(-0.150, -0.150, 0.050, 0.022, 0.020, 0.018, "toile_creme", 1)
    path = [Vector((0.15, 0.06, 0.05)), Vector((0.21, -0.03, 0.045)), Vector((0.17, -0.13, 0.04)), Vector((0.06, -0.185, 0.04)), Vector((-0.05, -0.185, 0.04))]
    for i, (p, q) in enumerate(zip(path, path[1:])):
        decor.add_limb(b, p, q, 0.036 - i * 0.003, 0.034 - i * 0.004, 6)
    for f in list(b.bm.faces):
        if f.material_index == b.slot("tronc"):
            f.material_index = b.slot("chat_sombre")
    return b.finish("cat")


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
    for y in (-2.45, -2.30, 0.30):
        add_mug(b, 0.86, y, 1.10)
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
    "hall_shell": shell, "tavern_shell": lambda: shell(TAVERN), "hall_table_banquet": lambda: table(11, 2.9), "hall_kitchen": kitchen, "hall_kitchen_leaf": kitchen_leaf, "hall_door": door_leaf, "hall_table_long": lambda: table(2, 2.6), "hall_table_short": lambda: table(5, 1.7),
    "hall_table_round": lambda: round_table(6, 0.62, 4), "hall_table_square": lambda: square_table(7, 0.48, (0, 1, 2, 3)), "hall_table_corner": lambda: square_table(9, 0.36, (0,)),
    "hall_stool": stool, "hall_podium": podium, "hall_bar": bar,
    "hall_desk": desk, "hall_board": board, "hall_chandelier": chandelier, "mug": mug,
    "tray": tray, "cloth": cloth, "meal": meal, "meal_empty": meal_empty, "stew": stew, "stew_empty": lambda: stew(False), "bottle": bottle, "mug_full": lambda: mug_table(True), "mug_empty": lambda: mug_table(False),
    "book": lambda: belongings("book"), "coin_pouch": lambda: belongings("pouch"), "helmet": lambda: belongings("helmet"), "dice": lambda: belongings("dice"), "lute": lute, "cat": cat,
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
