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
    "Idle_Calm": dict(l=((.280, -.045, 1.165), (.10, 1, 0)), r=((-.285, -.075, 1.170), (-.10, 1, 0)), seconds=9, look=((.0, 0), (.25, 0), (.36, 24), (.52, 20), (.64, -16), (.80, -12), (.90, 0)), nod=2),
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


# Cueillette : on s'agenouille, la main écarte les feuilles, cherche la tige et tire ; elle file droit à la
# sacoche, sur la hanche, puis on se relève. Jamais vers le visage : on aurait cru qu'il mangeait l'herbe. Le jeu cale ses bruits et la
# disparition de la plante sur ces moments (WorldController.Trades.cs).
# (moment, accroupissement de 0 à 1, poignet droit [None : le long du corps], buste tourné, tête (haut/bas), tête (côté))
GATHER = (
    (0, 0, None, 0, 2, 0),
    (.17, .94, (-.170, -.520, .420), 6, 10, -4),
    (.24, 1, (-.080, -.640, .215), 12, 12, -8),
    (.29, 1, (-.150, -.625, .225), 12, 12, -11),
    (.34, 1, (-.030, -.650, .215), 14, 12, -4),
    (.40, 1, (-.085, -.645, .195), 13, 13, -8),
    (.45, 1, (-.090, -.625, .255), 11, 12, -8),
    (.50, .98, (-.165, -.520, .470), 5, 10, -12),
    (.59, .96, (-.300, -.300, .600), -4, 14, -24),
    (.68, .92, (-.290, -.060, .730), -10, 14, -30),
    (.75, .84, (-.278, -.030, .765), -9, 10, -26),
    (1, 0, None, 0, 2, 0),
)
GATHER_FRAMES = 84


def add_gather(armature, actions):
    solver = Solver(armature)
    data = armature.animation_data_create()
    rot = lambda degrees, axis: Matrix.Rotation(math.radians(degrees), 3, axis)
    upper, lower = solver.length("upperarm.l", "lowerarm.l"), solver.length("lowerarm.l", "wrist.l")
    thigh, shin = solver.length("upperleg.l", "lowerleg.l"), solver.length("lowerleg.l", "foot.l")
    up_axis = solver.rest["hips"].to_3x3().inverted()
    calm = POSES["Idle_Calm"]
    # Au sol : la main droite devant le pied, la gauche posée sur le genou.
    down = {"l": (Vector((.240, -.440, .800)), Vector((.8, .6, .2))), "r": (None, Vector((-1, .5, .2)))}
    action = bpy.data.actions.new("Gather")
    action.use_fake_user = True
    data.action = action
    for frame in range(0, GATHER_FRAMES + 1, 2):
        t = frame / GATHER_FRAMES
        for (t0, *a), (t1, *b) in zip(GATHER, GATHER[1:]):
            if t0 <= t <= t1:
                u = (t - t0) / (t1 - t0)
                u = u * u * (3 - 2 * u)
                low, twist, nod, look = (a[k] + (b[k] - a[k]) * u for k in (0, 2, 3, 4))
                rest = calm["r"][0]
                picking = Vector(a[1] or rest).lerp(Vector(b[1] or rest), u)
                break
        hips = Vector((.034 * (1 - low), .010 + .060 * low, -.020 - .560 * low))
        turns = {
            "hips": rot(3.2 * (1 - low), "Y") @ rot(16 * low, "X") @ rot(.6 * twist, "Z"),
            "spine": rot(1.5 + 13 * low, "X"),
            "chest": rot(1.5 + 15 * low, "X") @ rot(twist, "Z"),
            "head": rot(nod, "X") @ rot(look, "Z"),
        }
        aims = {}
        for side, sign in (("l", 1), ("r", -1)):
            stand, pole = Vector(calm[side][0]), Vector(calm[side][1])
            floor, bent = down[side]
            wrist = stand.lerp(floor, low) if side == "l" else picking
            pole = pole.normalized().lerp(bent.normalized(), low)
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


def level_mug(solver, basis, weight, tilt, aside=False):
    """Tourne le poing droit pour que la chope qu'il tient reste droite, que l'avant-bras monte ou descende.

    Dans la main au repos (bras en croix), la chope a son ouverture vers l'avant, −Y. tilt : degrés dont
    elle penche vers le buveur (aside : vers sa gauche, pour verser). weight : de 0 (main libre) à 1.
    """
    up = Vector((math.sin(math.radians(tilt)), 0, math.cos(math.radians(tilt)))) if aside else Vector((0, math.sin(math.radians(tilt)), math.cos(math.radians(tilt))))
    above = {}
    for bone in solver.bones:
        name = bone.name
        parent = above[bone.parent.name] if bone.parent else Matrix.Identity(3)
        rest = solver.rest[name].to_3x3()
        wanted = None
        if name == "lowerarm.r":
            # L'avant-bras fait la moitié du chemin : tout au poignet, la peau se vrillerait.
            now = parent @ rest @ basis[name].to_matrix() @ rest.inverted()
            along = (now @ (solver.head["wrist.r"] - solver.head[name])).normalized()
            a = now @ Vector((0, -1, 0))
            a, b = (a - along * a.dot(along)).normalized(), (up - along * up.dot(along)).normalized()
            angle = math.atan2(along.dot(a.cross(b)), a.dot(b))
            wanted = Matrix.Rotation(angle * .5 * weight, 3, along) @ now
        elif name == "wrist.r":
            now = parent @ rest @ basis[name].to_matrix() @ rest.inverted()
            along = now @ Vector((-1, 0, 0))
            along = (along - up * along.dot(up)).normalized()
            # Colonnes : où vont X, Y et Z de la pose de repos.
            straight = Matrix((-along, -up, along.cross(up))).transposed()
            wanted = now.to_quaternion().slerp(straight.to_quaternion(), weight).to_matrix()
        if wanted is not None:
            basis[name] = (rest.inverted() @ parent.inverted() @ wanted @ rest).to_quaternion()
        above[name] = parent @ rest @ basis[name].to_matrix() @ rest.inverted()


# ───────────────────────────── À table (hall de la guilde) ─────────────────────────────
#
# Assis sur un banc de 45 cm, les avant-bras sur la table. Chaque geste part de la pose d'attente et y
# revient : le jeu les enchaîne au hasard, un personnage après l'autre, et la tablée semble vivante.

