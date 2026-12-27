"""Allures et gestes des quadrupèdes : chaque espèce a les siens, sur le squelette de loup.

Les clips de Quaternius (loup, cheval, cerf, taureau : CC0) sont lus en rotations depuis le repos et
en trajets de pieds, puis reposés sur notre squelette : le dos et l'encolure reprennent les
rotations, les pattes sont recalculées (cinématique inverse) pour que les pieds restent au sol.

Par-dessus, les gestes que ces bibliothèques n'ont pas (bond, griffes, souffle, queue, hurlement,
trot) sont écrits ici. Le coup porte toujours à la moitié du clip : le jeu cale l'impact dessus.

Repère : mètres, Z en haut, l'avant est -Y, la gauche de la bête est +X. Autour de X, un angle
positif baisse le museau.
"""
import math
import os

import bpy
from mathutils import Matrix, Quaternion, Vector

FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "animations")
FPS = 24
SPINE = ["Back", "Torso", "Torso2", "Torso3", "Neck1", "Neck2", "Neck3", "Head"]
TAIL = [f"Tail{i}" for i in range(1, 9)]
SHOULDERS = [f"{p}Shoulder.{s}" for p in ("Front", "Back") for s in "LR"]
EARS = [f"Ear{i}.{s}" for s in "LR" for i in range(1, 5)]
FEET = [f"{b}.{s}" for s in "LR" for b in ("IKFrontLeg", "FF", "IKBackLeg", "FFB")]
SHANKS = ["BackLowerLeg.L", "BackLowerLeg.R"]
WINGS = ["Wing.L", "Wing.R"]
KEPT = SPINE + WINGS + TAIL + SHOULDERS + EARS + FEET + SHANKS
LEGS = ["F.L", "F.R", "B.L", "B.R"]
NO_TURN = Matrix.Identity(3)
ankle = lambda leg: ("IKFrontLeg." if leg[0] == "F" else "IKBackLeg.") + leg[-1]


def rot(degrees, axis="X"):
    return Matrix.Rotation(math.radians(degrees), 3, axis)


def keys(t, *points):
    """Valeur (nombre ou vecteur) interpolée en douceur entre des couples (moment, valeur)."""
    if t <= points[0][0]:
        return points[0][1]
    for (t0, a), (t1, b) in zip(points, points[1:]):
        if t <= t1:
            u = (t - t0) / (t1 - t0)
            return a + (b - a) * (u * u * (3 - 2 * u))
    return points[-1][1]


def slerp(a, b, u):
    return a.to_quaternion().slerp(b.to_quaternion(), u).to_matrix()


class Pose:
    """Une posture : rotations depuis le repos (repère du monde), déplacement du dos et des pieds."""

    def __init__(self, turn=None, back=None, feet=None):
        self.turn = dict(turn or {})
        self.back = Vector(back or (0, 0, 0))
        self.feet = {leg: Vector((feet or {}).get(leg, (0, 0, 0))) for leg in LEGS}

    def copy(self):
        return Pose(self.turn, self.back, self.feet)

    def of(self, bone):
        return self.turn.get(bone, NO_TURN)

    def mix(self, other, u):
        return Pose({b: slerp(self.of(b), other.of(b), u) for b in set(self.turn) | set(other.turn)}, self.back.lerp(other.back, u),
                    {leg: self.feet[leg].lerp(other.feet[leg], u) for leg in LEGS})

    # Une rotation posée sur un os entraîne tout ce qui le suit ; les pieds, eux, restent où ils sont.
    def tilt(self, bone, degrees, axis="X"):
        if degrees:
            turn = rot(degrees, axis)
            for b in FOLLOW[bone]:
                self.turn[b] = turn @ self.of(b)
        return self

    def neck(self, degrees, axis="X"):
        """Répartit une rotation sur toute l'encolure."""
        for bone in ("Neck1", "Neck2", "Neck3"):
            self.tilt(bone, degrees / 3, axis)
        return self

    def tail(self, degrees, axis="X"):
        for bone in TAIL[:6]:
            self.tilt(bone, degrees / 6, axis)
        return self

    def step(self, leg, move, toe=0):
        """Déplace un pied ; toe : la pointe bascule (positif : elle pend, comme un pied levé)."""
        self.feet[leg] += Vector(move)
        if toe:
            for bone in (ankle(leg), ("FF." if leg[0] == "F" else "FFB.") + leg[-1]):
                self.turn[bone] = rot(toe) @ self.of(bone)
            if leg[0] == "B":
                self.turn["BackLowerLeg." + leg[-1]] = rot(toe * .4) @ self.of("BackLowerLeg." + leg[-1])
        return self

    def mirror(self):
        flip = Matrix.Diagonal((-1, 1, 1))
        other = lambda n: n[:-1] + {"L": "R", "R": "L"}[n[-1]] if n[-2:] in (".L", ".R") else n
        side = lambda v: Vector((-v.x, v.y, v.z))
        return Pose({other(b): flip @ m @ flip for b, m in self.turn.items()}, side(self.back), {other(leg): side(v) for leg, v in self.feet.items()})


FOLLOW = {}
for i, bone in enumerate(SPINE):
    FOLLOW[bone] = SPINE[i:] + EARS + (["FrontShoulder.L", "FrontShoulder.R", *WINGS] if i <= 2 else []) + (["BackShoulder.L", "BackShoulder.R", *TAIL] if i == 0 else [])
