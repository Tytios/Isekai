"""Outils et pièces des gestes vus à la première personne : marteler, panser. Et les pierres plates à ramasser.

Unités : le mètre. Repère Godot après export : X = la longueur, Y = le haut. (Blender : Z est le haut.)
 - outils tenus : la poignée passe par l'origine ;
 - pièces à travailler : couchées le long de X, posées sur l'enclume (dessous à 0).

Usage : blender -b -P generer_gestes.py -- [nom d'un seul modèle]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(__file__))
import generer_decor as decor  # noqa: E402
from generer_decor import Builder, add_rock, box, cylinder, prism  # noqa: E402
from mathutils import Vector  # noqa: E402

decor.PALETTE.update({
    "fer_brut": ((0.150, 0.150, 0.165), 0.6), "acier": ((0.330, 0.345, 0.380), 0.38), "rouille": ((0.200, 0.085, 0.045), 0.95), "cuivre": ((0.420, 0.190, 0.080), 0.42),
    "feuille_fraiche": ((0.110, 0.250, 0.070), 0.9), "feuille_pilee": ((0.060, 0.130, 0.040), 1.0),
    "sable": ((0.560, 0.430, 0.240), 1.0), "manche_bois": ((0.230, 0.140, 0.075), 0.9), "cuir": ((0.110, 0.062, 0.036), 0.95), "souche": ((0.140, 0.095, 0.060), 1.0), "aubier": ((0.330, 0.240, 0.150), 1.0),
    "brique": ((0.150, 0.068, 0.048), 1.0), "pierre_plate": ((0.235, 0.240, 0.250), 0.95), "pierre_travail": ((0.105, 0.108, 0.112), 1.0), "linge": ((0.560, 0.510, 0.420), 1.0), "linge_ombre": ((0.420, 0.375, 0.300), 1.0), "terre_battue": ((0.055, 0.040, 0.028), 1.0),
})


def rod(b, x0, x1, r0, r1, mat, segments=8, y=0.0, z=0.0):
    """Tige à pans le long de X."""
    ring = lambda x, r: [Vector((x, y + math.cos(k / segments * math.tau) * r, z + math.sin(k / segments * math.tau) * r)) for k in range(segments)]
    loft(b, ring(x0, r0), ring(x1, r1), mat)


def loft(b, first, last, mat):
    """Volume fermé entre deux contours de même nombre de points."""
    n = len(first)
    verts = [b.bm.verts.new(p) for p in [*first, *last]]
    faces = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))] + [(k, n + k, n + (k + 1) % n, (k + 1) % n) for k in range(n)]
    b.solid(verts, faces, lambda _: mat)


def hammer():
    """Marteau de forgeron : le poing à l'origine, la tête du côté du pouce (−X), la frappe vers le haut du modèle (+Z)."""
    b = Builder()
    rod(b, 0.075, 0.045, 0.012, 0.017, "manche_bois", 6)
    rod(b, 0.045, -0.055, 0.017, 0.014, "cuir", 6)
    rod(b, -0.055, -0.285, 0.013, 0.012, "manche_bois", 6)
    x = -0.262
    octagon = lambda z, r: [Vector((x + math.cos((k + .5) / 8 * math.tau) * r, math.sin((k + .5) / 8 * math.tau) * r, z)) for k in range(8)]
    loft(b, octagon(-0.014, 0.024), octagon(0.030, 0.027), "fer_brut")
    loft(b, octagon(0.030, 0.027), octagon(0.052, 0.031), "fer_brut")
    loft(b, octagon(0.052, 0.031), octagon(0.060, 0.027), "acier")
    # Panne : le bout opposé s'aplatit en coin.
    wedge = [Vector((x - 0.026, -0.006, -0.066)), Vector((x + 0.026, -0.006, -0.066)), Vector((x + 0.026, 0.006, -0.066)), Vector((x - 0.026, 0.006, -0.066))]
    base = [Vector((x - 0.022, -0.022, -0.014)), Vector((x + 0.022, -0.022, -0.014)), Vector((x + 0.022, 0.022, -0.014)), Vector((x - 0.022, 0.022, -0.014))]
    loft(b, wedge, base, "fer_brut")
    return b.finish("hammer")


