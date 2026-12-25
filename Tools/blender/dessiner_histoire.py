"""Les dessins de l'introduction, mis en scène avec les modèles du jeu puis gravés (voir gravure.py).

Usage : blender -b -P dessiner_histoire.py -- <dossier de sortie> [noms…]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

from gravure import Stage, rough  # noqa: E402

CHILD = dict(scale=.50, head=1.30, keep=("Corps", "Cheveux_court"))
YOUTH = dict(scale=.72, keep=("Corps", "Cheveux_court"))


def joined(s, parts, scale=1.0):
    """Réunit des morceaux sous un repère placé à l'origine."""
    root = bpy.data.objects.new("Objet", None)
    s.scene.collection.objects.link(root)
    for part in parts:
        part.parent = root
    root.scale = (scale,) * 3
    return root


def wooden_sword(s, length=.72, scale=1.0):
    """Épée de bois : l'origine est au milieu de la poignée, la lame suit +Z."""
    wood = rough("bois_clair", .50)
    tip = s.mesh("Pointe", [(-.0375, -.012, 0), (.0375, -.012, 0), (.0375, .012, 0), (-.0375, .012, 0), (0, 0, .09)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], wood, (0, 0, .155 + length))
    return joined(s, [s.box((.034, .034, .24), (0, 0, -.13), rough("poignee", .10)), s.box((.26, .05, .05), (0, 0, .11), wood), s.box((.075, .024, length), (0, 0, .155), wood), tip], scale)


def umbrella(s, mat, scale=1.0, open_=1.0):
    """Parapluie ouvert ; l'origine est à la poignée, la toile en haut (+Z)."""
    n, r = 8, .62 * open_
    verts = [(0, 0, 1.0)] + [(r * .62 * math.cos(math.tau * i / n), r * .62 * math.sin(math.tau * i / n), .93) for i in range(n)] + [(r * math.cos(math.tau * i / n), r * math.sin(math.tau * i / n), .74) for i in range(n)]
    faces = [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)] + [(1 + i, 1 + n + i, 1 + n + (i + 1) % n, 1 + (i + 1) % n) for i in range(n)]
    top = s.mesh("Toile", verts, faces, mat)
    rod = s.box((.022, .022, 1.16), (0, 0, -.10), rough("canne", .05))
    hook = s.box((.09, .03, .03), (.035, 0, -.12), rough("canne", .05))
    return joined(s, [top, rod, hook], scale)


def mountain(s, at, height, snow=.55, tone=.15):
    """Un massif taillé à la gouge : des arêtes, des éboulis, et la neige sur les hauteurs."""
    n, rings = 11, (1.0, .74, .50, .27, .10)
    drift = [s.random.uniform(.72, 1.28) for _ in range(n)]
    lean = (s.random.uniform(-.18, .18) * height, 0)
    verts = []
    for k, part in enumerate(rings):
        for i in range(n):
            a = math.tau * (i + s.random.uniform(-.28, .28)) / n
            ridge = drift[i] * (1.12 if i % 2 else .80)
            rad = height * 1.05 * part * (ridge if part > .15 else 1) * s.random.uniform(.92, 1.08)
            z = height * (1 - part) ** 1.12 * (s.random.uniform(.88, 1.10) if 0 < k < 4 else 1)
            verts.append((rad * math.cos(a) + lean[0] * (1 - part), rad * math.sin(a), z))
    verts.append((lean[0], 0, height))
    rock, white = [], []
    for k in range(len(rings) - 1):
        for i in range(n):
            a, b = k * n + i, k * n + (i + 1) % n
            for f in ((a, b, b + n), (a, b + n, a + n)):
                (white if sum(verts[v][2] for v in f) / 3 > height * (snow + s.random.uniform(-.07, .07)) else rock).append(f)
    top = (len(rings) - 1) * n
    white += [(top + i, top + (i + 1) % n, len(verts) - 1) for i in range(n)]
    s.mesh("Roche", verts, rock, rough("roche%.2f" % tone, tone), at)
    s.mesh("Neige", verts, white, rough("neige", .62), at)


def rain(s, count, x, y, z, length=.55, tilt=.10, width=.006):
    """Traits de pluie clairs, tous dans le même vent."""
    mat = rough("pluie", .9, glow=.5)
    for _ in range(count):
        at = (s.random.uniform(*x), s.random.uniform(*y), s.random.uniform(*z))
        s.box((width, width, length * s.random.uniform(.6, 1.3)), at, mat, tilt=(0, math.degrees(tilt)))


