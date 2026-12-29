"""Anatomie, visages, coiffures et vêtements des personnages (détail « PC » : 8 000 à 16 000 triangles).

Tout part de quelques curseurs : musclé, gros, mince, femme, âge, traits du visage, nature des cheveux.
Les visages sont une seule surface sculptée par petites bosses (arcade, pommettes, nez, lèvres, menton) ;
les cheveux sont des mèches couchées une à une sur le crâne, dans le sens où elles poussent.

Repère : Z vers le haut, l'avant est -Y, la gauche est +X. Squelette : voir generer_personnages.JOINTS.
Règle du projet : aucun signe religieux réel (croix, voile, chapelet…), ni symbole d'un culte existant.
"""
import math
import random

from mathutils import Vector

from atelier import blend, monotone

HIPS, SPINE, CHEST, HEAD = {"hips": 1}, {"spine": 1}, {"chest": 1}, {"head": 1}
gauss = lambda d, s: math.exp(-(d / s) ** 2)


def spread(c, k):
    """Section d'ellipse plus ou moins carrée (k < 1)."""
    return math.copysign(abs(c) ** k, c)


# ------------------------------------------------------------------ visage

SKULL_Z = [1.996, 2.012, 2.035, 2.070, 2.110, 2.150, 2.180, 2.215, 2.260, 2.310, 2.350, 2.370, 2.378]
SKULL_W = [.026, .046, .062, .074, .083, .089, .090, .092, .092, .083, .060, .032, .004]
SKULL_F = [.070, .096, .104, .103, .101, .100, .098, .104, .101, .084, .052, .020, -.010]
SKULL_B = [.004, .020, .040, .062, .082, .097, .105, .111, .113, .105, .082, .050, .022]
# Le visage est dessiné plan par plan : chaque ligne passe par un trait (menton, lèvres, nez, paupières, arcade).
FACE_ROWS = [1.996, 2.008, 2.024, 2.045, 2.0565, 2.0655, 2.0745, 2.087, 2.105, 2.119, 2.140, 2.158, 2.172, 2.187, 2.202, 2.228, 2.270, 2.318, 2.355, 2.378]
FACE_TURNS = [0, 7.5, 17, 25, 37, 54, 80, 112, 148]
TURNS = FACE_TURNS + [180] + [-a for a in reversed(FACE_TURNS[1:])]


class Face:
    """Surface du visage : crâne lisse + bosses. Sert aussi à poser yeux, sourcils et barbe."""

    def __init__(self, s):
        self.s, f = s, s.get("femme", False)
        t = s.get("traits", {})
        self.jaw = t.get("machoire", .90 if f else 1.0) * (.94 if f else 1) + s.get("gras", 0) * .16
        self.width = t.get("largeur", .97 if f else 1.0) + s.get("gras", 0) * .05
        self.nose = (t.get("nez_largeur", .9 if f else 1.0) * (.84 if f else .95), t.get("nez_longueur", .86 if f else 1.0) * (.84 if f else .94), t.get("nez_arete", 1.0))
        self.lips = t.get("levres", 1.15 if f else .8) * (.95 if f else 1)
        self.smile = t.get("sourire", 0)
        self.brow = t.get("arcade", .25 if f else 1.0)
        self.cheek = t.get("pommettes", 1.0)
        self.chin = t.get("menton", .6 if f else 1.0)
        self.eye_z, self.eye_x = 2.172, t.get("ecart", .0365)
        self.eye = t.get("oeil", .0212 if f else .0188)
        self.fat, self.age = s.get("gras", 0), s.get("age", 0)

    def default(self, trait):
        """Valeur d'un trait non précisé (pour y ajouter un écart)."""
        f = self.s.get("femme", False)
        return {"machoire": .90 if f else 1.0, "largeur": .97 if f else 1.0, "nez_largeur": .9 if f else 1.0, "nez_longueur": .86 if f else 1.0, "nez_arete": 1.0,
                "levres": 1.15 if f else .8, "arcade": .25 if f else 1.0, "pommettes": 1.0, "menton": .6 if f else 1.0}[trait]

    def corner(self, x):
        """Coins de la bouche relevés (sourire)."""
        return self.smile * .0062 * min(1, (x / .028) ** 2)

    def half(self, z):
        k = monotone([1.99, 2.03, 2.12, 2.19, 2.40], [self.jaw, self.jaw, (self.jaw + self.width) / 2 * 1.0, self.width, self.width], z)
        return monotone(SKULL_Z, SKULL_W, z) * k

    def at(self, turn, z):
        """Point de la peau : angle (degrés, 0 = devant), hauteur."""
        a = math.radians(turn)
        w, front, back = self.half(z), monotone(SKULL_Z, SKULL_F, z), monotone(SKULL_Z, SKULL_B, z)
        c, s = math.cos(a), math.sin(a)
        x = spread(s, .86) * w
        y = .008 - spread(c, .86) * (front + .008) if c > 0 else .008 + spread(-c, .92) * (back - .008)
        if c > -.1:
            y -= self.relief(abs(x), z) * min(1, (c + .1) * 2.2)
        # Joues rondes et double menton.
        if self.fat > 0:
            x += math.copysign(self.fat * .010 * gauss(z - 2.085, .040) * abs(s), x)
            y -= self.fat * .010 * gauss(z - 2.010, .016) * max(0, c)
        return Vector((x, y, z))

    def relief(self, x, z):
        """Avancée des bosses et des creux, par petites cloches."""
        wide, long, ridge = self.nose
        tip = 2.121 - (long - 1) * .02
        out = 0
        # Nez : arête, bout, ailes ; il s'arrête net sous les narines.
        if z > tip - .012:
            rise = min(1, max(0, (2.196 - z) / (2.196 - tip)))
            high = 1 - min(1, max(0, (z - 2.188) / .022))  # l'arête se fond dans le front
            out += (.007 * ridge * high + .030 * long * rise ** 1.25) * gauss(x, .0110 + .0060 * rise * wide)
        out += .010 * long * gauss(x, .0125 * wide) * gauss(z - tip, .010)
        out += .0085 * gauss(x - .0150 * wide, .0068 * wide) * gauss(z - tip + .004, .0085)
        out -= .010 * gauss(x, .016) * gauss(z - tip + .017, .0055)
        # Orbites, arcade, pommettes, creux des joues.
        out -= .0125 * gauss(x - self.eye_x, .0175) * gauss(z - self.eye_z, .0125)
        out += .0065 * self.brow * gauss(x - .030, .026) * gauss(z - 2.200, .0085)
        out += .0065 * self.cheek * gauss(x - .056, .017) * gauss(z - 2.143, .015)
        out -= (.0045 + .004 * self.age) * (.4 if self.s.get("femme") else 1) * (1 - min(1, self.fat * 2)) * gauss(x - .052, .015) * gauss(z - 2.095, .020)
        out += .013 * self.fat * gauss(x - .046, .022) * gauss(z - 2.098, .024)
        # Lèvres : deux bourrelets et un pli.
        edge = gauss(x, .0215)
        out += self.lips * edge * (.0075 * gauss(z - 2.0730 - self.corner(x), .0050) + .0095 * gauss(z - 2.0580 - self.corner(x), .0056))
        out -= .0052 * gauss(x, .024 + .006 * self.smile) * gauss(z - 2.0655 - self.corner(x), .0026)
        out -= .004 * gauss(x, .020) * gauss(z - 2.045, .006)
        out += .0085 * self.chin * gauss(x, .021) * gauss(z - 2.022, .013)
        return out

    def on(self, x, z, lift=0.0):
        """Point de la face avant d'abscisse donnée, soulevé de lift."""
        s = min(1, abs(x) / max(.001, self.half(z)))
        p = self.at(math.degrees(math.asin(s ** (1 / .86))) * (1 if x >= 0 else -1), z)
        return Vector((p.x, p.y - lift, p.z))

    def tint(self, p):
        """Nuances de la peau : joues et nez plus roses, lèvres, ombre de barbe."""
        x, z = abs(p.x), p.z
        if p.y > .02:  # la nuque se fond dans l'ombre du cou
            k = 1 - .24 * min(1, max(0, (2.13 - z) / .09)) * min(1, (p.y - .02) / .04)
            return k, k * .97, k * .97
        warm = .55 * gauss(x - .048, .022) * gauss(z - 2.122, .022) + .45 * gauss(x, .017) * gauss(z - 2.118, .014)
        lip = max(0, 1 - max(0, (x / .0250) ** 2 + ((z - 2.0655 - self.corner(x)) / (.0135 - .006 * min(1, x / .025))) ** 2 - .45) * 1.8) * (1 if self.s.get("femme") else .72)
        r, g, b = 1 - .10 * lip, 1 - .24 * warm - .56 * lip, 1 - .24 * warm - .46 * lip
        # Ombre peinte autour des yeux : le regard se lit de loin.
        eye = gauss(x - self.eye_x, .020) * gauss(z - self.eye_z - .002, .0135) * (.42 if self.s.get("femme") else .32)
        r, g, b = r * (1 - eye), g * (1 - eye * 1.1), b * (1 - eye)
        fold = .13 * self.age * gauss(x - .030 - (2.12 - z) * .25, .005) * (1 if 2.06 < z < 2.115 else 0)
        beard = self.s.get("rasage", 0) * (1 if z < 2.10 else max(0, 1 - (z - 2.10) / .02)) * min(1, max(0, (x - .012) / .02 + (1 if z < 2.050 or 2.078 < z < 2.095 else 0)))
        k = 1 - fold - .34 * min(1, beard)
        return r * k * (1 - .10 * lip), g * k, b * k * (1 + .06 * min(1, beard))


def head(m, s):
    """Tête complète : peau, yeux, sourcils, oreilles, cheveux, barbe."""
    start, face, w, skin = len(m.verts), Face(s), HEAD, s["peau"]
    rows = [[face.at(a, z) for a in TURNS] for z in FACE_ROWS]
    ids = m.grid(rows, skin, w, True, face.tint)
    m.add(tuple(reversed(ids[0])), skin)
    m.add(ids[-1], skin)
    m.mirrored(lambda: eye(m, s, face))
    if not s.get("sans_oreilles"):  # cachées sous une capuche serrée
        m.mirrored(lambda: ear(m, s, face))
    m.carved |= set(range(start, len(m.verts)))
    style, color = s["cheveux"]
    if style in HAIR:
        HAIR[style](m, s, Hair(m, color, s))
    if s.get("barbe"):
        first = len(m.verts)
        beard(m, s, face, s.get("barbe_teinte", color))
        m.carved |= set(range(first, len(m.verts)))
    if s.get("masque"):
        cloth = [[face.at(a, z) + (face.at(a, z) - Vector((0, .01, z))).normalized() * (.015 + .004 * gauss(z - 2.115, .015)) for a in TURNS] for z in (2.005, 2.020, 2.045, 2.075, 2.100, 2.120, 2.134, 2.142)]
        m.grid(cloth, s["masque"], w)
        m.grid([[p * 1 + Vector((0, 0, .002)) for p in cloth[-1]], [Vector((p.x * .95, p.y * .95, p.z)) for p in cloth[-1]]], s["masque"], w)
    if s.get("lunettes"):
        glasses(m, face, s["lunettes"])
    place_head(m, s, start)


def place_head(m, s, start):
    """Met à l'échelle de la tête tout ce qui a été construit depuis start (visage, casque, cornes…)."""
    pivot = Vector((0, .006, 2.0))
    size, wide = s.get("tete", 1.05), s.get("large", 1.17)
    # Bas du visage plus court que nature (davantage chez les femmes) : des traits plus jeunes et plus doux.
    short = s.get("bas_visage", .13 if s.get("femme") else .06)
    m.since(start, lambda p: Vector((p.x, p.y, p.z + short * min(.17, max(0, 2.165 - p.z)))))
    # Un peu plus large que nature : le visage se lit de loin. Les cheveux longs reprennent leur place plus bas.
    m.since(start, lambda p: pivot + Vector(((p.x - pivot.x) * (1 + (wide - 1) * min(1, max(0, (p.z - 1.80) / .18))), (p.y - pivot.y) * 1.05, p.z - pivot.z)) * size)


