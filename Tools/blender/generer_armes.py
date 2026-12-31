"""Armes et équipement tenus en main : modèles low poly originaux.

Usage : blender -b -P generer_armes.py -- <Assets/Models> [dossier de rendus de contrôle]

Conventions (os « handslot » du squelette des animations) : prise à l'origine, lame ou manche
vers +Z ; arc couché, branches selon Y, corde du côté -X ; bouclier face vers -Y.
Dimensions en unités de personnage (2,35 de haut), puis échelle du personnage.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from atelier import Mesh, chisel, export, render_sheet, reset


def grip(m, z0, z1, mat="cuir_sombre"):
    m.loft([(z0, .024, .021, 0, 0, {}), ((z0 + z1) / 2, .028, .024, 0, 0, {}), (z1, .024, .021, 0, 0, {})], mat, sides=6)


def blade(m, z0, z1, width, thick, mat="acier", point=.18, fuller=None):
    """Lame à section en losange (arêtes sur ±X), pointe effilée, gorge lumineuse éventuelle."""
    rings = [(z0, width), (z0 + (z1 - z0) * .5, width * .92), (z1 - point, width * .80), (z1, .003)]
    m.loft([(z, w, thick * (w / width) ** .5, 0, 0, {}) for z, w in rings], mat, sides=4, phase=0)
    if fuller:
        top = z1 - point * 1.4
        for y in (-1, 1):
            d = y * (thick + .002)
            m.solid([(-width * .16, d, z0 + .04), (width * .16, d, z0 + .04), (width * .10, d * .93, top), (-width * .10, d * .93, top)], [(0, 1, 2, 3)], fuller)


def short_sword():
    m = Mesh()
    grip(m, -.13, .11)
    m.gem((0, 0, -.165), .036, .034, .046, "acier_sombre", sides=6)
    m.solid([(-.15, 0, .150), (0, -.034, .112), (.15, 0, .150), (0, .034, .112), (-.13, 0, .172), (0, -.030, .158), (.13, 0, .172), (0, .030, .158)],
            [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (4, 5, 6, 7), (3, 2, 1, 0)], "acier_sombre")
    m.gem((0, -.034, .136), .020, .012, .022, "mana", sides=5)
    m.gem((0, .034, .136), .020, .012, .022, "mana", sides=5)
    blade(m, .15, 1.16, .062, .017, fuller="mana")
    return m


def child_sword():
    """L'épée des six ans : une vraie lame, courte, dont la garde tourne vers la main gauche."""
    m = Mesh()
    grip(m, -.09, .08)
    m.gem((0, 0, -.115), .026, .024, .030, "or", sides=6)
    m.box((-.070, -.022, .080), (.070, .022, .104), "or")
    # L'arceau ne protège que les doigts d'une main gauche.
    for z, x in ((-.10, .040), (-.04, .072), (.02, .084)):
        m.box((x - .012, -.010, z), (x + .012, .010, z + .068), "or")
    blade(m, .10, .66, .044, .014, "acier", .16, fuller="eclair")
    return m


def dagger():
    m = Mesh()
    grip(m, -.10, .09)
    m.gem((0, 0, -.125), .026, .024, .032, "acier_sombre", sides=5)
    m.box((-.075, -.022, .088), (.075, .022, .112), "acier_sombre")
    blade(m, .11, .62, .048, .014, "acier", .20, fuller="mana_violet")
    return m


def axe():
    m = Mesh()
    m.loft([(-.24, .024, .022, 0, 0, {}), (.40, .026, .024, 0, 0, {}), (.93, .024, .022, 0, 0, {})], "bois", sides=6)
    for z in (-.10, -.02, .06):
        m.loft([(z, .031, .029, 0, 0, {}), (z + .05, .031, .029, 0, 0, {})], "cuir_sombre", sides=6)
    m.box((-.060, -.042, .64), (.055, .042, .86), "acier_sombre")
    # Fer à une lame, du côté -X ; tranchant clair, rune lumineuse.
    outline = [(-.05, .84), (-.20, .93), (-.36, 1.00), (-.42, .75), (-.36, .46), (-.20, .62), (-.05, .66)]
    n = len(outline)
    front, back = [(x, -.022 if x > -.3 else -.004, z) for x, z in outline], [(x, .022 if x > -.3 else .004, z) for x, z in outline]
    m.solid(front + back, [tuple(range(n)), tuple(reversed(range(n, 2 * n)))] + [((i + 1) % n, i, i + n, (i + 1) % n + n) for i in range(n)], "acier")
    for y in (-.026, .026):
        m.solid([(-.12, y, .78), (-.12, y, .72), (-.24, y * .7, .745), (-.24, y * .7, .775)], [(0, 1, 2, 3)], "mana")
    m.spike((.05, 0, .75), (.19, 0, .77), .045, "acier_sombre")
    m.spike((0, 0, .91), (0, 0, 1.03), .030, "acier_sombre")
    return m


def staff():
    m = Mesh()
    m.loft([(-.88, .018, .018, 0, 0, {}), (-.40, .027, .026, .010, 0, {}), (.20, .025, .025, -.008, 0, {}), (.86, .030, .030, .006, 0, {}), (.95, .044, .042, 0, 0, {})], "bois", sides=6)
    m.loft([(-.90, .030, .030, 0, 0, {}), (-.80, .028, .028, 0, 0, {})], "or", sides=6)
    m.loft([(.90, .050, .048, 0, 0, {}), (.94, .052, .050, 0, 0, {})], "or", sides=6)
    grip(m, -.10, .10)
    for k in range(4):  # griffes de bois qui enserrent le cristal
        a = k / 4 * math.tau + .4
        c, s = math.cos(a), math.sin(a)
        for p, q, r in (((.025, .93), (.115, 1.05), .024), ((.112, 1.04), (.075, 1.24), .018)):
            m.spike((c * p[0], s * p[0], p[1]), (c * q[0], s * q[0], q[1]), r, "bois")
    m.gem((0, 0, 1.13), .072, .072, .150, "mana", sides=6)
    return m


