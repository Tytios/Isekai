"""Les villages qui renaissent : maisons, lieux rebâtis, et les mêmes en ruine ; plus la flore du pays.

Chaque ruine est le vrai bâtiment, délabré par `decay` : bardeaux arrachés, bois grisé, volets cloués, herbe au pied.
Une unité vaut un mètre, façade vers +Y, Z en haut. Les murs suivent l'endroit (rondins en forêt,
colombages dans la vallée, pierre sur les hauteurs) ; seules les plantes viennent de La Réunion (demande de l'auteur).

Usage : blender -b -P generer_villages_morts.py -- [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_village_vivant as vivant  # noqa: E402
from generer_decor import Builder, box, cylinder, prism  # noqa: E402
from generer_village_vivant import planks, rocks, rod  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated", "revival")
decor.PALETTE.update({
    # Étoffes et enseignes, puis les murs et les toits de chaque pays.
    "teinte_bleue": ((0.095, 0.205, 0.250), 1.0), "teinte_ocre": ((0.400, 0.235, 0.085), 1.0), "rondin": ((0.205, 0.130, 0.075), 1.0), "rondin_b": ((0.165, 0.102, 0.060), 1.0), "chaume": ((0.330, 0.240, 0.105), 1.0), "chaume_b": ((0.385, 0.290, 0.135), 1.0), "chaume_c": ((0.255, 0.185, 0.085), 1.0), "ardoise_v": ((0.085, 0.105, 0.145), 1.0), "ardoise_v_b": ((0.115, 0.140, 0.185), 1.0), "ardoise_v_c": ((0.060, 0.075, 0.108), 1.0),
    "papier_v": ((0.520, 0.490, 0.420), 1.0), "bardeau": ((0.190, 0.135, 0.095), 1.0), "bardeau_b": ((0.235, 0.170, 0.120), 1.0), "bardeau_c": ((0.150, 0.105, 0.075), 1.0),
    "bois_gris": ((0.135, 0.128, 0.120), 1.0), "bois_gris_b": ((0.095, 0.090, 0.088), 1.0), "sale": ((0.185, 0.175, 0.155), 1.0), "noirci": ((0.045, 0.043, 0.046), 1.0),
    "herbe_folle": ((0.105, 0.115, 0.050), 1.0), "paille_morte": ((0.215, 0.175, 0.090), 1.0),
    "vacoa": ((0.075, 0.150, 0.060), 1.0), "vacoa_clair": ((0.140, 0.215, 0.080), 1.0), "pimpin": ((0.420, 0.215, 0.050), 1.0),
    "fougere": ((0.060, 0.135, 0.045), 1.0), "fougere_claire": ((0.120, 0.200, 0.060), 1.0), "letchi": ((0.420, 0.055, 0.060), 0.9), "letchi_feuille": ((0.045, 0.105, 0.045), 1.0), "letchi_clair": ((0.085, 0.150, 0.055), 1.0),
    "tamarin": ((0.105, 0.125, 0.075), 1.0), "tamarin_clair": ((0.165, 0.175, 0.095), 1.0), "ecorce_claire": ((0.200, 0.175, 0.145), 1.0),
    "calumet": ((0.245, 0.235, 0.085), 1.0), "calumet_vert": ((0.135, 0.185, 0.060), 1.0), "vanille": ((0.080, 0.170, 0.060), 0.8), "gousse": ((0.150, 0.180, 0.050), 0.8), "fleur_vanille": ((0.480, 0.500, 0.300), 1.0),
    "geranium": ((0.115, 0.190, 0.090), 1.0), "geranium_fleur": ((0.440, 0.200, 0.300), 1.0), "cuivre": ((0.430, 0.170, 0.075), 0.35), "eau_vive": ((0.060, 0.200, 0.260), 0.2), "chaux": ((0.480, 0.470, 0.440), 1.0),
})
WINDOW = "lueur"


# ───────────────────────────── Délabrer ─────────────────────────────

GREY = {"bois": "bois_gris", "bois_neuf": "bois_gris", "colombage": "bois_gris_b", "tronc": "bois_gris_b", "volet": "bois_gris_b", "enduit": "sale", "chaux": "sale", "toile_creme": "sale",
        "toile_rouge": "sale", "lueur": "noirci", "vitre": "noirci", "rondin": "bois_gris", "rondin_b": "bois_gris_b", "chaume": "paille_morte", "chaume_b": "bois_gris", "teinte_bleue": "sale", "teinte_ocre": "sale", "mana": "noirci", "cuivre": "bronze_vieux",
        "metal": "rouille", "bardeau_b": "bois_gris", "eau_vive": "vase", "or": "rouille", "braise": "cendre"}
decor.PALETTE.update({"bronze_vieux": ((0.110, 0.130, 0.095), 0.8), "rouille": ((0.200, 0.085, 0.035), 0.9)})
FALLS = ("bardeau", "chaume", "ardoise", "rondin", "teinte", "or", "bois", "toile", "colombage", "volet")


def decay(b, seed, holes, loss=.10, lean=.035):
    """Délabre un bâtiment : ce qui est près d'un trou est arraché, le reste gauchit, grisaille, et l'herbe monte.

    holes : (centre, rayon) ; tout ce qui n'est ni pierre ni sol y disparaît ou tombe."""
    rng = random.Random(seed)
    layer = b.piece
    pieces = {}
    for f in b.bm.faces:
        pieces.setdefault(f[layer], []).append(f)
    gone = []
    for number, faces in pieces.items():
        if number == 0:
            continue
        name = b.materials[faces[0].material_index]
        verts = {v for f in faces for v in f.verts}
        center = sum((v.co for v in verts), Vector()) / len(verts)
        size = max((v.co - center).length for v in verts)
        if name.startswith(FALLS):
            near = min(((center - Vector(c)).length - r for c, r in holes), default=9)
            if (near < 0 and size < 2.6 and rng.random() < .93) or (size < .55 and rng.random() < loss):
                # Un sur cinq se retrouve par terre, à plat.
                if rng.random() < .2 and size < 1.3:
                    drop = Vector((center.x * rng.uniform(.6, 1.35), center.y * rng.uniform(.9, 1.45), rng.uniform(.06, .16)))
                    turn = Matrix.Rotation(rng.uniform(0, 6.28), 3, "Z") @ Matrix.Rotation(rng.uniform(-.25, .25), 3, "X")
                    for v in verts:
                        v.co = drop + turn @ (v.co - center)
                else:
                    gone.extend(faces)
                    continue
            elif size < 1.5:
                turn = Matrix.Rotation(rng.gauss(0, lean), 3, "Y") @ Matrix.Rotation(rng.gauss(0, lean), 3, "X")
                for v in verts:
                    v.co = center + turn @ (v.co - center)
    bmesh.ops.delete(b.bm, geom=gone, context="FACES")
    for v in [v for v in b.bm.verts if not v.link_faces]:
        b.bm.verts.remove(v)
    for f in b.bm.faces:
        name = b.materials[f.material_index]
        if name in GREY:
            f.material_index = b.slot(GREY[name])
        elif name in ("bardeau", "chaume_c", "ardoise_v") and rng.random() < .25:
            f.material_index = b.slot("mousse")
    return b


def weeds(b, spots, rng, tall=.75):
    for x, y in spots:
        for _ in range(rng.randint(3, 6)):
            a, h = rng.uniform(0, math.tau), rng.uniform(.4, 1) * tall
            rod(b, (x, y, 0), (x + math.cos(a) * h * .3, y + math.sin(a) * h * .3, h), .028, rng.choice(("herbe_folle", "mousse", "paille_morte")), r1=.004, sides=4)


def skirt(b, w, d, rng, count=26, tall=.8):
    """L'herbe qui gagne le pied des murs."""
    spots = []
    for _ in range(count):
        s = rng.choice((-1, 1))
        spots.append((rng.uniform(-w, w), s * (d + rng.uniform(.05, .5))) if rng.random() < .55 else (s * (w + rng.uniform(.05, .5)), rng.uniform(-d, d)))
    weeds(b, spots, rng, tall)


def nailed(b, x, y, z, w, h, rng):
    """Deux planches clouées en travers d'une ouverture."""
    for k in range(2):
        t = rng.uniform(.18, .32) * (1 if k else -1)
        rod(b, (x - w * .62, y, z - h * t), (x + w * .62, y, z + h * t), .075, "bois_gris", sides=4)


# ───────────────────────────── Les maisons, selon l'endroit ─────────────────────────────

# Forêt : rondins et bardeaux. Vallée : colombages et chaume. Hauteurs : pierre et ardoise.
ROOFS = {"rondins": ("bardeau", .46, .62, .07), "colombages": ("chaume", .62, 2.3, .20), "pierre": ("ardoise_v", .40, .50, .05)}


