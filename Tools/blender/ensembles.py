"""Ensembles d'armure du héros : fer, ombre, chitine, givre, maudit, dragon (données : Tools/generer_equipement.py).

Même principe que tenues.py, qui les ajoute à sa liste : une fonction par pièce. Chaque ensemble a sa matière, sa silhouette et un
grand aplat devant (plastron, dos de main, front) : la place des futures gravures runiques.
"""
import math

from mathutils import Vector

from corps import *


def ring(m, r, z, a, y=.018, long=1.13):
    return Vector((math.sin(a) * r, y - math.cos(a) * r * long, z))


def helm(m, mat, trim, opening=56, low=2.105):
    """Casque ouvert sur le visage : calotte, nuque et joues d'un seul tenant, bord ourlé."""
    a0 = math.radians(opening)
    arc = [a0 + (math.tau - 2 * a0) * i / 18 for i in range(19)]
    sides = [[ring(m, r, z - .018 * math.cos(a), a) for a in arc] for z, r in ((low, .138), (2.165, .147), (2.215, .152), (2.256, .154))]
    m.grid(sides, mat, HEAD, False)
    dome = [[ring(m, r, z, i / 24 * math.tau) for i in range(24)] for z, r in ((2.244, .150), (2.240, .162), (2.262, .163), (2.270, .154), (2.330, .147), (2.392, .114), (2.438, .058), (2.454, .010))]
    ids = m.grid(dome, lambda i, j: trim if i in (0, 1, 2) else mat, HEAD)
    m.add(ids[-1], mat)
    edge = [ring(m, .160, z, a0) for z in (2.244, 2.180, low + .004)] + [ring(m, .152, low - .018 * math.cos(a) - .002, a) for a in arc[1:-1]] + [ring(m, .160, z, -a0) for z in (low + .004, 2.180, 2.244)]
    m.strand(edge, .0095, .0095, trim, HEAD, lambda p: (p.x, p.y, 0), 5, None, lambda t: 1)


def horn(m, points, r, mat):
    m.strand(points, r, r, mat, HEAD, None, 7, None, lambda t: 1.05 - .95 * t)


def thighs(m, s, mat, trim, z0=.770, z1=1.050, half=74, lift=.018):
    """Une plaque bombée sur chaque cuisse, bordée."""
    def one():
        rows = [[leg_point(s, 14 + half * (i / 8 - 1), z, lift + e + .010 * math.cos((i / 8 - 1) * 1.5)) for i in range(17)]
                for z, e in ((z0, -.014), (z0, .004), (z0 + .022, .004), ((z0 + z1) / 2, .006), (z1 - .022, .004), (z1, .004), (z1, -.014))]
        m.grid(rows, lambda i, j: trim if i in (1, 4) or j in (0, 15) else mat, {"upperleg.l": 1}, False)
    m.mirrored(one)


def hand_plate(m, mat, trim=None):
    """Plaque sur le dos de la main."""
    c = Vector((1.030, -.004, 1.905))
    m.plate([c + Vector(p) for p in ((-.040, -.034, -.010), (.026, -.036, -.012), (.046, 0, -.006), (.026, .034, -.012), (-.040, .032, -.010))], c + Vector((-.004, 0, .014)), mat, HAND)
    if trim:
        m.gem(c + Vector((-.004, 0, .012)), .010, .010, .008, trim, HAND, 5)


def gauntlets(m, s, under, mat, trim, gem=None, spikes=None):
    def one():
        arm(m, dict(s, bras=("main", "brassard"), gants=under, ourlet_gants=trim, manches=("lin", "lin", mat), lames=trim, boucle=trim))
        hand_plate(m, mat, gem)
        for k, x in enumerate((.880, .800, .720) if spikes else ()):
            b = Vector((x, .012, 1.900))
            m.spike(b, b + Vector((-.050, .020, .060 + .012 * k)), .017, spikes, LOW)
    m.mirrored(one)


def plated_boots(m, s, mat, trim, tige=.50, spikes=None, **change):
    def one():
        leg(m, dict(s, jambe=("pied",), bottes=(mat, trim), tige=tige, ample=.007, boucle=trim, jambieres=mat, lames=trim, **change))
        for z in (tige + .055, tige - .06) if spikes else ():
            b = leg_point(s, 8, z, .030)
            m.spike(b, b + Vector((.004, -.050, .040)), .016, spikes, {"lowerleg.l": 1})
    m.mirrored(one)


