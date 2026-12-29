"""La flore du pays, inspirée de La Réunion (demande de l'auteur) : ce qu'on cueille, et l'icône de ce qu'on en tire.

Et ce qu'on frappe : bûches, vieille souche, filons (fer, pierre de lune).
Sur pied : ayapana, curcuma, faham, géranium rosat, goyavier, combava, et la terre meuble où sont les vers.
Usage : blender -b -P generer_flore.py -- [noms…]        les modèles, dans Assets/Models/Generated/gather
        les icônes sont dans illustrer_objets.py, qui reprend les fonctions d'ici.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
from generer_decor import Builder, add_limb, add_rock, crystal, cylinder, prism  # noqa: E402
from generer_villages_morts import crown, frond, rod  # noqa: E402
from mathutils import Vector  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated", "gather")
decor.PALETTE.update({
    "ayapana": ((.075, .190, .060), 1.0), "ayapana_clair": ((.140, .270, .080), 1.0), "ayapana_tige": ((.210, .070, .085), 1.0), "ayapana_fleur": ((.420, .240, .420), 1.0),
    "curcuma_feuille": ((.095, .235, .055), 1.0), "curcuma_clair": ((.175, .320, .075), 1.0), "curcuma": ((.560, .220, .030), .9), "curcuma_peau": ((.330, .185, .075), 1.0), "curcuma_fleur": ((.620, .520, .420), 1.0), "curcuma_rose": ((.480, .150, .230), 1.0),
    "faham_feuille": ((.060, .150, .075), 1.0), "faham_fleur": ((.680, .700, .660), .9), "faham_coeur": ((.420, .480, .200), 1.0), "mousse_f": ((.110, .160, .050), 1.0), "ecorce_f": ((.120, .085, .060), 1.0),
    "goyavier_feuille": ((.055, .130, .045), .8), "goyavier_clair": ((.105, .190, .060), .8), "goyavier": ((.460, .040, .050), .7), "ecorce_g": ((.310, .190, .120), 1.0),
    "combava_feuille": ((.045, .140, .040), .7), "combava_clair": ((.100, .210, .055), .7), "combava": ((.190, .330, .045), .8), "combava_ombre": ((.110, .215, .035), .8),
    "terre_grasse": ((.105, .062, .038), 1.0), "terre_claire": ((.165, .100, .060), 1.0), "ver": ((.460, .185, .150), .7), "ver_clair": ((.560, .280, .220), .7),
    "coupe_claire": ((.400, .275, .150), 1.0), "cerne": ((.225, .140, .080), 1.0), "coeur": ((.330, .085, .035), .8), "ecorce_b": ((.105, .070, .048), 1.0),
    "gangue": ((.150, .152, .166), 1.0), "gangue_sombre": ((.092, .096, .112), 1.0), "fer_roux": ((.330, .120, .045), .7), "fer_vif": ((.330, .300, .290), .35), "lune": ((.420, .600, .780), .25),
    "gousse_noire": ((.040, .022, .016), .45), "gousse_brune": ((.075, .038, .022), .5), "chair": ((.700, .690, .640), .5), "verre_rose": ((.480, .200, .240), .4), "huile": ((.560, .420, .110), .4), "lien": ((.400, .300, .160), 1.0),
})

decor.EMISSIVE["lune"] = .22


def leaf(b, root, a, long, wide, rise, drop, mat, fold=.25):
    """Une feuille simple : deux pans pliés le long de la nervure."""
    way, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
    root = Vector(root)
    mid, tip = root + way * long * .48 + Vector((0, 0, rise)), root + way * long + Vector((0, 0, rise - drop))
    for s in (-1, 1):
        edge = mid + side * s * wide * .5 + Vector((0, 0, wide * fold))
        prism(b, [root, edge, tip, mid] if s > 0 else [root, mid, tip, edge], Vector((0, 0, .008)), mat)


def ayapana():
    """L'ayapana : des tiges rouges, de longues feuilles étroites par paires, de petites fleurs mauves."""
    b, rng = Builder(), random.Random(11)
    for k in range(7):
        a, tall = k / 7 * math.tau, rng.uniform(.38, .58)
        foot = Vector((math.cos(a) * .06, math.sin(a) * .06, 0))
        top = foot + Vector((math.cos(a) * .15, math.sin(a) * .15, tall))
        rod(b, foot, top, .011, "ayapana_tige", sides=5)
        for j in range(4):
            at = foot.lerp(top, .3 + j * .22)
            for s in (0, math.pi):
                leaf(b, at, a + j * math.pi / 2 + s, .22 - .02 * j, .055, .05, .06, "ayapana_clair" if j % 2 else "ayapana")
        if k % 2 == 0:
            for j in range(4):
                c = j / 4 * math.tau
                crown(b, top + Vector((math.cos(c) * .03, math.sin(c) * .03, .03)), .022, ("ayapana_fleur",) * 2, rng, 1.0)
    return b