def eye(m, s, face):
    """Œil : globe, iris bombé, pupille, reflet ; paupières qui couvrent le globe et ligne de cils."""
    r, w, t = face.eye, HEAD, s.get("traits", {})
    skin_y = face.on(face.eye_x, face.eye_z).y
    c = Vector((face.eye_x, skin_y + r * .52, face.eye_z))
    open_, tilt, narrow = t.get("ouverture", 1.0 if s.get("femme") else .88) * 1.12, t.get("inclinaison", 3), t.get("bride", 0)

    def dome(k, turn, lift):
        """Point du globe : direction (degrés, vers l'extérieur ; vers le haut)."""
        a, b = math.radians(turn), math.radians(lift)
        return c + Vector((math.sin(a) * math.cos(b) * 1.10, -math.cos(a) * math.cos(b), math.sin(b))) * r * k
    m.grid([[dome(1, a, b) for a in range(-80, 81, 20)] for b in range(-60, 61, 20)], "oeil", w, False)

    def disc(k, size, mat, turn=-2, lift=0):
        ring = [dome(k, turn + math.cos(i / 10 * math.tau) * size, lift + math.sin(i / 10 * math.tau) * size) for i in range(10)]
        ids, mid = [m.vert(p, w) for p in ring], m.vert(dome(k * 1.015, turn, lift), w)
        for i in range(10):
            m.add((ids[i], ids[(i + 1) % 10], mid), mat)
    disc(1.02, 29, s["iris"])
    disc(1.035, 14, "nuit")
    disc(1.05, 5.5, "oeil", 6, 9)
    # Paupières : la supérieure descend sur l'iris, l'inférieure remonte un peu ; coin externe incliné.
    top = lambda a: (26 * open_ - narrow * 8) * (1 - .55 * (abs(a + 6) / 80) ** 2.2) + tilt * a / 60 - (narrow * 9 if a < -30 else 0)
    low = lambda a: -(24 * open_ - narrow * 5) * (1 - .6 * (abs(a) / 80) ** 2.2) + tilt * a / 60
    turns = list(range(-84, 85, 24))
    shade = lambda p: (.60, .50, .50)
    m.grid([[dome(k, a, top(a) + d * (92 - top(a))) for a in turns] for d, k in ((0, 1.03), (.02, 1.14), (.25, 1.17), (.6, 1.16), (1, 1.10))], s["peau"], w, False, shade)
    m.grid([[dome(k, a, low(a) - d * (90 + low(a))) for a in turns] for d, k in ((0, 1.02), (.02, 1.10), (.3, 1.13), (1, 1.05))], s["peau"], w, False, shade)
    lash = .0030 if s.get("femme") else .0018
    m.strand([dome(1.16, a, top(a) - 1) for a in turns[1:]], lash, lash * 1.3, "nuit", w, lambda p: (0, -1, .4), 4, None, lambda t: .45 + .55 * math.sin(min(1, t * 1.25) * math.pi * .62))
    # Sourcil : il part près du nez, monte, puis redescend vers la tempe.
    hair, thick = s.get("sourcils", s["cheveux"][1]), t.get("sourcil", .75 if s.get("femme") else 1.15)
    anger = t.get("colere", 0)
    up = .0045 if s.get("femme") else .001
    line = [(.0130, 2.2005 + up * .4 - anger * .007), (.024, 2.2045 + up - anger * .003), (.036, 2.2075 + up * 1.3), (.048, 2.2050 + up + anger * .002), (.060, 2.1975 + up * .3 + anger * .002)]
    m.strand([face.on(x, z, .0022) for x, z in line], .0052 * thick, .0040, hair, w, lambda p: (p.x * .4, -1, .1), 5, None, lambda t: .75 + .4 * math.sin(t * math.pi) - .62 * t * t)


def ear(m, s, face):
    """Oreille : pavillon ourlé, conque creuse, lobe ; pointue pour les peuples qui l'ont ainsi."""
    long, w, skin = s.get("oreille_pointue", 0), HEAD, s["peau"]
    base = face.at(97, 2.150)
    turns = [i / 8 * math.tau for i in range(8)]

    def point(a, k, out):
        high = math.sin(a)
        y, z = math.cos(a) * .0165 * k, high * (.0285 if high > 0 else .0255) * k
        if long and high > 0:
            z += long * .050 * high ** 5 * k
            y += long * .035 * high ** 5 * k
        return base + Vector((-.004 + out + y * .55 + (long * .042 * max(0, high) ** 4 * k), y + z * .22, z))
    rows = [[point(a, k, out) for a in turns] for k, out in ((.80, -.004), (1.0, .003), (1.04, .0075), (.93, .0095), (.74, .0065), (.45, .0030))]
    ids = m.grid(rows, skin, w, True, lambda p: (1, .90, .90))
    m.add(ids[-1], skin)
    if s.get("anneau"):
        c = point(-1.4, 1.0, .006)
        ring = [c + Vector((.002, math.cos(i / 8 * math.tau) * .008, math.sin(i / 8 * math.tau) * .008 - .007)) for i in range(9)]
        m.strand(ring, .0018, .0018, s["anneau"], w, lambda p: (1, 0, 0), 4, None, lambda t: 1)


def glasses(m, face, mat):
    for x in (-1, 1):
        c = face.on(x * .037, 2.170, .015)
        m.strand([c + Vector((math.cos(i / 14 * math.tau) * .024, abs(math.cos(i / 14 * math.tau)) * .004, math.sin(i / 14 * math.tau) * .021)) for i in range(15)], .0017, .0017, mat, HEAD, lambda p: (0, -1, 0), 4, None, lambda t: 1)
        side = c + Vector((x * .024, .004, .003))
        m.strand([side, side + Vector((x * .030, .035, .002)), Vector((x * .099, .020, 2.176))], .0016, .0016, mat, HEAD, None, 4, None, lambda t: 1)
    c = face.on(0, 2.176, .004)
    m.strand([Vector((-.014, c.y, 2.174)), Vector((0, c.y - .003, 2.178)), Vector((.014, c.y, 2.174))], .0017, .0017, mat, HEAD, None, 4, None, lambda t: 1)


# ------------------------------------------------------------------ cheveux

class Hair:
    """Couche les mèches sur le crâne. Une direction du crâne = (azimut depuis l'épi, distance à l'épi)."""

    center, radii = Vector((0, .006, 2.220)), Vector((.0955, .1130, .165))

    def __init__(self, m, mat, s):
        self.m, self.mat, self.rng = m, mat, random.Random(sum(map(ord, s["cheveux"][0] + mat)) + s.get("graine", 0))
        self.weight = lambda p: HEAD if p.z > 2.02 else blend(HEAD, CHEST, min(1, (2.02 - p.z) / .10) * .85)
        axis = Vector((0, .30, 1)).normalized()
        self.axis, self.u = axis, Vector((0, -1, .30)).normalized()  # u : du sommet vers le front
        self.v = axis.cross(self.u)
        self.hat = s.get("chapeau", False)  # sous un chapeau, la coiffure s'aplatit : aucune mèche ne le perce

    def way(self, turn, far):
        a, b = math.radians(turn), math.radians(far)
        return self.axis * math.cos(b) + (self.u * math.cos(a) + self.v * math.sin(a)) * math.sin(b)

    def on(self, turn, far, lift=1.0):
        return self.at(self.way(turn, far), lift)

    def at(self, d, lift=1.0):
        """Point de la surface du crâne dans la direction d, soulevé de lift."""
        k = 1 / math.sqrt(sum((d[i] / self.radii[i]) ** 2 for i in range(3)))
        p = d * k
        # Le vrai crâne est plus carré que l'ellipsoïde : on repousse la mèche à sa surface.
        z = min(2.352, (self.center + p).z)
        if z > 2.10:
            deep = monotone(SKULL_Z, SKULL_B if p.y > 0 else SKULL_F, z)
            inside = math.sqrt((p.x / monotone(SKULL_Z, SKULL_W, z)) ** 2 + (p.y / deep) ** 2)
            if .35 < inside < 1.02:
                k = 1 + (1.02 / inside - 1) * min(1, max(0, (2.372 - (self.center + p).z) / .040))
                p = Vector((p.x * k, p.y * k, p.z))
        if self.hat and self.center.z + p.z > (2.29 if self.hat == "beret" else 2.23):
            lift = .90 if self.center.z + p.z > 2.25 else 1 + (lift - 1) * .25
        return self.center + p * lift

    def pull(self, start, knot, width, thick=.010, rise=1.07, tight=.55):
        """Mèche tirée le long du crâne, de start (azimut, part de la limite) jusqu'au nœud : la racine sort de la peau en pointe."""
        a, b = self.way(start[0], self.edge(start[0]) * start[1]), (knot - self.center).normalized()
        steps = (0, .10, .24, .42, .62, .82)
        points = [self.at(a.slerp(b, t), .985 + (rise - .985) * min(1, t / .24)) for t in steps] + [knot]
        self.m.strand(points, width, thick, self.mat, HEAD, lambda p: p - self.center, 5, self.shade, lambda t: (.30 + .70 * min(1, t / .25)) * (1 - (1 - tight) * max(0, t - .35) / .65))

    def edge(self, turn):
        """Limite des cheveux : front haut, tempes, tour d'oreille, nuque basse (azimut 0 = front)."""
        return monotone([0, 25, 48, 68, 88, 112, 140, 180], [66, 67, 74, 92, 101, 110, 122, 125], abs((turn + 180) % 360 - 180))

    def cap(self, lift=1.045, reach=1.0, mat=None, edge=None):
        """Base pleine sous les mèches : on ne voit jamais le crâne entre deux."""
        turns = [i * 15 for i in range(24)]
        edge = edge or self.edge
        rows = [[self.on(t, edge(t) * reach * k, 1 + (lift - 1) * h) for t in turns] for k, h in ((.03, 1), (.18, 1), (.38, 1), (.58, 1), (.76, 1), (.90, .9), (.98, .55), (1.02, -.2))]
        ids = self.m.grid(rows, mat or self.mat, HEAD, True, lambda p: (.78, .78, .78))
        self.m.add(ids[0], mat or self.mat)
        self.m.carved |= {v for row in ids for v in row}

    def shade(self, t):
        k = .80 + .20 * t
        return k, k, k

    def lay(self, turn, start, end, width, thick=.011, lift=1.06, puff=.05, swirl=0.0, tip=0.0, fall=None, mat=None):
        """Une mèche : suit le crâne de start à end (degrés depuis l'épi), se soulève au milieu, puis tombe si fall."""
        points = []
        for k in range(7):
            t = k / 6
            points.append(self.on(turn + swirl * t, start + (end - start) * t, lift + puff * math.sin(t * math.pi) + tip * t * t))
        if fall:
            points = points[:-1] + fall(points[-1])
        center = self.center
        self.m.strand(points, width, thick, mat or self.mat, self.weight, lambda p: (p - Vector((center.x, center.y, min(p.z, center.z)))), 5, self.shade)

    def rows(self, spec, **more):
        """Rangées de mèches en quinconce : (début, fin en part de la limite, nombre, largeur). Peu de mèches, mais larges."""
        spec = [(a, b, round(count * .55), width * (1.75 if a > .1 else 1.25)) for a, b, count, width in spec]
        for r, (a, b, count, width) in enumerate(spec):
            for i in range(count):
                turn = (i + .5 * (r % 2)) / count * 360 + self.rng.uniform(-5, 5)
                limit = self.edge(turn)
                self.lay(turn, a * limit, b * limit * self.rng.uniform(.94, 1.04), width * self.rng.uniform(.85, 1.15), lift=1.055 + .012 * (len(spec) - r) / len(spec), **{k: (v(turn) if callable(v) and k != "fall" else v) for k, v in more.items()})


