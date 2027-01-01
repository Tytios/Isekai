"""Intérieurs des maisons des hameaux (notes de conception §11.1) : une coque en morceaux et ce qui la meuble.

1 unité = 1 m, Z en haut, +Y = le fond (−Z dans Godot), la porte est en −Y. Trois familles :
  - la coque (`croisee_*`, `mine_*`, `ville_*`, `manoir_*`) : sol et quatre murs séparés, tous à leur place autour de l'origine. Le jeu
    cache les murs qui sont entre la caméra et le héros : on regarde la pièce comme une maison de poupée ;
  - au sol : dos au mur en Y = 0, l'objet avance vers −Y (les tables et tapis sont centrés) ;
  - au mur (`wall_*`) : dos en Y = 0, l'objet avance vers −Y, son milieu est à l'origine.

Usage : blender -b -P generer_maison.py -- [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_hall as hall  # noqa: E402  (complète la palette)
import generer_taverne as tavern  # noqa: E402  (complète la palette)
from generer_decor import Builder, box, cylinder, prism  # noqa: E402
from mathutils import Vector  # noqa: E402

FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated", "house")
X, Y, H, T = 3.8, 3.0, 2.7, 0.22
DOOR = 0.55  # demi-largeur du passage
decor.PALETTE.update({
    "chaux": ((0.430, 0.385, 0.310), 1.0), "moellon": ((0.190, 0.180, 0.172), 1.0), "moellon_b": ((0.165, 0.158, 0.156), 1.0), "moellon_c": ((0.215, 0.202, 0.188), 1.0),
    "laine_rouge": ((0.200, 0.040, 0.036), 1.0), "drap": ((0.500, 0.460, 0.380), 1.0), "fiole": ((0.050, 0.300, 0.700), 0.2), "craie": ((0.620, 0.600, 0.540), 1.0),
    "enduit_ville": ((0.300, 0.315, 0.330), 1.0), "tenture": ((0.075, 0.110, 0.190), 1.0), "lambris": ((0.098, 0.060, 0.040), 0.8), "marbre": ((0.400, 0.390, 0.370), 0.5), "marbre_sombre": ((0.085, 0.092, 0.115), 0.5),
    "peau_peinte": ((0.420, 0.260, 0.170), 1.0), "cuir": ((0.120, 0.062, 0.034), 0.8), "lingot": ((0.330, 0.170, 0.080), 0.4), "poudre": ((0.045, 0.045, 0.050), 1.0),
})
STYLES = {
    "croisee": dict(wall="chaux", floors=("plancher", "plancher_b", "plancher_c"), stone=False),
    "mine": dict(wall="moellon", floors=("pierre", "pierre_sombre"), stone=True),
    # La capitale : des murs lambrissés, enduits de gris bleu ; au quartier haut, des tentures et un damier.
    "ville": dict(wall="enduit_ville", floors=("plancher_b", "bois", "plancher_c"), stone=False, panel="lambris"),
    "manoir": dict(wall="tenture", floors=("marbre", "marbre_sombre"), stone=False, panel="colombage", checker=True),
}


# ───────────────────────────── Coque ─────────────────────────────

def floor(style):
    rng = random.Random(5)
    s = STYLES[style]
    b = Builder()
    box(b, -X - T, -Y - T, -0.30, X + T, Y + T, -0.06, "colombage")
    if s["stone"]:
        # Grandes dalles, posées en quinconce.
        rows = 5
        for r in range(rows):
            y0, y1 = -Y + r * 2 * Y / rows, -Y + (r + 1) * 2 * Y / rows
            x = -X
            while x < X - 0.01:
                end = min(X, x + rng.uniform(1.1, 1.9))
                end = X if X - end < 0.7 else end
                box(b, x + 0.02, y0 + 0.02, -0.08, end - 0.02, y1 - 0.02, rng.uniform(-0.004, 0.006), rng.choice(("moellon", "moellon_b", "moellon_c")))
                x = end
    elif s.get("checker"):
        side = 0.76
        for i in range(10):
            for k in range(8):
                x0, y0 = -X + i * side, -Y + k * 0.75
                box(b, x0 + .008, y0 + .008, -0.08, x0 + side - .008, y0 + .742, 0.0, s["floors"][(i + k) % 2])
    else:
        width = 0.5
        for i in range(int(2 * Y / width)):
            y, x = -Y + i * width, -X
            while x < X - 0.01:
                end = min(X, x + rng.uniform(2.2, 4.2))
                end = X if X - end < 0.9 else end
                box(b, x + 0.01, y + 0.01, -0.06, end - 0.01, y + width - 0.01, rng.uniform(-0.003, 0.003), rng.choice(s["floors"]))
                x = end
    # Le pied des murs reste quand les murs s'effacent : on voit toujours où finit la pièce.
    foot = "moellon_b" if s["stone"] else "pierre"
    for x0, y0, x1, y1 in ((-X - T, Y, X + T, Y + T), (-X - T, -Y, -X, Y), (X, -Y, X + T, Y), (-X - T, -Y - T, -DOOR, -Y), (DOOR, -Y - T, X + T, -Y)):
        box(b, x0, y0, -0.06, x1, y1, 0.12, foot)
    box(b, -DOOR, -Y - T, -0.06, DOOR, -Y, 0.012, foot)
    box(b, -0.5, -Y + 0.10, 0.0, 0.5, -Y + 0.62, 0.02, "chaume")
    return b.finish(f"{style}_floor")


def wall(style, side):
    """Un mur, construit à plat (longueur en X, face vers −Y) puis tourné à sa place."""
    s = STYLES[style]
    rng = random.Random({"north": 3, "south": 7, "east": 11, "west": 17}[side])
    part = Builder()
    long = X if side in ("north", "south") else Y
    # Ouvertures : (x0, x1, z0, z1). La fenêtre, ou la porte.
    holes = {"north": (0.45, 1.65, 1.05, 2.05), "west": (-0.6, 0.6, 1.05, 2.05), "south": (-DOOR, DOOR, 0.0, 2.12)}
    hole = holes.get(side)
    end = long + (T if side in ("north", "south") else 0)
    mat = s["wall"]
    if hole:
        x0, x1, z0, z1 = hole
        box(part, -end, 0, 0.12, x0, T, H, mat)
        box(part, x1, 0, 0.12, end, T, H, mat)
        box(part, x0, 0, z1, x1, T, H, mat)
        if z0 > 0:
            box(part, x0, 0, 0.12, x1, T, z0, mat)
    else:
        box(part, -end, 0, 0.12, end, T, H, mat)
    if s["stone"]:
        # Quelques moellons en saillie, de grande taille : le mur est monté à la main.
        for _ in range(16):
            w, h = rng.uniform(.34, .62), rng.uniform(.20, .32)
            cx, cz = rng.uniform(-long + .35, long - .35), rng.uniform(.3, H - .4)
            if hole and hole[0] - w / 2 - .16 < cx < hole[1] + w / 2 + .16 and hole[2] - h - .2 < cz < hole[3] + .25:
                continue
            box(part, cx - w / 2, -0.035, cz, cx + w / 2, 0.02, cz + h, rng.choice(("moellon_b", "moellon_c")))
    elif s.get("panel"):
        # Lambris à mi-hauteur, panneau par panneau, et deux poteaux d'angle.
        for x in (-long + 0.07, long - 0.07):
            box(part, x - .07, -0.05, 0.12, x + .07, 0.02, H - .16, "colombage")
        spans = ((-long, -DOOR - .12), (DOOR + .12, long)) if side == "south" else ((-long, long),)
        for x0, x1 in spans:
            box(part, x0, -0.045, 0.12, x1, 0.02, 0.24, "colombage")
            box(part, x0, -0.065, 0.84, x1, 0.02, 0.92, "colombage")
            box(part, x0, -0.015, 0.24, x1, 0.02, 0.84, "colombage")
            count = max(1, round((x1 - x0) / .62))
            step = (x1 - x0) / count
            for i in range(count):
                left, right = x0 + i * step, x0 + (i + 1) * step
                box(part, left + .012, -0.025, 0.24, right - .012, 0.0, .84, s["panel"])
                box(part, left + .10, -0.040, 0.34, right - .10, 0.0, .74, s["panel"])
    else:
        # Pans de bois : poteaux, sablière basse et haute, une écharpe.
        for x in (-long + 0.09, -long * 0.42, long * 0.52, long - 0.09):
            if hole and hole[0] - .2 < x < hole[1] + .2:
                x = hole[1] + .24
            box(part, x - .08, -0.05, 0.12, x + .08, 0.02, H - .16, "colombage")
        lo, hi = -long + 0.17, -long * 0.42 - 0.08
        prism(part, [Vector((lo, -0.035, .24)), Vector((lo + .13, -0.035, .24)), Vector((hi, -0.035, H - .30)), Vector((hi - .13, -0.035, H - .30))], Vector((0, .05, 0)), "colombage")
        if side != "south":
            box(part, -long, -0.05, 0.12, long, 0.02, 0.24, "colombage")
        else:
            box(part, -long, -0.05, 0.12, -DOOR - .12, 0.02, 0.24, "colombage")
            box(part, DOOR + .12, -0.05, 0.12, long, 0.02, 0.24, "colombage")
    box(part, -end, -0.07, H - .16, end, T + 0.02, H, "colombage")
    if side == "south":
        for x0, x1 in ((-DOOR - .12, -DOOR), (DOOR, DOOR + .12)):
            box(part, x0, -0.07, 0.0, x1, T + .02, 2.12, "colombage")
        box(part, -DOOR - .2, -0.09, 2.12, DOOR + .2, T + .03, 2.30, "colombage")
        # La porte, fermée : trois planches et deux pentures.
        for k in range(3):
            box(part, -DOOR + k * .367 + .004, .06, .02, -DOOR + (k + 1) * .367 - .004, .12, 2.11, ("bois", "plancher_c", "bois")[k])
        for z in (.45, 1.65):
            box(part, -DOOR + .02, .045, z, DOOR - .18, .07, z + .08, "metal")
        cylinder(part, DOOR - .14, .035, 1.05, 1.17, .024, "or", segments=6)
    elif hole:
        x0, x1, z0, z1 = hole
        for a, c, d, e in ((x0 - .09, x0, z0 - .06, z1 + .10), (x1, x1 + .09, z0 - .06, z1 + .10), (x0 - .14, x1 + .14, z1, z1 + .12)):
            box(part, a, -0.07, d, c, T + .02, e, "colombage")
        # Le rebord, assez large pour y poser un pot.
        box(part, x0 - .16, -0.17, z0 - .08, x1 + .16, T + .03, z0, "bois")
        mid = (x0 + x1) / 2
        for i in (0, 1):
            for k in (0, 1):
                a, c = (x0 + .03, mid - .025) if i == 0 else (mid + .025, x1 - .03)
                d, e = (z0 + .03, (z0 + z1) / 2 - .02) if k == 0 else ((z0 + z1) / 2 + .02, z1 - .03)
                box(part, a, .09, d, c, .11, e, "vitre")
        box(part, mid - .025, .06, z0, mid + .025, .14, z1, "bois")
        box(part, x0, .06, (z0 + z1) / 2 - .02, x1, .14, (z0 + z1) / 2 + .02, "bois")
        if side == "north":
            cylinder(part, x1 - .22, -.07, z0, z0 + .13, .06, "tuile_toit_b", segments=8, top_radius=.08)
            for k in range(5):
                a = k * 1.26
                tavern.rod(part, (x1 - .22, -.07, z0 + .12), (x1 - .22 + math.cos(a) * .08, -.07 + math.sin(a) * .06, z0 + .30 + (k % 2) * .05), .016, "feuillu", r1=.030, sides=5)
    b = Builder()
    places = {
        "north": lambda co: Vector((co.x, Y + co.y, co.z)), "south": lambda co: Vector((-co.x, -Y - co.y, co.z)),
        "east": lambda co: Vector((X + co.y, -co.x, co.z)), "west": lambda co: Vector((-X - co.y, co.x, co.z)),
    }
    b.merge(part.bm, lambda f: part.materials[f.material_index], places[side])
    part.bm.free()
    return b.finish(f"{style}_{side}")


def chimney():
    """Âtre et marmite : dos au mur en Y = 0, le feu à Y = −0,42."""
    rng = random.Random(8)
    b = Builder()
    for x0, x1 in ((-.95, -.62), (.62, .95)):
        box(b, x0, -.78, 0, x1, 0, 1.25, "pierre")
    box(b, -1.02, -.86, 1.25, 1.02, 0, 1.42, "colombage")
    # La hotte se resserre vers le plafond.
    lower, upper = [(-.88, -.70), (.88, -.70), (.88, 0), (-.88, 0)], [(-.50, -.46), (.50, -.46), (.50, 0), (-.50, 0)]
    verts = [b.bm.verts.new((x, y, 1.42)) for x, y in lower] + [b.bm.verts.new((x, y, H + .25)) for x, y in upper]
    b.solid(verts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], lambda k: "pierre")
    box(b, -.62, -.08, 0, .62, 0, 1.25, "cendre")
    box(b, -1.05, -1.05, 0, 1.05, 0, .06, "pierre_sombre")
    for k in range(3):
        tavern.rod(b, (-.34 + k * .05, -.32 - k * .12, .12), (.32 - k * .04, -.38 - k * .07, .13 + (k == 1) * .08), .055, "tronc", sides=6)
    for k in range(9):
        cylinder(b, rng.uniform(-.36, .36), -.42 + rng.uniform(-.17, .17), .05, rng.uniform(.09, .14), rng.uniform(.04, .08), "braise", segments=5, top_radius=.02)
    # Crémaillère et marmite.
    tavern.rod(b, (.0, -.42, 1.24), (.0, -.42, .84), .014, "metal", sides=5)
    cylinder(b, 0, -.42, .50, .62, .13, "metal", segments=10, top_radius=.21)
    cylinder(b, 0, -.42, .62, .80, .21, "metal", segments=10, top_radius=.18)
    cylinder(b, 0, -.42, .80, .81, .155, "sauge_seche", segments=10)
    # Sur le manteau : un pichet, deux bols.
    cylinder(b, -.62, -.62, 1.42, 1.62, .07, "tuile_toit_b", segments=8, top_radius=.05)
    for x in (.45, .66):
        cylinder(b, x, -.64, 1.42, 1.49, .05, "bois", segments=8, top_radius=.08)
    return b.finish("chimney")


# ───────────────────────────── Meubles ─────────────────────────────

def bed(wool, wide=False, stash=False):
    """Lit de bois, tête au mur. La couette est bombée : on peut y glisser un dormeur."""
    b = Builder()
    w = .78 if wide else .50
    long = 2.10
    for x in (-w, w - .09):
        box(b, x, -.10, 0, x + .09, -.01, .98, "colombage")
        box(b, x, -long, 0, x + .09, -long + .09, .62, "colombage")
    box(b, -w + .09, -.075, .28, w - .09, -.03, .90, "bois")
    box(b, -w + .09, -long + .02, .24, w - .09, -long + .07, .54, "bois")
    for x in (-w + .01, w - .07):
        box(b, x, -long + .09, .24, x + .06, -.10, .38, "bois")
    box(b, -w + .07, -long + .09, .28, w - .07, -.10, .46, "drap")
    pillows = (-w / 2, w / 2) if wide else (0,)
    for x in pillows:
        half = .30
        verts = [b.bm.verts.new(p) for p in ((x - half, -.52, .46), (x + half, -.52, .46), (x + half, -.12, .46), (x - half, -.12, .46), (x - half + .07, -.45, .57), (x + half - .07, -.45, .57), (x + half - .07, -.16, .60), (x - half + .07, -.16, .60))]
        b.solid(verts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], lambda k: "toile_creme")
    # La couette : trois grands pans, plus haute au milieu.
    rows = ((-.60, .70), (-.95, .80), (-1.66, .76), (-long + .10, .54))
    ridge = [b.bm.verts.new((sx * (w - (.11 if wide else .10)), y, z)) for y, z in rows for sx in (-1, 1)]
    hem = [b.bm.verts.new((sx * (w + .025), y, .33)) for y, _ in rows for sx in (-1, 1)]
    faces = []
    for r in range(3):
        a, c = r * 2, r * 2 + 2
        faces += [(a, a + 1, c + 1, c), (8 + a, a, c, 8 + c), (a + 1, 8 + a + 1, 8 + c + 1, c + 1)]
    faces += [(0, 1, 9, 8), (6, 7, 15, 14), (8, 9, 11, 13, 15, 14, 12, 10)]
    b.solid(ridge + hem, faces, lambda k: wool)
    box(b, -w - .03, -.80, .335, -w + .10, -.60, .40, "drap")
    box(b, w - .10, -.80, .335, w + .03, -.60, .40, "drap")
    if stash:
        # Le coffre-fort d'Odric, là où il peut le sentir.
        box(b, -.30, -long - .52, 0, .30, -long - .08, .34, "bois")
        box(b, -.33, -long - .55, .34, .33, -long - .05, .44, "colombage")
        for x in (-.24, .18):
            box(b, x, -long - .56, 0, x + .06, -long - .04, .45, "metal")
        box(b, -.06, -long - .58, .24, .06, -long - .54, .38, "or")
    return b.finish("bed")


def chest(mat="bois"):
    b = Builder()
    box(b, -.48, -.52, 0, .48, -.06, .40, mat)
    prism(b, [Vector((-.50, -.54, .40)), Vector((-.50, -.04, .40)), Vector((-.50, -.10, .55)), Vector((-.50, -.29, .61)), Vector((-.50, -.48, .55))], Vector((1.0, 0, 0)), "plancher_c")
    for x in (-.36, .28):
        box(b, x, -.555, .02, x + .08, -.52, .40, "metal")
    box(b, -.06, -.565, .30, .06, -.53, .44, "cuivre")
    return b.finish("chest")


def bookcase():
    rng = random.Random(12)
    b = Builder()
    for x in (-.60, .54):
        box(b, x, -.34, 0, x + .06, 0, 2.0, "bois")
    box(b, -.60, -.03, 0, .60, 0, 2.0, "colombage")
    for z in (.10, .56, 1.02, 1.48, 1.96):
        box(b, -.60, -.35, z, .60, 0, z + .04, "bois")
    colors = ("laine_bleue", "toile_rouge", "laine_verte", "cuir", "laine_ocre")
    for z in (.14, .60, 1.06, 1.52):
        x = -.52
        while x < .44:
            w, h = rng.uniform(.06, .11), rng.uniform(.25, .36)
            if rng.random() < .15:
                x += .14
                continue
            box(b, x, -.28, z, x + w - .008, -.04, z + h, rng.choice(colors))
            x += w
    cylinder(b, .30, -.18, 2.0, 2.12, .10, "os", segments=8, top_radius=.07)
    return b.finish("bookcase")


def desk(kind):
    """Table de travail contre le mur, et ce qu'on y fait."""
    rng = random.Random(len(kind))
    b = Builder()
    box(b, -.75, -.72, .70, .75, -.02, .76, "bois")
    for x in (-.70, .62):
        for y in (-.68, -.14):
            box(b, x, y, 0, x + .08, y + .08, .70, "colombage")
    box(b, -.66, -.10, .30, .66, -.06, .70, "colombage")
    z = .76
    if kind == "ledger":
        # Le registre du maire, et les tuiles du beffroi qu'il recompte.
        box(b, -.30, -.56, z, .18, -.24, z + .05, "cuir")
        for x0, x1 in ((-.28, -.07), (-.05, .16)):
            box(b, x0, -.54, z + .05, x1, -.26, z + .075, "papier")
            for k in range(4):
                box(b, x0 + .03, -.33 - k * .05, z + .075, x1 - .03, -.322 - k * .05, z + .077, "encre")
        for k in range(4):
            box(b, .38 + rng.uniform(-.01, .01), -.44, z + k * .035, .66, -.16, z + k * .035 + .028, ("tuile_toit_b", "tuile_toit", "tuile_toit_c", "tuile_toit_b")[k])
        cylinder(b, -.52, -.30, z, z + .09, .045, "metal", segments=8, top_radius=.03)
        tavern.rod(b, (-.52, -.30, z + .05), (-.42, -.24, z + .30), .006, "toile_creme", r1=.016, sides=4)
    elif kind == "vials":
        for x, r, h, mat in ((-.52, .07, .20, "verre_vert"), (-.28, .10, .16, "fiole"), (.02, .06, .24, "verre_ambre"), (.22, .08, .15, "fiole")):
            cylinder(b, x, -.30, z, z + h * .6, r, mat, segments=8, top_radius=r * .85)
            cylinder(b, x, -.30, z + h * .6, z + h, r * .55, mat, segments=8, top_radius=r * .30)
            cylinder(b, x, -.30, z + h, z + h + .035, r * .34, "liege", segments=6)
        box(b, .36, -.62, z, .68, -.38, z + .07, "laine_bleue")
        box(b, .365, -.625, z + .012, .67, -.385, z + .058, "papier")
        for k in range(5):
            box(b, -.40 + k * .11, -.60, z, -.35 + k * .11, -.56, z + .03, "os")
    elif kind == "map":
        # La carte d'Ysane, encore blanche sur un bord, tenue par des cailloux.
        box(b, -.52, -.66, z, .44, -.10, z + .006, "papier")
        for pts in (((-.44, -.20), (-.20, -.30), (.00, -.24), (.16, -.40)), ((-.20, -.30), (-.26, -.50), (-.10, -.60))):
            for p, q in zip(pts, pts[1:]):
                tavern.rod(b, (p[0], p[1], z + .008), (q[0], q[1], z + .008), .006, "encre", sides=4)
        for x, y in ((-.36, -.46), (-.04, -.44)):
            cylinder(b, x, y, z + .006, z + .03, .035, "laine_verte", segments=5, top_radius=.005)
        for x, y in ((-.48, -.14), (.40, -.62), (.38, -.15)):
            cylinder(b, x, y, z, z + .04, .035, "caillou", segments=6, top_radius=.02)
        cylinder(b, .60, -.30, z, z + .09, .045, "metal", segments=8, top_radius=.03)
        tavern.rod(b, (.60, -.30, z + .05), (.68, -.22, z + .30), .006, "toile_creme", r1=.016, sides=4)
    elif kind == "reports":
        for x, y, n in ((-.45, -.36, 5), (-.05, -.42, 9), (.36, -.34, 3)):
            for k in range(n):
                dx, dy = rng.uniform(-.015, .015), rng.uniform(-.015, .015)
                box(b, x - .13 + dx, y - .17 + dy, z + k * .010, x + .13 + dx, y + .17 + dy, z + k * .010 + .008, "papier")
        cylinder(b, .62, -.55, z, z + .06, .05, "toile_rouge", segments=8, top_radius=.03)
        hall.candle(b, .62, -.20, z, .14)
    elif kind == "fuses":
        # Mèches en rouleaux, et un fût de poudre… loin de la cheminée.
        for x, y, mat in ((-.48, -.34, "toile_creme"), (-.10, -.46, "chaume"), (.12, -.22, "toile_creme")):
            for k in range(3):
                cylinder(b, x, y, z + k * .030, z + k * .030 + .026, .13 - k * .012, mat, segments=10)
            cylinder(b, x, y, z + .09, z + .096, .05, "poudre", segments=8)
        cylinder(b, .50, -.36, z, z + .26, .12, "bois", segments=10, top_radius=.12)
        for k in (.03, .20):
            cylinder(b, .50, -.36, z + k, z + k + .025, .128, "metal", segments=10)
        cylinder(b, .50, -.36, z + .26, z + .27, .09, "poudre", segments=10)
    elif kind == "lamps":
        # Les lampes de Mathurin, en convalescence.
        for x, y, h in ((-.52, -.34, .26), (-.20, -.46, .20), (.10, -.26, .24), (.48, -.42, .28)):
            cylinder(b, x, y, z, z + .03, .075, "metal", segments=6)
            cylinder(b, x, y, z + .03, z + h - .05, .055, "lueur" if x > .4 else "verre_ambre", segments=6)
            cylinder(b, x, y, z + h - .05, z + h, .075, "metal", segments=6, top_radius=.02)
        cylinder(b, .30, -.60, z, z + .012, .06, "toile_creme", segments=8)
    elif kind == "remedies":
        cylinder(b, -.42, -.40, z, z + .14, .08, "pierre", segments=8, top_radius=.12)
        tavern.rod(b, (-.42, -.40, z + .10), (-.32, -.30, z + .30), .018, "os", r1=.024, sides=6)
        for x, mat in ((-.08, "tuile_toit_b"), (.12, "volet"), (.32, "tuile_toit_b"), (.52, "volet")):
            cylinder(b, x, -.22, z, z + .15, .07, mat, segments=8, top_radius=.06)
            cylinder(b, x, -.22, z + .15, z + .18, .065, "toile_creme", segments=8)
        for k in range(3):
            box(b, .06 + k * .17, -.60, z, .18 + k * .17, -.48, z + .05, "toile_creme")
    elif kind == "scales":
        # La balance d'Hermeline : elle penche toujours du même côté.
        cylinder(b, 0, -.36, z, z + .03, .10, "or", segments=8)
        tavern.rod(b, (0, -.36, z), (0, -.36, z + .42), .014, "or", sides=6)
        tavern.rod(b, (-.26, -.36, z + .36), (.26, -.36, z + .44), .011, "or", sides=6)
        for x, top in ((-.26, .36), (.26, .44)):
            for d in (-.07, .07):
                tavern.rod(b, (x, -.36, z + top), (x + d, -.36, z + top - .20), .004, "metal", sides=4)
            cylinder(b, x, -.36, z + top - .225, z + top - .20, .05, "or", segments=8, top_radius=.10)
        for k in range(4):
            cylinder(b, .54, -.24, z + k * .016, z + k * .016 + .013, .035, "or", segments=8)
        box(b, -.66, -.60, z, -.40, -.36, z + .03, "papier")
    elif kind == "carving":
        # Des copeaux, un rabot, et un berceau d'enfant pas encore fini.
        box(b, -.60, -.52, z, -.24, -.40, z + .09, "plancher_c")
        box(b, -.46, -.50, z + .09, -.40, -.42, z + .17, "colombage")
        for x, y in ((-.10, -.60), (.02, -.50), (-.18, -.24), (.10, -.62)):
            cylinder(b, x, y, z, z + .03, .035, "coupe", segments=5, top_radius=.02)
        box(b, .14, -.46, z + .06, .62, -.20, z + .09, "coupe")
        for x0, x1, y0, y1, top in ((.14, .17, -.46, -.20, .34), (.59, .62, -.46, -.20, .24), (.14, .62, -.46, -.435, .20)):
            box(b, x0, y0, z + .06, x1, y1, z + top, "coupe")
        for x in (.20, .54):
            box(b, x, -.50, z, x + .03, -.16, z + .06, "bois")
    return b.finish("desk")