for i, bone in enumerate(TAIL):
    FOLLOW[bone] = TAIL[i:]


# ------------------------------------------------------------------ lecture des clips d'origine

def world_rest(armature):
    world = armature.matrix_world
    return {b.name: (Matrix((world @ b.matrix_local).to_3x3().normalized()), world @ b.head_local) for b in armature.data.bones}


def read(source, clips):
    """Clips d'un fichier → listes de Pose, une par image, aux dimensions de la bête d'origine ; plus ses hauteurs de pattes."""
    before, known = set(bpy.data.objects), set(bpy.data.actions)
    bpy.ops.import_scene.gltf(filepath=os.path.join(FOLDER, source))
    new = [o for o in bpy.data.objects if o not in before]
    armature = next(o for o in new if o.type == "ARMATURE")
    armature.animation_data.action = None
    rest, scene, found = world_rest(armature), bpy.context.scene, {}
    tracks = {t.name: t for t in armature.animation_data.nla_tracks}
    for track in tracks.values():
        track.mute = True
    for clip in clips:
        strip = tracks[clip].strips[0]
        armature.animation_data.action = strip.action
        armature.animation_data.action_slot = strip.action.slots[0]
        start, end = strip.action.frame_range
        frames = []
        for frame in range(round(start), round(end) + 1):
            scene.frame_set(frame)
            now = {b.name: armature.matrix_world @ b.matrix for b in armature.pose.bones if b.name in KEPT}
            turn = {n: m.to_3x3().normalized() @ rest[n][0].inverted() for n, m in now.items()}
            for toe, foot in ((f"{a}.{s}", f"{b}.{s}") for s in "LR" for a, b in (("FF", "IKFrontLeg"), ("FFB", "IKBackLeg"))):
                # Nos sabots sont courts : la pointe ne peut pas se replier autant que dans l'original.
                axis, angle = (turn[foot].inverted() @ turn[toe]).to_quaternion().to_axis_angle()
                turn[toe] = turn[foot] @ Quaternion(axis, math.copysign(min(abs(angle), math.radians(20)), angle)).to_matrix()
            frames.append(Pose(turn, now["Back"].translation - rest["Back"][1], {leg: now[ankle(leg)].translation - rest[ankle(leg)][1] for leg in LEGS}))
        found[clip] = frames
    for obj in new:
        bpy.data.objects.remove(obj)
    for action in [a for a in bpy.data.actions if a not in known]:
        bpy.data.actions.remove(action)
    return found, {"F": rest["FrontUpperLeg.L"][1].z, "B": rest["BackLeg.L"][1].z}


def fit(frames, heights, mine):
    """Ramène les déplacements aux dimensions de notre squelette."""
    k = {p: mine[p] / heights[p] for p in "FB"}
    return [Pose(p.turn, p.back * k["B"], {leg: v * k[leg[0]] for leg, v in p.feet.items()}) for p in frames]


def sample(frames, u):
    x = min(max(u, 0), 1) * (len(frames) - 1)
    k = min(int(x), len(frames) - 2)
    return frames[k].mix(frames[k + 1], x - k)


# ------------------------------------------------------------------ pose → squelette

