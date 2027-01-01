"""Les signes des lieux (notes de conception §5.6) : une silhouette par sorte de lieu, plus haute que les arbres (20 m),
qu'on reconnaît de loin sans savoir ce qui attend dessous. À l'échelle réelle : 1 unité = 1 m.

    blender -b -P Tools/blender/generer_signaux.py [-- dossier dossier_des_images]

Rangés comme chez Zelda, du plus visible au moins visible : donjon, village mort, ruine, gisement, passage, petit autel.
Aucun signe religieux réel, aucune inscription, pas de pierres empilées.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(__file__))
from generer_decor import Builder, add_limb, add_rock, clear_scene, cylinder, export, prism  # noqa: E402
from generer_reperes import blob, shoot  # noqa: E402


def polar(a, r, z=0.0):
    return Vector((math.cos(a) * r, math.sin(a) * r, z))


def rocks(b, rng, count, near, far, size, mats=("roche", "roche_sombre")):
    for k in range(count):
        s = rng.uniform(*size)
        add_rock(b, polar(k / count * math.tau + rng.uniform(-.3, .3), rng.uniform(near, far), s * .1), s, rng, rng.choice(mats), .7)


def rope(b, points, r=.06):
    for p, q in zip(points, points[1:]):
        add_limb(b, p, q, r, r, 4)


def sheet(b, points, thick, mat):
    """Toile ou planche : polygone épais."""
    n = (points[1] - points[0]).cross(points[2] - points[0]).normalized() * thick
    prism(b, [p - n / 2 for p in points], n, mat)


def claw():
    """Donjon : un arbre mort immense, griffu, tordu d'un seul côté ; 24 m."""
    rng, b = random.Random(91), Builder()
    trunk = [Vector(p) for p in ((0, 0, -.8), (.5, .2, 4), (-.3, .5, 9), (.9, .2, 14), (2.6, 0, 18.5), (5.2, -.3, 21.5), (8.0, -.2, 22.2))]
    radii = (1.55, 1.1, .92, .75, .52, .32, .05)
    for i in range(6):
        add_limb(b, trunk[i], trunk[i + 1], radii[i], radii[i + 1], 7)
    for k in range(6):
        a = k / 6 * math.tau + .3
        add_limb(b, polar(a, .7, 1.4), polar(a, 2.6, -.5), .55, .12, 5)
    # Quatre griffes, toutes recourbées vers le même côté.
    for start, rise, reach, side, r in ((trunk[2], 7, 5.2, -2.2, .48), (trunk[3], 7.2, 3.6, 2.0, .42), (trunk[3], 9.6, 1.2, -.9, .40), (trunk[4], 5.8, 2.4, 1.3, .30)):
        mid = start + Vector((-.9, side * .6, rise * .55))
        high = start + Vector((.6, side, rise * .92))
        add_limb(b, start, mid, r, r * .7, 6)
        add_limb(b, mid, high, r * .7, r * .42, 5)
        add_limb(b, high, start + Vector((reach, side * 1.1, rise)), r * .42, .03, 4)
    for base, tip in (((-.3, .5, 6.5), (-3.6, 1.4, 8.6)), ((.2, .3, 11), (-2.6, -1.6, 13.6))):
        add_limb(b, Vector(base), Vector(tip), .3, .04, 4)
    return b.finish("sign_dungeon")


