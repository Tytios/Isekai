"""Armes par niveau : acier, chitine, givre, maudites, dragon (données : Tools/generer_equipement.py).

Mêmes conventions que generer_armes.py, qui les ajoute à sa liste. Chaque matière a sa silhouette, reconnaissable en ombre chinoise ;
les lames ont des plats nets de chaque côté : la place des futures gravures runiques.
"""
import math

from atelier import Mesh

# Couleurs de chaque matière : plat, tranchant, garde, prise, joyau.
LOOK = {
    "acier": ("acier_sombre", "acier", "acier_sombre", "cuir_sombre", "or"), "chitine": ("chitine", "chitine_dorees", "chitine_noire", "cuir_sombre", "chitine_dorees"),
    "givre": ("glace", "toison_blanche", "acier", "marine", "eclair"), "maudite": ("acier_noir", "acier", "acier_sombre", "nuit", "poison"),
    "dragon": ("dragon", "croc", "or", "cuir_sombre", "braise"),
}


def edged(m, rows, thick, flat, edge, bevel=.45):
    """Lame qui suit une ligne : (x, z, demi-largeur gauche, demi-largeur droite). Deux plats, deux biseaux clairs."""
    n, ids = len(rows), []
    for k, (x, z, left, right) in enumerate(rows):
        (x0, z0), (x1, z1) = rows[max(0, k - 1)][:2], rows[min(n - 1, k + 1)][:2]
        long = math.hypot(x1 - x0, z1 - z0) or 1
        nx, nz = (z1 - z0) / long, -(x1 - x0) / long  # vers la droite de la ligne
        t = thick * min(1, (left + right) / .05) ** .5
        at = lambda side, y: (x + nx * side, y, z + nz * side)
        ids.append([m.vert(p, {}) for p in (at(-left, 0), at(-left * (1 - bevel), -t), at(right * (1 - bevel), -t), at(right, 0), at(right * (1 - bevel), t), at(-left * (1 - bevel), t))])
    for a, b in zip(ids, ids[1:]):
        for i in range(6):
            j = (i + 1) % 6
            m.add((a[i], a[j], b[j], b[i]), flat if i in (1, 4) else edge)
    m.add(tuple(reversed(ids[0])), flat)
    m.add(tuple(ids[-1]), edge)


def facet(m, outline, thick, flat, edge, center, shrink=.62):
    """Fer de hache : un contour effilé tout autour d'un plat épais."""
    area = sum(x0 * z1 - x1 * z0 for (x0, z0), (x1, z1) in zip(outline, outline[1:] + outline[:1]))
    outline = outline if area < 0 else outline[::-1]
    n, (cx, cz) = len(outline), center
    rim = [(x, 0, z) for x, z in outline]
    for y in (-1, 1):
        inner = [(cx + (x - cx) * shrink, y * thick, cz + (z - cz) * shrink) for x, z in outline]
        ids = [m.vert(p, {}) for p in rim + inner]
        for i in range(n):
            j = (i + 1) % n
            face = (i, j, j + n, i + n)
            m.add([ids[k] for k in (face if y < 0 else reversed(face))], edge)
        face = range(n, 2 * n)
        m.add([ids[k] for k in (face if y < 0 else reversed(face))], flat)


def curve(m, points, r, mat, sides=6):
    """Corne, croc ou griffe le long d'une courbe, du plus gros au plus fin."""
    m.strand([(x, y, z) for x, y, z in points], r, r, mat, {}, None, sides, None, lambda t: 1.05 - .95 * t)


def hilt(m, look, z0=-.14, z1=.11, r=.026):
    _, _, metal, grip, gem = LOOK[look]
    m.loft([(z0, r * .9, r * .8, 0, 0, {}), ((z0 + z1) / 2, r * 1.12, r, 0, 0, {}), (z1, r * .9, r * .8, 0, 0, {})], grip, sides=6)
    m.gem((0, 0, z0 - .035), r * 1.5, r * 1.3, r * 1.6, metal, sides=6)
    m.gem((0, -r * 1.25, z0 - .035), r * .6, r * .4, r * .7, gem, sides=5)


