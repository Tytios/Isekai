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
        m.spike(foot, top, .010, "bois_clair")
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


def spear():
    """Lance du garde : hampe de frêne, fer en feuille, un lien de cuir."""
    m = Mesh()
    m.loft([(-1.10, .020, .020, 0, 0, {}), (-.30, .024, .024, 0, 0, {}), (.60, .023, .023, 0, 0, {}), (1.10, .019, .019, 0, 0, {})], "bois_clair", sides=8)
    m.spike((0, 0, -1.08), (0, 0, -1.20), .024, "acier_sombre", sides=6)
    grip(m, -.16, .14)
    m.loft([(1.02, .030, .030, 0, 0, {}), (1.16, .022, .022, 0, 0, {})], "acier_sombre", sides=8)
    blade(m, 1.14, 1.52, .052, .016, point=.24)
    return m


WEAPONS = {"fourreau": scabbard, "carquois": quiver, "epee_courte": short_sword, "dague": dagger, "hache": axe, "baton": staff, "arc_chasse": hunting_bow, "bouclier_rond": round_shield,
           "dague_gauche": left_dagger, "grimoire": grimoire, "massue": club, "epee_rouillee": rusty_sword, "baton_os": bone_staff, "pioche": pickaxe, "lance": spear}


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


main()
