"""Bêtes sans squelette tout prêt : araignée, fourmis, serpent, scolopendre et naga.

Chacune a son armature et ses clips (Idle, Walk, Attack, Hit, Death et ses gestes à elle), décrits par des rotations
dans le repère de la bête, en degrés : aucune animation extérieure ici.
"""
import math
import random

import bpy
from mathutils import Matrix, Vector

from atelier import Mesh, monotone, reset
from corps import CHEST, HEAD, HIPS, arm, blend, head, place_head, torso

X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
wave = lambda t, shift=0.0: math.sin((t + shift) * math.tau)


def bump(t, a, b, c):
    """Monte de a à b, redescend de b à c."""
    return max(0, min((t - a) / (b - a), (c - t) / (c - b), 1)) if a < t < c else 0


def ease(t, a, b):
    k = min(1, max(0, (t - a) / (b - a)))
    return k * k * (3 - 2 * k)


class Rig:
    """Armature maison et ses clips."""

    def __init__(self, name, bones):
        """bones = [(nom, tête, queue, parent)]"""
        reset()
        data = bpy.data.armatures.new(name)
        self.armature = bpy.data.objects.new(name, data)
        bpy.context.scene.collection.objects.link(self.armature)
        bpy.context.view_layer.objects.active = self.armature
        bpy.ops.object.mode_set(mode="EDIT")
        for bone, start, end, parent in bones:
            b = data.edit_bones.new(bone)
            b.head, b.tail = start, end
            b.parent = data.edit_bones[parent] if parent else None
        bpy.ops.object.mode_set(mode="OBJECT")
        self.armature.animation_data_create()
        for b in self.armature.pose.bones:
            b.rotation_mode = "QUATERNION"

    def clip(self, name, length, pose, step=2):
        """pose(t) → {os: [(axe, degrés), …] ou ([(axe, degrés), …], déplacement)}, t de 0 à 1."""
        action = bpy.data.actions.new(name)
        self.armature.animation_data.action = action
        for f in range(0, length + 1, step):
            for bone, value in pose(f / length).items():
                turns, move = value if isinstance(value, tuple) else (value, None)
                rest = self.armature.data.bones[bone].matrix_local.to_3x3()
                total = Matrix.Identity(3)
                for axis, degrees in turns:
                    total = total @ Matrix.Rotation(math.radians(degrees), 3, Vector(axis))
                p = self.armature.pose.bones[bone]
                p.rotation_quaternion = (rest.inverted() @ total @ rest).to_quaternion()
                p.keyframe_insert("rotation_quaternion", frame=f)
                if move is not None:
                    p.location = rest.inverted() @ Vector(move)
                    p.keyframe_insert("location", frame=f)
        self.armature.animation_data.action = None
        track = self.armature.animation_data.nla_tracks.new()
        track.name = name
        track.strips.new(name, 0, action).action_slot = action.slots[0]
        track.mute = True


# ------------------------------------------------------------------ araignée et fourmis

SPIDER_LEGS = [(-.62, 52), (-.24, 18), (.12, -16), (.44, -50)]  # attache (y), angle vers l'avant (degrés)
ANT_LEGS = [(-.42, 46), (-.06, -4), (.26, -46)]


def leg_points(y, angle):
    c, s = math.cos(math.radians(angle)), -math.sin(math.radians(angle))
    hip = Vector((.26, y * .62 - .12, .62))
    return hip, hip + Vector((c * .74, s * .74, .62)), hip + Vector((c * 1.62, s * 1.62, -.62))


def insect_rig(name, legs):
    bones = [("root", (0, 0, 0), (0, 0, .2), None), ("body", (0, 0, .62), (0, -.5, .62), "root"), ("abdomen", (0, .20, .68), (0, .9, .85), "body"),
             ("skull", (0, -.50, .66), (0, -.90, .66), "body"), ("fangs", (0, -.62, .55), (0, -.80, .40), "skull")]
    for i, (y, angle) in enumerate(legs):
        for side, k in ((".L", 1), (".R", -1)):
            hip, knee, foot = [Vector((p.x * k, p.y, p.z)) for p in leg_points(y, angle)]
            bones += [(f"thigh{i}{side}", hip, knee, "body"), (f"shin{i}{side}", knee, foot, f"thigh{i}{side}")]
    rig = Rig(name, bones)
    phase = lambda i, side: .5 if (i + (side == ".R")) % 2 else 0

    def pose(legs_of, body):
        def at(t):
            out = {}
            for i, (_, angle) in enumerate(legs):
                for side, k in ((".L", 1), (".R", -1)):
                    swing, lift, bend = legs_of(t, i, side)  # vers l'avant ; cuisse levée ; tibia replié
                    a = math.radians(angle)
                    across = (math.sin(a), math.cos(a) * k, 0)
                    out[f"thigh{i}{side}"], out[f"shin{i}{side}"] = [(Z, -swing * k), (across, -lift)], [(across, bend)]
            move, pitch, roll, belly, fangs = body(t)
            out.update(body=([(X, pitch), (Y, roll)], move), abdomen=[(X, belly)], skull=[(X, fangs * .25)], fangs=[(X, fangs)])
            return out
        return at
    rig.clip("Idle", 60, pose(lambda t, i, s: (wave(t, i * .2) * 1.5, wave(t, phase(i, s)) * 1.5 + (10 * max(0, wave(t * 2)) if i == 0 and s == ".L" else 0), 0),
                              lambda t: ((0, 0, wave(t) * .02), wave(t) * 1.5, 0, wave(t, .2) * 4, wave(t * 3) * 6)), 6)
    rig.clip("Walk", 20, pose(lambda t, i, s: (wave(t, phase(i, s)) * 17, max(0, wave(t, phase(i, s) + .25)) * 17, max(0, wave(t, phase(i, s) + .25)) * 8),
                              lambda t: ((0, 0, abs(wave(t)) * .03), wave(t * 2) * 1.5, wave(t) * 2, wave(t) * 4, 0)))
    # Attaque : elle se cabre, pattes avant levées, puis plonge crochets en avant.
    rig.clip("Attack", 24, pose(lambda t, i, s: ((22 if i < 2 else -4) * bump(t, 0, .35, .6), (48 if i == 0 else 26 if i == 1 else -4) * bump(t, 0, .35, .6) - (10 if i < 2 else 0) * bump(t, .45, .6, 1), 12 * bump(t, 0, .35, .6)),
                                lambda t: ((0, .12 * bump(t, 0, .35, .55) - .55 * bump(t, .38, .50, 1), .14 * bump(t, 0, .35, .6)), -20 * bump(t, 0, .35, .50) + 12 * bump(t, .40, .52, 1), 0, 14 * bump(t, 0, .4, 1), -45 * bump(t, .1, .45, .8))))
    # Jet : le corps se lève haut sur ses pattes, l'abdomen passe dessous et tire vers l'avant.
    rig.clip("Spit", 28, pose(lambda t, i, s: (-6 * bump(t, 0, .4, 1), -16 * bump(t, 0, .40, .8) + 6 * bump(t, .42, .5, .7), -14 * bump(t, 0, .40, .8)),
                              lambda t: ((0, .16 * bump(t, 0, .4, .52) - .14 * bump(t, .42, .5, .9), .26 * bump(t, 0, .40, .9)), 16 * bump(t, 0, .4, .9), 0, -62 * bump(t, .05, .42, .9) - 16 * bump(t, .42, .5, .64), -20 * bump(t, .3, .5, .8))))
    # Cri : dressé, les quatre pattes avant battent l'air.
    rig.clip("Shriek", 36, pose(lambda t, i, s: (((26 if i < 2 else -6) + (12 * wave(t * 5, phase(i, s)) if i < 2 else 0)) * bump(t, 0, .35, 1), ((60 if i == 0 else 42) + 10 * wave(t * 5, phase(i, s)) if i < 2 else -10) * bump(t, 0, .35, 1), 14 * bump(t, 0, .35, 1)),
                                lambda t: ((0, .10 * bump(t, 0, .35, 1), .22 * bump(t, 0, .35, 1)), -34 * bump(t, 0, .35, 1), 3 * wave(t * 6) * bump(t, .2, .5, .9), 22 * bump(t, 0, .35, 1), -50 * bump(t, .1, .4, .95) + 10 * wave(t * 8) * bump(t, .2, .5, .9))))
    rig.clip("Hit", 14, pose(lambda t, i, s: (-8 * bump(t, 0, .3, 1), (12 if s == ".L" else -4) * bump(t, 0, .3, 1), 8 * bump(t, 0, .3, 1)),
                             lambda t: ((0, .22 * bump(t, 0, .3, 1), -.06 * bump(t, 0, .3, 1)), -8 * bump(t, 0, .3, 1), 7 * bump(t, 0, .3, 1), 0, -20 * bump(t, 0, .3, 1))))
    fall = lambda t: min(1, t / .55) ** 2
    # Mort : elle bascule sur le dos et ses pattes se referment.
    rig.clip("Death", 34, pose(lambda t, i, s: (0, -6 * fall(t) - 58 * max(0, t - .4) / .6, 34 * max(0, t - .35) / .65),
                               lambda t: ((0, 0, .45 * math.sin(min(1, t / .55) * math.pi) + .10 * fall(t)), 0, 180 * fall(t), -10 * fall(t), -30 * fall(t))))
    return rig.armature


