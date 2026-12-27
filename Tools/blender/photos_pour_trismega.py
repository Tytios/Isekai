"""Photos de nos modèles 3D, à donner à trismega (« Retouche d'une image ») pour qu'il les redessine.

Usage : blender -b -P photos_pour_trismega.py -- <Assets/Models/Generated> <dossier de sortie> <photo…>
Une photo : nom:genre/modèle:geste:moment:tour:hauteur:part:format
  - geste « - » : pose au repos du modèle ; moment : 0 à 1 dans le geste ;
  - tour et hauteur de l'appareil, en degrés ; part : rayon gardé autour de la tête, en part de la bête (1 = tout) ;
  - format : carte (1216 x 736, la bande des cartes) ou portrait (768 x 768).
Exemples : wolf_bite:creatures/loup:Bite:.5:55:4:.42:carte    lich:characters/liche:-:0:22:6:.17:portrait

Consigne qui marche (les images du 27/12/2026) : « Turn this 3D game render into a hand-inked comic book portrait, keeping it
exactly as it is: nothing added, nothing removed, same silhouette, same face, same clothes, same colours. Bold clean black ink
outlines, cel shading in broad angular facets, thin glowing cyan outline around the silhouette, plain very dark navy blue
background. No text, no frame, no 3D render look. Do not add horns. Character: … », puis la bête décrite en une phrase.
Ne pas écrire « same horns, ears… » : il en ajoute alors à ceux qui n'en ont pas. Insectes : préciser « no teeth ».
"""
import math
import sys

import bpy
from mathutils import Vector

FORMATS = {"carte": (1216, 736), "portrait": (768, 768)}


def photograph(root, out, item):
    name, model, clip, moment, turn, high, keep, shape = item.split(":")
    moment, turn, high, keep = map(float, (moment, turn, high, keep))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=f"{root}/{model}.glb")
    scene = bpy.context.scene
    # L'import ajoute des repères d'os en forme de boule : ils ne font pas partie du modèle.
    for ball in [o for o in bpy.data.objects if o.name.startswith("Icosphere")]:
        bpy.data.objects.remove(ball)
    rig = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
    if rig and rig.animation_data:
        rig.animation_data.action = None
        found = False
        for track in rig.animation_data.nla_tracks:
            wanted = track.name == clip or track.name.endswith("|" + clip)
            track.mute = not wanted
            if wanted:
                strip = track.strips[0]
                scene.frame_set(int(strip.frame_start + (strip.frame_end - strip.frame_start) * moment))
                found = True
        if clip != "-" and not found:
            print("Geste introuvable :", item)
    bpy.context.view_layer.update()

    graph, points = bpy.context.evaluated_depsgraph_get(), []
    for part in [o for o in bpy.data.objects if o.type == "MESH"]:
        posed = part.evaluated_get(graph)
        points += [posed.matrix_world @ v.co for v in posed.to_mesh().vertices]
        posed.to_mesh_clear()
    big = max(max(p[i] for p in points) - min(p[i] for p in points) for i in range(3))
    bones = rig.pose.bones if rig else []
    head = next((b for b in bones if b.name.lower() == "head"), None) or next((b for b in bones if "head" in b.name.lower()), None)
    if keep < 1 and head:
        centre = rig.matrix_world @ ((head.head + head.tail) / 2)
        points = [p for p in points if (p - centre).length < big * keep]

    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("gris")
    scene.world.use_nodes = True
    backdrop = scene.world.node_tree.nodes["Background"].inputs
    backdrop[0].default_value, backdrop[1].default_value = (0.42, 0.45, 0.52, 1), 0.8
    sun = bpy.data.objects.new("soleil", bpy.data.lights.new("soleil", "SUN"))
    sun.data.energy, sun.rotation_euler = 3, (math.radians(50), 0, math.radians(-35))
    camera = bpy.data.objects.new("appareil", bpy.data.cameras.new("appareil"))
    camera.data.type, camera.data.clip_end = "ORTHO", 1e4
    scene.collection.objects.link(sun)
    scene.collection.objects.link(camera)
    scene.camera = camera

    # Cadre au plus juste, vu depuis l'appareil.
    width, height = FORMATS[shape]
    t, h = math.radians(turn), math.radians(high)
    away = Vector((math.sin(t) * math.cos(h), -math.cos(t) * math.cos(h), math.sin(h)))
    facing = (-away).to_track_quat("-Z", "Y")
    right, up = facing @ Vector((1, 0, 0)), facing @ Vector((0, 1, 0))
    xs, ys = [p.dot(right) for p in points], [p.dot(up) for p in points]
    span = max(max(xs) - min(xs), (max(ys) - min(ys)) * width / height) * 1.12
    camera.location = right * (max(xs) + min(xs)) / 2 + up * (max(ys) + min(ys)) / 2 + away * big * 20
    camera.rotation_euler = facing.to_euler()
    camera.data.ortho_scale = span
    scene.render.resolution_x, scene.render.resolution_y = width, height
    scene.render.image_settings.file_format = "JPEG"
    scene.render.image_settings.quality = 90
    scene.render.filepath = f"{out}/{name}.jpg"
    bpy.ops.render.render(write_still=True)


root, out, *items = sys.argv[sys.argv.index("--") + 1:]
for item in items:
    photograph(root, out, item)