def hunting_bow():
    m = Mesh()
    # Courbe des branches : poignée en avant, pointes ramenées vers la corde (x = +0,33, du côté de l'archer).
    curve = [(0, -.010, .034, .026), (.14, -.030, .030, .024), (.38, -.055, .028, .020), (.62, .045, .022, .016), (.80, .205, .016, .013), (.90, .330, .010, .009), (.96, .345, .006, .006)]
    points = [(-y, x, a, b) for y, x, a, b in reversed(curve[1:])] + list(curve)
    m.loft([(y, a, b, x, 0, {}) for y, x, a, b in points], "bois_clair", axis="y", sides=6)
    m.loft([(-.11, -.042, .034, .016, 0, {}), (0, -.044, .036, .012, 0, {}), (.11, -.042, .034, .016, 0, {})], "cuir_sombre", axis="y", sides=6)
    for s in (-1, 1):
        m.loft([(s * .56, .031, .025, .012, 0, {}), (s * .60, .030, .024, .032, 0, {})], "mana", axis="y", sides=6)
    m.box((.326, -.900, -.004), (.334, .900, .004), "corde")
    return m


def round_shield():
    m = Mesh()
    # Disque bombé en planches, cerclage et umbo d'acier, emblème hexagonal (motif de la charte).
    m.loft([(.020, .400, .400, 0, 0, {}), (-.020, .410, .410, 0, 0, {}), (-.065, .300, .300, 0, 0, {}), (-.085, .150, .150, 0, 0, {})], "marine", axis="y", sides=12)
    m.loft([(.030, .435, .435, 0, 0, {}), (-.034, .440, .440, 0, 0, {}), (-.040, .395, .395, 0, 0, {})], "acier", axis="y", sides=12, caps=(False, False))
    for k in range(6):
        a, b = k / 6 * math.tau, (k + 1) / 6 * math.tau
        quad = [(math.cos(t) * r, y, math.sin(t) * r) for t, r, y in ((a, .245, -.082), (b, .245, -.082), (b, .215, -.087), (a, .215, -.087))]
        m.solid(quad, [(0, 1, 2, 3)], "mana")
    m.loft([(-.070, .130, .130, 0, 0, {}), (-.120, .110, .110, 0, 0, {}), (-.165, .050, .050, 0, 0, {})], "acier_sombre", axis="y", sides=8)
    m.box((-.030, .015, -.16), (.030, .060, .16), "cuir_sombre")
    return m


def scabbard():
    """Fourreau de l'épée courte, dans le repère de l'épée."""
    m = Mesh()
    m.loft([(.180, .082, .036, 0, 0, {}), (.70, .074, .032, 0, 0, {}), (1.10, .050, .026, 0, 0, {}), (1.22, .014, .012, 0, 0, {})], "cuir_sombre", sides=6)
    m.loft([(.172, .092, .046, 0, 0, {}), (.250, .090, .044, 0, 0, {})], "acier_sombre", sides=6)
    m.loft([(1.06, .060, .034, 0, 0, {}), (1.15, .042, .026, 0, 0, {}), (1.24, .010, .010, 0, 0, {})], "acier_sombre", sides=6)
    m.loft([(.42, .086, .042, 0, 0, {}), (.47, .085, .041, 0, 0, {})], "cuir_clair", sides=6)
    return m


def quiver():
    """Carquois et ses flèches, dans le repère du personnage : en biais, derrière l'épaule droite."""
    m = Mesh()
    m.loft([(1.22, .060, .046, .05, .245, {}), (1.45, .078, .058, -.035, .250, {}), (1.80, .088, .066, -.165, .262, {})], "cuir", sides=8)
    m.loft([(1.77, .100, .076, -.154, .262, {}), (1.83, .102, .078, -.176, .264, {})], "cuir_clair", sides=8)
    m.loft([(1.20, .066, .052, .058, .245, {}), (1.26, .068, .054, .036, .246, {})], "cuir_sombre", sides=8)
    for i, (x, y) in enumerate(((-.05, .02), (.0, -.03), (.045, .02), (-.02, .035), (.02, .0))):
        foot, top = (-.170 + x, .264 + y, 1.78), (-.262 + x * 1.3, .272 + y * 1.3, 2.06 + .03 * (i % 3))
        # La pointe est au fond du carquois : la hampe reste visible jusqu'aux plumes.
        m.spike(top, tuple(f - (t - f) * .8 for f, t in zip(foot, top)), .013, "bois_clair")
        for k in range(2):
            a = k * math.pi / 2 + i
            dx, dy = math.cos(a) * .026, math.sin(a) * .026
            mid = tuple(f + (t - f) * .62 for f, t in zip(foot, top))
            for side in (1, -1):  # empennage visible des deux côtés, deux faces écartées d'un cheveu
                nx, ny = -dy * .06 * side, dx * .06 * side
                quad = [(mid[0] - dx, mid[1] - dy, mid[2]), (mid[0] + dx, mid[1] + dy, mid[2]), (top[0] + dx, top[1] + dy, top[2]), (top[0] - dx, top[1] - dy, top[2])]
                m.solid([(x + nx, y + ny, z) for x, y, z in quad], [(0, 1, 2, 3) if side < 0 else (3, 2, 1, 0)], "mana" if i == 1 else "lin")
    return m


def left_dagger():
    """Dague de parade : garde très large, recourbée vers la lame."""
    m = Mesh()
    grip(m, -.10, .09)
    m.gem((0, 0, -.120), .024, .022, .028, "or", sides=5)
    m.box((-.030, -.024, .086), (.030, .024, .116), "acier_sombre")
    for x in (-1, 1):
        m.spike((x * .020, 0, .100), (x * .150, 0, .130), .020, "acier_sombre", sides=5)
        m.spike((x * .135, 0, .115), (x * .165, 0, .230), .015, "acier_sombre", sides=5)
    blade(m, .11, .66, .034, .013, "acier", .22, fuller="mana")
    return m


def grimoire():
    """Livre fermé, tenu par le dos."""
    m = Mesh()
    m.box((-.035, -.150, -.170), (.035, .040, .170), "lin")
    for x in (-1, 1):
        m.box((x * .036 - .010, -.165, -.185), (x * .036 + .010, .050, .185), "marine")
        for y in (-.150, .036):
            for z in (-.170, .170):
                m.box((x * .036 - .016, y - .020, z - .020), (x * .036 + .016, y + .020, z + .020), "or")
        m.gem((x * .050, -.060, 0), .014, .045, .070, "mana", sides=6)
    m.box((-.046, .040, -.185), (.046, .058, .185), "bleu_nuit")
    return m


