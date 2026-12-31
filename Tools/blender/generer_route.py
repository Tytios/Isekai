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
    "sol_dalle": ((0.120, 0.128, 0.150), 1.0), "sol_dalle_b": ((0.094, 0.100, 0.122), 1.0), "paroi_taillee": ((0.128, 0.138, 0.168), 1.0), "paroi_taillee_b": ((0.092, 0.100, 0.128), 1.0), "soie": ((0.46, 0.47, 0.50), 1.0),
    "poisson": ((.50, .57, .66), .3), "poisson_dos": ((.14, .23, .32), .4), "terre_cuite": ((0.215, 0.105, 0.062), 1.0), "terre_cuite_b": ((0.165, 0.080, 0.050), 1.0),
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


def cave(name, outline, middle, seed, dressing=None, openings=(), built=False):
    """
    Sol à facettes et parois tournées vers l'intérieur, le long d'un ou plusieurs tracés ouverts.
    Bâtie (`built`) : des murs droits en grandes assises, un dallage plat, pas d'éboulis.
    """
    ground, ground_b = ("sol_dalle", "sol_dalle_b") if built else ("sol_grotte", "sol_grotte_b")
    face, face_b = ("paroi_taillee", "paroi_taillee_b") if built else ("paroi", "paroi_sombre")
    profile = ((-.02, 0), (.30, .0), (.34, .10), (1.35, .10), (2.45, .10), (2.50, -.04), (2.80, -.04), (4.35, -.62)) if built else ((-.02, 0), (.95, .16), (1.95, .10), (3.0, -.22), (4.35, -.98))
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
            rings[k] = ring if built else [Vector((p.x + rng.uniform(-.10, .10), p.y + rng.uniform(-.10, .10), rng.uniform(-.035, .035))) for p in ring]
        n = len(floor)
        for i in range(n):
            j = (i + 1) % n
            b.face([hub, rings[0][i], rings[0][j]], ground if (i * 5) % 3 else ground_b)
            for low, high in zip(rings, rings[1:]):
                b.face([low[i], high[i], high[j]], ground if (i * 7) % 3 else ground_b)
                b.face([low[i], high[j], low[j]], ground if (i * 11) % 4 else ground_b)
    for line in outline:
        rows = []
        for h, out in profile:
            row = []
            for i, p in enumerate(line):
                away = (p - middle(p)).normalized()
                end = built or i in (0, len(line) - 1)
                j = 0 if h < 0 or end else rng.uniform(-.24, .24)
                q = p + away * (out + j)
                row.append(Vector((q.x, q.y, h + (0 if h < 0 or end else rng.uniform(-.22, .22)))))
            rows.append(row)
        for r, (low, high) in enumerate(zip(rows, rows[1:])):
            for i in range(len(line) - 1):
                mat = face if (i * 3 + r * (2 if built else 1)) % 4 else face_b
                if (i + r) % 2:
                    b.face([low[i], low[i + 1], high[i + 1]], mat)
                    b.face([low[i], high[i + 1], high[i]], mat)
                else:
                    b.face([low[i], low[i + 1], high[i]], mat)
                    b.face([low[i + 1], high[i + 1], high[i]], mat)
        for i, p in enumerate(line):  # éboulis au pied des parois
            if not built and 0 < i < len(line) - 1 and rng.random() < .55:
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


def round_room(name, radius, seed, dressing=None, exits=(True, True), built=False):
    """Salle ronde et bosselée (à huit pans si elle est bâtie), ouverte en bas et (sauf la dernière) en haut."""
    gap = math.asin(HALF / radius)
    south, north = -math.pi / 2, math.pi / 2
    y = radius * math.cos(gap)

    def side(a0, a1, n):
        pts = []
        for k in range(n + 1):
            a = a0 + (a1 - a0) * k / n
            if built:
                # Un octogone dont un pan porte la porte : la distance au mur suit l'angle.
                off = (a - south + math.pi / 8) % (math.pi / 4) - math.pi / 8
                r = y / math.cos(off)
                pts.append(Vector((math.cos(a) * r, math.sin(a) * r, 0)))
                continue
            bump = 0 if k in (0, n) else noise.noise(Vector((math.cos(a) * 1.7, math.sin(a) * 1.7, seed))) * .75
            pts.append(Vector((math.cos(a) * (radius + bump), math.sin(a) * (radius + bump), 0)))
        return pts
    n = round(radius * 2.4) if not built else 22
    if exits[1]:
        lines = [side(south + gap, north - gap, n), side(north + gap, south + math.tau - gap, n)]
    else:
        lines = [side(south + gap, south + math.tau - gap, n * 2)]
    print(f"SALLE : {name}, ouvertures à {y:.3f} m du centre")

    def middle(p):
        return p - Vector((math.copysign(1, p.x), 0, 0)) if p is not None and at_door(p, y) else Vector((0, 0, 0))
    return cave(name, lines, middle, seed, dressing, built=built)


