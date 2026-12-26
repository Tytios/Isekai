"""Ce qui change dans un village : ses chantiers (avant, pendant, après) et ses fêtes de saison (notes de conception §11).

Ici, une unité vaut un mètre du jeu : ces modèles se posent sans mise à l'échelle. Façade vers +Y, Z en haut.

Usage : blender -b -P generer_village_vivant.py -- [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_taverne as taverne  # noqa: E402
from generer_decor import Builder, add_flower, add_rock, box, cylinder, prism  # noqa: E402
from mathutils import Vector  # noqa: E402

GENERATED = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated", "living")
rod = taverne.rod
decor.PALETTE.update({
    "charbon": ((0.028, 0.025, 0.027), 1.0), "bois_neuf": ((0.300, 0.205, 0.120), 1.0), "terre_noire": ((0.060, 0.042, 0.030), 1.0),
    "vase": ((0.070, 0.066, 0.045), 0.5), "chou": ((0.130, 0.200, 0.085), 1.0), "courge": ((0.420, 0.170, 0.035), 0.9), "epi": ((0.420, 0.300, 0.110), 1.0),
    "neige_tas": ((0.560, 0.600, 0.680), 1.0), "ruban_bleu": ((0.050, 0.120, 0.300), 1.0), "ruban_vert": ((0.080, 0.170, 0.075), 1.0), "ruban_or": ((0.450, 0.290, 0.070), 1.0),
    "osier": ((0.250, 0.170, 0.090), 1.0), "pain": ((0.380, 0.220, 0.090), 1.0),
})


def rocks(b, spots, seed, mats=("pierre", "pierre_sombre", "roche"), squash=0.75):
    rng = random.Random(seed)
    for k, (x, y, z, size) in enumerate(spots):
        add_rock(b, Vector((x, y, z)), size, rng, mat=mats[k % len(mats)], squash=squash)


def wall(b, x0, x1, y0, y1, heights, rng):
    """Mur de moellons à l'arête brisée : une hauteur par tronçon."""
    n = len(heights)
    for k, h in enumerate(heights):
        if h <= 0:
            continue
        a, c = k / n, (k + 1) / n
        if abs(x1 - x0) > abs(y1 - y0):
            xa, xb, ya, yb = x0 + (x1 - x0) * a, x0 + (x1 - x0) * c, y0, y1
        else:
            xa, xb, ya, yb = x0, x1, y0 + (y1 - y0) * a, y0 + (y1 - y0) * c
        z = 0
        while z < h - .05:
            t = min(rng.uniform(.26, .36), h - z)
            j = rng.uniform(-.035, .035)
            box(b, xa + j, ya + j, z, xb + j, yb + j, z + t, "pierre_sombre" if rng.random() < .3 else "pierre")
            z += t


W, D = 6.4, 5.4  # Emprise de la maison à rebâtir.


def base(b, seed, broken):
    rng = random.Random(seed)
    x, y, t = W / 2, D / 2, .38
    front = [1.0, .8, .5, 0, .35, .9, 1.3] if broken else [.9, .9, .9, 0, .9, .9, .9]
    back = [1.7, 2.2, 1.9, 1.2, .8, .5, .9] if broken else [.9] * 7
    side = [2.0, 1.4, .9, .6, .9] if broken else [.9] * 5
    other = [.8, .4, .3, .7, 1.2] if broken else [.9] * 5
    wall(b, -x, x, y - t, y, front, rng)
    wall(b, -x, x, -y, -y + t, back, rng)
    wall(b, -x, -x + t, -y + t, y - t, side, rng)
    wall(b, x - t, x, -y + t, y - t, other, rng)
    box(b, -x + t, -y + t, 0, x - t, y - t, .05, "terre_noire")


