# Préparation d'un modèle généré (plateforme IA : TripoSR / Blender) pour le jeu.
# Outil hors jeu, lancé par Blender en ligne de commande (voir Tools/preparer-modele.bat) :
#
#   blender -b -P Tools/blender/preparer_modele.py -- entree.glb sortie.glb [options]
#
# Options :
#   --triangles N      nombre de triangles visé (réduction « collapse »), défaut 3000
#   --taille M         plus grande dimension horizontale visée, en mètres (défaut : inchangée)
#   --hauteur M        hauteur visée, en mètres (prioritaire sur --taille)
#   --rotation-x DEG   rotation à appliquer autour de X avant tout (modèle couché)
#   --rotation-z DEG   rotation autour de l'axe vertical (orientation de la face avant)
#   --texture PX       côté maximal de la texture (défaut 1024)
#   --tuile            tuile hexagonale : recadrée à 2 m d'un côté plat à l'autre (selon X),
#                      dessus à Z = 0 (le fond descend où il veut)
#   --normales         recalcule les normales vers l'extérieur (faces retournées = trous en jeu)
#   --sur-place        ne déplace ni ne redimensionne (tuile déjà aux bonnes cotes)
#   --apercu IMG.png   rendu de contrôle (vue de trois quarts)
#
# Pourquoi : les modèles de TripoSR sortent à ~250 000 triangles, avec une texture de 2048 px
# et une couleur de base assombrie (0,4). Le jeu en pose des centaines : on vise quelques
# milliers de triangles, une texture de 1024 px, le pied du modèle à Z = 0 et centré.

import math
import sys

import bpy
from mathutils import Vector


def arguments():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    options = {"triangles": 3000, "taille": None, "hauteur": None, "rotation-x": 0.0,
               "rotation-z": 0.0, "texture": 1024, "tuile": False, "apercu": None,
               "normales": False, "sur-place": False}
    positional = []
    i = 0
    while i < len(argv):
        key = argv[i]
        if key in ("--tuile", "--normales", "--sur-place"):
            options[key[2:]] = True
        elif key.startswith("--"):
            name = key[2:]
            value = argv[i + 1]
            i += 1
            options[name] = value if name == "apercu" else float(value)
        else:
            positional.append(key)
        i += 1
    if len(positional) != 2:
        raise SystemExit("Usage : -- entree.glb sortie.glb [options]")
    return positional[0], positional[1], options


def bounds(obj):
    corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    low = Vector((min(c.x for c in corners), min(c.y for c in corners), min(c.z for c in corners)))
    high = Vector((max(c.x for c in corners), max(c.y for c in corners), max(c.z for c in corners)))
    return low, high


def main():
    source, target, options = arguments()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=source)

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active

    # Détache le maillage de ses parents (nœud « world » de TripoSR) en gardant sa place.
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    for o in list(bpy.context.scene.objects):
        if o != obj:
            bpy.data.objects.remove(o, do_unlink=True)

    obj.rotation_euler.rotate_axis("X", math.radians(options["rotation-x"]))
    obj.rotation_euler.rotate_axis("Z", math.radians(options["rotation-z"]))
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Réduction du maillage : « collapse » garde la silhouette et les coordonnées de texture.
    # Plusieurs passes : sur un maillage non fermé, une passe s'arrête avant le compte visé.
    # D'abord recoller les sommets dédoublés à l'import (coutures de texture) : sinon la
    # réduction bute sur ces bords et s'arrête bien au-dessus du compte visé.
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=0.0001)
    if options["normales"]:
        bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    wanted = int(options["triangles"])
    for _ in range(4):
        triangles = sum(len(p.vertices) - 2 for p in obj.data.polygons)
        if triangles <= wanted * 1.1:
            break
        modifier = obj.modifiers.new("Reduction", "DECIMATE")
        modifier.ratio = wanted / triangles
        bpy.ops.object.modifier_apply(modifier=modifier.name)

    low, high = bounds(obj)
    size = high - low
    if options["sur-place"]:
        pass
    elif options["tuile"]:
        factor = 2.0 / size.x
        obj.scale = (factor, factor, factor)
        bpy.ops.object.transform_apply(scale=True)
        low, high = bounds(obj)
        obj.location -= Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, high.z))
    else:
        if options["hauteur"]:
            factor = options["hauteur"] / size.z
        elif options["taille"]:
            factor = options["taille"] / max(size.x, size.y)
        else:
            factor = 1.0
        obj.scale = (factor, factor, factor)
        bpy.ops.object.transform_apply(scale=True)
        low, high = bounds(obj)
        obj.location -= Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    bpy.ops.object.transform_apply(location=True)

    # Couleurs : TripoSR assombrit la texture (couleur de base 0,4) ; on rend la vraie couleur.
    for slot in obj.material_slots:
        material = slot.material
        if material and material.node_tree:
            for node in material.node_tree.nodes:
                if node.type == "BSDF_PRINCIPLED":
                    linked = node.inputs["Base Color"].is_linked
                    if not linked:
                        continue
                    node.inputs["Metallic"].default_value = 0.0
                    node.inputs["Roughness"].default_value = 0.9
                elif node.type == "MIX" or node.type == "MIX_RGB":
                    pass
            # Le facteur de couleur importé devient un nœud de multiplication : on le neutralise.
            for node in material.node_tree.nodes:
                if node.type in ("MIX", "MIX_RGB") and node.blend_type == "MULTIPLY":
                    for socket in node.inputs:
                        if socket.type == "RGBA" and not socket.is_linked:
                            socket.default_value = (1, 1, 1, 1)

    maximum = int(options["texture"])
    for image in bpy.data.images:
        if image.size[0] > maximum or image.size[1] > maximum:
            ratio = maximum / max(image.size[0], image.size[1])
            image.scale(int(image.size[0] * ratio), int(image.size[1] * ratio))

    # Lissé : la texture porte le détail ; des facettes plates feraient du bruit après réduction.
    # (Tuiles : facettes franches, style low poly.)
    if options["sur-place"] or options["tuile"]:
        bpy.ops.object.shade_flat()
    else:
        bpy.ops.object.shade_smooth()
    triangles = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    low, high = bounds(obj)
    print(f"PREPARATION : {triangles} triangles, boîte {tuple(round(v, 3) for v in low)} → {tuple(round(v, 3) for v in high)}")

    bpy.ops.export_scene.gltf(filepath=target, export_format="GLB", use_selection=False, export_yup=True,
                              export_image_format="JPEG", export_jpeg_quality=88)

    if options["apercu"]:
        render_preview(obj, options["apercu"])


def render_preview(obj, path):
    scene = bpy.context.scene
    low, high = bounds(obj)
    center = (low + high) / 2
    radius = max((high - low).length, 0.01)
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(camera)
    camera.location = center + Vector((radius * 0.9, -radius * 1.3, radius * 0.9))
    camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = camera
    sun = bpy.data.objects.new("Soleil", bpy.data.lights.new("Soleil", "SUN"))
    sun.rotation_euler = (math.radians(50), 0, math.radians(30))
    scene.collection.objects.link(sun)
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.light = "STUDIO"
    scene.render.resolution_x = 640
    scene.render.resolution_y = 480
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


main()