def roof(b, quad, mat="bardeau", size=.46, wide=.62, thick=.07):
    """Un pan de toit, rang par rang, sur des voliges qu'on découvre quand il s'abîme ; quad : bas gauche, bas droit, haut droit, haut gauche."""
    rng = random.Random(round(quad[1].x * 100) + round(quad[0].y * 77))
    left, right = quad[3] - quad[0], quad[2] - quad[1]
    out = (quad[1] - quad[0]).cross(left).normalized()
    out = out if out.z > 0 else -out

    def at(u, t):
        return (quad[0] + left * t).lerp(quad[1] + right * t, u)

    def patch(u0, u1, t0, t1, h0, h1, depth, mat):
        pts = [at(u0, t0) + out * h0, at(u1, t0) + out * h0, at(u1, t1) + out * h1, at(u0, t1) + out * h1]
        prism(b, pts[:3] if (pts[2] - pts[3]).length < .02 else pts, -out * depth, mat)
    n = max(2, round((quad[1] - quad[0]).length / .8))
    for k in range(n):
        for t in (0, .5):
            patch(k / n + .004, (k + 1) / n - .004, t + .003, t + .497, 0, 0, .06, "bois")
    rows = max(3, round(left.length / size))
    for r in range(rows):
        t0, t1 = (r - .16 if r else -.05) / rows, (r + 1) / rows
        cols = max(1, round((at(1, t0) - at(0, t0)).length / wide))
        cuts = [0.0] + [(c + (.5 if r % 2 else 1)) / cols for c in range(cols - (0 if r % 2 else 1))] + [1.0]
        for u0, u1 in zip(cuts, cuts[1:]):
            shade = rng.random()
            patch(u0 + .003, u1 - .003, t0, t1, rng.uniform(.75, 1.15) * thick, .015, .04 + thick * .3, mat + ("_b" if shade > .72 else "_c" if shade < .26 else ""))


def gables(b, x, y, z, rise, style, over=.45, gable="bois"):
    """Toit à deux pans raides, faîtage selon X, pignons fermés, rives croisées en tête chez les bûcherons."""
    mat, size, wide, thick = ROOFS[style]
    drop = over * rise / y
    for s in (-1, 1):
        quad = [Vector((-s * (x + over), s * (y + over), z - drop)), Vector((s * (x + over), s * (y + over), z - drop)), Vector((s * (x + over), 0, z + rise)), Vector((-s * (x + over), 0, z + rise))]
        roof(b, quad, mat, size, wide, thick)
        for px in (-x - over, x + over):
            up = 1.12 if style == "rondins" else 1.0
            rod(b, (px, s * (y + over + .05), z - drop - .06), (px, s * (y + over) * (1 - up), z + rise * up + (up - 1) * drop), .085, "colombage", sides=4)
    rod(b, (-x - over - .05, 0, z + rise + thick), (x + over + .05, 0, z + rise + thick), .09 + thick * .6, mat + "_c", sides=6)
    for s in (-1, 1):
        prism(b, [Vector((s * x, -y, z)), Vector((s * x, y, z)), Vector((s * x, 0, z + rise - .06))], Vector((-s * .14, 0, 0)), gable)
        for k in (-1, 0, 1):
            rod(b, (s * (x + .03), k * y * .45, z), (s * (x + .03), k * y * .45, z + rise * (.95 if k == 0 else .52)), .06, "colombage", sides=4)


def hip(b, x, y, z, rise, ridge, mat="bardeau"):
    """Toit à quatre pans ; ridge : demi-longueur du faîtage."""
    p = [Vector((-x, -y, z)), Vector((x, -y, z)), Vector((x, y, z)), Vector((-x, y, z))]
    a, c = Vector((-ridge, 0, z + rise)), Vector((ridge, 0, z + rise))
    for q in ([p[2], p[3], a, c], [p[0], p[1], c, a], [p[1], p[2], c, c + Vector((0, .001, 0))], [p[3], p[0], a, a + Vector((0, .001, 0))]):
        roof(b, q, mat)
    rod(b, a - Vector((0, 0, .1)), c + Vector((0, 0, .35)), .08, "metal", r1=.02, sides=6)


def lantern(b, x, y, z):
    """La lanterne à cristal : pas de flamme, une pierre qui luit. Éteinte dans un village mort."""
    rod(b, (x, y, z + .42), (x, y + .34, z + .42), .025, "metal", sides=4)
    rod(b, (x, y + .30, z + .42), (x, y + .30, z + .30), .012, "metal", sides=4)
    cylinder(b, x, y + .30, z + .24, z + .32, .13, "metal", segments=6, top_radius=.03)
    cylinder(b, x, y + .30, z - .04, z, .10, "metal", segments=6)
    decor.crystal(b, x, y + .30, z + .03, .055, .19)


def opening(b, x, y, z, w, h, door=False, stone=False):
    """Fenêtre à croisillons et volets de planches, ou porte ferrée ; dans un mur qui regarde +Y."""
    trim = "pierre" if stone else "colombage"
    for s in (-1, 1):
        box(b, x + s * (w / 2 + .06) - .07, y - .04, z - .06, x + s * (w / 2 + .06) + .07, y + .09, z + h + .06, trim)
    box(b, x - w / 2 - .18, y - .04, z + h, x + w / 2 + .18, y + .12, z + h + .17, trim)
    if door:
        for k in range(4):
            box(b, x - w / 2 + k * w / 4 + .008, y - .02, z, x - w / 2 + (k + 1) * w / 4 - .008, y + .05, z + h, "bois_neuf")
        for t in (.22, .76):
            box(b, x - w / 2 + .02, y + .05, z + h * t, x + w * .36, y + .075, z + h * t + .08, "metal")
        cylinder(b, x + w * .34, y + .08, z + h * .47, z + h * .47 + .09, .05, "metal", segments=6)
        return
    box(b, x - w / 2 - .14, y - .04, z - .12, x + w / 2 + .14, y + .16, z, trim)
    box(b, x - w / 2, y - .02, z, x + w / 2, y + .03, z + h, WINDOW)
    box(b, x - .025, y + .03, z, x + .025, y + .06, z + h, "colombage")
    box(b, x - w / 2, y + .03, z + h * .55, x + w / 2, y + .055, z + h * .55 + .05, "colombage")
    for s in (-1, 1):
        for k in range(2):
            x0 = x + s * (w / 2 + .17 + k * w * .24)
            x1 = x0 + s * w * .225
            box(b, min(x0, x1), y + .05, z - .02, max(x0, x1), y + .09, z + h + .02, "volet")


def walls(b, style, x, y, z0, z1, rng):
    """Les quatre murs, dans la manière du pays ; renvoie de combien ils débordent en façade."""
    if style == "rondins":
        box(b, -x + .10, -y + .10, z0, x - .10, y - .10, z1, "colombage")
        r = .155
        n = round((z1 - z0) / (r * 1.86))
        for k in range(n):
            z = z0 + r + k * (z1 - z0 - 2 * r) / max(1, n - 1)
            for s in (-1, 1):
                rod(b, (-x - .30, s * y, z), (x + .30, s * y, z), r * rng.uniform(.93, 1.05), "rondin" if rng.random() < .7 else "rondin_b", sides=7)
                rod(b, (s * x, -y - .30, min(z + r * .9, z1 - r * .5)), (s * x, y + .30, min(z + r * .9, z1 - r * .5)), r * rng.uniform(.90, 1.0), "rondin" if rng.random() < .7 else "rondin_b", sides=7)
        return r + .02
    if style == "pierre":
        box(b, -x, -y, z0, x, y, z1, "pierre_sombre")
        rows = round((z1 - z0) / .36)
        for k in range(rows):
            a, c = z0 + (z1 - z0) * k / rows, z0 + (z1 - z0) * (k + 1) / rows - .02
            for along, half, other in ((True, x, y), (False, y, x)):
                cols = round(2 * half / .72)
                for s in (-1, 1):
                    cuts = [-half - .06] + [-half + 2 * half * (j + (.5 if k % 2 else 0)) / cols for j in range(1, cols)] + [half + .06]
                    for u0, u1 in zip(cuts, cuts[1:]):
                        if rng.random() < .16:
                            continue
                        e = rng.uniform(.03, .08)
                        lo, hi = min(s * (other - .03), s * (other + e)), max(s * (other - .03), s * (other + e))
                        mat = "pierre" if rng.random() < .75 else "roche"
                        box(b, *((u0, lo, a, u1 - .02, hi, c) if along else (lo, u0, a, hi, u1 - .02, c)), mat)
        return .08
    # Colombages : poteaux, sablières, écharpes, et un torchis clair entre les bois.
    box(b, -x, -y, z0, x, y, z1, "enduit")
    for s in (-1, 1):
        for z in (z0 + .02, z1 - .18):
            box(b, -x - .07, s * y - .07, z, x + .07, s * y + .07, z + .17, "colombage")
            box(b, s * x - .07, -y - .07, z, s * x + .07, y + .07, z + .17, "colombage")
        for k in range(5):
            px = -x + 2 * x * k / 4
            box(b, px - .08, s * y - .065, z0, px + .08, s * y + .065, z1, "colombage")
            if k in (0, 3):
                rod(b, (px + (.1 if k == 0 else 2 * x / 4 - .1), s * (y + .02), z0 + .15), (px + (2 * x / 4 - .1 if k == 0 else .1), s * (y + .02), z1 - .15), .06, "colombage", sides=4)
        for k in range(4):
            py = -y + 2 * y * k / 3
            box(b, s * x - .065, py - .08, z0, s * x + .065, py + .08, z1, "colombage")
    return .07


