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
    "sable_i": ((.50, .32, .14), 1.0), "sable_clair": ((.72, .52, .28), 1.0), "hexagone": ((.62, .07, .10), 1.0),
})
decor.EMISSIVE["flamme_i"] = 4.0
decor.EMISSIVE["hexagone"] = 1.1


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


ITEMS = {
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
    "mending_kit": (mending_kit, (-8, 0, 14), 2.9),
    "mill_tally": (tally, (-6, 8, 24), 3.6),
    "miner_helmets": (helmets, (-14, 0, 16), 3.7),
    "garrison_register": (register, (-46, 0, 14), 3.6),
    "small_blade": (small_blade, (0, 24, 10), 3.1),
    "root_soup": (root_soup, (-34, 0, 12), 2.9),
    "ale_bread": (ale_bread, (-34, 0, 22), 3.1),
    "road_feast": (road_feast, (-36, 0, 14), 3.4),
    "tonic": (tonic, (-10, 10, 16), 2.7),
    "strong_potion": (strong_potion, (-10, -8, 10), 2.9),
    "vigor_elixir": (vigor_elixir, (-8, 12, 20), 3.0),
    "banded_vest": (banded_vest, (-4, 0, 16), 2.9),
    "moon_charm": (moon_charm, (-4, 6, 14), 3.6),
    "shadow_cloak": (shadow_cloak, (-4, 0, 14), 3.0),
    "heartwood": (heartwood, (-20, 0, 4), 3.1),
}


# Ce qu'on ramasse au combat : ces images-là vont sur des cartes, plus hautes que larges et cerclées de l'hexagone.
CARDS = {"find_branch": (branch, (0, -38, 0), 3.9), "find_sand": (sand, (0, 0, 0), 4.0)}
CARD_ART = os.path.join(OUT, "..", "..", "CardArt")


def hexagon(scene, size):
    """L'hexagone rougeoyant des cartes d'attaque, derrière l'objet."""
    r = size * .30
    corners = [Vector((r * math.sin(k * math.pi / 3), 1.2, r * 1.17 * math.cos(k * math.pi / 3))) for k in range(6)]
    b = Builder()
    for a, c in zip(corners, corners[1:] + corners[:1]):
        rod(b, a, c, size * .0045, "hexagone", sides=5)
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
        hexagon(scene, size)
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
