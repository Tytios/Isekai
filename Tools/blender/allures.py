"""Marche, course, sprint et garde : animations réalistes transférées sur notre squelette.

Les allures KayKit n'ont aucune rotation du bassin ni des épaules : seules les jambes semblaient
vivre. Celles de l'Universal Animation Library (Quaternius, CC0) ont de vraies torsions du buste.

Les deux squelettes sont au repos en T, dans le même repère : chaque os reprend la rotation que son
équivalent a faite depuis ce repos. Les longueurs restent les nôtres.
"""
import math
import os

import bpy
from mathutils import Matrix, Quaternion, Vector

SOURCE = "Universal_Locomotion.glb"

# Clip d'origine → nom dans notre bibliothèque.
CLIPS = {"Walk_Loop": "Gait_Walk", "Walk_Formal_Loop": "Gait_Stroll", "Sword_Idle": "Guard_Sword"}

# Courses d'origine : 6 et 9 m/s, donc au ralenti aux vitesses du jeu (4,2 et 7,1 m/s). On raccourcit
# la foulée en mêlant un peu de marche aux jambes, bien moins au buste et aux bras.
# Nom → (course, part de course dans les jambes, dans le haut du corps, images par cycle).
RUNS = {"Gait_Run": ("Jog_Fwd_Loop", .38, .75, 17), "Gait_Sprint": ("Sprint_Loop", .80, .95, 16)}
LEGS = ("thigh", "calf", "foot", "ball")

BONES = {"hips": "pelvis", "spine": "spine_02", "chest": "spine_03", "head": "Head"}
for side in "lr":
    BONES.update({f"upperarm.{side}": f"upperarm_{side}", f"lowerarm.{side}": f"lowerarm_{side}", f"wrist.{side}": f"hand_{side}", f"hand.{side}": f"hand_{side}",
                  f"upperleg.{side}": f"thigh_{side}", f"lowerleg.{side}": f"calf_{side}", f"foot.{side}": f"foot_{side}", f"toes.{side}": f"ball_{side}"})


def read_source(folder):
    """Rotations (depuis le repos) et déplacement du bassin, image par image, pour chaque clip."""
    before, known = set(bpy.data.objects), set(bpy.data.actions)
    bpy.ops.import_scene.gltf(filepath=os.path.join(folder, SOURCE))
    source = next(o for o in bpy.data.objects if o not in before and o.type == "ARMATURE")
    source.animation_data.action = None
    rest = {b.name: b.matrix_local.copy() for b in source.data.bones}
    leg = rest["thigh_l"].translation.z - rest["foot_l"].translation.z
    tracks, clips = list(source.animation_data.nla_tracks), {}
    for clip in [*CLIPS, *(run[0] for run in RUNS.values())]:
        for track in tracks:
            track.mute = track.name != clip
        strip = next(t for t in tracks if t.name == clip).strips[0]
        frames = []
        for frame in range(round(strip.frame_start), round(strip.frame_end) + 1):
            bpy.context.scene.frame_set(frame)
            pose = {n: source.pose.bones[n].matrix.copy() for n in set(BONES.values())}
            turns = {n: m.to_3x3().normalized() @ rest[n].to_3x3().normalized().inverted() for n, m in pose.items()}
            frames.append((turns, pose["pelvis"].translation - rest["pelvis"].translation))
        clips[clip] = frames
    for obj in [o for o in bpy.data.objects if o not in before]:
        bpy.data.objects.remove(obj)
    for action in [a for a in bpy.data.actions if a not in known]:
        bpy.data.actions.remove(action)
    at = {n: m.translation for n, m in rest.items()}
    return clips, leg, {s: (at[f"calf_{s}"] - at[f"thigh_{s}"], at[f"foot_{s}"] - at[f"calf_{s}"]) for s in "lr"}


def sample(frames, t):
    """Pose à l'instant t (0 à 1) d'un cycle dont la dernière image répète la première."""
    x = (t % 1) * (len(frames) - 1)
    k, u = int(x), x - int(x)
    (a, p), (b, q) = frames[k], frames[k + 1]
    return {n: a[n].to_quaternion().slerp(b[n].to_quaternion(), u) for n in a}, p.lerp(q, u)


def shorten(walk, run, legs, upper, count):
    """Course à foulée réduite : marche et course, recalées sur les mêmes appuis, puis mêlées."""
    gap = lambda shift: sum(sample(walk, t / 16)[0][n].rotation_difference(sample(run, t / 16 + shift)[0][n]).angle ** 2 for t in range(16) for n in ("thigh_l", "thigh_r"))
    shift = min((n / 32 for n in range(32)), key=gap)
    frames = []
    for n in range(count + 1):
        (a, p), (b, q) = sample(walk, n / count), sample(run, n / count + shift)
        frames.append(({k: a[k].slerp(b[k], legs if k.startswith(LEGS) else upper).to_matrix() for k in a}, p.lerp(q, legs)))
    return frames


