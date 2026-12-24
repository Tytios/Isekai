"""La route et ce qu'on y croise : carriole des marchands, écurie, repaire des bandits (notes de conception §5.4).

Le repaire se monte par modules : entrée, salles et boyaux s'emboîtent par des ouvertures de même largeur
(3 m), au milieu du bord -Y (d'où l'on vient) et du bord +Y (où l'on va). Le jeu les enfile dans un ordre
tiré au sort. Les parois ne sont visibles que de l'intérieur : la caméra passe au travers de celles qui la
gêneraient.

Usage : blender -b -P generer_route.py -- [dossier des rendus ou -] [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_taverne as taverne  # noqa: E402
from generer_decor import Builder, add_rock, box, cylinder, prism  # noqa: E402
from mathutils import Matrix, Vector, noise  # noqa: E402

GENERATED = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated")
rod, barrel = taverne.rod, taverne.barrel
decor.PALETTE.update({
    "paroi": ((0.105, 0.100, 0.112), 1.0), "paroi_sombre": ((0.072, 0.070, 0.084), 1.0), "sol_grotte": ((0.092, 0.076, 0.062), 1.0), "sol_grotte_b": ((0.074, 0.062, 0.054), 1.0),
    "noir_galerie": ((0.004, 0.004, 0.007), 1.0), "couverture": ((0.150, 0.040, 0.036), 1.0), "couverture_b": ((0.045, 0.062, 0.092), 1.0), "corde": ((0.36, 0.29, 0.18), 1.0), "paille_seche": ((0.30, 0.225, 0.105), 1.0),
    "fourrure": ((0.095, 0.068, 0.050), 1.0),
})


# ───────────────────────────── La carriole ─────────────────────────────

def cart():
    """Carriole bâchée à quatre roues (posées par le jeu, pour qu'elles tournent). L'attelage est du côté +Y."""
    b = Builder()
    rng = random.Random(4)
    for y in (-1.05, .95):
        rod(b, (-.80, y, .42), (.80, y, .42), .045, "metal")
        box(b, -.55, y - .07, .42, .55, y + .07, .60, "colombage")
    for x in (-.42, .42):
        box(b, x - .05, -1.55, .58, x + .05, 1.45, .68, "colombage")
    for k in range(9):  # plancher
        y = -1.55 + k * .30
        box(b, -.66, y + .008, .68, .66, y + .292, .725, "bois")
    for side in (-1, 1):  # ridelles
        for z in (.80, 1.00):
            box(b, min(side * .64, side * .69), -1.52, z, max(side * .64, side * .69), .92, z + .15, "bois")
        for y in (-1.45, -.70, .05, .85):
            box(b, min(side * .69, side * .74), y - .04, .62, max(side * .69, side * .74), y + .04, 1.20, "colombage")
    for z in (.80, 1.00):
        box(b, -.64, -1.55, z, .64, -1.50, z + .15, "bois")
    # Bâche : trois arceaux, une toile qui pend un peu entre eux.
    arches = [(-1.46, 0), (-1.08, .035), (-.70, 0), (-.32, .035), (.06, 0), (.40, .030), (.74, 0)]
    def arc(y, sag, r=0.0, n=12):
        return [Vector((math.cos(a) * (.72 - sag * .4 + r), y, 1.14 + math.sin(a) * (.80 - sag + r))) for a in [math.pi * k / n for k in range(n + 1)]]
    for (y0, s0), (y1, s1) in zip(arches, arches[1:]):
        p, q = arc(y0, s0), arc(y1, s1)
        for i in range(12):
            quad = [p[i], q[i], q[i + 1], p[i + 1]]
            n = Vector((0, 0, 0))
            for v in quad:
                n += Vector((v.x, 0, v.z - 1.14))
            prism(b, quad, -n.normalized() * .022, "toile_creme")
    for y in (-1.47, .75):
        rim = arc(y, 0, .012)
        for u, v in zip(rim, rim[1:]):
            rod(b, u, v, .024, "toile_rouge", sides=6)
    # Banc du cocher (deux places) et marchepied.
    box(b, -.62, .98, 1.02, .62, 1.40, 1.09, "bois")
    box(b, -.60, 1.02, .725, -.52, 1.36, 1.02, "colombage")
    box(b, .52, 1.02, .725, .60, 1.36, 1.02, "colombage")
    box(b, -.62, .93, 1.09, .62, .98, 1.46, "bois")
    box(b, -.50, 1.02, 1.09, .50, 1.36, 1.135, "couverture_b")
    box(b, -.55, 1.45, .62, .55, 1.72, .67, "bois")
    # Brancards.
    for side in (-1, 1):
        rod(b, (side * .44, 1.40, .66), (side * .46, 2.35, .92), .038, "tronc")
        rod(b, (side * .46, 2.35, .92), (side * .44, 3.75, 1.02), .036, "tronc", r1=.028)
    rod(b, (-.46, 1.95, .80), (.46, 1.95, .80), .030, "tronc")
    # Le chargement qui dépasse, et la lanterne.
    for x, y, s in ((-.34, -1.10, .40), (.30, -1.16, .34), (-.30, -.52, .36)):
        box(b, x - s * .6, y - s * .6, .73, x + s * .6, y + s * .6, .73 + s, "bois")
        box(b, x - s * .64, y - s * .64, .73 + s * .42, x + s * .64, y + s * .64, .73 + s * .56, "colombage")
    barrel(b, .32, -.52, .73, .22, .56)
    for x, y in ((-.28, .10), (.10, .20), (.34, .02)):
        add_rock(b, Vector((x, y, .95)), .24, rng, "toile_creme", .95)
    rod(b, (.66, .95, 1.46), (.66, 1.06, 1.88), .018, "metal")
    decor.lantern(b, .66, 1.10, 1.62, .42)
    # Roue de secours, pendue derrière.
    spokes(b, Vector((0, -1.60, 1.10)), .27, Matrix.Identity(3))
    return b.finish("cart")


def spokes(b, center, r, turn):
    """Roue cerclée de fer, dans le plan XZ."""
    n = 16
    at = lambda a, d, y: center + turn @ Vector((math.cos(a) * d, y, math.sin(a) * d))
    for k in range(n):
        a0, a1 = k / n * math.tau, (k + 1) / n * math.tau
        for inner, outer, y, mat in ((.80, .94, .035, "bois"), (.94, 1.0, .040, "metal")):
            quad = [at(a0, r * inner, -y), at(a1, r * inner, -y), at(a1, r * outer, -y), at(a0, r * outer, -y)]
            prism(b, quad, turn @ Vector((0, 2 * y, 0)), mat)
    for k in range(8):
        a = k / 8 * math.tau + .2
        rod(b, at(a, r * .12, 0), at(a, r * .84, 0), r * .052, "bois", sides=6)
    rod(b, center + turn @ Vector((0, -.075, 0)), center + turn @ Vector((0, .075, 0)), r * .17, "colombage", sides=10)
    rod(b, center + turn @ Vector((0, -.095, 0)), center + turn @ Vector((0, .095, 0)), r * .07, "metal", sides=8)


def cart_wheel():
    """Une roue, axe selon X (elle tourne autour de lui)."""
    b = Builder()
    spokes(b, Vector((0, 0, 0)), .42, Matrix.Rotation(math.pi / 2, 3, "Z"))
    return b.finish("cart_wheel")


# ───────────────────────────── L'écurie ─────────────────────────────

def stable():
    """Appentis à deux stalles, foin, abreuvoir (façade vers +Y, une unité de large comme les maisons)."""
    b = Builder()
    rng = random.Random(12)
    for x in (-.52, 0, .52):
        box(b, x - .025, .24, 0, x + .025, .29, .50, "colombage")
        box(b, x - .025, -.32, 0, x + .025, -.27, .62, "colombage")
    box(b, -.54, .235, .49, .54, .295, .535, "colombage")
    box(b, -.54, -.325, .61, .54, -.265, .655, "colombage")
    for k in range(8):
        box(b, -.52 + k * .13 + .003, -.345, .02, -.52 + (k + 1) * .13 - .003, -.325, .61, "bois")
    for x in (-.545, .525):
        for k in range(4):
            box(b, x, -.32 + k * .145 + .003, .02, x + .02, -.32 + (k + 1) * .145 - .003, .40, "bois")
    box(b, -.012, -.30, .02, .012, .22, .26, "bois")
    decor.shingles(b, [Vector((-.62, .38, .50)), Vector((.62, .38, .50)), Vector((.62, -.40, .70)), Vector((-.62, -.40, .70))], "chaume")
    prism(b, [Vector((-.61, .37, .485)), Vector((.61, .37, .485)), Vector((.61, -.39, .685)), Vector((-.61, -.39, .685))], Vector((0, 0, -.02)), "colombage")
    for x, y, s in ((-.40, -.20, .10), (-.27, -.22, .08), (-.34, -.12, .07), (.36, -.22, .09), (.24, -.18, .07)):
        add_rock(b, Vector((x, y, .04)), s, rng, "paille_seche", .8)
    box(b, -.46, .34, .02, -.10, .46, .13, "bois")
    box(b, -.44, .36, .115, -.12, .44, .125, "eau")
    for x in (-.40, -.16):
        box(b, x - .02, .335, 0, x + .02, .465, .04, "colombage")
    rod(b, (.14, .42, 0), (.14, .42, .20), .014, "tronc")
    rod(b, (.50, .42, 0), (.50, .42, .20), .014, "tronc")
    rod(b, (.10, .42, .19), (.54, .42, .19), .013, "tronc")
    return b.finish("stable")


# ───────────────────────────── Le repaire : dehors ─────────────────────────────

def lair_entrance():
    """Une gueule dans la roche, à moitié barrée de planches, des pieux tournés vers la route."""
    b = Builder()
    rock = bmesh.new()
    bmesh.ops.create_icosphere(rock, subdivisions=3, radius=1.0)
    for v in rock.verts:
        n = noise.noise(v.co * 1.5 + Vector((9.1, 2.7, 4.3))) * .34 + noise.noise(v.co * 4.1) * .10
        co = v.co * (1 + n)
        v.co = Vector((co.x * 1.25, co.y * .72 - .60, max(co.z * .92, -.02)))
        if v.co.y > -.02 and abs(v.co.x) < .55 and v.co.z < .60:
            v.co.y = -.02
    b.merge(rock, lambda f: "mousse" if f.normal.z > .88 and f.calc_center_median().z > .45 else "roche" if (f.index * 7) % 5 else "roche_sombre")
    rock.free()
    mouth = [Vector((x, .012, z)) for x, z in ((-.30, 0), (.27, 0), (.31, .20), (.20, .40), (.02, .47), (-.18, .42), (-.32, .22))]
    prism(b, mouth, Vector((0, -.03, 0)), "noir_galerie")
    for (x0, z0, x1, z1), y in zip(((-.40, .10, .10, .16), (-.38, .33, .02, .26), (-.27, -.01, -.20, .46)), (.030, .034, .050)):
        rod(b, (x0, y, z0), (x1, y, z1), .026, "bois", sides=6)
    rng = random.Random(6)
    for k, x in enumerate((-.78, -.62, -.47, .42, .58, .74, .90)):
        y = .30 + .10 * math.sin(k * 2.1)
        rod(b, (x, y, 0), (x + rng.uniform(-.05, .05), y + .22, .34 + rng.uniform(-.04, .06)), .026, "tronc", r1=.004, sides=6)
    rod(b, (.40, .20, 0), (.40, .20, .62), .016, "tronc")
    prism(b, [Vector((.41, .20, .60)), Vector((.41, .20, .36)), Vector((.53, .20, .41)), Vector((.58, .20, .34)), Vector((.66, .20, .44)), Vector((.62, .20, .58))], Vector((0, .008, 0)), "toile_rouge")
    for x, y, z, s in ((-.60, .10, .05, .16), (-.92, .02, .08, .22), (.70, .06, .05, .15), (1.02, -.04, .08, .22), (.34, .10, .02, .07), (-.36, .14, .02, .08)):
        add_rock(b, Vector((x, y, z)), s, rng, "roche_sombre" if s > .1 else "roche", .8)
    return b.finish("lair_entrance")


# ───────────────────────────── Le repaire : dedans ─────────────────────────────

HALF = 1.5  # demi-largeur des ouvertures


def cave(name, outline, middle, seed, dressing=None, openings=()):
    """Sol à facettes et parois tournées vers l'intérieur, le long d'un ou plusieurs tracés ouverts."""
    b = Builder()
    rng = random.Random(seed)
    floor = [p for line in outline for p in line]
    hub = middle(None)
    cells = []
    if callable(hub):
        cells = hub(b, rng)
    else:
        rings = [[hub.lerp(p, t) for p in floor] for t in (.34, .68, 1)]
        for k, ring in enumerate(rings[:-1]):
            rings[k] = [Vector((p.x + rng.uniform(-.10, .10), p.y + rng.uniform(-.10, .10), rng.uniform(-.035, .035))) for p in ring]
        n = len(floor)
        for i in range(n):
            j = (i + 1) % n
            b.face([hub, rings[0][i], rings[0][j]], "sol_grotte" if (i * 5) % 3 else "sol_grotte_b")
            for low, high in zip(rings, rings[1:]):
                b.face([low[i], high[i], high[j]], "sol_grotte" if (i * 7) % 3 else "sol_grotte_b")
                b.face([low[i], high[j], low[j]], "sol_grotte" if (i * 11) % 4 else "sol_grotte_b")
    for line in outline:
        rows = []
        for h, out in ((-.02, 0), (.95, .16), (1.95, .10), (3.0, -.22), (3.7, -.75)):
            row = []
            for i, p in enumerate(line):
                away = (p - middle(p)).normalized()
                end = i in (0, len(line) - 1)
                j = 0 if h < 0 or end else rng.uniform(-.24, .24)
                q = p + away * (out + j)
                row.append(Vector((q.x, q.y, h + (0 if h < 0 or end else rng.uniform(-.22, .22)))))
            rows.append(row)
        for r, (low, high) in enumerate(zip(rows, rows[1:])):
            for i in range(len(line) - 1):
                mat = "paroi" if (i * 3 + r) % 4 else "paroi_sombre"
                if (i + r) % 2:
                    b.face([low[i], low[i + 1], high[i + 1]], mat)
                    b.face([low[i], high[i + 1], high[i]], mat)
                else:
                    b.face([low[i], low[i + 1], high[i]], mat)
                    b.face([low[i + 1], high[i + 1], high[i]], mat)
        for i, p in enumerate(line):  # éboulis au pied des parois
            if 0 < i < len(line) - 1 and rng.random() < .55:
                away = (p - middle(p)).normalized()
                add_rock(b, p - away * rng.uniform(.02, .25), rng.uniform(.18, .46), rng, "roche_sombre" if i % 2 else "roche", .75)
    if dressing:
        dressing(b, rng)
    obj = b.finish(name)
    # Le sol regarde vers le haut, les parois vers l'intérieur : Blender ne peut pas le deviner.
    slots = [m.name for m in obj.data.materials]
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for f in bm.faces:
        mat = slots[f.material_index]
        c = f.calc_center_median()
        if (mat.startswith("sol_") and f.normal.z < 0) or (mat.startswith("paroi") and f.normal.dot(middle(c) + Vector((0, 0, 1.6)) - c) < 0):
            f.normal_flip()
    bm.to_mesh(obj.data)
    bm.free()
    return obj


def round_room(name, radius, seed, dressing=None, exits=(True, True)):
    """Salle ronde et bosselée, ouverte en bas et (sauf la dernière) en haut."""
    gap = math.asin(HALF / radius)
    south, north = -math.pi / 2, math.pi / 2
    y = radius * math.cos(gap)

    def side(a0, a1, n):
        pts = []
        for k in range(n + 1):
            a = a0 + (a1 - a0) * k / n
            bump = 0 if k in (0, n) else noise.noise(Vector((math.cos(a) * 1.7, math.sin(a) * 1.7, seed))) * .75
            pts.append(Vector((math.cos(a) * (radius + bump), math.sin(a) * (radius + bump), 0)))
        return pts
    n = round(radius * 2.4)
    if exits[1]:
        lines = [side(south + gap, north - gap, n), side(north + gap, south + math.tau - gap, n)]
    else:
        lines = [side(south + gap, south + math.tau - gap, n * 2)]
    print(f"SALLE : {name}, ouvertures à {y:.3f} m du centre")
    return cave(name, lines, lambda p: Vector((0, 0, 0)), seed, dressing)


def corridor(name, bend, seed, length=6.0):
    """Boyau de 3 m de large ; part de l'origine vers +Y et tourne de `bend` degrés."""
    steps = 8
    at, heading, path = Vector((0, 0, 0)), math.pi / 2, [Vector((0, 0, 0))]
    turns = [Vector((0, 1, 0))]
    for k in range(steps):
        heading += math.radians(bend) / steps
        at = at + Vector((math.cos(heading - math.radians(bend) / steps / 2), math.sin(heading - math.radians(bend) / steps / 2), 0)) * (length / steps)
        path.append(at.copy())
        turns.append(Vector((math.cos(heading), math.sin(heading), 0)))
    left = [p + Vector((-t.y, t.x, 0)) * HALF for p, t in zip(path, turns)]
    right = [p - Vector((-t.y, t.x, 0)) * HALF for p, t in zip(path, turns)]

    def floor(b, rng):
        mids = [Vector((p.x, p.y, 0 if k in (0, steps) else rng.uniform(-.03, .03))) for k, p in enumerate(path)]
        for k in range(steps):
            for a, c in ((left, mids), (mids, right)):
                mat = "sol_grotte" if k % 3 else "sol_grotte_b"
                b.face([a[k], c[k], c[k + 1]], mat)
                b.face([a[k], c[k + 1], a[k + 1]], mat)

    def middle(p):
        return floor if p is None else min(path, key=lambda q: (q - Vector((p.x, p.y, 0))).length)
    print(f"BOYAU : {name}, sortie ({path[-1].x:.4f}, {path[-1].y:.4f}), {bend} degrés")
    return cave(name, [left, right], middle, seed)


def stalagmites(b, spots, rng):
    for x, y, h in spots:
        rod(b, (x, y, -.05), (x + rng.uniform(-.12, .12), y + rng.uniform(-.12, .12), h), h * .20, "roche", r1=.03, sides=7)
        rod(b, (x + .3, y + .12, -.05), (x + .34, y + .16, h * .55), h * .13, "roche_sombre", r1=.02, sides=6)


def den_entry():
    """Un puits de lumière, l'échelle de corde par où l'on descend."""
    def dress(b, rng):
        for x in (-.26, .26):
            rod(b, (2.2 + x, 2.55, 0), (2.2 + x, 2.95, 3.9), .035, "tronc", sides=6)
        for k in range(9):
            z = .35 + k * .40
            rod(b, (1.94, 2.55 + z * .102, z), (2.46, 2.55 + z * .102, z), .026, "bois", sides=6)
        stalagmites(b, [(-3.0, 1.9, 1.3), (-2.8, -2.2, .8)], rng)
    return round_room("den_entry", 4.5, 3, dress)


def den_room_a():
    return round_room("den_room_a", 5.5, 7, lambda b, rng: stalagmites(b, [(4.1, 2.6, 1.6), (-4.2, -2.4, 1.1)], rng))


def den_room_b():
    def dress(b, rng):
        # Deux piliers taillés dans la masse, et une mare noire.
        for x, y in ((-2.4, .9), (2.3, -.7)):
            rod(b, (x, y, -.1), (x + .10, y, 1.9), .62, "roche", r1=.40, sides=9)
            rod(b, (x + .10, y, 1.9), (x + .16, y + .05, 3.8), .40, "roche_sombre", r1=.70, sides=9)
        pool = [Vector((-2.6 + math.cos(a) * 1.25 * (1 + .12 * math.sin(3 * a)), -2.9 + math.sin(a) * .85, .045)) for a in [k / 14 * math.tau for k in range(14)]]
        prism(b, pool, Vector((0, 0, -.03)), "eau")
        for k in range(9):
            a = k / 9 * math.tau
            add_rock(b, Vector((-2.6 + math.cos(a) * 1.42, -2.9 + math.sin(a) * 1.02, .02)), .20, rng, "roche_sombre", .6)
    return round_room("den_room_b", 6.2, 13, dress)


def den_lair():
    return round_room("den_lair", 7.0, 21, lambda b, rng: stalagmites(b, [(5.2, 3.0, 1.8), (-5.3, 2.8, 1.5), (5.4, -2.4, 1.0)], rng), (True, False))


def den_bedroll():
    b = Builder()
    box(b, -.42, -.95, 0, .42, .95, .07, "paille_seche")
    box(b, -.38, -.92, .07, .38, .45, .135, "couverture_b")
    box(b, -.39, .22, .10, .39, .40, .165, "fourrure")
    add_rock(b, Vector((0, .70, .13)), .24, random.Random(2), "toile_creme", .45)
    return b.finish("den_bedroll")


def den_chest():
    """Coffre du chef : fermé, cerclé de fer (le butin, on le lit dans la fenêtre)."""
    b = Builder()
    box(b, -.52, -.32, 0, .52, .32, .40, "bois")
    n = 7
    for k in range(n):
        a0, a1 = math.pi * k / n, math.pi * (k + 1) / n
        quad = [Vector((x, math.cos(a) * .33, .41 + math.sin(a) * .26)) for x, a in ((-.53, a0), (.53, a0), (.53, a1), (-.53, a1))]
        prism(b, quad, -Vector((0, math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2))) * .05, "bois")
        for x in (-.36, .36):
            strap = [Vector((x + d, math.cos(a) * .345, .41 + math.sin(a) * .275)) for d, a in ((-.05, a0), (.05, a0), (.05, a1), (-.05, a1))]
            prism(b, strap, -Vector((0, math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2))) * .02, "metal")
    for x in (-.50, .46):  # joues du couvercle
        cheek = [Vector((x, math.cos(math.pi * k / n) * .30, .41 + math.sin(math.pi * k / n) * .23)) for k in range(n + 1)]
        prism(b, cheek, Vector((.04, 0, 0)), "bois")
    for x in (-.36, .36):
        box(b, x - .05, .32, .02, x + .05, .345, .40, "metal")
    box(b, -.54, .325, .37, .54, .35, .43, "metal")
    box(b, -.09, .35, .27, .09, .385, .47, "or")
    return b.finish("den_chest")


