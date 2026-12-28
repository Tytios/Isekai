"""Socle commun des générateurs de personnages, créatures et objets (Blender, sans interface).

Contient la palette, la classe Mesh (maillage low poly fait de tubes à facettes, poids d'os
inclus), l'export glTF et les rendus de contrôle. Les modèles sont originaux ; seules les
animations (et donc les squelettes qu'elles pilotent) viennent des packs CC0.

Repère Blender : Z vers le haut, l'avant du personnage est -Y, sa gauche est +X.
"""
import math
import os

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc

FPS = 30

# Couleurs : tissus et cuirs sombres, peaux naturelles ; l'accent lumineux est le « Bleu d'éveil »
# de la charte (#3FA9FF), l'améthyste (#8A5CFF) étant réservée à ce qui est rare ou menaçant.
PALETTE = {
    "peau": (0.46, 0.26, 0.17), "peau_claire": (0.55, 0.35, 0.26), "peau_halee": (0.30, 0.145, 0.085),
    "bouche": (0.36, 0.15, 0.11), "oeil": (0.75, 0.78, 0.80), "nuit": (0.012, 0.016, 0.032),
    "cheveux_bruns": (0.055, 0.030, 0.020), "cheveux_noirs": (0.014, 0.014, 0.024), "cheveux_blonds": (0.30, 0.18, 0.065),
    "cheveux_argent": (0.36, 0.39, 0.46), "cheveux_roux": (0.30, 0.075, 0.025), "cheveux_gris": (0.26, 0.25, 0.25),
    "cuir": (0.115, 0.058, 0.030), "cuir_sombre": (0.060, 0.034, 0.024), "cuir_clair": (0.20, 0.110, 0.052),
    "tunique": (0.082, 0.050, 0.034), "lin": (0.24, 0.205, 0.150), "tablier": (0.34, 0.30, 0.235), "paille": (0.330, 0.240, 0.115),
    "ardoise": (0.075, 0.095, 0.120), "marine": (0.022, 0.045, 0.120), "bleu_nuit": (0.012, 0.022, 0.060), "anthracite": (0.030, 0.034, 0.046),
    "violet_sombre": (0.060, 0.028, 0.110), "vert_sombre": (0.030, 0.075, 0.048), "ocre": (0.22, 0.120, 0.040),
    "bordeaux": (0.16, 0.022, 0.030), "fourrure": (0.095, 0.068, 0.050), "fourrure_claire": (0.21, 0.17, 0.135),
    "acier": (0.36, 0.40, 0.47), "acier_sombre": (0.10, 0.115, 0.145), "or": (0.62, 0.40, 0.11), "bois": (0.20, 0.105, 0.045),
    "bois_clair": (0.36, 0.21, 0.09), "corde": (0.55, 0.48, 0.34),
    "mana": (0.05, 0.40, 1.00), "mana_violet": (0.26, 0.10, 1.00), "poison": (0.55, 0.08, 1.00), "braise": (1.0, 0.09, 0.05), "seve": (0.16, 1.00, 0.30),
    "loup": (0.075, 0.085, 0.110), "loup_clair": (0.20, 0.22, 0.27), "loup_noir": (0.018, 0.018, 0.028), "croc": (0.70, 0.66, 0.56),
    "robe": (0.155, 0.125, 0.120), "robe_claire": (0.42, 0.40, 0.40),
    "peau_gobelin": (0.115, 0.190, 0.050), "peau_gobelin_sombre": (0.070, 0.130, 0.050), "os": (0.52, 0.48, 0.38), "os_sombre": (0.27, 0.24, 0.18),
    "rouille": (0.20, 0.085, 0.040), "pierre": (0.150, 0.160, 0.175), "pierre_claire": (0.255, 0.265, 0.280), "mousse": (0.060, 0.115, 0.040),
    "ombre": (0.010, 0.009, 0.020), "sanglier": (0.085, 0.052, 0.035), "sanglier_clair": (0.170, 0.110, 0.070), "ours": (0.052, 0.050, 0.058), "ours_clair": (0.120, 0.118, 0.130),
    "araignee": (0.030, 0.024, 0.034), "araignee_claire": (0.110, 0.070, 0.095), "croute": (0.045, 0.022, 0.018), "lave": (1.0, 0.22, 0.03), "lave_claire": (1.0, 0.50, 0.10), "magma": (0.72, 0.085, 0.012),
    "gelee": (0.05, 0.36, 0.09), "gelee_claire": (0.30, 0.75, 0.22), "gelee_venin": (0.14, 0.03, 0.34), "gelee_venin_claire": (0.36, 0.14, 0.70),
}
EMISSION = {"mana": 2.2, "mana_violet": 2.6, "poison": 2.2, "seve": 1.8, "braise": 2.5, "lave": 1.3, "magma": 0.8, "lave_claire": 2.4}
ALPHA = {"gelee": 0.72, "gelee_venin": 0.76}
GLOSSY = {"acier": 0.35, "acier_sombre": 0.4, "or": 0.35, "gelee": 0.15, "gelee_claire": 0.15, "gelee_venin": 0.15, "gelee_venin_claire": 0.15}


