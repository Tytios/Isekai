"""Bêtes propres à une région (§9.3), et les trois grandes qui y règnent.

Les Essarts (bois) : sanglier-souche, rampe-ronce, Vieille-Racine. Valronce (vergers) : ours à miel, frelon des vergers,
la Reine ambrée. Hauteclame (pierre) : bélier cornebloc, scarabée d'orage, Cornefoudre.

Fabriquées par generer_monstres.py, sur les squelettes du loup, de la fourmi et du serpent.
"""
import math
import random

from mathutils import Vector

from atelier import Mesh, monotone
from betes_a_part import ANT_LEGS, NECK, SEG, TAIL, insect_legs, serpent
from generer_creatures import beast_legs, bear, boar

B = lambda *names: {n: 1 / len(names) for n in names}
back_bone = lambda y: B("Torso3") if y < -.95 else B("Torso2") if y < -.35 else B("Torso") if y < .15 else B("Back")


def swap(m, table):
    m.mats = [table.get(n, n) for n in m.mats]
    return m


def tuft(m, c, r, mat, w, n=5):
    """Coussin de mousse ou de feuillage : une grosse pierre molle et ses voisines."""
    c = Vector(c)
    m.gem(c, r, r * .85, r * .55, mat, w, 7)
    for q in range(n):
        a, k = q * 2.4 + c.x * 7, r * (.66 - .06 * q)
        m.gem(c + Vector((math.cos(a) * r * .8, math.sin(a) * r * .7, -r * .10 * q)), k, k * .85, k * .6, mat, w, 6)


# ------------------------------------------------------------------ les Essarts : le bois

