# Génère en Blender (ligne de commande) les tuiles, le décor naturel et le village du jeu, en low poly
# cohérent : mêmes couleurs, facettes nettes, cotes exactes. Tout est déterministe (graines
# fixes) : relancer le script redonne les mêmes fichiers.
#
# Usage : Tools\generer-decor.bat   (ou blender -b -P generer_decor.py -- <dossier Assets/Models/Generated>)
#
# Pourquoi en local plutôt que sur la plateforme IA ? Les tuiles doivent s'emboîter au
# millimètre et partager une palette ; un script écrit et relu ici le garantit, sans attendre la
# file du serveur. (Essai sur la plateforme pour une maison : toit cassé, artefacts ; écarté.)
# La plateforme reste utile pour les objets organiques (TripoSR : feu de camp, ruines).
#
# Conventions (repère Blender, Z vers le haut ; l'export glTF convertit en Y vers le haut) :
#   - tuile : hexagone « pointe en haut » selon Y (devient Z dans Godot), 2 m d'un côté plat à
#     l'autre (rayon 1,1547), dessus à Z = 0, fond à Z = -1 ;
#   - décor : posé à Z = 0, centré sur l'origine, tailles alignées sur les modèles KayKit qu'il
#     remplace (rocher ~0,3 m de large, arbre seul ~1,1 m de haut, bosquet ~2 m de large).

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

RADIUS = 2 / math.sqrt(3)  # rayon (centre → sommet) d'un hexagone de 2 m de plat à plat

# Palette commune. Couleurs choisies un peu plus sombres et saturées que le rendu voulu :
# l'éclairage du jeu (ciel, brouillard, glow) les éclaircit.
PALETTE = {
    "herbe": ((0.20, 0.46, 0.10), 1.0),
    "herbe_bord": ((0.13, 0.33, 0.07), 1.0),
    "terre": ((0.30, 0.19, 0.10), 1.0),
    "chemin": ((0.56, 0.46, 0.26), 1.0),
    "eau": ((0.03, 0.16, 0.34), 0.35),
    "eau_bord": ((0.06, 0.10, 0.14), 1.0),
    "roche": ((0.46, 0.45, 0.44), 0.95),
    "roche_sombre": ((0.33, 0.32, 0.33), 0.95),
    "mousse": ((0.24, 0.42, 0.12), 1.0),
    "tronc": ((0.30, 0.18, 0.09), 1.0),
    "sapin": ((0.07, 0.27, 0.12), 1.0),
    "sapin_clair": ((0.11, 0.35, 0.15), 1.0),
    "feuillu": ((0.22, 0.48, 0.12), 1.0),
    "feuillu_clair": ((0.36, 0.56, 0.14), 1.0),
    "fleur_blanche": ((0.92, 0.90, 0.82), 1.0),
    "fleur_jaune": ((0.95, 0.72, 0.15), 1.0),
    "fleur_rose": ((0.90, 0.42, 0.55), 1.0),
    "caillou": ((0.62, 0.60, 0.57), 1.0),
    # Village
    "enduit": ((0.84, 0.76, 0.58), 1.0),
    "colombage": ((0.30, 0.18, 0.09), 1.0),
    "bois": ((0.48, 0.32, 0.17), 1.0),
    "pierre": ((0.52, 0.51, 0.50), 1.0),
    "pierre_sombre": ((0.36, 0.35, 0.37), 1.0),
    "tuile_toit": ((0.66, 0.26, 0.14), 1.0),
    "ardoise": ((0.24, 0.30, 0.42), 1.0),
    "chaume": ((0.70, 0.56, 0.28), 1.0),
    "vitre": ((0.10, 0.15, 0.25), 0.4),
    "lueur": ((1.00, 0.72, 0.30), 1.0),
    "braise": ((1.00, 0.40, 0.08), 1.0),
    "volet": ((0.20, 0.42, 0.45), 1.0),
    "toile_rouge": ((0.72, 0.16, 0.14), 1.0),
    "toile_creme": ((0.90, 0.85, 0.70), 1.0),
    "metal": ((0.22, 0.23, 0.26), 0.5),
    "or": ((0.85, 0.65, 0.20), 0.5),
}

# Matériaux lumineux (fenêtres éclairées, foyer de la forge) : couleur d'émission et intensité.
EMISSIVE = {"lueur": 1.5, "braise": 3.0}


def material(name):
    """Matériau partagé de la palette (un seul par nom, réutilisé par tous les modèles)."""
    existing = bpy.data.materials.get(name)
    if existing:
        return existing
    color, roughness = PALETTE[name]
    mat = bpy.data.materials.new(name)
    node_tree = getattr(mat, "node_tree", None)
    if node_tree is None:
        mat.use_nodes = True
        node_tree = mat.node_tree
    bsdf = node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = 0.0
    if name in EMISSIVE:
        bsdf.inputs["Emission Color"].default_value = (*color, 1.0)
        bsdf.inputs["Emission Strength"].default_value = EMISSIVE[name]
    mat.diffuse_color = (*color, 1.0)
    return mat


# Matériaux des pièces plates à orienter vers le haut (voir Builder.finish).
FLAT_UP = {"chemin", "fleur_blanche", "fleur_rose"}