def watch():
    """Village mort : une vigie de bois qui penche, son toit à moitié tombé ; 23 m."""
    rng, b = random.Random(92), Builder()
    lean = Matrix.Rotation(math.radians(6), 3, "Y")
    at = lambda x, y, z: lean @ Vector((x, y, z))
    feet, top, high = 2.3, 1.35, 17.5
    corner = lambda sx, sy, z: at(sx * (feet + (top - feet) * z / high), sy * (feet + (top - feet) * z / high), z)
    sides = ((-1, -1), (1, -1), (1, 1), (-1, 1))
    for sx, sy in sides:
        add_limb(b, corner(sx, sy, -1), corner(sx, sy, high), .26, .19, 5)
    for k, z in enumerate((3.6, 7.6, 11.4, 14.8)):
        for i in range(4):
            p, q = sides[i], sides[(i + 1) % 4]
            if (k, i) in ((1, 2), (3, 0)):
                continue  # une traverse manque, l'autre pend
            add_limb(b, corner(*p, z), corner(*q, z), .13, .13, 4)
            add_limb(b, corner(*p, z), corner(*q, z - 3.2), .09, .09, 4)
    sheet(b, [at(-2.1, -2.1, high), at(2.1, -2.1, high), at(2.1, 2.1, high), at(-2.1, 1.2, high)], .22, "bois")
    for sx, sy in ((-1, -1), (1, -1), (1, 1)):
        add_limb(b, at(sx * 1.8, sy * 1.8, high), at(sx * 1.7, sy * 1.7, high + 2.9), .13, .12, 4)
    for sx, sy, tx, ty in ((-1, -1, 1, -1), (1, -1, 1, 1)):
        add_limb(b, at(sx * 1.9, sy * 1.9, high + 1.0), at(tx * 1.9, ty * 1.9, high + 1.0), .08, .08, 4)
    peak = at(.1, 0, high + 5.4)
    eaves = [at(-2.5, -2.4, high + 2.8), at(2.5, -2.4, high + 2.8), at(2.5, 2.4, high + 2.8)]
    sheet(b, [eaves[0], eaves[1], peak], .16, "chaume")
    sheet(b, [eaves[1], eaves[2], peak], .16, "chaume_c")
    add_limb(b, at(-1.7, 1.7, high + .2), at(-3.2, 2.6, high - 3.4), .11, .09, 4)
    for k in range(7):
        a = rng.uniform(0, math.tau)
        add_limb(b, polar(a, 3.6, .15), polar(a + rng.uniform(.3, .9), 5.0, .3), .12, .10, 4)
    return b.finish("sign_fallen")


def gable():
    """Ruine : un pignon resté debout, sa fenêtre vide et sa cheminée ; 21 m."""
    rng, b = random.Random(93), Builder()
    row = .8
    for k in range(26):
        z = k * row - 1.0
        half = 3.5 if z < 11.5 else 3.5 - (z - 11.5) * .44
        left, right = -half, half
        # Le mur s'est défait d'un côté, en escalier.
        right -= max(0, (z - 5.5) * .27) + rng.uniform(0, .5) * (z > 5)
        if z > 19.6 or right - left < .7:
            break
        x, shift = left, (k % 2) * .6
        while x < right - .05:
            w = min(rng.uniform(1.0, 1.5) if x > left else .8 + shift, right - x)
            mid = x + w / 2
            door = abs(mid + .6) < .95 and z < 2.9
            window = abs(mid + .9) < .8 and 7.4 < z < 11.2
            if not door and not window:
                d = .58 + rng.uniform(-.05, .05)
                prism(b, [Vector((x + .012, -d, z)), Vector((x + w - .012, -d, z)), Vector((x + w - .012, d, z)), Vector((x + .012, d, z))], Vector((0, 0, row - .012)), "pierre" if rng.random() < .66 else "pierre_sombre")
            x += w
    for k in range(24):  # la cheminée, contre le pignon
        z = k * .86 - .8
        r = 1.0 if z < 9 else .78
        prism(b, [Vector((-2.9 - r, .62, z)), Vector((-2.9 + r, .62, z)), Vector((-2.9 + r, .62 + 2 * r, z)), Vector((-2.9 - r, .62 + 2 * r, z))], Vector((rng.uniform(-.03, .03), rng.uniform(-.03, .03), .845)), "pierre_sombre" if k % 3 else "pierre")
    for k in range(12):
        s = rng.uniform(.4, 1.0)
        add_rock(b, Vector((rng.uniform(-.5, 5.2), rng.choice((-1, 1)) * rng.uniform(1.5, 3.4), s * .1)), s, rng, rng.choice(("pierre", "pierre_sombre")), .7)
    return b.finish("sign_ruin")


