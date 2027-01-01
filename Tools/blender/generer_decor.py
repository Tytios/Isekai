# Génère en Blender (ligne de commande) les tuiles, le décor naturel et le village du jeu, en low poly
# cohérent : mêmes couleurs, facettes nettes, cotes exactes. Tout est déterministe (graines
# fixes) : relancer le script redonne les mêmes fichiers.
#
# Usage : Tools\generer-decor.bat   (ou blender -b -P generer_decor.py -- <dossier Assets/Models/Generated>)
#
# Pourquoi en local plutôt que sur la plateforme IA ? Les tuiles doivent s'emboîter au
# millimètre et partager une palette ; un script écrit et relu ici le garantit, sans attendre la
# file du serveur. (Essai sur la plateforme pour une maison : toit cassé, artefacts ; écarté.)
#
# Conventions (repère Blender, Z vers le haut ; l'export glTF convertit en Y vers le haut) :
#   - tuile : hexagone « pointe en haut » selon Y (devient Z dans Godot), 2 m d'un côté plat à
#     l'autre (rayon 1,1547), dessus à Z = 0, fond à Z = -1 ;
#   - décor : posé à Z = 0, centré sur l'origine, à l'échelle des cases (rocher ~0,3 m de large, arbre seul ~1,1 m de haut, bosquet ~2 m de large).

import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh
import bpy
from mathutils import Matrix, Vector

RADIUS = 2 / math.sqrt(3)  # rayon (centre → sommet) d'un hexagone de 2 m de plat à plat

# Palette commune. Couleurs choisies un peu plus sombres et saturées que le rendu voulu :
# l'éclairage du jeu (ciel, brouillard, glow) les éclaircit.
PALETTE = {
    "herbe": ((0.092, 0.122, 0.046), 1.0),
    "herbe_bord": ((0.050, 0.068, 0.030), 1.0),
    "terre": ((0.110, 0.074, 0.046), 1.0),
    "chemin": ((0.180, 0.130, 0.084), 1.0),
    "eau": ((0.020, 0.075, 0.110), 0.25),
    "eau_bord": ((0.06, 0.10, 0.14), 1.0),
    "roche": ((0.185, 0.190, 0.205), 0.95),
    "roche_sombre": ((0.100, 0.105, 0.122), 0.95),
    "mousse": ((0.085, 0.092, 0.062), 1.0),
    "tronc": ((0.082, 0.056, 0.042), 1.0),
    "coupe": ((0.300, 0.205, 0.120), 1.0),
    "sapin": ((0.026, 0.062, 0.044), 1.0),
    "sapin_clair": ((0.042, 0.090, 0.056), 1.0),
    "feuillu": ((0.088, 0.112, 0.034), 1.0),
    "feuillu_clair": ((0.175, 0.148, 0.046), 1.0),
    "fleur_blanche": ((0.42, 0.40, 0.36), 1.0),
    "fleur_jaune": ((0.420, 0.290, 0.090), 1.0),
    "fleur_rose": ((0.200, 0.140, 0.380), 1.0),
    "caillou": ((0.200, 0.205, 0.220), 1.0),
    # Village
    "enduit": ((0.350, 0.310, 0.255), 1.0),
    "colombage": ((0.062, 0.040, 0.030), 1.0),
    "porte_bois": ((0.082, 0.056, 0.042), 1.0), "porte_pierre": ((0.215, 0.215, 0.225), 1.0),
    "bois": ((0.165, 0.105, 0.064), 1.0),
    "pierre": ((0.215, 0.215, 0.225), 1.0),
    "pierre_sombre": ((0.110, 0.114, 0.130), 1.0),
    "tuile_toit": ((0.165, 0.058, 0.040), 1.0),
    "ardoise": ((0.058, 0.070, 0.100), 1.0),
    "chaume": ((0.265, 0.200, 0.115), 1.0),
    # Nuances des toits : chaque tuile est posée à la main, aucune n'a tout à fait la même teinte.
    "tuile_toit_b": ((0.195, 0.074, 0.048), 1.0),
    "tuile_toit_c": ((0.135, 0.048, 0.036), 1.0),
    "ardoise_b": ((0.072, 0.086, 0.118), 1.0),
    "ardoise_c": ((0.048, 0.058, 0.084), 1.0),
    "chaume_b": ((0.300, 0.230, 0.135), 1.0),
    "chaume_c": ((0.225, 0.168, 0.095), 1.0),
    "vitre": ((0.10, 0.15, 0.25), 0.4),
    "lueur": ((1.00, 0.72, 0.30), 1.0),
    "braise": ((1.00, 0.40, 0.08), 1.0),
    "volet": ((0.040, 0.082, 0.130), 1.0),
    "toile_rouge": ((0.240, 0.036, 0.040), 1.0),
    "toile_creme": ((0.400, 0.350, 0.270), 1.0),
    "metal": ((0.160, 0.175, 0.215), 0.5),
    "or": ((0.62, 0.42, 0.12), 0.5),
    # Cristaux de mana : l'accent « Bleu d'éveil » de la charte, dans le monde.
    "mana": ((0.05, 0.40, 1.00), 0.4),
    "cendre": ((0.05, 0.05, 0.06), 1.0),
}

# Matériaux lumineux (fenêtres éclairées, foyer de la forge) : couleur d'émission et intensité.
EMISSIVE = {"lueur": 1.5, "braise": 3.0, "mana": 2.2}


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
    # Volumes fermés : on n'affiche que l'extérieur. Deux pièces qui se touchent ne se disputent
    # alors plus la même surface (c'est ce qui faisait clignoter murs et toits).
    mat.use_backface_culling = name not in FLAT_UP
    return mat


# Écart (m, à l'échelle 1) laissé entre deux surfaces qui se superposaient.
SKIN = 0.004


def overlap_area(a, b, normal):
    """Aire commune de deux faces convexes d'un même plan (découpe de Sutherland-Hodgman)."""
    u = normal.orthogonal().normalized()
    v = normal.cross(u)
    pa, pb = [[(p.dot(u), p.dot(v)) for p in points] for points in (a, b)]
    area = lambda q: sum(q[i][0] * q[(i + 1) % len(q)][1] - q[(i + 1) % len(q)][0] * q[i][1] for i in range(len(q))) / 2
    if area(pb) < 0:
        pb.reverse()
    for i in range(len(pb)):
        (x0, y0), (x1, y1) = pb[i], pb[(i + 1) % len(pb)]
        side = lambda p: (x1 - x0) * (p[1] - y0) - (y1 - y0) * (p[0] - x0)
        cut = []
        for j in range(len(pa)):
            p, q = pa[j], pa[(j + 1) % len(pa)]
            sp, sq = side(p), side(q)
            if sp >= 0:
                cut.append(p)
            if (sp > 0 > sq) or (sp < 0 < sq):
                t = sp / (sp - sq)
                cut.append((p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t))
        pa = cut
        if len(pa) < 3:
            return 0.0
    return abs(area(pa))


# Matériaux des pièces plates à orienter vers le haut (voir Builder.finish).
FLAT_UP = {"chemin", "fleur_blanche", "fleur_rose"}


