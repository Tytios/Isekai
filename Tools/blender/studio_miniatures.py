"""Studio des miniatures : portraits, objets et cartes photographiés sur les modèles du jeu, avec un trait d'encre et un liseré bleu.

Usage : blender -b -P studio_miniatures.py -- <Assets/Models/Generated> <dossier de sortie> [noms…]
"""
import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

MODELS, OUT, *only = sys.argv[sys.argv.index("--") + 1:]
NEAR = 1.7  # distance de l'appareil, en tailles de sujet
CYAN, NIGHT, INK = np.array([.20, .68, .90]), np.array([.045, .062, .125]), np.array([.012, .014, .028])

# portrait : modèle, geste, moment, os visé, rayon cadré autour de lui, tour et hauteur de la caméra (degrés)
PORTRAITS = {
    "iron_fang_wolf": ("creatures/loup_croc_de_fer", "Attack", .5, "Head", 1.0, 28, 0),
    "giant_weaver": ("creatures/tisseuse", "Attack", .5, "skull", 1.0, 18, 14),
    "old_root": ("creatures/vieille_racine", "Idle", .3, "Head", 1.75, 32, 2),
}
OBJECTS = {"short_sword": ("weapons/epee_courte", 42, 34)}
CARDS = {"sword_lunge": "weapons/epee_courte", "iron_bite": ("creatures/loup_croc_de_fer", "Attack", .5, 30, 0, 2.0)}


def load(model, clip=None, moment=0.0):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, model + ".glb"))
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
    line = np.clip((gap - .020) / .02, 0, 1) * solid
    return grow(line, width)


def draw(photo, position, width):
    """Rend la couleur dessinée du sujet et sa silhouette."""
    alpha = np.clip(photo[..., 3], 0, 1)
    color = photo[..., :3]
    bright = np.percentile(color.max(axis=2)[alpha > .5], 88)
    color = np.clip(color * np.clip(.72 / bright, .85, 2.0), 0, 1)  # une bête sombre reste lisible en vignette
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


def portrait(name):
    model, clip, moment, bone, frame, turn, height = PORTRAITS[name]
    side = 1024
    scene, rig = load(model, clip, moment)
    head = rig.pose.bones[bone]
    center = rig.matrix_world @ ((head.head + head.tail) / 2)
    points = [p for p in vertices() if (p - center).length < frame]
    middle, size, right, up, look = aim(scene, points, turn, height, side, side, 1.16)
    light(scene, middle, size, right, up, look)
    photo, position = shoot(scene, name, side, side, middle, size, look)
    color, alpha = draw(photo, position, 2)
    write(cut_out(background(side, side), color, alpha, 7), name)


def thing(name):
    model, tilt, spin = OBJECTS[name]
    side = 1024
    scene, _ = load(model)
    for obj in [o for o in bpy.data.objects if o.type == "MESH"]:
        obj.matrix_world = Matrix.Rotation(math.radians(tilt), 4, "Y") @ Matrix.Rotation(math.radians(spin), 4, "Z") @ obj.matrix_world
    bpy.context.view_layer.update()
    middle, size, right, up, look = aim(scene, vertices(), 0, 0, side, side, 1.24)
    light(scene, middle, size, right, up, look)
    photo, position = shoot(scene, name, side, side, middle, size, look)
    color, alpha = draw(photo, position, 2)
    write(cut_out(background(side, side), color, alpha, 7), name)


# Les cartes.
W, H = 832, 1216
Y, X = np.mgrid[0:H, 0:W].astype(np.float32)
HEXAGON = [(416, 170), (742, 390), (742, 770), (416, 990), (90, 770), (90, 390), (416, 170)]


def segment(p, q):
    d = np.array(q, float) - p
    t = np.clip(((X - p[0]) * d[0] + (Y - p[1]) * d[1]) / max((d ** 2).sum(), 1e-6), 0, 1)
    return np.hypot(X - p[0] - t * d[0], Y - p[1] - t * d[1]), t