def curcuma(root=False):
    """Le curcuma (« safran péi ») : de larges feuilles dressées, un épi pâle, et la racine orange qui affleure."""
    b, rng = Builder(), random.Random(12)
    for k in range(8):
        a = k * 2.4
        leaf(b, (math.cos(a) * .04, math.sin(a) * .04, .02), a, rng.uniform(.34, .48), .16, rng.uniform(.34, .48), .10, "curcuma_clair" if k % 3 == 0 else "curcuma_feuille", .35)
        rod(b, (0, 0, 0), (math.cos(a) * .06, math.sin(a) * .06, .12), .014, "curcuma_feuille", sides=5)
    for j in range(5):
        cylinder(b, 0, 0, .10 + j * .055, .17 + j * .055, .045 - .005 * j, "curcuma_rose" if j > 3 else "curcuma_fleur", segments=7, top_radius=.062 - .009 * j)
    for k in range(5):
        a = k / 5 * math.tau + .5
        rod(b, (math.cos(a) * .07, math.sin(a) * .07, .015), (math.cos(a) * .19, math.sin(a) * .19, .02), .034, "curcuma_peau", r1=.022, sides=6)
        rod(b, (math.cos(a) * .188, math.sin(a) * .188, .02), (math.cos(a) * .197, math.sin(a) * .197, .02), .021, "curcuma", sides=6)
    return b


def orchid(b, at, a, size, tilt=0.0):
    """Une fleur de faham : cinq pétales blancs en étoile inégale, un cœur vert, un long éperon."""
    way, side, up = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0)), Vector((0, 0, 1))
    for k, (turn, long) in enumerate(((90, 1.0), (28, .85), (152, .85), (-35, .95), (215, .95), (-90, 1.15))):
        r = math.radians(turn + tilt)
        out = side * math.cos(r) + up * math.sin(r)
        across = side * -math.sin(r) + up * math.cos(r)
        w = size * (.34 if k == 5 else .20)
        prism(b, [at, at + out * size * long * .5 + across * w, at + out * size * long + way * size * .15, at + out * size * long * .5 - across * w], way * size * .05, "faham_fleur")
    rod(b, at + way * size * .02, at + way * size * .16, size * .13, "faham_coeur", r1=size * .07, sides=6)
    rod(b, at, at - way * size * .5 - up * size * .55, size * .04, "faham_coeur", r1=size * .02, sides=5)


def faham():
    """Le faham : une orchidée blanche accrochée à une vieille branche moussue."""
    b, rng = Builder(), random.Random(13)
    rod(b, (-.24, .02, .02), (.02, 0, .30), .075, "ecorce_f", r1=.062, sides=8)
    rod(b, (.02, 0, .29), (.24, -.03, .46), .060, "ecorce_f", r1=.034, sides=8)
    for x, z in ((-.16, .16), (-.04, .31), (.08, .40), (-.24, .07)):
        crown(b, Vector((x, 0, z)), .062, ("mousse_f",) * 2, rng, .5)
    root = Vector((-.02, -.03, .33))
    for k in range(7):
        a = -math.pi / 2 + (k - 3) * .62
        leaf(b, root + Vector((0, 0, .012 * k)), a, .27, .042, .06 + .02 * (k % 2), .10, "faham_feuille", .5)
    for s, long in ((-1, .30), (1, .34), (.1, .24)):
        end = root + Vector((s * .13, -.20, long * .75))
        rod(b, root, end, .007, "faham_coeur", sides=4)
        orchid(b, end, -math.pi / 2, .085)
        orchid(b, root.lerp(end, .62) + Vector((.05 * s, -.03, .02)), -math.pi / 2 + s * .4, .070, 12)
    return b


