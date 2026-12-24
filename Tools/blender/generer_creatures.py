"""Loups et slimes : corps low poly originaux, posés sur les squelettes animés Quaternius (CC0).

Usage : blender -b -P generer_creatures.py -- <Assets/Models> [dossier de rendus de contrôle ou -] [noms…]

On importe le squelette et ses animations (Tools/blender/animations, sans modèle)
et on construit les nôtres aux mêmes emplacements d'os.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
from mathutils import Matrix, Vector

from atelier import Mesh, export, portrait_sheet


def load(source):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(os.path.dirname(os.path.abspath(__file__)), "animations", source))
    armature = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    for bone in armature.pose.bones:
        bone.custom_shape = None
    world = armature.matrix_world.copy()
    for obj in [o for o in bpy.data.objects if o != armature]:
        bpy.data.objects.remove(obj)
    armature.matrix_world = world
    armature.animation_data.action = None
    return armature


def dress(armature, mesh, name):
    """Habille le squelette : le maillage, écrit en mètres, passe dans le repère de l'armature."""
    inverse = armature.matrix_world.inverted()
    # Le recalcul des normales se fait en mètres (finish), avant la mise au repère (échelle 1/100).
    obj = mesh.finish(name, armature)
    for v in obj.data.vertices:
        v.co = inverse @ v.co
    return obj


# ------------------------------------------------------------------ loups, chacals et molosses

B = lambda *names: {n: 1 / len(names) for n in names}


def canine_head(m, _, d, w=None):
    """Tête de canidé, gueule entrouverte : crâne, stop, chanfrein, truffe, babines, crocs, yeux, oreilles.
    w : poids imposés (sinon ceux de la tête du loup)."""
    h, back = w or B("Head"), w or B("Head", "Neck3")
    fur, light, glow, k = d["fur"], d["light"], d["glow"], d.get("muzzle", 1)
    fang = d.get("fangs", "croc")
    m.loft([(-1.50, .19, .21, 0, 2.06, back), (-1.64, .225, .225, 0, 2.11, back), (-1.80, .235, .225, 0, 2.13, h), (-1.95, .200, .185, 0, 2.125, h), (-2.06, .135 * k, .130, 0, 2.080, h), (-2.20, .108 * k, .100, 0, 2.050, h),
            (-2.36, .094 * k, .086, 0, 2.030, h), (-2.46, .070 * k, .064, 0, 2.025, h), (-2.50, .040 * k, .040, 0, 2.030, h)], fur, axis="y", sides=10, square=.92)
    # Mâchoire et gueule.
    m.loft([(-1.84, .130 * k, .062, 0, 1.950, h), (-2.05, .098 * k, .046, 0, 1.915, h), (-2.26, .072 * k, .034, 0, 1.900, h), (-2.40, .046 * k, .024, 0, 1.912, h)], light, axis="y", sides=8)
    m.loft([(-1.90, .105 * k, .030, 0, 1.970, h), (-2.36, .056 * k, .018, 0, 1.945, h)], "bouche", axis="y", sides=7)
    m.ball((0, -2.495, 2.062), (.046 * k, .036, .034), "nuit", h, 10, 6)
    for x in (-1, 1):
        m.ball((x * .024 * k, -2.522, 2.056), (.012, .012, .010), "nuit", h, 6, 4)
        # Babines retroussées.
        m.strand([(x * .046 * k, -2.44, 1.985), (x * .088 * k, -2.30, 1.985), (x * .108 * k, -2.12, 1.995), (x * .150 * k, -1.95, 1.985), (x * .185, -1.84, 2.010)], .026, .020, fur, h, lambda p, s=x: (s, 0, .2), 7, None, lambda t: .7 + .5 * math.sin(t * math.pi))
        for y, z, l in ((-2.43, 1.985, .100), (-2.36, 1.980, .040), (-2.29, 1.975, .048), (-2.21, 1.975, .062), (-2.13, 1.980, .050)):
            r = .017 if l > .08 else .012
            wx = (.046 + (y + 2.46) * .20) * k
            m.spike((x * wx, y, z), (x * (wx + .004), y - .012, z - l), r, fang, h)
        m.spike((x * .044 * k, -2.375, 1.925), (x * .050 * k, -2.390, 2.005), .014, fang, h)
        for q in range(3):
            m.spike((x * (.056 + q * .010) * k, -2.30 + q * .07, 1.922), (x * (.058 + q * .010) * k, -2.305 + q * .07, 1.965), .010, fang, h)
        # Œil en amande sous une arcade lourde.
        m.ball((x * .142, -2.015, 2.158), (.036, .044, .026), "nuit", h, 10, 6)
        m.ball((x * .152, -2.028, 2.160), (.028, .034, .0185), glow, h, 10, 6)
        m.ball((x * .172, -2.044, 2.160), (.009, .010, .015), "nuit", h, 6, 4)
        m.strand([(x * .050, -2.130, 2.135), (x * .120, -2.055, 2.196), (x * .200, -1.960, 2.222), (x * .222, -1.870, 2.200)], .040, .026, fur, h, lambda p, s=x: (s * .3, -.5, 1), 7, None, lambda t: .7 + .6 * math.sin(t * math.pi))
        # Favoris.
        for q in range(4):
            a = Vector((x * .195, -1.86 + q * .05, 2.10 - q * .055))
            m.strand([a, a + Vector((x * .060, .10, -.03)), a + Vector((x * .075, .24, -.09))], .056, .024, light if q % 2 else fur, back, lambda p, s=x: (s, 0, 0), 6)
        # Oreille creuse, pavillon clair.
        e, side = d.get("ears", 1), ".L" if x > 0 else ".R"
        ew = (lambda p: w) if w else (lambda p, s=side: B("Ear4" + s) if p.z > 2.40 else B("Head"))
        root, tip = Vector((x * .150, -1.800, 2.255)), Vector((x * (.150 + .105 * e), -1.86, 2.255 + .36 * e))
        rows = []
        for i in range(8):
            t = i / 7
            c = root.lerp(tip, t) + Vector((x * .020 * math.sin(t * math.pi), 0, 0))
            half = .098 * (.75 + .25 * e) * (math.sin(min(1, t * 1.3 + .42) * math.pi / 2) - t ** 2.0 * .97)
            rows.append([c + Vector((u * half * x, v * half, 0)) for u, v in ((-1, -.10), (-.60, -.02), (0, .28), (.60, .02), (1, -.06), (.72, .62), (0, .88), (-.72, .60))])
        ids = m.grid(rows, lambda i, j: light if j in (1, 2) else fur, ew, True, lambda p: (1, 1, 1))
        m.add(ids[-1], fur)