def guard(m, look, z, wide):
    """La garde dit déjà d'où vient l'arme."""
    _, edge, metal, _, gem = LOOK[look]
    if look == "chitine":
        for s in (-1, 1):
            curve(m, [(s * .015, 0, z), (s * wide * .75, 0, z - .012), (s * wide, 0, z + .060), (s * wide * .72, 0, z + .135)], .026, edge)
    elif look == "givre":
        for s in (-1, 1):
            m.spike((s * .010, 0, z), (s * wide, 0, z + .020), .030, "glace", sides=5)
            m.spike((s * .030, 0, z + .005), (s * wide * .62, 0, z + .090), .020, "glace", sides=5)
    elif look == "maudite":
        for s in (-1, 1):
            curve(m, [(s * .010, 0, z + .010), (s * wide * .60, 0, z + .030), (s * wide, 0, z - .020), (s * wide * .95, 0, z - .100)], .028, metal)
    elif look == "dragon":
        for s in (-1, 1):
            for k in range(2):
                curve(m, [(s * .015, 0, z), (s * wide * (.9 - .3 * k), 0, z + .010 - .02 * k), (s * wide * (1.05 - .3 * k), 0, z + .085 - .02 * k)], .024 - .004 * k, metal)
    else:
        m.box((-wide, -.024, z - .016), (wide, .024, z + .016), metal)
    m.gem((0, 0, z), .046, .042, .046, metal, sides=6)
    for y in (-1, 1):
        m.gem((0, y * .038, z), .020, .014, .024, gem, sides=5)


def fuller(m, points, y, mat, r=.0065):
    """Fêlure lumineuse au ras des deux plats."""
    for side in (-1, 1):
        m.strand([(x, side * y, z) for x, z in points], r, .003, mat, {}, lambda p: (0, side, 0), 4, None, lambda t: 1.1 - .6 * t)


def sword(look):
    def make():
        m, (flat, edge, *_, gem) = Mesh(), LOOK[look]
        hilt(m, look)
        guard(m, look, .140, .165)
        if look == "chitine":  # faucille de mandibule, dentelée du côté qui mord
            rows = [(.000, .16, .050, .050), (.006, .34, .052, .046), (.014, .50, .070, .046), (.018, .52, .046, .046), (.022, .68, .066, .044), (.022, .70, .042, .044), (.014, .86, .058, .040), (.010, .88, .036, .038), (-.016, 1.03, .036, .028), (-.062, 1.18, .004, .004)]
            edged(m, rows, .019, flat, edge)
        elif look == "givre":  # trois cristaux qui ont poussé ensemble
            edged(m, [(0, .16, .046, .046), (0, .50, .060, .060), (0, .92, .052, .052), (0, 1.22, .003, .003)], .026, flat, edge, .55)
            for s, z, long in ((-1, .24, .34), (1, .36, .30), (-1, .56, .24)):
                m.spike((s * .038, 0, z), (s * .098, 0, z + long), .026, "glace", sides=5)
        elif look == "maudite":  # large, ébréchée, une épine de chaque côté
            edged(m, [(0, .16, .058, .058), (0, .36, .062, .062), (0, .40, .098, .098), (0, .47, .060, .060), (0, .84, .070, .070), (0, .98, .074, .074), (0, 1.20, .003, .003)], .020, flat, edge, .35)
            fuller(m, [(-.012, .20), (.014, .34), (-.010, .50), (.012, .66), (0, .86)], .021, gem)
        else:  # un croc entier
            edged(m, [(.012, .15, .066, .058), (.030, .36, .072, .060), (.036, .58, .070, .056), (.024, .80, .060, .046), (-.012, 1.00, .042, .030), (-.075, 1.20, .003, .003)], .026, "os", edge, .5)
            for k in range(4):
                m.spike((.086 - .004 * k, 0, .26 + .15 * k), (.140 - .012 * k, 0, .33 + .15 * k), .018, "dragon", sides=4)
            fuller(m, [(.006, .20), (.022, .42), (.022, .62), (.006, .80)], .027, "braise", .008)
        return m
    return make