def house(style, ruined, seed, w=6.0, d=4.4, floors=1, porch=True, tower=False, sign=False):
    """Une maison d'aventure : soubassement de pierre, murs du pays, toit raide, cheminée, lanterne à cristal."""
    b = Builder()
    rng = random.Random(seed)
    x, y, base, h = w / 2, d / 2, .42, 2.6
    for s in (-1, 1):
        for k in range(int(w / .7) + 1):
            px, e = -x + k * w / int(w / .7), rng.uniform(.10, .22)
            box(b, px - .33, min(s * (y - .1), s * (y + e)), 0, px + .33, max(s * (y - .1), s * (y + e)), base, "pierre" if rng.random() < .7 else "pierre_sombre")
    box(b, -x - .14, -y - .08, 0, x + .14, y + .08, base - .02, "pierre_sombre")
    top, front = base, y
    for f in range(floors):
        # L'étage avance un peu sur la rue, comme dans les vieux bourgs.
        grow = .22 * f if style == "colombages" else 0
        mur = "pierre" if style == "colombages" and f == 0 and floors > 1 else style
        out = walls(b, mur, x + grow, y + grow, top, top + h, rng)
        front = y + grow + out
        stone = mur == "pierre"
        for px in (-.62, .62):
            opening(b, px * x, front, top + .95, .80, 1.05, stone=stone)
        if f == 0:
            opening(b, 0, front, top, 1.05, 2.05, door=True, stone=stone)
            door_front = front
        else:
            opening(b, 0, front, top + .95, .80, 1.05, stone=stone)
        for s in (-1, 1):
            side = s * (x + grow + out)
            box(b, min(side, side - s * .05), -.45, top + .95, max(side, side - s * .05) + .01, .45, top + 1.95, WINDOW)
            for a in (-.5, 0, .5):
                box(b, min(side - s * .03, side + s * .04), a - .05, top + .85, max(side - s * .03, side + s * .04), a + .05, top + 2.05, "colombage")
        top += h
    grow = .22 * (floors - 1) if style == "colombages" else 0
    rise = (y + grow) * (1.28 if style != "rondins" else 1.05)
    gables(b, x + grow, y + grow, top, rise, style, gable={"rondins": "bois", "colombages": "enduit", "pierre": "pierre_sombre"}[style])
    # Cheminée adossée au pignon.
    side = -1 if seed % 2 else 1
    cx = side * (x + grow + .30)
    tall = top + rise + .75
    for k in range(int(tall / .42)):
        e = .46 if k * .42 < top * .6 else .34
        j = rng.uniform(-.025, .025)
        if not ruined or k * .42 < top + rise * .45:
            box(b, cx - e + j, -.95 - e, k * .42, cx + e + j, -.95 + e, k * .42 + .40, "pierre" if k % 3 else "pierre_sombre")
    for k in range(2):
        box(b, -.8, door_front + k * .32, 0, .8, door_front + .34 + k * .32, base * (.7 - k * .35), "pierre")
    if porch:
        # L'auvent de la porte : deux poteaux, un petit pignon.
        py, pz = door_front + 1.05, base + 2.35
        mat, size, wide, thick = ROOFS[style]
        for s in (-1, 1):
            rod(b, (s * .98, py, 0), (s * .98, py, pz), .10, "colombage", sides=6)
            rod(b, (s * .98, py, pz), (s * .98, door_front - .1, pz), .07, "colombage", sides=5)
            q = [Vector((s * 1.25, s * .0 + (door_front if s > 0 else py + .25), pz - .16)), Vector((s * 1.25, py + .25 if s > 0 else door_front, pz - .16)), Vector((0, py + .25 if s > 0 else door_front, pz + .72)), Vector((0, door_front if s > 0 else py + .25, pz + .72))]
            roof(b, q, mat, size * .8, wide * .8, thick * .8)
        prism(b, [Vector((-.95, py, pz)), Vector((.95, py, pz)), Vector((0, py, pz + .60))], Vector((0, .06, 0)), "bois")
        lantern(b, .98, py + .02, base + 1.65)
    else:
        lantern(b, .85, door_front, base + 1.55)
    if tower:
        # La tour d'angle de la guilde, plus haute que tout le reste.
        tx, r = x + .35, 1.35
        th = top + rise + .7
        for k in range(int(th / .55)):
            for j in range(8):
                a0, a1 = (j + (k % 2) * .5) / 8 * math.tau, (j + 1 + (k % 2) * .5) / 8 * math.tau - .03
                e = rng.uniform(-.03, .05)
                pts = [Vector((tx + math.cos(a) * q, .55 + math.sin(a) * q, k * .55)) for a, q in ((a0, r - .3), (a0, r + e), (a1, r + e), (a1, r - .3))]
                prism(b, pts, Vector((0, 0, .53)), "pierre" if rng.random() < .75 else "roche")
        cylinder(b, tx, .55, 0, th - .1, r - .25, "pierre_sombre", segments=8)
        for z in (3.4, th - 1.35):
            box(b, tx - .26, .55 + r - .06, z, tx + .26, .55 + r + .08, z + .95, WINDOW)
            box(b, tx - .36, .55 + r - .04, z - .12, tx + .36, .55 + r + .16, z, "pierre")
            box(b, tx - .36, .55 + r - .04, z + .95, tx + .36, .55 + r + .16, z + 1.08, "pierre")
        mat = ROOFS[style][0]
        rows = 6
        for k in range(rows):
            q0, q1 = (r + .45) * (1 - k / rows), (r + .45) * (1 - (k + 1) / rows)
            for j in range(10):
                a0, a1 = (j + (k % 2) * .5) / 10 * math.tau, (j + 1 + (k % 2) * .5) / 10 * math.tau
                z = th + k * .55
                pts = [Vector((tx + math.cos(a) * q, .55 + math.sin(a) * q, zz)) for a, q, zz in ((a0, q0 + .06, z - .08), (a1, q0 + .06, z - .08), (a1, max(q1, .02), z + .55), (a0, max(q1, .02), z + .55))]
                prism(b, pts, Vector((0, 0, -.10)), mat + ("_b" if rng.random() > .75 else ""))
        rod(b, (tx, .55, th + rows * .55 - .2), (tx, .55, th + rows * .55 + 1.1), .035, "metal", sides=5)
        prism(b, [Vector((tx, .54, th + rows * .55 + 1.05)), Vector((tx + 1.1, .54, th + rows * .55 + .80)), Vector((tx, .54, th + rows * .55 + .50))], Vector((0, .03, 0)), "teinte_bleue")
        for px in (-.62, .62):
            q = px * x + (.72 if px > 0 else -.72)
            box(b, q - .30, door_front + .02, 1.25, q + .30, door_front + .07, 2.85, "teinte_bleue")
            prism(b, [Vector((q - .30, door_front + .02, 1.25)), Vector((q, door_front + .02, .85)), Vector((q + .30, door_front + .02, 1.25))], Vector((0, .05, 0)), "teinte_bleue")
            cylinder(b, q, door_front + .09, 1.95, 2.25, .15, "or", segments=8)
    if sign:
        q = -x * .30
        rod(b, (q, front, top - .55), (q, front + 1.15, top - .55), .05, "metal")
        for s in (.35, .95):
            rod(b, (q, front + s, top - .55), (q, front + s, top - .80), .012, "metal", sides=4)
        box(b, q - .04, front + .2, top - 1.45, q + .04, front + 1.1, top - .78, "bois_neuf")
        cylinder(b, q, front + .65, top - 1.30, top - .98, .17, "or", segments=8)
        for px in (-x * .62, x * .62):
            box(b, px - .9, door_front + .35, .42, px + .9, door_front + .75, .50, "bois_neuf")
            for s in (-.7, .7):
                box(b, px + s - .07, door_front + .4, 0, px + s + .07, door_front + .7, .42, "bois_neuf")
    if ruined:
        decay(b, seed, [((-side * w * .22, d * .22, top + rise * .55), 1.65), ((side * w * .45, d * .4, top + .1), 1.0), ((-side * w * .5, 0, base + 1.9), .8)], loss=.10)
        for px in (-x * .62, x * .62):
            nailed(b, px, door_front + .16, base + 1.45, .95, 1.0, rng)
        nailed(b, 0, door_front + .14, base + 1.1, 1.15, 1.5, rng)
        rod(b, (-side * w * .20, d * .30, top + .5), (-side * w * .34, d / 2 + 1.5, .1), .10, "bois_gris_b", sides=5)
        skirt(b, x + .3, y + .4, rng, 44, 1.0)
        rocks(b, [(cx + side * rng.uniform(.4, 1.2), -.95 + rng.uniform(-.8, .8), 0, rng.uniform(.14, .30)) for _ in range(7)] + [(rng.uniform(-x, x), y + rng.uniform(.6, 1.5), 0, rng.uniform(.08, .2)) for _ in range(6)], seed)
    else:
        # Des pots au pied des murs : quelqu'un vit ici.
        for px in (-x * .92, x * .92):
            cylinder(b, px, door_front + .38, 0, .34, .17, "courge", segments=8, top_radius=.22)
            for _ in range(6):
                a = rng.uniform(0, math.tau)
                rod(b, (px, door_front + .38, .3), (px + math.cos(a) * .2, door_front + .38 + math.sin(a) * .2, .72), .03, "geranium", sides=4)
                cylinder(b, px + math.cos(a) * .2, door_front + .38 + math.sin(a) * .2, .68, .77, .06, "geranium_fleur", segments=5, top_radius=.03)
    return b


def lift_last(b, start, offset):
    seen = {v for f in b.bm.faces if f[b.piece] > start for v in f.verts}
    for v in seen:
        v.co += offset


# ───────────────────────────── Flore ─────────────────────────────

