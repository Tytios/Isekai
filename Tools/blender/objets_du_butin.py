"""Les objets du sac et les cartes d'objets, de magie et d'états : de petits modèles maison, photographiés comme les armes.

Usage : blender -b -P objets_du_butin.py -- <Assets/Textures/Items> <Assets/CardArt> [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
import numpy as np  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_taverne as taverne  # noqa: E402
import illustrer_objets as maison  # noqa: E402
import studio_miniatures as s  # noqa: E402
from generer_decor import Builder, box, cylinder, prism  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

ITEMS, CARDS, *only = sys.argv[sys.argv.index("--") + 1:]
rod, V = taverne.rod, Vector
decor.PALETTE.update({
    "poil_noir": ((.035, .035, .055), .9), "poil_noir_c": ((.08, .08, .12), .9), "poil_gris": ((.20, .20, .23), .95), "poil_gris_c": ((.36, .36, .40), .95), "poil_ombre": ((.10, .05, .20), .9), "poil_ombre_c": ((.24, .12, .44), .9),
    "os_i": ((.72, .64, .48), .7), "os_clair": ((.86, .80, .66), .7), "dent_jaune": ((.66, .46, .13), .6), "gencive": ((.42, .10, .10), .7), "corne_noire": ((.05, .045, .06), .4),
    "fer_i": ((.30, .33, .40), .4), "fer_clair": ((.52, .56, .64), .35), "rouille": ((.34, .13, .05), .9), "or_i": ((.80, .48, .10), .35),
    "toile": ((.50, .38, .24), 1.0), "toile_c": ((.64, .52, .35), 1.0), "lin": ((.80, .76, .66), 1.0), "lin_o": ((.60, .55, .46), 1.0), "bleu_i": ((.08, .16, .42), .95), "bleu_c": ((.14, .26, .58), .95),
    "chair": ((.52, .10, .08), .6), "gras": ((.78, .60, .48), .7), "chitine_i": ((.34, .07, .05), .35), "chitine_c": ((.56, .16, .08), .35), "ecaille_r": ((.42, .03, .03), .4), "ecaille_rc": ((.70, .10, .05), .4),
    "ecaille_n": ((.03, .30, .30), .35), "ecaille_nc": ((.08, .52, .46), .35), "maudit": ((.07, .08, .11), .5), "maudit_c": ((.14, .16, .21), .5), "roche_i": ((.17, .18, .22), .9), "roche_c": ((.28, .29, .34), .9),
    "gelee": ((.10, .52, .12), .2), "gelee_c": ((.30, .80, .24), .2), "braise": ((.80, .20, .02), .3), "braise_c": ((1.0, .50, .06), .3), "miel_i": ((.90, .48, .05), .2), "miel_c": ((1.0, .68, .16), .2), "cire": ((.50, .24, .06), .7),
    "glace": ((.45, .72, .92), .15), "glace_c": ((.80, .94, 1.0), .15), "mana_i": ((.05, .32, .95), .15), "mana_c": ((.22, .68, 1.0), .15), "mana_t": ((.04, .10, .30), .25), "mauve": ((.40, .10, .80), .2), "mauve_c": ((.72, .40, 1.0), .2),
    "urne": ((.20, .08, .34), .5), "urne_c": ((.34, .16, .52), .5), "fiole_a": ((.20, .62, .05), .25), "fiole_v": ((.36, .10, .70), .25), "fiole_r": ((.72, .03, .04), .25), "herbe_m": ((.05, .13, .05), .9), "herbe_c": ((.20, .42, .12), .9),
    "plante_n": ((.05, .05, .08), .8), "plante_nc": ((.10, .10, .17), .8), "argile": ((.46, .19, .09), .9), "argile_c": ((.60, .28, .13), .9), "bois_c": ((.56, .33, .16), .9), "ecorce_i": ((.16, .09, .05), 1.0), "parchemin": ((.74, .60, .36), 1.0), "parchemin_o": ((.54, .40, .21), 1.0),
    "sceau": ((.55, .03, .04), .5), "lueur": ((.20, .75, 1.0), .5), "lueur_v": ((.35, 1.0, .40), .5), "feu": ((1.0, .26, .03), .6), "feu_c": ((1.0, .66, .12), .6), "blanc_i": ((.90, .90, .88), 1.0), "suie": ((.05, .045, .05), 1.0),
})
decor.EMISSIVE.update({"lueur": .9, "lueur_v": .8, "feu": 1.0, "feu_c": 1.6, "mana_i": .35, "mana_c": .7, "mauve": .3, "mauve_c": .5, "braise": .4, "braise_c": .9, "gelee_c": .2, "miel_c": .3, "glace_c": .15})


def lump(b, at, r, mats, seed=1, squash=(1, 1, 1), rough=.12, detail=2):
    """Un caillou, une gelée, une motte : une boule à facettes, un peu cabossée."""
    dice, ball = random.Random(seed), bmesh.new()
    bmesh.ops.create_icosphere(ball, subdivisions=detail, radius=r)
    for v in ball.verts:
        v.co *= 1 + dice.uniform(-rough, rough)
    b.merge(ball, lambda f: mats[0] if len(mats) == 1 or dice.random() > .3 else mats[1], lambda co: V((at[0] + co.x * squash[0], at[1] + co.y * squash[1], at[2] + co.z * squash[2])))
    ball.free()


def lathe(b, rings, mats, x=0, y=0, sides=10):
    """Une forme tournée : (hauteur, rayon)…"""
    for k, ((z0, r0), (z1, r1)) in enumerate(zip(rings, rings[1:])):
        if z1 - z0 > 1e-4:
            cylinder(b, x, y, z0, z1, r0, mats[k % len(mats)], segments=sides, top_radius=r1)


def fang(b, points, radii, mats, sides=7):
    for k, (p, q) in enumerate(zip(points, points[1:])):
        rod(b, p, q, radii[k], mats[min(k, len(mats) - 1)], r1=radii[k + 1], sides=sides)


def arc(r, start, end, n, x=0, z=0, y=0):
    return [V((x + r * math.cos(math.radians(start + (end - start) * k / n)), y, z + r * math.sin(math.radians(start + (end - start) * k / n)))) for k in range(n + 1)]


def tooth(name, mats, base=.24, bend=80, wrap=None, root=None):
    b = Builder()
    points = arc(1.3, 180, 180 - bend, 7)
    fang(b, points, [base * (1 - k / 7) ** .75 + .008 for k in range(8)], mats)
    if root:
        fang(b, [points[0] - V((0, 0, .30)), points[0] + V((0, 0, .06))], [base * .8, base * 1.12], [root])
    if wrap:
        for k in range(3):
            a, c = points[0].lerp(points[1], .15 + k * .28), points[0].lerp(points[1], .36 + k * .28)
            rod(b, a, c, base * 1.18, wrap, sides=8)
    return b.finish(name)


def crystal(b, x, y, z, r, h, lean=(0, 0), mats=("glace", "glace_c"), sides=6):
    foot, top = V((x, y, z)), V((x + lean[0] * h, y + lean[1] * h, z + h))
    rod(b, foot, foot.lerp(top, .68), r * .82, mats[0], r1=r, sides=sides)
    rod(b, foot.lerp(top, .68), top, r, mats[1], r1=.012, sides=sides)


def cluster(name, spots, mats, base=None):
    b = Builder()
    if base:
        lump(b, (0, 0, -.04), .62, base, 4, (1.2, .8, .32))
    for x, y, r, h, lx, ly in spots:
        crystal(b, x, y, 0, r, h, (lx, ly), mats)
    return b.finish(name)


def gem(name, mats, cage=None, core=None):
    b = Builder()
    rod(b, (0, 0, 0), (0, 0, .75), .50, mats[0], r1=.62, sides=6)
    rod(b, (0, 0, .75), (0, 0, 1.45), .62, mats[1], r1=.02, sides=6)
    rod(b, (0, 0, 0), (0, 0, -.70), .50, mats[0], r1=.02, sides=6)
    if cage:
        for a in range(0, 360, 60):
            x, y = math.cos(math.radians(a)), math.sin(math.radians(a))
            fang(b, [V((x * .10, y * .10, -.80)), V((x * .60, y * .60, 0)), V((x * .74, y * .74, .75)), V((x * .10, y * .10, 1.55))], [.045] * 4, [cage], 5)
    return b.finish(name)


def acid_flask():
    b = Builder()
    maison.flask(b, "fiole_a", .72, 1.05, .18, sides=8)
    for x, y, z, r in ((.2, -.66, .55, .09), (-.18, -.68, .75, .06), (.05, -.70, .35, .05)):
        lump(b, (x, y, z), r, ("lueur_v",), 1, detail=1)
    return b.finish("acid")


def antidote():
    b = Builder()
    lathe(b, [(0, .28), (.10, .36), (1.15, .36), (1.38, .15), (1.62, .15), (1.66, .21), (1.76, .21)], ("fiole_v",), sides=8)
    cylinder(b, 0, 0, 1.74, 2.0, .14, "liege", segments=7)
    cylinder(b, 0, 0, .42, .84, .375, "etiquette", segments=8)
    prism(b, [V((0, -.40, .78)), V((-.10, -.40, .62)), V((0, -.40, .48)), V((.10, -.40, .62))], V((0, .05, 0)), "herbe_c")
    return b.finish("antidote")


def healing_potion():
    b = Builder()
    maison.flask(b, "fiole_r", .62, .98, .17, sides=9)
    cylinder(b, 0, 0, 1.02, 1.12, .24, "or_i", segments=9)
    return b.finish("potion")


def ale():
    b = Builder()
    taverne.barrel(b, 0, 0, 0, r=.62, h=1.35, tap=False)
    rod(b, (0, -.58, .32), (0, -.86, .32), .07, "laiton_i")
    rod(b, (0, -.80, .32), (0, -.80, .54), .04, "laiton_i")
    lump(b, (0, -.86, .16), .06, ("miel_c",), 2, (1, 1, 1.5), detail=1)
    return b.finish("ale")


def tuft(name, mats, band, seed):
    b, dice = Builder(), random.Random(seed)
    for k in range(34):
        a, wide = dice.uniform(0, math.tau), dice.uniform(.25, .95)
        foot = V((math.cos(a) * .13, math.sin(a) * .13, .10))
        tip = V((math.cos(a) * wide, math.sin(a) * wide * .6, dice.uniform(.75, 1.35)))
        middle = foot.lerp(tip, .5) + V((0, 0, .18))
        fang(b, [foot, middle, tip], [.07, .085, .008], [mats[k % 2]], 4)
    for k in range(10):
        a = k / 10 * math.tau
        fang(b, [V((math.cos(a) * .12, math.sin(a) * .12, 0)), V((math.cos(a) * .24, math.sin(a) * .20, -.42 - .08 * (k % 3)))], [.07, .01], [mats[k % 2]], 4)
    lathe(b, [(-.06, .19), (.02, .21), (.10, .21), (.18, .19)], (band,), sides=9)
    return b.finish(name)


def ancient_relic():
    b = Builder()
    outline = [V((math.sin(math.radians(a)) * r, 0, math.cos(math.radians(a)) * r)) for a, r in ((0, 1.0), (52, .92), (118, 1.02), (150, .84), (182, 1.0), (240, .95), (300, 1.04))]
    prism(b, outline, V((0, .30, 0)), "roche_i")
    prism(b, [p * .82 + V((0, -.05, 0)) for p in outline], V((0, .08, 0)), "roche_c")
    hexa = [V((math.sin(k * math.pi / 3) * .44, -.09, math.cos(k * math.pi / 3) * .44)) for k in range(7)]
    for p, q in zip(hexa, hexa[1:]):
        rod(b, p, q, .032, "lueur", sides=5)
    for p in hexa[::2]:
        rod(b, p, p * 1.45 + V((0, .04, 0)), .025, "lueur", sides=5)
    lump(b, (0, -.09, 0), .13, ("lueur",), 1, detail=1)
    return b.finish("relic")


def bandage():
    b = Builder()
    for k, r in enumerate((.62, .50, .38, .26)):
        rod(b, (0, -.42 - k * .012, 0), (0, .42, 0), r, ("lin", "lin_o")[k % 2], sides=14)
    strip = [V((.58, 0, -.22)), V((.86, 0, -.46)), V((1.22, 0, -.52)), V((1.58, 0, -.44))]
    for p, q in zip(strip, strip[1:]):
        prism(b, [p + V((0, -.40, 0)), q + V((0, -.40, 0)), q + V((0, .40, 0)), p + V((0, .40, 0))], V((0, 0, .06)), "lin")
    return b.finish("bandage")


def bear_claw():
    b = Builder()
    for k, x in enumerate((-.46, 0, .46)):
        fang(b, [V((x * .55, 0, .10)), V((x * 1.0, -.10, -.30)), V((x * 1.15, -.10, -.78)), V((x * .98, .05, -1.22))], [.17, .18, .12, .008], ["corne_noire"], 6)
    lathe(b, [(.0, .34), (.12, .44), (.40, .42), (.58, .26)], ("cuir_i", "cuir_clair"), sides=8)
    rod(b, (-.05, 0, .55), (.12, 0, .98), .07, "cuir_clair", sides=6)
    return b.finish("claw")


def bent_blade():
    b = Builder()
    spine = [(0, .30), (.02, .80), (.10, 1.24), (.40, 1.62), (.44, 1.98), (.36, 2.36)]
    half = [.15, .15, .14, .13, .10, .005]
    for k in range(5):
        (x0, z0), (x1, z1) = spine[k], spine[k + 1]
        prism(b, [V((x0 - half[k], -.03, z0)), V((x0 + half[k], -.03, z0)), V((x1 + half[k + 1], -.03, z1)), V((x1 - half[k + 1], -.03, z1))], V((0, .06, 0)), ("rouille", "fer_i", "fer_clair")[k % 3])
    rod(b, (-.36, 0, .28), (.34, 0, .24), .055, "fer_i")
    rod(b, (0, 0, -.32), (0, 0, .24), .065, "cuir_i")
    lump(b, (0, 0, -.38), .10, ("fer_i",), 3, detail=1)
    return b.finish("bent")


def bone(b, p, q, r, mats=("os_i", "os_clair")):
    p, q = V(p), V(q)
    way = (q - p).normalized()
    side = way.cross(V((0, 1, 0))).normalized()
    rod(b, p, p.lerp(q, .5), r * 1.1, mats[0], r1=r * .8, sides=7)
    rod(b, p.lerp(q, .5), q, r * .8, mats[0], r1=r * 1.1, sides=7)
    for end in (p, q):
        for k in (-1, 1):
            lump(b, end + side * k * r * .9, r * 1.35, (mats[1],), 7, detail=1)


def bone_shard():
    b = Builder()
    for p, q, r in (((-.9, 0, -.2), (.8, 0, .1), .11), ((-.6, -.25, .4), (.7, -.2, -.35), .10), ((-.2, .2, -.5), (.3, .2, .65), .09)):
        bone(b, p, q, r)
    return b.finish("bones")


def ogre_bone():
    b = Builder()
    bone(b, (-.7, 0, -.85), (.7, 0, .85), .19)
    bone(b, (.7, -.22, -.85), (-.7, -.22, .85), .19)
    for z in (-.12, 0, .12):
        rod(b, (-.30, -.42, z), (.30, -.42, z), .05, "cuir_clair", sides=5)
        rod(b, (-.32, -.40, z), (-.30, .20, z), .05, "cuir_clair", sides=5)
        rod(b, (.32, -.40, z), (.30, .20, z), .05, "cuir_clair", sides=5)
    return b.finish("ogre")


def camp_kit():
    b = Builder()
    rod(b, (-.95, 0, .36), (.95, 0, .36), .36, "toile", sides=12)
    for x in (-.96, .96):
        rod(b, (x * .99, 0, .36), (x * 1.01, 0, .36), .24, "toile_c", sides=10)
    for x in (-.52, .52):
        rod(b, (x - .07, 0, .36), (x + .07, 0, .36), .385, "cuir_i", sides=12)
        box(b, x - .10, -.44, .28, x + .10, -.36, .46, "laiton_i")
    rod(b, (-.75, .02, .86), (.75, .02, .86), .17, "bleu_i", sides=9)
    for x in (-.52, .52):
        rod(b, (x - .05, .02, .86), (x + .05, .02, .86), .19, "cuir_i", sides=9)
    lathe(b, [(-.02, .20), (.10, .30), (.36, .30), (.40, .33)], ("fer_i",), x=.98, y=-.52, sides=9)
    fang(b, arc(.30, 10, 170, 6, .98, .40, -.52), [.025] * 7, ["fer_clair"], 5)
    return b.finish("camp")


def carcass():
    b = Builder()
    lump(b, (0, 0, 0), .66, ("chair", "chair"), 5, (1.15, .72, .92), .10)
    lump(b, (.16, .06, .10), .64, ("gras",), 6, (1.12, .70, .94), .08)
    bone(b, (.45, 0, .40), (1.18, 0, 1.02), .12)
    lathe(b, [(-.07, .26), (.07, .26)], ("lin",), x=.0, y=-.30, sides=9)
    return b.finish("meat")


def shellplate():
    b = Builder()
    for k in range(4):
        z, w = .75 - k * .42, (.52, .72, .78, .60)[k]
        rows = [(-w, .16, z + .26), (-w * .55, -.12, z + .34), (0, -.24, z + .38), (w * .55, -.12, z + .34), (w, .16, z + .26)]
        low = [(x * 1.06, y - .10, h - .52) for x, y, h in rows]
        for i in range(4):
            prism(b, [V(rows[i]), V(rows[i + 1]), V(low[i + 1]), V(low[i])], V((0, .08, 0)), ("chitine_i", "chitine_c")[(i + k) % 2])
        fang(b, [V((0, -.28, z + .10)), V((0, -.58, z + .22))], [.08, .008], ["os_i"], 5)
    return b.finish("shell")


def scale(name, mats, spikes=0, ribs=0, glow=None):
    """Une grande écaille : un écusson bombé, sa nervure, ses pointes."""
    b = Builder()
    rim = [(0, 1.05), (.52, .72), (.80, .10), (.62, -.52), (0, -1.15), (-.62, -.52), (-.80, .10), (-.52, .72)]
    for k, ((x0, z0), (x1, z1)) in enumerate(zip(rim, rim[1:] + rim[:1])):
        prism(b, [V((x0, 0, z0)), V((x1, 0, z1)), V((0, -.34, .05))], V((0, .12, 0)), mats[k % 2])
    for k in range(ribs):
        a = math.radians(-60 + 120 * k / max(1, ribs - 1))
        rod(b, (0, -.30, -.85), (math.sin(a) * .68, -.14, -.05 + math.cos(a) * .82), .045, mats[1], r1=.025, sides=5)
    for k in range(spikes):
        z = .70 - k * .46
        fang(b, [V((0, -.28, z)), V((0, -.62, z + .26))], [.13, .008], [mats[1]], 5)
    if glow:
        for path in (((0, -.40, .55), (.16, -.36, .18), (-.06, -.40, -.10), (.12, -.32, -.60)), ((.16, -.36, .18), (.50, -.20, .30)), ((-.06, -.40, -.10), (-.48, -.20, -.26))):
            for p, q in zip(path, path[1:]):
                rod(b, p, q, .032, glow, sides=5)
    return b.finish(name)


def cloth():
    b = Builder()
    for k, (z, x) in enumerate(((0, 0), (.22, .05), (.44, -.03))):
        box(b, -.80 + x, -.52, z, .80 + x, .52, z + .19, ("bleu_i", "bleu_c")[k % 2])
        rod(b, (.80 + x, -.52, z + .095), (.80 + x, .52, z + .095), .095, ("bleu_c", "bleu_i")[k % 2], sides=8)
    rod(b, (-.72, -.18, .84), (.62, -.18, .84), .20, "lin", sides=10)
    box(b, -.10, -.56, -.02, .06, .56, .65, "ruban")
    return b.finish("cloth")


def jelly(name, mats, seed):
    b = Builder()
    lump(b, (0, 0, 0), .80, (mats[0], mats[1]), seed, (1.10, .9, .82), .10)
    for x, y, z, r in ((.72, -.30, -.38, .26), (-.70, -.34, -.42, .20), (.30, -.50, .56, .16)):
        lump(b, (x, y, z), r, (mats[1],), seed + 2, detail=1)
    return b.finish(name)


def pouch(name, content, body, seed):
    b = Builder()
    lathe(b, [(0, .44), (.12, .62), (.50, .70), (.86, .52), (1.02, .40), (1.10, .50), (1.20, .56)], body, sides=10)
    lump(b, (0, 0, 1.14), .47, content, seed, (1, 1, .55), .06)
    cylinder(b, 0, 0, .96, 1.04, .45, "cuir_i", segments=10)
    rod(b, (.0, -.44, 1.0), (.18, -.60, .74), .035, "cuir_i", sides=5)
    return b.finish(name)


def giant_heart():
    b = Builder()
    half = [(0, .52), (.26, .86), (.62, .90), (.92, .58), (.86, .10), (.50, -.46), (0, -.98)]
    for side in (-1, 1):
        points = [V((x * side, 0, z)) for x, z in half]
        for k, (p, q) in enumerate(zip(points, points[1:])):
            prism(b, [p, q, V((side * .34, -.40, .18))] if side > 0 else [q, p, V((side * .34, -.40, .18))], V((0, .55, 0)), ("roche_i", "roche_c")[k % 2])
    for path in (((0, -.36, .50), (.10, -.42, .16), (-.12, -.40, -.18), (.04, -.26, -.72)), ((.10, -.42, .16), (.56, -.34, .30)), ((-.12, -.40, -.18), (-.52, -.30, .02), (-.62, -.24, .44))):
        for p, q in zip(path, path[1:]):
            rod(b, p, q, .038, "lueur", sides=5)
    return b.finish("heart")


def golem_core():
    b = Builder()
    for k in range(8):
        a0, a1 = math.radians(k * 45 + 3), math.radians(k * 45 + 42)
        prism(b, [V((math.cos(a) * r, 0, math.sin(a) * r)) for a, r in ((a0, .54), (a0, 1.0), ((a0 + a1) / 2, 1.06), (a1, 1.0), (a1, .54))], V((0, .34, 0)), ("roche_i", "roche_c")[k % 2])
    cylinder(b, 0, 0, -.01, .01, .01, "roche_i")
    rod(b, (0, .30, 0), (0, .06, 0), .56, "maudit", sides=8)
    rod(b, (0, .06, 0), (0, -.30, 0), .40, "mana_i", r1=.16, sides=6)
    for k in range(4):
        a = math.radians(k * 90 + 22)
        rod(b, (math.cos(a) * .42, -.02, math.sin(a) * .42), (math.cos(a) * .92, -.04, math.sin(a) * .92), .03, "lueur", sides=5)
    return b.finish("core")


def hearty_stew():
    b, dice = Builder(), random.Random(4)
    maison.bowl(b)
    top = max(v.co.z for v in b.bm.verts)
    for k in range(26):
        a, far = dice.uniform(0, math.tau), dice.uniform(0, .78)
        lump(b, (math.cos(a) * far, math.sin(a) * far, top - .02), dice.uniform(.10, .17), (("chair", "racine", "herbe_c")[k % 3],), k, detail=1)
    return b.finish("stew")


def iron_ingot():
    b = Builder()
    for x, y, z in ((-.46, 0, 0), (.46, 0, 0), (0, 0, .36)):
        low, high = [V((x - .40, y - .80, z)), V((x + .40, y - .80, z)), V((x + .28, y - .70, z + .33)), V((x - .28, y - .70, z + .33))], None
        prism(b, low, V((0, 1.5, 0)), ("fer_i", "fer_clair")[z > 0])
    return b.finish("ingot")


def iron_ore():
    b = Builder()
    lump(b, (0, 0, 0), .80, ("roche_i", "roche_c"), 8, (1.1, .9, .85), .16)
    for x, y, z, r in ((.30, -.64, .18, .20), (-.36, -.58, -.10, .17), (.02, -.52, .50, .15), (.52, -.40, -.30, .14), (-.50, -.30, .42, .13)):
        lump(b, (x, y, z), r, ("rouille", "fer_clair"), 3, detail=1, rough=.2)
    return b.finish("ore")


def hide(name, mats, fur=False):
    b, dice = Builder(), random.Random(9)
    for k in range(3):
        box(b, -.80 + k * .04, -.58, k * .20, .80 - k * .05, .58, k * .20 + .17, mats[k % 2])
        rod(b, (-.80 + k * .04, -.58, k * .20 + .085), (-.80 + k * .04, .58, k * .20 + .085), .085, mats[(k + 1) % 2], sides=7)
    for k in range(150 if fur else 0):
        x, y = dice.uniform(-.78, .74), dice.uniform(-.60, .56)
        fang(b, [V((x, y, .55)), V((x + dice.uniform(.05, .16), y - dice.uniform(.05, .20), .55 + dice.uniform(.08, .20)))], [.07, .006], [mats[k % 2]], 4)
        if k % 3 == 0:
            z = dice.uniform(.05, .55)
            fang(b, [V((x, -.58, z)), V((x + .06, -.74, z - .12))], [.06, .006], [mats[k % 2]], 4)
    for x in (-.36, .36):
        box(b, x - .05, -.62, -.02, x + .05, .60, .60 if not fur else .66, "cuir_i")
    return b.finish(name)


def old_coin():
    b = Builder()
    rod(b, (0, 0, 0), (0, .16, 0), 1.0, "laiton_i", sides=18)
    rod(b, (0, -.05, 0), (0, .02, 0), .86, "cuir_i", sides=18)
    points = [V((math.sin(k * math.pi / 3) * .50, -.07, math.cos(k * math.pi / 3) * .50)) for k in range(7)]
    for p, q in zip(points, points[1:]):
        rod(b, p, q, .055, "or_i", sides=5)
    lump(b, (0, -.05, 0), .16, ("or_i",), 2, (1, .5, 1), detail=1)
    return b.finish("coin")


def poultice():
    b = Builder()
    lathe(b, [(0, .34), (.08, .40), (.42, .72), (.52, .78), (.58, .76)], ("argile", "argile_c"), sides=11)
    lump(b, (0, 0, .54), .62, ("herbe_c", "herbe_i"), 5, (1, 1, .34), .10)
    for a in (-40, 10, 60):
        leaf(b, V((0, 0, .66)), a, .62, "herbe_i")
    return b.finish("poultice")


def leaf(b, foot, angle, long, mat, wide=.16):
    way = V((math.sin(math.radians(angle)), -.25, math.cos(math.radians(angle))))
    side = V((way.z, 0, -way.x)) * wide
    tip, half = foot + way * long, foot + way * long * .5
    prism(b, [foot, half + side, tip, half - side], V((0, .04, 0)), mat)


def rare_recipe():
    b = Builder()
    box(b, -.62, -.02, -.72, .62, .02, .72, "parchemin")
    for z in (-.78, .78):
        rod(b, (-.76, -.04, z), (.76, -.04, z), .13, "parchemin_o", sides=9)
        for x in (-.80, .80):
            rod(b, (x * .97, -.04, z), (x * 1.08, -.04, z), .08, "bois_i", sides=7)
    for z, w in ((.42, .42), (.26, .34), (.10, .40)):
        box(b, -w, -.04, z, w, -.02, z + .045, "encre")
    lump(b, (0, -.06, -.32), .20, ("sceau",), 4, (1, .4, 1), .06)
    for a in (-1, 1):
        prism(b, [V((a * .02, -.05, -.42)), V((a * .16, -.05, -.42)), V((a * .24, -.05, -.80)), V((a * .08, -.05, -.74))], V((0, .02, 0)), "ruban")
    return b.finish("recipe")


def royal_jelly():
    b = Builder()
    for k in range(6):
        a0, a1 = math.radians(k * 60), math.radians(k * 60 + 60)
        prism(b, [V((math.cos(a) * r, math.sin(a) * r, 0)) for a, r in ((a0, .60), (a0, .80), (a1, .80), (a1, .60))], V((0, 0, .52)), ("cire", "cuir_clair")[k % 2])
    cylinder(b, 0, 0, 0, .10, .74, "cire", segments=6)
    lump(b, (0, 0, .52), .56, ("miel_i", "miel_c"), 2, (1, 1, .8), .05)
    rod(b, (0, 0, .82), (0, 0, 1.34), .24, "miel_c", r1=.015, sides=7)
    return b.finish("jelly")


def shade_essence():
    b = Builder()
    lathe(b, [(0, .46), (.10, .52), (.95, .52), (1.10, .32), (1.24, .32)], ("poil_ombre_c", "urne_c"), sides=9)
    cylinder(b, 0, 0, 1.22, 1.44, .30, "liege", segments=8)
    cylinder(b, 0, 0, .98, 1.10, .50, "fer_i", segments=9)
    for k, (x, z) in enumerate(((-.22, .30), (.18, .46), (-.04, .70))):
        lump(b, (x, -.48, z), .15, ("mauve_c", "mauve"), k + 2, (1, .5, 1.5), detail=1)
    fang(b, [V((.05, 0, 1.44)), V((.24, 0, 1.70)), V((.02, 0, 1.96)), V((.20, 0, 2.24))], [.12, .10, .07, .01], ["mauve"], 6)
    return b.finish("essence")


def soul_urn():
    b = Builder()
    lathe(b, [(0, .30), (.10, .36), (.20, .26), (.42, .56), (.82, .70), (1.12, .52), (1.26, .34), (1.36, .44), (1.44, .46)], ("urne", "urne_c"), sides=10)
    cylinder(b, 0, 0, .76, .86, .715, "or_i", segments=10)
    for side in (-1, 1):
        fang(b, [V((side * .60, 0, 1.00)), V((side * .96, 0, 1.12)), V((side * .82, 0, 1.42)), V((side * .42, 0, 1.38))], [.055] * 4, ["or_i"], 6)
    for x, h, lean in ((-.14, .55, -.12), (.10, .75, .14), (0, .40, 0)):
        rod(b, (x, 0, 1.40), (x + lean, 0, 1.40 + h), .15, "lueur", r1=.01, sides=6)
    return b.finish("urn")


def spider_silk():
    b = Builder()
    for z in (0, 1.18):
        cylinder(b, 0, 0, z, z + .16, .66, "bois_i", segments=12)
    for k in range(9):
        z = .16 + k * .113
        cylinder(b, 0, 0, z, z + .113, (.46, .52)[k % 2], ("blanc_i", "lin")[k % 2], segments=12, top_radius=(.52, .46)[k % 2])
    fang(b, [V((.50, -.10, .40)), V((.80, -.30, .16)), V((1.08, -.34, -.02)), V((1.40, -.30, .06))], [.025] * 4, ["blanc_i"], 5)
    return b.finish("silk")


def stolen_trinket():
    b = Builder()
    lathe(b, [(0, .40), (.12, .58), (.44, .64), (.76, .40), (.86, .24), (1.0, .36), (1.08, .40)], ("toile", "toile_c"), sides=9)
    cylinder(b, 0, 0, .80, .90, .28, "ruban", segments=9)
    fang(b, arc(.25, 0, 360, 12, .62, .22, -.52), [.05] * 13, ["or_i"], 6)
    rod(b, (.62, -.52, .48), (.62, -.52, .68), .10, "mana_c", r1=.03, sides=6)
    for x, y in ((-.52, -.56), (-.76, -.40)):
        cylinder(b, x, y, 0, .06, .18, "or_i", segments=10)
    return b.finish("trinket")


def tools():
    b = Builder()
    rod(b, (-.80, 0, -.95), (.52, 0, .62), .075, "bois_c")
    way = V((1.32, 0, 1.57)).normalized()
    side = V((-way.z, 0, way.x))
    head = V((.52, 0, .62))
    prism(b, [head + side * a + way * c + V((0, -.15, 0)) for a, c in ((-.42, -.13), (.34, -.13), (.46, .0), (.34, .15), (-.42, .15))], V((0, .30, 0)), "fer_i")
    rod(b, (.80, -.24, -.95), (.18, -.24, -.20), .085, "cuir_i")
    prism(b, [V((.26, -.27, -.18)), V((.10, -.27, -.30)), V((-.80, -.27, .78)), V((-.52, -.27, .98))], V((0, .05, 0)), "fer_clair")
    for k in range(9):
        p = V((.10, -.27, -.30)).lerp(V((-.80, -.27, .78)), (k + .2) / 9)
        prism(b, [p, p + V((-.12, 0, .02)), p + V((-.06, 0, .10))], V((0, .05, 0)), "fer_clair")
    return b.finish("tools")


def travel_ration():
    b = Builder()
    box(b, -1.0, -.62, -.06, 1.0, .62, .0, "bleu_i")
    maison.loaf(b, -.25, .08, 0, 1.15, .34)
    prism(b, [V((.35, -.50, 0)), V((.98, -.40, 0)), V((.80, .10, 0))], V((0, 0, .36)), "fromage")
    lump(b, (-.55, -.42, .16), .18, ("chair",), 3, detail=1)
    lump(b, (-.18, -.48, .15), .16, ("chair", "gras"), 5, detail=1)
    return b.finish("ration")


def unknown_plant():
    b = Builder()
    fang(b, [V((0, 0, -.9)), V((.06, 0, -.2)), V((-.03, 0, .5)), V((.03, 0, .95))], [.06, .055, .04, .02], ["plante_n"], 6)
    for k, (z, a) in enumerate(((-.4, -62), (-.25, 58), (.1, -50), (.25, 48), (.55, -34), (.62, 32), (.85, 0))):
        leaf(b, V((0, 0, z)), a, .72 - k * .04, ("plante_n", "plante_nc")[k % 2], .17)
    for x, z in ((-.18, 1.05), (.20, 1.10), (.02, 1.42)):
        rod(b, (0, 0, .92), (x, -.05, z), .018, "plante_n", sides=5)
        lump(b, (x, -.05, z), .085, ("lueur",), 2, detail=1)
    return b.finish("plant")


def venom_gland():
    b = Builder()
    lump(b, (0, 0, 0), .62, ("gelee", "herbe_c"), 4, (.86, .8, 1.15), .07)
    fang(b, [V((0, 0, .60)), V((.12, 0, .96)), V((.44, 0, 1.12)), V((.66, 0, .96))], [.20, .14, .11, .08], ["gencive"], 7)
    lump(b, (.72, 0, .70), .10, ("lueur_v",), 1, (1, 1, 1.6), detail=1)
    for p, q in (((-.46, -.30, .30), (-.16, -.50, -.20)), ((-.16, -.50, -.20), (-.30, -.36, -.62)), ((-.16, -.50, -.20), (.26, -.46, -.34))):
        rod(b, p, q, .035, "gelee_c", sides=5)
    return b.finish("gland")


def whetstone():
    b = Builder()
    prism(b, [V((-1.0, -.32, 0)), V((1.0, -.32, 0)), V((.94, -.28, .34)), V((-.94, -.28, .34))], V((0, .62, 0)), "roche_c")
    box(b, -.92, -.24, .33, .92, .26, .42, "fer_clair")
    box(b, -1.10, -.40, -.18, 1.10, .40, .0, "bois_i")
    rod(b, (-.50, -.06, .47), (.55, .02, .47), .03, "fer_i", sides=5)
    return b.finish("stone")


def wood_figurine():
    b = Builder()
    prism(b, [V((-.62, -.18, .10)), V((-.56, -.18, .44)), V((.30, -.18, .50)), V((.52, -.18, .40)), V((.46, -.18, .02))], V((0, .36, 0)), "bois_c")
    for x, y in ((-.50, -.12), (-.42, .12), (.36, -.12), (.44, .12)):
        rod(b, (x, y, .16), (x + .03, y, -.70), .075, "bois_c", r1=.05, sides=6)
    rod(b, (.40, 0, .36), (.70, 0, 1.0), .15, "bois_c", r1=.10, sides=7)
    rod(b, (.62, 0, 1.04), (1.02, 0, .88), .13, "bois_c", r1=.07, sides=7)
    for side in (-1, 1):
        fang(b, [V((.64, side * .06, 1.10)), V((.50, side * .24, 1.40)), V((.62, side * .30, 1.72))], [.04, .035, .012], ["coeur_clair"], 5)
        rod(b, (.50, side * .24, 1.40), (.30, side * .32, 1.60), .03, "coeur_clair", r1=.01, sides=5)
    box(b, -.80, -.36, -.80, .80, .36, -.68, "bois_i")
    return b.finish("deer")


def wood_log():
    b = Builder()
    for x, z in ((-.42, 0), (.42, 0), (0, .70)):
        rod(b, (x, -.95, z), (x, .95, z), .40, "ecorce_i", sides=10)
        rod(b, (x, -.97, z), (x, -.94, z), .345, "bois_c", sides=10)
        rod(b, (x, -.985, z), (x, -.96, z), .20, "coeur_clair", sides=9)
        rod(b, (x, -.995, z), (x, -.97, z), .08, "bois_i", sides=7)
    return b.finish("logs")


def flame():
    b = Builder()
    for x, y, h, r, lean in ((0, 0, 1.7, .42, .06), (-.38, .05, 1.15, .28, -.22), (.38, .02, 1.25, .30, .20), (-.14, -.22, .95, .24, -.05), (.18, -.24, .80, .20, .10)):
        for scale_by, mat, front in ((1, "feu", 0), (.62, "feu_c", -.20)):
            rod(b, (x, y + front, .02), (x, y + front, .36 * h * scale_by), r * .55 * scale_by, mat, r1=r * scale_by, sides=7)
            rod(b, (x, y + front, .36 * h * scale_by), (x + lean * h, y + front, h * scale_by), r * scale_by, mat, r1=.01, sides=7)
    for k in range(5):
        rod(b, (math.cos(k * 1.26) * .75, math.sin(k * 1.26) * .5, -.10), (-math.cos(k * 1.26) * .2, 0, .06), .10, "suie", sides=6)
    return b.finish("flame")


def fireball():
    b = Builder()
    lump(b, (0, 0, 0), .62, ("feu_c", "feu"), 3, rough=.10)
    dice = random.Random(2)
    for _ in range(26):
        way = V((dice.uniform(-1, .3), dice.uniform(-.6, .6), dice.uniform(-.8, .8))).normalized()
        fang(b, [way * .5, way * .8 + V((-.35, 0, -.22)), way * .9 + V((-1.0, 0, -.7))], [.20, .16, .01], [("feu", "feu_c")[dice.random() > .6]], 5)
    return b.finish("fireball")


def zigzag():
    b = Builder()
    side = [(.10, 1.5), (-.52, .10), (-.06, .16), (-.36, -1.5), (.56, .34), (.12, .28), (.62, 1.5)]
    prism(b, [V((x, -.10, z)) for x, z in side], V((0, .22, 0)), "lueur")
    return b.finish("bolt")


def candle():
    b = Builder()
    lathe(b, [(0, .60), (.08, .66), (.14, .60)], ("fer_i",), sides=11)
    lathe(b, [(.12, .40), (.24, .34), (.86, .30), (.96, .22)], ("lin", "lin_o"), sides=9)
    for a, z in ((200, .30), (270, .12), (330, .44)):
        x, y = math.cos(math.radians(a)) * .33, math.sin(math.radians(a)) * .33
        fang(b, [V((x, y, .84)), V((x * 1.05, y * 1.05, z))], [.05, .09], ["lin"], 6)
    rod(b, (0, 0, .92), (.05, 0, 1.16), .03, "suie", sides=5)
    lump(b, (.05, 0, 1.17), .05, ("feu",), 1, detail=1)
    return b.finish("candle")


def shackle():
    b = Builder()
    fang(b, arc(.62, -60, 240, 14), [.13] * 15, ["fer_i", "fer_clair"], 7)
    rod(b, (-.42, 0, -.56), (.42, 0, -.56), .10, "fer_clair", sides=7)
    lump(b, (0, -.05, -.56), .20, ("rouille", "fer_i"), 3, detail=1)
    for k in range(3):
        z = -.92 - k * .34
        ring = [V((math.cos(a) * .12 * (1 if k % 2 else .35), math.sin(a) * .12 * (.35 if k % 2 else 1), z + math.sin(a + (0 if k % 2 else 1.57)) * .20)) for a in (i / 10 * math.tau for i in range(11))]
        fang(b, ring, [.045] * 11, ["fer_i"], 5)
    return b.finish("shackle")


def puddle(mats):
    b = Builder()
    lump(b, (0, 0, 0), 1.0, mats, 6, (1.15, .8, .28), .12)
    for x, z, r in ((-.5, .30, .22), (.42, .36, .26), (0, .44, .32), (.1, .86, .15), (-.25, 1.15, .10)):
        lump(b, (x, -.25, z), r, (mats[1],), 3, (1, 1, 1.2), detail=1)
    return b.finish("puddle")


def cocoon():
    b = Builder()
    lathe(b, [(-1.0, .12), (-.70, .36), (-.10, .50), (.45, .42), (.80, .16)], ("lin", "blanc_i"), sides=9)
    for z, r, tilt in ((-.55, .46, .14), (-.15, .53, -.16), (.25, .50, .12), (.55, .38, -.10)):
        fang(b, [V((math.cos(a) * r, math.sin(a) * r, z + math.cos(a) * tilt)) for a in (i / 12 * math.tau for i in range(13))], [.035] * 13, ["blanc_i"], 5)
    return b.finish("cocoon")


def sprig():
    b = Builder()
    fang(b, [V((0, 0, -.9)), V((.05, 0, 0)), V((0, 0, .8))], [.06, .05, .02], ["herbe_i"], 6)
    for k, (z, a) in enumerate(((-.35, -58), (-.2, 56), (.1, -48), (.25, 46), (.5, -30), (.6, 30), (.75, 0))):
        leaf(b, V((0, 0, z)), a, .75 - k * .04, ("herbe_c", "gelee_c")[k % 2], .20)
    return b.finish("sprig")


def antler():
    b = Builder()
    for side in (-1, 1):
        beam = [V((side * .16, 0, -.9)), V((side * .42, 0, -.2)), V((side * .78, 0, .45)), V((side * .70, 0, 1.25))]
        fang(b, beam, [.12, .10, .075, .012], ["glace", "glace", "glace_c"], 6)
        for foot, tip in ((beam[1], (.05, 0, .55)), (beam[1].lerp(beam[2], .5), (1.12, 0, .30)), (beam[2], (1.22, 0, 1.05)), (beam[2].lerp(beam[3], .4), (.36, 0, 1.15))):
            rod(b, foot, (side * tip[0], tip[1], tip[2]), .065, "glace", r1=.01, sides=5)
        cylinder(b, side * .16, 0, -.98, -.86, .19, "poil_gris", segments=7)
    return b.finish("antler")


def flat_stone():
    b = Builder()
    lump(b, (0, 0, 0), .95, ("roche_c", "roche_i"), 12, (1.25, .95, .34), .08)
    for p, q in (((-.70, -.50, .20), (-.10, -.42, .30)), ((-.10, -.42, .30), (.30, -.10, .34)), ((.30, -.10, .34), (.78, .02, .24))):
        rod(b, p, q, .02, "roche_i", sides=4)
    return b.finish("flat")


def flying_acid():
    b = Builder()
    lump(b, (0, 0, 0), .62, ("gelee", "gelee_c"), 3, rough=.10)
    dice = random.Random(5)
    for _ in range(18):
        way = V((dice.uniform(-1, .2), dice.uniform(-.6, .6), dice.uniform(-.8, .8))).normalized()
        fang(b, [way * .5, way * .8 + V((-.35, 0, -.22)), way * .9 + V((-.95, 0, -.65))], [.18, .13, .01], [("gelee", "gelee_c")[dice.random() > .6]], 5)
    return b.finish("acidball")


# ───────────── Les cartes trouvées sous les donjons ─────────────


def pit_prop():
    """Deux étais, un linteau, et ce qu'ils retiennent encore."""
    b = Builder()
    for x, lean in ((-.62, .06), (.62, -.05)):
        rod(b, (x, 0, 0), (x + lean, 0, 1.35), .13, "ecorce_i", r1=.11, sides=8)
        rod(b, (x + lean * .25, 0, .30), (x + lean * .30, 0, .38), .145, "fer_i", r1=.145, sides=8)
    rod(b, (-.92, 0, 1.46), (.92, 0, 1.40), .14, "bois_c", sides=8)
    dice = random.Random(4)
    for k in range(9):
        lump(b, (-.85 + k * .21, dice.uniform(-.12, .16), 1.70 + dice.uniform(-.05, .13)), dice.uniform(.13, .21), ("roche_i", "roche_c"), k)
    for x, y, r in ((-.24, -.2, .19), (.10, .05, .24), (.34, -.25, .13), (-.98, -.1, .16), (.98, 0, .18)):
        lump(b, (x, y, r * .7), r, ("roche_i", "roche_c"), int(r * 100))
    return b.finish("prop")