def at_door(p, y):
    """
    Ce point est-il un montant de porte ? Là, la paroi s'écarte tout droit, comme celle du couloir qui s'y raccorde : écartée
    depuis le centre de la salle, elle ne touchait le couloir qu'au sol, et une fente s'ouvrait au-dessus.
    """
    return abs(abs(p.x) - HALF) < 1e-3 and abs(abs(p.y) - y) < 1e-3


def corridor(name, bend, seed, length=6.0, built=False):
    """Boyau de 3 m de large ; part de l'origine vers +Y et tourne de `bend` degrés."""
    steps = 8
    at, heading, path = Vector((0, 0, 0)), math.pi / 2, [Vector((0, 0, 0))]
    turns = [Vector((0, 1, 0))]
    for k in range(steps):
        heading += math.radians(bend) / steps
        at = at + Vector((math.cos(heading - math.radians(bend) / steps / 2), math.sin(heading - math.radians(bend) / steps / 2), 0)) * (length / steps)
        path.append(at.copy())
        turns.append(Vector((math.cos(heading), math.sin(heading), 0)))
    print(f"BOYAU : {name}, sortie ({path[-1].x:.4f}, {path[-1].y:.4f}), {bend} degrés")
    return passage(name, path, turns, seed, built)


def passage(name, path, turns, seed, built):
    """Un boyau de 3 m de large le long de ce tracé."""
    steps = len(path) - 1
    left = [p + Vector((-t.y, t.x, 0)) * HALF for p, t in zip(path, turns)]
    right = [p - Vector((-t.y, t.x, 0)) * HALF for p, t in zip(path, turns)]

    def floor(b, rng):
        mids = [Vector((p.x, p.y, 0 if k in (0, steps) else rng.uniform(-.03, .03))) for k, p in enumerate(path)]
        for k in range(steps):
            for a, c in ((left, mids), (mids, right)):
                mat = ("sol_dalle" if k % 2 else "sol_dalle_b") if built else "sol_grotte" if k % 3 else "sol_grotte_b"
                b.face([a[k], c[k], c[k + 1]], mat)
                b.face([a[k], c[k + 1], a[k + 1]], mat)

    def middle(p):
        return floor if p is None else min(path, key=lambda q: (q - Vector((p.x, p.y, 0))).length)
    return cave(name, [left, right], middle, seed, built=built)


def corner(name, side, seed, built=False, run=9.5, radius=3.0):
    """
    Un coin de la seconde route : `run` mètres tout droit, puis un quart de tour (`side` : -1 à gauche, 1 à droite).
    Mêmes cotes que `CornerRun` et `CornerTurn` dans DenPlan.cs.
    """
    path = [Vector((0, run * k / 11, 0)) for k in range(12)]
    turns = [Vector((0, 1, 0))] * 12
    for k in range(1, 8):
        a = math.pi / 2 * k / 7
        path.append(Vector((side * radius * (1 - math.cos(a)), run + radius * math.sin(a), 0)))
        turns.append(Vector((side * math.sin(a), math.cos(a), 0)))
    return passage(name, path, turns, seed, built)


def fork(name, side, seed, built=False):
    """Boyau droit de 6 m, percé d'un côté (`side` : -1 à gauche, 1 à droite) d'une ouverture de 3 m, de 1,5 à 4,5 m."""
    x, neck = side * HALF, side * (HALF + .5)
    lines = [
        [Vector((-x, y, 0)) for y in (0, .75, 1.5, 2.25, 3, 3.75, 4.5, 5.25, 6)],
        [Vector((x, 0, 0)), Vector((x, .75, 0)), Vector((x, 1.5, 0)), Vector((neck, 1.5, 0))],
        [Vector((neck, 4.5, 0)), Vector((x, 4.5, 0)), Vector((x, 5.25, 0)), Vector((x, 6, 0))],
    ]

    def floor(b, rng):
        ys = [k * .75 for k in range(9)]
        rows = [[Vector((cx, y, 0 if cx or y in (0, 6) else rng.uniform(-.03, .03))) for y in ys] for cx in (-HALF, 0, HALF)]
        for a, c in zip(rows, rows[1:]):
            for k in range(8):
                mat = ("sol_dalle" if k % 2 else "sol_dalle_b") if built else "sol_grotte" if k % 3 else "sol_grotte_b"
                b.face([a[k], c[k], c[k + 1]], mat)
                b.face([a[k], c[k + 1], a[k + 1]], mat)
        for k in range(2, 6):
            b.face([Vector((x, ys[k], 0)), Vector((neck, ys[k], 0)), Vector((neck, ys[k + 1], 0)), Vector((x, ys[k + 1], 0))], "sol_dalle_b" if built else "sol_grotte")

    def middle(p):
        if p is None:
            return floor
        # Aux angles, la roche est en biais ; dans le passage, elle est au-dessus et au-dessous de l'ouverture.
        for y, way in ((1.5, -1), (4.5, 1)):
            if abs(p.y - y) < 1e-4 and abs(p.x - x) < 1e-4:
                return p - Vector((side, way, 0))
        if p.x * side > 1.2 and 1.3 < p.y < 4.7:
            return Vector((p.x, 3, 0))
        return Vector((0, p.y, 0))
    return cave(name, lines, middle, seed, built=built)