def tower_block(s, at, size, lit, yaw=0.0, rows=None):
    """Immeuble moderne ; quelques fenêtres veillent."""
    wall = rough("immeuble%d" % s.random.randrange(3), s.random.choice((.05, .08, .12)))
    s.box(size, at, wall, yaw)
    rows = rows or int(size[2] / 1.5)
    cols = max(2, int(size[0] / 1.3))
    turn = math.radians(yaw)
    for r in range(rows):
        for c in range(cols):
            on = s.random.random() < lit
            lx, ly = (c + .5) / cols * size[0] - size[0] / 2, -size[1] / 2 - .02
            px, py = at[0] + lx * math.cos(turn) - ly * math.sin(turn), at[1] + lx * math.sin(turn) + ly * math.cos(turn)
            s.box((size[0] / cols * .52, .05, .82), (px, py, at[2] + r * 1.5 + .55), rough("vitre_claire", .8, glow=.75) if on else rough("vitre", .02), yaw)


# ------------------------------------------------------------------ première vie : grise

def street():
    s = Stage(accent="gris", seed=11)
    s.night(.05)
    for i, z in enumerate((13, 19, 15, 24, 17)):
        tower_block(s, (-7.6, 2 + i * 8.2, 0), (7.4, 4.6, z), .22, yaw=90)
        tower_block(s, (7.6, 4 + i * 8.2, 0), (7.4, 4.6, z * .8 + 4), .22, yaw=-90)
    tower_block(s, (0, 56, 0), (17, 5, 25), .16)
    s.box((30, 90, .02), (0, 30, -.02), rough("chaussee", .09))
    for x in (-3.6, 3.6):
        s.box((3.0, 90, .16), (x * 1.15, 30, 0), rough("trottoir", .20))
    for i in range(12):
        s.box((.18, 1.7, .012), (0, 1 + i * 4.4, 0), rough("bande", .75))
    for x, y in ((-2.5, 6), (2.5, 12), (-2.5, 20), (2.5, 28)):
        s.box((.10, .10, 4.7), (x, y, .1), rough("mat", .03))
        s.box((1.0, .16, .10), (x * .8, y, 4.75), rough("mat", .03))
        s.box((.44, .14, .08), (x * .68, y, 4.66), rough("ampoule", 1, glow=2.5))
        s.lamp((x * .68, y, 4.4), 330, size=.2)
    who = s.figure("encapuchonne_gris", (.55, 1.0, .0), yaw=180)
    who.step("r", (.42, 1.34, .12), (.4, 3, .6))
    who.step("l", (.70, .72, .16), (.7, 3, .5))
    who.reach("r", (.82, 1.24, 1.12), (1.4, .8, .8))
    who.hold("r", umbrella(s, rough("toile", .05), 1.05), (-.10, .02, 1), (0, 1, 0))
    s.lamp((.4, 5.5, 2.4), 240, size=.2)
    rain(s, 420, (-6, 6), (-1.6, 16), (0, 8))
    s.camera((-.35, -3.7, 1.25), (.05, 6, 2.35), 30)
    return s, dict(black=.035, white=.50)