def canine(d):
    """Canidé des failles. d : fur, light, glow, bulk (masse), ruff (collerette), tail, ears, muzzle, stripes, smoke, heads, collar."""
    m, rng = Mesh(2), random.Random(d.get("seed", 3))
    fur, light, glow, g, ruff = d["fur"], d["light"], d["glow"], d.get("bulk", 1), d.get("ruff", 1)
    slim = .5 + .5 * g
    m.loft([(1.00, .09, .13, 0, 1.78, B("Back")), (.86, .245 * slim, .295 * slim, 0, 1.71, B("Back")), (.55, .305 * slim, .365 * slim, 0, 1.69, B("Back")), (.15, .235 * g, .275 * g, 0, 1.73, B("Back", "Torso")),
            (-.22, .305 * g, .39 * g, 0, 1.65, B("Torso", "Torso2")), (-.62, .405 * g, .54 * g, 0, 1.61, B("Torso2")), (-.95, .385 * g, .54 * g, 0, 1.67, B("Torso2", "Torso3")),
            (-1.20, .315 * g, .42 * g, 0, 1.79, B("Torso3", "Neck1")), (-1.45, .235 * slim, .31 * slim, 0, 1.92, B("Neck2")), (-1.66, .195, .25, 0, 2.04, B("Neck3"))], fur, axis="y", sides=11)

    def neck_and_head():
        canine_head(m, None, d)
        for ring, (y, z, r, bone, count) in enumerate(((-1.56, 1.98, .200, "Neck3", 12), (-1.40, 1.89, .245, "Neck2", 13), (-1.20, 1.78, .315, "Neck1", 14), (-1.00, 1.68, .365, "Torso3", 14))):
            rr = r * (g if ring > 1 else slim)
            for i in range(count):
                a = (i + .5 * (ring % 2)) / count * math.tau
                c, s = math.cos(a), math.sin(a)
                base = Vector((c * rr * .90, y, z + s * rr * 1.15))
                long = (.16 + .20 * ruff) * rng.uniform(.85, 1.15)
                out = Vector((c, 0, s))
                m.strand([base, base + out * long * .30 * (.4 + ruff * .6) + Vector((0, long * .45, 0)), base + out * long * .30 * ruff + Vector((0, long * 1.15, -.05))], .085, .030, light if s < -.35 or rng.random() < .16 else fur, B(bone), lambda p, o=out: o, 6)
    start = len(m.verts)
    neck_and_head()
    if d.get("heads", 1) > 1:
        end, base_f = len(m.verts), [(f, n) for f, n in zip(m.faces, m.mats) if min(f) >= start]
        tints = {i: m.tints[i] for i in m.tints if i >= start}
        for side in (-1, 1):
            pivot = Vector((0, -.95, 1.62))
            turn = Matrix.Rotation(math.radians(side * -31), 3, "Z") @ Matrix.Rotation(math.radians(side * 9), 3, "Y") @ Matrix.Rotation(math.radians(7), 3, "X")
            shift = len(m.verts) - start
            for i in range(start, end):
                p = Vector(m.verts[i])
                q = pivot + turn @ (p - pivot) + Vector((side * .13, .10, -.10)) * min(1, max(0, (-1.0 - p.y) / .3))
                m.vert(q, m.weights[i])
                if i in tints:
                    m.tints[i + shift] = tints[i]
            for f, n in base_f:
                m.add([v + shift for v in f], n)
            a, b = pivot + Vector((side * .16, -.02, .12)), pivot + turn @ Vector((0, -.70, .42)) + Vector((side * .13, .10, -.10))
            m.strand([a, a.lerp(b, .5), b], .30, .36, fur, B("Torso3", "Neck1"), None, 14, None, lambda t: 1.1 - .28 * t)

    # Échine : mèches couchées ; fumée ou flammes pour les bêtes de l'ombre.
    top = lambda y: 1.99 + (g - 1) * .55 + (.10 * g if y < -.35 else 0) - max(0, y - .6) * .25
    for k in range(17):
        y = -.98 + k * .115
        bone = "Torso3" if y < -.9 else "Torso2" if y < -.30 else "Torso" if y < .22 else "Back"
        for x in (-.10, 0, .10):
            base = Vector((x * g, y, top(y) - .05 - abs(x) * .35))
            lift = (.050 + .045 * ruff) * (1.3 if x == 0 else .7)
            m.strand([base, base + Vector((x * .3, .10, lift)), base + Vector((x * .5, .25, lift * .5))], .070, .030, d.get("stripes", fur) if (k % 3 == 0 and d.get("stripes")) else fur, B(bone), lambda p: (0, -.3, 1), 6)
        if d.get("smoke") and k % 2 == 0:
            b = Vector((0, y, top(y)))
            h = (.42 - k * .012) * rng.uniform(.8, 1.15)
            m.strand([b - Vector((0, 0, .06)), b + Vector((.03, .08, h * .45)), b + Vector((-.03, .20, h))], .055, .045, d["smoke"] if k % 4 == 0 else fur, B(bone), None, 7)
    # Flancs : poils longs du ventre et du poitrail, rayures.
    for x in (-1, 1):
        for k in range(8):
            y = -.88 + k * .17
            b = Vector((x * .20 * g, y, 1.62 - .47 * g + (0 if y < -.4 else (y + .4) * .32)))
            m.strand([b + Vector((x * .06, 0, .10)), b + Vector((x * .03, .05, 0)), b + Vector((0, .12, -.05 - .10 * ruff))], .070, .026, light, B("Torso2") if y < -.3 else B("Torso"), lambda p, s=x: (s, 0, -.2), 6)
        if d.get("stripes"):
            for k in range(5):
                y = -.66 + k * .25
                r = (.405 if y < -.4 else .31 if y < -.1 else .25 if y < .3 else .305 * slim / g) * g
                m.strand([(x * r * .55, y, 2.02 - (0 if y < -.3 else .05)), (x * r * 1.0, y + .03, 1.82), (x * r * .98, y + .07, 1.60)], .040, .012, d["stripes"], B("Torso2") if y < -.3 else B("Torso") if y < .2 else B("Back"), lambda p, s=x: (s, 0, 0), 6)
    if d.get("scars"):
        for x in (-1, 1):
            for k in range(3):
                y = -.62 + k * .13
                m.strand([(x * .400 * g, y, 1.80), (x * .425 * g, y + .05, 1.62), (x * .385 * g, y + .11, 1.44)], .014, .010, glow, B("Torso2"), lambda p, s=x: (s, 0, 0), 5)
    if d.get("collar"):
        band, stone = d["collar"]
        rows = [[Vector((math.cos(a) * r, y + .10 * math.sin(a), 1.90 + dz + math.sin(a) * r * 1.18)) for a in [i / 24 * math.tau for i in range(24)]] for y, r, dz in ((-1.36, .285 * slim, -.03), (-1.37, .305 * slim, -.03), (-1.47, .280 * slim, .02), (-1.48, .262 * slim, .02))]
        m.grid(rows, band, B("Neck2"))
        for k in range(5):
            a = math.radians(-150 + k * 30)
            m.gem((math.cos(a) * .305 * slim, -1.415 + .10 * math.sin(a) - .010, 1.895 + math.sin(a) * .355 * slim), .030, .030, .040, stone, B("Neck2"), 6)
    beast_legs(m, fur, light, .84 + .30 * (g - .9), True, paw=.86 + .22 * (g - 1))
    tail(m, d.get("tail", "fluffy"), fur, light, rng)
    return m


