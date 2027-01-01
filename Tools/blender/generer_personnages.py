"""Héros, aventuriers et habitants : modèles low poly aux proportions réalistes, riggés.

Usage : blender -b -P generer_personnages.py -- <Assets/Models> [dossier de rendus de contrôle] [noms…]
(le nom « animations » n'exporte que la bibliothèque de gestes ; « heros » : les deux corps du héros,
avec toutes les coiffures, barbes et cicatrices de l'écran de création)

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

from allures import add_gaits  # noqa: E402
from combats import add_combats  # noqa: E402
from poses import POSES, RIDE_CLIPS, SEATED_CLIPS, add_gather, add_idles, add_seated, add_service, SERVICE_CLIPS, STOOL_CLIPS  # noqa: E402
from atelier import Mesh, export, follow, portrait_sheet, render_sheet  # noqa: E402
from tenues import naked, wear_parts  # noqa: E402
from corps import (CHEST, HAIR, HEAD, HIPS, SPINE, Face, Hair, apron, arm, beard, place_head, breastplate, buttons, cloak, fur_collar, head, hood_down, hood_up, leg, pauldron, pouch,  # noqa: E402
                   quiver, sash, scarf, shell, skirt, tassets, torso)

# Animations KayKit (CC0), hors des assets du jeu : elles ne servent qu'à fabriquer la bibliothèque.
SOURCES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "animations")
ANIMATION_FILES = ["General", "MovementBasic", "CombatMelee", "CombatRanged"]

# Têtes des os, côté gauche (le droit est en miroir). Hauteur totale : environ 2,35 unités ;
# l'échelle finale est donnée par UnitVisualResource.Scale (0,75 → 1,76 m).
JOINTS = {
    "hips": (0, 0, 1.112), "spine": (0, 0, 1.30), "chest": (0, 0, 1.60), "head": (0, 0, 1.99),
    "upperarm.l": (0.245, 0, 1.86), "lowerarm.l": (0.625, 0.022, 1.86), "wrist.l": (0.965, 0.004, 1.86),
    "hand.l": (1.005, 0.004, 1.86), "handslot.l": (1.065, 0.004, 1.825),
    "upperleg.l": (0.105, 0, 1.225), "lowerleg.l": (0.105, -0.020, 0.665), "foot.l": (0.105, 0.055, 0.145),
    "toes.l": (0.105, -0.060, 0.026),
}

# ------------------------------------------------------------------ tenues : ce qui n'appartient qu'à chacun

def extra_barbarian(m, body, s):
    tassets(m, body, .93, .065, "fourrure", "fourrure_claire", 9)
    tassets(m, body, 1.02, .085, "cuir", "cuir_sombre", 5, .026, .5)
    fur_collar(m, "fourrure", "fourrure_claire", .275)
    sash(m, body, "cuir_sombre", 1.80, 1.28, True, .028)
    for side in (-1, 1):  # peintures de guerre
        for k in range(3):
            m.strand([body.at(side * (16 + k * 9), 1.80 - k * .010, .004), body.at(side * (24 + k * 9), 1.70 - k * .01, .004), body.at(side * (26 + k * 9), 1.60 - k * .01, .004)], .0085, .002, "mana", CHEST, lambda p: (p.x, p.y, 0), 4)
    for k in range(5):  # collier de crocs
        a = -30 + k * 15
        p = body.at(a, 1.845 - .010 * (2 - abs(k - 2)), .022)
        m.spike(p, p + Vector((0, -.006, -.046)), .009, "croc", CHEST)


def extra_mage(m, body, s):
    skirt(m, body, .16, .20, "bleu_nuit", "or", folds=12, depth=.12, slit=9)
    skirt(m, body, .10, .15, "marine", None, folds=9, depth=.08, lift=.004)
    shell(m, body, 1.25, 1.90, "bleu_nuit", .018, .95, lambda z: 7 + 60 * max(0, z - 1.60), 0, "or")
    rows = [[Vector((math.sin(a) * r, .016 - math.cos(a) * r * k, z + .022 * max(0, -math.cos(a)))) for a in [i / 28 * math.tau for i in range(28)]] for z, r, k in ((1.80, .238, .70), (1.845, .232, .72), (1.900, .190, .78), (1.945, .130, .86), (1.960, .095, .92))]
    m.grid(rows, lambda i, j: "or" if i == 0 else "marine", CHEST)
    for k in range(3):
        c = body.at((k - 1) * 9, 1.55 - abs(k - 1) * .02, .026)
        m.gem(c, .010, .007, .016, "mana", SPINE)
    m.gem((0, -.186, 1.865), .018, .012, .026, "mana", CHEST)
    pouch(m, body, 70, "cuir", .9)


def extra_ranger(m, body, s):
    skirt(m, body, .95, .05, "vert_sombre", "cuir_sombre", folds=8, slit=16)
    shell(m, body, 1.27, 1.88, "cuir", .017, .8, lambda z: 4 + 40 * max(0, z - 1.70), 0, "cuir_clair")
    hood_down(m, body, "vert_sombre")
    cloak(m, "vert_sombre", .58, "cuir_sombre", jag=.05, clasp="cuivre")
    sash(m, body, "cuir_clair")
    quiver(m)
    pouch(m, body, -66, "cuir_clair")
    pouch(m, body, 66, "cuir_clair", .8)


def extra_rogue(m, body, s):
    skirt(m, body, 1.04, .035, "violet_sombre", "bordeaux", folds=7, slit=30)
    shell(m, body, 1.27, 1.84, "cuir_sombre", .015, 1, lambda z: 5 + 70 * max(0, z - 1.66), 0, "cuir")
    scarf(m, body, "bordeaux")
    sash(m, body, "cuir", 1.84, 1.28, False)
    for k in range(3):
        t = .32 + k * .13
        p = body.at(-52 + 110 * t, 1.84 - .56 * t, .030)
        m.spike(p, p + Vector((.012, -.004, -.085)), .010, "acier", CHEST)
        m.ball(p + Vector((0, 0, .014)), (.008, .008, .012), "cuir_clair", CHEST, 6, 4)
    pouch(m, body, -70, "cuir")
    pouch(m, body, 60, "cuir", .8)


def extra_shadow(m, body, s):
    skirt(m, body, 1.00, .035, "anthracite", "violet_sombre", folds=6, slit=22)
    shell(m, body, 1.27, 1.88, "nuit", .015, 1, None, 0, "violet_sombre")
    cloak(m, "anthracite", .80, "violet_sombre", width=.22, jag=.09, clasp="acier")
    hood_down(m, body, "anthracite")
    sash(m, body, "cuir_sombre")
    sash(m, body, "cuir_sombre", 1.84, 1.30, False)
    m.gem((0, body.at(0, 1.56, .03).y, 1.565), .014, .008, .020, "mana_violet", SPINE)


def extra_guildmistress(m, body, s):
    skirt(m, body, .52, .12, "marine", "or", folds=10, slit=5)
    shell(m, body, 1.26, 1.90, "marine", .017, .95, lambda z: 3 + 95 * max(0, z - 1.62), 0, "or")
    for side in (-1, 1):  # revers
        m.grid([[body.at(side * a, z, l, .95) for a, l in ((edge, .020), (edge + wide * .5, .031), (edge + wide, .021))] for z, edge, wide in ((1.60, 3, 5), (1.68, 9, 15), (1.76, 17, 19), (1.84, 25, 20), (1.90, 32, 16))], "bleu_nuit", CHEST, False)
    m.strand([(-.026, -.118, 1.905), (0, -.128, 1.898), (.026, -.118, 1.905)], .013, .007, "or", CHEST, lambda p: (0, -1, 0), 6, None, lambda t: 1.5 - abs(t - .5) * -1.4)
    buttons(m, body, (1.54, 1.46, 1.38, 1.31), "or")
    p = body.at(-34, 1.77, .026)  # insigne de la guilde
    m.ball(p, (.022, .008, .022), "or", CHEST, 12, 5)
    m.gem(p + Vector((0, -.008, 0)), .011, .007, .014, "mana", CHEST)


def extra_innkeeper(m, body, s):
    skirt(m, body, .20, .17, "bordeaux", "cuir_sombre", folds=13, depth=.10)
    shell(m, body, 1.27, 1.74, "cuir", .014, 1, lambda z: 3, 0, "cuir_clair")
    apron(m, body, "tablier", .52, (.20, .17))
    m.strand([body.at(-70, 1.26, .034), body.at(-74, 1.10, .060), body.at(-72, .94 + .26, .075) + Vector((0, 0, -.28))], .040, .006, "creme", HIPS, lambda p: (p.x, p.y, 0), 6, None, lambda t: 1 - .2 * t)


def extra_merchant(m, body, s):
    skirt(m, body, .86, .06, "ocre", "or", folds=9, slit=14)
    shell(m, body, 1.24, 1.90, "ocre", .020, .8, lambda z: 12 + 20 * max(0, z - 1.5), 0, "or")
    buttons(m, body, (1.66, 1.56, 1.46, 1.36), "or", 0)
    fur_collar(m, "fourrure_claire", "creme", .205, 1.900)
    beret(m, "prune", "or")
    pouch(m, body, 58, "cuir_clair")
    pouch(m, body, -58, "cuir_clair", 1.15)
    m.strand([body.at(16, 1.44, .024), body.at(30, 1.385, .030), body.at(44, 1.42, .024)], .003, .003, "or", SPINE, None, 5, None, lambda t: 1)


def beret(m, mat, pin):
    rows = [[Vector((.022 * t + math.sin(a) * r, .020 - math.cos(a) * r * 1.12, z + .018 * math.sin(a) * t)) for a in [i / 24 * math.tau for i in range(24)]] for z, r, t in ((2.302, .100, 0), (2.318, .106, 0), (2.330, .104, 0), (2.345, .140, .6), (2.375, .150, 1), (2.402, .128, 1), (2.414, .070, 1), (2.412, .012, 1))]
    ids = m.grid(rows, mat, HEAD)
    m.add(ids[-1], mat)
    m.ball((-.070, -.092, 2.330), (.014, .008, .016), pin, HEAD, 8, 4)


def extra_guardian(m, body, s):
    tassets(m, body, .92, .075, "acier_sombre", "or", 8)
    skirt(m, body, .86, .05, "sarcelle", None, folds=8, lift=.006)
    breastplate(m, body, "acier", "or", 1.34)
    rows = [[Vector((math.sin(a) * r, .014 - math.cos(a) * r * .92, z)) for a in [i / 24 * math.tau for i in range(24)]] for z, r in ((1.885, .150), (1.905, .148), (1.930, .112), (1.975, .100), (1.982, .092), (1.950, .088))]
    m.grid(rows, lambda i, j: "or" if i == 3 else "acier", CHEST)
    cloak(m, "sarcelle", .34, "or", width=.27, folds=6, clasp="or", room=.075)
    m.gem(body.at(0, 1.66, .045), .020, .010, .030, "mana", CHEST)


def extra_templar(m, body, s):
    """Chevaliers sacrés d'Élumine : plates claires, or et miel. Jamais de bleu : c'est la couleur du Témoin."""
    tassets(m, body, .92, .075, "acier", "or", 8)
    skirt(m, body, .62, .07, "creme", "or", folds=9, lift=.006)
    breastplate(m, body, "acier", "or", 1.34)
    cloak(m, "moutarde", .30, "or", width=.26, folds=6, clasp="or", room=.075)
    sash(m, body, "moutarde")
    p = body.at(0, 1.66, .045)  # la petite flamme d'Élumine
    m.gem(p, .018, .010, .034, "lave_claire", CHEST)


def extra_librarian(m, body, s):
    skirt(m, body, .12, .15, "bordeaux", "or", folds=11, depth=.10, slit=8)
    shell(m, body, 1.25, 1.90, "bordeaux", .018, .85, lambda z: 6 + 26 * max(0, z - 1.6), 0, "or")
    buttons(m, body, (1.62, 1.54, 1.46, 1.38, 1.30), "or", 6)
    scarf(m, body, "creme", True, 2)
    pouch(m, body, 64, "cuir_sombre", 1.1, "or")


def extra_healer(m, body, s):
    skirt(m, body, .22, .17, "sauge", "creme", folds=11, depth=.10, slit=8)
    skirt(m, body, .16, .13, "creme", None, folds=9, lift=.004)
    shell(m, body, 1.25, 1.90, "sauge", .018, .95, lambda z: 6 + 46 * max(0, z - 1.60), 0, "creme")
    scarf(m, body, "creme", False, 1)
    sash(m, body, "cuir_clair")
    pouch(m, body, -64, "cuir_clair", 1.35)
    pouch(m, body, 60, "cuir", .9)
    for k in range(4):  # fioles et brins d'herbe à la ceinture
        c = body.at(20 + k * 9, 1.205, .034)
        m.ball(c, (.011, .011, .022), ("gelee_claire", "mana", "lave_claire", "gelee_claire")[k], HIPS, 8, 5)
        m.ball(c + Vector((0, 0, .025)), (.007, .007, .008), "bois_clair", HIPS, 6, 3)
    for k in range(5):
        p = body.at(-64 + k * 4, 1.215, .058)
        m.strand([p, p + Vector((0, -.006, .040)), p + Vector((-.010 + k * .006, -.020, .072))], .008, .003, "mousse" if k % 2 else "gelee_claire", HIPS)


def extra_archer(m, body, s):
    skirt(m, body, 1.00, .045, "moutarde", "cuir_sombre", folds=7, slit=26)
    shell(m, body, 1.27, 1.86, "cuir_clair", .016, 1, lambda z: 4 + 60 * max(0, z - 1.68), 0, "cuir_sombre")
    sash(m, body, "cuir_sombre")
    quiver(m, "lave_claire")
    pouch(m, body, -62, "cuir")
    m.strand([body.at(a, 1.855, .018) for a in range(-60, 61, 12)], .010, .008, "cuivre", CHEST, None, 6, None, lambda t: .7 + .3 * math.sin(t * 50))


def extra_duelist(m, body, s):
    skirt(m, body, .90, .06, "brique", "or", folds=9, slit=20)
    shell(m, body, 1.26, 1.92, "brique", .018, .85, lambda z: 3 + 10 * max(0, z - 1.7), 0, "or")
    buttons(m, body, (1.82, 1.74, 1.66, 1.58, 1.50, 1.42, 1.34), "or", 5)
    cloak(m, "anthracite", .74, "or", width=.23, folds=5)
    sash(m, body, "cuir_sombre", 1.84, 1.30, True, .016)


def extra_novice(m, body, s):
    skirt(m, body, 1.03, .05, "sarcelle", "cuir", folds=7)
    shell(m, body, 1.28, 1.86, "cuir_clair", .016, .7, lambda z: 22, 0, "cuir")
    scarf(m, body, "moutarde", True, 2)
    sash(m, body, "cuir")
    pouch(m, body, -60, "cuir", 1.2, "cuivre")


def extra_master(m, body, s):
    skirt(m, body, .10, .19, "prune", "or", folds=12, depth=.12, slit=8)
    skirt(m, body, .08, .14, "anthracite", None, folds=9, lift=.004)
    shell(m, body, 1.25, 1.91, "prune", .018, .8, lambda z: 6 + 28 * max(0, z - 1.6), 0, "or")
    cloak(m, "anthracite", .30, "or", width=.23, folds=7, clasp="mana_violet", room=.10)
    m.gem((0, body.at(0, 1.62, .03).y - .012, 1.60), .018, .012, .030, "mana_violet", SPINE)
    pouch(m, body, 62, "cuir_sombre")


def extra_cook(m, body, s):
    skirt(m, body, .96, .05, "creme", None, folds=8)
    apron(m, body, "tablier", .74, (.96, .05))
    scarf(m, body, "brique", False, 1)


def ribbon(m, mat, z=1.868, size=1.0):
    """Nœud au col : deux boucles, deux pans et le bouton du milieu."""
    y = -.142
    for side in (-1, 1):
        m.strand([(side * .006, y, z), (side * .034 * size, y - .012, z + .016 * size), (side * .058 * size, y - .004, z + .002)], .017 * size, .006, mat, CHEST, lambda p: (0, -1, 0), 6, None, lambda t: .5 + 1.1 * math.sin(min(1, t * 1.15) * 2.6))
        m.strand([(side * .004, y, z), (side * .016 * size, y - .014, z - .045 * size), (side * .026 * size, y - .012, z - .090 * size)], .011 * size, .004, mat, CHEST, lambda p: (0, -1, 0), 4, None, lambda t: .7 + .5 * t)
    m.ball((0, y - .006, z), (.011 * size, .009, .012 * size), mat, CHEST, 8, 5)


def extra_receptionist(m, body, s):
    """Uniforme de la guilde : chemisier plissé à col montant, nœud bleu, jupe à taille haute lisérée d'or, insigne."""
    skirt(m, body, .60, .110, "marine", "or", folds=9, depth=.05, lift=.046)
    shell(m, body, 1.25, 1.600, "marine", .020, 1, None, 0, "or")
    for side in (-1, 1):
        buttons(m, body, (1.545, 1.475, 1.405, 1.335), "or", side * 13)
        for turn in (9, 18, 27):  # plis du chemisier
            m.strand([body.at(side * turn, z, .012) for z in (1.61, 1.67, 1.73, 1.79, 1.84)], .0045, .0035, "creme", CHEST, None, 4, lambda t: (.86, .86, .88), lambda t: 1)
    collar = []
    for z, r, wave in ((1.868, .150, 0), (1.905, .112, 0), (1.950, .096, .000), (1.978, .104, .007), (1.976, .094, .006)):
        collar.append([Vector((math.sin(a) * (r + wave * math.sin(a * 16)), .016 - math.cos(a) * (r + wave * math.sin(a * 16)) * .86, z)) for a in [i / 96 * math.tau for i in range(96)]])
    m.grid(collar, "creme", CHEST)
    ribbon(m, "marine", 1.880, 1.3)
    p = body.at(-34, 1.775, .022)
    m.ball(p, (.020, .008, .020), "or", CHEST, 12, 5)
    m.gem(p + Vector((0, -.008, 0)), .010, .007, .013, "mana", CHEST)


