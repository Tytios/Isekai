"""Le village de la mine, et le dé des tavernes (notes de conception §11.4).

Mêmes conventions que les bâtiments de `generer_decor.py` : façade vers +Y, Z en haut ; les maisons font
environ une unité de large, le jeu les agrandit.

Usage : blender -b -P generer_mine.py -- [noms…]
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
from generer_decor import Builder, add_rock, box, cylinder, door, gable_roof, prism, window  # noqa: E402
from mathutils import Matrix, Vector, noise  # noqa: E402

GENERATED = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated")
rod = taverne.rod
decor.PALETTE.update({
    "minerai": ((0.200, 0.085, 0.048), 0.8), "minerai_clair": ((0.330, 0.150, 0.070), 0.6), "scorie": ((0.050, 0.048, 0.055), 0.9),
    "ivoire": ((0.560, 0.480, 0.340), 0.6), "encre_de": ((0.020, 0.016, 0.022), 0.8), "noir_galerie": ((0.004, 0.004, 0.007), 1.0),
})


def boulders(b, spots, seed, mats=("roche", "roche_sombre", "roche"), squash=0.8):
    rng = random.Random(seed)
    for k, (x, y, z, size) in enumerate(spots):
        add_rock(b, Vector((x, y, z)), size, rng, mat=mats[k % len(mats)], squash=squash)


def stones(b, x0, x1, z0, z1, y, rng, count, avoid=None):
    """Moellons en saillie sur un mur tourné vers +Y."""
    for k in range(count):
        w, h = rng.uniform(.07, .12), rng.uniform(.035, .055)
        x, z = rng.uniform(x0, x1 - w), rng.uniform(z0, z1 - h)
        if avoid and any(a < x + w and x < c and z < t for a, c, t in avoid):
            continue
        box(b, x, y - .01, z, x + w, y + rng.uniform(.008, .016), z + h, "pierre_sombre" if k % 3 == 0 else "pierre")


def mine_entrance():
    """Galerie étayée, au pied d'un éperon rocheux ; les rails en sortent."""
    b = Builder()
    rock = bmesh.new()
    bmesh.ops.create_icosphere(rock, subdivisions=3, radius=1.0)
    for v in rock.verts:
        n = noise.noise(v.co * 1.7 + Vector((3.1, 7.7, 1.3))) * .30 + noise.noise(v.co * 4.3) * .11
        co = v.co * (1 + n)
        v.co = Vector((co.x * 1.10, co.y * .62 - .52, max(co.z * 1.12, -.02)))
        # Face taillée à la verticale autour de l'entrée.
        if v.co.y > -.02 and abs(v.co.x) < .62 and v.co.z < .72:
            v.co.y = -.02
    b.merge(rock, lambda f: "mousse" if f.normal.z > .86 and f.calc_center_median().z > .55 else "roche" if (f.index * 7) % 5 else "roche_sombre")
    rock.free()
    box(b, -.25, -.03, 0, .25, .015, .52, "noir_galerie")
    for x in (-.29, .29):
        rod(b, (x * 1.10, .10, 0), (x * .93, .06, .56), .042, "tronc")
        rod(b, (x * 1.10, .34, 0), (x * .96, .32, .54), .038, "tronc")
        box(b, x * 1.1 - .07, .04, 0, x * 1.1 + .07, .40, .035, "pierre_sombre")
    for y, z in ((.07, .575), (.325, .56)):
        rod(b, (-.37, y, z), (.37, y, z + .012), .046, "tronc")
    for k in range(7):
        x = -.33 + k * .11
        box(b, x - .047, -.02, .615 + (k % 2) * .008, x + .047, .40, .640 + (k % 2) * .008, "bois")
    # Lanterne pendue sous la poutre et outils appuyés.
    rod(b, (.17, .335, .55), (.17, .335, .47), .005, "metal")
    decor.lantern(b, .17, .335, .40, .34)
    rod(b, (.45, .22, 0), (.41, .10, .40), .012, "bois")
    rod(b, (.33, .12, .375), (.49, .09, .385), .014, "metal", r1=.004)
    boulders(b, [(-.62, .16, .05, .15), (-.80, .02, .08, .20), (.66, .14, .05, .14), (.84, -.02, .08, .21), (-.50, .30, .02, .07), (.58, .34, .02, .06)], 4)
    return b.finish("mine_entrance")