class Writer:
    """Pose les postures sur l'armature et en fait des clips."""

    def __init__(self, armature):
        self.armature = armature
        self.rest = world_rest(armature)
        self.scale = armature.matrix_world.to_scale().x
        self.parent = {b.name: b.parent.name if b.parent else None for b in armature.data.bones}
        self.order = [b.name for b in sorted(armature.data.bones, key=lambda b: len(b.parent_recursive))]
        self.heights = {"F": self.rest["FrontUpperLeg.L"][1].z, "B": self.rest["BackLeg.L"][1].z}
        data = armature.animation_data
        data.action = None
        for track in list(data.nla_tracks):
            data.nla_tracks.remove(track)
        for bone in armature.pose.bones:
            bone.rotation_mode = "QUATERNION"

    def solve(self, pose, poles):
        head = lambda n: self.rest[n][1]
        turn, at = {}, {}
        legs = {}
        for leg in LEGS:
            s = leg[-1]
            legs.update({f"FrontUpperLeg.{s}": None, f"FrontLowerLeg.{s}": None, f"BackLeg.{s}": None, f"BackUpperLeg.{s}": None, f"BackLowerLeg.{s}": None})

        def aim(bone, base, child, target):
            along = base @ (head(child) - head(bone))
            turn[bone] = along.rotation_difference(target - at[bone]).to_matrix() @ base

        for bone in self.order:
            up = self.parent[bone]
            at[bone] = at[up] + turn[up] @ (head(bone) - head(up)) if up else head(bone).copy()
            if bone == "Back":
                at[bone] = at[bone] + pose.back
            if bone.startswith(("IKFrontLeg", "IKBackLeg")):
                at[bone] = head(bone) + pose.feet[bone[2] + "." + bone[-1]]
            if bone not in legs:
                turn[bone] = pose.of(bone) if bone in KEPT else turn[up] if up else NO_TURN
                continue
            side = bone[-1]
            front = bone.startswith("Front")
            foot = ankle(("F." if front else "B.") + side)
            end = head(foot) + pose.feet[("F." if front else "B.") + side]
            top, mid, low = (f"FrontUpperLeg.{side}", f"FrontLowerLeg.{side}", foot) if front else (f"BackLeg.{side}", f"BackUpperLeg.{side}", f"BackLowerLeg.{side}")
            if bone == top:
                # Patte arrière : le canon garde son inclinaison, la cuisse et la jambe font le reste.
                goal = end if front else end - pose.of(low) @ (head(foot) - head(low))
                knee = joint(at[bone], goal, (head(mid) - head(top)).length, (head(low) - head(mid)).length, poles["F" if front else "B"])
                aim(bone, turn[up], mid, knee)
                legs[bone] = goal
            elif bone == mid:
                aim(bone, turn[up], low, legs[top])
            else:
                aim(bone, pose.of(bone), foot, end)
        return turn, at

    def clip(self, name, frames, poles=None, step=1):
        poles = poles or {"F": Vector((0, 1, 0)), "B": Vector((0, -1, 0))}
        action = bpy.data.actions.new(name)
        bones = self.armature.pose.bones
        self.armature.animation_data.action = action
        last, feet = {}, []
        for k, pose in enumerate(frames):
            if k % step and k != len(frames) - 1:
                continue
            turn, at = self.solve(pose, poles)
            feet.append((k, at))
            for bone in self.order:
                up, rest = self.parent[bone], self.rest[bone][0]
                value = (rest.inverted() @ (turn[up].inverted() if up else NO_TURN) @ turn[bone] @ rest).to_quaternion()
                if bone in last and value.dot(last[bone]) < 0:
                    value = -value
                last[bone] = value
                bones[bone].rotation_quaternion = value
                bones[bone].keyframe_insert("rotation_quaternion", frame=k)
                if bone == "Back" or bone.startswith(("IKFrontLeg", "IKBackLeg")):
                    move = pose.back if bone == "Back" else pose.feet[bone[2] + "." + bone[-1]]
                    bones[bone].location = rest.inverted() @ move / self.scale
                    bones[bone].keyframe_insert("location", frame=k)
        self.armature.animation_data.action = None
        track = self.armature.animation_data.nla_tracks.new()
        track.name = name
        track.strips.new(name, 0, action).action_slot = action.slots[0]
        track.mute = True
        if name in ("Walk", "Trot", "Gallop"):
            speeds = sorted((b[1][n].y - a[1][n].y) * FPS / (b[0] - a[0]) for a, b in zip(feet, feet[1:]) for n in map(ankle, LEGS) if a[1][n].z < self.rest[n][1].z + .06 and b[1][n].z < self.rest[n][1].z + .06)
            print(f"ALLURE : {name} {speeds[len(speeds) // 2] if speeds else 0:.2f} m/s à l'échelle 1, {len(frames) / FPS:.2f} s")


def joint(start, end, first, second, pole):
    reach = end - start
    length = min(max(reach.length, abs(first - second) + .001), (first + second) * .9995)
    axis = reach.normalized()
    along = (first * first - second * second + length * length) / (2 * length)
    side = (pole - axis * pole.dot(axis)).normalized()
    return start + axis * along + side * math.sqrt(max(first * first - along * along, 0))


# ------------------------------------------------------------------ gestes écrits

def gesture(seconds, stand, shape):
    """Un geste : shape(pose, t) modifie la posture debout ; t va de 0 à 1, le coup porte à 0,5."""
    count = round(seconds * FPS)
    frames = []
    for k in range(count + 1):
        pose = stand.copy()
        shape(pose, k / count)
        frames.append(pose)
    return frames


def bite(p, t):
    """Il se ramasse, se détend de tout son long, mord et tire d'un coup de tête."""
    p.back += keys(t, (0, Vector((0, 0, 0))), (.28, Vector((0, .30, -.16))), (.38, Vector((0, .26, -.18))), (.5, Vector((0, -.62, -.10))), (.62, Vector((0, -.50, -.14))), (.80, Vector((0, .10, -.02))), (1, Vector((0, 0, 0))))
    p.tilt("Back", keys(t, (0, 0), (.32, 7), (.5, -3), (.62, 6), (1, 0)))
    p.neck(keys(t, (0, 0), (.32, -26), (.46, 8), (.5, 24), (.62, 30), (.78, -4), (1, 0)))
    p.tilt("Head", keys(t, (0, 0), (.32, 18), (.44, -22), (.5, 16), (.62, 10), (1, 0)))
    if .52 < t < .80:  # il secoue ce qu'il tient
        p.neck(math.sin((t - .52) / .28 * math.tau * 1.5) * 15 * math.sin((t - .52) / .28 * math.pi), "Z")
    for leg, a, b in (("F.L", .34, .48), ("F.R", .38, .50)):
        p.step(leg, keys(t, (a, Vector((0, 0, 0))), (b, Vector((0, -.52, 0))), (.70, Vector((0, -.52, 0))), (.88, Vector((0, 0, 0)))) + Vector((0, 0, .24 * hop(t, a, b) + .12 * hop(t, .70, .88))), 35 * hop(t, a, b))
    p.tail(keys(t, (0, 0), (.32, 24), (.5, -26), (1, 0)))


def hop(t, a, b):
    return math.sin((t - a) / (b - a) * math.pi) if a < t < b else 0


