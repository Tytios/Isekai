"""Bestiaire des failles : peuples, bêtes, insectes, reptiles, morts et rois, classés de E à S.

Usage : blender -b -P generer_monstres.py -- <Assets/Models> [dossier de rendus de contrôle ou -] [noms…]

Modèles originaux. Les bipèdes partagent le squelette et la bibliothèque d'animations des personnages,
les quadrupèdes ceux du loup. Insectes et serpents ont leur propre squelette, animé dans betes_a_part.py.
Les espèces mises de côté (Data/Monsters/Anciens) sont faites ici aussi, d'après leurs portraits.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import generer_personnages as people  # noqa: E402
from atelier import Mesh, export, monotone, portrait_sheet  # noqa: E402
from betes_a_part import ant, ant_rig, centipede, centipede_rig, naga, naga_rig, serpent, serpent_rig, spider, spider_rig  # noqa: E402
from betes_de_region import bramble, honey_bear, hornet, ram, storm_beetle, stump_boar  # noqa: E402
from corps import (CHEST, HEAD, HIPS, SPINE, Body, Face, arm, belt, blend, breastplate, cloak, fur_collar, gauss, head, hood_up, leg, pauldron, place_head, pouch,  # noqa: E402
                   quiver, sash, shell, skirt, tassets, torso)
from generer_creatures import beast_legs, boar, canine, canine_head, dress, ember, load  # noqa: E402
from quatre_pattes import animate  # noqa: E402

UPPER, LOWER = {"upperarm.l": 1}, {"lowerarm.l": 1}


def on_head(m, s, build):
    start = len(m.verts)
    build()
    place_head(m, s, start)


# ------------------------------------------------------------------ morceaux de monstres

def long_ears(m, skin, length, lift, notch=False):
    """Oreilles en feuille : creuses, bordées, parfois déchirées."""
    def ear():
        root, tip = Vector((.088, .012, 2.150)), Vector((.088 + length, .060, 2.150 + lift))
        rows = []
        for i in range(8):
            t = i / 7
            c = root.lerp(tip, t) + Vector((0, .020 * math.sin(t * math.pi), .012 * math.sin(t * math.pi)))
            half = .046 * (math.sin(min(1, t * 1.6 + .30) * math.pi / 2) - t ** 2.2 * .98)
            if notch and i in (3, 5):
                half *= .62
            rows.append([c + Vector((0, y, z)) for y, z in ((.004, half), (-.010, half * .92), (.008, half * .25), (.012, -half * .4), (-.006, -half * .85), (.006, -half), (.022, -half * .3), (.022, half * .5))])
        ids = m.grid(rows, skin, HEAD, True, lambda p: (1, .86, .84) if p.y < .055 else (1, 1, 1))
        m.add(ids[-1], skin)
    m.mirrored(ear)


def tusks(m, big, mat="croc", spread_=.026):
    for x in (-1, 1):
        m.strand([(x * spread_, -.104, 2.052), (x * (spread_ + .008), -.128, 2.066), (x * (spread_ + .012), -.128 - big * .25, 2.066 + big)], .0085 + big * .06, .0085 + big * .06, mat, HEAD, None, 7, None, lambda t: 1 - .9 * t ** 1.4)


def horns(m, points, r, mat, rings=0):
    """Corne courbe et annelée, à gauche puis en miroir."""
    m.mirrored(lambda: m.strand(points, r, r, mat, HEAD, None, 8, None, lambda t: (1 - .92 * t ** 1.2) * (1 + (.10 * math.sin(t * rings * math.tau) if rings else 0))))


def curve(points, n):
    """Courbe lissée (Catmull-Rom) passant par les points."""
    pts = [Vector(p) for p in points]
    pts = [pts[0] * 2 - pts[1]] + pts + [pts[-1] * 2 - pts[-2]]
    out = []
    for i in range(n + 1):
        u = i / n * (len(pts) - 3)
        k = min(int(u), len(pts) - 4)
        t, (a, b, c, d) = u - k, pts[k:k + 4]
        out.append(.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out


def pelt(m, body, mats, seed, z0=1.10, z1=1.92, step=.075, long=.11, skip=None):
    """Toison : rangs de mèches couchées vers le bas, de la ceinture au cou."""
    rng, z = random.Random(seed), z0
    while z < z1:
        count = 15
        for i in range(count):
            turn = -180 + (i + rng.uniform(-.3, .3) + (.5 if int(z / step) % 2 else 0)) * 360 / count
            if skip and skip(turn, z):
                continue
            a, b = body.at(turn, z, -.004), body.at(turn + rng.uniform(-5, 5), z - long * .45, .030)
            c = body.at(turn + rng.uniform(-8, 8), z - long, .036)
            m.strand([a, b, c], .036, .015, mats[0] if rng.random() > .28 else mats[1], body.weight(z), lambda p: (p.x, p.y, .1), 5, None, lambda t: (.75 + .5 * t) if t < .6 else 1.0 * (1 - t) * 2 + .04)
        z += step


def limb_pelt(m, mats, seed, legs=True):
    """Touffes aux avant-bras, aux épaules et aux mollets (côté gauche)."""
    rng = random.Random(seed)
    for x, r, w, n, long in ((.20, .078, {"chest": .4, "upperarm.l": .6}, 9, .13), (.34, .070, UPPER, 9, .11), (.48, .062, UPPER, 8, .10), (.68, .056, LOWER, 9, .11), (.80, .048, LOWER, 8, .11), (.90, .036, LOWER, 7, .08)):
        for i in range(n):
            a = (i + rng.uniform(-.3, .3)) / n * math.tau
            up = Vector((0, math.cos(a), math.sin(a)))
            base = Vector((x, .008, 1.860)) + up * r * .85
            m.strand([base, base + up * .030 + Vector((long * .5, 0, 0)), base + up * .026 + Vector((long, 0, -.012))], .026, .012, mats[0] if rng.random() > .3 else mats[1], w, lambda p, u=up: u, 5)
    if legs:
        for z, r, y, w, n in ((1.05, .108, -.006, {"upperleg.l": 1}, 9), (.90, .088, -.014, {"upperleg.l": 1}, 9), (.74, .070, -.020, {"upperleg.l": 1}, 8), (.56, .066, .006, {"lowerleg.l": 1}, 8), (.42, .064, .034, {"lowerleg.l": 1}, 8), (.28, .046, .046, {"lowerleg.l": 1}, 7)):
            for i in range(n):
                a = (i + rng.uniform(-.3, .3)) / n * math.tau
                out = Vector((math.cos(a), math.sin(a), 0))
                base = Vector((.108, y, z)) + out * r * .85
                m.strand([base, base + out * .030 + Vector((0, 0, -.06)), base + out * .024 + Vector((0, 0, -.13))], .030, .013, mats[0] if rng.random() > .3 else mats[1], w, lambda p, u=out: u, 5)


def skull(m, s):
    """Crâne nu : orbites creuses où brûle une lueur, trou du nez, rangées de dents."""
    start, bone, glow = len(m.verts), s["peau"], s["iris"]
    face = Face(dict(s, traits=dict(machoire=.80, largeur=1.02, nez_longueur=.25, nez_arete=.3, levres=0, arcade=2.0, pommettes=2.6, menton=1.2), age=1.6))
    from corps import FACE_ROWS, TURNS

    def at(a, z):
        p = face.at(a, z)
        x = abs(p.x)
        if p.y < 0:
            p.y += .030 * gauss(x - .037, .0165) * gauss(z - 2.172, .0165) + .020 * gauss(x, .009) * gauss(z - 2.124, .013) + .012 * gauss(x - .058, .014) * gauss(z - 2.085, .022)
        return p
    dark = lambda p: (lambda k: (k, k, k))(1 - .78 * min(1, gauss(abs(p.x) - .037, .0125) * gauss(p.z - 2.172, .0135) * 1.5 + gauss(p.x, .0075) * gauss(p.z - 2.124, .011) * 1.4) * (p.y < 0))
    ids = m.grid([[at(a, z) for a in TURNS] for z in FACE_ROWS], bone, HEAD, True, dark)
    m.add(tuple(reversed(ids[0])), bone)
    m.add(ids[-1], bone)
    for x in (-1, 1):
        c = at(x * 22, 2.172)
        m.ball((x * .037, c.y - .001, 2.172), (.0105, .0080, .0105), glow, HEAD, 10, 6)
    for row, z in ((0, 2.076), (1, 2.060)):
        for i in range(8):
            x = (i - 3.5) * .0092
            p = face.on(x, z, .0005)
            m.ball(p, (.0044, .0045, .0076), "croc", HEAD, 6, 4)
    m.strand([face.on(x * .0092, 2.068, -.001) for x in range(-5, 6)], .0022, .003, "nuit", HEAD, lambda p: (0, -1, 0), 4, None, lambda t: 1)
    place_head(m, s, start)


def closed_helm(m, s):
    """Heaume fermé : timbre arrondi, visière à fente lumineuse, trous d'aération, arête."""
    steel, trim, glow = s["casque"]
    start = len(m.verts)
    rows, turns = [], list(range(0, 360, 12))
    spec = [(1.985, .098, .100), (1.990, .106, .112), (2.040, .102, .122), (2.110, .106, .128), (2.158, .110, .128), (2.164, .110, .128), (2.182, .110, .127), (2.188, .110, .127), (2.250, .108, .124), (2.310, .096, .110), (2.352, .070, .082), (2.376, .036, .044), (2.384, .004, .004)]
    for z, rx, ry in spec:
        rows.append([Vector((math.sin(math.radians(a)) * rx, .010 - math.cos(math.radians(a)) * ry * (1 + .13 * gauss((a + 180) % 360 - 180, 16) * (z < 2.30)), z)) for a in turns])
    slit = lambda i, j: i == 5 and (j < 6 or j > 23)
    m.grid(rows, lambda i, j: trim if i in (0, 4, 7) else steel, HEAD, True, None, slit)
    m.grid([[Vector((math.sin(math.radians(a)) * .098, .010 - math.cos(math.radians(a)) * .112, z)) for a in range(-80, 81, 10)] for z in (2.150, 2.198)], "nuit", HEAD, False)
    for x in (-1, 1):
        m.ball((x * .038, -.106, 2.173), (.017, .007, .0065), glow, HEAD, 10, 5)
        for k in range(3):
            for r in range(2):
                a = math.radians(x * (20 + k * 11))
                m.ball((math.sin(a) * .104, .010 - math.cos(a) * .126, 2.075 + r * .028), (.0040, .0040, .0055), "nuit", HEAD, 6, 3)
    m.strand([(0, -.140, 2.190), (0, -.128, 2.290), (0, -.062, 2.372), (0, .030, 2.392), (0, .110, 2.330), (0, .132, 2.230)], .009, .012, trim, HEAD, lambda p: (p.x, p.y, p.z - 2.18), 6, None, lambda t: 1)
    place_head(m, s, start)


