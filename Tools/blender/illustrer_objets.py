"""Icônes d'objets rendues à partir de petits modèles maison, sur le halo bleu nuit des autres icônes.

Usage : blender -b -P illustrer_objets.py -- [noms…]   (sortie : Assets/Textures/Items/<nom>.png)
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import generer_armes as armes  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_taverne as taverne  # noqa: E402
from generer_decor import Builder, box, cylinder, prism  # noqa: E402
from atelier import Mesh, chisel  # noqa: E402
from mathutils import Euler, Vector  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Textures", "Items")
rod = taverne.rod
decor.PALETTE.update({
    "acier_i": ((.46, .52, .62), .35), "acier_sombre": ((.17, .20, .27), .5), "cuir_i": ((.20, .085, .042), .8), "cuir_clair": ((.34, .17, .085), .8),
    "bois_i": ((.27, .155, .082), .9), "pierre_i": ((.052, .062, .085), .9), "craie": ((.74, .75, .72), 1.0), "page": ((.62, .53, .38), 1.0), "encre": ((.035, .035, .06), 1.0),
    "mie": ((.62, .40, .19), 1.0), "croute": ((.33, .14, .045), .9), "bouillon": ((.42, .16, .035), .5), "herbe_i": ((.10, .26, .07), .9), "racine": ((.55, .36, .20), .9),
    "fromage": ((.80, .56, .16), .8), "verre_vert": ((.10, .42, .24), .55), "verre_rouge": ((.55, .035, .045), .55), "verre_bleu": ((.07, .22, .62), .55), "liege": ((.44, .28, .15), 1.0),
    "etiquette": ((.68, .58, .42), 1.0), "lune": ((.70, .78, .92), .35), "ombre_i": ((.050, .040, .095), .95), "ombre_claire": ((.105, .085, .19), .95), "coeur": ((.60, .23, .055), .8), "coeur_clair": ((.80, .42, .13), .8),
    "laiton_i": ((.55, .34, .10), .45), "flamme_i": ((1.0, .55, .16), 1.0), "ruban": ((.30, .040, .045), .9),
    "sable_i": ((.50, .32, .14), 1.0), "sable_clair": ((.72, .52, .28), 1.0), "hexagone": ((.62, .07, .10), 1.0), "hexagone_garde": ((.05, .42, .62), 1.0), "trace": ((.35, .62, 1.0), 1.0),
})
decor.PALETTE.update({"ambre_i": ((.85, .33, .03), .15), "ambre_clair_i": ((.95, .52, .10), .15), "eclair_i": ((.45, .72, 1.0), .25)})
decor.EMISSIVE.update({"ambre_i": .25, "ambre_clair_i": .35, "eclair_i": .55})
decor.EMISSIVE["flamme_i"] = 4.0
decor.EMISSIVE["hexagone"] = decor.EMISSIVE["hexagone_garde"] = 1.1
decor.EMISSIVE["trace"] = 1.6


def tally():
    """L'ardoise du meunier : des traits par paquets de cinq, le dernier arrêté au milieu."""
    b = Builder()
    box(b, -.80, -.05, -1.0, .80, .03, 1.0, "pierre_i")
    for x0, z0, x1, z1 in ((-.92, -1.12, -.80, 1.12), (.80, -1.12, .92, 1.12), (-.80, 1.0, .80, 1.12), (-.80, -1.12, .80, -1.0)):
        box(b, x0, -.10, z0, x1, .06, z1, "bois_i")
    rng = random.Random(5)
    for row in range(4):
        for group in range(2):
            x, z = -.62 + group * .70, .62 - row * .44
            last = row == 3 and group == 1
            for k in range(2 if last else 4):
                sway = rng.uniform(-.018, .018)
                foot = z - (.02 if last and k == 1 else .15)
                rod(b, (x + k * .125 + sway, -.062, z + .15), (x + k * .125, -.062, foot), .019, "craie", sides=5)
            if not last:
                rod(b, (x - .06, -.066, z - .09), (x + .44, -.066, z + .09), .019, "craie", sides=5)
    return b.finish("tally")


def dome(b, x, y, z, r, mat, brim):
    """Un casque de mineur : calotte à pans, bord, et la petite lampe."""
    rings = [(0, 1.0), (.34, .95), (.66, .74), (.88, .40)]
    for (h0, r0), (h1, r1) in zip(rings, rings[1:]):
        cylinder(b, x, y, z + h0 * r, z + h1 * r, r0 * r, mat, segments=9, top_radius=r1 * r)
    cylinder(b, x, y, z - .05 * r, z + .03 * r, 1.22 * r, brim, segments=11)
    box(b, x - .09 * r, y - 1.0 * r, z + .10 * r, x + .09 * r, y - .80 * r, z + .62 * r, brim)
    cylinder(b, x, y - 1.02 * r, z + .30 * r, z + .62 * r, .17 * r, "laiton_i", segments=7)
    cylinder(b, x, y - 1.10 * r, z + .37 * r, z + .55 * r, .11 * r, "flamme_i", segments=6)


def helmets():
    b = Builder()
    dome(b, -.82, .10, 0, .52, "acier_sombre", "cuir_i")
    dome(b, .20, .05, 0, .42, "acier_i", "cuir_i")
    dome(b, 1.02, 0, 0, .31, "acier_sombre", "cuir_i")
    return b.finish("helmets")


def register():
    """Le registre, ouvert à la dernière page : la même ligne, encore et encore."""
    b = Builder()
    box(b, -1.16, -.80, -.10, 1.16, .80, -.03, "cuir_i")
    for s in (-1, 1):
        for k in range(4):
            w = 1.05 - k * .015
            prism(b, [Vector((0, -.72, .03 + k * .035)), Vector((s * w, -.72, -.03 + k * .035)), Vector((s * w, .72, -.03 + k * .035)), Vector((0, .72, .03 + k * .035))], Vector((0, 0, .032)), "page")
        for i in range(8):
            y = .56 - i * .155
            end = .92 if s < 0 or i < 5 else .55
            if s > 0 and i > 5:
                continue
            slope = lambda x: .166 - .06 * abs(x) / 1.05 + .012
            a, c = s * .16, s * end
            rod(b, (a, y, slope(a)), (c, y, slope(c)), .014, "encre", sides=4)
    prism(b, [Vector((.03, -.98, .17)), Vector((.12, -.98, .17)), Vector((.12, .74, .185)), Vector((.03, .74, .185))], Vector((0, 0, .012)), "ruban")
    return b.finish("register")


def lamp_token():
    """Le jeton de laiton : un trou pour le crochet, douze encoches au bord."""
    b = Builder()
    n = 24
    rim = [Vector((math.sin(math.tau * k / n) * (1.0 if k % 2 else .955), 0, math.cos(math.tau * k / n) * (1.0 if k % 2 else .955))) for k in range(n)]
    prism(b, rim, Vector((0, .12, 0)), "laiton_i")
    for k in range(n):
        a, c = math.tau * k / n, math.tau * (k + 1) / n
        rod(b, (math.sin(a) * .82, -.02, math.cos(a) * .82), (math.sin(c) * .82, -.02, math.cos(c) * .82), .028, "coeur_clair", sides=4)
    cylinder_at = [Vector((math.sin(math.tau * k / 10) * .11, -.012, .60 + math.cos(math.tau * k / 10) * .11)) for k in range(10)]
    prism(b, cylinder_at, Vector((0, .01, 0)), "encre")
    # Le douze, à coups de poinçon.
    for x0, z0, x1, z1 in ((-.36, .22, -.20, .32), (-.20, .32, -.20, -.36), (-.34, -.36, -.06, -.36), (.10, .20, .24, .32), (.24, .32, .40, .22), (.40, .22, .38, .02), (.38, .02, .10, -.36), (.10, -.36, .44, -.36)):
        rod(b, (x0, -.02, z0), (x1, -.02, z1), .045, "encre", sides=5)
    return b.finish("lamp_token")


def rain_receipt():
    """Un reçu à sécher, son tampon, et la goutte qui en tombe."""
    b = Builder()
    prev = None
    for k in range(9):
        z = 1.05 - k * .25
        y = math.sin(k * .8) * .07
        if prev:
            z0, y0 = prev
            prism(b, [Vector((-.70, y0, z0)), Vector((.70, y0, z0)), Vector((.70, y, z)), Vector((-.70, y, z))], Vector((0, .03, 0)), "page" if k % 2 else "etiquette")
        prev = (z, y)
    for i in range(5):
        z = .72 - i * .22
        rod(b, (-.52, -.10, z), (.10 + (i * 37 % 5) * .09, -.10, z), .020, "encre", sides=4)
    n = 14
    for r in (.30, .21):
        ring = [Vector((.26 + math.sin(math.tau * k / n) * r, -.12, -.52 + math.cos(math.tau * k / n) * r)) for k in range(n + 1)]
        for p, q in zip(ring, ring[1:]):
            rod(b, p, q, .022, "verre_bleu", sides=4)
    hull(b, [((.26, -.12, -.40), .012, .012, X, Y), ((.26, -.12, -.52), .075, .03, X, Y), ((.26, -.12, -.60), .055, .03, X, Y), ((.26, -.12, -.64), .012, .012, X, Y)], "verre_bleu", 8)
    rod(b, (-1.15, .02, 1.05), (1.15, .02, 1.12), .025, "sable_clair", sides=5)
    for x in (-.45, .45):
        box(b, x - .055, -.10, .90, x + .055, .10, 1.22, "bois_i")
    hull(b, [((-.40, -.04, -1.08), .015, .015, X, Y), ((-.40, -.04, -1.30), .11, .11, X, Y), ((-.40, -.04, -1.40), .08, .08, X, Y), ((-.40, -.04, -1.45), .02, .02, X, Y)], "lune", 8)
    return b.finish("rain_receipt")


decor.PALETTE.update({
    "gardon": ((.46, .52, .60), .35), "gardon_dos": ((.16, .24, .30), .45), "nageoire": ((.62, .13, .06), .6), "perche": ((.42, .46, .14), .45), "perche_dos": ((.10, .16, .07), .5),
    "truite": ((.60, .44, .30), .4), "truite_dos": ((.24, .22, .13), .45), "carpe": ((.62, .36, .09), .4), "carpe_dos": ((.28, .13, .04), .5), "anguille": ((.13, .13, .10), .95), "anguille_v": ((.46, .42, .22), .9),
    "brochet": ((.44, .50, .24), .4), "brochet_dos": ((.09, .17, .09), .45), "omble": ((.68, .26, .13), .4), "omble_dos": ((.11, .20, .34), .4), "moustachu": ((.20, .17, .17), .45), "moustachu_v": ((.52, .46, .40), .6),
})