SEAT_DROP = .485  # le bassin descend jusqu'au banc
SEATED = {"l": ((.250, -.500, 1.150), (.9, .5, -.3)), "r": ((-.250, -.540, 1.165), (-.9, .5, -.3))}

# Clip : durée (s), puis étapes (moment, poignet gauche, poignet droit, penché du buste, tête (haut/bas), tête (côté),
# et au besoin buste penché de côté). None : la main garde sa place sur la table.
# Vers qui l'on se tourne est décidé par le jeu (HeadTurn) : ici, on parle droit devant soi.
_MOUTH = (-.100, -.265, 1.590)
_CHIN = (.075, -.330, 1.420)  # le menton posé sur le poing gauche


def _shakes(start, end, count, low, high, left=None):
    """Les épaules qui sautent de rire : (moment, main gauche, main droite, buste, tête…) en alternance."""
    return [(start + (end - start) * i / (2 * count), left, None, *(high if i % 2 else low)) for i in range(2 * count + 1)]


def _claps(start, end, count):
    out = []
    for i in range(2 * count + 1):
        gap = .020 if i % 2 else .150
        out.append((start + (end - start) * i / (2 * count), (.030 + gap, -.430, 1.420), (-.030 - gap, -.440, 1.400), 2, -2 + 3 * (i % 2), 0))
    return out


def _rub(start, end, center, radius, turns, lean, nod, look):
    """La main droite tourne au-dessus d'un objet posé à sa droite."""
    n = turns * 6
    return [(start + (end - start) * i / n, None, (center[0] + math.cos(i / 6 * math.tau) * radius, center[1] + math.sin(i / 6 * math.tau) * radius * .7, center[2]), lean, nod, look) for i in range(n + 1)]