def bone_trophy(m, body, turn, z, size=1.0, w=None):
    """Petit crâne accroché : trophée de chaman et d'orc."""
    c, w = body.at(turn, z, .040), w or body.weight(z)
    m.ball(c, (.030 * size, .032 * size, .030 * size), "os", w, 10, 7)
    m.ball(c + Vector((0, -.012, -.026)) * size, (.018 * size, .018 * size, .016 * size), "os", w, 8, 5)
    for x in (-1, 1):
        m.ball(c + Vector((x * .012, -.029, -.002)) * size, (.0075 * size, .005 * size, .008 * size), "nuit", w, 6, 4)


def teeth_necklace(m, body, count=9, mat="croc", z=1.835):
    m.strand([body.at(a, z - .055 * math.cos(math.radians(a)) + .02, .020) for a in range(-90, 91, 15)], .0055, .0055, "cuir_sombre", CHEST, None, 5, None, lambda t: 1)
    for i in range(count):
        a = -56 + i * 112 / (count - 1)
        p = body.at(a, z - .055 * math.cos(math.radians(a)) + .016, .026)
        m.spike(p, p + Vector((0, -.010, -.050 - .016 * (i % 2))), .0095, mat, CHEST)


# ------------------------------------------------------------------ gobelins, orcs, ogre

def goblin(m, body, s):
    on_head(m, s, lambda: (long_ears(m, s["peau"], .20, .055, True), tusks(m, .020)))
    skirt(m, body, 1.00, .05, "cuir", "cuir_sombre", folds=7, jag=.05)
    shell(m, body, 1.27, 1.82, "cuir_sombre", .015, .8, lambda z: 6 + 40 * max(0, z - 1.62), 0, "cuir_clair")
    sash(m, body, "cuir_clair")
    pouch(m, body, -62, "cuir_clair")
    pouch(m, body, 66, "cuir", .8)
    teeth_necklace(m, body, 5)


def goblin_archer(m, body, s):
    on_head(m, s, lambda: (long_ears(m, s["peau"], .21, .010), tusks(m, .012)))
    hood_scarf = lambda: people.scarf(m, body, "bordeaux", True, 1)
    hood_scarf()
    skirt(m, body, 1.02, .04, "vert_sombre", None, folds=7, jag=.06)
    shell(m, body, 1.27, 1.84, "cuir", .014, .8, lambda z: 4, 0, "cuir_sombre")
    quiver(m, "poison")
    pouch(m, body, 60, "cuir_clair", .9)


def goblin_shaman(m, body, s):
    def feathers():
        for k, (dx, h) in enumerate(((-.085, .16), (-.045, .23), (0, .27), (.045, .23), (.085, .16))):
            base = Vector((dx * .8, -.020 + abs(dx) * .5, 2.355 - abs(dx) * .4))
            tip = base + Vector((dx * 1.4, .080, h))
            m.strand([base, base.lerp(tip, .5) + Vector((0, -.02, 0)), tip], .030, .006, ("poison", "violet_sombre", "bordeaux", "violet_sombre", "poison")[k], HEAD, lambda p: (0, -1, 0), 6, None, lambda t: .35 + 1.0 * math.sin(min(1, t * 1.2) * math.pi * .72) if t < .95 else .1)
        rows = [[Vector((math.sin(a) * .1005, .008 - math.cos(a) * .118, z)) for a in [i / 24 * math.tau for i in range(24)]] for z in (2.262, 2.268, 2.292, 2.298)]
        m.grid(rows, "cuir_clair", HEAD)
        m.gem((0, -.116, 2.280), .013, .010, .020, "poison", HEAD, 6)
        long_ears(m, s["peau"], .22, -.020, True)
    on_head(m, s, feathers)
    skirt(m, body, .30, .16, "violet_sombre", "bordeaux", folds=9, jag=.12)
    fur_collar(m, "fourrure", "fourrure_claire", .205, 1.885)
    teeth_necklace(m, body, 9, "os", 1.80)
    for turn, z in ((-40, 1.19), (44, 1.18), (4, 1.16)):
        bone_trophy(m, body, turn, z, .9, HIPS)
    pouch(m, body, 78, "cuir_clair")


def hobgoblin(m, body, s):
    on_head(m, s, lambda: (long_ears(m, s["peau"], .115, .060), tusks(m, .046)))
    tassets(m, body, .92, .07, "fourrure", "fourrure_claire", 7)
    tassets(m, body, 1.02, .085, "rouille", "acier_sombre", 6, .028, .5)
    breastplate(m, body, "rouille", "acier_sombre", 1.46, 1.84)
    fur_collar(m, "fourrure", "fourrure_claire", .245, 1.90)
    bone_trophy(m, body, 34, 1.19, 1.1, HIPS)
    for x in (-1, 1):
        m.strand([body.at(x * 14, 1.44, .006), body.at(x * 28, 1.38, .006), body.at(x * 40, 1.36, .006)], .010, .002, "braise", SPINE, lambda p: (p.x, p.y, 0), 4)


def orc(m, body, s):
    on_head(m, s, lambda: (long_ears(m, s["peau"], .070, .040), tusks(m, .070)))
    tassets(m, body, .80, .08, "fourrure", "fourrure_claire", 9)
    tassets(m, body, .98, .100, "acier_noir", "bordeaux", 7, .030, .5)
    fur_collar(m, "fourrure", "loup_noir", .290, 1.90)
    sash(m, body, "cuir_sombre", 1.82, 1.28, True, .034)
    sash(m, body, "cuir_sombre", 1.82, 1.28, False, .034)
    c = body.at(0, 1.55, .040)
    m.ball(c, (.055, .016, .055), "acier_noir", SPINE, 14, 5)
    m.ball(c + Vector((0, -.012, 0)), (.026, .012, .026), "braise", SPINE, 10, 5)
    for turn in (-36, 30, 52):
        bone_trophy(m, body, turn, 1.18, 1.15, HIPS)
    cloak(m, "bordeaux", .56, "cuir_sombre", width=.31, folds=6, clasp="os", jag=.10, room=.05)
    for x in (-1, 1):
        for k in range(3):
            m.strand([body.at(x * (50 + k * 8), 1.80 - k * .02, .004), body.at(x * (54 + k * 8), 1.70 - k * .02, .004), body.at(x * (50 + k * 8), 1.62 - k * .02, .004)], .010, .002, "braise", CHEST, lambda p: (p.x, p.y, 0), 4)


def two_heads(m, s):
    """Deux têtes qui ne s'entendent pas : l'une hurle, l'autre boude."""
    for side, extra in ((1, dict(barbe="courte", cheveux=("noeud", "cheveux_noirs"), traits=dict(s["traits"], colere=1.6))), (-1, dict(cheveux=("ras", "cheveux_noirs"), traits=dict(s["traits"], machoire=1.05, nez_largeur=1.2, colere=-1.2, ouverture=.62, sourcil=1.0)))):
        start, spec = len(m.verts), dict(s, **extra)
        head(m, spec)
        on_head(m, s, lambda: (long_ears(m, s["peau"], .040, .015), tusks(m, .052 if side > 0 else .034)))
        rows = [[Vector((math.sin(a) * r, .010 - math.cos(a) * r, z)) for a in [i / 16 * math.tau for i in range(16)]] for z, r in ((1.86, .120), (1.93, .090), (2.00, .078), (2.06, .076))]
        m.grid(rows, s["peau"], lambda p: blend(CHEST, HEAD, min(1, max(0, (p.z - 1.90) / .10))))
        turn = Matrix.Rotation(math.radians(side * 15), 3, "Y") @ Matrix.Rotation(math.radians(side * 13), 3, "Z")
        pivot = Vector((0, 0, 1.86))
        m.since(start, lambda p: pivot + turn @ (p - pivot) + Vector((side * .125, -.012, -.010)))


def ogre(m, body, s):
    skirt(m, body, .88, .07, "cuir", "cuir_sombre", folds=8, jag=.10)
    tassets(m, body, 1.02, .085, "fourrure", "fourrure_claire", 7)
    sash(m, body, "corde", 1.80, 1.28, True, .030)
    for turn in (-46, -20, 8, 36):
        bone_trophy(m, body, turn, 1.17, 1.3, HIPS)
    for turn, z in ((14, 1.48), (-26, 1.62), (30, 1.36)):  # vieilles coutures
        a, b = body.at(turn - 7, z, .003), body.at(turn + 7, z - .05, .003)
        m.strand([a, a.lerp(b, .5), b], .006, .002, "bordeaux", SPINE, lambda p: (p.x, p.y, 0), 4)
        for t in (.2, .5, .8):
            c = a.lerp(b, t)
            m.strand([c + Vector((0, -.003, .018)), c + Vector((0, -.006, 0)), c + Vector((0, -.003, -.018))], .003, .003, "corde", SPINE, None, 4)


# ------------------------------------------------------------------ morts et chevaliers

def fallen_archer(m, body, s):
    hood_up(m, "vert_sombre")
    cloak(m, "vert_sombre", .60, "nuit", jag=.13, clasp="rouille")
    skirt(m, body, .92, .05, "anthracite", None, folds=7, jag=.10)
    shell(m, body, 1.27, 1.86, "cuir_sombre", .016, .7, lambda z: 4 + 30 * max(0, z - 1.7), 0, "rouille")
    quiver(m, "braise")
    sash(m, body, "cuir_sombre")
    wound = body.at(18, 1.60, .02)  # la flèche qui l'a tué est restée
    m.strand([wound, wound + Vector((.012, -.10, .030)), wound + Vector((.026, -.24, .072))], .0065, .0065, "bois_clair", CHEST, None, 6, None, lambda t: 1)
    for a in range(3):
        d = Vector((math.cos(a * 2.09) * .024, .035, math.sin(a * 2.09) * .024))
        q = wound + Vector((.022, -.20, .060))
        m.strand([q, q + d * .5 + Vector((.004, -.03, .010)), q + d + Vector((.006, -.045, .012))], .012, .002, "os_sombre", CHEST, None, 4)


def fallen_knight(m, body, s):
    closed_helm(m, s)
    tassets(m, body, .90, .075, "acier_sombre", "rouille", 8)
    skirt(m, body, .80, .06, "bordeaux", None, folds=9, jag=.16, lift=.006)
    breastplate(m, body, "acier_sombre", "rouille", 1.34)
    cloak(m, "bordeaux", .42, None, width=.27, folds=6, clasp="rouille", jag=.22, room=.04)
    m.strand([body.at(-20, 1.76, .040), body.at(-8, 1.66, .045), body.at(6, 1.57, .043)], .012, .003, "braise", CHEST, lambda p: (p.x, p.y, 0), 5)
    on_head(m, s, lambda: m.strand([(0, .02, 2.385), (0, .080, 2.440), (0, .170, 2.400), (0, .235, 2.280), (0, .240, 2.150)], .034, .030, "bordeaux", HEAD, None, 8, None, lambda t: .4 + .9 * math.sin(t * math.pi * .8)))