def club():
    m = Mesh()
    m.loft([(-.22, .028, .028, 0, 0, {}), (.20, .034, .033, 0, 0, {}), (.55, .070, .066, .012, 0, {}), (.82, .105, .098, .018, 0, {}), (1.00, .090, .086, .012, 0, {}), (1.06, .045, .045, .008, 0, {})], "bois", sides=7)
    grip(m, -.16, .08)
    for z in (.60, .86):
        m.loft([(z, .100 if z > .7 else .084, .096 if z > .7 else .080, .014, 0, {}), (z + .045, .112 if z > .7 else .090, .106 if z > .7 else .086, .015, 0, {})], "rouille", sides=7)
    for k in range(9):
        a, z = k * 2.4, .66 + (k % 3) * .13
        c, s = math.cos(a), math.sin(a)
        m.spike((.015 + c * .080, s * .075, z), (.015 + c * .185, s * .180, z + .03), .024, "os", sides=5)
    return m


def rusty_sword():
    m = Mesh()
    grip(m, -.12, .10)
    m.gem((0, 0, -.150), .030, .028, .036, "rouille", sides=5)
    m.box((-.130, -.022, .110), (.110, .022, .140), "rouille")
    # Lame ébréchée : le fil est entamé d'un côté.
    outline = [(-.050, .14), (-.052, .40), (-.030, .45), (-.050, .50), (-.046, .74), (-.022, .79), (-.042, .84), (-.034, 1.00), (.012, 1.10), (.040, .92), (.050, .14)]
    n = len(outline)
    m.solid([(x, -.012, z) for x, z in outline] + [(x, .012, z) for x, z in outline], [tuple(range(n)), tuple(reversed(range(n, 2 * n)))] + [((i + 1) % n, i, i + n, (i + 1) % n + n) for i in range(n)], "rouille")
    m.box((-.012, -.018, .16), (.014, .018, .82), "acier_sombre")
    return m


def bone_staff():
    """Bâton tordu du chaman : un petit crâne et des plumes."""
    m = Mesh()
    m.loft([(-.80, .018, .018, .02, 0, {}), (-.35, .026, .025, -.012, 0, {}), (.15, .025, .025, .016, 0, {}), (.60, .028, .027, -.018, 0, {}), (.90, .034, .032, .010, 0, {})], "bois", sides=6)
    m.loft([(.86, .060, .058, .010, -.01, {}), (.95, .095, .105, .010, -.01, {}), (1.05, .090, .100, .010, 0, {}), (1.12, .045, .055, .010, 0, {})], "os", sides=7)
    m.spike((.010, -.080, .93), (.010, -.200, .88), .050, "os", sides=5)
    for x in (-1, 1):
        m.gem((.010 + x * .042, -.100, .985), .024, .018, .026, "poison", sides=5)
        m.spike((.010 + x * .060, .010, 1.06), (.010 + x * .190, .030, 1.20), .026, "os_sombre", sides=5)
        for k in range(2):
            m.solid([(x * .030, .01, .80 - k * .06), (x * .060, .01, .79 - k * .06), (x * .110, .02, .56 - k * .06), (x * .075, .03, .60 - k * .06)], [(0, 1, 2, 3), (3, 2, 1, 0)], "violet_sombre")
    return m


def pickaxe():
    m = Mesh()
    m.loft([(-.30, .026, .024, 0, 0, {}), (.30, .024, .022, 0, 0, {}), (.80, .030, .028, 0, 0, {})], "bois", sides=6)
    grip(m, -.24, .02)
    m.box((-.050, -.042, .700), (.050, .042, .800), "acier_sombre")
    for x in (-1, 1):
        m.solid([(x * .045, -.034, .710), (x * .045, .034, .710), (x * .045, .034, .795), (x * .045, -.034, .795), (x * .240, -.022, .700), (x * .240, .022, .700), (x * .240, .022, .755), (x * .240, -.022, .755)],
                [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], "acier")
        m.spike((x * .235, 0, .727), (x * .400, 0, .640), .028, "acier", sides=5)
    return m


def leaf(m, z0, z1, width, thick, mat="acier"):
    """Fer de lance en feuille : étroit à la douille, large au tiers, effilé jusqu'à la pointe."""
    m.loft([(z0 + (z1 - z0) * k, width * w, thick * max(.25, w) ** .5, 0, 0, {}) for k, w in ((0, .36), (.16, .80), (.34, 1), (.62, .72), (1, .04))], mat, sides=4, phase=0)


def spear():
    """Lance du garde : hampe de frêne, fer en feuille, un lien de cuir."""
    m = Mesh()
    m.loft([(-1.10, .020, .020, 0, 0, {}), (-.30, .024, .024, 0, 0, {}), (.60, .023, .023, 0, 0, {}), (1.10, .019, .019, 0, 0, {})], "bois_clair", sides=8)
    m.spike((0, 0, -1.08), (0, 0, -1.20), .024, "acier_sombre", sides=6)
    m.loft([(-.16, .031, .031, 0, 0, {}), (.14, .031, .031, 0, 0, {})], "cuir_sombre", sides=8)
    m.loft([(1.02, .030, .030, 0, 0, {}), (1.16, .022, .022, 0, 0, {})], "acier_sombre", sides=8)
    leaf(m, 1.13, 1.54, .058, .018)
    return m


def hardened_stake():
    """Une perche écorcée à moitié, la pointe noircie au feu."""
    m = Mesh()
    m.loft([(-1.05, .024, .022, .020, 0, {}), (-.55, .027, .025, -.010, .006, {}), (-.05, .026, .025, .008, 0, {}), (.40, .028, .026, -.012, -.004, {}), (.86, .027, .025, .004, 0, {})], "bois", sides=6)
    m.loft([(.86, .027, .025, .004, 0, {}), (1.12, .026, .024, .002, 0, {})], "bois_clair", sides=6)
    m.spike((.002, 0, 1.12), (0, 0, 1.42), .028, "cuir_sombre", sides=6)
    m.loft([(-.16, .032, .030, 0, 0, {}), (.0, .034, .031, .004, 0, {}), (.14, .032, .030, .002, 0, {})], "lin", sides=6)
    m.spike((.012, .010, .44), (.062, .014, .53), .016, "bois_clair", sides=5)
    return m