def hexagon(rgb, color):
    dist = np.min([segment(p, q)[0] for p, q in zip(HEXAGON, HEXAGON[1:])], axis=0)
    core, glow = np.clip(5 - dist + .5, 0, 1)[..., None], np.exp(-dist / 20)[..., None]
    return rgb * (1 - core) + color * core + color * glow * .35


def streak(rgb, p, q, wide, color, strength):
    """Une traînée de lumière, fine à l'arrière et vive à l'avant."""
    dist, t = segment(p, q)
    thick = wide * t ** .7 + .5
    core = np.clip((thick - dist) / (thick * .7), 0, 1) * t
    glow = np.exp(-dist / (thick * 1.6 + 2)) * t
    return rgb + color * (glow * .45 * strength)[..., None] + np.array([.75, .95, 1.0]) * (core ** 2 * .6 * strength)[..., None]


def sparks(rgb, dice, color, count=30):
    for _ in range(count):
        x, y, r = dice.uniform(30, W - 30), dice.uniform(200, 1020), dice.choice([1.8, 2.6, 3.6])
        d = np.hypot((X - x) * .8 + (Y - y) * .5, (Y - y) * .55)
        rgb = rgb + np.array(color) * (np.clip(r - d + .5, 0, 1) * .9 + np.exp(-d / (r * 2)) * .2)[..., None]
    return rgb


def lunge(name):
    """La lame tendue vers l'avant, et l'élan derrière elle."""
    scene, _ = load(CARDS[name])
    for obj in [o for o in bpy.data.objects if o.type == "MESH"]:
        obj.matrix_world = Matrix.Rotation(math.radians(37), 4, "Y") @ Matrix.Rotation(math.radians(34), 4, "Z") @ obj.matrix_world
    bpy.context.view_layer.update()
    middle, size, right, up, look = aim(scene, vertices(), 0, 0, W, H, 1.10)
    light(scene, middle, size, right, up, look)
    photo, position = shoot(scene, name, W, H, middle, size, look)
    color, alpha = draw(photo, position, 2)
    rgb = hexagon(background(W, H), CYAN)
    ahead = np.array([math.sin(math.radians(37)), -math.cos(math.radians(37))])
    side = np.array([-ahead[1], ahead[0]])
    core = np.array([W / 2, H / 2])
    for offset, back, front, wide, strength in ((0, 760, 300, 46, .9), (-92, 560, 60, 13, .8), (88, 600, 120, 16, .8), (-150, 420, -60, 6, .6), (146, 460, 20, 7, .6)):
        rgb = streak(rgb, core - ahead * back + side * offset, core + ahead * front + side * offset, wide, np.array([.10, .42, 1.0]), strength)
    # L'épée une fraction de seconde plus tôt : deux ombres de lumière en retrait.
    for far, strength in ((150, .16), (75, .28)):
        ghost = slide(alpha, round(-ahead[1] * far), round(-ahead[0] * far))[..., None]
        rgb = rgb * (1 - ghost * strength) + np.array([.25, .65, 1.0]) * ghost * strength
    rgb = cut_out(rgb, color, alpha, 6)
    write(sparks(rgb, random.Random(name), (1, .62, .22)), name)


def pounce(name):
    """La bête en plein bond, dans l'hexagone rouge des attaques ennemies."""
    model, clip, moment, turn, height, frame = CARDS[name]
    scene, rig = load(model, clip, moment)
    middle, size, right, up, look = aim(scene, [p for p in vertices() if (p - rig.matrix_world @ rig.pose.bones["Head"].head).length < frame], turn, height, W, H, 1.0)
    light(scene, middle, size, right, up, look)
    photo, position = shoot(scene, name, W, H, middle, size, look)
    color, alpha = draw(photo, position, 2)
    red = np.array([.86, .22, .30])
    rgb = hexagon(background(W, H, .05), red)
    rgb = cut_out(rgb, color, alpha, 6, red)
    write(sparks(rgb, random.Random(name), (1, .45, .22)), name)


for table, make in ((PORTRAITS, portrait), (OBJECTS, thing)):
    for key in table:
        if not only or key in only:
            make(key)
for key, maker in (("sword_lunge", lunge), ("iron_bite", pounce)):
    if not only or key in only:
        maker(key)