def death_knight(m, body, s):
    closed_helm(m, s)

    def crest():
        horns(m, curve([(.085, .010, 2.270), (.165, .030, 2.300), (.230, .040, 2.390), (.235, .010, 2.500), (.200, -.030, 2.580)], 12), .030, "os_sombre", 5)
        for k in range(7):  # couronne de flammes froides
            a = math.radians(-90 + k * 30)
            b = Vector((math.sin(a) * .085, .020 + math.cos(a) * .080, 2.335))
            m.strand([b, b + Vector((math.sin(a) * .030, .035, .060)), b + Vector((math.sin(a) * .015, .055, .150 + .04 * (k % 2)))], .022, .016, "mana_violet", HEAD, None, 6)
    on_head(m, s, crest)
    tassets(m, body, .84, .085, "acier_noir", "mana_violet", 8)
    skirt(m, body, .52, .13, "nuit", "violet_sombre", folds=10, jag=.18, lift=.006)
    breastplate(m, body, "acier_noir", "or", 1.34)
    cloak(m, "nuit", .18, "violet_sombre", width=.30, folds=7, clasp="mana_violet", jag=.24, room=.08)
    m.gem(body.at(0, 1.66, .046), .030, .014, .048, "mana_violet", CHEST, 6)
    for k in range(4):
        for x in (-1, 1):
            m.strand([body.at(x * (10 + k * 5), 1.62 - k * .06, .042), body.at(x * (24 + k * 5), 1.60 - k * .06, .042), body.at(x * (36 + k * 5), 1.625 - k * .06, .040)], .0045, .003, "mana_violet", SPINE if k > 1 else CHEST, lambda p: (p.x, p.y, 0), 4)


def lich(m, body, s):
    skull(m, s)

    def crown():
        rows = [[Vector((math.sin(a) * r, .008 - math.cos(a) * r * 1.16, z)) for a in [i / 24 * math.tau for i in range(24)]] for z, r in ((2.262, .103), (2.268, .109), (2.300, .111), (2.308, .105))]
        m.grid(rows, "or", HEAD)
        for k in range(9):
            a = k / 9 * math.tau
            b = Vector((math.sin(a) * .108, .008 - math.cos(a) * .125, 2.300))
            m.strand([b, b + Vector((math.sin(a) * .012, -math.cos(a) * .014, .055)), b + Vector((math.sin(a) * .034, -math.cos(a) * .038, .130 + .055 * (k % 2 == 0)))], .014, .009, "or", HEAD, None, 6, None, lambda t: 1 - .92 * t)
            m.gem(b + Vector((math.sin(a) * .005, -math.cos(a) * .006, -.012)), .008, .008, .011, "mana", HEAD, 5)
    on_head(m, s, crown)
    skirt(m, body, .04, .26, "nuit", "or", folds=12, depth=.14, slit=10, jag=.05)
    skirt(m, body, .04, .18, "marine", None, folds=9, lift=.004, jag=.10)
    shell(m, body, 1.25, 1.91, "nuit", .018, .6, lambda z: 6 + 40 * max(0, z - 1.6), 0, "or")
    for k in range(5):  # côtes visibles par l'échancrure
        for x in (-1, 1):
            m.strand([body.at(x * 3, 1.86 - k * .062, .010), body.at(x * 14, 1.875 - k * .062, .016), body.at(x * 26, 1.86 - k * .062, .010)], .011, .008, "os", CHEST, lambda p: (p.x, p.y, 0), 6)
    m.gem((0, body.at(0, 1.60, .03).y - .010, 1.590), .034, .020, .052, "mana", CHEST, 6)
    # Grand col montant.
    rows = [[Vector((math.sin(math.radians(a)) * r, .030 - math.cos(math.radians(a)) * r * .9, z - .10 * k * gauss(a, 60))) for a in range(56, 305, 8)] for z, r, k in ((1.900, .165, 0), (1.960, .185, 0), (2.080, .225, .3), (2.190, .265, .6))]
    m.grid(rows, lambda i, j: "or" if i == 2 else "marine", CHEST, False)
    m.grid([[p + Vector((0, -.010, 0)) for p in r][::-1] for r in rows], "nuit", CHEST, False)
    cloak(m, "nuit", .06, "or", width=.30, folds=8, clasp=None, jag=.10, room=.12)


# ------------------------------------------------------------------ elfe, yéti, loup-garou, géant

def ice_elf(m, body, s):
    skirt(m, body, .70, .06, "peau_yeti", "acier", folds=8, slit=18, jag=.08)
    shell(m, body, 1.27, 1.88, "acier", .018, .9, lambda z: 3 + 60 * max(0, z - 1.70), 0, "glace")
    cloak(m, "peau_yeti", .46, "toison_blanche", width=.24, folds=6, clasp="glace")
    fur_collar(m, "toison_blanche", "toison_ombre", .225, 1.895)
    m.gem(body.at(0, 1.66, .036), .018, .012, .034, "glace", CHEST, 6)

    def diadem():
        for k, h in ((-2, .035), (-1, .055), (0, .085), (1, .055), (2, .035)):
            a = math.radians(k * 15)
            b = Vector((math.sin(a) * .098, .008 - math.cos(a) * .119, 2.255))
            m.gem(b + Vector((0, 0, h * .4)), .008, .006, h, "glace", HEAD, 5)
    on_head(m, s, diadem)

    def shards():
        for x0, h in ((.20, .13), (.26, .09), (.31, .06)):
            m.gem((x0, .012, 1.955), .020, .020, h, "glace", {"chest": .3, "upperarm.l": .7}, 6)
    m.mirrored(shards)


def yeti_head(m, s):
    """Face de grand singe sous une couronne de poils et deux cornes enroulées."""
    start = len(m.verts)
    head(m, dict(s, cheveux=("aucune", "toison_blanche")))
    m.since(start, lambda p: Vector((p.x * 1.02, p.y * 1.05 - .010 * gauss(p.z - 2.07, .05) * (p.y < 0), p.z)))

    def mane():
        rng = random.Random(3)
        for ring, (lift, far, long) in enumerate(((.0, 1.00, .13), (.012, .86, .15), (.020, .66, .15), (.022, .42, .14), (.016, .18, .12))):
            n = (22, 18, 14, 10, 6)[ring]
            for i in range(n):
                a = (i + .5 * (ring % 2)) / n * math.tau
                d = Vector((math.sin(a), 0, math.cos(a)))
                b = Vector((d.x * .098 * far, -.045 + (1 - far) * .02 + ring * .030, 2.175 + d.z * (.150 if d.z > 0 else .165) * far))
                m.strand([b, b + d * long * .45 + Vector((0, .02 - lift, 0)), b + d * long * .8 + Vector((0, .10, -.05 + rng.uniform(-.02, .02)))], .030, .014, "toison_blanche" if rng.random() > .3 else "toison_ombre", HEAD, lambda p: (0, -1, .2), 5)
        m.ball((0, .040, 2.190), (.112, .115, .185), "toison_blanche", HEAD, 14, 8)
        horns(m, curve([(.085, -.020, 2.300), (.180, .010, 2.345), (.245, .010, 2.280), (.235, -.060, 2.195), (.180, -.110, 2.200)], 14), .036, "os_sombre", 7)
        tusks(m, .042)
    on_head(m, s, mane)


def yeti(m, body, s):
    pelt(m, body, ("toison_blanche", "toison_ombre"), 5, 1.06, 1.94, .070, .15, lambda t, z: abs(t) < 34 and 1.36 < z < 1.86)
    m.mirrored(lambda: limb_pelt(m, ("toison_blanche", "toison_ombre"), 8))


def werewolf_head(m, s):
    """Tête de loup sur des épaules d'homme."""
    start = len(m.verts)
    canine_head(m, s["pelage"], dict(fur="loup_brun", light="loup_brun_clair", glow="braise", ears=1.0), HEAD)
    k = .30  # la tête du loup, ramenée à la taille et à la place d'une tête d'homme
    m.since(start, lambda p: Vector((p.x * k, (p.y + 1.72) * k + .012, (p.z - 2.08) * k + 2.150)))
    rng = random.Random(9)
    for ring, (z, r, long) in enumerate(((2.235, .062, .14), (2.150, .080, .16), (2.060, .092, .17), (1.975, .115, .17), (1.905, .160, .17))):
        for i in range(12):
            a = (i + .5 * (ring % 2)) / 12 * math.tau
            d = Vector((math.sin(a), -math.cos(a), 0))
            if d.y < -.75 and z > 2.03:
                continue
            b = Vector((d.x * r, .050 + d.y * r * .85, z))
            m.strand([b, b + d * .04 + Vector((0, .015, -long * .4)), b + d * .055 + Vector((0, .035, -long))], .034, .016, "loup_brun" if rng.random() > .3 else "loup_brun_clair", HEAD if z > 2.0 else CHEST, lambda p, u=d: u, 5)
    m.ball((0, .040, 2.080), (.082, .082, .150), "loup_brun", blend(HEAD, CHEST, .4), 12, 7)


def werewolf(m, body, s):
    pelt(m, body, ("loup_brun", "loup_brun_clair"), 4, 1.08, 1.92, .075, .12, lambda t, z: abs(t) < 44 and z > 1.30)
    m.mirrored(lambda: limb_pelt(m, ("loup_brun", "loup_brun_clair"), 6))
    skirt(m, body, .96, .05, "bordeaux", None, folds=6, jag=.20)
    m.strand(curve([(0, .12, 1.18), (.03, .30, 1.10), (.05, .46, .95), (.06, .52, .74), (.05, .50, .58)], 10), .062, .062, "loup_brun", HIPS, None, 9, None, lambda t: .45 + 1.0 * math.sin(min(1, t * 1.05) * math.pi * .85))
    for k in range(3):
        m.strand([body.at(18 + k * 7, 1.76, .004), body.at(14 + k * 7, 1.68, .004), body.at(8 + k * 7, 1.60, .004)], .007, .002, "bordeaux", CHEST, lambda p: (p.x, p.y, 0), 4)