def drop(hair, length, out=.012, inward=.0, wave=.0, steps=6, floor_y=None):
    """Chute libre d'une mèche longue : verticale, légèrement écartée de la nuque et des épaules."""
    def fall(p):
        a = math.atan2(p.y - .01, p.x)
        points = [p]
        for k in range(1, steps + 1):
            t = k / steps
            z = p.z - length * t
            # Sous le menton, contourner le cou puis le dos et les épaules.
            open_ = monotone([1.60, 1.80, 1.92, 2.05, 2.30], [.150, .138, .108, .100, .100], z)
            back = max(0, math.sin(a))
            r = max(open_ + out, math.hypot(p.x, p.y - .01)) if k > 1 else math.hypot(p.x, p.y - .01) + out * .4
            r *= 1 - inward * t * t
            sway = wave * math.sin(t * math.tau * 1.5 + a * 3)
            points.append(Vector((math.cos(a) * r * (1 - .10 * back) + sway, .01 + math.sin(a) * r * (1 + .12 * back), z)))
        return points
    return fall


def hair_short(m, s, h):
    """Court et ébouriffé : quelques grosses mèches couchées depuis l'épi, frange balayée sur un côté."""
    h.cap(1.05)
    h.rows([(.02, .60, 7, .036), (.26, .90, 11, .034), (.54, 1.05, 14, .029)], swirl=lambda t: 20, puff=lambda t: h.rng.uniform(.03, .08), tip=lambda t: h.rng.uniform(-.02, .04), thick=.018)
    for i in range(7):  # nuque et tempes
        turn = 74 + i * 212 / 6
        h.lay(turn, h.edge(turn) * .66, h.edge(turn) * 1.10, .034, .012, 1.05, .03, 6, .0)
    for turn, end, tip, wide in ((-60, 90, .04, .034), (-34, 93, .09, .040), (-6, 90, .11, .040), (22, 83, .08, .036), (44, 85, .05, .030)):
        h.lay(turn, 20, end, wide, .019, 1.08, .09, 20, tip)


def hair_swept(m, s, h):
    """Dégradé : côtés courts, dessus coiffé en arrière, mèche après mèche."""
    h.cap(1.03)
    stubble(h, .60, 1.0, 70)
    for r, (share, tall) in enumerate(((.99, .13), (.62, .16), (.28, .12))):
        count = 6 - r
        for i in range(count):
            turn = ((i + .5) / count * 2 - 1) * (56 + r * 10)
            a, b = h.way(turn, h.edge(turn) * share), h.way(180 - turn * .55, 46 + r * 9)
            points = [h.at(a.slerp(b, t), (.985 if t == 0 else 1.05) + tall * math.sin(min(1, t * 1.15 + .12) * math.pi) * (t > 0)) for t in (0, .10, .24, .42, .62, .80, .95)]
            m.strand(points, .042 * h.rng.uniform(.9, 1.1), .021, h.mat, HEAD, lambda p: p - h.center, 5, h.shade, lambda t: (.35 + .65 * min(1, t / .22)) * (1 - max(0, (t - .5) / .5) ** 1.6 * .92))


def hair_bun(m, s, h):
    """Cheveux tirés vers un chignon enroulé."""
    h.cap()
    knot = Vector((0, .135, 2.300))
    for i in range(14):
        h.pull((i / 14 * 360, 1.0), knot, .042 * h.rng.uniform(.92, 1.08), .017, 1.055 + .025 * (i % 2))
    for k in range(4):
        a = k / 4 * math.tau
        side, up = Vector((1, 0, 0)), Vector((0, -.45, .9)).normalized()
        out = side.cross(up) * -1
        ring = [knot + out * (.030 + .020 * math.sin(t * math.pi)) + (side * math.cos(a + t * 2.2) + up * math.sin(a + t * 2.2)) * (.050 * (1 - t * .75)) for t in (0, .25, .5, .75, 1)]
        m.strand(ring, .034, .022, h.mat, HEAD, lambda p: p - knot, 5, h.shade, lambda t: 1 - .4 * t)
    m.ball(knot, (.046, .040, .046), h.mat, HEAD, 8, 5)
    for x in (-1, 1):
        h.lay(x * 52, 58, 96, .007, .005, 1.03, .05, x * 8, .02, drop(h, .085, .004, .06, .004))


def hair_ponytail(m, s, h):
    """Queue de cheval haute, qui retombe en trois mèches."""
    h.cap()
    tie = Vector((0, .125, 2.290))
    for i in range(14):
        h.pull((i / 14 * 360, 1.0), tie, .042 * h.rng.uniform(.92, 1.08), .017, 1.055 + .025 * (i % 2), .36)
    m.ball(tie + Vector((0, .010, 0)), (.024, .018, .024), s.get("ruban", "bordeaux"), HEAD, 8, 4)
    for k in range(5):
        a, r = k / 5 * math.tau, .020 if k else 0
        dx, dz = math.cos(a) * r, math.sin(a) * r
        long = .36 + .06 * math.sin(k * 2.1)
        path = [tie + Vector((dx * .5, .012, dz * .5)), tie + Vector((dx * 1.4, .062, .022 + dz)), tie + Vector((dx * 2.4, .095, -.040 + dz)), tie + Vector((dx * 2.9, .098, -.13 + dz)), tie + Vector((dx * 2.4 + .008, .086, -.13 - long * .45)), tie + Vector((dx * 1.2 + .012, .070, -.13 - long * .72))]
        m.strand(path, .040, .028, h.mat, h.weight, lambda p: (p.x * 2, 1, .3), 5, h.shade)
    for turn in (-32, 32):
        h.lay(turn, 40, 88, .026, .012, 1.05, .10, 12, .08)


def hair_long(m, s, h, length=.46, wave=.010, part=8, front_share=.80, front_turn=75):
    """Longs, raie sur le côté, jusqu'aux omoplates. front_share : longueur des mèches de devant (courtes, elles ne traversent pas le buste)."""
    h.cap()
    h.rows([(.06, .60, 9, .032), (.34, .92, 13, .030)], swirl=0, puff=lambda t: .06)
    for i in range(11):
        turn = 40 + i / 10 * 280
        limit = h.edge(turn)
        front = min(turn, 360 - turn) < front_turn
        h.lay(turn, limit * .34, limit * (.90 if not front else .84), .052 if not front else .040, .020, 1.075, .055, (10 if turn < 180 else -10) if front else 0, .03,
              drop(h, length * h.rng.uniform(.88, 1.08) * (front_share if front else 1), .012, .10, wave))
    for turn, sweep in ((part, 46), (part + 14, 38), (part - 9, -44), (part - 26, -30)):
        h.lay(turn, 24, 84, .036, .016, 1.075, .10, sweep, .05)


def hair_bob(m, s, h):
    """Carré droit à frange nette."""
    h.cap()
    h.rows([(.06, .60, 10, .032), (.34, .94, 14, .030)], swirl=0, puff=lambda t: .06)
    for i in range(12):
        turn = 48 + i / 11 * 264
        limit = h.edge(turn)
        h.lay(turn, limit * .34, limit * .88, .048, .020, 1.085, .05, 0, .02, drop(h, .115 + .02 * (min(turn, 360 - turn) < 90), .010, .14, 0, 4))
    for i in range(5):
        h.lay(-40 + i * 20, 26, 82, .034, .016, 1.075, .10, 0, .06)


def hair_curly(m, s, h):
    """Boucles : grosses touffes taillées à facettes, du front à la nuque."""
    h.cap(1.14)
    golden = math.pi * (3 - math.sqrt(5))
    for i in range(74):
        far, turn = math.degrees(math.acos(1 - 1.62 * (i + .5) / 74)), math.degrees(i * golden) % 360
        if far > h.edge(turn) * .96:
            continue
        n = h.way(turn, far)
        p, r = h.at(n, 1.15 + h.rng.uniform(-.02, .07)), h.rng.uniform(.027, .038)
        dark = h.rng.uniform(.80, 1)
        m.ball(p, (r, r, r * h.rng.uniform(.8, 1.05)), h.mat, HEAD, 6, 4, lambda q, k=dark: (k, k, k))


def hair_afro(m, s, h):
    """Coupe afro ronde : volume plein, surface en petites touffes."""
    size = s.get("volume", .055)
    turns, rng = [i * 20 for i in range(18)], h.rng
    rows = []
    for k in (.02, .14, .27, .40, .53, .66, .79, .90, .98, 1.03):
        rows.append([h.on(t, h.edge(t) * k, 1) + (h.on(t, h.edge(t) * k, 1) - h.center).normalized() * (size * (1 - max(0, k - .72) ** 2 * 9.5) * rng.uniform(.84, 1.16)) for t in turns])
    ids = m.grid(rows, h.mat, HEAD, True, lambda p: (lambda k: (k, k, k))(rng.uniform(.72, 1)))
    m.add(ids[0], h.mat)
    golden = math.pi * (3 - math.sqrt(5))
    for i in range(48):
        far, turn = math.degrees(math.acos(1 - 1.55 * (i + .5) / 48)), math.degrees(i * golden) % 360
        if far < h.edge(turn) * .92:
            p = h.on(turn, far, 1)
            p += (p - h.center).normalized() * size * .92
            m.ball(p, rng.uniform(.026, .036), h.mat, HEAD, 6, 3, lambda q: (.95, .95, .95))


def braid(m, h, path, width, mat=None, tie=None, weight=None):
    """Tresse : renflements réguliers le long d'un chemin, lien au bout."""
    points = [Vector(p) for p in path]
    fine = []
    for a, b in zip(points, points[1:]):
        steps = max(1, round((b - a).length / (width * .95)))
        fine += [a.lerp(b, k / steps) for k in range(steps)]
    fine.append(points[-1])
    n, first = len(fine) - 1, len(m.verts)
    m.strand(fine, width, width * .85, mat or h.mat, weight or h.weight, lambda p: (p.x, p.y + .02, .2), 6, lambda t: (lambda k: (k, k, k))(.78 + .22 * ((round(t * n)) % 2)), lambda t: (.72 + .30 * (round(t * n) % 2)) * (1 - .35 * t))
    m.carved |= set(range(first, len(m.verts)))
    if tie:
        m.ball(fine[-2], width * .95, tie, weight or h.weight, 6, 3)


def hair_braids(m, s, h):
    """Nattes collées qui partent du front, puis longues tresses dans le dos, perles au bout."""
    h.cap(1.045)
    bead = s.get("perles", "or")
    for i in range(5):
        side = (i - 2) * 1.9
        turn = side * 15
        path = [h.on(turn * (1 - .35 * t), h.edge(turn) * .97 * (1 - t), 1.06) for t in (0, .25, .5, .75, .95)]
        back = [h.on(180 - side * 16 * (.35 + .65 * t), 96 * t, 1.06) for t in (.08, .35, .65, 1)]
        end = back[-1]
        long = .42 - abs(side) * .025
        braid(m, h, path + back + drop(h, long, .014, .02, .006)(end)[1:], .0235, None, bead)
    for x in (-1, 1):
        for k in range(2):
            turn = x * (68 + k * 24)
            path = [h.on(turn, f, 1.055) for f in (30, 55, 80, h.edge(turn) * .97)]
            braid(m, h, path + drop(h, .30 + k * .05, .010, .02, .005)(path[-1])[1:], .0225, None, bead)


