"""Tenue du héros : une pièce par objet de Data/Items, à l'image de son icône.

Le corps (generer_personnages.py) ne porte que sa chemise et ses chausses. Chaque pièce portée est un maillage à part,
nommé « Porte_ » + identifiant de l'objet : le jeu montre celles qu'on a sur soi, et cache ce qu'elles remplacent
(« Nu_torse », « Nu_mains », « Nu_jambes », « Nu_pieds »). Les boucles d'oreilles en ont deux : « _g » et « _d ».
"""
import math
import random

from mathutils import Vector

from corps import *
from ensembles import SETS  # noqa: E402
from corps import _radius  # noqa: F401  (réexporté pour les brassards)


class Over:
    """Le même buste, un peu plus loin : ce qui se porte par-dessus un vêtement."""

    def __init__(self, body, lift):
        self.body, self.lift = body, lift

    def __getattr__(self, name):
        return getattr(self.body, name)

    def at(self, turn, z, lift=0, relief=.8):
        return self.body.at(turn, z, lift + self.lift, relief)


def on_head(m, s, build):
    start = len(m.verts)
    build()
    place_head(m, s, start)


def both_arms(m, s, what, **change):
    m.mirrored(lambda: arm(m, dict(s, bras=what, **change)))


def both_legs(m, s, what, **change):
    m.mirrored(lambda: leg(m, dict(s, jambe=what, **change)))


def collar(m, body, mat, lift=0.0):
    m.grid([[body.at(t, z, l + lift, .6) + Vector((0, 0, -.010 * math.cos(math.radians(t)))) for t in BODY_TURNS] for z, l in ((1.905, .010), (1.930, .018), (1.948, .014), (1.940, .002))], mat, CHEST)


def studs(m, body, spots, mat, r=.0085, lift=.030):
    for turn, z in spots:
        m.ball(body.at(turn, z, lift, .8), (r, r * .8, r), mat, lambda p: body.weight(p.z), 6, 3)


# ------------------------------------------------------------------ sous les vêtements

def bare_chest(m, body, s):
    # Une chemise de lin aux pans longs, et des chausses de laine sombre : rien qui ressemble à de la peau.
    shell(m, body, 1.16, 1.935, "lin", .010, .85, None, .45)
    skirt(m, body, 1.02, .052, "lin", "lin", folds=7, slit=5, lift=.031)
    collar(m, body, "lin")
    both_arms(m, s, ("peau", "manches"), manches=("lin", s["peau"], None), manche_courte=.400)


def bare_legs(m, body, s):
    trousers(m, body, s, "ardoise", bouffant=.25)


def trousers(m, body, s, mat, **change):
    shell(m, body, 1.055, 1.205, mat, .003, .3)
    both_legs(m, s, ("pantalon",), pantalon=mat, **change)


BARE = {
    "torse": bare_chest,
    "mains": lambda m, body, s: both_arms(m, s, ("main",), gants=s["peau"]),
    "jambes": bare_legs,
    "pieds": lambda m, body, s: both_legs(m, s, ("pied",), bottes=None),
}


# ------------------------------------------------------------------ plastrons

def novice_tunic(m, body, s):
    """Gambison crème matelassé, lacé devant."""
    shell(m, body, 1.18, 1.935, "creme", .011, .8, None, .2)
    skirt(m, body, 1.02, .052, "creme", "cuir_clair", folds=7, slit=5, lift=.031)
    collar(m, body, "cuir_clair", .005)
    both_arms(m, s, ("manches",), manches=("creme", "creme", None), ourlet="cuir_clair")
    # Matelassage : des coutures en losange, devant et derrière.
    for start in range(-150, 181, 30):
        for way in (-1, 1):
            m.strand([body.at(start + way * 60 * t, 1.31 + .50 * t, .0125, .8) for t in [i / 8 for i in range(9)]], .0028, .0022, "corde", lambda p: body.weight(p.z), lambda p: (p.x, p.y, 0), 4, None, lambda t: 1)
    for z in (1.36, 1.46, 1.56, 1.66, 1.76, 1.85):
        for way in (-1, 1):
            m.strand([body.at(-way * 9, z - .028, .018, .8), body.at(0, z, .023, .8), body.at(way * 9, z + .028, .018, .8)], .0062, .0042, "cuir", lambda p: body.weight(p.z), lambda p: (0, -1, 0), 4, None, lambda t: 1)