def den_throne():
    """Un fauteuil de chef : volé, trop petit, élargi à la hache."""
    b = Builder()
    rng = random.Random(3)
    box(b, -.55, -.40, 0, .55, .45, .14, "roche_sombre")
    box(b, -.42, -.30, .14, .42, .34, .52, "colombage")
    box(b, -.40, -.26, .52, .40, .32, .60, "couverture")
    box(b, -.46, -.42, .14, .46, -.30, 1.55, "bois")
    for x in (-.46, .46):
        box(b, x - .06, -.34, .52, x + .06, .34, .80, "bois")
        rod(b, (x, -.36, 1.45), (x * 1.5, -.36, 2.05), .05, "toile_creme", r1=.008, sides=7)
    for x, z in ((-.25, 1.50), (.05, 1.62), (.30, 1.52)):
        add_rock(b, Vector((x, -.34, z)), .20, rng, "fourrure", .7)
    return b.finish("den_throne")


def hex_cave(name, seed):
    rng = random.Random(seed)
    b = decor.tile(name, "sol_grotte", jitter=.03, rim_material="sol_grotte_b", body_material="paroi_sombre", top_paint=lambda c: "sol_grotte" if noise.noise(c * 1.3 + Vector((seed, 0, 0))) > -.12 else "sol_grotte_b", seed=seed)
    for k in range(3 if seed % 2 else 1):
        a, r = rng.uniform(0, math.tau), rng.uniform(.3, .8)
        add_rock(b, Vector((math.cos(a) * r, math.sin(a) * r, 0)), rng.uniform(.04, .09), rng, "roche_sombre")
    obj = b.finish(name)
    # Le recalcul automatique des normales retournait parfois la dalle entière : on ne voyait plus que son fond.
    outward(obj)
    return obj


