"""Portrait, illustration de carte et icône d'une créature, rendus depuis son propre modèle.

Usage : blender -b -P illustrer_creature.py -- <modele.glb> <portrait.png> <carte.png> <icone.png>
"""
import math
import sys

import bpy
from mathutils import Vector

glb, portrait, card, icon = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
world = bpy.data.worlds.new("Nuit")
scene.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.006, 0.014, 0.040, 1)
scene.view_settings.view_transform = "AgX"
armature = next(o for o in bpy.data.objects if o.type == "ARMATURE")


def light(at, color, power, size):
    lamp = bpy.data.lights.new("Lumiere", "AREA")
    lamp.color, lamp.energy, lamp.size = color, power, size
    obj = bpy.data.objects.new("Lumiere", lamp)
    obj.location = at
    obj.rotation_euler = (Vector((0, -.8, 2)) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(obj)


light((3, -6, 5), (1.0, .82, .62), 420, 2)
light((-4, 2, 4), (.20, .60, 1.0), 1500, 2)
light((4, 3, 3), (.20, .60, 1.0), 900, 2)
camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
scene.collection.objects.link(camera)
scene.camera = camera


def shoot(path, clip, frame, target, offset, lens, size):
    for track in armature.animation_data.nla_tracks:
        track.mute = track.name != clip
    scene.frame_set(frame)
    camera.location = Vector(target) + Vector(offset)
    camera.rotation_euler = (Vector(target) - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.lens = lens
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


armature.animation_data.action = None
shoot(portrait, "Idle", 5, (0, -1.35, 2.85), (2.6, -4.2, .3), 85, (256, 256))
shoot(card, "Attack", 14, (0, -.75, 1.95), (5.2, -7.5, .4), 62, (384, 576))
shoot(icon, "Idle", 5, (0, -1.45, 3.35), (1.4, -4.2, .1), 125, (256, 256))
