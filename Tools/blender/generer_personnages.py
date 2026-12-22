"""Héros, aventuriers et habitants : modèles low poly aux proportions réalistes, riggés.

Usage : blender -b -P generer_personnages.py -- <Assets/Models> [dossier de rendus de contrôle]

Le squelette est celui des animations KayKit (mêmes noms d'os, mêmes orientations au repos),
avec d'autres longueurs : jambes et bras adultes au lieu de proportions « jouet ». Les
animations, faites surtout de rotations, restent donc valables ; seuls les déplacements du
bassin sont agrandis dans le rapport des jambes. Résultat : une seule bibliothèque
d'animations (personnages_animations.glb), commune à tous les humains.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
from mathutils import Matrix, Quaternion, Vector

from atelier import Mesh, export, render_sheet

# Animations KayKit (CC0), hors des assets du jeu : elles ne servent qu'à fabriquer la bibliothèque.
SOURCES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "animations")
ANIMATION_FILES = ["General", "MovementBasic", "CombatMelee", "CombatRanged"]

# Têtes des os, côté gauche (le droit est en miroir). Hauteur totale : environ 2,35 unités ;
# l'échelle finale est donnée par UnitVisualResource.Scale (0,75 → 1,76 m).
JOINTS = {
    "hips": (0, 0, 1.112), "spine": (0, 0, 1.30), "chest": (0, 0, 1.60), "head": (0, 0, 1.99),
    "upperarm.l": (0.225, 0, 1.86), "lowerarm.l": (0.605, 0.022, 1.86), "wrist.l": (0.945, 0.004, 1.86),
    "hand.l": (0.985, 0.004, 1.86), "handslot.l": (1.045, 0.004, 1.825),
    "upperleg.l": (0.105, 0, 1.225), "lowerleg.l": (0.105, -0.020, 0.665), "foot.l": (0.105, 0.055, 0.145),
    "toes.l": (0.105, -0.060, 0.026),
}

HIPS, SPINE, CHEST, HEAD = {"hips": 1}, {"spine": 1}, {"chest": 1}, {"head": 1}


def skirt_weight(share):
    """Pan de vêtement : suit le bassin, et la cuisse du côté où se trouve le sommet."""
    def weight(p):
        left = min(max(0.5 + p.x / 0.16, 0), 1)
        return {"hips": 1 - share, "upperleg.l": share * left, "upperleg.r": share * (1 - left)}
    return weight


def torso(m, s):
    g, f, mat = s.get("carrure", 1), s.get("femme", False), s["torse"]
    if f:
        rings = [(1.20, .158, .118, 0, .004, HIPS), (1.31, .128, .096, 0, 0, {"hips": .5, "spine": .5}), (1.42, .124, .094, 0, 0, SPINE),
                 (1.56, .150, .118, 0, -.008, {"spine": .5, "chest": .5}), (1.68, .172, .148, 0, -.020, CHEST), (1.80, .180, .112, 0, .002, CHEST),
                 (1.88, .160, .088, 0, .010, CHEST), (1.93, .085, .066, 0, .012, CHEST)]
    else:
        rings = [(1.20, .165, .118, 0, 0, HIPS), (1.31, .150, .106, 0, 0, {"hips": .5, "spine": .5}), (1.44, .152, .110, 0, 0, SPINE),
                 (1.58, .185, .130, 0, 0, {"spine": .5, "chest": .5}), (1.72, .214, .144, 0, 0, CHEST), (1.85, .205, .118, 0, .008, CHEST),
                 (1.92, .140, .086, 0, .012, CHEST), (1.955, .080, .068, 0, .012, CHEST)]
    belly = s.get("ventre", 0)
    out = []
    for z, rx, ry, dx, dy, w in rings:
        k = belly * max(0, 1 - abs(z - 1.36) / 0.32)
        out.append((z, rx * g + k * .5, ry * (1 + (g - 1) * .6) + k, dx, dy - k * .45, w))
    m.loft(out, mat, square=.86)
    m.loft([(1.89, .060 * g, .060, 0, .012, CHEST), (1.98, .052 * g, .055, 0, .008, {"chest": .5, "head": .5}), (2.075, .052 * g, .058, 0, .008, HEAD)],
           s["peau"], sides=6)
    hip = 1.06 if f else 1.0
    m.loft([(1.05, .095, .085, 0, 0, HIPS), (1.13, .168 * hip * g, .122, 0, 0, HIPS), (1.26, .150 * g, .112, 0, 0, HIPS)], s["pantalon"], square=.86)
    k = belly
    if s.get("ceinture"):
        m.loft([(1.225, .176 * g + k * .35, .130 + k * .6, 0, -k * .25, HIPS), (1.285, .160 * g + k * .45, .120 + k * .8, 0, -k * .35, HIPS)], s["ceinture"], square=.86)
        y = -.128 - k * .85
        m.box((-.030, y - .014, 1.232), (.030, y + .012, 1.282), s.get("boucle", "or"), HIPS)
    if s.get("jupe"):  # (bas, évasement, matière, ourlet lumineux ou coloré)
        z, flare, mat, hem = s["jupe"]
        share = .75 if z < .9 else .5
        steps = [(1.24, .168 * g + k * .4, .122 + k * .7)]
        for t in ((.34, .67, .94, 1) if z < .9 else (.6, .9, 1)):
            steps.append((1.24 + (z - 1.24) * t, (.168 + flare * t) * g + k * .4 * (1 - t), .122 + flare * t * .95 + k * .7 * (1 - t)))
        rings = [(zz, a, b, 0, 0, skirt_weight(share * min(1, (1.24 - zz) / .3))) for zz, a, b in reversed(steps)]
        rings[1] = (*rings[1][:6], hem)
        m.loft([(*r[:6], hem if i == 1 else mat) for i, r in enumerate(rings)], mat, square=.9, caps=(False, False), sides=10)


def arm(m, s):
    z, g = 1.86, s.get("carrure", 1)
    a = (1 + (g - 1) * 1.1) * (.86 if s.get("femme") else 1)
    up, low, hand = {"upperarm.l": 1}, {"lowerarm.l": 1}, {"hand.l": 1}
    sleeve, fore, cuff = s["manches"]
    inset = -.022 if s.get("femme") else .012 * (g - 1) * 10
    m.loft([(.150, .058 * a, .058 * a, 0, z - .014, {"chest": .7, "upperarm.l": .3}), (.225 + inset, .078 * a, .080 * a, 0, z - .004, {"chest": .25, "upperarm.l": .75}),
            (.330, .066 * a, .068 * a, .006, z, up), (.440, .060 * a, .060 * a, .012, z, up)], sleeve, axis="x", sides=6)
    m.loft([(.425, .052 * a, .054 * a, .012, z, up), (.545, .046 * a, .047 * a, .018, z, up), (.605, .045 * a, .044 * a, .022, z, {"upperarm.l": .5, "lowerarm.l": .5}),
            (.670, .051 * a, .048 * a, .018, z, low), (.800, .046 * a, .044 * a, .011, z, low), (.930, .032 * a, .030 * a, .005, z, low)], fore, axis="x", sides=6)
    if cuff:
        m.loft([(.700, .056 * a, .053 * a, .016, z, low), (.722, .059 * a, .056 * a, .015, z, low), (.900, .042 * a, .040 * a, .006, z, low), (.930, .044 * a, .042 * a, .005, z, low)],
               cuff, axis="x", sides=6)
    glove = s.get("gants", s["peau"])
    m.loft([(.915, .026, .022, .004, z, {"lowerarm.l": .5, "hand.l": .5}), (.965, .040, .024, .002, z, hand), (1.040, .045, .025, 0, z, hand), (1.082, .042, .022, 0, z - .006, hand)],
           glove, axis="x", sides=6, square=.7)
    m.loft([(1.785, .016, .036, 1.050, 0, hand), (1.800, .021, .041, 1.062, 0, hand), (1.850, .022, .042, 1.072, 0, hand)], glove, sides=4)
    m.loft([(1.795, .013, .013, 1.022, -.046, hand), (1.830, .016, .015, 1.005, -.046, hand), (1.862, .017, .016, .985, -.030, hand)], glove, sides=4)
    if s.get("epaulieres"):
        mat, rim = s["epaulieres"]
        w = {"chest": .35, "upperarm.l": .65}
        m.loft([(.165, .092 * a, .075, 0, z + .020, w), (.225, .108 * a, .090, 0, z + .018, w), (.300, .098 * a, .078, 0, z + .012, w)], mat, axis="x", sides=6)
        m.loft([(.300, .102 * a, .082, 0, z + .012, w), (.318, .100 * a, .080, 0, z + .010, w)], rim, axis="x", sides=6)


def leg(m, s):
    x, g = .105, 1 + (s.get("carrure", 1) - 1) * .7
    up, low, foot, toes = {"upperleg.l": 1}, {"lowerleg.l": 1}, {"foot.l": 1}, {"toes.l": 1}
    knee = {"upperleg.l": .5, "lowerleg.l": .5}
    m.loft([(1.240, .066 * g, .092 * g, x - .015, 0, {"hips": .6, "upperleg.l": .4}), (1.120, .090 * g, .108 * g, x, 0, {"hips": .15, "upperleg.l": .85}),
            (.930, .080 * g, .092 * g, x, -.006, up), (.740, .060 * g, .068 * g, x, -.018, up), (.665, .058 * g, .066 * g, x, -.022, knee),
            (.590, .056 * g, .063 * g, x, -.008, low), (.420, .050 * g, .057 * g, x, .024, low), (.200, .034 * g, .040 * g, x, .046, low)], s["pantalon"], sides=6)
    boot, rim = s["bottes"]
    top = s.get("tige", .50)
    mid = (top + .15) / 2
    m.loft([(top - .055, .074 * g, .084 * g, x, .012 + (.5 - top) * .1, low), (top + .005, .078 * g, .088 * g, x, .008 + (.5 - top) * .1, low), (top + .006, .062 * g, .072 * g, x, .010, low)], rim, sides=6)
    m.loft([(top - .05, .068 * g, .078 * g, x, .020 + (.5 - top) * .1, low), (mid, .061 * g, .070 * g, x, .034, low), (.150, .047, .055, x, .050, {"lowerleg.l": .5, "foot.l": .5}), (.080, .050, .060, x, .046, foot)],
           boot, sides=6)
    m.loft([(.118, .040, .034, x, .040, foot), (.085, .050, .052, x, .052, foot), (0, .055, .070, x, .070, foot), (-.075, .062, .046, x, .046, {"foot.l": .5, "toes.l": .5}),
            (-.150, .056, .032, x, .032, toes), (-.195, .034, .018, x, .020, toes)], boot, axis="y", sides=6, square=.7)
    if s.get("genouilleres"):
        m.loft([(.600, .050, .040, x, -.055, low), (.665, .060, .050, x, -.060, low), (.735, .044, .034, x, -.055, low)], s["genouilleres"], sides=5)


def head(m, s):
    """Tête agrandie de 12 % : à la distance de la caméra de jeu, un visage exact serait illisible."""
    start, f, w, skin, hair = len(m.verts), s.get("femme", False), HEAD, s["peau"], s["cheveux"][1]
    jaw = .88 if f else 1.0
    m.loft([(2.010, .036 * jaw, .036, 0, -.058, w), (2.045, .066 * jaw, .078 * jaw, 0, -.022, w), (2.105, .083 * jaw, .098, 0, -.006, w), (2.175, .090, .108, 0, 0, w),
            (2.245, .092, .112, 0, .004, w), (2.310, .078, .095, 0, .008, w), (2.345, .042, .052, 0, .010, w)], skin, square=.9)
    m.solid([(0, -.106, 2.205), (-.016, -.098, 2.132), (.016, -.098, 2.132), (0, -.126 if f else -.133, 2.138)], [(0, 1, 3), (0, 3, 2), (1, 2, 3)], skin, w)
    if not s.get("masque"):
        m.poly([(-.024, -.1005, 2.083), (.024, -.1005, 2.083), (.016, -.0985, 2.073), (-.016, -.0985, 2.073)], s.get("levres", "bouche"), w)

    def side():
        m.solid([(.084, 0, 2.205), (.084, .026, 2.200), (.082, .002, 2.130), (.104, .024, 2.205), (.096, .012, 2.138)], [(0, 2, 4, 3), (0, 3, 1), (1, 3, 4, 2)], skin, w)
        m.poly([(.018, -.1078, 2.188), (.052, -.1058, 2.193), (.054, -.1053, 2.171), (.020, -.1073, 2.167)], "oeil", w)
        m.poly([(.026, -.1095, 2.190), (.044, -.1085, 2.192), (.044, -.1085, 2.168), (.026, -.1095, 2.167)], s["iris"], w)
        m.poly([(.016, -.1105, 2.196), (.056, -.1070, 2.202), (.056, -.1070, 2.194), (.016, -.1105, 2.187)], "nuit", w)
        brow = .5 if f else 1
        m.poly([(.014, -.1108, 2.212), (.060, -.1068, 2.219), (.061, -.1068, 2.219 - .011 * brow), (.014, -.1108, 2.212 - .011 * brow)], hair, w)
    m.mirrored(side)
    HAIR[s["cheveux"][0]](m, hair, w)
    if s.get("barbe"):
        kind = s["barbe"]
        m.solid([(-.030, -.113, 2.112), (.030, -.113, 2.112), (.058, -.088, 2.085), (-.058, -.088, 2.085), (0, -.128, 2.104)], [(0, 4, 3), (4, 1, 2), (0, 1, 4), (3, 4, 2)], hair, w)
        if kind == "longue":
            m.loft([(1.900, .018, .016, 0, -.108, w), (1.960, .050, .036, 0, -.090, w), (2.040, .078, .068, 0, -.045, w), (2.090, .090, .075, 0, -.028, w), (2.150, .094, .045, 0, .010, w)], hair, sides=8)
    if s.get("masque"):
        m.loft([(1.985, .075, .070, 0, -.020, w), (2.045, .074, .088, 0, -.026, w), (2.105, .090, .108, 0, -.010, w), (2.152, .094, .114, 0, -.004, w)], s["masque"], square=.9, caps=(False, False))
        m.spike((0, -.110, 2.150), (0, -.142, 2.135), .020, s["masque"], w)
    pivot = Vector((0, .006, 2.0))
    m.since(start, lambda p: pivot + (p - pivot) * 1.12)


def cap(m, mat, w, front=True):
    m.loft([(2.120, .074, .058, 0, .064, w), (2.200, .100, .082, 0, .048, w), (2.262, .106, .122, 0, .012, w), (2.330, .092, .112, 0, .012, w), (2.378, .050, .064, 0, .016, w)], mat)
    if front:
        for x0, x1, tip, z in ((-.095, -.045, -.085, 2.205), (-.058, 0, -.040, 2.226), (-.012, .050, .030, 2.220), (.040, .095, .082, 2.196)):
            y0, y1 = -.112 + abs(x0) * .45, -.112 + abs(x1) * .45
            m.solid([(x0, y0, 2.285), (x1, y1, 2.285), (tip, min(y0, y1) - .010, z), ((x0 + x1) / 2, -.055, 2.345)], [(0, 1, 2), (0, 3, 1), (0, 2, 3), (1, 3, 2)], mat, w)


def hair_short(m, mat, w):
    cap(m, mat, w)
    for x, y, z, dx in ((-.05, .02, 2.36, -.05), (.03, .0, 2.37, .03), (.0, .07, 2.35, .0), (-.06, .09, 2.30, -.04), (.07, .08, 2.30, .05)):
        m.spike((x, y, z - .02), (x + dx, y + .055, z + .035), .034, mat, w)


def hair_long(m, mat, w):
    cap(m, mat, w)
    m.loft([(1.700, .050, .020, 0, .150, CHEST), (1.800, .105, .034, 0, .150, CHEST), (1.930, .118, .046, 0, .128, {"chest": .6, "head": .4}), (2.060, .112, .060, 0, .090, w), (2.230, .104, .080, 0, .050, w)], mat, sides=8)
    for s in (-1, 1):
        m.solid([(s * .092, -.060, 2.280), (s * .104, .010, 2.280), (s * .100, -.050, 1.990), (s * .112, .015, 1.985), (s * .082, -.070, 2.080)],
                [(0, 1, 3, 2), (0, 2, 4), (1, 0, 4), (2, 3, 4)], mat, w)


def hair_ponytail(m, mat, w):
    cap(m, mat, w)
    m.loft([(1.830, .008, .008, 0, .215, {"head": .4, "chest": .6}), (1.960, .036, .030, 0, .200, {"head": .7, "chest": .3}), (2.130, .044, .036, 0, .178, w), (2.250, .034, .032, 0, .140, w), (2.290, .022, .022, 0, .105, w)], mat, sides=6)


def hair_bun(m, mat, w):
    cap(m, mat, w)
    m.gem((0, .150, 2.285), .062, .056, .060, mat, w, sides=7)


def hair_bald(m, mat, w):
    m.loft([(2.115, .076, .052, 0, .066, w), (2.200, .100, .076, 0, .050, w), (2.262, .101, .070, 0, .056, w)], mat)


def hair_crest(m, mat, w):
    """Crâne rasé sur les côtés, crête tressée vers l'arrière."""
    m.loft([(2.250, .088, .100, 0, .016, w), (2.335, .070, .092, 0, .012, w), (2.362, .040, .060, 0, .012, w)], mat)
    for k in range(6):
        y = -.080 + k * .042
        m.spike((0, y, 2.335 - max(0, k - 3) * .035), (0, y + .045, 2.440 - max(0, k - 2) * .050), .036, mat, w)
    m.loft([(1.900, .010, .010, 0, .165, {"head": .5, "chest": .5}), (2.000, .028, .024, 0, .160, w), (2.200, .034, .028, 0, .130, w)], mat, sides=5)


