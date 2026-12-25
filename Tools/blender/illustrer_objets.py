"""Icônes d'objets rendues à partir de petits modèles maison, sur le halo bleu nuit des autres icônes.

Usage : blender -b -P illustrer_objets.py -- [noms…]   (sortie : Assets/Textures/Items/<nom>.png)
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_taverne as taverne  # noqa: E402
from generer_decor import Builder, box, cylinder, prism  # noqa: E402
from mathutils import Euler, Vector  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Textures", "Items")
rod = taverne.rod
decor.PALETTE.update({
    "acier_i": ((.46, .52, .62), .35), "acier_sombre": ((.17, .20, .27), .5), "cuir_i": ((.20, .085, .042), .8), "cuir_clair": ((.34, .17, .085), .8),
    "bois_i": ((.27, .155, .082), .9), "pierre_i": ((.052, .062, .085), .9), "craie": ((.74, .75, .72), 1.0), "page": ((.62, .53, .38), 1.0), "encre": ((.035, .035, .06), 1.0),
    "laiton_i": ((.55, .34, .10), .45), "flamme_i": ((1.0, .55, .16), 1.0), "ruban": ((.30, .040, .045), .9),
})
decor.EMISSIVE["flamme_i"] = 4.0


def tally():
    """L'ardoise du meunier : des traits par paquets de cinq, le dernier arrêté au milieu."""
    b = Builder()
    box(b, -.80, -.05, -1.0, .80, .03, 1.0, "pierre_i")
    for x0, z0, x1, z1 in ((-.92, -1.12, -.80, 1.12), (.80, -1.12, .92, 1.12), (-.80, 1.0, .80, 1.12), (-.80, -1.12, .80, -1.0)):
        box(b, x0, -.10, z0, x1, .06, z1, "bois_i")
    rng = random.Random(5)
    for row in range(4):
        for group in range(2):
            x, z = -.62 + group * .70, .62 - row * .44
            last = row == 3 and group == 1
            for k in range(2 if last else 4):
                sway = rng.uniform(-.018, .018)
                foot = z - (.02 if last and k == 1 else .15)
                rod(b, (x + k * .125 + sway, -.062, z + .15), (x + k * .125, -.062, foot), .019, "craie", sides=5)
            if not last:
                rod(b, (x - .06, -.066, z - .09), (x + .44, -.066, z + .09), .019, "craie", sides=5)
    return b.finish("tally")


def dome(b, x, y, z, r, mat, brim):
    """Un casque de mineur : calotte à pans, bord, et la petite lampe."""
    rings = [(0, 1.0), (.34, .95), (.66, .74), (.88, .40)]
    for (h0, r0), (h1, r1) in zip(rings, rings[1:]):
        cylinder(b, x, y, z + h0 * r, z + h1 * r, r0 * r, mat, segments=9, top_radius=r1 * r)
    cylinder(b, x, y, z - .05 * r, z + .03 * r, 1.22 * r, brim, segments=11)
    box(b, x - .09 * r, y - 1.0 * r, z + .10 * r, x + .09 * r, y - .80 * r, z + .62 * r, brim)
    cylinder(b, x, y - 1.02 * r, z + .30 * r, z + .62 * r, .17 * r, "laiton_i", segments=7)
    cylinder(b, x, y - 1.10 * r, z + .37 * r, z + .55 * r, .11 * r, "flamme_i", segments=6)


def helmets():
    b = Builder()
    dome(b, -.82, .10, 0, .52, "acier_sombre", "cuir_i")
    dome(b, .20, .05, 0, .42, "acier_i", "cuir_i")
    dome(b, 1.02, 0, 0, .31, "acier_sombre", "cuir_i")
    return b.finish("helmets")


def register():
    """Le registre, ouvert à la dernière page : la même ligne, encore et encore."""
    b = Builder()
    box(b, -1.16, -.80, -.10, 1.16, .80, -.03, "cuir_i")
    for s in (-1, 1):
        for k in range(4):
            w = 1.05 - k * .015
            prism(b, [Vector((0, -.72, .03 + k * .035)), Vector((s * w, -.72, -.03 + k * .035)), Vector((s * w, .72, -.03 + k * .035)), Vector((0, .72, .03 + k * .035))], Vector((0, 0, .032)), "page")
        for i in range(8):
            y = .56 - i * .155
            end = .92 if s < 0 or i < 5 else .55
            if s > 0 and i > 5:
                continue
            slope = lambda x: .166 - .06 * abs(x) / 1.05 + .012
            a, c = s * .16, s * end
            rod(b, (a, y, slope(a)), (c, y, slope(c)), .014, "encre", sides=4)
    prism(b, [Vector((.03, -.98, .17)), Vector((.12, -.98, .17)), Vector((.12, .74, .185)), Vector((.03, .74, .185))], Vector((0, 0, .012)), "ruban")
    return b.finish("register")


