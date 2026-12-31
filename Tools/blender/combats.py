"""Gestes de combat des personnages et démarches des monstres à deux jambes.

Deux sources :
- l'Universal Animation Library (Quaternius, CC0), dont on transfère les coups d'épée, de poing, de bouclier,
  les chutes et les revenants (même méthode que allures.py : chaque os reprend la rotation de son équivalent) ;
- des gestes écrits ici, posés par les poignets, les pieds et le bassin (l'arc, la magie, les armes à deux
  mains, les brutes…) : le reste du corps s'en déduit.

Règle du jeu : le coup porte à la moitié du clip. Chaque geste est recalé pour cela : on arme assez
lentement pour être lisible (il faut pouvoir parer), le coup part à pleine vitesse, puis on revient en garde.

Repère : Z en haut, l'avant est -Y, la gauche du personnage est +X. Arme au repos : la lame pointe vers -Y.
"""
import math
import os

import bpy
from mathutils import Matrix, Quaternion, Vector

from allures import BONES

FPS = 24
I3 = Matrix.Identity(3)
OURS = list(BONES)
PELVIS_A = {"pelvis": "DEF-hips", "spine_02": "DEF-spine.002", "spine_03": "DEF-spine.003", "Head": "DEF-head"}
for s in "lr":
    S = s.upper()
    PELVIS_A.update({f"upperarm_{s}": f"DEF-upper_arm.{S}", f"lowerarm_{s}": f"DEF-forearm.{S}", f"hand_{s}": f"DEF-hand.{S}", f"thigh_{s}": f"DEF-thigh.{S}",
                     f"calf_{s}": f"DEF-shin.{S}", f"foot_{s}": f"DEF-foot.{S}", f"ball_{s}": f"DEF-toe.{S}"})
LIBRARIES = {"Universal_Combat_A.glb": PELVIS_A, "Universal_Combat_B.glb": {n: n for n in PELVIS_A}}


def rot(degrees, axis="X"):
    return Matrix.Rotation(math.radians(degrees), 3, axis)


def slerp(a, b, u):
    return a.to_quaternion().slerp(b.to_quaternion(), u).to_matrix()


def bend(start, end, first, second, pole):
    """Coude ou genou pour relier start à end."""
    reach = end - start
    length = min(max(reach.length, abs(first - second) + .001), (first + second) * .9985)
    axis = reach.normalized()
    along = (first * first - second * second + length * length) / (2 * length)
    side = pole - axis * pole.dot(axis)
    side = side.normalized() if side.length > 1e-4 else Vector((0, -1, 0))
    return start + axis * along + side * math.sqrt(max(first * first - along * along, 0)), start + axis * length


class Frame:
    """Une image : rotation de chaque os depuis le repos (repère du monde) et déplacement du bassin."""

    def __init__(self, turn, hips):
        self.turn, self.hips = turn, Vector(hips)

    def copy(self):
        return Frame(dict(self.turn), self.hips)

    def mix(self, other, u):
        return Frame({b: slerp(self.turn[b], other.turn[b], u) for b in OURS}, self.hips.lerp(other.hips, u))

    def mirror(self):
        flip = Matrix.Diagonal((-1, 1, 1))
        other = lambda n: n[:-1] + {"l": "r", "r": "l"}[n[-1]] if n[-2:] in (".l", ".r") else n
        return Frame({other(b): flip @ m @ flip for b, m in self.turn.items()}, (-self.hips.x, self.hips.y, self.hips.z))

    def lean(self, degrees, axis="X", parts=("spine", "chest", "head"), share=(.45, 1, .55)):
        """Incline le buste ; les bras suivent."""
        for part, k in zip(parts, share):
            self.turn[part] = rot(degrees * k, axis) @ self.turn[part]
        for b in OURS:
            if b.startswith(("upperarm", "lowerarm", "wrist", "hand")):
                self.turn[b] = rot(degrees, axis) @ self.turn[b]
        return self


class Body:
    """Notre squelette : positions des os d'une image, et placement des poignets et des pieds."""

    def __init__(self, armature):
        self.armature = armature
        self.bones = sorted(armature.data.bones, key=lambda b: len(b.parent_recursive))
        self.rest = {b.name: b.matrix_local.copy() for b in self.bones}
        self.head = {b.name: b.head_local.copy() for b in self.bones}
        self.up = {b.name: b.parent.name if b.parent else None for b in self.bones}
        gap = lambda a, b: (self.head[b] - self.head[a]).length
        self.arm = gap("upperarm.l", "lowerarm.l"), gap("lowerarm.l", "wrist.l")
        self.leg = gap("upperleg.l", "lowerleg.l"), gap("lowerleg.l", "foot.l")
        self.floor = self.head["foot.l"].z

    def solve(self, frame):
        turn, at = {}, {}
        for bone in self.bones:
            name, up = bone.name, self.up[bone.name]
            at[name] = at[up] + turn[up] @ (self.head[name] - self.head[up]) if up else self.head[name].copy()
            if name == "hips":
                at[name] = at[name] + frame.hips
            turn[name] = frame.turn[name] if name in frame.turn else turn[up] if up else I3
        return turn, at

    def _aim(self, frame, bone, child, base, start, target):
        along = base @ (self.head[child] - self.head[bone])
        frame.turn[bone] = along.rotation_difference(target - start).to_matrix() @ base

    def reach(self, frame, side, wrist, pole, hand=None):
        """Pose le poignet ; hand : orientation voulue de la main (sinon elle prolonge l'avant-bras)."""
        turn, at = self.solve(frame)
        a, b, c = f"upperarm.{side}", f"lowerarm.{side}", f"wrist.{side}"
        elbow, end = bend(at[a], wrist, *self.arm, pole)
        self._aim(frame, a, b, turn[self.up[a]], at[a], elbow)
        self._aim(frame, b, c, frame.turn[a], elbow, end)
        if hand is not None:  # la moitié du vrillage passe dans l'avant-bras, sinon la peau du poignet se tord
            lower = frame.turn[b]
            twist = (hand @ lower.inverted()).to_quaternion()
            axis = (end - elbow).normalized()
            along = Vector((twist.x, twist.y, twist.z)).dot(axis)
            angle = 2 * math.atan2(along, twist.w)
            angle = (angle + math.pi) % math.tau - math.pi
            frame.turn[b] = Matrix.Rotation(angle * .5, 3, axis) @ lower
        frame.turn[c] = hand if hand is not None else frame.turn[b].copy()
        frame.turn[f"hand.{side}"] = frame.turn[c].copy()

    def plant(self, frame, side, ankle, pole, toe=None):
        turn, at = self.solve(frame)
        a, b, c = f"upperleg.{side}", f"lowerleg.{side}", f"foot.{side}"
        knee, end = bend(at[a], ankle, *self.leg, pole)
        self._aim(frame, a, b, turn[self.up[a]], at[a], knee)
        self._aim(frame, b, c, frame.turn[a], knee, end)
        if toe is not None:
            frame.turn[c] = toe
            frame.turn[f"toes.{side}"] = toe.copy()

    def hand(self, side, blade, fingers):
        """Orientation d'une main dont l'arme pointe vers blade et les doigts à peu près vers fingers."""
        blade = Vector(blade).normalized()
        fingers = Vector(fingers)
        fingers = (fingers - blade * fingers.dot(blade)).normalized()
        out = fingers if side == "l" else -fingers  # où va l'axe X du repos
        back = -blade  # où va l'axe Y
        return Matrix((out, back, out.cross(back))).transposed()

    def blade_of(self, frame, side="r"):
        return frame.turn[f"wrist.{side}"] @ Vector((0, -1, 0))

    def seat(self, frames, floor=True):
        """Le pied le plus bas du clip touche le sol ; aucun ne passe dessous."""
        lows = []
        for frame in frames:
            _, at = self.solve(frame)
            lows.append(min(at[f"{p}.{s}"].z - self.head[f"{p}.{s}"].z for p in ("foot", "toes") for s in "lr"))
        sink = min(lows)
        for frame in frames:
            frame.hips.z -= sink
        return frames


# ------------------------------------------------------------------ lecture des bibliothèques

def read(folder, body):
    found, scene = {}, bpy.context.scene
    for source, names in LIBRARIES.items():
        before, known = set(bpy.data.objects), set(bpy.data.actions)
        bpy.ops.import_scene.gltf(filepath=os.path.join(folder, source))
        new = [o for o in bpy.data.objects if o not in before]
        armature = next(o for o in new if o.type == "ARMATURE")
        data = armature.animation_data
        data.action = None
        tracks = {t.name: t for t in data.nla_tracks}
        for track in tracks.values():
            track.mute = True

        def poses(clip):
            strip = tracks[clip].strips[0]
            data.action = strip.action
            data.action_slot = strip.action.slots[0]
            start, end = strip.action.frame_range
            for frame in range(math.floor(start), math.ceil(end) + 1):
                scene.frame_set(frame)
                yield {n: armature.matrix_world @ armature.pose.bones[b].matrix for n, b in names.items()}
        rest = next(poses("A_TPose"))
        ratio = body.head["foot.l"].z - body.head["upperleg.l"].z
        ratio /= rest["foot_l"].translation.z - rest["thigh_l"].translation.z
        for clip in tracks:
            if clip == "A_TPose":
                continue
            frames = []
            for pose in poses(clip):
                turns = {n: m.to_3x3().normalized() @ rest[n].to_3x3().normalized().inverted() for n, m in pose.items()}
                frames.append(Frame({ours: turns[theirs] for ours, theirs in BONES.items()}, (pose["pelvis"].translation - rest["pelvis"].translation) * ratio))
            found[clip] = frames
        for obj in new:
            bpy.data.objects.remove(obj)
        for action in [a for a in bpy.data.actions if a not in known]:
            bpy.data.actions.remove(action)
    return found