def leather_vest(m, body, s):
    """Cuirasse de cuir noir cloutée, col de fourrure."""
    both_arms(m, s, ("manches",), manches=("anthracite", "anthracite", None))
    shell(m, body, 1.18, 1.90, "cuir_noir", .012, .8)
    breastplate(m, body, "cuir_noir", "acier_sombre", 1.38, 1.84)
    tassets(m, body, .93, .085, "cuir_noir", "acier_sombre", 7, .026, .5)
    studs(m, body, [(t, z) for z in (1.43, 1.53) for t in (-62, -36, 36, 62)], "acier")
    fur_collar(m, "loup_noir", "loup", .225)


def banded_vest(m, body, s):
    """Broigne : des bandes de fer sur du cuir, des épaules d'acier."""
    both_arms(m, s, ("manches",), manches=("cuir_sombre", "cuir_sombre", None))
    shell(m, body, 1.18, 1.305, "cuir", .011, .55)
    shell(m, body, 1.836, 1.925, "cuir", .011, .55)
    collar(m, body, "cuir", .006)
    # Un seul maillage à ressauts, cuir puis fer : deux coques l'une sur l'autre se perceraient.
    rows, mats = [], []
    for z in (1.300, 1.412, 1.524, 1.636, 1.748):
        for dz, lift, mat in ((0, .010, "acier_sombre"), (.004, .030, "acier"), (.086, .030, "acier_sombre"), (.090, .010, "cuir")):
            rows.append([body.at(t, z + dz, lift, .55) for t in BODY_TURNS])
            mats.append(mat)
        studs(m, body, [(t, z + .045) for t in (-74, -14, 14, 74)], "or", .0095, .031)
    m.grid(rows, lambda i, j: mats[i], lambda p: body.weight(p.z))
    m.mirrored(lambda: pauldron(m, dict(s, epaulieres=("acier", "acier_sombre"), rivet="or"), arm_size(s)))
    tassets(m, body, 1.00, .066, "cuir", "acier_sombre", 7, .026)


def watcher_vest(m, body, s):
    """Gilet du veilleur : matelassé violet, boutons d'or, rabats de cuir aux épaules, une note épinglée."""
    both_arms(m, s, ("manches",), manches=("creme", "creme", None), ourlet="cuir_clair")
    shell(m, body, 1.18, 1.90, "violet_sombre", .014, .7, None, .15, "cuir_clair")
    skirt(m, body, 1.03, .050, "violet_sombre", "cuir_clair", folds=6, slit=5, lift=.032)
    for turn in (-150, -110, -70, -35, 35, 70, 110, 150):
        m.strand([body.at(turn, z, .016, .7) for z in (1.30, 1.45, 1.60, 1.75, 1.86)], .0050, .0030, "nuit", lambda p: body.weight(p.z), lambda p: (p.x, p.y, 0), 4, None, lambda t: 1)
    buttons(m, Over(body, .006), (1.36, 1.48, 1.60, 1.72, 1.83), "or", 0, .012)
    m.mirrored(lambda: pauldron(m, dict(s, epaulieres=("cuir_clair", "cuir"), rivet="or"), arm_size(s) * .92))
    c = [[body.at(t, z, .024, .7) for t in (24, 32, 40)] for z in (1.660, 1.695, 1.730)]
    m.grid(c, "robe_claire", CHEST, False)


def shadow_cloak(m, body, s):
    """Manteau d'ombre : fourrure violette, agrafe d'or."""
    both_arms(m, s, ("manches",), manches=("nuit", "nuit", None), ourlet="violet_sombre")
    shell(m, body, 1.18, 1.92, "nuit", .012, .8, None, .3, "violet_sombre")
    skirt(m, body, .98, .066, "nuit", "violet_sombre", folds=8, slit=6, lift=.036)
    cloak(m, "violet_sombre", .46, "nuit", width=.25, folds=6, clasp="or", jag=.10, room=.02)
    fur_collar(m, "violet_sombre", "prune", .240)


