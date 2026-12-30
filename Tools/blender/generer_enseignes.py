"""Les enseignes : une plaque pendue devant chaque établissement, dont le blason brille à la nuit tombée.

Deux choses en une : les modèles (`Assets/Models/Generated/signs`), et leur place dans les scènes des villages. La hauteur du
mur et sa profondeur sont mesurées sur le modèle du bâtiment : on ne donne que le métier et l'endroit de la façade.

Usage : blender -b -P generer_enseignes.py -- [--poser]     (--poser : les scènes seulement)
À relancer avec --poser après generer_villages_morts.py ou batir_capitale.py, qui réécrivent leurs scènes.

Aucun blason ne ressemble à un signe religieux (règle du projet) : pas de croix, pas de balance.
"""
import glob
import math
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
from generer_decor import Builder, box, cylinder, prism  # noqa: E402
from mathutils import Vector  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
OUT = os.path.join(ROOT, "Assets", "Models", "Generated", "signs")
SIZE = .46          # demi-largeur du blason, en mètres
ARM = 1.0           # du mur au milieu de la plaque


# ───────────────────────────── Blasons : des formes pleines, dans un carré de -1 à 1 ─────────────────────────────

def disc(x, z, r, n=12, squash=1.0):
    return [(x + math.cos(i / n * math.tau) * r, z + math.sin(i / n * math.tau) * r * squash) for i in range(n)]


def arc(x, z, inner, outer, start, end, n=9):
    """Un anneau ouvert, en petits quartiers (un polygone à trou ne s'extrude pas)."""
    at = [math.radians(start + (end - start) * i / n) for i in range(n + 1)]
    ring = lambda a, r: (x + math.cos(a) * r, z + math.sin(a) * r)
    return [[ring(a, inner), ring(a, outer), ring(b, outer), ring(b, inner)] for a, b in zip(at, at[1:])]


EMBLEMS = {
    # Une chope qui déborde.
    "tavern": [[(-.66, -.78), (.30, -.78), (.36, .30), (-.72, .30)], disc(-.52, .46, .24), disc(-.16, .56, .30), disc(.20, .46, .24)] + arc(.36, -.22, .24, .44, -85, 85),
    # L'hexagone et la pointe de la guilde.
    "guild": arc(0, 0, .74, .96, 30, 390, 6) + [[(-.42, -.42), (0, -.18), (.42, -.42), (0, .60)]],
    # Une enclume, un marteau.
    "forge": [[(-.92, .02), (-.40, .10), (.66, .10), (.66, -.16), (.22, -.28), (.22, -.52), (.54, -.80), (-.54, -.80), (-.22, -.52), (-.22, -.28), (-.40, -.16)],
              [(-.10, .34), (.02, .24), (.62, .72), (.52, .84)], [(-.44, .34), (-.16, .16), (.10, .52), (-.18, .70)]],
    # Une bourse pleine.
    "market": [[(-.24, .22), (.24, .22), (.66, -.22), (.74, -.58), (.46, -.88), (-.46, -.88), (-.74, -.58), (-.66, -.22)], [(-.30, .32), (.30, .32), (.52, .84), (.18, .66), (0, .86), (-.18, .66), (-.52, .84)]],
    # Un fer à cheval.
    "stable": arc(0, .08, .46, .84, -50, 230, 11) + [[(.26, -.86), (.62, -.86), (.58, -.52), (.27, -.30)], [(-.26, -.86), (-.27, -.30), (-.58, -.52), (-.62, -.86)]],
    # Un écu fendu.
    "training": [[(-.07, .80), (-.07, -.92), (-.62, -.40), (-.78, .30), (-.78, .72)], [(.07, .80), (.78, .72), (.78, .30), (.62, -.40), (.07, -.92)]],
    # Une hache de bûcheron.
    "sawmill": [[(-.60, -.92), (-.42, -.92), (.36, .86), (.16, .90)], [(.02, .22), (.34, .96), (.86, .66), (.92, .16), (.62, -.26), (.40, .04)]],
    # Une bobine et son fil.
    "weaving": [[(-.62, .62), (.62, .62), (.62, .88), (-.62, .88)], [(-.62, -.88), (.62, -.88), (.62, -.62), (-.62, -.62)]] + [[(-.44, z), (.44, z + .10), (.44, z + .32), (-.44, z + .22)] for z in (-.54, -.20, .14)],
    # Une cornue.
    "still": [[(-.18, .10), (.18, .10), (.70, -.66), (.56, -.88), (-.56, -.88), (-.70, -.66)], [(-.18, .20), (.18, .20), (.18, .62), (-.18, .62)], [(-.32, .70), (.32, .70), (.32, .90), (-.32, .90)]],
    # Une feuille et sa nervure.
    "garden": [[(-.05, .94), (-.05, -.56), (-.52, -.22), (-.64, .24), (-.40, .66)], [(.05, .94), (.40, .66), (.64, .24), (.52, -.22), (.05, -.56)], [(-.05, -.64), (.05, -.64), (.05, -.94), (-.05, -.94)]],
}