def waitress(cloth, hem, knot):
    """Robe de taverne : chemisier à manches ballon, corselet lacé, jupe longue, jupon et tablier blanc."""
    def extra(m, body, s):
        skirt(m, body, .36, .17, "creme", None, folds=13, depth=.08, lift=.006)
        skirt(m, body, .46, .19, cloth, hem, folds=12, depth=.10)
        shell(m, body, 1.24, 1.665, cloth, .017, 1, lambda z: 5 + 10 * max(0, z - 1.55), 0, hem)
        for k in range(5):  # laçage
            z = 1.30 + k * .070
            for side in (-1, 1):
                m.strand([body.at(side * 7, z, .024), body.at(0, z + .030, .028), body.at(-side * 7, z + .060, .024)], .0045, .003, "creme", SPINE, None, 4, None, lambda t: 1)
        for side in (-1, 1):  # bretelles
            m.strand([body.at(side * 34, 1.650, .020), body.at(side * 36, 1.76, .020), Vector((side * .118, -.030, 1.912)), body.at(180 - side * 30, 1.80, .020), body.at(180 - side * 26, 1.650, .020)], .022, .006, cloth, CHEST, lambda p: (p.x * .3, p.y, .4), 6, None, lambda t: 1)
        apron(m, body, "creme", .62, (.46, .19), 1.262)
        for side in (-1, 1):  # nœud du tablier, dans le dos
            back = body.at(180, 1.255, .035)
            m.strand([back, back + Vector((side * .055, .030, .030)), back + Vector((side * .095, .020, -.010))], .026, .007, "creme", HIPS, lambda p: (0, 1, 0), 6, None, lambda t: .5 + 1.1 * math.sin(min(1, t * 1.1) * 2.7))
            m.strand([back, back + Vector((side * .030, .040, -.10)), back + Vector((side * .050, .080, -.24))], .018, .004, "creme", HIPS, lambda p: (0, 1, 0), 5, None, lambda t: .8 + .4 * t)
        ribbon(m, knot, 1.880, .8)
    return extra


def extra_minstrel(m, body, s):
    """Le ou la barde : tunique longue bicolore, cape courte, béret à plume."""
    skirt(m, body, .66, .10, "sarcelle", "or", folds=10, depth=.08, slit=10)
    shell(m, body, 1.25, 1.88, "sarcelle", .018, .9, lambda z: 7 + 26 * max(0, z - 1.6), 0, "or")
    cloak(m, "bordeaux", 1.05, "or", width=.22, folds=6, clasp="or")
    beret(m, "bordeaux", "or")
    m.strand([(-.070, -.080, 2.345), (-.150, -.020, 2.430), (-.200, .080, 2.455), (-.215, .180, 2.420)], .026, .006, "creme", HEAD, lambda p: (-1, 0, .3), 6, None, lambda t: .35 + 1.3 * math.sin(min(1, t * .9 + .1) * 2.9))


def extra_barkeeper(m, body, s):
    shell(m, body, 1.26, 1.80, "cuir_sombre", .016, 1, lambda z: 8 + 60 * max(0, z - 1.55), 0, "cuir")
    skirt(m, body, 1.02, .04, "cuir_sombre", None, folds=6, slit=20)
    apron(m, body, "tablier", .66, (1.02, .04), 1.52)
    m.strand([Vector((.150, -.120, 1.74)), Vector((.165, -.060, 1.90)), Vector((.165, .060, 1.925)), Vector((.160, .150, 1.78)), Vector((.158, .165, 1.62))], .052, .008, "creme", CHEST, lambda p: (0, p.y * 2, 1), 6, None, lambda t: 1)
    pouch(m, body, 66, "cuir")