def dagger(look):
    def make():
        m, (flat, edge, *_, gem) = Mesh(), LOOK[look]
        hilt(m, look, -.12, .09, .024)
        guard(m, look, .105, .095)
        if look == "acier":
            edged(m, [(0, .12, .036, .036), (0, .34, .046, .046), (0, .50, .036, .036), (0, .68, .003, .003)], .014, "acier", "toison_ombre")
        elif look == "chitine":
            edged(m, [(.0, .12, .038, .034), (.018, .26, .044, .032), (.022, .40, .040, .028), (-.004, .54, .028, .018), (-.072, .66, .003, .003)], .016, flat, edge)
        elif look == "givre":
            edged(m, [(0, .12, .030, .030), (0, .30, .046, .046), (0, .66, .003, .003)], .022, flat, edge, .55)
            m.spike((.026, 0, .20), (.074, 0, .40), .018, "glace", sides=5)
        elif look == "maudite":
            edged(m, [(.0, .12, .040, .040), (.016, .24, .036, .036), (-.012, .36, .036, .036), (.012, .48, .030, .030), (0, .68, .003, .003)], .014, flat, edge, .4)
            fuller(m, [(0, .16), (.014, .26), (-.010, .37), (.008, .47)], .015, gem, .005)
        else:
            edged(m, [(.004, .11, .050, .042), (.024, .26, .050, .038), (.020, .42, .038, .026), (-.030, .60, .003, .003)], .024, "os", edge, .5)
            m.spike((.060, 0, .16), (.108, 0, .22), .016, "dragon", sides=4)
        return m
    return make


def shaft(m, z0, z1, mat, r=.026, sides=7):
    m.loft([(z0, r * .85, r * .85, 0, 0, {}), ((z0 + z1) / 2, r * 1.05, r, 0, 0, {}), (z1, r * .95, r * .95, 0, 0, {})], mat, sides=sides)