def stump_boar(old=False):
    """Sanglier-souche : l'écorce lui a pris le dos. Vieille-Racine : un arbre entier y pousse."""
    m = swap(boar(), {"sanglier": "ecorce", "sanglier_clair": "ecorce_claire", "peau_halee": "bois", "braise": "seve_ambre"})
    rng = random.Random(3 if old else 5)
    top = lambda y: monotone([-1.70, -1.24, -.68, -.28, .10, .52, .94], [2.00, 2.12, 2.31, 2.16, 2.03, 1.99, 1.91], y)
    for k in range(13):  # longues plaques d'écorce, comme des tuiles
        y = -1.05 + k * .155
        for x in (-1, 1):
            a = math.radians(38 + 24 * (k % 3))
            rx = monotone([-1.24, -.68, -.28, .52, 1.12], [.38, .58, .56, .50, .20], y)
            c = Vector((x * math.cos(a) * rx, y, 1.50 + math.sin(a) * (top(y) - 1.50) * .98))
            out = Vector((x * math.cos(a), 0, math.sin(a)))
            m.strand([c - out * .02, c + out * .075 + Vector((0, .13, 0)), c + out * .05 + Vector((0, .34, -.03))], .135, .050, "ecorce_claire" if k % 3 == 0 else "ecorce", back_bone(y), lambda p, o=out: o, 5, None, lambda t: 1 - .35 * t)
    for x, y, r in ((.24, -.62, .17), (-.30, -.30, .15), (.10, .10, .13), (-.12, .55, .12), (.26, .42, .10)):
        tuft(m, (x, y, top(y) - .02 - abs(x) * .30), r * (1.25 if old else 1), "mousse", back_bone(y))
    for k in range(4 if old else 3):  # champignons en étagère sur le flanc
        for x in (-1, 1):
            y, z = -.55 + k * .30, 1.62 - .10 * (k % 2)
            rx = monotone([-1.24, -.68, -.28, .52, 1.12], [.38, .58, .56, .50, .20], y)
            m.loft([(z, .035, .035, x * (rx + .02), y, back_bone(y)), (z + .035, .145, .110, x * (rx + .05), y, back_bone(y)), (z + .075, .110, .085, x * (rx + .04), y, back_bone(y)), (z + .095, .03, .03, x * rx, y, back_bone(y))], "champignon", sides=8)
    if not old:  # la souche : un tronc brisé et trois rejets
        w, y = B("Torso2"), -.55
        m.loft([(top(y) - .15, .26, .28, 0, y, w), (top(y) + .06, .20, .21, 0, y + .02, w), (top(y) + .24, .175, .180, 0, y + .04, w), (top(y) + .30, .13, .14, 0, y + .04, w)], "ecorce", sides=9)
        m.loft([(top(y) + .295, .125, .130, 0, y + .04, w), (top(y) + .31, .10, .10, 0, y + .04, w)], "bois_clair", sides=9)
        for a, h in ((.4, .50), (2.4, .38), (4.4, .44)):
            root = Vector((math.cos(a) * .14, y + .04 + math.sin(a) * .14, top(y) + .20))
            tip = root + Vector((math.cos(a) * .16, math.sin(a) * .16, h))
            m.strand([root, root.lerp(tip, .5) + Vector((0, 0, .06)), tip], .026, .026, "ecorce_claire", w, None, 5, None, lambda t: 1 - .7 * t)
            for q in range(3):
                p = root.lerp(tip, .55 + q * .2)
                m.gem(p + Vector((.05 * (-1) ** q, .03, .02)), .070, .070, .055, "feuille", w, 6)
        return m
    w, y = B("Torso2"), -.52
    base = top(y) - .20
    trunk = [Vector(p) for p in ((0, y, base), (.05, y + .02, base + .55), (-.05, y + .10, base + 1.05), (.03, y + .16, base + 1.50))]
    m.strand(trunk, .30, .30, "ecorce", w, None, 10, None, lambda t: 1.15 - .60 * t)
    for a in range(6):  # racines qui étreignent le corps
        an = a / 6 * math.tau + .3
        o = Vector((math.cos(an), math.sin(an), 0))
        p = Vector((0, y, base + .22))
        m.strand([p + o * .18, p + o * .48 + Vector((0, 0, -.06)), p + Vector((o.x * .66, o.y * .72, -.34)), p + Vector((o.x * .66, o.y * .92, -.74))], .080, .070, "ecorce_claire", w, None, 6, None, lambda t: 1 - .75 * t)
    for a, up, out_, r in ((.3, .95, .75, .40), (1.7, 1.15, .62, .36), (3.0, .85, .82, .40), (4.3, 1.20, .60, .36), (5.3, 1.0, .70, .34), (.0, 1.75, .08, .46)):
        o = Vector((math.cos(a), math.sin(a), 0))
        root, tip = Vector((0, y + .10, base + up * .85)), Vector((0, y + .12, base + up + .45)) + o * out_
        m.strand([root, root.lerp(tip, .5) + o * .08, tip], .095, .095, "ecorce", w, None, 6, None, lambda t: 1 - .6 * t)
        tuft(m, tip, r, "feuille" if rng.random() < .6 else "feuille_sombre", w, 6)
    for x in (-1, 1):  # défenses devenues racines, et des yeux de sève
        m.strand([(x * .10, -2.28, 1.40), (x * .30, -2.52, 1.42), (x * .44, -2.62, 1.66), (x * .36, -2.60, 1.98), (x * .22, -2.62, 2.14)], .060, .056, "bois_clair", B("Head"), None, 7, None, lambda t: 1.1 - .98 * t)
        m.strand([(x * .22, -2.50, 1.43), (x * .44, -2.70, 1.40), (x * .52, -2.84, 1.52)], .034, .032, "bois_clair", B("Head"), None, 6, None, lambda t: 1 - .9 * t)
    return m


