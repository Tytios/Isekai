# Passe un objet 3D généré par trismega (80 000 à 250 000 faces, couleurs par sommet) au style du
# jeu : quelques centaines de facettes franches, quatre à six couleurs unies. Outil hors jeu :
#
#   blender -b -P Tools/blender/facettes_trismega.py -- entree.glb sortie.glb triangles hauteur_m [couleurs] [assombrir]
#
# Pourquoi des couleurs unies : le décor du jeu n'a aucune texture ; un dégradé par sommet jurerait.

import random
import sys

import bpy
from mathutils import Vector

source, target, triangles, height = sys.argv[sys.argv.index("--") + 1:][:4]
extra = sys.argv[sys.argv.index("--") + 5:]
colors = int(extra[0]) if extra else 5
darken = float(extra[1]) if len(extra) > 1 else 0.45

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=source)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1:
    bpy.ops.object.join()
obj = bpy.context.view_layer.objects.active
bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
for o in list(bpy.context.scene.objects):
    if o != obj:
        bpy.data.objects.remove(o, do_unlink=True)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.remove_doubles(threshold=0.0005)
bpy.ops.object.mode_set(mode="OBJECT")

for _ in range(4):
    count = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if count <= int(triangles) * 1.1:
        break
    modifier = obj.modifiers.new("Reduction", "DECIMATE")
    modifier.ratio = int(triangles) / count
    bpy.ops.object.modifier_apply(modifier=modifier.name)

# Couleur moyenne de chaque facette, puis regroupement en quelques teintes (k-moyennes).
mesh = obj.data
layer = mesh.color_attributes[0]
faces = []
for poly in mesh.polygons:
    keys = poly.loop_indices if layer.domain == "CORNER" else poly.vertices
    faces.append(sum((Vector(layer.data[k].color[:3]) for k in keys), Vector((0, 0, 0))) / len(poly.vertices))
rng = random.Random(7)
centers = [rng.choice(faces)]
while len(centers) < colors:
    centers.append(max(faces, key=lambda c: min((c - k).length for k in centers)))
for _ in range(12):
    groups = [[] for _ in centers]
    for c in faces:
        groups[min(range(len(centers)), key=lambda i: (c - centers[i]).length)].append(c)
    centers = [sum(g, Vector((0, 0, 0))) / len(g) if g else centers[i] for i, g in enumerate(groups)]

mesh.materials.clear()
for i, c in enumerate(centers):
    # trismega sort des teintes pâles : on assombrit et on resature vers la palette du jeu.
    grey = sum(c) / 3
    color = [max(0.0, min(1.0, (grey + (v - grey) * 1.7) * darken)) for v in c]
    material = bpy.data.materials.new(f"teinte_{i}")
    material.use_nodes = True
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color, 1.0)
    shader.inputs["Roughness"].default_value = 1.0
    mesh.materials.append(material)
for poly, c in zip(mesh.polygons, faces):
    poly.material_index = min(range(len(centers)), key=lambda i: (c - centers[i]).length)
while mesh.color_attributes:
    mesh.color_attributes.remove(mesh.color_attributes[0])

low = Vector([min(v.co[k] for v in mesh.vertices) for k in range(3)])
high = Vector([max(v.co[k] for v in mesh.vertices) for k in range(3)])
factor = float(height) / (high.z - low.z)
for v in mesh.vertices:
    v.co = Vector(((v.co.x - (low.x + high.x) / 2) * factor, (v.co.y - (low.y + high.y) / 2) * factor, (v.co.z - low.z) * factor))
bpy.ops.object.shade_flat()
print("FACETTES", target, len(mesh.polygons), [round((high[k] - low[k]) * factor, 2) for k in range(3)])
bpy.ops.export_scene.gltf(filepath=target, export_format="GLB", export_yup=True)