def tail(m, kind, fur, light, rng):
    line = [(.86, 1.86), (1.05, 1.95), (1.40, 1.93), (1.75, 1.89), (2.05, 1.87), (2.32, 1.90), (2.60, 1.95)]
    radius = {"fluffy": (.075, .100, .150, .165, .140, .090, .020), "whip": (.075, .062, .050, .042, .036, .030, .014), "brush": (.060, .055, .050, .070, .120, .110, .020)}[kind]
    m.loft([(y, r, r * 1.05, 0, z, B(f"Tail{k + 1}")) for k, ((y, z), r) in enumerate(zip(line, radius))], fur, axis="y", sides=8)
    if kind != "whip":
        for k in range(26):
            t = .12 + .80 * k / 25 if kind == "fluffy" else .50 + .44 * k / 25
            i = min(5, int(t * 6))
            u = t * 6 - i
            y, z = line[i][0] * (1 - u) + line[i + 1][0] * u, line[i][1] * (1 - u) + line[i + 1][1] * u
            r, a = radius[i] * (1 - u) + radius[i + 1] * u, k * 2.4
            out = Vector((math.cos(a), 0, math.sin(a)))
            b = Vector((0, y, z)) + out * r * .8
            m.strand([b, b + out * .04 + Vector((0, .11, 0)), b + out * .03 + Vector((0, .25, 0))], .060, .026, light if t > .72 else fur, B(f"Tail{i + 1}"), lambda p, o=out: o, 6)
    else:
        for k in range(5):
            y, z = 2.18 + k * .09, 1.88 + k * .02
            m.spike((0, y, z), (0, y + .10, z + .13), .030, light, B("Tail7"))


def beast_legs(m, fur, dark, k, claw, paw=None):
    """Pattes du squelette de loup, épaissies de k ; griffes ou sabots."""
    q = paw or k

    def legs():
        fu, fl, fp = {"FrontUpperLeg.L": 1}, {"FrontLowerLeg.L": 1}, {"IKFrontLeg.L": 1}
        m.loft([(1.78, .11 * k, .23 * k, .22, -.86, B("FrontShoulder.L", "Torso2")), (1.60, .150 * k, .25 * k, .26, -.89, B("FrontShoulder.L", "Torso2")), (1.42, .150 * k, .205 * k, .30, -.91, fu), (1.12, .118 * k, .140 * k, .33, -.85, B("FrontUpperLeg.L", "FrontLowerLeg.L")),
                (.92, .108 * k, .122 * k, .33, -.88, fl), (.60, .086 * k, .092 * k, .33, -.96, fl), (.26, .080 * k, .086 * k, .33, -1.03, B("FrontLowerLeg.L", "IKFrontLeg.L")), (.10, .076 * k, .080 * k, .33, -1.05, fp)], fur, sides=9)
        bu, bm, bl, bp = {"BackLeg.L": 1}, {"BackUpperLeg.L": 1}, {"BackLowerLeg.L": 1}, {"IKBackLeg.L": 1}
        m.loft([(1.90, .10 * k, .20 * k, .18, .62, B("BackShoulder.L", "Back")), (1.76, .150 * k, .27 * k, .24, .60, B("BackShoulder.L", "Back")), (1.56, .165 * k, .275 * k, .29, .54, bu), (1.32, .125 * k, .19 * k, .34, .46, B("BackLeg.L", "BackUpperLeg.L")),
                (1.08, .112 * k, .15 * k, .34, .80, bm), (.84, .082 * k, .108 * k, .34, 1.15, B("BackUpperLeg.L", "BackLowerLeg.L")), (.50, .076 * k, .088 * k, .34, 1.11, bl),
                (.22, .078 * k, .086 * k, .34, 1.02, B("BackLowerLeg.L", "IKBackLeg.L")), (.10, .074 * k, .078 * k, .34, 1.00, bp)], fur, sides=9)
        for a, d in (((.33, -.80, .86), .20), ((.33, .98, 1.14), .22)):  # fanons derrière le coude et le jarret
            w = fl if a[1] < 0 else bm
            for j in range(3):
                b = Vector(a) + Vector(((j - 1) * .045 * k, .06 * k, -j * .05))
                m.strand([b, b + Vector((0, .07, -.05)), b + Vector((0, .10, -d))], .050 * k, .024, fur, w, lambda p: (0, 1, .2), 6)
        for y, foot, toe in ((-1.05, fp, "FF.L"), (1.00, bp, "FFB.L")):
            if claw:
                m.loft([(y + .10, .070 * q, .060, .335, .068, foot), (y + .02, .096 * q, .078, .335, .078, foot), (y - .10, .105 * q, .070, .335, .070, foot), (y - .17, .090 * q, .054, .335, .054, {toe: 1})], dark, axis="y", sides=9)
                for i, dx in enumerate((-.078, -.027, .027, .078)):
                    long = .30 if i in (1, 2) else .265
                    m.strand([(.335 + dx * q, y - .12, .066), (.335 + dx * 1.12 * q, y - long * .80, .062), (.335 + dx * 1.18 * q, y - long, .028)], .034 * q, .036, dark, {toe: 1}, None, 8, None, lambda t: 1 if t < .9 else .75)
                    m.strand([(.335 + dx * 1.16 * q, y - long + .02, .050), (.335 + dx * 1.22 * q, y - long - .055 * q, .040), (.335 + dx * 1.24 * q, y - long - .095 * q, .004)], .017 * q, .019 * q, "croc", {toe: 1}, None, 6, None, lambda t: 1 - .9 * t)
            else:
                m.loft([(.14, .060 * k, .066 * k, .335, y - .01, foot), (.06, .070 * k, .086 * k, .335, y - .05, foot), (0, .076 * k, .096 * k, .335, y - .07, {toe: 1})], "nuit", sides=8)
    m.mirrored(legs)