def bramble():
    """Rampe-ronce : une ronce qui a appris à ramper. Épines sur tout le corps, fleurs pâles à la collerette."""
    m = swap(serpent(), {"serpent": "ronce", "serpent_clair": "ronce_claire", "mana": "fleur", "poison": "seve_ambre", "os_sombre": "epine"})
    rng = random.Random(8)
    length = TAIL * SEG
    seg = lambda t: {f"t{min(TAIL - 1, int(t * TAIL))}": 1}
    for k in range(34):  # épines crochues
        t = .03 + k * .027
        r = monotone([0, .15, .45, .8, 1], [.215, .235, .205, .100, .022], t)
        z = max(.24 * (1 - t) + .05 * t, r * .84)
        for a in (math.radians(90 + rng.uniform(-70, 70)), math.radians(20 if k % 2 else 160)):
            o = Vector((math.cos(a), 0, math.sin(a)))
            c = Vector((0, length * t, z)) + o * r * .85
            m.strand([c, c + o * .09 + Vector((0, .02, 0)), c + o * .14 + Vector((0, .09, 0))], .030, .034, "epine", seg(t), None, 5, None, lambda u: 1 - .92 * u)
    for k in range(9):  # feuilles dentées le long du dos
        t, x = .06 + k * .095, (-1) ** k
        r = monotone([0, .15, .45, .8, 1], [.215, .235, .205, .100, .022], t)
        c = Vector((x * r * .5, length * t, .24 * (1 - t) + .05 * t + r * .75))
        tip = c + Vector((x * .22, .08, .10))
        m.strand([c, c.lerp(tip, .5) + Vector((0, 0, .06)), tip], .095, .014, "feuille", seg(t), lambda p: (0, 0, 1), 5, None, lambda u: math.sin(min(1, u * 1.1 + .12) * math.pi) + .05)
    hood = NECK[3] + Vector((0, .10, .10))
    for i in range(7):  # corolle derrière la tête
        a = math.radians(-6 + i * 32)
        o = Vector((math.cos(a), 0, math.sin(a)))
        c = hood + o * .24
        m.strand([c, c + o * .16 + Vector((0, -.04, 0)), c + o * .30 + Vector((0, .03, 0))], .090, .018, "fleur" if i % 2 else "fleur_claire", {"n3": 1}, lambda p: (0, -1, 0), 6, None, lambda u: .5 + .9 * math.sin(min(1, u * 1.05) * math.pi))
    return m


# ------------------------------------------------------------------ Valronce : les vergers

def honey_bear():
    """Ours à miel : il porte ses ruches sur le dos, et le miel lui coule dans la fourrure."""
    m = bear(("ours_miel", "ours_miel_clair", "miel"))
    for x, y, z, r in ((.02, -.62, 2.42, .30), (.30, -.22, 2.26, .22), (-.29, -.16, 2.26, .24), (.04, .24, 2.22, .20)):
        w = back_bone(y)
        rows = 5
        for k in range(rows):  # ruche en bourrelets de paille
            t = k / (rows - 1)
            q = r * math.sin((.30 + t * .62) * math.pi) ** .8
            zc = z - r * .7 + t * r * 1.75
            m.loft([(zc - r * .20, q * .84, q * .84, x, y, w), (zc, q * 1.05, q * 1.05, x, y, w), (zc + r * .20, q * .84, q * .84, x, y, w)], "paille" if k % 2 else "ruche", sides=10)
        m.ball((x, y - r * .92, z - r * .05), (r * .22, r * .14, r * .22), "nuit", w, 9, 5)
        for a, h in ((.5, .34), (2.2, .46), (3.6, .28), (5.2, .40)):  # coulures
            o = Vector((math.cos(a), math.sin(a), 0))
            c = Vector((x, y, z - r * .45)) + o * r * .92
            m.strand([c, c + o * .06 + Vector((0, 0, -h * .5)), c + o * .10 + Vector((0, 0, -h))], .042, .030, "miel", w, lambda p, o=o: o, 6, None, lambda t: .7 + .5 * t)
            m.ball(c + o * .10 + Vector((0, 0, -h - .01)), (.040, .032, .050), "miel", w, 8, 5)
    for x in (-1, 1):  # babines collantes
        m.strand([(x * .07, -2.30, 1.76), (x * .09, -2.28, 1.66), (x * .09, -2.27, 1.60)], .022, .020, "miel", B("Head"), None, 6)
    return m