def hair_side_braid(m, s, h):
    """Une seule natte lâche, ramenée devant l'épaule ; quelques mèches échappées sur le front."""
    h.cap(1.05)
    h.rows([(.06, .62, 9, .032), (.36, .97, 13, .030)], swirl=lambda t: 26 if t < 180 else -14, puff=lambda t: .05)
    nape = h.on(150, 96, 1.10)
    path = [nape, Vector((.098, .070, 2.050)), Vector((.132, -.005, 1.965)), Vector((.128, -.098, 1.880)), Vector((.112, -.158, 1.780)), Vector((.104, -.176, 1.660))]
    braid(m, h, path, .036, None, s.get("ruban", "cuir_clair"), lambda p: HEAD if p.z > 2.03 else CHEST)
    for turn, long in ((-58, .115), (-50, .080), (54, .125)):  # échappées le long des tempes
        h.lay(turn, 30, h.edge(turn) * .97, .020, .010, 1.075, .05, 0, .02, drop(h, long, .006, .02, .0, 4))
    for i in range(4):  # raie de côté : les cheveux s'écartent du front
        h.lay(-34 + i * 24, 22, h.edge(-34 + i * 24) * .99, .042, .017, 1.07, .07, 24 if i > 1 else -24, .02)


def hair_locs(m, s, h):
    """Locks épaisses, mi-longues, dont une partie attachée au sommet."""
    h.cap(1.05)
    for i in range(5):  # racines du front : aucune bande vide sous les locks relevées
        turn = -48 + i * 24
        braid(m, h, [h.on(turn, h.edge(turn) * k, l) for k, l in ((1.0, 1.0), (.88, 1.075), (.68, 1.10), (.42, 1.12))], .025)
    for i in range(17):
        turn, start = i * 137.5 % 360, 14 + (i % 3) * 22
        limit = h.edge(turn)
        front = min(turn, 360 - turn) < 48
        if front:
            path = [h.on(turn, h.edge(turn) * (1.0 - (i % 3) * .13), 1.0), h.on(turn, h.edge(turn) * .80, 1.10), h.on(turn, 34, 1.16), h.on(180 - turn, 10, 1.22), h.on(180 - turn, 60, 1.12), h.on(180 - turn, 100, 1.10)]
        else:
            path = [h.on(turn, start + f * (limit * .95 - start), 1.08 + .06 * math.sin(f * 3)) for f in (0, .35, .7, 1)]
        braid(m, h, path + drop(h, h.rng.uniform(.16, .26), .012, .04, .004, 4)(path[-1])[1:], .025, None, "or" if i % 5 == 0 else None)


def hair_topknot(m, s, h):
    """Haut du crâne noué, nuque et tempes courtes."""
    h.cap(1.03)
    stubble(h, .62, 1.0, 70)
    knot = h.on(180, 8, 1.13)
    for i in range(12):
        turn = i / 12 * 360
        h.pull((turn, 1.0 if min(turn, 360 - turn) < 62 else .74), knot, .044 * h.rng.uniform(.92, 1.08), .017, 1.06 + .025 * (i % 2), .40)
    m.ball(knot + Vector((0, .004, .012)), (.021, .021, .012), s.get("ruban", "cuir"), HEAD, 8, 4)
    for k in range(7):
        a = k / 7 * math.tau
        d = Vector((math.cos(a), math.sin(a), 0))
        m.strand([knot + d * .008 + Vector((0, 0, .014)), knot + d * .030 + Vector((0, .006, .036)), knot + d * .036 + Vector((0, .016, .060)), knot + d * .014 + Vector((0, .030, .074))], .018, .013, h.mat, HEAD, lambda p, d=d: d, 5, h.shade)


def hair_crest(m, s, h):
    """Crâne rasé sur les côtés, crête longue rabattue en arrière et finie en natte."""
    h.cap(1.045)
    stubble(h, .22, .97, 130)
    for i in range(6):  # grandes lames, du front à l'arrière, qui se recouvrent
        far = 58 - i * 21
        for side in (-1, 0, 1):
            def spot(f, lift, s=side):
                p = h.on(0 if f >= 0 else 180, abs(f), lift)
                return p + Vector((s * .020, 0, -abs(s) * .006))
            tall = .16 - abs(side) * .05
            m.strand([spot(far, 1.03), spot(far - 9, 1.05 + tall * .8), spot(far - 22, 1.06 + tall), spot(far - 40, 1.05 + tall * .7)], .030, .022, h.mat, HEAD, lambda p: p - h.center, 6, h.shade)
    end = h.on(180, 62, 1.16)
    braid(m, h, [end, Vector((0, .172, 2.150)), Vector((0, .172, 2.000)), Vector((.012, .182, 1.840))], .026, None, "acier")


def hair_crown(m, s, h):
    """Calvitie : couronne de cheveux autour du crâne nu."""
    for r, (a, b) in enumerate(((.70, .92), (.82, 1.05))):
        for i in range(10):
            turn = 62 + (i + .5 * (r % 2)) / 9 * 236
            limit = h.edge(turn)
            h.lay(turn, limit * a, limit * b, .044, .020, 1.055, .06, 8, .02)
    turns = [58 + i * 12.2 for i in range(21)]
    m.grid([[h.on(t, h.edge(t) * k, l) for t in turns] for k, l in ((.70, 1.0), (.76, 1.045), (.96, 1.045), (1.02, .99))], h.mat, HEAD, False, lambda p: (.8, .8, .8))


def stubble(h, near, far, count, size=.032):
    """Cheveux très courts : petites mèches plaquées, en écailles, entre deux parts de la limite."""
    golden, count = 137.508, round(count * .28)
    if h.hat:
        size, near = size * .55, max(near, .80)
    for i in range(count):
        share = near + (far - near) * ((i + .5) / count) ** .62
        turn = i * golden % 360
        limit = h.edge(turn)
        points = [h.on(turn + 5 * t, limit * (share - .10 + .22 * t), (1.030 if h.hat else 1.050) + .022 * math.sin(t * math.pi) - .030 * t * t) for t in (0, .35, .7, 1)]
        h.m.strand(points, size * h.rng.uniform(.85, 1.2), .0095, h.mat, HEAD, lambda p: p - h.center, 5, h.shade, lambda t: (.45 + .55 * min(1, t / .4)) * (1 - .8 * max(0, (t - .55) / .45)))


def hair_buzz(m, s, h):
    """Ras : épaisseur mince, faite de petites mèches plaquées ; contour net au front et aux tempes."""
    h.cap(1.055)
    stubble(h, .50 if h.hat else .04, .97, 90 if h.hat else 150)


def hair_flat(m, s, h):
    """Sous une capuche ou un casque : à plat, quelques mèches devant."""
    h.cap(1.03)
    for turn, end in ((-28, 86), (-12, 82), (8, 82), (24, 86)):
        h.lay(turn, 40, end, .020, .009, 1.045, .06, 14, .04)


HAIR = {"tres_long": lambda m, s, h: hair_long(m, s, h, .74, .014, 14, .40, 104), "court": hair_short, "coiffe": hair_swept, "chignon": hair_bun, "queue": hair_ponytail, "long": hair_long, "carre": hair_bob, "boucles": hair_curly, "afro": hair_afro,
        "tresses": hair_braids, "natte": hair_side_braid, "locks": hair_locs, "noeud": hair_topknot, "crete": hair_crest, "couronne": hair_crown, "ras": hair_buzz, "plat": hair_flat}


def beard(m, s, face, mat):
    """Barbe : base pleine sur la mâchoire, puis mèches ; moustache à part. courte, pleine, longue, bouc, moustache."""
    kind, rng = s["barbe"], random.Random(5)
    shade = lambda t: (.82 + .18 * t,) * 3
    weight = lambda p: HEAD if p.z > 1.97 else blend(HEAD, CHEST, min(1, (1.97 - p.z) / .16) * .7)
    if kind != "moustache":
        wide = 26 if kind == "bouc" else 84
        turns = [i / 16 * wide * 2 - wide for i in range(17)]
        top = lambda a: 2.052 - .010 * gauss(a, 14) if abs(a) < 24 else monotone([24, 40, 62, 84], [2.056, 2.092, 2.118, 2.150], abs(a))
        rows = []
        for k, lift in ((0, .000), (.10, .006), (.45, .011), (.80, .012), (1, .004)):
            rows.append([face.at(a, top(a) + (1.999 - top(a)) * k) + (face.at(a, 2.05) - Vector((0, .01, 2.05))).normalized() * lift for a in turns])
        m.grid(rows, mat, HEAD, False, lambda p: (.8, .8, .8))
        long = {"courte": .030, "bouc": .055, "pleine": .085, "longue": .225}[kind]
        for r, (z0, share) in enumerate(((2.085, .55), (2.050, .8), (2.018, 1))):
            count = (4 if kind == "bouc" else 8) - r
            for i in range(count):
                a = (i / (count - 1) * 2 - 1) * wide * (.98 - r * .10)
                root = face.at(a, min(z0, top(a) - .004))
                l = long * share * rng.uniform(.85, 1.12) * (1 - .55 * (abs(a) / 95) ** 1.5)
                pinch = .45 if kind in ("longue", "bouc") else .16
                out = (root - Vector((0, .01, root.z))).normalized()

                def along(f, lift):
                    """Suit le visage jusqu'au menton, puis pend en se resserrant."""
                    z = root.z - l * f
                    p = face.at(a * (1 - .08 * f), max(2.003, z))
                    under = max(0, 2.003 - z)
                    side = (p - Vector((0, .01, p.z))).normalized()
                    return Vector((p.x * (1 - pinch * f * min(1, under / .05)), p.y + under * .12, z)) + side * lift

                m.strand([along(0, .002), along(.28, .011), along(.62, .012), along(1, .005)], .032 if kind != "bouc" else .022, .016, mat, weight, lambda p, o=out: o, 5, shade)
    for x in (-1, 1):
        big = kind in ("moustache", "longue", "pleine")
        for k in range(3 if big else 2):
            z = 2.0905 - k * .0045
            line = [(.003, z), (.016, z - .001), (.029, z - .010 - k * .002), (.040, z - (.022 if big else .014) + (.012 if kind == "moustache" and k == 0 else 0))]
            m.strand([face.on(x * px, pz, .005 + .003 * (px < .03)) for px, pz in line], .0062, .0060, mat, HEAD, lambda p: (p.x * .5, -1, 0), 5, shade)


# ------------------------------------------------------------------ buste

BODY_Z = [1.050, 1.120, 1.200, 1.310, 1.430, 1.560, 1.690, 1.800, 1.880, 1.935, 1.965]
MAN = ([.120, .158, .152, .139, .146, .184, .216, .226, .200, .122, .066], [.098, .118, .110, .100, .104, .122, .134, .122, .098, .072, .058])
WOMAN = ([.128, .172, .164, .122, .116, .138, .160, .178, .162, .094, .052], [.104, .126, .116, .092, .088, .100, .112, .108, .090, .062, .050])
BODY_TURNS = [i * 10 for i in range(36)]


