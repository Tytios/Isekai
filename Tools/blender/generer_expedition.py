"""L'expédition sous le Vieux-Moulin : la trappe, et les objets photographiés pour ses quatre cartes.

Usage : blender -b -P generer_expedition.py -- <dossier de travail>
La trappe va dans Assets/Models/Generated/den ; les objets des cartes, dans <dossier de travail>/gather, puis :
        blender -b -P illustrer_cartes_betes.py -- <dossier de travail> Assets/CardArt outing_blast outing_hook outing_glue outing_wall
"""
import math
import os
import random
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from generer_route import GENERATED, Builder, add_rock, box, cylinder, decor, prism, rod


def den_hatch():
    """Une trappe ouverte : un cadre de planches, un trou noir, l'échelle qui dépasse et le battant rabattu."""
    b = Builder()
    rng = random.Random(21)
    box(b, -.62, -.62, .01, .62, .62, .03, "noir_galerie")
    for x0, y0, x1, y1 in ((-.80, -.80, .80, -.60), (-.80, .60, .80, .80), (-.80, -.60, -.60, .60), (.60, -.60, .80, .60)):
        box(b, x0, y0, 0, x1, y1, .11, "bois")
    # Le battant, renversé en arrière contre une pierre.
    for k in range(4):
        x = -.60 + k * .31
        plank = [Vector((x, .82, .10)), Vector((x + .28, .82, .10)), Vector((x + .28, 1.62, .62)), Vector((x, 1.62, .62))]
        prism(b, plank, Vector((0, -.03, .055)), "bois" if k % 2 else "colombage")
    for y, z in ((1.02, .29), (1.40, .54)):
        rod(b, (-.62, y, z), (.62, y, z), .035, "metal", sides=6)
    add_rock(b, Vector((.1, 1.62, .16)), .34, rng, "roche_sombre", .8)
    for x in (-.24, .24):
        rod(b, (x, -.42, .02), (x, -.56, .92), .042, "colombage", sides=6)
    for z in (.24, .50, .76):
        y = -.42 - .14 * z / .92
        rod(b, (-.28, y, z), (.28, y, z), .030, "bois", sides=6)
    return b.finish("den_hatch")


# Des flammes franches : la braise du décor, éclairée en studio, virait au blanc.
decor.PALETTE.update({"flamme": ((.80, .16, .02), 1.0), "flamme_claire": ((.95, .42, .05), 1.0)})


def flame(b, x, y, z, height, wide, lean, tone):
    ring = [(0, wide * .55), (.28, wide), (.62, wide * .62), (1, .01)]
    for (t0, r0), (t1, r1) in zip(ring, ring[1:]):
        rod(b, (x + lean * t0 * t0, y, z + height * t0), (x + lean * t1 * t1, y, z + height * t1), r0, tone, r1=r1, sides=7)


def outing_blast():
    """Un sac de farine qui crève au-dessus d'une flamme."""
    b = Builder()
    rng = random.Random(5)
    for k in range(9):
        a = math.tau * k / 9
        flame(b, math.cos(a) * .42, math.sin(a) * .34, 0, rng.uniform(.55, 1.05), rng.uniform(.13, .20), math.cos(a) * .32, "flamme" if k % 2 else "flamme_claire")
    add_rock(b, Vector((0, 0, 1.12)), .40, rng, "toile_creme", 1.05)
    cylinder(b, 0, 0, 1.46, 1.56, .13, "paille_seche", segments=8)
    for k in range(7):
        a = math.tau * k / 7
        rod(b, (math.cos(a) * .10, math.sin(a) * .10, 1.55), (math.cos(a) * .24, math.sin(a) * .24, 1.80), .05, "toile_creme", r1=.09, sides=5)
    for k in range(30):
        a, r = rng.uniform(0, math.tau), rng.uniform(.50, 1.0)
        add_rock(b, Vector((math.cos(a) * r, math.sin(a) * r * .6, rng.uniform(.75, 1.75))), rng.uniform(.03, .10), rng, "toile_creme", .9)
    return b.finish("outing_blast")