def loom():
    """Métier à tisser d'Odile, une étoffe bleue à moitié faite."""
    b = Builder()
    for x in (-.72, .64):
        box(b, x, -.86, 0, x + .08, -.76, 1.20, "bois")
        box(b, x, -.14, 0, x + .08, -.04, 1.62, "bois")
        box(b, x, -.76, .34, x + .08, -.14, .42, "bois")
    for y, z in ((-.81, .92), (-.09, 1.52), (-.09, .50)):
        tavern.rod(b, (-.70, y, z), (.70, y, z), .045, "colombage", sides=7)
    part = [(-.80, .965), (-.44, 1.22), (-.40, 1.25), (-.07, 1.55)]
    for (y0, z0), (y1, z1), mat in ((part[0], part[1], "laine_bleue"), (part[2], part[3], "toile_creme")):
        verts = [b.bm.verts.new((x, y, z + d)) for y, z in ((y0, z0), (y1, z1)) for x in (-.52, .52) for d in (0, .012)]
        b.solid(verts, [(0, 2, 6, 4), (1, 5, 7, 3), (0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6)], lambda k, m=mat: m)
    box(b, -.60, -.46, 1.14, .60, -.40, 1.36, "plancher_c")
    box(b, -.50, -1.30, .38, .50, -1.04, .43, "bois")
    for x in (-.44, .38):
        box(b, x, -1.28, 0, x + .06, -1.06, .38, "colombage")
    return b.finish("loom")