def fish(name, skin, back, fin, length=2.5, height=.46, bars=0, dots=0, snout=.10, whiskers=0, snake=0.0):
    """Un poisson à pans : ventre clair, dos sombre, une seule couleur de nageoires. La tête est à gauche."""
    b = Builder()
    n, sides = 11, 8
    def spine(u):
        return Vector(((u - .5) * length, 0, math.sin(u * math.tau * 1.05) * snake))
    def thick(u):
        if snake:
            return height * (.62 + .38 * math.sin(min(1, u * 5) * math.pi / 2)) * (1 if u < .55 else max(.12, 1 - (u - .55) * 1.9))
        return max(.02, height * (snout / height + (1 - snout / height) * math.sin(min(1, u / .36) * math.pi / 2)) * (1 if u < .36 else .20 + .80 * math.cos((u - .36) / .64 * math.pi / 2)))
    loops = []
    for i in range(n):
        u = i / (n - 1) * .90
        r, c = thick(u), spine(u)
        loops.append([c + Vector((0, math.cos(math.tau * (k + .5) / sides) * r * .55, math.sin(math.tau * (k + .5) / sides) * r)) for k in range(sides)])
    for i, (low, high) in enumerate(zip(loops, loops[1:])):
        for k in range(sides):
            j = (k + 1) % sides
            top = k in (0, 1, 2, 3)
            mat = back if k in (1, 2) or (bars and top and i % 2 == 1 and 2 <= i <= 1 + bars * 2) else skin
            b.face([low[k], high[k], high[j], low[j]], mat)
    b.face(loops[0], skin)
    b.face(list(reversed(loops[-1])), skin)
    tail, tip = spine(.90), length * .5
    r = thick(.90)
    h = height * (.55 if snake else 1.05)
    for s in (-1, 1):
        prism(b, [tail + Vector((-.04, -.02, s * r * .3)), tail + Vector((length * .16, -.02, s * h)), tail + Vector((length * .09, -.02, 0)), tail + Vector((-.04, -.02, 0))], Vector((0, .04, 0)), fin)
    if not snake:
        c = spine(.40); t = thick(.40)
        prism(b, [c + Vector((-.24, -.02, t * .90)), c + Vector((-.06, -.02, t + height * .62)), c + Vector((.42, -.02, t * .92)), c + Vector((.36, -.02, t * .60))], Vector((0, .04, 0)), fin)
        c = spine(.62); t = thick(.62)
        prism(b, [c + Vector((-.14, -.02, -t * .85)), c + Vector((.12, -.02, -t - height * .46)), c + Vector((.24, -.02, -t * .70))], Vector((0, .04, 0)), fin)
    else:
        for i in range(3, n - 1):
            p, q = spine(i / (n - 1) * .90), spine((i + 1) / (n - 1) * .90)
            t0, t1 = thick(i / (n - 1) * .90), thick((i + 1) / (n - 1) * .90)
            prism(b, [p + Vector((0, -.015, t0 * .8)), p + Vector((0, -.015, t0 + .10)), q + Vector((0, -.015, t1 + .10)), q + Vector((0, -.015, t1 * .8))], Vector((0, .03, 0)), fin)
    c = spine(.24); t = thick(.24)
    prism(b, [c + Vector((-.02, -t * .56, -t * .25)), c + Vector((.34, -t * .74, -t * .72)), c + Vector((.30, -t * .66, -t * .20))], Vector((0, -.035, 0)), fin)
    # L'ouïe et l'oeil.
    c = spine(.17); t = thick(.17)
    rod(b, c + Vector((0, -t * .55, t * .45)), c + Vector((.04, -t * .57, -t * .45)), .016, back, sides=4)
    c = spine(.075); t = thick(.075)
    e = c + Vector((0, -t * .50, t * .30))
    for radius, mat, y in ((.062, "lune", 0), (.034, "encre", -.02)):
        ring = [e + Vector((math.cos(math.tau * k / 8) * radius, y - .02, math.sin(math.tau * k / 8) * radius)) for k in range(8)]
        prism(b, ring, Vector((0, .05, 0)), mat)
    rng = random.Random(4)
    for k in range(dots):
        u = rng.uniform(.24, .74)
        c, t = spine(u), thick(u)
        a = rng.uniform(-.1, .75)
        p = c + Vector((0, -math.cos(a) * t * .60, math.sin(a) * t * .92))
        rod(b, p, p + Vector((0, -.02, 0)), .030, "nageoire", sides=6)
    for k in range(whiskers):
        s, c = (-1 if k % 2 else 1), spine(.02)
        a = c + Vector((.04, -.10, -.06 * (k + 1)))
        m = a + Vector((-.26 - .10 * k, -.10, -.10 - .14 * k))
        rod(b, a, m, .020, back, sides=5)
        rod(b, m, m + Vector((-.10 + .22 * (k % 2), -.02, -.26)), .015, back, sides=5)
    return b.finish(name)


def skewer():
    """Deux gardons sur une branche, passés au feu."""
    b = Builder()
    box(b, -1.25, -.50, -.40, 1.25, .50, -.28, "bois_i")
    rod(b, (-1.35, -.22, -.12), (1.35, -.22, .10), .030, "bois_i", sides=5)
    for x in (-.52, .52):
        hull(b, [((x - .46, -.22, -.03 + x * .08), .06, .05, Y, Z), ((x - .24, -.22, x * .08), .15, .24, Y, Z), ((x + .05, -.22, x * .08), .16, .25, Y, Z), ((x + .32, -.22, .02 + x * .08), .07, .08, Y, Z)], "coeur", 8, "croute")
        prism(b, [Vector((x + .28, -.24, x * .08)), Vector((x + .50, -.24, .20 + x * .08)), Vector((x + .46, -.24, -.18 + x * .08))], Vector((0, .04, 0)), "croute")
        for k in range(3):
            rod(b, (x - .22 + k * .18, -.39, -.12), (x - .14 + k * .18, -.39, .14), .016, "ombre_i", sides=4)
    for k, x in enumerate((-.9, .1, .95)):
        prism(b, [Vector((x - .16, .20, -.48)), Vector((x, .10, -.40)), Vector((x + .18, .20, -.48)), Vector((x, .30, -.46))], Vector((0, 0, .03)), "herbe_i")
    return b.finish("fish_skewer")


def eel_stew():
    b = Builder()
    bowl(b)
    cylinder(b, 0, 0, .66, .73, .88, "ruban", segments=12)
    for x, y, r in ((-.34, -.10, .20), (.22, -.34, .18), (.30, .30, .20), (-.10, .42, .16)):
        cylinder(b, x, y, .70, .84, r, "anguille", segments=9)
        cylinder(b, x, y, .84, .86, r * .82, "mie", segments=9)
        cylinder(b, x, y, .86, .875, r * .22, "racine", segments=6)
    for x, y in ((-.02, -.06), (.56, .02), (-.56, .30)):
        prism(b, [Vector((x - .14, y, .76)), Vector((x, y - .07, .78)), Vector((x + .15, y, .76)), Vector((x, y + .07, .78))], Vector((0, 0, .03)), "herbe_i")
    return b.finish("eel_stew")


def smoked_fish():
    """Deux filets fumés, liés d'une ficelle."""
    b = Builder()
    box(b, -1.25, -.62, -.16, 1.25, .62, -.04, "bois_i")
    for k, (y, z, turn) in enumerate(((.12, .02, .10), (-.16, .16, -.12))):
        pts = [(-1.0, -.10), (-.72, .20), (.30, .26), (.92, .07), (.92, -.07), (.30, -.26), (-.72, -.22)]
        prism(b, [Vector((x * math.cos(turn) - v * math.sin(turn), y + x * math.sin(turn) + v * math.cos(turn), z)) for x, v in pts], Vector((0, 0, .13)), "coeur_clair" if k else "coeur")
        for i in range(5):
            x = -.60 + i * .30
            rod(b, (x * math.cos(turn), y + x * math.sin(turn) - .15, z + .135), (x * math.cos(turn) + .08, y + x * math.sin(turn) + .15, z + .135), .014, "croute", sides=4)
    for x in (-.30, .34):
        rod(b, (x, -.46, .30), (x, .46, .22), .026, "page", sides=5)
    return b.finish("smoked_fish")


def small_blade():
    """La seule lame réussie. À la taille d'un enfant."""
    b = Builder()
    w, t = .155, .05
    for s in (-1, 1):
        prism(b, [Vector((0, -t, .02)), Vector((s * w, 0, .02)), Vector((s * w * .82, 0, 1.12)), Vector((0, 0, 1.52)), Vector((0, -t, 1.14))][:3] + [Vector((0, -t, 1.14))], Vector((0, .05, 0)), "acier_i" if s < 0 else "acier_sombre")
        prism(b, [Vector((0, -t, 1.14)), Vector((s * w * .82, 0, 1.12)), Vector((0, 0, 1.52))], Vector((0, .05, 0)), "acier_i" if s < 0 else "acier_sombre")
    rod(b, (-.36, 0, .0), (.36, 0, .0), .055, "laiton_i", sides=6)
    rod(b, (0, 0, -.04), (0, 0, -.50), .062, "cuir_i", sides=7)
    for k in range(3):
        rod(b, (0, 0, -.12 - k * .14), (0, 0, -.16 - k * .14), .072, "cuir_clair", sides=7)
    rod(b, (0, 0, -.50), (0, 0, -.62), .085, "laiton_i", sides=6)
    return b.finish("small_blade")


def bowl(b, z=0.0):
    cylinder(b, 0, 0, z, z + .10, .42, "bois_i", segments=10)
    cylinder(b, 0, 0, z + .08, z + .62, .46, "bois_i", segments=12, top_radius=1.0)
    cylinder(b, 0, 0, z + .62, z + .70, 1.05, "cuir_clair", segments=12)


def root_soup():
    b = Builder()
    bowl(b)
    cylinder(b, 0, 0, .66, .73, .88, "bouillon", segments=12)
    rng = random.Random(3)
    for k in range(9):
        a, r = k * 2.4, .18 + .07 * k
        x, y = math.cos(a) * r, math.sin(a) * r
        if k % 3 == 2:
            prism(b, [Vector((x - .16, y, .74)), Vector((x, y - .07, .76)), Vector((x + .17, y, .74)), Vector((x, y + .07, .76))], Vector((0, 0, .03)), "herbe_i")
        else:
            cylinder(b, x, y, .68, .80 + rng.uniform(0, .05), .13, "racine", segments=6, top_radius=.10)
    rod(b, (.30, .25, .74), (1.18, .62, 1.36), .055, "cuir_clair", sides=6)
    return b.finish("root_soup")


def loaf(b, x, y, z, length, r):
    """Une miche à pans : ventre rond, entailles claires sur le dos."""
    ring = [Vector((0, math.cos(a) * r, max(-.55 * r, math.sin(a) * r * .86))) for a in (math.tau * k / 10 + .31 for k in range(10))]
    cuts = [(-.5, .45), (-.40, .82), (-.22, 1.0), (.22, 1.0), (.40, .82), (.5, .45)]
    for (u0, k0), (u1, k1) in zip(cuts, cuts[1:]):
        for k in range(10):
            p, q = ring[k], ring[(k + 1) % 10]
            face = [Vector((x + u0 * length, y + p.y * k0, z + p.z * k0)), Vector((x + u0 * length, y + q.y * k0, z + q.z * k0)), Vector((x + u1 * length, y + q.y * k1, z + q.z * k1)), Vector((x + u1 * length, y + p.y * k1, z + p.z * k1))]
            prism(b, face, Vector((x + (u0 + u1) / 2 * length, y, z)) * .02 - face[0] * .02, "croute")
    for s in (-1, 1):
        cylinder(b, x + s * .47 * length, y, z - .3 * r, z + .30 * r, .36 * r, "croute", segments=8)
    for k in (-.27, 0, .27):
        rod(b, (x + k * length - .10, y - .52 * r, z + .76 * r), (x + k * length + .10, y + .34 * r, z + .88 * r), .062 * r / .5, "mie", sides=5)


def ale_bread():
    b = Builder()
    loaf(b, 0, .10, .42, 2.1, .62)
    # Une tranche coupée, posée devant.
    cylinder(b, -.34, -.92, -.04, .10, .44, "croute", segments=11)
    cylinder(b, -.34, -.92, .06, .13, .37, "mie", segments=11)
    return b.finish("ale_bread")


def road_feast():
    b = Builder()
    box(b, -1.30, -.72, -.10, 1.30, .74, .02, "bois_i")
    loaf(b, -.46, .32, .36, 1.35, .40)
    prism(b, [Vector((.35, -.42, .02)), Vector((1.02, -.18, .02)), Vector((.98, -.58, .02))], Vector((0, 0, .40)), "fromage")
    cylinder(b, .80, .36, .02, .62, .30, "cuir_clair", segments=9, top_radius=.27)
    cylinder(b, .80, .36, .56, .66, .24, "page", segments=9)
    for z in (.14, .46):
        cylinder(b, .80, .36, z, z + .06, .315, "acier_sombre", segments=9)
    rod(b, (-1.05, -.40, .16), (-.52, -.32, .20), .060, "page", sides=6)
    rod(b, (-.62, -.34, .20), (-.16, -.28, .24), .13, "bouillon", r1=.25, sides=8)
    rod(b, (-.18, -.28, .24), (.10, -.26, .24), .25, "bouillon", r1=.12, sides=8)
    return b.finish("road_feast")