def hair_flat(m, mat, w):
    """Sous une capuche : pas de mèches dressées, elles perceraient le tissu."""
    cap(m, mat, w)


HAIR = {"plat": hair_flat, "court": hair_short, "long": hair_long, "queue": hair_ponytail, "chignon": hair_bun, "couronne": hair_bald, "crete": hair_crest}


def hood_down(m, mat):
    m.loft([(1.870, .186, .130, 0, .020, CHEST), (1.945, .170, .135, 0, .030, CHEST), (1.995, .128, .112, 0, .036, CHEST), (1.950, .088, .078, 0, .018, CHEST)], mat, caps=(False, False))
    m.solid([(-.12, .10, 1.96), (.12, .10, 1.96), (.09, .19, 1.90), (-.09, .19, 1.90), (0, .13, 1.70), (0, .19, 1.78)], [(0, 1, 2, 3), (0, 3, 5, 4), (1, 4, 5, 2), (3, 2, 5), (0, 4, 1)], mat, CHEST)


def hood_up(m, mat):
    """Capuche relevée : coque ouverte devant, pointe vers l'arrière."""
    rows, angles = [], [-138, -100, -55, 0, 55, 100, 138]
    for z, rx, ry, y in ((1.900, .180, .140, .030), (2.000, .118, .125, .022), (2.120, .132, .142, .016), (2.260, .134, .148, .020), (2.370, .110, .132, .020), (2.440, .050, .080, .040)):
        rows.append([(math.sin(math.radians(a)) * rx, y + math.cos(math.radians(a)) * ry * (1.12 if abs(a) > 120 else 1), z) for a in angles])
    m.sheet(rows, mat, [CHEST, {"chest": .4, "head": .6}, HEAD, HEAD, HEAD, HEAD])
    m.poly([rows[-1][i] for i in range(7)], mat, HEAD)
    m.spike((0, .120, 2.330), (0, .235, 2.300), .070, mat, HEAD)
    m.loft([(1.850, .200, .140, 0, .015, CHEST), (1.930, .160, .120, 0, .022, CHEST), (1.975, .105, .095, 0, .018, CHEST)], mat, caps=(False, False))