def anvil():
    b = Builder()
    cylinder(b, 0, -.42, 0, .46, .26, "tronc", segments=9, top_radius=.24)
    box(b, -.14, -.52, .46, .14, -.32, .56, "metal")
    box(b, -.09, -.48, .56, .09, -.36, .68, "metal")
    box(b, -.24, -.53, .68, .20, -.31, .82, "metal")
    tavern.rod(b, (.20, -.42, .76), (.42, -.42, .79), .07, "metal", r1=.012, sides=7)
    tavern.rod(b, (-.16, -.46, .85), (.16, -.36, .85), .016, "bois", sides=6)
    box(b, -.22, -.53, .82, -.12, -.41, .90, "metal")
    return b.finish("anvil")


def saddle():
    """Une selle posée sur son chevalet."""
    b = Builder()
    for x in (-.36, .30):
        tavern.rod(b, (x, -.62, 0), (x, -.34, .72), .035, "bois", sides=6)
        tavern.rod(b, (x, -.06, 0), (x, -.34, .72), .035, "bois", sides=6)
    tavern.rod(b, (-.46, -.34, .74), (.42, -.34, .74), .05, "colombage", sides=7)
    prism(b, [Vector((-.34, y, z)) for y, z in ((-.62, .52), (-.58, .52), (-.42, .82), (-.26, .82), (-.10, .52), (-.06, .52), (-.24, .90), (-.44, .90))], Vector((.62, 0, 0)), "cuir")
    box(b, -.34, -.42, .88, -.24, -.26, 1.02, "cuir")
    box(b, .20, -.44, .88, .28, -.24, 1.06, "cuir")
    return b.finish("saddle")