# Les clips d'origine marchent buste droit, presque au garde-à-vous. On les assouplit.
# Nom → (penché en avant, en degrés ; ampleur des bras ; ampleur de la torsion du buste).
SUPPLE = {"Gait_Walk": (5, 1.35, 1.5), "Gait_Stroll": (3, 1.2, 1.3), "Gait_Run": (8, 1.25, 1.6), "Gait_Sprint": (9, 1.15, 1.35)}
CHAINS = [("spine_02", "pelvis"), ("spine_03", "spine_02")] + [(f"{part}_{s}", above.format(s=s)) for s in "lr" for part, above in (("upperarm", "spine_03"), ("lowerarm", "upperarm_{s}"), ("hand", "lowerarm_{s}"))]


def loosen(poses, lean, arms, twist):
    """Penche le corps vers l'avant et amplifie bras et épaules autour de leur position moyenne.

    Les jambes gardent leurs rotations : les appuis, donc la vitesse au sol, ne changent pas.
    """
    local = [{n: (turns[up].inverted() @ turns[n]).to_quaternion() for n, up in CHAINS} for turns, _ in poses]
    mean = {}
    for n, _ in CHAINS:
        first, total = local[0][n], Quaternion((0, 0, 0, 0))
        for pose in local[:-1]:
            total = total + (pose[n] if pose[n].dot(first) >= 0 else -pose[n])
        mean[n] = total.normalized()
    frames = []
    for (turns, shift), pose in zip(poses, local):
        tilt = lambda part: Matrix.Rotation(math.radians(lean * part), 3, "X")
        new = dict(turns)
        new["pelvis"] = tilt(.35) @ turns["pelvis"]
        for n, up in CHAINS:
            gap = mean[n].rotation_difference(pose[n]) if mean[n].dot(pose[n]) >= 0 else mean[n].rotation_difference(-pose[n])
            axis, angle = gap.to_axis_angle()
            gain = twist if n.startswith("spine") else arms if n.startswith("upperarm") else 1
            new[n] = new[up] @ (mean[n] @ Quaternion(axis, angle * gain)).to_matrix()
            if n.startswith("spine"):
                new[n] = tilt(.33) @ new[n]
        new["Head"] = tilt(.3) @ turns["Head"]
        frames.append((new, shift))
    return frames


# Accroupi : le bassin descend, les pieds gardent leur trajet (un peu raccourci), les genoux se plient pour suivre.
# Nom → (clip d'origine, descente en part de jambe, longueur du pas, buste penché, bras ramenés, en degrés).
SNEAKS = {"Gait_Sneak": ("Walk_Loop", .30, .85, 36, -20), "Sneak_Idle": ("Sword_Idle", .36, 1, 34, -16)}


def crouch(poses, legs, drop, stride, lean, arms):
    turn = lambda degrees: Matrix.Rotation(math.radians(degrees), 3, "X")
    forward = Vector((0, -1, 0))
    frames = []
    for turns, shift in poses:
        new = dict(turns)
        for s in "lr":
            thigh, calf = legs[s]
            upper, lower = turns[f"thigh_{s}"] @ thigh, turns[f"calf_{s}"] @ calf
            foot = upper + lower
            down = (thigh.length + calf.length) * drop
            foot = Vector((foot.x * 1.15, foot.y * stride, foot.z + down))
            reach = min(foot.length, (thigh.length + calf.length) * .999)
            along = foot.normalized()
            # Le genou reste devant, dans le plan de la jambe.
            out = (forward - along * forward.dot(along)).normalized()
            near = (thigh.length ** 2 - calf.length ** 2 + reach ** 2) / (2 * reach)
            knee = along * near + out * math.sqrt(max(0, thigh.length ** 2 - near ** 2))
            new[f"thigh_{s}"] = upper.rotation_difference(knee).to_matrix() @ turns[f"thigh_{s}"]
            new[f"calf_{s}"] = lower.rotation_difference(along * reach - knee).to_matrix() @ turns[f"calf_{s}"]
            for part in ("upperarm", "lowerarm", "hand"):
                new[f"{part}_{s}"] = turn(arms) @ turns[f"{part}_{s}"]
        new["pelvis"] = turn(lean * .45) @ turns["pelvis"]
        new["spine_02"] = turn(lean * .8) @ turns["spine_02"]
        new["spine_03"] = turn(lean) @ turns["spine_03"]
        # Il regarde devant lui, pas ses pieds.
        new["Head"] = turn(lean * .15) @ turns["Head"]
        frames.append((new, shift))
    return frames


# Les bras d'origine contournent un corps plus large que les nôtres : coudes écartés, épaules de lutteur.
# Nom → (écart moyen du bras vers l'extérieur, de l'avant-bras, en degrés ; part gardée du balancement de côté).
TUCK = {"Gait_Walk": (6, -1, .35), "Gait_Stroll": (6, 0, .6), "Gait_Run": (10, -4, .55), "Gait_Sprint": (13, -4, .6), "Gait_Sneak": (9, 0, .5), "Sneak_Idle": (9, 0, .5)}