def nook(name, seed, built=False):
    """Le recoin où mène un embranchement : une petite salle sans issue, l'ouverture à 2,598 m du centre."""
    if not built:
        return round_room(name, 3.0, seed, lambda b, rng: stalagmites(b, [(2.3, 1.3, .9)], rng), (True, False))
    d = 2.598
    line = [Vector(p) for p in ((HALF, -d, 0), (d, -d, 0), (d, -.9, 0), (d, .9, 0), (d, d, 0), (.9, d, 0), (-.9, d, 0), (-d, d, 0), (-d, .9, 0), (-d, -.9, 0), (-d, -d, 0), (-HALF, -d, 0))]

    def middle(p):
        if p is None:
            return Vector((0, 0, 0))
        if at_door(p, d) and p.y < 0:
            return p - Vector((math.copysign(1, p.x), 0, 0))
        # Une pièce carrée : chaque mur est droit, les angles sont en biais.
        edge = lambda v: math.copysign(1, v) if abs(v) > d - .7 else 0
        ex, ey = edge(p.x), edge(p.y)
        return p - Vector((ex, ey, 0)) if ex or ey else Vector((0, 0, 0))

    def dress(b, rng):
        for px in (-d + .1, d - .1):
            box(b, px - .22, d - .32, 0, px + .22, d + .12, 2.6, "pierre_sombre")
    return cave(name, [line], middle, seed, dress, built=True)


def den_crawl():
    """Une fissure au ras du sol, assez large pour qui rentre le ventre. L'ouverture regarde -Y."""
    b = Builder()
    rng = random.Random(8)
    hole = [Vector((math.cos(a) * .56, -.06, max(.02, .52 + math.sin(a) * .56))) for a in [math.tau * k / 9 for k in range(9)]]
    prism(b, hole, Vector((0, .10, 0)), "noir_galerie")
    for k in range(9):
        a = math.pi * (k - .5) / 7
        add_rock(b, Vector((math.cos(a) * .80, .02, .42 + math.sin(a) * .74)), rng.uniform(.24, .34), rng, "roche" if k % 2 else "roche_sombre", .9)
    for px, r in ((-.95, .30), (1.0, .26), (.62, .15)):
        add_rock(b, Vector((px, -.18, .05)), r, rng, "roche_sombre", .7)
    return b.finish("den_crawl")


def den_embers():
    """Un feu presque mort entre des pierres, et de quoi s'asseoir : quelqu'un était là hier."""
    b = Builder()
    rng = random.Random(12)
    cylinder(b, 0, 0, 0, .05, .46, "cendre", segments=10)
    for k in range(10):
        a = k / 10 * math.tau
        add_rock(b, Vector((math.cos(a) * .54, math.sin(a) * .54, .06)), rng.uniform(.10, .15), rng, "roche" if k % 2 else "roche_sombre", .8)
    for k in range(9):
        a, r = rng.uniform(0, math.tau), rng.uniform(.03, .28)
        add_rock(b, Vector((math.cos(a) * r, math.sin(a) * r, .08)), rng.uniform(.05, .10), rng, "braise" if k % 3 else "tronc", .8)
    for a in (.4, 2.3):
        rod(b, (math.cos(a) * .42, math.sin(a) * .42, .08), (-math.cos(a) * .16, -math.sin(a) * .16, .20), .055, "tronc", r1=.045, sides=6)
    rod(b, (-.75, 1.05, .20), (.80, .95, .20), .20, "tronc", r1=.18, sides=8)
    return b.finish("den_embers")


def stalagmites(b, spots, rng):
    for x, y, h in spots:
        rod(b, (x, y, -.05), (x + rng.uniform(-.12, .12), y + rng.uniform(-.12, .12), h), h * .20, "roche", r1=.03, sides=7)
        rod(b, (x + .3, y + .12, -.05), (x + .34, y + .16, h * .55), h * .13, "roche_sombre", r1=.02, sides=6)