def small_blade():
    """La seule lame réussie. À la taille d'un enfant."""
    b = Builder()
    w, t = .155, .05
    for s in (-1, 1):
        prism(b, [Vector((0, -t, .02)), Vector((s * w, 0, .02)), Vector((s * w * .82, 0, 1.12)), Vector((0, 0, 1.52)), Vector((0, -t, 1.14))][:3] + [Vector((0, -t, 1.14))], Vector((0, .05, 0)), "acier_i" if s < 0 else "acier_sombre")
        prism(b, [Vector((0, -t, 1.14)), Vector((s * w * .82, 0, 1.12)), Vector((0, 0, 1.52))], Vector((0, .05, 0)), "acier_i" if s < 0 else "acier_sombre")
    rod(b, (-.36, 0, .0), (.36, 0, .0), .055, "laiton_i", sides=6)
    rod(b, (0, 0, -.04), (0, 0, -.50), .062, "cuir_i", sides=7)
    for k in range(3):
        rod(b, (0, 0, -.12 - k * .14), (0, 0, -.16 - k * .14), .072, "cuir_clair", sides=7)
    rod(b, (0, 0, -.50), (0, 0, -.62), .085, "laiton_i", sides=6)
    return b.finish("small_blade")


# Nom : (modèle, inclinaison en degrés, cadrage).
ITEMS = {
    "mill_tally": (tally, (-6, 8, 24), 3.6),
    "miner_helmets": (helmets, (-14, 0, 16), 3.7),
    "garrison_register": (register, (-46, 0, 14), 3.6),
    "small_blade": (small_blade, (0, 24, 10), 3.1),
}


def backdrop(scene, distance=6):
    """Le halo : bleu au centre, presque noir au bord."""
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, distance, 0), rotation=(math.radians(90), 0, 0))
    plane = bpy.context.object
    mat = bpy.data.materials.new("Halo")
    mat.use_nodes = True
    tree = mat.node_tree
    tree.nodes.clear()
    coord, length, ramp = tree.nodes.new("ShaderNodeTexCoord"), tree.nodes.new("ShaderNodeVectorMath"), tree.nodes.new("ShaderNodeValToRGB")
    light, out = tree.nodes.new("ShaderNodeEmission"), tree.nodes.new("ShaderNodeOutputMaterial")
    length.operation = "LENGTH"
    ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (.011, .042, .125, 1), (.0068, .0095, .024, 1)
    ramp.color_ramp.elements[1].position = 1.0
    scale = tree.nodes.new("ShaderNodeMath")
    scale.operation, scale.inputs[1].default_value = "MULTIPLY", 1 / 2.0
    tree.links.new(coord.outputs["Object"], length.inputs[0])
    tree.links.new(length.outputs["Value"], scale.inputs[0])
    tree.links.new(scale.outputs[0], ramp.inputs[0])
    tree.links.new(ramp.outputs[0], light.inputs[0])
    tree.links.new(light.outputs[0], out.inputs[0])
    plane.data.materials.append(mat)


def draw(name):
    build, tilt, size = ITEMS[name]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    obj = build()
    if obj.name not in scene.collection.objects:
        scene.collection.objects.link(obj)
    center = sum((Vector(c) for c in obj.bound_box), Vector()) / 8
    turn = Euler([math.radians(-a) for a in tilt]).to_matrix().to_4x4()
    obj.matrix_world = turn @ obj.matrix_world.copy() @ __import__("mathutils").Matrix.Translation(-center)
    backdrop(scene)
    for lamp_name, power, angle, tint in (("Soleil", 4.2, (50, 0, -36), (1, .93, .84)), ("Contre", 5.0, (118, 0, 150), (.35, .62, 1)), ("Face", 1.1, (78, 0, 20), (.7, .8, 1))):
        lamp = bpy.data.lights.new(lamp_name, "SUN")
        lamp.energy, lamp.color, lamp.angle = power, tint, .08
        lamp_obj = bpy.data.objects.new(lamp_name, lamp)
        lamp_obj.rotation_euler = [math.radians(a) for a in angle]
        scene.collection.objects.link(lamp_obj)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    camera.data.type, camera.data.ortho_scale = "ORTHO", size
    camera.location, camera.rotation_euler = (0, -10, 0), (math.radians(90), 0, 0)
    scene.collection.objects.link(camera)
    scene.camera = camera
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 64
    scene.render.resolution_x = scene.render.resolution_y = 512
    scene.view_settings.view_transform = "Standard"
    scene.render.filepath = os.path.abspath(os.path.join(OUT, name + ".png"))
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    asked = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for item in asked or ITEMS:
        draw(item)