def spider_rig():
    return insect_rig("Tisseuse", SPIDER_LEGS)


def ant_rig():
    return insect_rig("Fourmi", ANT_LEGS)


def insect_legs(m, legs, shell, joint, r=.085, spines=True, hair=False):
    """Pattes articulées : hanche, cuisse renflée, genou, tibia épineux, tarse fourchu."""
    for i, (y, angle) in enumerate(legs):
        hip, knee, foot = leg_points(y, angle)

        def one(i=i, h=hip, k=knee, f=foot):
            up, low = {f"thigh{i}.L": 1}, {f"shin{i}.L": 1}
            m.ball(h, (r * 1.25,) * 3, joint, up, 12, 7)
            m.strand([h.lerp(k, t) for t in (0, .15, .35, .6, .85, 1)], r, r, shell, up, None, 10, None, lambda t: .62 + .52 * math.sin(min(1, t * 1.15) * math.pi))
            m.ball(k, (r * .82,) * 3, joint, up, 10, 6)
            m.strand([k.lerp(f, t) for t in (0, .12, .3, .55, .8, 1)], r * .80, r * .80, shell, low, None, 9, None, lambda t: .75 + .45 * math.sin(min(1, t * 1.8) * math.pi) - .55 * t)
            out = Vector((f.x - h.x, f.y - h.y, 0)).normalized()
            for side in (-1, 1):
                m.strand([f + Vector((0, 0, .06)), f + out * .06 + Vector((-out.y, out.x, 0)) * side * .035 + Vector((0, 0, .02)), f + out * .11 + Vector((-out.y, out.x, 0)) * side * .055 - Vector((0, 0, 0))], .020, .018, joint, low, None, 6)
            if spines:
                for q in range(5):
                    p = k.lerp(f, .14 + q * .14)
                    m.spike(p, p + out * (.10 - q * .010) + Vector((0, 0, .055)), .018, joint, low)
                    if q < 4:
                        p = h.lerp(k, .30 + q * .16)
                        m.spike(p, p + Vector((-out.x * .3, -out.y * .3, .8)) * .10, .016, joint, up)
            if hair:
                for q in range(14):
                    a, t = q * 2.4, .10 + q * .06
                    p, along = k.lerp(f, t), (f - k).normalized()
                    side = along.cross(Vector((math.cos(a), math.sin(a), .3))).normalized()
                    m.strand([p, p + side * .05 + along * .03, p + side * .075 + along * .09], .012, .008, joint, low, None, 4)
        m.mirrored(one)


def spider(woods=False):
    """Tisseuse géante : abdomen marbré au sablier lumineux, huit yeux, crochets en faucille.
    woods : l'araignée des bois, plus sombre et bien plus velue, sans sablier."""
    m, dark, light, glow, rng = Mesh(2), "araignee", "araignee_claire", "mana_violet", random.Random(2)
    body, belly, face, fangs = {"body": 1}, {"abdomen": 1}, {"skull": 1}, {"fangs": 1}
    m.loft([(.30, .10, .09, 0, .66, body), (.14, .25, .18, 0, .67, body), (-.12, .33, .23, 0, .68, body), (-.36, .28, .20, 0, .67, body), (-.52, .20, .16, 0, .66, body)], dark, axis="y", sides=11)
    m.loft([(-.44, .19, .15, 0, .67, face), (-.60, .21, .17, 0, .68, face), (-.74, .16, .13, 0, .66, face), (-.80, .08, .07, 0, .65, face)], dark, axis="y", sides=10)
    m.loft([(.22, .08, .08, 0, .70, body), (.34, .26, .24, 0, .77, belly), (.56, .44, .40, 0, .88, belly), (.84, .52, .47, 0, .95, belly), (1.12, .45, .41, 0, .94, belly), (1.36, .26, .24, 0, .88, belly), (1.50, .07, .07, 0, .83, belly)], dark, axis="y", sides=13)
    for k in range(5):  # stries de la carapace, en éventail
        for x in (-1, 1):
            m.strand([(x * .03, -.10, .915), (x * (.10 + k * .03), -.06 - .10 * (k - 2), .885), (x * (.20 + k * .012), -.06 - .13 * (k - 2), .815)], .018, .010, light, body, None, 5)
    # Sablier et chevrons lumineux sur le dos.
    top = lambda y: monotone([.34, .56, .84, 1.12, 1.36], [1.00, 1.27, 1.415, 1.345, 1.115], y)
    marks = ((.52, .12, light), (.70, .18, light), (.90, .10, glow), (1.08, .16, light), (1.24, .10, light)) if woods else ((.52, .10, light), (.66, .17, glow), (.82, .06, glow), (.98, .17, glow), (1.14, .12, light), (1.27, .08, light))
    for y, w, mat in marks:
        for x in (-1, 1):
            m.strand([(0, y - .035, top(y - .035) + .004), (x * w * .5, y, top(y) - w * w * .28 + .004), (x * w, y + .05, top(y + .05) - w * w * 1.05 + .004)], .034, .016, mat, belly, None, 6, None, lambda t: 1.1 - .75 * t)
    thick = 2.1 if woods else 1
    for i in range(150 if woods else 110):  # poils drus
        a, y = i * 2.399, .42 + (i % 22) * .043
        rx, rz = (monotone([.34, .56, .84, 1.12, 1.36], v, y) for v in ([.26, .44, .52, .45, .26], [.24, .40, .47, .41, .24]))
        cz = monotone([.34, .56, .84, 1.12, 1.36], [.77, .88, .95, .94, .88], y)
        out = Vector((math.cos(a), 0, math.sin(a)))
        if out.z > .82:
            continue
        b = Vector((out.x * rx * .97, y, cz + out.z * rz * .97))
        m.strand([b, b + out * .05 * thick ** .5 + Vector((0, .04, 0)), b + out * .085 * thick ** .5 + Vector((0, .12 * thick ** .5, 0))], .016 * thick, .010 * thick, light if rng.random() < .4 else dark, belly, None, 4)
    for x, z, r in ((.048, .760, .046), (.125, .755, .034), (.060, .680, .026), (.150, .695, .022)):
        for side in (-1, 1):
            y = -.775 + abs(x) * .75 + (.02 if z > .73 else -.015)
            m.ball((side * x, y, z), (r * 1.12,) * 3, "nuit", face, 10, 7)
            m.ball((side * x, y - r * .32, z + r * .06), (r * .85,) * 3, glow, face, 10, 7)
    for side in (-1, 1):
        m.loft([(.42, .040, .042, side * .072, -.800, fangs), (.50, .064, .066, side * .076, -.770, fangs), (.60, .074, .074, side * .072, -.700, fangs), (.67, .060, .060, side * .066, -.650, fangs)], light, sides=8)
        m.strand([(side * .074, -.800, .44), (side * .080, -.850, .35), (side * .050, -.840, .24), (side * .030, -.800, .19)], .030, .030, "croc", fangs, None, 8, None, lambda t: 1.1 - 1.0 * t)
        m.strand([(side * .15, -.66, .60), (side * .25, -.84, .66), (side * .24, -1.02, .50), (side * .20, -1.08, .40)], .034, .034, light, face, None, 7, None, lambda t: 1 - .5 * t)
    insect_legs(m, SPIDER_LEGS, dark, light, .085, True, True)
    return m