def bridge():
    """Le parapluie est resté sur le pont ; quelqu'un a déjà sauté le parapet."""
    s = Stage(accent="gris", seed=12)
    s.night(.05)
    stone = rough("pierre_pont", .26)
    s.box((40, 3.2, .3), (0, -1.6, -.3), rough("tablier", .17))
    for i in range(-14, 15):
        s.box((.86, .34, .82), (i * .9, .18, 0), stone, wobble=.025)
    s.box((40, .5, .16), (0, .18, .82), stone, wobble=.03)
    # La crue : des lames noires et des crêtes claires.
    s.ground(lambda x, y: -4.4 + .55 * math.sin(x * .8 + y * .35) * math.cos(y * .9), rough("eau_noire", .13), (-26, 26), (.8, 40), 1.1)
    for i, z in enumerate((12, 18, 10, 21, 15, 19, 12)):
        tower_block(s, (-21 + i * 7, 44, -4), (5.6, 4, z), .25)
    # Debout sur le parapet, déjà penché vers l'eau : le parapluie roule encore derrière.
    who = s.figure("heros_1", (.55, .20, .97), yaw=168, scale=.76, keep=("Corps", "Cheveux_court"))
    who.drop(-.20)
    who.step("l", (.36, .14, 1.08), (.2, 1.6, 1.7))
    who.step("r", (.78, .34, 1.08), (.9, 1.9, 1.7))
    who.spin("spine", (1, 0, 0), 30)
    who.reach("l", (-.02, -.28, 2.05), (-.4, -.1, 1.7))
    who.reach("r", (1.18, -.22, 2.05), (1.5, .0, 1.7))
    who.look((-1.2, 7.5, -3.6), .1)
    s.lamp((-3.1, 14.5, -.6), 420, size=.3)
    # Dans le courant, une tête et un bras levé.
    kid = s.figure("heros_1", (-3.1, 17, -4.9), yaw=20, **{**CHILD, "scale": 1.15})
    kid.reach("r", kid.at("head") + Vector((-.55, 0, 1.5)), kid.at("head") + Vector((-1, 0, .2)))
    for k in range(3):
        n, rad = 26, 1.2 + k * .9
        ring = [(rad * f * math.cos(math.tau * i / n), rad * f * .8 * math.sin(math.tau * i / n), .30) for f in (1, 1.10) for i in range(n)]
        s.mesh("Onde", ring, [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], rough("ecume", .8, glow=.35), (-3.1, 17, -3.55))
    s.lamp((-3.4, -1.0, 3.6), 420, size=.2)
    s.lamp((1.6, -.6, 3.4), 330, size=.2)
    s.box((.12, .12, 4.0), (-3.4, -.35, 0), rough("mat", .03))
    s.box((.34, .34, .40), (-3.4, -.35, 3.9), rough("ampoule", 1, glow=2.5))
    u = umbrella(s, rough("toile", .05), 1.1)
    u.location, u.rotation_euler = (-1.05, -.55, .44), (math.radians(112), math.radians(24), math.radians(-28))
    rain(s, 380, (-7, 7), (-3, 10), (-3, 6), tilt=.32)
    s.camera((-.35, -4.5, 2.75), (-.25, 1.2, .95), 30)
    return s, dict(black=.035, white=.42)


def rescue():
    """Du quai, des mains descendent ; dans l'eau, des bras lèvent un enfant."""
    s = Stage(accent="gris", seed=13)
    s.night(.045)
    s.ground(lambda x, y: .16 * math.sin(x * 1.9 + y) * math.cos(y * 1.7 - x * .5) - .02, rough("eau_noire", .13), (-9, 9), (-4, 14), .42)
    stone = rough("quai", .24)
    for r in range(4):
        for i in range(9):
            s.box((1.02, 1.6, .46), (1.42 + .0 * r, -2.4 + i * 1.65 + .8 * (r % 2), -.55 + r * .47), stone, wobble=.035)
    s.box((5, 18, .16), (3.4, 4, 1.34), stone, wobble=.02)
    savior = s.figure("heros_1", (-.08, -.02, -1.16), yaw=128, scale=.76, keep=("Corps", "Cheveux_court"))
    savior.spin("spine", (1, 0, 0), 8)
    kid = s.figure("heros_1", (.24, .14, .36), yaw=80, **{**CHILD, "scale": .44})
    kid.spin("hips", (1, 0, 0), 14)
    hold = kid.at("chest")
    savior.reach("l", hold + Vector((-.04, .12, -.24)), (-.5, .6, .2))
    savior.reach("r", hold + Vector((-.04, -.12, -.24)), (.3, -.9, .2))
    savior.look(hold + Vector((0, 0, .5)), .1)
    kid.step("l", hold + Vector((-.02, .12, -.62)), hold + Vector((.6, .1, -.2)))
    kid.step("r", hold + Vector((-.10, -.10, -.66)), hold + Vector((.5, -.1, -.2)))
    # Deux passants à plat ventre au bord du quai.
    for y, side in ((.58, 1), (-.42, -1)):
        helper = s.figure("novice" if side > 0 else "mineur", (1.30, y, 1.46), yaw=-90)
        helper.drop(-.60)
        helper.step("l", (2.05, y - .14, 1.58), (1.0, y - .2, 1.62))
        helper.step("r", (2.12, y + .16, 1.58), (1.0, y + .2, 1.62))
        helper.spin("spine", (1, 0, 0), 74)
        near, far = ("l", "r") if side < 0 else ("r", "l")
        helper.reach(near, hold + Vector((.27, side * .09, .47)), (1.1, y, 1.9))
        helper.reach(far, (.98, y + side * .30, 1.56), (1.5, y + side * .8, 2.1))
        helper.look(hold, .0)
    kid.reach("l", hold + Vector((.25, .09, .42)), hold + Vector((.3, .5, .0)))
    kid.reach("r", hold + Vector((.25, -.09, .42)), hold + Vector((.3, -.5, .0)))
    kid.look((1.5, .1, 1.9), .2)
    s.lamp((.4, -2.6, 3.8), 230, size=.15)
    s.lamp((-3.4, 3.0, 2.6), 170, size=.3)
    for i, z in enumerate((9, 14, 11, 16)):
        tower_block(s, (-9 + i * 5, 20, 0), (4, 3, z), .25)
    rain(s, 300, (-5, 4), (-2.4, 8), (0, 5), tilt=.30, length=.4)
    s.camera((-1.35, -4.1, 1.55), (.50, .1, 1.02), 39)
    return s, dict(black=.03, white=.40)