def plate(b, emblem, across):
    """La plaque et son blason, des deux côtés. `across` : vue par la tranche depuis la rue (elle barre le trottoir), sinon de face."""
    # Repère de la plaque : u en largeur, z en hauteur, n l'épaisseur.
    def at(u, z, n):
        return Vector((n, ARM + u, z)) if across else Vector((u, .34 + n, z))

    def slab(points, low, high, mat):
        prism(b, [at(u, z, low) for u, z in points], at(0, 0, high) - at(0, 0, low), mat)

    def shape(half, cut):
        return [(-half + cut, -half), (half - cut, -half), (half, -half + cut), (half, half - cut), (half - cut, half), (-half + cut, half), (-half, half - cut), (-half, -half + cut)]

    slab(shape(.66, .20), -.040, .040, "colombage")
    slab(shape(.59, .18), -.052, .052, "nuit")
    for side in (1, -1):
        for part in EMBLEMS[emblem]:
            slab([(u * SIZE * side, z * SIZE) for u, z in part], side * .050, side * .082, "lueur")
    # Deux chaînes, une potence.
    for u in (-.40, .40):
        slab([(u - .022, .62), (u + .022, .62), (u + .022, .92), (u - .022, .92)], -.022, .022, "metal")
    if across:
        box(b, -.035, 0, .90, .035, ARM + .62, .97, "metal")
        prism(b, [Vector((-.022, 0, .42)), Vector((-.022, .52, .90)), Vector((-.022, .42, .90)), Vector((-.022, 0, .52))], Vector((.044, 0, 0)), "metal")
        box(b, -.10, 0, .36, .10, .05, 1.06, "metal")
    else:
        box(b, -.62, .305, .90, .62, .375, .97, "metal")
        for u in (-.50, .50):
            box(b, u - .03, 0, .905, u + .03, .34, .965, "metal")


def model(emblem, style):
    b = Builder()
    if style == "post":
        cylinder(b, 0, 0, -.1, .20, .17, "pierre_sombre", segments=6, top_radius=.12)
        cylinder(b, 0, 0, .20, 3.70, .070, "colombage", segments=6, top_radius=.055)
        arm = Builder()
        plate(arm, emblem, True)
        b.merge(arm.bm, lambda f: arm.materials[f.material_index], lambda co: co + Vector((0, 0, 2.62)))
        arm.bm.free()
    else:
        plate(b, emblem, style == "side")
    return b.finish(f"{emblem}_{style}")


# ───────────────────────────── Pose ─────────────────────────────

# Scène : (bâtiment, métier, façon, écart depuis le milieu de la façade, hauteur du milieu de la plaque).
# « side » : en travers de la rue, pour qui la remonte ; « front » : à plat, pour une façade qui fait face à l'entrée ;
# « post » : sur un poteau, à côté d'un étal ou d'un atelier ouvert (de quel côté).
PLACES = {
    "Hamlet": [("Tavern", "tavern", "side", 1.35, 3.9), ("GuildHall", "guild", "front", 0, 4.3), ("Blacksmith", "forge", "post", -1, 0),
               ("MarketWest", "market", "post", 1, 0), ("MarketEast", "market", "post", -1, 0), ("Stable", "stable", "side", 0, 3.5)],
    "MineVillage": [("Tavern", "tavern", "side", 1.35, 3.9), ("GuildHall", "guild", "front", 0, 4.3), ("Smelter", "forge", "side", 0, 3.6),
                    ("Market", "market", "post", -1, 0), ("Stable", "stable", "post", 1, 0)],
    "Capital": [("Inn", "tavern", "front", 0, 4.9), ("GuildHall", "guild", "front", 0, 5.0), ("GreatForge", "forge", "side", 0, 4.2),
                ("TrainingHall", "training", "side", 0, 3.8), ("Stable", "stable", "side", 0, 3.5)],
}
REVIVED = {"inn": ("tavern", "side", 1.3, 3.6), "guild": ("guild", "front", 0, 4.0), "forge": ("forge", "post", 1, 0), "sawmill": ("sawmill", "post", 1, 0),
           "weaving": ("weaving", "post", 1, 0), "still": ("still", "post", 1, 0), "vanilla": ("garden", "post", 1, 0), "geranium": ("garden", "post", 1, 0), "market": ("market", "post", 1, 0)}


