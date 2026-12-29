"""Mains et bras vus à la première personne : tableau de quêtes, forge, pansement.

La main droite est articulée (trois os par doigt) et porte ses poses : Repos, Montre, Pince, Poing,
Plat. Les bras sont des pièces à part, orientées par le jeu entre l'épaule, le coude et le poignet.
La main gauche est la même, en miroir (fait par le jeu).

Ici, 1 unité = 1 m. Repère Blender : doigts vers +Z, paume vers +Y, pouce vers −X, poignet à l'origine.
Dans Godot : doigts vers +Y, paume vers −Z.

Usage : blender -b -P generer_mains.py -- [--rendu dossier]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(__file__))
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Quaternion, Vector  # noqa: E402
import atelier  # noqa: E402

atelier.PALETTE.update({
    "ongle": (0.56, 0.36, 0.27), "cicatrice": (0.60, 0.34, 0.28), "bande": (0.50, 0.46, 0.38), "bande_ombre": (0.36, 0.32, 0.26), "bande_sang": (0.23, 0.035, 0.030),
    "manche": (0.24, 0.205, 0.150), "manche_ombre": (0.175, 0.148, 0.108),
})
PALM = Vector((0, 1, 0))

# Doigt : base, direction, longueurs des trois phalanges, rayons (base → bout).
FINGERS = {
    "index": (Vector((-.031, .000, .094)), Vector((-.135, 0, 1)), (.041, .026, .021), (.0105, .0095, .0087, .0072)),
    "majeur": (Vector((-.009, -.002, .099)), Vector((-.030, 0, 1)), (.045, .030, .022), (.0107, .0097, .0089, .0073)),
    "annulaire": (Vector((.013, -.001, .094)), Vector((.075, 0, 1)), (.041, .028, .021), (.0102, .0092, .0084, .0069)),
    "auriculaire": (Vector((.033, .002, .083)), Vector((.200, 0, 1)), (.031, .020, .018), (.0089, .0080, .0073, .0061)),
}
THUMB = (Vector((-.022, .008, .020)), Vector((-.72, .34, .78)), (.040, .034, .027), (.0150, .0118, .0106, .0082))
THUMB_FACE = Vector((.78, .62, -.05))

# Poses : flexion (degrés) de chaque phalange, écart latéral.
POSES = {
    "Repos": {"index": (10, 18, 10, 0), "majeur": (16, 24, 14, 0), "annulaire": (22, 28, 16, 0), "auriculaire": (26, 30, 18, 0), "pouce": (4, 10, 12, 0)},
    "Montre": {"index": (4, 8, 6, 0), "majeur": (38, 52, 30, 0), "annulaire": (50, 60, 34, -3), "auriculaire": (52, 58, 34, -8), "pouce": (50, 30, 30, 8)},
    "Pince": {"index": (62, 48, 14, 0), "majeur": (66, 52, 20, -2), "annulaire": (44, 52, 28, -4), "auriculaire": (40, 52, 30, -9), "pouce": (52, 20, 6, 8)},
    "Poing": {"index": (72, 86, 44, 2), "majeur": (74, 88, 46, 0), "annulaire": (76, 88, 46, -4), "auriculaire": (76, 84, 44, -10), "pouce": (62, 34, 44, 10)},
    # Autour d'un manche de 3,3 cm : angles calculés pour que chaque phalange le touche sans y entrer. « Manche » le tient
    # en travers de la paume ; « Marteau » l'incline de 30°, l'index plus haut, comme on tient un outil qui frappe.
    "Manche": {"index": (84, 38, 70, 2), "majeur": (90, 40, 74, 0), "annulaire": (84, 37, 75, -4), "auriculaire": (65, 29, 59, -10), "pouce": (-5, 55, 40, -36, -42)},
    "Marteau": {"index": (41, 40, 74, 2), "majeur": (70, 47, 72, 0), "annulaire": (81, 30, 75, -4), "auriculaire": (84, 4, 68, -10), "pouce": (31, 1, 27, -21, -40)},
    "Plat": {"index": (2, 5, 3, 0), "majeur": (3, 6, 4, 0), "annulaire": (4, 7, 5, 0), "auriculaire": (6, 9, 6, 0), "pouce": (-6, 4, 6, 0)},
    # Tenir une feuille par le côté : quatre doigts à plat derrière, le pouce passe devant (dernier nombre : il pivote
    # sur lui-même). La feuille est le plan y = 0,0205 ; angles calculés pour que rien ne la traverse.
    "Feuille": {"index": (3.9, 6.4, 4.1, 0), "majeur": (4.8, 6.2, 1.9, 0), "annulaire": (4.0, 7.8, 3.1, 0), "auriculaire": (4.8, 6.7, 5.1, 0), "pouce": (-40.2, 22.2, 24.8, 38.7, -119.5)},
}


# ─────────────────────────────── Formes ───────────────────────────────

def tube(bm, points, radii, sides=10, flat=1.0, face=PALM):
    """Tube fermé le long d'une ligne ; flat < 1 l'aplatit dans la direction « face »."""
    points = [Vector(p) for p in points]
    rings = []
    for k, (p, r) in enumerate(zip(points, radii)):
        d = (points[min(k + 1, len(points) - 1)] - points[max(k - 1, 0)]).normalized()
        u = d.cross(face).normalized()
        v = u.cross(d).normalized()
        rings.append([bm.verts.new(p + u * math.cos(a) * r + v * math.sin(a) * r * flat) for a in ((i + .5) / sides * math.tau for i in range(sides))])
    for a, b in zip(rings, rings[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def ball(bm, center, radii, turn=None):
    m = Matrix.Translation(center) @ (turn or Matrix()) @ Matrix.Diagonal((*radii, 1))
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0, matrix=m)


def joints(name):
    base, way, lengths, radii = THUMB if name == "pouce" else FINGERS[name]
    way = way.normalized()
    points = [base]
    for k in lengths:
        points.append(points[-1] + way * k)
    return points, radii


def build_skin():
    """Volumes simples fondus en une seule peau, puis lissés et allégés : pas de couture aux jointures."""
    bm = bmesh.new()
    for name in (*FINGERS, "pouce"):
        points, r = joints(name)
        # Articulations un peu plus fortes que les phalanges : c'est ce qui fait une main, pas un râteau.
        path, sizes = [], []
        for k in range(3):
            a, b = points[k], points[k + 1]
            path += [a, a.lerp(b, .5)]
            sizes += [r[k] * 1.07, r[k] * .93]
        path += [points[3] - (points[3] - points[2]) * .18, points[3]]
        sizes += [r[3] * 1.02, r[3] * .55]
        tube(bm, path, sizes, sides=10, flat=.94, face=THUMB_FACE if name == "pouce" else PALM)
    # Paume : du poignet aux têtes des métacarpiens, une base par doigt.
    for name, (base, _, _, radii) in FINGERS.items():
        root = Vector((base.x * .42, .002, .006))
        tube(bm, [root, root.lerp(base, .55) + Vector((0, .000, 0)), base + Vector((0, .001, .002))], [.0165, .0150, .0118], sides=10)
        ball(bm, base + Vector((0, -.0035, 0)), (.0108, .0098, .0112))
    ball(bm, Vector((-.003, .003, .052)), (.037, .0135, .044))
    # Base du pouce et tranche de la main.
    points, _ = joints("pouce")
    way = (points[1] - points[0]).to_track_quat("Z", "Y").to_matrix().to_4x4()
    ball(bm, points[0].lerp(points[1], .42) + Vector((.004, .002, .002)), (.0165, .0150, .030), way)
    ball(bm, Vector((.028, .007, .036)), (.0135, .0130, .032))
    tube(bm, [(0, 0, .024), (0, 0, .0), (0, 0, -.030)], [.0265, .0245, .0255], sides=12, flat=.72)
    mesh = bpy.data.meshes.new("main")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("main", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    for kind, values in (("REMESH", {"mode": "VOXEL", "voxel_size": .0019}), ("SMOOTH", {"factor": .5, "iterations": 7}), ("DECIMATE", {"ratio": .034})):
        mod = obj.modifiers.new(kind, kind)
        for key, value in values.items():
            setattr(mod, key, value)
        bpy.ops.object.modifier_apply(modifier=mod.name)
    mesh = obj.data
    mesh.materials.append(atelier.material("peau"))
    for poly in mesh.polygons:
        poly.use_smooth = False
        poly.material_index = 0
    return obj


def separate(name, build):
    """Pièce à part (ongles, cicatrices, bandage) : le jeu peut la cacher."""
    m = atelier.Mesh()
    build(m)
    return m.finish(name)


def nails(m):
    for name in (*FINGERS, "pouce"):
        points, r = joints(name)
        way = (points[3] - points[2]).normalized()
        out = -(THUMB_FACE if name == "pouce" else PALM)
        out = (out - way * out.dot(way)).normalized()
        side = way.cross(out)
        w = r[3] * .78
        tip = points[3] - way * r[3] * .10
        at = lambda s, l, h: tip + side * w * s + way * l + out * (r[3] * h)
        l = r[3] * 1.55
        m.solid([at(-.8, -l, .80), at(.8, -l, .80), at(1, -l * .3, .72), at(.62, r[3] * .12, .50), at(-.62, r[3] * .12, .50), at(-1, -l * .3, .72), at(0, -l * .5, 1.02), at(0, r[3] * .10, .72)],
                [(0, 1, 6), (1, 2, 6), (2, 3, 7, 6), (7, 4, 5, 6), (5, 0, 6)], "ongle")


def surface(skin, p, out):
    """Point de la peau sous p, vu de l'extérieur."""
    hit, at, normal, _ = skin.ray_cast(p + out * .06, -out)
    return (at, normal) if hit else (p, out)