# ------------------------------------------------------------------ chapeaux

def round_cap(m, mat, brim, rows, bands):
    ids = m.grid([[Vector((math.sin(a) * r, .018 - math.cos(a) * r * 1.12, z)) for a in [i / 20 * math.tau for i in range(20)]] for z, r in rows], lambda i, j: brim if i in bands else mat, HEAD)
    m.add(ids[-1], mat)


def novice_hat(m, body, s):
    def make():
        round_cap(m, "cuir_clair", "cuir", ((2.222, .128), (2.214, .150), (2.232, .160), (2.262, .152), (2.268, .140), (2.330, .137), (2.392, .104), (2.440, .050), (2.456, .008)), (0, 1, 2, 3))
        m.strand([(0, -.140, 2.268), (0, -.137, 2.330), (0, -.098, 2.394), (0, .018, 2.462), (0, .136, 2.392), (0, .172, 2.268)], .0050, .0040, "cuir", HEAD, None, 4, None, lambda t: 1)
    on_head(m, s, make)


def leather_cap(m, body, s):
    def make():
        round_cap(m, "cuir_noir", "acier_sombre", ((2.236, .134), (2.232, .150), (2.262, .152), (2.268, .144), (2.330, .140), (2.392, .108), (2.436, .054), (2.450, .008)), (1, 2))
        for i in range(12):
            a = i / 12 * math.tau
            m.ball((math.sin(a) * .151, .018 - math.cos(a) * .170, 2.248), (.0085, .0085, .0085), "acier", HEAD, 6, 3)
        rng = random.Random(5)
        for i in range(17):  # fourrure sur la nuque et les tempes
            a = math.radians(70 + i * 220 / 16)
            b, d = Vector((math.sin(a) * .146, .018 - math.cos(a) * .162, 2.236)), Vector((math.sin(a), -math.cos(a), 0))
            m.strand([b, b + d * .020 + Vector((0, 0, -.022)), b + d * .012 + Vector((0, 0, -.052 * rng.uniform(.8, 1.2)))], .024, .014, "fourrure_claire" if i % 2 else "fourrure", HEAD, lambda p: (p.x, p.y, 0), 5)
    on_head(m, s, make)


def stalker_hat(m, body, s):
    def make():
        rows = [[Vector((math.sin(a) * r, .020 - math.cos(a) * r * 1.08, z - .022 * math.cos(a * 2) * (r > .16))) for a in [i / 16 * math.tau for i in range(16)]]
                for z, r in ((2.250, .110), (2.250, .245), (2.264, .240), (2.278, .146), (2.306, .142), (2.310, .134), (2.405, .116), (2.446, .066), (2.450, .010))]
        ids = m.grid(rows, lambda i, j: "bordeaux" if i in (3, 4) else "cuir_clair", HEAD)
        m.add(ids[-1], "cuir_clair")
        for k, (lean, tall, mat) in enumerate(((.070, .190, "moutarde"), (.030, .220, "sauge"), (-.006, .170, "moutarde"))):  # brins et plumes dans le ruban
            b = Vector((.128, -.030 + k * .024, 2.290))
            m.strand([b, b + Vector((.020 + lean * .5, .010, tall * .5)), b + Vector((.020 + lean, .030, tall))], .013, .004, mat, HEAD, lambda p: (1, 0, 0), 4, None, lambda t: .5 + math.sin(t * math.pi * .9))
    on_head(m, s, make)