def pounce(p, t, height=.62, far=.95):
    """Le bond : tapi, en l'air pattes tendues, les deux griffes tombent ensemble, puis il recule."""
    p.back += keys(t, (0, Vector((0, 0, 0))), (.22, Vector((0, .34, -.40))), (.30, Vector((0, .36, -.44))), (.42, Vector((0, -far * .62, height))), (.5, Vector((0, -far, .08))), (.60, Vector((0, -far * .98, -.26))), (.72, Vector((0, -far * .7, .02))), (.90, Vector((0, 0, 0))))
    p.tilt("Back", keys(t, (0, 0), (.24, 8), (.36, -30), (.44, -10), (.5, 16), (.62, 6), (.8, 0)))
    p.neck(keys(t, (0, 0), (.26, -16), (.40, -6), (.5, 26), (.62, 16), (.8, 0)))
    p.tilt("Head", keys(t, (0, 0), (.26, 12), (.42, -16), (.5, 14), (.7, 0)))
    for leg in LEGS:
        lead = .02 if leg.endswith("R") else 0
        if leg[0] == "F":
            path = ((.27 + lead, Vector((0, 0, 0))), (.40 + lead, Vector((0, -far - .42, height * 1.45))), (.5, Vector((0, -far - .32, 0))), (.66, Vector((0, -far - .32, 0))), (.84 + lead, Vector((0, 0, 0))))
            p.step(leg, keys(t, *path) + Vector((0, 0, .16 * hop(t, .66, .84 + lead))), 45 * hop(t, .27, .46))
        else:
            path = ((.33 + lead, Vector((0, 0, 0))), (.44 + lead, Vector((0, -far * .40, height * .9))), (.53 + lead, Vector((0, -far * .86, 0))), (.70, Vector((0, -far * .86, 0))), (.90 + lead, Vector((0, 0, 0))))
            p.step(leg, keys(t, *path) + Vector((0, 0, .14 * hop(t, .70, .90 + lead))), 55 * hop(t, .33, .53))
    p.tail(keys(t, (0, 0), (.26, 20), (.42, -40), (.55, 20), (1, 0)))


def claw(p, t, wide=1.0):
    """Un coup de patte large, tout le poids porté sur l'autre épaule."""
    p.back += keys(t, (0, Vector((0, 0, 0))), (.30, Vector((.10, .20, -.02))), (.5, Vector((.05, -.34, -.12))), (.64, Vector((.05, -.28, -.12))), (1, Vector((0, 0, 0))))
    p.tilt("Back", keys(t, (0, 0), (.32, -13), (.5, 4), (.64, 5), (1, 0)))
    p.tilt("Torso2", keys(t, (0, 0), (.34, -16), (.5, 17), (.62, 20), (1, 0)), "Z")
    p.tilt("Torso2", keys(t, (0, 0), (.34, -9), (.5, 8), (1, 0)), "Y")
    p.neck(keys(t, (0, 0), (.32, -10), (.5, 12), (1, 0)))
    p.neck(keys(t, (0, 0), (.34, 14), (.56, -14), (1, 0)), "Z")
    w = wide
    p.step("F.R", keys(t, (.06, Vector((0, 0, 0))), (.30, Vector((-.34 * w, .02, 1.02 * w))), (.38, Vector((-.46 * w, -.16, 1.14 * w))), (.5, Vector((.16, -.80 * w, .52))), (.60, Vector((.52 * w, -.56 * w, .20))), (.78, Vector((.10, -.16, .02))), (.92, Vector((0, 0, 0)))),
           keys(t, (.06, 0), (.30, 60), (.42, -25), (.5, -10), (.62, 30), (.80, 0)))
    p.step("F.L", keys(t, (.36, Vector((0, 0, 0))), (.46, Vector((.05, -.26, 0))), (.72, Vector((.05, -.26, 0))), (.92, Vector((0, 0, 0)))) + Vector((0, 0, .10 * hop(t, .36, .46) + .10 * hop(t, .72, .92))))
    p.tail(keys(t, (0, 0), (.34, 30), (.56, -34), (1, 0)), "Z")


def howl(p, t):
    """Assis sur l'arrière, le cou monte vers le ciel, la gorge tremble."""
    up = keys(t, (0, 0), (.16, -.25), (.42, 1), (.80, 1), (1, 0))
    shake = math.sin(t * 90) * 1.2 * keys(t, (.38, 0), (.48, 1), (.76, 1), (.84, 0))
    p.back += Vector((0, .20, -.52)) * max(0, up)
    p.tilt("Back", -23 * up)
    p.neck(-46 * up + shake)
    p.tilt("Head", -26 * up + shake)
    p.neck(9 * math.sin(t * math.tau) * max(0, up), "Z")
    p.tail(-22 * up)


def rear_up(p, up, wave=0.0):
    """Dressé sur l'arrière-train : up de 0 (à quatre pattes) à 1 (debout)."""
    p.back += Vector((0, .42, .10)) * up
    p.tilt("Back", -50 * up)
    p.tilt("Torso2", -8 * up)
    p.neck(26 * up)
    p.tilt("Head", 16 * up)
    for leg, s in (("F.L", 1), ("F.R", -1)):
        p.step(leg, Vector((s * .16, .20 + .05 * wave * s, 1.42 + .10 * wave * s)) * up, 55 * up)
    for leg, s in (("B.L", 1), ("B.R", -1)):
        p.step(leg, Vector((s * .10, 0, 0)) * up)


