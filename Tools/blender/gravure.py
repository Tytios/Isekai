"""Mise en scène et gravure : les dessins de l'histoire, tirés des modèles du jeu.

`Stage` compose une scène (personnages du jeu posés à la main, décor en facettes, lumières), puis `engrave`
la tire comme une gravure sur bois à deux encres : un noir bleuté et une seule couleur. Chaque facette reçoit
des tailles d'une direction à elle, comme le ferait une gouge : le dessin garde ainsi la matière des modèles.
Rien n'est généré : regards, mains et prises d'arme sont réglés dans `dessiner_histoire.py`.
"""
import math
import os
import random

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "Models", "Generated"))
INK = np.array([.030, .042, .072], np.float32)
PAPER = np.array([.900, .872, .800], np.float32)
ACCENTS = {"bleu": (.235, .560, .900), "ocre": (.890, .560, .220), "gris": (.500, .560, .640)}


def rough(name, tone, accent=False, glow=0.0):
    """Matière mate en gris ; `accent` : elle s'imprime avec l'encre de couleur."""
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    color = (tone, tone * .45, tone * .05, 1) if accent else (tone, tone, tone, 1)
    bsdf.inputs["Base Color"].default_value = color
    bsdf.inputs["Roughness"].default_value = 1
    bsdf.inputs["Specular IOR Level"].default_value = 0
    if glow:
        bsdf.inputs["Emission Color"].default_value = color
        bsdf.inputs["Emission Strength"].default_value = glow
    return mat