def flask(b, glass, belly, height, neck, label=False, sides=9):
    """Fiole : ventre à pans, col, bouchon."""
    steps = [(0, .62), (.22, 1.0), (.58, .96), (.86, .52), (1.0, neck / belly)]
    for (h0, r0), (h1, r1) in zip(steps, steps[1:]):
        cylinder(b, 0, 0, h0 * height, h1 * height, r0 * belly, glass, segments=sides, top_radius=r1 * belly)
    cylinder(b, 0, 0, height, height + .34, neck, glass, segments=sides)
    cylinder(b, 0, 0, height + .28, height + .38, neck * 1.35, glass, segments=sides)
    cylinder(b, 0, 0, height + .36, height + .60, neck * .92, "liege", segments=7, top_radius=neck * 1.05)
    if label:
        box(b, -.34, -belly * 1.02, height * .24, .34, -belly * .86, height * .58, "etiquette")


def tonic():
    b = Builder()
    flask(b, "verre_vert", .50, 1.25, .17, sides=7)
    rod(b, (-.22, -.02, 1.36), (.24, -.16, 1.36), .045, "ruban", sides=5)
    rod(b, (.20, -.16, 1.36), (.38, -.20, 1.02), .035, "ruban", sides=5)
    return b.finish("tonic")


def strong_potion():
    b = Builder()
    flask(b, "verre_rouge", .88, 1.20, .22, label=True, sides=10)
    # Une goutte sur l'étiquette. (Jamais de croix : aucun signe réel.)
    prism(b, [Vector((0, -.93, .67)), Vector((-.11, -.93, .47)), Vector((-.07, -.93, .36)), Vector((.07, -.93, .36)), Vector((.11, -.93, .47))], Vector((0, .04, 0)), "ruban")
    return b.finish("strong_potion")


def vigor_elixir():
    b = Builder()
    for (z0, r0), (z1, r1) in zip([(0, .20), (.55, .50), (1.15, .42)], [(.55, .50), (1.15, .42), (1.62, .15)]):
        cylinder(b, 0, 0, z0, z1, r0, "verre_bleu", segments=6, top_radius=r1)
    for z, r in ((.50, .535), (1.12, .455), (1.60, .20)):
        cylinder(b, 0, 0, z, z + .08, r, "laiton_i", segments=6)
    cylinder(b, 0, 0, 1.66, 1.92, .12, "liege", segments=6, top_radius=.15)
    cylinder(b, 0, 0, -.12, .06, .34, "laiton_i", segments=6, top_radius=.24)
    return b.finish("vigor_elixir")


def banded_vest():
    """Broigne : un buste de cuir, des bandes de fer qui se recouvrent, des épaules."""
    b = Builder()
    half = [(.52, -.95), (.62, -.30), (.74, .30), (.80, .72), (.50, .98), (.22, .86)]
    outline = [Vector((x, 0, z)) for x, z in half] + [Vector((-x, 0, z)) for x, z in reversed(half)]
    prism(b, outline, Vector((0, .34, 0)), "cuir_i")
    for k in range(5):
        z = -.88 + k * .30
        w = .56 + .045 * k
        prism(b, [Vector((-w, -.02, z)), Vector((0, -.20, z - .05)), Vector((w, -.02, z)), Vector((w, -.02, z + .24)), Vector((0, -.20, z + .19)), Vector((-w, -.02, z + .24))][:3] + [Vector((w, -.02, z + .24)), Vector((0, -.20, z + .19)), Vector((-w, -.02, z + .24))], Vector((0, .07, 0)), "acier_i" if k % 2 else "acier_sombre")
        for s in (-1, 1):
            rod(b, (s * (w - .10), -.10, z + .11), (s * (w - .10), .02, z + .11), .035, "laiton_i", sides=6)
    for s in (-1, 1):
        prism(b, [Vector((s * .46, -.12, 1.00)), Vector((s * 1.02, -.10, .78)), Vector((s * 1.08, -.10, .46)), Vector((s * .78, -.12, .52))], Vector((0, .46, 0)), "acier_i")
        rod(b, (s * .30, -.10, .92), (s * .22, -.12, .60), .055, "cuir_clair", sides=5)
    return b.finish("banded_vest")


def moon_charm():
    b = Builder()
    # Une pleine lune, ses mers et ses cratères. (Ni croissant ni étoile : aucun signe réel.)
    rod(b, (0, -.02, 0), (0, .16, 0), .68, "lune", sides=14)
    rod(b, (0, -.10, 0), (0, -.02, 0), .52, "lune", r1=.68, sides=14)
    for x, z, r in ((-.22, .20, .17), (.20, .02, .12), (-.06, -.28, .14), (.26, .32, .07), (-.36, -.10, .07)):
        rod(b, (x, -.115, z), (x, -.09, z), r, "acier_i", sides=8)
    ring = [Vector((math.cos(math.tau * k / 16) * .95, .10, math.sin(math.tau * k / 16) * .95)) for k in range(17)]
    for p, q in zip(ring, ring[1:]):
        rod(b, p, q, .085, "coeur", sides=6)
    rod(b, (0, .10, .95), (0, .10, 1.18), .09, "laiton_i", sides=6)
    for s in (-1, 1):
        rod(b, (0, .10, 1.16), (s * .62, .12, 1.78), .035, "cuir_clair", sides=5)
    return b.finish("moon_charm")