def geranium(sprig=False):
    """Le géranium rosat : touffe basse de feuilles découpées, et peu de fleurs. C'est la feuille qui sent."""
    b, rng = Builder(), random.Random(14)
    for k in range(13 if not sprig else 7):
        a, r = k * 2.4, .05 + .016 * k
        top = Vector((math.cos(a) * r, math.sin(a) * r, rng.uniform(.18, .34)))
        rod(b, (math.cos(a) * r * .4, math.sin(a) * r * .4, 0), top, .009, "ayapana_clair", sides=4)
        for j in range(5):
            leaf(b, top, a + (j - 2) * .55, .13, .055, .02, .035, "geranium" if j % 2 else "vacoa_clair", .3)
        if k % 4 == 1:
            for j in range(5):
                c = j / 5 * math.tau
                leaf(b, top + Vector((0, 0, .09)), c, .045, .032, .012, .004, "geranium_fleur", .1)
            rod(b, top, top + Vector((0, 0, .09)), .006, "ayapana_clair", sides=4)
    return b


def shrub(seed, leaf_mat, light, bark, height, fruits):
    b, rng = Builder(), random.Random(seed)
    fork = Vector((0, 0, height * .22))
    for k in range(5):
        a = k / 5 * math.tau + rng.uniform(-.2, .2)
        end = Vector((math.cos(a) * height * .30, math.sin(a) * height * .30, height * rng.uniform(.62, .80)))
        rod(b, (math.cos(a) * .03, math.sin(a) * .03, 0), fork + (end - fork) * .35, .032, bark, r1=.024, sides=6)
        rod(b, fork + (end - fork) * .33, end, .024, bark, r1=.011, sides=5)
        for j in range(15):
            c, at = j * 2.4 + a, fork.lerp(end, .45 + .60 * j / 15)
            leaf(b, at, c, height * .20, height * .095, height * .05, height * .05, light if j % 3 == 0 else leaf_mat, .25)
        fruits(b, end, a, rng)
    return b


def goyavier():
    """Le goyavier : arbuste au bois lisse, feuilles vernies, petites baies rouges couronnées."""
    def berries(b, end, a, rng):
        for j in range(5):
            at = end + Vector((math.cos(a + j * 1.3) * .13, math.sin(a + j * 1.3) * .13, -.05 - .10 * (j % 3)))
            crown(b, at, .038, ("goyavier",) * 2, rng, 1.0)
            cylinder(b, at.x, at.y, at.z - .046, at.z - .030, .012, "ecorce_f", segments=5)
    return shrub(15, "goyavier_feuille", "goyavier_clair", "ecorce_g", 1.15, berries)


def knobbly(b, at, r, rng):
    """Un combava : rond, bosselé comme une petite tête de mauvaise humeur."""
    crown(b, at, r, ("combava_ombre", "combava"), rng, 1.0, 2)
    for k in range(10):
        a, t = k * 2.4, math.acos(1 - 2 * (k + .5) / 10)
        out = Vector((math.sin(t) * math.cos(a), math.sin(t) * math.sin(a), math.cos(t)))
        crown(b, at + out * r * .88, r * .24, ("combava", "combava"), rng, 1.0)
    rod(b, at + Vector((0, 0, r * .85)), at + Vector((0, 0, r * 1.25)), r * .12, "ecorce_f", sides=5)


def combava():
    """Le combava : arbuste épineux, feuilles en deux morceaux, fruits verts tout bosselés."""
    def fruit(b, end, a, rng):
        knobbly(b, end + Vector((math.cos(a) * .10, math.sin(a) * .10, -.14)), .062, rng)
    return shrub(16, "combava_feuille", "combava_clair", "ecorce_f", 1.05, fruit)


def worm(b, points, r, sides=7):
    pts = [Vector(p) for p in points]
    for k, (p, q) in enumerate(zip(pts, pts[1:])):
        n = len(pts) - 1
        w0, w1 = r * (.55 if k == 0 else 1), r * (.45 if k == n - 1 else 1)
        rod(b, p, q, w0, "ver_clair" if k == 2 else "ver", r1=w1, sides=sides)