def axe(look):
    def make():
        m, (flat, edge, metal, grip, gem) = Mesh(), LOOK[look]
        shaft(m, -.30, .98, {"acier": "bois", "chitine": "ecorce", "givre": "bois_clair", "maudite": "bois", "dragon": "os_sombre"}[look], .027)
        for z0, z1 in ((-.26, -.06), (.02, .18)):
            m.loft([(z0, .032, .030, 0, 0, {}), (z1, .032, .030, 0, 0, {})], grip, sides=7)
        m.gem((0, 0, -.33), .040, .036, .045, metal, sides=6)
        m.box((-.058, -.044, .660), (.058, .044, .860), metal)
        for y in (-1, 1):
            m.gem((0, y * .046, .760), .026, .014, .034, gem, sides=5)
        if look == "acier":
            facet(m, [(-.04, .85), (-.18, .93), (-.36, 1.02), (-.43, .88), (-.45, .74), (-.42, .60), (-.34, .46), (-.18, .61), (-.04, .67)], .026, flat, edge, (-.24, .75), .66)
            m.spike((.05, 0, .76), (.24, 0, .78), .046, "acier")
            m.spike((0, 0, .95), (0, 0, 1.10), .030, "acier")
        elif look == "chitine":
            for s in (-1, 1):
                edged(m, [(s * .05, .76, .085, .085), (s * .20, .79, .078, .078), (s * .33, .87, .060, .056), (s * .37, 1.00, .036, .040), (s * .30, 1.13, .004, .004)], .028, flat, edge, .40)
                curve(m, [(s * .10, 0, .69), (s * .22, 0, .63), (s * .27, 0, .54)], .026, "chitine_dorees")
        elif look == "givre":
            facet(m, [(-.04, .87), (-.16, 1.02), (-.23, .93), (-.40, 1.06), (-.37, .86), (-.50, .76), (-.38, .66), (-.42, .48), (-.24, .60), (-.16, .52), (-.04, .67)], .036, flat, edge, (-.22, .76), .56)
            m.spike((.05, 0, .74), (.23, 0, .84), .040, "glace", sides=5)
            m.spike((.05, 0, .80), (.16, 0, .98), .028, "glace", sides=5)
            m.spike((0, 0, .94), (0, 0, 1.16), .034, "glace", sides=5)
        elif look == "maudite":
            facet(m, [(-.04, .86), (-.20, .89), (-.38, 1.08), (-.47, .90), (-.50, .70), (-.46, .50), (-.34, .32), (-.30, .52), (-.17, .64), (-.04, .67)], .028, flat, edge, (-.30, .72), .64)
            fuller(m, [(-.10, .78), (-.20, .74), (-.26, .82), (-.36, .78)], .029, gem, .007)
            curve(m, [(.05, 0, .77), (.17, 0, .80), (.25, 0, .72), (.26, 0, .60)], .036, metal)
        else:
            facet(m, [(-.04, .87), (-.20, .98), (-.42, 1.14), (-.45, .92), (-.38, .86), (-.51, .72), (-.40, .68), (-.44, .46), (-.28, .58), (-.17, .60), (-.04, .67)], .028, flat, "dragon_clair", (-.26, .78), .62)
            for tip in ((-.42, 1.14), (-.51, .72), (-.44, .46)):  # les doigts de l'aile
                curve(m, [(-.04, -.030, .77), ((tip[0] - .04) / 2, -.036, (tip[1] + .80) / 2), (tip[0], -.006, tip[1])], .020, "or")
                curve(m, [(-.04, .030, .77), ((tip[0] - .04) / 2, .036, (tip[1] + .80) / 2), (tip[0], .006, tip[1])], .020, "or")
            curve(m, [(.05, 0, .78), (.16, 0, .84), (.27, 0, .82)], .036, "corne")
            curve(m, [(0, 0, .93), (.02, 0, 1.03), (-.03, 0, 1.14)], .034, "corne")
        return m
    return make


def lance(look):
    def make():
        m, (flat, edge, metal, grip, gem) = Mesh(), LOOK[look]
        shaft(m, -1.10, 1.08, {"acier": "bois_clair", "chitine": "chitine_noire", "givre": "acier", "maudite": "cuir_noir", "dragon": "os_sombre"}[look], .024, 8)
        m.loft([(-.18, .032, .031, 0, 0, {}), (.16, .032, .031, 0, 0, {})], grip, sides=8)
        m.spike((0, 0, -1.08), (0, 0, -1.22), .028, metal, sides=6)
        m.loft([(1.00, .036, .036, 0, 0, {}), (1.14, .030, .030, 0, 0, {})], metal, sides=8)
        if look == "acier":
            edged(m, [(0, 1.12, .022, .022), (0, 1.24, .066, .066), (0, 1.40, .046, .046), (0, 1.60, .003, .003)], .018, flat, edge)
            for s in (-1, 1):
                m.spike((s * .02, 0, 1.08), (s * .12, 0, 1.16), .022, "acier")
        elif look == "chitine":
            for k in range(3):
                m.gem((0, 0, .66 + .13 * k), .040, .038, .062, "chitine", sides=7)
            curve(m, [(0, 0, 1.10), (.055, 0, 1.24), (.060, 0, 1.40), (-.030, 0, 1.62)], .044, "chitine_dorees", 7)
            for s in (-1, 1):
                curve(m, [(s * .02, 0, 1.08), (s * .110, 0, 1.12), (s * .130, 0, 1.24)], .022, "chitine")
        elif look == "givre":
            edged(m, [(0, 1.10, .030, .030), (0, 1.26, .056, .056), (0, 1.68, .003, .003)], .034, flat, edge, .55)
            for s, z, long in ((-1, 1.10, .28), (1, 1.12, .22), (1, 1.02, .15), (-1, 1.00, .13)):
                m.spike((s * .020, 0, z), (s * .110, 0, z + long), .026, "glace", sides=5)
        elif look == "maudite":
            edged(m, [(0, 1.10, .030, .030), (0, 1.17, .110, .110), (0, 1.25, .052, .052), (0, 1.40, .062, .062), (0, 1.66, .003, .003)], .020, flat, edge, .38)
            fuller(m, [(0, 1.16), (.012, 1.26), (-.010, 1.36), (0, 1.48)], .021, gem)
            m.sheet([[(.02, .026, 1.02), (.02, .026, .90)], [(.13, .030, 1.00), (.12, .036, .84)], [(.21, .020, .92), (.17, .030, .74)]], "bordeaux", [{}, {}, {}])
        else:
            facet(m, [(0, 1.12), (-.075, 1.16), (-.135, 1.30), (-.060, 1.34), (0, 1.66), (.060, 1.34), (.135, 1.30), (.075, 1.16)], .028, flat, "or", (0, 1.30), .60)
            for k in range(6):
                m.spike((.018, 0, .30 + .115 * k), (.070, 0, .36 + .115 * k), .016, "or", sides=4)
            for y in (-1, 1):
                m.gem((0, y * .030, 1.28), .020, .010, .036, gem, sides=5)
        return m
    return make