def roar(p, t):
    """L'ours se dresse de toute sa taille, balance la tête et rugit."""
    up = keys(t, (0, 0), (.10, -.10), (.40, 1), (.78, 1), (1, 0))
    rear_up(p, up, math.sin(t * math.tau * 2))
    loud = keys(t, (.36, 0), (.48, 1), (.72, 1), (.84, 0))
    p.tilt("Head", -34 * loud + 3 * math.sin(t * 80) * loud)
    p.neck(20 * math.sin((t - .42) * math.tau * 1.6) * loud, "Z")


def maul(p, t):
    """Dressé, puis tout le poids retombe sur les deux pattes avant."""
    up = keys(t, (0, 0), (.08, -.08), (.34, 1), (.40, 1), (.5, 0))
    rear_up(p, up)
    p.back += keys(t, (.40, Vector((0, 0, 0))), (.5, Vector((0, -.46, -.24))), (.62, Vector((0, -.42, -.22))), (1, Vector((0, 0, 0))))
    p.tilt("Back", keys(t, (.42, 0), (.5, 9), (.64, 7), (1, 0)))
    p.neck(keys(t, (.42, 0), (.5, 22), (.66, 16), (1, 0)))
    for leg in ("F.L", "F.R"):
        p.step(leg, keys(t, (.40, Vector((0, 0, 0))), (.5, Vector((0, -.62, 0))), (.72, Vector((0, -.62, 0))), (.90, Vector((0, 0, 0)))) + Vector((0, 0, .14 * hop(t, .72, .90))))


def gore(p, t):
    """Boutoir : la tête plonge, puis relève tout d'un coup sec."""
    p.back += keys(t, (0, Vector((0, 0, 0))), (.32, Vector((0, .24, -.10))), (.46, Vector((0, -.38, -.16))), (.54, Vector((0, -.46, .04))), (.70, Vector((0, -.30, 0))), (1, Vector((0, 0, 0))))
    p.tilt("Back", keys(t, (0, 0), (.34, 8), (.46, 9), (.55, -12), (.72, -4), (1, 0)))
    p.neck(keys(t, (0, 0), (.34, 24), (.45, 30), (.55, -34), (.70, -20), (1, 0)))
    p.tilt("Head", keys(t, (0, 0), (.34, 12), (.45, 18), (.55, -26), (.70, -12), (1, 0)))
    p.neck(keys(t, (.42, 0), (.55, 14), (.74, 6), (1, 0)), "Z")
    for leg, a in (("F.L", .34), ("F.R", .38)):
        p.step(leg, keys(t, (a, Vector((0, 0, 0))), (a + .11, Vector((0, -.42, 0))), (.72, Vector((0, -.42, 0))), (.92, Vector((0, 0, 0)))) + Vector((0, 0, .16 * hop(t, a, a + .11) + .12 * hop(t, .72, .92))), 35 * hop(t, a, a + .11))


def triple(p, t):
    """Trois gueules, trois coups : gauche, droite, puis au milieu."""
    p.back += keys(t, (0, Vector((0, 0, 0))), (.18, Vector((0, .22, -.12))), (.28, Vector((.08, -.30, -.10))), (.38, Vector((-.08, -.22, -.08))), (.5, Vector((0, -.62, -.14))), (.64, Vector((0, -.52, -.12))), (1, Vector((0, 0, 0))))
    p.neck(keys(t, (0, 0), (.18, -20), (.27, 14), (.33, -8), (.39, 14), (.44, -14), (.5, 28), (.66, 20), (1, 0)))
    p.tilt("Torso2", keys(t, (0, 0), (.27, 14), (.39, -14), (.5, 0)), "Z")
    p.neck(keys(t, (.18, 0), (.27, 16), (.39, -16), (.5, 0)), "Z")
    p.tilt("Head", keys(t, (0, 0), (.44, -14), (.5, 16), (.7, 0)))
    for leg, a in (("F.L", .22), ("F.R", .36)):
        p.step(leg, keys(t, (a, Vector((0, 0, 0))), (a + .10, Vector((0, -.46, 0))), (.72, Vector((0, -.46, 0))), (.90, Vector((0, 0, 0)))) + Vector((0, 0, .18 * hop(t, a, a + .10) + .12 * hop(t, .72, .90))), 30 * hop(t, a, a + .10))


def breath(p, t):
    """L'encolure se ramène en arrière, la poitrine se gonfle, puis le jet balaie de droite à gauche."""
    draw = keys(t, (0, 0), (.34, 1), (.42, 1), (.5, 0))
    push = keys(t, (.42, 0), (.5, 1), (.82, 1), (1, 0))
    p.back += Vector((0, .30, .04)) * draw + Vector((0, -.30, -.16)) * push
    p.tilt("Back", -9 * draw + 5 * push)
    p.neck(-34 * draw + 44 * push)
    p.tilt("Head", 30 * draw - 34 * push + math.sin(t * 70) * 1.2 * push)
    sweep = keys(t, (.42, 0), (.50, -24), (.80, 26), (1, 0))
    p.neck(sweep, "Z")
    p.tilt("Head", sweep * .3, "Z")
    for leg, s in (("F.L", 1), ("F.R", -1)):
        p.step(leg, Vector((s * .14, -.14, 0)) * push + Vector((0, 0, .12 * hop(t, .42, .5))))
    p.tail(-16 * draw + 14 * push)