def worm_soil():
    """Terre grasse, fraîchement remuée, sous une feuille morte : deux vers en sortent."""
    b, rng = Builder(), random.Random(17)
    for k in range(17):
        a, r = k * 2.4, .035 * k ** .85
        crown(b, Vector((math.cos(a) * r, math.sin(a) * r, .015)), rng.uniform(.07, .12), ("terre_grasse", "terre_claire"), rng, .55)
    leaf(b, (.16, .12, .09), .6, .30, .15, .03, .05, "lien", .3)
    leaf(b, (-.22, .02, .07), 2.4, .24, .12, .03, .04, "curcuma_peau", .3)
    worm(b, [(-.06, -.12, .04), (-.05, -.16, .13), (.01, -.20, .17), (.08, -.21, .13), (.12, -.24, .07)], .017)
    worm(b, [(.10, .02, .06), (.13, -.02, .15), (.11, -.07, .19), (.05, -.06, .20)], .015)
    return b


# ───────────────────────────── Icônes ─────────────────────────────

def bunch(leaf_mats, blossom, long=1.5):
    """Un bouquet lié : tiges en gerbe, lien au tiers."""
    b, rng = Builder(), random.Random(21)
    for k in range(9):
        a = (k - 4) * .17
        foot, top = Vector((-math.sin(a) * .35, (k % 3 - 1) * .08, -.95)), Vector((math.sin(a) * long * 1.1, (k % 3 - 1) * .16, math.cos(a) * long * .75))
        rod(b, foot, top, .030, "ayapana_tige" if blossom == "ayapana_fleur" else "ayapana_clair", sides=5)
        for j in range(4):
            at = foot.lerp(top, .48 + j * .15)
            for s in (-1, 1):
                way = -math.pi / 2 + s * 1.25
                leaf(b, at, way, .62 - .05 * j, .20, .16, .10, leaf_mats[(j + k) % 2], .3)
        if k % 2 == 0:
            for j in range(5):
                c = j / 5 * math.tau
                crown(b, top + Vector((math.cos(c) * .09, 0, math.sin(c) * .09 + .06)), .072, (blossom,) * 2, rng, 1.0)
    for z in (-.42, -.34):
        cylinder(b, 0, 0, z - .04, z + .04, .24, "lien", segments=10)
    return b