def house_ruin():
    """Une maison brûlée il y a longtemps : murs bas, poutres noires, la cheminée encore debout, l'herbe dedans."""
    b = Builder()
    rng = random.Random(4)
    base(b, 4, True)
    # La cheminée a tenu.
    box(b, -.75, -D / 2 - .30, 0, .75, -D / 2 + .5, 2.0, "pierre_sombre")
    box(b, -.5, -D / 2 - .18, 2.0, .5, -D / 2 + .38, 3.7, "pierre")
    box(b, -.38, -D / 2 + .42, .15, .38, -D / 2 + .52, .95, "charbon")
    # Charpente tombée.
    rod(b, (-2.7, -1.9, 1.9), (1.2, 1.5, .15), .13, "charbon")
    rod(b, (2.7, -2.3, .85), (-.6, .9, .14), .12, "charbon")
    rod(b, (-1.9, 2.2, .75), (2.3, -.3, .22), .11, "colombage")
    rod(b, (2.75, 2.2, 0), (2.62, 2.1, 2.3), .13, "charbon", r1=.05)
    rod(b, (-2.8, 2.25, 0), (-2.9, 2.3, 1.7), .13, "charbon", r1=.04)
    rocks(b, [(rng.uniform(-2.6, 2.6), rng.uniform(-1.9, 1.9), .05, rng.uniform(.12, .30)) for _ in range(22)], 5)
    rocks(b, [(1.6, 3.2, 0, .32), (2.2, 3.0, 0, .22), (3.7, .8, 0, .30), (3.9, 1.3, 0, .18), (-3.6, -1.1, 0, .24)], 6)
    for k in range(16):
        x, y = rng.uniform(-2.7, 2.7), rng.uniform(-2.0, 2.1)
        for j in range(4):
            a = rng.uniform(0, math.tau)
            rod(b, (x, y, .03), (x + math.cos(a) * .12, y + math.sin(a) * .12, rng.uniform(.30, .60)), .025, "mousse" if j % 2 else "herbe", r1=.004, sides=4)
    for x, y in ((-1.7, .5), (-1.2, .9), (.6, 1.6), (1.9, -.9)):
        add_flower(b, Vector((x, y, .05)), "fleur_blanche", rng)
    return b.finish("house_ruin")


def planks(b, x, y, z, long, wide, count, rng, along=True):
    """Pile de planches neuves."""
    for k in range(count):
        for j in range(3):
            o = (j - 1) * wide / 3 + rng.uniform(-.02, .02)
            s = rng.uniform(-.08, .08)
            x0, x1, y0, y1 = x - long / 2 + s, x + long / 2 + s, y + o - wide / 7, y + o + wide / 7
            if not along:
                x0, x1, y0, y1 = x + o - wide / 7, x + o + wide / 7, y - long / 2 + s, y + long / 2 + s
            box(b, x0, y0, z + k * .075, x1, y1, z + k * .075 + .06, "bois_neuf" if (k + j) % 3 else "bois")


def house_site():
    """La même, en chantier : le soubassement relevé, la charpente debout, l'échafaudage, les planches."""
    b = Builder()
    rng = random.Random(9)
    base(b, 9, False)
    x, y = W / 2 - .2, D / 2 - .2
    top = 3.0
    for px in (-x, -x / 3, x / 3, x):
        for py in (-y, y):
            box(b, px - .10, py - .10, .9, px + .10, py + .10, top, "bois_neuf")
    for py in (-y, y):
        box(b, -x - .2, py - .11, top, x + .2, py + .11, top + .2, "bois_neuf")
        box(b, -x, py - .07, 1.9, x, py + .07, 2.04, "bois_neuf")
    for px in (-x, x):
        box(b, px - .11, -y - .2, top + .2, px + .11, y + .2, top + .38, "bois_neuf")
        rod(b, (px, -y, 1.0), (px, -y * .3, top), .07, "bois_neuf")
        rod(b, (px, y, 1.0), (px, y * .3, top), .07, "bois_neuf")
    # Trois fermes sur quatre : le toit commence.
    ridge = top + 2.3
    for px in (-x, -x / 3, x / 3):
        rod(b, (px, -y - .35, top + .15), (px, 0, ridge), .09, "bois_neuf")
        rod(b, (px, y + .35, top + .15), (px, 0, ridge), .09, "bois_neuf")
        box(b, px - .07, -y * .55, top + .95, px + .07, y * .55, top + 1.09, "bois_neuf")
    rod(b, (-x - .3, 0, ridge), (x / 3 + .4, 0, ridge), .09, "bois_neuf")
    # Échafaudage devant.
    for px in (-3.0, -.9, 1.2):
        for py in (3.05, 3.95):
            rod(b, (px, py, 0), (px, py, 3.3), .055, "tronc")
        rod(b, (px, 3.0, 1.95), (px, 4.0, 1.95), .05, "tronc")
    box(b, -3.3, 3.1, 1.98, 1.5, 3.42, 2.05, "bois")
    box(b, -3.3, 3.5, 1.98, 1.5, 3.86, 2.05, "bois")
    rod(b, (-3.0, 3.98, .1), (1.2, 3.98, 1.9), .045, "tronc")
    for s in (-.2, .2):
        rod(b, (2.1 + s, 4.5, 0), (2.1 + s, 3.35, 2.5), .04, "bois")
    for k in range(6):
        t = (k + .7) / 6.6
        rod(b, (1.9, 4.5 - 1.15 * t, 2.5 * t), (2.3, 4.5 - 1.15 * t, 2.5 * t), .03, "bois")
    planks(b, -4.6, .6, .12, 3.0, .75, 6, rng, along=False)
    for yy in (-.4, 1.6):
        box(b, -5.0, yy - .06, 0, -4.2, yy + .06, .12, "tronc")
    rocks(b, [(3.9 + rng.uniform(-.4, .4), -.6 + rng.uniform(-.7, .7), rng.choice((0, .15, .32)), rng.uniform(.18, .30)) for _ in range(12)], 10)
    trestle(b, 4.2, 1.9, .8)
    return b.finish("house_site")