def way_out(name, built=False):
    """
    Les marches qui remontent au jour, dans l'ouverture du bas de l'entrée : origine au centre de la salle, montée vers -Y.
    Parois et porte n'ont qu'une face, tournée vers la salle : la caméra, qui passe derrière, voit au travers.
    """
    b = Builder()
    rng = random.Random(21)
    near, deep, rise, steps = 4.0, .27, .24, 9
    stone = ("pierre", "pierre_sombre") if built else ("roche", "roche_sombre")
    for k in range(steps):
        wide = HALF - .06 + (0 if built else rng.uniform(-.06, .03))
        box(b, -wide, -near - (k + 1) * deep, -.05, wide, -near - k * deep, (k + 1) * rise, stone[k % 2])
    back, top, high = -near - steps * deep, steps * rise, steps * rise + 2.05
    wall = ("paroi_taillee", "paroi_taillee_b") if built else ("paroi", "paroi_sombre")
    door = .78
    # Le mur du fond, percé d'une porte ; les joues de l'escalier.
    for x0, x1, z0, z1 in ((-1.9, -door, 0, high + .5), (door, 1.9, 0, high + .5), (-door, door, high, high + .5)):
        b.face([Vector((x1, back, z0)), Vector((x0, back, z0)), Vector((x0, back, z1)), Vector((x1, back, z1))], wall[0])
    for side in (-1, 1):
        for k in range(3):
            y0, y1 = -near + .1 + (back + near - .1) * k / 3, -near + .1 + (back + near - .1) * (k + 1) / 3
            ring = [Vector((side * HALF, y0, 0)), Vector((side * HALF, y1, 0)), Vector((side * (HALF + .12), y1, high + .4)), Vector((side * (HALF + .12), y0, 3.2 + .45 * k))]
            b.face(ring if side < 0 else ring[::-1], wall[k % 2])
    # Le linteau et les montants, en vrai volume : c'est eux qui disent « porte ».
    post = "porte_pierre" if built else "porte_bois"
    for side in (-1, 1):
        box(b, side * door - .10, back + .01, top, side * door + .10, back + .16, high + .02, post)
    box(b, -door - .28, back + .01, high, door + .28, back + .20, high + .24, post)
    obj = b.finish(name)
    slots = [m.name for m in obj.data.materials]
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    # L'arrière des marches ne se voit que de la caméra, quand elle passe derrière : on l'enlève aussi.
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if slots[f.material_index] in stone and f.calc_center_median().z < top - .001 and f.normal.z < .5 and f.normal.y < .5], context="FACES")
    for f in bm.faces:
        if slots[f.material_index].startswith("paroi") and f.normal.dot(Vector((0, 0, 1.6)) - f.calc_center_median()) < 0:
            f.normal_flip()
    bm.to_mesh(obj.data)
    bm.free()
    return obj


def den_entry():
    """Au bas des marches (`way_out`), quelques stalagmites."""
    def dress(b, rng):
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


# ------------------------------------------------ les salles bâties des donjons

def pilasters(b, radius, count=8):
    """Des piliers engagés dans les angles, avec leur socle et leur chapiteau."""
    for k in range(count):
        a = math.tau * (k + .5) / count
        x, y = math.cos(a) * radius, math.sin(a) * radius
        for z0, z1, w in ((0, .32, .34), (.32, 2.55, .24), (2.55, 2.85, .34)):
            ring = [Vector((x + math.cos(a + math.pi / 4 + i * math.pi / 2) * w, y + math.sin(a + math.pi / 4 + i * math.pi / 2) * w, z0)) for i in range(4)]
            prism(b, ring, Vector((0, 0, z1 - z0)), "pierre" if w > .3 else "pierre_sombre")


def column(b, x, y, broken=None):
    for z0, z1, r in ((0, .28, .66), (.28, broken or 3.0, .44)):
        cylinder(b, x, y, z0, z1, r, "pierre" if r > .5 else "pierre_sombre", segments=8, top_radius=r * .94)
    if not broken:
        cylinder(b, x, y, 3.0, 3.3, .46, "pierre", segments=8, top_radius=.68)


def vault_entry():
    def dress(b, rng):
        pilasters(b, 4.35)
    return round_room("vault_entry", 4.5, 3, dress, built=True)


def vault_room_a():
    return round_room("vault_room_a", 5.5, 7, lambda b, rng: pilasters(b, 5.45), built=True)


def vault_room_b():
    def dress(b, rng):
        pilasters(b, 6.2)
        column(b, -2.4, .9)
        column(b, 2.3, -.7, broken=1.35)
        # Un bassin à sec depuis longtemps.
        for k in range(12):
            a0, a1 = math.tau * k / 12, math.tau * (k + 1) / 12
            rim = [Vector((-2.6 + math.cos(a) * r, -2.9 + math.sin(a) * r, 0)) for a, r in ((a0, 1.0), (a0, 1.32), (a1, 1.32), (a1, 1.0))]
            prism(b, rim, Vector((0, 0, .42)), "pierre" if k % 3 else "pierre_sombre")
    return round_room("vault_room_b", 6.2, 13, dress, built=True)


def vault_lair():
    def dress(b, rng):
        pilasters(b, 7.0)
        for x in (-4.0, 4.0):
            column(b, x, 3.6)
        box(b, -2.0, 4.2, 0, 2.0, 6.3, .05, "pierre_sombre")
    return round_room("vault_lair", 7.0, 21, dress, (True, False), built=True)