HOME = (None, None, 6, 6, 0)
SEATED_CLIPS = {
    # ── Parler ──
    # Les deux mains ouvertes : « que veux-tu que je te dise ? »
    "Sit_Talk_B": (4.2, [(0, *HOME), (.14, (.330, -.480, 1.300), (-.330, -.500, 1.300), 8, 2, 4), (.26, (.420, -.420, 1.380), (-.420, -.430, 1.380), 4, -7, -4), (.40, (.400, -.440, 1.330), (-.400, -.450, 1.330), 5, -2, -8), (.54, (.200, -.560, 1.240), (-.200, -.580, 1.240), 11, 5, 4), (.68, (.340, -.480, 1.320), (-.300, -.520, 1.270), 8, 0, 8), (.80, (.220, -.540, 1.200), (-.230, -.560, 1.200), 8, 5, 0), (1, *HOME)]),
    # Le conteur : « il était grand comme ça », puis il abat la bête sur la table.
    "Sit_Tell": (7.0, [(0, *HOME), (.09, (.180, -.540, 1.260), (-.180, -.560, 1.260), 14, -2, 14), (.20, (.160, -.560, 1.300), (-.200, -.540, 1.240), 15, -2, -14), (.30, (.560, -.280, 1.480), (-.560, -.280, 1.480), -2, -9, 0), (.40, (.620, -.200, 1.720), (-.620, -.200, 1.720), -7, -14, 0), (.50, (.600, -.220, 1.760), (-.600, -.220, 1.740), -6, -12, 10), (.56, (.140, -.420, 1.780), (-.120, -.400, 1.820), 0, -8, 0), (.61, (.060, -.600, 1.170), (-.060, -.620, 1.190), 19, 6, 0), (.70, (.080, -.600, 1.180), (-.080, -.620, 1.190), 18, 0, -16), (.82, (.400, -.420, 1.320), (-.400, -.440, 1.320), 6, -5, 10), (1, *HOME)]),
    # Le têtu : l'index pointé, puis planté dans la table, deux fois.
    "Sit_Point": (3.6, [(0, *HOME), (.14, None, (-.200, -.480, 1.500), 6, -2, 0), (.24, None, (-.130, -.660, 1.460), 13, 0, 0), (.40, None, (-.150, -.640, 1.470), 12, 2, 6), (.48, None, (-.190, -.560, 1.300), 11, 4, 0), (.54, None, (-.180, -.580, 1.170), 13, 7, 0), (.61, None, (-.190, -.560, 1.290), 11, 4, 0), (.67, None, (-.180, -.580, 1.170), 13, 7, 0), (.80, None, (-.200, -.560, 1.180), 11, 2, -5), (1, *HOME)]),
    "Sit_Shrug": (2.2, [(0, *HOME), (.30, (.460, -.330, 1.400), (-.460, -.330, 1.400), -1, -4, 10, 4), (.55, (.470, -.320, 1.420), (-.470, -.320, 1.420), -2, -5, 12, 5), (1, *HOME)]),
    # Le secret : penché au milieu de la table, la main en paravent.
    "Sit_Whisper": (4.8, [(0, *HOME), (.14, (.150, -.440, 1.420), (-.200, -.620, 1.140), 26, -10, 0), (.32, (.140, -.450, 1.430), (-.200, -.620, 1.140), 28, -12, 14), (.52, (.150, -.440, 1.420), (-.200, -.620, 1.140), 27, -10, -14), (.72, (.140, -.450, 1.430), (-.200, -.620, 1.140), 28, -12, 6), (.86, None, None, 14, 0, 0), (1, *HOME)]),
    # ── Écouter, répondre ──
    "Sit_Listen": (5.6, [(0, *HOME), (.14, _CHIN, None, 14, -4, 0, 3), (.34, _CHIN, None, 15, 0, 0, 3), (.42, _CHIN, None, 15, 5, 0, 3), (.50, _CHIN, None, 15, -3, 0, 3), (.58, _CHIN, None, 15, 4, 0, 3), (.66, _CHIN, None, 15, -3, 0, 3), (.84, _CHIN, None, 14, -2, 4, 3), (1, *HOME)]),
    "Sit_Nod": (1.8, [(0, *HOME), (.20, None, None, 9, 15, 0), (.38, None, None, 7, -4, 0), (.55, None, None, 9, 13, 0), (.74, None, None, 7, -1, 0), (1, *HOME)]),
    "Sit_No": (2.4, [(0, *HOME), (.18, (.250, -.480, 1.380), None, 3, 2, 24), (.34, (.350, -.460, 1.390), None, 2, 2, -24), (.50, (.230, -.490, 1.380), None, 3, 2, 22), (.66, (.340, -.460, 1.360), None, 3, 3, -18), (.80, None, None, 5, 5, 6), (1, *HOME)]),
    # ── Rire ──
    # Plié en deux, il tape la table du plat de la main.
    "Sit_Laugh_B": (3.4, [(0, *HOME), (.10, None, (-.260, -.480, 1.400), -5, -14, 0), (.18, None, (-.280, -.540, 1.440), 10, -4, 4), (.24, None, (-.260, -.580, 1.150), 22, 14, 6), (.33, None, (-.280, -.540, 1.420), 18, 8, 0), (.39, None, (-.260, -.580, 1.150), 24, 16, -5), (.48, None, (-.280, -.540, 1.400), 19, 9, -4), (.54, None, (-.260, -.580, 1.150), 24, 16, 3), (.68, None, (-.250, -.560, 1.160), 12, -4, 6), (.80, None, None, 3, -6, 4), (1, *HOME)]),
    # Renversé en arrière, une main sur le ventre, les épaules qui sautent.
    "Sit_Laugh_C": (3.6, [(0, *HOME), (.12, (.050, -.290, 1.130), None, -8, -16, 0)] + _shakes(.18, .72, 6, (-12, -24, 5), (-8, -17, -4), (.050, -.290, 1.130)) + [(.84, (.060, -.300, 1.130), None, 2, 0, 0), (1, *HOME)]),
    # ── Trinquer ──
    # La chope frappe la table, va chercher les autres au milieu, puis on boit.
    "Sit_Cheers": (4.6, [(0, *HOME), (.07, None, (-.240, -.520, 1.420), 3, 0, 0), (.115, None, (-.240, -.560, 1.170), 11, 4, 0), (.19, None, (-.230, -.480, 1.560), 3, -4, 0), (.29, None, (-.070, -.700, 1.560), 21, -8, 0), (.33, None, (-.050, -.710, 1.530), 22, -8, 0), (.40, None, (-.090, -.640, 1.560), 16, -8, 0), (.54, None, (-.105, -.270, 1.560), -4, -16, 0), (.74, None, _MOUTH, -9, -24, 0), (.84, None, (-.170, -.380, 1.420), 0, 0, 0), (1, *HOME)]),
    # Deux coups de chope sur la table : « à boire ! », ou « bien dit ! ».
    "Sit_Pound": (2.0, [(0, *HOME), (.16, None, (-.250, -.510, 1.380), 3, -4, 0), (.27, None, (-.250, -.560, 1.170), 11, 5, 0), (.44, None, (-.250, -.510, 1.360), 5, -4, 6), (.55, None, (-.250, -.560, 1.170), 11, 5, 4), (.72, None, (-.250, -.555, 1.170), 9, -2, 0), (1, *HOME)]),
    # ── Le reste de la soirée ──
    # Bras levé vers la serveuse.
    "Sit_Wave": (2.8, [(0, *HOME), (.18, (.420, -.100, 2.080), None, -3, -8, 14, -4), (.32, (.300, -.120, 2.120), None, -3, -8, 16, -5), (.45, (.460, -.100, 2.090), None, -3, -8, 16, -4), (.58, (.300, -.120, 2.120), None, -3, -8, 14, -5), (.72, (.420, -.200, 1.900), None, 0, -4, 8, -2), (1, *HOME)]),
    "Sit_Clap": (3.2, [(0, *HOME)] + _claps(.12, .84, 8) + [(1, *HOME)]),
    # Il se balance avec la musique, la chope qui bat la mesure.
    "Sit_Sway": (6.4, [(0, *HOME)] + [(.10 + .80 * i / 8, None, (-.300, -.470, 1.360 + (.050 if i % 2 else 0)), 3, -7, 0, (11 if i % 2 else -11)) for i in range(9)] + [(1, *HOME)]),
    "Sit_Eat": (4.4, [(0, *HOME), (.12, (.110, -.530, 1.160), (-.080, -.560, 1.170), 15, 18, 0), (.22, (.110, -.530, 1.160), (-.060, -.550, 1.150), 16, 20, 0), (.34, (.110, -.520, 1.160), (-.050, -.290, 1.520), 12, 4, 0), (.42, (.110, -.520, 1.160), (-.060, -.340, 1.470), 11, 5, 0), (.54, (.110, -.530, 1.160), (-.060, -.550, 1.150), 16, 20, 0), (.66, (.110, -.520, 1.160), (-.050, -.290, 1.520), 12, 4, 0), (.78, None, (-.120, -.440, 1.300), 8, 2, 8), (1, *HOME)]),
    # ── Avec ses affaires, posées à sa droite ──
    # Les dés secoués près de l'oreille, jetés au milieu de la table (à 0,56), puis on se penche pour voir.
    "Sit_Dice": (4.0, [(0, *HOME), (.10, None, (-.270, -.600, 1.180), 10, 12, -14), (.20, None, (-.300, -.400, 1.560), 2, -4, -10)]
                 + [(.20 + .024 * i, None, (-.300 + .012 * (i % 2), -.400, 1.560 + (.070 if i % 2 else 0)), 2, -5, -8) for i in range(1, 12)]
                 + [(.53, None, (-.240, -.480, 1.420), 8, 2, -4), (.57, None, (-.130, -.700, 1.260), 17, 10, 0), (.66, None, (-.180, -.640, 1.230), 20, 12, 0), (.84, None, None, 18, 12, 0), (1, *HOME)]),
    # Le doigt suit la ligne, revient, puis tourne la page.
    "Sit_Read": (8.0, [(0, *HOME), (.08, None, (-.400, -.600, 1.170), 12, 16, -24)]
                 + [step for k in range(3) for step in ((.10 + k * .24, None, (-.400, -.620 + .022 * k, 1.165), 12, 17, -26), (.30 + k * .24, None, (-.250, -.620 + .022 * k, 1.165), 12, 17, -18))]
                 + [(.84, None, (-.240, -.600, 1.170), 12, 16, -18), (.88, None, (-.320, -.580, 1.270), 11, 14, -22), (.92, None, (-.410, -.600, 1.180), 12, 15, -24), (1, *HOME)]),
    # Une pièce, puis une autre, empilées devant soi.
    "Sit_Count": (5.6, [(0, *HOME)] + [step for k in range(4) for step in ((.07 + k * .215, None, (-.340, -.620, 1.180), 10, 14, -22), (.12 + k * .215, None, (-.200, -.560, 1.260), 9, 13, -10), (.18 + k * .215, None, (-.040, -.600, 1.170), 10, 16, 0), (.22 + k * .215, None, (-.180, -.570, 1.250), 9, 13, -8))] + [(1, *HOME)]),
    # Le chiffon tourne sur le casque ; un coup d'œil au reflet.
    "Sit_Polish": (5.0, [(0, *HOME)] + _rub(.10, .62, (-.350, -.620, 1.440), .060, 4, 11, 13, -22) + [(.70, None, (-.330, -.500, 1.360), 14, 10, -24), (.82, None, (-.330, -.500, 1.360), 14, 6, -20), (1, *HOME)]),
    "Sit_Pour": (3.6, [(0, *HOME), (.14, None, (-.300, -.620, 1.240), 9, 8, -6), (.30, None, (-.300, -.600, 1.440), 8, 6, -4), (.42, None, (-.290, -.640, 1.480), 10, 10, -2), (.66, None, (-.290, -.640, 1.490), 10, 10, -2), (.76, None, (-.300, -.600, 1.420), 8, 6, -4), (.90, None, (-.300, -.620, 1.240), 8, 8, -6), (1, *HOME)]),
    "Sit_Idle": (9, [(0, None, None, 6, 6, 0), (.22, None, None, 7, 5, 26), (.40, None, None, 6, 4, 22), (.55, None, None, 8, 8, -24), (.74, None, None, 7, 4, -18), (.88, None, None, 6, 7, 0), (1, None, None, 6, 6, 0)]),
    "Sit_Drink": (3.4, [(0, None, None, 6, 6, 0), (.26, None, (-.130, -.300, 1.500), 2, 0, 0), (.36, None, (-.105, -.270, 1.560), -5, -16, 0), (.62, None, (-.100, -.265, 1.590), -8, -22, 0), (.74, None, (-.150, -.340, 1.480), 0, 0, 0), (1, None, None, 6, 6, 0)]),
    "Sit_Laugh": (2.8, [(0, None, None, 6, 6, 0), (.16, (.230, -.420, 1.220), None, -9, -18, 8), (.26, None, None, -4, -10, 6), (.36, (.230, -.420, 1.200), None, -10, -20, -6), (.46, None, None, -4, -10, -8), (.58, (.230, -.430, 1.170), None, -8, -14, 4), (.68, None, None, 2, -2, 4), (1, None, None, 6, 6, 0)]),
    "Sit_Toast": (3.0, [(0, None, None, 6, 6, 0), (.24, None, (-.270, -.460, 1.820), -3, -10, 0), (.40, None, (-.250, -.560, 1.760), 3, -4, 0), (.52, None, (-.270, -.450, 1.830), -3, -10, 0), (.70, None, (-.260, -.480, 1.700), 0, -4, 0), (1, None, None, 6, 6, 0)]),
    "Sit_Talk": (4.6, [(0, None, None, 6, 6, 0), (.15, (.360, -.470, 1.330), None, 9, 0, 14), (.28, (.250, -.540, 1.250), None, 10, 4, 16), (.42, (.420, -.400, 1.360), None, 6, -4, -12), (.56, (.270, -.520, 1.240), None, 9, 4, -16), (.72, (.340, -.460, 1.300), None, 7, 0, 0), (1, None, None, 6, 6, 0)]),
    # Le solitaire : bras croisés sur la table, tête basse ; il jette un œil à la salle, rien de plus.
    "Sit_Brood": (11, [(0, (-.080, -.500, 1.150), (.070, -.545, 1.180), 13, 17, 0), (.30, (-.080, -.500, 1.150), (.070, -.545, 1.180), 14, 19, -3), (.42, (-.080, -.500, 1.150), (.070, -.545, 1.180), 12, 6, 24), (.56, (-.080, -.500, 1.150), (.070, -.545, 1.180), 12, 7, 20), (.68, (-.080, -.500, 1.150), (.070, -.545, 1.180), 14, 18, 2), (1, (-.080, -.500, 1.150), (.070, -.545, 1.180), 13, 17, 0)]),
    # Celui qui a trop bu : la tête sur les bras.
    "Sit_Doze": (7, [(0, (-.110, -.560, 1.150), (.120, -.600, 1.180), 46, 34, 24), (.5, (-.110, -.560, 1.150), (.120, -.600, 1.180), 43, 33, 24), (1, (-.110, -.560, 1.150), (.120, -.600, 1.180), 46, 34, 24)]),
}