class Builder:
    """Accumule la géométrie d'un modèle dans un bmesh, avec un index de matériau par face."""

    def __init__(self):
        self.bm = bmesh.new()
        self.materials = []

    def slot(self, name):
        if name not in self.materials:
            self.materials.append(name)
        return self.materials.index(name)

    def face(self, points, mat):
        verts = [self.bm.verts.new(p) for p in points]
        f = self.bm.faces.new(verts)
        f.material_index = self.slot(mat)
        return f

    def merge(self, other_bm, mat_of_face, transform=None):
        """Ajoute un autre bmesh (primitive) : matériau choisi face par face."""
        mapping = {}
        for v in other_bm.verts:
            co = transform(v.co.copy()) if transform else v.co.copy()
            mapping[v] = self.bm.verts.new(co)
        for f in other_bm.faces:
            nf = self.bm.faces.new([mapping[v] for v in f.verts])
            nf.material_index = self.slot(mat_of_face(f))

    def finish(self, name):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=0.0005)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        # Pièces plates posées sur la tuile (sentier, pétales) : îlots ouverts dont le recalcul
        # ci-dessus ne sait pas deviner le dessus. On les force à regarder vers le ciel.
        for f in self.bm.faces:
            if self.materials[f.material_index] in FLAT_UP and f.normal.z < 0:
                f.normal_flip()
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = False
        for mat_name in self.materials:
            mesh.materials.append(material(mat_name))
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def apply_scale(obj):
    # Le jeu ne lit que le maillage (pas la transformation du nœud) : on applique l'échelle.
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)


def clear_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh)


def export(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True)
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"DECOR : {os.path.basename(path)} ({tris} triangles)")


def hex_corner(i, radius):
    angle = math.radians(30 + 60 * i)
    return Vector((radius * math.cos(angle), radius * math.sin(angle), 0))


# ---------------------------------------------------------------------------------------------
# Tuiles
# ---------------------------------------------------------------------------------------------

def hex_top_grid(divisions, radius, z, jitter, rng):
    """Triangule le dessus d'un hexagone en petits triangles réguliers (6 secteurs × N²).

    Les sommets intérieurs reçoivent un léger relief aléatoire : de douces facettes qui
    accrochent la lumière, sans le damier de couleurs (« arlequin ») des tuiles précédentes.
    Le pourtour reste à plat pour que les tuiles voisines se raccordent sans marche.
    """
    heights = {}

    def point(p):
        key = (round(p.x, 4), round(p.y, 4))
        if key not in heights:
            on_edge = p.length > radius * 0.999 * math.cos(math.radians(30)) and _on_hex_edge(p, radius)
            heights[key] = 0.0 if on_edge else rng.uniform(-jitter, jitter)
        return Vector((p.x, p.y, z + heights[key]))

    triangles = []
    center = Vector((0, 0, 0))
    for s in range(6):
        a, b = hex_corner(s, radius), hex_corner(s + 1, radius)
        n = divisions
        # Grille barycentrique du secteur (centre, a, b).
        grid = [[center + (a - center) * (i / n) + (b - a) * (j / n) for j in range(i + 1)] for i in range(n + 1)]
        for i in range(n):
            for j in range(i + 1):
                triangles.append((point(grid[i][j]), point(grid[i + 1][j]), point(grid[i + 1][j + 1])))
                if j < i:
                    triangles.append((point(grid[i][j]), point(grid[i + 1][j + 1]), point(grid[i][j + 1])))
    return triangles


def _on_hex_edge(p, radius):
    # Distance au bord d'un hexagone « pointe en haut » : max des projections sur les 3 normales
    # des côtés plats (0°, 60°, 120°) comparé à l'apothème.
    apothem = radius * math.cos(math.radians(30))
    d = max(abs(p.x * math.cos(math.radians(a)) + p.y * math.sin(math.radians(a))) for a in (0, 60, 120))
    return d > apothem * 0.999


def tile(name, top_material, top_z=0.0, divisions=3, jitter=0.012, bevel=0.035, bevel_drop=0.025,
         rim_material="herbe_bord", rim_depth=0.14, body_material="terre", top_paint=None, seed=1):
    """Tuile complète : dessus facetté, petit chanfrein (lisibilité de la grille), flancs, fond."""
    rng = random.Random(seed)
    b = Builder()
    inner = RADIUS - bevel
    for tri in hex_top_grid(divisions, inner, top_z, jitter, rng):
        mat = top_paint(sum(tri, Vector()) / 3) if top_paint else top_material
        b.face(tri, mat)

    for i in range(6):
        p0, p1 = hex_corner(i, inner), hex_corner(i + 1, inner)
        q0, q1 = hex_corner(i, RADIUS), hex_corner(i + 1, RADIUS)
        z_rim = top_z - bevel_drop
        if bevel > 0:
            b.face([p0 + Vector((0, 0, top_z)), q0 + Vector((0, 0, z_rim)), q1 + Vector((0, 0, z_rim)),
                    p1 + Vector((0, 0, top_z))], rim_material)
        # Flanc : bandeau (herbe) puis corps (terre) jusqu'au fond.
        z_band = z_rim - rim_depth
        b.face([q0 + Vector((0, 0, z_rim)), q0 + Vector((0, 0, z_band)), q1 + Vector((0, 0, z_band)),
                q1 + Vector((0, 0, z_rim))], rim_material)
        b.face([q0 + Vector((0, 0, z_band)), q0 + Vector((0, 0, -1)), q1 + Vector((0, 0, -1)),
                q1 + Vector((0, 0, z_band))], body_material)
    b.face([hex_corner(i, RADIUS) + Vector((0, 0, -1)) for i in reversed(range(6))], body_material)
    return b