# Teintes de peau (nommées par nuance), cheveux et tissus ajoutés pour la diversité des personnages.
PALETTE.update({
    "peau_porcelaine": (0.68, 0.45, 0.36), "peau_rosee": (0.62, 0.36, 0.27), "peau_doree": (0.52, 0.31, 0.175), "peau_olive": (0.40, 0.235, 0.130),
    "peau_cuivree": (0.285, 0.135, 0.070), "peau_brune": (0.150, 0.066, 0.036), "peau_ebene": (0.062, 0.028, 0.018),
    "cheveux_blancs": (0.58, 0.58, 0.60), "cheveux_chatains": (0.115, 0.055, 0.026), "cheveux_auburn": (0.150, 0.036, 0.018), "oeil": (0.80, 0.80, 0.78),
    "cicatrice": (0.70, 0.36, 0.30), "iris_brun": (0.075, 0.032, 0.014), "iris_vert": (0.075, 0.180, 0.070), "iris_gris": (0.180, 0.220, 0.260), "iris_bleu": (0.050, 0.170, 0.420), "iris_noisette": (0.160, 0.085, 0.022),
    "sauge": (0.150, 0.200, 0.120), "creme": (0.44, 0.38, 0.28), "brique": (0.260, 0.070, 0.035), "moutarde": (0.330, 0.190, 0.035), "sarcelle": (0.018, 0.115, 0.125), "prune": (0.105, 0.025, 0.070),
    "semelle": (0.028, 0.018, 0.014), "cuivre": (0.42, 0.17, 0.07), "cuir_noir": (0.034, 0.031, 0.034),
})
GLOSSY.update({"oeil": 0.25, "nuit": 0.35, "cuivre": 0.4, "cuir_noir": 0.72, **{n: 0.62 for n in PALETTE if n.startswith("peau")}, **{n: 0.55 for n in PALETTE if n.startswith("cheveux")}, **{n: 0.3 for n in PALETTE if n.startswith("iris")}})


# Peuples et bêtes des failles.
PALETTE.update({
    "peau_orc": (0.120, 0.150, 0.075), "peau_hobgobelin": (0.270, 0.085, 0.035), "peau_ogre": (0.165, 0.190, 0.150), "peau_morte": (0.170, 0.185, 0.175), "peau_glace": (0.330, 0.460, 0.600),
    "peau_yeti": (0.090, 0.130, 0.200), "peau_geant": (0.115, 0.105, 0.160), "toison_blanche": (0.480, 0.540, 0.620), "toison_ombre": (0.300, 0.360, 0.460), "loup_brun": (0.110, 0.062, 0.038), "loup_brun_clair": (0.230, 0.150, 0.095),
    "cheval": (0.150, 0.066, 0.030), "cheval_sombre": (0.050, 0.026, 0.018), "crin": (0.022, 0.015, 0.014),
    "chacal": (0.340, 0.215, 0.085), "chacal_sombre": (0.110, 0.065, 0.035), "molosse": (0.022, 0.019, 0.026), "molosse_clair": (0.070, 0.055, 0.075), "traqueur": (0.055, 0.070, 0.095), "traqueur_clair": (0.150, 0.180, 0.225),
    "ours_glace": (0.420, 0.480, 0.560), "ours_glace_clair": (0.620, 0.660, 0.700), "glace": (0.200, 0.560, 0.900), "serpent": (0.018, 0.070, 0.170), "serpent_clair": (0.300, 0.420, 0.480), "naga": (0.018, 0.150, 0.130), "naga_clair": (0.420, 0.430, 0.270),
    "chitine": (0.120, 0.028, 0.018), "chitine_claire": (0.300, 0.100, 0.040), "chitine_noire": (0.024, 0.018, 0.030), "chitine_dorees": (0.380, 0.180, 0.040), "sable": (0.330, 0.200, 0.085), "sable_sombre": (0.130, 0.065, 0.030), "aile": (0.180, 0.210, 0.260),
    "givre": (0.240, 0.400, 0.520), "dragon": (0.115, 0.014, 0.018), "dragon_clair": (0.330, 0.130, 0.060), "membrane": (0.170, 0.035, 0.030), "acier_noir": (0.030, 0.032, 0.044),
})
# Bêtes de région.
PALETTE.update({
    "ecorce": (0.070, 0.042, 0.026), "ecorce_claire": (0.150, 0.095, 0.055), "seve_ambre": (0.900, 0.420, 0.060), "champignon": (0.420, 0.190, 0.080), "feuille": (0.110, 0.210, 0.050), "feuille_sombre": (0.050, 0.120, 0.045),
    "ronce": (0.045, 0.100, 0.045), "ronce_claire": (0.170, 0.150, 0.080), "epine": (0.230, 0.060, 0.070), "fleur": (0.750, 0.220, 0.420), "fleur_claire": (0.780, 0.560, 0.620),
    "ours_miel": (0.140, 0.062, 0.022), "ours_miel_clair": (0.330, 0.170, 0.055), "miel": (0.950, 0.400, 0.030), "ruche": (0.300, 0.190, 0.080), "frelon": (0.045, 0.024, 0.018), "frelon_or": (0.560, 0.270, 0.030),
    "toison_roche": (0.200, 0.200, 0.205), "toison_roche_claire": (0.400, 0.385, 0.360), "face_belier": (0.055, 0.050, 0.055), "corne": (0.300, 0.220, 0.130),
    "scarabee": (0.022, 0.034, 0.075), "scarabee_clair": (0.110, 0.180, 0.300), "foudre": (0.120, 0.420, 1.000), "eclair": (0.620, 0.880, 1.000),
})
EMISSION.update({"glace": 0.35, "seve_ambre": 1.2, "miel": 0.55, "foudre": 1.1, "eclair": 2.2, "fleur": 0.15})
ALPHA.update({"aile": 0.55})
GLOSSY.update({"givre": 0.3, "miel": 0.15, "frelon": 0.4, "frelon_or": 0.4, "scarabee": 0.3, "scarabee_clair": 0.35, "foudre": 0.2, "glace": 0.15, "acier_noir": 0.32, **{n: 0.45 for n in ("chitine", "chitine_claire", "chitine_noire", "chitine_dorees", "serpent", "serpent_clair", "naga", "naga_clair", "dragon", "dragon_clair", "araignee")}})