def bow(look):
    def make():
        from generer_armes import limbs
        m, (flat, edge, metal, grip, gem) = Mesh(), LOOK[look]
        fat = {"acier": 1, "chitine": 1.25, "givre": 1.05, "maudite": 1.05, "dragon": 1.15}[look]
        points = [(0, -.004, .040, .032), (.10, -.024, .034, .027), (.30, -.070, .034, .021), (.52, -.030, .030, .019), (.72, .110, .024, .017), (.86, .260, .017, .014), (.94, .315, .013, .012)]
        limbs(m, [(y, x, a * fat, b * fat) for y, x, a, b in points], {"acier": "bois", "chitine": "chitine", "givre": "acier", "maudite": "cuir_noir", "dragon": "dragon"}[look])
        m.loft([(-.13, .040, .034, -.034, 0, {}), (-.06, .048, .038, -.016, 0, {}), (.06, .048, .038, -.016, 0, {}), (.13, .040, .034, -.034, 0, {})], grip, axis="y", sides=6)
        m.box((.306, -.925, -.004), (.314, .925, .004), "corde" if look in ("acier", "chitine") else "toison_blanche")
        m.gem((-.066, 0, 0), .022, .030, .026, gem, sides=6)
        for s in (-1, 1):
            tip = lambda points, r, mat: curve(m, [(x, s * y, z) for x, y, z in points], r, mat)
            if look == "acier":
                tip([(.312, .92, 0), (.250, 1.05, 0)], .020, "acier")
                for y, x in ((.18, -.048), (.40, -.060), (.62, .035)):
                    m.loft([(s * y - .020, .045, .036, x, 0, {}), (s * y + .020, .045, .036, x, 0, {})], "acier", axis="y", sides=6)
            elif look == "chitine":  # les étuis d'ailes, entrouverts
                facet_y(m, s, [(-.050, .14), (-.135, .26), (-.150, .44), (-.075, .62), (.010, .66), (-.030, .50), (-.060, .30)], .030, "chitine", "chitine_dorees")
                tip([(.300, .90, 0), (.290, 1.02, 0), (.200, 1.07, 0)], .022, "chitine_dorees")
            elif look == "givre":
                for y, x, dx, dy, r in ((.22, -.060, -.120, .20, .030), (.36, -.075, -.090, .24, .026), (.56, -.020, -.110, .16, .024), (.74, .110, -.090, .15, .020), (.90, .290, -.060, .20, .022)):
                    m.spike((x, s * y, 0), (x + dx, s * (y + dy), 0), r, "glace", sides=5)
            elif look == "maudite":
                tip([(-.050, .20, 0), (-.150, .28, 0), (-.140, .40, 0)], .026, "os_sombre")
                tip([(.020, .60, 0), (-.090, .70, 0), (-.060, .82, 0)], .022, "os_sombre")
                tip([(.310, .92, 0), (.260, 1.04, 0), (.150, 1.08, 0)], .022, "os_sombre")
                for z in (-1, 1):
                    m.strand([(-.030, s * .16, z * .028), (-.075, s * .30, z * .024), (-.040, s * .48, z * .022), (.050, s * .62, z * .021)], .006, .004, gem, {}, lambda p: (0, 0, z), 4, None, lambda t: 1.1 - .7 * t)
            else:  # deux ailes déployées
                for y, x, dx, dy in ((.24, -.070, -.160, .10), (.46, -.060, -.150, .16), (.68, .070, -.150, .18)):
                    tip([(x, y, 0), (x + dx * .6, y + dy * .4, 0), (x + dx, y + dy, 0)], .020, "corne")
                for (a, b, c, d) in (((-.070, .24), (-.230, .34), (-.210, .62), (-.060, .46)), ((-.060, .46), (-.210, .62), (-.080, .86), (.070, .68))):
                    for z in (-1, 1):
                        quad = [m.vert((x, s * y, z * .004), {}) for x, y in (a, b, c, d)]
                        m.add(quad if z * s < 0 else quad[::-1], "membrane")
                tip([(.310, .92, 0), (.280, 1.05, 0), (.180, 1.12, 0)], .024, "or")
        return m
    return make