class Builder:
    """Accumule la géométrie d'un modèle dans un bmesh, avec un index de matériau par face."""

    def __init__(self):
        self.bm = bmesh.new()
        self.materials = []
        self.pieces = 0  # chaque volume ajouté a son numéro : on ne soude jamais deux volumes
        self.piece = self.bm.faces.layers.int.new("piece")

    def solid(self, verts, faces, mat_of):
        """Volume fermé : ses sommets sont partagés par ses faces, mais jamais avec un autre volume."""
        self.pieces += 1
        made = []
        for k, ids in enumerate(faces):
            f = self.bm.faces.new([verts[i] for i in ids])
            f.material_index = self.slot(mat_of(k))
            f[self.piece] = self.pieces
            made.append(f)
        bmesh.ops.recalc_face_normals(self.bm, faces=made)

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
        # Un modèle rapporté (toit du beffroi) peut contenir plusieurs volumes : on les garde séparés.
        layer = other_bm.faces.layers.int.get("piece")
        groups = {}
        for f in other_bm.faces:
            groups.setdefault(f[layer] if layer else 0, []).append(f)
        for faces in groups.values():
            self.pieces += 1
            made = []
            for f in faces:
                nf = self.bm.faces.new([mapping[v] for v in f.verts])
                nf.material_index = self.slot(mat_of_face(f))
                nf[self.piece] = self.pieces
                made.append(nf)
            bmesh.ops.recalc_face_normals(self.bm, faces=made)

    def separate_surfaces(self):
        """Nettoyage systématique : deux faces posées exactement au même endroit clignotent.

        On cherche les faces de volumes différents, dans le même plan et de même orientation, qui
        se recouvrent ; la plus récente (le détail posé sur le mur) avance de quelques millimètres.
        """
        moved = 0
        for _ in range(8):
            planes = {}
            for f in self.bm.faces:
                n = f.normal
                planes.setdefault((round(n.x, 2) + 0.0, round(n.y, 2) + 0.0, round(n.z, 2) + 0.0), []).append((n.dot(f.verts[0].co), f))
            shifts = {}
            for faces in planes.values():
                faces.sort(key=lambda item: item[0])
                for i, (da, a) in enumerate(faces):
                    for db, b in faces[i + 1:]:
                        if db - da > SKIN * 0.6:
                            break
                        if a[self.piece] != b[self.piece] and overlap_area([v.co for v in a.verts], [v.co for v in b.verts], a.normal) > 2e-5:
                            front = a if a[self.piece] > b[self.piece] else b
                            shifts[front] = max(shifts.get(front, 0), db - da + SKIN if front is a else SKIN - (db - da))
            if not shifts:
                return moved, 0
            for f, d in shifts.items():
                offset = f.normal * d
                for v in f.verts:
                    v.co += offset
                moved += 1
            self.bm.normal_update()
        return moved, len(shifts)

    def finish(self, name):
        # Faces isolées (tuiles, collines) : on les soude entre elles. Les volumes fermés sont déjà propres.
        loose = [f for f in self.bm.faces if f[self.piece] == 0]
        if loose:
            bmesh.ops.remove_doubles(self.bm, verts=list({v for f in loose for v in f.verts}), dist=0.0005)
            bmesh.ops.recalc_face_normals(self.bm, faces=[f for f in self.bm.faces if f[self.piece] == 0])
        self.bm.normal_update()
        # Pièces plates posées sur la tuile (sentier, pétales) : îlots ouverts dont le recalcul
        # ci-dessus ne sait pas deviner le dessus. On les force à regarder vers le ciel.
        for f in self.bm.faces:
            if self.materials[f.material_index] in FLAT_UP and f.normal.z < 0:
                f.normal_flip()
        moved, left = self.separate_surfaces()
        if moved:
            print(f"NETTOYAGE : {name}, {moved} surfaces superposées écartées" + (f", {left} restantes !" if left else ""))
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


def finish_surface(obj, path):
    """Finition commune : chanfreins et ombres de contact, réglés selon la taille réelle des objets."""
    import atelier

    kind, name = os.path.basename(os.path.dirname(path)), os.path.basename(path)
    if kind == "tiles":
        return  # le sol se peint dans son shader, et les tuiles doivent s'emboîter au millimètre
    if kind == "nature":
        atelier.chisel(obj, bevel=.004 if name.startswith("rock") else 0, longest=9, reach=.22, floor=.42)
    elif name == "mug.glb":
        atelier.chisel(obj, bevel=.0035, longest=9, reach=.08, floor=.5)
    elif kind == "tavern":
        atelier.chisel(obj, bevel=.004, longest=.6, reach=.30, floor=.5, ground=name.startswith("floor"))
    elif kind == "hall":
        atelier.chisel(obj, bevel=.012, longest=1.3, reach=.7, floor=.45, ground=name.startswith(("hall_table", "hall_bar", "hall_desk")))
    elif kind == "house":
        atelier.chisel(obj, bevel=.007, longest=.9, reach=.4, floor=.5, ground=not name.startswith(("wall_", "croisee_", "mine_", "ville_", "manoir_")))
    elif kind == "cults":
        atelier.chisel(obj, bevel=.006, longest=3 if "sanctuary" in name or name == "great_statue.glb" else 1.4 if name == "spire.glb" else .5, reach=.35, floor=.5)
    elif kind == "revival":
        # Des centaines de bardeaux et de pierres par maison : sans chanfrein, l'arête suffit.
        atelier.chisel(obj, bevel=0, longest=2.4, reach=.7, floor=.42)
    elif kind == "wayside":
        # Vus de loin, et plusieurs à la fois : peu de triangles.
        atelier.chisel(obj, bevel=0, longest=4, reach=.9, floor=.5)
    elif kind in ("gestures", "gather"):
        atelier.chisel(obj, bevel=.0012, longest=9, reach=.04, floor=.5, ground=False)
    else:
        atelier.chisel(obj, bevel=.0045, longest=.32, reach=.2, floor=.45)


def export(obj, path):
    finish_surface(obj, path)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True,
                              export_vertex_color="ACTIVE", export_active_vertex_color_when_no_material=True)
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
    scale = Vector((rng.uniform(1.0, 1.25), rng.uniform(0.8, 1.0), rng.uniform(0.80, 1.05)))
    b = Builder()

    def mat(f):
        if mossy and f.normal.z > 0.86:
            return "mousse"
        return "roche_sombre" if f.normal.z < -0.2 else "roche"

    b.merge(ico, mat, lambda co: Vector((co.x * scale.x, co.y * scale.y, (co.z + 0.35) * scale.z)))
    ico.free()
    obj = b.finish(name)
    # Taille d'une case : ~0,3 m de large.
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
    """Sapin élancé : tronc visible, cinq étages de branches en étoile qui retombent, cime penchée."""
    add_trunk(b, base, height * 0.42, height * 0.032)
    lean = Vector((rng.uniform(-.05, .05), rng.uniform(-.05, .05), 0))
    tiers = 5
    for k in range(tiers):
        t = k / (tiers - 1)
        z0, r, h = 0.20 + 0.60 * t, (0.215 - 0.145 * t) * rng.uniform(.9, 1.1), 0.27 - 0.06 * t
        arms, turn = 6, rng.uniform(0, math.tau)
        center = base + (lean * z0 + Vector((0, 0, z0))) * height
        tip = base + (lean * (z0 + h) * 1.3 + Vector((0, 0, z0 + h))) * height
        verts = [b.bm.verts.new(center + Vector((0, 0, .04 * height)))]
        for i in range(arms * 2):
            a = turn + i / (arms * 2) * math.tau
            # Pointes longues et tombantes, creux rentrés : une silhouette déchiquetée.
            rr, drop = (r * rng.uniform(.88, 1.18), -.045) if i % 2 == 0 else (r * .55, .02)
            verts.append(b.bm.verts.new(center + Vector((math.cos(a) * rr, math.sin(a) * rr, drop * rng.uniform(.6, 1.3))) * height))
        verts.append(b.bm.verts.new(tip))
        n = arms * 2
        faces = [(0, 1 + (i + 1) % n, 1 + i) for i in range(n)] + [(1 + i, 1 + (i + 1) % n, n + 1) for i in range(n)]
        b.solid(verts, faces, lambda f, k=k: "sapin_clair" if k >= 3 and f >= n else "sapin")


def add_limb(b, start, end, r0, r1, sides=5):
    """Branche : tronc de cône entre deux points."""
    axis = end - start
    u = axis.orthogonal().normalized()
    v = axis.normalized().cross(u)
    verts = [b.bm.verts.new(c + (u * math.cos(i / sides * math.tau) + v * math.sin(i / sides * math.tau)) * r) for c, r in ((start, r0), (end, r1)) for i in range(sides)]
    faces = [tuple(range(sides)), tuple(range(2 * sides - 1, sides - 1, -1))] + [(i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)]
    b.solid(verts, faces, lambda k: "tronc")


def add_broadleaf(b, base, height, rng, leaves=True):
    """Chêne tordu : tronc coudé, trois ou quatre branches, houppiers aplatis et anguleux (ou arbre mort)."""
    knee = base + Vector((rng.uniform(-.06, .06), rng.uniform(-.06, .06), .24)) * height
    fork = knee + Vector((rng.uniform(-.07, .07), rng.uniform(-.07, .07), .17)) * height
    add_limb(b, base - Vector((0, 0, .02)) * height, knee, .058 * height, .040 * height, 6)
    add_limb(b, knee, fork, .040 * height, .032 * height, 6)
    count = 4 if leaves else 5
    turn = rng.uniform(0, math.tau)
    for k in range(count):
        a = turn + k / count * math.tau + rng.uniform(-.3, .3)
        reach, rise = rng.uniform(.17, .25), rng.uniform(.16, .36)
        end = fork + Vector((math.cos(a) * reach, math.sin(a) * reach, rise)) * height
        add_limb(b, fork, end, .024 * height, .008 * height, 4)
        if not leaves:
            for _ in range(2):
                twig = fork.lerp(end, rng.uniform(.45, .8))
                add_limb(b, twig, twig + Vector((rng.uniform(-.1, .1), rng.uniform(-.1, .1), rng.uniform(.05, .13))) * height, .010 * height, .003 * height, 3)
            continue
        ico = bmesh.new()
        bmesh.ops.create_icosphere(ico, subdivisions=2 if k == 0 else 1, radius=1.0)
        for v in ico.verts:
            v.co *= rng.uniform(.78, 1.16)
        r = rng.uniform(.17, .23) * (1.25 if k == 0 else 1)
        spot = (fork + Vector((0, 0, .33)) * height) if k == 0 else end
        b.merge(ico, lambda f: "feuillu_clair" if f.normal.z > .62 else "feuillu",
                lambda co, r=r, spot=spot: spot + Vector((co.x * r, co.y * r, co.z * r * .62)) * height)
        ico.free()