def bark_crown():
    """La couronne de Vieille-Racine : un cercle d'écorce, des rameaux, et des feuilles qui n'ont pas compris."""
    b = Builder()
    n = 14
    for k in range(n):
        a0, a1 = k / n * math.tau, (k + 1) / n * math.tau
        p, q = Vector((math.cos(a0) * .92, math.sin(a0) * .92, .05 * (k % 2))), Vector((math.cos(a1) * .92, math.sin(a1) * .92, .05 * ((k + 1) % 2)))
        rod(b, p, q, .15, "bois_i" if k % 3 else "cuir_i", sides=6)
        rod(b, p + Vector((0, 0, .15)), q + Vector((0, 0, .12)), .10, "coeur", sides=5)
        if k % 2 == 0:
            tip = Vector((math.cos(a0) * 1.12, math.sin(a0) * 1.12, .75 + .28 * ((k // 2) % 3)))
            rod(b, p, tip, .075, "bois_i", r1=.03, sides=5)
            for s in (-1, 1):
                side = Vector((-math.sin(a0) * s, math.cos(a0) * s, 0))
                leaf = tip - Vector((0, 0, .12 * (s + 1)))
                prism(b, [leaf, leaf + side * .17 + Vector((0, 0, .06)), leaf + side * .34 + Vector((0, 0, .20)), leaf + side * .13 + Vector((0, 0, .22))], Vector((0, .02, .01)), "herbe_i")
    return b.finish("bark_crown")


def amber_drop():
    """La goutte de la Reine : une larme d'ambre sertie, un frelon minuscule au milieu."""
    b = Builder()
    rings = [(-.95, .22), (-.72, .52), (-.40, .68), (-.05, .66), (.30, .46), (.62, .22), (.86, .06)]
    for (z0, r0), (z1, r1) in zip(rings, rings[1:]):
        cylinder(b, 0, 0, z0, z1, r0, "ambre_i" if z0 < .1 else "ambre_clair_i", segments=9, top_radius=r1)
    rod(b, (-.14, -.66, -.38), (.16, -.62, -.12), .10, "encre", r1=.07, sides=6)
    for s in (-1, 1):
        rod(b, (0, -.68, -.25), (s * .20, -.63, -.02 + .1 * s), .03, "craie", r1=.05, sides=4)
    for k in range(5):
        a = k / 5 * math.tau - math.pi / 2
        rod(b, (math.cos(a) * .20, math.sin(a) * .20, .78), (math.cos(a) * .62, math.sin(a) * .62, .22), .045, "laiton_i", r1=.02, sides=5)
    cylinder(b, 0, 0, .74, .94, .20, "laiton_i", segments=8)
    ring = [Vector((math.cos(math.tau * k / 10) * .15, 0, 1.06 + math.sin(math.tau * k / 10) * .15)) for k in range(11)]
    for p, q in zip(ring, ring[1:]):
        rod(b, p, q, .04, "laiton_i", sides=5)
    for s in (-1, 1):
        rod(b, (0, 0, 1.20), (s * .75, .05, 1.70), .035, "cuir_clair", sides=5)
    return b.finish("amber_drop")


def storm_earring():
    """La boucle de Cornefoudre : un éclat de corne qui n'a jamais fini de crépiter."""
    b = Builder()
    hook = [Vector((math.sin(t) * .26, 0, 1.18 + math.cos(t) * .26)) for t in [k / 9 * 4.6 - .9 for k in range(10)]]
    for p, q in zip(hook, hook[1:]):
        rod(b, p, q, .045, "acier_i", sides=5)
    cylinder(b, 0, 0, .66, .92, .24, "acier_i", segments=6, top_radius=.10)
    horn = [Vector((0, 0, .70)), Vector((.10, 0, .25)), Vector((.02, 0, -.25)), Vector((-.22, 0, -.68)), Vector((-.58, 0, -.98))]
    for (p, q), (r0, r1) in zip(zip(horn, horn[1:]), ((.27, .25), (.25, .20), (.20, .12), (.12, .01))):
        rod(b, p, q, r0, "eclair_i", r1=r1, sides=6)
    for z, r in ((.42, .30), (.02, .27), (-.40, .20)):
        x = .08 if z > .2 else .05 if z > -.2 else -.10
        cylinder(b, x, 0, z - .045, z + .045, r, "acier_sombre", segments=7)
    for x, z, s in ((.52, .30, 1), (.62, -.35, -1), (-.55, .05, -1), (-.15, -1.15, 1)):
        rod(b, (x, 0, z), (x + .14 * s, 0, z - .13), .03, "trace", sides=4)
        rod(b, (x + .14 * s, 0, z - .13), (x + .02 * s, 0, z - .28), .025, "trace", r1=.008, sides=4)
    return b.finish("storm_earring")


def grin_fang():
    """Le croc du Rieur : une canine démesurée, serrée dans un lien de cuir."""
    b = Builder()
    tooth = [Vector((-.10, 0, .75)), Vector((.12, 0, .35)), Vector((.20, 0, -.10)), Vector((.10, 0, -.55)), Vector((-.16, 0, -.95)), Vector((-.42, 0, -1.20))]
    # Un seul volume, d'anneau en anneau : des tronçons bout à bout s'ouvriraient dans la courbure.
    rings = [[b.bm.verts.new(p + Vector((math.cos(math.tau * k / 7) * r, math.sin(math.tau * k / 7) * r, 0))) for k in range(7)] for p, r in zip(tooth, (.36, .40, .37, .27, .14, .015))]
    verts = [v for ring_ in rings for v in ring_]
    sides = [(i * 7 + k, i * 7 + (k + 1) % 7, (i + 1) * 7 + (k + 1) % 7, (i + 1) * 7 + k) for i in range(5) for k in range(7)]
    b.solid(verts, sides + [tuple(range(7)), tuple(range(35, 42))], lambda k: "craie")
    for z, r in ((.62, .44), (.48, .46), (.34, .45)):
        cylinder(b, .02, 0, z - .06, z + .06, r, "cuir_i", segments=8)
    cylinder(b, .02, 0, .70, .84, .30, "acier_sombre", segments=8, top_radius=.16)
    for s in (-1, 1):
        rod(b, (0, 0, .86), (s * .80, .05, 1.55), .05, "cuir_clair", sides=5)
        rod(b, (s * .34, 0, 1.15), (s * .44, 0, 1.24), .10, "mana_i" if "mana_i" in decor.PALETTE else "trace", sides=6)
    return b.finish("grin_fang")


def shadow_cloak():
    """Un manteau pendu : plis en éventail, col de fourrure, agrafe."""
    b = Builder()
    n = 9
    for k in range(n):
        u0, u1 = -1 + 2 * k / n, -1 + 2 * (k + 1) / n
        d0, d1 = (.16 if k % 2 else -.10), (-.10 if k % 2 else .16)
        foot = -1.10 + .10 * (k % 3)
        prism(b, [Vector((u0 * .40, d0 * .4, .80)), Vector((u1 * .40, d1 * .4, .80)), Vector((u1 * 1.02, d1, foot)), Vector((u0 * 1.02, d0, foot))], Vector((0, .06, 0)), "ombre_i" if k % 2 else "ombre_claire")
    rng = random.Random(9)
    for k in range(13):
        a = math.pi * (k / 12)
        x, z = math.cos(a) * .58, .74 + math.sin(a) * .26
        rod(b, (x, -.10, z), (x * 1.22, -.26, z - .24 - rng.uniform(0, .10)), .15, "ombre_claire" if k % 2 else "ombre_i", r1=.02, sides=5)
    cylinder(b, 0, -.24, .60, .74, .12, "laiton_i", segments=6)
    rod(b, (-.30, -.22, .72), (.30, -.22, .72), .035, "laiton_i", sides=5)
    return b.finish("shadow_cloak")


def heartwood():
    """Un tronc fendu : l'écorce sombre, et au milieu le bois ambré."""
    b = Builder()
    rod(b, (-1.0, .30, 0), (.86, -.40, 0), .62, "bois_i", sides=10)
    d = Vector((1.86, -.70, 0)).normalized()
    end = Vector((.86, -.40, 0))
    for r, t, mat in ((.55, .03, "coeur"), (.42, .05, "coeur_clair"), (.30, .07, "coeur"), (.17, .09, "coeur_clair")):
        rod(b, end - d * .02, end + d * t, r, mat, sides=10)
    rod(b, (-.30, .02, .50), (-.52, .02, .98), .13, "bois_i", r1=.09, sides=7)
    rod(b, (-.52, .02, .97), (-.53, .02, 1.0), .075, "coeur_clair", sides=7)
    return b.finish("heartwood")


# Nom : (modèle, inclinaison en degrés, cadrage).
def weapon(build):
    """Une arme du jeu, telle qu'on la tient."""
    def make():
        obj = build().finish(build.__name__)
        chisel(obj, bevel=.005, longest=.6, reach=.12, floor=.5, ground=False)
        return obj
    return make


def stout(build):
    """Une arme d'hast, épaissie : à la taille d'une icône, sa hampe serait un fil."""
    def make():
        obj = weapon(build)()
        for vertex in obj.data.vertices:
            vertex.co.x *= 2.0
            vertex.co.y *= 2.0
        return obj
    return make


def mending_kit():
    """Un rouleau de cuir ouvert : pierre à affûter, petit marteau, bobine de fil poissé."""
    b = Builder()
    box(b, -1.05, .02, -.72, 1.05, .12, .62, "cuir_i")
    rod(b, (-1.10, -.02, -.74), (1.10, -.02, -.74), .19, "cuir_clair", sides=8)
    for x in (-.55, .20, .72):
        box(b, x - .035, -.05, -.60, x + .035, .03, .10, "cuir_clair")
    # La pierre, le marteau, la bobine.
    box(b, -.94, -.17, -.48, -.62, .01, .42, "pierre_i")
    rod(b, (-.18, -.10, -.55), (-.06, -.10, .52), .055, "bois_i", sides=7)
    box(b, -.34, -.22, .40, .22, .02, .66, "acier_i")
    cylinder(b, .52, -.12, -.36, -.28, .20, "bois_i", segments=9)
    cylinder(b, .52, -.12, -.28, .12, .15, "etiquette", segments=9)
    cylinder(b, .52, -.12, .12, .20, .20, "bois_i", segments=9)
    rod(b, (.90, -.06, -.50), (.90, -.06, .40), .022, "acier_i", sides=5)
    return b.finish("mending_kit")


def branch():
    """Une branche morte, ramassée au pied d'un arbre : tordue, un gros bout, deux rameaux cassés."""
    m = Mesh()
    m.loft([(-1.62, .13, .12, -.16, 0, {}), (-1.30, .16, .15, -.06, .02, {}), (-.86, .135, .13, .07, 0, {}), (-.50, .15, .14, .04, -.02, {}), (-.12, .115, .11, -.07, 0, {}), (.30, .125, .115, -.03, .02, {}), (.62, .095, .09, .08, 0, {}), (1.02, .080, .075, .03, 0, {}), (1.36, .055, .05, -.05, 0, {})], "bois", sides=8)
    m.spike((.05, -.02, .26), (.62, -.10, 1.02), .085, "bois", sides=6)
    m.spike((.05, -.02, -.52), (-.44, -.10, -.02), .075, "bois", sides=6)
    m.spike((-.05, 0, 1.30), (-.12, 0, 1.62), .050, "bois_clair", sides=6)
    m.gem((-.15, -.05, -1.28), .06, .06, .09, "bois_clair", sides=6)
    m.gem((.13, -.08, .32), .05, .05, .08, "bois_clair", sides=6)
    obj = m.finish("branch")
    chisel(obj, bevel=.008, longest=.6, reach=.2, floor=.5, ground=False)
    return obj


def sand():
    """Une poignée de sable lancée : serrée en bas à gauche, elle s'ouvre en éventail."""
    m = Mesh()
    rng = random.Random(11)
    for k in range(1500):
        t = rng.random() ** .62
        wide = .05 + .62 * t ** 1.4
        side = max(-2.2, min(2.2, rng.gauss(0, .55))) * wide
        # Le long de la diagonale, avec un voile qui retombe un peu.
        x, z = -1.15 + 2.15 * t - side * .72, -1.35 + 2.75 * t + side * .70 - .30 * t * t
        r = (.050 - .022 * t) * rng.uniform(.35, 1.25)
        m.gem((x, rng.uniform(-.35, .35), z), r, r, r * rng.uniform(.8, 1.3), "paille" if k % 4 else "bois_clair", sides=4)
    return m.finish("sand")


# Les cartes de la lance : l'arme elle-même, posée dans une petite scène.

STOUT = (2.3, 2.3, 1)  # en vraies proportions, une lance n'est qu'un trait sur l'image


def staged(name, *parts, trail=None):
    """Réunit des armes déjà modelées, chacune avec sa place : (modèle, position, angles, échelle)."""
    from mathutils import Matrix
    made = []
    for build, spot, angles, scale in parts:
        obj = build().finish(name)
        chisel(obj, bevel=.005, longest=.6, reach=.12, floor=.5, ground=False)
        obj.data.transform(Matrix.LocRotScale(Vector(spot), Euler([math.radians(a) for a in angles]), Vector(scale if isinstance(scale, tuple) else (scale,) * 3)))
        made.append(obj)
    if trail:
        b = Builder()
        trail(b)
        made.append(b.finish(name))
    for obj in made:
        if obj.name not in bpy.context.scene.collection.objects:
            bpy.context.scene.collection.objects.link(obj)
        obj.select_set(True)
    bpy.context.view_layer.objects.active = made[0]
    bpy.ops.object.join()
    return made[0]


def streaks(lines, r=.012):
    """Traits de vitesse, effilés aux deux bouts."""
    def draw_them(b):
        for a, c in lines:
            rod(b, Vector(a), Vector(c), r, "trace", sides=4)
    return draw_them


def card_thrust():
    return staged("lance_thrust", (armes.spear, (0, 0, 0), (0, 0, 0), STOUT),
                  trail=streaks([((-.20, .1, -.2), (-.20, .1, .95)), ((.20, .1, -.5), (.20, .1, .75)), ((-.36, .1, -.7), (-.36, .1, .10)), ((.36, .1, -.95), (.36, .1, -.10))]))


def card_shaft():
    rng = random.Random(4)
    burst = [((math.cos(a) * .22, -.1, -1.32 + math.sin(a) * .22), (math.cos(a) * r, -.1, -1.32 + math.sin(a) * r)) for a, r in ((math.tau * i / 11 + rng.uniform(-.1, .1), rng.uniform(.36, .60)) for i in range(11))]
    return staged("lance_shaft", (armes.spear, (0, 0, 0), (0, 0, 0), STOUT), trail=streaks(burst, .016))


def card_skewer():
    return staged("lance_skewer", (armes.spear, (0, 0, 0), (0, 0, 0), STOUT), (armes.round_shield, (0, 0, .16), (-62, 0, 0), .95), (armes.dented_shield, (0, 0, .92), (-62, 0, 0), .80))


def card_brace():
    def stones(m):
        rng = random.Random(9)
        for i in range(46):
            x = rng.uniform(-1.30, 1.30)
            near = max(0, 1 - abs(x + .95) / .55)
            size = rng.uniform(.09, .20)
            m.gem((x, rng.uniform(-.45, .35), -1.55 + near * rng.uniform(0, .30)), size * 1.3, size, size * rng.uniform(.6, .9), "acier_sombre" if i % 4 else "bois", sides=7)

    def earth():
        m = Mesh()
        stones(m)
        return m
    return staged("lance_brace", (armes.spear, (.02, 0, -.45), (0, 42, 0), (2.4, 2.4, 1.1)), (earth, (0, 0, 0), (0, 0, 0), 1))


def card_ring():
    def ring(b):
        for r, start, sweep in ((1.34, 20, 120), (1.34, 200, 120), (1.12, 34, 84), (1.12, 214, 84)):
            points = [Vector((math.cos(math.radians(start + sweep * i / 14)) * r, .1, math.sin(math.radians(start + sweep * i / 14)) * r)) for i in range(15)]
            for a, c in zip(points, points[1:]):
                rod(b, a, c, .018, "trace", sides=4)
    return staged("lance_ring", (armes.spear, (0, 0, -.10), (0, 0, 0), (2.2, 2.2, .92)), trail=ring)


def card_prepared():
    def sight(b):
        for i in range(5):
            rod(b, (0, 0, 1.62 + i * .22), (0, 0, 1.72 + i * .22), .014, "trace", sides=4)
    return staged("lance_prepared", (armes.spear, (0, 0, 0), (0, 0, 0), STOUT), trail=sight)


# Les pièces rares (§7.19) : chacune se reconnaît à sa silhouette.

def hull(b, rings, mat, sides=10, other=None, caps=True):
    """Une forme en anneaux : (centre, demi-largeur, demi-épaisseur, axe des x, axe des y) ; une facette sur trois change de teinte."""
    loops = []
    for center, rx, ry, ax, ay in rings:
        loops.append([Vector(center) + Vector(ax) * math.cos(math.tau * k / sides) * rx + Vector(ay) * math.sin(math.tau * k / sides) * ry for k in range(sides)])
    for r, (low, high) in enumerate(zip(loops, loops[1:])):
        for k in range(sides):
            j = (k + 1) % sides
            b.face([low[k], low[j], high[j], high[k]], other if other and (k + r) % 3 == 0 else mat)
    if caps:
        b.face(list(reversed(loops[0])), mat)
        b.face(loops[-1], mat)


X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)


def ring_band(b, z, rx, ry, height, mat, at=(0, 0), sides=12, thick=.05):
    hull(b, [((at[0], at[1], z - height / 2), rx + thick, ry + thick, X, Y), ((at[0], at[1], z + height / 2), rx + thick, ry + thick, X, Y)], mat, sides)


def buckle(b, x, y, z, w, h, mat="laiton_i"):
    for x0, z0, x1, z1 in ((-w, -h, w, -h * .6), (-w, h * .6, w, h), (-w, -h, -w * .7, h), (w * .7, -h, w, h)):
        box(b, x + x0, y - .05, z + z0, x + x1, y + .03, z + z1, mat)


def messenger_boots():
    b = Builder()
    for dx, dy, dz in ((.52, .45, .10), (-.42, -.10, -.10)):
        hull(b, [((dx, dy, dz - .62), .27, .29, X, Y), ((dx, dy, dz - .10), .29, .30, X, Y), ((dx + .02, dy, dz + .50), .35, .36, X, Y), ((dx + .03, dy, dz + .82), .42, .42, X, Y)], "cuir_i", 9, "cuir_clair")
        ring_band(b, dz + .80, .42, .42, .20, "cuir_clair", (dx + .03, dy), 9, .04)
        # Le pied, pointé vers la gauche, sa semelle et son talon.
        hull(b, [((dx + .28, dy, dz - .66), .27, .24, Y, Z), ((dx - .18, dy, dz - .64), .29, .28, Y, Z), ((dx - .55, dy, dz - .74), .26, .18, Y, Z), ((dx - .82, dy, dz - .78), .14, .10, Y, Z)], "cuir_i", 8, "cuir_clair")
        box(b, dx - .80, dy - .25, dz - .98, dx + .30, dy + .25, dz - .88, "encre")
        box(b, dx + .02, dy - .25, dz - 1.08, dx + .30, dy + .25, dz - .96, "encre")
        for z in (-.28, .18):
            ring_band(b, dz + z, .31 + z * .05, .32 + z * .05, .09, "acier_sombre", (dx + .01, dy), 9, .03)
            buckle(b, dx - .10, dy - .36, dz + z, .09, .10)
        # Une plume passée dans la sangle : le métier de son ancien porteur.
        hull(b, [((dx + .34, dy - .34, dz + .16), .02, .02, X, Y), ((dx + .46, dy - .34, dz + .42), .11, .02, X, Y), ((dx + .60, dy - .34, dz + .80), .12, .02, X, Y), ((dx + .74, dy - .34, dz + 1.10), .01, .01, X, Y)], "lune", 6)
        rod(b, (dx + .30, dy - .38, dz + .04), (dx + .70, dy - .38, dz + 1.02), .018, "acier_sombre", sides=4)
    return b.finish("messenger_boots")


def twin_belt():
    """Une ceinture enroulée, deux boucles, deux passants d'arme."""
    b = Builder()
    n = 22
    for k in range(n):
        a0, a1 = math.tau * k / n, math.tau * (k + 1) / n
        p, q = Vector((math.cos(a0) * 1.12, math.sin(a0) * .66, 0)), Vector((math.cos(a1) * 1.12, math.sin(a1) * .66, 0))
        prism(b, [p + Vector((0, 0, -.20)), q + Vector((0, 0, -.20)), q + Vector((0, 0, .20)), p + Vector((0, 0, .20))], (p + q).normalized() * .09, "cuir_i" if k % 3 else "cuir_clair")
    for s in (-1, 1):
        buckle(b, s * .30, -.76, 0, .22, .30, "laiton_i" if s < 0 else "acier_i")
        rod(b, (s * .30, -.82, 0), (s * .10, -.80, 0), .03, "acier_sombre", sides=5)
        hull(b, [((s * .92, -.62, -.62), .13, .09, X, Y), ((s * .92, -.62, -.10), .20, .13, X, Y), ((s * .92, -.60, .26), .21, .14, X, Y)], "cuir_clair", 7, "cuir_i")
        rod(b, (s * .92, -.60, .24), (s * .96, -.58, .74), .065, "bois_i", sides=6)
        rod(b, (s * .96, -.58, .74), (s * .97, -.58, .86), .10, "laiton_i" if s < 0 else "acier_i", sides=6)
    return b.finish("twin_belt")


def watcher_vest():
    """Le gilet du veilleur : matelassé en losanges, col haut, une lanterne éteinte à l'épaule."""
    b = Builder()
    rows = [(-.95, .56), (-.55, .60), (-.15, .66), (.25, .74), (.62, .78), (.90, .56)]
    for r, ((z0, w0), (z1, w1)) in enumerate(zip(rows, rows[1:])):
        for k in range(6):
            u0, u1 = -1 + k / 3, -1 + (k + 1) / 3
            def at(u, z, w, puff=0):
                return Vector((u * w, -.34 * math.cos(u * 1.35) - puff, z))
            corners = [at(u0, z0, w0), at(u1, z0, w0), at(u1, z1, w1), at(u0, z1, w1)]
            top = at((u0 + u1) / 2, (z0 + z1) / 2, (w0 + w1) / 2, .10)
            for i in range(4):
                b.face([corners[i], corners[(i + 1) % 4], top], "ombre_claire" if (i + r) % 2 else "encre")
    prism(b, [Vector((x, 0, z)) for x, z in [(-.56, -.95), (.56, -.95), (.78, .62), (.56, .90), (-.56, .90), (-.78, .62)]], Vector((0, .30, 0)), "ombre_i")
    for s in (-1, 1):
        hull(b, [((s * .66, .05, .84), .16, .30, X, Y), ((s * .96, .05, .58), .18, .28, X, Y), ((s * 1.06, .05, .30), .16, .24, X, Y)], "cuir_i", 8, "cuir_clair")
        prism(b, [Vector((s * .10, -.36, .86)), Vector((s * .50, -.26, .90)), Vector((s * .40, -.14, 1.24)), Vector((s * .16, -.24, 1.20))], Vector((0, .08, 0)), "cuir_clair")
    for z in (-.72, -.32, .08, .48):
        rod(b, (0, -.50, z), (0, -.38, z), .06, "laiton_i", sides=6)
    cylinder(b, -.62, -.46, .28, .60, .12, "laiton_i", segments=6)
    cylinder(b, -.62, -.47, .33, .53, .135, "flamme_i", segments=6)
    return b.finish("watcher_vest")


def grudge_necklace():
    """Des petits objets rancuniers enfilés sur un cordon : clou tordu, dent, bouton, éclat."""
    b = Builder()
    n = 26
    cord = [Vector((math.sin(math.tau * k / n) * .98, 0, .30 + math.cos(math.tau * k / n) * (.92 if math.cos(math.tau * k / n) > 0 else 1.05))) for k in range(n + 1)]
    for p, q in zip(cord, cord[1:]):
        rod(b, p, q, .045, "cuir_clair", sides=5)
    def bead(angle, mat, r=.10):
        x, z = math.sin(angle) * .98, .30 + math.cos(angle) * 1.05
        hull(b, [((x, 0, z - r), r * .5, r * .5, X, Y), ((x, 0, z), r, r, X, Y), ((x, 0, z + r), r * .5, r * .5, X, Y)], mat, 7)
    for a in (1.95, 2.25, 2.88, 3.40, 4.03, 4.33):
        bead(a, "coeur" if a in (2.25, 4.03) else "bois_i")
    hull(b, [((-.42, -.06, -.62), .10, .08, X, Y), ((-.46, -.06, -.90), .09, .07, X, Y), ((-.38, -.06, -1.22), .02, .02, X, Y)], "craie", 6)
    rod(b, (.42, -.06, -.60), (.44, -.06, -.98), .055, "acier_sombre", sides=5)
    rod(b, (.44, -.06, -.98), (.60, -.06, -1.16), .05, "acier_sombre", r1=.01, sides=5)
    rod(b, (.42, -.12, -.58), (.42, -.0, -.58), .12, "acier_i", sides=6)
    hull(b, [((0, -.08, -.70), .05, .04, X, Y), ((0, -.10, -.92), .22, .13, X, Y), ((0, -.10, -1.12), .20, .12, X, Y), ((0, -.08, -1.46), .02, .02, X, Y)], "verre_rouge", 6, "hexagone")
    ring_band(b, -.72, .06, .05, .08, "laiton_i", (0, -.08), 6, .03)
    return b.finish("grudge_necklace")


def thorn_gloves():
    """Une paire de gants renforcés, des épines sur le dos de la main."""
    b = Builder()
    for s in (-1, 1):
        dx, dz, dy = s * .55, .05 * s, .12 * s
        hull(b, [((dx, dy, dz - 1.05), .36, .24, X, Y), ((dx, dy, dz - .55), .27, .19, X, Y), ((dx, dy, dz - .40), .26, .17, X, Y), ((dx, dy, dz - .05), .37, .18, X, Y), ((dx, dy, dz + .20), .36, .16, X, Y)], "cuir_i", 9, "cuir_clair")
        ring_band(b, dz - .92, .345, .23, .14, "acier_sombre", (dx, dy), 9, .035)
        ring_band(b, dz - .47, .265, .18, .08, "acier_i", (dx, dy), 9, .03)
        for k in range(4):
            x = dx + (k - 1.5) * .18
            top = dz + (.66, .78, .76, .58)[k if s > 0 else 3 - k]
            rod(b, (x, dy, dz + .14), (x + (k - 1.5) * .03, dy - .02, top), .092, "cuir_clair" if k % 2 else "cuir_i", r1=.07, sides=6)
        rod(b, (dx - s * .30, dy - .04, dz - .16), (dx - s * .56, dy - .10, dz + .26), .10, "cuir_clair", r1=.07, sides=6)
        for x, z, l in ((-.18, .12, .30), (.0, .16, .36), (.18, .12, .30), (-.10, -.12, .26), (.12, -.12, .26), (0, -.72, .28)):
            rod(b, (dx + x, dy - .13, dz + z), (dx + x * 1.5, dy - .13 - l, dz + z + .16), .065, "acier_i", r1=.004, sides=5)
    return b.finish("thorn_gloves")


def stalker_hat():
    """Un chapeau à large bord rabattu, des brins d'herbe dans le ruban."""
    b = Builder()
    n = 14
    inner = [Vector((math.cos(math.tau * k / n) * .56, math.sin(math.tau * k / n) * .52, 0)) for k in range(n)]
    outer = [Vector((math.cos(math.tau * k / n) * 1.30, math.sin(math.tau * k / n) * 1.05, -.16 + .20 * math.cos(2 * math.tau * k / n) + (.05 if k % 2 else -.04))) for k in range(n)]
    for k in range(n):
        j = (k + 1) % n
        prism(b, [inner[k], inner[j], outer[j], outer[k]], Vector((0, 0, .06)), "cuir_clair" if k % 3 == 0 else "cuir_i")
    hull(b, [((0, 0, 0), .58, .54, X, Y), ((.02, 0, .34), .53, .49, X, Y), ((.07, 0, .70), .44, .40, X, Y), ((.16, 0, .90), .24, .20, X, Y)], "cuir_i", 11, "cuir_clair")
    ring_band(b, .15, .55, .51, .18, "ruban", (0, 0), 11, .05)
    for k, (x, l, lean) in enumerate(((.30, .95, .34), (.38, .78, .50), (.24, .70, .16), (.42, .60, .70))):
        rod(b, (x, -.52, .12), (x + lean, -.56, .12 + l), .035, "herbe_i" if k % 2 else "racine", r1=.012, sides=4)
        hull(b, [((x + lean * .8, -.55, .12 + l * .8), .03, .03, X, Y), ((x + lean, -.56, .12 + l), .07, .05, X, Y), ((x + lean * 1.2, -.57, .12 + l * 1.2), .01, .01, X, Y)], "fromage", 5)
    return b.finish("stalker_hat")


def leech_earring():
    """Une boucle d'argent dont la goutte rouge a l'air de boire."""
    b = Builder()
    n = 20
    ring = [Vector((math.sin(math.tau * k / n) * .52, 0, .78 + math.cos(math.tau * k / n) * .52)) for k in range(1, n)]
    for p, q in zip(ring, ring[1:]):
        rod(b, p, q, .06, "acier_i", sides=6)
    hull(b, [((0, 0, .20), .07, .07, X, Y), ((0, 0, .06), .17, .17, X, Y), ((0, 0, -.04), .10, .10, X, Y)], "acier_i", 8)
    hull(b, [((0, 0, -.02), .06, .06, X, Y), ((0, 0, -.34), .30, .26, X, Y), ((0, 0, -.70), .46, .38, X, Y), ((0, 0, -1.00), .38, .32, X, Y), ((0, 0, -1.20), .10, .08, X, Y)], "verre_rouge", 9, "hexagone")
    for k in range(4):
        a = math.tau * (k + .5) / 4
        rod(b, (math.cos(a) * .10, math.sin(a) * .10, .02), (math.cos(a) * .36, math.sin(a) * .32, -.42), .045, "acier_i", r1=.03, sides=5)
        rod(b, (math.cos(a) * .36, math.sin(a) * .32, -.42), (math.cos(a) * .44, math.sin(a) * .38, -.66), .03, "acier_i", r1=.004, sides=5)
    return b.finish("leech_earring")


def chase_breeches():
    """Des braies serrées au mollet, genoux renforcés, une corde de rappel à la taille."""
    b = Builder()
    hull(b, [((0, 0, .98), .58, .34, X, Y), ((0, 0, .70), .62, .36, X, Y), ((0, 0, .40), .66, .38, X, Y)], "ombre_claire", 10, "encre")
    ring_band(b, .92, .58, .34, .14, "cuir_i", (0, 0), 10, .04)
    buckle(b, 0, -.42, .92, .13, .11)
    for s in (-1, 1):
        hull(b, [((s * .33, 0, .50), .34, .35, X, Y), ((s * .40, -.03, .05), .31, .31, X, Y), ((s * .46, -.05, -.32), .24, .25, X, Y), ((s * .48, .02, -.72), .22, .23, X, Y), ((s * .50, .03, -1.08), .16, .17, X, Y)], "ombre_claire", 9, "encre")
        hull(b, [((s * .45, -.24, -.10), .13, .05, X, Y), ((s * .455, -.31, -.28), .20, .07, X, Y), ((s * .47, -.25, -.50), .12, .05, X, Y)], "cuir_clair", 7, "cuir_i")
        for z in (-.62, -.76, -.90):
            ring_band(b, z, .225 + (z + .72) * .12, .235 + (z + .72) * .12, .06, "cuir_clair", (s * .49, .02), 9, .025)
    for k in range(3):
        a = [Vector((.62 + math.cos(math.tau * i / 10) * .15, -.32 - k * .03, .52 - k * .05 + math.sin(math.tau * i / 10) * .24)) for i in range(11)]
        for p, q in zip(a, a[1:]):
            rod(b, p, q, .035, "sable_clair", sides=4)
    return b.finish("chase_breeches")


def goat_cheese():
    b = Builder()
    box(b, -1.15, -.80, -.14, 1.15, .80, 0, "bois_i")
    # Une petite tomme entamée, sa part posée devant.
    ring = [Vector((math.cos(a) * .72 - .15, math.sin(a) * .60 + .14, 0)) for a in (.15 + k / 12 * (math.tau - 1.0) for k in range(13))]
    prism(b, ring + [Vector((-.15, .14, 0))], Vector((0, 0, .58)), "craie")
    prism(b, [Vector((p.x * .97, p.y * .97, .58)) for p in ring] + [Vector((-.15, .14, .58))], Vector((0, 0, .03)), "mie")
    prism(b, [Vector((.30, -.62, 0)), Vector((1.0, -.42, 0)), Vector((.92, -.02, 0))], Vector((0, 0, .54)), "fromage")
    for x, y in ((-.75, -.55), (-.55, -.62), (-.35, -.58)):
        rod(b, (x, y, .02), (x + .16, y + .12, .10), .045, "herbe_i", r1=.01, sides=5)
    return b.finish("goat_cheese")


def honey_jar():
    b = Builder()
    for (z0, r0), (z1, r1) in zip([(0, .52), (.18, .66), (.86, .62)], [(.18, .66), (.86, .62), (1.05, .46)]):
        cylinder(b, 0, 0, z0, z1, r0, "coeur_clair", segments=10, top_radius=r1)
    cylinder(b, 0, 0, 1.05, 1.22, .48, "coeur", segments=10)
    cylinder(b, 0, 0, 1.20, 1.34, .58, "page", segments=12, top_radius=.52)
    cylinder(b, 0, 0, 1.10, 1.21, .70, "page", segments=12, top_radius=.56)
    cylinder(b, 0, 0, 1.19, 1.25, .545, "ruban", segments=12)
    box(b, -.32, -.70, .34, .32, -.58, .72, "etiquette")
    # La cuillère à miel, posée contre.
    rod(b, (.62, -.62, .10), (1.02, -.30, 1.25), .045, "bois_i", sides=6)
    for k in range(4):
        t = k * .075
        cylinder(b, .62 + t * .35, -.62 + t * .28, .02 + k * .085, .075 + k * .085, .15 - abs(k - 1.5) * .02, "bois_i", segments=8)
    return b.finish("honey_jar")


def apple_basket():
    b = Builder()
    for (z0, r0), (z1, r1) in zip([(0, .62), (.24, .72), (.48, .82)], [(.24, .74), (.48, .84), (.70, .92)]):
        cylinder(b, 0, 0, z0, z1, r0, "bois_i", segments=14, top_radius=r1)
        cylinder(b, 0, 0, z1 - .04, z1 + .02, r1 + .035, "liege", segments=14)
    arc = [Vector((math.cos(a) * .90, 0, .66 + math.sin(a) * .92)) for a in (k / 10 * math.pi for k in range(11))]
    for p, q in zip(arc, arc[1:]):
        rod(b, p, q, .055, "liege", sides=6)
    for k, (x, y, z) in enumerate(((-.42, -.40, .80), (.05, -.50, .82), (.48, -.32, .80), (-.55, .10, .80), (.55, .16, .80), (-.12, -.06, 1.02), (.32, .06, 1.0), (-.2, .45, .82), (.25, .48, .82))):
        mat = "herbe_i" if k % 3 == 1 else "verre_rouge"
        cylinder(b, x, y, z - .20, z, .15, mat, segments=9, top_radius=.25)
        cylinder(b, x, y, z, z + .19, .25, mat, segments=9, top_radius=.11)
        rod(b, (x, y, z + .15), (x + .03, y, z + .30), .018, "cuir_i", sides=5)
    return b.finish("apple_basket")


import generer_flore as flore  # noqa: E402


def plant(name, build):
    return lambda: build().finish(name)


def fishing_rod(name, wood, ring, joints, reel=False):
    """Une canne, en travers de l'image : poignée liée, anneaux, fil et bouchon."""
    b = Builder()
    pts = [Vector((-1.25 + k * 2.5 / joints, 0, -1.15 + (k / joints) ** 1.25 * 2.35)) for k in range(joints + 1)]
    for k, (p, q) in enumerate(zip(pts, pts[1:])):
        rod(b, p, q, .085 - .060 * k / joints, wood, r1=.085 - .060 * (k + 1) / joints, sides=7)
        if k:
            rod(b, p - (q - p) * .06, p + (q - p) * .06, .110 - .062 * k / joints, ring, sides=7)
    d = (pts[1] - pts[0]).normalized()
    rod(b, pts[0] - d * .10, pts[0] + d * .52, .118, "cuir_i", sides=8)
    if reel:
        at = pts[0] + d * .72
        rod(b, at + Vector((.05, -.10, -.20)), at + Vector((.05, .12, -.20)), .20, ring, sides=10)
        rod(b, at + Vector((.05, -.16, -.20)), at + Vector((.17, -.16, -.32)), .030, "acier_i", sides=5)
    tip = pts[-1]
    rod(b, tip, (.92, 0, -.55), .012, "craie", sides=4)
    cylinder(b, .92, 0, -.80, -.62, .10, "craie", segments=8, top_radius=.13)
    cylinder(b, .92, 0, -.62, -.44, .13, "ruban", segments=8, top_radius=.03)
    rod(b, (.92, 0, -.80), (.92, 0, -1.02), .012, "acier_i", sides=4)
    return b.finish(name)


def combava_fish():
    """Le poisson au combava : un filet grillé, du riz jaune, un quartier vert."""
    b = Builder()
    cylinder(b, 0, 0, 0, .12, .95, "bois_i", segments=16, top_radius=1.25)
    cylinder(b, 0, 0, .10, .14, 1.12, "cuir_clair", segments=16)
    rng = random.Random(8)
    for k in range(16):
        a, r = k * 2.4, .085 * k ** .75
        flore.crown(b, Vector((-.45 + math.cos(a) * r, .28 + math.sin(a) * r, .24)), .17, ("huile", "coeur_clair"), rng, .7)
    pts = [(-.80, -.10), (-.50, .20), (.35, .24), (.95, .06), (.95, -.08), (.35, -.26), (-.50, -.24)]
    prism(b, [Vector((x + .05, y - .42, .15)) for x, y in pts], Vector((0, 0, .20)), "coeur")
    for i in range(5):
        rod(b, (-.42 + i * .28, -.62, .355), (-.30 + i * .28, -.24, .355), .022, "croute", sides=4)
    flore.knobbly(b, Vector((.62, .42, .30)), .24, rng)
    return b.finish("combava_fish")


decor.PALETTE.update({
    "legine": ((.13, .15, .20), .4), "legine_v": ((.52, .56, .62), .35), "doree": ((.80, .48, .08), .3), "doree_dos": ((.46, .17, .03), .4),
    "lune_p": ((.72, .80, .92), .25), "lune_dos": ((.18, .28, .52), .35), "chitte": ((.36, .37, .22), .45), "chitte_dos": ((.10, .13, .09), .5), "roc": ((.24, .20, .22), .8), "roc_dos": ((.11, .10, .13), .9),
})

# La camelote : ce que les vaincus avaient sur eux, et dont personne ne veut.
decor.PALETTE.update({"rouille_i": ((.30, .115, .045), .9), "poil_i": ((.23, .20, .18), 1.0), "poil_clair_i": ((.36, .32, .28), 1.0), "laine_i": ((.36, .30, .22), 1.0), "laine_raye": ((.33, .07, .07), 1.0),
                      "dent_i": ((.55, .45, .20), .7), "carie": ((.10, .055, .03), .9), "coque": ((.20, .13, .27), .4), "coque_claire": ((.31, .21, .38), .4), "terne": ((.20, .27, .25), .7), "terne_clair": ((.29, .36, .32), .7)})


def matted_tuft():
    b, rng = Builder(), random.Random(3)
    # Une pelote : des mèches courtes et courbes qui partent de partout, toutes un peu couchées du même côté.
    for k in range(120):
        way = Vector((rng.gauss(0, 1), rng.gauss(0, .8) - .3, rng.gauss(0, 1))).normalized()
        foot, mid = way * .35, way * rng.uniform(.68, .82)
        tip = mid + (way * .35 + Vector((.55, 0, -.45))) * rng.uniform(.35, .62)
        fur = "poil_clair_i" if k % 4 == 0 else "poil_i"
        rod(b, foot, mid, .20, fur, r1=.15, sides=5)
        rod(b, mid - way * .04, tip, .15, fur, r1=.015, sides=5)
    rod(b, (-.75, -.38, -.50), (.70, -.42, .10), .05, "bois_i", r1=.025, sides=5)
    rod(b, (.18, -.44, -.12), (.42, -.50, .36), .035, "bois_i", r1=.015, sides=5)
    return b.finish("matted_tuft")


def chipped_claw():
    b = Builder()
    path = [((-.62, 0, .70), .40), ((-.40, 0, .28), .37), ((-.05, 0, -.10), .29), ((.32, 0, -.36), .20), ((.62, 0, -.45), .13)]
    hull(b, [(p, r, r * .72, (.72, 0, .70), Y) for p, r in path], "acier_sombre", 8)
    hull(b, [((-.86, 0, 1.0), .30, .24, (.72, 0, .70), Y), ((-.62, 0, .70), .47, .38, (.72, 0, .70), Y), ((-.52, 0, .52), .42, .33, (.72, 0, .70), Y)], "poil_i", 8, "poil_clair_i")
    # Le bout, parti sans elle.
    hull(b, [((.92, -.05, -.66), .10, .08, (.6, 0, .8), Y), ((1.18, -.05, -.62), .015, .015, (.6, 0, .8), Y)], "acier_sombre", 6)
    return b.finish("chipped_claw")


def goblin_spoon():
    b = Builder()
    for p, q in (((0, 0, -.30), (.06, 0, .25)), ((.06, 0, .25), (.42, 0, .58)), ((.42, 0, .58), (.24, 0, 1.15))):
        rod(b, p, q, .075, "acier_i", sides=6)
    cylinder(b, .23, 0, 1.12, 1.24, .13, "acier_i", segments=7)
    hull(b, [((0, 0, -1.28), .10, .06, X, Y), ((0, .06, -1.05), .36, .12, X, Y), ((0, .08, -.75), .44, .15, X, Y), ((0, .05, -.45), .28, .11, X, Y), ((0, 0, -.25), .09, .07, X, Y)], "acier_i", 10, "acier_sombre")
    hull(b, [((0, -.075, -1.10), .20, .02, X, Y), ((0, -.09, -.78), .30, .02, X, Y), ((0, -.075, -.50), .16, .02, X, Y)], "acier_sombre", 8)
    return b.finish("goblin_spoon")


def odd_button():
    b = Builder()
    hull(b, [((0, .16, 0), 1.0, 1.0, X, Z), ((0, -.06, 0), 1.06, 1.06, X, Z), ((0, -.17, 0), .93, .93, X, Z)], "coeur", 14, "coeur_clair")
    hull(b, [((0, -.175, 0), .70, .70, X, Z), ((0, -.19, 0), .66, .66, X, Z)], "bois_i", 14)
    for x, z in ((-.24, .22), (.24, .22), (-.24, -.22), (.24, -.22)):
        hull(b, [((x, -.18, z), .12, .12, X, Z), ((x, -.215, z), .12, .12, X, Z)], "encre", 8)
    rod(b, (-.24, -.23, .22), (.24, -.23, -.22), .055, "ruban", sides=5)
    rod(b, (.24, -.25, -.22), (.52, -.34, -.92), .045, "ruban", sides=5)
    return b.finish("odd_button")


def holey_sock():
    b = Builder()
    leg = [((-.28, 0, 1.10), .40, .28), ((-.28, 0, .80), .37, .27), ((-.27, 0, .45), .36, .26), ((-.26, 0, .10), .36, .26), ((-.24, 0, -.25), .40, .29)]
    for i, (low, high) in enumerate(zip(leg, leg[1:])):
        hull(b, [(p, rx, ry, X, Y) for p, rx, ry in (low, high)], "laine_raye" if i % 2 == 0 else "laine_i", 10)
    foot = [((-.40, 0, -.50), .44, .30), ((-.02, 0, -.72), .40, .29), ((.42, 0, -.82), .34, .27), ((.80, 0, -.84), .27, .22), ((1.02, 0, -.84), .10, .09)]
    hull(b, [((-.24, 0, -.25), .40, .29, X, Y), ((-.30, 0, -.52), .46, .30, (.92, 0, -.38), Y)] + [(p, rx, ry, (.25, 0, .97), Y) for p, rx, ry in foot[1:]], "laine_i", 10, "laine_i")
    hull(b, [((-.28, 0, 1.08), .44, .32, X, Y), ((-.28, 0, 1.24), .44, .32, X, Y)], "laine_raye", 10)
    # Les trous, et l'orteil qui n'y est plus.
    for x, z, r in ((-.20, .30, .13), (.30, -.72, .16), (.66, -.86, .09)):
        hull(b, [((x, -.265, z), r, r * .85, X, Z), ((x, -.31, z), r, r * .85, X, Z)], "encre", 7)
    return b.finish("holey_sock")


def loaded_die():
    b = Builder()
    s = .78
    hull(b, [((0, 0, -s), s * .90, s * .90, (.707, .707, 0), (-.707, .707, 0)), ((0, 0, -s * .86), s * 1.38, s * 1.38, (.707, .707, 0), (-.707, .707, 0)), ((0, 0, s * .86), s * 1.38, s * 1.38, (.707, .707, 0), (-.707, .707, 0)), ((0, 0, s), s * .90, s * .90, (.707, .707, 0), (-.707, .707, 0))], "craie", 4)
    f = s * 1.38 * .707
    def pip(center, u, v):
        hull(b, [(Vector(center) - Vector(u).cross(Vector(v)) * .0, .13, .13, u, v), (Vector(center) + Vector(center).normalized() * .025, .13, .13, u, v)], "encre", 8)
    for x in (-.36, .36):
        for z in (-.46, 0, .46):
            pip((x, -f - .005, z), X, Z)
    for y, z in ((-.34, .36), (0, 0), (.34, -.36)):
        pip((f + .005, y, z), Y, Z)
    pip((0, 0, s + .01), X, Y)
    return b.finish("loaded_die")


def shell_shard():
    b = Builder()
    edge = [(-.95, -.30), (-.70, .45), (-.10, .95), (.25, .62), (.62, .85), (.98, .20), (.60, -.10), (.78, -.55), (.10, -.85), (-.25, -.52), (-.62, -.80)]
    hub = Vector((0, -.42, .05))
    front = [Vector((x, 0, z)) for x, z in edge]
    back = [Vector((x * .94, .14, z * .94)) for x, z in edge]
    n = len(edge)
    for k in range(n):
        j = (k + 1) % n
        mid_a, mid_b = front[k] * .55 + Vector((0, -.30, 0)), front[j] * .55 + Vector((0, -.30, 0))
        b.face([front[k], front[j], mid_b, mid_a], "coque" if k % 3 else "coque_claire")
        b.face([mid_a, mid_b, hub], "coque_claire" if k % 2 else "coque")
        b.face([back[j], back[k], Vector((0, -.22, .05))], "encre")
        b.face([front[j], front[k], back[k], back[j]], "page")
    return b.finish("shell_shard")


def rusty_buckle():
    b = Builder()
    n = 8
    pts = [Vector((math.cos(math.tau * (k + .5) / n) * 1.02, 0, math.sin(math.tau * (k + .5) / n) * .92)) for k in range(n)]
    for k in range(n):
        rod(b, pts[k], pts[(k + 1) % n], .16, "rouille_i", sides=6)
    rod(b, (0, 0, -.86), (0, 0, .86), .09, "acier_sombre", sides=6)
    rod(b, (0, -.08, .05), (1.12, -.20, .12), .075, "rouille_i", r1=.05, sides=6)
    hull(b, [((-1.35, .06, -.30), .05, .09, Z, Y), ((-1.30, .06, 0), .40, .10, Z, Y), ((-.55, .04, .02), .46, .10, Z, Y), ((.06, .02, .02), .46, .10, Z, Y)], "cuir_i", 8, "cuir_clair")
    return b.finish("rusty_buckle")


def rotten_tooth():
    b = Builder()
    hull(b, [((0, 0, -.10), .60, .46, X, Y), ((0, 0, .25), .76, .58, X, Y), ((0, 0, .72), .78, .60, X, Y), ((0, 0, .98), .58, .44, X, Y), ((0, 0, .90), .24, .18, X, Y)], "dent_i", 9)
    for s, low in ((-1, -1.10), (1, -.82)):
        hull(b, [((s * .30, 0, -.02), .30, .34, X, Y), ((s * .38, 0, -.50), .22, .24, X, Y), ((s * .30, 0, low), .05, .05, X, Y)], "dent_i", 7)
    hull(b, [((.26, -.50, .46), .24, .30, X, Z), ((.26, -.63, .48), .19, .24, X, Z)], "carie", 7)
    hull(b, [((-.34, -.46, .74), .12, .10, X, Z), ((-.34, -.58, .74), .09, .08, X, Z)], "carie", 6)
    return b.finish("rotten_tooth")


def dull_scale():
    """Une écaille en écusson : deux pentes et une arête, avec sa voisine qui dépasse derrière."""
    b = Builder()
    outline = [(0, 1.05), (.70, .85), (.86, .15), (.55, -.60), (0, -1.15), (-.55, -.60), (-.86, .15), (-.70, .85)]
    for dx, dy, dz, k, near, far in ((.42, .22, .20, .86, "acier_sombre", "terne"), (0, 0, 0, 1.0, "terne_clair", "terne")):
        at = Vector((dx, dy, dz))
        edge = [at + Vector((x * k, 0, z * k)) for x, z in outline]
        top, low = at + Vector((0, -.26, .55)) * k, at + Vector((0, -.26, -.45)) * k
        rows = [[top, edge[0], edge[1]], [top, edge[1], edge[2]], [top, edge[2], low], [low, edge[2], edge[3]], [low, edge[3], edge[4]], [low, edge[4], edge[5]], [low, edge[5], edge[6]], [top, low, edge[6]], [top, edge[6], edge[7]], [top, edge[7], edge[0]]]
        for i, row in enumerate(rows):
            b.face(list(reversed(row)), near if i >= 5 else far)
        back = [p + Vector((0, .12, 0)) for p in edge]
        for i in range(8):
            j = (i + 1) % 8
            b.face([edge[i], edge[j], back[j], back[i]], "acier_sombre")
        b.face(back, "acier_sombre")
    return b.finish("dull_scale")


def almost_gem():
    b, rng = Builder(), random.Random(8)
    rings = []
    for z, r in ((-.72, .45), (-.45, .88), (.05, 1.02), (.45, .78), (.74, .36)):
        rings.append(((rng.uniform(-.06, .06), 0, z), r * rng.uniform(.9, 1.08), r * .8, X, Y))
    hull(b, rings, "roc", 9)
    for x, z, r in ((-.28, .20, .30), (.34, -.14, .20)):
        hull(b, [((x, -.55, z), r, r, X, Z), ((x, -.90, z), r * .8, r * .8, X, Z), ((x, -1.05, z), .04, .04, X, Z)], "verre_vert", 6, "terne_clair")
    return b.finish("almost_gem")


ITEMS = {
    "matted_tuft": (matted_tuft, (-10, 0, 12), 3.0),
    "chipped_claw": (chipped_claw, (-6, 0, 14), 3.1),
    "goblin_spoon": (goblin_spoon, (-6, -28, 14), 3.2),
    "odd_button": (odd_button, (-14, 0, 20), 3.0),
    "holey_sock": (holey_sock, (-6, 0, 12), 3.2),
    "loaded_die": (loaded_die, (-26, 0, 30), 3.1),
    "shell_shard": (shell_shard, (-8, 0, 16), 2.9),
    "rusty_buckle": (rusty_buckle, (-12, -14, 18), 3.3),
    "rotten_tooth": (rotten_tooth, (-8, 12, 16), 2.9),
    "dull_scale": (dull_scale, (-10, 14, 20), 3.0),
    "almost_gem": (almost_gem, (-8, 0, 14), 2.9),
    "goat_cheese": (goat_cheese, (-32, 0, 16), 2.9),
    "honey_jar": (honey_jar, (-14, 0, 14), 2.9),
    "apple_basket": (apple_basket, (-22, 0, 12), 3.1),
    "messenger_boots": (messenger_boots, (-12, 0, 16), 3.0),
    "twin_belt": (twin_belt, (-30, 0, 10), 3.0),
    "watcher_vest": (watcher_vest, (-4, 0, 16), 3.0),
    "grudge_necklace": (grudge_necklace, (-4, 0, 10), 3.3),
    "thorn_gloves": (thorn_gloves, (-6, 0, 12), 2.9),
    "stalker_hat": (stalker_hat, (-24, 0, 14), 3.2),
    "leech_earring": (leech_earring, (-6, 0, 20), 3.1),
    "chase_breeches": (chase_breeches, (-6, 0, 18), 2.8),
    "crude_bow": (weapon(armes.rough_bow), (-90, -38, 0), 1.85),
    "patched_bow": (weapon(armes.patched_bow), (-90, -38, 0), 1.85),
    "gnarled_staff": (weapon(armes.gnarled_staff), (0, -40, 0), 1.95),
    "flint_knife": (weapon(armes.flint_knife), (0, -34, 0), .95),
    "bark_shield": (weapon(armes.bark_shield), (6, 0, 26), 1.15),
    "braced_bow": (weapon(armes.braced_bow), (-90, -38, 0), 1.85),
    "ash_bow": (weapon(armes.ash_bow), (-90, -38, 0), 2.0),
    "shod_staff": (weapon(armes.shod_staff), (0, -40, 0), 1.95),
    "wayfarer_staff": (weapon(armes.wayfarer_staff), (0, -40, 0), 2.05),
    "bound_flint": (weapon(armes.bound_flint), (0, -34, 0), .98),
    "huntsman_knife": (weapon(armes.huntsman_knife), (0, -34, 0), 1.0),
    "hide_shield": (weapon(armes.hide_shield), (6, 0, 26), 1.15),
    "traveller_shield": (weapon(armes.traveller_shield), (6, 0, 26), 1.15),
    "rusty_dagger": (weapon(armes.rusty_dagger), (0, -34, 0), .95),
    "notched_axe": (weapon(armes.notched_axe), (0, -32, 0), 1.6),
    "dented_shield": (weapon(armes.dented_shield), (6, 0, 26), 1.2),
    "guard_spear": (stout(armes.spear), (0, -40, 0), 2.35),
    "hardened_stake": (stout(armes.hardened_stake), (0, -40, 0), 2.2),
    "flint_spear": (stout(armes.flint_spear), (0, -40, 0), 2.25),
    "boar_spear": (stout(armes.boar_spear), (0, -40, 0), 2.35),
    "mending_kit": (mending_kit, (-8, 0, 14), 2.9),
    "mill_tally": (tally, (-6, 8, 24), 3.6),
    "miner_helmets": (helmets, (-14, 0, 16), 3.7),
    "garrison_register": (register, (-46, 0, 14), 3.6),
    "lamp_token": (lamp_token, (-10, 0, 24), 2.9),
    "rain_receipt": (rain_receipt, (-6, 0, 16), 3.5),
    "roach": (lambda: fish("roach", "gardon", "gardon_dos", "nageoire", 2.3, .44), (-8, 0, 14), 3.1),
    "perch": (lambda: fish("perch", "perche", "perche_dos", "nageoire", 2.3, .52, bars=3), (-8, 0, 14), 3.1),
    "trout": (lambda: fish("trout", "truite", "truite_dos", "truite_dos", 2.6, .42, dots=16), (-8, 0, 14), 3.2),
    "carp": (lambda: fish("carp", "carpe", "carpe_dos", "carpe_dos", 2.4, .68, whiskers=1), (-8, 0, 14), 3.2),
    "eel": (lambda: fish("eel", "anguille_v", "anguille", "anguille", 2.9, .20, snake=.34), (-8, 0, 14), 3.3),
    "pike": (lambda: fish("pike", "brochet", "brochet_dos", "nageoire", 2.9, .36, bars=3, snout=.06), (-8, 0, 14), 3.4),
    "char": (lambda: fish("char", "omble", "omble_dos", "lune", 2.5, .42), (-8, 0, 14), 3.2),
    "old_whiskers": (lambda: fish("old_whiskers", "moustachu_v", "moustachu", "moustachu", 2.7, .60, snout=.30, whiskers=2), (-8, 0, 14), 3.5),
    "fish_skewer": (skewer, (-22, 0, 16), 3.3),
    "eel_stew": (eel_stew, (-34, 0, 12), 2.7),
    "smoked_fish": (smoked_fish, (-46, 0, 18), 3.1),
    "small_blade": (small_blade, (0, 24, 10), 3.1),
    "root_soup": (root_soup, (-34, 0, 12), 2.9),
    "ale_bread": (ale_bread, (-34, 0, 22), 3.1),
    "road_feast": (road_feast, (-36, 0, 14), 3.4),
    "tonic": (tonic, (-10, 10, 16), 2.7),
    "strong_potion": (strong_potion, (-10, -8, 10), 2.9),
    "vigor_elixir": (vigor_elixir, (-8, 12, 20), 3.0),
    "banded_vest": (banded_vest, (-4, 0, 16), 2.9),
    "moon_charm": (moon_charm, (-4, 6, 14), 3.6),
    "bark_crown": (bark_crown, (-24, 0, 12), 3.2),
    "amber_drop": (amber_drop, (-4, 0, 12), 3.5),
    "grin_fang": (grin_fang, (-4, 0, 16), 3.4),
    "storm_earring": (storm_earring, (-4, 0, 14), 3.2),
    "shadow_cloak": (shadow_cloak, (-4, 0, 14), 3.0),
    "heartwood": (heartwood, (-20, 0, 4), 3.1),
    "vital_herb": (plant("vital_herb", lambda: flore.bunch(("ayapana", "ayapana_clair"), "ayapana_fleur")), (-6, 0, 0), 3.0),
    "geranium": (plant("geranium", flore.geranium_sprig), (-4, 0, 0), 2.9),
    "bitter_root": (plant("bitter_root", flore.curcuma_root), (-8, 0, 8), 2.9),
    "mist_flower": (plant("mist_flower", flore.faham_sprig), (-4, 0, 0), 2.9),
    "plant_fiber": (plant("plant_fiber", flore.vacoa_bundle), (-26, 0, 26), 2.7),
    "goyavier": (plant("goyavier", lambda: flore.berries(6, "goyavier", .34)), (-6, 0, 0), 3.1),
    "letchi": (plant("letchi", flore.letchis), (-6, 0, 0), 3.2),
    "combava": (plant("combava", flore.combavas), (-10, 0, 0), 2.8),
    "vanilla_pod": (plant("vanilla_pod", flore.vanilla), (-8, 34, 14), 3.4),
    "geranium_oil": (plant("geranium_oil", flore.essence), (-10, 8, 0), 2.4),
    "earthworm": (plant("earthworm", flore.worms), (-24, 0, 0), 3.0),
    "combava_fish": (combava_fish, (-40, 0, 10), 3.1),
    "rod_bamboo": (lambda: fishing_rod("rod_bamboo", "racine", "herbe_i", 6), (-6, 0, 16), 3.3),
    "rod_tamarin": (lambda: fishing_rod("rod_tamarin", "coeur", "laiton_i", 7), (-6, 0, 16), 3.3),
    "rod_master": (lambda: fishing_rod("rod_master", "ombre_claire", "lune", 8, reel=True), (-6, 0, 16), 3.3),
    "golden_goby": (lambda: fish("golden_goby", "doree", "doree_dos", "coeur_clair", 2.1, .50, snout=.24), (-8, 0, 14), 2.9),
    "moon_trout": (lambda: fish("moon_trout", "lune_p", "lune_dos", "lune_p", 2.6, .46, dots=9), (-8, 0, 14), 3.3),
    "chitte": (lambda: fish("chitte", "chitte", "chitte_dos", "perche", 2.4, .44, bars=1), (-8, 0, 14), 3.1),
    "stone_grouper": (lambda: fish("stone_grouper", "roc", "roc_dos", "gardon_dos", 2.4, .80, bars=2, snout=.32), (-8, 0, 14), 3.2),
    "black_toothfish": (lambda: fish("black_toothfish", "legine_v", "legine", "legine", 2.8, .52, snout=.26), (-8, 0, 14), 3.6),
}


# Ce qu'on ramasse au combat : ces images-là vont sur des cartes, plus hautes que larges et cerclées de l'hexagone.
CARDS = {"find_branch": (branch, (0, -38, 0), 3.9), "find_sand": (sand, (0, 0, 0), 4.0),
         "lance_thrust": (card_thrust, (0, -32, 0), 3.5), "lance_shaft": (card_shaft, (0, 146, 0), 3.7), "lance_skewer": (card_skewer, (0, -30, 0), 3.7),
         "lance_brace": (card_brace, (0, 0, 0), 4.0), "lance_ring": (card_ring, (0, -58, 0), 4.0), "lance_prepared": (card_prepared, (0, -36, 0), 4.2)}
CARD_ART = os.path.join(OUT, "..", "..", "CardArt")


def hexagon(scene, size, ink="hexagone"):
    """L'hexagone des cartes, derrière l'objet : rougeoyant pour une attaque, bleu pour une garde."""
    r = size * .30
    corners = [Vector((r * math.sin(k * math.pi / 3), 1.2, r * 1.17 * math.cos(k * math.pi / 3))) for k in range(6)]
    b = Builder()
    for a, c in zip(corners, corners[1:] + corners[:1]):
        rod(b, a, c, size * .0045, ink, sides=5)
    b.finish("hexagon")


def backdrop(scene, distance=6):
    """Le halo : bleu au centre, presque noir au bord."""
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, distance, 0), rotation=(math.radians(90), 0, 0))
    plane = bpy.context.object
    mat = bpy.data.materials.new("Halo")
    mat.use_nodes = True
    tree = mat.node_tree
    tree.nodes.clear()
    coord, length, ramp = tree.nodes.new("ShaderNodeTexCoord"), tree.nodes.new("ShaderNodeVectorMath"), tree.nodes.new("ShaderNodeValToRGB")
    light, out = tree.nodes.new("ShaderNodeEmission"), tree.nodes.new("ShaderNodeOutputMaterial")
    length.operation = "LENGTH"
    ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (.011, .042, .125, 1), (.0068, .0095, .024, 1)
    ramp.color_ramp.elements[1].position = 1.0
    scale = tree.nodes.new("ShaderNodeMath")
    scale.operation, scale.inputs[1].default_value = "MULTIPLY", 1 / 2.0
    tree.links.new(coord.outputs["Object"], length.inputs[0])
    tree.links.new(length.outputs["Value"], scale.inputs[0])
    tree.links.new(scale.outputs[0], ramp.inputs[0])
    tree.links.new(ramp.outputs[0], light.inputs[0])
    tree.links.new(light.outputs[0], out.inputs[0])
    plane.data.materials.append(mat)


def draw(name):
    build, tilt, size = ITEMS.get(name) or CARDS[name]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    obj = build()
    if obj.name not in scene.collection.objects:
        scene.collection.objects.link(obj)
    center = sum((Vector(c) for c in obj.bound_box), Vector()) / 8
    turn = Euler([math.radians(-a) for a in tilt]).to_matrix().to_4x4()
    obj.matrix_world = turn @ obj.matrix_world.copy() @ __import__("mathutils").Matrix.Translation(-center)
    backdrop(scene)
    if name in CARDS:
        hexagon(scene, size, "hexagone_garde" if name == "lance_brace" else "hexagone")
    for lamp_name, power, angle, tint in (("Soleil", 4.2, (50, 0, -36), (1, .93, .84)), ("Contre", 5.0, (118, 0, 150), (.35, .62, 1)), ("Face", 1.1, (78, 0, 20), (.7, .8, 1))):
        lamp = bpy.data.lights.new(lamp_name, "SUN")
        lamp.energy, lamp.color, lamp.angle = power, tint, .08
        lamp_obj = bpy.data.objects.new(lamp_name, lamp)
        lamp_obj.rotation_euler = [math.radians(a) for a in angle]
        scene.collection.objects.link(lamp_obj)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    camera.data.type, camera.data.ortho_scale = "ORTHO", size
    camera.location, camera.rotation_euler = (0, -10, 0), (math.radians(90), 0, 0)
    scene.collection.objects.link(camera)
    scene.camera = camera
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 64
    scene.render.resolution_x = scene.render.resolution_y = 512
    scene.view_settings.view_transform = "Standard"
    if name in CARDS:
        scene.render.resolution_x, scene.render.resolution_y = 832, 1216
    scene.render.filepath = os.path.abspath(os.path.join(CARD_ART if name in CARDS else OUT, name + ".png"))
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    asked = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for item in asked or ITEMS:
        draw(item)