def monotone(xs, ys, x):
    """Courbe lisse passant par des points, sans jamais dépasser entre deux (cubique monotone)."""
    if x <= xs[0]:
        return ys[0]
    if x >= xs[-1]:
        return ys[-1]
    i = next(k for k in range(len(xs) - 1) if x <= xs[k + 1])
    slope = [(ys[k + 1] - ys[k]) / (xs[k + 1] - xs[k]) for k in range(len(xs) - 1)]

    def tangent(k):
        if k == 0:
            return slope[0]
        if k == len(xs) - 1:
            return slope[-1]
        a, b = slope[k - 1], slope[k]
        return 0 if a * b <= 0 else 2 * a * b / (a + b)
    h = xs[i + 1] - xs[i]
    t = (x - xs[i]) / h
    return ((1 + 2 * t) * (1 - t) ** 2 * ys[i] + t * (1 - t) ** 2 * h * tangent(i) + t * t * (3 - 2 * t) * ys[i + 1] + t * t * (t - 1) * h * tangent(i + 1))


def blend(a, b, t):
    """Mélange de deux jeux de poids."""
    return {k: a.get(k, 0) * (1 - t) + b.get(k, 0) * t for k in {*a, *b}}


def material(name):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        shader = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        color = (*PALETTE[name], 1)
        shader.inputs["Base Color"].default_value = color
        shader.inputs["Roughness"].default_value = GLOSSY.get(name, 0.9)
        if name in EMISSION:
            shader.inputs["Emission Color"].default_value = color
            shader.inputs["Emission Strength"].default_value = EMISSION[name]
        if name in ALPHA:
            shader.inputs["Alpha"].default_value = ALPHA[name]
            mat.surface_render_method = "BLENDED"
        mat.diffuse_color = (*PALETTE[name], ALPHA.get(name, 1))
    return mat