def tree(name, kind, seed):
    rng = random.Random(seed)
    b = Builder()
    if kind == "dead":
        add_broadleaf(b, Vector((0, 0, 0)), 1.1, rng, leaves=False)
    else:
        (add_pine if kind == "pine" else add_broadleaf)(b, Vector((0, 0, 0)), 1.1, rng)
    return b.finish(name)


def stump(name, seed, moss=True):
    """Souche coupée à hauteur de genou (1 unité = 1 m) : racines, cernes clairs, éclat de bois et champignons."""
    rng = random.Random(seed)
    b = Builder()
    n, height = 10, rng.uniform(.42, .56)
    rings = []
    for z, r in ((-.06, .46), (.10, .355), (height * .6, .315), (height, .325)):
        rings.append([Vector((math.cos(i / n * math.tau) * r * rng.uniform(.93, 1.07), math.sin(i / n * math.tau) * r * rng.uniform(.93, 1.07), z + (rng.uniform(-.03, .03) if z == height else 0))) for i in range(n)])
    for low, high in zip(rings, rings[1:]):
        for i in range(n):
            b.face([low[i], low[(i + 1) % n], high[(i + 1) % n], high[i]], "tronc")
    inner = [Vector((p.x * .82, p.y * .82, p.z + .012)) for p in rings[-1]]
    core = [Vector((p.x * .42, p.y * .42, height + .016)) for p in rings[-1]]
    for i in range(n):
        j = (i + 1) % n
        b.face([rings[-1][i], rings[-1][j], inner[j], inner[i]], "tronc")
        b.face([inner[i], inner[j], core[j], core[i]], "coupe")
    b.face(core, "bois")
    for k in range(5):  # racines qui s'écartent
        a = k / 5 * math.tau + rng.uniform(-.25, .25)
        way = Vector((math.cos(a), math.sin(a), 0))
        add_limb(b, way * .26 + Vector((0, 0, .15)), way * rng.uniform(.56, .70) + Vector((0, 0, -.05)), .105, .035, 5)
    if moss:
        a = rng.uniform(0, math.tau)
        for k in range(3):
            p = Vector((math.cos(a + k * .5), math.sin(a + k * .5), 0)) * .31 + Vector((0, 0, height - .05 - .10 * k))
            add_rock(b, p, .085, rng, "mousse", .7)
    for k in range(2):
        a = rng.uniform(0, math.tau)
        x, y = math.cos(a) * .47, math.sin(a) * .47
        cylinder(b, x, y, 0, .09, .018, "toile_creme", segments=5)
        cylinder(b, x, y, .08, .125, .058, "toile_rouge", segments=7, top_radius=.012)
    return b.finish(name)


def fallen_log(name, seed):
    """Tronc couché en travers de la case, un bout de branche dressé, mousse sur le dos."""
    rng = random.Random(seed)
    b = Builder()
    add_limb(b, Vector((-.72, -.05, .19)), Vector((.70, .07, .17)), .20, .165, 9)
    add_limb(b, Vector((.20, .03, .26)), Vector((.32, .12, .62)), .055, .022, 5)
    add_limb(b, Vector((-.30, -.02, .26)), Vector((-.42, -.24, .45)), .045, .015, 5)
    for x, r, side in ((-.725, .165, -1), (.705, .135, 1)):  # coupes claires
        c = Vector((x, -.05 if side < 0 else .07, .19 if side < 0 else .17))
        ring = [c + Vector((0, math.cos(i / 9 * math.tau) * r, math.sin(i / 9 * math.tau) * r)) for i in range(9)]
        b.face(ring if side > 0 else ring[::-1], "coupe")
    for x in (-.45, -.12, .42):
        add_rock(b, Vector((x, rng.uniform(-.05, .05), .335)), rng.uniform(.10, .15), rng, "mousse", .45)
    return b.finish(name)


def sapling(name, kind, seed, height):
    """Jeune arbre des cartes de combat, à l'échelle 1 : il bouche la vue sans dépasser les combattants."""
    rng = random.Random(seed)
    b = Builder()
    (add_pine if kind == "pine" else add_broadleaf)(b, Vector((0, 0, 0)), height, rng)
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


def hill(name, seed, pine_share):
    """Colline : deux terrasses herbeuses à flancs rocheux, quelques arbres et un affleurement de cristal."""
    rng = random.Random(seed)
    b = Builder()
    tops = []
    for cx, cy, r, h in ((0.0, 0.0, 0.86, 0.26), (rng.uniform(-.16, .16), rng.uniform(-.16, .16), 0.54, 0.56)):
        base, top = [], []
        for i in range(9):
            a = i / 9 * math.tau + rng.uniform(-.12, .12)
            k = rng.uniform(.90, 1.06)
            base.append(Vector((cx + math.cos(a) * r * k, cy + math.sin(a) * r * k, 0)))
            top.append(Vector((cx + math.cos(a) * r * k * .80, cy + math.sin(a) * r * k * .80, h * rng.uniform(.92, 1.05))))
        crown = Vector((cx, cy, h * 1.10))
        for i in range(9):
            j = (i + 1) % 9
            b.face([base[i], base[j], top[j], top[i]], "roche" if rng.random() < .55 else "roche_sombre")
            b.face([top[i], top[j], crown], "herbe")
        tops.append((cx, cy, r, h))
    for level, count in ((0, 3), (1, 2)):
        cx, cy, r, h = tops[level]
        for k in range(count):
            a = rng.uniform(0, math.tau) if level else k / 3 * math.tau + rng.uniform(-.3, .3)
            d = r * (.70 if level == 0 else .32)
            spot = Vector((cx * (level > 0) + math.cos(a) * d, cy * (level > 0) + math.sin(a) * d, h * .96))
            (add_pine if rng.random() < pine_share else add_broadleaf)(b, spot, rng.uniform(.50, .72), rng)
    a = rng.uniform(0, math.tau)
    for k in range(3):
        crystal(b, math.cos(a + k * .16) * .80, math.sin(a + k * .16) * .80, .02, .035, .13 + .07 * (k == 1), (math.cos(a) * .3, math.sin(a) * .3))
    return b.finish(name)


def build_combat_props(out):
    folder = os.path.join(out, "nature")
    for build in (lambda: stump("stump_a", 501), lambda: stump("stump_b", 502, False), lambda: fallen_log("fallen_log", 503),
                  lambda: sapling("sapling_pine_a", "pine", 511, 2.15), lambda: sapling("sapling_pine_b", "pine", 512, 1.85), lambda: sapling("sapling_broad", "broad", 513, 1.75)):
        clear_scene()
        obj = build()
        export(obj, os.path.join(folder, obj.name.split(".")[0] + ".glb"))


def build_nature(out):
    folder = os.path.join(out, "nature")
    build_combat_props(out)
    for name, seed, mossy in (("rock_a", 101, False), ("rock_b", 102, True), ("rock_c", 103, False), ("rock_d", 104, True)):
        clear_scene()
        export(rock(name, seed, mossy), os.path.join(folder, name + ".glb"))
    for name, kind, seed in (("pine_a", "pine", 201), ("pine_b", "pine", 202), ("broadleaf_a", "broad", 203),
                             ("broadleaf_b", "broad", 204), ("dead_tree", "dead", 205)):
        clear_scene()
        export(tree(name, kind, seed), os.path.join(folder, name + ".glb"))
    for name, seed, share in (("grove_a", 301, 0.8), ("grove_b", 302, 0.3), ("grove_c", 303, 0.6)):
        clear_scene()
        export(grove(name, seed, share), os.path.join(folder, name + ".glb"))

    for name, seed, share in (("hill_a", 401, 0.8), ("hill_b", 402, 0.25)):
        clear_scene()
        export(hill(name, seed, share), os.path.join(folder, name + ".glb"))


# ---------------------------------------------------------------------------------------------
# Village : petit jeu de briques (boîtes, prismes, toits) et les bâtiments assemblés avec.
# Façade principale (porte) tournée vers +Y en Blender, soit -Z dans Godot, convention du code du village.
# ---------------------------------------------------------------------------------------------