def cloak(m, mat, bottom, hem=None, width=.24):
    levels = [(1.900, .150, .110, CHEST), (1.780, .215, .165, CHEST), (1.500, width, .185, {"chest": .3, "spine": .7}),
              (1.180, width + .03, .215, {"hips": .9, "upperleg.l": .05, "upperleg.r": .05})]
    if bottom < 1.1:
        levels.append((bottom + .06, width + .07, .270, {"hips": .7, "upperleg.l": .15, "upperleg.r": .15}))
    levels.append((bottom, width + .08, .280, levels[-1][3]))
    rows = [[(math.sin(math.radians(a)) * rx, .010 + math.cos(math.radians(a)) * ry, z + (0 if i % 2 else .02) * (z < 1.2)) for i, a in enumerate((-95, -62, -30, 0, 30, 62, 95))] for z, rx, ry, _ in levels]
    m.sheet(rows[:-1], mat, [l[3] for l in levels[:-1]])
    m.sheet(rows[-2:], hem or mat, [levels[-2][3], levels[-1][3]])


def strap(m, mat, k=0):
    a, mid, b = (.150, -.118, 1.87), (.020, -.156, 1.66), (-.145, -.122, 1.34)
    for p, q, u, v in ((a, mid, CHEST, CHEST), (mid, b, CHEST, SPINE)):
        m.solid([(p[0] - .022, p[1] - .010, p[2] + .012), (p[0] + .022, p[1] - .010, p[2] - .012), (q[0] + .022, q[1] - .010, q[2] - .012), (q[0] - .022, q[1] - .010, q[2] + .012),
                 (p[0], p[1] + .03, p[2]), (q[0], q[1] + .03, q[2])], [(0, 1, 2, 3), (1, 4, 5, 2), (0, 3, 5, 4)], mat, lambda pt, u=u, v=v, z=(p[2] + q[2]) / 2: u if pt.z > z else v)