def bark_crown(m, body, s):
    def make():
        at = lambda a, r, z: Vector((math.sin(a) * r, .020 - math.cos(a) * r * 1.10, z))
        ring = [at(i / 14 * math.tau, .144, 2.252 + .008 * (i % 2)) for i in range(15)]
        m.strand(ring, .020, .013, "ecorce_claire", HEAD, lambda p: (0, 0, 1), 5, None, lambda t: 1)
        m.strand([p + Vector((0, 0, .022)) for p in ring], .010, .012, "ecorce", HEAD, lambda p: (0, 0, 1), 4, None, lambda t: 1)
        for i in range(8):
            a = (i + .5) / 8 * math.tau
            tall = (.115, .070, .095, .060)[i % 4]
            b, tip = at(a, .144, 2.262), at(a + .10, .160, 2.270 + tall)
            m.strand([b, b.lerp(tip, .5) + Vector((.004, 0, 0)), tip], .0085, .0085, "ecorce_claire", HEAD, None, 5, None, lambda t: 1 - .55 * t)
            for side in (-1, 1):
                q = tip + Vector((math.cos(a) * side * .040, math.sin(a) * side * .040, .026))
                m.strand([tip, tip.lerp(q, .5) + Vector((0, 0, .010)), q], .015, .004, "feuille" if side > 0 else "feuille_sombre", HEAD, lambda p: (0, 0, 1), 4, None, lambda t: math.sin(max(.10, t) * math.pi) + .08)
    on_head(m, s, make)


# ------------------------------------------------------------------ gants

def leather_gloves(m, body, s):
    both_arms(m, s, ("main", "brassard"), gants="cuir_noir", ourlet_gants="acier_sombre", manches=("lin", "lin", "cuir_noir"), lames="acier_sombre", boucle="acier")


def thorn_gloves(m, body, s):
    def one():
        arm(m, dict(s, bras=("main", "brassard"), gants="cuir", ourlet_gants="acier_sombre", manches=("lin", "lin", "cuir"), lames="acier_sombre", boucle="acier"))
        for x, turn in ((.715, 60), (.765, 110), (.800, 40), (.850, 85), (.870, 130)):
            a = math.radians(turn)
            b = Vector((x, math.cos(a) * -.052, 1.86 + math.sin(a) * .050))
            m.spike(b, b + Vector((.018, math.cos(a) * -.052, math.sin(a) * .052)), .011, "epine", LOW)
        for y in (-.026, -.004, .018):
            m.spike((1.046, y, 1.876), (1.062, y * 1.2, 1.918), .0085, "epine", HAND)
    m.mirrored(one)


# ------------------------------------------------------------------ ceintures

def buckle(m, body, turn, metal, z=1.246, size=1.0):
    c = body.at(turn, z, .027, .2)
    out = (body.at(turn, z, .1, 0) - body.at(turn, z, 0, 0)).normalized()
    side = Vector((0, 0, 1)).cross(out)
    square = lambda v: math.copysign(abs(v) ** .5, v)
    m.strand([c + side * square(math.cos(a)) * .032 * size + Vector((0, 0, square(math.sin(a)) * .028 * size)) for a in [i / 12 * math.tau for i in range(13)]], .0065, .0055, metal, HIPS, lambda p: tuple(out), 4, None, lambda t: 1)


def simple_belt(m, body, s):
    over = Over(body, .022)
    belt(m, over, dict(s, ceinture="cuir", boucle="cuivre"))
    pouch(m, over, -48, "cuir", 1.05, "cuivre")


def travel_belt(m, body, s):
    over = Over(body, .022)
    belt(m, over, dict(s, ceinture="cuir_clair", boucle="or"))
    pouch(m, over, -46, "cuir_clair", 1.25)
    pouch(m, over, 46, "cuir_clair", 1.25)


def twin_belt(m, body, s):
    over = Over(body, .022)
    shell(m, over, 1.222, 1.270, "cuir", .020, .2)
    buckle(m, over, -13, "or")
    buckle(m, over, 13, "acier")
    for side, metal in ((-1, "or"), (1, "acier")):
        top = over.at(side * 66, 1.250, .034, 0)
        m.strand([top + Vector((0, 0, .010)), top + Vector((side * .008, 0, -.080)), top + Vector((side * .020, .010, -.170))], .024, .013, "cuir_sombre", HIPS, lambda p: (p.x, p.y, 0), 6, None, lambda t: 1.1 - .45 * t)
        m.strand([top + Vector((0, 0, .010)), top + Vector((-side * .004, -.004, .062))], .009, .009, "cuir", HIPS, None, 6, None, lambda t: 1)
        m.ball(top + Vector((-side * .004, -.004, .068)), (.014, .014, .012), metal, HIPS, 6, 4)