def sleeves(m, s, mat):
    m.mirrored(lambda: arm(m, dict(s, bras=("manches",), manches=(mat, mat, None))))


def shoulders(m, s, mat, rim, rivet, tips=None, size=1.0):
    m.mirrored(lambda: pauldron(m, dict(s, epaulieres=(mat, rim), rivet=rivet, pointes=tips), arm_size(s) * size))


def pants(m, body, s, cloth, mat, trim, plated=True):
    shell(m, body, 1.055, 1.205, cloth, .003, .3)
    m.mirrored(lambda: leg(m, dict(s, jambe=("pantalon",), pantalon=cloth, genouilleres=mat, lames=trim)))
    if plated:
        thighs(m, s, mat, trim)


def segments(m, body, zs, high, mat, edge, under, lift=.030):
    """Anneaux de carapace : chaque bande dépasse et recouvre la suivante, d'un seul maillage."""
    rows, mats = [], []
    for z in zs:
        for dz, out, paint in ((0, .010, edge), (.004, lift + .010, edge), (.020, lift + .008, mat), (high - .006, lift - .012, under), (high, .010, under)):
            rows.append([body.at(t, z + dz + .012 * math.cos(math.radians(t)) ** 2, out, .6) for t in BODY_TURNS])
            mats.append(paint)
    m.grid(rows, lambda i, j: mats[i], lambda p: body.weight(p.z))


def scales(m, body, rows, mat, edge, lift=.016):
    """Écailles en tuiles : une pointe vers le bas, une arête claire."""
    for k, (z, count, half) in enumerate(rows):
        for i in range(count):
            turn = half * ((i + .5 * (k % 2)) / (count - 1) * 2 - 1)
            w = half / (count - 1) * 1.06
            at = lambda dt, dz, e: body.at(turn + dt * w, z + dz, lift + e, .7)
            m.solid([at(-1, .062, 0), at(1, .062, 0), at(.92, .012, .010), at(0, -.026, .016), at(-.92, .012, .010), at(0, .050, .018)], [(0, 5, 1), (1, 5, 2), (2, 5, 3), (3, 5, 4), (4, 5, 0)], mat, lambda p: body.weight(p.z))
            m.solid([at(.92, .012, .010), at(0, -.026, .016), at(-.92, .012, .010), at(-.92, .004, .004), at(0, -.036, .010), at(.92, .004, .004)], [(0, 1, 4, 5), (1, 2, 3, 4)], edge, lambda p: body.weight(p.z))


# ------------------------------------------------------------------ fer

def iron_helm(m, body, s):
    helm(m, "acier", "acier_sombre")
    m.strand([ring(m, .160, 2.262, 0), (0, -.152, 2.330), (0, -.112, 2.400), (0, .018, 2.470), (0, .148, 2.396), (0, .188, 2.262)], .012, .012, "or", HEAD, None, 5, None, lambda t: 1)
    for i in range(12):
        a = (i + .5) / 12 * math.tau
        m.ball(ring(m, .164, 2.251, a), (.0075, .0075, .0075), "or", HEAD, 6, 3)


# ------------------------------------------------------------------ ombre

def shadow_hood(m, body, s):
    hood_up(m, "violet_sombre", True, 1.0, True)
    m.gem((0, -.176, 2.330), .012, .009, .020, "mana_violet", HEAD, 5)


def shadow_pants(m, body, s):
    pants(m, body, s, "nuit", "violet_sombre", "prune", False)
    def straps():
        for z in (.930, .985):
            m.strand([leg_point(s, t, z - .012 * math.sin(math.radians(t)), .012) for t in range(0, 361, 30)], .011, .005, "cuir_sombre", {"upperleg.l": 1}, lambda p: (p.x - .105, p.y, 0), 4, None, lambda t: 1)
    m.mirrored(straps)


# ------------------------------------------------------------------ chitine

def chitin_helm(m, body, s):
    helm(m, "chitine", "chitine_dorees")
    for i, z in enumerate((2.300, 2.350, 2.398)):  # segments de la calotte
        r = (.158, .144, .112)[i]
        m.strand([ring(m, r, z, k / 20 * math.tau) for k in range(21)], .010, .006, "chitine_claire", HEAD, lambda p: (p.x, p.y, .3), 4, None, lambda t: 1)
    for x in (-1, 1):
        horn(m, [(x * .060, -.130, 2.350), (x * .110, -.190, 2.450), (x * .175, -.170, 2.530), (x * .250, -.090, 2.545)], .012, "chitine_dorees")
        horn(m, [(x * .150, -.060, 2.170), (x * .158, -.130, 2.130), (x * .120, -.185, 2.095)], .022, "chitine_noire")