def pouch(m, x, y, mat):
    m.box((x - .045, y - .035, 1.115), (x + .045, y + .035, 1.215), mat, HIPS)
    m.box((x - .048, y - .040, 1.185), (x + .048, y + .038, 1.225), "cuir_sombre", HIPS)


# ------------------------------------------------------------------ détails propres à chacun

def extra_hero(m):
    hood_down(m, "bleu_nuit")
    strap(m, "cuir_clair")
    m.gem((0, -.150, 1.800), .020, .012, .034, "mana", CHEST)
    pouch(m, -.165, .040, "cuir_clair")


def extra_barbarian(m):
    # Col de fourrure et peintures de guerre lumineuses sur le torse nu.
    m.loft([(1.815, .275, .165, 0, .015, CHEST), (1.900, .250, .160, 0, .025, CHEST), (1.965, .150, .115, 0, .025, CHEST), (1.930, .090, .080, 0, .015, CHEST)], "fourrure", caps=(False, False), sides=10)
    for i in range(14):
        a = i / 14 * math.tau
        m.spike((math.cos(a) * .235, .018 + math.sin(a) * .140, 1.865), (math.cos(a) * .315, .015 + math.sin(a) * .200, 1.790), .052, "fourrure" if i % 2 else "fourrure_claire", CHEST)
    for x in (-1, 1):
        m.poly([(x * .050, -.166, 1.770), (x * .075, -.166, 1.770), (x * .150, -.140, 1.600), (x * .130, -.146, 1.600)], "mana", CHEST)
        m.poly([(x * .040, -.158, 1.600), (x * .058, -.158, 1.600), (x * .100, -.132, 1.480), (x * .085, -.136, 1.480)], "mana", SPINE)
    m.box((-.080, -.175, .93), (.080, -.150, 1.23), "cuir", skirt_weight(.3))