def hornet(queen=False):
    """Frelon des vergers : trop lourd pour voler longtemps, il court, ailes en éventail. La Reine ambrée : couronne et
    abdomen de miel."""
    shell, stripe, joint, glow = "frelon", "frelon_or", "chitine_noire", "miel"
    m = Mesh(2)
    body, belly, face, jaw = {"body": 1}, {"abdomen": 1}, {"skull": 1}, {"fangs": 1}
    m.loft([(.40, .08, .08, 0, .68, body), (.28, .22, .21, 0, .74, body), (.02, .30, .29, 0, .79, body), (-.24, .28, .26, 0, .77, body), (-.44, .17, .16, 0, .72, body), (-.52, .10, .10, 0, .70, body)], shell, axis="y", sides=11)
    for k in range(26):  # fourrure du corselet
        a, y = k * 2.4, -.36 + (k % 7) * .10
        o = Vector((math.cos(a) * .9, 0, abs(math.sin(a)) + .15)).normalized()
        c = Vector((o.x * .27, y, .78 + o.z * .24))
        m.strand([c, c + o * .07 + Vector((0, .04, 0)), c + o * .09 + Vector((0, .13, 0))], .055, .022, stripe if k % 3 else "ours_miel_clair", body, lambda p, o=o: o, 5)
    m.ball((0, .46, .70), (.07, .10, .08), joint, body, 9, 6)
    big = 1.7 if queen else 1.0
    segs = 7
    for k in range(segs):
        t = k / segs
        r = (.10 + .27 * math.sin((t * .86 + .14) * math.pi)) * (1 + (big - 1) * .7)
        y, z = .52 + t * .98 * big, .80 + .10 * math.sin(t * math.pi) * big - .10 * t
        d = .16 * big
        m.loft([(y, r * .86, r * .82, 0, z, belly), (y + d * .35, r * 1.03, r * .98, 0, z, belly), (y + d * .8, r * .98, r * .92, 0, z - .01, belly), (y + d * 1.15, r * .74, r * .70, 0, z - .02, belly)],
               (glow if queen and k in (1, 3, 5) else stripe) if k % 2 else shell, axis="y", sides=12)
    end = .52 + .98 * big + .06
    m.strand([(0, end - .14, .73), (0, end + .06, .69), (0, end + .30, .56)], .060, .060, joint, belly, None, 7, None, lambda t: 1 - .97 * t)
    m.loft([(-.48, .10, .10, 0, .72, face), (-.58, .22, .20, 0, .75, face), (-.76, .25, .23, 0, .73, face), (-.92, .19, .19, 0, .67, face), (-1.00, .09, .10, 0, .62, face)], stripe, axis="y", sides=11)
    for x in (-1, 1):
        m.ball((x * .215, -.76, .80), (.075, .125, .125), "nuit", face, 12, 8)
        m.ball((x * .235, -.775, .81), (.062, .105, .105), "braise" if queen else "seve_ambre", face, 12, 8)
        m.strand([(x * .10, -.94, .58), (x * .19, -1.06, .54), (x * .14, -1.18, .51), (x * .03, -1.21, .50)], .050, .036, joint, jaw, None, 8, None, lambda t: 1.1 - .92 * t)
        base = Vector((x * .09, -.92, .84))
        elbow = base + Vector((x * .14, -.14, .22))
        m.strand([base, elbow], .022, .022, joint, face, None, 6, None, lambda t: 1)
        m.strand([elbow, elbow + Vector((x * .12, -.20, -.02)), elbow + Vector((x * .16, -.36, -.14))], .024, .024, shell, face, None, 6, None, lambda t: .8 + .4 * t)
    if queen:
        for k in range(7):  # couronne de cire
            a = math.radians(-69 + k * 23)
            b = Vector((math.sin(a) * .19, -.66, .90 + .04 * math.cos(a)))
            m.strand([b, b + Vector((math.sin(a) * .06, .05, .14)), b + Vector((math.sin(a) * .15, .08, .26 + .16 * math.cos(a)))], .042, .034, "frelon_or", face, None, 7, None, lambda t: 1 - .94 * t)
            m.gem(b + Vector((0, -.03, .02)), .024, .020, .030, glow, face, 6)

    def wings():
        for length, lift, spread_, half_, y in ((1.35, .62, .72, .24, -.10), (.95, .40, .78, .18, .10)):
            k = 1.35 if queen else 1
            root = Vector((.13, y, 1.02))
            rows = []
            for i in range(10):
                t = i / 9
                p = root + Vector((spread_ * t, length * t * .72, lift * t ** .8)) * k
                half = half_ * k * max(.06, math.sin(min(1, t * 1.02 + .10) * math.pi) ** .7)
                rows.append([p + Vector((half * u * .5, -half * u, 0)) for u in (-1, -.35, .35, 1)])
            m.grid(rows, "aile", body, False)
            m.grid([[q + Vector((0, 0, -.005)) for q in r][::-1] for r in rows], "aile", body, False)
            for u, r in ((3, .020), (1, .010)):
                m.strand([row[u] for row in rows], r * k, r * k, stripe if u == 3 else shell, body, None, 5, None, lambda t: 1 - .7 * t)
    m.mirrored(wings)
    insect_legs(m, ANT_LEGS, shell, stripe, .070 if not queen else .092, False)
    return m