def ant(queen):
    """Fourmi soldat : tête énorme, mandibules en cisaille. La reine : couronne, ailes, abdomen gonflé d'œufs."""
    shell, light, joint, glow = ("chitine_noire", "chitine_dorees", "chitine_dorees", "braise") if queen else ("chitine", "chitine_claire", "chitine_noire", "lave_claire")
    m = Mesh(2)
    body, belly, face, jaw = {"body": 1}, {"abdomen": 1}, {"skull": 1}, {"fangs": 1}
    # Thorax en trois plaques, pétiole étroit.
    for y0, y1, rx, rz, z in ((-.10, -.52, .22, .20, .72), (.18, -.18, .245, .22, .74), (.42, .10, .20, .18, .70)):
        mid = (y0 + y1) / 2
        m.loft([(y0, rx * .55, rz * .6, 0, z - .01, body), (y0 - .06, rx * .88, rz * .9, 0, z, body), (mid, rx, rz, 0, z + .01, body), (y1 + .07, rx * .85, rz * .85, 0, z, body), (y1, rx * .5, rz * .5, 0, z - .01, body)], shell, axis="y", sides=11)
        m.strand([(-rx * .80, mid, z + rz * .62), (0, mid - .02, z + rz * 1.03), (rx * .80, mid, z + rz * .62)], .030, .014, light, body, None, 6, None, lambda t: .6 + .6 * math.sin(t * math.pi))
    m.ball((0, .46, .70), (.085, .10, .11), joint, body, 10, 7)
    # Abdomen annelé.
    big = 1.75 if queen else 1.0
    segs = 6
    for k in range(segs):
        t = k / segs
        r = (.20 + .24 * math.sin((t * .92 + .12) * math.pi)) * (1 + (big - 1) * .62)
        y = .52 + t * .86 * big
        z = .80 + (.10 + .16 * (big - 1)) * math.sin(t * math.pi) + (.10 * (big - 1))
        m.loft([(y, r * .80, r * .76, 0, z, belly), (y + .05 * big, r * 1.02, r * .96, 0, z, belly), (y + .13 * big, r * 1.03, r * .97, 0, z, belly), (y + .19 * big, r * .90, r * .84, 0, z - .005, belly), (y + .24 * big, r * .62, r * .58, 0, z - .01, belly)], shell if k % 2 == 0 or not queen else light, axis="y", sides=13)
        ring = [Vector((math.cos(a) * r * 1.035, y + .13 * big, z + math.sin(a) * r * .975)) for a in [math.radians(-20 + i * 22) for i in range(11)]]
        m.strand(ring, .017, .010, light if not queen else glow, belly, lambda p, z=z: (p.x, 0, p.z - z), 5, None, lambda t: .5 + .6 * math.sin(t * math.pi))
    end = .52 + .86 * big + .10
    m.strand([(0, end - .12, .74), (0, end + .06, .72), (0, end + .20, .62)], .055, .055, joint, belly, None, 8, None, lambda t: 1 - .95 * t)
    # Tête : large, en cœur, avec yeux à facettes et antennes coudées.
    m.loft([(-.50, .11, .10, 0, .70, face), (-.60, .27, .19, 0, .75, face), (-.78, .33, .215, 0, .74, face), (-.96, .28, .175, 0, .69, face), (-1.08, .17, .11, 0, .64, face), (-1.13, .08, .05, 0, .62, face)], shell, axis="y", sides=12)
    for x in (-1, 1):
        m.ball((x * .275, -.82, .795), (.062, .095, .070), "nuit", face, 12, 8)
        m.ball((x * .292, -.832, .802), (.050, .078, .056), glow, face, 12, 8)
        m.strand([(x * .06, -.62, .945), (x * .11, -.78, .955), (x * .10, -.94, .880)], .030, .018, light, face, None, 6)
        # Mandibules dentées.
        m.strand([(x * .14, -1.04, .62), (x * .27, -1.18, .60), (x * .25, -1.36, .575), (x * .09, -1.48, .555), (x * .015, -1.47, .55)], .066, .042, joint, jaw, None, 9, None, lambda t: 1.1 - .92 * t ** 1.3)
        for k, (px, py) in enumerate(((.215, -1.24), (.185, -1.34), (.120, -1.42))):
            m.spike((x * px, py, .575), (x * (px - .085), py - .010, .570), .026, "croc", jaw)
        base = Vector((x * .12, -1.00, .80))
        elbow = base + Vector((x * .22, -.18, .34))
        m.strand([base, base.lerp(elbow, .5) + Vector((0, 0, .03)), elbow], .024, .024, joint, face, None, 7, None, lambda t: 1)
        m.strand([elbow, elbow + Vector((x * .10, -.24, .02)), elbow + Vector((x * .12, -.46, -.10))], .022, .022, light, face, None, 7, None, lambda t: .8 + .8 * t if t < .9 else .7)
    for x in (-1, 1):
        for k in range(3):
            m.spike((x * .13, -.36 + k * .24, .90), (x * .19, -.28 + k * .24, 1.05), .034, joint, body)
    if queen:
        for k in range(7):
            a = math.radians(-66 + k * 22)
            b = Vector((math.sin(a) * .22, -.66, .92 + .03 * math.cos(a)))
            m.strand([b, b + Vector((math.sin(a) * .06, .06, .12)), b + Vector((math.sin(a) * .16, .10, .22 + .16 * math.cos(a)))], .036, .030, light, face, None, 8, None, lambda t: 1 - .94 * t)
            m.gem(b + Vector((0, -.04, .03)), .018, .014, .024, glow, face, 6)

        def wings():
            for length, lift, spread_, w in ((1.75, .62, .42, .30), (1.25, .40, .52, .22)):
                root = Vector((.10, -.05 if length > 1.5 else .14, .93))
                line = [root + Vector((spread_ * t * 1.2, length * t, lift * math.sin(t * math.pi * .55))) for t in [i / 10 for i in range(11)]]
                rows = []
                for i, p in enumerate(line):
                    t = i / 10
                    half = w * math.sin(min(1, t * 1.15 + .06) * math.pi) ** .6 if t < .97 else .03
                    rows.append([p + Vector((half * u, 0, -.05 * u * u)) for u in (-.55, -.2, .2, .6, 1)])
                m.grid(rows, "aile", body, False)
                m.grid([[q + Vector((0, 0, -.004)) for q in r][::-1] for r in rows], "aile", body, False)
                m.strand([r[0] for r in rows], .017, .014, light, body, None, 6, None, lambda t: 1 - .7 * t)
                for u in (2, 3):
                    m.strand([r[u] for r in rows], .007, .007, light, body, None, 4, None, lambda t: 1 - .6 * t)
        m.mirrored(wings)
    insect_legs(m, ANT_LEGS, shell, joint, .092 if not queen else .105)
    return m