# ------------------------------------------------------------------ assemblage

def sample(frames, u):
    x = min(max(u, 0), 1) * (len(frames) - 1)
    k = min(int(x), len(frames) - 2)
    return frames[k].mix(frames[k + 1], x - k)


def timed(frames, seconds, *beats):
    """Recale un clip. beats : couples (moment chez nous, moment d'origine), de 0 à 1."""
    beats = [(0, 0), *beats] if beats and beats[-1][0] >= 1 else [(0, 0), *beats, (1, 1)]
    count, out = round(seconds * FPS), []
    for k in range(count + 1):
        t = k / count
        for (a, u), (b, v) in zip(beats, beats[1:]):
            if t <= b:
                out.append(sample(frames, u + (v - u) * (t - a) / (b - a)))
                break
    return out


def anchored(frames, keep, reach=.55):
    """Garde une part du déplacement au sol : le personnage se fend, mais ne quitte pas sa case (reach au plus)."""
    first = frames[0].hips.copy()
    far = max(((f.hips - first) * keep).xy.length for f in frames)
    keep *= min(1, reach / far) if far else 1
    for frame in frames:
        frame.hips.x = first.x + (frame.hips.x - first.x) * keep
        frame.hips.y = first.y + (frame.hips.y - first.y) * keep
    return frames


def upright(body, frames, limit=18, share=.35):
    """Redresse le buste au-delà de limit degrés : la bibliothèque se plie en deux, nos personnages doivent rester lisibles."""
    for frame in frames:
        up = frame.turn["chest"] @ Vector((0, 0, 1))
        angle = math.degrees(up.angle(Vector((0, 0, 1))))
        if angle <= limit:
            continue
        back = Matrix.Rotation(math.radians((angle - limit) * (1 - share)), 3, up.cross(Vector((0, 0, 1))))
        frame.turn["spine"] = slerp(I3, back, .5) @ frame.turn["spine"]
        for b in ["chest", *(f"{p}.{s}" for p in ("upperarm", "lowerarm", "wrist", "hand") for s in "lr")]:
            frame.turn[b] = back @ frame.turn[b]
        frame.turn["head"] = slerp(I3, back, .7) @ frame.turn["head"]
    return frames


def settle(frames, guard, into=.16, back=.26):
    """Part de la garde et y revient : aucun à-coup entre deux gestes."""
    out, last = [], len(frames) - 1
    for k, frame in enumerate(frames):
        t = k / last
        a = min(1, t / into) if into else 1
        b = min(1, (1 - t) / back) if back else 1
        u = min(a * a * (3 - 2 * a), b * b * (3 - 2 * b))
        out.append(guard.mix(frame, u) if u < 1 else frame)
    return out


EASE = {"io": lambda u: u * u * (3 - 2 * u), "in": lambda u: u ** 2.2, "out": lambda u: 1 - (1 - u) ** 2.2, "lin": lambda u: u}

# wrist : tour du poignet autour du manche, en degrés, pour présenter le tranchant dans le sens du coup.
# level : 0, poignets et lame suivent la poitrine ; 1, ils visent droit devant, quelle que soit la torsion du corps.
# Garde de base : pied gauche devant, genoux fléchis, corps de trois quarts.
STANCE = dict(hips=(0, .02, -.075), yaw=-20, tilt=0, roll=0, lean=6, twist=-6, nod=2, look=20, fl=(.135, -.235, 0), fr=(-.165, .215, 0), tl=0, tr=0, out=(8, -34),
              l=(.255, -.300, 1.420), r=(-.265, -.285, 1.360), lp=(.7, .5, -.8), rp=(-.7, .5, -.8), blade=(.12, -.80, .55), lblade=None, grip=None, level=0, wrist=0)


def interpolate(a, b, u, pivot):
    """Entre deux poses clés. Les poignets tournent autour de la poitrine au lieu de la traverser."""
    out = {}
    for key in a:
        p, q = a[key], b[key]
        if key == "grip":
            out[key] = q if u > .5 else p
        elif p is None or q is None:
            out[key] = p if u < .5 else q
        elif key in ("l", "r"):
            p, q = Vector(p) - pivot, Vector(q) - pivot
            size = p.length + (q.length - p.length) * u
            swing = Quaternion().slerp(p.rotation_difference(q), u)
            out[key] = pivot + (swing @ p).normalized() * size
        elif key in ("blade", "lblade"):
            p, q = Vector(p).normalized(), Vector(q).normalized()
            out[key] = Quaternion().slerp(p.rotation_difference(q), u) @ p
        elif isinstance(p, (tuple, Vector)):
            out[key] = tuple(x + (y - x) * u for x, y in zip(p, q))
        else:
            out[key] = p + (q - p) * u
    return out


def pose(body, p):
    """Une pose clé → une image. Poignets et lame sont donnés dans le repère de la poitrine."""
    turn = {}
    turn["hips"] = rot(p["yaw"], "Z") @ rot(p["roll"], "Y") @ rot(p["tilt"] + p["lean"] * .25, "X")
    spine = turn["hips"] @ rot(p["twist"] * .4, "Z") @ rot(p["lean"] * .35, "X")
    chest = spine @ rot(p["twist"] * .6, "Z") @ rot(p["lean"] * .4, "X")
    turn["spine"], turn["chest"] = spine, chest
    turn["head"] = rot(p["yaw"] + p["twist"] + p["look"], "Z") @ rot(p["tilt"] * .6 + p["lean"] * .35 + p["nod"], "X")
    for s in "lr":
        for part in ("upperarm", "lowerarm", "wrist", "hand", "upperleg", "lowerleg", "foot", "toes"):
            turn[f"{part}.{s}"] = chest.copy()
    frame = Frame(turn, p["hips"])
    _, at = body.solve(frame)
    carried = slerp(chest, I3, p["level"])
    place = lambda v: at["chest"] + carried @ (Vector(v) - body.head["chest"])
    right = place(p["r"])
    blade = carried @ Vector(p["blade"]).normalized()
    shoulder = at["upperarm.r"]
    body.reach(frame, "r", right, chest @ Vector(p["rp"]), body.hand("r", blade, Matrix.Rotation(math.radians(p["wrist"]), 3, blade) @ (right - shoulder + Vector((0, 0, -.05)))))
    if p["grip"] is not None:  # la main gauche tient le manche, à cette distance de la droite
        slot = body.head["handslot.r"] - body.head["wrist.r"]
        haft = body.solve(frame)[1]["wrist.r"] + frame.turn["wrist.r"] @ slot + blade * p["grip"]
        left_shoulder = at["upperarm.l"]
        hand = body.hand("l", blade, haft - left_shoulder)
        left = haft - hand @ (body.head["handslot.l"] - body.head["wrist.l"])
        body.reach(frame, "l", left, chest @ Vector(p["lp"]), hand)
    else:
        left = place(p["l"])
        hand = body.hand("l", carried @ Vector(p["lblade"]), left - at["upperarm.l"]) if p["lblade"] is not None else None
        body.reach(frame, "l", left, chest @ Vector(p["lp"]), hand)
    for s, k in (("l", 0), ("r", 1)):
        x, y, z = p["f" + s]
        toe = rot(p["out"][k], "Z") @ rot(p["t" + s], "X")
        # Talon levé : la cheville monte, la pointe reste au sol.
        ankle = Vector((x, y, body.floor + z + max(0, math.sin(math.radians(p["t" + s]))) * .13))
        body.plant(frame, s, ankle, rot(p["out"][k] * .6, "Z") @ Vector((0, -1, .15)), toe)
    return frame


def acted(body, seconds, base, *steps):
    """Geste écrit : steps = (moment, courbe d'arrivée, réglages qui changent). Les réglages absents gardent leur valeur."""
    keyed, now = [(0, "io", dict(base))], dict(base)
    for t, ease, change in steps:
        now = {**(dict(base) if change.get("home") else now), **{k: v for k, v in change.items() if k != "home"}}
        keyed.append((t, ease, now))
    count, out = round(seconds * FPS), []
    pivot = Vector((0, 0, 1.62))
    for k in range(count + 1):
        t = k / count
        for (a, _, p), (b, ease, q) in zip(keyed, keyed[1:]):
            if t <= b + 1e-6:
                out.append(pose(body, interpolate(p, q, EASE[ease](min(1, max(0, (t - a) / (b - a)))), pivot)))
                break
        else:
            out.append(pose(body, keyed[-1][2]))
    return out


def breathing(body, seconds, base, sway=.012, breath=1.0, bob=.008, look=((0, 0), (1, 0)), turns=2):
    """Garde vivante : le poids passe d'un pied à l'autre, la poitrine respire, l'arme flotte un peu."""
    count, out = round(seconds * FPS), []
    for k in range(count):
        t = k / count
        wave = lambda n, shift=0.0: math.sin(math.tau * (n * t + shift))
        p = dict(base)
        x, y, z = p["hips"]
        p["hips"] = (x + sway * wave(1), y + sway * .8 * wave(1, .2), z + bob * wave(turns))
        p["lean"] += 1.2 * breath * wave(turns, .1)
        p["twist"] += 1.6 * breath * wave(1, .1)
        p["roll"] += 1.0 * wave(1)
        for s, shift in (("l", .05), ("r", .12)):
            v = Vector(p[s])
            p[s] = tuple(v + Vector((.004 * wave(1, shift), .006 * wave(turns, shift), .012 * breath * wave(turns, shift + .08))))
        for (a, v), (b, w) in zip(look, look[1:]):
            if a <= t <= b:
                u = (t - a) / (b - a)
                p["look"] += v + (w - v) * u * u * (3 - 2 * u)
                break
        out.append(pose(body, p))
    return out + [out[0].copy()]


# ------------------------------------------------------------------ les gardes