def bear(shades=("ours", "ours_clair", "mana")):
    """Ours des failles : bosse d'épaules, toison épaisse, vieilles griffures lumineuses."""
    m, rng, (fur, light, glow) = Mesh(2), random.Random(9), shades
    m.loft([(1.06, .18, .24, 0, 1.70, B("Back")), (.92, .50, .60, 0, 1.50, B("Back")), (.50, .62, .76, 0, 1.42, B("Back")), (.10, .63, .78, 0, 1.41, B("Back", "Torso")),
            (-.28, .65, .82, 0, 1.46, B("Torso", "Torso2")), (-.68, .68, .90, 0, 1.54, B("Torso2")), (-1.02, .58, .78, 0, 1.60, B("Torso2", "Torso3")), (-1.26, .36, .46, 0, 1.80, B("Torso3", "Neck1"))], fur, axis="y", sides=9)
    m.loft([(-1.14, .36, .42, 0, 1.84, B("Neck1")), (-1.44, .33, .36, 0, 1.92, B("Neck2", "Neck3")), (-1.62, .32, .32, 0, 1.98, B("Head", "Neck3")), (-1.86, .30, .28, 0, 2.00, B("Head")), (-2.02, .20, .20, 0, 1.94, B("Head")),
            (-2.28, .135, .130, 0, 1.87, B("Head")), (-2.38, .090, .085, 0, 1.86, B("Head"))], fur, axis="y", sides=8, square=.92)
    m.loft([(-1.94, .150, .070, 0, 1.765, B("Head")), (-2.16, .110, .052, 0, 1.725, B("Head")), (-2.32, .070, .034, 0, 1.725, B("Head"))], light, axis="y", sides=6)
    m.ball((0, -2.385, 1.915), (.062, .042, .042), "nuit", B("Head"), 10, 6)
    for x in (-1, 1):
        m.loft([(-1.74, .105, .105, x * .235, 2.265, B("Head")), (-1.66, .115, .115, x * .240, 2.275, B("Head"))], fur, axis="y", sides=7)
        m.poly([(x * (.235 + .055 * math.cos(a)), -1.748, 2.265 + .055 * math.sin(a)) for a in [i / 6 * math.tau for i in range(6)]], light, B("Head"))
        m.ball((x * .150, -2.035, 2.055), (.034, .036, .026), "nuit", B("Head"), 10, 6)
        m.ball((x * .154, -2.050, 2.056), (.025, .028, .018), glow, B("Head"), 10, 6)
        m.strand([(x * .070, -2.10, 2.050), (x * .140, -2.03, 2.100), (x * .220, -1.93, 2.110)], .045, .030, fur, B("Head"), lambda p: (0, -.4, 1), 7)
        for y, z, h in ((-2.32, 1.815, .100), (-2.18, 1.790, .070)):
            m.spike((x * .080, y, z), (x * .086, y - .014, z - h), .022, "croc", B("Head"))
        for k in range(3):  # vieilles griffures où perce la brume
            y = -.80 + k * .17
            m.strand([(x * .660, y, 1.84), (x * .705, y + .06, 1.62), (x * .690, y + .13, 1.40)], .022, .014, glow, B("Torso2"), lambda p, s=x: (s, 0, 0), 5)
    top = lambda y: 2.30 if y < -.35 else 2.30 - (y + .35) * .20
    for k in range(18):  # épaisse toison sur la bosse, l'échine et les flancs
        y = -1.18 + k * .125
        w = B("Torso3") if y < -.95 else B("Torso2") if y < -.35 else B("Torso") if y < .15 else B("Back")
        for q in range(-5, 6):
            a = math.radians(90 + q * 17 + rng.uniform(-5, 5))
            rx, rz, cz = (.66, .84, 1.50) if y < -.3 else (.64, .78, 1.43)
            out = Vector((math.cos(a), 0, math.sin(a)))
            b = Vector((math.cos(a) * rx * .96, y, cz + math.sin(a) * (top(y) - cz) * .97))
            m.strand([b, b + out * .055 + Vector((0, .12, 0)), b + out * .035 + Vector((0, .28, -.05))], .105, .036, light if (k + q) % 5 == 0 else fur, w, lambda p, o=out: o, 6)
    for ring, (y, z, r, bone) in enumerate(((-1.50, 1.93, .33, "Neck3"), (-1.36, 1.89, .37, "Neck2"), (-1.18, 1.82, .44, "Neck1"))):
        for i in range(14):
            a = (i + .5 * ring) / 14 * math.tau
            out = Vector((math.cos(a), 0, math.sin(a)))
            b = Vector((0, y, z)) + out * r * .92
            m.strand([b, b + out * .06 + Vector((0, .12, 0)), b + out * .05 + Vector((0, .28, -.04))], .105, .036, light if i % 6 == 0 else fur, B(bone), lambda p, o=out: o, 6)
    beast_legs(m, fur, light, 1.85, True)
    m.spike((0, 1.02, 1.86), (0, 1.26, 1.78), .13, fur, B("Tail1"), sides=6)
    return m