def canes():
    b = Builder()
    cylinder(b, 0, -.24, 0, .50, .15, "cuivre", segments=9, top_radius=.17)
    for k, mat in enumerate(("bois", "colombage", "os", "plancher_c", "poudre")):
        a = k * 1.25
        x, y = math.cos(a), math.sin(a)
        tavern.rod(b, (x * .05, -.24 + y * .05, .06), (x * .13, -.24 + y * .13, .92), .014, mat, sides=6)
        cylinder(b, x * .13, -.24 + y * .13, .91, .97, .028, "or" if k % 2 else "etain", segments=6)
    return b.finish("canes")


def laundry():
    """La corde à linge de Radegonde, tendue d'un poteau à l'autre."""
    b = Builder()
    for x0, x1 in ((-1.0, -.35), (-.35, .35), (.35, 1.0)):
        tavern.rod(b, (x0, -.10, .10 if x0 < -.9 else .02), (x1, -.10, .10 if x1 > .9 else .02), .010, "filet", sides=4)
    for x, w, h, mat in ((-.70, .24, .62, "drap"), (-.28, .13, .40, "laine_rouge"), (.06, .15, .52, "toile_creme"), (.40, .11, .30, "laine_verte"), (.74, .20, .66, "drap")):
        box(b, x - w, -.115, .03 - h, x + w, -.090, .055, mat)
        for d in (-w + .04, w - .06):
            box(b, x + d, -.13, .02, x + d + .02, -.075, .09, "bois")
    return b.finish("wall_laundry")


def vane():
    """Une girouette qui manque sûrement à quelqu'un."""
    b = Builder()
    tavern.rod(b, (0, -.05, -.48), (0, -.05, .10), .014, "metal", sides=6)
    tavern.rod(b, (-.42, -.05, -.12), (.42, -.05, -.12), .012, "metal", sides=6)
    prism(b, [Vector((.42, -.06, -.20)), Vector((.56, -.06, -.12)), Vector((.42, -.06, -.04))], Vector((0, .02, 0)), "metal")
    # Le coq : quelques grands aplats.
    prism(b, [Vector((x, -.065, z)) for x, z in ((-.22, .22), (-.10, .08), (.08, .06), (.20, .18), (.21, .32), (.06, .30), (-.10, .32))], Vector((0, .03, 0)), "or")
    prism(b, [Vector((x, -.062, z)) for x, z in ((-.23, .20), (-.10, .32), (-.14, .50), (-.27, .58), (-.38, .50), (-.42, .34))], Vector((0, .024, 0)), "cuivre")
    prism(b, [Vector((x, -.062, z)) for x, z in ((.06, .30), (.21, .30), (.23, .46), (.16, .53), (.08, .48))], Vector((0, .024, 0)), "or")
    prism(b, [Vector((x, -.060, z)) for x, z in ((.08, .50), (.19, .51), (.20, .60), (.14, .57), (.10, .63))], Vector((0, .02, 0)), "toile_rouge")
    prism(b, [Vector((x, -.060, z)) for x, z in ((.22, .45), (.31, .41), (.22, .38))], Vector((0, .02, 0)), "colombage")
    # Deux pitons la tiennent au mur.
    for z in (-.40, -.02):
        box(b, -.05, -.065, z, .05, 0, z + .05, "bois")
    return b.finish("wall_vane")


def hammers():
    b = Builder()
    box(b, -.66, -.03, .24, .66, 0, .34, "colombage")
    for k, (x, long, w, mat) in enumerate(((-.52, .62, .07, "bois"), (-.26, .54, .055, "plancher_c"), (.0, .70, .09, "bois"), (.26, .46, .045, "coupe"), (.52, .58, .065, "bois"))):
        tavern.rod(b, (x, -.075, .36 - long), (x, -.075, .36), .014 + w * .08, mat, sides=6)
        box(b, x - w * 1.3, -.075 - w * .6, .33, x + w * 1.3, -.075 + w * .5, .33 + w * 1.3, "metal")
        box(b, x - .02, -.07, .27, x + .02, 0, .31, "cuivre")
    return b.finish("wall_hammers")


def portrait():
    """Un ancêtre de Léopold, ou Léopold lui-même : une silhouette de profil, un grand chapeau."""
    b = Builder()
    box(b, -.52, -.05, -.66, .52, 0, .66, "or")
    box(b, -.43, -.062, -.57, .43, -.05, .57, "marbre_sombre")
    shape = lambda pts, y, mat: prism(b, [Vector((x, y, z)) for x, z in pts], Vector((0, .010, 0)), mat)
    shape(((-.34, -.57), (.32, -.57), (.24, -.22), (.10, -.10), (-.14, -.10), (-.28, -.24)), -.074, "toile_rouge")
    shape(((-.10, -.16), (.08, -.16), (.10, -.02), (.18, .04), (.13, .10), (.12, .24), (-.12, .24), (-.14, .02)), -.084, "peau_peinte")
    shape(((-.30, .22), (.32, .22), (.26, .28), (-.26, .28)), -.094, "colombage")
    shape(((-.15, .28), (.15, .28), (.10, .46), (-.12, .44)), -.094, "colombage")
    shape(((-.14, .30), (-.10, .28), (-.34, .52), (-.40, .44)), -.104, "laine_ocre")
    return b.finish("wall_portrait")


def rug(mat, trim):
    b = Builder()
    box(b, -1.05, -.70, 0, 1.05, .70, .014, mat)
    for y in (-.60, .50):
        box(b, -1.05, y, .010, 1.05, y + .10, .019, trim)
    return b.finish("rug")


def ingots():
    b = Builder()
    for row, n in ((0, 4), (1, 3), (2, 2)):
        for k in range(n):
            x, z = -.42 + k * .28 + row * .14, row * .13
            prism(b, [Vector((x - .12, -.50, z)), Vector((x + .12, -.50, z)), Vector((x + .08, -.50, z + .125)), Vector((x - .08, -.50, z + .125))], Vector((0, .42, 0)), "lingot" if (k + row) % 3 else "metal")
    return b.finish("ingots")


