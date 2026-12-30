"""Illustrations des cartes des bêtes de région et des bêtes marquantes : la bête en plein geste, prise sur son propre modèle, devant l'hexagone des attaques.

Usage : blender -b -P illustrer_cartes_betes.py -- <Assets/Models/Generated> <Assets/CardArt> [cartes…]
"""
import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Vector

W, H = 832, 1216
# carte : (modèle, geste, moment du geste, angle de la caméra autour de la bête en degrés, serrage du cadre, effet)
CARDS = {
    "stump_gore": ("sanglier_souche", "Gore", .45, 38, 1.0, None), "stump_charge": ("sanglier_souche", "Gallop", .3, 62, 1.0, "poussiere"),
    "bramble_lash": ("rampe_ronce", "Attack", .5, 40, 1.08, None), "bramble_bind": ("rampe_ronce", "Coil", .5, 25, 1.08, "ronces"),
    "root_gore": ("vieille_racine", "Gore", .45, 35, 1.0, None), "root_charge": ("vieille_racine", "Charge", .55, 58, 1.0, "poussiere"), "root_snare": ("vieille_racine", "Attack", .4, 20, 1.0, "ronces"),
    "honey_claw": ("ours_miel", "Claw", .5, 42, .95, None), "honey_slap": ("ours_miel", "Maul", .5, 25, .95, "miel"), "honey_feast": ("ours_miel", "Bite", .4, 60, .95, "miel"),
    "hornet_sting": ("frelon_verger", "Attack", .5, 35, .8, None), "hornet_dart": ("frelon_verger", "Spit", .5, 18, .8, "dard"),
    "amber_mandible": ("reine_ambree", "Attack", .5, 38, .8, None), "amber_lance": ("reine_ambree", "Spit", .5, 20, .8, "dard"), "amber_flow": ("reine_ambree", "Shriek", .5, 28, .8, "miel"),
    "ram_butt": ("belier_cornebloc", "Gore", .45, 35, .95, None), "ram_charge": ("belier_cornebloc", "Gallop", .3, 62, .95, "poussiere"),
    "beetle_horn": ("scarabee_orage", "Attack", .5, 38, .8, None), "beetle_spark": ("scarabee_orage", "Spit", .5, 20, .8, "foudre"),
    "storm_butt": ("cornefoudre", "Gore", .45, 35, .95, None), "storm_charge": ("cornefoudre", "Charge", .55, 60, .95, "foudre"), "storm_arc": ("cornefoudre", "Attack", .4, 22, .95, "foudre"),
}
# Ceux qui marchent sur deux jambes : leurs gestes sont dans la bibliothèque commune.
UPRIGHT = {
    "trophy_bandit": ("chef_bandits", "Interact", .5, 24, .95, None), "trophy_golem": ("golem_pierre", "Melee_2H_Attack_Chop", .42, 34, 1.0, "poussiere"),
    "trophy_lich": ("liche", "Ranged_Magic_Spellcasting", .5, 22, .95, "notes"), "trophy_giant": ("geant_faille", "Gait_Sneak", .3, 48, .95, "poussiere"),
    "shaman_salve": ("gobelin_sorcier", "Ranged_Magic_Spellcasting", .5, 26, .95, "ronces"), "lich_stitch": ("liche", "Ranged_Magic_Raise", .5, 40, .95, "notes"),
}
BEASTS = {"trophy_grinner": ("loup_alpha", "Attack", .4, 20, .95, None), "trophy_queen": ("reine_fourmi", "Shriek", .5, 26, .9, "miel"), "trophy_dragon": ("dragon_ancien", "Roar", .5, 30, 1.0, None)}
# Ce qu'on ramasse : un objet, sans os ni geste.
OBJECTS = {"find_plant": ("ayapana", "", 0, 24, 1.12, None)}
# Les cartes de l'expédition : leurs objets sont modelés par generer_expedition.py, dans un dossier de travail (sous « gather »).
OBJECTS |= {"outing_blast": ("outing_blast", "", 0, 20, 1.1, "miel"), "outing_hook": ("outing_hook", "", 0, 28, 1.05, None),
            "outing_glue": ("outing_glue", "", 0, 24, 1.1, None), "outing_wall": ("outing_wall", "", 0, 26, 1.05, "poussiere")}