# ------------------------------------------------------------------ l'entité : bleue

def witness():
    s = Stage(accent="bleu", seed=21)
    s.night(0)
    glow, pale = rough("eclat", .95, True, .8), rough("eclat_pale", .8, glow=.35)
    for ring, (count, radius, size) in enumerate(((18, 2.6, .95), (26, 4.2, 1.5), (34, 6.6, 2.3), (40, 10.2, 3.6))):
        for i in range(count):
            a = math.tau * i / count + s.random.uniform(-.07, .07) + ring * .21
            r = radius * s.random.uniform(.93, 1.07)
            k = size * s.random.uniform(.55, 1.15)
            verts = [(k * .5 * math.cos(math.tau * j / 6), k * .5 * math.sin(math.tau * j / 6), 0) for j in range(6)]
            o = s.mesh("Eclat", verts, [tuple(range(6))], glow if s.random.random() < .62 else pale, (r * math.cos(a), 14 + ring * .7, 4.7 + r * math.sin(a)))
            o.rotation_euler = (math.pi / 2 + s.random.uniform(-.25, .25), -a + s.random.uniform(-.10, .10), 0)
            o.scale.y = .34
    s.ground(lambda x, y: .05 * math.sin(x * 1.3) * math.cos(y), rough("noir_eau", .10), (-26, 26), (-3, 12), 1.3)
    who = s.figure("encapuchonne_gris", (0, -2.4, 0), yaw=180)
    who.reach("l", (-.30, -2.45, .72), (-1, -2.5, 1))
    who.reach("r", (.30, -2.45, .72), (1, -2.5, 1))
    who.look((0, 14, 6), .1)
    s.lamp((0, 11, 5), 2600, True, size=1)
    s.camera((0, -7.6, 1.0), (0, 8, 4.5), 26)
    return s, dict(black=.03, white=.55)


def star():
    s = Stage(accent="bleu", seed=22)
    s.night(.035)
    hill = lambda x, y: 1.3 * math.sin(x * .13 + 1) * math.cos(y * .11) + max(0, abs(x) - 11) * .14
    s.ground(hill, rough("terre", .20), (-46, 46), (-8, 70), 2.1)
    for i, (x, y, yaw, kind) in enumerate(((-3.6, 12, 20, "home_a"), (.4, 15, -15, "home_b"), (4.4, 12.4, -35, "home_a"), (-7.2, 16.5, 40, "home_b"), (7.6, 17, -20, "home_b"), (-1.9, 18, 5, "home_b"), (3.4, 21, 10, "home_a"))):
        s.model("village/" + kind, (x, y, hill(x, y) - .05), yaw + 180, 3.4)
    for _ in range(95):
        x, y = s.random.uniform(-34, 34), s.random.uniform(3, 50)
        if abs(x) < 10.5 and 8 < y < 26:
            continue
        s.model("nature/" + s.random.choice(("pine_a", "pine_b")), (x, y, hill(x, y) - .2), s.random.uniform(0, 360), s.random.uniform(3.2, 5.6))
    for i in range(8):
        mountain(s, (-56 + i * 16 + s.random.uniform(-3, 3), 96 + s.random.uniform(-6, 6), -2), s.random.uniform(17, 31), .60, .10)
    head, tail = Vector((5.0, 60, 27)), Vector((27, 60, 47))
    way = (tail - head)
    side = Vector((way.z, 0, -way.x)).normalized()
    blue = rough("etoile", 1, True, 1.2)
    s.mesh("Trainee", [head + side * .62, head - side * .62, tail], [(0, 1, 2)], blue)
    for k in range(4):
        a = math.tau * k / 4 + .3
        d = Vector((math.cos(a), 0, math.sin(a)))
        e = Vector((-d.z, 0, d.x))
        s.mesh("Rayon", [head + e * .55, head - e * .55, head + d * (3.6 if k % 2 else 2.4)], [(0, 1, 2)], rough("coeur", 1, glow=1.5), (0, -.2, 0))
    for _ in range(110):
        x, z = s.random.uniform(-75, 75), s.random.uniform(20, 78)
        s.box((.24, .05, .24), (x, 110, z), rough("astre", 1, glow=1), tilt=(0, 45))
    s.lamp((7, 40, 26), 38000, True, size=2)
    s.sun((-.35, .55, -.6), .42)
    s.camera((0, -12, 6.5), (0, 20, 9.2), 30)
    return s, dict(black=.035, white=.50)