def strip(m, skin, line, width, mat, out=Vector((0, -1, 0)), lift=.0006):
    """Bande mince posée sur la peau (cicatrice)."""
    line = [Vector(p) for p in line]
    left, right = [], []
    for k, p in enumerate(line):
        d = (line[min(k + 1, len(line) - 1)] - line[max(k - 1, 0)]).normalized()
        side = d.cross(out).normalized()
        w = width * math.sin((k + .35) / (len(line) - .3) * math.pi) + .0003
        for points, s in ((left, -1), (right, 1)):
            at, normal = surface(skin, p + side * w * s, out)
            points.append(at + normal * lift)
    ids = [[m.vert(p, {}) for p in points] for points in (left, right)]
    for k in range(len(line) - 1):
        m.add((ids[0][k], ids[1][k], ids[1][k + 1], ids[0][k + 1]), mat)


def wrap(m, skin, turns, mat_of, thickness=.0042):
    """Tours de bande autour de la main : chaque tour épouse la peau, légèrement décalé du précédent."""
    n = 18
    for t, (center, tilt, width) in enumerate(turns):
        axis = Vector((math.sin(tilt), 0, math.cos(tilt)))
        rings = []
        for edge in (-.5, .5):
            ring = []
            for i in range(n):
                a = i / n * math.tau
                u = axis.cross(Vector((0, 1, 0))).normalized()
                way = u * math.cos(a) + axis.cross(u) * math.sin(a)
                base = Vector(center) + axis * width * edge
                hit, at, _, _ = skin.ray_cast(base + way * .09, -way)
                r = (at - base).length if hit and (at - base).length < .06 else .03
                ring.append(m.vert(base + way * (r + thickness * (1 + .5 * (t % 2))), {}))
            rings.append(ring)
        for i in range(n):
            j = (i + 1) % n
            m.add((rings[0][i], rings[0][j], rings[1][j], rings[1][i]), mat_of(t, i))