def frond(b, root, a, reach, rise, drop, mat, width, parts=4, spine="fougere"):
    """Une palme : des folioles plates de part et d'autre d'une nervure qui retombe."""
    way, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
    pts = [root + way * reach * t + Vector((0, 0, rise * math.sin(t * 2.2) - drop * t * t)) for t in (k / parts for k in range(parts + 1))]
    for k, (p, q) in enumerate(zip(pts, pts[1:])):
        w0, w1 = width * math.sin((k + .35) / (parts + .4) * math.pi), width * math.sin((k + 1.2) / (parts + 1.2) * math.pi) * (0 if k == parts - 1 else 1)
        for s in (-1, 1):
            quad = [p, p + side * s * w0 - Vector((0, 0, w0 * .35)), q + side * s * w1 - Vector((0, 0, w1 * .35)), q]
            if w1 == 0:
                quad = [p, quad[1], q]
            prism(b, quad, Vector((0, 0, .025)), mat)


def fanjan(height=4.2, seed=1):
    """Le fanjan : fougère arborescente, stipe noir et mince, couronne de grandes frondes."""
    b = Builder()
    rng = random.Random(seed)
    lean = Vector((rng.uniform(-.25, .25), rng.uniform(-.25, .25), 0))
    n = 6
    for k in range(n):
        p, q = lean * (k / n) + Vector((0, 0, height * k / n)), lean * ((k + 1) / n) + Vector((0, 0, height * (k + 1) / n + .03))
        rod(b, p, q, .17 - .012 * k, "tronc", r1=.15 - .012 * k, sides=7)
    top = lean + Vector((0, 0, height))
    for ring, (count, reach, rise, drop, mat) in enumerate(((9, 2.0, .75, 1.35, "fougere"), (7, 1.5, 1.0, .7, "fougere_claire"))):
        for k in range(count):
            frond(b, top, k / count * math.tau + ring * .35 + rng.uniform(-.12, .12), reach * rng.uniform(.88, 1.1), rise, drop, mat, .34)
    for k in range(4):
        a = k / 4 * math.tau + .4
        rod(b, top, top + Vector((math.cos(a) * .16, math.sin(a) * .16, .42)), .05, "fougere_claire", r1=.06, sides=5)
    return b


def vacoa(height=2.6, seed=2, fruit=True):
    """Le vacoa : racines-échasses, tronc fourchu, touffes de longues feuilles en vis, et son pimpin."""
    b = Builder()
    rng = random.Random(seed)
    knee = Vector((0, 0, .95))
    for k in range(7):
        a = k / 7 * math.tau + rng.uniform(-.15, .15)
        rod(b, (math.cos(a) * .62, math.sin(a) * .62, 0), knee + Vector((math.cos(a) * .05, math.sin(a) * .05, rng.uniform(-.15, .2))), .055, "ecorce_claire", sides=5)
    fork = Vector((rng.uniform(-.1, .1), rng.uniform(-.1, .1), height * .62))
    rod(b, knee - Vector((0, 0, .2)), fork, .15, "ecorce_claire", r1=.12)
    for k in range(3):
        a = k / 3 * math.tau + rng.uniform(-.3, .3)
        end = fork + Vector((math.cos(a) * .72, math.sin(a) * .72, height * rng.uniform(.26, .42)))
        rod(b, fork, end, .10, "ecorce_claire", r1=.08)
        for j in range(11):
            c = j / 11 * math.tau * 2 + rng.uniform(-.1, .1)
            long, up = rng.uniform(.95, 1.25), .62 - .055 * j
            way, side = Vector((math.cos(c), math.sin(c), 0)), Vector((-math.sin(c), math.cos(c), 0))
            p, q, r = end + Vector((0, 0, .04 * j)), end + way * long * .55 + Vector((0, 0, .04 * j + up)), end + way * long + Vector((0, 0, up * .55 - .10))
            mat = "vacoa_clair" if j % 3 == 0 else "vacoa"
            prism(b, [p - side * .05, p + side * .05, q + side * .075, q - side * .075], Vector((0, 0, .025)), mat)
            prism(b, [q - side * .075, q + side * .075, r], Vector((0, 0, .025)), mat)
        if fruit and k == 0:
            cylinder(b, end.x + .22, end.y, end.z - .42, end.z - .18, .15, "pimpin", segments=8, top_radius=.19)
            cylinder(b, end.x + .22, end.y, end.z - .18, end.z - .02, .19, "pimpin", segments=8, top_radius=.08)
    return b


def crown(b, center, r, mats, rng, squash=.72, detail=1):
    ico = bmesh.new()
    bmesh.ops.create_icosphere(ico, subdivisions=detail, radius=1.0)
    for v in ico.verts:
        v.co *= rng.uniform(.82, 1.14)
    b.merge(ico, lambda f: mats[1] if f.normal.z > .55 else mats[0], lambda co: center + Vector((co.x * r, co.y * r, co.z * r * squash)))
    ico.free()


def letchi_tree(height=4.0, seed=3, fruit=True):
    """Le letchi : tronc court, houppier rond et dense, et des grappes rouges à Noël."""
    b = Builder()
    rng = random.Random(seed)
    fork = Vector((0, 0, height * .30))
    rod(b, (0, 0, 0), fork, .20, "tronc", r1=.15)
    for k in range(4):
        a = k / 4 * math.tau + rng.uniform(-.2, .2)
        end = fork + Vector((math.cos(a) * height * .22, math.sin(a) * height * .22, height * .26))
        rod(b, fork, end, .10, "tronc", r1=.05)
        crown(b, end + Vector((0, 0, .15)), height * .27, ("letchi_feuille", "letchi_clair"), rng, .8)
    crown(b, fork + Vector((0, 0, height * .50)), height * .33, ("letchi_feuille", "letchi_clair"), rng, .78, 2)
    if fruit:
        for k in range(11):
            a, z = (k % 4) / 4 * math.tau + rng.uniform(-.4, .4), height * rng.uniform(.47, .62)
            r = height * .43
            for j in range(4):
                crown(b, Vector((math.cos(a) * r + rng.uniform(-.08, .08), math.sin(a) * r + rng.uniform(-.08, .08), z - j * .085)), .075, ("letchi", "letchi"), rng, 1.0)
    return b


def tamarin_tree(height=6.0, seed=4):
    """Le tamarin des hauts : tronc couché puis relevé, branches tordues par les cyclones, feuillage en nappes."""
    b = Builder()
    rng = random.Random(seed)
    pts = [Vector((0, 0, 0)), Vector((.35, .1, height * .17)), Vector((1.0, .15, height * .30)), Vector((1.15, .05, height * .48))]
    for k, (p, q) in enumerate(zip(pts, pts[1:])):
        rod(b, p, q, .26 - .05 * k, "ecorce_claire", r1=.21 - .05 * k)
    for start, way, r in ((pts[1], (-1.5, .4, .42), .28), (pts[2], (1.3, -.7, .28), .26), (pts[3], (.8, .9, .24), .26), (pts[3], (-.9, -.5, .32), .30), (pts[3], (.1, 0, .42), .28)):
        end = start + Vector((way[0], way[1], way[2] * height * .8))
        rod(b, start, start.lerp(end, .5) + Vector((0, 0, .15)), .10, "ecorce_claire", r1=.07, sides=5)
        rod(b, start.lerp(end, .5) + Vector((0, 0, .15)), end, .07, "ecorce_claire", r1=.03, sides=5)
        crown(b, end, height * r * .72, ("tamarin", "tamarin_clair"), rng, .36, 1)
        crown(b, end + Vector((rng.uniform(-.6, .6), rng.uniform(-.6, .6), .32)), height * r * .45, ("tamarin", "tamarin_clair"), rng, .36)
    return b


def calumet(seed=5, stems=11):
    """Le calumet : le petit bambou des hauts, en touffe, nœuds marqués et plumets."""
    b = Builder()
    rng = random.Random(seed)
    for k in range(stems):
        a, r, h = rng.uniform(0, math.tau), rng.uniform(.05, .45), rng.uniform(2.4, 3.9)
        p = Vector((math.cos(a) * r, math.sin(a) * r, 0))
        bend = Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(.25, .7)
        for j in range(5):
            t0, t1 = j / 5, (j + 1) / 5
            p0, p1 = p + bend * t0 * t0 + Vector((0, 0, h * t0)), p + bend * t1 * t1 + Vector((0, 0, h * t1))
            rod(b, p0, p1, .045 - .006 * j, "calumet" if k % 3 else "calumet_vert", r1=.036 - .006 * j, sides=5)
            if j > 1:
                for s in range(4):
                    c = s / 4 * math.tau + j
                    tip = p1 + Vector((math.cos(c) * .38, math.sin(c) * .38, -.05))
                    side = Vector((-math.sin(c), math.cos(c), 0)) * .045
                    prism(b, [p1 - side, p1 + side, tip], Vector((0, 0, .015)), "calumet_vert")
    return b


# ───────────────────────────── Lieux ─────────────────────────────