def chitin_vest(m, body, s):
    sleeves(m, s, "chitine_noire")
    shell(m, body, 1.18, 1.925, "chitine_noire", .009, .55)
    segments(m, body, (1.300, 1.405, 1.510, 1.615, 1.720), .118, "chitine", "chitine_dorees", "chitine_claire")
    shoulders(m, s, "chitine", "chitine_dorees", "chitine_claire", "chitine_dorees", 1.06)
    tassets(m, body, 1.00, .075, "chitine", "chitine_dorees", 7, .026)


# ------------------------------------------------------------------ givre

def frost_helm(m, body, s):
    m.strand([ring(m, .154, 2.250 - .010 * math.cos(a), a) for a in [i / 24 * math.tau for i in range(25)]], .020, .010, "acier", HEAD, lambda p: (p.x, p.y, 0), 5, None, lambda t: 1)
    for i in range(13):
        a = math.radians(-138 + i * 23)
        tall = .075 + .115 * math.cos(a / 2) ** 2 * (1 if i % 2 == 0 else .55)
        b = ring(m, .154, 2.250, a)
        m.spike(b, b + Vector((math.sin(a) * .024, -math.cos(a) * .024, tall)), .024, "glace", HEAD, 5)
    m.gem(ring(m, .166, 2.246, 0), .018, .012, .026, "eclair", HEAD, 5)


def frost_plate(m, body, s):
    sleeves(m, s, "marine")
    shell(m, body, 1.18, 1.90, "marine", .002, .6)
    breastplate(m, body, "acier", "givre", 1.38, 1.84)
    m.gem(body.at(0, 1.690, .052, .75), .030, .020, .052, "eclair", CHEST, 6)
    shoulders(m, s, "acier", "givre", "toison_blanche", "glace", 1.04)
    tassets(m, body, .94, .085, "marine", "acier", 7, .026, .5)
    fur_collar(m, "toison_ombre", "toison_blanche", .235)


# ------------------------------------------------------------------ maudit

def cracks(m, body, lines, lift=.044):
    """Fêlures d'où sort une lueur."""
    for line in lines:
        m.strand([body.at(t, z, lift, .75) for t, z in line], .0055, .0040, "poison", lambda p: body.weight(p.z), lambda p: (p.x, p.y, 0), 4, None, lambda t: 1.1 - .7 * t)


def cursed_helm(m, body, s):
    helm(m, "acier_noir", "acier_sombre", 50)
    for x in (-1, 1):
        horn(m, [(x * .130, -.010, 2.340), (x * .215, -.030, 2.380), (x * .262, -.050, 2.470), (x * .228, -.075, 2.575)], .036, "os_sombre")
        m.strand([(x * .030, -.158, 2.300), (x * .052, -.140, 2.350), (x * .036, -.112, 2.394)], .0055, .004, "poison", HEAD, lambda p: (0, -1, .5), 4, None, lambda t: 1.1 - .7 * t)
    m.spike((0, -.166, 2.262), (0, -.186, 2.400), .022, "acier_sombre", HEAD, 5)


def cursed_vest(m, body, s):
    sleeves(m, s, "anthracite")
    shell(m, body, 1.18, 1.915, "anthracite", .004, .6)
    breastplate(m, body, "acier_noir", "acier_sombre", 1.37, 1.85)
    cracks(m, body, (((-6, 1.760), (-20, 1.700), (-14, 1.640), (-32, 1.580)), ((10, 1.700), (22, 1.630), (12, 1.560), (26, 1.480)), ((-14, 1.640), (0, 1.600), (4, 1.530))))
    shoulders(m, s, "acier_noir", "acier_sombre", "os_sombre", "os_sombre", 1.12)
    tassets(m, body, .90, .095, "acier_noir", "acier_sombre", 7, .026, .5)
    cloak(m, "bordeaux", .62, None, width=.25, folds=6, clasp="acier_sombre", jag=.17, room=.06)


# ------------------------------------------------------------------ dragon