def outing_hook():
    """Le crochet du puits, au bout de sa chaîne."""
    b = Builder()
    for k in range(7):
        z = 1.35 + k * .20
        turn = k % 2 == 0
        for i in range(8):
            a0, a1 = math.tau * i / 8, math.tau * (i + 1) / 8
            p, q = [((math.cos(a) * .09, 0) if turn else (0, math.cos(a) * .09)) + (z + math.sin(a) * .145,) for a in (a0, a1)]
            rod(b, p, q, .030, "metal", sides=5)
    points = [(0, 0, 1.22), (0, 0, .92)] + [(.36 - math.cos(a) * .36, 0, .62 - math.sin(a) * .42) for a in [math.pi * k / 7 * 1.12 for k in range(8)]]
    for k, (p, q) in enumerate(zip(points, points[1:])):
        rod(b, p, q, .085 if k < 6 else .07, "metal", r1=.08 if k < 7 else .012, sides=7)
    cylinder(b, 0, 0, .96, 1.10, .15, "bois", segments=8)
    return b.finish("outing_hook")


def outing_glue():
    """Un seau renversé, et ce qui en sort n'est pas pressé."""
    b = Builder()
    rng = random.Random(9)
    axis = Vector((.80, 0, -.34)).normalized()
    start = Vector((-.62, 0, .72))
    for k in range(3):
        p, q = start + axis * (.28 * k), start + axis * (.28 * (k + 1))
        rod(b, p, q, .30 + .035 * k, "bois" if k % 2 == 0 else "colombage", r1=.30 + .035 * (k + 1), sides=10)
    mouth = start + axis * .84
    rod(b, mouth - axis * .10, mouth + axis * .01, .425, "metal", r1=.425, sides=10)
    rod(b, mouth, mouth + axis * .03, .36, "toile_creme", r1=.34, sides=10)
    for y, w in ((-.14, .10), (.06, .15), (.22, .08)):
        rod(b, mouth + Vector((.02, y, -.10)), Vector((mouth.x + .16, y, .05)), w, "toile_creme", r1=w * 1.3, sides=7)
    for x, y, r in ((.32, 0, .42), (.72, .16, .30), (.62, -.24, .28), (1.02, -.02, .18), (.05, .28, .20)):
        cylinder(b, x, y, 0, .07 + r * .06, r, "toile_creme", segments=9, top_radius=r * .82)
    for x, y in ((.55, .05), (.80, -.12)):
        add_rock(b, Vector((x, y, .11)), .09, rng, "toile_creme", .8)
    add_rock(b, Vector((-.62, 0, .16)), .34, rng, "roche_sombre", .9)
    return b.finish("outing_glue")


def outing_wall():
    """Un mur, un bouclier planté devant, et une lame qui dépasse."""
    b = Builder()
    rng = random.Random(13)
    for row in range(6):
        for k in range(4):
            x = -1.0 + k * .54 - (row % 2) * .22
            if row == 5 and k in (0, 3):
                continue
            box(b, x, .16 + rng.uniform(-.03, .03), row * .29, x + .50, .52, row * .29 + .26, "pierre_sombre" if (row + k) % 3 else "roche")
    for r, y, tone in ((.60, -.10, "metal"), (.53, -.17, "bois"), (.17, -.26, "metal")):
        rod(b, (0, y + .10, .66), (0, y, .66), r, tone, r1=r * .95, sides=12)
    rod(b, (.30, -.32, .50), (.98, -.62, 1.16), .055, "metal", r1=.012, sides=4)
    rod(b, (.20, -.40, .62), (.38, -.24, .40), .035, "or", sides=6)
    rod(b, (.30, -.32, .50), (.10, -.22, .30), .040, "bois", sides=6)
    return b.finish("outing_wall")


def main():
    work = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
    os.makedirs(os.path.join(work, "gather"), exist_ok=True)
    for build in (den_hatch, outing_blast, outing_hook, outing_glue, outing_wall):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build()
        obj.name = build.__name__
        decor.export(obj, os.path.join(os.path.join(GENERATED, "den") if build is den_hatch else os.path.join(work, "gather"), build.__name__ + ".glb"))


main()