def tail_sweep(p, t):
    """Tout l'arrière-train pivote sur les pattes avant et la queue fauche."""
    swing = keys(t, (0, 0), (.30, -.55), (.38, -.6), (.5, 1), (.64, 1.15), (.90, 0))
    turn = 46 * swing
    pivot = Vector((0, -.95, 0))
    for leg in ("B.L", "B.R"):
        rest = REST_FEET[leg]
        moved = pivot + rot(turn, "Z") @ (rest - pivot)
        p.step(leg, Vector((moved.x - rest.x, moved.y - rest.y, .16 * (hop(t, .06, .28) + hop(t, .39, .54) + hop(t, .66, .90)))))
        for b in (ankle(leg), "FFB." + leg[-1], "BackLowerLeg." + leg[-1]):
            p.turn[b] = rot(turn, "Z") @ p.of(b)
    moved = pivot + rot(turn, "Z") @ (REST_BACK - pivot)
    p.back += Vector((moved.x - REST_BACK.x, moved.y - REST_BACK.y, -.12 * abs(swing)))
    p.tilt("Back", turn, "Z")
    p.neck(-turn * 1.0, "Z")
    p.tail(keys(t, (0, 0), (.36, -60), (.44, -80), (.54, 95), (.68, 70), (1, 0)), "Z")
    p.tail(keys(t, (0, 0), (.36, -18), (.5, 14), (1, 0)))


REST_FEET, REST_BACK = {}, Vector()


def charge(run, walk):
    """Il gratte le sol, fonce tête basse, percute, puis revient au pas."""
    def shape(p, t):
        base = p.copy()
        if .24 < t < .52:
            run_pose = sample(run, ((t - .24) / .26 * 2) % 1)
            weight = keys(t, (.24, 0), (.30, 1), (.48, 1), (.52, 0))
            mixed = base.mix(run_pose, weight)
            p.turn, p.back, p.feet = mixed.turn, mixed.back, mixed.feet
        elif .62 < t < .97:
            back = sample(walk, 1 - ((t - .62) / .35 * 2) % 1)
            mixed = base.mix(back, keys(t, (.62, 0), (.68, 1), (.90, 1), (.97, 0)))
            p.turn, p.back, p.feet = mixed.turn, mixed.back, mixed.feet
        go = keys(t, (.20, 0.0), (.27, .12), (.5, -1.35), (.62, -1.35), (.95, 0.0))
        p.back += Vector((0, go, 0))
        for leg in LEGS:
            p.step(leg, (0, go, 0))
        for a, b in ((.03, .11), (.11, .19)):  # il gratte
            p.step("F.R", Vector((0, .22 * hop(t, a, b), .26 * hop(t, a, b))), 40 * hop(t, a, b))
        p.neck(keys(t, (0, 0), (.14, 26), (.46, 26), (.54, -30), (.70, -4), (1, 0)))
        p.tilt("Head", keys(t, (0, 0), (.14, 10), (.46, 12), (.54, -22), (.70, 0), (1, 0)))
        p.tilt("Back", keys(t, (.44, 0), (.54, -9), (.70, 0)))
    return shape


def trot(stand, seconds, stride, lift, bounce, heavy=0.0):
    """Trot : les pattes vont par deux en diagonale, avec un temps suspendu entre les appuis."""
    count, stance, frames = round(seconds * FPS), .46, []
    for k in range(count + 1):
        t = k / count
        p = stand.copy()
        wave = math.cos(math.tau * 2 * (t - stance / 2))
        p.back += Vector((0, 0, -.03 - bounce * wave))
        p.tilt("Back", 1.2 * math.sin(math.tau * 2 * t))
        p.tilt("Torso2", (2.5 + heavy) * math.sin(math.tau * t), "Z")
        p.tilt("Back", (1.5 + heavy) * math.sin(math.tau * t), "Y")
        p.neck(-6 + 2.5 * math.sin(math.tau * 2 * t + .6))
        p.tilt("Head", 6 - 2 * math.sin(math.tau * 2 * t + .2))
        p.tail(-14 + 6 * math.sin(math.tau * 2 * t))
        p.tail(6 * math.sin(math.tau * t), "Z")
        for leg, shift in (("F.L", 0), ("B.R", .015), ("F.R", .5), ("B.L", .515)):
            u = (t - shift) % 1
            if u < stance:
                move, toe = Vector((0, -stride / 2 + stride * u / stance, 0)), 0
            else:
                v = (u - stance) / (1 - stance)
                s = v * v * (3 - 2 * v)
                move = Vector((0, stride / 2 - stride * s, lift * math.sin(math.pi * v ** .8) * (1 if leg[0] == "F" else .8)))
                toe = (75 if leg[0] == "F" else 55) * math.sin(math.pi * v ** .7)
            p.step(leg, move, toe)
        frames.append(p)
    return frames


# ------------------------------------------------------------------ les espèces

def winged(frames, beat, calm):
    """Ailes du dragon : elles suivent le dos ; beat(t) donne leur ouverture, en degrés."""
    out = []
    for k, pose in enumerate(frames):
        t, p = k / (len(frames) - 1), pose.copy()
        for wing, side in (("Wing.L", 1), ("Wing.R", -1)):
            p.turn[wing] = p.of("Torso2") @ rot(side * beat(t), "Y") @ rot(-side * beat(t) * .45, "Z")
        for b in TAIL:  # la queue du taureau pend ; celle du dragon prolonge le dos
            p.turn[b] = slerp(p.of("Back"), p.of(b), 1 - calm)
        out.append(p)
    return out