def with_(base, **change):
    return {**base, **change}


SWORD = STANCE
BLADES = with_(STANCE, lblade=(-.25, -.80, .45), l=(.250, -.360, 1.440))
FISTS = with_(STANCE, hips=(0, .01, -.06), lean=8, l=(.130, -.390, 1.780), r=(-.125, -.270, 1.735), lp=(.8, .1, -1), rp=(-.8, .3, -1), blade=(.25, -.25, 1), lblade=(-.25, -.25, 1), nod=6)
# Arme longue en travers du corps, les deux mains sur le manche.
HAFT = with_(STANCE, hips=(0, .03, -.09), lean=8, r=(-.170, -.310, 1.300), blade=(.52, -.42, .74), grip=-.34, lp=(.9, .3, -.7), rp=(-1, .4, -.4), twist=-12, look=26)
STAFF = with_(HAFT, blade=(.30, -.30, .90), r=(-.190, -.330, 1.420), grip=-.40, hips=(0, .02, -.05), lean=4)
ARCHER = with_(STANCE, hips=(0, .02, -.055), yaw=-34, look=34, lean=3, l=(.225, -.440, 1.330), r=(-.050, -.330, 1.330), lblade=(-.80, -.10, -.55), blade=(-.8, -.6, 0), lp=(1, .5, -.6), rp=(-1, .3, -.5))
# Gobelin : ramassé, la tête en avant, prêt à détaler.
SNEAKY = with_(STANCE, hips=(0, .10, -.30), lean=34, nod=-16, l=(.300, -.330, 1.330), r=(-.290, -.330, 1.340), fl=(.21, -.24, 0), fr=(-.23, .20, 0), out=(18, -30), lp=(1, .4, -.2), rp=(-1, .4, -.2), blade=(.1, -.9, .35))
# Brute : jambes écartées, bras ballants loin du corps.
BRUTE = with_(STANCE, hips=(0, .06, -.13), yaw=-6, look=6, lean=20, nod=-6, twist=0, l=(.440, -.190, 1.160), r=(-.440, -.190, 1.160), fl=(.25, -.10, 0), fr=(-.25, .10, 0), out=(20, -20), lp=(1, .8, .1), rp=(-1, .8, .1), blade=(.05, -.75, -.55))
CLUB = with_(BRUTE, blade=(-.10, -.75, .55), r=(-.420, -.260, 1.220))
# Loup-garou : courbé, griffes ouvertes devant lui.
CLAWS = with_(STANCE, hips=(0, .10, -.22), lean=30, nod=-14, l=(.330, -.420, 1.480), r=(-.330, -.400, 1.450), fl=(.22, -.22, 0), fr=(-.22, .20, 0), lp=(1, .5, .1), rp=(-1, .5, .1), blade=(0, -.8, -.3), lblade=(0, -.8, -.3))


# Coup préparé : l'arme est déjà armée, le corps ramassé derrière elle. On voit tout de suite qu'il va frapper.
READY = with_(SWORD, hips=(0, .13, -.15), twist=-26, look=34, lean=6, nod=2, r=(-.250, .020, 1.960), blade=(.10, .62, .78), rp=(-1, -.1, .1), l=(.190, -.430, 1.560), lp=(1, .2, -.7))
READY_HEAVY = with_(HAFT, hips=(0, .14, -.15), twist=-20, look=30, lean=-2, nod=2, r=(-.170, -.080, 1.950), blade=(.06, .70, .60), grip=-.32, rp=(-1, -.2, .2), lp=(1, -.1, .1))
# La lance, elle, se ramène en arrière, la pointe vers l'autre.
READY_THRUST = with_(HAFT, hips=(0, .16, -.17), twist=-36, look=48, lean=5, r=(-.290, .000, 1.330), blade=(.20, -1, .16))


# ------------------------------------------------------------------ les métiers

# Au travail : pieds écartés, bien calé, les deux mains sur le manche.
LABOUR = with_(STANCE, hips=(0, .05, -.10), yaw=-8, look=8, lean=12, twist=-4, fl=(.21, -.17, 0), fr=(-.21, .13, 0), out=(14, -20),
               r=(-.120, -.370, 1.300), blade=(.30, -.62, .72), grip=-.21, lp=(.9, .3, -.7), rp=(-1, .4, -.4))


def landing(b, p, target, along=.73, edge=.40):
    """Règle le poignet pour que le tranchant (à along sur le manche, à edge devant lui) tombe pile sur target."""
    p = with_(p, level=1)
    for _ in range(4):
        frame = pose(b, p)
        at = b.solve(frame)[1]["wrist.r"] + frame.turn["wrist.r"] @ (b.head["handslot.r"] - b.head["wrist.r"] + Vector((-edge, -along, 0)))
        p["r"] = tuple(Vector(p["r"]) + Vector(target) - at)
    return p


def fell(b):
    """Fendre du bois au sol : deux grands coups qui tombent, la hache qu'on dégage entre les deux. Impacts à 0,30 et 0,68."""
    up = dict(level=0, hips=(0, .07, -.02), lean=-9, nod=2, twist=-10, look=16, r=(-.150, -.190, 2.200), blade=(.12, .80, .58), tl=8, rp=(-1, -.2, .3), lp=(1, -.2, .3))
    down = landing(b, with_(LABOUR, hips=(0, .10, -.30), lean=34, nod=-2, twist=2, look=2, blade=(0, -.95, .16), r=(-.03, -.40, 1.10)), (0, -1.14, .75))
    stuck = with_(down, hips=(0, .09, -.32), lean=36)
    return acted(b, 2.9, LABOUR, (.17, "io", up), (.215, "io", with_(up, lean=-11)), (.30, "in", down), (.35, "out", stuck),
                 (.42, "io", with_(down, r=tuple(Vector(down["r"]) + Vector((0, .05, .09))), blade=(.05, -.88, .40), hips=(0, .13, -.22), lean=26)),
                 (.55, "io", with_(up, twist=-14)), (.595, "io", with_(up, lean=-12, twist=-14)), (.68, "in", down), (.74, "out", stuck), (1, "io", dict(home=True)))


def pick(b):
    """Piocher une veine : la pointe mord, l'outil rebondit, on le ramène. Impacts à 0,28 et 0,66."""
    up = dict(level=0, hips=(0, .09, -.05), lean=-5, nod=4, twist=-16, look=20, r=(-.200, -.200, 2.120), blade=(.20, .62, .76), tl=6, rp=(-1, -.1, .2), lp=(1, -.1, .2))
    down = landing(b, with_(LABOUR, hips=(0, .06, -.17), lean=20, nod=0, twist=6, look=-2, blade=(0, -.78, .62), r=(-.03, -.45, 1.15)), (0, -1.08, 1.02), along=.64)
    kick = with_(down, r=tuple(Vector(down["r"]) + Vector((0, .06, .07))), blade=(.04, -.70, .72), lean=17)
    return acted(b, 2.6, LABOUR, (.16, "io", up), (.20, "io", with_(up, lean=-7)), (.28, "in", down), (.33, "out", kick), (.40, "io", with_(kick, hips=(0, .09, -.13), lean=13)),
                 (.54, "io", with_(up, twist=-20)), (.58, "io", with_(up, lean=-7, twist=-20)), (.66, "in", down), (.71, "out", kick), (1, "io", dict(home=True)))


def pluck_high(b):
    """Cueillir un fruit sur un arbuste, debout : écarter la branche, tourner le fruit, le glisser au sac. Le fruit cède à 0,50."""
    rest = with_(STANCE, hips=(0, .02, -.03), yaw=-4, look=4, lean=3, twist=0, fl=(.14, -.10, 0), fr=(-.14, .08, 0), l=(.330, -.060, 1.060), r=(-.330, -.060, 1.060), lp=(.6, 1, 0), rp=(-.6, 1, 0), blade=(0, -.9, -.2))
    seek = dict(level=1, hips=(0, .08, -.16), lean=24, nod=8, l=(.170, -.560, 1.200), r=(-.150, -.480, 1.180), blade=(.1, -.5, .8), lp=(1, .3, -.4), rp=(-1, .3, -.4))
    hold = with_(seek, l=(.190, -.590, 1.260), r=(-.020, -.610, 1.130), twist=6)
    return acted(b, 2.0, rest, (.20, "io", seek), (.34, "io", hold), (.42, "io", with_(hold, r=(-.035, -.620, 1.110), blade=(.6, -.5, .5))),
                 (.52, "out", with_(hold, r=(-.110, -.420, 1.170), hips=(0, .05, -.10), lean=15, twist=-4)),
                 (.62, "io", dict(level=0, hips=(0, .03, -.05), lean=6, nod=14, look=8, l=(.300, -.170, 1.120), r=(-.120, -.360, 1.130), twist=0)),
                 (.80, "io", dict(nod=14, look=20, r=(.170, -.250, 1.080), l=(.300, -.080, 1.100), blade=(.3, -.5, -.8), twist=8)), (1, "io", dict(home=True)))


def skin(b):
    """Dépecer : un genou au sol, une main tient la peau, le couteau tire trois longues entailles."""
    rest = with_(STANCE, hips=(0, .02, -.03), yaw=-4, look=4, lean=3, twist=0, fl=(.14, -.10, 0), fr=(-.14, .08, 0), l=(.330, -.060, 1.060), r=(-.330, -.060, 1.060), lp=(.6, 1, 0), rp=(-.6, 1, 0), blade=(0, -.9, -.2))
    knee = dict(level=1, hips=(0, .10, -.60), lean=30, nod=8, fl=(.17, -.34, 0), fr=(-.15, .34, -.04), tr=42, l=(.200, -.560, 1.250), r=(-.180, -.600, 1.230), blade=(.25, -.75, -.62), lp=(1, .4, 0), rp=(-1, .5, .1))
    far, near = dict(r=(.020, -.680, 1.200), twist=8, lean=34, blade=(.10, -.80, -.60)), dict(r=(-.230, -.380, 1.240), twist=-8, lean=29, blade=(.45, -.70, -.55))
    return acted(b, 2.6, rest, (.18, "io", knee), (.24, "io", far), (.36, "io", near), (.42, "io", far), (.54, "io", near), (.60, "io", far), (.72, "io", near), (.80, "io", knee), (1, "io", dict(home=True)))


