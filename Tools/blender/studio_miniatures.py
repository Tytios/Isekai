"""Studio des miniatures : portraits, objets et cartes photographiés sur les modèles du jeu, avec un trait d'encre et un liseré bleu.

Usage : blender -b -P studio_miniatures.py -- <Assets/Models/Generated> <dossier de sortie> [noms…]
Les images sont à déposer ensuite dans Assets/Textures/Portraits (bêtes), Assets/Textures/Items (armes) ou Assets/CardArt (cartes).
"""
import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

MODELS, OUT, *only = sys.argv[sys.argv.index("--") + 1:] if __name__ == "__main__" else ("", "")
NEAR = 1.7  # distance de l'appareil, en tailles de sujet
CYAN, NIGHT, INK = np.array([.20, .68, .90]), np.array([.045, .062, .125]), np.array([.012, .014, .028])

# portrait : modèle, geste, moment, os visé, rayon cadré autour de lui, tour et hauteur de la caméra (degrés)
PORTRAITS = {
    "stump_boar": ("sanglier_souche", "Idle", .3, "Head", 1.15, 32, 4),
    "bramble_crawler": ("rampe_ronce", "Attack", .4, "skull", 1.0, 28, 12),
    "old_root": ("vieille_racine", "Idle", .3, "Head", 1.75, 32, 2),
    "honey_bear": ("ours_miel", "Idle", .3, "Head", 1.3, 28, 2),
    "orchard_hornet": ("frelon_verger", "Idle", .3, "skull", .95, 24, 16),
    "amber_queen": ("reine_ambree", "Idle", .3, "skull", 1.15, 24, 16),
    "crag_ram": ("belier_cornebloc", "Idle", .3, "Head", 1.1, 32, 4),
    "storm_beetle": ("scarabee_orage", "Idle", .3, "skull", 1.0, 30, 16),
    "thunderhorn": ("cornefoudre", "Idle", .3, "Head", 1.4, 32, 2),
    "lean_wolf": ("loup_maigre", "Attack", .5, "Head", 1.0, 28, 0),
    "mist_stag": ("cerf_brume", "Idle", .3, "Head", 1.3, 32, 4),
}
# arme : modèle, inclinaison, tour sur elle-même, bascule vers nous (degrés)
BLADE, POLE, BOW, SHIELD = (42, 34, 0), (42, 25, 28), (42, 24, 0), (0, 24, 8)
WEAPONS = {
    "six_years_sword": ("epee_enfant", *BLADE), "short_sword": ("epee_courte", *BLADE), "steel_sword": ("epee_acier", *BLADE), "training_sword": ("epee_bois", *BLADE), "worn_sword": ("epee_usee", *BLADE),
    "hunter_dagger": ("dague", *BLADE), "left_dagger": ("dague_gauche", *BLADE), "rusty_dagger": ("dague_rouillee", *BLADE), "huntsman_knife": ("couteau_veneur", *BLADE),
    "flint_knife": ("couteau_silex", *BLADE), "bound_flint": ("silex_emmanche", *BLADE), "battle_axe": ("hache", 34, 160, 0), "notched_axe": ("hache_ebrechee", 34, 160, 0),
    "guard_spear": ("lance", *POLE), "boar_spear": ("epieu_veneur", *POLE), "flint_spear": ("lance_silex", *POLE), "hardened_stake": ("epieu_durci", *POLE),
    "apprentice_staff": ("baton", *POLE), "gnarled_staff": ("baton_noueux", *POLE), "shod_staff": ("baton_ferre", *POLE), "wayfarer_staff": ("baton_marcheur", *POLE),
    "hunting_bow": ("arc_chasse", *BOW), "ash_bow": ("arc_frene", *BOW), "braced_bow": ("arc_raidi", *BOW), "crude_bow": ("arc_degrossi", *BOW), "patched_bow": ("arc_rapiece", *BOW),
    "round_shield": ("bouclier_rond", *SHIELD), "bark_shield": ("ecu_ecorce", *SHIELD), "dented_shield": ("bouclier_cabosse", *SHIELD), "hide_shield": ("ecu_peau", *SHIELD), "traveller_shield": ("ecu_voyageur", *SHIELD),
    "grimoire": ("grimoire", 0, 60, 12),
}
FAMILIES = {"sword": ("epee", *BLADE), "dagger": ("dague", *BLADE), "axe": ("hache", 34, 160, 0), "lance": ("lance", *POLE), "staff": ("baton", *POLE), "bow": ("arc", *BOW), "shield": ("ecu", *SHIELD)}
MATTERS = {"steel": "acier", "chitin": "chitine", "frost": "givre", "cursed": "maudite", "dragon": "dragon"}
WEAPONS.update({f"{tier}_{family}": (f"{model}_{matter}", *pose) for tier, matter in MATTERS.items() for family, (model, *pose) in FAMILIES.items() if (tier, family) != ("steel", "sword")})


def load_beast(model, clip=None, moment=0.0):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, "creatures", model + ".glb"))
    for stray in [o for o in bpy.data.objects if o.name.startswith("Icosphere")]:
        bpy.data.objects.remove(stray)  # forme des os ajoutée par l'import
    scene = bpy.context.scene
    rig = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
    if rig and clip:
        rig.animation_data.action = None
        for track in rig.animation_data.nla_tracks:
            track.mute = track.name != clip
            if track.name == clip:
                strip = track.strips[0]
                scene.frame_set(int(strip.frame_start + (strip.frame_end - strip.frame_start) * moment))
    bpy.context.view_layer.update()
    return scene, rig


def vertices():
    graph = bpy.context.evaluated_depsgraph_get()
    return [o.matrix_world @ v.co for o in (m.evaluated_get(graph) for m in bpy.data.objects if m.type == "MESH") for v in o.data.vertices]


