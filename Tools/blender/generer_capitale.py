"""La capitale (notes de conception §11.9) : murailles, porte, château, quartiers et métiers.

Mêmes conventions que `generer_decor.py` : façade vers +Y, Z en haut. Une unité vaut huit mètres dans le jeu
(SCALE) ; un habitant fait donc 0,22 unité. `batir_capitale.py` pose ensuite ces modèles dans la ville.

Usage : blender -b -P generer_capitale.py -- [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
import atelier  # noqa: E402
import generer_decor as decor  # noqa: E402
from generer_decor import Builder, add_rock, box, crystal, cylinder, door, gable_roof, prism, window  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

GENERATED = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated", "capital")

# La ville se reconnaît de loin : pierre claire, toits bleu nuit, touches d'or. Les quartiers modestes gardent la tuile.
decor.PALETTE.update({
    "taille": ((0.300, 0.290, 0.275), 1.0), "taille_claire": ((0.370, 0.355, 0.330), 1.0), "taille_sombre": ((0.170, 0.170, 0.185), 1.0),
    "toit_nuit": ((0.036, 0.058, 0.118), 0.9), "toit_nuit_vif": ((0.052, 0.082, 0.155), 0.9), "toit_nuit_mat": ((0.027, 0.043, 0.090), 0.9),
    "toit_brun": ((0.150, 0.056, 0.040), 1.0), "toit_brun_vif": ((0.185, 0.074, 0.050), 1.0), "toit_brun_mat": ((0.118, 0.044, 0.034), 1.0),
    "enduit_ocre": ((0.340, 0.245, 0.150), 1.0), "enduit_gris": ((0.270, 0.270, 0.265), 1.0), "enduit_rose": ((0.330, 0.215, 0.175), 1.0),
    "brique": ((0.190, 0.082, 0.056), 1.0), "brique_sombre": ((0.130, 0.056, 0.042), 1.0),
    "toile_nuit": ((0.034, 0.062, 0.160), 1.0), "noir": ((0.006, 0.006, 0.010), 1.0), "bronze": ((0.120, 0.135, 0.105), 0.6),
    "suie": ((0.045, 0.043, 0.045), 1.0),
})


# ───────────────────────────── Briques ─────────────────────────────

def graft(b, angle, draw, at=(0.0, 0.0, 0.0)):
    """Dessine dans un repère tourné d'un angle (degrés) et déplacé : une façade se dessine toujours vers +Y."""
    part = Builder()
    draw(part)
    turn = Matrix.Rotation(math.radians(angle), 3, "Z")
    b.merge(part.bm, lambda f: part.materials[f.material_index], lambda co: turn @ co + Vector(at))
    part.bm.free()


def courses(b, quad, tone):
    """Rangs d'ardoises : de longues lames qui se recouvrent, de trois nuances. Bien moins de facettes que des tuiles une à une."""
    rng = random.Random(round(quad[1].x * 1000) + round(quad[3].z * 777))
    along, up = quad[1] - quad[0], quad[3] - quad[0]
    out = along.cross(up).normalized()
    out = out if out.z > 0 else -out
    rows = max(3, round(up.length / .125))
    for r in range(rows):
        u = 0.0
        while u < 1:
            end = min(1.0, u + rng.uniform(.22, .42) / along.length)
            end = 1.0 if 1 - end < .10 / along.length else end
            low, shade = (r - rng.uniform(.05, .16)) / rows if r else -.02, rng.random()
            points = [quad[0] + along * x + up * v + out * h for x, v, h in ((u, low, .020), (end, low, .020), (end, (r + 1) / rows, .003), (u, (r + 1) / rows, .003))]
            prism(b, points, -out * .012, tone + ("_vif" if shade > .74 else "_mat" if shade < .25 else ""))
            u = end


def roof(b, x0, x1, half, z, rise, tone, gable, overhang=.06):
    """Toit à deux pans, faîtage selon X, en rangs d'ardoises."""
    gable_roof(b, x0, x1, half, z, rise, tone, overhang=overhang, thick=.04, gable_mat=gable)
    slope = rise / half
    for side in (-1, 1):
        y, low = side * (half + overhang), z - overhang * slope
        courses(b, [Vector((x0 - overhang, y, low)), Vector((x1 + overhang, y, low)), Vector((x1 + overhang, 0, z + rise)), Vector((x0 - overhang, 0, z + rise))], tone)
    box(b, x0 - overhang, -.028, z + rise - .022, x1 + overhang, .028, z + rise + .022, tone + "_mat")


def spire(b, x, y, z, radius, height, tone="toit_nuit", segments=8, finial=True):
    """Flèche à deux pentes, coiffée d'une boule d'or et d'un fanion (jamais de croix)."""
    cylinder(b, x, y, z, z + height * .16, radius * 1.16, tone + "_mat", segments=segments, top_radius=radius * .82)
    cylinder(b, x, y, z + height * .16, z + height, radius * .82, tone, segments=segments, top_radius=.004)
    if finial:
        cylinder(b, x, y, z + height * .96, z + height * 1.03, .020, "or", segments=6)
        box(b, x - .006, y - .006, z + height, x + .006, y + .006, z + height + .24, "metal")
        prism(b, [Vector((x + .006, y - .004, z + height + .13)), Vector((x + .21, y - .004, z + height + .15)), Vector((x + .15, y - .004, z + height + .185)), Vector((x + .21, y - .004, z + height + .22)), Vector((x + .006, y - .004, z + height + .235))], Vector((0, .008, 0)), "toile_nuit")


def ashlar(b, x0, x1, z0, z1, y, rng, count, avoid=()):
    """Pierres de taille en légère saillie sur un mur tourné vers +Y."""
    for k in range(count):
        w, h = rng.uniform(.10, .20), rng.uniform(.055, .075)
        x, z = rng.uniform(x0, max(x0, x1 - w)), rng.uniform(z0, max(z0, z1 - h))
        if not any(a < x + w and x < c and s < z + h and z < t for a, c, s, t in avoid):
            box(b, x, y - .01, z, x + w, y + rng.uniform(.008, .015), z + h, ("taille_claire", "taille_sombre", "taille")[k % 3])


def merlons(b, x0, x1, y0, y1, z, mat="taille", step=.20, height=.13):
    """Créneaux le long de X."""
    count = max(1, round((x1 - x0) / step))
    size = (x1 - x0) / count
    for k in range(count):
        box(b, x0 + size * (k + .20), y0, z, x0 + size * (k + .80), y1, z + height, mat)


def crown(b, x, y, z, radius, count=8, height=.13, mat="taille"):
    """Créneaux en couronne au sommet d'une tour."""
    for k in range(count):
        a = (k + .5) / count * math.tau
        u, v = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        half = radius * math.sin(math.pi / count) * .62
        base = Vector((x, y, z))
        prism(b, [base + u * (radius - .055) - v * half, base + u * (radius + .01) - v * half, base + u * (radius + .01) + v * half, base + u * (radius - .055) + v * half], Vector((0, 0, height)), mat)


def by_slit(x, z, h=.15):
    """Autour d'une meurtrière, aucune pierre en saillie : en travers, elle dessinerait une croix."""
    return (x - .06, x + .06, z - h / 2 - .05, z + h / 2 + .05)


def slit(b, x, y, z, h=.15):
    """Meurtrière."""
    box(b, x - .035, y - .01, z - h / 2 - .02, x + .035, y + .012, z + h / 2 + .02, "taille_claire")
    box(b, x - .014, y, z - h / 2, x + .014, y + .018, z + h / 2, "noir")


def tall_window(b, x, y, z, w=.13, h=.30, lit=False):
    """Haute fenêtre à fronton de pierre."""
    box(b, x - w / 2 - .022, y - .01, z - .02, x + w / 2 + .022, y + .018, z + h + .02, "taille_claire")
    box(b, x - w / 2, y, z, x + w / 2, y + .026, z + h, "lueur" if lit else "vitre")
    prism(b, [Vector((x - w / 2 - .035, y - .01, z + h + .02)), Vector((x + w / 2 + .035, y - .01, z + h + .02)), Vector((x, y - .01, z + h + .10))], Vector((0, .032, 0)), "taille_claire")
    box(b, x - .006, y + .020, z, x + .006, y + .032, z + h, "colombage")
    box(b, x - w / 2 - .04, y - .01, z - .045, x + w / 2 + .04, y + .040, z - .02, "taille_claire")