# ------------------------------------------------------------------ la famille : ocre

def cradle():
    """Vu du berceau : les deux parents penchés, les yeux dans ceux de l'enfant."""
    s = Stage(accent="ocre", seed=3)
    s.night(.01)
    eye = Vector((0, -.36, .80))
    father = s.figure("garin", (.27, .34, 0), yaw=-8)
    mother = s.figure("ysane", (-.24, .30, 0), yaw=10)
    for who, lean in ((father, 30), (mother, 32)):
        who.spin("spine", (1, 0, 0), lean)
        who.look(eye, .1)
    mother.smile(1.0)
    father.smile(.7)
    father.reach("r", (.30, .25, .85), (.2, .9, .6))
    father.reach("l", (.52, .05, .84), (1.0, .5, .6))
    mother.reach("l", (-.20, .20, .84), (.0, .8, .6))
    mother.reach("r", (-.46, .0, .84), (-1.0, .5, .6))
    wood = rough("poutre", .16)
    s.box((5.4, .1, 3.2), (0, 2.1, 0), rough("mur", .30))
    for x in (-2.0, -.75, .55, 1.8):
        s.box((.14, .18, 3.2), (x, 2.0, 0), wood, wobble=.012)
    for y in (-.3, .5, 1.3):
        s.box((5.6, .18, .18), (0, y, 2.62), wood, wobble=.012)
    s.box((5.6, 4.2, .05), (0, .6, 2.80), rough("plafond", .24))
    s.lamp((-1.25, .15, 2.2), 30, accent=True, size=.05)
    s.lamp((.35, -.80, 1.30), 7.5, size=.25)
    s.camera(eye, (.03, .16, 1.66), 29)
    return s, dict(black=.05, white=.42)


def swords():
    """Le père montre sa garde, l'enfant l'imite. Chacun tient son épée par la poignée."""
    s = Stage((1024, 1024), "ocre", 5)
    s.night(.62, True)
    father = s.figure("garin", (-.52, .25, 0), yaw=62)
    child = s.figure("heros_1", (.52, -.22, 0), yaw=-118, **CHILD)
    father.drop(-.05)
    father.step("l", (-.26, .02, .11), (.6, -.4, .5))
    father.step("r", (-.72, .46, .11), (-.2, 0, .5))
    father.reach("r", (-.20, .02, 1.05), (-.9, -.6, .8))
    father.reach("l", (-.17, .08, .94), (-.3, .9, .8))
    father.look((.52, -.22, .95), .2)
    child.step("r", (.36, -.12, .075), (.0, -.3, .3))
    child.step("l", (.70, -.30, .075), (.5, .2, .3))
    child.reach("r", (.27, -.09, .62), (.5, -.6, .4))
    child.reach("l", (.29, -.02, .56), (.6, .5, .4))
    child.look((-.45, .15, 1.50), .1)
    father.hold("r", wooden_sword(s), (.26, -.12, 1), (1, 0, 0))
    child.hold("r", wooden_sword(s, .6, .72), (-.28, .12, 1), (1, 0, 0))
    s.ground(lambda x, y: -.03 + .04 * math.sin(x * 2 + y), rough("pre", .20), (-12, 12), (-5, 16), .7)
    blade = rough("herbe", .08)
    for _ in range(420):
        x, y = s.random.uniform(-3.4, 3.4), s.random.uniform(-3.4, 3.2)
        k = s.random.uniform(.05, .13)
        s.mesh("Herbe", [(-.012, 0, 0), (.012, 0, 0), (s.random.uniform(-.05, .05), 0, k)], [(0, 1, 2)], blade, (x, y, -.01), s.random.uniform(-40, 40))
    for i in range(11):
        s.model("village/fence", (-5.6 + i * 1.12, 3.4 + .1 * (i % 2), 0), 0, 1.05)
    for x, y, z in ((-4.2, 9, 5), (-2.2, 11, 6.0), (3.0, 9.5, 5.0), (5.0, 11, 6)):
        s.model("nature/pine_a" if x < 0 else "nature/pine_b", (x, y, 0), x * 40, z)
    s.sun((.75, .60, -.42), 1.45)
    s.camera((.25, -4.35, 1.0), (.02, 0, .94), 48)
    return s, dict(black=.05, white=.62)