def facet_y(m, s, outline, thick, flat, edge):
    """Plaque posée dans le plan de l'arc (couché sur Y)."""
    cx, cy = (sum(p[i] for p in outline) / len(outline) for i in (0, 1))
    n = len(outline)
    for z in (-1, 1):
        rim = [m.vert((x, s * y, 0), {}) for x, y in outline]
        inner = [m.vert((cx + (x - cx) * .66, s * (cy + (y - cy) * .74), z * thick), {}) for x, y in outline]
        turn = (lambda f: f) if z * s < 0 else (lambda f: tuple(reversed(f)))
        for i in range(n):
            j = (i + 1) % n
            m.add(turn((rim[i], rim[j], inner[j], inner[i])), edge)
        m.add(turn(tuple(inner)), flat)


def staff(look):
    def make():
        m, (flat, edge, metal, grip, gem) = Mesh(), LOOK[look]
        wood = {"acier": "bois", "chitine": "ecorce", "givre": "acier", "maudite": "cuir_noir", "dragon": "os_sombre"}[look]
        m.loft([(-.90, .020, .020, 0, 0, {}), (-.40, .027, .026, .008, 0, {}), (.20, .026, .026, -.006, 0, {}), (.90, .032, .031, 0, 0, {})], wood, sides=7)
        m.loft([(-.14, .035, .033, .004, 0, {}), (.18, .035, .033, -.006, 0, {})], grip, sides=7)
        m.spike((0, 0, -.86), (0, 0, -1.00), .030, metal, sides=6)
        if look == "acier":
            for z in (.40, .62, .84):
                m.loft([(z - .022, .040, .038, 0, 0, {}), (z + .022, .040, .038, 0, 0, {})], "acier", sides=7)
            for k in range(4):
                a = k / 4 * math.tau + .4
                c, s = math.cos(a), math.sin(a)
                curve(m, [(c * .025, s * .025, .88), (c * .105, s * .105, .98), (c * .100, s * .100, 1.10), (c * .035, s * .035, 1.20)], .022, "acier")
            m.gem((0, 0, 1.04), .056, .056, .090, "mana", sides=6)
        elif look == "chitine":
            m.ball((0, 0, 1.03), (.092, .086, .130), "ruche", {}, 8, 6)
            for k in range(5):
                a = k / 5 * math.tau
                curve(m, [(math.cos(a) * .03, math.sin(a) * .03, .86), (math.cos(a) * .115, math.sin(a) * .110, .96), (math.cos(a) * .110, math.sin(a) * .105, 1.10), (math.cos(a) * .040, math.sin(a) * .040, 1.24)], .024, "chitine" if k % 2 else "chitine_dorees")
            for x, y, z in ((0, -.086, 1.05), (.050, -.066, .98), (-.050, -.066, 1.00)):
                m.gem((x, y, z), .018, .014, .018, "miel", sides=6)
        elif look == "givre":
            m.gem((0, 0, 1.10), .074, .070, .210, "glace", sides=6)
            for k in range(6):
                a = k / 6 * math.tau
                m.spike((math.cos(a) * .020, math.sin(a) * .020, .88), (math.cos(a) * (.150 + .03 * (k % 2)), math.sin(a) * .150, 1.02 + .10 * (k % 3)), .028, "glace", sides=5)
            m.loft([(.84, .044, .042, 0, 0, {}), (.90, .044, .042, 0, 0, {})], "givre", sides=7)
        elif look == "maudite":  # la crosse d'une lanterne
            curve(m, [(0, 0, .86), (.020, 0, 1.04), (-.050, 0, 1.18), (-.170, 0, 1.18), (-.215, 0, 1.08)], .040, "cuir_noir", 7)
            m.strand([(-.205, 0, 1.10), (-.205, 0, 1.00)], .006, .006, "acier_sombre", {}, None, 5, None, lambda t: 1)
            m.loft([(.985, .050, .050, -.205, 0, {}), (1.000, .020, .020, -.205, 0, {})], "acier_sombre", sides=6)
            m.gem((-.205, 0, .905), .040, .040, .066, gem, sides=6)
            m.loft([(.800, .046, .046, -.205, 0, {}), (.822, .050, .050, -.205, 0, {})], "acier_sombre", sides=6)
            for k in range(6):
                a = k / 6 * math.tau
                c, s = math.cos(a) * .046, math.sin(a) * .046
                m.box((-.205 + c - .005, s - .005, .815), (-.205 + c + .005, s + .005, .990), "acier_sombre")
        else:
            m.gem((0, 0, 1.06), .078, .070, .100, gem, sides=6)
            for k in range(4):
                a = k / 4 * math.tau + math.pi / 4
                c, s = math.cos(a), math.sin(a)
                curve(m, [(c * .025, s * .025, .84), (c * .120, s * .115, .94), (c * .125, s * .120, 1.10), (c * .050, s * .050, 1.24)], .030, "dragon")
                m.spike((c * .070, s * .070, 1.20), (c * .030, s * .030, 1.29), .016, "croc")
            m.loft([(.80, .046, .044, 0, 0, {}), (.88, .046, .044, 0, 0, {})], "or", sides=7)
        return m
    return make