def crest(b, x, y, z, size=.09):
    """Les armes de la ville : une couronne à trois pointes au-dessus d'un éclat de mana."""
    for dx, h in ((-.62, .55), (0, .85), (.62, .55)):
        prism(b, [Vector((x + (dx - .32) * size, y, z)), Vector((x + (dx + .32) * size, y, z)), Vector((x + dx * size, y, z + h * size))], Vector((0, .010, 0)), "or")
    prism(b, [Vector((x, y, z - .18 * size)), Vector((x + .34 * size, y, z - .62 * size)), Vector((x, y, z - 1.25 * size)), Vector((x - .34 * size, y, z - .62 * size))], Vector((0, .010, 0)), "mana")


def banner(b, x, y, top, w=.16, h=.52):
    """Bannière bleu nuit, bordée d'or, aux armes de la ville."""
    box(b, x - w / 2 - .02, y, top, x + w / 2 + .02, y + .03, top + .02, "colombage")
    prism(b, [Vector((x - w / 2, y + .008, top)), Vector((x + w / 2, y + .008, top)), Vector((x + w / 2, y + .008, top - h * .82)), Vector((x, y + .008, top - h)), Vector((x - w / 2, y + .008, top - h * .82))], Vector((0, .010, 0)), "toile_nuit")
    for s in (-1, 1):
        box(b, x + s * w * .42 - .006, y + .017, top - h * .78, x + s * w * .42 + .006, y + .022, top, "or")
    crest(b, x, y + .018, top - h * .36, w * .42)


def chimney(b, x, y, z0, z1, mat="brique", r=.055):
    box(b, x - r, y - r, z0, x + r, y + r, z1, mat)
    box(b, x - r - .014, y - r - .014, z1 - .045, x + r + .014, y + r + .014, z1 - .010, "taille_sombre")
    cylinder(b, x, y, z1 - .01, z1 + .05, r * .55, "brique_sombre", segments=6)


def beams(b, x0, x1, y0, y1, z0, z1, posts=3):
    """Pans de bois sur les quatre faces : montants, sablières et quelques écharpes."""
    t = .017
    for z in (z0, z1 - .035):
        box(b, x0 - .010, y0 - .010, z, x1 + .010, y1 + .010, z + .035, "colombage")
    for k in range(posts + 1):
        x = x0 + (x1 - x0) * k / posts
        for y in (y0, y1):
            box(b, x - t, y - .012, z0, x + t, y + .012, z1, "colombage")
    for s in (0, 1, 2):
        y = y0 + (y1 - y0) * s / 2
        for x in (x0, x1):
            box(b, x - .012, y - t, z0, x + .012, y + t, z1, "colombage")
    bay = (x1 - x0) / posts
    for y in (y0, y1):
        for x, way in ((x0, 1), (x1, -1)):
            prism(b, [Vector((x + way * .02, y - .008, z0 + .03)), Vector((x + way * .06, y - .008, z0 + .03)), Vector((x + way * bay * .95, y - .008, z1 - .03)), Vector((x + way * (bay * .95 - .04), y - .008, z1 - .03))], Vector((0, .016, 0)), "colombage")


# ───────────────────────────── Maisons ─────────────────────────────

FLOOR = .36


def town_house(name, w, d, floors, tone, plaster, seed, front_gable=True, shop=False, ground="taille", lit=True):
    """Maison de ville : rez-de-chaussée de pierre, étages à pans de bois en encorbellement, pignon ou faîtage sur rue."""
    rng = random.Random(seed)
    b = Builder()
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0, y0, 0, x1, y1, FLOOR, ground)
    box(b, x0 - .015, y0 - .015, 0, x1 + .015, y1 + .015, .07, "taille_sombre")
    door_x = 0 if shop else rng.choice((-1, 1)) * w * .24
    if ground.startswith("taille"):
        ashlar(b, x0, x1, .08, FLOOR - .05, y1, rng, round(w * 9), [(door_x - .16, door_x + .16, 0, FLOOR)])
    for k in range(4):
        graft(b, (90, -90, 180, 90)[k], lambda p, half=(d / 2 if k != 2 else w / 2), face=(w / 2 if k != 2 else d / 2): ashlar(p, -half, half, .08, FLOOR - .05, face, rng, 4) if ground.startswith("taille") else None)
    top = FLOOR
    jut = 0.0
    for floor in range(1, floors):
        jut += .035
        xa, xb, ya, yb = x0 - jut * .4, x1 + jut * .4, y0, y1 + jut
        box(b, xa, ya, top, xb, yb, top + FLOOR * .94, plaster)
        beams(b, xa, xb, ya, yb, top, top + FLOOR * .94, posts=max(2, round(w / .34)))
        count = max(1, round(w / .42))
        for k in range(count):
            x = xa + (xb - xa) * (k + .5) / count
            window(b, x, yb, top + FLOOR * .47, w=.12, h=.17, lit=lit and rng.random() < .55, shutters=rng.random() < .7)
        for side in (90, -90):
            graft(b, side, lambda p, face=xb: window(p, rng.uniform(-.1, .1) * d, face, top + FLOOR * .47, w=.11, h=.15, lit=False, shutters=False))
        graft(b, 180, lambda p, face=-ya: window(p, 0, face, top + FLOOR * .47, w=.12, h=.16, lit=False))
        top += FLOOR * .94
    xa, xb, ya, yb = x0 - jut * .4, x1 + jut * .4, y0, y1 + jut
    if front_gable:
        rise, middle = w * .62, (ya + yb) / 2
        graft(b, 90, lambda p: roof(p, -(yb - ya) / 2, (yb - ya) / 2, (xb - xa) / 2, top, rise, tone, plaster), (0, middle, 0))
        window(b, 0, yb - .002, top + rise * .33, w=.11, h=.15, lit=False, shutters=False)
        chimney(b, x1 * .55, ya + d * .25, top, top + rise * .95)
    else:
        rise = d * .52
        graft(b, 0, lambda p: roof(p, xa, xb, (yb - ya) / 2, top, rise, tone, plaster), (0, (ya + yb) / 2, 0))
        chimney(b, x1 * .7, 0, top, top + rise + .16)
        for k in range(max(1, round(w / .7))):  # lucarnes
            x = (k + .5) / max(1, round(w / .7)) * w - w / 2
            box(b, x - .075, yb - .16, top + .03, x + .075, yb - .02, top + .22, plaster)
            graft(b, 90, lambda p, cx=x: roof(p, -.10, .10, .075, top + .22, .10, tone, plaster, overhang=.025), (x, yb - .10, 0))
            window(b, x, yb - .02, top + .125, w=.08, h=.11, lit=lit, shutters=False)
    if shop:
        door(b, door_x, y1, w=.19, h=.28)
        for s in (-1, 1):  # vitrine et auvent
            x = s * w * .31
            box(b, x - w * .13, y1, .10, x + w * .13, y1 + .022, .27, "colombage")
            box(b, x - w * .13 + .012, y1 + .01, .112, x + w * .13 - .012, y1 + .030, .258, "lueur")
            for k in range(4):
                xa2, xb2 = x - w * .15 + w * .075 * k, x - w * .15 + w * .075 * (k + 1)
                prism(b, [Vector((xa2, y1 + .01, .335)), Vector((xb2, y1 + .01, .335)), Vector((xb2, y1 + .16, .272)), Vector((xa2, y1 + .16, .272))], Vector((0, 0, -.012)), ("toile_nuit", "toile_creme")[k % 2])
        box(b, w * .47, y1 + .02, .40, w * .47 + .012, y1 + .22, .415, "metal")
        box(b, w * .47 - .002, y1 + .09, .30, w * .47 + .014, y1 + .21, .395, "or")
    else:
        door(b, door_x, y1, w=.15, h=.27, mat=rng.choice(("bois", "volet", "toile_rouge")))
        window(b, -door_x, y1, .20, w=.13, h=.15, lit=lit)
        box(b, -door_x - .13, y1 + .005, 0, -door_x + .13, y1 + .085, .075, "bois")
        for k in range(5):
            add_rock(b, Vector((-door_x - .10 + k * .05, y1 + .045, .085)), .026, rng, mat=("fleur_rose", "fleur_jaune", "feuillu", "toile_rouge")[k % 4], squash=1.0)
    return b.finish(name)