def rails():
    """Deux mètres de voie, posée à même la terre (1 unité = 1 m), le long de Y."""
    b = Builder()
    rng = random.Random(3)
    for k in range(5):
        y = -.8 + k * .4
        box(b, -.52 + rng.uniform(-.05, .05), y - .07, 0, .52 + rng.uniform(-.05, .05), y + .07, .05, "tronc" if k % 2 else "bois")
    for x in (-.33, .33):
        box(b, x - .025, -1, .045, x + .025, 1, .085, "metal")
    return b.finish("rails")


def mine_cart():
    """Wagonnet chargé (1 unité = 1 m)."""
    b = Builder()
    rng = random.Random(8)
    for x in (-.33, .33):
        for y in (-.34, .34):
            wheel = bmesh.new()
            bmesh.ops.create_cone(wheel, cap_ends=True, segments=10, radius1=.13, radius2=.13, depth=.05)
            b.merge(wheel, lambda f: "metal", lambda co, x=x, y=y: Vector((x + co.z, y + co.x, .215 + co.y)))
            wheel.free()
    for y in (-.34, .34):
        rod(b, (-.36, y, .215), (.36, y, .215), .022, "metal")
    box(b, -.27, -.52, .26, .27, .52, .32, "colombage")
    low, high = (.30, .46, .32), (.42, .60, .86)
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for (ax, ay), (cx, cy) in zip(corners, corners[1:] + corners[:1]):
        a, c = Vector((ax * low[0], ay * low[1], low[2])), Vector((cx * low[0], cy * low[1], low[2]))
        d, e = Vector((cx * high[0], cy * high[1], high[2])), Vector((ax * high[0], ay * high[1], high[2]))
        inward = Vector((-(ax + cx) / 2, -(ay + cy) / 2, 0)) * .035
        for k in range(3):
            lo, hi = k / 3 + .008, (k + 1) / 3 - .008
            prism(b, [a.lerp(e, lo), c.lerp(d, lo), c.lerp(d, hi), a.lerp(e, hi)], inward, "bois")
        rod(b, a, e, .026, "metal", sides=6)
        rod(b, e, d, .022, "metal", sides=6)
    box(b, -.32, -.48, .34, .32, .48, .72, "minerai")
    for k in range(17):
        add_rock(b, Vector((rng.uniform(-.27, .27), rng.uniform(-.43, .43), .76 + rng.uniform(0, .11))), rng.uniform(.09, .15), rng, mat=("minerai", "minerai_clair", "roche_sombre")[k % 3], squash=.85)
    return b.finish("mine_cart")


def ore_pile():
    b = Builder()
    rng = random.Random(21)
    for k in range(34):
        a, r = rng.uniform(0, math.tau), math.sqrt(rng.random()) * .85
        add_rock(b, Vector((math.cos(a) * r, math.sin(a) * r * .8, (1 - r / .9) * .52)), rng.uniform(.14, .25), rng, mat=("minerai", "roche_sombre", "minerai_clair", "minerai")[k % 4], squash=.8)
    return b.finish("ore_pile")