# Chope en main : (moment, prise de la main, degrés dont la chope penche vers la bouche).
LEVEL_MUG = {
    "Sit_Drink": [(0, 0, 0), (.08, 1, 0), (.24, 1, 8), (.36, 1, 42), (.62, 1, 72), (.76, 1, 6), (.92, 1, 0), (1, 0, 0)],
    "Sit_Cheers": [(0, 0, 0), (.06, 1, 0), (.42, 1, 0), (.54, 1, 42), (.74, 1, 74), (.84, 1, 6), (.94, 1, 0), (1, 0, 0)],
    "Sit_Eat": [(0, 0, 0), (.08, 1, 0), (.94, 1, 0), (1, 0, 0)],
    "Sit_Polish": [(0, 0, 0), (.08, 1, 0), (.92, 1, 0), (1, 0, 0)],
    "Sit_Pour": [(0, 0, 0), (.10, 1, 0), (.28, 1, 0), (.42, 1, 100), (.66, 1, 108), (.76, 1, 0), (.92, 1, 0), (1, 0, 0)],
    "Sit_Pound": [(0, 0, 0), (.12, 1, 0), (.88, 1, 0), (1, 0, 0)],
    "Sit_Toast": [(0, 0, 0), (.10, 1, 0), (.90, 1, 0), (1, 0, 0)],
    "Sit_Sway": [(0, 0, 0), (.06, 1, 0), (.94, 1, 0), (1, 0, 0)],
}