def add_rock(b, center, size, rng, mat="caillou", squash=0.55):
    """Petit caillou : icosphère cabossée, enfoncée dans le sol."""
    ico = bmesh.new()
    bmesh.ops.create_icosphere(ico, subdivisions=1, radius=1.0)
    for v in ico.verts:
        v.co *= rng.uniform(0.75, 1.15)
    sx, sy = rng.uniform(0.8, 1.2), rng.uniform(0.8, 1.2)
    b.merge(ico, lambda f: mat,
            lambda co: Vector((center.x + co.x * size * sx, center.y + co.y * size * sy,
                               center.z + co.z * size * squash)))
    ico.free()


def add_flower(b, center, mat, rng):
    """Fleur : quatre pétales (losanges plats) autour d'un cœur jaune, à ras de l'herbe."""
    z = center.z + 0.025
    turn = rng.uniform(0, math.pi)
    for k in range(4):
        a = turn + k * math.pi / 2
        d = Vector((math.cos(a), math.sin(a), 0))
        side = Vector((-d.y, d.x, 0))
        c = Vector((center.x, center.y, z))
        b.face([c, c + d * 0.03 + side * 0.014, c + d * 0.05 + Vector((0, 0, 0.006)), c + d * 0.03 - side * 0.014], mat)
    add_rock(b, Vector((center.x, center.y, z + 0.004)), 0.012, rng, mat="fleur_jaune", squash=0.6)


def build_tiles(out):
    # Herbe simple : la tuile de base, la plus fréquente.
    clear_scene()
    export(tile("hex_grass_a", "herbe", seed=11).finish("hex_grass_a"), os.path.join(out, "tiles", "hex_grass_a.glb"))

    # Prairie fleurie : quelques bouquets serrés plutôt qu'une pluie de points.
    clear_scene()
    rng = random.Random(21)
    b = tile("hex_grass_flowers", "herbe", seed=21)
    for cluster in range(3):
        a = math.radians(cluster * 120 + rng.uniform(-30, 30))
        c = Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.3, 0.6)
        mat = ("fleur_blanche", "fleur_rose", "fleur_jaune")[cluster]
        for _ in range(5):
            add_flower(b, c + Vector((rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), 0.01)), mat, rng)
    export(b.finish("hex_grass_flowers"), os.path.join(out, "tiles", "hex_grass_flowers.glb"))

    # Herbe piétinée : un sentier de terre courbe qui traverse la tuile, quelques cailloux.
    clear_scene()

    # Le sentier est une bande lisse posée juste au-dessus d'un dessus sans relief (pas des
    # faces de la grille peintes : en exploration, agrandi cinq fois, cela faisait un escalier).
    # Il va d'un côté plat à l'autre, en ondulant, sans jamais sortir de la tuile.
    rng = random.Random(31)
    b = tile("hex_grass_trodden", "herbe", jitter=0.0, seed=31)
    edge = RADIUS * math.cos(math.radians(30)) - 0.05
    steps = 14
    left, right = [], []
    for k in range(steps + 1):
        x = -edge + 2 * edge * k / steps
        y = 0.2 * math.sin(x * 1.8)
        slope = 0.36 * math.cos(x * 1.8)
        n = Vector((-slope, 1, 0)).normalized()
        half = 0.16 + 0.03 * math.sin(x * 5.0)
        left.append(Vector((x, y, 0.004)) + n * half)
        right.append(Vector((x, y, 0.004)) - n * half)
    for k in range(steps):
        b.face([right[k], right[k + 1], left[k + 1], left[k]], "chemin")
    for _ in range(6):
        x = rng.uniform(-0.8, 0.8)
        side = rng.choice((-1, 1)) * rng.uniform(0.2, 0.3)
        add_rock(b, Vector((x, 0.2 * math.sin(x * 1.8) + side, 0.0)), rng.uniform(0.025, 0.045), rng)
    export(b.finish("hex_grass_trodden"), os.path.join(out, "tiles", "hex_grass_trodden.glb"))

    # Eau : surface un peu sous l'herbe, jusqu'au bord (les lacs restent d'un seul tenant),
    # vaguelettes en facettes douces. Pas de chanfrein : aucun quadrillage visible sur l'eau.
    clear_scene()
    b = tile("hex_water", "eau", top_z=-0.1, divisions=4, jitter=0.018, bevel=0.0, bevel_drop=0.0,
             rim_material="eau_bord", rim_depth=0.1, body_material="eau_bord", seed=41)
    export(b.finish("hex_water"), os.path.join(out, "tiles", "hex_water.glb"))


# ---------------------------------------------------------------------------------------------
# Rochers et arbres
# ---------------------------------------------------------------------------------------------