def seam():
    """Gisement : trois dents de roche éclatées, rouges de minerai, et l'échafaudage d'un ancien chantier ; 21 m."""
    rng, b = random.Random(94), Builder()

    def tooth(x, y, height, radius, tilt):
        sides, rings = 6, 6
        turn, ring = rng.uniform(0, 1), []
        for k in range(rings):
            t = k / (rings - 1)
            r = radius * (1 - .78 * t) * rng.uniform(.92, 1.08)
            c = Vector((x + tilt[0] * t * height, y + tilt[1] * t * height, t * height - 1.0))
            ring.append([c + polar(turn + j / sides * math.tau, r * rng.uniform(.9, 1.1), (j % 3) * .5 if k == rings - 1 else 0) for j in range(sides)])
        for k in range(rings - 1):
            for j in range(sides):
                n = (j + 1) % sides
                b.face([ring[k][j], ring[k][n], ring[k + 1][n], ring[k + 1][j]], "tuile_toit_b" if j in (1, 4) else "roche_sombre" if j % 2 else "roche")
        b.face(ring[-1], "tuile_toit_b")

    tooth(0, 0, 20.5, 2.5, (.05, .02))
    tooth(3.0, 1.0, 13.5, 1.8, (.10, .04))
    tooth(-2.6, 1.3, 9.5, 1.6, (-.10, .05))
    for x in (-1.7, 1.7):  # l'échafaudage
        add_limb(b, Vector((x, -3.5, -.6)), Vector((x, -3.1, 9.2)), .15, .13, 5)
    for z in (3.0, 6.0, 8.9):
        add_limb(b, Vector((-2.1, -3.4, z)), Vector((2.1, -3.4, z)), .11, .11, 4)
    sheet(b, [Vector((-1.9, -3.7, 6.2)), Vector((1.9, -3.7, 6.2)), Vector((1.9, -2.2, 6.2)), Vector((-1.9, -2.2, 6.2))], .14, "bois")
    add_limb(b, Vector((1.5, -3.3, 9.0)), Vector((3.9, -4.4, 11.0)), .13, .09, 4)
    rope(b, [Vector((3.8, -4.35, 10.9)), Vector((3.8, -4.35, 5.2))], .04)
    cylinder(b, 3.8, -4.35, 4.3, 5.2, .36, "bois", 7, .46)
    rocks(b, rng, 9, 4.0, 5.2, (.35, .8), ("roche", "tuile_toit_b", "roche_sombre"))
    return b.finish("sign_seam")


