"""Socle commun des générateurs de personnages, créatures et objets (Blender, sans interface).

Contient la palette, la classe Mesh (maillage low poly fait de tubes à facettes, poids d'os
inclus), l'export glTF et les rendus de contrôle. Les modèles sont originaux ; seules les
animations (et donc les squelettes qu'elles pilotent) viennent des packs CC0.

Repère Blender : Z vers le haut, l'avant du personnage est -Y, sa gauche est +X.
"""
import math
import os

import bpy
from mathutils import Vector

FPS = 30

# Couleurs : tissus et cuirs sombres, peaux naturelles ; l'accent lumineux est le « Bleu d'éveil »
# de la charte (#3FA9FF), l'améthyste (#8A5CFF) étant réservée à ce qui est rare ou menaçant.
PALETTE = {
    "peau": (0.46, 0.26, 0.17), "peau_claire": (0.55, 0.35, 0.26), "peau_halee": (0.30, 0.145, 0.085),
    "bouche": (0.36, 0.15, 0.11), "oeil": (0.75, 0.78, 0.80), "nuit": (0.012, 0.016, 0.032),
    "cheveux_bruns": (0.055, 0.030, 0.020), "cheveux_noirs": (0.014, 0.014, 0.024), "cheveux_blonds": (0.30, 0.18, 0.065),
    "cheveux_argent": (0.36, 0.39, 0.46), "cheveux_roux": (0.30, 0.075, 0.025), "cheveux_gris": (0.26, 0.25, 0.25),
    "cuir": (0.115, 0.058, 0.030), "cuir_sombre": (0.060, 0.034, 0.024), "cuir_clair": (0.20, 0.110, 0.052),
    "tunique": (0.082, 0.050, 0.034), "lin": (0.24, 0.205, 0.150), "tablier": (0.34, 0.30, 0.235),
    "marine": (0.022, 0.045, 0.120), "bleu_nuit": (0.012, 0.022, 0.060), "anthracite": (0.030, 0.034, 0.046),
    "violet_sombre": (0.060, 0.028, 0.110), "vert_sombre": (0.030, 0.075, 0.048), "ocre": (0.22, 0.120, 0.040),
    "bordeaux": (0.16, 0.022, 0.030), "fourrure": (0.095, 0.068, 0.050), "fourrure_claire": (0.21, 0.17, 0.135),
    "acier": (0.36, 0.40, 0.47), "acier_sombre": (0.10, 0.115, 0.145), "or": (0.62, 0.40, 0.11), "bois": (0.20, 0.105, 0.045),
    "bois_clair": (0.36, 0.21, 0.09), "corde": (0.55, 0.48, 0.34),
    "mana": (0.05, 0.40, 1.00), "mana_violet": (0.26, 0.10, 1.00), "poison": (0.55, 0.08, 1.00), "braise": (1.0, 0.09, 0.05), "seve": (0.16, 1.00, 0.30),
    "loup": (0.075, 0.085, 0.110), "loup_clair": (0.20, 0.22, 0.27), "loup_noir": (0.018, 0.018, 0.028), "croc": (0.70, 0.66, 0.56),
    "robe": (0.155, 0.125, 0.120), "robe_claire": (0.42, 0.40, 0.40),
    "peau_gobelin": (0.115, 0.190, 0.050), "peau_gobelin_sombre": (0.070, 0.130, 0.050), "os": (0.52, 0.48, 0.38), "os_sombre": (0.27, 0.24, 0.18),
    "rouille": (0.20, 0.085, 0.040), "pierre": (0.150, 0.160, 0.175), "pierre_claire": (0.255, 0.265, 0.280), "mousse": (0.060, 0.115, 0.040),
    "ombre": (0.010, 0.009, 0.020), "sanglier": (0.085, 0.052, 0.035), "sanglier_clair": (0.170, 0.110, 0.070), "ours": (0.052, 0.050, 0.058), "ours_clair": (0.120, 0.118, 0.130),
    "araignee": (0.030, 0.024, 0.034), "araignee_claire": (0.110, 0.070, 0.095), "croute": (0.045, 0.022, 0.018), "lave": (1.0, 0.22, 0.03), "lave_claire": (1.0, 0.50, 0.10),
    "gelee": (0.05, 0.36, 0.09), "gelee_claire": (0.30, 0.75, 0.22), "gelee_venin": (0.14, 0.03, 0.34), "gelee_venin_claire": (0.36, 0.14, 0.70),
}
EMISSION = {"mana": 2.2, "mana_violet": 2.6, "poison": 2.2, "seve": 1.8, "braise": 2.5, "lave": 1.3, "lave_claire": 2.4}
ALPHA = {"gelee": 0.72, "gelee_venin": 0.76}
GLOSSY = {"acier": 0.35, "acier_sombre": 0.4, "or": 0.35, "gelee": 0.15, "gelee_claire": 0.15, "gelee_venin": 0.15, "gelee_venin_claire": 0.15}