def powder_keg():
    b = Builder()
    lathe(b, [(0, .40), (.22, .50), (.55, .55), (.88, .50), (1.10, .40)], ("bois_c",), sides=12)
    for z, r in ((.14, .475), (.40, .555), (.70, .555), (.94, .475)):
        cylinder(b, 0, 0, z, z + .07, r, "fer_i", segments=12)
    points = [V((0, 0, 1.08)), V((.04, 0, 1.26)), V((.20, 0, 1.36)), V((.36, 0, 1.32)), V((.46, 0, 1.44))]
    fang(b, points, [.05, .045, .045, .04, .035], ["lin"])
    for k in range(8):
        a = math.tau * k / 8
        rod(b, points[-1], points[-1] + V((math.cos(a) * .24, 0, math.sin(a) * .24)), .035, "feu_c" if k % 2 else "feu", r1=.004, sides=4)
    lump(b, points[-1], .08, ("feu_c",), 3)
    return b.finish("keg")


def silk_anchor():
    """Un crochet au bout d'un fil gros comme le doigt."""
    b = Builder()
    fang(b, [V((0, 0, 1.9)), V((.03, 0, 1.5)), V((-.02, 0, 1.1)), V((0, 0, .72))], [.05, .06, .06, .07], ["blanc_i"])
    for k in range(5):
        rod(b, (0, 0, .62 + k * .075), (0, 0, .68 + k * .075), .13 - .012 * k, "lin", sides=9)
    for turn in (0, 120, 240):
        a = math.radians(turn + 12)
        curl = [(0, .62), (.22, .28), (.46, .18), (.62, .36), (.64, .58)]
        fang(b, [V((math.cos(a) * r, math.sin(a) * r, z)) for r, z in curl], [.09, .08, .07, .05, .008], ("fer_i", "fer_clair"))
    return b.finish("anchor")