# ------------------------------------------------------------------ serpent

TAIL = 9          # segments de queue
SEG = .34         # longueur d'un segment
NECK = [Vector(p) for p in ((0, 0, .24), (0, -.34, .30), (0, -.52, .60), (0, -.44, .98), (0, -.52, 1.34))]


def serpent_rig():
    """Corps au sol en chaîne vers l'arrière, avant du corps dressé."""
    bones = [("root", (0, 0, 0), (0, 0, .2), None), ("body", (0, 0, .24), (0, .1, .24), "root")]
    for i in range(4):
        bones.append((f"n{i}", NECK[i], NECK[i + 1], f"n{i - 1}" if i else "body"))
    bones += [("skull", NECK[4], NECK[4] + Vector((0, -.4, .02)), "n3"), ("jaw", NECK[4] + Vector((0, -.05, -.06)), NECK[4] + Vector((0, -.45, -.12)), "skull")]
    for i in range(TAIL):
        bones.append((f"t{i}", (0, i * SEG, .24 - .018 * i), (0, (i + 1) * SEG, .24 - .018 * (i + 1)), f"t{i - 1}" if i else "body"))
    rig = Rig("Serpent", bones)

    def coil(t, amp, speed, turns=1.0):
        out = {}
        for i in range(TAIL):
            out[f"t{i}"] = [(Z, amp * math.sin(i * 1.15 * turns - t * speed * math.tau) * (.7 + .05 * i))]
        return out

    def idle(t):
        out = coil(0, 34, 0)
        for i in range(TAIL):
            out[f"t{i}"][0] = (Z, out[f"t{i}"][0][1] + 3 * wave(t, -i * .09))
        out.update(n0=[(Z, 3 * wave(t))], n1=[(Z, 4 * wave(t, .1)), (X, 2 * wave(t, .3))], n2=[(Z, -5 * wave(t, .15))], n3=[(X, 3 * wave(t, .4))], skull=[(Z, -6 * wave(t, .05)), (X, -2 * wave(t, .4))], jaw=[(X, 3 + 3 * max(0, wave(t * 3)))])
        return out

    def walk(t):
        out = coil(t, 32, 1)
        out.update(body=([(Z, 8 * wave(t))], (.06 * wave(t, .25), 0, 0)), n0=[(Z, 10 * wave(t, .1)), (X, 14)], n1=[(Z, -12 * wave(t, .1)), (X, 10)], n2=[(X, 6)], n3=[(X, -10), (Z, 5 * wave(t))], skull=[(Z, -6 * wave(t, .1)), (X, -20)], jaw=[(X, 4)])
        return out

    def attack(t):  # recul en S, puis détente
        back, go = bump(t, 0, .38, .48), bump(t, .40, .50, 1)
        out = coil(0, 34 + 8 * back, 0)
        out.update(body=([], (0, .10 * back - .34 * go, 0)), n0=[(X, -10 * back + 24 * go)], n1=[(X, -20 * back + 30 * go)], n2=[(X, -14 * back + 20 * go)], n3=[(X, 20 * back - 10 * go)], skull=[(X, 24 * back - 40 * go)], jaw=[(X, 46 * bump(t, .25, .50, .75))])
        return out

    def spit(t):  # la tête monte et recule, la gueule s'ouvre, le jet part d'un coup de nuque
        back, go = bump(t, 0, .42, .50), bump(t, .43, .50, .85)
        out = coil(0, 34 + 4 * back, 0)
        out.update(n0=[(X, -14 * back + 6 * go)], n1=[(X, -16 * back + 12 * go)], n2=[(X, -22 * back + 16 * go)], n3=[(X, -8 * back + 14 * go)], skull=[(X, 10 * back - 20 * go)], jaw=[(X, 14 * back + 52 * go)])
        return out

    def wrap(t):  # il se jette en rond : l'avant fauche à plat, la queue suit
        back, k = bump(t, 0, .36, .46), ease(t, .36, .54) * (1 - ease(t, .66, 1))
        out = coil(0, 34 + 26 * k, 0)
        out.update(body=([(Z, -26 * back + 34 * k)], (0, -.20 * k, 0)), n0=[(X, 30 * k), (Z, -14 * back + 10 * k)], n1=[(X, 34 * k), (Z, -16 * back + 14 * k)], n2=[(X, 10 * k), (Z, -12 * back + 18 * k)], n3=[(X, -34 * k), (Z, 14 * k)], skull=[(X, -20 * k), (Z, 4 * k)], jaw=[(X, 30 * k)])
        return out

    def hit(t):
        k = bump(t, 0, .25, 1)
        out = coil(0, 34 + 6 * k, 0)
        out.update(n0=[(X, -10 * k)], n1=[(X, -18 * k), (Z, 10 * k)], n2=[(X, -14 * k)], n3=[(X, -8 * k)], skull=[(X, -20 * k), (Z, 18 * k)], jaw=[(X, 26 * k)])
        return out

    def death(t):
        k, w = ease(t, .10, .62), bump(t, 0, .18, .7)
        out = coil(0, 34 - 10 * k, 0)
        out.update(body=[(Y, 0)], n0=[(Y, 30 * w), (X, 8 * k)], n1=[(X, 52 * k - 20 * w), (Z, 26 * k)], n2=[(X, 30 * k - 14 * w), (Z, 24 * k)], n3=[(X, -26 * k), (Z, 14 * k)], skull=[(X, -58 * k), (Y, 24 * k)], jaw=[(X, 22 * k)])
        return out
    for name, length, pose, step in (("Idle", 72, idle, 6), ("Walk", 30, walk, 3), ("Attack", 26, attack, 2), ("Spit", 28, spit, 2), ("Coil", 30, wrap, 2), ("Hit", 14, hit, 2), ("Death", 36, death, 2)):
        rig.clip(name, length, pose, step)
    return rig.armature