def rock(name, seed, mossy):
    """Rocher anguleux : icosphère déformée, base aplatie, mousse éventuelle sur le dessus."""
    rng = random.Random(seed)
    ico = bmesh.new()
    bmesh.ops.create_icosphere(ico, subdivisions=2, radius=1.0)
    for v in ico.verts:
        v.co *= rng.uniform(0.82, 1.12)
        v.co.z = max(v.co.z, -0.35)
    scale = Vector((rng.uniform(1.0, 1.25), rng.uniform(0.8, 1.0), rng.uniform(0.55, 0.75)))
    b = Builder()

    def mat(f):
        if mossy and f.normal.z > 0.72:
            return "mousse"
        return "roche_sombre" if f.normal.z < -0.2 else "roche"

    b.merge(ico, mat, lambda co: Vector((co.x * scale.x, co.y * scale.y, (co.z + 0.35) * scale.z)))
    ico.free()
    obj = b.finish(name)
    # Mise à la taille KayKit : ~0,3 m de large.
    width = max(obj.dimensions.x, obj.dimensions.y)
    obj.scale = Vector((0.3 / width,) * 3)
    apply_scale(obj)
    return obj


def add_trunk(b, base, height, radius):
    cyl = bmesh.new()
    bmesh.ops.create_cone(cyl, cap_ends=True, segments=6, radius1=radius, radius2=radius * 0.8, depth=height)
    b.merge(cyl, lambda f: "tronc", lambda co: base + Vector((co.x, co.y, co.z + height / 2)))
    cyl.free()


def add_pine(b, base, height, rng):
    """Sapin : tronc court et trois étages de cônes à 7 pans, légèrement tournés."""
    add_trunk(b, base, height * 0.22, height * 0.045)
    tiers = [(0.18, 0.30, 0.42), (0.40, 0.24, 0.36), (0.60, 0.16, 0.34)]
    for k, (z0, r, h) in enumerate(tiers):
        cone = bmesh.new()
        bmesh.ops.create_cone(cone, cap_ends=True, segments=7, radius1=r * height, radius2=0.0, depth=h * height)
        bmesh.ops.rotate(cone, verts=cone.verts, cent=(0, 0, 0),
                         matrix=Matrix.Rotation(rng.uniform(0, math.tau), 3, "Z"))
        shade = "sapin_clair" if k == 2 else "sapin"
        b.merge(cone, lambda f, s=shade: s, lambda co, z=z0, hh=h: base + Vector((co.x, co.y, co.z + (z + hh / 2) * height)))
        cone.free()


def add_broadleaf(b, base, height, rng):
    """Feuillu : tronc puis houppier fait de deux ou trois boules facettées."""
    add_trunk(b, base, height * 0.4, height * 0.05)
    blobs = [(Vector((0, 0, 0.62)), 0.3)] + [
        (Vector((rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), rng.uniform(0.5, 0.75))), rng.uniform(0.18, 0.24))
        for _ in range(rng.randint(1, 2))]
    for k, (offset, r) in enumerate(blobs):
        ico = bmesh.new()
        bmesh.ops.create_icosphere(ico, subdivisions=1, radius=1.0)
        for v in ico.verts:
            v.co *= rng.uniform(0.88, 1.1)
        shade = "feuillu_clair" if k > 0 else "feuillu"
        b.merge(ico, lambda f, s=shade: s,
                lambda co, o=offset, rr=r: base + (o + Vector((co.x * rr, co.y * rr, co.z * rr * 0.9))) * height)
        ico.free()


def tree(name, kind, seed):
    rng = random.Random(seed)
    b = Builder()
    (add_pine if kind == "pine" else add_broadleaf)(b, Vector((0, 0, 0)), 1.1, rng)
    return b.finish(name)


def grove(name, seed, pine_share):
    """Bosquet : 4 à 6 arbres de tailles variées dans un disque de ~2 m (comme trees_A_large)."""
    rng = random.Random(seed)
    b = Builder()
    spots = []
    wanted = rng.randint(4, 6)
    for _ in range(500):
        if len(spots) == wanted:
            break
        p = Vector((rng.uniform(-0.7, 0.7), rng.uniform(-0.7, 0.7), 0))
        if p.length < 0.75 and all((p - q).length > 0.42 for q in spots):
            spots.append(p)
    for p in spots:
        height = rng.uniform(0.65, 0.95)
        (add_pine if rng.random() < pine_share else add_broadleaf)(b, p, height, rng)
    return b.finish(name)


def build_nature(out):
    folder = os.path.join(out, "nature")
    for name, seed, mossy in (("rock_a", 101, False), ("rock_b", 102, True), ("rock_c", 103, False), ("rock_d", 104, True)):
        clear_scene()
        export(rock(name, seed, mossy), os.path.join(folder, name + ".glb"))
    for name, kind, seed in (("pine_a", "pine", 201), ("pine_b", "pine", 202), ("broadleaf_a", "broad", 203),
                             ("broadleaf_b", "broad", 204)):
        clear_scene()
        export(tree(name, kind, seed), os.path.join(folder, name + ".glb"))
    for name, seed, share in (("grove_a", 301, 0.8), ("grove_b", 302, 0.3), ("grove_c", 303, 0.6)):
        clear_scene()
        export(grove(name, seed, share), os.path.join(folder, name + ".glb"))


# ---------------------------------------------------------------------------------------------
# Village : petit jeu de briques (boîtes, prismes, toits) et les bâtiments assemblés avec.
# Façade principale (porte) tournée vers +Y en Blender, soit -Z dans Godot, comme les modèles
# KayKit qu'ils remplacent : le code du village les oriente sans changement.
# ---------------------------------------------------------------------------------------------