def silk_curtain():
    b = Builder()
    rod(b, (-1.0, 0, 1.75), (1.0, 0, 1.80), .07, "ecorce_i", sides=7)
    dice = random.Random(8)
    ends = []
    for k in range(9):
        x, long = -.84 + k * .21, dice.uniform(1.05, 1.65)
        points = [V((x + math.sin(t * 2.2 + k) * .04, 0, 1.76 - long * t / 4)) for t in range(5)]
        fang(b, points, [.035, .03, .028, .026, .02], ["blanc_i"], sides=5)
        ends.append(points)
        if k % 3 == 1:
            lump(b, points[-1], .11, ("lin", "lin_o"), k, squash=(.8, .8, 1.5))
    for one, two in zip(ends, ends[1:]):
        for t in (1, 2, 3):
            low = (one[t] + two[t]) / 2 - V((0, 0, .09))
            rod(b, one[t], low, .016, "blanc_i", sides=4)
            rod(b, low, two[t], .016, "blanc_i", sides=4)
    return b.finish("curtain")


def held_line():
    """Trois écus au coude à coude, les lances par-dessus."""
    b = Builder()
    for k, x in enumerate((-.62, 0, .62)):
        y = -.06 * (k == 1)
        shape = [V((x - .33, y, 1.05)), V((x - .30, y, .42)), V((x, y, .02)), V((x + .30, y, .42)), V((x + .33, y, 1.05))]
        prism(b, shape, V((0, -.09, 0)), "bleu_i" if k != 1 else "bleu_c")
        inner = [V((x, y - .09, .60)) + (p - V((x, y, .60))) * .55 for p in shape]
        prism(b, inner, V((0, -.05, 0)), "fer_clair")
        rod(b, (x + .12, .10, .1), (x + .12, .10, 1.72), .035, "bois_c", sides=6)
        rod(b, (x + .12, .10, 1.70), (x + .12, .10, 2.02), .085, "fer_clair", r1=.006, sides=4)
    return b.finish("line")


