"""Bestiaire : gobelins, squelettes, bandit, golem, spectre, sanglier, ours, araignée, limon de braise.

Usage : blender -b -P generer_monstres.py -- <Assets/Models> [dossier de rendus de contrôle] [noms…]

Modèles originaux. Les bipèdes partagent le squelette et la bibliothèque d'animations des
personnages, les quadrupèdes ceux du loup, le limon celui du slime. L'araignée a son propre
squelette, animé ici.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
from mathutils import Matrix, Vector

import generer_personnages as people
from atelier import Mesh, export, render_sheet, reset
from generer_creatures import dress, load, slime
from generer_personnages import CHEST, HEAD, HIPS, SPINE, cloak, hood_up, pouch, robe, skirt_weight, strap, tassets

PIVOT = Vector((0, .006, 2.0))


def on_head(m, scale, build):
    """Détails de tête (oreilles, couronne) : même agrandissement que la tête elle-même."""
    start = len(m.verts)
    build()
    m.since(start, lambda p: PIVOT + (p - PIVOT) * scale)


# ------------------------------------------------------------------ gobelins

def goblin_face(m, skin, scale, tusks=False):
    def details():
        for x in (-1, 1):
            m.solid([(x * .070, -.030, 2.205), (x * .078, .035, 2.190), (x * .072, -.010, 2.110), (x * .150, .020, 2.215), (x * .310, .085, 2.265)],
                    [(0, 3, 2), (0, 1, 3), (1, 2, 3), (3, 4, 2), (0, 4, 3), (0, 2, 4)], skin, HEAD)
            m.spike((x * .030, -.108, 2.062), (x * .036, -.150, 2.118 if tusks else 2.090), .014 if tusks else .009, "croc", HEAD)
        m.solid([(0, -.112, 2.190), (-.026, -.112, 2.118), (.026, -.112, 2.118), (0, -.205, 2.098), (0, -.118, 2.092)],
                [(0, 1, 3), (0, 3, 2), (1, 4, 3), (4, 2, 3)], skin, HEAD)
    on_head(m, scale, details)


def extra_goblin(m):
    goblin_face(m, "peau_gobelin", 1.5)
    m.loft([(1.850, .165, .125, 0, .015, CHEST), (1.930, .150, .120, 0, .022, CHEST), (1.985, .110, .095, 0, .018, CHEST)], "cuir", caps=(False, False))
    strap(m, "cuir_sombre")
    pouch(m, -.150, .040, "cuir_clair")
    pouch(m, .150, .050, "cuir")


def extra_shaman(m):
    goblin_face(m, "peau_gobelin_sombre", 1.5)
    for i in range(9):  # collier d'os
        a = math.radians(-80 + i * 20)
        m.spike((math.sin(a) * .150, -math.cos(a) * .125 - .015, 1.860 - .06 * math.cos(a)), (math.sin(a) * .165, -math.cos(a) * .150 - .02, 1.765 - .06 * math.cos(a)), .017, "os", CHEST)

    def crest():  # plumes
        for k, (dx, h) in enumerate(((-.10, .22), (-.05, .30), (0, .34), (.05, .30), (.10, .22))):
            m.solid([(dx * .7 - .016, .030, 2.32), (dx * .7 + .016, .030, 2.32), (dx * 1.8 + .022, .090, 2.32 + h * .7), (dx * 2.0, .110, 2.32 + h), (dx * 1.8 - .022, .090, 2.32 + h * .7), (dx * 1.3, .085, 2.40)],
                    [(0, 1, 2, 3, 4), (5, 4, 3), (5, 3, 2), (5, 2, 1), (5, 1, 0), (5, 0, 4)], ("violet_sombre", "poison", "bordeaux", "poison", "violet_sombre")[k], HEAD)
        m.gem((0, -.112, 2.300), .022, .014, .032, "poison", HEAD)
    on_head(m, 1.5, crest)


def extra_chief(m):
    goblin_face(m, "peau_gobelin_sombre", 1.32, True)
    m.loft([(1.800, .300, .180, 0, .015, CHEST), (1.900, .275, .175, 0, .025, CHEST), (1.985, .150, .115, 0, .025, CHEST)], "fourrure", caps=(False, False), sides=10)
    for i in range(16):
        a = i / 16 * math.tau
        m.spike((math.cos(a) * .260, .018 + math.sin(a) * .155, 1.870), (math.cos(a) * .360, .015 + math.sin(a) * .230, 1.770), .058, "fourrure" if i % 2 else "fourrure_claire", CHEST)

    def crown():
        m.loft([(2.285, .112, .124, 0, .010, HEAD), (2.345, .108, .120, 0, .012, HEAD)], "rouille", sides=8, caps=(False, True))
        for i in range(7):
            a = i / 7 * math.tau - math.pi / 2
            m.spike((math.cos(a) * .104, .010 + math.sin(a) * .115, 2.330), (math.cos(a) * .140, .010 + math.sin(a) * .155, 2.480 if i % 2 == 0 else 2.420), .024, "os", HEAD)
    on_head(m, 1.32, crown)
    for x in (-1, 1):
        m.poly([(x * .060, -.190, 1.780), (x * .085, -.190, 1.780), (x * .160, -.160, 1.600), (x * .140, -.165, 1.600)], "braise", CHEST)


def extra_bandit(m):
    hood_up(m, "cuir_sombre")
    cloak(m, "cuir_sombre", .80, "bordeaux", width=.22)
    strap(m, "cuir_clair")
    pouch(m, .175, .030, "cuir_clair")


GOBLIN = dict(peau="peau_gobelin", carrure=.80, torse="cuir_sombre", manches=("cuir", "peau_gobelin", "cuir_sombre"), pantalon="cuir_sombre", bottes=("cuir", "cuir_clair"), tige=.34, ceinture="cuir_clair", boucle="os",
              jupe=(1.00, .05, "cuir", "cuir_sombre"), cheveux=("couronne", "peau_gobelin"), iris="lave_claire", tete=1.5, levres="nuit", extra=extra_goblin)
SPECS = {
    "gobelin": GOBLIN,
    "gobelin_chaman": dict(GOBLIN, peau="peau_gobelin_sombre", torse="violet_sombre", manches=("violet_sombre", "peau_gobelin_sombre", None), ceinture="os_sombre", jupe=(.42, .13, "violet_sombre", "bordeaux"), cheveux=("couronne", "peau_gobelin_sombre"), iris="poison", extra=extra_shaman),
    "chef_gobelin": dict(GOBLIN, peau="peau_gobelin_sombre", carrure=1.42, ventre=.05, torse="peau_gobelin_sombre", torse_nu=True, manches=("peau_gobelin_sombre", "peau_gobelin_sombre", "rouille"), lames="acier_sombre", epaulieres=("rouille", "acier_sombre"), pointes="os",
                         genouilleres="rouille", bottes=("fourrure", "fourrure_claire"), tige=.50, jupe=(.92, .07, "fourrure", "bordeaux"), cheveux=("couronne", "peau_gobelin_sombre"), iris="braise", tete=1.32, extra=extra_chief),
    "bandit": dict(peau="peau", carrure=1.06, torse="cuir", manches=("lin", "lin", "cuir_sombre"), pantalon="anthracite", bottes=("cuir_sombre", "cuir"), tige=.58, ceinture="bordeaux", boucle="acier", gants="cuir_sombre", epaulieres=("cuir_sombre", "acier_sombre"),
                   jupe=(1.00, .05, "cuir", "cuir_sombre"), cheveux=("plat", "cheveux_noirs"), iris="acier", masque="bordeaux", extra=extra_bandit),
}


# ------------------------------------------------------------------ squelettes

def skeleton(archer):
    m, bone, dark = Mesh(), "os", "os_sombre"
    # Colonne, vertèbre par vertèbre.
    for k in range(11):
        z = 1.20 + k * .072
        w = HIPS if z < 1.28 else SPINE if z < 1.56 else CHEST
        m.loft([(z, .030, .032, 0, .040, w), (z + .026, .040, .042, 0, .040, w), (z + .055, .030, .032, 0, .040, w)], bone if k % 2 else dark, sides=6)
    m.loft([(1.95, .026, .028, 0, .025, CHEST), (2.06, .028, .030, 0, .015, HEAD)], dark, sides=6)
    # Bassin.
    for x in (-1, 1):
        m.plate([(x * .015, .060, 1.255), (x * .150, .030, 1.290), (x * .165, -.030, 1.225), (x * .100, -.050, 1.120), (x * .020, .010, 1.100)], (x * .110, -.075, 1.200), bone, HIPS)
        m.plate([(x * .015, .070, 1.255), (x * .150, .040, 1.290), (x * .165, -.020, 1.225), (x * .100, -.040, 1.120), (x * .020, .020, 1.100)], (x * .090, .090, 1.200), bone, HIPS)
    # Cage thoracique : côtes ouvertes devant, sternum.
    for k, (z, rx, ry) in enumerate(((1.545, .118, .098), (1.605, .150, .118), (1.670, .172, .130), (1.735, .180, .130), (1.800, .166, .115), (1.860, .128, .090))):
        w = SPINE if z < 1.56 else CHEST
        for x in (-1, 1):
            arc = [(x * math.sin(math.radians(a)) * rx, .015 - math.cos(math.radians(a)) * ry, z - .040 * math.cos(math.radians(a / 2))) for a in ((14 if k > 1 else 42), 55, 95, 135, 172)]
            for p, q in zip(arc, arc[1:]):
                p, q = Vector(p), Vector(q)
                out = Vector(((p.x + q.x) / 2, (p.y + q.y) / 2 - .015, 0)).normalized() * .013
                h = Vector((0, 0, .015))
                m.solid([p + h, p - h, p + out, q + h, q - h, q + out, p - out, q - out], [(0, 2, 5, 3), (2, 1, 4, 5), (1, 6, 7, 4), (6, 0, 3, 7)], bone, w)
    m.plate([(-.026, -.112, 1.860), (.026, -.112, 1.860), (.022, -.122, 1.640), (0, -.118, 1.600), (-.022, -.122, 1.640)], (0, -.142, 1.750), dark, CHEST)
    # Crâne : front haut, orbites creuses, mâchoire séparée.
    m.loft([(2.115, .064, .060, 0, -.018, HEAD), (2.160, .090, .096, 0, -.006, HEAD), (2.235, .102, .118, 0, .004, HEAD), (2.310, .094, .112, 0, .008, HEAD), (2.370, .052, .066, 0, .012, HEAD)], bone, sides=8)
    m.loft([(2.020, .038, .038, 0, -.060, HEAD), (2.050, .062, .062, 0, -.044, HEAD), (2.085, .066, .064, 0, -.034, HEAD)], bone, sides=8, square=.85)
    for i in range(6):
        x = -.040 + i * .016
        m.box((x - .006, -.104, 2.086), (x + .006, -.088, 2.122), "croc", HEAD)
    for x in (-1, 1):
        m.gem((x * .040, -.104, 2.205), .027, .016, .028, "nuit", HEAD, sides=6)
        m.gem((x * .040, -.119, 2.203), .011, .007, .012, "mana", HEAD, sides=5)
    m.solid([(0, -.122, 2.180), (-.013, -.112, 2.145), (.013, -.112, 2.145), (0, -.104, 2.160)], [(0, 1, 2), (0, 3, 1), (0, 2, 3), (1, 3, 2)], "nuit", HEAD)

    def limbs():
        up, low, hand = {"upperarm.l": 1}, {"lowerarm.l": 1}, {"hand.l": 1}
        z = 1.86
        m.loft([(.05, .014, .014, -.060, z, CHEST), (.225, .016, .016, -.020, z + .02, CHEST)], bone, axis="x", sides=5)  # clavicule
        m.plate([(.080, .110, 1.850), (.200, .080, 1.860), (.120, .110, 1.660)], (.130, .140, 1.790), dark, CHEST)  # omoplate
        m.loft([(.225, .040, .040, 0, z, up), (.265, .034, .034, 0, z, up), (.300, .020, .020, .004, z, up), (.560, .019, .019, .018, z, up), (.605, .034, .032, .022, z, up)], bone, axis="x", sides=6)
        for dy, r in ((-.016, .013), (.020, .015)):
            m.loft([(.630, r * 1.6, r * 1.6, .022 + dy, z, low), (.680, r, r, .016 + dy, z, low), (.900, r, r, .006 + dy, z, low), (.950, r * 1.6, r * 1.6, .004 + dy * .6, z, low)], bone, axis="x", sides=5)
        m.box((.955, -.026, z - .014), (1.020, .030, z + .012), dark, hand)
        for k in range(4):
            y = -.030 + k * .020
            m.loft([(1.015, .009, .009, y, z, hand), (1.070, .010, .010, y, z - .006, hand)], bone, axis="x", sides=4)
            m.box((1.058, y - .008, z - .070), (1.076, y + .008, z), bone, hand)
        m.spike((.985, -.030, z), (1.030, -.062, z - .052), .012, bone, hand)
        x = .105
        ul, ll, foot = {"upperleg.l": 1}, {"lowerleg.l": 1}, {"foot.l": 1}
        m.loft([(1.225, .040, .040, x - .010, 0, ul), (1.170, .036, .036, x + .012, -.004, ul), (1.110, .023, .023, x + .008, -.008, ul), (.760, .022, .022, x, -.018, ul), (.690, .046, .044, x, -.022, ul)], bone, sides=6)
        m.gem((x, -.070, .675), .030, .020, .034, dark, ll, sides=5)
        m.loft([(.650, .046, .042, x, -.016, ll), (.590, .024, .026, x, .002, ll), (.240, .018, .020, x, .046, ll), (.150, .034, .032, x, .052, ll)], bone, sides=6)
        m.loft([(.620, .012, .012, x + .036, .010, ll), (.170, .012, .012, x + .030, .052, ll)], dark, sides=4)
        m.loft([(.125, .036, .030, x, .040, foot), (.020, .040, .046, x, .054, foot), (-.080, .044, .026, x, .034, {"foot.l": .5, "toes.l": .5}), (-.160, .040, .014, x, .016, {"toes.l": 1})], bone, axis="y", sides=6, square=.7)
    m.mirrored(limbs)
    if archer:
        hood_up(m, "vert_sombre")
        cloak(m, "vert_sombre", .72, "cuir_sombre")
        strap(m, "cuir_sombre")
        m.loft([(1.42, .048, .048, -.02, .225, SPINE), (1.90, .060, .060, -.10, .225, CHEST)], "cuir", sides=6)
        for dx, dy in ((-.02, .01), (.02, -.01), (0, .03)):
            m.box((-.104 + dx, .221 + dy, 1.88), (-.096 + dx, .229 + dy, 2.05), "os_sombre", CHEST)
            m.box((-.115 + dx, .223 + dy, 1.99), (-.085 + dx, .227 + dy, 2.05), "mana", CHEST)
    else:
        # Casque cabossé, plastron fendu, épaulière unique.
        m.loft([(2.225, .118, .134, 0, .006, HEAD), (2.265, .114, .130, 0, .006, HEAD), (2.350, .098, .114, 0, .010, HEAD), (2.420, .040, .050, 0, .012, HEAD)], "rouille", sides=8)
        m.box((-.014, -.140, 2.120), (.014, -.122, 2.270), "acier_sombre", HEAD)
        m.spike((0, .012, 2.410), (0, .030, 2.500), .022, "acier_sombre", HEAD)
        for r, z0, tint in ((.112, 1.955, "acier_sombre"), (.098, 1.985, "rouille")):
            m.loft([(.190, r, r * .9, 0, z0 - .06, {"upperarm.l": .6, "chest": .4}), (.330, r * 1.05, r * .92, 0, z0 - .07, {"upperarm.l": .6, "chest": .4})], tint, axis="x", sides=6, phase=0)
        m.plate([(-.170, -.105, 1.850), (.020, -.150, 1.870), (-.010, -.160, 1.640), (-.150, -.130, 1.600)], (-.080, -.190, 1.760), "acier_sombre", CHEST)
    m.loft([(1.215, .165, .120, 0, .010, HIPS), (1.270, .160, .116, 0, .010, HIPS)], "cuir_sombre", sides=10)
    tassets(m, .84, .055, "bordeaux" if not archer else "vert_sombre", .95, 0, 7, .5)
    return m


# ------------------------------------------------------------------ golem

def golem():
    m, rng = Mesh(), random.Random(21)

    def rock(center, rx, ry, rz, w, mat="pierre", sides=7):
        """Bloc taillé à coups de masse : trois couronnes irrégulières."""
        x, y, z = center
        rings = []
        for h, k in ((-.86, .52), (-.35, 1.0), (.40, .94), (.90, .46)):
            ring = []
            for i in range(sides):
                a = (i + rng.uniform(-.22, .22)) / sides * math.tau
                r = k * rng.uniform(.86, 1.10)
                ring.append(m.vert((x + math.cos(a) * rx * r, y + math.sin(a) * ry * r, z + rz * (h + rng.uniform(-.08, .08))), w))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for i in range(sides):
                j = (i + 1) % sides
                shade = mat if rng.random() > .22 else "pierre_claire"
                m.add((a[i], a[j], b[j]), shade)
                m.add((a[i], b[j], b[i]), shade)
        m.add(rings[0], mat)
        m.add(rings[-1], mat)

    rock((0, .01, 1.72), .40, .27, .30, CHEST)
    rock((0, 0, 1.40), .27, .20, .17, SPINE)
    rock((0, 0, 1.17), .25, .19, .15, HIPS)
    rock((0, -.05, 2.09), .150, .150, .150, HEAD, "pierre_claire", 6)
    m.box((-.120, -.225, 2.120), (.120, -.130, 2.165), "pierre", HEAD)  # arcade
    for x in (-1, 1):
        m.gem((x * .056, -.196, 2.092), .030, .016, .018, "mana", HEAD, sides=5)
        rock((x * .20, .02, 1.985), .16, .15, .12, CHEST)
        # Veines lumineuses.
        for p, q in (((.10, -.262, 1.70), (.22, -.246, 1.86)), ((.12, -.258, 1.62), (.26, -.226, 1.56))):
            m.solid([(x * p[0], p[1] - .02, p[2] - .014), (x * q[0], q[1] - .02, q[2] - .008), (x * q[0], q[1] - .02, q[2] + .008), (x * p[0], p[1] - .02, p[2] + .014)], [(0, 1, 2, 3)], "mana", CHEST)
    m.gem((0, -.255, 1.70), .085, .060, .110, "mana", CHEST, sides=6)
    for k in range(6):
        a = k / 6 * math.tau
        m.plate([(math.cos(a) * .10, -.262, 1.70 + math.sin(a) * .13), (math.cos(a + 1) * .10, -.262, 1.70 + math.sin(a + 1) * .13), (math.cos(a + .5) * .19, -.235, 1.70 + math.sin(a + .5) * .22)],
                (math.cos(a + .5) * .13, -.310, 1.70 + math.sin(a + .5) * .16), "pierre_claire", CHEST)
    for (x, y, z), s in (((.18, .02, 2.09), .12), ((-.26, .05, 2.07), .10), ((.04, .19, 1.98), .13), ((-.05, .02, 2.225), .09)):
        w = HEAD if z > 2.2 else CHEST
        m.gem((x, y, z), s, s * .9, .030, "mousse", w, sides=6)
        for k in range(3):
            m.spike((x + (k - 1) * s * .5, y, z + .01), (x + (k - 1) * s * .7, y - .02, z + .075), .022, "mousse", w)

    def limbs():
        z = 1.86
        rock((.300, 0, z), .150, .165, .165, {"upperarm.l": 1})
        rock((.500, .01, z), .125, .115, .115, {"upperarm.l": 1}, sides=6)
        rock((.690, .02, z), .130, .140, .140, {"lowerarm.l": 1}, "pierre_claire", 6)
        rock((.870, .01, z), .160, .185, .180, {"lowerarm.l": 1})
        rock((1.060, 0, z - .01), .120, .160, .150, {"hand.l": 1}, "pierre_claire", 6)
        m.solid([(.80, -.178, z + .03), (.93, -.182, z + .05), (.93, -.182, z + .02), (.80, -.178, z - .01)], [(0, 1, 2, 3)], "mana", {"lowerarm.l": 1})
        x = .150
        rock((x - .01, 0, 1.03), .135, .145, .170, {"upperleg.l": 1})
        rock((x, -.02, .770), .120, .125, .130, {"upperleg.l": 1}, sides=6)
        rock((x, .02, .500), .140, .150, .180, {"lowerleg.l": 1}, "pierre_claire", 6)
        rock((x, .04, .260), .125, .135, .120, {"lowerleg.l": 1}, sides=6)
        rock((x, -.03, .085), .135, .200, .095, {"foot.l": 1})
    m.mirrored(limbs)
    return m


# ------------------------------------------------------------------ spectre

def shade():
    m, cloth = Mesh(), "ombre"
    rng = random.Random(4)
    m.loft([(1.25, .150, .115, 0, 0, HIPS), (1.45, .130, .100, 0, 0, SPINE), (1.70, .205, .135, 0, 0, CHEST), (1.86, .200, .115, 0, .010, CHEST), (1.96, .080, .075, 0, .010, CHEST)], cloth, square=.85)
    robe(m, .30, .20, cloth, "violet_sombre", 1, 0)
    # Lambeaux qui s'effilent au-dessus du sol : il ne le touche pas.
    for i in range(12):
        a = i / 12 * math.tau
        c, s = math.sin(a), -math.cos(a)
        m.spike((c * .30, s * .27, .42), (c * (.36 + .08 * (i % 2)), s * .34 + .05, .06 + rng.uniform(0, .14)), .055, cloth if i % 3 else "mana_violet", skirt_weight(.7))
    hood_up(m, cloth)
    m.loft([(2.02, .070, .070, 0, .010, HEAD), (2.18, .100, .110, 0, .006, HEAD), (2.33, .070, .090, 0, .020, HEAD)], "nuit", sides=8)
    for x in (-1, 1):
        m.solid([(x * .018, -.108, 2.180), (x * .070, -.092, 2.222), (x * .062, -.094, 2.172), (x * .030, -.108, 2.160)], [(0, 1, 2, 3)], "mana_violet", HEAD)
        for k in range(3):  # épaules en flammes d'ombre
            m.spike((x * (.16 + k * .05), .03, 1.88), (x * (.24 + k * .10), .12 + k * .03, 2.14 - k * .06), .050, cloth, {"chest": .7, ("upperarm.l" if x > 0 else "upperarm.r"): .3})
    m.gem((0, -.140, 1.700), .034, .024, .060, "mana_violet", CHEST, sides=6)
    cloak(m, cloth, .70, "violet_sombre", width=.26)

    def arms():
        z = 1.86
        up, low, hand = {"upperarm.l": 1}, {"lowerarm.l": 1}, {"hand.l": 1}
        m.loft([(.16, .075, .080, 0, z, {"chest": .5, "upperarm.l": .5}), (.30, .070, .074, 0, z, up), (.60, .062, .070, .020, z - .01, {"upperarm.l": .5, "lowerarm.l": .5}), (.80, .080, .100, .012, z - .03, low), (.94, .100, .140, .008, z - .06, low)], cloth, axis="x", sides=7, caps=(True, False))
        for k in range(5):
            a = k / 5 * math.tau
            m.spike((.90, .008 + math.cos(a) * .09, z - .06 + math.sin(a) * .12), (.98, .02 + math.cos(a) * .13, z - .16 + math.sin(a) * .17), .034, "violet_sombre", low)
        m.loft([(.86, .024, .022, .006, z, low), (.98, .030, .024, .004, z, hand), (1.05, .036, .022, .002, z, hand)], "violet_sombre", axis="x", sides=5)
        for k in range(4):
            y = -.036 + k * .026
            m.spike((1.03, y, z), (1.24 - abs(k - 1.5) * .02, y * 1.8, z - .055), .012, "mana_violet", hand)
        m.spike((.99, -.03, z), (1.10, -.100, z - .040), .012, "mana_violet", hand)
    m.mirrored(arms)
    return m


# ------------------------------------------------------------------ quadrupèdes (squelette du loup)

B = lambda *names: {n: 1 / len(names) for n in names}


def beast_legs(m, fur, dark, k, claw):
    """Pattes du loup, épaissies de k ; griffes (ours) ou sabots (sanglier)."""
    def legs():
        fu, fl, fp = {"FrontUpperLeg.L": 1}, {"FrontLowerLeg.L": 1}, {"IKFrontLeg.L": 1}
        m.loft([(1.72, .13 * k, .26 * k, .24, -.88, B("FrontShoulder.L", "Torso2")), (1.46, .145 * k, .20 * k, .30, -.91, fu), (1.12, .115 * k, .135 * k, .33, -.85, B("FrontUpperLeg.L", "FrontLowerLeg.L")),
                (.70, .092 * k, .100 * k, .33, -.94, fl), (.26, .082 * k, .088 * k, .33, -1.03, B("FrontLowerLeg.L", "IKFrontLeg.L")), (.10, .076 * k, .080 * k, .33, -1.05, fp)], fur, sides=7)
        bu, bm, bl, bp = {"BackLeg.L": 1}, {"BackUpperLeg.L": 1}, {"BackLowerLeg.L": 1}, {"IKBackLeg.L": 1}
        m.loft([(1.86, .12 * k, .24 * k, .20, .62, B("BackShoulder.L", "Back")), (1.62, .160 * k, .28 * k, .29, .56, bu), (1.34, .125 * k, .19 * k, .34, .46, B("BackLeg.L", "BackUpperLeg.L")),
                (1.08, .110 * k, .15 * k, .34, .80, bm), (.84, .084 * k, .110 * k, .34, 1.15, B("BackUpperLeg.L", "BackLowerLeg.L")), (.50, .078 * k, .090 * k, .34, 1.11, bl),
                (.22, .080 * k, .088 * k, .34, 1.02, B("BackLowerLeg.L", "IKBackLeg.L")), (.10, .074 * k, .078 * k, .34, 1.00, bp)], fur, sides=7)
        for y, foot, toe in ((-1.05, fp, "FF.L"), (1.00, bp, "FFB.L")):
            if claw:
                m.loft([(y + .09, .085 * k, .070, .335, .070, foot), (y - .06, .110 * k, .078, .335, .078, foot), (y - .22, .100 * k, .056, .335, .056, {toe: 1}), (y - .29, .060 * k, .026, .335, .030, {toe: 1})], dark, axis="y", sides=7)
                for dx in (-.105, -.035, .035, .105):
                    m.spike((.335 + dx, y - .235, .055), (.335 + dx * 1.15, y - .40, .006), .024, "croc", {toe: 1})
            else:
                m.loft([(.14, .060 * k, .066 * k, .335, y - .01, foot), (.06, .070 * k, .086 * k, .335, y - .05, foot), (0, .076 * k, .096 * k, .335, y - .07, {toe: 1})], "nuit", sides=6)
    m.mirrored(legs)


def boar():
    m, rng, fur, light = Mesh(), random.Random(6), "sanglier", "sanglier_clair"
    # Tout dans l'avant-main : garrot énorme, croupe basse.
    m.loft([(1.16, .16, .22, 0, 1.40, B("Back")), (.98, .42, .48, 0, 1.28, B("Back")), (.56, .53, .62, 0, 1.22, B("Back")), (.10, .55, .68, 0, 1.22, B("Back", "Torso")),
            (-.30, .58, .76, 0, 1.27, B("Torso", "Torso2")), (-.68, .62, .86, 0, 1.33, B("Torso2")), (-1.02, .53, .76, 0, 1.36, B("Torso2", "Torso3")), (-1.28, .38, .54, 0, 1.44, B("Torso3", "Neck1"))], fur, axis="y", sides=9)
    h = B("Head", "Neck3")
    m.loft([(-1.16, .30, .40, 0, 1.56, B("Neck1", "Neck2")), (-1.44, .28, .36, 0, 1.58, B("Neck3")), (-1.72, .235, .28, 0, 1.54, h), (-1.98, .160, .190, 0, 1.44, B("Head")), (-2.26, .118, .135, 0, 1.34, B("Head")), (-2.44, .112, .120, 0, 1.29, B("Head"))], fur, axis="y", sides=8, square=.9)
    m.loft([(-2.43, .122, .118, 0, 1.29, B("Head")), (-2.50, .126, .122, 0, 1.285, B("Head"))], "peau_halee", axis="y", sides=8)
    for x in (-1, 1):
        m.gem((x * .048, -2.505, 1.300), .022, .012, .034, "nuit", B("Head"))
        m.gem((x * .180, -1.90, 1.620), .024, .038, .026, "braise", B("Head"))
        ear = [(x * .13, -1.62, 1.78), (x * .27, -1.60, 1.70), (x * .20, -1.52, 1.72), (x * .34, -1.56, 2.02)]
        m.solid(ear, [(0, 1, 3), (1, 2, 3), (2, 0, 3)], fur, B("Head"))
        # Défenses en deux segments recourbés.
        m.spike((x * .105, -2.24, 1.27), (x * .235, -2.36, 1.42), .044, "croc", B("Head"), sides=5)
        m.spike((x * .212, -2.34, 1.38), (x * .225, -2.33, 1.66), .034, "croc", B("Head"), sides=5)
        m.spike((x * .090, -2.10, 1.29), (x * .175, -2.16, 1.46), .030, "croc", B("Head"), sides=5)
        for k in range(4):  # soies des flancs
            y = -.86 + k * .30
            m.spike((x * .56, y, 1.42), (x * .66, y + .26, 1.18), .110, light if k % 2 else fur, B("Torso2") if y < -.4 else B("Torso"))
    # Crinière dressée, du front à la croupe.
    for k in range(15):
        y = -1.74 + k * .185
        z = 1.80 + .30 * math.sin(min(1, (y + 1.9) / 1.25) * math.pi / 2) - max(0, y + .5) * .20
        w = B("Head") if y < -1.55 else B("Neck2") if y < -1.2 else B("Torso2") if y < -.4 else B("Torso") if y < .2 else B("Back")
        for dx in (-.07, .07):
            m.spike((dx, y, z - .06), (dx * 1.8, y + .20, z + rng.uniform(.17, .27)), .070, light if k % 3 == 0 else fur, w)
    beast_legs(m, fur, "nuit", 1.25, False)
    m.spike((0, 1.00, 1.66), (.05, 1.24, 1.34), .030, fur, B("Tail1"))
    m.gem((.055, 1.25, 1.30), .040, .040, .070, light, B("Tail2"))
    return m


def bear():
    m, rng, fur, light, glow = Mesh(), random.Random(9), "ours", "ours_clair", "mana"
    m.loft([(1.06, .18, .24, 0, 1.70, B("Back")), (.92, .50, .60, 0, 1.50, B("Back")), (.50, .62, .76, 0, 1.42, B("Back")), (.10, .63, .78, 0, 1.41, B("Back", "Torso")),
            (-.28, .65, .82, 0, 1.46, B("Torso", "Torso2")), (-.68, .68, .90, 0, 1.54, B("Torso2")), (-1.02, .58, .78, 0, 1.60, B("Torso2", "Torso3")), (-1.26, .36, .46, 0, 1.80, B("Torso3", "Neck1"))], fur, axis="y", sides=9)
    m.loft([(-1.14, .36, .42, 0, 1.84, B("Neck1")), (-1.44, .33, .36, 0, 1.92, B("Neck2", "Neck3")), (-1.62, .32, .32, 0, 1.98, B("Head", "Neck3")), (-1.86, .30, .28, 0, 2.00, B("Head")), (-2.02, .20, .20, 0, 1.94, B("Head")),
            (-2.28, .135, .130, 0, 1.87, B("Head")), (-2.38, .090, .085, 0, 1.86, B("Head"))], fur, axis="y", sides=8, square=.92)
    m.loft([(-1.94, .150, .070, 0, 1.765, B("Head")), (-2.16, .110, .052, 0, 1.725, B("Head")), (-2.32, .070, .034, 0, 1.725, B("Head"))], light, axis="y", sides=6)
    m.box((-.056, -2.42, 1.875), (.056, -2.35, 1.945), "nuit", B("Head"))
    for x in (-1, 1):
        m.loft([(-1.74, .105, .105, x * .235, 2.265, B("Head")), (-1.66, .115, .115, x * .240, 2.275, B("Head"))], fur, axis="y", sides=7)
        m.poly([(x * (.235 + .055 * math.cos(a)), -1.748, 2.265 + .055 * math.sin(a)) for a in [i / 6 * math.tau for i in range(6)]], light, B("Head"))
        m.poly([(x * .105, -2.045, 2.045), (x * .185, -1.975, 2.090), (x * .180, -1.985, 2.030), (x * .120, -2.045, 2.010)], glow, B("Head"))
        for y, z, h in ((-2.32, 1.815, .100), (-2.18, 1.790, .070)):
            m.spike((x * .080, y, z), (x * .086, y - .014, z - h), .022, "croc", B("Head"))
        for k in range(3):  # vieilles griffures où perce la brume
            y = -.80 + k * .17
            m.solid([(x * .655, y, 1.82), (x * .665, y + .040, 1.80), (x * .690, y + .15, 1.40), (x * .690, y + .11, 1.40)], [(0, 1, 2, 3)], glow, B("Torso2"))
    for k in range(34):  # épaisse toison sur la bosse et l'échine
        y = -1.30 + (k % 17) * .135
        side = -1 if k < 17 else 1
        w = B("Torso3") if y < -.95 else B("Torso2") if y < -.35 else B("Torso") if y < .15 else B("Back")
        top = 2.36 if -.95 < y < -.35 else 2.24 if y < .1 else 2.14
        dx = side * rng.uniform(.06, .24)
        m.spike((dx, y, top - .12), (dx * 1.35, y + .24, top + rng.uniform(.02, .11)), .115, light if k % 5 == 0 else fur, w)
    for ring, (y, z, r, bone) in enumerate(((-1.42, 1.90, .34, "Neck2"), (-1.18, 1.82, .42, "Neck1"))):
        for i in range(10):
            a = (i + .5 * ring) / 10 * math.tau
            c, s = math.cos(a), math.sin(a)
            base = Vector((c * r * .9, y, z + s * r))
            m.spike(base, base + Vector((c * .14, .26, s * .14 - .03)), .125, fur, B(bone))
    beast_legs(m, fur, light, 1.85, True)
    m.spike((0, 1.02, 1.86), (0, 1.26, 1.78), .13, fur, B("Tail1"), sides=6)
    return m


# ------------------------------------------------------------------ limon de braise

def ember():
    m = slime(False, ("croute", "lave", "lave_claire"))
    # Croûte refroidie sur le dessus et au sol ; entre les deux, la lave à nu.
    for i, (face, mat) in enumerate(zip(m.faces, m.mats)):
        z = sum(m.verts[v][2] for v in face) / len(face)
        if mat == "croute" and .12 < z < .98:
            m.mats[i] = "lave"
    return m


# ------------------------------------------------------------------ araignée : squelette et gestes maison

LEGS = [(-.62, 52), (-.24, 18), (.12, -16), (.44, -50)]  # attache (y), angle vers l'avant (degrés)


def leg_points(y, angle):
    c, s = math.cos(math.radians(angle)), -math.sin(math.radians(angle))
    hip = Vector((.26, y * .62 - .12, .62))
    knee = hip + Vector((c * .74, s * .74, .62))
    foot = hip + Vector((c * 1.62, s * 1.62, -.62))
    return hip, knee, foot


def spider_rig():
    reset()
    data = bpy.data.armatures.new("Araignee")
    armature = bpy.data.objects.new("Araignee", data)
    bpy.context.scene.collection.objects.link(armature)
    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode="EDIT")

    def bone(name, head, tail, parent=None):
        b = data.edit_bones.new(name)
        b.head, b.tail = head, tail
        b.parent = data.edit_bones[parent] if parent else None
        return b
    bone("root", (0, 0, 0), (0, 0, .2))
    bone("body", (0, 0, .62), (0, -.5, .62), "root")
    bone("abdomen", (0, .20, .68), (0, .9, .85), "body")
    bone("fangs", (0, -.62, .55), (0, -.80, .40), "body")
    for i, (y, angle) in enumerate(LEGS):
        for side, mirror in ((".L", 1), (".R", -1)):
            hip, knee, foot = [Vector((p.x * mirror, p.y, p.z)) for p in leg_points(y, angle)]
            bone(f"thigh{i}{side}", hip, knee, "body")
            bone(f"shin{i}{side}", knee, foot, f"thigh{i}{side}")
    bpy.ops.object.mode_set(mode="OBJECT")
    animate_spider(armature)
    return armature


def animate_spider(armature):
    """Clips courts, décrits par des rotations dans le repère du corps (degrés)."""
    armature.animation_data_create()
    bones = armature.pose.bones
    for b in bones:
        b.rotation_mode = "QUATERNION"

    def turn(name, axis, degrees):
        rest = armature.data.bones[name].matrix_local.to_3x3()
        return (rest.inverted() @ Matrix.Rotation(math.radians(degrees), 3, Vector(axis)) @ rest).to_quaternion()

    def leg(i, side, swing, lift, bend):
        """swing : vers l'avant ; lift : cuisse levée ; bend : tibia replié (degrés)."""
        mirror = 1 if side == ".L" else -1
        a = math.radians(LEGS[i][1])
        across = Vector((math.sin(a), math.cos(a) * mirror, 0))  # axe horizontal perpendiculaire à la patte
        q = turn(f"thigh{i}{side}", (0, 0, 1), -swing * mirror) @ turn(f"thigh{i}{side}", across, -lift)
        return q, turn(f"shin{i}{side}", across, bend)

    def clip(name, length, frames, legs, body):
        action = bpy.data.actions.new(name)
        armature.animation_data.action = action
        for f in frames:
            t = f / length
            for i in range(4):
                for side in (".L", ".R"):
                    q0, q1 = leg(i, side, *legs(t, i, side))
                    bones[f"thigh{i}{side}"].rotation_quaternion, bones[f"shin{i}{side}"].rotation_quaternion = q0, q1
                    for n in (f"thigh{i}{side}", f"shin{i}{side}"):
                        bones[n].keyframe_insert("rotation_quaternion", frame=f)
            (x, y, z), pitch, roll, belly, fangs = body(t)
            rest = armature.data.bones["body"].matrix_local.to_3x3()
            bones["body"].location = rest.inverted() @ Vector((x, y, z))
            bones["body"].rotation_quaternion = turn("body", (1, 0, 0), pitch) @ turn("body", (0, 1, 0), roll)
            bones["abdomen"].rotation_quaternion = turn("abdomen", (1, 0, 0), belly)
            bones["fangs"].rotation_quaternion = turn("fangs", (1, 0, 0), fangs)
            bones["body"].keyframe_insert("location", frame=f)
            for n in ("body", "abdomen", "fangs"):
                bones[n].keyframe_insert("rotation_quaternion", frame=f)
        armature.animation_data.action = None
        track = armature.animation_data.nla_tracks.new()
        track.name = name
        track.strips.new(name, 0, action).action_slot = action.slots[0]
        track.mute = True

    wave = lambda t, shift=0.0: math.sin((t + shift) * math.tau)
    phase = lambda i, side: .5 if (i + (side == ".R")) % 2 else 0
    clip("Idle", 60, range(0, 61, 6), lambda t, i, s: (wave(t, i * .2) * 1.5, wave(t, phase(i, s)) * 1.5 + (10 * max(0, wave(t * 2)) if i == 0 and s == ".L" else 0), 0),
         lambda t: ((0, 0, wave(t) * .02), wave(t) * 1.5, 0, wave(t, .2) * 4, wave(t * 3) * 6))
    clip("Walk", 20, range(0, 21, 2), lambda t, i, s: (wave(t, phase(i, s)) * 17, max(0, wave(t, phase(i, s) + .25)) * 17, max(0, wave(t, phase(i, s) + .25)) * 8),
         lambda t: ((0, 0, abs(wave(t)) * .03), wave(t * 2) * 1.5, wave(t) * 2, wave(t) * 4, 0))

    def bump(t, a, b, c):
        return max(0, min((t - a) / (b - a), (c - t) / (c - b), 1)) if a < t < c else 0
    # Attaque : elle se cabre, pattes avant levées, puis plonge crochets en avant.
    clip("Attack", 24, range(0, 25, 2), lambda t, i, s: ((22 if i < 2 else -4) * bump(t, 0, .35, .6), (48 if i == 0 else 26 if i == 1 else -4) * bump(t, 0, .35, .6) - (10 if i < 2 else 0) * bump(t, .45, .6, 1), 12 * bump(t, 0, .35, .6)),
         lambda t: ((0, .12 * bump(t, 0, .35, .55) - .55 * bump(t, .4, .58, 1), .14 * bump(t, 0, .35, .6)), -20 * bump(t, 0, .35, .55) + 12 * bump(t, .45, .6, 1), 0, 14 * bump(t, 0, .4, 1), -45 * bump(t, .1, .45, .8)))
    clip("Hit", 14, range(0, 15, 2), lambda t, i, s: (-8 * bump(t, 0, .3, 1), (12 if s == ".L" else -4) * bump(t, 0, .3, 1), 8 * bump(t, 0, .3, 1)),
         lambda t: ((0, .22 * bump(t, 0, .3, 1), -.06 * bump(t, 0, .3, 1)), -8 * bump(t, 0, .3, 1), 7 * bump(t, 0, .3, 1), 0, -20 * bump(t, 0, .3, 1)))

    def fall(t):
        return min(1, t / .55) ** 2
    # Mort : elle bascule sur le dos et ses pattes se referment.
    clip("Death", 34, range(0, 35, 2), lambda t, i, s: (0, -6 * fall(t) - 58 * max(0, t - .4) / .6, 34 * max(0, t - .35) / .65),
         lambda t: ((0, 0, .45 * math.sin(min(1, t / .55) * math.pi) + .10 * fall(t)), 0, 180 * fall(t), -10 * fall(t), -30 * fall(t)))