def fan():
    """Verger sauvage : un arbre du voyageur, géant, son éventail au-dessus des bois ; 21 m."""
    rng, b = random.Random(95), Builder()
    trunk = [Vector((0, 0, -.6)), Vector((.25, 0, 4)), Vector((-.1, .1, 9)), Vector((.1, 0, 13))]
    for p, q, r in zip(trunk, trunk[1:], (.85, .62, .55)):
        add_limb(b, p, q, r, r * .9, 8)
    count = 15
    for k in range(count):
        a = math.radians(14 + 152 * k / (count - 1))
        base = trunk[-1] + Vector((math.cos(a) * .5, 0, math.sin(a) * .35))
        ways = Vector((math.cos(a), rng.uniform(-.05, .05), math.sin(a)))
        stem = 3.0 + rng.uniform(-.2, .2)
        knee = base + ways * stem
        add_limb(b, base, knee, .17, .09, 4)
        # La palme : deux pans repliés qui retombent un peu au bout.
        droop = Vector((math.cos(a) * .5, 0, -.6))
        half, long = .72, 4.7 + rng.uniform(-.4, .4)
        across = Vector((-math.sin(a), 0, math.cos(a))) * half
        mid, end = knee + ways * long * .55 + droop * .2, knee + ways * long + droop
        fold = Vector((0, .28, 0))
        for side, mat in ((1, "feuillu_clair"), (-1, "feuillu")):
            sheet(b, [knee, knee + ways * long * .25 + across * side + fold, mid + across * side * 1.1 + fold], .05, mat)
            sheet(b, [knee, mid + across * side * 1.1 + fold, mid], .05, mat)
            sheet(b, [mid, mid + across * side * 1.1 + fold, end], .05, mat)
    for k in range(5):  # jeunes pousses au pied
        foot = polar(k / 5 * math.tau + .4, 1.5, -.2)
        for j in range(3):
            tip = foot + polar(k * 1.3 + j * 2.1, .8, rng.uniform(1.6, 2.6))
            side = polar(k * 1.3 + j * 2.1 + math.pi / 2, .26)
            sheet(b, [foot, (foot + tip) / 2 + side, tip], .04, "feuillu_clair")
            sheet(b, [foot, tip, (foot + tip) / 2 - side], .04, "feuillu")
    return b.finish("sign_grove")


def burrow():
    """Passage : un tumulus percé d'un trou noir, entre deux hautes dalles qui s'épaulent ; 19 m. L'ouverture est vers -Y."""
    rng, b = random.Random(96), Builder()
    for side, tall in ((-1, 19.5), (1, 17.0)):
        lower = [Vector((side * 3.5, -.9, -1)), Vector((side * 1.9, -1.0, -1)), Vector((side * 1.9, 1.0, -1)), Vector((side * 3.5, .8, -1))]
        upper = [Vector((side * .9, -.5, tall - 1.6)), Vector((side * .12, -.5, tall)), Vector((side * .12, .5, tall - .4)), Vector((side * .9, .5, tall - 2))]
        middle = [p.lerp(q, .5) + Vector((side * .45, 0, 0)) for p, q in zip(lower, upper)]
        for low, high in ((lower, middle), (middle, upper)):
            for j in range(4):
                n = (j + 1) % 4
                b.face([low[j], low[n], high[n], high[j]] if side > 0 else [low[n], low[j], high[j], high[n]], "roche" if j % 2 else "roche_sombre")
        b.face(upper if side > 0 else upper[::-1], "mousse")
    # Le tertre, derrière ; le trou, devant, encadré de trois pierres.
    blob(b, (0, 2.9, .2), (3.6, 3.0, 2.9), rng, "mousse", "herbe", 2, .07, .35)
    prism(b, [Vector((-1.05, -.35, -.4)), Vector((1.05, -.35, -.4)), Vector((.85, -.35, 2.5)), Vector((-.85, -.35, 2.5))], Vector((0, 1.2, 0)), "cendre")
    prism(b, [Vector((-2.0, -.95, 2.45)), Vector((2.0, -.95, 2.5)), Vector((1.8, -.95, 3.3)), Vector((-1.9, -.95, 3.2))], Vector((0, 1.7, 0)), "roche")
    for side in (-1, 1):
        prism(b, [Vector((side * 1.0, -.8, -.5)), Vector((side * 1.75, -.8, -.5)), Vector((side * 1.65, -.8, 2.5)), Vector((side * .9, -.8, 2.5))], Vector((0, 1.3, 0)), "roche_sombre")
    rocks(b, rng, 6, 4.2, 4.9, (.3, .6), ("roche", "mousse"))
    return b.finish("sign_passage")


def mast(b, high, r=.24, lean=(0, 0)):
    """Un tronc écorcé, calé entre des pierres."""
    foot, mid, top = Vector((0, 0, -.8)), Vector((lean[0] * .4, lean[1] * .4, high * .5)), Vector((lean[0], lean[1], high))
    add_limb(b, foot, mid, r * 1.3, r, 7)
    add_limb(b, mid, top, r, r * .6, 6)
    rocks(b, random.Random(4), 6, .55, .75, (.28, .42))
    return top