class Body:
    """Buste : profil large/épais selon la carrure, la graisse et le sexe ; muscles et poitrine en bosses."""

    def __init__(self, s):
        self.s, self.woman = s, s.get("femme", False)
        self.build, self.fat, self.muscle = s.get("carrure", 1), s.get("gras", 0), s.get("muscle", .4)

    def size(self, z):
        table = WOMAN if self.woman else MAN
        rx, ry = monotone(BODY_Z, table[0], z), monotone(BODY_Z, table[1], z)
        top = min(1, max(0, (z - 1.25) / .35))
        rx *= 1 + (self.build - 1) * (.45 + .55 * top)
        ry *= 1 + (self.build - 1) * .55
        belly, low = gauss(z - 1.370, .205), gauss(z - 1.20, .22)
        chest = gauss(z - 1.70, .16)
        return rx + self.fat * (.118 * belly + .050 * low + .040 * chest), ry + self.fat * (.125 * belly + .055 * low + .055 * chest), -self.fat * .062 * belly + .008 * min(1, max(0, (z - 1.6) / .2))

    def at(self, turn, z, lift=0.0, relief=1.0):
        a = math.radians(turn)
        rx, ry, dy = self.size(z)
        s, c = math.sin(a), math.cos(a)
        p = Vector((spread(s, .84) * (rx + lift), dy - spread(c, .84) * (ry + lift), z))
        x = abs(p.x)
        if relief:
            out = 0
            if c > 0:
                if self.woman:
                    bust = self.s.get("poitrine", 1)
                    out += .056 * bust * (1 + self.fat * .6) * gauss(x - .074 * self.build, .050) * gauss(z - 1.700, .062 if z < 1.70 else .085) * c ** .5
                else:
                    pec = self.muscle * (1 + .4 * (self.build - 1))
                    out += .030 * pec * gauss(x - .092 * self.build, .062) * gauss(z - 1.745, .070) * c ** .5
                    out -= .007 * pec * gauss(x, .014) * gauss(z - 1.72, .10)
                    lean = self.muscle * (1 - min(1, self.fat * 1.6)) * (1 if relief > .8 else .3)
                    for row in (1.590, 1.508, 1.425):
                        out += .011 * lean * gauss(x - .038, .027) * gauss(z - row, .030)
                    out -= .006 * lean * gauss(x, .010) * gauss(z - 1.48, .16)
                    out -= .008 * lean * gauss(x - .105 * self.build, .028) * gauss(z - 1.42, .10)
            else:
                out += .020 * self.muscle * gauss(x - .110 * self.build, .065) * gauss(z - 1.74, .10)
                out -= .010 * gauss(x, .018) * gauss(z - 1.58, .24)
            p.y -= out * relief * (1 if c > 0 else -1)
        return p

    def weight(self, z):
        if z <= 1.24:
            return HIPS
        if z <= 1.36:
            return blend(HIPS, SPINE, (z - 1.24) / .12)
        if z <= 1.50:
            return SPINE
        return blend(SPINE, CHEST, min(1, (z - 1.50) / .12))


def levels(z0, z1, step=.034):
    n = max(2, round((z1 - z0) / step))
    return [z0 + (z1 - z0) * i / n for i in range(n + 1)]


def shell(m, body, z0, z1, mat, lift=.008, relief=.8, opening=None, folds=0.0, trim=None, tint=None, thick=.007, neck=None):
    """Vêtement qui épouse le buste entre deux hauteurs. opening(z) : demi-angle ouvert devant ; trim : matière des ourlets."""
    zs = levels(z0, z1)
    seed = m_seed(mat)

    def crease(turn, z):
        if not folds:
            return 0
        a = math.radians(turn)
        return folds * (.006 * math.sin(a * 5 + z * 26 + seed) * gauss(z - 1.42, .16) + .004 * math.sin(a * 3 - z * 40 + seed) * gauss(z - 1.60, .22))
    rows, turns = [], BODY_TURNS
    if opening:
        turns = None
    for z in [z0 - .001] + zs + [z1 + .001]:
        edge = z in (z0 - .001, z1 + .001)
        line = BODY_TURNS if not opening else [opening(z) + (360 - 2 * opening(z)) * i / 36 for i in range(37)]
        row = []
        for t in line:
            p = body.at(t, min(max(z, z0), z1), 0 if edge else lift + crease(t, z), relief)
            row.append(p)
        rows.append(row)
    if opening:  # bord devant : le tissu a une épaisseur
        for row in rows:
            inner = lambda p: Vector((p.x * .97, p.y + thick * 1.6, p.z))
            row.insert(0, inner(row[0]))
            row.append(inner(row[-1]))
    last = len(rows) - 2
    band = (lambda i, j: trim if i in (1, last - 1) else mat) if trim else mat
    m.grid(rows, band, lambda p: body.weight(p.z), not opening, tint)


def m_seed(name):
    return sum(map(ord, name)) % 17


def neck(m, s, body):
    f, fat, build = s.get("femme", False), s.get("gras", 0), s.get("carrure", 1)
    r = (.044 if f else .054) * (1 + (build - 1) * .5) + fat * .014
    rows = []
    for z, k, dy in ((1.915, 1.42, .012), (1.945, 1.10, .012), (1.980, .98, .010), (2.020, .98, .006), (2.060, 1.02, .008)):
        rows.append([Vector((math.sin(math.radians(a)) * r * k, dy - math.cos(math.radians(a)) * r * k * 1.02 - (.006 * gauss(z - 2.0, .012) * (not f) * max(0, math.cos(math.radians(a))) ** 8), z)) for a in range(0, 360, 20)])
    m.grid(rows, s["peau"], lambda p: blend(CHEST, HEAD, min(1, max(0, (p.z - 1.94) / .08))), True, lambda p: (.92, .88, .88))


def torso(m, s):
    body = Body(s)
    skin = s.get("torse_nu")
    z1 = 1.962
    rows = [[body.at(t, z, 0, 1 if skin else .75) for t in BODY_TURNS] for z in levels(1.05, z1)]
    ids = m.grid(rows, s["peau"] if skin else s["torse"], lambda p: body.weight(p.z))
    m.add(tuple(reversed(ids[0])), s["pantalon"])
    m.add(ids[-1], s["peau"])
    if not s.get("sans_cou"):
        neck(m, s, body)
    shell(m, body, 1.055, 1.262, s["pantalon"], .007, .3)
    if not skin:
        open_ = s.get("col", 26)
        # Chemise ou tunique, col ouvert sur la peau.
        shell(m, body, 1.18, 1.935, s["torse"], .006, .85, None, .45)
        m.grid([[body.at(t, z, l, .6) + Vector((0, 0, .010 * math.cos(math.radians(t)) * -1)) for t in BODY_TURNS] for z, l in ((1.905, .010), (1.930, .018), (1.948, .014), (1.940, .002))], s.get("col_teinte", s["torse"]), CHEST)
    if s.get("ceinture"):
        belt(m, body, s)
    return body


def belt(m, body, s):
    """Ceinture : cuir, passants, boucle à ardillon."""
    rows = [[body.at(t, z, l, .2) for t in BODY_TURNS] for z, l in ((1.222, .010), (1.226, .021), (1.246, .024), (1.266, .021), (1.270, .010))]
    m.grid(rows, s["ceinture"], HIPS)
    c, metal = body.at(0, 1.246, .026, .2), s.get("boucle", "or")
    frame = [Vector((math.copysign(abs(math.cos(a)) ** .5, math.cos(a)) * .032, -.005, math.copysign(abs(math.sin(a)) ** .5, math.sin(a)) * .026)) + c for a in [i / 16 * math.tau for i in range(17)]]
    m.strand(frame, .0055, .0050, metal, HIPS, lambda p: (0, -1, 0), 4, None, lambda t: 1)
    m.strand([c + Vector((-.026, -.008, 0)), c + Vector((.030, -.009, 0))], .0036, .0036, metal, HIPS, lambda p: (0, -1, 0), 4, None, lambda t: 1)
    for turn in (38, 82, 142, 218, 278, 322):
        p, q = body.at(turn, 1.218, .025, .2), body.at(turn, 1.274, .025, .2)
        m.strand([p, (p + q) / 2, q], .010, .004, s["ceinture"], HIPS, lambda v, d=body.at(turn, 1.246, .1, 0) - Vector((0, 0, 1.246)): d, 4, lambda t: (.8, .8, .8), lambda t: 1)


def pouch(m, body, turn, mat, size=1.0, clasp="or"):
    """Sacoche de ceinture à rabat."""
    out = (body.at(turn, 1.17, 0, 0) - Vector((0, 0, 1.17))).normalized()
    side = Vector((0, 0, 1)).cross(out).normalized()
    c = body.at(turn, 1.165, .036, 0)
    rows = []
    for z, w, d in ((-.062, .55, .5), (-.052, .90, .9), (-.010, 1, 1.05), (.034, .92, .92), (.046, .80, .60)):
        rows.append([c + side * spread(math.cos(a), .55) * .046 * w * size + out * spread(math.sin(a), .55) * .026 * d * size + Vector((0, 0, z * size)) for a in [i / 14 * math.tau for i in range(14)]])
    ids = m.grid(rows, mat, HIPS)
    m.add(tuple(reversed(ids[0])), mat)
    m.add(ids[-1], mat)
    m.grid([[c + side * x * .048 * size + out * d * size + Vector((0, 0, (z - (.010 * (1 - x * x) if k == 3 else 0)) * size)) for x in (-1, -.6, 0, .6, 1)] for k, (d, z) in enumerate(((-.010, .050), (.022, .052), (.032, .030), (.034, -.008), (.030, -.006)))], mat, HIPS, False, lambda p: (.78, .78, .78))
    m.ball(c + out * .036 * size + Vector((0, 0, -.006 * size)), .0075 * size, clasp, HIPS, 6, 4)


# ------------------------------------------------------------------ bas du corps : pans, robes

def skirt_weight(share):
    def weight(p):
        left = min(max(0.5 + p.x / 0.16, 0), 1)
        k = share * min(1, max(0, (1.25 - p.z) / .3))
        return {"hips": 1 - k, "upperleg.l": k * left, "upperleg.r": k * (1 - left)}
    return weight


def skirt(m, body, bottom, flare, mat, hem=None, folds=11, depth=.09, slit=None, top=1.262, lift=.014, jag=0.0, share=.75, band=1):
    """Jupe, pan de tunique ou robe : plis qui s'ouvrent vers le bas ; slit : demi-angle ouvert devant (degrés)."""
    n = 48
    zs = levels(bottom, top, .065)[::-1]
    rx0, ry0, dy0 = body.size(1.16)
    rng = random.Random(m_seed(mat) + folds)
    rows = []
    for k, z in enumerate(zs + [bottom + .004, bottom + .030]):
        inner = k >= len(zs)
        t = (top - z) / (top - bottom)
        row = []
        for i in range(n + 1 if slit else n):
            turn = (slit + (360 - 2 * slit) * i / n) if slit else i / n * 360
            a = math.radians(turn)
            wave = math.cos(a * folds + math.sin(a * 2) * .8)
            fold = 1 + depth * t * wave * (.7 + .3 * math.sin(a * 3 + 1))
            rx, ry, dy = body.size(max(z, 1.16)) if z > 1.16 else (rx0, ry0, dy0)
            out = lift + flare * t ** 1.15 - (.008 if inner else 0)
            cut = jag * (.5 + .5 * math.sin(a * 7.0 + 2 * math.sin(a * 3))) * max(0, t - .85) / .15
            row.append(Vector((spread(math.sin(a), .90) * (rx + out) * fold, dy - spread(math.cos(a), .90) * (ry + out * .92) * fold, z + cut)))
        rows.append(row)
    last = len(zs) - 1
    m.grid(rows, (lambda i, j: hem if last - band <= i else mat) if hem else mat, skirt_weight(share), not slit, lambda p: (lambda k: (k, k, k))(.86 + .14 * min(1, max(0, (p.z - bottom) / .4))))


def tassets(m, body, bottom, flare, mat, trim=None, count=9, lift=.018, shift=0.0, top=1.250):
    """Pans de cuir ou de fourrure qui se chevauchent, cousus d'un liseré."""
    for i in range(count):
        mid = (i + shift) / count * 360
        half = 360 / count * .60
        cut = bottom + (.040, -.015, .018)[i % 3]
        rows = []
        for k in range(7):
            t = k / 6
            z = top + (cut - top) * t
            row = []
            for u in (-1, -.9, -.45, 0, .45, .9, 1):
                a = math.radians(mid + half * u * (1 - .10 * t))
                rx, ry, dy = body.size(max(1.12, z))
                out = lift + flare * t + .010 * (1 - u * u) + .004 * (i % 2) - (.010 if abs(u) == 1 else 0)
                tip = .040 * u * u * max(0, (t - .8) / .2) if trim != "fourrure_claire" else .030 * (abs(u) > .4) * max(0, (t - .8) / .2)
                row.append(Vector((math.sin(a) * (rx + out), dy - math.cos(a) * (ry + out), z + tip)))
            rows.append(row)
        rows.append([p + (Vector((0, dy, p.z)) - p).normalized() * .010 for p in rows[-1]])
        m.grid(rows, (lambda k, j: trim if k >= 5 or j in (0, 5) else mat) if trim else mat, skirt_weight(.7), False)