def field_hammer():
    """Maillet de fortune : un galet lié à une branche. Mêmes cotes que le marteau, donc même prise et même frappe."""
    rng, b = random.Random(21), Builder()
    rod(b, 0.075, 0.045, 0.013, 0.016, "manche_bois", 6)
    rod(b, 0.045, -0.285, 0.016, 0.014, "manche_bois", 6)
    x = -0.262
    add_rock(b, Vector((x, 0, -0.002)), 0.046, rng, "caillou", .92)
    octagon = lambda z, r: [Vector((x + math.cos((k + .5) / 7 * math.tau) * r * rng.uniform(.93, 1.05), math.sin((k + .5) / 7 * math.tau) * r, z)) for k in range(7)]
    loft(b, octagon(-0.050, 0.026), octagon(0.012, 0.039), "caillou")
    loft(b, octagon(0.012, 0.039), octagon(0.060, 0.028), "pierre_plate")
    for z in (-0.012, 0.006):
        loft(b, octagon(z - .005, 0.042), octagon(z + .005, 0.043), "cuir")
    rod(b, x + 0.052, x + 0.030, 0.019, 0.021, "cuir", 7)
    return b.finish("field_hammer")


def mortar():
    """Mortier creusé dans une pierre, des feuilles à piler dedans. Posé à 0, le bord à 8 cm."""
    rng, b = random.Random(4), Builder()
    n = 12
    wob = [rng.uniform(.95, 1.05) for _ in range(n)]
    ring = lambda z, r: [b.bm.verts.new((math.cos(k / n * math.tau) * r * wob[k], math.sin(k / n * math.tau) * r * wob[k], z)) for k in range(n)]
    rings = [ring(0, .070), ring(.035, .108), ring(.080, .122), ring(.082, .098), ring(.050, .088), ring(.030, .060)]
    verts, faces = [v for r in rings for v in r], [tuple(range(n - 1, -1, -1)), tuple(5 * n + k for k in range(n))]
    for i in range(5):
        faces += [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for k in range(n)]
    b.solid(verts, faces, lambda f: "pierre_plate" if 2 + 2 * n <= f < 2 + 3 * n else "pierre_travail")
    loft(b, [Vector((math.cos(k / 9 * math.tau) * .070, math.sin(k / 9 * math.tau) * .070, .032)) for k in range(9)], [Vector((math.cos(k / 9 * math.tau) * .080, math.sin(k / 9 * math.tau) * .080, .044)) for k in range(9)], "feuille_pilee")
    for i in range(26):
        a, r, turn, size = rng.uniform(0, math.tau), .074 * math.sqrt(rng.random()), rng.uniform(0, math.tau), rng.uniform(.016, .026)
        c, way, side = Vector((math.cos(a) * r, math.sin(a) * r, .046 + rng.uniform(0, .006))), Vector((math.cos(turn), math.sin(turn), rng.uniform(-.1, .35))), Vector((-math.sin(turn), math.cos(turn), rng.uniform(-.2, .2)))
        low = [c - way * size, c + side * size * .42, c + way * size, c - side * size * .42]
        loft(b, low, [p + Vector((0, 0, .0022)) for p in low], rng.choice(("feuille_fraiche", "feuille_fraiche", "feuille_pilee")))
    return b.finish("mortar")


def pestle():
    """Pilon : tenu à l'origine, la tête du côté du petit doigt (+X)."""
    b = Builder()
    rod(b, -0.075, -0.060, 0.013, 0.019, "caillou", 9)
    rod(b, -0.060, 0.055, 0.0165, 0.0165, "caillou", 9)
    rod(b, 0.055, 0.112, 0.0165, 0.027, "caillou", 9)
    rod(b, 0.112, 0.132, 0.027, 0.017, "pierre_plate", 9)
    return b.finish("pestle")


def section(z, x0, x1, y):
    return [Vector((x0, -y, z)), Vector((x1, -y, z)), Vector((x1, y, z)), Vector((x0, y, z))]