def extra_mage(m):
    m.loft([(1.860, .190, .125, 0, .012, CHEST), (1.930, .165, .125, 0, .030, CHEST), (2.040, .150, .125, 0, .045, CHEST), (2.045, .140, .115, 0, .045, CHEST), (1.930, .080, .070, 0, .015, CHEST)], "marine", caps=(False, False))
    m.poly([(-.016, -.140, 1.900), (.016, -.140, 1.900), (.022, -.182, 1.680), (-.022, -.182, 1.680)], "mana", CHEST)
    m.poly([(-.020, -.150, 1.200), (.020, -.150, 1.200), (.030, -.330, .330), (-.030, -.330, .330)], "mana", skirt_weight(.7))
    m.gem((0, -.100, 2.300), .014, .010, .024, "mana", HEAD)


def extra_ranger(m):
    hood_up(m, "vert_sombre")
    cloak(m, "vert_sombre", .62, "cuir_sombre")
    strap(m, "cuir_clair")
    m.loft([(1.42, .048, .048, -.02, .215, SPINE), (1.90, .060, .060, -.10, .215, CHEST)], "cuir", sides=6)
    for dx, dy in ((-.02, .01), (.02, -.01), (0, .03), (-.03, -.02)):
        m.box((-.104 + dx, .211 + dy, 1.88), (-.096 + dx, .219 + dy, 2.05), "bois_clair", CHEST)
        m.box((-.115 + dx, .213 + dy, 1.99), (-.085 + dx, .217 + dy, 2.05), "mana", CHEST)