def marching_boot():
    b = Builder()
    lathe(b, [(.30, .23), (.55, .24), (1.05, .30), (1.12, .33), (1.24, .33)], ("cuir_i", "cuir_i", "cuir_clair", "cuir_clair"), sides=9)
    for k, (x, r) in enumerate(((0, .25), (.22, .23), (.44, .20), (.62, .15))):
        lump(b, (x, 0, .20), r, ("cuir_i",), k + 1, squash=(1.05, .92, .80), rough=.03)
    box(b, -.26, -.21, 0, .74, .21, .08, "suie")
    box(b, -.26, -.20, .06, .06, .20, .14, "suie")
    rod(b, (0, 0, .44), (0, 0, .52), .262, "fer_i", sides=9)
    for k, z in enumerate((.42, .24, .06)):
        rod(b, (-.72 - .10 * k, 0, z + .3), (-.36, 0, z + .3), .02, "lueur", r1=.045, sides=4)
    return b.finish("boot")


def toll_receipt():
    b = Builder()
    page = [V((-.62, .10, .05)), V((.50, .10, .05)), V((.56, .10, 1.62)), V((-.56, .10, 1.62))]
    prism(b, page, V((0, .05, 0)), "parchemin")
    for k in range(5):
        rod(b, (-.40 + .02 * k, .06, 1.38 - .19 * k), (.36 - .16 * (k % 2), .06, 1.38 - .19 * k), .022, "suie", sides=4)
    rod(b, (.26, .07, .34), (.26, 0, .34), .17, "sceau", sides=11)
    for x, z, r in ((-.52, .20, .27), (-.20, .10, .24), (-.40, .52, .22)):
        rod(b, (x, -.10, z), (x, -.20, z), r, "or_i", sides=12)
        rod(b, (x, -.20, z), (x, -.23, z), r * .62, "miel_c", sides=6)
    return b.finish("receipt")