def shield(look):
    def make():
        from generer_armes import heater
        m, (flat, edge, metal, grip, gem) = Mesh(), LOOK[look]
        front = -.126
        if look == "acier":
            heater(m, 1.06, -.052, -.008, "acier")
            heater(m, .94, -.074, -.045, "acier_sombre")
            m.loft([(-.110, .100, .100, 0, .02, {}), (-.160, .080, .080, 0, .02, {}), (-.190, .030, .030, 0, .02, {})], "acier", axis="y", sides=8)
            for x, z in ((-.28, .29), (.28, .29), (-.285, .05), (.285, .05), (-.16, -.25), (.16, -.25)):
                m.gem((x, -.080 - .10 * (.16 - x * x), z), .020, .013, .020, "or", sides=5)
        elif look == "chitine":  # un dos d'insecte : deux élytres et leur suture
            heater(m, 1.08, -.050, -.006, "chitine_noire", .14)
            for s in (-1, 1):
                for k, (z, w) in enumerate(((.27, .30), (.13, .31), (-.01, .27), (-.15, .20), (-.28, .11))):
                    m.plate([(s * .012, front + .004, z + .085), (s * w, front + .060, z + .070), (s * (w + .015), front + .066, z - .030), (s * w * .55, front + .024, z - .075), (s * .012, front + .004, z - .070)][::s], (s * w * .45, front - .034, z), "chitine")
            curve(m, [(0, front - .010, .38), (0, front - .030, .10), (0, front - .010, -.20), (0, front + .030, -.44)], .022, "chitine_dorees")
            for s in (-1, 1):
                curve(m, [(s * .10, front + .02, .37), (s * .17, front - .01, .47), (s * .08, front - .03, .54)], .026, "chitine_dorees")
        elif look == "givre":
            heater(m, 1.0, -.052, -.010, "acier")
            for k in range(11):  # des cristaux en étoile depuis le milieu
                a = math.radians(-90 + k * 360 / 11)
                long = .40 if k % 2 == 0 else .32
                m.spike((math.cos(a) * .05, -.100, .02 + math.sin(a) * .05), (math.cos(a) * long, -.062, .02 + math.sin(a) * long * 1.12), .072, "glace", sides=5)
            m.gem((0, -.140, .02), .090, .050, .110, "glace", sides=6)
            m.gem((0, -.186, .02), .034, .022, .044, gem, sides=6)
        elif look == "maudite":  # un visage fâché
            heater(m, 1.10, -.050, -.008, "acier_sombre")
            heater(m, .98, -.074, -.045, "acier_noir")
            for s in (-1, 1):
                m.solid([(s * .050, front - .012, .070), (s * .200, front + .004, .165), (s * .185, front + .006, .085), (s * .075, front - .010, .035)], [(0, 1, 2, 3), (3, 2, 1, 0)], gem)
                curve(m, [(s * .20, front + .03, .35), (s * .32, front, .44), (s * .34, front - .02, .58)], .040, "os_sombre")
                m.spike((s * .060, front, -.120), (s * .075, front - .012, -.210), .020, "os_sombre")
                m.spike((s * .140, front + .01, -.095), (s * .145, front, -.165), .016, "os_sombre")
            m.strand([(-.190, front + .012, -.085), (-.080, front - .004, -.125), (.080, front - .004, -.125), (.190, front + .012, -.085)], .016, .010, "acier_sombre", {}, lambda p: (0, -1, 0), 4, None, lambda t: 1)
        else:  # une seule écaille, énorme
            facet_shield = [(0, .50), (.20, .42), (.36, .24), (.38, .02), (.26, -.24), (0, -.52), (-.26, -.24), (-.38, .02), (-.36, .24), (-.20, .42)]
            back = [m.vert((x, -.010, z), {}) for x, z in facet_shield]
            rims = [back] + [[m.vert((x * k, y, z * k), {}) for x, z in facet_shield] for k, y in ((1.0, -.040), (.90, -.066), (.62, -.112), (.26, -.146))]
            for i, (a, b) in enumerate(zip(rims, rims[1:])):
                for j in range(10):
                    n = (j + 1) % 10
                    m.add((a[n], a[j], b[j], b[n]), ("or", "or", "dragon", "dragon_clair")[i])
            m.add(tuple(reversed(back)), "cuir_sombre")
            m.add(tuple(rims[-1])[::-1], "dragon")
            m.gem((0, -.156, 0), .060, .034, .080, gem, sides=6)
            for x, z in ((0, .50), (.36, .24), (-.36, .24), (.26, -.24), (-.26, -.24)):
                m.spike((x * .93, -.050, z * .93), (x * 1.10, -.100, z * 1.10 + .02), .030, "corne", sides=5)
        m.box((-.030, .000, -.16), (.030, .050, .16), "cuir_sombre")
        return m
    return make


FAMILIES = {"epee": sword, "hache": axe, "lance": lance, "arc": bow, "dague": dagger, "baton": staff, "ecu": shield}
TIERS = {f"{family}_{look}": build(look) for look in LOOK for family, build in FAMILIES.items() if (family, look) != ("epee", "acier")}