def spider():
    m, dark, light, glow = Mesh(), "araignee", "araignee_claire", "mana_violet"
    body, belly, fangs = {"body": 1}, {"abdomen": 1}, {"fangs": 1}
    m.loft([(.28, .14, .11, 0, .64, body), (.10, .27, .19, 0, .66, body), (-.20, .31, .22, 0, .67, body), (-.48, .25, .19, 0, .66, body), (-.68, .15, .13, 0, .63, body)], dark, axis="y", sides=8)
    m.loft([(.18, .09, .08, 0, .68, body), (.34, .30, .26, 0, .76, belly), (.62, .47, .42, 0, .88, belly), (.98, .48, .43, 0, .93, belly), (1.30, .32, .29, 0, .88, belly), (1.52, .08, .08, 0, .80, belly)], dark, axis="y", sides=9)
    for k, (y, z, w) in enumerate(((.56, 1.29, .15), (.80, 1.36, .20), (1.04, 1.34, .16))):  # sablier lumineux
        m.solid([(-w, y, z - .045), (0, y - .10, z + .005), (w, y, z - .045), (0, y + .10, z + .005), (0, y, z + .05)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], glow if k == 1 else light, belly)
    for i in range(22):  # poils
        a, y = i * 2.4, .45 + (i % 8) * .12
        r = .44
        c, s = math.cos(a), math.sin(a)
        m.spike((c * r, y, .90 + s * r * .88), (c * (r + .16), y + .14, .92 + s * (r + .14)), .034, light, belly)
    for x, z, r in ((.045, .755, .040), (.125, .760, .032), (.060, .685, .030), (.160, .700, .024)):
        for side in (-1, 1):
            m.gem((side * x, -.665 + x * .75, z), r, r * .8, r, glow, body, sides=6)
    for side in (-1, 1):
        m.loft([(.44, .034, .034, side * .070, -.78, fangs), (.53, .062, .060, side * .075, -.73, fangs), (.62, .070, .070, side * .070, -.65, fangs)], light, sides=6)
        m.spike((side * .072, -.775, .46), (side * .050, -.80, .24), .032, "croc", fangs, sides=5)
        m.spike((side * .16, -.58, .60), (side * .23, -.98, .46), .034, light, body)
    for i, (y, angle) in enumerate(LEGS):
        hip, knee, foot = leg_points(y, angle)
        for mirror, side in ((1, ".L"), (-1, ".R")):
            flip = lambda p: Vector((p.x * mirror, p.y, p.z))
            h, k, f = flip(hip), flip(knee), flip(foot)
            up, low = {f"thigh{i}{side}": 1}, {f"shin{i}{side}": 1}
            m.spike(h, h + (k - h) * 1.10, .095, dark, up, sides=6)
            m.spike(k, k + (h - k) * .92, .075, dark, up, sides=6)
            m.gem(k, .080, .080, .080, light, up, sides=6)
            m.spike(k, f, .070, dark, low, sides=6)
            m.spike(k + (f - k) * .52, f, .058, light, low, sides=5)
            for t in (.25, .5):
                p = k + (f - k) * t
                m.spike(p, p + Vector((mirror * .10, 0, .12)), .022, light, low)
    return m