def scales(m, center, right, up, r1, r2, along, mats, w, count=9, size=1.0):
    """Une rangée d'écailles couchées autour du corps (dessus et flancs)."""
    for i in range(count):
        a = math.radians(-18 + i * 216 / (count - 1))
        out = right * math.cos(a) * r1 + up * math.sin(a) * r2
        n = (right * math.cos(a) / r1 + up * math.sin(a) / r2).normalized()
        b = center + out * .97
        m.strand([b - along * .06 * size, b + n * .016 * size + along * .02 * size, b + n * .020 * size + along * .12 * size], .046 * size, .015 * size, mats(i), w, lambda p, n=n: n, 6, None, lambda t: .5 + .7 * math.sin(min(1, t * 1.1) * math.pi * .85))


def serpent_tail(m, w, radius, back, belly, glow, start, length, z0, z1, rattle=True):
    """Queue au sol, écailles et ventre clair ; w(i) : poids du segment i."""
    n = TAIL * 3
    rows = []
    for k in range(n + 1):
        t = k / n
        y, r = start + length * t, radius(t)
        zc = max(z0 * (1 - t) + z1 * t, r * .84)
        rows.append([Vector((math.cos(a) * r, y, zc + math.sin(a) * r * .86)) for a in [i / 16 * math.tau for i in range(16)]])
    weights = lambda p: w((p.y - start) / length)
    ids = m.grid(rows, lambda i, j: belly if 9 <= j <= 14 else back, weights)
    m.add(ids[-1], back)
    m.add(tuple(reversed(ids[0])), back)
    for k in range(n):
        t = (k + .4) / n
        r = radius(t)
        zc = max(z0 * (1 - t) + z1 * t, r * .84)
        scales(m, Vector((0, start + length * t, zc)), Vector((1, 0, 0)), Vector((0, 0, 1)), r, r * .86, Vector((0, 1, 0)), lambda i, k=k: glow if k % 5 == 2 and i in (3, 5) else back, w(t), 9, max(.35, r / .20))


def serpent():
    """Serpent bleu-venin : collerette de cobra, cornes, crochets luisants de poison."""
    m, back, belly, glow = Mesh(2), "serpent", "serpent_clair", "mana"
    tail_w = lambda t: (lambda u: blend({f"t{min(TAIL - 1, int(u))}": 1}, {f"t{min(TAIL - 1, int(u) + 1)}": 1}, max(0, (u - int(u)) * 2 - 1)))(max(0, min(TAIL - .01, t * TAIL)))
    serpent_tail(m, tail_w, lambda t: monotone([0, .15, .45, .8, 1], [.215, .235, .205, .100, .022], t), back, belly, glow, 0, TAIL * SEG, .24, .05)
    from generer_monstres import curve
    line = curve([(0, .10, .20)] + [tuple(p) for p in NECK], 18)
    names = ["body", "n0", "n1", "n2", "n3", "skull"]
    rows, info = [], []
    for k, p in enumerate(line):
        t = k / 18
        along = (line[min(18, k + 1)] - line[max(0, k - 1)]).normalized()
        right = Vector((1, 0, 0))
        up = right.cross(along) * -1
        up = -up if up.dot(Vector((0, 1, .4))) < 0 else up  # « dessus » : côté dos
        r = monotone([0, .3, .6, .78, .92, 1], [.210, .215, .190, .165, .140, .125], t)
        hood = 1 + 1.35 * math.exp(-((t - .80) / .135) ** 2)
        u = t * 5
        w = blend({names[min(5, int(u))]: 1}, {names[min(5, int(u) + 1)]: 1}, u - int(u))
        rows.append(([p + right * math.cos(a) * r * hood + up * math.sin(a) * r * (.92 if hood < 1.3 else .92 / hood ** .55) for a in [i / 16 * math.tau for i in range(16)]], w))
        info.append((p, along, right, up, r, hood, w))
    previous = None
    for row, w in rows:
        ids = [m.vert(q, w) for q in row]
        if previous:
            for j in range(16):
                m.add((previous[j], previous[(j + 1) % 16], ids[(j + 1) % 16], ids[j]), belly if 9 <= j <= 14 else back)
        previous = ids
    for k, (p, along, right, up, r, hood, w) in enumerate(info[1:-1]):
        flat = r * (.92 if hood < 1.3 else .92 / hood ** .55)
        scales(m, p, right, up, r * hood, flat, along * -1, lambda i, k=k: back, w, 9, .95)
        for j in range(1):  # plaques ventrales
            c = p - up * flat * .93
            m.strand([c - right * r * hood * .55, c - up * .018, c + right * r * hood * .55], .052, .014, belly, w, lambda q, u=up: -u, 6, None, lambda t: 1)
    for x in (-1, 1):  # ocelles de la collerette, au dos
        p, along, right, up, r, hood, w = info[14]
        c = p + right * x * r * hood * .52 + up * r * .50
        m.ball(c, (.060, .034, .085), glow, w, 12, 6)
        m.ball(c + up * .018, (.028, .030, .040), "nuit", w, 10, 5)
        c = p + right * x * r * hood * .50 - up * r * .46
        m.ball(c, (.040, .026, .060), glow, w, 12, 6)
    # Tête en fer de lance.
    o, h, j = NECK[4], {"skull": 1}, {"jaw": 1}
    m.loft([(o.y + .14, .085, .080, 0, o.z + .02, h), (o.y + .02, .155, .115, 0, o.z + .05, h), (o.y - .12, .185, .115, 0, o.z + .055, h), (o.y - .27, .140, .090, 0, o.z + .040, h), (o.y - .40, .095, .062, 0, o.z + .022, h), (o.y - .47, .045, .034, 0, o.z + .012, h)], back, axis="y", sides=11, square=.88)
    m.loft([(o.y + .04, .120, .045, 0, o.z - .070, j), (o.y - .14, .145, .046, 0, o.z - .075, j), (o.y - .30, .100, .036, 0, o.z - .070, j), (o.y - .43, .048, .022, 0, o.z - .060, j)], belly, axis="y", sides=10)
    m.loft([(o.y - .02, .115, .020, 0, o.z - .035, h), (o.y - .38, .060, .012, 0, o.z - .030, h)], "bouche", axis="y", sides=8)
    for x in (-1, 1):
        m.ball((x * .142, o.y - .175, o.z + .092), (.030, .040, .030), "poison", h, 12, 7)
        m.ball((x * .162, o.y - .186, o.z + .096), (.012, .010, .026), "nuit", h, 7, 5)
        m.strand([(x * .050, o.y - .34, o.z + .092), (x * .120, o.y - .22, o.z + .138), (x * .170, o.y - .08, o.z + .140)], .034, .022, back, h, None, 7)
        m.strand([(x * .11, o.y - .02, o.z + .14), (x * .17, o.y + .12, o.z + .22), (x * .19, o.y + .28, o.z + .23)], .036, .036, "os_sombre", h, None, 8, None, lambda t: 1 - .92 * t)
        m.strand([(x * .066, o.y - .36, o.z - .010), (x * .070, o.y - .385, o.z - .075), (x * .066, o.y - .365, o.z - .140)], .016, .016, "croc", h, None, 7, None, lambda t: 1.1 - 1.02 * t)
        m.ball((x * .066, o.y - .364, o.z - .150), (.008, .008, .013), "poison", h, 6, 4)
        m.ball((x * .032, o.y - .462, o.z + .035), (.009, .010, .007), "nuit", h, 6, 4)
        m.strand([(x * .004, o.y - .40, o.z - .045), (x * .008, o.y - .54, o.z - .045), (x * .034, o.y - .63, o.z - .030)], .008, .005, "braise", j, None, 5, None, lambda t: 1)
    return m


