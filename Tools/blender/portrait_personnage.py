"""Portrait d'un personnage, pris sur son propre modèle.

Usage : blender -b -P portrait_personnage.py -- <modele.glb> <portrait.png>
"""
import math
import sys

import bpy
from mathutils import Matrix, Vector

glb, portrait = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.eevee.taa_render_samples = 64
world = bpy.data.worlds.new("Nuit")
scene.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.004, 0.009, 0.026, 1)
scene.view_settings.view_transform = "AgX"
top = max((o.matrix_world @ Vector(c)).z for o in bpy.data.objects if o.type == "MESH" for c in o.bound_box)
face = Vector((0, 0, top - .37))

# Au repos, les bras sont en croix : on les laisse tomber le long du corps.
armature = next(o for o in bpy.data.objects if o.type == "ARMATURE")
for bone in armature.pose.bones:
    if bone.name.lower().startswith("upperarm"):
        along = bone.tail - bone.head
        down = Vector((.16 * (1 if along.x > 0 else -1), 0, -1))
        turn = along.rotation_difference(down).to_matrix().to_4x4()
        spot = Matrix.Translation(bone.head)
        bone.matrix = spot @ turn @ spot.inverted() @ bone.matrix


def light(at, color, power, size):
    lamp = bpy.data.lights.new("Lumiere", "AREA")
    lamp.color, lamp.energy, lamp.size = color, power, size
    obj = bpy.data.objects.new("Lumiere", lamp)
    obj.location = face + Vector(at)
    obj.rotation_euler = (-Vector(at)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(obj)


light((1.8, -2.4, -.2), (1.0, .80, .60), 95, .8)
light((-1.6, 1.0, .9), (.16, .55, 1.0), 900, .5)
light((1.6, 1.2, .7), (.16, .55, 1.0), 600, .5)
camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
scene.collection.objects.link(camera)
scene.camera = camera
camera.location = face + Vector((1.1, -4.2, -.05))
camera.rotation_euler = (face - camera.location).to_track_quat("-Z", "Y").to_euler()
camera.data.lens = 190
scene.render.resolution_x = scene.render.resolution_y = 512
scene.render.filepath = portrait
bpy.ops.render.render(write_still=True)