def trestle(b, x, y, w):
    for px in (x - w * .7, x + w * .7):
        for s in (-1, 1):
            rod(b, (px + .02, y + s * .32, 0), (px, y, .72), .035, "bois")
    box(b, x - w, y - .14, .70, x + w, y + .14, .78, "bois_neuf")


def stall_site():
    """Un étal en train de se monter."""
    b = Builder()
    rng = random.Random(3)
    for x in (-1.6, 1.6):
        for y, h in ((-1.0, 2.5), (1.0, 2.1)):
            box(b, x - .08, y - .08, 0, x + .08, y + .08, h, "bois_neuf")
        rod(b, (x, -1.0, 2.45), (x, 1.0, 2.05), .06, "bois_neuf")
    box(b, -1.7, -1.07, 2.4, 1.7, -.93, 2.54, "bois_neuf")
    planks(b, 0, 1.9, 0, 2.6, .7, 4, rng)
    trestle(b, .2, .1, .9)
    # La toile roulée attend.
    rod(b, (-1.5, -1.7, .17), (1.1, -1.75, .17), .16, "toile_creme", sides=9)
    rod(b, (-.9, -1.70, .17), (-.8, -1.70, .17), .175, "ruban_bleu", sides=9)
    return b.finish("stall_site")


def plot():
    """Un emplacement vide : quatre piquets, une ficelle, de l'herbe folle. On voit qu'il manque quelque chose."""
    b = Builder()
    rng = random.Random(8)
    pts = [(-1.7, -1.1), (1.7, -1.1), (1.7, 1.1), (-1.7, 1.1)]
    for k, (x, y) in enumerate(pts):
        rod(b, (x, y, 0), (x + rng.uniform(-.06, .06), y, .75), .045, "bois")
        nx, ny = pts[(k + 1) % 4]
        if k != 2:
            mx, my = (x + nx) / 2, (y + ny) / 2
            rod(b, (x, y, .62), (mx, my, .46), .014, "toile_creme", sides=4)
            rod(b, (mx, my, .46), (nx, ny, .62), .014, "toile_creme", sides=4)
    for _ in range(14):
        x, y = rng.uniform(-1.5, 1.5), rng.uniform(-.95, .95)
        for j in range(3):
            a = rng.uniform(0, math.tau)
            rod(b, (x, y, 0), (x + math.cos(a) * .10, y + math.sin(a) * .10, rng.uniform(.2, .42)), .022, "mousse" if j % 2 else "herbe", r1=.004, sides=4)
    return b.finish("plot")


# ───────────────────────────── La digue ─────────────────────────────

LONG = 8.6


def bank(b, x0, x1, height, rng, mats=("terre", "terre_noire")):
    """Levée de terre en tronçons irréguliers, le long de X."""
    n = max(1, int((x1 - x0) / .8))
    for k in range(n):
        a, c = x0 + (x1 - x0) * k / n, x0 + (x1 - x0) * (k + 1) / n
        h = height * rng.uniform(.92, 1.06)
        w = 1.15 + rng.uniform(-.08, .08)
        prism(b, [Vector((a - .03, -w, 0)), Vector((a - .03, w, 0)), Vector((a - .03, w * .42, h)), Vector((a - .03, -w * .42, h))], Vector((c - a + .06, 0, 0)), mats[k % len(mats)])


def pool(b, spread, rng, mat="vase", rx=4.0, ry=2.2, cy=2.9):
    """Flaque aux bords irréguliers, à fleur de terre, devant la digue."""
    ring = [Vector((math.cos(a) * rx * spread * (1 + .16 * math.sin(3 * a + 1) + rng.uniform(-.05, .05)), cy + math.sin(a) * ry * spread * (1 + .12 * math.sin(2 * a)), 0)) for a in [k / 22 * math.tau for k in range(22)]]
    prism(b, ring, Vector((0, 0, .05)), mat)
    inner = [Vector((p.x * .9, cy + (p.y - cy) * .88, .05)) for p in ring]
    prism(b, inner, Vector((0, 0, .015)), "eau")