def lesson():
    """La mère accroupie près de l'enfant, une carte dans l'herbe ; elle montre une montagne."""
    s = Stage(accent="ocre", seed=7)
    s.night(.62, True)
    rise = lambda x, y: -.02 + .03 * math.sin(x * 1.7 + y) - max(0, y - 2.2) * .42
    s.ground(rise, rough("pre", .20), (-9, 9), (-4, 9), .6)
    s.ground(lambda x, y: -7 + 1.4 * math.sin(x * .16) * math.cos(y * .12), rough("plaine", .30), (-70, 70), (9, 110), 4)
    mother = s.figure("ysane", (.36, .55, 0), yaw=192)
    mother.drop(-.42)
    mother.step("l", (.20, .82, .10), (.1, 1.6, .7))
    mother.step("r", (.58, .42, .12), (.6, 1.4, .35))
    mother.spin("spine", (1, 0, 0), 12)
    child = s.figure("heros_1", (-.28, .62, 0), yaw=186, **CHILD)
    mother.reach("l", child.at("upperarm.r") + Vector((.03, -.06, .05)), (.1, .0, .5))
    mother.reach("r", (1.02, 1.18, 1.24), (1.1, .5, .7))
    mother.look((3.4, 12, 3.2), .15)
    child.look((3.2, 12, 3.4), .15)
    child.reach("r", (-.06, .94, .60), (.2, .5, .4))
    child.reach("l", (-.50, .80, .50), (-.8, .5, .4))
    sheet = rough("carte", .72)
    m = s.mesh("Carte", [(-.46, -.30, .02), (-.15, -.32, .05), (.16, -.30, .02), (.46, -.31, .05), (-.44, .30, .04), (-.14, .32, .02), (.15, .30, .05), (.45, .31, .02)], [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6)], sheet, (-1.02, .62, .02), 8)
    line = rough("trait", .02)
    for x, y, a, l in ((-.3, .0, 30, .22), (-.1, .1, -20, .20), (.1, -.02, 45, .24), (.28, .1, 10, .16), (-.25, -.16, -8, .2)):
        s.box((l, .012, .004), (-1.02 + x, .62 + y, .075), line, a)
    for x, y in ((.30, -.12), (.36, -.13), (.33, -.08)):
        s.mesh("Mont", [(-.03, 0, 0), (.03, 0, 0), (0, .06, 0)], [(0, 1, 2)], line, (-1.02 + x, .62 + y, .078))
    for x, y, h in ((25, 84, 33), (47, 96, 24), (4, 98, 19), (-20, 102, 24), (-44, 92, 18), (68, 100, 22), (-66, 98, 24)):
        mountain(s, (x, y, -8), h)
    for _ in range(60):
        x, y = s.random.uniform(-40, 40), s.random.uniform(24, 66)
        s.model("nature/" + s.random.choice(("pine_a", "pine_b", "broadleaf_a")), (x, y, -7), s.random.uniform(0, 360), s.random.uniform(3.4, 5.4))
    s.sun((.70, .50, -.45), 1.35)
    s.camera((-.55, -2.9, 1.75), (.25, 2.2, .72), 33)
    return s, dict(black=.05, white=.62)


# ------------------------------------------------------------------ seize ans