def bales():
    """Les ballots de la colporteuse, jamais tout à fait défaits."""
    b = Builder()
    for x, y, z, w, d, h, mat in ((-.38, -.36, 0, .34, .30, .46, "laine_verte"), (.36, -.34, 0, .32, .28, .40, "laine_ocre"), (-.06, -.36, .44, .30, .26, .34, "toile_rouge")):
        box(b, x - w, y - d, z, x + w, y + d, z + h, mat)
        box(b, x - .035, y - d - .012, z - .0, x + .035, y + d + .012, z + h + .012, "cuir")
        box(b, x - w - .012, y - .035, z, x + w + .012, y + .035, z + h + .012, "cuir")
    tavern.rod(b, (.80, -.20, 0), (.72, -.06, 1.55), .022, "bois", sides=6)
    return b.finish("bales")


def boots():
    b = Builder()
    for x in (-.12, .12):
        box(b, x - .055, -.34, 0, x + .055, -.08, .10, "cuir")
        box(b, x - .055, -.20, .10, x + .055, -.08, .36, "cuir")
        box(b, x - .063, -.21, .32, x + .063, -.07, .38, "plancher_c")
    return b.finish("boots")


def child_drawing():
    """Un dessin d'enfant au fusain : une maison, deux grands, un petit. Le trait a bavé (Docs/lore.md, §1)."""
    b = Builder()
    box(b, -.30, -.008, -.21, .30, 0, .21, "drap")
    for x, z in ((-.27, .18), (.27, .18)):
        box(b, x - .012, -.018, z - .012, x + .012, -.006, z + .012, "cuir")

    def line(points, mat="poudre", r=.0055):
        for (x, z), (x1, z1) in zip(points, points[1:]):
            tavern.rod(b, (x, -.010, z), (x1, -.010, z1), r, mat, sides=4)

    line([(-.20, -.12), (-.205, .03), (-.10, .125), (-.01, .02), (-.02, -.125), (-.20, -.12)])
    line([(-.13, -.12), (-.13, -.04), (-.085, -.035), (-.08, -.12)])
    # Trois bonshommes qui se tiennent la main, le petit au milieu.
    for x, foot, size, mat in ((.06, -.13, 1.0, "laine_bleue"), (.135, -.13, .62, "poudre"), (.21, -.13, .94, "laine_rouge")):
        hip, neck = foot + .075 * size, foot + .165 * size
        line([(x - .022, foot), (x, hip), (x + .022, foot)], mat)
        line([(x, hip), (x, neck)], mat)
        ring = [(x + math.sin(a) * .026, neck + .026 + math.cos(a) * .026) for a in (k / 8 * math.tau for k in range(9))]
        line(ring, mat)
    line([(.06, -.02), (.10, -.055), (.135, -.045), (.17, -.055), (.21, -.025)])
    # La main qui dessinait est repassée sur le fusain encore frais.
    for z, x0, x1 in ((.045, -.02, .10), (-.005, -.01, .055), (.085, -.06, .03)):
        prism(b, [Vector((x0, -.0095, z - .010)), Vector((x1, -.0095, z - .003)), Vector((x1, -.0095, z + .003)), Vector((x0, -.0095, z + .010))], Vector((0, .002, 0)), "moellon")
    return b.finish("wall_child_drawing")


def toy_box():
    """La caisse à jouets : une balle, un cheval de bois, et une petite épée usée du mauvais côté."""
    b = Builder()
    box(b, -.30, -.40, .02, .30, -.04, .06, "bois")
    for y0, y1 in ((-.42, -.385), (-.055, -.02)):
        for z in (.03, .155):
            box(b, -.32, y0, z, .32, y1, z + .115, "plancher")
    for x0, x1 in ((-.32, -.285), (.285, .32)):
        for z in (.03, .155):
            box(b, x0, -.385, z, x1, -.055, z + .115, "plancher_b")
    for x in (-.30, .30):
        for y in (-.40, -.04):
            box(b, x - .03, y - .03, 0, x + .03, y + .03, .30, "colombage")
    # La balle de chiffon.
    for (z0, r0), (z1, r1) in zip([(.16, .05), (.20, .095), (.27, .105)], [(.20, .095), (.27, .105), (.33, .05)]):
        cylinder(b, -.16, -.25, z0, z1, r0, "laine_rouge" if z0 != .20 else "laine_ocre", segments=9, top_radius=r1)
    # Le cheval, le nez par-dessus bord.
    prism(b, [Vector((x, -.33, z)) for x, z in ((-.02, .12), (.10, .12), (.13, .30), (.22, .335), (.20, .395), (.08, .43), (.02, .33))], Vector((0, .05, 0)), "plancher_c")
    # L'épée de bois : appuyée au coin, la garde en l'air.
    low, high = Vector((.10, -.12, .07)), Vector((.21, -.07, .80))
    way = (high - low).normalized()
    side = Vector((way.z, 0, -way.x))
    flat = Vector((0, .024, 0))
    blade_end = low + way * .52
    prism(b, [low, low + way * .06 + side * .032, blade_end + side * .032, blade_end - side * .032, low + way * .06 - side * .032], flat, "bois")
    guard = blade_end + way * .02
    prism(b, [guard - side * .10 - way * .018, guard + side * .075 - way * .018, guard + side * .062 + way * .018, guard - side * .10 + way * .018], flat * 1.5, "colombage")
    middle = flat * .5
    tavern.rod(b, tuple(guard + middle), tuple(guard + middle + way * .15), .019, "cuir", sides=6)
    tavern.rod(b, tuple(guard + middle + way * .15), tuple(guard + middle + way * .185), .028, "bois", sides=7)
    return b.finish("toy_box")


# ───────────────────────────── Souvenirs du héros (notes de conception §11.2) ─────────────────────────────

def mementos():
    """L'étagère vide qui les attend, au-dessus du coffre : dessus en Z = 0."""
    b = Builder()
    box(b, -.95, -.27, -.05, .95, 0, 0, "bois")
    box(b, -.98, -.29, -.065, .98, -.25, .012, "colombage")
    for x in (-.70, .70):
        prism(b, [Vector((x - .03, 0, -.05)), Vector((x - .03, -.22, -.05)), Vector((x - .03, 0, -.28))], Vector((.06, 0, 0)), "colombage")
    return b.finish("wall_mementos")


def memento_mill():
    """Une petite meule, et la craie qui n'a pas fini son trait."""
    b = Builder()
    cylinder(b, 0, -.13, 0, .055, .125, "moellon_b", segments=12)
    cylinder(b, 0, -.13, .060, .115, .115, "moellon_c", segments=12)
    cylinder(b, 0, -.13, .115, .135, .034, "colombage", segments=8)
    tavern.rod(b, (.080, -.13, .110), (.080, -.13, .215), .011, "bois", sides=6)
    box(b, -.17, -.235, 0, -.115, -.215, .016, "craie")
    return b.finish("memento_mill")


def memento_well():
    """Une bobine de fil de Fileuse : le bois plie presque sous la soie."""
    b = Builder()
    for z in (0, .20):
        cylinder(b, 0, -.13, z, z + .028, .085, "bois", segments=10)
    cylinder(b, 0, -.13, .028, .115, .040, "drap", segments=10, top_radius=.074)
    cylinder(b, 0, -.13, .115, .200, .074, "drap", segments=10, top_radius=.040)
    tavern.rod(b, (.060, -.18, .10), (.150, -.225, .006), .004, "drap", sides=4)
    return b.finish("memento_well")


def memento_garrison():
    """Le casque de quelqu'un qui attendait la relève."""
    b = Builder()
    cylinder(b, 0, -.13, 0, .035, .118, "metal", segments=10)
    cylinder(b, 0, -.13, .035, .130, .108, "etain", segments=10, top_radius=.096)
    cylinder(b, 0, -.13, .130, .195, .096, "etain", segments=10, top_radius=.026)
    box(b, -.013, -.252, .010, .013, -.222, .135, "metal")
    box(b, -.075, -.243, .075, -.018, -.225, .098, "nuit")
    box(b, .018, -.243, .075, .075, -.225, .098, "nuit")
    return b.finish("memento_garrison")


def memento_forge():
    """La seule lame réussie, à la taille d'un enfant, sur deux tasseaux."""
    b = Builder()
    for x in (-.13, .13):
        box(b, x - .018, -.17, 0, x + .018, -.09, .075, "colombage")
    prism(b, [Vector((x, -.142, z)) for x, z in ((-.10, .080), (.21, .080), (.265, .100), (.21, .120), (-.10, .120))], Vector((0, .022, 0)), "etain")
    box(b, -.125, -.155, .055, -.100, -.107, .145, "or")
    tavern.rod(b, (-.125, -.131, .100), (-.225, -.131, .100), .014, "cuir", sides=6)
    cylinder(b, -.235, -.131, .085, .115, .018, "or", segments=7)
    return b.finish("memento_forge")