# ------------------------------------------------------------------ bras et mains

def limb(m, points, mat, axis="x", sides=14, tint=None, square=1.0, caps=True, z=1.86):
    """Tube fin : (position, rayon 1, rayon 2, décalage 1, décalage 2, poids) déjà lissés."""
    at = [p[0] for p in points]
    n = max(4, round(abs(at[-1] - at[0]) / .022))
    rows, weights = [], []
    rising = at[-1] > at[0]
    xs = at if rising else [-a for a in at]
    for i in range(n + 1):
        x = xs[0] + (xs[-1] - xs[0]) * i / n
        r1, r2, d1, d2 = (monotone(xs, [p[k] for p in points], x) for k in (1, 2, 3, 4))
        k = next((j for j in range(len(xs) - 1) if x <= xs[j + 1] + 1e-9), len(xs) - 2)
        weights.append(blend(points[k][5], points[k + 1][5], (x - xs[k]) / (xs[k + 1] - xs[k])))
        v = x if rising else -x
        row = []
        for j in range(sides):
            a = j / sides * math.tau
            c, s = spread(math.cos(a), square), spread(math.sin(a), square)
            row.append({"x": (v, d1 + c * r1, d2 + s * r2), "z": (d1 + c * r1, d2 + s * r2, v), "y": (d1 + c * r1, v, d2 + s * r2)}[axis])
        rows.append(row)
    ids = []
    for row, w in zip(rows, weights):
        ids.append([m.vert(p, w) for p in row])
        if tint:
            for v in ids[-1]:
                m.tints[v] = tint(Vector(m.verts[v]))
    for a, b in zip(ids, ids[1:]):
        for j in range(sides):
            m.add((a[j], a[(j + 1) % sides], b[(j + 1) % sides], b[j]), mat)
    if caps:
        m.add(tuple(reversed(ids[0])), mat)
        m.add(ids[-1], mat)
    return ids


UP, LOW, HAND = {"upperarm.l": 1}, {"lowerarm.l": 1}, {"hand.l": 1}


def arm(m, s):
    """Bras gauche (les os vont vers +X) : deltoïde, biceps, avant-bras, main à cinq doigts."""
    f, muscle, fat = s.get("femme", False), s.get("muscle", .4), s.get("gras", 0)
    k = (.80 if f else .96) * (1 + (s.get("carrure", 1) - 1) * .75) + fat * .28
    z = 1.86
    bulk = lambda x: 1 + (muscle - .3) * .42 * (gauss(x - .250, .055) + gauss(x - .440, .080) + gauss(x - .700, .080))
    # Bras baissé, tout ce qui suit l'humérus en deçà de l'articulation remonte : trop de poids ici, et l'épaule fait une
    # boule au-dessus du col, comme chez un haltérophile. Le côté du cou reste donc au buste, et descend en pente.
    shape = [(.110, .048, .046, .004, z - .044, CHEST), (.170, .056, .052, .004, z - .046, blend(CHEST, UP, .05)), (.235, .058, .052, .002, z - .040, blend(CHEST, UP, .38)), (.300, .058, .054, .002, z - .022, blend(CHEST, UP, .88)), (.380, .056, .057, .002, z - .010, UP), (.450, .058, .058, -.002, z - .006, UP), (.520, .054, .056, .006, z, UP),
             (.580, .046, .047, .016, z, UP), (.625, .045, .046, .021, z, blend(UP, LOW, .5)), (.690, .054, .050, .014, z, LOW), (.760, .051, .046, .011, z, LOW), (.850, .040, .036, .008, z, LOW), (.930, .030, .0265, .005, z, blend(LOW, HAND, .15)), (.972, .029, .025, .004, z, blend(LOW, HAND, .7))]
    base = [(x, r1 * k * bulk(x), r2 * k * bulk(x), d1, d2, w) for x, r1, r2, d1, d2, w in shape]
    sleeve, fore, cuff = s["manches"]
    # Tout le bras d'un coup, ou seulement ce que demande « bras » : la tenue du héros se fait pièce par pièce.
    wants = lambda what: what in s.get("bras", ("peau", "manches", "brassard", "main"))

    def layer(x0, x1, mat, lift, tint=None, caps=True):
        xs = [p[0] for p in base]
        keep = [x0] + [x for x in xs if x0 + .012 < x < x1 - .012] + [x1]
        rows = []
        for x in keep:
            i = next(j for j in range(len(xs) - 1) if x <= xs[j + 1])
            e = lift(x) if callable(lift) else lift
            rows.append((x, *(monotone(xs, [p[c] for p in base], x) + e for c in (1, 2)), monotone(xs, [p[3] for p in base], x), monotone(xs, [p[4] for p in base], x), blend(base[i][5], base[i + 1][5], (x - xs[i]) / (xs[i + 1] - xs[i]))))
        return limb(m, rows, mat, tint=tint, caps=caps)
    if wants("peau"):
        layer(.110, .972, s["peau"], 0)
    if wants("poignet"):
        layer(.890, .972, s["peau"], 0)
    bare = s["peau"]
    crease = lambda amp: (lambda x: .009 + amp * math.sin(x * 95) * gauss(x - .60, .10))
    if sleeve != bare and wants("manches"):
        end = .972 if fore == sleeve else s.get("manche_courte", .400)
        layer(.112, min(end, .930), sleeve, crease(.0035))
        hem = min(end, .930)
        limb(m, [(hem - .018, *(v + .013 for v in _radius(base, hem)), .004, z, _w(base, hem)), (hem + .004, *(v + .014 for v in _radius(base, hem)), .004, z, _w(base, hem))], s.get("ourlet", sleeve))
    if fore not in (bare, sleeve) and wants("manches"):
        layer(.300, .930, fore, lambda x: .005 + .003 * math.sin(x * 100) * gauss(x - .60, .10) + s.get("ampleur", 0) * gauss(x - .84, .10))
        limb(m, [(.900, *(v + .010 for v in _radius(base, .900)), .006, z, LOW), (.934, *(v + .011 for v in _radius(base, .920)), .005, z, LOW)], s.get("ourlet", fore))
    if cuff and wants("brassard"):
        bracer(m, s, base, cuff)
    if wants("main"):
        hand(m, s, k)
    if s.get("epaulieres") and "bras" not in s:
        pauldron(m, s, k)


def _radius(base, x):
    xs = [p[0] for p in base]
    return monotone(xs, [p[1] for p in base], x), monotone(xs, [p[2] for p in base], x)


def _w(base, x):
    return LOW if x > .63 else UP


def bracer(m, s, base, mat):
    """Avant-bras de cuir ou de métal : coque, ourlets roulés, deux sangles à boucle."""
    z, trim = 1.86, s.get("lames", "cuir_sombre")
    ring = lambda x, e: (x, *(v + e for v in _radius(base, x)), monotone([p[0] for p in base], [p[3] for p in base], x), z, LOW)
    limb(m, [ring(.668, .010), ring(.690, .017), ring(.780, .014), ring(.860, .012), ring(.900, .010)], mat, sides=16)
    for x in (.672, .893):
        limb(m, [ring(x - .009, .010), ring(x - .005, .019), ring(x + .005, .019), ring(x + .009, .010)], trim, sides=16)
    for x in (.735, .825):
        limb(m, [ring(x - .009, .013), ring(x - .007, .020), ring(x + .007, .020), ring(x + .009, .013)], trim, sides=16)
        r1, r2 = _radius(base, x)
        m.ball((x, .010 - r1 - .021, z + .004), (.010, .004, .008), s.get("boucle", "or"), LOW, 6, 4)


def hand(m, s, k):
    """Main à demi fermée, prête à tenir : paume, quatre doigts en trois phalanges, pouce."""
    glove, bare = s.get("gants", s["peau"]), s["peau"]
    h, z = (.86 if s.get("femme") else 1.0) * (.75 + .25 * k), 1.86
    warm = (lambda p: (1, .90, .90)) if glove == bare else None
    limb(m, [(.955, .028 * h, .023 * h, .004, z, blend(LOW, HAND, .6)), (.985, .038 * h, .024 * h, .003, z, HAND), (1.020, .045 * h, .026 * h, .001, z - .001, HAND), (1.055, .045 * h, .024 * h, 0, z - .003, HAND), (1.078, .040 * h, .019 * h, 0, z - .006, HAND)], glove, sides=14, square=.8, tint=warm)
    if glove != bare:
        limb(m, [(.930, .036, .032, .005, z, LOW), (.944, .041, .037, .005, z, LOW), (.966, .037, .032, .004, z, HAND)], s.get("ourlet_gants", glove), sides=14)
    fingers = s.get("mitaines") and glove != bare
    for i, (y, long, r) in enumerate(((-.0335, .92, .0110), (-.0115, 1.04, .0116), (.0110, 1.0, .0112), (.0325, .82, .0098))):
        y *= h
        path = [(1.066, y, z - .004), (1.090, y, z - .010), (1.104, y * .98, z - .030 * long), (1.101, y * .95, z - .052 * long), (1.082, y * .92, z - .070 * long), (1.062, y * .90, z - .072 * long)]
        swell = lambda t: (1.0 + .10 * math.sin(t * math.pi * 3)) * (1 - .24 * t) * (1 if t < .97 else .72)
        m.strand(path, r * h, r * h, glove, HAND, lambda p, y=y: (p.x - 1.05, 0, p.z - (z - .045)), 7, (lambda t: (1, .92, .92)) if warm else None, swell)
    if s.get("griffes"):
        for y, long in ((-.0335, .92), (-.0115, 1.04), (.0110, 1.0), (.0325, .82)):
            y *= h
            m.strand([(1.088, y * .92, z - .066 * long), (1.074, y * .90, z - .100 * long), (1.045, y * .88, z - .128 * long)], .0095 * h, .0075 * h, s["griffes"], HAND, None, 6, None, lambda t: 1 - .93 * t)
    m.strand([(.990, -.028 * h, z - .002), (1.012, -.050 * h, z - .014), (1.034, -.054 * h, z - .034), (1.050, -.046 * h, z - .052), (1.062, -.036 * h, z - .060)], .0135 * h, .0130 * h, glove, HAND, lambda p: (0, -1, .3), 7, None, lambda t: (1.08 - .30 * t) * (1 if t < .97 else .7))


def pauldron(m, s, k):
    """Épaulière à lames qui se chevauchent, bordées et rivetées."""
    mat, rim = s["epaulieres"]
    z, w = 1.86, {"chest": .30, "upperarm.l": .70}
    size = k * 1.10
    for j, (x0, x1, r, dz) in enumerate(((.262, .385, .088, .004), (.190, .318, .100, .012), (.105, .255, .106, .024))):
        rows = []
        for t in (0, .02, .3, .65, .93, 1.0, 1.02):
            x = x0 + (x1 - x0) * t
            rr = r * size * (.80 + .28 * math.sin(min(1, t * 1.05) * math.pi * .62)) + (.004 if .9 < t < 1.01 else 0) - (.010 if t in (0, 1.02) else 0)
            rows.append([(x, math.cos(a) * rr * 1.02, z + dz + math.sin(a) * rr * .96) for a in [math.radians(-38 + i * 256 / 16) for i in range(17)]])
        m.grid(rows, lambda i, c: rim if i >= 4 else mat, w, False)
        for a in (20, 90, 160):
            rr = r * size * 1.055
            a = math.radians(a)
            m.ball((x1 - .012, math.cos(a) * rr, z + dz + math.sin(a) * rr * .95), .0065, s.get("rivet", "or"), w, 6, 3)
    if s.get("pointes"):
        m.spike((.200, 0, z + .110 * size), (.285, .010, z + .265 * size), .026, s["pointes"], w)
        m.spike((.270, .026, z + .095 * size), (.365, .040, z + .200 * size), .021, s["pointes"], w)