class Figure:
    """Un personnage du jeu, posé articulation par articulation (repère : il regarde vers -Y)."""

    def __init__(self, stage, model, at, yaw=0.0, scale=.76, head=1.0, keep=("Corps",), hide=()):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, "characters", model + ".glb"))
        new = [o for o in bpy.data.objects if o not in before]
        self.rig = next(o for o in new if o.type == "ARMATURE")
        for o in new:
            if o.type == "MESH" and (o.name.startswith("Icosphere") or (len(new) > 6 and not any(o.name.startswith(k) for k in keep)) or any(o.name.startswith(h) for h in hide)):
                bpy.data.objects.remove(o)
        if self.rig.animation_data:
            self.rig.animation_data_clear()
        for bone in self.rig.pose.bones:
            bone.matrix_basis = Matrix.Identity(4)
        self.rig.rotation_mode = "XYZ"
        self.rig.location, self.rig.rotation_euler, self.rig.scale = at, (0, 0, math.radians(yaw)), (scale,) * 3
        self.stage, self.k = stage, scale
        self.refresh()
        if head != 1:
            self.rig.pose.bones["head"].scale = (head,) * 3
            self.refresh()

    def refresh(self):
        bpy.context.view_layer.update()

    def at(self, bone):
        return self.rig.matrix_world @ self.rig.pose.bones[bone].head

    def turn(self, bone, rotation):
        """Tourne un os (et ce qui en dépend) autour de sa tête, dans le repère du monde."""
        pose = self.rig.pose.bones[bone]
        world = self.rig.matrix_world
        pivot = world @ pose.head
        q = rotation.to_matrix().to_4x4()
        pose.matrix = world.inverted() @ (Matrix.Translation(pivot) @ q @ Matrix.Translation(-pivot)) @ world @ pose.matrix
        self.refresh()

    def spin(self, bone, axis, degrees):
        """Même chose, autour d'un axe donné dans le repère du personnage."""
        self.turn(bone, Quaternion(self.rig.matrix_world.to_quaternion() @ Vector(axis), math.radians(degrees)))

    def point(self, bone, child, target):
        """L'os regarde vers `target` : la tête de `child` vient sur la ligne."""
        start = self.at(bone)
        self.turn(bone, (self.at(child) - start).rotation_difference(Vector(target) - start))

    def reach(self, side, target, pole):
        """Main posée en `target`, coude tiré vers `pole` (deux os, solution exacte)."""
        self._two("upperarm." + side, "lowerarm." + side, "hand." + side, target, pole)

    def step(self, side, target, pole):
        """Cheville posée en `target`, genou tiré vers `pole`."""
        self._two("upperleg." + side, "lowerleg." + side, "foot." + side, target, pole)

    def _two(self, a, b, c, target, pole):
        start, mid, end, target = self.at(a), self.at(b), self.at(c), Vector(target)
        l1, l2 = (mid - start).length, (end - mid).length
        way = target - start
        d = min(max(way.length, abs(l1 - l2) + 1e-3), l1 + l2 - 1e-3)
        way.normalize()
        out = Vector(pole) - start
        out = (out - way * out.dot(way)).normalized()
        cos = (l1 * l1 + d * d - l2 * l2) / (2 * l1 * d)
        elbow = start + way * l1 * cos + out * l1 * math.sqrt(max(0, 1 - cos * cos))
        self.point(a, b, elbow)
        self.point(b, c, start + way * d)

    def look(self, target, share=.35):
        """Le visage se tourne vers `target`, le buste l'accompagne un peu."""
        for bone, part in (("chest", share), ("head", 1.0)):
            facing = self.facing(bone)
            wanted = (Vector(target) - (self.at("head") + Vector((0, 0, .12 * self.k)))).normalized()
            # D'abord le lacet, ensuite le tangage : la tête ne se penche pas de côté.
            yaw = math.atan2(facing.x * wanted.y - facing.y * wanted.x, facing.x * wanted.x + facing.y * wanted.y)
            self.turn(bone, Quaternion((0, 0, 1), yaw * part))
            facing = self.facing(bone)
            pitch = math.asin(max(-1, min(1, wanted.z))) - math.asin(max(-1, min(1, facing.z)))
            self.turn(bone, Quaternion(Vector((facing.x, facing.y, 0)).normalized().cross(Vector((0, 0, 1))), pitch * part))

    def facing(self, bone):
        pose = self.rig.pose.bones[bone]
        turned = pose.matrix.to_quaternion() @ pose.bone.matrix_local.to_quaternion().inverted()
        return (self.rig.matrix_world.to_quaternion() @ (turned @ Vector((0, -1, 0)))).normalized()

    def smile(self, amount):
        """Relève les coins de la bouche et le dedans des sourcils : un visage attendri."""
        for mesh in [o.data for o in self.rig.children_recursive if o.type == "MESH"]:
            for v in mesh.vertices:
                x, z = abs(v.co.x), v.co.z
                if v.co.y < -.04 and x < .055 and 2.040 < z < 2.092:
                    v.co.z += amount * .0125 * min(1, (x / .026) ** 2) * (1 - abs(z - 2.066) / .027)
                elif v.co.y < -.06 and x < .030 and 2.186 < z < 2.232:
                    v.co.z += amount * .007 * (1 - x / .030)

    def drop(self, z=0.0):
        """Baisse ou lève le bassin, les pieds suivront avec `step`."""
        pose = self.rig.pose.bones["hips"]
        pose.matrix = Matrix.Translation((0, 0, z / self.k)) @ pose.matrix
        self.refresh()

    def hold(self, side, obj, way, up=(0, 0, 1), slide=0.0):
        """Met dans le poing un objet dont le manche suit +Z, pointe vers `way`."""
        grip = self.at("handslot." + side)
        z = Vector(way).normalized()
        x = Vector(up).cross(z)
        x = (x if x.length > 1e-3 else Vector((1, 0, 0))).normalized()
        obj.matrix_world = Matrix.Translation(grip + z * slide) @ Matrix((x, z.cross(x), z)).transposed().to_4x4() @ Matrix.Scale(obj.scale.x, 4)
        return grip