def vault_statue():
    """Un garde de pierre, appuyé sur son épée. Le visage est usé ; il manque un bras à personne, pour une fois."""
    b = Builder()
    box(b, -.42, -.42, 0, .42, .42, .42, "pierre_sombre")
    box(b, -.34, -.34, .42, .34, .34, .52, "pierre")
    for x in (-.14, .14):
        rod(b, (x, .02, .50), (x * .9, 0, 1.12), .12, "pierre", r1=.13, sides=6)
    rod(b, (0, 0, 1.05), (0, -.02, 1.72), .24, "pierre", r1=.32, sides=8)
    for x in (-1, 1):
        rod(b, (x * .33, -.02, 1.66), (x * .30, -.22, 1.30), .10, "pierre", r1=.08, sides=6)
        rod(b, (x * .30, -.22, 1.30), (0, -.38, 1.32), .08, "pierre", r1=.07, sides=6)
        add_rock(b, Vector((x * .34, -.02, 1.70)), .17, random.Random(3 + x), "pierre_sombre", .8)
    rod(b, (0, -.02, 1.72), (0, -.02, 1.86), .10, "pierre", sides=6)
    cylinder(b, 0, -.02, 1.84, 2.16, .15, "pierre", segments=7, top_radius=.10)
    # L'épée, pointe en bas : une garde courbe, pas une barre droite.
    prism(b, [Vector((-.055, -.40, .52)), Vector((.055, -.40, .52)), Vector((.065, -.40, 1.20)), Vector((-.065, -.40, 1.20))], Vector((0, .035, 0)), "pierre_sombre")
    rod(b, (0, -.385, 1.20), (-.17, -.385, 1.13), .035, "pierre_sombre", sides=5)
    rod(b, (0, -.385, 1.20), (.17, -.385, 1.13), .035, "pierre_sombre", sides=5)
    rod(b, (0, -.385, 1.18), (0, -.385, 1.42), .035, "pierre_sombre", sides=5)
    return b.finish("vault_statue")


def vault_seat():
    """Un siège de commandant, taillé dans un seul bloc."""
    b = Builder()
    box(b, -.75, -.55, 0, .75, .60, .16, "pierre_sombre")
    box(b, -.52, -.40, .16, .52, .36, .58, "pierre")
    box(b, -.58, -.55, .16, .58, -.38, 1.95, "pierre")
    prism(b, [Vector((-.58, -.55, 1.95)), Vector((.58, -.55, 1.95)), Vector((0, -.55, 2.35))], Vector((0, .17, 0)), "pierre_sombre")
    for x in (-.52, .52):
        box(b, x - .09, -.38, .58, x + .09, .36, .88, "pierre_sombre")
    box(b, -.40, -.34, .58, .40, .32, .64, "couverture_b")
    return b.finish("vault_seat")


def den_cocoon():
    """Des proies emballées, tenues au sol par des fils."""
    b = Builder()
    rng = random.Random(6)
    for x, y, h, r, lean in ((0, 0, 1.45, .34, .10), (.52, .22, .85, .25, -.16), (-.42, .34, .62, .22, .20)):
        previous, n = None, 8
        for t, w in ((0, .55), (.18, .92), (.45, 1.0), (.72, .78), (.92, .38), (1.0, .10)):
            ring = [Vector((x + lean * t + math.cos(i / n * math.tau + t * 1.3) * r * w * rng.uniform(.93, 1.07), y + math.sin(i / n * math.tau + t * 1.3) * r * w * rng.uniform(.93, 1.07), t * h)) for i in range(n)]
            if previous:
                for i in range(n):
                    b.face([previous[i], previous[(i + 1) % n], ring[(i + 1) % n], ring[i]], "soie" if (i + int(t * 10)) % 4 else "toile_creme")
            previous = ring
        b.face(previous, "soie")
    for k in range(9):
        a = k / 9 * math.tau
        rod(b, (math.cos(a) * .18, math.sin(a) * .18, rng.uniform(.6, 1.2)), (math.cos(a) * rng.uniform(.75, 1.0), math.sin(a) * rng.uniform(.75, 1.0), 0), .012, "soie", sides=4)
    return b.finish("den_cocoon")


def dungeon_gate():
    """L'entrée d'un donjon : un porche taillé dans le rocher, des marches qui plongent dans le noir. Ouvert vers -Y."""
    b = Builder()
    rng = random.Random(17)
    for x, y, z, r in ((0, 2.3, .5, 2.3), (-2.3, 1.5, .1, 1.7), (2.4, 1.6, .2, 1.8), (-1.2, 2.6, 1.9, 1.4), (1.5, 2.7, 1.8, 1.3), (-3.3, .5, -.1, .9), (3.4, .6, -.1, .8)):
        add_rock(b, Vector((x, y, z)), r, rng, "roche" if x < 1 else "roche_sombre", .85)
    for side in (-1, 1):
        for k in range(5):
            w = .40 + (.05 if k % 2 else 0)
            box(b, side * 1.45 - w, -.30, k * .56, side * 1.45 + w, .75, k * .56 + .54, "pierre" if (k + side) % 3 else "pierre_sombre")
    # Un arc brisé en cinq claveaux.
    arc = [Vector((math.cos(a) * 1.45, 0, 2.80 + math.sin(a) * 1.10)) for a in [math.pi * i / 6 for i in range(7)]]
    outer = [Vector((math.cos(a) * 2.05, 0, 2.80 + math.sin(a) * 1.70)) for a in [math.pi * i / 6 for i in range(7)]]
    for i in range(6):
        prism(b, [p + Vector((0, -.34, 0)) for p in (arc[i], outer[i], outer[i + 1], arc[i + 1])], Vector((0, 1.05, 0)), "pierre" if i % 2 else "pierre_sombre")
    dark = [Vector((-1.2, .55, -.4)), Vector((1.2, .55, -.4)), Vector((1.4, .55, 2.8))] + [p + Vector((0, .55, 0)) for p in arc[1:-1]] + [Vector((-1.4, .55, 2.8))]
    prism(b, dark, Vector((0, .1, 0)), "noir_galerie")
    for k in range(3):
        box(b, -1.25 - k * .22, -.55 - k * .42, 0, 1.25 + k * .22, -.13 - k * .42, .30 - k * .10, "pierre" if k % 2 else "pierre_sombre")
    for x, y, s in ((-2.4, -1.0, .34), (2.6, -.8, .40), (1.9, -1.7, .26)):
        decor.add_block(b, (x, y, 0), (s * 1.5, s, s), rng)
    return b.finish("dungeon_gate")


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