def flint_spear():
    """La même perche, redressée, avec une feuille de silex dans la fente et trois tours de lien."""
    m = Mesh()
    m.loft([(-1.08, .023, .022, 0, 0, {}), (-.30, .026, .025, -.006, 0, {}), (.45, .026, .025, .006, 0, {}), (1.10, .025, .024, 0, 0, {})], "bois", sides=6)
    m.loft([(-.17, .032, .030, -.004, 0, {}), (.15, .032, .030, .002, 0, {})], "cuir", sides=6)
    m.solid([(-.020, -.012, 1.02), (.020, -.012, 1.02), (.074, -.016, 1.19), (.058, -.014, 1.32), (.006, -.004, 1.50), (-.062, -.014, 1.30), (-.070, -.016, 1.18)]
            + [(-.020, .012, 1.02), (.020, .012, 1.02), (.074, .016, 1.19), (.058, .014, 1.32), (.006, .004, 1.50), (-.062, .014, 1.30), (-.070, .016, 1.18)],
            [tuple(range(7)), tuple(reversed(range(7, 14)))] + [((i + 1) % 7, i, i + 7, (i + 1) % 7 + 7) for i in range(7)], "acier_sombre")
    wrap(m, [(1.00, 0), (1.05, 0), (1.10, 0)], .034)
    return m


def boar_spear():
    """Épieu de veneur : large fer en feuille et deux oreilles recourbées vers l'avant, en V."""
    m = Mesh()
    m.loft([(-1.08, .022, .022, 0, 0, {}), (0, .027, .026, 0, 0, {}), (1.02, .024, .024, 0, 0, {})], "bois", sides=8)
    m.spike((0, 0, -1.06), (0, 0, -1.17), .026, "acier_sombre", sides=6)
    m.loft([(-.18, .034, .033, 0, 0, {}), (.16, .034, .033, 0, 0, {})], "cuir_sombre", sides=8)
    m.loft([(.96, .034, .034, 0, 0, {}), (1.14, .026, .026, 0, 0, {})], "acier_sombre", sides=8)
    for s in (-1, 1):
        m.spike((s * .020, 0, 1.03), (s * .135, 0, 1.17), .024, "acier_sombre", sides=5)
    leaf(m, 1.11, 1.60, .080, .020)
    return m


# ───────────── Armes de fortune : du bois, de la pierre, de la fibre. Rien n'y luit. ─────────────

def wrap(m, points, r, mat="corde", axis="z", sides=6):
    """Quelques tours de lien : (position le long de l'axe, décalage)."""
    for z, dx in points:
        m.loft([(z - .012, r, r * .92, dx, 0, {}), (z, r * 1.12, r * 1.04, dx, 0, {}), (z + .012, r, r * .92, dx, 0, {})], mat, axis=axis, sides=sides)


def rough_bow():
    """Une branche courbée au genou, à peine écorcée, et une corde de fibres."""
    m = Mesh()
    top = [(0, -.012, .034, .031), (.13, -.034, .031, .028), (.30, -.040, .034, .031), (.44, -.058, .025, .023), (.62, .030, .024, .021), (.78, .180, .016, .015), (.89, .325, .012, .011), (.95, .350, .007, .007)]
    low = [(.15, -.022, .032, .030), (.36, -.066, .028, .025), (.52, -.012, .029, .027), (.66, .066, .020, .019), (.80, .215, .017, .015), (.90, .330, .012, .011), (.95, .345, .008, .008)]
    m.loft([(-y, a, b, x, 0, {}) for y, x, a, b in reversed(low)] + [(y, a, b, x, 0, {}) for y, x, a, b in top], "bois", axis="y", sides=6)
    m.loft([(-.10, .038, .036, -.020, 0, {}), (0, .041, .037, -.013, 0, {}), (.10, .038, .036, -.028, 0, {})], "lin", axis="y", sides=6)
    # Deux nœuds et un moignon de rameau oubliés.
    m.spike((-.045, .30, .010), (-.115, .34, .035), .020, "bois_clair", sides=5)
    m.gem((-.050, -.37, .010), .026, .034, .026, "bois_clair", sides=5)
    wrap(m, [(.875, .305), (.850, .270)], .018, axis="y")
    wrap(m, [(-.875, .300), (-.850, .268)], .018, axis="y")
    m.box((.320, -.890, -.006), (.332, .890, .006), "corde")
    return m


def patched_bow():
    """Arc de maraudeur : une branche cassée, éclissée d'os et de chiffon."""
    m = Mesh()
    curve = [(0, -.010, .034, .026), (.14, -.030, .030, .024), (.38, -.055, .028, .020), (.62, .045, .022, .016), (.80, .205, .016, .013), (.90, .330, .010, .009), (.96, .345, .006, .006)]
    m.loft([(-y, a, b, x, 0, {}) for y, x, a, b in reversed(curve[1:])] + [(y, a, b, x, 0, {}) for y, x, a, b in curve], "cuir_sombre", axis="y", sides=6)
    m.loft([(.26, .020, .030, -.076, 0, {}), (.50, .018, .028, -.052, 0, {})], "os", axis="y", sides=5)
    for y, x in ((.28, -.050), (.33, -.053), (.46, -.036), (.50, -.018)):
        m.loft([(y - .020, .044, .034, x, 0, {}), (y + .018, .042, .035, x, 0, {})], "lin", axis="y", sides=6)
    m.loft([(-.09, .036, .030, -.030, 0, {}), (.09, .036, .030, -.022, 0, {})], "rouille", axis="y", sides=6)
    m.solid([(-.036, -.10, -.010), (-.036, -.06, -.010), (-.060, -.05, -.150), (-.070, -.10, -.190)], [(0, 1, 2, 3), (3, 2, 1, 0)], "bordeaux")
    m.box((.326, -.900, -.004), (.334, .900, .004), "corde")
    return m