def prism(b, poly, direction, mat):
    """Prisme fermé : polygone plan extrudé selon direction (mur pignon, pan de toit…)."""
    top = [p + direction for p in poly]
    b.face(poly, mat)
    b.face(list(reversed(top)), mat)
    for i in range(len(poly)):
        j = (i + 1) % len(poly)
        b.face([poly[i], poly[j], top[j], top[i]], mat)


def box(b, x0, y0, z0, x1, y1, z1, mat):
    prism(b, [Vector((x0, y0, z0)), Vector((x1, y0, z0)), Vector((x1, y1, z0)), Vector((x0, y1, z0))],
          Vector((0, 0, z1 - z0)), mat)


def cylinder(b, x, y, z0, z1, radius, mat, segments=8, top_radius=None):
    cyl = bmesh.new()
    bmesh.ops.create_cone(cyl, cap_ends=True, segments=segments, radius1=radius,
                          radius2=radius if top_radius is None else top_radius, depth=z1 - z0)
    b.merge(cyl, lambda f: mat, lambda co: Vector((x + co.x, y + co.y, co.z + (z0 + z1) / 2)))
    cyl.free()


def gable_roof(b, x0, x1, half_depth, z_eave, rise, mat, overhang=0.07, thick=0.05, gable_mat="enduit"):
    """Toit à deux pans, faîtage selon X : deux pans épais qui débordent, pignons fermés."""
    slope = rise / half_depth
    z_low = z_eave - overhang * slope
    for side in (-1, 1):
        eave_y = side * (half_depth + overhang)
        quad = [Vector((x0 - overhang, eave_y, z_low)), Vector((x1 + overhang, eave_y, z_low)),
                Vector((x1 + overhang, 0, z_eave + rise)), Vector((x0 - overhang, 0, z_eave + rise))]
        prism(b, quad, Vector((0, 0, -thick)), mat)
    for x, d in ((x0, 0.001), (x1, -0.001)):
        tri = [Vector((x + d, -half_depth, z_eave)), Vector((x + d, half_depth, z_eave)), Vector((x + d, 0, z_eave + rise))]
        prism(b, tri, Vector((-d * 20, 0, 0)), gable_mat)


def window(b, x, y_face, z, w=0.13, h=0.16, lit=False, shutters=True):
    """Fenêtre sur la façade +Y (y_face = plan du mur) : cadre, vitre, volets ouverts."""
    box(b, x - w / 2 - 0.02, y_face, z - h / 2 - 0.02, x + w / 2 + 0.02, y_face + 0.02, z + h / 2 + 0.02, "colombage")
    box(b, x - w / 2, y_face + 0.02, z - h / 2, x + w / 2, y_face + 0.028, z + h / 2, "lueur" if lit else "vitre")
    if shutters:
        for s in (-1, 1):
            sx = x + s * (w / 2 + 0.02 + w * 0.3)
            box(b, sx - w * 0.28, y_face, z - h / 2, sx + w * 0.28, y_face + 0.018, z + h / 2, "volet")


def door(b, x, y_face, w=0.17, h=0.28, mat="bois"):
    box(b, x - w / 2 - 0.025, y_face, 0, x + w / 2 + 0.025, y_face + 0.02, h + 0.025, "colombage")
    box(b, x - w / 2, y_face + 0.02, 0, x + w / 2, y_face + 0.03, h, mat)
    box(b, x - w / 2 - 0.04, y_face, -0.0, x + w / 2 + 0.04, y_face + 0.07, 0.03, "pierre")  # marche


def timber_walls(b, x0, y0, x1, y1, z0, z1, floors=1):
    """Murs enduits, colombages d'angle et poutres d'étage, soubassement de pierre."""
    box(b, x0, y0, z0, x1, y1, z1, "enduit")
    t = 0.035
    for x in (x0, x1):
        for y in (y0, y1):
            box(b, x - t / 2 - 0.006, y - t / 2 - 0.006, z0, x + t / 2 + 0.006, y + t / 2 + 0.006, z1, "colombage")
    for k in range(1, floors + 1):
        z = z0 + (z1 - z0) * k / floors - t / 2
        box(b, x0 - 0.008, y0 - 0.008, z - t / 2, x1 + 0.008, y1 + 0.008, z + t / 2, "colombage")
    box(b, x0 - 0.02, y0 - 0.02, 0, x1 + 0.02, y1 + 0.02, 0.08, "pierre")