# Clip → ouverture des ailes au fil du clip.
WING_BEATS = {
    "Idle": lambda t: 4 + 4 * math.sin(math.tau * t), "Idle_2": lambda t: keys(t, (0, 4), (.30, 4), (.45, 44), (.62, 40), (.80, 4), (1, 4)),
    "Walk": lambda t: 5 + 3 * math.sin(math.tau * 2 * t), "Trot": lambda t: 14 + 6 * math.sin(math.tau * 2 * t), "Gallop": lambda t: 34 + 20 * math.sin(math.tau * t),
    "Bite": lambda t: keys(t, (0, 4), (.32, 30), (.5, 12), (1, 4)), "Claw": lambda t: keys(t, (0, 4), (.34, 40), (.5, 20), (1, 4)),
    "Breath": lambda t: keys(t, (0, 4), (.36, 50), (.5, 26), (.82, 30), (1, 4)), "Tail_Sweep": lambda t: keys(t, (0, 4), (.36, 24), (.5, 48), (.68, 40), (1, 4)),
    "Roar": lambda t: keys(t, (0, 4), (.18, 0), (.42, 62), (.56, 48), (.70, 62), (.80, 56), (1, 4)), "Death": lambda t: keys(t, (0, 4), (.35, 40), (.7, 20), (1, 14)),
}


def paced(frames, factor):
    """Même mouvement, plus lent (facteur > 1) ou plus vif."""
    count = max(2, round((len(frames) - 1) * factor))
    return [sample(frames, k / count) for k in range(count + 1)]


def swayed(frames, roll, dip):
    """Démarche pesante : l'épaule qui porte s'enfonce, la tête balance bas."""
    out = []
    for k, pose in enumerate(frames):
        t = k / (len(frames) - 1)
        p = pose.copy()
        p.tilt("Back", roll * math.sin(math.tau * t), "Y")
        p.tilt("Torso2", roll * .9 * math.sin(math.tau * t + .8), "Z")
        p.neck(dip + 3 * math.sin(math.tau * 2 * t))
        p.neck(-roll * 1.3 * math.sin(math.tau * t + .8), "Z")
        out.append(p)
    return out


def struck(frames, amount=1.5):
    """Coup reçu, plus marqué que l'original."""
    out = []
    for k, pose in enumerate(frames):
        t = k / (len(frames) - 1)
        p = pose.copy()
        jolt = keys(t, (0, 0), (.16, 1), (.34, .7), (1, 0)) * amount
        p.back += Vector((-.10, .16, -.12)) * jolt
        p.tilt("Back", -4 * jolt)
        p.tilt("Torso2", 6 * jolt, "Z")
        p.neck(10 * jolt, "Z")
        out.append(p)
    return out


COMMON = {"Idle": "Idle", "Idle_2": "Idle_2", "Walk": "Walk", "Gallop": "Gallop", "Gallop_Jump": "Gallop_Jump", "Eating": "Eating", "Death": "Death", "Idle_HitReact_Left": "Idle_HitReact_Left"}
# Espèce → source, clips repris (nom chez nous : nom d'origine), gestes écrits (nom : (secondes, forme)).
SPECIES = {
    "loup": dict(source="loup.glb", take={**COMMON, "Attack": "Attack", "Idle_2_HeadLow": "Idle_2_HeadLow"}, trot=(.58, .95, .24, .035),
                 write={"Bite": (.96, bite), "Pounce": (1.25, pounce), "Claw": (.92, claw), "Howl": (2.4, howl)}),
    "molosse": dict(source="loup.glb", take={**COMMON, "Attack": "Attack", "Idle_2_HeadLow": "Idle_2_HeadLow"}, trot=(.70, .95, .20, .030, 1.5), sway=(1.5, 4), slow=1.15,
                    write={"Bite": (1.10, bite), "Pounce": (1.35, pounce), "Triple_Bite": (1.50, triple), "Howl": (2.4, howl), "Breath": (1.9, breath), "Claw": (1.0, claw)}),
    "ours": dict(source="taureau.glb", take={**COMMON, "Attack": "Attack_Headbutt", "Idle_2_HeadLow": "Idle_Headlow"}, trot=(.72, .85, .16, .030, 3), sway=(4, 6), slow=1.12,
                 write={"Claw": (1.05, lambda p, t: claw(p, t, 1.15)), "Maul": (1.55, maul), "Roar": (2.3, roar), "Bite": (1.05, bite)}),
    "sanglier": dict(source="taureau.glb", take={**COMMON, "Attack": "Attack_Headbutt", "Idle_2_HeadLow": "Idle_Headlow"}, trot=(.44, .62, .16, .025, 1), sway=(2, 4), slow=.85,
                     write={"Gore": (.95, gore), "Charge": (1.75, None)}),
    "cerf": dict(source="cerf.glb", take={**COMMON, "Attack": "Attack_Headbutt", "Kick": "Attack_Kick", "Idle_2_HeadLow": "Idle_Headlow"}, trot=(.62, 1.15, .36, .060), write={"Gore": (1.0, gore)}),
    "cheval": dict(source="cheval.glb", take={**COMMON, "Attack": "Attack_Headbutt", "Kick": "Attack_Kick", "Paw": "Idle_Headlow"}, trot=(.66, 1.20, .34, .050), write={}),
    "dragon": dict(source="taureau.glb", take={**COMMON, "Attack": "Attack_Headbutt", "Idle_2_HeadLow": "Idle_Headlow"}, trot=(.90, .95, .20, .035, 3), sway=(3.5, 0), slow=1.35,
                   write={"Bite": (1.20, bite), "Claw": (1.15, claw), "Breath": (2.2, breath), "Tail_Sweep": (1.5, tail_sweep), "Roar": (2.4, howl)}),
}
OF = {"loup_alpha": "loup", "loup_croc_de_fer": "loup", "loup_maigre": "loup", "traqueur_griffe_lame": "loup", "chacal_failles": "loup", "molosse_ombre": "molosse", "molosse_trois_tetes": "molosse",
      "ours_brume": "ours", "ours_glace": "ours", "cerf_brume": "cerf", "dragon_ancien": "dragon",
      "sanglier_souche": "sanglier", "vieille_racine": "sanglier", "belier_cornebloc": "sanglier", "cornefoudre": "sanglier", "ours_miel": "ours"}