def sluice_gate():
    b = Builder()
    for x in (-.74, .74):
        box(b, x - .13, -.16, 0, x + .13, .16, 1.85, "roche_i")
    box(b, -.90, -.18, 1.80, .90, .18, 2.02, "roche_c")
    for k in range(4):
        box(b, -.60 + k * .30, -.05, .78, -.32 + k * .30, .05, 1.62, "bois_c" if k % 2 else "ecorce_i")
    for z in (.92, 1.42):
        box(b, -.60, -.09, z, .60, -.05, z + .08, "fer_i")
    dice = random.Random(2)
    for k in range(7):
        x = -.50 + k * .165
        fang(b, [V((x, 0, .74)), V((x, -.22, .46)), V((x * 1.25, -.55, .14)), V((x * 1.6, -.95, .03))], [.10, .12, .14, .05], ["mana_c" if k % 2 else "glace"])
    for k in range(9):
        lump(b, (dice.uniform(-.8, .8), dice.uniform(-.9, -.4), dice.uniform(.12, .38)), dice.uniform(.03, .07), ("glace_c",), k)
    return b.finish("sluice")


def bellows():
    b = Builder()
    leaf_shape = [(-.95, .05), (-.62, .36), (-.10, .46), (.34, .30), (.62, .09), (.62, -.09), (.34, -.30), (-.10, -.46), (-.62, -.36), (-.95, -.05)]
    for z, lift, mat in ((.30, 0, "ecorce_i"), (.78, .30, "bois_c")):
        prism(b, [V((x, y, z + lift * (.62 - x) * .5)) for x, y in leaf_shape], V((0, 0, .07)), mat)
    for k in range(4):
        t = (k + .5) / 4
        ring = [V((x * (.94 - .05 * (k % 2)), y * (.94 - .08 * (k % 2)), .37 + t * (.42 + .30 * (.62 - x) * .5))) for x, y in leaf_shape]
        prism(b, ring, V((0, 0, .11)), "cuir_i" if k % 2 else "cuir_clair")
    rod(b, (.56, 0, .56), (1.12, 0, .50), .10, "fer_i", r1=.05, sides=8)
    for y, z in ((0, .33), (0, 1.20)):
        rod(b, (-.90, y, z), (-1.35, y, z + (.08 if z > 1 else -.04)), .06, "ecorce_i", sides=6)
    for k in range(6):
        a = math.radians(-30 + 12 * k)
        rod(b, (1.16, 0, .50), (1.16 + math.cos(a) * (.55 + .12 * (k % 2)), 0, .50 + math.sin(a) * .6), .08, "feu_c" if k % 2 else "feu", r1=.006, sides=5)
    return b.finish("bellows")