def stab(b):
    return acted(b, 1.0, SWORD,
                 (.30, "io", dict(hips=(0, .16, -.13), twist=-34, look=44, lean=2, r=(-.330, .020, 1.420), blade=(.10, -1, .10), rp=(-1, .6, .2), l=(.200, -.430, 1.560))),
                 (.40, "io", dict(hips=(0, .17, -.15), twist=-38, look=48)),
                 (.50, "in", dict(level=1, hips=(0, -.30, -.24), yaw=-8, twist=34, look=-14, lean=20, r=(-.060, -.800, 1.700), blade=(.02, -1, .03), l=(.420, .060, 1.300), fl=(.135, -.62, 0), tr=38)),
                 (.62, "out", dict(hips=(0, -.32, -.25), r=(-.060, -.790, 1.690))),
                 (1, "io", dict(home=True)))


def thrust_two(b):
    return acted(b, 1.1, HAFT,
                 (.32, "io", dict(hips=(0, .18, -.14), twist=-40, look=52, r=(-.300, .000, 1.300), blade=(.22, -1, .16), lean=4)),
                 (.40, "io", dict(hips=(0, .19, -.16), twist=-43, look=54)),
                 (.50, "in", dict(hips=(0, -.32, -.26), level=1, yaw=-6, twist=26, look=-8, lean=22, r=(-.060, -.680, 1.560), blade=(.02, -1, .06), fl=(.135, -.64, 0), tr=40)),
                 (.64, "out", dict(hips=(0, -.33, -.27), blade=(.02, -1, .02))),
                 (1, "io", dict(home=True)))


def chop_two(b, base=HAFT, seconds=1.3, deep=1.0):
    return acted(b, seconds, base,
                 (.20, "io", dict(hips=(0, .08, -.10), lean=0, twist=-18, r=(-.200, -.240, 1.700), blade=(.10, .10, 1), grip=-.30)),
                 (.38, "io", dict(hips=(0, .14, -.02), lean=-14, nod=-6, twist=-10, look=18, r=(-.060, -.020, 2.200), blade=(0, .80, .35), tl=16, rp=(-1, -.3, .3), lp=(1, -.3, .3))),
                 (.43, "io", dict(hips=(0, .13, -.02), lean=-15)),
                 (.50, "in", dict(hips=(0, -.20, -.26 * deep), yaw=-4, twist=4, look=0, level=1, lean=34, nod=-4, r=(-.050, -.640, 1.500), blade=(0, -.97, .10), fl=(.17, -.46, 0), tl=0, tr=30)),
                 (.66, "out", dict(hips=(0, -.20, -.30 * deep), lean=39, r=(-.050, -.620, 1.240), blade=(0, -.93, -.30))),
                 (1, "io", dict(home=True)))


WRIST = 60


def slice_two(b, base=HAFT, seconds=1.15):
    return acted(b, seconds, base,
                 (.34, "io", dict(hips=(-.04, .10, -.15), yaw=-38, twist=-46, look=78, lean=8, r=(-.360, -.120, 1.500), blade=(-.80, .55, .25), grip=-.28, rp=(-1, .4, .2), wrist=WRIST)),
                 (.41, "io", dict(hips=(-.04, .10, -.16), yaw=-40, twist=-50, look=82)),
                 (.50, "in", dict(level=1, hips=(.02, -.16, -.20), yaw=4, twist=16, look=-16, lean=18, r=(-.080, -.600, 1.500), blade=(.10, -1, .05), fl=(.17, -.38, 0), tr=26)),
                 (.60, "lin", dict(hips=(.05, -.16, -.20), yaw=20, twist=48, look=-52, r=(.240, -.430, 1.460), blade=(.95, -.20, .08), lp=(.8, .8, -.2))),
                 (.70, "out", dict(yaw=22, twist=52, look=-56, blade=(.92, .20, .10))),
                 (1, "io", dict(home=True)))


def spin_two(b):
    """Tour complet, l'arme à bout de bras ; les pieds pivotent en petits pas."""
    base = HAFT
    frames = acted(b, 1.45, base,
                   (.24, "io", dict(hips=(-.03, .08, -.17), twist=-44, look=60, lean=10, r=(-.340, -.160, 1.470), blade=(-.85, .45, .10), grip=-.28, wrist=WRIST)),
                   (.36, "io", dict(twist=-10, look=16, lean=14, r=(-.210, -.450, 1.450), blade=(-.35, -.94, .02))),
                   (.72, "io", dict(twist=6, look=0, r=(-.180, -.460, 1.440), blade=(-.25, -.97, .02))),
                   (.84, "io", dict(twist=24, look=-20, r=(-.020, -.440, 1.400), blade=(.60, -.80, .05))),
                   (1, "io", dict(home=True)))
    out, last = [], len(frames) - 1
    for k, frame in enumerate(frames):
        t = k / last
        u = min(1, max(0, (t - .24) / .52))
        angle = 360 * (u * u * (3 - 2 * u) * .35 + u * .65)
        whirl = rot(angle, "Z")
        spun = Frame({n: whirl @ m for n, m in frame.turn.items()}, whirl @ frame.hips)
        for s, home, shift in (("l", Vector((.20, -.16, 0)), 0), ("r", Vector((-.20, .16, 0)), .5)):
            if 0 < u < 1:  # chaque pied rattrape le corps par quarts de tour
                step = (u * 4 + shift) % 1
                done = (math.floor(u * 4 + shift) - shift + min(1, max(0, (step - .3) / .5))) * 90
                foot = rot(done, "Z") @ home
                lift = .10 * math.sin(min(1, max(0, (step - .3) / .5)) * math.pi)
                b.plant(spun, s, Vector((foot.x, foot.y, b.floor + lift)), whirl @ Vector((0, -1, .1)), rot(done + (10 if s == "l" else -24), "Z"))
        out.append(spun)
    return out


def twin(b, cross):
    """Deux lames : l'une après l'autre (cross faux) ou en ciseaux (cross vrai)."""
    if cross:
        return acted(b, 1.05, BLADES,
                     (.36, "io", dict(hips=(0, .10, -.06), yaw=-8, look=8, twist=0, lean=-8, r=(-.330, -.080, 2.080), l=(.330, -.080, 2.080), blade=(-.35, .55, .8), lblade=(.35, .55, .8), rp=(-1, .2, 0), lp=(1, .2, 0))),
                     (.42, "io", dict(lean=-10)),
                     (.50, "in", dict(hips=(0, -.24, -.22), lean=26, r=(.060, -.520, 1.520), l=(-.050, -.500, 1.450), blade=(.45, -.85, -.35), lblade=(-.45, -.85, -.35), fl=(.15, -.48, 0), tr=30)),
                     (.62, "out", dict(r=(.260, -.330, 1.260), l=(-.250, -.330, 1.250), blade=(.8, -.4, -.55), lblade=(-.8, -.4, -.55), lean=30)),
                     (1, "io", dict(home=True)))
    return acted(b, 1.1, BLADES,
                 (.20, "io", dict(hips=(0, .10, -.12), twist=-38, look=48, r=(-.380, -.060, 1.640), blade=(-.55, .3, .75))),
                 (.31, "in", dict(hips=(0, -.12, -.17), twist=26, look=-6, lean=14, r=(.110, -.470, 1.480), blade=(.65, -.72, -.2), l=(.400, -.060, 1.640), lblade=(.55, .3, .75))),
                 (.40, "io", dict(twist=38, look=-18, l=(.420, .000, 1.660), r=(.160, -.340, 1.380))),
                 (.50, "in", dict(hips=(0, -.26, -.20), yaw=-34, twist=-26, look=58, lean=18, l=(-.110, -.500, 1.500), lblade=(-.65, -.72, -.2), r=(-.330, -.160, 1.400), blade=(-.2, -.6, .7), fl=(.135, -.46, 0), tr=26)),
                 (.62, "out", dict(l=(-.200, -.400, 1.380), lblade=(-.85, -.4, -.35))),
                 (1, "io", dict(home=True)))


def twin_stab(b):
    return acted(b, 1.05, BLADES,
                 (.36, "io", dict(hips=(0, .16, -.14), yaw=-6, look=6, twist=0, lean=2, r=(-.300, .040, 1.420), l=(.300, .040, 1.420), blade=(.1, -1, .1), lblade=(-.1, -1, .1), rp=(-1, .6, .2), lp=(1, .6, .2))),
                 (.42, "io", dict(hips=(0, .17, -.15))),
                 (.50, "in", dict(hips=(0, -.30, -.24), lean=24, level=1, r=(-.110, -.780, 1.640), l=(.110, -.780, 1.640), fl=(.15, -.56, 0), tr=36)),
                 (.62, "out", dict(lean=26)),
                 (1, "io", dict(home=True)))


def kick(b):
    return acted(b, .95, FISTS,
                 (.22, "io", dict(hips=(.05, -.02, -.05), lean=2)),
                 (.38, "io", dict(hips=(.09, -.08, .00), yaw=10, look=-6, lean=-6, twist=-10, fr=(-.13, -.34, .62), tr=20)),
                 (.50, "in", dict(hips=(.08, -.18, .00), yaw=22, look=-14, lean=-20, tilt=-8, twist=-16, fr=(-.08, -1.22, .92), tr=-34, r=(-.330, -.040, 1.520), l=(.240, -.330, 1.700))),
                 (.58, "out", dict(fr=(-.08, -1.18, .90))),
                 (.74, "io", dict(hips=(.07, -.04, -.02), yaw=0, look=6, lean=2, tilt=0, twist=-6, fr=(-.13, -.30, .52), tr=20)),
                 (1, "io", dict(home=True)))