def extra_rogue(m):
    m.loft([(1.880, .125, .105, 0, .012, CHEST), (1.950, .118, .104, 0, .010, CHEST), (2.010, .092, .086, 0, .006, CHEST), (1.960, .070, .066, 0, .010, CHEST)], "bordeaux", caps=(False, False))
    m.sheet([[(-.10, .110, 1.95), (0, .118, 1.95)], [(-.13, .150, 1.72), (-.02, .160, 1.72)], [(-.17, .170, 1.46), (-.06, .185, 1.42)]], "bordeaux", [CHEST, CHEST, SPINE])
    strap(m, "cuir_sombre")
    for z in (1.78, 1.70, 1.62):
        m.spike((.02 + (z - 1.66) * .95, -.175, z), (.02 + (z - 1.66) * .95, -.170, z - .075), .012, "acier", CHEST)


def extra_shadow(m):
    hood_up(m, "anthracite")
    cloak(m, "anthracite", .86, "violet_sombre", width=.22)
    for x in (-1, 1):
        m.poly([(x * .060, -.162, 1.780), (x * .074, -.160, 1.780), (x * .110, -.140, 1.560), (x * .098, -.144, 1.560)], "mana_violet", CHEST)


def extra_guildmistress(m):
    m.loft([(1.880, .120, .095, 0, .012, CHEST), (1.985, .092, .084, 0, .012, CHEST)], "marine", caps=(False, False))
    for x in (-1, 1):
        m.poly([(x * .010, -.128, 1.900), (x * .070, -.118, 1.900), (x * .030, -.182, 1.660), (x * .006, -.184, 1.560)], "lin", CHEST)
    for z in (1.50, 1.42, 1.34):
        m.gem((.035, -.112, z), .012, .008, .012, "or", SPINE, sides=4)
    m.gem((-.105, -.150, 1.760), .024, .012, .030, "mana", CHEST, sides=6)  # insigne de la guilde


def extra_innkeeper(m):
    # Tablier et fichu.
    m.sheet([[(-.115, -.150, 1.75), (0, -.200, 1.75), (.115, -.150, 1.75)], [(-.135, -.140, 1.50), (0, -.190, 1.50), (.135, -.140, 1.50)], [(-.15, -.165, 1.27), (0, -.225, 1.27), (.15, -.165, 1.27)]], "tablier", [CHEST, SPINE, HIPS])
    m.sheet([[(-.15, -.165, 1.27), (0, -.225, 1.27), (.15, -.165, 1.27)], [(-.19, -.235, .92), (0, -.292, .92), (.19, -.235, .92)], [(-.22, -.285, .60), (0, -.345, .60), (.22, -.285, .60)]], "tablier", [HIPS, skirt_weight(.45), skirt_weight(.72)])
    m.loft([(2.330, .124, .134, 0, .010, HEAD), (2.400, .112, .124, 0, .014, HEAD), (2.455, .060, .070, 0, .020, HEAD)], "bordeaux")


def extra_merchant(m):
    # Béret, gilet brodé, sacoche.
    m.loft([(2.335, .118, .130, 0, .010, HEAD), (2.380, .165, .175, .020, .020, HEAD), (2.425, .130, .140, .030, .025, HEAD), (2.440, .040, .050, .030, .025, HEAD)], "violet_sombre")
    m.gem((-.085, -.115, 2.375), .018, .012, .024, "or", HEAD)
    m.loft([(1.880, .150, .110, 0, .010, CHEST), (1.940, .118, .100, 0, .014, CHEST), (1.985, .085, .080, 0, .012, CHEST)], "fourrure_claire", caps=(False, False))
    pouch(m, .215, .020, "cuir_clair")
    pouch(m, -.215, .020, "cuir_clair")