CARDS |= UPRIGHT | BEASTS | OBJECTS
COLORS = {"notes": (.50, .90, .62), "poussiere": (.42, .33, .26), "ronces": (.24, .42, .18), "miel": (1.0, .55, .10), "dard": (1.0, .62, .15), "foudre": (.55, .85, 1.0)}
MODELS, OUT, *only = sys.argv[sys.argv.index("--") + 1:]
# Blender compte un chemin relatif depuis la racine du disque, pas depuis le dossier courant.
MODELS, OUT = os.path.abspath(MODELS), os.path.abspath(OUT)


def shoot(name, model, clip, moment, angle, tight):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    upright = os.path.exists(os.path.join(MODELS, "characters", model + ".glb"))
    if upright:
        bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, "characters", "personnages_animations.glb"))
        library = next(o for o in bpy.data.objects if o.type == "ARMATURE")
        gesture = next(t.strips[0].action for t in library.animation_data.nla_tracks if t.name == clip)
        for obj in list(bpy.data.objects):
            bpy.data.objects.remove(obj)
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, "characters" if upright else "creatures" if clip else "gather", model + ".glb"))
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "AgX"
    world = scene.world = bpy.data.worlds.new("Nuit")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (.13, .15, .24, 1)
    rig = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
    if upright:
        rig.animation_data_create().action = gesture
        rig.animation_data.action_slot = gesture.slots[0]
        begin, end = gesture.frame_range
        scene.frame_set(int(begin + (end - begin) * moment))
    elif rig:
        rig.animation_data.action = None
    for track in () if upright or not rig else rig.animation_data.nla_tracks:
        track.mute = track.name != clip
        if track.name == clip:
            strip = track.strips[0]
            scene.frame_set(int(strip.frame_start + (strip.frame_end - strip.frame_start) * moment))
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    points = [o.matrix_world @ v.co for o in (m.evaluated_get(graph) for m in bpy.data.objects if m.type == "MESH" and (m.parent or not rig)) for v in o.data.vertices]
    turn = math.radians(angle)
    look = Vector((math.sin(turn), -math.cos(turn), .22)).normalized()
    camera = scene.camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(camera)
    camera.data.type = "ORTHO"
    camera.rotation_euler = (-look).to_track_quat("-Z", "Y").to_euler()
    bpy.context.view_layer.update()
    right, up = camera.rotation_euler.to_matrix() @ Vector((1, 0, 0)), camera.rotation_euler.to_matrix() @ Vector((0, 1, 0))
    xs, ys = [p.dot(right) for p in points], [p.dot(up) for p in points]
    middle = right * (min(xs) + max(xs)) / 2 + up * (min(ys) + max(ys)) / 2
    camera.location = middle + look * 20
    # La bête déborde un peu du cadre : on la sent plus proche.
    wide = max((max(xs) - min(xs)) * 1.02 * tight, (max(ys) - min(ys)) * W / H * 1.5)
    camera.data.ortho_scale = wide * H / W
    for offset, color, power in (((2.5, -3, 4), (1, .86, .70), 700), ((-5, 1, 3), (.30, .55, 1), 900), ((4, 4, 3), (.95, .30, .40), 700)):
        lamp = bpy.data.lights.new("Lumiere", "AREA")
        lamp.color, lamp.energy, lamp.size = color, power, 2
        obj = bpy.data.objects.new("Lumiere", lamp)
        obj.location = middle + Vector(offset) * 1.3
        obj.rotation_euler = (middle - obj.location).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(obj)
    scene.render.resolution_x, scene.render.resolution_y = W, H
    path = os.path.join(OUT, name + ".png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path


Y, X = np.mgrid[0:H, 0:W].astype(np.float32)


def segment(p, q):
    d = np.array(q, float) - p
    t = np.clip(((X - p[0]) * d[0] + (Y - p[1]) * d[1]) / max((d ** 2).sum(), 1e-6), 0, 1)
    return np.hypot(X - p[0] - t * d[0], Y - p[1] - t * d[1])


def neon(rgb, points, width, color, strength):
    dist = np.min([segment(p, q) for p, q in zip(points, points[1:])], axis=0)
    core, glow = np.clip(width - dist + .5, 0, 1)[..., None], np.exp(-dist / (width * 3.4))[..., None]
    color = np.array(color)
    return rgb * (1 - core * strength) + color * core * strength + color * glow * .32 * strength


def blur(mask, radius):
    for axis in (0, 1):
        total = np.cumsum(np.concatenate([np.zeros_like(mask[:1]), np.pad(mask, ((radius, radius), (0, 0)))], axis=0) if axis == 0 else
                          np.concatenate([np.zeros_like(mask[:, :1]), np.pad(mask, ((0, 0), (radius, radius)))], axis=1), axis=axis)
        size = 2 * radius + 1
        mask = (total[size:] - total[:-size]) / size if axis == 0 else (total[:, size:] - total[:, :-size]) / size
    return mask


def compose(path, name, effect):
    image = bpy.data.images.load(path)
    beast = np.array(image.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1]
    dice = random.Random(name)
    u, v = (X - W / 2) / (W / 2), (Y - H / 2) / (H / 2)
    rgb = np.array([.040, .060, .115]) + np.exp(-((u * 1.3) ** 2 + (v * 1.2) ** 2) * 2.2)[..., None] * np.array([.075, .055, .145])
    hexagon = [(420, 172), (740, 400), (740, 765), (420, 968), (97, 765), (97, 400), (420, 172)]
    rgb = neon(rgb, hexagon, 5, (.66, .24, .33), .95)
    tint = COLORS.get(effect)
    if effect in ("poussiere", "miel"):
        # Une traîne de poussière ou de miel au ras du sol, derrière la bête.
        for _ in range(26):
            x, y, r = dice.uniform(20, W - 20), dice.gauss(905, 32), dice.uniform(26, 78)
            puff = np.clip((r - np.hypot((X - x) * .8, (Y - y) * 1.7)) / 3, 0, 1)[..., None] * .55
            rgb = rgb * (1 - puff) + np.array(tint) * dice.uniform(.35, .75) * puff
    alpha = np.clip(beast[..., 3], 0, 1)
    ring = np.clip(blur(alpha, 5) * 3.2, 0, 1)[..., None]
    rgb = rgb * (1 - ring) + np.array([.012, .014, .028]) * ring
    color = beast[..., :3]
    # Trois tons francs plutôt qu'un dégradé de rendu : la bête paraît dessinée.
    light = color.max(axis=2, keepdims=True)
    steps = np.round(light * 9) / 9
    color = np.clip(color / np.maximum(light, 1e-3) * (light * .45 + steps * .55) * 1.18, 0, 1)
    rgb = rgb * (1 - alpha[..., None]) + color * alpha[..., None]
    if effect in ("ronces", "foudre", "dard"):
        for k in range({"ronces": 5, "foudre": 5, "dard": 3}[effect]):
            if effect == "ronces":
                x = 60 + k * 118 + dice.uniform(-20, 20)
                tall, sway = dice.uniform(230, 330), dice.uniform(34, 62)
                points = [(x + sway * math.sin(i * .28 + k), 1040 - tall * i / 26 + 14 * math.sin(i * .5 + k)) for i in range(27)]
                for i in range(3, 27, 4):  # les épines, un côté puis l'autre
                    p, s = points[i], 1 if i % 8 == 3 else -1
                    rgb = neon(rgb, [p, (p[0] + 20 * s, p[1] - 13)], 2.6, (.80, .34, .36), .9)
            elif effect == "foudre":
                x, side = dice.uniform(120, W - 120), dice.uniform(-160, 160)
                points = [(x + side * i / 7 + (0 if i in (0, 7) else dice.uniform(-32, 32)), 250 + i * 95) for i in range(8)]
            else:
                x, y = dice.uniform(150, 420), 560 + k * 130
                points = [(x, y), (x - 130, y + 85)]
            rgb = neon(rgb, points, {"ronces": 7, "foudre": 3.4, "dard": 6}[effect], tint, .9 if effect != "ronces" else .75)
    for _ in range(26):
        x, y, r = dice.uniform(30, W - 30), dice.uniform(230, 1010), dice.choice([1.8, 2.4, 3.4])
        d = np.hypot((X - x) * .8 + (Y - y) * .5, (Y - y) * .55)
        rgb = rgb + np.array(tint or (1, .62, .22)) * (np.clip(r - d + .5, 0, 1) * .9 + np.exp(-d / (r * 2)) * .2)[..., None]
    result = np.ones((H, W, 4), dtype=np.float32)
    result[..., :3] = np.clip(rgb, 0, 1)
    image.pixels = result[::-1].ravel()
    image.filepath_raw, image.file_format = path, "PNG"
    image.save()


for card, (model, clip, moment, angle, tight, effect) in CARDS.items():
    if card in only or (not only and not card.startswith("outing_")):
        compose(shoot(card, model, clip, moment, angle, tight), card, effect)
        print("carte", card)