def memento_quarry():
    """La lampe numéro douze, éteinte, pleine."""
    b = Builder()
    cylinder(b, 0, -.13, 0, .030, .075, "metal", segments=8)
    cylinder(b, 0, -.13, .030, .125, .050, "etain", segments=8)
    for k in range(4):
        a = math.tau * (k + .5) / 4
        tavern.rod(b, (math.cos(a) * .062, -.13 + math.sin(a) * .062, .028), (math.cos(a) * .062, -.13 + math.sin(a) * .062, .130), .006, "metal", sides=4)
    cylinder(b, 0, -.13, .125, .175, .078, "metal", segments=8, top_radius=.020)
    ring = [Vector((math.cos(math.pi * k / 6) * .045, -.13, .170 + math.sin(math.pi * k / 6) * .055)) for k in range(7)]
    for p, q in zip(ring, ring[1:]):
        tavern.rod(b, p, q, .006, "metal", sides=4)
    return b.finish("memento_quarry")


def memento_cistern():
    """Un flacon de pluie, bouché, avec son étiquette de péage."""
    b = Builder()
    cylinder(b, 0, -.13, 0, .110, .066, "laine_bleue", segments=8, top_radius=.074)
    cylinder(b, 0, -.13, .110, .145, .074, "laine_bleue", segments=8, top_radius=.026)
    cylinder(b, 0, -.13, .145, .175, .026, "laine_bleue", segments=8)
    cylinder(b, 0, -.13, .172, .200, .021, "bois", segments=7)
    box(b, -.034, -.214, .035, .034, -.196, .090, "papier")
    return b.finish("memento_cistern")


def fangs():
    """Deux crocs et une peau tannée sur un écusson, pour ce qui n'a pas de tête à accrocher."""
    b = Builder()
    prism(b, [Vector((x * .30, 0, z * .36)) for x, z in ((-1, .72), (-.55, .92), (0, 1), (.55, .92), (1, .72), (.92, -.15), (.55, -.72), (0, -1.12), (-.55, -.72), (-.92, -.15))], Vector((0, -.03, 0)), "colombage")
    prism(b, [Vector((x * .25, -.03, z * .30)) for x, z in ((-1, .6), (0, .9), (1, .6), (.8, -.2), (0, -1), (-.8, -.2))], Vector((0, -.018, 0)), "cuir")
    for d in (-1, 1):
        points = [Vector((d * .085, -.06, .15)), Vector((d * .115, -.11, .02)), Vector((d * .095, -.12, -.12)), Vector((d * .055, -.09, -.23))]
        for i, (p, q) in enumerate(zip(points, points[1:])):
            tavern.rod(b, p, q, .034 - i * .010, "os", .024 - i * .010, 7)
        cylinder(b, d * .085, -.06, .13, .18, .040, "cuivre", segments=8)
    return b.finish("wall_fangs")


# ───────────────────────────── Aux murs ─────────────────────────────

def chart(kind):
    b = Builder()
    if kind == "tally":
        # Ardoise de Dorn : les remontées, comptées cinq par cinq.
        box(b, -.62, -.04, -.42, .62, 0, .42, "colombage")
        box(b, -.56, -.052, -.36, .56, -.04, .36, "poudre")
        for row in range(4):
            for g in range(5 if row < 3 else 2):
                x, z = -.48 + g * .20, .20 - row * .165
                for k in range(4):
                    box(b, x + k * .030, -.060, z - .05, x + k * .030 + .010, -.052, z + .06, "craie")
                prism(b, [Vector((x - .02, -.062, z - .035)), Vector((x - .008, -.062, z - .045)), Vector((x + .122, -.062, z + .05)), Vector((x + .110, -.062, z + .06))], Vector((0, .008, 0)), "craie")
        return b.finish("wall_tally")
    if kind == "sky":
        # Le ciel d'Ysolde : des points et des traits, sans un seul nom.
        box(b, -.58, -.03, -.44, .58, 0, .44, "bois")
        box(b, -.52, -.042, -.38, .52, -.03, .38, "laine_bleue")
        stars = [(-.40, .22), (-.22, .28), (-.10, .10), (.10, .16), (.30, .30), (.38, .02), (.16, -.16), (-.06, -.26), (-.34, -.12)]
        for (x, z), (x1, z1) in ((stars[0], stars[1]), (stars[1], stars[2]), (stars[2], stars[3]), (stars[3], stars[4]), (stars[5], stars[6]), (stars[6], stars[7])):
            tavern.rod(b, (x, -.045, z), (x1, -.045, z1), .004, "etain", sides=4)
        for k, (x, z) in enumerate(stars):
            r = .020 + (k % 3) * .008
            prism(b, [Vector((x - r, -.056, z)), Vector((x, -.056, z - r)), Vector((x + r, -.056, z)), Vector((x, -.056, z + r))], Vector((0, .012, 0)), "or")
        return b.finish("wall_sky")
    # Grande carte de la contrée : le blanc est ce qu'il reste à raconter.
    box(b, -.80, -.025, -.52, .80, 0, .52, "colombage")
    box(b, -.74, -.036, -.46, .74, -.025, .46, "papier")
    for pts in (((-.62, -.20), (-.38, -.08), (-.12, -.12), (.10, .06), (.30, .04)), ((-.12, -.12), (-.06, -.34)), ((-.38, -.08), (-.46, .24))):
        for (x, z), (x1, z1) in zip(pts, pts[1:]):
            tavern.rod(b, (x, -.038, z), (x1, -.038, z1), .008, "toile_rouge", sides=4)
    for x, z, s in ((-.60, .14, .09), (-.50, .20, .12), (-.24, .24, .10)):
        prism(b, [Vector((x - s, -.044, z)), Vector((x + s, -.044, z)), Vector((x, -.044, z + s * 1.3))], Vector((0, .008, 0)), "pierre")
    for x, z in ((-.30, -.30), (-.42, -.34), (-.20, -.36)):
        prism(b, [Vector((x - .05, -.044, z)), Vector((x + .05, -.044, z)), Vector((x, -.044, z + .12))], Vector((0, .008, 0)), "laine_verte")
    for x, z in ((-.74, .46), (.74, .46), (-.74, -.46), (.74, -.46)):
        box(b, x - .02, -.05, z - .02, x + .02, -.03, z + .02, "or")
    return b.finish("wall_map")


def papers():
    rng = random.Random(6)
    b = Builder()
    box(b, -.70, -.03, -.45, .70, 0, .45, "colombage")
    box(b, -.65, -.04, -.40, .65, -.03, .40, "liege")
    for x, z in ((-.45, .16), (-.10, .20), (.28, .14), (-.34, -.20), (.06, -.18), (.44, -.22)):
        w, h = rng.uniform(.11, .15), rng.uniform(.13, .17)
        box(b, x - w, -.050, z - h, x + w, -.040, z + h, "papier")
        for k in range(3):
            box(b, x - w + .03, -.054, z + h - .08 - k * .06, x + w - .04, -.050, z + h - .07 - k * .06, "encre")
        box(b, x - .012, -.062, z + h - .035, x + .012, -.050, z + h - .011, "toile_rouge")
    return b.finish("wall_papers")


# ───────────────────────────── La salle du dépeceur ─────────────────────────────

def slab():
    """La grande table : une dalle de pierre à rigole, sur deux billots. Une bête entière y tient."""
    b = Builder()
    for x in (-.95, .95):
        cylinder(b, x, 0, 0, .66, .34, "tronc", segments=9, top_radius=.31)
        for z in (.12, .48):
            cylinder(b, x, 0, z, z + .05, .355, "metal", segments=9, top_radius=.345)
    box(b, -1.45, -.62, .66, 1.45, .62, .80, "pierre")
    for x0, y0, x1, y1 in ((-1.45, -.62, 1.45, -.52), (-1.45, .52, 1.45, .62), (-1.45, -.52, -1.35, .52), (1.35, -.52, 1.45, .52)):
        box(b, x0, y0, .80, x1, y1, .85, "pierre_sombre")
    box(b, 1.42, -.08, .74, 1.60, .08, .80, "metal")
    cylinder(b, 1.60, 0, 0, .34, .17, "bois", segments=9, top_radius=.21)
    for z in (.05, .26):
        cylinder(b, 1.60, 0, z, z + .03, .19 + z * .1, "metal", segments=9)
    return b.finish("slab")


def blade_wall():
    """Le râtelier : une lame par usage, et une place vide."""
    b = Builder()
    box(b, -1.05, -.05, .16, 1.05, 0, .28, "colombage")
    for x, long, w, mat in ((-.88, .40, .17, "bois"), (-.52, .52, .06, "os"), (-.22, .44, .10, "bois"), (.10, .62, .05, "colombage"), (.78, .36, .20, "bois")):
        tavern.rod(b, (x, -.08, .06), (x, -.08, .26), .022, mat, sides=6)
        prism(b, [Vector((x - w / 2, -.09, .06)), Vector((x + w / 2, -.09, .06)), Vector((x + w / 2, -.09, .10 - long)), Vector((x - w * .30, -.09, .02 - long))], Vector((0, .02, 0)), "etain")
        box(b, x - .02, -.10, .19, x + .02, 0, .23, "metal")
    box(b, .42, -.10, .19, .46, 0, .23, "metal")
    return b.finish("wall_blades")