# ------------------------------------------------------------------ cerf de brume

def stag():
    """Cerf de brume : même squelette que le loup, silhouette haute et fine, bois de cristal."""
    m = Mesh(2)
    fur, light, glow = "robe", "robe_claire", "mana"
    b = lambda *names: {n: 1 / len(names) for n in names}
    m.loft([(1.00, .09, .13, 0, 1.92, b("Back")), (.86, .22, .27, 0, 1.88, b("Back")), (.52, .265, .335, 0, 1.87, b("Back")), (.12, .225, .285, 0, 1.86, b("Back", "Torso")),
            (-.25, .235, .325, 0, 1.83, b("Torso", "Torso2")), (-.62, .265, .385, 0, 1.84, b("Torso2")), (-.95, .235, .355, 0, 1.93, b("Torso2", "Torso3")), (-1.12, .150, .220, 0, 2.05, b("Torso3"))], fur, axis="y", sides=8)
    # Encolure dressée, puis la tête fine.
    m.loft([(1.92, .185, .270, 0, -.98, b("Torso3")), (2.18, .150, .205, 0, -1.16, b("Neck1")), (2.46, .115, .150, 0, -1.33, b("Neck2")), (2.74, .095, .120, 0, -1.45, b("Neck3")), (2.92, .080, .095, 0, -1.50, b("Head", "Neck3"))], fur, sides=8)
    m.loft([(-1.36, .085, .095, 0, 2.99, b("Head")), (-1.50, .135, .140, 0, 3.01, b("Head")), (-1.68, .120, .120, 0, 2.98, b("Head")), (-1.86, .075, .080, 0, 2.90, b("Head")), (-2.05, .058, .058, 0, 2.84, b("Head")), (-2.12, .034, .034, 0, 2.83, b("Head"))], fur, axis="y", sides=8)
    m.box((-.034, -2.145, 2.825), (.034, -2.09, 2.870), "nuit", b("Head"))
    m.loft([(-1.12, .100, .055, 0, 2.02, b("Torso3")), (-1.18, .085, .050, 0, 1.86, b("Torso3")), (-1.06, .10, .055, 0, 1.70, b("Torso2", "Torso3"))], light, axis="y", sides=6)
    for x in (-1, 1):
        ear = ".L" if x > 0 else ".R"
        m.poly([(x * .098, -1.735, 3.020), (x * .128, -1.635, 3.050), (x * .128, -1.630, 2.995), (x * .108, -1.715, 2.985)], glow, b("Head"))
        tip = (x * .44, -1.42, 3.20)
        m.solid([(x * .10, -1.50, 3.10), (x * .13, -1.52, 2.98), (x * .10, -1.40, 3.02), (x * .27, -1.50, 3.05), tip], [(0, 1, 3), (0, 3, 4), (1, 4, 3), (1, 2, 4), (2, 0, 4), (0, 2, 1)], fur, b("Head"))
        # Bois : deux branches de cristal, chacune avec un andouiller.
        m.spike((x * .060, -1.50, 3.10), (x * .20, -1.34, 3.62), .034, glow, b("Head"), sides=5)
        m.spike((x * .125, -1.425, 3.34), (x * .36, -1.52, 3.66), .022, glow, b("Head"), sides=5)
        m.spike((x * .085, -1.47, 3.20), (x * .13, -1.70, 3.40), .018, glow, b("Head"), sides=5)
        # Taches de lumière sur les flancs.
        for k, (y, z) in enumerate(((.62, 2.04), (.40, 1.95), (.20, 2.05), (-.02, 1.94), (-.24, 2.04), (-.46, 1.95))):
            r = (.225 if z > 2 else .250) if y > .3 else (.200 if z > 2 else .225)
            m.poly([(x * r, y, z + .034), (x * (r + .012), y + .034, z), (x * r, y, z - .034), (x * (r + .012), y - .034, z)][::x], glow, b("Back") if y > .3 else b("Torso"))

    def legs():
        fu, fl, fp = {"FrontUpperLeg.L": 1}, {"FrontLowerLeg.L": 1}, {"IKFrontLeg.L": 1}
        m.loft([(1.86, .08, .20, .17, -.86, b("FrontShoulder.L", "Torso2")), (1.50, .085, .145, .23, -.89, fu), (1.12, .062, .080, .27, -.86, b("FrontUpperLeg.L", "FrontLowerLeg.L")),
                (.95, .058, .068, .28, -.90, fl), (.60, .042, .048, .30, -.96, fl), (.24, .046, .052, .32, -1.03, b("FrontLowerLeg.L", "IKFrontLeg.L")), (.13, .044, .050, .32, -1.05, fp)], fur, sides=6)
        m.loft([(.14, .050, .058, .32, -1.06, fp), (.07, .056, .078, .32, -1.10, fp), (.0, .060, .090, .32, -1.12, {"FF.L": 1})], "nuit", sides=6)
        bu, bm, bl, bp = {"BackLeg.L": 1}, {"BackUpperLeg.L": 1}, {"BackLowerLeg.L": 1}, {"IKBackLeg.L": 1}
        m.loft([(2.02, .08, .20, .15, .62, b("BackShoulder.L", "Back")), (1.68, .125, .235, .23, .56, bu), (1.36, .090, .150, .28, .48, b("BackLeg.L", "BackUpperLeg.L")),
                (1.10, .066, .100, .30, .80, bm), (.86, .050, .066, .32, 1.16, b("BackUpperLeg.L", "BackLowerLeg.L")), (.52, .042, .050, .33, 1.11, bl),
                (.24, .046, .052, .33, 1.03, b("BackLowerLeg.L", "IKBackLeg.L")), (.13, .044, .050, .33, 1.01, bp)], fur, sides=6)
        m.loft([(.14, .050, .058, .33, 1.00, bp), (.07, .056, .078, .33, .96, bp), (.0, .060, .090, .33, .94, {"FFB.L": 1})], "nuit", sides=6)
    m.mirrored(legs)
    # Queue courte, dessous clair.
    m.spike((0, .94, 1.99), (0, 1.26, 1.80), .085, fur, b("Tail1"), sides=5)
    m.spike((0, .98, 1.93), (0, 1.22, 1.74), .055, light, b("Tail1"), sides=5)
    return m