# ------------------------------------------------------------------ Hauteclame : la pierre

def ram(storm=False):
    """Bélier cornebloc : une toison de dalles et deux cornes à fendre un mur. Cornefoudre : cornes de cristal, l'orage dedans."""
    m, rng = Mesh(2), random.Random(12)
    fur, light, horn, h = "toison_roche", "toison_roche_claire", ("foudre" if storm else "corne"), B("Head")
    m.loft([(1.10, .16, .20, 0, 1.66, B("Back")), (.94, .42, .48, 0, 1.52, B("Back")), (.52, .50, .60, 0, 1.48, B("Back")), (.10, .50, .60, 0, 1.49, B("Back", "Torso")), (-.28, .53, .66, 0, 1.52, B("Torso", "Torso2")),
            (-.68, .56, .74, 0, 1.58, B("Torso2")), (-1.02, .48, .66, 0, 1.66, B("Torso2", "Torso3")), (-1.24, .34, .46, 0, 1.76, B("Torso3", "Neck1"))], fur, axis="y", sides=11)
    m.loft([(-1.10, .36, .46, 0, 1.76, B("Neck1")), (-1.40, .30, .38, 0, 1.86, B("Neck2", "Neck3")), (-1.62, .24, .28, 0, 1.92, B("Head", "Neck3")), (-1.84, .205, .225, 0, 1.90, h), (-2.08, .150, .165, 0, 1.78, h), (-2.30, .115, .120, 0, 1.64, h), (-2.40, .080, .080, 0, 1.59, h)], "face_belier", axis="y", sides=10, square=.94)
    m.loft([(-1.96, .110, .046, 0, 1.655, h), (-2.20, .080, .036, 0, 1.560, h), (-2.36, .050, .026, 0, 1.530, h)], light, axis="y", sides=7)
    for x in (-1, 1):
        m.ball((x * .175, -1.965, 1.90), (.030, .040, .030), "nuit", h, 9, 6)
        m.ball((x * .188, -1.978, 1.902), (.020, .030, .021), "foudre" if storm else "seve_ambre", h, 9, 6)
        m.strand([(x * .10, -2.04, 1.94), (x * .18, -1.96, 1.96), (x * .22, -1.84, 1.95)], .040, .030, "face_belier", h, None, 6)
        m.ball((x * .045, -2.400, 1.625), (.020, .014, .016), "nuit", h, 6, 4)
        m.strand([(x * .22, -1.70, 1.84), (x * .38, -1.66, 1.80), (x * .48, -1.60, 1.70)], .055, .020, light, B("Ear4.L" if x > 0 else "Ear4.R", "Head"), lambda p: (0, -1, .3), 6, None, lambda t: math.sin(min(1, t + .25) * math.pi) + .1)
        # Corne en colimaçon : une spirale et demie, à bourrelets.
        line, n = [], 20
        for i in range(n):
            t = i / (n - 1)
            a, r = math.radians(112 + 400 * t), .50 * (1 - .50 * t)
            line.append(Vector((x * (.20 + .42 * t), -1.56 - math.cos(a) * r * .95, 1.84 + math.sin(a) * r)))
        m.strand(line, .150, .140, horn, h, None, 8, None, lambda t: 1.02 - .82 * t ** 1.2)
        if storm:
            for i in range(2, 17, 3):
                o = (line[i] - Vector((x * .30, -1.56, 1.84))).normalized()
                m.gem(line[i] + o * .13, .045, .045, .13, "eclair", h, 5)
    top = lambda y: monotone([-1.24, -.68, -.28, .10, .52, .94, 1.10], [2.20, 2.31, 2.17, 2.08, 2.07, 1.99, 1.85], y)
    for ring in range(17):  # toison en dalles qui se chevauchent
        y = -1.28 + ring * .142
        rx = monotone([-1.24, -.68, -.28, .52, 1.12], [.36, .57, .54, .51, .18], y)
        low = monotone([-1.24, -.68, .52, 1.12], [1.32, .90, .92, 1.44], y)
        cz = (top(y) + low) / 2
        rz = (top(y) - low) / 2
        for q in range(-4, 5):
            a = math.radians(90 + (q + .5 * (ring % 2)) * 27)
            o = Vector((math.cos(a), 0, math.sin(a)))
            c = Vector((o.x * rx * .97, y, cz + o.z * rz * .97))
            s = rng.uniform(.85, 1.15)
            m.gem(c + o * .03, .125 * s, .115 * s, .095 * s, (light if (ring + q) % 4 == 0 else "pierre" if (ring * 3 + q) % 5 == 0 else fur), back_bone(y), 6)
    for i in range(12):  # collier
        a = i / 12 * math.tau
        o = Vector((math.cos(a), 0, math.sin(a)))
        m.gem(Vector((0, -1.34, 1.84)) + Vector((o.x * .33, 0, o.z * .40)), .125, .130, .115, light if i % 3 == 0 else fur, B("Neck2"), 6)
    beast_legs(m, "face_belier", "nuit", 1.12, False)
    m.spike((0, 1.06, 1.78), (0, 1.26, 1.58), .10, light, B("Tail1"), sides=6)
    if storm:  # l'orage lui a poussé sur l'échine
        for k in range(11):
            y = -1.02 + k * .185
            x = (0, .16, -.14)[k % 3]
            m.gem((x, y, top(y) + .10), .070, .070, (.42 - .022 * k) * (1.2 if x == 0 else .8), "foudre" if k % 2 else "eclair", back_bone(y), 5)
        for x in (-1, 1):
            for y in (-.62, -.10, .42):
                rx = monotone([-1.24, -.68, -.28, .52, 1.12], [.36, .57, .54, .51, .18], y)
                m.strand([(x * (rx + .10), y, 1.95), (x * (rx + .15), y + .09, 1.78), (x * (rx + .15), y - .03, 1.66), (x * (rx + .13), y + .08, 1.44)], .024, .018, "eclair", back_bone(y), lambda p, s=x: (s, 0, 0), 5)
        m.strand([(0, -2.38, 1.55), (.02, -2.40, 1.40), (0, -2.34, 1.20)], .090, .060, light, h, None, 6, None, lambda t: 1 - .9 * t)
    return m