def manor():
    """Hôtel particulier des hauts quartiers : pierre claire, tourelle d'angle, balcon et perron."""
    rng = random.Random(41)
    b = Builder()
    w, d, h = 1.55, 1.1, 1.02
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0, y0, 0, x1, y1, h, "taille_claire")
    box(b, x0 - .025, y0 - .025, 0, x1 + .025, y1 + .025, .10, "taille_sombre")
    for z in (.36, .69, h - .03):
        box(b, x0 - .018, y0 - .018, z, x1 + .018, y1 + .018, z + .03, "taille")
    for angle, half, face in ((0, w / 2, y1), (180, w / 2, y1), (90, d / 2, x1), (-90, d / 2, x1)):
        def openings(p):
            ashlar(p, -half, half, .11, .34, face, rng, 7, [(-.18, .18, 0, .4)])
            for k in range(4 if half > .6 else 2):
                x = (k + .5) / (4 if half > .6 else 2) * half * 2 - half
                if angle or abs(x) > .25:
                    tall_window(p, x, face, .14, w=.11, h=.14, lit=angle == 0)
                tall_window(p, x, face, .43, w=.11, h=.17, lit=k % 2 == 0 and angle == 0)
                tall_window(p, x, face, .76, w=.10, h=.14, lit=False)
        graft(b, angle, openings)
    roof(b, x0, x1, d / 2, h, .46, "toit_nuit", "taille_claire", overhang=.05)
    chimney(b, -.35, 0, h, h + .66, "taille")
    chimney(b, .22, 0, h, h + .66, "taille")
    # Perron et balcon sur consoles.
    for k in range(3):
        box(b, -.22 + k * .02, y1, 0, .22 - k * .02, y1 + .17 - k * .05, .025 * (k + 1), "taille")
    door(b, 0, y1, w=.20, h=.30, mat="toile_nuit")
    box(b, -.27, y1, .385, .27, y1 + .15, .41, "taille_claire")
    for k in range(9):
        box(b, -.262 + k * .0645, y1 + .128, .41, -.254 + k * .0645, y1 + .138, .475, "metal")
    box(b, -.27, y1 + .124, .475, .27, y1 + .142, .488, "metal")
    # Tourelle d'angle.
    cylinder(b, x1, y1, 0, 1.22, .19, "taille", segments=8)
    cylinder(b, x1, y1, 1.16, 1.23, .215, "taille_claire", segments=8)
    for z in (.50, .92):
        graft(b, -45, lambda p, z=z: tall_window(p, 0, .17, z, w=.07, h=.16, lit=True), (x1, y1, 0))
    spire(b, x1, y1, 1.23, .21, .56)
    return b.finish("manor")


def worker_house():
    """Logis d'ouvriers, côté forges : brique noircie, toit bas, deux portes."""
    rng = random.Random(52)
    b = Builder()
    w, d, h = 1.35, .92, .60
    box(b, -w / 2, -d / 2, 0, w / 2, d / 2, h, "brique")
    box(b, -w / 2 - .015, -d / 2 - .015, 0, w / 2 + .015, d / 2 + .015, .06, "taille_sombre")
    for k in range(26):
        x, z = rng.uniform(-w / 2, w / 2 - .10), rng.uniform(.08, h - .06)
        box(b, x, d / 2 - .01, z, x + rng.uniform(.05, .10), d / 2 + .008, z + .028, "brique_sombre" if k % 3 else "taille_sombre")
    roof(b, -w / 2, w / 2, d / 2, h, .36, "toit_brun", "brique")
    for s in (-1, 1):
        door(b, s * .20, d / 2, w=.15, h=.27)
        window(b, s * .48, d / 2, .20, lit=s > 0, shutters=False)
        window(b, s * .42, d / 2, .46, w=.11, h=.12, lit=s < 0, shutters=False)
        chimney(b, s * .5, -.05, h, h + .52)
        graft(b, 180, lambda p, s=s: window(p, s * .35, d / 2, .32, shutters=False))
    box(b, -.06, d / 2 + .02, 0, .06, d / 2 + .16, .10, "bois")
    cylinder(b, -.62, d / 2 + .08, 0, .12, .05, "bois", segments=8)
    return b.finish("worker_house")


# ───────────────────────────── Bâtiments publics ─────────────────────────────

def city_inn():
    """La grande auberge : trois niveaux, galerie de bois à l'étage, enseigne à la chope."""
    rng = random.Random(61)
    b = Builder()
    w, d = 1.9, 1.15
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0, y0, 0, x1, y1, .42, "taille")
    box(b, x0 - .02, y0 - .02, 0, x1 + .02, y1 + .02, .08, "taille_sombre")
    ashlar(b, x0, x1, .09, .36, y1, rng, 16, [(-.22, .22, 0, .42), (-.80, -.36, .1, .4), (.36, .80, .1, .4)])
    top = .42
    for _ in range(2):
        box(b, x0 - .02, y0, top, x1 + .02, y1, top + .36, "enduit_ocre")
        beams(b, x0 - .02, x1 + .02, y0, y1, top, top + .36, posts=6)
        for k in range(6):
            x = x0 + w * (k + .5) / 6
            window(b, x, y1, top + .19, w=.13, h=.18, lit=k % 3 != 1, shutters=False)
            graft(b, 180, lambda p, x=x: window(p, x, -y0, top + .19, w=.12, h=.16, shutters=False))
        for side in (90, -90):
            graft(b, side, lambda p: [window(p, x, x1 + .02, top + .19, w=.12, h=.17, lit=True, shutters=False) for x in (-.3, .3)])
        top += .36
    roof(b, x0 - .02, x1 + .02, d / 2, top, .58, "toit_brun", "enduit_ocre", overhang=.09)
    for x in (-.62, -.02, .62):
        box(b, x - .10, y1 - .22, top + .04, x + .10, y1 - .03, top + .25, "enduit_ocre")
        graft(b, 90, lambda p: roof(p, -.13, .13, .10, top + .25, .12, "toit_brun", "enduit_ocre", overhang=.03), (x, y1 - .13, 0))
        window(b, x, y1 - .03, top + .145, w=.10, h=.13, lit=True, shutters=False)
    for x in (-.72, .30, .78):
        chimney(b, x, -.18, top, top + .78, "taille")
    # Galerie de l'étage, sur six poteaux.
    box(b, x0, y1, .42, x1, y1 + .25, .45, "bois")
    for k in range(7):
        x = x0 + .03 + (w - .06) * k / 6
        if abs(x) > .05:
            box(b, x - .016, y1 + .21, 0, x + .016, y1 + .242, .42, "colombage")
        box(b, x - .012, y1 + .215, .45, x + .012, y1 + .239, .60, "colombage")
    for z in (.52, .585):
        box(b, x0, y1 + .220, z, x1, y1 + .236, z + .018, "bois")
    door(b, 0, y1, w=.28, h=.32)
    for x in (-.58, .58):
        window(b, x, y1, .22, w=.22, h=.17, lit=True)
    decor.lantern(b, -.20, y1 + .10, .27, .5)
    decor.lantern(b, .20, y1 + .10, .27, .5)
    for k, x in enumerate((-.86, -.72, .84)):
        cylinder(b, x, y1 + .12, 0, .135, .055, "bois", segments=8)
        cylinder(b, x, y1 + .12, .04, .055, .058, "metal", segments=8)
    return b.finish("city_inn")