def hooded(cloth, lining, blades=True):
    """Celui qui boit seul : capuche rabattue, visage masqué, cape courte, lames en travers du torse."""
    def extra(m, body, s):
        skirt(m, body, .98, .04, cloth, lining, folds=7, slit=24)
        shell(m, body, 1.27, 1.86, "cuir_sombre", .015, 1, None, 0, lining)
        cloak(m, cloth, .62, lining, width=.24, jag=.08, clasp="acier")
        hood_up(m, cloth, True, 1.28, True)
        sash(m, body, "cuir")
        if blades:
            sash(m, body, "cuir", 1.84, 1.28, False)
            for k in range(3):
                t = .34 + k * .13
                p = body.at(-52 + 110 * t, 1.84 - .56 * t, .030)
                m.spike(p, p + Vector((.012, -.004, -.085)), .010, "acier", CHEST)
                m.ball(p + Vector((0, 0, .014)), (.008, .008, .012), "cuir_clair", CHEST, 6, 4)
        pouch(m, body, -66, "cuir")
    return extra


# ───────────────────────────── Gens du pays (clients des tavernes) ─────────────────────────────


def brimmed(m, mat, band, brim=.235, crown=.124, droop=.020):
    """Chapeau à larges bords : paille ou feutre."""
    rows = [[Vector((math.sin(a) * r, .020 - math.cos(a) * r * 1.08, z - droop * math.cos(a * 2) * (r > .15))) for a in [i / 24 * math.tau for i in range(24)]]
            for z, r in ((2.250, .100), (2.256, brim), (2.268, brim - .004), (2.280, crown + .012), (2.330, crown), (2.400, crown * .92), (2.436, crown * .62), (2.440, .012))]
    ids = m.grid(rows, lambda i, j: band if i == 3 else mat, HEAD)
    m.add(ids[-1], mat)


def headscarf(m, mat, room=0.0):
    """Fichu noué sur la nuque."""
    rows = [[Vector((math.sin(a) * (r + room), .022 - math.cos(a) * (r + room) * 1.12 + back, z + room * (z > 2.35) * 1.3)) for a in [i / 24 * math.tau for i in range(24)]]
            for z, r, back in ((2.228, .124, -.008), (2.250, .132, -.004), (2.300, .130, .000), (2.365, .110, .002), (2.410, .068, .006), (2.426, .008, .008))]
    ids = m.grid(rows, mat, HEAD)
    m.add(ids[-1], mat)
    for side in (-1, 1):
        m.strand([Vector((side * .010, .148, 2.220)), Vector((side * .040, .172, 2.180)), Vector((side * .052, .166, 2.110))], .024, .007, mat, HEAD, lambda p: (0, 1, 0), 5, None, lambda t: 1.1 - .7 * t)


def extra_farmer(m, body, s):
    skirt(m, body, .98, .05, "sauge", None, folds=7)
    shell(m, body, 1.27, 1.83, "cuir_clair", .016, .8, lambda z: 14 + 30 * max(0, z - 1.55), 0, "cuir")
    scarf(m, body, "brique", False, 1)
    brimmed(m, "paille", "cuir")
    pouch(m, body, -62, "cuir")


def extra_farmwife(m, body, s):
    skirt(m, body, .24, .17, "sarcelle", "creme", folds=13, depth=.09)
    shell(m, body, 1.26, 1.70, "cuir_clair", .015, 1, lambda z: 4, 0, "cuir")
    apron(m, body, "tablier", .50, (.24, .17), 1.27)
    headscarf(m, "moutarde")


def extra_woodcutter(m, body, s):
    skirt(m, body, 1.00, .05, "bordeaux", None, folds=6)
    shell(m, body, 1.25, 1.86, "fourrure", .024, .8, lambda z: 16 + 24 * max(0, z - 1.5), 0, "fourrure_claire")
    fur_collar(m, "fourrure", "fourrure_claire", .215, 1.890)
    pouch(m, body, 60, "cuir_clair", 1.1)


def extra_spinner(m, body, s):
    skirt(m, body, .22, .19, "brique", "moutarde", folds=12, depth=.10)
    shell(m, body, 1.25, 1.66, "vert_sombre", .016, 1, lambda z: 5, 0, "moutarde")
    scarf(m, body, "creme", True, 1)


def extra_elder(m, body, s):
    skirt(m, body, .72, .07, "vert_sombre", "cuir", folds=9, slit=12)
    shell(m, body, 1.24, 1.88, "vert_sombre", .020, .8, lambda z: 9 + 24 * max(0, z - 1.55), 0, "cuir")
    scarf(m, body, "bordeaux", True, 2)
    beret(m, "cuir_sombre", "cuivre")


# ───────────────────────────── La famille du héros, et le maire (Docs/lore.md) ─────────────────────────────

def extra_father(m, body, s):
    """Garin : ancien aventurier devenu garde. Plastron de cuir usé sur chemise de lin, vieille balafre au sourcil."""
    tassets(m, body, .98, .055, "cuir_sombre", "cuir", 7)
    breastplate(m, body, "cuir", "cuir_sombre", 1.32)
    scarf(m, body, "ardoise", False, 1)
    pouch(m, body, -62, "cuir_clair")
    start = len(m.verts)
    scars(m, Face(s), "oeil")
    place_head(m, s, start)


def extra_mother(m, body, s):
    """Ysane : robe simple lacée, châle, et la sacoche de cartes qu'elle n'a jamais rangée."""
    skirt(m, body, .20, .17, "sarcelle", "cuir", folds=12, depth=.08)
    shell(m, body, 1.26, 1.80, "sarcelle", .015, 1, lambda z: 4 + 34 * max(0, z - 1.56), 0, "cuir")
    for k in range(4):  # laçage
        z = 1.62 - k * .075
        for side in (-1, 1):
            m.strand([body.at(side * 6, z, .024), body.at(-side * 6, z - .055, .024)], .005, .004, "creme", CHEST if z > 1.55 else SPINE, None, 4, None, lambda t: 1)
    scarf(m, body, "moutarde", True, 2)
    sash(m, body, "cuir_clair", left=False)
    pouch(m, body, 66, "cuir_clair", 1.7, "cuivre")


def extra_mayor(m, body, s):
    """Firmin Courtepaille : manteau trop beau pour le hameau, chaîne de charge, médaille à la paille."""
    skirt(m, body, .58, .10, "prune", "or", folds=11, slit=10)
    shell(m, body, 1.24, 1.90, "prune", .022, .85, lambda z: 9 + 22 * max(0, z - 1.5), 0, "or")
    fur_collar(m, "fourrure_claire", "creme", .212, 1.895)
    buttons(m, body, (1.66, 1.57, 1.48, 1.39, 1.31), "or", 0)
    chain = [body.at(a, 1.83 - .20 * (1 - (a / 46) ** 2), .046) for a in range(-46, 47, 4)]
    for p in chain:
        m.ball(p, (.010, .007, .010), "or", CHEST, 6, 4)
    low = body.at(0, 1.60, .046)
    m.ball(low, (.030, .010, .030), "or", CHEST, 12, 5)
    m.strand([low + Vector((-.012, -.011, -.014)), low + Vector((.012, -.013, .016))], .004, .003, "cuir_sombre", CHEST, None, 4, None, lambda t: 1)
    pouch(m, body, 60, "cuir_sombre", 1.2)


# ───────────────────────────── Gens de la mine ─────────────────────────────


def helmet(m, mat, band, candle=True):
    """Casque de mineur : cuir bouilli, un bourrelet, et une bougie plantée sur le front."""
    rows = [[Vector((math.sin(a) * r, .018 - math.cos(a) * r * 1.12, z)) for a in [i / 24 * math.tau for i in range(24)]]
            for z, r in ((2.226, .132), (2.222, .170), (2.236, .172), (2.250, .148), (2.316, .144), (2.378, .120), (2.420, .072), (2.432, .010))]
    ids = m.grid(rows, lambda i, j: band if i in (1, 2, 3) else mat, HEAD)
    m.add(ids[-1], mat)
    m.strand([Vector((0, .018 - math.cos(t * math.pi) * .142, 2.300 + math.sin(t * math.pi) * .136)) for t in [k / 10 for k in range(11)]], .014, .010, band, HEAD, None, 6, None, lambda t: 1)
    if candle:
        m.ball((0, -.152, 2.300), (.024, .018, .020), "cuivre", HEAD, 10, 5)
        m.strand([(0, -.164, 2.306), (0, -.166, 2.366)], .011, .011, "creme", HEAD, None, 8, None, lambda t: 1 - .1 * t)
        m.spike(Vector((0, -.166, 2.366)), Vector((0, -.168, 2.408)), .009, "lave_claire", HEAD)


def coil(m, body, mat="paille"):
    """Rouleau de corde en bandoulière."""
    for k in range(3):
        sash(m, body, mat, 1.84 - k * .018, 1.27 - k * .018, False, .011)


def extra_miner(m, body, s):
    skirt(m, body, .98, .04, "ardoise", None, folds=6, slit=18)
    shell(m, body, 1.26, 1.80, "cuir_sombre", .017, 1, lambda z: 10 + 40 * max(0, z - 1.55), 0, "cuir")
    scarf(m, body, "brique", False, 1)
    coil(m, body)
    helmet(m, "cuir", "cuivre")
    pouch(m, body, 60, "cuir")


def extra_miner_woman(m, body, s):
    skirt(m, body, .94, .06, "cuir_sombre", "cuir", folds=7, slit=20)
    shell(m, body, 1.26, 1.72, "rouille", .016, 1, lambda z: 6 + 20 * max(0, z - 1.5), 0, "cuir_sombre")
    scarf(m, body, "moutarde", False, 1)
    helmet(m, "cuir_sombre", "acier")
    pouch(m, body, -60, "cuir", 1.2)


def extra_smelter(m, body, s):
    """Fondeur : tablier de cuir jusqu'aux genoux, lunettes de verre fumé relevées sur le crâne."""
    apron(m, body, "cuir", .52, (1.00, .04), 1.72)
    skirt(m, body, 1.00, .04, "anthracite", None, folds=6)
    for side in (-1, 1):
        m.strand([body.at(side * 26, 1.70, .020), Vector((side * .110, -.030, 1.912)), body.at(180 - side * 22, 1.78, .020), body.at(180 + side * 20, 1.40, .020)], .020, .007, "cuir_sombre", CHEST, lambda p: (p.x * .3, p.y, .2), 6, None, lambda t: 1)
        m.ball((side * .052, -.112, 2.262), (.034, .016, .028), "cuivre", HEAD, 12, 6)
        m.ball((side * .052, -.124, 2.262), (.025, .009, .020), "nuit", HEAD, 12, 5)
    m.strand([Vector((math.sin(a) * .128, .020 - math.cos(a) * .136, 2.258)) for a in [i / 16 * math.tau for i in range(17)]], .011, .005, "cuir_sombre", HEAD, None, 5, None, lambda t: 1)