def hook_rail():
    """Une barre et ses crochets : une peau roulée, deux jambons, un chapelet d'os."""
    b = Builder()
    tavern.rod(b, (-1.1, -.22, .30), (1.1, -.22, .30), .025, "metal", sides=6)
    for x in (-1.0, 1.0):
        box(b, x - .03, -.24, .26, x + .03, 0, .34, "colombage")
    for x in (-.70, -.25, .20, .65):
        tavern.rod(b, (x, -.22, .30), (x, -.22, .12), .010, "metal", sides=5)
    for x, r, h in ((-.70, .13, .46), (.20, .11, .38)):
        cylinder(b, x, -.22, .10 - h, .10 - h * .45, r * .75, "tuile_toit_b", segments=8, top_radius=r)
        cylinder(b, x, -.22, .10 - h * .45, .12, r, "tuile_toit_b", segments=8, top_radius=.03)
        cylinder(b, x, -.22, .02, .16, .030, "os", segments=6)
    box(b, -.39, -.29, -.62, -.11, -.15, .14, "cuir")
    box(b, -.40, -.30, -.30, -.10, -.14, -.24, "filet")
    for k in range(4):
        tavern.rod(b, (.59, -.22, .08 - k * .13), (.71, -.22, .04 - k * .13), .026, "os", sides=6)
    return b.finish("wall_hooks")


def hide_frame():
    """Une peau tendue sur son cadre, qui sèche."""
    b = Builder()
    for x in (-.80, .80):
        tavern.rod(b, (x, -.42, 0), (x * .92, -.10, 1.95), .040, "bois", sides=6)
    lean = lambda z: -.42 + .32 * z / 1.95
    for z in (.28, 1.78):
        tavern.rod(b, (-.88, lean(z), z), (.88, lean(z), z), .034, "bois", sides=6)
    shape = [(-.40, 1.52), (-.12, 1.60), (.14, 1.60), (.42, 1.52), (.58, 1.34), (.44, 1.10), (.42, .82), (.60, .52), (.34, .56), (0, .42), (-.34, .56), (-.60, .52), (-.42, .82), (-.44, 1.10), (-.58, 1.34)]
    prism(b, [Vector((x, lean(z) - .02, z)) for x, z in shape], Vector((0, .02, 0)), "cuir")
    prism(b, [Vector((x * .62, lean(1.02 + (z - 1.02) * .7) - .028, 1.02 + (z - 1.02) * .7)) for x, z in shape], Vector((0, .01, 0)), "peau_peinte")
    for x, z, tx, tz in ((-.58, 1.34, -.78, 1.44), (.58, 1.34, .78, 1.44), (-.60, .52, -.80, .44), (.60, .52, .80, .44), (0, 1.60, 0, 1.78), (0, .42, 0, .28)):
        tavern.rod(b, (x, lean(z) - .01, z), (tx, lean(tz), tz), .008, "toile_creme", sides=4)
    return b.finish("hide_frame")


def bone_crate():
    """Ce qui part pour les ateliers : os, cornes, griffes, triés."""
    b = Builder()
    for x0, h in ((-.72, .46), (.04, .36)):
        box(b, x0, -.66, 0, x0 + .68, -.08, .05, "bois")
        for a, c, d, e in ((x0, -.66, x0 + .68, -.60), (x0, -.14, x0 + .68, -.08), (x0, -.60, x0 + .06, -.14), (x0 + .62, -.60, x0 + .68, -.14)):
            box(b, a, c, .05, d, e, h, "plancher_c")
        box(b, x0 + .06, -.60, .05, x0 + .62, -.14, h - .10, "poudre")
    for k in range(6):
        a = k * 1.3
        tavern.rod(b, (-.38 + math.cos(a) * .18, -.37 + math.sin(a) * .14, .34), (-.38 + math.cos(a + .5) * .26, -.37 + math.sin(a + .5) * .22, .60 + .05 * (k % 3)), .032, "os", r1=.040, sides=6)
    for k in range(4):
        tavern.rod(b, (.18 + k * .13, -.50 + .12 * (k % 2), .26), (.24 + k * .11, -.36 + .06 * (k % 2), .56), .050, "colombage" if k % 2 else "os", r1=.010, sides=6)
    return b.finish("bone_crate")


def core_vise():
    """L'établi du maître : quatre griffes d'acier tiennent un noyau, une loupe attend au-dessus."""
    b = Builder()
    box(b, -.72, -.74, .74, .72, -.04, .84, "colombage")
    for x in (-.66, .54):
        for y in (-.70, -.20):
            box(b, x, y, 0, x + .12, y + .12, .74, "bois")
    cylinder(b, 0, -.40, .84, .92, .22, "metal", segments=10, top_radius=.18)
    for k in range(4):
        a = k * math.tau / 4 + math.pi / 4
        c, s = math.cos(a), math.sin(a)
        tavern.rod(b, (c * .17, -.40 + s * .17, .90), (c * .22, -.40 + s * .22, 1.10), .022, "metal", sides=6)
        tavern.rod(b, (c * .22, -.40 + s * .22, 1.10), (c * .10, -.40 + s * .10, 1.22), .022, "metal", r1=.008, sides=6)
    cylinder(b, 0, -.40, .96, 1.10, .03, "fiole", segments=6, top_radius=.115)
    cylinder(b, 0, -.40, 1.10, 1.27, .115, "mana", segments=6, top_radius=.02)
    tavern.rod(b, (.56, -.14, .84), (.56, -.14, 1.56), .020, "or", sides=6)
    tavern.rod(b, (.56, -.14, 1.56), (.10, -.38, 1.62), .016, "or", sides=6)
    cylinder(b, .04, -.40, 1.585, 1.635, .13, "or", segments=10)
    cylinder(b, .04, -.40, 1.58, 1.64, .105, "verre_vert", segments=10)
    for k, x in enumerate((-.60, -.52, -.44, -.36)):
        tavern.rod(b, (x, -.62, .855), (x + .01, -.34 + .03 * k, .855), .010, "metal", r1=.004, sides=5)
    return b.finish("core_vise")


def knacker_door():
    """Dans le hall : une porte basse et large, bardée de fer, et un crâne au-dessus."""
    b = Builder()
    for x0, x1 in ((-.86, -.68), (.68, .86)):
        box(b, x0, -.16, 0, x1, 0, 2.20, "colombage")
    box(b, -.96, -.20, 2.20, .96, 0, 2.42, "colombage")
    for k in range(4):
        box(b, -.68 + k * .34 + .005, -.09, .02, -.68 + (k + 1) * .34 - .005, -.02, 2.19, ("bois", "plancher_c")[k % 2])
    for z in (.32, 1.02, 1.74):
        box(b, -.66, -.115, z, .50, -.08, z + .10, "metal")
        for x in (-.56, -.18, .20):
            cylinder(b, x, -.12, z + .03, z + .07, .024, "cuivre", segments=6)
    tavern.rod(b, (.54, -.13, .96), (.54, -.13, 1.22), .022, "metal", sides=6)
    # Le crâne : une bête à cornes, en quelques plans.
    prism(b, [Vector((x, -.24, z)) for x, z in ((-.15, 2.66), (.15, 2.66), (.17, 2.54), (.08, 2.42), (.06, 2.28), (-.06, 2.28), (-.08, 2.42), (-.17, 2.54))], Vector((0, .10, 0)), "os")
    for side in (-1, 1):
        box(b, side * .085 - .035, -.25, 2.50, side * .085 + .035, -.23, 2.57, "poudre")
        tavern.rod(b, (side * .14, -.19, 2.62), (side * .36, -.20, 2.68), .045, "colombage", r1=.034, sides=6)
        tavern.rod(b, (side * .36, -.20, 2.68), (side * .46, -.23, 2.88), .034, "colombage", r1=.006, sides=6)
    return b.finish("knacker_door")


def cot():
    """Lit de camp : deux perches, trois croisillons, une toile tendue, une couverture pliée au pied. Mêmes cotes qu'un lit."""
    b = Builder()
    for x in (-.46, .46):
        tavern.rod(b, (x, -.06, .44), (x, -2.06, .44), .032, "colombage", sides=7)
    for y in (-.22, -1.06, -1.90):
        for s in (-1, 1):
            tavern.rod(b, (s * .46, y - .03 * s, .44), (-s * .40, y - .03 * s, 0), .026, "bois", sides=6)
    prism(b, [Vector((x, -.08, z)) for x, z in ((-.47, .47), (-.24, .425), (.24, .425), (.47, .47), (.47, .45), (.24, .405), (-.24, .405), (-.47, .45))], Vector((0, -1.96, 0)), "drap")
    prism(b, [Vector((x, -.14, z)) for x, z in ((-.30, .43), (.30, .43), (.24, .54), (-.24, .54))], Vector((0, -.34, 0)), "toile_creme")
    for k, (z0, z1) in enumerate(((.445, .50), (.50, .55))):
        box(b, -.44 + .02 * k, -2.02 + .03 * k, z0, .44 - .02 * k, -1.62 - .02 * k, z1, "laine_verte" if k == 0 else "laine_bleue")
    return b.finish("cot")