def dragon_helm(m, body, s):
    helm(m, "dragon", "or", 54)
    for x in (-1, 1):
        horn(m, [(x * .095, -.050, 2.390), (x * .150, .060, 2.470), (x * .190, .190, 2.500), (x * .195, .300, 2.580)], .034, "corne")
        horn(m, [(x * .150, .010, 2.180), (x * .195, .090, 2.175), (x * .220, .165, 2.215)], .022, "corne")
        for k in range(3):  # dents au bord du front
            a = x * math.radians(12 + k * 15)
            b = ring(m, .160, 2.240, a)
            m.spike(b, b + Vector((math.sin(a) * .004, -.004, -.034 - .006 * (k == 1))), .010, "croc", HEAD)
    for k, (y, z) in enumerate(((-.120, 2.396), (-.050, 2.446), (.030, 2.464), (.105, 2.436), (.160, 2.370))):
        m.spike((0, y, z - .010), (0, y + .040, z + .070 - .006 * k), .020, "or", HEAD)


def dragon_vest(m, body, s):
    sleeves(m, s, "cuir_sombre")
    shell(m, body, 1.18, 1.915, "dragon", .004, .6)
    scales(m, body, [(1.300 + .082 * k, 11, 165) for k in range(3)], "dragon_clair", "dragon")
    breastplate(m, body, "dragon", "or", 1.520, 1.860)
    m.gem(body.at(0, 1.700, .054, .75), .036, .022, .044, "braise", CHEST, 6)
    shoulders(m, s, "dragon", "or", "or", "corne", 1.14)
    tassets(m, body, .92, .092, "dragon", "or", 9, .028)
    cloak(m, "membrane", .50, "dragon_clair", width=.25, folds=5, clasp="or", jag=.13, room=.075)


def headwear(build):
    def make(m, body, s):
        start = len(m.verts)
        build(m, body, s)
        place_head(m, s, start)
    return make


SETS = {
    "iron_helm": headwear(iron_helm), "shadow_hood": headwear(shadow_hood), "chitin_helm": headwear(chitin_helm), "frost_helm": headwear(frost_helm), "cursed_helm": headwear(cursed_helm), "dragon_helm": headwear(dragon_helm),
    "chitin_plate_vest": chitin_vest, "frost_plate": frost_plate, "cursed_plate_vest": cursed_vest, "dragon_plate": dragon_vest,
    "iron_gauntlets": lambda m, body, s: gauntlets(m, s, "cuir_sombre", "acier", "acier_sombre", "or"),
    "shadow_gloves": lambda m, body, s: gauntlets(m, s, "nuit", "violet_sombre", "prune", "mana_violet"),
    "chitin_gloves": lambda m, body, s: gauntlets(m, s, "chitine_noire", "chitine", "chitine_dorees", None, "chitine_dorees"),
    "frost_gauntlets": lambda m, body, s: gauntlets(m, s, "marine", "acier", "givre", "eclair", "glace"),
    "cursed_gauntlets": lambda m, body, s: gauntlets(m, s, "anthracite", "acier_noir", "acier_sombre", "poison", "os_sombre"),
    "dragon_gauntlets": lambda m, body, s: gauntlets(m, s, "cuir_sombre", "dragon", "or", "braise", "corne"),
    "iron_greaves": lambda m, body, s: pants(m, body, s, "cuir_sombre", "acier", "acier_sombre"),
    "shadow_pants": shadow_pants,
    "chitin_greaves": lambda m, body, s: pants(m, body, s, "chitine_noire", "chitine", "chitine_dorees"),
    "frost_greaves": lambda m, body, s: pants(m, body, s, "marine", "acier", "givre"),
    "cursed_greaves": lambda m, body, s: pants(m, body, s, "anthracite", "acier_noir", "acier_sombre"),
    "dragon_greaves": lambda m, body, s: pants(m, body, s, "cuir_sombre", "dragon", "or"),
    "iron_boots": lambda m, body, s: plated_boots(m, s, "acier", "acier_sombre"),
    "shadow_boots": lambda m, body, s: both(m, s),
    "chitin_boots": lambda m, body, s: plated_boots(m, s, "chitine", "chitine_dorees", spikes="chitine_dorees"),
    "frost_boots": lambda m, body, s: plated_boots(m, s, "acier", "givre", .48, "glace"),
    "cursed_boots": lambda m, body, s: plated_boots(m, s, "acier_noir", "acier_sombre", .52, "os_sombre"),
    "dragon_boots": lambda m, body, s: plated_boots(m, s, "dragon", "or", .52, "corne"),
}


def both(m, s):
    """Bottes d'ombre : souples, hautes, sans une boucle qui tinte."""
    m.mirrored(lambda: leg(m, dict(s, jambe=("pied",), bottes=("nuit", "violet_sombre"), tige=.62, ample=.007, boucle="prune")))