def den_brazier():
    """Un brasero à trois pieds, froid : du charbon, et une braise qui n'a pas renoncé."""
    b = Builder()
    rng = random.Random(4)
    for k in range(3):
        a = math.tau * k / 3 + .4
        rod(b, (math.cos(a) * .44, math.sin(a) * .44, 0), (math.cos(a) * .20, math.sin(a) * .20, .62), .040, "metal", r1=.034, sides=6)
        rod(b, (math.cos(a) * .20, math.sin(a) * .20, .62), (math.cos(a) * .40, math.sin(a) * .40, .94), .034, "metal", r1=.026, sides=6)
    cylinder(b, 0, 0, .26, .30, .30, "metal", segments=9)
    for (z0, r0), (z1, r1) in zip([(.58, .16), (.66, .32), (.86, .46)], [(.66, .32), (.86, .46), (.93, .50)]):
        cylinder(b, 0, 0, z0, z1, r0, "metal", segments=9, top_radius=r1)
    cylinder(b, 0, 0, .92, .935, .44, "cendre", segments=9)
    for k in range(13):
        a, r = rng.uniform(0, math.tau), math.sqrt(rng.random()) * .34
        add_rock(b, Vector((math.cos(a) * r, math.sin(a) * r, .95 + rng.uniform(0, .07))), rng.uniform(.07, .12), rng, "braise" if k in (3, 8) else "tronc" if k % 3 else "roche_sombre", .8)
    return b.finish("den_brazier")


def den_lantern():
    """La lanterne qui pend au porche : on la décroche en descendant. Origine à l'anneau."""
    b = Builder()
    n = 7
    ring = [Vector((math.cos(math.tau * k / n) * .035, 0, -.035 + math.sin(math.tau * k / n) * .035)) for k in range(n + 1)]
    for p, q in zip(ring, ring[1:]):
        rod(b, p, q, .008, "metal", sides=5)
    cylinder(b, 0, 0, -.13, -.065, .085, "metal", segments=6, top_radius=.02)
    cylinder(b, 0, 0, -.28, -.13, .058, "lueur", segments=6)
    for k in range(6):
        a = math.tau * (k + .5) / 6
        rod(b, (math.cos(a) * .072, math.sin(a) * .072, -.285), (math.cos(a) * .072, math.sin(a) * .072, -.125), .008, "metal", sides=4)
    cylinder(b, 0, 0, -.315, -.28, .088, "metal", segments=6)
    return b.finish("den_lantern")


def den_urns():
    """Trois jarres de la citerne : une debout, une couchée, une fendue."""
    b = Builder()
    rng = random.Random(9)
    profile = [(0, .13), (.12, .25), (.38, .32), (.62, .26), (.74, .13), (.84, .13), (.88, .18)]
    for x, y, s in ((0, 0, 1.0), (.58, .22, .74)):
        for (z0, r0), (z1, r1) in zip(profile, profile[1:]):
            cylinder(b, x, y, z0 * s, z1 * s, r0 * s, "terre_cuite" if z0 not in (.38,) else "terre_cuite_b", segments=9, top_radius=r1 * s)
        cylinder(b, x, y, .86 * s, .885 * s, .13 * s, "noir_galerie", segments=9)
    # La troisième est couchée : son ventre, son col vers l'allée.
    for (z0, r0), (z1, r1) in zip(profile, profile[1:]):
        rod(b, (-.30 - z0 * .8, -.36 - z0 * .25, .26), (-.30 - z1 * .8, -.36 - z1 * .25, .26), max(r0, .01) * .82, "terre_cuite_b", r1=r1 * .82, sides=9)
    for k in range(6):
        add_rock(b, Vector((rng.uniform(-.2, .7), rng.uniform(-.75, -.4), .02)), rng.uniform(.05, .10), rng, "terre_cuite", .35)
    return b.finish("den_urns")


def river_fish():
    """Le poisson qu'on voit sauter, ou finir dans la main : un gardon à grands plans, 1 m de long (le jeu le met à sa taille)."""
    b = Builder()
    rings = [(-.50, .035), (-.40, .10), (-.20, .17), (.05, .165), (.28, .08), (.38, .045)]
    loops = [[Vector((x, math.cos(math.tau * (k + .5) / 6) * r * .52, math.sin(math.tau * (k + .5) / 6) * r)) for k in range(6)] for x, r in rings]
    for low, high in zip(loops, loops[1:]):
        for k in range(6):
            j = (k + 1) % 6
            b.face([low[k], high[k], high[j], low[j]], "poisson_dos" if k in (1,) else "poisson")
    b.face(loops[0], "poisson")
    b.face(list(reversed(loops[-1])), "poisson")
    for s in (-1, 1):
        decor.prism(b, [Vector((.35, -.012, 0)), Vector((.35, -.012, s * .04)), Vector((.52, -.012, s * .17)), Vector((.46, -.012, 0))], Vector((0, .024, 0)), "poisson_dos")
    decor.prism(b, [Vector((-.14, -.012, .14)), Vector((-.04, -.012, .27)), Vector((.16, -.012, .12))], Vector((0, .024, 0)), "poisson_dos")
    return b.finish("river_fish")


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