def dyke_broken():
    """La digue crevée : deux bouts de talus, une brèche, l'eau qui stagne et les joncs qui s'y plaisent."""
    b = Builder()
    rng = random.Random(21)
    bank(b, -LONG / 2, -1.3, 1.0, rng, ("terre", "mousse", "terre_noire"))
    bank(b, 1.5, LONG / 2, .85, rng, ("terre", "mousse", "terre_noire"))
    pool(b, 1.0, rng)
    prism(b, [Vector((-1.2, -1.7, 0)), Vector((1.4, -1.7, 0)), Vector((1.1, 1.8, 0)), Vector((-.9, 1.8, 0))], Vector((0, 0, .06)), "eau")
    rocks(b, [(rng.uniform(-1.5, 1.7), rng.uniform(-1.6, 1.0), 0, rng.uniform(.14, .34)) for _ in range(14)], 22)
    rod(b, (-1.1, .4, .1), (.9, 1.6, .35), .10, "colombage")
    rod(b, (1.5, -.6, 1.0), (.3, .8, .05), .08, "bois")
    for cx, cy in ((-3.0, 4.0), (-3.6, 2.4), (2.9, 4.2), (3.6, 2.9), (.4, 5.0)):
        for _ in range(8):
            x, y = cx + rng.uniform(-.3, .3), cy + rng.uniform(-.25, .25)
            h = rng.uniform(.7, 1.25)
            tip = (x + rng.uniform(-.12, .12), y + rng.uniform(-.1, .1), h)
            rod(b, (x, y, 0), tip, .020, "herbe", r1=.010, sides=4)
            if rng.random() < .5:
                rod(b, (tip[0], tip[1], h - .2), (tip[0], tip[1], h), .045, "tronc", sides=5)
    return b.finish("dyke_broken")


def dyke_site():
    """La brèche se referme : pieux battus, pierres en tas, un passage de planches sur la boue."""
    b = Builder()
    rng = random.Random(31)
    bank(b, -LONG / 2, -1.3, 1.05, rng)
    bank(b, 1.5, LONG / 2, 1.0, rng)
    for k in range(9):
        x = -1.2 + k * .33
        rod(b, (x, .55, 0), (x, .5, rng.uniform(1.05, 1.35)), .10, "bois_neuf" if k % 2 else "tronc", r1=.085)
    rocks(b, [(rng.uniform(-1.1, 1.3), rng.uniform(-.7, .3), rng.choice((0, .22)), rng.uniform(.2, .34)) for _ in range(14)], 32)
    rocks(b, [(-2.6 + rng.uniform(-.5, .5), 2.4 + rng.uniform(-.5, .5), rng.choice((0, .2, .4)), rng.uniform(.2, .34)) for _ in range(15)], 33)
    pool(b, .55, rng, cy=3.4)
    box(b, -.3, 1.2, .08, .1, 5.0, .14, "bois")
    box(b, .15, 1.0, .08, .55, 4.8, .14, "bois_neuf")
    planks(b, 2.8, 2.3, 0, 2.4, .8, 4, rng)
    # Brouette.
    rod(b, (3.5, 3.9, .22), (3.62, 3.9, .22), .22, "bois", sides=12)
    prism(b, [Vector((2.4, 3.55, .32)), Vector((3.4, 3.62, .32)), Vector((3.55, 3.5, .72)), Vector((2.3, 3.4, .72))], Vector((0, .75, 0)), "bois")
    for y in (3.5, 4.3):
        rod(b, (3.55, 3.9, .22), (1.5, y, .62), .035, "tronc")
    return b.finish("dyke_site")