def boots():
    """Sans-Semelle : un mât où les voyageurs ont pendu leurs bottes, et la plus grande enfilée au bout ; 20 m. Jamais de traverse."""
    b = Builder()
    mast(b, 17.4, .26, (.4, 0))

    def boot(at, s, turn):
        spin = Matrix.Rotation(turn, 3, "Z")
        side = [(-.5, 2.2), (.42, 2.2), (.40, .9), (1.25, .55), (1.35, 0), (-.5, 0)]
        prism(b, [at + spin @ Vector((x * s, -.38 * s, (z - 2.2) * s)) for x, z in side], spin @ Vector((0, .76 * s, 0)), "bois" if s < 1 else "tronc")
        prism(b, [at + spin @ Vector((x * s, -.46 * s, (z - 2.2) * s)) for x, z in ((-.58, 2.3), (.5, 2.3), (.5, 1.9), (-.58, 1.9))], spin @ Vector((0, .92 * s, 0)), "toile_creme")
    boot(Vector((.45, 0, 20.4)), 1.6, 0)
    for z, a, s in ((14.2, 2.4, .62), (11.4, 4.4, .55), (8.6, .9, .58), (6.2, 3.3, .5)):
        end = Vector((.2, 0, z)) + polar(a, 1.5, .25)
        add_limb(b, Vector((.2, 0, z)), end, .09, .06, 4)
        rope(b, [end, end - Vector((0, 0, .5))], .03)
        boot(end - Vector((0, 0, .45)), s, a)
    return b.finish("sign_road")


def crook():
    """Ceux des Racines : trois pousses géantes de fougère, encore enroulées, sorties de la même souche ; 19 m."""
    rng, b = random.Random(97), Builder()
    for turn, high, curl, thick in ((0, 15.4, 2.3, .78), (2.25, 11.0, 1.8, .60), (4.2, 7.2, 1.35, .48)):
        out = polar(turn, 1)
        points = [Vector((0, 0, -.6)), out * .5 + Vector((0, 0, high * .25)), out * -.2 + Vector((0, 0, high * .6)), out * .2 + Vector((0, 0, high))]
        for k in range(1, 14):  # la pousse s'enroule
            t = k / 13
            a, r = math.pi - t * math.tau * 1.3, curl * (1 - .76 * t)
            points.append(out * (.2 + curl + math.cos(a) * r) + Vector((0, 0, high + curl * .55 + math.sin(a) * r)))
        for i, (p, q) in enumerate(zip(points, points[1:])):
            r0, r1 = (thick * (1 - j / (len(points) - 1)) ** .7 + .1 for j in (i, i + 1))
            add_limb(b, p, q, r0, r1, 7)
            # De petites frondes tout du long : c'est une plante, pas un bâton.
            if i:
                for side in (-1, 1):
                    across = polar(turn + math.pi / 2, side)
                    tip = p + across * (.7 + r0) + (p - q).normalized() * -.5
                    sheet(b, [p, p + across * .5 + Vector((0, 0, .3)), tip], .05, "feuillu_clair")
    for k in range(7):
        a = k / 7 * math.tau
        add_limb(b, polar(a, .3, 1.2), polar(a, 2.2, -.5), .42, .1, 5)
    return b.finish("sign_roots")