def storm_beetle():
    """Scarabée d'orage : une corne qui appelle la foudre, des élytres fendus de lumière."""
    m = Mesh(2)
    shell, light, joint, glow = "scarabee", "scarabee_clair", "chitine_noire", "foudre"
    body, belly, face, jaw = {"body": 1}, {"abdomen": 1}, {"skull": 1}, {"fangs": 1}
    m.loft([(.34, .22, .16, 0, .72, body), (.16, .42, .27, 0, .76, body), (-.10, .46, .30, 0, .78, body), (-.34, .38, .26, 0, .76, body), (-.50, .24, .17, 0, .72, body)], shell, axis="y", sides=12)
    m.loft([(.20, .30, .22, 0, .76, belly), (.36, .50, .38, 0, .82, belly), (.66, .60, .46, 0, .84, belly), (1.00, .54, .42, 0, .82, belly), (1.28, .34, .28, 0, .76, belly), (1.42, .12, .10, 0, .70, belly)], shell, axis="y", sides=13)
    top = lambda y: monotone([.20, .36, .66, 1.00, 1.28, 1.42], [.98, 1.20, 1.30, 1.24, 1.04, .80], y)
    wide = lambda y: monotone([.20, .36, .66, 1.00, 1.28, 1.42], [.30, .50, .60, .54, .34, .12], y)
    m.strand([(0, y, top(y) + .006) for y in (.26, .46, .70, .96, 1.20, 1.38)], .022, .016, glow, belly, None, 5)  # la fente des élytres
    for x in (-1, 1):
        for q, u in enumerate((.34, .66)):  # nervures en éclair
            line = []
            for i in range(8):
                y = .34 + i * .135
                k = u + (.10 if i % 2 else -.06)
                line.append((x * wide(y) * k, y, .82 + (top(y) - .82) * math.sqrt(max(0, 1 - k * k)) + .012))
            m.strand(line, .017, .012, glow if q else light, belly, lambda p: (p.x, 0, p.z - .7), 5)
        for y, r in ((-.02, .10), (.56, .12), (.92, .10)):
            w = body if y < .2 else belly
            m.gem((x * (.36 if y < .2 else wide(y) * .80), y, (1.02 if y < .2 else top(y) - .10)), r * .55, r * .55, r * 1.5, glow, w, 5)
        m.ball((x * .20, -.74, .74), (.050, .064, .054), "nuit", face, 10, 6)
        m.ball((x * .214, -.755, .745), (.038, .050, .042), glow, face, 10, 6)
        m.strand([(x * .10, -.92, .56), (x * .20, -1.02, .53), (x * .10, -1.12, .51)], .044, .034, joint, jaw, None, 7, None, lambda t: 1.1 - .9 * t)
        m.strand([(x * .13, -.84, .78), (x * .28, -.98, .92), (x * .34, -1.10, .90)], .020, .020, joint, face, None, 6)
        m.ball((x * .35, -1.12, .90), (.040, .050, .030), light, face, 8, 5)
        m.strand([(x * .16, -.40, 1.00), (x * .22, -.62, 1.16), (x * .16, -.84, 1.24)], .060, .056, shell, body, None, 7, None, lambda t: 1.1 - 1.0 * t)
    m.loft([(-.46, .18, .15, 0, .70, face), (-.62, .24, .18, 0, .71, face), (-.82, .21, .15, 0, .67, face), (-.98, .11, .08, 0, .61, face)], shell, axis="y", sides=11)
    horn = [Vector(p) for p in ((0, -.76, .78), (0, -1.08, 1.08), (0, -1.24, 1.48), (0, -1.14, 1.90))]
    m.strand(horn, .125, .115, shell, face, None, 8, None, lambda t: 1.1 - .55 * t)
    for x in (-1, 1):  # la fourche, et l'étincelle entre les deux pointes
        m.strand([horn[-1] - Vector((0, 0, .06)), horn[-1] + Vector((x * .20, -.05, .14)), horn[-1] + Vector((x * .17, -.12, .40))], .066, .066, light, face, None, 6, None, lambda t: 1 - .85 * t)
    m.gem(horn[-1] + Vector((0, -.06, .22)), .075, .075, .15, "eclair", face, 6)
    insect_legs(m, ANT_LEGS, shell, joint, .100)
    return m