def horse():
    """Cheval de selle : encolure forte, crinière tombante, selle et sacoches (une monture, donc un bagage)."""
    m = Mesh(2)
    coat, dark, mane = "cheval", "cheval_sombre", "crin"
    m.loft([(1.08, .13, .17, 0, 1.90, B("Back")), (.90, .29, .35, 0, 1.87, B("Back")), (.55, .335, .420, 0, 1.86, B("Back")), (.12, .325, .405, 0, 1.80, B("Back", "Torso")),
            (-.25, .330, .425, 0, 1.79, B("Torso", "Torso2")), (-.62, .325, .440, 0, 1.83, B("Torso2")), (-.95, .285, .400, 0, 1.92, B("Torso2", "Torso3")), (-1.14, .190, .270, 0, 2.02, B("Torso3"))], coat, axis="y", sides=12)
    m.loft([(1.84, .235, .385, 0, -.98, B("Torso3")), (2.12, .205, .345, 0, -1.16, B("Neck1")), (2.42, .165, .285, 0, -1.34, B("Neck2")), (2.72, .135, .215, 0, -1.47, B("Neck3")), (2.93, .108, .150, 0, -1.52, B("Head", "Neck3"))], coat, sides=12)
    m.loft([(-1.40, .100, .115, 0, 2.99, B("Head")), (-1.54, .150, .170, 0, 2.99, B("Head")), (-1.74, .138, .160, 0, 2.93, B("Head")), (-1.98, .098, .115, 0, 2.81, B("Head")), (-2.20, .086, .092, 0, 2.70, B("Head")), (-2.34, .078, .078, 0, 2.63, B("Head")), (-2.40, .045, .045, 0, 2.61, B("Head"))], coat, axis="y", sides=12)
    m.poly([(-.030, -1.72, 3.080), (.030, -1.72, 3.080), (.022, -2.12, 2.835), (-.022, -2.12, 2.835)], "robe_claire", B("Head"))  # liste
    for x in (-1, 1):
        m.ball((x * .135, -1.70, 2.995), (.020, .034, .030), "nuit", B("Head"), 8, 6)
        m.ball((x * .062, -2.345, 2.665), (.016, .018, .022), "nuit", B("Head"), 6, 4)
        tip = (x * .115, -1.52, 3.36)
        m.solid([(x * .045, -1.50, 3.10), (x * .125, -1.52, 3.07), (x * .085, -1.43, 3.08), (x * .118, -1.565, 3.20), tip], [(0, 1, 3), (0, 3, 4), (1, 4, 3), (1, 2, 4), (2, 0, 4), (0, 2, 1)], coat, B("Head"))
    # Crinière : des mèches qui tombent d'un seul côté, et un toupet entre les oreilles.
    for k in range(13):
        t = k / 12
        z, y, bone = 3.02 - t * .95, -1.40 + t * .56, "Neck3" if t < .3 else "Neck2" if t < .6 else "Neck1" if t < .85 else "Torso3"
        l = .30 + .10 * math.sin(t * math.pi)
        m.strand([(0, y - .02, z + .07), (.085, y + .02, z + .06), (.165 + t * .05, y - .01, z - l * .5), (.170 + t * .06, y - .03 - .02 * (k % 2), z - l)], .085, .034, mane, B(bone), lambda p: (1, 0, .2), 6)
    for k in range(3):
        m.strand([(0, -1.46, 3.13), ((k - 1) * .035, -1.60, 3.14), ((k - 1) * .055, -1.76, 2.99 - .03 * (k % 2))], .050, .024, mane, B("Head"), lambda p: (0, 0, 1), 6)
    # Bride.
    for y, z, rx, rz in ((-1.62, 2.965, .152, .172), (-2.12, 2.745, .097, .108)):
        m.strand([(math.sin(a) * rx, y + math.cos(a) * .05, z + math.cos(a) * rz) for a in [i / 14 * math.tau for i in range(15)]], .018, .010, "cuir_sombre", B("Head"), None, 5, None, lambda t: 1)
    for x in (-1, 1):
        m.strand([(x * .150, -1.63, 2.96), (x * .118, -1.90, 2.86), (x * .097, -2.12, 2.76)], .015, .009, "cuir_sombre", B("Head"), lambda p: (x, 0, 0), 5, None, lambda t: 1)
        m.strand([(x * .100, -2.12, 2.72), (x * .230, -1.50, 2.36), (x * .200, -.92, 2.36), (0, -.62, 2.42)], .015, .009, "cuir_sombre", B("Neck1", "Torso3"), lambda p: (x, 0, 0), 5, None, lambda t: 1)
    # Selle, tapis bleu nuit, sacoches et couverture roulée.
    w = B("Torso", "Torso2")
    for r, z0, y0, y1, mat, thick in ((.352, 1.50, -.72, .20, "marine", .018), (.372, 1.72, -.60, .06, "cuir", .030)):
        rows = [[Vector((math.sin(a) * r, y, 1.80 + math.cos(a) * (r + .095))) for a in [math.radians(d) for d in range(-112 if mat == "marine" else -80, 113 if mat == "marine" else 81, 16)]] for y in (y0, (y0 + y1) / 2, y1)]
        m.sheet(rows, mat, [w] * 3)
        for row in (rows[0], rows[-1]):
            m.strand(row, thick * 1.4, thick, "or" if mat == "marine" else "cuir_sombre", w, None, 5, None, lambda t: 1)
    m.ball((0, -.50, 2.30), (.12, .085, .095), "cuir_sombre", w, 10, 6)
    m.ball((0, .02, 2.32), (.23, .080, .105), "cuir_sombre", w, 12, 6)
    m.ball((0, -.25, 2.255), (.20, .25, .060), "cuir", w, 12, 6)
    for x in (-1, 1):
        m.box((min(x * .36, x * .56), .22, 1.52), (max(x * .36, x * .56), .72, 1.92), "cuir_clair", B("Back"))
        m.box((min(x * .35, x * .58), .20, 1.84), (max(x * .35, x * .58), .74, 1.97), "cuir", B("Back"))
        m.box((min(x * .575, x * .600), .43, 1.74), (max(x * .575, x * .600), .51, 1.87), "or", B("Back"))
        m.strand([(x * .375, -.28, 2.02), (x * .395, -.28, 1.68), (x * .395, -.28, 1.42)], .030, .012, "cuir_sombre", w, lambda p: (x, 0, 0), 5, None, lambda t: 1)
        m.strand([(x * .40 + math.sin(a) * .012, -.28 + math.sin(a) * .075, 1.36 + math.cos(a) * .075) for a in [i / 10 * math.tau for i in range(11)]], .020, .016, "acier", w, None, 5, None, lambda t: 1)
    m.strand([(math.cos(a) * .10 * 0 + x, .46, 2.36) for x, a in ((-.40, 0), (-.2, 0), (0, 0), (.2, 0), (.40, 0))], .115, .110, "brique", B("Back"), None, 10, None, lambda t: 1)
    for x in (-.22, .22):
        m.strand([(x, .46 + math.sin(a) * .125, 2.36 + math.cos(a) * .125) for a in [i / 10 * math.tau for i in range(11)]], .022, .012, "cuir_sombre", B("Back"), None, 5, None, lambda t: 1)

    def legs():
        fu, fl, fp = {"FrontUpperLeg.L": 1}, {"FrontLowerLeg.L": 1}, {"IKFrontLeg.L": 1}
        m.loft([(1.90, 0.110, 0.293, .20, -.86, B("FrontShoulder.L", "Torso2")), (1.55, 0.144, 0.244, .25, -.89, fu), (1.14, 0.095, 0.127, .28, -.86, B("FrontUpperLeg.L", "FrontLowerLeg.L")),
                (.95, 0.090, 0.107, .29, -.90, fl)], coat, sides=9)
        m.loft([(.98, 0.088, 0.105, .29, -.90, fl), (.60, 0.061, 0.071, .305, -.96, fl), (.26, 0.068, 0.078, .32, -1.03, B("FrontLowerLeg.L", "IKFrontLeg.L")), (.13, 0.063, 0.073, .32, -1.05, fp)], dark, sides=9)
        m.loft([(.15, 0.071, 0.081, .32, -1.06, fp), (.07, 0.090, 0.117, .32, -1.10, fp), (.0, 0.100, 0.134, .32, -1.12, {"FF.L": 1})], "nuit", sides=9)
        bu, bm, bl, bp = {"BackLeg.L": 1}, {"BackUpperLeg.L": 1}, {"BackLowerLeg.L": 1}, {"IKBackLeg.L": 1}
        m.loft([(2.02, 0.122, 0.317, .17, .62, B("BackShoulder.L", "Back")), (1.70, 0.201, 0.366, .24, .56, bu), (1.36, 0.146, 0.244, .29, .48, B("BackLeg.L", "BackUpperLeg.L")),
                (1.10, 0.102, 0.159, .31, .80, bm), (.86, 0.078, 0.107, .325, 1.16, B("BackUpperLeg.L", "BackLowerLeg.L"))], coat, sides=9)
        m.loft([(.90, 0.078, 0.107, .325, 1.14, bl), (.52, 0.063, 0.076, .33, 1.11, bl), (.26, 0.068, 0.078, .33, 1.03, B("BackLowerLeg.L", "IKBackLeg.L")), (.13, 0.063, 0.073, .33, 1.01, bp)], dark, sides=9)
        m.loft([(.15, 0.071, 0.081, .33, 1.00, bp), (.07, 0.090, 0.117, .33, .96, bp), (.0, 0.100, 0.134, .33, .94, {"FFB.L": 1})], "nuit", sides=9)
    m.mirrored(legs)
    for k in range(9):  # queue : des crins longs, chacun à sa place
        a = k / 9 * math.tau
        o = Vector((math.cos(a) * .035, math.sin(a) * .03, 0))
        m.strand([Vector((0, 1.04, 1.98)) + o * .5, Vector((0, 1.24, 1.90)) + o, Vector((0, 1.36, 1.50)) + o * 2.4, Vector((0, 1.34, 1.02 - .05 * (k % 3))) + o * 2.0], .085, .050, mane, {"Tail1": .6, "Tail2": .4}, None, 6)
    return m