# ------------------------------------------------ obstacles et sols des combats (1 unité = 1 m, une case = 2 m)

def arena_wall(name, seed, corner=False):
    """Pan de mur taillé, brisé en escalier : plus haut qu'un combattant à un bout, à genou à l'autre."""
    rng, b = random.Random(seed), Builder()

    def side(length, turn, tall):
        rot = Matrix.Rotation(turn, 3, "Z")
        for row in range(7):
            z, x = row * .235, -length / 2 + (.16 if row % 2 else 0)
            while x < length / 2 - .08:
                w = min(rng.uniform(.30, .52), length / 2 - x)
                # La brèche : chaque rangée s'arrête plus tôt que celle du dessous.
                crest = tall * (1 - .72 * ((x + w / 2 + length / 2) / length) ** 1.4) + rng.uniform(-.10, .10)
                if z + .12 < crest:
                    d = rng.uniform(.155, .19)
                    cube = bmesh.new()
                    bmesh.ops.create_cube(cube, size=1.0)
                    mat = rng.choice(("pierre", "pierre", "pierre_sombre"))
                    c = Vector((x + w / 2, 0, z + .115))
                    b.merge(cube, lambda f, mat=mat: mat, lambda co, c=c, w=w, d=d: rot @ (c + Vector((co.x * (w - .015), co.y * d * 2, co.z * .225))))
                    cube.free()
                x += w

    side(1.62, 0, 1.62)
    if corner:
        side(1.0, math.radians(60), .95)
    for _ in range(4):
        a, r = rng.uniform(0, math.tau), rng.uniform(.42, .70)
        decor.add_block(b, (math.cos(a) * r, math.sin(a) * r, 0), (rng.uniform(.16, .30), .17, .14), rng)
    return b.finish(name)


def arena_crates(name, seed):
    """Caisses tombées d'une carriole, un sac éventré contre elles."""
    rng, b = random.Random(seed), Builder()

    def crate(x, y, z, s, turn):
        rot = Matrix.Rotation(math.radians(turn), 3, "Z")
        def slab(x0, y0, z0, x1, y1, z1, mat):
            cube = bmesh.new()
            bmesh.ops.create_cube(cube, size=1.0)
            c, d = Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)), (x1 - x0, y1 - y0, z1 - z0)
            b.merge(cube, lambda f: mat, lambda co: Vector((x, y, z)) + rot @ (c + Vector((co.x * d[0], co.y * d[1], co.z * d[2]))) * s)
            cube.free()
        slab(-.46, -.46, .03, .46, .46, .97, "bois")
        for low in (0, .86):
            for k in (-1, 1):
                slab(-.5, k * .43 - .07, low, .5, k * .43 + .07, low + .14, "colombage")
                slab(k * .43 - .07, -.36, low, k * .43 + .07, .36, low + .14, "colombage")
        for i in (-1, 1):
            for j in (-1, 1):
                slab(i * .43 - .07, j * .43 - .07, .14, i * .43 + .07, j * .43 + .07, .86, "colombage")

    crate(-.30, .12, 0, .74, 8 + rng.uniform(-6, 6))
    crate(.42, .24, 0, .58, -21)
    crate(-.22, .10, .74, .48, 31)
    add_rock(b, Vector((.20, -.42, .14)), .30, rng, "toile_creme", .75)
    return b.finish(name)


def arena_stalagmite(name, seed):
    """Concrétions : une grande lame de pierre et ses petites."""
    rng, b = random.Random(seed), Builder()
    for k in range(5):
        a, r = rng.uniform(0, math.tau), 0 if k == 0 else rng.uniform(.34, .62)
        high, wide = (1.35, .36) if k == 0 else (rng.uniform(.35, .85), rng.uniform(.15, .24))
        base = Vector((math.cos(a) * r, math.sin(a) * r, -.03))
        top = base + Vector((rng.uniform(-.10, .10), rng.uniform(-.10, .10), high))
        rings, n = [], 6
        for t, w in ((0, 1.0), (.22, .74), (.58, .40), (.86, .17)):
            c = base.lerp(top, t)
            rings.append([c + Vector((math.cos(i / n * math.tau + t) * wide * w * rng.uniform(.85, 1.15), math.sin(i / n * math.tau + t) * wide * w * rng.uniform(.85, 1.15), 0)) for i in range(n)])
        for low, up in zip(rings, rings[1:]):
            for i in range(n):
                b.face([low[i], low[(i + 1) % n], up[(i + 1) % n], up[i]], "roche_sombre" if (i + k) % 3 else "roche")
        for i in range(n):
            b.face([rings[-1][i], rings[-1][(i + 1) % n], top], "roche")
    return b.finish(name)