# Au comptoir, sur un tabouret de 80 cm : mêmes gestes, tout est plus haut, les pieds sur le barreau.
STOOL_LIFT = .52
STOOL_CLIPS = ("Sit_Idle", "Sit_Drink", "Sit_Talk", "Sit_Talk_B", "Sit_Nod", "Sit_Laugh", "Sit_Shrug", "Sit_Clap", "Sit_Cheers", "Sit_Listen", "Sit_No", "Sit_Wave", "Sit_Pound", "Sit_Sway", "Sit_Toast",
               "Sit_Laugh_C", "Sit_Pour", "Sit_Read", "Sit_Count", "Sit_Polish", "Sit_Dice", "Sit_Whisper")


# En selle : jambes de part et d'autre du cheval, mains basses sur les rênes. Au galop, le buste se penche.
RIDE_ANKLE = (.345, -.10)
RIDE_CLIPS = {
    "Ride_Idle": (6, [(0, (.085, -.430, 1.120), (-.085, -.430, 1.120), 2, -2, 0), (.35, (.085, -.425, 1.125), (-.085, -.425, 1.125), 3, -3, 14), (.65, (.085, -.430, 1.120), (-.085, -.430, 1.120), 2, -2, -12), (1, (.085, -.430, 1.120), (-.085, -.430, 1.120), 2, -2, 0)]),
}


def seated_variants():
    """(nom du clip, durée, étapes, décalage vertical) : au banc, puis au tabouret."""
    for name, (seconds, steps) in SEATED_CLIPS.items():
        yield name, seconds, steps, 0
    for name, (seconds, steps) in RIDE_CLIPS.items():
        yield name, seconds, steps, 0
    for name in STOOL_CLIPS:
        seconds, steps = SEATED_CLIPS[name]
        yield name.replace("Sit", "Stool"), seconds, steps, STOOL_LIFT


def add_seated(armature, actions):
    solver = Solver(armature)
    data = armature.animation_data_create()
    rot = lambda degrees, axis: Matrix.Rotation(math.radians(degrees), 3, axis)
    upper, lower = solver.length("upperarm.l", "lowerarm.l"), solver.length("lowerarm.l", "wrist.l")
    thigh, shin = solver.length("upperleg.l", "lowerleg.l"), solver.length("lowerleg.l", "foot.l")
    up_axis = solver.rest["hips"].to_3x3().inverted()
    for name, seconds, steps, lift in seated_variants():
        level = LEVEL_MUG.get(name.replace("Stool", "Sit"), [])
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        data.action = action
        # 24 images par seconde, la cadence de la scène exportée : la durée annoncée est la durée jouée, et le
        # jeu cale dessus ses bruits et ses répliques (TableTalk.Seconds).
        frames = round(seconds * 24)
        # Un coup de chope dure trois images : les gestes vifs sont relevés plus finement.
        for frame in sorted({*range(0, frames, 3 if seconds > 5 else 2), *(round(step[0] * frames) for step in steps), frames}):
            t = frame / frames
            for (t0, *a), (t1, *b) in zip(steps, steps[1:]):
                if t0 <= t <= t1:
                    u = (t - t0) / (t1 - t0)
                    u = u * u * (3 - 2 * u)
                    break
            wrists = {}
            for k, side in enumerate(("l", "r")):
                home = SEATED[side][0]
                wrists[side] = Vector(a[k] or home).lerp(Vector(b[k] or home), u) + Vector((0, 0, lift))
            lean, nod, look = (a[k] + (b[k] - a[k]) * u for k in (2, 3, 4))
            tilt, tilted = (step[5] if len(step) > 5 else 0 for step in (a, b))
            tilt += (tilted - tilt) * u
            breath = math.sin(math.tau * t * max(1, round(seconds / 3)))
            hips = Vector((0, .02, lift - SEAT_DROP))
            turns = {
                "hips": rot(-6, "X"),
                "spine": rot(tilt * .5, "Y") @ rot(lean * .5 + 6, "X"),
                "chest": rot(tilt * .5, "Y") @ rot(lean * .5 - .9 * breath, "X") @ rot(look * .18, "Z"),
                "head": rot(look * .8, "Z") @ rot(-tilt * .4, "Y") @ rot(nod, "X"),
            }
            aims = {}
            for side, sign in (("l", 1), ("r", -1)):
                pole = Vector(SEATED[side][1])
                raised = max(0, wrists[side].z - lift - 1.10)
                # La main monte : le coude s'écarte et descend sous elle.
                pole = pole.lerp(Vector((sign, .1, -.9)), min(1, raised * 2.2))
                ankle = Vector((sign * .155, (-.430 if not lift else -.330) + .05 * sign, solver.head["foot.l"].z + (.33 if lift else 0)))
                riding = name.startswith("Ride")
                if riding:
                    ankle = Vector((sign * RIDE_ANKLE[0], RIDE_ANKLE[1], solver.head["foot.l"].z - .02))

                def elbow(here, at, wrist=wrists[side], pole=pole, side=side):
                    return f"lowerarm.{side}", bend(here, wrist, upper, lower, pole)[0]

                def hand(here, at, wrist=wrists[side], side=side):
                    return f"wrist.{side}", wrist

                def knee(here, at, ankle=ankle, side=side, sign=sign, riding=riding):
                    return f"lowerleg.{side}", bend(here, ankle, thigh, shin, Vector((sign * (1.1 if riding else .22), -1, .5 if riding else .8)))[0]

                def foot(here, at, ankle=ankle, side=side):
                    return f"foot.{side}", ankle

                aims.update({f"upperarm.{side}": elbow, f"lowerarm.{side}": hand, f"upperleg.{side}": knee, f"lowerleg.{side}": foot})
            basis = solver.solve(turns, aims, hips)
            flat_feet(solver, basis, turns, aims, hips)
            for (t0, w0, tilt0), (t1, w1, tilt1) in zip(level, level[1:]):
                if t0 <= t <= t1:
                    k = (t - t0) / (t1 - t0)
                    level_mug(solver, basis, w0 + (w1 - w0) * k, tilt0 + (tilt1 - tilt0) * k, aside=name.endswith("_Pour"))
                    break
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