def prism(b, poly, direction, mat):
    """Prisme fermé : polygone plan extrudé selon direction (mur pignon, pan de toit…)."""
    n = len(poly)
    verts = [b.bm.verts.new(p) for p in poly] + [b.bm.verts.new(p + direction) for p in poly]
    faces = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))]
    faces += [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    b.solid(verts, faces, lambda k: mat)


def box(b, x0, y0, z0, x1, y1, z1, mat):
    prism(b, [Vector((x0, y0, z0)), Vector((x1, y0, z0)), Vector((x1, y1, z0)), Vector((x0, y1, z0))],
          Vector((0, 0, z1 - z0)), mat)


def cylinder(b, x, y, z0, z1, radius, mat, segments=8, top_radius=None):
    cyl = bmesh.new()
    bmesh.ops.create_cone(cyl, cap_ends=True, segments=segments, radius1=radius,
                          radius2=radius if top_radius is None else top_radius, depth=z1 - z0)
    b.merge(cyl, lambda f: mat, lambda co: Vector((x + co.x, y + co.y, co.z + (z0 + z1) / 2)))
    cyl.free()


def crystal(b, x, y, z, radius, height, tilt=(0.0, 0.0), mat="mana"):
    """Cristal de mana : prisme à cinq pans terminé en pointe, éventuellement penché."""
    def lean(co):
        t = max(co.z, 0)
        return Vector((x + co.x + tilt[0] * t, y + co.y + tilt[1] * t, z + co.z))
    for z0, h, r0, r1 in ((-0.35 * height, 0.35 * height, 0.35 * radius, radius), (0, 0.55 * height, radius, 0.85 * radius), (0.55 * height, 0.45 * height, 0.85 * radius, 0)):
        cone = bmesh.new()
        bmesh.ops.create_cone(cone, cap_ends=True, segments=5, radius1=r0, radius2=r1, depth=h)
        b.merge(cone, lambda f: mat, lambda co, zz=z0 + h / 2: lean(Vector((co.x, co.y, co.z + zz))))
        cone.free()


def shingles(b, quad, mat):
    """Rangs de tuiles qui se recouvrent sur un pan de toit ; quad : bas gauche, bas droit, haut droit, haut gauche."""
    rng = random.Random(round(quad[1].x * 1000) + round(quad[0].y * 777))
    along, up = quad[1] - quad[0], quad[3] - quad[0]
    out = along.cross(up).normalized()
    out = out if out.z > 0 else -out
    rows, cols = max(2, round(up.length / 0.085)), max(3, round(along.length / 0.105))
    for r in range(rows):
        # Un rang sur deux est décalé d'une demi-tuile, comme sur un vrai toit.
        cuts = [0.0] + [(c + (0.5 if r % 2 else 1.0)) / cols + rng.uniform(-.006, .006) for c in range(cols - (0 if r % 2 else 1))] + [1.0]
        for left, right in zip(cuts, cuts[1:]):
            low, high = (r - rng.uniform(.04, .14)) / rows if r else -0.02, (r + 1) / rows
            thick, shade = rng.uniform(.011, .017), rng.random()
            gap = 0.0022 / along.length
            points = [quad[0] + along * u + up * v + out * h for u, v, h in ((left + gap, low, thick), (right - gap, low, thick), (right - gap, high, .003), (left + gap, high, .003))]
            prism(b, points, -out * .010, mat + "_b" if shade > .72 else mat + "_c" if shade < .24 else mat)


def gable_roof(b, x0, x1, half_depth, z_eave, rise, mat, overhang=0.07, thick=0.05, gable_mat="enduit"):
    """Toit à deux pans, faîtage selon X : deux pans épais qui débordent, pignons fermés."""
    slope = rise / half_depth
    z_low = z_eave - overhang * slope
    for side in (-1, 1):
        eave_y = side * (half_depth + overhang)
        quad = [Vector((x0 - overhang, eave_y, z_low)), Vector((x1 + overhang, eave_y, z_low)),
                Vector((x1 + overhang, 0, z_eave + rise)), Vector((x0 - overhang, 0, z_eave + rise))]
        prism(b, quad, Vector((0, 0, -thick)), mat)
        if mat + "_b" in PALETTE:
            shingles(b, quad, mat)
    if mat + "_b" in PALETTE:
        # Faîtière : des tuiles rondes à cheval sur les deux pans.
        z, x, k = z_eave + rise, x0 - overhang, 0
        while x < x1 + overhang - 0.02:
            end = min(x + 0.115, x1 + overhang)
            lift = 0.004 * (k % 2)
            roll = [Vector((x, 0.034 * math.cos(a), z - 0.012 + lift + 0.036 * math.sin(a))) for a in (0, 0.8, math.pi / 2, math.pi - 0.8, math.pi)]
            prism(b, roll, Vector((end - x + 0.004, 0, 0)), mat + "_c")
            x, k = end, k + 1
    for x, d in ((x0, 0.001), (x1, -0.001)):
        # Le pignon s'arrête sous les pans, sinon son arête dépasse entre les tuiles.
        tri = [Vector((x + d, -half_depth + .03, z_eave)), Vector((x + d, half_depth - .03, z_eave)), Vector((x + d, 0, z_eave + rise - .03 * slope))]
        prism(b, tri, Vector((-d * 20, 0, 0)), gable_mat)


def window(b, x, y_face, z, w=0.13, h=0.16, lit=False, shutters=True):
    """Fenêtre sur la façade +Y (y_face = plan du mur) : cadre, vitre, volets ouverts."""
    box(b, x - w / 2 - 0.02, y_face, z - h / 2 - 0.02, x + w / 2 + 0.02, y_face + 0.02, z + h / 2 + 0.02, "colombage")
    box(b, x - w / 2, y_face + 0.02, z - h / 2, x + w / 2, y_face + 0.028, z + h / 2, "lueur" if lit else "vitre")
    box(b, x - 0.006, y_face + 0.026, z - h / 2, x + 0.006, y_face + 0.034, z + h / 2, "colombage")
    box(b, x - w / 2 - 0.03, y_face, z - h / 2 - 0.032, x + w / 2 + 0.03, y_face + 0.042, z - h / 2 - 0.014, "bois")
    if shutters:
        for s in (-1, 1):
            sx = x + s * (w / 2 + 0.02 + w * 0.3)
            box(b, sx - w * 0.28, y_face, z - h / 2, sx + w * 0.28, y_face + 0.018, z + h / 2, "volet")


def door(b, x, y_face, w=0.17, h=0.28, mat="bois"):
    box(b, x - w / 2 - 0.025, y_face, 0, x + w / 2 + 0.025, y_face + 0.02, h + 0.025, "colombage")
    box(b, x - w / 2, y_face + 0.02, 0, x + w / 2, y_face + 0.03, h, mat)
    for z in (h * .22, h * .74):
        box(b, x - w / 2 + 0.004, y_face + 0.028, z, x + w / 2 - 0.02, y_face + 0.035, z + 0.016, "metal")
    cylinder(b, x + w * .32, y_face + 0.036, h * .46, h * .50, 0.009, "or", segments=6)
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
    # Écharpes : les pièces obliques qui raidissent les angles, sur les quatre faces.
    height = (z1 - z0) / floors
    for k in range(floors):
        low, high = z0 + height * k + (0.09 if k == 0 else 0.02), z0 + height * (k + 1) - 0.05
        reach = min(0.17, (high - low) * .62)
        for s in (-1, 1):
            for y, d in ((y0, -0.007), (y1, 0.007)):
                x = x0 if s < 0 else x1
                prism(b, [Vector((x, y - abs(d), high - reach * 1.5)), Vector((x - s * reach, y - abs(d), high)), Vector((x - s * (reach + .04), y - abs(d), high)), Vector((x, y - abs(d), high - reach * 1.5 - .055))], Vector((0, 2 * abs(d), 0)), "colombage")
            for x in (x0, x1):
                y = y0 if s < 0 else y1
                prism(b, [Vector((x - .007, y, high - reach * 1.5)), Vector((x - .007, y - s * reach, high)), Vector((x - .007, y - s * (reach + .04), high)), Vector((x - .007, y, high - reach * 1.5 - .055))], Vector((.014, 0, 0)), "colombage")
    # Quelques pierres du soubassement ressortent.
    rng = random.Random(round((x1 - x0) * 100) + floors)
    if z0 < .2:
        for k in range(14):
            size, z = rng.uniform(.035, .065), rng.uniform(.015, .045)
            if k % 2:
                x, y = rng.uniform(x0, x1 - size), rng.choice((y0 - .027, y1 + .002))
                box(b, x, y, z - .012, x + size, y + .025, z + .022, "pierre_sombre" if k % 4 == 1 else "pierre")
            else:
                x, y = rng.choice((x0 - .027, x1 + .002)), rng.uniform(y0, y1 - size)
                box(b, x, y, z - .012, x + .025, y + size, z + .022, "pierre_sombre" if k % 4 else "pierre")


# Demi-largeurs hors tout : une fenêtre avec ses volets, une porte avec son cadre.
WINDOW_REACH = 0.161
DOOR_REACH = 0.11


def house(name, w, d, wall_h, rise, roof_mat, floors=1, chimney=True, lit=False, seed=0):
    rng = random.Random(seed)
    b = Builder()
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    timber_walls(b, x0, y0, x1, y1, 0.0, wall_h, floors)
    gable_roof(b, x0, x1, d / 2, wall_h, rise, roof_mat)
    # Une petite façade n'a la place que d'une fenêtre à côté de la porte : volets et chambranle ne se touchent pas.
    ground = (x1 - 0.2,) if w < 1 else (x0 + w * 0.22, x1 - w * 0.22)
    door_x = min(rng.uniform(-0.1, 0.1) * w, ground[-1] - WINDOW_REACH - DOOR_REACH - 0.01)
    door(b, door_x, y1)
    for k in range(floors):
        z = wall_h * (k + 0.55) / floors
        xs = (x0 + w * 0.22, x1 - w * 0.22) if k > 0 else ground
        for x in xs:
            window(b, x, y1, z, lit=lit)
        # Fenêtre sur le pignon, sans volets (le mur latéral regarde +X : on tourne la pièce).
    if chimney:
        cx = x1 - w * 0.2
        box(b, cx - 0.07, -0.12, wall_h, cx + 0.07, 0.02, wall_h + rise + 0.18, "pierre")
        box(b, cx - 0.085, -0.135, wall_h + rise + 0.15, cx + 0.085, 0.035, wall_h + rise + 0.2, "pierre_sombre")
    # Jardinière ou tonneau près de la porte : un détail de vie.
    room = min(0.2, door_x - DOOR_REACH - 0.03 - (x0 + 0.05))
    box(b, x0 + 0.05, y1 + 0.005, 0.0, x0 + 0.05 + room, y1 + 0.09, 0.08, "bois")
    for k in range(4):
        add_rock(b, Vector((x0 + 0.05 + room * (0.15 + k * 0.235), y1 + 0.05, 0.09)), 0.025, rng, mat=("fleur_rose", "fleur_jaune", "feuillu")[k % 3], squash=1.0)
    return b.finish(name)


def tavern():
    """Auberge : deux niveaux, étage en encorbellement, fenêtres éclairées, tonneaux (l'enseigne : generer_enseignes.py)."""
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
    for k, x in enumerate((x0 + 0.1, x0 + 0.27)):
        cylinder(b, x, y1 + 0.12, 0.0, 0.125, 0.05, "bois", segments=8)
        cylinder(b, x, y1 + 0.12, 0.035, 0.05, 0.053, "metal", segments=8)
    return b.finish("tavern")


def guild_hall():
    """Hall de la guilde : soubassement de pierre, haut toit d'ardoise, avant-corps à pignon, bannières rouges."""
    b = Builder()
    w, d = 1.24, 1.05
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    box(b, x0 - 0.02, y0 - 0.02, 0, x1 + 0.02, y1 + 0.02, 0.30, "pierre")
    box(b, x0 - 0.035, y0 - 0.035, 0.30, x1 + 0.035, y1 + 0.035, 0.335, "pierre_sombre")
    timber_walls(b, x0, y0, x1, y1, 0.335, 0.84, 1)
    gable_roof(b, x0, x1, d / 2, 0.84, 0.50, "ardoise")
    # Avant-corps : la porte, sous un pignon tourné vers la place.
    pw, py = 0.25, y1 + 0.16
    box(b, -pw, y1 - 0.05, 0, pw, py, 0.70, "pierre")
    porch = Builder()
    gable_roof(porch, y1 - 0.30, py + 0.01, pw + 0.02, 0.70, 0.30, "ardoise", overhang=0.05, gable_mat="enduit")
    turn = Matrix.Rotation(math.radians(90), 3, "Z")
    b.merge(porch.bm, lambda f: porch.materials[f.material_index], lambda co: turn @ co)
    porch.bm.free()
    door(b, 0.0, py, w=0.24, h=0.36)
    # L'emblème : un hexagone doré, une pointe vers le haut.
    ring = [(math.sin(math.radians(60 * k)), math.cos(math.radians(60 * k))) for k in range(6)]
    for (ax, az), (cx, cz) in zip(ring, ring[1:] + ring[:1]):
        prism(b, [Vector((px * k, py + 0.012, 0.58 + pz * k)) for px, pz, k in ((ax, az, .062), (cx, cz, .062), (cx, cz, .080), (ax, az, .080))], Vector((0, 0.014, 0)), "or")
    prism(b, [Vector((dx, py + 0.012, 0.58 + dz)) for dx, dz in ((-.032, -.032), (0, -.014), (.032, -.032), (0, .046))], Vector((0, 0.014, 0)), "or")
    for x in (-0.44, 0.44):
        window(b, x, y1, 0.50, w=0.15, h=0.20, lit=True, shutters=False)
        # Bannière de part et d'autre, à la potence.
        side = 1 if x > 0 else -1
        bx = x - side * 0.135
        box(b, bx - 0.055, y1 + 0.055, 0.775, bx + 0.055, y1 + 0.070, 0.790, "colombage")
        box(b, bx - 0.006, y1, 0.776, bx + 0.006, y1 + 0.070, 0.788, "colombage")
        prism(b, [Vector((bx - 0.045, y1 + 0.056, 0.775)), Vector((bx + 0.045, y1 + 0.056, 0.775)), Vector((bx + 0.045, y1 + 0.056, 0.46)), Vector((bx, y1 + 0.056, 0.41)), Vector((bx - 0.045, y1 + 0.056, 0.46))], Vector((0, 0.010, 0)), "toile_rouge")
        prism(b, [Vector((bx + dx * .8, y1 + 0.068, 0.62 + dz * .8)) for dx, dz in ((-.032, -.032), (0, -.014), (.032, -.032), (0, .046))], Vector((0, 0.006, 0)), "or")
    for cx in (x0 + 0.16, x1 - 0.16):
        box(b, cx - 0.06, -0.12, 0.9, cx + 0.06, 0.02, 1.46, "pierre")
    return b.finish("guild_hall")


def belfry():
    """Beffroi du hameau : maison commune en enduit clair, tour carrée à flèche d'ardoise, cloche à découvert et fanion."""
    b = Builder()
    w, d = 0.7, 1.0  # salle orientée selon Y (porte au pied de la tour, côté +Y)
    box(b, -w / 2, -d / 2, 0, w / 2, d / 2 - 0.25, 0.62, "enduit")
    box(b, -w / 2 - 0.02, -d / 2 - 0.02, 0, w / 2 + 0.02, d / 2 - 0.23, 0.1, "pierre")
    # Toit de la salle : faîtage selon Y, construit avec gable_roof dans un repère tourné.
    roof = Builder()
    gable_roof(roof, -d / 2, d / 2 - 0.25, w / 2, 0.62, 0.38, "ardoise", gable_mat="enduit")
    rot = Matrix.Rotation(math.radians(90), 3, "Z")
    b.merge(roof.bm, lambda f: roof.materials[f.material_index], lambda co: rot @ co)
    roof.bm.free()
    # Tour.
    t = 0.38
    ty0 = d / 2 - 0.32
    box(b, -t / 2, ty0, 0, t / 2, ty0 + t, 0.70, "pierre")
    box(b, -t / 2 - 0.02, ty0 - 0.02, 0.68, t / 2 + 0.02, ty0 + t + 0.02, 0.72, "pierre_sombre")
    box(b, -t / 2 - 0.03, ty0 - 0.03, 1.0, t / 2 + 0.03, ty0 + t + 0.03, 1.06, "pierre_sombre")
    spire = bmesh.new()
    bmesh.ops.create_cone(spire, cap_ends=True, segments=4, radius1=(t / 2 + 0.05) * math.sqrt(2), radius2=0, depth=0.6)
    bmesh.ops.rotate(spire, verts=spire.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(45), 3, "Z"))
    b.merge(spire, lambda f: "ardoise", lambda co: Vector((co.x, co.y + ty0 + t / 2, co.z + 1.06 + 0.3)))
    spire.free()
    # La cloche se voit des quatre côtés, entre quatre piliers. Pas d'horloge ici : c'est un luxe de capitale (voir castle()).
    for sx in (-1, 1):
        for sy in (-1, 1):
            cx, cy = sx * (t / 2 - 0.035), ty0 + t / 2 + sy * (t / 2 - 0.035)
            box(b, cx - 0.035, cy - 0.035, 0.72, cx + 0.035, cy + 0.035, 1.01, "pierre")
    box(b, -t / 2 + 0.02, ty0 + t / 2 - 0.018, 0.955, t / 2 - 0.02, ty0 + t / 2 + 0.018, 0.99, "colombage")
    for (r0, z0), (r1, z1) in zip(((0.100, 0.775), (0.080, 0.797), (0.062, 0.850), (0.052, 0.890)), ((0.080, 0.797), (0.062, 0.850), (0.052, 0.890), (0.015, 0.920))):
        cylinder(b, 0, ty0 + t / 2, z0, z1, r0, "or", segments=10, top_radius=r1)
    cylinder(b, 0, ty0 + t / 2, 0.915, 0.96, 0.012, "metal", segments=6)
    cylinder(b, 0, ty0 + t / 2, 0.750, 0.785, 0.020, "metal", segments=6)
    box(b, -0.035, ty0 + t, 0.44, 0.035, ty0 + t + 0.01, 0.58, "vitre")
    door(b, 0.0, ty0 + t, w=0.16, h=0.3)
    for y in (-0.3, 0.0):
        for s in (-1, 1):
            box(b, s * w / 2 - 0.01, y - 0.05, 0.3, s * w / 2 + 0.01, y + 0.05, 0.5, "vitre")
    # Un fanion à deux pointes, tout d'un côté du mât : une girouette barrait la hampe et faisait une croix de loin
    # (aucun signe religieux réel dans le jeu).
    top, y = 1.06 + 0.6, ty0 + t / 2
    box(b, -0.008, y - 0.008, top - 0.03, 0.008, y + 0.008, top + 0.13, "metal")
    prism(b, [Vector((0.006, y - 0.004, top + 0.045)), Vector((0.165, y - 0.004, top + 0.030)), Vector((0.120, y - 0.004, top + 0.080)), Vector((0.165, y - 0.004, top + 0.125)), Vector((0.006, y - 0.004, top + 0.120))], Vector((0, 0.008, 0)), "mana")
    crystal(b, 0, y, top + 0.13, 0.014, 0.05)
    return b.finish("belfry")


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
        box(b, cx - w / 2 + 0.03, -d / 2 + 0.05, 0, cx + w / 2 - 0.03, d / 2 - 0.08, 0.235, "bois")
        for k in range(5):
            gx = cx - w / 2 + 0.12 + k * (w - 0.24) / 4
            goods = rng.choice(("fleur_jaune", "toile_rouge", "feuillu", "fleur_rose", "chaume"))
            add_rock(b, Vector((gx, rng.uniform(-0.12, 0.05), 0.255)), 0.05, rng, mat=goods, squash=0.8)
    for x in (-0.85, 0.8):
        box(b, x - 0.07, 0.35, 0, x + 0.07, 0.49, 0.14, "bois")
    cylinder(b, 0.05, 0.42, 0.0, 0.18, 0.08, "bois", segments=8)
    return b.finish("market")


