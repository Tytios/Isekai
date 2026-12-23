"""Loups et slimes : corps low poly originaux, posés sur les squelettes animés Quaternius (CC0).

Usage : blender -b -P generer_creatures.py -- <Assets/Models> [dossier de rendus de contrôle]

On importe le squelette et ses animations (Tools/blender/animations, sans modèle)
et on construit les nôtres aux mêmes emplacements d'os.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
from mathutils import Vector

from atelier import Mesh, export, render_sheet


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


# ------------------------------------------------------------------ loup

def wolf(alpha):
    m, rng = Mesh(), random.Random(3)
    fur, light, glow = ("loup_noir", "loup", "mana_violet") if alpha else ("loup", "loup_clair", "mana")
    g = 1.12 if alpha else 1.0
    b = lambda *names: {n: 1 / len(names) for n in names}

    # Corps, de la croupe à l'encolure : poitrail profond, taille creusée.
    m.loft([(.98, .10, .14, 0, 1.78, b("Back")), (.86, .25, .30, 0, 1.70, b("Back")), (.55, .30, .36, 0, 1.69, b("Back")), (.15, .215, .255, 0, 1.74, b("Back", "Torso")),
            (-.22, .29, .38, 0, 1.64, b("Torso", "Torso2")), (-.62, .42 * g, .56 * g, 0, 1.60, b("Torso2")), (-.95, .40 * g, .56 * g, 0, 1.66, b("Torso2", "Torso3")),
            (-1.20, .32 * g, .43 * g, 0, 1.78, b("Torso3", "Neck1")), (-1.45, .23, .31, 0, 1.90, b("Neck2")), (-1.66, .19, .25, 0, 2.02, b("Neck3"))], fur, axis="y", sides=8)
    # Tête : crâne, chanfrein, truffe, mâchoire.
    m.loft([(-1.58, .20, .22, 0, 2.08, b("Head", "Neck3")), (-1.78, .235, .225, 0, 2.13, b("Head")), (-1.96, .205, .19, 0, 2.12, b("Head")), (-2.10, .125, .125, 0, 2.055, b("Head")),
            (-2.36, .095, .090, 0, 2.02, b("Head")), (-2.47, .060, .060, 0, 2.02, b("Head"))], fur, axis="y", sides=8, square=.9)
    m.loft([(-1.90, .13, .060, 0, 1.935, b("Head")), (-2.15, .085, .042, 0, 1.915, b("Head")), (-2.38, .055, .028, 0, 1.920, b("Head"))], light, axis="y", sides=6)
    m.box((-.045, -2.505, 2.025), (.045, -2.44, 2.085), "nuit", b("Head"))
    for x in (-1, 1):
        m.spike((x * .055, -2.36, 1.965), (x * .058, -2.37, 1.865), .018, "croc", b("Head"))
        m.poly([(x * .105, -2.115, 2.150), (x * .215, -1.965, 2.225), (x * .205, -1.985, 2.125), (x * .125, -2.110, 2.085)], glow, b("Head"))
        ear = ".L" if x > 0 else ".R"
        tip = (x * .30, -1.93, 2.68) if alpha else (x * .27, -1.92, 2.60)
        m.solid([(x * .08, -1.86, 2.30), (x * .24, -1.84, 2.24), (x * .17, -1.72, 2.26), tip], [(0, 1, 3), (1, 2, 3), (2, 0, 3)], fur, lambda p, e=ear: b("Ear4" + e) if p.z > 2.4 else b("Head"))
        m.poly([(x * .115, -1.868, 2.315), (x * .215, -1.855, 2.280), (x * (abs(tip[0]) - .035), -1.930, tip[2] - .09)], light, lambda p, e=ear: b("Ear4" + e) if p.z > 2.4 else b("Head"))

    # Museau plissé, babines et crocs : la gueule reste entrouverte.
    for x in (-1, 1):
        for y, z, h in ((-2.44, 1.985, .085), (-2.27, 1.965, .060), (-2.18, 1.960, .070)):
            m.spike((x * .070, y, z), (x * .074, y - .012, z - h), .017, "croc", b("Head"))
        m.spike((x * .048, -2.40, 1.925), (x * .052, -2.415, 2.000), .014, "croc", b("Head"))
        m.solid([(x * .040, -2.30, 2.105), (x * .100, -2.10, 2.170), (x * .235, -1.93, 2.270), (x * .120, -1.95, 2.330), (x * .110, -2.14, 2.225)],
                [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (0, 3, 2, 1)], fur, b("Head"))
        # Muscles de l'épaule et de la cuisse, en plaques.
        m.plate([(x * .36 * g, -1.08, 1.98), (x * .40 * g, -.66, 2.00), (x * .41 * g, -.56, 1.62), (x * .36 * g, -.80, 1.30), (x * .33 * g, -1.10, 1.52)], (x * .53 * g, -.86, 1.70), fur, b("FrontShoulder.L" if x > 0 else "FrontShoulder.R", "Torso2"))
        m.plate([(x * .29, .36, 1.92), (x * .28, .80, 1.94), (x * .27, .92, 1.62), (x * .32, .62, 1.36), (x * .33, .34, 1.54)], (x * .44, .60, 1.70), fur, b("BackShoulder.L" if x > 0 else "BackShoulder.R", "Back"))
        for k in range(3):  # côtes
            y = -.30 + k * .17
            m.plate([(x * (.31 - k * .025), y, 1.88), (x * (.30 - k * .025), y + .07, 1.86), (x * (.26 - k * .02), y + .08, 1.48), (x * (.28 - k * .02), y, 1.44)], (x * (.345 - k * .03), y + .03, 1.68), light, b("Torso"))

    # Collerette et échine hérissée : mèches en éventail autour du cou, puis le long du dos.
    for ring, (y, z, r, bone, count) in enumerate(((-1.50, 1.93, .22, "Neck2", 9), (-1.24, 1.78, .31, "Neck1", 10), (-.98, 1.66, .38, "Torso3", 10))):
        for i in range(count):
            a = (i + .5 * (ring % 2)) / count * math.tau
            c, s = math.cos(a), math.sin(a)
            base = Vector((c * r * .86, y, z + s * r * 1.12))
            length = (.34 if alpha else .24) * rng.uniform(.85, 1.2)
            m.spike(base, base + Vector((c * length * .55, length, s * length * .55 - .03)), .115, light if s < -.3 else fur, b(bone))
    spots = [(-.70, 2.06, "Torso2"), (-.42, 2.02, "Torso2"), (-.14, 1.99, "Torso"), (.14, 2.00, "Torso"), (.42, 2.03, "Back"), (.68, 1.99, "Back")]
    for k, (y, z, bone) in enumerate(spots):
        if alpha:
            m.spike((0, y, z - .06), (0, y + .20, z + .36 - k * .03), .075, glow if k % 2 == 0 else "loup", b(bone))
        m.spike((0, y + .1, z - .06), (0, y + .36, z + .09), .10, fur, b(bone))
    if alpha:  # cicatrices lumineuses sur les flancs
        for x in (-1, 1):
            for k in range(3):
                y = -.62 + k * .15
                m.poly([(x * .405, y, 1.74), (x * .412, y + .035, 1.73), (x * .375, y + .13, 1.45), (x * .372, y + .10, 1.45)], glow, b("Torso2"))

    def legs():
        fu, fl, fp = {"FrontUpperLeg.L": 1}, {"FrontLowerLeg.L": 1}, {"IKFrontLeg.L": 1}
        m.loft([(1.72, .10, .24, .23, -.88, b("FrontShoulder.L", "Torso2")), (1.46, .125, .20, .30, -.91, fu), (1.12, .110, .135, .33, -.85, b("FrontUpperLeg.L", "FrontLowerLeg.L")),
                (.70, .088, .098, .33, -.94, fl), (.26, .074, .084, .33, -1.03, b("FrontLowerLeg.L", "IKFrontLeg.L")), (.10, .065, .070, .33, -1.05, fp)], fur, sides=6)
        m.loft([(-.98, .070, .050, .33, .060, fp), (-1.10, .092, .062, .33, .062, fp), (-1.24, .080, .046, .33, .046, {"FF.L": 1}), (-1.30, .050, .022, .33, .026, {"FF.L": 1})], light, axis="y", sides=6)
        bu, bm, bl, bp = {"BackLeg.L": 1}, {"BackUpperLeg.L": 1}, {"BackLowerLeg.L": 1}, {"IKBackLeg.L": 1}
        m.loft([(1.86, .10, .22, .20, .62, b("BackShoulder.L", "Back")), (1.62, .145, .27, .29, .56, bu), (1.34, .110, .18, .34, .44, b("BackLeg.L", "BackUpperLeg.L")),
                (1.08, .100, .15, .34, .80, bm), (.84, .075, .105, .34, 1.17, b("BackUpperLeg.L", "BackLowerLeg.L")), (.50, .070, .082, .34, 1.12, bl),
                (.22, .072, .082, .34, 1.02, b("BackLowerLeg.L", "IKBackLeg.L")), (.10, .065, .070, .34, 1.00, bp)], fur, sides=6)
        m.loft([(1.06, .070, .050, .34, .060, bp), (.95, .092, .062, .34, .062, bp), (.82, .080, .046, .34, .046, {"FFB.L": 1}), (.76, .050, .022, .34, .026, {"FFB.L": 1})], light, axis="y", sides=6)
        for y, z0, bone in ((-1.30, .035, "FF.L"), (.76, .035, "FFB.L")):
            for dx in (-.045, 0, .045):
                m.spike((.335 + dx * 1.2, y + .03, z0 + .012), (.335 + dx * 1.4, y - .115, .004), .019, "croc", {bone: 1})
        m.spike((.34, .70, 1.45), (.40, 1.02, 1.30), .12, fur, bu)
    m.mirrored(legs)

    # Queue touffue.
    m.loft([(.84, .075, .080, 0, 1.86, b("Tail1")), (1.05, .10, .11, 0, 1.95, b("Tail2")), (1.40, .16, .17, 0, 1.93, b("Tail3")), (1.75, .18, .19, 0, 1.89, b("Tail4")),
            (2.05, .15, .155, 0, 1.87, b("Tail5", "Tail6")), (2.32, .09, .095, 0, 1.90, b("Tail7"), light), (2.62, .012, .012, 0, 1.95, b("Tail8"), light)], fur, axis="y", sides=6)
    return m


# ------------------------------------------------------------------ cerf de brume

def stag():
    """Cerf de brume : même squelette que le loup, silhouette haute et fine, bois de cristal."""
    m = Mesh()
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


# ------------------------------------------------------------------ slime

def slime(venom, shades=None):
    m, rng = Mesh(), random.Random(8 if venom else 5)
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
    models, renders = args[0], args[1] if len(args) > 1 else None
    out = os.path.join(models, "Generated", "creatures")
    blob = "CharacterArmature|"
    for name, source, body, attack, size, center in (
            ("loup", "loup.glb", lambda: wolf(False), "Attack", 6.2, 1.4), ("loup_alpha", "loup.glb", lambda: wolf(True), "Attack", 6.2, 1.4),
            ("cerf_brume", "loup.glb", stag, "Attack", 6.2, 1.7),
            ("slime", "slime.glb", lambda: slime(False), blob + "Bite_Front", 3.2, .9), ("limon_venimeux", "slime.glb", lambda: slime(True), blob + "Bite_Front", 3.2, .9)):
        armature = load(source)
        mesh = body()
        obj = dress(armature, mesh, name.capitalize())
        if renders:
            p = blob if "slime" in source else ""
            render_sheet(armature, renders, [(f"{name}_1", None, 0, 45, size), (f"{name}_2", p + "Idle", .3, 0, size), (f"{name}_3", p + "Walk", .3, 80, size),
                                             (f"{name}_4", attack, .5, 45, size), (f"{name}_5", p + "Death", 1, 45, size)], center, 14)
        export(os.path.join(out, name + ".glb"), [armature, obj], True)
        print(f"CREATURE : {name}.glb ({mesh.triangles} triangles)")


if __name__ == "__main__":
    main()