# ------------------------------------------------------------------ scolopendre

RINGS = 12


def centipede_rig():
    bones = [("root", (0, 0, 0), (0, 0, .2), None)]
    y = lambda i: -.95 + i * .26
    mid = 4
    for i in range(mid, RINGS):  # vers l'arrière depuis l'anneau d'attache
        bones.append((f"c{i}", (0, y(i), .30), (0, y(i) + .26, .30), "root" if i == mid else f"c{i - 1}"))
    for i in range(mid - 1, -1, -1):
        bones.append((f"c{i}", (0, y(i) + .26, .30), (0, y(i), .30), f"c{i + 1}"))
    bones += [("skull", (0, -.95, .30), (0, -1.25, .30), "c0"), ("jaw", (0, -1.12, .24), (0, -1.40, .20), "skull")]
    for i in range(RINGS):
        for side, k in ((".L", 1), (".R", -1)):
            bones.append((f"leg{i}{side}", (k * .20, y(i) + .13, .28), (k * .62, y(i) + .13, .30), f"c{i}"))
    rig = Rig("Scolopendre", bones)

    def pose(bend, rise, legs, jaw, extra=None):
        def at(t):
            out = {}
            for i in range(RINGS):
                turns = [(Z, bend(t, i))]
                if i < mid:
                    turns.append((X, -rise(t) * (.6 + .2 * (mid - i))))
                out[f"c{i}"] = turns
                for side, k in ((".L", 1), (".R", -1)):
                    swing, lift = legs(t, i, side)
                    out[f"leg{i}{side}"] = [(Z, -swing * k), (Y, -lift * k)]
            out["skull"] = [(X, rise(t) * 2.2)]
            out["jaw"] = [(X, jaw(t))]
            if extra:
                out.update(extra(t, out))
            return out
        return at
    step = lambda t, i, s: (22 * wave(t, i * .16 + (.5 if s == ".R" else 0)), 14 * max(0, wave(t, i * .16 + .25 + (.5 if s == ".R" else 0))))
    rig.clip("Idle", 60, pose(lambda t, i: 9 * math.sin(i * .9) + 2 * wave(t, i * .1), lambda t: 9 + 2 * wave(t), lambda t, i, s: (3 * wave(t, i * .3), 3 * max(0, wave(t * 2, i * .23)) + (18 if i < 3 else 0)), lambda t: 6 * wave(t * 2)), 5)
    rig.clip("Walk", 18, pose(lambda t, i: 11 * wave(-t, i * .13), lambda t: 3, step, lambda t: 4 * wave(t)))
    rig.clip("Attack", 26, pose(lambda t, i: 9 * math.sin(i * .9), lambda t: 9 + 11 * bump(t, 0, .38, .48) - 9 * bump(t, .40, .50, 1), lambda t, i, s: (10 * bump(t, 0, .4, 1) if i < 4 else 0, (18 + 30 * bump(t, 0, .4, .62)) if i < 4 else 0), lambda t: -30 * bump(t, .1, .45, .62),
                                lambda t, out: dict(root=([], (0, .10 * bump(t, 0, .38, .46) - .42 * bump(t, .40, .50, 1), 0)))))
    # Jaillissement : tout l'avant se dresse, pattes ouvertes, et retombe de son poids.
    rig.clip("Burst", 32, pose(lambda t, i: 9 * math.sin(i * .9) * (1 - bump(t, 0, .4, 1)), lambda t: 9 + 19 * bump(t, 0, .42, .50) - 9 * bump(t, .44, .50, .9), lambda t, i, s: (8 * wave(t * 4, i * .2) * bump(t, .1, .35, .5), 18 + 34 * bump(t, 0, .4, .52) if i < 5 else 0), lambda t: -36 * bump(t, .1, .42, .6),
                               lambda t, out: dict(root=([], (0, .20 * bump(t, 0, .42, .48) - .34 * bump(t, .43, .50, 1), .10 * bump(t, .1, .42, .5))))))
    rig.clip("Hit", 14, pose(lambda t, i: 9 * math.sin(i * .9) + 9 * bump(t, 0, .3, 1) * (1 if i % 2 else -1), lambda t: 9 + 6 * bump(t, 0, .3, 1), lambda t, i, s: (0, 20 * bump(t, 0, .3, 1)), lambda t: -20 * bump(t, 0, .3, 1)))
    rig.clip("Death", 34, pose(lambda t, i: 9 * math.sin(i * .9) + 16 * ease(t, .3, 1), lambda t: 9 * (1 - ease(t, .1, .6)), lambda t, i, s: (0, -40 * ease(t, .35, 1)), lambda t: -16 * ease(t, 0, 1),
                               lambda t, out: dict(root=([(Y, 180 * ease(t, .1, .6))], (0, 0, .62 * ease(t, .1, .6) + .35 * bump(t, .05, .35, .65))))))
    return rig.armature


def centipede():
    """Scolopendre des dunes : douze anneaux blindés, couleur sable, la gueule en étau."""
    m, shell, dark, glow = Mesh(2), "sable", "sable_sombre", "lave_claire"
    for i in range(RINGS):
        y, w = -.95 + i * .26, {f"c{i}": 1}
        k = monotone([0, 2, 7, 11], [.92, 1.08, 1.0, .62], i)
        rx, rz = .245 * k, .150 * k
        m.loft([(y - .01, rx * .72, rz * .74, 0, .30, w), (y + .05, rx * .86, rz * .86, 0, .30, w), (y + .24, rx * .80, rz * .80, 0, .30, w), (y + .30, rx * .60, rz * .60, 0, .30, w)], dark, axis="y", sides=10)
        rows = []  # tergite : plaque bombée qui recouvre l'anneau suivant
        for t, e, l in ((0, .92, -.02), (.06, 1.04, .008), (.45, 1.16, .022), (.88, 1.20, .026), (1.0, 1.14, .016), (1.02, 1.04, .0)):
            rows.append([Vector((math.cos(a) * rx * e, y - .02 + t * .30, .30 + math.sin(a) * (rz * e + l) + (.018 if abs(math.cos(a)) < .2 else 0))) for a in [math.radians(-14 + q * 208 / 14) for q in range(15)]])
        m.grid(rows, lambda a, b: dark if a >= 3 or b in (0, 13) else shell, w, False)
        m.grid([[Vector((p.x * .93, p.y, .30 + (p.z - .30) * .90)) for p in r][::-1] for r in rows], dark, w, False)
        for x in (-1, 1):
            m.spike((x * rx * 1.08, y + .20, .36), (x * rx * 1.42, y + .34, .43), .034 * k, dark, w)
            m.ball((x * rx * .52, y + .13, .30 + rz * 1.13), (.026 * k, .040 * k, .014), glow, w, 8, 4)

        def one(i=i, y=y, k=k, rx=rx):
            lw = {f"leg{i}.L": 1}
            long = 1.0 if i < RINGS - 1 else 1.5
            back = .0 if i < RINGS - 1 else .5
            m.strand([(rx * .8, y + .13, .27), (rx + .13 * long, y + .11 + back * .3, .40), (rx + .30 * long, y + .10 + back * .8, .28), (rx + .40 * long, y + .12 + back * 1.1, .012)], .036 * k, .036 * k, dark if i % 2 else shell, lw, None, 8, None, lambda t: 1.15 - .95 * t)
            m.ball((rx + .13 * long, y + .11 + back * .3, .395), (.036 * k,) * 3, dark, lw, 8, 5)
        m.mirrored(one)
    h, j = {"skull": 1}, {"jaw": 1}
    m.loft([(-.92, .16, .11, 0, .30, h), (-1.02, .235, .145, 0, .315, h), (-1.16, .240, .140, 0, .31, h), (-1.28, .170, .095, 0, .295, h), (-1.34, .080, .050, 0, .285, h)], shell, axis="y", sides=12)
    for x in (-1, 1):
        for q, (px, py, r) in enumerate(((.155, -1.215, .040), (.195, -1.140, .034), (.125, -1.265, .026))):
            m.ball((x * px, py, .395 - q * .012), (r, r, r * .8), glow, h, 9, 6)
        m.strand([(x * .17, -1.12, .22), (x * .33, -1.26, .21), (x * .30, -1.47, .19), (x * .10, -1.58, .18)], .066, .052, dark, j, None, 9, None, lambda t: 1.1 - .98 * t ** 1.4)
        m.strand([(x * .09, -1.27, .36), (x * .20, -1.52, .52), (x * .38, -1.80, .50), (x * .56, -1.98, .36)], .022, .022, dark, h, None, 7, None, lambda t: (1 - .75 * t) * (1 + .22 * math.sin(t * 50)))
        for q in range(3):
            m.spike((x * (.27 - q * .03), -1.33 - q * .07, .195), (x * (.17 - q * .02), -1.36 - q * .06, .190), .024, "croc", j)
    return m