def well(ruined):
    b = Builder()
    rng = random.Random(11)
    for ring in range(3):
        for k in range(10):
            if ruined and (k in (2, 3, 4) and ring > 0 or ring == 2 and k in (1, 5, 8)):
                continue
            a0, a1 = (k + ring * .5) / 10 * math.tau + .03, (k + 1 + ring * .5) / 10 * math.tau - .03
            pts = [Vector((math.cos(a) * r, math.sin(a) * r, ring * .30)) for a, r in ((a0, .85), (a0, 1.18), (a1, 1.18), (a1, .85))]
            prism(b, pts, Vector((0, 0, .29)), "pierre" if rng.random() < .7 else "pierre_sombre")
    cylinder(b, 0, 0, 0, .10 if ruined else .55, .86, "terre_noire" if ruined else "eau_vive", segments=12)
    for s in (-1, 1):
        if ruined and s > 0:
            rod(b, (1.0, .2, .9), (1.6, 1.2, .08), .09, "bois_gris_b")
            continue
        rod(b, (s * 1.0, 0, .3), (s * 1.0, 0, 2.5), .09, "bois")
    if ruined:
        rocks(b, [(rng.uniform(-.6, .6), rng.uniform(-.6, .6), .08, rng.uniform(.16, .32)) for _ in range(9)], 12)
        rocks(b, [(1.3, -.6, 0, .25), (1.6, .1, 0, .2), (.4, 1.6, 0, .28), (-.5, 1.5, 0, .18)], 13)
        rod(b, (-1.0, 0, 2.42), (.35, .5, .95), .07, "bois_gris")
        skirt(b, 1.1, 1.1, rng, 22, .85)
        return b
    rod(b, (-1.15, 0, 2.15), (1.15, 0, 2.15), .09, "bois_neuf")
    rod(b, (0, 0, 2.1), (0, 0, 1.2), .02, "toile_creme", sides=4)
    cylinder(b, 0, 0, .92, 1.22, .15, "bois", segments=8, top_radius=.19)
    rod(b, (1.15, 0, 2.15), (1.40, 0, 2.15), .035, "metal")
    rod(b, (1.40, 0, 2.15), (1.40, 0, 1.85), .035, "metal")
    for s in (-1, 1):
        roof(b, [Vector((-1.45, s * .95, 2.40)), Vector((1.45, s * .95, 2.40)), Vector((1.45, 0, 3.15)), Vector((-1.45, 0, 3.15))][::s] if s > 0 else [Vector((1.45, -.95, 2.40)), Vector((-1.45, -.95, 2.40)), Vector((-1.45, 0, 3.15)), Vector((1.45, 0, 3.15))], size=.30)
    return b


def canal(ruined):
    """Le canal qui amène l'eau : pierres debout, vanne de bois, petit pont."""
    b = Builder()
    rng = random.Random(15)
    for s in (-1, 1):
        for k in range(12):
            if ruined and (k in (4, 5, 6) or rng.random() < .15):
                continue
            x = -4.8 + k * .8
            box(b, x + .02, s * .72 - .16, 0, x + .78, s * .72 + .16, .42 + rng.uniform(-.05, .06), "pierre" if rng.random() < .7 else "pierre_sombre")
    box(b, -4.8, -.58, 0, 4.8, .58, .07 if ruined else .28, "vase" if ruined else "eau_vive")
    for s in (-1, 1):
        box(b, 3.0, s * .78 - .11, 0, 3.22, s * .78 + .11, 1.7, "bois")
    if ruined:
        rod(b, (3.1, -.8, 1.5), (2.2, 1.6, .1), .08, "bois_gris")
        rocks(b, [(rng.uniform(-1.8, 1.2), rng.uniform(-.9, .9), .02, rng.uniform(.18, .42)) for _ in range(16)], 16)
        weeds(b, [(rng.uniform(-4.6, 4.6), rng.uniform(-.5, .5)) for _ in range(22)] + [(rng.uniform(-4.8, 4.8), rng.choice((-1.1, 1.1))) for _ in range(14)], rng, .9)
        return b
    box(b, 3.0, -.95, 1.55, 3.22, .95, 1.72, "bois_neuf")
    box(b, 3.06, -.6, .30, 3.16, .6, 1.25, "bois_neuf")
    rod(b, (3.11, 0, 1.2), (3.11, 0, 2.1), .04, "metal")
    rod(b, (3.11, -.25, 2.1), (3.11, .25, 2.1), .04, "metal")
    for k in range(6):
        box(b, -2.6 + k * .26, -1.15, .46 + .05 * math.sin((k + .5) / 6 * math.pi), -2.6 + k * .26 + .23, 1.15, .54 + .05 * math.sin((k + .5) / 6 * math.pi), "bois_neuf")
    for x, y in ((-4.2, 1.1), (-1.2, -1.15), (.8, 1.15), (4.3, -1.1), (1.9, -1.2)):
        for k in range(6):
            frond(b, Vector((x, y, 0)), k / 6 * math.tau + x, .55, .42, .25, "fougere_claire" if k % 2 else "fougere", .12, 3)
    return b


def signgate(ruined):
    """L'entrée du village : deux poteaux, une traverse, une enseigne, et le chemin dégagé."""
    b = Builder()
    rng = random.Random(21)
    if ruined:
        rod(b, (-2.9, 0, 0), (-2.7, .1, 3.2), .17, "bois_gris_b")
        rod(b, (2.9, 0, 0), (3.6, .3, 1.7), .17, "bois_gris_b", r1=.10)
        # L'arbre tombé en travers.
        rod(b, (-3.4, 1.6, .45), (1.6, .2, .55), .42, "tronc", r1=.30, sides=9)
        rod(b, (1.6, .2, .55), (4.4, -.8, .40), .30, "tronc", r1=.12, sides=8)
        for x, y, z, dx, dy, dz in ((-.6, .85, .6, .5, 1.2, 1.4), (.9, .4, .6, .4, -1.3, 1.2), (2.4, -.1, .5, .9, .9, 1.3), (3.2, -.4, .5, .3, -1.0, .9), (1.6, .2, .6, -.2, .5, 1.7)):
            rod(b, (x, y, z), (x + dx, y + dy, z + dz), .10, "tronc", r1=.03, sides=5)
        rod(b, (-2.3, -.9, .10), (1.0, -1.5, .12), .13, "bois_gris")
        prism(b, [Vector((-1.2, -1.9, .05)), Vector((.4, -2.2, .05)), Vector((.5, -1.7, .10)), Vector((-1.1, -1.4, .10))], Vector((0, 0, .07)), "sale")
        weeds(b, [(rng.uniform(-3.6, 3.8), rng.uniform(-1.6, 2.0)) for _ in range(30)], rng, .9)
        return b
    for s in (-1, 1):
        box(b, s * 2.9 - .32, -.32, 0, s * 2.9 + .32, .32, .5, "pierre")
        rod(b, (s * 2.9, 0, .4), (s * 2.9, 0, 3.6), .15, "bois")
        rod(b, (s * 2.9, 0, 2.7), (s * 2.1, 0, 3.4), .07, "bois")
    box(b, -3.5, -.12, 3.4, 3.5, .12, 3.64, "bois_neuf")
    for s in (-1, 1):
        rod(b, (s * .95, .02, 3.4), (s * .95, .02, 3.0), .02, "metal", sides=4)
    box(b, -1.25, -.04, 2.35, 1.25, .06, 3.02, "bois")
    box(b, -1.33, -.06, 2.28, 1.33, .02, 2.36, "colombage")
    box(b, -1.33, -.06, 3.0, 1.33, .02, 3.08, "colombage")
    for s in (-1, 1):
        lantern(b, s * 2.35, .05, 2.85)
    for s in (-1, 1):
        for k in range(6):
            frond(b, Vector((s * 2.9, .55, 0)), k / 6 * math.tau, .75, .5, .25, "fougere_claire" if k % 2 else "fougere", .15, 3)
    return b


def shed(b, x, y, h, rise, posts="bois", size=.42):
    """Un grand abri ouvert : poteaux, sablières, toit à deux pans."""
    for px in (-x, 0, x):
        for py in (-y, y):
            box(b, px - .22, py - .22, 0, px + .22, py + .22, .28, "pierre")
            box(b, px - .11, py - .11, .2, px + .11, py + .11, h, posts)
            rod(b, (px, py, h - .8), (px, py * .62, h), .055, posts, sides=4)
        rod(b, (px, -y, h + .05), (px, y, h + .05), .08, posts, sides=5)
        rod(b, (px, 0, h), (px, 0, h + rise), .07, posts, sides=5)
    for py in (-y, y):
        box(b, -x - .3, py - .10, h - .05, x + .3, py + .10, h + .13, posts)
    roof(b, [Vector((x + .5, y + .5, h)), Vector((-x - .5, y + .5, h)), Vector((-x - .5, 0, h + rise + .2)), Vector((x + .5, 0, h + rise + .2))], size=size)
    roof(b, [Vector((-x - .5, -y - .5, h)), Vector((x + .5, -y - .5, h)), Vector((x + .5, 0, h + rise + .2)), Vector((-x - .5, 0, h + rise + .2))], size=size)


def sawmill(ruined):
    """La scierie : la grande lame, le chariot, la bille engagée, les planches empilées."""
    b = Builder()
    rng = random.Random(25)
    shed(b, 3.6, 2.2, 3.0, 1.5)
    box(b, -3.0, -.55, .55, 3.0, .55, .75, "bois")
    for x in (-2.6, 0, 2.6):
        for s in (-1, 1):
            rod(b, (x, s * .5, 0), (x, s * .35, .6), .08, "bois", sides=5)
    n = 14
    blade = []
    for k in range(n * 2):
        a, r = k / (n * 2) * math.tau, .98 if k % 2 else .84
        blade.append(Vector((.3 + math.cos(a) * r, -.02, .80 + math.sin(a) * r)))
    prism(b, blade, Vector((0, .04, 0)), "metal")
    rod(b, (-2.7, .28, 1.02), (.1, .28, 1.02), .26, "tronc", sides=9)
    cylinder_x = Vector((.12, .28, 1.02))
    rod(b, cylinder_x, cylinder_x + Vector((.03, 0, 0)), .25, "coupe", sides=9)
    if ruined:
        decay(b, 26, [((2.6, 1.2, 3.6), 2.0), ((-1.5, -1.6, 3.8), 1.4)], loss=.12)
        rod(b, (2.4, 1.0, 3.2), (3.1, 3.0, .1), .11, "bois_gris_b")
        skirt(b, 3.9, 2.5, rng, 44, 1.0)
        return b
    planks(b, 2.4, -1.35, 0, 2.6, .9, 6, rng)
    planks(b, -4.9, 0, 0, 2.6, .9, 8, rng, along=False)
    for x, z in ((4.6, .26), (5.15, .26), (4.88, .72)):
        rod(b, (x, -1.7, z), (x, 1.5, z), .26, "tronc", sides=9)
        rod(b, (x, 1.5, z), (x, 1.53, z), .25, "coupe", sides=9)
    for _ in range(26):
        x, y = rng.uniform(-.8, 1.6), rng.uniform(.6, 1.6)
        box(b, x, y, 0, x + .12, y + .05, .03, "coupe")
    return b