def alchemist_belt(m, body, s):
    over = Over(body, .022)
    shell(m, over, 1.206, 1.286, "cuir_sombre", .030, .2)
    for turn, mat in ((-30, "mana_violet"), (0, "seve_ambre"), (30, "mana")):
        c = over.at(turn, 1.240, .044, .2)
        m.strand([c + Vector((0, 0, -.040)), c + Vector((0, 0, -.034)), c + Vector((0, 0, .020)), c + Vector((0, 0, .034))], .019, .019, mat, HIPS, lambda p: (0, -1, 0), 7, None, lambda t: (.75, 1, 1, .5)[min(3, int(t * 3.99))])
        m.strand([c + Vector((0, 0, .032)), c + Vector((0, 0, .050))], .0105, .0105, "bois_clair", HIPS, lambda p: (0, -1, 0), 6, None, lambda t: 1)
        m.strand([over.at(turn + d, 1.244, l, .2) for d, l in ((-13, .022), (0, .066), (13, .022))], .010, .003, "cuir_clair", HIPS, lambda p: (p.x, p.y, 0), 4, None, lambda t: 1)


# ------------------------------------------------------------------ pantalons

def patch(m, s, side, z0, z1, mat, turn=0):
    """Pièce cousue sur une jambe."""
    rows = [[leg_point(s, turn + t, z, .011) for t in (-34, -12, 12, 34)] for z in (z0, (z0 + z1) / 2, z1)]
    weight = {"upperleg.l": 1} if z0 > .67 else {"lowerleg.l": 1}
    if side > 0:
        m.grid(rows, mat, weight, False)
    else:
        flip = {k.replace(".l", ".r"): v for k, v in weight.items()}
        m.grid([[Vector((-p.x, p.y, p.z)) for p in r][::-1] for r in rows], mat, flip, False)


def novice_pants(m, body, s):
    trousers(m, body, s, "cuir_clair", bouffant=.35)
    patch(m, s, 1, .80, .92, "ocre", 10)
    patch(m, s, -1, .70, .79, "cuir", -6)


def leather_pants(m, body, s):
    trousers(m, body, s, "cuir_noir", genouilleres="acier_sombre", lames="acier")


def chase_breeches(m, body, s):
    trousers(m, body, s, "violet_sombre", bouffant=.15, genouilleres="cuir_clair", lames="cuir")
    patch(m, s, 1, .86, 1.02, "anthracite", 40)
    patch(m, s, -1, .86, 1.02, "anthracite", 40)


# ------------------------------------------------------------------ chaussures

def messenger_boots(m, body, s):
    def one():
        leg(m, dict(s, jambe=("pied",), bottes=("cuir_clair", "cuir"), tige=.46, ample=.007, boucle="or"))
        for z, tall in ((.400, .200), (.375, .155)):  # une plume glissée dans le revers, à l'extérieur
            b = leg_point(s, 95, z, .028)
            m.strand([b, b + Vector((.018, .018, tall * .5)), b + Vector((.034, .052, tall))], .017, .004, "robe_claire", {"lowerleg.l": 1}, lambda p: (1, 0, 0), 4, None, lambda t: .35 + 1.0 * math.sin(min(1, t * 1.02) * math.pi * .92))
    m.mirrored(one)


# ------------------------------------------------------------------ colliers et boucles

def cord(m, body, mat, low=1.700, r=.0052):
    """Cordon au cou ; rend le point où pend le bijou."""
    over = Over(body, .030)
    path = [over.at(t, z) for t, z in ((180, 1.925), (125, 1.925), (75, 1.915), (38, 1.860), (14, low + .055), (0, low), (-14, low + .055), (-38, 1.860), (-75, 1.915), (-125, 1.925), (-180, 1.925))]
    m.strand(path, r, r, mat, CHEST, lambda p: (p.x, p.y, 0), 5, None, lambda t: 1)
    return path[5] + Vector((0, -.008, -.004))