def blacksmith():
    """Forge : atelier de pierre à toit en appentis, grande cheminée au foyer rougeoyant,
    auvent sur poteaux abritant l'enclume."""
    b = Builder()
    rng = random.Random(9)
    # Murs taillés d'un bloc sous la pente du toit, puis moellons en saillie.
    prism(b, [Vector((-0.6, -0.55, 0)), Vector((-0.6, 0.2, 0)), Vector((-0.6, 0.2, 0.47)), Vector((-0.6, -0.55, 0.69))], Vector((0.8, 0, 0)), "pierre")
    box(b, -0.62, -0.57, 0.0, 0.22, 0.22, 0.08, "pierre_sombre")
    for k in range(34):
        w, h, z = rng.uniform(.06, .11), rng.uniform(.035, .05), .12 + (k % 7) * .052
        mat = "pierre_sombre" if k % 3 == 0 else "pierre"
        if k % 2:
            x = rng.uniform(-.58, .18 - w)
            if not -.28 < x + w / 2 < .12:
                box(b, x, .195, z, x + w, .195 + rng.uniform(.010, .017), z + h, mat)
        else:
            y, x = rng.uniform(-.53, .18 - w), -.6 if k % 4 else .2
            box(b, x - .013, y, z, x + .013, y + w, z + h, mat)
    # Toit en appentis : haut à l'arrière (-Y), bas devant ; bottes de chaume en rangs.
    quad = [Vector((-0.68, 0.3, 0.5)), Vector((0.28, 0.3, 0.5)), Vector((0.28, -0.63, 0.78)), Vector((-0.68, -0.63, 0.78))]
    prism(b, quad, Vector((0, 0, -0.05)), "chaume")
    shingles(b, quad, "chaume")
    # Cheminée et foyer.
    box(b, -0.55, -0.5, 0, -0.3, -0.25, 1.0, "pierre_sombre")
    box(b, -0.5, -0.25, 0.12, -0.35, -0.24, 0.3, "braise")
    # Auvent sur deux poteaux, côté +X.
    for y in (-0.45, 0.15):
        box(b, 0.58, y - 0.025, 0, 0.63, y + 0.025, 0.5, "colombage")
    quad = [Vector((0.2, -0.52, 0.56)), Vector((0.68, -0.52, 0.48)), Vector((0.68, 0.22, 0.48)), Vector((0.2, 0.22, 0.56))]
    prism(b, quad, Vector((0, 0, -0.035)), "bois")
    # Enclume sur billot, tonneau d'eau, râtelier.
    cylinder(b, 0.42, -0.1, 0, 0.065, 0.045, "tronc", segments=8)
    box(b, 0.375, -0.12, 0.065, 0.465, -0.08, 0.095, "metal")
    box(b, 0.355, -0.13, 0.095, 0.485, -0.07, 0.112, "metal")
    cylinder(b, 0.45, 0.4, 0, 0.12, 0.055, "bois", segments=8)
    cylinder(b, 0.45, 0.4, 0.12, 0.124, 0.048, "eau", segments=8)
    box(b, -0.1, 0.2, 0, 0.12, 0.26, 0.04, "bois")
    for k in range(3):
        x = -0.07 + k * 0.08
        box(b, x - 0.005, 0.225, 0.04, x + 0.005, 0.235, 0.21, "metal")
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