# Encolure dressée : les articulations se placent dans le cou du modèle, pas dans celui du loup.
# Antérieurs de cheval et de cerf : une colonne droite, le genou à mi-hauteur (celui du loup est un coude).
COLUMN = {"FrontUpperLeg.L": (.25, -.90, 1.52), "FrontLowerLeg.L": (.30, -.955, .80), "IKFrontLeg.L": (.32, -.98, .22), "FF.L": (.33, -1.08, .07)}
JOINTS = {
    "cheval": {**COLUMN, "Neck1": (0, -1.02, 1.95), "Neck2": (0, -1.22, 2.24), "Neck3": (0, -1.38, 2.56), "Head": (0, -1.50, 2.90)},
    "cerf": {**COLUMN, "Neck1": (0, -1.04, 2.02), "Neck2": (0, -1.22, 2.30), "Neck3": (0, -1.38, 2.60), "Head": (0, -1.47, 2.90)},
    "dragon": {"Wing.L": (.42, -.52, 2.18), "Neck1": (0, -1.12, 1.98), "Neck2": (0, -1.32, 2.30), "Neck3": (0, -1.44, 2.66), "Head": (0, -1.68, 3.06)},
}


def place_joints(armature, joints):
    """Déplace des articulations sans changer l'orientation des os ; ce qui les suit ne bouge pas."""
    inverse = armature.matrix_world.inverted()
    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode="EDIT")
    joints = {**joints, **{n[:-1] + "R": (-x, y, z) for n, (x, y, z) in joints.items() if n.endswith(".L")}}
    for name, at in joints.items():
        bone = armature.data.edit_bones.get(name)
        if bone is None:  # les ailes, que le loup n'a pas
            bone, up = armature.data.edit_bones.new(name), armature.data.edit_bones["Torso2"]
            bone.tail = up.tail - up.head
            bone.parent = up
        direction = bone.tail - bone.head
        bone.use_connect = False
        bone.head = inverse @ Vector(at)
        bone.tail = bone.head + direction
    bpy.ops.object.mode_set(mode="OBJECT")


def animate(armature, name):
    """Remplace les clips du squelette de loup par ceux de l'espèce."""
    kind = OF.get(name, name)
    species = SPECIES[kind]
    bpy.context.scene.render.fps = FPS
    if kind in JOINTS:
        place_joints(armature, JOINTS[kind])
    writer = Writer(armature)
    REST_BACK.xyz = writer.rest["Back"][1]
    REST_FEET.update({leg: writer.rest[ankle(leg)][1].copy() for leg in LEGS})
    raw, heights = read(species["source"], set(species["take"].values()))
    clips = {mine: fit(raw[theirs], heights, writer.heights) for mine, theirs in species["take"].items()}
    # Cheval, cerf : le genou avant plie vers l'avant. Loup : le coude pointe vers l'arrière.
    hoofed = kind in ("cheval", "cerf")
    poles = {"F": Vector((0, -1 if hoofed else 1, 0)), "B": Vector((0, -1, 0))}
    if "slow" in species:
        for clip in ("Walk", "Gallop"):
            clips[clip] = paced(clips[clip], species["slow"])
    if "sway" in species:
        clips["Walk"] = swayed(clips["Walk"], *species["sway"])
    stand = clips["Idle"][0]
    clips["Trot"] = trot(stand, *species["trot"])
    clips["Idle_HitReact_Left"] = struck(clips["Idle_HitReact_Left"])
    clips["Idle_HitReact_Right"] = [p.mirror() for p in clips["Idle_HitReact_Left"]]
    clips["Death_B"] = [p.mirror() for p in clips["Death"]]
    for clip, (seconds, shape) in species["write"].items():
        clips[clip] = gesture(seconds, stand, shape or charge(clips["Gallop"], clips["Walk"]))
    if kind == "dragon":
        taken = set(species["take"]) - {"Idle", "Idle_2"}
        clips["Death_B"] = clips["Death"]
        for clip in clips:
            beat = WING_BEATS.get(clip.replace("Death_B", "Death"), lambda t: keys(t, (0, 4), (.4, 26), (1, 4)))
            clips[clip] = winged(clips[clip], beat, .75 if clip in taken or clip.startswith(("Idle", "Death")) else 0)
        clips["Death_B"] = [p.mirror() for p in clips["Death"]]
    for clip, frames in clips.items():
        writer.clip(clip, frames, poles, 2 if len(frames) > 60 else 1)