def giant(m, body, s):
    """Géant de la faille : la pierre et le cristal lui poussent sur la peau."""
    rng = random.Random(12)
    tassets(m, body, .84, .10, "cuir_sombre", "or", 7)
    skirt(m, body, .76, .08, "violet_sombre", None, folds=8, jag=.12, lift=.006)
    for turn, z in ((-70, 1.74), (64, 1.80), (150, 1.78), (-150, 1.70), (180, 1.56), (-110, 1.52), (104, 1.46), (166, 1.40), (-60, 1.36)):
        c = body.at(turn, z, .004)
        out = Vector((c.x, c.y, 0)).normalized()
        for k in range(4):
            q = c + Vector((rng.uniform(-.05, .05), rng.uniform(-.03, .03), rng.uniform(-.05, .05)))
            m.strand([q - out * .02, q + out * .035, q + (out + Vector((rng.uniform(-.3, .3), 0, .7))) * rng.uniform(.06, .13)], .030, .026, "pierre" if k else "mana_violet", body.weight(z), None, 5, None, lambda t: 1 - .75 * t)

    def limbs():
        for x, up in ((.24, 1.0), (.33, .8), (.71, .7), (.82, .55)):
            w = UPPER if x < .6 else LOWER
            for k in range(3):
                a = math.radians(50 + k * 45)
                b = Vector((x + rng.uniform(-.02, .02), math.cos(a) * .070, 1.86 + math.sin(a) * .070))
                d = Vector((rng.uniform(-.2, .3), math.cos(a), math.sin(a)))
                m.strand([b, b + d * .06 * up, b + d * .15 * up], .032 * up, .028 * up, "mana_violet" if k == 1 else "pierre_claire", w, None, 5, None, lambda t: 1 - .8 * t)
    m.mirrored(limbs)

    def crown():
        horns(m, curve([(.060, -.030, 2.320), (.100, -.020, 2.400), (.110, .020, 2.500)], 8), .030, "pierre", 0)
        horns(m, curve([(.090, .020, 2.290), (.160, .040, 2.340), (.200, .070, 2.440)], 8), .030, "mana_violet", 0)
        for k in range(7):  # barbe de cristal
            x = (k - 3) * .018
            m.gem((x, -.088 + abs(x) * .5, 2.000 - .010 * (3 - abs(k - 3))), .012, .012, .046 + .012 * (3 - abs(k - 3)), "pierre_claire" if k % 2 else "mana_violet", HEAD, 5)
    on_head(m, s, crown)


# ------------------------------------------------------------------ espèces mises de côté, et bandit

def bandit(m, body, s):
    """Coupe-jarret : capuche grise, foulard rouge, lames en travers du torse."""
    skirt(m, body, .96, .05, "anthracite", "cuir_sombre", folds=7, jag=.09)
    shell(m, body, 1.27, 1.86, "cuir_sombre", .015, 1, None, 0, "bordeaux")
    cloak(m, "anthracite", .74, "bordeaux", width=.25, folds=6, clasp="acier_sombre", jag=.12, room=.02)
    hood_up(m, "anthracite", True, 1.42, True)
    sash(m, body, "cuir")
    sash(m, body, "cuir", 1.84, 1.28, False)
    for k in range(3):
        t = .34 + k * .13
        p = body.at(-52 + 110 * t, 1.84 - .56 * t, .030)
        m.spike(p, p + Vector((.012, -.004, -.085)), .010, "acier", CHEST)
        m.ball(p + Vector((0, 0, .014)), (.008, .008, .012), "cuir_clair", CHEST, 6, 4)
    pouch(m, body, -66, "cuir_clair")
    pouch(m, body, 62, "cuir", .85)


def goblin_hooded(m, body, s):
    """Gobelin de base : capuche brune rapiécée d'où dépassent les oreilles."""
    on_head(m, s, lambda: (hood_up(m, "cuir", True, 1.10, True), long_ears(m, s["peau"], .25, .045, True), tusks(m, .016)))
    skirt(m, body, .98, .05, "cuir_sombre", "cuir_clair", folds=7, jag=.09)
    shell(m, body, 1.27, 1.80, "cuir_clair", .014, .8, lambda z: 7 + 40 * max(0, z - 1.62), 0, "cuir_sombre")
    sash(m, body, "corde", 1.80, 1.28, True, .016)
    pouch(m, body, -58, "cuir_clair")
    bone_trophy(m, body, 40, 1.18, .8, HIPS)


def goblin_chief(m, body, s):
    """Chef gobelin : couronne de fer tordu, col de fourrure, manteau rouge."""
    def crown():
        ring = [i / 20 * math.tau for i in range(20)]
        m.grid([[Vector((math.sin(a) * r, .008 - math.cos(a) * r * 1.17, z)) for a in ring] for z, r in ((2.256, .099), (2.262, .106), (2.304, .107), (2.312, .100))], "rouille", HEAD)
        for k in range(9):
            a = k / 9 * math.tau
            b, big = Vector((math.sin(a) * .103, .008 - math.cos(a) * .122, 2.296)), .115 if k == 0 else .085 if k % 2 else .060
            out = Vector((math.sin(a), -math.cos(a), 0))
            m.strand([b, b + out * .012 + Vector((0, 0, big * .5)), b + out * .034 + Vector((0, 0, big))], .021, .013, "os_sombre" if k % 2 else "rouille", HEAD, None, 5, None, lambda t: 1 - .92 * t)
            m.ball(b + out * .005 + Vector((0, 0, -.012)), (.007, .007, .007), "os", HEAD, 6, 4)
        long_ears(m, s["peau"], .20, .050, True)
        tusks(m, .068)
    on_head(m, s, crown)
    tassets(m, body, .84, .08, "fourrure", "fourrure_claire", 8)
    tassets(m, body, 1.00, .090, "rouille", "bordeaux", 6, .030, .5)
    sash(m, body, "cuir_sombre", 1.82, 1.28, True, .032)
    fur_collar(m, "fourrure", "fourrure_claire", .270, 1.90)
    teeth_necklace(m, body, 7, "croc", 1.80)
    for turn in (-34, 36):
        bone_trophy(m, body, turn, 1.18, 1.1, HIPS)
    cloak(m, "bordeaux", .62, "fourrure", width=.29, folds=6, clasp="os", jag=.10, room=.05)


def goblin_elder(m, body, s):
    """Vieux chaman : crête de cristaux violets, robe rouge en loques, grigris."""
    def crest():
        for k, (y, z, h) in enumerate(((-.090, 2.315, .10), (-.040, 2.352, .17), (.020, 2.355, .15), (.075, 2.325, .11))):
            m.strand([(0, y, z), (0, y + .012, z + h * .45), (0, y + .045, z + h)], .016, .036, "violet_sombre" if k % 2 else "gelee_venin_claire", HEAD, lambda p: (0, -1, 0), 5, None, lambda t: (.8 + t if t < .35 else 1.15 * (1 - t) / .65) + .03)
        for x in (-1, 1):
            for z, h in ((2.285, .11), (2.235, .08), (2.120, .07)):
                b = Vector((x * .086, .020, z))
                m.strand([b, b + Vector((x * h * .45, .010, h * .35)), b + Vector((x * h * .8, .040, h * .9))], .014, .024, "gelee_venin_claire", HEAD, None, 5, None, lambda t: 1.05 - 1.0 * t)
        long_ears(m, s["peau"], .25, .060, True)
    on_head(m, s, crest)
    skirt(m, body, .34, .13, "bordeaux", "violet_sombre", folds=8, jag=.16)
    tassets(m, body, .92, .07, "fourrure", "fourrure_claire", 7)
    fur_collar(m, "fourrure", "violet_sombre", .200, 1.875)
    teeth_necklace(m, body, 9, "os", 1.78)
    for turn, z in ((-36, 1.19), (0, 1.17), (38, 1.18)):
        bone_trophy(m, body, turn, z, .95, HIPS)


def glare(m, s, r):
    """Regard qui brûle au fond des orbites, visible de loin."""
    on_head(m, s, lambda: [m.ball((x * .037, -.088, 2.172), (r * 1.15, .012, r * .8), s["iris"], HEAD, 8, 5) for x in (-1, 1)])


def shade(m, body, s):
    """Ombre : crâne noir au fond d'une capuche, robe en lambeaux, fumée froide."""
    skull(m, s)
    glare(m, s, .0150)
    hood_up(m, "anthracite", True, 1.16, True)
    skirt(m, body, .16, .22, "anthracite", "violet_sombre", folds=9, jag=.30)
    skirt(m, body, .62, .20, "violet_sombre", "ombre", folds=7, jag=.26, lift=.030)
    skirt(m, body, .06, .15, "ombre", None, folds=7, jag=.26, lift=.004)
    sash(m, body, "ombre", 1.86, 1.28, True, .040)
    sash(m, body, "ombre", 1.84, 1.28, False, .030)
    for x in (-1, 1):  # lambeaux qui pendent des épaules et des manches
        for k in range(7):
            b = Vector((x * (.150 + .012 * k), -.115 + .036 * k, 1.885 - .010 * abs(k - 3)))
            m.strand([b, b + Vector((x * .050, 0, -.030)), b + Vector((x * .070, 0, -.16 - .05 * (k % 2)))], .034, .008, "violet_sombre" if k % 2 else "anthracite", CHEST, lambda p, s=x: (s, 0, .3), 5, None, lambda t: 1.1 - .85 * t)
    cloak(m, "anthracite", .20, "violet_sombre", width=.29, folds=7, clasp="mana_violet", jag=.32, room=.10)
    m.gem(body.at(0, 1.64, .036), .026, .014, .050, "mana_violet", CHEST, 6)
    for x in (-1, 1):
        for k in range(4):  # volutes qui montent des épaules
            b = Vector((x * (.13 + k * .035), .06 + .02 * (k % 2), 1.90 - k * .01))
            m.strand(curve([b, b + Vector((x * .05, .05, .08)), b + Vector((x * .02, .09, .16)), b + Vector((x * .08, .12, .24 + .05 * (k % 2)))], 6), .026, .016, "violet_sombre" if k % 2 else "ombre", CHEST, None, 5, None, lambda t: 1.05 - 1.0 * t)