def draw_bow(b, seconds, up=0.0, release=True):
    """Lever l'arc, tendre jusqu'à la joue, viser, lâcher : la main droite s'ouvre en arrière. Tout est visé droit devant (level)."""
    pivot, tilt = Vector((0, 0, 1.88)), rot(-up, "X")
    aim = lambda v: tuple(pivot + tilt @ (Vector(v) - pivot))
    way = lambda v: tuple(tilt @ Vector(v))
    held = dict(level=1, hips=(0, .01, -.07), yaw=-52, twist=-12, look=64, lean=-1 - up * .3, nod=-up * .4, fl=(.07, -.30, 0), fr=(-.09, .28, 0), out=(-6, -62),
                l=aim((.085, -.880, 1.900)), lblade=way((-1, 0, -.10)), lp=(.6, .1, -1), rp=(-.7, .8, .35), blade=way((-1, 0, 0)))
    near, cheek = aim((.020, -.560, 1.900)), aim((-.060, -.020, 1.960))
    if not release:
        return acted(b, seconds, ARCHER, (.40, "io", dict(held, r=near)), (.85, "io", dict(r=cheek)), (1, "lin", {}))
    return acted(b, seconds, ARCHER, (.17, "io", dict(held, r=near)), (.36, "io", dict(r=cheek)), (.485, "lin", dict(r=aim((-.062, -.005, 1.960)))),
                 (.54, "out", dict(r=aim((-.200, .270, 1.960)), l=aim((.110, -.890, 1.930)), lean=-3 - up * .3)),
                 (.70, "io", dict(r=aim((-.210, .240, 1.900)), l=held["l"])), (1, "io", dict(home=True)))


def cast(b, kind):
    calm = with_(STAFF, grip=None, l=(.260, -.240, 1.300), lp=(.8, .6, -.6), r=(-.270, -.230, 1.330), blade=(.05, -.25, 1), lean=3)
    if kind == "shoot":  # le trait part de la paume, lancée devant soi
        return acted(b, 1.05, calm,
                     (.32, "io", dict(hips=(0, .14, -.11), twist=30, look=-10, lean=-2, l=(.330, .060, 1.300), lp=(1, .6, 0), r=(-.300, -.180, 1.440), blade=(.15, .1, 1))),
                     (.41, "io", dict(hips=(0, .15, -.12), twist=34, look=-14)),
                     (.50, "in", dict(hips=(0, -.20, -.15), level=1, yaw=-30, twist=-22, look=52, lean=14, l=(.090, -.800, 1.880), lp=(1, .2, -.6), r=(-.340, .020, 1.350), blade=(-.15, .25, 1), fl=(.135, -.44, 0), tr=24)),
                     (.62, "out", dict(hips=(0, -.17, -.14), l=(.095, -.780, 1.920), lean=11)),
                     (1, "io", dict(home=True)))
    if kind == "burst":  # le feu se gonfle entre les mains, puis tout part
        return acted(b, 1.35, calm,
                     (.16, "io", dict(l=(.200, -.340, 1.360), r=(-.200, -.340, 1.420), lean=10, hips=(0, .04, -.10))),
                     (.30, "io", dict(l=(.190, -.330, 1.660), r=(-.190, -.330, 1.560), lean=4, hips=(0, .08, -.08))),
                     (.42, "io", dict(l=(.280, -.040, 1.720), r=(-.280, -.040, 1.720), lean=-14, nod=-4, hips=(0, .18, -.12), lp=(1, .7, 0), rp=(-1, .7, 0), blade=(0, .4, 1))),
                     (.50, "in", dict(level=1, l=(.120, -.760, 1.800), r=(-.130, -.700, 1.780), lean=24, nod=-6, hips=(0, -.22, -.19), yaw=-6, look=4, twist=0, fl=(.17, -.46, 0), tr=28, blade=(0, -.75, .7))),
                     (.66, "out", dict(l=(.200, -.700, 1.840), r=(-.200, -.650, 1.820), lean=20)),
                     (1, "io", dict(home=True)))
    if kind == "raise":  # on appelle d'en haut
        return acted(b, 1.7, calm,
                     (.16, "io", dict(hips=(0, .02, -.16), lean=20, nod=10, l=(.210, -.330, 1.130), r=(-.210, -.330, 1.130), blade=(.05, -.5, .9))),
                     (.42, "io", dict(hips=(0, .02, .015), yaw=-6, look=6, twist=0, lean=-12, nod=-16, l=(.360, -.130, 2.300), r=(-.300, -.160, 2.260), lp=(1, .3, 0), rp=(-1, .3, 0), blade=(0, -.05, 1), tl=14, tr=14)),
                     (.50, "out", dict(lean=-15, nod=-20, l=(.400, -.090, 2.330), r=(-.330, -.120, 2.300))),
                     (.70, "io", dict(l=(.410, -.110, 2.310), r=(-.330, -.130, 2.280))),
                     (1, "io", dict(home=True)))
    # Soin : les mains se joignent, la lueur s'ouvre vers celui qu'on soigne.
    return acted(b, 1.9, calm,
                 (.24, "io", dict(hips=(0, .02, -.10), yaw=-4, look=4, twist=0, lean=12, nod=16, l=(.060, -.300, 1.560), r=(-.090, -.310, 1.540), lp=(1, .1, -.6), rp=(-1, .1, -.6), blade=(.05, -.3, 1))),
                 (.38, "io", dict(lean=14, nod=20, hips=(0, .02, -.12))),
                 (.50, "io", dict(hips=(0, -.06, -.08), lean=2, nod=-4, l=(.330, -.470, 1.640), r=(-.310, -.440, 1.620), lp=(1, .6, -.6), rp=(-1, .6, -.6), blade=(-.15, -.2, 1))),
                 (.74, "io", dict(l=(.360, -.450, 1.680), r=(-.330, -.420, 1.660), nod=-8)),
                 (1, "io", dict(home=True)))


def struck(b, side, hard=False):
    """Coup reçu : side 0 de face, ±1 sur un côté. La tête part avant le buste."""
    base = with_(STANCE, l=(.300, -.260, 1.280), r=(-.300, -.240, 1.260), blade=(.1, -.85, .2))
    if hard:
        return acted(b, .95, base,
                     (.10, "out", dict(hips=(0, .16, -.17), lean=44, nod=26, l=(.330, -.460, 1.420), r=(-.330, -.440, 1.380))),
                     (.30, "out", dict(hips=(0, .38, -.20), lean=-14, nod=2, l=(.480, -.160, 1.520), r=(-.460, -.120, 1.480), fr=(-.21, .56, 0), fl=(.16, .00, .02), tl=-14)),
                     (.55, "io", dict(hips=(0, .32, -.25), lean=20, nod=10, fl=(.17, .06, 0), tl=0)),
                     (1, "io", dict(home=True)))
    if side:
        return acted(b, .62, base,
                     (.14, "out", dict(hips=(-.05 * side, .07, -.11), yaw=-20 - 16 * side, twist=-6 - 26 * side, look=20 - 30 * side, roll=-7 * side, nod=8, lean=8, l=(.400, -.140, 1.420), r=(-.400, -.120, 1.400))),
                     (.36, "out", dict(hips=(-.07 * side, .10, -.13), twist=-6 - 30 * side, look=20 - 10 * side)),
                     (1, "io", dict(home=True)))
    return acted(b, .58, base,
                 (.13, "out", dict(hips=(0, .10, -.12), lean=-16, nod=-20, l=(.400, -.330, 1.420), r=(-.400, -.300, 1.400))),
                 (.36, "out", dict(hips=(0, .13, -.14), lean=10, nod=14, l=(.340, -.300, 1.340), r=(-.340, -.280, 1.320))),
                 (1, "io", dict(home=True)))


def collapse(b):
    """À genoux d'abord, puis face contre terre."""
    base = with_(STANCE, l=(.300, -.200, 1.220), r=(-.300, -.180, 1.200), blade=(0, -.8, -.4))
    kneel = dict(yaw=-4, look=4, twist=0, fl=(.13, .42, -.02), fr=(-.13, .46, -.02), tl=78, tr=78, out=(4, -4))
    return acted(b, 1.7, base,
                 (.10, "out", dict(hips=(0, .06, -.10), lean=20, nod=20, l=(.120, -.300, 1.380), r=(-.100, -.310, 1.340))),
                 (.32, "in", dict(kneel, hips=(0, .02, -.62), lean=12, nod=26, l=(.300, -.140, 1.200), r=(-.300, -.120, 1.180))),
                 (.46, "io", dict(hips=(0, .02, -.64), lean=22, nod=30, roll=3)),
                 (.70, "in", dict(hips=(0, -.36, -.955), tilt=74, lean=14, nod=-10, look=34, l=(.400, -.300, 2.020), r=(-.420, -.220, 1.700), lp=(1, 0, 0), rp=(-1, 0, 0), fl=(.13, .62, -.05), fr=(-.13, .66, -.05), tl=88, tr=88, blade=(-.3, -.1, 1))),
                 (.76, "out", dict(hips=(0, -.36, -.930))),
                 (.84, "io", dict(hips=(0, -.36, -.955))),
                 (1, "lin", dict()))