class Mesh:
    """Accumule sommets, faces, matières et poids, puis crée l'objet Blender."""

    # Finesse : 1 = modèles d'origine (peu de faces, facettes franches) ; 2 = courbes redécoupées et ombrage doux.
    detail = 1
    kept = 0
    facets = False  # garder les facettes franches (pierre), mais avec les ombres peintes

    def __init__(self, detail=None):
        self.verts, self.weights, self.faces, self.mats = [], [], [], []
        self.carved = set()  # sommets que facet ne touche pas
        self.tints = {}
        if detail:
            self.detail = detail

    def vert(self, p, w):
        self.verts.append(tuple(p))
        self.weights.append(w(Vector(p)) if callable(w) else w)
        return len(self.verts) - 1

    def loft(self, rings, mat, axis="z", sides=8, phase=0.5, square=1.0, caps=(True, True)):
        """Tube. Anneau : (position, rayon 1, rayon 2, décalage 1, décalage 2, poids[, matière du tronçon])."""
        if self.detail > 1:
            rings, sides, phase = self.refined(rings, mat), max(12, sides * 2), phase * 2
        previous = None
        for k, ring in enumerate(rings):
            at, r1, r2, d1, d2, w = ring[:6]
            m = ring[6] if len(ring) > 6 else mat
            ids = []
            for i in range(sides):
                a = (i + phase) / sides * math.tau
                c, s = math.cos(a), math.sin(a)
                # « square » < 1 : section plus carrée (torse, mains).
                c, s = math.copysign(abs(c) ** square, c), math.copysign(abs(s) ** square, s)
                p, q = d1 + c * r1, d2 + s * r2
                ids.append(self.vert({"z": (p, q, at), "x": (at, p, q), "y": (p, at, q)}[axis], w))
            if previous:
                for i in range(sides):
                    j = (i + 1) % sides
                    self.add((previous[i], previous[j], ids[j], ids[i]), m)
            if (k == 0 and caps[0]) or (k == len(rings) - 1 and caps[1]):
                self.add(ids, m)
            previous = ids

    def refined(self, rings, mat):
        """Anneaux redécoupés le long d'une courbe lisse ; les bouts sont adoucis."""
        out, along = [], [0.0]
        for a, b in zip(rings, rings[1:]):
            along.append(along[-1] + max(1e-5, math.dist(a[:5], b[:5])))
        for k, ring in enumerate(rings):
            if k:
                for step in range(1, self.detail):
                    s = along[k - 1] + (along[k] - along[k - 1]) * step / self.detail
                    values = [monotone(along, [r[c] for r in rings], s) for c in range(5)]
                    before, after = rings[k - 1][5], ring[5]
                    w = before if callable(before) or callable(after) else blend(before, after, step / self.detail)
                    out.append((*values, w, ring[6] if len(ring) > 6 else mat))
            out.append(ring)
        return out

    def add(self, ids, mat):
        self.faces.append(tuple(ids))
        self.mats.append(mat)

    def poly(self, points, mat, w=None):
        self.add([self.vert(p, w or {}) for p in points], mat)

    def solid(self, points, faces, mat, w=None):
        ids = [self.vert(p, w or {}) for p in points]
        for f in faces:
            self.add([ids[i] for i in f], mat)

    def box(self, a, b, mat, w=None):
        (x0, y0, z0), (x1, y1, z1) = a, b
        self.solid([(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
                   [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], mat, w)

    def plate(self, outline, peak, mat, w=None):
        """Plaque bombée (muscle, armure) : contour, sommet vers l'extérieur, dos fermé."""
        n = len(outline)
        if self.detail > 1:
            # Contour arrondi, puis dôme en trois couronnes.
            points = [Vector(p) for p in outline]
            edge = [p for i in range(n) for p in (points[i] * .80 + (points[i - 1] + points[(i + 1) % n]) * .10, (points[i] + points[(i + 1) % n]) / 2)]
            foot, top = sum(edge, Vector()) / len(edge), Vector(peak)
            rings = [[self.vert(foot + (p - foot) * k + (top - foot) * h, w or {}) for p in edge] for k, h in ((1, 0), (.82, .52), (.48, .84))]
            tip = self.vert(top, w or {})
            for a, b in zip(rings, rings[1:]):
                for i in range(len(edge)):
                    j = (i + 1) % len(edge)
                    self.add((a[i], a[j], b[j], b[i]), mat)
            for i in range(len(edge)):
                self.add((rings[-1][i], rings[-1][(i + 1) % len(edge)], tip), mat)
            self.add(tuple(reversed(rings[0])), mat)
            return
        self.solid(list(outline) + [peak], [(i, (i + 1) % n, n) for i in range(n)] + [tuple(reversed(range(n)))], mat, w)

    def gem(self, center, rx, ry, rz, mat, w=None, sides=5):
        """Cristal : deux pointes et une ceinture."""
        x, y, z = center
        ring = [(x + math.cos(i / sides * math.tau) * rx, y + math.sin(i / sides * math.tau) * ry, z) for i in range(sides)]
        faces = [(i, (i + 1) % sides, sides) for i in range(sides)] + [((i + 1) % sides, i, sides + 1) for i in range(sides)]
        self.solid(ring + [(x, y, z + rz), (x, y, z - rz)], faces, mat, w)

    def spike(self, base, tip, radius, mat, w=None, sides=4):
        """Pointe (mèche, croc, épine, touffe de poils) de la base vers la pointe."""
        base, tip = Vector(base), Vector(tip)
        d = (tip - base).normalized()
        u = d.cross(Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))).normalized()
        v = d.cross(u)
        if self.detail > 1:
            # Corne : ventre plein, bout effilé.
            sides, previous = max(6, sides), None
            for t, k in ((0, 1), (.35, .84), (.70, .48)):
                ids = [self.vert(base + d * (tip - base).length * t + (u * math.cos(i / sides * math.tau) + v * math.sin(i / sides * math.tau)) * radius * k, w or {}) for i in range(sides)]
                if previous:
                    for i in range(sides):
                        self.add((previous[i], previous[(i + 1) % sides], ids[(i + 1) % sides], ids[i]), mat)
                else:
                    self.add(tuple(reversed(ids)), mat)
                previous = ids
            end = self.vert(tip, w or {})
            for i in range(sides):
                self.add((previous[i], previous[(i + 1) % sides], end), mat)
            return
        ring = [tuple(base + u * math.cos(i / sides * math.tau) * radius + v * math.sin(i / sides * math.tau) * radius) for i in range(sides)]
        self.solid(ring + [tuple(tip)], [(i, (i + 1) % sides, sides) for i in range(sides)] + [tuple(reversed(range(sides)))], mat, w)

    def grid(self, rows, mat, weight, closed=True, tint=None, skip=None):
        """Surface en nappe : lignes de points. weight(p), mat(i, j) ou nom, tint(p) → couleur multipliée, skip(i, j)."""
        ids = []
        for row in rows:
            line = []
            for p in row:
                v = self.vert(p, weight)
                if tint:
                    self.tints[v] = tint(Vector(p))
                line.append(v)
            ids.append(line)
        for i, (a, b) in enumerate(zip(ids, ids[1:])):
            for j in range(len(a) if closed else len(a) - 1):
                if skip and skip(i, j):
                    continue
                k = (j + 1) % len(a)
                self.add((a[j], a[k], b[k], b[j]), mat(i, j) if callable(mat) else mat)
        return ids

    def ball(self, center, radii, mat, w=None, sides=8, rows=5, tint=None):
        """Boule ou ellipsoïde."""
        cx, cy, cz = center
        rx, ry, rz = radii if isinstance(radii, tuple) else (radii,) * 3
        lines = [[(cx + math.cos(j / sides * math.tau) * math.sin(h) * rx, cy + math.sin(j / sides * math.tau) * math.sin(h) * ry, cz + math.cos(h) * rz) for j in range(sides)]
                 for h in [math.pi * (i + .02) / (rows + .04) for i in range(rows + 1)]]
        ids = self.grid(lines, mat, w or {}, True, tint)
        self.add(ids[0], mat)
        self.add(tuple(reversed(ids[-1])), mat)

    def strand(self, points, width, thick, mat, w=None, up=None, sides=5, tint=None, profile=None):
        """Mèche, tresse, sourcil, sangle : ruban bombé le long d'une ligne ; up(p) = direction « dessus »."""
        points = [Vector(p) for p in points]
        n, previous = len(points), None
        for k, p in enumerate(points):
            along = (points[min(n - 1, k + 1)] - points[max(0, k - 1)]).normalized()
            top = Vector(up(p)) if up else Vector((0, 0, 1))
            side = along.cross(top)
            side = side.normalized() if side.length > 1e-5 else Vector((1, 0, 0))
            top = side.cross(along).normalized()
            t = k / (n - 1)
            size = profile(t) if profile else (.55 + .45 * min(1, t / .3)) * (1 - max(0, (t - .45) / .55) ** 1.7)
            size = max(size, .04)
            ids = []
            for i in range(sides):
                a = (i + .25) / sides * math.tau if sides > 4 else (i + .5) / sides * math.tau
                q = p + side * math.cos(a) * width * size + top * math.sin(a) * thick * (size if profile else max(size, .25))
                v = self.vert(q, w or {})
                if tint:
                    self.tints[v] = tint(t)
                ids.append(v)
            if previous:
                for i in range(sides):
                    j = (i + 1) % sides
                    self.add((previous[i], previous[j], ids[j], ids[i]), mat)
            else:
                self.add(tuple(reversed(ids)), mat)
            previous = ids
        self.add(previous, mat)

    def sheet(self, rows, mat, weights):
        """Nappe souple (cape) : lignes de points de même longueur, un poids par ligne."""
        ids = [[self.vert(p, w) for p in row] for row, w in zip(rows, weights)]
        for a, b in zip(ids, ids[1:]):
            for i in range(len(a) - 1):
                self.add((a[i], a[i + 1], b[i + 1], b[i]), mat)

    def since(self, start, transform):
        for i in range(start, len(self.verts)):
            self.verts[i] = tuple(transform(Vector(self.verts[i])))

    def mirrored(self, build, transform=None):
        """Construit le côté gauche (os « .l ») puis son miroir (os « .r »)."""
        start_v, start_f = len(self.verts), len(self.faces)
        build()
        if transform:
            self.since(start_v, transform)
        end_v, end_f = len(self.verts), len(self.faces)
        pairs = {".l": ".r", ".r": ".l", ".L": ".R", ".R": ".L"}
        swap = lambda b: b[:-2] + pairs.get(b[-2:], b[-2:])
        for i in range(start_v, end_v):
            x, y, z = self.verts[i]
            copy = self.vert((-x, y, z), {swap(b): v for b, v in self.weights[i].items()})
            if i in self.tints:
                self.tints[copy] = self.tints[i]
        for i in range(start_f, end_f):
            self.add([v + end_v - start_v for v in reversed(self.faces[i])], self.mats[i])

    def finish(self, name, armature=None, scale=1.0):
        data = bpy.data.meshes.new(name)
        data.from_pydata([tuple(c * scale for c in v) for v in self.verts], [], self.faces)
        names = sorted(set(self.mats))
        for n in names:
            data.materials.append(material(n))
        for polygon, m in zip(data.polygons, self.mats):
            polygon.material_index = names.index(m)
            polygon.use_smooth = self.detail > 1
        obj = bpy.data.objects.new(name, data)
        bpy.context.scene.collection.objects.link(obj)
        for o in bpy.context.selected_objects:
            o.select_set(False)
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.normals_make_consistent(inside=False)
        bpy.ops.object.mode_set(mode="OBJECT")
        obj.select_set(False)
        if self.detail > 1 or self.facets:
            polish(data, self.tints, PLANE if self.facets else 54)
        if armature:
            for i, w in enumerate(self.weights):
                total = sum(w.values()) or 1
                for bone, value in w.items():
                    if value > 0:
                        (obj.vertex_groups.get(bone) or obj.vertex_groups.new(name=bone)).add([i], value / total, "REPLACE")
            obj.parent = armature
            obj.modifiers.new("Armature", "ARMATURE").object = armature
        if self.detail > 1 and not self.facets:
            facet(obj, self.carved)
        self.kept = sum(len(p.vertices) - 2 for p in obj.data.polygons)
        return obj

    @property
    def triangles(self):
        """Triangles du modèle fini (ou du maillage de départ, tant que finish n'a pas été appelé)."""
        return self.kept if self.kept else sum(len(f) - 2 for f in self.faces)