def weapon_rack():
    """Râtelier de la cour, vide (1 unité = 1 m) : le jeu y pose les armes à essayer, face à +Y."""
    b = Builder()
    for x in (-1.08, 1.08):
        box(b, x - 0.06, -0.06, 0, x + 0.06, 0.06, 1.25, "colombage")
        box(b, x - 0.08, -0.3, 0, x + 0.08, 0.36, 0.08, "pierre")
    # Socle rainuré pour les manches, deux barres pour les tenir.
    box(b, -1.02, -0.06, 0.04, 1.02, 0.3, 0.12, "bois")
    box(b, -1.02, 0.25, 0.12, 1.02, 0.3, 0.17, "colombage")
    for z in (0.62, 1.05):
        box(b, -1.02, -0.035, z, 1.02, 0.035, z + 0.08, "bois")
    box(b, -1.16, -0.08, 1.25, 1.16, 0.08, 1.33, "colombage")
    for x in (-0.36, 0.36):
        box(b, x - 0.1, 0.081, 1.16, x + 0.1, 0.09, 1.31, "toile_rouge")
    return b.finish("weapon_rack")


def training_hall():
    """Centre de formation : halle ouverte sur la cour (+Y), corps de logis au fond, râteliers et bannières."""
    b = Builder()
    # Logis fermé au fond.
    timber_walls(b, -0.75, -0.55, 0.75, -0.05, 0.0, 0.5, 1)
    door(b, 0.0, -0.05, w=0.24, h=0.36)
    for x in (-0.45, 0.45):
        window(b, x, -0.05, 0.28, lit=True)
    # Préau : quatre poteaux sur dés de pierre, poutre de façade et jambes de force.
    for x in (-0.72, -0.27, 0.27, 0.72):
        box(b, x - 0.045, 0.45, 0, x + 0.045, 0.54, 0.07, "pierre")
        box(b, x - 0.028, 0.467, 0.07, x + 0.028, 0.523, 0.5, "colombage")
    box(b, -0.78, 0.46, 0.5, 0.78, 0.53, 0.56, "colombage")
    box(b, -0.78, -0.58, 0.5, 0.78, 0.53, 0.505, "bois")
    gable_roof(b, -0.75, 0.75, 0.56, 0.54, 0.42, "ardoise", gable_mat="bois")
    # Estrade de bois sous le préau.
    box(b, -0.8, -0.05, 0, 0.8, 0.6, 0.025, "bois")
    # Bannières aux deux poteaux du centre.
    for x in (-0.5, 0.5):
        box(b, x - 0.09, 0.532, 0.16, x + 0.09, 0.542, 0.47, "toile_rouge")
        box(b, x - 0.03, 0.541, 0.28, x + 0.03, 0.548, 0.36, "or")
    # Râtelier d'épées de bois, contre le mur.
    box(b, 0.62, 0.0, 0.025, 0.7, 0.36, 0.06, "colombage")
    box(b, 0.64, 0.0, 0.2, 0.68, 0.36, 0.22, "colombage")
    for k in range(5):
        y = 0.04 + k * 0.07
        box(b, 0.65, y - 0.008, 0.06, 0.665, y + 0.008, 0.33, "bois")
        box(b, 0.64, y - 0.025, 0.11, 0.675, y + 0.025, 0.125, "metal")
    # Cheminée, tonneau et bottes de paille.
    box(b, -0.62, -0.4, 0.5, -0.46, -0.24, 1.1, "pierre")
    cylinder(b, -0.68, 0.12, 0.025, 0.17, 0.06, "bois", segments=8)
    cylinder(b, -0.68, 0.12, 0.08, 0.1, 0.063, "metal", segments=8)
    box(b, -0.98, -0.2, 0, -0.8, 0.02, 0.13, "chaume")
    box(b, -0.95, -0.15, 0.13, -0.82, 0.0, 0.23, "chaume")
    return b.finish("training_hall")