def forge(ruined):
    b = Builder()
    rng = random.Random(31)
    shed(b, 2.7, 2.0, 2.9, 1.3)
    vivant.wall(b, -2.7, 2.7, -2.2, -1.85, [2.4] * 6 if not ruined else [2.3, 1.9, .9, .5, 1.3, 1.8], rng)
    box(b, -2.2, -1.75, 0, -.4, -.55, .95, "pierre_sombre")
    box(b, -1.9, -1.5, .95, -.7, -.8, 1.02, "braise")
    if ruined:
        b.bm.verts.ensure_lookup_table()
    box(b, -1.95, -2.05, .95, -.65, -1.45, 4.9 if not ruined else 3.3, "pierre")
    # L'enclume sur son billot.
    cylinder(b, .7, .1, 0, .55, .30, "tronc", segments=8)
    box(b, .42, -.02, .55, .98, .22, .66, "metal")
    box(b, .55, .02, .66, .85, .18, .78, "metal")
    box(b, .30, -.05, .78, 1.10, .25, .94, "metal")
    cylinder(b, 1.75, -1.0, 0, .75, .38, "bois", segments=10)
    cylinder(b, 1.75, -1.0, .70, .73, .34, "eau_vive", segments=10)
    if ruined:
        decay(b, 32, [((1.6, .8, 3.5), 1.7), ((-1.8, 1.4, 3.3), 1.1)], loss=.12)
        rocks(b, [(rng.uniform(-1.2, 1.4), rng.uniform(-1.9, -1.0), 0, rng.uniform(.15, .3)) for _ in range(10)], 33)
        rod(b, (1.5, .6, 3.0), (2.4, 2.4, .1), .10, "bois_gris_b")
        skirt(b, 2.9, 2.3, rng, 34, .9)
        return b
    box(b, -2.45, 1.95, 1.9, -2.35, 2.05, 2.0, "metal")
    for k, x in enumerate((-2.1, -1.75, -1.4)):
        rod(b, (x, -1.83, 1.3), (x, -1.83, 2.0), .025, "metal", sides=4)
        box(b, x - .10, -1.86, 1.95, x + .10, -1.80, 2.08, "metal")
    return b


def market(ruined):
    """La halle : poteaux, grand toit, étals pleins de paniers."""
    b = Builder()
    rng = random.Random(51)
    shed(b, 3.8, 2.4, 2.9, 1.5)
    for x in (-2.3, 2.3):
        box(b, x - 1.2, -.55, .78, x + 1.2, .55, .88, "bois")
        for dx in (-1.05, 1.05):
            box(b, x + dx - .07, -.45, 0, x + dx + .07, .45, .78, "bois")
    if ruined:
        decay(b, 52, [((-2.4, .9, 3.6), 2.0), ((2.9, -1.5, 3.4), 1.3)], loss=.13)
        rod(b, (-2.2, .4, 3.2), (-3.4, 2.9, .1), .11, "bois_gris_b")
        skirt(b, 4.1, 2.7, rng, 46, .95)
        return b
    goods = ("letchi", "courge", "vacoa_clair", "epi", "fleur_jaune", "chou")
    for x in (-3.0, -2.3, -1.6, 1.6, 2.3, 3.0):
        for y in (-.24, .26):
            mat = rng.choice(goods)
            cylinder(b, x, y, .88, 1.04, .20, "osier", segments=8, top_radius=.27)
            for _ in range(8):
                a, r = rng.uniform(0, math.tau), rng.uniform(0, .17)
                crown(b, Vector((x + math.cos(a) * r, y + math.sin(a) * r, 1.06 + rng.uniform(0, .07))), .075, (mat, mat), rng, .9)
    for x, y in ((-3.6, 1.6), (0, -1.7), (3.5, 1.5)):
        for j in range(2):
            crown(b, Vector((x + j * .45, y, .28)), .36, ("toile_creme", "toile_creme"), rng, .8)
    return b


def vanilla(ruined):
    """L'ombrière à vanille : lianes sur leurs tuteurs, à l'ombre d'un treillis."""
    b = Builder()
    rng = random.Random(71)
    x, y, h = 3.6, 2.4, 2.5
    for px in (-x, -x / 3, x / 3, x):
        for py in (-y, 0, y):
            rod(b, (px, py, 0), (px + rng.uniform(-.04, .04), py, h), .07, "bois")
    for py in (-y, 0, y):
        rod(b, (-x - .2, py, h), (x + .2, py, h), .06, "bois")
    for k in range(17):
        px = -x + k * (2 * x) / 16
        box(b, px - .10, -y - .3, h + .05, px + .10, y + .3, h + .09, "calumet" if not ruined else "bois")
    for px in (-2.4, 0, 2.4):
        for py in (-1.2, 1.2):
            for k in range(3):
                qx = px + (k - 1) * .75
                rod(b, (qx, py, 0), (qx, py, 1.75), .065, "tronc", sides=5)
                if ruined:
                    if rng.random() < .5:
                        rod(b, (qx, py, .2), (qx + .25, py + .1, 1.2), .02, "paille_morte", sides=4)
                    continue
                last = Vector((qx + .1, py, .05))
                for j in range(1, 10):
                    a = j * 1.15
                    q = Vector((qx + math.cos(a) * .11, py + math.sin(a) * .11, .05 + j * .185))
                    rod(b, last, q, .028, "vanille", sides=4)
                    way = Vector((math.cos(a), math.sin(a), .25))
                    side = Vector((-math.sin(a), math.cos(a), 0)) * .055
                    prism(b, [q - side * .4, q + way * .13 - side, q + way * .27, q + way * .13 + side, q + side * .4], Vector((0, 0, .02)), "vanille")
                    last = q
                for j in range(4):
                    a, z = rng.uniform(0, math.tau), rng.uniform(.8, 1.6)
                    p = Vector((qx + math.cos(a) * .15, py + math.sin(a) * .15, z))
                    rod(b, p, p + Vector((math.cos(a) * .05, math.sin(a) * .05, -.26)), .022, "gousse", sides=4)
                cylinder(b, qx - .12, py + .12, 1.60, 1.70, .03, "fleur_vanille", segments=5, top_radius=.10)
    if ruined:
        decay(b, 72, [((1.8, .8, 2.5), 1.6), ((-2.6, -1.4, 2.5), 1.2)], loss=.2, lean=.08)
        weeds(b, [(rng.uniform(-x, x), rng.uniform(-y, y)) for _ in range(60)], rng, .95)
    return b


def still(ruined):
    """L'alambic à géranium : la cuve de cuivre, le col de cygne, le serpentin, et les fagots de feuilles."""
    b = Builder()
    rng = random.Random(75)
    shed(b, 2.6, 1.9, 3.1, 1.2)
    vivant.wall(b, -1.9, .1, -.85, .85, [.55], rng)
    box(b, -1.5, .80, .10, -.3, .90, .42, "braise")
    for (r0, z0), (r1, z1) in zip(((.72, .55), (.78, 1.25), (.66, 1.75), (.30, 2.05)), ((.78, 1.25), (.66, 1.75), (.30, 2.05), (.16, 2.45))):
        cylinder(b, -.9, 0, z0, z1, r0, "cuivre", segments=12, top_radius=r1)
    neck = [Vector((-.9, 0, 2.42)), Vector((-.6, 0, 2.72)), Vector((.1, 0, 2.66)), Vector((.9, 0, 2.1)), Vector((1.35, 0, 1.45))]
    for p, q in zip(neck, neck[1:]):
        rod(b, p, q, .10, "cuivre", r1=.08)
    cylinder(b, 1.45, 0, 0, 1.45, .52, "bois", segments=11, top_radius=.56)
    for z in (.25, 1.15):
        cylinder(b, 1.45, 0, z, z + .08, .57, "metal", segments=11)
    cylinder(b, 1.45, 0, 1.40, 1.43, .50, "eau_vive", segments=11)
    rod(b, (1.45, .5, .35), (1.45, .85, .30), .03, "cuivre")
    cylinder(b, 1.45, .95, 0, .30, .10, "verre_serre" if "verre_serre" in decor.PALETTE else "vitre", segments=8, top_radius=.06)
    if ruined:
        decay(b, 76, [((1.5, 1.0, 3.6), 1.7), ((-1.7, -1.2, 3.5), 1.1)], loss=.12)
        rod(b, (1.2, .9, 3.2), (2.3, 2.5, .1), .10, "bois_gris_b")
        skirt(b, 2.8, 2.1, rng, 36, .95)
        return b
    for x, y in ((-2.1, 1.4), (-1.5, 1.6), (2.3, 1.3)):
        for _ in range(16):
            a = rng.uniform(0, math.tau)
            rod(b, (x, y, .05), (x + math.cos(a) * .32, y + math.sin(a) * .32, rng.uniform(.35, .6)), .035, "geranium", sides=4)
        for _ in range(5):
            cylinder(b, x + rng.uniform(-.25, .25), y + rng.uniform(-.25, .25), .52, .60, .05, "geranium_fleur", segments=5, top_radius=.02)
    return b