def brute(b, kind, base=CLUB):
    if kind == "slam":  # les deux poings levés s'abattent au sol
        return acted(b, 1.45, base,
                     (.22, "io", dict(hips=(0, .06, -.22), lean=30, l=(.360, -.330, 1.200), r=(-.360, -.330, 1.200))),
                     (.40, "io", dict(hips=(0, .16, -.02), lean=-20, nod=-8, l=(.210, -.020, 2.260), r=(-.210, -.020, 2.260), lp=(1, -.2, .2), rp=(-1, -.2, .2), blade=(0, .7, .6), tl=18, tr=8)),
                     (.44, "io", dict(lean=-22)),
                     (.50, "in", dict(hips=(0, -.20, -.36), lean=54, nod=-24, l=(.170, -.560, 1.420), r=(-.170, -.560, 1.420), blade=(0, -.85, -.35), fl=(.27, -.34, 0), tl=0, tr=26)),
                     (.66, "out", dict(hips=(0, -.20, -.40), lean=58)),
                     (1, "io", dict(home=True)))
    if kind == "swing":  # un seul bras, de très loin, et tout le corps suit
        return acted(b, 1.25, base,
                     (.34, "io", dict(hips=(-.08, .10, -.18), yaw=-36, twist=-48, look=76, lean=14, r=(-.560, -.040, 1.640), rp=(-1, .6, .2), blade=(-.7, .5, .5), l=(.340, -.420, 1.460))),
                     (.42, "io", dict(twist=-54, look=82)),
                     (.50, "in", dict(hips=(.03, -.18, -.22), yaw=10, twist=24, look=-24, lean=26, r=(-.180, -.620, 1.520), blade=(.05, -1, .1), l=(.560, .040, 1.420), fl=(.27, -.36, 0), tr=28)),
                     (.60, "lin", dict(hips=(.08, -.18, -.22), yaw=28, twist=54, look=-64, r=(.140, -.520, 1.440), blade=(.85, -.5, -.1))),
                     (.72, "out", dict(yaw=31, twist=58)),
                     (1, "io", dict(home=True)))
    if kind == "stomp":
        return acted(b, 1.35, base,
                     (.36, "io", dict(hips=(.12, .08, -.02), roll=-8, lean=2, fr=(-.24, -.26, .62), tr=-12, l=(.600, -.140, 1.520), r=(-.600, -.140, 1.560))),
                     (.43, "io", dict(hips=(.12, .09, .00), fr=(-.24, -.28, .68))),
                     (.50, "in", dict(hips=(.00, -.12, -.24), roll=4, lean=34, nod=-14, fr=(-.24, -.42, 0), tr=0, l=(.480, -.260, 1.180), r=(-.480, -.260, 1.180))),
                     (.64, "out", dict(hips=(-.02, -.12, -.28), lean=38)),
                     (1, "io", dict(home=True)))
    # Le cri : la poitrine s'ouvre, les poings serrés s'écartent, la tête part en arrière.
    frames = acted(b, 1.9, base,
                   (.20, "io", dict(hips=(0, .04, -.24), lean=36, nod=10, l=(.250, -.360, 1.300), r=(-.250, -.360, 1.300))),
                   (.44, "io", dict(hips=(0, -.02, -.12), lean=-16, nod=-24, l=(.620, -.050, 1.500), r=(-.620, -.050, 1.500), lp=(.6, 1, -.6), rp=(-.6, 1, -.6), blade=(-.3, -.4, .8))),
                   (.78, "lin", dict(lean=-14, nod=-20, hips=(0, -.02, -.13))),
                   (1, "io", dict(home=True)))
    for k, frame in enumerate(frames):
        t = k / (len(frames) - 1)
        if .40 < t < .82:
            frame.turn["head"] = rot(2.2 * math.sin(t * 190), "Z") @ frame.turn["head"]
    return frames


def leap(b):
    """Le bond du loup-garou, griffes en avant."""
    return acted(b, 1.2, CLAWS,
                 (.28, "io", dict(hips=(0, .24, -.50), lean=52, nod=-36, l=(.460, .060, 1.300), r=(-.460, .060, 1.300))),
                 (.40, "in", dict(level=1, hips=(0, -.24, .62), lean=12, tilt=10, nod=-18, l=(.420, -.300, 2.260), r=(-.420, -.280, 2.260), blade=(0, -.7, .7), lblade=(0, -.7, .7), fl=(.18, .20, .70), fr=(-.18, .46, .62), tl=50, tr=64)),
                 (.50, "in", dict(hips=(0, -.72, -.28), lean=48, tilt=0, nod=-28, l=(.200, -.640, 1.560), r=(-.200, -.640, 1.540), blade=(0, -.8, -.6), lblade=(0, -.8, -.6), fl=(.24, -.90, 0), fr=(-.24, -.46, 0), tl=0, tr=20)),
                 (.64, "out", dict(hips=(0, -.70, -.36), lean=54, l=(.060, -.420, 1.160), r=(-.060, -.420, 1.140))),
                 (.82, "io", dict(level=0, hips=(0, -.28, -.20), lean=36, fl=(.22, -.34, .10), fr=(-.22, .10, 0), l=(.330, -.360, 1.420), r=(-.330, -.360, 1.400), tr=0)),
                 (1, "io", dict(home=True)))


def spring(b):
    """Le bond du héros sur une proie qui ne l'a pas vu : ramassé, étiré en l'air l'arme haute, puis abattu en se recevant.
    Le jeu porte le saut lui-même (départ à 0,16 s, sol à 0,56 s) : ici, seulement le corps."""
    return acted(b, 1.0, SWORD,
                 (.14, "io", dict(level=1, hips=(0, .06, -.34), lean=40, nod=-26, r=(-.330, .120, 1.240), l=(.330, -.260, 1.180), rp=(-1, .4, -.2), blade=(.10, .60, .60))),
                 (.30, "out", dict(hips=(0, -.06, .02), lean=8, nod=-8, twist=-22, look=26, r=(-.300, .060, 2.080), l=(.360, -.420, 1.640), blade=(.10, .70, .70), fl=(.14, -.30, .34), fr=(-.16, .52, .30), tl=10, tr=54)),
                 (.42, "lin", dict(hips=(0, -.08, .02), lean=16, r=(-.280, .020, 2.120), fl=(.15, -.44, .26), fr=(-.17, .46, .30))),
                 (.56, "in", dict(hips=(0, -.12, -.30), lean=38, nod=-16, twist=24, look=-18, r=(.040, -.640, 1.260), l=(.380, -.080, 1.300), blade=(.15, -.85, -.45), fl=(.17, -.46, 0), fr=(-.18, .34, 0), tl=0, tr=30)),
                 (.70, "out", dict(hips=(0, -.12, -.34), lean=42, r=(.080, -.560, 1.120))),
                 (1, "io", dict(home=True)))


def rend(b):
    """Deux coups de griffes croisés, larges, d'en haut."""
    return acted(b, 1.05, CLAWS,
                 (.20, "io", dict(level=1, twist=-40, look=50, lean=18, r=(-.620, .060, 2.060), rp=(-1, .4, -.2), blade=(-.3, .2, 1))),
                 (.31, "in", dict(hips=(0, -.12, -.24), twist=30, look=-10, lean=34, r=(.140, -.640, 1.420), blade=(.4, -.7, -.6), l=(.620, .040, 2.040), lp=(1, .4, -.2), lblade=(.3, .2, 1))),
                 (.40, "io", dict(twist=40, look=-20, l=(.640, .100, 2.100), r=(.180, -.420, 1.300))),
                 (.50, "in", dict(hips=(0, -.32, -.28), twist=-28, look=48, lean=42, l=(-.120, -.700, 1.460), lblade=(-.4, -.7, -.6), r=(-.500, -.100, 1.380), fl=(.22, -.52, 0), tr=22)),
                 (.62, "out", dict(l=(-.300, -.480, 1.200), lean=46)),
                 (1, "io", dict(home=True)))


def bay(b):
    frames = acted(b, 2.0, CLAWS,
                   (.18, "io", dict(hips=(0, .10, -.34), lean=46, nod=4, l=(.280, -.380, 1.260), r=(-.280, -.380, 1.260))),
                   (.44, "io", dict(hips=(0, .00, -.12), lean=-6, nod=-26, l=(.560, .020, 1.420), r=(-.560, .020, 1.420), lp=(.6, 1, -.4), rp=(-.6, 1, -.4))),
                   (.80, "lin", dict(nod=-30)),
                   (1, "io", dict(home=True)))
    return frames


def ride(b, kind):
    """En selle. Le jeu porte le cavalier avec le dos du cheval ; ici, ce que fait son corps."""
    gallop = kind == "gallop"
    seconds = {"walk": 1.21, "trot": .71, "gallop": .62}[kind]
    count, out = round(seconds * FPS), []
    for k in range(count + 1):
        t = k / count
        w = lambda n, s=0.0: math.sin(math.tau * (n * t + s))
        lift = {"walk": 0, "trot": .055 * (1 + w(1, .1)) - .02, "gallop": .10 + .025 * w(1, .3)}[kind]
        lean = {"walk": 3 + 1.2 * w(2), "trot": 12 + 4 * w(1, .1), "gallop": 38 + 5 * w(1, .2)}[kind]
        rein = {"walk": .010 * w(2, .2), "trot": .012 * w(2, .2), "gallop": .050 * w(1, .1)}[kind]
        p = with_(STANCE, hips=(.010 * w(1) if kind == "walk" else 0, .04 if gallop else 0, -.485 + lift), yaw=0, look=0, twist=2.5 * w(1) if kind == "walk" else 0, roll=1.6 * w(1) if kind == "walk" else 0,
                  lean=lean, nod=-lean * .55 + 1.5 * w(2, .3), l=(.085, -.430 - rein, 1.230 + .10 * gallop), r=(-.085, -.430 - rein, 1.230 + .10 * gallop), lp=(1, .5, -.5), rp=(-1, .5, -.5),
                  fl=(.345, -.06, .03), fr=(-.345, -.06, .03), tl=-6, tr=-6, out=(14, -14), blade=(0, -1, .2))
        frame = pose(b, p)
        for s, x in (("l", 1), ("r", -1)):
            b.plant(frame, s, Vector((x * .345, -.05 + (.10 if gallop else 0), b.floor + .0 + (.05 if gallop else 0))), Vector((x * .75, -1, .2)), rot(x * 12, "Z") @ rot(-8, "X"))
        out.append(frame)
    return out