def dyke_done():
    """La grande digue : parement de pierre, chemin dessus, et derrière elle un potager au sec."""
    b = Builder()
    rng = random.Random(41)
    bank(b, -LONG / 2, LONG / 2, 1.25, rng, ("herbe_bord", "mousse"))
    # Parement côté jardin : moellons en trois rangs, un peu en retrait à chaque fois.
    for row, (y, z) in enumerate(((1.12, 0), (.90, .38), (.68, .76))):
        x = -LONG / 2 + (row % 2) * .25
        while x < LONG / 2 - .3:
            w = rng.uniform(.45, .8)
            box(b, x, y - .3, z, min(x + w - .04, LONG / 2), y + rng.uniform(.0, .06), z + .37, "pierre_sombre" if rng.random() < .35 else "pierre")
            x += w
    box(b, -LONG / 2, -.38, 1.24, LONG / 2, .36, 1.31, "chemin")
    # Potager : quatre planches de terre, bordées, chacune sa culture.
    crops = ("chou", "epi", "courge", "chou")
    for k in range(4):
        x0 = -3.9 + k * 2.0
        box(b, x0, 2.0, 0, x0 + 1.6, 5.2, .16, "bois")
        box(b, x0 + .08, 2.08, .1, x0 + 1.52, 5.12, .20, "terre_noire")
        for j in range(5):
            for i in (0, 1):
                x, y = x0 + .45 + i * .7 + rng.uniform(-.05, .05), 2.42 + j * .62
                if crops[k] == "chou":
                    cylinder(b, x, y, .18, .30, .13, "ruban_vert", segments=7, top_radius=.24)
                    cylinder(b, x, y, .24, .42, .15, "chou", segments=7, top_radius=.08)
                elif crops[k] == "epi":
                    for _ in range(4):
                        a = rng.uniform(0, math.tau)
                        tip = (x + math.cos(a) * .14, y + math.sin(a) * .14, rng.uniform(.75, 1.0))
                        rod(b, (x, y, .18), tip, .016, "feuillu_clair", sides=4)
                        rod(b, (tip[0], tip[1], tip[2] - .16), tip, .036, "epi", r1=.012, sides=5)
                else:
                    cylinder(b, x, y, .18, .32, .14, "courge", segments=8, top_radius=.19)
                    cylinder(b, x, y, .32, .42, .19, "courge", segments=8, top_radius=.07)
                    rod(b, (x, y, .40), (x + .04, y, .52), .022, "ruban_vert", sides=5)
    # Un épouvantail de paille, chapeau de travers : il ne fait peur à personne.
    x, y = .1, 3.6
    rod(b, (x, y, 0), (x, y, 1.75), .045, "bois")
    rod(b, (x - .62, y, 1.28), (x + .62, y, 1.33), .04, "bois")
    cylinder(b, x, y, .85, 1.42, .24, "ruban_bleu", segments=8, top_radius=.17)
    for s in (-1, 1):
        rod(b, (x + s * .15, y, 1.32), (x + s * .52, y, 1.30), .085, "ruban_bleu", r1=.11)
        rod(b, (x + s * .52, y, 1.30), (x + s * .68, y, 1.28), .07, "epi", r1=.02)
    cylinder(b, x, y, 1.42, 1.72, .15, "toile_creme", segments=9, top_radius=.13)
    cylinder(b, x + .02, y, 1.68, 1.72, .30, "chaume", segments=10)
    cylinder(b, x + .03, y, 1.72, 1.95, .16, "chaume", segments=10, top_radius=.08)
    return b.finish("dyke_done")


# ───────────────────────────── La place ─────────────────────────────

def square_planter():
    """Bac de pierre fleuri, pour la place."""
    b = Builder()
    rng = random.Random(51)
    box(b, -.8, -.42, 0, .8, .42, .10, "pierre_sombre")
    box(b, -.72, -.36, .10, .72, .36, .50, "pierre")
    box(b, -.78, -.42, .50, .78, .42, .58, "pierre_sombre")
    box(b, -.66, -.30, .5, .66, .30, .60, "terre_noire")
    for k in range(30):
        x, y = rng.uniform(-.62, .62), rng.uniform(-.26, .26)
        h = rng.uniform(.80, 1.02)
        rod(b, (x, y, .58), (x + rng.uniform(-.06, .06), y + rng.uniform(-.06, .06), h), .014, "ruban_vert", sides=4)
        cylinder(b, x, y, h - .02, h + .06, .045, ("fleur_jaune", "fleur_blanche", "fleur_rose")[k % 3], segments=6, top_radius=.085)
    for k in range(14):
        x, y = rng.uniform(-.62, .62), rng.uniform(-.28, .28)
        cylinder(b, x, y, .58, .74, .05, "feuillu", segments=5, top_radius=.13)
    return b.finish("square_planter")


def square_bench():
    """Banc de bois épais sur deux pieds de pierre."""
    b = Builder()
    for x in (-.75, .75):
        box(b, x - .14, -.24, 0, x + .14, .20, .42, "pierre")
    for y in (-.21, -.02, .17):
        box(b, -1.05, y - .085, .42, 1.05, y + .085, .50, "bois")
    for x in (-.75, .75):
        rod(b, (x, -.28, .3), (x, -.44, 1.02), .045, "colombage")
    for z in (.68, .90):
        box(b, -1.05, -.44 + (.9 - z) * .2, z - .07, 1.05, -.39 + (.9 - z) * .2, z + .07, "bois")
    return b.finish("square_bench")


def square_site():
    """Les pavés arrivent : sacs, bacs vides, une planche en travers."""
    b = Builder()
    rng = random.Random(61)
    for x in (-.9, .8):
        box(b, x - .72, -.36, 0, x + .72, .36, .42, "pierre")
        box(b, x - .60, -.26, .38, x + .60, .26, .425, "charbon")
    planks(b, 0, 1.2, 0, 2.4, .7, 3, rng)
    for x, y in ((-1.9, .9), (-1.6, 1.4), (-2.1, 1.5)):
        cylinder(b, x, y, 0, .40, .24, "toile_creme", segments=8, top_radius=.17)
        cylinder(b, x, y, .40, .52, .07, "toile_creme", segments=6, top_radius=.13)
    return b.finish("square_site")