def smelter():
    """Bas fourneau : une tour de pierre trapue, la gueule rouge, un soufflet et son appentis."""
    b = Builder()
    rng = random.Random(12)
    levels = [(0, .44), (.36, .39), (.74, .30), (1.12, .215), (1.36, .20)]
    for (z0, r0), (z1, r1) in zip(levels, levels[1:]):
        cylinder(b, 0, 0, z0, z1, r0, "pierre", segments=8, top_radius=r1)
    for z, r in ((.36, .405), (.74, .315), (1.12, .235)):
        cylinder(b, 0, 0, z - .02, z + .02, r, "pierre_sombre", segments=8)
    cylinder(b, 0, 0, 1.34, 1.40, .235, "pierre_sombre", segments=8)
    cylinder(b, 0, 0, 1.40, 1.408, .15, "braise", segments=8)
    # Gueule voûtée.
    face = .44 * math.cos(math.pi / 8)
    box(b, -.17, face - .06, 0, .17, face + .05, .30, "pierre_sombre")
    prism(b, [Vector((math.cos(t) * .17, face - .06, .30 + math.sin(t) * .13)) for t in [k / 6 * math.pi for k in range(7)]], Vector((0, .11, 0)), "pierre_sombre")
    box(b, -.10, face + .045, .03, .10, face + .056, .29, "braise")
    prism(b, [Vector((math.cos(t) * .10, face + .045, .29 + math.sin(t) * .08)) for t in [k / 6 * math.pi for k in range(7)]], Vector((0, .011, 0)), "braise")
    box(b, -.07, face + .05, 0, .07, face + .36, .022, "scorie")
    box(b, -.030, face + .055, .018, .030, face + .30, .028, "braise")
    # Moellons sur le fût.
    for k in range(46):
        a, z = rng.uniform(0, math.tau), rng.uniform(.06, 1.25)
        r = next(r0 + (r1 - r0) * (z - z0) / (z1 - z0) for (z0, r0), (z1, r1) in zip(levels, levels[1:]) if z0 <= z <= z1) * .955
        if abs(math.atan2(math.cos(a), math.sin(a))) < .5 and z < .5:
            continue
        turn = Matrix.Rotation(a, 3, "Z")
        w, h = rng.uniform(.035, .06), rng.uniform(.022, .034)
        stone = Builder()
        box(stone, r - .02, -w, z - h, r + .014, w, z + h, "pierre_sombre" if k % 3 else "roche")
        b.merge(stone.bm, lambda f, s=stone: s.materials[f.material_index], lambda co, t=turn: t @ co)
        stone.bm.free()
    # Appentis et soufflet.
    for x, y in ((.92, -.30), (.92, .30)):
        rod(b, (x, y, 0), (x, y, .50), .026, "colombage")
    quad = [Vector((.98, -.40, .48)), Vector((.98, .40, .48)), Vector((.30, .40, .70)), Vector((.30, -.40, .70))]
    prism(b, quad, Vector((0, 0, -.03)), "bois")
    for k in range(6):
        y = -.40 + k * .1334
        prism(b, [Vector((1.0, y + .006, .492)), Vector((1.0, y + .127, .492)), Vector((.29, y + .127, .722)), Vector((.29, y + .006, .722))], Vector((0, 0, -.014)), "bois" if k % 2 else "coupe")
    prism(b, [Vector((.46, -.03, .16)), Vector((.80, -.15, .13)), Vector((.86, 0, .13)), Vector((.80, .15, .13)), Vector((.46, .03, .16))], Vector((0, 0, .03)), "bois")
    prism(b, [Vector((.46, -.03, .20)), Vector((.80, -.15, .32)), Vector((.86, 0, .34)), Vector((.80, .15, .32)), Vector((.46, .03, .20))], Vector((0, 0, .03)), "bois")
    prism(b, [Vector((.50, -.035, .185)), Vector((.78, -.13, .155)), Vector((.78, -.13, .325)), Vector((.50, -.035, .215))], Vector((0, .26, 0)), "toile_rouge")
    rod(b, (.46, 0, .20), (.34, 0, .16), .028, "metal", r1=.015)
    # Lingots et scories.
    for k in range(5):
        box(b, .52 + (k % 3) * .075, .48, .03 * (k // 3), .58 + (k % 3) * .075, .60, .028 + .03 * (k // 3), "minerai_clair")
    for k in range(9):
        add_rock(b, Vector((-.52 - rng.uniform(0, .22), rng.uniform(-.1, .4), .03)), rng.uniform(.05, .10), rng, mat="scorie" if k % 2 else "minerai", squash=.8)
    return b.finish("smelter")


def headframe():
    """Chevalement : quatre jambes, une grande roue, un treuil au-dessus du puits."""
    b = Builder()
    for x in (-1, 1):
        for y in (-1, 1):
            rod(b, (x * .36, y * .36, 0), (x * .13, y * .13, 1.36), .030, "tronc", r1=.024)
    at = lambda z: .36 - .23 * z / 1.36
    for z in (.42, .86):
        r = at(z)
        for a, c in (((-r, -r), (r, -r)), ((r, -r), (r, r)), ((r, r), (-r, r)), ((-r, r), (-r, -r))):
            rod(b, (*a, z), (*c, z), .020, "colombage")
    for z0, z1 in ((.02, .42), (.42, .86), (.86, 1.30)):
        r0, r1 = at(z0), at(z1)
        for y in (-1, 1):
            rod(b, (-r0, y * r0, z0), (r1, y * r1, z1), .014, "bois")
        for x in (-1, 1):
            rod(b, (x * r0, r0, z0), (x * r1, -r1, z1), .014, "bois")
    box(b, -.22, -.22, 1.34, .22, .22, 1.38, "bois")
    # La roue, dans le plan YZ.
    hub, n, radius = Vector((0, 0, 1.60)), 14, .21
    p = lambda k, r=radius: hub + Vector((0, math.cos(k / n * math.tau) * r, math.sin(k / n * math.tau) * r))
    for k in range(n):
        rod(b, p(k), p(k + 1), .018, "metal", sides=6)
    for k in range(0, n, 2):
        rod(b, hub, p(k), .010, "bois", sides=5)
    rod(b, hub + Vector((-.13, 0, 0)), hub + Vector((.13, 0, 0)), .022, "metal")
    for x in (-.10, .10):
        rod(b, (x, -.17, 1.38), (x, 0, 1.61), .018, "tronc")
        rod(b, (x, .17, 1.38), (x, 0, 1.61), .018, "tronc")
    # Corde, benne et margelle.
    rod(b, (0, .205, 1.60), (0, .02, .40), .007, "chaume")
    cylinder(b, 0, .02, .24, .40, .062, "bois", segments=9, top_radius=.078)
    cylinder(b, 0, .02, .30, .32, .074, "metal", segments=9)
    for k in range(12):
        a = k / 12 * math.tau
        turn = Matrix.Rotation(a, 3, "Z")
        stone = Builder()
        box(stone, .17, -.052, 0, .245, .052, .13 + .012 * (k % 3), "pierre" if k % 3 else "pierre_sombre")
        b.merge(stone.bm, lambda f, s=stone: s.materials[f.material_index], lambda co, t=turn: t @ co + Vector((0, .02, 0)))
        stone.bm.free()
    cylinder(b, 0, .02, .01, .03, .17, "noir_galerie", segments=12)
    return b.finish("headframe")


def miner_house(name, w, d, wall, rise, roof, seed, lean=False):
    """Maison de mineur : murs de pierre épais, petites fenêtres, grosse cheminée."""
    b = Builder()
    rng = random.Random(seed)
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0, y0, 0, x1, y1, wall, "pierre")
    box(b, x0 - .025, y0 - .025, 0, x1 + .025, y1 + .025, .07, "pierre_sombre")
    for x in (x0, x1):
        for y in (y0, y1):
            for k in range(int((wall - .12) / .09)):
                s = .055 if k % 2 else .042
                box(b, x - s, y - (.097 - s), .07 + k * .09, x + s, y + (.097 - s), .07 + k * .09 + .082, "pierre_sombre" if k % 2 else "roche")
    dx = rng.uniform(-.12, .02) * w
    stones(b, x0 + .08, x1 - .08, .09, wall - .02, y1, rng, 26, avoid=[(dx - .15, dx + .15, .34), (x1 - .40, x1 - .06, .9)])
    back = Builder()
    stones(back, x0 + .08, x1 - .08, .09, wall - .02, y1, rng, 20)
    b.merge(back.bm, lambda f: back.materials[f.material_index], lambda co: Vector((-co.x, -co.y, co.z)))
    back.bm.free()
    gable_roof(b, x0, x1, d / 2, wall, rise, roof, gable_mat="bois")
    door(b, dx, y1, h=.29)
    box(b, dx - .16, y1, .315, dx + .16, y1 + .035, .355, "colombage")
    window(b, x1 - .22, y1, wall * .60, w=.11, h=.11, lit=True, shutters=False)
    box(b, x1 - .31, y1, wall * .60 + .075, x1 - .13, y1 + .03, wall * .60 + .105, "colombage")
    # Cheminée adossée au pignon, plus large en bas.
    box(b, x0 - .13, -.16, 0, x0 + .02, .12, wall * .75, "pierre_sombre")
    box(b, x0 - .11, -.11, wall * .75, x0 + .02, .07, wall + rise + .16, "pierre")
    box(b, x0 - .125, -.125, wall + rise + .14, x0 + .035, .085, wall + rise + .19, "pierre_sombre")
    if lean:
        # Bûcher sous un petit toit.
        for y in (y0 + .10, y1 - .14):
            rod(b, (x1 + .30, y, 0), (x1 + .30, y, .27), .018, "colombage")
        prism(b, [Vector((x1, y0 + .04, .40)), Vector((x1, y1 - .08, .40)), Vector((x1 + .36, y1 - .08, .27)), Vector((x1 + .36, y0 + .04, .27))], Vector((0, 0, -.025)), "bois")
        for k in range(15):
            y = y0 + .16 + (k % 5) * .115
            z = .045 + (k // 5) * .075
            rod(b, (x1 + .04, y, z), (x1 + .27, y, z), .036, "coupe" if k % 4 == 0 else "tronc")
    else:
        taverne.barrel(b, x0 + .16, y1 + .10, 0, .055, .15)
    # Pioche et seau près de la porte.
    rod(b, (dx + .20, y1 + .07, 0), (dx + .19, y1 + .012, .25), .008, "bois")
    rod(b, (dx + .13, y1 + .02, .235), (dx + .25, y1 + .02, .235), .010, "metal", r1=.003)
    cylinder(b, dx - .22, y1 + .09, 0, .075, .032, "bois", segments=8, top_radius=.04)
    return b.finish(name)


def sorting_shed():
    """Halle de tri : toit sur poteaux, table, trémie et minerai trié."""
    b = Builder()
    rng = random.Random(31)
    for x in (-.55, 0, .55):
        for y, h in ((-.32, .58), (.32, .46)):
            rod(b, (x, y, 0), (x, y, h), .026, "colombage")
            box(b, x - .045, y - .045, 0, x + .045, y + .045, .035, "pierre_sombre")
    quad = [Vector((-.66, .44, .45)), Vector((.66, .44, .45)), Vector((.66, -.42, .64)), Vector((-.66, -.42, .64))]
    prism(b, quad, Vector((0, 0, -.03)), "bois")
    decor.shingles(b, quad, "ardoise")
    box(b, -.55, -.36, 0, .55, -.33, .30, "bois")
    box(b, -.44, -.10, .16, .20, .16, .185, "bois")
    for x in (-.41, .17):
        for y in (-.07, .13):
            box(b, x - .016, y - .016, 0, x + .016, y + .016, .16, "colombage")
    for k in range(9):
        add_rock(b, Vector((rng.uniform(-.38, .14), rng.uniform(-.05, .11), .20)), rng.uniform(.025, .045), rng, mat=("minerai", "minerai_clair", "roche")[k % 3], squash=.9)
    for cx, mat in ((.36, "minerai_clair"), (-.30, "roche_sombre")):
        y = .28 if cx < 0 else .10
        for x in (-1, 1):
            box(b, cx + x * .11 - .010, y - .10, 0, cx + x * .11 + .010, y + .10, .13, "bois")
            box(b, cx - .11, y + x * .10 - .010, 0, cx + .11, y + x * .10 + .010, .13, "bois")
        for k in range(8):
            add_rock(b, Vector((cx + rng.uniform(-.07, .07), y + rng.uniform(-.06, .06), .10 + rng.uniform(0, .04))), .05, rng, mat=mat, squash=.9)
    return b.finish("sorting_shed")


def die():
    """Dé d'os taillé, un peu usé : cube de deux unités, coins adoucis. Le un est en haut, le six en bas."""
    b = Builder()
    cube = bmesh.new()
    bmesh.ops.create_cube(cube, size=2)
    bmesh.ops.bevel(cube, geom=cube.edges[:] + cube.verts[:], offset=.17, segments=2, profile=.6, affect="EDGES")
    b.merge(cube, lambda f: "ivoire")
    cube.free()
    g = .46
    spots = {1: [(0, 0)], 2: [(-g, -g), (g, g)], 3: [(-g, -g), (0, 0), (g, g)], 4: [(-g, -g), (g, g), (-g, g), (g, -g)], 5: [(-g, -g), (g, g), (-g, g), (g, -g), (0, 0)], 6: [(-g, -g), (-g, 0), (-g, g), (g, -g), (g, 0), (g, g)]}
    # Normale de chaque face, et ses deux axes.
    faces = {1: ((0, 0, 1), (1, 0, 0)), 6: ((0, 0, -1), (1, 0, 0)), 2: ((0, -1, 0), (1, 0, 0)), 5: ((0, 1, 0), (1, 0, 0)), 3: ((1, 0, 0), (0, 1, 0)), 4: ((-1, 0, 0), (0, 1, 0))}
    for value, (normal, side) in faces.items():
        n, u = Vector(normal), Vector(side)
        v = n.cross(u)
        for x, y in spots[value]:
            r = .26 if value == 1 else .175
            prism(b, [n * .97 + u * (x + math.cos(t) * r) + v * (y + math.sin(t) * r) for t in [k / 10 * math.tau for k in range(10)]], n * .042, "toile_rouge" if value == 1 else "encre_de")
    return b.finish("die")


MODELS = {
    "mine_entrance": mine_entrance, "rails": rails, "mine_cart": mine_cart, "ore_pile": ore_pile, "smelter": smelter, "headframe": headframe, "sorting_shed": sorting_shed,
    "miner_house_a": lambda: miner_house("miner_house_a", .84, .74, .40, .34, "ardoise", 5), "miner_house_b": lambda: miner_house("miner_house_b", .98, .80, .46, .38, "chaume", 9, lean=True),
    "die": die,
}


def main():
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, build in MODELS.items():
        if only and name not in only:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build()
        obj.name = name
        decor.export(obj, os.path.join(GENERATED, "gestures" if name == "die" else "village", name + ".glb"))


if __name__ == "__main__":
    main()