# ------------------------------------------------------------------ jambes et bottes

def arm_size(s):
    """Grosseur des bras, pour les épaulières."""
    return (.80 if s.get("femme") else .96) * (1 + (s.get("carrure", 1) - 1) * .75) + s.get("gras", 0) * .28


def leg_rows(s):
    """Mesures de la jambe gauche, de la hanche à la cheville : (hauteur, rayons, décalages, poids)."""
    x, f, fat, muscle = .105, s.get("femme", False), s.get("gras", 0), s.get("muscle", .4)
    k = (.98 if f else 1.0) * (1 + (s.get("carrure", 1) - 1) * .55) + fat * .30
    up, low, foot, toes = {"upperleg.l": 1}, {"lowerleg.l": 1}, {"foot.l": 1}, {"toes.l": 1}
    knee = blend(up, low, .5)
    calf = 1 + (muscle - .4) * .25
    shape = [(1.235, .070, .096, x - .014, 0, blend({"hips": 1}, up, .45)), (1.130, .092, .112, x + .002, -.002, blend({"hips": 1}, up, .85)), (1.000, .090, .104, x + .004, -.010, up), (.850, .072, .084, x, -.016, up), (.740, .061, .070, x, -.022, up), (.665, .057, .064, x, -.022, knee),
             (.590, .055, .064, x + .002, -.002, low), (.480, .060 * calf, .070 * calf, x + .003, .026, low), (.360, .049, .056, x, .042, low), (.240, .036, .042, x, .048, low), (.170, .034, .042, x, .048, low)]
    rows = [(z, r1 * k, r2 * k, d1, d2, w) for z, r1, r2, d1, d2, w in shape]
    return k, knee, rows


def leg_point(s, turn, z, lift=0.0):
    """Point de la jambe gauche : angle (degrés, 0 = devant, 90 = dehors), hauteur."""
    rows = leg_rows(s)[2]
    r1, r2, d1, d2 = (monotone([-r[0] for r in rows], [r[c] for r in rows], -z) for c in (1, 2, 3, 4))
    a = math.radians(turn)
    puff = s.get("bouffant", 0) * .035 * gauss(z - .72, .22)
    return Vector((d1 + math.sin(a) * (r1 + lift + puff), d2 - math.cos(a) * (r2 + lift + puff), z))


def leg(m, s):
    x, wants = .105, lambda what: what in s.get("jambe", ("pantalon", "pied"))
    k, knee, rows = leg_rows(s)
    baggy = s.get("bouffant", 0)
    full = [(z, r1 + .006 + baggy * .035 * gauss(z - .72, .22) + .0035 * math.sin(z * 75) * (gauss(z - .66, .07) + gauss(z - 1.06, .06)), r2 + .006 + baggy * .035 * gauss(z - .72, .22), d1, d2, w) for z, r1, r2, d1, d2, w in rows]
    if wants("pantalon"):
        limb(m, full, s["pantalon"], axis="z", sides=16)
    if wants("pied"):
        if s["bottes"]:
            boots(m, s, rows)
        else:
            bare_foot(m, s, k)
    if s.get("genouilleres") and wants("pantalon"):
        c, mat = Vector((x, -.090 * k, .672)), s["genouilleres"]
        rows2 = []
        for t, e in ((1.0, -.012), (.96, .004), (.62, .020), (.25, .028)):
            rows2.append([c + Vector((math.cos(a) * .058 * t * k, -e + abs(math.cos(a)) * .030 * t, math.sin(a) * .072 * t)) for a in [i / 14 * math.tau for i in range(14)]])
        ids = m.grid(rows2, lambda i, j: s.get("lames", "cuir") if i < 1 else mat, knee)
        m.add(ids[-1], mat)


def bare_foot(m, s, k):
    """Pied nu : cheville, voûte, cinq orteils ; griffus pour les bêtes."""
    x, skin, foot, toes = .105, s.get("pied", s["peau"]), {"foot.l": 1}, {"toes.l": 1}
    g = k * s.get("pointure", 1)
    limb(m, [(.215, .038 * g, .044 * g, x, .048, {"lowerleg.l": 1}), (.130, .042 * g, .052 * g, x, .046, foot), (.060, .046 * g, .062 * g, x, .046, foot)], skin, axis="z", sides=14)
    limb(m, [(.115, .024 * g, .026, x, .034, foot), (.085, .042 * g, .046, x, .046, foot), (.010, .046 * g, .060, x, .062, foot), (-.060, .056 * g, .044, x, .046, blend(foot, toes, .3)), (-.125, .060 * g, .030, x, .032, toes), (-.150, .050 * g, .024, x, .028, toes)], skin, axis="y", sides=14, square=.85)
    for i in range(5):
        dx, long, r = (-.042 + i * .021) * g, (.062, .066, .060, .052, .042)[i], (.0170, .0125, .0120, .0115, .0105)[i] * g
        tip = Vector((x + dx * 1.15, -.140 - long, .016))
        m.strand([(x + dx, -.130, .030), (x + dx * 1.1, -.140 - long * .5, .032), tip], r, r, skin, toes, None, 7, None, lambda t: 1 if t < .9 else .7)
        if s.get("griffes"):
            m.spike(tip + Vector((0, .012, .006)), tip + Vector((dx * .2, -.052, -.012)), r * .80, s["griffes"], toes)


def boots(m, s, leg_rows):
    """Bottes : tige à revers, sangles, coup-de-pied, semelle épaisse et talon."""
    boot, rim = s["bottes"]
    x, low, foot, toes = .105, {"lowerleg.l": 1}, {"foot.l": 1}, {"toes.l": 1}
    top = s.get("tige", .46)
    zs = [-r[0] for r in leg_rows]
    at = lambda z, c: monotone(zs, [r[c] for r in leg_rows], -z)
    ample = s.get("ample", 0)
    ring = lambda z, e: (z, at(z, 1) + e + ample, at(z, 2) + e + ample, at(z, 3), at(z, 4), low)
    shaft = [ring(top, .013), ring((top + .20) / 2 + .05, .012), ring(.26, .014), (.180, .047, .056, x, .046, blend(low, foot, .35)), (.120, .050, .062, x, .044, foot), (.080, .050, .064, x, .044, foot)]
    limb(m, shaft, boot, axis="z", sides=16)
    # Revers.
    limb(m, [ring(top + .014, .010), ring(top + .012, .021), ring(top - .030, .024), ring(top - .052, .022), ring(top - .054, .012)], rim, axis="z", sides=16)
    if s.get("jambieres"):
        mat = s["jambieres"]
        rows = [[(at(z, 3) + math.sin(math.radians(a)) * (at(z, 1) + e), at(z, 4) - math.cos(math.radians(a)) * (at(z, 2) + e + .010 * gauss(a, 14)), z) for a in range(-100, 101, 20)] for z, e in ((top + .075, .014), (top + .070, .026), (top + .02, .030), ((top + .2) / 2, .026), (.215, .022), (.205, .012))]
        m.grid(rows, lambda i, j: s.get("lames", rim) if i in (0, 4) else mat, low, False)
    # Pied : dessus arrondi, bout renforcé.
    limb(m, [(.112, .030, .034, x, .042, foot), (.092, .046, .054, x, .056, foot), (.030, .050, .068, x, .070, foot), (-.040, .053, .054, x, .056, blend(foot, toes, .3)), (-.110, .053, .040, x, .042, toes), (-.170, .044, .032, x, .034, toes), (-.205, .022, .018, x, .026, toes)], boot, axis="y", sides=14, square=.82)
    # Semelle.
    outline = [(-.030, .110), (.030, .110), (.045, .080), (.046, .010), (.050, -.060), (.054, -.110), (.046, -.170), (.022, -.212), (-.022, -.212), (-.044, -.170), (-.052, -.110), (-.048, -.060), (-.044, .010), (-.045, .080)]
    w = lambda p: toes if p.y < -.07 else foot
    rows = [[(x + px * g, py * g + .0, z) for px, py in outline] for z, g in ((-.004, .96), (.0, 1.02), (.020, 1.04), (.026, 1.0))]
    ids = m.grid(rows, "semelle", w)
    m.add(tuple(reversed(ids[0])), "semelle")
    m.add(ids[-1], "semelle")
    for z in ((top - .09), (.165)):
        e = .021 if z > .2 else .006
        if z > .2:
            limb(m, [ring(z - .011, .012), ring(z - .009, e), ring(z + .009, e), ring(z + .011, .012)], rim, axis="z", sides=16)
            m.ball((x + at(z, 1) + .020, at(z, 4), z), (.005, .011, .010), s.get("boucle", "or"), low, 6, 4)


# ------------------------------------------------------------------ accessoires

def sash(m, body, mat, z0=1.86, z1=1.28, left=True, width=.020, z_back=None):
    """Bandoulière qui épouse le buste, devant et derrière."""
    turn0, turn1 = (52, -58) if left else (-52, 58)
    for back in (False, True):
        points = []
        for k in range(13):
            t = k / 12
            turn = turn0 + (turn1 - turn0) * t
            points.append(body.at(180 - turn if back else turn, z0 + (z1 - z0) * t, .021, 1))
        m.strand(points, width, .0045, mat, lambda p: body.weight(p.z), lambda p: Vector((p.x, p.y, 0)), 4, None, lambda t: 1)


def scarf(m, body, mat, tail=True, turns=2):
    """Écharpe enroulée, un pan qui pend."""
    for r in range(turns):
        ring = []
        for i in range(13):
            a = i / 12 * math.tau
            ring.append(Vector((math.sin(a) * (.098 - r * .012), .012 - math.cos(a) * (.094 - r * .010), 1.945 + r * .032 + .010 * math.sin(a * 2 + r))))
        m.strand(ring, .028, .022, mat, CHEST, lambda p: (p.x, p.y, .4), 6, None, lambda t: 1 + .10 * math.sin(t * 40 + r))
    if tail:
        for dx, long in ((.035, .34), (.065, .26)):
            m.strand([Vector((dx, body.at(12, 1.93, .02).y - .012, 1.935))] + [body.at(math.degrees(math.asin(min(.9, dx / .2))), 1.93 - long * t, .024) for t in (.25, .5, .75, 1)], .030, .006, mat, lambda p: body.weight(p.z), lambda p: (0, -1, 0), 6, None, lambda t: .9 + .25 * t)


def hood_down(m, body, mat):
    """Capuche rabattue : gros bourrelet souple autour du cou, poche dans le dos."""
    rows = []
    for t in range(9):
        a = t / 8 * math.pi
        row = []
        for i in range(24):
            b = i / 24 * math.tau
            back = max(0, -math.cos(b))
            r, h = .112 + .036 * math.cos(a) + .018 * back, .030 * math.sin(a) * (1 + .9 * back)
            row.append(Vector((math.sin(b) * r * 1.10, .020 - math.cos(b) * r, 1.918 + h + .020 * back - .022 * max(0, math.cos(b)))))
        rows.append(row)
    m.grid(rows, mat, CHEST)
    pocket = []
    for z, w, d in ((1.965, .105, .150), (1.930, .112, .182), (1.880, .098, .190), (1.820, .070, .180), (1.770, .030, .160)):
        pocket.append([Vector((math.sin(b) * w, .055 + abs(math.cos(b)) ** .8 * (d - .055), z)) for b in [math.radians(-90 + i * 18) for i in range(11)]])
    m.grid(pocket, mat, CHEST, False)