def material(name):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        shader = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        color = (*PALETTE[name], 1)
        shader.inputs["Base Color"].default_value = color
        shader.inputs["Roughness"].default_value = GLOSSY.get(name, 0.9)
        if name in EMISSION:
            shader.inputs["Emission Color"].default_value = color
            shader.inputs["Emission Strength"].default_value = EMISSION[name]
        if name in ALPHA:
            shader.inputs["Alpha"].default_value = ALPHA[name]
            mat.surface_render_method = "BLENDED"
        mat.diffuse_color = (*PALETTE[name], ALPHA.get(name, 1))
    return mat


class Mesh:
    """Accumule sommets, faces, matières et poids, puis crée l'objet Blender."""

    def __init__(self):
        self.verts, self.weights, self.faces, self.mats = [], [], [], []

    def vert(self, p, w):
        self.verts.append(tuple(p))
        self.weights.append(w(Vector(p)) if callable(w) else w)
        return len(self.verts) - 1

    def loft(self, rings, mat, axis="z", sides=8, phase=0.5, square=1.0, caps=(True, True)):
        """Tube. Anneau : (position, rayon 1, rayon 2, décalage 1, décalage 2, poids[, matière du tronçon])."""
        previous = None
        for k, ring in enumerate(rings):
            at, r1, r2, d1, d2, w = ring[:6]
            m = ring[6] if len(ring) > 6 else mat
            ids = []
            for i in range(sides):
                a = (i + phase) / sides * math.tau
                c, s = math.cos(a), math.sin(a)
                # « square » < 1 : section plus carrée (torse, mains).
                c, s = math.copysign(abs(c) ** square, c), math.copysign(abs(s) ** square, s)
                p, q = d1 + c * r1, d2 + s * r2
                ids.append(self.vert({"z": (p, q, at), "x": (at, p, q), "y": (p, at, q)}[axis], w))
            if previous:
                for i in range(sides):
                    j = (i + 1) % sides
                    self.add((previous[i], previous[j], ids[j], ids[i]), m)
            if (k == 0 and caps[0]) or (k == len(rings) - 1 and caps[1]):
                self.add(ids, m)
            previous = ids

    def add(self, ids, mat):
        self.faces.append(tuple(ids))
        self.mats.append(mat)

    def poly(self, points, mat, w=None):
        self.add([self.vert(p, w or {}) for p in points], mat)

    def solid(self, points, faces, mat, w=None):
        ids = [self.vert(p, w or {}) for p in points]
        for f in faces:
            self.add([ids[i] for i in f], mat)

    def box(self, a, b, mat, w=None):
        (x0, y0, z0), (x1, y1, z1) = a, b
        self.solid([(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
                   [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], mat, w)

    def plate(self, outline, peak, mat, w=None):
        """Plaque bombée en pointe de diamant (muscle, armure) : contour, sommet vers l'extérieur, dos fermé."""
        n = len(outline)
        self.solid(list(outline) + [peak], [(i, (i + 1) % n, n) for i in range(n)] + [tuple(reversed(range(n)))], mat, w)

    def gem(self, center, rx, ry, rz, mat, w=None, sides=5):
        """Cristal : deux pointes et une ceinture."""
        x, y, z = center
        ring = [(x + math.cos(i / sides * math.tau) * rx, y + math.sin(i / sides * math.tau) * ry, z) for i in range(sides)]
        faces = [(i, (i + 1) % sides, sides) for i in range(sides)] + [((i + 1) % sides, i, sides + 1) for i in range(sides)]
        self.solid(ring + [(x, y, z + rz), (x, y, z - rz)], faces, mat, w)

    def spike(self, base, tip, radius, mat, w=None, sides=4):
        """Pointe (mèche, croc, épine, touffe de poils) de la base vers la pointe."""
        base, tip = Vector(base), Vector(tip)
        d = (tip - base).normalized()
        u = d.cross(Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))).normalized()
        v = d.cross(u)
        ring = [tuple(base + u * math.cos(i / sides * math.tau) * radius + v * math.sin(i / sides * math.tau) * radius) for i in range(sides)]
        self.solid(ring + [tuple(tip)], [(i, (i + 1) % sides, sides) for i in range(sides)] + [tuple(reversed(range(sides)))], mat, w)

    def sheet(self, rows, mat, weights):
        """Nappe souple (cape) : lignes de points de même longueur, un poids par ligne."""
        ids = [[self.vert(p, w) for p in row] for row, w in zip(rows, weights)]
        for a, b in zip(ids, ids[1:]):
            for i in range(len(a) - 1):
                self.add((a[i], a[i + 1], b[i + 1], b[i]), mat)

    def since(self, start, transform):
        for i in range(start, len(self.verts)):
            self.verts[i] = tuple(transform(Vector(self.verts[i])))

    def mirrored(self, build, transform=None):
        """Construit le côté gauche (os « .l ») puis son miroir (os « .r »)."""
        start_v, start_f = len(self.verts), len(self.faces)
        build()
        if transform:
            self.since(start_v, transform)
        end_v, end_f = len(self.verts), len(self.faces)
        pairs = {".l": ".r", ".r": ".l", ".L": ".R", ".R": ".L"}
        swap = lambda b: b[:-2] + pairs.get(b[-2:], b[-2:])
        for i in range(start_v, end_v):
            x, y, z = self.verts[i]
            self.vert((-x, y, z), {swap(b): v for b, v in self.weights[i].items()})
        for i in range(start_f, end_f):
            self.add([v + end_v - start_v for v in reversed(self.faces[i])], self.mats[i])

    def finish(self, name, armature=None, scale=1.0):
        data = bpy.data.meshes.new(name)
        data.from_pydata([tuple(c * scale for c in v) for v in self.verts], [], self.faces)
        names = sorted(set(self.mats))
        for n in names:
            data.materials.append(material(n))
        for polygon, m in zip(data.polygons, self.mats):
            polygon.material_index = names.index(m)
            polygon.use_smooth = False
        obj = bpy.data.objects.new(name, data)
        bpy.context.scene.collection.objects.link(obj)
        for o in bpy.context.selected_objects:
            o.select_set(False)
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.normals_make_consistent(inside=False)
        bpy.ops.object.mode_set(mode="OBJECT")
        obj.select_set(False)
        if armature:
            for i, w in enumerate(self.weights):
                total = sum(w.values()) or 1
                for bone, value in w.items():
                    if value > 0:
                        (obj.vertex_groups.get(bone) or obj.vertex_groups.new(name=bone)).add([i], value / total, "REPLACE")
            obj.parent = armature
            obj.modifiers.new("Armature", "ARMATURE").object = armature
        return obj

    @property
    def triangles(self):
        return sum(len(f) - 2 for f in self.faces)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS


def export(path, objects, animations=False):
    if animations:
        for track in objects[0].animation_data.nla_tracks:
            track.mute = False
    for obj in bpy.data.objects:
        obj.select_set(obj in objects)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True,
                              export_animations=animations, export_animation_mode="NLA_TRACKS")


def render_sheet(armature, folder, shots, center, distance=8):
    """Rendus de contrôle : shots = [(nom, clip | None, fraction, angle, largeur cadrée)]."""
    os.makedirs(folder, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    shading = scene.display.shading
    shading.light, shading.color_type, shading.show_cavity, shading.show_shadows = "STUDIO", "MATERIAL", True, False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = 1.0
    scene.render.resolution_x, scene.render.resolution_y = 400, 480
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = "ORTHO"
    tracks = list(armature.animation_data.nla_tracks) if armature and armature.animation_data else []
    for name, clip, at, angle, size, *height in shots:
        for t in tracks:
            t.mute = t.name != clip
        if armature:
            for bone in armature.pose.bones:
                bone.matrix_basis.identity()
        if clip:
            strip = next(t for t in tracks if t.name == clip).strips[0]
            scene.frame_set(round(strip.frame_end * at))
        a = math.radians(angle)
        target = Vector((0, 0, height[0] if height else center))
        camera.location = target + Vector((math.sin(a), -math.cos(a), 0.22)) * distance
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
        camera.data.ortho_scale = size
        scene.render.filepath = os.path.join(folder, name + ".png")
        bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera)