def geranium_field(ruined):
    b = Builder()
    rng = random.Random(77)
    for row in range(5):
        y = -2.0 + row
        box(b, -3.4, y - .30, 0, 3.4, y + .30, .13 if not ruined else .07, "terre_noire")
        for k in range(12):
            x = -3.1 + k * .56
            if ruined:
                if rng.random() < .35:
                    rod(b, (x, y, .05), (x + rng.uniform(-.2, .2), y, rng.uniform(.2, .45)), .025, "paille_morte", sides=4)
                continue
            for _ in range(5):
                a = rng.uniform(0, math.tau)
                rod(b, (x, y, .1), (x + math.cos(a) * .20, y + math.sin(a) * .20, rng.uniform(.32, .52)), .045, "geranium", r1=.07, sides=4)
            if rng.random() < .6:
                cylinder(b, x + rng.uniform(-.1, .1), y + rng.uniform(-.1, .1), .48, .58, .05, "geranium_fleur", segments=5, top_radius=.07)
    if ruined:
        weeds(b, [(rng.uniform(-3.4, 3.4), rng.uniform(-2.3, 2.3)) for _ in range(46)], rng, .9)
    return b


def orchard(ruined):
    b = Builder()
    rng = random.Random(81)
    for k, (x, y) in enumerate(((-2.7, 1.2), (2.6, 1.5), (0, -2.0))):
        t = letchi_tree(3.4 + .3 * k, 82 + k) if not ruined else Builder()
        if ruined:
            decor.add_broadleaf(t, Vector((0, 0, 0)), 3.6 + .3 * k, random.Random(90 + k), leaves=False)
        bm = t.bm
        mats = t.materials
        b.merge(bm, lambda f, mats=mats: mats[f.material_index], lambda co, x=x, y=y: co + Vector((x, y, 0)))
        bm.free()
    if ruined:
        for f in b.bm.faces:
            if b.materials[f.material_index] == "tronc":
                f.material_index = b.slot("bois_gris_b")
        weeds(b, [(rng.uniform(-3.8, 3.8), rng.uniform(-3.2, 2.8)) for _ in range(50)], rng, 1.0)
        rod(b, (-1.6, -.4, .1), (1.2, .5, .14), .09, "bois_gris")
        return b
    for x, y in ((-1.2, .6), (1.3, .2)):
        cylinder(b, x, y, 0, .32, .28, "osier", segments=9, top_radius=.38)
        for _ in range(12):
            a, r = rng.uniform(0, math.tau), rng.uniform(0, .26)
            crown(b, Vector((x + math.cos(a) * r, y + math.sin(a) * r, .33 + rng.uniform(0, .08))), .08, ("letchi", "letchi"), rng, 1)
    rod(b, (-2.1, 1.5, 0), (-2.5, 1.35, 2.4), .035, "bois_neuf")
    rod(b, (-1.75, 1.75, 0), (-2.2, 1.6, 2.4), .035, "bois_neuf")
    for k in range(6):
        t = (k + .7) / 6.8
        rod(b, (-2.1 - .4 * t, 1.5 - .15 * t, 2.4 * t), (-1.75 - .45 * t, 1.75 - .15 * t, 2.4 * t), .025, "bois_neuf", sides=4)
    return b


def weaving(ruined):
    """La vannerie : feuilles de vacoa mises à sécher, tresses, paniers et nattes."""
    b = Builder()
    rng = random.Random(85)
    shed(b, 3.0, 2.0, 2.8, 1.3)
    for s in (-1, 1):
        rod(b, (s * 2.7, 1.6, 1.9), (s * 2.7, -1.6, 1.9), .04, "bois", sides=5)
    rod(b, (-2.7, .9, 2.15), (2.7, .9, 2.15), .04, "bois", sides=5)
    if ruined:
        decay(b, 86, [((-1.8, .8, 3.4), 1.8), ((2.2, -1.2, 3.3), 1.2)], loss=.13)
        rod(b, (-1.6, .7, 3.0), (-2.6, 2.6, .1), .10, "bois_gris_b")
        skirt(b, 3.2, 2.2, rng, 40, .95)
        return b
    for k in range(22):
        x = -2.5 + k * .235
        w = rng.uniform(.04, .07)
        box(b, x - w, .87, rng.uniform(.75, 1.05), x + w, .90, 2.17, rng.choice(("vacoa_clair", "epi", "paille_morte")))
    for x, y, s in ((-1.9, -.7, .42), (-1.0, -1.0, .32), (-1.4, .1, .26), (1.9, -.8, .38)):
        for j in range(4):
            cylinder(b, x, y, j * s * .35, (j + 1) * s * .35, s * (.72 + .07 * j), "epi" if j % 2 else "osier", segments=10, top_radius=s * (.79 + .07 * j))
        rod(b, (x - s * .9, y, s * 1.35), (x, y, s * 2.2), .025, "osier", sides=4)
        rod(b, (x, y, s * 2.2), (x + s * .9, y, s * 1.35), .025, "osier", sides=4)
    for i in range(5):
        for j in range(4):
            box(b, .2 + i * .3, -.6 + j * .3, 0, .49 + i * .3, -.31 + j * .3, .03, "epi" if (i + j) % 2 else "vacoa_clair")
    return b


def quarry(ruined):
    """La carrière de basalte : front de taille, chèvre de levage, blocs équarris."""
    b = Builder()
    rng = random.Random(91)
    for k in range(11):
        x = -3.4 + k * .68
        h = 2.3 + .9 * math.sin(k * .7) + rng.uniform(-.2, .3)
        for j in range(2):
            y = -2.1 - j * .62 + (.3 if k % 2 else 0)
            cylinder(b, x, y, 0, h + j * .8, .40, "roche_sombre" if (k + j) % 3 else "roche", segments=6)
    if ruined:
        rocks(b, [(rng.uniform(-3, 3), rng.uniform(-1.3, .9), 0, rng.uniform(.25, .75)) for _ in range(20)], 92)
        rod(b, (-1.4, -.2, .9), (1.5, 1.4, .1), .10, "bois_gris_b")
        weeds(b, [(rng.uniform(-3.4, 3.4), rng.uniform(-1.2, 1.6)) for _ in range(34)], rng, .85)
        return b
    apex = Vector((1.5, -.1, 3.5))
    for x, y in ((.4, .9), (2.6, .9), (1.5, -1.5)):
        rod(b, (x, y, 0), apex, .09, "bois_neuf")
    rod(b, apex, apex - Vector((0, 0, 1.7)), .02, "toile_creme", sides=4)
    box(b, 1.1, -.45, 1.15, 1.9, .25, 1.75, "roche")
    for x, y, z in ((-2.4, .3, 0), (-1.5, .35, 0), (-2.0, .32, .5), (-2.5, 1.2, 0)):
        box(b, x - .42, y - .30, z, x + .42, y + .30, z + .49, "roche" if z else "roche_sombre")
    rod(b, (-.7, .9, .05), (-.4, .1, 1.0), .035, "bois", sides=5)
    box(b, -.62, -.02, .92, -.18, .14, 1.12, "metal")
    return b


def tower(ruined):
    """La tour de guet : quatre poteaux, une plate-forme, un toit pointu, la lanterne."""
    b = Builder()
    rng = random.Random(95)
    top = 5.2
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(b, sx * 1.35 - .28, sy * 1.35 - .28, 0, sx * 1.35 + .28, sy * 1.35 + .28, .4, "pierre")
            rod(b, (sx * 1.35, sy * 1.35, .3), (sx * 1.0, sy * 1.0, top + 2.0), .12, "bois")
    for z, w in ((1.8, 1.30), (3.5, 1.18)):
        for s in (-1, 1):
            rod(b, (-w, s * w, z - .7), (w, s * w, z + .7), .05, "bois", sides=5)
            rod(b, (s * w, -w, z + .7), (s * w, w, z - .7), .05, "bois", sides=5)
    for k in range(7):
        box(b, -1.5 + k * .43, -1.5, top, -1.09 + k * .43, 1.5, top + .10, "bois")
    for s in (-1, 1):
        box(b, -1.45, s * 1.42 - .04, top + .9, 1.45, s * 1.42 + .04, top + 1.0, "bois")
        box(b, s * 1.42 - .04, -1.45, top + .9, s * 1.42 + .04, 1.45, top + 1.0, "bois")
        for k in range(6):
            box(b, -1.3 + k * .5, s * 1.42 - .03, top + .1, -1.2 + k * .5, s * 1.42 + .03, top + .9, "bois")
    start = b.pieces
    hip(b, 1.7, 1.7, 0, 1.6, .02)
    lift_last(b, start, Vector((0, 0, top + 2.0)))
    for s in (-.25, .25):
        rod(b, (s, 2.6, 0), (s, 1.5, top + .2), .045, "bois", sides=5)
    for k in range(12):
        t = (k + .6) / 12.4
        rod(b, (-.25, 2.6 - 1.1 * t, (top + .2) * t), (.25, 2.6 - 1.1 * t, (top + .2) * t), .03, "bois", sides=4)
    if ruined:
        decay(b, 96, [((.9, .6, top + 2.6), 1.6), ((-1.0, 1.2, top + .4), 1.0), ((0, 2.1, 3.2), 1.1)], loss=.15, lean=.05)
        skirt(b, 1.6, 1.6, rng, 26, 1.0)
        return b
    cylinder(b, 0, 0, top + 1.45, top + 1.8, .16, "lueur", segments=8)
    cylinder(b, 0, 0, top + 1.8, top + 1.95, .20, "metal", segments=8, top_radius=.04)
    return b