def hood_up(m, mat, tip=True, deep=1.0, visor=False):
    """Capuche relevée, bord ourlé, ombre à l'intérieur ; visor : une pointe retombe sur le front."""
    first = len(m.verts)
    def row(z, rx, ry, y, grow=0.0, forward=1.0):
        out = []
        for i in range(21):
            a = math.radians(-146 + i * 14.6)
            c = math.cos(a)
            out.append(Vector((math.sin(a) * (rx + grow), y + c * (ry + grow) * (1.0 if c > 0 else 1.10 * deep * forward), z)))
        return out
    spec = [(1.890, .178, .140, .026), (1.940, .142, .124, .022), (2.010, .118, .122, .018), (2.090, .122, .132, .016), (2.180, .126, .142, .016), (2.270, .125, .146, .020), (2.345, .112, .138, .022), (2.400, .080, .112, .026), (2.428, .040, .066, .034)]
    outer = [row(*r) for r in spec]
    inner = [row(*r, grow=-.007, forward=.97) for r in spec]
    weight = lambda p: blend(CHEST, HEAD, min(1, max(0, (p.z - 1.93) / .10)))
    m.grid(outer, mat, weight, False)
    m.grid([r[::-1] for r in inner], mat, weight, False, lambda p: (.45, .45, .5))
    m.add([m.vert(p, HEAD) for p in outer[-1]], mat)
    for e in (0, -1):
        m.strand([(o[e] + i[e]) / 2 for o, i in zip(outer, inner)], .008, .008, mat, weight, lambda p: (0, -1, 0), 6, lambda t: (.8, .8, .8), lambda t: 1)
    m.strand([outer[-1][0], (outer[-1][0] + outer[-1][-1]) / 2 + Vector((0, -.012, .010)), outer[-1][-1]], .010, .008, mat, HEAD, None, 6, None, lambda t: 1)
    if visor:
        # Du bord gauche au bord droit, trois rangs qui avancent puis plongent devant le front.
        ridge = []
        for k in (6, 7, 8):
            left, right = outer[k][0], outer[k][-1]
            out, drop = ((.052, .050), (.060, .020), (.030, -.006))[k - 6]
            ridge.append([left.lerp(right, u) + Vector((0, -out * math.sin(u * math.pi) ** .8, (.036 - drop) * math.sin(u * math.pi))) for u in [i / 10 for i in range(11)]])
        m.grid(ridge[::-1], mat, HEAD, False)
        m.grid([[p + Vector((0, .006, -.004)) for p in r] for r in ridge], mat, HEAD, False, lambda p: (.4, .4, .45))
        m.strand(ridge[0], .008, .008, mat, HEAD, None, 6, lambda t: (.8, .8, .8), lambda t: 1)
    if tip:
        m.strand([Vector((0, .080, 2.395)), Vector((0, .150, 2.375)), Vector((0, .215, 2.310)), Vector((0, .235, 2.235))], .060, .045, mat, HEAD, lambda p: (0, .5, 1), 8)
    collar = [[Vector((math.sin(a) * r, .020 - math.cos(a) * r * .84, z)) for a in [i / 24 * math.tau for i in range(24)]] for z, r in ((1.850, .205), (1.900, .172), (1.945, .128), (1.965, .100), (1.955, .085))]
    m.grid(collar, mat, CHEST)
    m.carved |= set(range(first, len(m.verts)))


def cloak(m, mat, bottom, hem=None, width=.24, folds=7, clasp="or", jag=0.0, room=0.0):
    """Cape à plis, doublée, agrafée aux clavicules."""
    # Un point au creux et un sur la crête de chaque pli : de grands pans francs, sans réduction après coup.
    first, count = len(m.verts), folds * 2 + 1
    zs = levels(bottom, 1.915, .11)[::-1]
    outer, inner = [], []
    for z in zs:
        t = (1.915 - z) / (1.915 - bottom)
        rx = monotone([0, .10, .35, 1], [.156, .250 + room * .5, width + room * .5, width + .085 + room], t)
        ry = monotone([0, .10, .35, 1], [.124, .196 + room * .8, .212 + room * .6, .285 + room], t)
        a_row, b_row = [], []
        for i in range(count):
            u = i / (count - 1) * 2 - 1
            a = math.radians(98 * u)
            wave = 1 + .085 * t * math.cos(u * math.pi * folds) * (.6 + .4 * math.cos(u * 5))
            cut = jag * (.5 + .5 * math.sin(u * 23 + math.sin(u * 9) * 2)) * max(0, t - .88) / .12
            p = Vector((math.sin(a) * rx * wave, .012 + math.cos(a) * ry * wave, z + cut))
            a_row.append(p)
            b_row.append(p - Vector((math.sin(a), math.cos(a), 0)) * .018)
        outer.append(a_row)
        inner.append(b_row)

    def weight(p):
        if p.z > 1.70:
            return CHEST
        if p.z > 1.30:
            return blend(CHEST, SPINE, min(1, (1.70 - p.z) / .25))
        k = min(1, (1.30 - p.z) / .9)
        left = min(max(.5 + p.x / .3, 0), 1)
        return {"hips": 1 - .34 * k, "upperleg.l": .34 * k * left, "upperleg.r": .34 * k * (1 - left)}
    last = len(zs) - 2
    skin = (lambda i, j: hem if i >= last or j in (0, count - 2) else mat) if hem else mat
    m.grid(outer, skin, weight, False, lambda p: (lambda k: (k, k, k))(.84 + .16 * min(1, max(0, (p.z - bottom) / .5))))
    m.grid([r[::-1] for r in inner], mat, weight, False, lambda p: (.55, .55, .6))
    m.grid([outer[-1], inner[-1]], hem or mat, weight, False)
    m.carved |= set(range(first, len(m.verts)))
    if clasp:
        for x in (-1, 1):
            m.ball((x * .128, -.098, 1.872), (.018, .010, .018), clasp, CHEST, 10, 5)
        m.strand([(-.128, -.106, 1.868), (-.06, -.150, 1.835), (.0, -.160, 1.825), (.06, -.150, 1.835), (.128, -.106, 1.868)], .0045, .0045, clasp, CHEST, None, 5, None, lambda t: 1 + .3 * math.sin(t * 60))


def fur_collar(m, mat, light, r=.235, z=1.885):
    """Col de fourrure : touffes en deux rangs."""
    rng = random.Random(3)
    ring = [Vector((math.sin(i / 24 * math.tau) * r * .82, .014 - math.cos(i / 24 * math.tau) * r * .58, z)) for i in range(25)]
    m.strand(ring, .050, .040, mat, CHEST, lambda p: (p.x, p.y, .8), 8, None, lambda t: 1)
    for row, (count, out, down) in enumerate(((26, .085, .075), (22, .060, .020))):
        for i in range(count):
            a = (i + .5 * row) / count * math.tau
            c, s = math.sin(a), -math.cos(a)
            base = Vector((c * r * .84, .014 + s * r * .60, z + .012 + row * .022))
            l = rng.uniform(.8, 1.2)
            m.strand([base, base + Vector((c * out * .6, s * out * .5, .012)) * l, base + Vector((c * out, s * out * .8, -down * .5)) * l, base + Vector((c * out * 1.05, s * out * .85, -down)) * l], .026, .015, light if rng.random() < .35 else mat, CHEST, lambda p: (p.x, p.y, .5), 5, lambda t: (.8 + .2 * t,) * 3)


def quiver(m, feather="mana"):
    """Carquois en travers du dos."""
    a, b = Vector((-.02, .205, 1.42)), Vector((-.115, .205, 1.90))
    m.strand([a, a.lerp(b, .15), a.lerp(b, .5), a.lerp(b, .9), b], .052, .046, "cuir", lambda p: SPINE if p.z < 1.55 else CHEST, lambda p: (0, 1, 0), 12, None, lambda t: .82 + .22 * t)
    for t in (.06, .93):
        p = a.lerp(b, t)
        m.strand([p, p + (b - a).normalized() * .022], .056, .050, "cuir_clair", CHEST, lambda p: (0, 1, 0), 12, None, lambda t: 1)
    d = (b - a).normalized()
    for i in range(6):
        o = Vector((math.cos(i * 1.05) * .024, math.sin(i * 1.05) * .022, 0))
        p = b + o
        m.strand([p, p + d * (.15 + .02 * (i % 3))], .0035, .0035, "bois_clair", CHEST, None, 5, None, lambda t: 1)
        for k in range(3):
            n = Vector((math.cos(k * 2.09), math.sin(k * 2.09), 0))
            q = p + d * .085
            m.solid([q, q + d * .055, q + d * .045 + n * .014, q + d * .008 + n * .012, q + d * .03 + Vector((n.y, -n.x, 0)) * .0015], [(0, 3, 2, 1), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], feather if i % 2 else "lin", CHEST)


def buttons(m, body, zs, mat, turn=0, r=.0085):
    for z in zs:
        m.ball(body.at(turn, z, .014, .85), (r, r * .6, r), mat, lambda p: body.weight(p.z), 8, 4)


def apron(m, body, mat, bottom=.62, under=(.20, .17), top=1.70):
    """Tablier à bavette (ou noué à la taille si top = 1.27), posé sur la jupe under = (bas, évasement)."""
    first = len(m.verts)
    rows = []
    for z in levels(bottom, top, .06)[::-1]:
        half = monotone([bottom, 1.10, 1.27, 1.40, 1.70], [44, 54, 62, 44, 30], z)
        t = max(0, (1.262 - z) / (1.262 - under[0]))
        row = []
        for i in range(13):
            u = i / 12 * 2 - 1
            p = body.at(half * u, max(z, 1.20), .038 + .020 * gauss(z - 1.24, .09), .9)
            if t:
                a, (rx, ry, dy) = math.radians(half * u), body.size(max(z, 1.16))
                out = .058 + under[1] * t ** 1.15 + .012 * t * math.cos(u * 14)
                q = Vector((spread(math.sin(a), .90) * (rx + out), dy - spread(math.cos(a), .90) * (ry + out), z))
                p = p.lerp(q, min(1, t * 6))
            row.append(Vector((p.x, p.y, z)))
        rows.append(row)
    m.grid(rows, mat, lambda p: skirt_weight(.72)(p) if p.z < 1.25 else body.weight(p.z), False)
    m.grid([[p + Vector((0, .006, 0)) for p in r[::-1]] for r in rows], mat, lambda p: skirt_weight(.72)(p) if p.z < 1.25 else body.weight(p.z), False)
    ring = [body.at(t, 1.262, .026, .2) for t in range(0, 361, 15)]
    m.strand(ring, .012, .004, mat, HIPS, lambda p: (p.x, p.y, 0), 4, lambda t: (.8, .8, .8), lambda t: 1)
    m.carved |= set(range(first, len(m.verts)))


def breastplate(m, body, mat, trim, z0=1.36, z1=1.86):
    """Plastron de plates bombé, arête centrale, bords roulés."""
    zs = levels(z0, z1, .045)
    rows = []
    for k, z in enumerate([z0] + zs + [z1]):
        edge = k in (0, len(zs) + 1)
        half = monotone([z0, 1.60, 1.76, z1], [104, 100, 74, 46], z)
        rows.append([body.at(half * (i / 10 - 1), z, .006 if edge else .022 + .012 * gauss(half * (i / 10 - 1), 12), .75) for i in range(21)])
    last = len(rows) - 2
    m.grid(rows, lambda i, j: trim if i in (1, last - 1) or j in (0, 19) else mat, lambda p: body.weight(p.z), False)
    rows = [[body.at(180 + 78 * (i / 8 - 1), z, .020, .6) for i in range(17)] for z in zs]
    m.grid(rows, mat, lambda p: body.weight(p.z), False)
    for x in (1, -1):
        m.strand([body.at(x * 40, z1 - .02, .024), Vector((x * .125, -.045, 1.925)), Vector((x * .130, .040, 1.930)), body.at(180 - x * 40, z1 - .02, .024)], .024, .005, trim, CHEST, lambda p: (0, p.y * 4, 1), 4, None, lambda t: 1)