def gnarled_staff():
    """Une racine redressée au feu, plus grosse en haut, qui se fourche."""
    m = Mesh()
    m.loft([(-.86, .020, .019, .020, .006, {}), (-.52, .027, .025, -.018, 0, {}), (-.34, .036, .033, -.010, .006, {}), (-.10, .027, .026, .014, 0, {}), (.22, .028, .027, -.006, -.006, {}), (.40, .040, .037, -.020, 0, {}), (.62, .032, .030, .004, .004, {}), (.80, .044, .042, .012, 0, {}), (.88, .038, .036, .010, 0, {})], "bois", sides=7)
    m.spike((.010, 0, .84), (.105, .010, 1.08), .034, "bois", sides=6)
    m.spike((.004, 0, .84), (-.090, -.012, 1.01), .030, "bois", sides=6)
    m.spike((-.030, 0, .40), (-.100, .010, .47), .018, "bois_clair", sides=5)
    m.gem((-.036, .010, -.33), .020, .022, .034, "bois_clair", sides=5)
    m.loft([(-.06, .034, .032, .010, 0, {}), (.14, .034, .032, -.002, 0, {})], "lin", sides=6)
    wrap(m, [(-.06, .011), (.14, -.002)], .035)
    return m


def flint_knife():
    """Un éclat de silex dans une branche fendue."""
    m = Mesh()
    m.loft([(-.13, .026, .024, .004, 0, {}), (-.02, .029, .026, 0, 0, {}), (.10, .032, .028, 0, 0, {})], "bois", sides=6)
    outline = [(-.036, .06), (-.058, .20), (-.046, .29), (-.052, .36), (-.018, .50), (.010, .56), (.030, .44), (.046, .36), (.040, .27), (.052, .20), (.034, .06)]
    n = len(outline)
    ridge = [(x * .35, z) for x, z in outline]
    front = [(x, 0, z) for x, z in outline]
    for y in (-1, 1):
        inner = [(x, y * .022, .06 + (z - .06) * .88) for x, z in ridge]
        faces = [((i + 1) % n, i, i + n, (i + 1) % n + n) if y > 0 else (i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
        m.solid(front + inner, faces + [tuple(range(n, 2 * n)) if y < 0 else tuple(reversed(range(n, 2 * n)))], "ardoise" if y < 0 else "pierre")
    wrap(m, [(.045, 0), (.075, 0), (.105, 0)], .034)
    return m


def bark_shield():
    """Trois planches d'écorce liées sur deux traverses."""
    m = Mesh()
    for x0, x1, z0, z1, mat in ((-.350, -.125, -.300, .270, "bois"), (-.115, .115, -.390, .380, "bois"), (.125, .345, -.260, .320, "bois")):
        mid = (x0 + x1) / 2
        outline = [(x0, z0 + .05), (x0 + .02, z1 - .06), (mid - .02, z1), (x1 - .01, z1 - .04), (x1, z0 + .03), (mid + .03, z0)]
        n = len(outline)
        m.solid([(x, -.050 - .10 * (.16 - x * x), z) for x, z in outline] + [(x, -.004 - .10 * (.16 - x * x), z) for x, z in outline], [tuple(range(n)), tuple(reversed(range(n, 2 * n)))] + [((i + 1) % n, i, i + n, (i + 1) % n + n) for i in range(n)], mat)
        # Une bande d'écorce arrachée laisse voir le bois clair.
        y = -.053 - .10 * (.16 - mid * mid)
        m.solid([(mid - .045, y, z0 + .16), (mid + .030, y, z0 + .13), (mid + .045, y, z1 - .20), (mid - .020, y, z1 - .16)], [(0, 1, 2, 3)], "bois_clair")
    for z in (-.170, .190):
        m.box((-.330, -.086, z - .022), (.330, -.066, z + .022), "corde")
        for x in (-.240, 0, .240):
            m.box((x - .018, -.096, z - .040), (x + .018, -.080, z + .040), "corde")
    m.box((-.030, .000, -.16), (.030, .050, .16), "cuir_sombre")
    return m


# ───────────── Armes de fortune, améliorées par étapes ─────────────

def limbs(m, curve, mat, sides=6):
    """Les deux branches d'un arc, l'une à l'image de l'autre."""
    m.loft([(-y, a, b, x, 0, {}) for y, x, a, b in reversed(curve[1:])] + [(y, a, b, x, 0, {}) for y, x, a, b in curve], mat, axis="y", sides=sides)


def braced_bow():
    """Le même arc, écorcé, redressé, et tenu par des liens là où il pliait mal."""
    m = Mesh()
    curve = [(0, -.014, .036, .030), (.14, -.036, .032, .027), (.34, -.050, .029, .025), (.54, .000, .024, .021), (.74, .145, .018, .016), (.88, .310, .012, .011), (.95, .345, .007, .007)]
    limbs(m, curve, "bois")
    m.loft([(-.11, .040, .036, -.026, 0, {}), (0, .044, .038, -.014, 0, {}), (.11, .040, .036, -.026, 0, {})], "cuir", axis="y", sides=6)
    for side in (-1, 1):
        for y, x in ((.30, -.052), (.36, -.046), (.58, .020), (.63, .054)):
            m.loft([(side * y - .016, .037, .032, x, 0, {}), (side * y + .016, .037, .032, x, 0, {})], "corde", axis="y", sides=6)
        wrap(m, [(side * .885, .312), (side * .860, .282)], .019, axis="y")
    m.box((.322, -.895, -.005), (.332, .895, .005), "corde")
    return m


def ash_bow():
    """Un vrai arc : frêne poli, poignée gainée, poupées de corne recourbées vers l'avant."""
    m = Mesh()
    curve = [(0, -.004, .040, .032), (.10, -.024, .034, .027), (.30, -.070, .034, .021), (.52, -.030, .030, .019), (.72, .110, .024, .017), (.86, .260, .017, .014), (.94, .315, .013, .012)]
    limbs(m, curve, "bois_clair")
    m.loft([(-.13, .037, .032, -.034, 0, {}), (-.06, .044, .036, -.016, 0, {}), (.06, .044, .036, -.016, 0, {}), (.13, .037, .032, -.034, 0, {})], "cuir_sombre", axis="y", sides=6)
    for side in (-1, 1):
        # Les poupées : une corne claire qui repart vers l'avant, au-delà de la corde.
        m.spike((.312, side * .92, 0), (.250, side * 1.06, 0), .020, "os", sides=6)
        m.loft([(side * .145 - .014, .042, .035, -.036, 0, {}), (side * .145 + .014, .042, .035, -.036, 0, {})], "cuivre", axis="y", sides=6)
        m.loft([(side * .52 - .012, .035, .024, -.030, 0, {}), (side * .52 + .012, .035, .024, -.028, 0, {})], "bordeaux", axis="y", sides=6)
    m.box((.306, -.925, -.004), (.314, .925, .004), "corde")
    return m


def flint_blade(m, outline, z0, thick):
    """Une lame de pierre à deux faces taillées : le même contour, une arête au milieu."""
    n = len(outline)
    front = [(x, 0, z) for x, z in outline]
    for y in (-1, 1):
        inner = [(x * .35, y * thick, z0 + (z - z0) * .88) for x, z in outline]
        faces = [((i + 1) % n, i, i + n, (i + 1) % n + n) if y > 0 else (i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
        m.solid(front + inner, faces + [tuple(range(n, 2 * n)) if y < 0 else tuple(reversed(range(n, 2 * n)))], "ardoise" if y < 0 else "pierre")


def bound_flint():
    """L'éclat retaillé en feuille, enfoncé dans un manche gainé."""
    m = Mesh()
    m.loft([(-.14, .030, .027, 0, 0, {}), (-.10, .025, .022, 0, 0, {}), (0, .029, .025, 0, 0, {}), (.10, .034, .029, 0, 0, {})], "cuir", sides=6)
    m.gem((0, 0, -.150), .030, .027, .022, "bois", sides=6)
    flint_blade(m, [(-.040, .07), (-.056, .20), (-.054, .33), (-.034, .46), (0, .60), (.034, .46), (.054, .33), (.056, .20), (.040, .07)], .07, .024)
    wrap(m, [(.060, 0), (.090, 0), (.120, 0)], .037)
    return m


def huntsman_knife():
    """Couteau de veneur : lame de fer large, dos droit, manche de corne."""
    m = Mesh()
    m.loft([(-.13, .031, .024, .008, 0, {}), (-.06, .026, .021, .002, 0, {}), (.02, .029, .023, 0, 0, {}), (.09, .027, .022, 0, 0, {})], "os", sides=6)
    m.gem((.010, 0, -.142), .034, .027, .020, "acier_sombre", sides=6)
    m.box((-.062, -.021, .088), (.050, .021, .114), "acier_sombre")
    chipped(m, [(-.044, .11), (-.052, .28), (-.050, .42), (-.026, .55), (.022, .64), (.034, .52), (.034, .11)], .012, "acier")
    m.box((.004, -.016, .13), (.022, .016, .46), "acier_sombre")
    for z in (-.05, .03):
        m.gem((0, -.024, z), .010, .006, .010, "cuivre", sides=5)
        m.gem((0, .024, z), .010, .006, .010, "cuivre", sides=5)
    return m


def shod_staff():
    """La racine écorcée : talon de pierre, tête cerclée de liens, prise de cuir."""
    m = Mesh()
    m.loft([(-.84, .024, .023, .012, .004, {}), (-.50, .028, .026, -.010, 0, {}), (-.10, .029, .028, .008, 0, {}), (.30, .031, .029, -.006, 0, {}), (.62, .035, .033, .002, .002, {}), (.86, .044, .041, .006, 0, {})], "bois", sides=7)
    m.gem((.013, .004, -.86), .040, .038, .060, "pierre", sides=6)
    m.spike((.006, 0, .82), (.085, .008, 1.04), .034, "bois", sides=6)
    m.spike((.004, 0, .82), (-.075, -.010, 1.04), .034, "bois", sides=6)
    m.gem((.004, 0, .955), .050, .046, .062, "pierre", sides=6)
    wrap(m, [(.86, .006), (.83, .006), (.80, .005)], .050)
    m.loft([(-.10, .036, .034, .008, 0, {}), (.18, .036, .034, -.002, 0, {})], "cuir", sides=6)
    return m


def wayfarer_staff():
    """Le bâton du marcheur : hampe droite et claire, viroles de fer, une tête refermée sur une pierre pâle."""
    m = Mesh()
    m.loft([(-.84, .024, .023, 0, 0, {}), (-.40, .028, .027, 0, 0, {}), (.20, .029, .028, 0, 0, {}), (.80, .034, .032, 0, 0, {})], "bois_clair", sides=7)
    m.loft([(-.94, .010, .010, 0, 0, {}), (-.86, .031, .030, 0, 0, {}), (-.76, .031, .030, 0, 0, {})], "acier_sombre", sides=7)
    m.loft([(.72, .040, .038, 0, 0, {}), (.80, .042, .040, 0, 0, {})], "acier_sombre", sides=7)
    for x in (-1, 1):
        m.loft([(.80, .024, .026, x * .018, 0, {}), (.92, .022, .024, x * .078, 0, {}), (1.03, .018, .020, x * .070, 0, {}), (1.12, .006, .007, x * .020, 0, {})], "bois", sides=5)
    m.gem((0, 0, .960), .040, .038, .062, "mana", sides=6)
    m.loft([(-.12, .036, .034, 0, 0, {}), (.20, .036, .034, 0, 0, {})], "cuir_sombre", sides=6)
    for z in (-.13, .21):
        m.loft([(z - .012, .038, .036, 0, 0, {}), (z + .012, .038, .036, 0, 0, {})], "cuivre", sides=6)
    return m


def heater(m, scale, y0, y1, mat, bulge=.10):
    """Un écu : haut droit, flancs qui se rejoignent en pointe, à peine bombé."""
    outline = [(-.34, .34), (-.17, .37), (0, .38), (.17, .37), (.34, .34), (.345, .10), (.28, -.14), (.15, -.32), (0, -.43), (-.15, -.32), (-.28, -.14), (-.345, .10)]
    points = [(x * scale, z * scale) for x, z in outline]
    n = len(points)
    front = [(x, y0 - bulge * (.16 - x * x), z) for x, z in points]
    back = [(x, y1 - bulge * (.16 - x * x), z) for x, z in points]
    # L'arête du milieu est poussée en avant : la lumière coupe l'écu en deux.
    ridge = [(0, y0 - .050, .30 * scale), (0, y0 - .050, -.30 * scale)]
    v = front + back + ridge
    a, b = 2 * n, 2 * n + 1
    faces = [(2, 1, a), (1, 0, a), (0, 11, a), (11, 10, a), (10, b, a), (10, 9, b), (9, 8, b), (8, 7, b), (7, 6, b), (6, a, b), (6, 5, a), (5, 4, a), (4, 3, a), (3, 2, a)]
    m.solid(v, faces + [tuple(reversed(range(n, 2 * n)))] + [((i + 1) % n, i, i + n, (i + 1) % n + n) for i in range(n)], mat)


def hide_shield():
    """Les planches retaillées en écu, sous une peau tendue et lacée."""
    m = Mesh()
    heater(m, 1.0, -.050, -.010, "bois")
    heater(m, .88, -.066, -.045, "cuir")
    for x, z in ((-.305, .27), (.305, .27), (-.315, .07), (.315, .07), (-.245, -.14), (.245, -.14), (-.115, -.30), (.115, -.30), (0, .335)):
        y = -.066 - .10 * (.16 - x * x)
        m.box((x - .022, y - .012, z - .012), (x + .022, y + .012, z + .012), "corde")
    m.box((-.030, .000, -.16), (.030, .050, .16), "cuir_sombre")
    return m


def traveller_shield():
    """Écu du voyageur : bois peint, bord ferré, une bosse au milieu et une bande claire."""
    m = Mesh()
    heater(m, 1.0, -.052, -.008, "acier_sombre")
    heater(m, .90, -.072, -.045, "marine")
    m.solid([(-.035, -.126, .300), (.035, -.126, .300), (.035, -.126, -.285), (0, -.126, -.345), (-.035, -.126, -.285)], [(0, 1, 2, 3, 4), (4, 3, 2, 1, 0)], "os")
    m.loft([(-.100, .095, .095, 0, .02, {}), (-.150, .078, .078, 0, .02, {}), (-.178, .030, .030, 0, .02, {})], "acier", axis="y", sides=8)
    for x, z in ((-.275, .285), (.275, .285), (-.280, .05), (.280, .05), (-.16, -.24), (.16, -.24)):
        m.gem((x, -.080 - .10 * (.16 - x * x), z), .018, .012, .018, "cuivre", sides=5)
    m.box((-.030, .000, -.16), (.030, .050, .16), "cuir_sombre")
    return m


# ───────────── Armes ramassées sur les vaincus ─────────────

def chipped(m, outline, thick, mat):
    n = len(outline)
    m.solid([(x, -thick, z) for x, z in outline] + [(x, thick, z) for x, z in outline], [tuple(range(n)), tuple(reversed(range(n, 2 * n)))] + [((i + 1) % n, i, i + n, (i + 1) % n + n) for i in range(n)], mat)


def rusty_dagger():
    m = Mesh()
    m.loft([(-.11, .025, .022, 0, 0, {}), (-.02, .029, .025, 0, 0, {}), (.09, .025, .022, 0, 0, {})], "lin", sides=6)
    m.gem((0, 0, -.130), .026, .024, .026, "rouille", sides=5)
    m.box((-.072, -.020, .086), (.050, .020, .108), "rouille")
    chipped(m, [(-.040, .11), (-.041, .26), (-.020, .29), (-.038, .33), (-.032, .46), (-.006, .58), (.020, .50), (.036, .38), (.018, .35), (.038, .31), (.040, .11)], .010, "rouille")
    m.box((-.010, -.015, .12), (.012, .015, .44), "acier_sombre")
    return m


def notched_axe():
    m = Mesh()
    m.loft([(-.24, .025, .023, .006, 0, {}), (.10, .026, .024, -.004, 0, {}), (.50, .027, .025, .006, 0, {}), (.93, .025, .023, 0, 0, {})], "bois", sides=6)
    m.loft([(-.12, .031, .029, 0, 0, {}), (.08, .031, .029, 0, 0, {})], "lin", sides=6)
    m.box((-.056, -.040, .66), (.050, .040, .85), "rouille")
    outline = [(-.05, .83), (-.18, .90), (-.32, .97), (-.350, .86), (-.300, .81), (-.365, .76), (-.355, .66), (-.290, .64), (-.330, .57), (-.300, .50), (-.18, .63), (-.05, .67)]
    n = len(outline)
    depth = [.021 if x > -.28 else .006 for x, _ in outline]
    m.solid([(x, -d, z) for (x, z), d in zip(outline, depth)] + [(x, d, z) for (x, z), d in zip(outline, depth)], [tuple(range(n)), tuple(reversed(range(n, 2 * n)))] + [((i + 1) % n, i, i + n, (i + 1) % n + n) for i in range(n)], "acier_sombre")
    # Le manche a fendu : une ligature le tient.
    wrap(m, [(.42, .004), (.46, .005), (.50, .006)], .033)
    m.spike((0, 0, .90), (.010, 0, .99), .026, "bois_clair")
    return m


def dented_shield():
    """Bouclier rond de bandit : planches nues, cerclage tordu, un quartier manquant."""
    m = Mesh()
    k = 14
    gone = {3, 4}
    rim = [(math.cos((i + .5) / k * math.tau) * (.255 if i in gone else .405), math.sin((i + .5) / k * math.tau) * (.250 if i in gone else .405)) for i in range(k)]
    m.solid([(x, -.050, z) for x, z in rim] + [(x, .012, z) for x, z in rim] + [(0, -.085, 0)], [(i, (i + 1) % k, 2 * k) for i in range(k)] + [tuple(reversed(range(k, 2 * k)))] + [((i + 1) % k, i, i + k, (i + 1) % k + k) for i in range(k)], "bois")
    for i in range(k):
        j = (i + 1) % k
        if {i, j} & gone:
            continue
        a, b = rim[i], rim[j]
        grow = 1.09
        ring = [(a[0] * .97, a[1] * .97), (b[0] * .97, b[1] * .97), (b[0] * grow, b[1] * grow), (a[0] * grow, a[1] * grow)]
        m.solid([(x, -.064, z) for x, z in ring] + [(x, .024, z) for x, z in ring], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], "rouille")
    for x in (-.135, .135):
        m.solid([(x - .008, -.084 + abs(x) * .22, -.33), (x + .008, -.084 + abs(x) * .22, -.33), (x + .008, -.084 + abs(x) * .22, .22), (x - .008, -.084 + abs(x) * .22, .22)], [(0, 1, 2, 3)], "cuir_sombre")
    m.loft([(-.070, .115, .110, 0, 0, {}), (-.125, .095, .090, .008, .006, {}), (-.150, .040, .040, .016, .010, {})], "acier_sombre", axis="y", sides=8)
    m.box((-.030, .010, -.16), (.030, .055, .16), "cuir_sombre")
    return m


def wooden_sword():
    """L'épée d'entraînement : une planche taillée, un manche ficelé."""
    m = Mesh()
    grip(m, -.13, .11, "lin")
    m.box((-.028, -.026, -.190), (.028, .026, -.130), "bois")
    m.box((-.135, -.030, .110), (.135, .030, .160), "bois")
    m.loft([(.16, .060, .024, 0, 0, {}), (.70, .060, .024, 0, 0, {}), (1.02, .054, .022, 0, 0, {}), (1.14, .020, .014, 0, 0, {})], "bois_clair", sides=4, phase=0)
    wrap(m, [(.20, 0), (.235, 0)], .064)
    return m


def worn_sword():
    """L'épée usée : du vrai acier, terni, le fil entamé."""
    m = Mesh()
    grip(m, -.13, .11, "cuir")
    m.gem((0, 0, -.160), .032, .030, .038, "acier_sombre", sides=5)
    m.box((-.140, -.026, .110), (.125, .026, .145), "acier_sombre")
    chipped(m, [(-.058, .145), (-.058, .36), (-.036, .40), (-.057, .45), (-.053, .70), (-.028, .75), (-.050, .80), (-.044, .98), (-.004, 1.13), (.040, 1.00), (.050, .62), (.034, .58), (.053, .53), (.058, .145)], .011, "acier")
    m.box((-.012, -.017, .16), (.012, .017, .88), "acier_sombre")
    wrap(m, [(.02, 0), (.055, 0)], .032)
    return m


def steel_sword():
    """L'épée d'acier : lame large et droite, garde aux bras relevés, poignée bleue."""
    m = Mesh()
    grip(m, -.15, .11, "marine")
    m.gem((0, 0, -.190), .042, .036, .050, "acier", sides=6)
    m.gem((0, -.034, -.190), .016, .010, .020, "mana", sides=5)
    for s in (-1, 1):
        m.loft([(0, .036, .032, 0, .136, {}), (.11, .026, .026, 0, .140, {}), (.185, .012, .016, 0, .185, {})] if s > 0 else [(-.185, .012, .016, 0, .185, {}), (-.11, .026, .026, 0, .140, {}), (0, .036, .032, 0, .136, {})], "acier", axis="x", sides=6)
    m.gem((0, 0, .140), .050, .044, .050, "acier_sombre", sides=6)
    m.gem((0, -.040, .140), .022, .014, .026, "mana", sides=5)
    m.gem((0, .040, .140), .022, .014, .026, "mana", sides=5)
    blade(m, .17, 1.20, .074, .019, point=.16, fuller="acier_sombre")
    return m


def arrow():
    m = Mesh()
    m.loft([(-.46, .011, .011, 0, 0, {}), (.40, .011, .011, 0, 0, {})], "bois_clair", sides=6)
    m.loft([(.36, .017, .016, 0, 0, {}), (.40, .052, .014, 0, 0, {}), (.56, .002, .002, 0, 0, {})], "acier", sides=4, phase=0)
    for k in range(3):
        a = k * math.tau / 3 + .4
        dx, dy = math.cos(a), math.sin(a)
        n = (-dy * .003, dx * .003)
        flat = [(.010, -.24), (.058, -.31), (.058, -.46), (.010, -.42)]
        points = [(dx * r + s * n[0], dy * r + s * n[1], z) for s in (-1, 1) for r, z in flat]
        m.solid(points, [(0, 1, 2, 3), (7, 6, 5, 4)] + [((i + 1) % 4, i, i + 4, (i + 1) % 4 + 4) for i in range(4)], "mana" if k == 0 else "lin")
    return m


WEAPONS = {"fourreau": scabbard, "carquois": quiver, "epee_courte": short_sword, "dague": dagger, "hache": axe, "baton": staff, "arc_chasse": hunting_bow, "bouclier_rond": round_shield,
           "dague_gauche": left_dagger, "grimoire": grimoire, "massue": club, "epee_rouillee": rusty_sword, "baton_os": bone_staff, "pioche": pickaxe, "lance": spear, "epieu_durci": hardened_stake, "lance_silex": flint_spear, "epieu_veneur": boar_spear,
           "arc_degrossi": rough_bow, "arc_rapiece": patched_bow, "baton_noueux": gnarled_staff, "couteau_silex": flint_knife, "ecu_ecorce": bark_shield,
           "dague_rouillee": rusty_dagger, "hache_ebrechee": notched_axe, "bouclier_cabosse": dented_shield,
           "arc_raidi": braced_bow, "arc_frene": ash_bow, "silex_emmanche": bound_flint, "couteau_veneur": huntsman_knife, "baton_ferre": shod_staff,
           "baton_marcheur": wayfarer_staff, "ecu_peau": hide_shield, "ecu_voyageur": traveller_shield,
           "epee_bois": wooden_sword, "epee_enfant": child_sword, "epee_usee": worn_sword, "epee_acier": steel_sword, "fleche": arrow}


from armes_niveaux import TIERS  # noqa: E402  (elles se servent des formes d'ici)

WEAPONS.update(TIERS)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    for name, build in WEAPONS.items():
        if args[2:] and name not in args[2:]:
            continue
        reset()
        mesh = build()
        obj = mesh.finish(name)
        chisel(obj, bevel=.005, longest=.6, reach=.12, floor=.5, ground=False)
        if len(args) > 1:
            render_sheet(None, args[1], [(name, None, 0, 25, 2.4)], .2)
        export(os.path.join(args[0], "Generated", "weapons", name + ".glb"), [obj])
        print(f"ARME : {name}.glb ({mesh.triangles} triangles)")


if __name__ == "__main__":
    main()