# ───────────────────────────── Les fêtes ─────────────────────────────

SEASONS = {
    "spring": ("fleur_rose", "toile_creme", "ruban_vert"),
    "summer": ("ruban_or", "ruban_bleu", "toile_creme"),
    "autumn": ("toile_rouge", "ruban_or", "courge"),
    "winter": ("ruban_bleu", "neige_tas", "toile_rouge"),
}


def bunting(season):
    """Guirlande de fanions entre deux mâts, huit mètres, une lanterne au milieu."""
    def build():
        b = Builder()
        mats = SEASONS[season]
        for x in (-4, 4):
            rod(b, (x, 0, 0), (x, 0, 3.9), .075, "bois", r1=.055)
            cylinder(b, x, 0, 0, .22, .20, "pierre", segments=7, top_radius=.13)
            cylinder(b, x, 0, 3.9, 4.06, .10, "or", segments=6, top_radius=.02)
        n = 16
        pts = [Vector((-4 + 8 * k / n, 0, 3.8 - 1.0 * (1 - ((k / n) * 2 - 1) ** 2))) for k in range(n + 1)]
        for k in range(n):
            p, q = pts[k], pts[k + 1]
            rod(b, p, q, .016, "colombage", sides=4)
            m = (p + q) / 2
            half = .19
            prism(b, [Vector((m.x - half, -.012, m.z + (p.z - q.z) * .4)), Vector((m.x + half, -.012, m.z - (p.z - q.z) * .4)), Vector((m.x, -.012, m.z - .46))], Vector((0, .024, 0)), mats[k % 3])
        return b.finish("bunting_" + season)
    return build


def feast_stage():
    """Estrade basse du musicien, deux marches et un tabouret."""
    b = Builder()
    for k in range(9):
        x = -1.76 + k * .44
        box(b, x - .205, -1.2, .34, x + .205, 1.2, .42, "bois" if k % 3 else "bois_neuf")
    box(b, -1.95, -1.12, .14, 1.95, -1.0, .34, "colombage")
    box(b, -1.95, 1.0, .14, 1.95, 1.12, .34, "colombage")
    for x in (-1.8, 0, 1.8):
        for y in (-1.06, 1.06):
            box(b, x - .1, y - .1, 0, x + .1, y + .1, .34, "pierre_sombre")
    box(b, -.6, 1.2, 0, .6, 1.55, .20, "bois")
    return b.finish("feast_stage")


def feast_table():
    """Longue table du banquet : pains, soupière, tourte, chopes, et deux bancs."""
    b = Builder()
    rng = random.Random(71)
    for x in (-1.4, 1.4):
        for s in (-1, 1):
            rod(b, (x, s * .42, 0), (x, s * .20, .82), .05, "colombage")
        box(b, x - .05, -.42, .76, x + .05, .42, .83, "colombage")
    for k in range(4):
        y = -.375 + k * .25
        box(b, -2.0, y - .118, .83, 2.0, y + .118, .89, "bois")
    box(b, -.55, -.5, .885, .55, .5, .90, "toile_creme")
    for s in (-1, 1):
        for x in (-1.3, 1.3):
            box(b, x - .05, s * .95 - .12, 0, x + .05, s * .95 + .12, .42, "colombage")
        box(b, -1.8, s * .95 - .15, .42, 1.8, s * .95 + .15, .48, "bois")
    cylinder(b, 0, 0, .90, 1.10, .20, "metal", segments=10, top_radius=.26)
    cylinder(b, 0, 0, 1.08, 1.12, .24, "courge", segments=10)
    for x, y in ((-1.1, .1), (-.75, -.2), (.95, .15)):
        cylinder(b, x, y, .89, .98, .16, "pain", segments=8, top_radius=.17)
        cylinder(b, x, y, .98, 1.05, .17, "pain", segments=8, top_radius=.09)
    cylinder(b, 1.45, -.12, .89, .97, .23, "pain", segments=12, top_radius=.26)
    cylinder(b, 1.45, -.12, .97, 1.0, .22, "epi", segments=12, top_radius=.18)
    for x, y in ((-1.6, -.3), (-1.5, .32), (-.4, .36), (.5, -.36), (1.0, -.34), (1.75, .3)):
        cylinder(b, x, y, .89, 1.05, .062, "bois", segments=8, top_radius=.055)
        cylinder(b, x, y, .92, .94, .066, "metal", segments=8)
        rod(b, (x + .06, y, .93), (x + .115, y, .97), .012, "metal", sides=4)
        rod(b, (x + .115, y, .97), (x + .06, y, 1.02), .012, "metal", sides=4)
    for _ in range(7):
        x, y = rng.uniform(-.45, .5), rng.choice((-.33, .33)) + rng.uniform(-.05, .05)
        cylinder(b, x, y, .90, .98, .045, "toile_rouge", segments=6, top_radius=.03)
    return b.finish("feast_table")