# ------------------------------------------------------------------ slime

def slime(venom, shades=None):
    m, rng = Mesh(2), random.Random(8 if venom else 5)
    shell, bright, glow = ("gelee_venin", "gelee_venin_claire", "poison") if venom else ("gelee", "gelee_claire", "seve")
    shell, bright, glow = shades or (shell, bright, glow)

    def weight(p):
        # Du sol (Body, fixe) au sommet (Head3, le plus mobile).
        levels = [(0.0, "Body"), (.47, "Head"), (.99, "Head2"), (1.45, "Head3")]
        for (z0, low), (z1, high) in zip(levels, levels[1:]):
            if p.z <= z1:
                t = min(max((p.z - z0) / (z1 - z0), 0), 1)
                return {low: 1 - t, high: t}
        return {"Head3": 1}

    # Goutte de gelée : base étalée et irrégulière, dôme à facettes. Le noyau de cristal se voit au travers.
    rings = [(0.0, .98), (.10, 1.06), (.38, 1.00), (.75, .88), (1.12, .68), (1.42, .42), (1.60, .16)]
    sides, previous = 10, None
    for k, (z, r) in enumerate(rings):
        ids = []
        for i in range(sides):
            a = (i + .5 * (k % 2)) / sides * math.tau
            rr = r * rng.uniform(.93, 1.07) * (1 + (.10 * math.sin(a * 5) if k < 2 else 0))
            ids.append(m.vert((math.cos(a) * rr, math.sin(a) * rr * .95, z), weight))
        if previous:
            for i in range(sides):
                j = (i + 1) % sides
                m.add((previous[i], previous[j], ids[i]) if k % 2 else (previous[i], previous[j], ids[j]), shell)
                m.add((previous[j], ids[j], ids[i]) if k % 2 else (previous[i], ids[j], ids[i]), shell)
        else:
            m.add(ids, shell)  # dessous : visible quand le slime bascule en mourant
        previous = ids
    m.add(previous, shell)
    m.gem((0, .10, .66), .24, .24, .40, glow, weight, sides=6)
    for k in range(5):
        a = k / 5 * math.tau + .4
        m.gem((math.cos(a) * .50, math.sin(a) * .46 + .08, .42 + .16 * (k % 3)), .055, .055, .075, bright, weight, sides=5)
    # Ce qu'il a déjà digéré : un crâne et des os flottent dans la gelée.
    skull = Vector((.20, -.30, .52)) if not venom else Vector((-.24, -.28, .50))
    m.loft([(skull.z - .10, .070, .075, skull.x, skull.y - .02, weight), (skull.z, .125, .130, skull.x, skull.y, weight), (skull.z + .12, .130, .150, skull.x, skull.y + .02, weight), (skull.z + .20, .070, .080, skull.x, skull.y + .03, weight)], "croc", sides=6)
    for x in (-1, 1):
        m.gem((skull.x + x * .055, skull.y - .128, skull.z + .035), .034, .018, .036, "nuit", weight, sides=4)
    for a, z, l in ((.6, .34, .26), (2.4, .62, .22), (3.6, .30, .28)):
        c = Vector((math.cos(a) * .45, math.sin(a) * .42, z))
        d = Vector((-math.sin(a), math.cos(a), .35)) * l
        m.solid(
            [c - d, c + d, c + Vector((.03, 0, .03)), c + Vector((-.03, 0, .03)), c + Vector((0, .03, -.035))], [(0, 3, 2), (0, 2, 4), (0, 4, 3), (1, 2, 3), (1, 4, 2), (1, 3, 4)], "croc", weight)
    # Gueule béante : une fente sombre bordée de dents de gelée durcie.
    def front(x, z):
        return -.985 + (z - .40) * .23 + x * x * .62
    top = [(-.46, .54), (-.24, .49), (0, .47), (.24, .49), (.46, .54)]
    low = [(.30, .30), (0, .23), (-.30, .30)]
    m.solid([(x, front(x, z) - .035, z) for x, z in top + low] + [(0, -.60, .38)], [tuple(range(8))] + [((i + 1) % 8, i, 8) for i in range(8)], "nuit", weight)
    for x, z, h in ((-.36, .52, .12), (-.20, .49, .15), (-.06, .475, .11), (.09, .475, .14), (.24, .49, .12), (.37, .52, .13)):
        m.spike((x, front(x, z) - .03, z + .015), (x * .96, front(x, z - h) - .075, z - h), .045, "croc", weight, sides=4)
    for x, z, h in ((-.24, .29, .10), (-.02, .235, .12), (.20, .275, .10)):
        m.spike((x, front(x, z) - .03, z - .012), (x, front(x, z + h) - .075, z + h), .040, "croc", weight, sides=4)
    # Excroissances : la masse se hérisse, jamais lisse ni ronde.
    for a, z, r, l in ((.3, .95, .70, .34), (1.1, 1.18, .55, .42), (2.0, 1.10, .58, .36), (2.9, .90, .72, .32), (4.0, 1.32, .30, .26), (5.4, 1.30, .32, .30)):
        c, s = math.cos(a), math.sin(a)
        m.spike((c * r, s * r * .95, z), (c * (r + l), s * (r + l) * .95, z + l * .75), .15, shell, weight, sides=4)
    # Yeux : deux amandes lumineuses, sourcils froncés suggérés par leur inclinaison.
    for x in (-1, 1):
        y = -.885
        m.solid([(x * .17, y - .03, .80), (x * .43, y + .075, .93), (x * .41, y + .070, .73), (x * .22, y - .02, .67), (x * .30, y + .12, .80)],
                [(0, 1, 2, 3), (0, 4, 1), (1, 4, 2), (2, 4, 3), (3, 4, 0)], "nuit", weight)
        m.poly([(x * .225, y - .045, .775), (x * .355, y + .008, .845), (x * .350, y + .008, .755), (x * .250, y - .035, .715)], glow, weight)
    if venom:  # couronne d'épines : on ne le confond pas avec le slime commun
        for k in range(7):
            a = k / 7 * math.tau + .25
            c, s = math.cos(a), math.sin(a)
            m.spike((c * .55, s * .52, 1.14), (c * .98, s * .94, 1.62), .13, bright, weight, sides=5)
        m.spike((0, 0, 1.50), (0, .05, 2.10), .15, bright, weight, sides=5)
    return m


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    models, renders = args[0], args[1] if len(args) > 1 and args[1] != "-" else None
    out = os.path.join(models, "Generated", "creatures")
    blob = "CharacterArmature|"
    pack = dict(fur="loup", light="loup_clair", glow="mana", tail="fluffy")
    alpha = dict(fur="loup_noir", light="loup", glow="mana_violet", tail="fluffy", bulk=1.12, ruff=1.5, ears=1.15, smoke="mana_violet", scars=True)
    for name, source, body, attack, size, center in (
            ("loup", "loup.glb", lambda: canine(pack), "Attack", 5.8, 1.4), ("loup_alpha", "loup.glb", lambda: canine(alpha), "Attack", 5.8, 1.4),
            ("cheval", "loup.glb", horse, "Gallop", 6.6, 1.6), ("cerf_brume", "loup.glb", stag, "Attack", 6.2, 1.7), ("ours_brume", "loup.glb", bear, "Attack", 6.0, 1.4),
            ("slime", "slime.glb", lambda: slime(False), blob + "Bite_Front", 3.2, .9), ("limon_venimeux", "slime.glb", lambda: slime(True), blob + "Bite_Front", 3.2, .9)):
        if args[2:] and name not in args[2:]:
            continue
        armature = load(source)
        mesh = body()
        obj = dress(armature, mesh, name.capitalize())
        export(os.path.join(out, name + ".glb"), [armature, obj], True)
        print(f"CREATURE : {name}.glb ({mesh.triangles} triangles)")
        if renders:
            p = blob if "slime" in source else ""
            portrait_sheet(armature, renders, [(f"{name}_tete", p + "Idle", .3, 38, size, center), (f"{name}_face", p + "Walk", .3, 100, size, center), (f"{name}_dos", attack, .45, 30, size, center)])


if __name__ == "__main__":
    main()