def triangles(path):
    """Les murs d'un modèle, dans le repère de Blender (façade vers +Y)."""
    decor.clear_scene()
    bpy.ops.import_scene.gltf(filepath=path)
    points, faces = [], []
    for obj in [o for o in bpy.context.scene.objects if o.type == "MESH"]:
        base = len(points)
        points += [obj.matrix_world @ v.co for v in obj.data.vertices]
        faces += [tuple(base + i for i in p.vertices) for p in obj.data.polygons]
    return points, faces


def spot(path, scale, style, along, height):
    points, faces = triangles(path)
    if style == "post":
        half = max(abs(p.x) for p in points) * scale + .55
        return along * half, 0.0, max(p.y for p in points) * scale - .5
    tree = BVHTree.FromPolygons(points, faces)
    top = max(p.z for p in points) * scale
    # On descend jusqu'à trouver un mur d'aplomb où visser la potence, avec la place de pendre dessous.
    for drop in range(60):
        z = height + .95 - drop * .05
        hit, normal, _, _ = tree.ray_cast(Vector((along / scale, 50, z / scale)), Vector((0, -1, 0)))
        if hit is not None and abs(normal.y) > .9:
            return along, z - .95, hit.y * scale
    raise SystemExit(f"ENSEIGNE : pas de mur pour {os.path.basename(path)} (haut de {top:.1f} m)")


def hang(scene, places):
    text = open(scene, encoding="utf-8").read()
    text = re.sub(r'\[node name="Sign_[^\n]*\n(?:[^\[\n][^\n]*\n)*\n?', "", text)
    text = re.sub(r'\[ext_resource [^\n]*Generated/signs/[^\n]*\n', "", text)
    resources, nodes = [], []
    for building, emblem, style, along, height in places:
        node = re.search(rf'\[node name="{building}"(.*)\]\n((?:[^\[\n].*\n)*)', text)
        parent = re.search(r'parent="([^"]*)"', node[1])[1]
        res = re.search(r'instance=ExtResource\("([^"]*)"\)', node[1])[1]
        path = next(m[1] for m in re.finditer(r'path="res://([^"]*)"(?=[^\n]*id="' + re.escape(res) + '")', text))
        value = lambda key, start: [float(v) for v in m[1].split(",")] if (m := re.search(key + r" = Vector3\((.*?)\)", node[2])) else start
        x, _, z = value("position", [0, 0, 0])
        yaw, scale = value("rotation_degrees", [0, 0, 0])[1], value("scale", [1, 1, 1])[0]
        side, high, out = spot(os.path.join(ROOT, path), scale, style, along, height)
        # Façade vers +Y dans Blender : vers -Z dans le jeu.
        a = math.radians(yaw)
        wx, wz = x + side * math.cos(a) - out * math.sin(a), z - side * math.sin(a) - out * math.cos(a)
        name = f"{emblem}_{style}"
        line = f'[ext_resource type="PackedScene" path="res://Assets/Models/Generated/signs/{name}.glb" id="sign_{name}"]\n'
        if line not in resources:
            resources.append(line)
        groups = ' groups=["obstacle_round"]' if style == "post" else ""
        nodes.append(f'[node name="Sign_{building}" parent="{parent}"{groups} instance=ExtResource("sign_{name}")]\nposition = Vector3({wx:.2f}, {high:.2f}, {wz:.2f})\nrotation_degrees = Vector3(0, {yaw:.1f}, 0)\n\n')
        print(f"ENSEIGNE : {os.path.basename(scene)} {building} {name} ({wx:.1f}, {high:.1f}, {wz:.1f})")
    # Les ressources après la dernière, les nœuds juste après le bâtiment qu'ils servent (son parent existe déjà).
    last = [m.end() for m in re.finditer(r"\[ext_resource [^\n]*\n", text)][-1]
    text = text[:last] + "".join(resources) + text[last:]
    for (building, *_), added in zip(places, nodes):
        end = re.search(rf'\[node name="{building}"(.*)\]\n((?:[^\[\n].*\n)*)\n?', text).end()
        text = text[:end] + added + text[end:]
    with open(scene, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    decor.PALETTE["nuit"] = ((.022, .040, .085), .8)
    town = os.path.join(ROOT, "Scenes", "Town")
    jobs = [(os.path.join(town, name + ".tscn"), places) for name, places in PLACES.items()]
    for scene in sorted(glob.glob(os.path.join(town, "Fallen", "*_done.tscn"))):
        kind = os.path.basename(scene)[:-len("_done.tscn")].split("_")[-1]
        if kind in REVIVED:
            jobs.append((scene, [("M0", *REVIVED[kind])]))
    if "--poser" not in argv:
        for name in sorted({(p[1], p[2]) for _, places in jobs for p in places}):
            decor.clear_scene()
            decor.export(model(*name), os.path.join(OUT, "_".join(name) + ".glb"))
    for scene, places in jobs:
        hang(scene, places)


if __name__ == "__main__":
    main()