# ------------------------------------------------------------------ démarches des monstres

def bent(body, frames, drop, stride, lean, wide=1.15, arms=0, nod=-.75, swing=1.0):
    """Une marche d'homme pliée : bassin bas, pieds plus écartés, buste penché, tête relevée."""
    legs = sum(body.leg)
    out = []
    for frame in frames:
        _, at = body.solve(frame)
        new = frame.copy()
        ankles = {s: at[f"foot.{s}"] for s in "lr"}
        new.hips.z -= legs * drop
        new.turn["hips"] = rot(lean * .4) @ new.turn["hips"]
        new.turn["spine"] = rot(lean * .75) @ new.turn["spine"]
        new.turn["chest"] = rot(lean) @ new.turn["chest"]
        new.turn["head"] = rot(lean * (1 + nod)) @ new.turn["head"]
        for s in "lr":
            side = 1 if s == "l" else -1
            for part in ("upperarm", "lowerarm", "wrist", "hand"):
                new.turn[f"{part}.{s}"] = rot(-side * arms, "Y") @ rot(lean * .35 * swing) @ new.turn[f"{part}.{s}"]
            a = ankles[s]
            body.plant(new, s, Vector((a.x * wide, a.y * stride, a.z)), Vector((side * .28, -1, .1)))
        out.append(new)
    return out


def lumbering(body, frames, roll):
    """Pas de brute : tout le poids tombe d'un côté puis de l'autre."""
    out, last = [], len(frames) - 1
    for k, frame in enumerate(frames):
        t = k / last
        _, at = body.solve(frame)
        new = frame.copy()
        w = math.cos(math.tau * t)
        new.hips.x += .05 * roll / 6 * math.sin(math.tau * t)
        for part, amount in (("hips", .4), ("spine", .8), ("chest", 1), ("head", .3)):
            new.turn[part] = rot(roll * amount * math.sin(math.tau * t), "Y") @ rot(-roll * amount * w, "Z") @ new.turn[part]
        for s in "lr":
            for part in ("upperarm", "lowerarm", "wrist", "hand"):
                new.turn[f"{part}.{s}"] = rot(roll * math.sin(math.tau * t), "Y") @ rot(-roll * w, "Z") @ new.turn[f"{part}.{s}"]
            body.plant(new, s, at[f"foot.{s}"], Vector((.25 if s == "l" else -.25, -1, .1)))
        out.append(new)
    return out


def hover(body, seconds, lean, height, trail):
    """Le spectre ne marche pas : il glisse, les jambes pendantes, les bras à la traîne."""
    count, out = round(seconds * FPS), []
    for k in range(count + 1):
        t = k / count
        w = lambda n, s=0.0: math.sin(math.tau * (n * t + s))
        back = .10 + trail
        p = with_(STANCE, hips=(.02 * w(1), 0, height + .045 * w(1, .25)), yaw=4 * w(1), look=-3 * w(1), twist=3 * w(1, .2), lean=lean + 2 * w(1, .1), nod=-lean * .6,
                  l=(.330 + .02 * w(1), -.30 + trail * .9, 1.360 + .05 * w(1, .1)), r=(-.330 + .02 * w(1), -.30 + trail * .9, 1.330 + .05 * w(1, .4)), lp=(1, .5, 0), rp=(-1, .5, 0), blade=(0, -.7, -.7),
                  fl=(.09, back + .05 * w(1, .3), height + .02), fr=(-.09, back + .10 + .05 * w(1, .6), height - .01), tl=52, tr=58, out=(4, -4))
        out.append(pose(body, p))
    return out


GHOST = with_(STANCE, hips=(0, 0, .13), yaw=0, look=0, twist=0, lean=6, nod=-4, l=(.330, -.280, 1.360), r=(-.330, -.280, 1.330), lp=(1, .5, 0), rp=(-1, .5, 0), blade=(0, -.7, -.7), fl=(.09, .12, .15), fr=(-.09, .22, .12), tl=52, tr=58, out=(4, -4))


def haunt(b, kind):
    """Gestes du spectre : il se jette sur sa proie, ou se dresse et hurle."""
    if kind == "touch":
        return acted(b, 1.15, GHOST,
                     (.36, "io", dict(level=1, hips=(0, .22, .24), lean=-12, nod=-8, l=(.460, .060, 1.900), r=(-.460, .060, 1.880), blade=(0, .3, 1))),
                     (.42, "io", dict(hips=(0, .24, .26))),
                     (.50, "in", dict(hips=(0, -.46, .12), lean=34, nod=-20, l=(.100, -.760, 1.660), r=(-.100, -.760, 1.640), blade=(0, -.9, -.3), fl=(.09, .46, .22), fr=(-.09, .56, .18))),
                     (.64, "out", dict(hips=(0, -.48, .10), l=(.030, -.560, 1.460), r=(-.030, -.560, 1.440))),
                     (1, "io", dict(home=True)))
    frames = acted(b, 1.8, GHOST,
                   (.20, "io", dict(hips=(0, .02, .04), lean=30, nod=14, l=(.160, -.340, 1.500), r=(-.160, -.340, 1.500))),
                   (.44, "io", dict(level=1, hips=(0, 0, .40), lean=-16, nod=-26, l=(.720, .020, 1.960), r=(-.720, .020, 1.960), blade=(-.4, 0, 1), fl=(.09, .10, .42), fr=(-.09, .20, .40))),
                   (.78, "lin", dict(hips=(0, 0, .43), nod=-22)),
                   (1, "io", dict(home=True)))
    for k, frame in enumerate(frames):
        if .42 < k / (len(frames) - 1) < .80:
            frame.turn["head"] = rot(3 * math.sin(k * 2.6), "Z") @ frame.turn["head"]
    return frames


# ------------------------------------------------------------------ la bibliothèque

def gait_frames(body, action):
    """Relit un clip déjà posé sur notre squelette (les allures) pour en tirer des variantes."""
    armature, scene = body.armature, bpy.context.scene
    armature.animation_data.action = action
    frames = []
    for f in range(round(action.frame_range[0]), round(action.frame_range[1]) + 1):
        scene.frame_set(f)
        turn = {n: armature.pose.bones[n].matrix.to_3x3().normalized() @ body.rest[n].to_3x3().normalized().inverted() for n in OURS}
        frames.append(Frame(turn, armature.pose.bones["hips"].matrix.translation - body.head["hips"]))
    armature.animation_data.action = None
    return frames