def skeleton(s, extra):
    """Squelette complet : colonne, côtes, bassin, os longs, mains et pieds. Aucune chair dessous."""
    m, body, bone = Mesh(2), Body(s), "os"
    skull(m, s)
    glare(m, s, .0135)
    m.strand([(0, .046, z) for z in (1.20, 1.45, 1.70)] + [(0, .040, 1.88), (0, .020, 2.05)], .020, .016, "os_sombre", lambda p: HEAD if p.z > 1.96 else CHEST if p.z > 1.62 else body.weight(p.z), None, 6, None, lambda t: 1)
    knob = lambda t: 1 + .55 * (abs(2 * t - 1) ** 5)  # os long : renflé aux deux bouts
    front = lambda p: (0, -1, 0)
    for k in range(15):
        z = 1.235 + k * .058
        w = HEAD if z > 1.93 else body.weight(z)
        y = .050 - .022 * math.sin(min(k, 12) * .5) - .012 * max(0, k - 12)
        m.ball((0, y, z), (.034, .030, .021), bone, w, 7, 4)
        m.spike((0, y + .020, z), (0, y + .064, z - .022), .013, "os_sombre", w)
    m.strand([(0, -.098, 1.815), (0, -.112, 1.70), (0, -.100, 1.575)], .024, .012, bone, CHEST, front, 6, None, lambda t: 1.1 - .5 * t)

    def side():
        for k in range(7):
            z, rx = 1.830 - k * .056, (.105, .135, .152, .158, .154, .142, .122)[k]
            end = (.018, -.100, z - .040) if k < 5 else (rx * .72, -.082, z - .060)
            m.strand(curve([(.018, .058, z), (rx * .72, .070, z + .008), (rx, .000, z - .018), (rx * .66, -.082, z - .042), end], 9), .0125, .0095, bone, CHEST if z > 1.62 else blend(CHEST, SPINE, .5), None, 5, None, lambda t: 1)
        m.strand([(.016, -.092, 1.848), (.100, -.075, 1.872), (.195, -.005, 1.876)], .013, .012, bone, CHEST, None, 6, None, knob)
        m.solid([(.060, .075, 1.850), (.185, .040, 1.880), (.150, .070, 1.680), (.075, .082, 1.740), (.120, .096, 1.790)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (0, 3, 2, 1)], bone, CHEST)
        # Bassin : aile iliaque, puis arc vers l'avant.
        m.strand([(.020, .062, 1.175), (.092, .050, 1.245), (.142, .000, 1.215), (.118, -.062, 1.150)], .038, .016, bone, HIPS, lambda p: (p.x, p.y, 0), 6, None, lambda t: 1.1 - .45 * t)
        m.strand([(.118, -.055, 1.155), (.070, -.078, 1.085), (.010, -.080, 1.095)], .018, .015, bone, HIPS, None, 6, None, lambda t: 1)
        # Bras.
        z, low, palm = 1.860, {"lowerarm.l": 1}, {"hand.l": 1}
        m.ball((.212, .002, z), (.034, .034, .034), bone, UPPER, 8, 5)
        m.strand([(.215, .002, z), (.330, .004, z), (.470, .010, z), (.592, .018, z)], .021, .021, bone, UPPER, None, 7, None, knob)
        for dy, dz, k in ((.020, .010, 1), (-.016, -.010, .85)):
            m.strand([(.618, .020 + dy * .8, z + dz * .6), (.780, .012 + dy * 1.25, z + dz), (.955, .004 + dy, z + dz * .5)], .0135 * k, .0135 * k, bone, LOWER, None, 6, None, knob)
        m.ball((.975, .003, z), (.022, .034, .016), bone, palm, 7, 4)
        for y, long in ((-.034, .92), (-.0115, 1.04), (.0110, 1.0), (.0325, .82)):
            m.strand([(.985, y * .6, z), (1.060, y, z - .003)], .0095, .0090, bone, palm, None, 5, None, knob)
            m.strand([(1.066, y, z - .004), (1.096, y, z - .014), (1.106, y * .96, z - .046 * long), (1.080, y * .92, z - .074 * long), (1.054, y * .90, z - .074 * long)], .0082, .0082, bone, palm, None, 5, None, lambda t: 1.1 + .22 * math.sin(t * math.pi * 6) - .35 * t)
        m.strand([(.990, -.026, z - .002), (1.020, -.052, z - .020), (1.046, -.050, z - .046), (1.064, -.036, z - .060)], .0095, .0095, bone, palm, None, 5, None, lambda t: 1.1 - .35 * t)
        # Jambe.
        up, down, foot, toes = {"upperleg.l": 1}, {"lowerleg.l": 1}, {"foot.l": 1}, {"toes.l": 1}
        m.ball((.098, .000, 1.120), (.036, .036, .036), bone, up, 8, 5)
        m.strand([(.128, -.002, 1.120), (.112, -.012, .960), (.106, -.018, .800), (.105, -.018, .690)], .027, .027, bone, up, None, 8, None, knob)
        m.ball((.105, -.058, .668), (.026, .016, .030), bone, blend(up, down, .5), 7, 4)
        m.strand([(.100, -.006, .632), (.103, .012, .460), (.105, .040, .300), (.105, .048, .130)], .026, .026, bone, down, None, 8, None, knob)
        m.strand([(.142, .010, .610), (.145, .030, .400), (.136, .052, .140)], .011, .011, bone, down, None, 5, None, knob)
        m.ball((.105, .078, .055), (.030, .042, .046), bone, foot, 8, 5)
        for i, dx in enumerate((-.034, -.016, .002, .019, .036)):
            long = 1.06 - i * .07
            m.strand([(.105 + dx * .5, .020, .082), (.105 + dx * .9, -.050, .052), (.105 + dx, -.105 * long, .024)], .0125, .0115, bone, foot, None, 5, None, knob)
            m.strand([(.105 + dx, -.108 * long, .024), (.105 + dx * 1.1, -.142 * long, .026), (.105 + dx * 1.12, -.172 * long, .012)], .0115, .0100, bone, toes, None, 5, None, lambda t: 1.15 - .45 * t)
    m.mirrored(side)
    extra(m, body, s)
    return m


def skeleton_warrior(m, body, s):
    def helm():
        turns = [math.radians(a) for a in range(0, 360, 20)]
        rows = [[Vector((math.sin(a) * rx, .010 - math.cos(a) * ry, z - .030 * gauss(math.pi - a, .9))) for a in turns] for z, rx, ry in ((2.222, .104, .122), (2.228, .112, .130), (2.256, .110, .128), (2.312, .100, .114), (2.360, .070, .082), (2.388, .024, .030))]
        ids = m.grid(rows, lambda i, j: "rouille" if i < 2 else "acier_sombre", HEAD)
        m.add(ids[-1], "acier_sombre")
        m.strand([(0, -.124, 2.140), (0, -.132, 2.235), (0, -.108, 2.330), (0, -.030, 2.398), (0, .070, 2.375), (0, .134, 2.250)], .011, .014, "rouille", HEAD, lambda p: (p.x, p.y, p.z - 2.18), 6, None, lambda t: 1)
        m.spike((0, -.015, 2.385), (0, .020, 2.485), .017, "rouille", HEAD)
    on_head(m, s, helm)
    pauldron(m, s, .95)
    skirt(m, body, .78, .05, "bordeaux", "cuir_sombre", folds=7, jag=.22)
    tassets(m, body, 1.02, .070, "cuir_sombre", "rouille", 6)
    belt(m, body, s)
    sash(m, body, "cuir_sombre", 1.84, 1.28, True, .026)
    shell(m, body, 1.27, 1.46, "cuir_sombre", .006, .6, None, 0, "rouille")


def skeleton_archer(m, body, s):
    hood_up(m, "anthracite", True, 1.12)
    cloak(m, "anthracite", .70, "cuir_sombre", width=.24, folds=6, clasp="rouille", jag=.24)
    skirt(m, body, .90, .04, "vert_sombre", None, folds=7, jag=.18)
    belt(m, body, s)
    sash(m, body, "cuir_sombre", 1.84, 1.28, True, .024)
    sash(m, body, "cuir", 1.84, 1.28, False, .018)
    quiver(m, "os")
    pouch(m, body, 60, "cuir")


def golem(mossy=False):
    """Golem de pierre : blocs taillés, joints de mousse, runes et cœur de mana.
    mossy : l'ancien, plus clair, plus lourd de la tête, mangé par la mousse."""
    m, rng = Mesh(1), random.Random(34 if mossy else 21)
    m.facets = True

    def rock(center, rx, ry, rz, w, mat="pierre", sides=9):
        x, y, z = center
        rings, shift = [], rng.uniform(0, 1)
        lumps = [rng.uniform(.88, 1.08) for _ in range(sides)]
        for h, k in ((-1.0, .50), (-.84, .80), (-.40, 1.0), (.10, 1.03), (.50, .97), (.84, .78), (1.0, .46)):
            ring = []
            for i in range(sides):
                a = (i + shift + rng.uniform(-.08, .08)) / sides * math.tau
                r = k * lumps[i] * rng.uniform(.97, 1.03)
                c, s = math.cos(a), math.sin(a)
                c, s = math.copysign(abs(c) ** .82, c), math.copysign(abs(s) ** .82, s)
                ring.append(m.vert((x + c * rx * r, y + s * ry * r, z + rz * (h + rng.uniform(-.04, .04))), w))
            rings.append(ring)
        for n, (a, b) in enumerate(zip(rings, rings[1:])):
            for i in range(sides):
                j = (i + 1) % sides
                m.add((a[i], a[j], b[j], b[i]), "pierre_claire" if n in (0, 5) and mat == "pierre" else mat)
        m.add(tuple(reversed(rings[0])), mat)
        m.add(rings[-1], mat)

    def rune(points, w):
        m.strand(points, .012, .010, "mana", w, lambda p: (p.x * .4, -1, 0), 4, None, lambda t: 1)
    rock((0, .01, 1.72), .41, .27, .27, CHEST, sides=11)
    rock((0, 0, 1.40), .27, .20, .15, SPINE)
    rock((0, 0, 1.17), .27, .20, .13, HIPS)
    rock((0, -.05, 2.09), .150, .150, .140, HEAD, "pierre_claire")
    rock((0, -.150, 2.150), .150, .075, .040, HEAD, "pierre", 8)
    rock((0, -.135, 1.985), .115, .080, .050, HEAD, "pierre", 8)
    for x in (-1, 1):
        m.gem((x * .058, -.202, 2.090), .032, .018, .017, "mana", HEAD, 6)
        rock((x * .22, .03, 1.985), .17, .16, .11, CHEST)
        rune([(x * .10, -.268, 1.72), (x * .20, -.262, 1.80), (x * .29, -.235, 1.80)], CHEST)
        rune([(x * .10, -.268, 1.66), (x * .19, -.262, 1.59), (x * .28, -.232, 1.60)], CHEST)
    m.gem((0, -.262, 1.69), .080, .055, .105, "mana", CHEST, 6)
    for k in range(7):
        a = k / 7 * math.tau
        rock((math.cos(a) * .135, -.258, 1.69 + math.sin(a) * .165), .050, .040, .040, CHEST, "pierre_claire", 6)
    for (x, y, z), s in (((.18, .02, 2.085), .13), ((-.27, .05, 2.080), .11), ((.04, .19, 1.98), .13), ((-.03, .00, 2.225), .10)):
        w = HEAD if z > 2.2 else CHEST
        m.gem((x, y, z), s, s * .9, .035, "mousse", w, 9)
        for k in range(7):
            a = k * 2.4
            m.spike((x + math.cos(a) * s * .6, y + math.sin(a) * s * .5, z), (x + math.cos(a) * s * .9, y + math.sin(a) * s * .8, z + .07), .016, "mousse", w)

    def limbs():
        z = 1.86
        rock((.310, 0, z), .160, .170, .165, {"upperarm.l": 1})
        rock((.500, .01, z), .115, .115, .115, {"upperarm.l": 1}, "pierre_claire", 8)
        rock((.690, .02, z), .120, .140, .135, {"lowerarm.l": 1}, "pierre", 8)
        rock((.870, .01, z), .150, .185, .180, {"lowerarm.l": 1})
        for k in range(3):
            rock((1.080, -.095 + k * .095, z - .02), .090, .045, .085, {"hand.l": 1}, "pierre_claire", 7)
        rock((1.010, -.150, z - .05), .085, .045, .060, {"hand.l": 1}, "pierre_claire", 7)
        rune([(.78, -.180, z + .05), (.86, -.196, z - .02), (.94, -.186, z + .05)], {"lowerarm.l": 1})
        x = .155
        rock((x - .01, 0, 1.02), .135, .145, .160, {"upperleg.l": 1})
        rock((x, -.02, .770), .115, .125, .120, {"upperleg.l": 1}, "pierre_claire", 8)
        rock((x, .02, .500), .140, .150, .170, {"lowerleg.l": 1}, "pierre")
        rock((x, .04, .260), .120, .130, .110, {"lowerleg.l": 1}, "pierre_claire", 8)
        rock((x, -.01, .085), .140, .170, .085, {"foot.l": 1})
        for k in range(3):
            rock((x - .085 + k * .085, -.190, .055), .045, .070, .055, {"toes.l": 1}, "pierre_claire", 7)
    m.mirrored(limbs)
    if mossy:
        for x in (-1, 1):  # dalles dressées de part et d'autre de la tête, épaules envahies
            rock((x * .185, .010, 2.150), .062, .105, .165, HEAD, "pierre", 7)
            rock((x * .070, -.165, 2.030), .040, .035, .040, HEAD, "pierre", 6)
        rock((0, .000, 2.260), .130, .125, .060, HEAD, "pierre", 8)
        for x, y, z, r, w in ((.20, -.03, 2.310, .055, HEAD), (-.17, .00, 2.315, .050, HEAD), (.05, -.05, 2.320, .070, HEAD), (.30, -.10, 2.070, .110, CHEST), (-.16, -.12, 2.060, .100, CHEST), (.20, -.255, 1.900, .070, CHEST), (-.27, -.225, 1.560, .070, CHEST), (.12, -.200, 1.290, .060, HIPS)):
            m.gem((x, y, z), r, r * .8, r * .42, "mousse", w, 8)
            for q in range(5):  # coussins qui débordent autour
                a = q * 2.4 + x * 9
                k = r * (.62 - .06 * q)
                m.gem((x + math.cos(a) * r * .85, y + math.sin(a) * r * .7 - .01, z - .012 * q), k, k * .8, k * .55, "mousse", w, 6)
        swap = {"pierre": "pierre_claire", "pierre_claire": "pierre"}
        m.mats = [swap.get(n, n) for n in m.mats]
    return m