def city_guild():
    """Le grand hall de la guilde : halle de pierre à contreforts, porche à colonnes, deux tours et une lanterne de mana."""
    rng = random.Random(71)
    b = Builder()
    w, d, h = 2.7, 1.7, .95
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0, y0, 0, x1, y1, h, "taille_claire")
    box(b, x0 - .03, y0 - .03, 0, x1 + .03, y1 + .03, .12, "taille_sombre")
    box(b, x0 - .025, y0 - .025, h - .05, x1 + .025, y1 + .025, h, "taille")
    for angle in (0, 180):
        def wall(p):
            for k in range(8):
                x = x0 + w * (k + .5) / 8
                if angle or abs(x) > .45:
                    tall_window(p, x, y1, .32, w=.15, h=.40, lit=True)
            for k in range(9):
                x = x0 + w * k / 8
                if angle or abs(x) > .45:
                    prism(p, [Vector((x - .045, y1, 0)), Vector((x - .045, y1 + .12, 0)), Vector((x - .045, y1 + .10, .55)), Vector((x - .045, y1, .82))], Vector((.09, 0, 0)), "taille")
            ashlar(p, x0, x1, .13, .28, y1, rng, 12, [(-.5, .5, 0, 1)] if not angle else [])
        graft(b, angle, wall)
    for side in (90, -90):
        graft(b, side, lambda p: [tall_window(p, x, x1, .32, w=.15, h=.40, lit=True) for x in (-.5, 0, .5)] + [tall_window(p, 0, x1 - .012, 1.08, w=.16, h=.30, lit=True)])
    roof(b, x0, x1, d / 2, h, .95, "toit_nuit", "taille_claire", overhang=.07)
    # Porche : quatre colonnes, un fronton aux armes, un perron.
    for k in range(4):
        box(b, -.56 + k * .03, y1, 0, .56 - k * .03, y1 + .52 - k * .06, .022 * (k + 1), "taille")
    for x in (-.42, -.15, .15, .42):
        cylinder(b, x, y1 + .26, .085, .13, .060, "taille", segments=8)
        cylinder(b, x, y1 + .26, .13, .72, .042, "taille_claire", segments=8, top_radius=.036)
        box(b, x - .058, y1 + .202, .72, x + .058, y1 + .318, .76, "taille")
    box(b, -.52, y1, .76, .52, y1 + .34, .82, "taille_claire")
    graft(b, 90, lambda p: roof(p, -.24, .16, .52, .82, .34, "toit_nuit", "taille_claire", overhang=.04), (0, y1 + .18, 0))
    crest(b, 0, y1 + .345, .94, .11)
    door(b, 0, y1, w=.36, h=.46, mat="toile_nuit")
    for x in (-.29, .29):
        banner(b, x, y1 + .005, .70, w=.13, h=.44)
    # Deux tours carrées aux angles de la façade : une maison d'aventuriers, qui ne doit pas rappeler un lieu de culte.
    for x in (x0 + .06, x1 - .06):
        cx, cy = x, y1 - .10
        box(b, cx - .29, cy - .29, 0, cx + .29, cy + .29, .16, "taille_sombre")
        box(b, cx - .25, cy - .25, .16, cx + .25, cy + .25, 1.62, "taille")
        box(b, cx - .30, cy - .30, 1.62, cx + .30, cy + .30, 1.70, "taille_claire")
        for angle in (0, 90, 180, 270):
            graft(b, angle, lambda p: (merlons(p, -.30, .30, .24, .30, 1.70, step=.15, height=.12), tall_window(p, 0, .25, 1.24, w=.12, h=.20, lit=True)), (cx, cy, 0))
        banner(b, cx, cy + .255, 1.10, w=.20, h=.58)
        cylinder(b, cx, cy, 1.70, 1.84, .16, "toit_nuit", segments=4, top_radius=.02)
    # Au faîtage, la lanterne de mana : ceux qui rentrent tard la voient depuis la porte de la ville.
    top = h + .95
    box(b, -.22, -.22, top - .22, .22, .22, top + .10, "taille")
    box(b, -.26, -.26, top + .08, .26, .26, top + .13, "taille_claire")
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        x, y = math.cos(a) * .27, math.sin(a) * .27
        prism(b, [Vector((x - .025, y - .025, top + .13)), Vector((x + .025, y - .025, top + .13)), Vector((x + .025, y + .025, top + .13)), Vector((x - .025, y + .025, top + .13))], Vector((-x * .35, -y * .35, .34)), "or")
    crystal(b, 0, 0, top + .24, .13, .46)
    return b.finish("city_guild")


def arcane_tower():
    """Tour des arcanes : fût octogonal, étages de verre, couronne de cristaux flottant autour de la flèche."""
    rng = random.Random(81)
    b = Builder()
    cylinder(b, 0, 0, 0, .16, .50, "taille_sombre", segments=8, top_radius=.46)
    cylinder(b, 0, 0, .16, 1.9, .40, "taille", segments=8, top_radius=.33)
    for z, r in ((.62, .43), (1.24, .40), (1.86, .43)):
        cylinder(b, 0, 0, z, z + .05, r, "taille_claire", segments=8)
    for k in range(8):
        a = 22.5 + k * 45
        for z, r in ((.78, .355), (1.42, .325)):
            if (k + round(z)) % 2:
                graft(b, a, lambda p, z=z, r=r: tall_window(p, 0, r, z, w=.09, h=.24, lit=True))
    cylinder(b, 0, 0, 1.91, 2.32, .37, "taille_claire", segments=8, top_radius=.40)
    for k in range(8):
        graft(b, 22.5 + k * 45, lambda p: tall_window(p, 0, .355, 1.99, w=.15, h=.22, lit=True))
    spire(b, 0, 0, 2.32, .44, 1.15)
    for k in range(5):
        a = k / 5 * math.tau
        x, y = math.cos(a) * .56, math.sin(a) * .56
        crystal(b, x, y, 2.26 + .05 * (k % 2), .040, .22)
        box(b, x * .72, y * .72 - .008, 2.255, x * .72 + .012, y * .72 + .008, 2.27, "metal")
    graft(b, 0, lambda p: (door(p, 0, .44, w=.20, h=.34, mat="toile_nuit"), crest(p, 0, .43, .50, .08)))
    for k in range(3):
        box(b, -.20 + k * .02, .40, 0, .20 - k * .02, .70 - k * .06, .028 * (k + 1), "taille")
    return b.finish("arcane_tower")


def barracks():
    """Caserne de la garde : bâtiment bas, tour de guet, râteliers sous l'auvent."""
    rng = random.Random(91)
    b = Builder()
    w, d, h = 1.8, .95, .56
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0, y0, 0, x1, y1, h, "taille")
    box(b, x0 - .02, y0 - .02, 0, x1 + .02, y1 + .02, .08, "taille_sombre")
    ashlar(b, x0, x1, .1, h - .05, y1, rng, 22, [(-.2, .2, 0, .5)])
    roof(b, x0, x1, d / 2, h, .40, "toit_nuit", "taille")
    door(b, 0, y1, w=.22, h=.32)
    for x in (-.65, -.38, .38, .65):
        window(b, x, y1, .32, w=.11, h=.15, lit=x > 0, shutters=False)
    banner(b, -.18, y1, .52, w=.09, h=.28)
    banner(b, .18, y1, .52, w=.09, h=.28)
    box(b, x1 - .20, -.22, 0, x1 + .24, .22, 1.25, "taille")
    box(b, x1 - .24, -.26, 1.20, x1 + .28, .26, 1.27, "taille_claire")
    for angle in (0, 90, 180, 270):
        graft(b, angle, lambda p: (merlons(p, -.26, .26, .20, .26, 1.27, step=.13, height=.10), slit(p, 0, .22, .85)), (x1 + .02, 0, 0))
    # Râtelier de lances et mannequin de paille.
    box(b, x0 + .02, y1 + .10, .20, x0 + .40, y1 + .12, .22, "colombage")
    for k in range(5):
        x = x0 + .05 + k * .08
        box(b, x - .005, y1 + .085, 0, x + .005, y1 + .095, .36, "bois")
        cylinder(b, x, y1 + .09, .36, .42, .012, "metal", segments=5, top_radius=.001)
    for s in (0, .38):
        box(b, x0 + .02 + s - .008, y1 + .10, 0, x0 + .02 + s + .008, y1 + .12, .24, "colombage")
    return b.finish("barracks")