def aim(scene, points, turn, height, width, high, margin):
    """Place l'appareil et serre le cadre sur les points donnés. Rend le milieu, la taille du sujet et les axes de l'image."""
    turn, height = math.radians(turn), math.radians(height)
    look = Vector((math.sin(turn) * math.cos(height), -math.cos(turn) * math.cos(height), math.sin(height)))
    turned = look.to_track_quat("Z", "Y")
    right, up = turned @ Vector((1, 0, 0)), turned @ Vector((0, 1, 0))
    lens = 2 * NEAR
    middle, size = sum(points, Vector()) / len(points), 1.0
    for _ in range(12):  # la perspective grossit ce qui est proche : on recadre jusqu'à tomber juste
        away = [max(size * NEAR - (p - middle).dot(look), size * .05) for p in points]
        xs = [(p - middle).dot(right) / d * lens for p, d in zip(points, away)]
        ys = [(p - middle).dot(up) / d * lens for p, d in zip(points, away)]
        depths = [(p - middle).dot(look) for p in points]
        middle = middle + (right * (min(xs) + max(xs)) + up * (min(ys) + max(ys))) * size / 4 + look * (min(depths) + max(depths)) / 2
        side = max(width, high)
        size *= (max((max(xs) - min(xs)) * side / width, (max(ys) - min(ys)) * side / high) / 2 * margin) ** .7
    camera = scene.camera = bpy.data.objects.new("Appareil", bpy.data.cameras.new("Appareil"))
    scene.collection.objects.link(camera)
    # Un appareil tout proche : la gueule ou la pointe vient vers nous.
    camera.data.sensor_fit, camera.data.angle = "AUTO", 2 * math.atan(.5 / NEAR)
    camera.data.clip_start, camera.data.clip_end = size * .01, size * 50
    camera.location, camera.rotation_euler = middle + look * size * NEAR, turned.to_euler()
    return middle, size, right, up, look


def light(scene, middle, size, right, up, look):
    """Trois lampes à l'échelle du sujet : une clé chaude et franche, un liseré bleu, un contre-jour violet."""
    world = scene.world = bpy.data.worlds.new("Nuit")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (.34, .37, .48, 1)
    for (x, y, z), color, power in (((-.7, 1.0, 1.1), (1, .93, .82), 52), ((1.3, .3, -1.1), (.18, .62, 1), 60), ((-1.3, .2, -.7), (.42, .40, 1), 40), ((.5, -.5, 1.3), (.75, .85, 1), 7)):
        lamp = bpy.data.lights.new("Lampe", "AREA")
        lamp.color, lamp.energy, lamp.size = color, power * size * size, size * .45
        obj = bpy.data.objects.new("Lampe", lamp)
        obj.location = middle + (right * x + up * y + look * z) * size
        obj.rotation_euler = (middle - obj.location).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(obj)