def geranium_sprig():
    """Trois grandes feuilles découpées, une ombelle rose : on doit reconnaître la feuille."""
    b, rng = Builder(), random.Random(26)
    for (x, z), size, turn, mat in (((-.52, .30), .78, 14, "geranium"), ((.50, .12), .70, -18, "vacoa_clair"), ((-.02, -.42), .62, 0, "geranium")):
        at = Vector((x, -.10 if z < 0 else 0, z))
        rod(b, (x * .1, .05, -1.2), at, .035, "ayapana_clair", sides=5)
        for k in range(7):
            a = math.radians(turn + 90 + (k - 3) * 40)
            out, across = Vector((math.cos(a), -.10, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
            long = size * (1 - .07 * abs(k - 3))
            for s in (-1, 1):
                prism(b, [at, at + out * long * .55 + across * s * long * .20, at + out * long * .72 + across * s * long * .09, at + out * long * .84 + across * s * long * .13, at + out * long + Vector((0, 0, 0)), at + out * long * .55 + Vector((0, -.05, 0))], Vector((0, .02, 0)), mat)
    for j in range(6):
        c = j / 6 * math.tau
        top = Vector((.05 + math.cos(c) * .24, -.12, 1.02 + math.sin(c) * .17))
        rod(b, (.05, 0, .55), top, .016, "ayapana_clair", sides=4)
        for k in range(5):
            e = k / 5 * math.tau + j
            prism(b, [top, top + Vector((math.cos(e - .4) * .13, -.03, math.sin(e - .4) * .13)), top + Vector((math.cos(e + .4) * .13, -.03, math.sin(e + .4) * .13))], Vector((0, -.02, 0)), "geranium_fleur")
    return b


def curcuma_root():
    b, rng = Builder(), random.Random(22)
    for k, (p, q, r) in enumerate((((-1.0, 0, -.25), (.35, 0, .10), .30), ((-.55, 0, -.10), (-.80, .05, .62), .19), ((-.05, .02, .02), (.02, .05, .72), .21), ((.10, 0, .02), (.72, -.05, -.52), .20), ((-.45, -.02, -.12), (-.30, -.08, -.72), .18))):
        p, q = Vector(p), Vector(q)
        rod(b, p, q, r, "curcuma_peau", r1=r * .72, sides=9)
        d = (q - p).normalized()
        for j in range(1, 4):
            at = p.lerp(q, j / 4)
            rod(b, at - d * .015, at + d * .015, r * (1.03 - .07 * j), "terre_claire", sides=9)
        if k == 0:
            rod(b, q - d * .01, q + d * .05, r * .70, "curcuma", sides=9)
            rod(b, q + d * .04, q + d * .07, r * .42, "huile", sides=9)
        else:
            crown(b, q, r * .70, ("curcuma_peau",) * 2, rng, 1.0)
    for x, z in ((.92, -.05), (1.12, .22)):
        rod(b, (x, -.30, z), (x + .04, -.36, z + .02), .20, "curcuma", sides=9)
    return b


def faham_sprig():
    b = Builder()
    rod(b, (-.45, 0, -1.2), (.02, 0, .1), .030, "faham_coeur", sides=5)
    rod(b, (.02, 0, .1), (.42, 0, .95), .024, "faham_coeur", sides=5)
    for k, (z, s) in enumerate(((-1.0, 1), (-.82, -1), (-.62, 1), (-.45, -1))):
        leaf(b, (-.36 + k * .06, 0, z), -math.pi / 2 + s * 1.3, 1.0, .20, .18, .22, "faham_feuille", .5)
    for x, z, size, tilt in ((-.30, .35, .52, 0), (.42, .88, .46, 14), (.62, .12, .40, -16)):
        orchid(b, Vector((x, -.28, z)), -math.pi / 2, size, tilt)
    return b


def vacoa_bundle():
    """Des feuilles de vacoa fendues et enroulées, prêtes à tresser."""
    b = Builder()
    for r in (.92, .74, .56):
        ring = [Vector((math.cos(math.tau * k / 20) * r, 0, math.sin(math.tau * k / 20) * r)) for k in range(21)]
        for k, (p, q) in enumerate(zip(ring, ring[1:])):
            across = Vector((0, .22, 0))
            prism(b, [p - across, q - across, q + across, p + across], (p + q).normalized() * .05, "vacoa_clair" if (k + int(r * 10)) % 3 else "lien")
    for a in (.5, 2.6, 4.7):
        c = Vector((math.cos(a) * .76, 0, math.sin(a) * .76))
        rod(b, c * .62 + Vector((0, -.27, 0)), c * 1.36 + Vector((0, -.27, 0)), .045, "ecorce_g", sides=5)
    return b


def berries(count, mat, r, skin=None):
    b, rng = Builder(), random.Random(23)
    spots = [(-.42, -.05, -.42), (.36, -.12, -.46), (-.02, -.30, -.02), (-.62, .10, .22), (.60, .06, .16), (.02, .10, .58)][:count]
    for k, at in enumerate(spots):
        crown(b, Vector(at), r, (mat, skin or mat), rng, 1.0, 2)
        if mat == "letchi":
            for j in range(26):
                a, t = j * 2.4, math.acos(1 - 2 * (j + .5) / 26)
                out = Vector((math.sin(t) * math.cos(a), math.sin(t) * math.sin(a), math.cos(t)))
                rod(b, Vector(at) + out * r * .92, Vector(at) + out * r * 1.12, r * .13, mat, r1=r * .03, sides=5)
        else:
            cylinder(b, at[0], at[1] - .10, at[2] - r * 1.12, at[2] - r * .85, r * .30, "ecorce_f", segments=6)
        rod(b, Vector(at) + Vector((0, 0, r * .8)), (0, .12, 1.22), .030, "ecorce_g", sides=5)
    for s in (-1, 0, 1):
        leaf(b, (0, .05, 1.16), -math.pi / 2 + s * 1.25, .92, .36, .20, .28, "letchi_clair" if s else "letchi_feuille", .3)
    return b


def letchis():
    b = berries(5, "letchi", .36)
    # L'un est ouvert : la chair blanche.
    crown(b, Vector((.72, -.42, -.80)), .27, ("chair",) * 2, random.Random(3), 1.0, 2)
    cylinder(b, .72, -.42, -1.10, -.86, .30, "letchi", segments=10, top_radius=.33)
    return b


def combavas():
    b, rng = Builder(), random.Random(24)
    knobbly(b, Vector((-.36, 0, .05)), .62, rng)
    knobbly(b, Vector((.58, -.30, -.40)), .46, rng)
    for s, a in ((-1, -2.2), (1, -.9)):
        # La feuille en deux morceaux, sa marque de fabrique.
        root = Vector((-.30, -.05, .75))
        leaf(b, root, a, .55, .30, .22, .05, "combava_clair", .25)
        leaf(b, root + Vector((math.cos(a) * .54, math.sin(a) * .54, .17)), a, .62, .38, .10, .14, "combava_feuille", .25)
    return b


def vanilla():
    """Trois gousses noires, un peu tordues, liées au milieu."""
    b = Builder()
    for k in range(6):
        x = (k - 2.5) * .13
        pts = [Vector((x * 1.5 + math.sin(j * .8 + k) * .05, (k % 2) * .12 - .06, -1.35 + j * .45)) for j in range(7)]
        for j, (p, q) in enumerate(zip(pts, pts[1:])):
            rod(b, p, q, .085 if j else .045, "gousse_noire" if k % 2 else "gousse_brune", r1=.085 if j < 5 else .030, sides=6)
    for z in (-.10, 0, .10):
        cylinder(b, 0, 0, z - .045, z + .045, .50, "lien", segments=12)
    return b


def essence():
    """L'huile de géranium : petite fiole trapue, un doigt d'or au fond."""
    b = Builder()
    for (z0, r0), (z1, r1), mat in (((0, .52), (.30, .62), "huile"), ((.30, .62), (.62, .60), "huile"), ((.62, .60), (.95, .30), "verre_rose"), ((.95, .22), (1.22, .20), "verre_rose")):
        cylinder(b, 0, 0, z0, z1, r0, mat, segments=8, top_radius=r1)
    cylinder(b, 0, 0, 1.20, 1.46, .17, "lien", segments=7, top_radius=.21)
    rod(b, (-.24, -.10, 1.02), (.24, -.16, 1.02), .035, "ayapana_clair", sides=5)
    for j in range(3):
        leaf(b, (.10, -.28, .98), -math.pi / 2 + (j - 1) * .8, .40, .16, .05, .30, "geranium", .2)
    for j in range(5):
        c = j / 5 * math.tau
        crown(b, Vector((-.10 + math.cos(c) * .075, -.32, .98 + math.sin(c) * .075)), .062, ("geranium_fleur",) * 2, random.Random(j), 1.0)
    return b


def worms():
    b = Builder()
    rng = random.Random(25)
    for k in range(11):
        a, r = k * 2.4, .20 * k ** .7
        crown(b, Vector((math.cos(a) * r, math.sin(a) * r * .8 + .1, -.55)), rng.uniform(.30, .44), ("terre_grasse", "terre_claire"), rng, .6)
    worm(b, [(-1.0, -.3, -.35), (-.72, -.42, .10), (-.30, -.46, .02), (.02, -.44, .40), (-.18, -.40, .78), (-.52, -.36, .86)], .125, 9)
    worm(b, [(.18, -.40, -.30), (.52, -.50, .02), (.95, -.44, -.08), (1.12, -.36, .30), (.92, -.34, .62)], .115, 9)
    return b


def log(b, start, end, r, rng, sides=9):
    """Une bûche : l'écorce, et aux deux bouts une coupe claire avec ses cernes."""
    start, end = Vector(start), Vector(end)
    axis = (end - start).normalized()
    u = axis.orthogonal().normalized()
    v = axis.cross(u)
    wob = [rng.uniform(.93, 1.06) for _ in range(sides)]
    ring = lambda c, k: [c + (u * math.cos(i / sides * math.tau) + v * math.sin(i / sides * math.tau)) * r * k * wob[i] for i in range(sides)]
    a, z = ring(start, 1.0), ring(end, .94)
    for i in range(sides):
        j = (i + 1) % sides
        b.face([a[i], a[j], z[j], z[i]], "tronc" if i % 3 else "ecorce_b")
    for c, rim, way, k in ((start, a, -1, 1.0), (end, z, 1, .94)):
        inner, core = ring(c + axis * way * .012, .80 * k), ring(c + axis * way * .016, .36 * k)
        for i in range(sides):
            j = (i + 1) % sides
            for low, high, mat in ((rim, inner, "ecorce_b"), (inner, core, "coupe_claire")):
                quad = [low[i], low[j], high[j], high[i]]
                b.face(quad if way > 0 else quad[::-1], mat)
        b.face(core if way > 0 else core[::-1], "cerne")


def fallen_logs():
    """Du bois mort : deux grosses bûches côte à côte, une troisième en travers, des branches cassées."""
    b, rng = Builder(), random.Random(6)
    log(b, (-.50, -.21, .185), (.46, -.17, .175), .195, rng)
    log(b, (-.42, .20, .175), (.52, .17, .180), .185, rng)
    log(b, (-.40, -.10, .485), (.44, .09, .500), .165, rng)
    add_limb(b, Vector((.10, .02, .60)), Vector((.20, .16, .80)), .042, .018, 5)
    add_limb(b, Vector((-.20, -.36, .20)), Vector((-.30, -.56, .34)), .040, .015, 5)
    for x0, y0, x1, y1 in ((.62, -.30, .86, .06), (-.72, .22, -.56, -.14)):
        rod(b, (x0, y0, .03), (x1, y1, .05), .028, "tronc", sides=5)
    crown(b, Vector((-.22, .22, .345)), .085, ("mousse_f",) * 2, rng, .45)
    return b


def old_stump():
    """La vieille souche : fendue par le milieu, un coin resté dedans, et le cœur rouge qu'on vient chercher."""
    b, rng = Builder(), random.Random(9)
    n = 10
    wob = [rng.uniform(.92, 1.08) for _ in range(n)]
    ring = lambda z, r, lift=0: [Vector((math.cos((i + .5) / n * math.tau) * r * wob[i], math.sin((i + .5) / n * math.tau) * r * wob[i], z + lift * (i % 3 - 1))) for i in range(n)]
    rings = [ring(-.05, .47), ring(.12, .365), ring(.38, .325), ring(.60, .335, .03)]
    for low, high in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            b.face([low[i], low[j], high[j], high[i]], "tronc" if i % 3 else "ecorce_b")
    top = rings[-1]
    bands = [[Vector((p.x * k, p.y * k, p.z + .012 - (1 - k) * .03)) for p in top] for k in (.84, .52)]
    for low, high, mat in ((top, bands[0], "ecorce_b"), (bands[0], bands[1], "coupe_claire")):
        for i in range(n):
            j = (i + 1) % n
            b.face([low[i], low[j], high[j], high[i]], mat)
    b.face(bands[1], "coeur")
    # La fente, du bord au cœur, et le coin de fer.
    prism(b, [Vector((-.33, -.022, .618)), Vector((.05, -.030, .618)), Vector((.05, .030, .618)), Vector((-.33, .022, .618))], Vector((0, 0, .010)), "cendre")
    prism(b, [Vector((-.24, -.040, .60)), Vector((-.10, -.040, .60)), Vector((-.10, .040, .60)), Vector((-.24, .040, .60))], Vector((0, 0, .13)), "metal")
    for k in range(6):
        a = k / 6 * math.tau + rng.uniform(-.2, .2)
        way = Vector((math.cos(a), math.sin(a), 0))
        add_limb(b, way * .26 + Vector((0, 0, .17)), way * rng.uniform(.58, .74) + Vector((0, 0, -.05)), .110, .035, 5)
    for k in range(4):  # copeaux
        a = k * 1.7 + .4
        prism(b, [Vector((math.cos(a) * .62 + x, math.sin(a) * .62 + y, .012)) for x, y in ((-.05, -.02), (.05, -.03), (.06, .02), (-.04, .03))], Vector((0, 0, .014)), "coeur" if k % 2 else "coupe_claire")
    crown(b, Vector((.22, .22, .30)), .085, ("mousse_f",) * 2, rng, .7)
    return b


def wild_vanilla():
    """La vanille sauvage : une liane qui s'enroule sur un tronc mort, de larges feuilles, des gousses en grappes."""
    b, rng = Builder(), random.Random(21)
    add_limb(b, Vector((0, 0, -.05)), Vector((.06, .02, 1.25)), .120, .075, 7)
    add_limb(b, Vector((.04, .01, .85)), Vector((-.26, .08, 1.18)), .050, .020, 5)
    turns, last = 26, None
    for k in range(turns + 1):
        t = k / turns
        a, r = t * math.tau * 2.4, .150 - .040 * t
        at = Vector((math.cos(a) * r + .05 * t, math.sin(a) * r + .015 * t, .04 + 1.14 * t))
        if last:
            rod(b, last, at, .017, "faham_feuille", sides=5)
        last = at
        if k % 3 == 1:
            leaf(b, at, a, .27, .115, .05, .10, "goyavier_clair" if k % 2 else "combava_feuille")
        if k % 6 == 4:
            for j in range(4):
                way = Vector((math.cos(a + (j - 1.5) * .30), math.sin(a + (j - 1.5) * .30), 0))
                rod(b, at + way * .02, at + way * .09 + Vector((0, 0, -.24 - .03 * (j % 2))), .013, "gousse_brune" if j % 2 else "gousse_noire", sides=5)
    crown(b, Vector((-.10, -.06, .02)), .10, ("mousse_f",) * 2, rng, .5)
    return b


def tamarin_trunk():
    """Un vieux tamarin couché par le vent : son tronc fendu montre le cœur rouge, un bouquet de feuilles tient encore."""
    b, rng = Builder(), random.Random(23)
    log(b, (-.95, -.06, .30), (.70, .08, .27), .30, rng, 11)
    for x, w in ((-.55, .07), (-.10, .10), (.30, .06)):
        prism(b, [Vector((x - .22, -w, .585)), Vector((x + .22, -w * .6, .575)), Vector((x + .20, w * .7, .575)), Vector((x - .20, w, .585))], Vector((0, 0, .022)), "coeur")
    for at, to, r in (((.45, .10, .42), (1.02, .30, .86), .085), ((.20, -.12, .40), (.52, -.55, .66), .060)):
        add_limb(b, Vector(at), Vector(to), r, r * .45, 6)
        crown(b, Vector(to) + Vector((0, 0, .07)), .27 if r > .07 else .20, ("combava_feuille", "goyavier_clair"), rng, .5)
    for k in range(5):
        a = k / 5 * math.tau
        add_limb(b, Vector((-.92, -.06 + math.cos(a) * .16, .30 + math.sin(a) * .16)), Vector((-1.18, -.06 + math.cos(a) * .42, max(.02, .30 + math.sin(a) * .40))), .060, .020, 5)
    crown(b, Vector((-.30, .20, .47)), .11, ("mousse_f",) * 2, rng, .45)
    return b


def vein(moon=False, gem="lune"):
    """Un filon : de gros blocs de roche, et le minerai qui en sort par paquets, face visible de tous côtés."""
    b, rng = Builder(), random.Random({"lune": 14, "mana": 31}[gem] if moon else 5)
    for x, y, z, r, q in ((0, .02, .30, .47, 1.05), (-.36, .16, .18, .32, .9), (.36, -.14, .17, .33, .9), (.10, .36, .15, .27, .9), (-.12, -.36, .13, .26, .8)):
        add_rock(b, Vector((x, y, z)), r, rng, "gangue" if r > .3 else "gangue_sombre", q)
    for k in range(9):
        a, z = k / 9 * math.tau * 2 + .3, .16 + .068 * k
        r = .50 - .034 * k
        at = Vector((math.cos(a) * r, math.sin(a) * r, z))
        if moon:
            crystal(b, at.x * .92, at.y * .92, at.z, .050 + .012 * (k % 3), .20 + .05 * (k % 3), (math.cos(a) * .75, math.sin(a) * .75), gem)
        else:
            for j in range(3):
                add_rock(b, at + Vector((rng.uniform(-.07, .07), rng.uniform(-.07, .07), rng.uniform(-.05, .05))), rng.uniform(.070, .115), rng, ("fer_roux", "fer_vif", "fer_roux")[j], .9)
    for k in range(5):  # éclats tombés au pied
        a = k / 5 * math.tau + .5
        add_rock(b, Vector((math.cos(a) * .68, math.sin(a) * .68, .03)), rng.uniform(.045, .075), rng, "gangue_sombre" if k % 2 else (gem if moon else "fer_roux"), .8)
    return b


MODELS = {"fallen_logs": fallen_logs, "old_stump": old_stump, "ore_vein": vein, "moon_vein": lambda: vein(True), "mana_vein": lambda: vein(True, "mana"), "wild_vanilla": wild_vanilla, "tamarin_trunk": tamarin_trunk, "ayapana": ayapana, "curcuma": curcuma, "faham": faham, "geranium_tuft": geranium, "goyavier": goyavier, "combava": combava, "worm_soil": worm_soil}


if __name__ == "__main__":
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, build in MODELS.items():
        if only and name not in only:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        decor.export(build().finish(name), os.path.join(OUT, name + ".glb"))