def outward(obj):
    """Tourne vers l'extérieur chaque morceau fermé d'un modèle (volume signé positif)."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    left = set(bm.faces)
    while left:
        island, edge = set(), [left.pop()]
        while edge:
            f = edge.pop()
            island.add(f)
            for near in (g for e in f.edges for g in e.link_faces if g in left):
                left.discard(near)
                edge.append(near)
        if sum(f.calc_center_median().dot(f.normal) * f.calc_area() for f in island) < 0:
            bmesh.ops.reverse_faces(bm, faces=list(island))
    bm.to_mesh(obj.data)
    bm.free()


MODELS = {
    "cart": ("village", cart), "cart_wheel": ("village", cart_wheel), "stable": ("village", stable), "lair_entrance": ("village", lair_entrance),
    "den_entry": ("den", den_entry), "den_room_a": ("den", den_room_a), "den_room_b": ("den", den_room_b), "den_lair": ("den", den_lair),
    "den_bend_left": ("den", lambda: corridor("den_bend_left", 38, 5)), "den_bend_right": ("den", lambda: corridor("den_bend_right", -38, 6)), "den_straight": ("den", lambda: corridor("den_straight", 0, 8)),
    "den_bedroll": ("den", den_bedroll), "den_chest": ("den", den_chest), "den_throne": ("den", den_throne),
    "hex_cave_a": ("tiles", lambda: hex_cave("hex_cave_a", 2)), "hex_cave_b": ("tiles", lambda: hex_cave("hex_cave_b", 5)),
}


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    renders, only = args[0] if args and args[0] != "-" else None, args[1:]
    for name, (folder, build) in MODELS.items():
        if only and name not in only:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build()
        obj.name = name
        decor.export(obj, os.path.join(GENERATED, folder, name + ".glb"))
        if renders:
            import atelier
            size = max(obj.dimensions) * 1.25
            atelier.portrait_sheet(None, renders, [(name, None, 0, 35, size, obj.dimensions.z * .45)])


if __name__ == "__main__":
    main()