def house(name, w, d, wall_h, rise, roof_mat, floors=1, chimney=True, lit=False, seed=0):
    rng = random.Random(seed)
    b = Builder()
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    timber_walls(b, x0, y0, x1, y1, 0.0, wall_h, floors)
    gable_roof(b, x0, x1, d / 2, wall_h, rise, roof_mat)
    door(b, rng.uniform(-0.1, 0.1) * w, y1)
    for k in range(floors):
        z = wall_h * (k + 0.55) / floors
        xs = (x0 + w * 0.22, x1 - w * 0.22) if k > 0 else ((x1 - w * 0.25,) if w < 1 else (x0 + w * 0.22, x1 - w * 0.22))
        for x in xs:
            window(b, x, y1, z, lit=lit)
        # Fenêtre sur le pignon, sans volets (le mur latéral regarde +X : on tourne la pièce).
    if chimney:
        cx = x1 - w * 0.2
        box(b, cx - 0.07, -0.12, wall_h, cx + 0.07, 0.02, wall_h + rise + 0.18, "pierre")
        box(b, cx - 0.085, -0.135, wall_h + rise + 0.15, cx + 0.085, 0.035, wall_h + rise + 0.2, "pierre_sombre")
    # Jardinière ou tonneau près de la porte : un détail de vie.
    box(b, x0 + 0.05, y1 + 0.005, 0.0, x0 + 0.25, y1 + 0.09, 0.08, "bois")
    for k in range(4):
        add_rock(b, Vector((x0 + 0.08 + k * 0.05, y1 + 0.05, 0.09)), 0.025, rng, mat=("fleur_rose", "fleur_jaune", "feuillu")[k % 3], squash=1.0)
    return b.finish(name)


def tavern():
    """Auberge : deux niveaux, étage en encorbellement, fenêtres éclairées, enseigne, tonneaux."""
    b = Builder()
    w, d = 1.1, 1.05
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    timber_walls(b, x0, y0, x1, y1, 0.0, 0.42, 1)
    # Étage qui déborde de 6 cm sur la façade : la silhouette « auberge ».
    box(b, x0 - 0.04, y0 - 0.04, 0.42, x1 + 0.04, y1 + 0.06, 0.46, "colombage")
    timber_walls(b, x0 - 0.02, y0 - 0.02, x1 + 0.02, y1 + 0.04, 0.46, 0.86, 1)
    gable_roof(b, x0 - 0.02, x1 + 0.02, d / 2 + 0.04, 0.86, 0.42, "tuile_toit")
    door(b, 0.0, y1, w=0.24, h=0.32)
    for x in (-0.33, 0.33):
        window(b, x, y1, 0.22, lit=True)
    for x in (-0.3, 0.0, 0.3):
        window(b, x, y1 + 0.04, 0.66, lit=True, shutters=False)
    for cx in (x0 + 0.18, x1 - 0.18):
        box(b, cx - 0.07, -0.1, 0.86, cx + 0.07, 0.04, 1.42, "pierre")
    # Potence et enseigne (une chope dorée sur fond bois).
    box(b, x1 - 0.02, y1 + 0.04, 0.6, x1 + 0.2, y1 + 0.07, 0.625, "colombage")
    box(b, x1 + 0.07, y1 + 0.045, 0.42, x1 + 0.19, y1 + 0.065, 0.58, "bois")
    box(b, x1 + 0.1, y1 + 0.064, 0.46, x1 + 0.16, y1 + 0.072, 0.54, "or")
    for k, x in enumerate((x0 + 0.1, x0 + 0.27)):
        cylinder(b, x, y1 + 0.12, 0.0, 0.17, 0.07, "bois", segments=8)
        cylinder(b, x, y1 + 0.12, 0.05, 0.07, 0.074, "metal", segments=8)
    return b.finish("tavern")


def church():
    """Chapelle : nef en pierre claire, clocher carré à flèche d'ardoise, rosace dorée."""
    b = Builder()
    w, d = 0.7, 1.0  # nef orientée selon Y (porte au pied du clocher, côté +Y)
    box(b, -w / 2, -d / 2, 0, w / 2, d / 2 - 0.25, 0.62, "enduit")
    box(b, -w / 2 - 0.02, -d / 2 - 0.02, 0, w / 2 + 0.02, d / 2 - 0.23, 0.1, "pierre")
    # Toit de la nef : faîtage selon Y, construit avec gable_roof dans un repère tourné.
    roof = Builder()
    gable_roof(roof, -d / 2, d / 2 - 0.25, w / 2, 0.62, 0.38, "ardoise", gable_mat="enduit")
    rot = Matrix.Rotation(math.radians(90), 3, "Z")
    b.merge(roof.bm, lambda f: roof.materials[f.material_index], lambda co: rot @ co)
    roof.bm.free()
    # Clocher.
    t = 0.38
    ty0 = d / 2 - 0.32
    box(b, -t / 2, ty0, 0, t / 2, ty0 + t, 1.05, "pierre")
    box(b, -t / 2 - 0.03, ty0 - 0.03, 1.0, t / 2 + 0.03, ty0 + t + 0.03, 1.06, "pierre_sombre")
    spire = bmesh.new()
    bmesh.ops.create_cone(spire, cap_ends=True, segments=4, radius1=(t / 2 + 0.05) * math.sqrt(2), radius2=0, depth=0.6)
    bmesh.ops.rotate(spire, verts=spire.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(45), 3, "Z"))
    b.merge(spire, lambda f: "ardoise", lambda co: Vector((co.x, co.y + ty0 + t / 2, co.z + 1.06 + 0.3)))
    spire.free()
    # Abat-sons (ouvertures sombres) et rosace.
    for s in (-1, 1):
        box(b, s * (t / 2) - 0.01 * s - (0.0 if s > 0 else 0.0), ty0 + t / 2 - 0.06, 0.78, s * (t / 2) + 0.01 * s, ty0 + t / 2 + 0.06, 0.94, "vitre")
    box(b, -0.06, ty0 + t, 0.78, 0.06, ty0 + t + 0.01, 0.94, "vitre")
    cylinder(b, 0, ty0 + t + 0.005, 0.52, 0.53, 0.07, "or", segments=8)
    door(b, 0.0, ty0 + t, w=0.16, h=0.3)
    for y in (-0.3, 0.0):
        for s in (-1, 1):
            box(b, s * w / 2 - 0.01, y - 0.05, 0.3, s * w / 2 + 0.01, y + 0.05, 0.5, "vitre")
    # Croix au sommet.
    top = 1.06 + 0.6
    box(b, -0.012, ty0 + t / 2 - 0.012, top - 0.02, 0.012, ty0 + t / 2 + 0.012, top + 0.14, "or")
    box(b, -0.05, ty0 + t / 2 - 0.012, top + 0.07, 0.05, ty0 + t / 2 + 0.012, top + 0.095, "or")
    return b.finish("church")