PLANE = 25  # degrés : en dessous, deux faces voisines ne font qu'un plan
FACETS = .34  # part des triangles gardée par facet, hors parties dessinées face par face


def facet(obj, solid=(), ratio=FACETS, keep=("oeil", "nuit", "iris", "cicatrice")):
    """Style de référence de l'auteur : peu de faces, de grands plans francs, le détail porté par les formes.

    On réduit le maillage, puis chaque face prend un ombrage plat ; la couleur, elle, glisse en dégradé d'un sommet
    à l'autre. Restent intacts : les sommets solid (visage dessiné plan par plan), les yeux, et les coutures entre deux couleurs (sinon l'or d'un liseré bave sur l'acier).
    Les plis (coudes, genoux, bouche) sont ménagés : trop peu de points, et ils se pincent en bougeant.
    """
    peel(obj.data, set(solid))
    data = obj.data
    fine = {i for i, slot in enumerate(data.materials) if any(slot.name.startswith(k) for k in keep)}
    kept = {v for p in data.polygons if p.material_index in fine for v in p.vertices}
    owners = {}
    for p in data.polygons:
        for key in p.edge_keys:
            owners.setdefault(key, set()).add(p.material_index)
    kept |= {v for key, mats in owners.items() if len(mats) > 1 for v in key}
    skull = obj.vertex_groups.get("head")
    if skull:  # visage, coiffure et couvre-chef sont dessinés tels quels
        solid = set(solid) | {v.index for v in data.vertices if any(g.group == skull.index and g.weight > .97 for g in v.groups)}
    kept |= set(solid) | small_parts(data)
    locked = sum(len(p.vertices) - 2 for p in data.polygons if kept.issuperset(p.vertices))
    total = sum(len(p.vertices) - 2 for p in data.polygons)
    ratio = (locked + (total - locked) * ratio) / total
    joints = {v.index for v in data.vertices if v.groups and max(g.weight for g in v.groups) < .85}
    group = obj.vertex_groups.new(name="_garde")
    group.add([v.index for v in data.vertices if v.index not in kept and v.index not in joints], 1, "REPLACE")
    group.add([i for i in joints if i not in kept], .12, "REPLACE")
    skin = BVHTree.FromPolygons([v.co.copy() for v in data.vertices], [tuple(p.vertices) for p in data.polygons])
    modifier = obj.modifiers.new("Facettes", "DECIMATE")
    modifier.ratio, modifier.vertex_group, modifier.use_symmetry = ratio, "_garde", True
    modifier.symmetry_axis = "X"
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_move_to_index(modifier="Facettes", index=0)
    bpy.ops.object.modifier_apply(modifier="Facettes")
    obj.vertex_groups.remove(obj.vertex_groups["_garde"])
    for v in obj.data.vertices:  # la réduction envoie parfois un point très loin de la forme : on l'y ramène
        near, _, _, gap = skin.find_nearest(v.co)
        if near is not None and gap > .07:
            v.co = near
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    for _ in range(4):  # la réduction laisse parfois une face en double, qui ferait tomber l'export
        obj.data.update(calc_edges=True)
        if not obj.data.validate():
            break
    # Deux plans presque alignés se fondent (peau calme, pas de damier) ; dès que ça tourne, l'arête est franche.
    data = obj.data
    for p in data.polygons:
        p.use_smooth = True
    owners = {}
    for p in data.polygons:
        for key in p.edge_keys:
            owners.setdefault(key, []).append(p)
    for edge in data.edges:
        around = owners.get(edge.key, ())
        skin = all(data.materials[p.material_index].name.startswith("peau") for p in around)
        edge.use_edge_sharp = len(around) != 2 or around[0].material_index != around[1].material_index or \
            around[0].normal.angle(around[1].normal, 0) > math.radians(PLANE * (1.6 if skin else 1))