# ───────────────────────────── Service (hall de la guilde) ─────────────────────────────
#
# Debout, les pieds plantés. Un objet porté (plateau, chope, luth) est fixé au torse par le jeu : les mains
# sont donc visées dans le repère du torse, et restent dessus quoi que fasse le dos.
# Clip : durée (s), puis étapes (moment, poignet gauche, poignet droit, penché du buste, tête (haut/bas), tête (côté)).

TRAY = (.270, -.330, 1.415)  # la paume gauche sous le plateau
REST_R = (-.335, -.075, 1.170)
REST_L = (.335, -.075, 1.170)
_mug = (.075, -.300, 1.420)


def _circles(center, radius, turns, count, left, lean, nod, look=0):
    """La main droite frotte en rond."""
    steps = []
    for i in range(count + 1):
        a = i / count * turns * math.tau
        steps.append((i / count, left, (center[0] + math.cos(a) * radius, center[1] + math.sin(a) * radius * .7, center[2]), lean, nod, look))
    return steps


_lute_l, _lute_r = (.420, -.250, 1.560), (-.110, -.270, 1.385)
SERVICE_CLIPS = {
    # ── La pêche : la canne se tient à deux mains, la droite au talon. Le jeu pose la canne entre elles. ──
    "Fish_Hold": (8, [(0, (.110, -.470, 1.330), (-.060, -.280, 1.190), 1, 9, 0), (.30, (.110, -.468, 1.334), (-.060, -.280, 1.192), 2, 8, 10), (.55, (.110, -.470, 1.328), (-.060, -.280, 1.188), 1, 10, -3), (.78, (.110, -.468, 1.333), (-.060, -.280, 1.192), 2, 4, -14), (1, (.110, -.470, 1.330), (-.060, -.280, 1.190), 1, 9, 0)]),
    "Fish_Reel": (1.2, [(0, (.100, -.400, 1.500), (-.080, -.260, 1.240), -9, 6, 0), (.25, (.100, -.385, 1.530), (-.080, -.250, 1.255), -11, 6, 0), (.5, (.100, -.400, 1.505), (-.080, -.262, 1.240), -9, 7, 0), (.75, (.100, -.388, 1.525), (-.080, -.252, 1.252), -11, 6, 0), (1, (.100, -.400, 1.500), (-.080, -.260, 1.240), -9, 6, 0)]),
    "Fish_Cast": (1.1, [(0, (.110, -.470, 1.330), (-.060, -.280, 1.190), 1, 6, 0), (.36, (-.120, -.300, 1.960), (-.240, -.120, 1.800), -9, -6, -8), (.55, (.020, -.560, 1.700), (-.110, -.420, 1.540), 9, 0, 0), (.72, (.110, -.540, 1.340), (-.060, -.350, 1.200), 8, 4, 0), (1, (.110, -.470, 1.330), (-.060, -.280, 1.190), 1, 9, 0)]),
    "Carry_Idle": (6, [(0, TRAY, REST_R, 0, 2, 0), (.30, TRAY, (-.330, -.085, 1.175), 1, 0, 22), (.48, TRAY, REST_R, 1, 2, 18), (.70, TRAY, (-.335, -.065, 1.170), 0, 0, -20), (1, TRAY, REST_R, 0, 2, 0)]),
    "Carry_Place": (1.7, [(0, TRAY, REST_R, 0, 2, 0), (.24, TRAY, (.130, -.400, 1.610), 2, 14, 14), (.34, TRAY, (.120, -.410, 1.620), 3, 14, 12), (.62, TRAY, (-.120, -.640, 1.300), 22, 14, -6), (.72, TRAY, (-.125, -.650, 1.290), 22, 14, -6), (1, TRAY, REST_R, 0, 2, 0)]),
    "Carry_Wipe": (3.0, [(0, TRAY, REST_R, 0, 2, 0)] + [(.16 + .68 * t, *rest) for t, *rest in _circles((-.150, -.620, 1.270), .110, 4, 24, TRAY, 24, 16)] + [(1, TRAY, REST_R, 0, 2, 0)]),
    # Le tavernier frotte sa chope, puis lève les yeux vers la salle.
    "Bar_Wipe": (6, [(t, l, r, lean, *((20, 0) if t < .55 else (4, 20 * math.sin((t - .55) / .45 * math.pi)))) for t, l, r, lean, *_ in _circles((.045, -.345, 1.490), .045, 8, 48, _mug, 3, 20)]),
    "Desk_Write": (7, [(0, (.200, -.390, 1.640), (-.075, -.400, 1.650), 5, 20, -4), (.08, (.200, -.390, 1.640), (-.050, -.402, 1.660), 5, 20, -3), (.16, (.200, -.390, 1.640), (-.020, -.400, 1.650), 5, 20, -1), (.20, (.200, -.390, 1.640), (-.085, -.385, 1.665), 5, 20, -4), (.28, (.200, -.390, 1.640), (-.055, -.388, 1.652), 5, 20, -3), (.36, (.200, -.390, 1.640), (-.020, -.386, 1.655), 5, 20, -1), (.46, (.200, -.390, 1.640), (-.060, -.370, 1.720), 2, 0, 0), (.62, (.200, -.390, 1.640), (-.065, -.360, 1.730), 1, -2, 16), (.78, (.200, -.390, 1.640), (-.060, -.370, 1.720), 2, 0, -14), (.90, (.200, -.390, 1.640), (-.075, -.398, 1.665), 5, 18, -4), (1, (.200, -.390, 1.640), (-.075, -.400, 1.650), 5, 20, -4)]),
    "Greet_Bow": (2.6, [(0, (.060, -.250, 1.215), (-.050, -.275, 1.200), 0, 2, 0), (.28, (.060, -.250, 1.200), (-.050, -.275, 1.185), 24, 14, 0), (.50, (.060, -.250, 1.200), (-.050, -.275, 1.185), 25, 15, 0), (.78, (.060, -.250, 1.215), (-.050, -.275, 1.200), 0, -3, 5), (1, (.060, -.250, 1.215), (-.050, -.275, 1.200), 0, 2, 0)]),
    # Entre deux airs : il accorde, l'oreille penchée sur la caisse, puis regarde la salle.
    "Lute_Rest": (8, [(0, (.440, -.250, 1.600), (-.170, -.255, 1.330), 1, 4, 0), (.12, (.500, -.240, 1.640), (-.110, -.268, 1.385), 5, 16, 20), (.20, (.505, -.236, 1.645), (-.110, -.268, 1.355), 5, 17, 22), (.28, (.500, -.240, 1.640), (-.110, -.268, 1.390), 5, 16, 20), (.36, (.505, -.236, 1.645), (-.110, -.268, 1.355), 5, 17, 22), (.50, (.440, -.250, 1.600), (-.170, -.255, 1.330), 0, -4, -18), (.74, (.440, -.250, 1.600), (-.170, -.255, 1.330), 0, -3, 24), (1, (.440, -.250, 1.600), (-.170, -.255, 1.330), 1, 4, 0)]),
    # Le salut du barde : une main sur le manche, l'autre qui balaie.
    "Lute_Bow": (3.0, [(0, (.440, -.250, 1.600), (-.170, -.255, 1.330), 1, 4, 0), (.18, (.440, -.250, 1.600), (-.480, -.300, 1.560), -2, -6, 0), (.42, (.440, -.250, 1.600), (-.520, -.120, 1.180), 30, 16, 0), (.60, (.440, -.250, 1.600), (-.520, -.110, 1.180), 31, 16, 0), (.82, (.440, -.250, 1.600), (-.260, -.250, 1.330), 0, -5, 0), (1, (.440, -.250, 1.600), (-.170, -.255, 1.330), 1, 4, 0)]),
    # Il chante : la tête haute, le corps qui suit.
    "Lute_Sing": (5, [(i / 40, (_lute_l[0] - .040 * math.sin(i / 40 * math.tau * 2), _lute_l[1], _lute_l[2] - .016 * math.sin(i / 40 * math.tau * 2)), (_lute_r[0], _lute_r[1] - .004, _lute_r[2] + .036 * (1 if i % 2 else -1) * (0 if i in (0, 40) else 1)), -2 + 4 * math.sin(i / 40 * math.tau), -13 + 5 * math.sin(i / 40 * math.tau * 5), 26 * math.sin(i / 40 * math.tau)) for i in range(41)]),
    # ── Bagarre de taverne ──
    "Brawl_Shove": (1.2, [(0, REST_L, REST_R, 0, 2, 0), (.28, (.180, -.260, 1.540), (-.180, -.270, 1.550), -6, 0, 0), (.44, (.150, -.640, 1.580), (-.150, -.650, 1.590), 16, -4, 0), (.60, (.160, -.600, 1.560), (-.160, -.610, 1.560), 14, -2, 0), (1, REST_L, REST_R, 0, 2, 0)]),
    # Le poing brandi, le menton en avant.
    "Brawl_Shout": (2.4, [(0, REST_L, REST_R, 0, 2, 0), (.14, (.380, -.200, 1.240), (-.340, -.420, 1.700), 8, -8, 0)] + [(.14 + .07 * i, (.380, -.200, 1.240), (-.340 + (.05 if i % 2 else 0), -.440, 1.700 + (.13 if i % 2 else 0)), 10, -8 + (5 if i % 2 else 0), 0) for i in range(1, 9)] + [(1, REST_L, REST_R, 0, 2, 0)]),
    # « Bon, bon… » : les deux paumes ouvertes, la tête basse.
    "Brawl_Calm": (2.6, [(0, REST_L, REST_R, 0, 2, 0), (.24, (.340, -.420, 1.480), (-.340, -.420, 1.480), -3, 6, 0), (.45, (.350, -.430, 1.440), (-.350, -.430, 1.440), 0, 14, -10), (.66, (.350, -.430, 1.470), (-.350, -.430, 1.470), -2, 10, 8), (1, REST_L, REST_R, 0, 2, 0)]),
    "Brawl_Shake": (2.8, [(0, REST_L, REST_R, 0, 2, 0), (.20, REST_L, (-.060, -.560, 1.520), 7, 2, 0)] + [(.20 + .09 * i, REST_L, (-.060, -.570, 1.520 + (.100 if i % 2 else -.02)), 7, 3 + (4 if i % 2 else 0), 0) for i in range(1, 7)] + [(1, REST_L, REST_R, 0, 2, 0)]),
    # Celui qui sépare : les bras grands ouverts entre les deux.
    "Brawl_Part": (3.0, [(0, REST_L, REST_R, 0, 2, 0), (.16, (.640, -.140, 1.640), (-.640, -.140, 1.640), 3, -6, 0), (.36, (.650, -.140, 1.660), (-.650, -.140, 1.660), 4, -8, 34), (.60, (.650, -.140, 1.650), (-.650, -.140, 1.650), 4, -8, -34), (.80, (.620, -.160, 1.600), (-.620, -.160, 1.600), 2, -4, 0), (1, REST_L, REST_R, 0, 2, 0)]),
    # « Tournée générale ! » : le bras levé, la main qui balaie la salle.
    "Brawl_Round": (3.2, [(0, REST_L, REST_R, 0, 2, 0), (.16, (.300, -.200, 1.240), (-.260, -.260, 2.180), -5, -14, 0), (.36, (.300, -.200, 1.240), (-.520, -.200, 2.060), -5, -14, -26), (.56, (.300, -.200, 1.240), (-.120, -.300, 2.160), -5, -14, 26), (.74, (.300, -.200, 1.240), (-.280, -.260, 2.180), -5, -14, 0), (1, REST_L, REST_R, 0, 2, 0)]),
    "Lute_Play": (4, [(i / 32, (_lute_l[0] - .030 * math.sin(i / 32 * math.tau), _lute_l[1], _lute_l[2] - .012 * math.sin(i / 32 * math.tau)), (_lute_r[0], _lute_r[1] - .004, _lute_r[2] + .032 * (1 if i % 2 else -1) * (0 if i == 32 else 1)), 3 + 2 * math.sin(i / 32 * math.tau * 2), 8 + 5 * math.sin(i / 32 * math.tau * 4), 12 * math.sin(i / 32 * math.tau)) for i in range(33)]),
}