def road():
    """En haut de la colline : la route, la rivière, une ville au loin, et tout ce qu'on ne connaît pas."""
    s = Stage(accent="ocre", seed=9)
    s.night(.70, True)
    river = lambda y: -7 + 6 * math.sin(y * .065)
    path = lambda y: 2.0 + 5.5 * math.sin(y * .085 + .3) * min(1, y / 14)

    def land(x, y):
        fall = -9.5 * (1 - math.exp(-max(0, y - 1.2) / 9))
        bumps = 1.3 * math.sin(x * .12 + 2) * math.cos(y * .10) * min(1, max(0, y) / 12)
        bed = -1.3 * math.exp(-((x - river(y)) / 2.6) ** 2) if y > 14 else 0
        return fall + bumps + bed + max(0, abs(x) - 24) * .10
    s.ground(land, rough("champs", .24), (-80, 80), (-6, 120), 2.0)
    way, water = rough("route", .80), rough("riviere", .92)
    for n, (line, width, mat, first, lift) in enumerate(((path, .62, way, 3.4, .10), (river, 1.9, water, 14, .55))):
        prev = None
        for i in range(120):
            y = first + i * .9
            if y > 112:
                break
            x, k = line(y), width * (1 + y * .012)
            row = ((x - k, y, land(x, y) + lift), (x + k, y, land(x, y) + lift))
            if prev:
                s.mesh("Ruban", [*prev, row[1], row[0]], [(0, 1, 2, 3)], mat)
            prev = row
    # La ville, ses murs et ses tours.
    cx, cy = 13, 66
    base = land(cx, cy)
    stone, roof = rough("ville", .42), rough("toits", .10)
    for i in range(12):
        a = math.tau * i / 12
        s.box((4.4, 1.0, 2.6), (cx + 7.6 * math.cos(a), cy + 7.6 * math.sin(a), base - .6), stone, math.degrees(a) + 90)
        s.box((1.5, 1.5, 4.0), (cx + 7.6 * math.cos(a + .26), cy + 7.6 * math.sin(a + .26), base - .6), stone, math.degrees(a))
    for i in range(26):
        a, r = s.random.uniform(0, math.tau), s.random.uniform(0, 6)
        h = s.random.uniform(2.4, 4.4) + (6 - r) * .55
        x, y = cx + r * math.cos(a), cy + r * math.sin(a)
        s.box((1.4, 1.4, h), (x, y, base), stone, s.random.uniform(0, 90))
        s.mesh("Toit", [(-.95, -.95, 0), (.95, -.95, 0), (.95, .95, 0), (-.95, .95, 0), (0, 0, 1.9)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], roof, (x, y, base + h), s.random.uniform(0, 90))
    for _ in range(170):
        x, y = s.random.uniform(-52, 52), s.random.uniform(9, 82)
        if abs(x - path(y)) < 2.6 or abs(x - river(y)) < 5 or math.hypot(x - cx, y - cy) < 11:
            continue
        s.model("nature/" + s.random.choice(("pine_a", "pine_b", "broadleaf_a", "broadleaf_b")), (x, y, land(x, y) - .1), s.random.uniform(0, 360), s.random.uniform(2.2, 3.8))
    for i in range(9):
        mountain(s, (-100 + i * 25 + s.random.uniform(-6, 6), 150 + s.random.uniform(-10, 10), -12), s.random.uniform(27, 50))
    who = s.figure("heros_1", (-.75, .55, land(-.75, .55)), yaw=176, **YOUTH)
    base = who.at("root").z
    who.step("l", (-.92, .52, base + .11), (-.9, 3, base + .5))
    who.step("r", (-.56, .74, base + .13), (-.5, 3, base + .5))
    who.reach("l", (-1.10, .56, base + .82), (-1.6, .2, base + 1.0))
    who.look((8, 60, 2), .3)
    pack = rough("sac", .16)
    chest = who.at("chest")
    s.box((.34, .20, .44), chest + Vector((0, -.23, -.24)), pack, -4, wobble=.015)
    roll = s.box((.46, .13, .13), chest + Vector((0, -.23, .20)), rough("couverture", .42), -4, wobble=.015)
    staff = s.box((.036, .036, 1.62), (0, 0, -.8), rough("baton", .07))
    who.reach("r", (-.40, .82, base + 1.02), (0, .2, base + .7))
    who.hold("r", joined(s, [staff]), (0, .02, 1), (1, 0, 0))
    blade = rough("herbe", .07)
    for _ in range(520):
        x, y = s.random.uniform(-4.5, 4.5), s.random.uniform(-2.6, 2.4)
        k = s.random.uniform(.08, .22)
        s.mesh("Herbe", [(-.014, 0, 0), (.014, 0, 0), (s.random.uniform(-.08, .08), 0, k)], [(0, 1, 2)], blade, (x, y, land(x, y) - .02), s.random.uniform(-40, 40))
    for x, z, k in ((-14, 13, 1.0), (-11, 14.6, .8), (-17, 15.4, .7), (24, 16, .8)):
        s.mesh("Oiseau", [(-k, 0, .35 * k), (0, 0, 0), (k, 0, .35 * k), (0, 0, .16 * k)], [(0, 1, 3), (1, 2, 3)], rough("oiseau", 0), (x, 60, z))
    s.sun((.62, .45, -.50), 1.45)
    s.camera((-.35, -4.0, 2.05), (.75, 14, -.75), 30)
    return s, dict(black=.05, white=.62)