def anvil():
    """Enclume sur sa souche ; la table est à Z = 0, la corne part vers −X."""
    b = Builder()
    loft(b, section(-0.085, -0.15, 0.17, 0.058), section(-0.012, -0.17, 0.20, 0.068), "fer_brut")
    loft(b, section(-0.012, -0.17, 0.20, 0.068), section(0.0, -0.165, 0.195, 0.063), "acier")
    ring = [Vector((-0.168, math.cos(k / 8 * math.tau) * 0.055, -0.045 + math.sin(k / 8 * math.tau) * 0.036)) for k in range(8)]
    tip = [Vector((-0.36, math.cos(k / 8 * math.tau) * 0.010, -0.020 + math.sin(k / 8 * math.tau) * 0.008)) for k in range(8)]
    loft(b, ring, tip, "fer_brut")
    loft(b, section(-0.19, -0.075, 0.085, 0.040), section(-0.085, -0.10, 0.12, 0.052), "fer_brut")
    loft(b, section(-0.245, -0.15, 0.16, 0.085), section(-0.19, -0.09, 0.10, 0.050), "fer_brut")
    cylinder(b, 0, 0, -0.75, -0.255, 0.27, "souche", segments=11, top_radius=0.235)
    cylinder(b, 0, 0, -0.255, -0.245, 0.225, "aubier", segments=11)
    cylinder(b, 0, 0, -0.36, -0.325, 0.255, "fer_brut", segments=11)
    return b.finish("anvil")


def hearth():
    """Foyer de la forge, vu de loin derrière l'enclume : briques, braises, hotte dans l'ombre."""
    rng, b = random.Random(9), Builder()
    for row in range(4):
        x = -0.72 + (0.0 if row % 2 else -0.11)
        while x < 0.70:
            w = rng.uniform(0.19, 0.24)
            box(b, x, -0.34, row * 0.125, x + w - 0.012, -0.22 + rng.uniform(-.01, .012), row * 0.125 + 0.113, rng.choice(("brique", "brique", "pierre_sombre")))
            x += w
    box(b, -0.80, -0.225, 0.0, 0.76, 0.42, 0.44, "pierre_sombre")
    box(b, -0.84, -0.36, 0.50, 0.80, 0.44, 0.545, "pierre_plate")
    for _ in range(46):
        x, y, r = rng.uniform(-.44, .44), rng.uniform(-.20, .24), rng.uniform(.030, .062)
        add_rock(b, Vector((x, y, 0.55 + rng.uniform(0, .05) * (1 - abs(x)))), r, rng, "braise" if rng.random() < .55 else "cendre", .7)
    box(b, -0.80, 0.30, 0.545, 0.76, 0.46, 1.5, "brique")
    return b.finish("hearth")


def stone_block():
    """Travail à froid : une grosse pierre plate sur une souche, sans rien d'autre."""
    rng, b = random.Random(5), Builder()
    n = 9
    shape = [(math.cos((k + rng.uniform(-.25, .25)) / n * math.tau), math.sin((k + rng.uniform(-.25, .25)) / n * math.tau), rng.uniform(.86, 1.1)) for k in range(n)]
    ring = lambda z, r: [Vector((c * r * w * 1.45, s * r * w, z)) for c, s, w in shape]
    loft(b, ring(-0.10, 0.150), ring(-0.035, 0.175), "pierre_sombre")
    loft(b, ring(-0.035, 0.175), ring(0.0, 0.155), "pierre_travail")
    cylinder(b, 0, 0, -0.75, -0.11, 0.25, "souche", segments=10, top_radius=0.215)
    cylinder(b, 0, 0, -0.11, -0.10, 0.205, "aubier", segments=10)
    return b.finish("stone_block")