def shoot(scene, name, width, high, middle, size, look):
    """La photo, puis la même vue où chaque point écrit sa profondeur : de quoi tracer les contours au bon endroit."""
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = True
    scene.eevee.taa_render_samples, scene.render.dither_intensity = 128, 0
    scene.eevee.use_shadows = True
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = width, high
    path = os.path.join(OUT, name + "_brut.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    photo = read(path, width, high)
    place = bpy.data.materials.new("Profondeur")
    place.use_nodes = True
    nodes, links = place.node_tree.nodes, place.node_tree.links
    nodes.clear()
    where, glow, end = nodes.new("ShaderNodeNewGeometry"), nodes.new("ShaderNodeEmission"), nodes.new("ShaderNodeOutputMaterial")
    # La profondeur est mesurée en tailles de sujet, et remontée de 3 : une couleur ne garde ni les nombres négatifs, ni les grands écarts.
    dot, shift = nodes.new("ShaderNodeVectorMath"), nodes.new("ShaderNodeMath")
    dot.operation, shift.operation = "DOT_PRODUCT", "MULTIPLY_ADD"
    dot.inputs[1].default_value = look
    shift.inputs[1].default_value, shift.inputs[2].default_value = 1 / size, 3 - middle.dot(look) / size
    links.new(where.outputs["Position"], dot.inputs[0])
    links.new(dot.outputs["Value"], shift.inputs[0])
    links.new(shift.outputs[0], glow.inputs["Color"])
    links.new(glow.outputs[0], end.inputs["Surface"])
    scene.view_layers[0].material_override = place
    scene.view_settings.view_transform = "Raw"
    scene.render.image_settings.file_format, scene.render.image_settings.color_depth = "OPEN_EXR", "32"
    scene.render.filter_size = .01
    trail = os.path.join(OUT, name + "_position.exr")
    scene.render.filepath = trail
    bpy.ops.render.render(write_still=True)
    position = read(trail, width, high)
    os.remove(path)
    os.remove(trail)
    return photo, position


def read(path, width, high):
    image = bpy.data.images.load(path)
    return np.array(image.pixels[:], dtype=np.float32).reshape(high, width, 4)[::-1]


def write(rgb, name):
    high, width = rgb.shape[:2]
    image = bpy.data.images.new(name, width, high)
    out = np.ones((high, width, 4), dtype=np.float32)
    out[..., :3] = np.clip(rgb, 0, 1)
    image.pixels = out[::-1].ravel()
    image.filepath_raw, image.file_format = os.path.join(OUT, name + ".png"), "PNG"
    image.save()
    print("miniature", name)


def blur(mask, radius):
    for axis in (0, 1):
        total = np.cumsum(np.insert(np.pad(mask, [(radius, radius) if a == axis else (0, 0) for a in (0, 1)], mode="edge"), 0, 0, axis=axis), axis=axis, dtype=np.float64)
        size = 2 * radius + 1
        mask = (total[size:] - total[:-size]) / size if axis == 0 else (total[:, size:] - total[:, :-size]) / size
    return mask


def slide(mask, down, right):
    """Décale une image sans que le bord sorti revienne de l'autre côté."""
    high, width = mask.shape
    out = np.zeros_like(mask)
    out[max(down, 0):high + min(down, 0), max(right, 0):width + min(right, 0)] = mask[max(-down, 0):high - max(down, 0), max(-right, 0):width - max(right, 0)]
    return out


def grow(mask, radius):
    """Épaissit une silhouette en rond, bord lissé."""
    out = mask.copy()
    for step in range(20):
        a = math.tau * step / 20
        out = np.maximum(out, slide(mask, round(math.sin(a) * radius), round(math.cos(a) * radius)))
    return blur(blur(out, 1), 1)


def ink_lines(position, width):
    """Un trait là où une partie passe devant une autre."""
    depth = position[..., 0]
    solid = position[..., 3] > .5
    depth = np.where(solid, depth, depth[solid].min())
    # Médiane des voisins : sinon les coutures du modèle sèment des points noirs.
    near = [np.roll(depth, (a, b), (0, 1)) for a in (-1, 0, 1) for b in (-1, 0, 1)]
    depth = np.median(np.stack(near), axis=0)
    gap = np.zeros_like(depth)
    for axis in (0, 1):
        step = np.abs(np.roll(depth, 1, axis) + np.roll(depth, -1, axis) - 2 * depth)  # une pente régulière ne compte pas
        gap = np.maximum(gap, step)
    # Le bord de la silhouette a déjà son trait : le redoubler noircirait les parties fines, comme la corde d'un arc.
    within = np.min(np.stack([np.roll(solid, (a, b), (0, 1)) for a in (-3, 0, 3) for b in (-3, 0, 3)]), axis=0)
    line = np.clip((gap - .020) / .02, 0, 1) * within
    return grow(line, width)


def draw(photo, position, width, most=2.0):
    """Rend la couleur dessinée du sujet et sa silhouette."""
    alpha = np.clip(photo[..., 3], 0, 1)
    color = photo[..., :3]
    bright = np.percentile(color.max(axis=2)[alpha > .5], 88)
    color = np.clip(color * np.clip(.72 / bright, .85, most), 0, 1)  # une bête sombre reste lisible en vignette
    tone = color.max(axis=2, keepdims=True)
    smooth = blur(tone[..., 0], 2)[..., None]  # sans quoi le grain de l'ombre mouchette les aplats
    steps = tone + np.round(smooth * 7) / 7 - smooth
    color = color / np.maximum(tone, 1e-3) * np.clip(tone * .55 + steps * .45, 0, 1) ** .92
    gray = color.mean(axis=2, keepdims=True)
    color = np.clip(gray + (color - gray) * 1.18, 0, 1)
    line = np.clip(ink_lines(position, width) * .9, 0, 1)[..., None]
    return color * (1 - line) + INK * line, alpha


def background(width, high, warm=0.0):
    y, x = np.mgrid[0:high, 0:width].astype(np.float32)
    far = np.hypot((x - width / 2) / width, (y - high / 2) / high)
    return NIGHT * .55 + np.exp(-(far * 2.6) ** 2)[..., None] * np.array([.03 + warm, .085, .19])


def cut_out(rgb, color, alpha, bold, tint=CYAN):
    """Pose le sujet : halo doux, liseré bleu net, trait d'encre, puis le sujet lui-même."""
    # Un sujet coupé par le cadre continue au-delà : pas de contour le long du bord.
    pad = bold * 9
    wide = np.pad(alpha, pad, mode="edge")
    inside = lambda mask: mask[pad:-pad, pad:-pad]
    halo = np.clip(inside(blur(blur(grow(wide, bold * 2), bold * 4), bold * 3)), 0, 1)[..., None]
    rgb = rgb * (1 - halo * .55) + tint * halo * .45
    for layer, paint in ((inside(grow(wide, round(bold * 1.7))), tint), (inside(grow(wide, bold)), INK), (alpha, color)):
        layer = np.clip(layer, 0, 1)[..., None]
        rgb = rgb * (1 - layer) + paint * layer
    return rgb


def halve(rgb):
    """Moitié de taille : chaque point est la moyenne de quatre, les bords deviennent nets et lisses."""
    return (rgb[::2, ::2] + rgb[1::2, ::2] + rgb[::2, 1::2] + rgb[1::2, 1::2]) / 4


def portrait(name):
    model, clip, moment, bone, frame, turn, height = PORTRAITS[name]
    side = 1024
    scene, rig = load_beast(model, clip, moment)
    head = rig.pose.bones[bone]
    center = rig.matrix_world @ ((head.head + head.tail) / 2)
    middle, size, right, up, look = aim(scene, [p for p in vertices() if (p - center).length < frame], turn, height, side, side, 1.16)
    light(scene, middle, size, right, up, look)
    photo, position = shoot(scene, name, side, side, middle, size, look)
    color, alpha = draw(photo, position, 2)
    write(halve(cut_out(background(side, side), color, alpha, 7)), name)


def put(model, x, y, long, tilt, spin, pitch):
    """Pose une arme dans l'image : son milieu en (x, y), sa longueur, son inclinaison (0 = pointe en haut), son tour et sa bascule vers nous."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, "weapons", model + ".glb"))
    obj = next(o for o in set(bpy.data.objects) - before if o.type == "MESH")
    upright = Matrix.Rotation(math.radians(90), 4, "X") if model.startswith("arc_") else Matrix()  # les arcs sont couchés sur Y
    points = [upright @ obj.matrix_world @ v.co for v in obj.data.vertices]
    low, high = (Vector([pick(p[i] for p in points) for i in range(3)]) for pick in (min, max))
    turn = lambda angle, axis: Matrix.Rotation(math.radians(angle), 4, axis)
    obj.matrix_world = (Matrix.Translation(Vector((x, 0, y))) @ turn(tilt, "Y") @ turn(pitch, "X") @ turn(spin, "Z") @ Matrix.Scale(long / max(high - low), 4)
                        @ Matrix.Translation(-(low + high) / 2) @ upright @ obj.matrix_world)


def weapon(name):
    side = 1024
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    model, tilt, spin, pitch = WEAPONS[name]
    put(model, 0, 0, 1, tilt, spin, pitch)
    bpy.context.view_layer.update()
    middle, size, right, up, look = aim(scene, vertices(), 0, 0, side, side, 1.20)
    light(scene, middle, size, right, up, look)
    photo, position = shoot(scene, name, side, side, middle, size, look)
    color, alpha = draw(photo, position, 2)
    write(halve(cut_out(background(side, side), color, alpha, 9)), name)


# Pièces de tenue : le vêtement que porte le héros, sans personne dedans. Tour et hauteur de l'appareil selon la place.
VIEWS = {"tete": (28, 8), "torse": (22, 6), "mains": (0, 0), "taille": (20, 14), "jambes": (24, 4), "pieds": (38, 16), "bijou": (12, 4)}


def place_of(name):
    for place, ends in (("tete", ("_hat", "_cap", "_crown", "_helm", "_hood")), ("torse", ("_tunic", "_vest", "_cloak", "_plate")), ("mains", ("_gloves", "_gauntlets")), ("taille", ("_belt",)),
                        ("jambes", ("_pants", "_breeches", "_greaves")), ("pieds", ("_boots",))):
        if name.endswith(ends):
            return place
    return "bijou"


def fold_arms(p):
    """Les manches sont modelées bras en croix : on les laisse retomber."""
    side = 1 if p.x > 0 else -1
    far = abs(p.x) - .155
    if far <= 0 or p.z < 1.66 or p.y > .16:  # ni les basques, ni la cape
        return p
    turn = math.radians(66) * min(1, far / .10)
    x, z = far * math.cos(turn), p.z - 1.86
    return Vector((side * (.155 + x + z * math.sin(turn) * .9), p.y, 1.86 - far * math.sin(turn) + z * math.cos(turn)))


def garment(name):
    """Une pièce seule, à plat de tout corps : gants dressés côte à côte, bottes d'aplomb, manches retombées."""
    from atelier import Mesh
    from corps import Body
    from generer_personnages import HERO_TYPES
    side = 1024
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene, sizes, mesh, place = bpy.context.scene, HERO_TYPES["heros_1"], Mesh(2), place_of(name)
    if name in tenues.EARRINGS:
        tenues.EARRINGS[name](mesh, Body(sizes), sizes, 1)
    else:
        tenues.WEAR[name](mesh, Body(sizes), sizes)
    mesh.weights = [{} for _ in mesh.weights]
    if place == "torse":
        mesh.verts = [tuple(fold_arms(Vector(p))) for p in mesh.verts]
    if place == "mains":  # doigts en haut, l'un devant l'autre, dos de la main vers nous
        def stand(p):
            s = 1 if p.x > 0 else -1
            up, out, flat = abs(p.x) - .85, p.y * s, p.z - 1.86
            turn = math.radians(24 * s)
            across, away = out * math.cos(turn) - flat * math.sin(turn) * .6, -flat * math.cos(turn) - out * math.sin(turn) * .5
            lean = math.radians(13 * s)
            return Vector((s * .092 + across * math.cos(lean) + up * math.sin(lean), away + .05 * s, up * math.cos(lean) - across * math.sin(lean) - .03 * s))
        mesh.verts = [tuple(stand(Vector(p))) for p in mesh.verts]
    obj = mesh.finish(name)
    for polygon in obj.data.polygons:
        polygon.use_smooth = False
    bpy.context.view_layer.update()
    turn, height = VIEWS[place]
    if name in tenues.EARRINGS:
        turn = 100
    middle, size, right, up, look = aim(scene, vertices(), turn, height, side, side, 1.20)
    light(scene, middle, size, right, up, look)
    photo, position = shoot(scene, name, side, side, middle, size, look)
    color, alpha = draw(photo, position, 2)
    write(halve(cut_out(background(side, side), color, alpha, 9)), name)


# Les cartes d'armes, au format du bandeau d'une carte : l'hexagone, l'arme entière en plein geste et la lumière de ce geste.
# Les angles tournent comme une montre, 0 en haut. Le repère a son origine en haut à gauche de l'hexagone, marges comprises.
W, H = 1400, 980
MX, MY = 416, 580  # milieu de l'hexagone et de l'image
Y, X = np.mgrid[0:H, 0:W].astype(np.float32)
Y, X = Y + MY - H / 2, X + MX - W / 2
HEXAGON = [(416, 170), (742, 375), (742, 785), (416, 990), (90, 785), (90, 375), (416, 170)]
BLUE, ORANGE, VIOLET, WHITE, GRAY, STEEL = (np.array(c) for c in ((.10, .42, 1.0), (1.0, .46, .10), (.56, .20, 1.0), (.88, .97, 1.0), (.30, .34, .46), (.55, .75, 1.0)))


def toward(angle, far, x=MX, y=MY):
    return x + math.sin(math.radians(angle)) * far, y - math.cos(math.radians(angle)) * far


def mix(rgb, mask, color):
    mask = np.clip(mask, 0, 1)[..., None]
    return rgb * (1 - mask) + np.array(color) * mask


def segment(p, q):
    d = np.array(q, float) - p
    t = np.clip(((X - p[0]) * d[0] + (Y - p[1]) * d[1]) / max((d ** 2).sum(), 1e-6), 0, 1)
    return np.hypot(X - p[0] - t * d[0], Y - p[1] - t * d[1]), t


def neon(rgb, dice, points, width, color, strength=1.0):
    dist = np.min([segment(p, q)[0] for p, q in zip(points, points[1:])], axis=0)
    rgb = rgb + np.array(color) * (np.exp(-dist / (width * 3.6)) * .38 * strength)[..., None]
    return mix(rgb, np.clip(width - dist + .5, 0, 1) * strength, color)


def streak(rgb, dice, p, q, wide, color, strength=.85):
    """Une traînée de lumière, fine à l'arrière et vive à l'avant."""
    dist, t = segment(p, q)
    thick = wide * t ** .7 + .5
    core = np.clip((thick - dist) / (thick * .7), 0, 1) * t
    rgb = rgb + color * (np.exp(-dist / (thick * 1.6 + 2)) * t * .45 * strength)[..., None]
    return rgb + (color * .5 + .5) * (core ** 2 * .75 * strength)[..., None]


def rush(rgb, dice, angle, color, count=6, spread=150, far=420):
    """Un faisceau de traînées dans le sens du coup."""
    for k in range(count):
        side = (k - (count - 1) / 2) / max(count - 1, 1) * 2 * spread + dice.uniform(-12, 12)
        x, y = toward(angle + 90, side)
        rgb = streak(rgb, dice, toward(angle, -far * dice.uniform(.7, 1.1), x, y), toward(angle, far * dice.uniform(-.15, .5), x, y), dice.uniform(6, 15), color)
    return rgb


def slash(rgb, dice, x, y, radius, start, end, wide, color):
    """Un croissant de lumière : le chemin de la lame, qui s'élargit vers la fin du geste."""
    dx, dy = X - x, Y - y
    angle, far = np.degrees(np.arctan2(dx, -dy)), np.hypot(dx, dy)
    way = end - start
    t = ((angle - start) * np.sign(way)) % 360 / abs(way)
    inside = t <= 1
    t = np.clip(t, 0, 1)
    thick = wide * np.sin(np.pi * t ** 1.7) ** .8 * inside + 1e-3
    out = np.abs(far - radius) - thick
    rgb = rgb + color * (np.exp(-np.maximum(out, 0) / 26) * inside * np.sin(np.pi * t) * .45)[..., None]
    rgb = mix(rgb, np.clip(-out / 2, 0, 1) * inside, color)
    # Le fil intérieur, plus clair : deux tons francs, comme sur les armes.
    return mix(rgb, np.clip((thick * .45 - np.abs(far - radius - thick * .4)) / 2, 0, 1) * inside, color * .35 + .65)


def ring(rgb, dice, x, y, radius, color, turns=4):
    for k in range(turns):
        start = k * 360 / turns + dice.uniform(-12, 12)
        rgb = slash(rgb, dice, x, y, radius + (k % 2) * 34 - 17, start, start + 175, 24, color)
    return rgb


def burst(rgb, dice, x, y, radius, color, spikes=15):
    """L'éclat d'un choc : une étoile à pointes inégales."""
    angle, far = (np.arctan2(X - x, Y - y) / math.tau % 1) * spikes, np.hypot(X - x, Y - y)
    index, part = angle.astype(int) % spikes, np.abs(angle % 1 - .5) * 2
    reach = np.array([dice.uniform(.5, 1) for _ in range(spikes)])[index] * radius
    edge = radius * .20 + (reach - radius * .20) * (1 - part) ** 1.7
    rgb = rgb + color * (np.exp(-far / (radius * .55)) * .8)[..., None]
    rgb = mix(rgb, (edge - far) / 2, color)
    return mix(rgb, (edge * .68 - far) / 2, WHITE)


def shards(rgb, dice, x, y, radius, color, count=14, start=0, end=360):
    """Des éclats de bois, de pierre ou de lumière chassés par le choc."""
    for _ in range(count):
        angle, far, size = dice.uniform(start, end), radius * dice.uniform(.55, 1.25), dice.uniform(16, 34)
        cx, cy = toward(angle, far, x, y)
        turn = dice.uniform(0, 120)
        corners = [toward(turn + k * 120 + dice.uniform(-22, 22), size, cx, cy) for k in range(3)]
        for grow_by, paint in ((5, INK), (0, color * dice.uniform(.65, 1.15))):
            mask = np.ones_like(X)
            for (ax, ay), (bx, by) in zip(corners, corners[1:] + corners[:1]):
                length = math.hypot(bx - ax, by - ay)
                mask = np.minimum(mask, ((bx - ax) * (Y - ay) - (by - ay) * (X - ax)) / length + grow_by)
            rgb = mix(rgb, mask, paint)
    return rgb


def smoke(rgb, dice, x, y, wide, high, color, count=22):
    """Des bouffées à deux tons, sombres dessous et claires dessus."""
    for _ in range(count):
        cx, cy, r = dice.gauss(x, wide * .5), dice.gauss(y, high * .5), dice.uniform(34, 84)
        shade = dice.uniform(.5, .9)
        far = np.hypot(X - cx, Y - cy)
        rgb = mix(rgb, np.clip((r - far) / 2, 0, 1) * .75, color * shade * .55)
        rgb = mix(rgb, np.clip((r * .80 - np.hypot(X - cx - r * .1, Y - cy + r * .16)) / 2, 0, 1) * .6, color * shade)
    return rgb


def shell(rgb, dice, x, y, wide, high, color):
    """Une coque de lumière dressée devant soi."""
    far = np.hypot((X - x) / wide, (Y - y) / high)
    rgb = rgb + color * (np.clip(far, 0, 1) ** 4 * (far < 1) * .5)[..., None]
    line = np.abs(far - 1) * min(wide, high)
    rgb = rgb + color * (np.exp(-line / 22) * .45)[..., None]
    return mix(rgb, 5 - line, color * .5 + .5)


def bolts(rgb, dice, x, y, high, color, count=4):
    for k in range(count):
        side = (-1) ** k * dice.uniform(40, 95)
        points = [(x + side * math.sin(math.pi * i / 8) + dice.uniform(-26, 26), y + high * (i / 8 - .5)) for i in range(9)]
        rgb = neon(rgb, dice, points, 3.4, color, .95)
    return rgb


def drops(rgb, dice, points, color):
    for x, y, r in points:
        far = np.hypot(X - x, np.where(Y < y, (Y - y) * .42, Y - y))
        rgb = mix(rgb, r + 6 - far, INK)
        rgb = mix(rgb, r - far, color)
        rgb = mix(rgb, r * .3 - np.hypot(X - x + r * .3, Y - y - r * .1), color * .3 + .7)
    return rgb


def target(rgb, dice, x, y, radius, color):
    for r in (radius, radius * .55):
        points = [toward(a * 10, r, x, y) for a in range(37)]
        rgb = neon(rgb, dice, points, 3, color, .8)
    for a in range(0, 360, 90):
        rgb = neon(rgb, dice, [toward(a, radius * .8, x, y), toward(a, radius * 1.25, x, y)], 3, color, .9)
    return rgb


def glow(rgb, dice, x, y, radius, color, strength=.8):
    return rgb + color * (np.exp(-(np.hypot(X - x, Y - y) / radius) ** 2) * strength)[..., None]


def sparks(rgb, dice, color, count=40):
    for _ in range(count):
        x, y, r = dice.uniform(-220, 1050), dice.uniform(130, 1030), dice.choice([1.8, 2.6, 3.6])
        d = np.hypot((X - x) * .8 + (Y - y) * .5, (Y - y) * .55)
        rgb = rgb + np.array(color) * (np.clip(r - d + .5, 0, 1) * .9 + np.exp(-d / (r * 2)) * .2)[..., None]
    return rgb


EMBER = (1, .62, .22)
SWORD, DAGGER, LEFT, AXE, SPEAR, STAFF, ROUND = "epee_courte", "dague", "dague_gauche", "hache", "lance", "baton", "bouclier_rond"
# carte : armes posées (modèle, x, y, longueur, inclinaison, tour, bascule), effets derrière, effets devant, ombres de l'élan (angle, recul, force)
CARDS = {
    "sword_straight_strike": ([(SWORD, 440, 560, 900, 28, 34, 0)], [(slash, 250, 830, 560, -62, 62, 62, BLUE)], [], []),
    "sword_backhand": ([(SWORD, 400, 610, 900, -58, 34, 0)], [(slash, 470, 700, 470, 100, -78, 66, BLUE)], [], []),
    "sword_lunge": ([(SWORD, MX, MY, 980, 37, 34, 0)], [(rush, 37, BLUE, 6, 160, 480)], [], [(217, 150, .16), (217, 75, .28)]),
    "sword_thrust": ([(SWORD, MX, 580, 820, 0, 30, 0)], [(rush, 0, BLUE, 7, 190, 460)], [], [(180, 90, .25)]),
    "sword_thrust_quick": ([(SWORD, 450, 590, 860, 52, 34, 0)], [(rush, 52, BLUE, 9, 230, 420)], [], [(262, 190, .22), (322, 150, .30), (232, 130, .30)]),
    "sword_thrust_plunging": ([(SWORD, MX, 530, 740, 180, 30, 0)], [(rush, 180, BLUE, 6, 150, 400), (burst, MX, 905, 230, CYAN), (shards, MX, 905, 200, GRAY, 16, -85, 85)], [(glow, MX, 905, 70, WHITE, .9)], []),
    "sword_thrust_piercing": ([("ecu_voyageur", 470, 690, 560, 8, 24, 6), (SWORD, 330, 480, 960, 142, 30, -42)], [(burst, 480, 690, 400, CYAN, 19)], [(shards, 480, 700, 290, STEEL, 13)], []),
    "sword_parry": ([(SWORD, 425, 600, 900, 36, 30, 6), ("epee_usee", 405, 600, 900, -36, 30, -6)], [(burst, MX, 520, 330, CYAN, 17)], [(burst, MX, 545, 120, CYAN, 11)], []),
    "sword_prepared_strike": ([(SWORD, MX, 580, 820, 0, 30, 0)], [(glow, MX, 540, 260, BLUE, .7), (bolts, MX, 540, 800, CYAN, 3)], [(bolts, MX, 520, 700, CYAN, 2)], []),
    "axe_chop": ([(AXE, 420, 600, 860, 40, 180, 0)], [(slash, 250, 860, 580, -60, 64, 74, ORANGE)], [], []),
    "axe_cleave": ([(AXE, 400, 590, 780, 78, 180, 0)], [(slash, 390, 760, 390, -128, 96, 84, ORANGE)], [], []),
    "axe_guard": ([(AXE, 400, 610, 740, 76, 180, 0)], [(shell, MX, 600, 370, 370, CYAN)], [], []),
    "axe_prepared": ([(AXE, 430, 580, 790, 0, 160, 0)], [(glow, 440, 420, 300, ORANGE, .75), (smoke, MX, 930, 300, 50, ORANGE * .5, 14), (rush, 0, ORANGE, 7, 230, 330)], [], []),
    "axe_split": ([("ecu_peau", 470, 760, 520, 24, 24, 8), (AXE, 390, 470, 800, 146, 0, 26)], [(burst, 455, 720, 430, ORANGE, 19)], [(shards, 460, 720, 300, np.array([.50, .30, .15]), 18)], []),
    "axe_whirlwind": ([(AXE, MX, MY, 720, 38, 180, 0)], [(ring, MX, MY, 350, ORANGE, 5)], [], []),
    "axe_charge": ([(AXE, 415, 560, 840, 48, 180, 10)], [(rush, 48, ORANGE, 8, 210, 500), (smoke, 200, 900, 300, 70, np.array([.42, .33, .26]), 20)], [], [(228, 140, .2)]),
    "lance_thrust": ([(SPEAR, 420, 580, 1120, 37, 25, 25)], [(rush, 37, BLUE, 7, 180, 500)], [], [(217, 110, .25)]),
    "lance_skewer": ([("ecu_peau", 330, 690, 400, 22, 38, 10), (ROUND, 520, 440, 400, 0, 38, 10), (SPEAR, 420, 575, 1200, 37, 25, 38)], [(rush, 37, BLUE, 5, 200, 480), (burst, 520, 440, 330, CYAN, 17)], [], []),
    "lance_shaft": ([(SPEAR, 440, 600, 1050, 218, 25, 0)], [(slash, 560, 760, 480, -88, 34, 50, BLUE), (burst, 700, 262, 230, CYAN, 15)], [], []),
    "lance_ring": ([(SPEAR, MX, MY, 860, 58, 25, 0)], [(ring, MX, MY, 370, BLUE, 4)], [], []),
    "lance_brace": ([(SPEAR, 405, 590, 1010, 52, 25, 18)], [(shell, 380, 640, 380, 380, CYAN), (shards, 90, 900, 130, GRAY, 12, -80, 100), (smoke, 90, 940, 160, 26, GRAY * .7, 10)], [], []),
    "lance_prepared": ([(SPEAR, 400, 610, 1080, 37, 25, 25)], [(glow, 640, 290, 190, CYAN, .8), (bolts, 600, 340, 380, CYAN, 3)], [], [(217, 80, .18), (217, 160, .10)]),
    "lance_guard": ([(SPEAR, MX, 600, 1010, 66, 25, 0)], [(shell, MX, 600, 385, 330, CYAN), (rush, 0, BLUE, 5, 260, 300)], [(burst, 590, 495, 150, CYAN, 11)], []),
    "bow_shot": ([("arc_chasse", 420, 590, 820, 38, 0, 0), ("fleche", 470, 520, 640, 128 - 90, 20, 0)], [], [], []),
    "bow_aimed_shot": ([], [], [], []), "bow_quick_shot": ([], [], [], []), "bow_volley": ([], [], [], []), "bow_strike": ([], [], [], []), "bow_dodge": ([], [], [], []),
    "dagger_stab": ([(DAGGER, 430, 560, 760, 40, 34, 0)], [(rush, 40, BLUE, 5, 120, 380)], [(glow, *toward(40, 375, 430, 560), 60, WHITE, .8)], [(220, 80, .25)]),
    "dagger_backstab": ([(DAGGER, MX, 560, 760, 180, 34, 0)], [(smoke, MX, 620, 330, 420, np.array([.20, .13, .34]), 34), (rush, 180, VIOLET, 5, 130, 380)], [(glow, MX, 930, 70, VIOLET, .9)], []),
    "dagger_flurry": ([(DAGGER, 430, 590, 700, 30, 34, 0)], [(slash, 180, 1000, 640, -8, 60, 26, BLUE), (slash, 700, 1010, 640, 14, -58, 26, BLUE), (slash, 300, 1130, 620, -14, 58, 20, CYAN), (slash, 560, 1110, 600, 24, -48, 20, CYAN)], [], []),
    "dagger_throw": ([(DAGGER, 520, 470, 620, 48, 34, 14)], [(streak, (20, 920), (560, 435), 26, BLUE), (slash, 400, 575, 190, 120, 330, 16, CYAN), (slash, 255, 705, 140, 130, 320, 12, CYAN)], [], [(228, 170, .22), (228, 300, .12)]),
    "dagger_twin": ([(DAGGER, 430, 590, 760, 34, 34, 8), (LEFT, 402, 590, 760, -34, 34, -8)], [(slash, 120, 800, 500, -20, 78, 34, BLUE), (slash, 712, 800, 500, 20, -78, 34, BLUE)], [], []),
    "dagger_parry": ([(LEFT, MX, 580, 780, 12, 30, 0)], [(shell, MX, 580, 330, 370, CYAN)], [(burst, 455, 440, 150, CYAN, 11)], []),
    "dagger_prepared": ([(DAGGER, 430, 590, 760, -28, 34, 0)], [(smoke, 330, 900, 330, 80, np.array([.20, .13, .34]), 22), (glow, 300, 330, 210, BLUE, .8), (bolts, 330, 420, 420, CYAN, 2)], [(glow, *toward(-28, 375, 430, 590), 60, WHITE, .9)], []),
    "dagger_poison": ([(DAGGER, 420, 520, 780, 200, 34, 0)], [(glow, 340, 760, 260, VIOLET, .7), (smoke, 330, 930, 260, 40, VIOLET * .45, 14)], [(drops, [(292, 905, 17), (330, 985, 12), (372, 790, 13), (318, 720, 10)], np.array([.66, .24, 1.0]))], []),
    "dagger_dodge": ([(DAGGER, 540, 570, 700, 16, 34, 0)], [(smoke, 330, 860, 330, 90, GRAY, 22), (streak, (40, 440), (470, 440), 10, STEEL), (streak, (20, 580), (430, 580), 14, STEEL), (streak, (60, 720), (400, 720), 8, STEEL)], [], [(270, 130, .30), (270, 250, .18), (270, 360, .10)]),
    "shield_bash": ([(ROUND, 430, 570, 660, 0, 26, 10)], [(burst, 430, 570, 500, CYAN, 23)], [], []),
    "shield_raise": ([(ROUND, 450, 560, 640, 0, 38, 10)], [(shell, MX, 590, 375, 375, CYAN)], [(burst, 190, 450, 170, ORANGE, 13), (shards, 190, 450, 120, np.array([.9, .6, .3]), 8, 200, 360)], []),
    "shield_prepared": ([(ROUND, 470, 580, 640, 0, -34, 6)], [(glow, 470, 560, 420, BLUE, .6), (bolts, 250, 560, 700, CYAN, 3)], [(bolts, 640, 540, 520, CYAN, 2)], [(270, 80, .22), (270, 150, .12)]),
    "shield_wall": ([(ROUND, MX, 460, 500, 0, 14, 6), (ROUND, 235, 740, 500, 0, 14, 6), (ROUND, 597, 740, 500, 0, 14, 6)], [(shell, MX, 610, 395, 420, CYAN)], [], []),
    "hybrid_shield_charge": ([(ROUND, 380, 610, 620, 0, 30, 10), (SWORD, 560, 490, 840, 44, 34, 20)], [(rush, 62, BLUE, 8, 260, 480)], [], [(242, 120, .22)]),
    "staff_strike": ([(STAFF, 440, 560, 840, 205, 20, 0)], [(slash, 180, 700, 520, -20, 84, 42, BLUE), (burst, 265, 905, 260, CYAN, 17)], [(shards, 265, 915, 190, GRAY, 12, -90, 90)], []),
    "staff_sweep": ([(STAFF, 416, 560, 820, 116, 20, 0)], [(slash, 390, 470, 420, -118, -236, 70, BLUE)], [], []),
    "staff_prepared": ([(STAFF, 400, 600, 900, 62, 20, 12)], [(glow, 700, 420, 200, CYAN, .8), (rush, 62, BLUE, 6, 200, 480), (bolts, 660, 430, 320, CYAN, 2)], [], [(242, 90, .2), (242, 170, .12)]),
    "staff_guard": ([(STAFF, MX, 580, 820, 0, 20, 0)], [(shell, MX, 600, 340, 400, CYAN), (glow, MX, 270, 170, CYAN, .7)], [], []),
}
AIM = 52  # les flèches montent vers la droite
CARDS["bow_shot"] = ([("arc_chasse", 430, 565, 860, AIM - 90, 180, 0), ("fleche", 513, 503, 620, AIM, 20, 0)], [(rush, AIM, BLUE, 4, 90, 330)], [], [])
CARDS["bow_aimed_shot"] = ([("arc_chasse", 350, 650, 760, AIM - 90, 180, 0), ("fleche", 418, 593, 540, AIM, 20, 0)], [(target, *toward(AIM, 340), 120, CYAN), (streak, toward(AIM, 60), toward(AIM, 330), 5, CYAN), (glow, *toward(AIM, 340), 90, CYAN, .8)], [], [])
CARDS["bow_quick_shot"] = ([("fleche", *toward(AIM, k * 95 - 40, 416 + k * 78, 580 + k * 150), 640, AIM, 20, 0) for k in (-1, 0, 1)], [(rush, AIM, BLUE, 8, 240, 470)], [], [])
CARDS["bow_volley"] = ([("fleche", x, y, 420, 196, 20, 0) for x, y in ((250, 330), (420, 250), (600, 340), (170, 610), (350, 560), (530, 600), (700, 580), (280, 850), (470, 860), (640, 840))],
                       [(streak, toward(16, 330, x, y), toward(16, 60, x, y), 7, BLUE) for x, y in ((250, 330), (420, 250), (600, 340), (170, 610), (350, 560), (530, 600), (700, 580), (280, 850), (470, 860), (640, 840))], [], [])
CARDS["bow_strike"] = ([("arc_chasse", 420, 610, 880, 40, 0, 0)], [(slash, 200, 850, 560, -58, 50, 48, BLUE), (burst, 650, 320, 230, CYAN, 15)], [], [])
CARDS["bow_dodge"] = ([("arc_chasse", 540, 590, 800, 14, 0, 0)], [(slash, 330, 610, 330, 40, 330, 30, STEEL), (smoke, 300, 920, 300, 40, GRAY, 14)], [], [(270, 120, .32), (270, 230, .20), (270, 330, .11)])


def card(name):
    items, behind, ahead, echoes = CARDS[name]
    dice = random.Random(name)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    for model, x, y, long, *turned in items:
        put(model, (x - MX) / 100, (MY - y) / 100, long / 100, *turned)
    bpy.context.view_layer.update()
    size, axes = W / 100, (Vector((1, 0, 0)), Vector((0, 0, 1)), Vector((0, -1, 0)))
    camera = scene.camera = bpy.data.objects.new("Appareil", bpy.data.cameras.new("Appareil"))
    scene.collection.objects.link(camera)
    camera.data.angle, camera.data.clip_end = 2 * math.atan(.5 / NEAR), size * 50
    camera.location, camera.rotation_euler = axes[2] * size * NEAR, axes[2].to_track_quat("Z", "Y").to_euler()
    light(scene, Vector(), 9.7, *axes)
    photo, position = shoot(scene, name, W, H, Vector(), size, axes[2])
    color, alpha = draw(photo, position, 2)
    rgb = background(W, H)
    rgb = neon(rgb, dice, HEXAGON, 6, CYAN * 1.15)
    for make, *args in behind:
        rgb = make(rgb, dice, *args)
    for angle, far, strength in echoes:  # l'arme une fraction de seconde plus tôt
        x, y = toward(angle, far, 0, 0)
        rgb = mix(rgb, slide(alpha, round(y), round(x)) * strength, (.25, .65, 1.0))
    rgb = cut_out(np.clip(rgb, 0, 1), color, alpha, 8)
    for make, *args in ahead:
        rgb = make(rgb, dice, *args)
    write(halve(sparks(rgb, dice, EMBER)), name)


sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tenues  # noqa: E402

if __name__ == "__main__":
    for table, make in ((PORTRAITS, portrait), (WEAPONS, weapon), (CARDS, card), ({**tenues.WEAR, **tenues.EARRINGS}, garment)):
        for key in table:
            if not only or key in only:
                make(key)