def tuck(poses, upper, fore, keep):
    """Ramène les bras le long du corps. Le balancement d'avant en arrière, lui, ne change pas."""
    frames = [(dict(turns), shift) for turns, shift in poses]
    for s, side in (("l", 1), ("r", -1)):
        for part, wanted, below in (("upperarm", upper, ("upperarm", "lowerarm", "hand")), ("lowerarm", fore, ("lowerarm", "hand"))):
            aims = [turns[f"{part}_{s}"] @ Vector((side, 0, 0)) for turns, _ in frames]
            out = [math.asin(max(-1, min(1, a.x * side))) for a in aims]
            mean = sum(out[:-1]) / (len(out) - 1)
            for (turns, _), aim, angle in zip(frames, aims, out):
                angle = math.radians(wanted) + (angle - mean) * keep
                flat = Vector((0, aim.y, aim.z)).normalized() * math.cos(angle)
                turn = aim.rotation_difference(Vector((math.sin(angle) * side, flat.y, flat.z))).to_matrix()
                for name in below:
                    turns[f"{name}_{s}"] = turn @ turns[f"{name}_{s}"]
    return frames


def add_gaits(armature, actions, folder):
    clips, leg, legs = read_source(folder)
    fps = bpy.context.scene.render.fps
    bones = list(armature.data.bones)
    rest = {b.name: b.matrix_local.copy() for b in bones}
    turned = {n: m.to_3x3().normalized() for n, m in rest.items()}
    ratio = (rest["upperleg.l"].translation.z - rest["foot.l"].translation.z) / leg
    data = armature.animation_data_create()
    made = {name: clips[clip] for clip, name in CLIPS.items()}
    made.update({name: shorten(clips["Walk_Loop"], clips[run], legs, upper, count) for name, (run, legs, upper, count) in RUNS.items()})
    for name, parameters in SUPPLE.items():
        made[name] = loosen(made[name], *parameters)
    for name, (clip, *bend) in SNEAKS.items():
        made[name] = crouch(clips[clip], legs, *bend)
    for name, parameters in TUCK.items():
        made[name] = tuck(made[name], *parameters)
    for name, poses in made.items():
        frames, heads = [], []
        for turns, shift in poses:
            turn, at, basis = {}, {}, {}
            for bone in bones:
                parent = bone.parent.name if bone.parent else None
                above = turn[parent] if parent else Matrix.Identity(3)
                offset = rest[bone.name].translation - (rest[parent].translation if parent else Vector())
                at[bone.name] = (at[parent] if parent else Vector()) + above @ offset
                if bone.name == "hips":
                    at["hips"] += shift * ratio
                mine = turns[BONES[bone.name]] if bone.name in BONES else above
                turn[bone.name] = mine
                basis[bone.name] = (turned[bone.name].inverted() @ above.inverted() @ mine @ turned[bone.name]).to_quaternion()
            frames.append((basis, shift * ratio))
            heads.append(at)
        # Nos jambes n'ont pas tout à fait les proportions d'origine : l'appui le plus bas touche le sol.
        sink = min(h[f"{part}.{s}"].z - rest[f"{part}.{s}"].translation.z for h in heads for part in ("foot", "toes") for s in "lr")
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        data.action = action
        for bone in armature.pose.bones:
            bone.rotation_mode = "QUATERNION"
        last = {}
        for frame, (basis, shift) in enumerate(frames):
            for bone in armature.pose.bones:
                value = basis[bone.name]
                if bone.name in last and value.dot(last[bone.name]) < 0:
                    value = -value  # même rotation, sans grand tour entre deux clés
                last[bone.name] = value
                bone.rotation_quaternion = value
                bone.keyframe_insert("rotation_quaternion", frame=frame)
            hips = armature.pose.bones["hips"]
            hips.location = turned["hips"].inverted() @ (shift - Vector((0, 0, sink)))
            hips.keyframe_insert("location", frame=frame)
        actions.append((name, action))
        if name.startswith("Gait"):
            # Vitesse au sol sans glissement : celle du pied quand il est en appui.
            speeds = []
            for a, b in zip(heads, heads[1:]):
                for s in "lr":
                    if a[f"toes.{s}"].z - sink < rest[f"toes.{s}"].translation.z + .05:
                        speeds.append((b[f"toes.{s}"].y - a[f"toes.{s}"].y) * fps)
            speeds.sort()
            print(f"ALLURE : {name}, {len(frames)} images, {speeds[len(speeds) // 2]:.2f} unités/s, bassin {-sink:+.3f}")
    data.action = None
    for bone in armature.pose.bones:
        bone.matrix_basis.identity()
    return set(made)