# ─────────────────────────────── Os et poses ───────────────────────────────

def build_rig():
    data = bpy.data.armatures.new("main_os")
    rig = bpy.data.objects.new("main_os", data)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    hand = data.edit_bones.new("main")
    hand.head, hand.tail = (0, 0, 0), (0, 0, .09)
    hand.align_roll(PALM)
    segments = {"main": (Vector((0, 0, -.03)), Vector((0, 0, .085)), .030)}
    for name in (*FINGERS, "pouce"):
        points, r = joints(name)
        parent = hand
        for k in range(3):
            bone = data.edit_bones.new(f"{name}_{k + 1}")
            bone.head, bone.tail = points[k], points[k + 1]
            bone.align_roll(THUMB_FACE if name == "pouce" else PALM)
            bone.parent = parent
            parent = bone
            segments[bone.name] = (points[k], points[k + 1], r[k])
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig, segments


def bind(obj, rig, segments):
    """Poids doux : l'os le plus proche, fondu avec son voisin près de l'articulation."""
    def gap(p, a, b):
        d = b - a
        t = max(0.0, min(1.0, (p - a).dot(d) / d.length_squared))
        return (p - (a + d * t)).length
    groups = {name: obj.vertex_groups.new(name=name) for name in segments}
    for v in obj.data.vertices:
        near = {name: gap(v.co, a, b) / r for name, (a, b, r) in segments.items()}
        # Au-dessus des articulations, un doigt ne suit que ses propres os.
        best = min(near, key=near.get)
        family = best.split("_")[0]
        kin = {n: g for n, g in near.items() if n.split("_")[0] in (family, "main") or v.co.z < .088}
        weights = {n: math.exp(-5.5 * (g - near[best])) for n, g in kin.items()}
        total = sum(weights.values())
        for n, w in weights.items():
            if w / total > .03:
                groups[n].add([v.index], w / total, "REPLACE")
    mod = obj.modifiers.new("os", "ARMATURE")
    mod.object = rig
    obj.parent = rig


