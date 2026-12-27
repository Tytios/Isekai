"""Portrait d'une bête : sa tête, de face, prise sur son propre modèle, avec le liseré bleu des autres portraits.

Usage : blender -b -P portrait_bete.py -- <modele.glb> <portrait.png> [largeur du cadre]
"""
import sys

import bpy
import numpy as np
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
glb, portrait, wide = args[0], args[1], float(args[2]) if len(args) > 2 else 1.5
SIZE = 512
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.film_transparent = True
scene.view_settings.view_transform = "AgX"
world = scene.world = bpy.data.worlds.new("Nuit")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (.10, .13, .20, 1)
armature = next(o for o in bpy.data.objects if o.type == "ARMATURE")
armature.animation_data.action = None
for track in armature.animation_data.nla_tracks:
    track.mute = track.name != "Idle"
scene.frame_set(5)
bpy.context.view_layer.update()
head = next(b for b in armature.pose.bones if b.name in ("Head", "skull"))
center = armature.matrix_world @ ((head.head + head.tail) / 2) + Vector((.06, 0, .05))


def light(offset, color, power, size):
    lamp = bpy.data.lights.new("Lumiere", "AREA")
    lamp.color, lamp.energy, lamp.size = color, power, size
    obj = bpy.data.objects.new("Lumiere", lamp)
    obj.location = center + Vector(offset)
    obj.rotation_euler = (-Vector(offset)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(obj)


light((1.4, -3.0, 2.0), (1.0, .88, .74), 190, 1.2)
light((-3.0, -.4, 1.2), (.25, .60, 1.0), 260, 1.2)
light((2.6, 1.6, 1.8), (.25, .60, 1.0), 260, 1.2)
camera = scene.camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
scene.collection.objects.link(camera)
camera.data.type = "ORTHO"
camera.data.ortho_scale = wide
camera.location = center + Vector((.75, -4.0, .70))
camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()
scene.render.resolution_x = scene.render.resolution_y = SIZE
scene.render.filepath = portrait
bpy.ops.render.render(write_still=True)

image = bpy.data.images.load(portrait)
pixels = np.array(image.pixels[:], dtype=np.float32).reshape(SIZE, SIZE, 4)
alpha = pixels[..., 3]


def spread(mask, radius):
    """Flou carré répété : un halo doux autour de la silhouette."""
    for axis in (0, 1):
        total = np.zeros_like(mask)
        for shift in range(-radius, radius + 1):
            total += np.roll(mask, shift, axis)
        mask = total / (2 * radius + 1)
    return mask


# Le corps se fond dans la nuit : une tête, pas une statue coupée.
across, up = np.meshgrid(np.linspace(-1, 1, SIZE), np.linspace(-1, 1, SIZE))
fade = np.clip((.98 - np.hypot(across + .02, (up - .10) * .95)) / .38, 0, 1)
fade = fade * fade * (3 - 2 * fade)
fade[:14], fade[-14:] = 0, 0  # le flou fait le tour de l'image
night = np.array([.020, .034, .070], dtype=np.float32)
halo = (np.clip(spread(alpha, 9) * 1.6, 0, 1) * fade)[..., None] * .55
edge = (np.clip(spread(alpha, 3) * 2.2, 0, 1) * fade)[..., None]
alpha = alpha * fade
blue = np.array([.16, .62, .85], dtype=np.float32)
out = night * (1 - halo) + blue * .35 * halo
out = out * (1 - edge) + blue * edge
body = alpha[..., None]
out = np.where(body > 0, night * (1 - fade[..., None]) + out * fade[..., None], out)
out = out * (1 - body) + pixels[..., :3] * body
pixels[..., :3], pixels[..., 3] = out, 1
image.pixels = pixels.ravel()
image.filepath_raw, image.file_format = portrait, "PNG"
image.save()