# ------------------------------------------------------------------ fiches des bipèdes

def person(**more):
    return dict(dict(torse="cuir_sombre", bottes=None, cheveux=("aucune", "cheveux_noirs"), pantalon="cuir_sombre"), **more)


GOBLIN = dict(muscle=.35, carrure=.86, tete=1.58, large=1.24, oeil=.02, iris="lave_claire", griffes="os_sombre", bas_visage=.12,
              traits=dict(machoire=.92, largeur=1.05, nez_longueur=2.0, nez_largeur=1.8, nez_arete=2.2, arcade=1.8, pommettes=1.6, menton=1.7, levres=.5, oeil=.0230, colere=1.4, sourcil=1.2, inclinaison=9))
BIPEDS = {
    "gobelin_pillard": person(**GOBLIN, peau="peau_gobelin", manches=("peau_gobelin", "peau_gobelin", "cuir"), ceinture="cuir_clair", boucle="os", sourcils="nuit", extra=goblin),
    "gobelin_archer": person(**dict(GOBLIN, carrure=.80, muscle=.2, iris="braise", traits=dict(GOBLIN["traits"], nez_longueur=2.4, machoire=.84, ouverture=.8)), peau="peau_gobelin", manches=("vert_sombre", "peau_gobelin", "cuir_sombre"), manche_courte=.32, ceinture="cuir_sombre", boucle="cuivre", sourcils="nuit", extra=goblin_archer),
    "gobelin_sorcier": person(**dict(GOBLIN, carrure=.78, muscle=.0, age=1, iris="poison", traits=dict(GOBLIN["traits"], nez_longueur=2.6, menton=2.4, machoire=.82)), peau="peau_gobelin_sombre", torse="violet_sombre", manches=("violet_sombre", "violet_sombre", None), ampleur=.035, ourlet="bordeaux", ceinture="os_sombre", boucle="os", barbe="bouc", barbe_teinte="cheveux_gris", sourcils="cheveux_gris", extra=goblin_shaman),
    "hobgobelin": person(peau="peau_hobgobelin", torse="peau_hobgobelin", torse_nu=True, carrure=1.34, muscle=1.25, tete=1.16, manches=("peau_hobgobelin", "peau_hobgobelin", "rouille"), lames="acier_sombre", pantalon="cuir_sombre", bottes=("fourrure", "fourrure_claire"), tige=.50, ceinture="cuir_sombre", boucle="acier_sombre",
                         epaulieres=("rouille", "acier_sombre"), rivet="acier", pointes="os", cheveux=("noeud", "cheveux_noirs"), barbe="bouc", iris="lave_claire", griffes="os_sombre",
                         traits=dict(machoire=1.16, largeur=1.05, nez_largeur=1.9, nez_longueur=1.0, nez_arete=.6, arcade=2.2, pommettes=1.7, levres=.9, colere=1.8, sourcil=1.5), extra=hobgoblin),
    "grand_orc": person(peau="peau_orc", torse="peau_orc", torse_nu=True, carrure=1.52, muscle=1.5, gras=.05, tete=1.14, manches=("peau_orc", "peau_orc", "acier_noir"), lames="bordeaux", pantalon="cuir_sombre", bottes=("acier_noir", "fourrure"), tige=.48, ceinture="cuir_sombre", boucle="os",
                        epaulieres=("acier_noir", "bordeaux"), rivet="os", pointes="os", genouilleres="acier_noir", cheveux=("crete", "cheveux_noirs"), iris="braise", griffes="os_sombre",
                        traits=dict(machoire=1.30, largeur=1.08, nez_largeur=1.8, nez_longueur=.75, nez_arete=.4, arcade=2.6, pommettes=1.8, levres=1.0, colere=2, sourcil=1.3), extra=orc),
    "ogre_deux_tetes": person(peau="peau_ogre", torse="peau_ogre", torse_nu=True, carrure=1.58, muscle=.9, gras=.95, tete=1.02, manches=("peau_ogre", "peau_ogre", "cuir"), pantalon="cuir", ceinture="corde", boucle="os", iris="iris_noisette", griffes="os_sombre", pointure=1.15,
                              traits=dict(machoire=1.22, largeur=1.02, nez_largeur=2.1, nez_longueur=1.15, nez_arete=.7, arcade=2.4, pommettes=1.2, levres=1.5, sourcil=1.6), sans_cou=True, tete_a_part=two_heads, extra=ogre),
    "archer_dechu": person(peau="peau_morte", torse="anthracite", carrure=.98, muscle=.1, manches=("anthracite", "anthracite", "rouille"), pantalon="nuit", bottes=("cuir_sombre", "rouille"), tige=.56, ceinture="cuir_sombre", boucle="rouille", gants="cuir_sombre", mitaines=True, lames="cuir_sombre",
                           iris="braise", sourcils="nuit", age=1.4, traits=dict(machoire=.90, pommettes=2.4, arcade=1.8, colere=.8, levres=.3), extra=fallen_archer),
    "chevalier_dechu": person(peau="nuit", torse="anthracite", carrure=1.28, muscle=.9, manches=("anthracite", "acier_sombre", "acier_sombre"), lames="rouille", pantalon="anthracite", bottes=("acier_sombre", "rouille"), tige=.50, jambieres="acier_sombre", genouilleres="acier_sombre", ceinture="cuir_sombre", boucle="rouille",
                              gants="acier_sombre", epaulieres=("acier_sombre", "rouille"), rivet="acier", casque=("acier_sombre", "rouille", "braise"), tete_a_part=lambda m, s: None, extra=fallen_knight),
    "chevalier_mort": person(peau="nuit", torse="acier_noir", carrure=1.46, muscle=1.1, manches=("acier_noir", "acier_noir", "acier_noir"), lames="or", pantalon="nuit", bottes=("acier_noir", "or"), tige=.52, jambieres="acier_noir", genouilleres="acier_noir", ceinture="nuit", boucle="mana_violet",
                             gants="acier_noir", ourlet_gants="or", epaulieres=("acier_noir", "or"), rivet="mana_violet", pointes="os_sombre", casque=("acier_noir", "or", "mana_violet"), tete_a_part=lambda m, s: None, extra=death_knight),
    "liche": person(peau="os", torse="nuit", carrure=.90, muscle=0, col=40, manches=("nuit", "nuit", None), ampleur=.060, ourlet="or", pantalon="nuit", bottes=("nuit", "nuit"), tige=.40, ceinture="or", boucle="mana", iris="mana", griffes="os_sombre", tete=1.08, tete_a_part=lambda m, s: None, extra=lich),
    "elfe_glace": person(peau="peau_glace", femme=True, carrure=.98, muscle=.35, poitrine=.8, torse="peau_yeti", manches=("peau_yeti", "peau_yeti", "acier"), lames="glace", pantalon="acier_sombre", bottes=("acier", "glace"), tige=.62, ceinture="acier_sombre", boucle="glace", gants="peau_yeti",
                         cheveux=("long", "toison_blanche"), sourcils="toison_blanche", iris="mana", oreille_pointue=1.5, traits=dict(machoire=.88, pommettes=1.7, inclinaison=9, nez_arete=1.2, colere=.6), extra=ice_elf),
    "yeti": person(peau="peau_yeti", torse="peau_yeti", torse_nu=True, carrure=1.62, muscle=1.3, gras=.25, tete=1.22, manches=("peau_yeti", "peau_yeti", None), pantalon="toison_ombre", griffes="os_sombre", pointure=1.35, iris="mana", sourcils="toison_ombre",
                   traits=dict(machoire=1.25, largeur=1.05, nez_largeur=2.2, nez_longueur=.55, nez_arete=.2, arcade=2.8, pommettes=1.4, levres=.8, colere=1.2, sourcil=1.8), tete_a_part=yeti_head, extra=yeti),
    "loup_garou": person(peau="loup_brun_clair", torse="loup_brun_clair", torse_nu=True, carrure=1.36, muscle=1.35, manches=("loup_brun_clair", "loup_brun_clair", None), pantalon="loup_brun", griffes="croc", pointure=1.25, pelage=None, tete_a_part=werewolf_head, extra=werewolf),
    "bandit": person(peau="peau_claire", carrure=1.08, muscle=.6, torse="cuir_sombre", manches=("anthracite", "anthracite", "cuir_sombre"), pantalon="anthracite", bottes=("cuir_sombre", "cuir"), tige=.56, ceinture="cuir", boucle="acier_sombre", gants="cuir_sombre", mitaines=True,
                     epaulieres=("cuir_sombre", "bordeaux"), rivet="acier", chapeau=True, cheveux=("plat", "cheveux_noirs"), iris="iris_bleu", masque="bordeaux", sans_oreilles=True, tete=.95, traits=dict( nez_largeur=1.3, arcade=1.7, sourcil=1.4, colere=1.6), extra=bandit),
    "gobelin": person(**dict(GOBLIN, carrure=.84, muscle=.25), peau="peau_gobelin", manches=("peau_gobelin", "peau_gobelin", "cuir_sombre"), pantalon="cuir_sombre", bottes=("cuir", "cuir_clair"), tige=.40, ceinture="corde", boucle="os", sourcils="nuit", extra=goblin_hooded),
    "chef_gobelin": person(**dict(GOBLIN, carrure=1.30, muscle=1.15, gras=.20, tete=1.44, large=1.20, iris="lave_claire", traits=dict(GOBLIN["traits"], machoire=1.22, nez_longueur=1.3, nez_largeur=2.0, arcade=2.6, levres=.9, colere=2)), peau="peau_gobelin_sombre", torse="peau_gobelin_sombre", torse_nu=True,
                           manches=("peau_gobelin_sombre", "peau_gobelin_sombre", "rouille"), lames="acier_sombre", pantalon="cuir_sombre", bottes=("fourrure", "rouille"), tige=.50, ceinture="cuir_sombre", boucle="os", epaulieres=("rouille", "acier_sombre"), rivet="os", pointes="os", sourcils="nuit", extra=goblin_chief),
    "gobelin_chaman": person(**dict(GOBLIN, carrure=.80, muscle=.05, age=1.5, iris="mana_violet", traits=dict(GOBLIN["traits"], nez_longueur=2.3, menton=2.1, machoire=.88, pommettes=2.2)), peau="peau_gobelin_sombre", torse="peau_gobelin_sombre", torse_nu=True, manches=("peau_gobelin_sombre", "peau_gobelin_sombre", "os_sombre"),
                             pantalon="violet_sombre", ceinture="os_sombre", boucle="os", sourcils="cheveux_gris", extra=goblin_elder),
    "spectre": person(peau="ombre", torse="anthracite", carrure=.98, muscle=0, manches=("anthracite", "anthracite", None), ampleur=.075, ourlet="violet_sombre", pantalon="ombre", bottes=("ombre", "ombre"), tige=.40, ceinture="violet_sombre", boucle="mana_violet", iris="mana_violet", griffes="mana_violet", tete=1.06,
                      tete_a_part=lambda m, s: None, extra=shade),
    "geant_faille": person(peau="peau_geant", torse="peau_geant", torse_nu=True, carrure=1.66, muscle=1.45, tete=.98, manches=("peau_geant", "peau_geant", "or"), lames="cuir_sombre", pantalon="violet_sombre", ceinture="cuir_sombre", boucle="mana_violet", iris="mana_violet", griffes="pierre", pointure=1.2,
                           traits=dict(machoire=1.28, largeur=1.0, nez_largeur=1.5, nez_longueur=1.0, nez_arete=1.8, arcade=2.8, pommettes=1.8, colere=1.6, sourcil=1.6), cheveux=("aucune", "pierre"), extra=giant),
}