class Stage:
    def __init__(self, size=(1216, 832), accent="ocre", seed=1):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        self.size, self.accent, self.seed = size, accent, seed
        self.random = random.Random(seed)
        self.scene = bpy.context.scene
        self.scene.render.engine = "BLENDER_EEVEE"
        self.scene.view_settings.view_transform = "Standard"
        world = bpy.data.worlds.new("Ciel")
        world.use_nodes = True
        self.scene.world = world
        self.sky = world.node_tree.nodes["Background"].inputs
        self.night(.02)

    def night(self, tone, accent=False):
        self.sky[0].default_value = (tone, tone * (.45 if accent else 1), tone * (.05 if accent else 1), 1)

    # ------------------------------------------------ décor
    def mesh(self, name, verts, faces, mat, at=(0, 0, 0), yaw=0.0, scale=1.0):
        data = bpy.data.meshes.new(name)
        data.from_pydata(verts, [], faces)
        data.materials.append(mat)
        obj = bpy.data.objects.new(name, data)
        obj.location, obj.rotation_euler, obj.scale = at, (0, 0, math.radians(yaw)), (scale,) * 3
        self.scene.collection.objects.link(obj)
        return obj

    def box(self, size, at, mat, yaw=0.0, tilt=(0, 0), wobble=0.0):
        """Boîte posée sur `at` ; `wobble` : coins taillés à la main."""
        x, y, z = (s / 2 for s in size)
        w = lambda: self.random.uniform(-wobble, wobble)
        verts = [(a * x + w(), b * y + w(), c * z + z + w()) for c in (-1, 1) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        faces = [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
        obj = self.mesh("Boite", verts, faces, mat, at, yaw)
        obj.rotation_euler.x, obj.rotation_euler.y = math.radians(tilt[0]), math.radians(tilt[1])
        return obj

    def ground(self, height, mat, x=(-30, 30), y=(-10, 60), step=1.5):
        """Sol en triangles, à la hauteur `height(x, y)`."""
        nx, ny = int((x[1] - x[0]) / step), int((y[1] - y[0]) / step)
        verts = []
        for j in range(ny + 1):
            for i in range(nx + 1):
                px = x[0] + i * step + (self.random.uniform(-.3, .3) * step if 0 < i < nx else 0)
                py = y[0] + j * step + (self.random.uniform(-.3, .3) * step if 0 < j < ny else 0)
                verts.append((px, py, height(px, py)))
        faces = []
        for j in range(ny):
            for i in range(nx):
                a = j * (nx + 1) + i
                faces += [(a, a + 1, a + nx + 2), (a, a + nx + 2, a + nx + 1)] if (i + j) % 2 else [(a, a + 1, a + nx + 1), (a + 1, a + nx + 2, a + nx + 1)]
        return self.mesh("Sol", verts, faces, mat)

    def model(self, path, at, yaw=0.0, scale=1.0, tilt=(0, 0)):
        """Un modèle du jeu, réuni sous un seul repère."""
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, path + ".glb"))
        new = [o for o in bpy.data.objects if o not in before]
        root = bpy.data.objects.new("Pose", None)
        self.scene.collection.objects.link(root)
        for o in new:
            if o.parent is None:
                o.parent = root
        root.location, root.scale = at, (scale,) * 3
        root.rotation_euler = (math.radians(tilt[0]), math.radians(tilt[1]), math.radians(yaw))
        return root

    def figure(self, *args, **kwargs):
        return Figure(self, *args, **kwargs)

    # ------------------------------------------------ lumière et cadre
    def sun(self, way, power=3.0, accent=False, soft=.02):
        lamp = bpy.data.lights.new("Soleil", "SUN")
        lamp.energy, lamp.angle = power, soft
        lamp.color = (1, .45, .05) if accent else (1, 1, 1)
        obj = bpy.data.objects.new("Soleil", lamp)
        obj.rotation_euler = Vector(way).to_track_quat("-Z", "Y").to_euler()
        self.scene.collection.objects.link(obj)

    def lamp(self, at, power, accent=False, size=.1, shadow=True):
        lamp = bpy.data.lights.new("Lampe", "POINT")
        lamp.energy, lamp.shadow_soft_size, lamp.use_shadow = power, size, shadow
        lamp.color = (1, .45, .05) if accent else (1, 1, 1)
        obj = bpy.data.objects.new("Lampe", lamp)
        obj.location = at
        self.scene.collection.objects.link(obj)

    def camera(self, at, target, lens=35, roll=0.0):
        cam = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
        cam.location = at
        cam.rotation_euler = (Vector(target) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        cam.rotation_euler.rotate_axis("Z", math.radians(roll))
        cam.data.lens, cam.data.clip_end = lens, 2000
        self.scene.collection.objects.link(cam)
        self.scene.camera = cam

    # ------------------------------------------------ tirage
    def _shot(self, path):
        self.scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        image = bpy.data.images.load(path)
        image.colorspace_settings.name = "Non-Color"
        w, h = image.size
        a = np.array(image.pixels[:], np.float32).reshape(h, w, 4)[:, :, :3]
        bpy.data.images.remove(image)
        return a

    def grey(self, keep=()):
        """Passe toutes les matières du jeu en gris : la couleur appartient à la seconde encre."""
        for mat in bpy.data.materials:
            if not mat.use_nodes or mat.name.split(".")[0] in keep:
                continue
            for node in mat.node_tree.nodes:
                if node.type == "BSDF_PRINCIPLED":
                    socket = node.inputs["Base Color"]
                    for link in list(socket.links):
                        mat.node_tree.links.remove(link)
                    c = socket.default_value
                    if c[0] > .04 and abs(c[1] - c[0] * .45) < .01 and c[2] < c[0] * .08:
                        continue  # déjà une matière d'accent
                    g = (.30 * c[0] + .59 * c[1] + .11 * c[2]) ** .8
                    name = mat.name.split(".")[0]
                    # Le regard se lit de loin : iris et pupille pleins de noir, blanc de l'œil franc.
                    g = .0 if name.startswith("iris") or name == "nuit" else .9 if name == "oeil" else g * .35 if name.startswith("cheveux") else g
                    socket.default_value = (g, g, g, 1)
                    node.inputs["Roughness"].default_value = 1
                    node.inputs["Metallic"].default_value = 0
                    node.inputs["Specular IOR Level"].default_value = 0
                    if node.inputs["Emission Strength"].default_value > 0:
                        node.inputs["Emission Color"].default_value = (1, .45, .05, 1)

    def print(self, path, black=.10, white=.46, pitch=9.0, keep=(), shape=True):
        """Rend la scène au double de sa taille, la grave, et la réduit."""
        scene = self.scene
        scene.render.resolution_x, scene.render.resolution_y = self.size[0] * 2, self.size[1] * 2
        scene.render.resolution_percentage = 100
        self.grey(keep)
        raw = os.path.splitext(path)[0]
        beauty = self._shot(raw + "_rendu.png")
        # Second rendu : l'orientation de chaque facette et sa distance, pour les tailles et les contours.
        over = bpy.data.materials.new("Normales")
        over.use_nodes = True
        nodes, links = over.node_tree.nodes, over.node_tree.links
        nodes.clear()
        geo, emit, out = nodes.new("ShaderNodeNewGeometry"), nodes.new("ShaderNodeEmission"), nodes.new("ShaderNodeOutputMaterial")
        half = nodes.new("ShaderNodeVectorMath")
        half.operation = "MULTIPLY_ADD"
        half.inputs[1].default_value = half.inputs[2].default_value = (.5, .5, .5)
        links.new(geo.outputs["Normal"], half.inputs[0])
        links.new(half.outputs[0], emit.inputs["Color"])
        links.new(emit.outputs[0], out.inputs["Surface"])
        scene.view_layers[0].material_override = over
        self.night(0)
        scene.view_settings.view_transform = "Raw"
        normal = self._shot(raw + "_normales.png")
        for extra in ("_rendu.png", "_normales.png"):
            os.remove(raw + extra)
        art = engrave(beauty, normal, ACCENTS[self.accent], self.seed, black, white, pitch)
        h, w = art.shape[0] // 2, art.shape[1] // 2
        art = art[:h * 2, :w * 2].reshape(h, 2, w, 2, 3).mean((1, 3))
        image = bpy.data.images.new("Tirage", w, h)
        image.colorspace_settings.name = "Non-Color"
        image.pixels.foreach_set(np.concatenate([art, np.ones((h, w, 1), np.float32)], 2).astype(np.float32).ravel())
        image.filepath_raw, image.file_format = path, "PNG"
        image.save()
        print("GRAVURE", path)


def grain(h, w, cell, rng):
    """Bruit doux de maille `cell`, entre 0 et 1."""
    gh, gw = h // cell + 3, w // cell + 3
    g = rng.random((gh, gw), np.float32)
    y, x = np.arange(h, dtype=np.float32) / cell, np.arange(w, dtype=np.float32) / cell
    yi, xi = y.astype(int), x.astype(int)
    fy, fx = (y - yi)[:, None], (x - xi)[None, :]
    fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    a, b = g[yi][:, xi], g[yi][:, xi + 1]
    c, d = g[yi + 1][:, xi], g[yi + 1][:, xi + 1]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def soft(a, r):
    """Flou carré de rayon r (deux passes)."""
    for axis in (0, 1):
        pad = np.concatenate([np.repeat(a.take([0], axis), r + 1, axis), a, np.repeat(a.take([-1], axis), r, axis)], axis)
        s = np.cumsum(pad, axis, dtype=np.float64)
        n = a.shape[axis]
        a = ((s.take(range(2 * r + 1, 2 * r + 1 + n), axis) - s.take(range(0, n), axis)) / (2 * r + 1)).astype(np.float32)
    return a


def shifted(a, dy, dx):
    """Décale l'encre sans la faire réapparaître de l'autre côté."""
    return np.pad(a, ((dy, 0), (0, dx)), "edge")[:a.shape[0], dx:]


def engrave(beauty, normal, accent, seed, black, white, pitch):
    rng = np.random.default_rng(seed)
    h, w = beauty.shape[:2]
    high = beauty.max(2)
    chroma = (high - beauty.min(2)) / np.maximum(high, .02)
    tone = np.maximum(beauty @ np.array([.30, .59, .11], np.float32), high * .72)
    tone = tone + (grain(h, w, 90, rng) - .5) * .05 + (grain(h, w, 14, rng) - .5) * .035
    level = np.clip((tone - black) / (white - black), 0, 1)

    # Une direction de taille par facette ; le ciel (sans normale) est gravé à l'horizontale.
    empty = normal.sum(2) < .02
    n = normal * 2 - 1
    angle = np.round((np.arctan2(n[:, :, 1], n[:, :, 0]) * .5 + n[:, :, 2] * .9) / .30) * .30
    angle = np.where(empty, .03, angle)
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    sway = (grain(h, w, 70, rng) - .5) * 9 + (grain(h, w, 22, rng) - .5) * 3.2
    phase = (-x * np.sin(angle) + y * np.cos(angle) + sway) / pitch
    line = 1 - np.abs((phase % 1) * 2 - 1)
    # La gouge entre et sort du bois : le trait change d'épaisseur le long de sa course.
    along = (x * np.cos(angle) + y * np.sin(angle)) / 60 + np.floor(phase) * 7.31
    line = line + .13 * np.sin(along * 3.1) + (grain(h, w, 5, rng) - .5) * .22
    cut = np.clip((level * 1.16 - .08 - (1 - line)) * 5 + .5, 0, 1)
    cut = np.where(level <= .02, 0, np.where(level >= .98, 1, cut))

    # Contours : là où l'orientation saute, l'encre reste. En pleine ombre, le contour se creuse en clair.
    step = 2
    jump = np.zeros((h, w), np.float32)
    jump[step:, :] = np.maximum(jump[step:, :], np.abs(normal[step:] - normal[:-step]).max(2))
    jump[:, step:] = np.maximum(jump[:, step:], np.abs(normal[:, step:] - normal[:, :-step]).max(2))
    edge = soft(np.clip((jump - .16) * 6, 0, 1), 2) * (1.1 + (grain(h, w, 30, rng) - .5) * 1.4)
    edge = np.clip(edge * 1.9 - .25, 0, 1)
    dark = np.clip(1 - soft(level, 9) * 6, 0, 1)
    cut = cut * (1 - edge * (1 - dark))
    cut = np.maximum(cut, np.clip(edge * 1.2 - .45, 0, 1) * dark * .8)

    fibre = (grain(h, w, 3, rng) - .5) * .05 + (grain(h, w, 260, rng) - .5) * .05
    paper = PAPER + fibre[:, :, None]
    # Seconde encre, à plat sous le noir, un rien décalée comme au tirage à la main.
    color = shifted(np.clip((soft(chroma, 3) - .38) * 7, 0, 1), 3, 4)
    worn = np.clip(.93 + (grain(h, w, 6, rng) - .5) * .35, 0, 1)
    plate = paper * (1 - (color * worn)[:, :, None]) + np.array(accent, np.float32) * (color * worn)[:, :, None]
    solid = np.clip(1.02 - np.clip(grain(h, w, 4, rng) * grain(h, w, 37, rng) - .56, 0, 1) * 1.6, 0, 1)
    ink = ((1 - cut) * solid)[:, :, None]
    return np.clip(plate * (1 - ink) + INK * ink, 0, 1)