def screen():
    """Paravent de toile : trois panneaux en accordéon."""
    b = Builder()
    points = [(-.98, 0), (-.34, -.26), (.34, 0), (.98, -.26)]
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        for z in (.10, 1.66):
            tavern.rod(b, (x0, y0, z), (x1, y1, z), .022, "colombage", sides=5)
        way = Vector((x1 - x0, y1 - y0, 0))
        side = Vector((-way.y, way.x, 0)).normalized() * .008
        a, c = Vector((x0, y0, .14)) + way * .05, Vector((x0, y0, .14)) + way * .95
        prism(b, [a - side, c - side, c + side, a + side], Vector((0, 0, 1.49)), "drap")
    for x, y in points:
        tavern.rod(b, (x, y, 0), (x, y, 1.74), .028, "colombage", sides=6)
    return b.finish("screen")


def infirmary_door():
    """Dans le hall : une porte claire à hublot, et dessous l'enseigne, une fiole bleue pendue à sa potence."""
    b = Builder()
    for x0, x1 in ((-.80, -.64), (.64, .80)):
        box(b, x0, -.16, 0, x1, 0, 2.16, "colombage")
    box(b, -.90, -.20, 2.16, .90, 0, 2.36, "colombage")
    for k in range(4):
        box(b, -.64 + k * .32 + .005, -.09, .02, -.64 + (k + 1) * .32 - .005, -.02, 2.15, ("plancher", "plancher_b")[k % 2])
    for z in (.30, 1.86):
        box(b, -.62, -.115, z, .62, -.08, z + .08, "bois")
    box(b, -.24, -.12, 1.30, .24, -.085, 1.70, "colombage")
    box(b, -.18, -.13, 1.36, .18, -.115, 1.64, "drap")
    tavern.rod(b, (.52, -.13, .94), (.52, -.13, 1.16), .022, "cuivre", sides=6)
    tavern.rod(b, (0, -.10, 2.94), (0, -.62, 2.94), .022, "metal", sides=6)
    tavern.rod(b, (0, -.10, 2.66), (0, -.40, 2.94), .016, "metal", sides=5)
    tavern.rod(b, (0, -.52, 2.94), (0, -.52, 2.82), .010, "metal", sides=5)
    cylinder(b, 0, -.52, 2.76, 2.83, .045, "bois", segments=7)
    cylinder(b, 0, -.52, 2.66, 2.76, .035, "fiole", segments=8)
    cylinder(b, 0, -.52, 2.58, 2.66, .125, "fiole", segments=8, top_radius=.035)
    cylinder(b, 0, -.52, 2.44, 2.58, .100, "fiole", segments=8, top_radius=.125)
    return b.finish("infirmary_door")


def lectern():
    """Le lutrin de la bibliothèque du roi : un pied de bois sombre, un pupitre incliné, et le livre ouvert au dessin."""
    b = Builder()
    cylinder(b, 0, 0, 0, .07, .30, "colombage", segments=8, top_radius=.26)
    cylinder(b, 0, 0, .07, .92, .055, "bois", segments=8)
    cylinder(b, 0, 0, .44, .52, .085, "or", segments=8)
    lean = lambda x, y, z: Vector((x, y * .88 - z * .47, 1.02 + y * .47 + z * .88))

    def slab_at(x0, y0, z0, x1, y1, z1, mat):
        prism(b, [lean(x0, y0, z0), lean(x1, y0, z0), lean(x1, y1, z0), lean(x0, y1, z0)], lean(0, 0, z1) - lean(0, 0, z0), mat)

    slab_at(-.42, -.28, -.05, .42, .28, 0, "bois")
    slab_at(-.42, -.32, -.05, .42, -.27, .06, "colombage")
    slab_at(-.35, -.25, 0, .35, .23, .025, "cuir")
    for s in (-1, 1):
        x0, x1 = sorted((s * .012, s * .325))
        slab_at(x0, -.23, .025, x1, .21, .065, "papier")
    for k in range(7):
        slab_at(-.29, .15 - k * .052, .065, -.05 - (k % 3) * .04, .158 - k * .052, .067, "encre")
    # La page de droite : deux petites figures, de part et d'autre d'un trait.
    slab_at(.160, -.12, .065, .168, .16, .067, "encre")
    for x in (.10, .228):
        slab_at(x - .024, -.07, .065, x + .024, .03, .067, "laine_bleue" if x > .16 else "cuir")
        slab_at(x - .018, .04, .065, x + .018, .08, .067, "encre")
    slab_at(.05, -.19, .065, .28, -.185, .067, "encre")
    return b.finish("lectern")


def library_door():
    """Contre la courtine du château : un petit avant-corps de pierre, sa porte, et le livre ouvert au-dessus."""
    b = Builder()
    box(b, -.90, 0, 0, .90, 3.25, 2.60, "moellon")
    box(b, -.98, -.02, 0, .98, 3.25, .24, "moellon_b")
    for s in (-1, 1):  # un toit à deux pans, sous les créneaux
        prism(b, [Vector((s * 1.12, -.10, 2.58)), Vector((0, -.10, 3.62)), Vector((0, -.10, 3.74)), Vector((s * 1.20, -.10, 2.64))][::s], Vector((0, 3.35, 0)), "tuile_toit")
    prism(b, [Vector((-.96, -.02, 2.58)), Vector((.96, -.02, 2.58)), Vector((0, -.02, 3.62))], Vector((0, .2, 0)), "moellon_c")
    for x0, x1 in ((-.92, -.66), (.66, .92)):
        box(b, x0, -.22, 0, x1, 0, 2.20, "moellon_c")
        box(b, x0 - .05, -.27, 0, x1 + .05, 0, .26, "moellon_b")
    box(b, -1.0, -.28, 2.20, 1.0, 0, 2.48, "moellon_c")
    box(b, -1.08, -.34, 2.48, 1.08, 0, 2.60, "moellon_b")
    for k in range(4):
        box(b, -.66 + k * .33 + .005, -.10, .02, -.66 + (k + 1) * .33 - .005, -.02, 2.19, ("bois", "plancher_c")[k % 2])
    for z in (.34, 1.74):
        box(b, -.64, -.125, z, .64, -.09, z + .09, "metal")
    tavern.rod(b, (.50, -.14, .96), (.50, -.14, 1.20), .024, "or", sides=6)
    for s in (-1, 1):  # le livre ouvert
        prism(b, [Vector((0, -.30, 2.72)), Vector((s * .42, -.24, 2.80)), Vector((s * .42, -.24, 3.16)), Vector((0, -.30, 3.06))][::s], Vector((0, .10, 0)), "moellon")
    box(b, -.025, -.34, 2.68, .025, -.20, 3.10, "or")
    return b.finish("library_door")


MODELS = {
    "cot": cot, "screen": screen, "infirmary_door": infirmary_door,
    "slab": slab, "wall_blades": blade_wall, "wall_hooks": hook_rail, "hide_frame": hide_frame, "bone_crate": bone_crate, "core_vise": core_vise, "knacker_door": knacker_door,
    **{f"{style}_floor": (lambda style=style: floor(style)) for style in STYLES},
    **{f"{style}_{side}": (lambda style=style, side=side: wall(style, side)) for style in STYLES for side in ("north", "south", "east", "west")},
    "chimney": chimney, "chest": chest, "bookcase": bookcase, "ingots": ingots, "bales": bales, "boots": boots,
    "bed_blue": lambda: bed("laine_bleue"), "bed_green": lambda: bed("laine_verte"), "bed_ochre": lambda: bed("laine_ocre"), "bed_red": lambda: bed("laine_rouge"),
    "bed_stash": lambda: bed("laine_ocre", stash=True), "bed_double": lambda: bed("laine_rouge", wide=True),
    "table": lambda: hall.square_table(4, .48, (1, 3)), "table_alone": lambda: hall.square_table(6, .42, (0,)),
    "rug_blue": lambda: rug("laine_bleue", "laine_ocre"), "rug_red": lambda: rug("tapis", "laine_ocre"), "rug_green": lambda: rug("laine_verte", "toile_creme"),
    **{f"desk_{kind}": (lambda kind=kind: desk(kind)) for kind in ("ledger", "vials", "map", "reports", "fuses", "lamps", "remedies", "scales", "carving")},
    **{f"wall_{kind}": (lambda kind=kind: chart(kind)) for kind in ("map", "tally", "sky")}, "wall_papers": papers,
    "loom": loom, "anvil": anvil, "saddle": saddle, "canes": canes, "wall_laundry": laundry, "wall_vane": vane, "wall_hammers": hammers, "wall_portrait": portrait,
    "wall_mementos": mementos, "memento_mill": memento_mill, "memento_well": memento_well, "memento_garrison": memento_garrison, "memento_forge": memento_forge, "memento_quarry": memento_quarry, "memento_cistern": memento_cistern, "wall_fangs": fangs,
    "lectern": lectern, "library_door": library_door,
    "wall_child_drawing": child_drawing, "toy_box": toy_box,
}


def main():
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, build in MODELS.items():
        if only and name not in only:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build()
        obj.name = name
        decor.export(obj, os.path.join(FOLDER, name + ".glb"))


if __name__ == "__main__":
    main()