BONES = dict(peau="os", iris="mana", tete=1.06, carrure=.92, muscle=0, torse="os", pantalon="os", manches=("os", "os", None), ceinture="cuir_sombre", boucle="rouille", epaulieres=("rouille", "acier_sombre"), rivet="acier")
OTHERS = {  # corps qui ne partent pas d'un être de chair
    "golem_pierre": golem, "golem": lambda: golem(True),
    "squelette_guerrier": lambda: skeleton(person(**BONES), skeleton_warrior), "squelette_archer": lambda: skeleton(person(**BONES), skeleton_archer),
}


def biped(name, armature):
    s = BIPEDS[name]
    m = Mesh(2)
    body = torso(m, s)
    s.get("tete_a_part", head)(m, s)
    m.mirrored(lambda: arm(m, s))
    m.mirrored(lambda: leg(m, s))
    s["extra"](m, body, s)
    return m


# ------------------------------------------------------------------ quadrupèdes (squelette du loup)

B = lambda *names: {n: 1 / len(names) for n in names}


def iron_wolf():
    return canine(dict(fur="loup", light="loup_clair", glow="mana", bulk=1.06, ruff=1.0, tail="fluffy", fangs="acier"))


def lean_wolf():
    """Loup maigre : chassé de la meute, le poil roux terni, les côtes sous la peau et des crocs ordinaires."""
    return canine(dict(fur="loup_brun", light="loup_brun_clair", glow="croc", bulk=.84, ruff=.45, tail="fluffy", ears=1.12, scars=True, seed=11))


def blade_stalker():
    """Traqueur griffe-lame : maigre, bas sur pattes, deux faux d'os aux avant-bras."""
    m = canine(dict(fur="traqueur", light="traqueur_clair", glow="lave_claire", bulk=.90, ruff=.35, tail="whip", ears=.55, stripes="molosse", fangs="croc"))

    def blades():
        fl = {"FrontLowerLeg.L": 1}
        m.strand([(.36, -.90, .92), (.46, -.82, 1.10), (.56, -.52, 1.42), (.58, -.12, 1.62), (.52, .26, 1.60)], .085, .020, "acier", fl, lambda p: (1, 0, 0), 6, None, lambda t: .7 + .5 * math.sin(t * math.pi * .7) if t < .75 else 1.25 * (1 - t) * 3.2 + .04)
        m.ball((.35, -.90, .95), (.085, .10, .13), "traqueur_clair", fl, 10, 6)
        for k in range(3):
            m.spike((.34 - k * .07, -.80 + k * .05, 1.90 - k * .02), (.50 - k * .10, -.46 + k * .08, 2.24 + k * .04), .060, "acier", B("FrontShoulder.L", "Torso2"))
    m.mirrored(blades)
    return m


def shadow_hound():
    """Molosse d'ombre : masse noire, fumée violette le long de l'échine."""
    m = canine(dict(fur="molosse", light="molosse_clair", glow="mana_violet", bulk=1.24, ruff=.7, tail="whip", ears=.7, smoke="mana_violet", muzzle=1.25, fangs="croc"))
    return m


def rift_jackal():
    """Chacal des failles : longues pattes, grandes oreilles, collier de bronze funéraire."""
    m = canine(dict(fur="chacal_sombre", light="chacal", glow="mana", bulk=.88, ruff=.15, tail="brush", ears=1.65, muzzle=.86, fangs="croc", collar=("or", "mana")))
    return m


def three_heads():
    """Molosse à trois têtes, gardien des portes : braise dans les gueules, échine en flammes."""
    return canine(dict(fur="molosse", light="dragon", glow="braise", bulk=1.42, ruff=.8, tail="whip", ears=.75, smoke="lave", muzzle=1.35, fangs="croc", heads=3, collar=("acier_noir", "braise")))


def ice_bear():
    from generer_creatures import bear
    m = bear(("ours_glace", "ours_glace_clair", "mana"))
    rng = random.Random(7)
    for k in range(18):  # l'hiver lui a poussé sur le dos
        y, x = -1.05 + (k % 9) * .20, (-1 if k < 9 else 1) * rng.uniform(.10, .42)
        z = 2.36 - abs(x) * .55 - max(0, y + .4) * .16
        w = B("Torso3") if y < -.9 else B("Torso2") if y < -.35 else B("Torso") if y < .15 else B("Back")
        h = rng.uniform(.18, .46) * (1.2 if y < -.3 else .8)
        m.gem((x, y, z), .055, .055, h, "glace", w, 6)
    return m