# ------------------------------------------------------------------ fabrication

def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    models, renders, only = args[0], args[1] if len(args) > 1 else None, set(args[2:])
    wanted = lambda name: not only or name in only
    characters, creatures = (os.path.join(models, "Generated", d) for d in ("characters", "creatures"))

    people.CHARACTERS.update(SPECS)
    bipeds = [(n, None) for n in SPECS] + [("squelette_guerrier", lambda: skeleton(False)), ("squelette_archer", lambda: skeleton(True)), ("golem", golem), ("spectre", shade)]
    bipeds = [b for b in bipeds if wanted(b[0])]
    if bipeds:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        armature, actions, ratio = people.import_rig(models)
        bodies = []
        for name, body in bipeds:
            if body:
                mesh = body()
                obj = mesh.finish(name.capitalize(), armature)
                print(f"MONSTRE : {name}.glb ({mesh.triangles} triangles)")
            else:
                obj = people.build(name, armature)
            export(os.path.join(characters, name + ".glb"), [armature, obj])
            obj.hide_render = True
            bodies.append((name, obj))
        if renders:
            people.attach_animations(armature, actions, ratio)
            for name, obj in bodies:
                obj.hide_render = False
                render_sheet(armature, renders, [(f"{name}_1", "Idle_Calm", .3, 25, 2.9), (f"{name}_2", "Idle_Calm", .3, 205, 2.9), (f"{name}_3", "Gait_Run", .3, 60, 2.9), (f"{name}_4", "Melee_1H_Attack_Chop", .5, 35, 2.9)], 1.25)
                obj.hide_render = True

    blob = "CharacterArmature|"
    for name, source, body, attack, size, center in (
            ("sanglier", "loup.glb", boar, "Attack", 5.6, 1.2), ("ours_brume", "loup.glb", bear, "Attack", 6.0, 1.4),
            ("limon_braise", "slime.glb", ember, blob + "Bite_Front", 3.2, .9), ("araignee", None, spider, "Attack", 4.6, .7)):
        if not wanted(name):
            continue
        armature = load(source) if source else spider_rig()
        mesh = body()
        obj = dress(armature, mesh, name.capitalize())
        if renders:
            p = blob if source == "slime.glb" else ""
            render_sheet(armature, renders, [(f"{name}_1", p + "Idle", .3, 35, size), (f"{name}_2", p + "Walk", .3, 80, size), (f"{name}_3", attack, .4, 45, size), (f"{name}_4", p + "Death", 1, 45, size)], center, 14)
        export(os.path.join(creatures, name + ".glb"), [armature, obj], True)
        print(f"MONSTRE : {name}.glb ({mesh.triangles} triangles)")


if __name__ == "__main__":
    main()