def gate():
    """Porche d'entrée du hameau : deux piliers de pierre, linteau de bois, enseigne."""
    b = Builder()
    for x in (-0.7, 0.7):
        box(b, x - 0.1, -0.1, 0, x + 0.1, 0.1, 0.9, "pierre")
        box(b, x - 0.12, -0.12, 0.88, x + 0.12, 0.12, 0.94, "pierre_sombre")
    box(b, -0.85, -0.06, 0.94, 0.85, 0.06, 1.02, "colombage")
    gable_roof(b, -0.9, 0.9, 0.1, 1.02, 0.12, "tuile_toit", overhang=0.05, thick=0.03, gable_mat="colombage")
    box(b, -0.3, -0.07, 0.72, 0.3, -0.05, 0.9, "bois")
    for x in (-0.7, 0.7):  # lanternes de cristal
        crystal(b, x, -0.155, 0.66, 0.045, 0.10)
    for x in (-0.22, 0.22):
        box(b, x - 0.01, -0.06, 0.9, x + 0.01, -0.05, 0.94, "metal")
    return b.finish("gate")


def lamp_post():
    """Lampadaire (2,9 m) : mât de bois planté dans la pierre, potence de fer, lanterne suspendue."""
    b = Builder()
    cylinder(b, 0, 0, -.1, .22, .20, "pierre_sombre", segments=6, top_radius=.14)
    cylinder(b, 0, 0, .22, 2.78, .062, "colombage", segments=6, top_radius=.046)
    cylinder(b, 0, 0, 2.78, 2.90, .075, "metal", segments=6, top_radius=.01)
    prism(b, [Vector((0, -.022, 2.52)), Vector((.52, -.022, 2.62)), Vector((.52, -.022, 2.67)), Vector((0, -.022, 2.58))], Vector((0, .044, 0)), "metal")
    prism(b, [Vector((0, -.015, 2.20)), Vector((.30, -.015, 2.57)), Vector((.26, -.015, 2.58)), Vector((0, -.015, 2.27))], Vector((0, .03, 0)), "metal")
    lantern(b, .47, 0, 2.18)
    return b.finish("lamp_post")


def lantern(b, x, y, z, s=1.0):
    """Lanterne de fer et de verre : la matière « lueur » est allumée la nuit par le jeu."""
    cylinder(b, x, y, z, z + .035 * s, .105 * s, "metal", segments=6)
    cylinder(b, x, y, z + .035 * s, z + .245 * s, .070 * s, "lueur", segments=6, top_radius=.088 * s)
    for k in range(6):
        a = k / 6 * math.tau + math.pi / 6
        cx, cy = x + math.cos(a) * .098 * s, y + math.sin(a) * .098 * s
        box(b, cx - .010 * s, cy - .010 * s, z + .03 * s, cx + .010 * s, cy + .010 * s, z + .25 * s, "metal")
    cylinder(b, x, y, z + .245 * s, z + .36 * s, .135 * s, "metal", segments=6, top_radius=.03 * s)
    cylinder(b, x, y, z + .36 * s, z + .45 * s, .014 * s, "metal", segments=5)


def torch():
    """Torche plantée au bord du chemin (1,9 m) : trois montants liés, vasque de fer, braises."""
    b = Builder()
    for k in range(3):
        a = k / 3 * math.tau
        add_limb(b, Vector((math.cos(a) * .24, math.sin(a) * .24, -.05)), Vector((-math.cos(a) * .07, -math.sin(a) * .07, 1.42)), .034, .026)
    cylinder(b, 0, 0, 1.05, 1.13, .085, "chaume", segments=6)
    cylinder(b, 0, 0, 1.34, 1.52, .09, "metal", segments=7, top_radius=.20)
    cylinder(b, 0, 0, 1.50, 1.56, .17, "braise", segments=7, top_radius=.10)
    return b.finish("torch")


def fence():
    """Barrière de bois d'un mètre : deux poteaux, deux lisses."""
    b = Builder()
    for x in (-0.5, 0.5):
        box(b, x - 0.03, -0.03, 0, x + 0.03, 0.03, 0.34, "colombage")
    for z in (0.12, 0.26):
        box(b, -0.52, -0.015, z - 0.02, 0.52, 0.015, z + 0.02, "bois")
    return b.finish("fence")


# ---------------------------------------------------------------------------------------------
# Camp et ruines
# ---------------------------------------------------------------------------------------------

def tent():
    """Tente de toile à deux pans, ouverte sur l'avant (+Y), piquets et tapis."""
    b = Builder()
    for s in (-1, 1):
        prism(b, [Vector((s * .27, -.27, 0)), Vector((s * .27, .27, 0)), Vector((0, .24, .47)), Vector((0, -.27, .44))], Vector((-s * .012, 0, -.012)), "volet")
        prism(b, [Vector((s * .285, .22, 0)), Vector((s * .285, .285, 0)), Vector((0, .255, .490)), Vector((0, .19, .485))], Vector((-s * .006, 0, -.006)), "toile_creme")
        box(b, s * .33 - .008, .20, 0, s * .33 + .008, .216, .06, "bois")
    prism(b, [Vector((-.26, -.262, 0)), Vector((.26, -.262, 0)), Vector((0, -.262, .43))], Vector((0, .006, 0)), "volet")
    for y in (-.28, .255):
        box(b, -.012, y - .012, 0, .012, y + .012, .53, "bois")
    box(b, -.16, -.18, 0, .16, .20, .018, "toile_rouge")
    box(b, -.09, -.17, .018, .09, -.08, .055, "toile_creme")
    return b.finish("tent")


def sack():
    b = Builder()
    cylinder(b, 0, 0, 0, .030, .044, "chaume", segments=7, top_radius=.050)
    cylinder(b, 0, 0, .030, .058, .050, "chaume", segments=7, top_radius=.022)
    cylinder(b, 0, 0, .058, .064, .024, "colombage", segments=7)
    cylinder(b, 0, 0, .064, .080, .016, "chaume", segments=7, top_radius=.028)
    return b.finish("sack")


def crate():
    b = Builder()
    box(b, -.065, -.065, .004, .065, .065, .130, "bois")
    for z0, z1 in ((0, .022), (.114, .138)):
        box(b, -.071, -.071, z0, .071, .071, z1, "colombage")
    for x in (-.064, .064):
        for y in (-.064, .064):
            box(b, x - .010, y - .010, 0, x + .010, y + .010, .138, "metal")
    return b.finish("crate")


def add_block(b, center, size, rng, mat=None, tilt=.35):
    """Pierre de taille tombée : boîte tournée au hasard, posée au sol."""
    turn = Matrix.Rotation(rng.uniform(0, math.tau), 3, "Z") @ Matrix.Rotation(rng.uniform(-tilt, tilt), 3, "X")
    cube = bmesh.new()
    bmesh.ops.create_cube(cube, size=1.0)
    half = Vector(size) * .5
    low = min((turn @ Vector((x * half.x, y * half.y, z * half.z))).z for x in (-1, 1) for y in (-1, 1) for z in (-1, 1))
    shade = mat or ("pierre" if rng.random() < .6 else "pierre_sombre")
    b.merge(cube, lambda f: shade, lambda co: Vector(center) + turn @ Vector((co.x * size[0], co.y * size[1], co.z * size[2])) + Vector((0, 0, -low - .015)))
    cube.free()


def campfire():
    """Foyer : cercle de pierres, bûches croisées, flammes à facettes."""
    rng, b = random.Random(11), Builder()
    cylinder(b, 0, 0, 0, .025, .20, "cendre", segments=9)
    for i in range(9):
        a = i / 9 * math.tau
        add_rock(b, Vector((math.cos(a) * .245, math.sin(a) * .245, .035)), rng.uniform(.048, .064), rng, "roche" if i % 2 else "roche_sombre", .8)
    for k in range(5):
        a = k / 5 * math.tau + .2
        foot, tip = Vector((math.cos(a) * .17, math.sin(a) * .17, .035)), Vector((-math.cos(a) * .035, -math.sin(a) * .035, .23))
        side = (tip - foot).cross(Vector((0, 0, 1))).normalized() * .022
        up = side.cross(tip - foot).normalized() * .022
        prism(b, [foot + side + up, foot - side + up, foot - side - up, foot + side - up], tip - foot, "tronc")
    for x, y, r, h, mat in ((0, 0, .095, .44, "braise"), (.055, .03, .055, .28, "lueur"), (-.05, .04, .050, .25, "braise"), (0, -.06, .052, .30, "lueur")):
        cylinder(b, x, y, .06, .06 + h * .3, r * .6, mat, segments=5, top_radius=r)
        cylinder(b, x, y, .06 + h * .3, .06 + h, r, mat, segments=5, top_radius=.002)
    return b.finish("campfire")