# ------------------------------------------------------------------ naga

def naga_rig():
    """Buste d'homme sur une queue de serpent ; mêmes noms d'os que les personnages pour le haut."""
    bones = [("root", (0, 0, 0), (0, 0, .2), None), ("hips", (0, 0, 1.10), (0, 0, 1.28), "root"), ("spine", (0, 0, 1.28), (0, 0, 1.55), "hips"), ("chest", (0, 0, 1.55), (0, 0, 1.92), "spine"), ("head", (0, 0, 1.96), (0, 0, 2.35), "chest")]
    for s, k in ((".l", 1), (".r", -1)):
        bones += [(f"upperarm{s}", (k * .20, 0, 1.86), (k * .62, .02, 1.86), "chest"), (f"lowerarm{s}", (k * .62, .02, 1.86), (k * .96, .004, 1.86), f"upperarm{s}"), (f"hand{s}", (k * .96, .004, 1.86), (k * 1.08, 0, 1.86), f"lowerarm{s}")]
    drop = NAGA_LINE
    for i in range(3):
        bones.append((f"d{i}", drop[i], drop[i + 1], "hips" if i == 0 else f"d{i - 1}"))
    for i in range(TAIL):
        bones.append((f"t{i}", (0, .42 + i * SEG, .20 - .012 * i), (0, .42 + (i + 1) * SEG, .20 - .012 * (i + 1)), "d2" if i == 0 else f"t{i - 1}"))
    rig = Rig("Naga", bones)

    def arms(l_down=66, l_fore=40, r_down=62, r_fore=88, l_front=0, r_front=0):
        """Bras : abaissement, coude plié, avancée (degrés)."""
        return {"upperarm.l": [(Z, -l_front), (Y, l_down)], "lowerarm.l": [(Z, -l_fore)], "upperarm.r": [(Z, r_front), (Y, -r_down)], "lowerarm.r": [(Z, r_fore)]}

    def coil(shift, amp, t=0):
        return {f"t{i}": [(Z, amp * math.sin(i * 1.1 + shift - t * math.tau) * (.8 + .04 * i))] for i in range(TAIL)}

    def idle(t):
        out = {**coil(.6, 40), **arms(66 + 2 * wave(t), 34, 60 + 2 * wave(t), 86)}
        for i in range(TAIL):
            out[f"t{i}"][0] = (Z, out[f"t{i}"][0][1] + 3 * wave(t, -i * .1))
        out.update(hips=([(Z, 3 * wave(t))], (.02 * wave(t), 0, .015 * wave(t * 2))), spine=[(Z, -3 * wave(t)), (Y, 2 * wave(t))], chest=[(X, 2 * wave(t, .2))], head=[(Z, -3 * wave(t, .1))])
        return out

    def walk(t):
        out = {**coil(0, 34, t), **arms(56, 50, 54, 84, 18 * wave(t), 14)}
        out.update(hips=([(Z, 10 * wave(t)), (X, 8)], (.08 * wave(t, .25), 0, 0)), spine=[(Z, -8 * wave(t))], chest=[(Z, -5 * wave(t))], head=[(Z, 4 * wave(t)), (X, -8)], d0=[(X, -8)])
        return out

    def attack(t):  # le trident part en arrière puis d'estoc
        back, go = bump(t, 0, .38, .47), bump(t, .40, .50, 1)
        out = {**coil(.6, 40), **arms(60, 40 + 20 * back, 60 - 20 * back - 30 * go, 86 + 20 * back - 70 * go, 30 * back, -46 * back + 66 * go)}
        out.update(hips=([(X, -8 * back + 14 * go)], (0, .10 * back - .34 * go, 0)), spine=[(Z, 24 * back - 26 * go), (X, 8 * go)], chest=[(Z, 14 * back - 16 * go), (X, 8 * go)], head=[(Z, -30 * back + 30 * go), (X, -12 * go)])
        return out

    def spit(t):  # la gorge se gonfle, le buste part en arrière, puis tout le venin sort
        back, go = bump(t, 0, .42, .50), bump(t, .43, .50, .85)
        out = {**coil(.6, 40), **arms(66 - 16 * back - 6 * go, 34, 60 - 14 * back, 86, -26 * back + 10 * go, -20 * back)}
        out.update(hips=([(X, -10 * back + 12 * go)], (0, .12 * back - .14 * go, 0)), spine=[(X, -12 * back + 14 * go)], chest=[(X, -10 * back + 14 * go)], head=[(X, -24 * back + 6 * go)])
        return out

    def wrap(t):  # la queue passe devant dans un grand cercle, le buste s'enroule et la suit
        back, k = bump(t, 0, .36, .46), ease(t, .36, .54) * (1 - ease(t, .66, 1))
        out = {**coil(.6, 40 - 22 * k), **arms(56 - 20 * k, 30, 50 - 20 * k, 70, 20 * k, 20 * k)}
        out.update(hips=([(Z, -30 * back + 40 * k), (X, 10 * k)], (0, 0, -.14 * k)), spine=[(Z, -14 * back - 16 * k)], chest=[(Z, -10 * back - 12 * k)], head=[(Z, 30 * back - 12 * k)], d2=[(Z, -20 * back + 96 * k)])
        for i in range(3):
            out[f"t{i}"][0] = (Z, out[f"t{i}"][0][1] + 24 * k)
        return out

    def hit(t):
        k = bump(t, 0, .25, 1)
        out = {**coil(.6, 40), **arms(60 - 20 * k, 40, 60 - 16 * k, 86)}
        out.update(hips=([(X, -8 * k)], (0, .16 * k, 0)), spine=[(X, -12 * k), (Z, 10 * k)], chest=[(X, -10 * k)], head=[(X, -16 * k)])
        return out

    def death(t):
        k = ease(t, .12, .70)
        out = {**coil(.6, 40 + 6 * k), **arms(66 - 30 * k, 34, 60 - 40 * k, 86 - 60 * k)}
        out.update(hips=([(X, 82 * k)], (0, -.52 * k, -.86 * k)), spine=[(X, 6 * k - 14 * bump(t, 0, .2, .5)), (Z, 14 * k)], chest=[(X, 4 * k)], head=[(X, -20 * k), (Z, 30 * k)], d0=[(X, -74 * k)], d1=[(X, -10 * k)])
        return out
    for name, length, pose, step in (("Idle", 72, idle, 6), ("Walk", 30, walk, 3), ("Attack", 28, attack, 2), ("Spit", 28, spit, 2), ("Coil", 32, wrap, 2), ("Hit", 14, hit, 2), ("Death", 40, death, 2)):
        rig.clip(name, length, pose, step)
    return rig.armature