def peel(data, solid, near=.034):
    """Retire la peau et la chemise cachées sous un vêtement collé : une fois taillées, ces couches se perceraient."""
    points = [v.co for v in data.vertices]
    tree = BVHTree.FromPolygons(points, [tuple(p.vertices) for p in data.polygons])

    def covered(at, normal):
        hit, other, _, _ = tree.ray_cast(at + normal * .0012, normal, near)
        return hit is not None and other.dot(normal) > .25
    golden = math.pi * (3 - math.sqrt(5))
    ball = [Vector((math.sqrt(1 - z * z) * math.cos(i * golden), math.sqrt(1 - z * z) * math.sin(i * golden), z)) for i, z in ((i, 1 - (i + .5) / 24 * 2) for i in range(24))]

    def shut_in(at, normal):
        """Aucun regard venu du dehors n'atteint ce point, d'un côté ni de l'autre."""
        return all(tree.ray_cast(at + normal * (.0012 if d.dot(normal) > 0 else -.0012), d)[0] is not None for d in ball)
    hidden = []
    for p in data.polygons:
        if solid.issuperset(p.vertices):
            continue
        middle, n = p.center, p.normal
        if covered(middle, n) and all(covered(points[v].lerp(middle, .04), n) for v in p.vertices) and shut_in(middle, n):
            hidden.append(p.index)
    bm = bmesh.new()
    bm.from_mesh(data)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.faces[i] for i in hidden], context="FACES_ONLY")
    bm.to_mesh(data)
    bm.free()