def hot_iron():
    """L'enclume, la lame encore rouge, le marteau qui retombe."""
    b = Builder()
    box(b, -.34, -.24, 0, .34, .24, .16, "maudit")
    box(b, -.20, -.16, .16, .20, .16, .46, "maudit_c")
    box(b, -.50, -.24, .46, .46, .24, .74, "maudit")
    rod(b, (.44, 0, .62), (1.02, 0, .66), .16, "maudit_c", r1=.02, sides=8)
    prism(b, [V((-.72, -.13, .76)), V((.42, -.07, .76)), V((.62, 0, .76)), V((.42, .07, .76)), V((-.72, .13, .76))], V((0, 0, .06)), "braise_c")
    rod(b, (-.72, 0, .79), (-1.12, 0, .79), .05, "ecorce_i", sides=6)
    rod(b, (-.62, .05, 1.92), (.16, 0, 1.16), .055, "bois_c", sides=7)
    head = V((.20, 0, 1.12))
    side = V((.70, 0, .72)).normalized()
    rod(b, head - side * .30, head + side * .30, .17, "fer_clair", sides=6)
    for k in range(9):
        a = math.radians(15 + 19 * k)
        rod(b, (.08 + math.cos(a) * .16, -.10, .86 + math.sin(a) * .06), (.08 + math.cos(a) * (.42 + .16 * (k % 2)), -.10, .86 + math.sin(a) * (.30 + .10 * (k % 3))), .026, "feu_c", r1=.004, sides=4)
    return b.finish("anvil")