def add_service(armature, actions):
    solver = Solver(armature)
    data = armature.animation_data_create()
    rot = lambda degrees, axis: Matrix.Rotation(math.radians(degrees), 3, axis)
    upper, lower = solver.length("upperarm.l", "lowerarm.l"), solver.length("lowerarm.l", "wrist.l")
    thigh, shin = solver.length("upperleg.l", "lowerleg.l"), solver.length("lowerleg.l", "foot.l")
    up_axis = solver.rest["hips"].to_3x3().inverted()
    for name, (seconds, steps) in SERVICE_CLIPS.items():
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        data.action = action
        frames = round(seconds * 30)
        for frame in sorted({*range(0, frames, 2), frames}):
            t = frame / frames
            for (t0, *a), (t1, *b) in zip(steps, steps[1:]):
                if t0 <= t <= t1:
                    u = (t - t0) / max(1e-6, t1 - t0)
                    u = u * u * (3 - 2 * u) if len(steps) < 20 else u
                    break
            wrists = {side: Vector(a[k]).lerp(Vector(b[k]), u) for k, side in enumerate(("l", "r"))}
            lean, nod, look = (a[k] + (b[k] - a[k]) * u for k in (2, 3, 4))
            breath = math.sin(math.tau * t * max(1, round(seconds / 3)))
            sway = math.sin(math.tau * t)
            hips = Vector((.026 * sway if seconds > 3.5 else 0, .010 + .10 * lean / 25, -.022))
            turns = {
                "hips": rot(lean * .40, "X"),
                "spine": rot(1.5 + lean * .34, "X"),
                "chest": rot(1.5 + lean * .26 - .8 * breath, "X") @ rot(look * .12, "Z"),
                "head": rot(look * .8, "Z") @ rot(nod - lean * .35, "X"),
            }
            trunk = turns["chest"] @ turns["spine"] @ turns["hips"]
            chest_at = solver.head["hips"] + hips + turns["hips"] @ (solver.head["spine"] - solver.head["hips"]) + turns["spine"] @ turns["hips"] @ (solver.head["chest"] - solver.head["spine"])
            aims = {}
            for side, sign in (("l", 1), ("r", -1)):
                # Le repos des mains est donné pour un corps droit : on le suit avec le torse.
                held = chest_at + trunk @ (wrists[side] - solver.head["chest"])
                pole = Vector((sign * .8, .6, -.7))
                ankle = Vector((sign * .135, .040 - .030 * sign, solver.head["foot.l"].z))

                def elbow(here, at, wrist=held, pole=pole, side=side):
                    return f"lowerarm.{side}", bend(here, wrist, upper, lower, pole)[0]

                def hand(here, at, wrist=held, side=side):
                    return f"wrist.{side}", wrist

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
    add_carry_walk(armature, actions, solver, upper, lower)
    for name, held, nod in SUPPORTS:
        add_carry_walk(armature, actions, solver, upper, lower, name, held, nod)