def mirror():
    """La chambre au matin : un lit défait, les habits de voyage, et le miroir qui attend."""
    s = Stage(accent="ocre", seed=10)
    s.night(.02)
    wood, dark = rough("bois", .22), rough("poutre", .10)
    for i in range(16):
        s.box((.34, 6, .04), (-2.7 + i * .36, .5, -.04), rough("plancher%d" % (i % 3), (.17, .22, .27)[i % 3]))
    s.box((7, .1, 3), (0, 2.4, 0), rough("mur", .34))
    s.box((.1, 6, 3), (-2.6, .5, 0), rough("mur", .34))
    for x in (-2.5, -.7, 1.25, 3.0):
        s.box((.14, .16, 3), (x, 2.32, 0), dark, wobble=.012)
    s.box((7, .16, .16), (0, 2.32, 1.95), dark, wobble=.012)
    # Le miroir : un cadre de bois, une glace claire où tremble la seule couleur.
    for x in (-.47, .47):
        s.box((.11, .10, 1.95), (.28 + x, 1.95, .05), wood, wobble=.008)
    for z in (.05, 1.92):
        s.box((1.06, .10, .12), (.28, 1.95, z), wood, wobble=.008)
    s.box((.84, .03, 1.78), (.28, 1.98, .15), rough("glace", .95, True, .75))
    for x, z, l in ((.02, .75, .75), (.16, 1.05, .42)):
        s.box((.05, .012, l), (x, 1.955, z), rough("reflet", 1, glow=1), tilt=(0, 24))
    # Le lit.
    s.box((1.25, 2.2, .34), (2.35, 1.0, .0), wood, wobble=.01)
    s.box((1.30, .10, 1.0), (2.35, 2.12, 0), wood, wobble=.01)
    s.box((1.16, 2.0, .18), (2.35, .98, .34), rough("drap", .62), wobble=.03)
    s.box((.80, .42, .16), (2.35, 1.78, .52), rough("drap", .62), 5, wobble=.035)
    folds = s.ground(lambda x, y: .0, rough("couvre", .34), (0, 1), (0, 1), .125)
    for v in folds.data.vertices:
        x, y = v.co.x, v.co.y
        v.co = (1.70 + x * 1.30, -.08 + y * 1.15, .56 + .035 * math.sin(x * 9 + y * 5) + .03 * math.cos(y * 12 - x * 4) - (.26 if x < .06 else 0))
    # La chaise et les habits pliés, les bottes au pied.
    for x in (-1.42, -1.0):
        for y in (1.05, 1.45):
            s.box((.05, .05, .46 if y < 1.4 else 1.0), (x, y, 0), wood)
    s.box((.50, .50, .05), (-1.21, 1.25, .46), wood)
    s.box((.50, .04, .16), (-1.21, 1.45, .80), wood)
    for i, (tone, w) in enumerate(((.12, .42), (.40, .40), (.20, .36))):
        s.box((w, .36, .07), (-1.21, 1.24, .51 + i * .07), rough("habit%d" % i, tone), i * 5 - 4, wobble=.014)
    for x in (-1.36, -1.12):
        s.box((.12, .15, .36), (x, .78, 0), rough("botte", .08), wobble=.01)
        s.box((.12, .28, .11), (x, .70, 0), rough("botte", .08), wobble=.01)
    # Le jour entre par la fenêtre de gauche.
    s.sun((.72, .42, -.55), 1.0)
    s.lamp((-1.7, -1.3, 2.1), 95, size=.10)
    s.lamp((.28, 1.2, 1.1), 16, accent=True, size=.3)
    s.camera((.25, -3.15, 1.45), (.45, 1.9, .98), 32)
    return s, dict(black=.05, white=.50)


SCENES = {
    "1_street": street, "1_bridge": bridge, "1_rescue": rescue, "2_witness": witness, "2_star": star,
    "3_cradle": cradle, "3_swords": swords, "3_lesson": lesson, "4_road": road, "4_mirror": mirror,
}

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    os.makedirs(args[0], exist_ok=True)
    for name in args[1:] or SCENES:
        stage, look = SCENES[name]()
        stage.print(os.path.abspath(os.path.join(args[0], name + ".png")), **look)