def well():
    b = Builder()
    cylinder(b, 0, 0, 0, 0.32, 0.28, "pierre", segments=10)
    cylinder(b, 0, 0, 0.30, 0.34, 0.3, "pierre_sombre", segments=10)
    cylinder(b, 0, 0, 0.34, 0.345, 0.22, "eau", segments=10)
    for s in (-1, 1):
        box(b, s * 0.24 - 0.025, -0.025, 0.3, s * 0.24 + 0.025, 0.025, 0.78, "colombage")
    box(b, -0.27, -0.015, 0.6, 0.27, 0.015, 0.63, "bois")
    cylinder(b, 0.0, 0.0, 0.46, 0.56, 0.05, "bois", segments=8)
    gable_roof(b, -0.3, 0.3, 0.2, 0.74, 0.14, "tuile_toit", overhang=0.05, thick=0.035, gable_mat="colombage")
    return b.finish("well")


def market():
    """Marché : deux étals à auvents rayés, comptoirs chargés de marchandises."""
    rng = random.Random(77)
    b = Builder()
    for cx, colors in ((-0.45, ("toile_rouge", "toile_creme")), (0.45, ("volet", "toile_creme"))):
        w, d = 0.75, 0.6
        for px in (cx - w / 2, cx + w / 2):
            for py in (-d / 2, d / 2):
                h = 0.62 if py < 0 else 0.52
                box(b, px - 0.02, py - 0.02, 0, px + 0.02, py + 0.02, h, "colombage")
        # Auvent rayé, en pente vers l'avant (+Y).
        stripes = 6
        for k in range(stripes):
            xa = cx - w / 2 - 0.04 + (w + 0.08) * k / stripes
            xb = cx - w / 2 - 0.04 + (w + 0.08) * (k + 1) / stripes
            quad = [Vector((xa, -d / 2 - 0.05, 0.64)), Vector((xb, -d / 2 - 0.05, 0.64)),
                    Vector((xb, d / 2 + 0.12, 0.5)), Vector((xa, d / 2 + 0.12, 0.5))]
            prism(b, quad, Vector((0, 0, -0.025)), colors[k % 2])
        box(b, cx - w / 2 + 0.03, -d / 2 + 0.05, 0, cx + w / 2 - 0.03, d / 2 - 0.08, 0.3, "bois")
        for k in range(5):
            gx = cx - w / 2 + 0.12 + k * (w - 0.24) / 4
            goods = rng.choice(("fleur_jaune", "toile_rouge", "feuillu", "fleur_rose", "chaume"))
            add_rock(b, Vector((gx, rng.uniform(-0.12, 0.05), 0.32)), 0.05, rng, mat=goods, squash=0.8)
    for x in (-0.85, 0.8):
        box(b, x - 0.07, 0.35, 0, x + 0.07, 0.49, 0.14, "bois")
    cylinder(b, 0.05, 0.42, 0.0, 0.18, 0.08, "bois", segments=8)
    return b.finish("market")


def blacksmith():
    """Forge : atelier de pierre à toit en appentis, grande cheminée au foyer rougeoyant,
    auvent sur poteaux abritant l'enclume."""
    b = Builder()
    box(b, -0.6, -0.55, 0, 0.2, 0.2, 0.55, "pierre")
    box(b, -0.62, -0.57, 0.0, 0.22, 0.22, 0.08, "pierre_sombre")
    # Toit en appentis : haut à l'arrière (-Y), bas devant.
    quad = [Vector((-0.68, -0.63, 0.78)), Vector((0.28, -0.63, 0.78)), Vector((0.28, 0.3, 0.5)), Vector((-0.68, 0.3, 0.5))]
    prism(b, quad, Vector((0, 0, -0.05)), "chaume")
    for x in (-0.6, 0.2):
        prism(b, [Vector((x, -0.55, 0.55)), Vector((x, 0.2, 0.55)), Vector((x, -0.55, 0.76))], Vector((0.001 if x > 0 else -0.001, 0, 0)), "pierre")
    # Cheminée et foyer.
    box(b, -0.55, -0.5, 0, -0.3, -0.25, 1.0, "pierre_sombre")
    box(b, -0.5, -0.25, 0.12, -0.35, -0.24, 0.3, "braise")
    # Auvent sur deux poteaux, côté +X.
    for y in (-0.45, 0.15):
        box(b, 0.58, y - 0.025, 0, 0.63, y + 0.025, 0.5, "colombage")
    quad = [Vector((0.2, -0.52, 0.56)), Vector((0.68, -0.52, 0.48)), Vector((0.68, 0.22, 0.48)), Vector((0.2, 0.22, 0.56))]
    prism(b, quad, Vector((0, 0, -0.035)), "bois")
    # Enclume sur billot, tonneau d'eau, râtelier.
    cylinder(b, 0.42, -0.1, 0, 0.14, 0.08, "tronc", segments=8)
    box(b, 0.35, -0.14, 0.14, 0.5, -0.06, 0.2, "metal")
    box(b, 0.39, -0.12, 0.2, 0.46, -0.08, 0.22, "metal")
    cylinder(b, 0.45, 0.4, 0, 0.2, 0.09, "bois", segments=8)
    cylinder(b, 0.45, 0.4, 0.195, 0.2, 0.08, "eau", segments=8)
    box(b, -0.1, 0.2, 0, 0.12, 0.26, 0.04, "bois")
    for k in range(3):
        x = -0.07 + k * 0.08
        box(b, x - 0.008, 0.22, 0.04, x + 0.008, 0.24, 0.36, "metal")
    door(b, -0.12, 0.2, w=0.16, h=0.3)
    return b.finish("blacksmith")


