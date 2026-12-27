"""Ce qui change à Combegrise : la cloche, le treuil, le bain des mineurs, le jardin sous verre, et ses fêtes à elle.

Mêmes conventions que generer_village_vivant.py : une unité vaut un mètre, façade vers +Y, Z en haut.

Usage : blender -b -P generer_combegrise_vivant.py -- [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_village_vivant as vivant  # noqa: E402
from generer_decor import Builder, box, cylinder, prism  # noqa: E402
from generer_village_vivant import fire, planks, rocks, rod, trestle  # noqa: E402
from mathutils import Vector  # noqa: E402

decor.PALETTE.update({
    "bronze": ((0.330, 0.190, 0.065), 0.45), "bronze_vieux": ((0.110, 0.130, 0.095), 0.8), "ardoise": ((0.075, 0.085, 0.110), 0.9),
    "verre_serre": ((0.075, 0.150, 0.185), 0.45), "eau_chaude": ((0.110, 0.330, 0.370), 0.15), "vapeur": ((0.620, 0.700, 0.740), 1.0), "rouille": ((0.200, 0.085, 0.035), 0.9),
    "minerai": ((0.120, 0.150, 0.200), 0.4),
})


def bell(b, x, y, z, r, mat):
    """Une cloche : jupe évasée, épaule, anse."""
    for (r0, z0), (r1, z1) in zip(((1.0, 0), (.80, .22), (.64, .75), (.52, 1.15)), ((.80, .22), (.64, .75), (.52, 1.15), (.12, 1.42))):
        cylinder(b, x, y, z + z0 * r, z + z1 * r, r * r0, mat, segments=12, top_radius=r * r1)
    cylinder(b, x, y, z + 1.40 * r, z + 1.62 * r, r * .10, mat, segments=6)


def bell_open():
    """La vieille cloche, fêlée, posée dans l'herbe, entre deux poteaux qui n'ont plus rien à porter."""
    b = Builder()
    rng = random.Random(1)
    rod(b, (-1.0, 0, 0), (-1.08, .05, 2.5), .12, "colombage")
    rod(b, (1.0, 0, 0), (1.22, -.05, 1.4), .12, "colombage", r1=.08)
    rod(b, (1.5, .8, .10), (-.3, 1.1, .12), .11, "colombage")
    rod(b, (-1.08, .05, 2.42), (-.25, .1, 2.12), .09, "colombage", r1=.05)
    bell(b, .1, -.1, .02, .56, "bronze_vieux")
    # La fêlure, et le battant à côté.
    for p, q in (((.12, .43, .05), (.06, .36, .30)), ((.06, .36, .30), (.16, .30, .55))):
        rod(b, p, q, .022, "charbon", sides=4)
    rod(b, (.75, .55, .07), (.98, .72, .06), .035, "rouille")
    cylinder(b, .72, .52, 0, .14, .08, "rouille", segments=7)
    rocks(b, [(rng.uniform(-1.4, 1.4), rng.uniform(-.8, .9), 0, rng.uniform(.10, .2)) for _ in range(8)], 2)
    for _ in range(12):
        x, y = rng.uniform(-1.4, 1.4), rng.uniform(-.9, .9)
        for j in range(3):
            a = rng.uniform(0, math.tau)
            rod(b, (x, y, 0), (x + math.cos(a) * .10, y + math.sin(a) * .10, rng.uniform(.2, .4)), .022, "mousse" if j % 2 else "herbe", r1=.004, sides=4)
    return b.finish("bell_open")


def tower(b, top):
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(b, sx * .95 - .22, sy * .95 - .22, 0, sx * .95 + .22, sy * .95 + .22, .35, "pierre")
            rod(b, (sx * .95, sy * .95, .3), (sx * .72, sy * .72, top), .11, "bois_neuf")
    for z, w in ((1.5, .88), (top, .76)):
        for s in (-1, 1):
            box(b, -w - .12, s * w - .07, z - .08, w + .12, s * w + .07, z + .08, "bois")
            box(b, s * w - .07, -w - .12, z - .08, s * w + .07, w + .12, z + .08, "bois")
    for s in (-1, 1):
        rod(b, (s * .92, -.88, .5), (s * .84, .84, 1.45), .05, "bois")


def bell_site():
    """La charpente est debout ; la cloche neuve attend, encore dans sa paille."""
    b = Builder()
    rng = random.Random(3)
    tower(b, 2.5)
    bell(b, 1.9, .6, .10, .52, "bronze")
    for k in range(22):
        a = rng.uniform(0, math.tau)
        x, y = 1.9 + math.cos(a) * rng.uniform(.4, .8), .6 + math.sin(a) * rng.uniform(.4, .8)
        rod(b, (x, y, .03), (x + rng.uniform(-.25, .25), y + rng.uniform(-.25, .25), .08), .025, "epi", sides=4)
    planks(b, -2.0, .4, 0, 2.0, .6, 4, rng, along=False)
    for s in (-.18, .18):
        rod(b, (s, 1.75, 0), (s, .95, 2.5), .04, "bois")
    for k in range(6):
        t = (k + .7) / 6.6
        rod(b, (-.18, 1.75 - .8 * t, 2.5 * t), (.18, 1.75 - .8 * t, 2.5 * t), .03, "bois")
    return b.finish("bell_site")


def bell_done():
    """Le beffroi de bois : la cloche sous un petit toit d'ardoise, la corde à portée de main."""
    b = Builder()
    tower(b, 3.5)
    box(b, -.85, -.08, 3.55, .85, .08, 3.74, "bois")
    bell(b, 0, 0, 2.62, .56, "bronze")
    rod(b, (0, 0, 2.75), (0, 0, 2.42), .03, "rouille")
    cylinder(b, 0, 0, 2.36, 2.5, .08, "rouille", segments=7)
    for sx in (-1, 1):
        for sy in (-1, 1):
            rod(b, (sx * .72, sy * .72, 3.5), (sx * .72, sy * .72, 4.15), .08, "bois")
    # Toit à quatre pans, deux étages.
    for z0, z1, w0, w1 in ((4.05, 4.65, 1.25, .62), (4.65, 5.45, .62, .03)):
        low = [Vector((sx * w0, sy * w0, z0)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        high = [Vector((sx * w1, sy * w1, z1)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for k in range(4):
            j = (k + 1) % 4
            b.face([low[k], low[j], high[j], high[k]], "ardoise")
        b.face(list(reversed(low)), "bois")
    cylinder(b, 0, 0, 5.4, 5.62, .07, "bronze", segments=7, top_radius=.02)
    # La corde, avec sa poignée de chiffon rouge.
    rod(b, (.42, .2, 3.4), (.5, .5, 1.25), .02, "toile_creme", sides=5)
    rod(b, (.5, .5, 1.3), (.5, .5, 1.02), .045, "toile_rouge", sides=6)
    return b.finish("bell_done")


def drum(b, z, r, mat, broken=False):
    """Le tambour du treuil : deux flasques, des lattes, le câble enroulé."""
    for x in (-.85, .85):
        ring = [Vector((x - .05, math.cos(math.tau * k / 12) * r, z + math.sin(math.tau * k / 12) * r)) for k in range(12)]
        prism(b, ring if not broken or x < 0 else ring[:9], Vector((.10, 0, 0)), mat)
    rod(b, (-1.15, 0, z), (1.15, 0, z), .07, "metal" if not broken else "rouille")
    rod(b, (-.8, 0, z), (.8, 0, z), r * .62, "bois", sides=10)


def winch_open():
    """Le vieux treuil : un tambour de guingois, son câble parti en paquet."""
    b = Builder()
    rng = random.Random(11)
    for x in (-1.2, 1.2):
        box(b, x - .12, -.9, 0, x + .12, .9, .16, "colombage")
        for s in (-1, 1):
            rod(b, (x, s * .75, .1), (x, 0, 1.05 if x < 0 else .72), .09, "colombage")
    drum(b, .78, .58, "colombage", broken=True)
    for k in range(26):
        a, r = k * .9, .28 + .018 * k
        rod(b, (1.9 + math.cos(a) * r, .7 + math.sin(a) * r, .04 + (k % 5) * .03), (1.9 + math.cos(a + .9) * r, .7 + math.sin(a + .9) * r, .05 + (k % 4) * .03), .03, "epi", sides=4)
    rocks(b, [(rng.uniform(-1.8, 1.8), rng.uniform(-1.1, 1.2), 0, rng.uniform(.09, .18)) for _ in range(9)], 12)
    return b.finish("winch_open")


def winch_site():
    b = Builder()
    rng = random.Random(13)
    for x in (-1.2, 1.2):
        box(b, x - .16, -1.0, 0, x + .16, 1.0, .28, "pierre")
        for s in (-1, 1):
            rod(b, (x, s * .8, .25), (x, 0, 1.45), .10, "bois_neuf")
    planks(b, 0, 1.7, 0, 2.6, .7, 4, rng)
    trestle(b, -2.6, .3, .6)
    ring = [Vector((2.3 + math.cos(math.tau * k / 12) * .62, .1 + math.sin(math.tau * k / 12) * .62, 0)) for k in range(12)]
    prism(b, ring, Vector((0, 0, .10)), "bois_neuf")
    prism(b, [p + Vector((.08, .05, .14)) for p in ring], Vector((0, 0, .10)), "bois_neuf")
    return b.finish("winch_site")


def winch_done():
    """Le treuil neuf : bâti de pierre, tambour cerclé, roue à poignées, et une benne pleine au pied."""
    b = Builder()
    rng = random.Random(14)
    for x in (-1.2, 1.2):
        box(b, x - .18, -1.05, 0, x + .18, 1.05, .30, "pierre")
        for s in (-1, 1):
            rod(b, (x, s * .82, .28), (x, 0, 1.45), .11, "bois_neuf")
        box(b, x - .15, -.18, 1.28, x + .15, .18, 1.58, "metal")
    drum(b, 1.42, .66, "bois_neuf")
    for k in range(9):
        x = -.68 + k * .17
        cylinder_x(b, x, 1.42, .47, .07, "epi")
    # La roue à poignées, côté droit.
    for k in range(6):
        a = k / 6 * math.tau
        p, q = Vector((1.55, math.cos(a) * .85, 1.42 + math.sin(a) * .85)), Vector((1.55, math.cos(a + math.tau / 6) * .85, 1.42 + math.sin(a + math.tau / 6) * .85))
        rod(b, (1.55, 0, 1.42), p, .04, "bois")
        rod(b, p, q, .05, "metal")
        rod(b, p, p + Vector((.30, 0, 0)), .035, "bois")
    rod(b, (1.1, 0, 1.42), (1.65, 0, 1.42), .08, "metal")
    # Le câble file vers le chevalement, derrière.
    rod(b, (0, -.44, 1.60), (0, -3.6, 4.6), .03, "epi", sides=5)
    # La benne pleine.
    prism(b, [Vector((-2.55, .35, .05)), Vector((-1.75, .35, .05)), Vector((-1.62, .35, .72)), Vector((-2.68, .35, .72))], Vector((0, .85, 0)), "bois")
    for y in (.33, 1.17):
        box(b, -2.66, y, .55, -1.64, y + .05, .66, "metal")
    rocks(b, [(-2.15 + rng.uniform(-.36, .36), .78 + rng.uniform(-.26, .26), .60, rng.uniform(.16, .24)) for _ in range(9)], 15, mats=("minerai", "pierre_sombre", "minerai"))
    return b.finish("winch_done")


def cylinder_x(b, x, z, r, half, mat):
    ring = [Vector((x - half, math.cos(math.tau * k / 10) * r, z + math.sin(math.tau * k / 10) * r)) for k in range(10)]
    prism(b, ring, Vector((half * 2, 0, 0)), mat)


def bath_open():
    """Un creux de terre nue ; un tuyau y goutte tout seul depuis des années."""
    b = Builder()
    rng = random.Random(21)
    ring = [Vector((math.cos(k / 16 * math.tau) * 1.7 * rng.uniform(.9, 1.08), math.sin(k / 16 * math.tau) * 1.25 * rng.uniform(.9, 1.08), 0)) for k in range(16)]
    prism(b, ring, Vector((0, 0, .05)), "terre_noire")
    prism(b, [Vector((p.x * .45 - .4, p.y * .45 - .2, .05)) for p in ring], Vector((0, 0, .015)), "eau_chaude")
    rod(b, (-2.4, -1.5, .1), (-1.0, -.7, .62), .09, "rouille", sides=8)
    rod(b, (-1.0, -.7, .62), (-.88, -.62, .48), .09, "rouille", sides=8)
    for s in (-.2, .15):
        rod(b, (-1.45 + s, -1.05, 0), (-1.3, -.88, .55), .04, "bois")
    rocks(b, [(math.cos(a) * 1.9, math.sin(a) * 1.5, 0, rng.uniform(.14, .30)) for a in (.2, .9, 1.7, 2.6, 3.4, 4.9, 5.6)], 22)
    cylinder(b, 1.2, -1.2, 0, .42, .26, "bois", segments=9, top_radius=.30)
    cylinder(b, 1.2, -1.2, .30, .34, .31, "rouille", segments=9)
    return b.finish("bath_open")


def basin(b, height, rng):
    """Margelle de pierre, ovale."""
    n = 20
    for k in range(n):
        a, c = k / n * math.tau, (k + .94) / n * math.tau
        def at(t, r):
            return Vector((math.cos(t) * (1.75 + r), math.sin(t) * (1.30 + r), 0))
        prism(b, [at(a, 0), at(a, .38), at(c, .38), at(c, 0)], Vector((0, 0, height + rng.uniform(-.02, .02))), "pierre_sombre" if rng.random() < .3 else "pierre")


def bath_site():
    b = Builder()
    rng = random.Random(23)
    basin(b, .30, rng)
    prism(b, [Vector((math.cos(k / 16 * math.tau) * 1.75, math.sin(k / 16 * math.tau) * 1.30, 0)) for k in range(16)], Vector((0, 0, .05)), "terre_noire")
    for x in (-2.0, 2.0):
        rod(b, (x, -1.75, 0), (x, -1.75, 2.6), .10, "bois_neuf")
    rocks(b, [(2.6 + rng.uniform(-.4, .4), .7 + rng.uniform(-.5, .5), rng.choice((0, .18, .34)), rng.uniform(.18, .28)) for _ in range(12)], 24)
    planks(b, -2.65, .5, 0, 2.2, .6, 4, rng, along=False)
    rod(b, (-1.2, -1.9, .4), (.8, -1.9, .4), .09, "metal", sides=8)
    return b.finish("bath_site")


def bath_done():
    """Le bain : une margelle, une eau qui fume, un auvent d'ardoise, des serviettes et une lampe."""
    b = Builder()
    rng = random.Random(25)
    basin(b, .55, rng)
    water = [Vector((math.cos(k / 18 * math.tau) * 1.78, math.sin(k / 18 * math.tau) * 1.33, .0)) for k in range(18)]
    prism(b, water, Vector((0, 0, .42)), "eau_chaude")
    # Deux marches devant.
    box(b, -.6, 1.62, 0, .6, 2.02, .20, "pierre")
    box(b, -.5, 1.55, .20, .5, 1.80, .38, "pierre")
    # Auvent, au fond.
    for x in (-2.1, 0, 2.1):
        rod(b, (x, -1.95, 0), (x, -1.95, 2.7), .10, "bois")
        rod(b, (x, -1.95, 1.8), (x, -1.15, 2.42), .06, "bois")
    box(b, -2.3, -2.03, .0, 2.3, -1.90, 1.55, "bois_neuf")
    for k in range(5):
        y0, y1 = -2.25 + k * .42, -2.25 + (k + 1) * .42 + .06
        z0, z1 = 2.84 - k * .13, 2.84 - (k + 1) * .13
        prism(b, [Vector((-2.5, y0, z0)), Vector((-2.5, y1, z1)), Vector((-2.5, y1, z1 + .08)), Vector((-2.5, y0, z0 + .10))], Vector((5.0, 0, 0)), "ardoise")
    # Le tuyau de la fonderie, bien droit cette fois.
    rod(b, (-1.35, -2.0, 1.02), (-1.35, -1.25, 1.02), .10, "bronze", sides=8)
    rod(b, (-1.35, -1.27, 1.02), (-1.35, -1.20, .86), .10, "bronze", sides=8)
    rod(b, (-1.35, -1.20, .88), (-1.35, -1.14, .42), .055, "vapeur", sides=6)
    # Serviettes sur leur corde.
    rod(b, (-.3, -1.86, 1.62), (1.9, -1.86, 1.62), .02, "toile_creme", sides=4)
    for x, mat in ((.05, "toile_creme"), (.65, "ruban_bleu"), (1.3, "toile_rouge")):
        box(b, x - .2, -1.86, 1.02, x + .2, -1.83, 1.63, mat)
    # Un tabouret, un savon, une bouteille. Quelqu'un a pris ses aises.
    cylinder(b, 1.95, 1.45, .32, .39, .22, "bois", segments=8)
    for k in range(3):
        a = k / 3 * math.tau
        rod(b, (1.95 + math.cos(a) * .2, 1.45 + math.sin(a) * .2, 0), (1.95 + math.cos(a) * .12, 1.45 + math.sin(a) * .12, .33), .03, "bois")
    box(b, 1.86, 1.40, .39, 2.0, 1.49, .44, "toile_creme")
    # Quelques volutes plates sur l'eau.
    for x, y, r in ((-.7, .3, .26), (.5, -.3, .32), (.9, .5, .20), (-.1, -.7, .18)):
        cylinder(b, x, y, .42, .435, r, "vapeur", segments=9)
    return b.finish("bath_done")


def glass_open():
    """Un carré de terre grise, et des caisses de vitres qui attendent."""
    b = Builder()
    rng = random.Random(31)
    box(b, -1.9, -1.2, 0, 1.5, 1.1, .06, "terre")
    for x, y, h in ((-1.4, .5, .22), (-.6, -.2, .30), (.3, .4, .18)):
        for j in range(3):
            rod(b, (x, y, .05), (x + rng.uniform(-.2, .2), y + rng.uniform(-.15, .15), h), .022, "tronc", r1=.006, sides=4)
    for k, x in enumerate((1.65, 2.15)):
        box(b, x - .20, -.7, 0, x + .20, .7, .16, "bois")
        for j in range(3):
            box(b, x - .13 + j * .11, -.6, .14, x - .10 + j * .11, .6, 1.05 - .12 * k, "verre_serre")
        for y in (-.68, .62):
            box(b, x - .2, y, .16, x + .2, y + .06, .8, "bois")
    # Une pelle plantée là, et abandonnée.
    rod(b, (-1.7, -.9, .05), (-1.55, -.85, 1.25), .03, "bois")
    box(b, -1.80, -.95, 0, -1.58, -.88, .22, "rouille")
    return b.finish("glass_open")


def frame(b, x, y, wall_h, ridge, mat):
    box(b, -x - .12, -y - .12, 0, x + .12, -y + .10, .60, "pierre")
    box(b, -x - .12, -y, 0, -x + .10, y, .60, "pierre")
    box(b, x - .10, -y, 0, x + .12, y, .60, "pierre")
    for s in (-1, 1):
        box(b, .62 if s > 0 else -x, y - .10, 0, x if s > 0 else -.62, y + .12, .60, "pierre")
    n = 4
    for k in range(n + 1):
        px = -x + 2 * x * k / n
        for s in (-1, 1):
            rod(b, (px, s * y, .0 if s > 0 and k == 2 else .55), (px, s * y, wall_h), .05, mat)
            rod(b, (px, s * y, wall_h), (px, 0, ridge), .05, mat)
    for s in (-1, 1):
        rod(b, (-x, s * y, wall_h), (x, s * y, wall_h), .05, mat)
    rod(b, (-x - .1, 0, ridge), (x + .1, 0, ridge), .06, mat)


def glass_site():
    b = Builder()
    rng = random.Random(33)
    frame(b, 2.2, 1.4, 1.9, 2.85, "bois_neuf")
    for k in (0, 1):
        x0 = -2.2 + k * 1.1
        prism(b, [Vector((x0 + .06, -1.4, 1.93)), Vector((x0 + 1.04, -1.4, 1.93)), Vector((x0 + 1.04, 0, 2.88)), Vector((x0 + .06, 0, 2.88))], Vector((0, -.02, .03)), "verre_serre")
    trestle(b, 3.1, .5, .5)
    planks(b, .2, 2.1, 0, 2.0, .6, 3, rng)
    box(b, -2.0, -1.2, 0, 2.0, 1.2, .07, "terre_noire")
    return b.finish("glass_site")


def glass_done():
    """Le jardin sous verre : on y voit pousser du vert, et c'est le seul du village."""
    b = Builder()
    rng = random.Random(35)
    x, y, wall_h, ridge = 2.2, 1.4, 1.9, 2.85
    frame(b, x, y, wall_h, ridge, "bois_neuf")
    pane = "verre_serre"
    for k in range(4):
        x0 = -x + k * 1.1
        # Toit : côté nord fermé ; côté sud, un châssis sur deux est relevé pour aérer.
        prism(b, [Vector((x0 + .06, -y, wall_h + .03)), Vector((x0 + 1.04, -y, wall_h + .03)), Vector((x0 + 1.04, 0, ridge + .03)), Vector((x0 + .06, 0, ridge + .03))], Vector((0, -.02, .03)), pane)
        lift = .55 if k % 2 else .03
        prism(b, [Vector((x0 + .06, y + (.12 if k % 2 else 0), wall_h + lift)), Vector((x0 + 1.04, y + (.12 if k % 2 else 0), wall_h + lift)), Vector((x0 + 1.04, 0, ridge + .03)), Vector((x0 + .06, 0, ridge + .03))], Vector((0, .02, .03)), pane)
        if k % 2:
            rod(b, (x0 + .55, y, wall_h), (x0 + .55, y + .10, wall_h + lift), .025, "metal", sides=5)
        box(b, x0 + .07, -y - .015, .62, x0 + 1.03, -y + .015, wall_h - .05, pane)
    for s in (-1, 1):
        prism(b, [Vector((s * x, -y + .06, wall_h)), Vector((s * x, y - .06, wall_h)), Vector((s * x, 0, ridge - .06))], Vector((.02 * s, 0, 0)), pane)
    # Porte ouverte.
    prism(b, [Vector((-.60, y + .05, .05)), Vector((-.60, y + .95, .05)), Vector((-.60, y + .95, 1.75)), Vector((-.60, y + .05, 1.75))], Vector((.05, 0, 0)), "bois_neuf")
    box(b, -.56, y + .20, .9, -.54, y + .80, 1.6, pane)
    # Dedans : trois planches de terre et du vert partout.
    for x0, x1, y0, y1 in ((-2.0, -.55, -1.2, 1.2), (.55, 2.0, -1.2, 1.2), (-.5, .5, -1.2, -.5)):
        box(b, x0, y0, 0, x1, y1, .55, "bois")
        box(b, x0 + .06, y0 + .06, .5, x1 - .06, y1 - .06, .60, "terre_noire")
        for _ in range(int((x1 - x0) * (y1 - y0) * 9)):
            px, py = rng.uniform(x0 + .15, x1 - .15), rng.uniform(y0 + .15, y1 - .15)
            h = rng.uniform(.75, 1.25)
            rod(b, (px, py, .58), (px + rng.uniform(-.08, .08), py + rng.uniform(-.08, .08), h), .02, "ruban_vert", sides=4)
            cylinder(b, px, py, h - .22, h + .06, .06, rng.choice(("feuillu", "chou", "feuillu_clair")), segments=5, top_radius=.16)
            if rng.random() < .35:
                cylinder(b, px + .06, py, h + .02, h + .10, .05, rng.choice(("toile_rouge", "fleur_jaune", "fleur_blanche")), segments=6, top_radius=.03)
    # Pots devant.
    for px in (-1.7, -1.25, 1.4):
        cylinder(b, px, y + .45, 0, .26, .13, "courge", segments=8, top_radius=.18)
        cylinder(b, px, y + .45, .24, .52, .08, "chou", segments=6, top_radius=.20)
    return b.finish("glass_done")


def lamp(b, x, y, z, s, lit=True):
    """Une lampe de mineur : socle, verre, chapeau, anneau."""
    cylinder(b, x, y, z, z + .09 * s, .12 * s, "bronze", segments=8)
    cylinder(b, x, y, z + .09 * s, z + .30 * s, .085 * s, "lueur" if lit else "verre_serre", segments=8)
    cylinder(b, x, y, z + .30 * s, z + .42 * s, .12 * s, "bronze", segments=8, top_radius=.05 * s)
    rod(b, (x, y, z + .42 * s), (x, y, z + .54 * s), .015 * s, "metal", sides=4)


def center_lamps():
    """L'arbre aux lampes : un étai de galerie planté debout, et la lampe de chacun accrochée aux bras."""
    b = Builder()
    rng = random.Random(41)
    rod(b, (0, 0, 0), (0, 0, 4.6), .16, "tronc", r1=.09)
    for z, reach, count, turn in ((1.9, 1.35, 6, 0), (2.8, 1.05, 5, .5), (3.6, .72, 4, .2)):
        for k in range(count):
            a = turn + k / count * math.tau
            tip = Vector((math.cos(a) * reach, math.sin(a) * reach, z + .30))
            rod(b, (0, 0, z), tip, .06, "bois", r1=.04)
            rod(b, tip, tip - Vector((0, 0, .16)), .012, "metal", sides=4)
            lamp(b, tip.x, tip.y, tip.z - .16 - .54 * 1.05, 1.05)
    lamp(b, 0, 0, 4.55, 1.6)
    # Au pied, les pioches rangées en faisceau et quelques lampes de rechange.
    for k in range(5):
        a = k / 5 * math.tau
        foot, top = Vector((math.cos(a) * 1.0, math.sin(a) * 1.0, 0)), Vector((math.cos(a) * .22, math.sin(a) * .22, 1.35))
        rod(b, foot, top, .03, "bois")
        side = Vector((-math.sin(a), math.cos(a), 0))
        rod(b, top - side * .34 - Vector((0, 0, .10)), top, .02, "metal", r1=.045)
        rod(b, top, top + side * .34 - Vector((0, 0, .10)), .045, "metal", r1=.02)
    for x, y in ((1.35, .5), (-1.2, .9), (.2, -1.45)):
        lamp(b, x, y, 0, 1.0, lit=rng.random() < .6)
    return b.finish("center_lamps")


def center_cart():
    """La benne d'honneur : la plus belle charge de l'année, enrubannée comme une mariée."""
    b = Builder()
    rng = random.Random(43)
    for s in (-1, 1):
        box(b, -1.9, s * .55 - .05, 0, 1.9, s * .55 + .05, .10, "metal")
        for x in (-.7, .7):
            rod(b, (x, s * .52, .32), (x, s * .66, .32), .24, "metal", sides=10)
    for x in (-1.5, -.5, .5, 1.5):
        box(b, x - .12, -.85, 0, x + .12, .85, .06, "bois")
    low, high = [(-1.05, -.5), (1.05, -.5), (1.05, .5), (-1.05, .5)], [(-1.35, -.75), (1.35, -.75), (1.35, .75), (-1.35, .75)]
    for k in range(4):
        j = (k + 1) % 4
        b.face([Vector((*low[k], .45)), Vector((*low[j], .45)), Vector((*high[j], 1.35)), Vector((*high[k], 1.35))], "bois")
    b.face([Vector((*p, .45)) for p in reversed(low)], "bois")
    b.face([Vector((p[0] * .97, p[1] * .97, 1.22)) for p in high], "minerai")
    for k in range(4):
        j = (k + 1) % 4
        rod(b, Vector((*high[k], 1.35)), Vector((*high[j], 1.35)), .06, "metal")
    rocks(b, [(rng.uniform(-1.0, 1.0), rng.uniform(-.5, .5), 1.22 + rng.choice((0, 0, .25)), rng.uniform(.22, .38)) for _ in range(18)], 44, mats=("minerai", "pierre_sombre", "roche"))
    for x, y in ((-.5, .2), (.35, -.2), (.7, .3)):
        cylinder(b, x, y, 1.55, 1.95, .10, "ruban_bleu", segments=5, top_radius=.01)
    # Rubans en festons, noeuds aux coins, une lampe devant.
    for s in (-1, 1):
        for k in range(4):
            x0 = -1.3 + k * .65
            pts = [Vector((x0 + .65 * t / 4, s * .80, 1.30 - .28 * math.sin(t / 4 * math.pi))) for t in range(5)]
            for p, q in zip(pts, pts[1:]):
                rod(b, p, q, .035, "toile_rouge" if k % 2 else "ruban_or", sides=5)
    for x, y in high:
        cylinder(b, x, y, 1.36, 1.56, .10, "ruban_or", segments=6, top_radius=.16)
    lamp(b, 0, 1.15, 0, 1.4)
    return b.finish("center_cart")


MODELS = {f.__name__: f for f in (bell_open, bell_site, bell_done, winch_open, winch_site, winch_done, bath_open, bath_site, bath_done, glass_open, glass_site, glass_done, center_lamps, center_cart)}


if __name__ == "__main__":
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, build in MODELS.items():
        if only and name not in only:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build()
        obj.name = name
        decor.export(obj, os.path.join(vivant.GENERATED, name + ".glb"))