def crossed_swords():
    """L'icône du jeu : deux épées croisées devant un éclat de mana."""
    b = Builder()
    for side in (-1, 1):
        way = V((side * .62, 0, .78)).normalized()
        across = V((way.z, 0, -way.x))
        foot, y = way * -1.25, V((0, -.16 * side - .1, 0))
        blade = [(.42, -.17), (.42, .17), (2.35, .15), (2.75, 0), (2.35, -.15)]
        for half, mat in ((1, "fer_clair"), (-1, "fer_i")):
            prism(b, [foot + y + way * .42, foot + y + way * .42 + across * .17 * half, foot + y + way * 2.35 + across * .15 * half, foot + y + way * 2.75], V((0, .10, 0)), mat)
        rod(b, foot + y + way * .40 - across * .46, foot + y + way * .40 + across * .46, .085, "or_i")
        rod(b, foot + y - way * .22, foot + y + way * .36, .085, "cuir_i")
        lump(b, foot + y - way * .30, .14, ("mana_c",), 2, detail=1)
    return b.finish("swords")


ICE = [(0, 0, .30, 1.7, 0, 0), (-.40, .05, .22, 1.15, -.30, 0), (.42, .02, .24, 1.25, .32, 0), (-.18, -.26, .17, .80, -.16, -.12), (.20, -.28, .18, .72, .20, -.12), (-.70, .1, .15, .66, -.55, 0), (.72, .1, .15, .60, .55, 0)]
# objet : (modèle, tour, hauteur de l'appareil)
MAKE = {
    "acid_flask": (acid_flask, 12, 8), "antidote": (antidote, 12, 8), "healing_potion": (healing_potion, 12, 8), "ale": (ale, 24, 16), "alpha_mane": (lambda: tuft("mane", ("poil_noir", "poil_noir_c"), "cuir_clair", 3), 0, 4),
    "shadow_fur": (lambda: tuft("fur", ("poil_ombre", "poil_ombre_c"), "fer_i", 8), 0, 4), "ancient_relic": (ancient_relic, 18, 6), "bandage": (bandage, 32, 24), "bear_claw": (bear_claw, 14, 6), "bent_blade": (bent_blade, 16, 0),
    "bone_shard": (bone_shard, 10, 14), "ogre_bone": (ogre_bone, 14, 6), "camp_kit": (camp_kit, 20, 16), "carcass": (carcass, -14, 10), "chitin_plate": (shellplate, 24, 6), "cursed_plate": (lambda: scale("cursed", ("maudit", "maudit_c"), glow="lueur"), 18, 4),
    "dragon_scale": (lambda: scale("dragon", ("ecaille_r", "ecaille_rc"), spikes=3), 28, 6), "naga_scale": (lambda: scale("naga", ("ecaille_n", "ecaille_nc"), ribs=5), 14, 4), "cloth": (cloth, 28, 28),
    "ember_jelly": (lambda: jelly("ember", ("braise", "braise_c"), 5), 16, 12), "slime_jelly": (lambda: jelly("slime", ("gelee", "gelee_c"), 7), 16, 12), "flour": (lambda: pouch("flour", ("blanc_i", "lin"), ("toile_c", "toile"), 3), 10, 22),
    "salt": (lambda: pouch("salt", ("blanc_i", "glace_c"), ("cuir_i", "cuir_clair"), 6), -12, 22), "frost_crystal": (lambda: cluster("frost", ICE, ("glace", "glace_c")), 8, 10),
    "mana_crystal": (lambda: cluster("crystal", ICE[:3], ("mana_i", "mana_c"), ("roche_i", "roche_c")), 10, 10), "mana_shard": (lambda: cluster("shard", [(0, 0, .26, 1.5, .28, 0)], ("mana_t", "mana_i")), 14, 6), "mana_heart": (lambda: gem("mheart", ("mauve", "mauve_c"), "or_i"), 14, 8),
    "moonstone": (lambda: gem("moon", ("glace", "blanc_i")), 16, 8), "giant_heart": (giant_heart, 14, 6), "golem_core": (golem_core, 22, 8), "hearty_stew": (hearty_stew, 16, 32), "iron_ingot": (iron_ingot, 34, 22), "iron_ore": (iron_ore, 12, 14),
    "leather": (lambda: hide("leather", ("cuir_i", "cuir_clair")), 28, 28), "wolf_pelt": (lambda: hide("pelt", ("poil_gris", "poil_gris_c"), True), 28, 30), "old_coin": (old_coin, 26, 10), "poultice": (poultice, 14, 24), "rare_recipe": (rare_recipe, 14, 6),
    "royal_jelly": (royal_jelly, 16, 20), "shade_essence": (shade_essence, 12, 8), "soul_urn": (soul_urn, 12, 8), "spider_silk": (spider_silk, 16, 16), "stolen_trinket": (stolen_trinket, 8, 18), "tools": (tools, 10, 4), "travel_ration": (travel_ration, 18, 26),
    "unknown_plant": (unknown_plant, 8, 4), "venom_gland": (venom_gland, 10, 6), "whetstone": (whetstone, 28, 22), "wood_figurine": (wood_figurine, -24, 8), "wood_log": (wood_log, 32, 18),
    "iron_fang": (lambda: tooth("ifang", ("fer_i", "fer_clair"), .24, 86, root="gencive"), 16, 0), "wolf_fang": (lambda: tooth("wfang", ("os_i", "os_clair"), .24, 70), 16, 0), "goblin_tooth": (lambda: tooth("gtooth", ("dent_jaune",), .34, 46, root="gencive"), 20, 0),
    "boar_tusk": (lambda: tooth("btusk", ("os_i", "os_clair"), .26, 118, wrap="cuir_clair"), 18, 0), "mist_antler": (antler, 14, 0), "flat_stone": (flat_stone, 18, 46), "horse": (None, 58, 9),
    "orc_tusk": (lambda: tooth("tusk", ("os_i", "os_clair"), .32, 88, wrap="cuir_i"), 18, 0),
}
GREEN, GOLD, FROST = (np.array(c) for c in ((.36, .85, .20), (1.0, .62, .16), (.55, .88, 1.0)))
MX, MY = s.MX, s.MY
# carte : (modèle, tour, hauteur, taille à l'image, inclinaison, effets derrière, effets devant)
ART = {
    "item_acid": (acid_flask, 12, 8, 620, 24, [(s.glow, MX, MY, 330, GREEN, .6)], [(s.drops, [(700, 560, 20), (760, 700, 14), (690, 790, 11)], GREEN)]),
    "item_antidote": (antidote, 12, 8, 640, 0, [(s.glow, MX, MY, 330, s.VIOLET, .6)], []), "item_potion": (healing_potion, 12, 8, 640, 0, [(s.glow, MX, MY, 330, np.array([1.0, .12, .12]), .55)], []),
    "item_bandage": (bandage, 32, 24, 640, 0, [(s.glow, MX, MY, 330, s.WHITE, .35)], []), "item_poultice": (poultice, 14, 24, 620, 0, [(s.glow, MX, MY, 330, GREEN, .5)], []),
    "item_whetstone": (whetstone, 28, 22, 660, 0, [(s.burst, 520, 480, 260, s.ORANGE, 17)], []),
    "magic_bolt": (lambda: cluster("shard", [(0, 0, .30, 1.8, 0, 0)], ("mana_i", "mana_c")), 14, 6, 640, 48, [(s.rush, 48, s.BLUE, 8, 200, 500), (s.glow, 540, 470, 240, s.CYAN, .8)], []),
    "magic_fireball": (fireball, 0, 0, 760, 0, [(s.glow, 500, 520, 420, s.ORANGE, 1.0), (s.rush, 55, s.ORANGE, 7, 210, 480)], []),
    "magic_frost": (lambda: cluster("spear", [(0, 0, .26, 2.0, 0, 0), (-.12, -.16, .13, 1.0, -.05, 0), (.14, -.16, .12, .9, .06, 0)], ("glace", "glace_c")), 10, 4, 700, 52, [(s.rush, 52, FROST, 7, 210, 500), (s.shards, MX, MY, 400, FROST, 22)], []),
    "magic_lightning": (zigzag, 14, 0, 760, 14, [(s.glow, MX, MY, 420, s.CYAN, .7), (s.bolts, MX, MY, 900, s.CYAN, 6)], []),
    "magic_mend": (sprig, 8, 4, 560, 0, [(s.glow, MX, MY, 380, GREEN, .7), (s.ring, MX, MY, 370, GREEN, 4)], []),
    "magic_ward": (lambda: gem("ward", ("mana_i", "mana_c")), 14, 8, 430, 0, [(s.shell, MX, 600, 370, 400, s.CYAN), (s.glow, MX, MY, 260, s.CYAN, .8)], []),
    "skill_acid_spit": (flying_acid, 0, 0, 720, 0, [(s.glow, 500, 520, 400, GREEN, .8), (s.rush, 55, GREEN, 6, 210, 480)], [(s.drops, [(250, 640, 22), (330, 760, 16), (420, 700, 12)], GREEN)]),
    "icon": (crossed_swords, 0, 0, 760, 0, [(s.glow, MX, MY, 420, s.BLUE, .8), (s.ring, MX, MY, 400, s.CYAN, 3)], []),
    "outing_prop": (pit_prop, 16, 8, 640, 0, [(s.smoke, MX, 930, 330, 40, s.GRAY * .7, 20)], []),
    "outing_fuse": (powder_keg, 14, 12, 560, -8, [(s.glow, 560, 330, 260, s.ORANGE, .8)], [(s.shards, 560, 330, 210, np.array([1.0, .66, .16]), 12)]),
    "outing_anchor": (silk_anchor, 18, 8, 560, 28, "web", []), "outing_curtain": (silk_curtain, 10, 4, 700, 0, [(s.glow, MX, MY, 380, s.WHITE, .3)], []),
    "outing_line": (held_line, 14, 6, 690, 0, [(s.shell, MX, 600, 400, 400, s.CYAN)], []),
    "outing_step": (marching_boot, 16, 12, 620, -10, [(s.rush, 90, s.BLUE, 7, 190, 480), (s.smoke, 250, 920, 240, 50, s.GRAY * .7, 16)], []),
    "outing_toll": (toll_receipt, -14, 6, 560, 8, [(s.glow, MX, MY, 360, s.ORANGE, .4)], []),
    "outing_sluice": (sluice_gate, 12, 16, 640, 0, [(s.glow, MX, 720, 380, s.BLUE, .7)], []),
    "outing_bellows": (bellows, 8, 16, 760, -14, [(s.glow, 700, 520, 300, s.ORANGE, .9)], []),
    "outing_forge": (hot_iron, 18, 12, 680, 0, [(s.glow, 440, 560, 360, s.ORANGE, .8)], []),
    "status_burn": (flame, 0, 6, 640, 0, [(s.glow, MX, 600, 420, s.ORANGE, .8)], []),
    "status_chill": (lambda: cluster("frost", ICE, ("glace", "glace_c")), 8, 10, 640, 0, [(s.glow, MX, 600, 400, FROST, .6), (s.shards, MX, 520, 390, FROST, 16)], []),
    "status_exhaustion": (candle, 8, 14, 540, 0, [(s.smoke, 430, 330, 60, 220, s.GRAY, 16)], []), "status_hobble": (shackle, 14, 6, 700, 0, [(s.glow, MX, MY, 300, s.STEEL, .35)], []),
    "status_spit": (lambda: puddle(("gelee", "gelee_c")), 0, 14, 640, 0, [(s.glow, MX, 640, 380, GREEN, .5)], [(s.drops, [(200, 460, 16), (640, 420, 20), (560, 300, 12)], GREEN)]),
    "status_venom": (venom_gland, 10, 6, 620, 0, [(s.glow, MX, MY, 380, GREEN, .7), (s.ring, MX, MY, 390, GREEN, 3)], [(s.drops, [(610, 610, 18), (640, 730, 12)], GREEN)]),
    "status_web": (cocoon, 10, 6, 560, 0, "web", []),
}