def dragon():
    """Dragon ancien : écailles sombres, ventre de braise, ailes repliées, couronne de cornes."""
    m, rng, fur, light, glow = Mesh(2), random.Random(33), "dragon", "dragon_clair", "lave"
    m.loft([(1.06, .20, .24, 0, 1.78, B("Back")), (.86, .44, .48, 0, 1.66, B("Back")), (.50, .54, .60, 0, 1.60, B("Back")), (.10, .52, .60, 0, 1.60, B("Back", "Torso")),
            (-.28, .58, .70, 0, 1.60, B("Torso", "Torso2")), (-.68, .64, .80, 0, 1.64, B("Torso2")), (-1.00, .52, .68, 0, 1.74, B("Torso2", "Torso3")), (-1.16, .38, .50, 0, 1.90, B("Torso3"))], fur, axis="y", sides=10)
    neck = curve([(0, -1.00, 1.86), (0, -1.28, 2.20), (0, -1.42, 2.62), (0, -1.58, 2.98), (0, -1.86, 3.18)], 16)
    bones = lambda t: B("Torso3") if t < .12 else B("Neck1") if t < .36 else B("Neck2") if t < .62 else B("Neck3") if t < .85 else B("Head")
    for a, b, t in [(p, q, i / 16) for i, (p, q) in enumerate(zip(neck, neck[1:]))]:
        r = .36 - .19 * t
        m.strand([a, a.lerp(b, .5), b + (b - a) * .35], r, r * 1.08, fur, bones(t), lambda p: (0, .6, 1), 14, None, lambda u, r=r: 1.05 - .10 * u)
        d = (b - a).normalized()
        front = Vector((0, -d.z, d.y)).normalized()
        m.strand([a + front * r * .84, a.lerp(b, .5) + front * r * .96, b + front * r * .84], r * .55, .05, light, bones(t), lambda p, f=front: f, 8, None, lambda u: 1)
        m.spike(a - front * r * .85, a - front * (r * 1.0 + .20) + Vector((0, .10, .02)), .060, "os_sombre", bones(t))
    h, o = B("Head"), Vector((0, -1.90, 3.16))
    at = lambda x, y, z: o + Vector((x, y, z))
    m.loft([(o.y + .20, .15, .15, 0, o.z + .02, h), (o.y + .02, .23, .20, 0, o.z + .06, h), (o.y - .22, .22, .18, 0, o.z + .03, h), (o.y - .46, .15, .12, 0, o.z - .02, h), (o.y - .72, .125, .105, 0, o.z - .04, h), (o.y - .86, .085, .070, 0, o.z - .05, h)], fur, axis="y", sides=9, square=.85)
    m.loft([(o.y - .02, .17, .075, 0, o.z - .17, h), (o.y - .40, .125, .058, 0, o.z - .215, h), (o.y - .78, .085, .042, 0, o.z - .200, h)], fur, axis="y", sides=8)
    m.loft([(o.y - .10, .13, .030, 0, o.z - .105, h), (o.y - .72, .075, .020, 0, o.z - .135, h)], glow, axis="y", sides=7)
    for x in (-1, 1):
        m.strand([at(x * .10, -.28, .17), at(x * .19, -.14, .20), at(x * .25, .06, .16)], .050, .040, fur, h, None, 7)
        m.ball(at(x * .168, -.20, .095), (.034, .052, .032), "lave_claire", h, 10, 6)
        m.ball(at(x * .192, -.215, .095), (.014, .012, .030), "nuit", h, 6, 5)
        m.ball(at(x * .055, -.84, .025), (.020, .024, .016), "nuit", h, 7, 4)
        for k in range(6):
            y = -.24 - k * .105
            m.spike(at(x * (.145 - k * .009), y, -.075), at(x * (.150 - k * .009), y - .015, -.175 - (.05 if k == 4 else 0)), .022, "croc", h)
            m.spike(at(x * (.128 - k * .008), y - .05, -.185), at(x * (.130 - k * .008), y - .06, -.105), .017, "croc", h)
        for pts, r in (([(.13, .06, .16), (.24, .30, .28), (.30, .60, .34), (.26, .86, .48)], .070), ([(.19, .04, .06), (.32, .22, .08), (.42, .44, .06), (.44, .60, .14)], .052), ([(.19, .00, -.06), (.30, .14, -.10), (.38, .30, -.14)], .040)):
            m.strand([at(x * a, b, c) for a, b, c in [tuple(q) for q in curve(pts, 10)]], r, r, "os_sombre", h, None, 8, None, lambda t: (1 - .92 * t ** 1.2) * (1 + .08 * math.sin(t * 40)))
    # Plaques du ventre et crête du dos.
    for k in range(9):
        y = -.92 + k * .20
        z = monotone_z(y)
        m.strand([(-.34, y, z + .10), (0, y - .03, z - .02), (.34, y, z + .10)], .125, .045, light, B("Torso2") if y < -.3 else B("Torso") if y < .2 else B("Back"), lambda p: (0, 0, -1), 6, None, lambda t: 1)
    for k in range(11):
        y = -.95 + k * .19
        w = B("Torso3") if y < -.85 else B("Torso2") if y < -.3 else B("Torso") if y < .2 else B("Back")
        z = 2.36 - max(0, y + .55) * .16
        m.strand([(0, y - .08, z - .08), (0, y + .04, z + .16), (0, y + .22, z + .36 - .015 * k)], .040, .085, "os_sombre", w, lambda p: (0, -1, .5), 6, None, lambda t: 1 - .92 * t)
    # Écailles des flancs.
    for x in (-1, 1):
        for r in range(5):
            for k in range(9):
                y = -.95 + (k + .5 * (r % 2)) * .22
                a = math.radians(-8 + r * 20)
                rx, rz, cz = (monotone([-1.0, -.68, -.28, .10, .50, .86], v, y) * 1.02 for v in ([.52, .64, .58, .52, .54, .44], [.68, .80, .70, .60, .60, .48], [1.706, 1.608, 1.569, 1.569, 1.569, 1.627]))
                c = Vector((x * math.cos(a) * rx, y, cz + math.sin(a) * rz * .94))
                out = Vector((x * math.cos(a), 0, math.sin(a)))
                w = B("Torso2") if y < -.3 else B("Torso") if y < .2 else B("Back")
                m.strand([c - Vector((0, .08, 0)), c + out * .035, c + out * .030 + Vector((0, .15, -.02))], .085, .026, fur if (r + k) % 4 else light, w, lambda p, o=out: o, 6, None, lambda t: .6 + .6 * math.sin(t * math.pi * .8))
    beast_legs(m, fur, "os_sombre", 1.62, True)

    def wing():
        w = B("Wing.L")
        root, elbow, wrist = Vector((.42, -.52, 2.18)), Vector((1.02, .22, 2.72)), Vector((1.22, -.62, 3.52))
        for a, b, r in ((root, elbow, .105), (elbow, wrist, .080)):
            m.strand([a, a.lerp(b, .5), b], r, r, fur, w, None, 9, None, lambda t: 1.1 - .25 * t)
        m.spike(wrist, wrist + Vector((.06, -.26, .16)), .055, "os_sombre", w)
        tips = [Vector((1.56, .50, 3.02)), Vector((1.40, 1.18, 2.44)), Vector((1.08, 1.56, 1.92)), Vector((.60, 1.10, 1.86))]
        fingers = [curve([wrist, wrist.lerp(tip, .5) + Vector((.12, .10, .16)), tip], 8) for tip in tips[:3]] + [curve([elbow, elbow.lerp(tips[3], .5) + Vector((.05, .02, .05)), tips[3]], 8)]
        for f in fingers:
            m.strand(f, .036, .036, fur, w, None, 7, None, lambda t: 1.1 - .85 * t)
        for a, b in zip(fingers, fingers[1:]):  # membrane tendue, bord creusé entre les doigts
            rows = []
            for i in range(9):
                line = []
                for j in range(6):
                    u = j / 5
                    sag = 1 - .22 * math.sin(u * math.pi) * (i / 8) ** 2
                    p = a[0].lerp(b[0], u).lerp(a[i].lerp(b[i], u), 1)
                    q = a[0].lerp(b[0], u)
                    line.append(q + (p - q) * sag + Vector((-.05, 0, 0)) * math.sin(u * math.pi) * (i / 8))
                rows.append(line)
            m.grid(rows, "membrane", w, False, lambda p: (1, 1, 1))
            m.grid([[p + Vector((-.012, 0, -.004)) for p in r][::-1] for r in rows], "membrane", w, False, lambda p: (.7, .7, .7))
    m.mirrored(wing)
    tail = curve([(0, .90, 1.78), (0, 1.25, 1.80), (0, 1.70, 1.74), (0, 2.20, 1.66), (0, 2.70, 1.70)], 16)
    for i, (a, b) in enumerate(zip(tail, tail[1:])):
        t = i / 16
        w = B(f"Tail{1 + min(7, int(t * 8))}")
        r = .30 * (1 - t) ** 1.1 + .035
        m.strand([a, a.lerp(b, .5), b + (b - a) * .4], r, r, fur, w, None, 12, None, lambda u: 1.04 - .10 * u)
        m.spike(a + Vector((0, 0, r * .8)), a + Vector((0, .14, r + .20 * (1 - t) + .05)), .045 * (1.2 - t), "os_sombre", w)
    m.spike(tail[-1], tail[-1] + Vector((0, .38, .06)), .080, "os_sombre", B("Tail8"))
    return m


def monotone_z(y):
    return monotone([-1.0, -.68, -.28, .10, .50, .90], [1.12, .88, .94, 1.04, 1.04, 1.22], y)


BEASTS = {  # nom : (squelette, maillage, clips repos / marche / attaque / mort, largeur du rendu, hauteur visée)
    "loup_croc_de_fer": ("loup", iron_wolf, 5.8, 1.4), "loup_maigre": ("loup", lean_wolf, 5.8, 1.4), "traqueur_griffe_lame": ("loup", blade_stalker, 5.8, 1.3), "molosse_ombre": ("loup", shadow_hound, 5.8, 1.4), "chacal_failles": ("loup", rift_jackal, 5.8, 1.5),
    "molosse_trois_tetes": ("loup", three_heads, 6.4, 1.5), "ours_glace": ("loup", ice_bear, 6.0, 1.4), "dragon_ancien": ("loup", dragon, 7.6, 2.1),
    "sanglier": ("loup", boar, 5.4, 1.3), "limon_braise": ("slime", ember, 3.4, .9), "araignee": (spider_rig, lambda: spider(True), 4.6, .7),
    "tisseuse": (spider_rig, spider, 4.6, .7), "fourmi_soldat": (ant_rig, lambda: ant(False), 4.8, .8), "reine_fourmi": (ant_rig, lambda: ant(True), 6.4, 1.2),
    "sanglier_souche": ("loup", stump_boar, 5.8, 1.5), "vieille_racine": ("loup", lambda: stump_boar(True), 7.4, 2.0), "rampe_ronce": (serpent_rig, bramble, 5.0, .9),
    "ours_miel": ("loup", honey_bear, 6.2, 1.5), "frelon_verger": (ant_rig, hornet, 4.8, .9), "reine_ambree": (ant_rig, lambda: hornet(True), 6.4, 1.2),
    "belier_cornebloc": ("loup", ram, 5.8, 1.5), "cornefoudre": ("loup", lambda: ram(True), 6.2, 1.6), "scarabee_orage": (ant_rig, storm_beetle, 4.8, .9),
    "serpent_venin": (serpent_rig, serpent, 5.0, .9), "scolopendre": (centipede_rig, centipede, 5.6, .7), "naga": (naga_rig, naga, 5.0, 1.2),
}


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    models, renders, only = args[0], args[1] if len(args) > 1 and args[1] != "-" else None, set(args[2:])
    wanted = lambda name: not only or name in only
    characters, creatures = (os.path.join(models, "Generated", d) for d in ("characters", "creatures"))

    names = [n for n in [*BIPEDS, *OTHERS] if wanted(n)]
    if names:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        armature, actions, ratio = people.import_rig(models)
        bodies = []
        for name in names:
            mesh = OTHERS[name]() if name in OTHERS else biped(name, armature)
            obj = mesh.finish(name.capitalize(), armature)
            export(os.path.join(characters, name + ".glb"), [armature, obj])
            print(f"MONSTRE : {name}.glb ({mesh.triangles} triangles)")
            obj.hide_render = True
            bodies.append((name, obj))
        if renders:
            people.attach_animations(armature, actions, ratio)
            for name, obj in bodies:
                obj.hide_render = False
                portrait_sheet(armature, renders, [(f"{name}_tete", "Idle_Calm", .3, 24, .80, 2.18), (f"{name}_face", "Idle_Calm", .3, 20, 2.85, 1.25), (f"{name}_dos", "Idle_Calm", .3, 205, 2.85, 1.25)])
                obj.hide_render = True

    for name, (rig, body, size, center) in BEASTS.items():
        if not wanted(name):
            continue
        armature = load(rig + ".glb") if isinstance(rig, str) else rig()
        if rig == "loup":
            animate(armature, name)
        mesh = body()
        obj = dress(armature, mesh, name.capitalize())
        export(os.path.join(creatures, name + ".glb"), [armature, obj], True)
        print(f"MONSTRE : {name}.glb ({mesh.triangles} triangles)")
        if renders:
            blob = "CharacterArmature|" if rig == "slime" else ""
            portrait_sheet(armature, renders, [(f"{name}_tete", blob + "Idle", .3, 38, size, center), (f"{name}_face", blob + "Walk", .3, 100, size, center), (f"{name}_dos", blob + ("Bite_Front" if blob else "Attack"), .45, 30, size, center)])


if __name__ == "__main__":
    main()