NAGA_LINE = [Vector(p) for p in ((0, 0, 1.10), (0, -.03, .74), (0, .06, .38), (0, .42, .20))]


def naga():
    """Naga : buste écailleux, crête de nageoires, trident ; la queue fait trois fois le buste."""
    from generer_monstres import curve
    m, back, belly, glow = Mesh(2), "naga", "naga_clair", "mana"
    s = dict(peau=back, torse=back, torse_nu=True, carrure=1.24, muscle=1.2, manches=(back, back, "or"), lames="cuivre", pantalon=back, bottes=None, ceinture="or", boucle="mana", cheveux=("aucune", back), griffes="os_sombre", iris="lave_claire", tete=1.08,
             epaulieres=("or", "cuivre"), rivet="mana", traits=dict(machoire=1.06, largeur=1.04, nez_largeur=1.3, nez_longueur=.35, nez_arete=.2, arcade=2.0, pommettes=2.0, levres=.4, colere=1.5, inclinaison=9))
    body = torso(m, s)
    head(m, s)
    m.mirrored(lambda: arm(m, s))
    start = len(m.verts)
    for k in range(9):  # crête, du front à la nuque
        a = math.radians(-34 + k * 21)
        b = Vector((0, .008 - math.cos(a) * .10 if k < 5 else .11, 2.255 + math.cos(a) * .10 + .02)) if False else Vector((0, .006 - math.sin(math.radians(62 - k * 21)) * .108, 2.235 + math.cos(math.radians(62 - k * 21)) * .135))
        out = (b - Vector((0, .006, 2.215))).normalized()
        m.strand([b - out * .02, b + out * .07 + Vector((0, .02, 0)), b + out * (.13 + .05 * math.sin(k / 8 * math.pi)) + Vector((0, .07, 0))], .010, .040, "membrane" if k % 2 else glow, HEAD, lambda p, o=out: Vector((0, -o.z, o.y)), 6, None, lambda t: 1.1 - .9 * t)
    for x in (-1, 1):  # nageoires d'oreille
        for k in range(4):
            b = Vector((x * .094, .012, 2.120 + k * .026))
            m.strand([b, b + Vector((x * .07, .05, .010 + k * .022)), b + Vector((x * .12, .11, .010 + k * .050))], .024, .007, "membrane" if k % 2 else back, HEAD, None, 6)
        m.spike((x * .024, -.106, 2.060), (x * .026, -.114, 2.020), .007, "croc", HEAD)
    place_head(m, s, start)
    for z in (1.34, 1.42, 1.50, 1.58, 1.66, 1.74, 1.82):  # écailles du dos et des épaules, plaques du ventre
        for i in range(9):
            turn = 78 + i * 25.5
            c = body.at(turn, z, .002)
            n = Vector((c.x, c.y, 0)).normalized()
            m.strand([c + Vector((0, 0, .04)), c + n * .020, c + n * .020 + Vector((0, 0, -.07))], .048, .014, back, body.weight(z), lambda p, n=n: n, 6)
        if z < 1.62:
            m.strand([body.at(t, z, .004) for t in (-32, -16, 0, 16, 32)], .034, .010, belly, body.weight(z), lambda p: (p.x, p.y, 0), 6, None, lambda t: .7 + .5 * math.sin(t * math.pi))
    m.strand([body.at(a, 1.86 - .13 * math.cos(math.radians(a)), .022) for a in range(-80, 81, 16)], .022, .009, "or", CHEST, lambda p: (p.x, p.y, 0), 6, None, lambda t: 1)
    m.gem(body.at(0, 1.715, .034), .026, .014, .040, glow, CHEST, 6)
    # Descente du bassin au sol.
    line = curve([(0, 0, 1.26)] + [tuple(p) for p in NAGA_LINE], 16)
    names = ["hips", "hips", "d0", "d1", "d2"]
    previous = None
    for k, p in enumerate(line):
        t = k / 16
        along = (line[min(16, k + 1)] - line[max(0, k - 1)]).normalized()
        up = along.cross(Vector((1, 0, 0))).normalized()
        up = -up if up.y < 0 and along.z < -.5 or up.z < -.5 else up
        r = monotone([0, .2, .6, 1], [.175, .215, .235, .235], t)
        u = t * 4
        w = blend({names[min(4, int(u))]: 1}, {names[min(4, int(u) + 1)]: 1}, u - int(u))
        ids = [m.vert(p + Vector((math.cos(a) * r, 0, 0)) + up * math.sin(a) * r * .88, w) for a in [i / 16 * math.tau for i in range(16)]]
        if previous:
            for j in range(16):
                m.add((previous[j], previous[(j + 1) % 16], ids[(j + 1) % 16], ids[j]), belly if 9 <= j <= 14 else back)
        previous = ids
        if 0 < k < 16:
            scales(m, p, Vector((1, 0, 0)), up, r, r * .88, along, lambda i, k=k: glow if k % 5 == 2 and i in (3, 5) else back, w, 9, 1.05)
    tail_w = lambda t: (lambda u: blend({f"t{min(TAIL - 1, int(u))}": 1}, {f"t{min(TAIL - 1, int(u) + 1)}": 1}, max(0, (u - int(u)) * 2 - 1)))(max(0, min(TAIL - .01, t * TAIL)))
    serpent_tail(m, tail_w, lambda t: monotone([0, .2, .5, .85, 1], [.235, .235, .195, .085, .020], t), back, belly, glow, .40, TAIL * SEG, .20, .05)
    # Trident, dans la main droite (l'axe de prise est y : il se dresse quand le coude se plie).
    hold, x, z = {"hand.r": 1}, -1.075, 1.815
    m.strand([(x, 1.05, z), (x, .2, z), (x, -.6, z), (x, -1.10, z)], .017, .017, "bois", hold, None, 8, None, lambda t: 1)
    m.ball((x, -1.10, z), (.034, .05, .034), "or", hold, 10, 6)
    m.spike((x, 1.03, z), (x, 1.20, z), .026, "or", hold)
    for dx, long in ((-.11, .30), (0, .42), (.11, .30)):
        m.strand([(x, -1.10, z), (x + dx * .9, -1.15, z), (x + dx, -1.22, z), (x + dx, -1.12 - long, z)], .020, .012, "acier", hold, None, 7, None, lambda t: 1.1 - .2 * t if t < .8 else .06)
        m.spike((x + dx, -1.10 - long, z), (x + dx, -1.22 - long, z), .030, "acier", hold)
    return m