def extra_clerk(m, body, s):
    """Greffier de la guilde : l'uniforme bleu, un gilet, des manchettes, des lorgnons."""
    skirt(m, body, 1.00, .05, "marine", "or", folds=8, slit=16)
    shell(m, body, 1.25, 1.86, "marine", .018, .8, lambda z: 8 + 26 * max(0, z - 1.6), 0, "or")
    buttons(m, body, (1.62, 1.54, 1.46, 1.38, 1.30), "or", 6)
    ribbon(m, "bleu_nuit", 1.880, 1.0)
    p = body.at(-36, 1.75, .026)
    m.ball(p, (.020, .008, .020), "or", CHEST, 12, 5)
    m.gem(p + Vector((0, -.008, 0)), .010, .007, .013, "mana", CHEST)


def extra_doctor(m, body, s):
    """Le médecin de la guilde : une longue blouse sombre, un grand tablier clair, une trousse, un mètre de bande au cou."""
    skirt(m, body, .62, .10, "sauge", None, folds=9, depth=.05)
    shell(m, body, 1.25, 1.84, "sauge", .018, .9, lambda z: 6 + 24 * max(0, z - 1.6), 0, "cuivre")
    apron(m, body, "creme", .64, (.62, .10), 1.60)
    scarf(m, body, "lin", False, 1)
    pouch(m, body, 62, "cuir_sombre", 1.25)
    pouch(m, body, -58, "cuir")


def extra_landlady(m, body, s):
    skirt(m, body, .24, .19, "ardoise", "cuivre", folds=13, depth=.10)
    shell(m, body, 1.25, 1.72, "cuir_sombre", .017, 1, lambda z: 5 + 8 * max(0, z - 1.5), 0, "cuivre")
    apron(m, body, "tablier", .54, (.24, .19), 1.27)
    scarf(m, body, "brique", True, 1)
    for k in range(4):  # trousseau de clefs
        c = body.at(58 + k * 3, 1.16 - .012 * k, .070)
        m.strand([body.at(58, 1.25, .040), c], .004, .004, "cuivre", HIPS, None, 4, None, lambda t: 1)
        m.spike(c, c + Vector((.003 * k, 0, -.055)), .007, "acier", HIPS)


def extra_waiter(m, body, s):
    skirt(m, body, .98, .04, "ardoise", None, folds=6)
    shell(m, body, 1.26, 1.80, "rouille", .016, 1, lambda z: 8 + 40 * max(0, z - 1.55), 0, "cuir")
    apron(m, body, "creme", .60, (.98, .04), 1.262)
    scarf(m, body, "ardoise", False, 1)


def extra_peddler(m, body, s):
    """Colporteuse : châle, fichu, et un échafaudage de ballots sur le dos."""
    skirt(m, body, .30, .16, "bordeaux", "moutarde", folds=12, depth=.09)
    shell(m, body, 1.25, 1.84, "ocre", .019, .85, lambda z: 7 + 26 * max(0, z - 1.6), 0, "bordeaux")
    headscarf(m, "bordeaux", .008)
    scarf(m, body, "sauge", True, 2)
    for z, r, mat in ((1.40, (.175, .110, .135), "cuir"), (1.63, (.150, .100, .120), "paille"), (1.83, (.115, .085, .085), "sauge")):
        m.ball((0, .255, z), r, mat, CHEST, 14, 8)
        m.strand([Vector((math.sin(a) * (r[0] + .004), .255 - math.cos(a) * (r[1] + .004), z)) for a in [i / 14 * math.tau for i in range(15)]], .010, .006, "cuir_sombre", CHEST, None, 5, None, lambda t: 1)
    pouch(m, body, 60, "cuir")
    pouch(m, body, -60, "cuir_clair", 1.2)


def extra_storyteller(m, body, s):
    """Le barde de la mine : un ancien mineur, manteau rapiécé, casque sans bougie."""
    skirt(m, body, .56, .10, "anthracite", "cuivre", folds=9, slit=12)
    shell(m, body, 1.24, 1.88, "anthracite", .020, .8, lambda z: 9 + 24 * max(0, z - 1.55), 0, "cuivre")
    scarf(m, body, "brique", True, 2)
    helmet(m, "cuir", "cuivre", candle=False)


def extra_carter(m, body, s):
    """Maude : treize essieux cassés, treize essieux changés. Manteau de route, chapeau à large bord."""
    skirt(m, body, .52, .12, "ardoise", "moutarde", folds=9, slit=14)
    shell(m, body, 1.24, 1.88, "ardoise", .020, .85, lambda z: 8 + 24 * max(0, z - 1.55), 0, "moutarde")
    scarf(m, body, "brique", True, 2)
    brimmed(m, "cuir", "moutarde", .255)
    pouch(m, body, 62, "cuir_clair", 1.2)
    sash(m, body, "cuir_sombre")


def extra_packman(m, body, s):
    """Anselme : long, voûté, et une boutique entière sur le dos."""
    skirt(m, body, .44, .10, "sauge", "or", folds=10, slit=10)
    shell(m, body, 1.25, 1.87, "sauge", .018, .8, lambda z: 7 + 26 * max(0, z - 1.55), 0, "or")
    scarf(m, body, "moutarde", True, 2)
    for z, r, mat in ((1.42, (.160, .105, .150), "cuir_sombre"), (1.70, (.130, .090, .110), "brique")):
        m.ball((0, .245, z), r, mat, CHEST, 14, 8)
        m.strand([Vector((math.sin(a) * (r[0] + .004), .245 - math.cos(a) * (r[1] + .004), z)) for a in [i / 14 * math.tau for i in range(15)]], .010, .006, "cuir_clair", CHEST, None, 5, None, lambda t: 1)
    pouch(m, body, -58, "cuir", 1.3)


def extra_bandit_archer(m, body, s):
    """Guetteuse : capuche rapiécée, écharpe sur le nez, carquois en travers."""
    skirt(m, body, .86, .05, "vert_sombre", "cuir_sombre", folds=8, slit=20)
    shell(m, body, 1.26, 1.86, "cuir", .016, 1, None, 0, "cuir_sombre")
    hood_up(m, "vert_sombre", True, 1.28, False)
    sash(m, body, "cuir_sombre", 1.80, 1.28, True, .028)
    pouch(m, body, 64, "cuir_clair")


def extra_bandit_chief(m, body, s):
    """Le chef : il a gagné sa fourrure contre un ours, et sa plaque d'épaule contre un chevalier."""
    tassets(m, body, .93, .075, "fourrure", "fourrure_claire", 9)
    tassets(m, body, 1.02, .085, "acier_sombre", "rouille", 5, .026, .5)
    shell(m, body, 1.26, 1.84, "cuir_sombre", .020, 1, None, 0, "acier_sombre")
    fur_collar(m, "fourrure", "fourrure_claire", .285)
    sash(m, body, "cuir", 1.80, 1.28, True, .030)
    cloak(m, "bordeaux", .60, "fourrure", width=.26, jag=.10, clasp="acier", room=.075)
    pouch(m, body, -60, "cuir", 1.2)


# ------------------------------------------------------------------ le héros, à composer par le joueur

# Deux corps ; peau, cheveux, yeux et tenue se recolorent dans le jeu par le nom de leur matière.
HERO = dict(peau="peau_rosee", manches=("lin", "lin", None), pantalon="fourrure_claire", bottes=None, cheveux=("court", "cheveux_bruns"), iris="iris_bleu")
HERO_TYPES = {
    "heros_1": dict(HERO, muscle=.45, carrure=.98, traits=dict(machoire=.95, oeil=.0178)),
    "heros_2": dict(HERO, femme=True, muscle=.35, carrure=.95, poitrine=.62, traits=dict(oeil=.0205)),
}
# Formes à doser (curseurs) : ce qui change par rapport au corps de base. « Visage » : trois têtes différentes.
HERO_SHAPES = {
    "Mince": dict(carrure=-.09, muscle=-.30, traits=dict(largeur=-.02, pommettes=.5)),
    "Fort": dict(carrure=.07, gras=.72, traits=dict(largeur=-.02)),
    "Muscle": dict(carrure=.17, muscle=.60),
    "Visage_2": dict(traits=dict(nez_largeur=.38, nez_longueur=-.14, levres=.55, machoire=.07, pommettes=.3)),
    "Visage_3": dict(traits=dict(nez_longueur=.07, nez_arete=.35, arcade=.4, menton=.5, pommettes=.8, machoire=-.05)),
}
HERO_HAIR = ("ras", "court", "coiffe", "carre", "boucles", "afro", "queue", "chignon", "noeud", "crete", "long", "tresses", "locks")
HERO_BEARDS = ("moustache", "bouc", "courte", "pleine", "longue")


def scars(m, face, kind):
    """Cicatrices : fins bourrelets clairs, couchés sur la peau."""
    def line(points, width=.0030):
        m.strand([face.on(x, z, .0006) for x, z in points], width, .0016, "cicatrice", HEAD, lambda p: (p.x * .6, -1, 0), 5, None, lambda t: .35 + .9 * math.sin(min(1, .12 + t * .8) * math.pi))
    if kind == "joue":
        line([(.036, 2.140), (.044, 2.122), (.050, 2.102), (.054, 2.080)], .0034)
    elif kind == "oeil":
        line([(-.026, 2.232), (-.030, 2.218), (-.033, 2.204), (-.035, 2.194)])
        line([(-.040, 2.150), (-.044, 2.136), (-.047, 2.118), (-.049, 2.104)])
    elif kind == "nez":
        line([(-.040, 2.142), (-.024, 2.146), (-.008, 2.150), (.008, 2.148), (.024, 2.142), (.038, 2.134)])
    elif kind == "griffes":
        for k in range(3):
            line([(-.030 - k * .010, 2.136 - k * .002), (-.036 - k * .010, 2.114 - k * .002), (-.036 - k * .011, 2.090 - k * .001)], .0026)


HERO_SCARS = ("joue", "oeil", "nez", "griffes")


def shaped(base, change):
    """La même fiche, avec les écarts d'une forme ajoutés."""
    out = dict(base)
    for key, value in change.items():
        out[key] = {**base["traits"], **{t: base["traits"].get(t, Face(base).default(t)) + v for t, v in value.items()}} if key == "traits" else base.get(key, 0) + value
    return out