# On ramène un blessé (31/12/2026) : lui, tête basse et bras sur les épaules des autres ; eux, un bras dans son dos, l'autre
# main sur son poignet. Poignets donnés dans le repère du buste, comme le plateau.
SUPPORTS = (
    ("Supported", {"l": ((.520, -.090, 1.640), (.25, .5, -1)), "r": ((-.520, -.090, 1.640), (-.25, .5, -1))}, 34),
    ("Support_Left", {"r": ((-.400, .120, 1.300), (-.4, .9, -.3)), "l": ((.150, -.190, 1.590), (.9, -.3, -1))}, 6),
    ("Support_Right", {"l": ((.400, .120, 1.300), (.4, .9, -.3)), "r": ((-.150, -.190, 1.590), (-.9, -.3, -1))}, 6),
)


def add_carry_walk(armature, actions, solver, upper, lower, clip="Carry_Walk", holds=None, nod=0):
    """La marche ordinaire, le bras gauche levé sous le plateau ; ou un ou deux bras tenus ailleurs."""
    holds = holds or {"l": (TRAY, (.8, .6, -.7))}
    held = {}
    data = armature.animation_data_create()
    source = dict(actions)["Gait_Walk"]
    first, last = (int(v) for v in source.frame_range)
    frames = []
    data.action = source
    data.action_slot = source.slots[0]
    for frame in range(first, last + 1):
        bpy.context.scene.frame_set(frame)
        frames.append(({b.name: b.matrix_basis.to_quaternion() for b in armature.pose.bones}, armature.pose.bones["hips"].location.copy()))
    action = bpy.data.actions.new(clip)
    action.use_fake_user = True
    data.action = action
    for frame, (basis, shift) in enumerate(frames):
        turn, at = {}, {}
        for bone in solver.bones:
            name, parent = bone.name, bone.parent
            rest = solver.rest[name].to_3x3()
            above = turn[parent.name] if parent else Matrix.Identity(3)
            here = at[parent.name] + above @ (solver.head[name] - solver.head[parent.name]) if parent else solver.head[name].copy()
            if name == "hips":
                here += rest @ shift
            mine = above @ rest @ basis[name].to_matrix() @ rest.inverted()
            side = name[-1]
            if name == "head" and nod:
                mine = Matrix.Rotation(math.radians(nod), 3, "X") @ above
                basis[name] = (rest.inverted() @ above.inverted() @ mine @ rest).to_quaternion()
            if name[:-2] in ("upperarm", "lowerarm") and side in holds:
                if name[:-2] == "upperarm":
                    held[side] = at["chest"] + turn["chest"] @ (Vector(holds[side][0]) - solver.head["chest"])
                child = f"lowerarm.{side}" if name[:-2] == "upperarm" else f"wrist.{side}"
                target = bend(here, held[side], upper, lower, turn["chest"] @ Vector(holds[side][1]))[0] if name[:-2] == "upperarm" else held[side]
                now = above @ (solver.head[child] - solver.head[name])
                mine = now.rotation_difference(target - here).to_matrix() @ above
                basis[name] = (rest.inverted() @ above.inverted() @ mine @ rest).to_quaternion()
            elif name[:-2] in ("wrist", "hand") and side in holds:
                basis[name], mine = Quaternion(), above
            turn[name], at[name] = mine, here
        for bone in armature.pose.bones:
            bone.rotation_mode = "QUATERNION"
            bone.rotation_quaternion = basis[bone.name]
            bone.keyframe_insert("rotation_quaternion", frame=frame)
        root = armature.pose.bones["hips"]
        root.location = shift
        root.keyframe_insert("location", frame=frame)
    actions.append((clip, action))
    data.action = None
    for bone in armature.pose.bones:
        bone.matrix_basis.identity()