def add_poses(rig):
    data = rig.animation_data_create()
    for pose, fingers in POSES.items():
        action = bpy.data.actions.new(pose)
        action.use_fake_user = True
        data.action = action
        for name, (a, b, c, spread, *twist) in fingers.items():
            for k, bend in enumerate((a, b, c)):
                bone = rig.pose.bones[f"{name}_{k + 1}"]
                bone.rotation_mode = "QUATERNION"
                turn = Quaternion((1, 0, 0), math.radians(bend))
                if k == 0:
                    turn = Quaternion((0, 0, 1), math.radians(spread)) @ Quaternion((0, 1, 0), math.radians(twist[0] if twist else 0)) @ turn
                bone.rotation_quaternion = turn
                for frame in (0, 10):
                    bone.keyframe_insert("rotation_quaternion", frame=frame)
        data.action = None
        track = data.nla_tracks.new()
        track.name = pose
        track.strips.new(pose, 0, action).action_slot = action.slots[0]
        track.mute = False
    for bone in rig.pose.bones:
        bone.rotation_quaternion = (1, 0, 0, 0)


# ─────────────────────────────── Bras ───────────────────────────────

FORE, UPPER = .27, .32


def cloth(m, length, radii, seed, mats=("manche", "manche_ombre"), top=0.0, folds=.10):
    """Manche : anneaux irréguliers, les creux des plis dans une teinte plus sombre. Descend vers −Z."""
    rng = random.Random(seed)
    n = 11
    count = max(5, int(length / .024))
    rings = []
    for k in range(count + 1):
        t = k / count
        x = t * (len(radii) - 1)
        i = min(int(x), len(radii) - 2)
        r = radii[i] + (radii[i + 1] - radii[i]) * (x - i)
        # Des plis inégaux, plus serrés près du coude : un tissu froissé, pas un ressort.
        bulge = 1 + folds * .55 * (1 if k % 2 else -.6) * rng.uniform(.1, 1.3) + folds * .5 * math.sin(k * 1.1 + seed)
        slope = rng.uniform(-.016, .016)
        rings.append([m.vert((math.cos(a) * r * bulge * (1 + rng.uniform(-.05, .05)), math.sin(a) * r * bulge * .92 * (1 + rng.uniform(-.05, .05)), top - t * length + slope * math.cos(a)), {})
                      for a in ((j + (.5 if k % 2 else 0)) / n * math.tau for j in range(n))])
    for k, (a, b) in enumerate(zip(rings, rings[1:])):
        for j in range(n):
            q = (j + 1) % n
            # Décalés d'un demi-pas un anneau sur deux : les facettes font des losanges, comme un tissu froissé.
            shade = mats[1 if rng.random() < .28 else 0]
            if k % 2:
                m.add((a[j], b[j], b[q]), shade)
                m.add((a[j], b[q], a[q]), mats[0])
            else:
                m.add((a[j], b[j], a[q]), mats[0])
                m.add((a[q], b[j], b[q]), shade)
    m.add(tuple(rings[0]), mats[1])
    m.add(tuple(reversed(rings[-1])), mats[1])


