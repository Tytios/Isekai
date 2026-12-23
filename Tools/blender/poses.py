"""Attentes naturelles des personnages : bras relâchés, croisés, mains sur les hanches…

Les attentes des packs sont pensées pour des corps trapus : sur nos silhouettes adultes, bras
écartés et torse bombé, elles font « regarde mes muscles ». Celles-ci sont originales : on place
les poignets et les chevilles, le reste du squelette s'en déduit (cinématique inverse à deux os),
puis on ajoute respiration, transfert du poids d'une jambe à l'autre et regards alentour.

Repère : Z en haut, l'avant est -Y, la gauche du personnage est +X.
"""
import math

import bpy
from mathutils import Matrix, Quaternion, Vector

FPS_STEP = 4  # une clé toutes les 4 images suffit à ces gestes lents

# Poignet (gauche, côté +X), direction du coude, inclinaison de la main. Le bras droit est en miroir
# sauf s'il est précisé.
POSES = {
    "Idle_Calm": dict(l=((.325, -.045, 1.165), (.35, 1, 0)), r=((-.335, -.075, 1.170), (-.35, 1, 0)), seconds=9, look=((.0, 0), (.25, 0), (.36, 24), (.52, 20), (.64, -16), (.80, -12), (.90, 0)), nod=2),
    "Idle_Crossed": dict(l=((-.085, -.235, 1.580), (.9, -.25, -1)), r=((.095, -.275, 1.530), (-.9, -.25, -1)), seconds=10, look=((.0, 0), (.30, -4), (.40, -28), (.58, -24), (.70, 10), (.86, 6)), nod=4),
    "Idle_Hips": dict(l=((.255, -.050, 1.265), (1, .45, .1)), r=((-.255, -.050, 1.265), (-1, .45, .1)), seconds=9, look=((.0, 0), (.20, 18), (.38, 22), (.55, -20), (.74, -14), (.88, 0)), nod=0),
    "Idle_Clasped": dict(l=((.060, -.250, 1.215), (1, .35, -.1)), r=((-.050, -.275, 1.200), (-1, .35, -.1)), seconds=9, look=((.0, 0), (.30, 12), (.48, 14), (.62, -10), (.82, -4)), nod=5),
    "Idle_Thinking": dict(l=((-.110, -.220, 1.480), (.9, -.2, -1)), r=((-.060, -.225, 1.800), (-.75, -.35, -1)), seconds=8, look=((.0, 4), (.35, 10), (.55, -8), (.80, 0)), nod=9),
}


def smooth(points, t):
    """Valeur interpolée en douceur entre des couples (moment, valeur), en boucle."""
    points = list(points) + [(points[0][0] + 1, points[0][1])]
    for (t0, a), (t1, b) in zip(points, points[1:]):
        if t0 <= t <= t1:
            u = (t - t0) / (t1 - t0)
            return a + (b - a) * u * u * (3 - 2 * u)
    return points[0][1]


def bend(start, end, first, second, pole):
    """Articulation du milieu (coude, genou) pour relier start à end avec deux os."""
    reach = end - start
    length = min(reach.length, (first + second) * .999)
    axis = reach.normalized()
    along = (first * first - second * second + length * length) / (2 * length)
    side = (pole - axis * pole.dot(axis)).normalized()
    return start + axis * along + side * math.sqrt(max(first * first - along * along, 0)), start + axis * length


class Solver:
    """Calcule les rotations de tous les os d'une pose, sans passer par la scène."""

    def __init__(self, armature):
        self.bones = [b for b in armature.data.bones]
        self.rest = {b.name: b.matrix_local.copy() for b in self.bones}
        self.head = {b.name: b.head_local.copy() for b in self.bones}

    def length(self, a, b):
        return (self.head[b] - self.head[a]).length

    def solve(self, turns, aims, hips):
        """turns : rotation ajoutée à celle du parent ; aims : os → fonction donnant sa direction visée."""
        turn, at, basis = {}, {}, {}
        for bone in self.bones:
            name, parent = bone.name, bone.parent
            above = turn[parent.name] if parent else Matrix.Identity(3)
            here = at[parent.name] + above @ (self.head[name] - self.head[parent.name]) if parent else self.head[name].copy()
            if name == "hips":
                here += hips
            mine = turns.get(name, Matrix.Identity(3)) @ above
            if name in aims:
                child, target = aims[name](here, at)
                now = mine @ (self.head[child] - self.head[name])
                mine = now.rotation_difference(target - here).to_matrix() @ mine
            turn[name], at[name] = mine, here
            rest = self.rest[name].to_3x3()
            basis[name] = (rest.inverted() @ above.inverted() @ mine @ rest).to_quaternion()
        return basis