def hex_paved(name, seed):
    """Dallage usé : des plaques irrégulières, quelques-unes affaissées."""
    rng = random.Random(seed)
    tints = {}
    def paint(c):
        key = (round(c.x * 1.7 + seed), round(c.y * 1.7 - seed))
        return tints.setdefault(key, rng.choice(("pierre", "pierre", "pierre_sombre")))
    obj = decor.tile(name, "pierre", jitter=.018, rim_material="pierre_sombre", body_material="roche_sombre", top_paint=paint, seed=seed).finish(name)
    skyward(obj)
    return obj


def hex_dirt(name, seed):
    """Terre battue d'une route : rien n'y pousse, quelques cailloux roulés sur les bords."""
    rng = random.Random(seed)
    b = decor.tile(name, "chemin", jitter=.02, rim_material="terre", body_material="terre", top_paint=lambda c: "chemin" if noise.noise(c * 1.6 + Vector((seed, 0, 0))) > -.22 else "terre", seed=seed)
    for _ in range(5):
        a, r = rng.uniform(0, math.tau), rng.uniform(.35, .85)
        add_rock(b, Vector((math.cos(a) * r, math.sin(a) * r, 0)), rng.uniform(.025, .055), rng)
    obj = b.finish(name)
    skyward(obj)
    return obj


def skyward(obj):
    """Le dessus d'une dalle n'est pas un volume fermé : on tourne ses facettes vers le ciel, une par une."""
    outward(obj)
    for p in obj.data.polygons:
        if p.center.z > -.02 and abs(p.normal.z) > .7 and p.normal.z < 0:
            p.flip()
    obj.data.update()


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
    "den_entry": ("den", den_entry), "den_exit": ("den", lambda: way_out("den_exit")), "vault_exit": ("den", lambda: way_out("vault_exit", True)), "den_room_a": ("den", den_room_a), "den_room_b": ("den", den_room_b), "den_lair": ("den", den_lair),
    "den_bend_left": ("den", lambda: corridor("den_bend_left", 38, 5)), "den_bend_right": ("den", lambda: corridor("den_bend_right", -38, 6)), "den_straight": ("den", lambda: corridor("den_straight", 0, 8)),
    "den_corner_left": ("den", lambda: corner("den_corner_left", -1, 31)), "den_corner_right": ("den", lambda: corner("den_corner_right", 1, 32)),
    "vault_corner_left": ("den", lambda: corner("vault_corner_left", -1, 31, True)), "vault_corner_right": ("den", lambda: corner("vault_corner_right", 1, 32, True)),
    "den_fork_left": ("den", lambda: fork("den_fork_left", -1, 15)), "den_fork_right": ("den", lambda: fork("den_fork_right", 1, 16)), "den_nook": ("den", lambda: nook("den_nook", 17)),
    "vault_fork_left": ("den", lambda: fork("vault_fork_left", -1, 15, True)), "vault_fork_right": ("den", lambda: fork("vault_fork_right", 1, 16, True)), "vault_nook": ("den", lambda: nook("vault_nook", 17, True)),
    "den_brazier": ("den", den_brazier), "den_lantern": ("den", den_lantern), "den_urns": ("den", den_urns), "river_fish": ("gather", river_fish), "den_crawl": ("den", den_crawl), "den_embers": ("den", den_embers),
    "den_bedroll": ("den", den_bedroll), "den_chest": ("den", den_chest), "den_throne": ("den", den_throne),
    "vault_entry": ("den", vault_entry), "vault_room_a": ("den", vault_room_a), "vault_room_b": ("den", vault_room_b), "vault_lair": ("den", vault_lair),
    "vault_bend_left": ("den", lambda: corridor("vault_bend_left", 38, 5, built=True)), "vault_bend_right": ("den", lambda: corridor("vault_bend_right", -38, 6, built=True)), "vault_straight": ("den", lambda: corridor("vault_straight", 0, 8, built=True)),
    "vault_statue": ("den", vault_statue), "vault_seat": ("den", vault_seat), "den_cocoon": ("den", den_cocoon), "dungeon_gate": ("village", dungeon_gate),
    "wall_a": ("arena", lambda: arena_wall("wall_a", 11)), "wall_b": ("arena", lambda: arena_wall("wall_b", 12)), "wall_c": ("arena", lambda: arena_wall("wall_c", 13, True)),
    "crates": ("arena", lambda: arena_crates("crates", 4)), "stalagmite_a": ("arena", lambda: arena_stalagmite("stalagmite_a", 3)), "stalagmite_b": ("arena", lambda: arena_stalagmite("stalagmite_b", 8)),
    "hex_paved_a": ("tiles", lambda: hex_paved("hex_paved_a", 3)), "hex_paved_b": ("tiles", lambda: hex_paved("hex_paved_b", 9)),
    "hex_dirt_a": ("tiles", lambda: hex_dirt("hex_dirt_a", 5)), "hex_dirt_b": ("tiles", lambda: hex_dirt("hex_dirt_b", 6)),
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