def target_board(season):
    """La cible du jeu d'adresse, sur son chevalet."""
    def build():
        b = Builder()
        mats = SEASONS[season]
        for s in (-1, 1):
            rod(b, (s * .75, .25, 0), (s * .32, 0, 2.25), .05, "bois")
        rod(b, (0, -.95, 0), (0, -.05, 2.1), .05, "bois")
        box(b, -.62, .05, .72, .62, .15, .80, "bois")
        c = Vector((0, .14, 1.45))
        for k, (r, mat) in enumerate(((.78, "osier"), (.64, mats[0]), (.45, "toile_creme"), (.27, mats[1]), (.11, "or"))):
            ring = [c + Vector((math.cos(a) * r, .03 * k, math.sin(a) * r)) for a in [-j / 18 * math.tau for j in range(18)]]
            prism(b, ring, Vector((0, .05, 0)), mat)
        return b.finish("target_" + season)
    return build


def center_spring():
    """Le mât fleuri : une couronne en haut, des rubans qui descendent jusqu'aux piquets."""
    b = Builder()
    rng = random.Random(81)
    rod(b, (0, 0, 0), (0, 0, 5.6), .12, "bois_neuf", r1=.07)
    for k in range(18):
        a = k * .75
        cylinder(b, math.cos(a) * .10, math.sin(a) * .10, .5 + k * .24, .72 + k * .24, .05, "ruban_vert", segments=5, top_radius=.07)
    for ring, z in ((.62, 4.75), (.36, 5.35)):
        for k in range(20):
            a = k / 20 * math.tau
            cylinder(b, math.cos(a) * ring, math.sin(a) * ring, z, z + .16, .10, "ruban_vert" if k % 2 else ("fleur_rose", "fleur_blanche", "fleur_jaune")[k // 2 % 3], segments=6, top_radius=.13)
        for k in range(4):
            a = k / 4 * math.tau
            rod(b, (0, 0, z + .25), (math.cos(a) * ring, math.sin(a) * ring, z + .08), .02, "bois", sides=4)
    for k in range(8):
        a = (k + .5) / 8 * math.tau
        top, foot = Vector((math.cos(a) * .6, math.sin(a) * .6, 4.72)), Vector((math.cos(a) * 1.75, math.sin(a) * 1.75, .35))
        side = Vector((-math.sin(a), math.cos(a), 0)) * .07
        mid = (top + foot) / 2 - Vector((math.cos(a), math.sin(a), 0)) * .28 + Vector((0, 0, -.2))
        for p, q in ((top, mid), (mid, foot)):
            prism(b, [p - side, p + side, q + side, q - side], Vector((math.cos(a), math.sin(a), .3)) * .014, ("fleur_rose", "toile_creme", "ruban_vert", "fleur_jaune")[k % 4])
        rod(b, (foot.x, foot.y, 0), (foot.x, foot.y, .4), .035, "bois")
    for k in range(26):
        a, r = rng.uniform(0, math.tau), rng.uniform(.25, 1.5)
        cylinder(b, math.cos(a) * r, math.sin(a) * r, 0, .03, .05, ("fleur_rose", "fleur_blanche")[k % 2], segments=5, top_radius=.03)
    return b.finish("center_spring")


def fire(b, size, rng):
    for k in range(9):
        a = k / 9 * math.tau
        rod(b, (math.cos(a) * .95 * size, math.sin(a) * .95 * size, 0), (math.cos(a + .4) * .12, math.sin(a + .4) * .12, 1.55 * size), .085, "tronc" if k % 2 else "bois")
    for k in range(9):
        a, r, h = k * 2.4, (.10 + .045 * k) * size, (1.75 - .13 * k) * size
        rod(b, (math.cos(a) * r, math.sin(a) * r, .08), (math.cos(a) * r * .5, math.sin(a) * r * .5, h), .20 * size, "lueur" if k % 3 == 0 else "braise", r1=.01, sides=5)
    for k in range(14):
        a = k / 14 * math.tau
        rocks(b, [(math.cos(a) * 1.35 * size, math.sin(a) * 1.35 * size, 0, .20)], 90 + k)


def center_summer():
    """Le grand feu du milieu de l'été."""
    b = Builder()
    fire(b, 1.0, random.Random(82))
    return b.finish("center_summer")


def center_autumn():
    """La meule de la moisson : gerbes debout, courges entassées, paniers."""
    b = Builder()
    rng = random.Random(83)
    for k in range(7):
        a = k / 7 * math.tau
        cx, cy = math.cos(a) * .62, math.sin(a) * .62
        for j in range(12):
            t = j / 12 * math.tau
            rod(b, (cx + math.cos(t) * .24, cy + math.sin(t) * .24, 0), (cx * .45 + math.cos(t) * .26, cy * .45 + math.sin(t) * .26, 1.75 + rng.uniform(-.1, .15)), .035, "epi" if j % 3 else "chaume", r1=.055, sides=4)
        cylinder(b, cx * .78, cy * .78, .82, .94, .26, "colombage", segments=8)
    for k in range(17):
        a, r = k / 17 * math.tau + rng.uniform(-.1, .1), rng.uniform(1.25, 1.75)
        s = rng.uniform(.18, .34)
        x, y = math.cos(a) * r, math.sin(a) * r
        mat = "courge" if k % 4 else "ruban_or"
        cylinder(b, x, y, 0, s * .8, s * .72, mat, segments=9, top_radius=s)
        cylinder(b, x, y, s * .8, s * 1.4, s, mat, segments=9, top_radius=s * .45)
        rod(b, (x, y, s * 1.35), (x + .05, y, s * 1.35 + .14), .032, "ruban_vert", sides=5)
    return b.finish("center_autumn")


def center_winter():
    """Un bonhomme de neige qui garde un feu, à distance prudente."""
    b = Builder()
    rng = random.Random(84)

    def ball(x, y, z, r, mat="neige_tas"):
        m = bmesh.new()
        bmesh.ops.create_icosphere(m, subdivisions=2, radius=r)
        for v in m.verts:
            v.co *= 1 + rng.uniform(-.03, .03)
            v.co += Vector((x, y, z))
        b.merge(m, lambda f: mat)
        m.free()
    ball(-.75, 0, .52, .62)
    ball(-.75, 0, 1.32, .44)
    ball(-.75, 0, 1.92, .30)
    rod(b, (-.75, .26, 1.92), (-.75, .58, 1.88), .05, "courge", r1=.008)
    for s in (-1, 1):
        ball(-.75 + s * .11, .265, 2.02, .036, "charbon")
        rod(b, (-.75 + s * .38, 0, 1.42), (-.75 + s * .95, .15, 1.75), .028, "tronc", r1=.014)
    for z in (1.15, 1.35, 1.52):
        ball(-.75, .43, z, .04, "charbon")
    cylinder(b, -.75, 0, 1.66, 1.78, .27, "toile_rouge", segments=10, top_radius=.25)
    prism(b, [Vector((-.62, .24, 1.72)), Vector((-.48, .22, 1.72)), Vector((-.46, .40, 1.15)), Vector((-.60, .42, 1.15))], Vector((0, .035, 0)), "toile_rouge")
    cylinder(b, -.75, 0, 2.14, 2.18, .32, "colombage", segments=10)
    cylinder(b, -.75, 0, 2.18, 2.48, .21, "colombage", segments=10, top_radius=.19)
    for k in range(5):
        a = k / 5 * math.tau
        rod(b, (1.15 + math.cos(a) * .5, math.sin(a) * .5, 0), (1.15, 0, .85), .06, "tronc")
    for k in range(5):
        a = k * 2.4
        rod(b, (1.15 + math.cos(a) * .12, math.sin(a) * .12, .05), (1.15, 0, .95 - k * .12), .12, "lueur" if k % 2 == 0 else "braise", r1=.01, sides=5)
    rocks(b, [(1.15 + math.cos(k / 9 * math.tau) * .75, math.sin(k / 9 * math.tau) * .75, 0, .15) for k in range(9)], 85)
    for x, y, s in ((-1.8, .9, .16), (-1.55, 1.05, .14), (-1.68, .95, .13), (-1.95, 1.15, .12)):
        ball(x, y, s, s)
    return b.finish("center_winter")




MODELS = {
    "house_ruin": house_ruin, "house_site": house_site, "stall_site": stall_site, "plot": plot, "dyke_broken": dyke_broken, "dyke_site": dyke_site, "dyke_done": dyke_done,
    "square_planter": square_planter, "square_bench": square_bench, "square_site": square_site, "feast_stage": feast_stage, "feast_table": feast_table,
    "center_spring": center_spring, "center_summer": center_summer, "center_autumn": center_autumn, "center_winter": center_winter,
    **{"bunting_" + s: bunting(s) for s in SEASONS}, **{"target_" + s: target_board(s) for s in SEASONS},
}


def main():
    os.makedirs(GENERATED, exist_ok=True)
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, build in MODELS.items():
        if only and name not in only:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build()
        obj.name = name
        decor.export(obj, os.path.join(GENERATED, name + ".glb"))


if __name__ == "__main__":
    main()