def add_idles(armature, actions):
    solver = Solver(armature)
    data = armature.animation_data_create()
    rot = lambda degrees, axis: Matrix.Rotation(math.radians(degrees), 3, axis)
    upper, lower = solver.length("upperarm.l", "lowerarm.l"), solver.length("lowerarm.l", "wrist.l")
    thigh, shin = solver.length("upperleg.l", "lowerleg.l"), solver.length("lowerleg.l", "foot.l")
    up_axis = solver.rest["hips"].to_3x3().inverted()
    for name, pose in POSES.items():
        frames = pose["seconds"] * 30
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        data.action = action
        for frame in range(0, frames + 1, FPS_STEP):
            t = (frame / frames) % 1
            wave = lambda turns, phase=0.0: math.sin(math.tau * (t * turns + phase))
            breath = wave(round(pose["seconds"] / 3.0))
            # Poids sur une jambe, puis sur l'autre : jamais au garde-à-vous.
            weight = smooth(((0, 1), (.42, 1), (.52, -.8), (.90, -.8)), t)
            look = smooth(pose["look"], t)
            hips = Vector((.034 * weight, .010 + .004 * wave(1), -.020 - .003 * breath))
            turns = {
                "hips": rot(3.2 * weight, "Y") @ rot(-3 * weight, "Z"),
                "spine": rot(-2.4 * weight, "Y") @ rot(1.5, "X"),
                "chest": rot(-1.8 * weight, "Y") @ rot(1.5 - .9 * breath, "X") @ rot(look * .12, "Z"),
                "head": rot(look * .85, "Z") @ rot(pose["nod"] + 1.2 * wave(2, .2), "X") @ rot(.8 * weight, "Y"),
            }
            aims = {}
            for side, sign in (("l", 1), ("r", -1)):
                wrist, pole = pose[side]
                drift = Vector((.024 * weight, -.002 * breath, -.012 + .006 * breath))
                if name == "Idle_Calm":
                    drift += Vector((0, .012 * wave(1, .1 * sign), 0))
                wrist = Vector(wrist) + drift

                def elbow(here, at, wrist=wrist, pole=Vector(pole), side=side):
                    return f"lowerarm.{side}", bend(here, wrist, upper, lower, pole)[0]

                def hand(here, at, wrist=wrist, side=side):
                    return f"wrist.{side}", wrist

                # Pied d'appui sous le bassin, l'autre un peu en avant et ouvert.
                ankle = Vector((sign * .135, .055 - .035 * sign, solver.head["foot.l"].z))

                def knee(here, at, ankle=ankle, side=side, sign=sign):
                    return f"lowerleg.{side}", bend(here, ankle, thigh, shin, Vector((sign * .25, -1, 0)))[0]

                def foot(here, at, ankle=ankle, side=side):
                    return f"foot.{side}", ankle

                aims.update({f"upperarm.{side}": elbow, f"lowerarm.{side}": hand, f"upperleg.{side}": knee, f"lowerleg.{side}": foot})
            basis = solver.solve(turns, aims, hips)
            flat_feet(solver, basis, turns, aims, hips)
            for bone in armature.pose.bones:
                bone.rotation_mode = "QUATERNION"
                bone.rotation_quaternion = basis[bone.name]
                bone.keyframe_insert("rotation_quaternion", frame=frame)
            root = armature.pose.bones["hips"]
            root.location = up_axis @ hips
            root.keyframe_insert("location", frame=frame)
        actions.append((name, action))
    data.action = None
    for bone in armature.pose.bones:
        bone.matrix_basis.identity()


# Cueillette : on fléchit une jambe en avant, la main droite va au sol, saisit, puis on se relève.
# (moment, accroupissement de 0 à 1, bras tendu de 0 à 1)
GATHER = ((0, 0, 0), (.30, .92, .55), (.42, 1, 1), (.56, 1, 1), (.70, .80, .35), (1, 0, 0))
GATHER_FRAMES = 42