def tongs():
    """Pince : tenue à l'origine, mâchoires vers +X."""
    b = Builder()
    for s in (-1, 1):
        rod(b, -0.10, 0.17, 0.006, 0.007, "fer_brut", 5, z=s * 0.010)
        loft(b, [Vector((0.17, y, z + s * 0.008)) for y, z in ((-.008, -.007), (.008, -.007), (.008, .007), (-.008, .007))],
             [Vector((0.262, y, z + s * 0.011)) for y, z in ((-.011, -.004), (.011, -.004), (.011, .004), (-.011, .004))], "fer_brut")
    cylinder(b, 0.17, 0, -0.018, 0.018, 0.013, "acier", segments=7)
    return b.finish("tongs")


def blade(name, length, width, metal, guard=False, cuts=9):
    """Lame couchée, pointe vers +X, en tronçons pour pouvoir plier. La soie est vers −X."""
    b = Builder()
    x0 = -length * 0.42
    half = lambda t: width * (1.0 if t < .72 else max(.04, 1 - ((t - .72) / .28) ** 1.4))
    outline = lambda t: [Vector((x0 + t * length, y, z)) for y, z in ((-half(t), .005), (0, 0), (half(t), .005), (0, .011))]
    for k in range(cuts):
        loft(b, outline(k / cuts), outline((k + 1) / cuts), metal if not (metal == "acier" and k in (2, 6) and name == "piece_blade") else "rouille")
    rod(b, x0 - 0.13, x0, 0.007, 0.010, "fer_brut", 5, z=0.006)
    if guard:
        rod(b, x0 - 0.12, x0 - 0.012, 0.016, 0.014, "cuir", 6, z=0.008)
    return b.finish(name)


def ingot():
    b = Builder()
    loft(b, section(0.0, -0.085, 0.085, 0.032), section(0.034, -0.070, 0.070, 0.021), "fer_brut")
    return b.finish("piece_ingot")


def axe_head():
    b = Builder()
    box(b, -0.055, -0.030, 0.0, 0.010, 0.030, 0.034, "fer_brut")
    loft(b, [Vector((0.010, y, z)) for y, z in ((-.030, .004), (.030, .004), (.030, .030), (-.030, .030))],
         [Vector((0.120, y, z)) for y, z in ((-.085, .012), (.085, .012), (.085, .018), (-.085, .018))], "acier")
    return b.finish("piece_axe")


def coins():
    """Deux vieilles pièces, l'une sur l'autre : bientôt une boucle."""
    b = Builder()
    cylinder(b, 0.0, 0.0, 0.0, 0.006, 0.026, "cuivre", segments=11)
    cylinder(b, 0.012, 0.010, 0.006, 0.012, 0.025, "cuivre", segments=10)
    return b.finish("piece_coin")


def rough_stone():
    rng, b = random.Random(3), Builder()
    shape = [rng.uniform(.88, 1.08) for _ in range(8)]
    ring = lambda z, r: [Vector((math.cos(k / 8 * math.tau) * r * 1.8 * shape[k], math.sin(k / 8 * math.tau) * r * shape[k], z)) for k in range(8)]
    loft(b, ring(0.0, 0.042), ring(0.018, 0.052), "pierre_plate")
    loft(b, ring(0.018, 0.052), ring(0.036, 0.043), "pierre_plate")
    return b.finish("piece_stone")


def bandage_roll():
    """Rouleau de linge, son axe le long de X."""
    b = Builder()
    rod(b, -0.028, 0.028, 0.030, 0.030, "linge", 12)
    for s in (-1, 1):
        rod(b, s * 0.028, s * 0.030, 0.021, 0.019, "linge_ombre", 10)
        rod(b, s * 0.030, s * 0.031, 0.009, 0.008, "cuir", 8)
    return b.finish("bandage_roll")


def flat_stones():
    """Pierres plates à ramasser, à l'échelle du monde."""
    rng, b = random.Random(12), Builder()
    for x, y, z, r in ((0, 0, .05, .30), (.05, -.03, .15, .24), (-.03, .03, .235, .17), (.46, .16, .04, .19), (-.40, .24, .04, .16), (.12, -.44, .03, .13)):
        add_rock(b, Vector((x, y, z)), r, rng, "caillou" if rng.random() < .6 else "roche", .28)
    return b.finish("flat_stones")