CHARACTERS = {
    "heros": dict(peau="peau", torse="tunique", manches=("tunique", "lin", "cuir"), pantalon="bleu_nuit", bottes=("cuir_sombre", "cuir"), ceinture="cuir_clair",
                  jupe=(1.02, .05, "tunique", "cuir_sombre"), cheveux=("court", "cheveux_bruns"), iris="mana", extra=extra_hero),
    "barbare": dict(peau="peau_halee", carrure=1.24, torse="peau_halee", manches=("peau_halee", "peau_halee", "cuir"), pantalon="cuir", bottes=("fourrure", "fourrure_claire"), ceinture="cuir_sombre",
                    boucle="acier", jupe=(.96, .06, "fourrure", "fourrure_claire"), cheveux=("crete", "cheveux_roux"), barbe="longue", iris="mana", extra=extra_barbarian),
    "mage": dict(peau="peau_claire", femme=True, torse="bleu_nuit", manches=("bleu_nuit", "marine", "marine"), pantalon="nuit", bottes=("cuir_sombre", "marine"), ceinture="or",
                 jupe=(.20, .21, "bleu_nuit", "mana"), cheveux=("long", "cheveux_argent"), iris="mana", extra=extra_mage),
    "rodeur": dict(peau="peau", torse="cuir", manches=("vert_sombre", "vert_sombre", "cuir_clair"), pantalon="cuir_sombre", bottes=("cuir", "cuir_clair"), tige=.62, ceinture="cuir_clair", gants="cuir_sombre",
                   jupe=(.98, .05, "vert_sombre", "cuir_sombre"), cheveux=("plat", "cheveux_bruns"), barbe="courte", iris="mana", extra=extra_ranger),
    "voleuse": dict(peau="peau", femme=True, torse="violet_sombre", manches=("peau", "peau", "cuir_sombre"), pantalon="anthracite", bottes=("cuir_sombre", "bordeaux"), tige=.60, ceinture="cuir", boucle="acier", gants="cuir_sombre",
                    jupe=(1.06, .04, "violet_sombre", "bordeaux"), cheveux=("queue", "cheveux_roux"), iris="mana", genouilleres="cuir_sombre", extra=extra_rogue),
    "ombre": dict(peau="peau_claire", femme=True, torse="anthracite", manches=("anthracite", "nuit", "cuir_sombre"), pantalon="nuit", bottes=("cuir_sombre", "anthracite"), tige=.58, ceinture="violet_sombre", boucle="acier", gants="nuit",
                  jupe=(1.04, .04, "anthracite", "violet_sombre"), cheveux=("plat", "cheveux_noirs"), iris="mana_violet", masque="violet_sombre", epaulieres=("acier_sombre", "violet_sombre"), extra=extra_shadow),
    "maitresse_guilde": dict(peau="peau_claire", femme=True, torse="marine", manches=("marine", "marine", "or"), pantalon="nuit", bottes=("cuir_sombre", "or"), tige=.60, ceinture="cuir_sombre",
                             jupe=(.56, .11, "marine", "or"), cheveux=("chignon", "cheveux_blonds"), iris="mana", extra=extra_guildmistress),
    "aubergiste": dict(peau="peau_claire", femme=True, carrure=1.14, ventre=.035, torse="lin", manches=("lin", "peau_claire", None), pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.36,
                       jupe=(.24, .17, "bordeaux", "cuir_sombre"), cheveux=("chignon", "cheveux_bruns"), iris="nuit", extra=extra_innkeeper),
    "marchand": dict(peau="peau", carrure=1.10, ventre=.085, torse="ocre", manches=("lin", "lin", "ocre"), pantalon="cuir_sombre", bottes=("cuir", "cuir_clair"), tige=.44, ceinture="cuir",
                     jupe=(.92, .06, "ocre", "or"), cheveux=("couronne", "cheveux_gris"), barbe="courte", iris="nuit", extra=extra_merchant),
}


def joint(name):
    if name.endswith(".r"):
        x, y, z = JOINTS[name[:-2] + ".l"]
        return Vector((-x, y, z))
    return Vector(JOINTS[name])


def import_rig(models):
    """Squelette et animations KayKit ; une seule armature conservée, aux longueurs adultes."""
    armature, seen, actions = None, set(), []
    for name in ANIMATION_FILES:
        before, known = set(bpy.data.objects), set(bpy.data.actions)
        bpy.ops.import_scene.gltf(filepath=os.path.join(SOURCES, f"Rig_Medium_{name}.glb"))
        for action in [a for a in bpy.data.actions if a not in known]:
            clip = action.name.split(".")[0]
            if clip not in seen:
                seen.add(clip)
                actions.append((clip, action))
        for obj in [o for o in bpy.data.objects if o not in before]:
            if obj.type == "ARMATURE" and armature is None:
                armature = obj
            else:
                bpy.data.objects.remove(obj)
    armature.name = "Rig_Medium"
    armature.animation_data_clear()
    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode="EDIT")
    bones = armature.data.edit_bones
    leg_length = lambda: bones["upperleg.l"].head.z - bones["foot.l"].head.z
    before = leg_length()
    for bone in bones:
        bone.use_connect = False
    for bone in bones:
        if bone.name != "root":
            direction = bone.tail - bone.head  # direction conservée : même orientation au repos
            bone.head = joint(bone.name)
            bone.tail = bone.head + direction
    ratio = leg_length() / before
    bpy.ops.object.mode_set(mode="OBJECT")
    for bone in armature.pose.bones:
        bone.custom_shape = None
    return armature, actions, ratio


# Repos et marche : gestes conçus pour des corps trapus, dont les bras contournent un gros ventre.
RELAXED = {"Idle_A": 20, "Idle_B": 20, "Walking_A": 18, "Walking_B": 20, "Walking_C": 20}