def add_gather(armature, actions):
    solver = Solver(armature)
    data = armature.animation_data_create()
    rot = lambda degrees, axis: Matrix.Rotation(math.radians(degrees), 3, axis)
    upper, lower = solver.length("upperarm.l", "lowerarm.l"), solver.length("lowerarm.l", "wrist.l")
    thigh, shin = solver.length("upperleg.l", "lowerleg.l"), solver.length("lowerleg.l", "foot.l")
    up_axis = solver.rest["hips"].to_3x3().inverted()
    calm = POSES["Idle_Calm"]
    # Au sol : la main droite devant le pied, la gauche posée sur le genou.
    down = {"l": (Vector((.240, -.440, .800)), Vector((.8, .6, .2))), "r": (Vector((-.080, -.640, .200)), Vector((-1, .5, .2)))}
    action = bpy.data.actions.new("Gather")
    action.use_fake_user = True
    data.action = action
    for frame in range(0, GATHER_FRAMES + 1, 2):
        t = frame / GATHER_FRAMES
        for (t0, a0, b0), (t1, a1, b1) in zip(GATHER, GATHER[1:]):
            if t0 <= t <= t1:
                u = (t - t0) / (t1 - t0)
                u = u * u * (3 - 2 * u)
                low, reach = a0 + (a1 - a0) * u, b0 + (b1 - b0) * u
                break
        hips = Vector((.034 * (1 - low), .010 + .060 * low, -.020 - .560 * low))
        turns = {
            "hips": rot(3.2 * (1 - low), "Y") @ rot(16 * low, "X") @ rot(8 * reach, "Z"),
            "spine": rot(1.5 + 13 * low, "X"),
            "chest": rot(1.5 + 15 * low, "X") @ rot(12 * reach, "Z"),
            "head": rot(2 + 6 * low, "X") @ rot(-8 * reach, "Z"),
        }
        aims = {}
        for side, sign in (("l", 1), ("r", -1)):
            stand, pole = Vector(calm[side][0]), Vector(calm[side][1])
            floor, bent = down[side]
            part = low if side == "l" else .45 * low + .55 * reach
            wrist, pole = stand.lerp(floor, part), pole.normalized().lerp(bent.normalized(), part)
            # Le pied gauche avance, le droit recule et se lève sur la pointe.
            ankle = Vector((sign * .135, .055 - .035 * sign - .200 * sign * low, solver.head["foot.l"].z + (.110 * low if side == "r" else 0)))

            def elbow(here, at, wrist=wrist, pole=pole, side=side):
                return f"lowerarm.{side}", bend(here, wrist, upper, lower, pole)[0]

            def hand(here, at, wrist=wrist, side=side):
                return f"wrist.{side}", wrist

            def knee(here, at, ankle=ankle, side=side, sign=sign):
                return f"lowerleg.{side}", bend(here, ankle, thigh, shin, Vector((sign * .30, -1, 0)))[0]

            def foot(here, at, ankle=ankle, side=side):
                return f"foot.{side}", ankle

            aims.update({f"upperarm.{side}": elbow, f"lowerarm.{side}": hand, f"upperleg.{side}": knee, f"lowerleg.{side}": foot})
        basis = solver.solve(turns, aims, hips)
        flat_feet(solver, basis, turns, aims, hips, {"foot.r": 38 * low})
        for bone in armature.pose.bones:
            bone.rotation_mode = "QUATERNION"
            bone.rotation_quaternion = basis[bone.name]
            bone.keyframe_insert("rotation_quaternion", frame=frame)
        root = armature.pose.bones["hips"]
        root.location = up_axis @ hips
        root.keyframe_insert("location", frame=frame)
    actions.append(("Gather", action))
    data.action = None
    for bone in armature.pose.bones:
        bone.matrix_basis.identity()


def flat_feet(solver, basis, turns, aims, hips, raised={}):
    """Les semelles restent à plat, pointes un peu ouvertes (raised : talon levé, en degrés)."""
    above = {}
    for bone in solver.bones:
        parent = above[bone.parent.name] if bone.parent else Matrix.Identity(3)
        rest = solver.rest[bone.name].to_3x3()
        if bone.name in ("foot.l", "foot.r"):
            out = Matrix.Rotation(math.radians(14 if bone.name.endswith("l") else -14), 3, "Z") @ Matrix.Rotation(math.radians(raised.get(bone.name, 0)), 3, "X")
            basis[bone.name] = (rest.inverted() @ parent.inverted() @ out @ rest).to_quaternion()
        above[bone.name] = parent @ rest @ basis[bone.name].to_matrix() @ rest.inverted()