def notice_board():
    """Tableau de la guilde : deux poteaux, un panneau, des avis épinglés et un petit toit."""
    rng = random.Random(5)
    b = Builder()
    for x in (-0.26, 0.26):
        box(b, x - 0.025, -0.025, 0, x + 0.025, 0.025, 0.62, "colombage")
    box(b, -0.3, -0.02, 0.22, 0.3, 0.015, 0.56, "bois")
    for k in range(5):
        x, z = -0.2 + (k % 3) * 0.17 + rng.uniform(-0.02, 0.02), 0.3 + (k // 3) * 0.13 + rng.uniform(-0.02, 0.02)
        box(b, x - 0.05, 0.015, z - 0.05, x + 0.05, 0.02, z + 0.05, "toile_creme" if k != 2 else "fleur_jaune")
    gable_roof(b, -0.33, 0.33, 0.06, 0.62, 0.06, "tuile_toit", overhang=0.04, thick=0.025, gable_mat="colombage")
    return b.finish("notice_board")


def training_dummy():
    """Mannequin d'entraînement : poteau, bras en croix, sac de paille, cible peinte."""
    b = Builder()
    box(b, -0.03, -0.03, 0, 0.03, 0.03, 0.7, "colombage")
    box(b, -0.22, -0.025, 0.48, 0.22, 0.025, 0.52, "colombage")
    cylinder(b, 0, 0, 0.3, 0.62, 0.11, "chaume", segments=8)
    cylinder(b, 0, 0, 0.62, 0.75, 0.08, "chaume", segments=8, top_radius=0.06)
    cylinder(b, 0, 0.0, 0.42, 0.5, 0.112, "toile_rouge", segments=8)
    box(b, -0.2, -0.2, 0, 0.2, 0.2, 0.04, "pierre")
    return b.finish("training_dummy")


def gate():
    """Porche d'entrée du hameau : deux piliers de pierre, linteau de bois, enseigne."""
    b = Builder()
    for x in (-0.7, 0.7):
        box(b, x - 0.1, -0.1, 0, x + 0.1, 0.1, 0.9, "pierre")
        box(b, x - 0.12, -0.12, 0.88, x + 0.12, 0.12, 0.94, "pierre_sombre")
    box(b, -0.85, -0.06, 0.94, 0.85, 0.06, 1.02, "colombage")
    gable_roof(b, -0.9, 0.9, 0.1, 1.02, 0.12, "tuile_toit", overhang=0.05, thick=0.03, gable_mat="colombage")
    box(b, -0.3, -0.07, 0.72, 0.3, -0.05, 0.9, "bois")
    for x in (-0.22, 0.22):
        box(b, x - 0.01, -0.06, 0.9, x + 0.01, -0.05, 0.94, "metal")
    return b.finish("gate")


def fence():
    """Barrière de bois d'un mètre : deux poteaux, deux lisses."""
    b = Builder()
    for x in (-0.5, 0.5):
        box(b, x - 0.03, -0.03, 0, x + 0.03, 0.03, 0.34, "colombage")
    for z in (0.12, 0.26):
        box(b, -0.52, -0.015, z - 0.02, 0.52, 0.015, z + 0.02, "bois")
    return b.finish("fence")


def build_village(out):
    folder = os.path.join(out, "village")
    for build, name in ((lambda: house("home_a", 0.78, 0.8, 0.46, 0.34, "tuile_toit", seed=1), "home_a"),
                        (lambda: house("home_b", 0.86, 0.9, 0.78, 0.4, "ardoise", floors=2, lit=True, seed=2), "home_b"),
                        (tavern, "tavern"), (church, "church"), (well, "well"), (market, "market"),
                        (blacksmith, "blacksmith"), (notice_board, "notice_board"), (training_dummy, "training_dummy"),
                        (gate, "gate"), (fence, "fence")):
        clear_scene()
        export(build(), os.path.join(folder, name + ".glb"))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = argv[0] if argv else os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Models", "Generated")
    build_tiles(out)
    build_nature(out)
    build_village(out)


main()