def lower_arms(armature, curves, degrees):
    """Rapproche les bras du corps : rotation constante ajoutée aux deux épaules, image par image."""
    for bone, sign in (("upperarm.l", 1), ("upperarm.r", -1)):
        path = f'pose.bones["{bone}"].rotation_quaternion'
        parts = sorted((c for c in curves if c.data_path == path), key=lambda c: c.array_index)
        rest = armature.data.bones[bone].matrix_local.to_3x3()
        turn = (rest.inverted() @ Matrix.Rotation(math.radians(degrees * sign), 3, "Y") @ rest).to_quaternion()
        for keys in zip(*(c.keyframe_points for c in parts)):
            value = turn @ Quaternion([k.co.y for k in keys])
            for k, v in zip(keys, value):
                shift = v - k.co.y
                k.co.y = v
                k.handle_left.y += shift
                k.handle_right.y += shift


LIE = -13


def lay_flat(armature, curves, degrees):
    """Couche le corps à plat à la fin d'une chute.

    Les jambes, plus longues que celles d'origine, s'enfonceraient dans le sol. On bascule donc le
    bassin, d'autant plus qu'il approche du sol : le début de l'animation reste intact.
    """
    height = next(c for c in curves if c.data_path == 'pose.bones["hips"].location' and c.array_index == 1)
    first, last = height.keyframe_points[0].co.y, height.keyframe_points[-1].co.y
    parts = sorted((c for c in curves if c.data_path == 'pose.bones["hips"].rotation_quaternion'), key=lambda c: c.array_index)
    rest = armature.data.bones["hips"].matrix_local.to_3x3()
    for keys in zip(*(c.keyframe_points for c in parts)):
        fall = 1 if abs(first - last) < .01 else min(1, max(0, (first - height.evaluate(keys[0].co.x)) / (first - last)))
        turn = (rest.inverted() @ Matrix.Rotation(math.radians(degrees * fall), 3, "X") @ rest).to_quaternion()
        for k, v in zip(keys, turn @ Quaternion([k.co.y for k in keys])):
            shift = v - k.co.y
            k.co.y = v
            k.handle_left.y += shift
            k.handle_right.y += shift


def attach_animations(armature, actions, ratio):
    data = armature.animation_data_create()
    for clip, action in actions:
        if clip.startswith("Death_A"):
            lay_flat(armature, [c for l in action.layers for t in l.strips for b in t.channelbags for c in b.fcurves], LIE)
        if clip in RELAXED:
            lower_arms(armature, [c for l in action.layers for t in l.strips for b in t.channelbags for c in b.fcurves], RELAXED[clip])
        for layer in action.layers:
            for strip in layer.strips:
                for curve in (c for bag in strip.channelbags for c in bag.fcurves):
                    if curve.data_path in ('pose.bones["hips"].location', 'pose.bones["root"].location'):
                        # Corps au sol : l'épaisseur du torse, elle, n'a pas grandi. On descend le bassin
                        # un peu plus que le rapport des jambes (axe local Y = verticale).
                        factor = ratio * 1.22 if clip.startswith("Death") and curve.array_index == 1 else ratio
                        for key in curve.keyframe_points:
                            key.co.y *= factor
                            key.handle_left.y *= factor
                            key.handle_right.y *= factor
        track = data.nla_tracks.new()
        track.name = clip
        track.strips.new(clip, int(action.frame_range[0]), action).action_slot = action.slots[0]
        track.mute = True


def build(name, armature):
    s, m = CHARACTERS[name], Mesh()
    torso(m, s)
    head(m, s)
    m.mirrored(lambda: arm(m, s))
    m.mirrored(lambda: leg(m, s))
    s["extra"](m)
    print(f"PERSONNAGE : {name}.glb ({m.triangles} triangles)")
    return m.finish(name.capitalize(), armature)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    models, renders = args[0], args[1] if len(args) > 1 else None
    out = os.path.join(models, "Generated", "characters")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    armature, actions, ratio = import_rig(models)
    bodies = {}
    for name in CHARACTERS:
        bodies[name] = build(name, armature)
        export(os.path.join(out, name + ".glb"), [armature, bodies[name]])
        bodies[name].hide_render = True

    # Bibliothèque d'animations. Un triangle minuscule porte le squelette : sans maillage lié,
    # Godot importerait de simples nœuds au lieu d'un Skeleton3D.
    attach_animations(armature, actions, ratio)
    if renders:
        for name, body in bodies.items():
            body.hide_render = False
            shots = [(f"{name}_1face", "Idle_A", .3, 20, 2.75), (f"{name}_2dos", "Idle_A", .3, 205, 2.75)]
            if name == "heros":
                shots += [("mort", "Death_A", 1, 90, 4.6, .4), ("arc", "Ranged_Bow_Draw", .8, 30, 2.9)]
            render_sheet(armature, renders, shots, 1.2)
            body.hide_render = True
    tiny = Mesh()
    tiny.poly([(0, 0, 0), (.001, 0, 0), (0, .001, 0)], "cuir", {"root": 1})
    export(os.path.join(out, "personnages_animations.glb"), [armature, tiny.finish("Support", armature)], True)
    print(f"PERSONNAGE : personnages_animations.glb ({len(actions)} animations)")


main()