def web(rgb, dice):
    """Une toile : huit rayons, des fils qui pendent un peu entre eux."""
    spokes = [s.toward(k * 45 + dice.uniform(-6, 6), 420) for k in range(8)]
    for p in spokes:
        rgb = s.neon(rgb, dice, [(MX, MY), p], 2.4, s.WHITE * .8, .8)
    for far in (.32, .55, .78, .98):
        for (ax, ay), (bx, by) in zip(spokes, spokes[1:] + spokes[:1]):
            p, q = (MX + (ax - MX) * far, MY + (ay - MY) * far), (MX + (bx - MX) * far, MY + (by - MY) * far)
            sag = (MX + ((ax + bx) / 2 - MX) * far * .86, MY + ((ay + by) / 2 - MY) * far * .86)
            rgb = s.neon(rgb, dice, [p, sag, q], 2.0, s.WHITE * .8, .7)
    return rgb


def build(make):
    if make is None:
        # Le cheval est celui du jeu.
        s.MODELS = os.path.join(ITEMS, "..", "..", "Models", "Generated") if "Assets" in ITEMS else os.path.abspath("Assets/Models/Generated")
        s.load_beast("cheval")
        return bpy.context.scene, None
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene, obj = bpy.context.scene, make()
    if obj.name not in scene.collection.objects:
        scene.collection.objects.link(obj)
    for polygon in obj.data.polygons:
        polygon.use_smooth = False
    bpy.context.view_layer.update()
    return scene, obj


def item(name):
    make, turn, height = MAKE[name]
    scene, _ = build(make)
    middle, size, right, up, look = s.aim(scene, s.vertices(), turn, height, 1024, 1024, 1.22)
    s.light(scene, middle, size, right, up, look)
    color, alpha = s.draw(*s.shoot(scene, name, 1024, 1024, middle, size, look), 2, 1.3)
    s.write(s.halve(s.cut_out(s.background(1024, 1024), color, alpha, 9)), name)


def card(name):
    make, turn, height, long, tilt, behind, ahead = ART[name]
    dice = random.Random(name)
    scene, obj = build(make)
    points = [obj.matrix_world @ v.co for v in obj.data.vertices]
    pose = Matrix.Rotation(math.radians(tilt), 4, "Y") @ Matrix.Rotation(math.radians(height), 4, "X") @ Matrix.Rotation(math.radians(-turn), 4, "Z")
    points = [pose @ p for p in points]
    low, high = (V([pick(p[i] for p in points) for i in range(3)]) for pick in (min, max))
    grow = long / 100 / max(high.x - low.x, high.z - low.z)
    obj.matrix_world = Matrix.Scale(grow, 4) @ Matrix.Translation(-(low + high) / 2) @ pose @ obj.matrix_world
    bpy.context.view_layer.update()
    size, axes = s.W / 100, (V((1, 0, 0)), V((0, 0, 1)), V((0, -1, 0)))
    camera = scene.camera = bpy.data.objects.new("Appareil", bpy.data.cameras.new("Appareil"))
    scene.collection.objects.link(camera)
    camera.data.angle, camera.data.clip_end = 2 * math.atan(.5 / s.NEAR), size * 50
    camera.location, camera.rotation_euler = axes[2] * size * s.NEAR, axes[2].to_track_quat("Z", "Y").to_euler()
    s.light(scene, V(), 9.7, *axes)
    color, alpha = s.draw(*s.shoot(scene, name, s.W, s.H, V(), size, axes[2]), 2, 1.3)
    rgb = s.neon(s.background(s.W, s.H), dice, s.HEXAGON, 6, s.CYAN * 1.15)
    if behind == "web":
        rgb, behind = web(rgb, dice), []
    for effect, *args in behind:
        rgb = effect(rgb, dice, *args)
    rgb = s.cut_out(np.clip(rgb, 0, 1), color, alpha, 8)
    for effect, *args in ahead:
        rgb = effect(rgb, dice, *args)
    s.write(s.halve(s.sparks(rgb, dice, s.EMBER)), name)


for table, draw, place in ((MAKE, item, ITEMS), (ART, card, CARDS)):
    s.OUT = place
    for key in table:
        if not only or key in only:
            draw(key)