def column(b, x, y, height, rng, radius=.085):
    box(b, x - radius * 1.35, y - radius * 1.35, 0, x + radius * 1.35, y + radius * 1.35, .07, "pierre_sombre")
    z = .07
    while z < height:
        h = min(rng.uniform(.15, .22), height - z)
        cylinder(b, x + rng.uniform(-.008, .008), y, z, z + h - .008, radius, "pierre" if rng.random() < .7 else "pierre_sombre", segments=8)
        z += h


def ruin_arch():
    """Porte antique effondrée : une arche tient encore, veinée de cristal."""
    rng, b = random.Random(21), Builder()
    for x, h in ((-.52, 1.02), (.52, 1.02)):
        column(b, x, 0, h, rng, .11)
        box(b, x - .16, -.16, h, x + .16, .16, h + .08, "pierre_sombre")
    for i in range(7):  # claveaux, dont un manque
        if i == 5:
            continue
        a0, a1 = math.pi * i / 7 + .02, math.pi * (i + 1) / 7 - .02
        poly = [Vector((math.cos(a) * r, -.12, 1.10 + math.sin(a) * r * .72)) for a, r in ((a0, .40), (a0, .62), (a1, .62), (a1, .40))]
        prism(b, poly, Vector((0, .24, 0)), "pierre" if i % 2 else "pierre_sombre")
    crystal(b, 0, -.13, 1.50, .045, .11)
    column(b, -.92, .30, .42, rng)
    for x, y, s in ((.86, -.22, .24), (.28, .42, .20), (-.30, -.40, .16), (.98, .26, .17), (.10, -.22, .12)):
        add_block(b, (x, y, 0), (s, s * .8, s * .7), rng)
    for x, y, h in ((.74, .34, .26), (.82, .40, .17), (-.70, -.30, .20)):
        crystal(b, x, y, 0, .04, h, (rng.uniform(-.3, .3), rng.uniform(-.3, .3)))
    return b.finish("ruin_arch")


def ruin_tower():
    """Souche de tour ronde éventrée : le mur descend en escalier vers la brèche."""
    rng, b = random.Random(22), Builder()
    count = 14
    for i in range(count):
        gap = min(i, count - i)  # 0 : brèche, 7 : partie la plus haute
        if gap == 0:
            continue
        rows = max(1, round(gap * .95 + rng.uniform(-.5, .5)))
        for k in range(rows):
            shift = .5 * (k % 2)
            a0, a1 = (i + shift) / count * math.tau + .012, (i + 1 + shift) / count * math.tau - .012
            r0, r1 = .56 + rng.uniform(-.012, .012), .76 + rng.uniform(-.015, .015)
            poly = [Vector((math.cos(a) * r, math.sin(a) * r, k * .19)) for a, r in ((a0, r0), (a0, r1), (a1, r1), (a1, r0))]
            prism(b, poly, Vector((0, 0, .180)), "pierre" if rng.random() < .65 else "pierre_sombre")
    cylinder(b, 0, 0, 0, .03, .57, "pierre_sombre", segments=10)
    for h, x, y in ((.55, 0, 0), (.34, .11, .05), (.28, -.09, .08), (.20, .02, -.12)):
        crystal(b, x, y, .02, .055, h, (x * 1.2, y * 1.2))
    for _ in range(7):
        a = rng.uniform(-.6, .6)
        d = rng.uniform(.62, .90)
        s = rng.uniform(.12, .20)
        add_block(b, (math.cos(a) * d, math.sin(a) * d, 0), (s, s * .8, s * .75), rng)
    return b.finish("ruin_tower")


def ruin_temple():
    """Sanctuaire écroulé : dalle, colonnes brisées, stèle gravée de runes lumineuses."""
    rng, b = random.Random(23), Builder()
    box(b, -.72, -.58, 0, .72, .58, .07, "pierre_sombre")
    box(b, -.62, -.48, .07, .62, .48, .13, "pierre")
    for x, y, h in ((-.5, -.38, .78), (.5, -.38, .36), (-.5, .38, .52), (.5, .38, .95), (0, -.38, .26)):
        start = len(b.bm.verts)
        column(b, x, y, h, rng, .075)
        b.bm.verts.ensure_lookup_table()
        for v in b.bm.verts[start:]:
            v.co.z += .13
    prism(b, [Vector((-.13, -.05, .13)), Vector((.13, -.05, .13)), Vector((.12, -.05, .70)), Vector((.02, -.05, .80)), Vector((-.12, -.05, .66))], Vector((0, .10, 0)), "pierre_sombre")
    for z, w in ((.28, .06), (.38, .08), (.48, .05), (.58, .07)):
        box(b, -w, -.060, z, w * .7, -.049, z + .022, "mana")
        box(b, -w, .049, z, w * .7, .060, z + .022, "mana")
    # Une colonne couchée en travers des marches.
    for k in range(4):
        drum = bmesh.new()
        bmesh.ops.create_cone(drum, cap_ends=True, segments=8, radius1=.075, radius2=.075, depth=.17)
        turn = Matrix.Rotation(math.radians(24), 3, "Z") @ Matrix.Rotation(math.radians(90), 3, "Y")
        b.merge(drum, lambda f, i=k: "pierre" if i % 2 else "pierre_sombre", lambda co, i=k: turn @ co + Vector((.10 + i * .175, .60 + i * .078, .075)))
        drum.free()
    for x, y in ((-.80, .10), (.85, -.20), (-.62, .70)):
        add_block(b, (x, y, 0), (.17, .14, .12), rng)
    return b.finish("ruin_temple")


def rubble():
    rng, b = random.Random(24), Builder()
    for x, y, s in ((-.10, -.06, .17), (.10, -.05, .15), (0, .10, .16)):
        add_block(b, (x, y, 0), (s, s * .8, s * .75), rng, tilt=.15)
    add_block(b, (.01, .01, .11), (.15, .12, .11), rng, "pierre", .3)
    return b.finish("rubble")


def broken_wall():
    """Muret de pierres sèches, à moitié tombé (long selon Y, comme les bords d'une case)."""
    rng, b = random.Random(25), Builder()
    for row, length in enumerate((.56, .42, .20)):
        y = -.56 + .06 * row
        while y < -.56 + .06 * row + length * 2:
            w = rng.uniform(.13, .20)
            d = rng.uniform(.070, .088)
            box(b, -d, y, row * .085, d, y + w - .008, row * .085 + .080, "pierre" if rng.random() < .6 else "pierre_sombre")
            y += w
    add_block(b, (.17, .42, 0), (.13, .11, .09), rng)
    return b.finish("broken_wall")


def build_props(out):
    folder = os.path.join(out, "props")
    for build in (tent, sack, crate, campfire, ruin_arch, ruin_tower, ruin_temple, rubble, broken_wall):
        clear_scene()
        obj = build()
        export(obj, os.path.join(folder, obj.name.split(".")[0] + ".glb"))


def build_village(out, only=None):
    folder = os.path.join(out, "village")
    for build, name in ((lambda: house("home_a", 0.78, 0.8, 0.46, 0.34, "tuile_toit", seed=1), "home_a"),
                        (lambda: house("home_b", 0.86, 0.9, 0.78, 0.4, "ardoise", floors=2, lit=True, seed=2), "home_b"),
                        (tavern, "tavern"), (guild_hall, "guild_hall"), (belfry, "belfry"), (well, "well"), (market, "market"),
                        (blacksmith, "blacksmith"), (notice_board, "notice_board"), (training_dummy, "training_dummy"), (training_hall, "training_hall"), (weapon_rack, "weapon_rack"),
                        (gate, "gate"), (fence, "fence"), (lamp_post, "lamp_post"), (torch, "torch")):
        if only and name != only:
            continue
        clear_scene()
        export(build(), os.path.join(folder, name + ".glb"))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if argv[:1] == ["--village"]:  # seulement les bâtiments du village (ou un seul : --village weapon_rack)
        build_village(os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Models", "Generated"), only=argv[1] if len(argv) > 1 else None)
        return
    if argv[:1] == ["--combat"]:  # seulement les souches et jeunes arbres des combats
        build_combat_props(os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Models", "Generated"))
        return
    out = argv[0] if argv else os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Models", "Generated")
    build_tiles(out)
    build_nature(out)
    build_props(out)
    build_village(out)


if __name__ == "__main__":
    main()