# ───────────────────────────── Quartier des métiers ─────────────────────────────

def great_forge():
    """Grande forge : halle de brique ouverte sur la rue, deux hautes cheminées, foyers rougeoyants."""
    rng = random.Random(101)
    b = Builder()
    w, d, h = 2.1, 1.25, .72
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0, y0, 0, x1, y1 - .42, h, "brique")
    box(b, x0 - .02, y0 - .02, 0, x1 + .02, y1 - .40, .09, "taille_sombre")
    for x in (x0 + .04, x1 - .04):
        box(b, x - .05, y1 - .42, 0, x + .05, y1, h, "brique")
    for x in (-.42, .42):
        box(b, x - .04, y1 - .08, 0, x + .04, y1, h, "taille_sombre")
    box(b, x0, y1 - .10, h - .08, x1, y1 + .01, h, "colombage")
    for k in range(3):  # trois foyers
        x = -.68 + k * .68
        box(b, x - .19, y1 - .43, .05, x + .19, y1 - .38, .46, "taille_sombre")
        box(b, x - .13, y1 - .39, .10, x + .13, y1 - .372, .34, "braise")
        cylinder(b, x + .10, y1 - .16, 0, .075, .05, "tronc", segments=8)
        box(b, x + .03, y1 - .185, .075, x + .17, y1 - .135, .120, "metal")
    for k in range(24):
        x, z = rng.uniform(x0, x1 - .1), rng.uniform(.5, h - .12)
        box(b, x, y1 - .43, z, x + .08, y1 - .412, z + .03, "brique_sombre")
    roof(b, x0, x1, d / 2, h, .44, "toit_brun", "brique")
    # Lanterneau de fumée sur le faîtage, et deux cheminées d'usine.
    box(b, -.42, -.09, h + .38, .42, .09, h + .54, "colombage")
    roof(b, -.42, .42, .10, h + .54, .10, "toit_brun", "colombage", overhang=.04)
    for x, top in ((-.76, 2.0), (.76, 1.78)):
        cylinder(b, x, y0 + .18, 0, .5, .20, "brique_sombre", segments=8)
        cylinder(b, x, y0 + .18, .5, top, .155, "brique", segments=8, top_radius=.105)
        for z in (.9, 1.35):
            cylinder(b, x, y0 + .18, z, z + .03, .150, "metal", segments=8)
        cylinder(b, x, y0 + .18, top - .06, top + .02, .130, "suie", segments=8)
    for k in range(6):
        box(b, .92 + .02 * (k % 2), y1 + .03 + .035 * (k % 3), .03 * (k // 3), 1.02, y1 + .06 + .035 * (k % 3), .03 * (k // 3) + .028, "metal")
    return b.finish("great_forge")


def warehouse():
    """Entrepôt : longue halle de bois sur pierre, porte à deux vantaux, palan sous le pignon."""
    rng = random.Random(111)
    b = Builder()
    w, d, h = 1.3, 1.9, .82
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0, y0, 0, x1, y1, .26, "taille_sombre")
    box(b, x0 + .01, y0 + .01, .26, x1 - .01, y1 - .01, h, "bois")
    for angle, half, face in ((0, w / 2, y1), (180, w / 2, y1), (90, d / 2, x1), (-90, d / 2, x1)):
        def planks(p):
            count = round(half * 2 / .16)
            for k in range(count + 1):
                x = -half + half * 2 * k / count
                box(p, x - .012, face - .012, .26, x + .012, face + .006, h, "colombage")
            box(p, -half, face - .012, h - .05, half, face + .010, h, "colombage")
        graft(b, angle, planks)
    graft(b, 90, lambda p: roof(p, y0, y1, w / 2, h, .48, "toit_brun", "bois", overhang=.08))
    box(b, -.30, y1 - .005, 0, .30, y1 + .020, .56, "colombage")
    for s in (-1, 1):
        box(b, s * .145 - .135, y1, 0, s * .145 + .135, y1 + .032, .53, "bois")
        for z in (.10, .40):
            box(b, s * .145 - .13, y1 + .030, z, s * .145 + .13, y1 + .040, z + .03, "metal")
    box(b, -.12, y1 - .01, .84, .12, y1 + .015, 1.02, "noir")
    box(b, -.025, y1 - .1, 1.10, .025, y1 + .30, 1.14, "colombage")
    box(b, -.004, y1 + .24, .80, .004, y1 + .248, 1.10, "chaume")
    box(b, -.06, y1 + .185, .68, .06, y1 + .305, .80, "chaume")
    for side in (90, -90):
        graft(b, side, lambda p: [window(p, x, x1 - .01, .62, w=.12, h=.10, shutters=False) for x in (-.55, 0, .55)])
    return b.finish("warehouse")


def lumber_yard():
    """Chantier de bois : hangar ouvert, piles de planches et grumes."""
    b = Builder()
    for x in (-.8, -.27, .27, .8):
        for y in (-.42, .30):
            box(b, x - .03, y - .03, 0, x + .03, y + .03, .56, "colombage")
    for y in (-.42, .30):
        box(b, -.85, y - .03, .53, .85, y + .03, .59, "colombage")
    graft(b, 0, lambda p: roof(p, -.85, .85, .40, .59, .26, "toit_brun", "bois"), (0, -.06, 0))
    for stack, (x, y, count) in enumerate(((-.55, -.10, 5), (.0, -.12, 4), (.55, -.10, 6))):
        for k in range(count):
            for lane in range(3):
                box(b, x - .20, y - .24 + lane * .15, .02 + k * .052, x + .20, y - .24 + lane * .15 + .13, .055 + k * .052, "coupe" if (k + lane + stack) % 3 else "bois")
    for k, (y, z) in enumerate(((.56, .06), (.68, .06), (.80, .06), (.62, .165), (.74, .165))):
        log = Builder()
        cylinder(log, 0, 0, -.55, .55, .058, "tronc", segments=7)
        b.merge(log.bm, lambda f: "coupe" if abs(f.normal.z) > .9 else "tronc", lambda co: Vector((co.z - .2, y + co.x, z + co.y)))
        log.bm.free()
    return b.finish("lumber_yard")


# ───────────────────────────── Murailles et château ─────────────────────────────

WALL_LENGTH = 1.45


def city_wall():
    """Un pan de muraille (11,6 m) : contrefort, chemin de ronde et créneaux ; l'extérieur est vers +Y."""
    rng = random.Random(121)
    b = Builder()
    half = WALL_LENGTH / 2 + .01
    prism(b, [Vector((-half, -.20, 0)), Vector((-half, .26, 0)), Vector((-half, .20, .35)), Vector((-half, .18, 1.05)), Vector((-half, -.18, 1.05))], Vector((half * 2, 0, 0)), "taille")
    prism(b, [Vector((-half, .18, 0)), Vector((-half, .30, 0)), Vector((-half, .22, .22)), Vector((-half, .18, .22))], Vector((half * 2, 0, 0)), "taille_sombre")
    box(b, -half, -.24, 1.05, half, .25, 1.12, "taille_claire")
    merlons(b, -half, half, .17, .25, 1.12, step=.22, height=.15)
    box(b, -half, -.24, 1.12, half, -.20, 1.17, "taille")
    for k in range(6):  # consoles sous le chemin de ronde
        x = -half + half * 2 * (k + .5) / 6
        for y0, y1, lip in ((.17, .25, .05), (-.24, -.17, .05)):
            box(b, x - .03, y0, .98, x + .03, y1, 1.05, "taille")
    ashlar(b, -half + .02, half - .02, .40, .95, .185, rng, 16, [by_slit(0, .62)])
    graft(b, 180, lambda p: ashlar(p, -half + .02, half - .02, .06, .95, .188, rng, 18))
    slit(b, 0, .188, .62)
    return b.finish("city_wall")


def city_tower():
    """Tour d'angle de l'enceinte : fût rond, mâchicoulis, toit de guet bleu nuit."""
    rng = random.Random(131)
    b = Builder()
    cylinder(b, 0, 0, 0, .30, .56, "taille_sombre", segments=12, top_radius=.48)
    cylinder(b, 0, 0, .30, 1.40, .47, "taille", segments=12, top_radius=.45)
    cylinder(b, 0, 0, 1.36, 1.50, .46, "taille_claire", segments=12, top_radius=.54)
    crown(b, 0, 0, 1.50, .53, count=12, height=.15)
    cylinder(b, 0, 0, 1.50, 1.86, .30, "taille", segments=8)
    for k in range(4):
        graft(b, 22.5 + k * 90, lambda p: tall_window(p, 0, .27, 1.60, w=.09, h=.13, lit=True))
    spire(b, 0, 0, 1.86, .36, .72)
    for k in range(12):
        a = k * 30 + 15
        if k % 3 == 0:
            graft(b, a, lambda p: slit(p, 0, .448, .85))
        else:
            graft(b, a, lambda p: ashlar(p, -.10, .10, .4, 1.3, .452, rng, 3))
    return b.finish("city_tower")


def gate_tower():
    """Une des deux tours de la porte : carrée, massive, bannière et cristal de guet."""
    rng = random.Random(141)
    b = Builder()
    s = .56
    box(b, -s - .04, -s - .04, 0, s + .04, s + .04, .22, "taille_sombre")
    box(b, -s, -s, .22, s, s, 1.82, "taille")
    box(b, -s - .06, -s - .06, 1.82, s + .06, s + .06, 1.93, "taille_claire")
    box(b, -s - .02, -s - .02, .98, s + .02, s + .02, 1.03, "taille_claire")
    for angle in (0, 90, 180, 270):
        graft(b, angle, lambda p: (merlons(p, -s - .06, s + .06, s - .02, s + .06, 1.93, step=.20, height=.16), ashlar(p, -s + .02, s - .02, .26, 1.75, s, rng, 22, [(-.16, .16, .9, 1.75), by_slit(-.30, .60), by_slit(.30, .60)]), slit(p, -.30, s, .60), slit(p, .30, s, .60)))
    for angle in (0, 180):
        graft(b, angle, lambda p: banner(p, 0, s + .005, 1.74, w=.26, h=.66))
    box(b, -.30, -.30, 1.93, .30, .30, 2.20, "taille")
    for angle in (0, 90, 180, 270):
        graft(b, angle, lambda p: tall_window(p, 0, .30, 1.98, w=.12, h=.13, lit=True))
    spire(b, 0, 0, 2.20, .44, .80, segments=4)
    return b.finish("gate_tower")


def gate_arch():
    """L'arche entre les deux tours : on passe dessous ; herse relevée, armes de la ville."""
    b = Builder()
    half, y0, y1, spring, crown_z, top = .62, -.34, .34, .62, .98, 1.46
    # L'arc : des claveaux posés un à un, puis le mur au-dessus.
    steps = 9
    arc = [(-math.cos(math.pi * k / steps) * half, spring + math.sin(math.pi * k / steps) * (crown_z - spring)) for k in range(steps + 1)]
    for k, ((xa, za), (xb, zb)) in enumerate(zip(arc, arc[1:])):
        prism(b, [Vector((xa, y0, za)), Vector((xb, y0, zb)), Vector((xb, y0, top)), Vector((xa, y0, top))], Vector((0, y1 - y0, 0)), "taille")
        for y, d in ((y1, .02), (y0 - .02, .02)):
            up = .10
            prism(b, [Vector((xa, y, za)), Vector((xb, y, zb)), Vector((xb * 1.05, y, zb + up)), Vector((xa * 1.05, y, za + up))], Vector((0, d, 0)), "taille_claire" if k % 2 else "taille_sombre")
    box(b, -half, y0 - .05, top, half, y1 + .05, top + .08, "taille_claire")
    for s in (-1, 1):
        graft(b, 0 if s > 0 else 180, lambda p: (merlons(p, -half, half, y1 - .03, y1 + .05, top + .08, step=.21, height=.15), crest(p, 0, y1 + .02, 1.27, .14)))
    # Herse relevée : seules ses pointes dépassent.
    for k in range(9):
        x = -.52 + k * .13
        z = spring + math.sqrt(max(0, 1 - (x / half) ** 2)) * (crown_z - spring)
        box(b, x - .014, -.03, z - .16, x + .014, .0, z + .05, "metal")
        cylinder(b, x, -.015, z - .22, z - .16, .003, "metal", segments=4, top_radius=.020)
    for x in (-.40, .40):
        decor.lantern(b, x, y1 + .10, .60, .55)
        box(b, x - .01, y1, .84, x + .01, y1 + .11, .86, "metal")
    return b.finish("gate_arch")


def castle():
    """Le château du roi : enceinte, châtelet fermé, corps de logis, donjon et neuf flèches bleu nuit."""
    rng = random.Random(151)
    b = Builder()
    X, Y0, Y1, H = 2.55, -1.55, 1.55, 1.25  # demi-largeur, arrière, avant
    # Courtines.
    for x0, y0, x1, y1 in ((-X, Y1 - .26, X, Y1), (-X, Y0, X, Y0 + .26), (-X, Y0, -X + .26, Y1), (X - .26, Y0, X, Y1)):
        box(b, x0, y0, 0, x1, y1, H, "taille")
        box(b, x0 - .03, y0 - .03, 0, x1 + .03, y1 + .03, .16, "taille_sombre")
        box(b, x0 - .03, y0 - .03, H - .06, x1 + .03, y1 + .03, H, "taille_claire")
    merlons(b, -X, X, Y1 - .05, Y1 + .03, H, step=.23, height=.15)
    graft(b, 180, lambda p: merlons(p, -X, X, -Y0 - .05, -Y0 + .03, H, step=.23, height=.15))
    for angle in (90, -90):
        graft(b, angle, lambda p: merlons(p, Y0, Y1, X - .05, X + .03, H, step=.23, height=.15))
    ashlar(b, -X, X, .2, H - .1, Y1, rng, 60, [(-.75, .75, 0, H)] + [by_slit(x, .72, .20) for x in (-1.95, -1.35, 1.35, 1.95)])
    for angle, half in ((90, Y1), (-90, Y1)):
        graft(b, angle, lambda p: ashlar(p, -half, half, .2, H - .1, X, rng, 26))
    for x in (-1.95, -1.35, 1.35, 1.95):
        slit(b, x, Y1, .72, .20)
    for x in (-1.65, 1.65):
        banner(b, x, Y1 + .005, 1.12, w=.26, h=.72)
    # Tours d'angle, puis tours du châtelet.
    for x, y, r, h in ((-X, Y1, .40, 1.85), (X, Y1, .40, 1.85), (-X, Y0, .40, 2.05), (X, Y0, .40, 2.05)):
        cylinder(b, x, y, 0, .22, r * 1.14, "taille_sombre", segments=10, top_radius=r)
        cylinder(b, x, y, .22, h, r, "taille", segments=10, top_radius=r * .95)
        cylinder(b, x, y, h - .06, h + .07, r * .98, "taille_claire", segments=10, top_radius=r * 1.14)
        crown(b, x, y, h + .07, r * 1.13, count=10, height=.13)
        spire(b, x, y, h + .07, r * .86, 1.05)
        for k in range(5):
            graft(b, k * 72, lambda p, r=r, h=h: tall_window(p, 0, r * .915, h - .45, w=.09, h=.18, lit=True), (x, y, 0))
    for x in (-.56, .56):
        box(b, x - .30, Y1 - .30, 0, x + .30, Y1 + .28, 1.72, "taille")
        box(b, x - .34, Y1 - .34, 0, x + .34, Y1 + .32, .20, "taille_sombre")
        box(b, x - .34, Y1 - .34, 1.72, x + .34, Y1 + .32, 1.82, "taille_claire")
        graft(b, 0, lambda p: merlons(p, -.34, .34, .26, .32, 1.82, step=.17, height=.13), (x, Y1, 0))
        spire(b, x, Y1 - .01, 1.82, .34, .95, segments=4)
        banner(b, x, Y1 + .285, 1.55, w=.22, h=.62)
        slit(b, x, Y1 + .28, .60, .18)
    # Châtelet : la grande porte est close.
    box(b, -.28, Y1 - .26, 0, .28, Y1 + .10, 1.45, "taille")
    box(b, -.31, Y1 - .26, 1.45, .31, Y1 + .14, 1.53, "taille_claire")
    merlons(b, -.30, .30, Y1 + .07, Y1 + .14, 1.53, step=.20, height=.13)
    box(b, -.25, Y1 + .09, 0, .25, Y1 + .125, .80, "taille_claire")
    for s in (-1, 1):
        box(b, s * .11 - .10, Y1 + .12, 0, s * .11 + .10, Y1 + .15, .74, "bois")
        for z in (.10, .34, .58):
            box(b, s * .11 - .10, Y1 + .148, z, s * .11 + .10, Y1 + .162, z + .045, "metal")
        cylinder(b, s * .035, Y1 + .165, .40, .44, .016, "or", segments=6)
    # L'horloge du roi, la seule du pays. Une aiguille, celle des heures : le jeu la pose et la tourne (clock_hand).
    def disc(radius, y0, y1, mat, z=1.13):
        prism(b, [Vector((math.cos(i / 24 * math.tau) * radius, Y1 + y0, z + math.sin(i / 24 * math.tau) * radius)) for i in range(24)], Vector((0, y1 - y0, 0)), mat)
    disc(.235, .09, .125, "or")
    disc(.210, .10, .132, "toile_nuit")
    for k in range(12):
        a, long = k / 12 * math.tau, .050 if k % 3 == 0 else .028
        along, side = Vector((math.sin(a), 0, math.cos(a))), Vector((math.cos(a), 0, -math.sin(a))) * (.011 if k % 3 == 0 else .007)
        tip = Vector((0, Y1 + .130, 1.13)) + along * .195
        prism(b, [tip - side, tip + side, tip + side - along * long, tip - side - along * long], Vector((0, .008, 0)), "or")
    # Corps de logis : deux ailes et la grande salle.
    for x, w, h in ((-1.35, .62, 1.55), (1.35, .62, 1.55)):
        box(b, x - w, -1.05, 0, x + w, .15, h, "taille_claire")
        graft(b, 0, lambda p, w=w, h=h: roof(p, -w, w, .60, h, .62, "toit_nuit", "taille_claire", overhang=.05), (x, -.45, 0))
        for k in range(4):
            for z in (.95, 1.25):
                tall_window(b, x - w + w * 2 * (k + .5) / 4, .15, z, w=.10, h=.17, lit=(k + round(z * 10)) % 3 != 0)
        for k in (-1, 1):
            chimney(b, x + k * .3, -.45, h + .4, h + .86, "taille", r=.05)
    box(b, -.78, -1.15, 0, .78, .45, 1.95, "taille_claire")
    box(b, -.82, -1.19, 1.90, .82, .49, 1.98, "taille")
    graft(b, 90, lambda p: roof(p, -.80, .80, .78, 1.98, .92, "toit_nuit", "taille_claire", overhang=.06), (0, -.35, 0))
    for x in (-.52, -.26, 0, .26, .52):
        tall_window(b, x, .45, 1.30, w=.13, h=.44, lit=True)
    crest(b, 0, .455, 2.32, .22)
    for x in (-.78, .78):
        cylinder(b, x, .45, 0, 2.35, .17, "taille", segments=8)
        cylinder(b, x, .45, 2.30, 2.40, .17, "taille_claire", segments=8, top_radius=.21)
        spire(b, x, .45, 2.40, .20, .85)
    # Donjon.
    box(b, -.46, -1.40, 0, .46, -.55, 3.35, "taille")
    for z in (2.55, 3.30):
        box(b, -.50, -1.44, z, .50, -.51, z + .07, "taille_claire")
    for angle, face in ((0, .425), (90, .46), (180, .425), (-90, .46)):
        graft(b, angle, lambda p: ([tall_window(p, x, face, 2.74, w=.11, h=.30, lit=True) for x in (-.22, .22)], merlons(p, -.48, .48, face - .02, face + .05, 3.37, step=.19, height=.15)), (0, -.975, 0))
    spire(b, 0, -.975, 3.37, .52, 1.60, segments=4)
    for x in (-.46, .46):
        for y in (-1.40, -.55):
            cylinder(b, x, y, 2.45, 3.55, .10, "taille_claire", segments=6)
            spire(b, x, y, 3.55, .13, .62, finial=False)
    crystal(b, 0, -.975, 4.98, .05, .16)
    return b.finish("castle")


# ───────────────────────────── Places et rues ─────────────────────────────

def fountain():
    """Fontaine de la grand-place : deux vasques, et la fondatrice de la ville, l'épée plantée devant elle."""
    b = Builder()
    cylinder(b, 0, 0, 0, .035, .56, "taille_sombre", segments=12)
    cylinder(b, 0, 0, .035, .13, .47, "taille", segments=12)
    cylinder(b, 0, 0, .12, .145, .50, "taille_claire", segments=12)
    cylinder(b, 0, 0, .146, .150, .42, "eau", segments=12)
    cylinder(b, 0, 0, .13, .30, .12, "taille", segments=8, top_radius=.09)
    cylinder(b, 0, 0, .29, .35, .15, "taille_claire", segments=10, top_radius=.24)
    cylinder(b, 0, 0, .350, .354, .21, "eau", segments=10)
    for k in range(6):  # filets d'eau
        a = k / 6 * math.tau
        u = Vector((math.cos(a), math.sin(a), 0))
        v = Vector((-u.y, u.x, 0)) * .012
        for (ra, za), (rb, zb) in zip(((.235, .345), (.275, .33), (.305, .25)), ((.275, .33), (.305, .25), (.32, .15))):
            pa, pb = u * ra + Vector((0, 0, za)), u * rb + Vector((0, 0, zb))
            prism(b, [pa - v, pa + v, pb + v, pb - v], u * .010, "eau_bord")
    cylinder(b, 0, 0, .35, .50, .085, "taille", segments=8, top_radius=.075)
    cylinder(b, 0, 0, .50, .53, .10, "taille_claire", segments=8)
    # La statue (2,6 m) : longue cape, épaules, tête casquée, mains sur la garde.
    cylinder(b, 0, 0, .53, .70, .075, "bronze", segments=8, top_radius=.050)
    cylinder(b, 0, 0, .70, .80, .046, "bronze", segments=8, top_radius=.062)
    prism(b, [Vector((-.075, -.035, .80)), Vector((.075, -.035, .80)), Vector((.105, -.075, .535)), Vector((-.105, -.075, .535))], Vector((0, .028, 0)), "bronze")
    for s in (-1, 1):
        cylinder(b, s * .064, 0, .765, .815, .030, "bronze", segments=6, top_radius=.018)
        prism(b, [Vector((s * .080, -.012, .785)), Vector((s * .052, -.012, .785)), Vector((s * .004, .060, .700)), Vector((s * .020, .072, .690))], Vector((0, .020, -.022)), "bronze")
    cylinder(b, 0, 0, .80, .825, .022, "bronze", segments=6)
    cylinder(b, 0, 0, .822, .872, .030, "bronze", segments=8, top_radius=.032)
    cylinder(b, 0, 0, .872, .897, .034, "bronze", segments=8, top_radius=.006)
    prism(b, [Vector((-.010, .066, .690)), Vector((.010, .066, .690)), Vector((.009, .066, .560)), Vector((0, .066, .532)), Vector((-.009, .066, .560))], Vector((0, .007, 0)), "metal")
    # Garde en croissant, tournée vers le bas : de loin, l'épée ne doit pas dessiner de croix.
    prism(b, [Vector((-.034, .063, .672)), Vector((-.020, .063, .694)), Vector((.020, .063, .694)), Vector((.034, .063, .672)), Vector((.018, .063, .680)), Vector((-.018, .063, .680))], Vector((0, .013, 0)), "or")
    return b.finish("fountain")


def city_stall():
    """Étal du marché : auvent bleu et crème, caisses de fruits, balance."""
    rng = random.Random(171)
    b = Builder()
    w, d = .46, .30
    for x in (-w / 2, w / 2):
        for y, h in ((-d / 2, .33), (d / 2, .28)):
            box(b, x - .010, y - .010, 0, x + .010, y + .010, h, "colombage")
    for k in range(6):
        xa, xb = -w / 2 - .02 + (w + .04) * k / 6, -w / 2 - .02 + (w + .04) * (k + 1) / 6
        prism(b, [Vector((xa, -d / 2 - .03, .335)), Vector((xb, -d / 2 - .03, .335)), Vector((xb, d / 2 + .07, .272)), Vector((xa, d / 2 + .07, .272))], Vector((0, 0, -.010)), ("toile_nuit", "toile_creme")[k % 2])
    box(b, -w / 2 + .01, -.05, 0, w / 2 - .01, d / 2 - .02, .115, "bois")
    for k in range(4):
        x = -w / 2 + .065 + k * .11
        box(b, x - .045, -.04, .115, x + .045, .10, .135, "colombage")
        for j in range(5):
            add_rock(b, Vector((x + rng.uniform(-.03, .03), rng.uniform(-.02, .08), .142)), .018, rng, mat=("fleur_jaune", "toile_rouge", "feuillu", "coupe")[k], squash=.9)
    box(b, .28, -.05, 0, .37, .04, .085, "bois")
    cylinder(b, -.31, .02, 0, .09, .038, "bois", segments=8)
    return b.finish("city_stall")


def bench():
    b = Builder()
    for x in (-.09, .09):
        box(b, x - .012, -.026, 0, x + .012, .026, .048, "taille")
    box(b, -.12, -.030, .048, .12, .030, .060, "bois")
    return b.finish("bench")


def planter():
    """Bac de pierre fleuri."""
    rng = random.Random(181)
    b = Builder()
    box(b, -.16, -.055, 0, .16, .055, .065, "taille")
    box(b, -.17, -.065, .055, .17, .065, .075, "taille_claire")
    for k in range(16):
        add_rock(b, Vector((rng.uniform(-.14, .14), rng.uniform(-.035, .035), .092 + rng.uniform(0, .02))), rng.uniform(.018, .030), rng, mat=("feuillu", "feuillu_clair", "fleur_rose", "fleur_jaune", "toile_rouge")[k % 5], squash=1.0)
    return b.finish("planter")


def banner_pole():
    """Mât à bannière (5 m), le long de l'avenue."""
    b = Builder()
    cylinder(b, 0, 0, 0, .035, .045, "taille_sombre", segments=6)
    cylinder(b, 0, 0, .035, .64, .012, "colombage", segments=6, top_radius=.009)
    cylinder(b, 0, 0, .64, .665, .016, "or", segments=6, top_radius=.002)
    banner(b, .080, -.012, .60, w=.12, h=.34)
    return b.finish("banner_pole")


def sentry_box():
    """Guérite de la garde."""
    b = Builder()
    box(b, -.085, -.085, 0, .085, -.065, .30, "toile_nuit")
    for s in (-1, 1):
        box(b, s * .075 - .010, -.085, 0, s * .075 + .010, .075, .30, "toile_nuit")
    box(b, -.090, -.090, 0, .090, .080, .018, "bois")
    cylinder(b, 0, -.005, .30, .41, .135, "toit_nuit", segments=4, top_radius=.004)
    return b.finish("sentry_box")


def signpost():
    """Écriteau de bord de route, à l'entrée des mauvais coins : une planche clouée, et un crâne de bête au-dessus."""
    b = Builder()
    for x in (-.115, .115):
        box(b, x - .012, -.012, 0, x + .012, .012, .26, "colombage")
    box(b, -.165, .010, .135, .165, .026, .235, "bois")
    box(b, -.160, .006, .100, .150, .022, .130, "bois")
    cylinder(b, 0, 0, .255, .295, .026, "toile_creme", segments=7, top_radius=.018)
    box(b, -.012, .010, .245, .012, .042, .268, "toile_creme")
    for s in (-1, 1):
        prism(b, [Vector((s * .018, -.004, .285)), Vector((s * .060, -.004, .300)), Vector((s * .072, -.004, .335)), Vector((s * .050, -.004, .312)), Vector((s * .018, -.004, .298))], Vector((0, .010, 0)), "toile_creme")
        box(b, s * .011 - .005, .018, .272, s * .011 + .005, .026, .284, "noir")
    return b.finish("signpost")


# Nom → (dessin, longueur maximale d'une arête, portée de l'ombre de contact) : les grands murs restent à grands plans.
def clock_hand():
    """L'aiguille de l'horloge du château, pointée vers midi, l'axe à l'origine."""
    b = Builder()
    prism(b, [Vector((-.012, 0, -.045)), Vector((.012, 0, -.045)), Vector((.010, 0, .095)), Vector((.028, 0, .100)), Vector((0, 0, .165)), Vector((-.028, 0, .100)), Vector((-.010, 0, .095))], Vector((0, .010, 0)), "or")
    prism(b, [Vector((math.cos(i / 10 * math.tau) * .022, 0, math.sin(i / 10 * math.tau) * .022)) for i in range(10)], Vector((0, .016, 0)), "or")
    return b.finish("clock_hand")


MODELS = {
    "house_slate": (lambda: town_house("house_slate", .92, .92, 3, "toit_nuit", "enduit", 11), .45, .2),
    "house_tile": (lambda: town_house("house_tile", .84, .98, 3, "toit_brun", "enduit_ocre", 12), .45, .2),
    "house_wide": (lambda: town_house("house_wide", 1.24, .90, 2, "toit_brun", "enduit_rose", 13, front_gable=False), .45, .2),
    "house_shop": (lambda: town_house("house_shop", 1.28, .94, 3, "toit_nuit", "enduit_gris", 14, front_gable=False, shop=True), .45, .2),
    "house_narrow": (lambda: town_house("house_narrow", .74, .92, 3, "toit_nuit", "enduit_rose", 15, ground="brique"), .45, .2),
    "worker_house": (worker_house, .45, .2), "manor": (manor, .5, .2), "city_inn": (city_inn, .5, .2), "city_guild": (city_guild, .6, .25),
    "arcane_tower": (arcane_tower, .6, .25), "barracks": (barracks, .5, .2), "great_forge": (great_forge, .5, .25), "warehouse": (warehouse, .5, .2), "lumber_yard": (lumber_yard, .6, .2),
    "city_wall": (city_wall, .75, .3), "city_tower": (city_tower, .7, .3), "gate_tower": (gate_tower, .6, .3), "gate_arch": (gate_arch, .5, .3), "castle": (castle, .8, .3),
    "fountain": (fountain, .4, .15), "city_stall": (city_stall, .4, .1), "bench": (bench, .3, .06), "planter": (planter, .3, .06), "banner_pole": (banner_pole, .4, .08),
    "sentry_box": (sentry_box, .3, .1), "signpost": (signpost, .3, .08), "clock_hand": (clock_hand, .3, .05),
}


def main():
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    os.makedirs(GENERATED, exist_ok=True)
    for name, (build, longest, reach) in MODELS.items():
        if only and name not in only:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build()
        atelier.chisel(obj, bevel=.0045 if longest > .3 else .002, longest=longest, reach=reach, floor=.45)
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.export_scene.gltf(filepath=os.path.join(GENERATED, name + ".glb"), export_format="GLB", use_selection=True, export_yup=True, export_vertex_color="ACTIVE", export_active_vertex_color_when_no_material=True)
        low, high = [Vector(f(v.co[i] for v in obj.data.vertices) for i in range(3)) for f in (min, max)]
        print(f"CAPITALE : {name} ({sum(len(p.vertices) - 2 for p in obj.data.polygons)} triangles) {tuple(round(c, 2) for c in low)} → {tuple(round(c, 2) for c in high)}")


if __name__ == "__main__":
    main()