def hero_parts(s):
    """Maillages du héros : le corps, puis chaque option à part (le jeu n'en montre qu'une par famille)."""
    parts = {}
    bald = dict(s, cheveux=("aucun", s["cheveux"][1]))
    m = parts["Corps"] = Mesh(2)
    body = naked(m, bald)
    wear_parts(parts, lambda: Mesh(2), body, bald)
    for style in HERO_HAIR:
        # Deux fois : à l'air libre, et aplatie sous un chapeau.
        for tail, hat in (("", False), ("_couvert", True)):
            m = parts["Cheveux_" + style + tail] = Mesh(2)
            own = dict(s, cheveux=(style, s["cheveux"][1]), chapeau=hat)
            HAIR[style](m, own, Hair(m, s["cheveux"][1], own))
            place_head(m, own, 0)
    for kind in HERO_BEARDS:
        m = parts["Barbe_" + kind] = Mesh(2)
        beard(m, dict(s, barbe=kind), Face(s), s["cheveux"][1])
        place_head(m, s, 0)
    for kind in HERO_SCARS:
        m = parts["Cicatrice_" + kind] = Mesh(2)
        scars(m, Face(s), kind)
        place_head(m, s, 0)
    return parts


def build_hero(name, armature):
    """Le corps et ses options ; chaque forme est le même maillage reconstruit avec d'autres mesures."""
    base = HERO_TYPES[name]
    parts = hero_parts(base)
    variants = {key: hero_parts(shaped(base, change)) for key, change in HERO_SHAPES.items()}
    made = []
    for part, mesh in parts.items():
        obj = mesh.finish(part, armature)
        moved = {key: v[part].verts for key, v in variants.items()}
        if any(max(math.dist(a, b) for a, b in zip(mesh.verts, verts)) > 1e-5 for verts in moved.values()):
            obj.shape_key_add(name="Base", from_mix=False)
            before = [Vector(v) for v in mesh.verts], mesh.faces, mesh.mats
            for key, verts in moved.items():
                assert len(verts) == len(mesh.verts), f"{part} : {key} n'a pas le même nombre de points"
                shape = obj.shape_key_add(name=key, from_mix=False)
                for point, at in zip(shape.data, follow(obj.data, before, [Vector(v) for v in verts])):
                    point.co = at
        made.append(obj)
    print(f"PERSONNAGE : {name}.glb ({parts['Corps'].triangles} triangles, {len(parts) - 1} options)")
    return made