def fish():
    """La Dormeuse : un mât de barque, et une carcasse de grand poisson en osier qui dort dessus ; 20 m."""
    b = Builder()
    mast(b, 17.6, .25, (.3, 0))
    belly = lambda t: .16 + 1.25 * math.sin(min(1, t * 1.15) * math.pi) ** .8
    spine = lambda t: Vector((-4.2 + t * 7.6, 0, 18.3 + math.sin(t * math.pi) * .7))
    ring = lambda t: [spine(t) + Vector((0, math.cos(k / 8 * math.tau) * belly(t) * .55, math.sin(k / 8 * math.tau) * belly(t))) for k in range(8)]
    steps = [i / 10 for i in range(11)]
    for s in steps:
        pts = ring(s)
        rope(b, pts + [pts[0]], .075)
    for s, t in zip(steps, steps[1:]):
        for p, q in zip(ring(s), ring(t)):
            add_limb(b, p, q, .06, .06, 4)
    tail = spine(1)
    for up in (1, -1):
        sheet(b, [tail, tail + Vector((1.9, 0, 1.6 * up)), tail + Vector((1.2, 0, .15 * up))], .09, "toile_creme")
    sheet(b, [spine(.35) + Vector((0, 0, 1.3)), spine(.62) + Vector((.3, 0, 2.3)), spine(.7) + Vector((0, 0, 1.0))], .09, "toile_creme")
    eye = spine(.16)  # l'œil fermé
    rope(b, [eye + Vector((-.3, -.62, .15)), eye + Vector((0, -.70, -.05)), eye + Vector((.3, -.74, .15))], .07)
    return b.finish("sign_lake")


def monolith():
    """Le Vieux Têtu : une seule dalle, trop haute, qui refuse de tomber ; 19 m."""
    rng, b = random.Random(98), Builder()
    levels = ((-1.2, 1.5, .95), (4, 1.75, 1.0), (9, 1.55, .85), (14, 1.25, .75), (18.2, .8, .5))
    rows = []
    for k, (z, w, d) in enumerate(levels):
        c = Vector((1.15 * (z / 9) ** 1.5 if z > 0 else 0, 0, z))
        rows.append([c + Vector((sx * w * rng.uniform(.93, 1.07), sy * d * rng.uniform(.92, 1.08), (.8 if k == 4 and sx > 0 else 0))) for sx, sy in ((-1, -.55), (-.1, -1), (1, -.6), (.9, .7), (-.2, 1), (-1, .5))])
    for low, high in zip(rows, rows[1:]):
        for j in range(6):
            n = (j + 1) % 6
            b.face([low[j], low[n], high[n], high[j]], ("roche", "roche_sombre", "roche")[j % 3])
    b.face(rows[-1], "mousse")
    rocks(b, rng, 7, 2.0, 2.7, (.35, .7))
    return b.finish("sign_stone")


def whirl():
    """La Siffleuse : un mât, et deux roues de toiles qui prennent le vent ; 21 m."""
    b = Builder()
    mast(b, 20.5, .25)

    def wheel(z, r, blades, turn):
        center = Vector((0, -.55, z))
        add_limb(b, center + Vector((0, .7, 0)), center - Vector((0, .25, 0)), .22, .16, 6)
        for k in range(blades):
            a = turn + k / blades * math.tau
            out, side = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
            add_limb(b, center, center + out * r, .07, .05, 4)
            sheet(b, [center + out * r * .25, center + out * r * .96, center + out * r * .80 + side * r * .42 - Vector((0, .25, 0))], .06, "toile_creme" if k % 2 else "volet")
    wheel(17.6, 3.1, 8, .2)
    wheel(11.8, 1.7, 6, .5)
    return b.finish("sign_wind")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = argv[0] if argv else os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Models", "Generated", "wayside")
    os.makedirs(out, exist_ok=True)
    for build in (claw, watch, gable, seam, fan, burrow, boots, crook, fish, monolith, whirl):
        clear_scene()
        obj = build()
        name = obj.name.split(".")[0]
        print("SIGNE", name, len(obj.data.polygons), [round(v, 1) for v in obj.dimensions])
        export(obj, os.path.join(out, name + ".glb"))
        if len(argv) > 1:
            shoot(obj, os.path.join(argv[1], name + ".png"))


if __name__ == "__main__":
    main()