def band(m, z0, z1, r0, r1, mat, sides=11, flat=.86):
    rings = [[m.vert((math.cos(a) * r, math.sin(a) * r * flat, z), {}) for a in (j / sides * math.tau for j in range(sides))] for r, z in ((r0, z0), (r1, z1))]
    for j in range(sides):
        q = (j + 1) % sides
        m.add((rings[0][j], rings[1][j], rings[1][q], rings[0][q]), mat)
    m.add(tuple(rings[0]), mat)
    m.add(tuple(reversed(rings[1])), mat)


def bare(m, z0, z1, r0, r1):
    band(m, z0, (z0 + z1) / 2, r0, (r0 + r1) / 2 * 1.04, "peau")
    band(m, (z0 + z1) / 2, z1, (r0 + r1) / 2 * 1.04, r1, "peau")


def fore_leather():
    """Avant-bras du héros : brassard de cuir lacé sur chemise froncée."""
    m = atelier.Mesh()
    bare(m, .012, -.045, .0250, .0262)
    band(m, -.028, -.040, .0318, .0322, "cuir_sombre")
    band(m, -.038, -.105, .0305, .0350, "cuir")
    band(m, -.105, -.172, .0350, .0400, "cuir")
    band(m, -.170, -.184, .0416, .0424, "cuir_sombre")
    for z, r in ((-.066, .0338), (-.138, .0386)):
        band(m, z, z - .011, r, r + .0006, "cuir_sombre")
        m.box((-.008, -r * .86 - .0052, z - .0135), (.008, -r * .86 + .001, z + .0025), "acier_sombre")
        m.box((-.0045, -r * .86 - .0062, z - .0095), (.0045, -r * .86, z - .0015), "cuir_sombre")
    # Laçage, côté visible.
    for k in range(5):
        z, r = -.050 - k * .027, .0315 + k * .0018
        m.box((.012, -r * .80 - .0030, z - .002), (.026, -r * .62, z + .0005), "cuir_clair")
    cloth(m, FORE - .165, (.0455, .0520, .0560), 3, top=-.172)
    return m.finish("avant_bras_cuir")


def fore_rolled():
    """Manche retroussée, avant-bras nu : quelqu'un qui travaille de ses mains."""
    m = atelier.Mesh()
    bare(m, .012, -.075, .0245, .0300)
    bare(m, -.075, -.165, .0300, .0385)
    band(m, -.018, -.028, .0272, .0276, "cuir_sombre")
    for k in range(3):
        band(m, -.150 - k * .014, -.168 - k * .014, .0480 + k * .002, .0500 + k * .002, "manche" if k % 2 == 0 else "manche_ombre")
    cloth(m, FORE - .185, (.0500, .0560, .0580), 7, top=-.185)
    return m.finish("avant_bras_nu")


def fore_plate():
    """Canon de fer cabossé, sangles, gambison dessous."""
    m = atelier.Mesh()
    bare(m, .012, -.040, .0250, .0262)
    band(m, -.018, -.032, .0310, .0340, "acier_sombre")
    band(m, -.030, -.110, .0335, .0385, "acier")
    band(m, -.108, -.122, .0410, .0415, "acier_sombre")
    band(m, -.120, -.188, .0395, .0455, "acier")
    band(m, -.186, -.200, .0480, .0486, "acier_sombre")
    for z, r in ((-.062, .0360), (-.150, .0430)):
        band(m, z, z - .010, r + .001, r + .0015, "cuir_sombre")
    cloth(m, FORE - .19, (.0470, .0560, .0590), 11, top=-.195)
    return m.finish("avant_bras_fer")