def wooden_charm(m, body, s):
    c = cord(m, body, "cuir") + Vector((0, 0, -.028))
    m.ball(c, (.026, .015, .026), "bois_clair", CHEST, 7, 5)
    m.ball(c + Vector((0, -.014, -.008)), (.011, .012, .009), "bois", CHEST, 6, 4)
    for x in (-1, 1):
        m.spike(c + Vector((x * .016, 0, .014)), c + Vector((x * .026, 0, .044)), .010, "bois_clair", CHEST)
        m.ball(c + Vector((x * .010, -.014, .005)), (.0036, .003, .0036), "nuit", CHEST, 5, 3)


def antler_pendant(m, body, s):
    c = cord(m, body, "acier")
    for x in (-1, 1):
        m.strand([c + Vector((0, 0, -.044)), c + Vector((x * .016, 0, -.016)), c + Vector((x * .044, 0, .010))], .009, .008, "croc", CHEST, lambda p: (0, -1, 0), 5, None, lambda t: 1.1 - .85 * t)
        m.spike(c + Vector((x * .022, 0, -.010)), c + Vector((x * .020, 0, .022)), .0065, "croc", CHEST)
    m.ball(c + Vector((0, -.006, -.024)), (.009, .007, .009), "fleur_claire", CHEST, 6, 4)


def moon_charm(m, body, s):
    c = cord(m, body, "cuir") + Vector((0, 0, -.034))
    m.strand([c + Vector((math.cos(a) * .034, 0, math.sin(a) * .034)) for a in [i / 12 * math.tau for i in range(13)]], .0065, .0060, "bois_clair", CHEST, lambda p: (0, -1, 0), 5, None, lambda t: 1)
    m.ball(c, (.023, .011, .023), "toison_blanche", CHEST, 8, 5)


def grudge_necklace(m, body, s):
    c = cord(m, body, "cuir")
    m.gem(c + Vector((0, -.004, -.026)), .015, .010, .028, "braise", CHEST, 5)
    m.spike(c + Vector((-.030, .002, .016)), c + Vector((-.034, 0, -.034)), .0095, "croc", CHEST)
    m.spike(c + Vector((.030, .002, .016)), c + Vector((.036, 0, -.030)), .0070, "acier", CHEST)


def amber_drop(m, body, s):
    c = cord(m, body, "cuir") + Vector((0, 0, -.034))
    m.ball(c, (.026, .019, .028), "seve_ambre", CHEST, 7, 5)
    m.spike(c + Vector((0, 0, .016)), c + Vector((0, 0, .046)), .015, "seve_ambre", CHEST)
    m.ball(c + Vector((0, 0, .040)), (.010, .010, .008), "or", CHEST, 6, 3)


def grin_fang(m, body, s):
    c = cord(m, body, "cuir")
    m.strand([c + Vector((0, 0, -.006)), c + Vector((.004, -.004, -.044)), c + Vector((-.012, -.004, -.092))], .018, .014, "croc", CHEST, lambda p: (0, -1, 0), 6, None, lambda t: 1.05 - .98 * t)
    m.strand([c + Vector((0, 0, .004)), c + Vector((.001, -.001, -.018))], .021, .017, "cuir_sombre", CHEST, lambda p: (0, -1, 0), 6, None, lambda t: 1)


def earring(build):
    """Bijou pendu au lobe, assez gros pour se voir de loin ; side : 1 à gauche, -1 à droite."""
    def make(m, body, s, side):
        lobe = Face(s).at(97, 2.150) + Vector((.0035, -.003, -.0255))
        start = len(m.verts)
        build(m, lobe)
        m.since(start, lambda p: Vector((side * p.x, p.y, p.z)))
        place_head(m, s, start)
        if side < 0:  # retourné comme dans un miroir : les faces aussi
            m.faces[:] = [tuple(reversed(f)) for f in m.faces]
    return make