def find_stone():
    """Pierres à lancer, trois à la fois : une seule se perdrait dans l'herbe."""
    rng, b = random.Random(31), Builder()
    for x, y, r in ((0, .04, .17), (.24, -.07, .12), (-.17, -.17, .10)):
        add_rock(b, Vector((x, y, r * .55)), r, rng, "pierre_plate", .85)
    return b.finish("stone")


def find_branch():
    """Branche morte couchée le long de X, un rameau cassé de chaque côté."""
    b = Builder()
    joints = [(-.62, .045, 0), (-.22, .040, .05), (.18, .033, .02), (.62, .016, .09)]
    for (x0, r0, y0), (x1, r1, y1) in zip(joints, joints[1:]):
        ring = lambda x, r, y: [Vector((x, y + math.cos(k / 6 * math.tau) * r, .05 + math.sin(k / 6 * math.tau) * r)) for k in range(6)]
        loft(b, ring(x0, r0, y0), ring(x1, r1, y1), "souche")
    for x, y, side in ((-.10, .04, 1), (.24, .03, -1)):
        a, d = Vector((x, y, .055)), Vector((.17, side * .20, .10))
        ring = lambda p, r: [p + Vector((-side * .7, .7, 0)) * (math.cos(k / 5 * math.tau) * r) + Vector((0, 0, math.sin(k / 5 * math.tau) * r)) for k in range(5)]
        loft(b, ring(a, .024), ring(a + d, .011), "souche")
        loft(b, ring(a + d, .011), ring(a + d * 1.03, .010), "aubier")
    loft(b, [Vector((-.622, math.cos(k / 6 * math.tau) * .040, .05 + math.sin(k / 6 * math.tau) * .040)) for k in range(6)], [Vector((-.634, math.cos(k / 6 * math.tau) * .030, .05 + math.sin(k / 6 * math.tau) * .030)) for k in range(6)], "aubier")
    return b.finish("branch")


def find_sand():
    """Petit tas de sable, bas et irrégulier."""
    rng, b = random.Random(8), Builder()
    n, wob = 11, [random.Random(8 + k).uniform(.86, 1.12) for k in range(11)]
    ring = lambda z, r: [b.bm.verts.new((math.cos(k / n * math.tau) * r * wob[k], math.sin(k / n * math.tau) * r * wob[k], z + (rng.uniform(-.008, .008) if z > 0 else 0))) for k in range(n)]
    rings = [ring(0, .36), ring(.075, .235), ring(.150, .095)]
    top = b.bm.verts.new((.01, 0, .175))
    faces = [tuple(range(n - 1, -1, -1))] + [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(2) for k in range(n)] + [(2 * n + k, 2 * n + (k + 1) % n, 3 * n) for k in range(n)]
    b.solid([v for r in rings for v in r] + [top], faces, lambda _: "sable")
    return b.finish("sand")


FINDS = {"stone": find_stone, "branch": find_branch, "sand": find_sand}

MODELS = {
    "hammer": hammer, "field_hammer": field_hammer, "mortar": mortar, "pestle": pestle, "anvil": anvil, "hearth": hearth, "stone_block": stone_block, "tongs": tongs, "bandage_roll": bandage_roll,
    "piece_blade": lambda: blade("piece_blade", 0.40, 0.024, "acier", guard=True), "piece_long_blade": lambda: blade("piece_long_blade", 0.50, 0.024, "acier"),
    "piece_dagger": lambda: blade("piece_dagger", 0.25, 0.021, "acier"), "piece_ingot": ingot, "piece_axe": axe_head, "piece_coin": coins, "piece_stone": rough_stone,
}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Models", "Generated")
    for name, build in MODELS.items():
        if not argv or name in argv:
            decor.clear_scene()
            decor.export(build(), os.path.join(out, "gestures", name + ".glb"))
    for name, build in FINDS.items():
        if not argv or name in argv:
            decor.clear_scene()
            decor.export(build(), os.path.join(out, "finds", name + ".glb"))
    if not argv or "flat_stones" in argv:
        decor.clear_scene()
        decor.export(flat_stones(), os.path.join(out, "gather", "flat_stones.glb"))


if __name__ == "__main__":
    main()