def upper():
    """Du coude à l'épaule : une manche ample."""
    m = atelier.Mesh()
    cloth(m, UPPER + .05, (.0540, .0600, .0640, .0700, .0780), 5, top=.035, folds=.12)
    return m.finish("bras")


# ─────────────────────────────── Fichiers ───────────────────────────────

def build_hand():
    atelier.reset()
    skin = build_skin()
    tris = sum(len(p.vertices) - 2 for p in skin.data.polygons)
    rig, segments = build_rig()
    rng = random.Random(2)
    parts = [
        separate("ongles", nails),
        separate("cicatrice_1", lambda m: strip(m, skin, [(-.030, -.02, .038), (-.018, -.02, .050), (-.004, -.02, .058), (.010, -.02, .070)], .0016, "cicatrice")),
        separate("cicatrice_2", lambda m: strip(m, skin, [(.028, -.02, .034), (.024, -.02, .046), (.026, -.02, .058)], .0013, "cicatrice")),
        separate("cicatrice_3", lambda m: (strip(m, skin, [(-.016, -.02, .076), (-.006, -.02, .070), (.004, -.02, .066)], .0012, "cicatrice"), strip(m, skin, [(-.010, -.02, .082), (-.002, -.02, .064)], .0009, "cicatrice"))),
        separate("bandage", lambda m: wrap(m, skin, [((0, .002, .000), .05, .017), ((.001, .002, .012), .16, .017), ((.002, .002, .026), .30, .018), ((0, .002, .042), -.20, .018), ((-.002, .002, .057), .12, .018), ((0, .002, .070), -.05, .015)],
                                               lambda t, i: "bande_sang" if t in (3, 4) and i in (12, 13, 14) else "bande" if (t + i // 5) % 3 else "bande_ombre")),
    ]
    for obj in [skin, *parts]:
        bind(obj, rig, segments)
    add_poses(rig)
    return rig, [skin, *parts], tris


def export(path, objects, animations=False):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
        if obj.type == "MESH" and not obj.data.color_attributes:
            atelier.polish(obj.data, angle=18, reach=.022, floor=.5)  # creux des doigts et des plis un peu plus sombres
    bpy.context.view_layer.objects.active = objects[0]
    options = {"export_animation_mode": "NLA_TRACKS", "export_force_sampling": True} if animations else {}
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True, export_animations=animations, export_vertex_color="ACTIVE", export_active_vertex_color_when_no_material=True, **options)
    print(f"MAINS : {os.path.basename(path)}")


def render(rig, folder):
    """Planche de contrôle : chaque pose, de dos et de trois quarts."""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = scene.render.resolution_y = 420
    scene.world = bpy.data.worlds.new("w")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (.30, .30, .34, 1)
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type, cam.data.ortho_scale = "ORTHO", .27
    sun = bpy.data.objects.new("s", bpy.data.lights.new("s", "SUN"))
    sun.data.energy = 3.5
    sun.rotation_euler = (.8, -.5, 0)
    scene.collection.objects.link(sun)
    tracks = list(rig.animation_data.nla_tracks)
    for pose in tracks:
        for t in tracks:
            t.mute = t is not pose
        scene.frame_set(5)
        for view, angle in (("dos", 0), ("cote", -65)):
            a = math.radians(angle)
            way = Vector((math.sin(a), -math.cos(a), .15)).normalized()
            cam.location = Vector((0, 0, .075)) + way * 1.0
            cam.rotation_euler = (-way).to_track_quat("-Z", "Y").to_euler()
            scene.render.filepath = os.path.join(folder, f"main_{pose.name}_{view}.png")
            bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    folder = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated", "hands")
    for build in (fore_leather, fore_rolled, fore_plate, upper):
        atelier.reset()
        obj = build()
        export(os.path.join(folder, obj.name + ".glb"), [obj])
    rig, parts, tris = build_hand()
    print(f"MAINS : {tris} triangles de peau")
    export(os.path.join(folder, "main.glb"), [rig, *parts], animations=True)
    if "--rendu" in argv:
        render(rig, argv[argv.index("--rendu") + 1])


if __name__ == "__main__":
    main()