def terrace(ruined):
    """Les murets : trois terrasses de pierre sèche, leurs cultures."""
    b = Builder()
    rng = random.Random(97)
    for k in range(3):
        y, h = 1.6 - k * 1.7, .55 + k * .5
        heights = [h] * 9 if not ruined else [h * rng.choice((1, .8, .35, 0, .6)) for _ in range(9)]
        vivant.wall(b, -4.2, 4.2, y, y + .38, heights, rng)
        box(b, -4.1, y - 1.32, 0, 4.1, y, h - .10 if not ruined else h * .45, "terre_noire" if not ruined else "terre")
        for j in range(10):
            x = -3.7 + j * .82
            z = h - .12
            if ruined:
                continue
            if k == 1:
                crown(b, Vector((x, y - .65, z + .16)), .24, ("chou", "feuillu_clair"), rng, .75)
            else:
                for _ in range(5):
                    a = rng.uniform(0, math.tau)
                    rod(b, (x, y - .65, z), (x + math.cos(a) * .18, y - .65 + math.sin(a) * .18, z + rng.uniform(.4, .75)), .025, "epi" if k else "vacoa_clair", sides=4)
    if ruined:
        rocks(b, [(rng.uniform(-4, 4), 2.2 + rng.uniform(0, .8), 0, rng.uniform(.14, .32)) for _ in range(14)], 98)
        weeds(b, [(rng.uniform(-4, 4), rng.uniform(-3.0, 2.4)) for _ in range(50)], rng, .9)
    return b


def cart_broken():
    """La charrette qu'on n'a pas pu emmener."""
    b = Builder()
    rng = random.Random(99)
    for k in range(5):
        prism(b, [Vector((-1.4, -.6 + k * .26, .35)), Vector((1.3, -.6 + k * .26, .75)), Vector((1.3, -.38 + k * .26, .75)), Vector((-1.4, -.38 + k * .26, .35))], Vector((0, 0, .06)), "bois_gris")
    for s in (-1, 1):
        rod(b, (-1.4, s * .62, .55), (1.3, s * .66, 1.05), .05, "bois_gris_b", sides=5)
        rod(b, (1.2, s * .45, .75), (2.7, s * .4, .08), .05, "bois_gris_b", sides=5)
    for x, y, tilt in ((.5, .95, 0), (-1.5, -1.3, 1)):
        for k in range(10):
            a0, a1 = k / 10 * math.tau, (k + 1) / 10 * math.tau
            if tilt:
                p, q = (x + math.cos(a0) * .52, y + math.sin(a0) * .52, .08), (x + math.cos(a1) * .52, y + math.sin(a1) * .52, .08)
            else:
                p, q = (x + math.cos(a0) * .52, y, .52 + math.sin(a0) * .52), (x + math.cos(a1) * .52, y, .52 + math.sin(a1) * .52)
            rod(b, p, q, .05, "bois_gris_b", sides=4)
            if k % 2 == 0:
                rod(b, (x, y, .08) if tilt else (x, y, .52), p, .03, "bois_gris", sides=4)
    weeds(b, [(rng.uniform(-1.8, 2.2), rng.uniform(-1.1, 1.2)) for _ in range(18)], rng, .8)
    return b


def fence_broken():
    b = Builder()
    rng = random.Random(100)
    for k, (h, dx) in enumerate(((1.0, .1), (.55, -.25), (.95, .05), (.7, .3))):
        rod(b, (-2.1 + k * 1.4, 0, 0), (-2.1 + k * 1.4 + dx, .1, h), .07, "bois_gris_b", sides=5)
    rod(b, (-2.05, 0, .75), (-.85, .05, .25), .045, "bois_gris", sides=4)
    rod(b, (.7, .02, .75), (2.0, .3, .06), .045, "bois_gris", sides=4)
    weeds(b, [(rng.uniform(-2.3, 2.4), rng.uniform(-.3, .3)) for _ in range(16)], rng, .8)
    return b


def fence_kept():
    """La barrière d'un village où l'on vit : piquets, branches tressées, et des fleurs au pied."""
    b = Builder()
    rng = random.Random(101)
    for k in range(6):
        rod(b, (-2.1 + k * .84, 0, 0), (-2.1 + k * .84, 0, 1.02 + rng.uniform(-.05, .06)), .06, "colombage", r1=.045, sides=6)
    for row in range(6):
        for k in range(5):
            s = .07 if (k + row) % 2 else -.07
            x = -2.1 + k * .84
            z = .14 + row * .14 + rng.uniform(-.015, .015)
            rod(b, (x - .06, -s, z), (x + .90, s, z + rng.uniform(-.02, .02)), .038, "bois_neuf" if rng.random() < .5 else "bois", sides=5)
    for _ in range(9):
        x = rng.uniform(-2.1, 2.1)
        rod(b, (x, .25, 0), (x, .27, .42), .02, "geranium", sides=4)
        cylinder(b, x, .27, .40, .48, .05, rng.choice(("geranium_fleur", "fleur_jaune", "fleur_blanche")), segments=5, top_radius=.09)
    return b


def laundry():
    """Du linge qui sèche : le signe le plus sûr qu'il y a du monde."""
    b = Builder()
    for x in (-2.2, 2.2):
        rod(b, (x, 0, 0), (x, 0, 2.1), .06, "bois_neuf")
    pts = [Vector((-2.2 + k * .55, 0, 2.0 - .16 * math.sin(k / 8 * math.pi))) for k in range(9)]
    for p, q in zip(pts, pts[1:]):
        rod(b, p, q, .012, "toile_creme", sides=4)
    for x, w, h, mat in ((-1.6, .55, .8, "toile_creme"), (-.8, .42, .6, "teinte_bleue"), (0, .7, 1.0, "teinte_ocre"), (.85, .45, .65, "toile_rouge"), (1.5, .4, .75, "toile_creme")):
        prism(b, [Vector((x - w / 2, 0, 1.88)), Vector((x + w / 2, 0, 1.88)), Vector((x + w / 2, .10, 1.88 - h)), Vector((x - w / 2, .05, 1.88 - h * .96))], Vector((0, .025, 0)), mat)
    return b


def notice():
    """La porte sortie de ses gonds où l'on cloue ce dont on a besoin."""
    b = Builder()
    rng = random.Random(103)
    for s in (-1, 1):
        rod(b, (s * .62, -.12, 0), (s * .60, -.05, 2.35), .08, "bois_gris_b", sides=5)
    for k in range(4):
        box(b, -.56 + k * .28, 0, .18, -.30 + k * .28, .07, 2.25, "bois" if k % 2 else "bois_gris")
    for z in (.5, 1.85):
        box(b, -.58, .07, z, .58, .11, z + .12, "bois_gris_b")
    for x, z, w, h in ((-.27, 1.40, .30, .38), (.18, 1.52, .26, .30), (.08, 1.02, .34, .36), (-.30, .88, .24, .28)):
        t = rng.uniform(-.05, .05)
        prism(b, [Vector((x - w / 2, .12, z - h / 2 + t)), Vector((x + w / 2, .12, z - h / 2 - t)), Vector((x + w / 2 + t, .12, z + h / 2 - t)), Vector((x - w / 2 + t, .12, z + h / 2 + t))], Vector((0, .012, 0)), "papier_v")
    return b


def both(name, build):
    return {name + "_ruin": lambda: build(True), name: lambda: build(False)}


HOUSES = {}
for tag, style, k in (("wood", "rondins", 0), ("vale", "colombages", 10), ("stone", "pierre", 20)):
    for name, options in (("a", dict(w=6.0, d=4.4)), ("b", dict(w=5.2, d=4.8, porch=False)), ("inn", dict(w=8.6, d=5.2, floors=2, sign=True)), ("guild", dict(w=8.0, d=5.4, floors=2, tower=True))):
        k += 1
        HOUSES.update(both(f"{tag}_{name}", lambda r, style=style, k=k, o=options: house(style, r, k, **o)))

MODELS = {
    **HOUSES,
    **both("market", market), **both("forge", forge), **both("sawmill", sawmill), **both("well", well), **both("canal", canal), **both("entry", signgate),
    **both("vanilla", vanilla), **both("still", still), **both("geranium", geranium_field), **both("orchard", orchard), **both("weaving", weaving), **both("quarry", quarry), **both("tower", tower), **both("terrace", terrace),
    "cart_broken": cart_broken, "fence_broken": fence_broken, "fence_kept": fence_kept, "laundry": laundry, "notice": notice,
    "fanjan": fanjan, "fanjan_b": lambda: fanjan(2.7, 7), "vacoa": vacoa, "vacoa_b": lambda: vacoa(2.1, 8, False), "letchi_tree": letchi_tree, "tamarin_tree": tamarin_tree, "tamarin_tree_b": lambda: tamarin_tree(4.6, 9), "calumet": calumet,
}


if __name__ == "__main__":
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, build in MODELS.items():
        if only and not any(name == o or name == o + "_ruin" for o in only):
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build().finish(name)
        decor.export(obj, os.path.join(OUT, name + ".glb"))