def add_combats(armature, actions, folder):
    b = Body(armature)
    data = armature.animation_data_create()
    lib = read(folder, b)
    named = dict(actions)
    sword, fists, claws = pose(b, SWORD), pose(b, FISTS), pose(b, CLAWS)
    move = lambda clip, seconds, *beats, keep=.6: b.seat(anchored(upright(b, timed(clip, seconds, *beats)), keep))
    raw = lambda clip, seconds, keep: b.seat(anchored(timed(clip, seconds), keep))
    undead = b.seat(upright(b, [sample(lib["Zombie_Idle_Loop"], 0)], 22, .5))[0]
    made = {
        # Gardes.
        "Guard_Sword": breathing(b, 2.6, SWORD), "Melee_2H_Idle": breathing(b, 2.8, HAFT), "Melee_Unarmed_Idle": breathing(b, 1.5, FISTS, sway=.018, bob=.014),
        "Ranged_Bow_Idle": breathing(b, 3.0, ARCHER), "Guard_Dual": breathing(b, 2.2, BLADES, sway=.016),
        "Ready_Strike": breathing(b, 1.8, READY, sway=.010, bob=.010), "Ready_Heavy": breathing(b, 2.0, READY_HEAVY, sway=.010, bob=.010), "Ready_Thrust": breathing(b, 1.8, READY_THRUST, sway=.010, bob=.010),
        "Goblin_Guard": breathing(b, 1.3, SNEAKY, sway=.030, bob=.018, breath=1.6), "Goblin_Idle": breathing(b, 4.0, with_(SNEAKY, hips=(0, .08, -.24), lean=28), sway=.026, bob=.010, look=((0, 0), (.15, 34), (.38, 34), (.48, -40), (.72, -36), (.84, 0), (1, 0)), turns=4),
        "Brute_Idle": breathing(b, 3.6, BRUTE, sway=.030, bob=.016, breath=2.2), "Brute_Guard": breathing(b, 2.4, CLUB, sway=.028, bob=.018, breath=2.0),
        "Claw_Guard": breathing(b, 1.8, CLAWS, sway=.024, bob=.018, breath=1.8),
        "Shade_Idle": hover(b, 3.2, 6, .13, .02), "Shade_Glide": hover(b, 2.0, 30, .15, .26), "Shade_Touch": haunt(b, "touch"), "Shade_Wail": haunt(b, "wail"),
        # Épée, dague.
        "Melee_1H_Attack_Chop": settle(move(lib["Sword_Attack"], 1.05, (.36, .17), (.50, .275), (.74, .55)), sword),
        "Melee_1H_Attack_Slice_Diagonal": settle(move(lib["Sword_Regular_A"] + lib["Sword_Regular_A_Rec"], .95, (.38, .115), (.50, .17), (.66, .34)), sword),
        "Melee_1H_Attack_Slice_Horizontal": settle(move(lib["Sword_Regular_B"] + lib["Sword_Regular_B_Rec"], 1.0, (.38, .125), (.50, .185), (.66, .36)), sword, into=.22),
        "Melee_1H_Attack_Stab": stab(b),
        "Melee_1H_Attack_Jump_Chop": settle(move(lib["Sword_Regular_C"], 1.35, (.30, .10), (.50, .36), (.70, .55), (1, .85), keep=1), sword, into=.18),
        # Deux lames.
        "Melee_Dualwield_Attack_Chop": twin(b, True), "Melee_Dualwield_Attack_Slice": twin(b, False), "Melee_Dualwield_Attack_Stab": twin_stab(b),
        # Hache, masse, bâton.
        "Melee_2H_Attack_Chop": chop_two(b), "Melee_2H_Attack_Slice": slice_two(b), "Melee_2H_Attack_Stab": thrust_two(b), "Melee_2H_Attack_Spin": spin_two(b),
        # Poings, pied.
        "Melee_Unarmed_Attack_Punch_A": settle(move(lib["Punch_Cross"], .85, (.36, .13), (.50, .33), (.62, .5)), fists),
        "Punch_Jab": settle(move(lib["Punch_Jab"], .70, (.34, .12), (.50, .36), (.62, .5)), fists),
        "Punch_Hook": settle(move(lib["Melee_Hook"] + lib["Melee_Hook_Rec"], 1.0, (.38, .16), (.50, .245), (.64, .42)), fists),
        "Melee_Unarmed_Attack_Kick": kick(b),
        # Se couvrir.
        "Melee_Block": acted(b, 1.0, SWORD, (.24, "out", dict(hips=(0, .10, -.16), lean=12, l=(.110, -.420, 1.700), r=(-.110, -.380, 1.500), blade=(.75, -.30, .75), lp=(1, .2, -.8), nod=8)),
                             (.72, "lin", dict(hips=(0, .11, -.17))), (1, "io", dict(home=True))),
        "Melee_Blocking": breathing(b, 2.4, with_(SWORD, hips=(0, .10, -.16), lean=12, l=(.110, -.420, 1.700), r=(-.110, -.380, 1.500), blade=(.75, -.30, .75), nod=8), sway=.008),
        "Melee_Block_Attack": acted(b, 1.0, SWORD, (.36, "io", dict(hips=(0, .15, -.16), twist=22, look=-4, lean=10, l=(.300, -.140, 1.600), lp=(1, .5, 0), r=(-.330, -.130, 1.340))),
                                    (.50, "in", dict(hips=(0, -.30, -.20), yaw=-34, twist=-26, look=56, level=1, lean=20, l=(.040, -.700, 1.760), lp=(1, .2, -.7), fl=(.135, -.56, 0), tr=34, r=(-.350, .020, 1.300))),
                                    (.64, "out", dict(hips=(0, -.29, -.20))), (1, "io", dict(home=True))),
        "Melee_Block_Hit": acted(b, .6, SWORD, (.16, "out", dict(hips=(0, .20, -.20), lean=2, nod=12, l=(.130, -.280, 1.640), r=(-.130, -.260, 1.460), blade=(.75, -.30, .75))), (.45, "io", dict(hips=(0, .18, -.19), lean=12)), (1, "io", dict(home=True))),
        "Dodge_Roll": settle(raw(lib["Roll"], 1.0, .35), sword, into=.10, back=.22),
        "Back_Step": acted(b, .8, SWORD, (.20, "io", dict(hips=(0, -.02, -.24), lean=24)), (.46, "out", dict(hips=(0, .40, .02), lean=-4, tilt=-6, fl=(.15, .16, .16), fr=(-.18, .56, .14), tl=20, tr=24, l=(.420, -.300, 1.560), r=(-.420, -.260, 1.520))),
                           (.64, "in", dict(hips=(0, .46, -.24), lean=20, tilt=0, fl=(.15, .20, 0), fr=(-.18, .70, 0), tl=0, tr=0)), (1, "io", dict(home=True))),
        "Sneak_Leap": spring(b),
        # Arc et jets.
        "Ranged_Bow_Draw": draw_bow(b, 1.2, release=False), "Ranged_Bow_Draw_Up": draw_bow(b, 1.2, 38, release=False), "Ranged_Bow_Release": draw_bow(b, 1.5), "Ranged_Bow_Release_Up": draw_bow(b, 1.5, 38),
        "Throw": settle(move(lib["OverhandThrow"], 1.1, (.34, .19), (.50, .275), (.70, .55)), sword),
        # Magie.
        "Ranged_Magic_Shoot": cast(b, "shoot"), "Ranged_Magic_Spellcasting": cast(b, "burst"), "Ranged_Magic_Raise": cast(b, "raise"), "Ranged_Magic_Summon": cast(b, "mend"),
        "Use_Item": settle(move(lib["Consume"], 1.4, (.5, .42)), sword, into=.14, back=.20),
        # Coups reçus et chutes.
        "Hit_A": struck(b, 0), "Hit_B": struck(b, 1), "Hit_C": struck(b, -1), "Hit_Heavy": struck(b, 0, True),
        "Death_A": timed(lib["Death01"], 1.55, (.75, .60), (1, .85)), "Death_B": settle(timed(lib["Hit_Knockback"], 1.25), pose(b, with_(SWORD, lean=24)), into=.12, back=0), "Death_C": collapse(b),
        # Monstres.
        "Brute_Slam": brute(b, "slam"), "Brute_Swing": brute(b, "swing"), "Brute_Stomp": brute(b, "stomp", BRUTE), "Brute_Roar": brute(b, "roar"),
        "Claw_Rend": rend(b), "Claw_Leap": leap(b), "Claw_Howl": bay(b),
        "Undead_Idle": b.seat(upright(b, timed(lib["Zombie_Idle_Loop"], 2.2), 22, .5)), "Undead_Walk": b.seat(upright(b, timed(lib["Zombie_Walk_Fwd_Loop"], 1.55), 22, .5)),
        "Undead_Claw": settle(move(lib["Zombie_Scratch"], 1.3, (.36, .27), (.50, .37), (.72, .65)), undead),
        # Métiers.
        "Work_Chop": fell(b), "Work_Mine": pick(b), "Work_Pluck": pluck_high(b), "Work_Skin": skin(b),
        "Ride_Walk": ride(b, "walk"), "Ride_Trot": ride(b, "trot"), "Ride_Gallop": ride(b, "gallop"),
    }
    walk, run = gait_frames(b, named["Gait_Walk"]), gait_frames(b, named["Gait_Run"])
    made["Goblin_Walk"] = bent(b, timed(walk, .85), .15, .95, 26, 1.35, 10)
    made["Goblin_Run"] = bent(b, timed(run, .54), .13, 1.0, 26, 1.3, 14)
    made["Brute_Walk"] = lumbering(b, bent(b, timed(walk, 1.45), .08, .95, 13, 1.75, 17, swing=.4), 7)
    made["Brute_Run"] = lumbering(b, bent(b, timed(run, .84), .09, 1.05, 20, 1.6, 20, swing=.4), 8)
    made["Claw_Walk"] = bent(b, timed(walk, 1.15), .12, 1.1, 27, 1.4, 14, swing=-.3)
    made["Claw_Run"] = bent(b, timed(run, .58), .15, 1.25, 44, 1.3, 10, swing=-.4)
    for name in ("Death_A", "Death_B"):
        lie_down(b, made[name])

    for name, frames in made.items():
        for old in [a for a in actions if a[0] == name]:
            actions.remove(old)
        actions.append((name, write(b, name, frames)))
    data.action = None
    for bone in armature.pose.bones:
        bone.matrix_basis.identity()
    return set(made)


def lie_down(body, frames):
    """Au sol, notre torse est plus épais que celui d'origine : ni enfoncé, ni flottant."""
    for frame in frames:
        turn, at = body.solve(frame)
        lows = [at[n].z - r for n, r in (("hips", .155), ("chest", .175), ("head", .02), ("lowerleg.l", .07), ("lowerleg.r", .07), ("foot.l", .055), ("foot.r", .055), ("wrist.l", .045), ("wrist.r", .045), ("lowerarm.l", .05), ("lowerarm.r", .05), ("toes.l", .02), ("toes.r", .02))]
        low = min(lows)
        if low < 0 or at["hips"].z < .45:
            frame.hips.z -= low
    return frames


def write(body, name, frames):
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    armature = body.armature
    armature.animation_data.action = action
    upright, last, track = body.rest["hips"].to_3x3().inverted(), {}, []
    for bone in armature.pose.bones:
        bone.rotation_mode = "QUATERNION"
    for k, frame in enumerate(frames):
        turn, at = body.solve(frame)
        track.append(at)
        for bone in body.bones:
            up, rest = body.up[bone.name], body.rest[bone.name].to_3x3().normalized()
            value = (rest.inverted() @ (turn[up].inverted() if up else I3) @ turn[bone.name] @ rest).to_quaternion()
            if bone.name in last and value.dot(last[bone.name]) < 0:
                value = -value
            last[bone.name] = value
            target = armature.pose.bones[bone.name]
            target.rotation_quaternion = value
            target.keyframe_insert("rotation_quaternion", frame=k)
        hips = armature.pose.bones["hips"]
        hips.location = upright @ frame.hips
        hips.keyframe_insert("location", frame=k)
    if name.endswith(("_Walk", "_Run")) and not name.startswith("Ride"):
        speeds = sorted((n[f"toes.{s}"].y - a[f"toes.{s}"].y) * FPS for a, n in zip(track, track[1:]) for s in "lr" if a[f"toes.{s}"].z < body.head["toes.l"].z + .06)
        print(f"ALLURE : {name} {speeds[len(speeds) // 2] if speeds else 0:.2f} unités/s, {(len(frames) - 1) / FPS:.2f} s")
    return action