# Chacun a son corps, sa peau, ses traits, ses cheveux : personne ne ressemble à son voisin.
CHARACTERS = {
    "barbare": dict(peau="peau_claire", carrure=1.34, muscle=1.35, gras=.10, torse="peau_claire", torse_nu=True, lames="acier_sombre", tige=.52, manches=("peau_claire", "peau_claire", "cuir"), pantalon="cuir", bottes=("fourrure", "fourrure_claire"), ceinture="cuir_sombre",
                    boucle="acier", cheveux=("crete", "cheveux_roux"), barbe="longue", iris="iris_vert", traits=dict(machoire=1.12, largeur=1.05, nez_largeur=1.25, nez_arete=1.6, arcade=1.7, sourcil=1.5, colere=1), extra=extra_barbarian),
    "mage": dict(peau="peau_brune", femme=True, muscle=.1, carrure=.96, torse="marine", manches=("marine", "marine", None), ampleur=.030, ourlet="or", pantalon="nuit", bottes=("cuir_sombre", "marine"), tige=.40, ceinture="or",
                 cheveux=("tresses", "cheveux_argent"), perles="mana", sourcils="cheveux_noirs", iris="mana", anneau="or", traits=dict(nez_largeur=1.35, nez_longueur=.80, levres=1.65, pommettes=1.4), extra=extra_mage),
    "rodeur": dict(peau="peau_doree", muscle=.55, epaulieres=("cuir_sombre", "vert_sombre"), torse="lin", manches=("vert_sombre", "vert_sombre", "cuir_clair"), pantalon="cuir_sombre", bottes=("cuir", "cuir_clair"), tige=.60, ceinture="cuir_clair", gants="cuir_sombre", rivet="cuivre",
                   cheveux=("noeud", "cheveux_noirs"), barbe="bouc", rasage=.5, iris="iris_brun", traits=dict(bride=1, ouverture=.72, inclinaison=6, nez_longueur=.88, nez_arete=.5, pommettes=1.5, arcade=.4, largeur=1.03), extra=extra_ranger),
    "voleuse": dict(peau="peau_olive", femme=True, carrure=.92, muscle=.35, torse="violet_sombre", manches=("violet_sombre", "peau_olive", "cuir_sombre"), manche_courte=.33, pantalon="anthracite", bottes=("cuir_sombre", "bordeaux"), tige=.62, ceinture="cuir", boucle="acier", gants="cuir_sombre",
                    cheveux=("boucles", "cheveux_auburn"), iris="iris_noisette", anneau="or", genouilleres="cuir_sombre", traits=dict(nez_longueur=.92, levres=1.3, sourcil=.9), extra=extra_rogue),
    "ombre": dict(peau="peau_porcelaine", femme=True, carrure=.94, muscle=.3, lames="acier_sombre", torse="anthracite", manches=("anthracite", "anthracite", "cuir_sombre"), pantalon="nuit", bottes=("cuir_sombre", "anthracite"), tige=.58, jambieres="cuir_sombre", ceinture="violet_sombre", boucle="acier", gants="nuit",
                  cheveux=("carre", "cheveux_noirs"), iris="mana_violet", masque="violet_sombre", epaulieres=("acier_sombre", "violet_sombre"), rivet="acier", traits=dict(inclinaison=7, ouverture=.80), extra=extra_shadow),
    "maitresse_guilde": dict(peau="peau_claire", femme=True, carrure=.98, torse="creme", manches=("marine", "marine", None), ourlet="or", pantalon="nuit", bottes=("cuir_sombre", "or"), tige=.60, ceinture="cuir_sombre",
                             cheveux=("chignon", "cheveux_blonds"), iris="iris_bleu", lunettes="or", age=.25, traits=dict(nez_arete=1.3), extra=extra_guildmistress),
    # Celle qu'on trouve à la place de Hilda après la première mort : le même uniforme, une tout autre personne.
    "hilda_autre": dict(peau="peau_ebene", femme=True, carrure=1.16, muscle=.75, gras=.42, torse="creme", manches=("marine", "marine", None), ourlet="or", pantalon="nuit", bottes=("cuir_sombre", "or"), tige=.60, ceinture="cuir_sombre",
                        cheveux=("carre", "cheveux_gris"), iris="iris_brun", age=.75, anneau="or", traits=dict(nez_largeur=1.15, nez_longueur=.78, levres=1.35, pommettes=1.5, largeur=1.05, sourire=1), extra=extra_guildmistress),
    "grande_maitresse": dict(peau="peau_cuivree", femme=True, carrure=1.16, muscle=.9, gras=.10, torse="acier_sombre", manches=("creme", "acier_sombre", "acier"), lames="or", pantalon="anthracite", bottes=("acier", "or"), tige=.54, jambieres="acier", genouilleres="or", ceinture="cuir", gants="cuir", ourlet_gants="acier",
                             epaulieres=("acier", "or"), cheveux=("queue", "cheveux_argent"), iris="iris_noisette", age=.65, traits=dict(nez_arete=1.6, pommettes=1.5, menton=1.2, sourcil=1.2), extra=extra_templar),
    "bibliothecaire": dict(peau="peau_brune", carrure=.84, muscle=.0, torse="creme", manches=("creme", "creme", None), ampleur=.028, ourlet="or", pantalon="anthracite", bottes=("cuir_sombre", "cuir_sombre"), tige=.26, ceinture="cuir_sombre",
                           cheveux=("couronne", "cheveux_blancs"), barbe="bouc", iris="iris_brun", lunettes="or", age=1, traits=dict(nez_longueur=1.15, nez_largeur=1.3, sourcil=1.6), extra=extra_librarian),
    "aubergiste": dict(peau="peau_rosee", femme=True, carrure=1.12, gras=1.15, muscle=.3, torse="lin", manches=("lin", "peau_rosee", None), manche_courte=.52, pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.34,
                       cheveux=("chignon", "cheveux_chatains"), iris="iris_noisette", age=.7, traits=dict(nez_largeur=1.15), extra=extra_innkeeper),
    "marchand": dict(chapeau="beret", peau="peau_ebene", carrure=1.10, gras=1.25, muscle=.1, torse="creme", manches=("creme", "creme", None), ampleur=.020, ourlet="or", pantalon="cuir_sombre", bottes=("cuir", "cuir_clair"), tige=.42, ceinture="cuir",
                     cheveux=("couronne", "cheveux_gris"), barbe="courte", iris="iris_brun", age=.6, anneau="or", traits=dict(nez_largeur=1.55, nez_longueur=.92, levres=1.35), extra=extra_merchant),
    "gardien": dict(peau="peau_ebene", carrure=1.36, muscle=1.1, gras=.08, torse="acier_sombre", manches=("acier_sombre", "acier_sombre", "acier"), lames="or", pantalon="anthracite", bottes=("acier_sombre", "or"), tige=.50, jambieres="acier", genouilleres="acier", ceinture="cuir_sombre", gants="cuir_sombre", ourlet_gants="acier",
                    epaulieres=("acier", "or"), cheveux=("ras", "cheveux_noirs"), barbe="pleine", iris="iris_brun", traits=dict(machoire=1.12, nez_largeur=1.6, nez_longueur=.95, levres=1.5, arcade=1.3), extra=extra_guardian),
    "soigneuse": dict(peau="peau_doree", femme=True, carrure=1.04, gras=.34, torse="creme", manches=("creme", "creme", None), ampleur=.026, ourlet="sauge", pantalon="cuir", bottes=("cuir", "cuir_clair"), tige=.38, ceinture="cuir_clair", boucle="cuivre",
                      cheveux=("long", "cheveux_noirs"), iris="iris_brun", traits=dict(bride=1, ouverture=.78, inclinaison=4, nez_longueur=.78, nez_arete=.3, pommettes=1.2), extra=extra_healer),
    "archere": dict(peau="peau_cuivree", femme=True, carrure=.96, muscle=.65, torse="moutarde", manches=("moutarde", "peau_cuivree", "cuir_sombre"), manche_courte=.30, pantalon="cuir_sombre", bottes=("cuir", "cuir_clair"), tige=.58, ceinture="cuir_sombre", boucle="cuivre", gants="cuir", mitaines=True,
                    cheveux=("queue", "cheveux_noirs"), ruban="lave_claire", iris="iris_brun", anneau="cuivre", traits=dict(pommettes=1.7, nez_arete=1.4, levres=1.25, inclinaison=5), extra=extra_archer),
    "duelliste": dict(peau="peau_cuivree", carrure=1.02, muscle=.5, torse="creme", manches=("brique", "brique", None), ourlet="or", pantalon="creme", bottes=("cuir_sombre", "cuir_sombre"), tige=.64, ceinture="cuir_sombre", gants="creme",
                      cheveux=("coiffe", "cheveux_noirs"), barbe="moustache", rasage=.6, iris="iris_noisette", traits=dict(nez_arete=1.9, nez_longueur=1.12, sourcil=1.4, menton=1.3), extra=extra_duelist),
    "novice": dict(peau="peau_porcelaine", carrure=.82, muscle=.05, torse="lin", manches=("lin", "lin", None), manche_courte=.5, bouffant=.6, pantalon="cuir", bottes=("cuir_clair", "cuir"), tige=.36, ceinture="cuir",
                   cheveux=("boucles", "cheveux_roux"), iris="iris_vert", traits=dict(machoire=.88, oeil=.0190, ouverture=1.05, menton=.4, nez_longueur=.80, arcade=.2, sourcil=.9), extra=extra_novice),
    "maitre_arcanes": dict(peau="peau_olive", carrure=.88, muscle=.0, torse="prune", manches=("prune", "prune", None), ampleur=.045, ourlet="or", pantalon="nuit", bottes=("cuir_sombre", "cuir_sombre"), tige=.40, ceinture="or",
                           cheveux=("ras", "cheveux_blancs"), barbe="longue", iris="mana_violet", age=1, traits=dict(nez_longueur=1.25, nez_arete=1.8, sourcil=1.8, machoire=.92, pommettes=1.6), extra=extra_master),
    "cuisinier": dict(peau="peau_brune", carrure=1.16, gras=1.05, muscle=.5, torse="creme", manches=("creme", "peau_brune", None), manche_courte=.50, pantalon="anthracite", bottes=("cuir_sombre", "cuir"), tige=.34, ceinture="cuir",
                      cheveux=("locks", "cheveux_noirs"), barbe="courte", iris="iris_brun", traits=dict(nez_largeur=1.5, levres=1.4), extra=extra_cook),
    # Le personnel du hall de la guilde.
    "medecin": dict(peau="peau_ebene", femme=True, carrure=1.0, muscle=.25, gras=.22, torse="lin", manches=("lin", "peau_ebene", None), manche_courte=.56, pantalon="anthracite", bottes=("cuir_sombre", "cuir"), tige=.34, ceinture="cuir_sombre", boucle="cuivre",
                    cheveux=("chignon", "cheveux_gris"), iris="iris_brun", age=.75, traits=dict(nez_largeur=1.35, levres=1.3, pommettes=1.3, sourcil=1.2, ouverture=.88), extra=extra_doctor),
    "medecin_mine": dict(peau="peau_rosee", carrure=1.24, muscle=.6, gras=.55, torse="creme", manches=("creme", "peau_rosee", None), manche_courte=.52, pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.36, ceinture="cuir_sombre", boucle="cuivre",
                         cheveux=("couronne", "cheveux_roux"), barbe="pleine", iris="iris_gris", age=.55, traits=dict(nez_largeur=1.3, sourcil=1.5, machoire=1.06), extra=extra_doctor),
    "medecin_capitale": dict(peau="peau_doree", carrure=.92, muscle=.05, gras=.05, torse="lin", manches=("lin", "lin", None), ampleur=.014, pantalon="anthracite", bottes=("cuir_sombre", "cuir_sombre"), tige=.24, ceinture="cuir", boucle="cuivre",
                             cheveux=("plat", "cheveux_blancs"), barbe="bouc", iris="iris_brun", age=.85, traits=dict(bride=1, ouverture=.82, nez_longueur=.95, pommettes=1.3, sourire=.4), extra=extra_doctor),
    "receptionniste": dict(peau="peau_claire", femme=True, carrure=.96, poitrine=1.35, muscle=.1, torse="creme", manches=("creme", "creme", None), ampleur=.014, ourlet="marine", pantalon="anthracite", bottes=("cuir_sombre", "cuir_sombre"), tige=.20, ceinture=None,
                           cheveux=("tres_long", "cheveux_chatains"), iris="iris_vert", traits=dict(sourire=1, oeil=.0228, ouverture=1.16, levres=1.35, sourcil=.8, colere=-1.1, machoire=.92, nez_longueur=.86, nez_largeur=.88), extra=extra_receptionist),
    "serveuse_rousse": dict(peau="peau_porcelaine", femme=True, carrure=1.0, poitrine=1.95, gras=.22, torse="creme", manches=("creme", "peau_porcelaine", None), manche_courte=.36, bouffant=1.0, pantalon="creme", bottes=("cuir", "cuir_sombre"), tige=.34, ceinture="cuir_sombre",
                            cheveux=("tresses", "cheveux_roux"), perles="sauge", iris="iris_vert", traits=dict(sourire=1, levres=1.3, ouverture=1.04, sourcil=.85), extra=waitress("vert_sombre", "cuir_clair", "vert_sombre")),
    "serveuse_brune": dict(peau="peau_brune", femme=True, carrure=1.03, poitrine=1.85, gras=.32, torse="creme", manches=("creme", "peau_brune", None), manche_courte=.36, bouffant=1.0, pantalon="creme", bottes=("cuir_sombre", "cuir"), tige=.34, ceinture="cuir_sombre",
                           cheveux=("boucles", "cheveux_noirs"), iris="iris_brun", anneau="or", traits=dict(sourire=1.1, nez_largeur=1.35, nez_longueur=.82, levres=1.6, pommettes=1.2), extra=waitress("bordeaux", "or", "bordeaux")),
    "serveuse_blonde": dict(peau="peau_doree", femme=True, carrure=.97, poitrine=1.90, gras=.16, torse="creme", manches=("creme", "peau_doree", None), manche_courte=.36, bouffant=1.0, pantalon="creme", bottes=("cuir", "cuir_clair"), tige=.34, ceinture="cuir_sombre",
                            cheveux=("queue", "cheveux_blonds"), ruban="mana", iris="iris_bleu", traits=dict(sourire=.9, levres=1.2, pommettes=1.2, sourcil=.85), extra=waitress("marine", "creme", "marine")),
    "tavernier": dict(peau="peau_cuivree", carrure=1.38, muscle=1.0, gras=.62, torse="lin", manches=("lin", "peau_cuivree", None), manche_courte=.50, pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.36, ceinture="cuir", boucle="cuivre",
                      cheveux=("couronne", "cheveux_gris"), barbe="pleine", iris="iris_noisette", age=.55, anneau="cuivre", traits=dict(nez_largeur=1.4, arcade=1.3, machoire=1.08, sourcil=1.5), extra=extra_barkeeper),
    # Celle qui tient le bar de la guilde : ancienne aventurière, plus large que la moitié de ses clients.
    "taverniere": dict(peau="peau_ebene", femme=True, carrure=1.20, muscle=.9, gras=.42, torse="rouille", manches=("rouille", "peau_ebene", None), manche_courte=.44, pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.40, ceinture="cuir", boucle="cuivre",
                       cheveux=("locks", "cheveux_gris"), iris="iris_brun", age=.5, anneau="or", traits=dict(nez_largeur=1.4, levres=1.5, pommettes=1.25, machoire=1.06), extra=extra_barkeeper),
    "paysan": dict(chapeau=True, peau="peau_cuivree", carrure=1.08, muscle=.6, gras=.30, torse="lin", manches=("lin", "peau_cuivree", None), manche_courte=.48, pantalon="cuir", bottes=("cuir_sombre", "cuir"), tige=.34, ceinture="cuir_sombre",
                   cheveux=("ras", "cheveux_bruns"), barbe="moustache", rasage=.5, iris="iris_brun", age=.45, traits=dict(nez_largeur=1.3, arcade=1.2, sourcil=1.4), extra=extra_farmer),
    "paysanne": dict(chapeau=True, peau="peau_ebene", femme=True, carrure=1.08, gras=.85, muscle=.25, torse="lin", manches=("lin", "peau_ebene", None), manche_courte=.46, pantalon="cuir_sombre", bottes=("cuir", "cuir_sombre"), tige=.36, ceinture="cuir",
                     cheveux=("ras", "cheveux_noirs"), iris="iris_brun", anneau="cuivre", age=.3, traits=dict(nez_largeur=1.45, nez_longueur=.86, levres=1.5, sourire=.8), extra=extra_farmwife),
    "bucheron": dict(peau="peau_rosee", carrure=1.40, muscle=1.0, gras=.55, torse="brique", manches=("brique", "brique", "cuir"), pantalon="cuir_sombre", bottes=("cuir_sombre", "fourrure"), tige=.46, ceinture="cuir",
                     cheveux=("court", "cheveux_roux"), barbe="pleine", iris="iris_vert", traits=dict(nez_largeur=1.25, arcade=1.3, machoire=1.10, sourcil=1.5), extra=extra_woodcutter),
    "fileuse": dict(peau="peau_doree", femme=True, carrure=.92, muscle=.1, torse="creme", manches=("creme", "creme", None), ampleur=.012, pantalon="cuir_sombre", bottes=("cuir_clair", "cuir"), tige=.36, ceinture="cuir_clair",
                    cheveux=("carre", "cheveux_noirs"), iris="iris_brun", traits=dict(bride=1, ouverture=.80, inclinaison=3, nez_longueur=.80, pommettes=1.1, sourire=.6), extra=extra_spinner),
    "ancien": dict(chapeau="beret", peau="peau_porcelaine", carrure=.82, muscle=.0, gras=.12, torse="creme", manches=("creme", "creme", None), ampleur=.016, pantalon="cuir", bottes=("cuir_sombre", "cuir"), tige=.36, ceinture="cuir_sombre",
                   cheveux=("couronne", "cheveux_blancs"), barbe="courte", iris="iris_bleu", age=1, traits=dict(nez_longueur=1.15, nez_largeur=1.2, sourcil=1.6), extra=extra_elder),
    "serveuse_ebene": dict(peau="peau_ebene", femme=True, carrure=1.05, poitrine=1.70, gras=.36, torse="creme", manches=("creme", "peau_ebene", None), manche_courte=.36, bouffant=1.0, pantalon="creme", bottes=("cuir", "cuir_sombre"), tige=.36, ceinture="cuir_sombre",
                           cheveux=("tresses", "cheveux_noirs"), iris="iris_brun", anneau="or", traits=dict(nez_largeur=1.4, nez_longueur=.88, levres=1.4, sourire=1), extra=waitress("prune", "moutarde", "prune")),
    "serveuse_mure": dict(peau="peau_cuivree", femme=True, carrure=1.10, poitrine=1.50, gras=.75, torse="creme", manches=("creme", "peau_cuivree", None), manche_courte=.36, bouffant=1.0, pantalon="creme", bottes=("cuir_sombre", "cuir"), tige=.36, ceinture="cuir_sombre",
                          cheveux=("carre", "cheveux_bruns"), iris="iris_vert", age=.55, traits=dict(nez_largeur=1.1, sourire=.9, pommettes=1.1), extra=waitress("vert_sombre", "creme", "brique")),
    "menestrelle": dict(chapeau="beret", peau="peau_brune", femme=True, carrure=.94, muscle=.1, torse="creme", manches=("creme", "creme", None), ampleur=.020, ourlet="or", pantalon="bordeaux", bottes=("cuir_clair", "or"), tige=.50, ceinture="cuir_clair",
                        cheveux=("ras", "cheveux_noirs"), iris="iris_vert", anneau="or", traits=dict(nez_largeur=1.15, levres=1.2, sourire=1), extra=extra_minstrel),
    # La famille du héros et le maire. Dans le jeu, les parents prennent la couleur de peau du héros.
    "garin": dict(peau="peau_rosee", carrure=1.20, muscle=.95, gras=.18, torse="lin", manches=("lin", "lin", "cuir_sombre"), pantalon="anthracite", bottes=("cuir_sombre", "cuir"), tige=.52, ceinture="cuir_sombre", boucle="acier",
                  cheveux=("court", "cheveux_gris"), barbe="pleine", iris="iris_gris", age=.55, traits=dict(machoire=1.06, arcade=1.3, sourcil=1.3, nez_arete=1.2), extra=extra_father),
    "ysane": dict(peau="peau_rosee", femme=True, carrure=.96, muscle=.25, gras=.15, torse="creme", manches=("creme", "creme", None), ampleur=.016, ourlet="cuir_clair", pantalon="cuir_sombre", bottes=("cuir", "cuir_sombre"), tige=.40, ceinture="cuir",
                  cheveux=("natte", "cheveux_bruns"), iris="iris_noisette", age=.4, traits=dict(ouverture=.88, sourire=.8, pommettes=1.1, nez_arete=.9), extra=extra_mother),
    "maire": dict(peau="peau_cuivree", carrure=.98, gras=1.10, muscle=.0, torse="creme", manches=("prune", "prune", None), ampleur=.020, ourlet="or", pantalon="anthracite", bottes=("cuir_sombre", "or"), tige=.38, ceinture="cuir_sombre", boucle="or",
                  cheveux=("couronne", "cheveux_blancs"), barbe="moustache", lunettes="cuivre", iris="iris_brun", age=.8, traits=dict(nez_largeur=1.35, nez_longueur=1.05, sourcil=1.3, colere=-.8), extra=extra_mayor),
    # Le village de la mine : suie, cuir et cuivre. Les mêmes carrures variées qu'ailleurs.
    "mineur": dict(chapeau=True, peau="peau_ebene", carrure=1.18, muscle=1.0, gras=.10, torse="lin", manches=("lin", "peau_ebene", "cuir"), manche_courte=.46, pantalon="ardoise", bottes=("cuir_sombre", "cuir"), tige=.44, ceinture="cuir", boucle="cuivre", gants="cuir_sombre",
                   cheveux=("ras", "cheveux_noirs"), barbe="courte", iris="iris_brun", age=.35, traits=dict(nez_largeur=1.45, levres=1.3, arcade=1.2, sourcil=1.3), extra=extra_miner),
    "mineuse": dict(chapeau=True, peau="peau_rosee", femme=True, carrure=1.12, muscle=.95, gras=.18, torse="lin", manches=("lin", "peau_rosee", "cuir"), manche_courte=.44, pantalon="ardoise", bottes=("cuir_sombre", "cuir"), tige=.44, ceinture="cuir", gants="cuir",
                    cheveux=("tresses", "cheveux_auburn"), iris="iris_bleu", age=.2, traits=dict(nez_arete=.8, machoire=1.06, sourire=.7), extra=extra_miner_woman),
    "fondeur": dict(peau="peau_olive", carrure=1.36, muscle=1.25, gras=.36, torse="peau_olive", torse_nu=True, manches=("peau_olive", "peau_olive", "cuir_sombre"), pantalon="anthracite", bottes=("cuir_sombre", "cuir"), tige=.46, ceinture="cuir_sombre", gants="cuir_sombre",
                    cheveux=("ras", "cheveux_noirs"), barbe="pleine", iris="iris_noisette", age=.4, traits=dict(nez_largeur=1.3, arcade=1.4, machoire=1.12, sourcil=1.6), extra=extra_smelter),
    "greffier": dict(peau="peau_doree", carrure=.92, muscle=.05, gras=.10, torse="creme", manches=("creme", "creme", None), ampleur=.014, ourlet="marine", pantalon="anthracite", bottes=("cuir_sombre", "cuir_sombre"), tige=.24, ceinture=None,
                     cheveux=("court", "cheveux_noirs"), iris="iris_brun", traits=dict(bride=1, ouverture=.86, inclinaison=3, nez_longueur=.88, sourire=.8, pommettes=1.0), extra=extra_clerk),
    "patronne": dict(peau="peau_porcelaine", femme=True, carrure=1.16, gras=1.05, muscle=.4, torse="lin", manches=("lin", "peau_porcelaine", None), manche_courte=.48, pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.36, ceinture="cuir", boucle="cuivre",
                     cheveux=("chignon", "cheveux_blancs"), iris="iris_bleu", age=.9, traits=dict(nez_largeur=1.15, machoire=1.08, sourcil=1.2, sourire=.5), extra=extra_landlady),
    "serveur": dict(peau="peau_ebene", carrure=1.0, muscle=.4, gras=.05, torse="creme", manches=("creme", "peau_ebene", None), manche_courte=.44, pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.34, ceinture="cuir",
                    cheveux=("locks", "cheveux_noirs"), iris="iris_brun", anneau="cuivre", traits=dict(nez_largeur=1.35, levres=1.4, sourire=1), extra=extra_waiter),
    "colporteuse": dict(chapeau=True, peau="peau_cuivree", femme=True, carrure=1.02, gras=.35, muscle=.5, torse="creme", manches=("creme", "creme", "cuir"), pantalon="cuir_sombre", bottes=("cuir", "cuir_sombre"), tige=.46, ceinture="cuir",
                        cheveux=("ras", "cheveux_gris"), iris="iris_vert", anneau="or", age=.7, traits=dict(nez_largeur=1.15, nez_arete=1.1, sourire=1, pommettes=1.2), extra=extra_peddler),
    # La route : ceux qui la font vivre, et ceux qui en vivent.
    "marchande_route": dict(chapeau=True, peau="peau_rosee", femme=True, carrure=1.24, gras=.62, muscle=.85, torse="lin", manches=("lin", "lin", "cuir"), manche_courte=.46, pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.52, ceinture="cuir", boucle="cuivre", gants="cuir_sombre",
                            cheveux=("tresses", "cheveux_roux"), iris="iris_gris", age=.55, traits=dict(nez_largeur=1.25, machoire=1.10, sourcil=1.3, sourire=.8), extra=extra_carter),
    "marchand_route": dict(peau="peau_brune", carrure=.90, muscle=.1, gras=.04, torse="creme", manches=("creme", "creme", None), ampleur=.014, ourlet="or", pantalon="anthracite", bottes=("cuir", "cuir_clair"), tige=.46, ceinture="cuir_clair",
                           cheveux=("court", "cheveux_gris"), barbe="bouc", iris="iris_noisette", age=.65, anneau="or", traits=dict(nez_longueur=1.2, nez_arete=1.4, pommettes=1.4, sourcil=1.2, sourire=1), extra=extra_packman),
    "bandite_archere": dict(chapeau=True, peau="peau_ebene", femme=True, carrure=.94, muscle=.55, torse="lin", manches=("lin", "peau_ebene", "cuir_sombre"), manche_courte=.40, pantalon="anthracite", bottes=("cuir_sombre", "cuir"), tige=.56, ceinture="cuir", gants="cuir_sombre", mitaines=True,
                            cheveux=("plat", "cheveux_noirs"), iris="iris_brun", masque="ardoise", traits=dict(nez_largeur=1.3, ouverture=.80, colere=.8), extra=extra_bandit_archer),
    "chef_bandits": dict(peau="peau_claire", carrure=1.42, muscle=1.2, gras=.38, torse="cuir_sombre", manches=("peau_claire", "peau_claire", "acier_sombre"), manche_courte=.30, pantalon="anthracite", bottes=("cuir_sombre", "fourrure"), tige=.52, jambieres="acier_sombre", ceinture="cuir", boucle="acier", gants="cuir_sombre",
                         epaulieres=("acier_sombre", "rouille"), rivet="acier", cheveux=("ras", "cheveux_gris"), barbe="longue", iris="iris_gris", age=.6, traits=dict(machoire=1.15, nez_largeur=1.45, nez_arete=1.7, arcade=1.7, sourcil=1.6, colere=1), extra=extra_bandit_chief),
    "conteur": dict(chapeau=True, peau="peau_brune", carrure=.86, muscle=.1, gras=.30, torse="lin", manches=("lin", "lin", None), pantalon="ardoise", bottes=("cuir_sombre", "cuir"), tige=.40, ceinture="cuir",
                    cheveux=("couronne", "cheveux_blancs"), barbe="longue", iris="iris_noisette", age=1, traits=dict(nez_largeur=1.4, nez_longueur=1.1, sourcil=1.6, sourire=.8), extra=extra_storyteller),
    "mineur_roux": dict(chapeau=True, peau="peau_claire", carrure=1.08, muscle=.7, gras=.42, torse="lin", manches=("lin", "lin", "cuir"), pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.44, ceinture="cuir_sombre", gants="cuir",
                        cheveux=("ras", "cheveux_roux"), barbe="moustache", rasage=.4, iris="iris_vert", age=.55, traits=dict(nez_largeur=1.3, nez_longueur=1.1, sourcil=1.4), extra=extra_miner),
    "mineuse_brune": dict(chapeau=True, peau="peau_doree", femme=True, carrure=.98, muscle=.7, gras=.05, torse="lin", manches=("lin", "peau_doree", "cuir_sombre"), manche_courte=.42, pantalon="anthracite", bottes=("cuir_sombre", "cuir"), tige=.44, ceinture="cuir", gants="cuir_sombre",
                          cheveux=("ras", "cheveux_noirs"), iris="iris_brun", anneau="cuivre", traits=dict(bride=1, ouverture=.88, pommettes=1.2, nez_longueur=.86), extra=extra_miner_woman),
    "serveuse_mine": dict(peau="peau_brune", femme=True, carrure=1.0, poitrine=1.2, muscle=.3, gras=.12, torse="creme", manches=("creme", "peau_brune", None), manche_courte=.40, bouffant=.6, pantalon="creme", bottes=("cuir_sombre", "cuir"), tige=.36, ceinture="cuir_sombre",
                          cheveux=("queue", "cheveux_noirs"), iris="iris_noisette", age=.2, traits=dict(nez_largeur=1.15, levres=1.2, sourire=.9), extra=waitress("ardoise", "cuivre", "ardoise")),
    "barman": dict(peau="peau_rosee", carrure=1.02, muscle=.2, gras=.05, torse="creme", manches=("creme", "peau_rosee", None), manche_courte=.50, pantalon="cuir_sombre", bottes=("cuir_sombre", "cuir"), tige=.36, ceinture="cuir", boucle="cuivre",
                   cheveux=("ras", "cheveux_gris"), barbe="moustache", iris="iris_bleu", age=.7, traits=dict(nez_longueur=1.15, nez_arete=1.2, sourcil=1.3), extra=extra_barkeeper),
    "encapuchonne_gris": dict(chapeau=True, peau="peau_rosee", carrure=1.02, muscle=.5, torse="nuit", manches=("nuit", "nuit", "cuir_sombre"), pantalon="nuit", bottes=("cuir_sombre", "anthracite"), tige=.58, ceinture="cuir_sombre", boucle="acier", gants="cuir_sombre",
                              cheveux=("plat", "cheveux_noirs"), rasage=.7, iris="iris_bleu", masque="nuit", traits=dict(arcade=1.2, ouverture=.80), extra=hooded("anthracite", "nuit")),
    "encapuchonne_rouge": dict(chapeau=True, peau="peau_ebene", femme=True, carrure=.95, muscle=.4, torse="anthracite", manches=("anthracite", "anthracite", "cuir_sombre"), pantalon="nuit", bottes=("cuir_sombre", "bordeaux"), tige=.62, ceinture="cuir", boucle="acier", gants="cuir_sombre",
                               cheveux=("plat", "cheveux_noirs"), iris="mana_violet", masque="anthracite", traits=dict(ouverture=.80, inclinaison=6), extra=hooded("bordeaux", "anthracite")),
    "encapuchonne_vert": dict(chapeau=True, peau="peau_olive", carrure=1.12, muscle=.8, torse="anthracite", manches=("anthracite", "anthracite", "cuir"), pantalon="cuir_sombre", bottes=("cuir", "cuir_sombre"), tige=.54, ceinture="cuir", gants="cuir_sombre",
                              cheveux=("plat", "cheveux_bruns"), barbe="bouc", rasage=.6, iris="iris_brun", traits=dict(arcade=1.4, nez_arete=1.5), extra=hooded("vert_sombre", "cuir_sombre", False)),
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


def fcurves(action):
    return [c for layer in action.layers for strip in layer.strips for bag in strip.channelbags for c in bag.fcurves]


def attach_animations(armature, actions, ratio):
    data = armature.animation_data_create()
    for clip, action in actions:
        if clip in ("Running_A", "Running_B"):
            lower_arms(armature, fcurves(action), 14)
    for clip, action in list(actions):
        if clip in RELAXED:
            lower_arms(armature, fcurves(action), RELAXED[clip])
    made = set(POSES) | set(SEATED_CLIPS) | set(RIDE_CLIPS) | {"Gather", "Carry_Walk", "Supported", "Support_Left", "Support_Right"} | set(SERVICE_CLIPS) | {n.replace("Sit", "Stool") for n in STOOL_CLIPS} | add_gaits(armature, actions, SOURCES)
    made |= add_combats(armature, actions, SOURCES)
    add_idles(armature, actions)
    add_gather(armature, actions)
    add_seated(armature, actions)
    add_service(armature, actions)
    for clip, action in actions:
        if clip.startswith("Death_A") and clip not in made:
            lay_flat(armature, [c for l in action.layers for t in l.strips for b in t.channelbags for c in b.fcurves], LIE)
        for layer in action.layers:
            for strip in layer.strips:
                for curve in (c for bag in strip.channelbags for c in bag.fcurves):
                    if clip not in made and curve.data_path in ('pose.bones["hips"].location', 'pose.bones["root"].location'):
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
    s, m = CHARACTERS[name], Mesh(2)
    body = torso(m, s)
    head(m, s)
    m.mirrored(lambda: arm(m, s))
    m.mirrored(lambda: leg(m, s))
    s["extra"](m, body, s)
    obj = m.finish(name.capitalize(), armature)
    print(f"PERSONNAGE : {name}.glb ({m.triangles} triangles)")
    return obj


def hero_sheet(armature, renders, name, parts):
    """Contrôle du héros : quelques compositions, pour voir formes, coiffures, barbes et cicatrices."""
    looks = [({}, "court", None, None), ({"Fort": 1}, "coiffe", "pleine", "joue"), ({"Mince": 1}, "long", "bouc", "oeil"), ({"Muscle": 1}, "crete", "courte", "nez"),
             ({"Visage_2": 1}, "afro", "moustache", "griffes"), ({"Visage_3": 1}, "locks", "longue", None), ({"Fort": .5, "Muscle": 1}, "ras", None, "joue"), ({}, "carre", None, "nez")]
    bare = {"Nu_torse", "Nu_mains", "Nu_jambes", "Nu_pieds"}
    sets = [((), {}, "court"), (("novice_tunic", "novice_pants", "novice_boots", "simple_belt"), {}, "court"),
            (("novice_tunic", "novice_hat", "novice_gloves", "novice_pants", "novice_boots", "simple_belt", "wooden_charm", "copper_earring_g", "copper_earring_d"), {"Fort": 1}, "court"),
            (("leather_vest", "leather_cap", "leather_gloves", "leather_pants", "leather_boots", "travel_belt", "grin_fang"), {}, "court"),
            (("banded_vest", "bark_crown", "leather_gloves", "leather_pants", "leather_boots", "twin_belt", "grudge_necklace", "leech_earring_g", "storm_earring_d"), {"Muscle": 1}, "ras"),
            (("watcher_vest", "stalker_hat", "thorn_gloves", "chase_breeches", "messenger_boots", "alchemist_belt", "moon_charm"), {"Mince": 1}, "carre"),
            (("shadow_cloak", "thorn_gloves", "chase_breeches", "messenger_boots", "alchemist_belt", "amber_drop", "moonstone_earring_g"), {}, "queue"),
            (("banded_vest", "iron_helm", "iron_gauntlets", "iron_greaves", "iron_boots", "simple_belt"), {}, "court"),
            (("shadow_cloak", "shadow_hood", "shadow_gloves", "shadow_pants", "shadow_boots", "simple_belt"), {}, "court"),
            (("chitin_plate_vest", "chitin_helm", "chitin_gloves", "chitin_greaves", "chitin_boots", "simple_belt"), {}, "court"),
            (("frost_plate", "frost_helm", "frost_gauntlets", "frost_greaves", "frost_boots", "simple_belt"), {}, "carre"),
            (("cursed_plate_vest", "cursed_helm", "cursed_gauntlets", "cursed_greaves", "cursed_boots", "simple_belt"), {"Muscle": 1}, "court"),
            (("dragon_plate", "dragon_helm", "dragon_gauntlets", "dragon_greaves", "dragon_boots", "simple_belt"), {"Fort": 1}, "court")]
    if os.environ.get("TENUES") == "ensembles":
        sets = sets[7:]
    hides = {"torse": ("_tunic", "_vest", "_cloak", "_plate"), "mains": ("_gloves", "_gauntlets"), "jambes": ("_pants", "_breeches", "_greaves"), "pieds": ("_boots",)}
    for k, (worn, shapes, hair) in enumerate(sets):
        shown = {"Corps", "Cheveux_" + hair + ("_couvert" if any(w.endswith(("_hat", "_cap", "_helm", "_hood")) and w != "frost_helm" for w in worn) else "")} | {"Porte_" + w for w in worn}
        shown |= {"Nu_" + slot for slot, ends in hides.items() if not any(w.endswith(ends) for w in worn)}
        for part in parts:
            part.hide_render = part.name.split("/")[-1] not in shown
            for key in part.data.shape_keys.key_blocks[1:] if part.data.shape_keys else ():
                key.value = shapes.get(key.name, 0)
        portrait_sheet(armature, renders, [(f"{name}_tenue{k}_face", "Idle_Calm", .3, 24, 2.65, 1.2), (f"{name}_tenue{k}_dos", "Gait_Run", .3, 150, 2.65, 1.2)])
    for k, (shapes, hair, chin, scar) in enumerate(looks if not os.environ.get("TENUES") else []):
        for part in parts:
            part.hide_render = part.name.split("/")[-1] not in ({"Corps", "Cheveux_" + hair, f"Barbe_{chin}", f"Cicatrice_{scar}"} | bare)
            for key in part.data.shape_keys.key_blocks[1:] if part.data.shape_keys else ():
                key.value = shapes.get(key.name, 0)
        portrait_sheet(armature, renders, [(f"{name}_{k}_tete", "Idle_Calm", .3, 24, .56, 2.18), (f"{name}_{k}_pied", "Idle_Calm", .3, 18, 2.65, 1.2)])
    for part in parts:
        part.hide_render = True


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    models, renders, only = args[0], args[1] if len(args) > 1 and args[1] != "-" else None, args[2:]
    out = os.path.join(models, "Generated", "characters")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    armature, actions, ratio = import_rig(models)
    bodies = {}
    for name in CHARACTERS:
        if only and name not in only:
            continue
        bodies[name] = build(name, armature)
        export(os.path.join(out, name + ".glb"), [armature, bodies[name]])
        bodies[name].hide_render = True

    for name in HERO_TYPES:
        if only and "heros" not in only and name not in only:
            continue
        bodies[name] = build_hero(name, armature)
        export(os.path.join(out, name + ".glb"), [armature, *bodies[name]])
        for part in bodies[name]:
            part.hide_render = True
            part.name = f"{name}/{part.name}"  # l'autre corps reprend les mêmes noms de pièces

    # Bibliothèque d'animations. Un triangle minuscule porte le squelette : sans maillage lié,
    # Godot importerait de simples nœuds au lieu d'un Skeleton3D.
    attach_animations(armature, actions, ratio)
    if renders:
        for name, body in bodies.items():
            if isinstance(body, list):
                hero_sheet(armature, renders, name, body)
                continue
            body.hide_render = False
            portrait_sheet(armature, renders, [(f"{name}_tete", "Idle_Calm", .3, 24, .56, 2.18), (f"{name}_face", "Idle_Calm", .3, 18, 2.65, 1.2), (f"{name}_dos", "Idle_Calm", .3, 205, 2.65, 1.2)])
            body.hide_render = True
    if only and "animations" not in only:
        return
    tiny = Mesh()
    tiny.poly([(0, 0, 0), (.001, 0, 0), (0, .001, 0)], "cuir", {"root": 1})
    export(os.path.join(out, "personnages_animations.glb"), [armature, tiny.finish("Support", armature)], True)
    print(f"PERSONNAGE : personnages_animations.glb ({len(actions)} animations)")


if __name__ == "__main__":
    main()