def hoop(m, c, mat, r, thick=.0024):
    m.strand([c + Vector((.002, math.sin(a) * r, math.cos(a) * r - r)) for a in [i / 10 * math.tau for i in range(11)]], thick, thick, mat, HEAD, lambda p: (1, 0, 0), 4, None, lambda t: 1)


def copper(m, c):
    hoop(m, c, "cuivre", .0150, .0030)
    m.ball(c + Vector((.003, 0, -.030)), (.0050, .0050, .0050), "braise", HEAD, 6, 4)


def moonstone(m, c):
    hoop(m, c, "acier", .0055, .0018)
    m.ball(c + Vector((.002, 0, -.025)), (.0075, .0110, .0145), "acier", HEAD, 7, 4)
    m.ball(c + Vector((.005, 0, -.025)), (.0070, .0080, .0110), "eclair", HEAD, 7, 4)


def leech(m, c):
    hoop(m, c, "acier", .0070, .0020)
    m.gem(c + Vector((.002, 0, -.034)), .0100, .0100, .0200, "braise", HEAD, 5)


def storm(m, c):
    hoop(m, c, "acier", .0060, .0020)
    m.strand([c + Vector((.002, 0, -.010)), c + Vector((.004, .005, -.030)), c + Vector((.002, -.006, -.056))], .0080, .0075, "eclair", HEAD, lambda p: (1, 0, 0), 5, None, lambda t: 1.05 - .95 * t)


WEAR = {
    "novice_tunic": novice_tunic, "leather_vest": leather_vest, "banded_vest": banded_vest, "watcher_vest": watcher_vest, "shadow_cloak": shadow_cloak,
    "novice_hat": novice_hat, "leather_cap": leather_cap, "stalker_hat": stalker_hat, "bark_crown": bark_crown,
    "novice_gloves": lambda m, body, s: both_arms(m, s, ("main",), gants="pierre", ourlet_gants="pierre_claire"), "leather_gloves": leather_gloves, "thorn_gloves": thorn_gloves,
    "simple_belt": simple_belt, "travel_belt": travel_belt, "twin_belt": twin_belt, "alchemist_belt": alchemist_belt,
    "novice_pants": novice_pants, "leather_pants": leather_pants, "chase_breeches": chase_breeches,
    "novice_boots": lambda m, body, s: both_legs(m, s, ("pied",), bottes=("cuir_clair", "cuir"), tige=.36, ample=.007, boucle="cuivre"),
    "leather_boots": lambda m, body, s: both_legs(m, s, ("pied",), bottes=("cuir_sombre", "cuir"), tige=.58, ample=.007, boucle="acier"),
    "messenger_boots": messenger_boots,
    "wooden_charm": wooden_charm, "antler_pendant": antler_pendant, "moon_charm": moon_charm, "grudge_necklace": grudge_necklace, "amber_drop": amber_drop, "grin_fang": grin_fang,
    **SETS,
}
EARRINGS = {"copper_earring": earring(copper), "moonstone_earring": earring(moonstone), "leech_earring": earring(leech), "storm_earring": earring(storm)}


def naked(m, s):
    """Ce qu'on voit toujours : tête, cou, naissance du buste et poignets."""
    body = Body(s)
    # Le haut du buste, dans l'échancrure du col ; le reste est caché par le vêtement, et le percerait.
    ids = m.grid([[body.at(t, z, -.016 if z < 1.93 else -.004, .5) for t in BODY_TURNS] for z in levels(1.78, 1.962)], s["peau"], CHEST)
    m.add(ids[-1], s["peau"])
    neck(m, s, body)
    head(m, s)
    both_arms(m, s, ("poignet",))
    return body


def wear_parts(parts, mesh, body, s):
    """Ajoute à parts tout ce que le héros peut porter, et ce qu'on voit quand il ne porte rien."""
    for name, make in BARE.items():
        make(parts.setdefault("Nu_" + name, mesh()), body, s)
    for name, make in WEAR.items():
        make(parts.setdefault("Porte_" + name, mesh()), body, s)
    for name, make in EARRINGS.items():
        for side, tail in ((1, "_g"), (-1, "_d")):
            make(parts.setdefault("Porte_" + name + tail, mesh()), body, s, side)