def small_parts(data, most=260):
    """Sommets des petites pièces séparées (mèche, dent, boucle, lacet) : déjà sobres, les réduire les casserait."""
    root = list(range(len(data.vertices)))

    def find(v):
        while root[v] != v:
            root[v] = root[root[v]]
            v = root[v]
        return v
    for p in data.polygons:
        a = find(p.vertices[0])
        for v in p.vertices[1:]:
            root[find(v)] = a
    size = {}
    for p in data.polygons:
        a = find(p.vertices[0])
        size[a] = size.get(a, 0) + len(p.vertices) - 2
    return {v for v in range(len(root)) if size.get(find(v), 0) <= most}


def follow(data, before, after):
    """Points du maillage réduit data, déplacés comme l'était le maillage complet : before = (points, faces, matières), after = points.

    Chaque point suit la face d'origine la plus proche de sa propre matière : la chemise ne se colle pas à la peau.
    """
    points, faces, mats = before
    trees = {}
    for name in set(mats):
        own = [f for f, m in zip(faces, mats) if m == name]
        trees[name] = BVHTree.FromPolygons(points, own), own
    owner = {}
    for p in data.polygons:
        for v in p.vertices:
            owner.setdefault(v, data.materials[p.material_index].name)
    moved = []
    for v in data.vertices:
        if v.index not in owner:
            moved.append(v.co.copy())
            continue
        tree, own = trees[owner[v.index]]
        near, _, index, _ = tree.find_nearest(v.co)
        weights = poly_3d_calc([points[k] for k in own[index]], near)
        moved.append(v.co + sum(((after[k] - points[k]) * w for k, w in zip(own[index], weights)), Vector()))
    return moved


def polish(data, tints=None, angle=54, reach=.24, floor=.42, rays=20):
    """Ombrage doux à arêtes nettes, puis ombre de contact peinte dans les sommets (creux plus sombres et plus froids)."""
    data.set_sharp_from_angle(angle=math.radians(angle))
    # Une couture entre deux matières reste une arête franche.
    owners = {}
    for polygon in data.polygons:
        for key in polygon.edge_keys:
            owners.setdefault(key, set()).add(polygon.material_index)
    for edge in data.edges:
        if len(owners.get(edge.key, ())) > 1:
            edge.use_edge_sharp = True
    tree = BVHTree.FromPolygons([v.co for v in data.vertices], [tuple(p.vertices) for p in data.polygons])
    golden = math.pi * (3 - math.sqrt(5))
    ball = [Vector((math.sqrt(1 - z * z) * math.cos(i * golden), math.sqrt(1 - z * z) * math.sin(i * golden), z)) for i, z in ((i, 1 - (i + .5) / rays * 2) for i in range(rays))]
    colors = data.color_attributes.new("Col", "BYTE_COLOR", "POINT")
    for i, vertex in enumerate(data.vertices):
        n = vertex.normal
        origin, light, total = vertex.co + n * reach * .02, 0, 0
        for d in ball:
            facing = d.dot(n)
            if facing > .05:
                hit = tree.ray_cast(origin, d, reach)[3]
                light += facing * (1 if hit is None else min(1, hit / reach) ** 1.5)
                total += facing
        k = floor + (1 - floor) * (light / total if total else 1) ** .9
        r, g, b = (tints or {}).get(i, (1, 1, 1))
        colors.data[i].color = (min(1, r * k), min(1, g * k), min(1, b * (k + (1 - k) * .16)), 1)
    data.color_attributes.active_color = colors


def chisel(obj, bevel=.006, longest=.4, reach=.3, floor=.5, ground=True, rays=18):
    """Finition des objets durs et du décor : arêtes chanfreinées, puis ombre de contact peinte coin par coin.

    Chaque coin de face est éclairé pour lui-même, un peu en retrait vers le centre : un sommet noyé dans
    une autre pièce n'assombrit donc pas toute la face. Les grandes faces sont recoupées, sinon l'ombre
    d'un coin s'étalerait d'un bout à l'autre du mur.
    """
    data = obj.data
    bm = bmesh.new()
    bm.from_mesh(data)
    if bevel:
        sharp = [e for e in bm.edges if e.is_manifold and e.calc_face_angle(0) > .6 and e.calc_length() > bevel * 3]
        bmesh.ops.bevel(bm, geom=sharp, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True, material=-1)
    for _ in range(4):
        long = [e for e in bm.edges if e.calc_length() > longest]
        if not long:
            break
        bmesh.ops.subdivide_edges(bm, edges=long, cuts=1, use_grid_fill=True)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(data)
    bm.free()
    tree = BVHTree.FromPolygons([v.co for v in data.vertices], [tuple(p.vertices) for p in data.polygons])
    golden = math.pi * (3 - math.sqrt(5))
    ball = [Vector((math.sqrt(1 - z * z) * math.cos(i * golden), math.sqrt(1 - z * z) * math.sin(i * golden), z)) for i, z in ((i, 1 - (i + .5) / rays * 2) for i in range(rays))]
    colors = data.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    known = {}
    for face in data.polygons:
        n = face.normal
        for loop in face.loop_indices:
            corner = data.vertices[data.loops[loop].vertex_index].co
            # Deux faces d'un même plan partagent leur ombre au même coin : pas de couture visible.
            key = (*(round(c, 4) for c in corner), *(round(c, 1) for c in n))
            if key not in known:
                origin, light, total = corner.lerp(face.center, .12) + n * reach * .015, 0, 0
                for d in ball:
                    facing = d.dot(n)
                    if facing > .05:
                        hit = tree.ray_cast(origin, d, reach)[3]
                        if ground and d.z < -.02 and origin.z > 0:
                            low = origin.z / -d.z
                            hit = low if low < reach and (hit is None or low < hit) else hit
                        light += facing * (1 if hit is None else min(1, hit / reach) ** 1.3)
                        total += facing
                known[key] = floor + (1 - floor) * (light / total if total else 1)
            k = known[key]
            colors.data[loop].color = (k, k, min(1, k + (1 - k) * .14), 1)
    data.color_attributes.active_color = colors


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS


def export(path, objects, animations=False):
    if animations:
        for track in objects[0].animation_data.nla_tracks:
            track.mute = False
    for obj in bpy.data.objects:
        obj.select_set(obj in objects)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True,
                              export_animations=animations, export_animation_mode="NLA_TRACKS",
                              export_vertex_color="ACTIVE", export_active_vertex_color_when_no_material=True)


def render_sheet(armature, folder, shots, center, distance=8):
    """Rendus de contrôle : shots = [(nom, clip | None, fraction, angle, largeur cadrée)]."""
    os.makedirs(folder, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    shading = scene.display.shading
    shading.light, shading.color_type, shading.show_cavity, shading.show_shadows = "STUDIO", "MATERIAL", True, False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = 1.0
    scene.render.resolution_x, scene.render.resolution_y = 400, 480
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = "ORTHO"
    tracks = list(armature.animation_data.nla_tracks) if armature and armature.animation_data else []
    for name, clip, at, angle, size, *height in shots:
        for t in tracks:
            t.mute = t.name != clip
        if armature:
            for bone in armature.pose.bones:
                bone.matrix_basis.identity()
        if clip:
            strip = next(t for t in tracks if t.name == clip).strips[0]
            scene.frame_set(round(strip.frame_end * at))
        a = math.radians(angle)
        target = Vector((0, 0, height[0] if height else center))
        camera.location = target + Vector((math.sin(a), -math.cos(a), 0.22)) * distance
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
        camera.data.ortho_scale = size
        scene.render.filepath = os.path.join(folder, name + ".png")
        bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera)


def portrait_sheet(armature, folder, shots):
    """Rendus de contrôle éclairés (EEVEE), avec les ombres de contact peintes : shots = [(nom, clip, fraction, angle, largeur, hauteur visée)]."""
    os.makedirs(folder, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 16
    scene.render.resolution_x, scene.render.resolution_y = 460, 600
    scene.view_settings.view_transform = "Standard"
    if not scene.world:
        scene.world = bpy.data.worlds.new("Monde")
    scene.world.use_nodes = True
    sky = next(n for n in scene.world.node_tree.nodes if n.type == "BACKGROUND")
    sky.inputs[0].default_value, sky.inputs[1].default_value = (.32, .40, .55, 1), .75
    for mat in bpy.data.materials:  # couleur × ombre peinte, pour les rendus seulement (l'export est déjà fait)
        if mat.use_nodes and "Ombre" not in mat.node_tree.nodes:
            tree = mat.node_tree
            shader = next((n for n in tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
            if shader:
                paint, mix = tree.nodes.new("ShaderNodeVertexColor"), tree.nodes.new("ShaderNodeMix")
                mix.name, mix.data_type, mix.blend_type = "Ombre", "RGBA", "MULTIPLY"
                paint.layer_name = "Col"
                mix.inputs["Factor"].default_value = 1
                colors = [i for i in mix.inputs if i.type == "RGBA"]
                colors[0].default_value = shader.inputs["Base Color"].default_value
                tree.links.new(paint.outputs["Color"], colors[1])
                tree.links.new(next(o for o in mix.outputs if o.type == "RGBA"), shader.inputs["Base Color"])
    if "Soleil" not in bpy.data.objects:
        for name, power, angle, tint in (("Soleil", 3.6, (48, 0, 38), (1, .93, .82)), ("Contre", 2.0, (60, 0, 215), (.6, .75, 1))):
            lamp = bpy.data.lights.new(name, "SUN")
            lamp.energy, lamp.color, lamp.angle = power, tint, .1
            obj = bpy.data.objects.new(name, lamp)
            obj.rotation_euler = [math.radians(a) for a in angle]
            scene.collection.objects.link(obj)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = "ORTHO"
    tracks = list(armature.animation_data.nla_tracks) if armature and armature.animation_data else []
    for name, clip, at, angle, size, height in shots:
        for t in tracks:
            t.mute = t.name != clip
        if armature:
            for bone in armature.pose.bones:
                bone.matrix_basis.identity()
        if clip:
            strip = next(t for t in tracks if t.name == clip).strips[0]
            scene.frame_set(round(strip.frame_end * at))
        a = math.radians(angle)
        target = Vector((0, 0, height))
        camera.location = target + Vector((math.sin(a), -math.cos(a), .16)) * 9
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
        camera.data.ortho_scale = size
        scene.render.filepath = os.path.join(folder, name + ".png")
        bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera)
